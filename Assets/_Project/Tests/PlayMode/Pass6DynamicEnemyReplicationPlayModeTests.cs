using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Pass 6 Paket 2 (BUG-054) 2-Peer NGO PlayMode regression suite on Map01_Lindenstrasse:
    /// Verifies that Host-spawned dynamic BuildingEnemySpawnZone (>= 500) and Horde (>= 9000)
    /// Walker & Runner zombies replicate onto Co-op Clients as pure visual replicas (NavMeshAgent off),
    /// match archetype/position/animation/death state, and clean up automatically upon despawn.
    /// </summary>
    [TestFixture]
    public sealed class Pass6DynamicEnemyReplicationPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string RaidCorePrefabPath = "Assets/_Project/Prefabs/Core/RaidCoreSystems.prefab";
        private const string PlayerRigPrefabPath = "Assets/_Project/Prefabs/Player/PlayerRig.prefab";

        private readonly List<GameObject> _cleanupObjects = new List<GameObject>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            for (int i = _cleanupObjects.Count - 1; i >= 0; i--)
            {
                if (_cleanupObjects[i] != null)
                {
                    Object.Destroy(_cleanupObjects[i]);
                }
            }

            _cleanupObjects.Clear();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Bug054_TwoPeerNgo_DynamicBuildingAndHordeZombies_ReplicateSpawnAnimateDieAndDespawnOnClient()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            RaidGameCoordinator hostCoordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            LargeMapWorldRuntime largeMap = Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(hostCoordinator, Is.Not.Null);
            Assert.That(largeMap, Is.Not.Null);
            Assert.That(largeMap.WalkerPrefab, Is.Not.Null, "BUG-054: LargeMapWorldRuntime must expose WalkerPrefab.");
            Assert.That(largeMap.RunnerPrefab, Is.Not.Null, "BUG-054: LargeMapWorldRuntime must expose RunnerPrefab.");

            // Clean up default scene NetworkManager & RaidAuthorityNetworkState
            NetworkManager[] existingNms = Object.FindObjectsByType<NetworkManager>(FindObjectsInactive.Include);
            for (int i = 0; i < existingNms.Length; i++)
            {
                if (existingNms[i] != null)
                {
                    if (existingNms[i].IsListening) existingNms[i].Shutdown();
                    existingNms[i].gameObject.SetActive(false);
                    Object.Destroy(existingNms[i].gameObject);
                }
            }

            RaidAuthorityNetworkState sceneNetAuth = hostCoordinator.GetComponent<RaidAuthorityNetworkState>();
            NetworkObject sceneNetObj = hostCoordinator.GetComponent<NetworkObject>();
            if (sceneNetAuth != null) Object.Destroy(sceneNetAuth);
            if (sceneNetObj != null) Object.Destroy(sceneNetObj);
            yield return null;
            yield return null;

            GameObject raidCorePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(RaidCorePrefabPath);
            GameObject playerRigPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PlayerRigPrefabPath);
            const ushort testPort = 7796;

            var hostNmGo = new GameObject("Bug054_HostNm");
            _cleanupObjects.Add(hostNmGo);
            UnityTransport hostUtp = hostNmGo.AddComponent<UnityTransport>();
            hostUtp.SetConnectionData("127.0.0.1", testPort, "0.0.0.0");
            NetworkManager hostNm = hostNmGo.AddComponent<NetworkManager>();
            hostNm.SetSingleton();
            hostNm.NetworkConfig = new NetworkConfig { NetworkTransport = hostUtp, EnableSceneManagement = false };
            hostNm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = raidCorePrefab });
            Assert.That(hostNm.StartHost(), Is.True);
            yield return null;

            GameObject hostNetGo = Object.Instantiate(raidCorePrefab);
            hostNetGo.name = "Bug054_HostAuth";
            _cleanupObjects.Add(hostNetGo);
            RaidGameCoordinator dummyCoord = hostNetGo.GetComponent<RaidGameCoordinator>();
            if (dummyCoord != null) dummyCoord.enabled = false;
            RaidAuthorityNetworkState hostNetAuth = hostNetGo.GetComponent<RaidAuthorityNetworkState>();
            hostNetAuth.BindRuntimeReferences(hostCoordinator, hostCoordinator.PlayerController);
            hostCoordinator.BindClientTestDependencies(hostNetAuth, hostCoordinator.PlayerController, hostCoordinator.CombatBridge, null, null);
            hostNetGo.GetComponent<NetworkObject>().Spawn();
            hostNetAuth.SetSquadSpawnAsHost(hostCoordinator.HostSquadSpawnPosition, hostCoordinator.HostSquadSpawnYawDegrees);
            hostNetAuth.PushAuthoritativeState();
            yield return null;

            GameObject clientPlayerGo = Object.Instantiate(playerRigPrefab, Vector3.zero, Quaternion.identity);
            clientPlayerGo.name = "Bug054_ClientRig";
            _cleanupObjects.Add(clientPlayerGo);
            ThirdPersonCapsuleController clientController = clientPlayerGo.GetComponent<ThirdPersonCapsuleController>();
            PlayerCombatBridge clientCombat = clientPlayerGo.GetComponent<PlayerCombatBridge>();
            clientController.enabled = false;

            var clientNmGo = new GameObject("Bug054_ClientNm");
            _cleanupObjects.Add(clientNmGo);
            UnityTransport clientUtp = clientNmGo.AddComponent<UnityTransport>();
            clientUtp.SetConnectionData("127.0.0.1", testPort);
            NetworkManager clientNm = clientNmGo.AddComponent<NetworkManager>();
            clientNm.NetworkConfig = new NetworkConfig { NetworkTransport = clientUtp, EnableSceneManagement = false };
            clientNm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = raidCorePrefab });
            Assert.That(clientNm.StartClient(), Is.True);

            RaidAuthorityNetworkState clientNetAuth = null;
            float connectDeadline = Time.realtimeSinceStartup + 5.0f;
            while (Time.realtimeSinceStartup < connectDeadline)
            {
                if (clientNm.IsConnectedClient)
                {
                    RaidAuthorityNetworkState[] allAuths = Object.FindObjectsByType<RaidAuthorityNetworkState>(FindObjectsInactive.Exclude);
                    for (int i = 0; i < allAuths.Length; i++)
                    {
                        if (allAuths[i] != null && allAuths[i] != hostNetAuth && allAuths[i].IsSpawned && !allAuths[i].IsServer)
                        {
                            clientNetAuth = allAuths[i];
                            break;
                        }
                    }
                    if (clientNetAuth != null) break;
                }
                yield return null;
            }

            Assert.That(clientNetAuth, Is.Not.Null);
            _cleanupObjects.Add(clientNetAuth.gameObject);
            RaidGameCoordinator clientCoord = clientNetAuth.GetComponent<RaidGameCoordinator>();
            clientCoord.BindClientTestDependencies(clientNetAuth, clientController, clientCombat, null, null);
            clientNetAuth.BindRuntimeReferences(clientCoord, clientController);

            // Wait for Client spawn
            float spawnDeadline = Time.realtimeSinceStartup + 3.5f;
            while (Time.realtimeSinceStartup < spawnDeadline && !clientNetAuth.ClientHasAppliedSquadSpawn)
            {
                hostNetAuth.PushAuthoritativeState();
                clientCoord.ForceClientHudSyncTick();
                yield return null;
            }
            Assert.That(clientNetAuth.ClientHasAppliedSquadSpawn, Is.True);

            // 1. Pick closest BuildingEnemySpawnZone to Host and ensure it spawns dynamic building zombies (>= 500)
            Vector3 hostPos = hostCoordinator.PlayerController.transform.position;
            BuildingEnemySpawnZone[] zones = Object.FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Exclude);
            BuildingEnemySpawnZone nearestZone = null;
            float bestZoneDistSq = float.MaxValue;
            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i] == null || zones[i].Zones.Count == 0) continue;
                float dSq = (zones[i].ZoneCenterWorld - hostPos).sqrMagnitude;
                if (dSq < bestZoneDistSq)
                {
                    bestZoneDistSq = dSq;
                    nearestZone = zones[i];
                }
            }
            Assert.That(nearestZone, Is.Not.Null, "Map01 must have at least one BuildingEnemySpawnZone.");
            nearestZone.SetStreamingActive(true, explicitSeed: 12345);
            Assert.That(nearestZone.SpawnedEnemies.Count, Is.GreaterThan(0), "Host BuildingEnemySpawnZone must spawn dynamic zombies.");
            int sampleBuildingZombieId = nearestZone.SpawnedEnemies[0].EnemyId;
            Assert.That(sampleBuildingZombieId, Is.GreaterThanOrEqualTo(500));

            // 2. Spawn an immediate Horde wave (1 Walker + 1 Runner, EnemyId >= 9000) right near Host/Client
            Vector3 hordePosA = hostPos + new Vector3(4.5f, 0f, 3.0f);
            Vector3 hordePosB = hostPos + new Vector3(-4.5f, 0f, 3.0f);
            var wave = new PlannedHordeWave(
                1,
                new SimVector3(hostPos.x, hostPos.y, hostPos.z),
                new List<PlannedHordeMember>
                {
                    new PlannedHordeMember(EnemyArchetype.Walker, new SimVector3(hordePosA.x, hordePosA.y, hordePosA.z), 45f),
                    new PlannedHordeMember(EnemyArchetype.Runner, new SimVector3(hordePosB.x, hordePosB.y, hordePosB.z), 135f)
                });
            int hordeSpawned = largeMap.SpawnHordeWaveImmediate(wave, hostCoordinator);
            Assert.That(hordeSpawned, Is.EqualTo(2), "Host must spawn 2 horde zombies (Walker + Runner).");

            ZombieEnemyController hostWalker = largeMap.SpawnedHordeZombies[0];
            ZombieEnemyController hostRunner = largeMap.SpawnedHordeZombies[1];
            Assert.That(hostWalker.EnemyId, Is.GreaterThanOrEqualTo(9000));
            Assert.That(hostRunner.EnemyId, Is.GreaterThanOrEqualTo(9000));

            // Push snapshot and wait for Client to spawn dynamic replicas for both building and horde zombies
            float repDeadline = Time.realtimeSinceStartup + 3.5f;
            while (Time.realtimeSinceStartup < repDeadline)
            {
                hostNetAuth.PushEnemyAndLootSnapshot();
                if (clientNetAuth.ClientDynamicZombies.ContainsKey(sampleBuildingZombieId) &&
                    clientNetAuth.ClientDynamicZombies.ContainsKey(hostWalker.EnemyId) &&
                    clientNetAuth.ClientDynamicZombies.ContainsKey(hostRunner.EnemyId))
                {
                    break;
                }
                yield return null;
            }

            Assert.That(clientNetAuth.ClientDynamicZombies.TryGetValue(sampleBuildingZombieId, out ZombieEnemyController clientBldReplica), Is.True,
                $"BUG-054: Dynamic BuildingEnemySpawnZone zombie {sampleBuildingZombieId} must spawn on Client.");
            Assert.That(clientNetAuth.ClientDynamicZombies.TryGetValue(hostWalker.EnemyId, out ZombieEnemyController clientWalker), Is.True,
                $"BUG-054: Horde Walker {hostWalker.EnemyId} must spawn on Client.");
            Assert.That(clientNetAuth.ClientDynamicZombies.TryGetValue(hostRunner.EnemyId, out ZombieEnemyController clientRunner), Is.True,
                $"BUG-054: Horde Runner {hostRunner.EnemyId} must spawn on Client.");

            // Check Client Replica invariants: visual-only, NavMeshAgent disabled, archetype & position match
            Assert.That(clientBldReplica.IsClientReplicaOnly, Is.True);
            Assert.That(clientWalker.IsClientReplicaOnly, Is.True);
            Assert.That(clientRunner.IsClientReplicaOnly, Is.True);
            Assert.That(clientWalker.NavAgent == null || !clientWalker.NavAgent.enabled, Is.True, "Client replica NavMeshAgent must be disabled.");
            Assert.That(clientRunner.NavAgent == null || !clientRunner.NavAgent.enabled, Is.True, "Client replica NavMeshAgent must be disabled.");
            Assert.That(clientWalker.Archetype, Is.EqualTo(EnemyArchetype.Walker));
            Assert.That(clientRunner.Archetype, Is.EqualTo(EnemyArchetype.Runner));
            Assert.That(Vector3.Distance(clientWalker.transform.position, hostWalker.transform.position), Is.LessThan(1.5f));
            Assert.That(Vector3.Distance(clientRunner.transform.position, hostRunner.transform.position), Is.LessThan(1.5f));

            // 3. Kill Horde Runner on Host -> Client replica transitions to Dead + Animator IsDead == true
            Assert.That(hostRunner.ApplyHostDamage(999, hostRunner.transform.position + Vector3.up, hostPos), Is.True);
            float deathDeadline = Time.realtimeSinceStartup + 3.0f;
            while (Time.realtimeSinceStartup < deathDeadline && clientRunner.IsAlive)
            {
                hostNetAuth.PushEnemyAndLootSnapshot();
                yield return null;
            }
            Assert.That(clientRunner.IsAlive, Is.False, "Killed horde zombie must replicate IsDead to Client replica.");
            if (clientRunner.HasActiveAnimator)
            {
                Assert.That(clientRunner.CharacterAnimator.GetBool("IsDead"), Is.True);
            }

            // 4. Despawn / Stream out the BuildingEnemySpawnZone on Host -> Client cleans up its dynamic replicas!
            nearestZone.SetStreamingActive(false);
            float despawnDeadline = Time.realtimeSinceStartup + 3.0f;
            while (Time.realtimeSinceStartup < despawnDeadline && clientNetAuth.ClientDynamicZombies.ContainsKey(sampleBuildingZombieId))
            {
                hostNetAuth.PushEnemyAndLootSnapshot();
                yield return null;
            }
            Assert.That(clientNetAuth.ClientDynamicZombies.ContainsKey(sampleBuildingZombieId), Is.False,
                "BUG-054: Despawned/streamed-out Host building zombies must be cleaned up on Client.");

            clientNm.Shutdown();
            hostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }
    }
}
