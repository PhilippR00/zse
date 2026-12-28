using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    /// <summary>
    /// Regression and invariant tests for Alpha Pass #118, #119, #125, and #126:
    /// - #118: Bunker stations strictly require materials + credits (zero player-level bypass/gate) with harder progression.
    /// - #119: Every crafting recipe costs strictly more in shop-bought raw materials than buying the finished item (no arbitrage).
    /// - #125: Hub loadout equips weapons directly from Backpack/Secure grids with clean swap and lossless WeaponAttachmentFlags.
    /// - #126: Raid extraction persists the raid-end equipped weapons (melee & firearm) and their attachments across Hub + Save/Reload.
    /// </summary>
    [TestFixture]
    public sealed class AlphaPass118To126Tests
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
            return BunkerAndCraftingConfig.FromData(
                JsonSerializer.Deserialize<BunkerAndCraftingConfigData>(File.ReadAllText(GetDataPath("bunker_and_crafting.json")), JsonOptions));
        }

        private static ItemsAndLoadoutsConfig LoadItemsFromJson()
        {
            return ItemsAndLoadoutsConfig.FromData(
                JsonSerializer.Deserialize<ItemsAndLoadoutsConfigData>(File.ReadAllText(GetDataPath("items_and_loadouts.json")), JsonOptions));
        }

        private static TraderCatalogConfig LoadTradersFromJson()
        {
            return TraderCatalogConfig.FromData(
                JsonSerializer.Deserialize<TraderCatalogConfigData>(File.ReadAllText(GetDataPath("traders.json")), JsonOptions));
        }

        private static WeaponCatalogConfig LoadWeaponsFromJson()
        {
            return WeaponCatalogConfig.FromData(
                JsonSerializer.Deserialize<WeaponCatalogConfigData>(File.ReadAllText(GetDataPath("weapons.json")), JsonOptions));
        }

        [Test]
        public void Issue118_BunkerJsonMatchesDefault_HasNoLevelGate_AndEnforcesHarderMaterialsOnly()
        {
            BunkerAndCraftingConfig fromJson = LoadBunkerFromJson();
            BunkerAndCraftingConfig fromDefault = BunkerAndCraftingConfig.Default();
            ItemsAndLoadoutsConfig itemsCfg = LoadItemsFromJson();

            Assert.That(fromJson.Stations.Count, Is.EqualTo(fromDefault.Stations.Count));
            for (int s = 0; s < fromDefault.Stations.Count; s++)
            {
                BunkerStationDefinition defD = fromDefault.Stations[s];
                BunkerStationDefinition defJ = fromJson.GetStation(defD.StationType);
                Assert.That(defJ, Is.Not.Null);
                Assert.That(defJ.Tiers.Count, Is.EqualTo(defD.Tiers.Count));

                for (int t = 0; t < defD.Tiers.Count; t++)
                {
                    BunkerStationTier tierD = defD.Tiers[t];
                    BunkerStationTier tierJ = defJ.GetTierForTargetLevel(tierD.TargetLevel);
                    Assert.That(tierJ, Is.Not.Null);
                    Assert.That(tierJ.RequiredPlayerLevel, Is.EqualTo(0), $"{defD.StationType} Lv{tierD.TargetLevel}");
                    Assert.That(tierD.RequiredPlayerLevel, Is.EqualTo(0), $"{defD.StationType} Lv{tierD.TargetLevel}");
                    Assert.That(tierJ.CreditsCost, Is.EqualTo(tierD.CreditsCost), $"{defD.StationType} Lv{tierD.TargetLevel}");
                    Assert.That(tierJ.RequiredMaterials, Is.EqualTo(tierD.RequiredMaterials), $"{defD.StationType} Lv{tierD.TargetLevel}");
                    Assert.That(tierJ.EffectSummaryDe, Is.EqualTo(tierD.EffectSummaryDe), $"{defD.StationType} Lv{tierD.TargetLevel}");
                }
            }

            // Even a level 50 player cannot upgrade ANY station without materials & credits
            var profile = new PlayerProfileState(itemsCfg);
            profile.AddXp(PlayerLevelCurve.Default.GetTotalXpForLevel(50));
            profile.AddCredits(10000);

            foreach (BunkerStationType station in new[] { BunkerStationType.Workbench, BunkerStationType.Medbay, BunkerStationType.Garage })
            {
                BunkerUpgradeEvaluation eval = BunkerProgressionService.EvaluateStationUpgrade(profile, station, fromJson);
                Assert.That(eval.MeetsLevelRequirement, Is.False, $"{station} must never grant level unlock.");
                Assert.That(eval.CanUpgrade, Is.False, $"{station} must stay locked without materials.");
                Assert.That(eval.StatusMessageDe, Does.Not.Contain("Stufe"));

                BunkerActionResult byLevel = BunkerProgressionService.TryUpgradeStation(profile, station, fromJson, BunkerUpgradePath.ByPlayerLevel);
                Assert.That(byLevel.Succeeded, Is.False);
                BunkerActionResult autoNoMat = BunkerProgressionService.TryUpgradeStation(profile, station, fromJson, BunkerUpgradePath.Auto);
                Assert.That(autoNoMat.Succeeded, Is.False);
            }

            // A level 1 player WITH the required materials & credits CAN upgrade immediately (no level block!)
            var lv1Profile = new PlayerProfileState(itemsCfg);
            Assert.That(fromJson.ComputePlayerLevel(lv1Profile.Xp), Is.EqualTo(1));
            BunkerStationTier wb2 = fromJson.GetStation(BunkerStationType.Workbench).GetTierForTargetLevel(2);
            lv1Profile.AddCredits(wb2.CreditsCost);
            for (int i = 0; i < wb2.RequiredMaterials.Count; i++)
            {
                lv1Profile.AddToStash(wb2.RequiredMaterials[i].ItemId, wb2.RequiredMaterials[i].Quantity);
            }

            BunkerUpgradeEvaluation evalWithMats = BunkerProgressionService.EvaluateStationUpgrade(lv1Profile, BunkerStationType.Workbench, fromJson);
            Assert.That(evalWithMats.CanUpgrade, Is.True);
            BunkerActionResult upgraded = BunkerProgressionService.TryUpgradeStation(lv1Profile, BunkerStationType.Workbench, fromJson);
            Assert.That(upgraded.Succeeded, Is.True);
            Assert.That(upgraded.UsedLevelPath, Is.False);
            Assert.That(lv1Profile.BunkerWorkbenchLevel, Is.EqualTo(2));
            Assert.That(lv1Profile.Stash.GetCount("loot_scrap_metal"), Is.EqualTo(0));
            Assert.That(lv1Profile.Stash.GetCount("loot_electronics"), Is.EqualTo(0));
        }

        [Test]
        public void Issue119_AllCraftingRecipes_PreventShopArbitrage_AndScaleWithTier()
        {
            BunkerAndCraftingConfig bunkerCfg = LoadBunkerFromJson();
            BunkerAndCraftingConfig defaultCfg = BunkerAndCraftingConfig.Default();
            ItemsAndLoadoutsConfig itemsCfg = LoadItemsFromJson();
            TraderCatalogConfig tradersCfg = LoadTradersFromJson();

            Assert.That(bunkerCfg.Recipes.Count, Is.EqualTo(defaultCfg.Recipes.Count));

            // Compute minimum unit purchase price per item across ALL traders (including bulk & contract bundles)
            // and minimum standard unit purchase price (non-contract offers).
            var minUnitShopPrice = new Dictionary<string, double>(StringComparer.Ordinal);
            var minStdUnitShopPrice = new Dictionary<string, double>(StringComparer.Ordinal);
            for (int t = 0; t < tradersCfg.Traders.Count; t++)
            {
                TraderDefinition trader = tradersCfg.Traders[t];
                for (int o = 0; o < trader.Offers.Count; o++)
                {
                    TraderOfferDefinition offer = trader.Offers[o];
                    if (offer.BundleQuantity <= 0 || offer.PriceCredits <= 0) continue;
                    double unit = (double)offer.PriceCredits / offer.BundleQuantity;
                    if (!minUnitShopPrice.TryGetValue(offer.ItemId, out double curMin) || unit < curMin)
                    {
                        minUnitShopPrice[offer.ItemId] = unit;
                    }

                    if (string.IsNullOrWhiteSpace(offer.RequiredCompletedContractId))
                    {
                        if (!minStdUnitShopPrice.TryGetValue(offer.ItemId, out double curStd) || unit < curStd)
                        {
                            minStdUnitShopPrice[offer.ItemId] = unit;
                        }
                    }
                }
            }

            // Compute lowest possible credit cost to acquire 1 unit of any item (direct shop buy OR recursive crafting!)
            var effectiveAcquireCost = new Dictionary<string, double>(minUnitShopPrice, StringComparer.Ordinal);
            for (int pass = 0; pass < 4; pass++)
            {
                for (int r = 0; r < bunkerCfg.Recipes.Count; r++)
                {
                    CraftingRecipeDefinition recipe = bunkerCfg.Recipes[r];
                    double ingTotal = 0.0;
                    bool allPriced = true;
                    for (int i = 0; i < recipe.Ingredients.Count; i++)
                    {
                        ItemStack ing = recipe.Ingredients[i];
                        if (!effectiveAcquireCost.TryGetValue(ing.ItemId, out double ingUnit))
                        {
                            allPriced = false;
                            break;
                        }

                        ingTotal += ingUnit * ing.Quantity;
                    }

                    if (!allPriced) continue;
                    double perUnit = ingTotal / recipe.OutputQuantity;
                    if (!effectiveAcquireCost.TryGetValue(recipe.OutputItemId, out double existing) || perUnit < existing)
                    {
                        effectiveAcquireCost[recipe.OutputItemId] = perUnit;
                    }
                }
            }

            // Hard Invariant: For EVERY recipe, buying ingredients (even recursively via cheapest craft/bundle)
            // MUST be strictly more expensive than buying the finished output directly from the cheapest trader offer!
            double CraftCost(CraftingRecipeDefinition rec, Dictionary<string, double> priceMap)
            {
                double sum = 0.0;
                for (int i = 0; i < rec.Ingredients.Count; i++)
                {
                    ItemStack ing = rec.Ingredients[i];
                    Assert.That(priceMap.TryGetValue(ing.ItemId, out double unitPrice), Is.True,
                        $"Ingredient '{ing.ItemId}' in '{rec.RecipeId}' has no shop reference price.");
                    sum += unitPrice * ing.Quantity;
                }

                return sum;
            }

            for (int r = 0; r < bunkerCfg.Recipes.Count; r++)
            {
                CraftingRecipeDefinition recipe = bunkerCfg.Recipes[r];
                CraftingRecipeDefinition defaultRecipe = defaultCfg.FindRecipe(recipe.RecipeId);
                Assert.That(defaultRecipe, Is.Not.Null, $"Missing default recipe '{recipe.RecipeId}'.");
                Assert.That(defaultRecipe.Ingredients, Is.EqualTo(recipe.Ingredients),
                    $"Default vs JSON ingredients mismatch for '{recipe.RecipeId}'.");

                double minIngCost = CraftCost(recipe, effectiveAcquireCost);
                if (minUnitShopPrice.TryGetValue(recipe.OutputItemId, out double outUnitMin))
                {
                    double outShopMinTotal = outUnitMin * recipe.OutputQuantity;
                    Assert.That(minIngCost, Is.GreaterThan(outShopMinTotal),
                        $"Arbitrage detected in '{recipe.RecipeId}': raw cost {minIngCost:F2} CR <= min shop price {outShopMinTotal:F2} CR.");
                }

                if (minStdUnitShopPrice.TryGetValue(recipe.OutputItemId, out double outUnitStd))
                {
                    double stdIngCost = CraftCost(recipe, minStdUnitShopPrice);
                    double outShopStdTotal = outUnitStd * recipe.OutputQuantity;
                    Assert.That(stdIngCost, Is.GreaterThan(outShopStdTotal),
                        $"Standard-shop arbitrage detected in '{recipe.RecipeId}': raw cost {stdIngCost:F2} CR <= std shop price {outShopStdTotal:F2} CR.");
                }

                if (itemsCfg.TryGetItem(recipe.OutputItemId, out ItemDefinition outDef))
                {
                    double baseTotal = outDef.ValueCredits * recipe.OutputQuantity;
                    Assert.That(minIngCost, Is.GreaterThan(baseTotal),
                        $"Recipe '{recipe.RecipeId}' raw cost {minIngCost:F2} CR should exceed base value {baseTotal:F2} CR.");
                }
            }

            // Tier monotonicity: harder ammo & firearms require strictly higher effective raw material cost
            double cost9mm = CraftCost(bunkerCfg.FindRecipe("craft_ammo_9mm_small"), effectiveAcquireCost);
            double cost12g = CraftCost(bunkerCfg.FindRecipe("craft_ammo_12g"), effectiveAcquireCost);
            double cost556 = CraftCost(bunkerCfg.FindRecipe("craft_ammo_556"), effectiveAcquireCost);
            double cost762 = CraftCost(bunkerCfg.FindRecipe("craft_ammo_762"), effectiveAcquireCost);
            double cost308 = CraftCost(bunkerCfg.FindRecipe("craft_ammo_308"), effectiveAcquireCost);
            Assert.That(cost12g, Is.GreaterThan(cost9mm));
            Assert.That(cost556, Is.GreaterThan(cost12g));
            Assert.That(cost762, Is.GreaterThan(cost556));
            Assert.That(cost308, Is.GreaterThan(cost762));

            double costPistol = CraftCost(bunkerCfg.FindRecipe("craft_pistol_9mm"), effectiveAcquireCost);
            double costSmg = CraftCost(bunkerCfg.FindRecipe("craft_smg_9mm"), effectiveAcquireCost);
            double costSks = CraftCost(bunkerCfg.FindRecipe("craft_dmr_sks"), effectiveAcquireCost);
            Assert.That(costSmg, Is.GreaterThan(costPistol));
            Assert.That(costSks, Is.GreaterThan(costSmg));
        }

        [Test]
        public void Issue125_TryEquipLoadoutGridWeapon_EquipsAndSwapsWithLosslessAttachments()
        {
            ItemsAndLoadoutsConfig itemsCfg = LoadItemsFromJson();
            WeaponCatalogConfig weaponCfg = LoadWeaponsFromJson();
            var session = new HubRaidSession(itemsCfg, weaponCatalog: weaponCfg);
            PlayerProfileState profile = session.Profile;

            // Start with modded pistol equipped in Stash, plus a modded SMG packed into BackpackGrid
            profile.AddToStash("mod_suppressor", 1);
            profile.AddToStash("mod_red_dot", 1);
            profile.AddToStash("mod_tactical_light", 1);
            Assert.That(session.TryAttachMod("mod_suppressor").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_tactical_light").Succeeded, Is.True);

            WeaponAttachmentFlags smgMods = WeaponAttachmentFlags.Optic;
            Assert.That(profile.LoadoutBackpackGrid.TryAutoAdd("gun_smg_9mm", 1, itemsCfg, smgMods), Is.True);
            GridItemPlacement smgTile = profile.LoadoutBackpackGrid.FindWeaponPlacement("gun_smg_9mm");
            Assert.That(smgTile, Is.Not.Null);

            // Issue #199: Slot 1 & Slot 2 are now general weapon slots, so equipping a firearm into Slot 1 succeeds!
            Assert.That(profile.TryEquipLoadoutGridWeapon(
                ActiveWeaponSlot.Melee,
                smgTile.InstanceId,
                fromSecureContainer: false,
                swapPreviousEquippedIntoGrid: true,
                weaponCfg,
                out string slot1GunId,
                out WeaponAttachmentFlags slot1GunMods,
                out _,
                out string slot1Msg), Is.True);
            Assert.That(slot1GunId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(slot1GunMods, Is.EqualTo(smgMods));
            Assert.That(slot1Msg, Does.Contain("Slot 1"));
            Assert.That(profile.SelectedSlot1WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(profile.SelectedSlot2WeaponId, Is.EqualTo("gun_pistol_9mm"));
            Assert.That(profile.HasUnarmedFistsFallback, Is.True);
            Assert.That(profile.LoadoutBackpackGrid.GetCount("melee_crowbar"), Is.EqualTo(1));

            // Now swap back: move crowbar into Slot 1, then SMG into Slot 2 (replacing modded Pistol into BackpackGrid keeping BOTH weapons' mods!)
            GridItemPlacement crowbarTile = profile.LoadoutBackpackGrid.FindWeaponPlacement("melee_crowbar");
            Assert.That(profile.TryEquipLoadoutGridWeaponToSlot(0, crowbarTile.InstanceId, false, true, weaponCfg, out _, out _, out _, out _), Is.True);
            smgTile = profile.LoadoutBackpackGrid.FindWeaponPlacement("gun_smg_9mm");
            Assert.That(smgTile, Is.Not.Null);
            Assert.That(profile.TryEquipLoadoutGridWeapon(
                ActiveWeaponSlot.Firearm,
                smgTile.InstanceId,
                fromSecureContainer: false,
                swapPreviousEquippedIntoGrid: true,
                weaponCfg,
                out string eqId,
                out WeaponAttachmentFlags eqMods,
                out bool swapped,
                out string okMsg), Is.True, okMsg);

            Assert.That(eqId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(eqMods, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(swapped, Is.True);
            Assert.That(profile.SelectedFirearmWeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(profile.Stash.GetCount("gun_smg_9mm"), Is.EqualTo(1));
            Assert.That(profile.LoadoutBackpackGrid.GetCount("gun_smg_9mm"), Is.EqualTo(0));

            GridItemPlacement pistolInBag = profile.LoadoutBackpackGrid.FindWeaponPlacement("gun_pistol_9mm");
            Assert.That(pistolInBag, Is.Not.Null);
            Assert.That(pistolInBag.Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.TacticalLight));
            Assert.That(profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(1), "Second starter pistol stays untouched in Stash.");

            // Equip Melee from empty slot (swapPreviousEquippedIntoGrid=false) keeps old unselected crowbar in Stash
            Assert.That(profile.LoadoutBackpackGrid.TryAutoAdd("melee_fire_axe", 1, itemsCfg), Is.True);
            GridItemPlacement axeTile = profile.LoadoutBackpackGrid.FindWeaponPlacement("melee_fire_axe");
            Assert.That(profile.TryEquipLoadoutGridWeapon(
                ActiveWeaponSlot.Melee,
                axeTile.InstanceId,
                fromSecureContainer: false,
                swapPreviousEquippedIntoGrid: false,
                weaponCfg,
                out string eqMeleeId,
                out _,
                out bool meleeSwapped,
                out _), Is.True);
            Assert.That(eqMeleeId, Is.EqualTo("melee_fire_axe"));
            Assert.That(meleeSwapped, Is.False);
            Assert.That(profile.SelectedMeleeWeaponId, Is.EqualTo("melee_fire_axe"));
            Assert.That(profile.Stash.GetCount("melee_fire_axe"), Is.EqualTo(1));
            Assert.That(profile.Stash.GetCount("melee_crowbar"), Is.EqualTo(2));
        }

        [Test]
        public void Issue126_Extraction_PersistsRaidEndMeleeAndFirearmSlots_AndMods_AcrossHubAndSaveReload()
        {
            ItemsAndLoadoutsConfig itemsCfg = LoadItemsFromJson();
            WeaponCatalogConfig weaponCfg = LoadWeaponsFromJson();
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord record = catalog.CreateProfile("ExfilSlotTest", itemsCfg, new DateTime(2026, 12, 23, 19, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(record, itemsCfg);
            session.ConfigureWeaponCatalog(weaponCfg);

            // Start raid with crowbar + pistol (with suppressor)
            session.Profile.AddToStash("mod_suppressor", 1);
            Assert.That(session.TryAttachMod("mod_suppressor").Succeeded, Is.True);
            LoadoutSelection startSel = session.CreateCurrentLoadoutSelection(takeMelee: true, takeFirearm: true, ammoCount: 24, putAntidoteInSecureContainer: false);
            Assert.That(session.TryStartRaid(startSel), Is.True);

            // During raid, loot a fire axe + modded SMG (Optic) and equip BOTH!
            Assert.That(session.TryAddRaidLoot("melee_fire_axe", 1), Is.True);
            Assert.That(session.TryAddRaidLoot("gun_smg_9mm", 1, preferSecureContainer: false, attachments: WeaponAttachmentFlags.Optic), Is.True);

            GridItemPlacement axeInBag = session.CurrentRaid.BackpackGrid.FindWeaponPlacement("melee_fire_axe");
            GridItemPlacement smgInBag = session.CurrentRaid.BackpackGrid.FindWeaponPlacement("gun_smg_9mm");
            Assert.That(session.TryEquipRaidWeapon(axeInBag.InstanceId, false, out _).Succeeded, Is.True);
            Assert.That(session.TryEquipRaidWeapon(smgInBag.InstanceId, false, out _).Succeeded, Is.True);

            // Extract!
            Assert.That(session.CompleteExtraction(isInfected: false, raidDurationSeconds: 180.0, kills: 4), Is.True);
            Assert.That(session.ReturnToHub(), Is.True);

            // Both raid-end equipped weapons remain equipped in Hub; old weapons are in Stash (unequipped) with preserved mods!
            Assert.That(session.Profile.SelectedMeleeWeaponId, Is.EqualTo("melee_fire_axe"));
            Assert.That(session.Profile.SelectedFirearmWeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(session.Profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(session.Profile.Stash.GetCount("melee_crowbar"), Is.EqualTo(2));
            Assert.That(session.Profile.Stash.GetCount("melee_fire_axe"), Is.EqualTo(1));
            Assert.That(session.Profile.GetBoundAttachmentsForWeapon("gun_pistol_9mm"), Is.EqualTo(WeaponAttachmentFlags.Suppressor));

            // Save & Reload round-trip preserves exact raid-end equipped melee & firearm + mods!
            LoadoutSelection postExtractLoadout = session.CreateCurrentLoadoutSelection(takeMelee: true, takeFirearm: true);
            catalog.UpdateProfileFromSession(record.ProfileId, session, postExtractLoadout, record.SelectedSectorId, record.PreferredTimeOfDay, DateTime.UtcNow);
            ProfileSaveRecord reloaded = ProfileSaveSerializer.DeserializeProfile(ProfileSaveSerializer.SerializeProfile(record));
            HubRaidSession session2 = catalog.ApplyProfileToSession(reloaded, itemsCfg);
            session2.ConfigureWeaponCatalog(weaponCfg);

            Assert.That(session2.Profile.SelectedMeleeWeaponId, Is.EqualTo("melee_fire_axe"));
            Assert.That(session2.Profile.SelectedFirearmWeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(session2.Profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(session2.Profile.GetBoundAttachmentsForWeapon("gun_pistol_9mm"), Is.EqualTo(WeaponAttachmentFlags.Suppressor));

            // Dropping melee & firearm in raid and extracting clears both equipped slots even with backup copies in Stash!
            LoadoutSelection startSel2 = session2.CreateCurrentLoadoutSelection(takeMelee: true, takeFirearm: true, ammoCount: 0, putAntidoteInSecureContainer: false);
            Assert.That(session2.TryStartRaid(startSel2), Is.True);
            // Simulate extracting with empty hands via direct drop check? Use TryEquipRaidWeapon isn't unequip, so test Abort/fresh raid without melee:
            Assert.That(session2.CompleteExtraction(isInfected: false, raidDurationSeconds: 10.0, kills: 0), Is.True);
            Assert.That(session2.ReturnToHub(), Is.True);
            Assert.That(session2.TryStartRaid(new LoadoutSelection(takeMelee: false, takeFirearm: false, ammoCount: 0, putAntidoteInSecureContainer: false)), Is.True);
            Assert.That(session2.CompleteExtraction(isInfected: false, raidDurationSeconds: 15.0, kills: 0), Is.True);
            Assert.That(session2.ReturnToHub(), Is.True);
            Assert.That(session2.Profile.SelectedMeleeWeaponId, Is.EqualTo(string.Empty));
            Assert.That(session2.Profile.SelectedFirearmWeaponId, Is.EqualTo(string.Empty));
            Assert.That(session2.Profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(session2.Profile.Stash.GetCount("melee_fire_axe"), Is.EqualTo(1), "Backup melee stays safe in Stash.");
            Assert.That(session2.Profile.Stash.GetCount("gun_smg_9mm"), Is.EqualTo(1), "Backup firearm stays safe in Stash.");
        }
    }
}
