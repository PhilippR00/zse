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
        private RaidGameCoordinator _coordinator;
        private PlayerCombatBridge _playerCombat;
        private EnemyAgentState _state;
        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;
        private Vector3 _initialVisualScale = Vector3.one;
        private Vector3 _initialVisualLocalPos = Vector3.zero;
        private Renderer[] _visualRenderers;
        private Color[] _baseColors;
        private MaterialPropertyBlock _hitPropBlock;
        private float _hitFlashRemaining;
        private float _animPhase;
        private int _hashSpeed;
        private int _hashIsChasing;
        private int _hashAttack;
        private int _hashHit;
        private int _hashIsDead;
        private byte _animEventSeq;
        private byte _lastAnimEventKind;
        private byte _lastAppliedClientEventSeq;
        private bool _hasClientReplicaState;
        private Vector3 _clientTargetPos;
        private float _clientTargetYaw;
        private float _clientReplicatedSpeed;
        private bool _clientReplicatedChasing;
        private bool _clientReplicatedDead;
        private const float HitFlashDuration = 0.16f;
        private readonly List<AiTargetCandidate> _hostileTargetsBuffer = new List<AiTargetCandidate>(12);
        private readonly List<RaiderEnemyController> _candidateRaidersBuffer = new List<RaiderEnemyController>(12);

        public int EnemyId => _enemyId;
        public EnemyArchetype Archetype => _archetype;
        public Animator CharacterAnimator => _animator;
        public bool HasValidHumanoidAnimator => _animator != null && _animator.avatar != null && _animator.avatar.isValid && _animator.avatar.isHuman;
        public bool HasActiveAnimator => _animator != null && _animator.isActiveAndEnabled && _animator.runtimeAnimatorController != null;
        public byte CurrentAnimEventSeq => _animEventSeq;
        public byte LastAnimEventKind => _lastAnimEventKind;
        public float CurrentMoveSpeed => _agent != null && _agent.enabled ? _agent.velocity.magnitude : 0f;
        public bool IsChasingOrAttacking => _state != null && (_state.State == EnemyAiState.Chase || _state.State == EnemyAiState.Attack);

        public void ConfigureDynamicEnemyId(int enemyId)
        {
            _enemyId = enemyId;
            _animPhase = _enemyId * 1.37f;
            if (_state != null)
            {
                Vector3 pos = transform.position;
                _spawnPosition = pos;
                _state = new EnemyAgentState(_enemyId, _state.Config, new SimVector3(pos.x, pos.y, pos.z));
            }
        }
        public EnemyAgentState State => _state;
        public NavMeshAgent NavAgent => _agent;
        public bool IsAlive => _state != null && !_state.IsDead;
        public Vector3 WorldPosition => transform.position;

        public bool IsAuthority
        {
            get
            {
                NetworkManager nm = NetworkManager.Singleton;
                return nm == null || !nm.IsListening || nm.IsServer;
            }
        }

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _colliders = GetComponentsInChildren<Collider>(includeInactive: true);
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;

            if (_visualRoot != null)
            {
                _initialVisualScale = _visualRoot.localScale;
                _initialVisualLocalPos = _visualRoot.localPosition;
                _visualRenderers = _visualRoot.GetComponentsInChildren<Renderer>(includeInactive: true);
                _baseColors = new Color[_visualRenderers.Length];
                for (int i = 0; i < _visualRenderers.Length; i++)
                {
                    Material shared = _visualRenderers[i] != null ? _visualRenderers[i].sharedMaterial : null;
                    _baseColors[i] = shared != null && shared.HasProperty("_BaseColor")
                        ? shared.GetColor("_BaseColor")
                        : ZseArtPalette.WeatheredPlaster;
                }
            }

            _hashSpeed = Animator.StringToHash("Speed");
            _hashIsChasing = Animator.StringToHash("IsChasing");
            _hashAttack = Animator.StringToHash("Attack");
            _hashHit = Animator.StringToHash("Hit");
            _hashIsDead = Animator.StringToHash("IsDead");

            if (_animator == null)
            {
                _animator = _visualRoot != null
                    ? _visualRoot.GetComponentInChildren<Animator>(includeInactive: true)
                    : GetComponentInChildren<Animator>(includeInactive: true);
            }

            if (_animator != null)
            {
                _animator.applyRootMotion = false;
            }

            _hitPropBlock = new MaterialPropertyBlock();
            _animPhase = _enemyId * 1.37f;
            InitializeState();
        }

        private void Start()
        {
            _coordinator = FindAnyObjectByType<RaidGameCoordinator>();
            _playerCombat = FindAnyObjectByType<PlayerCombatBridge>();
        }

        private void Update()
        {
            UpdateHitFlash(Time.deltaTime);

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

                UpdateAnimatorLocomotion(0f, false);
                return;
            }

            Vector3 selfPos = transform.position;
            Vector3 selfForward = transform.forward;
            BuildHostileTargets(selfPos, out bool playerAlive);

            double simClock = _playerCombat.CombatState != null
                ? _playerCombat.CombatState.ElapsedTimeSeconds
                : _coordinator.CurrentRaidElapsedSeconds;

            EnemyTickDecision decision = _state.TickMultiTarget(
                Time.deltaTime,
                simClock,
                new SimVector3(selfPos.x, selfPos.y, selfPos.z),
                new SimVector3(selfForward.x, 0f, selfForward.z),
                _hostileTargetsBuffer,
                _coordinator.NoiseBus);

            ApplyNavigationDecision(decision);
            if (HasActiveAnimator)
            {
                float speed = _agent != null && _agent.enabled ? _agent.velocity.magnitude : 0f;
                bool chasing = decision.State == EnemyAiState.Chase || decision.State == EnemyAiState.Attack;
                UpdateAnimatorLocomotion(speed, chasing);
            }
            else
            {
                UpdateProceduralLocomotionMotion(Time.deltaTime);
            }

            if (decision.ShouldAttackPlayer && playerAlive)
            {
                TriggerAttackAnimation();
                _playerCombat.RequestApplyDamage(decision.AttackDamage);
                _coordinator.NotifyPlayerBitten(decision.InfectionChance, _archetype);
            }
            else if (decision.ShouldAttackRaider)
            {
                RaiderEnemyController raider = FindCandidateRaider(decision.TargetEntityId);
                if (raider != null && raider.IsAlive)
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
        }

        public bool ApplyHostDamage(int damage, Vector3 hitPoint)
        {
            Vector3 attackerPos = _playerCombat != null ? _playerCombat.transform.position : hitPoint;
            return ApplyHostDamage(damage, hitPoint, attackerPos);
        }

        public bool ApplyHostDamage(int damage, Vector3 hitPoint, Vector3 attackerWorldPos)
        {
            if (!IsAuthority || _state == null || _state.IsDead)
            {
                return false;
            }

            bool killed = _state.ApplyDamage(damage, new SimVector3(attackerWorldPos.x, attackerWorldPos.y, attackerWorldPos.z));

            if (killed)
            {
                ClearHitFlash();
                EnterDeadPresentation();
            }
            else
            {
                TriggerHitFlash();
            }

            return killed;
        }

        public void ResetForNewRaid()
        {
            EnsureInitialized();
            _state.Reset();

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
            if (HasActiveAnimator)
            {
                _animator.Rebind();
                _animator.SetBool(_hashIsDead, false);
                _animator.SetBool(_hashIsChasing, false);
                _animator.SetFloat(_hashSpeed, 0f);
                _animator.ResetTrigger(_hashAttack);
                _animator.ResetTrigger(_hashHit);
                _animator.Update(0f);
            }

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

        private void ApplyNavigationDecision(EnemyTickDecision decision)
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
            {
                return;
            }

            if (decision.State == EnemyAiState.Dead)
            {
                _agent.isStopped = true;
                return;
            }

            _agent.isStopped = false;
            _agent.speed = decision.DesiredMoveSpeed;

            var dest = new Vector3(decision.TargetDestination.X, transform.position.y, decision.TargetDestination.Z);
            if ((_agent.destination - dest).sqrMagnitude > 0.16f || !_agent.hasPath)
            {
                _agent.SetDestination(dest);
            }
        }

        private void BuildHostileTargets(Vector3 selfPos, out bool playerAlive)
        {
            _hostileTargetsBuffer.Clear();
            _candidateRaidersBuffer.Clear();

            playerAlive = _playerCombat != null && _playerCombat.CombatState != null && !_playerCombat.CombatState.IsDead;
            if (playerAlive)
            {
                Vector3 playerPos = _playerCombat.transform.position;
                float playerSightMul = _coordinator != null && _coordinator.Atmosphere != null
                    ? _coordinator.Atmosphere.EnemySightRangeMultiplier
                    : 1.0f;
                bool hasLos = CheckLineOfSight(selfPos, playerPos, _playerCombat.transform);
                _hostileTargetsBuffer.Add(new AiTargetCandidate(
                    0,
                    CombatFaction.Player,
                    new SimVector3(playerPos.x, playerPos.y, playerPos.z),
                    true,
                    hasLos,
                    1.0f,
                    playerSightMul));
            }

            if (_coordinator != null)
            {
                IReadOnlyList<RaiderEnemyController> raiders = _coordinator.ActiveRaiders;
                float sightRange = _state.Config.SightRangeMeters + 3f;
                float maxRangeSq = sightRange * sightRange;
                for (int i = 0; i < raiders.Count; i++)
                {
                    RaiderEnemyController r = raiders[i];
                    if (r == null || !r.isActiveAndEnabled || !r.IsAlive)
                    {
                        continue;
                    }

                    Vector3 rPos = r.WorldPosition;
                    Vector3 d = rPos - selfPos;
                    d.y = 0f;
                    if (d.sqrMagnitude > maxRangeSq)
                    {
                        continue;
                    }

                    bool hasLos = CheckLineOfSight(selfPos, rPos, r.transform);
                    _candidateRaidersBuffer.Add(r);
                    _hostileTargetsBuffer.Add(new AiTargetCandidate(
                        r.RaiderId,
                        CombatFaction.Raider,
                        new SimVector3(rPos.x, rPos.y, rPos.z),
                        true,
                        hasLos));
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

        private bool CheckLineOfSight(Vector3 selfPos, Vector3 targetPos, Transform targetTransform)
        {
            float sightMul = _coordinator != null && _coordinator.Atmosphere != null
                ? _coordinator.Atmosphere.EnemySightRangeMultiplier
                : 1.0f;
            float effectiveSight = _state.Config.SightRangeMeters * sightMul;
            float sqrRange = effectiveSight * effectiveSight;
            Vector3 flatDelta = targetPos - selfPos;
            flatDelta.y = 0f;
            if (flatDelta.sqrMagnitude > sqrRange)
            {
                return false;
            }

            Vector3 eyeOrigin = selfPos + (Vector3.up * _eyeHeight);
            Vector3 targetPoint = targetPos + (Vector3.up * 1.1f);
            Vector3 dir = targetPoint - eyeOrigin;
            float dist = dir.magnitude;
            if (dist <= 0.1f)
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

            if (HasActiveAnimator)
            {
                _animator.SetFloat(_hashSpeed, 0f);
                _animator.SetBool(_hashIsChasing, false);
                _animator.SetBool(_hashIsDead, true);
                RecordAnimEvent(3);
            }
            else if (_visualRoot != null)
            {
                _visualRoot.localRotation = Quaternion.Euler(85f, 0f, 0f);
                _visualRoot.localPosition = new Vector3(0f, 0.22f, 0f);
            }
        }

        private void TriggerHitFlash()
        {
            _hitFlashRemaining = HitFlashDuration;
            ApplyHitColor(new Color(1.0f, 0.88f, 0.82f, 1f));
            if (HasActiveAnimator)
            {
                _animator.SetTrigger(_hashHit);
                RecordAnimEvent(2);
            }
            else if (_visualRoot != null)
            {
                _visualRoot.localRotation = Quaternion.Euler(-14f, 0f, 0f);
            }
        }

        private void TriggerAttackAnimation()
        {
            if (HasActiveAnimator)
            {
                _animator.SetTrigger(_hashAttack);
            }

            RecordAnimEvent(1);
        }

        private void UpdateAnimatorLocomotion(float speed, bool isChasing)
        {
            if (!HasActiveAnimator)
            {
                return;
            }

            _animator.SetFloat(_hashSpeed, speed);
            _animator.SetBool(_hashIsChasing, isChasing);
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
                EnterDeadPresentation();
            }
            else if (!isDead && _clientReplicatedDead)
            {
                _clientReplicatedDead = false;
                if (HasActiveAnimator)
                {
                    _animator.SetBool(_hashIsDead, false);
                }
            }

            if (!isDead && eventSeq != _lastAppliedClientEventSeq)
            {
                _lastAppliedClientEventSeq = eventSeq;
                if (eventKind == 1 && HasActiveAnimator)
                {
                    _animator.SetTrigger(_hashAttack);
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
                UpdateAnimatorLocomotion(_clientReplicatedSpeed, _clientReplicatedChasing);
            }
        }

        private void UpdateHitFlash(float dt)
        {
            if (_hitFlashRemaining <= 0f)
            {
                return;
            }

            _hitFlashRemaining = Mathf.Max(0f, _hitFlashRemaining - dt);
            if (_hitFlashRemaining <= 0f)
            {
                ClearHitFlash();
            }
        }

        private void UpdateProceduralLocomotionMotion(float dt)
        {
            if (_visualRoot == null || _hitFlashRemaining > 0f || _state == null || _state.IsDead)
            {
                return;
            }

            float speed = _agent != null && _agent.enabled ? _agent.velocity.magnitude : 0f;
            bool isRunner = _archetype == EnemyArchetype.Runner;

            if (speed > 0.15f)
            {
                float cadence = isRunner ? 11.5f : 5.2f;
                _animPhase += dt * cadence;
                float bob = Mathf.Abs(Mathf.Sin(_animPhase)) * (isRunner ? 0.085f : 0.055f);
                float roll = Mathf.Sin(_animPhase) * (isRunner ? 7.5f : 9.5f);
                float pitch = isRunner ? (8.5f + Mathf.Cos(_animPhase * 2f) * 3.0f) : (3.5f + Mathf.Sin(_animPhase * 0.5f) * 2.5f);
                _visualRoot.localPosition = _initialVisualLocalPos + new Vector3(0f, bob, 0f);
                _visualRoot.localRotation = Quaternion.Euler(pitch, Mathf.Sin(_animPhase) * 4.0f, roll);
            }
            else
            {
                _animPhase += dt * 1.8f;
                float breathe = Mathf.Sin(_animPhase) * 0.018f;
                float sway = Mathf.Cos(_animPhase * 0.7f) * 2.2f;
                _visualRoot.localPosition = _initialVisualLocalPos + new Vector3(0f, breathe, 0f);
                _visualRoot.localRotation = Quaternion.Euler(0f, 0f, sway);
            }
        }

        private void ClearHitFlash()
        {
            _hitFlashRemaining = 0f;
            if (_visualRenderers != null && _baseColors != null)
            {
                for (int i = 0; i < _visualRenderers.Length; i++)
                {
                    if (_visualRenderers[i] != null)
                    {
                        _visualRenderers[i].SetPropertyBlock(null);
                    }
                }
            }

            if (_visualRoot != null && (_state == null || !_state.IsDead))
            {
                _visualRoot.localRotation = Quaternion.identity;
            }
        }

        private void ApplyHitColor(Color flashColor)
        {
            if (_visualRenderers == null || _hitPropBlock == null)
            {
                return;
            }

            for (int i = 0; i < _visualRenderers.Length; i++)
            {
                Renderer r = _visualRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_hitPropBlock);
                _hitPropBlock.SetColor("_BaseColor", flashColor);
                r.SetPropertyBlock(_hitPropBlock);
            }
        }

        private void InitializeState()
        {
            EnemiesConfig enemiesCfg = JsonConfigLoader.LoadEnemies(_enemiesConfigJson);
            EnemyArchetypeConfig archetypeCfg = enemiesCfg.Get(_archetype);
            _state = new EnemyAgentState(_enemyId, archetypeCfg, new SimVector3(_spawnPosition.x, _spawnPosition.y, _spawnPosition.z));

            if (_agent != null)
            {
                _agent.speed = archetypeCfg.PatrolSpeed;
                _agent.stoppingDistance = Mathf.Max(1.0f, archetypeCfg.AttackRangeMeters - 0.35f);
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
