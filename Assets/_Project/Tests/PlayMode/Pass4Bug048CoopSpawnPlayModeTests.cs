using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// BUG-048 PlayMode regression suite:
    /// 1) Real 2-Peer NGO Host + Client loopback test on Map01_Lindenstrasse verifying that a Client starting at (0,0,0)
    ///    waits locked until HasValidSquadSpawn == true, teleports grounded <= 3.5m beside the Host above Terrain,
    ///    activates its camera rig & loadout, sees Host's 3D avatar, and receives live RaidRemainingSeconds > 0 in its HUD.
    /// 2) Scene safety-net audit confirming PlayerRig is placed at _raidSpawnPosition (not (0,0,0)) in Map01 & Map02.
    /// </summary>
    [TestFixture]
    public sealed class Pass4Bug048CoopSpawnPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string Map02ScenePath = "Assets/_Project/Scenes/Map02_Altstadt.unity";
        private const string RaidCorePrefabPath = "Assets/_Project/Prefabs/Core/RaidCoreSystems.prefab";
        private const string PlayerRigPrefabPath = "Assets/_Project/Prefabs/Player/PlayerRig.prefab";
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string RaidHudUxmlPath = "Assets/_Project/UI/HUD/RaidHud.uxml";

        private readonly List<GameObject> _cleanupObjects = new List<GameObject>();
        private readonly List<Object> _cleanupAssets = new List<Object>();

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

            for (int i = _cleanupAssets.Count - 1; i >= 0; i--)
            {
                if (_cleanupAssets[i] != null)
                {
                    Object.Destroy(_cleanupAssets[i]);
                }
            }

            _cleanupAssets.Clear();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Bug048_TwoPeerNgo_ClientSpawnsGroundedBesideHost_AndSyncsRaidTimerAndHud()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator hostCoordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(hostCoordinator, Is.Not.Null);
            Assert.That(hostCoordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));
            Assert.That(hostCoordinator.HasValidHostSquadSpawn, Is.True);

            Vector3 hostSpawnPos = hostCoordinator.HostSquadSpawnPosition;
            Assert.That(hostSpawnPos.sqrMagnitude, Is.GreaterThan(100f), "Host spawn must be a valid Map01 spawn point, not (0,0,0).");

            Terrain terrain = Terrain.activeTerrain;
            Assert.That(terrain, Is.Not.Null, "Map01 must have an active Terrain.");

            // Disable & destroy scene's default NetworkManager & RaidAuthorityNetworkState so our 2-peer loopback pair runs cleanly.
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

            // Remove the scene-placed NetworkObject from RaidCoreSystems before starting our in-process 2-peer
            // NetworkManager pair (with EnableSceneManagement = false, scene NetworkObjects have scene-instance hashes).
            RaidAuthorityNetworkState sceneNetAuth = hostCoordinator.GetComponent<RaidAuthorityNetworkState>();
            NetworkObject sceneNetObj = hostCoordinator.GetComponent<NetworkObject>();
            if (sceneNetAuth != null)
            {
                Object.Destroy(sceneNetAuth);
            }
            if (sceneNetObj != null)
            {
                Object.Destroy(sceneNetObj);
            }
            yield return null;
            yield return null;

