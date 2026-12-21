using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Issue #61 PlayMode regressions:
    /// - Random outdoor crates stay disabled even when legacy crate anchors are present.
    /// - Loose world items randomize item types AND positions across seeds.
    /// - Real Physics clearance + grounding rejects spots inside solid obstacles or under roofs.
    /// </summary>
    [TestFixture]
    public sealed class WorldLooseLootRandomizationPlayModeTests
    {
        private readonly List<GameObject> _createdObjects = new List<GameObject>();
        private Scene _isolatedScene;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            var previousScenes = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene s = SceneManager.GetSceneAt(i);
                if (s.IsValid() && s.isLoaded)
                {
                    previousScenes.Add(s);
                }
            }

            _isolatedScene = SceneManager.CreateScene($"WorldLooseLootTest_{System.Guid.NewGuid():N}");
            SceneManager.SetActiveScene(_isolatedScene);

            for (int i = 0; i < previousScenes.Count; i++)
            {
                AsyncOperation op = SceneManager.UnloadSceneAsync(previousScenes[i]);
                while (op != null && !op.isDone)
                {
                    yield return null;
                }
            }

            Physics.SyncTransforms();
            yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    Object.DestroyImmediate(_createdObjects[i]);
                }
            }

            _createdObjects.Clear();
        }

        private GameObject Track(GameObject go)
        {
            _createdObjects.Add(go);
            return go;
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            FieldInfo fi = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(fi, Is.Not.Null, $"Missing private field '{fieldName}' on {target.GetType().Name}.");
            fi.SetValue(target, value);
        }

        [UnityTest]
        public IEnumerator TryValidateLooseItemSpot_RejectsObstaclesAndRoofs_AcceptsOpenGroundAndClearCounter()
        {
            const float BaseY = 0f;

            // Wide flat ground collider named "Ground" (recognized by IsValidOutdoorGroundCollider)
            GameObject ground = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            ground.name = "Ground";
            ground.transform.position = new Vector3(100f, BaseY - 0.5f, 100f);
            ground.transform.localScale = new Vector3(200f, 1f, 200f);

            // Solid outdoor blocker right at (60, BaseY + 0.75, 60)
            GameObject blocker = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            blocker.name = "SolidProp_Blocker";
            blocker.transform.position = new Vector3(60f, BaseY + 0.75f, 60f);
            blocker.transform.localScale = new Vector3(3f, 1.5f, 3f);

            // Roof overhanging at (80, BaseY + 4, 80) -> sky-downward check must reject outdoor spawns underneath!
            GameObject roof = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            roof.name = "BuildingRoof_Cover";
            roof.transform.position = new Vector3(80f, BaseY + 4f, 80f);
            roof.transform.localScale = new Vector3(6f, 0.4f, 6f);

            // Indoor floor & counter
            GameObject floor = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            floor.name = "Floor_0_TestRoom";
            floor.transform.position = new Vector3(120f, BaseY + 0.05f, 120f);
            floor.transform.localScale = new Vector3(8f, 0.1f, 8f);

            GameObject counter = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            counter.name = "Counter_Test";
            counter.transform.position = new Vector3(120f, BaseY + 0.55f, 120f);
            counter.transform.localScale = new Vector3(2f, 0.9f, 0.8f);

            GameObject runtimeGo = Track(new GameObject("TestLargeMapWorldRuntime"));
            LargeMapWorldRuntime runtime = runtimeGo.AddComponent<LargeMapWorldRuntime>();
            SetPrivateField(runtime, "_worldSizeMeters", 200f);
            Physics.SyncTransforms();

            Assert.That(runtime.SpawnOutdoorCrates, Is.False);
            Assert.That(runtime.TryValidateLooseItemSpot(new Vector3(45f, BaseY, 45f), LooseItemZoneKind.OutdoorRoadside, 0.36f, out float openGroundY), Is.True);
            Assert.That(openGroundY, Is.EqualTo(BaseY).Within(0.05f));

            Assert.That(runtime.TryValidateLooseItemSpot(new Vector3(60f, BaseY, 60f), LooseItemZoneKind.OutdoorRoadside, 0.36f, out _), Is.False,
                "Spot inside solid blocker must be rejected.");
            Assert.That(runtime.TryValidateLooseItemSpot(new Vector3(80f, BaseY, 80f), LooseItemZoneKind.OutdoorPark, 0.36f, out _), Is.False,
                "Outdoor spot beneath a roof collider must be rejected.");
            Assert.That(runtime.TryValidateLooseItemSpot(new Vector3(120f, BaseY + 0.1f, 122f), LooseItemZoneKind.HouseFloor, 0.24f, out float floorY), Is.True,
                "Clear indoor floor spot must be accepted.");
            Assert.That(floorY, Is.EqualTo(BaseY + 0.1f).Within(0.05f));
            Assert.That(runtime.TryValidateLooseItemSpot(new Vector3(120f, BaseY + 1.0f, 120f), LooseItemZoneKind.HouseCounter, 0.16f, out float counterY), Is.True,
                "Clear counter surface must be accepted.");
            Assert.That(counterY, Is.EqualTo(BaseY + 1.0f).Within(0.05f));

            // Place prop on top of counter -> counter spot must now be rejected
            GameObject counterProp = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            counterProp.name = "Register_Blocker";
            counterProp.transform.position = new Vector3(120f, BaseY + 1.25f, 120f);
            counterProp.transform.localScale = new Vector3(0.5f, 0.5f, 0.5f);
            Physics.SyncTransforms();

            Assert.That(runtime.TryValidateLooseItemSpot(new Vector3(120f, BaseY + 1.0f, 120f), LooseItemZoneKind.HouseCounter, 0.16f, out _), Is.False,
                "Counter spot occupied by solid prop must be rejected.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator SpawnSeededWorldLoot_SpawnsZeroOutdoorCrates_RandomizesLooseItems_AndAvoidsObstacles()
        {
            const float BaseY = 0f;

            GameObject ground = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            ground.name = "Ground";
            ground.transform.position = new Vector3(150f, BaseY - 0.5f, 150f);
            ground.transform.localScale = new Vector3(300f, 1f, 300f);

            // Solid obstacle overlapping one of the loose anchors
            GameObject wall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            wall.name = "SolidWall_Obstacle";
            wall.transform.position = new Vector3(70f, BaseY + 1.5f, 70f);
            wall.transform.localScale = new Vector3(6f, 3f, 6f);

            GameObject runtimeGo = Track(new GameObject("TestLargeMapWorldRuntime"));
            LargeMapWorldRuntime runtime = runtimeGo.AddComponent<LargeMapWorldRuntime>();
            RaidGameCoordinator coord = runtimeGo.AddComponent<RaidGameCoordinator>();
            SetPrivateField(runtime, "_worldSizeMeters", 300f);

            var legacyCrates = new List<OutdoorLootCrateAnchor>
            {
                new OutdoorLootCrateAnchor { AnchorId = 1, Label = "Legacy", Archetype = 0, Position = new Vector3(90f, BaseY, 90f), YawDegrees = 0f, SectorRiskTier = 1 },
                new OutdoorLootCrateAnchor { AnchorId = 2, Label = "Secret", Archetype = 4, Position = new Vector3(260f, BaseY, 260f), YawDegrees = 0f, SectorRiskTier = 1 },
            };
            var looseAnchors = new List<LooseWorldItemAnchor>();
            for (int i = 0; i < 42; i++)
            {
                float x = 35f + (i % 7) * 35f;
                float z = 35f + (i / 7) * 35f;
                looseAnchors.Add(new LooseWorldItemAnchor
                {
                    AnchorId = 2000 + i,
                    ZoneKind = 2 + (i % 5),
                    Position = new Vector3(x, BaseY, z),
                    YawDegrees = 0f,
                    BuildingId = string.Empty,
                    SectorRiskTier = 1
                });
            }

            SetPrivateField(runtime, "_outdoorCrateAnchors", legacyCrates);
            SetPrivateField(runtime, "_looseItemAnchors", looseAnchors);
            Physics.SyncTransforms();

            int countA = runtime.SpawnSeededWorldLoot(coord, 11111);
            yield return null;
            Assert.That(countA, Is.GreaterThan(0));
            Bounds wallBounds = wall.GetComponent<Collider>().bounds;
            wallBounds.Expand(0.3f);

            var snapshotA = new Dictionary<int, (string itemId, Vector3 pos)>();
            Transform lootRoot = runtimeGo.transform.Find("DynamicWorldLoot");
            Assert.That(lootRoot, Is.Not.Null);
            for (int i = 0; i < lootRoot.childCount; i++)
            {
                Transform child = lootRoot.GetChild(i);
                Assert.That(child.name.StartsWith("SeededCrate_"), Is.False, $"No outdoor crate should spawn (found {child.name}).");
                LootContainerInteractable lci = child.GetComponent<LootContainerInteractable>();
                Assert.That(lci, Is.Not.Null);
                Assert.That(wallBounds.Contains(child.position), Is.False, $"Loose item '{child.name}' spawned inside wall obstacle!");
                Assert.That(child.position.y, Is.EqualTo(BaseY).Within(0.08f), $"Loose item '{child.name}' not grounded on Ground plane!");
                snapshotA[lci.WorldLootSlotId] = (lci.ItemId, child.position);
            }

            int countB = runtime.SpawnSeededWorldLoot(coord, 22222);
            yield return null;
            Assert.That(countB, Is.GreaterThan(0));
            var positionsA = new HashSet<string>();
            var itemsA = new HashSet<string>();
            foreach (var kv in snapshotA)
            {
                positionsA.Add($"{kv.Value.pos.x:F2},{kv.Value.pos.z:F2}");
                itemsA.Add(kv.Value.itemId);
            }

            int newPositions = 0;
            bool anyItemDiff = false;
            for (int i = 0; i < lootRoot.childCount; i++)
            {
                Transform child = lootRoot.GetChild(i);
                Assert.That(child.name.StartsWith("SeededCrate_"), Is.False,
                    $"Unexpected outdoor crate '{child.name}' spawned on second seed.");

                LootContainerInteractable lci = child.GetComponent<LootContainerInteractable>();
                Assert.That(lci, Is.Not.Null);
                Assert.That(wallBounds.Contains(child.position), Is.False, $"Loose item '{child.name}' spawned inside wall obstacle!");
                Assert.That(child.position.y, Is.EqualTo(0f).Within(0.08f), $"Loose item '{child.name}' not grounded on Ground plane!");

                string key = $"{child.position.x:F2},{child.position.z:F2}";
                if (!positionsA.Contains(key)) newPositions++;
                if (!itemsA.Contains(lci.ItemId)) anyItemDiff = true;
            }

            Assert.That(newPositions, Is.GreaterThan(0), "Expected new random loose item positions on a different seed.");
            Assert.That(anyItemDiff || newPositions >= 5, Is.True, "Expected loose item variety and position randomization across seeds.");
        }
    }
}
