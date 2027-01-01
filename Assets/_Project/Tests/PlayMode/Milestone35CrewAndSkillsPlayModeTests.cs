using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.UIElements.TestFramework;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    public sealed class Milestone35CrewAndSkillsUiPlayModeTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string HubBunkerUxmlPath = "Assets/_Project/UI/Hub/HubBunkerScreen.uxml";

        [UnityTest]
        public IEnumerator CrewAndCharacterTabs_HireDismissUndersupplyResupply_AndSkillAllocationRespec_WorkViaUIToolkit()
        {
            var camGo = new GameObject("M35UiTestCam");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            var hubGo = new GameObject("M35HubUiTest");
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
            yield return null;

            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var sectorsCfg = SectorCatalogConfig.Default();
            var tradersCfg = TraderCatalogConfig.Default();
            var bunkerCfg = BunkerAndCraftingConfig.Default();
            var csCfg = CrewAndSkillsConfig.Default();

            var catalog = new ProfileCatalogState();
            ProfileSaveRecord profileRec = catalog.CreateProfile("CrewSkillTester", itemsCfg, new DateTime(2026, 12, 15, 21, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(profileRec, itemsCfg);
            session.ConfigureCrewAndSkills(csCfg);

            session.Profile.AddCredits(2500);
            session.Profile.AddXp(2750); // Level 4 -> 4 Skill Points (Progression v2)

            void RefreshUi()
            {
                catalog.UpdateProfileFromSession(
                    profileRec.ProfileId,
                    session,
                    itemsCfg.CreateDefaultLoadoutSelection(),
                    ui.SelectedSectorId,
                    RaidTimeOfDayPreset.LateAutumnDay,
                    DateTime.UtcNow);
                PlayerProgressionModifiers mods = session.ComputeProgressionModifiers();
                int cost = bunkerCfg.GetHubTreatmentCostCredits(session.Profile.BunkerMedbayLevel, 200, mods);
                ui.ApplyState(catalog, session, sectorsCfg, cost, tradersCfg, bunkerCfg, csCfg);
            }

            ui.CrewHireRequested += roleId =>
            {
                CrewActionResult res = CrewSystem.TryHireRole(session.Profile, roleId, csCfg);
                ui.SetCrewFeedback(res.MessageDe, !res.Succeeded);
                RefreshUi();
            };
            ui.CrewDismissRequested += roleId =>
            {
                CrewActionResult res = CrewSystem.TryDismissRole(session.Profile, roleId, csCfg);
                ui.SetCrewFeedback(res.MessageDe, !res.Succeeded);
                RefreshUi();
            };
            ui.CrewResupplyRequested += () =>
            {
                CrewActionResult res = CrewSystem.TryResupplyCrew(session.Profile, csCfg);
                ui.SetCrewFeedback(res.MessageDe, !res.Succeeded);
                RefreshUi();
            };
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
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            // 1. CREW TAB: Verify all 5 roles, hire 4 up to slot cap, verify 5th disabled, dismiss & swap
            ClickButton(rootVisualElement.Q<Button>("tab-crew"));
            simulate.FrameUpdate();
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Crew));

            Assert.That(rootVisualElement.Q("crew-card-crew_medic"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("crew-card-crew_weapons"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("crew-card-crew_armor"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("crew-card-crew_cook"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("crew-card-crew_mechanic"), Is.Not.Null);

            ClickButton(rootVisualElement.Q<Button>("crew-hire-crew_medic"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("crew-hire-crew_armor"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("crew-hire-crew_cook"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("crew-hire-crew_mechanic"));
            simulate.FrameUpdate();

            Assert.That(session.Profile.RecruitedCrewCount, Is.EqualTo(4));
            Assert.That(rootVisualElement.Q<Label>("crew-count-pill").text, Does.Contain("4 / 4"));
            Assert.That(rootVisualElement.Q<Label>("crew-supply-status-pill").text, Does.Contain("VERSORGT"));

            Button fifthHireBtn = rootVisualElement.Q<Button>("crew-hire-crew_weapons");
            Assert.That(fifthHireBtn, Is.Not.Null);
            Assert.That(fifthHireBtn.enabledSelf, Is.False, "5th crew hire must be disabled at 4/4 slot limit.");

            // Dismiss Mechanic -> hire Weapons Specialist
            ClickButton(rootVisualElement.Q<Button>("crew-dismiss-crew_mechanic"));
            simulate.FrameUpdate();
            Assert.That(session.Profile.HasCrewRole("crew_mechanic"), Is.False);

            ClickButton(rootVisualElement.Q<Button>("crew-hire-crew_weapons"));
            simulate.FrameUpdate();
            Assert.That(session.Profile.HasCrewRole("crew_weapons"), Is.True);
            Assert.That(session.Profile.RecruitedCrewCount, Is.EqualTo(4));

            // Simulate post-raid undersupply -> UI shows UNTERVERSORGT + NACHVERSORGEN button
            session.Profile.RemoveUpToFromStash("loot_canned_food", 99);
            session.Profile.RemoveUpToFromStash("loot_water_bottle", 99);
            CrewUpkeepResult upkeepFail = CrewSystem.ConsumePostRaidUpkeep(session.Profile, csCfg);
            Assert.That(upkeepFail.StatusAfter, Is.EqualTo(CrewSupplyStatus.Undersupplied));
            RefreshUi();
            simulate.FrameUpdate();

            Assert.That(rootVisualElement.Q<Label>("crew-supply-status-pill").text, Does.Contain("UNTERVERSORGT"));
            Button resupplyBtn = rootVisualElement.Q<Button>("crew-resupply-button");
            Assert.That(resupplyBtn, Is.Not.Null);
            Assert.That(resupplyBtn.ClassListContains("hidden"), Is.False);
            Assert.That(resupplyBtn.enabledSelf, Is.False, "Resupply button must be disabled while stash has no rations.");

            // Restock stash -> click NACHVERSORGEN -> Crew returns to VERSORGT
            session.Profile.AddToStash("loot_canned_food", 2);
            session.Profile.AddToStash("loot_water_bottle", 2);
            RefreshUi();
            simulate.FrameUpdate();
            Assert.That(resupplyBtn.enabledSelf, Is.True);
            ClickButton(resupplyBtn);
            simulate.FrameUpdate();

            Assert.That(CrewSystem.GetSupplyStatus(session.Profile), Is.EqualTo(CrewSupplyStatus.Supplied));
            Assert.That(rootVisualElement.Q<Label>("crew-supply-status-pill").text, Does.Contain("VERSORGT"));

            // 2. CHARAKTER TAB: Learn skills in all 4 disciplines, verify live bonuses & dynamic respec!
            ClickButton(rootVisualElement.Q<Button>("tab-character"));
            simulate.FrameUpdate();
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Character));

            Assert.That(rootVisualElement.Q<Label>("char-skillpoints-pill").text, Does.Contain("FREIE PUNKTE: 4"));
            Assert.That(ui.ActiveSkillDiscipline, Is.EqualTo(SkillDiscipline.Firearms));

            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_firearms_handling"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("skill-tab-melee"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_melee_basics"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("skill-tab-stealth"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_silent_step"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("skill-tab-logistics"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("skill-learn-skill_fast_scavenge"));
            simulate.FrameUpdate();

            Assert.That(session.Profile.GetSkillRank("skill_firearms_handling"), Is.EqualTo(1));
            Assert.That(session.Profile.GetSkillRank("skill_melee_basics"), Is.EqualTo(1));
            Assert.That(session.Profile.GetSkillRank("skill_silent_step"), Is.EqualTo(1));
            Assert.That(session.Profile.GetSkillRank("skill_fast_scavenge"), Is.EqualTo(1));
            Assert.That(rootVisualElement.Q<Label>("char-skillpoints-pill").text, Does.Contain("FREIE PUNKTE: 0"));
            VisualElement bonusesList = rootVisualElement.Q("char-active-bonuses-list");
            Assert.That(bonusesList, Is.Not.Null);
            Assert.That(bonusesList.childCount, Is.GreaterThanOrEqualTo(4),
                "Structured .bonus-entry-card layout should group active bonuses into at least 4 category cards.");
            Assert.That(bonusesList.Query(className: "bonus-stat-chip").ToList().Count, Is.GreaterThanOrEqualTo(6),
                "Expected at least 6 individual .bonus-stat-chip entries across the active bonus cards.");

            // Respec skills -> dynamic cost (100 + 25*4 = 200 CR) deducted, 4 SP returned!
            int expectedRespecCost = csCfg.ComputeRespecCostCredits(4);
            int creditsBeforeRespec = session.Profile.Credits;
            Button respecBtn = rootVisualElement.Q<Button>("char-respec-button");
            Assert.That(respecBtn, Is.Not.Null);
            Assert.That(respecBtn.enabledSelf, Is.True);
            Assert.That(respecBtn.text, Does.Contain($"{expectedRespecCost} CR"));
            ClickButton(respecBtn);
            simulate.FrameUpdate();

            Assert.That(session.Profile.Credits, Is.EqualTo(creditsBeforeRespec - expectedRespecCost));
            Assert.That(session.Profile.GetSkillRank("skill_firearms_handling"), Is.EqualTo(0));
            Assert.That(session.Profile.GetSkillRank("skill_silent_step"), Is.EqualTo(0));
            Assert.That(rootVisualElement.Q<Label>("char-skillpoints-pill").text, Does.Contain("FREIE PUNKTE: 4"));

            UnityEngine.Object.Destroy(hubGo);
            UnityEngine.Object.Destroy(camGo);
        }

        private void ClickButton(Button button)
        {
            Assert.That(button, Is.Not.Null, "Expected UI Toolkit button was null.");
            Assert.That(button.enabledSelf, Is.True, $"Button '{button.name}' is disabled.");
            Assert.That(button.layout.width, Is.GreaterThan(0f), $"Button '{button.name}' has zero layout width.");
            Assert.That(button.layout.height, Is.GreaterThan(0f), $"Button '{button.name}' has zero layout height.");
            simulate.Click(button);
        }
    }

    [TestFixture]
    public sealed class Milestone35EndToEndProgressionPlayModeTests
    {
        private string _tempRoot;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ZseGameApp.DestroySingletonForTests();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            if (!string.IsNullOrEmpty(_tempRoot) && Directory.Exists(_tempRoot))
            {
                try
                {
                    Directory.Delete(_tempRoot, recursive: true);
                }
                catch (IOException)
                {
                    // Ignore transient OS temp lock
                }
            }

            _tempRoot = null;
        }

        [UnityTest]
        public IEnumerator HubBunkerToRaid_MigratesV3SaveToV4_AppliesCrewAndSkillModifiersLiveInHubAndRaid_AndConsumesPostRaidRations()
        {
            ZseGameApp.DestroySingletonForTests();
            _tempRoot = Path.Combine(Path.GetTempPath(), "zse_m35_e2e_" + Guid.NewGuid().ToString("N"));
            string tempRoot = _tempRoot;
            Directory.CreateDirectory(tempRoot);

            try
            {
                string profilesDir = Path.Combine(tempRoot, "profiles");
                Directory.CreateDirectory(profilesDir);

                // Seed a legacy Schema v3 DRAKTON profile (XP 650 => Level 2 => 2 SP derived on load in v2!)
                const string legacyV3ProfileJson = @"{
  ""schemaVersion"": 3,
  ""profileId"": ""drakton"",
  ""displayName"": ""DRAKTON"",
  ""createdUtc"": ""2026-12-15T12:00:00Z"",
  ""lastPlayedUtc"": ""2026-12-15T20:45:00Z"",
  ""credits"": 2400,
  ""xp"": 650,
  ""raidsCompleted"": 4,
  ""raidsExtracted"": 4,
  ""raidsDied"": 0,
  ""isInfectedInHub"": false,
  ""secureContainerCapacity"": 2,
  ""backpackGridWidth"": 6,
  ""backpackGridHeight"": 5,
  ""secureGridWidth"": 2,
  ""secureGridHeight"": 2,
  ""stashGridWidth"": 10,
  ""stashGridHeight"": 12,
  ""stash"": [
    {""itemId"": ""melee_crowbar"", ""quantity"": 2},
    {""itemId"": ""gun_pistol_9mm"", ""quantity"": 2},
    {""itemId"": ""ammo_9mm"", ""quantity"": 48},
    {""itemId"": ""med_antidote"", ""quantity"": 1},
    {""itemId"": ""med_bandage"", ""quantity"": 2},
    {""itemId"": ""loot_canned_food"", ""quantity"": 3},
    {""itemId"": ""loot_water_bottle"", ""quantity"": 3}
  ],
  ""stashGridPlacements"": [],
  ""lastLoadout"": {
    ""takeMelee"": true,
    ""takeFirearm"": true,
    ""ammoCount"": 24,
    ""putAntidoteInSecureContainer"": true,
    ""bandageCount"": 1,
    ""medkitCount"": 0,
    ""foodCount"": 0,
    ""waterCount"": 0
  },
  ""selectedSectorId"": ""sector_01_lindenstrasse"",
  ""preferredTimeOfDay"": ""LateAutumnDay"",
  ""vehicleUnlocked"": false,
  ""bunkerWorkbenchLevel"": 1,
  ""bunkerMedbayLevel"": 1,
  ""bunkerGarageLevel"": 0,
  ""crewCount"": 1,
  ""traderReputation"": [
    {""traderId"": ""trader_medic"", ""tradeVolumeCredits"": 200}
  ]
}";
                File.WriteAllText(Path.Combine(profilesDir, "drakton.json"), legacyV3ProfileJson);

                AsyncOperation loadHub = SceneManager.LoadSceneAsync("Hub_Bunker", LoadSceneMode.Single);
                while (!loadHub.isDone) yield return null;
                yield return null;

                ZseGameApp app = ZseGameApp.Instance;
                Assert.That(app, Is.Not.Null);
                app.ConfigureIsolatedSaveStore(tempRoot, reloadCatalog: true);
                yield return null;

                Assert.That(app.ActiveProfile, Is.Not.Null);
                Assert.That(app.ActiveProfile.DisplayName, Is.EqualTo("DRAKTON"));

                // Derived skill points from existing 650 XP => Level 2 => 2 SP
                SkillPointSummary sp = SkillTreeSystem.ComputeSkillPoints(app.Session.Profile, app.CrewAndSkillsConfig);
                Assert.That(sp.PlayerLevel, Is.EqualTo(2));
                Assert.That(sp.AvailablePoints, Is.EqualTo(2));

                // Baseline Hub treatment cost (Medbay 1, no Medic) == 200 CR
                Assert.That(app.HubTreatmentCostCredits, Is.EqualTo(200));

                // Recruit Medic + Weapons + Armor + Cook, allocate 2 Tier-1 skills (Nahkampf-Wucht + Lautloser Schritt)
                Assert.That(app.TryHireCrewRole("crew_medic").Succeeded, Is.True);
                Assert.That(app.TryHireCrewRole("crew_weapons").Succeeded, Is.True);
                Assert.That(app.TryHireCrewRole("crew_armor").Succeeded, Is.True);
                Assert.That(app.TryHireCrewRole("crew_cook").Succeeded, Is.True);
                Assert.That(app.TryAllocateSkill("skill_melee_basics").Succeeded, Is.True);
                Assert.That(app.TryAllocateSkill("skill_silent_step").Succeeded, Is.True);

                // Medic (-20%) immediately drops Hub treatment cost from 200 CR to 160 CR!
                Assert.That(app.HubTreatmentCostCredits, Is.EqualTo(160));

                // Verify Schema v6 persisted on disk
                var verifyStore = new ProfileSaveStore(tempRoot);
                ProfileCatalogState diskCat = verifyStore.LoadCatalog();
                ProfileSaveRecord diskDrakton = diskCat.FindById("drakton");
                Assert.That(diskDrakton, Is.Not.Null);
                Assert.That(diskDrakton.SchemaVersion, Is.EqualTo(ProfileSaveRecord.CurrentSchemaVersion));
                Assert.That(diskDrakton.SkillTreeVersion, Is.EqualTo(ProfileSaveRecord.CurrentSkillTreeVersion));
                Assert.That(diskDrakton.RecruitedCrewRoles.Count, Is.EqualTo(4));
                Assert.That(diskDrakton.SkillRanks.Count, Is.EqualTo(2));

                // Deploy into Map01_Lindenstrasse and verify LIVE modifier wiring in RaidGameCoordinator!
                Assert.That(app.SelectSector("sector_01_lindenstrasse"), Is.True);
                Assert.That(app.DeployToSelectedSector(loadScene: true), Is.True);
                float loadDeadline = Time.realtimeSinceStartup + 10f;
                while (SceneManager.GetActiveScene().name != "Map01_Lindenstrasse" && Time.realtimeSinceStartup < loadDeadline)
                {
                    yield return null;
                }
                yield return null;
                yield return null;

                Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("Map01_Lindenstrasse"));
                RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
                Assert.That(coordinator, Is.Not.Null);
                Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));

                // 1) Infection timer extended: 420s base + 30s (Medic) = 450s!
                Assert.That(coordinator.Infection.ForceInfect(), Is.True);
                Assert.That(coordinator.Infection.RemainingSeconds, Is.EqualTo(450.0).Within(1.5));

                // 2) Combat melee damage boosted (+10% Weapons + 6% Nahkampf-Wucht = +16% -> 34 * 1.16 = 39)
                AttackAttemptResult meleeHit = coordinator.CombatBridge.RequestAttack(Vector3.forward);
                Assert.That(meleeHit.Succeeded, Is.True);
                Assert.That(meleeHit.Damage, Is.GreaterThan(34));

                // 3) Armor Specialist reduces incoming zombie damage (25 * 0.88 = 22 < 25)
                int appliedEnemyDmg = coordinator.CombatBridge.RequestApplyDamage(25);
                Assert.That(appliedEnemyDmg, Is.LessThan(25));

                // 4) Cook reduces hunger/thirst drain
                Assert.That(coordinator.Survival.ProgressionModifiers.HungerThirstDrainMultiplier, Is.LessThan(0.95f));

                // Complete extraction -> post-raid crew rations consumed (1 food, 2 water with Cook!) & saved to disk
                int foodBeforeExtract = app.Session.Profile.Stash.GetCount("loot_canned_food");
                int waterBeforeExtract = app.Session.Profile.Stash.GetCount("loot_water_bottle");
                Assert.That(coordinator.RequestCompleteExtraction(isInfected: false), Is.True);
                yield return null;

                Assert.That(app.Session.LastCrewUpkeep, Is.Not.Null);
                Assert.That(app.Session.LastCrewUpkeep.Consumed, Is.True);
                Assert.That(app.Session.Profile.Stash.GetCount("loot_canned_food"), Is.EqualTo(foodBeforeExtract - 1));
                Assert.That(app.Session.Profile.Stash.GetCount("loot_water_bottle"), Is.EqualTo(waterBeforeExtract - 2));
                Assert.That(CrewSystem.GetSupplyStatus(app.Session.Profile), Is.EqualTo(CrewSupplyStatus.Supplied));
            }
            finally
            {
                ZseGameApp.DestroySingletonForTests();
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, recursive: true);
                }
            }
        }
    }
}
