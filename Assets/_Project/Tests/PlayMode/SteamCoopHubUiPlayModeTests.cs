using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.UIElements.TestFramework;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Isolated UI Toolkit PlayMode test fixture for the upgraded Steam SDR Hub CO-OP Tab.
    /// Strictly separated from LoadSceneAsync tests per RuntimeUITestFixture isolation rule.
    /// </summary>
    [TestFixture]
    public sealed class SteamCoopHubUiPlayModeTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string HubBunkerUxmlPath = "Assets/_Project/UI/Hub/HubBunkerScreen.uxml";

        private GameObject _camGo;
        private GameObject _hubGo;

        [TearDown]
        public void Cleanup()
        {
            if (_hubGo != null)
            {
                UnityEngine.Object.DestroyImmediate(_hubGo);
                _hubGo = null;
            }

            if (_camGo != null)
            {
                UnityEngine.Object.DestroyImmediate(_camGo);
                _camGo = null;
            }
        }

        [UnityTest]
        public IEnumerator SteamCoopTab_TransportSwitch_InviteCopy_FriendLobbies_AndCancelConnecting_WorkViaUITK()
        {
            _camGo = new GameObject("SteamCoopUiCam");
            Camera cam = _camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            _hubGo = new GameObject("SteamCoopHubUi");
            _hubGo.SetActive(false);
            PanelRenderer pr = _hubGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            pr.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            pr.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HubBunkerUxmlPath);
            Assert.That(pr.panelSettings, Is.Not.Null);
            Assert.That(pr.visualTreeAsset, Is.Not.Null);
