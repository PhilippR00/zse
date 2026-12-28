using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Core.Simulation.Tests
{
    [TestFixture]
    public sealed class AiNavigationBugfixTests
    {
        [Test]
        public void FloorAwareNavigationRules_RejectsArrivalDirectlyAboveOrBelowNoise_Issue165()
        {
            var upperFloor = new SimVector3(10.0f, 3.2f, 20.0f);
            var lowerFloorNoise = new SimVector3(10.0f, 0.0f, 20.0f);

            // Directly above noise (XZ = 0m, |ΔY| = 3.2m) must NOT count as arrived!
            Assert.That(
                FloorAwareNavigationRules.IsWithinArrival3D(upperFloor, lowerFloorNoise, 1.25f),
                Is.False);

            // Same check going upward from ground floor to upper floor.
            Assert.That(
                FloorAwareNavigationRules.IsWithinArrival3D(lowerFloorNoise, upperFloor, 1.25f),
                Is.False);

            // Same floor within tolerance counts as arrived.
            var sameFloorNear = new SimVector3(10.6f, 0.4f, 20.4f);
            Assert.That(
                FloorAwareNavigationRules.IsWithinArrival3D(sameFloorNear, lowerFloorNoise, 1.25f),
                Is.True);

            // Target-floor NavMesh sampling guard accepts hits on target floor, rejects upper/lower floor hits.
            Assert.That(
                FloorAwareNavigationRules.IsSampledNavPointOnTargetFloor(lowerFloorNoise, new SimVector3(10.2f, 0.1f, 20.1f)),
                Is.True);
            Assert.That(
                FloorAwareNavigationRules.IsSampledNavPointOnTargetFloor(lowerFloorNoise, new SimVector3(10.0f, 3.2f, 20.0f)),
                Is.False);
            Assert.That(
                FloorAwareNavigationRules.IsSampledNavPointOnTargetFloor(upperFloor, new SimVector3(10.0f, 0.0f, 20.0f)),
                Is.False);
        }

        [Test]
        public void FloorAwareNavigationRules_DetectsVerticalDestinationChangeAndExtendsCrossFloorTimeout_Issue165()
        {
            var upperTarget = new SimVector3(401.5f, 19.5f, 390.7f);
            var lowerTargetSameXZ = new SimVector3(401.5f, 16.27f, 390.7f);

            // Identical XZ with 3.23m vertical shift MUST trigger SetDestination repath.
            Assert.That(
                FloorAwareNavigationRules.HasDestinationChanged3D(upperTarget, lowerTargetSameXZ),
                Is.True);

            // Negligible jitter on the same floor does NOT repath.
            Assert.That(
                FloorAwareNavigationRules.HasDestinationChanged3D(lowerTargetSameXZ, new SimVector3(401.6f, 16.35f, 390.8f)),
                Is.False);

            // Cross-floor timeout bonus gives time to walk down/up stairs.
            float sameFloorTimeout = FloorAwareNavigationRules.ComputeFloorAwareInvestigateTimeout(8.0f, lowerTargetSameXZ, new SimVector3(405f, 16.5f, 390f));
            float crossFloorTimeout = FloorAwareNavigationRules.ComputeFloorAwareInvestigateTimeout(8.0f, upperTarget, lowerTargetSameXZ);
            Assert.That(sameFloorTimeout, Is.EqualTo(8.0f).Within(0.001f));
            Assert.That(crossFloorTimeout, Is.GreaterThan(sameFloorTimeout));
        }

        [Test]
        public void NoiseEventBus_Uses3DDistance_AudibleOneFloorApart_RejectsFarVerticalGap_Issue165()
        {
            var bus = new NoiseEventBus();
            var downstairsNoise = new SimVector3(400f, 13.0f, 390f);
            bus.Emit(downstairsNoise, radiusMeters: 12.0f, intensity: 0.85f, NoiseSourceType.FootstepSprint, timestampSeconds: 1.0, tick: 1);

            // One floor higher (|ΔY| = 3.2m, 3D dist = sqrt(16 + 10.24) = 5.12m <= 12m): heard!
            var upstairsZombie = new SimVector3(404f, 16.2f, 390f);
            Assert.That(
                bus.TryFindStrongestAudibleEvent(upstairsZombie, 1.5, 4.0, 1.0f, out NoiseEvent heard),
                Is.True);
            Assert.That(heard.Position.Y, Is.EqualTo(13.0f).Within(0.001f));

            // Far vertically (|ΔY| = 18m > 12m radius even at 0m XZ): NOT heard!
            var skyZombie = new SimVector3(400f, 31.0f, 390f);
            Assert.That(
                bus.TryFindStrongestAudibleEvent(skyZombie, 1.5, 4.0, 1.0f, out _),
                Is.False);
        }

        [Test]
        public void ZombieAgentState_UpstairsKeepsInvestigatingDownstairsNoiseAndPreservesTargetY_Issue165()
        {
            EnemiesConfig cfg = EnemiesConfig.Default();
            var zombie = new EnemyAgentState(enemyId: 16501, config: cfg.Walker, homePosition: new SimVector3(401.5f, 19.5f, 390.7f));
            var bus = new NoiseEventBus();
            var downstairsNoise = new SimVector3(401.5f, 16.27f, 390.7f);
            bus.Emit(downstairsNoise, radiusMeters: 20.0f, intensity: 0.9f, NoiseSourceType.Gunshot, timestampSeconds: 1.0, tick: 1);

            var noTargets = Array.Empty<AiTargetCandidate>();
            // Zombie starts directly ABOVE the noise (same XZ, +3.23m higher).
            EnemyTickDecision first = zombie.TickMultiTarget(
                deltaSeconds: 0.1,
                currentTimeSeconds: 1.2,
                selfPosition: new SimVector3(401.5f, 19.5f, 390.7f),
                selfForwardXZ: new SimVector3(1f, 0f, 0f),
                hostileTargets: noTargets,
                noiseBus: bus);

            Assert.That(first.State, Is.EqualTo(EnemyAiState.InvestigateNoise));
            Assert.That(first.TargetDestination.Y, Is.EqualTo(16.27f).Within(0.01f),
                "TargetDestination.Y must keep the downstairs floor elevation.");

            // Remaining directly above the noise 1s later must STILL investigate (to reach the stairs)!
            EnemyTickDecision second = zombie.TickMultiTarget(
                deltaSeconds: 1.0,
                currentTimeSeconds: 2.2,
                selfPosition: new SimVector3(401.5f, 19.5f, 390.7f),
                selfForwardXZ: new SimVector3(1f, 0f, 0f),
                hostileTargets: noTargets,
                noiseBus: bus);

            Assert.That(second.State, Is.EqualTo(EnemyAiState.InvestigateNoise));
            Assert.That(second.TargetDestination.Y, Is.EqualTo(16.27f).Within(0.01f));

            // Walking onto the lower floor within 1.25m XZ and |ΔY| <= 1.6m completes investigation.
            EnemyTickDecision arrived = zombie.TickMultiTarget(
                deltaSeconds: 0.2,
                currentTimeSeconds: 2.4,
                selfPosition: new SimVector3(401.9f, 16.3f, 390.9f),
                selfForwardXZ: new SimVector3(1f, 0f, 0f),
                hostileTargets: noTargets,
                noiseBus: bus);

            Assert.That(arrived.State, Is.EqualTo(EnemyAiState.IdlePatrol));
        }

        [Test]
        public void RaiderAgentState_DownstairsKeepsInvestigatingUpstairsNoiseAndPreservesTargetY_Issue165()
        {
            EnemiesConfig cfg = EnemiesConfig.Default();
            var raider = new RaiderAgentState(raiderId: 16502, config: cfg.GetRaiderByRole(RaiderRole.Scout), homePosition: new SimVector3(10f, 0f, 10f));
            var bus = new NoiseEventBus();
            var upstairsNoise = new SimVector3(10f, 3.2f, 10f);
            bus.Emit(upstairsNoise, radiusMeters: 18.0f, intensity: 0.8f, NoiseSourceType.FootstepSprint, timestampSeconds: 1.0, tick: 1);

            RaiderTickDecision dec = raider.Tick(
                deltaSeconds: 0.5,
                currentTimeSeconds: 1.5,
                selfPosition: new SimVector3(10f, 0f, 10f),
                selfForwardXZ: new SimVector3(0f, 0f, 1f),
                hostileTargets: new List<AiTargetCandidate>(),
                noiseBus: bus);

            Assert.That(dec.State, Is.EqualTo(RaiderAiState.InvestigateNoise));
            Assert.That(dec.TargetDestination.Y, Is.EqualTo(3.2f).Within(0.01f));
        }

        [Test]
        public void RaiderObstacleWatchdogRules_PreventsTeleportLoopOnNonVehicleProps_PreservesHardRelocation_Issue154()
        {
            // Brushing a fence/wall/outpost prop while moving actively must NEVER trigger warp.
            bool movingBrush = RaiderObstacleWatchdogRules.ShouldRelocateRuntimeObstacle(
                isEnclosedBySameCollider: false,
                isStandingOnObstacleRoof: false,
                isStandingOnExcludedStructure: false,
                overlapsVehicleCollider: false,
                overlapsOtherSolidCollider: true,
                isMovingActively: true,
                consecutiveSolidOverlaps: 5,
                secondsSinceLastRelocation: 99f,
                out int afterMoving);
            Assert.That(movingBrush, Is.False);
            Assert.That(afterMoving, Is.EqualTo(0));

            // Single stationary overlap tick (e.g. pausing near a prop) must NOT teleport immediately.
            bool firstStatic = RaiderObstacleWatchdogRules.ShouldRelocateRuntimeObstacle(
                isEnclosedBySameCollider: false,
                isStandingOnObstacleRoof: false,
                isStandingOnExcludedStructure: false,
                overlapsVehicleCollider: false,
                overlapsOtherSolidCollider: true,
                isMovingActively: false,
                consecutiveSolidOverlaps: 0,
                secondsSinceLastRelocation: 10f,
                out int afterFirst);
            Assert.That(firstStatic, Is.False);
            Assert.That(afterFirst, Is.EqualTo(1));

            // Second consecutive stuck tick still respects anti-loop cooldown (< 3.5s).
            bool cooldownBlocked = RaiderObstacleWatchdogRules.ShouldRelocateRuntimeObstacle(
                isEnclosedBySameCollider: false,
                isStandingOnObstacleRoof: false,
                isStandingOnExcludedStructure: false,
                overlapsVehicleCollider: false,
                overlapsOtherSolidCollider: true,
                isMovingActively: false,
                consecutiveSolidOverlaps: afterFirst,
                secondsSinceLastRelocation: 1.5f,
                out int afterCooldown);
            Assert.That(cooldownBlocked, Is.False);
            Assert.That(afterCooldown, Is.EqualTo(2));

            // Once stuck >= 2 ticks AND cooldown elapsed, allow relocation.
            bool stuckRelocate = RaiderObstacleWatchdogRules.ShouldRelocateRuntimeObstacle(
                isEnclosedBySameCollider: false,
                isStandingOnObstacleRoof: false,
                isStandingOnExcludedStructure: false,
                overlapsVehicleCollider: false,
                overlapsOtherSolidCollider: true,
                isMovingActively: false,
                consecutiveSolidOverlaps: afterFirst,
                secondsSinceLastRelocation: 4.0f,
                out _);
            Assert.That(stuckRelocate, Is.True);

            // Hard obstructions (vehicle, hollow shell, roof island, excluded basin) relocate immediately regardless of cooldown.
            Assert.That(
                RaiderObstacleWatchdogRules.ShouldRelocateRuntimeObstacle(
                    false, false, false, true, false, true, 0, 0f, out _),
                Is.True, "Vehicle overlap must relocate immediately (Issue #109).");
            Assert.That(
                RaiderObstacleWatchdogRules.ShouldRelocateRuntimeObstacle(
                    true, false, false, false, false, true, 0, 0f, out _),
                Is.True, "Enclosed hollow shell must relocate immediately (Issue #109).");
            Assert.That(
                RaiderObstacleWatchdogRules.ShouldRelocateRuntimeObstacle(
                    false, true, false, false, false, true, 0, 0f, out _),
                Is.True, "Elevated roof must relocate immediately (Issue #109).");
            Assert.That(
                RaiderObstacleWatchdogRules.ShouldRelocateRuntimeObstacle(
                    false, false, true, false, false, true, 0, 0f, out _),
                Is.True, "Excluded ClarifierBasin structure must relocate immediately (Issue #164).");
        }
    }
}
