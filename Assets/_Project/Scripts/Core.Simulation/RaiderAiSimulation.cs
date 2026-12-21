using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    public enum RaiderCombatStyle
    {
        FirearmLoud = 0,
        MeleeStealth = 1
    }

    public enum RaiderAiState
    {
        Patrol = 0,
        InvestigateNoise = 1,
        Engage = 2,
        HoldDistance = 3,
        Dead = 4
    }

    [Serializable]
    public sealed class RaiderStyleConfigData
    {
        public string style = "FirearmLoud";
        public string displayName = "Plünderer (9mm)";
        public int maxHp = 85;
        public float patrolSpeed = 2.2f;
        public float combatSpeed = 3.8f;
        public float sightRangeMeters = 26.0f;
        public float sightHalfAngleDegrees = 70.0f;
        public float hearingMultiplier = 1.25f;
        public float preferredMinRangeMeters = 8.5f;
        public float preferredMaxRangeMeters = 18.0f;
        public float attackRangeMeters = 24.0f;
        public int attackDamage = 16;
        public float attackCooldownSeconds = 0.55f;
        public int burstCount = 3;
        public float burstPauseSeconds = 1.35f;
        public float attackNoiseRadiusMeters = 42.0f;
        public float attackNoiseIntensity = 0.95f;
        public float footstepNoiseRadiusMeters = 8.0f;
        public float bleedChanceOnPlayerHit = 0.28f;
        public float loseSightGraceSeconds = 5.0f;
        public float investigateTimeoutSeconds = 9.0f;
    }

    public sealed class RaiderStyleConfig
    {
        public RaiderCombatStyle Style { get; }
        public string DisplayName { get; }
        public int MaxHp { get; }
        public float PatrolSpeed { get; }
        public float CombatSpeed { get; }
        public float SightRangeMeters { get; }
        public float SightHalfAngleDegrees { get; }
        public float SightCosThreshold { get; }
        public float HearingMultiplier { get; }
        public float PreferredMinRangeMeters { get; }
        public float PreferredMaxRangeMeters { get; }
        public float AttackRangeMeters { get; }
        public int AttackDamage { get; }
        public float AttackCooldownSeconds { get; }
        public int BurstCount { get; }
        public float BurstPauseSeconds { get; }
        public float AttackNoiseRadiusMeters { get; }
        public float AttackNoiseIntensity { get; }
        public float FootstepNoiseRadiusMeters { get; }
        public float BleedChanceOnPlayerHit { get; }
        public float LoseSightGraceSeconds { get; }
        public float InvestigateTimeoutSeconds { get; }

        private RaiderStyleConfig(RaiderStyleConfigData data, RaiderCombatStyle fallbackStyle)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.maxHp <= 0) throw new ArgumentOutOfRangeException(nameof(data.maxHp));
            if (data.patrolSpeed <= 0f || data.combatSpeed <= 0f) throw new ArgumentOutOfRangeException(nameof(data.combatSpeed));
            if (data.attackDamage <= 0 || data.attackCooldownSeconds <= 0f) throw new ArgumentOutOfRangeException(nameof(data.attackDamage));

            Style = Enum.TryParse(data.style, ignoreCase: true, out RaiderCombatStyle parsed) ? parsed : fallbackStyle;
            DisplayName = string.IsNullOrWhiteSpace(data.displayName)
                ? (Style == RaiderCombatStyle.FirearmLoud ? "Plünderer (9mm)" : "Plünderer (Nahkampf)")
                : data.displayName.Trim();
            MaxHp = data.maxHp;
            PatrolSpeed = data.patrolSpeed;
            CombatSpeed = data.combatSpeed;
            SightRangeMeters = Math.Max(2f, data.sightRangeMeters);
            SightHalfAngleDegrees = Math.Clamp(data.sightHalfAngleDegrees, 10f, 180f);
            SightCosThreshold = (float)Math.Cos(SightHalfAngleDegrees * (Math.PI / 180.0));
            HearingMultiplier = Math.Max(0f, data.hearingMultiplier);
            PreferredMinRangeMeters = Math.Max(0f, data.preferredMinRangeMeters);
            PreferredMaxRangeMeters = Math.Max(PreferredMinRangeMeters + 0.5f, data.preferredMaxRangeMeters);
            AttackRangeMeters = Math.Max(1.0f, data.attackRangeMeters);
            AttackDamage = data.attackDamage;
            AttackCooldownSeconds = data.attackCooldownSeconds;
            BurstCount = Math.Max(1, data.burstCount);
            BurstPauseSeconds = Math.Max(0f, data.burstPauseSeconds);
            AttackNoiseRadiusMeters = Math.Max(0f, data.attackNoiseRadiusMeters);
            AttackNoiseIntensity = Math.Clamp(data.attackNoiseIntensity, 0f, 1f);
            FootstepNoiseRadiusMeters = Math.Max(0f, data.footstepNoiseRadiusMeters);
            BleedChanceOnPlayerHit = Math.Clamp(data.bleedChanceOnPlayerHit, 0f, 1f);
            LoseSightGraceSeconds = Math.Max(0.5f, data.loseSightGraceSeconds);
            InvestigateTimeoutSeconds = Math.Max(1.0f, data.investigateTimeoutSeconds);
        }

        public static RaiderStyleConfig FromData(RaiderStyleConfigData data, RaiderCombatStyle fallback) =>
            new RaiderStyleConfig(data, fallback);

        public static RaiderStyleConfigData DefaultFirearmData() => new RaiderStyleConfigData
        {
            style = "FirearmLoud",
            displayName = "Plünderer (9mm)",
            maxHp = 85,
            patrolSpeed = 2.2f,
            combatSpeed = 3.8f,
            sightRangeMeters = 26.0f,
            sightHalfAngleDegrees = 70.0f,
            hearingMultiplier = 1.25f,
            preferredMinRangeMeters = 8.5f,
            preferredMaxRangeMeters = 18.0f,
            attackRangeMeters = 24.0f,
            attackDamage = 16,
            attackCooldownSeconds = 0.55f,
            burstCount = 3,
            burstPauseSeconds = 1.35f,
            attackNoiseRadiusMeters = 42.0f,
            attackNoiseIntensity = 0.95f,
            footstepNoiseRadiusMeters = 8.0f,
            bleedChanceOnPlayerHit = 0.28f,
            loseSightGraceSeconds = 5.0f,
            investigateTimeoutSeconds = 9.0f
        };

        public static RaiderStyleConfigData DefaultMeleeData() => new RaiderStyleConfigData
        {
            style = "MeleeStealth",
            displayName = "Plünderer (Nahkampf)",
            maxHp = 95,
            patrolSpeed = 2.5f,
            combatSpeed = 4.7f,
            sightRangeMeters = 20.0f,
            sightHalfAngleDegrees = 72.0f,
            hearingMultiplier = 1.15f,
            preferredMinRangeMeters = 0.0f,
            preferredMaxRangeMeters = 2.0f,
            attackRangeMeters = 2.15f,
            attackDamage = 22,
            attackCooldownSeconds = 1.05f,
            burstCount = 1,
            burstPauseSeconds = 0.0f,
            attackNoiseRadiusMeters = 6.5f,
            attackNoiseIntensity = 0.32f,
            footstepNoiseRadiusMeters = 4.0f,
            bleedChanceOnPlayerHit = 0.38f,
            loseSightGraceSeconds = 5.5f,
            investigateTimeoutSeconds = 8.5f
        };
    }

    public readonly struct RaiderTickDecision
    {
        public RaiderAiState State { get; }
        public SimVector3 TargetDestination { get; }
        public float DesiredMoveSpeed { get; }
        public bool ShouldAttackTarget { get; }
        public CombatFaction TargetFaction { get; }
        public int TargetEntityId { get; }
        public int AttackDamage { get; }
        public float BleedChanceOnPlayerHit { get; }
        public bool IsRangedShot { get; }
        public NoiseEvent EmittedNoise { get; }
        public bool HasEmittedNoise { get; }
        public SimVector3 FacingTargetPosition { get; }
        public bool HasFacingTarget { get; }
        public bool IsRoamingPaused { get; }
        public SimVector3 AmbientLookTarget { get; }

        public bool ShouldAttackPlayer => ShouldAttackTarget && TargetFaction == CombatFaction.Player;
        public bool ShouldAttackZombie => ShouldAttackTarget && TargetFaction == CombatFaction.Zombie;

        public RaiderTickDecision(
            RaiderAiState state,
            SimVector3 targetDestination,
            float desiredMoveSpeed,
            bool shouldAttackTarget,
            CombatFaction targetFaction,
            int targetEntityId,
            int attackDamage,
            float bleedChanceOnPlayerHit,
            bool isRangedShot,
            NoiseEvent emittedNoise,
            bool hasEmittedNoise,
            SimVector3 facingTargetPosition,
            bool hasFacingTarget)
            : this(
                state,
                targetDestination,
                desiredMoveSpeed,
                shouldAttackTarget,
                targetFaction,
                targetEntityId,
                attackDamage,
                bleedChanceOnPlayerHit,
                isRangedShot,
                emittedNoise,
                hasEmittedNoise,
                facingTargetPosition,
                hasFacingTarget,
                false,
                facingTargetPosition)
        {
        }

        public RaiderTickDecision(
            RaiderAiState state,
            SimVector3 targetDestination,
            float desiredMoveSpeed,
            bool shouldAttackTarget,
            CombatFaction targetFaction,
            int targetEntityId,
            int attackDamage,
            float bleedChanceOnPlayerHit,
            bool isRangedShot,
            NoiseEvent emittedNoise,
            bool hasEmittedNoise,
            SimVector3 facingTargetPosition,
            bool hasFacingTarget,
            bool isRoamingPaused,
            SimVector3 ambientLookTarget)
        {
            State = state;
            TargetDestination = targetDestination;
            DesiredMoveSpeed = desiredMoveSpeed;
            ShouldAttackTarget = shouldAttackTarget;
            TargetFaction = targetFaction;
            TargetEntityId = targetEntityId;
            AttackDamage = attackDamage;
            BleedChanceOnPlayerHit = bleedChanceOnPlayerHit;
            IsRangedShot = isRangedShot;
            EmittedNoise = emittedNoise;
            HasEmittedNoise = hasEmittedNoise;
            FacingTargetPosition = facingTargetPosition;
            HasFacingTarget = hasFacingTarget;
            IsRoamingPaused = isRoamingPaused;
            AmbientLookTarget = ambientLookTarget;
        }
    }

    public static class RaiderStyleSelector
    {
        /// <summary>
        /// Deterministically selects FirearmLoud vs MeleeStealth from a per-spawn seed.
        /// </summary>
        public static RaiderCombatStyle SelectStyle(int seed, float firearmProbability = 0.55f)
        {
            float prob = Math.Clamp(firearmProbability, 0f, 1f);
            uint x = DeterministicRng.NormalizeSeed(seed, 0x52414944u);
            DeterministicRng.NextUInt(ref x);
            x = unchecked(x * 2654435761u);
            double roll = (x & 0x00FFFFFFu) / (double)0x01000000u;
            return roll < prob ? RaiderCombatStyle.FirearmLoud : RaiderCombatStyle.MeleeStealth;
        }
    }

    public readonly struct RaiderLootDropSpec
    {
        public string ContainerLabel { get; }
        public string ItemId { get; }
        public int Quantity { get; }

        public RaiderLootDropSpec(string containerLabel, string itemId, int quantity)
        {
            ContainerLabel = containerLabel ?? "Plünderer-Tasche";
            ItemId = itemId ?? "ammo_9mm";
            Quantity = Math.Max(1, quantity);
        }
    }

    public static class RaiderLootPlanner
    {
        /// <summary>
        /// Deterministically rolls a searchable raider pouch drop upon death.
        /// </summary>
        public static RaiderLootDropSpec RollDrop(RaiderCombatStyle style, int seed)
        {
            uint x = DeterministicRng.MixSeed(seed, 0x524C4F54u);
            DeterministicRng.NextUInt(ref x);
            int bucket = (int)(x % 100u);

            if (style == RaiderCombatStyle.FirearmLoud)
            {
                if (bucket < 50) return new RaiderLootDropSpec("Plünderer-Magazintasche", "ammo_9mm", 12);
                if (bucket < 75) return new RaiderLootDropSpec("Plünderer-Verbandspack", "med_bandage", 1);
                return new RaiderLootDropSpec("Plünderer-Rucksack", "loot_scrap_metal", 2);
            }

            if (bucket < 38) return new RaiderLootDropSpec("Plünderer-Verbandspack", "med_bandage", 1);
            if (bucket < 68) return new RaiderLootDropSpec("Plünderer-Beutetasche", "loot_scrap_metal", 2);
            if (bucket < 86) return new RaiderLootDropSpec("Plünderer-Proviantbeutel", "loot_canned_food", 1);
            return new RaiderLootDropSpec("Plünderer-Munitionspack", "ammo_9mm", 8);
        }
    }

    /// <summary>
    /// Deterministic pure-C# hostile human Raider AI supporting:
    /// - Two distinct combat styles: FirearmLoud (keeps tactical distance, emits real Gunshots on NoiseEventBus
    ///   that also attract Zombies) vs MeleeStealth (quiet, aggressive close-quarters flanker).
    /// - True 3-faction threat evaluation (engages both Player and Zombies).
    /// - Zero zombie infection on hit (only physical damage + optional bleeding).
    /// </summary>
    public sealed class RaiderAgentState
    {
        public const float MaxMeleeVerticalDeltaMeters = 1.85f;
        private const double NoiseMemorySeconds = 4.5;
        private const float ArrivalToleranceMeters = 1.4f;
        private const uint RoamSeedSalt = 0x52524F4Du;

        private readonly RoamWanderController _roam;
        private float _attackCooldownRemaining;
        private int _shotsInCurrentBurst;
        private float _loseSightTimerRemaining;
        private float _investigateTimerRemaining;
        private long _lastProcessedNoiseId;
        private long _tickCounter;

        public int RaiderId { get; }
        public RaiderCombatStyle Style => Config.Style;
        public RaiderStyleConfig Config { get; }
        public RaiderAiState State { get; private set; }
        public int CurrentHp { get; private set; }
        public bool IsDead => State == RaiderAiState.Dead || CurrentHp <= 0;
        public SimVector3 HomePosition { get; }
        public SimVector3 CurrentTargetPosition { get; private set; }
        public CombatFaction CurrentTargetFaction { get; private set; }
        public int CurrentTargetEntityId { get; private set; }
        public long LastHeardNoiseId => _lastProcessedNoiseId;
        public int AttacksPerformed { get; private set; }
        public RoamBehaviorConfig RoamConfig => _roam.Config;
        public SimVector3 RoamAnchorPosition => _roam.AnchorPosition;
        public SimVector3 CurrentRoamWaypoint => _roam.CurrentWaypoint;
        public bool IsRoamingPaused => _roam.IsPaused;
        public SimVector3 AmbientLookTarget => _roam.AmbientLookTarget;

        public RaiderAgentState(int raiderId, RaiderStyleConfig config, SimVector3 homePosition)
        {
            RaiderId = raiderId;
            Config = config ?? throw new ArgumentNullException(nameof(config));
            HomePosition = homePosition;
            _roam = new RoamWanderController(RoamBehaviorConfig.DefaultOutdoor);
            Reset();
        }

        public void Reset()
        {
            CurrentHp = Config.MaxHp;
            State = RaiderAiState.Patrol;
            CurrentTargetPosition = HomePosition;
            CurrentTargetFaction = CombatFaction.Player;
            CurrentTargetEntityId = -1;
            _attackCooldownRemaining = 0f;
            _shotsInCurrentBurst = 0;
            _loseSightTimerRemaining = 0f;
            _investigateTimerRemaining = 0f;
            _lastProcessedNoiseId = 0;
            _tickCounter = 0;
            AttacksPerformed = 0;
            _roam.Reset(HomePosition, RaiderId, RoamSeedSalt);
        }

        public void ConfigureRoaming(RoamBehaviorConfig config, SimVector3? customAnchor = null)
        {
            _roam.Configure(config, customAnchor);
        }

        public void SetWorldBounds(float minBoundMeters, float maxBoundMeters)
        {
            _roam.SetWorldBounds(minBoundMeters, maxBoundMeters);
        }

        public void OverrideCurrentRoamWaypoint(SimVector3 snappedNavMeshWaypoint)
        {
            _roam.OverrideCurrentWaypoint(snappedNavMeshWaypoint);
        }

        public void NotifyRoamWaypointUnreachable()
        {
            _roam.NotifyWaypointUnreachable();
        }

        public bool ApplyDamage(int damage, SimVector3 attackerPosition, CombatFaction attackerFaction = CombatFaction.Player, int attackerEntityId = 0)
        {
            if (IsDead || damage <= 0)
            {
                return false;
            }

            CurrentHp = Math.Max(0, CurrentHp - damage);
            if (CurrentHp <= 0)
            {
                State = RaiderAiState.Dead;
                return true;
            }

            CurrentTargetPosition = attackerPosition;
            CurrentTargetFaction = attackerFaction;
            CurrentTargetEntityId = attackerEntityId;
            _loseSightTimerRemaining = Config.LoseSightGraceSeconds;
            State = RaiderAiState.Engage;
            return false;
        }

        public bool CanSeeTarget(
            SimVector3 selfPosition,
            SimVector3 selfForwardXZ,
            SimVector3 targetPosition,
            bool hasUnobstructedLineOfSight,
            float sightRangeMultiplier = 1.0f)
        {
            if (!hasUnobstructedLineOfSight)
            {
                return false;
            }

            float mul = SimMath.IsFinite(sightRangeMultiplier) && sightRangeMultiplier > 0f ? sightRangeMultiplier : 1.0f;
            float dist = SimVector3.DistanceXZ(selfPosition, targetPosition);
            if (dist > Config.SightRangeMeters * mul)
            {
                return false;
            }

            // Close proximity (< 3.5m) alerts human raiders regardless of facing cone.
            if (dist <= 3.5f)
            {
                return true;
            }

            SimVector3 dirToTarget = (targetPosition - selfPosition).NormalizedXZ();
            SimVector3 forward = selfForwardXZ.NormalizedXZ();
            if (forward.Equals(SimVector3.Zero))
            {
                return true;
            }

            return SimVector3.DotXZ(forward, dirToTarget) >= Config.SightCosThreshold;
        }

        public RaiderTickDecision Tick(
            double deltaSeconds,
            double currentTimeSeconds,
            SimVector3 selfPosition,
            SimVector3 selfForwardXZ,
            IReadOnlyList<AiTargetCandidate> hostileTargets,
            NoiseEventBus noiseBus)
        {
            if (IsDead)
            {
                return new RaiderTickDecision(
                    RaiderAiState.Dead, selfPosition, 0f, false,
                    CombatFaction.Player, -1, 0, 0f, false, default, false, selfPosition, false);
            }

            _tickCounter++;
            float dt = (float)SimMath.SanitizeDelta(deltaSeconds);
            if (_attackCooldownRemaining > 0f)
            {
                _attackCooldownRemaining = Math.Max(0f, _attackCooldownRemaining - dt);
            }

            // 1) Evaluate all hostile targets (both Player AND Zombies!)
            bool hasVisibleTarget = TrySelectBestVisibleTarget(
                selfPosition,
                selfForwardXZ,
                hostileTargets,
                out AiTargetCandidate bestTarget,
                out float distToTarget);

            if (hasVisibleTarget)
            {
                CurrentTargetPosition = bestTarget.Position;
                CurrentTargetFaction = bestTarget.Faction;
                CurrentTargetEntityId = bestTarget.TargetId;
                _loseSightTimerRemaining = Config.LoseSightGraceSeconds;

                if (Config.Style == RaiderCombatStyle.FirearmLoud)
                {
                    return TickFirearmEngagement(currentTimeSeconds, selfPosition, bestTarget, distToTarget, noiseBus);
                }

                return TickMeleeEngagement(currentTimeSeconds, selfPosition, bestTarget, distToTarget, noiseBus);
            }

            // 2) Listen to shared NoiseEventBus (ignoring our own shots/footsteps via RaiderId)
            if (noiseBus != null &&
                noiseBus.TryFindStrongestAudibleEvent(
                    selfPosition,
                    currentTimeSeconds,
                    NoiseMemorySeconds,
                    Config.HearingMultiplier,
                    out NoiseEvent heard,
                    ignoreSourceEntityId: RaiderId) &&
                heard.Id != _lastProcessedNoiseId)
            {
                _lastProcessedNoiseId = heard.Id;
                CurrentTargetPosition = heard.Position;
                _investigateTimerRemaining = Config.InvestigateTimeoutSeconds;
                if (State != RaiderAiState.Engage)
                {
                    State = RaiderAiState.InvestigateNoise;
                }
            }

            // 3) Grace period after losing sight -> push toward last known position
            if (State == RaiderAiState.Engage || State == RaiderAiState.HoldDistance)
            {
                _loseSightTimerRemaining -= dt;
                if (_loseSightTimerRemaining <= 0f)
                {
                    State = RaiderAiState.InvestigateNoise;
                    _investigateTimerRemaining = Config.InvestigateTimeoutSeconds * 0.65f;
                }
                else
                {
                    State = RaiderAiState.Engage;
                    return new RaiderTickDecision(
                        RaiderAiState.Engage, CurrentTargetPosition, Config.CombatSpeed, false,
                        CurrentTargetFaction, CurrentTargetEntityId, 0, 0f, false, default, false,
                        CurrentTargetPosition, true);
                }
            }

            // 4) Investigate heard sound
            if (State == RaiderAiState.InvestigateNoise)
            {
                _investigateTimerRemaining -= dt;
                float distToInvestigate = SimVector3.DistanceXZ(selfPosition, CurrentTargetPosition);
                if (_investigateTimerRemaining <= 0f || distToInvestigate <= ArrivalToleranceMeters)
                {
                    State = RaiderAiState.Patrol;
                    _roam.OnAlertEnded(selfPosition);
                }
                else
                {
                    return new RaiderTickDecision(
                        RaiderAiState.InvestigateNoise, CurrentTargetPosition, Config.CombatSpeed * 0.85f, false,
                        CombatFaction.Player, -1, 0, 0f, false, default, false, CurrentTargetPosition, true);
                }
            }

            // 5) Default: Free-roam patrol around RoamAnchorPosition
            State = RaiderAiState.Patrol;
            _roam.Tick(
                dt,
                selfPosition,
                Config.PatrolSpeed,
                out SimVector3 roamDest,
                out float roamSpeed,
                out bool isPaused,
                out SimVector3 ambientLook);
            CurrentTargetPosition = roamDest;
            return new RaiderTickDecision(
                RaiderAiState.Patrol, roamDest, roamSpeed, false,
                CombatFaction.Player, -1, 0, 0f, false, default, false, ambientLook, isPaused, isPaused, ambientLook);
        }

        private RaiderTickDecision TickFirearmEngagement(
            double currentTimeSeconds,
            SimVector3 selfPosition,
            AiTargetCandidate target,
            float distToTarget,
            NoiseEventBus noiseBus)
        {
            // Tactical range management: advance if too far, hold firing stance in sweet spot, back off if pressured
            SimVector3 desiredDest;
            float moveSpeed;
            if (distToTarget > Config.PreferredMaxRangeMeters)
            {
                State = RaiderAiState.Engage;
                desiredDest = target.Position;
                moveSpeed = Config.CombatSpeed;
            }
            else if (distToTarget < Config.PreferredMinRangeMeters)
            {
                State = RaiderAiState.HoldDistance;
                SimVector3 away = (selfPosition - target.Position).NormalizedXZ();
                if (away.Equals(SimVector3.Zero))
                {
                    away = new SimVector3(0f, 0f, -1f);
                }

                desiredDest = selfPosition + (away * (Config.PreferredMinRangeMeters - distToTarget + 2.5f));
                moveSpeed = Config.CombatSpeed * 0.85f;
            }
            else
            {
                State = RaiderAiState.HoldDistance;
                desiredDest = selfPosition;
                moveSpeed = 0f;
            }

            bool fireShot = false;
            NoiseEvent emitted = default;
            bool hasNoise = false;

            if (distToTarget <= Config.AttackRangeMeters && _attackCooldownRemaining <= 0f)
            {
                fireShot = true;
                AttacksPerformed++;
                _shotsInCurrentBurst++;
                if (_shotsInCurrentBurst >= Config.BurstCount && Config.BurstPauseSeconds > 0f)
                {
                    _shotsInCurrentBurst = 0;
                    _attackCooldownRemaining = Config.BurstPauseSeconds;
                }
                else
                {
                    _attackCooldownRemaining = Config.AttackCooldownSeconds;
                }

                if (noiseBus != null)
                {
                    emitted = noiseBus.Emit(
                        selfPosition,
                        Config.AttackNoiseRadiusMeters,
                        Config.AttackNoiseIntensity,
                        NoiseSourceType.Gunshot,
                        currentTimeSeconds,
                        _tickCounter,
                        CombatFaction.Raider,
                        RaiderId);
                    hasNoise = true;
                }
                else
                {
                    emitted = new NoiseEvent(
                        0, selfPosition, Config.AttackNoiseRadiusMeters, Config.AttackNoiseIntensity,
                        NoiseSourceType.Gunshot, currentTimeSeconds, _tickCounter, CombatFaction.Raider, RaiderId);
                    hasNoise = true;
                }
            }

            return new RaiderTickDecision(
                State,
                desiredDest,
                moveSpeed,
                fireShot,
                target.Faction,
                target.TargetId,
                fireShot ? Config.AttackDamage : 0,
                fireShot && target.Faction == CombatFaction.Player ? Config.BleedChanceOnPlayerHit : 0f,
                isRangedShot: true,
                emittedNoise: emitted,
                hasEmittedNoise: hasNoise,
                facingTargetPosition: target.Position,
                hasFacingTarget: true);
        }

        private RaiderTickDecision TickMeleeEngagement(
            double currentTimeSeconds,
            SimVector3 selfPosition,
            AiTargetCandidate target,
            float distToTarget,
            NoiseEventBus noiseBus)
        {
            State = RaiderAiState.Engage;

            bool strike = false;
            NoiseEvent emitted = default;
            bool hasNoise = false;

            if (distToTarget <= Config.AttackRangeMeters &&
                IsWithinMeleeVerticalReach(selfPosition, target.Position) &&
                _attackCooldownRemaining <= 0f)
            {
                strike = true;
                AttacksPerformed++;
                _attackCooldownRemaining = Config.AttackCooldownSeconds;

                if (noiseBus != null)
                {
                    emitted = noiseBus.Emit(
                        selfPosition,
                        Config.AttackNoiseRadiusMeters,
                        Config.AttackNoiseIntensity,
                        NoiseSourceType.MeleeSwing,
                        currentTimeSeconds,
                        _tickCounter,
                        CombatFaction.Raider,
                        RaiderId);
                    hasNoise = true;
                }
                else
                {
                    emitted = new NoiseEvent(
                        0, selfPosition, Config.AttackNoiseRadiusMeters, Config.AttackNoiseIntensity,
                        NoiseSourceType.MeleeSwing, currentTimeSeconds, _tickCounter, CombatFaction.Raider, RaiderId);
                    hasNoise = true;
                }
            }

            return new RaiderTickDecision(
                RaiderAiState.Engage,
                target.Position,
                Config.CombatSpeed,
                strike,
                target.Faction,
                target.TargetId,
                strike ? Config.AttackDamage : 0,
                strike && target.Faction == CombatFaction.Player ? Config.BleedChanceOnPlayerHit : 0f,
                isRangedShot: false,
                emittedNoise: emitted,
                hasEmittedNoise: hasNoise,
                facingTargetPosition: target.Position,
                hasFacingTarget: true);
        }

        private static bool IsWithinMeleeVerticalReach(SimVector3 selfPosition, SimVector3 targetPosition)
        {
            float verticalDelta = Math.Abs(targetPosition.Y - selfPosition.Y);
            return SimMath.IsFinite(verticalDelta) && verticalDelta <= MaxMeleeVerticalDeltaMeters;
        }

        private bool TrySelectBestVisibleTarget(
            SimVector3 selfPosition,
            SimVector3 selfForwardXZ,
            IReadOnlyList<AiTargetCandidate> candidates,
            out AiTargetCandidate best,
            out float bestDistance)
        {
            best = default;
            bestDistance = float.MaxValue;
            if (candidates == null || candidates.Count == 0)
            {
                return false;
            }

            bool found = false;
            float bestPriority = float.MinValue;

            for (int i = 0; i < candidates.Count; i++)
            {
                AiTargetCandidate c = candidates[i];
                if (!c.IsAlive || c.Faction == CombatFaction.Raider)
                {
                    continue;
                }

                if (!CanSeeTarget(selfPosition, selfForwardXZ, c.Position, c.HasLineOfSight, c.SightRangeMultiplier))
                {
                    continue;
                }

                float dist = SimVector3.DistanceXZ(selfPosition, c.Position);
                // Priority: closer threats score much higher; an immediately lunging zombie (< 6m)
                // takes top survival priority, while at mid-range a player has a slight threat bonus.
                float baseWeight = c.ThreatWeight > 0f ? c.ThreatWeight : 1.0f;
                float factionBias = c.Faction == CombatFaction.Player ? 1.15f : 1.0f;
                if (c.Faction == CombatFaction.Zombie && dist <= 6.0f)
                {
                    factionBias = 1.45f;
                }

                float priority = (factionBias * baseWeight) / (dist + 1.5f);
                if (!found || priority > bestPriority)
                {
                    found = true;
                    bestPriority = priority;
                    best = c;
                    bestDistance = dist;
                }
            }

            return found;
        }
    }
}
