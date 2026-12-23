using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    public sealed class RaiderOutpostAndSpawnPlayModeTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();
        private Scene _isolatedScene;
        private int _sceneCounter;

        [UnitySetUp]
        public IEnumerator SetUpIsolatedScene()
        {
            _sceneCounter++;
            _isolatedScene = SceneManager.CreateScene($"RaiderOutpostAndSpawn_Isolated_{_sceneCounter}");
            SceneManager.SetActiveScene(_isolatedScene);

            var toUnload = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene s = SceneManager.GetSceneAt(i);
                if (s.IsValid() && s.isLoaded && s != _isolatedScene &&
                    (string.IsNullOrEmpty(s.name) || !s.name.StartsWith("InitTestScene")))
                {
                    toUnload.Add(s);
                }
            }

            for (int i = 0; i < toUnload.Count; i++)
            {
                AsyncOperation op = SceneManager.UnloadSceneAsync(toUnload[i]);
                if (op != null)
                {
                    yield return op;
                }
            }

            NavMesh.RemoveAllNavMeshData();
            Physics.SyncTransforms();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    Object.DestroyImmediate(_created[i]);
                }
            }

            _created.Clear();
        }

        [Test]
        public void EnemySpawnClearance_RecognizesPavedZoneAndLiftsSunkenPoint_Issue129()
        {
            Assert.That(EnemySpawnClearance.IsGroundLikeName("PavedZone_01_3D"), Is.True);
            Assert.That(EnemySpawnClearance.IsGroundLikeName("PavedZone_Access_Concrete_3D"), Is.True);

            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = "PavedZone_Test_3D";
            slab.transform.position = new Vector3(477.56f, 12.10f, 251.59f);
            slab.transform.localScale = new Vector3(20f, 0.12f, 20f); // top Y = 12.16f
            _created.Add(slab);

            var ceiling = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ceiling.name = "Floor_OG1";
            ceiling.transform.position = new Vector3(477.56f, 15.0f, 251.59f);
            ceiling.transform.localScale = new Vector3(20f, 0.2f, 20f); // well above 1.15m maxSink
            _created.Add(ceiling);

            Physics.SyncTransforms();

            var rayBuf = new RaycastHit[16];
            Vector3 sunken = new Vector3(477.56f, 11.61f, 251.59f); // 0.55m below concrete top
            bool shouldLift = EnemySpawnClearance.TryFindSunkenSurfaceCorrection(sunken, null, rayBuf, out float liftedY);
            Assert.That(shouldLift, Is.True);
            Assert.That(liftedY, Is.EqualTo(12.16f).Within(0.03f));

            Vector3 grounded = new Vector3(477.56f, 12.16f, 251.59f);
            Assert.That(EnemySpawnClearance.TryFindSunkenSurfaceCorrection(grounded, null, rayBuf, out _), Is.False);
        }

        [UnityTest]
        public IEnumerator ZombieSunkenUnderPavedZone_LiftsAboveSlabAndIsShootableWithoutNavMeshWarnings_Issue129()
        {
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = "PavedZone_Concrete_3D";
            slab.transform.position = new Vector3(0f, 12.10f, 0f);
            slab.transform.localScale = new Vector3(20f, 0.12f, 20f); // top Y = 12.16f
            _created.Add(slab);

            var zombieGo = new GameObject("TestZombie_Sunken129");
            zombieGo.SetActive(false);
            zombieGo.transform.position = new Vector3(0f, 11.56f, 0f); // 0.60m sunk
            var capsule = zombieGo.AddComponent<CapsuleCollider>();
            capsule.radius = 0.30f;
            capsule.height = 1.36f;
            capsule.center = new Vector3(0f, 0.68f, 0f);
            var agent = zombieGo.AddComponent<NavMeshAgent>();
            agent.enabled = false;
            var zCtrl = zombieGo.AddComponent<ZombieEnemyController>();
            zombieGo.SetActive(true);
            _created.Add(zombieGo);

            Physics.SyncTransforms();
            yield return null;

            // ResetForNewRaid must not emit invalid-NavMesh agent creation warnings when no NavMesh is baked.
            LogAssert.NoUnexpectedReceived();
            zCtrl.ResetForNewRaid();
            Physics.SyncTransforms();

            Assert.That(zCtrl.transform.position.y, Is.EqualTo(12.16f).Within(0.05f));
            Assert.That(zCtrl.SurfaceLiftCorrectionCount, Is.GreaterThanOrEqualTo(1));

            // Confirm an eye-height chest shot cleanly hits the zombie above the concrete slab.
            Vector3 shotOrigin = new Vector3(0f, 13.0f, -5f);
            Vector3 shotTarget = new Vector3(0f, 12.85f, 0f);
            bool hit = Physics.Raycast(shotOrigin, (shotTarget - shotOrigin).normalized, out RaycastHit hitInfo, 10f);
            Assert.That(hit, Is.True);
            Assert.That(hitInfo.collider.GetComponentInParent<ZombieEnemyController>(), Is.SameAs(zCtrl));
        }

        [Test]
        public void RaiderOutpostChest_FormatSummary_And_NoRoamingSquads_Issues121And124()
        {
            var outpostGo = new GameObject("TestRaiderOutpostRuntime");
            var outpost = outpostGo.AddComponent<RaiderOutpostRuntime>();
            _created.Add(outpostGo);

            var cfg = LivingWorldConfig.FromData(new LivingWorldConfigData
            {
                enabled = true,
                raiderOutpostEnabled = true,
                raiderRoamingSquadCountMin = 2,
                raiderRoamingSquadCountMax = 2
            });
            Assert.That(cfg.RaiderRoamingSquadCountMin, Is.EqualTo(0));
            Assert.That(cfg.RaiderRoamingSquadCountMax, Is.EqualTo(0));

            outpost.MaterializeHostOutpostAndRoamingSquads(
                coordinator: null,
                sectorId: "sector_01_lindenstrasse",
                raidSeed: 12345,
                isNight: false,
                worldSizeMeters: 600f,
                playerSpawns: new List<LargeMapSpawnPoint>(),
                livingWorldConfig: cfg);

            Assert.That(outpost.RoamingSquadRaiders.Count, Is.EqualTo(0));

            ItemsAndLoadoutsConfig items = ItemsAndLoadoutsConfig.Default();
            var chestGo = new GameObject("TestOutpostChest");
            var chest = chestGo.AddComponent<RaiderOutpostChestInteractable>();
            chest.Configure("house_01", sectorRiskTier: 2, isNightRaid: false, raidSeed: 77);
            _created.Add(chestGo);

            var coordGo = new GameObject("TestCoord");
            var coord = coordGo.AddComponent<RaidGameCoordinator>();
            _created.Add(coordGo);

            Assert.That(coord.Session != null && coord.Session.TryStartRaid(items.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(coord.Session.TryAddRaidLoot(RaiderLootPlanner.OutpostKeyItemId, 1, preferSecureContainer: false), Is.True);

            bool opened = chest.TryOpenOnHost(coord, out string feedback);
            Assert.That(opened, Is.True);
            Assert.That(feedback, Does.Contain("Außenposten-Truhe geöffnet!"));
            Assert.That(feedback, Does.Not.Contain("High-Tier-Beute erhalten"));
            Assert.That(chest.LastOpenedLootSummary, Is.EqualTo(feedback));

            List<OutpostLootStackSpec> expected = RaiderOutpostChestLootPlanner.RollChestLoot(2, isNight: false, raidSeed: 77);
            for (int i = 0; i < expected.Count; i++)
            {
                string displayName = items.GetDisplayName(expected[i].ItemId);
                Assert.That(feedback, Does.Contain($"{displayName} x{expected[i].Quantity}"));
            }
        }

        [Test]
        public void RaiderOutpostChestPlacement_AvoidsDoorwaysAndOpenDoorSwingArc_Issue122()
        {
            var building = new GameObject("res_test_bunker_122");
            building.transform.position = Vector3.zero;
            _created.Add(building);

            // 6m x 6m ground floor (3x3 tiles of 2x2m)
            for (int gx = -1; gx <= 1; gx++)
            {
                for (int gz = -1; gz <= 1; gz++)
                {
                    var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    floor.name = $"Floor_{gx}_{gz}";
                    floor.transform.SetParent(building.transform, false);
                    floor.transform.localPosition = new Vector3(gx * 2f, -0.05f, gz * 2f);
                    floor.transform.localScale = new Vector3(2f, 0.10f, 2f);
                }
            }

            // Perimeter walls
            for (int g = -1; g <= 1; g++)
            {
                CreateTestWall(building.transform, $"ExtWall_N_{g}", new Vector3(g * 2f, 1.3f, 3f), new Vector3(2f, 2.6f, 0.16f));
                CreateTestWall(building.transform, $"ExtWall_S_{g}", new Vector3(g * 2f, 1.3f, -3f), new Vector3(2f, 2.6f, 0.16f));
                CreateTestWall(building.transform, $"ExtWall_E_{g}", new Vector3(3f, 1.3f, g * 2f), new Vector3(0.16f, 2.6f, 2f));
                CreateTestWall(building.transform, $"ExtWall_W_{g}", new Vector3(-3f, 1.3f, g * 2f), new Vector3(0.16f, 2.6f, 2f));
            }

            // Interior door right at building center (exact failure mode from Issue #122!)
            var door = GameObject.CreatePrimitive(PrimitiveType.Cube);
            door.name = "DoorLeaf_F0_0_0_N_In";
            door.transform.SetParent(building.transform, false);
            door.transform.localPosition = new Vector3(0f, 1.0f, 0f);
            door.transform.localScale = new Vector3(0.95f, 2.0f, 0.08f);

            var outpostGo = new GameObject("TestOutpost_122");
            var outpost = outpostGo.AddComponent<RaiderOutpostRuntime>();
            _created.Add(outpostGo);

            Physics.SyncTransforms();

            bool picked = outpost.TryPickInteriorChestSpot(building.transform, Vector3.zero, out Vector3 chestPos, out Quaternion chestRot);
            Assert.That(picked, Is.True);
            Assert.That(
                RaiderOutpostRuntime.IsInteriorChestSpotClearOfDoorways(
                    chestPos,
                    chestRot,
                    building.transform,
                    RaiderOutpostRuntime.OutpostChestMinDoorwayClearanceMeters,
                    RaiderOutpostRuntime.OutpostChestMinStairClearanceMeters),
                Is.True,
                $"Chest at {chestPos} must stay >= 1.25m clear of DoorLeaf_F0_0_0_N_In!");
        }

        private static void CreateTestWall(Transform parent, string name, Vector3 localPos, Vector3 localScale)
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = name;
            wall.transform.SetParent(parent, false);
            wall.transform.localPosition = localPos;
            wall.transform.localScale = localScale;
        }
    }
}
