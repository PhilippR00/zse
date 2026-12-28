using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Core.Simulation.Tests
{
    [TestFixture]
    public sealed class RaiderIssue207Tests
    {
        [Test]
        public void OutpostDressing_UsesOrientedRectangularHalfExtents_NeverInsideWalls_Issue207()
        {
            // Simulate arch_doppelhaus (16x10m) where local Z is the long axis (halfX=5, halfZ=8)
            var rectBuilding = new OutpostBuildingCandidate(
                "res_rect_test",
                new SimVector3(100f, 0f, 200f),
                footprintAreaSqM: 160f,
                yawDegrees: 0f,
                isMainPoi: false,
                groundFloorSpawnPoints: null,
                footprintHalfWidthX: 5.0f,
                footprintHalfDepthZ: 8.0f);

            List<OutpostDressingPropSpec> props = RaiderOutpostPlanner.BuildDressingProps(rectBuilding, raidSeed: 42);
            Assert.That(props.Count, Is.GreaterThanOrEqualTo(7));

            for (int i = 0; i < props.Count; i++)
            {
                OutpostDressingPropSpec p = props[i];
                if (p.IsLootChest)
                {
                    continue;
                }

                // Every exterior prop/tripwire must sit strictly outside the 5x8 half-extent box (by >= 0.75m).
                float absX = Math.Abs(p.LocalOffset.X);
                float absZ = Math.Abs(p.LocalOffset.Z);
                bool outside = absX >= 5.75f || absZ >= 8.75f;
                Assert.That(outside, Is.True,
                    $"Prop '{p.PropId}' localOffset=({p.LocalOffset.X:F2},{p.LocalOffset.Z:F2}) landed too close to / inside 5x8m walls!");
            }
        }

        [Test]
        public void RaiderOutpostSpawnRules_OutpostRoamConfig_StaysTightAndBounded_Issue207()
        {
            RoamBehaviorConfig cfg = RaiderOutpostSpawnRules.ComputeOutpostRoamConfig(600f);
            Assert.That(cfg.Enabled, Is.True);
            Assert.That(cfg.RoamRadiusMeters, Is.EqualTo(24.0f).Within(0.01f));
            Assert.That(cfg.RoamRadiusMeters, Is.LessThan(30.0f), "Outpost roam must stay tight (never 125m outdoor roam).");
            Assert.That(cfg.MaxStepMeters, Is.LessThanOrEqualTo(14.0f));
            Assert.That(cfg.WorldMinBoundMeters, Is.EqualTo(18.0f).Within(0.01f));
            Assert.That(cfg.WorldMaxBoundMeters, Is.EqualTo(582.0f).Within(0.01f));
        }

        [Test]
        public void RaiderOutpostSpawnRules_GuardRingCandidates_StayOutsideOrientedBoxAcrossAllRotations_Issue207()
        {
            float[] yaws = { 0f, 90f, 180f, 270f };
            var center = new SimVector3(476.0f, 11.1f, 244.0f);
            float halfX = 5.0f;
            float halfZ = 4.0f; // arch_garage_doppel (10x8m)

            for (int y = 0; y < yaws.Length; y++)
            {
                float yaw = yaws[y];
                double rad = yaw * (Math.PI / 180.0);
                float c = (float)Math.Cos(rad);
                float s = (float)Math.Sin(rad);

                List<SimVector3> candidates = RaiderOutpostSpawnRules.BuildGuardRingCandidates(
                    center, halfX, halfZ, yaw, slotIndex: 1, totalCount: 5, raidSeed: 77);
                Assert.That(candidates.Count, Is.EqualTo(36));

                for (int i = 0; i < candidates.Count; i++)
                {
                    float dx = candidates[i].X - center.X;
                    float dz = candidates[i].Z - center.Z;
                    // Inverse rotation matching TransformLocalOffsetXZ: world = (lx*c + lz*s, -lx*s + lz*c)
                    float lx = (dx * c) - (dz * s);
                    float lz = (dx * s) + (dz * c);
                    bool strictlyOutside = Math.Abs(lx) >= halfX + 2.0f || Math.Abs(lz) >= halfZ + 2.0f;
                    Assert.That(strictlyOutside, Is.True,
                        $"Guard candidate yaw={yaw} idx={i} landed inside/on garage box: local=({lx:F2},{lz:F2})");
                }
            }

            var existing = new List<SimVector3> { new SimVector3(10f, 0f, 10f) };
            Assert.That(RaiderOutpostSpawnRules.HasMinimumSpacingXZ(new SimVector3(11.0f, 0f, 10f), existing, 1.6f), Is.False);
            Assert.That(RaiderOutpostSpawnRules.HasMinimumSpacingXZ(new SimVector3(11.7f, 0f, 10f), existing, 1.6f), Is.True);
        }

        [Test]
        public void RaiderOutpostSpawnRules_DressingFallbackPositions_StartsAtNominalAndSweepsPerimeter_Issue207()
        {
            var center = new SimVector3(476f, 11.1f, 244f);
            var nominalLocal = new SimVector3(-2.6f, 0f, 5.6f);
            List<SimVector3> fallbacks = RaiderOutpostSpawnRules.BuildDressingFallbackWorldPositions(
                center, 270f, nominalLocal, 5.0f, 4.0f);
            Assert.That(fallbacks.Count, Is.EqualTo(13));

            SimVector3 expectedFirst = RaiderOutpostSpawnRules.TransformLocalOffsetXZ(center, 270f, nominalLocal);
            Assert.That(fallbacks[0].X, Is.EqualTo(expectedFirst.X).Within(0.001f));
            Assert.That(fallbacks[0].Z, Is.EqualTo(expectedFirst.Z).Within(0.001f));
        }

        [Test]
        public void RaiderObstacleWatchdogRules_PauseGuardAndPingPongBackoff_Issue207()
        {
            // During Patrol pause beside a wall/prop, require 3 ticks (not 2).
            Assert.That(
                RaiderObstacleWatchdogRules.ShouldRelocateRuntimeObstacleWithGuard(
                    false, false, false, false, true, false, isRoamingPaused: true,
                    consecutiveSolidOverlaps: 0, secondsSinceLastRelocation: 20f, recentRelocationsInRegion: 0, out int t1),
                Is.False);
            Assert.That(t1, Is.EqualTo(1));

            Assert.That(
                RaiderObstacleWatchdogRules.ShouldRelocateRuntimeObstacleWithGuard(
                    false, false, false, false, true, false, isRoamingPaused: true,
                    consecutiveSolidOverlaps: t1, secondsSinceLastRelocation: 20f, recentRelocationsInRegion: 0, out int t2),
                Is.False);
            Assert.That(t2, Is.EqualTo(2));

            Assert.That(
                RaiderObstacleWatchdogRules.ShouldRelocateRuntimeObstacleWithGuard(
                    false, false, false, false, true, false, isRoamingPaused: true,
                    consecutiveSolidOverlaps: t2, secondsSinceLastRelocation: 20f, recentRelocationsInRegion: 0, out int t3),
                Is.True);
            Assert.That(t3, Is.EqualTo(3));

            // Ping-pong backoff blocks repeated non-vehicle warps in the same 3.0m region for 12s.
            Assert.That(
                RaiderObstacleWatchdogRules.ShouldRelocateRuntimeObstacleWithGuard(
                    false, false, false, false, true, false, isRoamingPaused: false,
                    consecutiveSolidOverlaps: 3, secondsSinceLastRelocation: 6.0f, recentRelocationsInRegion: 2, out _),
                Is.False);
            Assert.That(
                RaiderObstacleWatchdogRules.ShouldRelocateRuntimeObstacleWithGuard(
                    false, false, false, false, true, false, isRoamingPaused: false,
                    consecutiveSolidOverlaps: 3, secondsSinceLastRelocation: 12.5f, recentRelocationsInRegion: 2, out _),
                Is.True);

            // Hard obstructions (vehicle, enclosed shell, roof, excluded basin) ALWAYS relocate immediately.
            Assert.That(
                RaiderObstacleWatchdogRules.ShouldRelocateRuntimeObstacleWithGuard(
                    true, false, false, false, false, false, isRoamingPaused: true,
                    consecutiveSolidOverlaps: 0, secondsSinceLastRelocation: 0.1f, recentRelocationsInRegion: 10, out _),
                Is.True);
            Assert.That(
                RaiderObstacleWatchdogRules.ShouldRelocateRuntimeObstacleWithGuard(
                    false, false, false, true, false, true, isRoamingPaused: true,
                    consecutiveSolidOverlaps: 0, secondsSinceLastRelocation: 0.1f, recentRelocationsInRegion: 10, out _),
                Is.True);

            Assert.That(
                RaiderObstacleWatchdogRules.IsWithinPingPongRegion(
                    new SimVector3(10.0f, 0f, 10.0f),
                    new SimVector3(12.2f, 0f, 11.5f)),
                Is.True);
            Assert.That(
                RaiderObstacleWatchdogRules.IsWithinPingPongRegion(
                    new SimVector3(10.0f, 0f, 10.0f),
                    new SimVector3(15.0f, 0f, 10.0f)),
                Is.False);
        }
    }
}
