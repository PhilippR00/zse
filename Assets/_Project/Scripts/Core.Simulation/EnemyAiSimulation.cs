using System;

namespace ZSE.Core.Simulation
{
    public enum EnemyArchetype
    {
        Walker = 0,
        Runner = 1
    }

    public enum EnemyAiState
    {
        IdlePatrol = 0,
        InvestigateNoise = 1,
        Chase = 2,
        Attack = 3,
        Dead = 4
    }

    [Serializable]
    public sealed class EnemyArchetypeConfigData
    {
        public string archetype = "Walker";
        public string displayName = "Walker";
        public int maxHp = 95;
        public float patrolSpeed = 1.1f;
        public float chaseSpeed = 1.85f;
        public float sightRangeMeters = 14.0f;
        public float sightHalfAngleDegrees = 58.0f;
        public float hearingMultiplier = 1.0f;
        public float attackRangeMeters = 1.85f;
        public int attackDamage = 18;
        public float attackCooldownSeconds = 1.4f;
        public float loseSightGraceSeconds = 4.0f;
        public float investigateTimeoutSeconds = 8.0f;
        public float infectionChanceOnHit = 0.30f;
    }

    public readonly struct AiTargetCandidate
    {
        public int TargetId { get; }
        public CombatFaction Faction { get; }
        public SimVector3 Position { get; }
        public bool IsAlive { get; }
        public bool HasLineOfSight { get; }
        public float ThreatWeight { get; }
        public float SightRangeMultiplier { get; }

        public AiTargetCandidate(
            int targetId,
            CombatFaction faction,
            SimVector3 position,
            bool isAlive,
            bool hasLineOfSight,
            float threatWeight = 1.0f,
            float sightRangeMultiplier = 1.0f)
        {
            TargetId = targetId;
            Faction = faction;
            Position = position;
            IsAlive = isAlive;
            HasLineOfSight = hasLineOfSight;
            ThreatWeight = SimMath.IsFinite(threatWeight) && threatWeight > 0f ? threatWeight : 1.0f;
            SightRangeMultiplier = SimMath.IsFinite(sightRangeMultiplier) && sightRangeMultiplier > 0f ? sightRangeMultiplier : 1.0f;
        }
    }

    [Serializable]
    public sealed class EnemiesConfigData
    {
        public EnemyArchetypeConfigData walker = new EnemyArchetypeConfigData();
        public EnemyArchetypeConfigData runner = new EnemyArchetypeConfigData
        {
            archetype = "Runner",
            displayName = "Runner",
            maxHp = 55,
            patrolSpeed = 1.9f,
            chaseSpeed = 5.2f,
            sightRangeMeters = 18.0f,
            sightHalfAngleDegrees = 68.0f,
            hearingMultiplier = 1.35f,
            attackRangeMeters = 1.75f,
            attackDamage = 15,
            attackCooldownSeconds = 0.95f,
            loseSightGraceSeconds = 5.5f,
            investigateTimeoutSeconds = 10.0f,
            infectionChanceOnHit = 0.42f
        };
        public float raiderFirearmStyleProbability = 0.55f;
        public RaiderStyleConfigData raiderFirearm = RaiderStyleConfig.DefaultFirearmData();
        public RaiderStyleConfigData raiderMelee = RaiderStyleConfig.DefaultMeleeData();
    }

    public sealed class EnemyArchetypeConfig
    {
        public EnemyArchetype Archetype { get; }
        public string DisplayName { get; }
        public int MaxHp { get; }
        public float PatrolSpeed { get; }
        public float ChaseSpeed { get; }
        public float SightRangeMeters { get; }
        public float SightHalfAngleDegrees { get; }
        public float SightCosThreshold { get; }
        public float HearingMultiplier { get; }
        public float AttackRangeMeters { get; }
        public int AttackDamage { get; }
        public float AttackCooldownSeconds { get; }
        public float LoseSightGraceSeconds { get; }
        public float InvestigateTimeoutSeconds { get; }
        public float InfectionChanceOnHit { get; }

