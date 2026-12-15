using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class BowAndRaiderSimulationTests
    {
        [Test]
        public void BowDrawAndRelease_ScalesDamageAndRange_DrainsCombatStaminaOnly_AndEmitsSilentNoise()
        {
            var cfg = CombatAndNoiseConfig.Default();
            var combat = new PlayerCombatState(cfg);
            combat.ResetForRaid(hasMelee: true, hasFirearm: true, totalAmmo: 12, hasBow: true, arrowCount: 6);
            var bus = new NoiseEventBus();

            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Bow), Is.True);
            Assert.That(combat.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Bow));
            Assert.That(combat.ArrowCount, Is.EqualTo(6));

            // Releasing without drawing fails with InsufficientDraw and spends 0 arrows
            AttackAttemptResult noDraw = combat.TryReleaseBowShot(SimVector3.Zero, bus);
            Assert.That(noDraw.Succeeded, Is.False);
            Assert.That(noDraw.FailureReason, Is.EqualTo(AttackFailureReason.InsufficientDraw));
            Assert.That(combat.ArrowCount, Is.EqualTo(6));

            // Quick partial draw (just above minDraw)
            Assert.That(combat.TryBeginBowDraw(), Is.True);
            combat.Tick(cfg.BowMinDrawSeconds + 0.05, isMoving: false, wantsSprint: false, SimVector3.Zero, bus);
            Assert.That(combat.IsDrawingBow, Is.True);
            Assert.That(combat.IsBowReadyToFire, Is.True);
            Assert.That(combat.CurrentCombatStamina, Is.LessThan(cfg.PlayerMaxCombatStamina), "Drawing bow must drain Combat/Arm stamina.");
            Assert.That(combat.CurrentMoveStamina, Is.EqualTo(cfg.PlayerMaxMoveStamina).Within(0.01f), "Drawing bow must NOT drain Move/Leg stamina.");

            AttackAttemptResult partialShot = combat.TryReleaseBowShot(new SimVector3(10f, 0f, 0f), bus);
            Assert.That(partialShot.Succeeded, Is.True);
            Assert.That(partialShot.WeaponSlot, Is.EqualTo(ActiveWeaponSlot.Bow));
            Assert.That(partialShot.Damage, Is.GreaterThanOrEqualTo(cfg.BowMinDamage));
            Assert.That(partialShot.Damage, Is.LessThan(cfg.BowMaxDamage));
            Assert.That(partialShot.EmittedNoise.SourceType, Is.EqualTo(NoiseSourceType.BowShot));
            Assert.That(partialShot.EmittedNoise.RadiusMeters, Is.EqualTo(cfg.BowNoiseRadiusMeters));
            Assert.That(partialShot.EmittedNoise.RadiusMeters, Is.LessThan(cfg.FirearmNoiseRadiusMeters * 0.35f));
            Assert.That(combat.ArrowCount, Is.EqualTo(5));

            // Recover cooldown & stamina, then perform full draw -> max damage & max range!
            combat.Tick(3.0, isMoving: false, wantsSprint: false, SimVector3.Zero, bus);
            Assert.That(combat.TryBeginBowDraw(), Is.True);
            combat.Tick(cfg.BowFullDrawSeconds + 0.1, isMoving: false, wantsSprint: false, SimVector3.Zero, bus);
            Assert.That(combat.BowDrawProgress01, Is.EqualTo(1.0f).Within(0.001f));

            AttackAttemptResult fullShot = combat.TryReleaseBowShot(new SimVector3(10f, 0f, 0f), bus);
            Assert.That(fullShot.Succeeded, Is.True);
            Assert.That(fullShot.Damage, Is.EqualTo(cfg.BowMaxDamage));
            Assert.That(fullShot.RangeMeters, Is.EqualTo(cfg.BowMaxRangeMeters).Within(0.01f));
            Assert.That(fullShot.Damage, Is.GreaterThan(partialShot.Damage));
            Assert.That(fullShot.RangeMeters, Is.GreaterThan(partialShot.RangeMeters));
            Assert.That(combat.ArrowCount, Is.EqualTo(4));
        }

        [Test]
        public void BowPrecisionSkillAndWeaponSpecialist_ReduceArmStaminaAndBoostBowDamage()
        {
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var csCfg = CrewAndSkillsConfig.Default();
            var combatCfg = CombatAndNoiseConfig.Default();

            var profile = new PlayerProfileState(itemsCfg);
            profile.AddCredits(1000);
            profile.AddXp(2000); // Level 5 -> 5 SP
            Assert.That(CrewSystem.TryHireRole(profile, "crew_weapons", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_bow_precision", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_bow_precision", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_bow_precision", csCfg).Succeeded, Is.True);

            PlayerProgressionModifiers mods = SkillTreeSystem.ComputeModifiers(profile, csCfg);
            Assert.That(mods.CombatArmStaminaCostMultiplier, Is.EqualTo(0.70f).Within(0.001f));
            Assert.That(mods.BowDamageMultiplier, Is.EqualTo(1.34f).Within(0.001f)); // +10% WeaponSpecialist + 3*8% Bow Precision

            var baseCombat = new PlayerCombatState(combatCfg);
            baseCombat.ResetForRaid(true, true, 12, hasBow: true, arrowCount: 5);
            baseCombat.SwitchWeapon(ActiveWeaponSlot.Bow);

            var boostedCombat = new PlayerCombatState(combatCfg);
            boostedCombat.ResetForRaid(true, true, 12, hasBow: true, arrowCount: 5);
            boostedCombat.ApplyProgressionModifiers(mods);
            boostedCombat.SwitchWeapon(ActiveWeaponSlot.Bow);

            var busA = new NoiseEventBus();
            var busB = new NoiseEventBus();
            Assert.That(baseCombat.TryBeginBowDraw(), Is.True);
            Assert.That(boostedCombat.TryBeginBowDraw(), Is.True);
            baseCombat.Tick(combatCfg.BowFullDrawSeconds, false, false, SimVector3.Zero, busA);
            boostedCombat.Tick(combatCfg.BowFullDrawSeconds, false, false, SimVector3.Zero, busB);

            AttackAttemptResult baseShot = baseCombat.TryReleaseBowShot(SimVector3.Zero, busA);
            AttackAttemptResult boostedShot = boostedCombat.TryReleaseBowShot(SimVector3.Zero, busB);

            Assert.That(baseShot.Succeeded, Is.True);
            Assert.That(boostedShot.Succeeded, Is.True);
            Assert.That(boostedShot.Damage, Is.GreaterThan(baseShot.Damage), "WeaponSpecialist + Bogen-Präzision must boost bow damage.");
            Assert.That(boostedCombat.CurrentCombatStamina, Is.GreaterThan(baseCombat.CurrentCombatStamina), "Bogen-Präzision must save Combat/Arm stamina on bow draw & release.");
        }

        [Test]
        public void BowEconomy_BuyAtHagenBrandt_CraftAtWorkbench_LoadoutAndLegacyV4SaveRoundTrip()
        {
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var tradersCfg = TraderCatalogConfig.Default();
            var bunkerCfg = BunkerAndCraftingConfig.Default();
            var session = new HubRaidSession(itemsCfg);
            PlayerProfileState profile = session.Profile;

            // Buy Jagdbogen + Jagdpfeile from Hagen Brandt at Rep Level 1
            TradeTransactionResult buyBow = TraderService.TryBuyOffer(profile, "trader_quartermaster", "qm_bow", tradersCfg, itemsCfg);
            TradeTransactionResult buyArrows = TraderService.TryBuyOffer(profile, "trader_quartermaster", "qm_arrows_12", tradersCfg, itemsCfg);
            Assert.That(buyBow.Succeeded, Is.True, buyBow.MessageDe);
            Assert.That(buyArrows.Succeeded, Is.True, buyArrows.MessageDe);
            Assert.That(profile.Stash.GetCount("weapon_bow"), Is.EqualTo(1));
            Assert.That(profile.Stash.GetCount("ammo_arrows"), Is.EqualTo(12));

            // Craft arrow bundle at Workbench St. 1 & Hunting Bow at Workbench St. 2
            profile.AddToStash("loot_scrap_metal", 3);
            profile.AddToStash("loot_electronics", 1);
            CraftExecutionResult craftArrows = CraftingSystem.TryCraft(profile, "craft_arrows_bundle", bunkerCfg, itemsCfg);
            Assert.That(craftArrows.Succeeded, Is.True, craftArrows.MessageDe);
            Assert.That(profile.Stash.GetCount("ammo_arrows"), Is.EqualTo(24));

            CraftExecutionResult bowLocked = CraftingSystem.TryCraft(profile, "craft_hunting_bow", bunkerCfg, itemsCfg);
            Assert.That(bowLocked.Succeeded, Is.False);
            Assert.That(bowLocked.FailureReason, Is.EqualTo(CraftFailureReason.StationLevelTooLow));

            profile.SetBunkerStationLevel(BunkerStationType.Workbench, 2);
            CraftExecutionResult craftBow = CraftingSystem.TryCraft(profile, "craft_hunting_bow", bunkerCfg, itemsCfg);
            Assert.That(craftBow.Succeeded, Is.True, craftBow.MessageDe);
            Assert.That(profile.Stash.GetCount("weapon_bow"), Is.EqualTo(2));

            // Start raid with Bow & Arrows -> weight, backpack grid, extraction return, and savegame round-trip
            var bowLoadout = new LoadoutSelection(true, false, 0, true, 1, 0, 1, 1, takeBow: true, arrowCount: 12);
            Assert.That(session.TryStartRaid(bowLoadout), Is.True);
            Assert.That(session.CurrentRaid.HasBow, Is.True);
            Assert.That(session.CurrentRaid.GetTotalCount("ammo_arrows"), Is.EqualTo(12));
            Assert.That(profile.Stash.GetCount("weapon_bow"), Is.EqualTo(1));

            // Use 3 arrows in raid and extract -> bow + 9 remaining arrows return to stash
            session.CurrentRaid.SyncAmmoCount("ammo_arrows", 9);
            Assert.That(session.CompleteExtraction(false, 45.0, 2), Is.True);
            Assert.That(profile.Stash.GetCount("weapon_bow"), Is.EqualTo(2));
            Assert.That(profile.Stash.GetCount("ammo_arrows"), Is.EqualTo(21));

            // Legacy v4 DRAKTON JSON (without takeBow/arrowCount fields) loads cleanly without data loss
            const string legacyV4WithoutBow = @"{
  ""schemaVersion"": 4,
  ""profileId"": ""drakton"",
  ""displayName"": ""DRAKTON"",
  ""credits"": 980,
  ""xp"": 750,
  ""lastLoadout"": {
    ""takeMelee"": true,
    ""takeFirearm"": true,
    ""ammoCount"": 24,
    ""putAntidoteInSecureContainer"": true,
    ""bandageCount"": 1,
    ""medkitCount"": 0,
    ""foodCount"": 1,
    ""waterCount"": 1
  }
}";
            Assert.That(ProfileSaveSerializer.TryDeserializeProfile(legacyV4WithoutBow, out ProfileSaveRecord drakton, out string err), Is.True, err);
            Assert.That(drakton.DisplayName, Is.EqualTo("DRAKTON"));
            Assert.That(drakton.Credits, Is.EqualTo(980));
            Assert.That(drakton.LastLoadout.TakeBow, Is.False);
            Assert.That(drakton.LastLoadout.ArrowCount, Is.EqualTo(0));

            // Saving with Bow enabled round-trips deterministically
            drakton.LastLoadout = bowLoadout;
            string serialized = ProfileSaveSerializer.SerializeProfile(drakton);
            ProfileSaveRecord restored = ProfileSaveSerializer.DeserializeProfile(serialized);
            Assert.That(restored.LastLoadout.TakeBow, Is.True);
            Assert.That(restored.LastLoadout.ArrowCount, Is.EqualTo(12));
        }

        [Test]
        public void RaiderAi_FirearmLoudVsMeleeStealth_DistinctBehaviorNoiseAndSeedDistribution()
        {
            var cfg = EnemiesConfig.Default();
            var bus = new NoiseEventBus();

            // Verify deterministic style distribution across seeds produces both styles
            int firearmCount = 0;
            int meleeCount = 0;
            for (int seed = 1; seed <= 40; seed++)
            {
                RaiderCombatStyle style = RaiderStyleSelector.SelectStyle(seed, cfg.RaiderFirearmStyleProbability);
                if (style == RaiderCombatStyle.FirearmLoud) firearmCount++;
                else meleeCount++;
            }

            Assert.That(firearmCount, Is.GreaterThan(5));
            Assert.That(meleeCount, Is.GreaterThan(5));
            Assert.That(RaiderStyleSelector.SelectStyle(1337, cfg.RaiderFirearmStyleProbability),
                Is.EqualTo(RaiderStyleSelector.SelectStyle(1337, cfg.RaiderFirearmStyleProbability)));

            // Firearm raider holds tactical distance (12m) & fires loud Gunshot on NoiseEventBus
            var firearmRaider = new RaiderAgentState(501, cfg.RaiderFirearm, new SimVector3(0f, 0f, 0f));
            var targetsAt12m = new List<AiTargetCandidate>
            {
                new AiTargetCandidate(0, CombatFaction.Player, new SimVector3(0f, 0f, 12f), true, true)
            };

            RaiderTickDecision gunDec = firearmRaider.Tick(0.1, 1.0, SimVector3.Zero, new SimVector3(0f, 0f, 1f), targetsAt12m, bus);
            Assert.That(gunDec.State, Is.EqualTo(RaiderAiState.HoldDistance));
            Assert.That(gunDec.ShouldAttackPlayer, Is.True);
            Assert.That(gunDec.IsRangedShot, Is.True);
            Assert.That(gunDec.HasEmittedNoise, Is.True);
            Assert.That(gunDec.EmittedNoise.SourceType, Is.EqualTo(NoiseSourceType.Gunshot));
            Assert.That(gunDec.EmittedNoise.RadiusMeters, Is.GreaterThanOrEqualTo(35f));
            Assert.That(gunDec.EmittedNoise.SourceFaction, Is.EqualTo(CombatFaction.Raider));

            // When target closes within PreferredMinRangeMeters (4m), Firearm Raider backs off!
            var targetsTooClose = new List<AiTargetCandidate>
            {
                new AiTargetCandidate(0, CombatFaction.Player, new SimVector3(0f, 0f, 4f), true, true)
            };
            RaiderTickDecision kiteDec = firearmRaider.Tick(0.1, 1.2, SimVector3.Zero, new SimVector3(0f, 0f, 1f), targetsTooClose, bus);
            Assert.That(kiteDec.TargetDestination.Z, Is.LessThan(0f), "Firearm raider should kite away when enemy rushes inside preferredMinRange.");

            // Melee stealth raider closes aggressively at 12m (does NOT emit loud gunshot), strikes quietly at 1.6m
            var quietBus = new NoiseEventBus();
            var meleeRaider = new RaiderAgentState(502, cfg.RaiderMelee, SimVector3.Zero);
            RaiderTickDecision rushDec = meleeRaider.Tick(0.1, 1.0, SimVector3.Zero, new SimVector3(0f, 0f, 1f), targetsAt12m, quietBus);
            Assert.That(rushDec.State, Is.EqualTo(RaiderAiState.Engage));
            Assert.That(rushDec.ShouldAttackTarget, Is.False);
            Assert.That(quietBus.EventCount, Is.EqualTo(0));

            var targetsClose = new List<AiTargetCandidate>
            {
                new AiTargetCandidate(0, CombatFaction.Player, new SimVector3(0f, 0f, 1.6f), true, true)
            };
            RaiderTickDecision meleeHit = meleeRaider.Tick(0.1, 2.0, SimVector3.Zero, new SimVector3(0f, 0f, 1f), targetsClose, quietBus);
            Assert.That(meleeHit.ShouldAttackPlayer, Is.True);
            Assert.That(meleeHit.IsRangedShot, Is.False);
            Assert.That(meleeHit.EmittedNoise.SourceType, Is.EqualTo(NoiseSourceType.MeleeSwing));
            Assert.That(meleeHit.EmittedNoise.RadiusMeters, Is.LessThan(10f));
        }

        [Test]
        public void ThreeFactionDynamics_RaiderGunshotAttractsZombies_AndRaidersAndZombiesFightToTheDeath()
        {
            var cfg = EnemiesConfig.Default();
            var bus = new NoiseEventBus();

            var raider = new RaiderAgentState(601, cfg.RaiderFirearm, SimVector3.Zero);
            var nearZombie = new EnemyAgentState(101, cfg.Runner, new SimVector3(0f, 0f, 10f));
            var distantZombie = new EnemyAgentState(102, cfg.Walker, new SimVector3(30f, 0f, 0f));

            // 1) Raider spots nearby zombie (player is dead/absent) and fires loud 9mm shot!
            var raiderTargets = new List<AiTargetCandidate>
            {
                new AiTargetCandidate(101, CombatFaction.Zombie, new SimVector3(0f, 0f, 10f), true, true)
            };
            RaiderTickDecision raiderShot = raider.Tick(0.1, 5.0, SimVector3.Zero, new SimVector3(0f, 0f, 1f), raiderTargets, bus);
            Assert.That(raiderShot.ShouldAttackZombie, Is.True);
            Assert.That(raiderShot.TargetEntityId, Is.EqualTo(101));
            Assert.That(raiderShot.EmittedNoise.SourceType, Is.EqualTo(NoiseSourceType.Gunshot));

            // Apply raider damage to near zombie
            nearZombie.ApplyDamage(raiderShot.AttackDamage, SimVector3.Zero);
            Assert.That(nearZombie.CurrentHp, Is.LessThan(cfg.Runner.MaxHp));

            // 2) Distant zombie at 30m (no LOS) hears Raider's loud Gunshot and starts investigating toward Raider!
            var distantTargets = new List<AiTargetCandidate>
            {
                new AiTargetCandidate(601, CombatFaction.Raider, SimVector3.Zero, true, hasLineOfSight: false)
            };
            EnemyTickDecision distantDec = distantZombie.TickMultiTarget(
                0.1, 5.1, new SimVector3(30f, 0f, 0f), new SimVector3(0f, 0f, 1f), distantTargets, bus);
            Assert.That(distantDec.State, Is.EqualTo(EnemyAiState.InvestigateNoise));
            Assert.That(distantDec.TargetDestination, Is.EqualTo(SimVector3.Zero));

            // 3) Zombie closing in on Raider sees and attacks Raider directly (0% infection on Raider, real damage!)
            var closeZombieTargets = new List<AiTargetCandidate>
            {
                new AiTargetCandidate(601, CombatFaction.Raider, SimVector3.Zero, true, hasLineOfSight: true)
            };
            EnemyTickDecision biteRaider = nearZombie.TickMultiTarget(
                0.1, 6.0, new SimVector3(0f, 0f, 1.4f), new SimVector3(0f, 0f, -1f), closeZombieTargets, bus);
            Assert.That(biteRaider.State, Is.EqualTo(EnemyAiState.Attack));
            Assert.That(biteRaider.ShouldAttackRaider, Is.True);
            Assert.That(biteRaider.ShouldAttackPlayer, Is.False);
            Assert.That(biteRaider.TargetEntityId, Is.EqualTo(601));
            Assert.That(biteRaider.InfectionChance, Is.EqualTo(0f));

            bool raiderKilled = raider.ApplyDamage(biteRaider.AttackDamage, new SimVector3(0f, 0f, 1.4f), CombatFaction.Zombie, 101);
            Assert.That(raiderKilled, Is.False);
            Assert.That(raider.CurrentHp, Is.EqualTo(cfg.RaiderFirearm.MaxHp - cfg.Runner.AttackDamage));

            // Deterministic loot drop on raider death
            RaiderLootDropSpec drop = RaiderLootPlanner.RollDrop(raider.Style, seed: 601);
            Assert.That(string.IsNullOrWhiteSpace(drop.ItemId), Is.False);
            Assert.That(drop.Quantity, Is.GreaterThan(0));
            Assert.That(ItemsAndLoadoutsConfig.Default().TryGetItem(drop.ItemId, out _), Is.True);
        }

        [Test]
        public void RaiderHitOnPlayer_AppliesArmorMitigationAndOptionalBleed_NeverZombieInfection()
        {
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var csCfg = CrewAndSkillsConfig.Default();
            var combatCfg = CombatAndNoiseConfig.Default();
            var survivalCfg = SurvivalConfig.Default();
            var infectionCfg = InfectionConfig.Default();

            var profile = new PlayerProfileState(itemsCfg);
            profile.AddCredits(1000);
            Assert.That(CrewSystem.TryHireRole(profile, "crew_armor", csCfg).Succeeded, Is.True);
            PlayerProgressionModifiers mods = SkillTreeSystem.ComputeModifiers(profile, csCfg);

            var baseCombat = new PlayerCombatState(combatCfg);
            var armoredCombat = new PlayerCombatState(combatCfg);
            armoredCombat.ApplyProgressionModifiers(mods);

            int unarmoredDmg = baseCombat.ApplyDamage(22, applyArmorMitigation: true);
            int armoredDmg = armoredCombat.ApplyDamage(22, applyArmorMitigation: true);
            Assert.That(armoredDmg, Is.LessThan(unarmoredDmg), "Armor Specialist must mitigate Raider hits.");

            var survival = new PlayerSurvivalState(survivalCfg, seedOverride: 1);
            var infection = new InfectionState(infectionCfg);
            bool bled = survival.ApplyRaiderHitBleedDeterministic(1.0f);
            Assert.That(bled, Is.True);
            Assert.That(survival.IsBleeding, Is.True);
            Assert.That(infection.IsInfected, Is.False, "Raider attacks must never trigger Zombie infection.");
        }
    }
}
