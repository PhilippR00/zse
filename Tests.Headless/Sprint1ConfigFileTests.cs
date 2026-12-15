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
            Assert.That(config.ItemsById.Count, Is.EqualTo(9));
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
    }
}
