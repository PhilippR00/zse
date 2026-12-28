using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class VehicleProgressionAndFuelTests
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = false
        };

        private static string GetDataPath(string fileName)
        {
            string repoRoot = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", ".."));
            return Path.Combine(repoRoot, "Assets", "_Project", "Data", fileName);
        }

        private static BunkerAndCraftingConfig LoadBunkerFromJson()
        {
            string json = File.ReadAllText(GetDataPath("bunker_and_crafting.json"));
            return BunkerAndCraftingConfig.FromData(JsonSerializer.Deserialize<BunkerAndCraftingConfigData>(json, JsonOptions));
        }

        private static ItemsAndLoadoutsConfig LoadItemsFromJson()
        {
            string json = File.ReadAllText(GetDataPath("items_and_loadouts.json"));
            return ItemsAndLoadoutsConfig.FromData(JsonSerializer.Deserialize<ItemsAndLoadoutsConfigData>(json, JsonOptions));
        }

        private static TraderCatalogConfig LoadTradersFromJson()
        {
            string json = File.ReadAllText(GetDataPath("traders.json"));
            return TraderCatalogConfig.FromData(JsonSerializer.Deserialize<TraderCatalogConfigData>(json, JsonOptions));
        }

        private static SectorCatalogConfig LoadSectorsFromJson()
        {
            string json = File.ReadAllText(GetDataPath("sectors.json"));
            return SectorCatalogConfig.FromJson(json);
        }

        [Test]
        public void BunkerJson_MatchesDefault_ForVehicleUnlockGarageTiersAndCraftVehicleParts()
        {
            BunkerAndCraftingConfig fromJson = LoadBunkerFromJson();
            BunkerAndCraftingConfig fallback = BunkerAndCraftingConfig.Default();

            VehicleUnlockConfig jv = fromJson.VehicleUnlock;
            VehicleUnlockConfig dv = fallback.VehicleUnlock;

            Assert.That(jv.RequiredGarageLevel, Is.EqualTo(2));
            Assert.That(dv.RequiredGarageLevel, Is.EqualTo(2));
            Assert.That(jv.CreditsCost, Is.EqualTo(1200));
            Assert.That(dv.CreditsCost, Is.EqualTo(1200));
            Assert.That(jv.EffectSummaryDe, Is.EqualTo(dv.EffectSummaryDe));
            Assert.That(jv.EffectSummaryDe, Does.Contain("Benzinkanister"));

            Assert.That(jv.RequiredMaterials, Is.EqualTo(dv.RequiredMaterials));
            Assert.That(jv.RequiredMaterials, Is.EqualTo(new[]
            {
                new ItemStack("loot_vehicle_parts", 6),
                new ItemStack("loot_scrap_metal", 8),
                new ItemStack("loot_electronics", 4),
                new ItemStack("loot_fuel_canister", 1)
            }));

            // Garage tier descriptions match the Lv 2 vehicle unlock gate
            BunkerStationTier jg1 = fromJson.GetStation(BunkerStationType.Garage).GetTierForTargetLevel(1);
            BunkerStationTier dg1 = fallback.GetStation(BunkerStationType.Garage).GetTierForTargetLevel(1);
            BunkerStationTier jg2 = fromJson.GetStation(BunkerStationType.Garage).GetTierForTargetLevel(2);
            BunkerStationTier dg2 = fallback.GetStation(BunkerStationType.Garage).GetTierForTargetLevel(2);
            Assert.That(jg1.EffectSummaryDe, Is.EqualTo(dg1.EffectSummaryDe));
            Assert.That(jg2.EffectSummaryDe, Is.EqualTo(dg2.EffectSummaryDe));
            Assert.That(jg2.EffectSummaryDe, Does.Contain("Einsatzfahrzeug"));

            // Workbench tier descriptions reflect craft_vehicle_parts moving to Lv 3
            BunkerStationTier jw2 = fromJson.GetStation(BunkerStationType.Workbench).GetTierForTargetLevel(2);
            BunkerStationTier dw2 = fallback.GetStation(BunkerStationType.Workbench).GetTierForTargetLevel(2);
            BunkerStationTier jw3 = fromJson.GetStation(BunkerStationType.Workbench).GetTierForTargetLevel(3);
            BunkerStationTier dw3 = fallback.GetStation(BunkerStationType.Workbench).GetTierForTargetLevel(3);
            Assert.That(jw2.EffectSummaryDe, Is.EqualTo(dw2.EffectSummaryDe));
            Assert.That(jw3.EffectSummaryDe, Is.EqualTo(dw3.EffectSummaryDe));
            Assert.That(jw2.EffectSummaryDe, Does.Not.Contain("KFZ-Reparatursatz"));
            Assert.That(jw3.EffectSummaryDe, Does.Contain("KFZ-Reparatursatz"));

            // craft_vehicle_parts shortcut protection
            CraftingRecipeDefinition jCraft = fromJson.FindRecipe("craft_vehicle_parts");
            CraftingRecipeDefinition dCraft = fallback.FindRecipe("craft_vehicle_parts");
            Assert.That(jCraft, Is.Not.Null);
            Assert.That(dCraft, Is.Not.Null);
            Assert.That(jCraft.RequiredStation, Is.EqualTo(BunkerStationType.Workbench));
            Assert.That(jCraft.RequiredStationLevel, Is.EqualTo(3));
            Assert.That(dCraft.RequiredStationLevel, Is.EqualTo(3));
            Assert.That(jCraft.Ingredients, Is.EqualTo(dCraft.Ingredients));
            Assert.That(jCraft.Ingredients, Is.EqualTo(new[]
            {
                new ItemStack("loot_scrap_metal", 5),
                new ItemStack("loot_electronics", 2)
            }));
        }

        [Test]
        public void VehicleUnlock_EnforcesGarageLv2MaterialsCredits_AndDeductsAtomically()
        {
            ItemsAndLoadoutsConfig itemsCfg = LoadItemsFromJson();
            BunkerAndCraftingConfig bunkerCfg = LoadBunkerFromJson();
            var profile = new PlayerProfileState(itemsCfg);

            // Give full materials + credits but leave Garage at Lv 1
            profile.AddCredits(1200);
            profile.AddToStash("loot_vehicle_parts", 6);
            profile.AddToStash("loot_scrap_metal", 8);
            profile.AddToStash("loot_electronics", 4);
            profile.AddToStash("loot_fuel_canister", 1);
            profile.SetBunkerStationLevel(BunkerStationType.Garage, 1);

            VehicleUnlockEvaluation evalLowGarage = BunkerProgressionService.EvaluateVehicleUnlock(profile, bunkerCfg);
            Assert.That(evalLowGarage.CanUnlock, Is.False);
            Assert.That(evalLowGarage.MeetsGarageLevel, Is.False);
            Assert.That(evalLowGarage.StatusMessageDe, Does.Contain("Stufe 2"));
            Assert.That(BunkerProgressionService.TryUnlockVehicle(profile, bunkerCfg).Succeeded, Is.False);
            Assert.That(profile.Stash.GetCount("loot_fuel_canister"), Is.EqualTo(1));

            // Raise Garage to Lv 2, test missing fuel canister block & precise message
            profile.SetBunkerStationLevel(BunkerStationType.Garage, 2);
            profile.TryRemoveFromStash("loot_fuel_canister", 1);

            VehicleUnlockEvaluation evalMissingFuel = BunkerProgressionService.EvaluateVehicleUnlock(profile, bunkerCfg);
            Assert.That(evalMissingFuel.CanUnlock, Is.False);
            Assert.That(evalMissingFuel.MeetsGarageLevel, Is.True);
            Assert.That(evalMissingFuel.MeetsMaterials, Is.False);
            Assert.That(evalMissingFuel.MeetsCredits, Is.True);
            Assert.That(evalMissingFuel.StatusMessageDe, Does.Contain("Benzinkanister"));
            Assert.That(BunkerProgressionService.TryUnlockVehicle(profile, bunkerCfg).Succeeded, Is.False);
            Assert.That(profile.Stash.GetCount("loot_vehicle_parts"), Is.EqualTo(6));

            // Empty everything -> message mentions all 4 materials and 1200 CR
            var emptyProfile = new PlayerProfileState(itemsCfg);
            emptyProfile.TrySpendCredits(emptyProfile.Credits);
            emptyProfile.SetBunkerStationLevel(BunkerStationType.Garage, 2);
            VehicleUnlockEvaluation evalAllMissing = BunkerProgressionService.EvaluateVehicleUnlock(emptyProfile, bunkerCfg);
            Assert.That(evalAllMissing.CanUnlock, Is.False);
            Assert.That(evalAllMissing.StatusMessageDe, Does.Contain("Fahrzeugteile"));
            Assert.That(evalAllMissing.StatusMessageDe, Does.Contain("Metallschrott"));
            Assert.That(evalAllMissing.StatusMessageDe, Does.Contain("Elektronik"));
            Assert.That(evalAllMissing.StatusMessageDe, Does.Contain("Benzinkanister"));
            Assert.That(evalAllMissing.StatusMessageDe, Does.Contain("1200 CR"));

            // Restore missing fuel canister, remove 1 electronics -> still blocked
            profile.AddToStash("loot_fuel_canister", 1);
            profile.TryRemoveFromStash("loot_electronics", 1);
            VehicleUnlockEvaluation evalMissingElec = BunkerProgressionService.EvaluateVehicleUnlock(profile, bunkerCfg);
            Assert.That(evalMissingElec.CanUnlock, Is.False);
            Assert.That(evalMissingElec.StatusMessageDe, Does.Contain("Elektronik"));

            // Restore electronics, reduce parts by 1 -> still blocked
            profile.AddToStash("loot_electronics", 1);
            profile.TryRemoveFromStash("loot_vehicle_parts", 1);
            VehicleUnlockEvaluation evalMissingParts = BunkerProgressionService.EvaluateVehicleUnlock(profile, bunkerCfg);
            Assert.That(evalMissingParts.CanUnlock, Is.False);
            Assert.That(evalMissingParts.StatusMessageDe, Does.Contain("Fahrzeugteile"));

            // Restore parts, drop 1 CR below cost -> blocked on credits
            profile.AddToStash("loot_vehicle_parts", 1);
            int excess = profile.Credits - 1199;
            profile.TrySpendCredits(excess);
            VehicleUnlockEvaluation evalMissingCredits = BunkerProgressionService.EvaluateVehicleUnlock(profile, bunkerCfg);
            Assert.That(evalMissingCredits.CanUnlock, Is.False);
            Assert.That(evalMissingCredits.MeetsMaterials, Is.True);
            Assert.That(evalMissingCredits.MeetsCredits, Is.False);
            Assert.That(evalMissingCredits.StatusMessageDe, Does.Contain("1200 CR"));

            // Add 1 CR + 1 extra fuel canister -> succeeds, deducts exact amounts from Stash AND StashGrid
            profile.AddCredits(1);
            profile.AddToStash("loot_fuel_canister", 1);
            Assert.That(profile.StashGrid.GetCount("loot_fuel_canister"), Is.EqualTo(2));

            BunkerActionResult unlockRes = BunkerProgressionService.TryUnlockVehicle(profile, bunkerCfg);
            Assert.That(unlockRes.Succeeded, Is.True);
            Assert.That(profile.VehicleUnlocked, Is.True);
            Assert.That(profile.Credits, Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("loot_vehicle_parts"), Is.EqualTo(0));
            Assert.That(profile.StashGrid.GetCount("loot_vehicle_parts"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("loot_scrap_metal"), Is.EqualTo(0));
            Assert.That(profile.StashGrid.GetCount("loot_scrap_metal"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("loot_electronics"), Is.EqualTo(0));
            Assert.That(profile.StashGrid.GetCount("loot_electronics"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("loot_fuel_canister"), Is.EqualTo(1));
            Assert.That(profile.StashGrid.GetCount("loot_fuel_canister"), Is.EqualTo(1));
        }

        [Test]
        public void LegacySave_WithVehicleUnlockedAtLowGarageAndZeroFuel_RemainsUnlocked()
        {
            ItemsAndLoadoutsConfig itemsCfg = LoadItemsFromJson();
            BunkerAndCraftingConfig bunkerCfg = LoadBunkerFromJson();
            SectorCatalogConfig sectors = LoadSectorsFromJson();

            var legacy = new ProfileSaveRecord
            {
                ProfileId = "legacy_driver",
                DisplayName = "Legacy Driver",
                SchemaVersion = 5,
                Credits = 0,
                BunkerGarageLevel = 1,
                VehicleUnlocked = true,
                Stash = new List<ItemStack>()
            };

            string json = ProfileSaveSerializer.SerializeProfile(legacy);
            ProfileSaveRecord restored = ProfileSaveSerializer.DeserializeProfile(json);
            Assert.That(restored.VehicleUnlocked, Is.True);
            Assert.That(restored.BunkerGarageLevel, Is.EqualTo(1));

            var profile = new PlayerProfileState(itemsCfg);
            profile.RestoreFromSave(restored);
            Assert.That(profile.VehicleUnlocked, Is.True);
            Assert.That(profile.BunkerGarageLevel, Is.EqualTo(1));

            VehicleUnlockEvaluation eval = BunkerProgressionService.EvaluateVehicleUnlock(profile, bunkerCfg);
            Assert.That(eval.AlreadyUnlocked, Is.True);

            // Vehicle stays unlocked, only fuel canister is required to depart
            SectorDeployCheck check = sectors.EvaluateDeployment("sector_04_klinik", profile, isInfectedInHub: false);
            Assert.That(check.CanDeploy, Is.False);
            Assert.That(check.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeFuelRequired));

            profile.AddToStash(SectorCatalogConfig.FuelCanisterItemId, 1);
            SectorDeployCheck checkWithFuel = sectors.EvaluateDeployment("sector_04_klinik", profile, isInfectedInHub: false);
            Assert.That(checkWithFuel.CanDeploy, Is.True);
            Assert.That(checkWithFuel.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeOk));
        }

        [Test]
        public void FuelCanisterItem_JsonMatchesDefault_WithExactSpecs()
        {
            ItemsAndLoadoutsConfig fromJson = LoadItemsFromJson();
            ItemsAndLoadoutsConfig fallback = ItemsAndLoadoutsConfig.Default();

            Assert.That(fromJson.TryGetItem("loot_fuel_canister", out ItemDefinition jDef), Is.True);
            Assert.That(fallback.TryGetItem("loot_fuel_canister", out ItemDefinition dDef), Is.True);

            Assert.That(jDef.DisplayName, Is.EqualTo("Benzinkanister"));
            Assert.That(jDef.Category, Is.EqualTo(ItemCategory.Loot));
            Assert.That(jDef.ValueCredits, Is.EqualTo(180));
            Assert.That(jDef.MaxStack, Is.EqualTo(ItemDefinition.UnlimitedMaxStack));
            Assert.That(jDef.GridWidth, Is.EqualTo(2));
            Assert.That(jDef.GridHeight, Is.EqualTo(2));
            Assert.That(jDef.WeightKg, Is.EqualTo(3.20f).Within(0.0001f));

            Assert.That(dDef.DisplayName, Is.EqualTo(jDef.DisplayName));
            Assert.That(dDef.Category, Is.EqualTo(jDef.Category));
            Assert.That(dDef.ValueCredits, Is.EqualTo(jDef.ValueCredits));
            Assert.That(dDef.MaxStack, Is.EqualTo(jDef.MaxStack));
            Assert.That(dDef.GridWidth, Is.EqualTo(jDef.GridWidth));
            Assert.That(dDef.GridHeight, Is.EqualTo(jDef.GridHeight));
            Assert.That(dDef.WeightKg, Is.EqualTo(jDef.WeightKg).Within(0.0001f));
            Assert.That(dDef.Description, Is.EqualTo(jDef.Description));
        }

        [Test]
        public void SectorsFuelRequirements_AndTryFromJsonBackwardCompatibility()
        {
            SectorCatalogConfig fromJson = LoadSectorsFromJson();
            SectorCatalogConfig fallback = SectorCatalogConfig.Default();

            string[] footIds = { "sector_01_lindenstrasse", "sector_02_altstadt", "sector_03_klaerwerk" };
            string[] vehicleIds = { "sector_04_klinik", "sector_05_bahnhof", "sector_06_chemiepark" };

            for (int i = 0; i < footIds.Length; i++)
            {
                Assert.That(fromJson.FindById(footIds[i]).RequiredFuelCanisters, Is.EqualTo(0), footIds[i]);
                Assert.That(fallback.FindById(footIds[i]).RequiredFuelCanisters, Is.EqualTo(0), footIds[i]);
            }

            for (int i = 0; i < vehicleIds.Length; i++)
            {
                Assert.That(fromJson.FindById(vehicleIds[i]).RequiredFuelCanisters, Is.EqualTo(1), vehicleIds[i]);
                Assert.That(fallback.FindById(vehicleIds[i]).RequiredFuelCanisters, Is.EqualTo(1), vehicleIds[i]);
            }

            // Omitted field falls back to 1 for Vehicle and 0 for Foot; explicit 0 overrides Vehicle fallback.
            const string legacySectorJson = @"{
  ""sectors"": [
    { ""sectorId"": ""s_foot"", ""displayName"": ""Foot"", ""travelMode"": ""Foot"", ""isPlayableInBuild"": true },
    { ""sectorId"": ""s_veh_default"", ""displayName"": ""Veh Default"", ""travelMode"": ""Vehicle"", ""isPlayableInBuild"": true },
    { ""sectorId"": ""s_veh_zero"", ""displayName"": ""Veh Zero"", ""travelMode"": ""Vehicle"", ""isPlayableInBuild"": true, ""requiredFuelCanisters"": 0 },
    { ""sectorId"": ""s_veh_two"", ""displayName"": ""Veh Two"", ""travelMode"": ""Vehicle"", ""isPlayableInBuild"": true, ""requiredFuelCanisters"": 2 }
  ]
}";
            Assert.That(SectorCatalogConfig.TryFromJson(legacySectorJson, out SectorCatalogConfig parsed, out string err), Is.True, err);
            Assert.That(parsed.FindById("s_foot").RequiredFuelCanisters, Is.EqualTo(0));
            Assert.That(parsed.FindById("s_veh_default").RequiredFuelCanisters, Is.EqualTo(1));
            Assert.That(parsed.FindById("s_veh_zero").RequiredFuelCanisters, Is.EqualTo(0));
            Assert.That(parsed.FindById("s_veh_two").RequiredFuelCanisters, Is.EqualTo(2));
        }

        [Test]
        public void EvaluateDeployment_AndTryConsumeFuelForDeployment_AreAtomicAndSyncGrid()
        {
            ItemsAndLoadoutsConfig itemsCfg = LoadItemsFromJson();
            SectorCatalogConfig sectors = LoadSectorsFromJson();
            var profile = new PlayerProfileState(itemsCfg);
            SectorDefinition s01 = sectors.FindById("sector_01_lindenstrasse");
            SectorDefinition s04 = sectors.FindById("sector_04_klinik");

            // Foot sector without fuel -> OK, consumes nothing
            SectorDeployCheck footOk = sectors.EvaluateDeployment(s01.SectorId, profile, isInfectedInHub: false);
            Assert.That(footOk.CanDeploy, Is.True);
            Assert.That(footOk.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeOk));
            Assert.That(SectorCatalogConfig.TryConsumeFuelForDeployment(profile, s01), Is.True);

            // Vehicle sector without vehicle -> VEHICLE_REQUIRED
            SectorDeployCheck noVeh = sectors.EvaluateDeployment(s04.SectorId, profile, isInfectedInHub: false);
            Assert.That(noVeh.CanDeploy, Is.False);
            Assert.That(noVeh.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeVehicleRequired));

            // Vehicle unlocked, 0 fuel -> FUEL_REQUIRED, TryConsume returns false without side effects
            profile.SetVehicleUnlocked(true);
            SectorDeployCheck noFuel = sectors.EvaluateDeployment(s04.SectorId, profile, isInfectedInHub: false);
            Assert.That(noFuel.CanDeploy, Is.False);
            Assert.That(noFuel.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeFuelRequired));
            Assert.That(noFuel.ReasonMessageDe, Does.Contain("Benzinkanister"));
            Assert.That(SectorCatalogConfig.TryConsumeFuelForDeployment(profile, s04), Is.False);
            Assert.That(SectorCatalogConfig.GetFuelCanisterCount(profile), Is.EqualTo(0));

            // Partial fuel (1 of 2 needed) -> atomic false, zero deducted
            var twoFuelSector = new SectorDefinition("s_two", "S2", "Two", "", "M", SectorTravelMode.Vehicle, true, 5, "", "", 1200, "", "", "", 0.5f, 0.5f, 1.0f, requiredFuelCanisters: 2);
            profile.AddToStash(SectorCatalogConfig.FuelCanisterItemId, 1);
            Assert.That(SectorCatalogConfig.TryConsumeFuelForDeployment(profile, twoFuelSector), Is.False);
            Assert.That(profile.Stash.GetCount(SectorCatalogConfig.FuelCanisterItemId), Is.EqualTo(1));
            Assert.That(profile.StashGrid.GetCount(SectorCatalogConfig.FuelCanisterItemId), Is.EqualTo(1));

            // 2 fuel canisters + s04 (needs 1) -> OK, consumes 1, leaves 1 in both Stash & StashGrid
            profile.AddToStash(SectorCatalogConfig.FuelCanisterItemId, 1);
            Assert.That(SectorCatalogConfig.GetFuelCanisterCount(profile), Is.EqualTo(2));
            SectorDeployCheck ready = sectors.EvaluateDeployment(s04.SectorId, profile, isInfectedInHub: false);
            Assert.That(ready.CanDeploy, Is.True);
            Assert.That(ready.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeOk));

            Assert.That(SectorCatalogConfig.TryConsumeFuelForDeployment(profile, s04), Is.True);
            Assert.That(profile.Stash.GetCount(SectorCatalogConfig.FuelCanisterItemId), Is.EqualTo(1));
            Assert.That(profile.StashGrid.GetCount(SectorCatalogConfig.FuelCanisterItemId), Is.EqualTo(1));

            // Foot sector with remaining fuel -> leaves remaining fuel untouched
            Assert.That(SectorCatalogConfig.TryConsumeFuelForDeployment(profile, s01), Is.True);
            Assert.That(profile.Stash.GetCount(SectorCatalogConfig.FuelCanisterItemId), Is.EqualTo(1));
            Assert.That(profile.StashGrid.GetCount(SectorCatalogConfig.FuelCanisterItemId), Is.EqualTo(1));

            // ProfileSaveRecord overload supports grid-only synthetic saves too
            var gridOnlyRecord = new ProfileSaveRecord
            {
                ProfileId = "grid_only",
                VehicleUnlocked = true,
                Stash = new List<ItemStack>(),
                StashGridPlacements = new List<GridPlacementSaveData>
                {
                    new GridPlacementSaveData(SectorCatalogConfig.FuelCanisterItemId, 1, 0, 0, false)
                }
            };
            Assert.That(SectorCatalogConfig.GetFuelCanisterCount(gridOnlyRecord), Is.EqualTo(1));
            Assert.That(sectors.EvaluateDeployment(s04.SectorId, gridOnlyRecord, isInfectedInHub: false).CanDeploy, Is.True);
        }

        [Test]
        public void WorldLootSpawnPlanner_SpawnsFuelCanisterInLooseAndCratePoolsDeterministically()
        {
            var crates = new List<WorldLootCrateAnchorSpec>();
            var loose = new List<WorldLooseItemAnchorSpec>();
            int id = 1;
            for (int i = 0; i < 8; i++)
            {
                crates.Add(new WorldLootCrateAnchorSpec(id++, $"Road_{i}", OutdoorCacheArchetype.Roadside, new SimVector3(50f + i * 60f, 0f, 80f), 0f, sectorRiskTier: 2));
                crates.Add(new WorldLootCrateAnchorSpec(id++, $"Ind_{i}", OutdoorCacheArchetype.Industrial, new SimVector3(50f + i * 60f, 0f, 220f), 0f, sectorRiskTier: 3));
                loose.Add(new WorldLooseItemAnchorSpec(id++, LooseItemZoneKind.OutdoorRoadside, new SimVector3(50f + i * 60f, 0f, 140f), 0f, "", sectorRiskTier: 1));
                loose.Add(new WorldLooseItemAnchorSpec(id++, LooseItemZoneKind.OutdoorIndustrial, new SimVector3(50f + i * 60f, 0f, 340f), 0f, "", sectorRiskTier: 3));
                loose.Add(new WorldLooseItemAnchorSpec(id++, LooseItemZoneKind.HouseFloor, new SimVector3(60f + i * 40f, 0f, 440f), 0f, $"garage_{i}", sectorRiskTier: 1));
            }

            var cfg = new WorldLootPlanConfig
            {
                MinOutdoorCrates = 8,
                MaxOutdoorCrates = 10,
                MinSecretCaches = 0,
                MaxSecretCaches = 0,
                MinLooseItems = 20,
                MaxLooseItems = 24
            };

            int crateFuelCount = 0;
            int looseRoadFuelCount = 0;
            int looseIndFuelCount = 0;
            int looseHouseFuelCount = 0;

            for (int seed = 1; seed <= 80; seed++)
            {
                WorldLootPlanResult a = WorldLootSpawnPlanner.Plan(seed, 600f, crates, loose, cfg);
                WorldLootPlanResult b = WorldLootSpawnPlanner.Plan(seed, 600f, crates, loose, cfg);
                Assert.That(a.OutdoorCrates.Count, Is.EqualTo(b.OutdoorCrates.Count));
                Assert.That(a.LooseItems.Count, Is.EqualTo(b.LooseItems.Count));

                for (int i = 0; i < a.OutdoorCrates.Count; i++)
                {
                    Assert.That(a.OutdoorCrates[i].ItemId, Is.EqualTo(b.OutdoorCrates[i].ItemId));
                    if (string.Equals(a.OutdoorCrates[i].ItemId, SectorCatalogConfig.FuelCanisterItemId, StringComparison.Ordinal))
                    {
                        crateFuelCount++;
                    }
                }

                for (int i = 0; i < a.LooseItems.Count; i++)
                {
                    Assert.That(a.LooseItems[i].ItemId, Is.EqualTo(b.LooseItems[i].ItemId));
                    if (string.Equals(a.LooseItems[i].ItemId, SectorCatalogConfig.FuelCanisterItemId, StringComparison.Ordinal))
                    {
                        if (a.LooseItems[i].ZoneKind == LooseItemZoneKind.OutdoorRoadside) looseRoadFuelCount++;
                        else if (a.LooseItems[i].ZoneKind == LooseItemZoneKind.OutdoorIndustrial) looseIndFuelCount++;
                        else if (a.LooseItems[i].ZoneKind == LooseItemZoneKind.HouseFloor) looseHouseFuelCount++;
                    }
                }
            }

            Assert.That(crateFuelCount, Is.GreaterThan(0), "Expected fuel canisters in Roadside/Industrial crate pools.");
            Assert.That(looseRoadFuelCount, Is.GreaterThan(0), "Expected fuel canisters in OutdoorRoadside loose pool.");
            Assert.That(looseIndFuelCount, Is.GreaterThan(0), "Expected fuel canisters in OutdoorIndustrial loose pool.");
            Assert.That(looseHouseFuelCount, Is.GreaterThan(0), "Expected fuel canisters in HouseFloor (garage/workshop) loose pool.");
        }

        [Test]
        public void TraderTech_PrefersFuelCanister_SellsFuelAtRep2_AndRaisesVehiclePartsPrice()
        {
            ItemsAndLoadoutsConfig itemsCfg = LoadItemsFromJson();
            TraderCatalogConfig jsonTraders = LoadTradersFromJson();
            TraderCatalogConfig defaultTraders = TraderCatalogConfig.Default();

            TraderDefinition jTech = jsonTraders.FindById("trader_tech");
            TraderDefinition dTech = defaultTraders.FindById("trader_tech");
            Assert.That(jTech, Is.Not.Null);
            Assert.That(dTech, Is.Not.Null);

            Assert.That(itemsCfg.TryGetItem("loot_fuel_canister", out ItemDefinition fuelDef), Is.True);
            Assert.That(jTech.PrefersItem(fuelDef), Is.True);
            Assert.That(dTech.PrefersItem(fuelDef), Is.True);

            // Preferred sell rate (0.74 * 180 = 133 CR) > non-preferred base rate (0.55 * 180 = 99 CR)
            Assert.That(jTech.ComputeUnitSellPriceCredits(fuelDef, repLevel: 1), Is.EqualTo(133));
            Assert.That(jsonTraders.FindById("trader_medic").ComputeUnitSellPriceCredits(fuelDef, repLevel: 1), Is.EqualTo(99));

            TraderOfferDefinition jFuelOffer = jTech.FindOffer("tech_fuel_canister");
            TraderOfferDefinition dFuelOffer = dTech.FindOffer("tech_fuel_canister");
            Assert.That(jFuelOffer, Is.Not.Null);
            Assert.That(dFuelOffer, Is.Not.Null);
            Assert.That(jFuelOffer.ItemId, Is.EqualTo("loot_fuel_canister"));
            Assert.That(jFuelOffer.BundleQuantity, Is.EqualTo(1));
            Assert.That(jFuelOffer.PriceCredits, Is.EqualTo(320));
            Assert.That(jFuelOffer.RequiredRepLevel, Is.EqualTo(2));
            Assert.That(dFuelOffer.PriceCredits, Is.EqualTo(320));
            Assert.That(dFuelOffer.RequiredRepLevel, Is.EqualTo(2));

            TraderOfferDefinition jPartsOffer = jTech.FindOffer("tech_vehicle_parts");
            TraderOfferDefinition dPartsOffer = dTech.FindOffer("tech_vehicle_parts");
            Assert.That(jPartsOffer.PriceCredits, Is.EqualTo(420));
            Assert.That(jPartsOffer.RequiredRepLevel, Is.EqualTo(4));
            Assert.That(dPartsOffer.PriceCredits, Is.EqualTo(420));
            Assert.That(dPartsOffer.RequiredRepLevel, Is.EqualTo(4));

            // Purchase blocked at Rep 1, allowed at Rep 2
            var profile = new PlayerProfileState(itemsCfg);
            profile.AddCredits(500);
            TradeTransactionResult locked = TraderService.TryBuyOffer(profile, "trader_tech", "tech_fuel_canister", jsonTraders, itemsCfg);
            Assert.That(locked.Succeeded, Is.False);
            Assert.That(locked.FailureReason, Is.EqualTo(TradeFailureReason.ReputationTooLow));

            // Dual-Gate Light: volume alone is NOT enough on a fresh v7 profile until 1 contract is completed
            profile.SetTraderVolume("trader_tech", jTech.RepLevel2VolumeCredits);
            TradeTransactionResult blockedByContracts = TraderService.TryBuyOffer(profile, "trader_tech", "tech_fuel_canister", jsonTraders, itemsCfg);
            Assert.That(blockedByContracts.Succeeded, Is.False);
            Assert.That(blockedByContracts.FailureReason, Is.EqualTo(TradeFailureReason.ReputationTooLow));

            profile.AddTraderContractCompletion("trader_tech", 25);
            TradeTransactionResult bought = TraderService.TryBuyOffer(profile, "trader_tech", "tech_fuel_canister", jsonTraders, itemsCfg);
            Assert.That(bought.Succeeded, Is.True);
            Assert.That(bought.CreditsDelta, Is.EqualTo(-320));
            Assert.That(profile.Stash.GetCount("loot_fuel_canister"), Is.EqualTo(1));
            Assert.That(profile.StashGrid.GetCount("loot_fuel_canister"), Is.EqualTo(1));
        }
    }
}