        private EnemyArchetypeConfig(EnemyArchetypeConfigData data, EnemyArchetype fallbackArchetype)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.maxHp <= 0) throw new ArgumentOutOfRangeException(nameof(data.maxHp));
            if (data.chaseSpeed <= 0f || data.patrolSpeed <= 0f) throw new ArgumentOutOfRangeException(nameof(data.chaseSpeed));
            if (data.attackDamage <= 0 || data.attackCooldownSeconds <= 0f) throw new ArgumentOutOfRangeException(nameof(data.attackDamage));

            Archetype = Enum.TryParse(data.archetype, ignoreCase: true, out EnemyArchetype parsed) ? parsed : fallbackArchetype;
            DisplayName = string.IsNullOrWhiteSpace(data.displayName) ? Archetype.ToString() : data.displayName.Trim();
            MaxHp = data.maxHp;
            PatrolSpeed = data.patrolSpeed;
            ChaseSpeed = data.chaseSpeed;
            SightRangeMeters = Math.Max(1f, data.sightRangeMeters);
            SightHalfAngleDegrees = Math.Clamp(data.sightHalfAngleDegrees, 5f, 180f);
            SightCosThreshold = (float)Math.Cos(SightHalfAngleDegrees * (Math.PI / 180.0));
            HearingMultiplier = Math.Max(0f, data.hearingMultiplier);
            AttackRangeMeters = Math.Max(0.5f, data.attackRangeMeters);
            AttackDamage = data.attackDamage;
            AttackCooldownSeconds = data.attackCooldownSeconds;
            LoseSightGraceSeconds = Math.Max(0.5f, data.loseSightGraceSeconds);
            InvestigateTimeoutSeconds = Math.Max(1.0f, data.investigateTimeoutSeconds);
            InfectionChanceOnHit = Math.Clamp(data.infectionChanceOnHit, 0f, 1f);
        }

        public static EnemyArchetypeConfig FromData(EnemyArchetypeConfigData data, EnemyArchetype fallback) =>
            new EnemyArchetypeConfig(data, fallback);
    }

    public sealed class EnemiesConfig
    {
        public EnemyArchetypeConfig Walker { get; }
        public EnemyArchetypeConfig Runner { get; }
        public float RaiderFirearmStyleProbability { get; }
        public RaiderStyleConfig RaiderFirearm { get; }
        public RaiderStyleConfig RaiderMelee { get; }

        public EnemiesConfig(
            EnemyArchetypeConfig walker,
            EnemyArchetypeConfig runner,
            RaiderStyleConfig raiderFirearm = null,
            RaiderStyleConfig raiderMelee = null,
            float raiderFirearmStyleProbability = 0.55f)
        {
            Walker = walker ?? throw new ArgumentNullException(nameof(walker));
            Runner = runner ?? throw new ArgumentNullException(nameof(runner));
            RaiderFirearm = raiderFirearm ?? RaiderStyleConfig.FromData(RaiderStyleConfig.DefaultFirearmData(), RaiderCombatStyle.FirearmLoud);
            RaiderMelee = raiderMelee ?? RaiderStyleConfig.FromData(RaiderStyleConfig.DefaultMeleeData(), RaiderCombatStyle.MeleeStealth);
            RaiderFirearmStyleProbability = Math.Clamp(raiderFirearmStyleProbability, 0f, 1f);
        }

        public EnemyArchetypeConfig Get(EnemyArchetype archetype) => archetype == EnemyArchetype.Runner ? Runner : Walker;

        public RaiderStyleConfig GetRaider(RaiderCombatStyle style) =>
            style == RaiderCombatStyle.FirearmLoud ? RaiderFirearm : RaiderMelee;

        public static EnemiesConfig FromData(EnemiesConfigData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            return new EnemiesConfig(
                EnemyArchetypeConfig.FromData(data.walker, EnemyArchetype.Walker),
                EnemyArchetypeConfig.FromData(data.runner, EnemyArchetype.Runner),
                RaiderStyleConfig.FromData(data.raiderFirearm ?? RaiderStyleConfig.DefaultFirearmData(), RaiderCombatStyle.FirearmLoud),
                RaiderStyleConfig.FromData(data.raiderMelee ?? RaiderStyleConfig.DefaultMeleeData(), RaiderCombatStyle.MeleeStealth),
                data.raiderFirearmStyleProbability > 0f ? data.raiderFirearmStyleProbability : 0.55f);
        }

        public static EnemiesConfig Default() => FromData(new EnemiesConfigData());
    }

    public readonly struct EnemyTickDecision
    {
        public EnemyAiState State { get; }
        public SimVector3 TargetDestination { get; }
        public float DesiredMoveSpeed { get; }
        public bool ShouldAttackPlayer { get; }
        public bool ShouldAttackTarget { get; }
        public CombatFaction TargetFaction { get; }
        public int TargetEntityId { get; }
        public int AttackDamage { get; }
        public float InfectionChance { get; }

        public bool ShouldAttackRaider => ShouldAttackTarget && TargetFaction == CombatFaction.Raider;

        public EnemyTickDecision(
            EnemyAiState state,
            SimVector3 targetDestination,
            float desiredMoveSpeed,
            bool shouldAttackPlayer,
            int attackDamage,
            float infectionChance)
            : this(state, targetDestination, desiredMoveSpeed, shouldAttackPlayer, CombatFaction.Player, 0, attackDamage, infectionChance)
        {
        }

        public EnemyTickDecision(
            EnemyAiState state,
            SimVector3 targetDestination,
            float desiredMoveSpeed,
            bool shouldAttackTarget,
            CombatFaction targetFaction,
            int targetEntityId,
            int attackDamage,
            float infectionChance)
        {
            State = state;
            TargetDestination = targetDestination;
            DesiredMoveSpeed = desiredMoveSpeed;
            ShouldAttackTarget = shouldAttackTarget;
            TargetFaction = targetFaction;
            TargetEntityId = targetEntityId;
            ShouldAttackPlayer = shouldAttackTarget && targetFaction == CombatFaction.Player;
            AttackDamage = attackDamage;
            InfectionChance = infectionChance;
        }
    }

    /// <summary>
    /// Deterministic pure-C# zombie AI state machine (Walker & Runner) supporting sight cone,
    /// noise perception via <see cref="NoiseEventBus"/>, chase/attack cooldowns, and death.
    /// </summary>
    public sealed class EnemyAgentState
    {
        private const double NoiseMemorySeconds = 4.0;
        private const float ArrivalToleranceMeters = 1.25f;

        private float _attackCooldownRemaining;
        private float _loseSightTimerRemaining;
        private float _investigateTimerRemaining;
        private long _lastProcessedNoiseId;

        public int EnemyId { get; }
        public EnemyArchetypeConfig Config { get; }
        public EnemyAiState State { get; private set; }
        public int CurrentHp { get; private set; }
        public bool IsDead => State == EnemyAiState.Dead || CurrentHp <= 0;
        public SimVector3 HomePosition { get; }
        public SimVector3 CurrentTargetPosition { get; private set; }
        public long LastHeardNoiseId => _lastProcessedNoiseId;

        public EnemyAgentState(int enemyId, EnemyArchetypeConfig config, SimVector3 homePosition)
        {
            EnemyId = enemyId;
            Config = config ?? throw new ArgumentNullException(nameof(config));
            HomePosition = homePosition;
            Reset();
        }

        public void Reset()
        {
            CurrentHp = Config.MaxHp;
            State = EnemyAiState.IdlePatrol;
            CurrentTargetPosition = HomePosition;
            _attackCooldownRemaining = 0f;
            _loseSightTimerRemaining = 0f;
            _investigateTimerRemaining = 0f;
            _lastProcessedNoiseId = 0;
        }

        public bool ApplyDamage(int damage, SimVector3 attackerPosition)
        {
            if (IsDead || damage <= 0)
            {
                return false;
            }

            CurrentHp = Math.Max(0, CurrentHp - damage);
            if (CurrentHp <= 0)
            {
                State = EnemyAiState.Dead;
                return true;
            }

            // Taking damage immediately alerts the zombie toward the attacker.
            CurrentTargetPosition = attackerPosition;
            _loseSightTimerRemaining = Config.LoseSightGraceSeconds;
            State = EnemyAiState.Chase;
            return false;
        }

        public bool CanSeePlayer(
            SimVector3 selfPosition,
            SimVector3 selfForwardXZ,
            SimVector3 playerPosition,
            bool hasUnobstructedLineOfSight,
            float sightRangeMultiplier = 1.0f)
        {
            if (!hasUnobstructedLineOfSight)
            {
                return false;
            }

            float mul = SimMath.IsFinite(sightRangeMultiplier) && sightRangeMultiplier > 0f ? sightRangeMultiplier : 1.0f;
            float dist = SimVector3.DistanceXZ(selfPosition, playerPosition);
            if (dist > Config.SightRangeMeters * mul)
            {
                return false;
            }

            // Close proximity (< 2.5m) always detects regardless of facing angle.
            if (dist <= 2.5f)
            {
                return true;
            }

            SimVector3 dirToPlayer = (playerPosition - selfPosition).NormalizedXZ();
            SimVector3 forward = selfForwardXZ.NormalizedXZ();
            if (forward.Equals(SimVector3.Zero))
            {
                return true;
            }

            float dot = SimVector3.DotXZ(forward, dirToPlayer);
            return dot >= Config.SightCosThreshold;
        }

        public EnemyTickDecision Tick(
            double deltaSeconds,
            double currentTimeSeconds,
            SimVector3 selfPosition,
            SimVector3 selfForwardXZ,
            SimVector3 playerPosition,
            bool playerAlive,
            bool hasLineOfSightToPlayer,
            NoiseEventBus noiseBus)
        {
            var singleTarget = new[]
            {
                new AiTargetCandidate(0, CombatFaction.Player, playerPosition, playerAlive, hasLineOfSightToPlayer)
            };

            return TickMultiTarget(
                deltaSeconds,
                currentTimeSeconds,
                selfPosition,
                selfForwardXZ,
                singleTarget,
                noiseBus);
        }

        /// <summary>
        /// 3-faction Zombie AI tick: sees, chases, and attacks both Players and human Raiders,
        /// and investigates audible noise events (including Raider gunshots) via <see cref="NoiseEventBus"/>.
        /// </summary>
        public EnemyTickDecision TickMultiTarget(
            double deltaSeconds,
            double currentTimeSeconds,
            SimVector3 selfPosition,
            SimVector3 selfForwardXZ,
            System.Collections.Generic.IReadOnlyList<AiTargetCandidate> hostileTargets,
            NoiseEventBus noiseBus)
        {
            if (IsDead)
            {
                return new EnemyTickDecision(EnemyAiState.Dead, selfPosition, 0f, false, CombatFaction.Player, -1, 0, 0f);
            }

            float dt = (float)SimMath.SanitizeDelta(deltaSeconds);
            if (_attackCooldownRemaining > 0f)
            {
                _attackCooldownRemaining = Math.Max(0f, _attackCooldownRemaining - dt);
            }

            bool anyLivingTarget = false;
            bool seesTarget = false;
            AiTargetCandidate bestTarget = default;
            float bestDist = float.MaxValue;

            if (hostileTargets != null)
            {
                for (int i = 0; i < hostileTargets.Count; i++)
                {
                    AiTargetCandidate cand = hostileTargets[i];
                    if (!cand.IsAlive || cand.Faction == CombatFaction.Zombie)
                    {
                        continue;
                    }

                    anyLivingTarget = true;
                    if (!CanSeePlayer(selfPosition, selfForwardXZ, cand.Position, cand.HasLineOfSight, cand.SightRangeMultiplier))
                    {
                        continue;
                    }

                    float dist = SimVector3.DistanceXZ(selfPosition, cand.Position);
                    if (!seesTarget || dist < bestDist)
                    {
                        seesTarget = true;
                        bestDist = dist;
                        bestTarget = cand;
                    }
                }
            }

            // 1) Sight has highest priority (closest visible Player or Raider)
            if (seesTarget)
            {
                CurrentTargetPosition = bestTarget.Position;
                _loseSightTimerRemaining = Config.LoseSightGraceSeconds;

                if (bestDist <= Config.AttackRangeMeters)
                {
                    State = EnemyAiState.Attack;
                    bool performAttack = false;
                    if (_attackCooldownRemaining <= 0f)
                    {
                        performAttack = true;
                        _attackCooldownRemaining = Config.AttackCooldownSeconds;
                    }

                    float infectionChance = performAttack && bestTarget.Faction == CombatFaction.Player
                        ? Config.InfectionChanceOnHit
                        : 0f;

                    return new EnemyTickDecision(
                        EnemyAiState.Attack,
                        bestTarget.Position,
                        Config.ChaseSpeed,
                        performAttack,
                        bestTarget.Faction,
                        bestTarget.TargetId,
                        performAttack ? Config.AttackDamage : 0,
                        infectionChance);
                }

                State = EnemyAiState.Chase;
                return new EnemyTickDecision(
                    EnemyAiState.Chase,
                    bestTarget.Position,
                    Config.ChaseSpeed,
                    false,
                    bestTarget.Faction,
                    bestTarget.TargetId,
                    0,
                    0f);
            }

            // 2) Check noise bus if not actively seeing any living target (reacts to Player AND Raider gunshots!)
            if (noiseBus != null &&
                noiseBus.TryFindStrongestAudibleEvent(
                    selfPosition,
                    currentTimeSeconds,
                    NoiseMemorySeconds,
                    Config.HearingMultiplier,
                    out NoiseEvent heard) &&
                heard.Id != _lastProcessedNoiseId)
            {
                _lastProcessedNoiseId = heard.Id;
                CurrentTargetPosition = heard.Position;
                _investigateTimerRemaining = Config.InvestigateTimeoutSeconds;
                if (State != EnemyAiState.Chase)
                {
                    State = EnemyAiState.InvestigateNoise;
                }
            }

            // 3) State continuation when sight is lost
            if (State == EnemyAiState.Chase || State == EnemyAiState.Attack)
            {
                if (!anyLivingTarget)
                {
                    State = EnemyAiState.IdlePatrol;
                    CurrentTargetPosition = HomePosition;
                }
                else
                {
                    _loseSightTimerRemaining -= dt;
                    if (_loseSightTimerRemaining <= 0f)
                    {
                        State = EnemyAiState.InvestigateNoise;
                        _investigateTimerRemaining = Config.InvestigateTimeoutSeconds * 0.6f;
                    }
                    else
                    {
                        State = EnemyAiState.Chase;
                        return new EnemyTickDecision(EnemyAiState.Chase, CurrentTargetPosition, Config.ChaseSpeed, false, CombatFaction.Player, -1, 0, 0f);
                    }
                }
            }

            if (State == EnemyAiState.InvestigateNoise)
            {
                _investigateTimerRemaining -= dt;
                float distToInvestigate = SimVector3.DistanceXZ(selfPosition, CurrentTargetPosition);
                if (_investigateTimerRemaining <= 0f || distToInvestigate <= ArrivalToleranceMeters)
                {
                    State = EnemyAiState.IdlePatrol;
                    CurrentTargetPosition = HomePosition;
                }
                else
                {
                    float investigateSpeed = Config.Archetype == EnemyArchetype.Runner ? Config.ChaseSpeed * 0.85f : Config.ChaseSpeed * 0.9f;
                    return new EnemyTickDecision(EnemyAiState.InvestigateNoise, CurrentTargetPosition, investigateSpeed, false, CombatFaction.Player, -1, 0, 0f);
                }
            }

            // Default: IdlePatrol back toward home
            State = EnemyAiState.IdlePatrol;
            return new EnemyTickDecision(EnemyAiState.IdlePatrol, HomePosition, Config.PatrolSpeed, false, CombatFaction.Player, -1, 0, 0f);
        }
    }
}
