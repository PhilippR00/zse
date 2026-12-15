using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class RaiderSimulationTests
    {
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

            // Deterministic loot drop on raider death uses only valid modern items
            for (int s = 1; s <= 25; s++)
            {
                RaiderLootDropSpec dropF = RaiderLootPlanner.RollDrop(RaiderCombatStyle.FirearmLoud, s);
                RaiderLootDropSpec dropM = RaiderLootPlanner.RollDrop(RaiderCombatStyle.MeleeStealth, s);
                Assert.That(ItemsAndLoadoutsConfig.Default().TryGetItem(dropF.ItemId, out _), Is.True, dropF.ItemId);
                Assert.That(ItemsAndLoadoutsConfig.Default().TryGetItem(dropM.ItemId, out _), Is.True, dropM.ItemId);
            }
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
