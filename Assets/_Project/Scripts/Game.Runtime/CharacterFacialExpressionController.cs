using System;
using UnityEngine;

namespace ZSE.Game.Runtime
{
    public enum FacialExpressionRole
    {
        SurvivorViktor = 0,
        Raider = 1,
        Zombie = 2,
        Howler = 3,
        Bruiser = 4
    }

    /// <summary>
    /// Zero-GC, LOD0-gated deterministic facial BlendShape controller (Blink, JawOpen, BrowAngry).
    /// Drives subtle irregular blinking for Viktor and Raiders, reactive anger brows in combat/aim/reload,
    /// and visceral scream/attack/charge/chase mouth expressions for Zombies, Howlers, and Bruisers.
    /// Zero static mutable or object fields (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    public sealed class CharacterFacialExpressionController : MonoBehaviour
    {
        public const float MaxActiveDistanceMeters = 22f;

        private const float MaxActiveDistanceSq = MaxActiveDistanceMeters * MaxActiveDistanceMeters;
        private const float WriteDeltaThreshold = 0.002f;

        private const float MinBlinkIntervalSeconds = 3.0f;
        private const float MaxBlinkIntervalSeconds = 6.0f;
        private const float BlinkCloseDurationSeconds = 0.06f;
        private const float BlinkHoldDurationSeconds = 0.03f;
        private const float BlinkOpenDurationSeconds = 0.11f;
        private const float DoubleBlinkGapSeconds = 0.08f;
        private const float DoubleBlinkChance = 0.15f;
        private const float DoubleBlinkSecondPeak = 0.90f;

        private const float JawOpenOpenRate = 14.0f;
        private const float JawOpenCloseRate = 8.0f;
        private const float BrowAngryRate = 10.0f;
        private const float ChaseBreathFrequencyRadPerSec = 2.6f;

        private const string BlendShapeBlinkName = "Blink";
        private const string BlendShapeJawOpenName = "JawOpen";
        private const string BlendShapeBrowAngryName = "BrowAngry";

        private struct FacialBlendTarget
        {
            public SkinnedMeshRenderer Renderer;
            public int BlinkIndex;
            public int JawOpenIndex;
            public int BrowAngryIndex;
            public float LastBlinkWritten;
            public float LastJawWritten;
            public float LastBrowWritten;
        }

        [SerializeField] private FacialExpressionRole _role = FacialExpressionRole.SurvivorViktor;
        [SerializeField] private Transform _visualRoot;
        [SerializeField] private Animator _animator;
        [SerializeField] private int _seed;
        [SerializeField] private bool _overrideIgnoreLodAndDistance;

        private FacialBlendTarget[] _targets = Array.Empty<FacialBlendTarget>();
        private bool _cacheBuilt;
        private LODGroup _lodGroup;
        private float _lod0ScreenHeight;
        private Camera _cachedMainCamera;
        private Camera _testCameraOverride;

        private uint _rngState;
        private bool _rngInitialized;
        private float _nextBlinkTimer = 3.5f;
        private bool _isBlinking;
        private float _blinkElapsed;
        private bool _doubleBlinkPending;
        private bool _inDoubleBlinkGap;
        private float _currentBlinkPeak = 1.0f;
        private float _breathPhase;

        private bool _isChasing;
        private bool _isAttacking;
        private bool _isScreaming;
        private bool _isCharging;
        private bool _isCombatAngry;
        private bool _isDead;
        private bool _isImmediateOverrideActive;

        public FacialExpressionRole Role => _role;
        public bool IsMimicActive { get; private set; }
        public float CurrentBlink01 { get; private set; }
        public float CurrentJawOpen01 { get; private set; }
        public float CurrentBrowAngry01 { get; private set; }
        public float NextBlinkTimerSeconds => _nextBlinkTimer;
        public int BlendShapeWriteCount { get; private set; }

        public bool OverrideIgnoreLodAndDistance
        {
            get => _overrideIgnoreLodAndDistance;
            set => _overrideIgnoreLodAndDistance = value;
        }

        private void Awake()
        {
            EnsureRngInitialized();
            EnsureCacheBuilt();
        }

        private void LateUpdate()
        {
            if (_isImmediateOverrideActive)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            if (_overrideIgnoreLodAndDistance)
            {
                EvaluateStepInternal(dt, 0f, isLod0Active: true);
                return;
            }

            Camera cam = ResolveCamera();
            bool isLod0Active = EvaluateCameraDistanceAndLod0(cam, out float distanceSq);
            EvaluateStepInternal(dt, distanceSq, isLod0Active);
        }

        public void Configure(FacialExpressionRole role, Transform visualRoot, Animator animator, int seed = 0)
        {
            _role = role;
            _visualRoot = visualRoot;
            _animator = animator;
            _seed = seed;
            _isImmediateOverrideActive = false;

            InitRngFromSeed(_seed);
            ResetBlinkCycle();
            RebuildCache();
        }

        public void SetCombatState(
            bool isChasing,
            bool isAttacking,
            bool isScreaming,
            bool isCharging,
            bool isCombatAngry,
            bool isDead)
        {
            _isChasing = isChasing;
            _isAttacking = isAttacking;
            _isScreaming = isScreaming;
            _isCharging = isCharging;
            _isCombatAngry = isCombatAngry;
            _isDead = isDead;
        }

        public void SetExpressionImmediate(float blink01, float jawOpen01, float browAngry01)
        {
            EnsureCacheBuilt();

            CurrentBlink01 = Mathf.Clamp01(blink01);
            CurrentJawOpen01 = Mathf.Clamp01(jawOpen01);
            CurrentBrowAngry01 = Mathf.Clamp01(browAngry01);
            _isImmediateOverrideActive = true;
            IsMimicActive = true;

            WriteTargets(CurrentBlink01, CurrentJawOpen01, CurrentBrowAngry01, forceWrite: true);
        }

        public void ResumeAutomatic()
        {
            _isImmediateOverrideActive = false;
        }

        public void ResetExpressions()
        {
            EnsureCacheBuilt();
            EnsureRngInitialized();

            _isImmediateOverrideActive = false;
            _isChasing = false;
            _isAttacking = false;
            _isScreaming = false;
            _isCharging = false;
            _isCombatAngry = false;
            _isDead = false;
            _breathPhase = 0f;

            CurrentBlink01 = 0f;
            CurrentJawOpen01 = 0f;
            CurrentBrowAngry01 = 0f;
            IsMimicActive = false;

            ResetBlinkCycle();
            WriteTargets(0f, 0f, 0f, forceWrite: true);
        }

        public void EvaluateStep(float dt, float distanceSq, bool isLod0Active)
        {
            _isImmediateOverrideActive = false;
            EvaluateStepInternal(dt, distanceSq, isLod0Active);
        }

        public void SetTestCameraOverride(Camera cam)
        {
            _testCameraOverride = cam;
        }

        public bool TryGetCachedBlendShapeCounts(
            out int rendererCount,
            out int blinkCount,
            out int jawCount,
            out int browCount)
        {
            EnsureCacheBuilt();

            rendererCount = _targets.Length;
            blinkCount = 0;
            jawCount = 0;
            browCount = 0;

            for (int i = 0; i < _targets.Length; i++)
            {
                if (_targets[i].BlinkIndex >= 0) blinkCount++;
                if (_targets[i].JawOpenIndex >= 0) jawCount++;
                if (_targets[i].BrowAngryIndex >= 0) browCount++;
            }

            return rendererCount > 0;
        }

        public void RebuildCache()
        {
            _cacheBuilt = true;
            Transform root = _visualRoot != null ? _visualRoot : transform;

            _lodGroup = root.GetComponentInChildren<LODGroup>(includeInactive: true);
            _lod0ScreenHeight = 0f;
            if (_lodGroup != null)
            {
                LOD[] lods = _lodGroup.GetLODs();
                if (lods != null && lods.Length > 0)
                {
                    _lod0ScreenHeight = lods[0].screenRelativeTransitionHeight;
                }
            }

            SkinnedMeshRenderer[] renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: true);
            int matchCount = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                SkinnedMeshRenderer smr = renderers[i];
                if (!IsEligibleLod0Renderer(smr))
                {
                    continue;
                }

                Mesh mesh = smr.sharedMesh;
                int blinkIdx = FindBlendShapeIndex(mesh, BlendShapeBlinkName);
                int jawIdx = FindBlendShapeIndex(mesh, BlendShapeJawOpenName);
                int browIdx = FindBlendShapeIndex(mesh, BlendShapeBrowAngryName);
                if (blinkIdx >= 0 || jawIdx >= 0 || browIdx >= 0)
                {
                    matchCount++;
                }
            }

