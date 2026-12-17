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
        private RaidGameCoordinator _coordinator;
        private PlayerCombatBridge _playerCombat;
        private RaiderAgentState _state;
        private EnemiesConfig _enemiesConfig;
        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;
        private Vector3 _initialVisualScale = Vector3.one;
        private Vector3 _initialVisualLocalPos = Vector3.zero;
        private Renderer[] _visualRenderers;
        private MaterialPropertyBlock _hitPropBlock;
        private float _hitFlashRemaining;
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
        private readonly List<AiTargetCandidate> _candidatesBuffer = new List<AiTargetCandidate>(16);
        private readonly List<ZombieEnemyController> _candidateZombiesBuffer = new List<ZombieEnemyController>(16);
        private readonly List<RaidGameCoordinator.SquadCombatTarget> _squadTargetsBuffer = new List<RaidGameCoordinator.SquadCombatTarget>(4);
        private readonly RaycastHit[] _corpseGroundHitsBuffer = new RaycastHit[4];
        private bool _isDeadCorpseSettling;
        private float _deadCorpseElapsed;
        private const float DeadCorpseFallDuration = 0.72f;

        private const float HitFlashDuration = 0.16f;
        private const float TracerDuration = 0.09f;

        public int RaiderId => _raiderId;
        public RaiderCombatStyle ActiveStyle => !IsAuthority ? _explicitStyle : (_state != null ? _state.Style : _explicitStyle);
        public RaiderAgentState State => _state;
        public NavMeshAgent NavAgent => _agent;
        public float DeadCorpseElapsed => _deadCorpseElapsed;
        public bool IsAlive => !IsAuthority ? !_clientReplicatedDead : (_state != null && !_state.IsDead);
        public Vector3 WorldPosition => transform.position;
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

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _colliders = GetComponentsInChildren<Collider>(includeInactive: true);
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

            _hitPropBlock = new MaterialPropertyBlock();
            _animPhase = _raiderId * 1.13f;
            _previousYawDegrees = transform.eulerAngles.y;
            InitializeState(_raiderId ^ 0x52414944);
        }

        private void Start()
        {
            _coordinator = FindAnyObjectByType<RaidGameCoordinator>();
            _playerCombat = FindAnyObjectByType<PlayerCombatBridge>();
        }

        private void Update()
        {
            UpdateHitFlash(Time.deltaTime);

            _tracerPresenter.Tick(Time.deltaTime);

            if (!IsAuthority)
            {
                UpdateClientReplicatedPresentation(Time.deltaTime);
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

                UpdateAnimatorLocomotion(0f, false, Time.deltaTime);
                UpdateTurnBanking(0f, Time.deltaTime);
                return;
            }

            Vector3 selfPos = transform.position;
            Vector3 selfForward = transform.forward;
            BuildHostileTargetCandidates(selfPos);

            double simClock = _playerCombat.CombatState != null
                ? _playerCombat.CombatState.ElapsedTimeSeconds
                : _coordinator.CurrentRaidElapsedSeconds;

            RaiderTickDecision decision = _state.Tick(
                Time.deltaTime,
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
                UpdateAnimatorLocomotion(speed, aiming, Time.deltaTime);
                UpdateTurnBanking(speed, Time.deltaTime);
            }
            else
            {
                UpdateProceduralMotion(Time.deltaTime, decision);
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
            Vector3 attackerWorldPos,
            CombatFaction attackerFaction,
            int attackerEntityId)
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
                ClearHitFlash();
                EnterDeadPresentation();
                if (_dropLootOnDeath && !_lootDroppedThisRaid)
                {
                    SpawnLootPouch();
                }
            }
            else
            {
                TriggerHitFlash();
            }

            return killed;
        }

        public void ResetForNewRaid(int? explicitSeed = null)
        {
            _lootDroppedThisRaid = false;
            int seed = explicitSeed ?? unchecked((_raiderId * 7919) ^ Environment.TickCount);
            InitializeState(seed);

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
                ClearHitFlash();
                _visualRoot.localScale = _initialVisualScale;
                _visualRoot.localPosition = _initialVisualLocalPos;
                _visualRoot.localRotation = Quaternion.identity;
            }

            _animEventSeq = 0;
            _lastAnimEventKind = 0;
            _hasClientReplicaState = false;
            _smoothedSpeed = 0f;
            _currentMoveAnimSpeed = 1f;
            _smoothedBankDegrees = 0f;
            _previousYawDegrees = _spawnRotation.eulerAngles.y;
            _isDeadCorpseSettling = false;
            _deadCorpseElapsed = 0f;
            ResetAnimatorInstance(_firearmAnimator);
            ResetAnimatorInstance(_meleeAnimator);

            if (_agent != null)
            {
                _agent.enabled = true;
                if (_agent.isOnNavMesh)
                {
                    _agent.Warp(_spawnPosition);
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
                _candidatesBuffer.Add(new AiTargetCandidate(
                    i,
                    CombatFaction.Player,
                    new SimVector3(sq.Position.x, sq.Position.y, sq.Position.z),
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
            Transform weaponAnchor = ActiveWeaponOriginAnchor;
            Vector3 origin = weaponAnchor != null
                ? weaponAnchor.position
                : (selfPos + (Vector3.up * (_eyeHeight - 0.12f)) + (transform.forward * 0.45f));

            TriggerAttackAnimation(decision.IsRangedShot);

            if (decision.TargetFaction == CombatFaction.Player)
            {
                if (decision.TargetEntityId >= 0 && decision.TargetEntityId < _squadTargetsBuffer.Count)
                {
                    RaidGameCoordinator.SquadCombatTarget sqTarget = _squadTargetsBuffer[decision.TargetEntityId];
                    Vector3 targetPos = sqTarget.Position + Vector3.up * 1.15f;
                    _coordinator?.NotifySquadMemberAttackedByRaider(sqTarget.ClientId, decision.AttackDamage, decision.BleedChanceOnPlayerHit, _state.Style);
                    ShowAttackVisualAndAudio(origin, targetPos, decision.IsRangedShot);
                }

                return;
            }

            if (decision.TargetFaction == CombatFaction.Zombie)
            {
                ZombieEnemyController targetZombie = FindCandidateZombie(decision.TargetEntityId);
                if (targetZombie != null && targetZombie.IsAlive)
                {
                    Vector3 targetPos = targetZombie.WorldPosition + Vector3.up * 1.15f;
                    targetZombie.ApplyHostDamage(decision.AttackDamage, targetPos, selfPos);
                    ShowAttackVisualAndAudio(origin, targetPos, decision.IsRangedShot);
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

        private void ShowAttackVisualAndAudio(Vector3 start, Vector3 end, bool isRanged)
        {
            if (isRanged)
            {
                ShowTracer(start, end, new Color(1.0f, 0.72f, 0.25f, 1.0f), 0.036f);
                _coordinator?.ProceduralAudio?.PlayRaiderGunshot();
            }
            else
            {
                ShowTracer(start, end, new Color(0.85f, 0.88f, 0.92f, 0.9f), 0.07f);
                _coordinator?.ProceduralAudio?.PlayRaiderMelee();
            }
        }

        private void ApplyNavigationDecision(RaiderTickDecision decision)
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
            {
                return;
            }

            if (decision.State == RaiderAiState.Dead)
            {
                _agent.isStopped = true;
                return;
            }

            if (decision.DesiredMoveSpeed <= 0.05f)
            {
                _agent.isStopped = true;
            }
            else
            {
                _agent.isStopped = false;
                _agent.speed = decision.DesiredMoveSpeed;
                var dest = new Vector3(decision.TargetDestination.X, transform.position.y, decision.TargetDestination.Z);
                if ((_agent.destination - dest).sqrMagnitude > 0.25f || !_agent.hasPath)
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

        private bool CheckLineOfSight(Vector3 selfPos, Vector3 targetPos, Transform targetTransform)
        {
            float sightMul = _coordinator != null && _coordinator.Atmosphere != null
                ? _coordinator.Atmosphere.EnemySightRangeMultiplier
                : 1.0f;
            float effectiveSight = _state.Config.SightRangeMeters * sightMul;
            Vector3 flatDelta = targetPos - selfPos;
            flatDelta.y = 0f;
            if (flatDelta.sqrMagnitude > effectiveSight * effectiveSight)
            {
                return false;
            }

            Vector3 eyeOrigin = selfPos + (Vector3.up * _eyeHeight);
            Vector3 targetPoint = targetPos + (Vector3.up * 1.15f);
            Vector3 dir = targetPoint - eyeOrigin;
            float dist = dir.magnitude;
            if (dist <= 0.15f)
            {
                return true;
            }

            if (Physics.Raycast(eyeOrigin, dir / dist, out RaycastHit hit, dist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform == transform || hit.transform.IsChildOf(transform))
                {
                    return true;
                }

                if (targetTransform != null &&
                    (hit.transform == targetTransform || hit.transform.IsChildOf(targetTransform)))
                {
                    return true;
                }

                return false;
            }

            return true;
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
            if (!isDead || !_isDeadCorpseSettling || _visualRoot == null)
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
            if (_visualRoot == null || _hitFlashRemaining > 0f || _state == null || _state.IsDead)
            {
                return;
            }

            float speed = _agent != null && _agent.enabled ? _agent.velocity.magnitude : 0f;
            if (speed > 0.15f)
            {
                float cadence = _state.Style == RaiderCombatStyle.MeleeStealth ? 9.5f : 7.5f;
                _animPhase += dt * cadence;
                float bob = Mathf.Abs(Mathf.Sin(_animPhase)) * 0.055f;
                float sway = Mathf.Sin(_animPhase) * 3.8f;
                _visualRoot.localPosition = _initialVisualLocalPos + new Vector3(0f, bob, 0f);
                _visualRoot.localRotation = Quaternion.Euler(2.5f, 0f, sway);
            }
            else
            {
                _animPhase += dt * 2.1f;
                float breathe = Mathf.Sin(_animPhase) * 0.012f;
                float lean = decision.State == RaiderAiState.HoldDistance ? 3.0f : 0f;
                _visualRoot.localPosition = _initialVisualLocalPos + new Vector3(0f, breathe, 0f);
                _visualRoot.localRotation = Quaternion.Euler(lean, 0f, 0f);
            }
        }

        private void TriggerHitFlash()
        {
            _hitFlashRemaining = HitFlashDuration;
            ApplyHitColor(new Color(1.0f, 0.85f, 0.78f, 1f));
            if (HasActiveAnimator)
            {
                ActiveAnimator.SetTrigger(_hashHit);
                RecordAnimEvent(2);
            }
            else if (_visualRoot != null)
            {
                _visualRoot.localRotation = Quaternion.Euler(-11f, 0f, 0f);
            }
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
            if (_visualRoot == null || _hitFlashRemaining > 0f || !HasActiveAnimator)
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
            _visualRoot.localRotation = Quaternion.Euler(0f, 0f, _smoothedBankDegrees);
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

                    // BUG-063: Replicate muzzle tracer & shot audio on Co-op clients
                    Vector3 muzzleOrigin = ActiveWeaponOriginAnchor != null
                        ? ActiveWeaponOriginAnchor.position
                        : transform.position + (Vector3.up * 1.42f) + (transform.forward * 0.45f);
                    Vector3 tracerEnd = muzzleOrigin + (transform.forward * 28f);
                    ShowTracer(muzzleOrigin, tracerEnd, new Color(1.0f, 0.72f, 0.25f, 1.0f), 0.036f);
                    ZseProceduralAudio audio = _coordinator != null ? _coordinator.ProceduralAudio : FindAnyObjectByType<ZseProceduralAudio>();
                    audio?.PlayRaiderGunshot(transform.position);
                }
                else if (eventKind == 4)
                {
                    if (HasActiveAnimator)
                    {
                        ActiveAnimator.SetTrigger(_hashAttackMelee);
                    }

                    Vector3 swingOrigin = ActiveWeaponOriginAnchor != null
                        ? ActiveWeaponOriginAnchor.position
                        : transform.position + (Vector3.up * 1.25f) + (transform.forward * 0.35f);
                    ShowTracer(swingOrigin, swingOrigin + (transform.forward * 1.6f), new Color(0.85f, 0.88f, 0.92f, 0.9f), 0.07f);
                    ZseProceduralAudio audio = _coordinator != null ? _coordinator.ProceduralAudio : FindAnyObjectByType<ZseProceduralAudio>();
                    audio?.PlayRaiderMelee(transform.position);
                }
                else if (eventKind == 2)
                {
                    TriggerHitFlash();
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

        private void UpdateHitFlash(float dt)
        {
            if (_hitFlashRemaining <= 0f) return;
            _hitFlashRemaining = Mathf.Max(0f, _hitFlashRemaining - dt);
            if (_hitFlashRemaining <= 0f)
            {
                ClearHitFlash();
            }
        }

        private void ClearHitFlash()
        {
            _hitFlashRemaining = 0f;
            EnemyHitFlashHelper.ClearFlash(_visualRenderers);

            if (_visualRoot != null && (_state == null || !_state.IsDead))
            {
                _visualRoot.localRotation = Quaternion.identity;
            }
        }

        private void ApplyHitColor(Color flashColor)
        {
            EnemyHitFlashHelper.ApplyFlash(_visualRenderers, ref _hitPropBlock, flashColor);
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

            if (_firearmMuzzleAnchor == null && _firearmVisualModel != null)
            {
                _firearmMuzzleAnchor = FindNamedDescendant(_firearmVisualModel.transform, "MuzzleAnchor")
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

        private void ShowTracer(Vector3 start, Vector3 end, Color color, float width)
        {
            _tracerPresenter.Show(transform, start, end, color, width, TracerDuration);
        }
    }
}
