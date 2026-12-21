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

        private readonly Collider[] _meleeOverlapBuffer = new Collider[24];
        private readonly RaycastHit[] _meleeLosBuffer = new RaycastHit[16];
        private readonly List<MeleeTargetCandidate> _meleeCandidatesScratch = new List<MeleeTargetCandidate>(8);
        private readonly HashSet<IDamageableTarget> _meleeSeenTargetsScratch = new HashSet<IDamageableTarget>();
        private readonly RaycastHit[] _firearmRaycastBuffer = new RaycastHit[24];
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
        private Vector3 _muzzleFlashBaseScale = new Vector3(0.11f, 0.11f, 0.16f);

        private Vector3 _weaponPivotBaseLocalPos = new Vector3(0.28f, -0.24f, 0.50f);
        private Quaternion _weaponPivotBaseLocalRot = Quaternion.identity;
        private Vector3 _computedAdsPivotLocalPos = new Vector3(0.06f, -0.155f, 0.36f);
        private bool _hasComputedAdsPivotLocalPos;
        private float _meleeSwingTimer;
        private float _activeMeleeSwingDuration = BaseMeleeSwingDuration;
        private float _recoilTimer;
        private float _activeRecoilDuration = BaseRecoilDuration;
        private float _activeRecoilScale = 1.0f;
        private float _muzzleFlashTimer;
        private float _bobPhase;
        private bool _isMovingForBob;
        private bool _isSprintingForBob;
        private bool _hasPendingClientWeaponSwitch;
        private ActiveWeaponSlot _pendingClientWeaponSlot;
        private float _pendingClientWeaponSwitchDeadline;
        private bool _hasPendingClientFireMode;
        private WeaponFireMode _pendingClientFireMode;
        private float _pendingClientFireModeDeadline;
        private float _clientAutoFireCooldown;
        private int _clientBurstShotsRemaining;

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

        public WeaponStatsSnapshot ActiveWeaponStats => _combatState != null && _combatState.ActiveSlot == ActiveWeaponSlot.Firearm
            ? ActiveFirearmStats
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

        /// <summary>
        /// BUG-066: Hides or restores both the active weapon pivot and the First-Person arms rig
        /// (e.g., when a Co-op client extracts or enters Spectator mode).
        /// </summary>
        public void SetFirstPersonViewmodelsVisible(bool visible)
        {
            if (_weaponPivot != null)
            {
                _weaponPivot.gameObject.SetActive(visible);
            }

            if (_fpArmsController != null)
            {
                _fpArmsController.SetArmsVisible(visible);
            }
        }
        public Vector3 ActiveMuzzleWorldPosition => ResolveMuzzleWorldPosition();
        public float LastMuzzleFlashScale { get; private set; } = 1.0f;
        public bool LastFireWasSuppressed { get; private set; }
        public int LastShotPelletCount { get; private set; }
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

            if (_muzzleFlashObject != null)
            {
                _muzzleFlashBaseScale = _muzzleFlashObject.transform.localScale;
                if (_muzzleFlashBaseScale.sqrMagnitude < 0.0001f)
                {
                    _muzzleFlashBaseScale = new Vector3(0.11f, 0.11f, 0.16f);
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

            if (_muzzleFlashTimer > 0f && _muzzleFlashObject != null)
            {
                _muzzleFlashTimer -= dt;
                if (_muzzleFlashTimer <= 0f)
                {
                    _muzzleFlashObject.SetActive(false);
                }
            }

            UpdateAimDownSights(dt);
            UpdateWeaponAnimation(dt);
            if (_fpArmsController != null && _fpArmsController.IsArmsVisible)
            {
                _fpArmsController.SolveArmsNow(_adsBlend01);
            }
        }

        private void LateUpdate()
        {
            if (_fpArmsController != null && _fpArmsController.IsArmsVisible)
            {
                _fpArmsController.SolveArmsNow(_adsBlend01);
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
            return _combatState.GetEffectiveSpreadDegrees(_adsBlend01, IsCrouchingForCombat);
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

            _combatState.ResetFromRaidLoadout(loadout, ammoItemId, _weaponCatalog);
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
            _clientBurstShotsRemaining = 0;
            _clientAutoFireCooldown = 0f;
            _hasPendingClientFireMode = false;
            _adsBlend01 = 0f;
            _isAdsActive = false;
            SyncWeaponVisuals();
        }

        public void ApplyProgressionModifiers(PlayerProgressionModifiers modifiers)
        {
            EnsureInitialized();
            _combatState.ApplyProgressionModifiers(modifiers);
        }

        public bool TickLocomotionAndTimers(double deltaSeconds, bool isMoving, bool wantsSprint)
        {
            EnsureInitialized();
            if (!IsAuthority)
            {
                // Issue #38: Client predicts the shared leg-stamina sprint rule (drain + hysteresis) instead of
                // only checking "stamina > 5" against a never-draining Host value; Host snapshot stays authoritative.
                float dt = (float)Math.Max(0.0, double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) ? 0.0 : deltaSeconds);
                if (_clientAutoFireCooldown > 0f)
                {
                    _clientAutoFireCooldown = Mathf.Max(0f, _clientAutoFireCooldown - dt);
                }

                _isMovingForBob = isMoving;
                _isSprintingForBob = _combatState.TickLocomotionPrediction(deltaSeconds, isMoving, wantsSprint);
                return _isSprintingForBob;
            }

            Vector3 pos = transform.position;
            bool sprinting = _combatState.Tick(deltaSeconds, isMoving, wantsSprint, new SimVector3(pos.x, pos.y, pos.z), _noiseBus);
            _isMovingForBob = isMoving;
            _isSprintingForBob = sprinting;
            return sprinting;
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
            if (IsAuthority)
            {
                if (_combatState.ShouldAttemptFire(triggerPressedThisFrame, triggerHeld))
                {
                    RequestAttack(aimDirection);
                }

                return;
            }

            if (_combatState.IsDead || _combatState.IsReloading)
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

        public bool RequestSwitchWeapon(ActiveWeaponSlot slot)
        {
            EnsureInitialized();
            if (!IsAuthority)
            {
                RaidAuthorityNetworkState netAuth = ResolveClientNetAuth();
                if (netAuth != null && netAuth.IsSpawned)
                {
                    byte slotIdx = slot == ActiveWeaponSlot.Firearm ? (byte)1 : (byte)0;
                    netAuth.RequestClientWeaponSwitchServerRpc(slotIdx);
                    if (_combatState.SwitchWeapon(slot))
                    {
                        // BUG-062: Protect optimistic client switch against stale 1-frame snapshot snap-back
                        _hasPendingClientWeaponSwitch = true;
                        _pendingClientWeaponSlot = slot;
                        _pendingClientWeaponSwitchDeadline = Time.unscaledTime + 0.45f;
                        _clientBurstShotsRemaining = 0;
                        _clientAutoFireCooldown = 0f;
                        if (slot != ActiveWeaponSlot.Firearm)
                        {
                            _adsBlend01 = 0f;
                            _isAdsActive = false;
                        }
                        SyncWeaponVisuals();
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
                }

                SyncWeaponVisuals();
            }

            return switched;
        }

        public bool RequestReload()
        {
            EnsureInitialized();
            if (!IsAuthority)
            {
                RaidAuthorityNetworkState netAuth = ResolveClientNetAuth();
                if (netAuth != null && netAuth.IsSpawned)
                {
                    netAuth.RequestClientReloadServerRpc();
                    _clientBurstShotsRemaining = 0;
                    _clientAutoFireCooldown = 0f;
                    _adsBlend01 = 0f;
                    _isAdsActive = false;
                    return true;
                }
                return false;
            }

            bool started = _combatState.TryStartReload();
            if (started)
            {
                _adsBlend01 = 0f;
                _isAdsActive = false;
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
                Physics.DefaultRaycastLayers,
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

            var simPos = new SimVector3(transform.position.x, transform.position.y, transform.position.z);
            var simFwd = new SimVector3(forward.x, 0f, forward.z);

            Vector3 center = transform.position + Vector3.up;
            int hitCount = Physics.OverlapSphereNonAlloc(center, range + 0.35f, _meleeOverlapBuffer, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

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
                var simTargetPos = new SimVector3(targetPos.x, targetPos.y, targetPos.z);
                if (!CoopFriendlyFireRules.IsInsideMeleeArc(simPos, simFwd, range, simTargetPos, out float dist, minFacingDot))
                {
                    continue;
                }

                if (!HasMeleeLineOfSight(origin, targetPos + Vector3.up, transform, target, _meleeLosBuffer))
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
            if (!IsAuthority)
            {
                RaidAuthorityNetworkState netAuth = ResolveClientNetAuth();
                if (netAuth != null && netAuth.IsSpawned)
                {
                    Vector3 clientDir = aimDirection.sqrMagnitude > 0.0001f ? aimDirection.normalized : transform.forward;
                    Vector3 clientOrigin = _attackOriginOverride != null
                        ? _attackOriginOverride.position
                        : transform.position + (Vector3.up * _muzzleHeight);
                    byte slotIdx = _combatState.ActiveSlot == ActiveWeaponSlot.Firearm ? (byte)1 : (byte)0;
                    netAuth.RequestClientAttackServerRpc(clientOrigin, clientDir, slotIdx);
                    return new AttackAttemptResult(true, _combatState.ActiveSlot, 0, ActiveWeaponStats.RangeMeters, default, AttackFailureReason.None);
                }

                return new AttackAttemptResult(false, _combatState.ActiveSlot, 0, 0f, default, AttackFailureReason.Dead);
            }

            Vector3 dir = aimDirection.sqrMagnitude > 0.0001f ? aimDirection.normalized : transform.forward;
            Vector3 origin = _attackOriginOverride != null
                ? _attackOriginOverride.position
                : transform.position + (Vector3.up * _muzzleHeight);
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
                _activeRecoilScale = _combatState.GetEffectiveRecoilScale(_adsBlend01, isCrouching);
                _activeRecoilDuration = BaseRecoilDuration * Mathf.Clamp(firearmStats.RecoilScale, 0.75f, 1.75f);
                _recoilTimer = _activeRecoilDuration;

                LastFireWasSuppressed = firearmStats.IsSuppressed;
                LastShotPelletCount = result.PelletCount;

                if (_muzzleFlashObject != null)
                {
                    float scaleFactor = firearmStats.IsSuppressed
                        ? 0.28f
                        : (result.PelletCount > 1 ? 1.45f : 1.0f);
                    LastMuzzleFlashScale = scaleFactor;
                    _muzzleFlashObject.transform.localScale = _muzzleFlashBaseScale * scaleFactor;
                    if (_activeMuzzleTip != null)
                    {
                        _muzzleFlashObject.transform.position = _activeMuzzleTip.position;
                    }

                    _muzzleFlashObject.SetActive(true);
                    _muzzleFlashTimer = firearmStats.IsSuppressed ? 0.024f : 0.055f;
                }
                else
                {
                    LastMuzzleFlashScale = firearmStats.IsSuppressed ? 0.28f : 1.0f;
                }

                hitTarget = ResolveFirearmHit(origin, dir, result, firearmStats, out killedTarget);
                RecordActionEvent(1);
            }
            else
            {
                _activeMeleeSwingDuration = ResolveMeleeSwingDuration(ActiveMeleeStats.WeaponId);
                _meleeSwingTimer = _activeMeleeSwingDuration;
                LastFireWasSuppressed = false;
                LastShotPelletCount = 1;
                hitTarget = ResolveMeleeHit(origin, dir, result, out killedTarget);
                RecordActionEvent(2);
            }

            AttackResolved?.Invoke(result, hitTarget, killedTarget);
            return result;
        }

        /// <summary>
        /// BUG-052: Plays authoritative combat VFX, recoil/swing animation, tracer, and fires AttackResolved
        /// (for ZseProceduralAudio + Hitmarker) on a remote Co-op client when the Host confirms a shot/swing/reload.
        /// </summary>
        public void PlayClientReplicatedCombatFeedback(
            byte feedbackKind,
            byte weaponSlot,
            bool hitTarget,
            bool killedTarget,
            Vector3 impactPoint)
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

            if (weaponSlot == 1)
            {
                WeaponStatsSnapshot firearmStats = ActiveFirearmStats;
                _activeRecoilScale = _combatState.GetEffectiveRecoilScale(_adsBlend01, IsCrouchingForCombat);
                _activeRecoilDuration = BaseRecoilDuration * Mathf.Clamp(firearmStats.RecoilScale, 0.75f, 1.75f);
                _recoilTimer = _activeRecoilDuration;
                LastFireWasSuppressed = firearmStats.IsSuppressed;
                LastShotPelletCount = Math.Max(1, firearmStats.PelletCount);

                if (_muzzleFlashObject != null)
                {
                    float scaleFactor = firearmStats.IsSuppressed
                        ? 0.28f
                        : (LastShotPelletCount > 1 ? 1.45f : 1.0f);
                    LastMuzzleFlashScale = scaleFactor;
                    _muzzleFlashObject.transform.localScale = _muzzleFlashBaseScale * scaleFactor;
                    if (_activeMuzzleTip != null)
                    {
                        _muzzleFlashObject.transform.position = _activeMuzzleTip.position;
                    }

                    _muzzleFlashObject.SetActive(true);
                    _muzzleFlashTimer = firearmStats.IsSuppressed ? 0.024f : 0.055f;
                }

                Vector3 tracerStart = ResolveMuzzleWorldPosition();
                if (tracerStart.sqrMagnitude < 0.0001f)
                {
                    tracerStart = transform.position + (Vector3.up * _muzzleHeight) + (transform.right * 0.18f);
                }

                Vector3 tracerEnd = impactPoint.sqrMagnitude > 0.001f
                    ? impactPoint
                    : tracerStart + (transform.forward * firearmStats.RangeMeters);
                Color tracerColor = firearmStats.IsSuppressed
                    ? new Color(0.75f, 0.78f, 0.80f, 0.45f)
                    : new Color(1.0f, 0.86f, 0.42f, 1.0f);
                float tracerWidth = firearmStats.IsSuppressed ? 0.014f : (LastShotPelletCount > 1 ? 0.024f : 0.032f);
                ShowTracer(tracerStart, tracerEnd, tracerColor, tracerWidth);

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
                WeaponStatsSnapshot meleeStats = ActiveMeleeStats;
                _activeMeleeSwingDuration = ResolveMeleeSwingDuration(meleeStats.WeaponId);
                _meleeSwingTimer = _activeMeleeSwingDuration;
                LastFireWasSuppressed = false;
                LastShotPelletCount = 1;

                Vector3 origin = _attackOriginOverride != null
                    ? _attackOriginOverride.position
                    : transform.position + (Vector3.up * _muzzleHeight);
                Vector3 flatDir = transform.forward;
                flatDir.y = 0f;
                if (flatDir.sqrMagnitude < 0.001f) flatDir = Vector3.forward;
                flatDir.Normalize();
                Vector3 side = Vector3.Cross(Vector3.up, flatDir).normalized;
                Vector3 swingStart = origin + (side * -0.75f) + (flatDir * 0.75f) + (Vector3.up * 0.15f);
                Vector3 swingEnd = origin + (side * 0.75f) + (flatDir * (meleeStats.RangeMeters * 0.88f)) - (Vector3.up * 0.15f);
                ShowTracer(swingStart, swingEnd, hitTarget ? new Color(0.95f, 0.28f, 0.22f, 1f) : new Color(0.90f, 0.86f, 0.70f, 0.95f), 0.10f);

                var confirmed = new AttackAttemptResult(
                    true,
                    ActiveWeaponSlot.Melee,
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

            loadout.SyncAmmoCount(targetAmmo, _combatState.TotalAmmo);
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

            int gridTotal = loadout.GetTotalCount(targetAmmo);
            int targetReserve = Math.Max(0, gridTotal - _combatState.AmmoInMagazine);
            int delta = targetReserve - _combatState.AmmoInReserve;
            if (delta > 0)
            {
                _combatState.AddReserveAmmo(delta);
            }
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
            out bool killedTarget)
        {
            killedTarget = false;
            bool hitAny = false;
            int pellets = Math.Max(1, result.PelletCount);
            float spreadDegrees = GetCurrentSpreadDegrees();
            _shotSequence++;

            Vector3 tracerStart = ResolveMuzzleWorldPosition();
            if (tracerStart.sqrMagnitude < 0.0001f)
            {
                tracerStart = origin + (transform.right * 0.18f) - (Vector3.up * 0.12f);
            }

            Color tracerColor = stats.IsSuppressed
                ? new Color(0.75f, 0.78f, 0.80f, 0.45f)
                : new Color(1.0f, 0.86f, 0.42f, 1.0f);
            float tracerWidth = stats.IsSuppressed ? 0.014f : (pellets > 1 ? 0.024f : 0.032f);

            float effRange = stats.EffectiveRangeMeters;
            float maxRange = stats.MaxBallisticRangeMeters;
            float v0 = stats.MuzzleVelocityMps;
            float gScale = stats.BulletDropGravityScale;
            float zeroRange = stats.ZeroingRangeMeters;
            float minFalloff = stats.MinDamageFalloffMultiplier;
            float segLen = BallisticsRules.GetRecommendedSegmentLengthMeters(maxRange, v0);
            int segCount = BallisticsRules.GetSegmentCount(maxRange, segLen);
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
                        Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore);

                    float bestDist = float.MaxValue;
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

                        if (_firearmRaycastBuffer[i].distance < bestDist)
                        {
                            bestDist = _firearmRaycastBuffer[i].distance;
                            closestHit = _firearmRaycastBuffer[i];
                            foundHit = true;
                        }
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
                        terminatedByHit = true;
                        break;
                    }

                    if (foundHit)
                    {
                        float distRatio = Mathf.Clamp01(bestDist / segDist);
                        hitTravelDist = d0 + ((d1 - d0) * distRatio);
                        endPoint = closestHit.point;
                        IDamageableTarget target = closestHit.collider.GetComponentInParent<IDamageableTarget>();
                        if (target != null && target.IsAlive)
                        {
                            hitAny = true;
                            int finalDmg = BallisticsRules.EvaluateDamageAtDistance(result.Damage, hitTravelDist, effRange, maxRange, minFalloff);
                            bool pelletKilled = target.ApplyHostDamage(finalDmg, closestHit.point);
                            if (pelletKilled && !killedTarget)
                            {
                                killedTarget = true;
                                TargetKilled?.Invoke();
                            }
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

                if (hitTravelDist > 25f && pathCount >= 3)
                {
                    ShowTracerPath(_tracerPathBuffer, pathCount, tracerColor, tracerWidth);
                }
                else
                {
                    ShowTracer(tracerStart, endPoint, tracerColor, tracerWidth);
                }
            }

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

            var simPos = new SimVector3(transform.position.x, transform.position.y, transform.position.z);
            var simFwd = new SimVector3(flatDir.x, 0f, flatDir.z);

            _meleeCandidatesScratch.Clear();
            _meleeSeenTargetsScratch.Clear();

            Vector3 center = transform.position + Vector3.up;
            int hitCount = Physics.OverlapSphereNonAlloc(center, result.RangeMeters + 0.35f, _meleeOverlapBuffer, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _meleeOverlapBuffer[i];
                if (col == null || col.transform.IsChildOf(transform) || col.transform == transform)
                {
                    continue;
                }

                IDamageableTarget target = col.GetComponentInParent<IDamageableTarget>();
                if (target == null || !target.IsAlive || !_meleeSeenTargetsScratch.Add(target))
                {
                    continue;
                }

                Vector3 targetPos = target.WorldPosition;
                var simTargetPos = new SimVector3(targetPos.x, targetPos.y, targetPos.z);
                if (!CoopFriendlyFireRules.IsInsideMeleeArc(simPos, simFwd, result.RangeMeters, simTargetPos, out float flatDist, minFacingDot))
                {
                    continue;
                }

                Vector3 hitPoint = targetPos + Vector3.up;
                if (!HasMeleeLineOfSight(origin, hitPoint, transform, target, _meleeLosBuffer))
                {
                    continue;
                }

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
            ThirdPersonCapsuleController cc = _cachedPlayerController != null ? _cachedPlayerController : GetComponent<ThirdPersonCapsuleController>();
            Vector3 attackerFootPos = cc != null ? cc.FootWorldPosition : transform.position;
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

            bool hitAny = false;
            int hitsToApply = Math.Min(maxTargets, _meleeCandidatesScratch.Count);
            for (int i = 0; i < hitsToApply; i++)
            {
                MeleeTargetCandidate candidate = _meleeCandidatesScratch[i];
                hitAny = true;
                if (candidate.IsFriendlyFire)
                {
                    _friendlyFireAuthority.ApplyFriendlyFireOnHost(_friendlyFireAuthority.LocalClientId, candidate.FriendlyFireClientId, result.Damage, isFirearm: false);
                }
                else if (candidate.Target != null)
                {
                    bool killed = candidate.Target.ApplyHostDamage(result.Damage, candidate.HitPoint);
                    if (killed)
                    {
                        killedTarget = true;
                        TargetKilled?.Invoke();
                    }
                }
            }

            Vector3 side = Vector3.Cross(Vector3.up, flatDir).normalized;
            Vector3 swingStart = origin + (side * -0.75f) + (flatDir * 0.75f) + (Vector3.up * 0.15f);
            Vector3 swingEnd = origin + (side * 0.75f) + (flatDir * (result.RangeMeters * 0.88f)) - (Vector3.up * 0.15f);
            ShowTracer(swingStart, swingEnd, hitAny ? new Color(0.95f, 0.28f, 0.22f, 1f) : new Color(0.90f, 0.86f, 0.70f, 0.95f), 0.10f);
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
                MountAttachmentsOnFirearm(activeFirearmGo.transform, targetAttachments);
                _mountedAttachmentFlags = targetAttachments;
            }

            UpdateActiveMuzzleTip(activeFirearmGo);
            RecomputeAdsPivotLocalPos(activeFirearmGo, targetAttachments);
        }

        private void MountAttachmentsOnFirearm(Transform firearmRoot, WeaponAttachmentFlags attachments)
        {
            ClearMountedAttachments();
            if (firearmRoot == null || attachments == WeaponAttachmentFlags.None)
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

                if (!_attachmentPrefabOverrides.ContainsKey(flag) &&
                    WeaponVisualCatalog.Shared.TryGetAttachment(flag, out AttachmentVisualEntry visual) &&
                    (string.IsNullOrWhiteSpace(visual.ResourcePath) || string.IsNullOrWhiteSpace(visual.MountAnchorName)))
                {
                    continue;
                }

                string anchorName = GetAnchorNameForFlag(flag);
                if (string.IsNullOrWhiteSpace(anchorName))
                {
                    continue;
                }

                Transform anchor = FindDescendantByName(firearmRoot, anchorName);
                if (anchor == null)
                {
                    continue;
                }

                GameObject modPrefab = ResolveAttachmentPrefab(flag);
                if (modPrefab == null)
                {
                    continue;
                }

                GameObject modInst = Instantiate(modPrefab, anchor, false);
                modInst.name = $"Mounted_{flag}";
                modInst.transform.localPosition = Vector3.zero;
                modInst.transform.localRotation = Quaternion.identity;
                modInst.transform.localScale = Vector3.one;
                StripCollidersAndLights(modInst);
                _mountedModsByFlag[flag] = modInst;
            }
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

        private void UpdateAimDownSights(float dt)
        {
            EnsureCameraAndUiReferences();

            bool canAds = _combatState != null &&
                          !_combatState.IsDead &&
                          _combatState.HasFirearm &&
                          _combatState.ActiveSlot == ActiveWeaponSlot.Firearm &&
                          !_combatState.IsReloading &&
                          (_cachedInventoryOverlay == null || !_cachedInventoryOverlay.IsOpen);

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

        private void UpdateWeaponAnimation(float dt)
        {
            if (_weaponPivot == null)
            {
                return;
            }

            Vector3 adsPos = _hasComputedAdsPivotLocalPos ? _computedAdsPivotLocalPos : _weaponPivotAdsLocalPos;
            if (!_hasComputedAdsPivotLocalPos && _combatState != null && _combatState.ActiveSlot == ActiveWeaponSlot.Firearm && ActiveFirearmStats.HasOptic)
            {
                adsPos += _weaponPivotOpticAdsOffset;
            }

            Vector3 restingPos = Vector3.Lerp(_weaponPivotBaseLocalPos, adsPos, _adsBlend01);
            Quaternion restingRot = Quaternion.Slerp(_weaponPivotBaseLocalRot, Quaternion.identity, _adsBlend01);

            Vector3 bobOffset = Vector3.zero;
            if (_isMovingForBob && _cameraBobIntensity > 0.001f)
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

            if (_meleeSwingTimer > 0f)
            {
                _meleeSwingTimer = Mathf.Max(0f, _meleeSwingTimer - dt);
                float progress = 1f - (_meleeSwingTimer / Mathf.Max(0.05f, _activeMeleeSwingDuration));
                float swingCurve = Mathf.Sin(progress * Mathf.PI);

                Vector3 swingEnd = new Vector3(48f, -68f, 52f);
                float lateralAmp = 0.34f;
                if (WeaponVisualCatalog.Shared.TryGetWeapon(ActiveMeleeWeaponId, out WeaponVisualEntry mEntry))
                {
                    swingEnd = mEntry.MeleeSwingEndEuler;
                    lateralAmp = mEntry.MeleeSwingLateralAmp;
                }

                Quaternion swingRot = Quaternion.Euler(
                    Mathf.Lerp(-12f, swingEnd.x, swingCurve),
                    Mathf.Lerp(10f, swingEnd.y, swingCurve),
                    Mathf.Lerp(5f, swingEnd.z, swingCurve));
                Vector3 swingOffset = new Vector3(-lateralAmp * swingCurve, 0.06f * swingCurve, 0.22f * swingCurve);

                _weaponPivot.localPosition = restingPos + bobOffset + swingOffset;
                _weaponPivot.localRotation = restingRot * swingRot;
                return;
            }

            if (_recoilTimer > 0f)
            {
                _recoilTimer = Mathf.Max(0f, _recoilTimer - dt);
                float kick = Mathf.Sin((1f - (_recoilTimer / Mathf.Max(0.04f, _activeRecoilDuration))) * Mathf.PI);
                float kickZ = -0.075f * _activeRecoilScale * kick;
                float kickY = 0.020f * _activeRecoilScale * kick;
                float kickPitch = -13f * _activeRecoilScale * kick;

                _weaponPivot.localPosition = restingPos + bobOffset + new Vector3(0f, kickY, kickZ);
                _weaponPivot.localRotation = restingRot * Quaternion.Euler(kickPitch, 0f, 0f);
                return;
            }

            _weaponPivot.localPosition = restingPos + bobOffset;
            _weaponPivot.localRotation = restingRot;
        }

        private void ResetTransientCombatTimers()
        {
            _meleeSwingTimer = 0f;
            _recoilTimer = 0f;
            _muzzleFlashTimer = 0f;
            _adsBlend01 = 0f;
            _isAdsActive = false;
            _hasPendingClientFireMode = false;
            _clientAutoFireCooldown = 0f;
            _clientBurstShotsRemaining = 0;
            _actionEventSeq = 0;
            _actionEventKind = 0;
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
            }

            if (_noiseBus == null)
            {
                _noiseBus = new NoiseEventBus();
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _tracerPool.Length; i++)
            {
                _tracerPool[i]?.Dispose();
                _tracerPool[i] = null;
            }
        }

        private void ShowTracer(Vector3 start, Vector3 end, Color color, float width)
        {
            CombatTracerPresenter presenter = _tracerPool[_tracerPoolCursor];
            if (presenter == null)
            {
                presenter = new CombatTracerPresenter($"CombatTracerLine_{_tracerPoolCursor}");
                _tracerPool[_tracerPoolCursor] = presenter;
            }

            _tracerPoolCursor = (_tracerPoolCursor + 1) % _tracerPool.Length;
            presenter.Show(transform, start, end, color, width, _tracerDurationSeconds);
        }

        private void ShowTracerPath(Vector3[] points, int pointCount, Color color, float width)
        {
            CombatTracerPresenter presenter = _tracerPool[_tracerPoolCursor];
            if (presenter == null)
            {
                presenter = new CombatTracerPresenter($"CombatTracerLine_{_tracerPoolCursor}");
                _tracerPool[_tracerPoolCursor] = presenter;
            }

            _tracerPoolCursor = (_tracerPoolCursor + 1) % _tracerPool.Length;
            presenter.ShowPath(transform, points, pointCount, _tracerDurationSeconds, color, width);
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
