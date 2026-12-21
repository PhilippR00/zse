using System;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class EnemyAttackOcclusionAndVerticalityTests
    {
        [Test]
        public void ZombieMelee_BlocksAttackWhenTargetExceedsVerticalReach_AndAllowsSlopeReach()
        {
            var cfg = EnemiesConfig.Default();
            var bus = new NoiseEventBus();
            var selfPos = new SimVector3(10f, 0f, 10f);
            var forward = new SimVector3(0f, 0f, 1f);

            // One floor above (+3.5m) inside horizontal attack range -> chases, does NOT attack
            var upperFloorZombie = new EnemyAgentState(7301, cfg.Walker, selfPos);
            var upperPlayer = new SimVector3(10f, 3.5f, 11.0f);
            EnemyTickDecision upperDec = upperFloorZombie.Tick(0.1, 0.1, selfPos, forward, upperPlayer, true, true, bus);
            Assert.That(upperDec.State, Is.EqualTo(EnemyAiState.Chase));
            Assert.That(upperDec.ShouldAttackPlayer, Is.False);
            Assert.That(upperDec.AttackDamage, Is.EqualTo(0));

            // One floor below / underground (-3.5m and -1.86m) -> does NOT attack
            var underZombie = new EnemyAgentState(7302, cfg.Walker, selfPos);
            var underPlayer = new SimVector3(10f, -3.5f, 10.8f);
            EnemyTickDecision underDec = underZombie.Tick(0.1, 0.1, selfPos, forward, underPlayer, true, true, bus);
            Assert.That(underDec.ShouldAttackPlayer, Is.False);

            var edgeZombie = new EnemyAgentState(7303, cfg.Walker, selfPos);
            var justOutOfReach = new SimVector3(10f, EnemyAgentState.MaxMeleeVerticalDeltaMeters + 0.05f, 11.0f);
            EnemyTickDecision edgeDec = edgeZombie.Tick(0.1, 0.1, selfPos, forward, justOutOfReach, true, true, bus);
            Assert.That(edgeDec.ShouldAttackPlayer, Is.False);

            // Stairs / slope (+1.5m and exact boundary -1.85m) -> allowed
            var slopeZombie = new EnemyAgentState(7304, cfg.Walker, selfPos);
            var slopePlayer = new SimVector3(10f, 1.5f, 11.0f);
            EnemyTickDecision slopeDec = slopeZombie.Tick(0.1, 0.1, selfPos, forward, slopePlayer, true, true, bus);
            Assert.That(slopeDec.State, Is.EqualTo(EnemyAiState.Attack));
            Assert.That(slopeDec.ShouldAttackPlayer, Is.True);
            Assert.That(slopeDec.AttackDamage, Is.EqualTo(cfg.Walker.AttackDamage));

            var exactBoundZombie = new EnemyAgentState(7305, cfg.Walker, selfPos);
            var exactBoundPlayer = new SimVector3(10f, -EnemyAgentState.MaxMeleeVerticalDeltaMeters, 11.0f);
            EnemyTickDecision exactDec = exactBoundZombie.Tick(0.1, 0.1, selfPos, forward, exactBoundPlayer, true, true, bus);
            Assert.That(exactDec.ShouldAttackPlayer, Is.True);

            // Non-finite vertical delta must never deal phantom melee damage
            var nanZombie = new EnemyAgentState(7306, cfg.Walker, selfPos);
            var nanPlayer = new SimVector3(10f, float.NaN, 11.0f);
            EnemyTickDecision nanDec = nanZombie.Tick(0.1, 0.1, selfPos, forward, nanPlayer, true, true, bus);
            Assert.That(nanDec.ShouldAttackPlayer, Is.False);
        }

        [Test]
        public void BruiserCharge_BlocksImpactAcrossFloors_AndImpactsWithinVerticalReach()
        {
            var cfg = EnemiesConfig.Default();
            var bus = new NoiseEventBus();
            var bruiserPos = SimVector3.Zero;
            var forward = new SimVector3(0f, 0f, 1f);
            var farPlayer = new SimVector3(0f, 0f, 10f);

            // Advance Bruiser into active charge phase
            var bruiser = new EnemyAgentState(7310, cfg.Bruiser, bruiserPos);
            EnemyTickDecision windup = bruiser.Tick(0.1, 0.1, bruiserPos, forward, farPlayer, true, true, bus);
            Assert.That(windup.SpecialPhase, Is.EqualTo(EnemySpecialPhase.BruiserChargeWindup));
            EnemyTickDecision charging = bruiser.Tick(0.8, 0.9, bruiserPos, forward, farPlayer, true, true, bus);
            Assert.That(charging.SpecialPhase, Is.EqualTo(EnemySpecialPhase.BruiserCharging));

            // Passing directly underneath player on floor +3.5m -> must NOT impact
            var upperFloorPlayer = new SimVector3(0f, 3.5f, 9.0f);
            EnemyTickDecision blockedImpact = bruiser.Tick(0.1, 1.0, new SimVector3(0f, 0f, 8.2f), forward, upperFloorPlayer, true, true, bus);
            Assert.That(blockedImpact.ShouldAttackPlayer, Is.False);
            Assert.That(blockedImpact.AttackDamage, Is.EqualTo(0));
            Assert.That(bruiser.ActiveSpecialPhase, Is.EqualTo(EnemySpecialPhase.BruiserCharging));

            // Player within vertical reach (+1.2m) -> impacts cleanly
            var sameStairPlayer = new SimVector3(0f, 1.2f, 9.0f);
            EnemyTickDecision validImpact = bruiser.Tick(0.1, 1.1, new SimVector3(0f, 0f, 8.2f), forward, sameStairPlayer, true, true, bus);
            Assert.That(validImpact.ShouldAttackPlayer, Is.True);
            Assert.That(validImpact.AttackDamage, Is.EqualTo(cfg.Bruiser.AttackDamage));
            Assert.That(bruiser.ActiveSpecialPhase, Is.EqualTo(EnemySpecialPhase.BruiserChargeRecovery));
        }

        [Test]
        public void RaiderMelee_BlocksAttackAcrossFloors_WhileRaiderFirearm_AllowsElevatedRangedShots()
        {
            var cfg = EnemiesConfig.Default();
            var bus = new NoiseEventBus();
            var raiderPos = new SimVector3(0f, 0f, 0f);
            var forward = new SimVector3(0f, 0f, 1f);

            // Melee raider blocked across floors (+3.5m and -2.2m)
            var meleeRaider = new RaiderAgentState(7320, cfg.RaiderMelee, raiderPos);
            var upperTarget = new[]
            {
                new AiTargetCandidate(0, CombatFaction.Player, new SimVector3(0f, 3.5f, 1.2f), true, true)
            };
            RaiderTickDecision blockedUp = meleeRaider.Tick(0.1, 0.1, raiderPos, forward, upperTarget, bus);
            Assert.That(blockedUp.ShouldAttackPlayer, Is.False);
            Assert.That(blockedUp.AttackDamage, Is.EqualTo(0));

            var lowerTarget = new[]
            {
                new AiTargetCandidate(0, CombatFaction.Player, new SimVector3(0f, -2.2f, 1.2f), true, true)
            };
            RaiderTickDecision blockedDown = meleeRaider.Tick(0.1, 0.2, raiderPos, forward, lowerTarget, bus);
            Assert.That(blockedDown.ShouldAttackPlayer, Is.False);

            // Melee raider hits when within vertical reach (+1.5m)
            var stairTarget = new[]
            {
                new AiTargetCandidate(0, CombatFaction.Player, new SimVector3(0f, 1.5f, 1.2f), true, true)
            };
            RaiderTickDecision allowedMelee = meleeRaider.Tick(0.1, 0.3, raiderPos, forward, stairTarget, bus);
            Assert.That(allowedMelee.ShouldAttackPlayer, Is.True);
            Assert.That(allowedMelee.AttackDamage, Is.EqualTo(cfg.RaiderMelee.AttackDamage));

            // Ranged firearm raider MUST still shoot an elevated visible target (+4.0m) when LOS is clear
            var firearmRaider = new RaiderAgentState(7321, cfg.RaiderFirearm, raiderPos);
            var balconyTarget = new[]
            {
                new AiTargetCandidate(0, CombatFaction.Player, new SimVector3(0f, 4.0f, 12.0f), true, true)
            };
            RaiderTickDecision rangedDec = firearmRaider.Tick(0.1, 0.1, raiderPos, forward, balconyTarget, bus);
            Assert.That(rangedDec.ShouldAttackPlayer, Is.True);
            Assert.That(rangedDec.IsRangedShot, Is.True);
            Assert.That(rangedDec.AttackDamage, Is.EqualTo(cfg.RaiderFirearm.AttackDamage));
        }

        [Test]
        public void RaiderMelee_RejectsNonFiniteVerticalDelta()
        {
            var cfg = EnemiesConfig.Default();
            var bus = new NoiseEventBus();
            var raiderPos = SimVector3.Zero;
            var forward = new SimVector3(0f, 0f, 1f);

            var meleeRaider = new RaiderAgentState(7322, cfg.RaiderMelee, raiderPos);
            var badTarget = new[]
            {
                new AiTargetCandidate(0, CombatFaction.Player, new SimVector3(0f, float.PositiveInfinity, 1.0f), true, true)
            };
            RaiderTickDecision dec = meleeRaider.Tick(0.1, 0.1, raiderPos, forward, badTarget, bus);
            Assert.That(dec.ShouldAttackPlayer, Is.False);
            Assert.That(dec.AttackDamage, Is.EqualTo(0));
        }
    }
}
