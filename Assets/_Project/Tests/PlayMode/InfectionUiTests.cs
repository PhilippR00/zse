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
    public sealed class InfectionUiTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string RaidHudUxmlPath = "Assets/_Project/UI/HUD/RaidHud.uxml";
        private const string HubBunkerUxmlPath = "Assets/_Project/UI/Hub/HubBunkerScreen.uxml";

        [UnityTest]
        public IEnumerator RaidHud_ShowsInfectionCountdown_AndAntidoteButtonClickCuresInfection()
        {
            var camGo = new GameObject("InfectionHudUiCamera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            var hudGo = new GameObject("InfectionHudTest");
            hudGo.SetActive(false);

            PanelRenderer panelRenderer = hudGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            panelRenderer.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            panelRenderer.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(RaidHudUxmlPath);
#endif
            RaidHudController controller = hudGo.AddComponent<RaidHudController>();
            hudGo.SetActive(true);
            yield return null;

            SetPanelRenderer(panelRenderer);
            simulate.FrameUpdate();

            var session = new HubRaidSession(ItemsAndLoadoutsConfig.Default());
            Assert.That(session.TryStartRaid(session.Config.CreateDefaultLoadoutSelection()), Is.True);
            var infection = new InfectionState(InfectionConfig.Default());
            infection.ForceInfect();

            controller.SetHudVisible(true);
            controller.SetInfectionBanner(true, infection.RemainingSeconds, availableAntidotes: 1, isCritical: false);

            bool curedViaClick = false;
            controller.UseAntidoteRequested += () =>
            {
                if (infection.TryUseAntidote(session))
                {
                    curedViaClick = true;
                    controller.SetInfectionBanner(false, 0.0, availableAntidotes: 0, isCritical: false);
                }
            };

            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            VisualElement alertCard = rootVisualElement.Q("infection-alert-card");
            Button antidoteBtn = rootVisualElement.Q<Button>("use-antidote-button");
            Assert.That(controller.IsInfectionAlertVisible, Is.True);
            Assert.That(alertCard.layout.width, Is.GreaterThan(0f));
            Assert.That(controller.CurrentInfectionCountdownText, Is.EqualTo("07:00"));
            Assert.That(antidoteBtn.enabledSelf, Is.True);

            simulate.Click(antidoteBtn);
            simulate.FrameUpdate();

            Assert.That(curedViaClick, Is.True);
            Assert.That(infection.IsInfected, Is.False);
            Assert.That(controller.IsInfectionAlertVisible, Is.False);

            UnityEngine.Object.Destroy(hudGo);
            UnityEngine.Object.Destroy(camGo);
        }

        [UnityTest]
        public IEnumerator HubBunkerUi_AfterInfectedExtraction_ShowsQuarantineBannerAndTreatmentButton()
        {
            var camGo = new GameObject("HubInfectCamera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            var hubGo = new GameObject("HubInfectTest");
            hubGo.SetActive(false);

            PanelRenderer panelRenderer = hubGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            panelRenderer.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            panelRenderer.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HubBunkerUxmlPath);
#endif
            HubBunkerUiController controller = hubGo.AddComponent<HubBunkerUiController>();
            hubGo.SetActive(true);
            yield return null;

            SetPanelRenderer(panelRenderer);
            simulate.FrameUpdate();

            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var sectorsCfg = SectorCatalogConfig.Default();
            var tradersCfg = TraderCatalogConfig.Default();
            var bunkerCfg = BunkerAndCraftingConfig.Default();
            var infCfg = InfectionConfig.Default();

            var catalog = new ProfileCatalogState();
            ProfileSaveRecord rec = catalog.CreateProfile("InfectTester", itemsCfg, new DateTime(2026, 12, 15, 20, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(rec, itemsCfg);

            Assert.That(session.TryStartRaid(new LoadoutSelection(true, true, 24, putAntidoteInSecureContainer: false)), Is.True);
            Assert.That(session.CompleteExtraction(isInfected: true, raidDurationSeconds: 50.0, kills: 1), Is.True);
            Assert.That(session.ReturnToHub(), Is.True);

            void RefreshUi()
            {
                catalog.UpdateProfileFromSession(
                    rec.ProfileId,
                    session,
                    itemsCfg.CreateDefaultLoadoutSelection(),
                    controller.SelectedSectorId,
                    RaidTimeOfDayPreset.LateAutumnDay,
                    DateTime.UtcNow);
                controller.ApplyState(catalog, session, sectorsCfg, infCfg.HubTreatmentCostCredits, tradersCfg, bunkerCfg);
            }

            controller.HubTreatmentRequested += () =>
            {
                Assert.That(session.TryPayHubTreatment(infCfg.HubTreatmentCostCredits), Is.True);
                RefreshUi();
            };

            controller.SetMainMenuVisible(false);
            controller.SelectTab(HubBunkerTab.Deploy, notify: false);
            RefreshUi();
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            Button startBtn = rootVisualElement.Q<Button>("deploy-start-raid-button");
            Assert.That(startBtn, Is.Not.Null);
            Assert.That(startBtn.enabledSelf, Is.False, "EINSATZ STARTEN must be disabled while infected in Hub.");

            controller.SelectTab(HubBunkerTab.Loadout, notify: false);
            RefreshUi();
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            VisualElement banner = rootVisualElement.Q("hub-infection-banner");
            Button treatBtn = rootVisualElement.Q<Button>("hub-treat-button");
            Assert.That(banner, Is.Not.Null);
            Assert.That(treatBtn, Is.Not.Null);
            Assert.That(banner.ClassListContains("hidden"), Is.False, "Hub Bunker infection banner should be visible.");
            Assert.That(treatBtn.enabledSelf, Is.True);

            int creditsBefore = session.Profile.Credits;
            simulate.Click(treatBtn);
            simulate.FrameUpdate();

            Assert.That(session.Profile.IsInfectedInHub, Is.False);
            Assert.That(session.Profile.Credits, Is.EqualTo(creditsBefore - infCfg.HubTreatmentCostCredits));
            Assert.That(banner.ClassListContains("hidden"), Is.True);

            controller.SelectTab(HubBunkerTab.Deploy, notify: false);
            RefreshUi();
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(startBtn.enabledSelf, Is.True);

            UnityEngine.Object.Destroy(hubGo);
            UnityEngine.Object.Destroy(camGo);
        }
    }
}
