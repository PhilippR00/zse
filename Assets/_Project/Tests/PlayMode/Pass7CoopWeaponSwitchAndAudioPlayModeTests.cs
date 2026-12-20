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
    /// Pass 7 Block C (BUG-062 + BUG-064) PlayMode regression suite on Map01_Lindenstrasse:
    /// 1. BUG-062: Client optimistic weapon switch ([1]/[2]) never snaps back on stale snapshot ticks,
    ///    Host pushes immediately on switch, and Unreliable SubmitClientCombatPoseServerRpc cannot overwrite Host weapon slot.
    /// 2. BUG-064: Co-op world audio plays distance-attenuated sounds for remote teammates, Raiders, Zombie bites, and Loud-Exfil alarm.
    /// </summary>
    [TestFixture]
    public sealed class Pass7CoopWeaponSwitchAndAudioPlayModeTests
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
        public IEnumerator Bug062_TwoPeerNgo_ClientWeaponSwitchNeverSnapsBackAndPoseRpcCannotOverwriteHost()
        {
#if UNITY_EDITOR
            // Ensure no lingering Hub ZseGameApp singleton from earlier tests overrides the direct-Map01 default loadout
            ZseGameApp.DestroySingletonForTests();
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            RaidGameCoordinator hostCoordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(hostCoordinator, Is.Not.Null);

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
            const ushort testPort = 7818;

            var hostNmGo = new GameObject("Bug062_HostNm");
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
            hostNetGo.name = "Bug062_HostAuth";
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
            clientPlayerGo.name = "Bug062_ClientRig";
            _cleanupObjects.Add(clientPlayerGo);
            ThirdPersonCapsuleController clientController = clientPlayerGo.GetComponent<ThirdPersonCapsuleController>();
            PlayerCombatBridge clientCombat = clientPlayerGo.GetComponent<PlayerCombatBridge>();
            clientController.enabled = false;

            var clientNmGo = new GameObject("Bug062_ClientNm");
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

            ulong clientId = clientNm.LocalClientId;
            float readyDeadline = Time.realtimeSinceStartup + 3.5f;
            while (Time.realtimeSinceStartup < readyDeadline &&
                   (!clientNetAuth.ClientHasAppliedSquadSpawn || !clientCoord.HasAppliedClientRaidInit || hostCoordinator.ParticipantSystem.GetParticipant(clientId) == null))
            {
                hostNetAuth.PushAuthoritativeState();
                clientCoord.ForceClientHudSyncTick();
                yield return null;
            }
            Assert.That(hostCoordinator.ParticipantSystem.GetParticipant(clientId), Is.Not.Null);

            // Start on Melee (0), then switch to Firearm (1)
            Assert.That(clientCombat.RequestSwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            // Immediately run stale HUD sync BEFORE Host roundtrip -> MUST NOT snap back!
            clientCoord.ForceClientHudSyncTick();
            Assert.That(clientCombat.CombatState.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Firearm),
                "BUG-062: Client optimistic weapon switch must NOT snap back on stale snapshot tick!");

            // Wait for Host to confirm Firearm (1)
            float confirmDeadline = Time.realtimeSinceStartup + 2.5f;
            while (Time.realtimeSinceStartup < confirmDeadline &&
                   hostCoordinator.ParticipantSystem.GetParticipant(clientId).EquippedWeaponIndex != 1)
            {
                yield return null;
            }
            Assert.That(hostCoordinator.ParticipantSystem.GetParticipant(clientId).EquippedWeaponIndex, Is.EqualTo(1),
                "BUG-062: Host must apply Client weapon switch to Firearm (1).");

            // Send stale Unreliable pose RPC with weaponIndex=0 -> Host MUST ignore it (Single Writer!)
            clientNetAuth.SubmitClientCombatPoseServerRpc(
                clientController.FootWorldPosition,
                0f,
                true,
                true,
                weaponIndex: 0,
                attachmentFlags: 0,
                meleeWeaponId: "melee_crowbar",
                firearmWeaponId: "gun_pistol_9mm",
                isAiming: false,
                actionEventSeq: 0,
                actionEventKind: 0,
                sprintRequested: false,
                displayName: "Client");
            yield return null;
            yield return null;

            Assert.That(hostCoordinator.ParticipantSystem.GetParticipant(clientId).EquippedWeaponIndex, Is.EqualTo(1),
                "BUG-062: Unreliable SubmitClientCombatPoseServerRpc must NEVER overwrite authoritative weapon slot on Host!");

            // Switch back to Melee (0) -> both converge cleanly
            Assert.That(clientCombat.RequestSwitchWeapon(ActiveWeaponSlot.Melee), Is.True);
            clientCoord.ForceClientHudSyncTick();
            Assert.That(clientCombat.CombatState.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Melee));

            float backDeadline = Time.realtimeSinceStartup + 2.5f;
            while (Time.realtimeSinceStartup < backDeadline &&
                   hostCoordinator.ParticipantSystem.GetParticipant(clientId).EquippedWeaponIndex != 0)
            {
                yield return null;
            }
            Assert.That(hostCoordinator.ParticipantSystem.GetParticipant(clientId).EquippedWeaponIndex, Is.EqualTo(0));

            clientNm.Shutdown();
            hostNm.Shutdown();
            yield return null;
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator Bug064_CoopWorldAudio_PlaysRemoteTeammateShotRaiderShotZombieBiteAndExfilAlarm()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            ZseProceduralAudio audio = Object.FindAnyObjectByType<ZseProceduralAudio>();
            Assert.That(audio, Is.Not.Null, "Map01 must have ZseProceduralAudio.");
            Assert.That(AudioListener.pause, Is.False);
            Assert.That(AudioListener.volume, Is.GreaterThan(0f));

            Vector3 nearListener = Camera.main != null ? Camera.main.transform.position + Vector3.forward * 5f : Vector3.zero;

            // 1. Remote Co-op teammate firing weapon triggers world gunshot audio
            var avatarGo = new GameObject("Bug064_RemoteTeammate");
            _cleanupObjects.Add(avatarGo);
            CoopRemotePlayerAvatar avatar = avatarGo.AddComponent<CoopRemotePlayerAvatar>();
            avatar.Initialize(99UL, "Jonas", null, null);
            avatar.ApplyReplicatedState(nearListener, 0f, true, true, PlayerLifeState.Alive, 0, 0, 1, WeaponAttachmentFlags.None, "melee_crowbar", "gun_pistol_9mm", false, actionEventSeq: 1, actionEventKind: 0, displayName: "Jonas");
            avatar.ApplyReplicatedState(nearListener, 0f, true, true, PlayerLifeState.Alive, 0, 0, 1, WeaponAttachmentFlags.None, "melee_crowbar", "gun_pistol_9mm", false, actionEventSeq: 2, actionEventKind: 1, displayName: "Jonas");
            Assert.That(audio.LastPlayedVolume, Is.GreaterThan(0f), "BUG-064: Remote teammate shot must play audible world gunshot.");
            Assert.That(audio.LastPlayedClipName, Is.Not.Empty);

            // 2. Raider gunshot & Zombie bite world audio
            audio.PlayRaiderGunshot(nearListener);
            Assert.That(audio.LastPlayedVolume, Is.GreaterThan(0f), "BUG-064: Distance-attenuated Raider gunshot must be audible.");
            audio.PlayWorldBite(nearListener);
            Assert.That(audio.LastPlayedVolume, Is.GreaterThan(0f), "BUG-064: Distance-attenuated Zombie bite must be audible.");
            audio.PlayExtractionAlarmPulse();
            Assert.That(audio.LastPlayedVolume, Is.GreaterThan(0f), "BUG-064: Loud-Exfil alarm pulse must be audible.");

            yield return null;
#else
            yield return null;
#endif
        }
    }
}
