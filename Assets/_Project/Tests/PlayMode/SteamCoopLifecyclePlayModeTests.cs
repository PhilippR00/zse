using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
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
    /// Deterministic injectable fake Steamworks backend for PlayMode CI verification
    /// without requiring a live Steam desktop client or Valve SDR network connection.
    /// </summary>
    public sealed class FakeSteamCoopTransportBackend : ICoopInviteAndTransportBackend
    {
        public bool Available { get; set; } = true;
        public bool RelayReady { get; set; } = true;
        public string PersonaName { get; set; } = "PhilippSteam";
        public ulong SteamId { get; set; } = 76561198000000777UL;
        public uint AppId { get; set; } = 480U;
        public ulong NextCreatedLobbyId { get; set; } = 109775249000123456UL;

        public bool AutoCompleteHostAsync { get; set; } = true;
        public bool AutoCompleteJoinAsync { get; set; } = true;
        public CoopConnectionResult? NextHostOverride { get; set; }
        public CoopConnectionResult? NextJoinOverride { get; set; }
        public List<CoopFriendLobbyInfo> FakeFriendLobbies { get; } = new List<CoopFriendLobbyInfo>();

        public int OverlayOpenCount { get; private set; }
        public int ShutdownCount { get; private set; }
        public int ClearRichPresenceCount { get; private set; }
        public string LastRichPresenceStatus { get; private set; } = string.Empty;
        public ulong LastRichPresenceLobbyId { get; private set; }
        public bool LastMetadataInRaid { get; private set; }
        public string LastMetadataSectorId { get; private set; } = string.Empty;
        public int LastMetadataPlayerCount { get; private set; }
        public ulong LastJoinRequestedLobbyId { get; private set; }

        public CoopTransportMode Mode => CoopTransportMode.SteamP2pLobby;
        public bool IsAvailable => Available;
        public bool SupportsFriendInvites => Available;
        public bool SupportsAsyncOperations => true;
        public bool IsRelayNetworkReady => Available && RelayReady;
        public string LocalPersonaName => Available ? PersonaName : string.Empty;
        public ulong LocalSteamId => Available ? SteamId : 0UL;
        public uint ActiveAppId => AppId;
        public string BackendDisplayNameDe => Available
            ? string.Format(CultureInfo.InvariantCulture, "STEAM-SERVER BEREIT · {0}", PersonaName)
            : "STEAM OFFLINE · LAN-MODUS";
        public string DetailedStatusDe => Available
            ? (RelayReady ? "Steam-Server bereit (Valve SDR verbunden)" : "Steam-Server bereit (Valve SDR verbindet...)")
            : "Steam offline — LAN-Fallback.";

        public event Action<CoopInviteDescriptor> ExternalInviteJoinRequested;
        public event Action<CoopConnectionResult> HostStarted;
        public event Action<CoopConnectionResult> JoinCompleted;
        public event Action<IReadOnlyList<CoopFriendLobbyInfo>> FriendLobbiesRefreshed;
        public event Action StatusChanged;

        public void RaiseStatusChanged() => StatusChanged?.Invoke();

        public void SimulateExternalInvite(CoopInviteDescriptor invite)
        {
            ExternalInviteJoinRequested?.Invoke(invite);
        }

        public void CompletePendingHost(CoopConnectionResult result)
        {
            HostStarted?.Invoke(result);
        }

        public void CompletePendingJoin(CoopConnectionResult result)
        {
            JoinCompleted?.Invoke(result);
        }

        public CoopConnectionResult StartHost(string bindAddress, ushort port, string hostDisplayName, string sectorId, int maxPlayers)
        {
            if (!Available)
            {
                return new CoopConnectionResult(false, Mode, "STEAM_SDK_UNAVAILABLE", "Steam offline.");
            }

            if (NextHostOverride.HasValue)
            {
                return NextHostOverride.Value;
            }

            var desc = new CoopInviteDescriptor(
                CoopTransportMode.SteamP2pLobby,
                lobbyId: NextCreatedLobbyId,
                hostSteamId: SteamId,
                hostDisplayName: hostDisplayName,
                sectorId: sectorId,
                currentPlayers: 1,
                maxPlayers: maxPlayers,
                appId: AppId);
            LastRichPresenceStatus = "In der Bunker-Lobby (1/4)";
            LastRichPresenceLobbyId = desc.LobbyId;
            return new CoopConnectionResult(true, Mode, "STEAM_LOBBY_HOST_READY", "Steam-Lobby aktiv: " + desc.ToInviteToken(), desc);
        }

        public void BeginStartHost(string bindAddress, ushort port, string hostDisplayName, string sectorId, RaidTimeOfDayPreset timeOfDay, int maxPlayers)
        {
            if (!AutoCompleteHostAsync)
            {
                return;
            }

            HostStarted?.Invoke(StartHost(bindAddress, port, hostDisplayName, sectorId, maxPlayers));
        }

        public CoopConnectionResult JoinByInvite(CoopInviteDescriptor invite)
        {
            LastJoinRequestedLobbyId = invite.LobbyId;
            if (!Available)
            {
                return new CoopConnectionResult(false, Mode, "STEAM_SDK_UNAVAILABLE", "Steam offline.");
            }

            if (NextJoinOverride.HasValue)
            {
                return NextJoinOverride.Value;
            }

            var resolved = new CoopInviteDescriptor(
                CoopTransportMode.SteamP2pLobby,
                lobbyId: invite.LobbyId,
                hostSteamId: invite.HostSteamId != 0UL ? invite.HostSteamId : 76561198000000999UL,
                hostDisplayName: "LukasHost",
                sectorId: "sector_01_lindenstrasse",
                currentPlayers: 2,
                maxPlayers: 4,
                appId: invite.AppId != 0U ? invite.AppId : AppId);
            return new CoopConnectionResult(true, Mode, "STEAM_LOBBY_ENTERED", "Verbinde über Steam-Server...", resolved);
        }

        public void BeginJoinByInvite(CoopInviteDescriptor invite)
        {
            LastJoinRequestedLobbyId = invite.LobbyId;
            if (!AutoCompleteJoinAsync)
            {
                return;
            }

            JoinCompleted?.Invoke(JoinByInvite(invite));
        }

        public void UpdateLobbyMetadata(string sectorId, RaidTimeOfDayPreset timeOfDay, bool isRaidInProgress, int currentPlayers, int maxPlayers)
        {
            LastMetadataSectorId = sectorId ?? string.Empty;
            LastMetadataInRaid = isRaidInProgress;
            LastMetadataPlayerCount = currentPlayers;
            LastRichPresenceStatus = isRaidInProgress ? "Im Einsatz" : "In der Bunker-Lobby";
            LastRichPresenceLobbyId = isRaidInProgress ? 0UL : NextCreatedLobbyId;
        }

        public void RequestRefreshFriendLobbies()
        {
            FriendLobbiesRefreshed?.Invoke(FakeFriendLobbies.ToArray());
        }

        public void SetRichPresence(string statusTextDe, ulong lobbyId, int currentPlayers, int maxPlayers)
        {
            LastRichPresenceStatus = statusTextDe ?? string.Empty;
            LastRichPresenceLobbyId = lobbyId;
        }

        public void ClearRichPresence()
        {
            ClearRichPresenceCount++;
            LastRichPresenceStatus = string.Empty;
            LastRichPresenceLobbyId = 0UL;
        }

        public CoopActionResult RequestOpenFriendInviteOverlay(CoopInviteDescriptor activeInvite)
        {
            if (!Available)
            {
                return new CoopActionResult(false, "STEAM_SDK_UNAVAILABLE", "Steam offline.");
            }

            OverlayOpenCount++;
            return new CoopActionResult(true, "STEAM_INVITE_OVERLAY_OPENED", "Steam-Overlay geöffnet.");
        }

        public void Shutdown()
        {
            ShutdownCount++;
            ClearRichPresence();
        }
    }

    [TestFixture]
    public sealed class SteamCoopLifecyclePlayModeTests
    {
        private const string HubScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";
        private string _tempSaveRoot;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (ZseGameApp.Instance != null && ZseGameApp.Instance.CoopSessionOrNull != null)
            {
                ZseGameApp.Instance.CoopSessionOrNull.StopCoopSession();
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
                }
            }

            _tempSaveRoot = null;
        }

        [UnityTest]
        public IEnumerator SteamHostFlow_CreatesLobby_UpdatesMetadataAndRichPresence_AndTearsDownCleanly()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "zse_steam_host_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);

            yield return LoadSceneAsync(HubScenePath);

            ZseGameApp app = ZseGameApp.Instance ?? UnityEngine.Object.FindAnyObjectByType<ZseGameApp>();
            Assert.That(app, Is.Not.Null);
            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("STEAM_HOST");
            yield return null;

            CoopSessionController coop = app.EnsureCoopSession();
            var fakeSteam = new FakeSteamCoopTransportBackend
            {
                Available = true,
                RelayReady = true,
                PersonaName = "Philipp",
                AppId = 480U,
                NextCreatedLobbyId = 109775249000555111UL
            };
            coop.InjectSteamBackendForTests(fakeSteam, selectIfAvailable: true);

            Assert.That(coop.PreferredTransportMode, Is.EqualTo(CoopTransportMode.SteamP2pLobby));
            Assert.That(coop.IsSteamInviteAvailable, Is.True);
            Assert.That(coop.IsNgoListening, Is.False);

            CoopActionResult startRes = coop.StartSteamHostLobby();
            yield return null;

            Assert.That(startRes.Succeeded, Is.True);
            Assert.That(coop.LobbyState.IsHost, Is.True);
            Assert.That(coop.LobbyState.TransportMode, Is.EqualTo(CoopTransportMode.SteamP2pLobby));
            Assert.That(coop.ActiveInviteToken, Is.EqualTo("steam://joinlobby/480/109775249000555111/76561198000000777"));
            Assert.That(fakeSteam.LastRichPresenceLobbyId, Is.EqualTo(109775249000555111UL));
            Assert.That(fakeSteam.LastMetadataInRaid, Is.False);

            // Overlay invite action works
            CoopActionResult overlayRes = coop.RequestFriendInvite();
            Assert.That(overlayRes.Succeeded, Is.True);
            Assert.That(fakeSteam.OverlayOpenCount, Is.EqualTo(1));

            // Copy invite token works
            CoopActionResult copyRes = coop.CopyActiveInviteTokenToClipboard();
            Assert.That(copyRes.Succeeded, Is.True);
            Assert.That(GUIUtility.systemCopyBuffer, Is.EqualTo(coop.ActiveInviteToken));

            // Deploy raid marks Steam lobby as in-raid (not joinable)
            SectorDefinition sec = app.GetSelectedSector();
            SectorDeployCheck deployCheck = app.EvaluateSelectedSectorDeployment();
            Assert.That(coop.TryDeployCoopSquad(sec, deployCheck, loadScene: false), Is.True);
            Assert.That(fakeSteam.LastMetadataInRaid, Is.True);
            Assert.That(fakeSteam.LastRichPresenceLobbyId, Is.EqualTo(0UL));

            // Return to hub re-opens Steam lobby joinability
            coop.NotifyReturnedToHub();
            Assert.That(fakeSteam.LastMetadataInRaid, Is.False);
            Assert.That(fakeSteam.LastRichPresenceLobbyId, Is.EqualTo(109775249000555111UL));

            // Clean stop leaves Steam lobby, clears Rich Presence, and shuts down NGO
            Assert.That(coop.StopCoopSession().Succeeded, Is.True);
            yield return null;
            Assert.That(coop.LobbyState.Role, Is.EqualTo(CoopSessionRole.Solo));
            Assert.That(coop.IsNgoListening, Is.False);
            Assert.That(fakeSteam.ShutdownCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(fakeSteam.ClearRichPresenceCount, Is.GreaterThanOrEqualTo(1));
        }

        [UnityTest]
        public IEnumerator SteamExternalInvite_ColdLaunch_FailureCases_Cancel_AndOfflineFallback_AreDeterministic()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "zse_steam_join_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);

            yield return LoadSceneAsync(HubScenePath);

            ZseGameApp app = ZseGameApp.Instance ?? UnityEngine.Object.FindAnyObjectByType<ZseGameApp>();
            Assert.That(app, Is.Not.Null);
            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("STEAM_CLIENT");
            yield return null;

            CoopSessionController coop = app.EnsureCoopSession();
            var fakeSteam = new FakeSteamCoopTransportBackend { Available = true, RelayReady = true, AppId = 480U };
            coop.InjectSteamBackendForTests(fakeSteam, selectIfAvailable: true);

            // 1. External invite event triggers Steam client join flow
            fakeSteam.SimulateExternalInvite(new CoopInviteDescriptor(
                CoopTransportMode.SteamP2pLobby,
                lobbyId: 109775249000222333UL,
                hostSteamId: 76561198000000999UL,
                appId: 480U));
            yield return null;
            Assert.That(fakeSteam.LastJoinRequestedLobbyId, Is.EqualTo(109775249000222333UL));
            Assert.That(coop.IsConnectingOrPending, Is.True);

            // Cancel pending connection cleanly returns to Solo
            CoopActionResult cancelRes = coop.CancelPendingConnection();
            Assert.That(cancelRes.Succeeded, Is.True);
            Assert.That(coop.IsConnectingOrPending, Is.False);
            Assert.That(coop.LobbyState.Role, Is.EqualTo(CoopSessionRole.Solo));

            // 2. Cold-launch +connect_lobby CLI argument queues and auto-joins on processing
            app.SteamRuntime.ParseCommandLineArgs(new[] { "ZSE.exe", "+connect_lobby", "109775249000444555" }, 480U);
            Assert.That(app.SteamRuntime.HasPendingColdLaunchInvite, Is.True);
            Assert.That(coop.TryProcessPendingColdLaunchInvite(), Is.True);
            Assert.That(app.SteamRuntime.HasPendingColdLaunchInvite, Is.False);
            Assert.That(fakeSteam.LastJoinRequestedLobbyId, Is.EqualTo(109775249000444555UL));
            Assert.That(coop.IsConnectingOrPending, Is.True);
            coop.CancelPendingConnection();

            // 3. Full lobby error resets cleanly to Solo with German feedback
            fakeSteam.NextJoinOverride = new CoopConnectionResult(false, CoopTransportMode.SteamP2pLobby, "LOBBY_FULL", "Steam-Lobby ist voll (maximal 4 Spieler).");
            coop.JoinByInviteToken("steam://joinlobby/480/109775249000777888");
            yield return null;
            Assert.That(coop.LobbyState.Role, Is.EqualTo(CoopSessionRole.Solo));
            Assert.That(coop.LastFeedbackIsWarning, Is.True);
            Assert.That(coop.LastFeedbackMessage, Does.Contain("voll"));

            // 4. Raid in progress error resets cleanly to Solo
            fakeSteam.NextJoinOverride = new CoopConnectionResult(false, CoopTransportMode.SteamP2pLobby, "RAID_IN_PROGRESS", "Der Trupp befindet sich bereits in einem laufenden Raid.");
            coop.JoinByInviteToken("steam://joinlobby/480/109775249000777889");
            yield return null;
            Assert.That(coop.LobbyState.Role, Is.EqualTo(CoopSessionRole.Solo));
            Assert.That(coop.LastFeedbackMessage, Does.Contain("Raid"));
            fakeSteam.NextJoinOverride = null;

            // 5. Friend lobby list discovery works
            fakeSteam.FakeFriendLobbies.Add(new CoopFriendLobbyInfo(
                109775249000999111UL,
                76561198000000999UL,
                "Elena",
                "sector_01_lindenstrasse",
                RaidTimeOfDayPreset.LateAutumnDay,
                currentPlayers: 1,
                maxPlayers: 4,
                inRaid: false));
            coop.RefreshFriendLobbies();
            Assert.That(coop.DiscoveredFriendLobbies.Count, Is.EqualTo(1));
            Assert.That(coop.DiscoveredFriendLobbies[0].HostPersonaName, Is.EqualTo("Elena"));

            // 6. Steam goes offline -> automatic LAN fallback works with zero errors
            fakeSteam.Available = false;
            fakeSteam.RaiseStatusChanged();
            Assert.That(coop.PreferredTransportMode, Is.EqualTo(CoopTransportMode.DirectIp));
            Assert.That(coop.SetPreferredTransportMode(CoopTransportMode.SteamP2pLobby).Succeeded, Is.False);
            Assert.That(coop.StartHostLobby(7789).Succeeded, Is.True);
            yield return null;
            Assert.That(coop.ActiveInviteToken, Is.EqualTo("zse-lan://127.0.0.1:7789"));
            Assert.That(coop.StopCoopSession().Succeeded, Is.True);
        }

        [Test]
        public void SteamNetworkingSocketsTransport_MapsDeliveryAndMtuSafely_AndStaysIdleUntilStarted()
        {
            Assert.That(SteamNetworkingSocketsTransport.MapDeliveryToSteamSendFlags(NetworkDelivery.Unreliable, 256), Is.EqualTo(1));
            Assert.That(SteamNetworkingSocketsTransport.MapDeliveryToSteamSendFlags(NetworkDelivery.Unreliable, 1400), Is.EqualTo(9),
                "Oversized unreliable packets must auto-promote to reliable to avoid Valve SDR MTU drops.");
            Assert.That(SteamNetworkingSocketsTransport.MapDeliveryToSteamSendFlags(NetworkDelivery.ReliableSequenced, 64), Is.EqualTo(9));
            Assert.That(SteamNetworkingSocketsTransport.MapDeliveryToSteamSendFlags(NetworkDelivery.ReliableFragmentedSequenced, 32768), Is.EqualTo(9));

            var go = new GameObject("IdleSteamTransportTest");
            try
            {
                SteamNetworkingSocketsTransport transport = go.AddComponent<SteamNetworkingSocketsTransport>();
                transport.Initialize(null);
                Assert.That(transport.IsServerRunning, Is.False);
                Assert.That(transport.IsClientRunning, Is.False);
                Assert.That(transport.ServerClientId, Is.EqualTo(0UL));
                Assert.That(transport.PollEvent(out _, out _, out _), Is.EqualTo(NetworkEvent.Nothing));

                // Without an initialized SteamRuntimeManager, StartServer/StartClient must safely refuse without native crash.
                transport.ConfigureClientTarget(76561198000000999UL);
                Assert.That(transport.StartServer(), Is.False);
                Assert.That(transport.StartClient(), Is.False);
                Assert.That(transport.IsServerRunning, Is.False);
                Assert.That(transport.IsClientRunning, Is.False);

                transport.Shutdown();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [UnityTest]
        public IEnumerator MidRaidDisconnectRecovery_SameFrameHostRestart_AndHotInviteFromMainMenu_WorkCleanly()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "zse_steam_edge_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);

            yield return LoadSceneAsync(HubScenePath);

            ZseGameApp app = ZseGameApp.Instance ?? UnityEngine.Object.FindAnyObjectByType<ZseGameApp>();
            HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            Assert.That(app, Is.Not.Null);
            Assert.That(ui, Is.Not.Null);

            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("EDGE_TESTER");
            yield return null;

            CoopSessionController coop = app.EnsureCoopSession();
            var fakeSteam = new FakeSteamCoopTransportBackend { Available = true, RelayReady = true, AppId = 480U };
            coop.InjectSteamBackendForTests(fakeSteam, selectIfAvailable: true);

            // 1. Hot external Steam invite while Main Menu is visible must hide Main Menu and switch to CO-OP tab
            ui.SetMainMenuVisible(true);
            yield return null;
            Assert.That(ui.IsMainMenuVisible, Is.True);

            fakeSteam.SimulateExternalInvite(new CoopInviteDescriptor(
                CoopTransportMode.SteamP2pLobby,
                lobbyId: 109775249000888777UL,
                hostSteamId: 76561198000000888UL,
                appId: 480U));
            yield return null;

            Assert.That(ui.IsMainMenuVisible, Is.False, "Hot Steam invite must hide Main Menu overlay.");
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Coop), "Hot Steam invite must route directly to CO-OP tab.");
            Assert.That(coop.IsConnectingOrPending, Is.True);
            coop.CancelPendingConnection();
            yield return null;

            // 2. Same-frame Stop + StartHost must preserve NetworkManager.Singleton after deferred Destroy()
            Assert.That(coop.StartSteamHostLobby().Succeeded, Is.True);
            Assert.That(coop.IsHostListening, Is.True);
            coop.StopCoopSession();
            Assert.That(coop.StartSteamHostLobby().Succeeded, Is.True);
            yield return null;
            yield return null;
            Assert.That(NetworkManager.Singleton, Is.Not.Null, "NetworkManager.Singleton must survive same-frame Stop+Restart.");
            Assert.That(NetworkManager.Singleton, Is.EqualTo(coop.ActiveNetworkManager));
            Assert.That(coop.IsHostListening, Is.True);
            coop.StopCoopSession();
            yield return null;

            // 3. Unexpected mid-raid return to Hub (e.g. client losing host mid-raid) must abort raid safely & unlock Hub
            int firearmsBefore = app.Session.Profile.Stash.GetCount(app.ItemsConfig.FirearmWeaponId);
            int antidoteBefore = app.Session.Profile.Stash.GetCount(app.ItemsConfig.AntidoteItemId);
            Assert.That(app.DeployToSelectedSector(loadScene: false), Is.True);
            Assert.That(app.Session.Phase, Is.EqualTo(GameLoopPhase.InRaid));
            Assert.That(app.CanEditLocalHubProfile, Is.False);

            app.ReturnToHubBunker(loadScene: false);
            Assert.That(app.Session.Phase, Is.EqualTo(GameLoopPhase.Hub), "ReturnToHubBunker must safely abort InRaid phase.");
            Assert.That(app.CanEditLocalHubProfile, Is.True, "Hub editing must be unlocked after mid-raid abort.");
            Assert.That(app.Session.Profile.Stash.GetCount(app.ItemsConfig.FirearmWeaponId), Is.EqualTo(firearmsBefore));
            Assert.That(app.Session.Profile.Stash.GetCount(app.ItemsConfig.AntidoteItemId), Is.EqualTo(antidoteBefore));

            // 4. Steam Client returning from Raid to Hub must immediately restore Hub Rich Presence
            const ulong clientLobbyId = 109775249000666777UL;
            const ulong hostSteamId = 76561198000000888UL;
            coop.LobbyState.BeginClientConnecting(
                CoopLobbyState.DefaultAddress,
                CoopLobbyState.DefaultPort,
                pendingLocalClientId: 2UL,
                coop.BuildLocalJoinRequest(),
                CoopTransportMode.SteamP2pLobby,
                lobbyId: clientLobbyId,
                hostSteamId: hostSteamId,
                appId: 480U);
            coop.LobbyState.ApplyHostSnapshotAsClient(
                localClientId: 2UL,
                hostClientId: 0UL,
                sectorId: "sector_01_lindenstrasse",
                timeOfDay: RaidTimeOfDayPreset.LateAutumnDay,
                isRaidInProgress: true,
                replicatedSlots: new[]
                {
                    new CoopLobbyMember(0, 0UL, true, new CoopJoinRequest("Host", 2, 500, 1, "Pistole", false), true),
                    new CoopLobbyMember(1, 2UL, false, coop.BuildLocalJoinRequest(), true)
                });
            fakeSteam.SetRichPresence("Im Einsatz (2/4)", 0UL, 2, 4);
            Assert.That(coop.LobbyState.IsClient, Is.True);
            Assert.That(coop.LobbyState.IsRaidInProgress, Is.True);

            coop.NotifyReturnedToHub();
            Assert.That(coop.LobbyState.IsRaidInProgress, Is.False);
            Assert.That(fakeSteam.LastRichPresenceLobbyId, Is.EqualTo(clientLobbyId),
                "Client NotifyReturnedToHub must restore Steam Rich Presence lobby joinability.");
            Assert.That(fakeSteam.LastRichPresenceStatus, Does.Contain("In der Bunker-Lobby"));

            // 5. NGO Scene transition back to Hub_Bunker for a Co-op Client (without StartInHubOnNextLoad set)
            //    must hide Main Menu, open the CO-OP tab directly, unlock Hub editing, and restore Client Rich Presence.
            coop.LobbyState.ApplyHostSnapshotAsClient(
                localClientId: 2UL,
                hostClientId: 0UL,
                sectorId: "sector_01_lindenstrasse",
                timeOfDay: RaidTimeOfDayPreset.LateAutumnDay,
                isRaidInProgress: true,
                replicatedSlots: new[]
                {
                    new CoopLobbyMember(0, 0UL, true, new CoopJoinRequest("Host", 2, 500, 1, "Pistole", false), true),
                    new CoopLobbyMember(1, 2UL, false, coop.BuildLocalJoinRequest(), true)
                });
            fakeSteam.SetRichPresence("Im Einsatz (2/4)", 0UL, 2, 4);
            Assert.That(app.Session.TryStartRaid(app.SelectedLoadout), Is.True);
            Assert.That(app.CanEditLocalHubProfile, Is.False);
            app.ConsumeStartInHubFlag();
            Assert.That(app.StartInHubOnNextLoad, Is.False);

            yield return LoadSceneAsync(HubScenePath);

            HubBunkerUiController reloadedUi = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            Assert.That(reloadedUi, Is.Not.Null);
            Assert.That(reloadedUi.IsMainMenuVisible, Is.False,
                "Co-op Client returning to Hub_Bunker via NGO SceneManager must NOT be dumped onto Main Menu.");
            Assert.That(reloadedUi.ActiveTab, Is.EqualTo(HubBunkerTab.Coop),
                "Co-op Client returning to Hub_Bunker must land directly on the CO-OP tab.");
            Assert.That(app.CanEditLocalHubProfile, Is.True,
                "Client local session phase must unlock back to Hub on Hub_Bunker load.");
            Assert.That(fakeSteam.LastRichPresenceLobbyId, Is.EqualTo(clientLobbyId),
                "Hub_Bunker load must restore Client Steam Rich Presence lobby joinability.");

            coop.StopCoopSession();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Issue248_LeftoverSceneNetworkManagerWithDefaultPrefabs_NormalizesConfigHashAndAcceptsFreshClient()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "zse_issue248_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);

            yield return LoadSceneAsync(HubScenePath);

            ZseGameApp app = ZseGameApp.Instance ?? UnityEngine.Object.FindAnyObjectByType<ZseGameApp>();
            Assert.That(app, Is.Not.Null);
            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("DRAKTON_HOST");
            yield return null;

            GameObject lobbyPrefab = Resources.Load<GameObject>("Network/CoopLobbyNetworkState");
            Assert.That(lobbyPrefab, Is.Not.Null);
