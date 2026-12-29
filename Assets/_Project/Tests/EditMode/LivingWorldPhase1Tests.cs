using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using ZSE.Core.Simulation;
#if UNITY_EDITOR
using UnityEngine;
#else
using System.Text.Json;
#endif

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class LivingWorldPhase1Tests
    {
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

        private static LivingWorldConfigData DeserializeConfigData(string json)
        {
#if UNITY_EDITOR
            return JsonUtility.FromJson<LivingWorldConfigData>(json);
#else
            var options = new JsonSerializerOptions
            {
                IncludeFields = true,
                PropertyNameCaseInsensitive = false
            };
            return JsonSerializer.Deserialize<LivingWorldConfigData>(json, options);
#endif
        }

        [Test]
        public void LivingWorldJson_LoadsCleanlyInEditModeAndHeadless()
        {
            string path = FindDataFilePath("living_world.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");

            string json = File.ReadAllText(path);
            LivingWorldConfigData data = DeserializeConfigData(json);
            Assert.That(data, Is.Not.Null);

            LivingWorldConfig cfg = LivingWorldConfig.FromData(data);
            Assert.That(cfg.Enabled, Is.True);
            Assert.That(cfg.TargetActiveZombiesMin, Is.EqualTo(65));
            Assert.That(cfg.TargetActiveZombiesMax, Is.EqualTo(80));
            Assert.That(cfg.HardActiveZombieCap, Is.EqualTo(84));
            Assert.That(cfg.RoamRadiusMeters, Is.EqualTo(125.0f).Within(0.001f));
            Assert.That(cfg.RoamMinStepMeters, Is.EqualTo(14.0f).Within(0.001f));
            Assert.That(cfg.RoamMaxStepMeters, Is.EqualTo(34.0f).Within(0.001f));
            Assert.That(cfg.RoamMinPauseSeconds, Is.EqualTo(3.0f).Within(0.001f));
            Assert.That(cfg.RoamMaxPauseSeconds, Is.EqualTo(9.0f).Within(0.001f));
            Assert.That(cfg.HerdingRadiusMeters, Is.EqualTo(16.0f).Within(0.001f));
            Assert.That(cfg.OutdoorTargetActiveCount, Is.EqualTo(26));
            Assert.That(cfg.OutdoorSpawnMinDistanceMeters, Is.EqualTo(36.0f).Within(0.001f));
            Assert.That(cfg.OutdoorSpawnMaxDistanceMeters, Is.EqualTo(138.0f).Within(0.001f));
            Assert.That(cfg.OutdoorRecycleDistanceMeters, Is.EqualTo(158.0f).Within(0.001f));
            Assert.That(cfg.OutdoorWalkerRatio, Is.EqualTo(0.68f).Within(0.001f));
            Assert.That(cfg.OutdoorEvalIntervalSeconds, Is.EqualTo(2.5f).Within(0.001f));
            Assert.That(cfg.OutdoorMaxSpawnsPerTick, Is.EqualTo(4));
            Assert.That(cfg.WanderingHordeCount, Is.EqualTo(4));
            Assert.That(cfg.WanderingHordeMinSize, Is.EqualTo(10));
            Assert.That(cfg.WanderingHordeMaxSize, Is.EqualTo(16));
            Assert.That(cfg.WanderingHordeWalkerRatio, Is.EqualTo(0.72f).Within(0.001f));
            Assert.That(cfg.WanderingHordeSpeedMps, Is.EqualTo(1.15f).Within(0.001f));
            Assert.That(cfg.WanderingHordeActivateRadiusMeters, Is.EqualTo(155.0f).Within(0.001f));
            Assert.That(cfg.WanderingHordeDeactivateRadiusMeters, Is.EqualTo(180.0f).Within(0.001f));
            Assert.That(cfg.WanderingHordeMemberSpreadMeters, Is.EqualTo(8.5f).Within(0.001f));
            Assert.That(cfg.ResidentialOccupancyRate, Is.EqualTo(0.62f).Within(0.001f));
            Assert.That(cfg.ResidentialMinZombies, Is.EqualTo(1));
            Assert.That(cfg.ResidentialMaxZombies, Is.EqualTo(3));
            Assert.That(cfg.ResidentialWalkerRatio, Is.EqualTo(0.72f).Within(0.001f));
            Assert.That(cfg.PoiDensityMultiplier, Is.EqualTo(2.2f).Within(0.001f));
            Assert.That(cfg.PoiMaxCapPerBuilding, Is.EqualTo(14));
            Assert.That(cfg.QuietExfilGuardMin, Is.EqualTo(10));
            Assert.That(cfg.QuietExfilGuardMax, Is.EqualTo(15));
            Assert.That(cfg.QuietExfilGuardMinRadiusMeters, Is.EqualTo(16.0f).Within(0.001f));
            Assert.That(cfg.QuietExfilGuardMaxRadiusMeters, Is.EqualTo(58.0f).Within(0.001f));
            Assert.That(cfg.QuietExfilWalkerRatio, Is.EqualTo(0.72f).Within(0.001f));
            Assert.That(cfg.LoudExfilGuardMin, Is.EqualTo(12));
            Assert.That(cfg.LoudExfilGuardMax, Is.EqualTo(18));
            Assert.That(cfg.LoudExfilGuardMinRadiusMeters, Is.EqualTo(16.0f).Within(0.001f));
            Assert.That(cfg.LoudExfilGuardMaxRadiusMeters, Is.EqualTo(62.0f).Within(0.001f));
            Assert.That(cfg.LoudExfilWalkerRatio, Is.EqualTo(0.65f).Within(0.001f));
            Assert.That(cfg.LoudExfilSurgeWaveTimestamps, Is.EqualTo(new[] { 2.0, 8.0, 14.0 }));
            Assert.That(cfg.LoudExfilSurgeMinSize, Is.EqualTo(5));
            Assert.That(cfg.LoudExfilSurgeMaxSize, Is.EqualTo(8));
            Assert.That(cfg.LoudExfilSurgeWalkerRatio, Is.EqualTo(0.55f).Within(0.001f));
            Assert.That(cfg.LoudExfilSurgeMinDistanceMeters, Is.EqualTo(38.0f).Within(0.001f));
            Assert.That(cfg.LoudExfilSurgeMaxDistanceMeters, Is.EqualTo(68.0f).Within(0.001f));
            Assert.That(cfg.NightDensityMultiplier, Is.EqualTo(1.25f).Within(0.001f));
            Assert.That(cfg.NightRunnerRatioBonus, Is.EqualTo(0.10f).Within(0.001f));
            Assert.That(cfg.AiLodNearMaxMeters, Is.EqualTo(55.0f).Within(0.001f));
            Assert.That(cfg.AiLodMidMaxMeters, Is.EqualTo(125.0f).Within(0.001f));
            Assert.That(cfg.AiLodMidTickIntervalSeconds, Is.EqualTo(0.25f).Within(0.001f));
            Assert.That(cfg.AiLodFarTickIntervalSeconds, Is.EqualTo(0.55f).Within(0.001f));
        }

        [Test]
        public void WanderingHordes_LoopContinuouslyAndRespectHysteresisAndDeadSlots()
        {
            LivingWorldConfig cfg = LivingWorldConfig.Default();
            var director = new WanderingHordeDirector(cfg, worldSizeMeters: 600f, seed: 4242);
            Assert.That(director.PackCount, Is.EqualTo(4));

            for (int i = 0; i < director.PackCount; i++)
            {
                WanderingHordePackState pack = director.GetPack(i);
                Assert.That(pack.Waypoints.Count, Is.InRange(4, 6));
                Assert.That(pack.TotalMemberCount, Is.InRange(10, 16));
                for (int w = 0; w < pack.Waypoints.Count; w++)
                {
                    Assert.That(pack.Waypoints[w].X, Is.InRange(32f, 568f));
                    Assert.That(pack.Waypoints[w].Z, Is.InRange(32f, 568f));
                }
            }

            // March far enough to wrap around multiple waypoints
            SimVector3 initialPos = director.GetPack(1).RallyPoint;
            director.Tick(600.0, new[] { new SimVector3(-900f, 0f, -900f) });
            Assert.That(director.GetPack(1).RallyPoint, Is.Not.EqualTo(initialPos));
            Assert.That(director.GetPack(1).RallyPoint.X, Is.InRange(32f, 568f));
            Assert.That(director.GetPack(1).RallyPoint.Z, Is.InRange(32f, 568f));

            // Activate, kill one member, verify hysteresis and respawn persistence
            SimVector3 rally = director.GetPack(1).RallyPoint;
            WanderingHordeTickUpdate u1 = director.Tick(0.0, new[] { new SimVector3(rally.X + 150f, 0f, rally.Z) });
            Assert.That(u1.ActivatedPackIndices, Has.Member(1));

            int aliveBefore = director.GetPack(1).AliveMemberCount;
            Assert.That(director.MarkPackMemberDead(1, 2), Is.True);
            Assert.That(director.MarkPackMemberDead(1, 2), Is.False);
            Assert.That(director.GetPack(1).AliveMemberCount, Is.EqualTo(aliveBefore - 1));

            WanderingHordeTickUpdate uStay = director.Tick(0.0, new[] { new SimVector3(rally.X + 170f, 0f, rally.Z) });
            Assert.That(uStay.DeactivatedPackIndices, Has.No.Member(1));
            Assert.That(uStay.ActivePackStates, Has.Count.GreaterThanOrEqualTo(1));

            WanderingHordeTickUpdate uOff = director.Tick(0.0, new[] { new SimVector3(rally.X + 185f, 0f, rally.Z) });
            Assert.That(uOff.DeactivatedPackIndices, Has.Member(1));

            director.Tick(0.0, new[] { rally });
            Assert.That(director.GetPack(1).IsMemberAlive(2), Is.False);
            Assert.That(director.GetPack(1).BuildAliveMemberSpawnSpecs(600f, 125f).Count, Is.EqualTo(aliveBefore - 1));
        }

        [Test]
        public void OutdoorRing_EnforcesSafeBubbleCapNightScalingAndRecycling()
        {
            LivingWorldConfig cfg = LivingWorldConfig.Default();
            var playerA = new SimVector3(300f, 0f, 300f);
            var playerB = new SimVector3(345f, 0f, 300f);
            var squad = new[] { playerA, playerB };

            var roamers = new[]
            {
                new OutdoorRoamerSnapshot(10, new SimVector3(325f, 0f, 300f), isAlerted: false), // 25m from A, 20m from B -> keep
                new OutdoorRoamerSnapshot(11, new SimVector3(510f, 0f, 300f), isAlerted: false), // 165m from B -> recycle
                new OutdoorRoamerSnapshot(12, new SimVector3(510f, 0f, 300f), isAlerted: true),  // 165m alerted -> keep (< 260m)
                new OutdoorRoamerSnapshot(13, new SimVector3(610f, 0f, 300f), isAlerted: true)   // 265m alerted out-of-view -> recycle (> 260m, Issue #211)
            };

            OutdoorRoamerRingUpdate update = OutdoorRoamerRingPlanner.PlanRingUpdate(
                squad, roamers, totalActiveZombieCount: 72, worldSizeMeters: 600f, isNight: true, seed: 555, config: cfg);

            Assert.That(update.RecycleIds, Is.EqualTo(new[] { 11, 13 }));
            Assert.That(update.NewSpawns.Count, Is.EqualTo(cfg.OutdoorMaxSpawnsPerTick));
            for (int i = 0; i < update.NewSpawns.Count; i++)
            {
                SimVector3 pos = update.NewSpawns[i].Position;
                Assert.That(SimVector3.DistanceXZ(pos, playerA), Is.GreaterThanOrEqualTo(35.9f));
                Assert.That(SimVector3.DistanceXZ(pos, playerB), Is.GreaterThanOrEqualTo(35.9f));
                Assert.That(pos.X, Is.InRange(24f, 576f));
                Assert.That(pos.Z, Is.InRange(24f, 576f));
            }

            // Hard cap check: 84 active with 0 recycled -> 0 new spawns
            OutdoorRoamerRingUpdate blocked = OutdoorRoamerRingPlanner.PlanRingUpdate(
                squad,
                new OutdoorRoamerSnapshot[0],
                totalActiveZombieCount: 84,
                worldSizeMeters: 600f,
                isNight: true,
                seed: 555,
                config: cfg);
            Assert.That(blocked.NewSpawns.Count, Is.EqualTo(0));
        }

        [Test]
        public void ResidentialAndExfilAndLod_MatchPhase1DensityModel()
        {
            LivingWorldConfig cfg = LivingWorldConfig.Default();

            int occupied = 0;
            for (int i = 0; i < 62; i++)
            {
                bool has = ResidentialOccupancyPlanner.PlanBuildingSpawnCount($"house_{i:D2}", 20260401, cfg, out int cnt, out float wr);
                Assert.That(wr, Is.EqualTo(0.72f).Within(0.001f));
                if (has)
                {
                    occupied++;
                    Assert.That(cnt, Is.InRange(1, 3));
                }
            }
            Assert.That(occupied / 62.0, Is.InRange(0.45, 0.78));

            ResidentialOccupancyPlanner.ScalePoiBudget(3, 6, cfg, out int sMin, out int sMax);
            Assert.That(sMin, Is.EqualTo(7));
            Assert.That(sMax, Is.EqualTo(13));

            var exfil = new SimVector3(300f, 0f, 300f);
            List<LivingWorldSpawnSpec> quiet = ExfilPopulationPlanner.PlanExfilGuards("q1", exfil, false, 600f, 77, cfg);
            List<LivingWorldSpawnSpec> loud = ExfilPopulationPlanner.PlanExfilGuards("l1", exfil, true, 600f, 77, cfg);
            List<LivingWorldSpawnSpec> surge = ExfilPopulationPlanner.PlanLoudExfilSurgeWave(exfil, 1, 600f, 77, cfg, new SimVector3(1f, 0f, 0f));
            Assert.That(quiet.Count, Is.InRange(10, 15));
            Assert.That(loud.Count, Is.InRange(12, 18));
            Assert.That(surge.Count, Is.InRange(5, 8));
            for (int i = 0; i < surge.Count; i++)
            {
                Assert.That(SimVector3.DistanceXZ(surge[i].Position, exfil), Is.InRange(37.9f, 68.1f));
                SimVector3 dir = (surge[i].Position - exfil).NormalizedXZ();
                Assert.That(SimVector3.DotXZ(dir, new SimVector3(1f, 0f, 0f)), Is.LessThanOrEqualTo(0.27f));
            }

            Assert.That(AiLodEvaluator.EvaluateTier(20f * 20f, cfg), Is.EqualTo(EnemyAiLodTier.Near));
            Assert.That(AiLodEvaluator.EvaluateTier(80f * 80f, cfg), Is.EqualTo(EnemyAiLodTier.Mid));
            Assert.That(AiLodEvaluator.EvaluateTier(140f * 140f, cfg), Is.EqualTo(EnemyAiLodTier.Far));
            Assert.That(AiLodEvaluator.ShouldEnableIk(EnemyAiLodTier.Near), Is.True);
            Assert.That(AiLodEvaluator.ShouldEnableIk(EnemyAiLodTier.Mid), Is.False);
            Assert.That(AiLodEvaluator.ShouldEnableIk(EnemyAiLodTier.Far), Is.False);
        }
    }
}
