using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class Sprint1ConfigFileTests
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = true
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
            Assert.That(config.ItemsById.Count, Is.EqualTo(14));
            Assert.That(config.TryGetItem("weapon_bow", out ItemDefinition bowDef), Is.True);
            Assert.That(bowDef.Category, Is.EqualTo(ItemCategory.Bow));
            Assert.That(bowDef.GridWidth, Is.EqualTo(1));
            Assert.That(bowDef.GridHeight, Is.EqualTo(3));
            Assert.That(config.TryGetItem("ammo_arrows", out ItemDefinition arrowsDef), Is.True);
            Assert.That(arrowsDef.Category, Is.EqualTo(ItemCategory.Ammo));
            Assert.That(arrowsDef.MaxStack, Is.GreaterThanOrEqualTo(12));
            Assert.That(config.BowWeaponId, Is.EqualTo("weapon_bow"));
            Assert.That(config.ArrowItemId, Is.EqualTo("ammo_arrows"));
            Assert.That(config.TryGetItem("loot_scrap_metal", out ItemDefinition scrap), Is.True);
            Assert.That(scrap.GridWidth, Is.EqualTo(1));
            Assert.That(config.TryGetItem("loot_med_supplies", out ItemDefinition medSup), Is.True);
            Assert.That(medSup.GridWidth, Is.EqualTo(1));
            Assert.That(config.TryGetItem("loot_vehicle_parts", out ItemDefinition vehParts), Is.True);
            Assert.That(vehParts.GridWidth, Is.EqualTo(2));
            Assert.That(vehParts.GridHeight, Is.EqualTo(2));
            Assert.That(config.StartingCredits, Is.EqualTo(450));
            Assert.That(config.SecureContainerCapacity, Is.EqualTo(2));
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
            Assert.That(config.BowWeaponId, Is.EqualTo("weapon_bow"));
            Assert.That(config.BowMaxDamage, Is.GreaterThan(config.BowMinDamage));
            Assert.That(config.BowFullDrawSeconds, Is.GreaterThan(config.BowMinDrawSeconds));
            Assert.That(config.BowNoiseRadiusMeters, Is.LessThan(config.FirearmNoiseRadiusMeters * 0.35f));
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
            TraderDefinition qm = config.FindById("trader_quartermaster");
            Assert.That(qm, Is.Not.Null);
            Assert.That(qm.FindOffer("qm_bow"), Is.Not.Null);
            Assert.That(qm.FindOffer("qm_arrows_12"), Is.Not.Null);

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
            Assert.That(config.VehicleUnlock.RequiredGarageLevel, Is.EqualTo(1));
            Assert.That(config.Recipes.Count, Is.GreaterThanOrEqualTo(9));
            Assert.That(config.FindRecipe("craft_arrows_bundle"), Is.Not.Null);
            Assert.That(config.FindRecipe("craft_hunting_bow"), Is.Not.Null);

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
            Assert.That(config.XpPerPlayerLevel, Is.EqualTo(500));
            Assert.That(config.Crew.MaxActiveSlots, Is.EqualTo(4));
            Assert.That(config.Crew.Roles.Count, Is.EqualTo(5));
            Assert.That(itemsCfg.TryGetItem(config.Crew.FoodItemId, out _), Is.True);
            Assert.That(itemsCfg.TryGetItem(config.Crew.WaterItemId, out _), Is.True);
            Assert.That(config.Crew.FindById("crew_medic"), Is.Not.Null);
            Assert.That(config.Crew.FindById("crew_weapons"), Is.Not.Null);
            Assert.That(config.Crew.FindById("crew_armor"), Is.Not.Null);
            Assert.That(config.Crew.FindById("crew_cook"), Is.Not.Null);
            Assert.That(config.Crew.FindById("crew_mechanic"), Is.Not.Null);

            Assert.That(config.Skills.Count, Is.EqualTo(9));
            Assert.That(config.GetSkillsByDiscipline(SkillDiscipline.StealthAndSurvival).Count, Is.EqualTo(3));
            Assert.That(config.GetSkillsByDiscipline(SkillDiscipline.CombatAndWeapons).Count, Is.EqualTo(3));
            Assert.That(config.GetSkillsByDiscipline(SkillDiscipline.ScavengingAndTech).Count, Is.EqualTo(3));
        }
    }
}
