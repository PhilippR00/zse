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
    /// Issue #211 regressions:
    /// - Verifies chasing, investigating, nearby, and player-visible outdoor roamers are never despawned
    ///   under active-cap pressure or loud-exfil surge waves on Map03_Klaerwerk.
    /// - Verifies BuildingEnemySpawnZone refuses streaming deactivation while any living zombie is protected.
    /// - Verifies PrepareForStreamingDeactivate and TryBindNavAgentToNavMesh emit 0 "Failed to create agent" warnings.
    /// </summary>
    [TestFixture]
    public sealed class ZombieDespawnProtectionPlayModeTests
    {
        private const string Map03ScenePath = "Assets/_Project/Scenes/Map03_Klaerwerk.unity";
        private const string Map03SceneName = "Map03_Klaerwerk";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        private static IEnumerator LoadMap03()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map03ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene(Map03SceneName, LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator Map03_ProtectedOutdoorRoamers_DoNotDespawnUnderCapPressureOrSurge_Issue211()
        {
            yield return LoadMap03();

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController player = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            LargeMapWorldRuntime largeMap = UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(player, Is.Not.Null);
            Assert.That(largeMap, Is.Not.Null);

            GameObject walkerPrefab = largeMap.ResolvePrefabForArchetype(EnemyArchetype.Walker, 0);
            Assert.That(walkerPrefab, Is.Not.Null, "Expected Walker prefab to be resolvable on Map03_Klaerwerk.");

            FieldInfo roamersField = typeof(LargeMapWorldRuntime).GetField(
                "_activeOutdoorRoamers",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo fillPosMethod = typeof(LargeMapWorldRuntime).GetMethod(
                "FillPlayerPosBuffer",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo recycleMethod = typeof(LargeMapWorldRuntime).GetMethod(
                "RecycleFarthestCalmOutdoorRoamers",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(roamersField, Is.Not.Null);
            Assert.That(fillPosMethod, Is.Not.Null);
            Assert.That(recycleMethod, Is.Not.Null);

            var activeOutdoorRoamers = roamersField.GetValue(largeMap) as List<ZombieEnemyController>;
            Assert.That(activeOutdoorRoamers, Is.Not.Null);

            Transform staging = null;
            GameObject alertedGo = null;
            GameObject visibleCalmGo = null;
            GameObject tempZoneGo = null;
            ZombieEnemyController alertedZombie = null;
            ZombieEnemyController visibleCalmZombie = null;
            int invalidNavWarnings = 0;

            void OnLog(string msg, string _, LogType type)
            {
                if ((type == LogType.Warning || type == LogType.Error) &&
                    !string.IsNullOrEmpty(msg) &&
                    msg.IndexOf("Failed to create agent", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    invalidNavWarnings++;
                }
            }

            Application.logMessageReceived += OnLog;
            try
            {
                Vector3 playerPos = player.transform.position;
                Vector3 fwd = player.transform.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
                fwd.Normalize();

                Vector3 alertedPos = playerPos + fwd * 18f;
                if (NavMesh.SamplePosition(alertedPos, out NavMeshHit hitA, 15f, NavMesh.AllAreas))
                {
                    alertedPos = hitA.position;
                }

                Vector3 visiblePos = playerPos + fwd * 30f;
                if (NavMesh.SamplePosition(visiblePos, out NavMeshHit hitB, 15f, NavMesh.AllAreas))
                {
                    visiblePos = hitB.position;
                }

                alertedGo = EnemySpawnClearance.InstantiateWithDisabledNavAgent(
                    walkerPrefab, alertedPos, Quaternion.identity, null, ref staging, largeMap.transform);
                visibleCalmGo = EnemySpawnClearance.InstantiateWithDisabledNavAgent(
                    walkerPrefab, visiblePos, Quaternion.identity, null, ref staging, largeMap.transform);
                alertedGo.SetActive(true);
                visibleCalmGo.SetActive(true);

                alertedZombie = alertedGo.GetComponent<ZombieEnemyController>();
                visibleCalmZombie = visibleCalmGo.GetComponent<ZombieEnemyController>();
                Assert.That(alertedZombie, Is.Not.Null);
                Assert.That(visibleCalmZombie, Is.Not.Null);

                alertedZombie.ConfigureDynamicEnemyId(99101);
                visibleCalmZombie.ConfigureDynamicEnemyId(99102);
                alertedZombie.ResetForNewRaid();
                visibleCalmZombie.ResetForNewRaid();
                coordinator.RegisterDynamicZombie(alertedZombie);
                coordinator.RegisterDynamicZombie(visibleCalmZombie);
                activeOutdoorRoamers.Add(alertedZombie);
                activeOutdoorRoamers.Add(visibleCalmZombie);

                // Put Zombie A into active chase/alert state via non-lethal damage.
                bool killed = alertedZombie.ApplyHostDamage(1, alertedPos + Vector3.up, playerPos);
                Assert.That(killed, Is.False);
                Assert.That(alertedZombie.IsAlertedOrEngaged, Is.True);

                // Refresh squad position + forward buffers and attempt aggressive emergency recycling (like horde/exfil pressure).
                fillPosMethod.Invoke(largeMap, new object[] { playerPos, null, coordinator });
                recycleMethod.Invoke(largeMap, new object[] { 32, coordinator });

                Assert.That(alertedZombie.gameObject.activeInHierarchy, Is.True,
                    "Alerted/chasing outdoor roamer must NEVER be despawned by emergency recycling.");
                Assert.That(visibleCalmZombie.gameObject.activeInHierarchy, Is.True,
                    "Nearby/visible calm outdoor roamer must NEVER be despawned by emergency recycling.");

                // Trigger a loud exfil surge wave while at high count and confirm neither protected roamer vanishes.
                largeMap.TriggerLoudExfilSurgeWave(playerPos, 0, fwd, coordinator);
                yield return null;

                Assert.That(alertedZombie.gameObject.activeInHierarchy, Is.True,
                    "Alerted/chasing outdoor roamer must remain active after loud exfil surge.");
                Assert.That(visibleCalmZombie.gameObject.activeInHierarchy, Is.True,
                    "Nearby/visible calm outdoor roamer must remain active after loud exfil surge.");

                // Verify BuildingEnemySpawnZone refuses deactivation while any living zombie is alerted, close, or visible.
                tempZoneGo = new GameObject("TempIssue211SpawnZone");
                BuildingEnemySpawnZone tempZone = tempZoneGo.AddComponent<BuildingEnemySpawnZone>();
                FieldInfo spawnedField = typeof(BuildingEnemySpawnZone).GetField(
                    "_spawned",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(spawnedField, Is.Not.Null);
                var zoneSpawned = spawnedField.GetValue(tempZone) as List<ZombieEnemyController>;
                Assert.That(zoneSpawned, Is.Not.Null);
                zoneSpawned.Add(alertedZombie);

                var nearSquad = new[] { new SimVector3(playerPos.x, playerPos.y, playerPos.z) };
                var nearFwd = new[] { new SimVector3(fwd.x, 0f, fwd.z) };
                Assert.That(tempZone.CanSafelyDeactivateForStreaming(nearSquad, nearFwd, 158f), Is.False,
                    "Zone must refuse deactivation while its chasing zombie is near/visible.");

                // Verify far away & facing away allows deactivation for a calm zombie.
                zoneSpawned.Clear();
                zoneSpawned.Add(visibleCalmZombie);
                var farSquad = new[] { new SimVector3(visiblePos.x - fwd.x * 260f, playerPos.y, visiblePos.z - fwd.z * 260f) };
                var farAwayFwd = new[] { new SimVector3(-fwd.x, 0f, -fwd.z) };
                Assert.That(tempZone.CanSafelyDeactivateForStreaming(farSquad, farAwayFwd, 158f), Is.True,
                    "Zone should allow deactivation when calm zombies are far behind all players.");

                // Verify PrepareForStreamingDeactivate disables agent cleanly and off-NavMesh bind rolls back with 0 warnings.
                visibleCalmZombie.PrepareForStreamingDeactivate();
                Assert.That(visibleCalmZombie.NavAgent.enabled, Is.False);

                var rayBuf = new RaycastHit[8];
                bool boundInvalid = EnemySpawnClearance.TryBindNavAgentToNavMesh(
                    visibleCalmZombie.NavAgent,
                    new Vector3(9999f, 500f, 9999f),
                    4.0f,
                    1.8f,
                    visibleCalmZombie.transform,
                    rayBuf,
                    checkExcludedStructure: true,
                    out _);
                Assert.That(boundInvalid, Is.False);
                Assert.That(visibleCalmZombie.NavAgent.enabled, Is.False);
                Assert.That(invalidNavWarnings, Is.EqualTo(0),
                    "Expected 0 'Failed to create agent' warnings during spawn, streaming deactivate, and invalid NavMesh bind.");
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
                if (alertedZombie != null)
                {
                    activeOutdoorRoamers.Remove(alertedZombie);
                    coordinator.UnregisterDynamicZombie(alertedZombie);
                }

                if (visibleCalmZombie != null)
                {
                    activeOutdoorRoamers.Remove(visibleCalmZombie);
                    coordinator.UnregisterDynamicZombie(visibleCalmZombie);
                }

                if (tempZoneGo != null) UnityEngine.Object.Destroy(tempZoneGo);
                if (alertedGo != null) UnityEngine.Object.Destroy(alertedGo);
                if (visibleCalmGo != null) UnityEngine.Object.Destroy(visibleCalmGo);
                if (staging != null) UnityEngine.Object.Destroy(staging.gameObject);
            }
        }
    }
}
