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
        [SerializeField] private TextAsset _enemiesConfigJson;
        [SerializeField] private Transform _visualRoot;
        [SerializeField] private GameObject _firearmVisualModel;
        [SerializeField] private GameObject _meleeVisualModel;
        [SerializeField] private Animator _firearmAnimator;
        [SerializeField] private Animator _meleeAnimator;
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
        private readonly RaycastHit[] _losHitsBuffer = new RaycastHit[24];
        private float _nextNavMeshRebindTime;
        private const float NavMeshRebindRadiusMeters = 4.0f;
        private const float NavMeshRebindCooldownSeconds = 1.0f;
        private bool _isDeadCorpseSettling;
        private float _deadCorpseElapsed;
        private const float DeadCorpseFallDuration = 0.72f;

        private const float DefaultHitKnockbackMeters = 0.20f;
        private const float KnockbackDuration = 0.14f;
        private const float FlinchDuration = 0.16f;
        private const float MaxKnockbackImpulseMeters = 1.80f;
        private const float RaiderBulletTracerSpeedMps = 290f;
        private const float RaiderBulletTracerLengthMeters = 6.5f;
        private const float RaiderBulletTracerWidthMeters = 0.026f;

        public int RaiderId => _raiderId;
        public RaiderCombatStyle ActiveStyle => !IsAuthority ? _explicitStyle : (_state != null ? _state.Style : _explicitStyle);
        public RaiderAgentState State => _state;
        public NavMeshAgent NavAgent => _agent;
        public float DeadCorpseElapsed => _deadCorpseElapsed;
        public bool IsAlive => !IsAuthority ? !_clientReplicatedDead : (_state != null && !_state.IsDead);
        public Vector3 WorldPosition => transform.position;
        public Collider HeadCollider => _headHitboxCollider;
        public bool HasDedicatedHeadCollider => _headHitboxCollider != null && _headHitboxCollider.enabled;
        public Vector3 HeadWorldPosition => ComputeHeadHitboxWorldCenter();
        public float HeadHitRadiusMeters => CombatImpactRules.DefaultHeadRadiusMeters;
        public Vector3 LastShotMuzzlePosition { get; private set; }
        public Vector3 LastShotImpactPosition { get; private set; }
        public Vector3 LastKnockbackImpulse { get; private set; }
        public float FlinchRemaining => _flinchRemaining;
        public int RaiderVfxShotCount { get; private set; }
        public Animator ActiveAnimator => ActiveStyle == RaiderCombatStyle.FirearmLoud ? _firearmAnimator : _meleeAnimator;
        public Transform ActiveWeaponOriginAnchor => ActiveStyle == RaiderCombatStyle.FirearmLoud ? _firearmMuzzleAnchor : _meleeWeaponAnchor;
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
            _animPhase = _raiderId * 1.13f;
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

            _animPhase = _raiderId * 1.13f;
            _previousYawDegrees = transform.eulerAngles.y;
            InitializeState(_raiderId ^ 0x52414944);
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
                UpdateClientReplicatedPresentation(dt);
                return;
            }

            if (_state == null || _state.IsDead)
            {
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

                UpdateAnimatorLocomotion(0f, false, dt);
                UpdateTurnBanking(0f, dt);
                return;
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
                    if (HasActiveAnimator)
                    {
                        float lodSpeed = _agent != null && _agent.enabled ? _agent.velocity.magnitude : 0f;
                        UpdateAnimatorLocomotion(lodSpeed, false, dt);
                        UpdateTurnBanking(lodSpeed, dt);
                    }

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

            double simClock = _playerCombat.CombatState != null
                ? _playerCombat.CombatState.ElapsedTimeSeconds
                : _coordinator.CurrentRaidElapsedSeconds;

            RaiderTickDecision decision = _state.Tick(
                stepDt,
                simClock,
                new SimVector3(selfPos.x, selfPos.y, selfPos.z),
                new SimVector3(selfForward.x, 0f, selfForward.z),
                _candidatesBuffer,
                _coordinator.NoiseBus);

            ApplyNavigationDecision(decision);
            if (HasActiveAnimator)
            {
                float speed = _agent != null && _agent.enabled ? _agent.velocity.magnitude : 0f;
                bool aiming = decision.State == RaiderAiState.HoldDistance || decision.State == RaiderAiState.Engage;
                UpdateAnimatorLocomotion(speed, aiming, dt);
                UpdateTurnBanking(speed, dt);
            }
            else
            {
                UpdateProceduralMotion(dt, decision);
            }

            if (decision.ShouldAttackTarget)
            {
                ExecuteHostAttack(decision, selfPos);
            }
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
            Vector3 attackerWorldPos = transform.position - (horizDir * 2.0f);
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
                _visualRoot.localScale = _initialVisualScale;
                _visualRoot.localPosition = _initialVisualLocalPos;
                _visualRoot.localRotation = Quaternion.identity;
            }

            _animEventSeq = 0;
            _lastAnimEventKind = 0;
            _hasClientReplicaState = false;
            _lodTickAccumulator = 0f;
            _hasSnappedRoamWaypoint = false;
            _lastRawRoamWaypoint = Vector3.zero;
            _lastSnappedRoamWaypoint = Vector3.zero;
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
            ResetAnimatorInstance(_firearmAnimator);
            ResetAnimatorInstance(_meleeAnimator);
            ResolveHeadBones();
            SyncHeadHitboxTransform();

            _nextNavMeshRebindTime = 0f;
            if (_agent != null)
            {
                _agent.enabled = true;
                Vector3 targetSpawnPos = _spawnPosition;
                if (!_agent.isOnNavMesh)
                {
                    if (NavMesh.SamplePosition(_spawnPosition, out NavMeshHit spawnHit, NavMeshRebindRadiusMeters, NavMesh.AllAreas))
                    {
                        targetSpawnPos = spawnHit.position;
                        _agent.enabled = false;
                        transform.SetPositionAndRotation(targetSpawnPos, _spawnRotation);
                        _agent.enabled = true;
                    }
                    else
                    {
                        EnsureAgentBoundToNavMesh();
                    }
                }

                if (_agent.isOnNavMesh)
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
        }

        private void BuildHostileTargetCandidates(Vector3 selfPos)
        {
            _candidatesBuffer.Clear();
            _candidateZombiesBuffer.Clear();
            _squadTargetsBuffer.Clear();

            float playerSightMul = _coordinator != null && _coordinator.Atmosphere != null
                ? _coordinator.Atmosphere.EnemySightRangeMultiplier
                : 1.0f;
            float maxPlayerSight = (_state.Config.SightRangeMeters * Mathf.Max(0.25f, playerSightMul)) + 4f;
            float maxPlayerSightSq = maxPlayerSight * maxPlayerSight;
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
                Vector3 d = sq.Position - selfPos;
                d.y = 0f;
                bool hasLos = d.sqrMagnitude <= maxPlayerSightSq && CheckLineOfSight(selfPos, sq.Position, sq.Transform);
                float targetFootY = ResolveTargetFootY(sq.Position, sq.Transform);
                _candidatesBuffer.Add(new AiTargetCandidate(
                    i,
                    CombatFaction.Player,
                    new SimVector3(sq.Position.x, targetFootY, sq.Position.z),
                    true,
                    hasLos,
                    1.0f,
                    playerSightMul));
            }

            // 2. Living Zombie candidates (true 3-faction combat!)
            if (_coordinator != null)
            {
                IReadOnlyList<ZombieEnemyController> zombies = _coordinator.ActiveZombies;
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
                    if (dz.sqrMagnitude > maxSightSq)
                    {
                        continue;
                    }

                    bool hasLos = CheckLineOfSight(selfPos, zPos, z.transform);
                    _candidateZombiesBuffer.Add(z);
                    _candidatesBuffer.Add(new AiTargetCandidate(
                        z.EnemyId,
                        CombatFaction.Zombie,
                        new SimVector3(zPos.x, zPos.y, zPos.z),
                        true,
                        hasLos,
                        1.0f));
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

            if (decision.TargetFaction == CombatFaction.Player)
            {
                if (decision.TargetEntityId >= 0 && decision.TargetEntityId < _squadTargetsBuffer.Count)
                {
                    RaidGameCoordinator.SquadCombatTarget sqTarget = _squadTargetsBuffer[decision.TargetEntityId];
                    Vector3 targetPos = ResolveLosTargetPoint(sqTarget.Position, sqTarget.Transform);
                    Vector3 shotDir = (targetPos - origin).sqrMagnitude > 0.0001f
                        ? (targetPos - origin).normalized
                        : transform.forward;

                    if (decision.IsRangedShot)
                    {
                        TriggerAttackAnimation(true);
                        if (!HasUnobstructedRay(origin, targetPos, sqTarget.Transform, out RaycastHit wallHit, out bool hasWallHit))
                        {
                            Vector3 blockedPoint = hasWallHit ? wallHit.point : targetPos;
                            Vector3 blockedNormal = hasWallHit ? wallHit.normal : -shotDir;
                            CombatSurfaceType blockedSurface = hasWallHit
                                ? CombatSurfaceClassifier.Classify(wallHit.collider, wallHit.point)
                                : CombatSurfaceType.None;
                            PlayRaiderAttackVfxAndAudio(
                                origin,
                                shotDir,
                                blockedPoint,
                                blockedNormal,
                                blockedSurface,
                                CombatHitZone.Body,
                                isRanged: true,
                                isKill: false,
                                notifyNetwork: true);
                            return;
                        }
                    }
                    else
                    {
                        float targetFootY = ResolveTargetFootY(sqTarget.Position, sqTarget.Transform);
                        if (Mathf.Abs(targetFootY - selfPos.y) > RaiderAgentState.MaxMeleeVerticalDeltaMeters ||
                            !HasUnobstructedMeleePath(selfPos, sqTarget.Position, sqTarget.Transform))
                        {
                            return;
                        }

                        TriggerAttackAnimation(false);
                    }

                    _coordinator?.NotifySquadMemberAttackedByRaider(sqTarget.ClientId, decision.AttackDamage, decision.BleedChanceOnPlayerHit, _state.Style);
                    PlayRaiderAttackVfxAndAudio(
                        origin,
                        shotDir,
                        targetPos,
                        -shotDir,
                        CombatSurfaceType.Flesh,
                        CombatHitZone.Body,
                        decision.IsRangedShot,
                        isKill: false,
                        notifyNetwork: true);
                }

                return;
            }

            if (decision.TargetFaction == CombatFaction.Zombie)
            {
                ZombieEnemyController targetZombie = FindCandidateZombie(decision.TargetEntityId);
                if (targetZombie != null && targetZombie.IsAlive)
                {
                    Vector3 targetPos = targetZombie.WorldPosition + Vector3.up * 1.15f;
                    Vector3 shotDir = (targetPos - origin).sqrMagnitude > 0.0001f
                        ? (targetPos - origin).normalized
                        : transform.forward;

                    if (decision.IsRangedShot)
                    {
                        TriggerAttackAnimation(true);
                        if (!HasUnobstructedRay(origin, targetPos, targetZombie.transform, out RaycastHit wallHit, out bool hasWallHit))
                        {
                            Vector3 blockedPoint = hasWallHit ? wallHit.point : targetPos;
                            Vector3 blockedNormal = hasWallHit ? wallHit.normal : -shotDir;
                            CombatSurfaceType blockedSurface = hasWallHit
                                ? CombatSurfaceClassifier.Classify(wallHit.collider, wallHit.point)
                                : CombatSurfaceType.None;
                            PlayRaiderAttackVfxAndAudio(
                                origin,
                                shotDir,
                                blockedPoint,
                                blockedNormal,
                                blockedSurface,
                                CombatHitZone.Body,
                                isRanged: true,
                                isKill: false,
                                notifyNetwork: true);
                            return;
                        }
                    }
                    else
                    {
                        if (Mathf.Abs(targetZombie.WorldPosition.y - selfPos.y) > RaiderAgentState.MaxMeleeVerticalDeltaMeters ||
                            !HasUnobstructedMeleePath(selfPos, targetZombie.WorldPosition, targetZombie.transform))
                        {
                            return;
                        }

                        TriggerAttackAnimation(false);
                    }

                    float zombieKnockback = decision.IsRangedShot ? 0.36f : 0.42f;
                    bool targetKilled = targetZombie.ApplyHostDamage(
                        decision.AttackDamage,
                        targetPos,
                        shotDir,
                        zombieKnockback,
                        CombatHitZone.Body);
                    PlayRaiderAttackVfxAndAudio(
                        origin,
                        shotDir,
                        targetPos,
                        -shotDir,
                        CombatSurfaceType.Flesh,
                        CombatHitZone.Body,
                        decision.IsRangedShot,
                        targetKilled,
                        notifyNetwork: true);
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
            bool notifyNetwork)
        {
            Vector3 safeDir = shotDir.sqrMagnitude > 0.0001f ? shotDir.normalized : transform.forward;
            Vector3 safeNormal = impactNormal.sqrMagnitude > 0.0001f ? impactNormal.normalized : -safeDir;
            ZseCombatAndWorldVfx vfx = ZseCombatAndWorldVfx.FindOrResolve(ref _cachedVfx);
            ZseProceduralAudio audio = _coordinator != null ? _coordinator.ProceduralAudio : FindAnyObjectByType<ZseProceduralAudio>();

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
                CombatWeaponFeelProfile profile = CombatImpactRules.GetWeaponFeelProfile("gun_carbine_556", WeaponAttachmentFlags.None);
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
                        WeaponId = "gun_carbine_556",
                        Attachments = WeaponAttachmentFlags.None,
                        PelletCount = 1,
                        IsFirstPerson = false,
                        BarrelHeat01 = _barrelHeat01
                    });
                    vfx.SpawnWorldTracer(origin, impactPoint, "gun_carbine_556", WeaponAttachmentFlags.None, 1);
                    if (surfaceType != CombatSurfaceType.None)
                    {
                        vfx.PlayImpact(new CombatImpactEvent
                        {
                            HitPoint = impactPoint,
                            HitNormal = safeNormal,
                            AttackDirection = safeDir,
                            SurfaceType = surfaceType,
                            HitZone = hitZone,
                            WeaponId = "gun_carbine_556",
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

                audio?.PlayRaiderGunshot(origin);
                if (surfaceType != CombatSurfaceType.None)
                {
                    audio?.PlayWorldCombatImpact(surfaceType, hitZone, isMelee: false, impactPoint);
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
                        WeaponId = "melee_combat_knife",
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
            if (_agent == null || !_agent.enabled)
            {
                return false;
            }

            if (_agent.isOnNavMesh)
            {
                return true;
            }

            if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, NavMeshRebindRadiusMeters, NavMesh.AllAreas))
            {
                _agent.enabled = false;
                transform.position = hit.position;
                _agent.enabled = true;
                return _agent.isOnNavMesh;
            }

            return false;
        }

        private void ApplyNavigationDecision(RaiderTickDecision decision)
        {
            if (_agent == null || !_agent.enabled)
            {
                return;
            }

            if (!_agent.isOnNavMesh)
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
                    if (NavMesh.SamplePosition(rawDest, out NavMeshHit hit, RoamNavMeshSnapRadiusMeters, NavMesh.AllAreas))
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
                var dest = new Vector3(decision.TargetDestination.X, transform.position.y, decision.TargetDestination.Z);
                if (HorizontalDistSq(_agent.destination, dest) > 0.25f || !_agent.hasPath)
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
            float effectiveSight = _state != null ? _state.Config.SightRangeMeters * sightMul : 26.0f * sightMul;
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
                Physics.DefaultRaycastLayers,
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

        private void SpawnLootPouch()
        {
            _lootDroppedThisRaid = true;
            RaiderLootDropSpec drop = RaiderLootPlanner.RollDrop(_state.Style, _raiderId ^ _lastUsedSeed);

            var pouchGo = new GameObject($"RaiderLootPouch_{_raiderId}");
            Vector3 dropPos = transform.position + (transform.right * 0.45f) + (Vector3.up * 0.18f);
            pouchGo.transform.position = dropPos;

            // Stylized compact tactical pouch visual (clean ZSE leather/amber palette, no plaster normal map)
            GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = "PouchMesh";
            visual.transform.SetParent(pouchGo.transform, false);
            visual.transform.localScale = new Vector3(0.42f, 0.24f, 0.30f);
            Collider visCol = visual.GetComponent<Collider>();
            if (visCol != null)
            {
                Destroy(visCol);
            }

            Renderer r = visual.GetComponent<Renderer>();
            if (r != null)
            {
                if (_runtimePouchMaterial == null)
                {
                    Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
                    if (urpLit != null)
                    {
                        _runtimePouchMaterial = new Material(urpLit);
                        _runtimePouchMaterial.SetColor("_BaseColor", ZseArtPalette.QuarantineAmber);
                        _runtimePouchMaterial.SetFloat("_Smoothness", 0.25f);
                    }
                }

                if (_runtimePouchMaterial != null)
                {
                    r.sharedMaterial = _runtimePouchMaterial;
                }
            }

            LootContainerInteractable interactable = pouchGo.AddComponent<LootContainerInteractable>();
            int dropId = _coordinator != null ? _coordinator.AllocateNextDynamicDropId() : 0;
            // BUG-057: Raider drops use destroyOnLoot=true + unique dynamicDropId so Clients see & pick them up!
            interactable.ConfigureRuntimeDrop(
                drop.ContainerLabel,
                drop.ItemId,
                drop.Quantity,
                preferSecure: false,
                highlightRenderer: r,
                destroyOnLoot: true,
                dynamicDropId: dropId);
            _coordinator?.RegisterDynamicLootContainer(interactable);
            _coordinator?.NotifyDynamicDropSpawnedOnHost();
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

            _isDeadCorpseSettling = true;
            _deadCorpseElapsed = 0f;
            EnableSkinnedMeshOffscreenBounds();

            if (HasActiveAnimator)
            {
                ActiveAnimator.SetFloat(_hashSpeed, 0f);
                ActiveAnimator.SetBool(_hashIsAiming, false);
                ActiveAnimator.SetBool(_hashIsDead, true);
                RecordAnimEvent(3);
            }
            else if (_visualRoot != null)
            {
                EnemyCorpseGroundingHelper.ApplyDeadCorpseGrounding(
                    transform, _visualRoot, null, _initialVisualLocalPos,
                    DeadCorpseFallDuration, DeadCorpseFallDuration, _corpseGroundHitsBuffer);
            }
        }

        private void LateUpdate()
        {
            bool isDead = IsAuthority ? (_state != null && _state.IsDead) : _clientReplicatedDead;
            if (!isDead)
            {
                SyncHeadHitboxTransform();
                return;
            }

            if (!_isDeadCorpseSettling || _visualRoot == null)
            {
                return;
            }

            _deadCorpseElapsed += Time.deltaTime;
            float settleElapsed = HasActiveAnimator ? Mathf.Max(0f, _deadCorpseElapsed - 0.55f) : DeadCorpseFallDuration;
            EnemyCorpseGroundingHelper.ApplyDeadCorpseGrounding(
                transform,
                _visualRoot,
                HasActiveAnimator ? ActiveAnimator : null,
                _initialVisualLocalPos,
                settleElapsed,
                DeadCorpseFallDuration,
                _corpseGroundHitsBuffer);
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
                _bodyCollider.radius = 0.30f;
                _bodyCollider.height = 1.46f;
                _bodyCollider.center = new Vector3(0f, 0.73f, 0f);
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
            _headHitboxCollider.radius = CombatImpactRules.DefaultHeadRadiusMeters;
            SyncHeadHitboxTransform();
            _colliders = GetComponentsInChildren<Collider>(includeInactive: true);
        }

        private void SyncHeadHitboxTransform()
        {
            if (_headHitboxCollider == null)
            {
                return;
            }

            Transform ht = _headHitboxCollider.transform;
            ht.localScale = Vector3.one;
            ht.position = ComputeHeadHitboxWorldCenter();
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

            ActiveAnimator.SetFloat(_hashSpeed, _smoothedSpeed, 0.12f, dt);
            ActiveAnimator.SetFloat(_hashMoveAnimSpeed, _currentMoveAnimSpeed);
            ActiveAnimator.SetBool(_hashIsAiming, isAiming);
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
                anim.Rebind();
                anim.SetBool(_hashIsDead, false);
                anim.SetBool(_hashIsAiming, false);
                anim.SetFloat(_hashSpeed, 0f);
                anim.SetFloat(_hashMoveAnimSpeed, 1f);
                anim.ResetTrigger(_hashFire);
                anim.ResetTrigger(_hashAttackMelee);
                anim.ResetTrigger(_hashHit);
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
                            notifyNetwork: false);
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
            }
        }

        private void UpdateClientReplicatedPresentation(float dt)
        {
            if (!_hasClientReplicaState)
            {
                return;
            }

            float blend = 1f - Mathf.Exp(-12f * dt);
            transform.position = Vector3.Lerp(transform.position, _clientTargetPos, blend);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, _clientTargetYaw, 0f), blend);

            if (!_clientReplicatedDead)
            {
                UpdateAnimatorLocomotion(_clientReplicatedSpeed, _clientReplicatedAiming, dt);
                UpdateTurnBanking(_clientReplicatedSpeed, dt);
            }
        }

        private void InitializeState(int seed)
        {
            _lastUsedSeed = seed;
            _enemiesConfig = JsonConfigLoader.LoadEnemies(_enemiesConfigJson);
            RaiderCombatStyle chosenStyle = _useRandomStyleFromSeed
                ? RaiderStyleSelector.SelectStyle(seed, _enemiesConfig.RaiderFirearmStyleProbability)
                : _explicitStyle;

            RaiderStyleConfig styleCfg = _enemiesConfig.GetRaider(chosenStyle);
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
                Transform f = _visualRoot.Find("Char_Raider_Firearm");
                if (f != null) _firearmVisualModel = f.gameObject;
            }

            if (_meleeVisualModel == null && _visualRoot != null)
            {
                Transform m = _visualRoot.Find("Char_Raider_Melee");
                if (m != null) _meleeVisualModel = m.gameObject;
            }

            if (_firearmAnimator == null && _firearmVisualModel != null)
            {
                _firearmAnimator = _firearmVisualModel.GetComponentInChildren<Animator>(includeInactive: true);
            }

            if (_meleeAnimator == null && _meleeVisualModel != null)
            {
                _meleeAnimator = _meleeVisualModel.GetComponentInChildren<Animator>(includeInactive: true);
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
        }

        private void ApplyStyleModelVisibility(bool isFirearm)
        {
            if (_firearmVisualModel != null) _firearmVisualModel.SetActive(isFirearm);
            if (_meleeVisualModel != null) _meleeVisualModel.SetActive(!isFirearm);
            if (_visualRoot != null)
            {
                _visualRenderers = _visualRoot.GetComponentsInChildren<Renderer>(includeInactive: true);
            }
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

        private Material _runtimePouchMaterial;

        private void OnDestroy()
        {
            _tracerPresenter.Dispose();

            if (_runtimePouchMaterial != null)
            {
                Destroy(_runtimePouchMaterial);
                _runtimePouchMaterial = null;
            }
        }
    }
}
