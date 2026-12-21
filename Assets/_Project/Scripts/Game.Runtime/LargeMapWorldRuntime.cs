using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    [Serializable]
    public struct LargeMapSpawnPoint
    {
        public string SpawnId;
        public string DisplayName;
        public Vector3 Position;
        public float FacingDegrees;
    }

    [Serializable]
    public struct OutdoorLootCrateAnchor
    {
        public int AnchorId;
        public string Label;
        public int Archetype;
        public Vector3 Position;
        public float YawDegrees;
        public int SectorRiskTier;
    }

    [Serializable]
    public struct LooseWorldItemAnchor
    {
        public int AnchorId;
        public int ZoneKind;
        public Vector3 Position;
        public float YawDegrees;
        public string BuildingId;
        public int SectorRiskTier;
    }

    /// <summary>
    /// Host-authoritative runtime coordinator for 600–1000m sectors:
    /// - Distance-streams BuildingEnemySpawnZones via pure-C# PoiStreamingPlanner (8 GB VRAM & CPU budget)
    /// - Schedules deterministic random roaming Zombie hordes via pure-C# RandomHordeSpawnerState
    /// - Provides sector-specific raid duration and player spawn points populated by WorldCompilerEditor
    /// </summary>
    public sealed class LargeMapWorldRuntime : MonoBehaviour
    {
        [SerializeField] private string _sectorId = "sector_01_lindenstrasse";
        [SerializeField] private float _worldSizeMeters = 600f;
        [SerializeField] private int _sectorRaidDurationSeconds = 1500;
        [SerializeField] private float _poiActiveRadiusMeters = 140f;
        [SerializeField] private float _poiHysteresisMeters = 25f;

        [Header("Random Horde Spawner")]
        [SerializeField] private bool _hordeEnabled = true;
        [SerializeField] private float _hordeMinIntervalSeconds = 240f;
        [SerializeField] private float _hordeMaxIntervalSeconds = 420f;
        [SerializeField] private int _hordeMinSize = 4;
        [SerializeField] private int _hordeMaxSize = 7;
        [SerializeField] private float _hordeWalkerRatio = 0.70f;
        [SerializeField] private GameObject _walkerPrefab;
        [SerializeField] private GameObject _runnerPrefab;

        [Header("Sector Player Spawns")]
        [SerializeField] private List<LargeMapSpawnPoint> _playerSpawns = new List<LargeMapSpawnPoint>();

        [Header("Seeded World Loot Spawning")]
        [SerializeField] private bool _spawnOutdoorCrates;
        [SerializeField] private bool _disableOutdoorLooseScatter;
        [SerializeField] private List<OutdoorLootCrateAnchor> _outdoorCrateAnchors = new List<OutdoorLootCrateAnchor>();
        [SerializeField] private List<LooseWorldItemAnchor> _looseItemAnchors = new List<LooseWorldItemAnchor>();
        [SerializeField] private GameObject _supplyCratePrefab;
        [SerializeField] private GameObject _medCratePrefab;
        [SerializeField] private GameObject _techCratePrefab;

        private readonly struct LooseSpotKey : IEquatable<LooseSpotKey>
        {
            public readonly int XCm;
            public readonly int ZCm;
            public readonly int ZoneKind;

            public LooseSpotKey(int xCm, int zCm, int zoneKind)
            {
                XCm = xCm;
                ZCm = zCm;
                ZoneKind = zoneKind;
            }

            public bool Equals(LooseSpotKey other) => XCm == other.XCm && ZCm == other.ZCm && ZoneKind == other.ZoneKind;
            public override bool Equals(object obj) => obj is LooseSpotKey other && Equals(other);
            public override int GetHashCode() => unchecked(((XCm * 397) ^ ZCm) * 397 ^ ZoneKind);
        }

        private BuildingEnemySpawnZone[] _poiZones = Array.Empty<BuildingEnemySpawnZone>();
        private PoiStreamingPlanner _streamingPlanner;
        private RandomHordeSpawnerState _hordeSpawner;
        private readonly List<SimVector3> _playerPosBuffer = new List<SimVector3>(4);
        private readonly List<ZombieEnemyController> _hordeZombies = new List<ZombieEnemyController>();
        private readonly RaycastHit[] _lootGroundHits = new RaycastHit[12];
        private readonly RaycastHit[] _lootCeilingHits = new RaycastHit[16];
        private readonly Collider[] _lootOverlapHits = new Collider[24];
        private readonly List<WorldObb2D> _cachedPoiObstacleObbs = new List<WorldObb2D>(16);
        private readonly List<Vector2> _cachedExfilPositions = new List<Vector2>(8);
        private readonly Dictionary<LooseSpotKey, float> _resolvedLooseGroundY = new Dictionary<LooseSpotKey, float>(64);
        private int _raidSeed;
        private float _streamEvalCooldown;
        private Transform _worldLootContainer;
        private Material _secretSmokeMaterial;
        private const float StreamEvalIntervalSeconds = 0.5f;

        public string SectorId => _sectorId;
        public float WorldSizeMeters => _worldSizeMeters;
        public int SectorRaidDurationSeconds => _sectorRaidDurationSeconds;
        public float PoiActiveRadiusMeters => _poiActiveRadiusMeters;
        public int ActivePoiZoneCount { get; private set; }
        public int TotalPoiZoneCount => _poiZones.Length;
        public int SpawnedHordeWaves => _hordeSpawner != null ? _hordeSpawner.WavesSpawned : 0;
        public IReadOnlyList<LargeMapSpawnPoint> PlayerSpawns => _playerSpawns;
        public IReadOnlyList<OutdoorLootCrateAnchor> OutdoorCrateAnchors => _outdoorCrateAnchors;
        public IReadOnlyList<LooseWorldItemAnchor> LooseItemAnchors => _looseItemAnchors;
        public bool SpawnOutdoorCrates => _spawnOutdoorCrates;
        public bool OutdoorLooseScatterEnabled => !_disableOutdoorLooseScatter;
        public int ActiveWorldLootSeed { get; private set; }
        public IReadOnlyList<ZombieEnemyController> SpawnedHordeZombies => _hordeZombies;
        public GameObject WalkerPrefab => _walkerPrefab;
        public GameObject RunnerPrefab => _runnerPrefab;

        public bool IsAuthority
        {
            get
            {
                NetworkManager nm = NetworkManager.Singleton;
                return nm == null || !nm.IsListening || nm.IsServer;
            }
        }

        public bool TryPickSpawnPoint(int seed, out Vector3 position, out Quaternion rotation)
        {
            if (_playerSpawns == null || _playerSpawns.Count == 0)
            {
                position = Vector3.zero;
                rotation = Quaternion.identity;
                return false;
            }

            int idx = Math.Abs(seed) % _playerSpawns.Count;
            LargeMapSpawnPoint sp = _playerSpawns[idx];
            position = sp.Position;
            rotation = Quaternion.Euler(0f, sp.FacingDegrees, 0f);
            return true;
        }

        public void InitializeForNewRaid(Vector3 initialPlayerPos, int? explicitSeed = null)
        {
            if (!IsAuthority)
            {
                return;
            }

            if (explicitSeed.HasValue)
            {
                _raidSeed = explicitSeed.Value == 0 ? 1 : explicitSeed.Value;
            }
            else
            {
                int nextSeed = GenerateFreshRaidSeed();
                if (nextSeed == _raidSeed)
                {
                    nextSeed = unchecked(nextSeed ^ 0x5A5E1337);
                    if (nextSeed == 0)
                    {
                        nextSeed = 1;
                    }
                }

                _raidSeed = nextSeed;
            }
            ActiveWorldLootSeed = _raidSeed;
            ClearHordeZombies();

            _poiZones = FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Exclude);
            var specs = new List<PoiStreamingZoneSpec>(_poiZones.Length);
            for (int i = 0; i < _poiZones.Length; i++)
            {
                BuildingEnemySpawnZone z = _poiZones[i];
                z.ResetStreamingForNewRaid();
                Vector3 c = z.ZoneCenterWorld;
                specs.Add(new PoiStreamingZoneSpec(z.BuildingId, new SimVector3(c.x, c.y, c.z)));
            }

            _streamingPlanner = new PoiStreamingPlanner(specs, _poiActiveRadiusMeters, _poiHysteresisMeters);
            _hordeSpawner = new RandomHordeSpawnerState(
                new RandomHordeConfig(
                    _hordeEnabled,
                    _hordeMinIntervalSeconds,
                    _hordeMaxIntervalSeconds,
                    _hordeMinSize,
                    _hordeMaxSize,
                    _hordeWalkerRatio),
                _raidSeed ^ 0x484F5244);

            _streamEvalCooldown = 0f;
            EvaluateStreamingNow(initialPlayerPos);
        }

        public void TickHost(float deltaTime, Vector3 playerPosition, RaidGameCoordinator coordinator, IReadOnlyList<Vector3> allSquadPositions = null)
        {
            if (!IsAuthority || _streamingPlanner == null)
            {
                return;
            }

            _streamEvalCooldown -= deltaTime;
            if (_streamEvalCooldown <= 0f)
            {
                _streamEvalCooldown = StreamEvalIntervalSeconds;
                EvaluateStreamingNow(playerPosition, allSquadPositions);
            }

            if (_hordeSpawner != null &&
                _hordeSpawner.Tick(
                    deltaTime,
                    new SimVector3(playerPosition.x, playerPosition.y, playerPosition.z),
                    _worldSizeMeters,
                    out PlannedHordeWave wave))
            {
                SpawnHordeWave(wave, coordinator);
            }
        }

        public void EvaluateStreamingNow(Vector3 playerPosition, IReadOnlyList<Vector3> allSquadPositions = null)
        {
            if (_streamingPlanner == null)
            {
                return;
            }

            _playerPosBuffer.Clear();
            if (allSquadPositions != null && allSquadPositions.Count > 0)
            {
                for (int i = 0; i < allSquadPositions.Count; i++)
                {
                    Vector3 p = allSquadPositions[i];
                    _playerPosBuffer.Add(new SimVector3(p.x, p.y, p.z));
                }
            }
            else
            {
                _playerPosBuffer.Add(new SimVector3(playerPosition.x, playerPosition.y, playerPosition.z));
            }

            PoiStreamingUpdate update = _streamingPlanner.Evaluate(_playerPosBuffer);
            ActivePoiZoneCount = update.ActiveCount;

            for (int i = 0; i < update.ActivatedZoneIndices.Count; i++)
            {
                int idx = update.ActivatedZoneIndices[i];
                if (idx >= 0 && idx < _poiZones.Length && _poiZones[idx] != null)
                {
                    _poiZones[idx].SetStreamingActive(true, _raidSeed ^ (idx * 7919 + 17));
                }
            }

            for (int i = 0; i < update.DeactivatedZoneIndices.Count; i++)
            {
                int idx = update.DeactivatedZoneIndices[i];
                if (idx >= 0 && idx < _poiZones.Length && _poiZones[idx] != null)
                {
                    _poiZones[idx].SetStreamingActive(false);
                }
            }
        }

        public int SpawnSeededWorldLoot(RaidGameCoordinator coordinator, int? explicitSeed = null)
        {
            if (coordinator == null)
            {
                return 0;
            }

            int seed;
            if (explicitSeed.HasValue)
            {
                seed = explicitSeed.Value == 0 ? 1 : explicitSeed.Value;
            }
            else if (ActiveWorldLootSeed != 0)
            {
                seed = ActiveWorldLootSeed;
            }
            else if (_raidSeed != 0)
            {
                seed = _raidSeed;
            }
            else if (IsAuthority)
            {
                seed = GenerateFreshRaidSeed();
            }
            else
            {
                return 0;
            }
            ActiveWorldLootSeed = seed;

            ClearSeededWorldLoot(coordinator);
            _resolvedLooseGroundY.Clear();

            int crateAnchorCount = _spawnOutdoorCrates && _outdoorCrateAnchors != null ? _outdoorCrateAnchors.Count : 0;
            int looseAnchorCount = _looseItemAnchors != null ? _looseItemAnchors.Count : 0;
            if (crateAnchorCount == 0 && looseAnchorCount == 0)
            {
                return 0;
            }

            Physics.SyncTransforms();
            RefreshPoiObstacleCache();
            RefreshExfilPositionCache();

            var crateSpecs = new List<WorldLootCrateAnchorSpec>(crateAnchorCount);
            if (_spawnOutdoorCrates && _outdoorCrateAnchors != null)
            {
                for (int i = 0; i < crateAnchorCount; i++)
                {
                    OutdoorLootCrateAnchor a = _outdoorCrateAnchors[i];
                    var archetype = Enum.IsDefined(typeof(OutdoorCacheArchetype), a.Archetype)
                        ? (OutdoorCacheArchetype)a.Archetype
                        : OutdoorCacheArchetype.Roadside;
                    crateSpecs.Add(new WorldLootCrateAnchorSpec(
                        a.AnchorId,
                        a.Label ?? string.Empty,
                        archetype,
                        new SimVector3(a.Position.x, a.Position.y, a.Position.z),
                        a.YawDegrees,
                        Math.Max(1, a.SectorRiskTier)));
                }
            }

            var looseSpecs = new List<WorldLooseItemAnchorSpec>(looseAnchorCount);
            for (int i = 0; i < looseAnchorCount; i++)
            {
                LooseWorldItemAnchor a = _looseItemAnchors[i];
                var zoneKind = Enum.IsDefined(typeof(LooseItemZoneKind), a.ZoneKind)
                    ? (LooseItemZoneKind)a.ZoneKind
                    : LooseItemZoneKind.OutdoorRoadside;
                looseSpecs.Add(new WorldLooseItemAnchorSpec(
                    a.AnchorId,
                    zoneKind,
                    new SimVector3(a.Position.x, a.Position.y, a.Position.z),
                    a.YawDegrees,
                    a.BuildingId ?? string.Empty,
                    Math.Max(1, a.SectorRiskTier)));
            }

            var planConfig = new WorldLootPlanConfig
            {
                MinOutdoorCrates = _spawnOutdoorCrates ? 11 : 0,
                MaxOutdoorCrates = _spawnOutdoorCrates ? 14 : 0,
                MinSecretCaches = _spawnOutdoorCrates ? 2 : 0,
                MaxSecretCaches = _spawnOutdoorCrates ? 3 : 0,
                EnableOutdoorRandomScatter = !_disableOutdoorLooseScatter
            };

            WorldLootPlanResult plan = WorldLootSpawnPlanner.Plan(
                seed,
                _worldSizeMeters,
                crateSpecs,
                looseSpecs,
                planConfig,
                _cachedPoiObstacleObbs,
                IsLooseCandidateClearAndCacheGround);
            Transform lootRoot = GetOrCreateWorldLootContainer();
            ItemsAndLoadoutsConfig itemsCfg = coordinator.Session != null
                ? coordinator.Session.Config
                : ItemsAndLoadoutsConfig.Default();

            int spawnedCount = 0;
            if (_spawnOutdoorCrates)
            {
                for (int i = 0; i < plan.OutdoorCrates.Count; i++)
                {
                    PlannedWorldCrateSpawn planned = plan.OutdoorCrates[i];
                    GameObject prefab = ResolveCratePrefab(planned.CrateKind);
                    if (prefab == null)
                    {
                        continue;
                    }

                    Vector3 rawPos = new Vector3(planned.Position.X, planned.Position.Y, planned.Position.Z);
                    float groundY = ResolveSeededGroundHeight(rawPos, isCounterSurface: false, isOutdoor: true);
                    Vector3 groundedPos = new Vector3(rawPos.x, groundY, rawPos.z);

                    GameObject inst = Instantiate(prefab, groundedPos, Quaternion.Euler(0f, planned.YawDegrees, 0f), lootRoot);
                    inst.name = $"SeededCrate_{planned.SpawnSlotId}_{planned.Archetype}";

                    // Seat lowest enabled renderer vertex flush on ground (+5mm) regardless of prefab pivot offset.
                    if (TryComputeEnabledRendererBounds(inst, out Bounds crateBounds))
                    {
                        inst.transform.position += new Vector3(0f, (groundedPos.y + 0.005f) - crateBounds.min.y, 0f);
                    }

                    LootContainerInteractable lci = inst.GetComponent<LootContainerInteractable>();
                    if (lci == null)
                    {
                        lci = inst.AddComponent<LootContainerInteractable>();
                    }

                    string itemName = itemsCfg.GetDisplayName(planned.ItemId);
                    string labelPrefix = string.IsNullOrWhiteSpace(planned.Label)
                        ? (planned.IsSecretHighTier ? "Verstecktes Depot" : "Vorratskiste")
                        : planned.Label.Trim();
                    string label = string.Format(CultureInfo.InvariantCulture, "{0} ({1})", labelPrefix, itemName);

                    Renderer highlight = lci.HighlightRenderer != null ? lci.HighlightRenderer : FindFirstEnabledRenderer(inst);
                    lci.ConfigureSeededWorldLoot(
                        label,
                        planned.ItemId,
                        planned.Quantity,
                        planned.PreferSecure,
                        highlight,
                        destroyOnLoot: false,
                        worldLootSlotId: planned.SpawnSlotId);

                    if (planned.IsSecretHighTier)
                    {
                        AttachSecretCacheSmokeWisp(inst.transform);
                    }

                    coordinator.RegisterWorldSeedLootContainer(lci);
                    spawnedCount++;
                }
            }

            for (int i = 0; i < plan.LooseItems.Count; i++)
            {
                PlannedLooseItemSpawn planned = plan.LooseItems[i];
                Vector3 rawPos = new Vector3(planned.Position.X, planned.Position.Y, planned.Position.Z);
                LooseSpotKey key = MakeLooseSpotKey(rawPos.x, rawPos.z, planned.ZoneKind);
                float groundY;
                if (!_resolvedLooseGroundY.TryGetValue(key, out groundY))
                {
                    if (!TryValidateLooseItemSpot(rawPos, planned.ZoneKind, planConfig.LooseItemClearanceRadiusMeters, out groundY))
                    {
                        continue;
                    }
                }

                Vector3 groundedPos = new Vector3(rawPos.x, groundY, rawPos.z);

                LootContainerInteractable itemLci = coordinator.CreateSeededLooseWorldItemGameObject(
                    planned.SpawnSlotId,
                    planned.ItemId,
                    planned.Quantity,
                    planned.PreferSecure,
                    groundedPos,
                    planned.YawDegrees,
                    lootRoot);
                if (itemLci != null)
                {
                    spawnedCount++;
                }
            }

            return spawnedCount;
        }

        public bool TryValidateLooseItemSpot(
            Vector3 candidatePos,
            LooseItemZoneKind zoneKind,
            float clearanceRadius,
            out float groundedY)
        {
            groundedY = candidatePos.y;
            bool isCounter = zoneKind == LooseItemZoneKind.HouseCounter;
            bool isIndoor = zoneKind == LooseItemZoneKind.HouseFloor || isCounter;

            if (isCounter)
            {
                Vector3 origin = new Vector3(candidatePos.x, candidatePos.y + 0.45f, candidatePos.z);
                if (!TryFindHighestStaticHit(origin, 0.90f, out RaycastHit counterHit))
                {
                    return false;
                }

                if (Math.Abs(counterHit.point.y - candidatePos.y) > 0.14f ||
                    Vector3.Angle(Vector3.up, counterHit.normal) > 15f ||
                    counterHit.collider is TerrainCollider ||
                    IsValidIndoorFloorCollider(counterHit.collider))
                {
                    return false;
                }

                groundedY = counterHit.point.y;
                float counterProbeRadius = Mathf.Clamp(clearanceRadius, 0.12f, 0.18f);
                Vector3 counterProbeCenter = new Vector3(candidatePos.x, groundedY + counterProbeRadius + 0.05f, candidatePos.z);
                return !HasSolidStaticOverlap(
                    counterProbeCenter,
                    counterProbeRadius,
                    ignoreGroundMeshes: true,
                    ignoreIndoorFloors: true,
                    ignoreSurfaceCollider: counterHit.collider);
            }

            if (isIndoor)
            {
                Vector3 origin = new Vector3(candidatePos.x, candidatePos.y + 0.65f, candidatePos.z);
                if (!TryFindHighestStaticHit(origin, 1.15f, out RaycastHit floorHit))
                {
                    return false;
                }

                if (Math.Abs(floorHit.point.y - candidatePos.y) > 0.22f ||
                    Vector3.Angle(Vector3.up, floorHit.normal) > 18f ||
                    !IsValidIndoorFloorCollider(floorHit.collider))
                {
                    return false;
                }

                groundedY = floorHit.point.y;
                float floorProbeRadius = Mathf.Clamp(clearanceRadius, 0.20f, 0.28f);
                Vector3 floorProbeCenter = new Vector3(candidatePos.x, groundedY + floorProbeRadius + 0.06f, candidatePos.z);
                return !HasSolidStaticOverlap(
                    floorProbeCenter,
                    floorProbeRadius,
                    ignoreGroundMeshes: true,
                    ignoreIndoorFloors: true,
                    ignoreSurfaceCollider: floorHit.collider);
            }

            float edgePad = _worldSizeMeters >= 100f ? 18f : Mathf.Max(0f, _worldSizeMeters * 0.08f);
            if (_worldSizeMeters > (2f * edgePad + 1f))
            {
                if (candidatePos.x < edgePad || candidatePos.x > _worldSizeMeters - edgePad ||
                    candidatePos.z < edgePad || candidatePos.z > _worldSizeMeters - edgePad)
                {
                    return false;
                }
            }

            if (_playerSpawns != null)
            {
                for (int i = 0; i < _playerSpawns.Count; i++)
                {
                    Vector3 sp = _playerSpawns[i].Position;
                    float dx = candidatePos.x - sp.x;
                    float dz = candidatePos.z - sp.z;
                    if (dx * dx + dz * dz < 144f)
                    {
                        return false;
                    }
                }
            }

            for (int i = 0; i < _cachedExfilPositions.Count; i++)
            {
                Vector2 ex = _cachedExfilPositions[i];
                float dx = candidatePos.x - ex.x;
                float dz = candidatePos.z - ex.y;
                if (dx * dx + dz * dz < 100f)
                {
                    return false;
                }
            }

            float buildingMargin = Mathf.Max(0.55f, clearanceRadius + 0.25f);
            for (int i = 0; i < _cachedPoiObstacleObbs.Count; i++)
            {
                if (_cachedPoiObstacleObbs[i].DistanceToPoint(candidatePos.x, candidatePos.z) < buildingMargin)
                {
                    return false;
                }
            }

            Terrain activeTerrain = Terrain.activeTerrain;
            bool hasTerrain = false;
            float terrainY = candidatePos.y;
            if (activeTerrain != null && activeTerrain.terrainData != null)
            {
                Vector3 tPos = activeTerrain.transform.position;
                Vector3 tSize = activeTerrain.terrainData.size;
                if (candidatePos.x >= tPos.x && candidatePos.x <= tPos.x + tSize.x &&
                    candidatePos.z >= tPos.z && candidatePos.z <= tPos.z + tSize.z)
                {
                    terrainY = activeTerrain.SampleHeight(candidatePos) + tPos.y;
                    Vector3 terrainNormal = activeTerrain.terrainData.GetInterpolatedNormal(
                        (candidatePos.x - tPos.x) / tSize.x,
                        (candidatePos.z - tPos.z) / tSize.z);
                    if (Vector3.Angle(Vector3.up, terrainNormal) > 26f)
                    {
                        return false;
                    }

                    hasTerrain = true;
                }
            }

            // Sky-downward raycast rejects roofs, hollow building interiors, sheds, carports, containers, cars, and canopies.
            Vector3 skyOrigin = new Vector3(candidatePos.x, (hasTerrain ? terrainY : candidatePos.y) + 45f, candidatePos.z);
            if (TryFindHighestStaticHit(skyOrigin, 65f, out RaycastHit skyHit))
            {
                if (!IsValidOutdoorGroundCollider(skyHit.collider) ||
                    Vector3.Angle(Vector3.up, skyHit.normal) > 26f)
                {
                    return false;
                }

                if (hasTerrain && (skyHit.point.y < terrainY - 0.35f || skyHit.point.y > terrainY + 0.65f))
                {
                    return false;
                }

                groundedY = skyHit.point.y;
            }
            else if (hasTerrain)
            {
                groundedY = terrainY;
            }
            else
            {
                return false;
            }

            float outdoorProbeRadius = Mathf.Clamp(clearanceRadius, 0.32f, 0.48f);
            Vector3 outdoorProbeCenter = new Vector3(candidatePos.x, groundedY + outdoorProbeRadius + 0.06f, candidatePos.z);
            return !HasSolidStaticOverlap(
                outdoorProbeCenter,
                outdoorProbeRadius,
                ignoreGroundMeshes: true,
                ignoreIndoorFloors: false,
                ignoreSurfaceCollider: null);
        }

        private bool IsLooseCandidateClearAndCacheGround(SimVector3 candidate, LooseItemZoneKind zoneKind, float clearanceRadius)
        {
            Vector3 candPos = new Vector3(candidate.X, candidate.Y, candidate.Z);
            if (!TryValidateLooseItemSpot(candPos, zoneKind, clearanceRadius, out float groundedY))
            {
                return false;
            }

            _resolvedLooseGroundY[MakeLooseSpotKey(candPos.x, candPos.z, zoneKind)] = groundedY;
            return true;
        }

        private bool TryFindHighestStaticHit(Vector3 origin, float maxDistance, out RaycastHit highestHit)
        {
            highestHit = default;
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, _lootCeilingHits, maxDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float bestY = float.MinValue;
            bool found = false;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = _lootCeilingHits[i];
                if (h.collider == null || IsDynamicOrSeededLootCollider(h.collider))
                {
                    continue;
                }

                if (h.point.y > bestY)
                {
                    bestY = h.point.y;
                    highestHit = h;
                    found = true;
                }
            }

            return found;
        }

        private bool HasSolidStaticOverlap(
            Vector3 center,
            float radius,
            bool ignoreGroundMeshes,
            bool ignoreIndoorFloors,
            Collider ignoreSurfaceCollider)
        {
            int hitCount = Physics.OverlapSphereNonAlloc(center, radius, _lootOverlapHits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (hitCount >= _lootOverlapHits.Length)
            {
                return true;
            }

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _lootOverlapHits[i];
                if (col == null || col == ignoreSurfaceCollider || col is TerrainCollider)
                {
                    continue;
                }

                if (IsDynamicOrSeededLootCollider(col))
                {
                    continue;
                }

                if (ignoreGroundMeshes && IsValidOutdoorGroundCollider(col))
                {
                    continue;
                }

                if (ignoreIndoorFloors && IsValidIndoorFloorCollider(col))
                {
                    continue;
                }

                return true;
            }

            return false;
        }

        private bool IsDynamicOrSeededLootCollider(Collider col)
        {
            if (col == null)
            {
                return true;
            }

            if (_worldLootContainer != null && col.transform.IsChildOf(_worldLootContainer))
            {
                return true;
            }

            LootContainerInteractable lci = col.GetComponentInParent<LootContainerInteractable>();
            if (lci != null && (lci.WorldLootSlotId > 0 || lci.DestroyOnLoot))
            {
                return true;
            }

            return col.GetComponentInParent<CharacterController>() != null ||
                   col.GetComponentInParent<ZombieEnemyController>() != null ||
                   col.GetComponentInParent<RaiderEnemyController>() != null ||
                   col.GetComponentInParent<ThirdPersonCapsuleController>() != null;
        }

        private static bool IsValidOutdoorGroundCollider(Collider col)
        {
            if (col == null)
            {
                return false;
            }

            if (col is TerrainCollider)
            {
                return true;
            }

            string hn = col.gameObject.name;
            return hn.StartsWith("ParkingLot_Asphalt", StringComparison.Ordinal) ||
                   hn.StartsWith("Plazas_Cobble", StringComparison.Ordinal) ||
                   hn.StartsWith("Driveways_Pavers", StringComparison.Ordinal) ||
                   hn.StartsWith("Walkways_Pavers", StringComparison.Ordinal) ||
                   hn.IndexOf("Sidewalk", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   hn.IndexOf("Roads_Asphalt", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   hn.Equals("Ground", StringComparison.OrdinalIgnoreCase) ||
                   hn.StartsWith("Ground_", StringComparison.OrdinalIgnoreCase) ||
                   hn.EndsWith("_Ground", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsValidIndoorFloorCollider(Collider col)
        {
            if (col == null)
            {
                return false;
            }

            if (col.gameObject.name.StartsWith("Floor_", StringComparison.Ordinal))
            {
                return true;
            }

            Transform parent = col.transform.parent;
            return parent != null && parent.name.StartsWith("Floor_", StringComparison.Ordinal);
        }

        private void RefreshPoiObstacleCache()
        {
            _cachedPoiObstacleObbs.Clear();
            BuildingEnemySpawnZone[] zones = FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Exclude);
            for (int i = 0; i < zones.Length; i++)
            {
                BuildingEnemySpawnZone zone = zones[i];
                if (zone == null)
                {
                    continue;
                }

                Transform structRoot = zone.transform.Find("Structure");
                if (structRoot == null)
                {
                    structRoot = zone.transform;
                }

                Collider[] cols = structRoot.GetComponentsInChildren<Collider>(includeInactive: false);
                bool hasLocal = false;
                float minX = float.MaxValue;
                float maxX = float.MinValue;
                float minZ = float.MaxValue;
                float maxZ = float.MinValue;

                for (int ci = 0; ci < cols.Length; ci++)
                {
                    Collider col = cols[ci];
                    if (col == null || !col.enabled || col.isTrigger)
                    {
                        continue;
                    }

                    Bounds b = col.bounds;
                    for (int corner = 0; corner < 8; corner++)
                    {
                        Vector3 wc = new Vector3(
                            (corner & 1) == 0 ? b.min.x : b.max.x,
                            (corner & 2) == 0 ? b.min.y : b.max.y,
                            (corner & 4) == 0 ? b.min.z : b.max.z);
                        Vector3 lc = zone.transform.InverseTransformPoint(wc);
                        if (lc.x < minX) minX = lc.x;
                        if (lc.x > maxX) maxX = lc.x;
                        if (lc.z < minZ) minZ = lc.z;
                        if (lc.z > maxZ) maxZ = lc.z;
                        hasLocal = true;
                    }
                }

                if (!hasLocal)
                {
                    continue;
                }

                Vector3 localCenter = new Vector3((minX + maxX) * 0.5f, 0f, (minZ + maxZ) * 0.5f);
                Vector3 worldCenter = zone.transform.TransformPoint(localCenter);
                Vector3 lossy = zone.transform.lossyScale;
                float halfX = Mathf.Max(0.5f, (maxX - minX) * 0.5f * Mathf.Abs(lossy.x));
                float halfZ = Mathf.Max(0.5f, (maxZ - minZ) * 0.5f * Mathf.Abs(lossy.z));
                Vector3 axisX = zone.transform.right;
                _cachedPoiObstacleObbs.Add(new WorldObb2D(worldCenter.x, worldCenter.z, halfX, halfZ, axisX.x, axisX.z));
            }
        }

        private void RefreshExfilPositionCache()
        {
            _cachedExfilPositions.Clear();
            ExtractionZoneBehaviour[] exfils = FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Exclude);
            for (int i = 0; i < exfils.Length; i++)
            {
                if (exfils[i] != null)
                {
                    Vector3 p = exfils[i].transform.position;
                    _cachedExfilPositions.Add(new Vector2(p.x, p.z));
                }
            }
        }

        private static LooseSpotKey MakeLooseSpotKey(float x, float z, LooseItemZoneKind zoneKind)
        {
            return new LooseSpotKey(Mathf.RoundToInt(x * 100f), Mathf.RoundToInt(z * 100f), (int)zoneKind);
        }

        private static int GenerateFreshRaidSeed()
        {
            byte[] bytes = Guid.NewGuid().ToByteArray();
            int guidMix = BitConverter.ToInt32(bytes, 0) ^
                          BitConverter.ToInt32(bytes, 4) ^
                          BitConverter.ToInt32(bytes, 8) ^
                          BitConverter.ToInt32(bytes, 12);
            int seed = unchecked(guidMix ^ (Environment.TickCount * 397) ^ (int)(DateTime.UtcNow.Ticks & 0xFFFFFFFFL));
            return seed == 0 ? 1 : seed;
        }

        public void ClearSeededWorldLoot(RaidGameCoordinator coordinator = null)
        {
            Transform container = _worldLootContainer != null ? _worldLootContainer : transform.Find("DynamicWorldLoot");
            if (container != null)
            {
                for (int i = container.childCount - 1; i >= 0; i--)
                {
                    Destroy(container.GetChild(i).gameObject);
                }
            }

            coordinator?.ClearWorldSeedLootContainers();
        }

        private GameObject ResolveCratePrefab(string crateKind)
        {
            if (string.Equals(crateKind, "Med", StringComparison.OrdinalIgnoreCase) && _medCratePrefab != null)
            {
                return _medCratePrefab;
            }

            if (string.Equals(crateKind, "Tech", StringComparison.OrdinalIgnoreCase) && _techCratePrefab != null)
            {
                return _techCratePrefab;
            }

            if (_supplyCratePrefab != null) return _supplyCratePrefab;
            if (_medCratePrefab != null) return _medCratePrefab;
            return _techCratePrefab;
        }

        private float ResolveSeededGroundHeight(Vector3 anchorPos, bool isCounterSurface, bool isOutdoor)
        {
            Terrain activeTerrain = Terrain.activeTerrain;
            bool hasTerrain = false;
            float terrainY = anchorPos.y;
            if (isOutdoor && activeTerrain != null && activeTerrain.terrainData != null)
            {
                Vector3 tPos = activeTerrain.transform.position;
                Vector3 tSize = activeTerrain.terrainData.size;
                if (anchorPos.x >= tPos.x && anchorPos.x <= tPos.x + tSize.x &&
                    anchorPos.z >= tPos.z && anchorPos.z <= tPos.z + tSize.z)
                {
                    terrainY = activeTerrain.SampleHeight(anchorPos) + tPos.y;
                    hasTerrain = true;
                }
            }

            float rayUp = isCounterSurface ? 0.35f : 1.25f;
            float rayLen = isCounterSurface ? 0.85f : 3.25f;
            Vector3 origin = anchorPos + Vector3.up * rayUp;
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, _lootGroundHits, rayLen, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            float bestY = float.MinValue;
            bool foundHit = false;
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _lootGroundHits[i].collider;
                if (col == null) continue;
                float hy = _lootGroundHits[i].point.y;
                if (hasTerrain && hy < terrainY - 0.25f) continue;
                if (isCounterSurface && Math.Abs(hy - anchorPos.y) > 0.35f) continue;
                if (hy > bestY)
                {
                    bestY = hy;
                    foundHit = true;
                }
            }

            if (foundHit) return bestY;
            if (hasTerrain && Math.Abs(terrainY - anchorPos.y) < 3.0f) return terrainY;
            return anchorPos.y;
        }

        private void AttachSecretCacheSmokeWisp(Transform parent)
        {
            Material mat = GetOrCreateSecretSmokeMaterial();
            if (mat == null)
            {
                return;
            }

            // Subtle ambient amber/olive vertical wisp (0 lights) so observant players spot secret caches from ridges.
            var wispGo = new GameObject("SecretCacheSmokeWisp");
            wispGo.transform.SetParent(parent, false);
            wispGo.transform.localPosition = new Vector3(0f, 0.72f, 0f);
            wispGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            ParticleSystem ps = wispGo.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = true;
            main.loop = true;
            main.startLifetime = 3.2f;
            main.startSpeed = 0.55f;
            main.startSize = 0.26f;
            main.startColor = new Color(0.76f, 0.62f, 0.28f, 0.24f);
            main.gravityModifier = -0.04f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 14;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 2.2f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 8f;
            shape.radius = 0.14f;

            ParticleSystem.ColorOverLifetimeModule colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.78f, 0.62f, 0.26f), 0f),
                    new GradientColorKey(new Color(0.55f, 0.56f, 0.44f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.28f, 0.22f),
                    new GradientAlphaKey(0f, 1f)
                });
            colOverLife.color = grad;

            ParticleSystem.SizeOverLifetimeModule sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 2.4f));

            ParticleSystemRenderer psr = wispGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = mat;
                psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
        }

        private Material GetOrCreateSecretSmokeMaterial()
        {
            if (_secretSmokeMaterial != null)
            {
                return _secretSmokeMaterial;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) return null;

            _secretSmokeMaterial = new Material(shader);
            _secretSmokeMaterial.SetColor("_BaseColor", new Color(0.78f, 0.64f, 0.30f, 0.32f));
            if (_secretSmokeMaterial.HasProperty("_Surface"))
            {
                _secretSmokeMaterial.SetFloat("_Surface", 1f);
                _secretSmokeMaterial.renderQueue = 3000;
                _secretSmokeMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _secretSmokeMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _secretSmokeMaterial.SetInt("_ZWrite", 0);
                _secretSmokeMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            return _secretSmokeMaterial;
        }

        private static bool TryComputeEnabledRendererBounds(GameObject root, out Bounds combined)
        {
            combined = default;
            if (root == null) return false;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(includeInactive: false);
            bool any = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null || !renderers[i].enabled || renderers[i] is ParticleSystemRenderer) continue;
                if (!any)
                {
                    combined = renderers[i].bounds;
                    any = true;
                }
                else
                {
                    combined.Encapsulate(renderers[i].bounds);
                }
            }

            return any;
        }

        private static Renderer FindFirstEnabledRenderer(GameObject root)
        {
            if (root == null) return null;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(includeInactive: false);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null && renderers[i].enabled && !(renderers[i] is ParticleSystemRenderer))
                {
                    return renderers[i];
                }
            }

            return null;
        }

        private Transform GetOrCreateWorldLootContainer()
        {
            if (_worldLootContainer != null)
            {
                return _worldLootContainer;
            }

            Transform existing = transform.Find("DynamicWorldLoot");
            if (existing != null)
            {
                _worldLootContainer = existing;
                return _worldLootContainer;
            }

            var go = new GameObject("DynamicWorldLoot");
            go.transform.SetParent(transform, false);
            _worldLootContainer = go.transform;
            return _worldLootContainer;
        }

        private void OnDestroy()
        {
            if (_secretSmokeMaterial != null)
            {
                Destroy(_secretSmokeMaterial);
                _secretSmokeMaterial = null;
            }
        }

        public int SpawnHordeWaveImmediate(PlannedHordeWave wave, RaidGameCoordinator coordinator)
        {
            return SpawnHordeWave(wave, coordinator);
        }

        private int SpawnHordeWave(PlannedHordeWave wave, RaidGameCoordinator coordinator)
        {
            if (wave == null || wave.Members.Count == 0)
            {
                return 0;
            }

            Transform container = GetOrCreateHordeContainer();
            int spawnedCount = 0;
            for (int i = 0; i < wave.Members.Count; i++)
            {
                PlannedHordeMember member = wave.Members[i];
                GameObject prefab = member.Archetype == EnemyArchetype.Runner ? _runnerPrefab : _walkerPrefab;
                if (prefab == null)
                {
                    continue;
                }

                float groundY = member.SpawnPosition.Y;
                Terrain activeTerrain = Terrain.activeTerrain;
                if (activeTerrain != null)
                {
                    groundY = activeTerrain.SampleHeight(new Vector3(member.SpawnPosition.X, 0f, member.SpawnPosition.Z))
                              + activeTerrain.transform.position.y;
                }
                Vector3 rawPos = new Vector3(member.SpawnPosition.X, groundY + 0.5f, member.SpawnPosition.Z);
                if (activeTerrain == null && Physics.Raycast(rawPos + Vector3.up * 20f, Vector3.down, out RaycastHit groundHit, 60f))
                {
                    rawPos = groundHit.point;
                }

                if (NavMesh.SamplePosition(rawPos, out NavMeshHit navHit, 12f, NavMesh.AllAreas))
                {
                    rawPos = navHit.position;
                }

                GameObject inst = Instantiate(prefab, rawPos, Quaternion.Euler(0f, member.YawDegrees, 0f), container);
                inst.name = $"HordeW{wave.WaveIndex}_{member.Archetype}_{i + 1:00}";
                ZombieEnemyController ctrl = inst.GetComponent<ZombieEnemyController>();
                if (ctrl != null)
                {
                    ctrl.ConfigureDynamicEnemyId(9000 + wave.WaveIndex * 100 + i + 1);
                    _hordeZombies.Add(ctrl);
                    coordinator?.RegisterDynamicZombie(ctrl);
                    spawnedCount++;
                }
            }

            if (spawnedCount > 0 && coordinator != null)
            {
                coordinator.ShowToast("Unruhe in der Umgebung — eine Gruppe Infizierter streift durch den Sektor!", 3.2f);
            }

            return spawnedCount;
        }

        private Transform _hordeContainer;

        private void ClearHordeZombies()
        {
            RaidGameCoordinator coord = FindAnyObjectByType<RaidGameCoordinator>();
            for (int i = 0; i < _hordeZombies.Count; i++)
            {
                if (_hordeZombies[i] != null)
                {
                    coord?.UnregisterDynamicZombie(_hordeZombies[i]);
                    Destroy(_hordeZombies[i].gameObject);
                }
            }

            _hordeZombies.Clear();
            Transform container = _hordeContainer != null ? _hordeContainer : transform.Find("DynamicHordes");
            if (container != null)
            {
                for (int i = container.childCount - 1; i >= 0; i--)
                {
                    Destroy(container.GetChild(i).gameObject);
                }
            }
        }

        private Transform GetOrCreateHordeContainer()
        {
            if (_hordeContainer != null)
            {
                return _hordeContainer;
            }

            Transform existing = transform.Find("DynamicHordes");
            if (existing != null)
            {
                _hordeContainer = existing;
                return _hordeContainer;
            }

            var go = new GameObject("DynamicHordes");
            go.transform.SetParent(transform, false);
            _hordeContainer = go.transform;
            return _hordeContainer;
        }
    }
}
