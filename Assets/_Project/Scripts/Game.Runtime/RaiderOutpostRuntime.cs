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
        private const float RaiderSpawnClearanceWideSearchRadiusMeters = 18f;

        private Transform _dressingContainer;
        private Transform _raidersContainer;
        private Transform _selectedBuildingTransform;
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

                SpawnOutpostRaiders(coordinator, raidSeed);
            }

            SpawnRoamingSquads(coordinator, sectorId, raidSeed, worldSizeMeters, playerSpawns);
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
                float footprintArea = buildingTf != null ? EstimateFootprintAreaSqM(buildingTf) : 110f;
                var buildingCand = new OutpostBuildingCandidate(
                    normalizedId,
                    new SimVector3(center.x, center.y, center.z),
                    footprintArea,
                    yawDegrees,
                    isMainPoi: false,
                    groundFloorSpawnPointCount: 4);

                LivingWorldConfig cfg = _activeLivingWorldConfig ?? LivingWorldConfig.Default();
                List<OutpostDressingPropSpec> props = RaiderOutpostPlanner.BuildDressingProps(buildingCand, outpostSeed, cfg);
                int riskTier = RaiderOutpostPlanner.ResolveSectorRiskTier(normalizedId);
                SpawnOutpostDressing(
                    normalizedId,
                    riskTier,
                    isNight: false,
                    outpostSeed,
                    props,
                    buildingTf,
                    isHostAuthority: false);
            }

            if (OutpostChest != null)
            {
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

            float area = EstimateFootprintAreaSqM(building);
            Vector3 center = building.position;
            var cand = new OutpostBuildingCandidate(
                id,
                new SimVector3(center.x, center.y, center.z),
                area,
                building.eulerAngles.y,
                isMainPoi: false,
                groundFloorSpawnPoints: simPts);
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
            Transform root = GetOrCreateDressingContainer();
            int tripwireIdx = 0;
            for (int i = 0; i < props.Count; i++)
            {
                OutpostDressingPropSpec spec = props[i];
                Vector3 targetPos = new Vector3(spec.WorldPosition.X, spec.WorldPosition.Y, spec.WorldPosition.Z);
                Quaternion rot = Quaternion.Euler(0f, spec.YawDegrees, 0f);

                if (spec.IsLootChest)
                {
                    if (TryPickInteriorChestSpot(buildingTf, targetPos, out Vector3 interiorChestPos))
                    {
                        targetPos = interiorChestPos;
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
                    Vector3 grounded = ResolveWalkablePropPosition(targetPos, maxNavSampleRadius: 4.5f);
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

                Vector3 exteriorPos = GroundWorldPoint(targetPos);
                GameObject propGo = InstantiatePropOrFallback(spec.PropId, exteriorPos, rot, root);
                propGo.name = $"OutpostProp_{spec.PropId}_{i:D2}";

                if (string.Equals(spec.PropId, RaiderOutpostPlanner.PropBurnBarrel, StringComparison.Ordinal))
                {
                    AttachBurnBarrelEffects(propGo.transform, enablePointLight: spec.IsLightSource);
                }
            }
        }

        private void SpawnOutpostRaiders(
            RaidGameCoordinator coordinator,
            int raidSeed)
        {
            Transform root = GetOrCreateRaidersContainer();
            IReadOnlyList<RaiderRole> roster = ActivePlan.Roster;
            float baseYaw = ActivePlan.Building.YawDegrees;
            float halfSpan = Mathf.Clamp(Mathf.Sqrt(Mathf.Max(25f, ActivePlan.Building.FootprintAreaSqM)) * 0.52f, 4.2f, 11.5f);
            RoamBehaviorConfig outpostRoam = new RoamBehaviorConfig(
                enabled: true,
                roamRadiusMeters: 26f,
                minStepMeters: 6f,
                maxStepMeters: 15f,
                minPauseSeconds: 2.5f,
                maxPauseSeconds: 6.5f,
                reanchorAfterAlert: true);

            for (int i = 0; i < roster.Count; i++)
            {
                RaiderRole role = roster[i];
                GameObject template = ResolveRaiderPrefabForRole(role, out bool templateIsSceneObject);
                if (template == null)
                {
                    continue;
                }

                int raiderId = 4000 + i;
                Vector3 desiredPos = PickOutpostRaiderSpawnPosition(i, roster.Count, halfSpan, baseYaw, raidSeed);
                Vector3 validPos = ResolveWalkablePropPosition(desiredPos, maxNavSampleRadius: 8.0f);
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
                }
            }
        }

        private void SpawnRoamingSquads(
            RaidGameCoordinator coordinator,
            string sectorId,
            int raidSeed,
            float worldSizeMeters,
            IReadOnlyList<LargeMapSpawnPoint> playerSpawns)
        {
            _playerSpawnBuffer.Clear();
            if (playerSpawns != null)
            {
                for (int i = 0; i < playerSpawns.Count; i++)
                {
                    Vector3 sp = playerSpawns[i].Position;
                    _playerSpawnBuffer.Add(new SimVector3(sp.x, sp.y, sp.z));
                }
            }

            List<RoamingRaiderSquadPlan> squads = RaiderRoamingSquadPlanner.PlanRoamingSquads(
                sectorId,
                raidSeed,
                worldSizeMeters,
                _playerSpawnBuffer,
                _activeLivingWorldConfig,
                baseElevationY: 0f);

            if (squads.Count == 0)
            {
                return;
            }

            Transform root = GetOrCreateRaidersContainer();
            float minBound = worldSizeMeters >= 60f ? 18f : 0f;
            float maxBound = worldSizeMeters >= 60f ? Mathf.Max(minBound + 2f, worldSizeMeters - 18f) : 0f;

            for (int s = 0; s < squads.Count; s++)
            {
                RoamingRaiderSquadPlan squad = squads[s];
                if (squad == null || squad.Roles.Count == 0 || squad.PatrolLoopWaypoints.Count == 0)
                {
                    continue;
                }

                SimVector3 wp0 = squad.PatrolLoopWaypoints[0];
                Vector3 anchor = ResolveWalkablePropPosition(new Vector3(wp0.X, wp0.Y, wp0.Z), maxNavSampleRadius: 12.0f);
                float roamRadius = Mathf.Clamp(squad.TotalLoopLengthMeters * 0.42f, 55f, 125f);
                var roamCfg = new RoamBehaviorConfig(
                    enabled: true,
                    roamRadiusMeters: roamRadius,
                    minStepMeters: 18f,
                    maxStepMeters: 42f,
                    minPauseSeconds: 2.5f,
                    maxPauseSeconds: 7.0f,
                    reanchorAfterAlert: true,
                    worldMinBoundMeters: minBound,
                    worldMaxBoundMeters: maxBound);

                for (int m = 0; m < squad.Roles.Count; m++)
                {
                    RaiderRole role = squad.Roles[m];
                    GameObject template = ResolveRaiderPrefabForRole(role, out bool templateIsSceneObject);
                    if (template == null)
                    {
                        continue;
                    }

                    float ang = (m * 2.1f);
                    Vector3 offset = new Vector3(Mathf.Cos(ang) * 2.2f, 0f, Mathf.Sin(ang) * 2.2f);
                    Vector3 spawnPos = ResolveWalkablePropPosition(anchor + offset, maxNavSampleRadius: 6.0f);
                    int raiderId = 4200 + (s * 10) + m;

                    RaiderEnemyController raider = SpawnConfiguredRaider(
                        template,
                        templateIsSceneObject,
                        root,
                        $"RoamingRaider_S{s}_{role}_{m:D2}",
                        spawnPos,
                        Quaternion.Euler(0f, s * 90f + m * 35f, 0f),
                        raiderId,
                        role,
                        isOutpostRaider: false,
                        squadId: 10 + s,
                        roamConfig: roamCfg,
                        coordinator: coordinator);
                    if (raider != null)
                    {
                        _roamingSquadRaiders.Add(raider);
                        _allDynamicRaiders.Add(raider);
                    }
                }
            }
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
            if (NavMesh.SamplePosition(worldPos, out NavMeshHit navHit, 6.0f, NavMesh.AllAreas) ||
                NavMesh.SamplePosition(worldPos, out navHit, 24.0f, NavMesh.AllAreas))
            {
                worldPos = navHit.position;
            }
            else
            {
                // Skip dynamic NavMeshAgent instantiation when no valid NavMesh exists (e.g. synthetic test scenes).
                return null;
            }

            // Issue #109: Outpost guards / roaming squads must never spawn inside a vehicle (box or hollow
            // MeshCollider), a closed prop, or on a disconnected vehicle-roof NavMesh island.
            if (!TryResolveObstacleFreeRaiderSpawn(worldPos, out worldPos))
            {
                return null;
            }

            bool prevActive = template.activeSelf;
            if (templateIsSceneObject)
            {
                template.SetActive(false);
            }

            GameObject go = Instantiate(template, worldPos, rotation, parent);
            if (templateIsSceneObject)
            {
                template.SetActive(prevActive);
            }

            go.name = instanceName;
            go.SetActive(false);

            RaiderEnemyController ctrl = go.GetComponent<RaiderEnemyController>();
            if (ctrl == null)
            {
                Destroy(go);
                return null;
            }

            ctrl.ConfigureLivingWorldRoaming(roamConfig, _activeLivingWorldConfig);
            ctrl.ConfigureRaiderRole(raiderId, role, isDynamicRaider: true, isOutpostRaider: isOutpostRaider, squadId: squadId);
            go.SetActive(true);
            ctrl.ResetForNewRaid(raiderId ^ (ActivePlan != null ? ActivePlan.RaidSeed : 1));
            if (ctrl.NavAgent != null && ctrl.NavAgent.enabled && ctrl.NavAgent.isOnNavMesh)
            {
                ctrl.NavAgent.Warp(worldPos);
            }

            coordinator?.RegisterDynamicRaider(ctrl);
            return ctrl;
        }

        private bool TryResolveObstacleFreeRaiderSpawn(Vector3 navPos, out Vector3 clearPos)
        {
            clearPos = navPos;
            if (!EnemySpawnClearance.IsPositionObstructed(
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

            if (EnemySpawnClearance.TryFindClearPosition(
                    navPos,
                    RaiderSpawnClearanceSearchRadiusMeters,
                    requireNavMesh: true,
                    EnemySpawnClearance.RaiderProbeRadiusMeters,
                    EnemySpawnClearance.DefaultProbeHeightMeters,
                    null,
                    _clearanceOverlapBuffer,
                    _clearanceRayBuffer,
                    out clearPos) ||
                EnemySpawnClearance.TryFindClearPosition(
                    navPos,
                    RaiderSpawnClearanceWideSearchRadiusMeters,
                    requireNavMesh: true,
                    EnemySpawnClearance.RaiderProbeRadiusMeters,
                    EnemySpawnClearance.DefaultProbeHeightMeters,
                    null,
                    _clearanceOverlapBuffer,
                    _clearanceRayBuffer,
                    out clearPos))
            {
                return true;
            }

            // Only brushing clutter (no deep embedding / enclosure / roof island): keep the sampled point.
            clearPos = navPos;
            return !EnemySpawnClearance.IsPositionObstructed(
                navPos,
                EnemyClearanceMode.EmbeddedOnly,
                EnemySpawnClearance.RaiderProbeRadiusMeters,
                EnemySpawnClearance.DefaultProbeHeightMeters,
                null,
                _clearanceOverlapBuffer,
                _clearanceRayBuffer);
        }

        private Vector3 PickOutpostRaiderSpawnPosition(int index, int totalCount, float halfSpan, float baseYawDegrees, int raidSeed)
        {
            IReadOnlyList<SimVector3> floorPts = ActivePlan.Building.GroundFloorSpawnPoints;
            if (index == 0 && floorPts != null && floorPts.Count > 0)
            {
                // Leader patrols inside/near the main room defending the locked chest.
                SimVector3 fp = floorPts[0];
                return new Vector3(fp.X, fp.Y, fp.Z);
            }

            float angleDeg = baseYawDegrees + ((360f * index) / Mathf.Max(1, totalCount)) + ((raidSeed & 31) * 3f);
            float rad = angleDeg * Mathf.Deg2Rad;
            float dist = halfSpan + (index % 2 == 0 ? 3.2f : 5.6f);
            return new Vector3(
                ActiveOutpostCenter.x + (Mathf.Sin(rad) * dist),
                ActiveOutpostCenter.y,
                ActiveOutpostCenter.z + (Mathf.Cos(rad) * dist));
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
            return root;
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

        private bool TryPickInteriorChestSpot(Transform buildingTf, Vector3 fallbackPos, out Vector3 chestPos)
        {
            chestPos = fallbackPos;
            if (buildingTf == null)
            {
                return false;
            }

            CollectGroundFloorSpawnPoints(buildingTf, _groundFloorPtsBuffer, maxPoints: 12);
            if (_groundFloorPtsBuffer.Count == 0)
            {
                return false;
            }

            // Pick the point closest to the building center (typically ground-floor interior, away from doorway threshold).
            Vector3 center = buildingTf.position;
            float bestDistSq = float.MaxValue;
            bool found = false;
            for (int i = 0; i < _groundFloorPtsBuffer.Count; i++)
            {
                Vector3 pt = _groundFloorPtsBuffer[i];
                if (Mathf.Abs(pt.y - center.y) > 1.8f)
                {
                    continue;
                }

                float dx = pt.x - center.x;
                float dz = pt.z - center.z;
                float dSq = (dx * dx) + (dz * dz);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    chestPos = pt;
                    found = true;
                }
            }

            return found;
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
                if (col == null || col.isTrigger || !col.gameObject.name.StartsWith("Floor_", StringComparison.Ordinal))
                {
                    continue;
                }

                Bounds b = col.bounds;
                if (b.max.y > minFloorY)
                {
                    continue;
                }

                Vector3 centerProbe = new Vector3(b.center.x, b.max.y + 0.08f, b.center.z);
                if (NavMesh.SamplePosition(centerProbe, out NavMeshHit hit, 1.8f, NavMesh.AllAreas) &&
                    Mathf.Abs(hit.position.y - b.max.y) <= 0.45f)
                {
                    results.Add(hit.position);
                }

                if (results.Count < maxPoints && b.size.x >= 4.0f && b.size.z >= 4.0f)
                {
                    float ox = Mathf.Min(1.6f, b.extents.x * 0.45f);
                    float oz = Mathf.Min(1.6f, b.extents.z * 0.45f);
                    Vector3 cornerProbe = new Vector3(b.center.x + ox, b.max.y + 0.08f, b.center.z - oz);
                    if (NavMesh.SamplePosition(cornerProbe, out NavMeshHit cHit, 1.6f, NavMesh.AllAreas) &&
                        Mathf.Abs(cHit.position.y - b.max.y) <= 0.45f)
                    {
                        results.Add(cHit.position);
                    }
                }
            }
        }

        private float EstimateFootprintAreaSqM(Transform buildingRoot)
        {
            Transform structRoot = buildingRoot.Find("Structure");
            if (structRoot == null)
            {
                structRoot = buildingRoot;
            }

            Renderer[] renderers = structRoot.GetComponentsInChildren<Renderer>(includeInactive: false);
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

            if (!hasBounds)
            {
                return 100f;
            }

            return Mathf.Clamp(combined.size.x * combined.size.z, 36f, 400f);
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

        private Vector3 ResolveWalkablePropPosition(Vector3 desired, float maxNavSampleRadius)
        {
            Vector3 grounded = GroundWorldPoint(desired);
            if (NavMesh.SamplePosition(grounded, out NavMeshHit hit, maxNavSampleRadius, NavMesh.AllAreas))
            {
                return hit.position;
            }

            return grounded;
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
