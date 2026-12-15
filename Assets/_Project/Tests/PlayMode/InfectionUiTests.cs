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
        private const string HubUxmlPath = "Assets/_Project/UI/Hub/HubAndSummaryOverlay.uxml";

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
            Assert.That(controller.CurrentInfectionCountdownText, Is.EqualTo("02:00"));
            Assert.That(antidoteBtn.enabledSelf, Is.True);

            simulate.Click(antidoteBtn);
            simulate.FrameUpdate();

            Assert.That(curedViaClick, Is.True);
            Assert.That(infection.IsInfected, Is.False);
            Assert.That(controller.IsInfectionAlertVisible, Is.False);

            Object.Destroy(hudGo);
            Object.Destroy(camGo);
        }

        [UnityTest]
        public IEnumerator HubOverlay_AfterInfectedExtraction_ShowsQuarantineBannerAndTreatmentButton()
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
            panelRenderer.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HubUxmlPath);
#endif
            HubOverlayController controller = hubGo.AddComponent<HubOverlayController>();
            hubGo.SetActive(true);
            yield return null;

            SetPanelRenderer(panelRenderer);
            simulate.FrameUpdate();

            var session = new HubRaidSession(ItemsAndLoadoutsConfig.Default());
            var infCfg = InfectionConfig.Default();
            Assert.That(session.TryStartRaid(new LoadoutSelection(true, true, 24, putAntidoteInSecureContainer: false)), Is.True);
            Assert.That(session.CompleteExtraction(isInfected: true, raidDurationSeconds: 50.0, kills: 1), Is.True);
            Assert.That(session.ReturnToHub(), Is.True);

            controller.ApplySessionState(session, infCfg.HubTreatmentCostCredits);
            controller.HubTreatmentRequested += () =>
            {
                Assert.That(session.TryPayHubTreatment(infCfg.HubTreatmentCostCredits), Is.True);
                controller.ApplySessionState(session, infCfg.HubTreatmentCostCredits);
            };

            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            VisualElement banner = rootVisualElement.Q("hub-infection-banner");
            Button treatBtn = rootVisualElement.Q<Button>("hub-treat-button");
            Button startBtn = rootVisualElement.Q<Button>("start-raid-button");

            Assert.That(banner.ClassListContains("hidden"), Is.False, "Hub infection banner should be visible.");
            Assert.That(startBtn.enabledSelf, Is.False, "RAID STARTEN must be disabled while infected in Hub.");
            Assert.That(treatBtn.enabledSelf, Is.True);

            int creditsBefore = session.Profile.Credits;
            simulate.Click(treatBtn);
            simulate.FrameUpdate();

            Assert.That(session.Profile.IsInfectedInHub, Is.False);
            Assert.That(session.Profile.Credits, Is.EqualTo(creditsBefore - infCfg.HubTreatmentCostCredits));
            Assert.That(banner.ClassListContains("hidden"), Is.True);
            Assert.That(startBtn.enabledSelf, Is.True);

            Object.Destroy(hubGo);
            Object.Destroy(camGo);
        }
    }
}
