using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class EnemyAiTests
    {
        [Test]
        public void WalkerAndRunner_HaveDistinctStatsAndHearingSensitivity()
        {
            var cfg = EnemiesConfig.Default();
            Assert.That(cfg.Walker.MaxHp, Is.GreaterThan(cfg.Runner.MaxHp));
            Assert.That(cfg.Runner.ChaseSpeed, Is.GreaterThan(cfg.Walker.ChaseSpeed * 2f));
            Assert.That(cfg.Runner.HearingMultiplier, Is.GreaterThan(cfg.Walker.HearingMultiplier));
            Assert.That(cfg.Runner.AttackCooldownSeconds, Is.LessThan(cfg.Walker.AttackCooldownSeconds));
        }

        [Test]
        public void LoudGunshot_TriggersInvestigateNoise_WhileQuietMeleeDoesNotAlertDistantZombie()
        {
            var cfg = EnemiesConfig.Default();
            var bus = new NoiseEventBus();
            var walker = new EnemyAgentState(1, cfg.Walker, new SimVector3(18f, 0f, 0f));

            // Quiet melee swing at origin (5.5m radius) -> walker at 18m does NOT hear it
            bus.Emit(SimVector3.Zero, 5.5f, 0.35f, NoiseSourceType.MeleeSwing, timestampSeconds: 1.0, tick: 10);
            EnemyTickDecision quietTick = walker.Tick(
                deltaSeconds: 0.1,
                currentTimeSeconds: 1.1,
                selfPosition: new SimVector3(18f, 0f, 0f),
                selfForwardXZ: new SimVector3(0f, 0f, 1f),
                playerPosition: SimVector3.Zero,
                playerAlive: true,
                hasLineOfSightToPlayer: false,
                noiseBus: bus);

            Assert.That(quietTick.State, Is.EqualTo(EnemyAiState.IdlePatrol));

            // Loud gunshot at origin (32m radius) -> walker hears and investigates!
            bus.Emit(SimVector3.Zero, 32.0f, 1.0f, NoiseSourceType.Gunshot, timestampSeconds: 2.0, tick: 20);
            EnemyTickDecision loudTick = walker.Tick(
                deltaSeconds: 0.1,
                currentTimeSeconds: 2.1,
                selfPosition: new SimVector3(18f, 0f, 0f),
                selfForwardXZ: new SimVector3(0f, 0f, 1f),
                playerPosition: SimVector3.Zero,
                playerAlive: true,
                hasLineOfSightToPlayer: false,
                noiseBus: bus);

            Assert.That(loudTick.State, Is.EqualTo(EnemyAiState.InvestigateNoise));
            Assert.That(loudTick.TargetDestination, Is.EqualTo(SimVector3.Zero));
        }

        [Test]
        public void Runner_HearsDistantGunshotFurtherThanWalker()
        {
            var cfg = EnemiesConfig.Default();
            var bus = new NoiseEventBus();
            var walker = new EnemyAgentState(1, cfg.Walker, new SimVector3(38f, 0f, 0f));
            var runner = new EnemyAgentState(2, cfg.Runner, new SimVector3(38f, 0f, 0f));

            // 32m gunshot: Walker effective radius = 32m (miss at 38m); Runner = 32 * 1.35 = 43.2m (hears!)
            bus.Emit(SimVector3.Zero, 32.0f, 1.0f, NoiseSourceType.Gunshot, timestampSeconds: 5.0, tick: 50);

            EnemyTickDecision wDec = walker.Tick(0.1, 5.1, new SimVector3(38f, 0f, 0f), new SimVector3(0, 0, 1), SimVector3.Zero, true, false, bus);
            EnemyTickDecision rDec = runner.Tick(0.1, 5.1, new SimVector3(38f, 0f, 0f), new SimVector3(0, 0, 1), SimVector3.Zero, true, false, bus);

            Assert.That(wDec.State, Is.EqualTo(EnemyAiState.IdlePatrol));
            Assert.That(rDec.State, Is.EqualTo(EnemyAiState.InvestigateNoise));
        }

        [Test]
        public void SightDetection_TransitionsToChase_ThenAttackWithCooldown_AndStopsOnDeath()
        {
            var cfg = EnemiesConfig.Default();
            var runner = new EnemyAgentState(10, cfg.Runner, new SimVector3(0f, 0f, 10f));
            var bus = new NoiseEventBus();

            // Player 8m in front with line of sight -> Chase
            EnemyTickDecision chase = runner.Tick(
                0.1, 1.0,
                selfPosition: new SimVector3(0f, 0f, 8f),
                selfForwardXZ: new SimVector3(0f, 0f, -1f),
                playerPosition: SimVector3.Zero,
                playerAlive: true,
                hasLineOfSightToPlayer: true,
                noiseBus: bus);
            Assert.That(chase.State, Is.EqualTo(EnemyAiState.Chase));
            Assert.That(chase.ShouldAttackPlayer, Is.False);

            // Player within attack range -> first bite fires immediately
            EnemyTickDecision bite1 = runner.Tick(
                0.1, 2.0,
                selfPosition: new SimVector3(0f, 0f, 1.2f),
                selfForwardXZ: new SimVector3(0f, 0f, -1f),
                playerPosition: SimVector3.Zero,
                playerAlive: true,
                hasLineOfSightToPlayer: true,
                noiseBus: bus);
            Assert.That(bite1.State, Is.EqualTo(EnemyAiState.Attack));
            Assert.That(bite1.ShouldAttackPlayer, Is.True);
            Assert.That(bite1.AttackDamage, Is.EqualTo(cfg.Runner.AttackDamage));
            Assert.That(bite1.InfectionChance, Is.GreaterThan(0f));

            // Cooldown blocks immediate second bite
            EnemyTickDecision blockedBite = runner.Tick(
                0.2, 2.2,
                selfPosition: new SimVector3(0f, 0f, 1.2f),
                selfForwardXZ: new SimVector3(0f, 0f, -1f),
                playerPosition: SimVector3.Zero,
                playerAlive: true,
                hasLineOfSightToPlayer: true,
                noiseBus: bus);
            Assert.That(blockedBite.State, Is.EqualTo(EnemyAiState.Attack));
            Assert.That(blockedBite.ShouldAttackPlayer, Is.False);

            // Lethal damage kills zombie permanently
            Assert.That(runner.ApplyDamage(30, SimVector3.Zero), Is.False);
            Assert.That(runner.IsDead, Is.False);
            Assert.That(runner.ApplyDamage(30, SimVector3.Zero), Is.True);
            Assert.That(runner.IsDead, Is.True);
            Assert.That(runner.State, Is.EqualTo(EnemyAiState.Dead));

            EnemyTickDecision deadTick = runner.Tick(1.0, 5.0, new SimVector3(0f, 0f, 1.2f), new SimVector3(0f, 0f, -1f), SimVector3.Zero, true, true, bus);
            Assert.That(deadTick.State, Is.EqualTo(EnemyAiState.Dead));
            Assert.That(deadTick.ShouldAttackPlayer, Is.False);
        }

        [Test]
        public void TakingDamageFromBehind_AlertsZombieToChaseAttacker()
        {
            var walker = new EnemyAgentState(5, EnemiesConfig.Default().Walker, new SimVector3(10f, 0f, 10f));
            Assert.That(walker.State, Is.EqualTo(EnemyAiState.IdlePatrol));

            bool killed = walker.ApplyDamage(34, new SimVector3(0f, 0f, 0f));
            Assert.That(killed, Is.False);
            Assert.That(walker.State, Is.EqualTo(EnemyAiState.Chase));
            Assert.That(walker.CurrentTargetPosition, Is.EqualTo(new SimVector3(0f, 0f, 0f)));
        }
    }
}
