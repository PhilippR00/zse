using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Host-authoritative Unity NavMesh zombie bridge wrapping pure-C# <see cref="EnemyAgentState"/>.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class ZombieEnemyController : MonoBehaviour, IDamageableTarget
    {
        [SerializeField] private int _enemyId = 1;
        [SerializeField] private EnemyArchetype _archetype = EnemyArchetype.Walker;
        [SerializeField] private TextAsset _enemiesConfigJson;
        [SerializeField] private Transform _visualRoot;
        [SerializeField] private Animator _animator;
        [SerializeField] private float _eyeHeight = 1.45f;

        private NavMeshAgent _agent;
        private Collider[] _colliders;
        private CapsuleCollider _bodyCollider;
        private float _baseTorsoCapsuleHeight;
        private float _baseTorsoCapsuleRadius;
        private SphereCollider _headHitboxCollider;
        private RaidGameCoordinator _coordinator;
        private PlayerCombatBridge _playerCombat;
        private EnemyAgentState _state;
        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;
        private Vector3 _initialVisualScale = Vector3.one;
        private Vector3 _initialVisualLocalPos = Vector3.zero;
        private bool _hasCapturedInitialVisualTransform;
        private Renderer[] _visualRenderers;
        private Transform _cachedHeadBone;
        private Transform _cachedNeckBone;
        private Vector3 _knockbackVelocity;
        private float _knockbackRemaining;
        private float _flinchRemaining;
        private float _flinchPitchDegrees;
        private float _flinchRollDegrees;
        private float _animPhase;
        private int _hashSpeed;
        private int _hashMoveAnimSpeed;
        private int _hashCycleOffset;
        private int _hashMirrorGait;
        private int _hashIsChasing;
        private int _hashAttack;
        private int _hashHit;
        private int _hashIsDead;
        private int _hashIsScreaming;
        private int _hashScream;
        private int _hashIsCharging;
        private bool _hasParamIsScreaming;
        private bool _hasParamScream;
        private bool _hasParamIsCharging;
        private bool _hasDedicatedCrawlClip;
        private bool _hasDedicatedScreamClip;
        private RuntimeAnimatorController _cachedParamsController;
        private bool _paramsCacheValidWhenActive;
        private CharacterFacialExpressionController _facialController;
        private FacialExpressionRole _boundFacialRole = (FacialExpressionRole)(-1);
        private Transform _boundFacialVisualRoot;
        private Animator _boundFacialAnimator;
        private int _boundFacialSeed = int.MinValue;
        private float _attackFacialPulseTimer;
        private float _hostScreamHoldTimer;
        private float _replicaScreamPulseTimer;
        private float _replicaRoarPulseTimer;
        private bool _isScreamingAnimActive;
        private bool _isChargingAnimActive;
        private float _cycleOffset;
        private bool _mirrorGait;
        private float _cadenceScale = 1f;
        private float _smoothedSpeed;
        private float _currentMoveAnimSpeed = 1f;
        private float _gaitCyclePhase;
        private float _staggerRemaining;
        private float _previousYawDegrees;
        private float _smoothedBankDegrees;
        private bool _hasLookAtTarget;
        private Vector3 _lookAtTargetPos;
        private Vector3 _smoothedLookAtPos;
        private float _lookAtWeight;
        private float _smoothedPelvisOffset;
        private Camera _cachedMainCamera;
        private ZombieAnimatorIkRelay _ikRelay;
        private readonly RaycastHit[] _ikFootHitsBuffer = new RaycastHit[4];
        private readonly RaycastHit[] _losHitsBuffer = new RaycastHit[48];
        private readonly Collider[] _clearanceOverlapBuffer = new Collider[16];
        private readonly RaycastHit[] _clearanceRayBuffer = new RaycastHit[16];
        private CharacterBoneHitboxRig _boneHitboxRig;
        private const float ZombieObstacleRelocationSearchRadiusMeters = 10.0f;
        private float _nextNavMeshRebindTime;
        private const float NavMeshRebindRadiusMeters = 4.0f;
        private const float NavMeshRebindCooldownSeconds = 1.0f;
        private float _nextSurfaceWatchdogTime;
        private bool _needsInitialSurfaceGround = true;
        private const float SurfaceWatchdogIntervalSeconds = 0.5f;
        private const float MinSunkenSurfaceOffsetMeters = 0.08f;
        private const float SunkenSurfaceResetThresholdMeters = 0.04f;
        private const float MaxSurfaceBaseOffsetMeters = 1.35f;
        private bool _isDeadCorpseSettling;
        private float _deadCorpseElapsed;
        private Animator _cullingTrackedAnimator;
        private AnimatorCullingMode _initialAnimatorCullingMode = AnimatorCullingMode.CullUpdateTransforms;
        private const float DeadCorpseFallDuration = CorpseGroundingRules.DefaultFallDurationSeconds;
        private byte _animEventSeq;
        private byte _lastAnimEventKind;
        private byte _lastAppliedClientEventSeq;
        private bool _hasClientReplicaState;
        private Vector3 _clientTargetPos;
        private float _clientTargetYaw;
        private float _clientReplicatedSpeed;
        private bool _clientReplicatedChasing;
        private bool _clientReplicatedDead;
        private bool _isClientReplicaOnly;
        private const float DefaultHitKnockbackMeters = 0.22f;
        private const float KnockbackDuration = 0.14f;
        private const float FlinchDuration = 0.16f;
        private const float MaxKnockbackImpulseMeters = 1.80f;
        private const float WalkerStaggerDuration = 0.25f;
        private const float RunnerStaggerDuration = 0.15f;
        private const float StaggerSpeedMultiplier = 0.35f;
        private const float LookAtIkMaxDistanceSq = 24f * 24f;
        private const float FootIkMaxDistanceSq = 22f * 22f;
        private LivingWorldConfig _livingWorldConfig;
        private RoamBehaviorConfig _configuredRoamConfig;
        private bool _hasConfiguredRoamConfig;
        private bool _isPooledOutdoorRoamer;
        private int _wanderingPackIndex = -1;
        private int _wanderingMemberSlot = -1;
        private float _lastAlertedAtTime = -1f;
        private const float AlertedDespawnGraceSeconds = 10.0f;
        private EnemyAiLodTier _currentAiLodTier = EnemyAiLodTier.Near;
        private float _lodTickAccumulator;
        private bool _hasSnappedRoamWaypoint;
        private Vector3 _lastRawRoamWaypoint;
        private Vector3 _lastSnappedRoamWaypoint;
        private bool _hasResolvedNavDest;
        private Vector3 _lastRawNavDest;
        private Vector3 _lastSnappedNavDest;
        private const float RoamNavMeshSnapRadiusMeters = 6.0f;
        private const float RoamWaypointDiffThresholdSq = 0.25f;
        private const float DefaultHerdingRadiusMeters = 16.0f;
        private readonly List<AiTargetCandidate> _hostileTargetsBuffer = new List<AiTargetCandidate>(12);
        private readonly List<RaiderEnemyController> _candidateRaidersBuffer = new List<RaiderEnemyController>(12);
        private readonly List<RaidGameCoordinator.SquadCombatTarget> _squadTargetsBuffer = new List<RaidGameCoordinator.SquadCombatTarget>(4);
        private EnemiesConfig _enemiesConfig;
        private ZombieVisualVariationPresenter _variationPresenter;
        private ZombieSpawnContext _spawnContext = ZombieSpawnContext.OutdoorStreet;
        private bool _hasExplicitVisualProfile;
        private EnemySpecialPhase _lastSpecialPhase = EnemySpecialPhase.None;
        private bool _isFrenziedVisual;
        private ZseProceduralAudio _cachedAudio;
        private ZseCombatAndWorldVfx _cachedVfx;
        private readonly GroundSurfaceProbe _surfaceProbe = new GroundSurfaceProbe();
        private float _audioGaitPhase;
        private int _lastAudioFootIndex = -1;
        private int _riotGearStepCounter;
        private float _pendingBodyFallTimer = -1f;
        private EnemyAiState _lastAudioAiState = EnemyAiState.IdlePatrol;
        private float _ambientVocalAttemptTimer;
        private const float AmbientVocalAttemptIntervalSec = 0.45f;
        private const float ArmorMitigatedKnockbackMultiplier = 0.45f;
        private const float ArmorMitigatedStaggerMultiplier = 0.50f;
        private const float FrenzyAnimSpeedMultiplier = 1.12f;
        private const float BodyFallDelaySeconds = 0.42f;

        public int EnemyId => _enemyId;
        public EnemyArchetype Archetype => _archetype;
        public int VariantIndex { get; private set; }
        public ZombieVisualProfile ActiveVisualProfile { get; private set; }

        public static byte PackZombieArchetypeVariantByte(EnemyArchetype archetype, int variantIndex)
        {
            int archBits = ((int)archetype) & 0x07;
            int clampedVariant = variantIndex < 0 ? 0 : (variantIndex > 3 ? 3 : variantIndex);
            return (byte)(archBits | (clampedVariant << 3));
        }

        public static void UnpackZombieArchetypeVariantByte(byte packed, out EnemyArchetype archetype, out int variantIndex)
        {
            int rawArch = packed & 0x07;
            archetype = rawArch >= 0 && rawArch <= (int)EnemyArchetype.Bruiser
                ? (EnemyArchetype)rawArch
                : EnemyArchetype.Walker;
            variantIndex = (packed >> 3) & 0x03;
        }
        public ZombieAmbientTrait ActiveAmbientTrait => _state != null ? _state.AmbientTrait : ZombieAmbientTrait.Standard;
        public EnemySpecialPhase ActiveSpecialPhase => _state != null ? _state.ActiveSpecialPhase : EnemySpecialPhase.None;
        public bool LastHitWasMitigatedByArmor { get; private set; }
        public ZombieVisualVariationPresenter VariationPresenter => _variationPresenter;
        public bool IsPooledOutdoorRoamer => _isPooledOutdoorRoamer;
        public int WanderingPackIndex => _wanderingPackIndex;
        public int WanderingMemberSlot => _wanderingMemberSlot;
        public EnemyAiLodTier CurrentAiLodTier => _currentAiLodTier;
        public event System.Action<ZombieEnemyController, int, int> WanderingPackMemberDied;
        public Animator CharacterAnimator => _animator;
        public bool HasValidHumanoidAnimator => _animator != null && _animator.avatar != null && _animator.avatar.isValid && _animator.avatar.isHuman;
        public bool HasActiveAnimator => _animator != null && _animator.isActiveAndEnabled && _animator.runtimeAnimatorController != null;
        public byte CurrentAnimEventSeq => _animEventSeq;
        public byte LastAnimEventKind => _lastAnimEventKind;
        public float CurrentMoveSpeed => _agent != null && _agent.enabled ? _agent.velocity.magnitude : 0f;
        public bool IsChasingOrAttacking => _state != null && (_state.State == EnemyAiState.Chase || _state.State == EnemyAiState.Attack);
        public bool IsAlertedOrEngaged =>
            _state != null &&
            (_state.State == EnemyAiState.Chase ||
             _state.State == EnemyAiState.Attack ||
             _state.State == EnemyAiState.InvestigateNoise ||
             (_lastAlertedAtTime >= 0f && (Time.time - _lastAlertedAtTime) < AlertedDespawnGraceSeconds));
        public float CycleOffset => _cycleOffset;
        public bool MirrorGait => _mirrorGait;
        public float CadenceScale => _cadenceScale;
        public float StaggerRemaining => _staggerRemaining;
        public float CurrentMoveAnimSpeed => _currentMoveAnimSpeed;
        public Vector3 LastKnockbackImpulse { get; private set; }
        public float FlinchRemaining => _flinchRemaining;
        public CharacterFacialExpressionController FacialController => _facialController;
        public bool HasDedicatedCrawlClip => _hasDedicatedCrawlClip;
        public bool HasDedicatedScreamClip => _hasDedicatedScreamClip;

        public void ConfigureDynamicEnemyId(int enemyId)
        {
            _enemyId = enemyId;
            _animPhase = _enemyId * 1.37f;
            ComputeDeterministicGaitIdentity();
            ApplyGaitIdentityToAnimator();
            if (_state != null)
            {
                Vector3 pos = transform.position;
                _spawnPosition = pos;
                ZombieAmbientTrait currentTrait = _state.AmbientTrait;
                _state = new EnemyAgentState(_enemyId, _state.Config, new SimVector3(pos.x, pos.y, pos.z));
                _state.ConfigureAmbientTrait(currentTrait);
                if (_hasConfiguredRoamConfig)
                {
                    _state.ConfigureRoaming(_configuredRoamConfig, new SimVector3(pos.x, pos.y, pos.z));
                }
            }
        }

        public void ConfigureArchetypeAndVariation(
            EnemyArchetype archetype,
            int variantSeed,
            ZombieSpawnContext context = ZombieSpawnContext.OutdoorStreet,
            int? overrideVariantIndex = null)
        {
            EnsureVisualReferencesCaptured();
            _archetype = archetype;
            _spawnContext = context;
            _hasExplicitVisualProfile = true;

            if (_enemiesConfig == null)
            {
                _enemiesConfig = JsonConfigLoader.LoadEnemies(_enemiesConfigJson);
            }

            ActiveVisualProfile = ZombieVisualVariantPlanner.BuildProfile(archetype, variantSeed, context, overrideVariantIndex);
            VariantIndex = ActiveVisualProfile.VariantIndex;
            EnemyArchetypeConfig archetypeCfg = _enemiesConfig.Get(archetype);
            Vector3 pos = transform.position;

            _state = new EnemyAgentState(_enemyId, archetypeCfg, new SimVector3(pos.x, pos.y, pos.z));
            _state.ConfigureAmbientTrait(ActiveVisualProfile.AmbientTrait);
            if (_hasConfiguredRoamConfig)
            {
                _state.ConfigureRoaming(_configuredRoamConfig, new SimVector3(pos.x, pos.y, pos.z));
            }

            _lastSpecialPhase = _state.ActiveSpecialPhase;
            _isFrenziedVisual = false;
            ApplyAgentArchetypeStats(archetype, archetypeCfg);
            ApplyVisualProfileAndHitboxes();
        }

        public void ConfigureLivingWorldProfile(
            RoamBehaviorConfig roamConfig,
            LivingWorldConfig livingWorldConfig,
            bool isPooledOutdoorRoamer = false,
            int wanderingPackIndex = -1,
            int wanderingMemberSlot = -1)
        {
            EnsureInitialized();
            _livingWorldConfig = livingWorldConfig;
            _configuredRoamConfig = roamConfig;
            _hasConfiguredRoamConfig = true;
            _isPooledOutdoorRoamer = isPooledOutdoorRoamer;
            _wanderingPackIndex = wanderingPackIndex;
            _wanderingMemberSlot = wanderingMemberSlot;
            _hasSnappedRoamWaypoint = false;
            _lodTickAccumulator = 0f;

            Vector3 pos = transform.position;
            _state.ConfigureRoaming(roamConfig, new SimVector3(pos.x, pos.y, pos.z));
        }

        public void SetHordeMarchTarget(Vector3? worldRallyPoint)
        {
            EnsureInitialized();
            if (worldRallyPoint.HasValue)
            {
                Vector3 pt = worldRallyPoint.Value;
                _state.SetHordeMarchTarget(new SimVector3(pt.x, pt.y, pt.z));
            }
            else
            {
                _state.ClearHordeMarchTarget();
            }
        }

        public void ClearHordeMarchTarget()
        {
            if (_state != null)
            {
                _state.ClearHordeMarchTarget();
            }
        }

        public bool ReceiveHerdingPull(Vector3 threatWorldPosition, float graceSecondsMultiplier = 0.75f)
        {
            if (!IsAuthority || !isActiveAndEnabled || _state == null || _state.IsDead)
            {
                return false;
            }

            bool pulled = _state.ReceiveHerdingPull(
                new SimVector3(threatWorldPosition.x, threatWorldPosition.y, threatWorldPosition.z),
                graceSecondsMultiplier);
            if (pulled)
            {
                _lastAlertedAtTime = Time.time;
                _lodTickAccumulator = 0f;
            }

            return pulled;
        }

        public void RecycleFromPool(
            Vector3 spawnPosition,
            Quaternion spawnRotation,
            int enemyId,
            RoamBehaviorConfig roamConfig,
            LivingWorldConfig livingWorldConfig,
            bool isPooledOutdoorRoamer = true,
            int wanderingPackIndex = -1,
            int wanderingMemberSlot = -1,
            EnemyArchetype? overrideArchetype = null,
            ZombieSpawnContext spawnContext = ZombieSpawnContext.OutdoorStreet,
            int? overrideVariantIndex = null,
            int? overrideVariantSeed = null)
        {
            if (!gameObject.activeSelf)
            {
                gameObject.SetActive(true);
            }

            EnsureInitialized();
            if (_agent != null && _agent.enabled)
            {
                if (_agent.isOnNavMesh)
                {
                    _agent.isStopped = true;
                    _agent.ResetPath();
                }

                _agent.enabled = false;
            }

            _spawnPosition = spawnPosition;
            _spawnRotation = spawnRotation;
            transform.SetPositionAndRotation(spawnPosition, spawnRotation);
            ConfigureDynamicEnemyId(enemyId);
            EnemyArchetype targetArchetype = overrideArchetype ?? _archetype;
            int resolvedVariantSeed = overrideVariantSeed ?? enemyId;
            ConfigureArchetypeAndVariation(targetArchetype, resolvedVariantSeed, spawnContext, overrideVariantIndex);
            ResetForNewRaid();
            ConfigureLivingWorldProfile(roamConfig, livingWorldConfig, isPooledOutdoorRoamer, wanderingPackIndex, wanderingMemberSlot);
            _lodTickAccumulator = 0f;
            _hasSnappedRoamWaypoint = false;
            _lastRawRoamWaypoint = Vector3.zero;
            _lastSnappedRoamWaypoint = Vector3.zero;
            _hasResolvedNavDest = false;
            _lastRawNavDest = Vector3.zero;
            _lastSnappedNavDest = Vector3.zero;
            _currentAiLodTier = EnemyAiLodTier.Near;
        }

        public void DeactivateToPool()
        {
            if (_agent != null)
            {
                if (_agent.enabled && _agent.isOnNavMesh)
                {
                    _agent.isStopped = true;
                    _agent.ResetPath();
                }

                _agent.baseOffset = 0f;
                _agent.enabled = false;
            }

            ClearHordeMarchTarget();
            _hasLookAtTarget = false;
            _lookAtWeight = 0f;
            _lodTickAccumulator = 0f;
            _lastAlertedAtTime = -1f;
            _hasSnappedRoamWaypoint = false;
            _hasResolvedNavDest = false;
            _staggerRemaining = 0f;
            _knockbackRemaining = 0f;
            _knockbackVelocity = Vector3.zero;
            _flinchRemaining = 0f;
            _lastSpecialPhase = EnemySpecialPhase.None;
            _isFrenziedVisual = false;
            _attackFacialPulseTimer = 0f;
            _hostScreamHoldTimer = 0f;
            _replicaScreamPulseTimer = 0f;
            _replicaRoarPulseTimer = 0f;
            _isScreamingAnimActive = false;
            _isChargingAnimActive = false;
            _facialController?.ResetExpressions();
            LastHitWasMitigatedByArmor = false;
            _audioGaitPhase = 0f;
            _lastAudioFootIndex = -1;
            _riotGearStepCounter = 0;
            _pendingBodyFallTimer = -1f;
            _lastAudioAiState = EnemyAiState.IdlePatrol;
            _surfaceProbe.Reset();
            NotifyAudioEntityRemoved();
            _isDeadCorpseSettling = false;
            _deadCorpseElapsed = 0f;
            RestoreAnimatorCullingMode();
            _wanderingPackIndex = -1;
            _wanderingMemberSlot = -1;
            gameObject.SetActive(false);
        }
        public EnemyAgentState State => _state;
        public NavMeshAgent NavAgent => _agent;
        public bool IsClientReplicaOnly => _isClientReplicaOnly;
        public float DeadCorpseElapsed => _deadCorpseElapsed;
        public bool IsDeadCorpseSettling => _isDeadCorpseSettling;
        public bool IsAlive => (!IsAuthority || _isClientReplicaOnly) ? !_clientReplicatedDead : (_state != null && !_state.IsDead);
        public Vector3 WorldPosition => transform.position;
        public Collider HeadCollider => _headHitboxCollider;
        public bool HasDedicatedHeadCollider => _headHitboxCollider != null && _headHitboxCollider.enabled;
        public Vector3 HeadWorldPosition => ComputeHeadHitboxWorldCenter();
        public float HeadHitRadiusMeters => _headHitboxCollider != null
            ? _headHitboxCollider.radius * Mathf.Abs(transform.lossyScale.y)
            : CombatImpactRules.DefaultHeadRadiusMeters;
        public CharacterBoneHitboxRig BoneHitboxRig => _boneHitboxRig;
        public int ObstacleRelocationCount { get; private set; }
        public int SurfaceLiftCorrectionCount { get; private set; }

        public bool IsAuthority
        {
            get
            {
                if (_isClientReplicaOnly)
                {
                    return false;
                }

                NetworkManager nm = NetworkManager.Singleton;
                return nm == null || !nm.IsListening || nm.IsServer;
            }
        }

        /// <summary>
        /// BUG-054: Marks a dynamically spawned client-side zombie visual replica so it disables NavMeshAgent,
        /// skips host AI simulation, and purely interpolates/animates from Host WorldEntitiesSnapshot.
        /// </summary>
        public void ConfigureAsClientReplica(int enemyId, EnemyArchetype archetype, int variantIndex = 0)
        {
            _isClientReplicaOnly = true;
            _archetype = archetype;
            _clientReplicatedDead = false;
            _hasClientReplicaState = false;
            ConfigureDynamicEnemyId(enemyId);
            ConfigureArchetypeAndVariation(archetype, enemyId, ZombieSpawnContext.OutdoorStreet, variantIndex);
            if (_agent != null && _agent.enabled)
            {
                _agent.enabled = false;
            }
        }

        private void OnDestroy()
        {
            _pendingBodyFallTimer = -1f;
            NotifyAudioEntityRemoved();
            _variationPresenter?.Dispose();
            _variationPresenter = null;
        }

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;

            if (_visualRoot != null)
            {
                if (!_hasCapturedInitialVisualTransform)
                {
                    _initialVisualScale = _visualRoot.localScale;
                    _initialVisualLocalPos = _visualRoot.localPosition;
                    _hasCapturedInitialVisualTransform = true;
                }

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
            _hashCycleOffset = Animator.StringToHash("CycleOffset");
            _hashMirrorGait = Animator.StringToHash("MirrorGait");
            _hashIsChasing = Animator.StringToHash("IsChasing");
            _hashAttack = Animator.StringToHash("Attack");
            _hashHit = Animator.StringToHash("Hit");
            _hashIsDead = Animator.StringToHash("IsDead");
            _hashIsScreaming = Animator.StringToHash("IsScreaming");
            _hashScream = Animator.StringToHash("Scream");
            _hashIsCharging = Animator.StringToHash("IsCharging");

            if (_animator == null)
            {
                _animator = _visualRoot != null
                    ? _visualRoot.GetComponentInChildren<Animator>(includeInactive: true)
                    : GetComponentInChildren<Animator>(includeInactive: true);
            }

            if (_animator != null)
            {
                _animator.applyRootMotion = false;
                CaptureAnimatorCullingModeIfNeeded();
                CacheOptionalAnimatorParametersAndClips();
                EnsureAnimatorIkRelay();
                ResolveHeadBone();
            }

            _animPhase = _enemyId * 1.37f;
            _ambientVocalAttemptTimer = ((Mathf.Abs(_enemyId) * 37) % 100) * 0.015f;
            _previousYawDegrees = transform.eulerAngles.y;
            ComputeDeterministicGaitIdentity();
            InitializeState();
            EnsureHitboxesConfigured();
            ApplyGaitIdentityToAnimator();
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
            if (_pendingBodyFallTimer > 0f)
            {
                _pendingBodyFallTimer -= dt;
                if (_pendingBodyFallTimer <= 0f)
                {
                    _pendingBodyFallTimer = -1f;
                    ResolveProceduralAudio()?.PlayWorldBodyFall(_enemyId, transform.position, transform);
                }
            }

            if (_flinchRemaining > 0f)
            {
                _flinchRemaining = Mathf.Max(0f, _flinchRemaining - dt);
            }

            if (_attackFacialPulseTimer > 0f)
            {
                _attackFacialPulseTimer = Mathf.Max(0f, _attackFacialPulseTimer - dt);
            }

            if (_hostScreamHoldTimer > 0f)
            {
                _hostScreamHoldTimer = Mathf.Max(0f, _hostScreamHoldTimer - dt);
            }

            if (!IsAuthority)
            {
                UpdateClientReplicatedPresentation(dt);
                return;
            }

            if (_state == null || _state.IsDead)
            {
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

            if (_coordinator == null || _coordinator.CurrentPhase != GameLoopPhase.InRaid || _playerCombat == null)
            {
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
                {
                    _agent.isStopped = true;
                }

                _hasLookAtTarget = false;
                UpdateAnimatorLocomotion(0f, false, dt);
                UpdateTurnBanking(0f, dt);
                UpdateFacialExpressions();
                return;
            }

            if (_staggerRemaining > 0f)
            {
                _staggerRemaining = Mathf.Max(0f, _staggerRemaining - dt);
            }

            UpdateKnockback(dt);

            Vector3 selfPos = transform.position;
            float minPlayerDistSq = ComputeNearestLivingPlayerDistanceSq(selfPos);
            _currentAiLodTier = AiLodEvaluator.EvaluateTier(minPlayerDistSq, _livingWorldConfig);

            if (_needsInitialSurfaceGround ||
                (Time.time >= _nextSurfaceWatchdogTime && _currentAiLodTier != EnemyAiLodTier.Far))
            {
                _needsInitialSurfaceGround = false;
                _nextSurfaceWatchdogTime = Time.time + SurfaceWatchdogIntervalSeconds;
                TryCorrectSunkenSurface();
                selfPos = transform.position;
            }

            float stepDt = dt;
            if (!IsChasingOrAttacking && _currentAiLodTier != EnemyAiLodTier.Near)
            {
                float tickInterval = AiLodEvaluator.GetTickIntervalSeconds(_currentAiLodTier, _livingWorldConfig);
                _lodTickAccumulator += dt;
                if (_lodTickAccumulator < tickInterval)
                {
                    float lodSpeed = _agent != null && _agent.enabled ? _agent.velocity.magnitude : 0f;
                    if (_currentAiLodTier != EnemyAiLodTier.Far && lodSpeed > 0.25f)
                    {
                        TickAudioFootsteps(lodSpeed, isCharging: false, dt, ResolveProceduralAudio());
                    }

                    if (HasActiveAnimator)
                    {
                        UpdateAnimatorLocomotion(lodSpeed, false, _isFrenziedVisual, dt);
                        UpdateTurnBanking(lodSpeed, dt);
                        ApplyGroundedSpecialPostureVisual(ResolveEffectiveSpecialPhase(), Time.time);
                    }
                    else
                    {
                        UpdateProceduralLocomotionMotion(dt);
                    }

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
            BuildHostileTargets(selfPos, out bool playerAlive);

            double combatClock = _playerCombat != null && _playerCombat.CombatState != null
                ? _playerCombat.CombatState.ElapsedTimeSeconds
                : 0.0;
            double simClock = _coordinator != null
                ? System.Math.Max(_coordinator.CurrentRaidElapsedSeconds, combatClock)
                : combatClock;

            EnemyTickDecision decision = _state.TickMultiTarget(
                stepDt,
                simClock,
                new SimVector3(selfPos.x, selfPos.y, selfPos.z),
                new SimVector3(selfForward.x, 0f, selfForward.z),
                _hostileTargetsBuffer,
                _coordinator.NoiseBus);

            if (decision.State == EnemyAiState.Chase ||
                decision.State == EnemyAiState.Attack ||
                decision.State == EnemyAiState.InvestigateNoise)
            {
                _lastAlertedAtTime = Time.time;
            }

            if (decision.EnteredChaseThisTick && _coordinator != null)
            {
                float herdingRadius = _livingWorldConfig != null ? _livingWorldConfig.HerdingRadiusMeters : DefaultHerdingRadiusMeters;
                if (herdingRadius > 0f)
                {
                    float herdingRadiusSq = herdingRadius * herdingRadius;
                    var threatPos = new Vector3(decision.TargetDestination.X, decision.TargetDestination.Y, decision.TargetDestination.Z);
                    IReadOnlyList<ZombieEnemyController> activeZombies = _coordinator.ActiveZombies;
                    for (int i = 0; i < activeZombies.Count; i++)
                    {
                        ZombieEnemyController other = activeZombies[i];
                        if (other == null || other == this || !other.isActiveAndEnabled || !other.IsAlive)
                        {
                            continue;
                        }

                        Vector3 delta = other.transform.position - selfPos;
                        delta.y = 0f;
                        if (delta.sqrMagnitude <= herdingRadiusSq)
                        {
                            other.ReceiveHerdingPull(threatPos);
                        }
                    }
                }
            }

            ZseProceduralAudio audio = ResolveProceduralAudio();
            bool isNight = IsNightNow();

            if (_lastSpecialPhase == EnemySpecialPhase.DormantResting &&
                decision.SpecialPhase != EnemySpecialPhase.DormantResting)
            {
                audio?.PlayWorldZombieVocal(_enemyId, _archetype, ZombieVocalKind.SleeperWake, selfPos, isNight, 1f, transform);
                RecordAnimEvent(8);
            }

            if (decision.EmittedDoorKnockThisTick)
            {
                audio?.PlayWorldZombieVocal(_enemyId, _archetype, ZombieVocalKind.DoorKnock, selfPos, isNight, 1f, transform);
                RecordAnimEvent(7);
            }

            if (decision.SpecialPhase == EnemySpecialPhase.HowlerWindup &&
                _lastSpecialPhase != EnemySpecialPhase.HowlerWindup)
            {
                audio?.PlayWorldZombieVocal(_enemyId, _archetype, ZombieVocalKind.HowlerWindup, selfPos, isNight, 1f, transform);
                RecordAnimEvent(9);
                EnsureOptionalParamsCached();
                if (HasActiveAnimator && _hasParamScream)
                {
                    _animator.SetTrigger(_hashScream);
                }
            }

            if (decision.EmittedHowlerScreamThisTick)
            {
                _hostScreamHoldTimer = 1.10f;
                audio?.PlayWorldZombieVocal(_enemyId, _archetype, ZombieVocalKind.HowlerScream, selfPos, isNight, 1f, transform);
                ZseCombatAndWorldVfx.FindOrResolve(ref _cachedVfx)?.PlayHowlerScreamRing(selfPos);
                RecordAnimEvent(5);
            }

            if (decision.SpecialPhase == EnemySpecialPhase.BruiserChargeWindup &&
                _lastSpecialPhase != EnemySpecialPhase.BruiserChargeWindup)
            {
                audio?.PlayWorldZombieVocal(_enemyId, _archetype, ZombieVocalKind.BruiserRoar, selfPos, isNight, 1f, transform);
                RecordAnimEvent(6);
            }

            if (decision.State == EnemyAiState.InvestigateNoise &&
                _lastAudioAiState != EnemyAiState.InvestigateNoise)
            {
                audio?.PlayWorldZombieVocal(_enemyId, _archetype, ZombieVocalKind.Investigate, selfPos, isNight, 1f, transform);
                RecordAnimEvent(10);
            }

            if (decision.EnteredChaseThisTick)
            {
                audio?.PlayWorldZombieVocal(_enemyId, _archetype, ZombieVocalKind.Aggro, selfPos, isNight, 1f, transform);
                RecordAnimEvent(4);
            }

            TickPeriodicAmbientVocals(decision.State, decision.SpecialPhase, selfPos, isNight, dt, audio);

            _lastAudioAiState = decision.State;
            _lastSpecialPhase = decision.SpecialPhase;
            _isFrenziedVisual = decision.IsFrenzied;
            _isScreamingAnimActive = decision.SpecialPhase == EnemySpecialPhase.HowlerWindup ||
                                     decision.SpecialPhase == EnemySpecialPhase.HowlerScreamEmit ||
                                     _hostScreamHoldTimer > 0f;
            _isChargingAnimActive = decision.SpecialPhase == EnemySpecialPhase.BruiserCharging;

            EnsureOptionalParamsCached();
            if (HasActiveAnimator)
            {
                if (_hasParamIsScreaming)
                {
                    _animator.SetBool(_hashIsScreaming, _isScreamingAnimActive);
                }

                if (_hasParamIsCharging)
                {
                    _animator.SetBool(_hashIsCharging, _isChargingAnimActive);
                }
            }

            UpdateLookAtTargetFromDecision(decision, playerAlive);
            ApplyNavigationDecision(decision, stepDt);
            float moveSpeed = _agent != null && _agent.enabled ? _agent.velocity.magnitude : 0f;
            bool isBruiserCharging = decision.SpecialPhase == EnemySpecialPhase.BruiserCharging;
            TickAudioFootsteps(moveSpeed, isBruiserCharging, dt, audio);
            if (HasActiveAnimator)
            {
                bool chasing = decision.State == EnemyAiState.Chase || decision.State == EnemyAiState.Attack;
                UpdateAnimatorLocomotion(moveSpeed, chasing, decision.IsFrenzied, dt);
                UpdateTurnBanking(moveSpeed, dt);
                ApplyGroundedSpecialPostureVisual(decision.SpecialPhase, Time.time);
            }
            else
            {
                UpdateProceduralLocomotionMotion(dt);
            }

            if (decision.ShouldAttackPlayer && decision.TargetEntityId >= 0 && decision.TargetEntityId < _squadTargetsBuffer.Count)
            {
                RaidGameCoordinator.SquadCombatTarget hitTarget = _squadTargetsBuffer[decision.TargetEntityId];
                float targetFootY = ResolveTargetFootY(hitTarget.Position, hitTarget.Transform);
                bool agentReady = _agent != null && _agent.enabled && (_agent.isOnNavMesh || EnsureAgentBoundToNavMesh());
                if (isActiveAndEnabled &&
                    _state != null &&
                    !_state.IsDead &&
                    agentReady &&
                    Mathf.Abs(targetFootY - selfPos.y) <= EnemyAgentState.MaxMeleeVerticalDeltaMeters &&
                    HasUnobstructedMeleePath(selfPos, hitTarget.Position, hitTarget.Transform))
                {
                    TriggerAttackAnimation();
                    _coordinator.NotifySquadMemberAttackedByZombie(
                        hitTarget.ClientId,
                        decision.AttackDamage,
                        decision.InfectionChance,
                        _archetype,
                        decision.AttackMoveSlowSeconds,
                        decision.AttackMoveSlowMultiplier,
                        decision.AttackCombatStaminaDrain,
                        decision.AttackPlayerKnockbackMeters,
                        selfPos,
                        decision.SpecialPhase == EnemySpecialPhase.BruiserCharging);
                }
            }
            else if (decision.ShouldAttackRaider)
            {
                RaiderEnemyController raider = FindCandidateRaider(decision.TargetEntityId);
                bool agentReady = _agent != null && _agent.enabled && (_agent.isOnNavMesh || EnsureAgentBoundToNavMesh());
                if (isActiveAndEnabled &&
                    _state != null &&
                    !_state.IsDead &&
                    agentReady &&
                    raider != null &&
                    raider.IsAlive &&
                    Mathf.Abs(raider.WorldPosition.y - selfPos.y) <= EnemyAgentState.MaxMeleeVerticalDeltaMeters &&
                    HasUnobstructedMeleePath(selfPos, raider.WorldPosition, raider.transform))
                {
                    TriggerAttackAnimation();
                    raider.ApplyHostDamage(
                        decision.AttackDamage,
                        raider.WorldPosition + Vector3.up,
                        selfPos,
                        CombatFaction.Zombie,
                        _enemyId);
                }
            }

            UpdateFacialExpressions();
        }

        public ArmorMitigationResult EvaluateArmorMitigation(
            int rawDamage,
            CombatHitZone hitZone,
            string weaponId,
            bool isMelee,
            float armorPenetrationBonus = 0f)
        {
            return ZombieArmorMitigationRules.EvaluateZombieHit(
                _archetype,
                _state != null ? _state.Config : null,
                rawDamage,
                hitZone,
                weaponId,
                isMelee,
                armorPenetrationBonus);
        }

        public bool ApplyHostDamage(int damage, Vector3 hitPoint)
        {
            Vector3 attackerPos = _playerCombat != null ? _playerCombat.transform.position : hitPoint;
            return ApplyHostDamage(damage, hitPoint, attackerPos);
        }

        public bool ApplyHostDamage(int damage, Vector3 hitPoint, Vector3 attackerWorldPos)
        {
            Vector3 attackDir = transform.position - attackerWorldPos;
            LastHitWasMitigatedByArmor = false;
            return ApplyHostDamageInternal(damage, hitPoint, attackerWorldPos, attackDir, DefaultHitKnockbackMeters, CombatHitZone.Body, wasMitigatedByArmor: false);
        }

        public bool ApplyHostDamage(int damage, Vector3 hitPoint, Vector3 attackDirection, float knockbackImpulseMeters, CombatHitZone hitZone)
        {
            Vector3 horizDir = NormalizeHorizontalDirection(attackDirection, -transform.forward);
            Vector3 attackerWorldPos = transform.position - (horizDir * 18.0f);
            LastHitWasMitigatedByArmor = false;
            return ApplyHostDamageInternal(damage, hitPoint, attackerWorldPos, attackDirection, knockbackImpulseMeters, hitZone, wasMitigatedByArmor: false);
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
                attackDirection,
                effectiveKnockback,
                hitZone,
                mitigation.WasMitigatedByArmor);
        }

        private bool ApplyHostDamageInternal(
            int damage,
            Vector3 hitPoint,
            Vector3 attackerWorldPos,
            Vector3 attackDirection,
            float knockbackImpulseMeters,
            CombatHitZone hitZone,
            bool wasMitigatedByArmor)
        {
            if (!IsAuthority || _state == null || _state.IsDead)
            {
                return false;
            }

            bool killed = _state.ApplyDamage(damage, new SimVector3(attackerWorldPos.x, attackerWorldPos.y, attackerWorldPos.z));

            if (killed)
            {
                LastKnockbackImpulse = ComputeKnockbackImpulse(attackDirection, knockbackImpulseMeters, hitZone);
                _staggerRemaining = 0f;
                _knockbackRemaining = 0f;
                _knockbackVelocity = Vector3.zero;
                _flinchRemaining = 0f;
                _flinchPitchDegrees = 0f;
                _flinchRollDegrees = 0f;
                _hasLookAtTarget = false;
                EnterDeadPresentation();
                if (_wanderingPackIndex >= 0)
                {
                    WanderingPackMemberDied?.Invoke(this, _wanderingPackIndex, _wanderingMemberSlot);
                }
            }
            else
            {
                _lastAlertedAtTime = Time.time;
                float baseStagger = _archetype == EnemyArchetype.Runner
                    ? RunnerStaggerDuration
                    : WalkerStaggerDuration;
                _staggerRemaining = wasMitigatedByArmor
                    ? baseStagger * ArmorMitigatedStaggerMultiplier
                    : baseStagger;
                TriggerHitReaction(attackDirection, knockbackImpulseMeters, hitZone);
            }

            return killed;
        }

        public void ResetForNewRaid()
        {
            EnsureInitialized();
            _state.Reset();
            if (_hasConfiguredRoamConfig)
            {
                _state.ConfigureRoaming(_configuredRoamConfig, new SimVector3(_spawnPosition.x, _spawnPosition.y, _spawnPosition.z));
            }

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
                _visualRoot.localScale = _initialVisualScale;
                _visualRoot.localPosition = _initialVisualLocalPos;
                _visualRoot.localRotation = Quaternion.identity;
            }

            _animEventSeq = 0;
            _lastAnimEventKind = 0;
            _lastAppliedClientEventSeq = 0;
            _hasClientReplicaState = false;
            _clientReplicatedDead = false;
            _lodTickAccumulator = 0f;
            _hasSnappedRoamWaypoint = false;
            _lastRawRoamWaypoint = Vector3.zero;
            _lastSnappedRoamWaypoint = Vector3.zero;
            _hasResolvedNavDest = false;
            _lastRawNavDest = Vector3.zero;
            _lastSnappedNavDest = Vector3.zero;
            _currentAiLodTier = EnemyAiLodTier.Near;
            _lastSpecialPhase = _state.ActiveSpecialPhase;
            _isFrenziedVisual = false;
            _attackFacialPulseTimer = 0f;
            _hostScreamHoldTimer = 0f;
            _replicaScreamPulseTimer = 0f;
            _replicaRoarPulseTimer = 0f;
            _isScreamingAnimActive = false;
            _isChargingAnimActive = false;
            LastHitWasMitigatedByArmor = false;
            _audioGaitPhase = 0f;
            _lastAudioFootIndex = -1;
            _riotGearStepCounter = 0;
            _pendingBodyFallTimer = -1f;
            _lastAudioAiState = EnemyAiState.IdlePatrol;
            _ambientVocalAttemptTimer = ((Mathf.Abs(_enemyId) * 37) % 100) * 0.015f;
            _surfaceProbe.Reset();
            _staggerRemaining = 0f;
            _knockbackVelocity = Vector3.zero;
            _knockbackRemaining = 0f;
            _flinchRemaining = 0f;
            _flinchPitchDegrees = 0f;
            _flinchRollDegrees = 0f;
            LastKnockbackImpulse = Vector3.zero;
            _smoothedSpeed = 0f;
            _currentMoveAnimSpeed = _cadenceScale;
            _gaitCyclePhase = 0f;
            _smoothedBankDegrees = 0f;
            _hasLookAtTarget = false;
            _lookAtWeight = 0f;
            _smoothedPelvisOffset = 0f;
            _isDeadCorpseSettling = false;
            _deadCorpseElapsed = 0f;
            RestoreAnimatorCullingMode();
            _previousYawDegrees = _spawnRotation.eulerAngles.y;
            ComputeDeterministicGaitIdentity();
            if (HasActiveAnimator)
            {
                _animator.Rebind();
                CacheOptionalAnimatorParametersAndClips();
                _animator.SetBool(_hashIsDead, false);
                _animator.SetBool(_hashIsChasing, false);
                _animator.SetFloat(_hashSpeed, 0f);
                _animator.SetFloat(_hashMoveAnimSpeed, _cadenceScale);
                _animator.SetFloat(_hashCycleOffset, _cycleOffset);
                _animator.SetBool(_hashMirrorGait, _mirrorGait);
                _animator.ResetTrigger(_hashAttack);
                _animator.ResetTrigger(_hashHit);
                if (_hasParamIsScreaming) _animator.SetBool(_hashIsScreaming, false);
                if (_hasParamIsCharging) _animator.SetBool(_hashIsCharging, false);
                if (_hasParamScream) _animator.ResetTrigger(_hashScream);
                _animator.Update(0f);
                ResolveHeadBone();
            }

            ApplyVisualProfileAndHitboxes();
            _facialController?.ResetExpressions();

            _nextNavMeshRebindTime = 0f;
            _lastAlertedAtTime = -1f;
            _needsInitialSurfaceGround = true;
            _nextSurfaceWatchdogTime = Time.time + ((Mathf.Abs(_enemyId) % 5) * 0.1f);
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
            if (IsAuthority && !_isClientReplicaOnly)
            {
                // Issue #109 safety net (static scene / pooled / horde zombies): never stay inside a vehicle shell.
                TryRelocateOutOfObstacle();
                // Issue #129 safety net: lift onto topmost walkable slab if NavMesh dipped below concrete/PavedZone.
                TryCorrectSunkenSurface();
            }
        }

        /// <summary>
        /// Issue #129: Keeps the zombie above the topmost walkable ground-like slab (e.g. PavedZone concrete).
        /// Uses NavMesh warp when an upper NavMesh patch exists, otherwise raises <see cref="NavMeshAgent.baseOffset"/>
        /// and resets it cleanly back to 0 when leaving the elevated slab.
        /// </summary>
        public bool TryCorrectSunkenSurface()
        {
            if (_state != null && _state.IsDead)
            {
                return false;
            }

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                // R2-02: NavMeshAgent.nextPosition already includes baseOffset; subtract it to get true NavMesh surface Y.
                Vector3 baseNavPos = _agent.nextPosition - (Vector3.up * _agent.baseOffset);
                if (EnemySpawnClearance.TryFindSupportSurfaceHeight(
                        baseNavPos,
                        transform,
                        _clearanceRayBuffer,
                        out float supportY,
                        maxAboveMeters: 1.15f,
                        maxBelowMeters: 0.50f,
                        allowStairs: false))
                {
                    float desiredOffset = supportY - baseNavPos.y;
                    if (desiredOffset >= MinSunkenSurfaceOffsetMeters)
                    {
                        Vector3 upperProbe = new Vector3(baseNavPos.x, supportY, baseNavPos.z);
                        if (NavMesh.SamplePosition(upperProbe, out NavMeshHit upperHit, 0.65f, NavMesh.AllAreas) &&
                            Mathf.Abs(upperHit.position.y - supportY) <= 0.15f &&
                            Mathf.Abs(upperHit.position.y - baseNavPos.y) >= 0.06f)
                        {
                            _agent.baseOffset = 0f;
                            _agent.Warp(upperHit.position);
                        }
                        else
                        {
                            float clampedOffset = Mathf.Clamp(desiredOffset, 0f, MaxSurfaceBaseOffsetMeters);
                            bool offsetChanged = Mathf.Abs(_agent.baseOffset - clampedOffset) > 0.02f;
                            float targetY = baseNavPos.y + clampedOffset;
                            bool transformUnsynced = Mathf.Abs(_agent.transform.position.y - targetY) > 0.02f;
                            if (!offsetChanged && !transformUnsynced)
                            {
                                return false;
                            }

                            _agent.baseOffset = clampedOffset;
                            if (transformUnsynced)
                            {
                                Vector3 syncedPos = _agent.transform.position;
                                syncedPos.y = targetY;
                                _agent.transform.position = syncedPos;
                            }
                        }

                        SyncHeadHitboxTransform();
                        SyncBoneHitboxes();
                        SurfaceLiftCorrectionCount++;
                        return true;
                    }

                    if (_agent.baseOffset > 0.01f && desiredOffset < SunkenSurfaceResetThresholdMeters)
                    {
                        _agent.baseOffset = 0f;
                        Vector3 syncedPos = _agent.transform.position;
                        if (Mathf.Abs(syncedPos.y - baseNavPos.y) > 0.02f)
                        {
                            syncedPos.y = baseNavPos.y;
                            _agent.transform.position = syncedPos;
                        }

                        SyncHeadHitboxTransform();
                        SyncBoneHitboxes();
                    }
                }
                else if (_agent.baseOffset > 0.01f)
                {
                    _agent.baseOffset = 0f;
                    Vector3 syncedPos = _agent.transform.position;
                    if (Mathf.Abs(syncedPos.y - baseNavPos.y) > 0.02f)
                    {
                        syncedPos.y = baseNavPos.y;
                        _agent.transform.position = syncedPos;
                    }

                    SyncHeadHitboxTransform();
                    SyncBoneHitboxes();
                }

                return false;
            }

            if (EnemySpawnClearance.TryFindSunkenSurfaceCorrection(
                    transform.position,
                    transform,
                    _clearanceRayBuffer,
                    out float correctedY,
                    minSinkMeters: MinSunkenSurfaceOffsetMeters))
            {
                Vector3 lifted = transform.position;
                lifted.y = correctedY;
                transform.position = lifted;
                SyncHeadHitboxTransform();
                SyncBoneHitboxes();
                SurfaceLiftCorrectionCount++;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Issue #109: Relocates the zombie when it is deeply embedded in / enclosed by a solid or hollow obstacle
        /// (vehicle box, closed prop) or stands on a disconnected vehicle-roof NavMesh island.
        /// </summary>
        public bool TryRelocateOutOfObstacle()
        {
            Vector3 pos = transform.position;
            if (!EnemySpawnClearance.IsPositionObstructed(
                    pos,
                    EnemyClearanceMode.EmbeddedOnly,
                    EnemySpawnClearance.ZombieProbeRadiusMeters,
                    EnemySpawnClearance.DefaultProbeHeightMeters,
                    transform,
                    _clearanceOverlapBuffer,
                    _clearanceRayBuffer))
            {
                return false;
            }

            bool hasNavMesh = NavMesh.SamplePosition(pos, out NavMeshHit _, 30f, NavMesh.AllAreas);
            if (!EnemySpawnClearance.TryFindClearPosition(
                    pos,
                    ZombieObstacleRelocationSearchRadiusMeters,
                    hasNavMesh,
                    EnemySpawnClearance.ZombieProbeRadiusMeters,
                    EnemySpawnClearance.DefaultProbeHeightMeters,
                    transform,
                    _clearanceOverlapBuffer,
                    _clearanceRayBuffer,
                    out Vector3 clearPos))
            {
                return false;
            }

            if (_agent != null && _agent.enabled)
            {
                _agent.baseOffset = 0f;
                if (_agent.isOnNavMesh && _agent.Warp(clearPos))
                {
                    _agent.ResetPath();
                }
                else if (EnemySpawnClearance.TryBindNavAgentToNavMesh(
                             _agent,
                             clearPos,
                             1.5f,
                             1.25f,
                             transform,
                             _clearanceRayBuffer,
                             checkExcludedStructure: true,
                             out Vector3 boundPos))
                {
                    clearPos = boundPos;
                }
                else
                {
                    transform.position = clearPos;
                }
            }
            else
            {
                transform.position = clearPos;
            }

            _spawnPosition = clearPos;
            if (_hasConfiguredRoamConfig && _state != null)
            {
                _state.ConfigureRoaming(_configuredRoamConfig, new SimVector3(clearPos.x, clearPos.y, clearPos.z));
            }

            _hasSnappedRoamWaypoint = false;
            _hasResolvedNavDest = false;
            SyncHeadHitboxTransform();
            ObstacleRelocationCount++;
            return true;
        }

        /// <summary>
        /// Issue #211: Safely disables the NavMeshAgent before a streaming zone container is deactivated so
        /// subsequent reactivation never triggers NavMeshAgent.OnEnable() warnings before re-validation.
        /// </summary>
        public void PrepareForStreamingDeactivate()
        {
            if (_agent != null)
            {
                if (_agent.enabled && _agent.isOnNavMesh)
                {
                    _agent.isStopped = true;
                    _agent.ResetPath();
                }

                _agent.baseOffset = 0f;
                _agent.enabled = false;
            }

            _nextNavMeshRebindTime = 0f;
            _needsInitialSurfaceGround = true;
        }

        /// <summary>
        /// Ensures a newly spawned or stream-reactivated zombie is bound to valid NavMesh (0 invalid-agent warnings)
        /// and lifted flush onto any walkable slab/PavedZone above it on Frame 1 (including Far-LOD &amp; dormant zombies).
        /// </summary>
        public void ApplyImmediateSpawnGrounding()
        {
            if (!IsAuthority || _isClientReplicaOnly || (_state != null && _state.IsDead) || !gameObject.activeInHierarchy)
            {
                return;
            }

            EnsureInitialized();
            _needsInitialSurfaceGround = false;
            if (!EnsureAgentBoundToNavMesh())
            {
                TryCorrectSunkenSurface();
            }

            ClampVisualRootAboveGroundFloor();
        }

        public bool EnsureAgentBoundToNavMesh()
        {
            if (_agent == null || !IsAuthority || _isClientReplicaOnly || (_state != null && _state.IsDead))
            {
                return false;
            }

            if (_agent.enabled && _agent.isOnNavMesh)
            {
                return true;
            }

            // Issue #129 / #207 / #211: Sample NavMesh with exact agentTypeID + areaMask BEFORE enabling NavMeshAgent.
            if (EnemySpawnClearance.TryBindNavAgentToNavMesh(
                    _agent,
                    transform.position,
                    NavMeshRebindRadiusMeters,
                    1.8f,
                    transform,
                    _clearanceRayBuffer,
                    checkExcludedStructure: true,
                    out _))
            {
                TryCorrectSunkenSurface();
                _needsInitialSurfaceGround = false;
                return true;
            }

            return false;
        }

        private void ApplyNavigationDecision(EnemyTickDecision decision, float dt)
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

            if (decision.State == EnemyAiState.Dead)
            {
                _hasSnappedRoamWaypoint = false;
                _agent.isStopped = true;
                return;
            }

            if (decision.SpecialPhase == EnemySpecialPhase.HowlerWindup ||
                decision.SpecialPhase == EnemySpecialPhase.BruiserChargeWindup ||
                decision.SpecialPhase == EnemySpecialPhase.BruiserChargeRecovery ||
                decision.SpecialPhase == EnemySpecialPhase.DormantResting)
            {
                _hasSnappedRoamWaypoint = false;
                if (!_agent.isStopped)
                {
                    _agent.isStopped = true;
                    _agent.ResetPath();
                }

                return;
            }

            Vector3 dest;
            if (decision.State == EnemyAiState.IdlePatrol)
            {
                if (decision.IsRoamingPaused)
                {
                    _hasSnappedRoamWaypoint = false;
                    if (!_agent.isStopped)
                    {
                        _agent.isStopped = true;
                        _agent.ResetPath();
                    }

                    return;
                }

                var rawDest = new Vector3(decision.TargetDestination.X, decision.TargetDestination.Y, decision.TargetDestination.Z);
                bool differsFromLast = !_hasSnappedRoamWaypoint ||
                    (HorizontalDistSq(rawDest, _lastRawRoamWaypoint) > RoamWaypointDiffThresholdSq &&
                     HorizontalDistSq(rawDest, _lastSnappedRoamWaypoint) > RoamWaypointDiffThresholdSq);

                if (differsFromLast)
                {
                    if (NavMesh.SamplePosition(rawDest, out NavMeshHit hit, RoamNavMeshSnapRadiusMeters, NavMesh.AllAreas) &&
                        !EnemySpawnClearance.IsStandingOnExcludedStructure(hit.position, transform, _clearanceRayBuffer))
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
            }
            else
            {
                _hasSnappedRoamWaypoint = false;
                // Issue #165: Preserve true 3D Y and sample on the target floor so zombies take stairs up/down toward noises & targets.
                dest = ResolveFloorAwareDestination(decision.TargetDestination);
            }

            _agent.isStopped = false;

            float desiredSpeed = decision.DesiredMoveSpeed;
            if (_staggerRemaining > 0f)
            {
                desiredSpeed *= StaggerSpeedMultiplier;
            }
            else if (_archetype == EnemyArchetype.Walker && desiredSpeed > 0.25f)
            {
                // Subtle zero-mean gait-surge modulation (+-14%): strong drive on healthy leg, slight drag on limp leg
                // Average speed over every stride cycle equals exact enemies.json balancing value!
                float cycleDuration = decision.State == EnemyAiState.Chase ? 1.20f : 1.80f;
                _gaitCyclePhase = (_gaitCyclePhase + (dt * _currentMoveAnimSpeed) / cycleDuration) % 1.0f;
                float gaitWave = Mathf.Sin((_gaitCyclePhase + _cycleOffset) * (Mathf.PI * 2f));
                desiredSpeed *= 1.0f + (0.14f * gaitWave);
            }

            _agent.speed = desiredSpeed;

            if (HasDestinationChanged3D(_agent.destination, dest) || !_agent.hasPath)
            {
                if (!_agent.SetDestination(dest) && decision.State == EnemyAiState.IdlePatrol)
                {
                    _hasSnappedRoamWaypoint = false;
                    _state.NotifyRoamWaypointUnreachable();
                    _agent.isStopped = true;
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

        private static bool HasDestinationChanged3D(Vector3 currentDest, Vector3 desiredDest, float horizontalThresholdSq = 0.16f, float verticalThresholdMeters = 0.6f)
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

        private void BuildHostileTargets(Vector3 selfPos, out bool playerAlive)
        {
            _hostileTargetsBuffer.Clear();
            _candidateRaidersBuffer.Clear();
            _squadTargetsBuffer.Clear();

            bool isNight = IsNightNow();

            if (_coordinator != null)
            {
                _coordinator.GatherLivingSquadTargetsNonAlloc(_squadTargetsBuffer);
            }
            else if (_playerCombat != null && _playerCombat.CombatState != null && !_playerCombat.CombatState.IsDead)
            {
                _squadTargetsBuffer.Add(new RaidGameCoordinator.SquadCombatTarget(0UL, _playerCombat.transform.position, _playerCombat.transform));
            }

            playerAlive = _squadTargetsBuffer.Count > 0;
            for (int i = 0; i < _squadTargetsBuffer.Count; i++)
            {
                RaidGameCoordinator.SquadCombatTarget sq = _squadTargetsBuffer[i];
                float targetSightMul = _coordinator != null
                    ? _coordinator.ResolveParticipantEnemySightMultiplier(sq.ClientId, isNight)
                    : 1.0f;
                bool hasLos = CheckLineOfSight(selfPos, sq.Position, sq.Transform, targetSightMul);
                float targetFootY = ResolveTargetFootY(sq.Position, sq.Transform);
                _hostileTargetsBuffer.Add(new AiTargetCandidate(
                    i,
                    CombatFaction.Player,
                    new SimVector3(sq.Position.x, targetFootY, sq.Position.z),
                    true,
                    hasLos,
                    1.0f,
                    targetSightMul));
            }

            if (_coordinator != null)
            {
                IReadOnlyList<RaiderEnemyController> raiders = _coordinator.ActiveRaiders;
                bool zombieIsNight = _coordinator.Atmosphere != null && _coordinator.Atmosphere.IsNight;
                AtmosphereConfig atmCfg = _coordinator.Atmosphere != null ? _coordinator.Atmosphere.Config : AtmosphereConfig.Default();
                for (int i = 0; i < raiders.Count; i++)
                {
                    RaiderEnemyController r = raiders[i];
                    if (r == null || !r.isActiveAndEnabled || !r.IsAlive)
                    {
                        continue;
                    }

                    // MS2-05: Evaluate Zombie->Raider night visibility using the Raider's own flashlight state,
                    // never the Host player's flashlight or stealth skill multiplier.
                    float raiderSightMul = AtmosphereAndFlashlightState.ComputeEnemySightRangeMultiplier(
                        atmCfg,
                        zombieIsNight,
                        r.IsFlashlightLit,
                        nightEnemySightMultiplier: 1.0f);
                    float sightRange = (_state.Config.SightRangeMeters * raiderSightMul) + 3f;
                    float maxRangeSq = sightRange * sightRange;

                    Vector3 rPos = r.WorldPosition;
                    Vector3 d = rPos - selfPos;
                    d.y = 0f;
                    if (d.sqrMagnitude > maxRangeSq)
                    {
                        continue;
                    }

                    bool hasLos = CheckLineOfSight(selfPos, rPos, r.transform, raiderSightMul);
                    _candidateRaidersBuffer.Add(r);
                    _hostileTargetsBuffer.Add(new AiTargetCandidate(
                        r.RaiderId,
                        CombatFaction.Raider,
                        new SimVector3(rPos.x, rPos.y, rPos.z),
                        true,
                        hasLos,
                        1.0f,
                        raiderSightMul));
                }
            }
        }

        private RaiderEnemyController FindCandidateRaider(int raiderId)
        {
            for (int i = 0; i < _candidateRaidersBuffer.Count; i++)
            {
                RaiderEnemyController r = _candidateRaidersBuffer[i];
                if (r != null && r.RaiderId == raiderId)
                {
                    return r;
                }
            }

            return null;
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
            float effectiveSight = _state != null ? _state.Config.SightRangeMeters * sightMultiplier : 14.0f * sightMultiplier;
            float sqrRange = effectiveSight * effectiveSight;
            Vector3 flatDelta = targetPos - selfPos;
            flatDelta.y = 0f;
            if (flatDelta.sqrMagnitude > sqrRange)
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

                // R3-06: Fellow zombies/raiders standing in groups or doorways must not occlude line-of-sight to the player.
                bool isIntendedTarget = targetTransform != null && (ht == targetTransform || ht.IsChildOf(targetTransform));
                if (!isIntendedTarget &&
                    (h.collider.GetComponentInParent<ZombieEnemyController>() != null ||
                     h.collider.GetComponentInParent<RaiderEnemyController>() != null))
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

        private void CaptureAnimatorCullingModeIfNeeded()
        {
            if (_animator == null || _cullingTrackedAnimator == _animator)
            {
                return;
            }

            _cullingTrackedAnimator = _animator;
            _initialAnimatorCullingMode = _animator.cullingMode;
        }

        private void SetAnimatorAlwaysAnimateForDeath()
        {
            if (_animator == null)
            {
                return;
            }

            CaptureAnimatorCullingModeIfNeeded();
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        private void RestoreAnimatorCullingMode()
        {
            if (_cullingTrackedAnimator != null)
            {
                _cullingTrackedAnimator.cullingMode = _initialAnimatorCullingMode;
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
            _pendingBodyFallTimer = BodyFallDelaySeconds;
            _attackFacialPulseTimer = 0f;
            _hostScreamHoldTimer = 0f;
            _replicaScreamPulseTimer = 0f;
            _replicaRoarPulseTimer = 0f;
            _isScreamingAnimActive = false;
            _isChargingAnimActive = false;
            EnableSkinnedMeshOffscreenBounds();
            SetAnimatorAlwaysAnimateForDeath();

            ResolveProceduralAudio()?.PlayWorldZombieVocal(_enemyId, _archetype, ZombieVocalKind.Death, transform.position, IsNightNow(), 1f, transform);

            if (HasActiveAnimator)
            {
                EnsureOptionalParamsCached();
                _animator.SetFloat(_hashSpeed, 0f);
                _animator.SetBool(_hashIsChasing, false);
                if (_hasParamIsScreaming) _animator.SetBool(_hashIsScreaming, false);
                if (_hasParamIsCharging) _animator.SetBool(_hashIsCharging, false);
                if (_hasParamScream) _animator.ResetTrigger(_hashScream);
                _animator.SetBool(_hashIsDead, true);
            }
            else if (_visualRoot != null)
            {
                EnemyCorpseGroundingHelper.ApplyDeadCorpseGrounding(
                    transform, _visualRoot, null, _initialVisualLocalPos,
                    DeadCorpseFallDuration, DeadCorpseFallDuration, _ikFootHitsBuffer,
                    forceProceduralTip: true, out _);
                _isDeadCorpseSettling = false;
                RestoreAnimatorCullingMode();
            }

            _facialController?.SetCombatState(false, false, false, false, false, isDead: true);

            if (IsAuthority)
            {
                RecordAnimEvent(3);
            }
        }

        private void LateUpdate()
        {
            bool isDead = IsAuthority ? (_state != null && _state.IsDead) : _clientReplicatedDead;
            if (!isDead)
            {
                if (HasActiveAnimator && HasValidHumanoidAnimator)
                {
                    _variationPresenter?.ApplyPostureBoneOverlay(
                        ResolveEffectiveSpecialPhase(),
                        Time.time,
                        _visualRoot,
                        _hasDedicatedScreamClip,
                        _hasDedicatedCrawlClip);
                }

                SyncHeadHitboxTransform();
                SyncBoneHitboxes();
                return;
            }

            // Issue #267: Always advance dead-corpse lifetime even after grounding settles so
            // LargeMapWorldRuntime.RecycleStaleDeadDynamicZombies and Co-op priority decay keep working.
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
                hasActiveAnim ? _animator : null,
                _initialVisualLocalPos,
                settleElapsed,
                DeadCorpseFallDuration,
                _ikFootHitsBuffer,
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
                        _ikFootHitsBuffer,
                        forceProceduralTip: true,
                        out _);
                }

                _isDeadCorpseSettling = false;
                RestoreAnimatorCullingMode();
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
            float baseTilt = hitZone == CombatHitZone.Head ? 16.5f : 11.5f;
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
                _animator.SetTrigger(_hashHit);
            }

            ResolveProceduralAudio()?.PlayWorldZombieVocal(_enemyId, _archetype, ZombieVocalKind.Pain, transform.position, IsNightNow(), 1f, transform);

            if (IsAuthority)
            {
                RecordAnimEvent(2);
            }
        }

        private Vector3 ComputeKnockbackImpulse(Vector3 attackDirection, float knockbackImpulseMeters, CombatHitZone hitZone)
        {
            Vector3 horizDir = NormalizeHorizontalDirection(attackDirection, -transform.forward);
            float scaled = Mathf.Max(0f, knockbackImpulseMeters);
            if (hitZone == CombatHitZone.Head)
            {
                scaled *= 1.25f;
            }

            if (_archetype == EnemyArchetype.Runner)
            {
                scaled *= 0.85f;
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

        private void ResolveHeadBone()
        {
            if (_animator != null && _animator.isHuman)
            {
                _cachedHeadBone = _animator.GetBoneTransform(HumanBodyBones.Head);
                _cachedNeckBone = _animator.GetBoneTransform(HumanBodyBones.Neck);
            }
            else
            {
                _cachedHeadBone = null;
                _cachedNeckBone = null;
            }
        }

        private float GetFallbackHeadCenterOffsetMeters()
        {
            if (_hasExplicitVisualProfile || ActiveVisualProfile.ColliderHeightMeters > 0.1f)
            {
                if (_archetype == EnemyArchetype.Crawler)
                {
                    return ActiveVisualProfile.ColliderHeightMeters * 0.85f;
                }

                float baseOffset = (_archetype == EnemyArchetype.Runner || _archetype == EnemyArchetype.Howler)
                    ? CombatImpactRules.DefaultRunnerHeadCenterOffsetMeters
                    : CombatImpactRules.DefaultHeadCenterOffsetMeters;
                return baseOffset * ActiveVisualProfile.ScaleY;
            }

            return _archetype == EnemyArchetype.Runner
                ? CombatImpactRules.DefaultRunnerHeadCenterOffsetMeters
                : CombatImpactRules.DefaultHeadCenterOffsetMeters;
        }

        private Vector3 ComputeHeadHitboxWorldCenter()
        {
            if (_cachedHeadBone == null)
            {
                ResolveHeadBone();
            }

            if (_cachedHeadBone != null)
            {
                Vector3 skullUp = Vector3.up;
                if (_cachedNeckBone != null)
                {
                    Vector3 neckToHead = _cachedHeadBone.position - _cachedNeckBone.position;
                    if (neckToHead.sqrMagnitude > 0.0004f)
                    {
                        skullUp = neckToHead.normalized;
                    }
                }

                return _cachedHeadBone.position + (skullUp * (CombatImpactRules.HeadBoneToCenterOffsetMeters * ComputeVisualScaleFactor()));
            }

            return transform.position + (Vector3.up * GetFallbackHeadCenterOffsetMeters());
        }

        private void EnsureHitboxesConfigured()
        {
            if (_bodyCollider == null)
            {
                _bodyCollider = GetComponent<CapsuleCollider>();
            }

            if (_bodyCollider != null)
            {
                ApplyBodyColliderDimensions();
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

            _headHitboxCollider.isTrigger = false;
            _headHitboxCollider.center = Vector3.zero;
            _headHitboxCollider.radius = ResolveHeadHitboxRadius();
            SyncHeadHitboxTransform();

            // Issue #92: bone-following torso/shoulder/arm/leg capsules (Body zone) for all 6 v2 archetypes.
            if (_boneHitboxRig == null)
            {
                _boneHitboxRig = new CharacterBoneHitboxRig(transform);
            }

            _boneHitboxRig.SetRadii(BoneHitboxRadii.ForZombie(_archetype));
            _boneHitboxRig.Bind(_animator);
            _boneHitboxRig.Sync(_animator, ComputeVisualScaleFactor());
            _colliders = GetComponentsInChildren<Collider>(includeInactive: true);
        }

        private float ComputeVisualScaleFactor()
        {
            if (_visualRoot == null || Mathf.Abs(_initialVisualScale.y) <= 0.0001f)
            {
                return 1f;
            }

            return Mathf.Clamp(_visualRoot.localScale.y / _initialVisualScale.y, 0.5f, 2.0f);
        }

        private float ResolveHeadHitboxRadius()
        {
            // Bruiser skull and Riot helmet are slightly larger than the shared 0.12m skull sphere (no aim-assist inflation).
            float baseRadius = _archetype == EnemyArchetype.Bruiser
                ? 0.135f
                : (_archetype == EnemyArchetype.Riot ? 0.13f : CombatImpactRules.DefaultHeadRadiusMeters);
            return baseRadius * ComputeVisualScaleFactor();
        }

        private void SyncBoneHitboxes()
        {
            if (_boneHitboxRig == null || !IsAlive)
            {
                return;
            }

            if (_boneHitboxRig.Sync(_animator, ComputeVisualScaleFactor()))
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

            if (_archetype == EnemyArchetype.Crawler && _bodyCollider != null)
            {
                bool isDead = IsAuthority ? (_state != null && _state.IsDead) : _clientReplicatedDead;
                if (!isDead)
                {
                    float scaleY = Mathf.Max(0.1f, Mathf.Abs(transform.lossyScale.y));
                    float baseHeight = _baseTorsoCapsuleHeight > 0.1f ? _baseTorsoCapsuleHeight : _bodyCollider.height;
                    float baseRadius = _baseTorsoCapsuleRadius > 0.05f ? _baseTorsoCapsuleRadius : _bodyCollider.radius;
                    float headCenterAboveFeet = (headCenter.y - transform.position.y) / scaleY;
                    float headBoneAboveFeet = _cachedHeadBone != null
                        ? ((_cachedHeadBone.position.y - transform.position.y) / scaleY)
                        : (headCenterAboveFeet - 0.09f);
                    float maxAllowedHeight = Mathf.Clamp(
                        Mathf.Min(headCenterAboveFeet - 0.14f, headBoneAboveFeet - 0.08f),
                        0.36f,
                        baseHeight);
                    // Unity expands CapsuleCollider bounds to at least 2 * radius; clamp radius proportionally
                    // so bounds.max.y strictly tracks maxAllowedHeight below the crouched Crawler skull center.
                    float maxAllowedRadius = Mathf.Min(baseRadius, maxAllowedHeight * 0.5f);
                    if (Mathf.Abs(_bodyCollider.height - maxAllowedHeight) > 0.005f ||
                        Mathf.Abs(_bodyCollider.radius - maxAllowedRadius) > 0.005f)
                    {
                        _bodyCollider.radius = maxAllowedRadius;
                        _bodyCollider.height = maxAllowedHeight;
                        _bodyCollider.center = new Vector3(_bodyCollider.center.x, maxAllowedHeight * 0.5f, _bodyCollider.center.z);
                    }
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

        private void TriggerAttackAnimation()
        {
            _attackFacialPulseTimer = 0.55f;
            if (HasActiveAnimator)
            {
                _animator.SetTrigger(_hashAttack);
            }

            ResolveProceduralAudio()?.PlayWorldZombieVocal(_enemyId, _archetype, ZombieVocalKind.Attack, transform.position, IsNightNow(), 1f, transform);
            RecordAnimEvent(1);
        }

        private void UpdateAnimatorLocomotion(float speed, bool isChasing, float dt)
        {
            UpdateAnimatorLocomotion(speed, isChasing, _isFrenziedVisual, dt);
        }

        private void UpdateAnimatorLocomotion(float speed, bool isChasing, bool isFrenzied, float dt)
        {
            if (!HasActiveAnimator)
            {
                return;
            }

            float smoothBlend = dt > 0f ? (1f - Mathf.Exp(-8.5f * dt)) : 1f;
            _smoothedSpeed = Mathf.Lerp(_smoothedSpeed, speed, smoothBlend);
            _currentMoveAnimSpeed = ComputeStrideMatchedAnimSpeed(_smoothedSpeed, isFrenzied);

            _animator.SetFloat(_hashSpeed, _smoothedSpeed, 0.14f, dt);
            _animator.SetFloat(_hashMoveAnimSpeed, _currentMoveAnimSpeed);
            _animator.SetBool(_hashIsChasing, isChasing);
        }

        private float ComputeStrideMatchedAnimSpeed(float actualSpeed, bool isFrenzied)
        {
            float frenzyMul = isFrenzied ? FrenzyAnimSpeedMultiplier : 1.0f;
            if (actualSpeed < 0.12f)
            {
                return _cadenceScale * frenzyMul;
            }

            float refSpeed;
            if (_archetype == EnemyArchetype.Runner || _archetype == EnemyArchetype.Howler || _archetype == EnemyArchetype.Crawler)
            {
                if (actualSpeed <= 1.90f)
                {
                    refSpeed = 1.90f;
                }
                else
                {
                    float t = Mathf.InverseLerp(1.90f, 5.20f, actualSpeed);
                    refSpeed = Mathf.Lerp(1.90f, 5.20f, t);
                }
            }
            else
            {
                if (actualSpeed <= 1.10f)
                {
                    refSpeed = 1.05f;
                }
                else
                {
                    float t = Mathf.InverseLerp(1.10f, 1.85f, actualSpeed);
                    refSpeed = Mathf.Lerp(1.05f, 1.85f, t);
                }
            }

            bool isBruiserCharging = _archetype == EnemyArchetype.Bruiser &&
                (_isChargingAnimActive || _replicaRoarPulseTimer > 0f || _lastSpecialPhase == EnemySpecialPhase.BruiserCharging);
            float rawRatio = (actualSpeed / Mathf.Max(0.25f, refSpeed)) * _cadenceScale * frenzyMul;
            return Mathf.Clamp(rawRatio, 0.72f, isBruiserCharging ? 2.25f : 1.55f);
        }

        private void ComputeDeterministicGaitIdentity()
        {
            // Golden-ratio fractional phase offset guarantees hordes never march in lockstep
            float raw = _enemyId * 0.6180339887f;
            _cycleOffset = raw - Mathf.Floor(raw);
            _mirrorGait = (_enemyId & 1) == 1;
            int hashByte = ((_enemyId * 37) ^ (_enemyId >> 3)) & 0xFF;
            _cadenceScale = 0.92f + (hashByte / 255f) * 0.16f;
        }

        private void ApplyGaitIdentityToAnimator()
        {
            if (!HasActiveAnimator)
            {
                return;
            }

            _animator.SetFloat(_hashCycleOffset, _cycleOffset);
            _animator.SetBool(_hashMirrorGait, _mirrorGait);
            _animator.SetFloat(_hashMoveAnimSpeed, _cadenceScale);
        }

        private void EnsureAnimatorIkRelay()
        {
            if (_animator == null)
            {
                return;
            }

            _ikRelay = _animator.GetComponent<ZombieAnimatorIkRelay>();
            if (_ikRelay == null)
            {
                _ikRelay = _animator.gameObject.AddComponent<ZombieAnimatorIkRelay>();
            }
            _ikRelay.Bind(this);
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
                targetBank = Mathf.Clamp(-yawRate * 0.032f, -6.0f, 6.0f);
            }
            _previousYawDegrees = currentYaw;

            float blend = dt > 0f ? (1f - Mathf.Exp(-9f * dt)) : 1f;
            _smoothedBankDegrees = Mathf.Lerp(_smoothedBankDegrees, targetBank, blend);
            float flinchFactor = ComputeFlinchFactor();
            EnemySpecialPhase activePhase = ResolveGroundedPosturePhase(ResolveEffectiveSpecialPhase());
            bool suppressPosturePitch = (_hasDedicatedCrawlClip && activePhase == EnemySpecialPhase.CrawlerAmbushCrouch) ||
                                        (_archetype == EnemyArchetype.Crawler && !_hasDedicatedCrawlClip && HasValidHumanoidAnimator) ||
                                        (_hasDedicatedScreamClip && activePhase == EnemySpecialPhase.HowlerWindup);
            float posturePitch = (!suppressPosturePitch && _variationPresenter != null)
                ? _variationPresenter.GetPosturePitchOffsetDegrees(activePhase, Time.time)
                : 0f;
            _visualRoot.localRotation = Quaternion.Euler(
                posturePitch + (_flinchPitchDegrees * flinchFactor),
                0f,
                _smoothedBankDegrees + (_flinchRollDegrees * flinchFactor));
        }

        private void UpdateLookAtTargetFromDecision(EnemyTickDecision decision, bool playerAlive)
        {
            if (decision.SpecialPhase == EnemySpecialPhase.HowlerWindup)
            {
                _lookAtTargetPos = transform.position + (transform.forward * 1.4f) + (Vector3.up * 4.2f);
                _hasLookAtTarget = true;
                return;
            }

            if (decision.SpecialPhase == EnemySpecialPhase.DormantResting)
            {
                _hasLookAtTarget = false;
                return;
            }

            if (decision.State == EnemyAiState.IdlePatrol)
            {
                if (decision.IsRoamingPaused)
                {
                    _lookAtTargetPos = new Vector3(
                        decision.AmbientLookTarget.X,
                        transform.position.y + _eyeHeight,
                        decision.AmbientLookTarget.Z);
                    _hasLookAtTarget = true;
                }
                else
                {
                    _hasLookAtTarget = false;
                }

                return;
            }

            bool activeTarget = decision.State == EnemyAiState.Chase ||
                                decision.State == EnemyAiState.Attack ||
                                decision.State == EnemyAiState.InvestigateNoise;
            if (!activeTarget)
            {
                _hasLookAtTarget = false;
                return;
            }

            if (decision.TargetFaction == CombatFaction.Player &&
                decision.TargetEntityId >= 0 &&
                decision.TargetEntityId < _squadTargetsBuffer.Count)
            {
                _lookAtTargetPos = _squadTargetsBuffer[decision.TargetEntityId].Position + (Vector3.up * 1.55f);
                _hasLookAtTarget = true;
                return;
            }

            if (decision.TargetFaction == CombatFaction.Raider)
            {
                RaiderEnemyController raider = FindCandidateRaider(decision.TargetEntityId);
                if (raider != null && raider.IsAlive)
                {
                    _lookAtTargetPos = raider.WorldPosition + (Vector3.up * 1.50f);
                    _hasLookAtTarget = true;
                    return;
                }
            }

            _lookAtTargetPos = new Vector3(decision.TargetDestination.X, transform.position.y + 1.25f, decision.TargetDestination.Z);
            _hasLookAtTarget = true;
        }

        /// <summary>
        /// Zero-GC distance-gated Humanoid Look-At IK (&lt; 24m) and slope Foot-IK (&lt; 22m),
        /// invoked via <see cref="ZombieAnimatorIkRelay"/> on Base Layer (<c>layerIndex == 0</c>).
        /// </summary>
        public void HandleAnimatorIK(int layerIndex)
        {
            if (layerIndex != 0 || !HasActiveAnimator || !HasValidHumanoidAnimator || !AiLodEvaluator.ShouldEnableIk(_currentAiLodTier))
            {
                return;
            }

            bool alive = IsAuthority ? (_state != null && !_state.IsDead) : !_clientReplicatedDead;
            if (!alive)
            {
                _animator.SetLookAtWeight(0f);
                _animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, 0f);
                _animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, 0f);
                _animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, 0f);
                _animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, 0f);
                return;
            }

            if (_cachedMainCamera == null || !_cachedMainCamera.isActiveAndEnabled)
            {
                _cachedMainCamera = Camera.main;
            }

            float distSq = 0f;
            if (_cachedMainCamera != null)
            {
                distSq = (_cachedMainCamera.transform.position - transform.position).sqrMagnitude;
            }

            float dt = Time.deltaTime;

            // 1. Head / upper-body Look-At IK (< 24m)
            bool wantLookAt = _hasLookAtTarget && distSq <= LookAtIkMaxDistanceSq;
            float targetLookW = wantLookAt ? 1f : 0f;
            _lookAtWeight = Mathf.MoveTowards(_lookAtWeight, targetLookW, dt * 4.5f);
            if (_lookAtWeight > 0.005f)
            {
                if (_smoothedLookAtPos.sqrMagnitude < 0.01f)
                {
                    _smoothedLookAtPos = _lookAtTargetPos;
                }
                else
                {
                    _smoothedLookAtPos = Vector3.Lerp(_smoothedLookAtPos, _lookAtTargetPos, 1f - Mathf.Exp(-10f * dt));
                }

                _animator.SetLookAtWeight(_lookAtWeight, 0.25f, 0.85f, 0.50f, 0.60f);
                _animator.SetLookAtPosition(_smoothedLookAtPos);
            }
            else
            {
                _animator.SetLookAtWeight(0f);
            }

            // 2. Slope-conforming Foot-IK (< 22m, 0-GC RaycastNonAlloc)
            if (distSq > FootIkMaxDistanceSq)
            {
                _animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, 0f);
                _animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, 0f);
                _animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, 0f);
                _animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, 0f);
                return;
            }

            float rootY = transform.position.y;
            float leftDelta = ApplyFootSlopeIk(AvatarIKGoal.LeftFoot, rootY, out bool leftHit);
            float rightDelta = ApplyFootSlopeIk(AvatarIKGoal.RightFoot, rootY, out bool rightHit);

            float targetPelvisOffset = 0f;
            if (leftHit && rightHit)
            {
                targetPelvisOffset = Mathf.Clamp(Mathf.Min(leftDelta, rightDelta), -0.18f, 0.04f);
            }
            else if (leftHit)
            {
                targetPelvisOffset = Mathf.Clamp(leftDelta, -0.16f, 0.03f);
            }
            else if (rightHit)
            {
                targetPelvisOffset = Mathf.Clamp(rightDelta, -0.16f, 0.03f);
            }

            _smoothedPelvisOffset = Mathf.Lerp(_smoothedPelvisOffset, targetPelvisOffset, 1f - Mathf.Exp(-12f * dt));
            if (Mathf.Abs(_smoothedPelvisOffset) > 0.002f)
            {
                Vector3 bodyPos = _animator.bodyPosition;
                bodyPos.y += _smoothedPelvisOffset;
                _animator.bodyPosition = bodyPos;
            }
        }

        private float ApplyFootSlopeIk(AvatarIKGoal goal, float rootY, out bool hitGround)
        {
            hitGround = false;
            Vector3 footPos = _animator.GetIKPosition(goal);
            Quaternion footRot = _animator.GetIKRotation(goal);

            float footHeightAboveRoot = footPos.y - rootY;
            // Weight strongly during stance (near ground), fade cleanly to 0 during mid-swing so legs swing freely!
            float stanceWeight = Mathf.Clamp01(1f - ((footHeightAboveRoot - 0.06f) / 0.22f));
            if (stanceWeight <= 0.02f)
            {
                _animator.SetIKPositionWeight(goal, 0f);
                _animator.SetIKRotationWeight(goal, 0f);
                return 0f;
            }

            Vector3 rayOrigin = footPos + (Vector3.up * 0.55f);
            int hitCount = Physics.RaycastNonAlloc(
                rayOrigin,
                Vector3.down,
                _ikFootHitsBuffer,
                1.15f,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            float bestDist = float.MaxValue;
            int bestIdx = -1;
            for (int i = 0; i < hitCount; i++)
            {
                Collider c = _ikFootHitsBuffer[i].collider;
                if (c == null || c.transform == transform || c.transform.IsChildOf(transform))
                {
                    continue;
                }

                if (_ikFootHitsBuffer[i].distance < bestDist)
                {
                    bestDist = _ikFootHitsBuffer[i].distance;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0)
            {
                _animator.SetIKPositionWeight(goal, 0f);
                _animator.SetIKRotationWeight(goal, 0f);
                return 0f;
            }

            hitGround = true;
            RaycastHit hit = _ikFootHitsBuffer[bestIdx];
            const float footSoleOffset = 0.075f;
            Vector3 targetPos = hit.point + (hit.normal * footSoleOffset);
            targetPos.x = footPos.x;
            targetPos.z = footPos.z;
            Quaternion slopeAlign = Quaternion.FromToRotation(Vector3.up, hit.normal);
            Quaternion targetRot = slopeAlign * footRot;

            _animator.SetIKPositionWeight(goal, stanceWeight * 0.85f);
            _animator.SetIKRotationWeight(goal, stanceWeight * 0.70f);
            _animator.SetIKPosition(goal, targetPos);
            _animator.SetIKRotation(goal, targetRot);

            return hit.point.y - rootY;
        }

        private void RecordAnimEvent(byte eventKind)
        {
            _lastAnimEventKind = eventKind;
            unchecked
            {
                _animEventSeq++;
            }
        }

        /// <summary>
        /// Applies Host-authoritative replicated transform & animation state on connected NGO clients
        /// without executing any client-side AI or NavMesh simulation.
        /// </summary>
        public void ApplyClientReplicatedState(
            Vector3 worldPosition,
            float yawDegrees,
            float moveSpeed,
            bool isChasing,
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

            if (!_hasClientReplicaState)
            {
                transform.position = worldPosition;
                transform.rotation = Quaternion.Euler(0f, yawDegrees, 0f);
                _hasClientReplicaState = true;
            }

            _clientTargetPos = worldPosition;
            _clientTargetYaw = yawDegrees;
            _clientReplicatedSpeed = moveSpeed;
            _clientReplicatedChasing = isChasing;

            if (isDead && !_clientReplicatedDead)
            {
                _clientReplicatedDead = true;
                _lastAppliedClientEventSeq = eventSeq;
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
                _pendingBodyFallTimer = -1f;
                _attackFacialPulseTimer = 0f;
                _replicaScreamPulseTimer = 0f;
                _replicaRoarPulseTimer = 0f;
                if (HasActiveAnimator)
                {
                    EnsureOptionalParamsCached();
                    _animator.SetBool(_hashIsDead, false);
                    if (_hasParamIsScreaming) _animator.SetBool(_hashIsScreaming, false);
                    if (_hasParamIsCharging) _animator.SetBool(_hashIsCharging, false);
                    if (_hasParamScream) _animator.ResetTrigger(_hashScream);
                }
            }

            if (!isDead && eventSeq != _lastAppliedClientEventSeq)
            {
                _lastAppliedClientEventSeq = eventSeq;
                ZseProceduralAudio audio = ResolveProceduralAudio();
                bool isNight = IsNightNow();
                switch (eventKind)
                {
                    case 1:
                        _attackFacialPulseTimer = 0.55f;
                        if (HasActiveAnimator)
                        {
                            _animator.SetTrigger(_hashAttack);
                        }

                        if (audio != null && !audio.PlayWorldZombieVocal(_enemyId, _archetype, ZombieVocalKind.Attack, transform.position, isNight, 1f, transform))
                        {
                            if (!audio.AudioClipLibrary.HasAnyLoadedClips)
                            {
                                audio.PlayWorldBite(transform.position);
                            }
                        }
                        break;

                    case 2:
                        TriggerHitReaction(-transform.forward, DefaultHitKnockbackMeters, CombatHitZone.Body);
                        break;

                    case 4:
                        audio?.PlayWorldZombieVocal(_enemyId, _archetype, ZombieVocalKind.Aggro, transform.position, isNight, 1f, transform);
                        break;

                    case 5:
                        EnsureOptionalParamsCached();
                        if (HasActiveAnimator && _hasParamScream)
                        {
                            _animator.SetTrigger(_hashScream);
                        }

                        _replicaScreamPulseTimer = 1.6f;
                        audio?.PlayWorldZombieVocal(_enemyId, _archetype, ZombieVocalKind.HowlerScream, transform.position, isNight, 1f, transform);
                        break;

                    case 6:
                        _replicaRoarPulseTimer = 1.4f;
                        audio?.PlayWorldZombieVocal(_enemyId, _archetype, ZombieVocalKind.BruiserRoar, transform.position, isNight, 1f, transform);
                        break;

                    case 7:
                        audio?.PlayWorldZombieVocal(_enemyId, _archetype, ZombieVocalKind.DoorKnock, transform.position, isNight, 1f, transform);
                        break;

                    case 8:
                        audio?.PlayWorldZombieVocal(_enemyId, _archetype, ZombieVocalKind.SleeperWake, transform.position, isNight, 1f, transform);
                        break;

                    case 9:
                        EnsureOptionalParamsCached();
                        if (HasActiveAnimator && _hasParamScream)
                        {
                            _animator.SetTrigger(_hashScream);
                        }

                        _replicaScreamPulseTimer = Mathf.Max(_replicaScreamPulseTimer, 0.9f);
                        audio?.PlayWorldZombieVocal(_enemyId, _archetype, ZombieVocalKind.HowlerWindup, transform.position, isNight, 1f, transform);
                        break;

                    case 10:
                        audio?.PlayWorldZombieVocal(_enemyId, _archetype, ZombieVocalKind.Investigate, transform.position, isNight, 1f, transform);
                        break;
                }
            }
        }

        private void UpdateClientReplicatedPresentation(float dt)
        {
            if (_replicaScreamPulseTimer > 0f)
            {
                _replicaScreamPulseTimer = Mathf.Max(0f, _replicaScreamPulseTimer - dt);
            }

            if (_replicaRoarPulseTimer > 0f)
            {
                _replicaRoarPulseTimer = Mathf.Max(0f, _replicaRoarPulseTimer - dt);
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
                if (_clientReplicatedChasing && _playerCombat != null)
                {
                    _hasLookAtTarget = true;
                    _lookAtTargetPos = _playerCombat.transform.position + (Vector3.up * 1.55f);
                }
                else
                {
                    _hasLookAtTarget = false;
                }

                if (HasActiveAnimator)
                {
                    EnsureOptionalParamsCached();
                    if (_hasParamIsScreaming)
                    {
                        _animator.SetBool(_hashIsScreaming, _replicaScreamPulseTimer > 0f);
                    }

                    if (_hasParamIsCharging)
                    {
                        _animator.SetBool(_hashIsCharging, _replicaRoarPulseTimer > 0f);
                    }
                }

                ZseProceduralAudio audio = ResolveProceduralAudio();
                TickAudioFootsteps(_clientReplicatedSpeed, isCharging: _replicaRoarPulseTimer > 0f, dt, audio);
                EnemyAiState replicaState = _clientReplicatedChasing ? EnemyAiState.Chase : EnemyAiState.IdlePatrol;
                TickPeriodicAmbientVocals(replicaState, EnemySpecialPhase.None, transform.position, IsNightNow(), dt, audio);

                UpdateAnimatorLocomotion(_clientReplicatedSpeed, _clientReplicatedChasing, dt);
                UpdateTurnBanking(_clientReplicatedSpeed, dt);
                ApplyGroundedSpecialPostureVisual(ResolveEffectiveSpecialPhase(), Time.time);
            }

            UpdateFacialExpressions();
        }

        private EnemySpecialPhase ResolveEffectiveSpecialPhase()
        {
            if (IsAuthority)
            {
                if (_hostScreamHoldTimer > 0f && _archetype == EnemyArchetype.Howler)
                {
                    return EnemySpecialPhase.HowlerWindup;
                }

                return ActiveSpecialPhase;
            }

            if (_replicaScreamPulseTimer > 0f)
            {
                return EnemySpecialPhase.HowlerWindup;
            }

            if (_replicaRoarPulseTimer > 0f)
            {
                return EnemySpecialPhase.BruiserChargeWindup;
            }

            if (!_clientReplicatedDead &&
                _archetype == EnemyArchetype.Crawler &&
                !_clientReplicatedChasing &&
                _clientReplicatedSpeed < 0.05f)
            {
                return EnemySpecialPhase.CrawlerAmbushCrouch;
            }

            return EnemySpecialPhase.None;
        }

        private void UpdateProceduralLocomotionMotion(float dt)
        {
            if (_visualRoot == null || _state == null || _state.IsDead)
            {
                return;
            }

            float speed = _agent != null && _agent.enabled ? _agent.velocity.magnitude : 0f;
            bool isRunner = _archetype == EnemyArchetype.Runner;
            float flinchFactor = ComputeFlinchFactor();
            float flinchPitch = _flinchPitchDegrees * flinchFactor;
            float flinchRoll = _flinchRollDegrees * flinchFactor;

            if (speed > 0.15f)
            {
                float cadence = isRunner ? 11.5f : 5.2f;
                _animPhase += dt * cadence;
                float bob = Mathf.Abs(Mathf.Sin(_animPhase)) * (isRunner ? 0.085f : 0.055f);
                float roll = Mathf.Sin(_animPhase) * (isRunner ? 7.5f : 9.5f);
                float pitch = isRunner ? (8.5f + Mathf.Cos(_animPhase * 2f) * 3.0f) : (3.5f + Mathf.Sin(_animPhase * 0.5f) * 2.5f);
                _visualRoot.localPosition = _initialVisualLocalPos + new Vector3(0f, bob, 0f);
                _visualRoot.localRotation = Quaternion.Euler(pitch + flinchPitch, Mathf.Sin(_animPhase) * 4.0f, roll + flinchRoll);
            }
            else
            {
                _animPhase += dt * 1.8f;
                float breathe = Mathf.Sin(_animPhase) * 0.018f;
                float sway = Mathf.Cos(_animPhase * 0.7f) * 2.2f;
                EnemySpecialPhase activePhase = ResolveGroundedPosturePhase(ActiveSpecialPhase);
                float posturePitch = _variationPresenter != null
                    ? _variationPresenter.GetPosturePitchOffsetDegrees(activePhase, Time.time)
                    : 0f;
                float postureOffsetY = activePhase == EnemySpecialPhase.CrawlerAmbushCrouch
                    ? -0.03f
                    : (ActiveVisualProfile.UseCrouchedAmbushPosture ? -0.03f : 0f);
                _visualRoot.localPosition = _initialVisualLocalPos + new Vector3(0f, Mathf.Max(0f, postureOffsetY + breathe) + Mathf.Min(0f, postureOffsetY), 0f);
                ClampVisualRootAboveGroundFloor();
                _visualRoot.localRotation = Quaternion.Euler(posturePitch + flinchPitch, 0f, sway + flinchRoll);
            }
        }

        private void InitializeState()
        {
            EnsureVisualReferencesCaptured();
            if (_enemiesConfig == null)
            {
                _enemiesConfig = JsonConfigLoader.LoadEnemies(_enemiesConfigJson);
            }

            if (!_hasExplicitVisualProfile)
            {
                int detectedVariant = ZombieVisualVariationPresenter.DetectMeshVariantIndex(_visualRoot, _archetype);
                ActiveVisualProfile = ZombieVisualVariantPlanner.BuildProfile(_archetype, _enemyId, _spawnContext, detectedVariant);
                VariantIndex = ActiveVisualProfile.VariantIndex;
            }

            EnemyArchetypeConfig archetypeCfg = _enemiesConfig.Get(_archetype);
            _state = new EnemyAgentState(_enemyId, archetypeCfg, new SimVector3(_spawnPosition.x, _spawnPosition.y, _spawnPosition.z));
            _state.ConfigureAmbientTrait(ActiveVisualProfile.AmbientTrait);
            if (_hasConfiguredRoamConfig)
            {
                _state.ConfigureRoaming(_configuredRoamConfig, new SimVector3(_spawnPosition.x, _spawnPosition.y, _spawnPosition.z));
            }

            _lastSpecialPhase = _state.ActiveSpecialPhase;
            ApplyAgentArchetypeStats(_archetype, archetypeCfg);
            ApplyVisualProfileAndHitboxes();
        }

        private void EnsureVisualReferencesCaptured()
        {
            if (_variationPresenter == null)
            {
                _variationPresenter = new ZombieVisualVariationPresenter();
            }

            if (_visualRoot != null && (_visualRenderers == null || _visualRenderers.Length == 0))
            {
                if (!_hasCapturedInitialVisualTransform)
                {
                    _initialVisualScale = _visualRoot.localScale;
                    _initialVisualLocalPos = _visualRoot.localPosition;
                    _hasCapturedInitialVisualTransform = true;
                }

                _visualRenderers = _visualRoot.GetComponentsInChildren<Renderer>(includeInactive: true);
            }
        }

        private void ApplyAgentArchetypeStats(EnemyArchetype archetype, EnemyArchetypeConfig archetypeCfg)
        {
            if (_agent == null || archetypeCfg == null)
            {
                return;
            }

            _agent.speed = archetypeCfg.PatrolSpeed;
            if (archetype == EnemyArchetype.Runner || archetype == EnemyArchetype.Howler)
            {
                _agent.angularSpeed = 290f;
            }
            else if (archetype == EnemyArchetype.Crawler)
            {
                _agent.angularSpeed = 220f;
            }
            else if (archetype == EnemyArchetype.Bruiser)
            {
                _agent.angularSpeed = 160f;
            }
            else
            {
                _agent.angularSpeed = 175f;
            }

            _agent.stoppingDistance = Mathf.Max(1.0f, archetypeCfg.AttackRangeMeters - 0.35f);
        }

        private void ApplyVisualProfileAndHitboxes()
        {
            if (_variationPresenter == null)
            {
                _variationPresenter = new ZombieVisualVariationPresenter();
            }

            _eyeHeight = ActiveVisualProfile.EyeHeightMeters;
            CacheOptionalAnimatorParametersAndClips();
            _variationPresenter.ApplyProfile(
                ActiveVisualProfile,
                _visualRoot,
                _initialVisualScale,
                _initialVisualLocalPos,
                _animator,
                _visualRenderers);
            ClampVisualRootAboveGroundFloor();

            if (_bodyCollider == null)
            {
                _bodyCollider = GetComponent<CapsuleCollider>();
            }

            if (_bodyCollider != null)
            {
                ApplyBodyColliderDimensions();
            }

            if (_headHitboxCollider != null)
            {
                _headHitboxCollider.radius = ResolveHeadHitboxRadius();
            }

            if (_boneHitboxRig != null)
            {
                _boneHitboxRig.SetRadii(BoneHitboxRadii.ForZombie(_archetype));
                _boneHitboxRig.Sync(_animator, ComputeVisualScaleFactor());
            }

            EnsureFacialExpressionController();
            SyncHeadHitboxTransform();
        }

        private void ApplyBodyColliderDimensions()
        {
            if (_bodyCollider == null)
            {
                return;
            }

            if (ActiveVisualProfile.ColliderHeightMeters > 0.1f && ActiveVisualProfile.ColliderRadiusMeters > 0.05f)
            {
                // Keep body capsule strictly torso-only so headshots against HeadHitbox are never swallowed.
                float fullHeight = ActiveVisualProfile.ColliderHeightMeters;
                float torsoScale = _archetype == EnemyArchetype.Runner ? 0.72f : 0.777f;
                bool dedicatedCrawler = _archetype == EnemyArchetype.Crawler && _hasDedicatedCrawlClip;
                float minTorso = dedicatedCrawler ? 0.35f : 0.75f;
                float maxTorso = dedicatedCrawler ? 0.85f : 1.60f;
                float torsoHeight = Mathf.Clamp(fullHeight * torsoScale, minTorso, maxTorso);
                if (_cachedHeadBone != null)
                {
                    float headAboveFeet = _cachedHeadBone.position.y - transform.position.y;
                    if (dedicatedCrawler)
                    {
                        if (headAboveFeet > 0.35f)
                        {
                            torsoHeight = Mathf.Clamp(headAboveFeet - 0.08f, 0.35f, 0.85f);
                        }
                    }
                    else if (headAboveFeet > 0.65f)
                    {
                        torsoHeight = Mathf.Min(torsoHeight, Mathf.Max(0.75f, headAboveFeet - 0.10f));
                    }
                }

                _bodyCollider.radius = ActiveVisualProfile.ColliderRadiusMeters;
                _bodyCollider.height = torsoHeight;
                _bodyCollider.center = new Vector3(0f, torsoHeight * 0.5f, 0f);
                _baseTorsoCapsuleRadius = ActiveVisualProfile.ColliderRadiusMeters;
                _baseTorsoCapsuleHeight = torsoHeight;
            }
            else if (_archetype == EnemyArchetype.Runner)
            {
                _bodyCollider.radius = 0.28f;
                _bodyCollider.height = 1.26f;
                _bodyCollider.center = new Vector3(0f, 0.63f, 0f);
                _baseTorsoCapsuleRadius = 0.28f;
                _baseTorsoCapsuleHeight = 1.26f;
            }
            else
            {
                _bodyCollider.radius = 0.30f;
                _bodyCollider.height = 1.36f;
                _bodyCollider.center = new Vector3(0f, 0.68f, 0f);
                _baseTorsoCapsuleRadius = 0.30f;
                _baseTorsoCapsuleHeight = 1.36f;
            }
        }

        private bool IsNightNow()
        {
            return _coordinator != null && _coordinator.Atmosphere != null && _coordinator.Atmosphere.IsNight;
        }

        private void NotifyAudioEntityRemoved()
        {
            ZseProceduralAudio audio = _cachedAudio != null ? _cachedAudio : (_coordinator != null ? _coordinator.ProceduralAudio : null);
            audio?.NotifyEntityRemoved(_enemyId);
        }

        private FootstepGaitProfile ResolveFootstepProfile()
        {
            switch (_archetype)
            {
                case EnemyArchetype.Runner: return FootstepGaitProfile.RunnerSprint;
                case EnemyArchetype.Riot: return FootstepGaitProfile.RiotBoot;
                case EnemyArchetype.Bruiser: return FootstepGaitProfile.BruiserStomp;
                case EnemyArchetype.Crawler: return FootstepGaitProfile.CrawlerScrape;
                case EnemyArchetype.Howler: return FootstepGaitProfile.HowlerLight;
                default: return FootstepGaitProfile.WalkerShuffle;
            }
        }

        private float ResolveStrideCycleMeters(bool isCharging)
        {
            switch (_archetype)
            {
                case EnemyArchetype.Runner: return 2.35f;
                case EnemyArchetype.Howler: return 1.95f;
                case EnemyArchetype.Riot: return 1.70f;
                case EnemyArchetype.Bruiser: return isCharging ? 2.15f : 1.95f;
                case EnemyArchetype.Crawler: return 1.20f;
                default: return 1.55f;
            }
        }

        private void TickAudioFootsteps(float speed, bool isCharging, float dt, ZseProceduralAudio audio)
        {
            if (audio == null || dt <= 0f || !IsAlive || !gameObject.activeInHierarchy || speed <= 0.25f)
            {
                return;
            }

            if (IsAuthority && ActiveSpecialPhase == EnemySpecialPhase.DormantResting)
            {
                return;
            }

            float strideCycleMeters = ResolveStrideCycleMeters(isCharging);
            _audioGaitPhase += (dt * speed) / strideCycleMeters;
            if (_audioGaitPhase >= 1f)
            {
                _audioGaitPhase -= Mathf.Floor(_audioGaitPhase);
            }

            int footIndex = _audioGaitPhase < 0.5f ? 0 : 1;
            if (_lastAudioFootIndex >= 0 && footIndex != _lastAudioFootIndex)
            {
                bool isLeftFoot = footIndex == 0;
                Vector3 pos = transform.position;
                CombatSurfaceType surface = _surfaceProbe.SampleSurface(pos, transform, Time.timeAsDouble);
                audio.PlayWorldFootstep3D(_enemyId, ResolveFootstepProfile(), surface, pos, isCharging, isLeftFoot, 1f, transform);

                if (_archetype == EnemyArchetype.Riot)
                {
                    _riotGearStepCounter++;
                    if ((_riotGearStepCounter & 1) == 0)
                    {
                        audio.PlayWorldRiotGearRattle(_enemyId, pos, transform);
                    }
                }
            }

            _lastAudioFootIndex = footIndex;
        }

        private void TickPeriodicAmbientVocals(
            EnemyAiState aiState,
            EnemySpecialPhase specialPhase,
            Vector3 worldPos,
            bool isNight,
            float dt,
            ZseProceduralAudio audio)
        {
            if (audio == null || dt <= 0f || !IsAlive || (IsAuthority && specialPhase == EnemySpecialPhase.DormantResting))
            {
                return;
            }

            _ambientVocalAttemptTimer -= dt;
            if (_ambientVocalAttemptTimer > 0f)
            {
                return;
            }

            _ambientVocalAttemptTimer = AmbientVocalAttemptIntervalSec;
            if (aiState == EnemyAiState.Chase)
            {
                audio.PlayWorldZombieVocal(_enemyId, _archetype, ZombieVocalKind.Chase, worldPos, isNight, 1f, transform);
            }
            else if (aiState == EnemyAiState.IdlePatrol && (!IsAuthority || ActiveAmbientTrait != ZombieAmbientTrait.DoorKnocker))
            {
                ZombieVocalKind idleKind = IsAuthority && ActiveAmbientTrait == ZombieAmbientTrait.Feeder
                    ? ZombieVocalKind.Feeder
                    : ZombieVocalKind.Idle;
                audio.PlayWorldZombieVocal(_enemyId, _archetype, idleKind, worldPos, isNight, 1f, transform);
            }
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

        private void EnsureOptionalParamsCached()
        {
            RuntimeAnimatorController ctrl = _animator != null ? _animator.runtimeAnimatorController : null;
            bool activeNow = _animator != null && _animator.enabled && _animator.gameObject.activeInHierarchy;
            if (_cachedParamsController != ctrl || (activeNow && !_paramsCacheValidWhenActive))
            {
                CacheOptionalAnimatorParametersAndClips();
            }
        }

        private void CacheOptionalAnimatorParametersAndClips()
        {
            _hasParamIsScreaming = false;
            _hasParamScream = false;
            _hasParamIsCharging = false;
            _hasDedicatedCrawlClip = false;
            _hasDedicatedScreamClip = false;
            _cachedParamsController = _animator != null ? _animator.runtimeAnimatorController : null;
            _paramsCacheValidWhenActive = false;

            if (_animator == null || _cachedParamsController == null)
            {
                return;
            }

            DetectDedicatedAnimationClips(_cachedParamsController);

            if (!_animator.enabled || !_animator.gameObject.activeInHierarchy)
            {
                return;
            }

            _paramsCacheValidWhenActive = true;
            AnimatorControllerParameter[] parameters = _animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                int hash = parameters[i].nameHash;
                if (hash == _hashIsScreaming) _hasParamIsScreaming = true;
                else if (hash == _hashScream) _hasParamScream = true;
                else if (hash == _hashIsCharging) _hasParamIsCharging = true;
            }
        }

        private void DetectDedicatedAnimationClips(RuntimeAnimatorController controller)
        {
            if (controller == null)
            {
                return;
            }

            AnimationClip[] clips = controller.animationClips;
            if (clips == null)
            {
                return;
            }

            for (int i = 0; i < clips.Length; i++)
            {
                AnimationClip clip = clips[i];
                if (clip == null)
                {
                    continue;
                }

                if (string.Equals(clip.name, "Crawler_Crawl", System.StringComparison.OrdinalIgnoreCase))
                {
                    _hasDedicatedCrawlClip = true;
                }
                else if (string.Equals(clip.name, "Howler_Scream", System.StringComparison.OrdinalIgnoreCase))
                {
                    _hasDedicatedScreamClip = true;
                }
            }
        }

        private FacialExpressionRole ResolveFacialExpressionRole()
        {
            switch (_archetype)
            {
                case EnemyArchetype.Howler: return FacialExpressionRole.Howler;
                case EnemyArchetype.Bruiser: return FacialExpressionRole.Bruiser;
                default: return FacialExpressionRole.Zombie;
            }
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

            FacialExpressionRole role = ResolveFacialExpressionRole();
            Transform targetVisualRoot = _visualRoot != null ? _visualRoot : transform;
            if (_boundFacialRole != role ||
                _boundFacialVisualRoot != targetVisualRoot ||
                _boundFacialAnimator != _animator ||
                _boundFacialSeed != _enemyId)
            {
                _boundFacialRole = role;
                _boundFacialVisualRoot = targetVisualRoot;
                _boundFacialAnimator = _animator;
                _boundFacialSeed = _enemyId;
                _facialController.Configure(role, targetVisualRoot, _animator, _enemyId);
            }
        }

        private void UpdateFacialExpressions()
        {
            if (_facialController == null)
            {
                return;
            }

            bool isDead;
            bool isChasing;
            bool isAttacking;
            bool isScreaming;
            bool isCharging;

            if (IsAuthority)
            {
                isDead = _state == null || _state.IsDead;
                isChasing = !isDead && (_state.State == EnemyAiState.Chase || _state.State == EnemyAiState.Attack);
                isAttacking = !isDead && _attackFacialPulseTimer > 0f;
                isScreaming = !isDead && (
                    _lastSpecialPhase == EnemySpecialPhase.HowlerWindup ||
                    _lastSpecialPhase == EnemySpecialPhase.HowlerScreamEmit ||
                    _hostScreamHoldTimer > 0f);
                isCharging = !isDead && (_lastSpecialPhase == EnemySpecialPhase.BruiserCharging || _lastSpecialPhase == EnemySpecialPhase.BruiserChargeWindup);
            }
            else
            {
                isDead = _clientReplicatedDead;
                isChasing = !isDead && _clientReplicatedChasing;
                isAttacking = !isDead && _attackFacialPulseTimer > 0f;
                isScreaming = !isDead && _replicaScreamPulseTimer > 0f;
                isCharging = !isDead && _replicaRoarPulseTimer > 0f;
            }

            bool isCombatAngry = isChasing || isAttacking || isScreaming || isCharging;
            _facialController.SetCombatState(isChasing, isAttacking, isScreaming, isCharging, isCombatAngry, isDead);
        }

        private static EnemySpecialPhase ResolveGroundedPosturePhase(EnemySpecialPhase phase)
        {
            // Issue #233: DormantResting in ZombieVisualVariationPresenter sinks visualRoot -0.24m and pitches +18deg
            // around the foot pivot, burying standing sleepers in floors until awakened. Keep DormantResting strictly
            // for AI sleep, audio, facial expressions, and ApplyPostureBoneOverlay head droop.
            return phase == EnemySpecialPhase.DormantResting ? EnemySpecialPhase.None : phase;
        }

        private void ApplyGroundedSpecialPostureVisual(EnemySpecialPhase phase, float timeSeconds)
        {
            if (_variationPresenter == null)
            {
                return;
            }

            _variationPresenter.ApplySpecialPostureVisual(
                ResolveGroundedPosturePhase(phase),
                timeSeconds,
                _initialVisualLocalPos,
                _visualRoot,
                _hasDedicatedCrawlClip,
                _hasDedicatedScreamClip);
            ClampVisualRootAboveGroundFloor();
        }

        private void ClampVisualRootAboveGroundFloor()
        {
            if (_visualRoot == null || !_hasCapturedInitialVisualTransform)
            {
                return;
            }

            bool isDead = IsAuthority ? (_state != null && _state.IsDead) : _clientReplicatedDead;
            if (isDead)
            {
                return;
            }

            // Issue #233: Never shove living zombie boots beneath the NavMesh/floor surface.
            // Legacy Crawler without a dedicated crawl clip bends knees (-20/+26 deg), dropping hips by ~0.03m.
            float maxAllowedDrop = (_archetype == EnemyArchetype.Crawler && !_hasDedicatedCrawlClip) ? 0.03f : 0f;
            float minLocalY = _initialVisualLocalPos.y - maxAllowedDrop;
            Vector3 lp = _visualRoot.localPosition;
            if (lp.y < minLocalY)
            {
                lp.y = minLocalY;
                _visualRoot.localPosition = lp;
            }
        }

        private void EnsureInitialized()
        {
            if (_state == null)
            {
                InitializeState();
            }
        }
    }
}