            if (matchCount == 0)
            {
                _targets = Array.Empty<FacialBlendTarget>();
                return;
            }

            var built = new FacialBlendTarget[matchCount];
            int writeIdx = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                SkinnedMeshRenderer smr = renderers[i];
                if (!IsEligibleLod0Renderer(smr))
                {
                    continue;
                }

                Mesh mesh = smr.sharedMesh;
                int blinkIdx = FindBlendShapeIndex(mesh, BlendShapeBlinkName);
                int jawIdx = FindBlendShapeIndex(mesh, BlendShapeJawOpenName);
                int browIdx = FindBlendShapeIndex(mesh, BlendShapeBrowAngryName);
                if (blinkIdx < 0 && jawIdx < 0 && browIdx < 0)
                {
                    continue;
                }

                built[writeIdx++] = new FacialBlendTarget
                {
                    Renderer = smr,
                    BlinkIndex = blinkIdx,
                    JawOpenIndex = jawIdx,
                    BrowAngryIndex = browIdx,
                    LastBlinkWritten = -1f,
                    LastJawWritten = -1f,
                    LastBrowWritten = -1f
                };
            }

            _targets = built;
        }

        private void EnsureCacheBuilt()
        {
            if (!_cacheBuilt)
            {
                RebuildCache();
            }
        }

        private void EnsureRngInitialized()
        {
            if (!_rngInitialized)
            {
                InitRngFromSeed(_seed);
                ResetBlinkCycle();
            }
        }

        private void EvaluateStepInternal(float dt, float distanceSq, bool isLod0Active)
        {
            EnsureRngInitialized();
            EnsureCacheBuilt();

            if (!EvaluateShouldAnimate(distanceSq, isLod0Active))
            {
                IsMimicActive = false;
                return;
            }

            IsMimicActive = true;
            float clampedDt = Mathf.Max(0f, dt);

            float targetBlink = 0f;
            float targetJaw = 0f;
            float targetBrow = 0f;

            if (_role == FacialExpressionRole.SurvivorViktor || _role == FacialExpressionRole.Raider)
            {
                if (!_isDead)
                {
                    targetBlink = StepBlinkEnvelope(clampedDt);
                    targetBrow = _isCombatAngry ? 1.0f : 0.0f;
                }
                else
                {
                    _isBlinking = false;
                    _doubleBlinkPending = false;
                    _inDoubleBlinkGap = false;
                    _blinkElapsed = 0f;
                }

                CurrentBlink01 = targetBlink;
                CurrentJawOpen01 = SmoothExp(CurrentJawOpen01, targetJaw, JawOpenCloseRate, clampedDt);
                CurrentBrowAngry01 = SmoothExp(CurrentBrowAngry01, targetBrow, BrowAngryRate, clampedDt);
            }
            else
            {
                if (!_isDead)
                {
                    if (_isScreaming)
                    {
                        targetJaw = 1.0f;
                        targetBrow = 1.0f;
                    }
                    else if (_isAttacking || _isCharging)
                    {
                        targetJaw = 0.75f;
                        targetBrow = 1.0f;
                    }
                    else if (_isChasing)
                    {
                        _breathPhase += clampedDt * ChaseBreathFrequencyRadPerSec;
                        if (_breathPhase > Mathf.PI * 2f)
                        {
                            _breathPhase -= Mathf.PI * 2f;
                        }

                        targetJaw = 0.225f + (0.075f * Mathf.Sin(_breathPhase));
                        targetBrow = 0.85f;
                    }
                    else
                    {
                        targetJaw = 0.0f;
                        targetBrow = 0.0f;
                    }
                }

                float jawRate = targetJaw >= CurrentJawOpen01 ? JawOpenOpenRate : JawOpenCloseRate;
                CurrentBlink01 = SmoothExp(CurrentBlink01, 0f, JawOpenOpenRate, clampedDt);
                CurrentJawOpen01 = SmoothExp(CurrentJawOpen01, targetJaw, jawRate, clampedDt);
                CurrentBrowAngry01 = SmoothExp(CurrentBrowAngry01, targetBrow, BrowAngryRate, clampedDt);
            }

            WriteTargets(CurrentBlink01, CurrentJawOpen01, CurrentBrowAngry01, forceWrite: false);
        }

        private bool EvaluateShouldAnimate(float distanceSq, bool isLod0Active)
        {
            if (!_overrideIgnoreLodAndDistance)
            {
                if (distanceSq > MaxActiveDistanceSq || !isLod0Active)
                {
                    return false;
                }
            }

            for (int i = 0; i < _targets.Length; i++)
            {
                SkinnedMeshRenderer smr = _targets[i].Renderer;
                if (smr != null && smr.enabled && smr.gameObject.activeInHierarchy)
                {
                    return true;
                }
            }

            return false;
        }

        private Camera ResolveCamera()
        {
            if (_testCameraOverride != null)
            {
                return _testCameraOverride;
            }

            if (_cachedMainCamera == null || !_cachedMainCamera.isActiveAndEnabled)
            {
                _cachedMainCamera = Camera.main;
            }

            return _cachedMainCamera;
        }

        private bool EvaluateCameraDistanceAndLod0(Camera cam, out float distanceSq)
        {
            if (cam == null)
            {
                distanceSq = 0f;
                return true;
            }

            Transform refTransform = _lodGroup != null
                ? _lodGroup.transform
                : (_visualRoot != null ? _visualRoot : transform);
            Vector3 refPos = _lodGroup != null
                ? refTransform.TransformPoint(_lodGroup.localReferencePoint)
                : refTransform.position;
            distanceSq = (cam.transform.position - refPos).sqrMagnitude;

            if (_lodGroup == null || _lod0ScreenHeight <= 0f)
            {
                return true;
            }

            Vector3 lossy = refTransform.lossyScale;
            float maxScale = Mathf.Max(Mathf.Abs(lossy.x), Mathf.Max(Mathf.Abs(lossy.y), Mathf.Abs(lossy.z)));
            float worldSize = _lodGroup.size * maxScale;
            float screenHeight;
            if (cam.orthographic)
            {
                screenHeight = worldSize / Mathf.Max(0.0001f, cam.orthographicSize * 2f);
            }
            else
            {
                float halfFovRad = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
                float dist = Mathf.Sqrt(Mathf.Max(0.0001f, distanceSq));
                screenHeight = worldSize / Mathf.Max(0.0001f, 2f * dist * Mathf.Tan(halfFovRad));
            }

            screenHeight *= Mathf.Max(0.01f, QualitySettings.lodBias);
            return screenHeight >= _lod0ScreenHeight;
        }

        private float StepBlinkEnvelope(float dt)
        {
            if (!_isBlinking)
            {
                _nextBlinkTimer -= dt;
                if (_nextBlinkTimer <= 0f)
                {
                    _isBlinking = true;
                    _inDoubleBlinkGap = false;
                    _blinkElapsed = 0f;
                    _currentBlinkPeak = 1.0f;
                    _doubleBlinkPending = NextFloat01() < DoubleBlinkChance;
                }

                return 0f;
            }

            _blinkElapsed += dt;
            if (_inDoubleBlinkGap)
            {
                if (_blinkElapsed >= DoubleBlinkGapSeconds)
                {
                    _inDoubleBlinkGap = false;
                    _blinkElapsed = 0f;
                    _currentBlinkPeak = DoubleBlinkSecondPeak;
                }

                return 0f;
            }

            float closeEnd = BlinkCloseDurationSeconds;
            float holdEnd = closeEnd + BlinkHoldDurationSeconds;
            float openEnd = holdEnd + BlinkOpenDurationSeconds;

            if (_blinkElapsed < closeEnd)
            {
                float t = _blinkElapsed / BlinkCloseDurationSeconds;
                return Mathf.SmoothStep(0f, 1f, t) * _currentBlinkPeak;
            }

            if (_blinkElapsed < holdEnd)
            {
                return _currentBlinkPeak;
            }

            if (_blinkElapsed < openEnd)
            {
                float t = (_blinkElapsed - holdEnd) / BlinkOpenDurationSeconds;
                return Mathf.SmoothStep(1f, 0f, t) * _currentBlinkPeak;
            }

            if (_doubleBlinkPending)
            {
                _doubleBlinkPending = false;
                _inDoubleBlinkGap = true;
                _blinkElapsed = 0f;
                return 0f;
            }

            _isBlinking = false;
            _blinkElapsed = 0f;
            _nextBlinkTimer = NextBlinkIntervalSeconds();
            return 0f;
        }

        private void WriteTargets(float blink01, float jawOpen01, float browAngry01, bool forceWrite)
        {
            for (int i = 0; i < _targets.Length; i++)
            {
                SkinnedMeshRenderer smr = _targets[i].Renderer;
                if (smr == null)
                {
                    continue;
                }

                if (_targets[i].BlinkIndex >= 0 &&
                    (forceWrite || Mathf.Abs(blink01 - _targets[i].LastBlinkWritten) > WriteDeltaThreshold))
                {
                    smr.SetBlendShapeWeight(_targets[i].BlinkIndex, blink01 * 100f);
                    _targets[i].LastBlinkWritten = blink01;
                    BlendShapeWriteCount++;
                }

                if (_targets[i].JawOpenIndex >= 0 &&
                    (forceWrite || Mathf.Abs(jawOpen01 - _targets[i].LastJawWritten) > WriteDeltaThreshold))
                {
                    smr.SetBlendShapeWeight(_targets[i].JawOpenIndex, jawOpen01 * 100f);
                    _targets[i].LastJawWritten = jawOpen01;
                    BlendShapeWriteCount++;
                }

                if (_targets[i].BrowAngryIndex >= 0 &&
                    (forceWrite || Mathf.Abs(browAngry01 - _targets[i].LastBrowWritten) > WriteDeltaThreshold))
                {
                    smr.SetBlendShapeWeight(_targets[i].BrowAngryIndex, browAngry01 * 100f);
                    _targets[i].LastBrowWritten = browAngry01;
                    BlendShapeWriteCount++;
                }
            }
        }

        private static float SmoothExp(float current, float target, float rate, float dt)
        {
            if (dt <= 0f)
            {
                return current;
            }

            float alpha = 1f - Mathf.Exp(-rate * dt);
            float next = Mathf.Lerp(current, target, alpha);
            if (Mathf.Abs(target - next) < 0.0005f)
            {
                return target;
            }

            return next;
        }

        private static bool IsEligibleLod0Renderer(SkinnedMeshRenderer smr)
        {
            if (smr == null || smr.sharedMesh == null)
            {
                return false;
            }

            string rName = smr.name;
            if (rName.EndsWith("_LOD1", StringComparison.OrdinalIgnoreCase) ||
                rName.EndsWith("_LOD2", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return true;
        }

        private static int FindBlendShapeIndex(Mesh mesh, string targetName)
        {
            if (mesh == null || string.IsNullOrEmpty(targetName))
            {
                return -1;
            }

            int exact = mesh.GetBlendShapeIndex(targetName);
            if (exact >= 0)
            {
                return exact;
            }

            int count = mesh.blendShapeCount;
            for (int i = 0; i < count; i++)
            {
                if (string.Equals(mesh.GetBlendShapeName(i), targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }

        private void InitRngFromSeed(int seed)
        {
            uint state = unchecked((uint)seed * 0x9E3779B9u) ^ 0xA341316Cu;
            if (state == 0u)
            {
                state = 0x6D2B79F5u;
            }

            _rngState = state;
            _rngInitialized = true;
            // Warm up one step so adjacent seeds spread cleanly across [3.0, 6.0]s.
            NextUInt();
        }

        private void ResetBlinkCycle()
        {
            _isBlinking = false;
            _inDoubleBlinkGap = false;
            _doubleBlinkPending = false;
            _blinkElapsed = 0f;
            _currentBlinkPeak = 1.0f;
            _nextBlinkTimer = NextBlinkIntervalSeconds();
        }

        private float NextBlinkIntervalSeconds()
        {
            return MinBlinkIntervalSeconds + (NextFloat01() * (MaxBlinkIntervalSeconds - MinBlinkIntervalSeconds));
        }

        private float NextFloat01()
        {
            return (NextUInt() & 0x00FFFFFFu) / 16777216.0f;
        }

        private uint NextUInt()
        {
            uint x = _rngState;
            if (x == 0u)
            {
                x = 0x6D2B79F5u;
            }

            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _rngState = x;
            return x;
        }
    }
}