#endif
            HubBunkerUiController ui = _hubGo.AddComponent<HubBunkerUiController>();
            _hubGo.SetActive(true);
            yield return null;

            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var sectorsCfg = SectorCatalogConfig.Default();
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord profile = catalog.CreateProfile("Philipp", itemsCfg, new DateTime(2026, 12, 16, 16, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(profile, itemsCfg);
            var lobby = new CoopLobbyState();

            CoopTransportMode? selectedTransport = null;
            bool inviteClicked = false;
            bool copyClicked = false;
            bool refreshClicked = false;
            bool cancelClicked = false;
            ulong joinedFriendLobbyId = 0UL;
            bool directIpJoinClicked = false;
            string tokenJoinSubmitted = string.Empty;

            ui.CoopTransportModeSelected += mode => selectedTransport = mode;
            ui.CoopInviteRequested += () => inviteClicked = true;
            ui.CoopCopyInviteTokenRequested += () => copyClicked = true;
            ui.CoopRefreshFriendLobbiesRequested += () => refreshClicked = true;
            ui.CoopJoinFriendLobbyRequested += info => joinedFriendLobbyId = info.LobbyId;
            ui.CoopCancelConnectRequested += () => cancelClicked = true;
            ui.CoopJoinRequested += (_, _) => directIpJoinClicked = true;
            ui.CoopJoinByTokenRequested += tok => tokenJoinSubmitted = tok;

            var friendLobbies = new List<CoopFriendLobbyInfo>
            {
                new CoopFriendLobbyInfo(
                    109775249000111222UL,
                    76561198000000111UL,
                    "Lukas",
                    "sector_01_lindenstrasse",
                    RaidTimeOfDayPreset.LateAutumnDay,
                    currentPlayers: 1,
                    maxPlayers: 4,
                    inRaid: false),
                new CoopFriendLobbyInfo(
                    109775249000111333UL,
                    76561198000000222UL,
                    "Mara",
                    "sector_02_altstadt",
                    RaidTimeOfDayPreset.QuarantineNight,
                    currentPlayers: 2,
                    maxPlayers: 4,
                    inRaid: true)
            };

            ui.SetMainMenuVisible(false);
            ui.ApplyState(catalog, session, sectorsCfg, 200, coopLobbyState: lobby);
            ui.SelectTab(HubBunkerTab.Coop, notify: false);
            ui.SetCoopTransportStatus("STEAM-SERVER BEREIT · Philipp", steamAvailable: true);
            ui.SetCoopSteamPresentationState(
                CoopTransportMode.SteamP2pLobby,
                steamAvailable: true,
                relayReady: true,
                detailText: "Steam-Server bereit · Philipp (AppID 480) (Valve SDR verbunden)",
                activeInviteToken: string.Empty,
                isConnectingOrPending: false,
                friendLobbies: friendLobbies);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            // Steam-Ready pills, hidden port input, and cleared 127.0.0.1 default in Steam mode
            Assert.That(rootVisualElement.Q<Label>("coop-transport-pill").text, Is.EqualTo("STEAM-SERVER BEREIT · PHILIPP"));
            Assert.That(rootVisualElement.Q<Label>("coop-relay-pill").text, Is.EqualTo("VALVE SDR VERBUNDEN"));
            Assert.That(rootVisualElement.Q("coop-host-port-group").ClassListContains("hidden"), Is.True);
            Assert.That(rootVisualElement.Q<Button>("coop-host-start-button").text, Is.EqualTo("STEAM-LOBBY HOSTEN"));
            Assert.That(rootVisualElement.Q<Label>("coop-friends-count-pill").text, Is.EqualTo("1 OFFEN · 2 AKTIV"));

            TextField joinInput = rootVisualElement.Q<TextField>("coop-join-ip-input");
            Assert.That(joinInput.value, Is.EqualTo(string.Empty), "Steam mode INVITE-LINK input must not show 127.0.0.1.");

            // Clicking Join with empty input in Steam mode warns instead of silently falling back to Direct-IP
            simulate.Click(rootVisualElement.Q<Button>("coop-join-button"));
            simulate.FrameUpdate();
            Assert.That(directIpJoinClicked, Is.False);
            Assert.That(rootVisualElement.Q<Label>("coop-feedback-text").text, Does.Contain("Steam-Einladungs-Link"));

            // Clicking Join with invalid non-link garbage in Steam mode warns instead of falling back to Direct-IP
            joinInput.value = "not-a-valid-steam-link";
            simulate.Click(rootVisualElement.Q<Button>("coop-join-button"));
            simulate.FrameUpdate();
            Assert.That(directIpJoinClicked, Is.False, "Invalid text in Steam mode must not silently trigger Direct-IP join.");
            Assert.That(rootVisualElement.Q<Label>("coop-feedback-text").text, Does.Contain("Ungültiger Steam-Einladungs-Link"));

            // Pasting a raw numeric Steam Lobby ID routes through token join
            joinInput.value = "109775249000555999";
            simulate.Click(rootVisualElement.Q<Button>("coop-join-button"));
            simulate.FrameUpdate();
            Assert.That(tokenJoinSubmitted, Is.EqualTo("zse-steam://109775249000555999"));
            joinInput.value = string.Empty;

            // Transport toggle emits DirectIp & SteamP2pLobby
            simulate.Click(rootVisualElement.Q<Button>("coop-transport-lan-btn"));
            simulate.FrameUpdate();
            Assert.That(selectedTransport, Is.EqualTo(CoopTransportMode.DirectIp));

            simulate.Click(rootVisualElement.Q<Button>("coop-transport-steam-btn"));
            simulate.FrameUpdate();
            Assert.That(selectedTransport, Is.EqualTo(CoopTransportMode.SteamP2pLobby));

            // Refresh friends & join open friend lobby (while in-raid friend lobby button is disabled)
            simulate.Click(rootVisualElement.Q<Button>("coop-friends-refresh-button"));
            simulate.FrameUpdate();
            Assert.That(refreshClicked, Is.True);

            Button lukasJoinBtn = rootVisualElement.Q<Button>("coop-friend-join-109775249000111222");
            Button maraJoinBtn = rootVisualElement.Q<Button>("coop-friend-join-109775249000111333");
            Assert.That(lukasJoinBtn, Is.Not.Null);
            Assert.That(lukasJoinBtn.enabledSelf, Is.True);
            Assert.That(maraJoinBtn, Is.Not.Null);
            Assert.That(maraJoinBtn.enabledSelf, Is.False, "In-raid friend lobby join button must be disabled.");

            simulate.Click(lukasJoinBtn);
            simulate.FrameUpdate();
            Assert.That(joinedFriendLobbyId, Is.EqualTo(109775249000111222UL));

            // Active Steam Host -> Invite Overlay & Copy Link enabled
            lobby.StartHosting(
                0UL,
                new CoopJoinRequest("Philipp", 2, 500, 2, "9mm Pistole", false),
                "sector_01_lindenstrasse",
                RaidTimeOfDayPreset.LateAutumnDay,
                transportMode: CoopTransportMode.SteamP2pLobby,
                lobbyId: 109775249000555111UL,
                hostSteamId: 76561198000000777UL,
                appId: 480U);
            ui.SetCoopLobbyState(lobby);
            ui.SetCoopSteamPresentationState(
                CoopTransportMode.SteamP2pLobby,
                steamAvailable: true,
                relayReady: true,
                detailText: "Steam-Server bereit",
                activeInviteToken: lobby.ActiveInvite.ToInviteToken(),
                isConnectingOrPending: false,
                friendLobbies: friendLobbies);
            simulate.FrameUpdate();

            Button inviteBtn = rootVisualElement.Q<Button>("coop-invite-button");
            Button copyBtn = rootVisualElement.Q<Button>("coop-copy-token-button");
            Assert.That(inviteBtn.enabledSelf, Is.True);
            Assert.That(copyBtn.enabledSelf, Is.True);
            simulate.Click(inviteBtn);
            simulate.Click(copyBtn);
            simulate.FrameUpdate();
            Assert.That(inviteClicked, Is.True);
            Assert.That(copyClicked, Is.True);

            // Connecting state displays connecting strip & cancel button
            lobby.ResetToSolo();
            ui.SetCoopLobbyState(lobby);
            ui.SetCoopSteamPresentationState(
                CoopTransportMode.SteamP2pLobby,
                steamAvailable: true,
                relayReady: true,
                detailText: "Steam-Server bereit",
                activeInviteToken: string.Empty,
                isConnectingOrPending: true,
                friendLobbies: friendLobbies);
            simulate.FrameUpdate();

            VisualElement connectingStrip = rootVisualElement.Q("coop-connecting-strip");
            Button cancelBtn = rootVisualElement.Q<Button>("coop-cancel-connect-button");
            Assert.That(connectingStrip.ClassListContains("hidden"), Is.False);
            Assert.That(rootVisualElement.Q<Label>("coop-connecting-label").text, Does.Contain("STEAM-SERVER"));
            simulate.Click(cancelBtn);
            simulate.FrameUpdate();
            Assert.That(cancelClicked, Is.True);
        }
    }
}
