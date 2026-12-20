using System;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class WeaponModdingAndSaveV5Tests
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

        [Test]
        public void WeaponsJson_MatchesDefaultCatalogAndTryFromJsonParser()
        {
            string json = File.ReadAllText(GetDataPath("weapons.json"));
            var data = JsonSerializer.Deserialize<WeaponCatalogConfigData>(json, JsonOptions);
            Assert.That(data, Is.Not.Null);

            WeaponCatalogConfig fromData = WeaponCatalogConfig.FromData(data);
            Assert.That(WeaponCatalogConfig.TryFromJson(json, out WeaponCatalogConfig fromSimpleJson, out string err), Is.True, err);
            WeaponCatalogConfig fallback = WeaponCatalogConfig.Default();

            Assert.That(fromData.Weapons.Count, Is.EqualTo(fallback.Weapons.Count));
            Assert.That(fromSimpleJson.Weapons.Count, Is.EqualTo(fallback.Weapons.Count));
            Assert.That(fromData.Attachments.Count, Is.EqualTo(fallback.Attachments.Count));

            for (int i = 0; i < fallback.Weapons.Count; i++)
            {
                WeaponDefinition expected = fallback.Weapons[i];
                Assert.That(fromData.TryGetWeapon(expected.WeaponId, out WeaponDefinition actualJson), Is.True);
                Assert.That(fromSimpleJson.TryGetWeapon(expected.WeaponId, out WeaponDefinition actualSimple), Is.True);

                Assert.That(actualJson.Slot, Is.EqualTo(expected.Slot));
                Assert.That(actualJson.AmmoItemId, Is.EqualTo(expected.AmmoItemId));
                Assert.That(actualJson.Damage, Is.EqualTo(expected.Damage));
                Assert.That(actualJson.PelletCount, Is.EqualTo(expected.PelletCount));
                Assert.That(actualJson.MagazineCapacity, Is.EqualTo(expected.MagazineCapacity));
                Assert.That(actualJson.SupportedAttachments, Is.EqualTo(expected.SupportedAttachments));
                Assert.That(actualJson.MeleeArcMinDot, Is.EqualTo(expected.MeleeArcMinDot).Within(0.0001f));
                Assert.That(actualJson.MeleeMaxTargets, Is.EqualTo(expected.MeleeMaxTargets));
                Assert.That(actualJson.SupportedFireModeFlags, Is.EqualTo(expected.SupportedFireModeFlags));
                Assert.That(actualJson.DefaultFireMode, Is.EqualTo(expected.DefaultFireMode));
                Assert.That(actualJson.FullAutoCooldownSeconds, Is.EqualTo(expected.FullAutoCooldownSeconds).Within(0.0001f));
                Assert.That(actualJson.BurstCount, Is.EqualTo(expected.BurstCount));
                Assert.That(actualJson.BurstShotIntervalSeconds, Is.EqualTo(expected.BurstShotIntervalSeconds).Within(0.0001f));
                Assert.That(actualJson.BurstCooldownSeconds, Is.EqualTo(expected.BurstCooldownSeconds).Within(0.0001f));
                Assert.That(actualJson.FullAutoSpreadMultiplier, Is.EqualTo(expected.FullAutoSpreadMultiplier).Within(0.0001f));
                Assert.That(actualJson.FullAutoRecoilMultiplier, Is.EqualTo(expected.FullAutoRecoilMultiplier).Within(0.0001f));
                Assert.That(actualJson.SustainedBloomPerShotDegrees, Is.EqualTo(expected.SustainedBloomPerShotDegrees).Within(0.0001f));
                Assert.That(actualJson.MaxSustainedBloomDegrees, Is.EqualTo(expected.MaxSustainedBloomDegrees).Within(0.0001f));
                Assert.That(actualJson.BloomDecayPerSecondDegrees, Is.EqualTo(expected.BloomDecayPerSecondDegrees).Within(0.0001f));
                Assert.That(actualSimple.Damage, Is.EqualTo(expected.Damage));
                Assert.That(actualSimple.SupportedAttachments, Is.EqualTo(expected.SupportedAttachments));
                Assert.That(actualSimple.MeleeArcMinDot, Is.EqualTo(expected.MeleeArcMinDot).Within(0.0001f));
                Assert.That(actualSimple.MeleeMaxTargets, Is.EqualTo(expected.MeleeMaxTargets));
                Assert.That(actualSimple.SupportedFireModeFlags, Is.EqualTo(expected.SupportedFireModeFlags));
                Assert.That(actualSimple.DefaultFireMode, Is.EqualTo(expected.DefaultFireMode));
                Assert.That(actualSimple.FullAutoCooldownSeconds, Is.EqualTo(expected.FullAutoCooldownSeconds).Within(0.0001f));
                Assert.That(actualSimple.BurstCount, Is.EqualTo(expected.BurstCount));
                Assert.That(actualSimple.BurstShotIntervalSeconds, Is.EqualTo(expected.BurstShotIntervalSeconds).Within(0.0001f));
                Assert.That(actualSimple.BurstCooldownSeconds, Is.EqualTo(expected.BurstCooldownSeconds).Within(0.0001f));
                Assert.That(actualSimple.FullAutoSpreadMultiplier, Is.EqualTo(expected.FullAutoSpreadMultiplier).Within(0.0001f));
                Assert.That(actualSimple.FullAutoRecoilMultiplier, Is.EqualTo(expected.FullAutoRecoilMultiplier).Within(0.0001f));
                Assert.That(actualSimple.SustainedBloomPerShotDegrees, Is.EqualTo(expected.SustainedBloomPerShotDegrees).Within(0.0001f));
                Assert.That(actualSimple.MaxSustainedBloomDegrees, Is.EqualTo(expected.MaxSustainedBloomDegrees).Within(0.0001f));
                Assert.That(actualSimple.BloomDecayPerSecondDegrees, Is.EqualTo(expected.BloomDecayPerSecondDegrees).Within(0.0001f));
            }
        }

        [Test]
        public void ItemsAndCrewJson_MatchFallbackDefaultsAndGenericizedTexts()
        {
            string itemsJson = File.ReadAllText(GetDataPath("items_and_loadouts.json"));
            ItemsAndLoadoutsConfig itemsFromJson = ItemsAndLoadoutsConfig.FromData(
                JsonSerializer.Deserialize<ItemsAndLoadoutsConfigData>(itemsJson, JsonOptions));
            ItemsAndLoadoutsConfig itemsDefault = ItemsAndLoadoutsConfig.Default();

            Assert.That(itemsFromJson.ItemsById.Count, Is.EqualTo(itemsDefault.ItemsById.Count));

            string crewJson = File.ReadAllText(GetDataPath("crew_and_skills.json"));
            CrewAndSkillsConfig crewFromJson = CrewAndSkillsConfig.FromData(
                JsonSerializer.Deserialize<CrewAndSkillsConfigData>(crewJson, JsonOptions));

            CrewRoleDefinition klara = crewFromJson.Crew.FindById("crew_weapons");
            Assert.That(klara, Is.Not.Null);
            Assert.That(klara.Description, Does.Not.Contain("9mm"));
            Assert.That(klara.Description, Does.Not.Contain("Brechstangen"));

            SkillDefinition meleeSkill = crewFromJson.FindSkillById("skill_crowbar_impact");
            Assert.That(meleeSkill, Is.Not.Null);
            Assert.That(meleeSkill.DisplayName, Is.EqualTo("Nahkampf-Wucht"));
            Assert.That(meleeSkill.Description, Does.Not.Contain("Brechstange"));

            SkillDefinition firearmSkill = crewFromJson.FindSkillById("skill_pistol_control");
            Assert.That(firearmSkill, Is.Not.Null);
            Assert.That(firearmSkill.DisplayName, Is.EqualTo("Schusswaffen-Beherrschung"));
            Assert.That(firearmSkill.Description, Does.Not.Contain("9mm"));
        }

        [Test]
        public void JsonLoadedCatalog_SupportsMultiCaliberLoadoutAndShotgunPelletsInRaid()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.FromData(
                JsonSerializer.Deserialize<ItemsAndLoadoutsConfigData>(File.ReadAllText(GetDataPath("items_and_loadouts.json")), JsonOptions));
            WeaponCatalogConfig weaponCfg = WeaponCatalogConfig.FromData(
                JsonSerializer.Deserialize<WeaponCatalogConfigData>(File.ReadAllText(GetDataPath("weapons.json")), JsonOptions));

            var session = new HubRaidSession(itemsCfg, CrewAndSkillsConfig.Default(), weaponCfg);
            session.Profile.AddToStash("gun_shotgun_12g", 1);
            session.Profile.AddToStash("ammo_12g", 18);
            session.Profile.AddToStash("mod_extended_mag", 1);
            session.Profile.AddToStash("mod_tactical_light", 1);

            Assert.That(session.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_shotgun_12g").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_extended_mag").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_tactical_light").Succeeded, Is.True);

            WeaponStatsSnapshot preview = session.GetSelectedWeaponStatsSnapshot(ActiveWeaponSlot.Firearm);
            Assert.That(preview.PelletCount, Is.EqualTo(8));
            Assert.That(preview.AmmoItemId, Is.EqualTo("ammo_12g"));
            Assert.That(preview.MagazineCapacity, Is.EqualTo(9)); // 6 + 3
            Assert.That(preview.TacticalLightRangeMultiplier, Is.GreaterThan(1.2f));

            Assert.That(session.TryStartRaid(session.CreateCurrentLoadoutSelection(takeMelee: true, takeFirearm: true, ammoCount: 18)), Is.True);
            Assert.That(session.CurrentRaid.CarriedItems.GetCount("ammo_12g"), Is.EqualTo(18));

            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(session.CurrentRaid, weaponCatalog: weaponCfg);
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(9));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(9));

            AttackAttemptResult blast = combat.TryAttack(SimVector3.Zero, new NoiseEventBus());
            Assert.That(blast.Succeeded, Is.True);
            Assert.That(blast.PelletCount, Is.EqualTo(8));
            Assert.That(blast.Damage, Is.EqualTo(18));
            Assert.That(blast.EmittedNoise.RadiusMeters, Is.EqualTo(58.0f).Within(0.05f));
        }
    }
}
