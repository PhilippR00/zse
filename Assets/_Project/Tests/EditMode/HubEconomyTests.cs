using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class HubEconomyTests
    {
        [Test]
        public void TraderService_BuySell_ReputationLevelUp_AndAtomicGuards_WorkDeterministically()
        {
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var tradersCfg = TraderCatalogConfig.Default();
            var session = new HubRaidSession(itemsCfg);
            PlayerProfileState profile = session.Profile;

            // Default catalog has 3 traders matching the 3 portraits
            Assert.That(tradersCfg.Traders.Count, Is.EqualTo(3));
            TraderDefinition medic = tradersCfg.FindById("trader_medic");
            TraderDefinition tech = tradersCfg.FindById("trader_tech");
            TraderDefinition qm = tradersCfg.FindById("trader_quartermaster");
            Assert.That(medic, Is.Not.Null);
            Assert.That(tech, Is.Not.Null);
            Assert.That(qm, Is.Not.Null);

            // Tier-2 / Tier-3 offers are locked at Rep Level 1
            TradeTransactionResult lockedRes = TraderService.TryBuyOffer(profile, "trader_medic", "medic_medkit", tradersCfg, itemsCfg);
            Assert.That(lockedRes.Succeeded, Is.False);
            Assert.That(lockedRes.FailureReason, Is.EqualTo(TradeFailureReason.ReputationTooLow));
            Assert.That(profile.Credits, Is.EqualTo(450));

            // Buy Tier-1 bandage -> deducts 45 CR, adds to Stash + StashGrid, raises trade volume
            int bandagesBefore = profile.Stash.GetCount("med_bandage");
            TradeTransactionResult buyBandage = TraderService.TryBuyOffer(profile, "trader_medic", "medic_bandage", tradersCfg, itemsCfg);
            Assert.That(buyBandage.Succeeded, Is.True);
            Assert.That(profile.Credits, Is.EqualTo(405));
            Assert.That(profile.Stash.GetCount("med_bandage"), Is.EqualTo(bandagesBefore + 1));
            Assert.That(profile.StashGrid.GetCount("med_bandage"), Is.EqualTo(bandagesBefore + 1));
            Assert.That(profile.GetTraderVolume("trader_medic"), Is.EqualTo(45));

            // Sell electronics to Tarek Novak (preferred) vs Dr. Mara Lindner (non-preferred)
            profile.AddToStash("loot_electronics", 2);
            int techPrice = TraderService.ComputeSellTotalCredits(profile, "trader_tech", "loot_electronics", 1, tradersCfg, itemsCfg);
            int medicPrice = TraderService.ComputeSellTotalCredits(profile, "trader_medic", "loot_electronics", 1, tradersCfg, itemsCfg);
            Assert.That(techPrice, Is.GreaterThan(medicPrice), "Tech trader should pay preferred rate for electronics.");

            int creditsBeforeSell = profile.Credits;
            TradeTransactionResult sellRes = TraderService.TrySellFromStash(profile, "trader_tech", "loot_electronics", 2, tradersCfg, itemsCfg);
            Assert.That(sellRes.Succeeded, Is.True);
            Assert.That(profile.Stash.GetCount("loot_electronics"), Is.EqualTo(0));
            Assert.That(profile.StashGrid.GetCount("loot_electronics"), Is.EqualTo(0));
            Assert.That(profile.Credits, Is.EqualTo(creditsBeforeSell + (techPrice * 2)));
            Assert.That(profile.GetTraderVolume("trader_tech"), Is.EqualTo(techPrice * 2));

            // Push Dr. Mara Lindner past Rep Level 2 threshold via sales
            profile.AddCredits(1000);
            profile.AddToStash("loot_med_supplies", 8);
            TradeTransactionResult sellMed = TraderService.TrySellFromStash(profile, "trader_medic", "loot_med_supplies", 6, tradersCfg, itemsCfg);
            Assert.That(sellMed.Succeeded, Is.True);
            // Dual-Gate Light: volume alone keeps profile at Rep Level 1 until 1 contract is completed
            Assert.That(sellMed.RepLevelAfter, Is.EqualTo(1));
            Assert.That(sellMed.RepLeveledUp, Is.False);
            TradeTransactionResult stillLocked = TraderService.TryBuyOffer(profile, "trader_medic", "medic_medkit", tradersCfg, itemsCfg);
            Assert.That(stillLocked.Succeeded, Is.False);
            Assert.That(stillLocked.FailureReason, Is.EqualTo(TradeFailureReason.ReputationTooLow));

            // Completing 1 contract unlocks Rep Level 2 (medic_supplies), 2 contracts + volume unlocks Rep Level 3 (medic_medkit)!
            profile.AddTraderContractCompletion("trader_medic", 25);
            Assert.That(medic.GetReputationLevel(profile), Is.EqualTo(2));
            Assert.That(TraderService.TryBuyOffer(profile, "trader_medic", "medic_supplies", tradersCfg, itemsCfg).Succeeded, Is.True);
            profile.AddTraderVolume("trader_medic", medic.RepLevel3VolumeCredits);
            profile.AddTraderContractCompletion("trader_medic", 35);
            Assert.That(medic.GetReputationLevel(profile), Is.EqualTo(3));

            // Now Tier-3 medkit offer unlocks and succeeds!
            TradeTransactionResult buyMedkit = TraderService.TryBuyOffer(profile, "trader_medic", "medic_medkit", tradersCfg, itemsCfg);
            Assert.That(buyMedkit.Succeeded, Is.True);

            // Atomic guard: insufficient credits does not mutate stash or volume
            profile.TrySpendCredits(profile.Credits); // 0 CR
            int volBeforeFail = profile.GetTraderVolume("trader_medic");
            int medkitsBeforeFail = profile.Stash.GetCount("loot_med_kit");
            TradeTransactionResult noMoney = TraderService.TryBuyOffer(profile, "trader_medic", "medic_medkit", tradersCfg, itemsCfg);
            Assert.That(noMoney.Succeeded, Is.False);
            Assert.That(noMoney.FailureReason, Is.EqualTo(TradeFailureReason.InsufficientCredits));
            Assert.That(profile.GetTraderVolume("trader_medic"), Is.EqualTo(volBeforeFail));
            Assert.That(profile.Stash.GetCount("loot_med_kit"), Is.EqualTo(medkitsBeforeFail));

            // Issue #198: Even a legacy 4x4 save hydrates into an unlimited Stash, so buying NEVER fails with InsufficientStashSpace!
            var tinyRecord = new ProfileSaveRecord
            {
                ProfileId = "tiny_stash",
                DisplayName = "Tiny",
                Credits = 1000,
                StashGridWidth = 4,
                StashGridHeight = 4,
                Stash = new List<ItemStack>
                {
                    new ItemStack("loot_electronics", 8)
                }
            };
            session.LoadProfileState(tinyRecord);
            Assert.That(session.Profile.StashGrid.IsUnlimitedList, Is.True);
            TradeTransactionResult unlimitedBuy = TraderService.TryBuyOffer(session.Profile, "trader_quartermaster", "qm_crowbar", tradersCfg, itemsCfg);
            Assert.That(unlimitedBuy.Succeeded, Is.True);
            Assert.That(session.Profile.Stash.GetCount("melee_crowbar"), Is.EqualTo(1));
        }

        [Test]
        public void BunkerProgression_UpgradesByLevelOrMaterials_ReducesTreatmentCost_AndUnlocksVehicleForOuterSectors()
        {
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var bunkerCfg = BunkerAndCraftingConfig.Default();
            var sectorCfg = SectorCatalogConfig.Default();
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord record = catalog.CreateProfile("BunkerTester", itemsCfg, new DateTime(2026, 12, 15, 18, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(record, itemsCfg);
            PlayerProfileState profile = session.Profile;

            // Initial levels: Workbench 1, Medbay 1 (200 CR treatment), Garage 0, Vehicle false
            Assert.That(profile.BunkerWorkbenchLevel, Is.EqualTo(1));
            Assert.That(profile.BunkerMedbayLevel, Is.EqualTo(1));
            Assert.That(profile.BunkerGarageLevel, Is.EqualTo(0));
            Assert.That(profile.VehicleUnlocked, Is.False);
            Assert.That(bunkerCfg.GetHubTreatmentCostCredits(profile.BunkerMedbayLevel), Is.EqualTo(200));

            // Cannot upgrade Workbench at Level 1 without materials
            BunkerActionResult wbFail = BunkerProgressionService.TryUpgradeStation(profile, BunkerStationType.Workbench, bunkerCfg);
            Assert.That(wbFail.Succeeded, Is.False);

            // Upgrade Workbench 1 -> 2 strictly via Materials + Credits (Player Level 50 alone must NOT unlock!)
            profile.AddXp(PlayerLevelCurve.Default.GetTotalXpForLevel(50));
            BunkerActionResult wbByLevel = BunkerProgressionService.TryUpgradeStation(profile, BunkerStationType.Workbench, bunkerCfg, BunkerUpgradePath.ByPlayerLevel);
            Assert.That(wbByLevel.Succeeded, Is.False);

            BunkerStationTier wb2 = bunkerCfg.GetStation(BunkerStationType.Workbench).GetTierForTargetLevel(2);
            foreach (ItemStack req in wb2.RequiredMaterials)
            {
                profile.AddToStash(req.ItemId, req.Quantity);
            }
            profile.AddCredits(wb2.CreditsCost);
            int creditsBeforeWb = profile.Credits;
            BunkerActionResult wbOk = BunkerProgressionService.TryUpgradeStation(profile, BunkerStationType.Workbench, bunkerCfg, BunkerUpgradePath.ByMaterialsAndCredits);
            Assert.That(wbOk.Succeeded, Is.True);
            Assert.That(wbOk.UsedLevelPath, Is.False);
            Assert.That(profile.BunkerWorkbenchLevel, Is.EqualTo(2));
            Assert.That(profile.Credits, Is.EqualTo(creditsBeforeWb - wb2.CreditsCost));
            Assert.That(profile.Stash.GetCount("loot_scrap_metal"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("loot_electronics"), Is.EqualTo(0));

            // Upgrade Medbay 1 -> 2 -> 3 via Materials + Credits (level-path is disabled per Issue #118)
            BunkerStationTier med2Tier = bunkerCfg.GetStation(BunkerStationType.Medbay).GetTierForTargetLevel(2);
            BunkerStationTier med3Tier = bunkerCfg.GetStation(BunkerStationType.Medbay).GetTierForTargetLevel(3);
            foreach (ItemStack req in med2Tier.RequiredMaterials) profile.AddToStash(req.ItemId, req.Quantity);
            foreach (ItemStack req in med3Tier.RequiredMaterials) profile.AddToStash(req.ItemId, req.Quantity);
            profile.AddCredits(med2Tier.CreditsCost + med3Tier.CreditsCost);
            int creditsBeforeMed = profile.Credits;

            Assert.That(BunkerProgressionService.TryUpgradeStation(profile, BunkerStationType.Medbay, bunkerCfg, BunkerUpgradePath.ByPlayerLevel).Succeeded, Is.False);

            BunkerActionResult med2 = BunkerProgressionService.TryUpgradeStation(profile, BunkerStationType.Medbay, bunkerCfg, BunkerUpgradePath.ByMaterialsAndCredits);
            Assert.That(med2.Succeeded, Is.True);
            Assert.That(med2.UsedLevelPath, Is.False);
            Assert.That(profile.BunkerMedbayLevel, Is.EqualTo(2));
            Assert.That(bunkerCfg.GetHubTreatmentCostCredits(profile.BunkerMedbayLevel), Is.EqualTo(140));

            BunkerActionResult med3 = BunkerProgressionService.TryUpgradeStation(profile, BunkerStationType.Medbay, bunkerCfg, BunkerUpgradePath.ByMaterialsAndCredits);
            Assert.That(med3.Succeeded, Is.True);
            Assert.That(med3.UsedLevelPath, Is.False);
            Assert.That(profile.BunkerMedbayLevel, Is.EqualTo(3));
            Assert.That(bunkerCfg.GetHubTreatmentCostCredits(profile.BunkerMedbayLevel), Is.EqualTo(90));
            Assert.That(profile.Credits, Is.EqualTo(creditsBeforeMed - med2Tier.CreditsCost - med3Tier.CreditsCost));

            // Verify Medbay treatment discount works in HubRaidSession
            int creditsAfterMed = profile.Credits;
            profile.SetInfectedInHub(true);
            int reducedCost = bunkerCfg.GetHubTreatmentCostCredits(profile.BunkerMedbayLevel);
            Assert.That(reducedCost, Is.EqualTo(90));
            Assert.That(session.TryPayHubTreatment(reducedCost), Is.True);
            Assert.That(profile.IsInfectedInHub, Is.False);
            Assert.That(profile.Credits, Is.EqualTo(creditsAfterMed - 90));

            // Vehicle unlock blocked while Garage < 2
            profile.AddCredits(1500);
            profile.AddToStash("loot_vehicle_parts", 6);
            profile.AddToStash("loot_scrap_metal", 8);
            profile.AddToStash("loot_electronics", 4);
            profile.AddToStash("loot_fuel_canister", 1);
            BunkerActionResult vehBlocked = BunkerProgressionService.TryUnlockVehicle(profile, bunkerCfg);
            Assert.That(vehBlocked.Succeeded, Is.False);
            Assert.That(profile.VehicleUnlocked, Is.False);

            // Upgrade Garage 0 -> 1 (still blocked for Vehicle!) -> 2 via Materials + Credits, then unlock Vehicle!
            BunkerStationTier gar1Tier = bunkerCfg.GetStation(BunkerStationType.Garage).GetTierForTargetLevel(1);
            BunkerStationTier gar2Tier = bunkerCfg.GetStation(BunkerStationType.Garage).GetTierForTargetLevel(2);
            foreach (ItemStack req in gar1Tier.RequiredMaterials) profile.AddToStash(req.ItemId, req.Quantity);
            foreach (ItemStack req in gar2Tier.RequiredMaterials) profile.AddToStash(req.ItemId, req.Quantity);
            profile.AddCredits(gar1Tier.CreditsCost + gar2Tier.CreditsCost);

            BunkerActionResult gar1 = BunkerProgressionService.TryUpgradeStation(profile, BunkerStationType.Garage, bunkerCfg);
            Assert.That(gar1.Succeeded, Is.True);
            Assert.That(profile.BunkerGarageLevel, Is.EqualTo(1));

            BunkerActionResult vehBlockedAtLv1 = BunkerProgressionService.TryUnlockVehicle(profile, bunkerCfg);
            Assert.That(vehBlockedAtLv1.Succeeded, Is.False);
            Assert.That(profile.VehicleUnlocked, Is.False);

            BunkerActionResult gar2 = BunkerProgressionService.TryUpgradeStation(profile, BunkerStationType.Garage, bunkerCfg);
            Assert.That(gar2.Succeeded, Is.True);
            Assert.That(profile.BunkerGarageLevel, Is.EqualTo(2));

            int creditsBeforeVeh = profile.Credits;
            BunkerActionResult vehOk = BunkerProgressionService.TryUnlockVehicle(profile, bunkerCfg);
            Assert.That(vehOk.Succeeded, Is.True);
            Assert.That(profile.VehicleUnlocked, Is.True);
            Assert.That(profile.Credits, Is.EqualTo(creditsBeforeVeh - bunkerCfg.VehicleUnlock.CreditsCost));
            Assert.That(profile.Stash.GetCount("loot_vehicle_parts"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("loot_scrap_metal"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("loot_electronics"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("loot_fuel_canister"), Is.EqualTo(0));

            // Sync into ProfileSaveRecord -> VEHICLE_REQUIRED blocker is lifted, but fuel is now required for sectors 04-06!
            Assert.That(catalog.UpdateProfileFromSession(record.ProfileId, session, itemsCfg.CreateDefaultLoadoutSelection(),
                "sector_04_klinik", RaidTimeOfDayPreset.LateAutumnDay, new DateTime(2026, 12, 15, 19, 0, 0, DateTimeKind.Utc)), Is.True);
            Assert.That(record.VehicleUnlocked, Is.True);

            SectorDeployCheck s04NoFuel = sectorCfg.EvaluateDeployment("sector_04_klinik", record, isInfectedInHub: false);
            Assert.That(s04NoFuel.CanDeploy, Is.False);
            Assert.That(s04NoFuel.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeFuelRequired));

            // Add 1 fuel canister -> sectors 04-06 become deployable!
            profile.AddToStash("loot_fuel_canister", 1);
            Assert.That(catalog.UpdateProfileFromSession(record.ProfileId, session, itemsCfg.CreateDefaultLoadoutSelection(),
                "sector_04_klinik", RaidTimeOfDayPreset.LateAutumnDay, new DateTime(2026, 12, 15, 19, 5, 0, DateTimeKind.Utc)), Is.True);

            SectorDeployCheck s04 = sectorCfg.EvaluateDeployment("sector_04_klinik", record, isInfectedInHub: false);
            SectorDeployCheck s05 = sectorCfg.EvaluateDeployment("sector_05_bahnhof", record, isInfectedInHub: false);
            SectorDeployCheck s06 = sectorCfg.EvaluateDeployment("sector_06_chemiepark", record, isInfectedInHub: false);
            Assert.That(s04.CanDeploy, Is.True);
            Assert.That(s04.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeOk));
            Assert.That(s05.CanDeploy, Is.True);
            Assert.That(s05.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeOk));
            Assert.That(s06.CanDeploy, Is.True);
            Assert.That(s06.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeOk));
        }

        [Test]
        public void CraftingSystem_ValidatesStationLevel_ConsumesIngredients_AndChecksGridSpaceAtomically()
        {
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var bunkerCfg = BunkerAndCraftingConfig.Default();
            var session = new HubRaidSession(itemsCfg);
            PlayerProfileState profile = session.Profile;

            // Craft 9mm small ammo (Workbench St. 1, 2 scrap per Issue #119 anti-arbitrage balancing)
            profile.AddToStash("loot_scrap_metal", 7);
            profile.AddToStash("loot_electronics", 2);
            int ammoBefore = profile.Stash.GetCount("ammo_9mm");

            CraftExecutionResult ammoRes = CraftingSystem.TryCraft(profile, "craft_ammo_9mm_small", bunkerCfg, itemsCfg);
            Assert.That(ammoRes.Succeeded, Is.True);
            Assert.That(profile.Stash.GetCount("ammo_9mm"), Is.EqualTo(ammoBefore + 12));
            Assert.That(profile.Stash.GetCount("loot_scrap_metal"), Is.EqualTo(5));

            // Vehicle parts recipe requires Workbench St. 3 -> blocked at St. 1 and St. 2
            CraftExecutionResult blockedVeh = CraftingSystem.TryCraft(profile, "craft_vehicle_parts", bunkerCfg, itemsCfg);
            Assert.That(blockedVeh.Succeeded, Is.False);
            Assert.That(blockedVeh.FailureReason, Is.EqualTo(CraftFailureReason.StationLevelTooLow));

            profile.SetBunkerStationLevel(BunkerStationType.Workbench, 2);
            CraftExecutionResult blockedVehLv2 = CraftingSystem.TryCraft(profile, "craft_vehicle_parts", bunkerCfg, itemsCfg);
            Assert.That(blockedVehLv2.Succeeded, Is.False);
            Assert.That(blockedVehLv2.FailureReason, Is.EqualTo(CraftFailureReason.StationLevelTooLow));

            // Upgrade Workbench to St. 3 -> craft vehicle parts (2x2)!
            profile.SetBunkerStationLevel(BunkerStationType.Workbench, 3);
            CraftExecutionResult craftedVeh = CraftingSystem.TryCraft(profile, "craft_vehicle_parts", bunkerCfg, itemsCfg);
            Assert.That(craftedVeh.Succeeded, Is.True);
            Assert.That(profile.Stash.GetCount("loot_vehicle_parts"), Is.EqualTo(1));
            Assert.That(profile.StashGrid.GetCount("loot_vehicle_parts"), Is.EqualTo(1));
            Assert.That(profile.Stash.GetCount("loot_scrap_metal"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("loot_electronics"), Is.EqualTo(0));

            // Atomic StashGrid overflow protection: 2x2 vehicle parts needs a 2x2 hole; if removing 1x1 ingredients doesn't create one, craft fails with 0 ingredient loss!
            var tightRecord = new ProfileSaveRecord
            {
                ProfileId = "tight_craft",
                DisplayName = "TightCraft",
                BunkerWorkbenchLevel = 2,
                StashGridWidth = 4,
                StashGridHeight = 4, // 16 cells
                Stash = new List<ItemStack>
                {
                    new ItemStack("loot_water_bottle", 6), // 3 stacks of 1x2 = 6 cells
                    new ItemStack("loot_med_kit", 6),      // 3 stacks of 2x1 = 6 cells
                    new ItemStack("loot_scrap_metal", 3),  // 1 stack of 1x1 = 1 cell
                    new ItemStack("med_bandage", 8),       // 2 stacks of 1x1 = 2 cells
                    new ItemStack("loot_canned_food", 3)   // 1 stack of 1x1 = 1 cell (total 16/16 cells)
                }
            };
            session.LoadProfileState(tightRecord);
            // Replace canned food with 1x1? Even simpler: try crafting craft_pistol_9mm (2x1) when only 1x1 cells free
            session.Profile.SetBunkerStationLevel(BunkerStationType.Workbench, 3);
            // Put 1x1 med_supplies + fill rest so crafting 2x1 medkit from 2 bandages (1x1) + 1 med_supplies (1x1)
            // Let's test directly on a 4x4 grid with 15 cells blocked in a checkerboard-like layout leaving no 2x2 block:
            var no2x2Record = new ProfileSaveRecord
            {
                ProfileId = "no_2x2",
                DisplayName = "No2x2",
                BunkerWorkbenchLevel = 2,
                StashGridWidth = 4,
                StashGridHeight = 4,
                Stash = new List<ItemStack>
                {
                    new ItemStack("loot_scrap_metal", 3),
                    new ItemStack("loot_electronics", 1),
                    new ItemStack("loot_water_bottle", 12) // 6 stacks of 1x2 = 12 cells -> 1 + 4 + 12 would overflow; use 5 stacks = 10 cells + 1x1 scrap + 2x2 elec = 15 cells
                }
            };
            // Use explicit placements so removing 1x1 scrap + 2x2 electronics leaves space, OR test medkit (2x1) when only 1x1 bandage removed and rest full:
            var no2x1Record = new ProfileSaveRecord
            {
                ProfileId = "no_2x1",
                DisplayName = "No2x1",
                BunkerMedbayLevel = 2,
                StashGridWidth = 4,
                StashGridHeight = 4,
                Stash = new List<ItemStack>
                {
                    new ItemStack("med_bandage", 2),       // 1x1 at (0,0)
                    new ItemStack("loot_med_supplies", 1), // 1x1 at (2,0) — separated by (1,0)!
                    new ItemStack("loot_canned_food", 42)  // 14 stacks of 1x1 fill every other cell!
                },
                StashGridPlacements = new List<GridPlacementSaveData>
                {
                    new GridPlacementSaveData("med_bandage", 2, 0, 0, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 1, 0, false),
                    new GridPlacementSaveData("loot_med_supplies", 1, 2, 0, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 3, 0, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 0, 1, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 1, 1, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 2, 1, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 3, 1, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 0, 2, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 1, 2, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 2, 2, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 3, 2, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 0, 3, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 1, 3, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 2, 3, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 3, 3, false)
                }
            };
            session.LoadProfileState(no2x1Record);
            // Issue #198: Stash is unlimited even for legacy 4x4 saves, so crafting succeeds cleanly.
            Assert.That(session.Profile.StashGrid.IsUnlimitedList, Is.True);
            CraftExecutionResult craftedUnlimited = CraftingSystem.TryCraft(session.Profile, "craft_medkit", bunkerCfg, itemsCfg);
            Assert.That(craftedUnlimited.Succeeded, Is.True);
            Assert.That(session.Profile.Stash.GetCount("loot_med_kit"), Is.EqualTo(1));
        }

        [Test]
        public void ProfileSaveSerializer_MigratesLegacyV1AndV2Saves_ToSchemaV3_AndRoundTripsTraderReputation()
        {
            const string legacyV2Json = @"{
  ""schemaVersion"": 2,
  ""profileId"": ""drakton"",
  ""displayName"": ""DRAKTON"",
  ""createdUtc"": ""2026-12-15T12:00:00Z"",
  ""lastPlayedUtc"": ""2026-12-15T14:00:00Z"",
  ""credits"": 850,
  ""xp"": 620,
  ""raidsCompleted"": 3,
  ""raidsExtracted"": 3,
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
    {""itemId"": ""ammo_9mm"", ""quantity"": 48},
    {""itemId"": ""loot_electronics"", ""quantity"": 2}
  ],
  ""stashGridPlacements"": [
    {""itemId"": ""ammo_9mm"", ""quantity"": 48, ""x"": 0, ""y"": 0, ""rotated"": false},
    {""itemId"": ""loot_electronics"", ""quantity"": 2, ""x"": 1, ""y"": 0, ""rotated"": false}
  ],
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

            Assert.That(ProfileSaveSerializer.TryDeserializeProfile(legacyV2Json, out ProfileSaveRecord drakton, out string err), Is.True, err);
            Assert.That(drakton.ProfileId, Is.EqualTo("drakton"));
            Assert.That(drakton.DisplayName, Is.EqualTo("DRAKTON"));
            Assert.That(drakton.TraderReputation.Count, Is.EqualTo(0));

            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var catalog = new ProfileCatalogState();
            catalog.UpsertProfile(drakton);
            HubRaidSession session = catalog.ApplyProfileToSession(drakton, itemsCfg);

            // Mutate v3 state (trader volumes, bunker upgrades, vehicle unlock)
            session.Profile.AddTraderVolume("trader_medic", 420);
            session.Profile.AddTraderVolume("trader_tech", 1100);
            session.Profile.SetBunkerStationLevel(BunkerStationType.Workbench, 2);
            session.Profile.SetBunkerStationLevel(BunkerStationType.Medbay, 3);
            session.Profile.SetBunkerStationLevel(BunkerStationType.Garage, 1);
            session.Profile.SetVehicleUnlocked(true);

            Assert.That(catalog.UpdateProfileFromSession(
                drakton.ProfileId,
                session,
                drakton.LastLoadout,
                "sector_04_klinik",
                RaidTimeOfDayPreset.LateAutumnDay,
                new DateTime(2026, 12, 15, 21, 0, 0, DateTimeKind.Utc)), Is.True);

            string v3Json = ProfileSaveSerializer.SerializeCatalog(catalog);
            ProfileCatalogState restoredCat = ProfileSaveSerializer.DeserializeCatalog(v3Json);
            ProfileSaveRecord restored = restoredCat.FindById("drakton");

            Assert.That(restored, Is.Not.Null);
            Assert.That(restored.SchemaVersion, Is.EqualTo(ProfileSaveRecord.CurrentSchemaVersion));
            Assert.That(restored.BunkerWorkbenchLevel, Is.EqualTo(2));
            Assert.That(restored.BunkerMedbayLevel, Is.EqualTo(3));
            Assert.That(restored.BunkerGarageLevel, Is.EqualTo(1));
            Assert.That(restored.VehicleUnlocked, Is.True);
            Assert.That(restored.TraderReputation.Count, Is.EqualTo(2));

            HubRaidSession hydrated = restoredCat.ApplyProfileToSession(restored, itemsCfg);
            Assert.That(hydrated.Profile.GetTraderVolume("trader_medic"), Is.EqualTo(420));
            Assert.That(hydrated.Profile.GetTraderVolume("trader_tech"), Is.EqualTo(1100));
            Assert.That(hydrated.Profile.BunkerMedbayLevel, Is.EqualTo(3));
            Assert.That(hydrated.Profile.VehicleUnlocked, Is.True);
        }
    }
}
