using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class SurvivalSystemTests
    {
        [Test]
        public void HungerAndThirst_DecayDeterministically_AndProgressivelyCapMaxHpAndMaxStamina()
        {
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var combatCfg = CombatAndNoiseConfig.Default();
            var survivalCfg = SurvivalConfig.Default();
            var session = new HubRaidSession(itemsCfg);
            var combat = new PlayerCombatState(combatCfg);
            var infection = new InfectionState(InfectionConfig.Default());
            var survival = new PlayerSurvivalState(survivalCfg);

            Assert.That(session.TryStartRaid(itemsCfg.CreateDefaultLoadoutSelection()), Is.True);
            combat.ResetFromRaidLoadout(session.CurrentRaid, itemsCfg.AmmoItemId);

            // Above thresholds (100/100) -> full Max-HP & Max-Stamina
            survival.Tick(1.0, session, combat, infection);
            Assert.That(survival.Hunger, Is.LessThan(100f));
            Assert.That(survival.Thirst, Is.LessThan(100f));
            Assert.That(combat.EffectiveMaxHp, Is.EqualTo(100));
            Assert.That(combat.EffectiveMaxMoveStamina, Is.EqualTo(100f).Within(0.01f));

            // Severe Hunger (0) caps Max-HP by MaxHungerHpCapPenalty (35 -> 65 HP)
            // Severe Thirst (0) caps Max-Stamina by MaxThirstStaminaCapPenalty (40 -> 60 Stamina)
            survival.SetVitalsForTesting(hunger: 0f, thirst: 0f);
            survival.Tick(0.1, session, combat, infection);

            Assert.That(survival.HungerLevel, Is.EqualTo(SurvivalNeedLevel.Critical));
            Assert.That(survival.ThirstLevel, Is.EqualTo(SurvivalNeedLevel.Critical));
            Assert.That(combat.EffectiveMaxHp, Is.EqualTo(100 - survivalCfg.MaxHungerHpCapPenalty));
            Assert.That(combat.CurrentHp, Is.EqualTo(combat.EffectiveMaxHp), "Live HP must clamp to effective cap.");
            Assert.That(combat.EffectiveMaxMoveStamina, Is.EqualTo(100f - survivalCfg.MaxThirstStaminaCapPenalty).Within(0.1f));
            Assert.That(combat.EffectiveMaxCombatStamina, Is.EqualTo(100f - survivalCfg.MaxThirstStaminaCapPenalty).Within(0.1f));

            // Eat canned food & drink water -> caps immediately lift!
            ItemUseResult eatRes = survival.TryUseItem(session, combat, infection, "loot_canned_food", completeImmediately: true);
            Assert.That(eatRes.Succeeded, Is.True);
            Assert.That(survival.Hunger, Is.GreaterThan(40f));
            Assert.That(combat.EffectiveMaxHp, Is.GreaterThan(65));

            ItemUseResult drinkRes = survival.TryUseItem(session, combat, infection, "loot_water_bottle", completeImmediately: true);
            Assert.That(drinkRes.Succeeded, Is.True);
            Assert.That(survival.Thirst, Is.GreaterThan(45f));
            Assert.That(combat.EffectiveMaxMoveStamina, Is.GreaterThan(60f));
        }

        [Test]
        public void Infection_AppliesAdditionalMaxHpAndMaxStaminaDebuffs_AndAntidoteLiftsThem()
        {
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var combatCfg = CombatAndNoiseConfig.Default();
            var survivalCfg = SurvivalConfig.Default();
            var session = new HubRaidSession(itemsCfg);
            var combat = new PlayerCombatState(combatCfg);
            var infection = new InfectionState(InfectionConfig.Default());
            var survival = new PlayerSurvivalState(survivalCfg);

            Assert.That(session.TryStartRaid(itemsCfg.CreateDefaultLoadoutSelection()), Is.True);
            combat.ResetFromRaidLoadout(session.CurrentRaid, itemsCfg.AmmoItemId);

            // Warning infection stage -> reduces both Max-HP and Max-Stamina
            Assert.That(infection.ForceInfect(), Is.True);
            Assert.That(infection.Stage, Is.EqualTo(InfectionStage.InfectedWarning));
            survival.Tick(0.1, session, combat, infection);
            Assert.That(combat.EffectiveMaxHp, Is.EqualTo(100 - survivalCfg.InfectionWarningHpCapPenalty));
            Assert.That(combat.EffectiveMaxMoveStamina, Is.EqualTo(100f - survivalCfg.InfectionWarningStaminaCapPenalty).Within(0.1f));

            // Critical infection stage -> stronger debuff
            infection.Tick(infection.Config.InfectionTimerSeconds - 10.0);
            Assert.That(infection.Stage, Is.EqualTo(InfectionStage.InfectedCritical));
            survival.Tick(0.1, session, combat, infection);
            Assert.That(combat.EffectiveMaxHp, Is.EqualTo(100 - survivalCfg.InfectionCriticalHpCapPenalty));
            Assert.That(combat.EffectiveMaxMoveStamina, Is.EqualTo(100f - survivalCfg.InfectionCriticalStaminaCapPenalty).Within(0.1f));

            // Antidote cures infection and restores full caps
            ItemUseResult cure = survival.TryUseItem(session, combat, infection, "med_antidote", completeImmediately: true);
            Assert.That(cure.Succeeded, Is.True);
            Assert.That(infection.IsInfected, Is.False);
            Assert.That(combat.EffectiveMaxHp, Is.EqualTo(100));
            Assert.That(combat.EffectiveMaxMoveStamina, Is.EqualTo(100f).Within(0.1f));
        }

        [Test]
        public void Bleeding_DrainsHpOverTime_BandageStopsBleed_AndMedkitHealsAfterTimedUse()
        {
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var combatCfg = CombatAndNoiseConfig.Default();
            var survivalCfg = SurvivalConfig.Default();
            var session = new HubRaidSession(itemsCfg);
            var combat = new PlayerCombatState(combatCfg);
            var infection = new InfectionState(InfectionConfig.Default());
            var survival = new PlayerSurvivalState(survivalCfg);

            Assert.That(session.TryStartRaid(itemsCfg.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(session.TryAddRaidLoot("loot_med_kit", 1, preferSecureContainer: false), Is.True);
            combat.ResetFromRaidLoadout(session.CurrentRaid, itemsCfg.AmmoItemId);

            // Inflict initial hit + bleeding
            combat.ApplyDamage(30); // 70 HP
            Assert.That(survival.ApplyBiteBleedWithRoll(0.5f, 0.1), Is.True);
            Assert.That(survival.IsBleeding, Is.True);

            // 5 seconds of bleeding at 1.6 HP/s = 8 HP lost -> 62 HP
            int totalBleed = 0;
            for (int i = 0; i < 50; i++)
            {
                SurvivalTickResult r = survival.Tick(0.1, session, combat, infection);
                totalBleed += r.BleedDamageApplied;
            }
            Assert.That(totalBleed, Is.EqualTo(8));
            Assert.That(combat.CurrentHp, Is.EqualTo(62));

            // Start timed bandage application (1.8s)
            ItemUseResult startBandage = survival.TryUseItem(session, combat, infection, "med_bandage", completeImmediately: false);
            Assert.That(startBandage.Succeeded, Is.True);
            Assert.That(startBandage.StartedTimedUse, Is.True);
            Assert.That(survival.IsUsingItem, Is.True);

            // Advance 2.0s -> bandage completes, stops bleeding & heals +5 HP
            SurvivalTickResult bandageDone = survival.Tick(2.0, session, combat, infection);
            Assert.That(bandageDone.CompletedItemUse, Is.True);
            Assert.That(bandageDone.CompletedItemId, Is.EqualTo("med_bandage"));
            Assert.That(survival.IsBleeding, Is.False);
            Assert.That(survival.IsUsingItem, Is.False);
            int hpAfterBandage = combat.CurrentHp;

            // Start timed medkit application (3.0s) -> heals +45 HP up to EffectiveMaxHp (100)
            ItemUseResult startMedkit = survival.TryUseItem(session, combat, infection, "loot_med_kit", completeImmediately: false);
            Assert.That(startMedkit.Succeeded, Is.True);
            Assert.That(startMedkit.StartedTimedUse, Is.True);

            // Halfway through: not healed yet
            survival.Tick(1.5, session, combat, infection);
            Assert.That(survival.IsUsingItem, Is.True);
            Assert.That(combat.CurrentHp, Is.EqualTo(hpAfterBandage));

            // Finish application: healed to 100 and medkit consumed
            SurvivalTickResult medkitDone = survival.Tick(1.6, session, combat, infection);
            Assert.That(medkitDone.CompletedItemUse, Is.True);
            Assert.That(combat.CurrentHp, Is.EqualTo(100));
            Assert.That(session.CurrentRaid.GetTotalCount("loot_med_kit"), Is.EqualTo(0));
        }

        [Test]
        public void CarryWeight_IncreasesLegSprintDrainAndSlowsOverweight_WithoutAffectingCombatArmStamina()
        {
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var combatCfg = CombatAndNoiseConfig.Default();
            var survivalCfg = SurvivalConfig.Default();
            var bus = new NoiseEventBus();

            // Light loadout (< 10 kg)
            var lightSession = new HubRaidSession(itemsCfg);
            Assert.That(lightSession.TryStartRaid(new LoadoutSelection(true, false, 0, false)), Is.True);
            var lightCombat = new PlayerCombatState(combatCfg);
            var lightSurvival = new PlayerSurvivalState(survivalCfg);
            lightSurvival.Tick(0.1, lightSession, lightCombat, null);

            // Heavy loadout (> 20 kg: load backpack with 7x 2x2 electronics = 9.8kg + 6x water = 3.9kg + weapons/base)
            var heavySession = new HubRaidSession(itemsCfg);
            Assert.That(heavySession.TryStartRaid(itemsCfg.CreateDefaultLoadoutSelection()), Is.True);
            for (int i = 0; i < 6; i++)
            {
                heavySession.TryAddRaidLoot("loot_electronics", 2, preferSecureContainer: false); // 2.8 kg per stack
            }
            var heavyCombat = new PlayerCombatState(combatCfg);
            var heavySurvival = new PlayerSurvivalState(survivalCfg);
            heavySurvival.Tick(0.1, heavySession, heavyCombat, null);

            Assert.That(heavySurvival.CurrentCarryWeightKg, Is.GreaterThan(survivalCfg.HeavyWeightKg));
            Assert.That(heavySurvival.CurrentSprintStaminaMultiplier, Is.GreaterThan(1.35f));
            Assert.That(heavySurvival.CurrentMoveSpeedMultiplier, Is.LessThan(1.0f));
            Assert.That(lightSurvival.CurrentSprintStaminaMultiplier, Is.EqualTo(1.0f).Within(0.01f));
            Assert.That(lightSurvival.CurrentMoveSpeedMultiplier, Is.EqualTo(1.0f).Within(0.01f));

            // Sprint 1 second: heavy drains MORE leg stamina than light
            lightCombat.Tick(1.0, isMoving: true, wantsSprint: true, SimVector3.Zero, bus);
            heavyCombat.Tick(1.0, isMoving: true, wantsSprint: true, SimVector3.Zero, bus);
            Assert.That(heavyCombat.CurrentMoveStamina, Is.LessThan(lightCombat.CurrentMoveStamina));

            // Melee swing (Arm/Combat stamina) costs the EXACT same regardless of weight!
            AttackAttemptResult lightSwing = lightCombat.TryAttack(SimVector3.Zero, bus);
            AttackAttemptResult heavySwing = heavyCombat.TryAttack(SimVector3.Zero, bus);
            Assert.That(lightSwing.Succeeded, Is.True);
            Assert.That(heavySwing.Succeeded, Is.True);
            Assert.That(heavyCombat.CurrentCombatStamina, Is.EqualTo(lightCombat.CurrentCombatStamina).Within(0.01f));
        }

        [Test]
        public void Issue38_SoloHostSprint_DrainsLegStamina_StopsAtZero_AndBlocksRestartUntilRecovered()
        {
            var cfg = CombatAndNoiseConfig.Default();
            var combat = new PlayerCombatState(cfg);
            var bus = new NoiseEventBus();

            // 15/s drain: 2s of sprinting = -30 leg stamina
            for (int i = 0; i < 20; i++)
            {
                Assert.That(combat.Tick(0.1, isMoving: true, wantsSprint: true, SimVector3.Zero, bus), Is.True);
            }
            Assert.That(combat.CurrentMoveStamina, Is.EqualTo(70f).Within(0.05f), "Sprinting must drain leg stamina.");

            // Keep holding sprint until empty -> sprint must end
            int guard = 0;
            while (combat.Tick(0.1, true, true, SimVector3.Zero, bus) && guard++ < 100)
            {
            }
            Assert.That(guard, Is.LessThan(100), "Sprint must end once leg stamina is empty.");
            Assert.That(combat.CurrentMoveStamina, Is.LessThan(cfg.SprintMinStaminaToStart));
            Assert.That(combat.IsSprinting, Is.False, "Empty leg stamina must end the sprint.");

            // Releasing and re-pressing immediately must NOT restart below SprintMinStaminaToStart
            combat.Tick(0.1, true, false, SimVector3.Zero, bus);
            Assert.That(combat.Tick(0.1, true, true, SimVector3.Zero, bus), Is.False,
                "Sprint must stay locked until leg stamina recovered to the restart threshold.");

            // Recover (regen delay + regen) -> sprint possible again
            for (int i = 0; i < 20; i++)
            {
                combat.Tick(0.1, false, false, SimVector3.Zero, bus);
            }
            Assert.That(combat.CurrentMoveStamina, Is.GreaterThanOrEqualTo(cfg.SprintMinStaminaToStart));
            Assert.That(combat.Tick(0.1, true, true, SimVector3.Zero, bus), Is.True);
        }

        [Test]
        public void Issue38_CoopClientPrediction_DrainsLocallyInsteadOfInfiniteSprint()
        {
            var cfg = CombatAndNoiseConfig.Default();
            var clientCombat = new PlayerCombatState(cfg);

            int ticks = 0;
            while (clientCombat.TickLocomotionPrediction(0.1, isMoving: true, wantsSprint: true) && ticks++ < 100)
            {
            }

            Assert.That(ticks, Is.LessThan(100), "Co-op Client must not be able to sprint forever.");
            Assert.That(clientCombat.IsSprinting, Is.False);
            Assert.That(clientCombat.CurrentMoveStamina, Is.LessThan(cfg.SprintMinStaminaToStart));
            Assert.That(clientCombat.TickLocomotionPrediction(0.1, true, true), Is.False);
        }

        [Test]
        public void Issue38_CoopHostAuthoritativeRemoteLegStamina_DrainsFromClientSprintIntent_AndRecovers()
        {
            var cfg = CombatAndNoiseConfig.Default();
            var sys = new CoopRaidParticipantSystem();
            CoopRaidParticipantState host = sys.RegisterParticipant(0UL, "Host");
            CoopRaidParticipantState client = sys.RegisterParticipant(1UL, "John");

            // No intent reported yet -> Host does not touch the Client's pool
            sys.TickRemoteLegStamina(0UL, 1.0, cfg);
            Assert.That(client.LegStamina, Is.EqualTo(100f).Within(0.01f));

            // Client sprints for 2s (pose packets every 0.05s keep intent fresh)
            for (int i = 0; i < 40; i++)
            {
                Assert.That(sys.ReportLocomotionIntent(1UL, sprintRequested: true), Is.True);
                sys.TickRemoteLegStamina(0UL, 0.05, cfg);
            }
            Assert.That(client.LegStamina, Is.EqualTo(70f).Within(0.1f), "Host must drain the remote Client's leg stamina.");
            Assert.That(client.IsSprinting, Is.True);
            Assert.That(host.LegStamina, Is.EqualTo(100f).Within(0.01f), "Host participant is mirrored from local combat, never ticked here.");

            // Keep sprinting until empty -> Host ends the sprint
            int guard = 0;
            do
            {
                sys.ReportLocomotionIntent(1UL, true);
                sys.TickRemoteLegStamina(0UL, 0.05, cfg);
            }
            while (client.IsSprinting && guard++ < 200);
            Assert.That(guard, Is.LessThan(200));
            Assert.That(client.IsSprinting, Is.False);
            Assert.That(client.LegStamina, Is.LessThan(cfg.SprintMinStaminaToStart));

            // Stop-sprint packet lost: stale intent must time out and stamina must recover
            for (int i = 0; i < 100; i++)
            {
                sys.TickRemoteLegStamina(0UL, 0.05, cfg);
            }
            Assert.That(client.LegStamina, Is.GreaterThan(50f), "Stale sprint intent must time out so the Client regenerates.");
        }
    }
}
