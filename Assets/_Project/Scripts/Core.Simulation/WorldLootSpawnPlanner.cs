using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    public enum OutdoorCacheArchetype
    {
        Roadside = 0,
        Garden = 1,
        ForestCamp = 2,
        Industrial = 3,
        SecretHighTier = 4
    }

    public enum LooseItemZoneKind
    {
        HouseFloor = 0,
        HouseCounter = 1,
        OutdoorRoadside = 2,
        OutdoorGarden = 3,
        OutdoorForest = 4,
        OutdoorIndustrial = 5,
        OutdoorPark = 6
    }

    public sealed class WorldLootCrateAnchorSpec
    {
        public int AnchorId { get; }
        public string Label { get; }
        public OutdoorCacheArchetype Archetype { get; }
        public SimVector3 Position { get; }
        public float YawDegrees { get; }
        public int SectorRiskTier { get; }

        public WorldLootCrateAnchorSpec(
            int anchorId,
            string label,
            OutdoorCacheArchetype archetype,
            SimVector3 position,
            float yawDegrees,
            int sectorRiskTier = 1)
        {
            AnchorId = anchorId;
            Label = label ?? string.Empty;
            Archetype = archetype;
            Position = position;
            YawDegrees = yawDegrees;
            SectorRiskTier = Math.Max(1, sectorRiskTier);
        }
    }

    public sealed class WorldLooseItemAnchorSpec
    {
        public int AnchorId { get; }
        public LooseItemZoneKind ZoneKind { get; }
        public SimVector3 Position { get; }
        public float YawDegrees { get; }
        public string BuildingId { get; }
        public int SectorRiskTier { get; }

        public WorldLooseItemAnchorSpec(
            int anchorId,
            LooseItemZoneKind zoneKind,
            SimVector3 position,
            float yawDegrees,
            string buildingId = "",
            int sectorRiskTier = 1)
        {
            AnchorId = anchorId;
            ZoneKind = zoneKind;
            Position = position;
            YawDegrees = yawDegrees;
            BuildingId = buildingId ?? string.Empty;
            SectorRiskTier = Math.Max(1, sectorRiskTier);
        }
    }

    public sealed class PlannedWorldCrateSpawn
    {
        public int SpawnSlotId { get; }
        public int AnchorId { get; }
        public string Label { get; }
        public OutdoorCacheArchetype Archetype { get; }
        public string CrateKind { get; }
        public string ItemId { get; }
        public int Quantity { get; }
        public bool PreferSecure { get; }
        public bool IsSecretHighTier { get; }
        public SimVector3 Position { get; }
        public float YawDegrees { get; }

        public PlannedWorldCrateSpawn(
            int spawnSlotId,
            int anchorId,
            string label,
            OutdoorCacheArchetype archetype,
            string crateKind,
            string itemId,
            int quantity,
            bool preferSecure,
            bool isSecretHighTier,
            SimVector3 position,
            float yawDegrees)
        {
            SpawnSlotId = spawnSlotId;
            AnchorId = anchorId;
            Label = label ?? string.Empty;
            Archetype = archetype;
            CrateKind = crateKind ?? "Supply";
            ItemId = itemId ?? string.Empty;
            Quantity = Math.Max(1, quantity);
            PreferSecure = preferSecure;
            IsSecretHighTier = isSecretHighTier;
            Position = position;
            YawDegrees = yawDegrees;
        }
    }

    public sealed class PlannedLooseItemSpawn
    {
        public int SpawnSlotId { get; }
        public int AnchorId { get; }
        public LooseItemZoneKind ZoneKind { get; }
        public string ItemId { get; }
        public int Quantity { get; }
        public bool PreferSecure { get; }
        public SimVector3 Position { get; }
        public float YawDegrees { get; }

        public PlannedLooseItemSpawn(
            int spawnSlotId,
            int anchorId,
            LooseItemZoneKind zoneKind,
            string itemId,
            int quantity,
            bool preferSecure,
            SimVector3 position,
            float yawDegrees)
        {
            SpawnSlotId = spawnSlotId;
            AnchorId = anchorId;
            ZoneKind = zoneKind;
            ItemId = itemId ?? string.Empty;
            Quantity = Math.Max(1, quantity);
            PreferSecure = preferSecure;
            Position = position;
            YawDegrees = yawDegrees;
        }
    }

    public sealed class WorldLootPlanConfig
    {
        // Issue #61: Outdoor random crates are disabled by default; crates belong only in curated interior building spots.
        public int MinOutdoorCrates { get; set; } = 0;
        public int MaxOutdoorCrates { get; set; } = 0;
        public int MinSecretCaches { get; set; } = 0;
        public int MaxSecretCaches { get; set; } = 0;
        public float MinCrateSpacingMeters { get; set; } = 42f;
        public int MinPerQuadrant { get; set; } = 2;
        public int MinLooseItems { get; set; } = 36;
        public int MaxLooseItems { get; set; } = 48;
        public int MaxLooseItemsPerBuilding { get; set; } = 3;
        public float MinOutdoorLooseSpacingMeters { get; set; } = 8f;
        public float MinIndoorLooseSpacingMeters { get; set; } = 1.8f;
        public float OutdoorAnchorJitterMinMeters { get; set; } = 1.2f;
        public float OutdoorAnchorJitterMaxMeters { get; set; } = 7.5f;
        public float IndoorAnchorJitterMeters { get; set; } = 0.65f;
        public float IndoorCounterJitterMeters { get; set; } = 0.18f;
        public float LooseItemClearanceRadiusMeters { get; set; } = 0.36f;
        public float LooseObstacleExtraMarginMeters { get; set; } = 0.25f;
        public float OutdoorScatterRatio { get; set; } = 0.45f;
        public float WorldEdgePaddingMeters { get; set; } = 22f;
        public int MaxPositionAttemptsPerItem { get; set; } = 16;
        public int MaxOutdoorScatterAttempts { get; set; } = 24;
        public bool EnableOutdoorRandomScatter { get; set; } = true;
        public bool RandomizeLooseYaw { get; set; } = true;
    }

    public sealed class WorldLootPlanResult
    {
        public IReadOnlyList<PlannedWorldCrateSpawn> OutdoorCrates { get; }
        public IReadOnlyList<PlannedLooseItemSpawn> LooseItems { get; }

        public WorldLootPlanResult(
            IReadOnlyList<PlannedWorldCrateSpawn> outdoorCrates,
            IReadOnlyList<PlannedLooseItemSpawn> looseItems)
        {
            OutdoorCrates = outdoorCrates ?? Array.Empty<PlannedWorldCrateSpawn>();
            LooseItems = looseItems ?? Array.Empty<PlannedLooseItemSpawn>();
        }
    }

    /// <summary>
    /// Pure deterministic raid loot planner for outdoor world crates (incl. secret high-tier caches)
    /// and loose indoor/outdoor world pickups across a 600x600m sector.
    /// Zero Unity dependencies, zero System.Random, zero GetHashCode(), zero static mutable state.
    /// </summary>
    public static class WorldLootSpawnPlanner
    {
        public const int CrateSpawnSlotBase = 10000;
        public const int LooseItemSpawnSlotBase = 20000;

        private readonly struct WeightedLootEntry
        {
            public string ItemId { get; }
            public float BaseWeight { get; }
            public float RareBoostPerTier { get; }
            public int MinQuantity { get; }
            public int MaxQuantity { get; }

            public WeightedLootEntry(string itemId, float baseWeight, float rareBoostPerTier, int minQuantity, int maxQuantity)
            {
                ItemId = itemId;
                BaseWeight = baseWeight;
                RareBoostPerTier = rareBoostPerTier;
                MinQuantity = minQuantity;
                MaxQuantity = maxQuantity;
            }
        }

        private readonly struct ResolvedLooseSlot
        {
            public WorldLooseItemAnchorSpec Anchor { get; }
            public SimVector3 Position { get; }
            public float YawDegrees { get; }

            public ResolvedLooseSlot(WorldLooseItemAnchorSpec anchor, SimVector3 position, float yawDegrees)
            {
                Anchor = anchor;
                Position = position;
                YawDegrees = yawDegrees;
            }
        }

        public static WorldLootPlanResult Plan(
            int seed,
            float worldSizeMeters,
            IReadOnlyList<WorldLootCrateAnchorSpec> crateAnchors,
            IReadOnlyList<WorldLooseItemAnchorSpec> looseAnchors,
            WorldLootPlanConfig config = null,
            bool isNight = false)
        {
            return Plan(seed, worldSizeMeters, crateAnchors, looseAnchors, config, blockedObstacles: null, isPositionClear: null, isNight: isNight);
        }

        public static WorldLootPlanResult Plan(
            int seed,
            float worldSizeMeters,
            IReadOnlyList<WorldLootCrateAnchorSpec> crateAnchors,
            IReadOnlyList<WorldLooseItemAnchorSpec> looseAnchors,
            WorldLootPlanConfig config,
            IReadOnlyList<WorldObb2D> blockedObstacles,
            Func<SimVector3, LooseItemZoneKind, float, bool> isPositionClear = null,
            bool isNight = false)
        {
            WorldLootPlanConfig cfg = config ?? new WorldLootPlanConfig();
            float effectiveWorldSize = worldSizeMeters > 0f ? worldSizeMeters : 600f;
            float halfWorld = effectiveWorldSize * 0.5f;

            uint crateRng = DeterministicRng.MixSeed(seed, 0xC1A7E501u);
            uint looseSelectRng = DeterministicRng.MixSeed(seed, 0x1005E171u);
            uint loosePosRng = DeterministicRng.MixSeed(seed, 0x5051710Bu);
            uint looseRollRng = DeterministicRng.MixSeed(seed, 0x17E32011u);

            List<PlannedWorldCrateSpawn> plannedCrates = PlanOutdoorCrates(ref crateRng, halfWorld, crateAnchors, cfg, isNight);
            List<PlannedLooseItemSpawn> plannedLoose = PlanLooseItems(
                ref looseSelectRng,
                ref loosePosRng,
                ref looseRollRng,
                effectiveWorldSize,
                looseAnchors,
                cfg,
                blockedObstacles,
                isPositionClear,
                isNight);

            return new WorldLootPlanResult(plannedCrates, plannedLoose);
        }

        public static IReadOnlyList<WorldObb2D> ExtractObstacles(WorldPlacementRegistry registry)
        {
            if (registry == null || registry.Count == 0)
            {
                return Array.Empty<WorldObb2D>();
            }

            IReadOnlyList<PlacementEntry> entries = registry.Entries;
            var obstacles = new List<WorldObb2D>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                obstacles.Add(entries[i].Bounds);
            }

            return obstacles;
        }

        public static bool IsPositionClearOfObstacles(
            SimVector3 position,
            float clearanceRadius,
            IReadOnlyList<WorldObb2D> blockedObstacles,
            float extraMargin = 0f)
        {
            if (blockedObstacles == null || blockedObstacles.Count == 0)
            {
                return true;
            }

            float requiredDistance = Math.Max(0f, clearanceRadius) + Math.Max(0f, extraMargin);
            for (int i = 0; i < blockedObstacles.Count; i++)
            {
                if (blockedObstacles[i].DistanceToPoint(position.X, position.Z) < requiredDistance)
                {
                    return false;
                }
            }

            return true;
        }

        private static List<PlannedWorldCrateSpawn> PlanOutdoorCrates(
            ref uint rng,
            float halfWorld,
            IReadOnlyList<WorldLootCrateAnchorSpec> crateAnchors,
            WorldLootPlanConfig cfg,
            bool isNight)
        {
            var result = new List<PlannedWorldCrateSpawn>();
            List<WorldLootCrateAnchorSpec> unique = DeduplicateAndSortCrates(crateAnchors);
            if (unique.Count == 0)
            {
                return result;
            }

            int minCrates = Math.Max(0, cfg.MinOutdoorCrates);
            int maxCrates = Math.Max(minCrates, cfg.MaxOutdoorCrates);
            if (maxCrates <= 0)
            {
                return result;
            }
            int targetCrates = Math.Min(unique.Count, NextIntInclusive(ref rng, minCrates, maxCrates));
            if (targetCrates <= 0)
            {
                return result;
            }

            int minSecrets = Math.Max(0, cfg.MinSecretCaches);
            int maxSecrets = Math.Max(minSecrets, cfg.MaxSecretCaches);
            int minPerQuadrant = Math.Max(0, cfg.MinPerQuadrant);
            float baseSpacing = Math.Max(0f, cfg.MinCrateSpacingMeters);

            var secretPool = new List<WorldLootCrateAnchorSpec>();
            var normalPool = new List<WorldLootCrateAnchorSpec>();
            for (int i = 0; i < unique.Count; i++)
            {
                if (unique[i].Archetype == OutdoorCacheArchetype.SecretHighTier)
                {
                    secretPool.Add(unique[i]);
                }
                else
                {
                    normalPool.Add(unique[i]);
                }
            }

            Shuffle(secretPool, ref rng);
            Shuffle(normalPool, ref rng);

            int targetSecrets = Math.Min(secretPool.Count, Math.Min(targetCrates, NextIntInclusive(ref rng, minSecrets, maxSecrets)));
            var selected = new List<WorldLootCrateAnchorSpec>(targetCrates);
            var selectedIds = new HashSet<int>();
            var quadrantCounts = new int[4];
            var secretQuadrantCounts = new int[4];

            // Phase 1: Select SecretHighTier caches first, preferring distinct quadrants & spacing.
            SelectSecrets(secretPool, targetSecrets, halfWorld, baseSpacing, selected, selectedIds, quadrantCounts, secretQuadrantCounts);

            // Phase 2: Enforce 4-quadrant spread from normal anchors at full spacing (round-robin).
            if (selected.Count < targetCrates && minPerQuadrant > 0)
            {
                FillQuadrantsRoundRobin(normalPool, targetCrates, minPerQuadrant, halfWorld, baseSpacing, selected, selectedIds, quadrantCounts);
            }

            // Phase 3: Fill remaining crate slots at full spacing, preferring least-populated quadrants.
            if (selected.Count < targetCrates)
            {
                FillBalanced(normalPool, targetCrates, halfWorld, baseSpacing, selected, selectedIds, quadrantCounts);
            }

            // Phase 4: Graceful spacing fallback only if anchor pool is too dense to meet targetCrates.
            if (selected.Count < targetCrates)
            {
                float[] relaxedFactors = { 0.75f, 0.5f, 0.25f, 0f };
                for (int r = 0; r < relaxedFactors.Length && selected.Count < targetCrates; r++)
                {
                    float spacing = baseSpacing * relaxedFactors[r];
                    if (minPerQuadrant > 0)
                    {
                        FillQuadrantsRoundRobin(normalPool, targetCrates, minPerQuadrant, halfWorld, spacing, selected, selectedIds, quadrantCounts);
                    }

                    if (selected.Count < targetCrates)
                    {
                        FillBalanced(normalPool, targetCrates, halfWorld, spacing, selected, selectedIds, quadrantCounts);
                    }

                    if (selected.Count < targetCrates)
                    {
                        FillBalanced(secretPool, targetCrates, halfWorld, spacing, selected, selectedIds, quadrantCounts);
                    }
                }
            }

            selected.Sort((a, b) => a.AnchorId.CompareTo(b.AnchorId));

            for (int i = 0; i < selected.Count; i++)
            {
                WorldLootCrateAnchorSpec anchor = selected[i];
                bool isSecret = anchor.Archetype == OutdoorCacheArchetype.SecretHighTier;
                int effectiveTier = isNight &&
                                    (isSecret ||
                                     anchor.Archetype == OutdoorCacheArchetype.ForestCamp ||
                                     anchor.Archetype == OutdoorCacheArchetype.Industrial)
                    ? anchor.SectorRiskTier + 1
                    : anchor.SectorRiskTier;
                WeightedLootEntry[] table = GetCrateLootTable(anchor.Archetype);
                WeightedLootEntry rolled = RollWeightedEntry(table, effectiveTier, ref rng);
                int qty = NextIntInclusive(ref rng, rolled.MinQuantity, rolled.MaxQuantity);
                if (isNight && (isSecret || IsHighTierAmmo(rolled.ItemId)) && qty >= 2)
                {
                    qty = (int)Math.Round(qty * 1.25f, MidpointRounding.AwayFromZero);
                }

                string crateKind = ResolveCrateKind(anchor.Archetype, rolled.ItemId);
                bool preferSecure = IsSecurePreferred(rolled.ItemId);

                result.Add(new PlannedWorldCrateSpawn(
                    CrateSpawnSlotBase + i,
                    anchor.AnchorId,
                    anchor.Label,
                    anchor.Archetype,
                    crateKind,
                    rolled.ItemId,
                    qty,
                    preferSecure,
                    isSecret,
                    anchor.Position,
                    anchor.YawDegrees));
            }

            return result;
        }

        private static void SelectSecrets(
            List<WorldLootCrateAnchorSpec> secretPool,
            int targetSecrets,
            float halfWorld,
            float baseSpacing,
            List<WorldLootCrateAnchorSpec> selected,
            HashSet<int> selectedIds,
            int[] quadrantCounts,
            int[] secretQuadrantCounts)
        {
            if (targetSecrets <= 0 || secretPool.Count == 0)
            {
                return;
            }

            // Pass A: Prefer distinct quadrants + full spacing
            for (int i = 0; i < secretPool.Count && selected.Count < targetSecrets; i++)
            {
                WorldLootCrateAnchorSpec cand = secretPool[i];
                int q = GetQuadrant(cand.Position, halfWorld);
                if (secretQuadrantCounts[q] == 0 && PassesCrateSpacing(cand.Position, selected, baseSpacing))
                {
                    AddCrate(cand, q, selected, selectedIds, quadrantCounts);
                    secretQuadrantCounts[q]++;
                }
            }

            // Pass B: Any quadrant + full spacing
            for (int i = 0; i < secretPool.Count && selected.Count < targetSecrets; i++)
            {
                WorldLootCrateAnchorSpec cand = secretPool[i];
                if (selectedIds.Contains(cand.AnchorId))
                {
                    continue;
                }

                if (PassesCrateSpacing(cand.Position, selected, baseSpacing))
                {
                    int q = GetQuadrant(cand.Position, halfWorld);
                    AddCrate(cand, q, selected, selectedIds, quadrantCounts);
                    secretQuadrantCounts[q]++;
                }
            }

            // Pass C: Graceful relaxation only if secret anchor pool is clustered
            float[] relaxedFactors = { 0.6f, 0.35f, 0f };
            for (int r = 0; r < relaxedFactors.Length && selected.Count < targetSecrets; r++)
            {
                float spacing = baseSpacing * relaxedFactors[r];
                for (int i = 0; i < secretPool.Count && selected.Count < targetSecrets; i++)
                {
                    WorldLootCrateAnchorSpec cand = secretPool[i];
                    if (selectedIds.Contains(cand.AnchorId))
                    {
                        continue;
                    }

                    if (PassesCrateSpacing(cand.Position, selected, spacing))
                    {
                        int q = GetQuadrant(cand.Position, halfWorld);
                        AddCrate(cand, q, selected, selectedIds, quadrantCounts);
                        secretQuadrantCounts[q]++;
                    }
                }
            }
        }

        private static void FillQuadrantsRoundRobin(
            List<WorldLootCrateAnchorSpec> pool,
            int targetCrates,
            int minPerQuadrant,
            float halfWorld,
            float minSpacing,
            List<WorldLootCrateAnchorSpec> selected,
            HashSet<int> selectedIds,
            int[] quadrantCounts)
        {
            bool progressed = true;
            while (progressed && selected.Count < targetCrates)
            {
                progressed = false;
                for (int q = 0; q < 4 && selected.Count < targetCrates; q++)
                {
                    if (quadrantCounts[q] >= minPerQuadrant)
                    {
                        continue;
                    }

                    for (int i = 0; i < pool.Count; i++)
                    {
                        WorldLootCrateAnchorSpec cand = pool[i];
                        if (selectedIds.Contains(cand.AnchorId))
                        {
                            continue;
                        }

                        if (GetQuadrant(cand.Position, halfWorld) != q)
                        {
                            continue;
                        }

                        if (PassesCrateSpacing(cand.Position, selected, minSpacing))
                        {
                            AddCrate(cand, q, selected, selectedIds, quadrantCounts);
                            progressed = true;
                            break;
                        }
                    }
                }
            }
        }

        private static void FillBalanced(
            List<WorldLootCrateAnchorSpec> pool,
            int targetCrates,
            float halfWorld,
            float minSpacing,
            List<WorldLootCrateAnchorSpec> selected,
            HashSet<int> selectedIds,
            int[] quadrantCounts)
        {
            while (selected.Count < targetCrates)
            {
                int bestIndex = -1;
                int bestQuadCount = int.MaxValue;
                int bestQuad = 0;

                for (int i = 0; i < pool.Count; i++)
                {
                    WorldLootCrateAnchorSpec cand = pool[i];
                    if (selectedIds.Contains(cand.AnchorId))
                    {
                        continue;
                    }

                    int q = GetQuadrant(cand.Position, halfWorld);
                    if (quadrantCounts[q] >= bestQuadCount)
                    {
                        continue;
                    }

                    if (PassesCrateSpacing(cand.Position, selected, minSpacing))
                    {
                        bestIndex = i;
                        bestQuadCount = quadrantCounts[q];
                        bestQuad = q;
                        if (bestQuadCount == 0)
                        {
                            break;
                        }
                    }
                }

                if (bestIndex < 0)
                {
                    break;
                }

                AddCrate(pool[bestIndex], bestQuad, selected, selectedIds, quadrantCounts);
            }
        }

        private static void AddCrate(
            WorldLootCrateAnchorSpec anchor,
            int quadrant,
            List<WorldLootCrateAnchorSpec> selected,
            HashSet<int> selectedIds,
            int[] quadrantCounts)
        {
            selected.Add(anchor);
            selectedIds.Add(anchor.AnchorId);
            quadrantCounts[quadrant]++;
        }

        private static bool PassesCrateSpacing(SimVector3 pos, List<WorldLootCrateAnchorSpec> selected, float minSpacing)
        {
            if (minSpacing <= 0f)
            {
                return true;
            }

            float minSq = minSpacing * minSpacing;
            for (int i = 0; i < selected.Count; i++)
            {
                if (SimVector3.DistanceSquaredXZ(pos, selected[i].Position) < minSq)
                {
                    return false;
                }
            }

            return true;
        }

        private static List<PlannedLooseItemSpawn> PlanLooseItems(
            ref uint selectRng,
            ref uint posRng,
            ref uint rollRng,
            float worldSizeMeters,
            IReadOnlyList<WorldLooseItemAnchorSpec> looseAnchors,
            WorldLootPlanConfig cfg,
            IReadOnlyList<WorldObb2D> blockedObstacles,
            Func<SimVector3, LooseItemZoneKind, float, bool> isPositionClear,
            bool isNight)
        {
            var result = new List<PlannedLooseItemSpawn>();
            List<WorldLooseItemAnchorSpec> unique = DeduplicateAndSortLoose(looseAnchors);
            if (unique.Count == 0)
            {
                return result;
            }

            int minLoose = Math.Max(0, cfg.MinLooseItems);
            int maxLoose = Math.Max(minLoose, cfg.MaxLooseItems);
            int targetLoose = Math.Min(unique.Count, NextIntInclusive(ref selectRng, minLoose, maxLoose));
            if (targetLoose <= 0)
            {
                return result;
            }

            int maxPerBuilding = Math.Max(0, cfg.MaxLooseItemsPerBuilding);
            float minOutdoorSpacing = Math.Max(0f, cfg.MinOutdoorLooseSpacingMeters);
            float minIndoorSpacing = Math.Max(0f, cfg.MinIndoorLooseSpacingMeters);

            Shuffle(unique, ref selectRng);

            var selected = new List<ResolvedLooseSlot>(targetLoose);
            var buildingCounts = new Dictionary<string, int>(StringComparer.Ordinal);

            for (int i = 0; i < unique.Count && selected.Count < targetLoose; i++)
            {
                WorldLooseItemAnchorSpec cand = unique[i];
                bool candIndoor = IsIndoorZone(cand.ZoneKind);

                if (candIndoor && !string.IsNullOrEmpty(cand.BuildingId))
                {
                    buildingCounts.TryGetValue(cand.BuildingId, out int bCount);
                    if (bCount >= maxPerBuilding)
                    {
                        continue;
                    }
                }

                if (!TryResolveRandomizedLoosePosition(
                    cand,
                    candIndoor,
                    ref posRng,
                    worldSizeMeters,
                    cfg,
                    selected,
                    minOutdoorSpacing,
                    minIndoorSpacing,
                    blockedObstacles,
                    isPositionClear,
                    out SimVector3 resolvedPos,
                    out float resolvedYaw))
                {
                    continue;
                }

                selected.Add(new ResolvedLooseSlot(cand, resolvedPos, resolvedYaw));
                if (candIndoor && !string.IsNullOrEmpty(cand.BuildingId))
                {
                    buildingCounts.TryGetValue(cand.BuildingId, out int bCount);
                    buildingCounts[cand.BuildingId] = bCount + 1;
                }
            }

            selected.Sort((a, b) => a.Anchor.AnchorId.CompareTo(b.Anchor.AnchorId));

            for (int i = 0; i < selected.Count; i++)
            {
                ResolvedLooseSlot slot = selected[i];
                WorldLooseItemAnchorSpec anchor = slot.Anchor;
                int effectiveTier = isNight &&
                                    (anchor.ZoneKind == LooseItemZoneKind.OutdoorForest ||
                                     anchor.ZoneKind == LooseItemZoneKind.OutdoorIndustrial)
                    ? anchor.SectorRiskTier + 1
                    : anchor.SectorRiskTier;
                WeightedLootEntry[] table = GetLooseLootTable(anchor.ZoneKind);
                WeightedLootEntry rolled = RollWeightedEntry(table, effectiveTier, ref rollRng);
                int qty = NextIntInclusive(ref rollRng, rolled.MinQuantity, rolled.MaxQuantity);
                if (isNight && IsHighTierAmmo(rolled.ItemId) && qty >= 2)
                {
                    qty = (int)Math.Round(qty * 1.25f, MidpointRounding.AwayFromZero);
                }

                bool preferSecure = IsSecurePreferred(rolled.ItemId);

                result.Add(new PlannedLooseItemSpawn(
                    LooseItemSpawnSlotBase + i,
                    anchor.AnchorId,
                    anchor.ZoneKind,
                    rolled.ItemId,
                    qty,
                    preferSecure,
                    slot.Position,
                    slot.YawDegrees));
            }

            return result;
        }

        private static bool TryResolveRandomizedLoosePosition(
            WorldLooseItemAnchorSpec anchor,
            bool candIndoor,
            ref uint posRng,
            float worldSizeMeters,
            WorldLootPlanConfig cfg,
            List<ResolvedLooseSlot> selected,
            float minOutdoorSpacing,
            float minIndoorSpacing,
            IReadOnlyList<WorldObb2D> blockedObstacles,
            Func<SimVector3, LooseItemZoneKind, float, bool> isPositionClear,
            out SimVector3 resolvedPos,
            out float resolvedYaw)
        {
            resolvedPos = anchor.Position;
            resolvedYaw = cfg.RandomizeLooseYaw
                ? (float)(DeterministicRng.NextUnitDouble(ref posRng) * 360.0)
                : anchor.YawDegrees;

            float baseClearance = Math.Max(0.05f, cfg.LooseItemClearanceRadiusMeters);
            float extraMargin = Math.Max(0f, cfg.LooseObstacleExtraMarginMeters);
            int maxAttempts = Math.Max(1, cfg.MaxPositionAttemptsPerItem);
            float edgePad = worldSizeMeters >= 100f
                ? Math.Max(0f, cfg.WorldEdgePaddingMeters)
                : Math.Max(0f, worldSizeMeters * 0.08f);
            bool enforceWorldBounds = worldSizeMeters > (2f * edgePad + 1f);

            if (candIndoor)
            {
                bool isCounter = anchor.ZoneKind == LooseItemZoneKind.HouseCounter;
                float clearance = isCounter ? Math.Min(baseClearance, 0.16f) : Math.Min(baseClearance, 0.24f);
                float maxJitter = isCounter ? Math.Max(0f, cfg.IndoorCounterJitterMeters) : Math.Max(0f, cfg.IndoorAnchorJitterMeters);
                float minJitter = isCounter ? Math.Min(0.03f, maxJitter) : Math.Min(0.12f, maxJitter);

                if (maxJitter > 0.01f)
                {
                    for (int attempt = 0; attempt < maxAttempts; attempt++)
                    {
                        SimVector3 cand = SamplePolarOffset(anchor.Position, minJitter, maxJitter, ref posRng);
                        if (!PassesLooseSpacing(cand, true, selected, minOutdoorSpacing, minIndoorSpacing))
                        {
                            continue;
                        }

                        // Indoor spots intentionally skip outer building OBBs (which enclose the entire interior)
                        // and rely on the caller's physics/interior clearance check against walls, crates, and props.
                        if (isPositionClear != null && !isPositionClear(cand, anchor.ZoneKind, clearance))
                        {
                            continue;
                        }

                        resolvedPos = cand;
                        return true;
                    }
                }

                if (PassesLooseSpacing(anchor.Position, true, selected, minOutdoorSpacing, minIndoorSpacing) &&
                    (isPositionClear == null || isPositionClear(anchor.Position, anchor.ZoneKind, clearance)))
                {
                    resolvedPos = anchor.Position;
                    return true;
                }

                return false;
            }

            bool hasObstacles = blockedObstacles != null && blockedObstacles.Count > 0;
            float scatterRatio = Math.Clamp(cfg.OutdoorScatterRatio, 0f, 1f);
            bool canFreeScatter = cfg.EnableOutdoorRandomScatter &&
                                  worldSizeMeters > (2f * edgePad + 10f) &&
                                  (hasObstacles || isPositionClear != null);

            if (canFreeScatter && DeterministicRng.NextUnitDouble(ref posRng) < scatterRatio)
            {
                int scatterAttempts = Math.Max(1, cfg.MaxOutdoorScatterAttempts);
                float minCoord = edgePad;
                float maxCoord = worldSizeMeters - edgePad;
                float span = maxCoord - minCoord;

                for (int attempt = 0; attempt < scatterAttempts; attempt++)
                {
                    float sx = minCoord + (float)(DeterministicRng.NextUnitDouble(ref posRng) * span);
                    float sz = minCoord + (float)(DeterministicRng.NextUnitDouble(ref posRng) * span);
                    var cand = new SimVector3(sx, anchor.Position.Y, sz);

                    if (!IsPositionClearOfObstacles(cand, baseClearance, blockedObstacles, extraMargin))
                    {
                        continue;
                    }

                    if (!PassesLooseSpacing(cand, false, selected, minOutdoorSpacing, minIndoorSpacing))
                    {
                        continue;
                    }

                    if (isPositionClear != null && !isPositionClear(cand, anchor.ZoneKind, baseClearance))
                    {
                        continue;
                    }

                    resolvedPos = cand;
                    return true;
                }
            }

            float jitterMax = Math.Max(0f, cfg.OutdoorAnchorJitterMaxMeters);
            float jitterMin = Math.Clamp(cfg.OutdoorAnchorJitterMinMeters, 0f, jitterMax);

            if (jitterMax > 0.01f)
            {
                for (int attempt = 0; attempt < maxAttempts; attempt++)
                {
                    SimVector3 cand = SamplePolarOffset(anchor.Position, jitterMin, jitterMax, ref posRng);
                    if (enforceWorldBounds && !IsInsideWorldBounds(cand, worldSizeMeters, edgePad))
                    {
                        continue;
                    }

                    if (!IsPositionClearOfObstacles(cand, baseClearance, blockedObstacles, extraMargin))
                    {
                        continue;
                    }

                    if (!PassesLooseSpacing(cand, false, selected, minOutdoorSpacing, minIndoorSpacing))
                    {
                        continue;
                    }

                    if (isPositionClear != null && !isPositionClear(cand, anchor.ZoneKind, baseClearance))
                    {
                        continue;
                    }

                    resolvedPos = cand;
                    return true;
                }
            }

            if ((!enforceWorldBounds || IsInsideWorldBounds(anchor.Position, worldSizeMeters, edgePad)) &&
                IsPositionClearOfObstacles(anchor.Position, baseClearance, blockedObstacles, extraMargin) &&
                PassesLooseSpacing(anchor.Position, false, selected, minOutdoorSpacing, minIndoorSpacing) &&
                (isPositionClear == null || isPositionClear(anchor.Position, anchor.ZoneKind, baseClearance)))
            {
                resolvedPos = anchor.Position;
                return true;
            }

            return false;
        }

        private static SimVector3 SamplePolarOffset(SimVector3 center, float minRadius, float maxRadius, ref uint rng)
        {
            double angle = DeterministicRng.NextUnitDouble(ref rng) * (Math.PI * 2.0);
            double minSq = minRadius * minRadius;
            double maxSq = maxRadius * maxRadius;
            float radius = (float)Math.Sqrt(minSq + (DeterministicRng.NextUnitDouble(ref rng) * (maxSq - minSq)));
            return new SimVector3(
                center.X + (float)(Math.Cos(angle) * radius),
                center.Y,
                center.Z + (float)(Math.Sin(angle) * radius));
        }

        private static bool IsInsideWorldBounds(SimVector3 pos, float worldSizeMeters, float edgePad)
        {
            return pos.X >= edgePad &&
                   pos.X <= worldSizeMeters - edgePad &&
                   pos.Z >= edgePad &&
                   pos.Z <= worldSizeMeters - edgePad;
        }

        private static bool PassesLooseSpacing(
            SimVector3 candPos,
            bool candIndoor,
            List<ResolvedLooseSlot> selected,
            float minOutdoorSpacing,
            float minIndoorSpacing)
        {
            float outSq = minOutdoorSpacing * minOutdoorSpacing;
            float inSq = minIndoorSpacing * minIndoorSpacing;

            for (int i = 0; i < selected.Count; i++)
            {
                ResolvedLooseSlot other = selected[i];
                bool otherIndoor = IsIndoorZone(other.Anchor.ZoneKind);
                float reqSq = (!candIndoor && !otherIndoor) ? outSq : inSq;
                if (reqSq <= 0f)
                {
                    continue;
                }

                // Multi-story vertical separation allows indoor items on separate floors directly above each other.
                if (candIndoor && otherIndoor && Math.Abs(candPos.Y - other.Position.Y) >= 2.2f)
                {
                    continue;
                }

                if (SimVector3.DistanceSquaredXZ(candPos, other.Position) < reqSq)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsIndoorZone(LooseItemZoneKind kind)
        {
            return kind == LooseItemZoneKind.HouseFloor || kind == LooseItemZoneKind.HouseCounter;
        }

        private static int GetQuadrant(SimVector3 pos, float halfWorld)
        {
            int q = 0;
            if (pos.X >= halfWorld)
            {
                q |= 1;
            }

            if (pos.Z >= halfWorld)
            {
                q |= 2;
            }

            return q;
        }

        private static string ResolveCrateKind(OutdoorCacheArchetype archetype, string itemId)
        {
            if (string.Equals(itemId, "med_antidote", StringComparison.Ordinal) ||
                string.Equals(itemId, "med_bandage", StringComparison.Ordinal) ||
                string.Equals(itemId, "loot_med_kit", StringComparison.Ordinal) ||
                string.Equals(itemId, "loot_med_supplies", StringComparison.Ordinal))
            {
                return "Med";
            }

            if (archetype == OutdoorCacheArchetype.Industrial ||
                archetype == OutdoorCacheArchetype.SecretHighTier ||
                string.Equals(itemId, "loot_electronics", StringComparison.Ordinal) ||
                string.Equals(itemId, "loot_vehicle_parts", StringComparison.Ordinal) ||
                string.Equals(itemId, "gun_carbine_556", StringComparison.Ordinal) ||
                string.Equals(itemId, "gun_smg_9mm", StringComparison.Ordinal) ||
                string.Equals(itemId, "gun_dmr_sks", StringComparison.Ordinal) ||
                string.Equals(itemId, "gun_sniper_308", StringComparison.Ordinal) ||
                (itemId != null && itemId.StartsWith("mod_", StringComparison.Ordinal)))
            {
                return "Tech";
            }

            return "Supply";
        }

        private static bool IsSecurePreferred(string itemId)
        {
            return string.Equals(itemId, "med_antidote", StringComparison.Ordinal) ||
                   (itemId != null && itemId.StartsWith("mod_", StringComparison.Ordinal));
        }

        private static bool IsHighTierAmmo(string itemId)
        {
            return string.Equals(itemId, "ammo_12g", StringComparison.Ordinal) ||
                   string.Equals(itemId, "ammo_556", StringComparison.Ordinal) ||
                   string.Equals(itemId, "ammo_762", StringComparison.Ordinal) ||
                   string.Equals(itemId, "ammo_308", StringComparison.Ordinal);
        }

        private static WeightedLootEntry[] GetCrateLootTable(OutdoorCacheArchetype archetype)
        {
            switch (archetype)
            {
                case OutdoorCacheArchetype.Roadside:
                    return new[]
                    {
                        new WeightedLootEntry("loot_vehicle_parts", 18f, 0.20f, 1, 1),
                        new WeightedLootEntry("loot_fuel_canister", 16f, 0.15f, 1, 1),
                        new WeightedLootEntry("loot_med_kit", 14f, 0.15f, 1, 2),
                        new WeightedLootEntry("med_bandage", 18f, 0.00f, 1, 2),
                        new WeightedLootEntry("ammo_9mm", 18f, 0.15f, 6, 12),
                        new WeightedLootEntry("ammo_12g", 12f, 0.20f, 4, 8),
                        new WeightedLootEntry("loot_water_bottle", 16f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_canned_food", 16f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_scrap_metal", 16f, 0.00f, 1, 3),
                        new WeightedLootEntry("melee_crowbar", 10f, 0.00f, 1, 1),
                        new WeightedLootEntry("melee_police_baton", 7f, 0.25f, 1, 1),
                        new WeightedLootEntry("melee_pipe_wrench", 6f, 0.30f, 1, 1),
                        new WeightedLootEntry("gun_pistol_9mm", 5f, 0.55f, 1, 1)
                    };

                case OutdoorCacheArchetype.Garden:
                    return new[]
                    {
                        new WeightedLootEntry("loot_canned_food", 24f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_water_bottle", 24f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_scrap_metal", 20f, 0.00f, 1, 3),
                        new WeightedLootEntry("med_bandage", 16f, 0.00f, 1, 2),
                        new WeightedLootEntry("melee_fire_axe", 7f, 0.35f, 1, 1),
                        new WeightedLootEntry("melee_combat_knife", 8f, 0.25f, 1, 1),
                        new WeightedLootEntry("melee_baseball_bat", 7f, 0.20f, 1, 1),
                        new WeightedLootEntry("melee_machete", 5f, 0.40f, 1, 1),
                        new WeightedLootEntry("loot_vehicle_parts", 10f, 0.25f, 1, 1),
                        new WeightedLootEntry("loot_fuel_canister", 6f, 0.15f, 1, 1)
                    };

                case OutdoorCacheArchetype.ForestCamp:
                    return new[]
                    {
                        new WeightedLootEntry("ammo_9mm", 16f, 0.10f, 6, 12),
                        new WeightedLootEntry("ammo_12g", 14f, 0.20f, 4, 8),
                        new WeightedLootEntry("ammo_556", 12f, 0.35f, 6, 12),
                        new WeightedLootEntry("ammo_762", 10f, 0.35f, 6, 12),
                        new WeightedLootEntry("ammo_308", 6f, 0.50f, 4, 8),
                        new WeightedLootEntry("loot_canned_food", 18f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_water_bottle", 16f, 0.00f, 1, 2),
                        new WeightedLootEntry("med_bandage", 14f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_med_kit", 12f, 0.15f, 1, 2),
                        new WeightedLootEntry("med_antidote", 5f, 0.60f, 1, 1),
                        new WeightedLootEntry("melee_machete", 6f, 0.40f, 1, 1),
                        new WeightedLootEntry("gun_shotgun_12g", 6f, 0.55f, 1, 1),
                        new WeightedLootEntry("gun_dmr_sks", 4f, 0.65f, 1, 1),
                        new WeightedLootEntry("mod_tactical_light", 6f, 0.50f, 1, 1),
                        new WeightedLootEntry("mod_scope_3x", 4.5f, 0.60f, 1, 1),
                        new WeightedLootEntry("mod_bipod", 4.5f, 0.55f, 1, 1)
                    };

                case OutdoorCacheArchetype.Industrial:
                    return new[]
                    {
                        new WeightedLootEntry("loot_electronics", 20f, 0.20f, 1, 2),
                        new WeightedLootEntry("loot_vehicle_parts", 22f, 0.20f, 1, 1),
                        new WeightedLootEntry("loot_fuel_canister", 18f, 0.20f, 1, 1),
                        new WeightedLootEntry("loot_scrap_metal", 20f, 0.00f, 2, 4),
                        new WeightedLootEntry("ammo_556", 12f, 0.30f, 6, 12),
                        new WeightedLootEntry("ammo_762", 10f, 0.30f, 6, 12),
                        new WeightedLootEntry("ammo_9mm", 14f, 0.10f, 6, 12),
                        new WeightedLootEntry("mod_suppressor", 5f, 0.65f, 1, 1),
                        new WeightedLootEntry("mod_muzzle_brake", 5f, 0.55f, 1, 1),
                        new WeightedLootEntry("mod_extended_mag", 6f, 0.55f, 1, 1),
                        new WeightedLootEntry("mod_quick_mag", 5f, 0.50f, 1, 1),
                        new WeightedLootEntry("mod_laser_sight", 5f, 0.50f, 1, 1),
                        new WeightedLootEntry("mod_vertical_grip", 5f, 0.50f, 1, 1),
                        new WeightedLootEntry("mod_tactical_stock", 4.5f, 0.55f, 1, 1),
                        new WeightedLootEntry("melee_pipe_wrench", 7f, 0.25f, 1, 1),
                        new WeightedLootEntry("melee_sledgehammer", 5f, 0.45f, 1, 1),
                        new WeightedLootEntry("gun_smg_9mm", 6f, 0.60f, 1, 1)
                    };

                case OutdoorCacheArchetype.SecretHighTier:
                    return new[]
                    {
                        new WeightedLootEntry("gun_carbine_556", 14f, 0.45f, 1, 1),
                        new WeightedLootEntry("gun_dmr_sks", 12f, 0.45f, 1, 1),
                        new WeightedLootEntry("gun_sniper_308", 9f, 0.60f, 1, 1),
                        new WeightedLootEntry("gun_shotgun_12g", 13f, 0.30f, 1, 1),
                        new WeightedLootEntry("gun_smg_9mm", 13f, 0.35f, 1, 1),
                        new WeightedLootEntry("ammo_762", 10f, 0.25f, 8, 16),
                        new WeightedLootEntry("ammo_308", 8f, 0.35f, 5, 10),
                        new WeightedLootEntry("mod_suppressor", 12f, 0.40f, 1, 1),
                        new WeightedLootEntry("mod_muzzle_brake", 9f, 0.30f, 1, 1),
                        new WeightedLootEntry("mod_red_dot", 12f, 0.35f, 1, 1),
                        new WeightedLootEntry("mod_scope_3x", 11f, 0.35f, 1, 1),
                        new WeightedLootEntry("mod_scope_6x", 9f, 0.45f, 1, 1),
                        new WeightedLootEntry("mod_extended_mag", 11f, 0.30f, 1, 1),
                        new WeightedLootEntry("mod_quick_mag", 9f, 0.25f, 1, 1),
                        new WeightedLootEntry("mod_tactical_light", 10f, 0.25f, 1, 1),
                        new WeightedLootEntry("mod_laser_sight", 9f, 0.25f, 1, 1),
                        new WeightedLootEntry("mod_vertical_grip", 9f, 0.25f, 1, 1),
                        new WeightedLootEntry("mod_bipod", 9f, 0.35f, 1, 1),
                        new WeightedLootEntry("mod_tactical_stock", 9f, 0.30f, 1, 1),
                        new WeightedLootEntry("med_antidote", 14f, 0.35f, 1, 1),
                        new WeightedLootEntry("loot_vehicle_parts", 11f, 0.20f, 1, 1)
                    };

                default:
                    return new[]
                    {
                        new WeightedLootEntry("loot_canned_food", 20f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_water_bottle", 20f, 0.00f, 1, 2),
                        new WeightedLootEntry("med_bandage", 15f, 0.00f, 1, 2)
                    };
            }
        }

        private static WeightedLootEntry[] GetLooseLootTable(LooseItemZoneKind zoneKind)
        {
            switch (zoneKind)
            {
                case LooseItemZoneKind.HouseFloor:
                    return new[]
                    {
                        new WeightedLootEntry("loot_canned_food", 16f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_water_bottle", 16f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_scrap_metal", 14f, 0.00f, 1, 3),
                        new WeightedLootEntry("med_bandage", 11f, 0.00f, 1, 2),
                        new WeightedLootEntry("ammo_9mm", 11f, 0.15f, 4, 12),
                        new WeightedLootEntry("ammo_12g", 8f, 0.20f, 4, 8),
                        new WeightedLootEntry("melee_crowbar", 7f, 0.00f, 1, 1),
                        new WeightedLootEntry("melee_fire_axe", 4f, 0.35f, 1, 1),
                        new WeightedLootEntry("melee_baseball_bat", 5f, 0.20f, 1, 1),
                        new WeightedLootEntry("melee_machete", 4f, 0.35f, 1, 1),
                        new WeightedLootEntry("melee_pipe_wrench", 4.5f, 0.25f, 1, 1),
                        new WeightedLootEntry("loot_electronics", 7f, 0.20f, 1, 1),
                        new WeightedLootEntry("loot_med_supplies", 8f, 0.15f, 1, 2),
                        new WeightedLootEntry("loot_vehicle_parts", 5f, 0.20f, 1, 1),
                        new WeightedLootEntry("loot_fuel_canister", 5f, 0.20f, 1, 1),
                        new WeightedLootEntry("gun_shotgun_12g", 2.5f, 0.60f, 1, 1)
                    };

                case LooseItemZoneKind.HouseCounter:
                    return new[]
                    {
                        new WeightedLootEntry("med_bandage", 15f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_med_kit", 11f, 0.15f, 1, 2),
                        new WeightedLootEntry("loot_med_supplies", 13f, 0.20f, 1, 2),
                        new WeightedLootEntry("med_antidote", 4f, 0.65f, 1, 1),
                        new WeightedLootEntry("loot_canned_food", 14f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_water_bottle", 14f, 0.00f, 1, 2),
                        new WeightedLootEntry("ammo_9mm", 10f, 0.15f, 4, 10),
                        new WeightedLootEntry("melee_combat_knife", 6f, 0.25f, 1, 1),
                        new WeightedLootEntry("gun_pistol_9mm", 3.5f, 0.55f, 1, 1),
                        new WeightedLootEntry("mod_red_dot", 3f, 0.60f, 1, 1),
                        new WeightedLootEntry("mod_tactical_light", 3.5f, 0.50f, 1, 1),
                        new WeightedLootEntry("mod_quick_mag", 3f, 0.50f, 1, 1),
                        new WeightedLootEntry("mod_laser_sight", 3f, 0.50f, 1, 1),
                        new WeightedLootEntry("mod_muzzle_brake", 3f, 0.55f, 1, 1)
                    };

                case LooseItemZoneKind.OutdoorRoadside:
                    return new[]
                    {
                        new WeightedLootEntry("loot_scrap_metal", 18f, 0.00f, 1, 3),
                        new WeightedLootEntry("loot_vehicle_parts", 14f, 0.20f, 1, 1),
                        new WeightedLootEntry("loot_fuel_canister", 16f, 0.20f, 1, 1),
                        new WeightedLootEntry("loot_water_bottle", 15f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_canned_food", 14f, 0.00f, 1, 2),
                        new WeightedLootEntry("ammo_9mm", 12f, 0.15f, 4, 12),
                        new WeightedLootEntry("ammo_12g", 8f, 0.20f, 4, 8),
                        new WeightedLootEntry("med_bandage", 11f, 0.00f, 1, 2),
                        new WeightedLootEntry("melee_crowbar", 7f, 0.00f, 1, 1),
                        new WeightedLootEntry("melee_police_baton", 5f, 0.25f, 1, 1),
                        new WeightedLootEntry("melee_pipe_wrench", 4.5f, 0.25f, 1, 1),
                        new WeightedLootEntry("loot_med_kit", 6f, 0.20f, 1, 1),
                        new WeightedLootEntry("gun_pistol_9mm", 3f, 0.55f, 1, 1)
                    };

                case LooseItemZoneKind.OutdoorGarden:
                    return new[]
                    {
                        new WeightedLootEntry("loot_canned_food", 20f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_water_bottle", 20f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_scrap_metal", 16f, 0.00f, 1, 3),
                        new WeightedLootEntry("med_bandage", 12f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_med_supplies", 8f, 0.15f, 1, 2),
                        new WeightedLootEntry("melee_fire_axe", 6f, 0.30f, 1, 1),
                        new WeightedLootEntry("melee_combat_knife", 7f, 0.25f, 1, 1),
                        new WeightedLootEntry("melee_baseball_bat", 6f, 0.20f, 1, 1),
                        new WeightedLootEntry("melee_machete", 4.5f, 0.35f, 1, 1),
                        new WeightedLootEntry("loot_vehicle_parts", 7f, 0.20f, 1, 1),
                        new WeightedLootEntry("loot_fuel_canister", 6f, 0.15f, 1, 1)
                    };

                case LooseItemZoneKind.OutdoorForest:
                    return new[]
                    {
                        new WeightedLootEntry("ammo_9mm", 13f, 0.10f, 4, 12),
                        new WeightedLootEntry("ammo_12g", 11f, 0.20f, 4, 8),
                        new WeightedLootEntry("ammo_556", 10f, 0.35f, 4, 10),
                        new WeightedLootEntry("ammo_762", 9f, 0.35f, 6, 12),
                        new WeightedLootEntry("ammo_308", 6f, 0.50f, 4, 8),
                        new WeightedLootEntry("loot_canned_food", 14f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_water_bottle", 14f, 0.00f, 1, 2),
                        new WeightedLootEntry("med_bandage", 11f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_med_kit", 8f, 0.15f, 1, 2),
                        new WeightedLootEntry("med_antidote", 3f, 0.65f, 1, 1),
                        new WeightedLootEntry("gun_shotgun_12g", 3.5f, 0.55f, 1, 1),
                        new WeightedLootEntry("gun_carbine_556", 2.5f, 0.70f, 1, 1),
                        new WeightedLootEntry("gun_dmr_sks", 3f, 0.65f, 1, 1),
                        new WeightedLootEntry("gun_sniper_308", 2.5f, 0.75f, 1, 1),
                        new WeightedLootEntry("mod_red_dot", 3.5f, 0.55f, 1, 1),
                        new WeightedLootEntry("mod_scope_3x", 3.5f, 0.55f, 1, 1),
                        new WeightedLootEntry("mod_scope_6x", 3f, 0.65f, 1, 1),
                        new WeightedLootEntry("mod_bipod", 3.5f, 0.55f, 1, 1),
                        new WeightedLootEntry("mod_tactical_light", 4f, 0.50f, 1, 1),
                        new WeightedLootEntry("melee_machete", 4.5f, 0.40f, 1, 1)
                    };

                case LooseItemZoneKind.OutdoorIndustrial:
                    return new[]
                    {
                        new WeightedLootEntry("loot_electronics", 18f, 0.20f, 1, 1),
                        new WeightedLootEntry("loot_vehicle_parts", 18f, 0.20f, 1, 1),
                        new WeightedLootEntry("loot_fuel_canister", 16f, 0.20f, 1, 1),
                        new WeightedLootEntry("loot_scrap_metal", 18f, 0.00f, 1, 3),
                        new WeightedLootEntry("ammo_556", 10f, 0.30f, 4, 10),
                        new WeightedLootEntry("ammo_762", 9f, 0.30f, 6, 12),
                        new WeightedLootEntry("ammo_308", 5f, 0.45f, 4, 8),
                        new WeightedLootEntry("ammo_9mm", 11f, 0.10f, 4, 12),
                        new WeightedLootEntry("loot_med_supplies", 8f, 0.20f, 1, 2),
                        new WeightedLootEntry("melee_crowbar", 7f, 0.00f, 1, 1),
                        new WeightedLootEntry("melee_pipe_wrench", 6f, 0.25f, 1, 1),
                        new WeightedLootEntry("melee_sledgehammer", 4.5f, 0.45f, 1, 1),
                        new WeightedLootEntry("med_bandage", 8f, 0.00f, 1, 2),
                        new WeightedLootEntry("mod_suppressor", 3.5f, 0.65f, 1, 1),
                        new WeightedLootEntry("mod_muzzle_brake", 3.5f, 0.55f, 1, 1),
                        new WeightedLootEntry("mod_extended_mag", 4f, 0.55f, 1, 1),
                        new WeightedLootEntry("mod_quick_mag", 3.5f, 0.50f, 1, 1),
                        new WeightedLootEntry("mod_laser_sight", 3.5f, 0.50f, 1, 1),
                        new WeightedLootEntry("mod_vertical_grip", 3.5f, 0.55f, 1, 1),
                        new WeightedLootEntry("mod_tactical_stock", 3.5f, 0.55f, 1, 1),
                        new WeightedLootEntry("gun_smg_9mm", 3.5f, 0.60f, 1, 1)
                    };

                case LooseItemZoneKind.OutdoorPark:
                    return new[]
                    {
                        new WeightedLootEntry("loot_water_bottle", 19f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_canned_food", 18f, 0.00f, 1, 2),
                        new WeightedLootEntry("med_bandage", 14f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_med_kit", 9f, 0.20f, 1, 2),
                        new WeightedLootEntry("loot_med_supplies", 7f, 0.15f, 1, 2),
                        new WeightedLootEntry("loot_scrap_metal", 11f, 0.00f, 1, 3),
                        new WeightedLootEntry("loot_electronics", 6f, 0.20f, 1, 1),
                        new WeightedLootEntry("ammo_9mm", 10f, 0.15f, 4, 10),
                        new WeightedLootEntry("melee_combat_knife", 6f, 0.25f, 1, 1),
                        new WeightedLootEntry("melee_police_baton", 4.5f, 0.25f, 1, 1),
                        new WeightedLootEntry("melee_baseball_bat", 5f, 0.20f, 1, 1),
                        new WeightedLootEntry("mod_tactical_light", 4f, 0.50f, 1, 1)
                    };

                default:
                    return new[]
                    {
                        new WeightedLootEntry("loot_canned_food", 20f, 0.00f, 1, 2),
                        new WeightedLootEntry("loot_water_bottle", 20f, 0.00f, 1, 2),
                        new WeightedLootEntry("med_bandage", 15f, 0.00f, 1, 2)
                    };
            }
        }

        private static WeightedLootEntry RollWeightedEntry(WeightedLootEntry[] table, int sectorRiskTier, ref uint rng)
        {
            int tierBonus = Math.Max(0, sectorRiskTier - 1);
            float totalWeight = 0f;
            for (int i = 0; i < table.Length; i++)
            {
                float w = table[i].BaseWeight * (1f + (tierBonus * table[i].RareBoostPerTier));
                totalWeight += Math.Max(0f, w);
            }

            if (totalWeight <= 0f)
            {
                return table[0];
            }

            float roll = (float)(DeterministicRng.NextUnitDouble(ref rng) * totalWeight);
            float acc = 0f;
            for (int i = 0; i < table.Length; i++)
            {
                float w = Math.Max(0f, table[i].BaseWeight * (1f + (tierBonus * table[i].RareBoostPerTier)));
                acc += w;
                if (roll <= acc)
                {
                    return table[i];
                }
            }

            return table[table.Length - 1];
        }

        private static List<WorldLootCrateAnchorSpec> DeduplicateAndSortCrates(IReadOnlyList<WorldLootCrateAnchorSpec> anchors)
        {
            var result = new List<WorldLootCrateAnchorSpec>();
            if (anchors == null || anchors.Count == 0)
            {
                return result;
            }

            var seen = new HashSet<int>();
            for (int i = 0; i < anchors.Count; i++)
            {
                WorldLootCrateAnchorSpec a = anchors[i];
                if (a != null && seen.Add(a.AnchorId))
                {
                    result.Add(a);
                }
            }

            result.Sort((a, b) => a.AnchorId.CompareTo(b.AnchorId));
            return result;
        }

        private static List<WorldLooseItemAnchorSpec> DeduplicateAndSortLoose(IReadOnlyList<WorldLooseItemAnchorSpec> anchors)
        {
            var result = new List<WorldLooseItemAnchorSpec>();
            if (anchors == null || anchors.Count == 0)
            {
                return result;
            }

            var seen = new HashSet<int>();
            for (int i = 0; i < anchors.Count; i++)
            {
                WorldLooseItemAnchorSpec a = anchors[i];
                if (a != null && seen.Add(a.AnchorId))
                {
                    result.Add(a);
                }
            }

            result.Sort((a, b) => a.AnchorId.CompareTo(b.AnchorId));
            return result;
        }

        private static int NextIntInclusive(ref uint rng, int min, int max)
        {
            if (max <= min)
            {
                return min;
            }

            uint span = unchecked((uint)(max - min + 1));
            uint offset = DeterministicRng.NextUInt(ref rng) % span;
            return min + (int)offset;
        }

        private static void Shuffle<T>(IList<T> list, ref uint rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = (int)(DeterministicRng.NextUInt(ref rng) % (uint)(i + 1));
                T tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }
    }
}
