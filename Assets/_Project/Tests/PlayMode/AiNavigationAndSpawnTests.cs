using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// PlayMode verification for Alpha Bug Pass #154, #164, #165:
    /// - #154: Outpost exterior fortifications attach carving NavMeshObstacles and non-vehicle runtime watchdog does not teleport-loop.
    /// - #164: ClarifierBasin_* (including MeshCollider walkway/coping rings) are strictly excluded from spawn clearance &amp; BuildingEnemySpawnZone.
    /// - #165: Multi-floor NavMesh destination resolution preserves target floor Y (never flattens to zombie Y) and picks a complete stair path.
    /// </summary>
    [TestFixture]
    public sealed class AiNavigationAndSpawnTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();
        private readonly List<NavMeshDataInstance> _navInstances = new List<NavMeshDataInstance>();
        private readonly Collider[] _overlapBuf = new Collider[16];
        private readonly RaycastHit[] _rayBuf = new RaycastHit[16];

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            for (int i = _navInstances.Count - 1; i >= 0; i--)
            {
                if (_navInstances[i].valid)
                {
                    NavMesh.RemoveNavMeshData(_navInstances[i]);
                }
            }

            _navInstances.Clear();

            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    Object.Destroy(_created[i]);
                }
            }

            _created.Clear();
            yield return null;
        }

        [Test]
        public void ClarifierBasinMeshCollider_IsExcludedFromSpawnClearanceAndBuildingZone_Issue164()
        {
            Assert.That(EnemySpawnClearance.IsExcludedSpawnStructureName("ClarifierBasin_cb_round_sw"), Is.True);
            Assert.That(EnemySpawnClearance.IsExcludedSpawnStructureName("Clarifier_Walkway"), Is.True);
            Assert.That(EnemySpawnClearance.IsExcludedSpawnStructureName("AerationBasin_01"), Is.True);
            Assert.That(EnemySpawnClearance.IsExcludedSpawnStructureName("PavedZone_01_3D"), Is.False);
            Assert.That(EnemySpawnClearance.IsExcludedSpawnStructureName("Floor_EG"), Is.False);
            Assert.That(EnemySpawnClearance.IsExcludedSpawnStructureName("Walkways_Pavers"), Is.False);
            Assert.That(EnemySpawnClearance.IsExcludedSpawnStructureName("Bridge_Deck"), Is.False);

            Vector3 origin = new Vector3(1400f, 100f, 1400f);

            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "PavedZone_Klaerwerk_Test";
            ground.transform.position = origin + new Vector3(0f, -0.1f, 0f);
            ground.transform.localScale = new Vector3(30f, 0.2f, 30f);
            _created.Add(ground);

            var basinParent = new GameObject("ClarifierBasin_cb_round_sw");
            basinParent.transform.position = origin;
            _created.Add(basinParent);

            var walkway = GameObject.CreatePrimitive(PrimitiveType.Cube);
            walkway.name = "Clarifier_Walkway";
            walkway.transform.SetParent(basinParent.transform, false);
            walkway.transform.localPosition = new Vector3(0f, 1.18f, 0f);
            walkway.transform.localScale = new Vector3(4f, 0.16f, 4f); // top Y = origin.y + 1.26m
            Object.DestroyImmediate(walkway.GetComponent<BoxCollider>());
            walkway.AddComponent<MeshCollider>();

            Physics.SyncTransforms();

            Vector3 onRim = origin + new Vector3(0f, 1.26f, 0f);
            Vector3 onGround = origin + new Vector3(8f, 0.0f, 0f);

            Assert.That(EnemySpawnClearance.IsExcludedSpawnStructureCollider(walkway.GetComponent<Collider>()), Is.True);
            Assert.That(EnemySpawnClearance.IsStandingOnExcludedStructure(onRim, null, _rayBuf), Is.True);
            Assert.That(EnemySpawnClearance.IsStandingOnVehicleOrObstacleRoof(onRim, null, _rayBuf), Is.True);

            EnemyObstructionKind rimKind = EnemySpawnClearance.IsPositionObstructedDetailed(
                onRim,
                EnemyClearanceMode.SpawnStrict,
                EnemySpawnClearance.ZombieProbeRadiusMeters,
                EnemySpawnClearance.DefaultProbeHeightMeters,
                null,
                _overlapBuf,
                _rayBuf);
            Assert.That((rimKind & EnemyObstructionKind.ExcludedStructure) != 0, Is.True);

            Assert.That(EnemySpawnClearance.IsStandingOnExcludedStructure(onGround, null, _rayBuf), Is.False);
            Assert.That(
                EnemySpawnClearance.IsPositionObstructed(
                    onGround,
                    EnemyClearanceMode.SpawnStrict,
                    EnemySpawnClearance.ZombieProbeRadiusMeters,
                    EnemySpawnClearance.DefaultProbeHeightMeters,
                    null,
                    _overlapBuf,
                    _rayBuf),
                Is.False);

            // Synthetic NavMesh covering both ground and basin rim verifies BuildingEnemySpawnZone rejects basin rim.
            var buildSources = new List<NavMeshBuildSource>
            {
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    transform = ground.transform.localToWorldMatrix,
                    size = Vector3.one,
                    area = 0
                },
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(origin + new Vector3(0f, 1.18f, 0f), Quaternion.identity, new Vector3(4f, 0.16f, 4f)),
                    size = Vector3.one,
                    area = 0
                }
            };
            NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0);
            Bounds bounds = new Bounds(origin + Vector3.up * 2f, new Vector3(40f, 10f, 40f));
            NavMeshData navData = NavMeshBuilder.BuildNavMeshData(settings, buildSources, bounds, Vector3.zero, Quaternion.identity);
            Assert.That(navData, Is.Not.Null);
            _navInstances.Add(NavMesh.AddNavMeshData(navData));

            var zoneGo = new GameObject("TestBuildingSpawnZone_164");
            zoneGo.transform.position = origin;
            var zone = zoneGo.AddComponent<BuildingEnemySpawnZone>();
            _created.Add(zoneGo);

            bool acceptedRim = zone.TryValidateSpawnCandidate(onRim, onRim.y, onRim, requirePathToAnchor: false, out _);
            Assert.That(acceptedRim, Is.False, "BuildingEnemySpawnZone must reject candidates sitting on ClarifierBasin_*.");
        }

        [Test]
        public void RaiderOutpostFortifications_AttachCarvingNavMeshObstacle_Issue154()
        {
            MethodInfo attachMethod = typeof(RaiderOutpostRuntime).GetMethod(
                "AttachCarvingNavMeshObstacleIfFortification",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(attachMethod, Is.Not.Null, "Expected RaiderOutpostRuntime.AttachCarvingNavMeshObstacleIfFortification.");

            string[] carvedProps =
            {
                RaiderOutpostPlanner.PropJerseyBarrier,
                RaiderOutpostPlanner.PropSandbagCluster,
                RaiderOutpostPlanner.PropBurnBarrel
            };

            for (int i = 0; i < carvedProps.Length; i++)
            {
                GameObject propGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                propGo.name = $"Test_{carvedProps[i]}";
                _created.Add(propGo);

                attachMethod.Invoke(null, new object[] { propGo, carvedProps[i] });
                NavMeshObstacle obs = propGo.GetComponent<NavMeshObstacle>();
                Assert.That(obs, Is.Not.Null, $"{carvedProps[i]} must receive a NavMeshObstacle.");
                Assert.That(obs.carving, Is.True, $"{carvedProps[i]} NavMeshObstacle must carve.");
                Assert.That(obs.carveOnlyStationary, Is.True);
            }

            // Banner and tripwire must NOT carve NavMesh.
            GameObject bannerGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bannerGo.name = "Test_Banner";
            _created.Add(bannerGo);
            attachMethod.Invoke(null, new object[] { bannerGo, RaiderOutpostPlanner.PropBanner });
            Assert.That(bannerGo.GetComponent<NavMeshObstacle>(), Is.Null);
        }

        [UnityTest]
        public IEnumerator MultiFloorDestinationResolver_PreservesTargetFloorYAndFindsStairPath_Issue165()
        {
            Vector3 origin = new Vector3(1600f, 100f, 1600f);

            // Build a 2-floor structure: lower floor y = 0 (spanning X=[-7..+15]), upper floor y = 3.2 (X=[-5..+5]),
            // connected by a sloped stair ramp from (5, 3.2) down to (12, 0).
            var buildSources = new List<NavMeshBuildSource>
            {
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(origin + new Vector3(4f, -0.1f, 0f), Quaternion.identity, new Vector3(22f, 0.2f, 8f)),
                    size = Vector3.one,
                    area = 0
                },
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(origin + new Vector3(0f, 3.1f, 0f), Quaternion.identity, new Vector3(10f, 0.2f, 8f)),
                    size = Vector3.one,
                    area = 0
                },
                // Ramp from (5, 3.2) down to (12, 0) rotated around Z, extended slightly to overlap both floor slabs.
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(
                        origin + new Vector3(8.46f, 1.51f, 0f),
                        Quaternion.Euler(0f, 0f, -Mathf.Atan2(3.2f, 7.0f) * Mathf.Rad2Deg),
                        new Vector3(8.2f, 0.2f, 3.2f)),
                    size = Vector3.one,
                    area = 0
                }
            };

            NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0);
            Bounds bounds = new Bounds(origin + new Vector3(4f, 2f, 0f), new Vector3(32f, 12f, 20f));
            NavMeshData navData = NavMeshBuilder.BuildNavMeshData(settings, buildSources, bounds, Vector3.zero, Quaternion.identity);
            Assert.That(navData, Is.Not.Null);
            _navInstances.Add(NavMesh.AddNavMeshData(navData));

            var zombieGo = new GameObject("TestZombie_Floor165");
            zombieGo.SetActive(false);
            zombieGo.transform.position = origin + new Vector3(0f, 3.2f, 0f);
            var agent = zombieGo.AddComponent<NavMeshAgent>();
            agent.enabled = false;
            var zCtrl = zombieGo.AddComponent<ZombieEnemyController>();
            zombieGo.SetActive(true);
            _created.Add(zombieGo);

            yield return null;

            MethodInfo resolveMethod = typeof(ZombieEnemyController).GetMethod(
                "ResolveFloorAwareDestination",
                BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(resolveMethod, Is.Not.Null, "Expected ZombieEnemyController.ResolveFloorAwareDestination.");

            var downstairsTarget = new SimVector3(origin.x, origin.y, origin.z);
            var resolvedDown = (Vector3)resolveMethod.Invoke(zCtrl, new object[] { downstairsTarget });
            Assert.That(resolvedDown.y, Is.EqualTo(origin.y).Within(0.4f),
                "Downstairs noise destination must resolve on ground floor, NOT on zombie's upper floor.");

            var upstairsTarget = new SimVector3(origin.x, origin.y + 3.2f, origin.z);
            var resolvedUp = (Vector3)resolveMethod.Invoke(zCtrl, new object[] { upstairsTarget });
            Assert.That(resolvedUp.y, Is.EqualTo(origin.y + 3.2f).Within(0.4f),
                "Upstairs noise destination must resolve on upper floor.");

            // Verify NavMesh.CalculatePath finds a complete stair path from upper floor to downstairs noise.
            var stairPath = new NavMeshPath();
            bool pathOk = NavMesh.CalculatePath(origin + new Vector3(0f, 3.2f, 0f), resolvedDown, NavMesh.AllAreas, stairPath);
            Assert.That(pathOk, Is.True);
            Assert.That(stairPath.status, Is.EqualTo(NavMeshPathStatus.PathComplete),
                "Downstairs target must connect via complete NavMesh path over the stair ramp.");

            // Same floor-aware check on RaiderEnemyController.
            var raiderGo = new GameObject("TestRaider_Floor165");
            raiderGo.SetActive(false);
            raiderGo.transform.position = origin + new Vector3(0f, 3.2f, 0f);
            var raiderAgent = raiderGo.AddComponent<NavMeshAgent>();
            raiderAgent.enabled = false;
            var rCtrl = raiderGo.AddComponent<RaiderEnemyController>();
            raiderGo.SetActive(true);
            _created.Add(raiderGo);
            yield return null;

            MethodInfo raiderResolve = typeof(RaiderEnemyController).GetMethod(
                "ResolveFloorAwareDestination",
                BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(raiderResolve, Is.Not.Null, "Expected RaiderEnemyController.ResolveFloorAwareDestination.");
            var raiderResolvedDown = (Vector3)raiderResolve.Invoke(rCtrl, new object[] { downstairsTarget });
            Assert.That(raiderResolvedDown.y, Is.EqualTo(origin.y).Within(0.4f));
        }

        [UnityTest]
        public IEnumerator RaiderWatchdog_IgnoresSingleNonVehiclePropOverlap_RelocatesVehicleImmediately_Issue154()
        {
            Vector3 origin = new Vector3(1800f, 100f, 1800f);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Ground";
            ground.transform.position = origin + new Vector3(0f, -0.1f, 0f);
            ground.transform.localScale = new Vector3(24f, 0.2f, 24f);
            _created.Add(ground);

            var prop = GameObject.CreatePrimitive(PrimitiveType.Cube);
            prop.name = "OutpostProp_Prop_JerseyBarrier_Test";
            prop.transform.position = origin + new Vector3(0f, 0.50f, 0f);
            prop.transform.localScale = new Vector3(2.2f, 1.0f, 0.72f);
            _created.Add(prop);

            var raiderGo = new GameObject("TestRaider_Watchdog154");
            raiderGo.SetActive(false);
            raiderGo.transform.position = origin;
            var agent = raiderGo.AddComponent<NavMeshAgent>();
            agent.enabled = false;
            var raider = raiderGo.AddComponent<RaiderEnemyController>();
            raiderGo.SetActive(true);
            _created.Add(raiderGo);

            yield return null;
            Physics.SyncTransforms();

            MethodInfo watchdogMethod = typeof(RaiderEnemyController).GetMethod(
                "TryRelocateOutOfObstacle",
                BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                new[] { typeof(EnemyClearanceMode), typeof(bool) },
                null);
            Assert.That(watchdogMethod, Is.Not.Null);

            // First watchdog tick on a non-vehicle prop must NOT teleport the Raider backward.
            bool firstWatchdogMoved = (bool)watchdogMethod.Invoke(raider, new object[] { EnemyClearanceMode.EmbeddedOnly, true });
            Assert.That(firstWatchdogMoved, Is.False);
            Assert.That(raider.ObstacleRelocationCount, Is.EqualTo(0));

            // Vehicle collider must still trigger immediate Issue #109 relocation.
            prop.name = "CurbParkedCar_RTW_Watchdog154";
            Physics.SyncTransforms();
            bool vehicleWatchdogMoved = (bool)watchdogMethod.Invoke(raider, new object[] { EnemyClearanceMode.EmbeddedOnly, true });
            Assert.That(vehicleWatchdogMoved, Is.True);
            Assert.That(raider.ObstacleRelocationCount, Is.EqualTo(1));
        }
    }
}
