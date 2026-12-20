using System;
using System.Collections;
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
    /// Isolated UI Toolkit PlayMode test fixture for Hub Tab 8 (CO-OP):
    /// Kept strictly separate from LoadSceneAsync tests (RuntimeUITestFixture isolation rule).
    /// </summary>
    public sealed class Milestone37CoopHubUiPlayModeTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string HubBunkerUxmlPath = "Assets/_Project/UI/Hub/HubBunkerScreen.uxml";

        [UnityTest]
        public IEnumerator CoopTab_HostJoinValidationReadyToggleKickAndStop_WorkViaUIToolkit()
        {
            var camGo = new GameObject("M37CoopUiTestCam");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            var hubGo = new GameObject("M37CoopHubUiTest");
            hubGo.SetActive(false);
            PanelRenderer pr = hubGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            pr.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            pr.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HubBunkerUxmlPath);
            Assert.That(pr.panelSettings, Is.Not.Null);
            Assert.That(pr.visualTreeAsset, Is.Not.Null);
#endif
            HubBunkerUiController ui = hubGo.AddComponent<HubBunkerUiController>();
            hubGo.SetActive(true);
            pr.sortingOrder = 500;
            yield return null;

            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var sectorsCfg = SectorCatalogConfig.Default();
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord profile = catalog.CreateProfile("Philipp", itemsCfg, new DateTime(2026, 12, 15, 22, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(profile, itemsCfg);
            var lobby = new CoopLobbyState();

            bool deployFired = false;
            ui.CoopHostStartRequested += port =>
            {
                CoopActionResult res = lobby.StartHosting(
                    0UL,
                    new CoopJoinRequest(profile.DisplayName, 2, 650, 3, "Brechstange · 9mm Pistole", false),
                    ui.SelectedSectorId,
                    ui.TimeOfDayPreset,
                    "127.0.0.1",
                    port);
                ui.SetCoopFeedback(res.MessageDe, !res.Succeeded);
                ui.SetCoopLobbyState(lobby);
            };
            ui.CoopReadyToggleRequested += () =>
            {
                CoopLobbyMember me = lobby.FindMemberByClientId(lobby.LocalClientId);
                CoopActionResult res = lobby.TrySetReady(lobby.LocalClientId, me == null || !me.IsReady);
                ui.SetCoopFeedback(res.MessageDe, !res.Succeeded);
                ui.SetCoopLobbyState(lobby);
            };
            ui.CoopKickRequested += clientId =>
            {
                CoopActionResult res = lobby.TryKickMember(0UL, clientId);
                ui.SetCoopFeedback(res.MessageDe, !res.Succeeded);
                ui.SetCoopLobbyState(lobby);
            };
            ui.CoopStopSessionRequested += () =>
            {
                lobby.ResetToSolo();
                ui.SetCoopFeedback("Lobby beendet.", false);
                ui.SetCoopLobbyState(lobby);
            };
            ui.CoopDeployRequested += () => { deployFired = true; };

            ui.SetMainMenuVisible(false);
            ui.ApplyState(catalog, session, sectorsCfg, 200, coopLobbyState: lobby);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            // Switch to Tab 8 (CO-OP)
            ClickButton(rootVisualElement.Q<Button>("tab-coop"));
            simulate.FrameUpdate();
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Coop));

            Label modePill = rootVisualElement.Q<Label>("coop-mode-pill");
            Label countPill = rootVisualElement.Q<Label>("coop-player-count-pill");
            Assert.That(modePill.text, Does.Contain("SOLO"));
            Assert.That(countPill.text, Is.EqualTo("1 / 4 SPIELER"));

            // Attempt forbidden Port 7979 -> blocked with warning feedback
            TextField hostPortField = rootVisualElement.Q<TextField>("coop-host-port-input");
            hostPortField.value = "7979";
            ClickButton(rootVisualElement.Q<Button>("coop-host-start-button"));
            simulate.FrameUpdate();
            Assert.That(lobby.IsHost, Is.False);
            Assert.That(rootVisualElement.Q<Label>("coop-feedback-text").text, Does.Contain("7979"));

            // Valid Port 7777 -> Host Lobby active!
            hostPortField.value = "7777";
            ClickButton(rootVisualElement.Q<Button>("coop-host-start-button"));
            simulate.FrameUpdate();
            Assert.That(lobby.IsHost, Is.True);
            Assert.That(modePill.text, Does.Contain("HOST AKTIV"));
            Assert.That(rootVisualElement.Q<Button>("coop-session-stop-button").ClassListContains("hidden"), Is.False);

            // Simulate friend joining slot 1 -> Squad card appears, deploy blocked until friend is Ready
            lobby.TryAddClient(101UL, new CoopJoinRequest("Lukas", 3, 1100, 4, "9mm Pistole · 36 Schuss", false));
            ui.SetCoopLobbyState(lobby);
            simulate.FrameUpdate();

            Assert.That(countPill.text, Is.EqualTo("2 / 4 SPIELER"));
            Assert.That(rootVisualElement.Q<Label>("coop-member-name-1").text, Is.EqualTo("LUKAS"));
            Button deployBtn = rootVisualElement.Q<Button>("coop-deploy-button");
            Assert.That(deployBtn.enabledSelf, Is.False, "Deploy must stay disabled while teammate is not ready.");

            // Friend marks ready -> Deploy enabled!
            lobby.TrySetReady(101UL, true);
            ui.SetCoopLobbyState(lobby);
            simulate.FrameUpdate();
            Assert.That(deployBtn.enabledSelf, Is.True);

            // Click deploy -> fires event
            ClickButton(deployBtn);
            simulate.FrameUpdate();
            Assert.That(deployFired, Is.True);

            // Host kicks friend via live squad card button
            ClickButton(rootVisualElement.Q<Button>("coop-kick-btn-1"));
            simulate.FrameUpdate();
            Assert.That(lobby.MemberCount, Is.EqualTo(1));
            Assert.That(countPill.text, Is.EqualTo("1 / 4 SPIELER"));

            // Host toggles ready off and back on
            ClickButton(rootVisualElement.Q<Button>("coop-ready-toggle-button"));
            simulate.FrameUpdate();
            Assert.That(lobby.GetSlot(0).IsReady, Is.False);

            // Stop lobby -> back to Solo
            ClickButton(rootVisualElement.Q<Button>("coop-session-stop-button"));
            simulate.FrameUpdate();
            Assert.That(lobby.Role, Is.EqualTo(CoopSessionRole.Solo));
            Assert.That(modePill.text, Does.Contain("SOLO"));

            UnityEngine.Object.DestroyImmediate(hubGo);
            UnityEngine.Object.DestroyImmediate(camGo);
        }

        private void ClickButton(Button button)
        {
            Assert.That(button, Is.Not.Null);
            simulate.Click(button);
        }
    }
}
