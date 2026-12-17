using System;
using System.Collections.Generic;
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

        private BuildingEnemySpawnZone[] _poiZones = Array.Empty<BuildingEnemySpawnZone>();
        private PoiStreamingPlanner _streamingPlanner;
        private RandomHordeSpawnerState _hordeSpawner;
        private readonly List<SimVector3> _playerPosBuffer = new List<SimVector3>(4);
        private readonly List<ZombieEnemyController> _hordeZombies = new List<ZombieEnemyController>();
        private int _raidSeed;
        private float _streamEvalCooldown;
        private const float StreamEvalIntervalSeconds = 0.5f;

        public string SectorId => _sectorId;
        public float WorldSizeMeters => _worldSizeMeters;
        public int SectorRaidDurationSeconds => _sectorRaidDurationSeconds;
        public float PoiActiveRadiusMeters => _poiActiveRadiusMeters;
        public int ActivePoiZoneCount { get; private set; }
        public int TotalPoiZoneCount => _poiZones.Length;
        public int SpawnedHordeWaves => _hordeSpawner != null ? _hordeSpawner.WavesSpawned : 0;
        public IReadOnlyList<LargeMapSpawnPoint> PlayerSpawns => _playerSpawns;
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
