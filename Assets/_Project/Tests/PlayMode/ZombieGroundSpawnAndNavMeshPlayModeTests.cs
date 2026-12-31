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
    /// Issue #233 regressions:
    /// - Ensures DormantSleeper (DormantResting) and legacy Crawler zombies never sink VisualRoot below the floor.
    /// - Ensures thin PavedZone/Terraces slabs (8-15cm) lift zombies immediately on Frame 1 spawn and streaming reactivation.
    /// - Ensures TryBindNavAgentToNavMesh resets stale baseOffset and emits 0 "Failed to create agent" warnings.
    /// </summary>
    [TestFixture]
    public sealed class ZombieGroundSpawnAndNavMeshPlayModeTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();
        private Scene _isolatedScene;
        private int _sceneCounter;

        [UnitySetUp]
        public IEnumerator SetUpIsolatedScene()
        {
            _sceneCounter++;
            _isolatedScene = SceneManager.CreateScene($"ZombieGroundSpawn_Isolated_{_sceneCounter}");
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
                    UnityEngine.Object.DestroyImmediate(_created[i]);
                }
            }

            _created.Clear();
        }

        [Test]
        public void TerracesPavers_RecognizedAsValidOutdoorGround_Issue233()
        {
            var terrace = GameObject.CreatePrimitive(PrimitiveType.Cube);
            terrace.name = "Terraces_Pavers_3D";
            _created.Add(terrace);

            Collider col = terrace.GetComponent<Collider>();
            Assert.That(EnemySpawnClearance.IsGroundLikeName(terrace.name), Is.True);
            Assert.That(LargeMapWorldRuntime.IsValidOutdoorGroundCollider(col), Is.True);
        }

        [UnityTest]
        public IEnumerator DormantSleeper_NeverSinksVisualRootBelowFloor_Issue233()
        {
            ZombieEnemyController zombie = CreateTestZombie("TestZombie_Dormant233", new Vector3(0f, 5.0f, 0f), out Transform visualRoot);
            yield return null;

            zombie.ConfigureArchetypeAndVariation(EnemyArchetype.Walker, 42, ZombieSpawnContext.ResidentialHouse, overrideVariantIndex: 0);
            zombie.State.ConfigureAmbientTrait(ZombieAmbientTrait.DormantSleeper);
            Assert.That(zombie.ActiveSpecialPhase, Is.EqualTo(EnemySpecialPhase.DormantResting));

            MethodInfo applyPosture = typeof(ZombieEnemyController).GetMethod(
                "ApplyGroundedSpecialPostureVisual",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo updateProcedural = typeof(ZombieEnemyController).GetMethod(
                "UpdateProceduralLocomotionMotion",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(applyPosture, Is.Not.Null);
            Assert.That(updateProcedural, Is.Not.Null);

            applyPosture.Invoke(zombie, new object[] { EnemySpecialPhase.DormantResting, 1.25f });
            Assert.That(visualRoot.localPosition.y, Is.GreaterThanOrEqualTo(-0.001f),
                "DormantSleeper must never sink VisualRoot below the floor surface.");

            updateProcedural.Invoke(zombie, new object[] { 0.016f });
            Assert.That(visualRoot.localPosition.y, Is.GreaterThanOrEqualTo(-0.001f),
                "Procedural idle for DormantSleeper must never sink VisualRoot below the floor surface.");
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(0f, visualRoot.localEulerAngles.x)), Is.LessThan(1.0f),
                "DormantSleeper root pivot must not pitch +18deg forward into the floor.");
        }

        [UnityTest]
        public IEnumerator CrawlerWithoutDedicatedClip_ClampsVisualDropToMatchKneeBend_Issue233()
        {
            ZombieEnemyController zombie = CreateTestZombie("TestZombie_Crawler233", new Vector3(0f, 5.0f, 0f), out Transform visualRoot);
            yield return null;

            zombie.ConfigureArchetypeAndVariation(EnemyArchetype.Crawler, 77, ZombieSpawnContext.OutdoorStreet, overrideVariantIndex: 0);
            Assert.That(visualRoot.localPosition.y, Is.GreaterThanOrEqualTo(-0.031f),
                "Crawler profile apply must not bury boots (-0.08m) beneath the ground.");

            MethodInfo applyPosture = typeof(ZombieEnemyController).GetMethod(
                "ApplyGroundedSpecialPostureVisual",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(applyPosture, Is.Not.Null);

            applyPosture.Invoke(zombie, new object[] { EnemySpecialPhase.CrawlerAmbushCrouch, 2.0f });
            Assert.That(visualRoot.localPosition.y, Is.GreaterThanOrEqualTo(-0.031f),
                "Legacy Crawler crouch posture must clamp drop to ~0.03m instead of -0.16m.");
        }

        [UnityTest]
        public IEnumerator ThinPavedZoneSlab_LiftsZombieOnImmediateSpawnAndStreamingReactivate_ZeroWarnings_Issue233()
        {
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = "PavedZone_Plaza_3D";
            slab.transform.position = new Vector3(0f, 5.05f, 0f);
            slab.transform.localScale = new Vector3(16f, 0.10f, 16f); // top Y = 5.10f (0.10m above spawn, inside old 0.16m dead zone)
            _created.Add(slab);

            var zoneGo = new GameObject("TempBuildingZone_233");
            _created.Add(zoneGo);
            BuildingEnemySpawnZone zone = zoneGo.AddComponent<BuildingEnemySpawnZone>();

            var dynContainer = new GameObject("DynamicEnemies");
            dynContainer.transform.SetParent(zoneGo.transform, false);
            _created.Add(dynContainer);

            ZombieEnemyController zombie = CreateTestZombie("TestZombie_ThinSlab233", new Vector3(0f, 5.00f, 0f), out _);
            zombie.transform.SetParent(dynContainer.transform, true);

            FieldInfo spawnedField = typeof(BuildingEnemySpawnZone).GetField("_spawned", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo hasSpawnedField = typeof(BuildingEnemySpawnZone).GetField("_hasSpawnedOnce", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(spawnedField, Is.Not.Null);
            Assert.That(hasSpawnedField, Is.Not.Null);
            ((List<ZombieEnemyController>)spawnedField.GetValue(zone)).Add(zombie);
            hasSpawnedField.SetValue(zone, true);

            Physics.SyncTransforms();
            yield return null;

            int navWarnings = 0;
            void OnLog(string msg, string _, LogType type)
            {
                if ((type == LogType.Warning || type == LogType.Error) &&
                    !string.IsNullOrEmpty(msg) &&
                    msg.IndexOf("Failed to create agent", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    navWarnings++;
                }
            }

            Application.logMessageReceived += OnLog;
            try
            {
                zombie.ApplyImmediateSpawnGrounding();
                Physics.SyncTransforms();

                Assert.That(zombie.transform.position.y, Is.EqualTo(5.10f).Within(0.03f),
                    "Immediate Frame-1 grounding must lift zombie onto a 10cm PavedZone slab.");
                Assert.That(zombie.SurfaceLiftCorrectionCount, Is.GreaterThanOrEqualTo(1));

                // Simulate streaming deactivate -> drop below slab -> streaming reactivate.
                zone.SetStreamingActive(false);
                Assert.That(zombie.NavAgent.enabled, Is.False);
                zombie.transform.position = new Vector3(0f, 5.00f, 0f);
                Physics.SyncTransforms();

                zone.SetStreamingActive(true);
                Physics.SyncTransforms();

                Assert.That(zombie.transform.position.y, Is.EqualTo(5.10f).Within(0.03f),
                    "Streaming reactivation must re-ground living zombies immediately onto the slab.");
                Assert.That(navWarnings, Is.EqualTo(0),
                    "Immediate grounding and streaming reactivation must emit 0 'Failed to create agent' warnings.");
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
            }
        }

        [Test]
        public void TryBindNavAgentToNavMesh_ResetsStaleBaseOffset_WhenInvalidNavMesh_Issue233()
        {
            var go = new GameObject("TestZombie_BaseOffset233");
            go.SetActive(false);
            var agent = go.AddComponent<NavMeshAgent>();
            agent.baseOffset = 0.65f;
            agent.enabled = false;
            go.SetActive(true);
            _created.Add(go);

            int navWarnings = 0;
            void OnLog(string msg, string _, LogType type)
            {
                if ((type == LogType.Warning || type == LogType.Error) &&
                    !string.IsNullOrEmpty(msg) &&
                    msg.IndexOf("Failed to create agent", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    navWarnings++;
                }
            }

            Application.logMessageReceived += OnLog;
            try
            {
                var rayBuf = new RaycastHit[8];
                bool bound = EnemySpawnClearance.TryBindNavAgentToNavMesh(
                    agent,
                    new Vector3(0f, 10f, 0f),
                    4.0f,
                    1.8f,
                    go.transform,
                    rayBuf,
                    checkExcludedStructure: false,
                    out _);

                Assert.That(bound, Is.False);
                Assert.That(agent.enabled, Is.False);
                Assert.That(agent.baseOffset, Is.EqualTo(0f).Within(0.0001f));
                Assert.That(navWarnings, Is.EqualTo(0));
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
            }
        }

        private ZombieEnemyController CreateTestZombie(string name, Vector3 worldPos, out Transform visualRoot)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.position = worldPos;

            var capsule = go.AddComponent<CapsuleCollider>();
            capsule.radius = 0.30f;
            capsule.height = 1.36f;
            capsule.center = new Vector3(0f, 0.68f, 0f);

            var agent = go.AddComponent<NavMeshAgent>();
            agent.enabled = false;

            var vis = new GameObject("VisualRoot");
            vis.transform.SetParent(go.transform, false);
            vis.transform.localPosition = Vector3.zero;
            vis.transform.localRotation = Quaternion.identity;
            vis.transform.localScale = Vector3.one;
            visualRoot = vis.transform;

            var ctrl = go.AddComponent<ZombieEnemyController>();
            FieldInfo visField = typeof(ZombieEnemyController).GetField("_visualRoot", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(visField, Is.Not.Null);
            visField.SetValue(ctrl, vis.transform);

            go.SetActive(true);
            _created.Add(go);
            return ctrl;
        }
    }
}
