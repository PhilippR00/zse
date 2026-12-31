using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Managed sibling audio controller hosting 6 dedicated non-looping 2D one-shot AudioSources:
    /// Ambience stingers (with indoor/outdoor Low-Pass Filter), Ambience stereo bed one-shot
    /// (with indoor/outdoor Low-Pass Filter), Survival Foley, Item-Use Foley (cancelable),
    /// Weapon Foley, and UI Feedback. Routes strictly through <see cref="AudioMixerRoutingRules"/>
    /// with zero sub-channel double-scaling and zero per-frame allocations.
    /// Zero static mutable or static readonly reference fields (Unity 6.7 LTS UAL0010-UAL0013 safe).
    /// </summary>
    public sealed class ZseAmbientAndFoleyController : MonoBehaviour
    {
        private const string AmbienceChildName = "ZSE_AmbienceOneShot";
        private const string AmbienceBedChildName = "ZSE_AmbienceBedOneShot";
        private const string SurvivalChildName = "ZSE_SurvivalFoleyOneShot";
        private const string ItemUseChildName = "ZSE_ItemUseFoleyOneShot";
        private const string WeaponFoleyChildName = "ZSE_WeaponFoleyOneShot";
        private const string UiChildName = "ZSE_UiFeedbackOneShot";

        private const float IndoorRaycastDistanceMeters = 14f;
        private const float IndoorProbeIntervalSeconds = 0.5f;
        private const float IndoorRayStartHeightOffset = 0.12f;

        private const float BaseWeaponEquipVolume = 0.52f;
        private const float BaseWeaponEquipLightVolume = 0.44f;
        private const float BaseReloadStageVolume = 0.56f;
        private const float BaseShotgunPumpVolume = 0.62f;
        private const float BaseBreathHoldInVolume = 0.36f;
        private const float BaseBreathHoldOutVolume = 0.30f;
        private const float BaseUiClickVolume = 0.38f;
        private const float BaseUiConfirmVolume = 0.42f;
        private const float BaseUiErrorVolume = 0.44f;

        private readonly RaycastHit[] _indoorHits = new RaycastHit[8];

        private AudioSource _ambienceSource;
        private AudioLowPassFilter _ambienceLowPass;
        private AudioSource _ambienceBedSource;
        private AudioLowPassFilter _ambienceBedLowPass;
        private AudioSource _survivalSource;
        private AudioSource _itemUseSource;
        private AudioSource _weaponFoleySource;
        private AudioSource _uiSource;

        private AmbientSoundscapeDirector _ambientDirector;
        private SurvivalFoleyDirector _survivalDirector;
        private ZseFoleyAndUiClipLibrary _clipLibrary;

        private RaidGameCoordinator _coordinator;
        private ThirdPersonCapsuleController _player;
        private PlayerCombatBridge _combat;
        private Camera _cachedMainCamera;

        private bool _hasExplicitMixerOverride;
        private AudioMixer _mixerOverride;
        private bool? _indoorOverride;
        private AmbientSectorProfile? _sectorOverride;
        private Transform _listenerOverride;

        private bool _sourcesEnsured;
        private float _indoorProbeCooldown;
        private bool _pendingItemUseCompletedThisFrame;
        private bool _survivalSourcePlayingContinuousCue;

        private float _effectsGain = 1.0f;
        private float _ambientGain = 1.0f;
        private float _uiGain = 1.0f;

        private float _lastAmbientBaseVolume;
        private bool _lastAmbientWasIndoors;
        private float _lastAmbientBedBaseVolume;
        private bool _lastAmbientBedWasIndoors;
        private float _lastSurvivalBaseVolume;
        private float _lastItemUseBaseVolume;
        private float _lastWeaponFoleyBaseVolume;
        private float _lastUiBaseVolume;

        public AudioSource AmbienceAudioSource
        {
            get
            {
                EnsureSourcesCreated();
                return _ambienceSource;
            }
        }

        public AudioLowPassFilter AmbienceLowPassFilter
        {
            get
            {
                EnsureSourcesCreated();
                return _ambienceLowPass;
            }
        }

        public AudioSource AmbienceBedAudioSource
        {
            get
            {
                EnsureSourcesCreated();
                return _ambienceBedSource;
            }
        }

        public AudioLowPassFilter AmbienceBedLowPassFilter
        {
            get
            {
                EnsureSourcesCreated();
                return _ambienceBedLowPass;
            }
        }

        public AudioSource SurvivalFoleyAudioSource
        {
            get
            {
                EnsureSourcesCreated();
                return _survivalSource;
            }
        }

        public AudioSource ItemUseFoleyAudioSource
        {
            get
            {
                EnsureSourcesCreated();
                return _itemUseSource;
            }
        }

        public AudioSource WeaponFoleyAudioSource
        {
            get
            {
                EnsureSourcesCreated();
                return _weaponFoleySource;
            }
        }

        public AudioSource UiAudioSource
        {
            get
            {
                EnsureSourcesCreated();
                return _uiSource;
            }
        }

        public AmbientSoundscapeDirector AmbientDirector => EnsureAmbientDirector();
        public SurvivalFoleyDirector SurvivalDirector => EnsureSurvivalDirector();
        public ZseFoleyAndUiClipLibrary ClipLibrary => EnsureClipLibrary();

        public bool EnableRaidAmbience { get; set; } = true;
        public bool EnableSurvivalFoley { get; set; } = true;
        public bool IsIndoor { get; private set; }
        public AmbientSectorProfile CurrentSector { get; private set; }
        public float CurrentAmbienceCutoffHz { get; private set; } = AmbientSoundscapeConfig.DefaultOutdoorLowPassCutoffHz;
        public float CurrentEffectsGain => _effectsGain;
        public float CurrentAmbientGain => _ambientGain;
        public float CurrentUiGain => _uiGain;

        public string LastPlayedAmbientClipName { get; private set; } = string.Empty;
        public float LastPlayedAmbientVolume { get; private set; }
        public int AmbientStingerPlayCount { get; private set; }

        public string LastPlayedAmbientBedClipName { get; private set; } = string.Empty;
        public float LastPlayedAmbientBedVolume { get; private set; }
        public int AmbientBedPlayCount { get; private set; }

        public string LastPlayedSurvivalClipName { get; private set; } = string.Empty;
        public float LastPlayedSurvivalVolume { get; private set; }
        public int HeartbeatPlayCount { get; private set; }
        public int HeavyBreathPlayCount { get; private set; }
        public bool IsContinuousSurvivalFoleyActive => _survivalSourcePlayingContinuousCue;

        public string LastPlayedItemUseClipName { get; private set; } = string.Empty;
        public ItemUseFoleyStage LastPlayedItemUseStage { get; private set; } = ItemUseFoleyStage.None;
        public float LastPlayedItemUseVolume { get; private set; }
        public bool IsItemUseAudioActive { get; private set; }

        public string LastPlayedWeaponFoleyClipName { get; private set; } = string.Empty;
        public float LastPlayedWeaponFoleyVolume { get; private set; }

        public string LastPlayedUiClipName { get; private set; } = string.Empty;
        public float LastPlayedUiVolume { get; private set; }
        public int UiPlayCount { get; private set; }

        public void Initialize(
            bool enableRaidAmbience,
            bool enableSurvivalFoley,
            GameSettingsState initialSettings = null,
            AudioMixer mixerOverride = null)
        {
            EnableRaidAmbience = enableRaidAmbience;
            EnableSurvivalFoley = enableSurvivalFoley;

            EnsureAmbientDirector();
            EnsureSurvivalDirector();
            EnsureClipLibrary();
            EnsureSourcesCreated();

            if (mixerOverride != null)
            {
                _hasExplicitMixerOverride = true;
                _mixerOverride = mixerOverride;
            }
            else
            {
                _hasExplicitMixerOverride = false;
                _mixerOverride = null;
            }

            if (initialSettings != null)
            {
                ReadGainsFromSettings(initialSettings);
            }

            RefreshCurrentSector();
            RefreshMixerRouting();
            ApplyIndoorFilterAndAttenuation();
        }

        public void ApplyAudioSettings(GameSettingsState settings)
        {
            ReadGainsFromSettings(settings);
            ApplyCurrentSourceVolumes();
        }

        public void RefreshMixerRouting(AudioMixer mixerOverride = null)
        {
            EnsureSourcesCreated();

            if (mixerOverride != null)
            {
                _hasExplicitMixerOverride = true;
                _mixerOverride = mixerOverride;
            }

            AudioMixer effectiveMixer = _hasExplicitMixerOverride
                ? _mixerOverride
                : AudioSettingsApplier.LoadMasterMixer();

            AssignSourceGroup(_ambienceSource, effectiveMixer, AudioMixerRoutingRules.AmbientGroupName);
            AssignSourceGroup(_ambienceBedSource, effectiveMixer, AudioMixerRoutingRules.AmbientGroupName);
            AssignSourceGroup(_survivalSource, effectiveMixer, AudioMixerRoutingRules.EffectsGroupName);
            AssignSourceGroup(_itemUseSource, effectiveMixer, AudioMixerRoutingRules.EffectsGroupName);
            AssignSourceGroup(_weaponFoleySource, effectiveMixer, AudioMixerRoutingRules.EffectsGroupName);
            AssignSourceGroup(_uiSource, effectiveMixer, AudioMixerRoutingRules.UiGroupName);

            ApplyCurrentSourceVolumes();
        }

        public void SetMixerOverrideForTests(AudioMixer mixer)
        {
            EnsureSourcesCreated();
            _hasExplicitMixerOverride = true;
            _mixerOverride = mixer;

            AssignSourceGroup(_ambienceSource, mixer, AudioMixerRoutingRules.AmbientGroupName);
            AssignSourceGroup(_ambienceBedSource, mixer, AudioMixerRoutingRules.AmbientGroupName);
            AssignSourceGroup(_survivalSource, mixer, AudioMixerRoutingRules.EffectsGroupName);
            AssignSourceGroup(_itemUseSource, mixer, AudioMixerRoutingRules.EffectsGroupName);
            AssignSourceGroup(_weaponFoleySource, mixer, AudioMixerRoutingRules.EffectsGroupName);
            AssignSourceGroup(_uiSource, mixer, AudioMixerRoutingRules.UiGroupName);

            ApplyCurrentSourceVolumes();
        }

        public void SetIndoorOverrideForTests(bool? isIndoorOverride)
        {
            _indoorOverride = isIndoorOverride;
            if (isIndoorOverride.HasValue)
            {
                IsIndoor = isIndoorOverride.Value;
                ApplyIndoorFilterAndAttenuation();
            }
        }

        public void SetSectorOverrideForTests(AmbientSectorProfile? sectorOverride)
        {
            _sectorOverride = sectorOverride;
            RefreshCurrentSector();
        }

        public void SetListenerOverrideForTests(Transform listenerOverride)
        {
            _listenerOverride = listenerOverride;
        }

        public void NotifyItemUseCompleted()
        {
            _pendingItemUseCompletedThisFrame = true;
        }

        public void ProbeIndoorStateNow(Vector3 origin, Transform ignoredRoot = null)
        {
            if (_indoorOverride.HasValue)
            {
                IsIndoor = _indoorOverride.Value;
                ApplyIndoorFilterAndAttenuation();
                return;
            }

            Vector3 rayOrigin = new Vector3(origin.x, origin.y + IndoorRayStartHeightOffset, origin.z);
            int hitCount = Physics.RaycastNonAlloc(
                rayOrigin,
                Vector3.up,
                _indoorHits,
                IndoorRaycastDistanceMeters,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            bool foundCeiling = false;
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _indoorHits[i].collider;
                if (col == null || col.isTrigger)
                {
                    continue;
                }

                Transform ht = col.transform;
                if (ignoredRoot != null && (ht == ignoredRoot || ht.IsChildOf(ignoredRoot)))
                {
                    continue;
                }

                if (IsIgnoredActorCollider(col))
                {
                    continue;
                }

                foundCeiling = true;
                break;
            }

            IsIndoor = foundCeiling;
            ApplyIndoorFilterAndAttenuation();
        }

        public void StepDirectorsForTests(
            float deltaSeconds,
            bool inRaid,
            bool isNight,
            bool isAlive,
            float hpRatio01,
            float moveStaminaRatio01,
            bool isSprinting,
            bool isUsingItem,
            string usingItemId,
            float useDurationSeconds,
            float useProgress01,
            bool itemUseCompletedThisFrame = false)
        {
            EnsureSourcesCreated();
            EnsureClipLibrary();
            ApplyIndoorFilterAndAttenuation();

            if (EnableRaidAmbience)
            {
                RefreshCurrentSector();
                AmbientSoundscapeDirector ambientDir = EnsureAmbientDirector();
                AmbientStingerDecision ambDecision = ambientDir.Step(deltaSeconds, inRaid, isNight, IsIndoor);
                if (ambDecision.ShouldPlay)
                {
                    ApplyAmbientDecision(ambDecision);
                }

                AmbientBedDecision bedDecision = ambientDir.StepBed(deltaSeconds, inRaid, IsIndoor);
                if (!inRaid)
                {
                    StopAmbientBed();
                }
                else if (bedDecision.ShouldTrigger)
                {
                    ApplyAmbientBedDecision(bedDecision);
                }
            }

            if (EnableSurvivalFoley)
            {
                SurvivalFoleyFrameEvents foleyEvents = EnsureSurvivalDirector().Step(
                    deltaSeconds,
                    isAlive,
                    hpRatio01,
                    moveStaminaRatio01,
                    isSprinting,
                    isUsingItem,
                    usingItemId,
                    useDurationSeconds,
                    useProgress01,
                    itemUseCompletedThisFrame);
                ApplySurvivalFoleyEvents(foleyEvents);
                EnforceSurvivalFoleySilence(isAlive, hpRatio01);
            }
        }

        public bool PlayWeaponEquip(bool heavy)
        {
            EnsureSourcesCreated();
            AudioClip clip = EnsureClipLibrary().GetWeaponEquipClip(heavy);
            if (clip == null)
            {
                return false;
            }

            float baseVol = heavy ? BaseWeaponEquipVolume : BaseWeaponEquipLightVolume;
            float computedVol = PlayClipOnSource(_weaponFoleySource, clip, baseVol, 1.0f, _effectsGain);
            _lastWeaponFoleyBaseVolume = baseVol;
            LastPlayedWeaponFoleyClipName = clip.name;
            LastPlayedWeaponFoleyVolume = computedVol;
            return true;
        }

        public bool PlayReloadStage(WeaponReloadFoleyStage stage, int variantIndex = 0)
        {
            EnsureSourcesCreated();
            AudioClip clip = EnsureClipLibrary().GetReloadStageClip(stage, variantIndex);
            if (clip == null)
            {
                return false;
            }

            float baseVol = stage == WeaponReloadFoleyStage.ShotgunPump
                ? BaseShotgunPumpVolume
                : BaseReloadStageVolume;
            float computedVol = PlayClipOnSource(_weaponFoleySource, clip, baseVol, 1.0f, _effectsGain);
            _lastWeaponFoleyBaseVolume = baseVol;
            LastPlayedWeaponFoleyClipName = clip.name;
            LastPlayedWeaponFoleyVolume = computedVol;
            return true;
        }

        public bool PlayBreathHold(bool inhale)
        {
            EnsureSourcesCreated();
            AudioClip clip = EnsureClipLibrary().GetBreathHoldClip(inhale);
            if (clip == null)
            {
                return false;
            }

            float baseVol = inhale ? BaseBreathHoldInVolume : BaseBreathHoldOutVolume;
            _survivalSourcePlayingContinuousCue = false;
            float computedVol = PlayClipOnSource(_survivalSource, clip, baseVol, 1.0f, _effectsGain);
            _lastSurvivalBaseVolume = baseVol;
            LastPlayedSurvivalClipName = clip.name;
            LastPlayedSurvivalVolume = computedVol;
            return true;
        }

        public bool PlayUiClick()
        {
            return PlayUiClip(EnsureClipLibrary().GetUiClickClip(), BaseUiClickVolume);
        }

        public bool PlayUiConfirm()
        {
            return PlayUiClip(EnsureClipLibrary().GetUiConfirmClip(), BaseUiConfirmVolume);
        }

        public bool PlayUiError()
        {
            return PlayUiClip(EnsureClipLibrary().GetUiErrorClip(), BaseUiErrorVolume);
        }

        private void StopItemUseAudioSourceOnly()
        {
            _pendingItemUseCompletedThisFrame = false;
            IsItemUseAudioActive = false;

            if (_itemUseSource != null && _itemUseSource.isPlaying)
            {
                _itemUseSource.Stop();
            }
        }

        public void StopItemUseFoley()
        {
            StopItemUseAudioSourceOnly();
            _survivalDirector?.CancelItemUse();
        }

        public void StopAll()
        {
            StopItemUseFoley();
            StopSourceSafe(_ambienceSource);
            if (_ambienceLowPass != null)
            {
                _ambienceLowPass.enabled = false;
            }

            StopAmbientBed();
            StopSourceSafe(_survivalSource);
            _survivalSourcePlayingContinuousCue = false;
            StopSourceSafe(_weaponFoleySource);
            StopSourceSafe(_uiSource);
        }

        private void Awake()
        {
            EnsureAmbientDirector();
            EnsureSurvivalDirector();
            EnsureClipLibrary();
            EnsureSourcesCreated();
            RefreshCurrentSector();
            RefreshMixerRouting();
            ApplyIndoorFilterAndAttenuation();
        }

        private void Start()
        {
            RefreshCurrentSector();
            RefreshMixerRouting();
        }

        private void OnDisable()
        {
            StopAll();
        }

        private void OnDestroy()
        {
            StopAll();
            _ambienceSource = null;
            _ambienceLowPass = null;
            _ambienceBedSource = null;
            _ambienceBedLowPass = null;
            _survivalSource = null;
            _itemUseSource = null;
            _weaponFoleySource = null;
            _uiSource = null;
            _coordinator = null;
            _player = null;
            _combat = null;
            _cachedMainCamera = null;
            _listenerOverride = null;
        }

        private float _nextRebindAttemptTime;

        private void Update()
        {
            if (Application.isBatchMode || (!EnableRaidAmbience && !EnableSurvivalFoley))
            {
                return;
            }

            if (_coordinator == null && Time.unscaledTime >= _nextRebindAttemptTime)
            {
                _nextRebindAttemptTime = Time.unscaledTime + 0.5f;
                _coordinator = FindAnyObjectByType<RaidGameCoordinator>();
            }

            if (_coordinator == null)
            {
                if (EnableRaidAmbience)
                {
                    AmbientSoundscapeDirector ambientDir = EnsureAmbientDirector();
                    ambientDir.Step(0f, inRaid: false, isNight: false, IsIndoor);
                    ambientDir.StepBed(0f, inRaid: false, IsIndoor);
                }

                StopAmbientBed();
                return;
            }

            if (_player == null)
            {
                _player = _coordinator.PlayerController != null
                    ? _coordinator.PlayerController
                    : FindAnyObjectByType<ThirdPersonCapsuleController>();
            }

            if (_combat == null)
            {
                _combat = _coordinator.CombatBridge != null
                    ? _coordinator.CombatBridge
                    : FindAnyObjectByType<PlayerCombatBridge>();
            }

            // MS2-06: Keep client ambience active during spectator mode (survival foley already gates heartbeat/breathing on isAlive).
            bool isClientActiveInRaid = !_coordinator.IsAuthority &&
                                        (!_coordinator.HasRecordedClientOutcome || _coordinator.IsSpectating) &&
                                        (_coordinator.HasAppliedClientRaidInit || _coordinator.CurrentPhase == GameLoopPhase.InRaid || _coordinator.IsSpectating);
            bool inRaid = _coordinator.CurrentPhase == GameLoopPhase.InRaid || isClientActiveInRaid;
            float dt = Time.deltaTime;

            if (!inRaid)
            {
                if (EnableRaidAmbience)
                {
                    AmbientSoundscapeDirector ambientDir = EnsureAmbientDirector();
                    ambientDir.Step(dt, inRaid: false, isNight: false, IsIndoor);
                    ambientDir.StepBed(dt, inRaid: false, IsIndoor);
                }

                StopSourceSafe(_ambienceSource);
                if (_ambienceLowPass != null)
                {
                    _ambienceLowPass.enabled = false;
                }

                StopAmbientBed();
                StopSourceSafe(_survivalSource);
                _survivalSourcePlayingContinuousCue = false;
                StopItemUseFoley();
                _survivalDirector?.Reset();
                return;
            }

            if (_indoorOverride.HasValue)
            {
                if (IsIndoor != _indoorOverride.Value)
                {
                    IsIndoor = _indoorOverride.Value;
                    ApplyIndoorFilterAndAttenuation();
                }
            }
            else
            {
                _indoorProbeCooldown -= dt;
                if (_indoorProbeCooldown <= 0f)
                {
                    _indoorProbeCooldown = IndoorProbeIntervalSeconds;
                    Vector3 origin = ResolveListenerOrigin();
                    Transform ignoredRoot = _player != null ? _player.transform : null;
                    ProbeIndoorStateNow(origin, ignoredRoot);
                }
            }

            bool isNight = _coordinator.Atmosphere != null && _coordinator.Atmosphere.IsNight;
            if (EnableRaidAmbience)
            {
                RefreshCurrentSector();
                AmbientSoundscapeDirector ambientDir = EnsureAmbientDirector();
                AmbientStingerDecision ambDecision = ambientDir.Step(dt, inRaid: true, isNight: isNight, isIndoor: IsIndoor);
                if (ambDecision.ShouldPlay)
                {
                    ApplyAmbientDecision(ambDecision);
                }

                AmbientBedDecision bedDecision = ambientDir.StepBed(dt, inRaid: true, isIndoor: IsIndoor);
                if (bedDecision.ShouldTrigger)
                {
                    ApplyAmbientBedDecision(bedDecision);
                }
            }

            if (EnableSurvivalFoley)
            {
                PlayerCombatState combatState = _combat != null ? _combat.CombatState : null;
                bool isAlive = combatState == null || !combatState.IsDead;
                if (_player != null && _player.CameraLifeState != PlayerLifeState.Alive)
                {
                    isAlive = false;
                }

                float hpRatio01 = 1f;
                float moveStaminaRatio01 = 1f;
                if (combatState != null)
                {
                    int maxHp = combatState.EffectiveMaxHp > 0 ? combatState.EffectiveMaxHp : combatState.MaxHp;
                    hpRatio01 = maxHp > 0 ? Mathf.Clamp01((float)combatState.CurrentHp / maxHp) : 1f;
                    moveStaminaRatio01 = combatState.MaxMoveStamina > 0.001f
                        ? Mathf.Clamp01(combatState.CurrentMoveStamina / combatState.MaxMoveStamina)
                        : 1f;
                }

                bool isSprinting = _player != null && _player.enabled && _player.IsSprinting;
                bool isUsingItem;
                string usingItemId;
                float useDurationSec;
                float useProgress01;
                if (_coordinator.IsAuthority)
                {
                    PlayerSurvivalState survival = _coordinator.Survival;
                    isUsingItem = survival != null && survival.IsUsingItem;
                    usingItemId = isUsingItem ? survival.UsingItemId : string.Empty;
                    useDurationSec = isUsingItem ? survival.UseDurationSeconds : 0f;
                    useProgress01 = isUsingItem ? survival.UseProgress01 : 0f;
                }
                else
                {
                    isUsingItem = _coordinator.TryGetActiveClientItemUseState(
                        out usingItemId,
                        out useDurationSec,
                        out useProgress01,
                        out _);
                }

                bool completedThisFrame = _pendingItemUseCompletedThisFrame;
                _pendingItemUseCompletedThisFrame = false;

                SurvivalFoleyFrameEvents events = EnsureSurvivalDirector().Step(
                    dt,
                    isAlive,
                    hpRatio01,
                    moveStaminaRatio01,
                    isSprinting,
                    isUsingItem,
                    usingItemId,
                    useDurationSec,
                    useProgress01,
                    completedThisFrame);
                ApplySurvivalFoleyEvents(events);
                EnforceSurvivalFoleySilence(isAlive, hpRatio01);
            }
        }

        private void ApplyAmbientDecision(AmbientStingerDecision decision)
        {
            AudioClip clip = null;
            AmbientSoundscapeDirector dir = EnsureAmbientDirector();
            if (CurrentSector != AmbientSectorProfile.Generic && dir.RollUseSectorStinger(CurrentSector))
            {
                int sectorVariant = dir.PickSectorStingerVariant(CurrentSector);
                clip = EnsureClipLibrary().GetSectorAmbientStingerClip(CurrentSector, sectorVariant);
            }

            if (clip == null)
            {
                clip = EnsureClipLibrary().GetAmbientStingerClip(decision.Category, decision.VariantIndex);
            }

            if (clip == null)
            {
                return;
            }

            ApplyIndoorFilterAndAttenuation();
            _lastAmbientBaseVolume = Mathf.Clamp01(decision.BaseVolume);
            _lastAmbientWasIndoors = IsIndoor;

            if (_ambienceLowPass != null)
            {
                _ambienceLowPass.cutoffFrequency = CurrentAmbienceCutoffHz;
                _ambienceLowPass.enabled = true;
            }

            float computedVol = PlayClipOnSource(_ambienceSource, clip, _lastAmbientBaseVolume, decision.Pitch, _ambientGain);
            LastPlayedAmbientClipName = clip.name;
            LastPlayedAmbientVolume = computedVol;
            AmbientStingerPlayCount++;
        }

        private void ApplyAmbientBedDecision(AmbientBedDecision decision)
        {
            EnsureSourcesCreated();
            AudioClip bedClip = EnsureClipLibrary().GetSectorAmbientBedClip(CurrentSector);
            if (bedClip == null || _ambienceBedSource == null)
            {
                return;
            }

            ApplyIndoorFilterAndAttenuation();
            _lastAmbientBedBaseVolume = Mathf.Clamp01(decision.BaseVolume);
            _lastAmbientBedWasIndoors = IsIndoor;

            if (_ambienceBedLowPass != null)
            {
                _ambienceBedLowPass.cutoffFrequency = decision.LowPassCutoffHz;
                _ambienceBedLowPass.enabled = true;
            }

            bool isRouted = _ambienceBedSource.outputAudioMixerGroup != null;
            float computedVol = AudioMixerRoutingRules.ComputeSourceVolume(_lastAmbientBedBaseVolume, _ambientGain, isRouted);
            _ambienceBedSource.loop = false;
            _ambienceBedSource.clip = null;
            _ambienceBedSource.pitch = 1.0f;
            _ambienceBedSource.volume = computedVol;

            if (!Application.isBatchMode)
            {
                _ambienceBedSource.PlayOneShot(bedClip, 1.0f);
            }

            LastPlayedAmbientBedClipName = bedClip.name;
            LastPlayedAmbientBedVolume = computedVol;
            AmbientBedPlayCount++;
        }

        private void StopAmbientBed()
        {
            _lastAmbientBedBaseVolume = 0f;
            StopSourceSafe(_ambienceBedSource);
            if (_ambienceBedLowPass != null)
            {
                _ambienceBedLowPass.enabled = false;
            }
        }

        private void RefreshCurrentSector()
        {
            if (_sectorOverride.HasValue)
            {
                CurrentSector = _sectorOverride.Value;
                return;
            }

            string sceneName = SceneManager.GetActiveScene().name;
            CurrentSector = AmbientSoundscapeDirector.ResolveSectorProfile(sceneName);
        }

        private void ApplySurvivalFoleyEvents(SurvivalFoleyFrameEvents events)
        {
            if (events.PlayHeartbeat)
            {
                AudioClip hbClip = EnsureClipLibrary().GetHeartbeatClip(events.HeartbeatVariantIndex);
                if (hbClip != null)
                {
                    _lastSurvivalBaseVolume = Mathf.Clamp01(events.HeartbeatVolume);
                    float computedVol = PlayClipOnSource(_survivalSource, hbClip, _lastSurvivalBaseVolume, events.HeartbeatPitch, _effectsGain);
                    _survivalSourcePlayingContinuousCue = true;
                    LastPlayedSurvivalClipName = hbClip.name;
                    LastPlayedSurvivalVolume = computedVol;
                    HeartbeatPlayCount++;
                }
            }

            if (events.PlayHeavyBreath)
            {
                AudioClip brClip = EnsureClipLibrary().GetHeavyBreathClip(events.HeavyBreathVariantIndex);
                if (brClip != null)
                {
                    _lastSurvivalBaseVolume = Mathf.Clamp01(events.HeavyBreathVolume);
                    float computedVol = PlayClipOnSource(_survivalSource, brClip, _lastSurvivalBaseVolume, events.HeavyBreathPitch, _effectsGain);
                    _survivalSourcePlayingContinuousCue = true;
                    LastPlayedSurvivalClipName = brClip.name;
                    LastPlayedSurvivalVolume = computedVol;
                    HeavyBreathPlayCount++;
                }
            }

            if (events.ItemUseStage == ItemUseFoleyStage.Cancel)
            {
                LastPlayedItemUseStage = ItemUseFoleyStage.Cancel;
                StopItemUseAudioSourceOnly();
                return;
            }

            if (events.StopItemUseAudio)
            {
                StopItemUseAudioSourceOnly();
            }

            if (events.ItemUseStage == ItemUseFoleyStage.Start ||
                events.ItemUseStage == ItemUseFoleyStage.Mid ||
                events.ItemUseStage == ItemUseFoleyStage.Complete)
            {
                LastPlayedItemUseStage = events.ItemUseStage;
                AudioClip itemClip = EnsureClipLibrary().GetItemUseClip(events.ItemUseKind, events.ItemUseVariantIndex);
                if (itemClip != null)
                {
                    _lastItemUseBaseVolume = Mathf.Clamp01(events.ItemUseVolume);
                    float pitch = events.ItemUseStage == ItemUseFoleyStage.Complete ? 1.04f : 1.0f;
                    float computedVol = PlayClipOnSource(_itemUseSource, itemClip, _lastItemUseBaseVolume, pitch, _effectsGain);
                    LastPlayedItemUseClipName = itemClip.name;
                    LastPlayedItemUseVolume = computedVol;
                    IsItemUseAudioActive = events.ItemUseStage != ItemUseFoleyStage.Complete;
                }
                else
                {
                    IsItemUseAudioActive = false;
                }
            }
        }

        private bool PlayUiClip(AudioClip clip, float baseVolume)
        {
            EnsureSourcesCreated();
            if (clip == null)
            {
                return false;
            }

            _lastUiBaseVolume = Mathf.Clamp01(baseVolume);
            float computedVol = PlayClipOnSource(_uiSource, clip, _lastUiBaseVolume, 1.0f, _uiGain);
            LastPlayedUiClipName = clip.name;
            LastPlayedUiVolume = computedVol;
            UiPlayCount++;
            return true;
        }

        private static float PlayClipOnSource(AudioSource source, AudioClip clip, float baseVolume, float pitch, float channelGain01)
        {
            if (source == null || clip == null)
            {
                return 0f;
            }

            bool isRouted = source.outputAudioMixerGroup != null;
            float computedVol = AudioMixerRoutingRules.ComputeSourceVolume(baseVolume, channelGain01, isRouted);
            source.loop = false;
            source.clip = clip;
            source.pitch = Mathf.Clamp(pitch, 0.25f, 3.0f);
            source.volume = computedVol;

            if (!Application.isBatchMode)
            {
                source.Play();
            }

            return computedVol;
        }

        private void ApplyIndoorFilterAndAttenuation()
        {
            AmbientSoundscapeConfig cfg = EnsureAmbientDirector().Config;
            float cutoffHz = AmbientSoundscapeDirector.ResolveTargetLowPassCutoffHz(IsIndoor, cfg);
            CurrentAmbienceCutoffHz = cutoffHz;

            if (_ambienceLowPass != null)
            {
                _ambienceLowPass.cutoffFrequency = cutoffHz;
                _ambienceLowPass.enabled = _ambienceSource != null && _ambienceSource.clip != null;
            }

            if (_ambienceBedLowPass != null)
            {
                _ambienceBedLowPass.cutoffFrequency = cutoffHz;
                _ambienceBedLowPass.enabled = _ambienceBedSource != null && (_ambienceBedSource.isPlaying || _lastAmbientBedBaseVolume > 0f);
            }

            if (_lastAmbientWasIndoors != IsIndoor)
            {
                _lastAmbientWasIndoors = IsIndoor;
                if (_lastAmbientBaseVolume > 0f)
                {
                    _lastAmbientBaseVolume = Mathf.Clamp01(
                        cfg.BaseVolume * AmbientSoundscapeDirector.ResolveIndoorVolumeScale(IsIndoor, cfg));
                }
            }

            if (_lastAmbientBedWasIndoors != IsIndoor)
            {
                _lastAmbientBedWasIndoors = IsIndoor;
                if (_lastAmbientBedBaseVolume > 0f)
                {
                    _lastAmbientBedBaseVolume = Mathf.Clamp01(
                        cfg.BedBaseVolume * AmbientSoundscapeDirector.ResolveIndoorVolumeScale(IsIndoor, cfg));
                }
            }

            if (_ambienceSource != null)
            {
                bool isRouted = _ambienceSource.outputAudioMixerGroup != null;
                float computedVol = AudioMixerRoutingRules.ComputeSourceVolume(_lastAmbientBaseVolume, _ambientGain, isRouted);
                _ambienceSource.volume = computedVol;
                if (_lastAmbientBaseVolume > 0f)
                {
                    LastPlayedAmbientVolume = computedVol;
                }
            }

            if (_ambienceBedSource != null)
            {
                bool isRouted = _ambienceBedSource.outputAudioMixerGroup != null;
                float computedVol = AudioMixerRoutingRules.ComputeSourceVolume(_lastAmbientBedBaseVolume, _ambientGain, isRouted);
                _ambienceBedSource.volume = computedVol;
                if (_lastAmbientBedBaseVolume > 0f)
                {
                    LastPlayedAmbientBedVolume = computedVol;
                }
            }
        }

        private void ApplyCurrentSourceVolumes()
        {
            UpdateSourceVolume(_ambienceSource, _lastAmbientBaseVolume, _ambientGain, out float ambVol);
            if (_lastAmbientBaseVolume > 0f)
            {
                LastPlayedAmbientVolume = ambVol;
            }

            UpdateSourceVolume(_ambienceBedSource, _lastAmbientBedBaseVolume, _ambientGain, out float ambBedVol);
            if (_lastAmbientBedBaseVolume > 0f)
            {
                LastPlayedAmbientBedVolume = ambBedVol;
            }

            UpdateSourceVolume(_survivalSource, _lastSurvivalBaseVolume, _effectsGain, out float survVol);
            if (_lastSurvivalBaseVolume > 0f)
            {
                LastPlayedSurvivalVolume = survVol;
            }

            UpdateSourceVolume(_itemUseSource, _lastItemUseBaseVolume, _effectsGain, out float itemVol);
            if (_lastItemUseBaseVolume > 0f)
            {
                LastPlayedItemUseVolume = itemVol;
            }

            UpdateSourceVolume(_weaponFoleySource, _lastWeaponFoleyBaseVolume, _effectsGain, out float wpnVol);
            if (_lastWeaponFoleyBaseVolume > 0f)
            {
                LastPlayedWeaponFoleyVolume = wpnVol;
            }

            UpdateSourceVolume(_uiSource, _lastUiBaseVolume, _uiGain, out float uiVol);
            if (_lastUiBaseVolume > 0f)
            {
                LastPlayedUiVolume = uiVol;
            }
        }

        private static void UpdateSourceVolume(AudioSource source, float baseVolume, float channelGain01, out float computedVolume)
        {
            if (source == null)
            {
                computedVolume = 0f;
                return;
            }

            bool isRouted = source.outputAudioMixerGroup != null;
            computedVolume = AudioMixerRoutingRules.ComputeSourceVolume(baseVolume, channelGain01, isRouted);
            source.volume = computedVolume;
        }

        private void ReadGainsFromSettings(GameSettingsState settings)
        {
            AudioSettingsState audio = settings?.Audio;
            _effectsGain = audio != null ? audio.EffectiveEffectsGain : 1.0f;
            _ambientGain = audio != null ? audio.EffectiveAmbientGain : 1.0f;
            _uiGain = audio != null ? audio.EffectiveUiGain : 1.0f;
        }

        private void EnsureSourcesCreated()
        {
            if (_sourcesEnsured &&
                _ambienceSource != null &&
                _ambienceLowPass != null &&
                _ambienceBedSource != null &&
                _ambienceBedLowPass != null &&
                _survivalSource != null &&
                _itemUseSource != null &&
                _weaponFoleySource != null &&
                _uiSource != null)
            {
                return;
            }

            _ambienceSource = CreateOrGetChildSource(AmbienceChildName, bypassAllEffects: false, attachLowPass: true, out _ambienceLowPass);
            if (_ambienceLowPass != null)
            {
                _ambienceLowPass.cutoffFrequency = CurrentAmbienceCutoffHz;
                _ambienceLowPass.lowpassResonanceQ = 1.0f;
                _ambienceLowPass.enabled = _ambienceSource != null && _ambienceSource.clip != null;
            }

            _ambienceBedSource = CreateOrGetChildSource(AmbienceBedChildName, bypassAllEffects: false, attachLowPass: true, out _ambienceBedLowPass);
            if (_ambienceBedSource != null)
            {
                _ambienceBedSource.loop = false;
                _ambienceBedSource.playOnAwake = false;
                _ambienceBedSource.clip = null;
            }

            if (_ambienceBedLowPass != null)
            {
                _ambienceBedLowPass.cutoffFrequency = CurrentAmbienceCutoffHz;
                _ambienceBedLowPass.lowpassResonanceQ = 1.0f;
                _ambienceBedLowPass.enabled = _ambienceBedSource != null && (_ambienceBedSource.isPlaying || _lastAmbientBedBaseVolume > 0f);
            }

            _survivalSource = CreateOrGetChildSource(SurvivalChildName, bypassAllEffects: false, attachLowPass: false, out _);
            _itemUseSource = CreateOrGetChildSource(ItemUseChildName, bypassAllEffects: false, attachLowPass: false, out _);
            _weaponFoleySource = CreateOrGetChildSource(WeaponFoleyChildName, bypassAllEffects: false, attachLowPass: false, out _);
            _uiSource = CreateOrGetChildSource(UiChildName, bypassAllEffects: true, attachLowPass: false, out _);

            _sourcesEnsured = true;
        }

        private AudioSource CreateOrGetChildSource(
            string childName,
            bool bypassAllEffects,
            bool attachLowPass,
            out AudioLowPassFilter lowPass)
        {
            Transform existing = transform.Find(childName);
            GameObject childGo;
            bool createdNew = existing == null;
            if (createdNew)
            {
                childGo = new GameObject(childName);
                childGo.SetActive(false);
                childGo.transform.SetParent(transform, worldPositionStays: false);
            }
            else
            {
                childGo = existing.gameObject;
            }

            AudioSource src = childGo.GetComponent<AudioSource>();
            if (src == null)
            {
                src = childGo.AddComponent<AudioSource>();
            }

            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0f;
            src.volume = 0f;

            if (bypassAllEffects)
            {
                src.bypassEffects = true;
                src.bypassListenerEffects = true;
                src.bypassReverbZones = true;
            }

            lowPass = null;
            if (attachLowPass)
            {
                lowPass = childGo.GetComponent<AudioLowPassFilter>();
                if (lowPass == null)
                {
                    lowPass = childGo.AddComponent<AudioLowPassFilter>();
                }

                lowPass.enabled = false;
            }

            if (createdNew)
            {
                childGo.SetActive(true);
            }

            return src;
        }

        private static void AssignSourceGroup(AudioSource source, AudioMixer mixer, string groupName)
        {
            if (source == null)
            {
                return;
            }

            source.outputAudioMixerGroup = mixer != null
                ? AudioSettingsApplier.FindMixerGroup(mixer, groupName)
                : null;
        }

        private void EnforceSurvivalFoleySilence(bool isAlive, float hpRatio01)
        {
            if (!isAlive)
            {
                StopSourceSafe(_survivalSource);
                _survivalSourcePlayingContinuousCue = false;
                return;
            }

            SurvivalFoleyDirector director = EnsureSurvivalDirector();
            float clampedHp = SimMath.ClampFinite(hpRatio01, 0f, 1f, 1f);
            if (clampedHp > director.Config.LowHpThresholdRatio &&
                !director.IsStaminaExhausted &&
                _survivalSourcePlayingContinuousCue)
            {
                StopSourceSafe(_survivalSource);
                _survivalSourcePlayingContinuousCue = false;
            }
        }

        private static void StopSourceSafe(AudioSource source)
        {
            if (source != null && source.isPlaying)
            {
                source.Stop();
            }
        }

        private Vector3 ResolveListenerOrigin()
        {
            if (_listenerOverride != null)
            {
                return _listenerOverride.position;
            }

            // MS2-06: While spectating or dead, probe indoor/outdoor acoustics at Camera.main (where the AudioListener
            // follows the spectated teammate) instead of sticking to the dead local player corpse.
            bool preferCameraOrigin = (_coordinator != null && _coordinator.IsSpectating) ||
                                      (_player != null && _player.CameraLifeState != PlayerLifeState.Alive);
            if (preferCameraOrigin)
            {
                if (_cachedMainCamera == null || !_cachedMainCamera.isActiveAndEnabled)
                {
                    _cachedMainCamera = Camera.main;
                }

                if (_cachedMainCamera != null)
                {
                    return _cachedMainCamera.transform.position;
                }
            }

            if (_player != null)
            {
                return _player.transform.position;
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

        private static bool IsIgnoredActorCollider(Collider col)
        {
            return col.GetComponentInParent<CharacterController>() != null ||
                   col.GetComponentInParent<ThirdPersonCapsuleController>() != null ||
                   col.GetComponentInParent<CoopRemotePlayerAvatar>() != null ||
                   col.GetComponentInParent<IDamageableTarget>() != null;
        }

        private AmbientSoundscapeDirector EnsureAmbientDirector()
        {
            if (_ambientDirector == null)
            {
                _ambientDirector = new AmbientSoundscapeDirector();
            }

            return _ambientDirector;
        }

        private SurvivalFoleyDirector EnsureSurvivalDirector()
        {
            if (_survivalDirector == null)
            {
                _survivalDirector = new SurvivalFoleyDirector();
            }

            return _survivalDirector;
        }

        private ZseFoleyAndUiClipLibrary EnsureClipLibrary()
        {
            if (_clipLibrary == null)
            {
                _clipLibrary = new ZseFoleyAndUiClipLibrary();
            }

            return _clipLibrary;
        }
    }
}
