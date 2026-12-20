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
        [SerializeField] private List<OutdoorLootCrateAnchor> _outdoorCrateAnchors = new List<OutdoorLootCrateAnchor>();
        [SerializeField] private List<LooseWorldItemAnchor> _looseItemAnchors = new List<LooseWorldItemAnchor>();
        [SerializeField] private GameObject _supplyCratePrefab;
        [SerializeField] private GameObject _medCratePrefab;
        [SerializeField] private GameObject _techCratePrefab;

        private BuildingEnemySpawnZone[] _poiZones = Array.Empty<BuildingEnemySpawnZone>();
        private PoiStreamingPlanner _streamingPlanner;
        private RandomHordeSpawnerState _hordeSpawner;
        private readonly List<SimVector3> _playerPosBuffer = new List<SimVector3>(4);
        private readonly List<ZombieEnemyController> _hordeZombies = new List<ZombieEnemyController>();
        private readonly RaycastHit[] _lootGroundHits = new RaycastHit[12];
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

            _raidSeed = explicitSeed ?? unchecked(Environment.TickCount * 397 ^ Guid.NewGuid().GetHashCode());
            if (_raidSeed == 0)
            {
                _raidSeed = 1;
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

            int seed = explicitSeed ?? (ActiveWorldLootSeed != 0 ? ActiveWorldLootSeed : (_raidSeed != 0 ? _raidSeed : 1));
            if (seed == 0)
            {
                seed = 1;
            }
            ActiveWorldLootSeed = seed;

            ClearSeededWorldLoot(coordinator);

            int crateAnchorCount = _outdoorCrateAnchors != null ? _outdoorCrateAnchors.Count : 0;
            int looseAnchorCount = _looseItemAnchors != null ? _looseItemAnchors.Count : 0;
            if (crateAnchorCount == 0 && looseAnchorCount == 0)
            {
                return 0;
            }

            var crateSpecs = new List<WorldLootCrateAnchorSpec>(crateAnchorCount);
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

            WorldLootPlanResult plan = WorldLootSpawnPlanner.Plan(seed, _worldSizeMeters, crateSpecs, looseSpecs);
            Transform lootRoot = GetOrCreateWorldLootContainer();
            ItemsAndLoadoutsConfig itemsCfg = coordinator.Session != null
                ? coordinator.Session.Config
                : ItemsAndLoadoutsConfig.Default();

            int spawnedCount = 0;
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

            for (int i = 0; i < plan.LooseItems.Count; i++)
            {
                PlannedLooseItemSpawn planned = plan.LooseItems[i];
                bool isCounter = planned.ZoneKind == LooseItemZoneKind.HouseCounter;
                bool isIndoor = planned.ZoneKind == LooseItemZoneKind.HouseFloor || isCounter;
                Vector3 rawPos = new Vector3(planned.Position.X, planned.Position.Y, planned.Position.Z);
                float groundY = ResolveSeededGroundHeight(rawPos, isCounterSurface: isCounter, isOutdoor: !isIndoor);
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
