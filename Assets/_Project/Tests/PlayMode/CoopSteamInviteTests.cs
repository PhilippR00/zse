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
    /// Regression tests for Issue #136:
    /// Online Steam Friends direct invite buttons (EINLADEN) &amp; Refresh button must remain enabled
    /// while hosting an active Steam lobby, disable cleanly when full/in-raid/connecting, dispatch
    /// CoopInviteSteamFriendRequested accurately, and avoid clipping friend subtitle labels.
    /// </summary>
    [TestFixture]
    public sealed class CoopSteamInviteTests : RuntimeUITestFixture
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

        [Test]
        public void SteamFriendInvitePolicies_EnableWhileHosting_AndGuardFullRaidConnectingAndInvalidId()
        {
            Assert.That(
                HubBunkerUiController.CanRefreshSteamFriendsStrip(
                    steamAvailable: true,
                    isSessionActive: true,
                    isHostingSteamLobby: true,
                    isConnecting: false),
                Is.True,
                "Refresh button must stay enabled while hosting a Steam lobby.");

            Assert.That(
                HubBunkerUiController.CanRefreshSteamFriendsStrip(
                    steamAvailable: true,
                    isSessionActive: true,
                    isHostingSteamLobby: false,
                    isConnecting: false),
                Is.False,
                "Refresh button stays disabled while connected as client to another host.");

            Assert.That(
                HubBunkerUiController.EvaluateSteamFriendInviteState(
                    steamAvailable: true,
                    isHostingSteamLobby: true,
                    isConnecting: false,
                    isRaidInProgress: false,
                    currentMemberCount: 1,
                    maxPlayers: CoopLobbyState.MaxPlayers,
                    friendSteamId: 76561198000000111UL,
                    out string openLabel),
                Is.True);
            Assert.That(openLabel, Is.EqualTo("EINLADEN"));

            Assert.That(
                HubBunkerUiController.EvaluateSteamFriendInviteState(
                    steamAvailable: true,
                    isHostingSteamLobby: true,
                    isConnecting: false,
                    isRaidInProgress: false,
                    currentMemberCount: 4,
                    maxPlayers: CoopLobbyState.MaxPlayers,
                    friendSteamId: 76561198000000111UL,
                    out string fullLabel),
                Is.False);
            Assert.That(fullLabel, Is.EqualTo("VOLL"));

            Assert.That(
                HubBunkerUiController.EvaluateSteamFriendInviteState(
                    steamAvailable: true,
                    isHostingSteamLobby: true,
                    isConnecting: false,
                    isRaidInProgress: true,
                    currentMemberCount: 1,
                    maxPlayers: CoopLobbyState.MaxPlayers,
                    friendSteamId: 76561198000000111UL,
                    out string raidLabel),
                Is.False);
            Assert.That(raidLabel, Is.EqualTo("IM RAID"));

            Assert.That(
                HubBunkerUiController.EvaluateSteamFriendInviteState(
                    steamAvailable: true,
                    isHostingSteamLobby: true,
                    isConnecting: true,
                    isRaidInProgress: false,
                    currentMemberCount: 1,
                    maxPlayers: CoopLobbyState.MaxPlayers,
                    friendSteamId: 76561198000000111UL,
                    out _),
                Is.False);

            Assert.That(
                HubBunkerUiController.EvaluateSteamFriendInviteState(
                    steamAvailable: true,
                    isHostingSteamLobby: true,
                    isConnecting: false,
                    isRaidInProgress: false,
                    currentMemberCount: 1,
                    maxPlayers: CoopLobbyState.MaxPlayers,
                    friendSteamId: 0UL,
                    out _),
                Is.False);
        }

        [UnityTest]
        public IEnumerator SteamHostOnlineFriends_InviteAndRefreshButtonsEnabled_DispatchInvite_AndDoNotClip()
        {
            _camGo = new GameObject("CoopSteamInviteCam");
            Camera cam = _camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            _hubGo = new GameObject("CoopSteamInviteHubUi");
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
            ProfileSaveRecord profile = catalog.CreateProfile("DRAKTON", itemsCfg, new DateTime(2026, 12, 25, 8, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(profile, itemsCfg);

            var lobby = new CoopLobbyState();
            lobby.StartHosting(
                0UL,
                new CoopJoinRequest("DRAKTON", 10, 22401, 14, "Feuerwehraxt", false),
                "sector_01_lindenstrasse",
                RaidTimeOfDayPreset.LateAutumnDay,
                transportMode: CoopTransportMode.SteamP2pLobby,
                lobbyId: 109775249000555111UL,
                hostSteamId: 76561198000000777UL,
                appId: 480U);

            var onlineFriends = new List<CoopSteamFriendInfo>
            {
                new CoopSteamFriendInfo(76561198000000101UL, "RUDOLPH_RUMMLER", isOnline: true, isInGame: true, isPlayingSameGame: true),
                new CoopSteamFriendInfo(76561198000000102UL, "GETREIDE", isOnline: true, isInGame: true, isPlayingSameGame: false),
                new CoopSteamFriendInfo(76561198000000103UL, "JON", isOnline: true, isInGame: false, isPlayingSameGame: false)
            };

            CoopSteamFriendInfo invitedFriend = default;
            int inviteClickCount = 0;
            bool refreshClicked = false;
            ui.CoopInviteSteamFriendRequested += f =>
            {
                inviteClickCount++;
                invitedFriend = f;
            };
            ui.CoopRefreshFriendLobbiesRequested += () => refreshClicked = true;

            ui.SetMainMenuVisible(false);
            ui.ApplyState(catalog, session, sectorsCfg, 200, coopLobbyState: lobby);
            ui.SelectTab(HubBunkerTab.Coop, notify: false);
            ui.SetCoopTransportStatus("STEAM-SERVER BEREIT · DRAKTON", steamAvailable: true);
            ui.SetCoopSteamPresentationState(
                CoopTransportMode.SteamP2pLobby,
                steamAvailable: true,
                relayReady: true,
                detailText: "Steam-Server bereit · Drakton (AppID 480) (Valve SDR verbunden)",
                activeInviteToken: lobby.ActiveInvite.ToInviteToken(),
                isConnectingOrPending: false,
                friendLobbies: Array.Empty<CoopFriendLobbyInfo>(),
                onlineSteamFriends: onlineFriends);
            yield return null;
            for (int i = 0; i < 4; i++) simulate.FrameUpdate();

            Assert.That(rootVisualElement.Q<Label>("coop-friends-count-pill").text, Is.EqualTo("3 FREUNDE ONLINE"));

            Button refreshBtn = rootVisualElement.Q<Button>("coop-friends-refresh-button");
            Assert.That(refreshBtn, Is.Not.Null);
            Assert.That(refreshBtn.enabledSelf, Is.True, "AKTUALISIEREN must remain enabled while hosting a Steam lobby.");
            Assert.That(refreshBtn.enabledInHierarchy, Is.True);
            simulate.Click(refreshBtn);
            yield return null;
            simulate.FrameUpdate();
            Assert.That(refreshClicked, Is.True);

            Button zseFriendInvite = rootVisualElement.Q<Button>("coop-steam-friend-invite-76561198000000101");
            Button otherGameInvite = rootVisualElement.Q<Button>("coop-steam-friend-invite-76561198000000102");
            Button onlineInvite = rootVisualElement.Q<Button>("coop-steam-friend-invite-76561198000000103");
            Assert.That(zseFriendInvite, Is.Not.Null);
            Assert.That(otherGameInvite, Is.Not.Null);
            Assert.That(onlineInvite, Is.Not.Null);

            Assert.That(zseFriendInvite.enabledSelf, Is.True, "EINLADEN must be enabled for friends playing ZSE.");
            Assert.That(otherGameInvite.enabledSelf, Is.True, "EINLADEN must be enabled for friends in another game.");
            Assert.That(onlineInvite.enabledSelf, Is.True, "EINLADEN must be enabled for online friends.");
            Assert.That(zseFriendInvite.text, Is.EqualTo("EINLADEN"));

            simulate.Click(zseFriendInvite);
            simulate.FrameUpdate();
            Assert.That(inviteClickCount, Is.EqualTo(1));
            Assert.That(invitedFriend.SteamId, Is.EqualTo(76561198000000101UL));
            Assert.That(invitedFriend.PersonaName, Is.EqualTo("RUDOLPH_RUMMLER"));

            // Geometry check: friend status subtitle ("IM SPIEL (ZSE)") must fit completely inside card & scroll viewport
            ScrollView scroll = rootVisualElement.Q<ScrollView>("coop-friends-scroll");
            VisualElement card = rootVisualElement.Q("coop-steam-friend-card-76561198000000101");
            Label subLabel = card.Q<Label>(className: "coop-friend-sub");
            Assert.That(subLabel, Is.Not.Null);
            Assert.That(subLabel.text, Is.EqualTo("IM SPIEL (ZSE)"));
            Assert.That(subLabel.worldBound.yMax, Is.LessThanOrEqualTo(card.worldBound.yMax + 0.5f),
                "Friend subtitle must not clip past the bottom of its card.");
            Assert.That(card.worldBound.yMax, Is.LessThanOrEqualTo(scroll.contentViewport.worldBound.yMax + 0.5f),
                "Friend card must not clip vertically inside coop-friends-scroll viewport.");

            // Lobby full (4/4) -> EINLADEN buttons switch to VOLL and disable
            lobby.TryAddClient(1UL, new CoopJoinRequest("M1", 1, 0, 0, "Pistole", false));
            lobby.TryAddClient(2UL, new CoopJoinRequest("M2", 1, 0, 0, "Pistole", false));
            lobby.TryAddClient(3UL, new CoopJoinRequest("M3", 1, 0, 0, "Pistole", false));
            ui.SetCoopLobbyState(lobby);
            simulate.FrameUpdate();

            Button fullBtn = rootVisualElement.Q<Button>("coop-steam-friend-invite-76561198000000101");
            Assert.That(fullBtn.enabledSelf, Is.False);
            Assert.That(fullBtn.text, Is.EqualTo("VOLL"));
        }
    }
}
