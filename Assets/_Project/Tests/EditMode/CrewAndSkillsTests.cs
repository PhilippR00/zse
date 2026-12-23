using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class CrewAndSkillsTests
    {
        [Test]
        public void CrewSystem_HireDismissSlotLimit_AndCreditGuards_WorkDeterministically()
        {
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var csCfg = CrewAndSkillsConfig.Default();
            var session = new HubRaidSession(itemsCfg, csCfg);
            PlayerProfileState profile = session.Profile;

            // Verify all 5 start roles exist
            Assert.That(csCfg.Crew.Roles.Count, Is.EqualTo(5));
            Assert.That(csCfg.Crew.MaxActiveSlots, Is.EqualTo(4));
            Assert.That(csCfg.Crew.FindById("crew_medic"), Is.Not.Null);
            Assert.That(csCfg.Crew.FindById("crew_weapons"), Is.Not.Null);
            Assert.That(csCfg.Crew.FindById("crew_armor"), Is.Not.Null);
            Assert.That(csCfg.Crew.FindById("crew_cook"), Is.Not.Null);
            Assert.That(csCfg.Crew.FindById("crew_mechanic"), Is.Not.Null);
            Assert.That(CrewSystem.GetSupplyStatus(profile), Is.EqualTo(CrewSupplyStatus.NoCrew));

            // Insufficient credits guard
            profile.TrySpendCredits(profile.Credits - 100); // 100 CR left
            CrewActionResult poorHire = CrewSystem.TryHireRole(profile, "crew_medic", csCfg);
            Assert.That(poorHire.Succeeded, Is.False);
            Assert.That(poorHire.FailureReason, Is.EqualTo(CrewFailureReason.InsufficientCredits));
            Assert.That(profile.RecruitedCrewCount, Is.EqualTo(0));
            Assert.That(profile.Credits, Is.EqualTo(100));

            // Hire 4 roles up to slot cap (4/4)
            profile.AddCredits(2500);
            Assert.That(CrewSystem.TryHireRole(profile, "crew_medic", csCfg).Succeeded, Is.True);
            Assert.That(CrewSystem.GetSupplyStatus(profile), Is.EqualTo(CrewSupplyStatus.Supplied));

            // Duplicate hire guard
            CrewActionResult dup = CrewSystem.TryHireRole(profile, "crew_medic", csCfg);
            Assert.That(dup.Succeeded, Is.False);
            Assert.That(dup.FailureReason, Is.EqualTo(CrewFailureReason.AlreadyRecruited));

            Assert.That(CrewSystem.TryHireRole(profile, "crew_weapons", csCfg).Succeeded, Is.True);
            Assert.That(CrewSystem.TryHireRole(profile, "crew_armor", csCfg).Succeeded, Is.True);
            Assert.That(CrewSystem.TryHireRole(profile, "crew_cook", csCfg).Succeeded, Is.True);
            Assert.That(profile.RecruitedCrewCount, Is.EqualTo(4));

            // 5th role blocked by MaxActiveSlots == 4
            int creditsBeforeFull = profile.Credits;
            CrewActionResult fullRes = CrewSystem.TryHireRole(profile, "crew_mechanic", csCfg);
            Assert.That(fullRes.Succeeded, Is.False);
            Assert.That(fullRes.FailureReason, Is.EqualTo(CrewFailureReason.CrewFull));
            Assert.That(profile.Credits, Is.EqualTo(creditsBeforeFull));

            // Dismiss one specialist -> frees slot -> hire 5th role succeeds!
            CrewActionResult dismissRes = CrewSystem.TryDismissRole(profile, "crew_weapons", csCfg);
            Assert.That(dismissRes.Succeeded, Is.True);
            Assert.That(profile.RecruitedCrewCount, Is.EqualTo(3));
            Assert.That(profile.HasCrewRole("crew_weapons"), Is.False);

            CrewActionResult hireMechanic = CrewSystem.TryHireRole(profile, "crew_mechanic", csCfg);
            Assert.That(hireMechanic.Succeeded, Is.True);
            Assert.That(profile.HasCrewRole("crew_mechanic"), Is.True);
            Assert.That(profile.RecruitedCrewCount, Is.EqualTo(4));
        }

        [Test]
        public void CrewSystem_PostRaidRationConsumption_CookSavings_UndersuppliedPause_AndHubResupply()
        {
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var csCfg = CrewAndSkillsConfig.Default();
            var session = new HubRaidSession(itemsCfg, csCfg);
            PlayerProfileState profile = session.Profile;
            profile.AddCredits(2000);
            profile.AddXp(650); // Level 2 -> 2 SP

            // Learn 1 skill so we can verify permanent skill bonuses stay active even when crew is undersupplied
            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_melee_basics", csCfg).Succeeded, Is.True);

            // Hire Medic (1 food) + Armor (1 food) + Weapons (1 water) => 2 food, 1 water
            Assert.That(CrewSystem.TryHireRole(profile, "crew_medic", csCfg).Succeeded, Is.True);
            Assert.That(CrewSystem.TryHireRole(profile, "crew_armor", csCfg).Succeeded, Is.True);
            Assert.That(CrewSystem.TryHireRole(profile, "crew_weapons", csCfg).Succeeded, Is.True);

            CrewUpkeepRequirement beforeCook = CrewSystem.ComputeUpkeepRequirement(profile, csCfg);
            Assert.That(beforeCook.FoodCount, Is.EqualTo(2));
            Assert.That(beforeCook.WaterCount, Is.EqualTo(1));

            // Hire Cook (1 water, -1 food ration savings) => 1 food, 2 water!
            Assert.That(CrewSystem.TryHireRole(profile, "crew_cook", csCfg).Succeeded, Is.True);
            CrewUpkeepRequirement withCook = CrewSystem.ComputeUpkeepRequirement(profile, csCfg);
            Assert.That(withCook.RawFoodCount, Is.EqualTo(2));
            Assert.That(withCook.CookFoodSavings, Is.EqualTo(1));
            Assert.That(withCook.FoodCount, Is.EqualTo(1));
            Assert.That(withCook.WaterCount, Is.EqualTo(2));

            // Set exact stash supplies for 1 raid only: 1 food, 2 water (use loadout with 0 food/water taken into raid)
            profile.RemoveUpToFromStash("loot_canned_food", 99);
            profile.RemoveUpToFromStash("loot_water_bottle", 99);
            profile.AddToStash("loot_canned_food", 1);
            profile.AddToStash("loot_water_bottle", 2);

            var lightLoadout = new LoadoutSelection(true, false, 0, false, 0, 0, 0, 0);

            // Raid 1 (Extraction): consumes 1 food & 2 water from Stash + StashGrid -> stays SUPPLIED
            Assert.That(session.TryStartRaid(lightLoadout), Is.True);
            Assert.That(session.CompleteExtraction(isInfected: false, raidDurationSeconds: 90.0, kills: 1), Is.True);
            Assert.That(session.ReturnToHub(), Is.True);

            Assert.That(session.LastCrewUpkeep, Is.Not.Null);
            Assert.That(session.LastCrewUpkeep.Consumed, Is.True);
            Assert.That(session.LastCrewUpkeep.FoodConsumed, Is.EqualTo(1));
            Assert.That(session.LastCrewUpkeep.WaterConsumed, Is.EqualTo(2));
            Assert.That(profile.Stash.GetCount("loot_canned_food"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("loot_water_bottle"), Is.EqualTo(0));
            Assert.That(profile.StashGrid.GetCount("loot_canned_food"), Is.EqualTo(0));
            Assert.That(profile.StashGrid.GetCount("loot_water_bottle"), Is.EqualTo(0));
            Assert.That(CrewSystem.GetSupplyStatus(profile), Is.EqualTo(CrewSupplyStatus.Supplied));

            PlayerProgressionModifiers suppliedMods = SkillTreeSystem.ComputeModifiers(profile, csCfg);
            Assert.That(suppliedMods.CrewBonusesActive, Is.True);
            Assert.That(suppliedMods.HubTreatmentCostMultiplier, Is.LessThan(0.99f));
            Assert.That(suppliedMods.IncomingDamageMultiplier, Is.LessThan(0.99f));

            // Raid 2 (Death) with 0 food & 1 water in stash: insufficient -> atomic (1 water stays untouched!), crew stays alive, UNDERSUPPLIED!
            profile.AddToStash("loot_water_bottle", 1);
            Assert.That(session.TryStartRaid(lightLoadout), Is.True);
            Assert.That(session.CompleteDeath(RaidOutcome.Died, raidDurationSeconds: 40.0, kills: 0), Is.True);
            Assert.That(session.ReturnToHub(), Is.True);

            Assert.That(session.LastCrewUpkeep.Consumed, Is.False);
            Assert.That(session.LastCrewUpkeep.StatusAfter, Is.EqualTo(CrewSupplyStatus.Undersupplied));
            Assert.That(profile.RecruitedCrewCount, Is.EqualTo(4), "Undersupplied crew must NOT be deleted.");
            Assert.That(profile.IsCrewUndersupplied, Is.True);
            Assert.That(profile.Stash.GetCount("loot_water_bottle"), Is.EqualTo(1), "Atomic check must not burn partial rations.");

            // Crew bonuses paused, permanent Skill bonus STILL active!
            PlayerProgressionModifiers pausedMods = SkillTreeSystem.ComputeModifiers(profile, csCfg);
            Assert.That(pausedMods.CrewBonusesActive, Is.False);
            Assert.That(pausedMods.HubTreatmentCostMultiplier, Is.EqualTo(1.0f).Within(0.0001f));
            Assert.That(pausedMods.IncomingDamageMultiplier, Is.EqualTo(1.0f).Within(0.0001f));
            Assert.That(pausedMods.HungerThirstDrainMultiplier, Is.EqualTo(1.0f).Within(0.0001f));
            Assert.That(pausedMods.MeleeDamageMultiplier, Is.EqualTo(1.06f).Within(0.001f), "Skill bonus must stay active while crew is undersupplied.");

            // Resupply fails while missing food/water
            CrewActionResult resupplyFail = CrewSystem.TryResupplyCrew(profile, csCfg);
            Assert.That(resupplyFail.Succeeded, Is.False);
            Assert.That(resupplyFail.FailureReason, Is.EqualTo(CrewFailureReason.InsufficientRations));

            // Add missing rations -> Hub Resupply succeeds & re-enables all crew bonuses!
            profile.AddToStash("loot_canned_food", 1);
            profile.AddToStash("loot_water_bottle", 1); // now 1 food, 2 water
            CrewActionResult resupplyOk = CrewSystem.TryResupplyCrew(profile, csCfg);
            Assert.That(resupplyOk.Succeeded, Is.True);
            Assert.That(CrewSystem.GetSupplyStatus(profile), Is.EqualTo(CrewSupplyStatus.Supplied));
            Assert.That(profile.Stash.GetCount("loot_canned_food"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("loot_water_bottle"), Is.EqualTo(0));

            PlayerProgressionModifiers restoredMods = SkillTreeSystem.ComputeModifiers(profile, csCfg);
            Assert.That(restoredMods.CrewBonusesActive, Is.True);
            Assert.That(restoredMods.HubTreatmentCostMultiplier, Is.EqualTo(0.80f).Within(0.001f));
        }

        [Test]
        public void SkillTreeSystem_DeterministicXpSkillPoints_AllocationMaxRank_AndRespec()
        {
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var csCfg = CrewAndSkillsConfig.Default();
            var profile = new PlayerProfileState(itemsCfg);

            // 4 disciplines, 44 skills total (141 ranks)
            Assert.That(csCfg.Skills.Count, Is.EqualTo(44));
            Assert.That(csCfg.GetSkillsByDiscipline(SkillDiscipline.Firearms).Count, Is.EqualTo(14));
            Assert.That(csCfg.GetSkillsByDiscipline(SkillDiscipline.MeleeAndStrength).Count, Is.EqualTo(10));
            Assert.That(csCfg.GetSkillsByDiscipline(SkillDiscipline.StealthAndSurvival).Count, Is.EqualTo(10));
            Assert.That(csCfg.GetSkillsByDiscipline(SkillDiscipline.ScavengingAndLogistics).Count, Is.EqualTo(10));

            // 0 XP -> Level 1 -> 1 starting SP
            SkillPointSummary lvl1 = SkillTreeSystem.ComputeSkillPoints(profile, csCfg);
            Assert.That(lvl1.PlayerLevel, Is.EqualTo(1));
            Assert.That(lvl1.TotalEarnedPoints, Is.EqualTo(1));
            Assert.That(lvl1.AvailablePoints, Is.EqualTo(1));

            // Spend 1 SP -> 0 left -> next fails
            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_silent_step", csCfg).Succeeded, Is.True);
            Assert.That(profile.GetSkillRank("skill_silent_step"), Is.EqualTo(1));
            SkillActionResult noPoints = SkillTreeSystem.TryAllocateSkill(profile, "skill_silent_step", csCfg);
            Assert.That(noPoints.Succeeded, Is.False);
            Assert.That(noPoints.FailureReason, Is.EqualTo(SkillActionFailureReason.NoSkillPointsAvailable));

            // Level 4 needs 650 + 900 + 1200 = 2750 XP -> 4 total SP (3 available)
            profile.AddXp(csCfg.LevelCurve.GetTotalXpForLevel(4));
            Assert.That(SkillTreeSystem.ComputeSkillPoints(profile, csCfg).AvailablePoints, Is.EqualTo(3));

            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_silent_step", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_silent_step", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_silent_step", csCfg).Succeeded, Is.True);
            Assert.That(profile.GetSkillRank("skill_silent_step"), Is.EqualTo(4));

            // Max rank guard
            SkillActionResult maxRank = SkillTreeSystem.TryAllocateSkill(profile, "skill_silent_step", csCfg);
            Assert.That(maxRank.Succeeded, Is.False);
            Assert.That(maxRank.FailureReason, Is.EqualTo(SkillActionFailureReason.AlreadyMaxRank));

            // Respec deducts dynamic cost (100 + 4 * 25 = 200 CR) and restores all 4 SP
            int expectedRespecCost = csCfg.ComputeRespecCostCredits(4);
            Assert.That(expectedRespecCost, Is.EqualTo(200));
            int creditsBeforeRespec = profile.Credits;
            SkillActionResult respec = SkillTreeSystem.TryRespecSkills(profile, csCfg);
            Assert.That(respec.Succeeded, Is.True);
            Assert.That(profile.Credits, Is.EqualTo(creditsBeforeRespec - expectedRespecCost));
            Assert.That(profile.GetSkillRank("skill_silent_step"), Is.EqualTo(0));
            Assert.That(SkillTreeSystem.ComputeSkillPoints(profile, csCfg).AvailablePoints, Is.EqualTo(4));

            // Respec again with 0 allocated skills fails cleanly
            SkillActionResult respecEmpty = SkillTreeSystem.TryRespecSkills(profile, csCfg);
            Assert.That(respecEmpty.Succeeded, Is.False);
            Assert.That(respecEmpty.FailureReason, Is.EqualTo(SkillActionFailureReason.NoAllocatedSkills));
        }

        [Test]
        public void PlayerProgressionModifiers_ApplyDeterministicallyToHubEconomyAndInRaidSimulation()
        {
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var csCfg = CrewAndSkillsConfig.Default();
            var tradersCfg = TraderCatalogConfig.Default();
            var bunkerCfg = BunkerAndCraftingConfig.Default();
            var combatCfg = CombatAndNoiseConfig.Default();
            var survivalCfg = SurvivalConfig.Default();
            var infectionCfg = InfectionConfig.Default();

            var baseProfile = new PlayerProfileState(itemsCfg);
            var boostedSession = new HubRaidSession(itemsCfg, csCfg);
            PlayerProfileState boostedProfile = boostedSession.Profile;
            boostedProfile.AddCredits(5000);
            boostedProfile.AddXp(csCfg.LevelCurve.GetTotalXpForLevel(20)); // Level 20 -> plenty of SP

            // 1. Hub Economy Modifiers (Medic treatment discount, Mechanic + Barter/Engineer sell bonus & bunker discount)
            Assert.That(CrewSystem.TryHireRole(boostedProfile, "crew_medic", csCfg).Succeeded, Is.True);
            Assert.That(CrewSystem.TryHireRole(boostedProfile, "crew_mechanic", csCfg).Succeeded, Is.True);
            Assert.That(CrewSystem.TryHireRole(boostedProfile, "crew_armor", csCfg).Succeeded, Is.True);
            Assert.That(CrewSystem.TryHireRole(boostedProfile, "crew_cook", csCfg).Succeeded, Is.True);

            // Allocate v2 skills respecting Tier I -> II branch gating (3 pts per branch for Tier II)
            // Stealth & Survival
            Assert.That(SkillTreeSystem.TryAllocateSkill(boostedProfile, "skill_silent_step", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(boostedProfile, "skill_silent_step", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(boostedProfile, "skill_stamina_economy", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(boostedProfile, "skill_infection_resistance", csCfg).Succeeded, Is.True);
            // Firearms (Tier I -> II: 9mm CQB damage)
            Assert.That(SkillTreeSystem.TryAllocateSkill(boostedProfile, "skill_firearms_handling", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(boostedProfile, "skill_firearms_handling", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(boostedProfile, "skill_firearms_sightline", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(boostedProfile, "skill_cqb_9mm_basics", csCfg).Succeeded, Is.True);
            // Melee & Strength
            Assert.That(SkillTreeSystem.TryAllocateSkill(boostedProfile, "skill_melee_basics", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(boostedProfile, "skill_melee_basics", csCfg).Succeeded, Is.True);
            // Scavenging & Logistics (Tier I -> II: Barter & Bunker Engineer & Field Medic)
            Assert.That(SkillTreeSystem.TryAllocateSkill(boostedProfile, "skill_fast_scavenge", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(boostedProfile, "skill_fast_scavenge", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(boostedProfile, "skill_first_aid", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(boostedProfile, "skill_barter_mastery", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(boostedProfile, "skill_bunker_engineer", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(boostedProfile, "skill_field_medic", csCfg).Succeeded, Is.True);

            PlayerProgressionModifiers mods = SkillTreeSystem.ComputeModifiers(boostedProfile, csCfg);

            // Hub treatment cost: 200 CR * 0.75 (Medic -20% + Field Medic -5%) = 150 CR; Medbay 3: 90 * 0.75 = 68 CR
            Assert.That(bunkerCfg.GetHubTreatmentCostCredits(1, 200, mods), Is.EqualTo(150));
            Assert.That(bunkerCfg.GetHubTreatmentCostCredits(3, 200, mods), Is.EqualTo(68));

            // Trader sell price: Mechanic (+15% Loot) + Vehicle Mechanics (+6% general) = +21% on loot_electronics
            int baseSell = TraderService.ComputeSellTotalCredits(baseProfile, "trader_tech", "loot_electronics", 1, tradersCfg, itemsCfg);
            int boostedSell = TraderService.ComputeSellTotalCredits(boostedProfile, "trader_tech", "loot_electronics", 1, tradersCfg, itemsCfg, mods);
            Assert.That(boostedSell, Is.GreaterThan(baseSell));

            // Bunker / Vehicle credit discount: Mechanic (-10%) + Vehicle Mechanics (-6%) = -16%
            BunkerUpgradeEvaluation baseEval = BunkerProgressionService.EvaluateStationUpgrade(baseProfile, BunkerStationType.Workbench, bunkerCfg);
            BunkerUpgradeEvaluation boostedEval = BunkerProgressionService.EvaluateStationUpgrade(boostedProfile, BunkerStationType.Workbench, bunkerCfg, mods);
            Assert.That(boostedEval.EffectiveCreditsCost, Is.LessThan(baseEval.EffectiveCreditsCost));

            // 2. Combat & Noise Modifiers (Melee dmg, 9mm dmg, Reload speed, Arm stamina, Walk/Sprint noise, Sprint stamina, Armor mitigation)
            var baseCombat = new PlayerCombatState(combatCfg);
            var boostedCombat = new PlayerCombatState(combatCfg);
            boostedCombat.ApplyProgressionModifiers(mods);

            var baseBus = new NoiseEventBus();
            var boostedBus = new NoiseEventBus();

            // Sprint + footstep noise comparison
            baseCombat.Tick(0.60, isMoving: true, wantsSprint: true, SimVector3.Zero, baseBus);
            boostedCombat.Tick(0.60, isMoving: true, wantsSprint: true, SimVector3.Zero, boostedBus);
            Assert.That(boostedCombat.CurrentMoveStamina, Is.GreaterThan(baseCombat.CurrentMoveStamina), "Ausdauer-Ökonomie must reduce sprint stamina drain.");
            Assert.That(baseBus.TryGetLatest(out NoiseEvent baseFoot), Is.True);
            Assert.That(boostedBus.TryGetLatest(out NoiseEvent boostedFoot), Is.True);
            Assert.That(boostedFoot.RadiusMeters, Is.LessThan(baseFoot.RadiusMeters), "Lautloser Schritt must shrink movement noise radius.");

            // Melee damage & Arm stamina cost (Bogen-Präzision + Brechstangen-Wucht)
            AttackAttemptResult baseMelee = baseCombat.TryAttack(SimVector3.Zero, baseBus);
            AttackAttemptResult boostedMelee = boostedCombat.TryAttack(SimVector3.Zero, boostedBus);
            Assert.That(boostedMelee.Damage, Is.GreaterThan(baseMelee.Damage));
            Assert.That(boostedCombat.CurrentCombatStamina, Is.GreaterThan(baseCombat.CurrentCombatStamina));

            // Firearm damage & reload duration (9mm-Rückstoßkontrolle)
            baseCombat.SwitchWeapon(ActiveWeaponSlot.Firearm);
            boostedCombat.SwitchWeapon(ActiveWeaponSlot.Firearm);
            baseCombat.Tick(1.0, false, false, SimVector3.Zero, baseBus);
            boostedCombat.Tick(1.0, false, false, SimVector3.Zero, boostedBus);
            AttackAttemptResult baseShot = baseCombat.TryAttack(SimVector3.Zero, baseBus);
            AttackAttemptResult boostedShot = boostedCombat.TryAttack(SimVector3.Zero, boostedBus);
            Assert.That(boostedShot.Damage, Is.GreaterThan(baseShot.Damage));

            Assert.That(baseCombat.TryStartReload(), Is.True);
            Assert.That(boostedCombat.TryStartReload(), Is.True);
            Assert.That(boostedCombat.ReloadRemainingSeconds, Is.LessThan(baseCombat.ReloadRemainingSeconds));

            // Armor Specialist damage mitigation on enemy hit
            int baseDmgTaken = baseCombat.ApplyDamage(25, applyArmorMitigation: true);
            int boostedDmgTaken = boostedCombat.ApplyDamage(25, applyArmorMitigation: true);
            Assert.That(boostedDmgTaken, Is.LessThan(baseDmgTaken));

            // 3. Infection Timer Extension (Medic +30s + Infektions-Resistenz +30s = +60s)
            var baseInfection = new InfectionState(infectionCfg);
            var boostedInfection = new InfectionState(infectionCfg);
            boostedInfection.ApplyProgressionModifiers(mods);
            baseInfection.ForceInfect();
            boostedInfection.ForceInfect();
            Assert.That(boostedInfection.RemainingSeconds, Is.EqualTo(baseInfection.RemainingSeconds + mods.InfectionTimerBonusSeconds).Within(0.01));
            Assert.That(mods.InfectionTimerBonusSeconds, Is.GreaterThan(30.0));

            // 4. Survival Modifiers (Cook Hunger/Thirst drain, Fast Scavenge use time, Medic+FieldRepair Heal bonus)
            var baseSurvival = new PlayerSurvivalState(survivalCfg);
            var boostedSurvival = new PlayerSurvivalState(survivalCfg);
            boostedSurvival.ApplyProgressionModifiers(mods);

            var baseSession = new HubRaidSession(itemsCfg, csCfg);
            var medLoadout = new LoadoutSelection(true, false, 0, false, 1, 1, 1, 1);
            Assert.That(baseSession.TryStartRaid(medLoadout), Is.True);
            Assert.That(boostedSession.TryStartRaid(medLoadout), Is.True);

            baseSurvival.Tick(60.0, baseSession, baseCombat, baseInfection);
            boostedSurvival.Tick(60.0, boostedSession, boostedCombat, boostedInfection);
            Assert.That(boostedSurvival.Hunger, Is.GreaterThan(baseSurvival.Hunger), "Koch must reduce Hunger drain.");
            Assert.That(boostedSurvival.Thirst, Is.GreaterThan(baseSurvival.Thirst), "Koch must reduce Thirst drain.");

            // Timed Medkit use duration shorter + healed HP higher
            baseCombat.ApplyDamage(50);
            boostedCombat.ApplyDamage(50);
            int baseHpBefore = baseCombat.CurrentHp;
            int boostedHpBefore = boostedCombat.CurrentHp;

            ItemUseResult baseUseStart = baseSurvival.TryUseItem(baseSession, baseCombat, baseInfection, "loot_med_kit");
            ItemUseResult boostedUseStart = boostedSurvival.TryUseItem(boostedSession, boostedCombat, boostedInfection, "loot_med_kit");
            Assert.That(baseUseStart.StartedTimedUse, Is.True);
            Assert.That(boostedUseStart.StartedTimedUse, Is.True);
            Assert.That(boostedSurvival.UseDurationSeconds, Is.LessThan(baseSurvival.UseDurationSeconds), "Schnelles Durchsuchen must shorten item use duration.");

            baseSurvival.Tick(5.0, baseSession, baseCombat, baseInfection);
            boostedSurvival.Tick(5.0, boostedSession, boostedCombat, boostedInfection);
            int baseHealed = baseCombat.CurrentHp - baseHpBefore;
            int boostedHealed = boostedCombat.CurrentHp - boostedHpBefore;
            Assert.That(boostedHealed, Is.GreaterThan(baseHealed), "Arzt + Feld-Reparatur must increase Medkit healing.");

            // 5. Extraction XP bonus (Schnelles Durchsuchen +10%)
            int xpBeforeBase = baseSession.Profile.Xp;
            int xpBeforeBoosted = boostedSession.Profile.Xp;
            Assert.That(baseSession.CompleteExtraction(false, 60.0, 2), Is.True);
            Assert.That(boostedSession.CompleteExtraction(false, 60.0, 2), Is.True);
            Assert.That(boostedSession.Profile.Xp - xpBeforeBoosted, Is.GreaterThan(baseSession.Profile.Xp - xpBeforeBase));
        }

        [Test]
        public void ProfileSaveSerializer_MigratesV1V2V3SavesToSchemaV4_DerivesSkillPointsFromXp_AndRoundTripsCrewAndSkills()
        {
            const string legacyV3Json = @"{
  ""schemaVersion"": 3,
  ""profileId"": ""drakton"",
  ""displayName"": ""DRAKTON"",
  ""createdUtc"": ""2026-12-15T12:00:00Z"",
  ""lastPlayedUtc"": ""2026-12-15T20:00:00Z"",
  ""credits"": 1400,
  ""xp"": 1120,
  ""raidsCompleted"": 5,
  ""raidsExtracted"": 4,
  ""raidsDied"": 1,
  ""isInfectedInHub"": false,
  ""secureContainerCapacity"": 2,
  ""backpackGridWidth"": 6,
  ""backpackGridHeight"": 5,
  ""secureGridWidth"": 2,
  ""secureGridHeight"": 2,
  ""stashGridWidth"": 10,
  ""stashGridHeight"": 12,
  ""stash"": [
    {""itemId"": ""loot_canned_food"", ""quantity"": 3},
    {""itemId"": ""loot_water_bottle"", ""quantity"": 3}
  ],
  ""stashGridPlacements"": [
    {""itemId"": ""loot_canned_food"", ""quantity"": 3, ""x"": 0, ""y"": 0, ""rotated"": false},
    {""itemId"": ""loot_water_bottle"", ""quantity"": 3, ""x"": 1, ""y"": 0, ""rotated"": false}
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
  ""selectedSectorId"": ""sector_02_altstadt"",
  ""preferredTimeOfDay"": ""LateAutumnDay"",
  ""vehicleUnlocked"": true,
  ""bunkerWorkbenchLevel"": 2,
  ""bunkerMedbayLevel"": 2,
  ""bunkerGarageLevel"": 1,
  ""crewCount"": 1,
  ""traderReputation"": [
    {""traderId"": ""trader_medic"", ""tradeVolumeCredits"": 420}
  ]
}";

            Assert.That(ProfileSaveSerializer.TryDeserializeProfile(legacyV3Json, out ProfileSaveRecord drakton, out string err), Is.True, err);
            Assert.That(drakton.ProfileId, Is.EqualTo("drakton"));
            Assert.That(drakton.RecruitedCrewRoles.Count, Is.EqualTo(0));
            Assert.That(drakton.IsCrewUndersupplied, Is.False);
            Assert.That(drakton.SkillRanks.Count, Is.EqualTo(0));

            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var csCfg = CrewAndSkillsConfig.Default();
            var catalog = new ProfileCatalogState();
            catalog.UpsertProfile(drakton);
            HubRaidSession session = catalog.ApplyProfileToSession(drakton, itemsCfg);
            session.ConfigureCrewAndSkills(csCfg);

            // XP = 1120 -> progressive curve: Lv 1->2 = 650, Lv 2->3 = 900 (total 1550) => Level 2, 2 SP
            SkillPointSummary derived = SkillTreeSystem.ComputeSkillPoints(session.Profile, csCfg);
            Assert.That(derived.PlayerLevel, Is.EqualTo(2));
            Assert.That(derived.TotalEarnedPoints, Is.EqualTo(2));
            Assert.That(derived.AvailablePoints, Is.EqualTo(2));

            // Recruit 2 crew members, mark undersupplied, allocate 2 Tier-I skills
            Assert.That(CrewSystem.TryHireRole(session.Profile, "crew_medic", csCfg).Succeeded, Is.True);
            Assert.That(CrewSystem.TryHireRole(session.Profile, "crew_cook", csCfg).Succeeded, Is.True);
            session.Profile.SetCrewUndersupplied(true);
            Assert.That(SkillTreeSystem.TryAllocateSkill(session.Profile, "skill_silent_step", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(session.Profile, "skill_first_aid", csCfg).Succeeded, Is.True);

            Assert.That(catalog.UpdateProfileFromSession(
                drakton.ProfileId,
                session,
                drakton.LastLoadout,
                drakton.SelectedSectorId,
                drakton.PreferredTimeOfDay,
                new DateTime(2026, 12, 15, 22, 0, 0, DateTimeKind.Utc)), Is.True);

            string v6JsonA = ProfileSaveSerializer.SerializeCatalog(catalog);
            string v6JsonB = ProfileSaveSerializer.SerializeCatalog(catalog);
            Assert.That(v6JsonA, Is.EqualTo(v6JsonB), "Schema v6 serialization must be byte-for-byte deterministic.");

            ProfileCatalogState restoredCat = ProfileSaveSerializer.DeserializeCatalog(v6JsonA);
            ProfileSaveRecord restored = restoredCat.FindById("drakton");
            Assert.That(restored, Is.Not.Null);
            Assert.That(restored.SchemaVersion, Is.EqualTo(ProfileSaveRecord.CurrentSchemaVersion));
            Assert.That(restored.SkillTreeVersion, Is.EqualTo(ProfileSaveRecord.CurrentSkillTreeVersion));
            Assert.That(restored.RecruitedCrewRoles, Is.EqualTo(new List<string> { "crew_cook", "crew_medic" }));
            Assert.That(restored.IsCrewUndersupplied, Is.True);
            Assert.That(restored.SkillRanks.Count, Is.EqualTo(2));

            HubRaidSession hydrated = restoredCat.ApplyProfileToSession(restored, itemsCfg);
            Assert.That(hydrated.Profile.HasCrewRole("crew_medic"), Is.True);
            Assert.That(hydrated.Profile.HasCrewRole("crew_cook"), Is.True);
            Assert.That(hydrated.Profile.IsCrewUndersupplied, Is.True);
            Assert.That(hydrated.Profile.GetSkillRank("skill_silent_step"), Is.EqualTo(1));
            Assert.That(hydrated.Profile.GetSkillRank("skill_first_aid"), Is.EqualTo(1));
            Assert.That(SkillTreeSystem.ComputeSkillPoints(hydrated.Profile, csCfg).AvailablePoints, Is.EqualTo(0));
        }

        private static string FindDataFilePath(string fileName)
        {
            string[] roots =
            {
                Directory.GetCurrentDirectory(),
                TestContext.CurrentContext.TestDirectory
            };

            for (int r = 0; r < roots.Length; r++)
            {
                string dir = roots[r];
                for (int depth = 0; depth < 8 && !string.IsNullOrEmpty(dir); depth++)
                {
                    string candidate = Path.Combine(dir, "Assets", "_Project", "Data", fileName);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }

                    DirectoryInfo parent = Directory.GetParent(dir);
                    dir = parent != null ? parent.FullName : null;
                }
            }

            return Path.Combine("Assets", "_Project", "Data", fileName);
        }

        private static T DeserializeJson<T>(string json)
        {
#if UNITY_5_3_OR_NEWER
            return UnityEngine.JsonUtility.FromJson<T>(json);
#else
            return System.Text.Json.JsonSerializer.Deserialize<T>(
                json,
                new System.Text.Json.JsonSerializerOptions { IncludeFields = true, PropertyNameCaseInsensitive = true });
#endif
        }

        [Test]
        public void JumpStaminaSkills_JsonParity_Multipliers_GermanFormatting_AndSilentStepNoise()
        {
            string jsonPath = FindDataFilePath("crew_and_skills.json");
            Assert.That(File.Exists(jsonPath), Is.True, $"Missing config file at {jsonPath}");
            CrewAndSkillsConfigData jsonData = DeserializeJson<CrewAndSkillsConfigData>(File.ReadAllText(jsonPath));
            Assert.That(jsonData, Is.Not.Null);

            CrewAndSkillsConfig fromJson = CrewAndSkillsConfig.FromData(jsonData);
            CrewAndSkillsConfig fromDefault = CrewAndSkillsConfig.Default();
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            CombatAndNoiseConfig combatCfg = CombatAndNoiseConfig.Default();

            // 44 skills / 141 ranks preserved and 1:1 parity on jumpStaminaReductionPerRank & German texts
            Assert.That(fromJson.Skills.Count, Is.EqualTo(44));
            Assert.That(fromDefault.Skills.Count, Is.EqualTo(44));

            int totalRanks = 0;
            for (int i = 0; i < fromDefault.Skills.Count; i++)
            {
                SkillDefinition expected = fromDefault.Skills[i];
                SkillDefinition actual = fromJson.FindSkillById(expected.SkillId);
                Assert.That(actual, Is.Not.Null, expected.SkillId);
                Assert.That(actual.MaxRank, Is.EqualTo(expected.MaxRank), expected.SkillId);
                Assert.That(actual.JumpStaminaReductionPerRank, Is.EqualTo(expected.JumpStaminaReductionPerRank).Within(0.0001f), expected.SkillId);
                Assert.That(actual.Description, Is.EqualTo(expected.Description), expected.SkillId);
                Assert.That(actual.EffectPerRankDe, Is.EqualTo(expected.EffectPerRankDe), expected.SkillId);
                totalRanks += actual.MaxRank;
            }
            Assert.That(totalRanks, Is.EqualTo(141));

            SkillDefinition staminaEco = fromJson.FindSkillById("skill_stamina_economy");
            SkillDefinition secondWind = fromJson.FindSkillById("skill_second_wind");
            Assert.That(staminaEco.JumpStaminaReductionPerRank, Is.EqualTo(0.08f).Within(0.0001f));
            Assert.That(secondWind.JumpStaminaReductionPerRank, Is.EqualTo(0.05f).Within(0.0001f));

            // FormatRankEffectDe contains "Sprung-Stamina"
            Assert.That(staminaEco.FormatRankEffectDe(1), Does.Contain("Sprung-Stamina"));
            Assert.That(secondWind.FormatRankEffectDe(1), Does.Contain("Sprung-Stamina"));

            // 1) skill_stamina_economy ranks 1..4 separately
            var ecoProfile = new PlayerProfileState(itemsCfg);
            ecoProfile.AddXp(fromJson.LevelCurve.GetTotalXpForLevel(30));
            for (int r = 1; r <= 4; r++)
            {
                Assert.That(SkillTreeSystem.TryAllocateSkill(ecoProfile, "skill_stamina_economy", fromJson).Succeeded, Is.True);
                PlayerProgressionModifiers m = SkillTreeSystem.ComputeModifiers(ecoProfile, fromJson);
                Assert.That(m.JumpStaminaCostMultiplier, Is.EqualTo(1.0f - (0.08f * r)).Within(0.0001f));
            }

            // 2) skill_second_wind ranks 1..4 separately (unlock via silent_step 4 + metabolism 3 = 7 branch pts)
            var windProfile = new PlayerProfileState(itemsCfg);
            windProfile.AddXp(fromJson.LevelCurve.GetTotalXpForLevel(30));
            for (int r = 0; r < 4; r++)
            {
                Assert.That(SkillTreeSystem.TryAllocateSkill(windProfile, "skill_silent_step", fromJson).Succeeded, Is.True);
            }
            for (int r = 0; r < 3; r++)
            {
                Assert.That(SkillTreeSystem.TryAllocateSkill(windProfile, "skill_metabolism", fromJson).Succeeded, Is.True);
            }
            for (int r = 1; r <= 4; r++)
            {
                Assert.That(SkillTreeSystem.TryAllocateSkill(windProfile, "skill_second_wind", fromJson).Succeeded, Is.True);
                PlayerProgressionModifiers m = SkillTreeSystem.ComputeModifiers(windProfile, fromJson);
                Assert.That(m.JumpStaminaCostMultiplier, Is.EqualTo(1.0f - (0.05f * r)).Within(0.0001f));
            }

            // 3) Combined skill_stamina_economy (4) + skill_second_wind (4) = 0.48f (-52 %)
            var combinedProfile = new PlayerProfileState(itemsCfg);
            combinedProfile.AddXp(fromJson.LevelCurve.GetTotalXpForLevel(40));
            for (int r = 0; r < 4; r++)
            {
                Assert.That(SkillTreeSystem.TryAllocateSkill(combinedProfile, "skill_silent_step", fromJson).Succeeded, Is.True);
                Assert.That(SkillTreeSystem.TryAllocateSkill(combinedProfile, "skill_stamina_economy", fromJson).Succeeded, Is.True);
            }
            for (int r = 0; r < 2; r++)
            {
                Assert.That(SkillTreeSystem.TryAllocateSkill(combinedProfile, "skill_metabolism", fromJson).Succeeded, Is.True);
            }
            for (int r = 0; r < 4; r++)
            {
                Assert.That(SkillTreeSystem.TryAllocateSkill(combinedProfile, "skill_second_wind", fromJson).Succeeded, Is.True);
            }

            PlayerProgressionModifiers combinedMods = SkillTreeSystem.ComputeModifiers(combinedProfile, fromJson);
            Assert.That(combinedMods.JumpStaminaCostMultiplier, Is.EqualTo(0.48f).Within(0.0001f));
            Assert.That(combinedMods.MovementNoiseRadiusMultiplier, Is.EqualTo(0.68f).Within(0.0001f));

            List<ActiveBonusEntry> entries = combinedMods.BuildActiveBonusEntriesDe();
            Assert.That(entries.Exists(e => e.TextDe.Contains("Sprung-Stamina") && e.TextDe.Contains("-52 %")), Is.True);

            // 4) skill_silent_step reduces both FootstepJump and FootstepLand noise radii
            var baseCombat = new PlayerCombatState(combatCfg);
            var silentCombat = new PlayerCombatState(combatCfg);
            silentCombat.ApplyProgressionModifiers(combinedMods);

            var baseBus = new NoiseEventBus();
            var silentBus = new NoiseEventBus();

            Assert.That(baseCombat.TryJump(SimVector3.Zero, baseBus), Is.True);
            Assert.That(silentCombat.TryJump(SimVector3.Zero, silentBus), Is.True);
            Assert.That(baseBus.TryGetLatest(out NoiseEvent baseJump), Is.True);
            Assert.That(silentBus.TryGetLatest(out NoiseEvent silentJump), Is.True);
            Assert.That(silentJump.SourceType, Is.EqualTo(NoiseSourceType.FootstepJump));
            Assert.That(silentJump.RadiusMeters, Is.EqualTo(baseJump.RadiusMeters * 0.68f).Within(0.001f));

            float normalImpact = (float)Math.Sqrt(2.0 * 18.0 * 1.15);
            Assert.That(baseCombat.NotifyLanded(SimVector3.Zero, normalImpact, baseBus), Is.True);
            Assert.That(silentCombat.NotifyLanded(SimVector3.Zero, normalImpact, silentBus), Is.True);
            Assert.That(baseBus.TryGetLatest(out NoiseEvent baseLand), Is.True);
            Assert.That(silentBus.TryGetLatest(out NoiseEvent silentLand), Is.True);
            Assert.That(silentLand.SourceType, Is.EqualTo(NoiseSourceType.FootstepLand));
            Assert.That(silentLand.RadiusMeters, Is.EqualTo(baseLand.RadiusMeters * 0.68f).Within(0.02f));
        }
    }
}
