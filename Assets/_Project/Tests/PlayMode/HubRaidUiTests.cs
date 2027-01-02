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
        public IEnumerator RaidSummaryOverlay_DisplaysRunOnlyStatsAndXpBar_WithoutTotalsOrItemLists()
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

            // Issue #63 regression guards: total balance tiles & itemized lists must be completely removed
            Assert.That(rootVisualElement.Q("summary-total-xp-value"), Is.Null, "Issue #63: Total XP tile must be removed.");
            Assert.That(rootVisualElement.Q("summary-total-credits-value"), Is.Null, "Issue #63: Total Credits tile must be removed.");
            Assert.That(rootVisualElement.Q("summary-loot-value"), Is.Null, "Issue #63: Legacy secured gear value tile must be removed.");
            Assert.That(rootVisualElement.Q("summary-retained-list"), Is.Null, "Issue #63: Retained items list must be removed.");
            Assert.That(rootVisualElement.Q("summary-secure-list"), Is.Null, "Issue #63: Secure items list must be removed.");
            Assert.That(rootVisualElement.Q("summary-lost-list"), Is.Null, "Issue #63: Lost items list must be removed.");

            // Issue #169 regression guards: redundant header XP/Credits pills must be removed
            Assert.That(rootVisualElement.Q("summary-xp-gained"), Is.Null, "Issue #169: Redundant header XP pill must be removed.");
            Assert.That(rootVisualElement.Q("summary-credits-gained"), Is.Null, "Issue #169: Redundant header Credits pill must be removed.");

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

            // 2) Collect loot and extract with Zombie/Raider/Headshot breakdown -> Summary displays run-only metrics
            Assert.That(session.TryAddRaidLoot("loot_electronics", 2, preferSecureContainer: false), Is.True);
            Assert.That(session.TryAddRaidLoot("loot_canned_food", 1, preferSecureContainer: false), Is.True);
            Assert.That(session.CompleteExtraction(
                isInfected: false,
                raidDurationSeconds: 125.0,
                kills: 4,
                zombieKills: 3,
                raiderKills: 1,
                headshotKills: 2), Is.True);
            controller.SetRaidContext("SEKTOR 01", "Lindenstraße", isNight: false);
            controller.ApplySessionState(session);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            VisualElement summaryCard = rootVisualElement.Q("summary-card");
            Assert.That(summaryCard, Is.Not.Null);
            Assert.That(summaryCard.layout.width, Is.GreaterThan(0f));
            Assert.That(summaryCard.layout.height, Is.GreaterThan(0f));
            Assert.That(controller.IsSummaryVisible, Is.True);
            Assert.That(controller.CurrentOutcomeTitle, Is.EqualTo("EXTRAHIERT"));
            Assert.That(rootVisualElement.Q<Label>("summary-duration-value").text, Is.EqualTo("02:05"));
            Assert.That(rootVisualElement.Q<Label>("summary-looted-items-value").text, Is.EqualTo("3 Gegenstände"));
            Assert.That(rootVisualElement.Q<Label>("summary-earned-credits-value").text, Is.EqualTo("+100 CR"));
            Assert.That(rootVisualElement.Q<Label>("summary-kills-value").text, Is.EqualTo("4"));
            Assert.That(rootVisualElement.Q<Label>("summary-zombies-value").text, Is.EqualTo("3"));
            Assert.That(rootVisualElement.Q<Label>("summary-raider-value").text, Is.EqualTo("1"));
            Assert.That(rootVisualElement.Q<Label>("summary-headshots-value").text, Is.EqualTo("2"));
            Assert.That(rootVisualElement.Q<Label>("summary-headshots-sub").text, Is.EqualTo("50 % Quote"));

            // v2: Base 100 + 3 loot * 14 (42) + 3 zombies * 18 (54) + 1 raider * 35 (35) + 2 headshots * 6 (12) = 243 XP
            // Level 1: 243 / 650 XP, 407 to Level 2
            Assert.That(rootVisualElement.Q<Label>("summary-run-xp-label").text, Is.EqualTo("+243 XP in diesem Run"));
            Assert.That(rootVisualElement.Q<Label>("summary-level-label").text, Is.EqualTo("LEVEL 1 · VORSTADT-ÜBERLEBENDER"));
            Assert.That(rootVisualElement.Q<Label>("summary-xp-progress-text").text, Is.EqualTo("243 / 650 XP"));
            Assert.That(rootVisualElement.Q<Label>("summary-xp-remaining-text").text, Is.EqualTo("Noch 407 XP bis Level 2"));
            Assert.That(rootVisualElement.Q<Label>("summary-level-up-badge").ClassListContains("hidden"), Is.True);

            VisualElement xpBarTrack = rootVisualElement.Q("xp-bar-track");
            VisualElement xpBarFill = rootVisualElement.Q("xp-bar-fill");
            Assert.That(xpBarTrack, Is.Not.Null);
            Assert.That(xpBarFill, Is.Not.Null);
            Assert.That(xpBarFill.style.width.value.value, Is.EqualTo((243f / 650f) * 100f).Within(0.5f));
            Assert.That(xpBarFill.style.width.value.unit, Is.EqualTo(LengthUnit.Percent));

            // 3) Click ZURÜCK ZUM HUB -> emits ReturnToHubRequested and hides summary
            Button returnButton = rootVisualElement.Q<Button>("return-hub-button");
            Assert.That(returnButton, Is.Not.Null);
            simulate.Click(returnButton);
            simulate.FrameUpdate();

            Assert.That(returnClicks, Is.EqualTo(1));
            Assert.That(session.Phase, Is.EqualTo(GameLoopPhase.Hub));
            Assert.That(controller.IsSummaryVisible, Is.False);
            Assert.That(session.Profile.Stash.GetCount("loot_electronics"), Is.EqualTo(2));

            // 4) Second raid ends in Death and crosses 650 XP -> LEVEL UP badge (+1 SP) visible, earned credits = +0 CR
            session.Profile.AddXp(390); // 243 + 390 = 633 XP
            Assert.That(session.TryStartRaid(session.Config.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(session.TryAddRaidLoot("loot_canned_food", 2, preferSecureContainer: false), Is.True);
            Assert.That(session.CompleteDeath(
                RaidOutcome.Died,
                raidDurationSeconds: 30.0,
                kills: 1,
                zombieKills: 1,
                raiderKills: 0,
                headshotKills: 1), Is.True);
            controller.ApplySessionState(session);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            // 633 + (25 death base + (18 + 6) * 0.50 = 12) = 670 XP -> Level 2, 20 / 900, 880 to Level 3
            Assert.That(controller.IsSummaryVisible, Is.True);
            Assert.That(controller.CurrentOutcomeTitle, Is.EqualTo("GESTORBEN"));
            Assert.That(rootVisualElement.Q<Label>("summary-earned-credits-value").text, Is.EqualTo("+0 CR"));
            Assert.That(rootVisualElement.Q<Label>("summary-looted-items-value").text, Is.EqualTo("2 Gegenstände"));
            Assert.That(rootVisualElement.Q<Label>("summary-level-label").text, Is.EqualTo("LEVEL 2 · VORSTADT-ÜBERLEBENDER"));
            Assert.That(rootVisualElement.Q<Label>("summary-xp-progress-text").text, Is.EqualTo("20 / 900 XP"));
            Assert.That(rootVisualElement.Q<Label>("summary-xp-remaining-text").text, Is.EqualTo("Noch 880 XP bis Level 3"));
            Label levelUpBadge = rootVisualElement.Q<Label>("summary-level-up-badge");
            Assert.That(levelUpBadge.ClassListContains("hidden"), Is.False);
            Assert.That(levelUpBadge.text, Is.EqualTo("LEVEL UP! · 1 → 2 (+1 SP)"));
            Assert.That(session.Profile.Stash.GetCount("med_antidote"), Is.EqualTo(1));
            Assert.That(session.Profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(1));

            simulate.Click(returnButton);
            simulate.FrameUpdate();
            Assert.That(returnClicks, Is.EqualTo(2));
            Assert.That(controller.IsSummaryVisible, Is.False);

            Object.Destroy(overlayGo);
            Object.Destroy(camGo);
        }
    }
}
