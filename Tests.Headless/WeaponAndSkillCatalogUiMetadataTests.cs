using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class WeaponAndSkillCatalogUiMetadataTests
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
        public void GetWeaponDisplayNamesForClass_SeparatesMeleeLightAndMeleeHeavy()
        {
            WeaponCatalogConfig catalog = WeaponCatalogConfig.Default();

            IReadOnlyList<string> light = catalog.GetWeaponDisplayNamesForClass(WeaponClass.MeleeLight);
            IReadOnlyList<string> heavy = catalog.GetWeaponDisplayNamesForClass(WeaponClass.MeleeHeavy);

            Assert.That(light, Is.EqualTo(new[]
            {
                "Kampfmesser",
                "Taktischer Schlagstock",
                "Machete"
            }));
            Assert.That(heavy, Is.EqualTo(new[]
            {
                "Brechstange",
                "Schwere Rohrzange",
                "Baseballschläger",
                "Feuerwehraxt",
                "Vorschlaghammer"
            }));
            Assert.That(light, Is.Not.AnyOf(heavy));
            Assert.That(catalog.GetWeaponDisplayNamesForClass(WeaponClass.None), Is.Empty);
            Assert.That(catalog.FormatWeaponNamesForClass(WeaponClass.MeleeLight),
                Is.EqualTo("Kampfmesser, Taktischer Schlagstock, Machete"));
            Assert.That(catalog.FormatWeaponNamesForClass(WeaponClass.MeleeHeavy),
                Is.EqualTo("Brechstange, Schwere Rohrzange, Baseballschläger, Feuerwehraxt, Vorschlaghammer"));
            Assert.That(catalog.FormatWeaponNamesForClass(WeaponClass.MeleeLight, " · "),
                Is.EqualTo("Kampfmesser · Taktischer Schlagstock · Machete"));
        }

        [Test]
        public void FormatWeaponNamesForClasses_CoversFirearmFiltersAndDeduplicates()
        {
            WeaponCatalogConfig catalog = WeaponCatalogConfig.Default();

            Assert.That(catalog.FormatWeaponNamesForClasses(new[] { WeaponClass.Pistol, WeaponClass.Smg }),
                Is.EqualTo("9mm Pistole, 9mm Maschinenpistole"));
            Assert.That(catalog.FormatWeaponNamesForClasses(new[] { WeaponClass.Shotgun }),
                Is.EqualTo("12G Pump-Action Schrotflinte"));
            Assert.That(catalog.FormatWeaponNamesForClasses(new[] { WeaponClass.Carbine }),
                Is.EqualTo("5.56 Karabiner"));
            Assert.That(catalog.FormatWeaponNamesForClasses(new[] { WeaponClass.Dmr, WeaponClass.Sniper }),
                Is.EqualTo("7.62 SKS, .308 AWP"));

            // Duplicate classes & WeaponClass.None are ignored cleanly
            Assert.That(catalog.FormatWeaponNamesForClasses(
                    new[] { WeaponClass.None, WeaponClass.Pistol, WeaponClass.Pistol, WeaponClass.Smg, WeaponClass.None }),
                Is.EqualTo("9mm Pistole, 9mm Maschinenpistole"));
            Assert.That(catalog.FormatWeaponNamesForClasses(Array.Empty<WeaponClass>()), Is.EqualTo(string.Empty));
            Assert.That(catalog.FormatWeaponNamesForClasses(null), Is.EqualTo(string.Empty));

            // Duplicate display names across distinct weapon IDs are deduplicated case-insensitively
            var customData = new WeaponCatalogConfigData
            {
                weapons = new List<WeaponDefinitionData>
                {
                    new WeaponDefinitionData { weaponId = "w1", displayName = "Testklinge", slot = "Melee", weaponClass = "MeleeLight" },
                    new WeaponDefinitionData { weaponId = "w2", displayName = "testklinge", slot = "Melee", weaponClass = "MeleeLight" },
                    new WeaponDefinitionData { weaponId = "w3", displayName = "Zweitklinge", slot = "Melee", weaponClass = "MeleeLight" }
                }
            };
            WeaponCatalogConfig customCatalog = WeaponCatalogConfig.FromData(customData);
            Assert.That(customCatalog.GetWeaponDisplayNamesForClass(WeaponClass.MeleeLight),
                Is.EqualTo(new[] { "Testklinge", "Zweitklinge" }));
        }

        [Test]
        public void GetWeaponClassLabelDe_MatchesSkillTreeMeleePathLabels()
        {
            CrewAndSkillsConfig skills = CrewAndSkillsConfig.Default();
            SkillDefinition lightFinesse = skills.FindSkillById("skill_melee_light_finesse");
            SkillDefinition heavyImpact = skills.FindSkillById("skill_melee_heavy_impact");

            Assert.That(lightFinesse, Is.Not.Null);
            Assert.That(heavyImpact, Is.Not.Null);
            Assert.That(WeaponDefinition.GetWeaponClassLabelDe(WeaponClass.MeleeLight), Is.EqualTo("Leichte Klingen"));
            Assert.That(WeaponDefinition.GetWeaponClassLabelDe(WeaponClass.MeleeHeavy), Is.EqualTo("Schwere Wucht"));
            Assert.That(WeaponDefinition.GetWeaponClassLabelDe(WeaponClass.MeleeLight), Is.EqualTo(lightFinesse.PathLabelDe));
            Assert.That(WeaponDefinition.GetWeaponClassLabelDe(WeaponClass.MeleeHeavy), Is.EqualTo(heavyImpact.PathLabelDe));
        }

        [Test]
        public void FormatSkillTargetWeaponsDe_FormatsSpecializedNodesAndReturnsEmptyForGeneralNodes()
        {
            WeaponCatalogConfig weapons = WeaponCatalogConfig.Default();
            CrewAndSkillsConfig skills = CrewAndSkillsConfig.Default();

            string expectedLight = weapons.FormatWeaponNamesForClass(WeaponClass.MeleeLight);
            string expectedHeavy = weapons.FormatWeaponNamesForClass(WeaponClass.MeleeHeavy);

            // MeleeLight nodes
            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(skills.FindSkillById("skill_melee_light_finesse"), weapons),
                Is.EqualTo(expectedLight));
            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(skills.FindSkillById("skill_melee_light_precision"), weapons),
                Is.EqualTo(expectedLight));

            // MeleeHeavy nodes
            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(skills.FindSkillById("skill_melee_heavy_impact"), weapons),
                Is.EqualTo(expectedHeavy));
            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(skills.FindSkillById("skill_melee_heavy_momentum"), weapons),
                Is.EqualTo(expectedHeavy));

            // Firearm track nodes
            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(skills.FindSkillById("skill_cqb_9mm_basics"), weapons),
                Is.EqualTo("9mm Pistole, 9mm Maschinenpistole"));
            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(skills.FindSkillById("skill_breacher_12g_basics"), weapons),
                Is.EqualTo("12G Pump-Action Schrotflinte"));
            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(skills.FindSkillById("skill_carbine_556_basics"), weapons),
                Is.EqualTo("5.56 Karabiner"));
            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(skills.FindSkillById("skill_marksman_precision_basics"), weapons),
                Is.EqualTo("7.62 SKS, .308 AWP"));

            // General / non-specialized nodes must return empty string
            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(skills.FindSkillById("skill_melee_basics"), weapons),
                Is.EqualTo(string.Empty));
            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(skills.FindSkillById("skill_capstone_melee_master"), weapons),
                Is.EqualTo(string.Empty));
            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(skills.FindSkillById("skill_firearms_handling"), weapons),
                Is.EqualTo(string.Empty));
            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(skills.FindSkillById("skill_firearms_sightline"), weapons),
                Is.EqualTo(string.Empty));
            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(skills.FindSkillById("skill_strength_carry"), weapons),
                Is.EqualTo(string.Empty));
            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(skills.FindSkillById("skill_physique_vitality"), weapons),
                Is.EqualTo(string.Empty));
            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(skills.FindSkillById("skill_silent_step"), weapons),
                Is.EqualTo(string.Empty));
            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(skills.FindSkillById("skill_fast_scavenge"), weapons),
                Is.EqualTo(string.Empty));

            // Null safety
            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(null, weapons), Is.EqualTo(string.Empty));
            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(skills.FindSkillById("skill_melee_light_finesse"), null),
                Is.EqualTo(expectedLight));
        }

        [Test]
        public void FormatSkillTargetWeaponsDe_MatchesJsonCatalogData()
        {
            Assert.That(WeaponCatalogConfig.TryFromJson(
                File.ReadAllText(GetDataPath("weapons.json")), out WeaponCatalogConfig weaponsFromJson, out string err),
                Is.True, err);
            CrewAndSkillsConfig skillsFromJson = CrewAndSkillsConfig.FromData(
                JsonSerializer.Deserialize<CrewAndSkillsConfigData>(
                    File.ReadAllText(GetDataPath("crew_and_skills.json")), JsonOptions));

            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(
                    skillsFromJson.FindSkillById("skill_melee_light_finesse"), weaponsFromJson),
                Is.EqualTo(weaponsFromJson.FormatWeaponNamesForClass(WeaponClass.MeleeLight)));
            Assert.That(SkillTreeSystem.FormatSkillTargetWeaponsDe(
                    skillsFromJson.FindSkillById("skill_melee_heavy_impact"), weaponsFromJson),
                Is.EqualTo(weaponsFromJson.FormatWeaponNamesForClass(WeaponClass.MeleeHeavy)));
        }

        [Test]
        public void MedbayStationDisplayNames_UseMedbay()
        {
            BunkerAndCraftingConfig defaultCfg = BunkerAndCraftingConfig.Default();
            BunkerAndCraftingConfig jsonCfg = BunkerAndCraftingConfig.FromData(
                JsonSerializer.Deserialize<BunkerAndCraftingConfigData>(
                    File.ReadAllText(GetDataPath("bunker_and_crafting.json")), JsonOptions));

            BunkerStationDefinition medbay = defaultCfg.GetStation(BunkerStationType.Medbay);
            BunkerStationDefinition medbayJson = jsonCfg.GetStation(BunkerStationType.Medbay);
            Assert.That(medbay, Is.Not.Null);
            Assert.That(medbayJson, Is.Not.Null);
            Assert.That(medbay.DisplayName, Is.EqualTo("Medbay & Schleuse"));
            Assert.That(medbayJson.DisplayName, Is.EqualTo(medbay.DisplayName));
            Assert.That(CraftingSystem.GetStationShortGermanName(BunkerStationType.Medbay), Is.EqualTo("Medbay"));

            CraftingRecipeDefinition antidoteDefault = defaultCfg.FindRecipe("craft_antidote");
            CraftingRecipeDefinition antidoteJson = jsonCfg.FindRecipe("craft_antidote");
            Assert.That(antidoteDefault, Is.Not.Null);
            Assert.That(antidoteJson, Is.Not.Null);
            Assert.That(antidoteDefault.Description, Does.Contain("Medbay").And.Not.Contain("Sanitätsstation"));
            Assert.That(antidoteJson.Description, Is.EqualTo(antidoteDefault.Description));

            SectorDeployCheck quarantine = SectorCatalogConfig.Default()
                .EvaluateDeployment("sector_01_lindenstrasse", new ProfileSaveRecord { VehicleUnlocked = false }, isInfectedInHub: true);
            Assert.That(quarantine.CanDeploy, Is.False);
            Assert.That(quarantine.ReasonMessageDe, Does.Contain("Medbay").And.Not.Contain("Sanitätsstation"));

            ItemsAndLoadoutsConfig itemsDefault = ItemsAndLoadoutsConfig.Default();
            ItemsAndLoadoutsConfig itemsJson = ItemsAndLoadoutsConfig.FromData(
                JsonSerializer.Deserialize<ItemsAndLoadoutsConfigData>(
                    File.ReadAllText(GetDataPath("items_and_loadouts.json")), JsonOptions));
            Assert.That(itemsDefault.TryGetItem("loot_med_supplies", out ItemDefinition medSuppliesDefault), Is.True);
            Assert.That(itemsJson.TryGetItem("loot_med_supplies", out ItemDefinition medSuppliesJson), Is.True);
            Assert.That(medSuppliesDefault.Description, Does.Contain("Medbay-Ausbau").And.Not.Contain("Sanitätsstation"));
            Assert.That(medSuppliesJson.Description, Is.EqualTo(medSuppliesDefault.Description));
        }
    }
}
