using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Host-authoritative and client-replicable runtime manager for the active seed-rotating
    /// Raider Outpost (fortifications, burning barrel landmark + smoke plume, banner, locked chest,
    /// rattling tin-can tripwires, outpost squad, and 1-2 roaming scavenging squads).
    /// Zero static mutable state (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    public sealed class RaiderOutpostRuntime : MonoBehaviour
    {
        private readonly List<RaiderTripwireInteractable> _tripwires = new List<RaiderTripwireInteractable>(4);
        private readonly List<RaiderEnemyController> _outpostRaiders = new List<RaiderEnemyController>(8);
        private readonly List<RaiderEnemyController> _roamingSquadRaiders = new List<RaiderEnemyController>(8);
        private readonly List<RaiderEnemyController> _allDynamicRaiders = new List<RaiderEnemyController>(16);
        public const float OutpostChestHalfWidthMeters = 0.59f;
        public const float OutpostChestHalfDepthMeters = 0.34f;
        public const float OutpostChestHalfHeightMeters = 0.28f;
        public const float OutpostChestMinDoorwayClearanceMeters = 1.25f;
        public const float OutpostChestMinStairClearanceMeters = 1.15f;
        private const float OutpostChestWallGapMeters = 0.16f;
        private const float OutpostDoorSwingRadiusMeters = 1.05f;

        private readonly List<DoorwayKeepOutZone> _doorwayZonesBuffer = new List<DoorwayKeepOutZone>(24);
        private readonly List<Bounds> _stairBoundsBuffer = new List<Bounds>(8);
        private readonly List<Transform> _scanTransformsBuffer = new List<Transform>(128);
        private readonly Collider[] _chestOverlapBuffer = new Collider[24];
        private readonly RaycastHit[] _chestRayBuffer = new RaycastHit[12];

        private struct DoorwayKeepOutZone
        {
            public Vector3 HingePos;
            public Vector3 LeafCenter;
            public float LeafHorizontalRadius;
        }

        private readonly List<OutpostBuildingCandidate> _candidateBuffer = new List<OutpostBuildingCandidate>(64);
        private readonly List<SimVector3> _playerSpawnBuffer = new List<SimVector3>(8);
        private readonly List<SimVector3> _exfilPosBuffer = new List<SimVector3>(8);
        private readonly List<SimVector3> _mainPoiPosBuffer = new List<SimVector3>(16);
        private readonly List<Vector3> _groundFloorPtsBuffer = new List<Vector3>(16);
        private readonly List<Collider> _scanCollidersBuffer = new List<Collider>(64);
        private readonly RaycastHit[] _groundHitsBuffer = new RaycastHit[12];
        private readonly Collider[] _clearanceOverlapBuffer = new Collider[16];
        private readonly RaycastHit[] _clearanceRayBuffer = new RaycastHit[16];
        private const float RaiderSpawnClearanceSearchRadiusMeters = 10f;

        private Transform _dressingContainer;
        private Transform _raidersContainer;
        private Transform _inactiveSpawnStaging;
        private Transform _selectedBuildingTransform;
        private readonly List<Bounds> _spawnedFortificationBounds = new List<Bounds>(8);
        private readonly List<SimVector3> _spawnedRaiderPositions = new List<SimVector3>(8);
        private NavMeshPath _reusableSpawnPath;
        private Light _burnBarrelLight;
        private float _burnBarrelBaseIntensity = 6.5f;
        private float _flickerSeed;
        private Material _smokeMaterial;
        private Material _flameMaterial;
        private Texture2D _softParticleTexture;
        private Material _fallbackPropDarkMat;
        private Material _fallbackPropYellowMat;
        private Material _fallbackPropRedMat;
        private Material _fallbackPropCanvasMat;
        private int _lastClientReplicatedSeed;
        private string _lastClientReplicatedBuildingId = string.Empty;
        private LivingWorldConfig _activeLivingWorldConfig;
        private RaidGameCoordinator _cachedCoordinator;
        private LargeMapWorldRuntime _cachedWorldRuntime;
        private readonly GameObject[] _cachedRolePrefabs = new GameObject[4];
        private readonly bool[] _rolePrefabAttempted = new bool[4];
        private GameObject _cachedFallbackRaiderPrefab;
        private bool _fallbackRaiderPrefabAttempted;

        public RaiderOutpostPlan ActivePlan { get; private set; }
        public bool HasActiveOutpost => ActivePlan != null && ActivePlan.IsValid;
        public string ActiveBuildingId => ActivePlan != null && ActivePlan.Building != null ? ActivePlan.Building.BuildingId : string.Empty;
        public Vector3 ActiveOutpostCenter { get; private set; }
        public float ActiveOutpostYawDegrees { get; private set; }
        public RaiderOutpostChestInteractable OutpostChest { get; private set; }
        public IReadOnlyList<RaiderTripwireInteractable> Tripwires => _tripwires;
        public IReadOnlyList<RaiderEnemyController> OutpostRaiders => _outpostRaiders;
        public IReadOnlyList<RaiderEnemyController> RoamingSquadRaiders => _roamingSquadRaiders;
        public IReadOnlyList<RaiderEnemyController> AllDynamicRaiders => _allDynamicRaiders;

        private void Update()
        {
            if (_burnBarrelLight != null && _burnBarrelLight.enabled)
            {
                float t = Time.time + _flickerSeed;
                float flicker = 0.84f + (Mathf.Sin(t * 7.3f) * 0.08f) + (Mathf.Sin(t * 17.1f) * 0.06f) + (Mathf.Sin(t * 3.1f) * 0.04f);
                _burnBarrelLight.intensity = _burnBarrelBaseIntensity * Mathf.Clamp(flicker, 0.65f, 1.25f);
            }
        }

        public byte BuildTripwireStateMask()
        {
            byte mask = 0;
            int count = Mathf.Min(4, _tripwires.Count);
            for (int i = 0; i < count; i++)
            {
                RaiderTripwireInteractable tw = _tripwires[i];
                if (tw == null)
                {
                    continue;
                }

                int shift = i * 2;
                if (tw.IsTriggered)
                {
                    mask |= (byte)(1 << shift);
                }
                else if (tw.IsDisarmed)
                {
                    mask |= (byte)(1 << (shift + 1));
                }
            }

            return mask;
        }

        public RaiderOutpostPlan PlanHostOutpost(
            string sectorId,
            int raidSeed,
            bool isNight,
            float worldSizeMeters,
            IReadOnlyList<LargeMapSpawnPoint> playerSpawns,
            LivingWorldConfig livingWorldConfig)
        {
            _activeLivingWorldConfig = livingWorldConfig ?? LivingWorldConfig.Default();
            ActivePlan = null;
            _selectedBuildingTransform = null;
            ActiveOutpostCenter = Vector3.zero;
            ActiveOutpostYawDegrees = 0f;

            if (!_activeLivingWorldConfig.Enabled || !_activeLivingWorldConfig.RaiderOutpostEnabled)
            {
                return null;
            }

            CollectCandidatesAndAnchors(playerSpawns, out Dictionary<string, Transform> buildingLookup);
            if (_candidateBuffer.Count == 0)
            {
                return null;
            }

            RaiderOutpostPlan plan = RaiderOutpostPlanner.PlanOutpost(
                sectorId,
                raidSeed,
                isNight,
                _candidateBuffer,
                _playerSpawnBuffer,
                _exfilPosBuffer,
                _mainPoiPosBuffer,
                _activeLivingWorldConfig);

            if (plan == null || !plan.IsValid)
            {
                return null;
            }

            ActivePlan = plan;
            ActiveOutpostCenter = new Vector3(plan.Building.Center.X, plan.Building.Center.Y, plan.Building.Center.Z);
            ActiveOutpostYawDegrees = plan.Building.YawDegrees;
            if (buildingLookup.TryGetValue(plan.Building.BuildingId, out Transform matched))
            {
                _selectedBuildingTransform = matched;
            }

            return plan;
        }

        public void MaterializeHostOutpostAndRoamingSquads(
            RaidGameCoordinator coordinator,
            string sectorId,
            int raidSeed,
            bool isNight,
            float worldSizeMeters,
            IReadOnlyList<LargeMapSpawnPoint> playerSpawns,
            LivingWorldConfig livingWorldConfig)
        {
            _cachedCoordinator = coordinator;
            _activeLivingWorldConfig = livingWorldConfig ?? LivingWorldConfig.Default();
            ClearDressingOnly();
            ClearDynamicRaiders(coordinator);

            if (!_activeLivingWorldConfig.Enabled)
            {
                return;
            }

            if (ActivePlan == null && _activeLivingWorldConfig.RaiderOutpostEnabled)
            {
                PlanHostOutpost(sectorId, raidSeed, isNight, worldSizeMeters, playerSpawns, _activeLivingWorldConfig);
            }

            if (HasActiveOutpost)
            {
                SpawnOutpostDressing(
                    ActivePlan.Building.BuildingId,
                    ActivePlan.SectorRiskTier,
                    isNight,
                    raidSeed,
                    ActivePlan.DressingProps,
                    _selectedBuildingTransform,
                    isHostAuthority: true);

                // Issue #207: Sync newly spawned fortification/chest/tripwire colliders before placing Raiders!
                Physics.SyncTransforms();

                SpawnOutpostRaiders(coordinator, worldSizeMeters, raidSeed);
            }

            // Issue #124: Raiders spawn exclusively inside Raider Outposts (no random roaming map squads).
        }

        public void ApplyClientReplicatedOutpost(
            int outpostSeed,
            string buildingId,
            Vector3 center,
            float yawDegrees,
            bool chestOpened,
            byte tripwireStateMask)
        {
            string normalizedId = buildingId ?? string.Empty;
            RaidGameCoordinator coord = ResolveCoordinator();
            LargeMapWorldRuntime worldRuntime = ResolveLargeMapWorldRuntime();
            bool isNight = false;
            if (coord != null && coord.Atmosphere != null)
            {
                isNight = coord.Atmosphere.IsNight;
            }
            else if (coord != null)
            {
                RaidAuthorityNetworkState netAuth = coord.GetComponent<RaidAuthorityNetworkState>();
                if (netAuth != null && netAuth.IsSpawned)
                {
                    isNight = netAuth.TimeOfDayPreset.Value == (int)RaidTimeOfDayPreset.QuarantineNight;
                }
                else if (worldRuntime != null)
                {
                    isNight = worldRuntime.IsCurrentRaidNight;
                }
            }
            else if (worldRuntime != null)
            {
                isNight = worldRuntime.IsCurrentRaidNight;
            }

            bool sameOutpost = _lastClientReplicatedSeed == outpostSeed &&
                               string.Equals(_lastClientReplicatedBuildingId, normalizedId, StringComparison.Ordinal) &&
                               OutpostChest != null;

            if (!sameOutpost)
            {
                ClearDressingOnly();
                _lastClientReplicatedSeed = outpostSeed;
                _lastClientReplicatedBuildingId = normalizedId;
                ActiveOutpostCenter = center;
                ActiveOutpostYawDegrees = yawDegrees;

                Transform buildingTf = FindBuildingTransformById(normalizedId);
                float halfX = 5.0f;
                float halfZ = 5.0f;
                float footprintArea = 110f;
                if (buildingTf != null)
                {
                    EnemySpawnClearance.ComputeOrientedHalfExtentsXZ(buildingTf, out halfX, out halfZ, out footprintArea);
                }

                var buildingCand = new OutpostBuildingCandidate(
                    normalizedId,
                    new SimVector3(center.x, center.y, center.z),
                    footprintArea,
                    yawDegrees,
                    isMainPoi: false,
                    groundFloorSpawnPoints: null,
                    footprintHalfWidthX: halfX,
                    footprintHalfDepthZ: halfZ);

                LivingWorldConfig cfg = _activeLivingWorldConfig
                    ?? (worldRuntime != null ? worldRuntime.ActiveLivingWorldConfig : null)
                    ?? LivingWorldConfig.Default();
                _activeLivingWorldConfig = cfg;
                List<OutpostDressingPropSpec> props = RaiderOutpostPlanner.BuildDressingProps(buildingCand, outpostSeed, cfg);
                string sectorId = worldRuntime != null && !string.IsNullOrWhiteSpace(worldRuntime.SectorId)
                    ? worldRuntime.SectorId
                    : (coord != null && coord.ActiveSector != null && !string.IsNullOrWhiteSpace(coord.ActiveSector.SectorId)
                        ? coord.ActiveSector.SectorId
                        : normalizedId);
                int riskTier = RaiderOutpostPlanner.ResolveSectorRiskTier(sectorId);
                SpawnOutpostDressing(
                    normalizedId,
                    riskTier,
                    isNight,
                    outpostSeed,
                    props,
                    buildingTf,
                    isHostAuthority: false);
            }

            if (OutpostChest != null)
            {
                OutpostChest.SetIsNightRaid(isNight);
                OutpostChest.ApplyClientReplicatedOpenedState(chestOpened);
            }

            for (int i = 0; i < _tripwires.Count && i < 4; i++)
            {
                RaiderTripwireInteractable tw = _tripwires[i];
                if (tw == null)
                {
                    continue;
                }

                int shift = i * 2;
                bool triggered = (tripwireStateMask & (1 << shift)) != 0;
                bool disarmed = (tripwireStateMask & (1 << (shift + 1))) != 0;
                tw.ApplyClientReplicatedState(triggered, disarmed);
            }
        }

        public void TriggerOutpostSquadAlarm(Vector3 threatPosition, CombatFaction threatFaction, int threatEntityId)
        {
            for (int i = 0; i < _outpostRaiders.Count; i++)
            {
                RaiderEnemyController r = _outpostRaiders[i];
                if (r != null && r.isActiveAndEnabled && r.IsAlive)
                {
                    r.ReceiveSquadCalloutFromAlly(threatPosition, threatFaction, threatEntityId);
                }
            }
        }

        public void BroadcastSquadCallout(
            RaiderEnemyController caller,
            Vector3 threatPosition,
            CombatFaction threatFaction,
            int threatEntityId,
            float radiusMeters)
        {
            Vector3 origin = caller != null ? caller.transform.position : threatPosition;
            int callerSquadId = caller != null ? caller.OutpostSquadId : 0;
            float radiusSq = Mathf.Max(1f, radiusMeters) * Mathf.Max(1f, radiusMeters);

            RaidGameCoordinator coord = ResolveCoordinator();
            if (coord != null && coord.ActiveRaiders != null)
            {
                IReadOnlyList<RaiderEnemyController> all = coord.ActiveRaiders;
                for (int i = 0; i < all.Count; i++)
                {
                    RaiderEnemyController ally = all[i];
                    if (ally == null || ally == caller || !ally.isActiveAndEnabled || !ally.IsAlive)
                    {
                        continue;
                    }

                    bool sameSquad = callerSquadId > 0 && ally.OutpostSquadId == callerSquadId;
                    float distSq = (ally.transform.position - origin).sqrMagnitude;
                    if (sameSquad || distSq <= radiusSq)
                    {
                        ally.ReceiveSquadCalloutFromAlly(threatPosition, threatFaction, threatEntityId);
                    }
                }

                return;
            }

            for (int i = 0; i < _allDynamicRaiders.Count; i++)
            {
                RaiderEnemyController ally = _allDynamicRaiders[i];
                if (ally == null || ally == caller || !ally.isActiveAndEnabled || !ally.IsAlive)
                {
                    continue;
                }

                bool sameSquad = callerSquadId > 0 && ally.OutpostSquadId == callerSquadId;
                float distSq = (ally.transform.position - origin).sqrMagnitude;
                if (sameSquad || distSq <= radiusSq)
                {
                    ally.ReceiveSquadCalloutFromAlly(threatPosition, threatFaction, threatEntityId);
                }
            }
        }

        public void ClearAll(RaidGameCoordinator coordinator = null)
        {
            if (coordinator != null)
            {
                _cachedCoordinator = coordinator;
            }

            ClearDressingOnly();
            ClearDynamicRaiders(ResolveCoordinator());
            ActivePlan = null;
            _selectedBuildingTransform = null;
            ActiveOutpostCenter = Vector3.zero;
            ActiveOutpostYawDegrees = 0f;
            _lastClientReplicatedSeed = 0;
            _lastClientReplicatedBuildingId = string.Empty;
        }

        private void CollectCandidatesAndAnchors(
            IReadOnlyList<LargeMapSpawnPoint> playerSpawns,
            out Dictionary<string, Transform> buildingLookup)
        {
            _candidateBuffer.Clear();
            _playerSpawnBuffer.Clear();
            _exfilPosBuffer.Clear();
            _mainPoiPosBuffer.Clear();
            buildingLookup = new Dictionary<string, Transform>(64, StringComparer.OrdinalIgnoreCase);

            if (playerSpawns != null)
            {
                for (int i = 0; i < playerSpawns.Count; i++)
                {
                    Vector3 sp = playerSpawns[i].Position;
                    _playerSpawnBuffer.Add(new SimVector3(sp.x, sp.y, sp.z));
                }
            }

            ExtractionZoneBehaviour[] exfils = FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Exclude);
            for (int i = 0; i < exfils.Length; i++)
            {
                if (exfils[i] != null)
                {
                    Vector3 ep = exfils[i].transform.position;
                    _exfilPosBuffer.Add(new SimVector3(ep.x, ep.y, ep.z));
                }
            }

            GameObject walkableRootGo = GameObject.Find("WalkableNeighborhood");
            Transform walkableRoot = walkableRootGo != null ? walkableRootGo.transform : null;

            BuildingEnemySpawnZone[] zones = FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Exclude);
            var seenTransforms = new HashSet<Transform>();
            for (int i = 0; i < zones.Length; i++)
            {
                BuildingEnemySpawnZone z = zones[i];
                if (z == null)
                {
                    continue;
                }

                string id = string.IsNullOrWhiteSpace(z.BuildingId) ? z.gameObject.name : z.BuildingId;
                bool isMainPoi = IsMainPoiBuilding(z.transform, id, walkableRoot);
                Vector3 pos = z.transform.position;
                if (isMainPoi)
                {
                    _mainPoiPosBuffer.Add(new SimVector3(pos.x, pos.y, pos.z));
                    continue;
                }

                if (seenTransforms.Add(z.transform))
                {
                    AddCandidateBuilding(z.transform, id, buildingLookup);
                }
            }

            if (walkableRoot != null)
            {
                for (int i = 0; i < walkableRoot.childCount; i++)
                {
                    Transform child = walkableRoot.GetChild(i);
                    if (child == null || !child.gameObject.activeInHierarchy || !seenTransforms.Add(child))
                    {
                        continue;
                    }

                    string id = child.name;
                    if (IsMainPoiBuilding(child, id, walkableRoot))
                    {
                        Vector3 pos = child.position;
                        _mainPoiPosBuffer.Add(new SimVector3(pos.x, pos.y, pos.z));
                        continue;
                    }

                    AddCandidateBuilding(child, id, buildingLookup);
                }
            }
        }

        private void AddCandidateBuilding(Transform building, string id, Dictionary<string, Transform> lookup)
        {
            CollectGroundFloorSpawnPoints(building, _groundFloorPtsBuffer, maxPoints: 12);
            if (_groundFloorPtsBuffer.Count == 0)
            {
                return;
            }

            var simPts = new List<SimVector3>(_groundFloorPtsBuffer.Count);
            for (int i = 0; i < _groundFloorPtsBuffer.Count; i++)
            {
                Vector3 p = _groundFloorPtsBuffer[i];
                simPts.Add(new SimVector3(p.x, p.y, p.z));
            }

            EnemySpawnClearance.ComputeOrientedHalfExtentsXZ(building, out float halfX, out float halfZ, out float area);
            Vector3 center = building.position;
            var cand = new OutpostBuildingCandidate(
                id,
                new SimVector3(center.x, center.y, center.z),
                area,
                building.eulerAngles.y,
                isMainPoi: false,
                groundFloorSpawnPoints: simPts,
                footprintHalfWidthX: halfX,
                footprintHalfDepthZ: halfZ);
            if (RaiderOutpostPlanner.IsMainPoiCandidate(cand))
            {
                _mainPoiPosBuffer.Add(cand.Center);
                return;
            }

            _candidateBuffer.Add(cand);
            lookup[id] = building;
        }

        private static bool IsMainPoiBuilding(Transform t, string buildingId, Transform walkableRoot)
        {
            if (!string.IsNullOrWhiteSpace(buildingId) &&
                buildingId.TrimStart().StartsWith("poi_", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (t != null && t.name.TrimStart().StartsWith("poi_", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (walkableRoot != null && t != null && t.IsChildOf(walkableRoot))
            {
                return false;
            }

            if (t != null && t.name.IndexOf("arch_", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }

            return true;
        }

        private void SpawnOutpostDressing(
            string buildingId,
            int sectorRiskTier,
            bool isNight,
            int raidSeed,
            IReadOnlyList<OutpostDressingPropSpec> props,
            Transform buildingTf,
            bool isHostAuthority)
        {
            _spawnedFortificationBounds.Clear();
            Transform root = GetOrCreateDressingContainer();
            if (buildingTf != null)
            {
                CollectGroundFloorKeepOutZones(buildingTf, _scanTransformsBuffer, _doorwayZonesBuffer, _stairBoundsBuffer);
                EnemySpawnClearance.ComputeOrientedHalfExtentsXZ(buildingTf, out float bHalfX, out float bHalfZ, out _);
                SpawnOutpostDressingInternal(buildingId, sectorRiskTier, isNight, raidSeed, props, buildingTf, isHostAuthority, root, bHalfX, bHalfZ);
            }
            else
            {
                _doorwayZonesBuffer.Clear();
                _stairBoundsBuffer.Clear();
                float fallbackHalf = ActivePlan != null && ActivePlan.Building != null ? ActivePlan.Building.FootprintHalfWidthX : 5.0f;
                SpawnOutpostDressingInternal(buildingId, sectorRiskTier, isNight, raidSeed, props, null, isHostAuthority, root, fallbackHalf, fallbackHalf);
            }
        }

        private void SpawnOutpostDressingInternal(
            string buildingId,
            int sectorRiskTier,
            bool isNight,
            int raidSeed,
            IReadOnlyList<OutpostDressingPropSpec> props,
            Transform buildingTf,
            bool isHostAuthority,
            Transform root,
            float halfX,
            float halfZ)
        {
            SimVector3 buildingCenterSim = buildingTf != null
                ? new SimVector3(buildingTf.position.x, buildingTf.position.y, buildingTf.position.z)
                : new SimVector3(ActiveOutpostCenter.x, ActiveOutpostCenter.y, ActiveOutpostCenter.z);
            float baseYaw = buildingTf != null ? buildingTf.eulerAngles.y : ActiveOutpostYawDegrees;

            int tripwireIdx = 0;
            for (int i = 0; i < props.Count; i++)
            {
                OutpostDressingPropSpec spec = props[i];
                Vector3 targetPos = new Vector3(spec.WorldPosition.X, spec.WorldPosition.Y, spec.WorldPosition.Z);
                Quaternion rot = Quaternion.Euler(0f, spec.YawDegrees, 0f);

                if (spec.IsLootChest)
                {
                    if (TryPickInteriorChestSpot(buildingTf, targetPos, out Vector3 interiorChestPos, out Quaternion interiorChestRot))
                    {
                        targetPos = interiorChestPos;
                        rot = interiorChestRot;
                    }
                    else
                    {
                        targetPos = GroundWorldPoint(targetPos);
                    }

                    GameObject chestGo = InstantiatePropOrFallback(spec.PropId, targetPos, rot, root, isChest: true);
                    chestGo.name = $"RaiderOutpostChest_{buildingId}";
                    RaiderOutpostChestInteractable chest = chestGo.GetComponent<RaiderOutpostChestInteractable>();
                    if (chest == null)
                    {
                        chest = chestGo.AddComponent<RaiderOutpostChestInteractable>();
                    }

                    chest.Configure(buildingId, sectorRiskTier, isNight, raidSeed);
                    OutpostChest = chest;
                    continue;
                }

                if (spec.IsTripwire)
                {
                    // Issue #207: Validate tripwire ground/NavMesh clearance so it never floats on vans, fences, or roofs.
                    if (!TryResolveClearExteriorPropPosition(
                            buildingCenterSim,
                            baseYaw,
                            spec.LocalOffset,
                            halfX,
                            halfZ,
                            new Vector3(0.88f, 0.25f, 0.28f),
                            requireNavMesh: true,
                            out Vector3 grounded))
                    {
                        continue;
                    }

                    GameObject twGo = InstantiatePropOrFallback(spec.PropId, grounded, rot, root, isTripwire: true);
                    twGo.name = $"RaiderTripwire_{tripwireIdx:D2}";
                    RaiderTripwireInteractable tw = twGo.GetComponent<RaiderTripwireInteractable>();
                    if (tw == null)
                    {
                        tw = twGo.AddComponent<RaiderTripwireInteractable>();
                    }

                    tw.Configure(tripwireIdx, spec.NoiseRadiusMeters, isHostAuthority ? this : null);
                    _tripwires.Add(tw);
                    tripwireIdx++;
                    continue;
                }

                Vector3 propHalfExtents = ResolveExteriorPropHalfExtents(spec.PropId);
                bool isBanner = string.Equals(spec.PropId, RaiderOutpostPlanner.PropBanner, StringComparison.Ordinal);
                if (!TryResolveClearExteriorPropPosition(
                        buildingCenterSim,
                        baseYaw,
                        spec.LocalOffset,
                        halfX,
                        halfZ,
                        propHalfExtents,
                        requireNavMesh: !isBanner,
                        out Vector3 exteriorPos))
                {
                    continue;
                }

                GameObject propGo = InstantiatePropOrFallback(spec.PropId, exteriorPos, rot, root);
                propGo.name = $"OutpostProp_{spec.PropId}_{i:D2}";

                // Record fortification footprint immediately and sync PhysX so subsequent props & Raiders stay strictly clear.
                if (!isBanner)
                {
                    Physics.SyncTransforms();
                    Collider[] propCols = propGo.GetComponentsInChildren<Collider>(includeInactive: false);
                    bool hasBounds = false;
                    Bounds combinedBounds = default;
                    for (int c = 0; c < propCols.Length; c++)
                    {
                        Collider propCol = propCols[c];
                        if (propCol == null || !propCol.enabled || propCol.isTrigger)
                        {
                            continue;
                        }

                        if (propCol is MeshCollider mc && (mc.sharedMesh == null || mc.sharedMesh.bounds.size.sqrMagnitude <= 0.00001f))
                        {
                            continue;
                        }

                        Bounds cb = propCol.bounds;
                        if (cb.size.sqrMagnitude <= 0.00001f)
                        {
                            continue;
                        }

                        if (!hasBounds)
                        {
                            combinedBounds = cb;
                            hasBounds = true;
                        }
                        else
                        {
                            combinedBounds.Encapsulate(cb);
                        }
                    }

                    if (hasBounds)
                    {
                        _spawnedFortificationBounds.Add(combinedBounds);
                    }
                    else
                    {
                        _spawnedFortificationBounds.Add(new Bounds(exteriorPos + Vector3.up * propHalfExtents.y, propHalfExtents * 2f));
                    }
                }

                if (string.Equals(spec.PropId, RaiderOutpostPlanner.PropBurnBarrel, StringComparison.Ordinal))
                {
                    AttachBurnBarrelEffects(propGo.transform, enablePointLight: spec.IsLightSource);
                }
            }
        }

        private static Vector3 ResolveExteriorPropHalfExtents(string propId)
        {
            if (string.Equals(propId, RaiderOutpostPlanner.PropSandbagCluster, StringComparison.Ordinal))
            {
                return new Vector3(1.18f, 0.36f, 0.32f);
            }

            if (string.Equals(propId, RaiderOutpostPlanner.PropJerseyBarrier, StringComparison.Ordinal))
            {
                return new Vector3(1.15f, 0.50f, 0.42f);
            }

            if (string.Equals(propId, RaiderOutpostPlanner.PropBurnBarrel, StringComparison.Ordinal))
            {
                return new Vector3(0.36f, 0.50f, 0.36f);
            }

            if (string.Equals(propId, RaiderOutpostPlanner.PropBanner, StringComparison.Ordinal))
            {
                return new Vector3(0.35f, 1.0f, 0.35f);
            }

            return new Vector3(0.65f, 0.45f, 0.45f);
        }

        private bool TryResolveClearExteriorPropPosition(
            SimVector3 buildingCenter,
            float baseYawDegrees,
            SimVector3 nominalLocalOffset,
            float halfX,
            float halfZ,
            Vector3 propHalfExtents,
            bool requireNavMesh,
            out Vector3 resolvedPos)
        {
            resolvedPos = Vector3.zero;
            List<SimVector3> candidates = RaiderOutpostSpawnRules.BuildDressingFallbackWorldPositions(
                buildingCenter, baseYawDegrees, nominalLocalOffset, halfX, halfZ);
            Quaternion propRot = Quaternion.Euler(0f, baseYawDegrees, 0f);
            bool hasAnyNavMesh = requireNavMesh && NavMesh.SamplePosition(
                new Vector3(buildingCenter.X, buildingCenter.Y, buildingCenter.Z),
                out _,
                22f,
                NavMesh.AllAreas);

            for (int i = 0; i < candidates.Count; i++)
            {
                Vector3 raw = new Vector3(candidates[i].X, candidates[i].Y, candidates[i].Z);
                if (!EnemySpawnClearance.TryFindSupportSurfaceHeight(
                        raw,
                        null,
                        _clearanceRayBuffer,
                        out float supportY,
                        maxAboveMeters: 1.5f,
                        maxBelowMeters: 2.0f))
                {
                    continue;
                }

                Vector3 grounded = new Vector3(raw.x, supportY, raw.z);
                if (EnemySpawnClearance.IsStandingOnExcludedStructure(grounded, null, _clearanceRayBuffer) ||
                    EnemySpawnClearance.IsStandingOnVehicleOrObstacleRoof(grounded, null, _clearanceRayBuffer))
                {
                    continue;
                }

                if (hasAnyNavMesh)
                {
                    if (!NavMesh.SamplePosition(grounded, out NavMeshHit navHit, 1.8f, NavMesh.AllAreas) ||
                        Mathf.Abs(navHit.position.y - supportY) > 0.65f)
                    {
                        continue;
                    }

                    grounded = navHit.position;
                }

                // Keep exterior doorways unobstructed so players and Raiders never wedge on sandbags/barriers.
                bool tooCloseToDoor = false;
                for (int d = 0; d < _doorwayZonesBuffer.Count; d++)
                {
                    Vector3 doorPos = _doorwayZonesBuffer[d].HingePos;
                    float dx = grounded.x - doorPos.x;
                    float dz = grounded.z - doorPos.z;
                    float minDoorClear = Mathf.Max(propHalfExtents.x, propHalfExtents.z) + 1.5f;
                    if ((dx * dx) + (dz * dz) < minDoorClear * minDoorClear)
                    {
                        tooCloseToDoor = true;
                        break;
                    }
                }

                if (tooCloseToDoor)
                {
                    continue;
                }

                if (OverlapsSpawnedFortificationBounds(grounded, Mathf.Max(propHalfExtents.x, propHalfExtents.z)) ||
                    OverlapsExistingSolidForProp(grounded, propHalfExtents, propRot))
                {
                    continue;
                }

                resolvedPos = grounded;
                return true;
            }

            return false;
        }

        private bool OverlapsExistingSolidForProp(Vector3 footPos, Vector3 halfExtents, Quaternion rot)
        {
            Vector3 center = footPos + Vector3.up * (halfExtents.y + 0.14f);
            Vector3 queryExtents = new Vector3(
                Mathf.Max(0.20f, halfExtents.x),
                Mathf.Max(0.18f, halfExtents.y - 0.08f),
                Mathf.Max(0.20f, halfExtents.z));
            int count = Physics.OverlapBoxNonAlloc(
                center,
                queryExtents,
                _chestOverlapBuffer,
                rot,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider c = _chestOverlapBuffer[i];
                if (c == null || !c.enabled || c.isTrigger || c is TerrainCollider)
                {
                    continue;
                }

                if (EnemySpawnClearance.IsGroundLikeCollider(c))
                {
                    continue;
                }

                return true;
            }

            return false;
        }

        private bool OverlapsSpawnedFortificationBounds(Vector3 footPos, float paddingMeters)
        {
            for (int i = 0; i < _spawnedFortificationBounds.Count; i++)
            {
                Bounds b = _spawnedFortificationBounds[i];
                if (footPos.x >= b.min.x - paddingMeters && footPos.x <= b.max.x + paddingMeters &&
                    footPos.z >= b.min.z - paddingMeters && footPos.z <= b.max.z + paddingMeters &&
                    footPos.y <= b.max.y + 0.4f && footPos.y + 1.8f >= b.min.y - 0.2f)
                {
                    return true;
                }
            }

            return false;
        }

        private void SpawnOutpostRaiders(
            RaidGameCoordinator coordinator,
            float worldSizeMeters,
            int raidSeed)
        {
            Transform root = GetOrCreateRaidersContainer();
            IReadOnlyList<RaiderRole> roster = ActivePlan.Roster;
            float baseYaw = ActivePlan.Building.YawDegrees;
            float halfX = ActivePlan.Building.FootprintHalfWidthX;
            float halfZ = ActivePlan.Building.FootprintHalfDepthZ;
            RoamBehaviorConfig outpostRoam = RaiderOutpostSpawnRules.ComputeOutpostRoamConfig(worldSizeMeters);
            _spawnedRaiderPositions.Clear();
            _reusableSpawnPath ??= new NavMeshPath();

            bool hasReachabilityAnchor = TryResolveOutpostReachabilityAnchor(out Vector3 outpostAnchor);

            for (int i = 0; i < roster.Count; i++)
            {
                RaiderRole role = roster[i];
                GameObject template = ResolveRaiderPrefabForRole(role, out bool templateIsSceneObject);
                if (template == null)
                {
                    continue;
                }

                int raiderId = 4000 + i;
                if (!TryPickClearOutpostRaiderSpawnPosition(
                        i,
                        roster.Count,
                        halfX,
                        halfZ,
                        baseYaw,
                        raidSeed,
                        hasReachabilityAnchor,
                        outpostAnchor,
                        out Vector3 validPos))
                {
                    continue;
                }

                Quaternion rot = Quaternion.Euler(0f, baseYaw + (i * 65f), 0f);
                RaiderEnemyController raider = SpawnConfiguredRaider(
                    template,
                    templateIsSceneObject,
                    root,
                    $"OutpostRaider_{role}_{i:D2}",
                    validPos,
                    rot,
                    raiderId,
                    role,
                    isOutpostRaider: true,
                    squadId: 1,
                    roamConfig: outpostRoam,
                    coordinator: coordinator);
                if (raider != null)
                {
                    _outpostRaiders.Add(raider);
                    _allDynamicRaiders.Add(raider);
                    Vector3 actualPos = raider.transform.position;
                    _spawnedRaiderPositions.Add(new SimVector3(actualPos.x, actualPos.y, actualPos.z));
                }
            }
        }

        private bool TryResolveOutpostReachabilityAnchor(out Vector3 anchor)
        {
            anchor = ActiveOutpostCenter;
            IReadOnlyList<SimVector3> floorPts = ActivePlan != null && ActivePlan.Building != null
                ? ActivePlan.Building.GroundFloorSpawnPoints
                : null;
            // Prefer an exterior doorway-adjacent yard point so exterior guards stay connected to the yard & entrance.
            for (int d = 0; d < _doorwayZonesBuffer.Count; d++)
            {
                Vector3 hinge = _doorwayZonesBuffer[d].HingePos;
                Vector3 outward = new Vector3(hinge.x - ActiveOutpostCenter.x, 0f, hinge.z - ActiveOutpostCenter.z);
                if (outward.sqrMagnitude < 0.1f)
                {
                    continue;
                }

                outward.Normalize();
                Vector3 probe = hinge + outward * 2.2f;
                if (NavMesh.SamplePosition(probe, out NavMeshHit hit, 2.5f, NavMesh.AllAreas) &&
                    Mathf.Abs(hit.position.y - ActiveOutpostCenter.y) <= 1.5f &&
                    !EnemySpawnClearance.IsStandingOnExcludedStructure(hit.position, null, _clearanceRayBuffer))
                {
                    anchor = hit.position;
                    return true;
                }
            }

            if (floorPts != null)
            {
                for (int i = 0; i < floorPts.Count; i++)
                {
                    Vector3 fp = new Vector3(floorPts[i].X, floorPts[i].Y, floorPts[i].Z);
                    if (NavMesh.SamplePosition(fp, out NavMeshHit hit, 1.8f, NavMesh.AllAreas) &&
                        !EnemySpawnClearance.IsStandingOnExcludedStructure(hit.position, null, _clearanceRayBuffer))
                    {
                        anchor = hit.position;
                        return true;
                    }
                }
            }

            if (NavMesh.SamplePosition(ActiveOutpostCenter, out NavMeshHit fallbackHit, 10f, NavMesh.AllAreas) &&
                !EnemySpawnClearance.IsStandingOnExcludedStructure(fallbackHit.position, null, _clearanceRayBuffer))
            {
                anchor = fallbackHit.position;
                return true;
            }

            return false;
        }

        private bool TryPickClearOutpostRaiderSpawnPosition(
            int index,
            int totalCount,
            float halfX,
            float halfZ,
            float baseYawDegrees,
            int raidSeed,
            bool hasReachabilityAnchor,
            Vector3 outpostAnchor,
            out Vector3 validPos)
        {
            validPos = ActiveOutpostCenter;
            IReadOnlyList<SimVector3> floorPts = ActivePlan.Building.GroundFloorSpawnPoints;
            if (index == 0 && floorPts != null && floorPts.Count > 0)
            {
                // Leader starts inside/near a verified unobstructed ground-floor room spot defending the locked chest.
                for (int i = 0; i < floorPts.Count; i++)
                {
                    Vector3 fp = new Vector3(floorPts[i].X, floorPts[i].Y, floorPts[i].Z);
                    if (TryAcceptRaiderSpawnCandidate(fp, maxNavSnap: 1.6f, requirePath: false, outpostAnchor, out validPos))
                    {
                        return true;
                    }
                }
            }

            SimVector3 centerSim = new SimVector3(ActiveOutpostCenter.x, ActiveOutpostCenter.y, ActiveOutpostCenter.z);
            List<SimVector3> ringCandidates = RaiderOutpostSpawnRules.BuildGuardRingCandidates(
                centerSim, halfX, halfZ, baseYawDegrees, index, totalCount, raidSeed);
            for (int i = 0; i < ringCandidates.Count; i++)
            {
                Vector3 raw = new Vector3(ringCandidates[i].X, ringCandidates[i].Y, ringCandidates[i].Z);
                if (TryAcceptRaiderSpawnCandidate(raw, maxNavSnap: 3.2f, requirePath: hasReachabilityAnchor, outpostAnchor, out validPos))
                {
                    return true;
                }
            }

            // Secondary pass without path check (only if closed door / isolated yard corner blocked PathComplete) — still strictly unobstructed!
            for (int i = 0; i < ringCandidates.Count; i++)
            {
                Vector3 raw = new Vector3(ringCandidates[i].X, ringCandidates[i].Y, ringCandidates[i].Z);
                if (TryAcceptRaiderSpawnCandidate(raw, maxNavSnap: 3.2f, requirePath: false, outpostAnchor, out validPos))
                {
                    return true;
                }
            }

            return false;
        }

        private bool TryAcceptRaiderSpawnCandidate(
            Vector3 rawPos,
            float maxNavSnap,
            bool requirePath,
            Vector3 outpostAnchor,
            out Vector3 acceptedPos)
        {
            acceptedPos = rawPos;
            Vector3 grounded = rawPos;
            if (EnemySpawnClearance.TryFindSupportSurfaceHeight(
                    rawPos,
                    null,
                    _clearanceRayBuffer,
                    out float supportY,
                    maxAboveMeters: 1.8f,
                    maxBelowMeters: 2.5f))
            {
                grounded.y = supportY;
            }

            if (!NavMesh.SamplePosition(grounded, out NavMeshHit navHit, maxNavSnap, NavMesh.AllAreas))
            {
                return false;
            }

            if (Mathf.Abs(navHit.position.y - grounded.y) > 1.0f)
            {
                return false;
            }

            Vector3 navPos = navHit.position;
            if (OverlapsSpawnedFortificationBounds(navPos, paddingMeters: 0.45f))
            {
                return false;
            }

            if (EnemySpawnClearance.IsPositionObstructed(
                    navPos,
                    EnemyClearanceMode.SpawnStrict,
                    EnemySpawnClearance.RaiderProbeRadiusMeters,
                    EnemySpawnClearance.DefaultProbeHeightMeters,
                    null,
                    _clearanceOverlapBuffer,
                    _clearanceRayBuffer))
            {
                return false;
            }

            var simNavPos = new SimVector3(navPos.x, navPos.y, navPos.z);
            if (!RaiderOutpostSpawnRules.HasMinimumSpacingXZ(simNavPos, _spawnedRaiderPositions, RaiderOutpostSpawnRules.MinRaiderSpacingMeters))
            {
                return false;
            }

            if (requirePath && !EnemySpawnClearance.IsNavMeshReachableFromAnchor(navPos, outpostAnchor, _reusableSpawnPath))
            {
                return false;
            }

            acceptedPos = navPos;
            return true;
        }

        private RaiderEnemyController SpawnConfiguredRaider(
            GameObject template,
            bool templateIsSceneObject,
            Transform parent,
            string instanceName,
            Vector3 worldPos,
            Quaternion rotation,
            int raiderId,
            RaiderRole role,
            bool isOutpostRaider,
            int squadId,
            RoamBehaviorConfig roamConfig,
            RaidGameCoordinator coordinator)
        {
            if (NavMesh.SamplePosition(worldPos, out NavMeshHit navHit, 4.0f, NavMesh.AllAreas) &&
                Mathf.Abs(navHit.position.y - worldPos.y) <= 1.25f &&
                !EnemySpawnClearance.IsStandingOnExcludedStructure(navHit.position, null, _clearanceRayBuffer))
            {
                worldPos = navHit.position;
            }
            else
            {
                // Skip dynamic NavMeshAgent instantiation when no valid NavMesh exists (no blind 24m snap across fences/walls!).
                return null;
            }

            // Issue #109 / #207: Outpost guards must never spawn inside a vehicle, closed prop, roof island, or newly spawned fortification.
            if (!TryResolveObstacleFreeRaiderSpawn(worldPos, out worldPos))
            {
                return null;
            }

            GameObject go;
            if (templateIsSceneObject)
            {
                bool prevActive = template.activeSelf;
                template.SetActive(false);
                go = EnemySpawnClearance.InstantiateWithDisabledNavAgent(
                    template, worldPos, rotation, parent, ref _inactiveSpawnStaging, transform);
                template.SetActive(prevActive);
            }
            else
            {
                go = EnemySpawnClearance.InstantiateWithDisabledNavAgent(
                    template, worldPos, rotation, parent, ref _inactiveSpawnStaging, transform);
            }

            if (go == null)
            {
                return null;
            }

            go.name = instanceName;
            RaiderEnemyController ctrl = go.GetComponent<RaiderEnemyController>();
            if (ctrl == null)
            {
                Destroy(go);
                return null;
            }

            ctrl.ConfigureLivingWorldRoaming(roamConfig, _activeLivingWorldConfig);
            ctrl.ConfigureRaiderRole(raiderId, role, isDynamicRaider: true, isOutpostRaider: isOutpostRaider, squadId: squadId);
            go.SetActive(true);
            // Issue #207: Do NOT Warp back to raw worldPos after ResetForNewRaid — preserve ResetForNewRaid's clearance relocation!
            ctrl.ResetForNewRaid(raiderId ^ (ActivePlan != null ? ActivePlan.RaidSeed : 1));

            coordinator?.RegisterDynamicRaider(ctrl);
            return ctrl;
        }

        private bool TryResolveObstacleFreeRaiderSpawn(Vector3 navPos, out Vector3 clearPos)
        {
            clearPos = navPos;
            if (!OverlapsSpawnedFortificationBounds(navPos, paddingMeters: 0.45f) &&
                !EnemySpawnClearance.IsPositionObstructed(
                    navPos,
                    EnemyClearanceMode.SpawnStrict,
                    EnemySpawnClearance.RaiderProbeRadiusMeters,
                    EnemySpawnClearance.DefaultProbeHeightMeters,
                    null,
                    _clearanceOverlapBuffer,
                    _clearanceRayBuffer))
            {
                return true;
            }

            _reusableSpawnPath ??= new NavMeshPath();
            if (EnemySpawnClearance.TryFindClearPosition(
                    navPos,
                    RaiderSpawnClearanceSearchRadiusMeters,
                    requireNavMesh: true,
                    EnemySpawnClearance.RaiderProbeRadiusMeters,
                    EnemySpawnClearance.DefaultProbeHeightMeters,
                    null,
                    _clearanceOverlapBuffer,
                    _clearanceRayBuffer,
                    out clearPos,
                    requirePathFromOrigin: true,
                    pathOrigin: navPos,
                    reusablePath: _reusableSpawnPath,
                    maxVerticalDeltaMeters: 1.0f) &&
                !OverlapsSpawnedFortificationBounds(clearPos, paddingMeters: 0.45f))
            {
                return true;
            }

            clearPos = navPos;
            return !OverlapsSpawnedFortificationBounds(navPos, paddingMeters: 0.25f) &&
                   !EnemySpawnClearance.IsPositionObstructed(
                       navPos,
                       EnemyClearanceMode.EmbeddedOnly,
                       EnemySpawnClearance.RaiderProbeRadiusMeters,
                       EnemySpawnClearance.DefaultProbeHeightMeters,
                       null,
                       _clearanceOverlapBuffer,
                       _clearanceRayBuffer);
        }

        private GameObject ResolveRaiderPrefabForRole(RaiderRole role, out bool isSceneObject)
        {
            int idx = Mathf.Clamp((int)role, 0, _cachedRolePrefabs.Length - 1);
            if (!_rolePrefabAttempted[idx])
            {
                _rolePrefabAttempted[idx] = true;
                _cachedRolePrefabs[idx] = Resources.Load<GameObject>($"Enemies/Raider_{role}");
                if (_cachedRolePrefabs[idx] == null)
                {
                    Debug.LogWarning($"[RaiderOutpostRuntime] Role prefab 'Enemies/Raider_{role}' missing; falling back to 'Enemies/Raider_Hostile'.");
                }
            }

            if (_cachedRolePrefabs[idx] != null)
            {
                isSceneObject = false;
                return _cachedRolePrefabs[idx];
            }

            if (!_fallbackRaiderPrefabAttempted)
            {
                _fallbackRaiderPrefabAttempted = true;
                _cachedFallbackRaiderPrefab = Resources.Load<GameObject>("Enemies/Raider_Hostile");
            }

            if (_cachedFallbackRaiderPrefab != null)
            {
                isSceneObject = false;
                return _cachedFallbackRaiderPrefab;
            }

            RaiderEnemyController existing = FindAnyObjectByType<RaiderEnemyController>(FindObjectsInactive.Include);
            if (existing != null)
            {
                isSceneObject = true;
                return existing.gameObject;
            }

            isSceneObject = false;
            return null;
        }

        private GameObject InstantiatePropOrFallback(
            string propId,
            Vector3 worldPos,
            Quaternion rotation,
            Transform parent,
            bool isChest = false,
            bool isTripwire = false)
        {
            GameObject prefab = Resources.Load<GameObject>($"Props/{propId}");
            if (prefab != null)
            {
                GameObject inst = Instantiate(prefab, worldPos, rotation, parent);
                Renderer[] renderers = inst.GetComponentsInChildren<Renderer>(includeInactive: false);
                ZseRenderingLayers.ApplyRendererLayerMask(renderers, ZseRenderingLayers.EnvironmentMask);
                SeatLowestRendererAt(inst.transform, renderers, worldPos.y + 0.002f);
                AttachCarvingNavMeshObstacleIfFortification(inst, propId);
                return inst;
            }

            Debug.LogWarning($"[RaiderOutpostRuntime] Prop prefab 'Props/{propId}' missing; using procedural fallback.");
            EnsureFallbackMaterials();
            var root = new GameObject(propId);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(worldPos, rotation);

            if (isChest)
            {
                BuildFallbackChest(root.transform);
            }
            else if (isTripwire)
            {
                BuildFallbackTripwire(root.transform);
            }
            else if (string.Equals(propId, RaiderOutpostPlanner.PropBurnBarrel, StringComparison.Ordinal))
            {
                BuildFallbackBurnBarrel(root.transform);
            }
            else if (string.Equals(propId, RaiderOutpostPlanner.PropBanner, StringComparison.Ordinal))
            {
                BuildFallbackBanner(root.transform);
            }
            else
            {
                BuildFallbackBarricade(root.transform);
            }

            ZseRenderingLayers.ApplyRendererLayerMask(root.transform, ZseRenderingLayers.EnvironmentMask);
            AttachCarvingNavMeshObstacleIfFortification(root, propId);
            return root;
        }

        /// <summary>
        /// Issue #154: Runtime-spawned exterior fortifications (JerseyBarrier, SandbagCluster, BurnBarrel) are placed
        /// after NavMesh baking. Adding a stationary carving NavMeshObstacle prevents Raiders and Zombies from routing
        /// through them and triggering obstacle-watchdog teleport loops.
        /// </summary>
        private static void AttachCarvingNavMeshObstacleIfFortification(GameObject propGo, string propId)
        {
            if (propGo == null || string.IsNullOrEmpty(propId))
            {
                return;
            }

            bool isExteriorFortification =
                string.Equals(propId, RaiderOutpostPlanner.PropJerseyBarrier, StringComparison.Ordinal) ||
                string.Equals(propId, RaiderOutpostPlanner.PropSandbagCluster, StringComparison.Ordinal) ||
                string.Equals(propId, RaiderOutpostPlanner.PropBurnBarrel, StringComparison.Ordinal);
            if (!isExteriorFortification || propGo.GetComponent<NavMeshObstacle>() != null)
            {
                return;
            }

            Collider[] cols = propGo.GetComponentsInChildren<Collider>(includeInactive: false);
            Collider singleSolidCol = null;
            int solidCount = 0;
            bool hasCombined = false;
            Bounds combinedLocal = default;

            for (int i = 0; i < cols.Length; i++)
            {
                Collider col = cols[i];
                if (col == null || !col.enabled || col.isTrigger)
                {
                    continue;
                }

                if (col is MeshCollider mc && (mc.sharedMesh == null || mc.sharedMesh.bounds.size.sqrMagnitude <= 0.00001f))
                {
                    continue;
                }

                singleSolidCol = col;
                solidCount++;

                // Issue #207: Compute tight local-space bounds (never copying inflated world-space AABBs onto rotated child colliders!).
                EnemySpawnClearance.ComputeLocalColliderBounds(propGo.transform, col, out Vector3 lc, out Vector3 ls);
                var subBounds = new Bounds(lc, ls);
                if (!hasCombined)
                {
                    combinedLocal = subBounds;
                    hasCombined = true;
                }
                else
                {
                    combinedLocal.Encapsulate(subBounds);
                }
            }

            if (solidCount == 0 || !hasCombined)
            {
                return;
            }

            NavMeshObstacle obstacle = propGo.AddComponent<NavMeshObstacle>();
            if (solidCount == 1 && singleSolidCol is CapsuleCollider cap && singleSolidCol.transform == propGo.transform)
            {
                obstacle.shape = NavMeshObstacleShape.Capsule;
                obstacle.center = cap.center;
                obstacle.radius = cap.radius;
                obstacle.height = cap.height;
            }
            else if (solidCount == 1 && singleSolidCol is BoxCollider box && singleSolidCol.transform == propGo.transform)
            {
                obstacle.shape = NavMeshObstacleShape.Box;
                obstacle.center = box.center;
                obstacle.size = box.size;
            }
            else
            {
                obstacle.shape = NavMeshObstacleShape.Box;
                obstacle.center = combinedLocal.center;
                obstacle.size = combinedLocal.size;
            }

            obstacle.carveOnlyStationary = true;
            obstacle.carvingMoveThreshold = 0.1f;
            obstacle.carvingTimeToStationary = 0.1f;
            obstacle.carving = true;
        }

        private void BuildFallbackChest(Transform parent)
        {
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.transform.SetParent(parent, false);
            body.transform.localPosition = new Vector3(0f, 0.24f, 0f);
            body.transform.localScale = new Vector3(1.12f, 0.48f, 0.62f);
            AssignMat(body, _fallbackPropDarkMat);

            var lid = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lid.name = "ChestLid";
            lid.transform.SetParent(parent, false);
            lid.transform.localPosition = new Vector3(0f, 0.52f, 0f);
            lid.transform.localScale = new Vector3(1.15f, 0.10f, 0.65f);
            Destroy(lid.GetComponent<Collider>());
            AssignMat(lid, _fallbackPropYellowMat);
        }

        private void BuildFallbackTripwire(Transform parent)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                var stake = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                stake.transform.SetParent(parent, false);
                stake.transform.localPosition = new Vector3(side * 0.80f, 0.17f, 0f);
                stake.transform.localScale = new Vector3(0.05f, 0.17f, 0.05f);
                Destroy(stake.GetComponent<Collider>());
                AssignMat(stake, _fallbackPropDarkMat);
            }

            var wire = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            wire.transform.SetParent(parent, false);
            wire.transform.localPosition = new Vector3(0f, 0.22f, 0f);
            wire.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            wire.transform.localScale = new Vector3(0.015f, 0.80f, 0.015f);
            Destroy(wire.GetComponent<Collider>());
            AssignMat(wire, _fallbackPropYellowMat);

            for (int c = -1; c <= 1; c++)
            {
                var can = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                can.transform.SetParent(parent, false);
                can.transform.localPosition = new Vector3(c * 0.16f, 0.16f, 0f);
                can.transform.localScale = new Vector3(0.07f, 0.06f, 0.07f);
                Destroy(can.GetComponent<Collider>());
                AssignMat(can, _fallbackPropRedMat);
            }
        }

        private void BuildFallbackBurnBarrel(Transform parent)
        {
            var barrel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            barrel.transform.SetParent(parent, false);
            barrel.transform.localPosition = new Vector3(0f, 0.44f, 0f);
            barrel.transform.localScale = new Vector3(0.58f, 0.44f, 0.58f);
            AssignMat(barrel, _fallbackPropDarkMat);
        }

        private void BuildFallbackBanner(Transform parent)
        {
            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.transform.SetParent(parent, false);
            pole.transform.localPosition = new Vector3(0f, 1.08f, 0f);
            pole.transform.localScale = new Vector3(0.06f, 1.08f, 0.06f);
            Destroy(pole.GetComponent<Collider>());
            AssignMat(pole, _fallbackPropDarkMat);

            var cloth = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cloth.transform.SetParent(parent, false);
            cloth.transform.localPosition = new Vector3(0f, 1.65f, 0.05f);
            cloth.transform.localScale = new Vector3(0.95f, 0.82f, 0.03f);
            Destroy(cloth.GetComponent<Collider>());
            AssignMat(cloth, _fallbackPropCanvasMat);

            var stripe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stripe.transform.SetParent(parent, false);
            stripe.transform.localPosition = new Vector3(0f, 1.65f, 0.07f);
            stripe.transform.localScale = new Vector3(0.95f, 0.16f, 0.02f);
            Destroy(stripe.GetComponent<Collider>());
            AssignMat(stripe, _fallbackPropRedMat);
        }

        private void BuildFallbackBarricade(Transform parent)
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.SetParent(parent, false);
            wall.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            wall.transform.localScale = new Vector3(1.85f, 0.90f, 0.58f);
            AssignMat(wall, _fallbackPropCanvasMat);
        }

        private static void AssignMat(GameObject go, Material mat)
        {
            if (mat == null) return;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
        }

        private void AttachBurnBarrelEffects(Transform barrelRoot, bool enablePointLight)
        {
            EnsureParticleMaterials();

            // 1. Tall dark landmark smoke plume visible across the entire 600x600m sector (~25-32m rise)
            if (_smokeMaterial != null)
            {
                var smokeGo = new GameObject("OutpostSmokePlume");
                smokeGo.transform.SetParent(barrelRoot, false);
                smokeGo.transform.localPosition = new Vector3(0f, 0.92f, 0f);
                smokeGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

                ParticleSystem ps = smokeGo.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ParticleSystem.MainModule main = ps.main;
                main.playOnAwake = true;
                main.loop = true;
                main.prewarm = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(9.0f, 12.0f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(2.4f, 3.2f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.75f, 1.15f);
                main.startColor = new Color(0.13f, 0.15f, 0.18f, 0.62f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.gravityModifier = -0.02f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 64;

                ParticleSystem.EmissionModule em = ps.emission;
                em.rateOverTime = 5.2f;

                ParticleSystem.ShapeModule shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 8f;
                shape.radius = 0.22f;

                ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1.0f, 1f, 3.8f));

                ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
                col.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(0.15f, 0.16f, 0.19f), 0f),
                        new GradientColorKey(new Color(0.13f, 0.15f, 0.18f), 0.65f),
                        new GradientColorKey(new Color(0.22f, 0.24f, 0.27f), 1f)
                    },
                    new[]
                    {
                        new GradientAlphaKey(0f, 0f),
                        new GradientAlphaKey(0.78f, 0.10f),
                        new GradientAlphaKey(0.56f, 0.72f),
                        new GradientAlphaKey(0f, 1f)
                    });
                col.color = grad;

                ParticleSystemRenderer psr = smokeGo.GetComponent<ParticleSystemRenderer>();
                if (psr != null)
                {
                    psr.sharedMaterial = _smokeMaterial;
                    psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    psr.receiveShadows = false;
                }

                ps.Play();
            }

            // 2. Soft additive flame/ember tongues directly above barrel rim
            if (_flameMaterial != null)
            {
                var flameGo = new GameObject("OutpostBarrelFlames");
                flameGo.transform.SetParent(barrelRoot, false);
                flameGo.transform.localPosition = new Vector3(0f, 0.86f, 0f);
                flameGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

                ParticleSystem ps = flameGo.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ParticleSystem.MainModule main = ps.main;
                main.playOnAwake = true;
                main.loop = true;
                main.prewarm = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.40f, 0.65f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.95f, 1.55f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.44f);
                main.startColor = new Color(1.0f, 0.62f, 0.22f, 0.85f);
                main.gravityModifier = -0.18f;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.maxParticles = 24;

                ParticleSystem.EmissionModule em = ps.emission;
                em.rateOverTime = 16f;

                ParticleSystem.ShapeModule shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 11f;
                shape.radius = 0.20f;

                ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1.0f, 1f, 0.22f));

                ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
                col.enabled = true;
                var flameGrad = new Gradient();
                flameGrad.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(1.0f, 0.86f, 0.42f), 0f),
                        new GradientColorKey(new Color(1.0f, 0.44f, 0.12f), 0.55f),
                        new GradientColorKey(new Color(0.65f, 0.14f, 0.04f), 1f)
                    },
                    new[]
                    {
                        new GradientAlphaKey(0f, 0f),
                        new GradientAlphaKey(0.88f, 0.18f),
                        new GradientAlphaKey(0.45f, 0.72f),
                        new GradientAlphaKey(0f, 1f)
                    });
                col.color = flameGrad;

                ParticleSystemRenderer psr = flameGo.GetComponent<ParticleSystemRenderer>();
                if (psr != null)
                {
                    psr.sharedMaterial = _flameMaterial;
                    psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    psr.receiveShadows = false;
                }

                ps.Play();
            }

            // 3. Forward+ warm flickering fire point light (no shadows!)
            if (enablePointLight)
            {
                var lightGo = new GameObject("BurnBarrelFireLight");
                lightGo.transform.SetParent(barrelRoot, false);
                lightGo.transform.localPosition = new Vector3(0f, 1.18f, 0f);

                Light light = lightGo.AddComponent<Light>();
                light.type = LightType.Point;
                light.shadows = LightShadows.None;
                light.color = new Color(1.0f, 0.48f, 0.15f, 1f);
                light.range = 11.0f;
                light.intensity = _burnBarrelBaseIntensity;
                ZseRenderingLayers.ConfigureLightRenderingLayers(light, ZseRenderingLayers.WorldLightMask);
                _burnBarrelLight = light;
                _flickerSeed = (barrelRoot.position.x * 0.17f) + (barrelRoot.position.z * 0.23f);
            }
        }

        /// <summary>
        /// Issue #122: Validates that an outpost chest footprint (center + rotation) keeps at least
        /// <paramref name="minDoorwayClearanceMeters"/> distance from every ground-floor doorway opening and
        /// <c>DoorLeaf_*</c> swing zone, and avoids staircases. Shared by runtime placement and automated tests.
        /// </summary>
        public static bool IsInteriorChestSpotClearOfDoorways(
            Vector3 chestCenterPos,
            Quaternion chestRot,
            Transform buildingTf,
            float minDoorwayClearanceMeters = OutpostChestMinDoorwayClearanceMeters,
            float minStairClearanceMeters = OutpostChestMinStairClearanceMeters)
        {
            if (buildingTf == null)
            {
                return true;
            }

            var zones = new List<DoorwayKeepOutZone>(16);
            var stairs = new List<Bounds>(4);
            var transforms = new List<Transform>(128);
            CollectGroundFloorKeepOutZones(buildingTf, transforms, zones, stairs);
            float minDoorDist = ComputeMinDoorwayEdgeClearance(chestCenterPos, chestRot, zones);
            if (minDoorDist < minDoorwayClearanceMeters)
            {
                return false;
            }

            float minStairDist = ComputeMinStairEdgeClearance(chestCenterPos, chestRot, stairs);
            return minStairDist >= minStairClearanceMeters;
        }

        private bool TryPickInteriorChestSpot(Transform buildingTf, Vector3 fallbackPos, out Vector3 chestPos)
        {
            return TryPickInteriorChestSpot(buildingTf, fallbackPos, out chestPos, out _);
        }

        /// <summary>
        /// Issue #122: Places the Raider Outpost chest flush against a solid ground-floor interior wall/corner
        /// with >= 1.25m clearance to every doorway opening &amp; DoorLeaf_* swing envelope, clear of stairs,
        /// non-clipping with furniture/walls, and reachable from its open front side.
        /// </summary>
        public bool TryPickInteriorChestSpot(
            Transform buildingTf,
            Vector3 fallbackPos,
            out Vector3 chestPos,
            out Quaternion chestRot)
        {
            chestPos = fallbackPos;
            chestRot = Quaternion.Euler(0f, ActiveOutpostYawDegrees + 180f, 0f);
            if (buildingTf == null)
            {
                return false;
            }

            CollectGroundFloorKeepOutZones(buildingTf, _scanTransformsBuffer, _doorwayZonesBuffer, _stairBoundsBuffer);
            _scanCollidersBuffer.Clear();
            buildingTf.GetComponentsInChildren(includeInactive: false, _scanCollidersBuffer);

            float maxGroundFloorY = buildingTf.position.y + 1.8f;
            float baseYaw = buildingTf.eulerAngles.y;
            Vector3 axisRight = buildingTf.right;
            axisRight.y = 0f;
            axisRight = axisRight.sqrMagnitude > 0.001f ? axisRight.normalized : Vector3.right;
            Vector3 axisFwd = buildingTf.forward;
            axisFwd.y = 0f;
            axisFwd = axisFwd.sqrMagnitude > 0.001f ? axisFwd.normalized : Vector3.forward;

            bool hasAnyNavMesh = NavMesh.SamplePosition(buildingTf.position, out _, 18f, NavMesh.AllAreas);
            bool foundValid = false;
            float bestScore = float.MinValue;
            Vector3 bestPos = fallbackPos;
            Quaternion bestRot = chestRot;

            bool foundFallback = false;
            float bestFallbackDoorDist = -1f;
            Vector3 bestFallbackPos = fallbackPos;
            Quaternion bestFallbackRot = chestRot;

            // Scan ALL ground-floor Floor_* tiles (never stop at 12 so back-room walls/corners are always considered).
            for (int i = 0; i < _scanCollidersBuffer.Count; i++)
            {
                Collider floorCol = _scanCollidersBuffer[i];
                if (floorCol == null || floorCol.isTrigger || !EnemySpawnClearance.IsFloorTileOrCombinedShellName(floorCol.gameObject.name))
                {
                    continue;
                }

                Bounds fb = floorCol.bounds;
                if (fb.max.y > maxGroundFloorY || fb.size.x < 1.1f || fb.size.z < 1.1f)
                {
                    continue;
                }

                Vector3 tileCenter = new Vector3(fb.center.x, fb.max.y, fb.center.z);

                // Tier 1: Wall-flush candidates along all 4 building-local cardinal directions (plus slight corner shifts).
                for (int d = 0; d < 4; d++)
                {
                    Vector3 outDir = d == 0 ? axisFwd : (d == 1 ? -axisFwd : (d == 2 ? axisRight : -axisRight));
                    Vector3 tangent = (d < 2) ? axisRight : axisFwd;
                    if (!TryFindSolidWallHit(tileCenter + Vector3.up * 0.42f, outDir, 1.55f, buildingTf, out RaycastHit wallHit, out bool isExtWall, out bool isWindowWall))
                    {
                        continue;
                    }

                    Vector3 inwardNormal = new Vector3(wallHit.normal.x, 0f, wallHit.normal.z);
                    if (inwardNormal.sqrMagnitude < 0.01f)
                    {
                        inwardNormal = -outDir;
                    }
                    else
                    {
                        inwardNormal.Normalize();
                    }

                    if (Vector3.Dot(inwardNormal, -outDir) < 0.5f)
                    {
                        inwardNormal = -outDir;
                    }

                    float wallOffset = OutpostChestHalfDepthMeters + OutpostChestWallGapMeters;
                    Quaternion candRot = Quaternion.LookRotation(inwardNormal, Vector3.up);

                    for (int s = 0; s < 3; s++)
                    {
                        float slide = s == 0 ? 0f : (s == 1 ? 0.35f : -0.35f);
                        Vector3 rawSpot = wallHit.point + (inwardNormal * wallOffset) + (tangent * slide);
                        EvaluateInteriorChestCandidate(
                            rawSpot,
                            candRot,
                            fb.max.y,
                            buildingTf,
                            isWallFlush: true,
                            isExtWall: isExtWall,
                            isWindowWall: isWindowWall,
                            tangent: tangent,
                            hasAnyNavMesh: hasAnyNavMesh,
                            ref foundValid,
                            ref bestScore,
                            ref bestPos,
                            ref bestRot,
                            ref foundFallback,
                            ref bestFallbackDoorDist,
                            ref bestFallbackPos,
                            ref bestFallbackRot);
                    }
                }

                // Tier 2: Open tile center fallback (only beats Tier 1 if no wall-flush spot satisfies clearance rules).
                EvaluateInteriorChestCandidate(
                    tileCenter,
                    Quaternion.Euler(0f, baseYaw + 180f, 0f),
                    fb.max.y,
                    buildingTf,
                    isWallFlush: false,
                    isExtWall: false,
                    isWindowWall: false,
                    tangent: axisRight,
                    hasAnyNavMesh: hasAnyNavMesh,
                    ref foundValid,
                    ref bestScore,
                    ref bestPos,
                    ref bestRot,
                    ref foundFallback,
                    ref bestFallbackDoorDist,
                    ref bestFallbackPos,
                    ref bestFallbackRot);
            }

            if (foundValid)
            {
                chestPos = bestPos;
                chestRot = bestRot;
                return true;
            }

            if (foundFallback)
            {
                chestPos = bestFallbackPos;
                chestRot = bestFallbackRot;
                return true;
            }

            return false;
        }

        private void EvaluateInteriorChestCandidate(
            Vector3 rawSpot,
            Quaternion candRot,
            float expectedFloorY,
            Transform buildingTf,
            bool isWallFlush,
            bool isExtWall,
            bool isWindowWall,
            Vector3 tangent,
            bool hasAnyNavMesh,
            ref bool foundValid,
            ref float bestScore,
            ref Vector3 bestPos,
            ref Quaternion bestRot,
            ref bool foundFallback,
            ref float bestFallbackDoorDist,
            ref Vector3 bestFallbackPos,
            ref Quaternion bestFallbackRot)
        {
            if (!TryResolveGroundFloorSupportY(rawSpot, expectedFloorY, buildingTf, out float floorY))
            {
                return;
            }

            Vector3 candPos = new Vector3(rawSpot.x, floorY, rawSpot.z);
            if (IsChestFootprintObstructed(candPos, candRot, buildingTf))
            {
                return;
            }

            // Require walkable room access in front of the chest so players never get stuck trying to open it.
            Vector3 frontPos = candPos + (candRot * Vector3.forward) * (OutpostChestHalfDepthMeters + 0.48f);
            if (!TryResolveGroundFloorSupportY(frontPos, floorY, buildingTf, out _) ||
                IsFrontAccessObstructed(frontPos, candRot, buildingTf))
            {
                return;
            }

            if (hasAnyNavMesh &&
                (!NavMesh.SamplePosition(frontPos, out NavMeshHit navHit, 0.90f, NavMesh.AllAreas) ||
                 Mathf.Abs(navHit.position.y - floorY) > 0.35f))
            {
                return;
            }

            float minDoorClearance = ComputeMinDoorwayEdgeClearance(candPos, candRot, _doorwayZonesBuffer);
            float minStairClearance = ComputeMinStairEdgeClearance(candPos, candRot, _stairBoundsBuffer);

            if (minDoorClearance > bestFallbackDoorDist)
            {
                bestFallbackDoorDist = minDoorClearance;
                bestFallbackPos = candPos;
                bestFallbackRot = candRot;
                foundFallback = true;
            }

            if (minDoorClearance < OutpostChestMinDoorwayClearanceMeters ||
                minStairClearance < OutpostChestMinStairClearanceMeters)
            {
                return;
            }

            float score = isWallFlush ? 50f : 0f;
            if (isExtWall) score += 10f;
            if (isWindowWall) score -= 6f;

            // Bonus for tucking neatly near a room corner (perpendicular solid wall within 1.15m).
            if (isWallFlush &&
                (TryFindSolidWallHit(candPos + Vector3.up * 0.42f, tangent, 1.15f, buildingTf, out _, out _, out _) ||
                 TryFindSolidWallHit(candPos + Vector3.up * 0.42f, -tangent, 1.15f, buildingTf, out _, out _, out _)))
            {
                score += 12f;
            }

            // Reward generous clearance from doorways (capped so huge empty halls don't beat tidy corners).
            score += Mathf.Min(minDoorClearance, 4.5f) * 6f;
            score += Mathf.Min(minStairClearance, 3.0f) * 2f;

            if (!foundValid || score > bestScore)
            {
                foundValid = true;
                bestScore = score;
                bestPos = candPos;
                bestRot = candRot;
            }
        }

        private bool TryFindSolidWallHit(
            Vector3 origin,
            Vector3 dir,
            float maxDist,
            Transform buildingTf,
            out RaycastHit bestHit,
            out bool isExtWall,
            out bool isWindowWall)
        {
            bestHit = default;
            isExtWall = false;
            isWindowWall = false;

            int count = Physics.RaycastNonAlloc(origin, dir, _chestRayBuffer, maxDist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = _chestRayBuffer[i];
                Collider c = h.collider;
                if (c == null || c.isTrigger)
                {
                    continue;
                }

                if (buildingTf != null && c.transform != buildingTf && !c.transform.IsChildOf(buildingTf))
                {
                    continue;
                }

                string n = c.gameObject.name;
                bool isWall = EnemySpawnClearance.IsWallOrCombinedWallName(n, out bool ext);
                bool intel = isWall && !ext;
                if (!ext && !intel)
                {
                    continue;
                }

                if (Mathf.Abs(h.normal.y) > 0.35f)
                {
                    continue;
                }

                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    bestHit = h;
                    isExtWall = ext;
                    isWindowWall = n.IndexOf("Win", StringComparison.OrdinalIgnoreCase) >= 0;
                    found = true;
                }
            }

            return found;
        }

        private bool TryResolveGroundFloorSupportY(Vector3 probePos, float expectedFloorY, Transform buildingTf, out float floorY)
        {
            floorY = expectedFloorY;
            Vector3 origin = new Vector3(probePos.x, expectedFloorY + 0.65f, probePos.z);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, _chestRayBuffer, 1.40f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = _chestRayBuffer[i];
                Collider c = h.collider;
                if (c == null || c.isTrigger || !EnemySpawnClearance.IsFloorTileOrCombinedShellName(c.gameObject.name))
                {
                    continue;
                }

                if (buildingTf != null && c.transform != buildingTf && !c.transform.IsChildOf(buildingTf))
                {
                    continue;
                }

                if (Mathf.Abs(h.point.y - expectedFloorY) > 0.35f || h.normal.y < 0.75f)
                {
                    continue;
                }

                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    floorY = h.point.y;
                    found = true;
                }
            }

            return found;
        }

        private bool IsChestFootprintObstructed(Vector3 footPos, Quaternion rot, Transform buildingTf)
        {
            Vector3 boxCenter = footPos + Vector3.up * (OutpostChestHalfHeightMeters + 0.06f);
            Vector3 halfExtents = new Vector3(OutpostChestHalfWidthMeters, OutpostChestHalfHeightMeters - 0.02f, OutpostChestHalfDepthMeters);
            int count = Physics.OverlapBoxNonAlloc(boxCenter, halfExtents, _chestOverlapBuffer, rot, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider c = _chestOverlapBuffer[i];
                if (c == null || c.isTrigger)
                {
                    continue;
                }

                if (EnemySpawnClearance.IsFloorTileOrCombinedShellName(c.gameObject.name) ||
                    c.GetComponentInParent<RaiderEnemyController>() != null ||
                    c.GetComponentInParent<ZombieEnemyController>() != null ||
                    c.GetComponentInParent<ThirdPersonCapsuleController>() != null)
                {
                    continue;
                }

                return true;
            }

            return false;
        }

        private bool IsFrontAccessObstructed(Vector3 frontFootPos, Quaternion rot, Transform buildingTf)
        {
            Vector3 boxCenter = frontFootPos + Vector3.up * 0.65f;
            Vector3 halfExtents = new Vector3(0.42f, 0.55f, 0.36f);
            int count = Physics.OverlapBoxNonAlloc(boxCenter, halfExtents, _chestOverlapBuffer, rot, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider c = _chestOverlapBuffer[i];
                if (c == null || c.isTrigger)
                {
                    continue;
                }

                if (EnemySpawnClearance.IsFloorTileOrCombinedShellName(c.gameObject.name) ||
                    c.GetComponentInParent<RaiderEnemyController>() != null ||
                    c.GetComponentInParent<ZombieEnemyController>() != null ||
                    c.GetComponentInParent<ThirdPersonCapsuleController>() != null)
                {
                    continue;
                }

                return true;
            }

            return false;
        }

        private static void CollectGroundFloorKeepOutZones(
            Transform buildingTf,
            List<Transform> transformsBuffer,
            List<DoorwayKeepOutZone> doorwayZones,
            List<Bounds> stairBounds)
        {
            doorwayZones.Clear();
            stairBounds.Clear();
            transformsBuffer.Clear();
            buildingTf.GetComponentsInChildren(includeInactive: true, transformsBuffer);

            float minY = buildingTf.position.y - 0.6f;
            float maxY = buildingTf.position.y + 2.6f;

            for (int i = 0; i < transformsBuffer.Count; i++)
            {
                Transform t = transformsBuffer[i];
                if (t == null)
                {
                    continue;
                }

                string n = t.name;
                if (n.StartsWith("DoorLeaf_", StringComparison.Ordinal) ||
                    n.StartsWith("PoiDoor_", StringComparison.Ordinal))
                {
                    if (t.position.y < minY || t.position.y > maxY)
                    {
                        continue;
                    }

                    Vector3 leafCenter = t.position;
                    float leafRadius = 0.55f;
                    Collider[] cols = t.GetComponentsInChildren<Collider>(includeInactive: true);
                    bool hasBounds = false;
                    Bounds combined = default;
                    for (int ci = 0; ci < cols.Length; ci++)
                    {
                        if (cols[ci] == null) continue;
                        if (!hasBounds)
                        {
                            combined = cols[ci].bounds;
                            hasBounds = true;
                        }
                        else
                        {
                            combined.Encapsulate(cols[ci].bounds);
                        }
                    }

                    if (!hasBounds)
                    {
                        Renderer[] rends = t.GetComponentsInChildren<Renderer>(includeInactive: true);
                        for (int ri = 0; ri < rends.Length; ri++)
                        {
                            if (rends[ri] == null) continue;
                            if (!hasBounds)
                            {
                                combined = rends[ri].bounds;
                                hasBounds = true;
                            }
                            else
                            {
                                combined.Encapsulate(rends[ri].bounds);
                            }
                        }
                    }

                    if (hasBounds)
                    {
                        leafCenter = combined.center;
                        leafRadius = Mathf.Clamp(Mathf.Max(combined.extents.x, combined.extents.z), 0.40f, 0.90f);
                    }

                    doorwayZones.Add(new DoorwayKeepOutZone
                    {
                        HingePos = t.position,
                        LeafCenter = leafCenter,
                        LeafHorizontalRadius = leafRadius
                    });
                }
                else if (n.StartsWith("Stair_", StringComparison.Ordinal) || n.StartsWith("StairRampCollider_", StringComparison.Ordinal))
                {
                    Collider col = t.GetComponent<Collider>();
                    if (col != null && col.bounds.min.y <= maxY)
                    {
                        stairBounds.Add(col.bounds);
                        continue;
                    }

                    Renderer rend = t.GetComponentInChildren<Renderer>(includeInactive: false);
                    if (rend != null && rend.bounds.min.y <= maxY)
                    {
                        stairBounds.Add(rend.bounds);
                    }
                }
            }
        }

        private static float ComputeMinDoorwayEdgeClearance(
            Vector3 chestCenterPos,
            Quaternion chestRot,
            List<DoorwayKeepOutZone> doorwayZones)
        {
            if (doorwayZones == null || doorwayZones.Count == 0)
            {
                return float.MaxValue;
            }

            float minDist = float.MaxValue;
            for (int i = 0; i < doorwayZones.Count; i++)
            {
                DoorwayKeepOutZone dz = doorwayZones[i];
                // Distance from chest OBB edge to both the door hinge/opening envelope AND the current open/closed leaf center.
                float distToHinge = DistanceToChestObbXZ(chestCenterPos, chestRot, dz.HingePos);
                float distToLeaf = DistanceToChestObbXZ(chestCenterPos, chestRot, dz.LeafCenter) - dz.LeafHorizontalRadius * 0.5f;
                // Keep chest outside the door swing clearance zone too.
                float distToSwingEdge = distToHinge - (OutpostDoorSwingRadiusMeters * 0.25f);
                float d = Mathf.Min(distToHinge, Mathf.Min(distToLeaf, distToSwingEdge));
                if (d < minDist)
                {
                    minDist = d;
                }
            }

            return minDist;
        }

        private static float ComputeMinStairEdgeClearance(
            Vector3 chestCenterPos,
            Quaternion chestRot,
            List<Bounds> stairBounds)
        {
            if (stairBounds == null || stairBounds.Count == 0)
            {
                return float.MaxValue;
            }

            float minDist = float.MaxValue;
            for (int i = 0; i < stairBounds.Count; i++)
            {
                Bounds sb = stairBounds[i];
                Vector3 closest = new Vector3(
                    Mathf.Clamp(chestCenterPos.x, sb.min.x, sb.max.x),
                    chestCenterPos.y,
                    Mathf.Clamp(chestCenterPos.z, sb.min.z, sb.max.z));
                float d = DistanceToChestObbXZ(chestCenterPos, chestRot, closest);
                if (d < minDist)
                {
                    minDist = d;
                }
            }

            return minDist;
        }

        private static float DistanceToChestObbXZ(Vector3 chestCenterPos, Quaternion chestRot, Vector3 worldPt)
        {
            Vector3 delta = worldPt - chestCenterPos;
            delta.y = 0f;
            Vector3 local = Quaternion.Inverse(chestRot) * delta;
            float dx = Mathf.Max(0f, Mathf.Abs(local.x) - OutpostChestHalfWidthMeters);
            float dz = Mathf.Max(0f, Mathf.Abs(local.z) - OutpostChestHalfDepthMeters);
            return Mathf.Sqrt((dx * dx) + (dz * dz));
        }

        private void CollectGroundFloorSpawnPoints(Transform buildingRoot, List<Vector3> results, int maxPoints)
        {
            results.Clear();
            _scanCollidersBuffer.Clear();
            buildingRoot.GetComponentsInChildren(includeInactive: false, _scanCollidersBuffer);

            float minFloorY = buildingRoot.position.y + 1.8f;
            for (int i = 0; i < _scanCollidersBuffer.Count && results.Count < maxPoints; i++)
            {
                Collider col = _scanCollidersBuffer[i];
                if (col == null || col.isTrigger || !EnemySpawnClearance.IsFloorTileOrCombinedShellName(col.gameObject.name))
                {
                    continue;
                }

                Bounds b = col.bounds;
                if (b.max.y > minFloorY)
                {
                    continue;
                }

                bool isCombined = col.gameObject.name.StartsWith("CombinedShell_Floor_", StringComparison.Ordinal);
                if (isCombined)
                {
                    float insetX = Mathf.Min(0.8f, b.extents.x * 0.25f);
                    float insetZ = Mathf.Min(0.8f, b.extents.z * 0.25f);
                    int colsX = b.size.x >= 6.0f ? 3 : 2;
                    int colsZ = b.size.z >= 6.0f ? 3 : 2;
                    for (int ix = 0; ix < colsX && results.Count < maxPoints; ix++)
                    {
                        float px = Mathf.Lerp(b.min.x + insetX, b.max.x - insetX, colsX == 1 ? 0.5f : (float)ix / (colsX - 1));
                        for (int iz = 0; iz < colsZ && results.Count < maxPoints; iz++)
                        {
                            float pz = Mathf.Lerp(b.min.z + insetZ, b.max.z - insetZ, colsZ == 1 ? 0.5f : (float)iz / (colsZ - 1));
                            Vector3 probe = new Vector3(px, b.max.y + 0.08f, pz);
                            if (NavMesh.SamplePosition(probe, out NavMeshHit combinedHit, 1.4f, NavMesh.AllAreas) &&
                                Mathf.Abs(combinedHit.position.y - b.max.y) <= 0.45f &&
                                !EnemySpawnClearance.IsPositionObstructed(
                                    combinedHit.position,
                                    EnemyClearanceMode.SpawnStrict,
                                    EnemySpawnClearance.RaiderProbeRadiusMeters,
                                    EnemySpawnClearance.DefaultProbeHeightMeters,
                                    null,
                                    _clearanceOverlapBuffer,
                                    _clearanceRayBuffer))
                            {
                                results.Add(combinedHit.position);
                            }
                        }
                    }

                    continue;
                }

                Vector3 centerProbe = new Vector3(b.center.x, b.max.y + 0.08f, b.center.z);
                if (NavMesh.SamplePosition(centerProbe, out NavMeshHit hit, 1.8f, NavMesh.AllAreas) &&
                    Mathf.Abs(hit.position.y - b.max.y) <= 0.45f &&
                    !EnemySpawnClearance.IsPositionObstructed(
                        hit.position,
                        EnemyClearanceMode.SpawnStrict,
                        EnemySpawnClearance.RaiderProbeRadiusMeters,
                        EnemySpawnClearance.DefaultProbeHeightMeters,
                        null,
                        _clearanceOverlapBuffer,
                        _clearanceRayBuffer))
                {
                    results.Add(hit.position);
                }

                if (results.Count < maxPoints && b.size.x >= 4.0f && b.size.z >= 4.0f)
                {
                    float ox = Mathf.Min(1.6f, b.extents.x * 0.45f);
                    float oz = Mathf.Min(1.6f, b.extents.z * 0.45f);
                    Vector3 cornerProbe = new Vector3(b.center.x + ox, b.max.y + 0.08f, b.center.z - oz);
                    if (NavMesh.SamplePosition(cornerProbe, out NavMeshHit cHit, 1.6f, NavMesh.AllAreas) &&
                        Mathf.Abs(cHit.position.y - b.max.y) <= 0.45f &&
                        !EnemySpawnClearance.IsPositionObstructed(
                            cHit.position,
                            EnemyClearanceMode.SpawnStrict,
                            EnemySpawnClearance.RaiderProbeRadiusMeters,
                            EnemySpawnClearance.DefaultProbeHeightMeters,
                            null,
                            _clearanceOverlapBuffer,
                            _clearanceRayBuffer))
                    {
                        results.Add(cHit.position);
                    }
                }
            }
        }

        private Transform FindBuildingTransformById(string buildingId)
        {
            if (string.IsNullOrWhiteSpace(buildingId))
            {
                return null;
            }

            GameObject walkableRootGo = GameObject.Find("WalkableNeighborhood");
            if (walkableRootGo != null)
            {
                Transform direct = walkableRootGo.transform.Find(buildingId);
                if (direct != null)
                {
                    return direct;
                }
            }

            BuildingEnemySpawnZone[] zones = FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Exclude);
            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i] != null && string.Equals(zones[i].BuildingId, buildingId, StringComparison.OrdinalIgnoreCase))
                {
                    return zones[i].transform;
                }
            }

            return null;
        }

        private Vector3 GroundWorldPoint(Vector3 pos)
        {
            Terrain activeTerrain = Terrain.activeTerrain;
            float baseY = pos.y;
            bool hasTerrain = false;
            if (activeTerrain != null && activeTerrain.terrainData != null)
            {
                Vector3 tPos = activeTerrain.transform.position;
                Vector3 tSize = activeTerrain.terrainData.size;
                if (pos.x >= tPos.x && pos.x <= tPos.x + tSize.x && pos.z >= tPos.z && pos.z <= tPos.z + tSize.z)
                {
                    baseY = activeTerrain.SampleHeight(pos) + tPos.y;
                    hasTerrain = true;
                }
            }

            Vector3 origin = new Vector3(pos.x, baseY + 4.5f, pos.z);
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, _groundHitsBuffer, 12.0f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float bestY = float.MinValue;
            bool found = false;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = _groundHitsBuffer[i];
                if (h.collider == null || h.collider.isTrigger)
                {
                    continue;
                }

                if (h.collider.GetComponentInParent<RaiderEnemyController>() != null ||
                    h.collider.GetComponentInParent<ZombieEnemyController>() != null ||
                    h.collider.GetComponentInParent<ThirdPersonCapsuleController>() != null)
                {
                    continue;
                }

                if (hasTerrain && h.point.y < baseY - 0.5f)
                {
                    continue;
                }

                if (h.point.y > baseY + 2.2f)
                {
                    continue;
                }

                if (h.point.y > bestY)
                {
                    bestY = h.point.y;
                    found = true;
                }
            }

            return new Vector3(pos.x, found ? bestY : baseY, pos.z);
        }

        private static void SeatLowestRendererAt(Transform root, Renderer[] renderers, float targetMinY)
        {
            if (root == null || renderers == null || renderers.Length == 0)
            {
                return;
            }

            bool hasBounds = false;
            Bounds combined = default;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || !r.enabled || r is ParticleSystemRenderer) continue;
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

            if (hasBounds)
            {
                root.position += new Vector3(0f, targetMinY - combined.min.y, 0f);
            }
        }

        private void EnsureParticleMaterials()
        {
            Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (particleShader == null)
            {
                particleShader = Shader.Find("Universal Render Pipeline/Unlit");
            }

            if (particleShader == null)
            {
                return;
            }

            EnsureSoftParticleTexture();

            if (_smokeMaterial == null)
            {
                _smokeMaterial = CreateTransparentParticleMaterial(particleShader, Color.white, _softParticleTexture, additive: false);
            }

            if (_flameMaterial == null)
            {
                _flameMaterial = CreateTransparentParticleMaterial(particleShader, Color.white, _softParticleTexture, additive: true);
            }
        }

        private void EnsureSoftParticleTexture()
        {
            if (_softParticleTexture != null)
            {
                return;
            }

            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "ZSE_SoftParticleCircle",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color32[size * size];
            float inv = 1f / (size - 1);
            for (int y = 0; y < size; y++)
            {
                float ny = (y * inv * 2f) - 1f;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x * inv * 2f) - 1f;
                    float dist = Mathf.Sqrt((nx * nx) + (ny * ny));
                    float t = Mathf.Clamp01(1f - (dist / 0.96f));
                    float alpha = t * t * (3f - (2f * t));
                    pixels[(y * size) + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _softParticleTexture = tex;
        }

        private static Material CreateTransparentParticleMaterial(Shader shader, Color baseColor, Texture2D softTex, bool additive)
        {
            var mat = new Material(shader);
            mat.SetColor("_BaseColor", baseColor);
            if (softTex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", softTex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", softTex);
            }

            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2f : 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = 3000;
            return mat;
        }

        private void EnsureFallbackMaterials()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) return;
            if (_fallbackPropDarkMat == null)
            {
                _fallbackPropDarkMat = new Material(urpLit);
                _fallbackPropDarkMat.SetColor("_BaseColor", new Color(0.22f, 0.24f, 0.27f, 1f));
                _fallbackPropDarkMat.SetFloat("_Smoothness", 0.30f);
            }

            if (_fallbackPropYellowMat == null)
            {
                _fallbackPropYellowMat = new Material(urpLit);
                _fallbackPropYellowMat.SetColor("_BaseColor", ZseArtPalette.QuarantineAmber);
                _fallbackPropYellowMat.SetFloat("_Smoothness", 0.32f);
            }

            if (_fallbackPropRedMat == null)
            {
                _fallbackPropRedMat = new Material(urpLit);
                _fallbackPropRedMat.SetColor("_BaseColor", ZseArtPalette.MedicalInfectionRed);
                _fallbackPropRedMat.SetFloat("_Smoothness", 0.24f);
            }

            if (_fallbackPropCanvasMat == null)
            {
                _fallbackPropCanvasMat = new Material(urpLit);
                _fallbackPropCanvasMat.SetColor("_BaseColor", new Color(0.48f, 0.44f, 0.36f, 1f));
                _fallbackPropCanvasMat.SetFloat("_Smoothness", 0.14f);
            }
        }

        private void ClearDressingOnly()
        {
            _burnBarrelLight = null;
            OutpostChest = null;
            _tripwires.Clear();
            _spawnedFortificationBounds.Clear();

            Transform container = _dressingContainer != null ? _dressingContainer : transform.Find("OutpostDressing");
            if (container != null)
            {
                for (int i = container.childCount - 1; i >= 0; i--)
                {
                    Destroy(container.GetChild(i).gameObject);
                }
            }
        }

        private void ClearDynamicRaiders(RaidGameCoordinator coordinator)
        {
            for (int i = 0; i < _allDynamicRaiders.Count; i++)
            {
                RaiderEnemyController r = _allDynamicRaiders[i];
                if (r != null)
                {
                    coordinator?.UnregisterDynamicRaider(r);
                    Destroy(r.gameObject);
                }
            }

            _outpostRaiders.Clear();
            _roamingSquadRaiders.Clear();
            _allDynamicRaiders.Clear();

            Transform container = _raidersContainer != null ? _raidersContainer : transform.Find("DynamicRaiders");
            if (container != null)
            {
                for (int i = container.childCount - 1; i >= 0; i--)
                {
                    Destroy(container.GetChild(i).gameObject);
                }
            }
        }

        private Transform GetOrCreateDressingContainer()
        {
            if (_dressingContainer != null) return _dressingContainer;
            Transform existing = transform.Find("OutpostDressing");
            if (existing != null)
            {
                _dressingContainer = existing;
                return existing;
            }

            var go = new GameObject("OutpostDressing");
            go.transform.SetParent(transform, false);
            _dressingContainer = go.transform;
            return _dressingContainer;
        }

        private Transform GetOrCreateRaidersContainer()
        {
            if (_raidersContainer != null) return _raidersContainer;
            Transform existing = transform.Find("DynamicRaiders");
            if (existing != null)
            {
                _raidersContainer = existing;
                return existing;
            }

            var go = new GameObject("DynamicRaiders");
            go.transform.SetParent(transform, false);
            _raidersContainer = go.transform;
            return _raidersContainer;
        }

        private RaidGameCoordinator ResolveCoordinator()
        {
            if (_cachedCoordinator == null)
            {
                _cachedCoordinator = FindAnyObjectByType<RaidGameCoordinator>();
            }

            return _cachedCoordinator;
        }

        private LargeMapWorldRuntime ResolveLargeMapWorldRuntime()
        {
            if (_cachedWorldRuntime == null)
            {
                _cachedWorldRuntime = GetComponent<LargeMapWorldRuntime>();
                if (_cachedWorldRuntime == null)
                {
                    _cachedWorldRuntime = FindAnyObjectByType<LargeMapWorldRuntime>();
                }
            }

            return _cachedWorldRuntime;
        }

        private void OnDestroy()
        {
            if (_smokeMaterial != null) Destroy(_smokeMaterial);
            if (_flameMaterial != null) Destroy(_flameMaterial);
            if (_softParticleTexture != null) Destroy(_softParticleTexture);
            if (_fallbackPropDarkMat != null) Destroy(_fallbackPropDarkMat);
            if (_fallbackPropYellowMat != null) Destroy(_fallbackPropYellowMat);
            if (_fallbackPropRedMat != null) Destroy(_fallbackPropRedMat);
            if (_fallbackPropCanvasMat != null) Destroy(_fallbackPropCanvasMat);
        }
    }
}
