using System;
using System.Collections;
using System.Collections.Generic;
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
    public sealed class Milestone34UiPlayModeTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string HubBunkerUxmlPath = "Assets/_Project/UI/Hub/HubBunkerScreen.uxml";

        [UnityTest]
        public IEnumerator HubEconomyTabs_TraderBuySellRepUp_BunkerUpgrades_VehicleUnlock_AndCrafting_WorkViaUIToolkit()
        {
            var camGo = new GameObject("M34UiTestCam");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            var hubGo = new GameObject("M34HubUiTest");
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
            ProfileSaveRecord profileRec = catalog.CreateProfile("EconomyTester", itemsCfg, new DateTime(2026, 12, 15, 20, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(profileRec, itemsCfg);

            // Seed rich test resources so all flows can be exercised cleanly
            session.Profile.AddCredits(2500);
            session.Profile.AddToStash("loot_electronics", 8);
            session.Profile.AddToStash("loot_scrap_metal", 16);
            session.Profile.AddToStash("loot_med_supplies", 6);
            session.Profile.AddToStash("loot_vehicle_parts", 5);
            session.Profile.AddToStash("loot_fuel_canister", 1);

            void RefreshUi()
            {
                catalog.UpdateProfileFromSession(
                    profileRec.ProfileId,
                    session,
                    itemsCfg.CreateDefaultLoadoutSelection(),
                    ui.SelectedSectorId,
                    RaidTimeOfDayPreset.LateAutumnDay,
                    DateTime.UtcNow);
                int cost = bunkerCfg.GetHubTreatmentCostCredits(session.Profile.BunkerMedbayLevel);
                ui.ApplyState(catalog, session, sectorsCfg, cost, tradersCfg, bunkerCfg);
            }

            ui.TraderBuyRequested += (traderId, offerId) =>
            {
                TradeTransactionResult res = TraderService.TryBuyOffer(session.Profile, traderId, offerId, tradersCfg, itemsCfg);
                ui.SetTraderFeedback(res.MessageDe, !res.Succeeded);
                RefreshUi();
            };
            ui.TraderSellRequested += (traderId, itemId, qty) =>
            {
                TradeTransactionResult res = TraderService.TrySellFromStash(session.Profile, traderId, itemId, qty, tradersCfg, itemsCfg);
                ui.SetTraderFeedback(res.MessageDe, !res.Succeeded);
                RefreshUi();
            };
            ui.BunkerStationUpgradeRequested += station =>
            {
                BunkerActionResult res = BunkerProgressionService.TryUpgradeStation(session.Profile, station, bunkerCfg);
                ui.SetBunkerFeedback(res.MessageDe, !res.Succeeded);
                RefreshUi();
            };
            ui.VehicleUnlockRequested += () =>
            {
                BunkerActionResult res = BunkerProgressionService.TryUnlockVehicle(session.Profile, bunkerCfg);
                ui.SetBunkerFeedback(res.MessageDe, !res.Succeeded);
                RefreshUi();
            };
            ui.CraftRecipeRequested += recipeId =>
            {
                CraftExecutionResult res = CraftingSystem.TryCraft(session.Profile, recipeId, bunkerCfg, itemsCfg);
                ui.SetCraftingFeedback(res.MessageDe, !res.Succeeded);
                RefreshUi();
            };

            ui.SetMainMenuVisible(false);
            RefreshUi();
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            // 1. HÄNDLER TAB: Buy bandage, sell med_supplies to Dr. Mara Lindner to trigger Rep Level 2, then buy Tier-2 medkit!
            ClickButton(rootVisualElement.Q<Button>("tab-traders"));
            simulate.FrameUpdate();
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Traders));

            Button medicMedkitLocked = rootVisualElement.Q<Button>("trader-buy-medic_medkit");
            Assert.That(medicMedkitLocked, Is.Not.Null);
            Assert.That(medicMedkitLocked.enabledSelf, Is.False, "Tier-2 medkit must be locked at Rep Level 1.");
            Assert.That(medicMedkitLocked.layout.width, Is.GreaterThan(0f));

            Button buyBandageBtn = rootVisualElement.Q<Button>("trader-buy-medic_bandage");
            Assert.That(buyBandageBtn, Is.Not.Null);
            Assert.That(buyBandageBtn.enabledSelf, Is.True);
            int creditsBefore = session.Profile.Credits;
            ClickButton(buyBandageBtn);
            simulate.FrameUpdate();
            Assert.That(session.Profile.Credits, Is.EqualTo(creditsBefore - 45));

            // Sell all 6 med_supplies to Dr. Mara Lindner -> pushes volume past 350 CR,
            // Dual-Gate Light still requires >= 1 completed contract before Rep Level 2 unlocks!
            Button sellAllMedSup = rootVisualElement.Q<Button>("trader-sell-all-loot_med_supplies");
            Assert.That(sellAllMedSup, Is.Not.Null);
            ClickButton(sellAllMedSup);
            simulate.FrameUpdate();
            TraderDefinition medicTrader = tradersCfg.FindById("trader_medic");
            Assert.That(session.Profile.GetTraderVolume("trader_medic"), Is.GreaterThanOrEqualTo(medicTrader.RepLevel2VolumeCredits));
            Assert.That(medicTrader.GetReputationLevel(session.Profile), Is.EqualTo(1), "Dual-Gate Light must keep Rep Level 1 until at least 1 contract is completed.");
            Assert.That(rootVisualElement.Q<Button>("trader-buy-medic_medkit").enabledSelf, Is.False, "Tier-2 medkit must stay locked without a completed contract.");

            // Complete 1 contract for Dr. Mara Lindner -> Dual-Gate Light satisfied -> Rep Level 2 unlocked!
            session.Profile.AddTraderContractCompletion("trader_medic", 25);
            RefreshUi();
            simulate.FrameUpdate();
            Assert.That(medicTrader.GetReputationLevel(session.Profile), Is.GreaterThanOrEqualTo(2));

            // Tier-2 supplies button is now enabled and purchasable (5-tier progression #177: supplies @ Rep 2, medkit @ Rep 3)!
            Button medicSuppliesUnlocked = rootVisualElement.Q<Button>("trader-buy-medic_supplies");
            Assert.That(medicSuppliesUnlocked, Is.Not.Null);
            Assert.That(medicSuppliesUnlocked.enabledSelf, Is.True, "Tier-2 med supplies must unlock after reaching Rep Level 2.");
            int suppliesBefore = session.Profile.Stash.GetCount("loot_med_supplies");
            ClickButton(medicSuppliesUnlocked);
            simulate.FrameUpdate();
            Assert.That(session.Profile.Stash.GetCount("loot_med_supplies"), Is.EqualTo(suppliesBefore + 1));

            // Advance to Rep Level 3 -> Tier-3 medkit unlocks and is purchasable!
            session.Profile.AddTraderVolume("trader_medic", Math.Max(0, medicTrader.RepLevel3VolumeCredits - session.Profile.GetTraderVolume("trader_medic")));
            session.Profile.AddTraderContractCompletion("trader_medic", 25);
            RefreshUi();
            simulate.FrameUpdate();
            Assert.That(medicTrader.GetReputationLevel(session.Profile), Is.GreaterThanOrEqualTo(3));
            Button medicMedkitUnlocked = rootVisualElement.Q<Button>("trader-buy-medic_medkit");
            Assert.That(medicMedkitUnlocked, Is.Not.Null);
            Assert.That(medicMedkitUnlocked.enabledSelf, Is.True, "Tier-3 medkit must unlock after reaching Rep Level 3.");
            int medkitsBefore = session.Profile.Stash.GetCount("loot_med_kit");
            ClickButton(medicMedkitUnlocked);
            simulate.FrameUpdate();
            Assert.That(session.Profile.Stash.GetCount("loot_med_kit"), Is.EqualTo(medkitsBefore + 1));

            // Switch to Tarek Novak & buy scrap bundle
            ClickButton(rootVisualElement.Q<Button>("trader-select-trader_tech"));
            simulate.FrameUpdate();
            Assert.That(ui.SelectedTraderId, Is.EqualTo("trader_tech"));
            ClickButton(rootVisualElement.Q<Button>("trader-buy-tech_scrap_bundle"));
            simulate.FrameUpdate();

            // 2. BUNKER TAB: Upgrade Workbench (1->2), Medbay (1->2->3), Garage (0->1), Workbench (2->3), Garage (1->2)
            // Issue #118: Station upgrades strictly require materials + credits (seed exact tier costs per step so vehicle/craft assertions stay intact).
            static void SeedTier(PlayerProfileState p, BunkerAndCraftingConfig cfg, BunkerStationType st, int targetLvl)
            {
                BunkerStationTier t = cfg.GetStation(st).GetTierForTargetLevel(targetLvl);
                p.AddCredits(t.CreditsCost);
                foreach (ItemStack m in t.RequiredMaterials) p.AddToStash(m.ItemId, m.Quantity);
            }

            ClickButton(rootVisualElement.Q<Button>("tab-bunker"));
            simulate.FrameUpdate();
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Bunker));

            SeedTier(session.Profile, bunkerCfg, BunkerStationType.Workbench, 2);
            RefreshUi();
            simulate.FrameUpdate();

            ClickButton(rootVisualElement.Q<Button>("bunker-focus-workbench-btn"));
            simulate.FrameUpdate();
            Button wbUpgradeBtn = rootVisualElement.Q<Button>("bunker-upgrade-workbench-btn");
            Assert.That(wbUpgradeBtn, Is.Not.Null);
            Assert.That(wbUpgradeBtn.enabledSelf, Is.True);
            ClickButton(wbUpgradeBtn);
            simulate.FrameUpdate();
            Assert.That(session.Profile.BunkerWorkbenchLevel, Is.EqualTo(2));

            // High XP alone must NOT unlock Medbay/Garage; seed exact materials + credits per tier (Issue #118)
            session.Profile.AddXp(csCfg.LevelCurve.GetTotalXpForLevel(3));
            SeedTier(session.Profile, bunkerCfg, BunkerStationType.Medbay, 2);
            RefreshUi();
            simulate.FrameUpdate();

            ClickButton(rootVisualElement.Q<Button>("bunker-focus-medbay-btn"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("bunker-upgrade-medbay-btn"));
            simulate.FrameUpdate();
            Assert.That(session.Profile.BunkerMedbayLevel, Is.EqualTo(2));

            SeedTier(session.Profile, bunkerCfg, BunkerStationType.Medbay, 3);
            RefreshUi();
            simulate.FrameUpdate();

            ClickButton(rootVisualElement.Q<Button>("bunker-upgrade-medbay-btn"));
            simulate.FrameUpdate();
            Assert.That(session.Profile.BunkerMedbayLevel, Is.EqualTo(3));

            SeedTier(session.Profile, bunkerCfg, BunkerStationType.Garage, 1);
            RefreshUi();
            simulate.FrameUpdate();

            ClickButton(rootVisualElement.Q<Button>("bunker-focus-garage-btn"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("bunker-upgrade-garage-btn"));
            simulate.FrameUpdate();
            Assert.That(session.Profile.BunkerGarageLevel, Is.EqualTo(1));

            // 3a. CRAFTING exploit-guard: craft_vehicle_parts must stay locked at Workbench St. 2
            ClickButton(rootVisualElement.Q<Button>("tab-crafting"));
            simulate.FrameUpdate();
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Crafting));
            Button craftVehPartsLockedBtn = rootVisualElement.Q<Button>("craft-btn-craft_vehicle_parts");
            Assert.That(craftVehPartsLockedBtn, Is.Not.Null);
            Assert.That(craftVehPartsLockedBtn.enabledSelf, Is.False, "Vehicle parts crafting must stay locked at Workbench St. 2.");

            // Upgrade Workbench 2->3 and Garage 1->2 (vehicle assembly requires Garage St. 2)
            ClickButton(rootVisualElement.Q<Button>("tab-bunker"));
            SeedTier(session.Profile, bunkerCfg, BunkerStationType.Workbench, 3);
            SeedTier(session.Profile, bunkerCfg, BunkerStationType.Garage, 2);
            RefreshUi();
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("bunker-focus-workbench-btn"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("bunker-upgrade-workbench-btn"));
            simulate.FrameUpdate();
            Assert.That(session.Profile.BunkerWorkbenchLevel, Is.EqualTo(3));
            ClickButton(rootVisualElement.Q<Button>("bunker-focus-garage-btn"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("bunker-upgrade-garage-btn"));
            simulate.FrameUpdate();
            Assert.That(session.Profile.BunkerGarageLevel, Is.EqualTo(2));

            // 3b. CRAFTING TAB: Workbench St. 3 unlocked -> craft 1x loot_vehicle_parts (now have 6x total!)
            ClickButton(rootVisualElement.Q<Button>("tab-crafting"));
            simulate.FrameUpdate();
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Crafting));

            Button craftVehPartsBtn = rootVisualElement.Q<Button>("craft-btn-craft_vehicle_parts");
            Assert.That(craftVehPartsBtn, Is.Not.Null);
            Assert.That(craftVehPartsBtn.enabledSelf, Is.True, "Workbench St. 3 must unlock vehicle parts crafting.");
            ClickButton(craftVehPartsBtn);
            simulate.FrameUpdate();
            Assert.That(session.Profile.Stash.GetCount("loot_vehicle_parts"), Is.EqualTo(6));

            // 4. BUNKER TAB: Now Garage >= 2, 6x vehicle parts, >=8x scrap metal, >=4x electronics, 1x fuel canister, >=1200 CR -> UNLOCK VEHICLE!
            ClickButton(rootVisualElement.Q<Button>("tab-bunker"));
            simulate.FrameUpdate();
            Button unlockVehicleBtn = rootVisualElement.Q<Button>("bunker-unlock-vehicle-btn");
            Assert.That(unlockVehicleBtn, Is.Not.Null);
            Assert.That(unlockVehicleBtn.enabledSelf, Is.True);
            ClickButton(unlockVehicleBtn);
            simulate.FrameUpdate();
            Assert.That(session.Profile.VehicleUnlocked, Is.True);
            Assert.That(session.Profile.Stash.GetCount(SectorCatalogConfig.FuelCanisterItemId), Is.EqualTo(0));

            // 5a. EINSATZ TAB: With vehicle unlocked but 0 fuel canisters -> FUEL_REQUIRED blocker with Tarek Novak jump!
            ClickButton(rootVisualElement.Q<Button>("tab-deploy"));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("sector-pin-sector_04_klinik"));
            simulate.FrameUpdate();
            Label transportBadge = rootVisualElement.Q<Label>("deploy-transport-badge");
            Assert.That(transportBadge, Is.Not.Null);
            Assert.That(transportBadge.text, Is.EqualTo("FAHRZEUG BEREIT"));
            Assert.That(rootVisualElement.Q<Label>("deploy-status-badge").text, Is.EqualTo("GESPERRT · SPRIT"));
            VisualElement fuelCell = rootVisualElement.Q("deploy-fuel-cell");
            Assert.That(fuelCell, Is.Not.Null);
            Assert.That(fuelCell.ClassListContains("hidden"), Is.False);
            Assert.That(fuelCell.ClassListContains("fuel-missing"), Is.True);
            Assert.That(rootVisualElement.Q<Label>("deploy-blocker-title").text, Is.EqualTo("BENZINKANISTER BENÖTIGT"));
            SectorDeployCheck klinikNoFuel = sectorsCfg.EvaluateDeployment("sector_04_klinik", session.Profile, isInfectedInHub: false);
            Assert.That(klinikNoFuel.CanDeploy, Is.False);
            Assert.That(klinikNoFuel.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeFuelRequired));
            Button startRaidBtn = rootVisualElement.Q<Button>("deploy-start-raid-button");
            Assert.That(startRaidBtn, Is.Not.Null);
            Assert.That(startRaidBtn.enabledSelf, Is.False, "Sector 04 Klinik must block deploy without a fuel canister.");

            Button blockerActionBtn = rootVisualElement.Q<Button>("deploy-blocker-action-btn");
            Assert.That(blockerActionBtn, Is.Not.Null);
            Assert.That(blockerActionBtn.text, Is.EqualTo("Händler öffnen →"));
            ClickButton(blockerActionBtn);
            simulate.FrameUpdate();
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Traders));
            Assert.That(ui.SelectedTraderId, Is.EqualTo("trader_tech"));

            // 5b. Add 1x fuel canister -> Sector 04 Klinik becomes deployable with green fuel status!
            session.Profile.AddToStash(SectorCatalogConfig.FuelCanisterItemId, 1);
            RefreshUi();
            ClickButton(rootVisualElement.Q<Button>("tab-deploy"));
            simulate.FrameUpdate();
            Assert.That(fuelCell.ClassListContains("fuel-ready"), Is.True);
            Assert.That(rootVisualElement.Q<Label>("deploy-status-badge").text, Is.EqualTo("EINSATZBEREIT"));
            SectorDeployCheck klinikDeploy = sectorsCfg.EvaluateDeployment("sector_04_klinik", profileRec, isInfectedInHub: false);
            Assert.That(klinikDeploy.CanDeploy, Is.True);
            Assert.That(klinikDeploy.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeOk));
            Assert.That(startRaidBtn.enabledSelf, Is.True, "Sector 04 Klinik must be deployable once vehicle & fuel canister are available.");

            UnityEngine.Object.Destroy(hubGo);
            UnityEngine.Object.Destroy(camGo);
        }

        private static void ClickButton(Button button)
        {
            Assert.That(button, Is.Not.Null, "Attempted to click a null UI Toolkit Button.");
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = button;
            button.SendEvent(evt);
        }
    }

    [TestFixture]
    public sealed class Milestone34EndToEndHubAndLootPlayModeTests
    {
        private string _tempSaveRoot;

        [SetUp]
        public void SetUp()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "ZSE_M34_Test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ZseGameApp.DestroySingletonForTests();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            if (!string.IsNullOrEmpty(_tempSaveRoot) && Directory.Exists(_tempSaveRoot))
            {
                try
                {
                    Directory.Delete(_tempSaveRoot, recursive: true);
                }
                catch (IOException)
                {
                    // Ignore transient OS lock
                }
            }
        }

        [UnityTest]
        public IEnumerator HubBunker_V2DraktonMigration_EconomyPersistenceV3_VehicleSectorUnlock_AndMap01Map02Loot_WorkEndToEnd()
        {
            // Seed a real legacy v2 DRAKTON profile on disk before loading Hub_Bunker!
            string profilesDir = Path.Combine(_tempSaveRoot, "profiles");
            Directory.CreateDirectory(profilesDir);
            const string legacyDraktonV2 = @"{
  ""schemaVersion"": 2,
  ""profileId"": ""drakton"",
  ""displayName"": ""DRAKTON"",
  ""createdUtc"": ""2026-12-15T12:00:00Z"",
  ""lastPlayedUtc"": ""2026-12-15T15:00:00Z"",
  ""credits"": 2400,
  ""xp"": 1600,
  ""raidsCompleted"": 4,
  ""raidsExtracted"": 4,
  ""raidsDied"": 0,
  ""isInfectedInHub"": true,
  ""secureContainerCapacity"": 2,
  ""backpackGridWidth"": 6,
  ""backpackGridHeight"": 5,
  ""secureGridWidth"": 2,
  ""secureGridHeight"": 2,
  ""stashGridWidth"": 10,
  ""stashGridHeight"": 12,
  ""stash"": [
    {""itemId"": ""ammo_9mm"", ""quantity"": 36},
    {""itemId"": ""loot_electronics"", ""quantity"": 4},
    {""itemId"": ""loot_med_supplies"", ""quantity"": 4},
    {""itemId"": ""loot_scrap_metal"", ""quantity"": 8},
    {""itemId"": ""loot_vehicle_parts"", ""quantity"": 6},
    {""itemId"": ""loot_fuel_canister"", ""quantity"": 2}
  ],
  ""stashGridPlacements"": [],
  ""lastLoadout"": {
    ""takeMelee"": true,
    ""takeFirearm"": true,
    ""ammoCount"": 24,
    ""putAntidoteInSecureContainer"": true,
    ""bandageCount"": 1,
    ""medkitCount"": 0,
    ""foodCount"": 1,
    ""waterCount"": 1
  },
  ""selectedSectorId"": ""sector_01_lindenstrasse"",
  ""preferredTimeOfDay"": ""LateAutumnDay"",
  ""vehicleUnlocked"": false,
  ""bunkerWorkbenchLevel"": 1,
  ""bunkerMedbayLevel"": 1,
  ""bunkerGarageLevel"": 0,
  ""crewCount"": 1
}";
            File.WriteAllText(Path.Combine(profilesDir, "drakton.json"), legacyDraktonV2);

            AsyncOperation loadHub = SceneManager.LoadSceneAsync("Hub_Bunker", LoadSceneMode.Single);
            while (!loadHub.isDone) yield return null;
            yield return null;
            yield return null;

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            Assert.That(app, Is.Not.Null);
            Assert.That(ui, Is.Not.Null);
            Assert.That(sceneCtrl, Is.Not.Null);

            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            sceneCtrl.PushStateToUi();
            yield return null;

            // Verify legacy v2 DRAKTON recovered cleanly
            Assert.That(app.ActiveProfile, Is.Not.Null);
            Assert.That(app.ActiveProfile.DisplayName, Is.EqualTo("DRAKTON"));
            Assert.That(app.HubTreatmentCostCredits, Is.EqualTo(200), "Medbay St. 1 treatment cost must be 200 CR.");

            ClickButton(ui.Root.Q<Button>("enter-hub-button"));
            yield return null;

            // Upgrade Medbay St. 1 -> 2 -> 3 strictly via materials + credits (Issue #118) => Hub treatment drops 200 -> 140 -> 90 CR!
            static void SeedDraktonTier(PlayerProfileState p, BunkerAndCraftingConfig cfg, BunkerStationType st, int targetLvl)
            {
                BunkerStationTier t = cfg.GetStation(st).GetTierForTargetLevel(targetLvl);
                p.AddCredits(t.CreditsCost);
                foreach (ItemStack m in t.RequiredMaterials) p.AddToStash(m.ItemId, m.Quantity);
            }

            ClickButton(ui.Root.Q<Button>("tab-bunker"));
            yield return null;
            ClickButton(ui.Root.Q<Button>("bunker-focus-medbay-btn"));
            yield return null;
            SeedDraktonTier(app.Session.Profile, app.BunkerConfig, BunkerStationType.Medbay, 2);
            sceneCtrl.PushStateToUi();
            yield return null;
            ClickButton(ui.Root.Q<Button>("bunker-upgrade-medbay-btn"));
            yield return null;
            Assert.That(app.HubTreatmentCostCredits, Is.EqualTo(140));
            SeedDraktonTier(app.Session.Profile, app.BunkerConfig, BunkerStationType.Medbay, 3);
            sceneCtrl.PushStateToUi();
            yield return null;
            ClickButton(ui.Root.Q<Button>("bunker-upgrade-medbay-btn"));
            yield return null;
            Assert.That(app.HubTreatmentCostCredits, Is.EqualTo(90));

            // Pay reduced 90 CR treatment while infected!
            int creditsBeforeTreat = app.Session.Profile.Credits;
            ClickButton(ui.Root.Q<Button>("bunker-medbay-treat-button"));
            yield return null;
            Assert.That(app.Session.Profile.IsInfectedInHub, Is.False);
            Assert.That(app.Session.Profile.Credits, Is.EqualTo(creditsBeforeTreat - 90));

            // Upgrade Garage 0 -> 1 -> 2 & unlock Vehicle -> lifts VEHICLE_REQUIRED on Sectors 04-06 (1 fuel canister left for deployment)!
            ClickButton(ui.Root.Q<Button>("bunker-focus-garage-btn"));
            yield return null;
            SeedDraktonTier(app.Session.Profile, app.BunkerConfig, BunkerStationType.Garage, 1);
            sceneCtrl.PushStateToUi();
            yield return null;
            ClickButton(ui.Root.Q<Button>("bunker-upgrade-garage-btn"));
            yield return null;
            SeedDraktonTier(app.Session.Profile, app.BunkerConfig, BunkerStationType.Garage, 2);
            sceneCtrl.PushStateToUi();
            yield return null;
            ClickButton(ui.Root.Q<Button>("bunker-upgrade-garage-btn"));
            yield return null;
            Assert.That(app.Session.Profile.BunkerGarageLevel, Is.EqualTo(2));
            ClickButton(ui.Root.Q<Button>("bunker-unlock-vehicle-btn"));
            yield return null;
            Assert.That(app.Session.Profile.VehicleUnlocked, Is.True);
            Assert.That(app.Session.Profile.Stash.GetCount(SectorCatalogConfig.FuelCanisterItemId), Is.EqualTo(1));

            ClickButton(ui.Root.Q<Button>("tab-deploy"));
            yield return null;
            ClickButton(ui.Root.Q<Button>("sector-pin-sector_04_klinik"));
            yield return null;
            SectorDeployCheck klinikAfterUnlock = app.EvaluateSelectedSectorDeployment();
            Assert.That(klinikAfterUnlock.CanDeploy, Is.True);
            Assert.That(klinikAfterUnlock.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeOk));
            Button startRaidAfterUnlock = ui.Root.Q<Button>("deploy-start-raid-button");
            Assert.That(startRaidAfterUnlock, Is.Not.Null);
            Assert.That(startRaidAfterUnlock.enabledSelf, Is.True, "Sector 04 Klinik must be deployable after vehicle unlock.");

            // Trade with Hagen Brandt & Craft bandages -> verify immediate v3 disk persistence
            ClickButton(ui.Root.Q<Button>("tab-traders"));
            yield return null;
            ClickButton(ui.Root.Q<Button>("trader-select-trader_quartermaster"));
            yield return null;
            ClickButton(ui.Root.Q<Button>("trader-buy-qm_ammo_12"));
            yield return null;

            ClickButton(ui.Root.Q<Button>("tab-crafting"));
            yield return null;
            // Issue #178: Crafting defaults to Werkbank (no 'Alle' tab) — switch to Medbay for craft_bandage.
            ClickButton(ui.Root.Q<Button>("crafting-filter-medbay"));
            yield return null;
            ClickButton(ui.Root.Q<Button>("craft-btn-craft_bandage"));
            yield return null;

            // Reload fresh store from disk -> verify schema v3, trader volume, bunker levels & vehicle unlock persisted!
            var diskStore = new ProfileSaveStore(_tempSaveRoot);
            ProfileCatalogState diskCatalog = diskStore.LoadCatalog();
            ProfileSaveRecord diskDrakton = diskCatalog.FindById("drakton");
            Assert.That(diskDrakton, Is.Not.Null);
            Assert.That(diskDrakton.SchemaVersion, Is.EqualTo(ProfileSaveRecord.CurrentSchemaVersion));
            Assert.That(diskDrakton.BunkerMedbayLevel, Is.EqualTo(3));
            Assert.That(diskDrakton.BunkerGarageLevel, Is.EqualTo(2));
            Assert.That(diskDrakton.VehicleUnlocked, Is.True);
            Assert.That(diskDrakton.GetStashItemCount(SectorCatalogConfig.FuelCanisterItemId), Is.EqualTo(1));
            Assert.That(diskDrakton.TraderReputation.Count, Is.GreaterThanOrEqualTo(1));

            // Verify Map01_Lindenstrasse & Map02_Altstadt contain the new economy loot items alongside survival loot!
            AsyncOperation loadMap01 = SceneManager.LoadSceneAsync("Map01_Lindenstrasse", LoadSceneMode.Single);
            while (!loadMap01.isDone) yield return null;
            yield return null;
            AssertSceneHasEconomyAndSurvivalLoot("Map01_Lindenstrasse");

            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            AsyncOperation loadMap02 = SceneManager.LoadSceneAsync("Map02_Altstadt", LoadSceneMode.Single);
            while (!loadMap02.isDone) yield return null;
            yield return null;
            AssertSceneHasEconomyAndSurvivalLoot("Map02_Altstadt");
        }

        private static void AssertSceneHasEconomyAndSurvivalLoot(string sceneLabel)
        {
            LargeMapWorldRuntime rt = UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(rt, Is.Not.Null, $"{sceneLabel} missing LargeMapWorldRuntime.");
            Assert.That(rt.CandidateLootSlots.Count, Is.GreaterThanOrEqualTo(60), $"{sceneLabel} expected >= 60 CandidateLootSlots.");

            var candidateSpecs = new List<LootCandidateSlotSpec>(rt.CandidateLootSlots.Count);
            for (int i = 0; i < rt.CandidateLootSlots.Count; i++)
            {
                MapLootCandidateSlot s = rt.CandidateLootSlots[i];
                if (s.SlotId <= 0) continue;
                candidateSpecs.Add(new LootCandidateSlotSpec(
                    s.SlotId,
                    s.BuildingId ?? string.Empty,
                    (LootBuildingClass)s.BuildingClass,
                    (LootRoomType)s.RoomType,
                    new SimVector3(s.WorldPosition.x, s.WorldPosition.y, s.WorldPosition.z),
                    s.YawDegrees,
                    s.MaxFootprintWidth > 0f ? s.MaxFootprintWidth : 1.5f,
                    s.MaxFootprintDepth > 0f ? s.MaxFootprintDepth : 1.0f,
                    s.AllowedVisualKindsMask,
                    s.IsOutdoorCurated,
                    s.DisplayContextLabel ?? string.Empty,
                    s.AllowPrivateSafe));
            }

            LootSystemConfig lootCfg = rt.LoadLootSystemConfig();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            int antidoteRuns = 0;
            const int sampleSeeds = 200;
            for (int s = 1; s <= sampleSeeds; s++)
            {
                List<PlannedContainerSpawn> planned = RaidLootContainerPlanner.PlanContainers(
                    s * 7919 + 31,
                    rt.SectorId,
                    isNight: false,
                    candidateSpecs,
                    lootCfg);
                bool runHasAntidote = false;
                for (int pi = 0; pi < planned.Count; pi++)
                {
                    IReadOnlyList<LootContainerSlotItem> items = planned[pi].Items;
                    for (int ii = 0; ii < items.Count; ii++)
                    {
                        string id = items[ii].ItemId;
                        if (!string.IsNullOrWhiteSpace(id))
                        {
                            ids.Add(id);
                            if (string.Equals(id, "med_antidote", StringComparison.Ordinal))
                            {
                                runHasAntidote = true;
                            }
                        }
                    }
                }

                if (runHasAntidote) antidoteRuns++;
            }

            // Survival items (M3.3 intact, reachable across raid seeds; med_antidote never 100% guaranteed per run)
            Assert.That(ids.Contains("med_bandage"), Is.True, $"{sceneLabel} missing med_bandage");
            Assert.That(ids.Contains("loot_med_kit"), Is.True, $"{sceneLabel} missing loot_med_kit");
            Assert.That(ids.Contains("loot_canned_food"), Is.True, $"{sceneLabel} missing loot_canned_food");
            Assert.That(ids.Contains("loot_water_bottle"), Is.True, $"{sceneLabel} missing loot_water_bottle");
            Assert.That(ids.Contains("med_antidote"), Is.True, $"{sceneLabel} missing med_antidote across {sampleSeeds} seeds");
            Assert.That(antidoteRuns, Is.LessThan(sampleSeeds), $"{sceneLabel}: med_antidote must not be 100% guaranteed every run.");

            // Economy items (M3.4)
            Assert.That(ids.Contains("loot_vehicle_parts"), Is.True, $"{sceneLabel} missing loot_vehicle_parts");
            Assert.That(ids.Contains("loot_scrap_metal"), Is.True, $"{sceneLabel} missing loot_scrap_metal");
            Assert.That(ids.Contains("loot_med_supplies"), Is.True, $"{sceneLabel} missing loot_med_supplies");
        }

        private static void ClickButton(Button button)
        {
            Assert.That(button, Is.Not.Null, "Attempted to click a null UI Toolkit Button.");
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = button;
            button.SendEvent(evt);
        }
    }
}
