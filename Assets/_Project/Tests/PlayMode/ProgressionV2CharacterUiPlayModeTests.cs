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
    public sealed class ProgressionV2CharacterUiPlayModeTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string HubBunkerUxmlPath = "Assets/_Project/UI/Hub/HubBunkerScreen.uxml";
        private const string SummaryOverlayUxmlPath = "Assets/_Project/UI/Hub/HubAndSummaryOverlay.uxml";

        [UnityTest]
        public IEnumerator CharacterTab_FourDisciplineTabs_LiveCounters_AndFirearmsWeaponFilterWork()
        {
            var (camGo, hubGo, ui, pr) = CreateHubUi();
            yield return null;
            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var sectorsCfg = SectorCatalogConfig.Default();
            var tradersCfg = TraderCatalogConfig.Default();
            var bunkerCfg = BunkerAndCraftingConfig.Default();
            var csCfg = CrewAndSkillsConfig.Default();

            var catalog = new ProfileCatalogState();
            ProfileSaveRecord profileRec = catalog.CreateProfile("FilterTester", itemsCfg, new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(profileRec, itemsCfg);
            session.ConfigureCrewAndSkills(csCfg);
            session.Profile.AddXp(csCfg.LevelCurve.GetTotalXpForLevel(10)); // 12 SP

            void RefreshUi()
            {
                catalog.UpdateProfileFromSession(
                    profileRec.ProfileId,
                    session,
                    itemsCfg.CreateDefaultLoadoutSelection(),
                    ui.SelectedSectorId,
                    RaidTimeOfDayPreset.LateAutumnDay,
                    DateTime.UtcNow);
                ui.ApplyState(catalog, session, sectorsCfg, 200, tradersCfg, bunkerCfg, csCfg);
            }

            ui.SkillAllocateRequested += skillId =>
            {
                SkillTreeSystem.TryAllocateSkill(session.Profile, skillId, csCfg);
                RefreshUi();
            };

            ui.SetMainMenuVisible(false);
            RefreshUi();
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("tab-character"));
            simulate.FrameUpdate();

            // Default tab is Firearms; filter bar is visible (#179: no ALLE tab, defaults to 9mm + Tier I base)
            Assert.That(ui.ActiveSkillDiscipline, Is.EqualTo(SkillDiscipline.Firearms));
            Assert.That(rootVisualElement.Q("skill-firearms-filter-bar").ClassListContains("hidden"), Is.False);
            Assert.That(rootVisualElement.Q<Button>("skill-filter-all"), Is.Null, "#skill-filter-all must be removed (#179).");
            Assert.That(rootVisualElement.Q("skill-node-skill_firearms_handling"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("skill-node-skill_cqb_9mm_basics"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("skill-node-skill_breacher_12g_basics"), Is.Null);
            Assert.That(rootVisualElement.Q("skill-node-skill_carbine_556_basics"), Is.Null);
            Assert.That(rootVisualElement.Q("skill-node-skill_marksman_precision_basics"), Is.Null);

            // Filter 9mm: base + cqb_9mm only
            ClickButton(rootVisualElement.Q<Button>("skill-filter-9mm"));
            simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q("skill-node-skill_firearms_handling"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("skill-node-skill_cqb_9mm_basics"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("skill-node-skill_capstone_9mm_operator"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("skill-node-skill_breacher_12g_basics"), Is.Null);
            Assert.That(rootVisualElement.Q("skill-node-skill_carbine_556_basics"), Is.Null);
            Assert.That(rootVisualElement.Q("skill-node-skill_marksman_precision_basics"), Is.Null);

            // Filter 12G: base + shotgun_12g only
            ClickButton(rootVisualElement.Q<Button>("skill-filter-12g"));
            simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q("skill-node-skill_firearms_sightline"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("skill-node-skill_breacher_12g_basics"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("skill-node-skill_breacher_12g_choke"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("skill-node-skill_capstone_12g_breacher"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("skill-node-skill_cqb_9mm_basics"), Is.Null);

            // Filter 5.56
            ClickButton(rootVisualElement.Q<Button>("skill-filter-556"));
            simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q("skill-node-skill_carbine_556_basics"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("skill-node-skill_capstone_556_assault"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("skill-node-skill_breacher_12g_basics"), Is.Null);

            // Filter DMR/SNIPER
            ClickButton(rootVisualElement.Q<Button>("skill-filter-precision"));
            simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q("skill-node-skill_marksman_precision_basics"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("skill-node-skill_capstone_marksman_ap"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("skill-node-skill_carbine_556_basics"), Is.Null);

            // Back to 9mm and invest 1 SP per tree -> live counters update across all 4 tabs (#179: Tier I base always available)
            ClickButton(rootVisualElement.Q<Button>("skill-filter-9mm"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_firearms_handling"));
            simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q<Button>("skill-tab-firearms").text, Is.EqualTo("FEUERWAFFEN (1)"));

            ClickButton(rootVisualElement.Q<Button>("skill-tab-melee"));
            simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q("skill-firearms-filter-bar").ClassListContains("hidden"), Is.True);
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_melee_basics"));
            simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q<Button>("skill-tab-melee").text, Is.EqualTo("NAHKAMPF (1)"));

            ClickButton(rootVisualElement.Q<Button>("skill-tab-stealth"));
            simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q("skill-firearms-filter-bar").ClassListContains("hidden"), Is.True);
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_silent_step"));
            simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q<Button>("skill-tab-stealth").text, Is.EqualTo("STEALTH (1)"));

            ClickButton(rootVisualElement.Q<Button>("skill-tab-logistics"));
            simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q("skill-firearms-filter-bar").ClassListContains("hidden"), Is.True);
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_fast_scavenge"));
            simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q<Button>("skill-tab-logistics").text, Is.EqualTo("LOGISTIK (1)"));

            UnityEngine.Object.Destroy(hubGo);
            UnityEngine.Object.Destroy(camGo);
        }

        [UnityTest]
        public IEnumerator CharacterTab_TierGating_12gCapstoneUnlock_AndDynamicRespecWork()
        {
            var (camGo, hubGo, ui, pr) = CreateHubUi();
            yield return null;
            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var sectorsCfg = SectorCatalogConfig.Default();
            var tradersCfg = TraderCatalogConfig.Default();
            var bunkerCfg = BunkerAndCraftingConfig.Default();
            var csCfg = CrewAndSkillsConfig.Default();

            var catalog = new ProfileCatalogState();
            ProfileSaveRecord profileRec = catalog.CreateProfile("CapstoneTester", itemsCfg, new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(profileRec, itemsCfg);
            session.ConfigureCrewAndSkills(csCfg);
            session.Profile.AddCredits(2500);
            session.Profile.AddXp(csCfg.LevelCurve.GetTotalXpForLevel(15)); // 18 SP

            void RefreshUi()
            {
                catalog.UpdateProfileFromSession(
                    profileRec.ProfileId,
                    session,
                    itemsCfg.CreateDefaultLoadoutSelection(),
                    ui.SelectedSectorId,
                    RaidTimeOfDayPreset.LateAutumnDay,
                    DateTime.UtcNow);
                ui.ApplyState(catalog, session, sectorsCfg, 200, tradersCfg, bunkerCfg, csCfg);
            }

            ui.SkillAllocateRequested += skillId =>
            {
                SkillActionResult res = SkillTreeSystem.TryAllocateSkill(session.Profile, skillId, csCfg);
                ui.SetCharacterFeedback(res.MessageDe, !res.Succeeded);
                RefreshUi();
            };
            ui.SkillRespecRequested += () =>
            {
                SkillActionResult res = SkillTreeSystem.TryRespecSkills(session.Profile, csCfg);
                ui.SetCharacterFeedback(res.MessageDe, !res.Succeeded);
                RefreshUi();
            };

            ui.SetMainMenuVisible(false);
            RefreshUi();
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("tab-character"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("skill-filter-12g"));
            simulate.FrameUpdate();

            // Initially Tier II, III, IV are locked and disabled with concrete requirements
            Button tier2Btn = rootVisualElement.Q<Button>("skill-learn-skill_breacher_12g_basics");
            Button tier3Btn = rootVisualElement.Q<Button>("skill-learn-skill_breacher_12g_choke");
            Button tier4Btn = rootVisualElement.Q<Button>("skill-learn-skill_capstone_12g_breacher");
            Assert.That(tier2Btn.enabledSelf, Is.False);
            Assert.That(tier2Btn.text, Does.Contain("AB 3 PKT IM BAUM"));
            Assert.That(tier3Btn.enabledSelf, Is.False);
            Assert.That(tier3Btn.text, Does.Contain("AB 7 PKT IM BAUM"));
            Assert.That(tier4Btn.enabledSelf, Is.False);
            Assert.That(tier4Btn.text, Does.Contain("AB 12 PKT IM BAUM"));
            Assert.That(rootVisualElement.Q("skill-node-skill_breacher_12g_basics").ClassListContains("skill-node-locked"), Is.True);
            Assert.That(rootVisualElement.Q("skill-node-skill_capstone_12g_breacher").ClassListContains("skill-node-capstone"), Is.True);

            // Invest 3 points in Tier I -> Tier II unlocks!
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_firearms_handling"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_firearms_handling"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_firearms_sightline"));
            simulate.FrameUpdate();

            tier2Btn = rootVisualElement.Q<Button>("skill-learn-skill_breacher_12g_basics");
            Assert.That(tier2Btn.enabledSelf, Is.True);
            Assert.That(rootVisualElement.Q("skill-node-skill_breacher_12g_basics").ClassListContains("skill-node-available"), Is.True);

            // Invest 4 more points (2 in sightline, 2 in 12g_basics) = 7 pts total in Firearms -> Tier III unlocks!
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_firearms_sightline"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_firearms_sightline"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_breacher_12g_basics"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_breacher_12g_basics"));
            simulate.FrameUpdate();

            // Check rank preview shows compact current -> next green stat deltas (#179)
            Label basicsPreview = rootVisualElement.Q<Label>("skill-preview-skill_breacher_12g_basics");
            Assert.That(basicsPreview.text, Does.Contain("→"));
            Assert.That(basicsPreview.text, Does.Contain("Schaden"));

            tier3Btn = rootVisualElement.Q<Button>("skill-learn-skill_breacher_12g_choke");
            Assert.That(tier3Btn.enabledSelf, Is.True);

            // Invest 5 more points (1 in handling, 1 in sightline, 2 in basics, 1 in choke) = 12 pts, but choke only rank 1 -> Tier IV gated by Prerequisite!
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_firearms_handling"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_firearms_sightline"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_breacher_12g_basics"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_breacher_12g_basics"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_breacher_12g_choke"));
            simulate.FrameUpdate();

            tier4Btn = rootVisualElement.Q<Button>("skill-learn-skill_capstone_12g_breacher");
            Assert.That(tier4Btn.enabledSelf, Is.False);
            Assert.That(tier4Btn.text, Does.Contain("BENÖTIGT: Enger Choke & Durchschlag"));

            // Raise choke to rank 2 (13 pts total) -> Tier IV Capstone unlocks!
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_breacher_12g_choke"));
            simulate.FrameUpdate();

            tier4Btn = rootVisualElement.Q<Button>("skill-learn-skill_capstone_12g_breacher");
            Assert.That(tier4Btn.enabledSelf, Is.True);
            Assert.That(tier4Btn.text, Does.Contain("+ LERNEN (RANG 1)"));

            // Learn Capstone! (14 pts total spent)
            ClickButton(tier4Btn);
            simulate.FrameUpdate();
            Assert.That(session.Profile.GetSkillRank("skill_capstone_12g_breacher"), Is.EqualTo(1));

            VisualElement capstoneNode = rootVisualElement.Q("skill-node-skill_capstone_12g_breacher");
            Assert.That(capstoneNode.ClassListContains("skill-node-capstone"), Is.True);
            Assert.That(capstoneNode.ClassListContains("skill-node-maxed"), Is.True);
            Assert.That(rootVisualElement.Q<Label>("skill-preview-skill_capstone_12g_breacher").text, Does.Contain("MAX:"));

            // Verify grouped active bonuses list includes weapon class specialization entry
            VisualElement bonusesList = rootVisualElement.Q("char-active-bonuses-list");
            bool hasWeaponGroup = false;
            bool hasPelletBonus = false;
            foreach (Label lbl in bonusesList.Query<Label>().ToList())
            {
                if (lbl.text.IndexOf("WAFFENKLASSE", StringComparison.Ordinal) >= 0) hasWeaponGroup = true;
                if (lbl.text.IndexOf("Pellet", StringComparison.Ordinal) >= 0) hasPelletBonus = true;
            }
            Assert.That(hasWeaponGroup, Is.True, "Grouped active bonuses should display WAFFENKLASSE section header.");
            Assert.That(hasPelletBonus, Is.True, "Grouped active bonuses should display 12G +1 Pellet capstone bonus.");

            // Dynamic Respec Cost for 14 spent points = 100 + 25*14 = 450 CR
            int expectedCost = csCfg.ComputeRespecCostCredits(14);
            Assert.That(expectedCost, Is.EqualTo(450));
            Button respecBtn = rootVisualElement.Q<Button>("char-respec-button");
            Assert.That(respecBtn.enabledSelf, Is.True);
            Assert.That(respecBtn.text, Does.Contain("450 CR"));

            int creditsBefore = session.Profile.Credits;
            ClickButton(respecBtn);
            simulate.FrameUpdate();

            Assert.That(session.Profile.Credits, Is.EqualTo(creditsBefore - expectedCost));
            Assert.That(session.Profile.GetSkillRank("skill_capstone_12g_breacher"), Is.EqualTo(0));
            Assert.That(rootVisualElement.Q<Button>("skill-tab-firearms").text, Is.EqualTo("FEUERWAFFEN (0)"));

            UnityEngine.Object.Destroy(hubGo);
            UnityEngine.Object.Destroy(camGo);
        }

        [UnityTest]
        public IEnumerator CharacterDossier_DisplaysDynamicRankTitles_ProgressiveXp_Milestones_AndMigrationBanner()
        {
            var (camGo, hubGo, ui, pr) = CreateHubUi();
            yield return null;
            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var sectorsCfg = SectorCatalogConfig.Default();
            var tradersCfg = TraderCatalogConfig.Default();
            var bunkerCfg = BunkerAndCraftingConfig.Default();
            var csCfg = CrewAndSkillsConfig.Default();

            var catalog = new ProfileCatalogState();
            ProfileSaveRecord profileRec = catalog.CreateProfile("RankTester", itemsCfg, new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc));
            // Simulate legacy v5 save carrying old skillRanks so migration sets PendingSkillTreeMigrationNotice == true
            profileRec.SkillTreeVersion = 1;
            profileRec.SkillRanks.Add(new SkillRankSaveData("skill_crowbar_impact", 2));
            profileRec.Xp = 100; // Level 1 -> Vorstadt-Überlebender

            HubRaidSession session = catalog.ApplyProfileToSession(profileRec, itemsCfg);
            session.ConfigureCrewAndSkills(csCfg);

            int dismissEvents = 0;
            ui.SkillTreeMigrationNoticeDismissed += () => dismissEvents++;

            ui.SetMainMenuVisible(false);
            ui.ApplyState(catalog, session, sectorsCfg, 200, tradersCfg, bunkerCfg, csCfg);
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("tab-character"));
            simulate.FrameUpdate();

            // Level 1: Vorstadt-Überlebender, 100 / 650 XP, next milestone Lv 5
            Assert.That(rootVisualElement.Q<Label>("char-level-label").text, Is.EqualTo("STUFE 1 · VORSTADT-ÜBERLEBENDER"));
            Assert.That(rootVisualElement.Q<Label>("char-xp-detail").text, Is.EqualTo("100 / 650 XP"));
            Assert.That(rootVisualElement.Q<Label>("char-xp-meta-line").text, Does.Contain("Gesamt: 100 XP"));
            Assert.That(rootVisualElement.Q<Label>("char-xp-meta-line").text, Does.Contain("Stufe 5"));

            // One-time migration banner visible & dismissable
            Assert.That(session.Profile.HasPendingSkillTreeMigrationNotice, Is.True);
            VisualElement migrationBanner = rootVisualElement.Q("char-migration-banner");
            Assert.That(migrationBanner.ClassListContains("hidden"), Is.False);
            ClickButton(rootVisualElement.Q<Button>("char-migration-dismiss-btn"));
            simulate.FrameUpdate();
            Assert.That(dismissEvents, Is.EqualTo(1));
            Assert.That(session.Profile.HasPendingSkillTreeMigrationNotice, Is.False);
            Assert.That(migrationBanner.ClassListContains("hidden"), Is.True);

            // Level 12: Sektor-Späher, progressive XP, next milestone Lv 15
            int lv12Xp = csCfg.LevelCurve.GetTotalXpForLevel(12) + 250;
            session.Profile.AddXp(lv12Xp - session.Profile.Xp);
            ui.ApplyState(catalog, session, sectorsCfg, 200, tradersCfg, bunkerCfg, csCfg);
            simulate.FrameUpdate();

            PlayerLevelProgress lv12Prog = csCfg.LevelCurve.ComputeProgress(session.Profile.Xp);
            Assert.That(rootVisualElement.Q<Label>("char-level-label").text, Is.EqualTo("STUFE 12 · SEKTOR-SPÄHER"));
            Assert.That(rootVisualElement.Q<Label>("char-xp-detail").text, Is.EqualTo($"{lv12Prog.XpInCurrentLevel} / {lv12Prog.XpRequiredForCurrentLevel} XP"));
            Assert.That(rootVisualElement.Q<Label>("char-xp-meta-line").text, Does.Contain("Stufe 15"));
            Assert.That(migrationBanner.ClassListContains("hidden"), Is.True);

            // Level 50 (Max): Bunker-Legende (MAX), 100% bar, all milestones reached
            int lv50Xp = csCfg.LevelCurve.GetTotalXpForLevel(50) + 5000;
            session.Profile.AddXp(lv50Xp - session.Profile.Xp);
            ui.ApplyState(catalog, session, sectorsCfg, 200, tradersCfg, bunkerCfg, csCfg);
            simulate.FrameUpdate();

            Assert.That(rootVisualElement.Q<Label>("char-level-label").text, Is.EqualTo("STUFE 50 · BUNKER-LEGENDE (MAX)"));
            Assert.That(rootVisualElement.Q<Label>("char-xp-detail").text, Is.EqualTo($"MAX-STUFE · {session.Profile.Xp} XP"));
            Assert.That(rootVisualElement.Q<Label>("char-xp-meta-line").text, Does.Contain("Alle Meilenstein-SP erreicht"));
            Assert.That(rootVisualElement.Q("char-xp-bar-fill").style.width.value.value, Is.EqualTo(100f).Within(0.1f));

            UnityEngine.Object.Destroy(hubGo);
            UnityEngine.Object.Destroy(camGo);
        }

        [UnityTest]
        public IEnumerator RaidSummaryOverlay_DisplaysProgressiveXp_MultiLevelUpSp_AndMaxLevel50()
        {
            var camGo = new GameObject("ProgV2SummaryCam");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;

            var overlayGo = new GameObject("ProgV2SummaryOverlay");
            overlayGo.SetActive(false);
            PanelRenderer pr = overlayGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            pr.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            pr.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(SummaryOverlayUxmlPath);
            Assert.That(pr.panelSettings, Is.Not.Null);
            Assert.That(pr.visualTreeAsset, Is.Not.Null);
#endif
            HubOverlayController controller = overlayGo.AddComponent<HubOverlayController>();
            overlayGo.SetActive(true);
            yield return null;

            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var csCfg = CrewAndSkillsConfig.Default();

            // Multi-level jump: 500 XP + high-XP Sector 06 extraction crosses Lv 2 (650) and Lv 3 (1550) => +2 SP!
            var multiSession = new HubRaidSession(itemsCfg);
            multiSession.ConfigureCrewAndSkills(csCfg);
            multiSession.Profile.AddXp(500); // Level 1
            Assert.That(multiSession.TryStartRaid(itemsCfg.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(multiSession.CompleteExtraction(
                isInfected: false,
                raidDurationSeconds: 600.0,
                kills: 20,
                zombieKills: 10,
                raiderKills: 10,
                headshotKills: 15,
                sectorXpMultiplier: 1.85f), Is.True);

            RaidSummarySnapshot multi = multiSession.LastSummary;
            Assert.That(multi.PlayerLevelBefore, Is.EqualTo(1));
            Assert.That(multi.PlayerLevelAfter, Is.GreaterThanOrEqualTo(3));
            Assert.That(multi.SkillPointsGained, Is.GreaterThanOrEqualTo(2));

            controller.ApplySessionState(multiSession);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            string expectedRank = PlayerLevelCurve.GetRankTitleDe(multi.PlayerLevelAfter).ToUpperInvariant();
            Assert.That(rootVisualElement.Q<Label>("summary-level-label").text, Is.EqualTo($"LEVEL {multi.PlayerLevelAfter} · {expectedRank}"));
            Assert.That(rootVisualElement.Q<Label>("summary-level-up-badge").ClassListContains("hidden"), Is.False);
            Assert.That(rootVisualElement.Q<Label>("summary-level-up-badge").text,
                Is.EqualTo($"LEVEL UP! · {multi.PlayerLevelBefore} → {multi.PlayerLevelAfter} (+{multi.SkillPointsGained} SP)"));
            Assert.That(rootVisualElement.Q<Label>("summary-xp-progress-text").text,
                Is.EqualTo($"{multi.XpInCurrentLevel} / {multi.XpRequiredForCurrentLevel} XP"));
            Assert.That(rootVisualElement.Q<Label>("summary-xp-remaining-text").text,
                Is.EqualTo($"Noch {multi.XpToNextLevel} XP bis Level {multi.PlayerLevelAfter + 1}"));

            // Max-Level 50 representation
            var maxSession = new HubRaidSession(itemsCfg);
            maxSession.ConfigureCrewAndSkills(csCfg);
            maxSession.Profile.AddXp(csCfg.LevelCurve.GetTotalXpForLevel(50) + 1234);
            Assert.That(maxSession.TryStartRaid(itemsCfg.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(maxSession.CompleteExtraction(isInfected: false, raidDurationSeconds: 120.0, kills: 2), Is.True);

            controller.ApplySessionState(maxSession);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            Assert.That(maxSession.LastSummary.IsMaxLevel, Is.True);
            Assert.That(rootVisualElement.Q<Label>("summary-level-label").text, Is.EqualTo("LEVEL 50 · MAX"));
            Assert.That(rootVisualElement.Q<Label>("summary-xp-progress-text").text, Is.EqualTo($"MAX-STUFE · {maxSession.LastSummary.TotalXpAfter} XP"));
            Assert.That(rootVisualElement.Q<Label>("summary-xp-remaining-text").text, Is.EqualTo("Maximale Stufe erreicht"));
            Assert.That(rootVisualElement.Q("xp-bar-fill").style.width.value.value, Is.EqualTo(100f).Within(0.1f));

            UnityEngine.Object.Destroy(overlayGo);
            UnityEngine.Object.Destroy(camGo);
        }

        [UnityTest]
        public IEnumerator CharacterTab_StealthAndSurvival_JumpStaminaSkills_DossierBonus_AndLayoutWork()
        {
            var (camGo, hubGo, ui, pr) = CreateHubUi();
            yield return null;
            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var sectorsCfg = SectorCatalogConfig.Default();
            var tradersCfg = TraderCatalogConfig.Default();
            var bunkerCfg = BunkerAndCraftingConfig.Default();
            var csCfg = CrewAndSkillsConfig.Default();

            var catalog = new ProfileCatalogState();
            ProfileSaveRecord profileRec = catalog.CreateProfile("JumpStaminaTester", itemsCfg, new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(profileRec, itemsCfg);
            session.ConfigureCrewAndSkills(csCfg);
            session.Profile.AddXp(csCfg.LevelCurve.GetTotalXpForLevel(20)); // Plenty of SP for Tier I-III

            void RefreshUi()
            {
                catalog.UpdateProfileFromSession(
                    profileRec.ProfileId,
                    session,
                    itemsCfg.CreateDefaultLoadoutSelection(),
                    ui.SelectedSectorId,
                    RaidTimeOfDayPreset.LateAutumnDay,
                    DateTime.UtcNow);
                ui.ApplyState(catalog, session, sectorsCfg, 200, tradersCfg, bunkerCfg, csCfg);
            }

            ui.SkillAllocateRequested += skillId =>
            {
                SkillActionResult res = SkillTreeSystem.TryAllocateSkill(session.Profile, skillId, csCfg);
                Assert.That(res.Succeeded, Is.True, res.MessageDe);
                RefreshUi();
            };

            ui.SetMainMenuVisible(false);
            RefreshUi();
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("tab-character"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("skill-tab-stealth"));
            simulate.FrameUpdate();

            Assert.That(ui.ActiveSkillDiscipline, Is.EqualTo(SkillDiscipline.StealthAndSurvival));

            // Rank 0 previews on both skills already list Sprung-Stamina
            Label economyPreview = rootVisualElement.Q<Label>("skill-preview-skill_stamina_economy");
            Label secondWindPreview = rootVisualElement.Q<Label>("skill-preview-skill_second_wind");
            Assert.That(economyPreview, Is.Not.Null);
            Assert.That(secondWindPreview, Is.Not.Null);
            Assert.That(economyPreview.text, Does.Contain("Sprung-Stamina"));
            Assert.That(secondWindPreview.text, Does.Contain("Sprung-Stamina"));
            AssertSkillCardLayoutClean("skill_stamina_economy");
            AssertSkillCardLayoutClean("skill_second_wind");

            // Invest 4/4 in Ausdauer-Ökonomie -> dossier bonus shows Sprung-Stamina: -32 %
            for (int i = 0; i < 4; i++)
            {
                ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_stamina_economy"));
                simulate.FrameUpdate();
            }
            Assert.That(session.Profile.GetSkillRank("skill_stamina_economy"), Is.EqualTo(4));
            economyPreview = rootVisualElement.Q<Label>("skill-preview-skill_stamina_economy");
            Assert.That(economyPreview.text, Does.Contain("MAX:"));
            Assert.That(economyPreview.text, Does.Contain("Sprung-Stamina"));
            AssertSkillCardLayoutClean("skill_stamina_economy");
            AssertDossierJumpStaminaBonus("-32 %");

            // Unlock Tier III (7 pts + skill_metabolism rank 2) and learn Zweite Luft rank 1 -> -37 %
            for (int i = 0; i < 3; i++)
            {
                ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_metabolism"));
                simulate.FrameUpdate();
            }
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_second_wind"));
            simulate.FrameUpdate();
            Assert.That(session.Profile.GetSkillRank("skill_second_wind"), Is.EqualTo(1));

            // Mid-rank preview (longest text: Aktuell + Nächster Rang) must keep clean layout
            secondWindPreview = rootVisualElement.Q<Label>("skill-preview-skill_second_wind");
            Assert.That(secondWindPreview.text, Does.Contain("→"));
            Assert.That(secondWindPreview.text, Does.Contain("Sprung-Stamina"));
            AssertSkillCardLayoutClean("skill_second_wind");
            AssertDossierJumpStaminaBonus("-37 %");

            // Max out Zweite Luft (4/4) -> combined bonus Sprung-Stamina: -52 %
            for (int i = 0; i < 3; i++)
            {
                ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_second_wind"));
                simulate.FrameUpdate();
            }
            Assert.That(session.Profile.GetSkillRank("skill_second_wind"), Is.EqualTo(4));
            secondWindPreview = rootVisualElement.Q<Label>("skill-preview-skill_second_wind");
            Assert.That(secondWindPreview.text, Does.Contain("MAX:"));
            Assert.That(secondWindPreview.text, Does.Contain("Sprung-Stamina"));
            AssertSkillCardLayoutClean("skill_second_wind");
            AssertDossierJumpStaminaBonus("-52 %");

            UnityEngine.Object.Destroy(hubGo);
            UnityEngine.Object.Destroy(camGo);
        }

        private void AssertSkillCardLayoutClean(string skillId)
        {
            VisualElement card = rootVisualElement.Q("skill-node-" + skillId);
            Assert.That(card, Is.Not.Null, $"Skill card '{skillId}' missing.");
            ScrollView scrollView = card.GetFirstAncestorOfType<ScrollView>();
            if (scrollView != null)
            {
                scrollView.ScrollTo(card);
                simulate.FrameUpdate();
            }

            // #179: Gray prose descriptions removed — assert title, green preview, and learn button layout only.
            Assert.That(card.Q<Label>(className: "skill-desc"), Is.Null, $"Prose description must be removed on '{skillId}' (#179).");
            Label previewLabel = card.Q<Label>("skill-preview-" + skillId);
            Button learnBtn = card.Q<Button>("skill-learn-" + skillId);
            Assert.That(previewLabel, Is.Not.Null, $"Preview label missing on '{skillId}'.");
            Assert.That(learnBtn, Is.Not.Null, $"Learn button missing on '{skillId}'.");

            Assert.That(card.layout.width, Is.GreaterThan(0f), $"Skill card '{skillId}' has zero width.");
            Assert.That(card.layout.height, Is.GreaterThan(0f), $"Skill card '{skillId}' has zero height.");
            Assert.That(previewLabel.layout.height, Is.GreaterThan(0f), $"Preview height collapsed on '{skillId}'.");
            Assert.That(learnBtn.layout.height, Is.GreaterThan(0f), $"Learn button height collapsed on '{skillId}'.");

            Assert.That(previewLabel.worldBound.yMax, Is.LessThanOrEqualTo(learnBtn.worldBound.yMin + 1.5f),
                $"Effect preview overlaps learn button on '{skillId}'.");
            Assert.That(learnBtn.worldBound.yMax, Is.LessThanOrEqualTo(card.worldBound.yMax + 1.5f),
                $"Learn button clipped vertically inside '{skillId}'.");
            Assert.That(previewLabel.worldBound.xMax, Is.LessThanOrEqualTo(card.worldBound.xMax + 1.5f),
                $"Effect preview clipped horizontally inside '{skillId}'.");
            Assert.That(learnBtn.worldBound.xMax, Is.LessThanOrEqualTo(card.worldBound.xMax + 1.5f),
                $"Learn button clipped horizontally inside '{skillId}'.");
            Assert.That(card.layout.height, Is.GreaterThanOrEqualTo(previewLabel.layout.height + learnBtn.layout.height),
                $"Skill card '{skillId}' height truncates stacked content.");

            VisualElement row = card.parent;
            if (row != null && row.childCount > 1)
            {
                Assert.That(row[0].worldBound.xMax, Is.LessThanOrEqualTo(row[1].worldBound.xMin + 1.5f),
                    $"Sibling skill cards overlap horizontally in row of '{skillId}'.");
            }
        }

        private void AssertDossierJumpStaminaBonus(string expectedReductionText)
        {
            VisualElement bonusesList = rootVisualElement.Q("char-active-bonuses-list");
            Assert.That(bonusesList, Is.Not.Null);

            VisualElement jumpCard = null;
            Label jumpChip = null;
            VisualElement prevCard = null;
            foreach (VisualElement card in bonusesList.Query(className: "bonus-entry-card").ToList())
            {
                Assert.That(card.layout.width, Is.GreaterThan(0f));
                Assert.That(card.layout.height, Is.GreaterThan(0f));
                if (prevCard != null)
                {
                    Assert.That(prevCard.worldBound.yMax, Is.LessThanOrEqualTo(card.worldBound.yMin + 1.5f),
                        "Dossier bonus entry cards overlap vertically.");
                }
                prevCard = card;

                foreach (Label chip in card.Query<Label>(className: "bonus-stat-chip").ToList())
                {
                    if (chip.text.IndexOf("Sprung-Stamina", StringComparison.Ordinal) >= 0)
                    {
                        jumpCard = card;
                        jumpChip = chip;
                        break;
                    }
                }
            }

            Assert.That(jumpCard, Is.Not.Null, "Dossier active bonuses must contain a .bonus-entry-card with a 'Sprung-Stamina' chip.");
            Assert.That(jumpChip, Is.Not.Null);
            ScrollView scrollView = jumpCard.GetFirstAncestorOfType<ScrollView>();
            if (scrollView != null)
            {
                scrollView.ScrollTo(jumpCard);
                simulate.FrameUpdate();
            }

            Label titleLbl = jumpCard.Q<Label>(className: "bonus-entry-title");
            Label tagLbl = jumpCard.Q<Label>(className: "char-bonus-row-tag");
            Assert.That(titleLbl, Is.Not.Null);
            Assert.That(tagLbl, Is.Not.Null);
            Assert.That(jumpChip.text, Does.Contain(expectedReductionText));
            Assert.That(titleLbl.layout.width, Is.GreaterThan(0f));
            Assert.That(tagLbl.layout.width, Is.GreaterThan(0f));
            Assert.That(jumpChip.layout.width, Is.GreaterThan(0f));
            Assert.That(jumpChip.layout.height, Is.GreaterThan(0f));
            Assert.That(titleLbl.worldBound.xMax, Is.LessThanOrEqualTo(tagLbl.worldBound.xMin + 1.5f),
                "Dossier bonus card title overlaps source tag.");
            Assert.That(jumpChip.worldBound.xMax, Is.LessThanOrEqualTo(jumpCard.worldBound.xMax + 1.5f),
                "'Sprung-Stamina' bonus chip clipped horizontally inside dossier card.");
            Assert.That(jumpChip.worldBound.yMax, Is.LessThanOrEqualTo(jumpCard.worldBound.yMax + 1.5f),
                "'Sprung-Stamina' bonus chip clipped vertically inside dossier card.");
            Assert.That(jumpCard.layout.height, Is.GreaterThanOrEqualTo(jumpChip.layout.height),
                "Dossier 'Sprung-Stamina' card height truncates bonus chip.");
        }

        private static (GameObject camGo, GameObject hubGo, HubBunkerUiController ui, PanelRenderer pr) CreateHubUi()
        {
            var camGo = new GameObject("ProgV2UiTestCam");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            var hubGo = new GameObject("ProgV2HubUiTest");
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
            return (camGo, hubGo, ui, pr);
        }

        private void ClickButton(Button button)
        {
            Assert.That(button, Is.Not.Null, "Expected UI Toolkit button was null.");
            Assert.That(button.enabledSelf, Is.True, $"Button '{button.name}' is disabled.");
            ScrollView scrollView = button.GetFirstAncestorOfType<ScrollView>();
            if (scrollView != null)
            {
                scrollView.ScrollTo(button);
                simulate.FrameUpdate();
            }
            Assert.That(button.layout.width, Is.GreaterThan(0f), $"Button '{button.name}' has zero layout width.");
            Assert.That(button.layout.height, Is.GreaterThan(0f), $"Button '{button.name}' has zero layout height.");
            simulate.Click(button);
        }
    }
}
