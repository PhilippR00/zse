using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    public readonly struct RoomSpawnZoneSpec
    {
        public string ZoneId { get; }
        public int MinCount { get; }
        public int MaxCount { get; }
        public float WalkerWeight { get; }
        public float RunnerWeight { get; }
        public IReadOnlyList<SimVector3> CandidatePositions { get; }

        public RoomSpawnZoneSpec(
            string zoneId,
            int minCount,
            int maxCount,
            float walkerWeight,
            float runnerWeight,
            IReadOnlyList<SimVector3> candidatePositions)
        {
            ZoneId = zoneId ?? string.Empty;
            MinCount = Math.Max(0, minCount);
            MaxCount = Math.Max(MinCount, maxCount);
            WalkerWeight = Math.Max(0f, walkerWeight);
            RunnerWeight = Math.Max(0f, runnerWeight);
            CandidatePositions = candidatePositions ?? Array.Empty<SimVector3>();
        }
    }

    public readonly struct BuildingSpawnSpec
    {
        public int BuildingMinEnemies { get; }
        public int BuildingMaxEnemies { get; }
        public float CellJitterRadiusMeters { get; }
        public IReadOnlyList<RoomSpawnZoneSpec> Zones { get; }

        public BuildingSpawnSpec(
            int buildingMinEnemies,
            int buildingMaxEnemies,
            IReadOnlyList<RoomSpawnZoneSpec> zones,
            float cellJitterRadiusMeters = 0.45f)
        {
            BuildingMinEnemies = Math.Max(0, buildingMinEnemies);
            BuildingMaxEnemies = Math.Max(BuildingMinEnemies, buildingMaxEnemies);
            Zones = zones ?? Array.Empty<RoomSpawnZoneSpec>();
            CellJitterRadiusMeters = Math.Max(0f, cellJitterRadiusMeters);
        }
    }

    public readonly struct PlannedEnemySpawn
    {
        public string ZoneId { get; }
        public EnemyArchetype Archetype { get; }
        public SimVector3 Position { get; }
        public float YawDegrees { get; }

        public PlannedEnemySpawn(string zoneId, EnemyArchetype archetype, SimVector3 position, float yawDegrees)
        {
            ZoneId = zoneId;
            Archetype = archetype;
            Position = position;
            YawDegrees = yawDegrees;
        }
    }

    /// <summary>
    /// Deterministic (seed-based) probabilistic enemy spawn planner for walkable rooms/zones.
    /// Avoids predictable fixed enemy coordinates: each raid rolls random counts, room positions,
    /// and Walker/Runner composition within configured building and zone budgets.
    /// </summary>
    public static class DynamicSpawnZonePlanner
    {
        public static List<PlannedEnemySpawn> PlanSpawns(
            BuildingSpawnSpec spec,
            int seed,
            EnemyArchetypeMask allowedArchetypes = EnemyArchetypeMask.All)
        {
            return PlanSpawnsCore(spec, seed, useContextSelector: false, ZombieSpawnContext.OutdoorStreet, null, isNight: false, allowedArchetypes);
        }

        public static List<PlannedEnemySpawn> PlanSpawnsWithContext(
            BuildingSpawnSpec spec,
            int seed,
            ZombieSpawnContext context,
            LivingWorldConfig config = null,
            bool isNight = false)
        {
            return PlanSpawnsCore(spec, seed, useContextSelector: true, context, config, isNight, EnemyArchetypeMask.All);
        }

        private static List<PlannedEnemySpawn> PlanSpawnsCore(
            BuildingSpawnSpec spec,
            int seed,
            bool useContextSelector,
            ZombieSpawnContext context,
            LivingWorldConfig config,
            bool isNight,
            EnemyArchetypeMask allowedArchetypes)
        {
            var result = new List<PlannedEnemySpawn>();
            if (spec.Zones == null || spec.Zones.Count == 0 || spec.BuildingMaxEnemies <= 0)
            {
                return result;
            }

            var rng = new Random(seed);
            uint archetypeRng = DeterministicRng.MixSeed(seed, 0x5A4F4E45u ^ unchecked((uint)((int)context + 1) * 0x9E3779B9u));
            LivingWorldConfig effectiveConfig = useContextSelector ? (config ?? LivingWorldConfig.Default()) : null;
            int zoneCount = spec.Zones.Count;
            var counts = new int[zoneCount];
            var maxCaps = new int[zoneCount];
            int total = 0;

            for (int i = 0; i < zoneCount; i++)
            {
                RoomSpawnZoneSpec z = spec.Zones[i];
                int cap = Math.Min(z.MaxCount, z.CandidatePositions.Count);
                maxCaps[i] = cap;
                int minC = Math.Min(z.MinCount, cap);
                int rolled = cap > minC ? rng.Next(minC, cap + 1) : minC;
                counts[i] = rolled;
                total += rolled;
            }

            // Enforce buildingMaxEnemies by randomly trimming zones above their minCount
            while (total > spec.BuildingMaxEnemies)
            {
                var trimmable = new List<int>();
                for (int i = 0; i < zoneCount; i++)
                {
                    int minC = Math.Min(spec.Zones[i].MinCount, maxCaps[i]);
                    if (counts[i] > minC)
                    {
                        trimmable.Add(i);
                    }
                }

                if (trimmable.Count == 0)
                {
                    // Fallback: trim any zone with count > 0
                    for (int i = 0; i < zoneCount; i++)
                    {
                        if (counts[i] > 0)
                        {
                            trimmable.Add(i);
                        }
                    }
                }

                if (trimmable.Count == 0)
                {
                    break;
                }

                int pick = trimmable[rng.Next(trimmable.Count)];
                counts[pick]--;
                total--;
            }

            // Enforce buildingMinEnemies by randomly adding into zones with remaining capacity
            while (total < spec.BuildingMinEnemies)
            {
                var expandable = new List<int>();
                for (int i = 0; i < zoneCount; i++)
                {
                    if (counts[i] < maxCaps[i])
                    {
                        expandable.Add(i);
                    }
                }

                if (expandable.Count == 0)
                {
                    break;
                }

                int pick = expandable[rng.Next(expandable.Count)];
                counts[pick]++;
                total++;
            }

            // Pick distinct random cells per zone + subtle jitter & facing yaw
            for (int i = 0; i < zoneCount; i++)
            {
                int spawnCount = counts[i];
                if (spawnCount <= 0)
                {
                    continue;
                }

                RoomSpawnZoneSpec z = spec.Zones[i];
                var pool = new List<SimVector3>(z.CandidatePositions);
                Shuffle(pool, rng);

                float weightSum = z.WalkerWeight + z.RunnerWeight;
                float walkerProb = weightSum > 0f ? z.WalkerWeight / weightSum : 1f;

                for (int k = 0; k < spawnCount && k < pool.Count; k++)
                {
                    SimVector3 basePos = pool[k];
                    float angle = (float)(rng.NextDouble() * Math.PI * 2.0);
                    float dist = (float)(rng.NextDouble() * spec.CellJitterRadiusMeters);
                    var pos = new SimVector3(
                        basePos.X + (float)Math.Cos(angle) * dist,
                        basePos.Y,
                        basePos.Z + (float)Math.Sin(angle) * dist);

                    EnemyArchetype arch;
                    if (useContextSelector)
                    {
                        arch = ZombieArchetypeSelector.SelectArchetype(context, walkerProb, isNight, effectiveConfig, ref archetypeRng);
                    }
                    else
                    {
                        EnemyArchetypeMask sanitizedAllowed = EnemyArchetypeMaskHelper.Sanitize(allowedArchetypes);
                        bool walkerAllowed = sanitizedAllowed.Contains(EnemyArchetype.Walker);
                        bool runnerAllowed = sanitizedAllowed.Contains(EnemyArchetype.Runner);
                        if (walkerAllowed && runnerAllowed)
                        {
                            arch = rng.NextDouble() < walkerProb ? EnemyArchetype.Walker : EnemyArchetype.Runner;
                        }
                        else if (walkerAllowed)
                        {
                            arch = EnemyArchetype.Walker;
                        }
                        else if (runnerAllowed)
                        {
                            arch = EnemyArchetype.Runner;
                        }
                        else
                        {
                            arch = EnemyArchetypeMaskHelper.FirstAllowed(sanitizedAllowed);
                        }
                    }

                    float yaw = (float)(rng.NextDouble() * 360.0);
                    result.Add(new PlannedEnemySpawn(z.ZoneId, arch, pos, yaw));
                }
            }

            return result;
        }

        private static void Shuffle<T>(IList<T> list, Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                T tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }
    }
}
