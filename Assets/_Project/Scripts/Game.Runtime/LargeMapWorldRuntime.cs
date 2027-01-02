using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    public readonly struct FixedPoiWorldAnchor
    {
        public string PoiId { get; }
        public string BuildingId { get; }
        public string DisplayNameDe { get; }
        public Vector3 WorldPosition { get; }
        public float TriggerRadiusMeters { get; }

        public FixedPoiWorldAnchor(
            string poiId,
            string buildingId,
            string displayNameDe,
            Vector3 worldPosition,
            float triggerRadiusMeters)
        {
            PoiId = poiId ?? string.Empty;
            BuildingId = buildingId ?? string.Empty;
            DisplayNameDe = displayNameDe ?? string.Empty;
            WorldPosition = worldPosition;
            TriggerRadiusMeters = Mathf.Max(14f, triggerRadiusMeters);
        }
    }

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
        public int BuildingClass;
    }

    [Serializable]
    public struct MapLootCandidateSlot
    {
        public int SlotId;
        public string BuildingId;
        public int BuildingClass;          // (int)LootBuildingClass
        public int RoomType;               // (int)LootRoomType
        public Vector3 WorldPosition;
        public float YawDegrees;
        public float MaxFootprintWidth;
        public float MaxFootprintDepth;
        public uint AllowedVisualKindsMask; // 0 = auto from LootSystemConfig
        public bool IsOutdoorCurated;
        public bool AllowPrivateSafe;
        public string DisplayContextLabel;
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

        [Header("Living World Director (Phase 1)")]
        [SerializeField] private TextAsset _livingWorldConfigJson;

        [Header("Random Horde Spawner")]
        [SerializeField] private bool _hordeEnabled = true;
        [SerializeField] private float _hordeMinIntervalSeconds = 240f;
        [SerializeField] private float _hordeMaxIntervalSeconds = 420f;
        [SerializeField] private int _hordeMinSize = 4;
        [SerializeField] private int _hordeMaxSize = 7;
        [SerializeField] private float _hordeWalkerRatio = 0.70f;
        [SerializeField] private GameObject _walkerPrefab;
        [SerializeField] private GameObject _walkerMaleAPrefab;
        [SerializeField] private GameObject _walkerFemaleAPrefab;
        [SerializeField] private GameObject _walkerMaleBPrefab;
        [SerializeField] private GameObject _runnerPrefab;
        [SerializeField] private GameObject _runnerMalePrefab;
        [SerializeField] private GameObject _runnerFemalePrefab;
        [SerializeField] private GameObject _howlerPrefab;
        [SerializeField] private GameObject _riotPrefab;
        [SerializeField] private GameObject _crawlerPrefab;
        [SerializeField] private GameObject _bruiserPrefab;

        [Header("Sector Player Spawns")]
        [SerializeField] private List<LargeMapSpawnPoint> _playerSpawns = new List<LargeMapSpawnPoint>();

        [Header("Seeded World Loot Spawning")]
        [SerializeField] private bool _spawnOutdoorCrates;
        [SerializeField] private bool _disableOutdoorLooseScatter;
        [SerializeField] private List<OutdoorLootCrateAnchor> _outdoorCrateAnchors = new List<OutdoorLootCrateAnchor>();
        [SerializeField] private List<LooseWorldItemAnchor> _looseItemAnchors = new List<LooseWorldItemAnchor>();
        [SerializeField] private List<MapLootCandidateSlot> _lootCandidateSlots = new List<MapLootCandidateSlot>();
        [SerializeField] private GameObject[] _lootContainerPrefabs = new GameObject[25];
        [SerializeField] private TextAsset _lootSystemConfigJson;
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

        private sealed class ExfilGuardGroupState
        {
            public string ExfilId;
            public ExtractionZoneBehaviour Zone;
            public Vector3 Center;
            public bool IsLoud;
            public bool IsMaterialized;
            public bool IsDematerializing;
            public int EnemyIdBase;
            public List<LivingWorldSpawnSpec> PlannedSpecs;
            public bool[] AliveFlags;
            public readonly List<ZombieEnemyController> ActiveZombies = new List<ZombieEnemyController>(20);
            public readonly List<int> ActiveSlots = new List<int>(20);
        }

        private BuildingEnemySpawnZone[] _poiZones = Array.Empty<BuildingEnemySpawnZone>();
        private readonly List<FixedPoiWorldAnchor> _fixedPoiAnchors = new List<FixedPoiWorldAnchor>(24);
        private readonly Dictionary<string, int> _fixedPoiAnchorIndexById = new Dictionary<string, int>(24, StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _fixedPoiSeenIdsScratch = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private PoiStreamingPlanner _streamingPlanner;
        private RandomHordeSpawnerState _hordeSpawner;
        private LivingWorldConfig _livingWorldConfig;
        private WanderingHordeDirector _wanderingHordeDirector;
        private const int VariantPoolCount = 9;
        private readonly Stack<ZombieEnemyController>[] _variantPools =
        {
            new Stack<ZombieEnemyController>(24), // Walker_MaleA (0)
            new Stack<ZombieEnemyController>(24), // Walker_FemaleA (1)
            new Stack<ZombieEnemyController>(24), // Walker_MaleB (2)
            new Stack<ZombieEnemyController>(16), // Runner_Male (3)
            new Stack<ZombieEnemyController>(16), // Runner_Female (4)
            new Stack<ZombieEnemyController>(16), // Howler (5)
            new Stack<ZombieEnemyController>(16), // Riot (6)
            new Stack<ZombieEnemyController>(16), // Crawler (7)
            new Stack<ZombieEnemyController>(16), // Bruiser (8)
        };
        private readonly GameObject[] _resourcesFallbackPrefabs = new GameObject[VariantPoolCount];
        private readonly bool[] _resourcesFallbackAttempted = new bool[VariantPoolCount];
        private readonly GameObject[] _baseResourcesFallbackPrefabs = new GameObject[2];
        private readonly bool[] _baseResourcesFallbackAttempted = new bool[2];
        private readonly GameObject[] _lootContainerResourcesCache = new GameObject[25];
        private readonly bool[] _lootContainerResourcesAttempted = new bool[25];
        private readonly List<ZombieEnemyController> _activeOutdoorRoamers = new List<ZombieEnemyController>(48);
        private readonly List<ZombieEnemyController> _activeWanderingHordeZombies = new List<ZombieEnemyController>(64);
        private readonly List<ZombieEnemyController> _activeExfilGuardZombies = new List<ZombieEnemyController>(48);
        private readonly List<ZombieEnemyController> _activeSurgeZombies = new List<ZombieEnemyController>(32);
        private readonly List<OutdoorRoamerSnapshot> _outdoorSnapshotBuffer = new List<OutdoorRoamerSnapshot>(48);
        private readonly List<ZombieEnemyController> _recycleTempBuffer = new List<ZombieEnemyController>(32);
        private readonly List<int> _recycleIdsBuffer = new List<int>(32);
        private readonly HashSet<int> _deferredPoiDeactivations = new HashSet<int>();
        private readonly List<int> _deferredPoiScratch = new List<int>(24);
        private readonly List<ExfilGuardGroupState> _exfilGroups = new List<ExfilGuardGroupState>(8);
        private readonly List<BuildingEnemySpawnZone> _zoneDiscoveryBuffer = new List<BuildingEnemySpawnZone>(80);
        private readonly HashSet<BuildingEnemySpawnZone> _runtimeResidentialZones = new HashSet<BuildingEnemySpawnZone>();
        private readonly Dictionary<Transform, BuildingEnemySpawnZone> _runtimeResidentialZonesByBuilding = new Dictionary<Transform, BuildingEnemySpawnZone>(64);
        private readonly List<Transform> _staleResidentialKeysBuffer = new List<Transform>(64);
        private readonly List<Collider> _floorScanBuffer = new List<Collider>(32);
        private readonly List<Vector3> _residentialPtBuffer = new List<Vector3>(16);
        private readonly List<Vector3> _cachedRaiderPosBuffer = new List<Vector3>(16);
        private readonly List<SimVector3> _playerPosBuffer = new List<SimVector3>(4);
        private readonly List<SimVector3> _playerForwardBuffer = new List<SimVector3>(4);
        private readonly List<Vector3> _playerPosUnityBuffer = new List<Vector3>(4);
        private readonly List<Vector3> _playerForwardUnityBuffer = new List<Vector3>(4);
        private int _hordeSpawnTargetIndex;
        private Camera _cachedMainCamera;
        private readonly List<ZombieEnemyController> _hordeZombies = new List<ZombieEnemyController>();
        private readonly RaycastHit[] _lootGroundHits = new RaycastHit[12];
        private readonly RaycastHit[] _lootCeilingHits = new RaycastHit[16];
        private readonly Collider[] _lootOverlapHits = new Collider[24];
        private readonly Collider[] _clearanceOverlapHits = new Collider[16];
        private readonly RaycastHit[] _clearanceRayHits = new RaycastHit[16];
        private NavMeshPath _spawnReachabilityPath;
        private readonly List<WorldObb2D> _cachedPoiObstacleObbs = new List<WorldObb2D>(16);
        private readonly List<Vector2> _cachedExfilPositions = new List<Vector2>(8);
        private readonly Dictionary<LooseSpotKey, float> _resolvedLooseGroundY = new Dictionary<LooseSpotKey, float>(64);
        private int _raidSeed;
        private float _streamEvalCooldown;
        private float _outdoorEvalCooldown;
        private float _hordeTickAccumulator;
        private float _hordeRallySyncCooldown;
        private int _outdoorEvalCounter;
        private int _nextOutdoorEnemyId = 20000;
        private int _nextSurgeEnemyId = 35000;
        private Transform _worldLootContainer;
        private Transform _livingWorldPoolContainer;
        private Transform _inactiveSpawnStaging;
        private RaidGameCoordinator _cachedCoordinator;
        private RaidAuthorityNetworkState _cachedNetAuth;
        private RaiderOutpostRuntime _outpostRuntime;
        private Material _secretSmokeMaterial;
        private bool _lastAppliedIsNight;
        private float _raiderLightBudgetCooldown;
        private readonly List<RaiderLightCandidate> _raiderLightCandidates = new List<RaiderLightCandidate>(24);
        private readonly HashSet<RaiderEnemyController> _raiderLightSeenScratch = new HashSet<RaiderEnemyController>();

        private struct RaiderLightCandidate
        {
            public RaiderEnemyController Raider;
            public float DistanceSq;
        }

        private const float LootWallClearanceHeightOffset = 0.35f;
        private const float LootWallClearanceRadiusMeters = 0.32f;
        private readonly float[] _lootNudgeRadii = { 0.45f, 0.75f };
        private readonly float[] _lootNudgeDirX = { 1f, 0.70710678f, 0f, -0.70710678f, -1f, -0.70710678f, 0f, 0.70710678f };
        private readonly float[] _lootNudgeDirZ = { 0f, 0.70710678f, 1f, 0.70710678f, 0f, -0.70710678f, -1f, -0.70710678f };
        private const float StreamEvalIntervalSeconds = 0.5f;
        private const float RaiderLightBudgetIntervalSeconds = 0.25f;
        private const float WanderingHordeTickIntervalSeconds = 0.25f;
        private const float HordeRallySyncIntervalSeconds = 1.0f;
        private const float ExfilActivateRadiusMeters = 145f;
        private const float ExfilDeactivateRadiusMeters = 170f;
        private const float DeadCorpseRecycleSeconds = 15f;
        private const float DeadCorpseFarRecycleDistanceMeters = 75f;
        private const float MinRaiderSpawnClearanceMeters = 28f;
        private const float ZombieSpawnClearanceSearchRadiusMeters = 5f;
        private const int InitialOutdoorRingPasses = 3;
        private const int RuntimeResidentialEnemyIdBase = 15000;
        private const int WanderingHordeEnemyIdBase = 25000;
        private const int ExfilGuardEnemyIdBase = 30000;
        private const int OutdoorRoamerEnemyIdBase = 20000;
        private const int LoudSurgeEnemyIdBase = 35000;

        public string SectorId => _sectorId;
        public float WorldSizeMeters => _worldSizeMeters;
        public int SectorRaidDurationSeconds => _sectorRaidDurationSeconds;
        public float PoiActiveRadiusMeters => _poiActiveRadiusMeters;
        public int ActivePoiZoneCount { get; private set; }
        public int TotalPoiZoneCount => _poiZones.Length;
        public IReadOnlyList<FixedPoiWorldAnchor> FixedPoiAnchors => _fixedPoiAnchors;
        public int DiscoveredResidentialZoneCount { get; private set; }
        public int OccupiedResidentialZoneCount { get; private set; }
        public int SpawnedHordeWaves => _hordeSpawner != null ? _hordeSpawner.WavesSpawned : 0;
        public int SpawnedExfilSurgeWaves { get; private set; }
        public LivingWorldConfig ActiveLivingWorldConfig => EnsureLivingWorldConfig();
        public int ActiveOutdoorRoamerCount => CountLivingActive(_activeOutdoorRoamers);
        public int ActiveWanderingHordeZombieCount => CountLivingActive(_activeWanderingHordeZombies);
        public int ActiveExfilGuardCount => CountLivingActive(_activeExfilGuardZombies);
        public RaiderOutpostRuntime OutpostRuntime => EnsureOutpostRuntime();
        public bool IsCurrentRaidNight { get; private set; }
        public int ActiveRaiderSpotLightCount { get; private set; }
        public IReadOnlyList<LargeMapSpawnPoint> PlayerSpawns => _playerSpawns;
        public IReadOnlyList<OutdoorLootCrateAnchor> OutdoorCrateAnchors => _outdoorCrateAnchors;
        public IReadOnlyList<LooseWorldItemAnchor> LooseItemAnchors => _looseItemAnchors;
        public IReadOnlyList<MapLootCandidateSlot> CandidateLootSlots => _lootCandidateSlots;
        public int ActiveSearchableContainerCount { get; private set; }
        public bool SpawnOutdoorCrates => _spawnOutdoorCrates;
        public bool OutdoorLooseScatterEnabled => !_disableOutdoorLooseScatter;
        public int ActiveWorldLootSeed { get; private set; }
        public bool? ActiveWorldLootIsNight { get; private set; }
        public IReadOnlyList<ZombieEnemyController> SpawnedHordeZombies => _hordeZombies;
        public GameObject WalkerPrefab => _walkerPrefab;
        public GameObject WalkerMaleAPrefab => _walkerMaleAPrefab;
        public GameObject WalkerFemaleAPrefab => _walkerFemaleAPrefab;
        public GameObject WalkerMaleBPrefab => _walkerMaleBPrefab;
        public GameObject RunnerPrefab => _runnerPrefab;
        public GameObject RunnerMalePrefab => _runnerMalePrefab;
        public GameObject RunnerFemalePrefab => _runnerFemalePrefab;
        public GameObject HowlerPrefab => _howlerPrefab;
        public GameObject RiotPrefab => _riotPrefab;
        public GameObject CrawlerPrefab => _crawlerPrefab;
        public GameObject BruiserPrefab => _bruiserPrefab;

        internal static int GetVariantPoolIndex(EnemyArchetype archetype, int variantIndex)
        {
            switch (archetype)
            {
                case EnemyArchetype.Walker:
                {
                    int v = variantIndex < 0 ? 0 : (variantIndex > 2 ? 2 : variantIndex);
                    return v;
                }
                case EnemyArchetype.Runner:
                {
                    int v = variantIndex < 0 ? 0 : (variantIndex > 1 ? 1 : variantIndex);
                    return 3 + v;
                }
                case EnemyArchetype.Howler: return 5;
                case EnemyArchetype.Riot: return 6;
                case EnemyArchetype.Crawler: return 7;
                case EnemyArchetype.Bruiser: return 8;
                default: return 0;
            }
        }

        public GameObject ResolvePrefabForArchetype(EnemyArchetype archetype, int variantIndex = 0)
        {
            GameObject exact = GetSerializedPrefab(archetype, variantIndex);
            if (exact != null)
            {
                return exact;
            }

            GameObject loaded = LoadResourcesPrefabCached(archetype, variantIndex);
            if (loaded != null)
            {
                return loaded;
            }

            if (archetype == EnemyArchetype.Runner)
            {
                if (_runnerPrefab != null) return _runnerPrefab;
                GameObject runnerRes = LoadBaseResourcesPrefabCached(EnemyArchetype.Runner);
                if (runnerRes != null) return runnerRes;
            }
            else if (archetype == EnemyArchetype.Walker)
            {
                if (_walkerPrefab != null) return _walkerPrefab;
                GameObject walkerBaseRes = LoadBaseResourcesPrefabCached(EnemyArchetype.Walker);
                if (walkerBaseRes != null) return walkerBaseRes;
            }

            if (_walkerPrefab != null) return _walkerPrefab;
            if (_runnerPrefab != null) return _runnerPrefab;
            GameObject walkerRes = LoadBaseResourcesPrefabCached(EnemyArchetype.Walker);
            if (walkerRes != null) return walkerRes;
            return LoadBaseResourcesPrefabCached(EnemyArchetype.Runner);
        }

        private bool HasAnyZombiePrefab()
        {
            return ResolvePrefabForArchetype(EnemyArchetype.Walker) != null ||
                   ResolvePrefabForArchetype(EnemyArchetype.Runner) != null;
        }

        private GameObject GetSerializedPrefab(EnemyArchetype archetype, int variantIndex)
        {
            switch (archetype)
            {
                case EnemyArchetype.Walker:
                {
                    int v = Math.Clamp(variantIndex, 0, ZombieVisualVariantPlanner.GetVariantCount(EnemyArchetype.Walker) - 1);
                    if (v == 1) return _walkerFemaleAPrefab;
                    if (v == 2) return _walkerMaleBPrefab;
                    return _walkerMaleAPrefab;
                }
                case EnemyArchetype.Runner:
                {
                    int v = Math.Clamp(variantIndex, 0, ZombieVisualVariantPlanner.GetVariantCount(EnemyArchetype.Runner) - 1);
                    return v == 1 ? _runnerFemalePrefab : _runnerMalePrefab;
                }
                case EnemyArchetype.Howler: return _howlerPrefab;
                case EnemyArchetype.Riot: return _riotPrefab;
                case EnemyArchetype.Crawler: return _crawlerPrefab;
                case EnemyArchetype.Bruiser: return _bruiserPrefab;
                default: return _walkerMaleAPrefab;
            }
        }

        private GameObject LoadResourcesPrefabCached(EnemyArchetype archetype, int variantIndex)
        {
            int idx = GetVariantPoolIndex(archetype, variantIndex);
            if (!_resourcesFallbackAttempted[idx])
            {
                _resourcesFallbackAttempted[idx] = true;
                string resourcePath = "Enemies/" + ZombieVisualVariantPlanner.GetPrefabBaseName(archetype, variantIndex);
                _resourcesFallbackPrefabs[idx] = Resources.Load<GameObject>(resourcePath);
            }

            return _resourcesFallbackPrefabs[idx];
        }

        private GameObject LoadBaseResourcesPrefabCached(EnemyArchetype archetype)
        {
            int idx = archetype == EnemyArchetype.Runner ? 1 : 0;
            if (!_baseResourcesFallbackAttempted[idx])
            {
                _baseResourcesFallbackAttempted[idx] = true;
                string resourcePath = idx == 1 ? "Enemies/Zombie_Runner" : "Enemies/Zombie_Walker";
                _baseResourcesFallbackPrefabs[idx] = Resources.Load<GameObject>(resourcePath);
            }

            return _baseResourcesFallbackPrefabs[idx];
        }

        private Stack<ZombieEnemyController> GetVariantPool(EnemyArchetype archetype, int variantIndex)
        {
            return _variantPools[GetVariantPoolIndex(archetype, variantIndex)];
        }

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

        public void ClearLivingWorldEntitiesForReset(RaidGameCoordinator coordinator = null)
        {
            if (coordinator != null)
            {
                _cachedCoordinator = coordinator;
            }

            ClearHordeZombies();
            if (_outpostRuntime != null)
            {
                _outpostRuntime.ClearAll(coordOrFallback(coordinator));
            }
            ActiveRaiderSpotLightCount = 0;

            BuildingEnemySpawnZone[] existingZones = FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Exclude);
            for (int i = 0; i < existingZones.Length; i++)
            {
                if (existingZones[i] != null)
                {
                    existingZones[i].ResetStreamingForNewRaid();
                }
            }
        }

        private RaidGameCoordinator coordOrFallback(RaidGameCoordinator coordinator)
        {
            return coordinator != null ? coordinator : ResolveCoordinator();
        }

        private RaiderOutpostRuntime EnsureOutpostRuntime()
        {
            if (_outpostRuntime == null)
            {
                _outpostRuntime = GetComponent<RaiderOutpostRuntime>();
                if (_outpostRuntime == null)
                {
                    _outpostRuntime = gameObject.AddComponent<RaiderOutpostRuntime>();
                }
            }

            return _outpostRuntime;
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
            SpawnedExfilSurgeWaves = 0;
            _outdoorEvalCounter = 0;
            _nextOutdoorEnemyId = OutdoorRoamerEnemyIdBase;
            _nextSurgeEnemyId = LoudSurgeEnemyIdBase;
            _hordeTickAccumulator = 0f;
            _hordeRallySyncCooldown = HordeRallySyncIntervalSeconds;
            _livingWorldConfig = LoadLivingWorldConfig();

            ClearHordeZombies();
            _deferredPoiDeactivations.Clear();
            RaidGameCoordinator coord = ResolveCoordinator();
            bool isNight = coord != null && coord.Atmosphere != null && coord.Atmosphere.IsNight;
            IsCurrentRaidNight = isNight;
            _lastAppliedIsNight = isNight;
            _raiderLightBudgetCooldown = 0f;

            RaiderOutpostRuntime outpost = EnsureOutpostRuntime();
            outpost.ClearAll(coord);
            Physics.SyncTransforms();

            if (_livingWorldConfig.Enabled && _livingWorldConfig.RaiderOutpostEnabled)
            {
                outpost.PlanHostOutpost(_sectorId, _raidSeed, isNight, _worldSizeMeters, _playerSpawns, _livingWorldConfig);
            }

            DiscoverAndConfigureBuildingZones();
            RefreshPoiObstacleCache();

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
                    _hordeWalkerRatio,
                    allowedArchetypesMask: _livingWorldConfig.AllowedArchetypesMask),
                _raidSeed ^ 0x484F5244);

            InitializeExfilGuardGroups();

            _streamEvalCooldown = 0f;
            _outdoorEvalCooldown = _livingWorldConfig.OutdoorEvalIntervalSeconds;
            EvaluateStreamingNow(initialPlayerPos);

            if (_livingWorldConfig.Enabled)
            {
                _wanderingHordeDirector = new WanderingHordeDirector(
                    _livingWorldConfig,
                    _worldSizeMeters,
                    _raidSeed ^ 0x57485244,
                    baseElevationY: 0f,
                    isNight: isNight);
                FillPlayerPosBuffer(initialPlayerPos, null, coord);

                outpost.MaterializeHostOutpostAndRoamingSquads(
                    coord,
                    _sectorId,
                    _raidSeed,
                    isNight,
                    _worldSizeMeters,
                    _playerSpawns,
                    _livingWorldConfig);

                // Issue #124: Guarantee no legacy scene-baked RaiderPatrol_* raiders remain active alongside the outpost.
                DeactivateLegacyNonOutpostPatrolRaiders(coord);

                RefreshRaiderPositionsBuffer(coord);
                EvaluateExfilStreaming(coord);
                TickWanderingHordes(0f, coord);

                for (int pass = 0; pass < InitialOutdoorRingPasses; pass++)
                {
                    EvaluateOutdoorRoamerRing(coord);
                }

                ApplyLivingWorldRoamingToRaiders(FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Exclude));
                UpdateRaiderSpotLightBudget(coord);
            }
            else
            {
                _wanderingHordeDirector = null;
                ActiveRaiderSpotLightCount = 0;
            }
        }

        public void TickHost(float deltaTime, Vector3 playerPosition, RaidGameCoordinator coordinator, IReadOnlyList<Vector3> allSquadPositions = null)
        {
            if (!IsAuthority || _streamingPlanner == null)
            {
                return;
            }

            if (coordinator != null)
            {
                _cachedCoordinator = coordinator;
            }

            FillPlayerPosBuffer(playerPosition, allSquadPositions, coordinator);

            bool liveIsNight = coordinator != null && coordinator.Atmosphere != null && coordinator.Atmosphere.IsNight;
            if (liveIsNight != _lastAppliedIsNight)
            {
                _lastAppliedIsNight = liveIsNight;
                IsCurrentRaidNight = liveIsNight;
                PropagateNightStateToZones(liveIsNight);
                _raiderLightBudgetCooldown = 0f;
            }

            _raiderLightBudgetCooldown -= deltaTime;
            if (_raiderLightBudgetCooldown <= 0f)
            {
                _raiderLightBudgetCooldown = RaiderLightBudgetIntervalSeconds;
                UpdateRaiderSpotLightBudget(coordinator);
            }

            if (_livingWorldConfig != null && _livingWorldConfig.Enabled)
            {
                _hordeTickAccumulator += deltaTime;
                if (_hordeTickAccumulator >= WanderingHordeTickIntervalSeconds)
                {
                    float stepDt = _hordeTickAccumulator;
                    _hordeTickAccumulator = 0f;
                    TickWanderingHordes(stepDt, coordinator);
                }
            }

            _streamEvalCooldown -= deltaTime;
            if (_streamEvalCooldown <= 0f)
            {
                _streamEvalCooldown = StreamEvalIntervalSeconds;
                EvaluateStreamingNow(playerPosition, allSquadPositions);
                if (_livingWorldConfig != null && _livingWorldConfig.Enabled)
                {
                    EvaluateExfilStreaming(coordinator);
                }
            }

            if (_livingWorldConfig != null && _livingWorldConfig.Enabled)
            {
                _hordeRallySyncCooldown -= deltaTime;
                if (_hordeRallySyncCooldown <= 0f)
                {
                    _hordeRallySyncCooldown = HordeRallySyncIntervalSeconds;
                    SyncActiveHordeMarchTargets();
                }

                _outdoorEvalCooldown -= deltaTime;
                if (_outdoorEvalCooldown <= 0f)
                {
                    _outdoorEvalCooldown = _livingWorldConfig.OutdoorEvalIntervalSeconds;
                    EvaluateOutdoorRoamerRing(coordinator);
                    RecycleStaleDeadDynamicZombies(coordinator);
                }

                return;
            }

            if (_hordeSpawner != null)
            {
                SimVector3 hordeAnchor = _playerPosBuffer.Count > 0
                    ? _playerPosBuffer[_hordeSpawnTargetIndex % _playerPosBuffer.Count]
                    : new SimVector3(playerPosition.x, playerPosition.y, playerPosition.z);
                if (_hordeSpawner.Tick(
                        deltaTime,
                        hordeAnchor,
                        _worldSizeMeters,
                        out PlannedHordeWave wave))
                {
                    _hordeSpawnTargetIndex = (_hordeSpawnTargetIndex + 1) & 0x7FFF;
                    SpawnHordeWave(wave, coordinator);
                }
            }
        }

        public void ApplyLivingWorldRoamingToRaiders(IReadOnlyList<RaiderEnemyController> raiders)
        {
            if (raiders == null)
            {
                return;
            }

            LivingWorldConfig cfg = EnsureLivingWorldConfig();
            if (!cfg.Enabled)
            {
                return;
            }

            RoamBehaviorConfig raiderRoam = BuildOutdoorRoamConfig(cfg);
            for (int i = 0; i < raiders.Count; i++)
            {
                RaiderEnemyController raider = raiders[i];
                // Issue #207: Never overwrite Outpost Raiders' tight outpost roam radius (24m) with the 125m outdoor roam!
                if (raider != null && !raider.IsOutpostRaider)
                {
                    raider.ConfigureLivingWorldRoaming(raiderRoam, cfg);
                }
            }
        }

        public void ConfigureStaticSceneZombiesForLivingWorld(IReadOnlyList<ZombieEnemyController> zombies)
        {
            if (zombies == null)
            {
                return;
            }

            LivingWorldConfig cfg = EnsureLivingWorldConfig();
            if (!cfg.Enabled)
            {
                return;
            }

            RoamBehaviorConfig outdoorRoam = BuildOutdoorRoamConfig(cfg);
            for (int i = 0; i < zombies.Count; i++)
            {
                ZombieEnemyController z = zombies[i];
                if (z == null || z.IsClientReplicaOnly || z.EnemyId >= 500 || z.IsPooledOutdoorRoamer || z.WanderingPackIndex >= 0)
                {
                    continue;
                }

                EnemyArchetype archetype = z.Archetype;
                if (!cfg.IsArchetypeAllowed(archetype))
                {
                    archetype = ZombieArchetypeSelector.CoerceToAllowedArchetype(archetype, cfg.AllowedArchetypesMask);
                }

                z.ConfigureArchetypeAndVariation(
                    archetype,
                    unchecked(z.EnemyId ^ _raidSeed),
                    ZombieSpawnContext.OutdoorStreet,
                    overrideVariantIndex: z.VariantIndex);
                z.ConfigureLivingWorldProfile(outdoorRoam, cfg, isPooledOutdoorRoamer: false);
            }
        }

        public int TriggerLoudExfilSurgeWave(
            Vector3 exfilWorldPos,
            int waveIndex,
            Vector3? playerForwardXZ,
            RaidGameCoordinator coordinator)
        {
            if (!IsAuthority)
            {
                return 0;
            }

            if (coordinator != null)
            {
                _cachedCoordinator = coordinator;
            }

            LivingWorldConfig cfg = EnsureLivingWorldConfig();
            if (!cfg.Enabled || !HasAnyZombiePrefab())
            {
                return 0;
            }

            SimVector3? simForward = null;
            if (playerForwardXZ.HasValue)
            {
                Vector3 fwd = playerForwardXZ.Value;
                simForward = new SimVector3(fwd.x, 0f, fwd.z);
            }

            bool isNight = coordinator != null && coordinator.Atmosphere != null
                ? coordinator.Atmosphere.IsNight
                : IsCurrentRaidNight;
            List<LivingWorldSpawnSpec> specs = ExfilPopulationPlanner.PlanLoudExfilSurgeWave(
                new SimVector3(exfilWorldPos.x, exfilWorldPos.y, exfilWorldPos.z),
                waveIndex,
                _worldSizeMeters,
                _raidSeed ^ (waveIndex * 6173 + 97),
                cfg,
                simForward,
                isNight: isNight);

            if (specs.Count == 0)
            {
                return 0;
            }

            // Free room under hardActiveZombieCap by recycling only calm, out-of-view, distant outdoor roamers.
            RefreshRaiderPositionsBuffer(coordinator);
            Vector3 fallbackPos = coordinator != null && coordinator.PlayerController != null
                ? coordinator.PlayerController.transform.position
                : exfilWorldPos;
            FillPlayerPosBuffer(fallbackPos, null, coordinator);

            int activeTotal = CountTotalLivingActiveZombies(coordinator);
            int neededRoom = (activeTotal + specs.Count) - cfg.HardActiveZombieCap;
            if (neededRoom > 0)
            {
                RecycleFarthestCalmOutdoorRoamers(neededRoom, coordinator);
            }

            RoamBehaviorConfig roamCfg = BuildOutdoorRoamConfig(cfg);
            int spawned = 0;
            for (int i = 0; i < specs.Count; i++)
            {
                LivingWorldSpawnSpec spec = specs[i];
                Vector3 desired = new Vector3(spec.Position.X, spec.Position.Y, spec.Position.Z);
                if (!TryResolveValidOutdoorPosition(desired, null, 0f, out Vector3 validPos))
                {
                    if (!TryResolveValidOutdoorPositionNearExfil(exfilWorldPos, cfg.LoudExfilSurgeMinDistanceMeters, cfg.LoudExfilSurgeMaxDistanceMeters, i + waveIndex * 11, out validPos))
                    {
                        continue;
                    }
                }

                ZombieEnemyController ctrl = RentPooledZombie(
                    spec.Archetype,
                    validPos,
                    Quaternion.Euler(0f, spec.YawDegrees, 0f),
                    _nextSurgeEnemyId++,
                    roamCfg,
                    coordinator,
                    isPooledOutdoorRoamer: false,
                    spawnContext: ZombieSpawnContext.LoudExfilSurge);
                if (ctrl == null)
                {
                    continue;
                }

                ctrl.ReceiveHerdingPull(exfilWorldPos, 3.0f);
                _activeSurgeZombies.Add(ctrl);
                spawned++;
            }

            if (spawned > 0)
            {
                SpawnedExfilSurgeWaves++;
                if (waveIndex == 0 && coordinator != null)
                {
                    const string surgeToast = "ALARMSIRENE! Infizierte stürmen aus allen Richtungen zur Extraktion!";
                    coordinator.ShowToast(surgeToast, 4.0f);
                    BroadcastClientToast(coordinator, surgeToast, 4.0f);
                }
            }

            return spawned;
        }

        public void EvaluateStreamingNow(Vector3 playerPosition, IReadOnlyList<Vector3> allSquadPositions = null)
        {
            if (_streamingPlanner == null)
            {
                return;
            }

            FillPlayerPosBuffer(playerPosition, allSquadPositions, ResolveCoordinator());

            PoiStreamingUpdate update = _streamingPlanner.Evaluate(_playerPosBuffer);
            ActivePoiZoneCount = update.ActiveCount;

            for (int i = 0; i < update.ActivatedZoneIndices.Count; i++)
            {
                int idx = update.ActivatedZoneIndices[i];
                _deferredPoiDeactivations.Remove(idx);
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
                    _deferredPoiDeactivations.Add(idx);
                }
            }

            if (_deferredPoiDeactivations.Count > 0)
            {
                LivingWorldConfig cfg = EnsureLivingWorldConfig();
                float safeDist = cfg.OutdoorRecycleDistanceMeters;
                _deferredPoiScratch.Clear();
                foreach (int idx in _deferredPoiDeactivations)
                {
                    _deferredPoiScratch.Add(idx);
                }

                for (int i = 0; i < _deferredPoiScratch.Count; i++)
                {
                    int idx = _deferredPoiScratch[i];
                    if (idx < 0 || idx >= _poiZones.Length || _poiZones[idx] == null)
                    {
                        _deferredPoiDeactivations.Remove(idx);
                        continue;
                    }

                    // Issue #211: Never hide a building zone while any living zombie from it is alerted, nearby, or in view.
                    if (_poiZones[idx].CanSafelyDeactivateForStreaming(_playerPosBuffer, _playerForwardBuffer, safeDist))
                    {
                        _poiZones[idx].SetStreamingActive(false);
                        _deferredPoiDeactivations.Remove(idx);
                    }
                }

                _deferredPoiScratch.Clear();
            }
        }

        public int SpawnSeededWorldLoot(RaidGameCoordinator coordinator, int? explicitSeed = null, bool? explicitIsNight = null)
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

            int candidateCount = _lootCandidateSlots != null ? _lootCandidateSlots.Count : 0;
            int crateAnchorCount = _spawnOutdoorCrates && _outdoorCrateAnchors != null ? _outdoorCrateAnchors.Count : 0;
            int looseAnchorCount = _looseItemAnchors != null ? _looseItemAnchors.Count : 0;
            if (candidateCount == 0 && crateAnchorCount == 0 && looseAnchorCount == 0)
            {
                return 0;
            }

            Physics.SyncTransforms();
            RefreshPoiObstacleCache();
            RefreshExfilPositionCache();

            LootSystemConfig lootConfig = LoadLootSystemConfig();
            Transform lootRoot = GetOrCreateWorldLootContainer();
            ItemsAndLoadoutsConfig itemsCfg = coordinator.Session != null
                ? coordinator.Session.Config
                : ItemsAndLoadoutsConfig.Default();

            bool isNightLoot = explicitIsNight ?? (coordinator.Atmosphere != null ? coordinator.Atmosphere.IsNight : IsCurrentRaidNight);
            if (explicitIsNight.HasValue)
            {
                IsCurrentRaidNight = explicitIsNight.Value;
                _lastAppliedIsNight = explicitIsNight.Value;
            }
            ActiveWorldLootIsNight = isNightLoot;

            int spawnedCount = 0;

            // 1. Dynamic searchable container materialization from curated MapLootCandidateSlot pool.
            if (candidateCount > 0)
            {
                var candidateSpecs = new List<LootCandidateSlotSpec>(candidateCount);
                for (int i = 0; i < candidateCount; i++)
                {
                    MapLootCandidateSlot s = _lootCandidateSlots[i];
                    if (s.SlotId <= 0)
                    {
                        continue;
                    }

                    LootBuildingClass bClass = Enum.IsDefined(typeof(LootBuildingClass), s.BuildingClass)
                        ? (LootBuildingClass)s.BuildingClass
                        : LootBuildingClass.Residential;
                    LootRoomType rType = Enum.IsDefined(typeof(LootRoomType), s.RoomType)
                        ? (LootRoomType)s.RoomType
                        : LootRoomType.Unknown;

                    candidateSpecs.Add(new LootCandidateSlotSpec(
                        s.SlotId,
                        s.BuildingId ?? string.Empty,
                        bClass,
                        rType,
                        new SimVector3(s.WorldPosition.x, s.WorldPosition.y, s.WorldPosition.z),
                        s.YawDegrees,
                        s.MaxFootprintWidth > 0f ? s.MaxFootprintWidth : 1.5f,
                        s.MaxFootprintDepth > 0f ? s.MaxFootprintDepth : 1.0f,
                        s.AllowedVisualKindsMask,
                        s.IsOutdoorCurated,
                        s.DisplayContextLabel ?? string.Empty,
                        s.AllowPrivateSafe));
                }

                List<PlannedContainerSpawn> plannedContainers = RaidLootContainerPlanner.PlanContainers(
                    seed,
                    _sectorId,
                    isNightLoot,
                    candidateSpecs,
                    lootConfig);

                Vector3? activeOutpostChestPos = null;
                if (_outpostRuntime != null && _outpostRuntime.OutpostChest != null)
                {
                    activeOutpostChestPos = _outpostRuntime.OutpostChest.transform.position;
                }

                for (int i = 0; i < plannedContainers.Count; i++)
                {
                    PlannedContainerSpawn planned = plannedContainers[i];
                    GameObject prefab = ResolveLootContainerPrefab(planned.VisualKind);
                    if (prefab == null)
                    {
                        Debug.LogWarning($"[ZSE] Missing loot container prefab for {planned.VisualKind} (slot {planned.SlotId}); skipping spawn (no primitive fallback).");
                        continue;
                    }

                    Vector3 rawPos = new Vector3(planned.Position.X, planned.Position.Y, planned.Position.Z);
                    float groundY = ResolveContainerGroundY(rawPos, planned.IsOutdoorCurated);
                    Vector3 groundedPos = new Vector3(rawPos.x, groundY, rawPos.z);

                    // Prevent dynamic loot containers from overlapping or blocking the seed-placed Raider Outpost Chest / Outpost props.
                    if (IsBlockedByActiveOutpostDressing(groundedPos, activeOutpostChestPos))
                    {
                        continue;
                    }

                    GameObject inst = Instantiate(prefab, groundedPos, Quaternion.Euler(0f, planned.YawDegrees, 0f), lootRoot);
                    inst.name = $"Container_{planned.SlotId}_{planned.VisualKind}";

                    if (TryComputeEnabledRendererBounds(inst, out Bounds containerBounds))
                    {
                        inst.transform.position += new Vector3(0f, (groundedPos.y + 0.002f) - containerBounds.min.y, 0f);
                    }

                    Physics.SyncTransforms();
                    if (!HasAccessiblePlayerStanceForLootTarget(inst.transform, 2.8f))
                    {
                        Destroy(inst);
                        continue;
                    }

                    LootContainerInteractable lci = inst.GetComponent<LootContainerInteractable>();
                    if (lci == null)
                    {
                        lci = inst.AddComponent<LootContainerInteractable>();
                    }

                    Renderer highlight = lci.HighlightRenderer != null ? lci.HighlightRenderer : FindFirstEnabledRenderer(inst);
                    lci.ConfigureSeededContainer(planned, highlight);
                    coordinator.RegisterSeededSearchableContainer(lci);
                    ActiveSearchableContainerCount++;
                    spawnedCount++;
                }
            }

            if (crateAnchorCount == 0 && looseAnchorCount == 0)
            {
                return spawnedCount;
            }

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
                var bClass = Enum.IsDefined(typeof(LootBuildingClass), a.BuildingClass)
                    ? (LootBuildingClass)a.BuildingClass
                    : LootBuildingClass.Residential;
                looseSpecs.Add(new WorldLooseItemAnchorSpec(
                    a.AnchorId,
                    zoneKind,
                    new SimVector3(a.Position.x, a.Position.y, a.Position.z),
                    a.YawDegrees,
                    a.BuildingId ?? string.Empty,
                    Math.Max(1, a.SectorRiskTier),
                    bClass));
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
                IsLooseCandidateClearAndCacheGround,
                isNight: isNightLoot,
                sectorId: _sectorId,
                lootConfig: lootConfig);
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

            bool hasSceneNavMesh = DetectSceneNavMesh();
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
                if (!TryResolveClearLooseSpawnPosition(groundedPos, planned.ZoneKind, hasSceneNavMesh, out Vector3 clearSpawnPos))
                {
                    continue;
                }

                LootContainerInteractable itemLci = coordinator.CreateSeededLooseWorldItemGameObject(
                    planned.SpawnSlotId,
                    planned.ItemId,
                    planned.Quantity,
                    planned.PreferSecure,
                    clearSpawnPos,
                    planned.YawDegrees,
                    lootRoot);
                if (itemLci != null)
                {
                    Physics.SyncTransforms();
                    if (!HasAccessiblePlayerStanceForLootTarget(itemLci.transform, 2.8f))
                    {
                        coordinator.NotifyWorldSeedLootCollected(itemLci);
                        Destroy(itemLci.gameObject);
                        continue;
                    }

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

        public static bool IsValidOutdoorGroundCollider(Collider col)
        {
            if (col == null)
            {
                return false;
            }

            // Issue #164: Unreachable elevated industrial basins (e.g. ClarifierBasin_*) never count as valid outdoor ground.
            if (EnemySpawnClearance.IsExcludedSpawnStructureCollider(col))
            {
                return false;
            }

            if (col is TerrainCollider)
            {
                return true;
            }

            string hn = col.gameObject.name;
            return hn.StartsWith("PavedZone_", StringComparison.Ordinal) ||
                   hn.StartsWith("ParkingLot_Asphalt", StringComparison.Ordinal) ||
                   hn.StartsWith("Plazas_Cobble", StringComparison.Ordinal) ||
                   hn.StartsWith("Terraces_", StringComparison.Ordinal) ||
                   hn.StartsWith("Driveways_Pavers", StringComparison.Ordinal) ||
                   hn.StartsWith("Walkways_Pavers", StringComparison.Ordinal) ||
                   hn.StartsWith("Alleys_", StringComparison.Ordinal) ||
                   hn.StartsWith("Railyard_BallastBed", StringComparison.Ordinal) ||
                   hn.StartsWith("BridgeDeck_", StringComparison.Ordinal) ||
                   hn.StartsWith("BridgeRamp_", StringComparison.Ordinal) ||
                   hn.StartsWith("HelipadDeck_", StringComparison.Ordinal) ||
                   hn.StartsWith("HelipadRamp_", StringComparison.Ordinal) ||
                   hn.IndexOf("Sidewalk", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   hn.IndexOf("Roads_Asphalt", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   hn.IndexOf("Roads_Cobble", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   hn.Equals("Ground", StringComparison.OrdinalIgnoreCase) ||
                   hn.StartsWith("Ground_", StringComparison.OrdinalIgnoreCase) ||
                   hn.EndsWith("_Ground", StringComparison.OrdinalIgnoreCase);
        }

        private bool DetectSceneNavMesh()
        {
            if (_playerSpawns != null && _playerSpawns.Count > 0)
            {
                if (NavMesh.SamplePosition(_playerSpawns[0].Position, out _, 50f, NavMesh.AllAreas))
                {
                    return true;
                }
            }

            float halfWorld = Mathf.Max(50f, _worldSizeMeters * 0.5f);
            return NavMesh.SamplePosition(new Vector3(halfWorld, 0f, halfWorld), out _, halfWorld + 50f, NavMesh.AllAreas);
        }

        private bool TryResolveClearLooseSpawnPosition(
            Vector3 groundedPos,
            LooseItemZoneKind zoneKind,
            bool requireNavMesh,
            out Vector3 resolvedPos)
        {
            resolvedPos = groundedPos;
            bool isCounter = zoneKind == LooseItemZoneKind.HouseCounter;
            bool isIndoorFloor = zoneKind == LooseItemZoneKind.HouseFloor;

            Collider supportCollider = null;
            if (isCounter && TryFindLooseGroundHit(new Vector3(groundedPos.x, groundedPos.y + 0.45f, groundedPos.z), 0.90f, out RaycastHit counterSupportHit))
            {
                if (counterSupportHit.collider != null &&
                    !(counterSupportHit.collider is TerrainCollider) &&
                    !IsValidIndoorFloorCollider(counterSupportHit.collider) &&
                    !IsWallStructureCollider(counterSupportHit.collider))
                {
                    supportCollider = counterSupportHit.collider;
                }
            }

            Vector3 baseProbeCenter = new Vector3(groundedPos.x, groundedPos.y + LootWallClearanceHeightOffset, groundedPos.z);
            bool baseClear = !HasSolidStaticOverlap(
                baseProbeCenter,
                LootWallClearanceRadiusMeters,
                ignoreGroundMeshes: true,
                ignoreIndoorFloors: true,
                ignoreSurfaceCollider: supportCollider);
            if (baseClear && (!requireNavMesh || IsLooseSpawnPositionOnNavMesh(groundedPos, zoneKind)))
            {
                return true;
            }

            // Deterministic 2-ring x 8-direction horizontal nudge (0.45 m / 0.75 m) with 0 GC allocations.
            for (int r = 0; r < _lootNudgeRadii.Length; r++)
            {
                float radius = _lootNudgeRadii[r];
                for (int d = 0; d < 8; d++)
                {
                    float cx = groundedPos.x + _lootNudgeDirX[d] * radius;
                    float cz = groundedPos.z + _lootNudgeDirZ[d] * radius;
                    Vector3 candGround;
                    Collider candSupport = null;

                    if (isCounter)
                    {
                        if (!TryFindLooseGroundHit(new Vector3(cx, groundedPos.y + 0.45f, cz), 0.90f, out RaycastHit hit))
                        {
                            continue;
                        }

                        if (hit.collider == null ||
                            Math.Abs(hit.point.y - groundedPos.y) > 0.14f ||
                            Vector3.Angle(Vector3.up, hit.normal) > 15f ||
                            hit.collider is TerrainCollider ||
                            IsValidIndoorFloorCollider(hit.collider) ||
                            IsWallStructureCollider(hit.collider))
                        {
                            continue;
                        }

                        candGround = new Vector3(cx, hit.point.y, cz);
                        candSupport = hit.collider;
                    }
                    else if (isIndoorFloor)
                    {
                        if (!TryFindLooseGroundHit(new Vector3(cx, groundedPos.y + 0.65f, cz), 1.15f, out RaycastHit hit))
                        {
                            continue;
                        }

                        if (hit.collider == null ||
                            Math.Abs(hit.point.y - groundedPos.y) > 0.25f ||
                            Vector3.Angle(Vector3.up, hit.normal) > 18f ||
                            !IsValidIndoorFloorCollider(hit.collider))
                        {
                            continue;
                        }

                        candGround = new Vector3(cx, hit.point.y, cz);
                    }
                    else
                    {
                        if (!TryFindLooseGroundHit(new Vector3(cx, groundedPos.y + 1.25f, cz), 3.0f, out RaycastHit hit))
                        {
                            continue;
                        }

                        if (hit.collider == null ||
                            Math.Abs(hit.point.y - groundedPos.y) > 0.65f ||
                            Vector3.Angle(Vector3.up, hit.normal) > 26f ||
                            !IsValidOutdoorGroundCollider(hit.collider))
                        {
                            continue;
                        }

                        candGround = new Vector3(cx, hit.point.y, cz);
                    }

                    Vector3 candProbeCenter = new Vector3(candGround.x, candGround.y + LootWallClearanceHeightOffset, candGround.z);
                    if (HasSolidStaticOverlap(
                        candProbeCenter,
                        LootWallClearanceRadiusMeters,
                        ignoreGroundMeshes: true,
                        ignoreIndoorFloors: true,
                        ignoreSurfaceCollider: candSupport))
                    {
                        continue;
                    }

                    if (requireNavMesh && !IsLooseSpawnPositionOnNavMesh(candGround, zoneKind))
                    {
                        continue;
                    }

                    resolvedPos = candGround;
                    return true;
                }
            }

            return false;
        }

        private bool TryFindLooseGroundHit(Vector3 origin, float maxDistance, out RaycastHit highestHit)
        {
            highestHit = default;
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, _lootGroundHits, maxDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float bestY = float.MinValue;
            bool found = false;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = _lootGroundHits[i];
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

        private static bool IsLooseSpawnPositionOnNavMesh(Vector3 pos, LooseItemZoneKind zoneKind)
        {
            float maxSampleDist = zoneKind == LooseItemZoneKind.HouseCounter
                ? 2.0f
                : (zoneKind == LooseItemZoneKind.HouseFloor ? 1.0f : 1.5f);
            float maxVertDelta = zoneKind == LooseItemZoneKind.HouseCounter
                ? 1.40f
                : (zoneKind == LooseItemZoneKind.HouseFloor ? 0.55f : 0.75f);
            float maxHorizDeltaSq = zoneKind == LooseItemZoneKind.HouseCounter
                ? 4.0f
                : (zoneKind == LooseItemZoneKind.HouseFloor ? 0.81f : 2.25f);

            if (!NavMesh.SamplePosition(pos + Vector3.up * 0.10f, out NavMeshHit navHit, maxSampleDist, NavMesh.AllAreas))
            {
                return false;
            }

            if (Math.Abs(navHit.position.y - pos.y) > maxVertDelta)
            {
                return false;
            }

            float dx = navHit.position.x - pos.x;
            float dz = navHit.position.z - pos.z;
            return (dx * dx + dz * dz) <= maxHorizDeltaSq;
        }

        private static bool IsWallStructureCollider(Collider col)
        {
            if (col == null)
            {
                return false;
            }

            string goName = col.gameObject.name;
            if (goName.StartsWith("ExtWall_", StringComparison.Ordinal) ||
                goName.StartsWith("IntWall_", StringComparison.Ordinal) ||
                goName.StartsWith("CombinedShell_ExtWall_", StringComparison.Ordinal) ||
                goName.StartsWith("CombinedShell_IntWall_", StringComparison.Ordinal) ||
                goName.StartsWith("V6_ExtWall", StringComparison.OrdinalIgnoreCase) ||
                goName.StartsWith("V6_IntWall", StringComparison.OrdinalIgnoreCase) ||
                goName.StartsWith("Corner_", StringComparison.Ordinal))
            {
                return true;
            }

            Transform parent = col.transform.parent;
            if (parent == null)
            {
                return false;
            }

            string pn = parent.name;
            return pn.StartsWith("ExtWall_", StringComparison.Ordinal) ||
                   pn.StartsWith("IntWall_", StringComparison.Ordinal) ||
                   pn.StartsWith("V6_ExtWall", StringComparison.OrdinalIgnoreCase) ||
                   pn.StartsWith("V6_IntWall", StringComparison.OrdinalIgnoreCase) ||
                   pn.StartsWith("Corner_", StringComparison.Ordinal);
        }

        private static bool IsValidIndoorFloorCollider(Collider col)
        {
            if (col == null)
            {
                return false;
            }

            string goName = col.gameObject.name;
            if (goName.StartsWith("CombinedShell_Floor_", StringComparison.Ordinal) ||
                goName.StartsWith("V6_Floor", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (goName.StartsWith("Floor_", StringComparison.Ordinal) && !IsNonFloorBuildingModuleName(goName))
            {
                return true;
            }

            Transform parent = col.transform.parent;
            return parent != null && IsFloorTileName(parent.name) && !IsNonFloorBuildingModuleName(goName);
        }

        private static bool IsFloorTileName(string name)
        {
            // Floor tiles follow "Floor_<x>_<z>" (two integer tokens), unlike floor group nodes "Floor_<idx>_<code>" (e.g. "Floor_0_F0").
            if (string.IsNullOrEmpty(name) || !name.StartsWith("Floor_", StringComparison.Ordinal))
            {
                return false;
            }

            int idx = 6;
            int firstDigits = 0;
            while (idx < name.Length && name[idx] >= '0' && name[idx] <= '9')
            {
                firstDigits++;
                idx++;
            }

            if (firstDigits == 0 || idx >= name.Length || name[idx] != '_')
            {
                return false;
            }

            idx++;
            int secondDigits = 0;
            while (idx < name.Length && name[idx] >= '0' && name[idx] <= '9')
            {
                secondDigits++;
                idx++;
            }

            return secondDigits > 0 && idx == name.Length;
        }

        private static bool IsNonFloorBuildingModuleName(string name)
        {
            return string.IsNullOrEmpty(name) ||
                   name.StartsWith("ExtWall_", StringComparison.Ordinal) ||
                   name.StartsWith("IntWall_", StringComparison.Ordinal) ||
                   name.StartsWith("V6_ExtWall", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("V6_IntWall", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("V6_Ceiling", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("V6_Roof", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("PoiDoor_", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("Corner_", StringComparison.Ordinal) ||
                   name.StartsWith("Ceiling_", StringComparison.Ordinal) ||
                   name.StartsWith("Roof", StringComparison.Ordinal) ||
                   name.StartsWith("Door", StringComparison.Ordinal) ||
                   name.StartsWith("Stair", StringComparison.Ordinal) ||
                   name.StartsWith("Railing_", StringComparison.Ordinal) ||
                   name.StartsWith("SolidUnderStair", StringComparison.Ordinal) ||
                   name.StartsWith("Gutter_", StringComparison.Ordinal) ||
                   name.StartsWith("Downspout_", StringComparison.Ordinal) ||
                   name.StartsWith("BeltCornice_", StringComparison.Ordinal) ||
                   name.StartsWith("Parapet_", StringComparison.Ordinal);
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

                    // MS2-03: Exclude elevated skybridges/overpasses (e.g. Map04 Klinik Skybridge spanning r_klinik_innenweg)
                    // from ground-level POI footprint OBBs so outdoor zombies/loot under the bridge are never blocked.
                    string colName = col.gameObject.name;
                    string parentName = col.transform.parent != null ? col.transform.parent.name : string.Empty;
                    if (colName.IndexOf("Skybridge", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        parentName.IndexOf("Skybridge", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        continue;
                    }

                    Bounds b = col.bounds;
                    if (b.min.y > zone.transform.position.y + 2.6f)
                    {
                        continue;
                    }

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

        public LootSystemConfig LoadLootSystemConfig()
        {
            if (_lootSystemConfigJson != null && !string.IsNullOrWhiteSpace(_lootSystemConfigJson.text))
            {
                if (LootSystemConfig.TryFromJson(_lootSystemConfigJson.text, out LootSystemConfig assignedCfg, out string assignedErr))
                {
                    return assignedCfg;
                }

                Debug.LogWarning($"[ZSE] Failed to parse assigned loot_system.json; trying disk fallback. {assignedErr}");
            }

            try
            {
                string dataPath = Path.Combine(Application.dataPath, "_Project", "Data", "loot_system.json");
                if (File.Exists(dataPath))
                {
                    string json = File.ReadAllText(dataPath);
                    if (LootSystemConfig.TryFromJson(json, out LootSystemConfig diskCfg, out string diskErr))
                    {
                        return diskCfg;
                    }

                    Debug.LogWarning($"[ZSE] Failed to parse {dataPath}; using defaults. {diskErr}");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to read loot_system.json; using defaults. {ex.Message}");
            }

            return LootSystemConfig.Default();
        }

        private GameObject ResolveLootContainerPrefab(ZSE.Core.Simulation.LootContainerVisualKind kind)
        {
            int idx = (int)kind;
            if (_lootContainerPrefabs != null && idx >= 0 && idx < _lootContainerPrefabs.Length && _lootContainerPrefabs[idx] != null)
            {
                return _lootContainerPrefabs[idx];
            }

            if (idx >= 0 && idx < _lootContainerResourcesCache.Length)
            {
                if (!_lootContainerResourcesAttempted[idx])
                {
                    _lootContainerResourcesAttempted[idx] = true;
                    string resourcesPath = LootContainerVisualResolver.GetSpec(kind).ResourcesPrefabPath;
                    if (!string.IsNullOrWhiteSpace(resourcesPath))
                    {
                        _lootContainerResourcesCache[idx] = Resources.Load<GameObject>(resourcesPath);
                    }
                }

                return _lootContainerResourcesCache[idx];
            }

            return null;
        }

        private float ResolveContainerGroundY(Vector3 anchorPos, bool isOutdoor)
        {
            if (isOutdoor)
            {
                return ResolveSeededGroundHeight(anchorPos, isCounterSurface: false, isOutdoor: true);
            }

            Vector3 origin = anchorPos + Vector3.up * 0.16f;
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, _lootGroundHits, 0.45f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float bestY = float.MinValue;
            bool foundHit = false;
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _lootGroundHits[i].collider;
                if (col == null || col.isTrigger || col is CharacterController)
                {
                    continue;
                }

                float hy = _lootGroundHits[i].point.y;
                if (hy > anchorPos.y + 0.12f || hy < anchorPos.y - 0.28f)
                {
                    continue;
                }

                if (hy > bestY)
                {
                    bestY = hy;
                    foundHit = true;
                }
            }

            return foundHit ? bestY : anchorPos.y;
        }

        private bool IsBlockedByActiveOutpostDressing(Vector3 groundedPos, Vector3? activeOutpostChestPos)
        {
            if (activeOutpostChestPos.HasValue)
            {
                Vector3 chestPos = activeOutpostChestPos.Value;
                if (Mathf.Abs(groundedPos.y - chestPos.y) < 1.85f)
                {
                    float dx = groundedPos.x - chestPos.x;
                    float dz = groundedPos.z - chestPos.z;
                    if ((dx * dx) + (dz * dz) < (2.35f * 2.35f))
                    {
                        return true;
                    }
                }
            }

            Transform outpostDressing = transform.Find("OutpostDressing");
            if (outpostDressing == null)
            {
                return false;
            }

            int hitCount = Physics.OverlapSphereNonAlloc(
                groundedPos + Vector3.up * 0.55f,
                0.78f,
                _lootOverlapHits,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _lootOverlapHits[i];
                if (col == null || col.isTrigger)
                {
                    continue;
                }

                if (col.transform == outpostDressing || col.transform.IsChildOf(outpostDressing))
                {
                    return true;
                }
            }

            return false;
        }

        private bool HasAccessiblePlayerStanceForLootTarget(Transform target, float interactRange)
        {
            if (target == null)
            {
                return false;
            }

            Vector3 targetPos = target.position;
            float bottomY = targetPos.y;
            Vector3 aimPoint = targetPos + Vector3.up * 0.40f;
            if (TryComputeEnabledRendererBounds(target.gameObject, out Bounds vb))
            {
                bottomY = vb.min.y;
                aimPoint = vb.center;
            }

            float radiusA = Mathf.Clamp(interactRange * 0.62f, 0.85f, 1.65f);
            float radiusB = Mathf.Clamp(interactRange * 0.40f, 0.68f, 1.05f);
            const float capsuleRadius = 0.36f;
            const float capsuleHeight = 1.75f;
            const float footClearance = 0.32f;

            for (int ri = 0; ri < 2; ri++)
            {
                float dist = ri == 0 ? radiusA : radiusB;
                for (int k = 0; k < 8; k++)
                {
                    float ang = k * (Mathf.PI * 0.25f);
                    Vector3 candXZ = targetPos + new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                    Vector3 rayOrigin = candXZ + Vector3.up * 1.4f;
                    int groundHits = Physics.RaycastNonAlloc(
                        rayOrigin,
                        Vector3.down,
                        _lootGroundHits,
                        3.2f,
                        Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore);

                    bool foundGround = false;
                    float bestGroundY = float.MinValue;
                    for (int gi = 0; gi < groundHits; gi++)
                    {
                        Collider col = _lootGroundHits[gi].collider;
                        if (col == null || col.isTrigger || col is CharacterController)
                        {
                            continue;
                        }

                        if (col.transform == target || col.transform.IsChildOf(target))
                        {
                            continue;
                        }

                        if (col.GetComponentInParent<ZombieEnemyController>() != null ||
                            col.GetComponentInParent<RaiderEnemyController>() != null ||
                            col.GetComponentInParent<ThirdPersonCapsuleController>() != null)
                        {
                            continue;
                        }

                        float hy = _lootGroundHits[gi].point.y;
                        if (hy > bestGroundY)
                        {
                            bestGroundY = hy;
                            foundGround = true;
                        }
                    }

                    if (!foundGround || Mathf.Abs(bestGroundY - bottomY) > 1.2f)
                    {
                        continue;
                    }

                    Vector3 footPos = new Vector3(candXZ.x, bestGroundY, candXZ.z);
                    Vector3 p0 = footPos + Vector3.up * (capsuleRadius + footClearance);
                    Vector3 p1 = footPos + Vector3.up * Mathf.Max(capsuleRadius + footClearance + 0.05f, capsuleHeight - capsuleRadius);
                    int overlapCount = Physics.OverlapCapsuleNonAlloc(
                        p0,
                        p1,
                        capsuleRadius,
                        _lootOverlapHits,
                        Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore);

                    bool blockedCapsule = false;
                    for (int oi = 0; oi < overlapCount; oi++)
                    {
                        Collider col = _lootOverlapHits[oi];
                        if (col == null || col.isTrigger || col is TerrainCollider || col is CharacterController)
                        {
                            continue;
                        }

                        if (col.transform == target || col.transform.IsChildOf(target))
                        {
                            continue;
                        }

                        if (col.GetComponentInParent<ZombieEnemyController>() != null ||
                            col.GetComponentInParent<RaiderEnemyController>() != null ||
                            col.GetComponentInParent<ThirdPersonCapsuleController>() != null)
                        {
                            continue;
                        }

                        blockedCapsule = true;
                        break;
                    }

                    if (blockedCapsule)
                    {
                        continue;
                    }

                    Vector3 eyePos = footPos + Vector3.up * 1.1f;
                    Vector3 delta = aimPoint - eyePos;
                    float segLen = delta.magnitude;
                    if (segLen <= 0.05f)
                    {
                        return true;
                    }

                    int losHits = Physics.RaycastNonAlloc(
                        eyePos,
                        delta / segLen,
                        _clearanceRayHits,
                        segLen - 0.1f,
                        Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore);

                    bool blockedRay = false;
                    for (int li = 0; li < losHits; li++)
                    {
                        Collider col = _clearanceRayHits[li].collider;
                        if (col == null || col.isTrigger || col is CharacterController)
                        {
                            continue;
                        }

                        if (col.transform == target || col.transform.IsChildOf(target))
                        {
                            continue;
                        }

                        if (col.GetComponentInParent<ZombieEnemyController>() != null ||
                            col.GetComponentInParent<RaiderEnemyController>() != null ||
                            col.GetComponentInParent<ThirdPersonCapsuleController>() != null)
                        {
                            continue;
                        }

                        blockedRay = true;
                        break;
                    }

                    if (!blockedRay)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public void ClearSeededWorldLoot(RaidGameCoordinator coordinator = null)
        {
            coordinator?.ClearSeededSearchableContainers();
            ActiveSearchableContainerCount = 0;

            Transform container = _worldLootContainer != null ? _worldLootContainer : transform.Find("DynamicWorldLoot");
            if (container != null)
            {
                for (int i = container.childCount - 1; i >= 0; i--)
                {
                    GameObject child = container.GetChild(i).gameObject;
                    child.SetActive(false);
                    Destroy(child);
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

            LivingWorldConfig cfg = EnsureLivingWorldConfig();
            Transform container = GetOrCreateHordeContainer();
            int spawnedCount = 0;
            for (int i = 0; i < wave.Members.Count; i++)
            {
                PlannedHordeMember member = wave.Members[i];
                EnemyArchetype archetype = member.Archetype;
                if (!cfg.IsArchetypeAllowed(archetype))
                {
                    archetype = ZombieArchetypeSelector.CoerceToAllowedArchetype(archetype, cfg.AllowedArchetypesMask);
                }

                int enemyId = 9000 + wave.WaveIndex * 100 + i + 1;
                int variantSeed = unchecked(enemyId ^ _raidSeed);
                int variantIndex = ZombieVisualVariantPlanner.SelectVariantIndex(archetype, variantSeed);
                GameObject prefab = ResolvePrefabForArchetype(archetype, variantIndex);
                if (prefab == null)
                {
                    continue;
                }

                float groundY = member.SpawnPosition.Y;
                bool hasTerrain = false;
                Terrain activeTerrain = Terrain.activeTerrain;
                if (activeTerrain != null && activeTerrain.terrainData != null)
                {
                    Vector3 tPos = activeTerrain.transform.position;
                    Vector3 tSize = activeTerrain.terrainData.size;
                    if (member.SpawnPosition.X >= tPos.x && member.SpawnPosition.X <= tPos.x + tSize.x &&
                        member.SpawnPosition.Z >= tPos.z && member.SpawnPosition.Z <= tPos.z + tSize.z)
                    {
                        groundY = activeTerrain.SampleHeight(new Vector3(member.SpawnPosition.X, 0f, member.SpawnPosition.Z)) + tPos.y;
                        hasTerrain = true;
                    }
                }

                // Issue #233: Account for PavedZone/Sidewalk/Plaza/Terrace 3D surfaces above terrain.
                Vector3 rawPos = new Vector3(member.SpawnPosition.X, groundY + 0.25f, member.SpawnPosition.Z);
                if (TryFindHighestStaticHit(new Vector3(member.SpawnPosition.X, groundY + 45f, member.SpawnPosition.Z), 65f, out RaycastHit skyHit))
                {
                    if (IsValidOutdoorGroundCollider(skyHit.collider) &&
                        Vector3.Angle(Vector3.up, skyHit.normal) <= 30f &&
                        (!hasTerrain || (skyHit.point.y >= groundY - 0.5f && skyHit.point.y <= groundY + 1.15f)))
                    {
                        groundY = skyHit.point.y;
                        rawPos = skyHit.point;
                    }
                }
                else if (!hasTerrain)
                {
                    int hitCount = Physics.RaycastNonAlloc(
                        rawPos + Vector3.up * 20f,
                        Vector3.down,
                        _clearanceRayHits,
                        60f,
                        Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore);
                    float nearestDist = float.MaxValue;
                    for (int h = 0; h < hitCount; h++)
                    {
                        RaycastHit cand = _clearanceRayHits[h];
                        if (cand.collider == null || cand.collider.isTrigger) continue;
                        if (cand.distance < nearestDist)
                        {
                            nearestDist = cand.distance;
                            rawPos = cand.point;
                            groundY = cand.point.y;
                        }
                    }
                }

                if (!NavMesh.SamplePosition(rawPos, out NavMeshHit navHit, 12f, NavMesh.AllAreas))
                {
                    continue;
                }

                // Issue #164: Reject horde spawns snapped onto elevated basin rims or excluded structures.
                if (Mathf.Abs(navHit.position.y - groundY) > 1.0f ||
                    EnemySpawnClearance.IsStandingOnExcludedStructure(navHit.position, null, _clearanceRayHits))
                {
                    continue;
                }

                rawPos = navHit.position;
                if (EnemySpawnClearance.TryFindSunkenSurfaceCorrection(
                        rawPos,
                        null,
                        _clearanceRayHits,
                        out float hordeLiftedSurfaceY,
                        minSinkMeters: 0.08f))
                {
                    var liftedProbe = new Vector3(rawPos.x, hordeLiftedSurfaceY, rawPos.z);
                    if (NavMesh.SamplePosition(liftedProbe, out NavMeshHit upperHordeHit, 0.75f, NavMesh.AllAreas) &&
                        Mathf.Abs(upperHordeHit.position.y - hordeLiftedSurfaceY) <= 0.18f)
                    {
                        rawPos = upperHordeHit.position;
                    }
                }
                if (!IsOutdoorSpawnReachable(rawPos, groundY, _playerPosBuffer))
                {
                    continue;
                }
                if (!TryResolveObstacleFreeZombieSpawn(rawPos, out rawPos) &&
                    !EnemySpawnClearance.TryFindClearPosition(
                        rawPos,
                        12f,
                        requireNavMesh: true,
                        EnemySpawnClearance.ZombieProbeRadiusMeters,
                        EnemySpawnClearance.DefaultProbeHeightMeters,
                        null,
                        _clearanceOverlapHits,
                        _clearanceRayHits,
                        out rawPos))
                {
                    continue;
                }

                GameObject inst = EnemySpawnClearance.InstantiateWithDisabledNavAgent(
                    prefab,
                    rawPos,
                    Quaternion.Euler(0f, member.YawDegrees, 0f),
                    container,
                    ref _inactiveSpawnStaging,
                    transform);
                inst.name = $"HordeW{wave.WaveIndex}_{archetype}_{i + 1:00}";
                ZombieEnemyController ctrl = inst.GetComponent<ZombieEnemyController>();
                if (ctrl != null)
                {
                    // Activate first (NavMeshAgent stays disabled) so Awake() captures base VisualRoot transform before variation applies.
                    inst.SetActive(true);
                    ctrl.ConfigureDynamicEnemyId(enemyId);
                    ctrl.ConfigureArchetypeAndVariation(archetype, variantSeed, ZombieSpawnContext.WanderingHorde, overrideVariantIndex: variantIndex);
                    ctrl.ApplyImmediateSpawnGrounding();

                    _hordeZombies.Add(ctrl);
                    coordinator?.RegisterDynamicZombie(ctrl);
                    spawnedCount++;
                }
                else
                {
                    Destroy(inst);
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
            RaidGameCoordinator coord = ResolveCoordinator();

            ClearActiveZombieList(_activeOutdoorRoamers, coord);
            ClearActiveZombieList(_activeWanderingHordeZombies, coord);
            ClearActiveZombieList(_activeExfilGuardZombies, coord);
            ClearActiveZombieList(_activeSurgeZombies, coord);

            for (int i = 0; i < _exfilGroups.Count; i++)
            {
                _exfilGroups[i].ActiveZombies.Clear();
                _exfilGroups[i].ActiveSlots.Clear();
                _exfilGroups[i].IsMaterialized = false;
            }

            _exfilGroups.Clear();
            _deferredPoiDeactivations.Clear();
            for (int p = 0; p < _variantPools.Length; p++)
            {
                DestroyPoolStack(_variantPools[p], coord);
            }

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

            Transform poolContainer = _livingWorldPoolContainer != null ? _livingWorldPoolContainer : transform.Find("LivingWorldPool");
            if (poolContainer != null)
            {
                for (int i = poolContainer.childCount - 1; i >= 0; i--)
                {
                    Destroy(poolContainer.GetChild(i).gameObject);
                }
            }
        }

        private LivingWorldConfig EnsureLivingWorldConfig()
        {
            if (_livingWorldConfig == null)
            {
                _livingWorldConfig = LoadLivingWorldConfig();
            }

            return _livingWorldConfig;
        }

        private LivingWorldConfig LoadLivingWorldConfig()
        {
            LivingWorldConfig baseConfig = LoadBaseLivingWorldConfig();
            SectorCatalogConfig sectorCatalog = ResolveSectorCatalogConfig();
            string activeSceneName = gameObject.scene.IsValid()
                ? gameObject.scene.name
                : UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            EnemyArchetypeMask allowedMask = sectorCatalog.ResolveAllowedArchetypesMask(_sectorId, activeSceneName);
            return baseConfig.WithAllowedArchetypes(allowedMask);
        }

        private LivingWorldConfig LoadBaseLivingWorldConfig()
        {
            if (_livingWorldConfigJson != null && !string.IsNullOrWhiteSpace(_livingWorldConfigJson.text))
            {
                try
                {
                    LivingWorldConfigData data = JsonUtility.FromJson<LivingWorldConfigData>(_livingWorldConfigJson.text);
                    if (data != null)
                    {
                        return LivingWorldConfig.FromData(data);
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[ZSE] Failed to parse assigned living_world.json; using defaults. {ex.Message}");
                }
            }

            try
            {
                string dataPath = Path.Combine(Application.dataPath, "_Project", "Data", "living_world.json");
                if (File.Exists(dataPath))
                {
                    string json = File.ReadAllText(dataPath);
                    LivingWorldConfigData data = JsonUtility.FromJson<LivingWorldConfigData>(json);
                    if (data != null)
                    {
                        return LivingWorldConfig.FromData(data);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to read Assets/_Project/Data/living_world.json; using defaults. {ex.Message}");
            }

            return LivingWorldConfig.Default();
        }

        private static SectorCatalogConfig ResolveSectorCatalogConfig()
        {
            if (ZseGameApp.Instance != null && ZseGameApp.Instance.SectorCatalog != null)
            {
                return ZseGameApp.Instance.SectorCatalog;
            }

            try
            {
                string sectorsPath = Path.Combine(Application.dataPath, "_Project", "Data", "sectors.json");
                if (File.Exists(sectorsPath))
                {
                    string json = File.ReadAllText(sectorsPath);
                    if (SectorCatalogConfig.TryFromJson(json, out SectorCatalogConfig parsed, out string error))
                    {
                        return parsed;
                    }

                    Debug.LogWarning($"[ZSE] Failed to parse Assets/_Project/Data/sectors.json; using defaults. {error}");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to read Assets/_Project/Data/sectors.json; using defaults. {ex.Message}");
            }

            return SectorCatalogConfig.Default();
        }

        private RoamBehaviorConfig BuildOutdoorRoamConfig(LivingWorldConfig cfg)
        {
            float minBound = _worldSizeMeters >= 60f ? 18f : 0f;
            float maxBound = _worldSizeMeters >= 60f ? Math.Max(minBound + 2f, _worldSizeMeters - 18f) : 0f;
            return new RoamBehaviorConfig(
                enabled: true,
                roamRadiusMeters: cfg.RoamRadiusMeters,
                minStepMeters: cfg.RoamMinStepMeters,
                maxStepMeters: cfg.RoamMaxStepMeters,
                minPauseSeconds: cfg.RoamMinPauseSeconds,
                maxPauseSeconds: cfg.RoamMaxPauseSeconds,
                reanchorAfterAlert: true,
                worldMinBoundMeters: minBound,
                worldMaxBoundMeters: maxBound);
        }

        private void DiscoverAndConfigureBuildingZones()
        {
            _zoneDiscoveryBuffer.Clear();
            PruneNullRuntimeResidentialZones();

            BuildingEnemySpawnZone[] existingZones = FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Exclude);
            GameObject walkableRootGo = GameObject.Find("WalkableNeighborhood");
            Transform walkableRoot = walkableRootGo != null ? walkableRootGo.transform : null;
            string outpostBuildingId = _outpostRuntime != null && _outpostRuntime.HasActiveOutpost
                ? _outpostRuntime.ActiveBuildingId
                : string.Empty;

            int residentialEvaluatedCount = 0;
            int occupiedResidentialCount = 0;
            for (int i = 0; i < existingZones.Length; i++)
            {
                BuildingEnemySpawnZone z = existingZones[i];
                if (z == null || _runtimeResidentialZones.Contains(z))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(outpostBuildingId) &&
                    (string.Equals(z.BuildingId, outpostBuildingId, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(z.gameObject.name, outpostBuildingId, StringComparison.OrdinalIgnoreCase)))
                {
                    z.ResetStreamingForNewRaid();
                    continue;
                }

                bool isResidential = IsResidentialBuildingTransform(z.transform, z.BuildingId, walkableRoot);
                z.ApplyLivingWorldConfig(_livingWorldConfig, isResidential, _worldSizeMeters, isBakedResidential: isResidential, isNight: IsCurrentRaidNight);
                _zoneDiscoveryBuffer.Add(z);
                if (isResidential)
                {
                    residentialEvaluatedCount++;
                    occupiedResidentialCount++;
                }
            }

            if (walkableRoot != null && _livingWorldConfig != null && _livingWorldConfig.Enabled)
            {
                int childCount = walkableRoot.childCount;
                for (int i = 0; i < childCount; i++)
                {
                    Transform child = walkableRoot.GetChild(i);
                    if (child == null || !child.gameObject.activeInHierarchy)
                    {
                        continue;
                    }

                    BuildingEnemySpawnZone existingOnChild = child.GetComponent<BuildingEnemySpawnZone>();
                    bool hasTrackedRuntimeZone = _runtimeResidentialZonesByBuilding.TryGetValue(child, out BuildingEnemySpawnZone trackedZone) && trackedZone != null;
                    BuildingEnemySpawnZone runtimeZone = hasTrackedRuntimeZone
                        ? trackedZone
                        : (existingOnChild != null && _runtimeResidentialZones.Contains(existingOnChild) ? existingOnChild : null);

                    // Suppress normal residential zombies inside the active Raider Outpost house!
                    if (!string.IsNullOrEmpty(outpostBuildingId) &&
                        string.Equals(child.name, outpostBuildingId, StringComparison.OrdinalIgnoreCase))
                    {
                        if (runtimeZone != null)
                        {
                            RemoveRuntimeResidentialZone(child, runtimeZone);
                        }
                        else if (existingOnChild != null)
                        {
                            existingOnChild.ResetStreamingForNewRaid();
                        }

                        continue;
                    }

                    if (existingOnChild != null && existingOnChild.enabled && !_runtimeResidentialZones.Contains(existingOnChild) && !hasTrackedRuntimeZone)
                    {
                        // Baked residential zone already processed in existingZones loop above.
                        continue;
                    }

                    residentialEvaluatedCount++;
                    bool occupied = ResidentialOccupancyPlanner.PlanBuildingSpawnCount(
                        child.name,
                        _raidSeed,
                        _livingWorldConfig,
                        out int plannedCount,
                        out float walkerRatio,
                        isNight: IsCurrentRaidNight);
                    if (!occupied || plannedCount <= 0)
                    {
                        if (runtimeZone != null)
                        {
                            RemoveRuntimeResidentialZone(child, runtimeZone);
                        }

                        continue;
                    }

                    CollectIndoorFloorSpawnPoints(child, _residentialPtBuffer);
                    if (_residentialPtBuffer.Count == 0)
                    {
                        if (runtimeZone != null)
                        {
                            RemoveRuntimeResidentialZone(child, runtimeZone);
                        }

                        continue;
                    }

                    var ptsCopy = new List<Vector3>(_residentialPtBuffer);
                    int minRes = Math.Min(plannedCount, ptsCopy.Count);
                    int maxRes = Math.Min(Math.Max(minRes, _livingWorldConfig.ResidentialMaxZombies), ptsCopy.Count);
                    var zoneList = new List<SerializedRoomSpawnZone>(1)
                    {
                        new SerializedRoomSpawnZone
                        {
                            ZoneId = "res_indoor",
                            MinCount = 0,
                            MaxCount = maxRes,
                            WalkerWeight = walkerRatio,
                            RunnerWeight = Mathf.Max(0f, 1f - walkerRatio),
                            CandidateWorldPositions = ptsCopy
                        }
                    };

                    if (runtimeZone == null)
                    {
                        runtimeZone = child.gameObject.AddComponent<BuildingEnemySpawnZone>();
                    }

                    runtimeZone.enabled = true;
                    runtimeZone.ConfigureRuntimeBuildingZone(
                        child.name,
                        minRes,
                        maxRes,
                        RuntimeResidentialEnemyIdBase + occupiedResidentialCount * 10,
                        _walkerPrefab,
                        _runnerPrefab,
                        zoneList,
                        isResidentialArchetype: true,
                        howlerPrefab: _howlerPrefab,
                        riotPrefab: _riotPrefab,
                        crawlerPrefab: _crawlerPrefab,
                        bruiserPrefab: _bruiserPrefab,
                        walkerMaleAPrefab: _walkerMaleAPrefab,
                        walkerFemaleAPrefab: _walkerFemaleAPrefab,
                        walkerMaleBPrefab: _walkerMaleBPrefab,
                        runnerMalePrefab: _runnerMalePrefab,
                        runnerFemalePrefab: _runnerFemalePrefab);
                    runtimeZone.ApplyLivingWorldConfig(_livingWorldConfig, isResidentialArchetype: true, _worldSizeMeters, isBakedResidential: false, isNight: IsCurrentRaidNight);
                    _runtimeResidentialZones.Add(runtimeZone);
                    _runtimeResidentialZonesByBuilding[child] = runtimeZone;
                    _zoneDiscoveryBuffer.Add(runtimeZone);
                    occupiedResidentialCount++;
                }
            }
            else if (_runtimeResidentialZonesByBuilding.Count > 0)
            {
                RemoveAllRuntimeResidentialZones();
            }

            DiscoveredResidentialZoneCount = residentialEvaluatedCount;
            OccupiedResidentialZoneCount = occupiedResidentialCount;
            _poiZones = _zoneDiscoveryBuffer.ToArray();
            RefreshFixedPoiAnchors(outpostBuildingId);
        }

        public bool TryGetFixedPoiAnchor(string poiId, out FixedPoiWorldAnchor anchor)
        {
            string normalized = ContractService.NormalizePoiId(poiId);
            if (string.IsNullOrEmpty(normalized))
            {
                anchor = default;
                return false;
            }

            if (_fixedPoiAnchors.Count == 0)
            {
                RefreshFixedPoiAnchors();
            }

            if (_fixedPoiAnchorIndexById.TryGetValue(normalized, out int idx) &&
                idx >= 0 && idx < _fixedPoiAnchors.Count)
            {
                anchor = _fixedPoiAnchors[idx];
                return true;
            }

            anchor = default;
            return false;
        }

        public void RefreshFixedPoiAnchors(string excludeOutpostBuildingId = null)
        {
            _fixedPoiAnchors.Clear();
            _fixedPoiAnchorIndexById.Clear();
            _fixedPoiSeenIdsScratch.Clear();

            string outpostBuildingId = excludeOutpostBuildingId != null
                ? excludeOutpostBuildingId
                : (_outpostRuntime != null && _outpostRuntime.HasActiveOutpost ? _outpostRuntime.ActiveBuildingId : string.Empty);

            GameObject walkableRootGo = GameObject.Find("WalkableNeighborhood");
            Transform walkableRoot = walkableRootGo != null ? walkableRootGo.transform : null;
            BuildingEnemySpawnZone[] zones = FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Exclude);
            for (int i = 0; i < zones.Length; i++)
            {
                BuildingEnemySpawnZone z = zones[i];
                if (z == null || _runtimeResidentialZones.Contains(z) || string.IsNullOrWhiteSpace(z.BuildingId))
                {
                    continue;
                }

                if (IsResidentialBuildingTransform(z.transform, z.BuildingId, walkableRoot))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(outpostBuildingId) &&
                    (string.Equals(z.BuildingId, outpostBuildingId, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(z.gameObject.name, outpostBuildingId, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                string normalizedPoiId = ContractService.NormalizePoiId(z.BuildingId);
                if (string.IsNullOrEmpty(normalizedPoiId) || !_fixedPoiSeenIdsScratch.Add(normalizedPoiId))
                {
                    continue;
                }

                float radius = ComputeFixedPoiTriggerRadiusMeters(z.transform);
                string displayName = FormatPoiDisplayNameFallback(normalizedPoiId);
                int idx = _fixedPoiAnchors.Count;
                _fixedPoiAnchors.Add(new FixedPoiWorldAnchor(
                    normalizedPoiId,
                    z.BuildingId,
                    displayName,
                    z.ZoneCenterWorld,
                    radius));
                _fixedPoiAnchorIndexById[normalizedPoiId] = idx;
            }
        }

        private static float ComputeFixedPoiTriggerRadiusMeters(Transform root)
        {
            if (root == null)
            {
                return 18f;
            }

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(includeInactive: false);
            bool hasBounds = false;
            Bounds combined = default;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || !r.enabled)
                {
                    continue;
                }

                if (!hasBounds)
                {
                    combined = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(r.bounds);
                }
            }

            if (!hasBounds)
            {
                return 18f;
            }

            float maxExtentXz = Mathf.Max(combined.extents.x, combined.extents.z);
            return Mathf.Clamp(maxExtentXz + 4f, 16f, 22f);
        }

        private static string FormatPoiDisplayNameFallback(string normalizedPoiId)
        {
            if (string.IsNullOrWhiteSpace(normalizedPoiId))
            {
                return "POI";
            }

            string trimmed = normalizedPoiId.Trim();
            if (trimmed.StartsWith("poi_", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(4);
            }

            string[] parts = trimmed.Split(new[] { '_' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                if (part.Length > 0)
                {
                    parts[i] = char.ToUpper(part[0], CultureInfo.InvariantCulture) + part.Substring(1);
                }
            }

            return string.Join(" ", parts);
        }

        private void PruneNullRuntimeResidentialZones()
        {
            _staleResidentialKeysBuffer.Clear();
            foreach (KeyValuePair<Transform, BuildingEnemySpawnZone> kvp in _runtimeResidentialZonesByBuilding)
            {
                if (kvp.Key == null || kvp.Value == null)
                {
                    _staleResidentialKeysBuffer.Add(kvp.Key);
                }
            }

            for (int i = 0; i < _staleResidentialKeysBuffer.Count; i++)
            {
                Transform key = _staleResidentialKeysBuffer[i];
                if (_runtimeResidentialZonesByBuilding.TryGetValue(key, out BuildingEnemySpawnZone val) && val != null)
                {
                    _runtimeResidentialZones.Remove(val);
                }

                _runtimeResidentialZonesByBuilding.Remove(key);
            }

            _staleResidentialKeysBuffer.Clear();
            _runtimeResidentialZones.RemoveWhere(IsNullZone);
        }

        private static bool IsNullZone(BuildingEnemySpawnZone zone) => zone == null;

        private void RemoveRuntimeResidentialZone(Transform buildingRoot, BuildingEnemySpawnZone runtimeZone)
        {
            if (runtimeZone != null)
            {
                runtimeZone.ResetStreamingForNewRaid();
                runtimeZone.enabled = false;
                _runtimeResidentialZones.Remove(runtimeZone);
                Destroy(runtimeZone);
            }

            if (buildingRoot != null)
            {
                _runtimeResidentialZonesByBuilding.Remove(buildingRoot);
            }
        }

        private void RemoveAllRuntimeResidentialZones()
        {
            _staleResidentialKeysBuffer.Clear();
            foreach (KeyValuePair<Transform, BuildingEnemySpawnZone> kvp in _runtimeResidentialZonesByBuilding)
            {
                _staleResidentialKeysBuffer.Add(kvp.Key);
            }

            for (int i = 0; i < _staleResidentialKeysBuffer.Count; i++)
            {
                Transform key = _staleResidentialKeysBuffer[i];
                if (_runtimeResidentialZonesByBuilding.TryGetValue(key, out BuildingEnemySpawnZone zone))
                {
                    RemoveRuntimeResidentialZone(key, zone);
                }
            }

            _staleResidentialKeysBuffer.Clear();
            _runtimeResidentialZones.Clear();
        }

        private static bool IsResidentialBuildingTransform(Transform t, string buildingId, Transform walkableRoot)
        {
            if (walkableRoot != null && t.IsChildOf(walkableRoot))
            {
                return true;
            }

            string name = t.name;
            if (name.IndexOf("arch_", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.StartsWith("Walkable_", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return !string.IsNullOrEmpty(buildingId) &&
                   buildingId.IndexOf("arch_", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void CollectIndoorFloorSpawnPoints(Transform buildingRoot, List<Vector3> results)
        {
            results.Clear();
            _floorScanBuffer.Clear();
            buildingRoot.GetComponentsInChildren(includeInactive: false, _floorScanBuffer);

            const int MaxPoints = 12;
            const float MinSpacingSq = 1.44f;
            for (int i = 0; i < _floorScanBuffer.Count && results.Count < MaxPoints; i++)
            {
                Collider col = _floorScanBuffer[i];
                if (col == null || col.isTrigger || !IsValidIndoorFloorCollider(col))
                {
                    continue;
                }

                Bounds b = col.bounds;
                float insetX = Mathf.Min(0.70f, b.extents.x * 0.35f);
                float insetZ = Mathf.Min(0.70f, b.extents.z * 0.35f);
                float sampleY = b.max.y + 0.08f;

                int colsX = b.size.x >= 4.2f ? 3 : (b.size.x >= 2.2f ? 2 : 1);
                int colsZ = b.size.z >= 4.2f ? 3 : (b.size.z >= 2.2f ? 2 : 1);

                for (int ix = 0; ix < colsX && results.Count < MaxPoints; ix++)
                {
                    float tx = colsX == 1 ? 0.5f : (float)ix / (colsX - 1);
                    float px = Mathf.Lerp(b.min.x + insetX, b.max.x - insetX, tx);
                    for (int iz = 0; iz < colsZ && results.Count < MaxPoints; iz++)
                    {
                        float tz = colsZ == 1 ? 0.5f : (float)iz / (colsZ - 1);
                        float pz = Mathf.Lerp(b.min.z + insetZ, b.max.z - insetZ, tz);
                        Vector3 probe = new Vector3(px, sampleY, pz);

                        if (!NavMesh.SamplePosition(probe, out NavMeshHit hit, 1.1f, NavMesh.AllAreas))
                        {
                            continue;
                        }

                        if (Mathf.Abs(hit.position.y - b.max.y) > 0.35f)
                        {
                            continue;
                        }

                        bool tooClose = false;
                        for (int r = 0; r < results.Count; r++)
                        {
                            Vector3 delta = results[r] - hit.position;
                            if (delta.x * delta.x + delta.z * delta.z < MinSpacingSq && Mathf.Abs(delta.y) < 0.8f)
                            {
                                tooClose = true;
                                break;
                            }
                        }

                        if (!tooClose)
                        {
                            results.Add(hit.position);
                        }
                    }
                }
            }
        }

        private void InitializeExfilGuardGroups()
        {
            _exfilGroups.Clear();
            if (_livingWorldConfig == null || !_livingWorldConfig.Enabled)
            {
                return;
            }

            ExtractionZoneBehaviour[] exfils = FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Exclude);
            if (exfils == null || exfils.Length == 0)
            {
                return;
            }

            Array.Sort(exfils, CompareExfilsDeterministically);
            for (int i = 0; i < exfils.Length; i++)
            {
                ExtractionZoneBehaviour z = exfils[i];
                if (z == null)
                {
                    continue;
                }

                Vector3 c = z.transform.position;
                bool isLoud = z.ZoneType == ExtractionZoneType.LoudEarly;
                string exfilId = $"{z.gameObject.name}_{i:D2}";
                List<LivingWorldSpawnSpec> planned = ExfilPopulationPlanner.PlanExfilGuards(
                    exfilId,
                    new SimVector3(c.x, c.y, c.z),
                    isLoud,
                    _worldSizeMeters,
                    _raidSeed ^ (i * 4099 + 31),
                    _livingWorldConfig,
                    isNight: IsCurrentRaidNight);

                var group = new ExfilGuardGroupState
                {
                    ExfilId = exfilId,
                    Zone = z,
                    Center = c,
                    IsLoud = isLoud,
                    IsMaterialized = false,
                    EnemyIdBase = ExfilGuardEnemyIdBase + i * 32,
                    PlannedSpecs = planned,
                    AliveFlags = new bool[planned.Count]
                };

                for (int s = 0; s < group.AliveFlags.Length; s++)
                {
                    group.AliveFlags[s] = true;
                }

                _exfilGroups.Add(group);
            }
        }

        private static int CompareExfilsDeterministically(ExtractionZoneBehaviour a, ExtractionZoneBehaviour b)
        {
            if (ReferenceEquals(a, b)) return 0;
            if (a == null) return 1;
            if (b == null) return -1;
            Vector3 pa = a.transform.position;
            Vector3 pb = b.transform.position;
            int cmp = Mathf.RoundToInt(pa.x * 10f).CompareTo(Mathf.RoundToInt(pb.x * 10f));
            if (cmp != 0) return cmp;
            cmp = Mathf.RoundToInt(pa.z * 10f).CompareTo(Mathf.RoundToInt(pb.z * 10f));
            if (cmp != 0) return cmp;
            return string.CompareOrdinal(a.gameObject.name, b.gameObject.name);
        }

        private void EvaluateExfilStreaming(RaidGameCoordinator coordinator)
        {
            if (_exfilGroups.Count == 0 || _livingWorldConfig == null || !_livingWorldConfig.Enabled)
            {
                return;
            }

            RefreshRaiderPositionsBuffer(coordinator);
            float actSq = ExfilActivateRadiusMeters * ExfilActivateRadiusMeters;
            float deactSq = ExfilDeactivateRadiusMeters * ExfilDeactivateRadiusMeters;

            // Pass 1: dematerialize distant exfil guard belts (including partially materialized belts) first so their
            // slots under HardActiveZombieCap are immediately available before materializing newly approached exfil zones.
            for (int i = 0; i < _exfilGroups.Count; i++)
            {
                ExfilGuardGroupState group = _exfilGroups[i];
                if ((group.IsMaterialized || group.ActiveZombies.Count > 0) && ComputeNearestSquadDistanceSqXZ(group.Center) > deactSq)
                {
                    DematerializeExfilGroup(group, coordinator);
                }
            }

            // Pass 2: materialize nearby exfil guard belts (or restore missing slots if a partial dematerialization was reversed).
            for (int i = 0; i < _exfilGroups.Count; i++)
            {
                ExfilGuardGroupState group = _exfilGroups[i];
                if ((!group.IsMaterialized || group.IsDematerializing) && ComputeNearestSquadDistanceSqXZ(group.Center) <= actSq)
                {
                    group.IsDematerializing = false;
                    MaterializeExfilGroup(group, coordinator);
                }
            }
        }

        private void MaterializeExfilGroup(ExfilGuardGroupState group, RaidGameCoordinator coordinator)
        {
            if (!HasAnyZombiePrefab())
            {
                group.IsMaterialized = true;
                return;
            }

            float minBound = _worldSizeMeters >= 60f ? 18f : 0f;
            float maxBound = _worldSizeMeters >= 60f ? Math.Max(minBound + 2f, _worldSizeMeters - 18f) : 0f;
            float guardRoamRadius = group.IsLoud ? 46f : 42f;
            var guardRoam = new RoamBehaviorConfig(
                enabled: true,
                roamRadiusMeters: guardRoamRadius,
                minStepMeters: 8f,
                maxStepMeters: 22f,
                minPauseSeconds: _livingWorldConfig.RoamMinPauseSeconds,
                maxPauseSeconds: _livingWorldConfig.RoamMaxPauseSeconds,
                reanchorAfterAlert: true,
                worldMinBoundMeters: minBound,
                worldMaxBoundMeters: maxBound);

            int alivePlannedCount = 0;
            for (int slot = 0; slot < group.AliveFlags.Length; slot++)
            {
                if (group.AliveFlags[slot] && !HasActiveExfilZombieForSlot(group, slot))
                {
                    alivePlannedCount++;
                }
            }

            int activeCount = CountTotalLivingActiveZombies(coordinator);
            int neededRoom = (activeCount + alivePlannedCount) - _livingWorldConfig.HardActiveZombieCap;
            if (neededRoom > 0)
            {
                RecycleFarthestCalmOutdoorRoamers(neededRoom, coordinator);
                activeCount = CountTotalLivingActiveZombies(coordinator);
            }

            // MS2-01: Guarantee a minimum exfil guard presence even if uncapped building zones + Issue #211
            // despawn-protected roamers pushed activeCount to HardActiveZombieCap, while respecting Issue #211.
            int guaranteedMinGuards = Math.Min(group.PlannedSpecs.Count, group.IsLoud ? 6 : 4);
            int spawnedThisPass = 0;
            for (int slot = 0; slot < group.PlannedSpecs.Count; slot++)
            {
                if (!group.AliveFlags[slot] || HasActiveExfilZombieForSlot(group, slot))
                {
                    continue;
                }

                bool belowGuaranteedFloor = group.ActiveZombies.Count < guaranteedMinGuards;
                if (!belowGuaranteedFloor && activeCount >= _livingWorldConfig.HardActiveZombieCap)
                {
                    continue;
                }

                LivingWorldSpawnSpec spec = group.PlannedSpecs[slot];
                Vector3 desired = new Vector3(spec.Position.X, spec.Position.Y, spec.Position.Z);
                if (!TryResolveValidOutdoorPosition(desired, null, 0f, out Vector3 validPos))
                {
                    float minR = group.IsLoud ? _livingWorldConfig.LoudExfilGuardMinRadiusMeters : _livingWorldConfig.QuietExfilGuardMinRadiusMeters;
                    float maxR = group.IsLoud ? _livingWorldConfig.LoudExfilGuardMaxRadiusMeters : _livingWorldConfig.QuietExfilGuardMaxRadiusMeters;
                    if (!TryResolveValidOutdoorPositionNearExfil(group.Center, minR, maxR, slot * 7 + group.EnemyIdBase, out validPos))
                    {
                        continue;
                    }
                }

                ZombieEnemyController ctrl = RentPooledZombie(
                    spec.Archetype,
                    validPos,
                    Quaternion.Euler(0f, spec.YawDegrees, 0f),
                    group.EnemyIdBase + slot,
                    guardRoam,
                    coordinator,
                    isPooledOutdoorRoamer: false,
                    spawnContext: ZombieSpawnContext.CheckpointOrExfil);
                if (ctrl == null)
                {
                    continue;
                }

                group.ActiveZombies.Add(ctrl);
                group.ActiveSlots.Add(slot);
                _activeExfilGuardZombies.Add(ctrl);
                activeCount++;
                spawnedThisPass++;
            }

            // MS2-01: Only consider the exfil belt fully materialized once all alive planned slots are active
            // (or none remain), so cap-deferred slots backfill on subsequent ticks once cap headroom returns.
            int remainingUnspawnedAlive = 0;
            for (int slot = 0; slot < group.AliveFlags.Length; slot++)
            {
                if (group.AliveFlags[slot] && !HasActiveExfilZombieForSlot(group, slot))
                {
                    remainingUnspawnedAlive++;
                }
            }
            group.IsMaterialized = remainingUnspawnedAlive == 0 || (spawnedThisPass == 0 && group.ActiveZombies.Count > 0 && activeCount < _livingWorldConfig.HardActiveZombieCap);
        }

        private void DematerializeExfilGroup(ExfilGuardGroupState group, RaidGameCoordinator coordinator)
        {
            for (int i = group.ActiveZombies.Count - 1; i >= 0; i--)
            {
                ZombieEnemyController ctrl = group.ActiveZombies[i];
                int slot = group.ActiveSlots[i];
                if (ctrl == null)
                {
                    group.ActiveZombies.RemoveAt(i);
                    group.ActiveSlots.RemoveAt(i);
                    continue;
                }

                if (ctrl.IsAlive)
                {
                    // Issue #211: Keep chasing/investigating, nearby, or player-visible exfil guards alive until safely out of view/range.
                    if (ShouldProtectZombieFromDespawn(ctrl))
                    {
                        continue;
                    }
                }
                else
                {
                    if (slot >= 0 && slot < group.AliveFlags.Length)
                    {
                        group.AliveFlags[slot] = false;
                    }

                    if (!CanRecycleDeadZombie(ctrl))
                    {
                        continue;
                    }
                }

                _activeExfilGuardZombies.Remove(ctrl);
                ReturnPooledZombie(ctrl, coordinator);
                group.ActiveZombies.RemoveAt(i);
                group.ActiveSlots.RemoveAt(i);
            }

            if (group.ActiveZombies.Count == 0)
            {
                group.IsMaterialized = false;
                group.IsDematerializing = false;
            }
            else
            {
                group.IsMaterialized = true;
                group.IsDematerializing = true;
            }
        }

        private void TickWanderingHordes(float deltaSeconds, RaidGameCoordinator coordinator)
        {
            if (_wanderingHordeDirector == null || _livingWorldConfig == null || !_livingWorldConfig.Enabled)
            {
                return;
            }

            WanderingHordeTickUpdate update = _wanderingHordeDirector.Tick(deltaSeconds, _playerPosBuffer);
            for (int i = 0; i < update.DeactivatedPackIndices.Count; i++)
            {
                DematerializeWanderingPack(update.DeactivatedPackIndices[i], coordinator);
            }

            SweepDetachedWanderingPackZombies(coordinator);

            for (int i = 0; i < update.ActivatedPackIndices.Count; i++)
            {
                MaterializeWanderingPack(_wanderingHordeDirector.GetPack(update.ActivatedPackIndices[i]), coordinator);
            }
        }

        private void MaterializeWanderingPack(WanderingHordePackState pack, RaidGameCoordinator coordinator)
        {
            if (pack == null || pack.AliveMemberCount <= 0 || !HasAnyZombiePrefab())
            {
                return;
            }

            RefreshRaiderPositionsBuffer(coordinator);
            RoamBehaviorConfig packRoam = BuildOutdoorRoamConfig(_livingWorldConfig);
            Vector3 rallyWorld = ResolveOutdoorGroundPoint(pack.RallyPoint.X, pack.RallyPoint.Z, pack.RallyPoint.Y);
            int missingAliveCount = 0;
            for (int slot = 0; slot < pack.TotalMemberCount; slot++)
            {
                if (pack.IsMemberAlive(slot) && !HasActiveWanderingZombieForSlot(pack.PackIndex, slot))
                {
                    missingAliveCount++;
                }
            }

            int activeCount = CountTotalLivingActiveZombies(coordinator);
            int neededRoom = (activeCount + missingAliveCount) - _livingWorldConfig.HardActiveZombieCap;
            if (neededRoom > 0)
            {
                RecycleFarthestCalmOutdoorRoamers(neededRoom, coordinator);
                activeCount = CountTotalLivingActiveZombies(coordinator);
            }

            for (int slot = 0; slot < pack.TotalMemberCount; slot++)
            {
                if (!pack.IsMemberAlive(slot) || HasActiveWanderingZombieForSlot(pack.PackIndex, slot) || activeCount >= _livingWorldConfig.HardActiveZombieCap)
                {
                    continue;
                }

                SimVector3 simPos = pack.GetMemberWorldPosition(slot, _worldSizeMeters);
                Vector3 desired = new Vector3(simPos.X, simPos.Y, simPos.Z);
                if (!TryResolveValidOutdoorPosition(desired, _playerPosBuffer, 18f, out Vector3 validPos))
                {
                    if (!TryResolveValidOutdoorPosition(rallyWorld, _playerPosBuffer, 18f, out validPos))
                    {
                        continue;
                    }
                }

                ZombieEnemyController ctrl = RentPooledZombie(
                    pack.GetMemberArchetype(slot),
                    validPos,
                    Quaternion.Euler(0f, pack.FacingYawDegrees, 0f),
                    WanderingHordeEnemyIdBase + pack.PackIndex * 32 + slot,
                    packRoam,
                    coordinator,
                    isPooledOutdoorRoamer: false,
                    wanderingPackIndex: pack.PackIndex,
                    wanderingMemberSlot: slot,
                    spawnContext: ZombieSpawnContext.WanderingHorde);
                if (ctrl == null)
                {
                    continue;
                }

                ctrl.WanderingPackMemberDied -= HandleWanderingPackMemberDied;
                ctrl.WanderingPackMemberDied += HandleWanderingPackMemberDied;
                ctrl.SetHordeMarchTarget(rallyWorld);
                _activeWanderingHordeZombies.Add(ctrl);
                activeCount++;
            }
        }

        private void DematerializeWanderingPack(int packIndex, RaidGameCoordinator coordinator)
        {
            for (int i = _activeWanderingHordeZombies.Count - 1; i >= 0; i--)
            {
                ZombieEnemyController ctrl = _activeWanderingHordeZombies[i];
                if (ctrl == null)
                {
                    _activeWanderingHordeZombies.RemoveAt(i);
                    continue;
                }

                if (ctrl.WanderingPackIndex == packIndex)
                {
                    if (ctrl.IsAlive)
                    {
                        // Issue #211: Never despawn an alerted/investigating, nearby, or visible pack member.
                        if (ShouldProtectZombieFromDespawn(ctrl))
                        {
                            ctrl.ClearHordeMarchTarget();
                            continue;
                        }
                    }
                    else if (!CanRecycleDeadZombie(ctrl))
                    {
                        continue;
                    }

                    _activeWanderingHordeZombies.RemoveAt(i);
                    ReturnPooledZombie(ctrl, coordinator);
                }
            }
        }

        private void SweepDetachedWanderingPackZombies(RaidGameCoordinator coordinator)
        {
            if (_wanderingHordeDirector == null)
            {
                return;
            }

            for (int i = _activeWanderingHordeZombies.Count - 1; i >= 0; i--)
            {
                ZombieEnemyController ctrl = _activeWanderingHordeZombies[i];
                if (ctrl == null)
                {
                    _activeWanderingHordeZombies.RemoveAt(i);
                    continue;
                }

                int packIdx = ctrl.WanderingPackIndex;
                if (packIdx < 0 || packIdx >= _wanderingHordeDirector.PackCount || _wanderingHordeDirector.GetPack(packIdx).IsActive)
                {
                    continue;
                }

                if (ctrl.IsAlive)
                {
                    if (ShouldProtectZombieFromDespawn(ctrl))
                    {
                        continue;
                    }
                }
                else if (!CanRecycleDeadZombie(ctrl))
                {
                    continue;
                }

                _activeWanderingHordeZombies.RemoveAt(i);
                ReturnPooledZombie(ctrl, coordinator);
            }
        }

        private static bool HasActiveExfilZombieForSlot(ExfilGuardGroupState group, int slot)
        {
            for (int i = 0; i < group.ActiveSlots.Count; i++)
            {
                if (group.ActiveSlots[i] == slot && group.ActiveZombies[i] != null)
                {
                    return true;
                }
            }

            return false;
        }

        private bool HasActiveWanderingZombieForSlot(int packIndex, int slot)
        {
            for (int i = 0; i < _activeWanderingHordeZombies.Count; i++)
            {
                ZombieEnemyController z = _activeWanderingHordeZombies[i];
                if (z != null && z.WanderingPackIndex == packIndex && z.WanderingMemberSlot == slot)
                {
                    return true;
                }
            }

            return false;
        }

        private void SyncActiveHordeMarchTargets()
        {
            if (_wanderingHordeDirector == null)
            {
                return;
            }

            for (int i = _activeWanderingHordeZombies.Count - 1; i >= 0; i--)
            {
                ZombieEnemyController ctrl = _activeWanderingHordeZombies[i];
                if (ctrl == null)
                {
                    _activeWanderingHordeZombies.RemoveAt(i);
                    continue;
                }

                if (!ctrl.IsAlive || !ctrl.gameObject.activeInHierarchy)
                {
                    continue;
                }

                int packIdx = ctrl.WanderingPackIndex;
                if (packIdx < 0 || packIdx >= _wanderingHordeDirector.PackCount)
                {
                    continue;
                }

                WanderingHordePackState pack = _wanderingHordeDirector.GetPack(packIdx);
                if (!pack.IsActive)
                {
                    ctrl.ClearHordeMarchTarget();
                    continue;
                }

                Vector3 rallyWorld = ResolveOutdoorGroundPoint(pack.RallyPoint.X, pack.RallyPoint.Z, pack.RallyPoint.Y);
                ctrl.SetHordeMarchTarget(rallyWorld);
            }
        }

        private void HandleWanderingPackMemberDied(ZombieEnemyController zombie, int packIndex, int memberSlotIndex)
        {
            _wanderingHordeDirector?.MarkPackMemberDead(packIndex, memberSlotIndex);
        }

        private void EvaluateOutdoorRoamerRing(RaidGameCoordinator coordinator)
        {
            if (_livingWorldConfig == null || !_livingWorldConfig.Enabled || _playerPosBuffer.Count == 0)
            {
                return;
            }

            if (!HasAnyZombiePrefab())
            {
                return;
            }

            RefreshRaiderPositionsBuffer(coordinator);
            FillPlayerForwardBuffer(coordinator);
            if (_playerPosBuffer.Count == 0)
            {
                return;
            }
            float viewGuardDist = Math.Max(OutdoorRoamerRingPlanner.DefaultVisibleRecycleGuardMeters, _livingWorldConfig.OutdoorRecycleDistanceMeters + 77.0f);
            _outdoorSnapshotBuffer.Clear();
            for (int i = _activeOutdoorRoamers.Count - 1; i >= 0; i--)
            {
                ZombieEnemyController ctrl = _activeOutdoorRoamers[i];
                if (ctrl == null)
                {
                    _activeOutdoorRoamers.RemoveAt(i);
                    continue;
                }

                if (!ctrl.IsAlive || !ctrl.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Vector3 p = ctrl.transform.position;
                var simPos = new SimVector3(p.x, p.y, p.z);
                bool isAlerted = ctrl.IsAlertedOrEngaged;
                float checkViewDist = isAlerted
                    ? Math.Max(OutdoorRoamerRingPlanner.DefaultAlertedVisibleRecycleMeters, _livingWorldConfig.OutdoorRecycleDistanceMeters + 142.0f)
                    : viewGuardDist;
                bool isInView = OutdoorRoamerRingPlanner.IsPointInAnyPlayerView(simPos, _playerPosBuffer, _playerForwardBuffer, checkViewDist);
                _outdoorSnapshotBuffer.Add(new OutdoorRoamerSnapshot(
                    ctrl.EnemyId,
                    simPos,
                    isAlerted,
                    isInView));
            }

            bool isNight = coordinator != null && coordinator.Atmosphere != null && coordinator.Atmosphere.IsNight;
            int totalActive = CountTotalLivingActiveZombies(coordinator);
            _outdoorEvalCounter++;

            OutdoorRoamerRingUpdate update = OutdoorRoamerRingPlanner.PlanRingUpdate(
                _playerPosBuffer,
                _outdoorSnapshotBuffer,
                totalActive,
                _worldSizeMeters,
                isNight,
                unchecked(_raidSeed ^ (int)((uint)_outdoorEvalCounter * 2654435761u)),
                _livingWorldConfig);

            for (int r = 0; r < update.RecycleIds.Count; r++)
            {
                int id = update.RecycleIds[r];
                for (int i = _activeOutdoorRoamers.Count - 1; i >= 0; i--)
                {
                    ZombieEnemyController ctrl = _activeOutdoorRoamers[i];
                    if (ctrl != null && ctrl.EnemyId == id)
                    {
                        _activeOutdoorRoamers.RemoveAt(i);
                        ReturnPooledZombie(ctrl, coordinator);
                        break;
                    }
                }
            }

            RoamBehaviorConfig outdoorRoam = BuildOutdoorRoamConfig(_livingWorldConfig);
            float minSafeBubble = _livingWorldConfig.OutdoorSpawnMinDistanceMeters * 0.90f;
            for (int s = 0; s < update.NewSpawns.Count; s++)
            {
                LivingWorldSpawnSpec spec = update.NewSpawns[s];
                Vector3 desired = new Vector3(spec.Position.X, spec.Position.Y, spec.Position.Z);
                if (!TryResolveValidOutdoorPosition(desired, _playerPosBuffer, minSafeBubble, out Vector3 validPos))
                {
                    continue;
                }

                ZombieEnemyController ctrl = RentPooledZombie(
                    spec.Archetype,
                    validPos,
                    Quaternion.Euler(0f, spec.YawDegrees, 0f),
                    _nextOutdoorEnemyId++,
                    outdoorRoam,
                    coordinator,
                    isPooledOutdoorRoamer: true,
                    spawnContext: ZombieSpawnContext.OutdoorStreet);
                if (ctrl != null)
                {
                    _activeOutdoorRoamers.Add(ctrl);
                }
            }
        }

        private void RecycleStaleDeadDynamicZombies(RaidGameCoordinator coordinator)
        {
            for (int i = _activeOutdoorRoamers.Count - 1; i >= 0; i--)
            {
                ZombieEnemyController ctrl = _activeOutdoorRoamers[i];
                if (ctrl == null)
                {
                    _activeOutdoorRoamers.RemoveAt(i);
                    continue;
                }

                if (!ctrl.IsAlive && CanRecycleDeadZombie(ctrl))
                {
                    _activeOutdoorRoamers.RemoveAt(i);
                    ReturnPooledZombie(ctrl, coordinator);
                }
            }

            for (int i = _activeSurgeZombies.Count - 1; i >= 0; i--)
            {
                ZombieEnemyController ctrl = _activeSurgeZombies[i];
                if (ctrl == null)
                {
                    _activeSurgeZombies.RemoveAt(i);
                    continue;
                }

                if (!ctrl.IsAlive && CanRecycleDeadZombie(ctrl))
                {
                    _activeSurgeZombies.RemoveAt(i);
                    ReturnPooledZombie(ctrl, coordinator);
                }
            }

            for (int i = _activeWanderingHordeZombies.Count - 1; i >= 0; i--)
            {
                ZombieEnemyController ctrl = _activeWanderingHordeZombies[i];
                if (ctrl == null)
                {
                    _activeWanderingHordeZombies.RemoveAt(i);
                    continue;
                }

                if (!ctrl.IsAlive && CanRecycleDeadZombie(ctrl))
                {
                    if (ctrl.WanderingPackIndex >= 0)
                    {
                        _wanderingHordeDirector?.MarkPackMemberDead(ctrl.WanderingPackIndex, ctrl.WanderingMemberSlot);
                    }

                    _activeWanderingHordeZombies.RemoveAt(i);
                    ReturnPooledZombie(ctrl, coordinator);
                }
            }

            for (int g = 0; g < _exfilGroups.Count; g++)
            {
                ExfilGuardGroupState group = _exfilGroups[g];
                for (int i = group.ActiveZombies.Count - 1; i >= 0; i--)
                {
                    ZombieEnemyController ctrl = group.ActiveZombies[i];
                    if (ctrl == null)
                    {
                        group.ActiveZombies.RemoveAt(i);
                        group.ActiveSlots.RemoveAt(i);
                        continue;
                    }

                    if (!ctrl.IsAlive && CanRecycleDeadZombie(ctrl))
                    {
                        int slot = group.ActiveSlots[i];
                        if (slot >= 0 && slot < group.AliveFlags.Length)
                        {
                            group.AliveFlags[slot] = false;
                        }

                        _activeExfilGuardZombies.Remove(ctrl);
                        ReturnPooledZombie(ctrl, coordinator);
                        group.ActiveZombies.RemoveAt(i);
                        group.ActiveSlots.RemoveAt(i);
                    }
                }
            }
        }

        private bool ShouldProtectZombieFromDespawn(ZombieEnemyController ctrl)
        {
            if (ctrl == null || !ctrl.IsAlive || _livingWorldConfig == null)
            {
                return false;
            }

            Vector3 p = ctrl.transform.position;
            return OutdoorRoamerRingPlanner.ShouldProtectActiveZombieFromDespawn(
                new SimVector3(p.x, p.y, p.z),
                ctrl.IsAlertedOrEngaged,
                _playerPosBuffer,
                _playerForwardBuffer,
                _livingWorldConfig.OutdoorRecycleDistanceMeters);
        }

        private bool CanRecycleDeadZombie(ZombieEnemyController ctrl)
        {
            return CorpseGroundingRules.ShouldRecycleDeadCorpse(
                ctrl.DeadCorpseElapsed,
                DeadCorpseRecycleSeconds,
                ComputeNearestSquadDistanceSqXZ(ctrl.transform.position),
                DeadCorpseFarRecycleDistanceMeters);
        }

        private void RecycleFarthestCalmOutdoorRoamers(int count, RaidGameCoordinator coordinator)
        {
            if (count <= 0 || _activeOutdoorRoamers.Count == 0 || _playerPosBuffer.Count == 0)
            {
                return;
            }

            FillPlayerForwardBuffer(coordinator);
            if (_playerPosBuffer.Count == 0)
            {
                return;
            }
            _outdoorSnapshotBuffer.Clear();
            for (int i = 0; i < _activeOutdoorRoamers.Count; i++)
            {
                ZombieEnemyController cand = _activeOutdoorRoamers[i];
                if (cand == null || !cand.IsAlive || !cand.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Vector3 p = cand.transform.position;
                _outdoorSnapshotBuffer.Add(new OutdoorRoamerSnapshot(
                    cand.EnemyId,
                    new SimVector3(p.x, p.y, p.z),
                    cand.IsAlertedOrEngaged));
            }

            // Issue #211: Strictly never recycle alerted, investigating, nearby (< 110m), or player-visible zombies
            // to make room under HardActiveZombieCap; incoming spawns shrink instead.
            OutdoorRoamerRingPlanner.PlanSafeEmergencyRecycles(
                count,
                _playerPosBuffer,
                _playerForwardBuffer,
                _outdoorSnapshotBuffer,
                _recycleIdsBuffer,
                _livingWorldConfig);

            _recycleTempBuffer.Clear();
            for (int r = 0; r < _recycleIdsBuffer.Count; r++)
            {
                int id = _recycleIdsBuffer[r];
                for (int i = _activeOutdoorRoamers.Count - 1; i >= 0; i--)
                {
                    ZombieEnemyController ctrl = _activeOutdoorRoamers[i];
                    if (ctrl != null && ctrl.EnemyId == id)
                    {
                        _activeOutdoorRoamers.RemoveAt(i);
                        _recycleTempBuffer.Add(ctrl);
                        break;
                    }
                }
            }

            for (int i = 0; i < _recycleTempBuffer.Count; i++)
            {
                ReturnPooledZombie(_recycleTempBuffer[i], coordinator);
            }

            _recycleTempBuffer.Clear();
            _recycleIdsBuffer.Clear();
        }

        private ZombieEnemyController RentPooledZombie(
            EnemyArchetype archetype,
            Vector3 spawnPosition,
            Quaternion spawnRotation,
            int enemyId,
            RoamBehaviorConfig roamConfig,
            RaidGameCoordinator coordinator,
            bool isPooledOutdoorRoamer,
            int wanderingPackIndex = -1,
            int wanderingMemberSlot = -1,
            ZombieSpawnContext spawnContext = ZombieSpawnContext.OutdoorStreet)
        {
            LivingWorldConfig cfg = EnsureLivingWorldConfig();
            if (!cfg.IsArchetypeAllowed(archetype))
            {
                archetype = ZombieArchetypeSelector.CoerceToAllowedArchetype(archetype, cfg.AllowedArchetypesMask);
            }

            if (!NavMesh.SamplePosition(spawnPosition, out NavMeshHit navHit, 4.0f, NavMesh.AllAreas))
            {
                return null;
            }

            // Issue #164: Never snap a ground-level spawn up onto an elevated ClarifierBasin rim.
            if (Mathf.Abs(navHit.position.y - spawnPosition.y) > 0.95f ||
                EnemySpawnClearance.IsStandingOnExcludedStructure(navHit.position, null, _clearanceRayHits))
            {
                return null;
            }

            spawnPosition = navHit.position;
            if (EnemySpawnClearance.TryFindSunkenSurfaceCorrection(
                    spawnPosition,
                    null,
                    _clearanceRayHits,
                    out float liftedSurfaceY,
                    minSinkMeters: 0.08f))
            {
                // Issue #129 / #207: If a NavMesh patch dips under a PavedZone/concrete slab, prefer an upper NavMesh patch;
                // otherwise keep spawnPosition on the NavMesh and let ResetForNewRaid apply baseOffset without invalid-NavMesh warnings.
                Vector3 liftedProbe = new Vector3(spawnPosition.x, liftedSurfaceY, spawnPosition.z);
                if (NavMesh.SamplePosition(liftedProbe, out NavMeshHit upperHit, 0.75f, NavMesh.AllAreas) &&
                    Mathf.Abs(upperHit.position.y - liftedSurfaceY) <= 0.18f)
                {
                    spawnPosition = upperHit.position;
                }
            }

            if (!TryResolveObstacleFreeZombieSpawn(spawnPosition, out spawnPosition))
            {
                return null;
            }

            int variantSeed = unchecked(enemyId ^ _raidSeed);
            int variantIndex = ZombieVisualVariantPlanner.SelectVariantIndex(archetype, variantSeed);
            Stack<ZombieEnemyController> pool = GetVariantPool(archetype, variantIndex);
            ZombieEnemyController ctrl = null;
            while (pool.Count > 0 && ctrl == null)
            {
                ctrl = pool.Pop();
            }

            if (ctrl == null)
            {
                GameObject prefab = ResolvePrefabForArchetype(archetype, variantIndex);
                if (prefab == null)
                {
                    return null;
                }

                Transform poolRoot = GetOrCreateLivingWorldPoolContainer();
                GameObject inst = EnemySpawnClearance.InstantiateWithDisabledNavAgent(
                    prefab,
                    spawnPosition,
                    spawnRotation,
                    poolRoot,
                    ref _inactiveSpawnStaging,
                    transform);
                inst.name = $"Pool_{ZombieVisualVariantPlanner.GetPrefabBaseName(archetype, variantIndex)}_{enemyId}";
                ctrl = inst.GetComponent<ZombieEnemyController>();
                if (ctrl == null)
                {
                    Destroy(inst);
                    return null;
                }
            }

            ctrl.RecycleFromPool(
                spawnPosition,
                spawnRotation,
                enemyId,
                roamConfig,
                cfg,
                isPooledOutdoorRoamer,
                wanderingPackIndex,
                wanderingMemberSlot,
                overrideArchetype: archetype,
                spawnContext: spawnContext,
                overrideVariantIndex: variantIndex,
                overrideVariantSeed: variantSeed);
            coordinator?.RegisterDynamicZombie(ctrl);
            return ctrl;
        }

        private void ReturnPooledZombie(ZombieEnemyController ctrl, RaidGameCoordinator coordinator)
        {
            if (ctrl == null)
            {
                return;
            }

            ctrl.WanderingPackMemberDied -= HandleWanderingPackMemberDied;
            coordinator?.UnregisterDynamicZombie(ctrl);
            ctrl.DeactivateToPool();
            GetVariantPool(ctrl.Archetype, ctrl.VariantIndex).Push(ctrl);
        }

        /// <summary>
        /// Issue #109: Rejects/relocates zombie spawn candidates that sit inside a vehicle box, a hollow vehicle
        /// MeshCollider, a closed prop, or on a disconnected vehicle-roof NavMesh island (0-GC NonAlloc probes).
        /// </summary>
        private bool TryResolveObstacleFreeZombieSpawn(Vector3 navPos, out Vector3 clearPos)
        {
            clearPos = navPos;
            if (!EnemySpawnClearance.IsPositionObstructed(
                    navPos,
                    EnemyClearanceMode.SpawnStrict,
                    EnemySpawnClearance.ZombieProbeRadiusMeters,
                    EnemySpawnClearance.DefaultProbeHeightMeters,
                    null,
                    _clearanceOverlapHits,
                    _clearanceRayHits))
            {
                return true;
            }

            return EnemySpawnClearance.TryFindClearPosition(
                navPos,
                ZombieSpawnClearanceSearchRadiusMeters,
                requireNavMesh: true,
                EnemySpawnClearance.ZombieProbeRadiusMeters,
                EnemySpawnClearance.DefaultProbeHeightMeters,
                null,
                _clearanceOverlapHits,
                _clearanceRayHits,
                out clearPos);
        }

        private bool TryResolveValidOutdoorPosition(
            Vector3 desiredPos,
            IReadOnlyList<SimVector3> squadPositions,
            float minPlayerDistanceMeters,
            out Vector3 validPos)
        {
            validPos = desiredPos;
            float edgeMargin = _worldSizeMeters >= 60f ? 18f : 2f;
            float maxBound = _worldSizeMeters >= 60f ? Math.Max(edgeMargin + 2f, _worldSizeMeters - edgeMargin) : 600f;
            float px = Mathf.Clamp(desiredPos.x, edgeMargin, maxBound);
            float pz = Mathf.Clamp(desiredPos.z, edgeMargin, maxBound);

            if (IsTooCloseToSquad(px, pz, squadPositions, minPlayerDistanceMeters))
            {
                return false;
            }

            if (IsTooCloseToRaider(px, pz, MinRaiderSpawnClearanceMeters))
            {
                return false;
            }

            if (IsInsideMainPoiObb(px, pz, 0.75f))
            {
                return false;
            }

            float baseGroundY = ResolveTerrainOrFallbackY(px, pz, desiredPos.y, out bool hasTerrain);
            Vector3 skyOrigin = new Vector3(px, baseGroundY + 45f, pz);
            if (TryFindHighestStaticHit(skyOrigin, 65f, out RaycastHit skyHit))
            {
                if (!IsValidOutdoorGroundCollider(skyHit.collider) || Vector3.Angle(Vector3.up, skyHit.normal) > 30f)
                {
                    return false;
                }

                if (hasTerrain && (skyHit.point.y < baseGroundY - 0.5f || skyHit.point.y > baseGroundY + 1.1f))
                {
                    return false;
                }

                baseGroundY = skyHit.point.y;
            }
            else if (!hasTerrain)
            {
                return false;
            }

            Vector3 probe = new Vector3(px, baseGroundY, pz);
            if (!NavMesh.SamplePosition(probe, out NavMeshHit navHit, 8.0f, NavMesh.AllAreas))
            {
                return false;
            }

            if (navHit.position.y < baseGroundY - 1.25f || navHit.position.y > baseGroundY + 0.85f)
            {
                return false;
            }

            // Issue #129: Never accept a NavMesh point buried underneath a concrete slab / PavedZone at navHit.
            if (EnemySpawnClearance.TryFindSunkenSurfaceCorrection(navHit.position, null, _clearanceRayHits, out _))
            {
                return false;
            }

            // Issue #164: Never spawn outdoor zombies on/over excluded elevated basins (ClarifierBasin_*) or isolated NavMesh islands.
            if (EnemySpawnClearance.IsStandingOnExcludedStructure(navHit.position, null, _clearanceRayHits))
            {
                return false;
            }

            if (!IsOutdoorSpawnReachable(navHit.position, baseGroundY, squadPositions))
            {
                return false;
            }

            if (IsTooCloseToSquad(navHit.position.x, navHit.position.z, squadPositions, minPlayerDistanceMeters))
            {
                return false;
            }

            if (IsTooCloseToRaider(navHit.position.x, navHit.position.z, MinRaiderSpawnClearanceMeters))
            {
                return false;
            }

            float snapDistSq = (navHit.position.x - px) * (navHit.position.x - px) +
                               (navHit.position.z - pz) * (navHit.position.z - pz);
            if (snapDistSq > 2.25f)
            {
                if (IsInsideMainPoiObb(navHit.position.x, navHit.position.z, 0.5f))
                {
                    return false;
                }

                Vector3 snapSky = new Vector3(navHit.position.x, navHit.position.y + 45f, navHit.position.z);
                if (TryFindHighestStaticHit(snapSky, 55f, out RaycastHit snapHit))
                {
                    if (!IsValidOutdoorGroundCollider(snapHit.collider) || Mathf.Abs(snapHit.point.y - navHit.position.y) > 0.9f)
                    {
                        return false;
                    }
                }
            }

            validPos = navHit.position;
            return true;
        }

        /// <summary>
        /// Issue #164: Confirms a dynamic outdoor spawn lies on NavMesh connected via PathComplete to a reachable
        /// ground anchor (nearby player/squad, exfil, or fallback local ground probe outside excluded structures).
        /// Keeps anchor distance bounded (&lt;= 100m) to avoid tiled-NavMesh polygon search limits on 600x600m maps.
        /// </summary>
        private bool IsOutdoorSpawnReachable(
            Vector3 navCandidate,
            float baseGroundY,
            IReadOnlyList<SimVector3> squadPositions)
        {
            _spawnReachabilityPath ??= new NavMeshPath();

            const float MaxLocalAnchorDistSq = 100f * 100f;
            float bestDistSq = MaxLocalAnchorDistSq;
            Vector3 bestAnchor = Vector3.zero;
            bool hasAnchor = false;

            if (squadPositions != null)
            {
                for (int i = 0; i < squadPositions.Count; i++)
                {
                    var p = new Vector3(squadPositions[i].X, squadPositions[i].Y, squadPositions[i].Z);
                    float dx = p.x - navCandidate.x;
                    float dz = p.z - navCandidate.z;
                    float dSq = (dx * dx) + (dz * dz);
                    if (dSq <= 4f || dSq >= bestDistSq)
                    {
                        continue;
                    }

                    if (NavMesh.SamplePosition(p, out NavMeshHit anchorHit, 3.0f, NavMesh.AllAreas) &&
                        !EnemySpawnClearance.IsStandingOnExcludedStructure(anchorHit.position, null, _clearanceRayHits))
                    {
                        bestDistSq = dSq;
                        bestAnchor = anchorHit.position;
                        hasAnchor = true;
                    }
                }
            }

            if (!hasAnchor && _playerSpawns != null)
            {
                for (int i = 0; i < _playerSpawns.Count; i++)
                {
                    Vector3 p = _playerSpawns[i].Position;
                    float dx = p.x - navCandidate.x;
                    float dz = p.z - navCandidate.z;
                    float dSq = (dx * dx) + (dz * dz);
                    if (dSq <= 4f || dSq >= bestDistSq)
                    {
                        continue;
                    }

                    if (NavMesh.SamplePosition(p, out NavMeshHit anchorHit, 3.0f, NavMesh.AllAreas) &&
                        !EnemySpawnClearance.IsStandingOnExcludedStructure(anchorHit.position, null, _clearanceRayHits))
                    {
                        bestDistSq = dSq;
                        bestAnchor = anchorHit.position;
                        hasAnchor = true;
                    }
                }
            }

            if (!hasAnchor && _cachedExfilPositions != null)
            {
                for (int i = 0; i < _cachedExfilPositions.Count; i++)
                {
                    Vector2 ep = _cachedExfilPositions[i];
                    float dx = ep.x - navCandidate.x;
                    float dz = ep.y - navCandidate.z;
                    float dSq = (dx * dx) + (dz * dz);
                    if (dSq <= 4f || dSq >= bestDistSq)
                    {
                        continue;
                    }

                    var epWorld = new Vector3(ep.x, baseGroundY, ep.y);
                    if (NavMesh.SamplePosition(epWorld, out NavMeshHit anchorHit, 3.0f, NavMesh.AllAreas) &&
                        !EnemySpawnClearance.IsStandingOnExcludedStructure(anchorHit.position, null, _clearanceRayHits))
                    {
                        bestDistSq = dSq;
                        bestAnchor = anchorHit.position;
                        hasAnchor = true;
                    }
                }
            }

            if (hasAnchor)
            {
                return EnemySpawnClearance.IsNavMeshReachableFromAnchor(navCandidate, bestAnchor, _spawnReachabilityPath);
            }

            // Fallback when candidate is > 100m from player/spawn/exfil: verify reachability from at least one
            // nearby ground-level probe (20m away, well outside any circular/rectangular basin rim).
            bool foundAnyProbe = false;
            for (int dir = 0; dir < 4; dir++)
            {
                float px = navCandidate.x + (dir == 0 ? 20f : (dir == 1 ? -20f : 0f));
                float pz = navCandidate.z + (dir == 2 ? 20f : (dir == 3 ? -20f : 0f));
                float probeY = ResolveTerrainOrFallbackY(px, pz, baseGroundY, out _);
                var groundProbe = new Vector3(px, probeY, pz);
                if (NavMesh.SamplePosition(groundProbe, out NavMeshHit probeHit, 2.5f, NavMesh.AllAreas) &&
                    Mathf.Abs(probeHit.position.y - probeY) <= 1.0f &&
                    !EnemySpawnClearance.IsStandingOnExcludedStructure(probeHit.position, null, _clearanceRayHits))
                {
                    foundAnyProbe = true;
                    if (EnemySpawnClearance.IsNavMeshReachableFromAnchor(navCandidate, probeHit.position, _spawnReachabilityPath))
                    {
                        return true;
                    }
                }
            }

            return !foundAnyProbe;
        }

        private bool TryResolveValidOutdoorPositionNearExfil(
            Vector3 exfilCenter,
            float minRadius,
            float maxRadius,
            int seedOffset,
            out Vector3 validPos)
        {
            validPos = exfilCenter;
            uint rng = DeterministicRng.MixSeed(_raidSeed, unchecked((uint)(seedOffset + 17) * 0x9E3779B9u));
            for (int attempt = 0; attempt < 8; attempt++)
            {
                double angle = DeterministicRng.NextUnitDouble(ref rng) * Math.PI * 2.0;
                float dist = minRadius + (float)(DeterministicRng.NextUnitDouble(ref rng) * Math.Max(1f, maxRadius - minRadius));
                Vector3 candidate = new Vector3(
                    exfilCenter.x + (float)Math.Cos(angle) * dist,
                    exfilCenter.y,
                    exfilCenter.z + (float)Math.Sin(angle) * dist);
                if (TryResolveValidOutdoorPosition(candidate, null, 0f, out validPos))
                {
                    return true;
                }
            }

            return false;
        }

        private Vector3 ResolveOutdoorGroundPoint(float x, float z, float fallbackY)
        {
            float y = ResolveTerrainOrFallbackY(x, z, fallbackY, out _);
            return new Vector3(x, y, z);
        }

        private static float ResolveTerrainOrFallbackY(float x, float z, float fallbackY, out bool hasTerrain)
        {
            hasTerrain = false;
            Terrain activeTerrain = Terrain.activeTerrain;
            if (activeTerrain != null && activeTerrain.terrainData != null)
            {
                Vector3 tPos = activeTerrain.transform.position;
                Vector3 tSize = activeTerrain.terrainData.size;
                if (x >= tPos.x && x <= tPos.x + tSize.x && z >= tPos.z && z <= tPos.z + tSize.z)
                {
                    hasTerrain = true;
                    return activeTerrain.SampleHeight(new Vector3(x, 0f, z)) + tPos.y;
                }
            }

            return fallbackY;
        }

        private bool IsInsideMainPoiObb(float x, float z, float marginMeters)
        {
            for (int i = 0; i < _cachedPoiObstacleObbs.Count; i++)
            {
                if (_cachedPoiObstacleObbs[i].DistanceToPoint(x, z) < marginMeters)
                {
                    return true;
                }
            }

            return false;
        }

        private void DeactivateLegacyNonOutpostPatrolRaiders(RaidGameCoordinator coordinator)
        {
            RaiderEnemyController[] found = FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Exclude);
            for (int i = 0; i < found.Length; i++)
            {
                RaiderEnemyController r = found[i];
                if (r == null || r.IsOutpostRaider || r.IsDynamicLivingWorldRaider)
                {
                    continue;
                }

                bool isLegacyPatrol = r.gameObject.name.StartsWith("RaiderPatrol_", StringComparison.Ordinal);
                Transform parent = r.transform.parent;
                while (!isLegacyPatrol && parent != null)
                {
                    if (string.Equals(parent.name, "RaiderPatrolEnemies", StringComparison.Ordinal))
                    {
                        isLegacyPatrol = true;
                        break;
                    }

                    parent = parent.parent;
                }

                if (!isLegacyPatrol)
                {
                    continue;
                }

                coordinator?.UnregisterDynamicRaider(r);
                r.gameObject.SetActive(false);
            }
        }

        private void RefreshRaiderPositionsBuffer(RaidGameCoordinator coordinator)
        {
            _cachedRaiderPosBuffer.Clear();
            if (coordinator != null && coordinator.ActiveRaiders != null)
            {
                IReadOnlyList<RaiderEnemyController> raiders = coordinator.ActiveRaiders;
                for (int i = 0; i < raiders.Count; i++)
                {
                    RaiderEnemyController r = raiders[i];
                    if (r != null && r.gameObject.activeInHierarchy && r.IsAlive)
                    {
                        _cachedRaiderPosBuffer.Add(r.transform.position);
                    }
                }

                return;
            }

            RaiderEnemyController[] found = FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Exclude);
            for (int i = 0; i < found.Length; i++)
            {
                RaiderEnemyController r = found[i];
                if (r != null && r.gameObject.activeInHierarchy && r.IsAlive)
                {
                    _cachedRaiderPosBuffer.Add(r.transform.position);
                }
            }
        }

        private bool IsTooCloseToRaider(float x, float z, float minDistanceMeters)
        {
            if (minDistanceMeters <= 0f || _cachedRaiderPosBuffer.Count == 0)
            {
                return false;
            }

            float minSq = minDistanceMeters * minDistanceMeters;
            for (int i = 0; i < _cachedRaiderPosBuffer.Count; i++)
            {
                Vector3 rp = _cachedRaiderPosBuffer[i];
                float dx = x - rp.x;
                float dz = z - rp.z;
                if (dx * dx + dz * dz < minSq)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsTooCloseToSquad(float x, float z, IReadOnlyList<SimVector3> squadPositions, float minDistanceMeters)
        {
            if (squadPositions == null || minDistanceMeters <= 0f)
            {
                return false;
            }

            float minSq = minDistanceMeters * minDistanceMeters;
            for (int i = 0; i < squadPositions.Count; i++)
            {
                float dx = x - squadPositions[i].X;
                float dz = z - squadPositions[i].Z;
                if (dx * dx + dz * dz < minSq)
                {
                    return true;
                }
            }

            return false;
        }

        private float ComputeNearestSquadDistanceSqXZ(Vector3 point)
        {
            float nearestSq = float.MaxValue;
            for (int i = 0; i < _playerPosBuffer.Count; i++)
            {
                float dx = point.x - _playerPosBuffer[i].X;
                float dz = point.z - _playerPosBuffer[i].Z;
                float dSq = dx * dx + dz * dz;
                if (dSq < nearestSq)
                {
                    nearestSq = dSq;
                }
            }

            return nearestSq;
        }

        private void FillPlayerPosBuffer(Vector3 playerPosition, IReadOnlyList<Vector3> allSquadPositions, RaidGameCoordinator coordinator = null)
        {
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

            FillPlayerForwardBuffer(coordinator);
        }

        private RaidAuthorityNetworkState ResolveNetAuth(RaidGameCoordinator coordinator)
        {
            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                return _cachedNetAuth;
            }

            if (coordinator != null)
            {
                RaidAuthorityNetworkState onCoord = coordinator.GetComponent<RaidAuthorityNetworkState>();
                if (onCoord != null)
                {
                    _cachedNetAuth = onCoord;
                    return _cachedNetAuth;
                }
            }

            NetworkManager nm = NetworkManager.Singleton;
            if (nm != null && nm.IsListening)
            {
                _cachedNetAuth = FindAnyObjectByType<RaidAuthorityNetworkState>();
            }

            return _cachedNetAuth;
        }

        private void BroadcastClientToast(RaidGameCoordinator coordinator, string messageDe, float durationSeconds)
        {
            RaidAuthorityNetworkState netAuth = ResolveNetAuth(coordinator);
            if (netAuth == null || !netAuth.IsSpawned || !netAuth.IsServer || netAuth.NetworkManager == null)
            {
                return;
            }

            ulong hostId = netAuth.NetworkManager.LocalClientId;
            IReadOnlyList<ulong> clientIds = netAuth.NetworkManager.ConnectedClientsIds;
            for (int i = 0; i < clientIds.Count; i++)
            {
                if (clientIds[i] != hostId)
                {
                    netAuth.NotifyClientToastClientRpc(
                        messageDe,
                        durationSeconds,
                        netAuth.RpcTarget.Single(clientIds[i], RpcTargetUse.Temp));
                }
            }
        }

        private void FillPlayerForwardBuffer(RaidGameCoordinator coordinator)
        {
            _playerForwardBuffer.Clear();
            RaidGameCoordinator coord = coordinator != null ? coordinator : _cachedCoordinator;
            Transform localPlayerTf = coord != null && coord.PlayerController != null
                ? coord.PlayerController.transform
                : null;
            Vector3 localPlayerPos = localPlayerTf != null ? localPlayerTf.position : Vector3.zero;
            Vector3 localForwardUnity = Vector3.zero;
            SimVector3 localForward = SimVector3.Zero;

            if (localPlayerTf != null)
            {
                if (_cachedMainCamera == null || !_cachedMainCamera.isActiveAndEnabled)
                {
                    _cachedMainCamera = Camera.main;
                }

                Vector3 rawFwd = _cachedMainCamera != null && _cachedMainCamera.isActiveAndEnabled
                    ? _cachedMainCamera.transform.forward
                    : localPlayerTf.forward;
                float lenSq = (rawFwd.x * rawFwd.x) + (rawFwd.z * rawFwd.z);
                if (lenSq > 1e-4f)
                {
                    float inv = 1.0f / Mathf.Sqrt(lenSq);
                    localForwardUnity = new Vector3(rawFwd.x * inv, 0f, rawFwd.z * inv);
                    localForward = new SimVector3(localForwardUnity.x, 0f, localForwardUnity.z);
                }
            }

            RaidAuthorityNetworkState netAuth = ResolveNetAuth(coord);
            if (netAuth != null && netAuth.IsSpawned && netAuth.IsServer)
            {
                bool hostIsActive = coord != null ? coord.IsHostActiveInWorld : (localPlayerTf != null);
                _playerPosUnityBuffer.Clear();
                _playerForwardUnityBuffer.Clear();
                netAuth.GatherActiveSquadPositionsAndForwards(
                    localPlayerPos,
                    localForwardUnity,
                    hostIsActive,
                    _playerPosUnityBuffer,
                    _playerForwardUnityBuffer);

                _playerPosBuffer.Clear();
                int count = Mathf.Min(_playerPosUnityBuffer.Count, _playerForwardUnityBuffer.Count);
                for (int i = 0; i < count; i++)
                {
                    Vector3 pos = _playerPosUnityBuffer[i];
                    Vector3 fwd = _playerForwardUnityBuffer[i];
                    _playerPosBuffer.Add(new SimVector3(pos.x, pos.y, pos.z));
                    float lenSq = (fwd.x * fwd.x) + (fwd.z * fwd.z);
                    if (lenSq > 1e-4f)
                    {
                        float inv = 1.0f / Mathf.Sqrt(lenSq);
                        _playerForwardBuffer.Add(new SimVector3(fwd.x * inv, 0f, fwd.z * inv));
                    }
                    else
                    {
                        _playerForwardBuffer.Add(SimVector3.Zero);
                    }
                }

                return;
            }

            for (int i = 0; i < _playerPosBuffer.Count; i++)
            {
                if (localPlayerTf != null)
                {
                    SimVector3 sp = _playerPosBuffer[i];
                    float dx = sp.X - localPlayerPos.x;
                    float dz = sp.Z - localPlayerPos.z;
                    if ((dx * dx) + (dz * dz) <= 1.0f)
                    {
                        _playerForwardBuffer.Add(localForward);
                        continue;
                    }
                }

                _playerForwardBuffer.Add(SimVector3.Zero);
            }
        }

        private static int CountLivingActive(List<ZombieEnemyController> list)
        {
            int count = 0;
            for (int i = 0; i < list.Count; i++)
            {
                ZombieEnemyController z = list[i];
                if (z != null && z.gameObject.activeInHierarchy && z.IsAlive)
                {
                    count++;
                }
            }

            return count;
        }

        private static int CountTotalLivingActiveZombies(RaidGameCoordinator coordinator)
        {
            if (coordinator == null)
            {
                return 0;
            }

            IReadOnlyList<ZombieEnemyController> all = coordinator.ActiveZombies;
            int count = 0;
            for (int i = 0; i < all.Count; i++)
            {
                ZombieEnemyController z = all[i];
                if (z != null && z.gameObject.activeInHierarchy && z.IsAlive)
                {
                    count++;
                }
            }

            return count;
        }

        private void ClearActiveZombieList(List<ZombieEnemyController> list, RaidGameCoordinator coord)
        {
            for (int i = 0; i < list.Count; i++)
            {
                ZombieEnemyController z = list[i];
                if (z != null)
                {
                    z.WanderingPackMemberDied -= HandleWanderingPackMemberDied;
                    z.enabled = false;
                    z.gameObject.SetActive(false);
                    coord?.UnregisterDynamicZombie(z);
                    Destroy(z.gameObject);
                }
            }

            list.Clear();
        }

        private static void DestroyPoolStack(Stack<ZombieEnemyController> pool, RaidGameCoordinator coord)
        {
            while (pool.Count > 0)
            {
                ZombieEnemyController z = pool.Pop();
                if (z != null)
                {
                    z.enabled = false;
                    z.gameObject.SetActive(false);
                    coord?.UnregisterDynamicZombie(z);
                    Destroy(z.gameObject);
                }
            }
        }

        private RaidGameCoordinator ResolveCoordinator()
        {
            if (_cachedCoordinator == null)
            {
                _cachedCoordinator = FindAnyObjectByType<RaidGameCoordinator>();
            }

            return _cachedCoordinator;
        }

        private Transform GetOrCreateLivingWorldPoolContainer()
        {
            if (_livingWorldPoolContainer != null)
            {
                return _livingWorldPoolContainer;
            }

            Transform existing = transform.Find("LivingWorldPool");
            if (existing != null)
            {
                _livingWorldPoolContainer = existing;
                return _livingWorldPoolContainer;
            }

            var go = new GameObject("LivingWorldPool");
            go.transform.SetParent(transform, false);
            _livingWorldPoolContainer = go.transform;
            return _livingWorldPoolContainer;
        }

        private void PropagateNightStateToZones(bool isNight)
        {
            for (int i = 0; i < _poiZones.Length; i++)
            {
                if (_poiZones[i] != null)
                {
                    _poiZones[i].SetIsNightRaid(isNight);
                }
            }

            if (_outpostRuntime != null && _outpostRuntime.OutpostChest != null)
            {
                _outpostRuntime.OutpostChest.SetIsNightRaid(isNight);
            }
        }

        private void Update()
        {
            if (IsAuthority)
            {
                return;
            }

            RaidGameCoordinator coord = ResolveCoordinator();
            if (coord == null)
            {
                return;
            }

            bool liveIsNight = coord.Atmosphere != null && coord.Atmosphere.IsNight;
            if (liveIsNight != IsCurrentRaidNight)
            {
                IsCurrentRaidNight = liveIsNight;
                _lastAppliedIsNight = liveIsNight;
                if (_outpostRuntime != null && _outpostRuntime.OutpostChest != null)
                {
                    _outpostRuntime.OutpostChest.SetIsNightRaid(liveIsNight);
                }
                _raiderLightBudgetCooldown = 0f;
            }

            _raiderLightBudgetCooldown -= Time.deltaTime;
            if (_raiderLightBudgetCooldown <= 0f)
            {
                _raiderLightBudgetCooldown = RaiderLightBudgetIntervalSeconds;
                Vector3 localPos = coord.PlayerController != null ? coord.PlayerController.transform.position : Vector3.zero;
                FillPlayerPosBuffer(localPos, null);
                UpdateRaiderSpotLightBudget(coord);
            }
        }

        private void UpdateRaiderSpotLightBudget(RaidGameCoordinator coordinator)
        {
            LivingWorldConfig cfg = EnsureLivingWorldConfig();
            int maxSpotLights = Mathf.Max(0, cfg.RaiderMaxSpotLights);
            float nearMaxSq = cfg.AiLodNearMaxMeters * cfg.AiLodNearMaxMeters;

            _raiderLightCandidates.Clear();
            _raiderLightSeenScratch.Clear();
            IReadOnlyList<RaiderEnemyController> raiders = coordinator != null && coordinator.ActiveRaiders != null
                ? coordinator.ActiveRaiders
                : FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Exclude);

            for (int i = 0; i < raiders.Count; i++)
            {
                EvaluateRaiderForSpotLightCandidate(raiders[i], nearMaxSq);
            }

            if (!IsAuthority)
            {
                if (_cachedNetAuth == null)
                {
                    _cachedNetAuth = FindAnyObjectByType<RaidAuthorityNetworkState>();
                }

                if (_cachedNetAuth != null && _cachedNetAuth.ClientDynamicRaiders != null)
                {
                    foreach (RaiderEnemyController dynRaider in _cachedNetAuth.ClientDynamicRaiders.Values)
                    {
                        EvaluateRaiderForSpotLightCandidate(dynRaider, nearMaxSq);
                    }
                }
            }

            // 0-GC insertion sort by distance so the closest living Near-LOD raiders receive real Forward+ SpotLights.
            for (int i = 1; i < _raiderLightCandidates.Count; i++)
            {
                RaiderLightCandidate key = _raiderLightCandidates[i];
                int j = i - 1;
                while (j >= 0 && _raiderLightCandidates[j].DistanceSq > key.DistanceSq)
                {
                    _raiderLightCandidates[j + 1] = _raiderLightCandidates[j];
                    j--;
                }

                _raiderLightCandidates[j + 1] = key;
            }

            int granted = 0;
            for (int i = 0; i < _raiderLightCandidates.Count; i++)
            {
                bool grant = granted < maxSpotLights;
                _raiderLightCandidates[i].Raider.SetFlashlightSpotLightGranted(grant);
                if (grant)
                {
                    granted++;
                }
            }

            _raiderLightSeenScratch.Clear();
            ActiveRaiderSpotLightCount = granted;
        }

        private void EvaluateRaiderForSpotLightCandidate(RaiderEnemyController r, float nearMaxSq)
        {
            if (r == null || !_raiderLightSeenScratch.Add(r))
            {
                return;
            }

            if (!IsCurrentRaidNight || !r.isActiveAndEnabled || !r.IsAlive || !r.IsFlashlightLit)
            {
                r.SetFlashlightSpotLightGranted(false);
                return;
            }

            float distSq = _playerPosBuffer.Count > 0 ? ComputeNearestSquadDistanceSqXZ(r.transform.position) : 0f;
            if (distSq > nearMaxSq)
            {
                r.SetFlashlightSpotLightGranted(false);
                return;
            }

            _raiderLightCandidates.Add(new RaiderLightCandidate
            {
                Raider = r,
                DistanceSq = distSq
            });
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
