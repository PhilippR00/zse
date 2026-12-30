using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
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
    /// Deterministic PlayMode runtime traversal, invisible-wall, multi-story stair,
    /// contract POI, exfil, loot grounding/accessibility, and night-atmosphere QA suite
    /// covering all 6 Raid maps (Map01–Map06) plus Hub_Bunker.
    /// Each scene is loaded exactly once per test to stay well under 60s and avoid DX12 TDR.
    /// </summary>
    [TestFixture]
    public sealed class MapTraversalAndInvisibleWallPlayModeTests
    {
        private const float PlayerCapsuleRadius = 0.38f;
        private const float PlayerCapsuleHeight = 1.80f;
        private const float PlayerStepOffset = 0.30f;
        private const float SpawnOverlapFootClearance = 0.32f;
        private const float MinCameraFarClipPlane = 650f;
        private const float MaxLootFloatMeters = 0.20f;
        private const float PipeBridgeMinHeadroomMeters = 2.20f;
        private const float NavSampleRadius = 2.5f;

        private readonly Collider[] _overlapBuffer = new Collider[64];
        private readonly RaycastHit[] _rayBuffer = new RaycastHit[64];
        private readonly RaycastHit[] _capsuleBuffer = new RaycastHit[64];

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ZseGameApp.DestroySingletonForTests();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator Map01_Lindenstrasse_FullTraversalAndRuntimeQa()
        {
            yield return RunRaidMapAudit("Map01_Lindenstrasse", "sector_01_lindenstrasse", AuditMap01SectorPassages);
        }

        [UnityTest]
        public IEnumerator Map02_Altstadt_FullTraversalAndRuntimeQa()
        {
            yield return RunRaidMapAudit("Map02_Altstadt", "sector_02_altstadt", null);
        }

        [UnityTest]
        public IEnumerator Map03_Klaerwerk_FullTraversalAndRuntimeQa()
        {
            yield return RunRaidMapAudit("Map03_Klaerwerk", "sector_03_klaerwerk", AuditMap03SectorPassages);
        }

        [UnityTest]
        public IEnumerator Map04_Klinik_FullTraversalAndRuntimeQa()
        {
            yield return RunRaidMapAudit("Map04_Klinik", "sector_04_klinik", AuditMap04SectorPassages);
        }

        [UnityTest]
        public IEnumerator Map05_Bahnhof_FullTraversalAndRuntimeQa()
        {
            yield return RunRaidMapAudit("Map05_Bahnhof", "sector_05_bahnhof", AuditMap05SectorPassages);
        }

        [UnityTest]
        public IEnumerator Map06_Chemiepark_FullTraversalAndRuntimeQa()
        {
            yield return RunRaidMapAudit("Map06_Chemiepark", "sector_06_chemiepark", AuditMap06SectorPassages);
        }

        [UnityTest]
        public IEnumerator Hub_Bunker_RuntimeSanityAndFloorCollision()
        {
            yield return LoadSceneSingle("Hub_Bunker");
            Physics.SyncTransforms();

            var failures = new List<string>();
            CheckCameraAndSingletons("Hub_Bunker", requireFarClip: false, failures);

            HubBunkerLiveStageController liveStage = UnityEngine.Object.FindAnyObjectByType<HubBunkerLiveStageController>();
            if (liveStage == null)
            {
                failures.Add("[Hub_Bunker] [Scene] Missing HubBunkerLiveStageController.");
            }

            // Env_HubBunker is intentionally a 3D menu diorama without first-person walk colliders.
            GameObject envBunker = GameObject.Find("BunkerDiorama/Env_HubBunker");
            if (envBunker == null)
            {
                failures.Add("[Hub_Bunker] [Scene] Missing GameObject 'BunkerDiorama/Env_HubBunker'.");
            }
            else
            {
                MeshRenderer[] renderers = envBunker.GetComponentsInChildren<MeshRenderer>(false);
                int activeRendererCount = 0;
                int invalidMaterialCount = 0;
                for (int i = 0; i < renderers.Length; i++)
                {
                    MeshRenderer mr = renderers[i];
                    if (mr == null || !mr.enabled)
                    {
                        continue;
                    }

                    activeRendererCount++;
                    Material[] mats = mr.sharedMaterials;
                    if (mats == null || mats.Length == 0)
                    {
                        invalidMaterialCount++;
                        failures.Add($"[Hub_Bunker] [Material] '{GetPath(mr.transform)}' has no sharedMaterials.");
                        continue;
                    }

                    for (int mi = 0; mi < mats.Length; mi++)
                    {
                        Material mat = mats[mi];
                        if (mat == null || mat.shader == null ||
                            string.Equals(mat.shader.name, "Hidden/InternalErrorShader", StringComparison.Ordinal))
                        {
                            invalidMaterialCount++;
                            failures.Add(
                                $"[Hub_Bunker] [Material] '{GetPath(mr.transform)}' slot {mi} has invalid material/shader " +
                                $"('{((mat != null && mat.shader != null) ? mat.shader.name : "<null>")}').");
                        }
                    }
                }

                if (activeRendererCount == 0)
                {
                    failures.Add("[Hub_Bunker] [Visual] Env_HubBunker has 0 active MeshRenderers.");
                }
                else
                {
                    TestContext.Out.WriteLine(
                        $"[Hub_Bunker] Verified 3D diorama: renderers={activeRendererCount}, invalidMaterials={invalidMaterialCount}, liveStage={(liveStage != null)}.");
                }
            }

            LogAssert.NoUnexpectedReceived();

            if (failures.Count > 0)
            {
                Assert.Fail(FormatFailures("Hub_Bunker", failures));
            }
        }

        private IEnumerator RunRaidMapAudit(
            string sceneName,
            string expectedSectorId,
            Action<string, LargeMapWorldRuntime, List<string>> sectorPassageCheck)
        {
            yield return LoadSceneSingle(sceneName);
            Physics.SyncTransforms();

            var failures = new List<string>();
            var stats = new AuditStats();

            // 1. Scene & Runtime Sanity
            CheckCameraAndSingletons(sceneName, requireFarClip: true, failures);

            LargeMapWorldRuntime runtime = UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            if (runtime == null)
            {
                failures.Add($"[{sceneName}] [Runtime] Missing LargeMapWorldRuntime.");
                Assert.Fail(FormatFailures(sceneName, failures));
                yield break;
            }

            if (!string.Equals(runtime.SectorId, expectedSectorId, StringComparison.OrdinalIgnoreCase))
            {
                failures.Add($"[{sceneName}] [Runtime] Expected SectorId '{expectedSectorId}', found '{runtime.SectorId}'.");
            }

            runtime.RefreshFixedPoiAnchors();
            IReadOnlyList<LargeMapSpawnPoint> spawns = runtime.PlayerSpawns;
            if (spawns == null || spawns.Count < 4)
            {
                failures.Add($"[{sceneName}] [Spawn] Expected >= 4 PlayerSpawns, found {(spawns == null ? 0 : spawns.Count)}.");
            }
            else
            {
                AuditPlayerSpawns(sceneName, spawns, failures, stats);
            }

            // 2. Doors & Multi-Story Stairs across all walkable compiled buildings
            BuildingEnemySpawnZone[] buildings = UnityEngine.Object.FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Exclude);
            if (buildings.Length == 0)
            {
                failures.Add($"[{sceneName}] [Buildings] No BuildingEnemySpawnZone instances found.");
            }
            else
            {
                AuditBuildingDoorsAndStairs(sceneName, expectedSectorId, buildings, failures, stats);
            }

            // 2b. Sector-specific passages
            sectorPassageCheck?.Invoke(sceneName, runtime, failures);

            // 3. Exfils, VisitPoi contracts & Loot grounding/accessibility
            AuditExfils(sceneName, spawns, failures, stats);
            AuditVisitPoiContracts(sceneName, expectedSectorId, runtime, buildings, spawns, failures, stats);
            AuditLootAndOutpostChests(sceneName, failures, stats);

            // 4. Night Atmosphere check (Note: RaidTimeOfDayPreset defines LateAutumnDay and QuarantineNight; DeadOfNight does not exist.)
            yield return AuditNightAtmosphere(sceneName, failures);

            TestContext.Out.WriteLine(
                $"[{sceneName}] Checked spawns={stats.Spawns}, doors={stats.Doors}, stairs={stats.Stairs}, " +
                $"exfils={stats.Exfils}, visitPois={stats.VisitPois}, loot={stats.Loot}, chests={stats.Chests}, failures={failures.Count}.");

            if (failures.Count > 0)
            {
                Assert.Fail(FormatFailures(sceneName, failures));
            }
        }

        private static IEnumerator LoadSceneSingle(string sceneName)
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            while (loadOp != null && !loadOp.isDone)
            {
                yield return null;
            }

            yield return null;
        }

        private static void CheckCameraAndSingletons(string sceneName, bool requireFarClip, List<string> failures)
        {
            Camera mainCam = Camera.main;
            if (mainCam == null)
            {
                failures.Add($"[{sceneName}] [Camera] Camera.main is null.");
            }
            else if (requireFarClip && mainCam.farClipPlane < MinCameraFarClipPlane)
            {
                failures.Add(
                    $"[{sceneName}] [Camera] Main Camera farClipPlane={mainCam.farClipPlane:F1} < {MinCameraFarClipPlane:F1}.");
            }

            AudioListener[] listeners = UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude);
            int enabledListeners = 0;
            for (int i = 0; i < listeners.Length; i++)
            {
                if (listeners[i] != null && listeners[i].enabled)
                {
                    enabledListeners++;
                }
            }

            if (enabledListeners != 1)
            {
                failures.Add($"[{sceneName}] [AudioListener] Expected exactly 1 enabled AudioListener, found {enabledListeners}.");
            }

            // Avoid adding a UnityEngine.UI asmdef reference just for EventSystem lookup.
            MonoBehaviour[] allBehaviours = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude);
            int activeEventSystems = 0;
            for (int i = 0; i < allBehaviours.Length; i++)
            {
                MonoBehaviour mb = allBehaviours[i];
                if (mb != null && mb.isActiveAndEnabled &&
                    string.Equals(mb.GetType().FullName, "UnityEngine.EventSystems.EventSystem", StringComparison.Ordinal))
                {
                    activeEventSystems++;
                }
            }

            if (activeEventSystems > 1)
            {
                failures.Add($"[{sceneName}] [EventSystem] Expected <= 1 active EventSystem, found {activeEventSystems}.");
            }
        }

        private void AuditPlayerSpawns(
            string sceneName,
            IReadOnlyList<LargeMapSpawnPoint> spawns,
            List<string> failures,
            AuditStats stats)
        {
            for (int i = 0; i < spawns.Count; i++)
            {
                LargeMapSpawnPoint sp = spawns[i];
                stats.Spawns++;
                string label = string.IsNullOrEmpty(sp.SpawnId) ? $"Spawn_{i}" : sp.SpawnId;

                bool hasGroundHit = TryFindGroundHit(sp.Position + Vector3.up * 2.5f, 6.0f, null, out RaycastHit groundHit);
                bool onNavMesh = NavMesh.SamplePosition(sp.Position, out NavMeshHit navHit, NavSampleRadius, NavMesh.AllAreas);

                if (!hasGroundHit)
                {
                    failures.Add($"[{sceneName}] [Spawn] {label} @ {Fmt(sp.Position)} has no solid ground collider below.");
                }
                else if (Mathf.Abs(groundHit.point.y - sp.Position.y) > 2.5f)
                {
                    failures.Add(
                        $"[{sceneName}] [Spawn] {label} @ {Fmt(sp.Position)} ground delta too large (groundY={groundHit.point.y:F2}).");
                }

                if (!onNavMesh)
                {
                    failures.Add($"[{sceneName}] [Spawn] {label} @ {Fmt(sp.Position)} missing NavMesh within {NavSampleRadius:F1}m.");
                }

                float footY = hasGroundHit ? groundHit.point.y : (onNavMesh ? navHit.position.y : sp.Position.y);
                Vector3 footPos = new Vector3(sp.Position.x, footY, sp.Position.z);
                if (HasCapsuleOverlapBlocker(
                    footPos,
                    PlayerCapsuleRadius,
                    PlayerCapsuleHeight,
                    SpawnOverlapFootClearance,
                    null,
                    out Collider blocker))
                {
                    failures.Add(
                        $"[{sceneName}] [Spawn] {label} @ {Fmt(footPos)} overlaps solid collider '{GetPath(blocker.transform)}'.");
                }
            }
        }

        private void AuditBuildingDoorsAndStairs(
            string sceneName,
            string sectorId,
            BuildingEnemySpawnZone[] buildings,
            List<string> failures,
            AuditStats stats)
        {
            string buildingsDir = Path.Combine(Application.dataPath, "_Project", "Data", "Maps", sectorId, "buildings");
            string archetypesDir = Path.Combine(buildingsDir, "archetypes");

            for (int bi = 0; bi < buildings.Length; bi++)
            {
                BuildingEnemySpawnZone zone = buildings[bi];
                if (zone == null || string.IsNullOrWhiteSpace(zone.BuildingId))
                {
                    continue;
                }

                string jsonPath = ResolveBuildingJsonPath(buildingsDir, archetypesDir, zone.BuildingId);
                if (string.IsNullOrEmpty(jsonPath))
                {
                    continue;
                }

                BuildingLayoutDef layout = ParseBuildingLayout(File.ReadAllText(jsonPath, Encoding.UTF8));
                if (layout == null || layout.GridWidth <= 0 || layout.GridDepth <= 0)
                {
                    continue;
                }

                Transform root = zone.transform;
                float cs = layout.CellSize;
                float fh = layout.FloorHeight;
                float ox = -layout.GridWidth * cs * 0.5f;
                float oz = -layout.GridDepth * cs * 0.5f;

                // Doorway 3D CapsuleCast checks (D_EXT and D_INT)
                for (int fi = 0; fi < layout.Floors.Count; fi++)
                {
                    FloorLayoutDef floor = layout.Floors[fi];
                    float fy = floor.FloorIndex * fh;
                    for (int oi = 0; oi < floor.Openings.Count; oi++)
                    {
                        OpeningDef op = floor.Openings[oi];
                        if (!string.Equals(op.Kind, "D_EXT", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(op.Kind, "D_INT", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        if (!TryGetDirectionVector(op.Dir, out int dx, out int dz))
                        {
                            continue;
                        }

                        stats.Doors++;
                        Vector3 edgeLocal = new Vector3(
                            ox + (op.X + 0.5f + dx * 0.5f) * cs,
                            fy,
                            oz + (op.Z + 0.5f + dz * 0.5f) * cs);
                        Vector3 outwardLocal = new Vector3(dx, 0f, dz);
                        Vector3 fromWorld = root.TransformPoint(edgeLocal + outwardLocal * 0.95f);
                        Vector3 toWorld = root.TransformPoint(edgeLocal - outwardLocal * 0.95f);

                        if (IsCapsuleWalkBlocked(
                            fromWorld,
                            toWorld,
                            PlayerCapsuleRadius,
                            PlayerCapsuleHeight,
                            PlayerStepOffset,
                            null,
                            out RaycastHit hit))
                        {
                            failures.Add(
                                $"[{sceneName}] [Door] {zone.name} F{floor.FloorIndex} ({op.X},{op.Z},{op.Dir},{op.Kind}) " +
                                $"@ {Fmt(root.TransformPoint(edgeLocal))} blocked by '{GetPath(hit.collider.transform)}' " +
                                $"at {Fmt(hit.point)} (dist={hit.distance:F2}m).");
                        }
                    }
                }

                // Multi-story stairwell NavMesh + CapsuleCast headroom checks
                if (layout.Stairs.Count > 0)
                {
                    AuditBuildingStairs(sceneName, zone, layout, ox, oz, cs, fh, failures, stats);
                }
            }
        }

        private void AuditBuildingStairs(
            string sceneName,
            BuildingEnemySpawnZone zone,
            BuildingLayoutDef layout,
            float ox,
            float oz,
            float cs,
            float fh,
            List<string> failures,
            AuditStats stats)
        {
            Transform root = zone.transform;

            // Ground-floor anchor near first stair bottom (or any F0 doorway) for NavMesh path verification
            Vector3 egAnchor = Vector3.zero;
            bool hasEgAnchor = false;
            if (layout.Floors.Count > 0)
            {
                FloorLayoutDef f0 = layout.Floors[0];
                for (int oi = 0; oi < f0.Openings.Count; oi++)
                {
                    OpeningDef op = f0.Openings[oi];
                    if (string.Equals(op.Kind, "D_EXT", StringComparison.OrdinalIgnoreCase) &&
                        TryGetDirectionVector(op.Dir, out int dx, out int dz))
                    {
                        Vector3 insideLocal = new Vector3(ox + (op.X + 0.5f) * cs, 0f, oz + (op.Z + 0.5f) * cs);
                        Vector3 outsideLocal = new Vector3(ox + (op.X + 0.5f + dx * 1.2f) * cs, 0f, oz + (op.Z + 0.5f + dz * 1.2f) * cs);
                        if (NavMesh.SamplePosition(root.TransformPoint(outsideLocal), out NavMeshHit extHit, NavSampleRadius, NavMesh.AllAreas))
                        {
                            egAnchor = extHit.position;
                            hasEgAnchor = true;
                            break;
                        }
                        if (NavMesh.SamplePosition(root.TransformPoint(insideLocal), out NavMeshHit intHit, NavSampleRadius, NavMesh.AllAreas))
                        {
                            egAnchor = intHit.position;
                            hasEgAnchor = true;
                            break;
                        }
                    }
                }
            }

            for (int si = 0; si < layout.Stairs.Count; si++)
            {
                StairDef st = layout.Stairs[si];
                if (st.RunCells.Count == 0)
                {
                    continue;
                }

                stats.Stairs++;
                if (!TryGetDirectionVector(st.Direction, out int dx, out int dz))
                {
                    continue;
                }

                Vector2Int first = st.RunCells[0];
                int runCount = st.RunCells.Count;
                float fromY = st.FromFloor * fh;
                float toY = st.ToFloor * fh;

                Vector3 startLocal;
                if (dx > 0)
                {
                    startLocal = new Vector3(ox + first.x * cs, fromY, oz + (first.y + 0.5f) * cs);
                }
                else if (dx < 0)
                {
                    startLocal = new Vector3(ox + (first.x + 1f) * cs, fromY, oz + (first.y + 0.5f) * cs);
                }
                else if (dz < 0)
                {
                    startLocal = new Vector3(ox + (first.x + 0.5f) * cs, fromY, oz + (first.y + 1f) * cs);
                }
                else
                {
                    startLocal = new Vector3(ox + (first.x + 0.5f) * cs, fromY, oz + first.y * cs);
                }

                Vector3 dirLocal = new Vector3(dx, 0f, dz);
                float runMeters = runCount * cs;
                Vector3 endLocal = startLocal + dirLocal * runMeters + Vector3.up * (toY - fromY);

                Vector3 startWorld = root.TransformPoint(startLocal);
                Vector3 endWorld = root.TransformPoint(endLocal);

                // Sloped capsule sweep up the stair flight checking STAIR_VOID headroom & solid obstructions
                if (IsSlopedPathBlocked(
                    new[] { startWorld, endWorld },
                    PlayerCapsuleRadius,
                    PlayerCapsuleHeight,
                    PlayerStepOffset,
                    null,
                    out RaycastHit hit))
                {
                    failures.Add(
                        $"[{sceneName}] [Stair] {zone.name} stair '{st.Id}' (F{st.FromFloor}->F{st.ToFloor}) " +
                        $"blocked by '{GetPath(hit.collider.transform)}' at {Fmt(hit.point)}.");
                }

                // NavMesh connectivity check from EG entrance to upper landing past the stair top
                Vector3 landingLocal = startLocal + dirLocal * (runMeters + 0.9f) + Vector3.up * (toY - fromY);
                Vector3 landingWorld = root.TransformPoint(landingLocal);
                if (!NavMesh.SamplePosition(landingWorld, out NavMeshHit topHit, NavSampleRadius, NavMesh.AllAreas))
                {
                    failures.Add(
                        $"[{sceneName}] [StairNav] {zone.name} stair '{st.Id}' upper landing @ {Fmt(landingWorld)} missing NavMesh.");
                }
                else if (Mathf.Abs(topHit.position.y - landingWorld.y) > 1.25f)
                {
                    failures.Add(
                        $"[{sceneName}] [StairNav] {zone.name} stair '{st.Id}' landing Y mismatch " +
                        $"(navY={topHit.position.y:F2}, expected={landingWorld.y:F2}).");
                }
                else if (hasEgAnchor && !HasCompleteNavPath(egAnchor, topHit.position, out NavMeshPathStatus status))
                {
                    failures.Add(
                        $"[{sceneName}] [StairNav] {zone.name} EG -> stair '{st.Id}' F{st.ToFloor} landing incomplete ({status}).");
                }
            }
        }

        private void AuditMap01SectorPassages(string sceneName, LargeMapWorldRuntime runtime, List<string> failures)
        {
            var gateRoots = new List<Transform>();
            Transform[] allTransforms = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude);
            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform t = allTransforms[i];
                if (t == null)
                {
                    continue;
                }

                string n = t.name;
                bool isGateName =
                    n.StartsWith("ParcelGate_", StringComparison.Ordinal) ||
                    n.StartsWith("BackGardenGate", StringComparison.Ordinal) ||
                    n.IndexOf("GardenGate", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isGateName)
                {
                    continue;
                }

                if (t.parent != null && (
                    t.parent.name.StartsWith("ParcelGate_", StringComparison.Ordinal) ||
                    t.parent.name.StartsWith("BackGardenGate", StringComparison.Ordinal) ||
                    t.parent.name.IndexOf("GardenGate", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    continue;
                }

                gateRoots.Add(t);
            }

            if (gateRoots.Count == 0)
            {
                failures.Add($"[{sceneName}] [GardenGate] No ParcelGate_*/BackGardenGate/GardenGate objects found.");
                return;
            }

            for (int i = 0; i < gateRoots.Count; i++)
            {
                Transform gate = gateRoots[i];
                Vector3 fwd = new Vector3(gate.forward.x, 0f, gate.forward.z);
                if (fwd.sqrMagnitude < 1e-4f)
                {
                    fwd = Vector3.forward;
                }
                fwd.Normalize();

                Vector3 center = gate.position;
                float groundY = TryFindGroundHit(center + Vector3.up * 2.0f, 5.0f, gate, out RaycastHit gh)
                    ? gh.point.y
                    : SampleTerrainYOrFallback(center, center.y);
                Vector3 from = new Vector3(center.x, groundY, center.z) - fwd * 1.6f;
                Vector3 to = new Vector3(center.x, groundY, center.z) + fwd * 1.6f;
                float fromStartY = TryFindGroundHit(from + Vector3.up * 2.5f, 6.0f, gate, out RaycastHit fgh)
                    ? fgh.point.y
                    : SampleTerrainYOrFallback(from, groundY);

                if (!TryBuildSurfaceWalkPath(from, to, fromStartY, gate, out Vector3[] gatePath, out string stepFail))
                {
                    failures.Add($"[{sceneName}] [GardenGate] '{GetPath(gate)}' @ {Fmt(center)} {stepFail}.");
                    continue;
                }

                if (IsSlopedPathBlocked(
                    gatePath,
                    PlayerCapsuleRadius,
                    PlayerCapsuleHeight,
                    PlayerStepOffset,
                    null,
                    out RaycastHit hit))
                {
                    failures.Add(
                        $"[{sceneName}] [GardenGate] '{GetPath(gate)}' @ {Fmt(center)} blocked by " +
                        $"'{GetPath(hit.collider.transform)}' at {Fmt(hit.point)}.");
                }
            }

            TestContext.Out.WriteLine($"[{sceneName}] Verified {gateRoots.Count} garden gates.");
        }

        private void AuditMap03SectorPassages(string sceneName, LargeMapWorldRuntime runtime, List<string> failures)
        {
            GameObject sf = GameObject.Find("Environment/SetDressing/SectorFeatures");
            if (sf == null)
            {
                failures.Add($"[{sceneName}] [SectorFeatures] Missing Environment/SetDressing/SectorFeatures.");
                return;
            }

            string[] requiredTokens = { "br_schleusenbruecke", "br_nord_rohrsteg" };
            for (int i = 0; i < requiredTokens.Length; i++)
            {
                Transform bridge = FindDirectChildStartingWithToken(sf.transform, "Bridge_", requiredTokens[i]);
                if (bridge == null)
                {
                    failures.Add($"[{sceneName}] [Bridge] Missing Bridge_*{requiredTokens[i]}*.");
                    continue;
                }

                AuditBridgeCrossing(sceneName, bridge, expectOverpassUnderClearance: false, failures);
            }
        }

        private void AuditMap04SectorPassages(string sceneName, LargeMapWorldRuntime runtime, List<string> failures)
        {
            GameObject nordfluegel = GameObject.Find("Environment/Buildings/Compiled_building_klinik_nordfluegel");
            Transform skybridge = nordfluegel != null
                ? FindDescendantByToken(nordfluegel.transform, "Skybridge")
                : FindDescendantByToken(GameObject.Find("Environment")?.transform, "Skybridge");

            if (skybridge == null)
            {
                failures.Add($"[{sceneName}] [Skybridge] Missing Klinik_SkybridgeNorth / Skybridge.");
            }
            else if (nordfluegel != null)
            {
                // Verify unobstructed road traversal beneath the elevated Skybridge (local X=-5.5, Z=-31.0 between piers at Z=-21/-41)
                Vector3 underCenter = nordfluegel.transform.TransformPoint(new Vector3(-5.5f, 0f, -31.0f));
                float groundY = TryFindGroundHit(underCenter + Vector3.up * 2.5f, 8.0f, null, out RaycastHit gh)
                    ? gh.point.y
                    : SampleTerrainYOrFallback(underCenter, nordfluegel.transform.position.y);
                Vector3 west = new Vector3(underCenter.x - 5.5f, groundY, underCenter.z);
                Vector3 east = new Vector3(underCenter.x + 5.5f, groundY, underCenter.z);

                if (IsCapsuleWalkBlocked(
                    west,
                    east,
                    PlayerCapsuleRadius,
                    2.20f,
                    PlayerStepOffset,
                    null,
                    out RaycastHit hit))
                {
                    failures.Add(
                        $"[{sceneName}] [Skybridge] Underpass @ {Fmt(underCenter)} blocked by " +
                        $"'{GetPath(hit.collider.transform)}' at {Fmt(hit.point)}.");
                }

                if (NavMesh.SamplePosition(west, out NavMeshHit wNav, NavSampleRadius, NavMesh.AllAreas) &&
                    NavMesh.SamplePosition(east, out NavMeshHit eNav, NavSampleRadius, NavMesh.AllAreas))
                {
                    if (!HasCompleteNavPath(wNav.position, eNav.position, out NavMeshPathStatus status))
                    {
                        failures.Add($"[{sceneName}] [Skybridge] NavMesh path under Skybridge incomplete ({status}).");
                    }
                }
                else
                {
                    failures.Add($"[{sceneName}] [Skybridge] NavMesh missing beside Skybridge underpass @ {Fmt(underCenter)}.");
                }

                // Verify unobstructed walkable F1 Skybridge passage (World X=262.2, Z=370.5 -> 322.5 at nfY+4.0)
                Vector3 f1North = nordfluegel.transform.TransformPoint(new Vector3(-3.8f, 4.0f, -5.5f));
                Vector3 f1South = nordfluegel.transform.TransformPoint(new Vector3(-3.8f, 4.0f, -53.5f));
                if (IsCapsuleWalkBlocked(
                    f1North,
                    f1South,
                    PlayerCapsuleRadius,
                    PlayerCapsuleHeight,
                    PlayerStepOffset,
                    null,
                    out RaycastHit f1Hit))
                {
                    failures.Add(
                        $"[{sceneName}] [Skybridge] F1 walkthrough @ {Fmt(f1North)} -> {Fmt(f1South)} blocked by " +
                        $"'{GetPath(f1Hit.collider.transform)}' at {Fmt(f1Hit.point)}.");
                }

                if (NavMesh.SamplePosition(f1North, out NavMeshHit nNav, NavSampleRadius, NavMesh.AllAreas) &&
                    NavMesh.SamplePosition(f1South, out NavMeshHit sNav, NavSampleRadius, NavMesh.AllAreas))
                {
                    if (!HasCompleteNavPath(nNav.position, sNav.position, out NavMeshPathStatus f1Status))
                    {
                        failures.Add($"[{sceneName}] [Skybridge] F1 NavMesh path Nordflügel -> Hauptbau incomplete ({f1Status}).");
                    }
                    if (!HasCompleteNavPath(sNav.position, nNav.position, out NavMeshPathStatus f1RevStatus))
                    {
                        failures.Add($"[{sceneName}] [Skybridge] F1 NavMesh path Hauptbau -> Nordflügel incomplete ({f1RevStatus}).");
                    }
                }
                else
                {
                    failures.Add($"[{sceneName}] [Skybridge] F1 NavMesh missing at Skybridge portal endpoints @ {Fmt(f1North)} / {Fmt(f1South)}.");
                }
            }

            // Helipad 4-directional cardinal ramps
            GameObject sf = GameObject.Find("Environment/SetDressing/SectorFeatures");
            Transform helipad = sf != null ? FindDescendantByToken(sf.transform, "Helipad_hp_st_elisabeth") : null;
            if (helipad == null)
            {
                failures.Add($"[{sceneName}] [Helipad] Missing Helipad_hp_st_elisabeth.");
                return;
            }

            Vector3 deckCenter = helipad.position + Vector3.up * 0.28f;
            if (!NavMesh.SamplePosition(deckCenter, out NavMeshHit deckNav, NavSampleRadius, NavMesh.AllAreas))
            {
                failures.Add($"[{sceneName}] [Helipad] NavMesh missing at helipad center {Fmt(deckCenter)}.");
                return;
            }

            string[] cardinals = { "N", "S", "E", "W" };
            for (int i = 0; i < cardinals.Length; i++)
            {
                string code = cardinals[i];
                Transform rampTf = FindDescendantByToken(helipad, $"HelipadRamp_{code}_");
                if (rampTf == null)
                {
                    failures.Add($"[{sceneName}] [Helipad] Missing HelipadRamp_{code}_* on '{helipad.name}'.");
                    continue;
                }

                BoxCollider rampBox = rampTf.GetComponent<BoxCollider>();
                if (rampBox == null)
                {
                    failures.Add($"[{sceneName}] [Helipad] Ramp '{rampTf.name}' missing BoxCollider.");
                    continue;
                }

                float halfLen = rampBox.size.z * 0.5f;
                float topOff = rampBox.size.y * 0.5f;
                Vector3 endA = rampTf.TransformPoint(new Vector3(0f, topOff, -halfLen));
                Vector3 endB = rampTf.TransformPoint(new Vector3(0f, topOff, halfLen));
                Vector3 outer = Vector3.Distance(endA, deckCenter) > Vector3.Distance(endB, deckCenter) ? endA : endB;
                Vector3 inner = outer == endA ? endB : endA;
                Vector3 outDir = outer - inner;
                outDir.y = 0f;
                if (outDir.sqrMagnitude > 1e-4f)
                {
                    outDir.Normalize();
                }

                Vector3 outsideFoot = outer + outDir * 1.8f;
                outsideFoot.y = TryFindGroundHit(outsideFoot + Vector3.up * 2.5f, 6.0f, null, out RaycastHit ogh)
                    ? ogh.point.y
                    : outer.y;

                Vector3 deckEdge = Vector3.Lerp(inner, deckCenter, 0.25f);
                deckEdge.y = deckCenter.y;

                // Follow real terrain/ramp/deck surface along tangent (sunken ramp lips stay flush on terrain,
                // gentle 6.3 deg slopes pass, while steps > 0.30m or solid blockers still fail hard).
                if (!TryBuildSurfaceWalkPath(outsideFoot, deckEdge, outsideFoot.y, null, out Vector3[] rampPath, out string rampStepFail))
                {
                    failures.Add($"[{sceneName}] [Helipad] Ramp '{rampTf.name}' {rampStepFail}.");
                }
                else if (IsSlopedPathBlocked(
                    rampPath,
                    PlayerCapsuleRadius,
                    PlayerCapsuleHeight,
                    PlayerStepOffset,
                    null,
                    out RaycastHit hit))
                {
                    failures.Add(
                        $"[{sceneName}] [Helipad] Ramp '{rampTf.name}' snag/blocker '{GetPath(hit.collider.transform)}' at {Fmt(hit.point)}.");
                }

                if (!NavMesh.SamplePosition(outsideFoot, out NavMeshHit outsideNav, NavSampleRadius, NavMesh.AllAreas))
                {
                    failures.Add($"[{sceneName}] [Helipad] NavMesh missing outside ramp '{rampTf.name}' @ {Fmt(outsideFoot)}.");
                }
                else if (!HasCompleteNavPath(outsideNav.position, deckNav.position, out NavMeshPathStatus status))
                {
                    failures.Add($"[{sceneName}] [Helipad] NavMesh path from '{rampTf.name}' outside -> deck incomplete ({status}).");
                }
            }
        }

        private void AuditMap05SectorPassages(string sceneName, LargeMapWorldRuntime runtime, List<string> failures)
        {
            GameObject sf = GameObject.Find("Environment/SetDressing/SectorFeatures");
            if (sf == null)
            {
                failures.Add($"[{sceneName}] [SectorFeatures] Missing Environment/SetDressing/SectorFeatures.");
                return;
            }

            // Walkable boxcars: both West & East boarding ramps into interior center
            int boxcarCount = 0;
            foreach (Transform child in sf.transform)
            {
                if (!child.name.StartsWith("RailCar_", StringComparison.Ordinal) ||
                    child.name.IndexOf("boxcar", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                boxcarCount++;
                Vector3 interior = child.TransformPoint(new Vector3(0f, 0.85f, 0f));
                bool hasInteriorNav = NavMesh.SamplePosition(interior, out NavMeshHit intNav, NavSampleRadius, NavMesh.AllAreas);
                if (!hasInteriorNav)
                {
                    failures.Add($"[{sceneName}] [Boxcar] '{child.name}' interior @ {Fmt(interior)} missing NavMesh.");
                }

                string[] sides = { "W", "E" };
                for (int si = 0; si < sides.Length; si++)
                {
                    string side = sides[si];
                    float xSign = side == "W" ? -1f : 1f;
                    Transform rampTf = child.Find($"BoxcarRamp_{side}");
                    if (rampTf == null)
                    {
                        failures.Add($"[{sceneName}] [Boxcar] '{child.name}' missing BoxcarRamp_{side}.");
                        continue;
                    }

                    Vector3 outsideFoot = child.TransformPoint(new Vector3(xSign * 5.6f, -0.40f, 0f));
                    outsideFoot.y = TryFindGroundHit(outsideFoot + Vector3.up * 2.5f, 6.0f, null, out RaycastHit gh)
                        ? gh.point.y
                        : outsideFoot.y;
                    Vector3 rampFoot = child.TransformPoint(new Vector3(xSign * 4.45f, -0.40f, 0f));
                    Vector3 doorwayThreshold = child.TransformPoint(new Vector3(xSign * 1.56f, 0.85f, 0f));

                    if (IsSlopedPathBlocked(
                        new[] { outsideFoot, rampFoot, doorwayThreshold, interior },
                        PlayerCapsuleRadius,
                        PlayerCapsuleHeight,
                        PlayerStepOffset,
                        null,
                        out RaycastHit hit))
                    {
                        failures.Add(
                            $"[{sceneName}] [Boxcar] '{child.name}' ramp {side} blocked by " +
                            $"'{GetPath(hit.collider.transform)}' at {Fmt(hit.point)}.");
                    }

                    if (hasInteriorNav)
                    {
                        if (!NavMesh.SamplePosition(outsideFoot, out NavMeshHit outNav, NavSampleRadius, NavMesh.AllAreas))
                        {
                            failures.Add($"[{sceneName}] [Boxcar] '{child.name}' outside {side} @ {Fmt(outsideFoot)} missing NavMesh.");
                        }
                        else if (!HasCompleteNavPath(outNav.position, intNav.position, out NavMeshPathStatus status))
                        {
                            failures.Add($"[{sceneName}] [Boxcar] '{child.name}' NavMesh {side} outside -> interior incomplete ({status}).");
                        }
                    }
                }
            }

            if (boxcarCount == 0)
            {
                failures.Add($"[{sceneName}] [Boxcar] No RailCar_*_boxcar objects found.");
            }
            else
            {
                TestContext.Out.WriteLine($"[{sceneName}] Verified {boxcarCount} walkable boxcars (both sides).");
            }

            // B54 overpass bridge + underpass across tracks
            Transform overpass = FindDirectChildStartingWithToken(sf.transform, "Bridge_", "ueberfuehrung")
                ?? FindDirectChildStartingWithToken(sf.transform, "Bridge_", "br_");
            if (overpass == null)
            {
                failures.Add($"[{sceneName}] [Overpass] Missing Bridge_br_gleis_ueberfuehrung.");
                return;
            }

            AuditBridgeCrossing(sceneName, overpass, expectOverpassUnderClearance: true, failures);
        }

        private void AuditMap06SectorPassages(string sceneName, LargeMapWorldRuntime runtime, List<string> failures)
        {
            GameObject sf = GameObject.Find("Environment/SetDressing/SectorFeatures");
            if (sf == null)
            {
                failures.Add($"[{sceneName}] [SectorFeatures] Missing Environment/SetDressing/SectorFeatures.");
                return;
            }

            // Collect horizontal cylinder footprints of Silo_* tanks so tank-anchored PipeBridge end stubs are distinguished from open spans.
            var siloFootprints = new List<(string name, Vector2 centerXZ, float radius)>();
            foreach (Transform child in sf.transform)
            {
                if (!child.name.StartsWith("Silo_", StringComparison.Ordinal))
                {
                    continue;
                }

                if (TryComputeRendererBounds(child, out Bounds sb))
                {
                    float r = 0.5f * (sb.extents.x + sb.extents.z);
                    siloFootprints.Add((child.name, new Vector2(sb.center.x, sb.center.z), r));
                }
                else
                {
                    Collider col = child.GetComponentInChildren<Collider>(false);
                    if (col != null)
                    {
                        Bounds cb = col.bounds;
                        float r = 0.5f * (cb.extents.x + cb.extents.z);
                        siloFootprints.Add((child.name, new Vector2(cb.center.x, cb.center.z), r));
                    }
                }
            }

            int pipeBridgeCount = 0;
            int pipeSegCount = 0;
            int skippedSiloAnchorSegs = 0;
            foreach (Transform pb in sf.transform)
            {
                if (!pb.name.StartsWith("PipeBridge_", StringComparison.Ordinal))
                {
                    continue;
                }

                pipeBridgeCount++;
                foreach (Transform seg in pb)
                {
                    if (!seg.name.StartsWith("PipeBridgeSeg_", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    pipeSegCount++;
                    Vector3 cen = seg.position;
                    Vector2 cenXZ = new Vector2(cen.x, cen.z);
                    string anchoredSilo = null;
                    for (int si = 0; si < siloFootprints.Count; si++)
                    {
                        var fp = siloFootprints[si];
                        if (Vector2.Distance(cenXZ, fp.centerXZ) < fp.radius + 0.6f)
                        {
                            anchoredSilo = fp.name;
                            break;
                        }
                    }

                    if (anchoredSilo != null)
                    {
                        skippedSiloAnchorSegs++;
                        TestContext.Out.WriteLine(
                            $"[{sceneName}] [PipeBridge] Skipped tank-anchored stub '{pb.name}/{seg.name}' inside '{anchoredSilo}'.");
                        continue;
                    }

                    float groundY = TryFindGroundHit(cen + Vector3.up * 2.5f, 6.0f, null, out RaycastHit gh)
                        ? gh.point.y
                        : SampleTerrainYOrFallback(cen, cen.y);

                    // Headroom >= 2.20m checked via tall capsule passing underneath the span along local X (between portal legs at Z = ±5.6)
                    Vector3 underA = seg.TransformPoint(new Vector3(-1.1f, 0f, 0f));
                    Vector3 underB = seg.TransformPoint(new Vector3(1.1f, 0f, 0f));
                    underA.y = TryFindGroundHit(underA + Vector3.up * 2.5f, 6.0f, null, out RaycastHit gha)
                        ? gha.point.y
                        : SampleTerrainYOrFallback(underA, groundY);
                    underB.y = TryFindGroundHit(underB + Vector3.up * 2.5f, 6.0f, null, out RaycastHit ghb)
                        ? ghb.point.y
                        : SampleTerrainYOrFallback(underB, groundY);
                    if (IsCapsuleWalkBlocked(
                        underA,
                        underB,
                        PlayerCapsuleRadius,
                        PipeBridgeMinHeadroomMeters,
                        0.15f,
                        null,
                        out RaycastHit hit))
                    {
                        failures.Add(
                            $"[{sceneName}] [PipeBridge] '{pb.name}/{seg.name}' clearance < {PipeBridgeMinHeadroomMeters:F1}m " +
                            $"blocked by '{GetPath(hit.collider.transform)}' at {Fmt(hit.point)}.");
                    }
                }
            }

            if (pipeBridgeCount < 3 || pipeSegCount == 0)
            {
                failures.Add($"[{sceneName}] [PipeBridge] Expected >= 3 PipeBridge_* groups with segments, found groups={pipeBridgeCount}, segs={pipeSegCount}.");
            }
            else
            {
                TestContext.Out.WriteLine(
                    $"[{sceneName}] Verified {pipeBridgeCount} PipeBridges ({pipeSegCount - skippedSiloAnchorSegs}/{pipeSegCount} open spans checked, {skippedSiloAnchorSegs} tank-anchored skipped).");
            }

            // Werkstor Süd access check
            GameObject werkstor = GameObject.Find("Environment/Buildings/Compiled_building_werkstor_sued");
            if (werkstor == null)
            {
                failures.Add($"[{sceneName}] [Werkstor] Missing Compiled_building_werkstor_sued.");
            }
            else
            {
                ExtractionZoneBehaviour[] exfils = UnityEngine.Object.FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Exclude);
                ExtractionZoneBehaviour werkstorExfil = null;
                for (int i = 0; i < exfils.Length; i++)
                {
                    if (exfils[i] != null && exfils[i].name.IndexOf("werkstor", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        werkstorExfil = exfils[i];
                        break;
                    }
                }

                Vector3 southApproach = werkstorExfil != null
                    ? werkstorExfil.transform.position
                    : werkstor.transform.position + new Vector3(-6f, 0f, -20f);
                float sy = TryFindGroundHit(southApproach + Vector3.up * 2.5f, 6.0f, null, out RaycastHit sgh)
                    ? sgh.point.y
                    : SampleTerrainYOrFallback(southApproach, werkstor.transform.position.y);
                southApproach.y = sy;

                Vector3 northEntry = new Vector3(southApproach.x, sy, southApproach.z + 18f);
                northEntry.y = TryFindGroundHit(northEntry + Vector3.up * 2.5f, 6.0f, null, out RaycastHit ngh)
                    ? ngh.point.y
                    : SampleTerrainYOrFallback(northEntry, sy);

                if (NavMesh.SamplePosition(southApproach, out NavMeshHit sNav, NavSampleRadius, NavMesh.AllAreas) &&
                    NavMesh.SamplePosition(northEntry, out NavMeshHit nNav, NavSampleRadius, NavMesh.AllAreas))
                {
                    if (!HasCompleteNavPath(sNav.position, nNav.position, out NavMeshPathStatus status))
                    {
                        failures.Add($"[{sceneName}] [Werkstor] NavMesh path through Werkstor Süd incomplete ({status}).");
                    }
                }
                else
                {
                    failures.Add($"[{sceneName}] [Werkstor] NavMesh missing near Werkstor Süd approach {Fmt(southApproach)}.");
                }
            }
        }

        private void AuditBridgeCrossing(
            string sceneName,
            Transform bridgeRoot,
            bool expectOverpassUnderClearance,
            List<string> failures)
        {
            BoxCollider deckCol = null;
            BoxCollider startRampCol = null;
            BoxCollider endRampCol = null;

            foreach (Transform child in bridgeRoot)
            {
                if (child.name.StartsWith("BridgeDeck_", StringComparison.Ordinal))
                {
                    deckCol = child.GetComponent<BoxCollider>();
                }
                else if (child.name.StartsWith("BridgeRamp_Start_", StringComparison.Ordinal))
                {
                    startRampCol = child.GetComponent<BoxCollider>();
                }
                else if (child.name.StartsWith("BridgeRamp_End_", StringComparison.Ordinal))
                {
                    endRampCol = child.GetComponent<BoxCollider>();
                }
            }

            if (deckCol == null)
            {
                failures.Add($"[{sceneName}] [Bridge] '{bridgeRoot.name}' missing BridgeDeck_* BoxCollider.");
                return;
            }

            Transform deckTf = deckCol.transform;
            float halfDeckLen = deckCol.size.z * 0.5f;
            float deckTopY = deckCol.size.y * 0.5f;
            Vector3 deckStart = deckTf.TransformPoint(new Vector3(0f, deckTopY, -halfDeckLen));
            Vector3 deckEnd = deckTf.TransformPoint(new Vector3(0f, deckTopY, halfDeckLen));

            Vector3 startOuter = deckStart;
            if (startRampCol != null)
            {
                Vector3 rA = startRampCol.transform.TransformPoint(new Vector3(0f, startRampCol.size.y * 0.5f, -startRampCol.size.z * 0.5f));
                Vector3 rB = startRampCol.transform.TransformPoint(new Vector3(0f, startRampCol.size.y * 0.5f, startRampCol.size.z * 0.5f));
                startOuter = Vector3.Distance(rA, deckStart) > Vector3.Distance(rB, deckStart) ? rA : rB;
            }

            Vector3 endOuter = deckEnd;
            if (endRampCol != null)
            {
                Vector3 rA = endRampCol.transform.TransformPoint(new Vector3(0f, endRampCol.size.y * 0.5f, -endRampCol.size.z * 0.5f));
                Vector3 rB = endRampCol.transform.TransformPoint(new Vector3(0f, endRampCol.size.y * 0.5f, endRampCol.size.z * 0.5f));
                endOuter = Vector3.Distance(rA, deckEnd) > Vector3.Distance(rB, deckEnd) ? rA : rB;
            }

            Vector3 along = endOuter - startOuter;
            along.y = 0f;
            if (along.sqrMagnitude < 1e-4f)
            {
                along = bridgeRoot.forward;
            }
            along.Normalize();

            Vector3 preStart = startOuter - along * 2.0f;
            Vector3 postEnd = endOuter + along * 2.0f;

            // On wide bridges (width >= 6m), verify left/center/right lanes: a single-lane barricade is legal
            // as long as at least one continuous lane stays both capsule-clear and NavMesh PathComplete.
            float bridgeWidth = deckCol.size.x;
            float[] laneOffsets = bridgeWidth >= 6.0f
                ? new[] { -2.0f, 0.0f, 2.0f }
                : new[] { 0.0f };
            Vector3 rightAxis = deckTf.right;
            rightAxis.y = 0f;
            if (rightAxis.sqrMagnitude < 1e-4f)
            {
                rightAxis = Vector3.Cross(Vector3.up, along);
            }
            rightAxis.Normalize();

            var laneFailures = new List<string>(laneOffsets.Length);
            int passableLaneCount = 0;
            for (int li = 0; li < laneOffsets.Length; li++)
            {
                float lat = laneOffsets[li];
                string laneLabel = lat < -0.1f ? "L" : (lat > 0.1f ? "R" : "C");
                Vector3 shift = rightAxis * lat;

                Vector3 lPre = preStart + shift;
                lPre.y = TryFindGroundHit(lPre + Vector3.up * 2.5f, 6.0f, null, out RaycastHit psHit)
                    ? psHit.point.y
                    : startOuter.y;
                Vector3 lPost = postEnd + shift;
                lPost.y = TryFindGroundHit(lPost + Vector3.up * 2.5f, 6.0f, null, out RaycastHit peHit)
                    ? peHit.point.y
                    : endOuter.y;

                Vector3[] laneWaypoints =
                {
                    lPre,
                    startOuter + shift,
                    deckStart + shift,
                    deckEnd + shift,
                    endOuter + shift,
                    lPost,
                };

                if (IsSlopedPathBlocked(
                    laneWaypoints,
                    PlayerCapsuleRadius,
                    PlayerCapsuleHeight,
                    PlayerStepOffset,
                    null,
                    out RaycastHit hit))
                {
                    laneFailures.Add(
                        $"lane {laneLabel}({lat:+0.0;-0.0;0.0}m) blocked by '{GetPath(hit.collider.transform)}' at {Fmt(hit.point)}");
                    continue;
                }

                if (!NavMesh.SamplePosition(lPre, out NavMeshHit startNav, NavSampleRadius, NavMesh.AllAreas))
                {
                    laneFailures.Add($"lane {laneLabel} missing NavMesh before start abutment @ {Fmt(lPre)}");
                    continue;
                }

                if (!NavMesh.SamplePosition(lPost, out NavMeshHit endNav, NavSampleRadius, NavMesh.AllAreas))
                {
                    laneFailures.Add($"lane {laneLabel} missing NavMesh after end abutment @ {Fmt(lPost)}");
                    continue;
                }

                if (!HasCompleteNavPath(startNav.position, endNav.position, out NavMeshPathStatus status))
                {
                    laneFailures.Add($"lane {laneLabel} NavMesh crossing incomplete ({status})");
                    continue;
                }

                passableLaneCount++;
            }

            if (passableLaneCount == 0)
            {
                failures.Add(
                    $"[{sceneName}] [Bridge] '{bridgeRoot.name}' (width={bridgeWidth:F1}m) has 0 passable lanes: " +
                    string.Join("; ", laneFailures) + ".");
            }
            else if (laneFailures.Count > 0)
            {
                TestContext.Out.WriteLine(
                    $"[{sceneName}] [Bridge] '{bridgeRoot.name}' passable ({passableLaneCount}/{laneOffsets.Length} lanes clear; partial: {string.Join("; ", laneFailures)}).");
            }

            if (expectOverpassUnderClearance)
            {
                // Perpendicular pass beneath elevated deck along local X (across the rail tracks)
                Vector3 underCenter = bridgeRoot.position;
                float groundY = SampleTerrainYOrFallback(underCenter, underCenter.y);
                Vector3 sideA = bridgeRoot.TransformPoint(new Vector3(-(deckCol.size.x * 0.5f + 3.0f), 0f, 0f));
                Vector3 sideB = bridgeRoot.TransformPoint(new Vector3(deckCol.size.x * 0.5f + 3.0f, 0f, 0f));
                sideA.y = SampleTerrainYOrFallback(sideA, groundY);
                sideB.y = SampleTerrainYOrFallback(sideB, groundY);

                if (IsCapsuleWalkBlocked(
                    sideA,
                    sideB,
                    PlayerCapsuleRadius,
                    2.0f,
                    PlayerStepOffset,
                    null,
                    out RaycastHit uHit))
                {
                    failures.Add(
                        $"[{sceneName}] [Overpass] Passage beneath '{bridgeRoot.name}' blocked by " +
                        $"'{GetPath(uHit.collider.transform)}' at {Fmt(uHit.point)}.");
                }

                if (NavMesh.SamplePosition(sideA, out NavMeshHit uaNav, NavSampleRadius, NavMesh.AllAreas) &&
                    NavMesh.SamplePosition(sideB, out NavMeshHit ubNav, NavSampleRadius, NavMesh.AllAreas))
                {
                    if (!HasCompleteNavPath(uaNav.position, ubNav.position, out NavMeshPathStatus uStatus))
                    {
                        failures.Add($"[{sceneName}] [Overpass] NavMesh beneath '{bridgeRoot.name}' incomplete ({uStatus}).");
                    }
                }
                else
                {
                    failures.Add($"[{sceneName}] [Overpass] NavMesh missing beneath '{bridgeRoot.name}' @ {Fmt(underCenter)}.");
                }
            }
        }

        private void AuditExfils(
            string sceneName,
            IReadOnlyList<LargeMapSpawnPoint> spawns,
            List<string> failures,
            AuditStats stats)
        {
            ExtractionZoneBehaviour[] exfils = UnityEngine.Object.FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Exclude);
            if (exfils.Length < 4)
            {
                failures.Add($"[{sceneName}] [Exfil] Expected >= 4 ExtractionZoneBehaviour zones, found {exfils.Length}.");
            }

            for (int i = 0; i < exfils.Length; i++)
            {
                ExtractionZoneBehaviour ez = exfils[i];
                if (ez == null)
                {
                    continue;
                }

                stats.Exfils++;
                Vector3 center = ez.transform.position;
                if (!NavMesh.SamplePosition(center, out NavMeshHit exNav, NavSampleRadius, NavMesh.AllAreas))
                {
                    failures.Add($"[{sceneName}] [Exfil] '{ez.name}' @ {Fmt(center)} missing NavMesh.");
                    continue;
                }

                if (spawns != null && spawns.Count > 0)
                {
                    Vector3 spawnPos = FindNearestSpawnPosition(spawns, center);
                    if (NavMesh.SamplePosition(spawnPos, out NavMeshHit spNav, NavSampleRadius, NavMesh.AllAreas) &&
                        !HasCompleteNavPath(spNav.position, exNav.position, out NavMeshPathStatus status))
                    {
                        failures.Add(
                            $"[{sceneName}] [Exfil] '{ez.name}' unreachable from nearest spawn ({status}).");
                    }
                }

                if (HasCapsuleOverlapBlocker(
                    exNav.position,
                    PlayerCapsuleRadius,
                    PlayerCapsuleHeight,
                    SpawnOverlapFootClearance,
                    null,
                    out Collider blocker))
                {
                    failures.Add(
                        $"[{sceneName}] [Exfil] '{ez.name}' center @ {Fmt(exNav.position)} overlaps solid collider '{GetPath(blocker.transform)}'.");
                }
            }
        }

        private static void AuditVisitPoiContracts(
            string sceneName,
            string sectorId,
            LargeMapWorldRuntime runtime,
            BuildingEnemySpawnZone[] buildings,
            IReadOnlyList<LargeMapSpawnPoint> spawns,
            List<string> failures,
            AuditStats stats)
        {
            string contractsPath = Path.Combine(Application.dataPath, "_Project", "Data", "contracts.json");
            if (!File.Exists(contractsPath))
            {
                failures.Add($"[{sceneName}] [Contracts] Missing contracts.json at '{contractsPath}'.");
                return;
            }

            HashSet<string> expectedPois = LoadVisitPoiTargetsForSector(contractsPath, sectorId);
            IReadOnlyList<FixedPoiWorldAnchor> anchors = runtime.FixedPoiAnchors;

            foreach (string poiId in expectedPois)
            {
                stats.VisitPois++;
                string normalized = ContractService.NormalizePoiId(poiId);
                int matchCount = 0;
                FixedPoiWorldAnchor matchedAnchor = default;
                for (int i = 0; i < anchors.Count; i++)
                {
                    if (string.Equals(ContractService.NormalizePoiId(anchors[i].PoiId), normalized, StringComparison.OrdinalIgnoreCase))
                    {
                        matchedAnchor = anchors[i];
                        matchCount++;
                    }
                }

                if (matchCount != 1)
                {
                    failures.Add(
                        $"[{sceneName}] [VisitPoi] Target '{poiId}' expected 1 unique FixedPoiAnchor, found {matchCount}.");
                    continue;
                }

                if (spawns == null || spawns.Count == 0)
                {
                    continue;
                }

                Vector3 nearestSpawn = FindNearestSpawnPosition(spawns, matchedAnchor.WorldPosition);
                if (!NavMesh.SamplePosition(nearestSpawn, out NavMeshHit spNav, NavSampleRadius, NavMesh.AllAreas))
                {
                    continue;
                }

                // Prefer sampling an exterior door/approach around the POI building footprint if center is inside a wall
                bool reached = false;
                NavMeshPathStatus lastStatus = NavMeshPathStatus.PathInvalid;
                if (NavMesh.SamplePosition(matchedAnchor.WorldPosition, out NavMeshHit centerNav, matchedAnchor.TriggerRadiusMeters * 0.6f, NavMesh.AllAreas))
                {
                    if (HasCompleteNavPath(spNav.position, centerNav.position, out lastStatus))
                    {
                        reached = true;
                    }
                }

                if (!reached)
                {
                    BuildingEnemySpawnZone matchingZone = FindBuildingZoneById(buildings, matchedAnchor.BuildingId);
                    if (matchingZone != null)
                    {
                        Vector3 zp = matchingZone.transform.position;
                        float r = Mathf.Clamp(matchedAnchor.TriggerRadiusMeters * 0.65f, 4f, 14f);
                        for (int k = 0; k < 8; k++)
                        {
                            float ang = k * (Mathf.PI * 0.25f);
                            Vector3 probe = zp + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                            if (NavMesh.SamplePosition(probe, out NavMeshHit ringNav, NavSampleRadius, NavMesh.AllAreas) &&
                                HasCompleteNavPath(spNav.position, ringNav.position, out lastStatus))
                            {
                                reached = true;
                                break;
                            }
                        }
                    }
                }

                if (!reached)
                {
                    failures.Add(
                        $"[{sceneName}] [VisitPoi] Target '{poiId}' ({matchedAnchor.BuildingId}) unreachable via NavMesh ({lastStatus}).");
                }
            }
        }

        private void AuditLootAndOutpostChests(string sceneName, List<string> failures, AuditStats stats)
        {
            LootContainerInteractable[] crates = UnityEngine.Object.FindObjectsByType<LootContainerInteractable>(FindObjectsInactive.Exclude);
            for (int i = 0; i < crates.Length; i++)
            {
                LootContainerInteractable crate = crates[i];
                if (crate == null)
                {
                    continue;
                }

                stats.Loot++;
                AuditInteractableGroundingAndAccess(
                    sceneName,
                    "Loot",
                    crate.transform,
                    crate.InteractRangeMeters,
                    failures);
            }

            RaiderOutpostChestInteractable[] chests = UnityEngine.Object.FindObjectsByType<RaiderOutpostChestInteractable>(FindObjectsInactive.Exclude);
            for (int i = 0; i < chests.Length; i++)
            {
                RaiderOutpostChestInteractable chest = chests[i];
                if (chest == null)
                {
                    continue;
                }

                stats.Chests++;
                AuditInteractableGroundingAndAccess(
                    sceneName,
                    "OutpostChest",
                    chest.transform,
                    chest.InteractRangeMeters,
                    failures);
            }
        }

        private void AuditInteractableGroundingAndAccess(
            string sceneName,
            string category,
            Transform target,
            float interactRange,
            List<string> failures)
        {
            float bottomY = TryComputeRendererBounds(target, out Bounds visualBounds)
                ? visualBounds.min.y
                : target.position.y;
            Vector3 probeOrigin = new Vector3(target.position.x, Mathf.Max(target.position.y + 0.35f, bottomY + 0.45f), target.position.z);

            if (!TryFindGroundHit(probeOrigin, 3.0f, target, out RaycastHit groundHit))
            {
                failures.Add($"[{sceneName}] [{category}] '{GetPath(target)}' @ {Fmt(target.position)} has no supporting surface below.");
            }
            else
            {
                float gap = bottomY - groundHit.point.y;
                if (gap > MaxLootFloatMeters)
                {
                    failures.Add(
                        $"[{sceneName}] [{category}] '{GetPath(target)}' floating {gap:F2}m above '{GetPath(groundHit.collider.transform)}' " +
                        $"(bottomY={bottomY:F2}, surfaceY={groundHit.point.y:F2}).");
                }
            }

            float radiusA = Mathf.Clamp(interactRange * 0.62f, 0.85f, 1.65f);
            float radiusB = Mathf.Clamp(interactRange * 0.40f, 0.68f, 1.05f);
            float[] radii = { radiusA, radiusB };
            bool foundAccess = false;
            Vector3 aimPoint = visualBounds.size.sqrMagnitude > 1e-4f
                ? visualBounds.center
                : target.position + Vector3.up * 0.4f;

            for (int ri = 0; ri < radii.Length && !foundAccess; ri++)
            {
                float dist = radii[ri];
                for (int k = 0; k < 8; k++)
                {
                    float ang = k * (Mathf.PI * 0.25f);
                    Vector3 candXZ = target.position + new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                    if (!TryFindGroundHit(candXZ + Vector3.up * 1.4f, 3.2f, target, out RaycastHit standHit))
                    {
                        continue;
                    }

                    if (Mathf.Abs(standHit.point.y - bottomY) > 1.2f)
                    {
                        continue;
                    }

                    Vector3 footPos = new Vector3(candXZ.x, standHit.point.y, candXZ.z);
                    if (HasCapsuleOverlapBlocker(
                        footPos,
                        PlayerCapsuleRadius,
                        PlayerCapsuleHeight,
                        SpawnOverlapFootClearance,
                        target,
                        out _))
                    {
                        continue;
                    }

                    Vector3 eyePos = footPos + Vector3.up * 1.1f;
                    Vector3 delta = aimPoint - eyePos;
                    float segLen = delta.magnitude;
                    if (segLen <= 0.05f || !IsRayBlockedBySolidWall(eyePos, delta / segLen, segLen - 0.1f, target))
                    {
                        foundAccess = true;
                        break;
                    }
                }
            }

            if (!foundAccess)
            {
                failures.Add(
                    $"[{sceneName}] [{category}] '{GetPath(target)}' @ {Fmt(target.position)} has no free accessible stance within {interactRange:F1}m.");
            }
        }

        private static IEnumerator AuditNightAtmosphere(string sceneName, List<string> failures)
        {
            SuburbAtmosphereController atmo = UnityEngine.Object.FindAnyObjectByType<SuburbAtmosphereController>();
            if (atmo == null)
            {
                failures.Add($"[{sceneName}] [Atmosphere] Missing SuburbAtmosphereController.");
                yield break;
            }

            AtmosphereAndFlashlightState prevState = atmo.State;
            RaidTimeOfDayPreset prevPreset = prevState != null ? prevState.TimeOfDay : RaidTimeOfDayPreset.LateAutumnDay;
            float prevFogDensity = RenderSettings.fogDensity;
            Color prevFogColor = RenderSettings.fogColor;
            Color prevSky = RenderSettings.ambientSkyColor;
            Color prevEq = RenderSettings.ambientEquatorColor;
            Color prevGnd = RenderSettings.ambientGroundColor;

            GameObject sunGo = GameObject.Find("SunLight");
            Light sunLight = sunGo != null ? sunGo.GetComponent<Light>() : null;
            float prevSunIntensity = sunLight != null ? sunLight.intensity : -1f;

            var testState = new AtmosphereAndFlashlightState(AtmosphereConfig.Default());
            testState.ResetForRaid(RaidTimeOfDayPreset.QuarantineNight);
            testState.SetFlashlight(true);

            atmo.BindState(testState, null);
            yield return null;

            if (RenderSettings.fogDensity < 0.015f)
            {
                failures.Add($"[{sceneName}] [Atmosphere] QuarantineNight fogDensity too low ({RenderSettings.fogDensity:F4}).");
            }

            if (sunLight != null && sunLight.intensity >= 1.2f)
            {
                failures.Add($"[{sceneName}] [Atmosphere] QuarantineNight sun intensity did not dim ({sunLight.intensity:F2}).");
            }

            if (atmo.PlayerFlashlight == null)
            {
                TestContext.Out.WriteLine($"[{sceneName}] [Atmosphere] Note: PlayerFlashlight is not assigned on SuburbAtmosphereController (expected before player spawn).");
            }
            else if (!atmo.PlayerFlashlight.enabled || atmo.PlayerFlashlight.intensity <= 0.1f)
            {
                failures.Add(
                    $"[{sceneName}] [Atmosphere] Flashlight did not turn on in QuarantineNight " +
                    $"(enabled={atmo.PlayerFlashlight.enabled}, intensity={atmo.PlayerFlashlight.intensity:F2}).");
            }

            // Restore cleanly
            RaidGameCoordinator prevCoord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            if (prevState != null)
            {
                atmo.BindState(prevState, prevCoord);
            }
            else
            {
                var restoreState = new AtmosphereAndFlashlightState(AtmosphereConfig.Default());
                restoreState.ResetForRaid(prevPreset);
                atmo.BindState(restoreState, prevCoord);
            }

            RenderSettings.fogDensity = prevFogDensity;
            RenderSettings.fogColor = prevFogColor;
            RenderSettings.ambientSkyColor = prevSky;
            RenderSettings.ambientEquatorColor = prevEq;
            RenderSettings.ambientGroundColor = prevGnd;
            if (sunLight != null && prevSunIntensity >= 0f)
            {
                sunLight.intensity = prevSunIntensity;
            }

            yield return null;
        }

        private bool IsCapsuleWalkBlocked(
            Vector3 fromFoot,
            Vector3 toFoot,
            float radius,
            float height,
            float stepOffset,
            Transform ignoreSubtree,
            out RaycastHit blockingHit)
        {
            blockingHit = default;
            Vector3 delta = toFoot - fromFoot;
            float dist = delta.magnitude;
            if (dist <= 0.001f)
            {
                return false;
            }

            Vector3 dir = delta / dist;
            float bottomOffset = stepOffset + radius;
            float topOffset = Mathf.Max(bottomOffset + 0.02f, height - radius);
            Vector3 pBottom = fromFoot + Vector3.up * bottomOffset;
            Vector3 pTop = fromFoot + Vector3.up * topOffset;

            int count = Physics.CapsuleCastNonAlloc(
                pBottom,
                pTop,
                radius,
                dir,
                _capsuleBuffer,
                dist,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            float bestDist = float.MaxValue;
            bool blocked = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = _capsuleBuffer[i];
                if (h.collider == null || ShouldIgnoreActorOrSubtree(h.collider, ignoreSubtree))
                {
                    continue;
                }

                // Ignore walkable flat ground/ramp contacts directly underfoot inside stepOffset tolerance
                if (h.distance <= 0.0001f && h.normal.y > 0.72f)
                {
                    continue;
                }

                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    blockingHit = h;
                    blocked = true;
                }
            }

            return blocked;
        }

        private bool TryBuildSurfaceWalkPath(
            Vector3 from,
            Vector3 to,
            float initialGroundY,
            Transform ignoreGroundSubtree,
            out Vector3[] waypoints,
            out string stepFailure)
        {
            stepFailure = null;
            float horizDist = Vector2.Distance(new Vector2(from.x, from.z), new Vector2(to.x, to.z));
            int segments = Mathf.Max(2, Mathf.CeilToInt(horizDist / 0.25f));
            waypoints = new Vector3[segments + 1];

            float prevY = initialGroundY;
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                Vector3 sampleXZ = Vector3.Lerp(from, to, t);
                float rayStartY = prevY + 0.65f;
                Vector3 rayOrigin = new Vector3(sampleXZ.x, rayStartY, sampleXZ.z);
                float y = TryFindGroundHit(rayOrigin, 2.0f, ignoreGroundSubtree, out RaycastHit gh)
                    ? gh.point.y
                    : SampleTerrainYOrFallback(sampleXZ, prevY);

                if (i > 0 && Mathf.Abs(y - prevY) > PlayerStepOffset)
                {
                    stepFailure =
                        $"unwalkable step delta {Mathf.Abs(y - prevY):F2}m > {PlayerStepOffset:F2}m at {Fmt(new Vector3(sampleXZ.x, y, sampleXZ.z))}";
                    return false;
                }

                waypoints[i] = new Vector3(sampleXZ.x, y, sampleXZ.z);
                prevY = y;
            }

            return true;
        }

        private bool IsSlopedPathBlocked(
            Vector3[] waypoints,
            float radius,
            float height,
            float stepOffset,
            Transform ignoreSubtree,
            out RaycastHit blockingHit)
        {
            blockingHit = default;
            for (int i = 0; i < waypoints.Length - 1; i++)
            {
                if (IsCapsuleWalkBlocked(
                    waypoints[i],
                    waypoints[i + 1],
                    radius,
                    height,
                    stepOffset,
                    ignoreSubtree,
                    out blockingHit))
                {
                    return true;
                }
            }

            return false;
        }

        private bool HasCapsuleOverlapBlocker(
            Vector3 footPos,
            float radius,
            float height,
            float footClearance,
            Transform ignoreSubtree,
            out Collider blocker)
        {
            blocker = null;
            float bottomOffset = footClearance + radius;
            float topOffset = Mathf.Max(bottomOffset + 0.02f, height - radius);
            Vector3 pBottom = footPos + Vector3.up * bottomOffset;
            Vector3 pTop = footPos + Vector3.up * topOffset;

            int count = Physics.OverlapCapsuleNonAlloc(
                pBottom,
                pTop,
                radius,
                _overlapBuffer,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null || ShouldIgnoreActorOrSubtree(col, ignoreSubtree))
                {
                    continue;
                }

                blocker = col;
                return true;
            }

            return false;
        }

        private bool TryFindGroundHit(
            Vector3 origin,
            float maxDistance,
            Transform ignoreSubtree,
            out RaycastHit bestHit)
        {
            bestHit = default;
            int count = Physics.RaycastNonAlloc(
                origin,
                Vector3.down,
                _rayBuffer,
                maxDistance,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            float closestDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = _rayBuffer[i];
                if (h.collider == null || ShouldIgnoreActorOrSubtree(h.collider, ignoreSubtree))
                {
                    continue;
                }

                if (h.normal.y < 0.4f)
                {
                    continue;
                }

                if (h.distance < closestDist)
                {
                    closestDist = h.distance;
                    bestHit = h;
                    found = true;
                }
            }

            return found;
        }

        private bool IsRayBlockedBySolidWall(
            Vector3 origin,
            Vector3 direction,
            float distance,
            Transform ignoreSubtree)
        {
            int count = Physics.RaycastNonAlloc(
                origin,
                direction,
                _rayBuffer,
                distance,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                RaycastHit h = _rayBuffer[i];
                if (h.collider == null || ShouldIgnoreActorOrSubtree(h.collider, ignoreSubtree))
                {
                    continue;
                }

                return true;
            }

            return false;
        }

        private static bool ShouldIgnoreActorOrSubtree(Collider col, Transform ignoreSubtree)
        {
            if (col.isTrigger)
            {
                return true;
            }

            if (ignoreSubtree != null && col.transform.IsChildOf(ignoreSubtree))
            {
                return true;
            }

            if (col is CharacterController)
            {
                return true;
            }

            return col.GetComponentInParent<ZombieEnemyController>() != null ||
                   col.GetComponentInParent<RaiderEnemyController>() != null ||
                   col.GetComponentInParent<ThirdPersonCapsuleController>() != null;
        }

        private static bool HasCompleteNavPath(Vector3 from, Vector3 to, out NavMeshPathStatus status)
        {
            var path = new NavMeshPath();
            bool ok = NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path);
            status = path.status;
            return ok && path.status == NavMeshPathStatus.PathComplete;
        }

        private static Vector3 FindNearestSpawnPosition(IReadOnlyList<LargeMapSpawnPoint> spawns, Vector3 target)
        {
            Vector3 best = spawns[0].Position;
            float bestDistSq = (best - target).sqrMagnitude;
            for (int i = 1; i < spawns.Count; i++)
            {
                float dSq = (spawns[i].Position - target).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = spawns[i].Position;
                }
            }

            return best;
        }

        private static BuildingEnemySpawnZone FindBuildingZoneById(BuildingEnemySpawnZone[] zones, string buildingId)
        {
            if (string.IsNullOrWhiteSpace(buildingId))
            {
                return null;
            }

            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i] != null && string.Equals(zones[i].BuildingId, buildingId, StringComparison.OrdinalIgnoreCase))
                {
                    return zones[i];
                }
            }

            return null;
        }

        private static Transform FindDescendantByToken(Transform root, string token)
        {
            if (root == null || string.IsNullOrEmpty(token))
            {
                return null;
            }

            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t != root && t.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return t;
                }
            }

            return null;
        }

        private static Transform FindDirectChildStartingWithToken(Transform parent, string prefix, string token)
        {
            if (parent == null)
            {
                return null;
            }

            foreach (Transform child in parent)
            {
                if (child.name.StartsWith(prefix, StringComparison.Ordinal) &&
                    child.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return child;
                }
            }

            return null;
        }

        private static float SampleTerrainYOrFallback(Vector3 worldPos, float fallbackY)
        {
            Terrain terrain = Terrain.activeTerrain;
            if (terrain != null)
            {
                return terrain.SampleHeight(worldPos) + terrain.transform.position.y;
            }

            return fallbackY;
        }

        private static bool TryComputeRendererBounds(Transform root, out Bounds combined)
        {
            combined = default;
            bool hasBounds = false;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(false);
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

            return hasBounds;
        }

        private static bool TryGetDirectionVector(string dir, out int dx, out int dz)
        {
            dx = 0;
            dz = 0;
            if (string.IsNullOrEmpty(dir))
            {
                return false;
            }

            switch (dir.Trim().ToUpperInvariant())
            {
                case "N": dz = 1; return true;
                case "S": dz = -1; return true;
                case "E": dx = 1; return true;
                case "W": dx = -1; return true;
                default: return false;
            }
        }

        private static string ResolveBuildingJsonPath(string buildingsDir, string archetypesDir, string buildingId)
        {
            string direct = Path.Combine(buildingsDir, $"{buildingId}.json");
            if (File.Exists(direct))
            {
                return direct;
            }

            string arch = Path.Combine(archetypesDir, $"{buildingId}.json");
            if (File.Exists(arch))
            {
                return arch;
            }

            return null;
        }

        private static string GetPath(Transform t)
        {
            if (t == null)
            {
                return "<null>";
            }

            var sb = new StringBuilder(t.name);
            Transform cur = t.parent;
            while (cur != null)
            {
                sb.Insert(0, '/');
                sb.Insert(0, cur.name);
                cur = cur.parent;
            }

            return sb.ToString();
        }

        private static string Fmt(Vector3 v) =>
            string.Format(CultureInfo.InvariantCulture, "({0:F2},{1:F2},{2:F2})", v.x, v.y, v.z);

        private static string FormatFailures(string sceneName, List<string> failures)
        {
            var sb = new StringBuilder();
            sb.Append(sceneName).Append(" QA failed with ").Append(failures.Count).AppendLine(" issue(s):");
            int maxShow = Math.Min(failures.Count, 40);
            for (int i = 0; i < maxShow; i++)
            {
                sb.Append("  - ").AppendLine(failures[i]);
            }

            if (failures.Count > maxShow)
            {
                sb.Append("  ... and ").Append(failures.Count - maxShow).AppendLine(" more.");
            }

            return sb.ToString();
        }

        private static HashSet<string> LoadVisitPoiTargetsForSector(string contractsPath, string sectorId)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var root = MiniJson.Parse(File.ReadAllText(contractsPath, Encoding.UTF8)) as Dictionary<string, object>;
            if (root == null)
            {
                return result;
            }

            string[] groups = { "storyContracts", "repeatableTemplates" };
            for (int gi = 0; gi < groups.Length; gi++)
            {
                if (!root.TryGetValue(groups[gi], out object groupObj) || !(groupObj is List<object> contracts))
                {
                    continue;
                }

                for (int ci = 0; ci < contracts.Count; ci++)
                {
                    if (!(contracts[ci] is Dictionary<string, object> contract) ||
                        !contract.TryGetValue("objectives", out object objListObj) ||
                        !(objListObj is List<object> objectives))
                    {
                        continue;
                    }

                    for (int oi = 0; oi < objectives.Count; oi++)
                    {
                        if (!(objectives[oi] is Dictionary<string, object> obj))
                        {
                            continue;
                        }

                        string type = GetString(obj, "type");
                        string objSector = GetString(obj, "sectorId");
                        string targetId = GetString(obj, "targetId");
                        if (string.Equals(type, "VisitPoi", StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(objSector, sectorId, StringComparison.OrdinalIgnoreCase) &&
                            !string.IsNullOrEmpty(targetId))
                        {
                            result.Add(targetId);
                        }
                    }
                }
            }

            return result;
        }

        private static BuildingLayoutDef ParseBuildingLayout(string json)
        {
            var root = MiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null)
            {
                return null;
            }

            var def = new BuildingLayoutDef
            {
                CellSize = GetFloat(root, "gridCellSizeMeters", 2.0f),
                FloorHeight = GetFloat(root, "floorHeightMeters", 3.5f),
                GridWidth = GetInt(root, "gridWidth", 0),
                GridDepth = GetInt(root, "gridDepth", 0),
            };

            if (root.TryGetValue("floors", out object floorsObj) && floorsObj is List<object> floorsList)
            {
                for (int fi = 0; fi < floorsList.Count; fi++)
                {
                    if (!(floorsList[fi] is Dictionary<string, object> floorDict))
                    {
                        continue;
                    }

                    var fl = new FloorLayoutDef
                    {
                        FloorIndex = GetInt(floorDict, "floorIndex", fi),
                    };

                    if (floorDict.TryGetValue("openings", out object opsObj) && opsObj is List<object> opsList)
                    {
                        for (int oi = 0; oi < opsList.Count; oi++)
                        {
                            if (!(opsList[oi] is Dictionary<string, object> opDict))
                            {
                                continue;
                            }

                            fl.Openings.Add(new OpeningDef
                            {
                                X = GetInt(opDict, "x", 0),
                                Z = GetInt(opDict, "z", 0),
                                Dir = GetString(opDict, "dir"),
                                Kind = GetString(opDict, "kind"),
                            });
                        }
                    }

                    def.Floors.Add(fl);
                }
            }

            if (root.TryGetValue("stairs", out object stairsObj) && stairsObj is List<object> stairsList)
            {
                for (int si = 0; si < stairsList.Count; si++)
                {
                    if (!(stairsList[si] is Dictionary<string, object> stDict))
                    {
                        continue;
                    }

                    var st = new StairDef
                    {
                        Id = GetString(stDict, "id"),
                        FromFloor = GetInt(stDict, "fromFloor", 0),
                        ToFloor = GetInt(stDict, "toFloor", 1),
                        Direction = GetString(stDict, "direction"),
                    };

                    if (stDict.TryGetValue("runCells", out object rcObj) && rcObj is List<object> rcList)
                    {
                        for (int ri = 0; ri < rcList.Count; ri++)
                        {
                            if (rcList[ri] is List<object> pair && pair.Count >= 2)
                            {
                                st.RunCells.Add(new Vector2Int(ToInt(pair[0]), ToInt(pair[1])));
                            }
                        }
                    }

                    def.Stairs.Add(st);
                }
            }

            return def;
        }

        private static string GetString(Dictionary<string, object> dict, string key) =>
            dict.TryGetValue(key, out object v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : string.Empty;

        private static int GetInt(Dictionary<string, object> dict, string key, int fallback) =>
            dict.TryGetValue(key, out object v) && v != null ? ToInt(v) : fallback;

        private static float GetFloat(Dictionary<string, object> dict, string key, float fallback) =>
            dict.TryGetValue(key, out object v) && v != null
                ? Convert.ToSingle(v, CultureInfo.InvariantCulture)
                : fallback;

        private static int ToInt(object v) =>
            v is double d ? (int)Math.Round(d) : Convert.ToInt32(v, CultureInfo.InvariantCulture);

        private sealed class AuditStats
        {
            public int Spawns;
            public int Doors;
            public int Stairs;
            public int Exfils;
            public int VisitPois;
            public int Loot;
            public int Chests;
        }

        private sealed class BuildingLayoutDef
        {
            public float CellSize;
            public float FloorHeight;
            public int GridWidth;
            public int GridDepth;
            public readonly List<FloorLayoutDef> Floors = new List<FloorLayoutDef>();
            public readonly List<StairDef> Stairs = new List<StairDef>();
        }

        private sealed class FloorLayoutDef
        {
            public int FloorIndex;
            public readonly List<OpeningDef> Openings = new List<OpeningDef>();
        }

        private sealed class OpeningDef
        {
            public int X;
            public int Z;
            public string Dir;
            public string Kind;
        }

        private sealed class StairDef
        {
            public string Id;
            public int FromFloor;
            public int ToFloor;
            public string Direction;
            public readonly List<Vector2Int> RunCells = new List<Vector2Int>();
        }

        /// <summary>
        /// Minimal dependency-free JSON parser supporting nested arrays (runCells) and objects for building/contract QA files.
        /// </summary>
        private static class MiniJson
        {
            public static object Parse(string text)
            {
                if (string.IsNullOrEmpty(text))
                {
                    return null;
                }

                int idx = 0;
                return ParseValue(text, ref idx);
            }

            private static void SkipWhitespace(string s, ref int i)
            {
                while (i < s.Length && char.IsWhiteSpace(s[i]))
                {
                    i++;
                }
            }

            private static object ParseValue(string s, ref int i)
            {
                SkipWhitespace(s, ref i);
                if (i >= s.Length)
                {
                    return null;
                }

                char c = s[i];
                if (c == '{') return ParseObject(s, ref i);
                if (c == '[') return ParseArray(s, ref i);
                if (c == '"') return ParseString(s, ref i);
                if (c == 't' && i + 4 <= s.Length && string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
                if (c == 'f' && i + 5 <= s.Length && string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
                if (c == 'n' && i + 4 <= s.Length && string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
                return ParseNumber(s, ref i);
            }

            private static Dictionary<string, object> ParseObject(string s, ref int i)
            {
                var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                i++; // skip '{'
                while (true)
                {
                    SkipWhitespace(s, ref i);
                    if (i >= s.Length) break;
                    if (s[i] == '}') { i++; break; }
                    string key = ParseString(s, ref i);
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == ':') i++;
                    dict[key] = ParseValue(s, ref i);
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == ',') i++;
                }

                return dict;
            }

            private static List<object> ParseArray(string s, ref int i)
            {
                var list = new List<object>();
                i++; // skip '['
                while (true)
                {
                    SkipWhitespace(s, ref i);
                    if (i >= s.Length) break;
                    if (s[i] == ']') { i++; break; }
                    list.Add(ParseValue(s, ref i));
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == ',') i++;
                }

                return list;
            }

            private static string ParseString(string s, ref int i)
            {
                i++; // skip opening '"'
                var sb = new StringBuilder();
                while (i < s.Length)
                {
                    char c = s[i++];
                    if (c == '"') break;
                    if (c == '\\' && i < s.Length)
                    {
                        char esc = s[i++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (i + 4 <= s.Length &&
                                    int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                                {
                                    sb.Append((char)code);
                                    i += 4;
                                }
                                break;
                            default: sb.Append(esc); break;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }

                return sb.ToString();
            }

            private static double ParseNumber(string s, ref int i)
            {
                int start = i;
                while (i < s.Length)
                {
                    char c = s[i];
                    if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E')
                    {
                        i++;
                    }
                    else
                    {
                        break;
                    }
                }

                string token = s.Substring(start, i - start);
                return double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double val) ? val : 0.0;
            }
        }
    }
}
