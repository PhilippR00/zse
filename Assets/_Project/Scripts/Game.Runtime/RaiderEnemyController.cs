using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Host-authoritative NavMesh human Raider AI bridge wrapping pure-C# <see cref="RaiderAgentState"/>.
    /// Supports both FirearmLoud (tactical range + loud Gunshots that attract Zombies) and MeleeStealth styles,
    /// full 3-faction combat (Player <-> Raiders <-> Zombies), and searchable loot pouch drops on death.
    /// Zero static mutable state (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class RaiderEnemyController : MonoBehaviour, IDamageableTarget
    {
        [SerializeField] private int _raiderId = 2001;
        [SerializeField] private bool _useRandomStyleFromSeed = true;
        [SerializeField] private RaiderCombatStyle _explicitStyle = RaiderCombatStyle.FirearmLoud;
        [SerializeField] private RaiderRole _explicitRole = RaiderRole.Scout;
        [SerializeField] private bool _hasExplicitRole;
        private bool _awakeCompleted;
        [SerializeField] private TextAsset _enemiesConfigJson;
        [SerializeField] private Transform _visualRoot;
        [SerializeField] private GameObject _firearmVisualModel;
        [SerializeField] private GameObject _meleeVisualModel;
        [SerializeField] private Animator _firearmAnimator;
        [SerializeField] private Animator _meleeAnimator;
        [SerializeField] private RuntimeAnimatorController _firearmController;
        [SerializeField] private RuntimeAnimatorController _meleeController;
        [SerializeField] private Transform _firearmMuzzleAnchor;
        [SerializeField] private Transform _meleeWeaponAnchor;
        [SerializeField] private float _eyeHeight = 1.52f;
        [SerializeField] private bool _dropLootOnDeath = true;

        private NavMeshAgent _agent;
        private Collider[] _colliders;
        private CapsuleCollider _bodyCollider;
        private SphereCollider _headHitboxCollider;
        private RaidGameCoordinator _coordinator;
        private PlayerCombatBridge _playerCombat;
        private RaiderAgentState _state;
        private EnemiesConfig _enemiesConfig;
        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;
        private Vector3 _initialVisualScale = Vector3.one;
        private Vector3 _initialVisualLocalPos = Vector3.zero;
        private Renderer[] _visualRenderers;
        private Transform _cachedFirearmHeadBone;
        private Transform _cachedFirearmNeckBone;
        private Transform _cachedMeleeHeadBone;
        private Transform _cachedMeleeNeckBone;
        private ZseCombatAndWorldVfx _cachedVfx;
        private ZseProceduralAudio _cachedAudio;
        private readonly GroundSurfaceProbe _surfaceProbe = new GroundSurfaceProbe();
        private float _audioGaitPhase;
        private int _lastAudioFootIndex = -1;
        private const float RaiderStrideCycleMeters = 1.65f;
        private Vector3 _knockbackVelocity;
        private float _knockbackRemaining;
        private float _flinchRemaining;
        private float _flinchPitchDegrees;
        private float _flinchRollDegrees;
        private float _barrelHeat01;
        private float _afterSmokeTimer;
        private float _lastExplicitRaiderVfxTime = -10f;
        private float _animPhase;
        private int _lastUsedSeed;
        private bool _lootDroppedThisRaid;
        private readonly CombatTracerPresenter _tracerPresenter = new CombatTracerPresenter("RaiderTracerLine");
        private int _hashSpeed;
        private int _hashMoveAnimSpeed;
        private int _hashIsAiming;
        private int _hashFire;
        private int _hashAttackMelee;
        private int _hashHit;
        private int _hashIsDead;
        private int _hashIsReloading;
        private int _hashReload;
        private int _hashReloadSpeed;
        private int _hashStateAttackMelee;
        private int _hashStateHitReact;
        private int _hashStateReload;
        private bool _hasParamIsReloading;
        private bool _hasParamReload;
        private bool _hasParamReloadSpeed;
        private float _cachedReloadClipDurationSeconds = 2.4f;
        private bool _hasMeasuredReloadClipDuration;
        private readonly List<AnimatorClipInfo> _reloadClipInfoScratch = new List<AnimatorClipInfo>(4);
        private float _clientReloadRemaining;
        private Animator _cachedParamsAnimator;
        private RuntimeAnimatorController _cachedParamsController;
        private bool _paramsCacheValidWhenActive;
        private RaiderAnimatorIkRelay _ikRelay;
        private Transform _activeWeaponLeftGripAnchor;
        private Transform _baseFirearmMuzzleAnchor;
        private float _leftHandIkWeight;
        private Transform _leftHandBone;
        private Transform _leftUpperArmBone;
        private float _leftArmLength = 0.56f;
        private Vector3 _leftHandFwdLocal;
        private Vector3 _leftHandPalmLocal;
        private bool _leftHandBasisResolved;
        private Camera _cachedMainCamera;
        private const float LeftHandIkMaxDistanceSq = 22f * 22f;
        private CharacterFacialExpressionController _facialController;
        private Transform _boundFacialVisualRoot;
        private Animator _boundFacialAnimator;
        private int _boundFacialSeed = int.MinValue;
        private float _smoothedSpeed;
        private float _currentMoveAnimSpeed = 1f;
        private float _previousYawDegrees;
        private float _smoothedBankDegrees;
        private byte _animEventSeq;
        private byte _lastAnimEventKind;
        private byte _lastAppliedClientEventSeq;
        private bool _hasClientReplicaState;
        private Vector3 _clientTargetPos;
        private float _clientTargetYaw;
        private float _clientReplicatedSpeed;
        private bool _clientReplicatedAiming;
        private bool _clientReplicatedDead;
        private LivingWorldConfig _livingWorldConfig;
        private RoamBehaviorConfig _configuredRoamConfig;
        private bool _hasConfiguredRoamConfig;
        private EnemyAiLodTier _currentAiLodTier = EnemyAiLodTier.Near;
        private float _lodTickAccumulator;
        private bool _hasSnappedRoamWaypoint;
        private Vector3 _lastRawRoamWaypoint;
        private Vector3 _lastSnappedRoamWaypoint;
        private const float RoamNavMeshSnapRadiusMeters = 6.0f;
        private const float RoamWaypointDiffThresholdSq = 0.25f;
        private readonly List<AiTargetCandidate> _candidatesBuffer = new List<AiTargetCandidate>(16);
        private readonly List<ZombieEnemyController> _candidateZombiesBuffer = new List<ZombieEnemyController>(16);
        private readonly List<RaidGameCoordinator.SquadCombatTarget> _squadTargetsBuffer = new List<RaidGameCoordinator.SquadCombatTarget>(4);
        private readonly RaycastHit[] _corpseGroundHitsBuffer = new RaycastHit[4];
        private readonly RaycastHit[] _losHitsBuffer = new RaycastHit[48];
        private readonly Collider[] _clearanceOverlapBuffer = new Collider[16];
        private readonly RaycastHit[] _clearanceRayBuffer = new RaycastHit[16];
        private CharacterBoneHitboxRig _boneHitboxRig;
        private float _nextObstacleWatchdogTime;
        private bool _isEnclosedInObstacle;
        private int _consecutiveSolidOverlapTicks;
        private float _lastObstacleRelocationTime = -10f;
        private Vector3 _lastRelocatedFromPos;
        private int _recentNonVehicleRelocationsInRegion;
        private NavMeshPath _reusableRelocPath;
        private bool _hasResolvedNavDest;
        private Vector3 _lastRawNavDest;
        private Vector3 _lastSnappedNavDest;
        private const float ObstacleWatchdogIntervalSeconds = 1.5f;
        private const float ObstacleRelocationSearchRadiusMeters = 14.0f;
        private float _nextNavMeshRebindTime;
        private const float NavMeshRebindRadiusMeters = 4.0f;
        private const float NavMeshRebindCooldownSeconds = 1.0f;
        private bool _isDeadCorpseSettling;
        private float _deadCorpseElapsed;
        private Animator _cullingTrackedAnimator;
        private AnimatorCullingMode _initialAnimatorCullingMode = AnimatorCullingMode.CullUpdateTransforms;
        private const float DeadCorpseFallDuration = CorpseGroundingRules.DefaultFallDurationSeconds;

        private const float DefaultHitKnockbackMeters = 0.20f;
        private const float KnockbackDuration = 0.14f;
        private const float FlinchDuration = 0.16f;
        private const float MaxKnockbackImpulseMeters = 1.80f;
        private const float RaiderBulletTracerSpeedMps = 290f;
        private const float RaiderBulletTracerLengthMeters = 6.5f;
        private const float RaiderBulletTracerWidthMeters = 0.026f;

        private Material _runtimeBagMat;
        private Material _runtimeBagStrapMat;
        private Material _runtimeBagAccentMat;
        private GameObject _activeRoleWeaponInstance;
        private string _attachedWeaponResourcePath = string.Empty;
        private RaiderRole _visualizedRole = (RaiderRole)(-1);
        private bool _visualizedIsFirearm;
        private MaterialPropertyBlock _roleTintBlock;
        private Transform _flashlightRig;
        private Light _flashlightSpotLight;
        private GameObject _flashlightConeGo;
        private Mesh _flashlightConeMesh;
        private Material _flashlightConeMat;
        private bool _ownsFlashlightConeMat;
        private bool _warnedMissingFlashlightAnchor;
        private RaiderOutpostRuntime _cachedOutpostRuntime;
        private int _shotSequenceCounter;
        private bool _hasExplicitClientFlashlightState;
        private bool _clientReplicatedFlashlightOn;
        private bool _lastAppliedFlashlightLit;

        private const float LeaderVisualScaleMultiplier = 1.0f;
        private const float ArmorMitigatedKnockbackMultiplier = 0.55f;

        public int RaiderId => _raiderId;
        public RaiderCombatStyle ActiveStyle => !IsAuthority ? _explicitStyle : (_state != null ? _state.Style : _explicitStyle);
        public RaiderRole ActiveRole => !IsAuthority ? _explicitRole : (_state != null ? _state.Role : _explicitRole);
        public bool IsLeader => ActiveRole == RaiderRole.Leader;
        public bool IsFlashlightLit { get; private set; }
        public bool HasActiveSpotLight { get; private set; }
        public bool IsReloading => _state != null && _state.IsReloading;
        public float ClientReloadRemaining => _clientReloadRemaining;
        public CharacterFacialExpressionController FacialController => _facialController;
        public RaiderAnimatorIkRelay AnimatorIkRelay => _ikRelay;
        public GameObject ActiveRoleWeaponObject => _activeRoleWeaponInstance;
        public Transform FirearmMuzzleAnchor => _firearmMuzzleAnchor;
        public Transform ActiveWeaponLeftGripAnchor => _activeWeaponLeftGripAnchor;
        public float LeftHandIkWeight => _leftHandIkWeight;
        public bool LastHitWasMitigatedByArmor { get; private set; }
        public bool IsDynamicLivingWorldRaider { get; private set; }
        public bool IsOutpostRaider { get; private set; }
        public int OutpostSquadId { get; private set; }
        public RaiderAgentState State => _state;
        public NavMeshAgent NavAgent => _agent;
        public float DeadCorpseElapsed => _deadCorpseElapsed;
        public bool IsAlive => !IsAuthority ? !_clientReplicatedDead : (_state != null && !_state.IsDead);
        public Vector3 WorldPosition => transform.position;
        public Collider HeadCollider => _headHitboxCollider;
        public bool HasDedicatedHeadCollider => _headHitboxCollider != null && _headHitboxCollider.enabled;
        public Vector3 HeadWorldPosition => ComputeHeadHitboxWorldCenter();
        public float HeadHitRadiusMeters => _headHitboxCollider != null
            ? _headHitboxCollider.radius * Mathf.Abs(transform.lossyScale.y)
            : CombatImpactRules.DefaultHeadRadiusMeters;
        public CharacterBoneHitboxRig BoneHitboxRig => _boneHitboxRig;
        public bool IsEnclosedInObstacle => _isEnclosedInObstacle;
        public int ObstacleRelocationCount { get; private set; }
        public Vector3 LastShotMuzzlePosition { get; private set; }
        public Vector3 LastShotImpactPosition { get; private set; }
        public Vector3 LastKnockbackImpulse { get; private set; }
        public float FlinchRemaining => _flinchRemaining;
        public int RaiderVfxShotCount { get; private set; }
        public Animator ActiveAnimator => ActiveStyle == RaiderCombatStyle.FirearmLoud
            ? (_firearmAnimator != null ? _firearmAnimator : _meleeAnimator)
            : (_meleeAnimator != null ? _meleeAnimator : _firearmAnimator);
        public Transform ActiveWeaponOriginAnchor => ActiveStyle == RaiderCombatStyle.FirearmLoud
            ? (_firearmMuzzleAnchor != null ? _firearmMuzzleAnchor : _meleeWeaponAnchor)
            : (_meleeWeaponAnchor != null ? _meleeWeaponAnchor : _firearmMuzzleAnchor);
        public bool HasValidHumanoidAnimator => ActiveAnimator != null && ActiveAnimator.avatar != null && ActiveAnimator.avatar.isValid && ActiveAnimator.avatar.isHuman;
        public bool HasActiveAnimator => ActiveAnimator != null && ActiveAnimator.isActiveAndEnabled && ActiveAnimator.runtimeAnimatorController != null;
        public byte CurrentAnimEventSeq => _animEventSeq;
        public byte LastAnimEventKind => _lastAnimEventKind;
        public float CurrentMoveSpeed => _agent != null && _agent.enabled ? _agent.velocity.magnitude : 0f;
        public float CurrentMoveAnimSpeed => _currentMoveAnimSpeed;
        public bool IsAimingOrEngaging => _state != null && (_state.State == RaiderAiState.HoldDistance || _state.State == RaiderAiState.Engage);

        public bool IsAuthority
        {
            get
            {
                NetworkManager nm = NetworkManager.Singleton;
                return nm == null || !nm.IsListening || nm.IsServer;
            }
        }

        public void ConfigureRaider(int raiderId, bool useRandomStyle, RaiderCombatStyle explicitStyle)
        {
            _raiderId = raiderId;
            _useRandomStyleFromSeed = useRandomStyle;
            _explicitStyle = explicitStyle;
            _hasExplicitRole = false;
            _animPhase = _raiderId * 1.13f;
        }

        public void ConfigureRaiderRole(
            int raiderId,
            RaiderRole role,
            bool isDynamicRaider = false,
            bool isOutpostRaider = false,
            int squadId = 0)
        {
            _raiderId = raiderId;
            _explicitRole = Enum.IsDefined(typeof(RaiderRole), role) ? role : RaiderRole.Scout;
            _hasExplicitRole = true;
            _useRandomStyleFromSeed = false;
            _explicitStyle = RaiderCombatStyle.FirearmLoud;
            IsDynamicLivingWorldRaider = isDynamicRaider;
            IsOutpostRaider = isOutpostRaider;
            OutpostSquadId = squadId;
            _animPhase = _raiderId * 1.13f;
            if (isDynamicRaider)
            {
                _spawnPosition = transform.position;
                _spawnRotation = transform.rotation;
            }

            if (_awakeCompleted)
            {
                InitializeState(_raiderId ^ 0x52414944);
                EnsureHitboxesConfigured();
                UpdateFlashlightVisuals(0f, default);
            }
        }

        public void SetFlashlightSpotLightGranted(bool granted)
        {
            HasActiveSpotLight = granted;
            UpdateFlashlightLightToggle();
        }

        public void ReceiveSquadCalloutFromAlly(Vector3 threatPosition, CombatFaction threatFaction, int threatEntityId)
        {
            if (!IsAuthority || _state == null || _state.IsDead)
            {
                return;
            }

            double simClock = _playerCombat != null && _playerCombat.CombatState != null
                ? _playerCombat.CombatState.ElapsedTimeSeconds
                : (_coordinator != null ? _coordinator.CurrentRaidElapsedSeconds : Time.timeAsDouble);
            _state.ReceiveSquadCallout(
                new SimVector3(threatPosition.x, threatPosition.y, threatPosition.z),
                threatFaction,
                threatEntityId,
                simClock);
            _lodTickAccumulator = 0f;
        }

        public ArmorMitigationResult EvaluateArmorMitigation(
            int rawDamage,
            CombatHitZone hitZone,
            string weaponId,
            bool isMelee,
            float armorPenetrationBonus = 0f)
        {
            return RaiderArmorMitigationRules.EvaluateRaiderHit(
                ActiveRole,
                _state != null ? _state.Config : null,
                rawDamage,
                hitZone,
                weaponId,
                isMelee,
                armorPenetrationBonus);
        }

        public static byte PackRaiderStyleRoleByte(RaiderRole role, bool isFlashlightOn)
        {
            return (byte)(((int)role & 0x0F) | (isFlashlightOn ? 0x80 : 0));
        }

        public static void UnpackRaiderStyleRoleByte(byte packed, out RaiderRole role, out bool isFlashlightOn)
        {
            isFlashlightOn = (packed & 0x80) != 0;
            int rawRole = packed & 0x0F;
            role = rawRole >= 0 && rawRole <= 3 ? (RaiderRole)rawRole : RaiderRole.Scout;
        }

        public void ConfigureLivingWorldRoaming(RoamBehaviorConfig roamConfig, LivingWorldConfig livingWorldConfig = null)
        {
            _livingWorldConfig = livingWorldConfig;
            _configuredRoamConfig = roamConfig;
            _hasConfiguredRoamConfig = true;
            _hasSnappedRoamWaypoint = false;
            _lodTickAccumulator = 0f;

            if (_state != null)
            {
                Vector3 pos = transform.position;
                _state.ConfigureRoaming(roamConfig, new SimVector3(pos.x, pos.y, pos.z));
            }
        }

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;

            ResolveVisualReferences();
            if (_visualRoot != null)
            {
                _initialVisualScale = _visualRoot.localScale;
                _initialVisualLocalPos = _visualRoot.localPosition;
                _visualRenderers = _visualRoot.GetComponentsInChildren<Renderer>(includeInactive: true);
                EnableSkinnedMeshOffscreenBounds();
                ZseRenderingLayers.ApplyRendererLayerMask(_visualRenderers, ZseRenderingLayers.CharacterMask);
            }
            else
            {
                ZseRenderingLayers.ApplyRendererLayerMask(transform, ZseRenderingLayers.CharacterMask);
            }

            _hashSpeed = Animator.StringToHash("Speed");
            _hashMoveAnimSpeed = Animator.StringToHash("MoveAnimSpeed");
            _hashIsAiming = Animator.StringToHash("IsAiming");
            _hashFire = Animator.StringToHash("Fire");
            _hashAttackMelee = Animator.StringToHash("AttackMelee");
            _hashHit = Animator.StringToHash("Hit");
            _hashIsDead = Animator.StringToHash("IsDead");
            _hashIsReloading = Animator.StringToHash("IsReloading");
            _hashReload = Animator.StringToHash("Reload");
            _hashReloadSpeed = Animator.StringToHash("ReloadSpeed");
            _hashStateAttackMelee = Animator.StringToHash("Attack_Melee");
            _hashStateHitReact = Animator.StringToHash("Hit_React");
            _hashStateReload = Animator.StringToHash("Reload");

            _animPhase = _raiderId * 1.13f;
            _previousYawDegrees = transform.eulerAngles.y;
            _awakeCompleted = true;
            _nextObstacleWatchdogTime = Time.time + ObstacleWatchdogIntervalSeconds;
            InitializeState(_raiderId ^ 0x52414944);
            EnsureFlashlightRig();
            EnsureHitboxesConfigured();
        }

        private void Start()
        {
            _coordinator = FindAnyObjectByType<RaidGameCoordinator>();
            _playerCombat = FindAnyObjectByType<PlayerCombatBridge>();
            if (IsAuthority)
            {
                EnsureAgentBoundToNavMesh();
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_flinchRemaining > 0f)
            {
                _flinchRemaining = Mathf.Max(0f, _flinchRemaining - dt);
            }

            if (_barrelHeat01 > 0f)
            {
                _barrelHeat01 = CombatImpactRules.StepBarrelHeat(_barrelHeat01, dt, 0, 0f, out bool emitAfterSmoke);
                if (emitAfterSmoke && ActiveStyle == RaiderCombatStyle.FirearmLoud && IsAlive)
                {
                    _afterSmokeTimer -= dt;
                    if (_afterSmokeTimer <= 0f)
                    {
                        _afterSmokeTimer = 0.085f;
                        ZseCombatAndWorldVfx vfx = ZseCombatAndWorldVfx.FindOrResolve(ref _cachedVfx);
                        if (vfx != null)
                        {
                            Transform anchor = ActiveWeaponOriginAnchor;
                            Vector3 muzzlePos = anchor != null
                                ? anchor.position
                                : (transform.position + (Vector3.up * (_eyeHeight - 0.12f)) + (transform.forward * 0.45f));
                            vfx.EmitBarrelAfterSmoke(muzzlePos, Vector3.up, _barrelHeat01);
                        }
                    }
                }
            }

            _tracerPresenter.Tick(dt);

            if (!IsAuthority)
            {
                bool clientLit = IsAlive && (_hasExplicitClientFlashlightState
                    ? _clientReplicatedFlashlightOn
                    : (_coordinator != null && _coordinator.Atmosphere != null && _coordinator.Atmosphere.IsNight));
                IsFlashlightLit = clientLit;
                UpdateFlashlightVisuals(dt, default);
                UpdateClientReplicatedPresentation(dt);
                return;
            }

            if (_state == null || _state.IsDead)
            {
                IsFlashlightLit = false;
                UpdateFlashlightLightToggle();
                UpdateFacialExpressions();
                return;
            }

            if (_coordinator == null)
            {
                _coordinator = FindAnyObjectByType<RaidGameCoordinator>();
            }

            if (_playerCombat == null)
            {
                _playerCombat = FindAnyObjectByType<PlayerCombatBridge>();
            }

            IsFlashlightLit = _coordinator != null && _coordinator.Atmosphere != null && _coordinator.Atmosphere.IsNight && IsAlive;

            if (_coordinator == null || _coordinator.CurrentPhase != GameLoopPhase.InRaid || _playerCombat == null)
            {
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
                {
                    _agent.isStopped = true;
                }

                UpdateAnimatorLocomotion(0f, false, dt);
                UpdateTurnBanking(0f, dt);
                UpdateFlashlightVisuals(dt, default);
                UpdateFacialExpressions();
                return;
            }

            // Issue #109 / #154: throttled watchdog relocates raiders stuck inside hard obstructions
            // (vehicles, hollow shells, roofs, excluded basins) without teleport-looping when brushing props/walls.
            if (Time.time >= _nextObstacleWatchdogTime)
            {
                _nextObstacleWatchdogTime = Time.time + ObstacleWatchdogIntervalSeconds + ((_raiderId & 7) * 0.04f);
                TryRelocateOutOfObstacle(EnemyClearanceMode.EmbeddedOnly, isWatchdogTick: true);
            }

            UpdateKnockback(dt);

            Vector3 selfPos = transform.position;
            float minPlayerDistSq = ComputeNearestLivingPlayerDistanceSq(selfPos);
            _currentAiLodTier = AiLodEvaluator.EvaluateTier(minPlayerDistSq, _livingWorldConfig);

            float stepDt = dt;
            if (!IsAimingOrEngaging && _currentAiLodTier != EnemyAiLodTier.Near)
            {
                float tickInterval = AiLodEvaluator.GetTickIntervalSeconds(_currentAiLodTier, _livingWorldConfig);
                _lodTickAccumulator += dt;
                if (_lodTickAccumulator < tickInterval)
                {
                    float lodSpeed = _agent != null && _agent.enabled ? _agent.velocity.magnitude : 0f;
                    if (_currentAiLodTier != EnemyAiLodTier.Far && lodSpeed > 0.25f)
                    {
                        TickAudioFootsteps(lodSpeed, dt);
                    }

                    if (HasActiveAnimator)
                    {
                        UpdateAnimatorLocomotion(lodSpeed, false, dt);
                        UpdateTurnBanking(lodSpeed, dt);
                    }

                    UpdateFlashlightVisuals(dt, default);
                    UpdateFacialExpressions();
                    return;
                }

                stepDt = _lodTickAccumulator;
                _lodTickAccumulator = 0f;
            }
            else if (_lodTickAccumulator > 0f)
            {
                stepDt += _lodTickAccumulator;
                _lodTickAccumulator = 0f;
            }

            Vector3 selfForward = transform.forward;
            BuildHostileTargetCandidates(selfPos);

            double combatClock = _playerCombat != null && _playerCombat.CombatState != null
                ? _playerCombat.CombatState.ElapsedTimeSeconds
                : 0.0;
            double simClock = _coordinator != null
                ? System.Math.Max(_coordinator.CurrentRaidElapsedSeconds, combatClock)
                : combatClock;

            RaiderTickDecision decision = _state.Tick(
                stepDt,
                simClock,
                new SimVector3(selfPos.x, selfPos.y, selfPos.z),
                new SimVector3(selfForward.x, 0f, selfForward.z),
                _candidatesBuffer,
                _coordinator.NoiseBus);

            if (decision.StartedReloadThisTick)
            {
                ZseProceduralAudio reloadAudio = _coordinator != null ? _coordinator.ProceduralAudio : FindAnyObjectByType<ZseProceduralAudio>();
                reloadAudio?.PlayRaiderReload(selfPos);
                TriggerReloadAnimation();
                RecordAnimEvent(5);
            }

            if (decision.TriggeredSquadCalloutThisTick)
            {
                ZseProceduralAudio calloutAudio = _coordinator != null ? _coordinator.ProceduralAudio : FindAnyObjectByType<ZseProceduralAudio>();
                calloutAudio?.PlayRaiderCallout(selfPos);
                RecordAnimEvent(6);
                Vector3 calloutTargetPos = new Vector3(
                    decision.CalloutTargetPosition.X,
                    decision.CalloutTargetPosition.Y,
                    decision.CalloutTargetPosition.Z);
                DispatchSquadCallout(calloutTargetPos, _state.CurrentTargetFaction, _state.CurrentTargetEntityId, decision.CalloutRadiusMeters);
            }

            ApplyNavigationDecision(decision);
            float moveSpeed = _agent != null && _agent.enabled ? _agent.velocity.magnitude : 0f;
            TickAudioFootsteps(moveSpeed, dt);
            if (HasActiveAnimator)
            {
                bool aiming = decision.State == RaiderAiState.HoldDistance || decision.State == RaiderAiState.Engage;
                UpdateAnimatorLocomotion(moveSpeed, aiming, dt);
                UpdateTurnBanking(moveSpeed, dt);
            }
            else
            {
                UpdateProceduralMotion(dt, decision);
            }

            UpdateFlashlightVisuals(dt, decision);

            if (decision.ShouldAttackTarget)
            {
                ExecuteHostAttack(decision, selfPos);
            }

            UpdateFacialExpressions();
        }

        public bool ApplyHostDamage(int damage, Vector3 hitPoint)
        {
            Vector3 attackerPos = _playerCombat != null ? _playerCombat.transform.position : hitPoint;
            return ApplyHostDamage(damage, hitPoint, attackerPos, CombatFaction.Player, 0);
        }

        public bool ApplyHostDamage(
            int damage,
            Vector3 hitPoint,
            Vector3 attackDirection,
            float knockbackImpulseMeters,
            CombatHitZone hitZone)
        {
            Vector3 horizDir = NormalizeHorizontalDirection(attackDirection, -transform.forward);
            Vector3 attackerWorldPos = transform.position - (horizDir * 18.0f);
            LastHitWasMitigatedByArmor = false;
            return ApplyHostDamageInternal(
                damage,
                hitPoint,
                attackerWorldPos,
                CombatFaction.Player,
                0,
                attackDirection,
                knockbackImpulseMeters,
                hitZone);
        }

        public bool ApplyHostDamage(
            int damage,
            Vector3 hitPoint,
            Vector3 attackDirection,
            float knockbackImpulseMeters,
            CombatHitZone hitZone,
            string weaponId,
            bool isMelee,
            out bool wasMitigatedByArmor,
            float armorPenetrationBonus = 0f,
            Vector3? explicitAttackerWorldPos = null)
        {
            ArmorMitigationResult mitigation = EvaluateArmorMitigation(damage, hitZone, weaponId, isMelee, armorPenetrationBonus);
            wasMitigatedByArmor = mitigation.WasMitigatedByArmor;
            LastHitWasMitigatedByArmor = mitigation.WasMitigatedByArmor;

            float effectiveKnockback = mitigation.WasMitigatedByArmor
                ? knockbackImpulseMeters * ArmorMitigatedKnockbackMultiplier
                : knockbackImpulseMeters;
            Vector3 horizDir = NormalizeHorizontalDirection(attackDirection, -transform.forward);
            Vector3 attackerWorldPos = explicitAttackerWorldPos.HasValue
                ? explicitAttackerWorldPos.Value
                : transform.position - (horizDir * (isMelee ? 2.0f : 22.0f));
            return ApplyHostDamageInternal(
                mitigation.FinalDamage,
                hitPoint,
                attackerWorldPos,
                CombatFaction.Player,
                0,
                attackDirection,
                effectiveKnockback,
                hitZone);
        }

        public bool ApplyHostDamage(
            int damage,
            Vector3 hitPoint,
            Vector3 attackerWorldPos,
            CombatFaction attackerFaction,
            int attackerEntityId,
            float knockbackImpulseMeters = DefaultHitKnockbackMeters,
            CombatHitZone hitZone = CombatHitZone.Body)
        {
            Vector3 attackDir = transform.position - attackerWorldPos;
            return ApplyHostDamageInternal(
                damage,
                hitPoint,
                attackerWorldPos,
                attackerFaction,
                attackerEntityId,
                attackDir,
                knockbackImpulseMeters,
                hitZone);
        }

        private bool ApplyHostDamageInternal(
            int damage,
            Vector3 hitPoint,
            Vector3 attackerWorldPos,
            CombatFaction attackerFaction,
            int attackerEntityId,
            Vector3 attackDirection,
            float knockbackImpulseMeters,
            CombatHitZone hitZone)
        {
            if (!IsAuthority || _state == null || _state.IsDead)
            {
                return false;
            }

            bool killed = _state.ApplyDamage(
                damage,
                new SimVector3(attackerWorldPos.x, attackerWorldPos.y, attackerWorldPos.z),
                attackerFaction,
                attackerEntityId);

            if (killed)
            {
                LastKnockbackImpulse = ComputeKnockbackImpulse(attackDirection, knockbackImpulseMeters, hitZone);
                _knockbackRemaining = 0f;
                _knockbackVelocity = Vector3.zero;
                _flinchRemaining = 0f;
                _flinchPitchDegrees = 0f;
                _flinchRollDegrees = 0f;
                EnterDeadPresentation();
                if (_dropLootOnDeath && !_lootDroppedThisRaid)
                {
                    SpawnLootPouch();
                }

                _coordinator?.NotifyRaiderKilledEventOnHost(ActiveRole, IsLeader);
            }
            else
            {
                _lodTickAccumulator = 0f;
                TriggerHitReaction(attackDirection, knockbackImpulseMeters, hitZone);
            }

            return killed;
        }

        public void ResetForNewRaid(int? explicitSeed = null)
        {
            _lootDroppedThisRaid = false;
            int seed = explicitSeed ?? unchecked((_raiderId * 7919) ^ Environment.TickCount);
            InitializeState(seed);
            EnsureHitboxesConfigured();

            if (_colliders != null)
            {
                for (int i = 0; i < _colliders.Length; i++)
                {
                    if (_colliders[i] != null)
                    {
                        _colliders[i].enabled = true;
                    }
                }
            }

            if (_visualRoot != null)
            {
                float roleScale = IsLeader ? LeaderVisualScaleMultiplier : 1.0f;
                _visualRoot.localScale = _initialVisualScale * roleScale;
                _visualRoot.localPosition = _initialVisualLocalPos;
                _visualRoot.localRotation = Quaternion.identity;
            }

            _animEventSeq = 0;
            _lastAnimEventKind = 0;
            _hasClientReplicaState = false;
            _hasExplicitClientFlashlightState = false;
            _clientReplicatedFlashlightOn = false;
            LastHitWasMitigatedByArmor = false;
            HasActiveSpotLight = false;
            IsFlashlightLit = false;
            UpdateFlashlightLightToggle();
            _audioGaitPhase = 0f;
            _lastAudioFootIndex = -1;
            _surfaceProbe.Reset();
            _lodTickAccumulator = 0f;
            _hasSnappedRoamWaypoint = false;
            _lastRawRoamWaypoint = Vector3.zero;
            _lastSnappedRoamWaypoint = Vector3.zero;
            _hasResolvedNavDest = false;
            _lastRawNavDest = Vector3.zero;
            _lastSnappedNavDest = Vector3.zero;
            _consecutiveSolidOverlapTicks = 0;
            _lastObstacleRelocationTime = -10f;
            _lastRelocatedFromPos = Vector3.zero;
            _recentNonVehicleRelocationsInRegion = 0;
            _currentAiLodTier = EnemyAiLodTier.Near;
            _knockbackVelocity = Vector3.zero;
            _knockbackRemaining = 0f;
            _flinchRemaining = 0f;
            _flinchPitchDegrees = 0f;
            _flinchRollDegrees = 0f;
            _barrelHeat01 = 0f;
            _afterSmokeTimer = 0f;
            _lastExplicitRaiderVfxTime = -10f;
            LastKnockbackImpulse = Vector3.zero;
            LastShotMuzzlePosition = Vector3.zero;
            LastShotImpactPosition = Vector3.zero;
            RaiderVfxShotCount = 0;
            _smoothedSpeed = 0f;
            _currentMoveAnimSpeed = 1f;
            _smoothedBankDegrees = 0f;
            _previousYawDegrees = _spawnRotation.eulerAngles.y;
            _isDeadCorpseSettling = false;
            _deadCorpseElapsed = 0f;
            RestoreAnimatorCullingMode();
            _clientReloadRemaining = 0f;
            ResetAnimatorInstance(_firearmAnimator);
            ResetAnimatorInstance(_meleeAnimator);
            CacheOptionalAnimatorParametersAndReloadClip(ActiveAnimator);
            _facialController?.ResetExpressions();
            ResolveHeadBones();
            SyncHeadHitboxTransform();

            _nextNavMeshRebindTime = 0f;
            if (_agent != null)
            {
                _agent.enabled = false;
                _agent.baseOffset = 0f;
                // Issue #129 / #207 / #211 / R2-03: Validate NavMesh with bounded vertical delta + excluded structure filter BEFORE enabling NavMeshAgent.
                if (EnemySpawnClearance.TryBindNavAgentToNavMesh(
                        _agent,
                        _spawnPosition,
                        NavMeshRebindRadiusMeters,
                        maxVerticalDeltaMeters: 1.8f,
                        transform,
                        _clearanceRayBuffer,
                        checkExcludedStructure: true,
                        out Vector3 targetSpawnPos))
                {
                    _agent.Warp(targetSpawnPos);
                    transform.rotation = _spawnRotation;
                    _agent.ResetPath();
                    _agent.isStopped = false;
                }
                else
                {
                    transform.SetPositionAndRotation(_spawnPosition, _spawnRotation);
                }

                _agent.speed = _state.Config.PatrolSpeed;
            }
            else
            {
                transform.SetPositionAndRotation(_spawnPosition, _spawnRotation);
            }

            _boneHitboxRig?.SetCollidersEnabled(true);
            _isEnclosedInObstacle = false;
            if (IsAuthority)
            {
                // Issue #109: never (re)spawn a Raider inside a vehicle box / hollow MeshCollider / roof island.
                TryRelocateOutOfObstacle(EnemyClearanceMode.SpawnStrict);
            }

            _nextObstacleWatchdogTime = Time.time + ObstacleWatchdogIntervalSeconds;
        }

        /// <summary>
        /// Issue #109: If this raider stands inside a solid/hollow obstacle (e.g. ambulance shell) or on a vehicle-roof
        /// NavMesh island, relocates it to the nearest free NavMesh ground position. Returns true when it moved.
        /// </summary>
        public bool TryRelocateOutOfObstacle(EnemyClearanceMode mode = EnemyClearanceMode.EmbeddedOnly)
        {
            return TryRelocateOutOfObstacle(mode, isWatchdogTick: false);
        }

        private bool TryRelocateOutOfObstacle(EnemyClearanceMode mode, bool isWatchdogTick)
        {
            Vector3 pos = transform.position;
            EnemyObstructionKind kind = EnemySpawnClearance.IsPositionObstructedDetailed(
                pos,
                mode,
                EnemySpawnClearance.RaiderProbeRadiusMeters,
                EnemySpawnClearance.DefaultProbeHeightMeters,
                transform,
                _clearanceOverlapBuffer,
                _clearanceRayBuffer);
            if (kind == EnemyObstructionKind.None)
            {
                _consecutiveSolidOverlapTicks = 0;
                _isEnclosedInObstacle = false;
                return false;
            }

            bool isEnclosed = (kind & EnemyObstructionKind.EnclosedShell) != 0;
            bool isRoof = (kind & EnemyObstructionKind.ElevatedRoofOrBasin) != 0;
            bool isExcluded = (kind & EnemyObstructionKind.ExcludedStructure) != 0;
            bool overlapsVehicle = (kind & EnemyObstructionKind.VehicleOverlap) != 0;
            bool overlapsOtherSolid = (kind & EnemyObstructionKind.SolidOverlap) != 0;
            bool isHardObstruction = isEnclosed || isRoof || isExcluded || overlapsVehicle;

            // Issue #154 / #207: Runtime watchdog must never teleport-loop a Raider while brushing walls/fences/props
            // or pausing beside a wall in Patrol.
            if (isWatchdogTick && mode == EnemyClearanceMode.EmbeddedOnly)
            {
                bool isMovingActively = _agent != null &&
                                        _agent.enabled &&
                                        _agent.isOnNavMesh &&
                                        !_agent.isStopped &&
                                        _agent.velocity.sqrMagnitude > 0.16f;
                bool isRoamingPaused = _state != null && _state.State == RaiderAiState.Patrol && _state.IsRoamingPaused;
                float secondsSinceLastReloc = Time.time - _lastObstacleRelocationTime;
                if (secondsSinceLastReloc > RaiderObstacleWatchdogRules.PingPongBackoffCooldownSeconds ||
                    !RaiderObstacleWatchdogRules.IsWithinPingPongRegion(
                        new SimVector3(pos.x, pos.y, pos.z),
                        new SimVector3(_lastRelocatedFromPos.x, _lastRelocatedFromPos.y, _lastRelocatedFromPos.z)))
                {
                    _recentNonVehicleRelocationsInRegion = 0;
                }

                bool shouldRelocate = RaiderObstacleWatchdogRules.ShouldRelocateRuntimeObstacleWithGuard(
                    isEnclosed,
                    isRoof,
                    isExcluded,
                    overlapsVehicle,
                    overlapsOtherSolid,
                    isMovingActively,
                    isRoamingPaused,
                    _consecutiveSolidOverlapTicks,
                    secondsSinceLastReloc,
                    _recentNonVehicleRelocationsInRegion,
                    out _consecutiveSolidOverlapTicks);
                if (!shouldRelocate)
                {
                    _isEnclosedInObstacle = false;
                    return false;
                }
            }

            bool hasNavMesh = NavMesh.SamplePosition(pos, out NavMeshHit _, 30f, NavMesh.AllAreas);
            _reusableRelocPath ??= new NavMeshPath();
            bool foundClear = EnemySpawnClearance.TryFindClearPosition(
                pos,
                ObstacleRelocationSearchRadiusMeters,
                hasNavMesh,
                EnemySpawnClearance.RaiderProbeRadiusMeters,
                EnemySpawnClearance.DefaultProbeHeightMeters,
                transform,
                _clearanceOverlapBuffer,
                _clearanceRayBuffer,
                out Vector3 clearPos,
                requirePathFromOrigin: hasNavMesh && !isHardObstruction,
                pathOrigin: pos,
                reusablePath: _reusableRelocPath,
                maxVerticalDeltaMeters: 1.0f);

            if (!foundClear && hasNavMesh && isHardObstruction)
            {
                foundClear = EnemySpawnClearance.TryFindClearPosition(
                    pos,
                    ObstacleRelocationSearchRadiusMeters,
                    requireNavMesh: true,
                    EnemySpawnClearance.RaiderProbeRadiusMeters,
                    EnemySpawnClearance.DefaultProbeHeightMeters,
                    transform,
                    _clearanceOverlapBuffer,
                    _clearanceRayBuffer,
                    out clearPos,
                    requirePathFromOrigin: false,
                    pathOrigin: pos,
                    reusablePath: null,
                    maxVerticalDeltaMeters: 1.25f);
            }

            if (!foundClear)
            {
                // Still stuck in a closed/vehicle shell: never let it shoot out while unhittable.
                _isEnclosedInObstacle = isHardObstruction;
                return false;
            }

            bool spawnWasObstructed = EnemySpawnClearance.IsPositionObstructed(
                _spawnPosition,
                EnemyClearanceMode.EmbeddedOnly,
                EnemySpawnClearance.RaiderProbeRadiusMeters,
                EnemySpawnClearance.DefaultProbeHeightMeters,
                transform,
                _clearanceOverlapBuffer,
                _clearanceRayBuffer);
            PlaceAtWorldPosition(clearPos);
            if (spawnWasObstructed || (_spawnPosition - pos).sqrMagnitude < 0.04f)
            {
                _spawnPosition = clearPos;
                if (_hasConfiguredRoamConfig && _state != null)
                {
                    _state.ConfigureRoaming(_configuredRoamConfig, new SimVector3(clearPos.x, clearPos.y, clearPos.z));
                }
            }

            _hasSnappedRoamWaypoint = false;
            _hasResolvedNavDest = false;
            // Issue #207: Abandon blocked waypoint after relocation so the Raider never walks straight back into a ping-pong loop.
            _state?.NotifyRoamWaypointUnreachable();
            _consecutiveSolidOverlapTicks = 0;
            if (!isHardObstruction)
            {
                bool sameRegion = RaiderObstacleWatchdogRules.IsWithinPingPongRegion(
                    new SimVector3(pos.x, pos.y, pos.z),
                    new SimVector3(_lastRelocatedFromPos.x, _lastRelocatedFromPos.y, _lastRelocatedFromPos.z));
                _recentNonVehicleRelocationsInRegion = sameRegion ? _recentNonVehicleRelocationsInRegion + 1 : 1;
                _lastRelocatedFromPos = pos;
            }
            else
            {
                _recentNonVehicleRelocationsInRegion = 0;
            }

            _lastObstacleRelocationTime = Time.time;
            _isEnclosedInObstacle = false;
            ObstacleRelocationCount++;
            return true;
        }

        private void PlaceAtWorldPosition(Vector3 worldPos)
        {
            if (_agent != null && _agent.enabled)
            {
                if (_agent.isOnNavMesh && _agent.Warp(worldPos))
                {
                    _agent.ResetPath();
                }
                else if (!EnemySpawnClearance.TryBindNavAgentToNavMesh(
                             _agent,
                             worldPos,
                             1.5f,
                             1.25f,
                             transform,
                             _clearanceRayBuffer,
                             checkExcludedStructure: true,
                             out _))
                {
                    transform.position = worldPos;
                }
            }
            else
            {
                transform.position = worldPos;
            }

            SyncHeadHitboxTransform();
        }

        private void BuildHostileTargetCandidates(Vector3 selfPos)
        {
            _candidatesBuffer.Clear();
            _candidateZombiesBuffer.Clear();
            _squadTargetsBuffer.Clear();

            bool isNight = _coordinator != null && _coordinator.Atmosphere != null && _coordinator.Atmosphere.IsNight;
            float maxSightSq = (_state.Config.SightRangeMeters + 4f) * (_state.Config.SightRangeMeters + 4f);

            // 1. Living Squad Player candidates (Host + Co-op teammates; Downed ignored)
            if (_coordinator != null)
            {
                _coordinator.GatherLivingSquadTargetsNonAlloc(_squadTargetsBuffer);
            }
            else if (_playerCombat != null && _playerCombat.CombatState != null && !_playerCombat.CombatState.IsDead)
            {
                _squadTargetsBuffer.Add(new RaidGameCoordinator.SquadCombatTarget(0UL, _playerCombat.transform.position, _playerCombat.transform));
            }

            for (int i = 0; i < _squadTargetsBuffer.Count; i++)
            {
                RaidGameCoordinator.SquadCombatTarget sq = _squadTargetsBuffer[i];
                float targetSightMul = _coordinator != null
                    ? _coordinator.ResolveParticipantEnemySightMultiplier(sq.ClientId, isNight)
                    : 1.0f;
                float targetMaxSight = (_state.Config.SightRangeMeters * Mathf.Max(0.25f, targetSightMul)) + 4f;
                float targetMaxSightSq = targetMaxSight * targetMaxSight;
                Vector3 d = sq.Position - selfPos;
                d.y = 0f;
                bool hasLos = !_isEnclosedInObstacle && d.sqrMagnitude <= targetMaxSightSq && CheckLineOfSight(selfPos, sq.Position, sq.Transform, targetSightMul);
                float targetFootY = ResolveTargetFootY(sq.Position, sq.Transform);
                _candidatesBuffer.Add(new AiTargetCandidate(
                    i,
                    CombatFaction.Player,
                    new SimVector3(sq.Position.x, targetFootY, sq.Position.z),
                    true,
                    hasLos,
                    1.0f,
                    targetSightMul));
            }

            // 2. Living Zombie candidates (true 3-faction combat!)
            if (_coordinator != null)
            {
                IReadOnlyList<ZombieEnemyController> zombies = _coordinator.ActiveZombies;
                bool raiderIsNight = _coordinator.Atmosphere != null && _coordinator.Atmosphere.IsNight;
                AtmosphereConfig atmCfg = _coordinator.Atmosphere != null ? _coordinator.Atmosphere.Config : AtmosphereConfig.Default();
                // MS2-05: Evaluate Raider->Zombie night sight using the Raider's own flashlight state,
                // never the Host player's flashlight or stealth skill multiplier.
                float zombieSightMul = AtmosphereAndFlashlightState.ComputeEnemySightRangeMultiplier(
                    atmCfg,
                    raiderIsNight,
                    IsFlashlightLit,
                    nightEnemySightMultiplier: 1.0f);
                float zombieMaxSight = (_state.Config.SightRangeMeters * zombieSightMul) + 4f;
                float zombieMaxSightSq = zombieMaxSight * zombieMaxSight;
                for (int i = 0; i < zombies.Count; i++)
                {
                    ZombieEnemyController z = zombies[i];
                    if (z == null || !z.isActiveAndEnabled || !z.IsAlive)
                    {
                        continue;
                    }

                    Vector3 zPos = z.WorldPosition;
                    Vector3 dz = zPos - selfPos;
                    dz.y = 0f;
                    if (dz.sqrMagnitude > zombieMaxSightSq)
                    {
                        continue;
                    }

                    bool hasLos = !_isEnclosedInObstacle && CheckLineOfSight(selfPos, zPos, z.transform, zombieSightMul);
                    _candidateZombiesBuffer.Add(z);
                    _candidatesBuffer.Add(new AiTargetCandidate(
                        z.EnemyId,
                        CombatFaction.Zombie,
                        new SimVector3(zPos.x, zPos.y, zPos.z),
                        true,
                        hasLos,
                        1.0f,
                        zombieSightMul));
                }
            }
        }

        private void ExecuteHostAttack(RaiderTickDecision decision, Vector3 selfPos)
        {
            if (!isActiveAndEnabled || _state == null || _state.IsDead)
            {
                return;
            }

            bool agentReady = _agent != null && _agent.enabled && (_agent.isOnNavMesh || EnsureAgentBoundToNavMesh());
            if (!agentReady)
            {
                return;
            }

            Transform weaponAnchor = ActiveWeaponOriginAnchor;
            Vector3 origin = weaponAnchor != null
                ? weaponAnchor.position
                : (selfPos + (Vector3.up * (_eyeHeight - 0.12f)) + (transform.forward * 0.45f));
            string activeWeaponId = !string.IsNullOrEmpty(decision.ActiveWeaponId)
                ? decision.ActiveWeaponId
                : _state.Config.WeaponId;

            if (decision.TargetFaction == CombatFaction.Player)
            {
                if (decision.TargetEntityId >= 0 && decision.TargetEntityId < _squadTargetsBuffer.Count)
                {
                    RaidGameCoordinator.SquadCombatTarget sqTarget = _squadTargetsBuffer[decision.TargetEntityId];
                    Vector3 targetPos = ResolveLosTargetPoint(sqTarget.Position, sqTarget.Transform);
                    Vector3 delta = targetPos - origin;
                    float targetDist = delta.magnitude;
                    Vector3 baseDir = targetDist > 0.0001f ? delta / targetDist : transform.forward;

                    if (decision.IsRangedShot)
                    {
                        TriggerAttackAnimation(true);
                        ThirdPersonCapsuleController targetCc = sqTarget.Transform != null
                            ? sqTarget.Transform.GetComponent<ThirdPersonCapsuleController>()
                            : null;
                        bool targetSprinting = targetCc != null && targetCc.IsSprinting;
                        bool targetCrouching = targetCc != null && targetCc.IsCrouching;
                        Vector3 spreadDir = ComputeSpreadRayDirection(baseDir, targetDist, targetSprinting, targetCrouching);
                        float maxRayDist = targetDist + 22f;

                        if (TryPlayReverseBlockedShot(origin, spreadDir, maxRayDist, activeWeaponId))
                        {
                            return;
                        }

                        if (TryRaycastNearestNonSelf(origin, spreadDir, maxRayDist, out RaycastHit rayHit))
                        {
                            bool hitIntendedPlayer = sqTarget.Transform != null &&
                                (rayHit.transform == sqTarget.Transform || rayHit.transform.IsChildOf(sqTarget.Transform));
                            if (hitIntendedPlayer)
                            {
                                _coordinator?.NotifySquadMemberAttackedByRaider(
                                    sqTarget.ClientId,
                                    decision.AttackDamage,
                                    decision.BleedChanceOnPlayerHit,
                                    _state.Style,
                                    transform.position);
                                PlayRaiderAttackVfxAndAudio(
                                    origin,
                                    spreadDir,
                                    rayHit.point,
                                    rayHit.normal.sqrMagnitude > 0.0001f ? rayHit.normal : -spreadDir,
                                    CombatSurfaceType.Flesh,
                                    CombatHitZone.Body,
                                    isRanged: true,
                                    isKill: false,
                                    notifyNetwork: true,
                                    weaponId: activeWeaponId);
                            }
                            else if (!TryApplyInterveningRangedHit(origin, spreadDir, rayHit, decision.AttackDamage, decision.BleedChanceOnPlayerHit, activeWeaponId))
                            {
                                CombatSurfaceType envSurf = CombatSurfaceClassifier.Classify(rayHit.collider, rayHit.point);
                                PlayRaiderAttackVfxAndAudio(
                                    origin,
                                    spreadDir,
                                    rayHit.point,
                                    rayHit.normal.sqrMagnitude > 0.0001f ? rayHit.normal : -spreadDir,
                                    envSurf,
                                    CombatHitZone.Body,
                                    isRanged: true,
                                    isKill: false,
                                    notifyNetwork: true,
                                    weaponId: activeWeaponId);
                            }
                        }
                        else
                        {
                            PlayRaiderAttackVfxAndAudio(
                                origin,
                                spreadDir,
                                origin + (spreadDir * maxRayDist),
                                -spreadDir,
                                CombatSurfaceType.None,
                                CombatHitZone.Body,
                                isRanged: true,
                                isKill: false,
                                notifyNetwork: true,
                                weaponId: activeWeaponId);
                        }

                        return;
                    }

                    float targetFootY = ResolveTargetFootY(sqTarget.Position, sqTarget.Transform);
                    if (Mathf.Abs(targetFootY - selfPos.y) > RaiderAgentState.MaxMeleeVerticalDeltaMeters ||
                        !HasUnobstructedMeleePath(selfPos, sqTarget.Position, sqTarget.Transform))
                    {
                        return;
                    }

                    TriggerAttackAnimation(false);
                    _coordinator?.NotifySquadMemberAttackedByRaider(
                        sqTarget.ClientId,
                        decision.AttackDamage,
                        decision.BleedChanceOnPlayerHit,
                        _state.Style,
                        transform.position);
                    PlayRaiderAttackVfxAndAudio(
                        origin,
                        baseDir,
                        targetPos,
                        -baseDir,
                        CombatSurfaceType.Flesh,
                        CombatHitZone.Body,
                        isRanged: false,
                        isKill: false,
                        notifyNetwork: true,
                        weaponId: activeWeaponId);
                }

                return;
            }

            if (decision.TargetFaction == CombatFaction.Zombie)
            {
                ZombieEnemyController targetZombie = FindCandidateZombie(decision.TargetEntityId);
                if (targetZombie != null && targetZombie.IsAlive)
                {
                    Vector3 targetPos = targetZombie.WorldPosition + Vector3.up * 1.15f;
                    Vector3 delta = targetPos - origin;
                    float targetDist = delta.magnitude;
                    Vector3 baseDir = targetDist > 0.0001f ? delta / targetDist : transform.forward;

                    if (decision.IsRangedShot)
                    {
                        TriggerAttackAnimation(true);
                        Vector3 spreadDir = ComputeSpreadRayDirection(baseDir, targetDist, targetSprinting: false, targetCrouching: false);
                        float maxRayDist = targetDist + 20f;

                        if (TryPlayReverseBlockedShot(origin, spreadDir, maxRayDist, activeWeaponId))
                        {
                            return;
                        }

                        if (TryRaycastNearestNonSelf(origin, spreadDir, maxRayDist, out RaycastHit rayHit))
                        {
                            ZombieEnemyController hitZombie = rayHit.collider != null
                                ? rayHit.collider.GetComponentInParent<ZombieEnemyController>()
                                : null;
                            if (hitZombie != null && hitZombie.IsAlive)
                            {
                                bool zKilled = hitZombie.ApplyHostDamage(
                                    decision.AttackDamage,
                                    rayHit.point,
                                    spreadDir,
                                    0.36f,
                                    CombatHitZone.Body);
                                PlayRaiderAttackVfxAndAudio(
                                    origin,
                                    spreadDir,
                                    rayHit.point,
                                    rayHit.normal.sqrMagnitude > 0.0001f ? rayHit.normal : -spreadDir,
                                    CombatSurfaceType.Flesh,
                                    CombatHitZone.Body,
                                    isRanged: true,
                                    isKill: zKilled,
                                    notifyNetwork: true,
                                    weaponId: activeWeaponId);
                            }
                            else if (!TryApplyInterveningRangedHit(origin, spreadDir, rayHit, decision.AttackDamage, decision.BleedChanceOnPlayerHit, activeWeaponId))
                            {
                                CombatSurfaceType envSurf = CombatSurfaceClassifier.Classify(rayHit.collider, rayHit.point);
                                PlayRaiderAttackVfxAndAudio(
                                    origin,
                                    spreadDir,
                                    rayHit.point,
                                    rayHit.normal.sqrMagnitude > 0.0001f ? rayHit.normal : -spreadDir,
                                    envSurf,
                                    CombatHitZone.Body,
                                    isRanged: true,
                                    isKill: false,
                                    notifyNetwork: true,
                                    weaponId: activeWeaponId);
                            }
                        }
                        else
                        {
                            PlayRaiderAttackVfxAndAudio(
                                origin,
                                spreadDir,
                                origin + (spreadDir * maxRayDist),
                                -spreadDir,
                                CombatSurfaceType.None,
                                CombatHitZone.Body,
                                isRanged: true,
                                isKill: false,
                                notifyNetwork: true,
                                weaponId: activeWeaponId);
                        }

                        return;
                    }

                    if (Mathf.Abs(targetZombie.WorldPosition.y - selfPos.y) > RaiderAgentState.MaxMeleeVerticalDeltaMeters ||
                        !HasUnobstructedMeleePath(selfPos, targetZombie.WorldPosition, targetZombie.transform))
                    {
                        return;
                    }

                    TriggerAttackAnimation(false);
                    bool targetKilled = targetZombie.ApplyHostDamage(
                        decision.AttackDamage,
                        targetPos,
                        baseDir,
                        0.42f,
                        CombatHitZone.Body);
                    PlayRaiderAttackVfxAndAudio(
                        origin,
                        baseDir,
                        targetPos,
                        -baseDir,
                        CombatSurfaceType.Flesh,
                        CombatHitZone.Body,
                        isRanged: false,
                        isKill: targetKilled,
                        notifyNetwork: true,
                        weaponId: activeWeaponId);
                }
            }
        }

        /// <summary>
        /// Issue #109: Symmetric muzzle check. If the reverse ray (impact -> muzzle) hits environment geometry that the
        /// forward ray missed (muzzle inside a vehicle box / behind a hollow MeshCollider backface), the bullet impacts
        /// that obstacle instead of the target: plays an environment impact and applies NO damage.
        /// </summary>
        private bool TryPlayReverseBlockedShot(Vector3 origin, Vector3 shotDir, float maxRayDist, string weaponId)
        {
            Collider impactCollider = null;
            Vector3 impactPoint = origin + (shotDir * maxRayDist);
            if (TryRaycastNearestNonSelf(origin, shotDir, maxRayDist, out RaycastHit forwardHit))
            {
                impactCollider = forwardHit.collider;
                impactPoint = forwardHit.point;
            }

            if (!EnemySpawnClearance.TryFindReverseShotBlocker(origin, impactPoint, transform, impactCollider, _clearanceRayBuffer, out RaycastHit blocker))
            {
                return false;
            }

            Vector3 normal = blocker.normal.sqrMagnitude > 0.0001f ? -blocker.normal : -shotDir;
            CombatSurfaceType surface = CombatSurfaceClassifier.Classify(blocker.collider, blocker.point);
            PlayRaiderAttackVfxAndAudio(
                origin,
                shotDir,
                blocker.point,
                normal,
                surface,
                CombatHitZone.Body,
                isRanged: true,
                isKill: false,
                notifyNetwork: true,
                weaponId: weaponId);
            return true;
        }

        private Vector3 ComputeSpreadRayDirection(Vector3 baseDir, float distanceMeters, bool targetSprinting, bool targetCrouching)
        {
            _shotSequenceCounter++;
            int shotSeed = unchecked((_raiderId * 7919) ^ (_shotSequenceCounter * 397) ^ _lastUsedSeed);
            SimVector3 simDir = RaiderBallisticsRules.ComputeShotSpreadDirection(
                new SimVector3(baseDir.x, baseDir.y, baseDir.z),
                distanceMeters,
                _state != null ? _state.Config : null,
                targetSprinting,
                targetCrouching,
                shotSeed,
                out _);
            var unityDir = new Vector3(simDir.X, simDir.Y, simDir.Z);
            return unityDir.sqrMagnitude > 0.0001f ? unityDir.normalized : baseDir;
        }

        private bool TryRaycastNearestNonSelf(Vector3 origin, Vector3 direction, float maxDistance, out RaycastHit nearestHit)
        {
            nearestHit = default;
            int hitCount = Physics.RaycastNonAlloc(
                origin,
                direction,
                _losHitsBuffer,
                maxDistance,
                ZsePhysicsLayers.BallisticRaycastMask,
                QueryTriggerInteraction.Ignore);

            float bestDist = float.MaxValue;
            int bestIndex = -1;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = _losHitsBuffer[i];
                if (h.collider == null || h.collider.isTrigger || h.transform == null)
                {
                    continue;
                }

                if (h.transform == transform || h.transform.IsChildOf(transform))
                {
                    continue;
                }

                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    bestIndex = i;
                }
            }

            if (bestIndex < 0)
            {
                return false;
            }

            nearestHit = _losHitsBuffer[bestIndex];
            return true;
        }

        private void DispatchSquadCallout(Vector3 threatPosition, CombatFaction threatFaction, int threatEntityId, float radiusMeters)
        {
            if (_cachedOutpostRuntime == null)
            {
                _cachedOutpostRuntime = FindAnyObjectByType<RaiderOutpostRuntime>();
            }

            if (_cachedOutpostRuntime != null)
            {
                _cachedOutpostRuntime.BroadcastSquadCallout(this, threatPosition, threatFaction, threatEntityId, radiusMeters);
                return;
            }

            if (_coordinator == null || _coordinator.ActiveRaiders == null)
            {
                return;
            }

            float radiusSq = Mathf.Max(1f, radiusMeters) * Mathf.Max(1f, radiusMeters);
            IReadOnlyList<RaiderEnemyController> all = _coordinator.ActiveRaiders;
            for (int i = 0; i < all.Count; i++)
            {
                RaiderEnemyController ally = all[i];
                if (ally == null || ally == this || !ally.isActiveAndEnabled || !ally.IsAlive)
                {
                    continue;
                }

                if ((ally.transform.position - transform.position).sqrMagnitude <= radiusSq)
                {
                    ally.ReceiveSquadCalloutFromAlly(threatPosition, threatFaction, threatEntityId);
                }
            }
        }

        private ZombieEnemyController FindCandidateZombie(int enemyId)
        {
            for (int i = 0; i < _candidateZombiesBuffer.Count; i++)
            {
                ZombieEnemyController z = _candidateZombiesBuffer[i];
                if (z != null && z.EnemyId == enemyId)
                {
                    return z;
                }
            }

            return null;
        }

        public void MarkExplicitWorldVfxPlayed()
        {
            _lastExplicitRaiderVfxTime = Time.unscaledTime;
        }

        private void PlayRaiderAttackVfxAndAudio(
            Vector3 origin,
            Vector3 shotDir,
            Vector3 impactPoint,
            Vector3 impactNormal,
            CombatSurfaceType surfaceType,
            CombatHitZone hitZone,
            bool isRanged,
            bool isKill,
            bool notifyNetwork,
            string weaponId = null)
        {
            Vector3 safeDir = shotDir.sqrMagnitude > 0.0001f ? shotDir.normalized : transform.forward;
            Vector3 safeNormal = impactNormal.sqrMagnitude > 0.0001f ? impactNormal.normalized : -safeDir;
            ZseCombatAndWorldVfx vfx = ZseCombatAndWorldVfx.FindOrResolve(ref _cachedVfx);
            ZseProceduralAudio audio = _coordinator != null ? _coordinator.ProceduralAudio : FindAnyObjectByType<ZseProceduralAudio>();
            string resolvedWeaponId = !string.IsNullOrEmpty(weaponId)
                ? weaponId
                : (_state != null && !string.IsNullOrEmpty(_state.Config.WeaponId) ? _state.Config.WeaponId : "gun_carbine_556");

            if (isRanged)
            {
                Vector3 muzzleRight = Vector3.Cross(Vector3.up, safeDir);
                if (muzzleRight.sqrMagnitude < 0.0001f)
                {
                    muzzleRight = transform.right;
                }
                else
                {
                    muzzleRight.Normalize();
                }

                Vector3 muzzleUp = Vector3.Cross(safeDir, muzzleRight).normalized;
                CombatWeaponFeelProfile profile = CombatImpactRules.GetWeaponFeelProfile(resolvedWeaponId, WeaponAttachmentFlags.None);
                _barrelHeat01 = CombatImpactRules.StepBarrelHeat(_barrelHeat01, 0f, 1, profile.HeatPerShot, out _);
                LastShotMuzzlePosition = origin;
                LastShotImpactPosition = impactPoint;

                if (vfx != null)
                {
                    vfx.PlayMuzzleFire(new CombatMuzzleFireEvent
                    {
                        MuzzlePosition = origin,
                        MuzzleForward = safeDir,
                        MuzzleRight = muzzleRight,
                        MuzzleUp = muzzleUp,
                        WeaponId = resolvedWeaponId,
                        Attachments = WeaponAttachmentFlags.None,
                        PelletCount = 1,
                        IsFirstPerson = false,
                        BarrelHeat01 = _barrelHeat01
                    });
                    vfx.SpawnWorldTracer(origin, impactPoint, resolvedWeaponId, WeaponAttachmentFlags.None, 1);
                    if (surfaceType != CombatSurfaceType.None)
                    {
                        vfx.PlayImpact(new CombatImpactEvent
                        {
                            HitPoint = impactPoint,
                            HitNormal = safeNormal,
                            AttackDirection = safeDir,
                            SurfaceType = surfaceType,
                            HitZone = hitZone,
                            WeaponId = resolvedWeaponId,
                            Attachments = WeaponAttachmentFlags.None,
                            PelletCount = 1,
                            IsMelee = false,
                            IsBlade = false,
                            IsKill = isKill,
                            IsLocalPlayerAttacker = false,
                            IsEnvironmentHit = surfaceType != CombatSurfaceType.Flesh
                        });
                    }

                    RaiderVfxShotCount++;
                }
                else
                {
                    _tracerPresenter.ShowAnimatedSegment(
                        transform,
                        origin,
                        impactPoint,
                        ZseArtPalette.AutumnSunWarm,
                        ZseArtPalette.QuarantineAmber,
                        RaiderBulletTracerWidthMeters,
                        RaiderBulletTracerSpeedMps,
                        RaiderBulletTracerLengthMeters);
                }

                if (audio != null)
                {
                    audio.PlayWorldFirearmShot(resolvedWeaponId, isSuppressed: false, origin);
                    if (surfaceType != CombatSurfaceType.None)
                    {
                        audio.PlayWorldCombatImpact(surfaceType, hitZone, isMelee: false, impactPoint);
                    }
                }
            }
            else
            {
                LastShotImpactPosition = impactPoint;
                if (vfx != null && surfaceType != CombatSurfaceType.None)
                {
                    vfx.PlayImpact(new CombatImpactEvent
                    {
                        HitPoint = impactPoint,
                        HitNormal = safeNormal,
                        AttackDirection = safeDir,
                        SurfaceType = surfaceType,
                        HitZone = hitZone,
                        WeaponId = resolvedWeaponId,
                        Attachments = WeaponAttachmentFlags.None,
                        PelletCount = 1,
                        IsMelee = true,
                        IsBlade = true,
                        IsKill = isKill,
                        IsLocalPlayerAttacker = false,
                        IsEnvironmentHit = surfaceType != CombatSurfaceType.Flesh
                    });
                }

                audio?.PlayRaiderMelee(origin);
                if (surfaceType != CombatSurfaceType.None)
                {
                    audio?.PlayWorldCombatImpact(surfaceType, hitZone, isMelee: true, impactPoint);
                }
            }

            if (notifyNetwork && IsAuthority)
            {
                _coordinator?.BroadcastRaiderCombatVfxOnHost(
                    origin,
                    safeDir,
                    impactPoint,
                    safeNormal,
                    surfaceType,
                    hitZone,
                    isRanged,
                    isKill,
                    _raiderId);
            }
        }

        public bool EnsureAgentBoundToNavMesh()
        {
            if (_agent == null || !IsAuthority || (_state != null && _state.IsDead))
            {
                return false;
            }

            if (_agent.enabled && _agent.isOnNavMesh)
            {
                return true;
            }

            // Issue #129 / #207 / #211: Sample NavMesh with exact agentTypeID + areaMask BEFORE enabling NavMeshAgent.
            return EnemySpawnClearance.TryBindNavAgentToNavMesh(
                _agent,
                transform.position,
                NavMeshRebindRadiusMeters,
                1.8f,
                transform,
                _clearanceRayBuffer,
                checkExcludedStructure: true,
                out _);
        }

        private void ApplyNavigationDecision(RaiderTickDecision decision)
        {
            if (_agent == null)
            {
                return;
            }

            if (!_agent.enabled || !_agent.isOnNavMesh)
            {
                if (Time.time >= _nextNavMeshRebindTime)
                {
                    _nextNavMeshRebindTime = Time.time + NavMeshRebindCooldownSeconds;
                    if (!EnsureAgentBoundToNavMesh())
                    {
                        return;
                    }
                }
                else
                {
                    return;
                }
            }

            if (decision.State == RaiderAiState.Dead)
            {
                _hasSnappedRoamWaypoint = false;
                _agent.isStopped = true;
                return;
            }

            if (decision.State == RaiderAiState.Patrol)
            {
                if (decision.IsRoamingPaused)
                {
                    _hasSnappedRoamWaypoint = false;
                    if (!_agent.isStopped)
                    {
                        _agent.isStopped = true;
                        _agent.ResetPath();
                    }

                    Vector3 ambientDir = new Vector3(
                        decision.AmbientLookTarget.X - transform.position.x,
                        0f,
                        decision.AmbientLookTarget.Z - transform.position.z);
                    if (ambientDir.sqrMagnitude > 0.01f)
                    {
                        Quaternion desired = Quaternion.LookRotation(ambientDir.normalized, Vector3.up);
                        transform.rotation = Quaternion.Slerp(transform.rotation, desired, Mathf.Clamp01(Time.deltaTime * 2.5f));
                    }

                    return;
                }

                var rawDest = new Vector3(decision.TargetDestination.X, decision.TargetDestination.Y, decision.TargetDestination.Z);
                Vector3 dest;
                bool differsFromLast = !_hasSnappedRoamWaypoint ||
                    (HorizontalDistSq(rawDest, _lastRawRoamWaypoint) > RoamWaypointDiffThresholdSq &&
                     HorizontalDistSq(rawDest, _lastSnappedRoamWaypoint) > RoamWaypointDiffThresholdSq);

                if (differsFromLast)
                {
                    int patrolAreaMask = _agent.areaMask != 0 ? _agent.areaMask : NavMesh.AllAreas;
                    _reusableRelocPath ??= new NavMeshPath();
                    if (NavMesh.SamplePosition(rawDest, out NavMeshHit hit, RoamNavMeshSnapRadiusMeters, patrolAreaMask) &&
                        !EnemySpawnClearance.IsStandingOnExcludedStructure(hit.position, transform, _clearanceRayBuffer) &&
                        !EnemySpawnClearance.IsStandingOnVehicleOrObstacleRoof(hit.position, transform, _clearanceRayBuffer) &&
                        !EnemySpawnClearance.IsPositionObstructed(
                            hit.position,
                            EnemyClearanceMode.SpawnStrict,
                            EnemySpawnClearance.RaiderProbeRadiusMeters,
                            EnemySpawnClearance.DefaultProbeHeightMeters,
                            transform,
                            _clearanceOverlapBuffer,
                            _clearanceRayBuffer) &&
                        NavMesh.CalculatePath(transform.position, hit.position, patrolAreaMask, _reusableRelocPath) &&
                        _reusableRelocPath.status == NavMeshPathStatus.PathComplete)
                    {
                        _lastRawRoamWaypoint = rawDest;
                        _lastSnappedRoamWaypoint = hit.position;
                        _hasSnappedRoamWaypoint = true;
                        dest = hit.position;
                        _state.OverrideCurrentRoamWaypoint(new SimVector3(hit.position.x, hit.position.y, hit.position.z));
                    }
                    else
                    {
                        _hasSnappedRoamWaypoint = false;
                        _state.NotifyRoamWaypointUnreachable();
                        _agent.isStopped = true;
                        return;
                    }
                }
                else
                {
                    if (!_agent.pathPending &&
                        (_agent.pathStatus == NavMeshPathStatus.PathInvalid ||
                         (_agent.pathStatus == NavMeshPathStatus.PathPartial && _agent.remainingDistance <= 1.2f)))
                    {
                        _hasSnappedRoamWaypoint = false;
                        _state.NotifyRoamWaypointUnreachable();
                        _agent.isStopped = true;
                        return;
                    }

                    dest = _lastSnappedRoamWaypoint;
                }

                _agent.isStopped = false;
                _agent.speed = decision.DesiredMoveSpeed;
                if (HorizontalDistSq(_agent.destination, dest) > 0.25f || !_agent.hasPath)
                {
                    if (!_agent.SetDestination(dest))
                    {
                        _hasSnappedRoamWaypoint = false;
                        _state.NotifyRoamWaypointUnreachable();
                        _agent.isStopped = true;
                    }
                }

                return;
            }

            _hasSnappedRoamWaypoint = false;

            if (decision.DesiredMoveSpeed <= 0.05f)
            {
                _agent.isStopped = true;
            }
            else
            {
                _agent.isStopped = false;
                _agent.speed = decision.DesiredMoveSpeed;
                Vector3 dest = ResolveFloorAwareDestination(decision.TargetDestination);
                if (HasDestinationChanged3D(_agent.destination, dest) || !_agent.hasPath)
                {
                    _agent.SetDestination(dest);
                }
            }

            if (decision.HasFacingTarget)
            {
                Vector3 lookDir = new Vector3(
                    decision.FacingTargetPosition.X - transform.position.x,
                    0f,
                    decision.FacingTargetPosition.Z - transform.position.z);
                if (lookDir.sqrMagnitude > 0.01f)
                {
                    Quaternion desired = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, desired, Mathf.Clamp01(Time.deltaTime * 10f));
                }
            }
        }

        private Vector3 ResolveFloorAwareDestination(SimVector3 rawTarget)
        {
            var rawDest = new Vector3(rawTarget.X, rawTarget.Y, rawTarget.Z);
            if (_hasResolvedNavDest && !HasDestinationChanged3D(_lastRawNavDest, rawDest, 0.16f, 0.35f))
            {
                return _lastSnappedNavDest;
            }

            Vector3 resolved = rawDest;
            if (NavMesh.SamplePosition(rawDest, out NavMeshHit tightHit, FloorAwareNavigationRules.DefaultFloorSampleRadiusMeters, NavMesh.AllAreas) &&
                FloorAwareNavigationRules.IsSampledNavPointOnTargetFloor(
                    rawTarget,
                    new SimVector3(tightHit.position.x, tightHit.position.y, tightHit.position.z),
                    FloorAwareNavigationRules.MaxSameFloorVerticalDeltaMeters))
            {
                resolved = tightHit.position;
            }
            else if (NavMesh.SamplePosition(rawDest, out NavMeshHit fallbackHit, FloorAwareNavigationRules.FallbackFloorSampleRadiusMeters, NavMesh.AllAreas) &&
                     FloorAwareNavigationRules.IsSampledNavPointOnTargetFloor(
                         rawTarget,
                         new SimVector3(fallbackHit.position.x, fallbackHit.position.y, fallbackHit.position.z),
                         FloorAwareNavigationRules.FallbackFloorVerticalDeltaMeters))
            {
                resolved = fallbackHit.position;
            }

            _hasResolvedNavDest = true;
            _lastRawNavDest = rawDest;
            _lastSnappedNavDest = resolved;
            return resolved;
        }

        private static bool HasDestinationChanged3D(Vector3 currentDest, Vector3 desiredDest, float horizontalThresholdSq = 0.25f, float verticalThresholdMeters = 0.6f)
        {
            return FloorAwareNavigationRules.HasDestinationChanged3D(
                new SimVector3(currentDest.x, currentDest.y, currentDest.z),
                new SimVector3(desiredDest.x, desiredDest.y, desiredDest.z),
                horizontalThresholdSq,
                verticalThresholdMeters);
        }

        private static float HorizontalDistSq(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return (dx * dx) + (dz * dz);
        }

        private float ComputeNearestLivingPlayerDistanceSq(Vector3 selfPos)
        {
            _squadTargetsBuffer.Clear();
            if (_coordinator != null)
            {
                _coordinator.GatherLivingSquadTargetsNonAlloc(_squadTargetsBuffer);
            }
            else if (_playerCombat != null && _playerCombat.CombatState != null && !_playerCombat.CombatState.IsDead)
            {
                _squadTargetsBuffer.Add(new RaidGameCoordinator.SquadCombatTarget(0UL, _playerCombat.transform.position, _playerCombat.transform));
            }

            if (_squadTargetsBuffer.Count == 0)
            {
                return float.MaxValue;
            }

            float minSq = float.MaxValue;
            for (int i = 0; i < _squadTargetsBuffer.Count; i++)
            {
                Vector3 d = _squadTargetsBuffer[i].Position - selfPos;
                float distSq = (d.x * d.x) + (d.z * d.z);
                if (distSq < minSq)
                {
                    minSq = distSq;
                }
            }

            return minSq;
        }

        public bool CheckLineOfSight(Vector3 selfPos, Vector3 targetPos, Transform targetTransform)
        {
            float sightMul = _coordinator != null && _coordinator.Atmosphere != null
                ? _coordinator.Atmosphere.EnemySightRangeMultiplier
                : 1.0f;
            return CheckLineOfSight(selfPos, targetPos, targetTransform, sightMul);
        }

        public bool CheckLineOfSight(Vector3 selfPos, Vector3 targetPos, Transform targetTransform, float sightMultiplier)
        {
            float effectiveSight = _state != null ? _state.Config.SightRangeMeters * sightMultiplier : 26.0f * sightMultiplier;
            Vector3 flatDelta = targetPos - selfPos;
            flatDelta.y = 0f;
            if (flatDelta.sqrMagnitude > effectiveSight * effectiveSight)
            {
                return false;
            }

            return HasUnobstructedMeleePath(selfPos, targetPos, targetTransform);
        }

        public bool HasUnobstructedMeleePath(Vector3 selfPos, Vector3 targetPos, Transform targetTransform)
        {
            Vector3 eyeOrigin = selfPos + (Vector3.up * _eyeHeight);
            Vector3 targetPoint = ResolveLosTargetPoint(targetPos, targetTransform);
            return HasUnobstructedRay(eyeOrigin, targetPoint, targetTransform, out _, out _);
        }

        private bool HasUnobstructedRay(
            Vector3 origin,
            Vector3 targetPoint,
            Transform targetTransform,
            out RaycastHit blockingHit,
            out bool hasBlockingHit)
        {
            blockingHit = default;
            hasBlockingHit = false;

            Vector3 dir = targetPoint - origin;
            float dist = dir.magnitude;
            if (dist <= 0.1f)
            {
                return true;
            }

            int hitCount = Physics.RaycastNonAlloc(
                origin,
                dir / dist,
                _losHitsBuffer,
                dist,
                ZsePhysicsLayers.BallisticRaycastMask,
                QueryTriggerInteraction.Ignore);

            float nearestDist = float.MaxValue;
            int nearestIndex = -1;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = _losHitsBuffer[i];
                Transform ht = h.transform;
                if (ht == null || h.collider == null || h.collider.isTrigger)
                {
                    continue;
                }

                if (ht == transform || ht.IsChildOf(transform))
                {
                    continue;
                }

                // R3-06: Fellow raiders/zombies must not block line-of-sight unless they are the intended target.
                bool isIntendedTarget = targetTransform != null && (ht == targetTransform || ht.IsChildOf(targetTransform));
                if (!isIntendedTarget &&
                    (h.collider.GetComponentInParent<RaiderEnemyController>() != null ||
                     h.collider.GetComponentInParent<ZombieEnemyController>() != null))
                {
                    continue;
                }

                if (h.distance < nearestDist)
                {
                    nearestDist = h.distance;
                    nearestIndex = i;
                }
            }

            if (nearestIndex < 0)
            {
                return hitCount < _losHitsBuffer.Length;
            }

            RaycastHit nearest = _losHitsBuffer[nearestIndex];
            if (targetTransform != null &&
                (nearest.transform == targetTransform || nearest.transform.IsChildOf(targetTransform)))
            {
                return hitCount < _losHitsBuffer.Length;
            }

            blockingHit = nearest;
            hasBlockingHit = true;
            return false;
        }

        private bool TryApplyInterveningRangedHit(
            Vector3 origin,
            Vector3 spreadDir,
            RaycastHit rayHit,
            int damage,
            float bleedChance,
            string activeWeaponId)
        {
            if (rayHit.collider == null || rayHit.transform == null)
            {
                return false;
            }

            // R3-11: Check if an intervening squad member stepped into the line of fire.
            for (int i = 0; i < _squadTargetsBuffer.Count; i++)
            {
                RaidGameCoordinator.SquadCombatTarget sq = _squadTargetsBuffer[i];
                if (sq.Transform != null && (rayHit.transform == sq.Transform || rayHit.transform.IsChildOf(sq.Transform)))
                {
                    _coordinator?.NotifySquadMemberAttackedByRaider(
                        sq.ClientId,
                        damage,
                        bleedChance,
                        _state.Style,
                        transform.position);
                    PlayRaiderAttackVfxAndAudio(
                        origin,
                        spreadDir,
                        rayHit.point,
                        rayHit.normal.sqrMagnitude > 0.0001f ? rayHit.normal : -spreadDir,
                        CombatSurfaceType.Flesh,
                        CombatHitZone.Body,
                        isRanged: true,
                        isKill: false,
                        notifyNetwork: true,
                        weaponId: activeWeaponId);
                    return true;
                }
            }

            ZombieEnemyController interveningZombie = rayHit.collider.GetComponentInParent<ZombieEnemyController>();
            if (interveningZombie != null && interveningZombie.IsAlive)
            {
                bool zKilled = interveningZombie.ApplyHostDamage(
                    damage,
                    rayHit.point,
                    spreadDir,
                    0.36f,
                    CombatHitZone.Body);
                PlayRaiderAttackVfxAndAudio(
                    origin,
                    spreadDir,
                    rayHit.point,
                    rayHit.normal.sqrMagnitude > 0.0001f ? rayHit.normal : -spreadDir,
                    CombatSurfaceType.Flesh,
                    CombatHitZone.Body,
                    isRanged: true,
                    isKill: zKilled,
                    notifyNetwork: true,
                    weaponId: activeWeaponId);
                return true;
            }

            return false;
        }

        private static float ResolveTargetFootY(Vector3 targetPos, Transform targetTransform)
        {
            if (targetTransform != null)
            {
                ThirdPersonCapsuleController playerCc = targetTransform.GetComponent<ThirdPersonCapsuleController>();
                if (playerCc != null)
                {
                    return playerCc.FootWorldPosition.y;
                }
            }

            return targetPos.y;
        }

        private void SpawnLootPouch()
        {
            _lootDroppedThisRaid = true;
            RaiderLootDropSpec drop = RaiderLootPlanner.RollDropForRole(ActiveRole, _raiderId ^ _lastUsedSeed);

            Vector3 desiredPos = transform.position + (transform.right * 0.45f);
            float groundY = ResolvePouchGroundY(desiredPos);
            Vector3 dropPos = new Vector3(desiredPos.x, groundY, desiredPos.z);

            var pouchGo = new GameObject($"RaiderLootPouch_{_raiderId}");
            pouchGo.transform.SetPositionAndRotation(dropPos, Quaternion.Euler(0f, transform.eulerAngles.y + 22f, 0f));

            Renderer highlight = AttachRaiderLootBagVisual(pouchGo.transform, groundY);

            LootContainerInteractable interactable = pouchGo.AddComponent<LootContainerInteractable>();
            int dropId = _coordinator != null ? _coordinator.AllocateNextDynamicDropId() : 0;
            // BUG-057: Raider drops use destroyOnLoot=true + unique dynamicDropId so Clients see & pick them up!
            interactable.ConfigureRuntimeDrop(
                drop.ContainerLabel,
                drop.ItemId,
                drop.Quantity,
                preferSecure: false,
                highlightRenderer: highlight,
                destroyOnLoot: true,
                dynamicDropId: dropId);
            interactable.SetIsRaiderLootBag(true);
            _coordinator?.RegisterDynamicLootContainer(interactable);
            _coordinator?.NotifyDynamicDropSpawnedOnHost();
        }

        private float ResolvePouchGroundY(Vector3 worldPos)
        {
            int hitCount = Physics.RaycastNonAlloc(
                worldPos + Vector3.up * 1.5f,
                Vector3.down,
                _corpseGroundHitsBuffer,
                6.0f,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            float bestY = float.MinValue;
            bool found = false;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = _corpseGroundHitsBuffer[i];
                if (h.collider == null || h.collider.isTrigger || h.transform == transform || h.transform.IsChildOf(transform))
                {
                    continue;
                }

                if (h.point.y > bestY)
                {
                    bestY = h.point.y;
                    found = true;
                }
            }

            if (found)
            {
                return bestY;
            }

            Terrain activeTerrain = Terrain.activeTerrain;
            if (activeTerrain != null)
            {
                return activeTerrain.SampleHeight(worldPos) + activeTerrain.transform.position.y;
            }

            return transform.position.y;
        }

        private Renderer AttachRaiderLootBagVisual(Transform parent, float groundY)
        {
            GameObject prefab = Resources.Load<GameObject>("Props/Prop_Raider_LootBag");
            if (prefab != null)
            {
                GameObject bagInst = Instantiate(prefab, parent, false);
                bagInst.name = "PouchMesh_LootBag";
                bagInst.transform.localPosition = Vector3.zero;
                bagInst.transform.localRotation = Quaternion.identity;

                Collider[] cols = bagInst.GetComponentsInChildren<Collider>(includeInactive: true);
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] != null)
                    {
                        Destroy(cols[i]);
                    }
                }

                Renderer[] renderers = bagInst.GetComponentsInChildren<Renderer>(includeInactive: false);
                ZseRenderingLayers.ApplyRendererLayerMask(renderers, ZseRenderingLayers.EnvironmentMask);

                // Issue #204 guard: ensure no renderer ships with a missing/error/default-white untextured material.
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer rr = renderers[i];
                    if (rr == null) continue;
                    Material[] mats = rr.sharedMaterials;
                    bool matChanged = false;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        Material mat = mats[m];
                        if (IsLootBagMaterialMissingOrDefaultWhite(mat))
                        {
                            EnsureRuntimeFallbackBagMaterials();
                            if (_runtimeBagMat != null)
                            {
                                mats[m] = _runtimeBagMat;
                                matChanged = true;
                            }
                        }
                    }

                    if (matChanged)
                    {
                        rr.sharedMaterials = mats;
                    }
                }

                bool hasBounds = false;
                Bounds combined = default;
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer rr = renderers[i];
                    if (rr == null || !rr.enabled) continue;
                    if (!hasBounds)
                    {
                        combined = rr.bounds;
                        hasBounds = true;
                    }
                    else
                    {
                        combined.Encapsulate(rr.bounds);
                    }
                }

                if (hasBounds)
                {
                    bagInst.transform.position += new Vector3(0f, (groundY + 0.004f) - combined.min.y, 0f);
                }

                // Issue #204: Return null so LootContainerInteractable does NOT stamp a _BaseColor=white
                // MaterialPropertyBlock over Prop_Raider_LootBag (destroyOnLoot=true removes it on pickup).
                return null;
            }

            // Multi-part procedural canvas duffel fallback (never a bare PrimitiveType.Cube!)
            Debug.LogWarning($"[RaiderEnemyController] Missing 'Props/Prop_Raider_LootBag' resource; using procedural fallback for '{parent.name}'.");
            EnsureRuntimeFallbackBagMaterials();

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "PouchMesh_Body";
            body.transform.SetParent(parent, false);
            body.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            body.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            body.transform.localScale = new Vector3(0.26f, 0.25f, 0.30f);
            Collider bodyCol = body.GetComponent<Collider>();
            if (bodyCol != null) Destroy(bodyCol);
            Renderer bodyR = body.GetComponent<Renderer>();
            if (bodyR != null && _runtimeBagMat != null) bodyR.sharedMaterial = _runtimeBagMat;

            for (int s = -1; s <= 1; s += 2)
            {
                GameObject strap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                strap.name = s < 0 ? "PouchMesh_StrapL" : "PouchMesh_StrapR";
                strap.transform.SetParent(parent, false);
                strap.transform.localPosition = new Vector3(s * 0.12f, 0.14f, 0f);
                strap.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                strap.transform.localScale = new Vector3(0.275f, 0.018f, 0.315f);
                Collider strapCol = strap.GetComponent<Collider>();
                if (strapCol != null) Destroy(strapCol);
                Renderer strapR = strap.GetComponent<Renderer>();
                if (strapR != null && _runtimeBagStrapMat != null) strapR.sharedMaterial = _runtimeBagStrapMat;
            }

            GameObject tag = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            tag.name = "PouchMesh_LootTag";
            tag.transform.SetParent(parent, false);
            tag.transform.localPosition = new Vector3(0f, 0.24f, 0.11f);
            tag.transform.localScale = new Vector3(0.08f, 0.05f, 0.05f);
            Collider tagCol = tag.GetComponent<Collider>();
            if (tagCol != null) Destroy(tagCol);
            Renderer tagR = tag.GetComponent<Renderer>();
            if (tagR != null && _runtimeBagAccentMat != null) tagR.sharedMaterial = _runtimeBagAccentMat;

            ZseRenderingLayers.ApplyRendererLayerMask(parent, ZseRenderingLayers.EnvironmentMask);
            // Issue #204: Return null so _activeColor=white MPB never turns the procedural fallback white.
            return null;
        }

        private void EnsureRuntimeFallbackBagMaterials()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
            {
                return;
            }

            if (_runtimeBagMat == null)
            {
                _runtimeBagMat = new Material(urpLit);
                _runtimeBagMat.SetColor("_BaseColor", new Color(0.36f, 0.34f, 0.25f, 1f));
                _runtimeBagMat.SetFloat("_Smoothness", 0.18f);
            }

            if (_runtimeBagStrapMat == null)
            {
                _runtimeBagStrapMat = new Material(urpLit);
                _runtimeBagStrapMat.SetColor("_BaseColor", new Color(0.14f, 0.15f, 0.16f, 1f));
                _runtimeBagStrapMat.SetFloat("_Smoothness", 0.24f);
            }

            if (_runtimeBagAccentMat == null)
            {
                _runtimeBagAccentMat = new Material(urpLit);
                _runtimeBagAccentMat.SetColor("_BaseColor", ZseArtPalette.QuarantineAmber);
                _runtimeBagAccentMat.SetFloat("_Smoothness", 0.34f);
            }
        }

        private static bool IsLootBagMaterialMissingOrDefaultWhite(Material mat)
        {
            if (mat == null || mat.shader == null)
            {
                return true;
            }

            string shaderName = mat.shader.name;
            if (string.IsNullOrEmpty(shaderName) ||
                string.Equals(shaderName, "Hidden/InternalErrorShader", StringComparison.Ordinal))
            {
                return true;
            }

            Texture baseMap = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null;
            if (baseMap == null && mat.HasProperty("_BaseColor"))
            {
                Color c = mat.GetColor("_BaseColor");
                if (c.r > 0.90f && c.g > 0.90f && c.b > 0.90f)
                {
                    return true;
                }
            }

            return false;
        }

        private void SetAnimatorAlwaysAnimateForDeath(Animator anim)
        {
            if (anim == null)
            {
                return;
            }

            if (_cullingTrackedAnimator != anim)
            {
                RestoreAnimatorCullingMode();
                _cullingTrackedAnimator = anim;
                _initialAnimatorCullingMode = anim.cullingMode;
            }

            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        private void RestoreAnimatorCullingMode()
        {
            if (_cullingTrackedAnimator != null)
            {
                _cullingTrackedAnimator.cullingMode = _initialAnimatorCullingMode;
                _cullingTrackedAnimator = null;
            }
        }

        private void EnableSkinnedMeshOffscreenBounds()
        {
            if (_visualRenderers == null)
            {
                return;
            }

            for (int i = 0; i < _visualRenderers.Length; i++)
            {
                if (_visualRenderers[i] is SkinnedMeshRenderer smr && !smr.updateWhenOffscreen)
                {
                    smr.updateWhenOffscreen = true;
                }
            }
        }

        private void EnterDeadPresentation()
        {
            if (_agent != null)
            {
                if (_agent.isOnNavMesh)
                {
                    _agent.isStopped = true;
                    _agent.ResetPath();
                }

                _agent.enabled = false;
            }

            if (_colliders != null)
            {
                for (int i = 0; i < _colliders.Length; i++)
                {
                    if (_colliders[i] != null)
                    {
                        _colliders[i].enabled = false;
                    }
                }
            }

            _boneHitboxRig?.SetCollidersEnabled(false);
            _isDeadCorpseSettling = true;
            _deadCorpseElapsed = 0f;
            _clientReloadRemaining = 0f;
            _audioGaitPhase = 0f;
            _lastAudioFootIndex = -1;
            _surfaceProbe.Reset();
            IsFlashlightLit = false;
            HasActiveSpotLight = false;
            UpdateFlashlightLightToggle();
            EnableSkinnedMeshOffscreenBounds();
            SetAnimatorAlwaysAnimateForDeath(ActiveAnimator);

            if (HasActiveAnimator)
            {
                EnsureActiveAnimatorOptionalParamsCached();
                ActiveAnimator.SetFloat(_hashSpeed, 0f);
                ActiveAnimator.SetBool(_hashIsAiming, false);
                if (_hasParamIsReloading) ActiveAnimator.SetBool(_hashIsReloading, false);
                if (_hasParamReload) ActiveAnimator.ResetTrigger(_hashReload);
                ActiveAnimator.SetBool(_hashIsDead, true);
                RecordAnimEvent(3);
            }
            else if (_visualRoot != null)
            {
                EnemyCorpseGroundingHelper.ApplyDeadCorpseGrounding(
                    transform, _visualRoot, null, _initialVisualLocalPos,
                    DeadCorpseFallDuration, DeadCorpseFallDuration, _corpseGroundHitsBuffer,
                    forceProceduralTip: true, out _);
                _isDeadCorpseSettling = false;
                RestoreAnimatorCullingMode();
            }

            _facialController?.SetCombatState(false, false, false, false, false, isDead: true);
        }

        private void LateUpdate()
        {
            bool isDead = IsAuthority ? (_state != null && _state.IsDead) : _clientReplicatedDead;
            if (!isDead)
            {
                SyncHeadHitboxTransform();
                SyncBoneHitboxes();
                return;
            }

            // Issue #267: Keep dead-corpse lifetime ticking after grounding settles for Co-op priority decay & lifecycle parity.
            _deadCorpseElapsed += Time.deltaTime;

            if (!_isDeadCorpseSettling || _visualRoot == null)
            {
                return;
            }

            bool hasActiveAnim = HasActiveAnimator;
            float settleElapsed = hasActiveAnim
                ? Mathf.Max(0f, _deadCorpseElapsed - CorpseGroundingRules.DefaultSettleDelaySeconds)
                : DeadCorpseFallDuration;
            EnemyCorpseGroundingHelper.ApplyDeadCorpseGrounding(
                transform,
                _visualRoot,
                hasActiveAnim ? ActiveAnimator : null,
                _initialVisualLocalPos,
                settleElapsed,
                DeadCorpseFallDuration,
                _corpseGroundHitsBuffer,
                forceProceduralTip: false,
                out float poseFlatness01);
            if (CorpseGroundingRules.ShouldFinishSettling(
                    hasActiveAnim,
                    _deadCorpseElapsed,
                    poseFlatness01,
                    out bool shouldForceProceduralTip))
            {
                if (shouldForceProceduralTip)
                {
                    EnemyCorpseGroundingHelper.ApplyDeadCorpseGrounding(
                        transform,
                        _visualRoot,
                        null,
                        _initialVisualLocalPos,
                        DeadCorpseFallDuration,
                        DeadCorpseFallDuration,
                        _corpseGroundHitsBuffer,
                        forceProceduralTip: true,
                        out _);
                }

                _isDeadCorpseSettling = false;
                RestoreAnimatorCullingMode();
            }
        }

        private void UpdateProceduralMotion(float dt, RaiderTickDecision decision)
        {
            if (_visualRoot == null || _state == null || _state.IsDead)
            {
                return;
            }

            float speed = _agent != null && _agent.enabled ? _agent.velocity.magnitude : 0f;
            float flinchFactor = ComputeFlinchFactor();
            float flinchPitch = _flinchPitchDegrees * flinchFactor;
            float flinchRoll = _flinchRollDegrees * flinchFactor;

            if (speed > 0.15f)
            {
                float cadence = _state.Style == RaiderCombatStyle.MeleeStealth ? 9.5f : 7.5f;
                _animPhase += dt * cadence;
                float bob = Mathf.Abs(Mathf.Sin(_animPhase)) * 0.055f;
                float sway = Mathf.Sin(_animPhase) * 3.8f;
                _visualRoot.localPosition = _initialVisualLocalPos + new Vector3(0f, bob, 0f);
                _visualRoot.localRotation = Quaternion.Euler(2.5f + flinchPitch, 0f, sway + flinchRoll);
            }
            else
            {
                _animPhase += dt * 2.1f;
                float breathe = Mathf.Sin(_animPhase) * 0.012f;
                float lean = decision.State == RaiderAiState.HoldDistance ? 3.0f : 0f;
                _visualRoot.localPosition = _initialVisualLocalPos + new Vector3(0f, breathe, 0f);
                _visualRoot.localRotation = Quaternion.Euler(lean + flinchPitch, 0f, flinchRoll);
            }
        }

        private void TriggerHitReaction(Vector3 attackDirection, float knockbackImpulseMeters, CombatHitZone hitZone)
        {
            Vector3 horizDir = NormalizeHorizontalDirection(attackDirection, -transform.forward);
            Vector3 impulse = ComputeKnockbackImpulse(attackDirection, knockbackImpulseMeters, hitZone);
            LastKnockbackImpulse = impulse;
            if (impulse.sqrMagnitude > 0.000001f)
            {
                _knockbackVelocity = impulse / KnockbackDuration;
                _knockbackRemaining = KnockbackDuration;
            }
            else
            {
                _knockbackVelocity = Vector3.zero;
                _knockbackRemaining = 0f;
            }

            Vector3 localDir = transform.InverseTransformDirection(horizDir);
            float baseTilt = hitZone == CombatHitZone.Head ? 15.0f : 10.5f;
            float impulseScale = Mathf.Clamp(0.65f + (impulse.magnitude * 0.6f), 0.65f, 1.25f);
            _flinchPitchDegrees = localDir.z * baseTilt * impulseScale;
            _flinchRollDegrees = -localDir.x * baseTilt * impulseScale;
            _flinchRemaining = FlinchDuration;

            if (_visualRoot != null)
            {
                _visualRoot.localRotation = Quaternion.Euler(_flinchPitchDegrees, 0f, _smoothedBankDegrees + _flinchRollDegrees);
            }

            SyncHeadHitboxTransform();

            if (HasActiveAnimator)
            {
                ActiveAnimator.SetTrigger(_hashHit);
            }

            RecordAnimEvent(2);
        }

        private Vector3 ComputeKnockbackImpulse(Vector3 attackDirection, float knockbackImpulseMeters, CombatHitZone hitZone)
        {
            Vector3 horizDir = NormalizeHorizontalDirection(attackDirection, -transform.forward);
            float scaled = Mathf.Max(0f, knockbackImpulseMeters);
            if (hitZone == CombatHitZone.Head)
            {
                scaled *= 1.25f;
            }

            return horizDir * Mathf.Clamp(scaled, 0f, MaxKnockbackImpulseMeters);
        }

        private static Vector3 NormalizeHorizontalDirection(Vector3 direction, Vector3 fallback)
        {
            Vector3 horiz = new Vector3(direction.x, 0f, direction.z);
            if (horiz.sqrMagnitude > 0.0001f)
            {
                return horiz.normalized;
            }

            Vector3 fb = new Vector3(fallback.x, 0f, fallback.z);
            return fb.sqrMagnitude > 0.0001f ? fb.normalized : Vector3.back;
        }

        private float ComputeFlinchFactor()
        {
            if (_flinchRemaining <= 0f)
            {
                return 0f;
            }

            float t = Mathf.Clamp01(_flinchRemaining / FlinchDuration);
            return t * t;
        }

        private void UpdateKnockback(float dt)
        {
            if (_knockbackRemaining <= 0f)
            {
                return;
            }

            float stepDt = Mathf.Min(dt, _knockbackRemaining);
            float t = _knockbackRemaining / KnockbackDuration;
            Vector3 step = _knockbackVelocity * (2f * t * stepDt);
            _knockbackRemaining = Mathf.Max(0f, _knockbackRemaining - dt);

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.Move(step);
            }

            if (_knockbackRemaining <= 0f)
            {
                _knockbackVelocity = Vector3.zero;
            }
        }

        private void ResolveHeadBones()
        {
            if (_firearmAnimator != null && _firearmAnimator.isHuman)
            {
                _cachedFirearmHeadBone = _firearmAnimator.GetBoneTransform(HumanBodyBones.Head);
                _cachedFirearmNeckBone = _firearmAnimator.GetBoneTransform(HumanBodyBones.Neck);
            }
            else
            {
                _cachedFirearmHeadBone = null;
                _cachedFirearmNeckBone = null;
            }

            if (_meleeAnimator != null && _meleeAnimator.isHuman)
            {
                _cachedMeleeHeadBone = _meleeAnimator.GetBoneTransform(HumanBodyBones.Head);
                _cachedMeleeNeckBone = _meleeAnimator.GetBoneTransform(HumanBodyBones.Neck);
            }
            else
            {
                _cachedMeleeHeadBone = null;
                _cachedMeleeNeckBone = null;
            }
        }

        private Vector3 ComputeHeadHitboxWorldCenter()
        {
            bool isFirearm = ActiveStyle == RaiderCombatStyle.FirearmLoud;
            Transform headBone = isFirearm ? _cachedFirearmHeadBone : _cachedMeleeHeadBone;
            Transform neckBone = isFirearm ? _cachedFirearmNeckBone : _cachedMeleeNeckBone;
            if (headBone == null)
            {
                ResolveHeadBones();
                headBone = isFirearm ? _cachedFirearmHeadBone : _cachedMeleeHeadBone;
                neckBone = isFirearm ? _cachedFirearmNeckBone : _cachedMeleeNeckBone;
            }

            if (headBone != null)
            {
                Vector3 skullUp = Vector3.up;
                if (neckBone != null)
                {
                    Vector3 neckToHead = headBone.position - neckBone.position;
                    if (neckToHead.sqrMagnitude > 0.0004f)
                    {
                        skullUp = neckToHead.normalized;
                    }
                }

                return headBone.position + (skullUp * CombatImpactRules.HeadBoneToCenterOffsetMeters);
            }

            return transform.position + (Vector3.up * CombatImpactRules.DefaultHeadCenterOffsetMeters);
        }

        private void EnsureHitboxesConfigured()
        {
            if (_bodyCollider == null)
            {
                _bodyCollider = GetComponent<CapsuleCollider>();
            }

            if (_bodyCollider != null)
            {
                Vector3 headCenter = ComputeHeadHitboxWorldCenter();
                float headAboveFeet = headCenter.y - transform.position.y;
                float maxTorsoHeight = IsLeader ? 1.54f : 1.46f;
                float clampedHeight = Mathf.Min(maxTorsoHeight, headAboveFeet - 0.14f);
                _bodyCollider.radius = IsLeader ? 0.32f : 0.30f;
                _bodyCollider.height = Mathf.Clamp(clampedHeight, 0.85f, 1.58f);
                _bodyCollider.center = new Vector3(0f, _bodyCollider.height * 0.5f, 0f);
            }

            if (_headHitboxCollider == null)
            {
                Transform existing = transform.Find("HeadHitbox");
                GameObject headGo = existing != null ? existing.gameObject : new GameObject("HeadHitbox");
                if (existing == null)
                {
                    headGo.transform.SetParent(transform, false);
                }

                headGo.layer = gameObject.layer;
                headGo.transform.localRotation = Quaternion.identity;
                headGo.transform.localScale = Vector3.one;

                _headHitboxCollider = headGo.GetComponent<SphereCollider>();
                if (_headHitboxCollider == null)
                {
                    _headHitboxCollider = headGo.AddComponent<SphereCollider>();
                }
            }

            float headRadiusScale = IsLeader ? 1.06f : 1.0f;
            _headHitboxCollider.isTrigger = false;
            _headHitboxCollider.center = Vector3.zero;
            _headHitboxCollider.radius = CombatImpactRules.DefaultHeadRadiusMeters * headRadiusScale;
            SyncHeadHitboxTransform();

            // Issue #92: bone-following torso/shoulder/limb capsules so leaning poses stay hittable (Body zone only).
            if (_boneHitboxRig == null)
            {
                _boneHitboxRig = new CharacterBoneHitboxRig(transform);
            }

            _boneHitboxRig.SetRadii(BoneHitboxRadii.ForRaider(IsLeader));
            _boneHitboxRig.Bind(ActiveAnimator);
            _boneHitboxRig.Sync(ActiveAnimator, ComputeVisualScaleFactor());
            _colliders = GetComponentsInChildren<Collider>(includeInactive: true);
        }

        private float ComputeVisualScaleFactor()
        {
            if (_visualRoot == null || _visualRoot == transform || Mathf.Abs(_initialVisualScale.y) <= 0.0001f)
            {
                return 1f;
            }

            return Mathf.Clamp(_visualRoot.localScale.y / _initialVisualScale.y, 0.5f, 2.0f);
        }

        private void SyncBoneHitboxes()
        {
            if (_boneHitboxRig == null || !IsAlive)
            {
                return;
            }

            if (_boneHitboxRig.Sync(ActiveAnimator, ComputeVisualScaleFactor()))
            {
                _colliders = GetComponentsInChildren<Collider>(includeInactive: true);
                _boneHitboxRig.SetCollidersEnabled(IsAlive);
            }
        }

        private void SyncHeadHitboxTransform()
        {
            if (_headHitboxCollider == null)
            {
                return;
            }

            Vector3 headCenter = ComputeHeadHitboxWorldCenter();
            Transform ht = _headHitboxCollider.transform;
            ht.localScale = Vector3.one;
            ht.position = headCenter;

            if (_bodyCollider != null)
            {
                float headAboveFeet = headCenter.y - transform.position.y;
                if (headAboveFeet > 1.0f && _bodyCollider.height > headAboveFeet - 0.11f)
                {
                    float clamped = Mathf.Max(0.85f, headAboveFeet - 0.14f);
                    _bodyCollider.height = clamped;
                    _bodyCollider.center = new Vector3(0f, clamped * 0.5f, 0f);
                }
            }
        }

        private static Vector3 ResolveLosTargetPoint(Vector3 targetPos, Transform targetTransform)
        {
            if (targetTransform != null)
            {
                ThirdPersonCapsuleController playerCc = targetTransform.GetComponent<ThirdPersonCapsuleController>();
                if (playerCc != null)
                {
                    float chestHeight = playerCc.IsCrouching ? 0.90f : 1.25f;
                    return playerCc.FootWorldPosition + (Vector3.up * chestHeight);
                }
            }

            return targetPos + (Vector3.up * 1.15f);
        }

        private void TriggerAttackAnimation(bool isRanged)
        {
            if (HasActiveAnimator)
            {
                ActiveAnimator.SetTrigger(isRanged ? _hashFire : _hashAttackMelee);
            }

            RecordAnimEvent(isRanged ? (byte)1 : (byte)4);
        }

        private void UpdateAnimatorLocomotion(float speed, bool isAiming, float dt)
        {
            if (!HasActiveAnimator)
            {
                return;
            }

            float smoothBlend = dt > 0f ? (1f - Mathf.Exp(-10f * dt)) : 1f;
            _smoothedSpeed = Mathf.Lerp(_smoothedSpeed, speed, smoothBlend);
            _currentMoveAnimSpeed = ComputeStrideMatchedAnimSpeed(_smoothedSpeed);

            EnsureActiveAnimatorOptionalParamsCached();
            ActiveAnimator.SetFloat(_hashSpeed, _smoothedSpeed, 0.12f, dt);
            ActiveAnimator.SetFloat(_hashMoveAnimSpeed, _currentMoveAnimSpeed);
            ActiveAnimator.SetBool(_hashIsAiming, isAiming);
            if (_hasParamIsReloading)
            {
                bool reloadingNow = IsAuthority ? IsReloading : (_clientReloadRemaining > 0f);
                ActiveAnimator.SetBool(_hashIsReloading, reloadingNow);
                if (reloadingNow && !_hasMeasuredReloadClipDuration && _hasParamReloadSpeed)
                {
                    TryRefreshActiveReloadClipLength(ActiveAnimator);
                    if (_hasMeasuredReloadClipDuration)
                    {
                        float reloadDuration = ResolveReloadDurationSeconds();
                        float speedScale = Mathf.Clamp(_cachedReloadClipDurationSeconds / Mathf.Max(0.5f, reloadDuration), 0.35f, 2.5f);
                        ActiveAnimator.SetFloat(_hashReloadSpeed, speedScale);
                    }
                }
            }
        }

        private static float ComputeStrideMatchedAnimSpeed(float actualSpeed)
        {
            if (actualSpeed < 0.12f)
            {
                return 1.0f;
            }

            float refSpeed;
            if (actualSpeed <= 1.90f)
            {
                refSpeed = 1.90f;
            }
            else
            {
                float t = Mathf.InverseLerp(1.90f, 4.00f, actualSpeed);
                refSpeed = Mathf.Lerp(1.90f, 4.00f, t);
            }

            return Mathf.Clamp(actualSpeed / Mathf.Max(0.25f, refSpeed), 0.78f, 1.35f);
        }

        private void UpdateTurnBanking(float speed, float dt)
        {
            if (_visualRoot == null || !HasActiveAnimator)
            {
                return;
            }

            float currentYaw = transform.eulerAngles.y;
            float targetBank = 0f;
            if (dt > 0.0001f && speed > 0.35f)
            {
                float yawRate = Mathf.DeltaAngle(_previousYawDegrees, currentYaw) / dt;
                targetBank = Mathf.Clamp(-yawRate * 0.025f, -5.0f, 5.0f);
            }
            _previousYawDegrees = currentYaw;

            float blend = dt > 0f ? (1f - Mathf.Exp(-9f * dt)) : 1f;
            _smoothedBankDegrees = Mathf.Lerp(_smoothedBankDegrees, targetBank, blend);
            float flinchFactor = ComputeFlinchFactor();
            _visualRoot.localRotation = Quaternion.Euler(
                _flinchPitchDegrees * flinchFactor,
                0f,
                _smoothedBankDegrees + (_flinchRollDegrees * flinchFactor));
        }

        private void ResetAnimatorInstance(Animator anim)
        {
            if (anim == null || !anim.enabled || anim.runtimeAnimatorController == null)
            {
                return;
            }

            anim.applyRootMotion = false;
            if (anim.gameObject.activeInHierarchy)
            {
                CacheOptionalAnimatorParametersAndReloadClip(anim);
                anim.Rebind();
                anim.SetBool(_hashIsDead, false);
                anim.SetBool(_hashIsAiming, false);
                anim.SetFloat(_hashSpeed, 0f);
                anim.SetFloat(_hashMoveAnimSpeed, 1f);
                anim.ResetTrigger(_hashFire);
                anim.ResetTrigger(_hashAttackMelee);
                anim.ResetTrigger(_hashHit);
                if (_hasParamIsReloading) anim.SetBool(_hashIsReloading, false);
                if (_hasParamReload) anim.ResetTrigger(_hashReload);
                if (_hasParamReloadSpeed) anim.SetFloat(_hashReloadSpeed, 1f);
                anim.Update(0f);
            }
        }

        private void RecordAnimEvent(byte eventKind)
        {
            _lastAnimEventKind = eventKind;
            unchecked
            {
                _animEventSeq++;
            }
        }

        public void ApplyClientReplicatedState(
            RaiderCombatStyle style,
            Vector3 worldPosition,
            float yawDegrees,
            float moveSpeed,
            bool isAiming,
            bool isDead,
            byte eventSeq,
            byte eventKind)
        {
            if (IsAuthority)
            {
                return;
            }

            if (_agent != null && _agent.enabled)
            {
                _agent.enabled = false;
            }

            if (_explicitStyle != style)
            {
                _explicitStyle = style;
                ApplyStyleModelVisibility(style == RaiderCombatStyle.FirearmLoud);
            }

            ApplyClientReplicatedCommon(worldPosition, yawDegrees, moveSpeed, isAiming, isDead, eventSeq, eventKind);
        }

        public void ApplyClientReplicatedState(
            RaiderRole role,
            bool isFlashlightOn,
            Vector3 worldPosition,
            float yawDegrees,
            float moveSpeed,
            bool isAiming,
            bool isDead,
            byte eventSeq,
            byte eventKind)
        {
            if (IsAuthority)
            {
                return;
            }

            if (_agent != null && _agent.enabled)
            {
                _agent.enabled = false;
            }

            bool roleChanged = !_hasExplicitRole || _explicitRole != role;
            _explicitRole = Enum.IsDefined(typeof(RaiderRole), role) ? role : RaiderRole.Scout;
            _hasExplicitRole = true;
            _explicitStyle = RaiderCombatStyle.FirearmLoud;
            _hasExplicitClientFlashlightState = true;
            _clientReplicatedFlashlightOn = isFlashlightOn;
            IsFlashlightLit = isFlashlightOn && !isDead;

            if (roleChanged)
            {
                ApplyStyleModelVisibility(isFirearm: true);
                ApplyRoleVisuals(_explicitRole, isFirearm: true);
                EnsureHitboxesConfigured();
            }

            UpdateFlashlightLightToggle();
            ApplyClientReplicatedCommon(worldPosition, yawDegrees, moveSpeed, isAiming, isDead, eventSeq, eventKind);
        }

        private void ApplyClientReplicatedCommon(
            Vector3 worldPosition,
            float yawDegrees,
            float moveSpeed,
            bool isAiming,
            bool isDead,
            byte eventSeq,
            byte eventKind)
        {
            if (!_hasClientReplicaState)
            {
                transform.position = worldPosition;
                transform.rotation = Quaternion.Euler(0f, yawDegrees, 0f);
                _hasClientReplicaState = true;
            }

            _clientTargetPos = worldPosition;
            _clientTargetYaw = yawDegrees;
            _clientReplicatedSpeed = moveSpeed;
            _clientReplicatedAiming = isAiming;

            if (isDead && !_clientReplicatedDead)
            {
                _clientReplicatedDead = true;
                EnterDeadPresentation();
            }
            else if (!isDead && _clientReplicatedDead)
            {
                _clientReplicatedDead = false;
                _isDeadCorpseSettling = false;
                _deadCorpseElapsed = 0f;
                RestoreAnimatorCullingMode();
                if (_visualRoot != null)
                {
                    _visualRoot.localPosition = _initialVisualLocalPos;
                    _visualRoot.localRotation = Quaternion.identity;
                }
                if (HasActiveAnimator)
                {
                    ActiveAnimator.SetBool(_hashIsDead, false);
                }
            }

            if (!isDead && eventSeq != _lastAppliedClientEventSeq)
            {
                _lastAppliedClientEventSeq = eventSeq;
                if (eventKind == 1)
                {
                    if (HasActiveAnimator)
                    {
                        ActiveAnimator.SetTrigger(_hashFire);
                    }

                    // BUG-063: Replicate 3P muzzle VFX & shot audio on Co-op clients (skipped if explicit broadcast RPC just played)
                    if ((Time.unscaledTime - _lastExplicitRaiderVfxTime) > 0.06f)
                    {
                        Vector3 muzzleOrigin = ActiveWeaponOriginAnchor != null
                            ? ActiveWeaponOriginAnchor.position
                            : transform.position + (Vector3.up * 1.42f) + (transform.forward * 0.45f);
                        Vector3 shotDir = transform.forward;
                        Vector3 tracerEnd = muzzleOrigin + (shotDir * 28f);
                        PlayRaiderAttackVfxAndAudio(
                            muzzleOrigin,
                            shotDir,
                            tracerEnd,
                            -shotDir,
                            CombatSurfaceType.None,
                            CombatHitZone.Body,
                            isRanged: true,
                            isKill: false,
                            notifyNetwork: false,
                            weaponId: ResolveWeaponIdForRole(ActiveRole, ActiveStyle));
                    }
                }
                else if (eventKind == 4)
                {
                    if (HasActiveAnimator)
                    {
                        ActiveAnimator.SetTrigger(_hashAttackMelee);
                    }

                    if ((Time.unscaledTime - _lastExplicitRaiderVfxTime) > 0.06f)
                    {
                        ZseProceduralAudio audio = _coordinator != null ? _coordinator.ProceduralAudio : FindAnyObjectByType<ZseProceduralAudio>();
                        audio?.PlayRaiderMelee(transform.position);
                    }
                }
                else if (eventKind == 2)
                {
                    TriggerHitReaction(-transform.forward, DefaultHitKnockbackMeters, CombatHitZone.Body);
                }
                else if (eventKind == 5)
                {
                    ZseProceduralAudio audio = _coordinator != null ? _coordinator.ProceduralAudio : FindAnyObjectByType<ZseProceduralAudio>();
                    audio?.PlayRaiderReload(transform.position);
                    _clientReloadRemaining = TriggerReloadAnimation();
                }
                else if (eventKind == 6)
                {
                    ZseProceduralAudio audio = _coordinator != null ? _coordinator.ProceduralAudio : FindAnyObjectByType<ZseProceduralAudio>();
                    audio?.PlayRaiderCallout(transform.position);
                }
            }
        }

        private void UpdateClientReplicatedPresentation(float dt)
        {
            if (_clientReloadRemaining > 0f)
            {
                _clientReloadRemaining = Mathf.Max(0f, _clientReloadRemaining - dt);
            }

            if (!_hasClientReplicaState)
            {
                UpdateFacialExpressions();
                return;
            }

            float blend = 1f - Mathf.Exp(-12f * dt);
            transform.position = Vector3.Lerp(transform.position, _clientTargetPos, blend);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, _clientTargetYaw, 0f), blend);

            if (!_clientReplicatedDead)
            {
                TickAudioFootsteps(_clientReplicatedSpeed, dt);
                UpdateAnimatorLocomotion(_clientReplicatedSpeed, _clientReplicatedAiming, dt);
                UpdateTurnBanking(_clientReplicatedSpeed, dt);
            }

            UpdateFacialExpressions();
        }

        private void TickAudioFootsteps(float speed, float dt)
        {
            if (dt <= 0f || !IsAlive || !gameObject.activeInHierarchy || speed <= 0.25f)
            {
                return;
            }

            _audioGaitPhase += (dt * speed) / RaiderStrideCycleMeters;
            if (_audioGaitPhase >= 1f)
            {
                _audioGaitPhase -= Mathf.Floor(_audioGaitPhase);
            }

            int footIndex = _audioGaitPhase < 0.5f ? 0 : 1;
            if (_lastAudioFootIndex >= 0 && footIndex != _lastAudioFootIndex)
            {
                Vector3 pos = transform.position;
                CombatSurfaceType surface = _surfaceProbe.SampleSurface(pos, transform, Time.timeAsDouble);
                ResolveProceduralAudio()?.PlayWorldFootstep3D(
                    _raiderId,
                    FootstepGaitProfile.RaiderBoot,
                    surface,
                    pos,
                    isCharging: false,
                    isLeftFoot: footIndex == 0,
                    volumeScale: 1f,
                    ignoredRoot: transform);
            }

            _lastAudioFootIndex = footIndex;
        }

        private ZseProceduralAudio ResolveProceduralAudio()
        {
            if (_coordinator != null && _coordinator.ProceduralAudio != null)
            {
                _cachedAudio = _coordinator.ProceduralAudio;
                return _cachedAudio;
            }

            if (_cachedAudio == null)
            {
                _cachedAudio = FindAnyObjectByType<ZseProceduralAudio>();
            }

            return _cachedAudio;
        }

        private void InitializeState(int seed)
        {
            _lastUsedSeed = seed;
            _enemiesConfig = JsonConfigLoader.LoadEnemies(_enemiesConfigJson);

            RaiderStyleConfig styleCfg;
            RaiderCombatStyle chosenStyle;
            if (_hasExplicitRole)
            {
                styleCfg = _enemiesConfig.GetRaiderByRole(_explicitRole);
                chosenStyle = styleCfg.Style;
            }
            else if (_useRandomStyleFromSeed)
            {
                uint roleRng = DeterministicRng.MixSeed(seed, 0x524F4C53u);
                // Legacy/scene raiders without an explicit Outpost assignment roll among standard roles (Scout/Breacher/Marksman);
                // Leader (Boss-Light with armor + guaranteed outpost key) is assigned exclusively via ConfigureRaiderRole.
                RaiderRole rolledRole = (RaiderRole)(DeterministicRng.NextUInt(ref roleRng) % 3u);
                _explicitRole = rolledRole;
                styleCfg = _enemiesConfig.GetRaiderByRole(rolledRole);
                chosenStyle = styleCfg.Style;
            }
            else if (_explicitStyle == RaiderCombatStyle.MeleeStealth)
            {
                _explicitRole = RaiderRole.Breacher;
                styleCfg = _enemiesConfig.GetRaider(RaiderCombatStyle.MeleeStealth);
                chosenStyle = RaiderCombatStyle.MeleeStealth;
            }
            else
            {
                _explicitRole = RaiderRole.Scout;
                styleCfg = _enemiesConfig.GetRaiderByRole(RaiderRole.Scout);
                chosenStyle = RaiderCombatStyle.FirearmLoud;
            }

            _state = new RaiderAgentState(_raiderId, styleCfg, new SimVector3(_spawnPosition.x, _spawnPosition.y, _spawnPosition.z));
            if (_hasConfiguredRoamConfig)
            {
                _state.ConfigureRoaming(_configuredRoamConfig, new SimVector3(_spawnPosition.x, _spawnPosition.y, _spawnPosition.z));
            }

            SyncStyleVisuals();

            if (_agent != null)
            {
                _agent.speed = styleCfg.PatrolSpeed;
                _agent.stoppingDistance = chosenStyle == RaiderCombatStyle.FirearmLoud ? 1.2f : Mathf.Max(1.0f, styleCfg.AttackRangeMeters - 0.35f);
            }
        }

        private void ResolveVisualReferences()
        {
            if (_visualRoot == null)
            {
                Transform v = transform.Find("Visual");
                _visualRoot = v != null ? v : transform;
            }

            if (_firearmVisualModel == null && _visualRoot != null)
            {
                Transform f = _hasExplicitRole ? _visualRoot.Find($"Char_Raider_{_explicitRole}") : null;
                if (f == null) f = _visualRoot.Find("Char_Raider_Scout");
                if (f == null) f = _visualRoot.Find("Char_Raider_Marksman");
                if (f == null) f = _visualRoot.Find("Char_Raider_Leader");
                if (f == null) f = _visualRoot.Find("Char_Raider_Breacher");
                if (f != null) _firearmVisualModel = f.gameObject;
            }

            if (_meleeVisualModel == null && _visualRoot != null)
            {
                Transform m = _visualRoot.Find("Char_Raider_Breacher");
                if (m != null)
                {
                    _meleeVisualModel = m.gameObject;
                }
                else if (_firearmVisualModel != null)
                {
                    _meleeVisualModel = _firearmVisualModel;
                }
            }

            if (_firearmVisualModel == null && _meleeVisualModel != null)
            {
                _firearmVisualModel = _meleeVisualModel;
            }

            if (_firearmAnimator == null && _firearmVisualModel != null)
            {
                _firearmAnimator = _firearmVisualModel.GetComponentInChildren<Animator>(includeInactive: true);
            }

            if (_meleeAnimator == null && _meleeVisualModel != null)
            {
                _meleeAnimator = _meleeVisualModel.GetComponentInChildren<Animator>(includeInactive: true);
            }

            if (_firearmAnimator == null && _meleeAnimator != null)
            {
                _firearmAnimator = _meleeAnimator;
            }
            else if (_meleeAnimator == null && _firearmAnimator != null)
            {
                _meleeAnimator = _firearmAnimator;
            }

            if (_firearmAnimator != null) _firearmAnimator.applyRootMotion = false;
            if (_meleeAnimator != null) _meleeAnimator.applyRootMotion = false;
            ResolveHeadBones();

            if (_firearmMuzzleAnchor == null && _firearmVisualModel != null)
            {
                _firearmMuzzleAnchor = FindNamedDescendant(_firearmVisualModel.transform, "MuzzleAnchor")
                    ?? FindNamedDescendant(_firearmVisualModel.transform, "Anchor_Muzzle")
                    ?? FindNamedDescendant(_firearmVisualModel.transform, "MuzzleTip")
                    ?? FindNamedDescendant(_firearmVisualModel.transform, "Anchor_Hand_R");
            }

            if (_baseFirearmMuzzleAnchor == null && _firearmMuzzleAnchor != null &&
                (_activeRoleWeaponInstance == null || !_firearmMuzzleAnchor.IsChildOf(_activeRoleWeaponInstance.transform)))
            {
                _baseFirearmMuzzleAnchor = _firearmMuzzleAnchor;
            }

            if (_meleeWeaponAnchor == null && _meleeVisualModel != null)
            {
                _meleeWeaponAnchor = FindNamedDescendant(_meleeVisualModel.transform, "WeaponTipAnchor")
                    ?? FindNamedDescendant(_meleeVisualModel.transform, "Anchor_Hand_R");
            }
        }

        private void SyncStyleVisuals()
        {
            ResolveVisualReferences();
            bool isFirearm = _state == null || _state.Style == RaiderCombatStyle.FirearmLoud;
            ApplyStyleModelVisibility(isFirearm);
            ApplyRoleVisuals(ActiveRole, isFirearm);
        }

        private void ApplyRoleVisuals(RaiderRole role, bool isFirearm)
        {
            if (_visualRoot != null)
            {
                _visualRoot.localScale = _initialVisualScale * LeaderVisualScaleMultiplier;
            }

            if (_visualizedRole != role || _visualizedIsFirearm != isFirearm)
            {
                _visualizedRole = role;
                _visualizedIsFirearm = isFirearm;
                AttachRoleWeaponModel(role, isFirearm);
                ApplyRoleColorTint(role);
                ReattachFlashlightRigToActiveAnchor();
                ZseRenderingLayers.ApplyRendererLayerMask(transform, ZseRenderingLayers.CharacterMask);
            }

            CacheOptionalAnimatorParametersAndReloadClip(ActiveAnimator);
            EnsureAnimatorIkRelay(ActiveAnimator);
            EnsureFacialExpressionController();
        }

        /// <summary>
        /// Aligns a <c>WP_*_World</c> weapon instance onto a Humanoid Raider's <c>Anchor_Hand_R</c>
        /// (exact world-aligned <c>Matrix.Identity(4)</c> basis matching Viktor's <c>Char_Survivor_Hub.fbx</c>
        /// and <see cref="SurvivorAppearanceRig"/>), using <see cref="WeaponVisualCatalog"/> <c>WorldHandEuler</c>
        /// and <c>Anchor_Grip_R</c> offset.
        /// When the Raider uses the pistol-pose controller (<c>AC_Raider_Firearm</c>, e.g. Scout holding <c>WP_Smg9mm_World</c>),
        /// <paramref name="usePistolHandPose"/> selects <c>gun_pistol_9mm</c>'s calibrated wrist Euler so the barrel aims forward.
        /// </summary>
        public static void ApplyRoleWeaponHandPose(
            string weaponId,
            Transform weaponTransform,
            Transform rightHandBone,
            Transform handAnchor,
            bool isFirearm,
            bool usePistolHandPose = false)
        {
            if (weaponTransform == null)
            {
                return;
            }

            Transform mountParent = handAnchor != null ? handAnchor : rightHandBone;
            if (mountParent != null && weaponTransform.parent != mountParent)
            {
                weaponTransform.SetParent(mountParent, worldPositionStays: false);
            }

            weaponTransform.localScale = Vector3.one;

            WeaponVisualCatalog.Shared.TryGetWeapon(weaponId, out WeaponVisualEntry entry);
            Vector3 handPos = entry != null ? entry.WorldHandPos : Vector3.zero;
            Vector3 handEuler;
            if (usePistolHandPose)
            {
                // MX_Raider_Pistol_Shoot (AC_Raider_Firearm / Scout) on world-aligned T-pose Anchor_Hand_R:
                // Measured barrel +Z -> (0, 0, +1.00) and top rail +Y -> (0, +1.00, 0) at Euler(103.2, 0, 0).
                handPos = Vector3.zero;
                handEuler = new Vector3(103.2f, 0.0f, 0.0f);
            }
            else
            {
                handEuler = entry != null && entry.WorldHandEuler.sqrMagnitude > 0.01f
                    ? entry.WorldHandEuler
                    : (isFirearm ? new Vector3(52.0f, 191.9f, 246.3f) : new Vector3(35.1f, 141.9f, 171.3f));
            }

            Quaternion targetRot = Quaternion.Euler(handEuler);
            weaponTransform.localPosition = Vector3.zero;
            weaponTransform.localRotation = targetRot;

            Transform gripR = FindNamedDescendant(weaponTransform, "Anchor_Grip_R");
            if (gripR != null)
            {
                Vector3 gripLocal = weaponTransform.InverseTransformPoint(gripR.position);
                Vector3 scaledGripLocal = Vector3.Scale(gripLocal, weaponTransform.localScale);
                handPos -= targetRot * scaledGripLocal;
            }

            weaponTransform.localPosition = handPos;
        }

        private void EnsureAnimatorIkRelay(Animator anim)
        {
            if (anim == null)
            {
                return;
            }

            RaiderAnimatorIkRelay relay = anim.gameObject.GetComponent<RaiderAnimatorIkRelay>();
            if (relay == null)
            {
                relay = anim.gameObject.AddComponent<RaiderAnimatorIkRelay>();
            }

            relay.Bind(this);
            _ikRelay = relay;
        }

        private void ClearLeftHandGripIk()
        {
            _leftHandIkWeight = 0f;
            if (ActiveAnimator != null)
            {
                ActiveAnimator.SetIKPositionWeight(AvatarIKGoal.LeftHand, 0f);
                ActiveAnimator.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0f);
                ActiveAnimator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 0f);
            }
        }

        private void ResolveLeftHandBasisIfNeeded(Animator anim)
        {
            if (_leftHandBasisResolved || anim == null || !anim.isHuman)
            {
                return;
            }

            _leftHandBasisResolved = true;
            _leftHandBone = anim.GetBoneTransform(HumanBodyBones.LeftHand);
            _leftUpperArmBone = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            Transform lowerArm = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            if (_leftUpperArmBone != null && lowerArm != null && _leftHandBone != null)
            {
                float measuredLen = Vector3.Distance(_leftUpperArmBone.position, lowerArm.position)
                                    + Vector3.Distance(lowerArm.position, _leftHandBone.position);
                if (measuredLen > 0.25f && measuredLen < 1.25f)
                {
                    _leftArmLength = measuredLen;
                }
            }

            if (_leftHandBone == null)
            {
                return;
            }

            Transform mid1 = anim.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            Transform thumb1 = anim.GetBoneTransform(HumanBodyBones.LeftThumbProximal);

            Vector3 fingerVec = mid1 != null
                ? (mid1.position - _leftHandBone.position)
                : (lowerArm != null ? (_leftHandBone.position - lowerArm.position) : transform.forward);
            Vector3 fingerDir = fingerVec.sqrMagnitude > 1e-6f ? fingerVec.normalized : transform.forward;
            Vector3 thumbVec = (thumb1 != null && mid1 != null)
                ? (thumb1.position - mid1.position)
                : transform.right;
            Vector3 thumbSide = thumbVec.sqrMagnitude > 1e-6f ? thumbVec.normalized : transform.right;
            Vector3 palmNormal = Vector3.Cross(thumbSide, fingerDir);
            if (palmNormal.sqrMagnitude < 1e-5f)
            {
                palmNormal = -transform.up;
            }
            else
            {
                palmNormal.Normalize();
            }

            _leftHandFwdLocal = _leftHandBone.InverseTransformDirection(fingerDir).normalized;
            _leftHandPalmLocal = _leftHandBone.InverseTransformDirection(palmNormal).normalized;
        }

        /// <summary>
        /// Zero-GC distance-gated (&lt;= 22m) Humanoid Left-Hand grip IK targeting the equipped firearm's <c>Anchor_Grip_L</c>,
        /// invoked via <see cref="RaiderAnimatorIkRelay"/> on Base Layer (<c>layerIndex == 0</c>).
        /// Cleanly suppressed when dead, reloading, melee-attacking, hit-reacting, or holding a melee weapon.
        /// </summary>
        public void HandleAnimatorIK(int layerIndex)
        {
            Animator anim = ActiveAnimator;
            if (layerIndex != 0 || anim == null || !anim.isActiveAndEnabled || anim.runtimeAnimatorController == null ||
                anim.avatar == null || !anim.avatar.isValid || !anim.avatar.isHuman)
            {
                return;
            }

            if (!IsAlive ||
                ActiveStyle != RaiderCombatStyle.FirearmLoud ||
                IsReloading ||
                _clientReloadRemaining > 0f ||
                _activeWeaponLeftGripAnchor == null ||
                !_activeWeaponLeftGripAnchor.gameObject.activeInHierarchy)
            {
                ClearLeftHandGripIk();
                return;
            }

            if (anim.layerCount > 1)
            {
                AnimatorStateInfo curUpper = anim.GetCurrentAnimatorStateInfo(1);
                bool inTrans = anim.IsInTransition(1);
                int curHash = curUpper.shortNameHash;
                int nextHash = inTrans ? anim.GetNextAnimatorStateInfo(1).shortNameHash : curHash;
                if (curHash == _hashStateAttackMelee || nextHash == _hashStateAttackMelee ||
                    curHash == _hashStateHitReact || nextHash == _hashStateHitReact ||
                    curHash == _hashStateReload || nextHash == _hashStateReload)
                {
                    ClearLeftHandGripIk();
                    return;
                }
            }

            if (_cachedMainCamera == null || !_cachedMainCamera.isActiveAndEnabled)
            {
                _cachedMainCamera = Camera.main;
            }

            float distSq = _cachedMainCamera != null
                ? (_cachedMainCamera.transform.position - transform.position).sqrMagnitude
                : 0f;
            if (distSq > LeftHandIkMaxDistanceSq)
            {
                ClearLeftHandGripIk();
                return;
            }

            ResolveLeftHandBasisIfNeeded(anim);
            Vector3 leftShoulderLocal = _leftUpperArmBone != null
                ? transform.InverseTransformPoint(_leftUpperArmBone.position)
                : new Vector3(-0.18f, 1.40f, -0.02f);
            Vector3 targetLocal = transform.InverseTransformPoint(_activeWeaponLeftGripAnchor.position);
            if (!CoopRemotePlayerAvatar.IsLeftHandGripTargetAnatomicallyValid(targetLocal, leftShoulderLocal, _leftArmLength))
            {
                ClearLeftHandGripIk();
                return;
            }

            float dt = Time.deltaTime;
            _leftHandIkWeight = Mathf.MoveTowards(_leftHandIkWeight, 0.88f, dt * 8f);
            if (_leftHandIkWeight <= 0.005f)
            {
                anim.SetIKPositionWeight(AvatarIKGoal.LeftHand, 0f);
                anim.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0f);
                anim.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 0f);
                return;
            }

            Transform leftGrip = _activeWeaponLeftGripAnchor;
            anim.SetIKPositionWeight(AvatarIKGoal.LeftHand, _leftHandIkWeight);
            anim.SetIKPosition(AvatarIKGoal.LeftHand, leftGrip.position);

            Vector3 elbowHintLocal = CoopRemotePlayerAvatar.ComputeLeftElbowHintLocal(leftShoulderLocal, targetLocal, isVerticalGrip: false);
            anim.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, _leftHandIkWeight * 0.65f);
            anim.SetIKHintPosition(AvatarIKHint.LeftElbow, transform.TransformPoint(elbowHintLocal));

            if (_leftHandBone != null && _leftHandFwdLocal.sqrMagnitude > 1e-4f && _leftHandPalmLocal.sqrMagnitude > 1e-4f)
            {
                Vector3 desiredFwd = (leftGrip.forward * 0.78f + leftGrip.right * 0.56f + leftGrip.up * 0.24f).normalized;
                Vector3 desiredPalm = (leftGrip.up * 0.72f + leftGrip.right * 0.69f).normalized;
                Vector3 curFwd = _leftHandBone.TransformDirection(_leftHandFwdLocal).normalized;
                Vector3 curPalm = _leftHandBone.TransformDirection(_leftHandPalmLocal).normalized;
                Vector3 orthoCurPalm = curPalm - curFwd * Vector3.Dot(curPalm, curFwd);
                Vector3 orthoDesPalm = desiredPalm - desiredFwd * Vector3.Dot(desiredPalm, desiredFwd);
                if (orthoCurPalm.sqrMagnitude > 1e-5f && orthoDesPalm.sqrMagnitude > 1e-5f)
                {
                    Quaternion curBasis = Quaternion.LookRotation(curFwd, orthoCurPalm.normalized);
                    Quaternion desBasis = Quaternion.LookRotation(desiredFwd, orthoDesPalm.normalized);
                    Quaternion targetRot = desBasis * Quaternion.Inverse(curBasis) * anim.GetIKRotation(AvatarIKGoal.LeftHand);
                    anim.SetIKRotationWeight(AvatarIKGoal.LeftHand, _leftHandIkWeight * 0.42f);
                    anim.SetIKRotation(AvatarIKGoal.LeftHand, targetRot);
                    return;
                }
            }

            anim.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0f);
        }

        private static string ResolveWeaponIdForRole(RaiderRole role, RaiderCombatStyle style)
        {
            if (style == RaiderCombatStyle.MeleeStealth)
            {
                return "melee_machete";
            }

            switch (role)
            {
                case RaiderRole.Breacher: return "gun_shotgun_12g";
                case RaiderRole.Marksman: return "gun_dmr_sks";
                case RaiderRole.Leader: return "gun_carbine_556";
                default: return "gun_smg_9mm";
            }
        }

        private static string ResolveWeaponResourcePath(RaiderRole role, bool isFirearm)
        {
            if (!isFirearm)
            {
                return "Weapons/World/WP_Machete_World";
            }

            switch (role)
            {
                case RaiderRole.Breacher: return "Weapons/World/WP_Shotgun12g_World";
                case RaiderRole.Marksman: return "Weapons/World/WP_DmrSks_World";
                case RaiderRole.Leader: return "Weapons/World/WP_Carbine556_World";
                default: return "Weapons/World/WP_Smg9mm_World";
            }
        }

        private void AttachRoleWeaponModel(RaiderRole role, bool isFirearm)
        {
            string resPath = ResolveWeaponResourcePath(role, isFirearm);
            string weaponId = ResolveWeaponIdForRole(role, isFirearm ? RaiderCombatStyle.FirearmLoud : RaiderCombatStyle.MeleeStealth);
            GameObject activeModel = isFirearm
                ? (_firearmVisualModel != null ? _firearmVisualModel : _meleeVisualModel)
                : (_meleeVisualModel != null ? _meleeVisualModel : _firearmVisualModel);
            Animator activeAnim = isFirearm
                ? (_firearmAnimator != null ? _firearmAnimator : _meleeAnimator)
                : (_meleeAnimator != null ? _meleeAnimator : _firearmAnimator);

            Transform handAnchor = null;
            if (activeModel != null)
            {
                handAnchor = FindNamedDescendant(activeModel.transform, "Anchor_Hand_R");
            }

            Transform rightHandBone = (activeAnim != null && activeAnim.isHuman)
                ? activeAnim.GetBoneTransform(HumanBodyBones.RightHand)
                : null;

            Transform mountParent = handAnchor != null ? handAnchor : rightHandBone;
            if (mountParent == null && activeModel != null)
            {
                mountParent = activeModel.transform;
            }

            bool usePistolHandPose = isFirearm &&
                (role == RaiderRole.Scout ||
                 (activeAnim != null &&
                  activeAnim.runtimeAnimatorController != null &&
                  activeAnim.runtimeAnimatorController.name.IndexOf("Firearm", StringComparison.OrdinalIgnoreCase) >= 0));

            if (_baseFirearmMuzzleAnchor == null && activeModel != null)
            {
                _baseFirearmMuzzleAnchor = FindNamedDescendant(activeModel.transform, "MuzzleAnchor")
                    ?? FindNamedDescendant(activeModel.transform, "Anchor_Hand_R");
            }

            if (_activeRoleWeaponInstance != null &&
                string.Equals(_attachedWeaponResourcePath, resPath, StringComparison.Ordinal) &&
                (mountParent == null || _activeRoleWeaponInstance.transform.IsChildOf(mountParent)))
            {
                ApplyRoleWeaponHandPose(weaponId, _activeRoleWeaponInstance.transform, rightHandBone, handAnchor, isFirearm, usePistolHandPose);
                RebindWeaponAnchorsFromInstance(_activeRoleWeaponInstance.transform, isFirearm, activeModel);
                return;
            }

            if (_activeRoleWeaponInstance != null)
            {
                Destroy(_activeRoleWeaponInstance);
                _activeRoleWeaponInstance = null;
                _attachedWeaponResourcePath = string.Empty;
                _activeWeaponLeftGripAnchor = null;
                if (_baseFirearmMuzzleAnchor != null)
                {
                    _firearmMuzzleAnchor = _baseFirearmMuzzleAnchor;
                }
            }

            if (mountParent == null)
            {
                return;
            }

            GameObject weaponPrefab = Resources.Load<GameObject>(resPath);
            if (weaponPrefab == null)
            {
                return;
            }

            GameObject inst = Instantiate(weaponPrefab, mountParent, false);
            inst.name = $"RoleWeapon_{role}";
            ApplyRoleWeaponHandPose(weaponId, inst.transform, rightHandBone, handAnchor, isFirearm, usePistolHandPose);

            Collider[] weaponCols = inst.GetComponentsInChildren<Collider>(includeInactive: true);
            for (int i = 0; i < weaponCols.Length; i++)
            {
                if (weaponCols[i] != null)
                {
                    Destroy(weaponCols[i]);
                }
            }

            Renderer[] weaponRenderers = inst.GetComponentsInChildren<Renderer>(includeInactive: true);
            for (int i = 0; i < weaponRenderers.Length; i++)
            {
                if (weaponRenderers[i] != null)
                {
                    weaponRenderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
            }

            ZseRenderingLayers.ApplyRendererLayerMask(weaponRenderers, ZseRenderingLayers.CharacterMask);
            _activeRoleWeaponInstance = inst;
            _attachedWeaponResourcePath = resPath;
            RebindWeaponAnchorsFromInstance(inst.transform, isFirearm, activeModel);
        }

        private void RebindWeaponAnchorsFromInstance(Transform weaponRoot, bool isFirearm, GameObject activeModel)
        {
            if (isFirearm)
            {
                Transform weaponMuzzle = weaponRoot != null
                    ? (FindNamedDescendant(weaponRoot, "Anchor_Muzzle") ?? FindNamedDescendant(weaponRoot, "MuzzleAnchor"))
                    : null;
                if (weaponMuzzle != null)
                {
                    _firearmMuzzleAnchor = weaponMuzzle;
                }
                else if (_baseFirearmMuzzleAnchor != null)
                {
                    _firearmMuzzleAnchor = _baseFirearmMuzzleAnchor;
                }
                else if (activeModel != null)
                {
                    _firearmMuzzleAnchor = FindNamedDescendant(activeModel.transform, "MuzzleAnchor")
                        ?? FindNamedDescendant(activeModel.transform, "Anchor_Hand_R");
                }

                _activeWeaponLeftGripAnchor = weaponRoot != null
                    ? FindNamedDescendant(weaponRoot, "Anchor_Grip_L")
                    : null;
            }
            else
            {
                _activeWeaponLeftGripAnchor = null;
                if (_baseFirearmMuzzleAnchor != null)
                {
                    _firearmMuzzleAnchor = _baseFirearmMuzzleAnchor;
                }
            }
        }

        private void ApplyRoleColorTint(RaiderRole role)
        {
            if (_visualRenderers == null || _visualRenderers.Length == 0)
            {
                return;
            }

            // Subtle deterministic weather/instance nuance around pure white (0.94..1.05)
            // so the Cycles-baked role PBR textures remain crisp and authentic with 0 VRAM cost.
            uint rng = DeterministicRng.MixSeed(_raiderId, 0x54494E54u);
            float baseVal = 0.94f + (((DeterministicRng.NextUInt(ref rng) & 0xFFFFu) / 65535f) * 0.11f);
            float shift = ((((DeterministicRng.NextUInt(ref rng) & 0xFFFFu) / 65535f) - 0.5f) * 0.03f);
            Color tint = new Color(
                Mathf.Clamp(baseVal + shift, 0.94f, 1.05f),
                Mathf.Clamp(baseVal, 0.94f, 1.05f),
                Mathf.Clamp(baseVal - shift, 0.94f, 1.05f),
                1f);

            if (_roleTintBlock == null)
            {
                _roleTintBlock = new MaterialPropertyBlock();
            }

            for (int i = 0; i < _visualRenderers.Length; i++)
            {
                Renderer r = _visualRenderers[i];
                if (r == null) continue;
                if (r.name.StartsWith("Attach_", StringComparison.OrdinalIgnoreCase)) continue;
                if (_activeRoleWeaponInstance != null && r.transform.IsChildOf(_activeRoleWeaponInstance.transform)) continue;
                if (_flashlightRig != null && r.transform.IsChildOf(_flashlightRig)) continue;

                Material[] sharedMats = r.sharedMaterials;
                if (sharedMats == null || sharedMats.Length == 0) continue;
                for (int m = 0; m < sharedMats.Length; m++)
                {
                    Material mat = sharedMats[m];
                    if (mat == null) continue;
                    string mn = mat.name;
                    if (mn.IndexOf("Skin", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        mn.IndexOf("Head", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        mn.IndexOf("Hair", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        mn.IndexOf("Lens", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        mn.IndexOf("Eye", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        mn.IndexOf("Weapon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        mn.IndexOf("Gun", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        mn.IndexOf("Lamp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        mn.IndexOf("Emissive", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        mn.IndexOf("Visor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        mn.IndexOf("QuarantineAmber", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        continue;
                    }

                    r.GetPropertyBlock(_roleTintBlock, m);
                    _roleTintBlock.SetColor("_BaseColor", tint);
                    r.SetPropertyBlock(_roleTintBlock, m);
                }
            }
        }

        private Transform ResolveFlashlightParentAnchor()
        {
            bool isFirearm = ActiveStyle == RaiderCombatStyle.FirearmLoud;
            GameObject activeModel = isFirearm
                ? (_firearmVisualModel != null ? _firearmVisualModel : _meleeVisualModel)
                : (_meleeVisualModel != null ? _meleeVisualModel : _firearmVisualModel);

            if (activeModel != null)
            {
                Transform anchor = FindNamedDescendant(activeModel.transform, "Anchor_Flashlight");
                if (anchor != null)
                {
                    return anchor;
                }
            }

            if (activeModel == null && _visualRoot != null)
            {
                return FindNamedDescendant(_visualRoot, "Anchor_Flashlight");
            }

            return null;
        }

        private void ReattachFlashlightRigToActiveAnchor()
        {
            if (_flashlightRig == null)
            {
                return;
            }

            Transform anchor = ResolveFlashlightParentAnchor();
            if (anchor != null)
            {
                if (_flashlightRig.parent != anchor)
                {
                    _flashlightRig.SetParent(anchor, worldPositionStays: false);
                }

                _flashlightRig.localPosition = Vector3.zero;
                _flashlightRig.localRotation = Quaternion.identity;
                _flashlightRig.localScale = Vector3.one;
                return;
            }

            if (_flashlightRig.parent != transform)
            {
                _flashlightRig.SetParent(transform, worldPositionStays: false);
            }

            _flashlightRig.localPosition = new Vector3(0.18f, 1.32f, 0.36f);
            _flashlightRig.localRotation = Quaternion.identity;
            _flashlightRig.localScale = Vector3.one;

            if (!_warnedMissingFlashlightAnchor)
            {
                _warnedMissingFlashlightAnchor = true;
                Debug.LogWarning($"[RaiderEnemyController] Missing 'Anchor_Flashlight' on '{name}' (role={ActiveRole}); falling back to chest offset.");
            }
        }

        private void EnsureFlashlightRig()
        {
            if (_flashlightRig != null)
            {
                if (_flashlightRig.parent == null)
                {
                    ReattachFlashlightRigToActiveAnchor();
                }

                return;
            }

            var rigGo = new GameObject("RaiderFlashlightRig");
            _flashlightRig = rigGo.transform;
            ReattachFlashlightRigToActiveAnchor();

            var spotGo = new GameObject("RaiderFlashlightSpot");
            spotGo.transform.SetParent(_flashlightRig, false);
            spotGo.transform.localPosition = Vector3.zero;
            spotGo.transform.localRotation = Quaternion.identity;
            _flashlightSpotLight = spotGo.AddComponent<Light>();
            _flashlightSpotLight.type = LightType.Spot;
            _flashlightSpotLight.shadows = LightShadows.None;
            _flashlightSpotLight.color = new Color(1.0f, 0.902f, 0.722f, 1f); // #FFE6B8
            _flashlightSpotLight.range = 22.0f;
            _flashlightSpotLight.spotAngle = 42.0f;
            _flashlightSpotLight.intensity = 18.0f;
            _flashlightSpotLight.enabled = false;
            ZseRenderingLayers.ConfigureLightRenderingLayers(_flashlightSpotLight, ZseRenderingLayers.FlashlightLightMask);

            Material sharedConeMat = Resources.Load<Material>("VFX/Mat_Raider_FlashlightCone");
            if (sharedConeMat != null)
            {
                _flashlightConeMat = sharedConeMat;
                _ownsFlashlightConeMat = false;
            }
            else
            {
                Shader coneShader = Shader.Find("ZSE/FlashlightCone");
                if (coneShader != null)
                {
                    _flashlightConeMat = new Material(coneShader);
                    _ownsFlashlightConeMat = true;
                }
                else
                {
                    Shader fallbackShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
                    if (fallbackShader != null)
                    {
                        _flashlightConeMat = new Material(fallbackShader);
                        _flashlightConeMat.SetColor("_BaseColor", new Color(1.0f, 0.92f, 0.76f, 1.0f));
                        if (_flashlightConeMat.HasProperty("_Surface")) _flashlightConeMat.SetFloat("_Surface", 1f);
                        if (_flashlightConeMat.HasProperty("_Blend")) _flashlightConeMat.SetFloat("_Blend", 2f);
                        if (_flashlightConeMat.HasProperty("_SrcBlend")) _flashlightConeMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                        if (_flashlightConeMat.HasProperty("_DstBlend")) _flashlightConeMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
                        if (_flashlightConeMat.HasProperty("_ZWrite")) _flashlightConeMat.SetInt("_ZWrite", 0);
                        if (_flashlightConeMat.HasProperty("_Cull")) _flashlightConeMat.SetInt("_Cull", 0);
                        _flashlightConeMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        _flashlightConeMat.DisableKeyword("_ALPHATEST_ON");
                        _flashlightConeMat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                        _flashlightConeMat.renderQueue = 3000;
                        _ownsFlashlightConeMat = true;
                    }
                }
            }

            if (_flashlightConeMat != null)
            {
                _flashlightConeMesh = BuildFlashlightConeMesh(length: 6.2f, startRadius: 0.014f, endRadius: 0.85f, segments: 28, rings: 8);

                _flashlightConeGo = new GameObject("RaiderFlashlightCone");
                _flashlightConeGo.transform.SetParent(_flashlightRig, false);
                _flashlightConeGo.transform.localPosition = Vector3.zero;
                _flashlightConeGo.transform.localRotation = Quaternion.identity;
                MeshFilter mf = _flashlightConeGo.AddComponent<MeshFilter>();
                mf.sharedMesh = _flashlightConeMesh;
                MeshRenderer mr = _flashlightConeGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _flashlightConeMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                ZseRenderingLayers.ApplyRendererLayerMask(_flashlightConeGo.transform, ZseRenderingLayers.CharacterMask);
                _flashlightConeGo.SetActive(false);
            }
        }

        public static Mesh BuildFlashlightConeMesh(float length, float startRadius, float endRadius, int segments, int rings)
        {
            var mesh = new Mesh { name = "RaiderFlashlightConeMesh" };
            int ringVerts = segments + 1;
            int totalRings = rings + 1;
            var verts = new Vector3[totalRings * ringVerts];
            var normals = new Vector3[totalRings * ringVerts];
            var uvs = new Vector2[totalRings * ringVerts];
            var colors = new Color[totalRings * ringVerts];
            var tris = new int[rings * segments * 6];

            // Cone wall slope outward normal components for smooth Fresnel edge falloff.
            float dr = endRadius - startRadius;
            float invSlopeLen = 1f / Mathf.Sqrt((length * length) + (dr * dr));
            float nRad = length * invSlopeLen;
            float nZ = -dr * invSlopeLen;

            for (int r = 0; r <= rings; r++)
            {
                float t = (float)r / rings;
                float z = t * length;
                float radius = Mathf.Lerp(startRadius, endRadius, t);
                // Vertex color alpha used only if the fallback Particles/Unlit shader is active;
                // ZSE/FlashlightCone drives smooth near/far + Fresnel fading analytically from UV & normals.
                float inv = 1f - t;
                float alpha = r == rings ? 0.0f : (0.10f * inv * inv);

                Color c = new Color(1.0f, 0.92f, 0.76f, alpha);
                for (int s = 0; s <= segments; s++)
                {
                    float u = (float)s / segments;
                    float ang = u * Mathf.PI * 2f;
                    float cx = Mathf.Cos(ang);
                    float sy = Mathf.Sin(ang);
                    int idx = (r * ringVerts) + s;
                    verts[idx] = new Vector3(cx * radius, sy * radius, z);
                    normals[idx] = new Vector3(cx * nRad, sy * nRad, nZ).normalized;
                    uvs[idx] = new Vector2(u, t);
                    colors[idx] = c;
                }
            }

            int ti = 0;
            for (int r = 0; r < rings; r++)
            {
                int row0 = r * ringVerts;
                int row1 = (r + 1) * ringVerts;
                for (int s = 0; s < segments; s++)
                {
                    int a = row0 + s;
                    int b = row0 + s + 1;
                    int c = row1 + s;
                    int d = row1 + s + 1;
                    tris[ti++] = a;
                    tris[ti++] = c;
                    tris[ti++] = b;
                    tris[ti++] = b;
                    tris[ti++] = c;
                    tris[ti++] = d;
                }
            }

            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.colors = colors;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        private void UpdateFlashlightLightToggle()
        {
            bool alive = IsAlive;
            bool lit = IsFlashlightLit && alive;
            if (_flashlightConeGo != null && _flashlightConeGo.activeSelf != lit)
            {
                _flashlightConeGo.SetActive(lit);
            }

            if (_flashlightSpotLight != null)
            {
                bool enableSpot = lit && HasActiveSpotLight;
                if (_flashlightSpotLight.enabled != enableSpot)
                {
                    _flashlightSpotLight.enabled = enableSpot;
                }
            }

            _lastAppliedFlashlightLit = lit;
        }

        private void UpdateFlashlightVisuals(float dt, RaiderTickDecision decision)
        {
            EnsureFlashlightRig();
            if (_lastAppliedFlashlightLit != (IsFlashlightLit && IsAlive) ||
                (_flashlightSpotLight != null && _flashlightSpotLight.enabled != (IsFlashlightLit && IsAlive && HasActiveSpotLight)))
            {
                UpdateFlashlightLightToggle();
            }

            if (!IsFlashlightLit || !IsAlive || _flashlightRig == null)
            {
                return;
            }

            bool engaging = IsAuthority
                ? (decision.State == RaiderAiState.Engage || decision.State == RaiderAiState.HoldDistance)
                : _clientReplicatedAiming;

            Quaternion desiredLocalRot;
            if (engaging && decision.HasFacingTarget)
            {
                Vector3 target = new Vector3(decision.FacingTargetPosition.X, decision.FacingTargetPosition.Y + 1.15f, decision.FacingTargetPosition.Z);
                Vector3 worldDir = target - _flashlightRig.position;
                if (worldDir.sqrMagnitude > 0.05f)
                {
                    Transform parentTf = _flashlightRig.parent != null ? _flashlightRig.parent : transform;
                    Quaternion worldRot = Quaternion.LookRotation(worldDir.normalized, Vector3.up);
                    Quaternion rawLocal = Quaternion.Inverse(parentTf.rotation) * worldRot;
                    Vector3 eul = rawLocal.eulerAngles;
                    float yaw = Mathf.Clamp(Mathf.DeltaAngle(0f, eul.y), -28f, 28f);
                    float pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, eul.x), -18f, 18f);
                    desiredLocalRot = Quaternion.Euler(pitch, yaw, 0f);
                }
                else
                {
                    desiredLocalRot = Quaternion.identity;
                }
            }
            else if (engaging)
            {
                desiredLocalRot = Quaternion.identity;
            }
            else
            {
                // Bounded subtle sweep relative to Anchor_Flashlight forward (+Z) so the cone never clips back into the torso.
                float sweepYaw = Mathf.Sin((Time.time * 1.4f) + _raiderId) * 14.0f;
                float sweepPitch = Mathf.Sin((Time.time * 0.9f) + (_raiderId * 0.5f)) * 6.0f;
                desiredLocalRot = Quaternion.Euler(sweepPitch, sweepYaw, 0f);
            }

            float blend = dt > 0f ? (1f - Mathf.Exp(-8f * dt)) : 1f;
            _flashlightRig.localRotation = Quaternion.Slerp(_flashlightRig.localRotation, desiredLocalRot, blend);
        }

        private void ApplyStyleModelVisibility(bool isFirearm)
        {
            bool hasDistinctModels = _firearmVisualModel != null && _meleeVisualModel != null && _firearmVisualModel != _meleeVisualModel;
            if (hasDistinctModels)
            {
                _firearmVisualModel.SetActive(isFirearm);
                _meleeVisualModel.SetActive(!isFirearm);
            }
            else
            {
                GameObject singleModel = _firearmVisualModel != null ? _firearmVisualModel : _meleeVisualModel;
                if (singleModel != null && !singleModel.activeSelf)
                {
                    singleModel.SetActive(true);
                }

                Animator singleAnim = _firearmAnimator != null ? _firearmAnimator : _meleeAnimator;
                RuntimeAnimatorController desiredAc = isFirearm ? _firearmController : _meleeController;
                if (singleAnim != null && desiredAc != null && singleAnim.runtimeAnimatorController != desiredAc)
                {
                    singleAnim.runtimeAnimatorController = desiredAc;
                    if (singleAnim.gameObject.activeInHierarchy)
                    {
                        singleAnim.Rebind();
                        singleAnim.Update(0f);
                    }
                }
            }

            if (_visualRoot != null)
            {
                _visualRenderers = _visualRoot.GetComponentsInChildren<Renderer>(includeInactive: true);
            }

            ReattachFlashlightRigToActiveAnchor();
            CacheOptionalAnimatorParametersAndReloadClip(ActiveAnimator);
            EnsureAnimatorIkRelay(ActiveAnimator);
            EnsureFacialExpressionController();
        }

        private void EnsureActiveAnimatorOptionalParamsCached()
        {
            Animator anim = ActiveAnimator;
            RuntimeAnimatorController ctrl = anim != null ? anim.runtimeAnimatorController : null;
            bool activeNow = anim != null && anim.enabled && anim.gameObject.activeInHierarchy;
            if (_cachedParamsAnimator != anim || _cachedParamsController != ctrl || (activeNow && !_paramsCacheValidWhenActive))
            {
                CacheOptionalAnimatorParametersAndReloadClip(anim);
            }
        }

        private void CacheOptionalAnimatorParametersAndReloadClip(Animator anim)
        {
            _hasParamIsReloading = false;
            _hasParamReload = false;
            _hasParamReloadSpeed = false;
            _cachedReloadClipDurationSeconds = 2.4f;
            _hasMeasuredReloadClipDuration = false;
            _cachedParamsAnimator = anim;
            _cachedParamsController = anim != null ? anim.runtimeAnimatorController : null;
            _paramsCacheValidWhenActive = false;

            if (anim == null || _cachedParamsController == null)
            {
                return;
            }

            AnimationClip[] clips = _cachedParamsController.animationClips;
            if (clips != null)
            {
                float fallbackMatchLength = 0f;
                for (int i = 0; i < clips.Length; i++)
                {
                    AnimationClip clip = clips[i];
                    if (clip == null || clip.length <= 0.1f)
                    {
                        continue;
                    }

                    if (string.Equals(clip.name, "Raider_Reload", StringComparison.OrdinalIgnoreCase))
                    {
                        _cachedReloadClipDurationSeconds = clip.length;
                        _hasMeasuredReloadClipDuration = true;
                        fallbackMatchLength = 0f;
                        break;
                    }

                    if (fallbackMatchLength <= 0f &&
                        clip.name.IndexOf("Reload", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        fallbackMatchLength = clip.length;
                    }
                }

                if (fallbackMatchLength > 0.1f)
                {
                    _cachedReloadClipDurationSeconds = fallbackMatchLength;
                    _hasMeasuredReloadClipDuration = true;
                }
            }

#if UNITY_EDITOR
            if (!_hasMeasuredReloadClipDuration &&
                _cachedParamsController is UnityEditor.Animations.AnimatorController editorCtrl &&
                editorCtrl.layers != null &&
                editorCtrl.layers.Length > 1 &&
                editorCtrl.layers[1].stateMachine != null)
            {
                UnityEditor.Animations.ChildAnimatorState[] upperStates = editorCtrl.layers[1].stateMachine.states;
                for (int i = 0; i < upperStates.Length; i++)
                {
                    UnityEditor.Animations.AnimatorState st = upperStates[i].state;
                    if (st != null &&
                        string.Equals(st.name, "Reload", StringComparison.OrdinalIgnoreCase) &&
                        st.motion is AnimationClip reloadMotion &&
                        reloadMotion.length > 0.1f)
                    {
                        _cachedReloadClipDurationSeconds = reloadMotion.length;
                        _hasMeasuredReloadClipDuration = true;
                        break;
                    }
                }
            }
#endif

            if (!anim.enabled || !anim.gameObject.activeInHierarchy)
            {
                return;
            }

            _paramsCacheValidWhenActive = true;
            AnimatorControllerParameter[] parameters = anim.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                int hash = parameters[i].nameHash;
                if (hash == _hashIsReloading) _hasParamIsReloading = true;
                else if (hash == _hashReload) _hasParamReload = true;
                else if (hash == _hashReloadSpeed) _hasParamReloadSpeed = true;
            }
        }

        private void TryRefreshActiveReloadClipLength(Animator anim)
        {
            if (_hasMeasuredReloadClipDuration || anim == null || !anim.isActiveAndEnabled || anim.layerCount <= 1)
            {
                return;
            }

            AnimatorStateInfo st = anim.GetCurrentAnimatorStateInfo(1);
            if (st.shortNameHash != _hashStateReload)
            {
                return;
            }

            _reloadClipInfoScratch.Clear();
            anim.GetCurrentAnimatorClipInfo(1, _reloadClipInfoScratch);
            for (int i = 0; i < _reloadClipInfoScratch.Count; i++)
            {
                AnimationClip clip = _reloadClipInfoScratch[i].clip;
                if (clip != null && clip.length > 0.1f)
                {
                    _cachedReloadClipDurationSeconds = clip.length;
                    _hasMeasuredReloadClipDuration = true;
                    break;
                }
            }
        }

        private float ResolveReloadDurationSeconds()
        {
            if (IsAuthority && _state != null && _state.Config != null && _state.Config.ReloadDurationSeconds > 0f)
            {
                return _state.Config.ReloadDurationSeconds;
            }

            if (_enemiesConfig != null)
            {
                RaiderStyleConfig cfg = _enemiesConfig.GetRaiderByRole(ActiveRole);
                if (cfg != null && cfg.ReloadDurationSeconds > 0f)
                {
                    return cfg.ReloadDurationSeconds;
                }
            }

            return 2.4f;
        }

        private float TriggerReloadAnimation()
        {
            float reloadDuration = ResolveReloadDurationSeconds();
            EnsureActiveAnimatorOptionalParamsCached();
            if (HasActiveAnimator)
            {
                float speed = Mathf.Clamp(_cachedReloadClipDurationSeconds / Mathf.Max(0.5f, reloadDuration), 0.35f, 2.5f);
                if (_hasParamReloadSpeed)
                {
                    ActiveAnimator.SetFloat(_hashReloadSpeed, speed);
                }

                if (_hasParamIsReloading)
                {
                    ActiveAnimator.SetBool(_hashIsReloading, true);
                }

                if (_hasParamReload)
                {
                    ActiveAnimator.SetTrigger(_hashReload);
                }
            }

            return reloadDuration;
        }

        private void EnsureFacialExpressionController()
        {
            if (_facialController == null)
            {
                _facialController = GetComponent<CharacterFacialExpressionController>();
                if (_facialController == null)
                {
                    _facialController = gameObject.AddComponent<CharacterFacialExpressionController>();
                }
            }

            Transform targetVisualRoot = _visualRoot != null ? _visualRoot : transform;
            Animator activeAnim = ActiveAnimator;
            if (_boundFacialVisualRoot != targetVisualRoot ||
                _boundFacialAnimator != activeAnim ||
                _boundFacialSeed != _raiderId)
            {
                _boundFacialVisualRoot = targetVisualRoot;
                _boundFacialAnimator = activeAnim;
                _boundFacialSeed = _raiderId;
                _facialController.Configure(FacialExpressionRole.Raider, targetVisualRoot, activeAnim, _raiderId);
            }
        }

        private void UpdateFacialExpressions()
        {
            if (_facialController == null)
            {
                return;
            }

            bool isDead = !IsAlive;
            bool isCombatAngry = !isDead && (IsAimingOrEngaging || IsReloading || _clientReplicatedAiming || _clientReloadRemaining > 0f);
            _facialController.SetCombatState(false, false, false, false, isCombatAngry, isDead);
        }

        private static Transform FindNamedDescendant(Transform root, string targetName)
        {
            if (root == null || string.IsNullOrEmpty(targetName))
            {
                return null;
            }

            Transform[] all = root.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < all.Length; i++)
            {
                if (string.Equals(all[i].name, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return all[i];
                }
            }

            return null;
        }

        private void OnDestroy()
        {
            ZseProceduralAudio audio = _cachedAudio != null ? _cachedAudio : (_coordinator != null ? _coordinator.ProceduralAudio : null);
            audio?.NotifyEntityRemoved(_raiderId);

            _tracerPresenter.Dispose();

            if (_runtimeBagMat != null) { Destroy(_runtimeBagMat); _runtimeBagMat = null; }
            if (_runtimeBagStrapMat != null) { Destroy(_runtimeBagStrapMat); _runtimeBagStrapMat = null; }
            if (_runtimeBagAccentMat != null) { Destroy(_runtimeBagAccentMat); _runtimeBagAccentMat = null; }
            if (_ownsFlashlightConeMat && _flashlightConeMat != null) { Destroy(_flashlightConeMat); }
            _flashlightConeMat = null;
            _ownsFlashlightConeMat = false;
            if (_flashlightConeMesh != null) { Destroy(_flashlightConeMesh); _flashlightConeMesh = null; }
        }
    }
}
