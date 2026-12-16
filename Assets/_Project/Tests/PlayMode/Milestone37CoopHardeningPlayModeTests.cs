using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Milestone 3.7 PlayMode verification for NGO 3.3.0 Co-op Hardening:
    /// - Listen-Server Host start/stop lifecycle via CoopSessionController (clean socket release, no Port 7979)
    /// - Server-only NetworkVariable authority on CoopLobbyNetworkState & RaidAuthorityNetworkState
    /// - Remote Co-op teammate 3D Char_Survivor_Hub avatar spawning while local player stays First-Person
    /// - Sprint-3 RaidAuthorityNetworkState telemetry (TimeOfDay, POI zones, alive zombies/raiders, enemy/loot snapshots)
    /// </summary>
    [TestFixture]
    public sealed class Milestone37CoopHardeningPlayModeTests
    {
        private const string HubScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private string _tempSaveRoot;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (ZseGameApp.Instance != null && ZseGameApp.Instance.CoopSession != null)
            {
                ZseGameApp.Instance.CoopSession.StopCoopSession();
            }

            ZseGameApp.DestroySingletonForTests();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            if (!string.IsNullOrEmpty(_tempSaveRoot) && Directory.Exists(_tempSaveRoot))
            {
                try
                {
                    Directory.Delete(_tempSaveRoot, recursive: true);
                }
                catch (IOException)
                {
                    // Ignore transient OS temp folder lock
                }
            }

            _tempSaveRoot = null;
        }

        [UnityTest]
        public IEnumerator CoopSessionController_StartsHostsReplicatesLobby_AndStopsCleanlyWithoutPortLeak()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "zse_m37_coop_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);

            yield return LoadSceneAsync(HubScenePath, "Hub_Bunker");

            ZseGameApp app = ZseGameApp.Instance ?? UnityEngine.Object.FindAnyObjectByType<ZseGameApp>();
            Assert.That(app, Is.Not.Null);
            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("COOP_TEST_HOST");
            yield return null;
            CoopSessionController coop = app.EnsureCoopSession();
            Assert.That(coop, Is.Not.Null);
            Assert.That(coop.IsNgoListening, Is.False, "NGO must stay idle before hosting (DisableAutomaticBootstrap).");

            // Reject reserved port 7979
            Assert.That(coop.StartHostLobby(7979).Succeeded, Is.False);
            Assert.That(coop.IsNgoListening, Is.False);

            // Start Host on non-conflicting test port 7781
            CoopActionResult hostRes = coop.StartHostLobby(7781);
            yield return null;
            Assert.That(hostRes.Succeeded, Is.True, hostRes.MessageDe);
            Assert.That(coop.IsHostListening, Is.True);
            Assert.That(coop.LobbyState.IsHost, Is.True);
            Assert.That(coop.LobbyState.MemberCount, Is.EqualTo(1));
            Assert.That(coop.LobbyNetworkState, Is.Not.Null);
            Assert.That(coop.LobbyNetworkState.IsSpawned, Is.True);
            Assert.That(coop.LobbyNetworkState.Header.CanClientWrite(999UL), Is.False, "Remote clients must not write Lobby Header.");
            Assert.That(coop.LobbyNetworkState.Slot0.CanClientWrite(999UL), Is.False, "Remote clients must not write Lobby Slot0.");

            // Host mission sync replicates into NetworkVariable
            app.SelectSector("sector_02_altstadt");
            app.SetTimeOfDay(RaidTimeOfDayPreset.QuarantineNight);
            yield return null;
            Assert.That(coop.LobbyNetworkState.Header.Value.SelectedSectorId, Is.EqualTo("sector_02_altstadt"));
            Assert.That(coop.LobbyNetworkState.Header.Value.TimeOfDayPreset, Is.EqualTo((int)RaidTimeOfDayPreset.QuarantineNight));

            // Stop session -> clean socket shutdown & restart on same port succeeds!
            Assert.That(coop.StopCoopSession().Succeeded, Is.True);
            float shutdownDeadline = Time.realtimeSinceStartup + 2.0f;
            while (coop.IsNgoListening && Time.realtimeSinceStartup < shutdownDeadline)
            {
                yield return null;
            }

            yield return null;
            Assert.That(coop.IsNgoListening, Is.False);
            Assert.That(coop.LobbyState.Role, Is.EqualTo(CoopSessionRole.Solo));

            // Re-bind same port immediately verifies no dangling socket
            Assert.That(coop.StartHostLobby(7781).Succeeded, Is.True);
            yield return null;
            Assert.That(coop.StopCoopSession().Succeeded, Is.True);
        }

        [UnityTest]
        public IEnumerator Map01_RaidAuthority_ReplicatesSprint3SystemsAndSpawnsRemote3DSurvivorAvatar()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            RaidAuthorityNetworkState netState = UnityEngine.Object.FindAnyObjectByType<RaidAuthorityNetworkState>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(netState, Is.Not.Null);
            Assert.That(netState.RemoteSurvivorAvatarTemplate, Is.Not.Null, "Map01 RaidAuthorityNetworkState must reference Char_Survivor_Hub.");

            // Start NGO Host on isolated test port
            NetworkManager nm = NetworkManager.Singleton ?? UnityEngine.Object.FindAnyObjectByType<NetworkManager>();
            if (nm == null)
            {
                var nmGo = new GameObject("TestHostNm");
                var utp = nmGo.AddComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
                utp.SetConnectionData("127.0.0.1", 7782, "0.0.0.0");
                nm = nmGo.AddComponent<NetworkManager>();
                nm.NetworkConfig = new NetworkConfig { NetworkTransport = utp, EnableSceneManagement = false };
            }

            if (!nm.IsListening)
            {
                Assert.That(nm.StartHost(), Is.True);
                yield return null;
            }

            NetworkObject netObj = netState.GetComponent<NetworkObject>();
            if (netObj != null && !netObj.IsSpawned)
            {
                netObj.Spawn();
                yield return null;
            }

            Assert.That(netState.IsSpawned, Is.True);
            Assert.That(netState.AliveZombiesCount.CanClientWrite(999UL), Is.False);
            Assert.That(netState.AliveRaidersCount.CanClientWrite(999UL), Is.False);
            Assert.That(netState.WorldEntitiesSnapshot.CanClientWrite(999UL), Is.False);

            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));
            yield return null;

            netState.PushAuthoritativeState();
            netState.PushEnemyAndLootSnapshot();
            yield return null;

            Assert.That(netState.AliveZombiesCount.Value, Is.GreaterThanOrEqualTo(6));
            Assert.That(netState.AliveRaidersCount.Value, Is.GreaterThanOrEqualTo(4));
            Assert.That(netState.WorldEntitiesSnapshot.Value.Enemies.Length, Is.GreaterThan(0));

            // Local player must NOT spawn a 3D avatar for own ClientId (stays First-Person)
            Assert.That(netState.ActiveRemoteAvatars.ContainsKey(nm.LocalClientId), Is.False);

            // Register a remote Co-op teammate -> must spawn visible 3D Char_Survivor_Hub avatar with valid Humanoid rig!
            const ulong remoteFriendId = 42UL;
            netState.UpsertRemoteSquadPoseAsHost(new CoopPlayerPoseNetData
            {
                Occupied = true,
                ClientId = remoteFriendId,
                DisplayName = "Lukas",
                Position = coordinator.transform.position + new Vector3(3f, 0f, 3f),
                YawDegrees = 180f,
                Hp = 100,
                IsDead = false,
                IsInfected = false,
                HasMelee = true,
                HasFirearm = true
            });
            yield return null;

            Assert.That(netState.ActiveRemoteAvatars.ContainsKey(remoteFriendId), Is.True, "Remote Co-op teammate must spawn a 3D Survivor avatar.");
            CoopRemotePlayerAvatar remoteAvatar = netState.ActiveRemoteAvatars[remoteFriendId];
            Assert.That(remoteAvatar, Is.Not.Null);
            Assert.That(remoteAvatar.HasValidHumanoidAvatar, Is.True, "Remote Co-op avatar must use rigged Humanoid Char_Survivor_Hub.");
            Assert.That(remoteAvatar.AppearanceRig.IsCrowbarVisible, Is.True);
            Assert.That(remoteAvatar.AppearanceRig.IsPistolVisible, Is.True);
            Assert.That(netState.ActiveRemoteAvatars.ContainsKey(nm.LocalClientId), Is.False, "Local player must remain First-Person.");

            // Audit AP3: NaN/out-of-bounds pose is rejected, remote loot spoofing is rejected, and client disconnect removes ghost avatar.
            Assert.That(netState.ApplyValidatedClientPoseOnServer(remoteFriendId, new Vector3(float.NaN, 0f, 0f), 0f, true, true, "Bad"), Is.False);
            Assert.That(netState.ValidateClientLootRequestOnServer(remoteFriendId, coordinator.transform.position + new Vector3(500f, 0f, 500f), out _), Is.False);
            Assert.That(netState.ValidateClientLootRequestOnServer(remoteFriendId, coordinator.transform.position + new Vector3(3.5f, 0f, 3.0f), out _), Is.True);

            Assert.That(netState.RemoveRemoteSquadPoseAsHost(remoteFriendId), Is.True);
            yield return null;
            Assert.That(netState.ActiveRemoteAvatars.ContainsKey(remoteFriendId), Is.False, "Disconnected Co-op teammate avatar must be cleaned up.");
        }

        [UnityTest]
        public IEnumerator FailedCoopDeploy_DoesNotConsumeHostStashOrCorruptHubPhase()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "zse_m37_deployguard_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);

            yield return LoadSceneAsync(HubScenePath, "Hub_Bunker");

            ZseGameApp app = ZseGameApp.Instance ?? UnityEngine.Object.FindAnyObjectByType<ZseGameApp>();
            Assert.That(app, Is.Not.Null);
            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("HOST_GUARD");
            CoopSessionController coop = app.EnsureCoopSession();
            Assert.That(coop.StartHostLobby(7783).Succeeded, Is.True);
            yield return null;

            // Add an unready friend -> deploy must fail BEFORE consuming Host's stash or switching Phase to InRaid!
            Assert.That(coop.LobbyState.TryAddClient(77UL, new CoopJoinRequest("UNREADY_FRIEND", 1, 0, 0, "Standard", false)).Succeeded, Is.True);
            int ammoBefore = app.Session.Profile.Stash.GetCount(app.ItemsConfig.AmmoItemId);
            Assert.That(app.Session.Phase, Is.EqualTo(GameLoopPhase.Hub));

            Assert.That(app.DeployToSelectedSector(loadScene: false), Is.False);
            Assert.That(app.Session.Phase, Is.EqualTo(GameLoopPhase.Hub), "Failed Co-op deploy must leave Host in Hub phase.");
            Assert.That(app.Session.Profile.Stash.GetCount(app.ItemsConfig.AmmoItemId), Is.EqualTo(ammoBefore), "Failed Co-op deploy must not consume Host stash ammo.");
            Assert.That(coop.StopCoopSession().Succeeded, Is.True);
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
