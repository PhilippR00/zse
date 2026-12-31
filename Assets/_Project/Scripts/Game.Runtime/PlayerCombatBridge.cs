using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using Unity.Netcode;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Host-authoritative combat bridge connecting Unity physics/visuals to pure-C# <see cref="PlayerCombatState"/>,
    /// <see cref="WeaponCatalogConfig"/>, and the shared <see cref="NoiseEventBus"/>.
    /// Supports dynamic swapping of all 7 melee/firearm viewmodels, modular attachment mounting onto
    /// Anchor_Muzzle / Anchor_Optic / Anchor_Mag / Anchor_Rail, strict ShadowCastingMode.Off (BUG-012),
    /// smooth Right-Click ADS (pivot + FOV), weapon-specific recoil/spread, and zero-GC multi-pellet hitscan.
    /// </summary>
    public sealed class PlayerCombatBridge : MonoBehaviour
    {
        [SerializeField] private TextAsset _combatConfigJson;
        [SerializeField] private TextAsset _weaponsConfigJson;
        [SerializeField] private float _muzzleHeight = 1.60f;
        [SerializeField] private float _tracerDurationSeconds = 0.10f;
        [SerializeField] private Transform _attackOriginOverride;
        [SerializeField] private Transform _weaponPivot;
        [SerializeField] private GameObject _meleeWeaponModel;
        [SerializeField] private GameObject _firearmWeaponModel;
        [SerializeField] private GameObject _muzzleFlashObject;
        [SerializeField] private Transform _muzzleTip;

        [Header("ADS & Weapon Feel")]
        [SerializeField] private Vector3 _weaponPivotAdsLocalPos = new Vector3(0.06f, -0.155f, 0.36f);
        [SerializeField] private Vector3 _weaponPivotOpticAdsOffset = new Vector3(0.0f, -0.018f, 0.02f);
        [SerializeField] private float _adsBlendSpeed = 9.5f;
        [SerializeField] private float _defaultBaseFov = 68f;
        [SerializeField] private float _adsZoomDropDegrees = 14f;
        [SerializeField] private float _opticAdsZoomDropDegrees = 18f;

        private const int MaxTracerPoolSize = 8;
        private const float BaseMeleeSwingDuration = 0.24f;
        private const float BaseRecoilDuration = 0.11f;

        private CombatAndNoiseConfig _config;
        private WeaponCatalogConfig _weaponCatalog;
        private PlayerCombatState _combatState;
        private NoiseEventBus _noiseBus;
        private RaidAuthorityNetworkState _boundNetAuth;

        private readonly Dictionary<string, GameObject> _weaponPrefabOverrides =
            new Dictionary<string, GameObject>(StringComparer.Ordinal);
        private readonly Dictionary<WeaponAttachmentFlags, GameObject> _attachmentPrefabOverrides =
            new Dictionary<WeaponAttachmentFlags, GameObject>();
        private readonly Dictionary<WeaponAttachmentFlags, GameObject> _mountedModsByFlag =
            new Dictionary<WeaponAttachmentFlags, GameObject>();
        private struct MeleeTargetCandidate
        {
            public IDamageableTarget Target;
            public ulong FriendlyFireClientId;
            public bool IsFriendlyFire;
            public float FlatDistance;
            public Vector3 HitPoint;
        }

        // Issue #92: sized for 11 colliders per enemy (root torso + HeadHitbox + 10 bone hitboxes) in dense hordes.
        private readonly Collider[] _meleeOverlapBuffer = new Collider[192];
        private readonly RaycastHit[] _meleeLosBuffer = new RaycastHit[32];
        private readonly List<MeleeTargetCandidate> _meleeCandidatesScratch = new List<MeleeTargetCandidate>(8);
        private readonly HashSet<IDamageableTarget> _meleeSeenTargetsScratch = new HashSet<IDamageableTarget>();
        private readonly RaycastHit[] _firearmRaycastBuffer = new RaycastHit[64];
        private readonly Vector3[] _tracerPathBuffer = new Vector3[64];
        private readonly CombatTracerPresenter[] _tracerPool = new CombatTracerPresenter[MaxTracerPoolSize];
        private int _tracerPoolCursor;

        private GameObject _dynamicMeleeInstance;
        private GameObject _dynamicFirearmInstance;
        private FpWeaponArmsController _fpArmsController;
        private MaterialPropertyBlock _weaponWearMpb;
        private string _loadedMeleeWeaponId = string.Empty;
        private string _loadedFirearmWeaponId = string.Empty;
        private WeaponAttachmentFlags _mountedAttachmentFlags = WeaponAttachmentFlags.None;
        private Transform _activeMuzzleTip;

        private Vector3 _weaponPivotBaseLocalPos = new Vector3(0.28f, -0.24f, 0.50f);
        private Quaternion _weaponPivotBaseLocalRot = Quaternion.identity;
        private Vector3 _computedAdsPivotLocalPos = new Vector3(0.06f, -0.155f, 0.36f);
        private bool _hasComputedAdsPivotLocalPos;
        private float _meleeSwingTimer;
        private float _activeMeleeSwingDuration = BaseMeleeSwingDuration;
        private float _meleeHitStopRemaining;
        private float _meleeBounceTimer;
        private Vector3 _meleeSwingFrozenOffset;
        private Quaternion _meleeSwingFrozenRot = Quaternion.identity;
        private float _barrelHeat01;
        private float _afterSmokeTimer;
        private float _kickYawSign = 1f;
        private float _recoilTimer;
        private float _activeRecoilDuration = BaseRecoilDuration;
        private float _activeRecoilScale = 1.0f;
        private ZseCombatAndWorldVfx _cachedVfx;
        private ZseProceduralAudio _cachedAudio;
        private ZseAmbientAndFoleyController _cachedAmbientAndFoley;
        private readonly FpWeaponMotionState _weaponMotionState = new FpWeaponMotionState();
        private readonly WeaponSwayAndBreathState _swayState = new WeaponSwayAndBreathState();
        private WeaponSwayStepResult _lastSwayResult = new WeaponSwayStepResult(0f, 0f, 0f, 1f, false, false, false, false, false);
        private float _itemUseLowerBlend01;
        private bool _isItemUseActive;
        private bool? _breathHoldOverrideForTests;
        private bool _externalIsBleeding;
        private float _externalHpRatio01 = 1f;
        private float _bobPhase;
        private bool _isMovingForBob;
        private bool _isSprintingForBob;
        private bool _hasPendingClientWeaponSwitch;
        private ActiveWeaponSlot _pendingClientWeaponSlot;
        private byte _pendingClientSlotIndex = 2;
        private float _pendingClientWeaponSwitchDeadline;
        private bool _hasPendingClientFireMode;
        private WeaponFireMode _pendingClientFireMode;
        private float _pendingClientFireModeDeadline;
        private float _clientAutoFireCooldown;
        private int _clientBurstShotsRemaining;
        private bool _viewmodelsAllowed = true;
        private bool _unarmedPunchNextLeft;
        private bool _unarmedPunchActiveLeft;
        private float _unarmedIdlePhase;
        private float _unarmedStridePhase;
        private float _unarmedMoveBlend01;
        private float _unarmedSprintBlend01;
        private float _unarmedCrouchBlend01;

        private bool? _adsInputOverride;
        private bool? _crouchOverrideForTest;
        private InputHoldToggleMode _adsMode = InputHoldToggleMode.Hold;
        private bool _adsToggleActive;
        private float _cameraBobIntensity = GameplaySettingsState.DefaultCameraBobIntensity;
        private float _adsBlend01;
        private bool _isAdsActive;
        private float _baseFov = 68f;
        private bool _baseFovCaptured;
        private bool _hasConfiguredBaseFov;
        private float _configuredBaseFov = GameSettingsState.DefaultFieldOfView;
        private Camera _cachedMainCamera;
        private CinemachineCamera _cachedCinemachineCamera;
        private bool _searchedCameraRefs;
        private ThirdPersonCapsuleController _cachedPlayerController;
        private RaidInventoryOverlayController _cachedInventoryOverlay;
        private bool _searchedUiRefs;
        private int _shotSequence;
        private byte _actionEventSeq;
        private byte _actionEventKind;

        public CombatAndNoiseConfig Config => _config;
        public WeaponCatalogConfig WeaponCatalog => _weaponCatalog;
        public PlayerCombatState CombatState => _combatState;
        public NoiseEventBus NoiseBus => _noiseBus;

        public string ActiveMeleeWeaponId => _combatState != null ? _combatState.ActiveMeleeWeaponId : "melee_crowbar";
        public string ActiveFirearmWeaponId => _combatState != null ? _combatState.ActiveFirearmWeaponId : "gun_pistol_9mm";
        public WeaponAttachmentFlags ActiveFirearmAttachments => _combatState != null ? _combatState.ActiveFirearmAttachments : WeaponAttachmentFlags.None;

        public WeaponStatsSnapshot ActiveMeleeStats => _combatState != null
            ? _combatState.GetWeaponStatsSnapshot(ActiveWeaponSlot.Melee)
            : WeaponStatsSnapshot.FromCombatConfig(_config ?? CombatAndNoiseConfig.Default(), ActiveWeaponSlot.Melee);

        public WeaponStatsSnapshot ActiveFirearmStats => _combatState != null
            ? _combatState.GetWeaponStatsSnapshot(ActiveWeaponSlot.Firearm)
            : WeaponStatsSnapshot.FromCombatConfig(_config ?? CombatAndNoiseConfig.Default(), ActiveWeaponSlot.Firearm);

        public WeaponStatsSnapshot ActiveWeaponStats => _combatState != null
            ? (_combatState.ActiveSlot == ActiveWeaponSlot.Firearm
                ? ActiveFirearmStats
                : (_combatState.ActiveSlot == ActiveWeaponSlot.Unarmed
                    ? _combatState.GetWeaponStatsSnapshot(ActiveWeaponSlot.Unarmed)
                    : ActiveMeleeStats))
            : ActiveMeleeStats;

        public WeaponFireMode ActiveFireMode => _combatState != null ? _combatState.ActiveFireMode : WeaponFireMode.Semi;
        public bool CanToggleFireMode => _combatState != null && _combatState.CanToggleFireMode;
        public bool IsAimingDownSights => _isAdsActive;
        public float AdsBlend01 => _adsBlend01;
        public float BaseCameraFov => _baseFov;
        public float TargetAdsFov => ComputeTargetAdsFov();
        public float ActiveAdsZoomSensitivityScale
        {
            get
            {
                if (_adsBlend01 <= 0.001f)
                {
                    return 1.0f;
                }

                float baseHalfRad = Mathf.Max(20f, _baseFov) * 0.5f * Mathf.Deg2Rad;
                float curHalfRad = Mathf.Clamp(CurrentCameraFov, 1f, 170f) * 0.5f * Mathf.Deg2Rad;
                float baseTan = Mathf.Tan(baseHalfRad);
                if (baseTan <= 0.0001f)
                {
                    return 1.0f;
                }

                return Mathf.Clamp(Mathf.Tan(curHalfRad) / baseTan, 0.15f, 1.0f);
            }
        }
        public bool IsCrouchingForCombat
        {
            get
            {
                if (_crouchOverrideForTest.HasValue)
                {
                    return _crouchOverrideForTest.Value;
                }

                if (_cachedPlayerController == null && !_searchedUiRefs)
                {
                    _cachedPlayerController = GetComponent<ThirdPersonCapsuleController>();
                }

                return _cachedPlayerController != null && _cachedPlayerController.IsCrouching;
            }
        }
        public bool IsAirborne { get; private set; }
        public InputHoldToggleMode AdsMode => _adsMode;
        public float CameraBobIntensity => _cameraBobIntensity;
        public float CurrentCameraFov
        {
            get
            {
                if (_cachedCinemachineCamera != null)
                {
                    return _cachedCinemachineCamera.Lens.FieldOfView;
                }

                if (_cachedMainCamera != null)
                {
                    return _cachedMainCamera.fieldOfView;
                }

                return Mathf.Lerp(_baseFov, ComputeTargetAdsFov(), _adsBlend01);
            }
        }

        public bool IsTacticalLightEquippedAndActive =>
            _combatState != null &&
            _combatState.HasFirearm &&
            _combatState.ActiveSlot == ActiveWeaponSlot.Firearm &&
            ActiveFirearmStats.HasTacticalLight;

        public float ActiveTacticalLightRangeMultiplier =>
            IsTacticalLightEquippedAndActive ? ActiveFirearmStats.TacticalLightRangeMultiplier : 1.0f;

        public float ActiveTacticalLightDrainMultiplier =>
            IsTacticalLightEquippedAndActive ? ActiveFirearmStats.TacticalLightDrainMultiplier : 1.0f;

        public GameObject ActiveMeleeViewModel =>
            _dynamicMeleeInstance != null ? _dynamicMeleeInstance : _meleeWeaponModel;

        public GameObject ActiveFirearmViewModel =>
            _dynamicFirearmInstance != null ? _dynamicFirearmInstance : _firearmWeaponModel;

        public Transform ActiveWeaponPivot => _weaponPivot;
        public FpWeaponArmsController FpArmsController => _fpArmsController;
        public FpWeaponMotionState WeaponMotionState => _weaponMotionState;
        public bool IsDrawingWeapon => _weaponMotionState.IsDrawing;
        public bool EnforceDrawFireGuard
        {
            get => _weaponMotionState.EnforceDrawFireGuard;
            set => _weaponMotionState.EnforceDrawFireGuard = value;
        }
        public float ItemUseLowerBlend01 => _itemUseLowerBlend01;
        public bool IsItemUseActive => _isItemUseActive;
        public WeaponSwayAndBreathState SwayAndBreathState => _swayState;
        public WeaponSwayStepResult LastSwayResult => _lastSwayResult;
        public bool IsHoldingBreath => _lastSwayResult.IsHoldingBreath;
        public bool IsBreathExhausted => _lastSwayResult.IsExhaustedRecovering;
        public float BreathRatio01 => _lastSwayResult.BreathRatio01;
        public bool ShouldShowBreathHud => _lastSwayResult.ShouldShowBreathHud;
        public int ReloadStageAudioPlayCount { get; private set; }
        public WeaponReloadFoleyStage LastPlayedReloadStage { get; private set; }

        public void CompleteWeaponDrawImmediately()
        {
            bool needsSwap = _weaponMotionState.IsDrawing && !_weaponMotionState.HasSwappedVisualModelThisSwitch;
            _weaponMotionState.Reset();
            if (needsSwap)
            {
                SyncWeaponVisuals();
            }
        }

        public void SetItemUseActive(bool isUsingItem)
        {
            _isItemUseActive = isUsingItem;
            if (isUsingItem)
            {
                _adsBlend01 = 0f;
                _isAdsActive = false;
                _adsToggleActive = false;
                _clientBurstShotsRemaining = 0;
                _combatState?.CancelActiveReload();
            }
        }

        public void SetBreathHoldInputOverrideForTests(bool? holdBreath)
        {
            _breathHoldOverrideForTests = holdBreath;
        }

        public void SetExternalSwayContext(bool isBleeding, float hpRatio01)
        {
            _externalIsBleeding = isBleeding;
            _externalHpRatio01 = (float.IsNaN(hpRatio01) || float.IsInfinity(hpRatio01))
                ? 1f
                : Mathf.Clamp01(hpRatio01);
        }

        public void PlayReloadStageAudioFromNetwork(WeaponReloadFoleyStage stage, int variantIndex = 0)
        {
            PlayReloadStageAudioInternal(stage, variantIndex);
        }

        public Vector3 ApplySwayToAimDirection(Vector3 baseAimDirection)
        {
            Vector3 dir = baseAimDirection.sqrMagnitude > 0.0001f ? baseAimDirection.normalized : transform.forward;
            if (_adsBlend01 <= 0.001f ||
                _combatState == null ||
                _combatState.ActiveSlot != ActiveWeaponSlot.Firearm ||
                !_combatState.HasFirearm)
            {
                return dir;
            }

            float pitch = _lastSwayResult.PitchOffsetDegrees;
            float yaw = _lastSwayResult.YawOffsetDegrees;
            if (Mathf.Abs(pitch) <= 0.0001f && Mathf.Abs(yaw) <= 0.0001f)
            {
                return dir;
            }

            Transform basis = _weaponPivot != null && _weaponPivot.parent != null ? _weaponPivot.parent : transform;
            Vector3 localDir = basis.InverseTransformDirection(dir);
            Vector3 swayedLocal = Quaternion.Euler(pitch, yaw, 0f) * localDir;
            return basis.TransformDirection(swayedLocal).normalized;
        }

        /// <summary>
        /// BUG-066: Hides or restores both the active weapon pivot and the First-Person arms rig
        /// (e.g., when a Co-op client extracts or enters Spectator mode).
        /// </summary>
        public void SetFirstPersonViewmodelsVisible(bool visible)
        {
            _viewmodelsAllowed = visible;
            if (_weaponPivot != null)
            {
                _weaponPivot.gameObject.SetActive(visible);
            }

            if (_fpArmsController != null)
            {
                _fpArmsController.SetArmsVisible(visible && _fpArmsController.HasBoundPose);
            }
        }
        public Vector3 ActiveMuzzleWorldPosition => ResolveMuzzleWorldPosition();
        public float LastMuzzleFlashScale { get; private set; } = 1.0f;
        public bool LastFireWasSuppressed { get; private set; }
        public int LastShotPelletCount { get; private set; }
        public CombatHitZone LastHitZone { get; private set; }
        public IDamageableTarget LastKilledTarget { get; private set; }
        public bool LastKillWasHeadshot { get; private set; }
        public Vector3 LastImpactPoint { get; private set; }
        public CombatSurfaceType LastImpactSurface { get; private set; }
        public float LastMeleeHitStopSeconds { get; private set; }
        public float BarrelHeat01 => _barrelHeat01;
        public bool HasActiveMeleeTracer => false;
        public byte CurrentActionEventSeq => _actionEventSeq;
        public byte CurrentActionEventKind => _actionEventKind;

        public void RecordActionEvent(byte eventKind)
        {
            _actionEventKind = eventKind;
            unchecked
            {
                _actionEventSeq++;
            }
        }

        public bool IsAuthority
        {
            get
            {
                if (_boundNetAuth != null && _boundNetAuth.IsSpawned)
                {
                    return _boundNetAuth.IsServer;
                }

                NetworkManager nm = NetworkManager.Singleton;
                return nm == null || !nm.IsListening || nm.IsServer;
            }
        }

        public void BindNetworkAuthority(RaidAuthorityNetworkState netAuth)
        {
            _boundNetAuth = netAuth;
        }

        private RaidGameCoordinator _friendlyFireAuthority;

        /// <summary>
        /// Issue #37: Binds the Host-authoritative coordinator so the Host's own shots/swings can hit Co-op teammates
        /// (friendly fire). The local player is never a candidate (no self-damage).
        /// </summary>
        public void BindFriendlyFireAuthority(RaidGameCoordinator coordinator)
        {
            _friendlyFireAuthority = coordinator;
        }

        private bool TryResolveHostFriendlyFireRay(Vector3 origin, Vector3 direction, float maxDistance, out ulong targetClientId, out float distance)
        {
            targetClientId = ulong.MaxValue;
            distance = float.PositiveInfinity;
            return _friendlyFireAuthority != null &&
                   _friendlyFireAuthority.TryResolveFriendlyFireRay(
                       _friendlyFireAuthority.LocalClientId,
                       origin,
                       direction,
                       maxDistance,
                       out targetClientId,
                       out distance);
        }

        private RaidAuthorityNetworkState ResolveClientNetAuth()
        {
            if (_boundNetAuth != null)
            {
                return _boundNetAuth;
            }

            return FindAnyObjectByType<RaidAuthorityNetworkState>();
        }

        public event Action<AttackAttemptResult, bool, bool> AttackResolved;
        public event Action<CombatImpactEvent> ImpactResolved;
        public event Action<int> PlayerDamaged;
        public event Action PlayerDied;
        public event Action TargetKilled;
        public event Action WeaponStateChanged;
        public event Action<WeaponFireMode> FireModeChanged;

        private void Awake()
        {
            EnsureInitialized();

            if (_weaponPivot != null)
            {
                _weaponPivotBaseLocalPos = _weaponPivot.localPosition;
                _weaponPivotBaseLocalRot = _weaponPivot.localRotation;

                // Auto-resolve legacy static placeholder models on WeaponPivot so they never linger beside dynamic v2 viewmodels
                if (_meleeWeaponModel == null)
                {
                    Transform legacyMelee = FindDescendantByName(_weaponPivot, "MeleeModel_Crowbar");
                    if (legacyMelee != null) _meleeWeaponModel = legacyMelee.gameObject;
                }
                if (_firearmWeaponModel == null)
                {
                    Transform legacyFirearm = FindDescendantByName(_weaponPivot, "FirearmModel_Pistol");
                    if (legacyFirearm != null) _firearmWeaponModel = legacyFirearm.gameObject;
                }
            }

            _activeMuzzleTip = _muzzleTip;
            DisableViewmodelShadowCasting();
            SyncWeaponVisuals();
        }

        private void OnEnable()
        {
            ZseGameApp app = ZseGameApp.Instance;
            if (app != null)
            {
                app.SettingsChanged -= HandleGameSettingsChanged;
                app.SettingsChanged += HandleGameSettingsChanged;
                ApplyGameplayAndDisplaySettings(app.GameSettings);
            }
        }

        private void OnDisable()
        {
            ZseGameApp app = ZseGameApp.Instance;
            if (app != null)
            {
                app.SettingsChanged -= HandleGameSettingsChanged;
            }
        }

        private void HandleGameSettingsChanged(GameSettingsState settings)
        {
            ApplyGameplayAndDisplaySettings(settings);
        }

        public void ApplyGameplayAndDisplaySettings(GameSettingsState settings)
        {
            if (settings == null)
            {
                return;
            }

            SetBaseFieldOfView(settings.FieldOfView);
            if (settings.Controls != null)
            {
                _adsMode = settings.Controls.AdsMode;
                if (_adsMode == InputHoldToggleMode.Hold)
                {
                    _adsToggleActive = false;
                }
            }

            if (settings.Gameplay != null)
            {
                _cameraBobIntensity = GameplaySettingsState.ClampCameraBob(settings.Gameplay.CameraBobIntensity);
            }
        }

        public void SetBaseFieldOfView(float fovDegrees)
        {
            _configuredBaseFov = GameSettingsState.ClampFieldOfView(fovDegrees);
            _hasConfiguredBaseFov = true;
            _baseFov = _configuredBaseFov;
            _baseFovCaptured = true;
            EnsureCameraAndUiReferences();
            ApplyCameraFov(Mathf.Lerp(_baseFov, ComputeTargetAdsFov(), _adsBlend01));
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            for (int i = 0; i < _tracerPool.Length; i++)
            {
                _tracerPool[i]?.Tick(dt);
            }

            if (_muzzleFlashObject != null && _muzzleFlashObject.activeSelf)
            {
                _muzzleFlashObject.SetActive(false);
            }

            if (_barrelHeat01 > 0f)
            {
                _barrelHeat01 = CombatImpactRules.StepBarrelHeat(_barrelHeat01, dt, 0, 0f, out bool shouldEmitAfterSmoke);
                if (shouldEmitAfterSmoke)
                {
                    _afterSmokeTimer += dt;
                    if (_afterSmokeTimer >= 0.10f)
                    {
                        _afterSmokeTimer = 0f;
                        ZseCombatAndWorldVfx vfx = ZseCombatAndWorldVfx.FindOrResolve(ref _cachedVfx);
                        if (vfx != null && _combatState != null && _combatState.HasFirearm && _combatState.ActiveSlot == ActiveWeaponSlot.Firearm)
                        {
                            vfx.EmitBarrelAfterSmoke(ResolveMuzzleWorldPosition(), Vector3.up, _barrelHeat01);
                        }
                    }
                }
                else
                {
                    _afterSmokeTimer = 0f;
                }
            }
            else
            {
                _afterSmokeTimer = 0f;
            }

            _weaponMotionState.Tick(dt);
            if (_weaponMotionState.ShouldSwapVisualModel)
            {
                _weaponMotionState.ConsumeSwapSignal();
                SyncWeaponVisuals();
                ZseAmbientAndFoleyController foley = ResolveAmbientAndFoley();
                if (foley != null)
                {
                    foley.PlayWeaponEquip(_weaponMotionState.IsCurrentSwitchHeavy);
                }
                else
                {
                    ResolveAudio()?.PlayReloadClick();
                }
            }

            _itemUseLowerBlend01 = ItemUseMovementRules.StepWeaponLowerBlend(_itemUseLowerBlend01, _isItemUseActive, dt);

            UpdateAimDownSights(dt);
            StepWeaponSwayAndBreath(dt);
            UpdateWeaponAnimation(dt);
        }

        private void LateUpdate()
        {
            if (_fpArmsController != null && _fpArmsController.IsArmsVisible)
            {
                // R6-07: Pass current ADS blend without triggering a duplicate IK solve;
                // FpWeaponArmsController ([DefaultExecutionOrder(50)]) solves once after camera & weapon LateUpdate.
                _fpArmsController.SetAdsBlend(_adsBlend01);
            }
        }

        public void DisableViewmodelShadowCasting()
        {
            DisableRendererShadows(_weaponPivot);
            if (_meleeWeaponModel != null) DisableRendererShadows(_meleeWeaponModel.transform);
            if (_firearmWeaponModel != null) DisableRendererShadows(_firearmWeaponModel.transform);
            if (_dynamicMeleeInstance != null) DisableRendererShadows(_dynamicMeleeInstance.transform);
            if (_dynamicFirearmInstance != null) DisableRendererShadows(_dynamicFirearmInstance.transform);
            if (_muzzleFlashObject != null) DisableRendererShadows(_muzzleFlashObject.transform);

            foreach (KeyValuePair<WeaponAttachmentFlags, GameObject> kvp in _mountedModsByFlag)
            {
                if (kvp.Value != null)
                {
                    DisableRendererShadows(kvp.Value.transform);
                }
            }
        }

        private static void DisableRendererShadows(Transform root)
        {
            if (root == null) return;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(includeInactive: true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                if (r.shadowCastingMode != ShadowCastingMode.Off)
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                }
                if (r.renderingLayerMask != ZseRenderingLayers.FirstPersonViewmodelMask)
                {
                    r.renderingLayerMask = ZseRenderingLayers.FirstPersonViewmodelMask;
                }
            }
        }

        public void BindSharedNoiseBus(NoiseEventBus sharedBus)
        {
            _noiseBus = sharedBus ?? new NoiseEventBus();
        }

        public void ConfigureWeaponCatalog(WeaponCatalogConfig weaponCatalog)
        {
            EnsureInitialized();
            _weaponCatalog = weaponCatalog ?? WeaponCatalogConfig.Default();
        }

        public void RegisterWeaponPrefabOverride(string weaponId, GameObject prefab)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                return;
            }

            string key = weaponId.Trim();
            if (prefab == null)
            {
                _weaponPrefabOverrides.Remove(key);
            }
            else
            {
                _weaponPrefabOverrides[key] = prefab;
            }

            if (string.Equals(_loadedMeleeWeaponId, key, StringComparison.Ordinal))
            {
                _loadedMeleeWeaponId = string.Empty;
            }

            if (string.Equals(_loadedFirearmWeaponId, key, StringComparison.Ordinal))
            {
                _loadedFirearmWeaponId = string.Empty;
            }
        }

        public void RegisterAttachmentPrefabOverride(WeaponAttachmentFlags flag, GameObject prefab)
        {
            if (flag == WeaponAttachmentFlags.None)
            {
                return;
            }

            if (prefab == null)
            {
                _attachmentPrefabOverrides.Remove(flag);
            }
            else
            {
                _attachmentPrefabOverrides[flag] = prefab;
            }

            _mountedAttachmentFlags &= ~flag;
        }

        public void SetAimDownSightsInput(bool? overrideAiming)
        {
            _adsInputOverride = overrideAiming;
        }

        public void SetCrouchOverrideForTest(bool? crouching) => _crouchOverrideForTest = crouching;

        public float GetCurrentSpreadDegrees()
        {
            EnsureInitialized();
            return _combatState.GetEffectiveSpreadDegrees(_adsBlend01, IsCrouchingForCombat, IsAirborne);
        }

        public float GetCurrentRecoilScale()
        {
            EnsureInitialized();
            return _combatState.GetEffectiveRecoilScale(_adsBlend01, IsCrouchingForCombat);
        }

        public void InitializeForRaid(
            ActiveRaidLoadout loadout,
            string ammoItemId,
            PlayerProgressionModifiers progressionModifiers = null)
        {
            InitializeForRaid(loadout, ammoItemId, progressionModifiers, _weaponCatalog);
        }

        public void InitializeForRaid(
            ActiveRaidLoadout loadout,
            string ammoItemId,
            PlayerProgressionModifiers progressionModifiers,
            WeaponCatalogConfig weaponCatalog)
        {
            EnsureInitialized();
            if (weaponCatalog != null)
            {
                _weaponCatalog = weaponCatalog;
            }

            _combatState.ResetFromRaidLoadout(loadout, ammoItemId, _weaponCatalog, progressionModifiers);
            _combatState.ApplyProgressionModifiers(progressionModifiers);
            ResetTransientCombatTimers();
            SyncWeaponVisuals();
        }

        public void InitializeForLoadoutSelection(
            LoadoutSelection selection,
            PlayerProgressionModifiers progressionModifiers = null,
            WeaponCatalogConfig weaponCatalog = null)
        {
            EnsureInitialized();
            if (weaponCatalog != null)
            {
                _weaponCatalog = weaponCatalog;
            }

            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var tempLoadout = new ActiveRaidLoadout(
                selection.TakeMelee ? selection.MeleeWeaponId : string.Empty,
                selection.TakeFirearm ? selection.FirearmWeaponId : string.Empty,
                itemsCfg.SecureContainerCapacity,
                itemsCfg,
                itemsCfg.BackpackGridWidth,
                itemsCfg.BackpackGridHeight,
                itemsCfg.SecureGridWidth,
                itemsCfg.SecureGridHeight,
                selection.AmmoItemId,
                selection.FirearmAttachments);

            if (selection.AmmoCount > 0 && !string.IsNullOrWhiteSpace(tempLoadout.AmmoItemId))
            {
                tempLoadout.TryAddInitialBackpackItem(tempLoadout.AmmoItemId, selection.AmmoCount);
            }

            InitializeForRaid(tempLoadout, tempLoadout.AmmoItemId, progressionModifiers, _weaponCatalog);
        }

        public void EquipWeaponsAndAttachments(
            string meleeWeaponId,
            string firearmWeaponId,
            WeaponAttachmentFlags attachments,
            int totalAmmo = 30,
            bool switchToFirearm = true)
        {
            EnsureInitialized();
            bool hasMelee = !string.IsNullOrWhiteSpace(meleeWeaponId);
            bool hasFirearm = !string.IsNullOrWhiteSpace(firearmWeaponId);
            string resolvedAmmoId = "ammo_9mm";
            if (hasFirearm && _weaponCatalog.TryGetWeapon(firearmWeaponId.Trim(), out WeaponDefinition firearmDef) &&
                !string.IsNullOrWhiteSpace(firearmDef.AmmoItemId))
            {
                resolvedAmmoId = firearmDef.AmmoItemId;
            }

            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var loadout = new ActiveRaidLoadout(
                hasMelee ? meleeWeaponId.Trim() : string.Empty,
                hasFirearm ? firearmWeaponId.Trim() : string.Empty,
                itemsCfg.SecureContainerCapacity,
                itemsCfg,
                itemsCfg.BackpackGridWidth,
                itemsCfg.BackpackGridHeight,
                itemsCfg.SecureGridWidth,
                itemsCfg.SecureGridHeight,
                resolvedAmmoId,
                attachments);

            if (hasFirearm && totalAmmo > 0)
            {
                loadout.TryAddInitialBackpackItem(resolvedAmmoId, totalAmmo);
            }

            PlayerProgressionModifiers currentMods = _combatState.ProgressionModifiers;
            InitializeForRaid(loadout, resolvedAmmoId, currentMods, _weaponCatalog);

            if (switchToFirearm && hasFirearm)
            {
                RequestSwitchWeapon(ActiveWeaponSlot.Firearm);
            }
            else if (hasMelee)
            {
                RequestSwitchWeapon(ActiveWeaponSlot.Melee);
            }
        }

        /// <summary>
        /// Live in-raid weapon swap (BUG-045): switches active Melee or Firearm stats, mag/reserve ammo,
        /// first-person viewmodel & attachments WITHOUT resetting HP, stamina, or infection.
        /// </summary>
        public void SwapActiveWeaponInRaid(
            ActiveRaidLoadout loadout,
            ActiveWeaponSlot swappedSlot,
            bool switchToSwappedSlot = true)
        {
            EnsureInitialized();
            if (loadout == null)
            {
                return;
            }

            _combatState.SwapActiveWeaponInRaid(loadout, swappedSlot, _weaponCatalog, switchToSwappedSlot);
            _weaponMotionState.Reset();
            _clientBurstShotsRemaining = 0;
            _clientAutoFireCooldown = 0f;
            _hasPendingClientFireMode = false;
            _adsBlend01 = 0f;
            _isAdsActive = false;
            SyncWeaponVisuals();
        }

        public void SwapWeaponInLoadoutSlot(
            ActiveRaidLoadout loadout,
            int slotIndex,
            bool switchToSwappedSlot = true)
        {
            EnsureInitialized();
            if (loadout == null)
            {
                return;
            }

            _combatState.SwapWeaponInLoadoutSlot(loadout, slotIndex, _weaponCatalog, switchToSwappedSlot);
            _weaponMotionState.Reset();
            _clientBurstShotsRemaining = 0;
            _clientAutoFireCooldown = 0f;
            _hasPendingClientFireMode = false;
            _adsBlend01 = 0f;
            _isAdsActive = false;
            _adsToggleActive = false;
            SyncWeaponVisuals();
        }

        /// <summary>
        /// Issue #212: Swaps or moves Slot 1 and Slot 2 weapons on the live combat state and syncs visuals cleanly.
        /// </summary>
        public void SwapWeaponSlots(ActiveRaidLoadout loadout, bool followActiveWeapon = true)
        {
            EnsureInitialized();
            if (loadout == null)
            {
                return;
            }

            _combatState.SwapWeaponSlots(loadout, _weaponCatalog, followActiveWeapon);
            _weaponMotionState.Reset();
            _clientBurstShotsRemaining = 0;
            _clientAutoFireCooldown = 0f;
            _hasPendingClientFireMode = false;
            _adsBlend01 = 0f;
            _isAdsActive = false;
            _adsToggleActive = false;
            SyncWeaponVisuals();
        }

        /// <summary>
        /// Issue #199: Switches to general weapon slot 0 (Slot 1), 1 (Slot 2), or 2 (Unarmed/Fists).
        /// </summary>
        public bool RequestSwitchWeaponSlot(int slotIndex, bool animateDraw = false)
        {
            EnsureInitialized();
            int prevIdx = _combatState.ActiveSlotIndex;
            ActiveWeaponSlot previousSlot = _combatState.ActiveSlot;
            if (!IsAuthority)
            {
                RaidAuthorityNetworkState netAuth = ResolveClientNetAuth();
                if (netAuth != null && netAuth.IsSpawned && _combatState.SwitchToLoadoutSlot(slotIndex))
                {
                    byte rpcSlot = (byte)Mathf.Clamp(_combatState.ActiveSlotIndex, 0, 2);
                    netAuth.RequestClientWeaponSwitchServerRpc(rpcSlot);
                    _hasPendingClientWeaponSwitch = true;
                    _pendingClientWeaponSlot = _combatState.ActiveSlot;
                    _pendingClientSlotIndex = rpcSlot;
                    _pendingClientWeaponSwitchDeadline = Time.unscaledTime + 0.45f;
                    _clientBurstShotsRemaining = 0;
                    _clientAutoFireCooldown = 0f;
                    if (_combatState.ActiveSlot != ActiveWeaponSlot.Firearm)
                    {
                        _adsBlend01 = 0f;
                        _isAdsActive = false;
                        _adsToggleActive = false;
                    }

                    if (animateDraw && prevIdx != _combatState.ActiveSlotIndex)
                    {
                        BeginWeaponSwitchAnimation(previousSlot, _combatState.ActiveSlot);
                        WeaponStateChanged?.Invoke();
                    }
                    else
                    {
                        _weaponMotionState.Reset();
                        SyncWeaponVisuals();
                    }

                    return true;
                }

                return false;
            }

            if (!_combatState.SwitchToLoadoutSlot(slotIndex))
            {
                return false;
            }

            if (_combatState.ActiveSlot != ActiveWeaponSlot.Firearm)
            {
                _adsBlend01 = 0f;
                _isAdsActive = false;
                _adsToggleActive = false;
            }

            if (animateDraw && prevIdx != _combatState.ActiveSlotIndex)
            {
                BeginWeaponSwitchAnimation(previousSlot, _combatState.ActiveSlot);
                WeaponStateChanged?.Invoke();
            }
            else
            {
                _weaponMotionState.Reset();
                SyncWeaponVisuals();
            }

            return true;
        }

        /// <summary>
        /// Issue #199: Cycles through equipped weapons (Slot 1 / Slot 2) and automatically includes Fists
        /// when no melee weapon is equipped (e.g. 2 firearms).
        /// </summary>
        public bool RequestCycleWeaponSlot(int delta, bool animateDraw = true)
        {
            EnsureInitialized();
            if (_combatState == null || _combatState.IsDead || delta == 0)
            {
                return false;
            }

            var available = new List<int>(3);
            if (_combatState.HasSlot1Weapon) available.Add(0);
            if (_combatState.HasSlot2Weapon) available.Add(1);
            if (_combatState.HasUnarmedFistsFallback || available.Count == 0) available.Add(2);
            if (available.Count <= 1)
            {
                return RequestSwitchWeaponSlot(available[0], animateDraw);
            }

            int curIdx = available.IndexOf(_combatState.ActiveSlotIndex);
            if (curIdx < 0) curIdx = 0;
            int step = delta > 0 ? 1 : -1;
            int nextSlot = available[(curIdx + step + available.Count) % available.Count];
            return RequestSwitchWeaponSlot(nextSlot, animateDraw);
        }

        /// <summary>
        /// Issue #111: Forces full 3D attachment, ADS sight-pivot, VerticalGrip-IK, muzzle tip,
        /// tactical light, and HUD refresh after attaching/detaching/swapping a mod on the active firearm
        /// (even when the FirearmWeaponId itself did not change).
        /// </summary>
        public void RefreshActiveFirearmAttachmentsAfterModding()
        {
            EnsureInitialized();
            _hasComputedAdsPivotLocalPos = false;
            _clientBurstShotsRemaining = 0;
            ClearMountedAttachments();
            SyncWeaponVisuals();
            UpdateAimDownSights(0f);
        }

        public void ApplyProgressionModifiers(PlayerProgressionModifiers modifiers)
        {
            EnsureInitialized();
            _combatState.ApplyProgressionModifiers(modifiers);
        }

        public bool TickLocomotionAndTimers(double deltaSeconds, bool isMoving, bool wantsSprint, bool isGrounded = true)
        {
            EnsureInitialized();
            IsAirborne = !isGrounded;
            if (!IsAuthority)
            {
                // Issue #38: Client predicts the shared leg-stamina sprint rule (drain + hysteresis + jump cooldown)
                // instead of only checking "stamina > 5" against a never-draining Host value; Host snapshot stays authoritative.
                float dt = (float)Math.Max(0.0, double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) ? 0.0 : deltaSeconds);
                if (_clientAutoFireCooldown > 0f)
                {
                    _clientAutoFireCooldown = Mathf.Max(0f, _clientAutoFireCooldown - dt);
                }

                _isMovingForBob = isMoving;
                _isSprintingForBob = _combatState.TickLocomotionPrediction(deltaSeconds, isMoving, wantsSprint, isGrounded);
                return _isSprintingForBob;
            }

            Vector3 pos = transform.position;
            bool sprinting = _combatState.Tick(
                deltaSeconds,
                isMoving,
                wantsSprint,
                new SimVector3(pos.x, pos.y, pos.z),
                _noiseBus,
                IsCrouchingForCombat,
                isGrounded);
            _isMovingForBob = isMoving;
            _isSprintingForBob = sprinting;
            return sprinting;
        }

        public bool TryRequestJump()
        {
            EnsureInitialized();
            if (ItemUseMovementRules.AreCombatActionsBlocked(_isItemUseActive))
            {
                return false;
            }

            Vector3 footPos = ResolveFootWorldPosition();

            if (!IsAuthority)
            {
                if (!_combatState.TryJumpPrediction())
                {
                    return false;
                }

                IsAirborne = true;
                RaidAuthorityNetworkState netAuth = ResolveClientNetAuth();
                if (netAuth != null && netAuth.IsSpawned)
                {
                    netAuth.SubmitClientJumpServerRpc(footPos);
                }

                ResolveAudio()?.PlayJumpTakeoff();
                return true;
            }

            if (!_combatState.TryJump(new SimVector3(footPos.x, footPos.y, footPos.z), _noiseBus))
            {
                return false;
            }

            IsAirborne = true;
            ResolveAudio()?.PlayJumpTakeoff();
            if (_boundNetAuth != null && _boundNetAuth.IsSpawned && _boundNetAuth.IsServer)
            {
                _boundNetAuth.BroadcastWorldJumpAudioAsHost(footPos);
            }

            return true;
        }

        public void NotifyLanded(float impactSpeedMps)
        {
            EnsureInitialized();
            IsAirborne = false;

            if (float.IsNaN(impactSpeedMps) || float.IsInfinity(impactSpeedMps) ||
                impactSpeedMps < LegStaminaRules.MinLandNoiseImpactSpeedMps)
            {
                return;
            }

            Vector3 footPos = ResolveFootWorldPosition();
            if (!IsAuthority)
            {
                if (_combatState.IsDead)
                {
                    return;
                }

                RaidAuthorityNetworkState netAuth = ResolveClientNetAuth();
                if (netAuth != null && netAuth.IsSpawned)
                {
                    netAuth.SubmitClientLandedServerRpc(footPos, impactSpeedMps);
                }

                ResolveAudio()?.PlayLand(impactSpeedMps);
                return;
            }

            if (_combatState.NotifyLanded(new SimVector3(footPos.x, footPos.y, footPos.z), impactSpeedMps, _noiseBus))
            {
                ResolveAudio()?.PlayLand(impactSpeedMps);
                if (_boundNetAuth != null && _boundNetAuth.IsSpawned && _boundNetAuth.IsServer)
                {
                    _boundNetAuth.BroadcastWorldLandAudioAsHost(footPos, impactSpeedMps);
                }
            }
        }

        private Vector3 ResolveFootWorldPosition()
        {
            if (_cachedPlayerController == null)
            {
                _cachedPlayerController = GetComponent<ThirdPersonCapsuleController>();
            }

            return _cachedPlayerController != null ? _cachedPlayerController.FootWorldPosition : transform.position;
        }

        public ActiveWeaponSlot ResolveEffectiveReplicatedWeaponSlot(ActiveWeaponSlot hostReplicatedSlot)
        {
            if (!_hasPendingClientWeaponSwitch)
            {
                return hostReplicatedSlot;
            }

            if (hostReplicatedSlot == _pendingClientWeaponSlot || Time.unscaledTime >= _pendingClientWeaponSwitchDeadline)
            {
                _hasPendingClientWeaponSwitch = false;
                return hostReplicatedSlot;
            }

            return _pendingClientWeaponSlot;
        }

        public byte ResolveEffectiveReplicatedSlotIndex(byte hostReplicatedSlotIndex)
        {
            if (!_hasPendingClientWeaponSwitch)
            {
                return hostReplicatedSlotIndex;
            }

            if (hostReplicatedSlotIndex == _pendingClientSlotIndex || Time.unscaledTime >= _pendingClientWeaponSwitchDeadline)
            {
                _hasPendingClientWeaponSwitch = false;
                return hostReplicatedSlotIndex;
            }

            return _pendingClientSlotIndex;
        }

        public WeaponFireMode ResolveEffectiveReplicatedFireMode(WeaponFireMode hostMode)
        {
            if (!_hasPendingClientFireMode)
            {
                return hostMode;
            }

            if (hostMode == _pendingClientFireMode || Time.unscaledTime >= _pendingClientFireModeDeadline)
            {
                _hasPendingClientFireMode = false;
                return hostMode;
            }

            return _pendingClientFireMode;
        }

        public bool RequestCycleFireMode()
        {
            EnsureInitialized();
            if (ItemUseMovementRules.AreCombatActionsBlocked(_isItemUseActive) || !_weaponMotionState.CanFireOrAds)
            {
                return false;
            }
            if (!IsAuthority)
            {
                if (!_combatState.CanToggleFireMode)
                {
                    return false;
                }

                RaidAuthorityNetworkState netAuth = ResolveClientNetAuth();
                if (netAuth == null || !netAuth.IsSpawned)
                {
                    return false;
                }

                if (!_combatState.TryCycleFireMode())
                {
                    return false;
                }

                netAuth.RequestClientCycleFireModeServerRpc();
                _hasPendingClientFireMode = true;
                _pendingClientFireMode = _combatState.ActiveFireMode;
                _pendingClientFireModeDeadline = Time.unscaledTime + 0.45f;
                _clientBurstShotsRemaining = 0;
                FireModeChanged?.Invoke(_combatState.ActiveFireMode);
                WeaponStateChanged?.Invoke();
                return true;
            }

            if (!_combatState.TryCycleFireMode())
            {
                return false;
            }

            FireModeChanged?.Invoke(_combatState.ActiveFireMode);
            WeaponStateChanged?.Invoke();
            return true;
        }

        public void HandleAttackInput(Vector3 aimDirection, bool triggerPressedThisFrame, bool triggerHeld)
        {
            EnsureInitialized();
            if (ItemUseMovementRules.AreCombatActionsBlocked(_isItemUseActive) || !_weaponMotionState.CanFireOrAds)
            {
                _clientBurstShotsRemaining = 0;
                return;
            }

            if (IsAuthority)
            {
                if (_combatState.ShouldAttemptFire(triggerPressedThisFrame, triggerHeld))
                {
                    RequestAttack(aimDirection);
                }

                return;
            }

            if (_combatState.IsDead || (_combatState.IsReloading && !_combatState.CanInterruptReloadToFire))
            {
                _clientBurstShotsRemaining = 0;
                return;
            }

            if (_combatState.ActiveSlot != ActiveWeaponSlot.Firearm || !_combatState.HasFirearm)
            {
                _clientBurstShotsRemaining = 0;
                if (triggerPressedThisFrame)
                {
                    RequestAttack(aimDirection);
                }

                return;
            }

            WeaponStatsSnapshot stats = ActiveFirearmStats;
            WeaponFireMode mode = stats.NormalizeFireMode(_combatState.ActiveFireMode);

            if (_combatState.AmmoInMagazine <= 0)
            {
                _clientBurstShotsRemaining = 0;
                if (triggerPressedThisFrame)
                {
                    RequestAttack(aimDirection);
                }

                return;
            }

            if (_clientBurstShotsRemaining > 0)
            {
                if (_clientAutoFireCooldown <= 0f)
                {
                    RequestAttack(aimDirection);
                    _clientBurstShotsRemaining--;
                    _clientAutoFireCooldown = _clientBurstShotsRemaining > 0
                        ? stats.BurstShotIntervalSeconds
                        : stats.BurstCooldownSeconds;
                }

                return;
            }

            if (mode == WeaponFireMode.FullAuto)
            {
                if ((triggerPressedThisFrame || triggerHeld) && _clientAutoFireCooldown <= 0f)
                {
                    RequestAttack(aimDirection);
                    _clientAutoFireCooldown = stats.GetEffectiveCooldownSeconds(WeaponFireMode.FullAuto);
                }
            }
            else if (mode == WeaponFireMode.Burst)
            {
                if (triggerPressedThisFrame && _clientAutoFireCooldown <= 0f)
                {
                    RequestAttack(aimDirection);
                    int shotsAvailable = Math.Min(stats.BurstCount, _combatState.AmmoInMagazine);
                    _clientBurstShotsRemaining = Math.Max(0, shotsAvailable - 1);
                    _clientAutoFireCooldown = _clientBurstShotsRemaining > 0
                        ? stats.BurstShotIntervalSeconds
                        : stats.BurstCooldownSeconds;
                }
            }
            else if (triggerPressedThisFrame && _clientAutoFireCooldown <= 0f)
            {
                RequestAttack(aimDirection);
                _clientAutoFireCooldown = stats.GetEffectiveCooldownSeconds(WeaponFireMode.Semi);
            }
        }

        public bool RequestSwitchWeapon(ActiveWeaponSlot slot, bool animateDraw = false)
        {
            EnsureInitialized();
            ActiveWeaponSlot previousSlot = _combatState.ActiveSlot;
            if (!IsAuthority)
            {
                RaidAuthorityNetworkState netAuth = ResolveClientNetAuth();
                if (netAuth != null && netAuth.IsSpawned)
                {
                    if (_combatState.SwitchWeapon(slot))
                    {
                        byte slotIdx = (byte)Mathf.Clamp(_combatState.ActiveSlotIndex, 0, 2);
                        netAuth.RequestClientWeaponSwitchServerRpc(slotIdx);
                        // BUG-062: Protect optimistic client switch against stale 1-frame snapshot snap-back
                        _hasPendingClientWeaponSwitch = true;
                        _pendingClientWeaponSlot = slot;
                        _pendingClientSlotIndex = slotIdx;
                        _pendingClientWeaponSwitchDeadline = Time.unscaledTime + 0.45f;
                        _clientBurstShotsRemaining = 0;
                        _clientAutoFireCooldown = 0f;
                        if (slot != ActiveWeaponSlot.Firearm)
                        {
                            _adsBlend01 = 0f;
                            _isAdsActive = false;
                            _adsToggleActive = false;
                        }

                        ActiveWeaponSlot resolvedClientSlot = _combatState.ActiveSlot;
                        if (animateDraw && previousSlot != resolvedClientSlot)
                        {
                            BeginWeaponSwitchAnimation(previousSlot, resolvedClientSlot);
                            WeaponStateChanged?.Invoke();
                        }
                        else
                        {
                            _weaponMotionState.Reset();
                            SyncWeaponVisuals();
                        }

                        return true;
                    }
                }
                return false;
            }

            bool switched = _combatState.SwitchWeapon(slot);
            if (switched)
            {
                if (slot != ActiveWeaponSlot.Firearm)
                {
                    _adsBlend01 = 0f;
                    _isAdsActive = false;
                    _adsToggleActive = false;
                }

                ActiveWeaponSlot resolvedHostSlot = _combatState.ActiveSlot;
                if (animateDraw && previousSlot != resolvedHostSlot)
                {
                    BeginWeaponSwitchAnimation(previousSlot, resolvedHostSlot);
                    WeaponStateChanged?.Invoke();
                }
                else
                {
                    _weaponMotionState.Reset();
                    SyncWeaponVisuals();
                }
            }

            return switched;
        }

        private void BeginWeaponSwitchAnimation(ActiveWeaponSlot fromSlot, ActiveWeaponSlot toSlot)
        {
            _meleeSwingTimer = 0f;
            _meleeHitStopRemaining = 0f;
            _recoilTimer = 0f;

            string targetWeaponId = toSlot == ActiveWeaponSlot.Firearm
                ? _combatState.ActiveFirearmWeaponId
                : (toSlot == ActiveWeaponSlot.Melee ? _combatState.ActiveMeleeWeaponId : string.Empty);
            WeaponStatsSnapshot targetStats = toSlot == ActiveWeaponSlot.Firearm
                ? ActiveFirearmStats
                : ActiveMeleeStats;
            WeaponClass targetClass = toSlot == ActiveWeaponSlot.Unarmed ? WeaponClass.None : targetStats.WeaponClass;
            float targetWeightKg = toSlot == ActiveWeaponSlot.Unarmed ? 0.5f : targetStats.WeightKg;

            _weaponMotionState.BeginWeaponSwitch(fromSlot, toSlot, targetWeaponId, targetClass, targetWeightKg);
        }

        public bool RequestReload()
        {
            EnsureInitialized();
            if (ItemUseMovementRules.AreCombatActionsBlocked(_isItemUseActive) || !_weaponMotionState.CanFireOrAds)
            {
                return false;
            }

            if (!IsAuthority)
            {
                // MS3-09: Only send reload RPC and drop ADS/burst when the active firearm can actually reload.
                if (_combatState.IsDead ||
                    _combatState.ActiveSlot != ActiveWeaponSlot.Firearm ||
                    _combatState.IsReloading ||
                    _combatState.AmmoInReserve <= 0 ||
                    _combatState.AmmoInMagazine >= _combatState.ActiveFirearmMagazineCapacity)
                {
                    return false;
                }

                RaidAuthorityNetworkState netAuth = ResolveClientNetAuth();
                if (netAuth != null && netAuth.IsSpawned)
                {
                    netAuth.RequestClientReloadServerRpc();
                    _clientBurstShotsRemaining = 0;
                    _clientAutoFireCooldown = 0f;
                    _adsBlend01 = 0f;
                    _isAdsActive = false;
                    _adsToggleActive = false;
                    return true;
                }
                return false;
            }

            bool started = _combatState.TryStartReload();
            if (started)
            {
                _adsBlend01 = 0f;
                _isAdsActive = false;
                _adsToggleActive = false;
                if (ResolveAmbientAndFoley() == null)
                {
                    ResolveAudio()?.PlayReloadClick();
                }
            }

            return started;
        }

        public static bool HasMeleeLineOfSight(
            Vector3 origin,
            Vector3 targetPoint,
            Transform ignoredAttackerRoot,
            IDamageableTarget ignoredTarget,
            RaycastHit[] hitBuffer)
        {
            if (hitBuffer == null || hitBuffer.Length == 0)
            {
                return true;
            }

            Vector3 delta = targetPoint - origin;
            float dist = delta.magnitude;
            if (dist <= 0.05f)
            {
                return true;
            }

            int hitCount = Physics.RaycastNonAlloc(
                origin,
                delta / dist,
                hitBuffer,
                dist,
                ZsePhysicsLayers.BallisticRaycastMask,
                QueryTriggerInteraction.Ignore);

            float maxBlockDist = dist - 0.02f;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = hitBuffer[i];
                if (hit.distance >= maxBlockDist || hit.collider == null)
                {
                    continue;
                }

                Transform ht = hit.collider.transform;
                if (ignoredAttackerRoot != null && (ht == ignoredAttackerRoot || ht.IsChildOf(ignoredAttackerRoot)))
                {
                    continue;
                }

                IDamageableTarget hitTarget = hit.collider.GetComponentInParent<IDamageableTarget>();
                if (hitTarget != null)
                {
                    continue;
                }

                if (hit.collider.GetComponentInParent<CoopRemotePlayerAvatar>() != null ||
                    hit.collider.GetComponentInParent<ThirdPersonCapsuleController>() != null)
                {
                    continue;
                }

                return false;
            }

            return true;
        }

        public static bool HasAnyMeleeLineOfSight(
            Vector3 origin,
            IDamageableTarget target,
            Vector3 primaryPoint,
            Transform ignoredAttackerRoot,
            RaycastHit[] hitBuffer)
        {
            if (HasMeleeLineOfSight(origin, primaryPoint, ignoredAttackerRoot, target, hitBuffer))
            {
                return true;
            }

            if (target == null)
            {
                return false;
            }

            Vector3 upperChest = target.WorldPosition + (Vector3.up * 1.38f);
            if (HasMeleeLineOfSight(origin, upperChest, ignoredAttackerRoot, target, hitBuffer))
            {
                return true;
            }

            return HasMeleeLineOfSight(origin, target.HeadWorldPosition, ignoredAttackerRoot, target, hitBuffer);
        }

        public static Vector3 GetClosestColliderPoint(Collider col, Vector3 point)
        {
            if (col == null)
            {
                return point;
            }

            if (col is BoxCollider || col is SphereCollider || col is CapsuleCollider ||
                (col is MeshCollider meshCol && meshCol.convex))
            {
                return col.ClosestPoint(point);
            }

            return col.bounds.ClosestPoint(point);
        }

        public bool HasLivingTargetInMeleeRange(out float closestDistance)
        {
            EnsureInitialized();
            closestDistance = float.MaxValue;

            if (_combatState.ActiveSlot == ActiveWeaponSlot.Firearm)
            {
                return false;
            }

            float range = _combatState.ActiveSlot == ActiveWeaponSlot.Melee
                ? ActiveMeleeStats.RangeMeters
                : 1.9f;
            float minFacingDot = _combatState.ActiveSlot == ActiveWeaponSlot.Melee
                ? ActiveMeleeStats.MeleeArcMinDot
                : CoopFriendlyFireRules.MeleeMinFacingDot;

            Vector3 origin = _attackOriginOverride != null
                ? _attackOriginOverride.position
                : transform.position + (Vector3.up * _muzzleHeight);
            Vector3 forward = transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            forward.Normalize();

            ThirdPersonCapsuleController cc = _cachedPlayerController != null ? _cachedPlayerController : GetComponent<ThirdPersonCapsuleController>();
            Vector3 attackerFootPos = cc != null ? cc.FootWorldPosition : transform.position;
            var simPos = new SimVector3(attackerFootPos.x, attackerFootPos.y, attackerFootPos.z);
            var simFwd = new SimVector3(forward.x, 0f, forward.z);

            Vector3 center = attackerFootPos + (Vector3.up * 1.15f);
            int hitCount = Physics.OverlapSphereNonAlloc(center, range + 0.85f, _meleeOverlapBuffer, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            bool found = false;
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _meleeOverlapBuffer[i];
                if (col == null || col.transform == transform || col.transform.IsChildOf(transform))
                {
                    continue;
                }

                IDamageableTarget target = col.GetComponentInParent<IDamageableTarget>();
                if (target == null || !target.IsAlive)
                {
                    continue;
                }

                Vector3 targetPos = target.WorldPosition;
                Vector3 closestPt = GetClosestColliderPoint(col, center);
                var simClosestPt = new SimVector3(closestPt.x, closestPt.y, closestPt.z);
                var simTargetPos = new SimVector3(targetPos.x, targetPos.y, targetPos.z);
                if (!CombatImpactRules.IsWithinMeleeSurfaceRange(
                        simPos,
                        simFwd,
                        range,
                        simClosestPt,
                        simTargetPos,
                        targetPos.y,
                        minFacingDot,
                        out float dist))
                {
                    continue;
                }

                if (!HasAnyMeleeLineOfSight(origin, target, targetPos + (Vector3.up * 1.15f), transform, _meleeLosBuffer))
                {
                    continue;
                }

                found = true;
                if (dist < closestDistance)
                {
                    closestDistance = dist;
                }
            }

            return found;
        }

        public AttackAttemptResult RequestAttack(Vector3 aimDirection)
        {
            EnsureInitialized();
            if (ItemUseMovementRules.AreCombatActionsBlocked(_isItemUseActive) || !_weaponMotionState.CanFireOrAds)
            {
                return new AttackAttemptResult(false, _combatState.ActiveSlot, 0, 0f, default, AttackFailureReason.WeaponNotEquipped);
            }

            if (!IsAuthority)
            {
                RaidAuthorityNetworkState netAuth = ResolveClientNetAuth();
                if (netAuth != null && netAuth.IsSpawned)
                {
                    Vector3 clientDir = aimDirection.sqrMagnitude > 0.0001f ? aimDirection.normalized : transform.forward;
                    if (_combatState.ActiveSlot == ActiveWeaponSlot.Firearm && _combatState.HasFirearm)
                    {
                        clientDir = ApplySwayToAimDirection(clientDir);
                    }

                    Vector3 clientOrigin = ResolveAttackOriginWorldPosition();
                    byte slotIdx = (byte)Mathf.Clamp(_combatState.ActiveSlotIndex, 0, 2);
                    netAuth.RequestClientAttackServerRpc(clientOrigin, clientDir, slotIdx);
                    return new AttackAttemptResult(true, _combatState.ActiveSlot, 0, ActiveWeaponStats.RangeMeters, default, AttackFailureReason.None);
                }

                return new AttackAttemptResult(false, _combatState.ActiveSlot, 0, 0f, default, AttackFailureReason.Dead);
            }

            Vector3 dir = aimDirection.sqrMagnitude > 0.0001f ? aimDirection.normalized : transform.forward;
            if (_combatState.ActiveSlot == ActiveWeaponSlot.Firearm && _combatState.HasFirearm)
            {
                dir = ApplySwayToAimDirection(dir);
            }

            Vector3 origin = ResolveAttackOriginWorldPosition();
            var simOrigin = new SimVector3(origin.x, origin.y, origin.z);

            bool isCrouching = IsCrouchingForCombat;
            AttackAttemptResult result = _combatState.TryAttack(simOrigin, _noiseBus, isCrouching);
            if (!result.Succeeded)
            {
                AttackResolved?.Invoke(result, false, false);
                return result;
            }

            bool hitTarget;
            bool killedTarget;
            if (result.WeaponSlot == ActiveWeaponSlot.Firearm)
            {
                WeaponStatsSnapshot firearmStats = ActiveFirearmStats;
                CombatWeaponFeelProfile profile = CombatImpactRules.GetWeaponFeelProfile(firearmStats.WeaponId, firearmStats.Attachments);
                _activeRecoilScale = _combatState.GetEffectiveRecoilScale(_adsBlend01, isCrouching);
                _activeRecoilDuration = BaseRecoilDuration * Mathf.Clamp(firearmStats.RecoilScale, 0.75f, 1.75f);
                _recoilTimer = _activeRecoilDuration;

                LastFireWasSuppressed = firearmStats.IsSuppressed;
                LastShotPelletCount = result.PelletCount;
                LastMuzzleFlashScale = firearmStats.IsSuppressed
                    ? Mathf.Min(0.35f, profile.MuzzleFlashScale)
                    : Mathf.Max(1.0f, profile.MuzzleFlashScale);

                if (_muzzleFlashObject != null)
                {
                    _muzzleFlashObject.SetActive(false);
                }

                _barrelHeat01 = CombatImpactRules.StepBarrelHeat(_barrelHeat01, 0f, 1, profile.HeatPerShot, out _);
                TriggerMuzzleFireVfx(dir, firearmStats, result.PelletCount, isFirstPerson: true);
                ApplyWeaponCameraKick(profile, isCrouching, strengthMultiplier: 1.0f);

                // Play the local gunshot BEFORE impact hit/zombie vocals on a dedicated priority-0 voice pool,
                // capturing the fired weapon's exact stats (dual-slot safe) and deduplicating HandleAttackResolved.
                ZseProceduralAudio shotAudio = ResolveAudio();
                if (shotAudio != null && shotAudio.isActiveAndEnabled)
                {
                    shotAudio.EnsureCombatBound(this);
                    shotAudio.PlayLocalFirearmShot(
                        firearmStats.WeaponId,
                        firearmStats.IsSuppressed,
                        markPendingAttackEvent: shotAudio.IsSubscribedToCombat(this));
                }

                hitTarget = ResolveFirearmHit(origin, dir, result, firearmStats, profile, out killedTarget);
                RecordActionEvent(1);
            }
            else
            {
                bool isUnarmed = _combatState != null && _combatState.ActiveSlot == ActiveWeaponSlot.Unarmed;
                _activeMeleeSwingDuration = isUnarmed
                    ? 0.28f
                    : ResolveMeleeSwingDuration(ActiveMeleeStats.WeaponId);
                _meleeSwingTimer = _activeMeleeSwingDuration;
                if (isUnarmed)
                {
                    _unarmedPunchActiveLeft = _unarmedPunchNextLeft;
                    _unarmedPunchNextLeft = !_unarmedPunchNextLeft;
                }
                LastFireWasSuppressed = false;
                LastShotPelletCount = 1;
                hitTarget = ResolveMeleeHit(origin, dir, result, out killedTarget);
                RecordActionEvent(2);
            }

            AttackResolved?.Invoke(result, hitTarget, killedTarget);
            return result;
        }

        /// <summary>
        /// BUG-052: Plays authoritative combat VFX, recoil/swing animation, animated tracer, and fires AttackResolved
        /// (for ZseProceduralAudio + Hitmarker) on a remote Co-op client when the Host confirms a shot/swing/reload.
        /// </summary>
        public void PlayClientReplicatedCombatFeedback(
            byte feedbackKind,
            byte weaponSlot,
            bool hitTarget,
            bool killedTarget,
            Vector3 impactPoint)
        {
            PlayClientReplicatedCombatFeedback(
                feedbackKind,
                weaponSlot,
                hitTarget,
                killedTarget,
                impactPoint,
                Vector3.up,
                hitTarget ? CombatSurfaceType.Flesh : CombatSurfaceType.None,
                CombatHitZone.Body,
                hitEnvironment: false);
        }

        public void PlayClientReplicatedCombatFeedback(
            byte feedbackKind,
            byte weaponSlot,
            bool hitTarget,
            bool killedTarget,
            Vector3 impactPoint,
            Vector3 impactNormal,
            CombatSurfaceType surfaceType,
            CombatHitZone hitZone,
            bool hitEnvironment)
        {
            EnsureInitialized();
            if (feedbackKind == 1)
            {
                // Reload confirmed by host
                _clientBurstShotsRemaining = 0;
                _clientAutoFireCooldown = 0f;
                _adsBlend01 = 0f;
                _isAdsActive = false;
                return;
            }

            if (feedbackKind != 0)
            {
                _clientBurstShotsRemaining = 0;
                return;
            }

            ZseCombatAndWorldVfx vfx = ZseCombatAndWorldVfx.FindOrResolve(ref _cachedVfx);
            ZseProceduralAudio audio = ResolveAudio();
            bool isCrouching = IsCrouchingForCombat;

            if (weaponSlot == 1)
            {
                WeaponStatsSnapshot firearmStats = ActiveFirearmStats;
                CombatWeaponFeelProfile profile = CombatImpactRules.GetWeaponFeelProfile(firearmStats.WeaponId, firearmStats.Attachments);
                _activeRecoilScale = _combatState.GetEffectiveRecoilScale(_adsBlend01, isCrouching);
                _activeRecoilDuration = BaseRecoilDuration * Mathf.Clamp(firearmStats.RecoilScale, 0.75f, 1.75f);
                _recoilTimer = _activeRecoilDuration;
                LastFireWasSuppressed = firearmStats.IsSuppressed;
                LastShotPelletCount = Math.Max(1, firearmStats.PelletCount);
                LastMuzzleFlashScale = firearmStats.IsSuppressed
                    ? Mathf.Min(0.35f, profile.MuzzleFlashScale)
                    : Mathf.Max(1.0f, profile.MuzzleFlashScale);

                if (_muzzleFlashObject != null)
                {
                    _muzzleFlashObject.SetActive(false);
                }

                Vector3 tracerStart = ResolveMuzzleWorldPosition();
                if (tracerStart.sqrMagnitude < 0.0001f)
                {
                    tracerStart = transform.position + (Vector3.up * _muzzleHeight) + (transform.right * 0.18f);
                }

                Vector3 tracerEnd = impactPoint.sqrMagnitude > 0.001f
                    ? impactPoint
                    : tracerStart + (transform.forward * firearmStats.RangeMeters);
                Vector3 shotDir = (tracerEnd - tracerStart).sqrMagnitude > 0.0001f
                    ? (tracerEnd - tracerStart).normalized
                    : transform.forward;

                _barrelHeat01 = CombatImpactRules.StepBarrelHeat(_barrelHeat01, 0f, 1, profile.HeatPerShot, out _);
                TriggerMuzzleFireVfx(shotDir, firearmStats, LastShotPelletCount, isFirstPerson: true);
                ApplyWeaponCameraKick(profile, isCrouching, strengthMultiplier: 1.0f);

                _tracerPathBuffer[0] = tracerStart;
                _tracerPathBuffer[1] = tracerEnd;
                ShowAnimatedTracerPath(_tracerPathBuffer, 2, firearmStats, profile);

                if (audio != null && audio.isActiveAndEnabled)
                {
                    audio.EnsureCombatBound(this);
                    audio.PlayLocalFirearmShot(
                        firearmStats.WeaponId,
                        firearmStats.IsSuppressed,
                        markPendingAttackEvent: audio.IsSubscribedToCombat(this));
                }

                if (hitTarget || hitEnvironment)
                {
                    CombatSurfaceType effectiveSurf = surfaceType != CombatSurfaceType.None
                        ? surfaceType
                        : (hitTarget ? CombatSurfaceType.Flesh : CombatSurfaceType.ConcreteAsphalt);
                    LastImpactPoint = tracerEnd;
                    LastImpactSurface = effectiveSurf;
                    LastHitZone = hitTarget ? hitZone : CombatHitZone.Body;

                    var evt = new CombatImpactEvent
                    {
                        HitPoint = tracerEnd,
                        HitNormal = impactNormal.sqrMagnitude > 0.0001f ? impactNormal.normalized : -shotDir,
                        AttackDirection = shotDir,
                        SurfaceType = effectiveSurf,
                        HitZone = LastHitZone,
                        WeaponId = firearmStats.WeaponId,
                        Attachments = firearmStats.Attachments,
                        PelletCount = LastShotPelletCount,
                        IsMelee = false,
                        IsBlade = false,
                        IsKill = killedTarget,
                        IsLocalPlayerAttacker = true,
                        IsEnvironmentHit = !hitTarget && hitEnvironment
                    };
                    DispatchCombatImpact(in evt, vfx);
                    audio?.PlayCombatImpact(effectiveSurf, LastHitZone, isMelee: false, isKill: killedTarget);
                }

                var confirmed = new AttackAttemptResult(
                    true,
                    ActiveWeaponSlot.Firearm,
                    firearmStats.Damage,
                    firearmStats.RangeMeters,
                    default,
                    AttackFailureReason.None,
                    LastShotPelletCount);
                AttackResolved?.Invoke(confirmed, hitTarget, killedTarget);
                RecordActionEvent(1);
            }
            else
            {
                bool isUnarmed = weaponSlot == 2 || (_combatState != null && _combatState.ActiveSlot == ActiveWeaponSlot.Unarmed);
                WeaponStatsSnapshot meleeStats = isUnarmed
                    ? PlayerCombatState.BuildUnarmedStatsSnapshot(_combatState != null ? _combatState.ProgressionModifiers : PlayerProgressionModifiers.Identity)
                    : ActiveMeleeStats;
                CombatWeaponFeelProfile profile = CombatImpactRules.GetWeaponFeelProfile(meleeStats.WeaponId);
                bool isBlade = !isUnarmed && profile.MeleeCategory == MeleeWeaponCategory.Blade;
                _activeMeleeSwingDuration = isUnarmed ? 0.28f : ResolveMeleeSwingDuration(meleeStats.WeaponId);
                _meleeSwingTimer = _activeMeleeSwingDuration;
                if (isUnarmed)
                {
                    _unarmedPunchActiveLeft = _unarmedPunchNextLeft;
                    _unarmedPunchNextLeft = !_unarmedPunchNextLeft;
                }
                LastFireWasSuppressed = false;
                LastShotPelletCount = 1;
                LastMeleeHitStopSeconds = 0f;

                if (hitTarget)
                {
                    Vector3 effectivePoint = impactPoint.sqrMagnitude > 0.001f
                        ? impactPoint
                        : transform.position + (Vector3.up * 1.35f) + (transform.forward * 1.2f);
                    Vector3 attackDir = transform.forward;
                    LastImpactPoint = effectivePoint;
                    LastImpactSurface = CombatSurfaceType.Flesh;
                    LastHitZone = hitZone;

                    if (!isBlade && !isUnarmed && profile.MeleeHitStopSeconds > 0f)
                    {
                        TriggerLocalMeleeHitStop(profile.MeleeHitStopSeconds, meleeStats.WeaponId);
                    }

                    ApplyWeaponCameraKick(profile, isCrouching, strengthMultiplier: 1.0f);

                    var evt = new CombatImpactEvent
                    {
                        HitPoint = effectivePoint,
                        HitNormal = impactNormal.sqrMagnitude > 0.0001f ? impactNormal.normalized : -attackDir,
                        AttackDirection = attackDir,
                        SurfaceType = CombatSurfaceType.Flesh,
                        HitZone = hitZone,
                        WeaponId = meleeStats.WeaponId,
                        Attachments = WeaponAttachmentFlags.None,
                        PelletCount = 1,
                        IsMelee = true,
                        IsBlade = isBlade,
                        IsKill = killedTarget,
                        IsLocalPlayerAttacker = true,
                        IsEnvironmentHit = false
                    };
                    DispatchCombatImpact(in evt, vfx);
                    audio?.PlayCombatImpact(CombatSurfaceType.Flesh, hitZone, isMelee: true, isKill: killedTarget);
                }
                else if (hitEnvironment)
                {
                    CombatSurfaceType effectiveSurf = surfaceType != CombatSurfaceType.None ? surfaceType : CombatSurfaceType.ConcreteAsphalt;
                    Vector3 effectivePoint = impactPoint.sqrMagnitude > 0.001f
                        ? impactPoint
                        : transform.position + (Vector3.up * 1.35f) + (transform.forward * 1.2f);
                    _meleeBounceTimer = 0.14f;
                    LastImpactPoint = effectivePoint;
                    LastImpactSurface = effectiveSurf;
                    LastHitZone = CombatHitZone.Body;
                    ApplyWeaponCameraKick(profile, isCrouching, strengthMultiplier: 0.48f);

                    var evt = new CombatImpactEvent
                    {
                        HitPoint = effectivePoint,
                        HitNormal = impactNormal.sqrMagnitude > 0.0001f ? impactNormal.normalized : -transform.forward,
                        AttackDirection = transform.forward,
                        SurfaceType = effectiveSurf,
                        HitZone = CombatHitZone.Body,
                        WeaponId = meleeStats.WeaponId,
                        Attachments = WeaponAttachmentFlags.None,
                        PelletCount = 1,
                        IsMelee = true,
                        IsBlade = isBlade,
                        IsKill = false,
                        IsLocalPlayerAttacker = true,
                        IsEnvironmentHit = true
                    };
                    DispatchCombatImpact(in evt, vfx);
                    audio?.PlayCombatImpact(effectiveSurf, CombatHitZone.Body, isMelee: true, isKill: false);
                }

                var confirmed = new AttackAttemptResult(
                    true,
                    isUnarmed ? ActiveWeaponSlot.Unarmed : ActiveWeaponSlot.Melee,
                    meleeStats.Damage,
                    meleeStats.RangeMeters,
                    default,
                    AttackFailureReason.None,
                    1);
                AttackResolved?.Invoke(confirmed, hitTarget, killedTarget);
                RecordActionEvent(2);
            }
        }

        public int RequestApplyDamage(int damage, bool applyArmorMitigation = true)
        {
            EnsureInitialized();
            if (!IsAuthority)
            {
                return 0;
            }

            int applied = _combatState.ApplyDamage(damage, applyArmorMitigation);
            if (applied > 0)
            {
                if (!_combatState.IsDead)
                {
                    RecordActionEvent(3);
                }

                PlayerDamaged?.Invoke(applied);
                if (_combatState.IsDead)
                {
                    _adsBlend01 = 0f;
                    _isAdsActive = false;
                    PlayerDied?.Invoke();
                }
            }

            return applied;
        }

        public void ApplyExternalMoveSlow(float durationSeconds, float speedMultiplier)
        {
            _combatState?.ApplyMoveSlow(durationSeconds, speedMultiplier);
        }

        public void ApplyExternalCombatStaminaDrain(float amount)
        {
            _combatState?.DrainCombatStamina(amount);
        }

        public void SyncRemainingAmmoToLoadout(ActiveRaidLoadout loadout, string ammoItemId)
        {
            if (loadout == null || _combatState == null)
            {
                return;
            }

            string targetAmmo = !string.IsNullOrWhiteSpace(ammoItemId)
                ? ammoItemId
                : (!string.IsNullOrWhiteSpace(_combatState.ActiveAmmoItemId) ? _combatState.ActiveAmmoItemId : loadout.AmmoItemId);
            if (string.IsNullOrWhiteSpace(targetAmmo))
            {
                return;
            }

            loadout.SyncAmmoCount(targetAmmo, _combatState.GetTotalAmmoForCaliber(targetAmmo));
        }

        public void SyncReserveAmmoFromLoadout(ActiveRaidLoadout loadout, string ammoItemId)
        {
            if (loadout == null || _combatState == null)
            {
                return;
            }

            string targetAmmo = !string.IsNullOrWhiteSpace(ammoItemId)
                ? ammoItemId
                : (!string.IsNullOrWhiteSpace(_combatState.ActiveAmmoItemId) ? _combatState.ActiveAmmoItemId : loadout.AmmoItemId);
            if (string.IsNullOrWhiteSpace(targetAmmo))
            {
                return;
            }

            int backpackTotal = loadout.BackpackGrid.GetCount(targetAmmo);
            _combatState.SyncAmmoFromBackpackCount(backpackTotal);
        }

        public void ReconcileAllSlotsAmmoWithBackpack(ActiveRaidLoadout loadout, string filterAmmoItemId = null)
        {
            if (loadout == null || _combatState == null)
            {
                return;
            }

            _combatState.ReconcileAllSlotsAmmoWithBackpack(loadout, filterAmmoItemId);
        }

        public void CancelActiveReload()
        {
            _combatState?.CancelActiveReload();
        }

        public void SyncElapsedClock(double raidElapsedSeconds)
        {
            _combatState?.SyncElapsedClock(raidElapsedSeconds);
        }

        public GameObject GetMountedAttachmentObject(WeaponAttachmentFlags singleFlag)
        {
            return _mountedModsByFlag.TryGetValue(singleFlag, out GameObject go) ? go : null;
        }

        public Transform FindActiveFirearmAnchor(string anchorName)
        {
            GameObject firearm = ActiveFirearmViewModel;
            if (firearm == null || string.IsNullOrWhiteSpace(anchorName))
            {
                return null;
            }

            return FindDescendantByName(firearm.transform, anchorName);
        }

        private bool ResolveFirearmHit(
            Vector3 origin,
            Vector3 direction,
            AttackAttemptResult result,
            WeaponStatsSnapshot stats,
            CombatWeaponFeelProfile profile,
            out bool killedTarget)
        {
            killedTarget = false;
            bool hitAny = false;
            bool hitEnvironmentAny = false;
            int pellets = Math.Max(1, result.PelletCount);
            // Issue #92: autoSyncTransforms is off; flush bone-following Head/Torso/Limb hitboxes moved in LateUpdate
            // (and NavMeshAgent root motion) into PhysX before hitscan so rays hit what the player currently sees.
            Physics.SyncTransforms();
            float spreadDegrees = GetCurrentSpreadDegrees();
            _shotSequence++;

            ZseCombatAndWorldVfx vfx = ZseCombatAndWorldVfx.FindOrResolve(ref _cachedVfx);
            ZseProceduralAudio audio = ResolveAudio();
            LastHitZone = CombatHitZone.Body;
            LastKilledTarget = null;
            LastKillWasHeadshot = false;
            LastImpactSurface = CombatSurfaceType.None;
            bool hasAudioImpact = false;
            CombatSurfaceType audioSurface = CombatSurfaceType.None;
            CombatHitZone audioHitZone = CombatHitZone.Body;
            Vector3 broadcastImpactPoint = origin + (direction * stats.RangeMeters);
            Vector3 broadcastImpactNormal = -direction;
            CombatSurfaceType broadcastSurface = CombatSurfaceType.None;
            CombatHitZone broadcastHitZone = CombatHitZone.Body;

            Vector3 tracerStart = ResolveMuzzleWorldPosition();
            if (tracerStart.sqrMagnitude < 0.0001f)
            {
                tracerStart = origin + (transform.right * 0.18f) - (Vector3.up * 0.12f);
            }

            float effRange = stats.EffectiveRangeMeters;
            float maxRange = stats.MaxBallisticRangeMeters;
            float v0 = stats.MuzzleVelocityMps;
            float gScale = stats.BulletDropGravityScale;
            float zeroRange = stats.ZeroingRangeMeters;
            float minFalloff = stats.MinDamageFalloffMultiplier;
            float segLen = BallisticsRules.GetRecommendedSegmentLengthMeters(maxRange, v0);
            int segCount = BallisticsRules.GetSegmentCount(maxRange, segLen);
            float pelletKnockback = profile.KnockbackImpulseMeters / Mathf.Sqrt(pellets);
            var simOrigin = new SimVector3(origin.x, origin.y, origin.z);

            for (int p = 0; p < pellets; p++)
            {
                Vector3 pelletDir = ComputeSpreadDirection(direction, spreadDegrees, p, pellets);
                var simDir = new SimVector3(pelletDir.x, pelletDir.y, pelletDir.z);
                Vector3 endPoint = origin + (pelletDir * maxRange);
                float hitTravelDist = 0f;
                bool terminatedByHit = false;

                _tracerPathBuffer[0] = tracerStart;
                int pathCount = 1;

                for (int s = 0; s < segCount; s++)
                {
                    float d0 = s * segLen;
                    float d1 = Math.Min(maxRange, (s + 1) * segLen);
                    BallisticsRules.SampleBallisticSegment(simOrigin, simDir, d0, d1, v0, gScale, zeroRange, out SimVector3 simP0, out SimVector3 simP1);
                    var p0 = new Vector3(simP0.X, simP0.Y, simP0.Z);
                    var p1 = new Vector3(simP1.X, simP1.Y, simP1.Z);
                    Vector3 segDelta = p1 - p0;
                    float segDist = segDelta.magnitude;
                    if (segDist <= 0.0001f)
                    {
                        continue;
                    }

                    Vector3 segDir = segDelta / segDist;
                    endPoint = p1;
                    hitTravelDist = d1;

                    int hitCount = Physics.RaycastNonAlloc(
                        p0,
                        segDir,
                        _firearmRaycastBuffer,
                        segDist,
                        ZsePhysicsLayers.BallisticRaycastMask,
                        QueryTriggerInteraction.Ignore);

                    float bestDist = float.MaxValue;
                    float bestWorldObstacleDist = float.MaxValue;
                    RaycastHit closestHit = default;
                    bool foundHit = false;

                    for (int i = 0; i < hitCount; i++)
                    {
                        Transform ht = _firearmRaycastBuffer[i].transform;
                        if (ht == null || ht == transform || ht.IsChildOf(transform) ||
                            (_friendlyFireAuthority != null && ht.GetComponentInParent<CoopRemotePlayerAvatar>() != null))
                        {
                            continue;
                        }

                        float hitDist = _firearmRaycastBuffer[i].distance;
                        IDamageableTarget hitTargetComp = _firearmRaycastBuffer[i].collider.GetComponentInParent<IDamageableTarget>();
                        if (hitTargetComp == null && hitDist < bestWorldObstacleDist)
                        {
                            bestWorldObstacleDist = hitDist;
                        }

                        if (hitDist < bestDist)
                        {
                            bestDist = hitDist;
                            closestHit = _firearmRaycastBuffer[i];
                            foundHit = true;
                        }
                    }

                    // Issue #62: Shared dedicated HeadHitbox preference (no world obstacle bypass).
                    if (foundHit)
                    {
                        CombatHitZoneResolver.TryPreferDedicatedHeadHit(
                            _firearmRaycastBuffer,
                            hitCount,
                            bestWorldObstacleDist,
                            ref closestHit,
                            ref bestDist);
                    }

                    // Issue #37: A Co-op teammate standing in front of the first world hit takes the bullet (friendly fire).
                    float worldSegDist = foundHit ? bestDist : segDist;
                    if (TryResolveHostFriendlyFireRay(p0, segDir, worldSegDist, out ulong ffTarget, out float ffDist))
                    {
                        hitAny = true;
                        float distRatio = Mathf.Clamp01(ffDist / segDist);
                        hitTravelDist = d0 + ((d1 - d0) * distRatio);
                        endPoint = p0 + (segDir * ffDist);
                        int finalDmg = BallisticsRules.EvaluateDamageAtDistance(result.Damage, hitTravelDist, effRange, maxRange, minFalloff);
                        _friendlyFireAuthority.ApplyFriendlyFireOnHost(_friendlyFireAuthority.LocalClientId, ffTarget, finalDmg, isFirearm: true);

                        LastImpactPoint = endPoint;
                        LastImpactSurface = CombatSurfaceType.Flesh;
                        broadcastImpactPoint = endPoint;
                        broadcastImpactNormal = -segDir;
                        broadcastSurface = CombatSurfaceType.Flesh;
                        broadcastHitZone = CombatHitZone.Body;
                        if (!hasAudioImpact || audioSurface != CombatSurfaceType.Flesh)
                        {
                            audioSurface = CombatSurfaceType.Flesh;
                            audioHitZone = CombatHitZone.Body;
                            hasAudioImpact = true;
                        }

                        var ffImpact = new CombatImpactEvent
                        {
                            HitPoint = endPoint,
                            HitNormal = -segDir,
                            AttackDirection = segDir,
                            SurfaceType = CombatSurfaceType.Flesh,
                            HitZone = CombatHitZone.Body,
                            WeaponId = stats.WeaponId,
                            Attachments = stats.Attachments,
                            PelletCount = pellets,
                            IsMelee = false,
                            IsBlade = false,
                            IsKill = false,
                            IsLocalPlayerAttacker = true,
                            IsEnvironmentHit = false
                        };
                        DispatchCombatImpact(in ffImpact, vfx);
                        terminatedByHit = true;
                        break;
                    }

                    if (foundHit)
                    {
                        float distRatio = Mathf.Clamp01(bestDist / segDist);
                        hitTravelDist = d0 + ((d1 - d0) * distRatio);
                        endPoint = closestHit.point;
                        Vector3 hitNormal = closestHit.normal.sqrMagnitude > 0.0001f ? closestHit.normal : -segDir;
                        IDamageableTarget target = closestHit.collider.GetComponentInParent<IDamageableTarget>();
                        if (target != null && target.IsAlive)
                        {
                            CombatHitZone hitZone = CombatHitZoneResolver.ClassifyTargetHit(target, closestHit.collider, closestHit.point, p0, segDir, isMelee: false);
                            int distDmg = BallisticsRules.EvaluateDamageAtDistance(result.Damage, hitTravelDist, effRange, maxRange, minFalloff);
                            float effectiveHeadshotMul = _config.HeadshotDamageMultiplier * stats.HeadshotBonusMultiplier;
                            int finalDmg = CombatImpactRules.ApplyHitZoneDamage(distDmg, hitZone, effectiveHeadshotMul);
                            bool mitigatedByArmor = false;
                            bool pelletKilled;
                            if (target is ZombieEnemyController zombieTarget)
                            {
                                pelletKilled = zombieTarget.ApplyHostDamage(finalDmg, closestHit.point, segDir, pelletKnockback, hitZone, stats.WeaponId, isMelee: false, out mitigatedByArmor, stats.ArmorPenetrationBonus, origin);
                            }
                            else if (target is RaiderEnemyController raiderTarget)
                            {
                                pelletKilled = raiderTarget.ApplyHostDamage(finalDmg, closestHit.point, segDir, pelletKnockback, hitZone, stats.WeaponId, isMelee: false, out mitigatedByArmor, stats.ArmorPenetrationBonus, origin);
                            }
                            else
                            {
                                pelletKilled = target.ApplyHostDamage(finalDmg, closestHit.point, segDir, pelletKnockback, hitZone);
                            }

                            CombatSurfaceType impactSurface = mitigatedByArmor ? CombatSurfaceType.Metal : CombatSurfaceType.Flesh;

                            bool prioritizeThis = !hitAny || hitZone == CombatHitZone.Head;
                            hitAny = true;
                            if (prioritizeThis)
                            {
                                LastHitZone = hitZone;
                                LastImpactPoint = closestHit.point;
                                LastImpactSurface = impactSurface;
                                broadcastImpactPoint = closestHit.point;
                                broadcastImpactNormal = hitNormal;
                                broadcastSurface = impactSurface;
                                broadcastHitZone = hitZone;
                            }

                            if (!hasAudioImpact ||
                                (audioSurface != CombatSurfaceType.Flesh && audioSurface != CombatSurfaceType.Metal) ||
                                (audioSurface == CombatSurfaceType.Metal && impactSurface == CombatSurfaceType.Flesh) ||
                                hitZone == CombatHitZone.Head)
                            {
                                audioSurface = impactSurface;
                                audioHitZone = hitZone;
                                hasAudioImpact = true;
                            }

                            var fleshImpact = new CombatImpactEvent
                            {
                                HitPoint = closestHit.point,
                                HitNormal = hitNormal,
                                AttackDirection = segDir,
                                SurfaceType = impactSurface,
                                HitZone = hitZone,
                                WeaponId = stats.WeaponId,
                                Attachments = stats.Attachments,
                                PelletCount = pellets,
                                IsMelee = false,
                                IsBlade = false,
                                IsKill = pelletKilled,
                                IsLocalPlayerAttacker = true,
                                IsEnvironmentHit = false
                            };
                            DispatchCombatImpact(in fleshImpact, vfx);

                            if (pelletKilled && !killedTarget)
                            {
                                killedTarget = true;
                                LastHitZone = hitZone;
                                LastKilledTarget = target;
                                LastKillWasHeadshot = hitZone == CombatHitZone.Head;
                                TargetKilled?.Invoke();
                            }
                        }
                        else
                        {
                            CombatSurfaceType surf = CombatSurfaceClassifier.Classify(closestHit.collider, closestHit.point);
                            if (!hitAny)
                            {
                                hitEnvironmentAny = true;
                                LastImpactPoint = closestHit.point;
                                LastImpactSurface = surf;
                                LastHitZone = CombatHitZone.Body;
                                broadcastImpactPoint = closestHit.point;
                                broadcastImpactNormal = hitNormal;
                                broadcastSurface = surf;
                                broadcastHitZone = CombatHitZone.Body;
                            }

                            if (!hasAudioImpact)
                            {
                                audioSurface = surf;
                                audioHitZone = CombatHitZone.Body;
                                hasAudioImpact = true;
                            }

                            var envImpact = new CombatImpactEvent
                            {
                                HitPoint = closestHit.point,
                                HitNormal = hitNormal,
                                AttackDirection = segDir,
                                SurfaceType = surf,
                                HitZone = CombatHitZone.Body,
                                WeaponId = stats.WeaponId,
                                Attachments = stats.Attachments,
                                PelletCount = pellets,
                                IsMelee = false,
                                IsBlade = false,
                                IsKill = false,
                                IsLocalPlayerAttacker = true,
                                IsEnvironmentHit = true
                            };
                            DispatchCombatImpact(in envImpact, vfx);
                        }

                        terminatedByHit = true;
                        break;
                    }

                    if (pathCount < _tracerPathBuffer.Length - 1)
                    {
                        _tracerPathBuffer[pathCount++] = p1;
                    }
                }

                if (terminatedByHit || pathCount == 1 || (_tracerPathBuffer[pathCount - 1] - endPoint).sqrMagnitude > 0.0001f)
                {
                    if (pathCount < _tracerPathBuffer.Length)
                    {
                        _tracerPathBuffer[pathCount++] = endPoint;
                    }
                    else
                    {
                        _tracerPathBuffer[_tracerPathBuffer.Length - 1] = endPoint;
                    }
                }

                if (pathCount >= 2)
                {
                    ShowAnimatedTracerPath(_tracerPathBuffer, pathCount, stats, profile);
                }

                if (!hitAny && !hitEnvironmentAny && p == 0)
                {
                    broadcastImpactPoint = endPoint;
                    broadcastImpactNormal = -pelletDir;
                }
            }

            if (hasAudioImpact)
            {
                audio?.PlayCombatImpact(audioSurface, audioHitZone, isMelee: false, isKill: killedTarget);
            }

            _friendlyFireAuthority?.BroadcastHostCombatVfxOnHost(
                tracerStart,
                direction,
                broadcastImpactPoint,
                broadcastImpactNormal,
                stats.WeaponId,
                stats.Attachments,
                pellets,
                broadcastSurface,
                broadcastHitZone,
                isMelee: false,
                isHitTarget: hitAny,
                isKill: killedTarget,
                isEnvironmentHit: !hitAny && hitEnvironmentAny);

            return hitAny;
        }

        private Vector3 ComputeSpreadDirection(Vector3 forward, float spreadDegrees, int pelletIndex, int totalPellets)
        {
            if (spreadDegrees <= 0.001f)
            {
                return forward;
            }

            float effectiveHalfAngle = totalPellets == 1
                ? spreadDegrees * (_isMovingForBob ? 0.65f : 0.30f)
                : spreadDegrees;

            // Zero-GC deterministic golden-angle stratified cone distribution with subtle per-shot phase jitter
            Vector3 upRef = Mathf.Abs(forward.y) > 0.94f ? Vector3.right : Vector3.up;
            Vector3 right = Vector3.Cross(upRef, forward).normalized;
            Vector3 up = Vector3.Cross(forward, right).normalized;

            float radialFrac;
            float angleRad;
            if (totalPellets == 1)
            {
                radialFrac = _adsBlend01 > 0.5f ? 0.25f : 0.55f;
                angleRad = (_shotSequence * 2.3999632f);
            }
            else if (pelletIndex == 0)
            {
                radialFrac = 0.18f;
                angleRad = (_shotSequence * 1.1f);
            }
            else
            {
                float t = (float)pelletIndex / Math.Max(1, totalPellets - 1);
                radialFrac = Mathf.Sqrt(0.25f + 0.75f * t);
                angleRad = (pelletIndex * 2.3999632f) + (_shotSequence * 0.73f);
            }

            float coneRad = Mathf.Deg2Rad * effectiveHalfAngle * radialFrac;
            float sinCone = Mathf.Sin(coneRad);
            Vector3 offset = (right * Mathf.Cos(angleRad) + up * Mathf.Sin(angleRad)) * sinCone;
            return ((forward * Mathf.Cos(coneRad)) + offset).normalized;
        }

        private bool ResolveMeleeHit(Vector3 origin, Vector3 direction, AttackAttemptResult result, out bool killedTarget)
        {
            killedTarget = false;
            // Issue #92: sync animated hitbox poses into PhysX before the melee overlap/contact queries.
            Physics.SyncTransforms();
            Vector3 flatDir = direction;
            flatDir.y = 0f;
            if (flatDir.sqrMagnitude < 0.001f) flatDir = transform.forward;
            flatDir.Normalize();

            float minFacingDot = _combatState.ActiveSlot == ActiveWeaponSlot.Melee
                ? ActiveMeleeStats.MeleeArcMinDot
                : CoopFriendlyFireRules.MeleeMinFacingDot;
            int maxTargets = _combatState.ActiveSlot == ActiveWeaponSlot.Melee
                ? Math.Max(1, ActiveMeleeStats.MeleeMaxTargets)
                : 1;

            ThirdPersonCapsuleController cc = _cachedPlayerController != null ? _cachedPlayerController : GetComponent<ThirdPersonCapsuleController>();
            Vector3 attackerFootPos = cc != null ? cc.FootWorldPosition : transform.position;
            var simPos = new SimVector3(attackerFootPos.x, attackerFootPos.y, attackerFootPos.z);
            var simFwd = new SimVector3(flatDir.x, 0f, flatDir.z);

            _meleeCandidatesScratch.Clear();
            _meleeSeenTargetsScratch.Clear();

            Vector3 center = attackerFootPos + (Vector3.up * 1.15f);
            int hitCount = Physics.OverlapSphereNonAlloc(center, result.RangeMeters + 0.85f, _meleeOverlapBuffer, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _meleeOverlapBuffer[i];
                if (col == null || col.transform.IsChildOf(transform) || col.transform == transform)
                {
                    continue;
                }

                IDamageableTarget target = col.GetComponentInParent<IDamageableTarget>();
                if (target == null || !target.IsAlive || _meleeSeenTargetsScratch.Contains(target))
                {
                    continue;
                }

                Vector3 targetPos = target.WorldPosition;
                Vector3 closestPt = GetClosestColliderPoint(col, center);
                var simClosestPt = new SimVector3(closestPt.x, closestPt.y, closestPt.z);
                var simTargetPos = new SimVector3(targetPos.x, targetPos.y, targetPos.z);
                if (!CombatImpactRules.IsWithinMeleeSurfaceRange(
                        simPos,
                        simFwd,
                        result.RangeMeters,
                        simClosestPt,
                        simTargetPos,
                        targetPos.y,
                        minFacingDot,
                        out float flatDist))
                {
                    continue;
                }

                Vector3 hitPoint = targetPos + (Vector3.up * 1.15f);
                if (!HasAnyMeleeLineOfSight(origin, target, hitPoint, transform, _meleeLosBuffer))
                {
                    continue;
                }

                _meleeSeenTargetsScratch.Add(target);
                _meleeCandidatesScratch.Add(new MeleeTargetCandidate
                {
                    Target = target,
                    FriendlyFireClientId = ulong.MaxValue,
                    IsFriendlyFire = false,
                    FlatDistance = flatDist,
                    HitPoint = hitPoint
                });
            }

            // Issue #37: Co-op teammate in swing arc (with matching minFacingDot & LOS check) shares distance priority.
            if (_friendlyFireAuthority != null &&
                _friendlyFireAuthority.TryResolveFriendlyFireMelee(
                    _friendlyFireAuthority.LocalClientId,
                    attackerFootPos,
                    flatDir,
                    result.RangeMeters,
                    out ulong ffMeleeTarget,
                    out float ffFlatDist,
                    minFacingDot))
            {
                Vector3 ffChest = _friendlyFireAuthority.GetParticipantChestWorldPosition(ffMeleeTarget);
                if (HasMeleeLineOfSight(origin, ffChest, transform, null, _meleeLosBuffer))
                {
                    _meleeCandidatesScratch.Add(new MeleeTargetCandidate
                    {
                        Target = null,
                        FriendlyFireClientId = ffMeleeTarget,
                        IsFriendlyFire = true,
                        FlatDistance = ffFlatDist,
                        HitPoint = ffChest
                    });
                }
            }

            // Zero-GC in-place insertion sort by flatDistance
            for (int i = 1; i < _meleeCandidatesScratch.Count; i++)
            {
                MeleeTargetCandidate key = _meleeCandidatesScratch[i];
                int j = i - 1;
                while (j >= 0 && _meleeCandidatesScratch[j].FlatDistance > key.FlatDistance)
                {
                    _meleeCandidatesScratch[j + 1] = _meleeCandidatesScratch[j];
                    j--;
                }

                _meleeCandidatesScratch[j + 1] = key;
            }

            bool isUnarmed = result.WeaponSlot == ActiveWeaponSlot.Unarmed;
            WeaponStatsSnapshot meleeStats = isUnarmed
                ? PlayerCombatState.BuildUnarmedStatsSnapshot(_combatState != null ? _combatState.ProgressionModifiers : PlayerProgressionModifiers.Identity)
                : ActiveMeleeStats;
            string meleeId = meleeStats.WeaponId;
            CombatWeaponFeelProfile profile = CombatImpactRules.GetWeaponFeelProfile(meleeId);
            bool isBlade = !isUnarmed && profile.MeleeCategory == MeleeWeaponCategory.Blade;
            ZseCombatAndWorldVfx vfx = ZseCombatAndWorldVfx.FindOrResolve(ref _cachedVfx);
            ZseProceduralAudio audio = ResolveAudio();
            bool isCrouching = IsCrouchingForCombat;

            LastHitZone = CombatHitZone.Body;
            LastKilledTarget = null;
            LastKillWasHeadshot = false;
            LastImpactSurface = CombatSurfaceType.None;
            LastMeleeHitStopSeconds = 0f;

            bool hitAny = false;
            bool hitEnvironment = false;
            Vector3 broadcastImpactPoint = origin + (flatDir * (result.RangeMeters * 0.7f));
            Vector3 broadcastImpactNormal = -flatDir;
            CombatSurfaceType broadcastSurface = CombatSurfaceType.None;
            CombatHitZone broadcastHitZone = CombatHitZone.Body;
            bool triggeredHitStop = false;

            int hitsToApply = Math.Min(maxTargets, _meleeCandidatesScratch.Count);
            for (int i = 0; i < hitsToApply; i++)
            {
                MeleeTargetCandidate candidate = _meleeCandidatesScratch[i];
                hitAny = true;
                Vector3 hitPoint = candidate.HitPoint;
                Vector3 hitNormal = -flatDir;
                CombatHitZone hitZone = CombatHitZone.Body;
                CombatSurfaceType impactSurface = CombatSurfaceType.Flesh;
                bool killed = false;

                if (candidate.IsFriendlyFire)
                {
                    _friendlyFireAuthority.ApplyFriendlyFireOnHost(_friendlyFireAuthority.LocalClientId, candidate.FriendlyFireClientId, result.Damage, isFirearm: false);
                }
                else if (candidate.Target != null)
                {
                    hitPoint = ResolveMeleeContactPointWithCollider(origin, direction, result.RangeMeters, candidate.Target, transform, _meleeLosBuffer, out hitNormal, out Collider hitCollider);
                    hitZone = CombatHitZoneResolver.ClassifyTargetHit(candidate.Target, hitCollider, hitPoint, origin, direction, isMelee: true);
                    float effectiveHeadshotMul = _config.HeadshotDamageMultiplier * meleeStats.HeadshotBonusMultiplier;
                    int finalDmg = CombatImpactRules.ApplyHitZoneDamage(result.Damage, hitZone, effectiveHeadshotMul);
                    if (candidate.Target is ZombieEnemyController zombieTarget)
                    {
                        killed = zombieTarget.ApplyHostDamage(finalDmg, hitPoint, direction, profile.KnockbackImpulseMeters, hitZone, meleeId, isMelee: true, out bool mitigatedByArmor, meleeStats.ArmorPenetrationBonus);
                        if (mitigatedByArmor)
                        {
                            impactSurface = CombatSurfaceType.Metal;
                        }
                    }
                    else if (candidate.Target is RaiderEnemyController raiderTarget)
                    {
                        killed = raiderTarget.ApplyHostDamage(finalDmg, hitPoint, direction, profile.KnockbackImpulseMeters, hitZone, meleeId, isMelee: true, out bool mitigatedByArmor, meleeStats.ArmorPenetrationBonus);
                        if (mitigatedByArmor)
                        {
                            impactSurface = CombatSurfaceType.Metal;
                        }
                    }
                    else
                    {
                        killed = candidate.Target.ApplyHostDamage(finalDmg, hitPoint, direction, profile.KnockbackImpulseMeters, hitZone);
                    }
                    if (killed)
                    {
                        killedTarget = true;
                        LastHitZone = hitZone;
                        LastKilledTarget = candidate.Target;
                        LastKillWasHeadshot = hitZone == CombatHitZone.Head;
                        _combatState?.NotifyMeleeKill();
                        TargetKilled?.Invoke();
                    }

                    if (!isBlade && profile.MeleeHitStopSeconds > 0f && !triggeredHitStop)
                    {
                        triggeredHitStop = true;
                        TriggerLocalMeleeHitStop(profile.MeleeHitStopSeconds, meleeId);
                    }
                }

                if (i == 0 || hitZone == CombatHitZone.Head)
                {
                    LastHitZone = hitZone;
                    LastImpactPoint = hitPoint;
                    LastImpactSurface = impactSurface;
                    broadcastImpactPoint = hitPoint;
                    broadcastImpactNormal = hitNormal;
                    broadcastSurface = impactSurface;
                    broadcastHitZone = hitZone;
                }

                var fleshEvt = new CombatImpactEvent
                {
                    HitPoint = hitPoint,
                    HitNormal = hitNormal,
                    AttackDirection = direction,
                    SurfaceType = impactSurface,
                    HitZone = hitZone,
                    WeaponId = meleeId,
                    Attachments = WeaponAttachmentFlags.None,
                    PelletCount = 1,
                    IsMelee = true,
                    IsBlade = isBlade,
                    IsKill = killed,
                    IsLocalPlayerAttacker = true,
                    IsEnvironmentHit = false
                };
                DispatchCombatImpact(in fleshEvt, vfx);
            }

            if (hitAny)
            {
                ApplyWeaponCameraKick(profile, isCrouching, strengthMultiplier: 1.0f);
                CombatSurfaceType meleeAudioSurface = LastImpactSurface == CombatSurfaceType.Metal ? CombatSurfaceType.Metal : CombatSurfaceType.Flesh;
                audio?.PlayCombatImpact(meleeAudioSurface, LastHitZone, isMelee: true, isKill: killedTarget);
            }
            else
            {
                float envRange = result.RangeMeters * 0.85f;
                int envCount = Physics.RaycastNonAlloc(
                    origin,
                    direction,
                    _meleeLosBuffer,
                    envRange,
                    ZsePhysicsLayers.BallisticRaycastMask,
                    QueryTriggerInteraction.Ignore);

                float bestDist = float.MaxValue;
                RaycastHit envHit = default;
                bool foundEnv = false;
                for (int i = 0; i < envCount; i++)
                {
                    RaycastHit h = _meleeLosBuffer[i];
                    if (h.collider == null || h.transform == transform || h.transform.IsChildOf(transform))
                    {
                        continue;
                    }

                    if (h.distance < bestDist)
                    {
                        bestDist = h.distance;
                        envHit = h;
                        foundEnv = true;
                    }
                }

                if (foundEnv)
                {
                    CombatSurfaceType surf = CombatSurfaceClassifier.Classify(envHit.collider, envHit.point);
                    Vector3 envNormal = envHit.normal.sqrMagnitude > 0.0001f ? envHit.normal : -direction;
                    _meleeBounceTimer = 0.14f;
                    hitEnvironment = true;
                    LastImpactPoint = envHit.point;
                    LastImpactSurface = surf;
                    LastHitZone = CombatHitZone.Body;
                    broadcastImpactPoint = envHit.point;
                    broadcastImpactNormal = envNormal;
                    broadcastSurface = surf;
                    broadcastHitZone = CombatHitZone.Body;

                    ApplyWeaponCameraKick(profile, isCrouching, strengthMultiplier: 0.48f);

                    var envEvt = new CombatImpactEvent
                    {
                        HitPoint = envHit.point,
                        HitNormal = envNormal,
                        AttackDirection = direction,
                        SurfaceType = surf,
                        HitZone = CombatHitZone.Body,
                        WeaponId = meleeId,
                        Attachments = WeaponAttachmentFlags.None,
                        PelletCount = 1,
                        IsMelee = true,
                        IsBlade = isBlade,
                        IsKill = false,
                        IsLocalPlayerAttacker = true,
                        IsEnvironmentHit = true
                    };
                    DispatchCombatImpact(in envEvt, vfx);
                    audio?.PlayCombatImpact(surf, CombatHitZone.Body, isMelee: true, isKill: false);
                }
            }

            if (hitAny || hitEnvironment)
            {
                _friendlyFireAuthority?.BroadcastHostCombatVfxOnHost(
                    origin,
                    direction,
                    broadcastImpactPoint,
                    broadcastImpactNormal,
                    meleeId,
                    WeaponAttachmentFlags.None,
                    1,
                    broadcastSurface,
                    broadcastHitZone,
                    isMelee: true,
                    isHitTarget: hitAny,
                    isKill: killedTarget,
                    isEnvironmentHit: !hitAny && hitEnvironment);
            }

            return hitAny;
        }

        public void SyncWeaponVisuals()
        {
            if (_combatState == null)
            {
                return;
            }

            SyncMeleeVisualModel();
            SyncFirearmVisualModelAndAttachments();
            HideLegacyPlaceholderChildren();
            SyncFpArmsAndWear();
            DisableViewmodelShadowCasting();
            WeaponStateChanged?.Invoke();
        }

        private void HideLegacyPlaceholderChildren()
        {
            if (_weaponPivot == null || (_dynamicMeleeInstance == null && _dynamicFirearmInstance == null))
            {
                return;
            }

            Transform searchRoot = _weaponPivot.parent != null ? _weaponPivot.parent : _weaponPivot;
            Transform[] nodes = searchRoot.GetComponentsInChildren<Transform>(includeInactive: false);
            for (int i = 0; i < nodes.Length; i++)
            {
                Transform t = nodes[i];
                if (t == null) continue;
                if (t.name.StartsWith("MeleeModel_", StringComparison.OrdinalIgnoreCase) ||
                    t.name.StartsWith("FirearmModel_", StringComparison.OrdinalIgnoreCase))
                {
                    t.gameObject.SetActive(false);
                }
            }
        }

        public void SetActiveWeaponWearAndDirt(float wearAmount01, float dirtAmount01)
        {
            if (_weaponWearMpb == null)
            {
                _weaponWearMpb = new MaterialPropertyBlock();
            }

            _weaponWearMpb.SetFloat("_WearAmount", Mathf.Clamp01(wearAmount01));
            _weaponWearMpb.SetFloat("_DirtAmount", Mathf.Clamp01(dirtAmount01));

            GameObject activeGo = _combatState != null && _combatState.ActiveSlot == ActiveWeaponSlot.Firearm
                ? ActiveFirearmViewModel
                : (_combatState != null && _combatState.ActiveSlot == ActiveWeaponSlot.Melee ? ActiveMeleeViewModel : null);
            if (activeGo != null)
            {
                ApplyWeaponPbrPropertyBlock(activeGo, _weaponWearMpb);
            }
        }

        private void SyncFpArmsAndWear()
        {
            if (_weaponPivot == null)
            {
                return;
            }

            if (_fpArmsController == null)
            {
                _fpArmsController = _weaponPivot.GetComponent<FpWeaponArmsController>();
                if (_fpArmsController == null)
                {
                    _fpArmsController = _weaponPivot.gameObject.AddComponent<FpWeaponArmsController>();
                }
            }

            if (_combatState != null && _combatState.ActiveSlot == ActiveWeaponSlot.Unarmed)
            {
                _fpArmsController.BindToUnarmedFists();
                if (!_viewmodelsAllowed)
                {
                    _fpArmsController.SetArmsVisible(false);
                }

                return;
            }

            GameObject activeGo = null;
            string activeId = string.Empty;
            if (_combatState != null && _combatState.ActiveSlot == ActiveWeaponSlot.Firearm && _combatState.HasFirearm)
            {
                activeGo = ActiveFirearmViewModel;
                activeId = _combatState.ActiveFirearmWeaponId;
            }
            else if (_combatState != null && _combatState.ActiveSlot == ActiveWeaponSlot.Melee && _combatState.HasMeleeWeapon)
            {
                activeGo = ActiveMeleeViewModel;
                activeId = _combatState.ActiveMeleeWeaponId;
            }

            WeaponVisualEntry entry = null;
            if (!string.IsNullOrEmpty(activeId))
            {
                WeaponVisualCatalog.Shared.TryGetWeaponOrFallback(activeId, out entry);
            }

            _fpArmsController.BindToWeapon(activeGo, entry);
            if (!_viewmodelsAllowed)
            {
                _fpArmsController.SetArmsVisible(false);
            }

            if (activeGo != null && entry != null && entry.AssetVersion >= 2)
            {
                SetActiveWeaponWearAndDirt(entry.DefaultWearAmount, entry.DefaultDirtAmount);
            }
        }

        private static void ApplyWeaponPbrPropertyBlock(GameObject root, MaterialPropertyBlock mpb)
        {
            if (root == null || mpb == null) return;
            Renderer[] rends = root.GetComponentsInChildren<Renderer>(includeInactive: true);
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null) continue;
                Material[] mats = r.sharedMaterials;
                bool hasWeaponPbr = false;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] != null && mats[m].shader != null &&
                        string.Equals(mats[m].shader.name, "ZSE/WeaponPBR", StringComparison.Ordinal))
                    {
                        hasWeaponPbr = true;
                        break;
                    }
                }

                if (hasWeaponPbr)
                {
                    r.SetPropertyBlock(mpb);
                }
            }
        }

        private void SyncMeleeVisualModel()
        {
            string meleeId = _combatState.ActiveMeleeWeaponId;
            bool showMelee = _combatState.HasMeleeWeapon && _combatState.ActiveSlot == ActiveWeaponSlot.Melee;

            if (_combatState.HasMeleeWeapon && _weaponPivot != null && !string.Equals(_loadedMeleeWeaponId, meleeId, StringComparison.Ordinal))
            {
                GameObject prefab = ResolveWeaponPrefab(meleeId);
                if (_dynamicMeleeInstance != null)
                {
                    _dynamicMeleeInstance.SetActive(false);
                    DestroyRuntimeObject(_dynamicMeleeInstance);
                    _dynamicMeleeInstance = null;
                }

                if (prefab != null)
                {
                    _dynamicMeleeInstance = Instantiate(prefab, _weaponPivot, false);
                    _dynamicMeleeInstance.name = $"DynamicMelee_{meleeId}";
                    StripCollidersAndLights(_dynamicMeleeInstance);
                    _loadedMeleeWeaponId = meleeId;
                }
                else
                {
                    _loadedMeleeWeaponId = string.Empty;
                }
            }

            if (_dynamicMeleeInstance != null)
            {
                _dynamicMeleeInstance.SetActive(showMelee);
                if (_meleeWeaponModel != null)
                {
                    _meleeWeaponModel.SetActive(false);
                }
            }
            else if (_meleeWeaponModel != null)
            {
                _meleeWeaponModel.SetActive(showMelee);
            }
        }

        private void SyncFirearmVisualModelAndAttachments()
        {
            string firearmId = _combatState.ActiveFirearmWeaponId;
            WeaponAttachmentFlags targetAttachments = ActiveFirearmStats.Attachments;
            bool showFirearm = _combatState.HasFirearm && _combatState.ActiveSlot == ActiveWeaponSlot.Firearm;

            bool firearmModelReloaded = false;
            if (_combatState.HasFirearm && _weaponPivot != null && !string.Equals(_loadedFirearmWeaponId, firearmId, StringComparison.Ordinal))
            {
                ClearMountedAttachments();
                if (_dynamicFirearmInstance != null)
                {
                    _dynamicFirearmInstance.SetActive(false);
                    DestroyRuntimeObject(_dynamicFirearmInstance);
                    _dynamicFirearmInstance = null;
                }

                GameObject prefab = ResolveWeaponPrefab(firearmId);
                if (prefab != null)
                {
                    _dynamicFirearmInstance = Instantiate(prefab, _weaponPivot, false);
                    _dynamicFirearmInstance.name = $"DynamicFirearm_{firearmId}";
                    StripCollidersAndLights(_dynamicFirearmInstance);
                    _loadedFirearmWeaponId = firearmId;
                    firearmModelReloaded = true;
                }
                else
                {
                    _loadedFirearmWeaponId = string.Empty;
                }
            }

            if (_dynamicFirearmInstance != null)
            {
                _dynamicFirearmInstance.SetActive(showFirearm);
                if (_firearmWeaponModel != null)
                {
                    if (_muzzleFlashObject != null && _weaponPivot != null &&
                        _muzzleFlashObject.transform.IsChildOf(_firearmWeaponModel.transform))
                    {
                        _muzzleFlashObject.transform.SetParent(_weaponPivot, worldPositionStays: false);
                    }

                    _firearmWeaponModel.SetActive(false);
                }
            }
            else if (_firearmWeaponModel != null)
            {
                _firearmWeaponModel.SetActive(showFirearm);
            }

            GameObject activeFirearmGo = ActiveFirearmViewModel;
            if (activeFirearmGo != null && (firearmModelReloaded || _mountedAttachmentFlags != targetAttachments))
            {
                MountAttachmentsOnFirearm(activeFirearmGo.transform, firearmId, targetAttachments);
                _mountedAttachmentFlags = targetAttachments;
            }

            UpdateActiveMuzzleTip(activeFirearmGo);
            RecomputeAdsPivotLocalPos(activeFirearmGo, targetAttachments);
        }

        private void MountAttachmentsOnFirearm(Transform firearmRoot, string weaponId, WeaponAttachmentFlags attachments)
        {
            ClearMountedAttachments();
            if (firearmRoot == null)
            {
                return;
            }

            WeaponVisualCatalog visualCatalog = WeaponVisualCatalog.Shared;
            visualCatalog.SyncStandardMagazineVisibility(firearmRoot, weaponId, attachments);
            if (attachments == WeaponAttachmentFlags.None)
            {
                return;
            }

            WeaponAttachmentFlags[] singleFlags = WeaponCatalogConfig.GetSingleFlags();
            for (int i = 0; i < singleFlags.Length; i++)
            {
                WeaponAttachmentFlags flag = singleFlags[i];
                if ((attachments & flag) == 0)
                {
                    continue;
                }

                GameObject modInst = visualCatalog.MountAttachmentOnWeapon(
                    firearmRoot,
                    weaponId,
                    flag,
                    ResolveCustomAttachmentOverride,
                    "Mounted_");
                if (modInst == null)
                {
                    continue;
                }

                StripCollidersAndLights(modInst);
                _mountedModsByFlag[flag] = modInst;
            }
        }

        private GameObject ResolveCustomAttachmentOverride(WeaponAttachmentFlags flag)
        {
            return _attachmentPrefabOverrides.TryGetValue(flag, out GameObject custom) ? custom : null;
        }

        private void ClearMountedAttachments()
        {
            foreach (KeyValuePair<WeaponAttachmentFlags, GameObject> kvp in _mountedModsByFlag)
            {
                if (kvp.Value != null)
                {
                    kvp.Value.SetActive(false);
                    DestroyRuntimeObject(kvp.Value);
                }
            }

            _mountedModsByFlag.Clear();
            _mountedAttachmentFlags = WeaponAttachmentFlags.None;
        }

        private void UpdateActiveMuzzleTip(GameObject firearmGo)
        {
            if (_mountedModsByFlag.TryGetValue(WeaponAttachmentFlags.Suppressor, out GameObject suppressorGo) && suppressorGo != null)
            {
                Transform supTip = FindDescendantByName(suppressorGo.transform, "Anchor_Muzzle")
                    ?? FindDescendantByName(suppressorGo.transform, "MuzzleTip");
                if (supTip != null)
                {
                    _activeMuzzleTip = supTip;
                    return;
                }
            }

            if (_mountedModsByFlag.TryGetValue(WeaponAttachmentFlags.MuzzleBrake, out GameObject brakeGo) && brakeGo != null)
            {
                Transform brakeTip = FindDescendantByName(brakeGo.transform, "Anchor_Muzzle")
                    ?? FindDescendantByName(brakeGo.transform, "MuzzleTip");
                if (brakeTip != null)
                {
                    _activeMuzzleTip = brakeTip;
                    return;
                }
            }

            if (firearmGo != null)
            {
                Transform tip = FindDescendantByName(firearmGo.transform, "Anchor_Muzzle")
                    ?? FindDescendantByName(firearmGo.transform, "MuzzleTip");
                if (tip != null)
                {
                    _activeMuzzleTip = tip;
                    return;
                }
            }

            _activeMuzzleTip = _muzzleTip;
        }

        private void RecomputeAdsPivotLocalPos(GameObject firearmGo, WeaponAttachmentFlags attachments)
        {
            _hasComputedAdsPivotLocalPos = false;
            if (_weaponPivot == null || firearmGo == null)
            {
                return;
            }

            WeaponAttachmentFlags activeOpticFlag =
                (attachments & WeaponAttachmentFlags.Scope6x) != 0 ? WeaponAttachmentFlags.Scope6x :
                ((attachments & WeaponAttachmentFlags.Scope3x) != 0 ? WeaponAttachmentFlags.Scope3x :
                ((attachments & WeaponAttachmentFlags.Optic) != 0 ? WeaponAttachmentFlags.Optic : WeaponAttachmentFlags.None));
            bool hasOptic = activeOpticFlag != WeaponAttachmentFlags.None;
            if (!TryResolveAdsSightWorldPosition(firearmGo, activeOpticFlag, out Vector3 sightWorld))
            {
                return;
            }

            Vector3 sightInPivot = Vector3.Scale(_weaponPivot.InverseTransformPoint(sightWorld), _weaponPivot.localScale);

            float targetZ;
            if (WeaponVisualCatalog.Shared.TryGetWeapon(ActiveFirearmWeaponId, out WeaponVisualEntry vEntry))
            {
                targetZ = hasOptic ? vEntry.AdsOpticPivotZ : vEntry.AdsPivotZ;
            }
            else
            {
                targetZ = hasOptic ? _weaponPivotAdsLocalPos.z + _weaponPivotOpticAdsOffset.z : _weaponPivotAdsLocalPos.z;
            }

            _computedAdsPivotLocalPos = new Vector3(-sightInPivot.x, -sightInPivot.y, targetZ);
            _hasComputedAdsPivotLocalPos = true;
        }

        public Vector3 GetActiveAdsSightWorldPosition()
        {
            GameObject firearmGo = ActiveFirearmViewModel;
            if (firearmGo == null)
            {
                return _weaponPivot != null ? _weaponPivot.position : transform.position;
            }

            WeaponAttachmentFlags activeOpticFlag = ActiveFirearmStats.ActiveOpticFlag;
            if (TryResolveAdsSightWorldPosition(firearmGo, activeOpticFlag, out Vector3 sightWorld))
            {
                return sightWorld;
            }

            return firearmGo.transform.position;
        }

        private bool TryResolveAdsSightWorldPosition(GameObject firearmGo, WeaponAttachmentFlags activeOpticFlag, out Vector3 sightWorld)
        {
            sightWorld = Vector3.zero;
            if (firearmGo == null)
            {
                return false;
            }

            bool hasOptic = activeOpticFlag != WeaponAttachmentFlags.None;
            // 1. Data-driven v2 Reflex / Scope Optic sightline via Anchor_Reticle (replaces legacy 0.029f hardcode)
            if (hasOptic)
            {
                string reticleAnchorName = WeaponVisualCatalog.Shared.GetSightAnchorName(activeOpticFlag);
                if (string.IsNullOrEmpty(reticleAnchorName)) reticleAnchorName = "Anchor_Reticle";

                if (_mountedModsByFlag.TryGetValue(activeOpticFlag, out GameObject opticGo) && opticGo != null)
                {
                    Transform reticleAnchor = FindDescendantByName(opticGo.transform, reticleAnchorName);
                    if (reticleAnchor == null && !string.Equals(reticleAnchorName, "Anchor_Reticle", StringComparison.OrdinalIgnoreCase))
                    {
                        reticleAnchor = FindDescendantByName(opticGo.transform, "Anchor_Reticle");
                    }

                    if (reticleAnchor != null)
                    {
                        sightWorld = reticleAnchor.position;
                        return true;
                    }
                }

                Transform reticleInWeapon = FindDescendantByName(firearmGo.transform, reticleAnchorName);
                if (reticleInWeapon != null)
                {
                    sightWorld = reticleInWeapon.position;
                    return true;
                }
            }
            else
            {
                // 2. Data-driven v2 Iron Sights sightline via Anchor_IronSight (replaces legacy 0.011f hardcode)
                Transform ironSightAnchor = FindDescendantByName(firearmGo.transform, "Anchor_IronSight");
                if (ironSightAnchor != null)
                {
                    sightWorld = ironSightAnchor.position;
                    return true;
                }
            }

            // 3. Legacy v1 fallback using Anchor_Optic
            Transform opticAnchor = FindDescendantByName(firearmGo.transform, "Anchor_Optic");
            if (opticAnchor == null)
            {
                return false;
            }

            Vector3 sightOffsetInOpticLocal = hasOptic
                ? new Vector3(0f, 0.029f, -0.020f)
                : new Vector3(0f, 0.011f, 0f);
            sightWorld = opticAnchor.TransformPoint(sightOffsetInOpticLocal);
            return true;
        }

        private Vector3 ResolveAttackOriginWorldPosition()
        {
            if (_attackOriginOverride != null)
            {
                return _attackOriginOverride.position;
            }

            if (_cachedPlayerController == null && !_searchedUiRefs)
            {
                _cachedPlayerController = GetComponent<ThirdPersonCapsuleController>();
            }

            if (_cachedPlayerController != null && _cachedPlayerController.IsLeaning && _weaponPivot != null && _weaponPivot.parent != null)
            {
                return _weaponPivot.parent.position;
            }

            return transform.position + (Vector3.up * _muzzleHeight);
        }

        private Vector3 ResolveMuzzleWorldPosition()
        {
            if (_activeMuzzleTip != null)
            {
                return _activeMuzzleTip.position;
            }

            if (_muzzleTip != null)
            {
                return _muzzleTip.position;
            }

            if (_attackOriginOverride != null)
            {
                return _attackOriginOverride.position + (transform.right * 0.18f) - (Vector3.up * 0.12f);
            }

            if (_weaponPivot != null && _weaponPivot.parent != null)
            {
                Transform camTarget = _weaponPivot.parent;
                return camTarget.position + (camTarget.right * 0.18f) - (camTarget.up * 0.12f);
            }

            return transform.position + (Vector3.up * _muzzleHeight) + (transform.right * 0.18f);
        }

        private GameObject ResolveWeaponPrefab(string weaponId)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                return null;
            }

            if (_weaponPrefabOverrides.TryGetValue(weaponId, out GameObject custom))
            {
                return custom;
            }

            string path = GetFirstPersonWeaponResourcePath(weaponId);
            return !string.IsNullOrEmpty(path) ? Resources.Load<GameObject>(path) : null;
        }

        private GameObject ResolveAttachmentPrefab(WeaponAttachmentFlags flag)
        {
            if (_attachmentPrefabOverrides.TryGetValue(flag, out GameObject custom))
            {
                return custom;
            }

            string path = GetAttachmentResourcePath(flag);
            return !string.IsNullOrEmpty(path) ? Resources.Load<GameObject>(path) : null;
        }

        private bool IsAnyUiModalBlockingCombat()
        {
            return (_cachedInventoryOverlay != null && _cachedInventoryOverlay.IsOpen) ||
                   (_cachedPlayerController != null && _cachedPlayerController.IsInventoryOverlayOpen) ||
                   AlphaBugReportController.IsAnyModalOpenOrCapturing;
        }

        private void UpdateAimDownSights(float dt)
        {
            EnsureCameraAndUiReferences();

            bool canAds = _combatState != null &&
                          !_combatState.IsDead &&
                          _combatState.HasFirearm &&
                          _combatState.ActiveSlot == ActiveWeaponSlot.Firearm &&
                          !_combatState.IsReloading &&
                          !ItemUseMovementRules.AreCombatActionsBlocked(_isItemUseActive) &&
                          _weaponMotionState.CanFireOrAds &&
                          !IsAnyUiModalBlockingCombat();

            bool wantsAds = false;
            if (canAds)
            {
                if (_adsInputOverride.HasValue)
                {
                    wantsAds = _adsInputOverride.Value;
                }
                else
                {
                    Mouse mouse = Mouse.current;
                    bool playerDisabled = _cachedPlayerController != null && !_cachedPlayerController.enabled;
                    if (mouse != null && !playerDisabled)
                    {
                        if (_adsMode == InputHoldToggleMode.Toggle)
                        {
                            if (mouse.rightButton.wasPressedThisFrame)
                            {
                                _adsToggleActive = !_adsToggleActive;
                            }

                            wantsAds = _adsToggleActive;
                        }
                        else
                        {
                            _adsToggleActive = false;
                            wantsAds = mouse.rightButton.isPressed;
                        }
                    }
                    else if (playerDisabled)
                    {
                        _adsToggleActive = false;
                    }
                }
            }
            else
            {
                _adsToggleActive = false;
            }

            float speed = _adsBlendSpeed * Mathf.Clamp(ActiveFirearmStats.AdsSpeedMultiplier, 0.4f, 2.0f);
            _adsBlend01 = Mathf.MoveTowards(_adsBlend01, wantsAds ? 1f : 0f, dt * speed);
            _isAdsActive = _adsBlend01 > 0.5f;

            float targetAdsFov = ComputeTargetAdsFov();
            float desiredFov = Mathf.Lerp(_baseFov, targetAdsFov, _adsBlend01);
            ApplyCameraFov(desiredFov);
        }

        private float ComputeTargetAdsFov()
        {
            WeaponStatsSnapshot stats = ActiveFirearmStats;
            float drop = stats.AdsZoomFovDropDegrees > 0.1f
                ? stats.AdsZoomFovDropDegrees
                : (stats.HasOptic ? _opticAdsZoomDropDegrees : _adsZoomDropDegrees);
            if (!stats.HasScope3x && !stats.HasScope6x &&
                WeaponVisualCatalog.Shared.TryGetWeapon(stats.WeaponId, out WeaponVisualEntry entry))
            {
                drop = Math.Max(8f, drop + entry.AdsFovDropDelta);
            }

            return Mathf.Max(18f, _baseFov - drop);
        }

        private void ApplyCameraFov(float fov)
        {
            if (_cachedCinemachineCamera != null)
            {
                LensSettings lens = _cachedCinemachineCamera.Lens;
                if (Mathf.Abs(lens.FieldOfView - fov) > 0.005f)
                {
                    lens.FieldOfView = fov;
                    _cachedCinemachineCamera.Lens = lens;
                }
            }

            if (_cachedMainCamera != null && _cachedCinemachineCamera == null)
            {
                if (Mathf.Abs(_cachedMainCamera.fieldOfView - fov) > 0.005f)
                {
                    _cachedMainCamera.fieldOfView = fov;
                }
            }
        }

        private void EnsureCameraAndUiReferences()
        {
            if (_cachedMainCamera == null)
            {
                _cachedMainCamera = Camera.main;
            }

            if (!_searchedCameraRefs)
            {
                _searchedCameraRefs = true;
                _cachedCinemachineCamera = FindAnyObjectByType<CinemachineCamera>();
            }

            if (!_searchedUiRefs)
            {
                _searchedUiRefs = true;
                _cachedPlayerController = GetComponent<ThirdPersonCapsuleController>();
                _cachedInventoryOverlay = FindAnyObjectByType<RaidInventoryOverlayController>();
            }

            if (!_baseFovCaptured)
            {
                if (_hasConfiguredBaseFov)
                {
                    _baseFov = _configuredBaseFov;
                    _baseFovCaptured = true;
                }
                else if (_cachedCinemachineCamera != null)
                {
                    _baseFov = _cachedCinemachineCamera.Lens.FieldOfView > 10f
                        ? _cachedCinemachineCamera.Lens.FieldOfView
                        : _defaultBaseFov;
                    _baseFovCaptured = true;
                }
                else if (_cachedMainCamera != null)
                {
                    _baseFov = _cachedMainCamera.fieldOfView > 10f
                        ? _cachedMainCamera.fieldOfView
                        : _defaultBaseFov;
                    _baseFovCaptured = true;
                }
            }
        }

        private void StepWeaponSwayAndBreath(float dt)
        {
            bool isFirearmActive = _combatState != null &&
                                   !_combatState.IsDead &&
                                   _combatState.HasFirearm &&
                                   _combatState.ActiveSlot == ActiveWeaponSlot.Firearm;

            bool wantsHoldBreath = false;
            if (_isAdsActive && isFirearmActive && !ItemUseMovementRules.AreCombatActionsBlocked(_isItemUseActive) && !IsAnyUiModalBlockingCombat())
            {
                if (_breathHoldOverrideForTests.HasValue)
                {
                    wantsHoldBreath = _breathHoldOverrideForTests.Value;
                }
                else
                {
                    Keyboard kb = Keyboard.current;
                    bool playerDisabled = _cachedPlayerController != null && !_cachedPlayerController.enabled;
                    wantsHoldBreath = kb != null && !playerDisabled && kb.leftShiftKey.isPressed;
                }
            }

            float armStaminaRatio01 = 1f;
            if (_combatState != null && _combatState.EffectiveMaxCombatStamina > 0.001f)
            {
                armStaminaRatio01 = Mathf.Clamp01(_combatState.CurrentCombatStamina / _combatState.EffectiveMaxCombatStamina);
            }

            float hpRatio01 = _externalHpRatio01;
            if (_combatState != null)
            {
                int maxHp = _combatState.EffectiveMaxHp > 0 ? _combatState.EffectiveMaxHp : _combatState.MaxHp;
                if (maxHp > 0)
                {
                    float combatHpRatio = Mathf.Clamp01((float)_combatState.CurrentHp / maxHp);
                    hpRatio01 = Mathf.Min(hpRatio01, combatHpRatio);
                }
            }

            _lastSwayResult = _swayState.Step(
                dt,
                _adsBlend01,
                isFirearmActive ? ActiveFirearmAttachments : WeaponAttachmentFlags.None,
                isFirearmActive,
                IsCrouchingForCombat,
                wantsHoldBreath,
                armStaminaRatio01,
                _externalIsBleeding,
                hpRatio01);

            if (_lastSwayResult.BreathHoldStartedThisStep)
            {
                ResolveAmbientAndFoley()?.PlayBreathHold(inhale: true);
            }
            else if (_lastSwayResult.BreathHoldEndedThisStep)
            {
                ResolveAmbientAndFoley()?.PlayBreathHold(inhale: false);
            }
        }

        private void UpdateWeaponAnimation(float dt)
        {
            if (_weaponPivot == null)
            {
                return;
            }

            FpWeaponPoseOffset switchPose = _weaponMotionState.EvaluateCurrentSwitchPose();
            FpWeaponPoseOffset reloadPose = (_combatState != null && _combatState.IsReloading)
                ? FpWeaponMotionCurves.EvaluateReloadPose(
                    _combatState.IsShotgunShellReload,
                    _combatState.ActiveShotgunReloadPhase,
                    _combatState.ReloadProgress01,
                    _combatState.ShotgunShellStageProgress01)
                : FpWeaponPoseOffset.Zero;
            FpWeaponPoseOffset itemUsePose = FpWeaponMotionCurves.EvaluateItemUseLowerPose(_itemUseLowerBlend01);

            if (_fpArmsController != null)
            {
                float lhBlend = reloadPose.LeftHandIkBlend01;
                Vector3 lhOffset = lhBlend > 0.0001f
                    ? new Vector3(reloadPose.LeftHandLocalOffsetX, reloadPose.LeftHandLocalOffsetY, reloadPose.LeftHandLocalOffsetZ)
                    : Vector3.zero;
                _fpArmsController.SetReloadLeftHandOverride(lhBlend, lhOffset);
            }

            Vector3 motionPos = new Vector3(
                switchPose.PosX + reloadPose.PosX + itemUsePose.PosX,
                switchPose.PosY + reloadPose.PosY + itemUsePose.PosY,
                Mathf.Max(FpWeaponMotionCurves.MinSafePosZ, switchPose.PosZ + reloadPose.PosZ + itemUsePose.PosZ));
            Vector3 motionEuler = new Vector3(
                switchPose.PitchDeg + reloadPose.PitchDeg + itemUsePose.PitchDeg,
                switchPose.YawDeg + reloadPose.YawDeg + itemUsePose.YawDeg,
                switchPose.RollDeg + reloadPose.RollDeg + itemUsePose.RollDeg);
            Quaternion motionRot = motionEuler.sqrMagnitude > 0.000001f
                ? Quaternion.Euler(motionEuler)
                : Quaternion.identity;

            Quaternion swayRot = (_adsBlend01 > 0.001f &&
                _combatState != null &&
                _combatState.ActiveSlot == ActiveWeaponSlot.Firearm &&
                _combatState.HasFirearm &&
                (Mathf.Abs(_lastSwayResult.PitchOffsetDegrees) > 0.0001f || Mathf.Abs(_lastSwayResult.YawOffsetDegrees) > 0.0001f))
                ? Quaternion.Euler(_lastSwayResult.PitchOffsetDegrees, _lastSwayResult.YawOffsetDegrees, 0f)
                : Quaternion.identity;

            Vector3 adsPos = _hasComputedAdsPivotLocalPos ? _computedAdsPivotLocalPos : _weaponPivotAdsLocalPos;
            if (!_hasComputedAdsPivotLocalPos && _combatState != null && _combatState.ActiveSlot == ActiveWeaponSlot.Firearm && ActiveFirearmStats.HasOptic)
            {
                adsPos += _weaponPivotOpticAdsOffset;
            }

            Vector3 restingPos = Vector3.Lerp(_weaponPivotBaseLocalPos, adsPos, _adsBlend01);
            Quaternion restingRot = Quaternion.Slerp(_weaponPivotBaseLocalRot, Quaternion.identity, _adsBlend01);

            Vector3 bobOffset = Vector3.zero;
            if (_isMovingForBob && !IsAirborne && _cameraBobIntensity > 0.001f)
            {
                float bobSpeed = _isSprintingForBob ? 12.5f : 8.0f;
                float bobAmp = (_isSprintingForBob ? 0.022f : 0.011f) * _cameraBobIntensity * Mathf.Lerp(1.0f, 0.22f, _adsBlend01);
                _bobPhase += dt * bobSpeed;
                bobOffset = new Vector3(
                    Mathf.Cos(_bobPhase) * bobAmp,
                    Mathf.Abs(Mathf.Sin(_bobPhase)) * -bobAmp,
                    0f);
            }
            else
            {
                _bobPhase = 0f;
            }

            if (_fpArmsController != null && _fpArmsController.IsUnarmedFistsMode)
            {
                const float twoPi = Mathf.PI * 2f;
                const float fourPi = Mathf.PI * 4f;
                bool movingGrounded = _isMovingForBob && !IsAirborne;
                float targetMove = movingGrounded ? 1f : 0f;
                float targetSprint = movingGrounded && _isSprintingForBob ? 1f : 0f;
                float targetCrouch = IsCrouchingForCombat ? 1f : 0f;

                _unarmedMoveBlend01 = Mathf.MoveTowards(_unarmedMoveBlend01, targetMove, dt * 9.0f);
                _unarmedSprintBlend01 = Mathf.MoveTowards(_unarmedSprintBlend01, targetSprint, dt * 7.0f);
                _unarmedCrouchBlend01 = Mathf.MoveTowards(_unarmedCrouchBlend01, targetCrouch, dt * 8.0f);

                _unarmedIdlePhase += dt * FpUnarmedMotionCurves.IdleSpeedRadPerSec;
                if (_unarmedIdlePhase >= fourPi)
                {
                    _unarmedIdlePhase -= fourPi;
                }

                if (_unarmedMoveBlend01 > 0.001f)
                {
                    float strideSpeed = FpUnarmedMotionCurves.ComputeStrideSpeedRadPerSec(_unarmedSprintBlend01, _unarmedCrouchBlend01);
                    _unarmedStridePhase += dt * strideSpeed;
                    if (_unarmedStridePhase >= twoPi)
                    {
                        _unarmedStridePhase -= twoPi;
                    }
                }
                else
                {
                    _unarmedStridePhase = 0f;
                }

                _fpArmsController.SetUnarmedLocomotionMotion(
                    _unarmedIdlePhase,
                    _unarmedStridePhase,
                    _unarmedMoveBlend01,
                    _unarmedSprintBlend01,
                    _unarmedCrouchBlend01,
                    _cameraBobIntensity);
            }
            else
            {
                _unarmedMoveBlend01 = 0f;
                _unarmedSprintBlend01 = 0f;
                _unarmedCrouchBlend01 = 0f;
                _unarmedStridePhase = 0f;
            }

            _meleeBounceTimer = Mathf.Max(0f, _meleeBounceTimer - dt);

            if (_meleeHitStopRemaining > 0f)
            {
                // Local viewmodel-only hit-stop (never modifies global Time.timeScale for Co-op NGO safety).
                _meleeHitStopRemaining = Mathf.Max(0f, _meleeHitStopRemaining - dt);
                float jitter = Mathf.Sin(Time.unscaledTime * 190f) * 0.008f;
                _weaponPivot.localPosition = restingPos + bobOffset + motionPos + _meleeSwingFrozenOffset + new Vector3(jitter, jitter * 0.6f, 0f);
                _weaponPivot.localRotation = restingRot * swayRot * motionRot * _meleeSwingFrozenRot;
                return;
            }

            if (_meleeSwingTimer > 0f)
            {
                _meleeSwingTimer = Mathf.Max(0f, _meleeSwingTimer - dt);
                float progress = 1f - (_meleeSwingTimer / Mathf.Max(0.05f, _activeMeleeSwingDuration));
                CombatImpactRules.EvaluateMeleeSwingPhase(progress, out float swingArc01, out float windup01, out _);
                if (_fpArmsController != null && _fpArmsController.IsUnarmedFistsMode)
                {
                    _fpArmsController.SetUnarmedPunchSwing(swingArc01, windup01, _unarmedPunchActiveLeft);
                    _weaponPivot.localPosition = restingPos + bobOffset + motionPos;
                    _weaponPivot.localRotation = restingRot * swayRot * motionRot;
                    return;
                }

                EvaluateMeleePose(ActiveMeleeWeaponId, swingArc01, windup01, out Vector3 swingOffset, out Quaternion swingRot);

                if (_meleeBounceTimer > 0f)
                {
                    float bounce = _meleeBounceTimer / 0.14f;
                    swingOffset += new Vector3(0.06f * bounce, 0.04f * bounce, -0.14f * bounce);
                    swingRot *= Quaternion.Euler(-16f * bounce, 12f * bounce, -10f * bounce);
                }

                _meleeSwingFrozenOffset = swingOffset;
                _meleeSwingFrozenRot = swingRot;
                _weaponPivot.localPosition = restingPos + bobOffset + motionPos + swingOffset;
                _weaponPivot.localRotation = restingRot * swayRot * motionRot * swingRot;
                return;
            }

            if (_fpArmsController != null && _fpArmsController.IsUnarmedFistsMode)
            {
                _fpArmsController.SetUnarmedPunchSwing(0f, 0f, _unarmedPunchActiveLeft);
            }

            if (_recoilTimer > 0f)
            {
                _recoilTimer = Mathf.Max(0f, _recoilTimer - dt);
                float kick = Mathf.Sin((1f - (_recoilTimer / Mathf.Max(0.04f, _activeRecoilDuration))) * Mathf.PI);
                float kickZ = -0.075f * _activeRecoilScale * kick;
                float kickY = 0.020f * _activeRecoilScale * kick;
                float kickPitch = -13f * _activeRecoilScale * kick;

                _weaponPivot.localPosition = restingPos + bobOffset + motionPos + new Vector3(0f, kickY, kickZ);
                _weaponPivot.localRotation = restingRot * swayRot * motionRot * Quaternion.Euler(kickPitch, 0f, 0f);
                return;
            }

            _weaponPivot.localPosition = restingPos + bobOffset + motionPos;
            _weaponPivot.localRotation = restingRot * swayRot * motionRot;
        }

        private void ResetTransientCombatTimers()
        {
            _meleeSwingTimer = 0f;
            _meleeHitStopRemaining = 0f;
            _meleeBounceTimer = 0f;
            _barrelHeat01 = 0f;
            _afterSmokeTimer = 0f;
            _meleeSwingFrozenOffset = Vector3.zero;
            _meleeSwingFrozenRot = Quaternion.identity;
            LastMeleeHitStopSeconds = 0f;
            LastHitZone = CombatHitZone.Body;
            LastKilledTarget = null;
            LastKillWasHeadshot = false;
            LastImpactSurface = CombatSurfaceType.None;
            _recoilTimer = 0f;
            _unarmedIdlePhase = 0f;
            _unarmedStridePhase = 0f;
            _unarmedMoveBlend01 = 0f;
            _unarmedSprintBlend01 = 0f;
            _unarmedCrouchBlend01 = 0f;
            _adsBlend01 = 0f;
            _isAdsActive = false;
            _adsToggleActive = false;
            _weaponMotionState.Reset();
            _swayState.Reset();
            _lastSwayResult = new WeaponSwayStepResult(0f, 0f, 0f, 1f, false, false, false, false, false);
            _itemUseLowerBlend01 = 0f;
            _isItemUseActive = false;
            _externalIsBleeding = false;
            _externalHpRatio01 = 1f;
            _hasPendingClientFireMode = false;
            _clientAutoFireCooldown = 0f;
            _clientBurstShotsRemaining = 0;
            _actionEventSeq = 0;
            _actionEventKind = 0;
            IsAirborne = false;
            if (_muzzleFlashObject != null)
            {
                _muzzleFlashObject.SetActive(false);
            }

            for (int i = 0; i < _tracerPool.Length; i++)
            {
                _tracerPool[i]?.Hide();
            }
        }

        private void EnsureInitialized()
        {
            if (_config == null)
            {
                _config = JsonConfigLoader.LoadCombatAndNoise(_combatConfigJson);
            }

            if (_weaponCatalog == null)
            {
                _weaponCatalog = JsonConfigLoader.LoadWeaponCatalog(_weaponsConfigJson);
            }

            if (_combatState == null)
            {
                _combatState = new PlayerCombatState(_config);
                _combatState.ReloadStageTriggered += HandleReloadStageTriggered;
            }

            if (_noiseBus == null)
            {
                _noiseBus = new NoiseEventBus();
            }
        }

        private void OnDestroy()
        {
            if (_combatState != null)
            {
                _combatState.ReloadStageTriggered -= HandleReloadStageTriggered;
            }

            for (int i = 0; i < _tracerPool.Length; i++)
            {
                _tracerPool[i]?.Dispose();
                _tracerPool[i] = null;
            }
        }

        private void ShowAnimatedTracerPath(Vector3[] points, int pointCount, WeaponStatsSnapshot stats, CombatWeaponFeelProfile profile)
        {
            if (points == null || pointCount < 2)
            {
                return;
            }

            CombatTracerPresenter presenter = _tracerPool[_tracerPoolCursor];
            if (presenter == null)
            {
                presenter = new CombatTracerPresenter($"CombatTracerLine_{_tracerPoolCursor}");
                _tracerPool[_tracerPoolCursor] = presenter;
            }

            _tracerPoolCursor = (_tracerPoolCursor + 1) % _tracerPool.Length;

            Color headColor;
            Color tailColor;
            if (stats.IsSuppressed)
            {
                headColor = new Color(ZseArtPalette.WeatheredPlaster.r, ZseArtPalette.WeatheredPlaster.g, ZseArtPalette.WeatheredPlaster.b, 0.35f);
                tailColor = new Color(ZseArtPalette.AsphaltSlate.r, ZseArtPalette.AsphaltSlate.g, ZseArtPalette.AsphaltSlate.b, 0.05f);
            }
            else if (string.Equals(stats.WeaponId, "gun_dmr_sks", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(stats.WeaponId, "gun_sniper_308", StringComparison.OrdinalIgnoreCase))
            {
                headColor = ZseArtPalette.FlashlightBeamWarm;
                tailColor = new Color(ZseArtPalette.QuarantineAmber.r, ZseArtPalette.QuarantineAmber.g, ZseArtPalette.QuarantineAmber.b, 0.25f);
            }
            else
            {
                headColor = ZseArtPalette.AutumnSunWarm;
                tailColor = new Color(ZseArtPalette.QuarantineAmber.r, ZseArtPalette.QuarantineAmber.g, ZseArtPalette.QuarantineAmber.b, 0.18f);
            }

            float speed = Mathf.Max(40f, profile.TracerSpeedMps);
            float streakLen = Mathf.Max(0.4f, profile.TracerLengthMeters);
            float width = Mathf.Max(0.008f, profile.TracerWidthMeters);
            float minDur = Mathf.Clamp(_tracerDurationSeconds * 0.45f, 0.035f, 0.08f);
            float maxDur = Mathf.Clamp(_tracerDurationSeconds * 2.8f, 0.16f, 0.35f);
            presenter.ShowAnimatedStreak(transform, points, pointCount, headColor, tailColor, width, speed, streakLen, minDur, maxDur);
        }

        private void TriggerMuzzleFireVfx(Vector3 aimDirection, WeaponStatsSnapshot firearmStats, int pelletCount, bool isFirstPerson)
        {
            ZseCombatAndWorldVfx vfx = ZseCombatAndWorldVfx.FindOrResolve(ref _cachedVfx);
            if (vfx == null)
            {
                return;
            }

            Vector3 fwd = aimDirection.sqrMagnitude > 0.0001f ? aimDirection.normalized : transform.forward;
            Vector3 upRef = Mathf.Abs(fwd.y) > 0.94f ? Vector3.right : Vector3.up;
            Vector3 right = Vector3.Cross(upRef, fwd).normalized;
            Vector3 up = Vector3.Cross(fwd, right).normalized;

            var evt = new CombatMuzzleFireEvent
            {
                MuzzlePosition = ResolveMuzzleWorldPosition(),
                MuzzleForward = fwd,
                MuzzleRight = right,
                MuzzleUp = up,
                WeaponId = firearmStats.WeaponId,
                Attachments = firearmStats.Attachments,
                PelletCount = Math.Max(1, pelletCount),
                IsFirstPerson = isFirstPerson,
                BarrelHeat01 = _barrelHeat01
            };
            vfx.PlayMuzzleFire(in evt);
        }

        private void DispatchCombatImpact(in CombatImpactEvent evt, ZseCombatAndWorldVfx vfx)
        {
            if (ImpactResolved != null)
            {
                ImpactResolved.Invoke(evt);
            }
            else if (vfx != null)
            {
                vfx.PlayImpact(in evt);
            }
        }

        private void ApplyWeaponCameraKick(CombatWeaponFeelProfile profile, bool isCrouching, float strengthMultiplier)
        {
            EnsureCameraAndUiReferences();
            if (_cachedPlayerController == null)
            {
                return;
            }

            float adsScale = Mathf.Lerp(1.0f, 0.72f, _adsBlend01);
            float crouchScale = isCrouching ? 0.80f : 1.0f;
            float scale = adsScale * crouchScale * Mathf.Max(0f, strengthMultiplier);
            _kickYawSign = -_kickYawSign;
            _cachedPlayerController.AddCameraKick(
                -profile.CameraKickPitchDegrees * scale,
                profile.CameraKickYawDegrees * _kickYawSign * scale,
                profile.CameraKickRollDegrees * _kickYawSign * scale);
        }

        private void TriggerLocalMeleeHitStop(float seconds, string meleeWeaponId)
        {
            _meleeHitStopRemaining = Mathf.Max(_meleeHitStopRemaining, seconds);
            LastMeleeHitStopSeconds = seconds;
            EvaluateMeleePose(meleeWeaponId, swingArc01: 0.85f, windup01: 0f, out _meleeSwingFrozenOffset, out _meleeSwingFrozenRot);
        }

        private static void EvaluateMeleePose(
            string meleeWeaponId,
            float swingArc01,
            float windup01,
            out Vector3 swingOffset,
            out Quaternion swingRot)
        {
            Vector3 swingEnd = new Vector3(48f, -68f, 52f);
            float lateralAmp = 0.34f;
            if (WeaponVisualCatalog.Shared.TryGetWeapon(meleeWeaponId, out WeaponVisualEntry mEntry))
            {
                swingEnd = mEntry.MeleeSwingEndEuler;
                lateralAmp = mEntry.MeleeSwingLateralAmp;
            }

            Vector3 windupOffset = new Vector3(0.055f * windup01, 0.055f * windup01, -0.095f * windup01);
            Vector3 arcOffset = new Vector3(-lateralAmp * swingArc01, 0.06f * swingArc01, 0.22f * swingArc01);
            swingOffset = windupOffset + arcOffset;

            float pitch = Mathf.Lerp(-12f, swingEnd.x, swingArc01) - (18f * windup01);
            float yaw = Mathf.Lerp(10f, swingEnd.y, swingArc01) + (18f * windup01);
            float roll = Mathf.Lerp(5f, swingEnd.z, swingArc01) - (14f * windup01);
            swingRot = Quaternion.Euler(pitch, yaw, roll);
        }

        public static Vector3 ResolveMeleeContactPoint(
            Vector3 origin,
            Vector3 direction,
            float rangeMeters,
            IDamageableTarget target,
            Transform ignoredAttackerRoot,
            RaycastHit[] hitBuffer,
            out Vector3 hitNormal)
        {
            return ResolveMeleeContactPointWithCollider(origin, direction, rangeMeters, target, ignoredAttackerRoot, hitBuffer, out hitNormal, out _);
        }

        public static Vector3 ResolveMeleeContactPointWithCollider(
            Vector3 origin,
            Vector3 direction,
            float rangeMeters,
            IDamageableTarget target,
            Transform ignoredAttackerRoot,
            RaycastHit[] hitBuffer,
            out Vector3 hitNormal,
            out Collider hitCollider)
        {
            Vector3 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
            hitNormal = -dir;
            hitCollider = null;
            if (target == null)
            {
                return origin + (dir * (rangeMeters * 0.7f));
            }

            if (hitBuffer != null && hitBuffer.Length > 0)
            {
                int count = Physics.RaycastNonAlloc(
                    origin,
                    dir,
                    hitBuffer,
                    rangeMeters + 0.65f,
                    ZsePhysicsLayers.BallisticRaycastMask,
                    QueryTriggerInteraction.Ignore);

                float bestDist = float.MaxValue;
                float bestWorldObstacleDist = float.MaxValue;
                bool found = false;
                Vector3 bestPt = Vector3.zero;
                Vector3 bestNormal = -dir;
                Collider bestCol = null;
                RaycastHit bestHit = default;
                for (int i = 0; i < count; i++)
                {
                    RaycastHit h = hitBuffer[i];
                    if (h.collider == null) continue;
                    if (ignoredAttackerRoot != null && (h.transform == ignoredAttackerRoot || h.transform.IsChildOf(ignoredAttackerRoot))) continue;
                    IDamageableTarget hitTargetComp = h.collider.GetComponentInParent<IDamageableTarget>();
                    if (hitTargetComp == null && h.distance < bestWorldObstacleDist)
                    {
                        bestWorldObstacleDist = h.distance;
                    }

                    if (!ReferenceEquals(hitTargetComp, target)) continue;
                    if (h.distance < bestDist)
                    {
                        bestDist = h.distance;
                        bestPt = h.point;
                        bestNormal = h.normal.sqrMagnitude > 0.0001f ? h.normal : -dir;
                        bestCol = h.collider;
                        bestHit = h;
                        found = true;
                    }
                }

                if (found)
                {
                    if (CombatHitZoneResolver.TryPreferDedicatedHeadHit(hitBuffer, count, bestWorldObstacleDist, ref bestHit, ref bestDist))
                    {
                        bestPt = bestHit.point;
                        bestNormal = bestHit.normal.sqrMagnitude > 0.0001f ? bestHit.normal : -dir;
                        bestCol = bestHit.collider;
                    }

                    hitNormal = bestNormal;
                    hitCollider = bestCol;
                    return bestPt;
                }
            }

            Vector3 headCenter = target.HeadWorldPosition;
            float headRadius = Mathf.Max(0.05f, target.HeadHitRadiusMeters);
            float t = Mathf.Clamp(Vector3.Dot(headCenter - origin, dir), 0f, rangeMeters + 0.45f);
            Vector3 rayPt = origin + (dir * t);
            if ((rayPt - headCenter).sqrMagnitude <= headRadius * headRadius)
            {
                return headCenter;
            }

            return target.WorldPosition + (Vector3.up * 1.15f);
        }

        public static Vector3 ResolveMeleeContactPoint(
            Vector3 origin,
            Vector3 direction,
            float rangeMeters,
            IDamageableTarget target)
        {
            return ResolveMeleeContactPoint(origin, direction, rangeMeters, target, null, null, out _);
        }

        private void HandleReloadStageTriggered(WeaponReloadFoleyStage stage, int variantIndex)
        {
            PlayReloadStageAudioInternal(stage, variantIndex);
        }

        private void PlayReloadStageAudioInternal(WeaponReloadFoleyStage stage, int variantIndex)
        {
            LastPlayedReloadStage = stage;
            ReloadStageAudioPlayCount++;

            ZseAmbientAndFoleyController foley = ResolveAmbientAndFoley();
            if (foley != null && foley.PlayReloadStage(stage, variantIndex))
            {
                return;
            }

            ResolveAudio()?.PlayReloadClick();
        }

        private ZseAmbientAndFoleyController ResolveAmbientAndFoley()
        {
            if (_cachedAmbientAndFoley == null)
            {
                _cachedAmbientAndFoley = FindAnyObjectByType<ZseAmbientAndFoleyController>();
            }

            return _cachedAmbientAndFoley;
        }

        private ZseProceduralAudio ResolveAudio()
        {
            if (_cachedAudio == null)
            {
                _cachedAudio = FindAnyObjectByType<ZseProceduralAudio>();
            }

            return _cachedAudio;
        }

        private static float ResolveMeleeSwingDuration(string meleeWeaponId)
        {
            return WeaponVisualCatalog.Shared.TryGetWeaponOrFallback(meleeWeaponId, out WeaponVisualEntry entry)
                ? entry.MeleeSwingDuration
                : BaseMeleeSwingDuration;
        }

        public static string GetFirstPersonWeaponResourcePath(string weaponId)
        {
            return WeaponVisualCatalog.Shared.GetFirstPersonResourcePath(weaponId);
        }

        public static string GetWorldWeaponResourcePath(string weaponId)
        {
            return WeaponVisualCatalog.Shared.GetWorldResourcePath(weaponId);
        }

        public static string GetAttachmentResourcePath(WeaponAttachmentFlags singleFlag)
        {
            return WeaponVisualCatalog.Shared.GetAttachmentResourcePath(singleFlag);
        }

        public static string GetAnchorNameForFlag(WeaponAttachmentFlags singleFlag)
        {
            return WeaponVisualCatalog.Shared.GetMountAnchorName(singleFlag);
        }

        private static Transform FindDescendantByName(Transform root, string targetName)
        {
            if (root == null || string.IsNullOrEmpty(targetName))
            {
                return null;
            }

            Transform[] children = root.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < children.Length; i++)
            {
                if (string.Equals(children[i].name, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return children[i];
                }
            }

            return null;
        }

        private static void StripCollidersAndLights(GameObject root)
        {
            if (root == null) return;

            Collider[] cols = root.GetComponentsInChildren<Collider>(includeInactive: true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null)
                {
                    cols[i].enabled = false;
                    DestroyRuntimeObject(cols[i]);
                }
            }

            // Strictly 1 active SpotLight (PlayerFlashlight on CameraTarget): strip any accidental light on weapon/mod FBX.
            Light[] lights = root.GetComponentsInChildren<Light>(includeInactive: true);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null)
                {
                    lights[i].enabled = false;
                    DestroyRuntimeObject(lights[i]);
                }
            }
        }

        private static void DestroyRuntimeObject(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying)
            {
                Destroy(obj);
            }
            else
            {
                DestroyImmediate(obj);
            }
        }
    }
}
