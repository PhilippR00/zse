using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class Sprint1ConfigFileTests
    {
        // Strictly case-sensitive to match UnityEngine.JsonUtility runtime deserialization.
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

        [Test]
        public void ItemsAndLoadoutsJson_DeserializesAndValidates()
        {
            string path = GetDataPath("items_and_loadouts.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");

            string json = File.ReadAllText(path);
            var data = JsonSerializer.Deserialize<ItemsAndLoadoutsConfigData>(json, JsonOptions);
            Assert.That(data, Is.Not.Null);

            var config = ItemsAndLoadoutsConfig.FromData(data);
            Assert.That(config.ItemsById.Count, Is.EqualTo(42));
            Assert.That(config.TryGetItem("key_raider_outpost", out ItemDefinition outpostKey), Is.True);
            Assert.That(outpostKey.IsRaidOnly, Is.True);
            Assert.That(outpostKey.DiscardOnRaidEnd, Is.True);
            Assert.That(outpostKey.IsRaidOnlyItem, Is.True);
            Assert.That(StackTransferRules.FitsSecureContainer(outpostKey), Is.False);
            Assert.That(config.NightExtractionXpMultiplier, Is.EqualTo(1.25f).Within(0.001f));
            Assert.That(config.TryGetItem("melee_police_baton", out ItemDefinition baton), Is.True);
            Assert.That(baton.Category, Is.EqualTo(ItemCategory.MeleeWeapon));
            Assert.That(baton.GridWidth, Is.EqualTo(1));
            Assert.That(baton.GridHeight, Is.EqualTo(2));
            Assert.That(config.TryGetItem("melee_machete", out ItemDefinition machete), Is.True);
            Assert.That(machete.Category, Is.EqualTo(ItemCategory.MeleeWeapon));
            Assert.That(config.TryGetItem("melee_pipe_wrench", out ItemDefinition wrench), Is.True);
            Assert.That(wrench.Category, Is.EqualTo(ItemCategory.MeleeWeapon));
            Assert.That(config.TryGetItem("melee_baseball_bat", out ItemDefinition bat), Is.True);
            Assert.That(bat.GridHeight, Is.EqualTo(3));
            Assert.That(config.TryGetItem("melee_sledgehammer", out ItemDefinition sledge), Is.True);
            Assert.That(sledge.GridHeight, Is.EqualTo(3));
            Assert.That(config.TryGetItem("melee_combat_knife", out ItemDefinition knife), Is.True);
            Assert.That(knife.Category, Is.EqualTo(ItemCategory.MeleeWeapon));
            Assert.That(knife.GridWidth, Is.EqualTo(1));
            Assert.That(knife.GridHeight, Is.EqualTo(1));
            Assert.That(config.TryGetItem("melee_fire_axe", out ItemDefinition axe), Is.True);
            Assert.That(axe.GridHeight, Is.EqualTo(3));
            Assert.That(config.TryGetItem("gun_smg_9mm", out ItemDefinition smg), Is.True);
            Assert.That(smg.GridWidth, Is.EqualTo(2));
            Assert.That(smg.GridHeight, Is.EqualTo(2));
            Assert.That(config.TryGetItem("gun_shotgun_12g", out ItemDefinition shotgun), Is.True);
            Assert.That(shotgun.GridWidth, Is.EqualTo(3));
            Assert.That(shotgun.GridHeight, Is.EqualTo(1));
            Assert.That(config.TryGetItem("gun_carbine_556", out ItemDefinition carbine), Is.True);
            Assert.That(carbine.GridWidth, Is.EqualTo(3));
            Assert.That(carbine.GridHeight, Is.EqualTo(2));
            Assert.That(config.TryGetItem("gun_dmr_sks", out ItemDefinition dmr), Is.True);
            Assert.That(dmr.GridWidth, Is.EqualTo(4));
            Assert.That(dmr.GridHeight, Is.EqualTo(1));
            Assert.That(config.TryGetItem("gun_sniper_308", out ItemDefinition sniper), Is.True);
            Assert.That(sniper.GridWidth, Is.EqualTo(4));
            Assert.That(sniper.GridHeight, Is.EqualTo(2));
            Assert.That(config.TryGetItem("ammo_12g", out ItemDefinition ammo12g), Is.True);
            Assert.That(ammo12g.MaxStack, Is.EqualTo(ItemDefinition.UnlimitedMaxStack));
            Assert.That(config.TryGetItem("ammo_556", out ItemDefinition ammo556), Is.True);
            Assert.That(ammo556.MaxStack, Is.EqualTo(ItemDefinition.UnlimitedMaxStack));
            Assert.That(config.TryGetItem("ammo_762", out ItemDefinition ammo762), Is.True);
            Assert.That(ammo762.MaxStack, Is.EqualTo(ItemDefinition.UnlimitedMaxStack));
            Assert.That(config.TryGetItem("ammo_308", out ItemDefinition ammo308), Is.True);
            Assert.That(ammo308.MaxStack, Is.EqualTo(ItemDefinition.UnlimitedMaxStack));
            Assert.That(config.TryGetItem("mod_suppressor", out ItemDefinition modSup), Is.True);
            Assert.That(modSup.Category, Is.EqualTo(ItemCategory.WeaponAttachment));
            Assert.That(modSup.MaxStack, Is.EqualTo(ItemDefinition.UnlimitedMaxStack));
            Assert.That(modSup.GridWidth, Is.EqualTo(1));
            Assert.That(modSup.GridHeight, Is.EqualTo(1));
            Assert.That(config.TryGetItem("mod_red_dot", out ItemDefinition modOpt), Is.True);
            Assert.That(modOpt.Category, Is.EqualTo(ItemCategory.WeaponAttachment));
            Assert.That(config.TryGetItem("mod_extended_mag", out ItemDefinition modMag), Is.True);
            Assert.That(modMag.Category, Is.EqualTo(ItemCategory.WeaponAttachment));
            Assert.That(config.TryGetItem("mod_tactical_light", out ItemDefinition modLgt), Is.True);
            Assert.That(modLgt.Category, Is.EqualTo(ItemCategory.WeaponAttachment));
            Assert.That(config.TryGetItem("mod_muzzle_brake", out ItemDefinition modMb), Is.True);
            Assert.That(modMb.Category, Is.EqualTo(ItemCategory.WeaponAttachment));
            Assert.That(config.TryGetItem("mod_scope_3x", out ItemDefinition modS3), Is.True);
            Assert.That(modS3.Category, Is.EqualTo(ItemCategory.WeaponAttachment));
            Assert.That(config.TryGetItem("mod_scope_6x", out ItemDefinition modS6), Is.True);
            Assert.That(modS6.Category, Is.EqualTo(ItemCategory.WeaponAttachment));
            Assert.That(config.TryGetItem("mod_quick_mag", out ItemDefinition modQm), Is.True);
            Assert.That(modQm.Category, Is.EqualTo(ItemCategory.WeaponAttachment));
            Assert.That(config.TryGetItem("mod_laser_sight", out ItemDefinition modLas), Is.True);
            Assert.That(modLas.Category, Is.EqualTo(ItemCategory.WeaponAttachment));
            Assert.That(config.TryGetItem("mod_vertical_grip", out ItemDefinition modVg), Is.True);
            Assert.That(modVg.Category, Is.EqualTo(ItemCategory.WeaponAttachment));
            Assert.That(config.TryGetItem("mod_bipod", out ItemDefinition modBp), Is.True);
            Assert.That(modBp.Category, Is.EqualTo(ItemCategory.WeaponAttachment));
            Assert.That(config.TryGetItem("mod_tactical_stock", out ItemDefinition modStk), Is.True);
            Assert.That(modStk.Category, Is.EqualTo(ItemCategory.WeaponAttachment));
            Assert.That(config.TryGetItem("loot_scrap_metal", out ItemDefinition scrap), Is.True);
            Assert.That(scrap.GridWidth, Is.EqualTo(1));
            Assert.That(config.TryGetItem("loot_med_supplies", out ItemDefinition medSup), Is.True);
            Assert.That(medSup.GridWidth, Is.EqualTo(1));
            Assert.That(config.TryGetItem("loot_vehicle_parts", out ItemDefinition vehParts), Is.True);
            Assert.That(vehParts.GridWidth, Is.EqualTo(2));
            Assert.That(vehParts.GridHeight, Is.EqualTo(2));
            Assert.That(config.TryGetItem("loot_fuel_canister", out ItemDefinition fuelCan), Is.True);
            Assert.That(fuelCan.Category, Is.EqualTo(ItemCategory.Loot));
            Assert.That(fuelCan.ValueCredits, Is.EqualTo(180));
            Assert.That(fuelCan.MaxStack, Is.EqualTo(ItemDefinition.UnlimitedMaxStack));
            Assert.That(fuelCan.GridWidth, Is.EqualTo(2));
            Assert.That(fuelCan.GridHeight, Is.EqualTo(2));
            Assert.That(fuelCan.WeightKg, Is.EqualTo(3.20f).Within(0.001f));
            Assert.That(config.StartingCredits, Is.EqualTo(450));
            Assert.That(config.SecureContainerCapacity, Is.EqualTo(3));
            Assert.That(config.BackpackGridWidth, Is.EqualTo(6));
            Assert.That(config.BackpackGridHeight, Is.EqualTo(5));
            Assert.That(config.SecureGridWidth, Is.EqualTo(2));
            Assert.That(config.SecureGridHeight, Is.EqualTo(2));
            Assert.That(config.MeleeWeaponId, Is.EqualTo("melee_crowbar"));
            Assert.That(config.FirearmWeaponId, Is.EqualTo("gun_pistol_9mm"));
            Assert.That(config.AmmoItemId, Is.EqualTo("ammo_9mm"));
            Assert.That(config.AntidoteItemId, Is.EqualTo("med_antidote"));
            Assert.That(config.BandageItemId, Is.EqualTo("med_bandage"));
            Assert.That(config.WaterItemId, Is.EqualTo("loot_water_bottle"));
            Assert.That(config.DefaultAmmoCount, Is.EqualTo(24));
        }

        [Test]
        public void SurvivalJson_DeserializesAndValidates()
        {
            string path = GetDataPath("survival.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");

            string json = File.ReadAllText(path);
            var data = JsonSerializer.Deserialize<SurvivalConfigData>(json, JsonOptions);
            Assert.That(data, Is.Not.Null);

            var config = SurvivalConfig.FromData(data);
            Assert.That(config.MaxHunger, Is.EqualTo(100.0f));
            Assert.That(config.MaxThirst, Is.EqualTo(100.0f));
            Assert.That(config.MaxHungerHpCapPenalty, Is.GreaterThan(0));
            Assert.That(config.MaxThirstStaminaCapPenalty, Is.GreaterThan(0f));
            Assert.That(config.BleedDamagePerSecond, Is.GreaterThan(0f));
            Assert.That(config.OverweightMaxKg, Is.GreaterThan(config.ComfortableWeightKg));
        }

        [Test]
        public void CombatAndNoiseJson_DeserializesAndValidates()
        {
            string path = GetDataPath("combat_and_noise.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");

            string json = File.ReadAllText(path);
            var data = JsonSerializer.Deserialize<CombatAndNoiseConfigData>(json, JsonOptions);
            Assert.That(data, Is.Not.Null);

            var config = CombatAndNoiseConfig.FromData(data);
            Assert.That(config.PlayerMaxHp, Is.EqualTo(100));
            Assert.That(config.PlayerMaxMoveStamina, Is.EqualTo(100.0f));
            Assert.That(config.PlayerMaxCombatStamina, Is.EqualTo(100.0f));
            Assert.That(config.MeleeDamage, Is.EqualTo(34));
            Assert.That(config.FirearmDamage, Is.EqualTo(45));
            Assert.That(config.FirearmMagazineCapacity, Is.EqualTo(12));
            Assert.That(config.FirearmNoiseRadiusMeters, Is.GreaterThan(config.MeleeNoiseRadiusMeters));
        }

        [Test]
        public void EnemiesJson_DeserializesAndValidates()
        {
            string path = GetDataPath("enemies.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");

            string json = File.ReadAllText(path);
            var data = JsonSerializer.Deserialize<EnemiesConfigData>(json, JsonOptions);
            Assert.That(data, Is.Not.Null);

            var config = EnemiesConfig.FromData(data);
            Assert.That(config.Walker.MaxHp, Is.EqualTo(95));
            Assert.That(config.Runner.MaxHp, Is.EqualTo(55));
            Assert.That(config.Runner.ChaseSpeed, Is.GreaterThan(config.Walker.ChaseSpeed));
            Assert.That(config.Runner.HearingMultiplier, Is.GreaterThan(config.Walker.HearingMultiplier));
            Assert.That(config.RaiderFirearm.Style, Is.EqualTo(RaiderCombatStyle.FirearmLoud));
            Assert.That(config.RaiderMelee.Style, Is.EqualTo(RaiderCombatStyle.MeleeStealth));
            Assert.That(config.RaiderFirearm.AttackNoiseRadiusMeters, Is.GreaterThan(config.RaiderMelee.AttackNoiseRadiusMeters * 3f));
            Assert.That(config.RaiderFirearm.PreferredMinRangeMeters, Is.GreaterThan(config.RaiderMelee.PreferredMinRangeMeters));
            Assert.That(config.GetRaiderByRole(RaiderRole.Scout).WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(config.GetRaiderByRole(RaiderRole.Breacher).WeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(config.GetRaiderByRole(RaiderRole.Marksman).WeaponId, Is.EqualTo("gun_dmr_sks"));
            Assert.That(config.GetRaiderByRole(RaiderRole.Leader).WeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(config.GetRaiderByRole(RaiderRole.Leader).BodyArmorDamageReduction, Is.EqualTo(0.55f).Within(0.001f));
            Assert.That(config.GetRaiderByRole(RaiderRole.Leader).GuaranteedDropItemId, Is.EqualTo("key_raider_outpost"));
        }

        [Test]
        public void InfectionJson_DeserializesAndValidates()
        {
            string path = GetDataPath("infection.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");

            string json = File.ReadAllText(path);
            var data = JsonSerializer.Deserialize<InfectionConfigData>(json, JsonOptions);
            Assert.That(data, Is.Not.Null);

            var config = InfectionConfig.FromData(data);
            Assert.That(config.InfectionTimerSeconds, Is.EqualTo(420.0));
            Assert.That(config.HubTreatmentCostCredits, Is.EqualTo(200));
            Assert.That(config.AntidoteItemId, Is.EqualTo("med_antidote"));
            Assert.That(config.DefaultBiteInfectionChance, Is.InRange(0.1f, 0.9f));
        }

        [Test]
        public void ExtractionJson_DeserializesAndValidates()
        {
            string path = GetDataPath("extraction.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");

            string json = File.ReadAllText(path);
            var data = JsonSerializer.Deserialize<ExtractionConfigData>(json, JsonOptions);
            Assert.That(data, Is.Not.Null);

            var config = ExtractionConfig.FromData(data);
            Assert.That(config.RaidDurationSeconds, Is.EqualTo(1500.0));
            Assert.That(config.QuietExtraction.EmitsAlarmNoise, Is.False);
            Assert.That(config.LoudExtraction.EmitsAlarmNoise, Is.True);
            Assert.That(config.LoudExtraction.AlarmNoiseRadiusMeters, Is.GreaterThanOrEqualTo(50f));
        }

        [Test]
        public void TradersJson_DeserializesAndValidates()
        {
            string path = GetDataPath("traders.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");

            string json = File.ReadAllText(path);
            var data = JsonSerializer.Deserialize<TraderCatalogConfigData>(json, JsonOptions);
            Assert.That(data, Is.Not.Null);

            var config = TraderCatalogConfig.FromData(data);
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            Assert.That(config.Traders.Count, Is.EqualTo(3));
            Assert.That(config.FindById("trader_medic"), Is.Not.Null);
            Assert.That(config.FindById("trader_tech"), Is.Not.Null);
            Assert.That(config.FindById("trader_quartermaster"), Is.Not.Null);

            for (int t = 0; t < config.Traders.Count; t++)
            {
                TraderDefinition trader = config.Traders[t];
                Assert.That(trader.Offers.Count, Is.GreaterThanOrEqualTo(5));
                for (int o = 0; o < trader.Offers.Count; o++)
                {
                    Assert.That(itemsCfg.TryGetItem(trader.Offers[o].ItemId, out _), Is.True,
                        $"Trader '{trader.TraderId}' offer '{trader.Offers[o].OfferId}' references unknown item '{trader.Offers[o].ItemId}'.");
                }
            }
        }

        [Test]
        public void BunkerAndCraftingJson_DeserializesAndValidates()
        {
            string path = GetDataPath("bunker_and_crafting.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");

            string json = File.ReadAllText(path);
            var data = JsonSerializer.Deserialize<BunkerAndCraftingConfigData>(json, JsonOptions);
            Assert.That(data, Is.Not.Null);

            var config = BunkerAndCraftingConfig.FromData(data);
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            Assert.That(config.Stations.Count, Is.EqualTo(3));
            Assert.That(config.GetHubTreatmentCostCredits(1), Is.EqualTo(200));
            Assert.That(config.GetHubTreatmentCostCredits(2), Is.EqualTo(140));
            Assert.That(config.GetHubTreatmentCostCredits(3), Is.EqualTo(90));
            Assert.That(config.VehicleUnlock.RequiredGarageLevel, Is.EqualTo(2));
            Assert.That(config.VehicleUnlock.CreditsCost, Is.EqualTo(1200));
            Assert.That(config.VehicleUnlock.RequiredMaterials.Count, Is.EqualTo(4));
            Assert.That(config.VehicleUnlock.DisplayName, Is.EqualTo("Zivilschutz-Geländewagen (SUV)"));
            Assert.That(config.Recipes.Count, Is.GreaterThanOrEqualTo(7));

            for (int r = 0; r < config.Recipes.Count; r++)
            {
                CraftingRecipeDefinition recipe = config.Recipes[r];
                Assert.That(itemsCfg.TryGetItem(recipe.OutputItemId, out _), Is.True, $"Unknown recipe output '{recipe.OutputItemId}'.");
                for (int i = 0; i < recipe.Ingredients.Count; i++)
                {
                    Assert.That(itemsCfg.TryGetItem(recipe.Ingredients[i].ItemId, out _), Is.True, $"Unknown recipe ingredient '{recipe.Ingredients[i].ItemId}'.");
                }
            }
        }

        [Test]
        public void CrewAndSkillsJson_DeserializesAndValidates()
        {
            string path = GetDataPath("crew_and_skills.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");

            string json = File.ReadAllText(path);
            var data = JsonSerializer.Deserialize<CrewAndSkillsConfigData>(json, JsonOptions);
            Assert.That(data, Is.Not.Null);

            var config = CrewAndSkillsConfig.FromData(data);
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            Assert.That(config.XpPerPlayerLevel, Is.EqualTo(650));
            Assert.That(config.LevelCurve.MaxPlayerLevel, Is.EqualTo(50));
            Assert.That(config.Crew.MaxActiveSlots, Is.EqualTo(4));
            Assert.That(config.Crew.Roles.Count, Is.EqualTo(5));
            Assert.That(itemsCfg.TryGetItem(config.Crew.FoodItemId, out _), Is.True);
            Assert.That(itemsCfg.TryGetItem(config.Crew.WaterItemId, out _), Is.True);
            Assert.That(config.Crew.FindById("crew_medic"), Is.Not.Null);
            Assert.That(config.Crew.FindById("crew_weapons"), Is.Not.Null);
            Assert.That(config.Crew.FindById("crew_armor"), Is.Not.Null);
            Assert.That(config.Crew.FindById("crew_cook"), Is.Not.Null);
            Assert.That(config.Crew.FindById("crew_mechanic"), Is.Not.Null);

            Assert.That(config.Skills.Count, Is.EqualTo(44));
            Assert.That(config.GetSkillsByDiscipline(SkillDiscipline.Firearms).Count, Is.EqualTo(14));
            Assert.That(config.GetSkillsByDiscipline(SkillDiscipline.MeleeAndStrength).Count, Is.EqualTo(10));
            Assert.That(config.GetSkillsByDiscipline(SkillDiscipline.StealthAndSurvival).Count, Is.EqualTo(10));
            Assert.That(config.GetSkillsByDiscipline(SkillDiscipline.ScavengingAndLogistics).Count, Is.EqualTo(10));
            Assert.That(config.FindSkillById("skill_melee_basics"), Is.Not.Null);
            Assert.That(config.FindSkillById("skill_firearms_handling"), Is.Not.Null);
            Assert.That(config.FindSkillById("skill_capstone_marksman_ap"), Is.Not.Null);
        }

        [Test]
        public void WeaponsJson_DeserializesAndValidates()
        {
            string path = GetDataPath("weapons.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");

            string json = File.ReadAllText(path);
            var data = JsonSerializer.Deserialize<WeaponCatalogConfigData>(json, JsonOptions);
            Assert.That(data, Is.Not.Null);

            var config = WeaponCatalogConfig.FromData(data);
            Assert.That(config.Weapons.Count, Is.EqualTo(14));
            Assert.That(config.GetWeaponsBySlot(ActiveWeaponSlot.Melee).Count, Is.EqualTo(8));
            Assert.That(config.GetWeaponsBySlot(ActiveWeaponSlot.Firearm).Count, Is.EqualTo(6));
            Assert.That(config.Attachments.Count, Is.EqualTo(12));
            Assert.That(config.TryGetWeapon("gun_pistol_9mm", out WeaponDefinition pistol), Is.True);
            Assert.That(pistol.RangeMeters, Is.EqualTo(35.0f).Within(0.001f));
            Assert.That(config.TryGetWeapon("gun_shotgun_12g", out WeaponDefinition shotgun), Is.True);
            Assert.That(shotgun.AmmoItemId, Is.EqualTo("ammo_12g"));
            Assert.That(shotgun.PelletCount, Is.EqualTo(8));
            Assert.That(shotgun.SupportsAttachment(WeaponAttachmentFlags.Suppressor), Is.False);
            Assert.That(shotgun.SupportsAttachment(WeaponAttachmentFlags.Optic), Is.True);
            Assert.That(config.TryGetWeapon("gun_carbine_556", out WeaponDefinition carbine), Is.True);
            Assert.That(carbine.AmmoItemId, Is.EqualTo("ammo_556"));
            Assert.That(carbine.SupportsAttachment(WeaponAttachmentFlags.Suppressor), Is.True);
            Assert.That(config.TryGetWeapon("gun_dmr_sks", out WeaponDefinition dmr), Is.True);
            Assert.That(dmr.AmmoItemId, Is.EqualTo("ammo_762"));
            Assert.That(dmr.SupportsAttachment(WeaponAttachmentFlags.Bipod), Is.True);
            Assert.That(config.TryGetWeapon("gun_sniper_308", out WeaponDefinition sniper), Is.True);
            Assert.That(sniper.AmmoItemId, Is.EqualTo("ammo_308"));
            Assert.That(sniper.SupportsAttachment(WeaponAttachmentFlags.Scope6x), Is.True);
        }

        [Test]
        public void CoopRaidJson_DeserializesAndValidates()
        {
            string path = GetDataPath("coop_raid.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");

            string json = File.ReadAllText(path);
            var data = JsonSerializer.Deserialize<CoopRaidConfigData>(json, JsonOptions);
            Assert.That(data, Is.Not.Null);

            var config = CoopRaidConfig.FromData(data);
            Assert.That(config.MaxPlayers, Is.EqualTo(4));
            Assert.That(config.DefaultDirectIpPort, Is.EqualTo(7777));
            Assert.That(config.SteamTransportEnabledByDefault, Is.False);
            Assert.That(config.BleedoutDurationSeconds, Is.EqualTo(30.0f).Within(0.001f));
            Assert.That(config.ReviveHoldDurationSeconds, Is.EqualTo(4.5f).Within(0.001f));
            Assert.That(config.ReviveRangeMeters, Is.EqualTo(2.5f).Within(0.001f));
            Assert.That(config.ReviveCancelDistanceMeters, Is.EqualTo(3.0f).Within(0.001f));
            Assert.That(config.ReviveRestoredHealth, Is.EqualTo(30.0f).Within(0.001f));
            Assert.That(config.ZombiesIgnoreDownedPlayers, Is.True);
            Assert.That(config.ReviveInterruptedOnRescuerDamage, Is.True);
        }

        [Test]
        public void AtmosphereJson_DeserializesCaseSensitivelyAndValidates()
        {
            string path = GetDataPath("atmosphere.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");

            string json = File.ReadAllText(path);
            var data = JsonSerializer.Deserialize<AtmosphereConfigData>(json, JsonOptions);
            Assert.That(data, Is.Not.Null);

            var config = AtmosphereConfig.FromData(data);
            Assert.That(config.DefaultTimeOfDay, Is.EqualTo(RaidTimeOfDayPreset.LateAutumnDay));
            Assert.That(config.FlashlightDrainPerSecond, Is.EqualTo(0.45f).Within(0.001f));
            Assert.That(config.FlashlightStartsOnAtNight, Is.True);
            Assert.That(config.FlashlightStartsOnAtDay, Is.False);
            Assert.That(config.NightSightMultiplierFlashlightOff, Is.EqualTo(0.58f).Within(0.001f));
            Assert.That(config.NightSightMultiplierFlashlightOn, Is.EqualTo(1.15f).Within(0.001f));
            Assert.That(config.DaySightMultiplier, Is.EqualTo(1.0f).Within(0.001f));
        }

        [Test]
        public void SectorsJson_DeserializesAndValidates()
        {
            string path = GetDataPath("sectors.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");

            string json = File.ReadAllText(path);
            bool ok = SectorCatalogConfig.TryFromJson(json, out SectorCatalogConfig catalog, out string error);
            Assert.That(ok, Is.True, $"sectors.json parse failed: {error}");
            Assert.That(catalog, Is.Not.Null);
            Assert.That(catalog.Sectors.Count, Is.EqualTo(6));
            Assert.That(catalog.FindById("sector_01_lindenstrasse"), Is.Not.Null);
            Assert.That(catalog.FindById("sector_01_lindenstrasse").IsPlayableInBuild, Is.True);
            Assert.That(catalog.FindById("sector_02_altstadt"), Is.Not.Null);
            Assert.That(catalog.FindById("sector_02_altstadt").IsPlayableInBuild, Is.True);
            Assert.That(catalog.FindById("sector_03_klaerwerk"), Is.Not.Null);
            Assert.That(catalog.FindById("sector_03_klaerwerk").IsPlayableInBuild, Is.True);
            Assert.That(catalog.FindById("sector_04_klinik").TravelMode, Is.EqualTo(SectorTravelMode.Vehicle));
            Assert.That(catalog.FindById("sector_04_klinik").IsPlayableInBuild, Is.True);
            Assert.That(catalog.FindById("sector_05_bahnhof").TravelMode, Is.EqualTo(SectorTravelMode.Vehicle));
            Assert.That(catalog.FindById("sector_05_bahnhof").IsPlayableInBuild, Is.True);
            Assert.That(catalog.FindById("sector_06_chemiepark").TravelMode, Is.EqualTo(SectorTravelMode.Vehicle));
            Assert.That(catalog.FindById("sector_06_chemiepark").IsPlayableInBuild, Is.True);
            var profileNoVehicle = new ProfileSaveRecord { VehicleUnlocked = false };
            SectorDeployCheck noVehicleCheck = catalog.EvaluateDeployment("sector_04_klinik", profileNoVehicle, isInfectedInHub: false);
            Assert.That(noVehicleCheck.CanDeploy, Is.False);
            Assert.That(noVehicleCheck.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeVehicleRequired));
            SectorDeployCheck bahnhofNoVehicleCheck = catalog.EvaluateDeployment("sector_05_bahnhof", profileNoVehicle, isInfectedInHub: false);
            Assert.That(bahnhofNoVehicleCheck.CanDeploy, Is.False);
            Assert.That(bahnhofNoVehicleCheck.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeVehicleRequired));
            SectorDeployCheck chemieNoVehicleCheck = catalog.EvaluateDeployment("sector_06_chemiepark", profileNoVehicle, isInfectedInHub: false);
            Assert.That(chemieNoVehicleCheck.CanDeploy, Is.False);
            Assert.That(chemieNoVehicleCheck.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeVehicleRequired));
            var profileWithVehicleNoFuel = new ProfileSaveRecord { VehicleUnlocked = true };
            SectorDeployCheck noFuelCheck = catalog.EvaluateDeployment("sector_04_klinik", profileWithVehicleNoFuel, isInfectedInHub: false);
            Assert.That(noFuelCheck.CanDeploy, Is.False);
            Assert.That(noFuelCheck.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeFuelRequired));
            var profileWithVehicle = new ProfileSaveRecord
            {
                VehicleUnlocked = true,
                Stash = new System.Collections.Generic.List<ItemStack>
                {
                    new ItemStack(SectorCatalogConfig.FuelCanisterItemId, 1)
                }
            };
            SectorDeployCheck unlockedCheck = catalog.EvaluateDeployment("sector_04_klinik", profileWithVehicle, isInfectedInHub: false);
            Assert.That(unlockedCheck.CanDeploy, Is.True);
            Assert.That(unlockedCheck.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeOk));
            SectorDeployCheck bahnhofUnlockedCheck = catalog.EvaluateDeployment("sector_05_bahnhof", profileWithVehicle, isInfectedInHub: false);
            Assert.That(bahnhofUnlockedCheck.CanDeploy, Is.True);
            Assert.That(bahnhofUnlockedCheck.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeOk));
            SectorDeployCheck chemieUnlockedCheck = catalog.EvaluateDeployment("sector_06_chemiepark", profileWithVehicle, isInfectedInHub: false);
            Assert.That(chemieUnlockedCheck.CanDeploy, Is.True);
            Assert.That(chemieUnlockedCheck.ReasonCode, Is.EqualTo(SectorDeployCheck.CodeOk));
        }
    }
}
