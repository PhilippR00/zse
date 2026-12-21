using System;
using System.Collections.Generic;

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

    /// <summary>
    /// Immutable roaming configuration shared by zombie and raider AI agents.
    /// Zero static reference fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public readonly struct RoamBehaviorConfig
    {
        public bool Enabled { get; }
        public float RoamRadiusMeters { get; }
        public float MinStepMeters { get; }
        public float MaxStepMeters { get; }
        public float MinPauseSeconds { get; }
        public float MaxPauseSeconds { get; }
        public bool ReanchorAfterAlert { get; }
        public float WorldMinBoundMeters { get; }
        public float WorldMaxBoundMeters { get; }
        public bool HasWorldBounds => WorldMaxBoundMeters > WorldMinBoundMeters;

        public static RoamBehaviorConfig DefaultOutdoor => new RoamBehaviorConfig(
            enabled: true,
            roamRadiusMeters: 125f,
            minStepMeters: 12f,
            maxStepMeters: 34f,
            minPauseSeconds: 3.0f,
            maxPauseSeconds: 9.0f,
            reanchorAfterAlert: true,
            worldMinBoundMeters: 0f,
            worldMaxBoundMeters: 0f);

        public static RoamBehaviorConfig DefaultIndoor => new RoamBehaviorConfig(
            enabled: true,
            roamRadiusMeters: 18f,
            minStepMeters: 3f,
            maxStepMeters: 9f,
            minPauseSeconds: 3.0f,
            maxPauseSeconds: 9.0f,
            reanchorAfterAlert: true,
            worldMinBoundMeters: 0f,
            worldMaxBoundMeters: 0f);

        public RoamBehaviorConfig(
            bool enabled = true,
            float roamRadiusMeters = 125f,
            float minStepMeters = 12f,
            float maxStepMeters = 34f,
            float minPauseSeconds = 3.0f,
            float maxPauseSeconds = 9.0f,
            bool reanchorAfterAlert = true,
            float worldMinBoundMeters = 0f,
            float worldMaxBoundMeters = 0f)
        {
            Enabled = enabled;
            RoamRadiusMeters = Math.Max(0f, SimMath.SanitizeFinite(roamRadiusMeters, 125f));
            MinStepMeters = Math.Max(0.5f, SimMath.SanitizeFinite(minStepMeters, 12f));
            MaxStepMeters = Math.Max(MinStepMeters, SimMath.SanitizeFinite(maxStepMeters, 34f));
            MinPauseSeconds = Math.Max(0f, SimMath.SanitizeFinite(minPauseSeconds, 3.0f));
            MaxPauseSeconds = Math.Max(MinPauseSeconds, SimMath.SanitizeFinite(maxPauseSeconds, 9.0f));
            ReanchorAfterAlert = reanchorAfterAlert;
            WorldMinBoundMeters = SimMath.SanitizeFinite(worldMinBoundMeters, 0f);
            WorldMaxBoundMeters = SimMath.SanitizeFinite(worldMaxBoundMeters, 0f);
        }

        public RoamBehaviorConfig WithWorldBounds(float minBoundMeters, float maxBoundMeters)
        {
            return new RoamBehaviorConfig(
                Enabled,
                RoamRadiusMeters,
                MinStepMeters,
                MaxStepMeters,
                MinPauseSeconds,
                MaxPauseSeconds,
                ReanchorAfterAlert,
                minBoundMeters,
                maxBoundMeters);
        }
    }

    /// <summary>
    /// Shared deterministic free-roaming motor for zombies and raiders:
    /// handles step waypoints within roam radius, micro-pauses, ambient look targets,
    /// stagnation recovery, world-bounds clamping, re-anchoring after alerts, and optional horde march rally points.
    /// </summary>
    internal sealed class RoamWanderController
    {
        public const float ArrivalRadiusMeters = 1.6f;
        public const float StagnationTimeoutSeconds = 18.0f;
        private const float ProgressEpsilonMeters = 0.35f;
        private const float HordeOffsetMinMeters = 2.0f;
        private const float HordeOffsetMaxMeters = 8.0f;
        private const float HordeRallyRepathThresholdMeters = 6.0f;
        private const float AmbientLookMinMeters = 6.0f;
        private const float AmbientLookMaxMeters = 18.0f;

        private uint _rngState;
        private SimVector3 _homePosition;
        private SimVector3 _anchorPosition;
        private SimVector3 _currentWaypoint;
        private bool _hasWaypoint;
        private bool _isPaused;
        private float _pauseRemainingSeconds;
        private float _stagnationTimerSeconds;
        private float _bestDistanceToWaypoint;
        private SimVector3 _ambientLookTarget;
        private SimVector3 _lastTickPosition;
        private bool _hasLastTickPosition;
        private SimVector3? _hordeMarchTarget;
        private SimVector3 _hordePersonalOffset;

        public RoamBehaviorConfig Config { get; private set; }
        public SimVector3 AnchorPosition => _anchorPosition;
        public SimVector3 CurrentWaypoint => _currentWaypoint;
        public bool IsPaused => _isPaused;
        public SimVector3 AmbientLookTarget => _ambientLookTarget;
        public SimVector3? HordeMarchTarget => _hordeMarchTarget;

        public RoamWanderController(RoamBehaviorConfig config)
        {
            Config = config;
        }

        public void Reset(SimVector3 homePosition, int agentId, uint seedSalt)
        {
            _homePosition = homePosition;
            _anchorPosition = ClampToWorldBounds(homePosition);
            _rngState = DeterministicRng.MixSeed(agentId, seedSalt);
            _currentWaypoint = _anchorPosition;
            _hasWaypoint = false;
            _isPaused = false;
            _pauseRemainingSeconds = 0f;
            _stagnationTimerSeconds = 0f;
            _bestDistanceToWaypoint = float.MaxValue;
            _lastTickPosition = homePosition;
            _hasLastTickPosition = false;
            _hordeMarchTarget = null;
            _hordePersonalOffset = SimVector3.Zero;
            _ambientLookTarget = RollAmbientLookTarget(_anchorPosition);
        }

        public void Configure(RoamBehaviorConfig config, SimVector3? customAnchor = null)
        {
            Config = config;
            if (customAnchor.HasValue && IsFiniteVector(customAnchor.Value))
            {
                _anchorPosition = ClampToWorldBounds(customAnchor.Value);
            }
            else
            {
                _anchorPosition = ClampToWorldBounds(_anchorPosition);
            }

            _hasWaypoint = false;
            _isPaused = false;
            _pauseRemainingSeconds = 0f;
            _stagnationTimerSeconds = 0f;
            _bestDistanceToWaypoint = float.MaxValue;
            _currentWaypoint = _anchorPosition;
            _ambientLookTarget = RollAmbientLookTarget(_anchorPosition);
        }

        public void SetWorldBounds(float minBoundMeters, float maxBoundMeters)
        {
            Config = Config.WithWorldBounds(minBoundMeters, maxBoundMeters);
            _anchorPosition = ClampToWorldBounds(_anchorPosition);
            _currentWaypoint = ClampToWorldBounds(_currentWaypoint);
            _ambientLookTarget = ClampToWorldBounds(_ambientLookTarget);
            if (_hordeMarchTarget.HasValue)
            {
                _hordeMarchTarget = ClampToWorldBounds(_hordeMarchTarget.Value);
            }
        }

        public void OverrideCurrentWaypoint(SimVector3 snappedWaypoint)
        {
            if (!IsFiniteVector(snappedWaypoint))
            {
                return;
            }

            _currentWaypoint = ClampToWorldBounds(snappedWaypoint);
            _hasWaypoint = true;
            _isPaused = false;
            _pauseRemainingSeconds = 0f;
            _stagnationTimerSeconds = 0f;
            _bestDistanceToWaypoint = float.MaxValue;
            _ambientLookTarget = _currentWaypoint;
        }

        public void NotifyWaypointUnreachable()
        {
            _hasWaypoint = false;
            _isPaused = false;
            _pauseRemainingSeconds = 0f;
            _stagnationTimerSeconds = 0f;
            _bestDistanceToWaypoint = float.MaxValue;
        }

        public void SetHordeMarchTarget(SimVector3? rallyPoint)
        {
            if (!rallyPoint.HasValue)
            {
                ClearHordeMarchTarget();
                return;
            }

            if (!IsFiniteVector(rallyPoint.Value))
            {
                return;
            }

            SimVector3 clampedRally = ClampToWorldBounds(rallyPoint.Value);
            bool enteringMarch = !_hordeMarchTarget.HasValue;
            bool rallyShiftedFar = _hordeMarchTarget.HasValue &&
                SimVector3.DistanceXZ(_hordeMarchTarget.Value, clampedRally) >= HordeRallyRepathThresholdMeters;

            if (enteringMarch)
            {
                _hordePersonalOffset = RollHordePersonalOffset();
            }

            _hordeMarchTarget = clampedRally;
            if (enteringMarch || rallyShiftedFar)
            {
                _isPaused = false;
                _pauseRemainingSeconds = 0f;
                _stagnationTimerSeconds = 0f;
                _bestDistanceToWaypoint = float.MaxValue;
                _currentWaypoint = ClampToWorldBounds(clampedRally + _hordePersonalOffset);
                _hasWaypoint = true;
                _ambientLookTarget = _currentWaypoint;
            }
        }

        public void ClearHordeMarchTarget()
        {
            if (!_hordeMarchTarget.HasValue)
            {
                return;
            }

            _hordeMarchTarget = null;
            _hordePersonalOffset = SimVector3.Zero;
            if (Config.ReanchorAfterAlert && _hasLastTickPosition)
            {
                _anchorPosition = ClampToWorldBounds(_lastTickPosition);
            }

            _hasWaypoint = false;
            _isPaused = false;
            _pauseRemainingSeconds = 0f;
            _stagnationTimerSeconds = 0f;
            _bestDistanceToWaypoint = float.MaxValue;
        }

        public void OnAlertEnded(SimVector3 currentPosition)
        {
            if (IsFiniteVector(currentPosition))
            {
                _lastTickPosition = currentPosition;
                _hasLastTickPosition = true;
                if (Config.ReanchorAfterAlert)
                {
                    _anchorPosition = ClampToWorldBounds(currentPosition);
                }
            }

            _hasWaypoint = false;
            _isPaused = false;
            _pauseRemainingSeconds = 0f;
            _stagnationTimerSeconds = 0f;
            _bestDistanceToWaypoint = float.MaxValue;
        }

        public void Tick(
            float dt,
            SimVector3 selfPosition,
            float patrolSpeed,
            out SimVector3 targetDestination,
            out float desiredMoveSpeed,
            out bool isPaused,
            out SimVector3 ambientLookTarget)
        {
            if (IsFiniteVector(selfPosition))
            {
                _lastTickPosition = selfPosition;
                _hasLastTickPosition = true;
            }

            if (_hordeMarchTarget.HasValue)
            {
                TickHordeMarch(dt, selfPosition, patrolSpeed, out targetDestination, out desiredMoveSpeed, out isPaused, out ambientLookTarget);
                return;
            }

            if (!Config.Enabled)
            {
                _isPaused = false;
                _currentWaypoint = _homePosition;
                _ambientLookTarget = _homePosition;
                targetDestination = _homePosition;
                desiredMoveSpeed = patrolSpeed;
                isPaused = false;
                ambientLookTarget = _homePosition;
                return;
            }

            if (_isPaused)
            {
                _pauseRemainingSeconds -= dt;
                if (_pauseRemainingSeconds > 0f)
                {
                    targetDestination = selfPosition;
                    desiredMoveSpeed = 0f;
                    isPaused = true;
                    ambientLookTarget = _ambientLookTarget;
                    return;
                }

                _isPaused = false;
                _pauseRemainingSeconds = 0f;
                SelectNewFreeRoamWaypoint(selfPosition);
            }
            else if (!_hasWaypoint)
            {
                SelectNewFreeRoamWaypoint(selfPosition);
            }

            float distToWp = SimVector3.DistanceXZ(selfPosition, _currentWaypoint);
            if (distToWp <= ArrivalRadiusMeters)
            {
                EnterPause(selfPosition, RollPauseSeconds(Config.MinPauseSeconds, Config.MaxPauseSeconds));
                targetDestination = selfPosition;
                desiredMoveSpeed = 0f;
                isPaused = true;
                ambientLookTarget = _ambientLookTarget;
                return;
            }

            if (distToWp < _bestDistanceToWaypoint - ProgressEpsilonMeters)
            {
                _bestDistanceToWaypoint = distToWp;
                _stagnationTimerSeconds = 0f;
            }
            else
            {
                _stagnationTimerSeconds += dt;
                if (_stagnationTimerSeconds >= StagnationTimeoutSeconds)
                {
                    EnterPause(selfPosition, RollPauseSeconds(Config.MinPauseSeconds, Config.MaxPauseSeconds));
                    targetDestination = selfPosition;
                    desiredMoveSpeed = 0f;
                    isPaused = true;
                    ambientLookTarget = _ambientLookTarget;
                    return;
                }
            }

            targetDestination = _currentWaypoint;
            desiredMoveSpeed = patrolSpeed;
            isPaused = false;
            ambientLookTarget = _currentWaypoint;
        }

        private void TickHordeMarch(
            float dt,
            SimVector3 selfPosition,
            float patrolSpeed,
            out SimVector3 targetDestination,
            out float desiredMoveSpeed,
            out bool isPaused,
            out SimVector3 ambientLookTarget)
        {
            SimVector3 rally = _hordeMarchTarget.Value;

            if (_isPaused)
            {
                _pauseRemainingSeconds -= dt;
                if (_pauseRemainingSeconds > 0f)
                {
                    targetDestination = selfPosition;
                    desiredMoveSpeed = 0f;
                    isPaused = true;
                    ambientLookTarget = _ambientLookTarget;
                    return;
                }

                _isPaused = false;
                _pauseRemainingSeconds = 0f;
                _hordePersonalOffset = RollHordePersonalOffset();
                AssignWaypoint(ClampToWorldBounds(new SimVector3(rally.X + _hordePersonalOffset.X, selfPosition.Y, rally.Z + _hordePersonalOffset.Z)));
            }
            else if (!_hasWaypoint)
            {
                AssignWaypoint(ClampToWorldBounds(new SimVector3(rally.X + _hordePersonalOffset.X, selfPosition.Y, rally.Z + _hordePersonalOffset.Z)));
            }

            float distToWp = SimVector3.DistanceXZ(selfPosition, _currentWaypoint);
            if (distToWp <= ArrivalRadiusMeters)
            {
                float pauseMin = Math.Min(Config.MinPauseSeconds, 2.0f);
                float pauseMax = Math.Max(pauseMin, Math.Min(Config.MaxPauseSeconds, 4.5f));
                EnterPause(selfPosition, RollPauseSeconds(pauseMin, pauseMax));
                targetDestination = selfPosition;
                desiredMoveSpeed = 0f;
                isPaused = true;
                ambientLookTarget = _ambientLookTarget;
                return;
            }

            if (distToWp < _bestDistanceToWaypoint - ProgressEpsilonMeters)
            {
                _bestDistanceToWaypoint = distToWp;
                _stagnationTimerSeconds = 0f;
            }
            else
            {
                _stagnationTimerSeconds += dt;
                if (_stagnationTimerSeconds >= StagnationTimeoutSeconds)
                {
                    _hordePersonalOffset = RollHordePersonalOffset();
                    float pauseMin = Math.Min(Config.MinPauseSeconds, 1.5f);
                    float pauseMax = Math.Max(pauseMin, Math.Min(Config.MaxPauseSeconds, 3.5f));
                    EnterPause(selfPosition, RollPauseSeconds(pauseMin, pauseMax));
                    targetDestination = selfPosition;
                    desiredMoveSpeed = 0f;
                    isPaused = true;
                    ambientLookTarget = _ambientLookTarget;
                    return;
                }
            }

            targetDestination = _currentWaypoint;
            desiredMoveSpeed = patrolSpeed;
            isPaused = false;
            ambientLookTarget = _currentWaypoint;
        }

        private void EnterPause(SimVector3 selfPosition, float durationSeconds)
        {
            _isPaused = true;
            _hasWaypoint = false;
            _pauseRemainingSeconds = Math.Max(0f, durationSeconds);
            _stagnationTimerSeconds = 0f;
            _bestDistanceToWaypoint = float.MaxValue;
            _ambientLookTarget = RollAmbientLookTarget(selfPosition);
        }

        private void SelectNewFreeRoamWaypoint(SimVector3 selfPosition)
        {
            float radius = Config.RoamRadiusMeters;
            if (radius <= 0.1f)
            {
                AssignWaypoint(ClampToWorldBounds(_anchorPosition));
                return;
            }

            float maxStep = Math.Min(Config.MaxStepMeters, Math.Max(Config.MinStepMeters, radius));
            float minStep = Math.Min(Config.MinStepMeters, maxStep);
            float minAcceptableDist = Math.Min(ArrivalRadiusMeters + 0.75f, Math.Max(0.5f, maxStep * 0.4f));

            SimVector3 fromAnchor = new SimVector3(selfPosition.X - _anchorPosition.X, 0f, selfPosition.Z - _anchorPosition.Z);
            float distFromAnchor = SimVector3.DistanceXZ(selfPosition, _anchorPosition);
            bool biasInward = distFromAnchor > radius * 0.72f;
            double inwardAngle = Math.Atan2(-fromAnchor.Z, -fromAnchor.X);

            SimVector3 bestCandidate = _anchorPosition;
            float bestDist = -1f;

            for (int attempt = 0; attempt < 6; attempt++)
            {
                double angle;
                if (biasInward && attempt < 4)
                {
                    double jitter = (DeterministicRng.NextUnitDouble(ref _rngState) * 2.0 - 1.0) * (70.0 * Math.PI / 180.0);
                    angle = inwardAngle + jitter;
                }
                else
                {
                    angle = DeterministicRng.NextUnitDouble(ref _rngState) * Math.PI * 2.0;
                }

                float step = (float)(minStep + DeterministicRng.NextUnitDouble(ref _rngState) * (maxStep - minStep));
                SimVector3 candidate = new SimVector3(
                    selfPosition.X + (float)Math.Cos(angle) * step,
                    selfPosition.Y,
                    selfPosition.Z + (float)Math.Sin(angle) * step);

                float candFromAnchor = SimVector3.DistanceXZ(candidate, _anchorPosition);
                if (candFromAnchor > radius)
                {
                    SimVector3 dir = new SimVector3(candidate.X - _anchorPosition.X, 0f, candidate.Z - _anchorPosition.Z).NormalizedXZ();
                    float pulledRadius = radius * 0.95f;
                    candidate = new SimVector3(
                        _anchorPosition.X + dir.X * pulledRadius,
                        selfPosition.Y,
                        _anchorPosition.Z + dir.Z * pulledRadius);
                }

                candidate = ClampToWorldBounds(candidate);
                float moveDist = SimVector3.DistanceXZ(selfPosition, candidate);
                if (moveDist > bestDist)
                {
                    bestDist = moveDist;
                    bestCandidate = candidate;
                }

                if (moveDist >= minAcceptableDist)
                {
                    AssignWaypoint(candidate);
                    return;
                }
            }

            if (bestDist < minAcceptableDist && Config.HasWorldBounds)
            {
                float center = (Config.WorldMinBoundMeters + Config.WorldMaxBoundMeters) * 0.5f;
                SimVector3 toCenter = new SimVector3(center - selfPosition.X, 0f, center - selfPosition.Z).NormalizedXZ();
                if (!toCenter.Equals(SimVector3.Zero))
                {
                    bestCandidate = ClampToWorldBounds(new SimVector3(
                        selfPosition.X + toCenter.X * minStep,
                        selfPosition.Y,
                        selfPosition.Z + toCenter.Z * minStep));
                }
            }

            AssignWaypoint(bestCandidate);
        }

        private void AssignWaypoint(SimVector3 waypoint)
        {
            _currentWaypoint = waypoint;
            _hasWaypoint = true;
            _stagnationTimerSeconds = 0f;
            _bestDistanceToWaypoint = float.MaxValue;
            _ambientLookTarget = waypoint;
        }

        private float RollPauseSeconds(float minPause, float maxPause)
        {
            if (maxPause <= minPause)
            {
                return Math.Max(0f, minPause);
            }

            return (float)(minPause + DeterministicRng.NextUnitDouble(ref _rngState) * (maxPause - minPause));
        }

        private SimVector3 RollHordePersonalOffset()
        {
            double angle = DeterministicRng.NextUnitDouble(ref _rngState) * Math.PI * 2.0;
            float dist = (float)(HordeOffsetMinMeters + DeterministicRng.NextUnitDouble(ref _rngState) * (HordeOffsetMaxMeters - HordeOffsetMinMeters));
            return new SimVector3((float)Math.Cos(angle) * dist, 0f, (float)Math.Sin(angle) * dist);
        }

        private SimVector3 RollAmbientLookTarget(SimVector3 origin)
        {
            double angle = DeterministicRng.NextUnitDouble(ref _rngState) * Math.PI * 2.0;
            float dist = (float)(AmbientLookMinMeters + DeterministicRng.NextUnitDouble(ref _rngState) * (AmbientLookMaxMeters - AmbientLookMinMeters));
            SimVector3 look = new SimVector3(
                origin.X + (float)Math.Cos(angle) * dist,
                origin.Y,
                origin.Z + (float)Math.Sin(angle) * dist);
            return ClampToWorldBounds(look);
        }

        private SimVector3 ClampToWorldBounds(SimVector3 position)
        {
            if (!Config.HasWorldBounds)
            {
                return position;
            }

            return new SimVector3(
                Math.Clamp(position.X, Config.WorldMinBoundMeters, Config.WorldMaxBoundMeters),
                position.Y,
                Math.Clamp(position.Z, Config.WorldMinBoundMeters, Config.WorldMaxBoundMeters));
        }

        private static bool IsFiniteVector(SimVector3 v) =>
            SimMath.IsFinite(v.X) && SimMath.IsFinite(v.Y) && SimMath.IsFinite(v.Z);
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
        public bool EnteredChaseThisTick { get; }
        public bool IsRoamingPaused { get; }
        public SimVector3 AmbientLookTarget { get; }

        public bool ShouldAttackRaider => ShouldAttackTarget && TargetFaction == CombatFaction.Raider;

        public EnemyTickDecision(
            EnemyAiState state,
            SimVector3 targetDestination,
            float desiredMoveSpeed,
            bool shouldAttackPlayer,
            int attackDamage,
            float infectionChance)
            : this(state, targetDestination, desiredMoveSpeed, shouldAttackPlayer, CombatFaction.Player, 0, attackDamage, infectionChance, false, false, targetDestination)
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
            : this(state, targetDestination, desiredMoveSpeed, shouldAttackTarget, targetFaction, targetEntityId, attackDamage, infectionChance, false, false, targetDestination)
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
            float infectionChance,
            bool enteredChaseThisTick,
            bool isRoamingPaused,
            SimVector3 ambientLookTarget)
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
            EnteredChaseThisTick = enteredChaseThisTick;
            IsRoamingPaused = isRoamingPaused;
            AmbientLookTarget = ambientLookTarget;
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
        private const uint RoamSeedSalt = 0x5A524F4Du;

        private readonly RoamWanderController _roam;
        private float _attackCooldownRemaining;
        private float _loseSightTimerRemaining;
        private float _investigateTimerRemaining;
        private long _lastProcessedNoiseId;
        private bool _enteredChaseViaHerding;

        public int EnemyId { get; }
        public EnemyArchetypeConfig Config { get; }
        public EnemyAiState State { get; private set; }
        public int CurrentHp { get; private set; }
        public bool IsDead => State == EnemyAiState.Dead || CurrentHp <= 0;
        public SimVector3 HomePosition { get; }
        public SimVector3 CurrentTargetPosition { get; private set; }
        public long LastHeardNoiseId => _lastProcessedNoiseId;
        public RoamBehaviorConfig RoamConfig => _roam.Config;
        public SimVector3 RoamAnchorPosition => _roam.AnchorPosition;
        public SimVector3 CurrentRoamWaypoint => _roam.CurrentWaypoint;
        public bool IsRoamingPaused => _roam.IsPaused;
        public SimVector3 AmbientLookTarget => _roam.AmbientLookTarget;

        public EnemyAgentState(int enemyId, EnemyArchetypeConfig config, SimVector3 homePosition)
        {
            EnemyId = enemyId;
            Config = config ?? throw new ArgumentNullException(nameof(config));
            HomePosition = homePosition;
            _roam = new RoamWanderController(RoamBehaviorConfig.DefaultOutdoor);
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
            _enteredChaseViaHerding = false;
            _roam.Reset(HomePosition, EnemyId, RoamSeedSalt);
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

        public void SetHordeMarchTarget(SimVector3? rallyPoint)
        {
            _roam.SetHordeMarchTarget(rallyPoint);
        }

        public void ClearHordeMarchTarget()
        {
            _roam.ClearHordeMarchTarget();
        }

        /// <summary>
        /// Pulls a calm or investigating zombie into Chase toward a nearby alert without triggering
        /// cascading EnteredChaseThisTick herding chains.
        /// </summary>
        public bool ReceiveHerdingPull(SimVector3 threatPosition, float graceSecondsMultiplier = 0.75f)
        {
            if (IsDead)
            {
                return false;
            }

            if (State != EnemyAiState.IdlePatrol && State != EnemyAiState.InvestigateNoise)
            {
                return false;
            }

            if (!SimMath.IsFinite(threatPosition.X) || !SimMath.IsFinite(threatPosition.Y) || !SimMath.IsFinite(threatPosition.Z))
            {
                return false;
            }

            float mul = SimMath.ClampFinite(graceSecondsMultiplier, 0.1f, 2.0f, 0.75f);
            CurrentTargetPosition = threatPosition;
            _loseSightTimerRemaining = Math.Max(0.25f, Config.LoseSightGraceSeconds * mul);
            State = EnemyAiState.Chase;
            _enteredChaseViaHerding = true;
            return true;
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
            _enteredChaseViaHerding = false;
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
            IReadOnlyList<AiTargetCandidate> hostileTargets,
            NoiseEventBus noiseBus)
        {
            if (IsDead)
            {
                return new EnemyTickDecision(EnemyAiState.Dead, selfPosition, 0f, false, CombatFaction.Player, -1, 0, 0f, false, false, selfPosition);
            }

            EnemyAiState previousState = State;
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
                bool enteredChase = (previousState == EnemyAiState.IdlePatrol || previousState == EnemyAiState.InvestigateNoise) &&
                    !_enteredChaseViaHerding;
                _enteredChaseViaHerding = false;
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
                        infectionChance,
                        enteredChase,
                        false,
                        bestTarget.Position);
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
                    0f,
                    enteredChase,
                    false,
                    bestTarget.Position);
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
                    _enteredChaseViaHerding = false;
                    State = EnemyAiState.InvestigateNoise;
                }
            }

            // 3) State continuation when sight is lost
            if (State == EnemyAiState.Chase || State == EnemyAiState.Attack)
            {
                if (!anyLivingTarget)
                {
                    _enteredChaseViaHerding = false;
                    State = EnemyAiState.IdlePatrol;
                    _roam.OnAlertEnded(selfPosition);
                }
                else
                {
                    _loseSightTimerRemaining -= dt;
                    if (_loseSightTimerRemaining <= 0f)
                    {
                        _enteredChaseViaHerding = false;
                        State = EnemyAiState.InvestigateNoise;
                        _investigateTimerRemaining = Config.InvestigateTimeoutSeconds * 0.6f;
                    }
                    else
                    {
                        State = EnemyAiState.Chase;
                        return new EnemyTickDecision(
                            EnemyAiState.Chase,
                            CurrentTargetPosition,
                            Config.ChaseSpeed,
                            false,
                            CombatFaction.Player,
                            -1,
                            0,
                            0f,
                            false,
                            false,
                            CurrentTargetPosition);
                    }
                }
            }

            if (State == EnemyAiState.InvestigateNoise)
            {
                _investigateTimerRemaining -= dt;
                float distToInvestigate = SimVector3.DistanceXZ(selfPosition, CurrentTargetPosition);
                if (_investigateTimerRemaining <= 0f || distToInvestigate <= ArrivalToleranceMeters)
                {
                    _enteredChaseViaHerding = false;
                    State = EnemyAiState.IdlePatrol;
                    _roam.OnAlertEnded(selfPosition);
                }
                else
                {
                    float investigateSpeed = Config.Archetype == EnemyArchetype.Runner ? Config.ChaseSpeed * 0.85f : Config.ChaseSpeed * 0.9f;
                    return new EnemyTickDecision(
                        EnemyAiState.InvestigateNoise,
                        CurrentTargetPosition,
                        investigateSpeed,
                        false,
                        CombatFaction.Player,
                        -1,
                        0,
                        0f,
                        false,
                        false,
                        CurrentTargetPosition);
                }
            }

            // Default: IdlePatrol free-roam (or loose horde march around rally point)
            _enteredChaseViaHerding = false;
            State = EnemyAiState.IdlePatrol;
            _roam.Tick(
                dt,
                selfPosition,
                Config.PatrolSpeed,
                out SimVector3 roamDest,
                out float roamSpeed,
                out bool isPaused,
                out SimVector3 ambientLook);
            CurrentTargetPosition = roamDest;
            return new EnemyTickDecision(
                EnemyAiState.IdlePatrol,
                roamDest,
                roamSpeed,
                false,
                CombatFaction.Player,
                -1,
                0,
                0f,
                false,
                isPaused,
                ambientLook);
        }
    }
}
