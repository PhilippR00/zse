using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    public sealed class OutpostBuildingCandidate
    {
        public string BuildingId { get; }
        public SimVector3 Center { get; }
        public float FootprintAreaSqM { get; }
        public float FootprintHalfWidthX { get; }
        public float FootprintHalfDepthZ { get; }
        public float YawDegrees { get; }
        public bool IsMainPoi { get; }
        public int GroundFloorSpawnPointCount { get; }
        public IReadOnlyList<SimVector3> GroundFloorSpawnPoints { get; }

        public OutpostBuildingCandidate(
            string buildingId,
            SimVector3 center,
            float footprintAreaSqM,
            float yawDegrees = 0f,
            bool isMainPoi = false,
            int groundFloorSpawnPointCount = 0)
            : this(
                buildingId,
                center,
                footprintAreaSqM,
                yawDegrees,
                isMainPoi,
                null,
                groundFloorSpawnPointCount,
                0f,
                0f)
        {
        }

        public OutpostBuildingCandidate(
            string buildingId,
            SimVector3 center,
            float footprintAreaSqM,
            float yawDegrees,
            bool isMainPoi,
            IReadOnlyList<SimVector3> groundFloorSpawnPoints)
            : this(
                buildingId,
                center,
                footprintAreaSqM,
                yawDegrees,
                isMainPoi,
                groundFloorSpawnPoints,
                groundFloorSpawnPoints != null ? groundFloorSpawnPoints.Count : 0,
                0f,
                0f)
        {
        }

        public OutpostBuildingCandidate(
            string buildingId,
            SimVector3 center,
            float footprintAreaSqM,
            float yawDegrees,
            bool isMainPoi,
            IReadOnlyList<SimVector3> groundFloorSpawnPoints,
            float footprintHalfWidthX,
            float footprintHalfDepthZ)
            : this(
                buildingId,
                center,
                footprintAreaSqM,
                yawDegrees,
                isMainPoi,
                groundFloorSpawnPoints,
                groundFloorSpawnPoints != null ? groundFloorSpawnPoints.Count : 0,
                footprintHalfWidthX,
                footprintHalfDepthZ)
        {
        }

        private OutpostBuildingCandidate(
            string buildingId,
            SimVector3 center,
            float footprintAreaSqM,
            float yawDegrees,
            bool isMainPoi,
            IReadOnlyList<SimVector3> groundFloorSpawnPoints,
            int groundFloorSpawnPointCount,
            float footprintHalfWidthX,
            float footprintHalfDepthZ)
        {
            BuildingId = buildingId != null ? buildingId.Trim() : string.Empty;
            Center = center;
            FootprintAreaSqM = Math.Max(0f, SimMath.SanitizeFinite(footprintAreaSqM, 0f));
            float fallbackHalf = Math.Clamp((float)Math.Sqrt(Math.Max(25f, FootprintAreaSqM)) * 0.52f, 4.2f, 11.5f);
            float safeHalfX = SimMath.SanitizeFinite(footprintHalfWidthX, 0f);
            float safeHalfZ = SimMath.SanitizeFinite(footprintHalfDepthZ, 0f);
            FootprintHalfWidthX = safeHalfX > 0.5f ? Math.Clamp(safeHalfX, 2.0f, 18.0f) : fallbackHalf;
            FootprintHalfDepthZ = safeHalfZ > 0.5f ? Math.Clamp(safeHalfZ, 2.0f, 18.0f) : fallbackHalf;
            YawDegrees = SimMath.SanitizeFinite(yawDegrees, 0f);
            IsMainPoi = isMainPoi;
            GroundFloorSpawnPoints = groundFloorSpawnPoints ?? Array.Empty<SimVector3>();
            GroundFloorSpawnPointCount = Math.Max(GroundFloorSpawnPoints.Count, Math.Max(0, groundFloorSpawnPointCount));
        }
    }

    public readonly struct OutpostDressingPropSpec
    {
        public string PropId { get; }
        public SimVector3 LocalOffset { get; }
        public SimVector3 WorldPosition { get; }
        public float YawDegrees { get; }
        public bool IsTripwire { get; }
        public bool IsLootChest { get; }
        public bool IsLightSource { get; }
        public float NoiseRadiusMeters { get; }

        public OutpostDressingPropSpec(
            string propId,
            SimVector3 localOffset,
            SimVector3 worldPosition,
            float yawDegrees,
            bool isTripwire = false,
            bool isLootChest = false,
            bool isLightSource = false,
            float noiseRadiusMeters = 0f)
        {
            PropId = propId ?? string.Empty;
            LocalOffset = localOffset;
            WorldPosition = worldPosition;
            YawDegrees = yawDegrees;
            IsTripwire = isTripwire;
            IsLootChest = isLootChest;
            IsLightSource = isLightSource;
            NoiseRadiusMeters = Math.Max(0f, noiseRadiusMeters);
        }
    }

    public readonly struct OutpostLootStackSpec
    {
        public string ItemId { get; }
        public int Quantity { get; }
        public bool PreferSecure { get; }

        public OutpostLootStackSpec(string itemId, int quantity, bool preferSecure)
        {
            ItemId = itemId ?? string.Empty;
            Quantity = Math.Max(1, quantity);
            PreferSecure = preferSecure;
        }
    }

    public sealed class RaiderOutpostPlan
    {
        public string SectorId { get; }
        public int RaidSeed { get; }
        public int SectorRiskTier { get; }
        public OutpostBuildingCandidate Building { get; }
        public IReadOnlyList<RaiderRole> Roster { get; }
        public IReadOnlyList<OutpostDressingPropSpec> DressingProps { get; }
        public IReadOnlyList<OutpostDressingPropSpec> Tripwires { get; }
        public OutpostDressingPropSpec ChestSpec { get; }
        public IReadOnlyList<OutpostLootStackSpec> ChestLoot { get; }
        public bool MeetsAllDistanceRules { get; }
        public float MinPlayerSpawnDistanceMeters { get; }
        public float MinExfilDistanceMeters { get; }
        public float MinMainPoiDistanceMeters { get; }
        public int SpotLightBudgetUsed { get; }
        public bool IsValid => Building != null;

        public RaiderOutpostPlan(
            string sectorId,
            int raidSeed,
            int sectorRiskTier,
            OutpostBuildingCandidate building,
            IReadOnlyList<RaiderRole> roster,
            IReadOnlyList<OutpostDressingPropSpec> dressingProps,
            IReadOnlyList<OutpostDressingPropSpec> tripwires,
            OutpostDressingPropSpec chestSpec,
            IReadOnlyList<OutpostLootStackSpec> chestLoot,
            bool meetsAllDistanceRules,
            float minPlayerSpawnDistanceMeters,
            float minExfilDistanceMeters,
            float minMainPoiDistanceMeters,
            int spotLightBudgetUsed)
        {
            SectorId = sectorId ?? string.Empty;
            RaidSeed = raidSeed;
            SectorRiskTier = Math.Clamp(sectorRiskTier, 1, 6);
            Building = building;
            Roster = roster ?? Array.Empty<RaiderRole>();
            DressingProps = dressingProps ?? Array.Empty<OutpostDressingPropSpec>();
            Tripwires = tripwires ?? Array.Empty<OutpostDressingPropSpec>();
            ChestSpec = chestSpec;
            ChestLoot = chestLoot ?? Array.Empty<OutpostLootStackSpec>();
            MeetsAllDistanceRules = meetsAllDistanceRules;
            MinPlayerSpawnDistanceMeters = minPlayerSpawnDistanceMeters;
            MinExfilDistanceMeters = minExfilDistanceMeters;
            MinMainPoiDistanceMeters = minMainPoiDistanceMeters;
            SpotLightBudgetUsed = Math.Max(0, spotLightBudgetUsed);
        }
    }

    public sealed class RoamingRaiderSquadPlan
    {
        public int SquadIndex { get; }
        public string SquadId { get; }
        public IReadOnlyList<RaiderRole> Roles { get; }
        public IReadOnlyList<SimVector3> PatrolLoopWaypoints { get; }
        public float TotalLoopLengthMeters { get; }
        public float MinPlayerSpawnDistanceMeters { get; }

        public RoamingRaiderSquadPlan(
            int squadIndex,
            string squadId,
            IReadOnlyList<RaiderRole> roles,
            IReadOnlyList<SimVector3> patrolLoopWaypoints,
            float totalLoopLengthMeters,
            float minPlayerSpawnDistanceMeters)
        {
            SquadIndex = squadIndex;
            SquadId = squadId ?? string.Empty;
            Roles = roles ?? Array.Empty<RaiderRole>();
            PatrolLoopWaypoints = patrolLoopWaypoints ?? Array.Empty<SimVector3>();
            TotalLoopLengthMeters = Math.Max(0f, totalLoopLengthMeters);
            MinPlayerSpawnDistanceMeters = minPlayerSpawnDistanceMeters;
        }
    }

    /// <summary>
    /// Deterministic pure-C# planner for seed-rotating Raider outposts, sector-scaled rosters,
    /// props/tripwires, and spot-light budgets. Never selects a main POI (<c>IsMainPoi</c> or <c>poi_*</c>).
    /// Zero static reference fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public static class RaiderOutpostPlanner
    {
        public const string PropSandbagCluster = "Prop_SandbagCluster";
        public const string PropJerseyBarrier = "Prop_JerseyBarrier";
        public const string PropBurnBarrel = "Prop_Raider_BurnBarrel";
        public const string PropBanner = "Prop_Raider_Banner";
        public const string PropOutpostChest = "Prop_Raider_OutpostChest";
        public const string PropTripwireCan = "Prop_Raider_TripwireCan";

        private readonly struct ScoredCandidate
        {
            public OutpostBuildingCandidate Candidate { get; }
            public float Score { get; }
            public float MinPlayerDist { get; }
            public float MinExfilDist { get; }
            public float MinPoiDist { get; }

            public ScoredCandidate(
                OutpostBuildingCandidate candidate,
                float score,
                float minPlayerDist,
                float minExfilDist,
                float minPoiDist)
            {
                Candidate = candidate;
                Score = score;
                MinPlayerDist = minPlayerDist;
                MinExfilDist = minExfilDist;
                MinPoiDist = minPoiDist;
            }
        }

        public static bool IsMainPoiCandidate(OutpostBuildingCandidate candidate)
        {
            if (candidate == null || candidate.IsMainPoi)
            {
                return true;
            }

            string id = candidate.BuildingId;
            return !string.IsNullOrEmpty(id) &&
                   id.TrimStart().StartsWith("poi_", StringComparison.OrdinalIgnoreCase);
        }

        public static int ResolveSectorRiskTier(string sectorId)
        {
            if (string.IsNullOrWhiteSpace(sectorId))
            {
                return 1;
            }

            string lower = sectorId.Trim().ToLowerInvariant();
            if (lower.Contains("sector_06") || lower.Contains("map06") || lower.Contains("chemiepark")) return 6;
            if (lower.Contains("sector_05") || lower.Contains("map05") || lower.Contains("bahnhof")) return 5;
            if (lower.Contains("sector_04") || lower.Contains("map04") || lower.Contains("klinik")) return 4;
            if (lower.Contains("sector_03") || lower.Contains("map03") || lower.Contains("klaerwerk")) return 3;
            if (lower.Contains("sector_02") || lower.Contains("map02") || lower.Contains("altstadt")) return 2;
            return 1;
        }

        public static bool IsHighRiskSector(string sectorId)
        {
            return ResolveSectorRiskTier(sectorId) >= 4;
        }

        public static OutpostBuildingCandidate SelectOutpost(
            string sectorId,
            int raidSeed,
            IReadOnlyList<OutpostBuildingCandidate> candidates,
            IReadOnlyList<SimVector3> playerSpawns,
            IReadOnlyList<SimVector3> exfilPositions,
            IReadOnlyList<SimVector3> mainPoiPositions,
            LivingWorldConfig config = null)
        {
            LivingWorldConfig cfg = config ?? LivingWorldConfig.Default();
            if (candidates == null || candidates.Count == 0)
            {
                return null;
            }

            // Hard rule: never pick any main POI or poi_* building under any circumstance.
            var eligible = new List<ScoredCandidate>(candidates.Count);
            for (int i = 0; i < candidates.Count; i++)
            {
                OutpostBuildingCandidate cand = candidates[i];
                if (IsMainPoiCandidate(cand))
                {
                    continue;
                }

                float minPlayer = ComputeMinDistanceXZ(cand.Center, playerSpawns);
                float minExfil = ComputeMinDistanceXZ(cand.Center, exfilPositions);
                float minPoi = ComputeMinDistanceXZ(cand.Center, mainPoiPositions);
                float score = ScoreCandidate(cand);
                eligible.Add(new ScoredCandidate(cand, score, minPlayer, minExfil, minPoi));
            }

            if (eligible.Count == 0)
            {
                return null;
            }

            float reqPlayer = cfg.RaiderOutpostMinPlayerSpawnDistanceMeters;
            float reqExfil = cfg.RaiderOutpostMinExfilDistanceMeters;
            float reqPoi = cfg.RaiderOutpostMinMainPoiDistanceMeters;

            List<ScoredCandidate> pool = FilterByDistances(eligible, reqPlayer, reqExfil, reqPoi);
            if (pool.Count == 0)
            {
                // Tiered fallback for compact sectors/test fixtures while STILL forbidding main POIs.
                pool = FilterByDistances(eligible, Math.Min(reqPlayer, 75f), Math.Min(reqExfil, 55f), Math.Min(reqPoi, 25f));
            }

            if (pool.Count == 0)
            {
                pool = FilterByDistances(eligible, Math.Min(reqPlayer, 50f), 0f, Math.Min(reqPoi, 20f));
            }

            if (pool.Count == 0)
            {
                pool = new List<ScoredCandidate>(eligible);
                pool.Sort((a, b) =>
                {
                    float distA = Math.Min(a.MinPlayerDist, a.MinPoiDist);
                    float distB = Math.Min(b.MinPlayerDist, b.MinPoiDist);
                    int cmp = distB.CompareTo(distA);
                    if (cmp != 0) return cmp;
                    cmp = b.Score.CompareTo(a.Score);
                    return cmp != 0 ? cmp : string.CompareOrdinal(a.Candidate.BuildingId, b.Candidate.BuildingId);
                });
            }
            else
            {
                pool.Sort((a, b) =>
                {
                    int cmp = b.Score.CompareTo(a.Score);
                    if (cmp != 0) return cmp;
                    return string.CompareOrdinal(a.Candidate.BuildingId, b.Candidate.BuildingId);
                });
            }

            int poolMin = Math.Max(1, cfg.RaiderOutpostCandidatePoolMin);
            int poolMax = Math.Max(poolMin, cfg.RaiderOutpostCandidatePoolMax);
            int poolCount = Math.Min(pool.Count, Math.Clamp(pool.Count, Math.Min(pool.Count, poolMin), poolMax));
            if (poolCount <= 1)
            {
                return pool[0].Candidate;
            }

            uint rng = DeterministicRng.MixSeed(raidSeed, LivingWorldInternalMath.ComputeStableHash(sectorId) ^ 0x4F555450u);
            int chosenIndex = (int)(DeterministicRng.NextUInt(ref rng) % (uint)poolCount);
            return pool[chosenIndex].Candidate;
        }

        public static List<RaiderRole> BuildOutpostRoster(string sectorId, int raidSeed)
        {
            int riskTier = ResolveSectorRiskTier(sectorId);
            uint rng = DeterministicRng.MixSeed(raidSeed, LivingWorldInternalMath.ComputeStableHash(sectorId) ^ 0x524F5354u);
            var roster = new List<RaiderRole>(7);

            // Mandatory leadership & backbone in every outpost.
            roster.Add(RaiderRole.Leader);
            roster.Add(RaiderRole.Marksman);
            roster.Add(RaiderRole.Breacher);
            roster.Add(RaiderRole.Scout);

            if (riskTier <= 3)
            {
                // Sectors 01-03: 4-5 raiders (1x Leader, 1x Marksman, 1-2x Scout, 1x Breacher)
                if ((DeterministicRng.NextUInt(ref rng) & 1u) == 1u)
                {
                    roster.Add(RaiderRole.Scout);
                }

                return roster;
            }

            // Sectors 04-06: 5-7 raiders (1x Leader, 1-2x Marksman, 1-2x Scout, 2x Breacher)
            roster.Add(RaiderRole.Breacher);
            int extras = LivingWorldInternalMath.RollInclusive(ref rng, 0, 2);
            if (extras == 1)
            {
                roster.Add((DeterministicRng.NextUInt(ref rng) & 1u) == 0u ? RaiderRole.Scout : RaiderRole.Marksman);
            }
            else if (extras == 2)
            {
                roster.Add(RaiderRole.Scout);
                roster.Add(RaiderRole.Marksman);
            }

            return roster;
        }

        public static List<OutpostDressingPropSpec> BuildDressingProps(
            OutpostBuildingCandidate building,
            int raidSeed,
            LivingWorldConfig config = null)
        {
            var props = new List<OutpostDressingPropSpec>(9);
            if (building == null)
            {
                return props;
            }

            LivingWorldConfig cfg = config ?? LivingWorldConfig.Default();
            uint rng = DeterministicRng.MixSeed(raidSeed, LivingWorldInternalMath.ComputeStableHash(building.BuildingId) ^ 0x44524553u);
            float tripwireRadius = cfg.RaiderTripwireNoiseRadiusMeters;
            float baseYaw = building.YawDegrees;
            // Issue #207: Use actual oriented rectangular half-extents (never square Sqrt(area)*0.52 that embeds props inside 16x10 walls).
            float halfX = building.FootprintHalfWidthX;
            float halfZ = building.FootprintHalfDepthZ;

            // Exterior fortifications
            AddProp(props, building, PropSandbagCluster, new SimVector3(-2.6f, 0f, halfZ + 1.6f), baseYaw + 8f);
            AddProp(props, building, PropSandbagCluster, new SimVector3(2.8f, 0f, halfZ + 1.8f), baseYaw - 10f);
            AddProp(props, building, PropJerseyBarrier, new SimVector3(0.0f, 0f, halfZ + 3.4f), baseYaw + 2f);

            // Visual landmarks & light budget (respects cfg.RaiderMaxSpotLights)
            bool allowBarrelLight = cfg.RaiderMaxSpotLights >= 1;
            AddProp(props, building, PropBurnBarrel, new SimVector3(3.4f, 0f, halfZ + 0.9f), baseYaw, isLightSource: allowBarrelLight);
            AddProp(props, building, PropBanner, new SimVector3(-3.2f, 0f, halfZ + 0.8f), baseYaw);

            // Locked outpost chest (interior offset)
            AddProp(props, building, PropOutpostChest, new SimVector3(0.0f, 0f, 0.0f), baseYaw + 180f, isLootChest: true);

            // 2-3 tripwire tin-can alarms across approaches
            int tripwireCount = LivingWorldInternalMath.RollInclusive(ref rng, 2, 3);
            AddProp(props, building, PropTripwireCan, new SimVector3(-2.2f, 0f, halfZ + 4.6f), baseYaw + 15f, isTripwire: true, noiseRadiusMeters: tripwireRadius);
            AddProp(props, building, PropTripwireCan, new SimVector3(2.2f, 0f, halfZ + 4.6f), baseYaw - 15f, isTripwire: true, noiseRadiusMeters: tripwireRadius);
            if (tripwireCount >= 3)
            {
                float sideSign = (DeterministicRng.NextUInt(ref rng) & 1u) == 0u ? 1f : -1f;
                AddProp(props, building, PropTripwireCan, new SimVector3(sideSign * (halfX + 2.4f), 0f, 0.8f), baseYaw + 90f, isTripwire: true, noiseRadiusMeters: tripwireRadius);
            }

            return props;
        }

        public static RaiderOutpostPlan PlanOutpost(
            string sectorId,
            int raidSeed,
            bool isNight,
            IReadOnlyList<OutpostBuildingCandidate> candidates,
            IReadOnlyList<SimVector3> playerSpawns,
            IReadOnlyList<SimVector3> exfilPositions,
            IReadOnlyList<SimVector3> mainPoiPositions,
            LivingWorldConfig config = null)
        {
            LivingWorldConfig cfg = config ?? LivingWorldConfig.Default();
            if (!cfg.RaiderOutpostEnabled)
            {
                return null;
            }

            OutpostBuildingCandidate selected = SelectOutpost(
                sectorId,
                raidSeed,
                candidates,
                playerSpawns,
                exfilPositions,
                mainPoiPositions,
                cfg);
            if (selected == null)
            {
                return null;
            }

            int riskTier = ResolveSectorRiskTier(sectorId);
            List<RaiderRole> roster = BuildOutpostRoster(sectorId, raidSeed);
            List<OutpostDressingPropSpec> props = BuildDressingProps(selected, raidSeed, cfg);
            var tripwires = new List<OutpostDressingPropSpec>(3);
            OutpostDressingPropSpec chestSpec = default;
            int lightCount = 0;

            for (int i = 0; i < props.Count; i++)
            {
                OutpostDressingPropSpec p = props[i];
                if (p.IsTripwire) tripwires.Add(p);
                if (p.IsLootChest) chestSpec = p;
                if (p.IsLightSource) lightCount++;
            }

            int clampedLights = Math.Min(lightCount, Math.Max(0, cfg.RaiderMaxSpotLights));
            List<OutpostLootStackSpec> chestLoot = RaiderOutpostChestLootPlanner.RollChestLoot(riskTier, isNight, raidSeed);
            float minPlayer = ComputeMinDistanceXZ(selected.Center, playerSpawns);
            float minExfil = ComputeMinDistanceXZ(selected.Center, exfilPositions);
            float minPoi = ComputeMinDistanceXZ(selected.Center, mainPoiPositions);
            bool meetsAll = minPlayer >= cfg.RaiderOutpostMinPlayerSpawnDistanceMeters &&
                            minExfil >= cfg.RaiderOutpostMinExfilDistanceMeters &&
                            minPoi >= cfg.RaiderOutpostMinMainPoiDistanceMeters;

            return new RaiderOutpostPlan(
                sectorId,
                raidSeed,
                riskTier,
                selected,
                roster,
                props,
                tripwires,
                chestSpec,
                chestLoot,
                meetsAll,
                minPlayer,
                minExfil,
                minPoi,
                clampedLights);
        }

        private static void AddProp(
            List<OutpostDressingPropSpec> list,
            OutpostBuildingCandidate building,
            string propId,
            SimVector3 localOffset,
            float yawDegrees,
            bool isTripwire = false,
            bool isLootChest = false,
            bool isLightSource = false,
            float noiseRadiusMeters = 0f)
        {
            double rad = building.YawDegrees * (Math.PI / 180.0);
            float c = (float)Math.Cos(rad);
            float s = (float)Math.Sin(rad);
            var worldPos = new SimVector3(
                building.Center.X + (localOffset.X * c) + (localOffset.Z * s),
                building.Center.Y + localOffset.Y,
                building.Center.Z - (localOffset.X * s) + (localOffset.Z * c));
            list.Add(new OutpostDressingPropSpec(
                propId,
                localOffset,
                worldPos,
                yawDegrees,
                isTripwire,
                isLootChest,
                isLightSource,
                noiseRadiusMeters));
        }

        private static float ScoreCandidate(OutpostBuildingCandidate c)
        {
            // Prefer sturdy ground-floor footprints (75-220 m²) and multiple walkable spawn points.
            float area = c.FootprintAreaSqM;
            float areaScore;
            if (area >= 75f && area <= 220f)
            {
                areaScore = 40f;
            }
            else if (area > 220f)
            {
                areaScore = Math.Max(10f, 40f - ((area - 220f) * 0.08f));
            }
            else
            {
                areaScore = Math.Max(0f, area * 0.45f);
            }

            float spawnPointScore = Math.Min(30f, c.GroundFloorSpawnPointCount * 5f);
            return areaScore + spawnPointScore;
        }

        private static List<ScoredCandidate> FilterByDistances(
            List<ScoredCandidate> source,
            float minPlayer,
            float minExfil,
            float minPoi)
        {
            var filtered = new List<ScoredCandidate>(source.Count);
            for (int i = 0; i < source.Count; i++)
            {
                ScoredCandidate sc = source[i];
                if (sc.MinPlayerDist >= minPlayer &&
                    sc.MinExfilDist >= minExfil &&
                    sc.MinPoiDist >= minPoi)
                {
                    filtered.Add(sc);
                }
            }

            return filtered;
        }

        internal static float ComputeMinDistanceXZ(SimVector3 point, IReadOnlyList<SimVector3> targets)
        {
            if (targets == null || targets.Count == 0)
            {
                return float.MaxValue;
            }

            float bestSq = float.MaxValue;
            for (int i = 0; i < targets.Count; i++)
            {
                float dSq = SimVector3.DistanceSquaredXZ(point, targets[i]);
                if (dSq < bestSq)
                {
                    bestSq = dSq;
                }
            }

            return (float)Math.Sqrt(bestSq);
        }
    }

    /// <summary>
    /// Issue #207: Pure-C# placement, spacing, and roam-bounds rules for Raider Outpost guards &amp; dressing props.
    /// Zero static reference fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public static class RaiderOutpostSpawnRules
    {
        public const float OutpostRoamRadiusMeters = 24.0f;
        public const float OutpostRoamMinStepMeters = 4.0f;
        public const float OutpostRoamMaxStepMeters = 12.0f;
        public const float OutpostRoamMinPauseSeconds = 2.5f;
        public const float OutpostRoamMaxPauseSeconds = 6.5f;
        public const float MinRaiderSpacingMeters = 1.6f;

        public static RoamBehaviorConfig ComputeOutpostRoamConfig(float worldSizeMeters)
        {
            float minBound = worldSizeMeters >= 60f ? 18f : 0f;
            float maxBound = worldSizeMeters >= 60f ? Math.Max(minBound + 2f, worldSizeMeters - 18f) : 0f;
            return new RoamBehaviorConfig(
                enabled: true,
                roamRadiusMeters: OutpostRoamRadiusMeters,
                minStepMeters: OutpostRoamMinStepMeters,
                maxStepMeters: OutpostRoamMaxStepMeters,
                minPauseSeconds: OutpostRoamMinPauseSeconds,
                maxPauseSeconds: OutpostRoamMaxPauseSeconds,
                reanchorAfterAlert: true,
                worldMinBoundMeters: minBound,
                worldMaxBoundMeters: maxBound);
        }

        public static SimVector3 TransformLocalOffsetXZ(
            SimVector3 buildingCenter,
            float buildingYawDegrees,
            SimVector3 localOffset)
        {
            double rad = buildingYawDegrees * (Math.PI / 180.0);
            float c = (float)Math.Cos(rad);
            float s = (float)Math.Sin(rad);
            return new SimVector3(
                buildingCenter.X + (localOffset.X * c) + (localOffset.Z * s),
                buildingCenter.Y + localOffset.Y,
                buildingCenter.Z - (localOffset.X * s) + (localOffset.Z * c));
        }

        public static float ComputeOrientedHalfExtentAlongAngle(float localAngleRadians, float halfX, float halfZ, float paddingMeters)
        {
            float sx = Math.Abs((float)Math.Sin(localAngleRadians));
            float cz = Math.Abs((float)Math.Cos(localAngleRadians));
            float safeHalfX = Math.Max(2.0f, SimMath.SanitizeFinite(halfX, 4.5f));
            float safeHalfZ = Math.Max(2.0f, SimMath.SanitizeFinite(halfZ, 4.5f));
            float distX = sx > 0.001f ? safeHalfX / sx : float.MaxValue;
            float distZ = cz > 0.001f ? safeHalfZ / cz : float.MaxValue;
            float wallDist = Math.Min(distX, distZ);
            return wallDist + Math.Max(0.5f, SimMath.SanitizeFinite(paddingMeters, 4.0f));
        }

        /// <summary>
        /// Generates deterministic exterior guard-ring candidates wrapping around the actual oriented building box
        /// (never assuming a square footprint) across 3 clearance bands and 12 angular offsets so fenced yards,
        /// dumpsters, vehicles, and neighboring buildings are cleanly bypassed.
        /// </summary>
        public static List<SimVector3> BuildGuardRingCandidates(
            SimVector3 buildingCenter,
            float halfX,
            float halfZ,
            float baseYawDegrees,
            int slotIndex,
            int totalCount,
            int raidSeed)
        {
            var candidates = new List<SimVector3>(36);
            int safeTotal = Math.Max(1, totalCount);
            float baseLocalAngleDeg = ((360f * slotIndex) / safeTotal) + ((raidSeed & 31) * 3f);

            // Ordered closest-clear-to-widest: clear of fortifications (half+1.6..3.4m) while staying inside typical fenced yards (~12m).
            float[] paddings = { 4.2f, 5.8f, 2.8f };
            int[] angleStepsDeg = { 0, 30, -30, 60, -60, 90, -90, 120, -120, 150, -150, 180 };

            for (int p = 0; p < paddings.Length; p++)
            {
                float pad = paddings[p];
                for (int a = 0; a < angleStepsDeg.Length; a++)
                {
                    float localDeg = baseLocalAngleDeg + angleStepsDeg[a];
                    float localRad = localDeg * (float)(Math.PI / 180.0);
                    float radius = ComputeOrientedHalfExtentAlongAngle(localRad, halfX, halfZ, pad);
                    var localOffset = new SimVector3(
                        (float)Math.Sin(localRad) * radius,
                        0f,
                        (float)Math.Cos(localRad) * radius);
                    candidates.Add(TransformLocalOffsetXZ(buildingCenter, baseYawDegrees, localOffset));
                }
            }

            return candidates;
        }

        /// <summary>
        /// Deterministic fallback world positions for exterior outpost dressing props &amp; tripwires
        /// if the nominal front spot clips a wall, doorway, fence, vehicle, or vignette prop.
        /// </summary>
        public static List<SimVector3> BuildDressingFallbackWorldPositions(
            SimVector3 buildingCenter,
            float baseYawDegrees,
            SimVector3 nominalLocalOffset,
            float halfX,
            float halfZ)
        {
            var positions = new List<SimVector3>(13);
            positions.Add(TransformLocalOffsetXZ(buildingCenter, baseYawDegrees, nominalLocalOffset));

            float[] ringAnglesDeg = { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 120f, -120f, 150f, -150f, 180f };
            float nominalDistX = Math.Abs(nominalLocalOffset.X);
            float nominalDistZ = Math.Abs(nominalLocalOffset.Z);
            float basePad = Math.Clamp(Math.Max(nominalDistZ - halfZ, nominalDistX - halfX), 1.4f, 4.8f);

            for (int i = 0; i < ringAnglesDeg.Length; i++)
            {
                float localRad = (ringAnglesDeg[i] + (nominalLocalOffset.X < 0f ? -12f : 12f)) * (float)(Math.PI / 180.0);
                float dist = ComputeOrientedHalfExtentAlongAngle(localRad, halfX, halfZ, basePad);
                var offset = new SimVector3(
                    (float)Math.Sin(localRad) * dist,
                    nominalLocalOffset.Y,
                    (float)Math.Cos(localRad) * dist);
                positions.Add(TransformLocalOffsetXZ(buildingCenter, baseYawDegrees, offset));
            }

            return positions;
        }

        public static bool HasMinimumSpacingXZ(
            SimVector3 candidate,
            IReadOnlyList<SimVector3> existingPositions,
            float minSpacingMeters = MinRaiderSpacingMeters)
        {
            if (existingPositions == null || existingPositions.Count == 0 || minSpacingMeters <= 0f)
            {
                return true;
            }

            float minSq = minSpacingMeters * minSpacingMeters;
            for (int i = 0; i < existingPositions.Count; i++)
            {
                if (SimVector3.DistanceSquaredXZ(candidate, existingPositions[i]) < minSq)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// Deterministic high-tier loot roller for the locked Raider Outpost chest.
    /// Scales quality and quantities by sectorRiskTier (1-6) and isNight.
    /// Zero static reference fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public static class RaiderOutpostChestLootPlanner
    {
        public static List<OutpostLootStackSpec> RollChestLoot(int sectorRiskTier, bool isNight, int raidSeed)
        {
            int tier = Math.Clamp(sectorRiskTier, 1, 6);
            int effectiveTier = tier + (isNight ? 2 : 0);
            uint rng = DeterministicRng.MixSeed(
                raidSeed,
                0x43484553u ^ unchecked((uint)tier * 0x9E3779B9u) ^ (isNight ? 0x4E494748u : 0x44415930u));

            var stacks = new List<OutpostLootStackSpec>(3);

            // Stack 1: High-tier weapon attachment
            string modId = RollWeaponMod(effectiveTier, isNight, ref rng);
            stacks.Add(new OutpostLootStackSpec(modId, 1, preferSecure: true));

            // Stack 2: High-tier rifle ammo (boosted quantity at high tier & night)
            string ammoId = RollAmmo(effectiveTier, isNight, ref rng, out int baseQty);
            float qtyMul = 1.0f + ((tier - 1) * 0.08f) + (isNight ? 0.25f : 0.0f);
            int finalQty = Math.Max(baseQty, (int)Math.Round(baseQty * qtyMul, MidpointRounding.AwayFromZero));
            stacks.Add(new OutpostLootStackSpec(ammoId, finalQty, preferSecure: false));

            // Stack 3: Medical (guaranteed at night or riskTier >= 4; ~70% during daytime low sectors)
            bool includeMedical = isNight || tier >= 4 || DeterministicRng.NextUnitDouble(ref rng) < 0.70;
            if (includeMedical)
            {
                double antidoteChance = Math.Clamp(0.28 + ((tier - 1) * 0.09) + (isNight ? 0.22 : 0.0), 0.20, 0.90);
                if (DeterministicRng.NextUnitDouble(ref rng) < antidoteChance)
                {
                    stacks.Add(new OutpostLootStackSpec("med_antidote", 1, preferSecure: true));
                }
                else
                {
                    int medQty = (isNight || tier >= 5) ? 2 : 1;
                    stacks.Add(new OutpostLootStackSpec("loot_med_kit", medQty, preferSecure: false));
                }
            }

            return stacks;
        }

        /// <summary>
        /// Issue #121: Builds an exact, itemized German HUD/feedback message listing every rolled
        /// outpost chest reward (name + quantity + Secure tag) and any overflow stacks dropped in front of the chest.
        /// </summary>
        public static string FormatLootSummaryDe(
            IReadOnlyList<OutpostLootStackSpec> addedStacks,
            IReadOnlyList<OutpostLootStackSpec> overflowStacks,
            Func<string, string> resolveDisplayName = null)
        {
            var addedParts = new List<string>(addedStacks != null ? addedStacks.Count : 0);
            if (addedStacks != null)
            {
                for (int i = 0; i < addedStacks.Count; i++)
                {
                    OutpostLootStackSpec st = addedStacks[i];
                    if (string.IsNullOrWhiteSpace(st.ItemId) || st.Quantity <= 0)
                    {
                        continue;
                    }

                    string name = ResolveItemLabel(st.ItemId, resolveDisplayName);
                    string secureTag = st.PreferSecure ? " (Schutzfach)" : string.Empty;
                    addedParts.Add($"{name} x{st.Quantity}{secureTag}");
                }
            }

            var overflowParts = new List<string>(overflowStacks != null ? overflowStacks.Count : 0);
            if (overflowStacks != null)
            {
                for (int i = 0; i < overflowStacks.Count; i++)
                {
                    OutpostLootStackSpec st = overflowStacks[i];
                    if (string.IsNullOrWhiteSpace(st.ItemId) || st.Quantity <= 0)
                    {
                        continue;
                    }

                    string name = ResolveItemLabel(st.ItemId, resolveDisplayName);
                    overflowParts.Add($"{name} x{st.Quantity}");
                }
            }

            if (addedParts.Count > 0 && overflowParts.Count > 0)
            {
                return $"Außenposten-Truhe geöffnet! Erhalten: {string.Join(", ", addedParts)} · Vor der Truhe abgelegt (Rucksack voll): {string.Join(", ", overflowParts)}";
            }

            if (addedParts.Count > 0)
            {
                return $"Außenposten-Truhe geöffnet! Erhalten: {string.Join(", ", addedParts)}";
            }

            if (overflowParts.Count > 0)
            {
                return $"Außenposten-Truhe geöffnet! Rucksack voll · Vor der Truhe abgelegt: {string.Join(", ", overflowParts)}";
            }

            return "Außenposten-Truhe geöffnet! (Keine Beute gefunden)";
        }

        private static string ResolveItemLabel(string itemId, Func<string, string> resolveDisplayName)
        {
            if (resolveDisplayName != null)
            {
                string resolved = resolveDisplayName(itemId);
                if (!string.IsNullOrWhiteSpace(resolved))
                {
                    return resolved.Trim();
                }
            }

            return itemId.Trim();
        }

        private static string RollWeaponMod(int effectiveTier, bool isNight, ref uint rng)
        {
            float wSuppressor = 20f + (effectiveTier * 4.5f) + (isNight ? 12f : 0f);
            float wScope6x = 8f + (effectiveTier * 5.0f) + (isNight ? 10f : 0f);
            float wScope3x = 18f + (effectiveTier * 2.0f);
            float wVerticalGrip = 20f;
            float wRedDot = Math.Max(6f, 24f - (effectiveTier * 2.5f));

            float total = wSuppressor + wScope6x + wScope3x + wVerticalGrip + wRedDot;
            float roll = (float)(DeterministicRng.NextUnitDouble(ref rng) * total);
            if ((roll -= wSuppressor) <= 0f) return "mod_suppressor";
            if ((roll -= wScope6x) <= 0f) return "mod_scope_6x";
            if ((roll -= wScope3x) <= 0f) return "mod_scope_3x";
            if ((roll -= wVerticalGrip) <= 0f) return "mod_vertical_grip";
            return "mod_red_dot";
        }

        private static string RollAmmo(int effectiveTier, bool isNight, ref uint rng, out int baseQty)
        {
            float w308 = 10f + (effectiveTier * 5.5f) + (isNight ? 12f : 0f);
            float w762 = 24f + (effectiveTier * 2.5f);
            float w556 = Math.Max(10f, 34f - (effectiveTier * 2.0f));

            float total = w308 + w762 + w556;
            float roll = (float)(DeterministicRng.NextUnitDouble(ref rng) * total);
            if ((roll -= w308) <= 0f)
            {
                baseQty = 8;
                return "ammo_308";
            }

            if ((roll -= w762) <= 0f)
            {
                baseQty = 16;
                return "ammo_762";
            }

            baseQty = 20;
            return "ammo_556";
        }
    }

    /// <summary>
    /// Deterministic planner for 1-2 free roaming Raider scavenging squads (2-3 raiders each)
    /// patrolling 100-150m+ closed loops kept away from player spawns.
    /// Zero static reference fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public static class RaiderRoamingSquadPlanner
    {
        public const float DefaultMinPlayerSpawnDistanceMeters = 85.0f;
        public const float MinTargetLoopPerimeterMeters = 100.0f;

        public static List<RoamingRaiderSquadPlan> PlanRoamingSquads(
            string sectorId,
            int raidSeed,
            float worldSizeMeters,
            IReadOnlyList<SimVector3> playerSpawns,
            LivingWorldConfig config = null,
            float baseElevationY = 0f)
        {
            LivingWorldConfig cfg = config ?? LivingWorldConfig.Default();
            var result = new List<RoamingRaiderSquadPlan>(2);
            if (!cfg.Enabled || cfg.RaiderRoamingSquadCountMax <= 0)
            {
                return result;
            }

            float safeWorld = SimMath.IsFinite(worldSizeMeters) && worldSizeMeters > 20f ? worldSizeMeters : 600f;
            float margin = LivingWorldInternalMath.ComputeSafeMargin(safeWorld, 28f);
            float minBound = margin;
            float maxBound = Math.Max(minBound + 4f, safeWorld - margin);
            float mapCenter = safeWorld * 0.5f;
            float minSpawnDist = DefaultMinPlayerSpawnDistanceMeters;

            uint rng = DeterministicRng.MixSeed(raidSeed, LivingWorldInternalMath.ComputeStableHash(sectorId) ^ 0x524F414Du);
            int squadCount = LivingWorldInternalMath.RollInclusive(
                ref rng,
                cfg.RaiderRoamingSquadCountMin,
                cfg.RaiderRoamingSquadCountMax);

            double baseAngle = DeterministicRng.NextUnitDouble(ref rng) * Math.PI * 2.0;

            for (int s = 0; s < squadCount; s++)
            {
                uint squadRng = DeterministicRng.MixSeed((int)rng, unchecked((uint)(s + 1) * 0x85EBCA6Bu));
                int memberCount = LivingWorldInternalMath.RollInclusive(ref squadRng, 2, 3);
                var roles = new List<RaiderRole>(memberCount)
                {
                    RaiderRole.Scout,
                    RaiderRole.Breacher
                };
                if (memberCount >= 3)
                {
                    roles.Add((DeterministicRng.NextUInt(ref squadRng) & 1u) == 0u ? RaiderRole.Marksman : RaiderRole.Scout);
                }

                float radius = Math.Clamp(safeWorld * 0.055f, 24f, 36f); // 4-5 waypoints on radius 24-36m -> ~140-210m loop
                SimVector3 loopCenter = PickLoopCenter(mapCenter, minBound, maxBound, radius, minSpawnDist, baseAngle, s, squadCount, safeWorld, playerSpawns, baseElevationY, ref squadRng);

                int wpCount = LivingWorldInternalMath.RollInclusive(ref squadRng, 4, 5);
                var waypoints = new List<SimVector3>(wpCount);
                double startWpAngle = DeterministicRng.NextUnitDouble(ref squadRng) * Math.PI * 2.0;
                double sign = (s % 2 == 0) ? 1.0 : -1.0;

                for (int w = 0; w < wpCount; w++)
                {
                    double ang = startWpAngle + (sign * (Math.PI * 2.0 * w) / wpCount) +
                                 ((DeterministicRng.NextUnitDouble(ref squadRng) - 0.5) * 0.25);
                    float r = radius * (0.90f + (float)(DeterministicRng.NextUnitDouble(ref squadRng) * 0.28f));
                    float wx = Math.Clamp(loopCenter.X + ((float)Math.Cos(ang) * r), minBound, maxBound);
                    float wz = Math.Clamp(loopCenter.Z + ((float)Math.Sin(ang) * r), minBound, maxBound);
                    waypoints.Add(new SimVector3(wx, baseElevationY, wz));
                }

                float perimeter = ComputeClosedPerimeterXZ(waypoints);
                float minDistFound = ComputeMinDistanceFromLoopToSpawns(waypoints, playerSpawns);
                result.Add(new RoamingRaiderSquadPlan(
                    s,
                    $"raider_roam_squad_{s:D2}",
                    roles,
                    waypoints,
                    perimeter,
                    minDistFound));
            }

            return result;
        }

        private static SimVector3 PickLoopCenter(
            float mapCenter,
            float minBound,
            float maxBound,
            float loopRadius,
            float minSpawnDist,
            double baseAngle,
            int squadIndex,
            int squadCount,
            float safeWorld,
            IReadOnlyList<SimVector3> playerSpawns,
            float baseElevationY,
            ref uint rng)
        {
            float usableHalf = Math.Max(10f, (maxBound - minBound) * 0.5f - loopRadius * 0.4f);
            float requiredCenterClearance = minSpawnDist + loopRadius;
            SimVector3 best = new SimVector3(mapCenter, baseElevationY, mapCenter);
            float bestClearance = -1f;

            for (int attempt = 0; attempt < 24; attempt++)
            {
                double ang = baseAngle + ((Math.PI * 2.0 * squadIndex) / Math.Max(1, squadCount)) +
                             (attempt == 0 ? 0.0 : (DeterministicRng.NextUnitDouble(ref rng) - 0.5) * Math.PI * 1.4);
                float frac = 0.55f + (float)(DeterministicRng.NextUnitDouble(ref rng) * 0.42f);
                float cx = Math.Clamp(mapCenter + ((float)Math.Cos(ang) * usableHalf * frac), minBound, maxBound);
                float cz = Math.Clamp(mapCenter + ((float)Math.Sin(ang) * usableHalf * frac), minBound, maxBound);
                var cand = new SimVector3(cx, baseElevationY, cz);
                float clearance = RaiderOutpostPlanner.ComputeMinDistanceXZ(cand, playerSpawns);
                if (clearance >= requiredCenterClearance || (safeWorld < 220f && clearance >= minSpawnDist))
                {
                    return cand;
                }

                if (clearance > bestClearance)
                {
                    bestClearance = clearance;
                    best = cand;
                }
            }

            return best;
        }

        private static float ComputeClosedPerimeterXZ(List<SimVector3> waypoints)
        {
            if (waypoints == null || waypoints.Count < 2)
            {
                return 0f;
            }

            float total = 0f;
            for (int i = 0; i < waypoints.Count; i++)
            {
                SimVector3 a = waypoints[i];
                SimVector3 b = waypoints[(i + 1) % waypoints.Count];
                total += SimVector3.DistanceXZ(a, b);
            }

            return total;
        }

        private static float ComputeMinDistanceFromLoopToSpawns(List<SimVector3> waypoints, IReadOnlyList<SimVector3> playerSpawns)
        {
            if (playerSpawns == null || playerSpawns.Count == 0 || waypoints == null || waypoints.Count == 0)
            {
                return float.MaxValue;
            }

            float minDist = float.MaxValue;
            for (int i = 0; i < waypoints.Count; i++)
            {
                float d = RaiderOutpostPlanner.ComputeMinDistanceXZ(waypoints[i], playerSpawns);
                if (d < minDist)
                {
                    minDist = d;
                }
            }

            return minDist;
        }
    }
}
