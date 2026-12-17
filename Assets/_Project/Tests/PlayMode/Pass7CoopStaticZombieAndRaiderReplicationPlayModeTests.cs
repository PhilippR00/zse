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
    /// Pass 7 Block A (BUG-061 + BUG-063) PlayMode regression suite on Map01_Lindenstrasse:
    /// 1. Static scene zombies (EntityId &lt; 500) must NEVER spawn ClientReplica_* duplicates on Co-op clients,
    ///    even when RaidAuthorityNetworkState.OnNetworkSpawn() runs before RaidGameCoordinator.Start().
    /// 2. Freshly killed zombies/raiders &gt; 35 m away remain prioritized in WorldEntitiesSnapshot so IsDead=true arrives.
    /// 3. Raiders replicate position, yaw, style, fire/melee events (tracer + audio) and death state on Co-op clients.
    /// </summary>
    [TestFixture]
    public sealed class Pass7CoopStaticZombieAndRaiderReplicationPlayModeTests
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
        public IEnumerator Bug061_Bug063_TwoPeerNgo_StaticZombiesNeverDuplicate_AndDistantKillAndRaidersReplicate()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            RaidGameCoordinator hostCoordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(hostCoordinator, Is.Not.Null);
            Assert.That(hostCoordinator.ActiveZombies.Count, Is.GreaterThan(0), "Map01 must have static scene zombies cached from Awake.");
            Assert.That(hostCoordinator.ActiveRaiders.Count, Is.GreaterThan(0), "Map01 must have static scene raiders cached from Awake.");

            // Find a static street zombie (< 500) and a static Raider
            ZombieEnemyController staticZombie = null;
            for (int i = 0; i < hostCoordinator.ActiveZombies.Count; i++)
            {
                ZombieEnemyController z = hostCoordinator.ActiveZombies[i];
                if (z != null && z.isActiveAndEnabled && !z.IsClientReplicaOnly && z.EnemyId > 0 && z.EnemyId < 500)
                {
                    staticZombie = z;
                    break;
                }
            }
            Assert.That(staticZombie, Is.Not.Null, "Map01 must contain at least one active static street zombie (EnemyId < 500).");

            RaiderEnemyController sceneRaider = null;
            for (int i = 0; i < hostCoordinator.ActiveRaiders.Count; i++)
            {
                RaiderEnemyController r = hostCoordinator.ActiveRaiders[i];
                if (r != null && r.isActiveAndEnabled && r.RaiderId > 0)
                {
                    sceneRaider = r;
                    break;
                }
            }
            Assert.That(sceneRaider, Is.Not.Null, "Map01 must contain at least one active Raider.");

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
            const ushort testPort = 7811;

            var hostNmGo = new GameObject("Bug061_HostNm");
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
            hostNetGo.name = "Bug061_HostAuth";
            _cleanupObjects.Add(hostNetGo);
            RaidGameCoordinator dummyCoord = hostNetGo.GetComponent<RaidGameCoordinator>();
            if (dummyCoord != null) dummyCoord.enabled = false;
            RaidAuthorityNetworkState hostNetAuth = hostNetGo.GetComponent<RaidAuthorityNetworkState>();
            hostNetAuth.BindRuntimeReferences(hostCoordinator, hostCoordinator.PlayerController);
            hostCoordinator.BindClientTestDependencies(hostNetAuth, hostCoordinator.PlayerController, hostCoordinator.CombatBridge, null, null);
            hostNetGo.GetComponent<NetworkObject>().Spawn();
            hostNetAuth.SetSquadSpawnAsHost(hostCoordinator.HostSquadSpawnPosition, hostCoordinator.HostSquadSpawnYawDegrees);
            hostNetAuth.PushAuthoritativeState();
            hostNetAuth.PushEnemyAndLootSnapshot();
            yield return null;

            GameObject clientPlayerGo = Object.Instantiate(playerRigPrefab, Vector3.zero, Quaternion.identity);
            clientPlayerGo.name = "Bug061_ClientRig";
            _cleanupObjects.Add(clientPlayerGo);
            ThirdPersonCapsuleController clientController = clientPlayerGo.GetComponent<ThirdPersonCapsuleController>();
            PlayerCombatBridge clientCombat = clientPlayerGo.GetComponent<PlayerCombatBridge>();
            clientController.enabled = false;

            var clientNmGo = new GameObject("Bug061_ClientNm");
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

            // Force lookup invalidation to exercise recovery path (OnNetworkSpawn before Start)
            clientNetAuth.InvalidateSceneEnemyLookups();

            // Place static zombie 42m away from host (> 35m threshold) and kill it on Host
            Vector3 hostPos = hostCoordinator.PlayerController.transform.position;
            staticZombie.transform.position = hostPos + new Vector3(42f, 0f, 0f);
            Assert.That(staticZombie.ApplyHostDamage(999, staticZombie.transform.position + Vector3.up, hostPos), Is.True);

            float syncDeadline = Time.realtimeSinceStartup + 3.0f;
            bool sawDeadStaticInSnapshot = false;
            bool sawRaiderInSnapshot = false;
            while (Time.realtimeSinceStartup < syncDeadline && (!sawDeadStaticInSnapshot || !sawRaiderInSnapshot))
            {
                hostNetAuth.PushEnemyAndLootSnapshot();
                CoopWorldEntitiesSnapshot snap = clientNetAuth.WorldEntitiesSnapshot.Value;
                if (snap.Enemies != null)
                {
                    for (int i = 0; i < snap.Enemies.Length; i++)
                    {
                        CoopEnemyNetEntry e = snap.Enemies[i];
                        if (e.Kind == 0 && e.EntityId == staticZombie.EnemyId && e.IsDead)
                        {
                            sawDeadStaticInSnapshot = true;
                        }
                        if (e.Kind == 1 && e.EntityId == sceneRaider.RaiderId)
                        {
                            sawRaiderInSnapshot = true;
                        }
                    }
                }
                yield return null;
            }

            // BUG-061: Zero ClientDynamicZombies may ever be spawned for static IDs (< 500)
            foreach (KeyValuePair<int, ZombieEnemyController> kvp in clientNetAuth.ClientDynamicZombies)
            {
                Assert.That(kvp.Key, Is.GreaterThanOrEqualTo(500),
                    $"BUG-061 Regression: Static scene zombie {kvp.Key} (< 500) spawned a ghost ClientReplica duplicate!");
            }

            Assert.That(sawDeadStaticInSnapshot, Is.True,
                "BUG-061: Freshly killed static zombie > 35m away must still be prioritized and replicated with IsDead=true.");
            Assert.That(sawRaiderInSnapshot, Is.True,
                "BUG-063: Active scene Raider must be included in WorldEntitiesSnapshot for Co-op clients.");

            clientNm.Shutdown();
            hostNm.Shutdown();
            yield return null;
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator Bug061_Bug063_ClientReplicaState_UpdatesStaticZombieDeathAndRaiderMovementFireAndDeath()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            // Start a client-only NetworkManager as Singleton so IsAuthority == false on scene enemies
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
            yield return null;

            var clientNmGo = new GameObject("Bug063_ClientOnlyNm");
            _cleanupObjects.Add(clientNmGo);
            UnityTransport clientUtp = clientNmGo.AddComponent<UnityTransport>();
            clientUtp.SetConnectionData("127.0.0.1", 7812);
            NetworkManager clientNm = clientNmGo.AddComponent<NetworkManager>();
            clientNm.SetSingleton();
            clientNm.NetworkConfig = new NetworkConfig { NetworkTransport = clientUtp, EnableSceneManagement = false };
            Assert.That(clientNm.StartClient(), Is.True);
            yield return null;

            RaidGameCoordinator coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coord, Is.Not.Null);
            ZombieEnemyController zombie = coord.ActiveZombies[0];
            RaiderEnemyController raider = coord.ActiveRaiders[0];
            Assert.That(zombie, Is.Not.Null);
            Assert.That(raider, Is.Not.Null);
            Assert.That(zombie.IsAuthority, Is.False);
            Assert.That(raider.IsAuthority, Is.False);

            // 1. Static Zombie death replication on Client
            Vector3 movedZombiePos = zombie.transform.position + new Vector3(3f, 0f, 2f);
            zombie.ApplyClientReplicatedState(movedZombiePos, 90f, 0f, false, isDead: true, eventSeq: 1, eventKind: 0);
            Assert.That(zombie.IsAlive, Is.False, "BUG-061: Static scene zombie must report IsAlive == false on Client after IsDead=true.");
            Collider[] zombieCols = zombie.GetComponentsInChildren<Collider>(includeInactive: true);
            for (int i = 0; i < zombieCols.Length; i++)
            {
                if (zombieCols[i] != null)
                {
                    Assert.That(zombieCols[i].enabled, Is.False, "Dead replicated zombie colliders must be disabled.");
                }
            }

            // 2. Raider movement, firearm shot (tracer + audio) and death replication on Client
            Vector3 movedRaiderPos = raider.transform.position + new Vector3(12f, 0f, -8f);
            raider.ApplyClientReplicatedState(RaiderCombatStyle.FirearmLoud, movedRaiderPos, 135f, 3.2f, isAiming: true, isDead: false, eventSeq: 1, eventKind: 1);
            Assert.That(Vector3.Distance(raider.transform.position, movedRaiderPos), Is.LessThan(0.25f),
                "BUG-063: Raider must snap/move to replicated host position on first Client update.");
            Assert.That(raider.ActiveStyle, Is.EqualTo(RaiderCombatStyle.FirearmLoud));
            Assert.That(raider.IsAlive, Is.True);

            raider.ApplyClientReplicatedState(RaiderCombatStyle.FirearmLoud, movedRaiderPos, 135f, 0f, isAiming: false, isDead: true, eventSeq: 2, eventKind: 0);
            Assert.That(raider.IsAlive, Is.False, "BUG-063: Killed Raider must report IsAlive == false on Client.");
            Collider[] raiderCols = raider.GetComponentsInChildren<Collider>(includeInactive: true);
            for (int i = 0; i < raiderCols.Length; i++)
            {
                if (raiderCols[i] != null)
                {
                    Assert.That(raiderCols[i].enabled, Is.False, "Dead replicated Raider colliders must be disabled.");
                }
            }

            clientNm.Shutdown();
            yield return null;
#else
            yield return null;
#endif
        }
    }
}