#if UNITY_EDITOR
            GameObject raidCorePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(RaidCorePrefabPath);
            GameObject playerRigPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PlayerRigPrefabPath);
            PanelSettings panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            VisualTreeAsset hudUxml = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(RaidHudUxmlPath);
            Assert.That(raidCorePrefab, Is.Not.Null);
            Assert.That(playerRigPrefab, Is.Not.Null);
            Assert.That(panelSettings, Is.Not.Null);
            Assert.That(hudUxml, Is.Not.Null);

            const ushort testPort = 7792;

            // 1. Dedicated Host NetworkManager (EnableSceneManagement = false for in-process 2-peer loopback)
            var hostNmGo = new GameObject("Bug048_HostNetworkManager");
            _cleanupObjects.Add(hostNmGo);
            UnityTransport hostUtp = hostNmGo.AddComponent<UnityTransport>();
            hostUtp.SetConnectionData("127.0.0.1", testPort, "0.0.0.0");
            NetworkManager hostNm = hostNmGo.AddComponent<NetworkManager>();
            hostNm.SetSingleton();
            hostNm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = hostUtp,
                EnableSceneManagement = false
            };
            hostNm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = raidCorePrefab });
            Assert.That(hostNm.StartHost(), Is.True, "Host NetworkManager must start cleanly.");
            yield return null;

            // Spawn authoritative RaidAuthorityNetworkState on Host bound to real scene Host coordinator.
            // Deliberately keep HasValidSquadSpawn == false initially so we verify the Client stays locked at (0,0,0)
            // and never sends a (0,0,0) pose until Host publishes the authoritative squad spawn!
            GameObject hostNetGo = Object.Instantiate(raidCorePrefab);
            hostNetGo.name = "Bug048_HostRaidAuth";
            _cleanupObjects.Add(hostNetGo);
            RaidGameCoordinator hostNetDummyCoord = hostNetGo.GetComponent<RaidGameCoordinator>();
            if (hostNetDummyCoord != null) hostNetDummyCoord.enabled = false;
            RaidAuthorityNetworkState hostNetAuth = hostNetGo.GetComponent<RaidAuthorityNetworkState>();
            Assert.That(hostNetAuth, Is.Not.Null);
            hostNetAuth.BindRuntimeReferences(null, hostCoordinator.PlayerController);

            NetworkObject hostNetObj = hostNetGo.GetComponent<NetworkObject>();
            Assert.That(hostNetObj, Is.Not.Null);
            hostNetObj.Spawn();
            yield return null;

            Assert.That(hostNetAuth.HasValidSquadSpawn.Value, Is.False);
            Assert.That(hostNetAuth.SquadSpawnPosition.CanClientWrite(999UL), Is.False, "Clients must not write SquadSpawnPosition.");
            Assert.That(hostNetAuth.HasValidSquadSpawn.CanClientWrite(999UL), Is.False, "Clients must not write HasValidSquadSpawn.");

            // 2. Client-side PlayerRig deliberately placed at (0,0,0) under perimeter terrain + inactive camera + client HUD
            GameObject clientPlayerGo = Object.Instantiate(playerRigPrefab, Vector3.zero, Quaternion.identity);
            clientPlayerGo.name = "Bug048_ClientPlayerRig";
            _cleanupObjects.Add(clientPlayerGo);
            ThirdPersonCapsuleController clientController = clientPlayerGo.GetComponent<ThirdPersonCapsuleController>();
            PlayerCombatBridge clientCombat = clientPlayerGo.GetComponent<PlayerCombatBridge>();
            Assert.That(clientController, Is.Not.Null);
            Assert.That(clientCombat, Is.Not.Null);
            clientController.enabled = false;

            GameObject clientCameraRigGo = new GameObject("Bug048_ClientCameraRig");
            clientCameraRigGo.SetActive(false);
            _cleanupObjects.Add(clientCameraRigGo);

            GameObject clientHudGo = new GameObject("Bug048_ClientRaidHud");
            clientHudGo.SetActive(false);
            _cleanupObjects.Add(clientHudGo);
            PanelRenderer clientHudPanel = clientHudGo.AddComponent<PanelRenderer>();
            clientHudPanel.panelSettings = panelSettings;
            clientHudPanel.visualTreeAsset = hudUxml;
            RaidHudController clientHud = clientHudGo.AddComponent<RaidHudController>();
            clientHudGo.SetActive(true);
            yield return null;

            // 3. Dedicated Client NetworkManager connecting to Host over loopback
            var clientNmGo = new GameObject("Bug048_ClientNetworkManager");
            _cleanupObjects.Add(clientNmGo);
            UnityTransport clientUtp = clientNmGo.AddComponent<UnityTransport>();
            clientUtp.SetConnectionData("127.0.0.1", testPort);
            NetworkManager clientNm = clientNmGo.AddComponent<NetworkManager>();
            clientNm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = clientUtp,
                EnableSceneManagement = false
            };
            clientNm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = raidCorePrefab });
            Assert.That(clientNm.StartClient(), Is.True, "Client NetworkManager must start cleanly.");

            // Wait for Client to connect and receive replicated RaidAuthorityNetworkState
            RaidAuthorityNetworkState clientNetAuth = null;
            float deadline = Time.realtimeSinceStartup + 5.0f;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (clientNm.IsConnectedClient)
                {
                    RaidAuthorityNetworkState[] allAuths = Object.FindObjectsByType<RaidAuthorityNetworkState>(FindObjectsInactive.Exclude);
                    for (int i = 0; i < allAuths.Length; i++)
                    {
                        if (allAuths[i] != null && allAuths[i] != hostNetAuth && allAuths[i] != sceneNetAuth && allAuths[i].IsSpawned && !allAuths[i].IsServer)
                        {
                            clientNetAuth = allAuths[i];
                            break;
                        }
                    }

                    if (clientNetAuth != null)
                    {
                        break;
                    }
                }

                yield return null;
            }

            Assert.That(clientNm.IsConnectedClient, Is.True, "Client must connect to Host over loopback.");
            Assert.That(clientNetAuth, Is.Not.Null, "Client must receive replicated RaidAuthorityNetworkState.");
            _cleanupObjects.Add(clientNetAuth.gameObject);

            // Bind Client replica to the Client PlayerRig, CameraRig & HUD BEFORE Host publishes squad spawn
            RaidGameCoordinator clientCoord = clientNetAuth.GetComponent<RaidGameCoordinator>();
            Assert.That(clientCoord, Is.Not.Null);
            clientCoord.BindClientTestDependencies(clientNetAuth, clientController, clientCombat, clientHud, clientCameraRigGo);
            clientNetAuth.BindRuntimeReferences(clientCoord, clientController);

            // While HasValidSquadSpawn == false, Client movement must stay locked and no pose sent from (0,0,0)!
            clientCoord.ForceClientHudSyncTick();
            yield return null;
            Assert.That(clientNetAuth.ClientHasAppliedSquadSpawn, Is.False);
            Assert.That(clientController.enabled, Is.False, "Client controller must remain locked until HasValidSquadSpawn == true.");
            Assert.That(hostNetAuth.ActiveRemoteAvatars.Count, Is.EqualTo(0), "Client must not submit (0,0,0) pose before valid squad spawn.");

            // Now Host binds coordinator and publishes authoritative SquadSpawn + RaidRemainingSeconds!
            hostNetAuth.BindRuntimeReferences(hostCoordinator, hostCoordinator.PlayerController);
            hostCoordinator.BindClientTestDependencies(hostNetAuth, hostCoordinator.PlayerController, hostCoordinator.CombatBridge, null, null);
            hostNetAuth.SetSquadSpawnAsHost(hostSpawnPos, hostCoordinator.HostSquadSpawnYawDegrees);
            hostNetAuth.PushAuthoritativeState();
            yield return null;
            Assert.That(hostNetAuth.HasValidSquadSpawn.Value, Is.True);
            Assert.That(hostNetAuth.RaidRemainingSeconds.Value, Is.GreaterThan(60f));

            // Pump frames so Client applies squad spawn, registers participant, and receives HUD snapshot
            float syncDeadline = Time.realtimeSinceStartup + 4.0f;
            while (Time.realtimeSinceStartup < syncDeadline)
            {
                hostNetAuth.PushAuthoritativeState();
                clientCoord.ForceClientHudSyncTick();
                if (clientNetAuth.ClientHasAppliedSquadSpawn &&
                    clientCoord.HasAppliedClientRaidInit &&
                    clientNetAuth.RaidRemainingSeconds.Value > 10f &&
                    !string.IsNullOrEmpty(clientHud.CurrentRaidTimerText) &&
                    clientHud.CurrentRaidTimerText != "00:00" &&
                    hostNetAuth.ActiveRemoteAvatars.Count >= 1 &&
                    clientNetAuth.ActiveRemoteAvatars.Count >= 1)
                {
                    break;
                }

                yield return null;
            }

            // Assertions for BUG-048:
            Assert.That(clientNetAuth.HasValidSquadSpawn.Value, Is.True, "Client must replicate HasValidSquadSpawn == true.");
            Assert.That(clientNetAuth.ClientHasAppliedSquadSpawn, Is.True, "Client must apply squad spawn.");
            Assert.That(clientCoord.HasAppliedClientRaidInit, Is.True, "Client must initialize raid camera & loadout on spawn.");
            Assert.That(clientCameraRigGo.activeSelf, Is.True, "Client raid camera rig must be enabled after squad spawn.");
            Assert.That(clientCombat.CombatState.HasMeleeWeapon, Is.True, "Client loadout melee weapon must be initialized.");
            Assert.That(clientCombat.CombatState.HasFirearm, Is.True, "Client loadout firearm must be initialized.");

            Vector3 clientPos = clientPlayerGo.transform.position;
            float distToHost = Vector3.Distance(clientPos, hostSpawnPos);
            float clientTerrainY = terrain.SampleHeight(clientPos) + terrain.transform.position.y;

            Assert.That(Vector3.Distance(clientPos, Vector3.zero), Is.GreaterThan(15f),
                $"Client must NOT remain at (0,0,0); got {clientPos}");
            Assert.That(distToHost, Is.GreaterThan(0.8f).And.LessThanOrEqualTo(3.5f),
                $"Client must spawn in formation beside Host (<= 3.5m); host={hostSpawnPos}, client={clientPos}, dist={distToHost:0.00}m");
            Assert.That(clientPos.y, Is.GreaterThanOrEqualTo(clientTerrainY - 0.15f),
                $"Client must spawn above Terrain; clientY={clientPos.y:0.00}, terrainY={clientTerrainY:0.00}");

            // Client HUD timer & vitals parity (no 00:00!)
            Assert.That(clientNetAuth.RaidRemainingSeconds.Value, Is.GreaterThan(60f));
            Assert.That(clientHud.IsHudVisible, Is.True);
            Assert.That(clientHud.CurrentRaidTimerText, Is.Not.EqualTo("00:00").And.Not.Empty,
                "Client HUD RAID-ZEIT must mirror Host RaidRemainingSeconds instead of 00:00.");

            // Both Host and Client see each other's 3D remote avatar
            Assert.That(hostNetAuth.ActiveRemoteAvatars.Count, Is.GreaterThanOrEqualTo(1), "Host must see Client's 3D avatar.");
            Assert.That(clientNetAuth.ActiveRemoteAvatars.Count, Is.GreaterThanOrEqualTo(1), "Client must see Host's 3D avatar.");

            // Clean shutdown before TearDown
            clientNm.Shutdown();
            hostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
#endif
        }

        [UnityTest]
        public IEnumerator Bug048_SceneSafetyNet_PlayerRigIsNotAtOriginInMap01AndMap02()
        {
            string[] scenes = { Map01ScenePath, Map02ScenePath };
            string[] names = { "Map01_Lindenstrasse", "Map02_Altstadt" };

            for (int i = 0; i < scenes.Length; i++)
            {
                yield return LoadSceneAsync(scenes[i], names[i]);

                GameObject playerRig = GameObject.Find("PlayerRig");
                Terrain terrain = Terrain.activeTerrain;
                Assert.That(playerRig, Is.Not.Null, $"{names[i]} missing PlayerRig.");
                Assert.That(terrain, Is.Not.Null, $"{names[i]} missing Terrain.");

                Vector3 pos = playerRig.transform.position;
                float terrainY = terrain.SampleHeight(pos) + terrain.transform.position.y;
                Assert.That(pos.sqrMagnitude, Is.GreaterThan(25f), $"{names[i]} PlayerRig must not be at (0,0,0).");
                Assert.That(pos.y, Is.GreaterThanOrEqualTo(terrainY - 0.2f), $"{names[i]} PlayerRig must stand above Terrain.");
            }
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
