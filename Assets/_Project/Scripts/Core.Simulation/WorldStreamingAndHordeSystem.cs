using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    public readonly struct PoiStreamingZoneSpec
    {
        public string ZoneId { get; }
        public SimVector3 Center { get; }

        public PoiStreamingZoneSpec(string zoneId, SimVector3 center)
        {
            ZoneId = zoneId ?? string.Empty;
            Center = center;
        }
    }

    public readonly struct PoiStreamingUpdate
    {
        public IReadOnlyList<int> ActivatedZoneIndices { get; }
        public IReadOnlyList<int> DeactivatedZoneIndices { get; }
        public int ActiveCount { get; }

        public PoiStreamingUpdate(
            IReadOnlyList<int> activatedZoneIndices,
            IReadOnlyList<int> deactivatedZoneIndices,
            int activeCount)
        {
            ActivatedZoneIndices = activatedZoneIndices ?? Array.Empty<int>();
            DeactivatedZoneIndices = deactivatedZoneIndices ?? Array.Empty<int>();
            ActiveCount = activeCount;
        }
    }

    /// <summary>
    /// Host-authoritative distance-based POI streaming planner for 600–1000m maps.
    /// Uses hysteresis (activateRadius vs deactivateRadius) to prevent thrashing at zone borders
    /// and supports multiple Co-op player positions seamlessly.
    /// </summary>
    public sealed class PoiStreamingPlanner
    {
        private readonly List<PoiStreamingZoneSpec> _zones = new List<PoiStreamingZoneSpec>();
        private readonly List<bool> _activeFlags = new List<bool>();

        public float ActivateRadiusMeters { get; }
        public float DeactivateRadiusMeters { get; }
        public int ZoneCount => _zones.Count;

        public PoiStreamingPlanner(
            IReadOnlyList<PoiStreamingZoneSpec> zones,
            float activateRadiusMeters = 140f,
            float hysteresisMeters = 25f)
        {
            ActivateRadiusMeters = Math.Max(20f, activateRadiusMeters);
            DeactivateRadiusMeters = ActivateRadiusMeters + Math.Max(5f, hysteresisMeters);

            if (zones != null)
            {
                for (int i = 0; i < zones.Count; i++)
                {
                    _zones.Add(zones[i]);
                    _activeFlags.Add(false);
                }
            }
        }

        public bool IsZoneActive(int index)
        {
            return index >= 0 && index < _activeFlags.Count && _activeFlags[index];
        }

        public void Reset()
        {
            for (int i = 0; i < _activeFlags.Count; i++)
            {
                _activeFlags[i] = false;
            }
        }

        public PoiStreamingUpdate Evaluate(IReadOnlyList<SimVector3> playerPositions)
        {
            var activated = new List<int>();
            var deactivated = new List<int>();
            float actSq = ActivateRadiusMeters * ActivateRadiusMeters;
            float deactSq = DeactivateRadiusMeters * DeactivateRadiusMeters;
            int activeCount = 0;

            for (int i = 0; i < _zones.Count; i++)
            {
                float nearestSq = float.MaxValue;
                if (playerPositions != null)
                {
                    SimVector3 zc = _zones[i].Center;
                    for (int p = 0; p < playerPositions.Count; p++)
                    {
                        float dx = playerPositions[p].X - zc.X;
                        float dz = playerPositions[p].Z - zc.Z;
                        float dSq = dx * dx + dz * dz;
                        if (dSq < nearestSq)
                        {
                            nearestSq = dSq;
                        }
                    }
                }

                bool currentlyActive = _activeFlags[i];
                if (!currentlyActive && nearestSq <= actSq)
                {
                    _activeFlags[i] = true;
                    activated.Add(i);
                }
                else if (currentlyActive && nearestSq > deactSq)
                {
                    _activeFlags[i] = false;
                    deactivated.Add(i);
                }

                if (_activeFlags[i])
                {
                    activeCount++;
                }
            }

            return new PoiStreamingUpdate(activated, deactivated, activeCount);
        }
    }

    public sealed class RandomHordeConfig
    {
        public bool Enabled { get; }
        public double MinIntervalSeconds { get; }
        public double MaxIntervalSeconds { get; }
        public int MinHordeSize { get; }
        public int MaxHordeSize { get; }
        public float WalkerRatio { get; }
        public float SpawnMinDistanceMeters { get; }
        public float SpawnMaxDistanceMeters { get; }
        public int MaxWavesPerRaid { get; }
        public EnemyArchetypeMask AllowedArchetypesMask { get; }

        public RandomHordeConfig(
            bool enabled = true,
            double minIntervalSeconds = 240.0,
            double maxIntervalSeconds = 420.0,
            int minHordeSize = 4,
            int maxHordeSize = 7,
            float walkerRatio = 0.7f,
            float spawnMinDistanceMeters = 45f,
            float spawnMaxDistanceMeters = 80f,
            int maxWavesPerRaid = 6,
            EnemyArchetypeMask allowedArchetypesMask = EnemyArchetypeMask.All)
        {
            Enabled = enabled;
            MinIntervalSeconds = Math.Max(15.0, minIntervalSeconds);
            MaxIntervalSeconds = Math.Max(MinIntervalSeconds, maxIntervalSeconds);
            MinHordeSize = Math.Max(1, minHordeSize);
            MaxHordeSize = Math.Max(MinHordeSize, maxHordeSize);
            WalkerRatio = Math.Clamp(walkerRatio, 0f, 1f);
            SpawnMinDistanceMeters = Math.Max(15f, spawnMinDistanceMeters);
            SpawnMaxDistanceMeters = Math.Max(SpawnMinDistanceMeters + 5f, spawnMaxDistanceMeters);
            MaxWavesPerRaid = Math.Max(1, maxWavesPerRaid);
            AllowedArchetypesMask = EnemyArchetypeMaskHelper.Sanitize(allowedArchetypesMask);
        }
    }

    public readonly struct PlannedHordeMember
    {
        public EnemyArchetype Archetype { get; }
        public SimVector3 SpawnPosition { get; }
        public float YawDegrees { get; }

        public PlannedHordeMember(EnemyArchetype archetype, SimVector3 spawnPosition, float yawDegrees)
        {
            Archetype = archetype;
            SpawnPosition = spawnPosition;
            YawDegrees = yawDegrees;
        }
    }

    public sealed class PlannedHordeWave
    {
        public int WaveIndex { get; }
        public SimVector3 RallyPoint { get; }
        public IReadOnlyList<PlannedHordeMember> Members { get; }

        public PlannedHordeWave(int waveIndex, SimVector3 rallyPoint, IReadOnlyList<PlannedHordeMember> members)
        {
            WaveIndex = waveIndex;
            RallyPoint = rallyPoint;
            Members = members ?? Array.Empty<PlannedHordeMember>();
        }
    }

    /// <summary>
    /// Deterministic Host-authoritative random horde wave scheduler for large maps.
    /// Periodically spawns a roaming Walker/Runner pack at a safe perimeter ring around the player.
    /// </summary>
    public sealed class RandomHordeSpawnerState
    {
        private uint _rngState;

        public RandomHordeConfig Config { get; }
        public double TimeUntilNextWaveSeconds { get; private set; }
        public int WavesSpawned { get; private set; }

        public RandomHordeSpawnerState(RandomHordeConfig config, int seed = 20260301)
        {
            Config = config ?? new RandomHordeConfig();
            ResetForRaid(seed);
        }

        public void ResetForRaid(int seed)
        {
            _rngState = unchecked((uint)(seed == 0 ? 0x5A5E3101 : seed));
            WavesSpawned = 0;
            TimeUntilNextWaveSeconds = RollNextInterval();
        }

        public bool Tick(
            double deltaSeconds,
            SimVector3 playerPosition,
            float worldSizeMeters,
            out PlannedHordeWave wave)
        {
            wave = null;
            if (!Config.Enabled ||
                WavesSpawned >= Config.MaxWavesPerRaid ||
                double.IsNaN(deltaSeconds) ||
                double.IsInfinity(deltaSeconds) ||
                deltaSeconds <= 0.0)
            {
                return false;
            }

            TimeUntilNextWaveSeconds -= deltaSeconds;
            if (TimeUntilNextWaveSeconds > 0.0)
            {
                return false;
            }

            WavesSpawned++;
            TimeUntilNextWaveSeconds = RollNextInterval();

            float margin = Math.Min(24f, worldSizeMeters * 0.1f);
            float minBound = margin;
            float maxBound = Math.Max(minBound + 1f, worldSizeMeters - margin);

            float minDistSq = Config.SpawnMinDistanceMeters * Config.SpawnMinDistanceMeters;
            float centerX = minBound;
            float centerZ = minBound;
            bool foundValidCenter = false;
            float bestDistSq = -1f;
            float bestX = centerX;
            float bestZ = centerZ;

            for (int attempt = 0; attempt < 16; attempt++)
            {
                double angle = NextUnitDouble() * Math.PI * 2.0;
                float dist = Config.SpawnMinDistanceMeters +
                             (float)(NextUnitDouble() * (Config.SpawnMaxDistanceMeters - Config.SpawnMinDistanceMeters));
                float candX = Math.Clamp(playerPosition.X + (float)Math.Cos(angle) * dist, minBound, maxBound);
                float candZ = Math.Clamp(playerPosition.Z + (float)Math.Sin(angle) * dist, minBound, maxBound);
                float dx = candX - playerPosition.X;
                float dz = candZ - playerPosition.Z;
                float dSq = (dx * dx) + (dz * dz);
                if (dSq > bestDistSq)
                {
                    bestDistSq = dSq;
                    bestX = candX;
                    bestZ = candZ;
                }

                if (dSq >= minDistSq)
                {
                    centerX = candX;
                    centerZ = candZ;
                    foundValidCenter = true;
                    break;
                }
            }

            if (!foundValidCenter)
            {
                // Fallback: push directly toward map center so corner players never get a 0m spawn.
                float mid = (minBound + maxBound) * 0.5f;
                float toMidX = mid - playerPosition.X;
                float toMidZ = mid - playerPosition.Z;
                float len = (float)Math.Sqrt((toMidX * toMidX) + (toMidZ * toMidZ));
                if (len > 1e-3f)
                {
                    float pushDist = Config.SpawnMinDistanceMeters;
                    float candX = Math.Clamp(playerPosition.X + (toMidX / len) * pushDist, minBound, maxBound);
                    float candZ = Math.Clamp(playerPosition.Z + (toMidZ / len) * pushDist, minBound, maxBound);
                    float dx = candX - playerPosition.X;
                    float dz = candZ - playerPosition.Z;
                    if ((dx * dx) + (dz * dz) >= bestDistSq)
                    {
                        bestX = candX;
                        bestZ = candZ;
                    }
                }

                centerX = bestX;
                centerZ = bestZ;
            }

            var rally = new SimVector3(centerX, playerPosition.Y, centerZ);

            int count = Config.MinHordeSize == Config.MaxHordeSize
                ? Config.MinHordeSize
                : Config.MinHordeSize + (int)(NextUnitDouble() * (Config.MaxHordeSize - Config.MinHordeSize + 1));
            count = Math.Clamp(count, Config.MinHordeSize, Config.MaxHordeSize);

            var members = new List<PlannedHordeMember>(count);
            for (int i = 0; i < count; i++)
            {
                double offAngle = NextUnitDouble() * Math.PI * 2.0;
                float offDist = 1.5f + (float)(NextUnitDouble() * 6.5);
                float mx = Math.Clamp(centerX + (float)Math.Cos(offAngle) * offDist, minBound, maxBound);
                float mz = Math.Clamp(centerZ + (float)Math.Sin(offAngle) * offDist, minBound, maxBound);
                EnemyArchetype arch = ZombieArchetypeSelector.SelectBaseArchetype(
                    Config.WalkerRatio,
                    Config.AllowedArchetypesMask,
                    ref _rngState);
                float yaw = (float)(NextUnitDouble() * 360.0);
                members.Add(new PlannedHordeMember(arch, new SimVector3(mx, playerPosition.Y, mz), yaw));
            }

            wave = new PlannedHordeWave(WavesSpawned, rally, members);
            return true;
        }

        private double RollNextInterval()
        {
            return Config.MinIntervalSeconds + NextUnitDouble() * (Config.MaxIntervalSeconds - Config.MinIntervalSeconds);
        }

        private double NextUnitDouble()
        {
            return DeterministicRng.NextUnitDouble(ref _rngState);
        }
    }
}
