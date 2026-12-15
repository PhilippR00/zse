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
        private const string SummaryOverlayUxmlPath = "Assets/_Project/UI/Hub/HubAndSummaryOverlay.uxml";

        [UnityTest]
        public IEnumerator RaidSummaryOverlay_DisplaysExtractionAndDeathDebriefs_WithoutLegacyHubPopup()
        {
            var camGo = new GameObject("SummaryUiTestCamera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            var overlayGo = new GameObject("RaidSummaryOverlayTest");
            overlayGo.SetActive(false);

            PanelRenderer panelRenderer = overlayGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            panelRenderer.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            panelRenderer.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(SummaryOverlayUxmlPath);
            Assert.That(panelRenderer.panelSettings, Is.Not.Null);
            Assert.That(panelRenderer.visualTreeAsset, Is.Not.Null);
#endif
            HubOverlayController controller = overlayGo.AddComponent<HubOverlayController>();
            overlayGo.SetActive(true);
            yield return null;

            SetPanelRenderer(panelRenderer);
            simulate.FrameUpdate();

            // BUG-009 regression guard: legacy Sprint-1/2 hub-screen popup must be completely removed from UXML
            Assert.That(rootVisualElement.Q("hub-screen"), Is.Null, "Legacy Sprint-1/2 hub-screen popup must not exist in HubAndSummaryOverlay.uxml.");
            Assert.That(rootVisualElement.Q("start-raid-button"), Is.Null, "Legacy start-raid-button must not exist in Raid Summary overlay.");

            var session = new HubRaidSession(ItemsAndLoadoutsConfig.Default());
            int returnClicks = 0;
            controller.ReturnToHubRequested += () =>
            {
                returnClicks++;
                Assert.That(session.ReturnToHub(), Is.True);
                controller.ApplySessionState(session);
            };

            // 1) InRaid -> Summary overlay stays hidden
            Assert.That(session.TryStartRaid(session.Config.CreateDefaultLoadoutSelection()), Is.True);
            controller.ApplySessionState(session);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            Assert.That(controller.IsSummaryVisible, Is.False);

            // 2) Collect loot and extract -> Summary displays EXTRAHIERT with XP, credits & stash items
            Assert.That(session.TryAddRaidLoot("loot_electronics", 1, preferSecureContainer: false), Is.True);
            Assert.That(session.CompleteExtraction(isInfected: false, raidDurationSeconds: 52.4, kills: 2), Is.True);
            controller.ApplySessionState(session);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            VisualElement summaryCard = rootVisualElement.Q("summary-card");
            Assert.That(summaryCard, Is.Not.Null);
            Assert.That(summaryCard.layout.width, Is.GreaterThan(0f));
            Assert.That(summaryCard.layout.height, Is.GreaterThan(0f));
            Assert.That(controller.IsSummaryVisible, Is.True);
            Assert.That(controller.CurrentOutcomeTitle, Is.EqualTo("EXTRAHIERT"));
            Assert.That(rootVisualElement.Q<Label>("summary-xp-gained").text, Is.EqualTo("+190 XP"));
            Assert.That(rootVisualElement.Q<Label>("summary-total-credits-value").text, Is.EqualTo("550 CR"));

            // 3) Click ZURÜCK ZUM HUB -> emits ReturnToHubRequested and hides summary
            Button returnButton = rootVisualElement.Q<Button>("return-hub-button");
            Assert.That(returnButton, Is.Not.Null);
            simulate.Click(returnButton);
            simulate.FrameUpdate();

            Assert.That(returnClicks, Is.EqualTo(1));
            Assert.That(session.Phase, Is.EqualTo(GameLoopPhase.Hub));
            Assert.That(controller.IsSummaryVisible, Is.False);
            Assert.That(session.Profile.Stash.GetCount("loot_electronics"), Is.EqualTo(1));

            // 4) Second raid ends in Death -> Summary displays GESTORBEN; Secure Container antidote & XP survive
            Assert.That(session.TryStartRaid(session.Config.CreateDefaultLoadoutSelection()), Is.True);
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
            Assert.That(returnClicks, Is.EqualTo(2));
            Assert.That(controller.IsSummaryVisible, Is.False);

            Object.Destroy(overlayGo);
            Object.Destroy(camGo);
        }
    }
}
