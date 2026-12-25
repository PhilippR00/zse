using System;
using UnityEngine;
using UnityEngine.Audio;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// 16-voice 3D spatial audio pool with dedicated voice bands (0..3 vocals, 4..11 footsteps, 12..15 overlay foley),
    /// throttled 0-GC wall/floor low-pass occlusion (0.18 s), live Effects-only gain scaling (no Master double-scaling),
    /// and full BatchMode-safe telemetry tracking.
    /// Zero static mutable/reference state (Unity 6.7 LTS UAL0010/UAL0013 safe).
    /// </summary>
    public sealed class ZseSpatialAudioPool : MonoBehaviour
    {
        public const int TotalVoiceCount = 16;
        public const int VocalSlotStart = 0;
        public const int VocalSlotCount = 4;
        public const int FootstepSlotStart = 4;
        public const int FootstepSlotCount = 8;
        public const int OverlaySlotStart = 12;
        public const int OverlaySlotCount = 4;

        private const int CategoryVocal = 0;
        private const int CategoryFootstep = 1;
        private const int CategoryOverlay = 2;

        private const float OcclusionUpdateIntervalSec = 0.18f;
        private const float MinOcclusionDistanceMeters = 0.35f;
        private const float DefaultMinDistanceMeters = 1.8f;
        private const float DefaultSpreadDegrees = 24f;
        private const float OpenCutoffHz = 22000f;
        private const double SlotExpiryEpsilon = 0.0001;

        private struct VoiceState
        {
            public AudioSource Source;
            public AudioLowPassFilter LowPass;
            public bool Active;
            public int Category;
            public int DirectorSlot;
            public int EntityId;
            public float BaseVolume;
            public float OcclusionVolumeFactor;
            public float OcclusionCutoffHz;
            public float MaxDistance;
            public double ExpiresAtSec;
            public double NextOcclusionUpdateSec;
            public Vector3 WorldPos;
            public Transform IgnoredSourceRoot;
        }

        private VoiceState[] _voices;
        private readonly RaycastHit[] _occlusionHits = new RaycastHit[16];
        private readonly Collider[] _countedColliders = new Collider[16];
        private ZombieAudioDirector _director;
        private Transform _listenerOverride;
        private Camera _cachedMainCamera;
        private float _effectsGain = 1.0f;
        private int _overlayCursor;
        private bool _initialized;

        public int PoolSize => TotalVoiceCount;
        public int ActiveVocalVoiceCount { get; private set; }
        public int ActiveFootstepVoiceCount { get; private set; }
        public string LastPlayedZombieClipName { get; private set; } = string.Empty;
        public string LastPlayedFootstepClipName { get; private set; } = string.Empty;
        public CombatSurfaceType LastPlayedSurfaceType { get; private set; } = CombatSurfaceType.ConcreteAsphalt;
        public int LastOcclusionHitCount { get; private set; }
        public float LastOcclusionCutoffHz { get; private set; } = OpenCutoffHz;
        public float LastOcclusionVolumeFactor { get; private set; } = 1.0f;
        public float CurrentEffectsGain => _effectsGain;

        public void Initialize(ZombieAudioDirector director, float initialEffectsGain)
        {
            _director = director;
            _effectsGain = SanitizeGain(initialEffectsGain);
            EnsureVoicesCreated();
            RefreshMixerRouting();
        }

        public void RefreshMixerRouting(AudioMixer mixerOverride = null)
        {
            EnsureVoicesCreated();
            AudioMixerGroup effectsGroup = AudioSettingsApplier.ResolveMixerGroup(AudioMixerRoutingRules.EffectsGroupName, mixerOverride);
            if (_voices == null)
            {
                return;
            }

            bool isRouted = effectsGroup != null;
            for (int i = 0; i < _voices.Length; i++)
            {
                AudioSource src = _voices[i].Source;
                if (src == null)
                {
                    continue;
                }

                src.outputAudioMixerGroup = effectsGroup;
                if (_voices[i].Active)
                {
                    src.volume = AudioMixerRoutingRules.ComputeSourceVolume(
                        _voices[i].BaseVolume * _voices[i].OcclusionVolumeFactor,
                        _effectsGain,
                        isRouted);
                }
            }
        }

        public void BindDirector(ZombieAudioDirector director)
        {
            _director = director;
        }

        public bool HasListenerOverride => _listenerOverride != null;

        public void SetListenerOverride(Transform listenerOverride)
        {
            _listenerOverride = listenerOverride;
        }

        public void SetEffectsGain(float gain)
        {
            _effectsGain = SanitizeGain(gain);
            if (_voices == null)
            {
                return;
            }

            for (int i = 0; i < _voices.Length; i++)
            {
                if (_voices[i].Active && _voices[i].Source != null)
                {
                    bool isRouted = _voices[i].Source.outputAudioMixerGroup != null;
                    _voices[i].Source.volume = AudioMixerRoutingRules.ComputeSourceVolume(
                        _voices[i].BaseVolume * _voices[i].OcclusionVolumeFactor,
                        _effectsGain,
                        isRouted);
                }
            }
        }

        public AudioSource GetVoiceSource(int index)
        {
            EnsureVoicesCreated();
            if (index < 0 || index >= _voices.Length)
            {
                return null;
            }

            return _voices[index].Source;
        }

        public AudioLowPassFilter GetVoiceLowPass(int index)
        {
            EnsureVoicesCreated();
            if (index < 0 || index >= _voices.Length)
            {
                return null;
            }

            return _voices[index].LowPass;
        }

        public Vector3 ResolveListenerPosition()
        {
            if (_listenerOverride != null)
            {
                return _listenerOverride.position;
            }

            if (_cachedMainCamera == null || !_cachedMainCamera.isActiveAndEnabled)
            {
                _cachedMainCamera = Camera.main;
            }

            if (_cachedMainCamera != null)
            {
                return _cachedMainCamera.transform.position;
            }

            return transform.position;
        }

        public bool PlayVocal(
            int directorSlot,
            int entityId,
            AudioClip clip,
            Vector3 worldPos,
            float baseVolume,
            float pitch,
            float maxDistance,
            double nowSec,
            float estimatedDurationSec,
            Transform ignoredSourceRoot = null)
        {
            EnsureVoicesCreated();
            if (clip == null || directorSlot < 0 || directorSlot >= VocalSlotCount)
            {
                return false;
            }

            int poolIndex = VocalSlotStart + directorSlot;
            float safePitch = Mathf.Clamp(pitch, 0.25f, 3.0f);
            float clipDuration = Mathf.Max(0.08f, clip.length / safePitch);
            float duration = Mathf.Max(clipDuration, estimatedDurationSec > 0f ? estimatedDurationSec : clipDuration);

            ActivateVoice(
                poolIndex,
                CategoryVocal,
                directorSlot,
                entityId,
                clip,
                worldPos,
                baseVolume,
                safePitch,
                Mathf.Max(DefaultMinDistanceMeters, maxDistance),
                nowSec,
                duration,
                ignoredSourceRoot);

            LastPlayedZombieClipName = clip.name;
            return true;
        }

        public bool PlayFootstep(
            int directorSlot,
            int entityId,
            AudioClip clip,
            CombatSurfaceType surface,
            Vector3 worldPos,
            float baseVolume,
            float pitch,
            float maxDistance,
            double nowSec,
            float estimatedDurationSec,
            Transform ignoredSourceRoot = null)
        {
            EnsureVoicesCreated();
            if (clip == null || directorSlot < 0 || directorSlot >= FootstepSlotCount)
            {
                return false;
            }

            int poolIndex = FootstepSlotStart + directorSlot;
            float safePitch = Mathf.Clamp(pitch, 0.25f, 3.0f);
            float clipDuration = Mathf.Max(0.06f, clip.length / safePitch);
            float duration = Mathf.Max(clipDuration, estimatedDurationSec > 0f ? estimatedDurationSec : clipDuration);

            ActivateVoice(
                poolIndex,
                CategoryFootstep,
                directorSlot,
                entityId,
                clip,
                worldPos,
                baseVolume,
                safePitch,
                Mathf.Max(DefaultMinDistanceMeters, maxDistance),
                nowSec,
                duration,
                ignoredSourceRoot);

            LastPlayedFootstepClipName = clip.name;
            LastPlayedSurfaceType = surface;
            return true;
        }

        public bool PlayOverlay(
            int entityId,
            AudioClip clip,
            Vector3 worldPos,
            float baseVolume,
            float pitch,
            float maxDistance,
            double nowSec,
            Transform ignoredSourceRoot = null)
        {
            EnsureVoicesCreated();
            if (clip == null)
            {
                return false;
            }

            int poolIndex = SelectOverlaySlotIndex();
            float safePitch = Mathf.Clamp(pitch, 0.25f, 3.0f);
            float duration = Mathf.Max(0.06f, clip.length / safePitch);

            ActivateVoice(
                poolIndex,
                CategoryOverlay,
                -1,
                entityId,
                clip,
                worldPos,
                baseVolume,
                safePitch,
                Mathf.Max(DefaultMinDistanceMeters, maxDistance),
                nowSec,
                duration,
                ignoredSourceRoot);

            return true;
        }

        public void Tick(double nowSec)
        {
            if (!_initialized || _voices == null)
            {
                return;
            }

            Vector3 listenerPos = ResolveListenerPosition();
            for (int i = 0; i < _voices.Length; i++)
            {
                if (!_voices[i].Active)
                {
                    continue;
                }

                if (nowSec + SlotExpiryEpsilon >= _voices[i].ExpiresAtSec)
                {
                    ReleaseVoiceInternal(i, releaseInDirector: true);
                    continue;
                }

                if (nowSec >= _voices[i].NextOcclusionUpdateSec)
                {
                    ApplyOcclusionToVoice(ref _voices[i], listenerPos, nowSec, updateTelemetry: false);
                }
            }
        }

        public void NotifyEntityRemoved(int entityId)
        {
            if (!_initialized || _voices == null)
            {
                return;
            }

            for (int i = 0; i < _voices.Length; i++)
            {
                if (_voices[i].Active && _voices[i].EntityId == entityId)
                {
                    ReleaseVoiceInternal(i, releaseInDirector: true);
                }
            }
        }

        public void StopAll()
        {
            if (!_initialized || _voices == null)
            {
                return;
            }

            for (int i = 0; i < _voices.Length; i++)
            {
                if (_voices[i].Active)
                {
                    ReleaseVoiceInternal(i, releaseInDirector: true);
                }
            }
        }

        public int CountOcclusionHits(Vector3 listenerPos, Vector3 soundPos, Transform ignoredSourceRoot)
        {
            Vector3 delta = soundPos - listenerPos;
            float dist = delta.magnitude;
            if (dist <= MinOcclusionDistanceMeters)
            {
                return 0;
            }

            int hitCount = Physics.RaycastNonAlloc(
                listenerPos,
                delta / dist,
                _occlusionHits,
                dist,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            int uniqueCount = 0;
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _occlusionHits[i].collider;
                if (col == null || col.isTrigger)
                {
                    continue;
                }

                Transform ht = col.transform;
                if (ignoredSourceRoot != null && (ht == ignoredSourceRoot || ht.IsChildOf(ignoredSourceRoot)))
                {
                    continue;
                }

                if (IsIgnoredActorCollider(col))
                {
                    continue;
                }

                bool alreadyCounted = false;
                for (int c = 0; c < uniqueCount; c++)
                {
                    if (ReferenceEquals(_countedColliders[c], col))
                    {
                        alreadyCounted = true;
                        break;
                    }
                }

                if (!alreadyCounted && uniqueCount < _countedColliders.Length)
                {
                    _countedColliders[uniqueCount++] = col;
                }
            }

            if (uniqueCount > 0)
            {
                Array.Clear(_countedColliders, 0, uniqueCount);
            }

            return uniqueCount;
        }

        private void Awake()
        {
            EnsureVoicesCreated();
        }

        private void OnDestroy()
        {
            if (_voices != null)
            {
                for (int i = 0; i < _voices.Length; i++)
                {
                    _voices[i] = default;
                }

                _voices = null;
            }

            ActiveVocalVoiceCount = 0;
            ActiveFootstepVoiceCount = 0;
        }

        private void EnsureVoicesCreated()
        {
            if (_initialized && _voices != null && _voices.Length == TotalVoiceCount)
            {
                return;
            }

            _voices = new VoiceState[TotalVoiceCount];
            for (int i = 0; i < TotalVoiceCount; i++)
            {
                string childName = $"ZSE_SpatialVoice_{i:00}";
                Transform existing = transform.Find(childName);
                GameObject voiceGo;
                bool createdNew = existing == null;
                if (createdNew)
                {
                    voiceGo = new GameObject(childName);
                    voiceGo.SetActive(false);
                    voiceGo.transform.SetParent(transform, false);
                }
                else
                {
                    voiceGo = existing.gameObject;
                }

                AudioSource src = voiceGo.GetComponent<AudioSource>();
                if (src == null)
                {
                    src = voiceGo.AddComponent<AudioSource>();
                }

                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 1.0f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = DefaultMinDistanceMeters;
                src.maxDistance = 35f;
                src.dopplerLevel = 0f;
                src.spread = DefaultSpreadDegrees;
                src.volume = 0f;

                AudioLowPassFilter lpf = voiceGo.GetComponent<AudioLowPassFilter>();
                if (lpf == null)
                {
                    lpf = voiceGo.AddComponent<AudioLowPassFilter>();
                }

                lpf.cutoffFrequency = OpenCutoffHz;
                lpf.lowpassResonanceQ = 1f;
                lpf.enabled = false;

                if (createdNew)
                {
                    voiceGo.SetActive(true);
                }

                _voices[i] = new VoiceState
                {
                    Source = src,
                    LowPass = lpf,
                    Active = false,
                    Category = CategoryOverlay,
                    DirectorSlot = -1,
                    EntityId = -1,
                    BaseVolume = 0f,
                    OcclusionVolumeFactor = 1f,
                    OcclusionCutoffHz = OpenCutoffHz,
                    MaxDistance = 35f,
                    ExpiresAtSec = double.NegativeInfinity,
                    NextOcclusionUpdateSec = double.NegativeInfinity,
                    WorldPos = Vector3.zero,
                    IgnoredSourceRoot = null
                };
            }

            ActiveVocalVoiceCount = 0;
            ActiveFootstepVoiceCount = 0;
            _initialized = true;
            RefreshMixerRouting();
        }

        private void ActivateVoice(
            int poolIndex,
            int category,
            int directorSlot,
            int entityId,
            AudioClip clip,
            Vector3 worldPos,
            float baseVolume,
            float pitch,
            float maxDistance,
            double nowSec,
            float durationSec,
            Transform ignoredSourceRoot)
        {
            bool wasActive = _voices[poolIndex].Active;
            int prevCategory = _voices[poolIndex].Category;
            if (wasActive && prevCategory != category)
            {
                DecrementCategoryCount(prevCategory);
                IncrementCategoryCount(category);
            }
            else if (!wasActive)
            {
                IncrementCategoryCount(category);
            }

            ref VoiceState v = ref _voices[poolIndex];
            v.Active = true;
            v.Category = category;
            v.DirectorSlot = directorSlot;
            v.EntityId = entityId;
            v.BaseVolume = Mathf.Max(0f, baseVolume);
            v.MaxDistance = maxDistance;
            v.ExpiresAtSec = nowSec + durationSec;
            v.WorldPos = worldPos;
            v.IgnoredSourceRoot = ignoredSourceRoot;

            AudioSource src = v.Source;
            if (src != null)
            {
                if (!Application.isBatchMode && src.isPlaying)
                {
                    src.Stop();
                }

                src.transform.position = worldPos;
                src.clip = clip;
                src.pitch = pitch;
                src.minDistance = DefaultMinDistanceMeters;
                src.maxDistance = maxDistance;
                src.dopplerLevel = 0f;
                src.spread = DefaultSpreadDegrees;
            }

            Vector3 listenerPos = ResolveListenerPosition();
            ApplyOcclusionToVoice(ref v, listenerPos, nowSec, updateTelemetry: true);

            if (src != null && !Application.isBatchMode)
            {
                src.Play();
            }
        }

        private void ApplyOcclusionToVoice(ref VoiceState v, Vector3 listenerPos, double nowSec, bool updateTelemetry)
        {
            int hits = CountOcclusionHits(listenerPos, v.WorldPos, v.IgnoredSourceRoot);
            OcclusionAttenuation atten = _director != null
                ? _director.ComputeOcclusionAttenuation(hits)
                : ComputeFallbackOcclusion(hits);

            v.OcclusionCutoffHz = atten.CutoffHz;
            v.OcclusionVolumeFactor = atten.VolumeFactor;
            v.NextOcclusionUpdateSec = nowSec + OcclusionUpdateIntervalSec;

            if (v.LowPass != null)
            {
                v.LowPass.cutoffFrequency = atten.CutoffHz;
                v.LowPass.enabled = true;
            }

            if (v.Source != null)
            {
                bool isRouted = v.Source.outputAudioMixerGroup != null;
                v.Source.volume = AudioMixerRoutingRules.ComputeSourceVolume(
                    v.BaseVolume * atten.VolumeFactor,
                    _effectsGain,
                    isRouted);
            }

            if (updateTelemetry)
            {
                LastOcclusionHitCount = hits;
                LastOcclusionCutoffHz = atten.CutoffHz;
                LastOcclusionVolumeFactor = atten.VolumeFactor;
            }
        }

        private void ReleaseVoiceInternal(int poolIndex, bool releaseInDirector)
        {
            ref VoiceState v = ref _voices[poolIndex];
            if (!v.Active)
            {
                return;
            }

            int category = v.Category;
            int directorSlot = v.DirectorSlot;
            v.Active = false;
            v.EntityId = -1;
            v.DirectorSlot = -1;
            v.IgnoredSourceRoot = null;
            v.ExpiresAtSec = double.NegativeInfinity;
            v.NextOcclusionUpdateSec = double.NegativeInfinity;

            if (v.Source != null)
            {
                if (!Application.isBatchMode && v.Source.isPlaying)
                {
                    v.Source.Stop();
                }

                v.Source.clip = null;
                v.Source.volume = 0f;
            }

            if (v.LowPass != null)
            {
                v.LowPass.cutoffFrequency = OpenCutoffHz;
                v.LowPass.enabled = false;
            }

            DecrementCategoryCount(category);

            if (releaseInDirector && _director != null && directorSlot >= 0)
            {
                if (category == CategoryVocal)
                {
                    _director.ReleaseVocalSlot(directorSlot);
                }
                else if (category == CategoryFootstep)
                {
                    _director.ReleaseFootstepSlot(directorSlot);
                }
            }
        }

        private int SelectOverlaySlotIndex()
        {
            for (int i = 0; i < OverlaySlotCount; i++)
            {
                int idx = OverlaySlotStart + i;
                if (!_voices[idx].Active)
                {
                    return idx;
                }
            }

            int chosen = OverlaySlotStart + (_overlayCursor % OverlaySlotCount);
            _overlayCursor++;
            return chosen;
        }

        private void IncrementCategoryCount(int category)
        {
            if (category == CategoryVocal)
            {
                ActiveVocalVoiceCount++;
            }
            else if (category == CategoryFootstep)
            {
                ActiveFootstepVoiceCount++;
            }
        }

        private void DecrementCategoryCount(int category)
        {
            if (category == CategoryVocal && ActiveVocalVoiceCount > 0)
            {
                ActiveVocalVoiceCount--;
            }
            else if (category == CategoryFootstep && ActiveFootstepVoiceCount > 0)
            {
                ActiveFootstepVoiceCount--;
            }
        }

        private static bool IsIgnoredActorCollider(Collider col)
        {
            return col.GetComponentInParent<CharacterController>() != null ||
                   col.GetComponentInParent<ThirdPersonCapsuleController>() != null ||
                   col.GetComponentInParent<CoopRemotePlayerAvatar>() != null ||
                   col.GetComponentInParent<IDamageableTarget>() != null;
        }

        private static OcclusionAttenuation ComputeFallbackOcclusion(int hits)
        {
            if (hits <= 0)
            {
                return new OcclusionAttenuation(OpenCutoffHz, 1.0f);
            }

            if (hits == 1)
            {
                return new OcclusionAttenuation(1650f, 0.58f);
            }

            return new OcclusionAttenuation(950f, 0.38f);
        }

        private static float SanitizeGain(float gain)
        {
            if (float.IsNaN(gain) || float.IsInfinity(gain))
            {
                return 1.0f;
            }

            return Mathf.Clamp01(gain);
        }
    }
}
