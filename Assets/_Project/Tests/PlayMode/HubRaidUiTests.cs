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
    public sealed class HubRaidUiTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string HubUxmlPath = "Assets/_Project/UI/Hub/HubAndSummaryOverlay.uxml";

        [UnityTest]
        public IEnumerator HubOverlay_FullExtractionAndDeathLoop_UpdatesStashSecureContainerAndXp()
        {
            var camGo = new GameObject("HubUiTestCamera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            var overlayGo = new GameObject("HubOverlayTest");
            overlayGo.SetActive(false);

            PanelRenderer panelRenderer = overlayGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            panelRenderer.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            panelRenderer.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HubUxmlPath);
            Assert.That(panelRenderer.panelSettings, Is.Not.Null);
            Assert.That(panelRenderer.visualTreeAsset, Is.Not.Null);
#endif
            HubOverlayController controller = overlayGo.AddComponent<HubOverlayController>();
            overlayGo.SetActive(true);
            yield return null;

            SetPanelRenderer(panelRenderer);
            simulate.FrameUpdate();

            var session = new HubRaidSession(ItemsAndLoadoutsConfig.Default());
            controller.SetSelectedLoadout(session.Config.CreateDefaultLoadoutSelection());
            controller.ApplySessionState(session);

            controller.StartRaidRequested += loadout =>
            {
                Assert.That(session.TryStartRaid(loadout), Is.True);
                controller.ApplySessionState(session);
            };
            controller.ReturnToHubRequested += () =>
            {
                Assert.That(session.ReturnToHub(), Is.True);
                controller.ApplySessionState(session);
            };

            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            // 1) Hub visible with valid layout & initial values
            VisualElement hubCard = rootVisualElement.Q("hub-card");
            Label creditsLabel = rootVisualElement.Q<Label>("hub-credits-value");
            Label xpLabel = rootVisualElement.Q<Label>("hub-xp-value");
            Button startButton = rootVisualElement.Q<Button>("start-raid-button");

            Assert.That(hubCard, Is.Not.Null);
            Assert.That(hubCard.layout.width, Is.GreaterThan(0f));
            Assert.That(hubCard.layout.height, Is.GreaterThan(0f));
            Assert.That(controller.IsHubVisible, Is.True);
            Assert.That(controller.IsSummaryVisible, Is.False);
            Assert.That(creditsLabel.text, Is.EqualTo("450 CR"));
            Assert.That(xpLabel.text, Is.EqualTo("0 XP"));

            // 2) Click RAID STARTEN -> enters raid, overlays hidden
            simulate.Click(startButton);
            simulate.FrameUpdate();

            Assert.That(session.Phase, Is.EqualTo(GameLoopPhase.InRaid));
            Assert.That(controller.IsHubVisible, Is.False);
            Assert.That(controller.IsSummaryVisible, Is.False);

            // 3) Collect loot and extract -> Summary displays EXTRAHIERT
            Assert.That(session.TryAddRaidLoot("loot_electronics", 1, preferSecureContainer: false), Is.True);
            Assert.That(session.CompleteExtraction(isInfected: false, raidDurationSeconds: 52.4, kills: 2), Is.True);
            controller.ApplySessionState(session);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            Assert.That(controller.IsSummaryVisible, Is.True);
            Assert.That(controller.CurrentOutcomeTitle, Is.EqualTo("EXTRAHIERT"));
            Assert.That(rootVisualElement.Q<Label>("summary-xp-gained").text, Is.EqualTo("+190 XP"));

            // 4) Return to Hub -> updated credits & XP shown
            Button returnButton = rootVisualElement.Q<Button>("return-hub-button");
            simulate.Click(returnButton);
            simulate.FrameUpdate();

            Assert.That(session.Phase, Is.EqualTo(GameLoopPhase.Hub));
            Assert.That(controller.IsHubVisible, Is.True);
            Assert.That(creditsLabel.text, Is.EqualTo("550 CR"));
            Assert.That(xpLabel.text, Is.EqualTo("190 XP"));
            Assert.That(session.Profile.Stash.GetCount("loot_electronics"), Is.EqualTo(1));

            // 5) Second raid ends in Death -> lost gear/loot, Secure Container antidote & XP survive
            simulate.Click(startButton);
            simulate.FrameUpdate();
            Assert.That(session.TryAddRaidLoot("loot_canned_food", 2, preferSecureContainer: false), Is.True);
            Assert.That(session.CompleteDeath(RaidOutcome.Died, raidDurationSeconds: 30.0, kills: 1), Is.True);
            controller.ApplySessionState(session);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            Assert.That(controller.IsSummaryVisible, Is.True);
            Assert.That(controller.CurrentOutcomeTitle, Is.EqualTo("GESTORBEN"));
            Assert.That(session.Profile.Stash.GetCount("med_antidote"), Is.EqualTo(1));
            Assert.That(session.Profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(1));
            Assert.That(session.Profile.Xp, Is.EqualTo(250));

            simulate.Click(returnButton);
            simulate.FrameUpdate();
            Assert.That(controller.IsHubVisible, Is.True);

            Object.Destroy(overlayGo);
            Object.Destroy(camGo);
        }
    }
}
