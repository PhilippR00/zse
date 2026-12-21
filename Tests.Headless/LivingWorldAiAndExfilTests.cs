using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class LivingWorldAiAndExfilTests
    {
        private static string GetDataPath(string fileName)
        {
            string repoRoot = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", ".."));
            return Path.Combine(repoRoot, "Assets", "_Project", "Data", fileName);
        }

        private static SimVector3 StepToward(SimVector3 current, SimVector3 target, float speed, float dt)
        {
            SimVector3 delta = new SimVector3(target.X - current.X, 0f, target.Z - current.Z);
            float dist = SimVector3.DistanceXZ(current, target);
            float maxStep = speed * dt;
            if (dist <= maxStep || dist < 1e-5f)
            {
                return new SimVector3(target.X, current.Y, target.Z);
            }

            SimVector3 dir = delta.NormalizedXZ();
            return new SimVector3(current.X + dir.X * maxStep, current.Y, current.Z + dir.Z * maxStep);
        }

        [Test]
        public void ZombieFreeRoam_LeavesHomePosition_StaysWithin125m_AlternatesMoveAndPause_AndIsDeterministic()
        {
            var cfg = EnemiesConfig.Default();
            var bus = new NoiseEventBus();
            var home = new SimVector3(250f, 0f, 250f);

            var walkerA = new EnemyAgentState(17, cfg.Walker, home);
            var walkerB = new EnemyAgentState(17, cfg.Walker, home);
            var walkerOther = new EnemyAgentState(18, cfg.Walker, home);

            SimVector3 posA = home;
            SimVector3 posB = home;
            SimVector3 posOther = home;

            float maxDistFromHome = 0f;
            bool sawMoving = false;
            bool sawPaused = false;
            float currentPauseDuration = 0f;
            float observedPauseMin = float.MaxValue;
            float observedPauseMax = 0f;

            const float dt = 0.25f;
            for (int step = 0; step < 1200; step++)
            {
                double t = step * dt;
                EnemyTickDecision decA = walkerA.Tick(dt, t, posA, new SimVector3(0f, 0f, 1f), new SimVector3(900f, 0f, 900f), true, false, bus);
                EnemyTickDecision decB = walkerB.Tick(dt, t, posB, new SimVector3(0f, 0f, 1f), new SimVector3(900f, 0f, 900f), true, false, bus);
                EnemyTickDecision decOther = walkerOther.Tick(dt, t, posOther, new SimVector3(0f, 0f, 1f), new SimVector3(900f, 0f, 900f), true, false, bus);

                Assert.That(decA.State, Is.EqualTo(EnemyAiState.IdlePatrol));
                Assert.That(decA.TargetDestination, Is.EqualTo(decB.TargetDestination), "Same EnemyId must roam deterministically.");
                Assert.That(decA.IsRoamingPaused, Is.EqualTo(decB.IsRoamingPaused));

                if (decA.IsRoamingPaused)
                {
                    sawPaused = true;
                    currentPauseDuration += dt;
                    Assert.That(decA.DesiredMoveSpeed, Is.EqualTo(0f));
                    Assert.That(decA.TargetDestination, Is.EqualTo(posA));
                    Assert.That(SimVector3.DistanceXZ(decA.AmbientLookTarget, posA), Is.GreaterThan(1.0f));
                }
                else
                {
                    if (currentPauseDuration > 0f)
                    {
                        observedPauseMin = Math.Min(observedPauseMin, currentPauseDuration);
                        observedPauseMax = Math.Max(observedPauseMax, currentPauseDuration);
                        currentPauseDuration = 0f;
                    }

                    sawMoving = true;
                    Assert.That(decA.DesiredMoveSpeed, Is.EqualTo(cfg.Walker.PatrolSpeed));
                    posA = StepToward(posA, decA.TargetDestination, decA.DesiredMoveSpeed, dt);
                    posB = StepToward(posB, decB.TargetDestination, decB.DesiredMoveSpeed, dt);
                }

                if (!decOther.IsRoamingPaused)
                {
                    posOther = StepToward(posOther, decOther.TargetDestination, decOther.DesiredMoveSpeed, dt);
                }

                float dist = SimVector3.DistanceXZ(posA, home);
                maxDistFromHome = Math.Max(maxDistFromHome, dist);
                Assert.That(dist, Is.LessThanOrEqualTo(walkerA.RoamConfig.RoamRadiusMeters + 0.5f));
            }

            Assert.That(sawMoving, Is.True);
            Assert.That(sawPaused, Is.True);
            Assert.That(maxDistFromHome, Is.GreaterThan(15.0f), "Zombie must leave its static HomePosition.");
            Assert.That(observedPauseMin, Is.GreaterThanOrEqualTo(2.75f));
            Assert.That(observedPauseMax, Is.LessThanOrEqualTo(9.5f));
            Assert.That(SimVector3.DistanceXZ(posA, posOther), Is.GreaterThan(2.0f), "Different EnemyIds must take distinct roam paths.");
        }

        [Test]
        public void RaiderFreeRoam_MovesWithinBounds_AlternatesPause_AndReanchorsAfterAlert()
        {
            var cfg = EnemiesConfig.Default();
            var bus = new NoiseEventBus();
            var home = new SimVector3(20f, 0f, 20f);
            var raider = new RaiderAgentState(42, cfg.RaiderFirearm, home);
            raider.ConfigureRoaming(new RoamBehaviorConfig(
                enabled: true,
                roamRadiusMeters: 140f,
                minStepMeters: 12f,
                maxStepMeters: 34f,
                minPauseSeconds: 3.0f,
                maxPauseSeconds: 9.0f,
                reanchorAfterAlert: true));
            raider.SetWorldBounds(10f, 120f);

            SimVector3 pos = home;
            bool sawPaused = false;
            bool sawMoving = false;
            const float dt = 0.25f;

            for (int i = 0; i < 400; i++)
            {
                RaiderTickDecision dec = raider.Tick(dt, i * dt, pos, new SimVector3(0f, 0f, 1f), Array.Empty<AiTargetCandidate>(), bus);
                Assert.That(dec.State, Is.EqualTo(RaiderAiState.Patrol));
                Assert.That(dec.TargetDestination.X, Is.InRange(10f, 120f));
                Assert.That(dec.TargetDestination.Z, Is.InRange(10f, 120f));

                if (dec.IsRoamingPaused)
                {
                    sawPaused = true;
                    Assert.That(dec.DesiredMoveSpeed, Is.EqualTo(0f));
                    Assert.That(dec.TargetDestination, Is.EqualTo(pos));
                }
                else
                {
                    sawMoving = true;
                    Assert.That(dec.DesiredMoveSpeed, Is.EqualTo(cfg.RaiderFirearm.PatrolSpeed));
                    pos = StepToward(pos, dec.TargetDestination, dec.DesiredMoveSpeed, dt);
                }
            }

            Assert.That(sawMoving, Is.True);
            Assert.That(sawPaused, Is.True);
            Assert.That(SimVector3.DistanceXZ(pos, home), Is.GreaterThan(10f));

            // Alert via gunshot far away at (105, 0, 105), arrive there, verify anchor re-anchors instead of returning home.
            var soundPos = new SimVector3(105f, 0f, 105f);
            bus.Emit(soundPos, 150f, 1.0f, NoiseSourceType.Gunshot, timestampSeconds: 120.0, tick: 500, CombatFaction.Player, 0);
            RaiderTickDecision hearDec = raider.Tick(0.2, 120.1, pos, new SimVector3(0f, 0f, 1f), Array.Empty<AiTargetCandidate>(), bus);
            Assert.That(hearDec.State, Is.EqualTo(RaiderAiState.InvestigateNoise));

            RaiderTickDecision arriveDec = raider.Tick(0.2, 121.0, soundPos, new SimVector3(0f, 0f, 1f), Array.Empty<AiTargetCandidate>(), bus);
            Assert.That(arriveDec.State, Is.EqualTo(RaiderAiState.Patrol));
            Assert.That(SimVector3.DistanceXZ(raider.RoamAnchorPosition, soundPos), Is.LessThan(0.01f));
            Assert.That(SimVector3.DistanceXZ(arriveDec.TargetDestination, home), Is.GreaterThan(50f));
        }

        [Test]
        public void ZombieReanchorAfterAlert_UnreachableReroll_StagnationTimeout_AndHordeMarchTarget()
        {
            var cfg = EnemiesConfig.Default();
            var bus = new NoiseEventBus();
            var home = new SimVector3(100f, 0f, 100f);
            var zombie = new EnemyAgentState(9, cfg.Walker, home);
            zombie.SetWorldBounds(20f, 220f);

            // 1) Initial roam waypoint & OverrideCurrentRoamWaypoint
            EnemyTickDecision first = zombie.Tick(0.2, 0.2, home, new SimVector3(0f, 0f, 1f), new SimVector3(900f, 0f, 900f), true, false, bus);
            Assert.That(first.State, Is.EqualTo(EnemyAiState.IdlePatrol));
            Assert.That(first.IsRoamingPaused, Is.False);

            var snapped = new SimVector3(130f, 0f, 110f);
            zombie.OverrideCurrentRoamWaypoint(snapped);
            Assert.That(zombie.CurrentRoamWaypoint, Is.EqualTo(snapped));

            // 2) NotifyRoamWaypointUnreachable rolls a brand-new waypoint on next tick immediately
            zombie.NotifyRoamWaypointUnreachable();
            EnemyTickDecision rerolled = zombie.Tick(0.2, 0.4, home, new SimVector3(0f, 0f, 1f), new SimVector3(900f, 0f, 900f), true, false, bus);
            Assert.That(rerolled.IsRoamingPaused, Is.False);
            Assert.That(rerolled.TargetDestination, Is.Not.EqualTo(snapped));
            Assert.That(rerolled.TargetDestination.X, Is.InRange(20f, 220f));
            Assert.That(rerolled.TargetDestination.Z, Is.InRange(20f, 220f));

            // 3) Stagnation (~18s with fixed position) transitions into pause
            bool enteredStagnationPause = false;
            for (int i = 1; i <= 100; i++)
            {
                EnemyTickDecision dec = zombie.Tick(0.25, 0.4 + i * 0.25, home, new SimVector3(0f, 0f, 1f), new SimVector3(900f, 0f, 900f), true, false, bus);
                if (dec.IsRoamingPaused)
                {
                    enteredStagnationPause = true;
                    break;
                }
            }

            Assert.That(enteredStagnationPause, Is.True, "Stuck zombie must pause after ~18s stagnation timeout and pick a new waypoint.");

            // 4) Re-anchor after InvestigateNoise ends
            var alertPos = new SimVector3(195f, 0f, 185f);
            bus.Emit(alertPos, 180f, 1.0f, NoiseSourceType.Gunshot, timestampSeconds: 40.0, tick: 40);
            EnemyTickDecision inv = zombie.Tick(0.1, 40.1, home, new SimVector3(0f, 0f, 1f), new SimVector3(900f, 0f, 900f), true, false, bus);
            Assert.That(inv.State, Is.EqualTo(EnemyAiState.InvestigateNoise));

            EnemyTickDecision postAlert = zombie.Tick(0.1, 41.0, alertPos, new SimVector3(0f, 0f, 1f), new SimVector3(900f, 0f, 900f), true, false, bus);
            Assert.That(postAlert.State, Is.EqualTo(EnemyAiState.IdlePatrol));
            Assert.That(SimVector3.DistanceXZ(zombie.RoamAnchorPosition, alertPos), Is.LessThan(0.01f));

            // 5) Horde march target guides IdlePatrol loosely around rally point, interrupted immediately by sight
            var rally = new SimVector3(60f, 0f, 60f);
            zombie.SetHordeMarchTarget(rally);
            EnemyTickDecision march = zombie.Tick(0.2, 42.0, alertPos, new SimVector3(0f, 0f, 1f), new SimVector3(900f, 0f, 900f), true, false, bus);
            Assert.That(march.State, Is.EqualTo(EnemyAiState.IdlePatrol));
            Assert.That(march.DesiredMoveSpeed, Is.EqualTo(cfg.Walker.PatrolSpeed));
            Assert.That(SimVector3.DistanceXZ(march.TargetDestination, rally), Is.InRange(1.5f, 8.5f));

            // Sight interrupts horde march immediately
            var playerPos = new SimVector3(66f, 0f, 60f);
            EnemyTickDecision spotted = zombie.Tick(0.1, 42.1, rally, new SimVector3(1f, 0f, 0f), playerPos, true, true, bus);
            Assert.That(spotted.State, Is.EqualTo(EnemyAiState.Chase));
            Assert.That(spotted.TargetDestination, Is.EqualTo(playerPos));

            // Clearing horde march restores free-roam anchored at last position
            zombie.ClearHordeMarchTarget();
            EnemyTickDecision resumed = zombie.Tick(0.2, 49.0, new SimVector3(65f, 0f, 60f), new SimVector3(1f, 0f, 0f), playerPos, false, false, bus);
            Assert.That(resumed.State, Is.EqualTo(EnemyAiState.IdlePatrol));
        }

        [Test]
        public void HerdingPull_FiresEnteredChaseOnceOnAggro_AndPreventsInfiniteCascade()
        {
            var cfg = EnemiesConfig.Default();
            var bus = new NoiseEventBus();
            var leader = new EnemyAgentState(1, cfg.Walker, new SimVector3(0f, 0f, 10f));
            var neighbor = new EnemyAgentState(2, cfg.Walker, new SimVector3(4f, 0f, 10f));
            var playerPos = SimVector3.Zero;

            // Leader spots player -> EnteredChaseThisTick is TRUE on first transition tick only
            EnemyTickDecision leaderAggro = leader.Tick(0.1, 1.0, new SimVector3(0f, 0f, 8f), new SimVector3(0f, 0f, -1f), playerPos, true, true, bus);
            Assert.That(leaderAggro.State, Is.EqualTo(EnemyAiState.Chase));
            Assert.That(leaderAggro.EnteredChaseThisTick, Is.True);

            EnemyTickDecision leaderContinue = leader.Tick(0.1, 1.1, new SimVector3(0f, 0f, 7.8f), new SimVector3(0f, 0f, -1f), playerPos, true, true, bus);
            Assert.That(leaderContinue.State, Is.EqualTo(EnemyAiState.Chase));
            Assert.That(leaderContinue.EnteredChaseThisTick, Is.False);

            // Neighbor pulled via herding -> transitions immediately to Chase, second pull rejected, no EnteredChaseThisTick spam
            Assert.That(neighbor.ReceiveHerdingPull(playerPos, graceSecondsMultiplier: 0.75f), Is.True);
            Assert.That(neighbor.State, Is.EqualTo(EnemyAiState.Chase));
            Assert.That(neighbor.ReceiveHerdingPull(playerPos, graceSecondsMultiplier: 0.75f), Is.False);

            EnemyTickDecision neighborNoLos = neighbor.Tick(0.1, 1.1, new SimVector3(4f, 0f, 10f), new SimVector3(1f, 0f, 0f), playerPos, true, false, bus);
            Assert.That(neighborNoLos.State, Is.EqualTo(EnemyAiState.Chase));
            Assert.That(neighborNoLos.TargetDestination, Is.EqualTo(playerPos));
            Assert.That(neighborNoLos.EnteredChaseThisTick, Is.False);

            // Even if neighbor immediately gets LOS on the next tick, it must NOT re-emit EnteredChaseThisTick
            EnemyTickDecision neighborSees = neighbor.Tick(0.1, 1.2, new SimVector3(4f, 0f, 8f), new SimVector3(-0.4f, 0f, -0.9f), playerPos, true, true, bus);
            Assert.That(neighborSees.State, Is.EqualTo(EnemyAiState.Chase));
            Assert.That(neighborSees.EnteredChaseThisTick, Is.False);

            // Dead zombie ignores herding pull
            neighbor.ApplyDamage(999, playerPos);
            Assert.That(neighbor.ReceiveHerdingPull(playerPos), Is.False);
        }

        [Test]
        public void ExtractionJson_Loads20sAnd130mAlarm_Fires8Pulses_AndConsumesSurgeWavesWithResetOnCancel()
        {
            string path = GetDataPath("extraction.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");
            var jsonOptions = new JsonSerializerOptions { IncludeFields = true, PropertyNameCaseInsensitive = false };
            var data = JsonSerializer.Deserialize<ExtractionConfigData>(File.ReadAllText(path), jsonOptions);
            Assert.That(data, Is.Not.Null);

            var cfg = ExtractionConfig.FromData(data);
            Assert.That(cfg.QuietExtraction.CountdownSeconds, Is.EqualTo(8.0));
            Assert.That(cfg.QuietExtraction.AlarmNoiseRadiusMeters, Is.EqualTo(0.0f));
            Assert.That(cfg.LoudExtraction.CountdownSeconds, Is.EqualTo(20.0));
            Assert.That(cfg.LoudExtraction.AlarmNoiseRadiusMeters, Is.EqualTo(130.0f));
            Assert.That(cfg.LoudExtraction.AlarmPulseIntervalSeconds, Is.EqualTo(2.5));

            var defaultCfg = ExtractionConfig.Default();
            Assert.That(defaultCfg.LoudExtraction.CountdownSeconds, Is.EqualTo(20.0));
            Assert.That(defaultCfg.LoudExtraction.AlarmNoiseRadiusMeters, Is.EqualTo(130.0f));

            var exfil = new RaidExtractionState(cfg);
            var bus = new NoiseEventBus();
            var zonePos = new SimVector3(100f, 0f, 100f);
            double[] surgeTimes = { 2.0, 8.0, 14.0 };
            var consumedWaves = new List<int>();

            // Quiet extraction never triggers loud surge waves
            exfil.Tick(0.5, ExtractionZoneType.QuietEdge, zonePos, bus, 0.5);
            exfil.Tick(3.0, ExtractionZoneType.QuietEdge, zonePos, bus, 3.5);
            Assert.That(exfil.TryConsumeLoudSurgeTrigger(surgeTimes, out int quietWave), Is.False);
            Assert.That(quietWave, Is.EqualTo(-1));
            exfil.CancelExtraction();

            // Partial loud extraction triggers wave 0, then abort resets cleanly
            exfil.Tick(0.1, ExtractionZoneType.LoudEarly, zonePos, bus, 10.0);
            exfil.Tick(2.2, ExtractionZoneType.LoudEarly, zonePos, bus, 12.2);
            Assert.That(exfil.TryConsumeLoudSurgeTrigger(surgeTimes, out int abortedWave0), Is.True);
            Assert.That(abortedWave0, Is.EqualTo(0));
            Assert.That(exfil.TryConsumeLoudSurgeTrigger(surgeTimes, out _), Is.False);
            Assert.That(exfil.LoudSurgeWavesTriggered, Is.EqualTo(1));

            exfil.CancelExtraction();
            Assert.That(exfil.LoudSurgeWavesTriggered, Is.EqualTo(0));

            // Full 20s loud extraction with clean 0.1s ticks emits 8 pulses at 130m and waves 0, 1, 2 exactly once each
            int pulsesBeforeFullAttempt = exfil.AlarmPulsesEmitted;
            bus = new NoiseEventBus();
            RaidTimerUpdateResult result = RaidTimerUpdateResult.Running;
            for (int tick = 0; tick < 210 && result == RaidTimerUpdateResult.Running; tick++)
            {
                result = exfil.Tick(0.1, ExtractionZoneType.LoudEarly, zonePos, bus, 20.0 + tick * 0.1);
                while (exfil.TryConsumeLoudSurgeTrigger(surgeTimes, out int waveIdx))
                {
                    consumedWaves.Add(waveIdx);
                }
            }

            Assert.That(result, Is.EqualTo(RaidTimerUpdateResult.Extracted));
            Assert.That(exfil.AlarmPulsesEmitted - pulsesBeforeFullAttempt, Is.EqualTo(8));
            Assert.That(bus.EventCount, Is.EqualTo(8));
            Assert.That(bus.TryGetLatest(out NoiseEvent latestAlarm), Is.True);
            Assert.That(latestAlarm.SourceType, Is.EqualTo(NoiseSourceType.LoudExtractionAlarm));
            Assert.That(latestAlarm.RadiusMeters, Is.EqualTo(130.0f));
            Assert.That(consumedWaves, Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(exfil.LoudSurgeWavesTriggered, Is.EqualTo(3));
        }
    }
}
