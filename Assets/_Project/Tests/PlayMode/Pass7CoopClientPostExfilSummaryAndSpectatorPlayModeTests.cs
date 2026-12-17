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
    /// Pass 7 Block B (BUG-066) 2-Peer NGO PlayMode regression suite on Map01_Lindenstrasse:
    /// Verifies that after Co-op Client extraction while Host remains active:
    /// 1. Personal Raid Summary (HubOverlayController) opens immediately with per-participant kills, unlocked cursor,
    ///    hidden FP viewmodels, and visible MITSPIELER ZUSCHAUEN button.
    /// 2. Clicking MITSPIELER ZUSCHAUEN enters Spectator Camera + Spectator HUD (with RAID-ÜBERSICHT button).
    /// 3. Clicking RAID-ÜBERSICHT returns seamlessly to Summary.
    /// 4. Once Host also extracts, spectator button hides and no peer is softlocked.
    /// </summary>
    [TestFixture]
    public sealed class Pass7CoopClientPostExfilSummaryAndSpectatorPlayModeTests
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
        public IEnumerator Bug066_TwoPeerNgo_ClientExtractShowsSummaryImmediately_AndTogglesSpectatorCleanly()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            RaidGameCoordinator hostCoordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            HubOverlayController hubOverlay = Object.FindAnyObjectByType<HubOverlayController>();
            RaidHudController raidHud = Object.FindAnyObjectByType<RaidHudController>();
            Assert.That(hostCoordinator, Is.Not.Null);
            Assert.That(hubOverlay, Is.Not.Null);
            Assert.That(raidHud, Is.Not.Null);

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
            const ushort testPort = 7815;

            var hostNmGo = new GameObject("Bug066_HostNm");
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
            hostNetGo.name = "Bug066_HostAuth";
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
            clientPlayerGo.name = "Bug066_ClientRig";
            _cleanupObjects.Add(clientPlayerGo);
            ThirdPersonCapsuleController clientController = clientPlayerGo.GetComponent<ThirdPersonCapsuleController>();
            PlayerCombatBridge clientCombat = clientPlayerGo.GetComponent<PlayerCombatBridge>();
            clientController.enabled = false;

            var clientNmGo = new GameObject("Bug066_ClientNm");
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
            clientCoord.BindClientTestDependencies(clientNetAuth, clientController, clientCombat, raidHud, null, hubOverlay);
            clientNetAuth.BindRuntimeReferences(clientCoord, clientController);

            float spawnDeadline = Time.realtimeSinceStartup + 3.5f;
            while (Time.realtimeSinceStartup < spawnDeadline &&
                   (!clientNetAuth.ClientHasAppliedSquadSpawn || !clientCoord.HasAppliedClientRaidInit))
            {
                hostNetAuth.PushAuthoritativeState();
                clientCoord.ForceClientHudSyncTick();
                yield return null;
            }
            Assert.That(clientNetAuth.ClientHasAppliedSquadSpawn, Is.True);
            Assert.That(clientCoord.HasAppliedClientRaidInit, Is.True);

            ulong clientId = clientNm.LocalClientId;
            float joinDeadline = Time.realtimeSinceStartup + 3.0f;
            while (Time.realtimeSinceStartup < joinDeadline && hostCoordinator.ParticipantSystem.GetParticipant(clientId) == null)
            {
                hostNetAuth.PushAuthoritativeState();
                yield return null;
            }
            Assert.That(hostCoordinator.ParticipantSystem.GetParticipant(clientId), Is.Not.Null, "Client participant must register on Host.");

            // Give Client 2 personal kills while Host has 0 -> verifies per-participant kill count
            hostCoordinator.ParticipantSystem.RecordKill(clientId);
            hostCoordinator.ParticipantSystem.RecordKill(clientId);
            hostNetAuth.PushAuthoritativeState();
            yield return null;

            // 1. Extract Client while Host stays active
            hostCoordinator.ApplyClientExtractOnHost(clientId);

            float outcomeDeadline = Time.realtimeSinceStartup + 3.0f;
            while (Time.realtimeSinceStartup < outcomeDeadline && !clientCoord.ClientOutcomeRecorded)
            {
                hostNetAuth.PushAuthoritativeState();
                clientCoord.ForceClientHudSyncTick();
                yield return null;
            }

            Assert.That(clientCoord.ClientOutcomeRecorded, Is.True, "BUG-066: Client must record authoritative extraction outcome.");
            clientCoord.ForceClientHudSyncTick();
            yield return null;

            Assert.That(hubOverlay.IsSummaryVisible, Is.True, "BUG-066: Personal Raid Summary must open immediately upon Client extraction.");
            Assert.That(hubOverlay.CurrentOutcomeTitle, Is.EqualTo("EXTRAHIERT"));
            Assert.That(clientCoord.Session.LastSummary, Is.Not.Null);
            Assert.That(clientCoord.Session.LastSummary.Kills, Is.EqualTo(2), "BUG-066: Summary must show Client's own per-participant kill count.");
            Assert.That(hubOverlay.IsSpectateButtonVisible, Is.True, "BUG-066: MITSPIELER ZUSCHAUEN button must be visible while Host is still active.");
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None), "BUG-066: Cursor must be unlocked on Summary.");
            if (clientCombat.ActiveWeaponPivot != null)
            {
                Assert.That(clientCombat.ActiveWeaponPivot.gameObject.activeSelf, Is.False, "BUG-066: FP weapon pivot must be hidden after extraction.");
            }

            // 2. Toggle into Spectator Mode
            clientCoord.HandleClientSpectateSquadRequested();
            clientCoord.ForceClientHudSyncTick();
            yield return null;

            Assert.That(hubOverlay.IsSummaryVisible, Is.False, "BUG-066: Summary must hide while spectating.");
            Assert.That(clientCoord.SpectatorCamera != null && clientCoord.SpectatorCamera.IsSpectating, Is.True,
                "BUG-066: Spectator camera must activate on active Host teammate.");
            Assert.That(raidHud.IsSpectatorCardVisible, Is.True, "BUG-066: Spectator HUD card must be visible.");
            Assert.That(raidHud.IsSpectatorShowSummaryButtonVisible, Is.True, "BUG-066: RAID-ÜBERSICHT button must be visible in Spectator HUD.");

            // 3. Toggle back to Raid Summary
            clientCoord.HandleSpectatorShowSummaryRequested();
            clientCoord.ForceClientHudSyncTick();
            yield return null;

            Assert.That(hubOverlay.IsSummaryVisible, Is.True, "BUG-066: Summary must reappear when clicking RAID-ÜBERSICHT.");
            Assert.That(clientCoord.SpectatorCamera != null && clientCoord.SpectatorCamera.IsSpectating, Is.False);

            // 4. Host extracts too -> spectate button hides cleanly
            hostCoordinator.RequestCompleteExtraction(false);
            float allDoneDeadline = Time.realtimeSinceStartup + 2.5f;
            while (Time.realtimeSinceStartup < allDoneDeadline && hubOverlay.IsSpectateButtonVisible)
            {
                hostNetAuth.PushAuthoritativeState();
                clientCoord.ForceClientHudSyncTick();
                yield return null;
            }

            Assert.That(hubOverlay.IsSpectateButtonVisible, Is.False,
                "BUG-066: MITSPIELER ZUSCHAUEN button must hide once all squad members have finished.");

            clientNm.Shutdown();
            hostNm.Shutdown();
            yield return null;
#else
            yield return null;
#endif
        }
    }
}
