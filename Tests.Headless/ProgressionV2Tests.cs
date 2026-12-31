using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class ProgressionV2Tests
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

        private static CrewAndSkillsConfig LoadCrewConfigFromJson()
        {
            string json = File.ReadAllText(GetDataPath("crew_and_skills.json"));
            CrewAndSkillsConfigData data = JsonSerializer.Deserialize<CrewAndSkillsConfigData>(json, JsonOptions);
            return CrewAndSkillsConfig.FromData(data);
        }

        private static WeaponCatalogConfig LoadWeaponCatalogFromJson()
        {
            string json = File.ReadAllText(GetDataPath("weapons.json"));
            WeaponCatalogConfigData data = JsonSerializer.Deserialize<WeaponCatalogConfigData>(json, JsonOptions);
            return WeaponCatalogConfig.FromData(data);
        }

        private static void UnlockSkillsToLevel(PlayerProfileState profile, CrewAndSkillsConfig csCfg, int level = 50)
        {
            profile.AddXp(csCfg.LevelCurve.GetTotalXpForLevel(level));
        }

        private static void InvestToMax(PlayerProfileState profile, string skillId, CrewAndSkillsConfig csCfg)
        {
            SkillDefinition def = csCfg.FindSkillById(skillId);
            Assert.That(def, Is.Not.Null, $"Unknown skillId '{skillId}'.");
            while (profile.GetSkillRank(skillId) < def.MaxRank)
            {
                SkillActionResult res = SkillTreeSystem.TryAllocateSkill(profile, skillId, csCfg);
                Assert.That(res.Succeeded, Is.True, $"Failed to allocate '{skillId}': {res.MessageDe}");
            }
        }

        private static void InvestRanks(PlayerProfileState profile, string skillId, int ranks, CrewAndSkillsConfig csCfg)
        {
            for (int i = 0; i < ranks; i++)
            {
                SkillActionResult res = SkillTreeSystem.TryAllocateSkill(profile, skillId, csCfg);
                Assert.That(res.Succeeded, Is.True, $"Failed to allocate rank {i + 1} of '{skillId}': {res.MessageDe}");
            }
        }

        [Test]
        public void PlayerLevelCurve_MonotonicityBoundariesMilestonesRespecAndRankTitles()
        {
            PlayerLevelCurve curve = PlayerLevelCurve.Default;

            Assert.That(curve.MaxPlayerLevel, Is.EqualTo(50));
            Assert.That(curve.ComputeLevel(0), Is.EqualTo(1));
            Assert.That(curve.GetTotalXpForLevel(1), Is.EqualTo(0));
            Assert.That(curve.GetXpRequiredForNextLevel(1), Is.EqualTo(650));

            int prevStep = 0;
            int prevTotal = -1;
            for (int level = 1; level <= curve.MaxPlayerLevel; level++)
            {
                int total = curve.GetTotalXpForLevel(level);
                Assert.That(total, Is.GreaterThan(prevTotal), $"Total XP must strictly increase at Lv {level}.");
                Assert.That(curve.ComputeLevel(total), Is.EqualTo(level), $"Exact threshold must yield Lv {level}.");

                if (level > 1)
                {
                    Assert.That(curve.ComputeLevel(total - 1), Is.EqualTo(level - 1), $"Threshold-1 must stay Lv {level - 1}.");
                }

                if (level < curve.MaxPlayerLevel)
                {
                    int step = curve.GetXpRequiredForNextLevel(level);
                    Assert.That(step, Is.GreaterThan(0));
                    Assert.That(step, Is.GreaterThanOrEqualTo(prevStep), $"XP step must be monotonic at Lv {level}.");
                    Assert.That(total + step, Is.EqualTo(curve.GetTotalXpForLevel(level + 1)));
                    prevStep = step;
                }
                else
                {
                    Assert.That(curve.GetXpRequiredForNextLevel(level), Is.EqualTo(0));
                }

                prevTotal = total;
            }

            // Milestone Skill Points: Lv 1=1, Lv 5=6, Lv 10=12, Lv 50=60
            Assert.That(curve.ComputeTotalEarnedSkillPointsForLevel(1), Is.EqualTo(1));
            Assert.That(curve.ComputeTotalEarnedSkillPointsForLevel(5), Is.EqualTo(6));
            Assert.That(curve.ComputeTotalEarnedSkillPointsForLevel(10), Is.EqualTo(12));
            Assert.That(curve.ComputeTotalEarnedSkillPointsForLevel(50), Is.EqualTo(60));

            // Multi-level-up across milestone Lv 5 (Lv 3 -> Lv 6 grants +4 SP: 3 level-ups + 1 milestone bonus)
            int xpLv3 = curve.GetTotalXpForLevel(3);
            int xpLv6 = curve.GetTotalXpForLevel(6);
            var jump = new RaidSummarySnapshot(
                RaidOutcome.Extracted,
                survived: true,
                extractedInfected: false,
                xpGained: xpLv6 - xpLv3,
                totalXpAfter: xpLv6,
                creditsGained: 100,
                totalCreditsAfter: 550,
                raidDurationSeconds: 300.0,
                kills: 10,
                retainedToStash: Array.Empty<ItemStack>(),
                savedBySecureContainer: Array.Empty<ItemStack>(),
                lostOnDeath: Array.Empty<ItemStack>(),
                zombieKills: 8,
                raiderKills: 2,
                headshotKills: 4,
                lootedItemCount: 10,
                xpPerLevel: curve.BaseXp,
                xpBeforeOverride: xpLv3,
                levelCurve: curve);
            Assert.That(jump.PlayerLevelBefore, Is.EqualTo(3));
            Assert.That(jump.PlayerLevelAfter, Is.EqualTo(6));
            Assert.That(jump.LeveledUp, Is.True);
            Assert.That(jump.SkillPointsGained, Is.EqualTo(4));
            Assert.That(jump.IsMaxLevel, Is.False);

            // MaxLevel clamp beyond Lv 50
            int xpOverMax = curve.GetTotalXpForLevel(50) + 500000;
            PlayerLevelProgress maxProg = curve.ComputeProgress(xpOverMax);
            Assert.That(maxProg.Level, Is.EqualTo(50));
            Assert.That(maxProg.IsMaxLevel, Is.True);
            Assert.That(maxProg.XpToNextLevel, Is.EqualTo(0));
            Assert.That(maxProg.XpRequiredForCurrentLevel, Is.EqualTo(0));
            Assert.That(maxProg.Progress01, Is.EqualTo(1.0f));
            Assert.That(curve.ComputeTotalEarnedSkillPoints(xpOverMax), Is.EqualTo(60));

            // Dynamic Respec Cost: 100 base + 25 * spent, capped at 1200
            Assert.That(curve.ComputeDynamicRespecCost(0), Is.EqualTo(100));
            Assert.That(curve.ComputeDynamicRespecCost(10), Is.EqualTo(350));
            Assert.That(curve.ComputeDynamicRespecCost(44), Is.EqualTo(1200));
            Assert.That(curve.ComputeDynamicRespecCost(60), Is.EqualTo(1200));

            // All 7 German rank titles
            var distinctTitles = new HashSet<string>(StringComparer.Ordinal)
            {
                PlayerLevelCurve.GetRankTitleDe(1),
                PlayerLevelCurve.GetRankTitleDe(5),
                PlayerLevelCurve.GetRankTitleDe(10),
                PlayerLevelCurve.GetRankTitleDe(15),
                PlayerLevelCurve.GetRankTitleDe(25),
                PlayerLevelCurve.GetRankTitleDe(35),
                PlayerLevelCurve.GetRankTitleDe(45)
            };
            Assert.That(distinctTitles.Count, Is.EqualTo(7));
            Assert.That(distinctTitles, Has.Member("Vorstadt-Überlebender"));
            Assert.That(distinctTitles, Has.Member("Plünderer"));
            Assert.That(distinctTitles, Has.Member("Sektor-Späher"));
            Assert.That(distinctTitles, Has.Member("Einsatz-Veteran"));
            Assert.That(distinctTitles, Has.Member("Quarantäne-Spezialist"));
            Assert.That(distinctTitles, Has.Member("Sperrzonen-Kommandant"));
            Assert.That(distinctTitles, Has.Member("Bunker-Legende"));
        }

        [Test]
        public void SkillTreeConfig_44Skills141Ranks_JsonMatchesDefaultExactly()
        {
            CrewAndSkillsConfig fromJson = LoadCrewConfigFromJson();
            CrewAndSkillsConfig fromDefault = CrewAndSkillsConfig.Default();

            Assert.That(fromJson.Skills.Count, Is.EqualTo(44));
            Assert.That(fromDefault.Skills.Count, Is.EqualTo(44));

            int jsonRanks = 0;
            int defaultRanks = 0;
            for (int i = 0; i < fromJson.Skills.Count; i++)
            {
                jsonRanks += fromJson.Skills[i].MaxRank;
            }
            for (int i = 0; i < fromDefault.Skills.Count; i++)
            {
                defaultRanks += fromDefault.Skills[i].MaxRank;
            }

            Assert.That(jsonRanks, Is.EqualTo(141));
            Assert.That(defaultRanks, Is.EqualTo(141));

            Assert.That(fromJson.GetSkillsByDiscipline(SkillDiscipline.Firearms).Count, Is.EqualTo(14));
            Assert.That(fromJson.GetSkillsByDiscipline(SkillDiscipline.MeleeAndStrength).Count, Is.EqualTo(10));
            Assert.That(fromJson.GetSkillsByDiscipline(SkillDiscipline.StealthAndSurvival).Count, Is.EqualTo(10));
            Assert.That(fromJson.GetSkillsByDiscipline(SkillDiscipline.ScavengingAndLogistics).Count, Is.EqualTo(10));

            Assert.That(fromJson.LevelCurve.BaseXp, Is.EqualTo(fromDefault.LevelCurve.BaseXp));
            Assert.That(fromJson.LevelCurve.LinearStep, Is.EqualTo(fromDefault.LevelCurve.LinearStep));
            Assert.That(fromJson.LevelCurve.QuadStep, Is.EqualTo(fromDefault.LevelCurve.QuadStep));
            Assert.That(fromJson.LevelCurve.RoundingStep, Is.EqualTo(fromDefault.LevelCurve.RoundingStep));
            Assert.That(fromJson.LevelCurve.RespecBaseCostCredits, Is.EqualTo(fromDefault.LevelCurve.RespecBaseCostCredits));
            Assert.That(fromJson.LevelCurve.RespecCostPerSpentPoint, Is.EqualTo(fromDefault.LevelCurve.RespecCostPerSpentPoint));
            Assert.That(fromJson.LevelCurve.RespecMaxCostCredits, Is.EqualTo(fromDefault.LevelCurve.RespecMaxCostCredits));

            for (int i = 0; i < fromDefault.Skills.Count; i++)
            {
                SkillDefinition exp = fromDefault.Skills[i];
                SkillDefinition act = fromJson.FindSkillById(exp.SkillId);
                Assert.That(act, Is.Not.Null, $"Missing skill '{exp.SkillId}' in crew_and_skills.json.");
                Assert.That(act.Discipline, Is.EqualTo(exp.Discipline), exp.SkillId);
                Assert.That(act.MaxRank, Is.EqualTo(exp.MaxRank), exp.SkillId);
                Assert.That(act.Tier, Is.EqualTo(exp.Tier), exp.SkillId);
                Assert.That(act.BranchColumn, Is.EqualTo(exp.BranchColumn), exp.SkillId);
                Assert.That(act.PathId, Is.EqualTo(exp.PathId), exp.SkillId);
                Assert.That(act.IsCapstone, Is.EqualTo(exp.IsCapstone), exp.SkillId);
                Assert.That(act.RequiredBranchPoints, Is.EqualTo(exp.RequiredBranchPoints), exp.SkillId);
                Assert.That(act.PrerequisiteSkillId, Is.EqualTo(exp.PrerequisiteSkillId), exp.SkillId);
                Assert.That(act.PrerequisiteMinRank, Is.EqualTo(exp.PrerequisiteMinRank), exp.SkillId);
                Assert.That(act.TargetWeaponClasses, Is.EqualTo(exp.TargetWeaponClasses), exp.SkillId);
                Assert.That(act.ExtraPelletCountPerRank, Is.EqualTo(exp.ExtraPelletCountPerRank), exp.SkillId);
                Assert.That(act.MaxHpBonusPerRank, Is.EqualTo(exp.MaxHpBonusPerRank), exp.SkillId);
                Assert.That(act.MedkitCuresBleeding, Is.EqualTo(exp.MedkitCuresBleeding), exp.SkillId);
                Assert.That(act.AntidoteHealHpPerRank, Is.EqualTo(exp.AntidoteHealHpPerRank), exp.SkillId);
            }

            // Sector XP multiplier parity
            string sectorsJson = File.ReadAllText(GetDataPath("sectors.json"));
            SectorCatalogConfig sectorsFromJson = SectorCatalogConfig.FromJson(sectorsJson);
            SectorCatalogConfig sectorsDefault = SectorCatalogConfig.Default();
            Assert.That(sectorsFromJson.Sectors.Count, Is.EqualTo(sectorsDefault.Sectors.Count));
            for (int i = 0; i < sectorsDefault.Sectors.Count; i++)
            {
                Assert.That(sectorsFromJson.Sectors[i].XpMultiplier,
                    Is.EqualTo(sectorsDefault.Sectors[i].XpMultiplier).Within(0.0001f),
                    sectorsDefault.Sectors[i].SectorId);
            }
        }

        [Test]
        public void SkillTreeGating_EnforcesBranchPointsPrerequisitesAndCapstoneMaxRank()
        {
            CrewAndSkillsConfig csCfg = LoadCrewConfigFromJson();
            var profile = new PlayerProfileState(ItemsAndLoadoutsConfig.Default());
            UnlockSkillsToLevel(profile, csCfg, 30);

            // Tier II blocked before 3 points in Firearms
            SkillActionResult tier2Blocked = SkillTreeSystem.TryAllocateSkill(profile, "skill_breacher_12g_basics", csCfg);
            Assert.That(tier2Blocked.Succeeded, Is.False);
            Assert.That(tier2Blocked.FailureReason, Is.EqualTo(SkillActionFailureReason.InsufficientBranchPoints));

            // Spend 3 in Tier I -> Tier II opens
            InvestRanks(profile, "skill_firearms_handling", 3, csCfg);
            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_breacher_12g_basics", csCfg).Succeeded, Is.True);

            // Tier III blocked before 7 branch points
            SkillActionResult tier3BranchBlocked = SkillTreeSystem.TryAllocateSkill(profile, "skill_breacher_12g_choke", csCfg);
            Assert.That(tier3BranchBlocked.Succeeded, Is.False);
            Assert.That(tier3BranchBlocked.FailureReason, Is.EqualTo(SkillActionFailureReason.InsufficientBranchPoints));

            // Spend up to 7 branch points without meeting prereq (breacher_12g_basics still rank 1 < 2)
            InvestRanks(profile, "skill_firearms_sightline", 3, csCfg); // 3 + 1 + 3 = 7
            SkillActionResult tier3PrereqBlocked = SkillTreeSystem.TryAllocateSkill(profile, "skill_breacher_12g_choke", csCfg);
            Assert.That(tier3PrereqBlocked.Succeeded, Is.False);
            Assert.That(tier3PrereqBlocked.FailureReason, Is.EqualTo(SkillActionFailureReason.PrerequisiteNotMet));

            // Raise prereq to rank 2 -> Tier III unlocked!
            InvestRanks(profile, "skill_breacher_12g_basics", 1, csCfg); // 8 total
            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_breacher_12g_choke", csCfg).Succeeded, Is.True); // 9 total

            // Capstone blocked before 12 branch points
            SkillActionResult capBranchBlocked = SkillTreeSystem.TryAllocateSkill(profile, "skill_capstone_12g_breacher", csCfg);
            Assert.That(capBranchBlocked.Succeeded, Is.False);
            Assert.That(capBranchBlocked.FailureReason, Is.EqualTo(SkillActionFailureReason.InsufficientBranchPoints));

            // Reach 12 branch points while choke is only rank 1 (< 2)
            InvestRanks(profile, "skill_firearms_handling", 1, csCfg); // 10
            InvestRanks(profile, "skill_firearms_sightline", 1, csCfg); // 11
            InvestRanks(profile, "skill_breacher_12g_basics", 1, csCfg); // 12
            SkillActionResult capPrereqBlocked = SkillTreeSystem.TryAllocateSkill(profile, "skill_capstone_12g_breacher", csCfg);
            Assert.That(capPrereqBlocked.Succeeded, Is.False);
            Assert.That(capPrereqBlocked.FailureReason, Is.EqualTo(SkillActionFailureReason.PrerequisiteNotMet));

            // Raise choke to rank 2 -> Capstone unlocked, then capped at rank 1
            InvestRanks(profile, "skill_breacher_12g_choke", 1, csCfg);
            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_capstone_12g_breacher", csCfg).Succeeded, Is.True);
            SkillActionResult capMax = SkillTreeSystem.TryAllocateSkill(profile, "skill_capstone_12g_breacher", csCfg);
            Assert.That(capMax.Succeeded, Is.False);
            Assert.That(capMax.FailureReason, Is.EqualTo(SkillActionFailureReason.AlreadyMaxRank));
        }

        [Test]
        public void WeaponClassModifiers_ApplyScopedToEachClassWithoutDoubleCounting()
        {
            CrewAndSkillsConfig csCfg = LoadCrewConfigFromJson();
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig weapons = LoadWeaponCatalogFromJson();

            // 1. 9mm CQB + 12G Breacher (+1 pellet = 9 pellets) + 5.56 Auto + DMR/Sniper Headshot & AP
            var gunProfile = new PlayerProfileState(itemsCfg);
            UnlockSkillsToLevel(gunProfile, csCfg, 50);

            InvestRanks(gunProfile, "skill_firearms_handling", 4, csCfg);
            InvestRanks(gunProfile, "skill_firearms_sightline", 4, csCfg);
            // 9mm CQB
            InvestRanks(gunProfile, "skill_cqb_9mm_basics", 4, csCfg);
            InvestRanks(gunProfile, "skill_cqb_9mm_rapid", 3, csCfg);
            InvestToMax(gunProfile, "skill_capstone_9mm_operator", csCfg);
            // 12G Shotgun
            InvestRanks(gunProfile, "skill_breacher_12g_basics", 4, csCfg);
            InvestRanks(gunProfile, "skill_breacher_12g_choke", 4, csCfg);
            InvestToMax(gunProfile, "skill_capstone_12g_breacher", csCfg);
            // 5.56 Carbine
            InvestRanks(gunProfile, "skill_carbine_556_basics", 4, csCfg);
            InvestRanks(gunProfile, "skill_carbine_556_auto", 4, csCfg);
            InvestToMax(gunProfile, "skill_capstone_556_assault", csCfg);
            // DMR / Sniper
            InvestRanks(gunProfile, "skill_marksman_precision_basics", 4, csCfg);
            InvestRanks(gunProfile, "skill_marksman_ballistics", 3, csCfg);
            InvestToMax(gunProfile, "skill_capstone_marksman_ap", csCfg);

            PlayerProgressionModifiers gunMods = SkillTreeSystem.ComputeModifiers(gunProfile, csCfg);

            // 9mm SMG checks
            WeaponStatsSnapshot baseSmg = weapons.BuildWeaponStatsSnapshot("gun_smg_9mm");
            WeaponStatsSnapshot modSmg = weapons.BuildWeaponStatsSnapshot("gun_smg_9mm", WeaponAttachmentFlags.Suppressor, gunMods);
            Assert.That(modSmg.MagazineCapacity, Is.GreaterThan(baseSmg.MagazineCapacity));
            Assert.That(modSmg.CooldownSeconds, Is.LessThan(baseSmg.CooldownSeconds));
            Assert.That(modSmg.ReloadSeconds, Is.LessThan(baseSmg.ReloadSeconds));
            Assert.That(modSmg.Damage, Is.GreaterThan(baseSmg.Damage));

            // 12G Shotgun: 8 + 1 = 9 pellets + AP bonus
            WeaponStatsSnapshot baseShotgun = weapons.BuildWeaponStatsSnapshot("gun_shotgun_12g");
            WeaponStatsSnapshot modShotgun = weapons.BuildWeaponStatsSnapshot("gun_shotgun_12g", WeaponAttachmentFlags.None, gunMods);
            Assert.That(baseShotgun.PelletCount, Is.EqualTo(8));
            Assert.That(modShotgun.PelletCount, Is.EqualTo(9));
            Assert.That(modShotgun.ArmorPenetrationBonus, Is.GreaterThanOrEqualTo(0.35f).Within(0.001f));

            // 5.56 Carbine: FullAutoSpreadMul & SustainedBloomMul & Magazine bonus
            WeaponStatsSnapshot baseCarbine = weapons.BuildWeaponStatsSnapshot("gun_carbine_556");
            WeaponStatsSnapshot modCarbine = weapons.BuildWeaponStatsSnapshot("gun_carbine_556", WeaponAttachmentFlags.None, gunMods);
            Assert.That(modCarbine.FullAutoSpreadMultiplier, Is.LessThan(baseCarbine.FullAutoSpreadMultiplier));
            Assert.That(modCarbine.BloomMultiplier, Is.LessThan(baseCarbine.BloomMultiplier));
            Assert.That(modCarbine.MagazineCapacity, Is.GreaterThan(baseCarbine.MagazineCapacity));

            // DMR/Sniper: Headshot bonus, AP bonus, Crouch spread/recoil bonus
            WeaponStatsSnapshot baseSniper = weapons.BuildWeaponStatsSnapshot("gun_sniper_308");
            WeaponStatsSnapshot modSniper = weapons.BuildWeaponStatsSnapshot("gun_sniper_308", WeaponAttachmentFlags.None, gunMods);
            Assert.That(modSniper.HeadshotBonusMultiplier, Is.GreaterThanOrEqualTo(1.50f).Within(0.001f));
            Assert.That(modSniper.ArmorPenetrationBonus, Is.GreaterThanOrEqualTo(0.35f).Within(0.001f));
            Assert.That(modSniper.CrouchSpreadMultiplier, Is.LessThan(baseSniper.CrouchSpreadMultiplier));
            Assert.That(modSniper.CrouchRecoilMultiplier, Is.LessThan(baseSniper.CrouchRecoilMultiplier));

            // CombatState parity & ZERO double-counting check!
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            var loadout = new ActiveRaidLoadout("melee_crowbar", "gun_shotgun_12g", 2, itemsCfg);
            loadout.TryAddInitialBackpackItem("ammo_12g", 24);
            combat.ResetFromRaidLoadout(loadout, weaponCatalog: weapons);
            combat.ApplyProgressionModifiers(gunMods);
            combat.ApplyProgressionModifiers(gunMods); // Idempotent!

            combat.SwitchWeapon(ActiveWeaponSlot.Firearm);
            WeaponStatsSnapshot combatSnap = combat.GetWeaponStatsSnapshot(ActiveWeaponSlot.Firearm);
            Assert.That(combatSnap.Damage, Is.EqualTo(modShotgun.Damage));
            Assert.That(combatSnap.PelletCount, Is.EqualTo(9));
            Assert.That(combatSnap.ReloadSeconds, Is.EqualTo(modShotgun.ReloadSeconds).Within(0.001f));

            AttackAttemptResult shot = combat.TryAttack(SimVector3.Zero, new NoiseEventBus());
            Assert.That(shot.Succeeded, Is.True);
            Assert.That(shot.Damage, Is.EqualTo(modShotgun.Damage));
            Assert.That(shot.PelletCount, Is.EqualTo(9));
            Assert.That(combat.TryStartReload(), Is.True);
            float expectedScale = modShotgun.ReloadSeconds / PlayerCombatState.BaseShotgunReloadSeconds;
            float expectedSingleShellReload =
                (PlayerCombatState.ShotgunReloadStartSeconds +
                 PlayerCombatState.ShotgunReloadInsertShellSeconds +
                 PlayerCombatState.ShotgunReloadEndPumpSeconds) * expectedScale;
            float unmodSingleShellReload =
                (PlayerCombatState.ShotgunReloadStartSeconds +
                 PlayerCombatState.ShotgunReloadInsertShellSeconds +
                 PlayerCombatState.ShotgunReloadEndPumpSeconds) * (baseShotgun.ReloadSeconds / PlayerCombatState.BaseShotgunReloadSeconds);
            Assert.That(combat.IsShotgunShellReload, Is.True);
            Assert.That(combat.ReloadRemainingSeconds, Is.EqualTo(expectedSingleShellReload).Within(0.001f));
            Assert.That(combat.ReloadTotalDurationSeconds, Is.EqualTo(expectedSingleShellReload).Within(0.001f));
            Assert.That(combat.ReloadRemainingSeconds, Is.LessThan(unmodSingleShellReload));

            // 2. MeleeLight vs MeleeHeavy class isolation
            var meleeProfile = new PlayerProfileState(itemsCfg);
            UnlockSkillsToLevel(meleeProfile, csCfg, 30);
            InvestRanks(meleeProfile, "skill_melee_basics", 3, csCfg);
            InvestRanks(meleeProfile, "skill_melee_light_finesse", 2, csCfg);
            InvestRanks(meleeProfile, "skill_melee_heavy_impact", 2, csCfg);
            PlayerProgressionModifiers meleeMods = SkillTreeSystem.ComputeModifiers(meleeProfile, csCfg);

            WeaponStatsSnapshot knife = weapons.BuildWeaponStatsSnapshot("melee_combat_knife", WeaponAttachmentFlags.None, meleeMods);
            WeaponStatsSnapshot sledge = weapons.BuildWeaponStatsSnapshot("melee_sledgehammer", WeaponAttachmentFlags.None, meleeMods);
            Assert.That(knife.ArmorPenetrationBonus, Is.EqualTo(0f).Within(0.0001f), "Heavy impact AP must not leak to MeleeLight.");
            Assert.That(sledge.ArmorPenetrationBonus, Is.EqualTo(0.16f).Within(0.001f));
        }

        [Test]
        public void GameplayHooks_AllNewProgressionV2MechanicsWorkEndToEnd()
        {
            CrewAndSkillsConfig csCfg = LoadCrewConfigFromJson();
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig weapons = LoadWeaponCatalogFromJson();
            EnemiesConfig enemiesCfg = EnemiesConfig.Default();
            TraderCatalogConfig tradersCfg = TraderCatalogConfig.Default();
            CombatAndNoiseConfig combatCfg = CombatAndNoiseConfig.Default();
            SurvivalConfig survivalCfg = SurvivalConfig.Default();
            InfectionConfig infectionCfg = InfectionConfig.Default();
            AtmosphereConfig atmoCfg = AtmosphereConfig.Default();

            var profile = new PlayerProfileState(itemsCfg);
            profile.AddCredits(10000);
            UnlockSkillsToLevel(profile, csCfg, 50);

            // Melee & Physique: MaxHP 100 + 24 + 15 = 139, MeleeKillRefund +20, MoveSlow & Bruiser res, CarryWeight +kg
            InvestRanks(profile, "skill_melee_basics", 3, csCfg);
            InvestRanks(profile, "skill_strength_carry", 4, csCfg);
            InvestRanks(profile, "skill_physique_vitality", 4, csCfg); // +24 HP
            InvestRanks(profile, "skill_physique_arm_conditioning", 3, csCfg);
            InvestToMax(profile, "skill_capstone_melee_master", csCfg); // +20 Arm-Stamina / Melee-Kill
            InvestToMax(profile, "skill_capstone_unstoppable", csCfg); // +15 HP, -45% slow, -45% bruiser drain

            // Stealth & Survival: Crouch noise, Infection chance, Bleed DPS, Flashlight, Night sight, Cap penalty
            InvestRanks(profile, "skill_silent_step", 2, csCfg);
            InvestRanks(profile, "skill_stamina_economy", 2, csCfg);
            InvestRanks(profile, "skill_shadow_walker", 2, csCfg);
            InvestRanks(profile, "skill_infection_resistance", 2, csCfg); // -8% infection chance
            InvestRanks(profile, "skill_blood_clotting", 2, csCfg); // -20% bleed DPS
            InvestRanks(profile, "skill_night_adaptation", 2, csCfg); // -30% drain, +20% range
            InvestToMax(profile, "skill_capstone_zone_ghost", csCfg); // -20% night enemy sight
            InvestToMax(profile, "skill_capstone_iron_constitution", csCfg); // -50% survival cap penalty

            // Scavenging & Logistics: Medkit Bleed Cure, Antidote +25 HP, Consumable restore, Trader discount, Exfil credits
            InvestRanks(profile, "skill_fast_scavenge", 2, csCfg);
            InvestRanks(profile, "skill_first_aid", 2, csCfg);
            InvestRanks(profile, "skill_barter_mastery", 2, csCfg); // -8% buy price
            InvestRanks(profile, "skill_field_medic", 2, csCfg); // +20% consumable restore
            InvestRanks(profile, "skill_scrap_salvager", 2, csCfg); // +16% exfil credits
            InvestRanks(profile, "skill_trauma_care", 2, csCfg); // Medkit cures bleed
            InvestToMax(profile, "skill_capstone_field_surgeon", csCfg); // Antidote +25 HP

            PlayerProgressionModifiers mods = SkillTreeSystem.ComputeModifiers(profile, csCfg);
            Assert.That(mods.MaxHpBonus, Is.EqualTo(39));

            // 1. Riot Armor Penetration (both ZombieArmorMitigationRules and EnemyArmorRules)
            ArmorMitigationResult pistolBase = ZombieArmorMitigationRules.EvaluateZombieHit(
                EnemyArchetype.Riot, enemiesCfg.Riot, 100, CombatHitZone.Body, "gun_pistol_9mm", false, 0f);
            ArmorMitigationResult pistolAp = EnemyArmorRules.EvaluateZombieHit(
                EnemyArchetype.Riot, enemiesCfg.Riot, 100, CombatHitZone.Body, "gun_pistol_9mm", false, 0.35f);
            Assert.That(pistolBase.WasMitigatedByArmor, Is.True);
            Assert.That(pistolAp.FinalDamage, Is.GreaterThan(pistolBase.FinalDamage));

            ArmorMitigationResult sniperBase = ZombieArmorMitigationRules.EvaluateZombieHit(
                EnemyArchetype.Riot, enemiesCfg.Riot, 100, CombatHitZone.Body, "gun_sniper_308", false, 0f);
            ArmorMitigationResult sniperAp = ZombieArmorMitigationRules.EvaluateZombieHit(
                EnemyArchetype.Riot, enemiesCfg.Riot, 100, CombatHitZone.Body, "gun_sniper_308", false, 0.15f);
            Assert.That(sniperAp.FinalDamage, Is.EqualTo(100));
            Assert.That(sniperAp.FinalDamage, Is.GreaterThan(sniperBase.FinalDamage));

            // Headshot multiplier helper
            Assert.That(CombatImpactRules.ComputeEffectiveHeadshotMultiplier(1.75f, 1.30f), Is.EqualTo(2.275f).Within(0.001f));

            // 2. CombatState MaxHp 139 preserved across ApplySurvivalModifiers & ApplyReplicatedParticipantSnapshot
            var baseCombat = new PlayerCombatState(combatCfg);
            var combat = new PlayerCombatState(combatCfg);
            combat.ApplyProgressionModifiers(mods);
            Assert.That(combat.MaxHp, Is.EqualTo(139));
            Assert.That(combat.EffectiveMaxHp, Is.EqualTo(139));
            Assert.That(combat.CurrentHp, Is.EqualTo(139));

            combat.ApplySurvivalModifiers(139, 100f, 100f, 1.0f);
            Assert.That(combat.EffectiveMaxHp, Is.EqualTo(139));
            combat.ApplyReplicatedParticipantSnapshot(130, 139, 100f, 100f, 10, 20, ActiveWeaponSlot.Melee);
            Assert.That(combat.EffectiveMaxHp, Is.EqualTo(139));
            Assert.That(combat.CurrentHp, Is.EqualTo(130));

            // Melee-Kill Arm-Stamina-Refund (+20)
            AttackAttemptResult swing = combat.TryAttack(SimVector3.Zero, new NoiseEventBus());
            Assert.That(swing.Succeeded, Is.True);
            float staminaAfterSwing = combat.CurrentCombatStamina;
            combat.NotifyMeleeKill();
            Assert.That(combat.CurrentCombatStamina, Is.EqualTo(Math.Min(100f, staminaAfterSwing + 20f)).Within(0.01f));

            // MoveSlow resistance & Bruiser stamina drain resistance
            baseCombat.ApplyMoveSlow(2.0f, 0.50f);
            combat.ApplyMoveSlow(2.0f, 0.50f);
            Assert.That(combat.MoveSlowRemainingSeconds, Is.LessThan(baseCombat.MoveSlowRemainingSeconds));
            Assert.That(combat.ActiveMoveSlowMultiplier, Is.GreaterThan(baseCombat.ActiveMoveSlowMultiplier));

            baseCombat.ResetForRaid(true, true, 12);
            combat.ResetForRaid(true, true, 12);
            combat.ApplyProgressionModifiers(mods);
            baseCombat.DrainCombatStamina(40f);
            combat.DrainCombatStamina(40f);
            Assert.That(combat.CurrentCombatStamina, Is.GreaterThan(baseCombat.CurrentCombatStamina));

            // Crouch noise radius multiplier
            var baseNoiseBus = new NoiseEventBus();
            var crouchNoiseBus = new NoiseEventBus();
            baseCombat.Tick(0.60, true, false, SimVector3.Zero, baseNoiseBus, isCrouching: true);
            combat.Tick(0.60, true, false, SimVector3.Zero, crouchNoiseBus, isCrouching: true);
            Assert.That(baseNoiseBus.TryGetLatest(out NoiseEvent baseFoot), Is.True);
            Assert.That(crouchNoiseBus.TryGetLatest(out NoiseEvent crouchFoot), Is.True);
            Assert.That(crouchFoot.RadiusMeters, Is.LessThan(baseFoot.RadiusMeters));

            // 3. Survival: Carry weight, Cap penalty, Bleed DPS, Medkit bleed cure at full HP, Antidote +25 HP, Consumable restore
            var baseSurvival = new PlayerSurvivalState(survivalCfg);
            var survival = new PlayerSurvivalState(survivalCfg);
            survival.ApplyProgressionModifiers(mods);
            Assert.That(survival.EffectiveComfortableWeightKg, Is.GreaterThan(baseSurvival.EffectiveComfortableWeightKg));
            Assert.That(survival.EffectiveHeavyWeightKg, Is.GreaterThan(baseSurvival.EffectiveHeavyWeightKg));
            Assert.That(survival.EffectiveOverweightMaxKg, Is.GreaterThan(baseSurvival.EffectiveOverweightMaxKg));

            baseSurvival.SetVitalsForTesting(hunger: 10f, thirst: 10f, bleedStacks: 1);
            survival.SetVitalsForTesting(hunger: 10f, thirst: 10f, bleedStacks: 1);
            baseSurvival.RecalculateDerivedStats(combatCfg, InfectionStage.InfectedWarning, 16f);
            survival.RecalculateDerivedStats(combatCfg, InfectionStage.InfectedWarning, 16f);
            Assert.That(survival.WeightLevel, Is.EqualTo(EncumbranceLevel.Light));
            Assert.That(survival.EffectiveMaxHp, Is.GreaterThan(baseSurvival.EffectiveMaxHp + mods.MaxHpBonus));

            var session = new HubRaidSession(itemsCfg, csCfg, weapons);
            session.Profile.RestoreFromSave(new ProfileSaveRecord
            {
                ProfileId = "hook_test",
                DisplayName = "HookTest",
                Credits = 1000,
                Xp = csCfg.LevelCurve.GetTotalXpForLevel(50),
                Stash = new List<ItemStack>
                {
                    new ItemStack("loot_med_kit", 1),
                    new ItemStack("med_antidote", 1),
                    new ItemStack("loot_canned_food", 1)
                },
                SkillRanks = profile.ExportSkillRanks()
            });
            Assert.That(session.TryStartRaid(new LoadoutSelection(false, false, 0, true, 0, 1, 1, 0)), Is.True);

            var infection = new InfectionState(infectionCfg);
            infection.ApplyProgressionModifiers(mods);

            // Medkit usable at full HP when bleeding -> stops bleeding!
            survival.SetVitalsForTesting(100f, 100f, bleedStacks: 1);
            survival.RecalculateDerivedStats(combatCfg, InfectionStage.Clean, 5f);
            combat.ApplySurvivalModifiers(survival.EffectiveMaxHp, 100f, 100f, 1.0f);
            combat.Heal(200);
            Assert.That(combat.CurrentHp, Is.EqualTo(combat.EffectiveMaxHp));
            ItemUseResult medkitBleed = survival.TryUseItem(session, combat, infection, "loot_med_kit", completeImmediately: true);
            Assert.That(medkitBleed.Succeeded, Is.True);
            Assert.That(survival.IsBleeding, Is.False);

            // Antidote cures infection AND heals 25 * HealAmountMultiplier HP!
            infection.ForceInfect();
            combat.ApplyDamage(60);
            int hpBeforeAntidote = combat.CurrentHp;
            ItemUseResult antiRes = survival.TryUseItem(session, combat, infection, "med_antidote", completeImmediately: true);
            Assert.That(antiRes.Succeeded, Is.True);
            Assert.That(infection.IsInfected, Is.False);
            int expectedAntidoteHeal = Math.Max(1, (int)Math.Round(mods.AntidoteHealHp * mods.HealAmountMultiplier, MidpointRounding.AwayFromZero));
            Assert.That(combat.CurrentHp - hpBeforeAntidote, Is.EqualTo(expectedAntidoteHeal));

            // Consumable restore multiplier on food
            survival.SetVitalsForTesting(20f, 20f, bleedStacks: 0);
            ItemUseResult foodRes = survival.TryUseItem(session, combat, infection, "loot_canned_food", completeImmediately: true);
            Assert.That(foodRes.Succeeded, Is.True);
            Assert.That(survival.Hunger, Is.EqualTo(20f + (42f * mods.ConsumableRestoreMultiplier)).Within(0.05f));

            // Bleed DPS multiplier check
            var baseBleedCombat = new PlayerCombatState(combatCfg);
            var modBleedCombat = new PlayerCombatState(combatCfg);
            modBleedCombat.ApplyProgressionModifiers(mods);
            baseSurvival.SetVitalsForTesting(100f, 100f, bleedStacks: 1);
            survival.SetVitalsForTesting(100f, 100f, bleedStacks: 1);
            baseSurvival.Tick(10.0, null, baseBleedCombat, new InfectionState(infectionCfg));
            survival.Tick(10.0, null, modBleedCombat, infection);
            Assert.That(139 - modBleedCombat.CurrentHp, Is.LessThan(100 - baseBleedCombat.CurrentHp));

            // 4. Flashlight drain/range & night enemy sight multiplier
            var baseAtmo = new AtmosphereAndFlashlightState(atmoCfg);
            var modAtmo = new AtmosphereAndFlashlightState(atmoCfg);
            baseAtmo.ResetForRaid(RaidTimeOfDayPreset.QuarantineNight);
            modAtmo.ResetForRaid(RaidTimeOfDayPreset.QuarantineNight);
            modAtmo.ApplyProgressionModifiers(mods);
            Assert.That(modAtmo.FlashlightRangeMultiplier, Is.GreaterThan(1.1f));
            Assert.That(modAtmo.EnemySightRangeMultiplier, Is.LessThan(baseAtmo.EnemySightRangeMultiplier));
            baseAtmo.Tick(20.0);
            modAtmo.Tick(20.0);
            Assert.That(modAtmo.BatteryPercent, Is.GreaterThan(baseAtmo.BatteryPercent));

            // 5. Infection chance reduction (deterministic comparison across 100 bites)
            int baseInfectedHits = 0;
            int modInfectedHits = 0;
            for (int seed = 1; seed <= 100; seed++)
            {
                var bi = new InfectionState(infectionCfg, seedOverride: seed);
                var mi = new InfectionState(infectionCfg, seedOverride: seed);
                mi.ApplyProgressionModifiers(mods);
                if (bi.ApplyBiteDeterministic(0.35f)) baseInfectedHits++;
                if (mi.ApplyBiteDeterministic(0.35f)) modInfectedHits++;
            }
            Assert.That(modInfectedHits, Is.LessThan(baseInfectedHits));

            // 6. Trader Buy Discount
            TraderDefinition medic = tradersCfg.FindById("trader_medic");
            TraderOfferDefinition bandageOffer = medic.FindOffer("medic_bandage");
            int basePrice = TraderService.ComputeBuyOfferPriceCredits(bandageOffer);
            int discountedPrice = TraderService.ComputeBuyOfferPriceCredits(bandageOffer, mods);
            Assert.That(discountedPrice, Is.LessThan(basePrice));
            var buyer = new PlayerProfileState(itemsCfg);
            buyer.TrySpendCredits(buyer.Credits - discountedPrice);
            Assert.That(TraderService.CanBuyOffer(buyer, "trader_medic", "medic_bandage", tradersCfg, itemsCfg, out _, out _, null), Is.False);
            Assert.That(TraderService.CanBuyOffer(buyer, "trader_medic", "medic_bandage", tradersCfg, itemsCfg, out _, out _, mods), Is.True);
            TradeTransactionResult buyOk = TraderService.TryBuyOffer(buyer, "trader_medic", "medic_bandage", tradersCfg, itemsCfg, mods);
            Assert.That(buyOk.Succeeded, Is.True);
            Assert.That(buyOk.CreditsDelta, Is.EqualTo(-discountedPrice));

            // 7. Extraction Credits Bonus & Sector XP Multiplier
            int creditsBeforeExtract = session.Profile.Credits;
            int xpBeforeExtract = session.Profile.Xp;
            Assert.That(session.CompleteExtraction(false, 120.0, kills: 5, zombieKills: 3, raiderKills: 2, headshotKills: 2, sectorXpMultiplier: 1.85f), Is.True);
            Assert.That(session.Profile.Credits - creditsBeforeExtract, Is.EqualTo(mods.ApplyExtractionCreditsBonus(itemsCfg.ExtractBaseCredits)));
            Assert.That(session.Profile.Credits - creditsBeforeExtract, Is.GreaterThan(itemsCfg.ExtractBaseCredits));
            int rawExpected = itemsCfg.ExtractBaseXp + (3 * itemsCfg.XpPerKill) + (2 * itemsCfg.XpPerRaiderKill) + (2 * itemsCfg.XpPerHeadshotBonus);
            int expectedXp = (int)Math.Round(rawExpected * 1.85f * mods.RaidXpRewardMultiplier, MidpointRounding.AwayFromZero);
            Assert.That(session.Profile.Xp - xpBeforeExtract, Is.EqualTo(expectedXp));

            // 8. Co-op remote participant hooks
            var coop = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), survivalCfg, infectionCfg, itemsCfg);
            var remoteLoadout = new ActiveRaidLoadout("melee_crowbar", "gun_pistol_9mm", 2, itemsCfg);
            remoteLoadout.TryAddInitialBackpackItem("loot_med_kit", 1);
            remoteLoadout.TryAddInitialSecureItem("med_antidote", 1);
            CoopRaidParticipantState p = coop.RegisterParticipant(2, "Mate", remoteLoadout, weaponCatalog: weapons);
            p.ApplyProgressionModifiers(mods);
            Assert.That(p.MaxHealth, Is.EqualTo(139f).Within(0.01f));
            Assert.That(p.Health, Is.EqualTo(139f).Within(0.01f));
            coop.TickRemoteSurvivalAndInfection(hostClientId: 1, deltaSeconds: 1.0, weaponCatalog: weapons);
            Assert.That(p.MaxHealth, Is.EqualTo(139f).Within(0.01f), "MaxHP bonus must not be clamped down to 100 in Co-op.");
            Assert.That(coop.ConsumeArmStamina(2, 30f), Is.True);
            coop.NotifyMeleeKill(2);
            Assert.That(p.ArmStamina, Is.EqualTo(90f).Within(0.01f));

            CoopDamageResult dmgMit = coop.ApplyDamage(2, 50f, causesBleed: true, causesInfection: true, bleedRoll01: 0.0, infectionRoll01: 0.0, applyArmorMitigation: true);
            Assert.That(dmgMit.Applied, Is.True);
            Assert.That(p.Survival.IsBleeding, Is.True);
            Assert.That(p.Infection.IsInfected, Is.True);
            Assert.That(coop.TryUseConsumableItem(2, "loot_med_kit", out _), Is.True);
            Assert.That(p.Survival.IsBleeding, Is.False);
            coop.ApplyDamage(2, 40f, causesBleed: false, causesInfection: false, applyArmorMitigation: false);
            float hpPreAnti = p.Health;
            Assert.That(hpPreAnti, Is.LessThan(p.MaxHealth));
            Assert.That(coop.TryUseConsumableItem(2, "med_antidote", out _), Is.True);
            Assert.That(p.Infection.IsInfected, Is.False);
            Assert.That(p.Health, Is.GreaterThan(hpPreAnti));
        }

        [Test]
        public void SaveMigration_SchemaV5ToV6_PreservesProgressClearsV1SkillsAndRoundTripsDeterministically()
        {
            const string v5Json = @"{
  ""schemaVersion"": 5,
  ""profileId"": ""veteran_v5"",
  ""displayName"": ""VETERAN"",
  ""createdUtc"": ""2026-12-01T10:00:00Z"",
  ""lastPlayedUtc"": ""2026-12-20T18:00:00Z"",
  ""credits"": 3450,
  ""xp"": 8250,
  ""raidsCompleted"": 14,
  ""raidsExtracted"": 11,
  ""raidsDied"": 3,
  ""isInfectedInHub"": false,
  ""secureContainerCapacity"": 2,
  ""backpackGridWidth"": 6,
  ""backpackGridHeight"": 5,
  ""secureGridWidth"": 2,
  ""secureGridHeight"": 2,
  ""stashGridWidth"": 10,
  ""stashGridHeight"": 12,
  ""stash"": [
    {""itemId"": ""gun_carbine_556"", ""quantity"": 1},
    {""itemId"": ""loot_electronics"", ""quantity"": 4},
    {""itemId"": ""melee_fire_axe"", ""quantity"": 1}
  ],
  ""stashGridPlacements"": [
    {""itemId"": ""gun_carbine_556"", ""quantity"": 1, ""x"": 0, ""y"": 0, ""rotated"": false, ""attachments"": 3},
    {""itemId"": ""loot_electronics"", ""quantity"": 4, ""x"": 4, ""y"": 0, ""rotated"": false},
    {""itemId"": ""melee_fire_axe"", ""quantity"": 1, ""x"": 7, ""y"": 0, ""rotated"": false}
  ],
  ""loadoutBackpackPlacements"": [],
  ""loadoutSecurePlacements"": [],
  ""lastLoadout"": {
    ""takeMelee"": true,
    ""takeFirearm"": true,
    ""ammoCount"": 30,
    ""putAntidoteInSecureContainer"": true,
    ""bandageCount"": 2,
    ""medkitCount"": 1,
    ""foodCount"": 1,
    ""waterCount"": 1,
    ""meleeWeaponId"": ""melee_fire_axe"",
    ""firearmWeaponId"": ""gun_carbine_556"",
    ""ammoItemId"": ""ammo_556"",
    ""firearmAttachments"": 3
  },
  ""selectedSectorId"": ""sector_02_altstadt"",
  ""preferredTimeOfDay"": ""QuarantineNight"",
  ""vehicleUnlocked"": true,
  ""bunkerWorkbenchLevel"": 3,
  ""bunkerMedbayLevel"": 2,
  ""bunkerGarageLevel"": 2,
  ""crewCount"": 3,
  ""traderReputation"": [
    {""traderId"": ""trader_quartermaster"", ""tradeVolumeCredits"": 1250}
  ],
  ""recruitedCrewRoles"": [""crew_medic"", ""crew_weapons""],
  ""isCrewUndersupplied"": false,
  ""skillRanks"": [
    {""skillId"": ""skill_pistol_control"", ""rank"": 3},
    {""skillId"": ""skill_silent_step"", ""rank"": 2}
  ]
}";

            Assert.That(ProfileSaveSerializer.TryDeserializeProfile(v5Json, out ProfileSaveRecord migrated, out string err), Is.True, err);

            // 100% of non-skill progress preserved
            Assert.That(migrated.Xp, Is.EqualTo(8250));
            Assert.That(migrated.Credits, Is.EqualTo(3450));
            Assert.That(migrated.RaidsCompleted, Is.EqualTo(14));
            Assert.That(migrated.RaidsExtracted, Is.EqualTo(11));
            Assert.That(migrated.RaidsDied, Is.EqualTo(3));
            Assert.That(migrated.Stash.Count, Is.EqualTo(3));
            Assert.That(migrated.StashGridPlacements.Count, Is.EqualTo(3));
            Assert.That(migrated.StashGridPlacements[0].Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));
            Assert.That(migrated.VehicleUnlocked, Is.True);
            Assert.That(migrated.BunkerWorkbenchLevel, Is.EqualTo(3));
            Assert.That(migrated.BunkerMedbayLevel, Is.EqualTo(2));
            Assert.That(migrated.BunkerGarageLevel, Is.EqualTo(2));
            Assert.That(migrated.RecruitedCrewRoles, Is.EqualTo(new List<string> { "crew_medic", "crew_weapons" }));
            Assert.That(migrated.TraderReputation.Count, Is.EqualTo(1));
            Assert.That(migrated.TraderReputation[0].TradeVolumeCredits, Is.EqualTo(1250));

            // v1 skills reset & notice raised
            Assert.That(migrated.SkillRanks.Count, Is.EqualTo(0));
            Assert.That(migrated.SkillTreeVersion, Is.EqualTo(ProfileSaveRecord.CurrentSkillTreeVersion));
            Assert.That(migrated.PendingSkillTreeMigrationNotice, Is.True);

            // Hydrate, dismiss notice, invest v2 skill, re-serialize to v6 byte-deterministically
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            CrewAndSkillsConfig csCfg = LoadCrewConfigFromJson();
            var catalog = new ProfileCatalogState();
            catalog.UpsertProfile(migrated);
            HubRaidSession session = catalog.ApplyProfileToSession(migrated, itemsCfg);
            session.ConfigureCrewAndSkills(csCfg);

            Assert.That(session.Profile.HasPendingSkillTreeMigrationNotice, Is.True);
            Assert.That(session.Profile.GetTotalSpentSkillPoints(csCfg), Is.EqualTo(0));
            Assert.That(SkillTreeSystem.ComputeSkillPoints(session.Profile, csCfg).AvailablePoints,
                Is.EqualTo(csCfg.LevelCurve.ComputeTotalEarnedSkillPoints(8250)));

            session.Profile.DismissSkillTreeMigrationNotice();
            Assert.That(session.Profile.HasPendingSkillTreeMigrationNotice, Is.False);
            Assert.That(SkillTreeSystem.TryAllocateSkill(session.Profile, "skill_firearms_handling", csCfg).Succeeded, Is.True);

            Assert.That(catalog.UpdateProfileFromSession(
                migrated.ProfileId,
                session,
                migrated.LastLoadout,
                migrated.SelectedSectorId,
                migrated.PreferredTimeOfDay,
                new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc)), Is.True);

            string v6A = ProfileSaveSerializer.SerializeProfile(catalog.FindById("veteran_v5"));
            string v6B = ProfileSaveSerializer.SerializeProfile(catalog.FindById("veteran_v5"));
            Assert.That(v6A, Is.EqualTo(v6B));
            Assert.That(v6A, Does.Contain("\"schemaVersion\": 8"));
            Assert.That(v6A, Does.Contain("\"skillTreeVersion\": 2"));
            Assert.That(v6A, Does.Contain("\"pendingSkillTreeMigrationNotice\": false"));

            ProfileSaveRecord reloaded = ProfileSaveSerializer.DeserializeProfile(v6A);
            Assert.That(reloaded.SchemaVersion, Is.EqualTo(8));
            Assert.That(reloaded.SkillTreeVersion, Is.EqualTo(2));
            Assert.That(reloaded.PendingSkillTreeMigrationNotice, Is.False);
            Assert.That(reloaded.SkillRanks.Count, Is.EqualTo(1));
            Assert.That(reloaded.SkillRanks[0].SkillId, Is.EqualTo("skill_firearms_handling"));

            // v5 save WITHOUT legacy skills migrates silently without notice
            string v5Empty = v5Json.Replace("{\"skillId\": \"skill_pistol_control\", \"rank\": 3},\n    {\"skillId\": \"skill_silent_step\", \"rank\": 2}", "");
            Assert.That(ProfileSaveSerializer.TryDeserializeProfile(v5Empty, out ProfileSaveRecord silent, out string silentErr), Is.True, silentErr);
            Assert.That(silent.PendingSkillTreeMigrationNotice, Is.False);
            Assert.That(silent.SkillTreeVersion, Is.EqualTo(2));
        }

        [Test]
        public void ProgressionSimulation_50Raids_EarlyMidLate_ShowsHealthyPacingAndMeaningfulBuildChoice()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            CrewAndSkillsConfig csCfg = LoadCrewConfigFromJson();
            SectorCatalogConfig sectors = SectorCatalogConfig.Default();
            var session = new HubRaidSession(itemsCfg, csCfg);

            float mulS1 = sectors.FindById("sector_01_lindenstrasse").XpMultiplier;
            float mulS2 = sectors.FindById("sector_02_altstadt").XpMultiplier;
            float mulS5 = sectors.FindById("sector_05_bahnhof").XpMultiplier;
            float mulS6 = sectors.FindById("sector_06_chemiepark").XpMultiplier;

            int maxLevelJumpInSingleS1Raid = 0;

            for (int raid = 1; raid <= 50; raid++)
            {
                Assert.That(session.TryStartRaid(new LoadoutSelection(false, false, 0, false)), Is.True);

                bool isDeath;
                int loot;
                int zombies;
                int raiders;
                int headshots;
                float sectorMul;

                if (raid <= 10)
                {
                    // Early: Sektor 01 Lindenstraße
                    sectorMul = mulS1;
                    isDeath = raid == 7;
                    loot = 6 + (raid % 5);
                    zombies = 4 + (raid % 5);
                    raiders = raid % 3 == 0 ? 1 : 0;
                    headshots = 2 + (raid % 3);
                }
                else if (raid <= 25)
                {
                    // Mid: Sektor 02 Altstadt
                    sectorMul = mulS2;
                    isDeath = raid == 16 || raid == 22;
                    loot = 10 + (raid % 5);
                    zombies = 8 + (raid % 5);
                    raiders = 1 + (raid % 2);
                    headshots = 4 + (raid % 3);
                }
                else
                {
                    // Late: Sektor 05 / 06
                    sectorMul = raid % 2 == 0 ? mulS6 : mulS5;
                    isDeath = raid == 31 || raid == 39 || raid == 46;
                    loot = 14 + (raid % 5);
                    zombies = 12 + (raid % 7);
                    raiders = 2 + (raid % 3);
                    headshots = 6 + (raid % 5);
                }

                if (!isDeath)
                {
                    Assert.That(session.TryAddRaidLoot("loot_scrap_metal", loot, false), Is.True);
                    Assert.That(session.CompleteExtraction(
                        isInfected: false,
                        raidDurationSeconds: 600.0,
                        kills: zombies + raiders,
                        zombieKills: zombies,
                        raiderKills: raiders,
                        headshotKills: headshots,
                        sectorXpMultiplier: sectorMul), Is.True);
                }
                else
                {
                    Assert.That(session.CompleteDeath(
                        RaidOutcome.Died,
                        raidDurationSeconds: 420.0,
                        kills: zombies / 2,
                        zombieKills: zombies / 2,
                        raiderKills: 0,
                        headshotKills: headshots / 2,
                        sectorXpMultiplier: sectorMul), Is.True);
                }

                if (raid <= 10)
                {
                    int jump = session.LastSummary.PlayerLevelAfter - session.LastSummary.PlayerLevelBefore;
                    if (jump > maxLevelJumpInSingleS1Raid)
                    {
                        maxLevelJumpInSingleS1Raid = jump;
                    }
                }

                Assert.That(session.ReturnToHub(), Is.True);
            }

            int totalXp = session.Profile.Xp;
            int v2Level = csCfg.ComputePlayerLevel(totalXp);
            int legacyLinearLevel = (totalXp / 500) + 1;
            int earnedSp = csCfg.ComputeTotalEarnedSkillPoints(totalXp);

            Assert.That(maxLevelJumpInSingleS1Raid, Is.LessThanOrEqualTo(1),
                "A single typical Sector 01 raid must never trigger multi-level-up spam.");
            Assert.That(v2Level, Is.LessThan(legacyLinearLevel),
                "Progressive curve over 50 raids must be meaningfully slower than legacy linear 500 XP/level.");
            Assert.That(v2Level, Is.InRange(12, 35),
                $"Expected realistic mid-to-late level after 50 raids (XP={totalXp}, Lv={v2Level}).");
            Assert.That(earnedSp, Is.LessThan(141),
                "50 raids must enforce real build choices instead of unlocking all 141 ranks.");
        }

        [Test]
        public void VerifierRegressionFixes_HungerSourceTag_GlobalFirearmBonusSummary_StartMagazineFill_AndCoopArmorDrain()
        {
            CrewAndSkillsConfig csCfg = LoadCrewConfigFromJson();
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig weapons = LoadWeaponCatalogFromJson();

            // 1. crew_cook + skill_metabolism => [CREW+SKILL] source tag on Hunger/Thirst entry
            var cookProfile = new PlayerProfileState(itemsCfg);
            cookProfile.AddCredits(1000);
            UnlockSkillsToLevel(cookProfile, csCfg, 15);
            Assert.That(CrewSystem.TryHireRole(cookProfile, "crew_cook", csCfg).Succeeded, Is.True);
            InvestRanks(cookProfile, "skill_silent_step", 2, csCfg);
            InvestRanks(cookProfile, "skill_stamina_economy", 1, csCfg);
            InvestRanks(cookProfile, "skill_metabolism", 2, csCfg);

            PlayerProgressionModifiers cookMods = SkillTreeSystem.ComputeModifiers(cookProfile, csCfg);
            List<ActiveBonusEntry> cookEntries = cookMods.BuildActiveBonusEntriesDe();
            ActiveBonusEntry hungerEntry = cookEntries.Find(e => e.TextDe.Contains("Hunger-/Durst-Abbau"));
            Assert.That(hungerEntry.SourceTag, Is.EqualTo("CREW+SKILL"));

            // 2. Global Tier-1 firearm skills show compact Kampf entries, NOT 6 duplicate Waffenklasse entries
            var handlingProfile = new PlayerProfileState(itemsCfg);
            UnlockSkillsToLevel(handlingProfile, csCfg, 15);
            InvestRanks(handlingProfile, "skill_firearms_handling", 2, csCfg);
            InvestRanks(handlingProfile, "skill_firearms_sightline", 2, csCfg);
            PlayerProgressionModifiers handlingMods = SkillTreeSystem.ComputeModifiers(handlingProfile, csCfg);
            List<ActiveBonusEntry> handlingEntries = handlingMods.BuildActiveBonusEntriesDe();
            Assert.That(handlingEntries.FindAll(e => e.CategoryDe == "Waffenklasse").Count, Is.EqualTo(0));
            Assert.That(handlingEntries.Exists(e => e.CategoryDe == "Kampf" && e.TextDe.Contains("Schusswaffen-Rückstoß")), Is.True);
            Assert.That(handlingEntries.Exists(e => e.CategoryDe == "Kampf" && e.TextDe.Contains("ADS-Streuung")), Is.True);
            Assert.That(handlingEntries.Exists(e => e.CategoryDe == "Kampf" && e.TextDe.Contains("ADS-Tempo")), Is.True);

            // Adding a real class-specific skill adds exactly 1 Waffenklasse entry (Schrotflinten)
            InvestRanks(handlingProfile, "skill_breacher_12g_basics", 1, csCfg);
            List<ActiveBonusEntry> shotgunEntries = SkillTreeSystem.ComputeModifiers(handlingProfile, csCfg).BuildActiveBonusEntriesDe();
            List<ActiveBonusEntry> classLines = shotgunEntries.FindAll(e => e.CategoryDe == "Waffenklasse");
            Assert.That(classLines.Count, Is.EqualTo(1));
            Assert.That(classLines[0].TextDe, Does.StartWith("Schrotflinten:"));

            // 3. ResetFromRaidLoadout(..., progressionModifiers) fills starting magazine directly to boosted capacity
            var magProfile = new PlayerProfileState(itemsCfg);
            UnlockSkillsToLevel(magProfile, csCfg, 30);
            InvestRanks(magProfile, "skill_firearms_handling", 4, csCfg);
            InvestRanks(magProfile, "skill_firearms_sightline", 2, csCfg);
            InvestRanks(magProfile, "skill_carbine_556_basics", 4, csCfg);
            InvestRanks(magProfile, "skill_carbine_556_auto", 4, csCfg);
            InvestToMax(magProfile, "skill_capstone_556_assault", csCfg);
            PlayerProgressionModifiers magMods = SkillTreeSystem.ComputeModifiers(magProfile, csCfg);
            WeaponStatsSnapshot baseCarbine = weapons.BuildWeaponStatsSnapshot("gun_carbine_556");
            WeaponStatsSnapshot boostedCarbine = weapons.BuildWeaponStatsSnapshot("gun_carbine_556", WeaponAttachmentFlags.None, magMods);
            Assert.That(boostedCarbine.MagazineCapacity, Is.GreaterThan(baseCarbine.MagazineCapacity));

            var raidLoadout = new ActiveRaidLoadout("melee_crowbar", "gun_carbine_556", 2, itemsCfg);
            raidLoadout.TryAddInitialBackpackItem("ammo_556", 45);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(raidLoadout, weaponCatalog: weapons, progressionModifiers: magMods);
            Assert.That(combat.ActiveFirearmMagazineCapacity, Is.EqualTo(boostedCarbine.MagazineCapacity));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(boostedCarbine.MagazineCapacity));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(45 - boostedCarbine.MagazineCapacity));

            // 4. Co-op ApplyDamage(..., applyArmorMitigation: true) + DrainArmStaminaWithResistance
            var tankProfile = new PlayerProfileState(itemsCfg);
            UnlockSkillsToLevel(tankProfile, csCfg, 30);
            InvestRanks(tankProfile, "skill_melee_basics", 3, csCfg);
            InvestRanks(tankProfile, "skill_strength_carry", 2, csCfg);
            InvestRanks(tankProfile, "skill_physique_vitality", 4, csCfg); // +24 HP + incoming dmg reduction
            InvestRanks(tankProfile, "skill_physique_arm_conditioning", 3, csCfg); // 12 pts total
            InvestToMax(tankProfile, "skill_capstone_unstoppable", csCfg); // +15 HP + 45% bruiser drain res
            PlayerProgressionModifiers tankMods = SkillTreeSystem.ComputeModifiers(tankProfile, csCfg);

            var coop = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), SurvivalConfig.Default(), InfectionConfig.Default(), itemsCfg);
            CoopRaidParticipantState baseP = coop.RegisterParticipant(1, "Base", weaponCatalog: weapons);
            CoopRaidParticipantState tankP = coop.RegisterParticipant(2, "Tank", weaponCatalog: weapons);
            tankP.ApplyProgressionModifiers(tankMods);

            CoopDamageResult baseDmg = coop.ApplyDamage(1, 50f, applyArmorMitigation: true);
            CoopDamageResult tankDmg = coop.ApplyDamage(2, 50f, applyArmorMitigation: true);
            Assert.That(tankDmg.DamageApplied, Is.LessThan(baseDmg.DamageApplied));

            coop.DrainArmStaminaWithResistance(1, 40f);
            coop.DrainArmStaminaWithResistance(2, 40f);
            Assert.That(tankP.ArmStamina, Is.GreaterThan(baseP.ArmStamina));
            Assert.That(tankP.ArmStamina, Is.EqualTo(100f - (40f * tankMods.BruiserStaminaDrainMultiplier)).Within(0.01f));
        }

        [Test]
        public void Issue228_FirearmsTierGating_CountsOnlyGrundlagenPlusOwnTrack_AndPreservesExistingSaves()
        {
            CrewAndSkillsConfig csCfg = LoadCrewConfigFromJson();
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            var profile = new PlayerProfileState(itemsCfg);
            UnlockSkillsToLevel(profile, csCfg, 50);

            // Exact Issue #228 scenario: 5 in Grundlagen (handling 4 + sightline 1) + 8 in 9mm = 13 total Firearms
            InvestRanks(profile, "skill_firearms_handling", 4, csCfg);
            InvestRanks(profile, "skill_firearms_sightline", 1, csCfg);
            InvestRanks(profile, "skill_cqb_9mm_basics", 4, csCfg);
            InvestRanks(profile, "skill_cqb_9mm_rapid", 3, csCfg);
            InvestToMax(profile, "skill_capstone_9mm_operator", csCfg);

            Assert.That(SkillTreeSystem.GetSpentPointsInDiscipline(profile, SkillDiscipline.Firearms, csCfg), Is.EqualTo(13));
            Assert.That(SkillTreeSystem.GetSpentPointsInFirearmsTrack(profile, "cqb_9mm", csCfg), Is.EqualTo(13));
            Assert.That(SkillTreeSystem.GetSpentPointsInFirearmsTrack(profile, "shotgun_12g", csCfg), Is.EqualTo(5));
            Assert.That(SkillTreeSystem.GetSpentPointsInFirearmsTrack(profile, "carbine_556", csCfg), Is.EqualTo(5));
            Assert.That(SkillTreeSystem.GetSpentPointsInFirearmsTrack(profile, "precision_762_308", csCfg), Is.EqualTo(5));

            // Tier II is open on all tracks (5 Grundlagen >= 3), Tier III (7) & IV (12) MUST be locked on 12G/5.56/DMR
            Assert.That(SkillTreeSystem.CanAllocateSkill(profile, "skill_breacher_12g_basics", csCfg, out _, out _), Is.True);
            Assert.That(SkillTreeSystem.CanAllocateSkill(profile, "skill_breacher_12g_choke", csCfg, out SkillActionFailureReason chokeFail, out string chokeMsg), Is.False);
            Assert.That(chokeFail, Is.EqualTo(SkillActionFailureReason.InsufficientBranchPoints));
            Assert.That(chokeMsg, Does.Contain("Grundlagen + 12G Breacher"));
            Assert.That(chokeMsg, Does.Contain("(aktuell 5)"));

            Assert.That(SkillTreeSystem.CanAllocateSkill(profile, "skill_capstone_12g_breacher", csCfg, out SkillActionFailureReason capFail, out string capMsg), Is.False);
            Assert.That(capFail, Is.EqualTo(SkillActionFailureReason.InsufficientBranchPoints));
            Assert.That(capMsg, Does.Contain("(aktuell 5)"));

            Assert.That(SkillTreeSystem.CanAllocateSkill(profile, "skill_carbine_556_auto", csCfg, out SkillActionFailureReason carbFail, out _), Is.False);
            Assert.That(carbFail, Is.EqualTo(SkillActionFailureReason.InsufficientBranchPoints));
            Assert.That(SkillTreeSystem.CanAllocateSkill(profile, "skill_marksman_ballistics", csCfg, out SkillActionFailureReason dmrFail, out _), Is.False);
            Assert.That(dmrFail, Is.EqualTo(SkillActionFailureReason.InsufficientBranchPoints));

            // Investing 2 points in 12G opens 12G Tier III (5 + 2 = 7), while 5.56 & DMR remain at 5
            InvestRanks(profile, "skill_breacher_12g_basics", 2, csCfg);
            Assert.That(SkillTreeSystem.GetSpentPointsInFirearmsTrack(profile, "shotgun_12g", csCfg), Is.EqualTo(7));
            Assert.That(SkillTreeSystem.GetSpentPointsInFirearmsTrack(profile, "carbine_556", csCfg), Is.EqualTo(5));
            Assert.That(SkillTreeSystem.GetSpentPointsInFirearmsTrack(profile, "precision_762_308", csCfg), Is.EqualTo(5));
            Assert.That(SkillTreeSystem.CanAllocateSkill(profile, "skill_breacher_12g_choke", csCfg, out _, out _), Is.True);
            Assert.That(SkillTreeSystem.CanAllocateSkill(profile, "skill_carbine_556_auto", csCfg, out _, out _), Is.False);

            // Investing 5 more points in 12G (2 basics + 3 choke => 5 + 7 = 12) opens 12G Capstone
            InvestRanks(profile, "skill_breacher_12g_basics", 2, csCfg);
            InvestRanks(profile, "skill_breacher_12g_choke", 3, csCfg);
            Assert.That(SkillTreeSystem.GetSpentPointsInFirearmsTrack(profile, "shotgun_12g", csCfg), Is.EqualTo(12));
            Assert.That(SkillTreeSystem.GetSpentPointsInDiscipline(profile, SkillDiscipline.Firearms, csCfg), Is.EqualTo(20));
            Assert.That(SkillTreeSystem.CanAllocateSkill(profile, "skill_capstone_12g_breacher", csCfg, out _, out _), Is.True);

            // Save compatibility: legacy profile with cross-track Tier III skill keeps its rank & modifiers active
            var legacyProfile = new PlayerProfileState(itemsCfg);
            UnlockSkillsToLevel(legacyProfile, csCfg, 30);
            legacyProfile.SetSkillRank("skill_firearms_handling", 4);
            legacyProfile.SetSkillRank("skill_firearms_sightline", 1);
            legacyProfile.SetSkillRank("skill_cqb_9mm_basics", 4);
            legacyProfile.SetSkillRank("skill_breacher_12g_choke", 1); // Previously learned before fix
            PlayerProgressionModifiers legacyMods = SkillTreeSystem.ComputeModifiers(legacyProfile, csCfg);
            Assert.That(legacyProfile.GetSkillRank("skill_breacher_12g_choke"), Is.EqualTo(1));
            Assert.That(legacyMods.GetWeaponModifiers(WeaponClass.Shotgun).ArmorPenetrationBonus, Is.EqualTo(0.05f).Within(0.001f));
            Assert.That(SkillTreeSystem.CanAllocateSkill(legacyProfile, "skill_breacher_12g_choke", csCfg, out SkillActionFailureReason legFail, out _), Is.False);
            Assert.That(legFail, Is.EqualTo(SkillActionFailureReason.InsufficientBranchPoints));

            // Non-Firearms disciplines keep discipline-wide gating (e.g., Melee physique relies on melee_base + physique)
            var meleeProfile = new PlayerProfileState(itemsCfg);
            UnlockSkillsToLevel(meleeProfile, csCfg, 30);
            InvestRanks(meleeProfile, "skill_melee_basics", 3, csCfg);
            Assert.That(SkillTreeSystem.CanAllocateSkill(meleeProfile, "skill_physique_vitality", csCfg, out _, out _), Is.True);
        }
    }
}