#if UNITY_EDITOR
            GameObject raidCorePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Project/Prefabs/Core/RaidCoreSystems.prefab");
            Assert.That(raidCorePrefab, Is.Not.Null);
#endif

            // Simulate a leftover Map01..Map06 scene NetworkManager persisting in DontDestroyOnLoad after a solo raid,
            // carrying DefaultNetworkPrefabs (RaidCoreSystems + CoopLobbyNetworkState) and drifted config values.
            var leftoverGo = new GameObject("NetworkManager");
            GameObject clientGo = null;
            CoopSessionController coop = app.EnsureCoopSession();
            try
            {
                UnityEngine.Object.DontDestroyOnLoad(leftoverGo);
                var leftoverUtp = leftoverGo.AddComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
                leftoverUtp.SetConnectionData("127.0.0.1", 7794, "0.0.0.0");
                NetworkManager leftoverNm = leftoverGo.AddComponent<NetworkManager>();
                leftoverNm.SetSingleton();

                // Fresh-launch client reference config (only CoopLobbyNetworkState, canonical defaults)
                var refConfig = CoopSessionController.CreateCanonicalCoopNetworkConfig(leftoverUtp);
                refConfig.Prefabs.Add(new NetworkPrefab { Prefab = lobbyPrefab });
                ulong canonicalHash = refConfig.GetConfig(false);

#if UNITY_EDITOR
                var prefabsOnlyConfig = CoopSessionController.CreateCanonicalCoopNetworkConfig(leftoverUtp);
                prefabsOnlyConfig.Prefabs.Add(new NetworkPrefab { Prefab = lobbyPrefab });
                prefabsOnlyConfig.Prefabs.Add(new NetworkPrefab { Prefab = raidCorePrefab });
                Assert.That(prefabsOnlyConfig.GetConfig(false), Is.Not.EqualTo(canonicalHash),
                    "DefaultNetworkPrefabs (RaidCoreSystems + CoopLobbyNetworkState) must produce a different hash than CoopLobbyNetworkState alone.");
#endif

                leftoverNm.NetworkConfig = new NetworkConfig
                {
                    ProtocolVersion = 9,
                    NetworkTransport = leftoverUtp,
                    TickRate = 60,
                    ConnectionApproval = true,
                    ForceSamePrefabs = true,
                    EnableSceneManagement = false
                };
                leftoverNm.AddNetworkPrefab(lobbyPrefab);
#if UNITY_EDITOR
                leftoverNm.AddNetworkPrefab(raidCorePrefab);
#endif
                ulong dirtyHash = leftoverNm.NetworkConfig.GetConfig(false);
                Assert.That(dirtyHash, Is.Not.EqualTo(canonicalHash),
                    "Dirty leftover Raid NetworkConfig must differ from canonical Co-op config before normalization.");

                CoopActionResult hostRes = coop.StartDirectIpHostLobby(7794);
                yield return null;
                Assert.That(hostRes.Succeeded, Is.True, hostRes.MessageDe);
                Assert.That(coop.ActiveNetworkManager, Is.Not.Null);
                Assert.That(coop.ActiveNetworkManager.NetworkConfig.ConnectionApproval, Is.False);
                Assert.That(coop.ActiveNetworkManager.NetworkConfig.ProtocolVersion, Is.EqualTo(0));
                Assert.That(coop.ActiveNetworkManager.NetworkConfig.TickRate, Is.EqualTo(30U));
                Assert.That(coop.ActiveNetworkManager.NetworkConfig.ForceSamePrefabs, Is.True);
                Assert.That(coop.ActiveNetworkManager.NetworkConfig.EnableSceneManagement, Is.True);
                Assert.That(coop.ActiveNetworkManager.NetworkConfig.Prefabs.NetworkPrefabsLists.Count, Is.EqualTo(0));
                Assert.That(coop.ActiveNetworkManager.NetworkConfig.Prefabs.Prefabs.Count, Is.EqualTo(1));
                Assert.That(coop.ActiveNetworkManager.NetworkConfig.GetConfig(false), Is.EqualTo(canonicalHash),
                    "Reused leftover NetworkManager must match fresh-launch peer's canonical NetworkConfig hash.");

                // Connect a real second NGO client using the canonical Co-op config over loopback UDP.
                clientGo = new GameObject("FreshLaunchClientNm");
                var clientUtp = clientGo.AddComponent<Unity.Netcode.Transports.UTP.UnityTransport>();
                clientUtp.SetConnectionData("127.0.0.1", 7794);
                NetworkManager clientNm = clientGo.AddComponent<NetworkManager>();
                clientNm.NetworkConfig = CoopSessionController.CreateCanonicalCoopNetworkConfig(clientUtp);
                clientNm.AddNetworkPrefab(lobbyPrefab);
                Assert.That(clientNm.StartClient(), Is.True);

                float deadline = Time.realtimeSinceStartup + 5.0f;
                while (coop.LobbyState.MemberCount < 2 && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }

                Assert.That(coop.LobbyState.MemberCount, Is.EqualTo(2),
                    "Fresh client must complete handshake and join Host lobby even after Host reused a dirty scene NetworkManager. Feedback: " + coop.LastFeedbackMessage);
                Assert.That(coop.LastFeedbackMessage, Does.Not.Contain("Unbekannter Client getrennt"));

                clientNm.Shutdown(discardMessageQueue: true);
                yield return null;
                UnityEngine.Object.DestroyImmediate(clientGo);
                clientGo = null;

                // Same-frame Stop + Restart must skip shutting-down unowned leftover NetworkManager cleanly.
                Assert.That(coop.StopCoopSession().Succeeded, Is.True);
                Assert.That(coop.StartDirectIpHostLobby(7795).Succeeded, Is.True);
                yield return null;
                Assert.That(coop.IsHostListening, Is.True);
                Assert.That(coop.ActiveNetworkManager.NetworkConfig.GetConfig(false), Is.EqualTo(canonicalHash));
                coop.StopCoopSession();
                yield return null;
            }
            finally
            {
                if (clientGo != null)
                {
                    NetworkManager leftoverClientNm = clientGo.GetComponent<NetworkManager>();
                    if (leftoverClientNm != null && leftoverClientNm.IsListening)
                    {
                        leftoverClientNm.Shutdown(discardMessageQueue: true);
                    }

                    UnityEngine.Object.DestroyImmediate(clientGo);
                }

                if (coop != null && coop.LobbyState.IsLobbyActive)
                {
                    coop.StopCoopSession();
                }

                if (leftoverGo != null)
                {
                    UnityEngine.Object.DestroyImmediate(leftoverGo);
                }
            }
        }

        private static IEnumerator LoadSceneAsync(string scenePath)
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                scenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene("Hub_Bunker", LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;
        }
    }
}
