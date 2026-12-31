using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Comprehensive PlayMode verification &amp; 6-map Raider Outpost audit for Issue #207:
    /// - Verifies Outpost Raiders preserve tight 24m outpost roam (never overwritten to 125m outdoor roam).
    /// - Verifies Patrol-pause beside walls/props does not trigger warp-loops &amp; anti-ping-pong backoff works.
    /// - Verifies rotated child colliders compute tight local NavMeshObstacle bounds (no world-AABB inflation).
    /// - Verifies InstantiateWithDisabledNavAgent emits 0 "Failed to create agent because there is no valid NavMesh" warnings.
    /// - Verifies CombinedShell_Floor_* / ExtWall_* / IntWall_* building support.
    /// - Audits selectable Raider Outpost buildings across ALL 6 sector scenes (Map01..Map06), including res_gw05_sued_h2.
    /// </summary>
    [TestFixture]
    public sealed class RaiderOutpostMultiMapAuditPlayModeTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();
        private readonly Collider[] _overlapBuf = new Collider[16];
        private readonly RaycastHit[] _rayBuf = new RaycastHit[16];

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    UnityEngine.Object.Destroy(_created[i]);
                }
            }

            _created.Clear();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator Unit_OutpostRaiderKeepsTightRoam_WatchdogPauseGuard_AndNoNavMeshWarnings_Issue207()
        {
            Vector3 origin = new Vector3(2400f, 100f, 2400f);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Ground";
            ground.transform.position = origin + new Vector3(0f, -0.1f, 0f);
            ground.transform.localScale = new Vector3(30f, 0.2f, 30f);
            _created.Add(ground);

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "ExtWall_Test_207";
            // Near face sits at z = 0.06m: Raider at z = 0 stands outside the box (no EnclosedShell),
            // while the 0.12m EmbeddedOnly core probe brushes the wall as pure SolidOverlap.
            wall.transform.position = origin + new Vector3(0f, 1.3f, 0.16f);
            wall.transform.localScale = new Vector3(4f, 2.6f, 0.2f);
            _created.Add(wall);

            int invalidNavWarnings = 0;
            void LogHandler(string msg, string _, LogType type)
            {
                if ((type == LogType.Warning || type == LogType.Error) &&
                    !string.IsNullOrEmpty(msg) &&
                    msg.IndexOf("Failed to create agent", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    invalidNavWarnings++;
                }
            }

            Application.logMessageReceived += LogHandler;
            try
            {
                GameObject prefabTemplate = Resources.Load<GameObject>("Enemies/Raider_Scout");
                Assert.That(prefabTemplate, Is.Not.Null);

                Transform staging = null;
                GameObject parent = new GameObject("TestParent_207");
                _created.Add(parent);

                GameObject inst = EnemySpawnClearance.InstantiateWithDisabledNavAgent(
                    prefabTemplate,
                    origin,
                    Quaternion.identity,
                    parent.transform,
                    ref staging,
                    parent.transform);
                Assert.That(inst, Is.Not.Null);
                Assert.That(inst.activeSelf, Is.False);
                Assert.That(inst.GetComponent<NavMeshAgent>().enabled, Is.False);

                RaiderEnemyController raider = inst.GetComponent<RaiderEnemyController>();
                Assert.That(raider, Is.Not.Null);

                RoamBehaviorConfig outpostRoam = RaiderOutpostSpawnRules.ComputeOutpostRoamConfig(600f);
                raider.ConfigureLivingWorldRoaming(outpostRoam, LivingWorldConfig.Default());
                raider.ConfigureRaiderRole(4099, RaiderRole.Scout, isDynamicRaider: true, isOutpostRaider: true, squadId: 1);
                inst.SetActive(true);
                raider.ResetForNewRaid(207);
                _created.Add(inst);

                yield return null;
                Assert.That(invalidNavWarnings, Is.EqualTo(0), "InstantiateWithDisabledNavAgent must emit 0 invalid-NavMesh warnings.");

                var runtimeGo = new GameObject("TestWorldRuntime_207");
                var runtime = runtimeGo.AddComponent<LargeMapWorldRuntime>();
                _created.Add(runtimeGo);
                runtime.ApplyLivingWorldRoamingToRaiders(new[] { raider });
                Assert.That(
                    raider.State.RoamConfig.RoamRadiusMeters,
                    Is.EqualTo(RaiderOutpostSpawnRules.OutpostRoamRadiusMeters).Within(0.01f),
                    "ApplyLivingWorldRoamingToRaiders must NOT overwrite Outpost Raiders to 125m.");

                raider.transform.position = origin;
                Physics.SyncTransforms();

                EnemyObstructionKind kind = EnemySpawnClearance.IsPositionObstructedDetailed(
                    origin,
                    EnemyClearanceMode.EmbeddedOnly,
                    EnemySpawnClearance.RaiderProbeRadiusMeters,
                    EnemySpawnClearance.DefaultProbeHeightMeters,
                    raider.transform,
                    _overlapBuf,
                    _rayBuf);
                Assert.That(kind, Is.EqualTo(EnemyObstructionKind.SolidOverlap),
                    "Test setup must place Raider brushing the wall (SolidOverlap only, not EnclosedShell).");

                SetRaiderRoamingPaused(raider, true);

                MethodInfo watchdogMethod = typeof(RaiderEnemyController).GetMethod(
                    "TryRelocateOutOfObstacle",
                    BindingFlags.NonPublic | BindingFlags.Instance,
                    null,
                    new[] { typeof(EnemyClearanceMode), typeof(bool) },
                    null);
                Assert.That(watchdogMethod, Is.Not.Null);

                Assert.That((bool)watchdogMethod.Invoke(raider, new object[] { EnemyClearanceMode.EmbeddedOnly, true }), Is.False);
                Assert.That((bool)watchdogMethod.Invoke(raider, new object[] { EnemyClearanceMode.EmbeddedOnly, true }), Is.False);
                Assert.That(raider.ObstacleRelocationCount, Is.EqualTo(0), "Patrol pause beside wall must not relocate in <3 ticks.");
            }
            finally
            {
                Application.logMessageReceived -= LogHandler;
            }
        }

        [Test]
        public void Unit_ComputeLocalColliderBounds_DoesNotInflateRotatedChild_Issue207()
        {
            var root = new GameObject("RotatedPropRoot_207");
            root.transform.rotation = Quaternion.Euler(0f, 45f, 0f);
            _created.Add(root);

            var child = new GameObject("ChildBox");
            child.transform.SetParent(root.transform, false);
            var box = child.AddComponent<BoxCollider>();
            box.center = Vector3.zero;
            box.size = new Vector3(2.2f, 1.0f, 0.6f);
            Physics.SyncTransforms();

            EnemySpawnClearance.ComputeLocalColliderBounds(root.transform, box, out Vector3 localCenter, out Vector3 localSize);
            Assert.That(localCenter.magnitude, Is.LessThan(0.01f));
            Assert.That(localSize.x, Is.EqualTo(2.2f).Within(0.05f), "Local X must stay tight (not world-AABB inflated).");
            Assert.That(localSize.z, Is.EqualTo(0.6f).Within(0.05f), "Local Z must stay tight (not world-AABB inflated).");
        }

        [Test]
        public void Unit_StreetsAndVehiclesContainer_NeverMarksGroundAsVehicle_AndVehiclesNeverMarkAsGround_Issue207()
        {
            Vector3 basePos = new Vector3(3100f, 50f, 3100f);
            var env = new GameObject("Environment");
            _created.Add(env);
            var setDressing = new GameObject("SetDressing");
            setDressing.transform.SetParent(env.transform, false);
            var container = new GameObject("StreetsAndVehicles");
            container.transform.SetParent(setDressing.transform, false);

            string[] groundNames =
            {
                "PavedZone_pz_werkstatt_yard_sued_3D",
                "Roads_Cobble_01",
                "Alleys_01",
                "Terraces_01"
            };
            string[] vehicleNames =
            {
                "DrivewayCar_01",
                "CurbParkedCar_01"
            };

            var groundCols = new List<Collider>(groundNames.Length);
            for (int i = 0; i < groundNames.Length; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = groundNames[i];
                go.transform.SetParent(container.transform, false);
                go.transform.position = basePos + new Vector3(i * 12f, -0.1f, 0f);
                go.transform.localScale = new Vector3(6f, 0.2f, 6f);
                groundCols.Add(go.GetComponent<Collider>());
            }

            var vehicleCols = new List<Collider>(vehicleNames.Length);
            for (int i = 0; i < vehicleNames.Length; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = vehicleNames[i];
                go.transform.SetParent(container.transform, false);
                go.transform.position = basePos + new Vector3(i * 12f, 0.7f, 20f);
                go.transform.localScale = new Vector3(2.0f, 1.4f, 4.4f);
                vehicleCols.Add(go.GetComponent<Collider>());
            }

            Physics.SyncTransforms();

            Assert.That(EnemySpawnClearance.IsVehicleLikeName("StreetsAndVehicles"), Is.False);
            Assert.That(EnemySpawnClearance.IsVehicleLikeName("Vehicles"), Is.False);
            Assert.That(EnemySpawnClearance.IsGroundLikeName("Roadblock_01"), Is.False);
            Assert.That(EnemySpawnClearance.IsGroundLikeName("RoadSign_Stop"), Is.False);

            for (int i = 0; i < groundCols.Count; i++)
            {
                Collider col = groundCols[i];
                Vector3 footPos = new Vector3(col.transform.position.x, basePos.y, col.transform.position.z);
                Assert.That(EnemySpawnClearance.IsVehicleLikeCollider(col), Is.False, $"{col.name} must not inherit IsVehicleLike from StreetsAndVehicles.");
                Assert.That(EnemySpawnClearance.IsGroundLikeCollider(col), Is.True, $"{col.name} must be recognized as walkable ground.");
                Assert.That(EnemySpawnClearance.IsStandingOnVehicleOrObstacleRoof(footPos, null, _rayBuf), Is.False, $"{col.name} must not trigger ElevatedRoofOrBasin.");
                Assert.That(EnemySpawnClearance.IsBlockingObstacleCollider(col, null, basePos.y), Is.False, $"{col.name} must not block spawn clearance.");
            }

            for (int i = 0; i < vehicleCols.Count; i++)
            {
                Collider col = vehicleCols[i];
                Vector3 roofFootPos = new Vector3(col.transform.position.x, basePos.y + 1.4f, col.transform.position.z);
                Assert.That(EnemySpawnClearance.IsVehicleLikeCollider(col), Is.True, $"{col.name} must be recognized as a vehicle.");
                Assert.That(EnemySpawnClearance.IsGroundLikeCollider(col), Is.False, $"{col.name} must not be treated as walkable ground.");
                Assert.That(EnemySpawnClearance.IsStandingOnVehicleOrObstacleRoof(roofFootPos, null, _rayBuf), Is.True, $"{col.name} roof must trigger ElevatedRoofOrBasin.");
                Assert.That(EnemySpawnClearance.IsBlockingObstacleCollider(col, null, basePos.y), Is.True, $"{col.name} must remain a blocking obstacle.");
            }
        }

        [UnityTest]
        public IEnumerator Unit_ZombiePreAwakeConfigureAndReset_DoesNotDoubleScaleOrCrouchOffset_Issue207()
        {
            Vector3 origin = new Vector3(3300f, 50f, 3300f);
            GameObject crawlerPrefab = Resources.Load<GameObject>("Enemies/Zombie_Crawler");
            Assert.That(crawlerPrefab, Is.Not.Null);

            Transform prefabVisual = crawlerPrefab.transform.Find("VisualRoot");
            Assert.That(prefabVisual, Is.Not.Null);
            Vector3 baseScale = prefabVisual.localScale;
            Vector3 baseLocalPos = prefabVisual.localPosition;

            Transform staging = null;
            var parent = new GameObject("ZombieScaleTestParent_207");
            _created.Add(parent);

            GameObject inst = EnemySpawnClearance.InstantiateWithDisabledNavAgent(
                crawlerPrefab,
                origin,
                Quaternion.identity,
                parent.transform,
                ref staging,
                parent.transform);
            Assert.That(inst, Is.Not.Null);
            _created.Add(inst);

            ZombieEnemyController ctrl = inst.GetComponent<ZombieEnemyController>();
            Assert.That(ctrl, Is.Not.Null);

            // Configure BEFORE SetActive(true) to exercise the _hasCapturedInitialVisualTransform guard.
            ctrl.ConfigureDynamicEnemyId(99207);
            ctrl.ConfigureArchetypeAndVariation(EnemyArchetype.Crawler, 12345, ZombieSpawnContext.ResidentialHouse);

            Transform visual = inst.transform.Find("VisualRoot");
            Assert.That(visual, Is.Not.Null);
            Assert.That(ctrl.ActiveVisualProfile.UseCrouchedAmbushPosture, Is.True);

            Vector3 scaleBeforeAwake = visual.localScale;
            // Issue #233: Legacy Crawler without dedicated Crawl clip clamps visual drop to -0.03m (matching knee bend) so feet never sink below ground.
            float expectedY = baseLocalPos.y - 0.03f;
            Assert.That(visual.localPosition.y, Is.EqualTo(expectedY).Within(0.005f), "Pre-Awake configure should apply crouch offset once.");

            inst.SetActive(true);

            // Immediately after Awake (before Update's live posture offset runs): crouch offset & scale must stay single-applied.
            Assert.That(visual.localPosition.y, Is.EqualTo(expectedY).Within(0.005f), "Awake must not double-apply crouch offset (-0.06m).");
            Assert.That(visual.localScale.x, Is.EqualTo(scaleBeforeAwake.x).Within(0.001f), "Awake must not square X scale.");
            Assert.That(visual.localScale.y, Is.EqualTo(scaleBeforeAwake.y).Within(0.001f), "Awake must not square Y scale.");
            Assert.That(visual.localScale.z, Is.EqualTo(scaleBeforeAwake.z).Within(0.001f), "Awake must not square Z scale.");

            FieldInfo initPosField = typeof(ZombieEnemyController).GetField("_initialVisualLocalPos", BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo initScaleField = typeof(ZombieEnemyController).GetField("_initialVisualScale", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(initPosField, Is.Not.Null);
            Assert.That(initScaleField, Is.Not.Null);
            Assert.That(((Vector3)initPosField.GetValue(ctrl) - baseLocalPos).magnitude, Is.LessThan(0.001f), "_initialVisualLocalPos must preserve prefab base.");
            Assert.That(((Vector3)initScaleField.GetValue(ctrl) - baseScale).magnitude, Is.LessThan(0.001f), "_initialVisualScale must preserve prefab base.");

            yield return null;

            // After Update: live crawler posture is -0.08m (dedicated clip) or -0.16m (fallback) relative to baseLocalPos — never -0.24m!
            Assert.That(visual.localPosition.y, Is.GreaterThanOrEqualTo(baseLocalPos.y - 0.165f), "Live posture must remain anchored to uncorrupted prefab baseLocalPos.");
            Assert.That(visual.localScale.y, Is.EqualTo(scaleBeforeAwake.y).Within(0.001f), "Update must not square Y scale.");

            ctrl.ResetForNewRaid();
            Assert.That(visual.localPosition.y, Is.EqualTo(expectedY).Within(0.005f), "ResetForNewRaid must keep single crouch offset.");
            Assert.That(visual.localScale.y, Is.EqualTo(scaleBeforeAwake.y).Within(0.001f), "ResetForNewRaid must keep single scale.");
            Assert.That(Mathf.Abs(baseScale.y), Is.GreaterThan(0.01f));
        }

        [Test]
        public void Unit_CombinedShellNamingHelpers_AcceptCombinedAndLegacyNames_Issue207()
        {
            Assert.That(EnemySpawnClearance.IsFloorTileOrCombinedShellName("Floor_0_1"), Is.True);
            Assert.That(EnemySpawnClearance.IsFloorTileOrCombinedShellName("CombinedShell_Floor_MatConcrete_0"), Is.True);
            Assert.That(EnemySpawnClearance.IsFloorTileOrCombinedShellName("ExtWall_0_0_N"), Is.False);

            Assert.That(EnemySpawnClearance.IsWallOrCombinedWallName("ExtWall_0_0_N", out bool ext1), Is.True);
            Assert.That(ext1, Is.True);
            Assert.That(EnemySpawnClearance.IsWallOrCombinedWallName("CombinedShell_ExtWall_MatPlaster_0", out bool ext2), Is.True);
            Assert.That(ext2, Is.True);
            Assert.That(EnemySpawnClearance.IsWallOrCombinedWallName("CombinedShell_IntWall_MatPlaster_1", out bool ext3), Is.True);
            Assert.That(ext3, Is.False);
            Assert.That(EnemySpawnClearance.IsWallOrCombinedWallName("Floor_0_1", out _), Is.False);
        }

        [UnityTest]
        public IEnumerator AuditAllSixMaps_SelectableRaiderOutpostBuildings_AreClearReachableAndWarningFree_Issue207()
        {
            string[] mapScenes =
            {
                "Map01_Lindenstrasse",
                "Map02_Altstadt",
                "Map03_Klaerwerk",
                "Map04_Klinik",
                "Map05_Bahnhof",
                "Map06_Chemiepark"
            };

            MethodInfo collectMethod = typeof(RaiderOutpostRuntime).GetMethod(
                "CollectCandidatesAndAnchors",
                BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo candField = typeof(RaiderOutpostRuntime).GetField(
                "_candidateBuffer",
                BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo activePlanField = typeof(RaiderOutpostRuntime).GetField(
                "<ActivePlan>k__BackingField",
                BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo selectedTfField = typeof(RaiderOutpostRuntime).GetField(
                "_selectedBuildingTransform",
                BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo activeCenterField = typeof(RaiderOutpostRuntime).GetField(
                "<ActiveOutpostCenter>k__BackingField",
                BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo activeYawField = typeof(RaiderOutpostRuntime).GetField(
                "<ActiveOutpostYawDegrees>k__BackingField",
                BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo clearMethod = typeof(RaiderOutpostRuntime).GetMethod("ClearAll", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo materializeMethod = typeof(RaiderOutpostRuntime).GetMethod("MaterializeHostOutpostAndRoamingSquads", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo watchdogMethod = typeof(RaiderEnemyController).GetMethod(
                "TryRelocateOutOfObstacle",
                BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                new[] { typeof(EnemyClearanceMode), typeof(bool) },
                null);

            Assert.That(collectMethod, Is.Not.Null);
            Assert.That(candField, Is.Not.Null);
            Assert.That(activePlanField, Is.Not.Null);
            Assert.That(watchdogMethod, Is.Not.Null);

            var issues = new List<string>();
            var invalidAgentWarnings = new List<string>();
            string currentAuditTag = string.Empty;

            void OnLog(string msg, string _, LogType type)
            {
                if ((type == LogType.Warning || type == LogType.Error) &&
                    !string.IsNullOrEmpty(msg) &&
                    msg.IndexOf("Failed to create agent", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    invalidAgentWarnings.Add($"[{currentAuditTag}] {msg}");
                }
            }

            Application.logMessageReceived += OnLog;
            try
            {
                for (int m = 0; m < mapScenes.Length; m++)
                {
                    yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

                    string sceneName = mapScenes[m];
                    currentAuditTag = sceneName;
                    yield return LoadSceneAsync($"Assets/_Project/Scenes/{sceneName}.unity", sceneName);

                    LargeMapWorldRuntime worldRuntime = UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
                    RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
                    Assert.That(worldRuntime, Is.Not.Null, $"{sceneName} missing LargeMapWorldRuntime.");
                    RaiderOutpostRuntime outpost = worldRuntime.OutpostRuntime;
                    Assert.That(outpost, Is.Not.Null, $"{sceneName} missing RaiderOutpostRuntime.");

                    LivingWorldConfig cfg = LivingWorldConfig.Default();
                    var args = new object[] { worldRuntime.PlayerSpawns, null };
                    collectMethod.Invoke(outpost, args);
                    var lookup = args[1] as Dictionary<string, Transform>;
                    var allCandidates = candField.GetValue(outpost) as List<OutpostBuildingCandidate>;
                    Assert.That(allCandidates, Is.Not.Null);
                    Assert.That(allCandidates.Count, Is.GreaterThan(0), $"{sceneName} has 0 outpost candidates.");

                    var auditBuildings = new Dictionary<string, OutpostBuildingCandidate>(StringComparer.OrdinalIgnoreCase);
                    var playerPts = new List<SimVector3>();
                    if (worldRuntime.PlayerSpawns != null)
                    {
                        for (int p = 0; p < worldRuntime.PlayerSpawns.Count; p++)
                        {
                            Vector3 sp = worldRuntime.PlayerSpawns[p].Position;
                            playerPts.Add(new SimVector3(sp.x, sp.y, sp.z));
                        }
                    }

                    for (int seed = 1; seed <= 120; seed++)
                    {
                        OutpostBuildingCandidate picked = RaiderOutpostPlanner.SelectOutpost(
                            worldRuntime.SectorId, seed, allCandidates, playerPts, Array.Empty<SimVector3>(), Array.Empty<SimVector3>(), cfg);
                        if (picked != null && !auditBuildings.ContainsKey(picked.BuildingId))
                        {
                            auditBuildings[picked.BuildingId] = picked;
                        }
                    }

                    if (string.Equals(sceneName, "Map01_Lindenstrasse", StringComparison.Ordinal))
                    {
                        bool hasIssue207Garage = false;
                        for (int i = 0; i < allCandidates.Count; i++)
                        {
                            string bid = allCandidates[i].BuildingId ?? string.Empty;
                            bool isGw05 = bid.IndexOf("res_gw05_sued_h2", StringComparison.OrdinalIgnoreCase) >= 0;
                            bool isGw04 = bid.IndexOf("res_gw04_sued_h1", StringComparison.OrdinalIgnoreCase) >= 0;
                            if (isGw05 || isGw04)
                            {
                                auditBuildings[bid] = allCandidates[i];
                                if (isGw05)
                                {
                                    hasIssue207Garage = true;
                                }
                            }
                        }

                        Assert.That(hasIssue207Garage, Is.True,
                            "Map01 audit must include Issue #207 garage res_gw05_sued_h2 (with or without 'Walkable_' prefix).");
                    }

                    foreach (KeyValuePair<string, OutpostBuildingCandidate> kvp in auditBuildings)
                    {
                        OutpostBuildingCandidate cand = kvp.Value;
                        currentAuditTag = $"{sceneName}/{cand.BuildingId}";
                        clearMethod.Invoke(outpost, new object[] { coord });
                        Physics.SyncTransforms();

                        Transform bTf = lookup != null && lookup.TryGetValue(cand.BuildingId, out Transform foundTf) ? foundTf : null;
                        var singleList = new[] { cand };
                        RaiderOutpostPlan plan = RaiderOutpostPlanner.PlanOutpost(
                            worldRuntime.SectorId,
                            raidSeed: 207 + cand.BuildingId.Length,
                            isNight: false,
                            singleList,
                            playerPts,
                            Array.Empty<SimVector3>(),
                            Array.Empty<SimVector3>(),
                            cfg);
                        if (plan == null || !plan.IsValid)
                        {
                            issues.Add($"{currentAuditTag}: PlanOutpost returned null/invalid.");
                            continue;
                        }

                        activePlanField.SetValue(outpost, plan);
                        selectedTfField.SetValue(outpost, bTf);
                        activeCenterField.SetValue(outpost, new Vector3(cand.Center.X, cand.Center.Y, cand.Center.Z));
                        activeYawField.SetValue(outpost, cand.YawDegrees);

                        materializeMethod.Invoke(outpost, new object[]
                        {
                            coord,
                            worldRuntime.SectorId,
                            plan.RaidSeed,
                            false,
                            worldRuntime.WorldSizeMeters,
                            worldRuntime.PlayerSpawns,
                            cfg
                        });
                        Physics.SyncTransforms();

                        IReadOnlyList<RaiderEnemyController> raiders = outpost.OutpostRaiders;
                        if (raiders.Count < 4)
                        {
                            issues.Add($"{currentAuditTag}: only {raiders.Count}/{plan.Roster.Count} outpost raiders spawned.");
                        }

                        bool hasLeader = false;
                        for (int r = 0; r < raiders.Count; r++)
                        {
                            RaiderEnemyController rc = raiders[r];
                            if (rc == null) continue;
                            if (rc.IsLeader) hasLeader = true;

                            Vector3 rPos = rc.transform.position;
                            if (rc.NavAgent == null || !rc.NavAgent.enabled || !rc.NavAgent.isOnNavMesh)
                            {
                                issues.Add($"{currentAuditTag}/{rc.name}: not on NavMesh at {rPos}.");
                            }

                            if (rc.State != null && rc.State.RoamConfig.RoamRadiusMeters > 30f)
                            {
                                issues.Add($"{currentAuditTag}/{rc.name}: roamRadius={rc.State.RoamConfig.RoamRadiusMeters}m (expected <= 26m!).");
                            }

                            EnemyObstructionKind emb = EnemySpawnClearance.IsPositionObstructedDetailed(
                                rPos,
                                EnemyClearanceMode.EmbeddedOnly,
                                EnemySpawnClearance.RaiderProbeRadiusMeters,
                                EnemySpawnClearance.DefaultProbeHeightMeters,
                                rc.transform,
                                _overlapBuf,
                                _rayBuf);
                            if (emb != EnemyObstructionKind.None)
                            {
                                issues.Add($"{currentAuditTag}/{rc.name}: spawned embedded/obstructed ({emb}) at {rPos}.");
                            }

                            SetRaiderRoamingPaused(rc, true);
                            watchdogMethod.Invoke(rc, new object[] { EnemyClearanceMode.EmbeddedOnly, true });
                            watchdogMethod.Invoke(rc, new object[] { EnemyClearanceMode.EmbeddedOnly, true });
                            if (rc.ObstacleRelocationCount > 0)
                            {
                                issues.Add($"{currentAuditTag}/{rc.name}: relocated {rc.ObstacleRelocationCount}x during Patrol pause watchdog check.");
                            }

                            for (int r2 = r + 1; r2 < raiders.Count; r2++)
                            {
                                if (raiders[r2] == null) continue;
                                float dXZ = Vector2.Distance(
                                    new Vector2(rPos.x, rPos.z),
                                    new Vector2(raiders[r2].transform.position.x, raiders[r2].transform.position.z));
                                if (dXZ < 1.25f)
                                {
                                    issues.Add($"{currentAuditTag}: raiders {rc.name} & {raiders[r2].name} spawned overlapping ({dXZ:F2}m).");
                                }
                            }
                        }

                        if (!hasLeader)
                        {
                            issues.Add($"{currentAuditTag}: missing Leader raider.");
                        }

                        if (outpost.OutpostChest == null)
                        {
                            issues.Add($"{currentAuditTag}: missing OutpostChest.");
                        }
                        else if (bTf != null &&
                                 !RaiderOutpostRuntime.IsInteriorChestSpotClearOfDoorways(
                                     outpost.OutpostChest.transform.position,
                                     outpost.OutpostChest.transform.rotation,
                                     bTf,
                                     0.95f,
                                     0.85f))
                        {
                            issues.Add($"{currentAuditTag}: OutpostChest blocks doorway/stairs at {outpost.OutpostChest.transform.position}.");
                        }

                        for (int t = 0; t < outpost.Tripwires.Count; t++)
                        {
                            RaiderTripwireInteractable tw = outpost.Tripwires[t];
                            if (tw == null) continue;
                            Vector3 twPos = tw.transform.position;
                            if (EnemySpawnClearance.IsStandingOnExcludedStructure(twPos, null, _rayBuf) ||
                                EnemySpawnClearance.IsStandingOnVehicleOrObstacleRoof(twPos, null, _rayBuf))
                            {
                                issues.Add($"{currentAuditTag}/{tw.name}: invalid support (excluded/roof/vehicle) at {twPos}.");
                            }
                        }

                        Transform dressingRoot = outpost.transform.Find("OutpostDressing");
                        if (dressingRoot != null)
                        {
                            for (int di = 0; di < dressingRoot.childCount; di++)
                            {
                                Transform propTf = dressingRoot.GetChild(di);
                                if (propTf == null || propTf.name.IndexOf("BurnBarrel", StringComparison.OrdinalIgnoreCase) < 0)
                                {
                                    continue;
                                }

                                if (EnemySpawnClearance.IsStandingOnExcludedStructure(propTf.position, propTf, _rayBuf) ||
                                    EnemySpawnClearance.IsStandingOnVehicleOrObstacleRoof(propTf.position, propTf, _rayBuf))
                                {
                                    issues.Add($"{currentAuditTag}/{propTf.name}: BurnBarrel on invalid support at {propTf.position}.");
                                }
                            }
                        }
                    }

                    clearMethod.Invoke(outpost, new object[] { coord });
                }
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
            }

            Assert.That(invalidAgentWarnings, Is.Empty,
                $"Invalid NavMeshAgent warnings detected across maps ({invalidAgentWarnings.Count}):\n" + string.Join("\n", invalidAgentWarnings));
            Assert.That(issues, Is.Empty,
                $"Raider outpost audit issues detected across maps ({issues.Count}):\n" + string.Join("\n", issues));
        }

        private static void SetRaiderRoamingPaused(RaiderEnemyController raider, bool paused)
        {
            if (raider == null || raider.State == null)
            {
                return;
            }

            FieldInfo roamField = typeof(RaiderAgentState).GetField("_roam", BindingFlags.NonPublic | BindingFlags.Instance);
            object roamMotor = roamField?.GetValue(raider.State);
            FieldInfo pausedField = roamMotor?.GetType().GetField("_isPaused", BindingFlags.NonPublic | BindingFlags.Instance);
            pausedField?.SetValue(roamMotor, paused);
        }

        private static IEnumerator LoadSceneAsync(string scenePath, string fallbackName)
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                scenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene(fallbackName, LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;
        }
    }
}
