using System;
using System.Collections.Generic;
using Unity.AI.Navigation;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    [Serializable]
    public sealed class SerializedRoomSpawnZone
    {
        public string ZoneId = "zone_0";
        public int MinCount = 0;
        public int MaxCount = 2;
        public float WalkerWeight = 0.7f;
        public float RunnerWeight = 0.3f;
        public List<Vector3> CandidateWorldPositions = new List<Vector3>();
    }

    /// <summary>
    /// Host-authoritative dynamic room-based enemy spawner for walkable buildings.
    /// Rolls unpredictable enemy counts, archetypes, and room positions on every raid start
    /// via pure-C# <see cref="DynamicSpawnZonePlanner"/>, while enforcing BUG-029 floor-height,
    /// solid-furniture clearance, and connected-NavMesh path validation (0-GC).
    /// </summary>
    public sealed class BuildingEnemySpawnZone : MonoBehaviour
    {
        private const float MaxFloorHeightDeltaMeters = 0.25f;
        private const float NavMeshSampleRadiusMeters = 0.90f;
        private const float MaxHorizontalSnapMeters = 0.85f;
        private const float FurnitureCapsuleRadiusMeters = 0.32f;
        private const float FurnitureBoundsPaddingMeters = 0.22f;

        [SerializeField] private string _buildingId = "building_linden_apotheke";
        [SerializeField] private int _buildingMinEnemies = 1;
        [SerializeField] private int _buildingMaxEnemies = 4;
        [SerializeField] private int _enemyIdBase = 500;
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
        [SerializeField] private List<SerializedRoomSpawnZone> _zones = new List<SerializedRoomSpawnZone>();

        private readonly GameObject[] _resourcesFallbackPrefabs = new GameObject[9];
        private readonly bool[] _resourcesFallbackAttempted = new bool[9];
        private readonly GameObject[] _baseResourcesFallbackPrefabs = new GameObject[2];
        private readonly bool[] _baseResourcesFallbackAttempted = new bool[2];

        private readonly List<ZombieEnemyController> _spawned = new List<ZombieEnemyController>();
        private readonly Collider[] _overlapBuffer = new Collider[16];
        private readonly RaycastHit[] _clearanceRayBuffer = new RaycastHit[8];
        private readonly List<Collider> _furnitureColliderCache = new List<Collider>(64);
        private readonly List<RoomSpawnZoneSpec> _filteredSimZonesBuffer = new List<RoomSpawnZoneSpec>(16);
        private readonly List<string> _validZoneIdsBuffer = new List<string>(16);
        private readonly List<float> _validZoneFloorYBuffer = new List<float>(16);
        private readonly List<Vector3> _validZoneAnchorBuffer = new List<Vector3>(16);
        private readonly List<List<Vector3>> _validZoneCandidatesPool = new List<List<Vector3>>(16);
        private readonly List<Vector3> _usedSpawnPointsBuffer = new List<Vector3>(16);

        private NavMeshPath _reusablePath;
        private Transform _structureRoot;
        private Transform _interiorPropsRoot;
        private Transform _interiorLootRoot;
        private bool _hierarchyRootsCached;
        private int _notWalkableAreaIndex = -1;
        private int _lastUsedSeed;
        private bool _hasSpawnedOnce;
        private bool _isStreamingActive = true;
        private LivingWorldConfig _livingWorldConfig;
        private bool _isResidentialArchetype;
        private bool _isBakedResidential;
        private bool _isNightRaid;
        private float _worldSizeMeters;

        public string BuildingId => _buildingId;
        public int LastUsedSeed => _lastUsedSeed;
        public bool HasSpawnedOnce => _hasSpawnedOnce;
        public bool IsStreamingActive => _isStreamingActive;
        public bool IsResidentialArchetype => _isResidentialArchetype;
        public bool IsBakedResidential => _isBakedResidential;
        public bool IsNightRaid => _isNightRaid;
        public LivingWorldConfig ActiveLivingWorldConfig => _livingWorldConfig;
        public Vector3 ZoneCenterWorld => transform.position;
        public IReadOnlyList<ZombieEnemyController> SpawnedEnemies => _spawned;
        public IReadOnlyList<SerializedRoomSpawnZone> Zones => _zones;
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

        public void ConfigureRuntimeBuildingZone(
            string buildingId,
            int minEnemies,
            int maxEnemies,
            int enemyIdBase,
            GameObject walkerPrefab,
            GameObject runnerPrefab,
            List<SerializedRoomSpawnZone> zones,
            bool isResidentialArchetype = true,
            GameObject howlerPrefab = null,
            GameObject riotPrefab = null,
            GameObject crawlerPrefab = null,
            GameObject bruiserPrefab = null,
            GameObject walkerMaleAPrefab = null,
            GameObject walkerFemaleAPrefab = null,
            GameObject walkerMaleBPrefab = null,
            GameObject runnerMalePrefab = null,
            GameObject runnerFemalePrefab = null)
        {
            _buildingId = string.IsNullOrWhiteSpace(buildingId) ? gameObject.name : buildingId;
            _buildingMinEnemies = Math.Max(0, minEnemies);
            _buildingMaxEnemies = Math.Max(_buildingMinEnemies, maxEnemies);
            _enemyIdBase = enemyIdBase;
            _walkerPrefab = walkerPrefab;
            _walkerMaleAPrefab = walkerMaleAPrefab;
            _walkerFemaleAPrefab = walkerFemaleAPrefab;
            _walkerMaleBPrefab = walkerMaleBPrefab;
            _runnerPrefab = runnerPrefab;
            _runnerMalePrefab = runnerMalePrefab;
            _runnerFemalePrefab = runnerFemalePrefab;
            _howlerPrefab = howlerPrefab;
            _riotPrefab = riotPrefab;
            _crawlerPrefab = crawlerPrefab;
            _bruiserPrefab = bruiserPrefab;
            _zones = zones ?? new List<SerializedRoomSpawnZone>();
            _isResidentialArchetype = isResidentialArchetype;
            _isBakedResidential = false;
            _hierarchyRootsCached = false;
        }

        public void ApplyLivingWorldConfig(
            LivingWorldConfig config,
            bool isResidentialArchetype,
            float worldSizeMeters,
            bool isBakedResidential = false,
            bool isNight = false)
        {
            _livingWorldConfig = config;
            _isResidentialArchetype = isResidentialArchetype;
            _isBakedResidential = isResidentialArchetype && isBakedResidential;
            _worldSizeMeters = worldSizeMeters;
            _isNightRaid = isNight;
        }

        public void SetIsNightRaid(bool isNight)
        {
            _isNightRaid = isNight;
        }

        public bool IsAuthority
        {
            get
            {
                NetworkManager nm = NetworkManager.Singleton;
                return nm == null || !nm.IsListening || nm.IsServer;
            }
        }

        public int RespawnForNewRaid(int? explicitSeed = null, bool applyLivingWorldPoiBoost = false)
        {
            if (!IsAuthority)
            {
                return 0;
            }

            ClearSpawned();
            RefreshHierarchyAndFurnitureCache();

            int seed = explicitSeed ?? unchecked(Environment.TickCount * 397 ^ Guid.NewGuid().GetHashCode());
            _lastUsedSeed = seed;

            bool useLivingWorld = _livingWorldConfig != null && _livingWorldConfig.Enabled;
            bool scalePoiThisCall = useLivingWorld && !_isResidentialArchetype && applyLivingWorldPoiBoost;
            int effectiveBuildingMin = _buildingMinEnemies;
            int effectiveBuildingMax = _buildingMaxEnemies;
            float poiScaleRatio = 1f;
            float residentialWalkerRatio = -1f;

            if (useLivingWorld)
            {
                if (_isResidentialArchetype)
                {
                    if (_buildingMinEnemies >= 1)
                    {
                        // Baked residential zones (BUG-029) and pre-rolled occupied runtime zones always spawn >= 1 zombie.
                        effectiveBuildingMin = _buildingMinEnemies;
                        effectiveBuildingMax = Math.Max(_buildingMinEnemies, _buildingMaxEnemies);
                        residentialWalkerRatio = _livingWorldConfig.GetEffectiveWalkerRatio(_livingWorldConfig.ResidentialWalkerRatio, _isNightRaid);
                    }
                    else
                    {
                        bool occupied = ResidentialOccupancyPlanner.PlanBuildingSpawnCount(
                            _buildingId,
                            seed,
                            _livingWorldConfig,
                            out int residentialCount,
                            out float walkerRatio,
                            isNight: _isNightRaid);
                        if (!occupied || residentialCount <= 0)
                        {
                            _hasSpawnedOnce = true;
                            _isStreamingActive = true;
                            return 0;
                        }

                        effectiveBuildingMin = residentialCount;
                        effectiveBuildingMax = residentialCount;
                        residentialWalkerRatio = walkerRatio;
                    }
                }
                else if (scalePoiThisCall)
                {
                    ResidentialOccupancyPlanner.ScalePoiBudget(
                        _buildingMinEnemies,
                        _buildingMaxEnemies,
                        _livingWorldConfig,
                        out effectiveBuildingMin,
                        out effectiveBuildingMax,
                        isNight: _isNightRaid);
                    poiScaleRatio = _buildingMaxEnemies > 0
                        ? (float)effectiveBuildingMax / _buildingMaxEnemies
                        : _livingWorldConfig.PoiDensityMultiplier;
                }
            }

            _filteredSimZonesBuffer.Clear();
            _validZoneIdsBuffer.Clear();
            _validZoneFloorYBuffer.Clear();
            _validZoneAnchorBuffer.Clear();
            _usedSpawnPointsBuffer.Clear();

            int activeZoneCount = 0;
            for (int i = 0; i < _zones.Count; i++)
            {
                SerializedRoomSpawnZone sz = _zones[i];
                if (sz == null || sz.CandidateWorldPositions == null || sz.CandidateWorldPositions.Count == 0)
                {
                    continue;
                }

                float roomFloorY = ResolveZoneFloorY(sz.CandidateWorldPositions);
                if (!TryResolveZoneWalkableAnchor(sz.CandidateWorldPositions, roomFloorY, out Vector3 roomAnchor))
                {
                    continue;
                }

                List<Vector3> validFloorPoints = RentZoneCandidatesList(activeZoneCount);
                validFloorPoints.Clear();
                var simPts = new List<SimVector3>(sz.CandidateWorldPositions.Count);

                for (int p = 0; p < sz.CandidateWorldPositions.Count; p++)
                {
                    Vector3 rawPos = sz.CandidateWorldPositions[p];
                    if (TryValidateSpawnCandidate(rawPos, roomFloorY, roomAnchor, requirePathToAnchor: true, out Vector3 cleanPos))
                    {
                        validFloorPoints.Add(cleanPos);
                        simPts.Add(new SimVector3(cleanPos.x, cleanPos.y, cleanPos.z));
                    }
                }

                if (simPts.Count == 0)
                {
                    continue;
                }

                _validZoneIdsBuffer.Add(sz.ZoneId ?? string.Empty);
                _validZoneFloorYBuffer.Add(roomFloorY);
                _validZoneAnchorBuffer.Add(roomAnchor);
                activeZoneCount++;

                int zoneMin = sz.MinCount;
                int zoneMax = sz.MaxCount;
                float walkerWeight = sz.WalkerWeight;
                float runnerWeight = sz.RunnerWeight;

                if (useLivingWorld)
                {
                    if (_isResidentialArchetype)
                    {
                        zoneMin = 0;
                        zoneMax = Math.Min(effectiveBuildingMax, simPts.Count);
                        walkerWeight = residentialWalkerRatio;
                        runnerWeight = Math.Max(0f, 1f - residentialWalkerRatio);
                    }
                    else if (scalePoiThisCall)
                    {
                        int baseZoneMax = Math.Max(sz.MinCount, sz.MaxCount);
                        int scaledZoneMax = baseZoneMax > 0
                            ? Mathf.RoundToInt(baseZoneMax * poiScaleRatio)
                            : 0;
                        zoneMin = Math.Min(sz.MinCount, simPts.Count);
                        zoneMax = Math.Clamp(Math.Max(zoneMin, scaledZoneMax), zoneMin, simPts.Count);
                    }
                }

                _filteredSimZonesBuffer.Add(new RoomSpawnZoneSpec(
                    sz.ZoneId,
                    zoneMin,
                    zoneMax,
                    walkerWeight,
                    runnerWeight,
                    simPts));
            }

            if (_filteredSimZonesBuffer.Count == 0)
            {
                _hasSpawnedOnce = true;
                _isStreamingActive = true;
                return 0;
            }

            var spec = new BuildingSpawnSpec(effectiveBuildingMin, effectiveBuildingMax, _filteredSimZonesBuffer, 0.35f);
            bool useSpecialArchetypes = _livingWorldConfig != null &&
                                        _livingWorldConfig.Enabled &&
                                        _livingWorldConfig.SpecialArchetypesEnabled &&
                                        (applyLivingWorldPoiBoost || _isResidentialArchetype);
            ZombieSpawnContext spawnContext = ZombieVisualVariantPlanner.ClassifyBuildingContext(_buildingId, _isResidentialArchetype);
            EnemyArchetypeMask allowedMask = _livingWorldConfig != null
                ? _livingWorldConfig.AllowedArchetypesMask
                : EnemyArchetypeMask.All;
            List<PlannedEnemySpawn> planned = useSpecialArchetypes
                ? DynamicSpawnZonePlanner.PlanSpawnsWithContext(spec, seed, spawnContext, _livingWorldConfig, isNight: _isNightRaid)
                : DynamicSpawnZonePlanner.PlanSpawns(spec, seed, allowedMask);

            RoamBehaviorConfig indoorRoam = RoamBehaviorConfig.DefaultIndoor;
            if (_worldSizeMeters > 0f)
            {
                indoorRoam = indoorRoam.WithWorldBounds(18f, Math.Max(20f, _worldSizeMeters - 18f));
            }

            RaidGameCoordinator coord = ResolveCoordinator();
            Transform container = GetOrCreateSpawnContainer();
            if (!container.gameObject.activeSelf)
            {
                container.gameObject.SetActive(true);
            }
            for (int i = 0; i < planned.Count; i++)
            {
                PlannedEnemySpawn plan = planned[i];
                EnemyArchetype archetype = plan.Archetype;
                if (_livingWorldConfig != null && !_livingWorldConfig.IsArchetypeAllowed(archetype))
                {
                    archetype = ZombieArchetypeSelector.CoerceToAllowedArchetype(archetype, _livingWorldConfig.AllowedArchetypesMask);
                }

                int variantSeed = unchecked(seed ^ (i * 4099 + 31));
                int variantIndex = ZombieVisualVariantPlanner.SelectVariantIndex(archetype, variantSeed);
                GameObject prefab = ResolvePrefabForArchetype(archetype, variantIndex);
                if (prefab == null)
                {
                    continue;
                }

                int zoneIdx = FindValidatedZoneIndex(plan.ZoneId);
                if (zoneIdx < 0)
                {
                    continue;
                }

                Vector3 desiredPos = new Vector3(plan.Position.X, plan.Position.Y, plan.Position.Z);
                float roomFloorY = _validZoneFloorYBuffer[zoneIdx];
                Vector3 roomAnchor = _validZoneAnchorBuffer[zoneIdx];
                List<Vector3> fallbackPool = _validZoneCandidatesPool[zoneIdx];

                Vector3 targetPos;
                if (!TryValidateSpawnCandidate(desiredPos, roomFloorY, roomAnchor, requirePathToAnchor: true, out targetPos))
                {
                    if (!TryPickUnusedFallbackCandidate(fallbackPool, seed + i, out targetPos))
                    {
                        continue;
                    }
                }

                _usedSpawnPointsBuffer.Add(targetPos);

                GameObject instance = EnemySpawnClearance.InstantiateWithDisabledNavAgent(
                    prefab,
                    targetPos,
                    Quaternion.Euler(0f, plan.YawDegrees, 0f),
                    container,
                    ref _inactiveSpawnStaging,
                    transform);
                instance.name = $"{_buildingId}_Dyn{archetype}_{i + 1:00}";

                ZombieEnemyController ctrl = instance.GetComponent<ZombieEnemyController>();
                if (ctrl != null)
                {
                    // Activate first (NavMeshAgent stays disabled) so Awake() captures base VisualRoot transform before variation applies.
                    instance.SetActive(true);
                    ctrl.ConfigureDynamicEnemyId(_enemyIdBase + i + 1);
                    ctrl.ConfigureArchetypeAndVariation(archetype, variantSeed, spawnContext, overrideVariantIndex: variantIndex);
                    if (_livingWorldConfig != null)
                    {
                        ctrl.ConfigureLivingWorldProfile(indoorRoam, _livingWorldConfig, isPooledOutdoorRoamer: false);
                    }

                    ctrl.ApplyImmediateSpawnGrounding();
                    _spawned.Add(ctrl);
                    coord?.RegisterDynamicZombie(ctrl);
                }
                else
                {
                    Destroy(instance);
                }
            }

            _hasSpawnedOnce = true;
            _isStreamingActive = true;
            return _spawned.Count;
        }

        /// <summary>
        /// Validates a room spawn candidate against NavMesh floor elevation, solid interior furniture
        /// colliders (0-GC OverlapCapsuleNonAlloc + cached furniture bounds), and complete NavMesh path
        /// connectivity to the room anchor (BUG-029).
        /// </summary>
        public bool TryValidateSpawnCandidate(
            Vector3 candidateWorldPos,
            float roomFloorY,
            Vector3 roomAnchorWorldPos,
            bool requirePathToAnchor,
            out Vector3 validatedWorldPos)
        {
            validatedWorldPos = candidateWorldPos;
            RefreshHierarchyAndFurnitureCache();

            if (!NavMesh.SamplePosition(candidateWorldPos, out NavMeshHit navHit, NavMeshSampleRadiusMeters, NavMesh.AllAreas))
            {
                return false;
            }

            float dx = navHit.position.x - candidateWorldPos.x;
            float dz = navHit.position.z - candidateWorldPos.z;
            if ((dx * dx) + (dz * dz) > (MaxHorizontalSnapMeters * MaxHorizontalSnapMeters))
            {
                return false;
            }

            // BUG-029: Reject elevated NavMesh points on beds, tables, desks, counters, or crates.
            if (Mathf.Abs(navHit.position.y - roomFloorY) > MaxFloorHeightDeltaMeters)
            {
                return false;
            }

            // Issue #164: Never allow building spawns on excluded industrial basin structures.
            if (EnemySpawnClearance.IsStandingOnExcludedStructure(navHit.position, transform, _clearanceRayBuffer))
            {
                return false;
            }

            if (OverlapsInteriorFurniture(navHit.position, roomFloorY))
            {
                return false;
            }

            Vector3 candidateNavPos = navHit.position;
            // Issue #233: If NavMesh dips beneath a thicker floor slab, prefer an upper NavMesh patch when present.
            if (EnemySpawnClearance.TryFindSunkenSurfaceCorrection(
                    candidateNavPos,
                    transform,
                    _clearanceRayBuffer,
                    out float liftedSurfaceY,
                    minSinkMeters: 0.08f,
                    maxSinkMeters: 0.22f))
            {
                var liftedProbe = new Vector3(candidateNavPos.x, liftedSurfaceY, candidateNavPos.z);
                if (NavMesh.SamplePosition(liftedProbe, out NavMeshHit upperHit, 0.65f, NavMesh.AllAreas) &&
                    Mathf.Abs(upperHit.position.y - liftedSurfaceY) <= 0.15f)
                {
                    candidateNavPos = upperHit.position;
                }
            }

            if (requirePathToAnchor)
            {
                _reusablePath ??= new NavMeshPath();
                if (!NavMesh.CalculatePath(candidateNavPos, roomAnchorWorldPos, NavMesh.AllAreas, _reusablePath) ||
                    _reusablePath.status != NavMeshPathStatus.PathComplete)
                {
                    return false;
                }
            }

            validatedWorldPos = candidateNavPos;
            return true;
        }

        private bool OverlapsInteriorFurniture(Vector3 floorNavPos, float roomFloorY)
        {
            // 1. Cached InteriorProps & InteriorLoot collider horizontal bounds check (0 GC)
            for (int i = 0; i < _furnitureColliderCache.Count; i++)
            {
                Collider fc = _furnitureColliderCache[i];
                if (fc == null || !fc.enabled || !fc.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Bounds b = fc.bounds;
                if (b.max.y < roomFloorY - 0.10f || b.min.y > roomFloorY + 1.85f)
                {
                    continue;
                }

                if (floorNavPos.x >= b.min.x - FurnitureBoundsPaddingMeters &&
                    floorNavPos.x <= b.max.x + FurnitureBoundsPaddingMeters &&
                    floorNavPos.z >= b.min.z - FurnitureBoundsPaddingMeters &&
                    floorNavPos.z <= b.max.z + FurnitureBoundsPaddingMeters)
                {
                    return true;
                }
            }

            // 2. NonAlloc Physics capsule check above floor slab (catches any runtime/unparented solid furniture)
            Vector3 capsuleBottom = floorNavPos + Vector3.up * (FurnitureCapsuleRadiusMeters + 0.12f);
            Vector3 capsuleTop = floorNavPos + Vector3.up * 1.65f;
            int hitCount = Physics.OverlapCapsuleNonAlloc(
                capsuleBottom,
                capsuleTop,
                FurnitureCapsuleRadiusMeters,
                _overlapBuffer,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hitCount; i++)
            {
                Collider hitCol = _overlapBuffer[i];
                if (IsSolidObstacleForSpawn(hitCol))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsSolidObstacleForSpawn(Collider col)
        {
            if (col == null || col.isTrigger || col is TerrainCollider)
            {
                return false;
            }

            if (_structureRoot != null && col.transform.IsChildOf(_structureRoot))
            {
                return false;
            }

            if (col.GetComponentInParent<ZombieEnemyController>() != null ||
                col.GetComponentInParent<RaiderEnemyController>() != null ||
                col.GetComponentInParent<ThirdPersonCapsuleController>() != null)
            {
                return false;
            }

            if ((_interiorPropsRoot != null && col.transform.IsChildOf(_interiorPropsRoot)) ||
                (_interiorLootRoot != null && col.transform.IsChildOf(_interiorLootRoot)))
            {
                return true;
            }

            NavMeshModifier mod = col.GetComponentInParent<NavMeshModifier>();
            if (mod != null && mod.overrideArea && mod.area == _notWalkableAreaIndex)
            {
                return true;
            }

            string goName = col.gameObject.name;
            if (EnemySpawnClearance.IsFloorTileOrCombinedShellName(goName) ||
                goName.StartsWith("Ceiling_", StringComparison.Ordinal) ||
                goName.StartsWith("CombinedShell_Ceil_", StringComparison.Ordinal) ||
                goName.StartsWith("V6_Ceiling", StringComparison.OrdinalIgnoreCase) ||
                EnemySpawnClearance.IsWallOrCombinedWallName(goName, out _) ||
                goName.StartsWith("Roof", StringComparison.Ordinal) ||
                goName.StartsWith("CombinedShell_Roof_", StringComparison.Ordinal) ||
                goName.StartsWith("V6_Roof", StringComparison.OrdinalIgnoreCase) ||
                goName.StartsWith("PoiRoof_", StringComparison.Ordinal) ||
                goName.StartsWith("PoiDoor_", StringComparison.OrdinalIgnoreCase) ||
                goName.StartsWith("Door", StringComparison.Ordinal) ||
                goName.StartsWith("Stair", StringComparison.Ordinal) ||
                goName.StartsWith("SolidUnderStair", StringComparison.Ordinal) ||
                goName.StartsWith("Landmark_", StringComparison.Ordinal))
            {
                return false;
            }

            return true;
        }

        private void RefreshHierarchyAndFurnitureCache()
        {
            if (_notWalkableAreaIndex < 0)
            {
                int area = NavMesh.GetAreaFromName("Not Walkable");
                _notWalkableAreaIndex = area >= 0 ? area : 1;
            }

            if (!_hierarchyRootsCached)
            {
                _structureRoot = transform.Find("Structure");
                _interiorPropsRoot = transform.Find("InteriorProps");
                _interiorLootRoot = transform.Find("InteriorLoot");
                _hierarchyRootsCached = true;
            }

            _furnitureColliderCache.Clear();
            if (_interiorPropsRoot != null)
            {
                _interiorPropsRoot.GetComponentsInChildren(false, _furnitureColliderCache);
            }

            if (_interiorLootRoot != null)
            {
                var lootCols = new List<Collider>(16);
                _interiorLootRoot.GetComponentsInChildren(false, lootCols);
                for (int i = 0; i < lootCols.Count; i++)
                {
                    _furnitureColliderCache.Add(lootCols[i]);
                }
            }
        }

        private static float ResolveZoneFloorY(List<Vector3> candidates)
        {
            float minY = candidates[0].y;
            for (int i = 1; i < candidates.Count; i++)
            {
                if (candidates[i].y < minY)
                {
                    minY = candidates[i].y;
                }
            }

            return minY - 0.05f;
        }

        private bool TryResolveZoneWalkableAnchor(List<Vector3> candidates, float roomFloorY, out Vector3 anchorWorldPos)
        {
            anchorWorldPos = Vector3.zero;
            if (candidates.Count == 0)
            {
                return false;
            }

            float sumX = 0f;
            float sumZ = 0f;
            int floorLikeCount = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (Mathf.Abs((candidates[i].y - 0.05f) - roomFloorY) <= MaxFloorHeightDeltaMeters)
                {
                    sumX += candidates[i].x;
                    sumZ += candidates[i].z;
                    floorLikeCount++;
                }
            }

            if (floorLikeCount == 0)
            {
                return false;
            }

            float cx = sumX / floorLikeCount;
            float cz = sumZ / floorLikeCount;

            float bestDistSq = float.MaxValue;
            bool found = false;
            for (int i = 0; i < candidates.Count; i++)
            {
                Vector3 cand = candidates[i];
                if (!TryValidateSpawnCandidate(cand, roomFloorY, cand, requirePathToAnchor: false, out Vector3 validAnchor))
                {
                    continue;
                }

                float dx = validAnchor.x - cx;
                float dz = validAnchor.z - cz;
                float d2 = (dx * dx) + (dz * dz);
                if (d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    anchorWorldPos = validAnchor;
                    found = true;
                }
            }

            return found;
        }

        private List<Vector3> RentZoneCandidatesList(int index)
        {
            while (_validZoneCandidatesPool.Count <= index)
            {
                _validZoneCandidatesPool.Add(new List<Vector3>(32));
            }

            return _validZoneCandidatesPool[index];
        }

        private int FindValidatedZoneIndex(string zoneId)
        {
            string target = zoneId ?? string.Empty;
            for (int i = 0; i < _validZoneIdsBuffer.Count; i++)
            {
                if (string.Equals(_validZoneIdsBuffer[i], target, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        private bool TryPickUnusedFallbackCandidate(List<Vector3> pool, int seedOffset, out Vector3 chosen)
        {
            chosen = Vector3.zero;
            if (pool == null || pool.Count == 0)
            {
                return false;
            }

            int start = (seedOffset & int.MaxValue) % pool.Count;
            for (int offset = 0; offset < pool.Count; offset++)
            {
                Vector3 cand = pool[(start + offset) % pool.Count];
                bool alreadyUsed = false;
                for (int u = 0; u < _usedSpawnPointsBuffer.Count; u++)
                {
                    if ((_usedSpawnPointsBuffer[u] - cand).sqrMagnitude < 0.09f)
                    {
                        alreadyUsed = true;
                        break;
                    }
                }

                if (!alreadyUsed)
                {
                    chosen = cand;
                    return true;
                }
            }

            chosen = pool[start];
            return true;
        }

        /// <summary>
        /// Issue #211: Prevents streaming-deactivating a building zone while any living zombie spawned by it is
        /// alerted/investigating, inside the safe recycle distance, or inside a player's forward view cone.
        /// </summary>
        public bool CanSafelyDeactivateForStreaming(
            IReadOnlyList<SimVector3> squadPositions,
            IReadOnlyList<SimVector3> squadLookForwardsXZ,
            float safeRecycleDistanceMeters,
            float visibleRecycleDistanceMeters = OutdoorRoamerRingPlanner.DefaultVisibleRecycleGuardMeters,
            float alertedRecycleDistanceMeters = OutdoorRoamerRingPlanner.DefaultAlertedHardRecycleMeters,
            float alertedVisibleRecycleDistanceMeters = OutdoorRoamerRingPlanner.DefaultAlertedVisibleRecycleMeters)
        {
            for (int i = 0; i < _spawned.Count; i++)
            {
                ZombieEnemyController z = _spawned[i];
                if (z == null || !z.IsAlive || !z.gameObject.activeInHierarchy)
                {
                    continue;
                }

                Vector3 p = z.transform.position;
                if (OutdoorRoamerRingPlanner.ShouldProtectActiveZombieFromDespawn(
                        new SimVector3(p.x, p.y, p.z),
                        z.IsAlertedOrEngaged,
                        squadPositions,
                        squadLookForwardsXZ,
                        safeRecycleDistanceMeters,
                        visibleRecycleDistanceMeters,
                        alertedRecycleDistanceMeters,
                        alertedVisibleRecycleDistanceMeters))
                {
                    return false;
                }
            }

            return true;
        }

        public void SetStreamingActive(bool active, int? explicitSeed = null)
        {
            if (!IsAuthority)
            {
                return;
            }

            if (active && !_hasSpawnedOnce)
            {
                RespawnForNewRaid(explicitSeed, applyLivingWorldPoiBoost: true);
                return;
            }

            if (!active)
            {
                for (int i = 0; i < _spawned.Count; i++)
                {
                    if (_spawned[i] != null)
                    {
                        _spawned[i].PrepareForStreamingDeactivate();
                    }
                }
            }

            _isStreamingActive = active;
            Transform container = GetOrCreateSpawnContainer();
            if (container != null)
            {
                container.gameObject.SetActive(active);
            }

            if (active)
            {
                for (int i = 0; i < _spawned.Count; i++)
                {
                    if (_spawned[i] != null && _spawned[i].IsAlive)
                    {
                        _spawned[i].ApplyImmediateSpawnGrounding();
                    }
                }
            }
        }

        public void ResetStreamingForNewRaid()
        {
            ClearSpawned();
            _hasSpawnedOnce = false;
            _isStreamingActive = false;
        }

        public void ClearSpawned()
        {
            RaidGameCoordinator coord = ResolveCoordinator();
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null)
                {
                    coord?.UnregisterDynamicZombie(_spawned[i]);
                    Destroy(_spawned[i].gameObject);
                }
            }

            _spawned.Clear();

            Transform container = _spawnContainer != null ? _spawnContainer : transform.Find("DynamicEnemies");
            if (container != null)
            {
                for (int i = container.childCount - 1; i >= 0; i--)
                {
                    Destroy(container.GetChild(i).gameObject);
                }
            }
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
            int idx = LargeMapWorldRuntime.GetVariantPoolIndex(archetype, variantIndex);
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

        private Transform _spawnContainer;
        private Transform _inactiveSpawnStaging;
        private RaidGameCoordinator _cachedCoordinator;

        private RaidGameCoordinator ResolveCoordinator()
        {
            if (_cachedCoordinator == null)
            {
                _cachedCoordinator = FindAnyObjectByType<RaidGameCoordinator>();
            }

            return _cachedCoordinator;
        }

        private Transform GetOrCreateSpawnContainer()
        {
            if (_spawnContainer != null)
            {
                return _spawnContainer;
            }

            Transform existing = transform.Find("DynamicEnemies");
            if (existing != null)
            {
                _spawnContainer = existing;
                return _spawnContainer;
            }

            var go = new GameObject("DynamicEnemies");
            go.transform.SetParent(transform, false);
            _spawnContainer = go.transform;
            return _spawnContainer;
        }
    }
}
