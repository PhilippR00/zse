using System;
using System.Collections.Generic;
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
    /// via pure-C# <see cref="DynamicSpawnZonePlanner"/>.
    /// </summary>
    public sealed class BuildingEnemySpawnZone : MonoBehaviour
    {
        [SerializeField] private string _buildingId = "building_linden_apotheke";
        [SerializeField] private int _buildingMinEnemies = 1;
        [SerializeField] private int _buildingMaxEnemies = 4;
        [SerializeField] private int _enemyIdBase = 500;
        [SerializeField] private GameObject _walkerPrefab;
        [SerializeField] private GameObject _runnerPrefab;
        [SerializeField] private List<SerializedRoomSpawnZone> _zones = new List<SerializedRoomSpawnZone>();

        private readonly List<ZombieEnemyController> _spawned = new List<ZombieEnemyController>();
        private int _lastUsedSeed;
        private bool _hasSpawnedOnce;
        private bool _isStreamingActive = true;

        public string BuildingId => _buildingId;
        public int LastUsedSeed => _lastUsedSeed;
        public bool HasSpawnedOnce => _hasSpawnedOnce;
        public bool IsStreamingActive => _isStreamingActive;
        public Vector3 ZoneCenterWorld => transform.position;
        public IReadOnlyList<ZombieEnemyController> SpawnedEnemies => _spawned;

        public bool IsAuthority
        {
            get
            {
                NetworkManager nm = NetworkManager.Singleton;
                return nm == null || !nm.IsListening || nm.IsServer;
            }
        }

        public int RespawnForNewRaid(int? explicitSeed = null)
        {
            if (!IsAuthority)
            {
                return 0;
            }

            ClearSpawned();

            int seed = explicitSeed ?? unchecked(Environment.TickCount * 397 ^ Guid.NewGuid().GetHashCode());
            _lastUsedSeed = seed;

            var simZones = new List<RoomSpawnZoneSpec>(_zones.Count);
            for (int i = 0; i < _zones.Count; i++)
            {
                SerializedRoomSpawnZone sz = _zones[i];
                if (sz == null || sz.CandidateWorldPositions == null || sz.CandidateWorldPositions.Count == 0)
                {
                    continue;
                }

                var pts = new List<SimVector3>(sz.CandidateWorldPositions.Count);
                for (int p = 0; p < sz.CandidateWorldPositions.Count; p++)
                {
                    Vector3 v = sz.CandidateWorldPositions[p];
                    pts.Add(new SimVector3(v.x, v.y, v.z));
                }

                simZones.Add(new RoomSpawnZoneSpec(
                    sz.ZoneId,
                    sz.MinCount,
                    sz.MaxCount,
                    sz.WalkerWeight,
                    sz.RunnerWeight,
                    pts));
            }

            var spec = new BuildingSpawnSpec(_buildingMinEnemies, _buildingMaxEnemies, simZones, 0.35f);
            List<PlannedEnemySpawn> planned = DynamicSpawnZonePlanner.PlanSpawns(spec, seed);

            Transform container = GetOrCreateSpawnContainer();
            for (int i = 0; i < planned.Count; i++)
            {
                PlannedEnemySpawn plan = planned[i];
                GameObject prefab = plan.Archetype == EnemyArchetype.Runner ? _runnerPrefab : _walkerPrefab;
                if (prefab == null)
                {
                    continue;
                }

                Vector3 targetPos = new Vector3(plan.Position.X, plan.Position.Y, plan.Position.Z);
                if (NavMesh.SamplePosition(targetPos, out NavMeshHit hit, 1.8f, NavMesh.AllAreas))
                {
                    targetPos = hit.position;
                }

                GameObject instance = Instantiate(prefab, targetPos, Quaternion.Euler(0f, plan.YawDegrees, 0f), container);
                instance.name = $"{_buildingId}_Dyn{plan.Archetype}_{i + 1:00}";

                ZombieEnemyController ctrl = instance.GetComponent<ZombieEnemyController>();
                if (ctrl != null)
                {
                    ctrl.ConfigureDynamicEnemyId(_enemyIdBase + i + 1);
                    _spawned.Add(ctrl);
                    RaidGameCoordinator coord = ResolveCoordinator();
                    coord?.RegisterDynamicZombie(ctrl);
                }
            }

            _hasSpawnedOnce = true;
            _isStreamingActive = true;
            return _spawned.Count;
        }

        public void SetStreamingActive(bool active, int? explicitSeed = null)
        {
            if (!IsAuthority)
            {
                return;
            }

            if (active && !_hasSpawnedOnce)
            {
                RespawnForNewRaid(explicitSeed);
                return;
            }

            _isStreamingActive = active;
            Transform container = GetOrCreateSpawnContainer();
            if (container != null)
            {
                container.gameObject.SetActive(active);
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

        private Transform _spawnContainer;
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
