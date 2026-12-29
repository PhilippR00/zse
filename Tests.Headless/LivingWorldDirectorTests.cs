using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class LivingWorldDirectorTests
    {
        // Strictly case-sensitive to match UnityEngine.JsonUtility runtime deserialization.
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = false
        };

        private static string GetDataPath(string fileName)
        {
            string repoRoot = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", ".."));
            return Path.Combine(repoRoot, "Assets", "_Project", "Data", fileName);
        }

        [Test]
        public void LivingWorldJson_DeserializesCaseSensitivelyAndMatchesPhase1Targets()
        {
            string path = GetDataPath("living_world.json");
            Assert.That(File.Exists(path), Is.True, $"Missing config file at {path}");

            string json = File.ReadAllText(path);
            LivingWorldConfigData data = JsonSerializer.Deserialize<LivingWorldConfigData>(json, JsonOptions);
            Assert.That(data, Is.Not.Null);

            LivingWorldConfig cfg = LivingWorldConfig.FromData(data);
            Assert.That(cfg.Enabled, Is.True);
            Assert.That(cfg.TargetActiveZombiesMin, Is.EqualTo(65));
            Assert.That(cfg.TargetActiveZombiesMax, Is.EqualTo(80));
            Assert.That(cfg.HardActiveZombieCap, Is.EqualTo(84));
            Assert.That(cfg.RoamRadiusMeters, Is.EqualTo(125.0f).Within(0.001f));
            Assert.That(cfg.OutdoorTargetActiveCount, Is.EqualTo(26));
            Assert.That(cfg.OutdoorSpawnMinDistanceMeters, Is.EqualTo(36.0f).Within(0.001f));
            Assert.That(cfg.OutdoorSpawnMaxDistanceMeters, Is.EqualTo(138.0f).Within(0.001f));
            Assert.That(cfg.OutdoorRecycleDistanceMeters, Is.EqualTo(158.0f).Within(0.001f));
            Assert.That(cfg.WanderingHordeCount, Is.EqualTo(4));
            Assert.That(cfg.WanderingHordeMinSize, Is.EqualTo(10));
            Assert.That(cfg.WanderingHordeMaxSize, Is.EqualTo(16));
            Assert.That(cfg.WanderingHordeActivateRadiusMeters, Is.EqualTo(155.0f).Within(0.001f));
            Assert.That(cfg.WanderingHordeDeactivateRadiusMeters, Is.EqualTo(180.0f).Within(0.001f));
            Assert.That(cfg.ResidentialOccupancyRate, Is.EqualTo(0.62f).Within(0.001f));
            Assert.That(cfg.PoiDensityMultiplier, Is.EqualTo(2.2f).Within(0.001f));
            Assert.That(cfg.QuietExfilGuardMin, Is.EqualTo(10));
            Assert.That(cfg.QuietExfilGuardMax, Is.EqualTo(15));
            Assert.That(cfg.LoudExfilGuardMin, Is.EqualTo(12));
            Assert.That(cfg.LoudExfilGuardMax, Is.EqualTo(18));
            Assert.That(cfg.LoudExfilSurgeWaveTimestamps, Is.EqualTo(new[] { 2.0, 8.0, 14.0 }));
            Assert.That(cfg.LoudExfilSurgeMinSize, Is.EqualTo(5));
            Assert.That(cfg.LoudExfilSurgeMaxSize, Is.EqualTo(8));
            Assert.That(cfg.NightDensityMultiplier, Is.EqualTo(1.25f).Within(0.001f));
            Assert.That(cfg.NightRunnerRatioBonus, Is.EqualTo(0.10f).Within(0.001f));
            Assert.That(cfg.AiLodNearMaxMeters, Is.EqualTo(55.0f).Within(0.001f));
            Assert.That(cfg.AiLodMidMaxMeters, Is.EqualTo(125.0f).Within(0.001f));
            Assert.That(cfg.AiLodMidTickIntervalSeconds, Is.EqualTo(0.25f).Within(0.001f));
            Assert.That(cfg.AiLodFarTickIntervalSeconds, Is.EqualTo(0.55f).Within(0.001f));
        }

        [Test]
        public void LivingWorldConfig_SanitizesInvalidValuesAndProtectsWaveTimestamps()
        {
            var raw = new LivingWorldConfigData
            {
                targetActiveZombiesMin = -5,
                targetActiveZombiesMax = 20,
                hardActiveZombieCap = 10,
                outdoorSpawnMinDistanceMeters = float.NaN,
                outdoorSpawnMaxDistanceMeters = 10f,
                outdoorRecycleDistanceMeters = 15f,
                wanderingHordeActivateRadiusMeters = 120f,
                wanderingHordeDeactivateRadiusMeters = 100f,
                loudExfilSurgeWaveTimestamps = new double[] { 14.0, -3.0, double.NaN, 2.0, 8.0 }
            };

            LivingWorldConfig cfg = LivingWorldConfig.FromData(raw);
            Assert.That(cfg.TargetActiveZombiesMin, Is.EqualTo(0));
            Assert.That(cfg.TargetActiveZombiesMax, Is.EqualTo(20));
            Assert.That(cfg.HardActiveZombieCap, Is.EqualTo(20));
            Assert.That(cfg.OutdoorSpawnMinDistanceMeters, Is.EqualTo(36.0f));
            Assert.That(cfg.OutdoorSpawnMaxDistanceMeters, Is.GreaterThan(cfg.OutdoorSpawnMinDistanceMeters));
            Assert.That(cfg.OutdoorRecycleDistanceMeters, Is.GreaterThan(cfg.OutdoorSpawnMaxDistanceMeters));
            Assert.That(cfg.WanderingHordeDeactivateRadiusMeters, Is.GreaterThanOrEqualTo(cfg.WanderingHordeActivateRadiusMeters + 5f));
            Assert.That(cfg.LoudExfilSurgeWaveTimestamps, Is.EqualTo(new[] { 2.0, 8.0, 14.0 }));
            Assert.That(cfg.GetEffectiveWalkerRatio(0.68f, isNight: false), Is.EqualTo(0.68f).Within(0.0001f));
            Assert.That(cfg.GetEffectiveWalkerRatio(0.68f, isNight: true), Is.EqualTo(0.58f).Within(0.0001f));
        }

        [Test]
        public void AiLodEvaluator_ClassifiesNearMidFarIntervalsAndIk()
        {
            LivingWorldConfig cfg = LivingWorldConfig.Default();

            Assert.That(AiLodEvaluator.EvaluateTier(0f, cfg), Is.EqualTo(EnemyAiLodTier.Near));
            Assert.That(AiLodEvaluator.EvaluateTier(54.9f * 54.9f, cfg), Is.EqualTo(EnemyAiLodTier.Near));
            Assert.That(AiLodEvaluator.EvaluateTier(55.0f * 55.0f, cfg), Is.EqualTo(EnemyAiLodTier.Mid));
            Assert.That(AiLodEvaluator.EvaluateTier(125.0f * 125.0f, cfg), Is.EqualTo(EnemyAiLodTier.Mid));
            Assert.That(AiLodEvaluator.EvaluateTier(125.1f * 125.1f, cfg), Is.EqualTo(EnemyAiLodTier.Far));
            Assert.That(AiLodEvaluator.EvaluateTier(float.NaN, cfg), Is.EqualTo(EnemyAiLodTier.Far));

            Assert.That(AiLodEvaluator.GetTickIntervalSeconds(EnemyAiLodTier.Near, cfg), Is.EqualTo(0f));
            Assert.That(AiLodEvaluator.GetTickIntervalSeconds(EnemyAiLodTier.Mid, cfg), Is.EqualTo(0.25f).Within(0.001f));
            Assert.That(AiLodEvaluator.GetTickIntervalSeconds(EnemyAiLodTier.Far, cfg), Is.EqualTo(0.55f).Within(0.001f));

            Assert.That(AiLodEvaluator.ShouldEnableIk(EnemyAiLodTier.Near), Is.True);
            Assert.That(AiLodEvaluator.ShouldEnableIk(EnemyAiLodTier.Mid), Is.False);
            Assert.That(AiLodEvaluator.ShouldEnableIk(EnemyAiLodTier.Far), Is.False);

            // Null config uses zero-allocation scalar defaults matching LivingWorldConfig.Default().
            Assert.That(AiLodEvaluator.EvaluateTier(0f, null), Is.EqualTo(EnemyAiLodTier.Near));
            Assert.That(AiLodEvaluator.EvaluateTier(54.9f * 54.9f, null), Is.EqualTo(EnemyAiLodTier.Near));
            Assert.That(AiLodEvaluator.EvaluateTier(55.0f * 55.0f, null), Is.EqualTo(EnemyAiLodTier.Mid));
            Assert.That(AiLodEvaluator.EvaluateTier(125.0f * 125.0f, null), Is.EqualTo(EnemyAiLodTier.Mid));
            Assert.That(AiLodEvaluator.EvaluateTier(125.1f * 125.1f, null), Is.EqualTo(EnemyAiLodTier.Far));
            Assert.That(AiLodEvaluator.EvaluateTier(float.NaN, null), Is.EqualTo(EnemyAiLodTier.Far));
            Assert.That(AiLodEvaluator.GetTickIntervalSeconds(EnemyAiLodTier.Near, null), Is.EqualTo(0f));
            Assert.That(AiLodEvaluator.GetTickIntervalSeconds(EnemyAiLodTier.Mid, null), Is.EqualTo(0.25f).Within(0.001f));
            Assert.That(AiLodEvaluator.GetTickIntervalSeconds(EnemyAiLodTier.Far, null), Is.EqualTo(0.55f).Within(0.001f));
        }

        [Test]
        public void WanderingHordeDirector_IsDeterministicMovesLoopsHysteresisAndPersistsDeaths()
        {
            LivingWorldConfig cfg = LivingWorldConfig.Default();
            var dirA = new WanderingHordeDirector(cfg, worldSizeMeters: 600f, seed: 20260401);
            var dirB = new WanderingHordeDirector(cfg, worldSizeMeters: 600f, seed: 20260401);

            Assert.That(dirA.PackCount, Is.EqualTo(4));
            for (int i = 0; i < dirA.PackCount; i++)
            {
                WanderingHordePackState pA = dirA.GetPack(i);
                WanderingHordePackState pB = dirB.GetPack(i);
                Assert.That(pA.Waypoints.Count, Is.InRange(4, 6));
                Assert.That(pA.TotalMemberCount, Is.InRange(10, 16));
                Assert.That(pA.TotalMemberCount, Is.EqualTo(pB.TotalMemberCount));
                Assert.That(pA.RallyPoint, Is.EqualTo(pB.RallyPoint));

                for (int w = 0; w < pA.Waypoints.Count; w++)
                {
                    Assert.That(pA.Waypoints[w].X, Is.InRange(32f, 568f));
                    Assert.That(pA.Waypoints[w].Z, Is.InRange(32f, 568f));
                }
            }

            // Advance with players far away -> all hordes still move across the map!
            SimVector3 p0Start = dirA.GetPack(0).RallyPoint;
            dirA.Tick(20.0, new[] { new SimVector3(-500f, 0f, -500f) });
            dirB.Tick(20.0, new[] { new SimVector3(-500f, 0f, -500f) });
            Assert.That(SimVector3.DistanceXZ(p0Start, dirA.GetPack(0).RallyPoint), Is.GreaterThan(15f));
            Assert.That(dirA.GetPack(0).RallyPoint, Is.EqualTo(dirB.GetPack(0).RallyPoint));

            // Place player right at pack 0 -> activates pack 0
            SimVector3 targetRally = dirA.GetPack(0).RallyPoint;
            WanderingHordeTickUpdate uAct = dirA.Tick(0.0, new[] { targetRally });
            Assert.That(uAct.ActivatedPackIndices, Does.Contain(0));
            Assert.That(dirA.GetPack(0).IsActive, Is.True);

            // Kill 2 members and verify persistence across deactivate -> reactivate
            int initialAlive = dirA.GetPack(0).AliveMemberCount;
            Assert.That(dirA.MarkPackMemberDead(0, 0), Is.True);
            Assert.That(dirA.MarkPackMemberDead(0, 0), Is.False);
            Assert.That(dirA.MarkPackMemberDead(0, 3), Is.True);
            Assert.That(dirA.GetPack(0).AliveMemberCount, Is.EqualTo(initialAlive - 2));

            // Distance 168m (> 155m activate, <= 180m deactivate) -> stays active via hysteresis
            var playerHysteresis = new SimVector3(targetRally.X + 168f, 0f, targetRally.Z);
            WanderingHordeTickUpdate uHyst = dirA.Tick(0.0, new[] { playerHysteresis });
            Assert.That(uHyst.DeactivatedPackIndices, Does.Not.Contain(0));
            Assert.That(dirA.GetPack(0).IsActive, Is.True);

            // Distance 190m (> 180m) -> deactivates
            var playerFar = new SimVector3(targetRally.X + 190f, 0f, targetRally.Z);
            WanderingHordeTickUpdate uDeact = dirA.Tick(0.0, new[] { playerFar });
            Assert.That(uDeact.DeactivatedPackIndices, Does.Contain(0));
            Assert.That(dirA.GetPack(0).IsActive, Is.False);

            // Reactivate -> dead members remain dead!
            dirA.Tick(0.0, new[] { targetRally });
            Assert.That(dirA.GetPack(0).IsActive, Is.True);
            Assert.That(dirA.GetPack(0).IsMemberAlive(0), Is.False);
            Assert.That(dirA.GetPack(0).IsMemberAlive(3), Is.False);
            List<LivingWorldSpawnSpec> respawnSpecs = dirA.GetPack(0).BuildAliveMemberSpawnSpecs(600f, cfg.RoamRadiusMeters);
            Assert.That(respawnSpecs.Count, Is.EqualTo(initialAlive - 2));
        }

        [Test]
        public void OutdoorRoamerRingPlanner_RecyclesAndSpawnsWithinRingAndHardCap()
        {
            LivingWorldConfig cfg = LivingWorldConfig.Default();
            var player = new SimVector3(300f, 2f, 300f);
            var squad = new[] { player };

            var roamers = new[]
            {
                new OutdoorRoamerSnapshot(1, new SimVector3(350f, 2f, 300f), isAlerted: false), // 50m -> keep
                new OutdoorRoamerSnapshot(2, new SimVector3(465f, 2f, 300f), isAlerted: false), // 165m calm out-of-view -> recycle
                new OutdoorRoamerSnapshot(3, new SimVector3(465f, 2f, 300f), isAlerted: true),  // 165m alerted -> keep (< 260m)
                new OutdoorRoamerSnapshot(4, new SimVector3(495f, 2f, 300f), isAlerted: true),  // 195m alerted -> keep (< 260m, Issue #211)
                new OutdoorRoamerSnapshot(5, new SimVector3(565f, 2f, 300f), isAlerted: true),  // 265m alerted out-of-view -> recycle (> 260m)
            };

            OutdoorRoamerRingUpdate u1 = OutdoorRoamerRingPlanner.PlanRingUpdate(
                squad, roamers, totalActiveZombieCount: 70, worldSizeMeters: 600f, isNight: false, seed: 1234, config: cfg);
            OutdoorRoamerRingUpdate u2 = OutdoorRoamerRingPlanner.PlanRingUpdate(
                squad, roamers, totalActiveZombieCount: 70, worldSizeMeters: 600f, isNight: false, seed: 1234, config: cfg);

            Assert.That(u1.RecycleIds, Is.EqualTo(new[] { 2, 5 }));
            Assert.That(u1.NewSpawns.Count, Is.EqualTo(cfg.OutdoorMaxSpawnsPerTick));
            Assert.That(u1.NewSpawns.Count, Is.EqualTo(u2.NewSpawns.Count));

            for (int i = 0; i < u1.NewSpawns.Count; i++)
            {
                LivingWorldSpawnSpec sp = u1.NewSpawns[i];
                Assert.That(sp.Position, Is.EqualTo(u2.NewSpawns[i].Position));
                float dist = SimVector3.DistanceXZ(sp.Position, player);
                Assert.That(dist, Is.InRange(35.9f, 138.1f));
                Assert.That(sp.Position.X, Is.InRange(24f, 576f));
                Assert.That(sp.Position.Z, Is.InRange(24f, 576f));
            }

            // Strictly enforce hardActiveZombieCap (84) even at night.
            OutdoorRoamerRingUpdate capped = OutdoorRoamerRingPlanner.PlanRingUpdate(
                squad, roamers, totalActiveZombieCount: 84, worldSizeMeters: 600f, isNight: true, seed: 1234, config: cfg);
            Assert.That(capped.RecycleIds.Count, Is.EqualTo(2));
            Assert.That(capped.NewSpawns.Count, Is.EqualTo(2)); // projected active 82 -> cap 84 allows at most 2
        }

        [Test]
        public void OutdoorRoamerRingPlanner_ProtectsVisibleAndAlertedZombies_AndBlocksUnsafeEmergencyRecycles_Issue211()
        {
            LivingWorldConfig cfg = LivingWorldConfig.Default();
            var player = new SimVector3(214.67f, 15.27f, 415.38f);
            // Yaw 208.5 deg matches Map03_Klaerwerk player telemetry.
            var lookFwd = new SimVector3(-0.477f, 0f, -0.879f);
            var squad = new[] { player };
            var forwards = new[] { lookFwd };

            // In-view protection inside PlanRingUpdate
            var viewRoamers = new[]
            {
                new OutdoorRoamerSnapshot(10, new SimVector3(380f, 15f, 415f), isAlerted: false, isInPlayerView: true),  // 165m calm in-view -> keep (< 235m)
                new OutdoorRoamerSnapshot(11, new SimVector3(455f, 15f, 415f), isAlerted: false, isInPlayerView: true),  // 240m calm in-view -> recycle (> 235m)
                new OutdoorRoamerSnapshot(12, new SimVector3(485f, 15f, 415f), isAlerted: true, isInPlayerView: true),   // 270m alerted in-view -> keep (< 300m)
                new OutdoorRoamerSnapshot(13, new SimVector3(520f, 15f, 415f), isAlerted: true, isInPlayerView: true),   // 305m alerted in-view -> recycle (> 300m)
            };

            OutdoorRoamerRingUpdate viewUpdate = OutdoorRoamerRingPlanner.PlanRingUpdate(
                squad, viewRoamers, totalActiveZombieCount: 84, worldSizeMeters: 600f, isNight: false, seed: 42, config: cfg);
            Assert.That(viewUpdate.RecycleIds, Is.EqualTo(new[] { 11, 13 }));

            // IsPointInAnyPlayerView checks view cone, distance, and ignores zero forward vectors.
            var inFront = new SimVector3(player.X + lookFwd.X * 120f, 15f, player.Z + lookFwd.Z * 120f);
            var behind = new SimVector3(player.X - lookFwd.X * 120f, 15f, player.Z - lookFwd.Z * 120f);
            var tooFarFront = new SimVector3(player.X + lookFwd.X * 260f, 15f, player.Z + lookFwd.Z * 260f);
            Assert.That(OutdoorRoamerRingPlanner.IsPointInAnyPlayerView(inFront, squad, forwards, 235f), Is.True);
            Assert.That(OutdoorRoamerRingPlanner.IsPointInAnyPlayerView(behind, squad, forwards, 235f), Is.False);
            Assert.That(OutdoorRoamerRingPlanner.IsPointInAnyPlayerView(tooFarFront, squad, forwards, 235f), Is.False);
            Assert.That(OutdoorRoamerRingPlanner.IsPointInAnyPlayerView(inFront, squad, new[] { SimVector3.Zero }, 235f), Is.False);

            // Emergency recycling for horde/exfil cap pressure must NEVER touch alerted, visible, or <110m zombies,
            // and must order surviving calm out-of-view candidates farthest from the squad first.
            var emergencyCandidates = new[]
            {
                new OutdoorRoamerSnapshot(101, new SimVector3(player.X + lookFwd.X * 145f, 15f, player.Z + lookFwd.Z * 145f), isAlerted: false), // 145m IN VIEW -> protected
                new OutdoorRoamerSnapshot(102, new SimVector3(player.X - lookFwd.X * 150f, 15f, player.Z - lookFwd.Z * 150f), isAlerted: true),  // 150m behind, ALERTED -> protected
                new OutdoorRoamerSnapshot(103, new SimVector3(player.X - lookFwd.X * 95f, 15f, player.Z - lookFwd.Z * 95f), isAlerted: false),   // 95m behind, TOO CLOSE -> protected
                new OutdoorRoamerSnapshot(104, new SimVector3(player.X - lookFwd.X * 130f, 15f, player.Z - lookFwd.Z * 130f), isAlerted: false), // 130m behind, calm -> eligible (#2)
                new OutdoorRoamerSnapshot(105, new SimVector3(player.X - lookFwd.X * 165f, 15f, player.Z - lookFwd.Z * 165f), isAlerted: false), // 165m behind, calm -> eligible (#1)
            };

            var recycled = new List<int>();
            OutdoorRoamerRingPlanner.PlanSafeEmergencyRecycles(
                requestedCount: 5,
                squad,
                forwards,
                emergencyCandidates,
                recycled,
                cfg);

            Assert.That(recycled, Is.EqualTo(new[] { 105, 104 }));

            // Shared ShouldProtectActiveZombieFromDespawn checks used by Exfil/Horde/POI dematerialization.
            Assert.That(OutdoorRoamerRingPlanner.ShouldProtectActiveZombieFromDespawn(inFront, isAlerted: false, squad, forwards, 158f), Is.True);
            Assert.That(OutdoorRoamerRingPlanner.ShouldProtectActiveZombieFromDespawn(
                new SimVector3(player.X + lookFwd.X * 200f, 15f, player.Z + lookFwd.Z * 200f), isAlerted: false, squad, forwards, 158f), Is.True);
            Assert.That(OutdoorRoamerRingPlanner.ShouldProtectActiveZombieFromDespawn(
                new SimVector3(player.X - lookFwd.X * 200f, 15f, player.Z - lookFwd.Z * 200f), isAlerted: true, squad, forwards, 158f), Is.True);
            Assert.That(OutdoorRoamerRingPlanner.ShouldProtectActiveZombieFromDespawn(
                new SimVector3(player.X - lookFwd.X * 200f, 15f, player.Z - lookFwd.Z * 200f), isAlerted: false, squad, forwards, 158f), Is.False);
        }

        [Test]
        public void ResidentialOccupancyPlanner_DistributesAround62PercentAndScalesPoiBudgets()
        {
            LivingWorldConfig cfg = LivingWorldConfig.Default();
            int occupied = 0;
            int totalZombies = 0;
            for (int i = 0; i < 62; i++)
            {
                bool hasZombies = ResidentialOccupancyPlanner.PlanBuildingSpawnCount(
                    $"res_house_{i:D2}",
                    seed: 20260401,
                    config: cfg,
                    out int count,
                    out float walkerRatio);
                Assert.That(walkerRatio, Is.EqualTo(cfg.ResidentialWalkerRatio).Within(0.0001f));
                if (hasZombies)
                {
                    occupied++;
                    Assert.That(count, Is.InRange(1, 3));
                    totalZombies += count;
                }
                else
                {
                    Assert.That(count, Is.EqualTo(0));
                }
            }

            double rate = occupied / 62.0;
            Assert.That(rate, Is.InRange(0.45, 0.78));
            Assert.That(totalZombies, Is.GreaterThanOrEqualTo(occupied));

            ResidentialOccupancyPlanner.ScalePoiBudget(2, 5, cfg, out int scaledMin, out int scaledMax);
            Assert.That(scaledMin, Is.EqualTo(4));
            Assert.That(scaledMax, Is.EqualTo(11));

            ResidentialOccupancyPlanner.ScalePoiBudget(5, 9, cfg, out int cappedMin, out int cappedMax);
            Assert.That(cappedMin, Is.EqualTo(11));
            Assert.That(cappedMax, Is.EqualTo(14));
        }

        [Test]
        public void ExfilPopulationPlanner_GeneratesGuardBeltsAndFlankingSurgeWaves()
        {
            LivingWorldConfig cfg = LivingWorldConfig.Default();
            var quietCenter = new SimVector3(70f, 0f, 520f);
            List<LivingWorldSpawnSpec> quietGuards = ExfilPopulationPlanner.PlanExfilGuards(
                "exfil_quiet_edge", quietCenter, isLoud: false, worldSizeMeters: 600f, seed: 99, config: cfg);
            Assert.That(quietGuards.Count, Is.InRange(10, 15));
            for (int i = 0; i < quietGuards.Count; i++)
            {
                float d = SimVector3.DistanceXZ(quietGuards[i].Position, quietCenter);
                Assert.That(d, Is.InRange(15.9f, 58.1f));
            }

            var loudCenter = new SimVector3(300f, 0f, 300f);
            List<LivingWorldSpawnSpec> loudGuards = ExfilPopulationPlanner.PlanExfilGuards(
                "exfil_loud_early", loudCenter, isLoud: true, worldSizeMeters: 600f, seed: 99, config: cfg);
            Assert.That(loudGuards.Count, Is.InRange(12, 18));
            for (int i = 0; i < loudGuards.Count; i++)
            {
                float d = SimVector3.DistanceXZ(loudGuards[i].Position, loudCenter);
                Assert.That(d, Is.InRange(15.9f, 62.1f));
            }

            var forward = new SimVector3(0f, 0f, 1f);
            List<LivingWorldSpawnSpec> waveA = ExfilPopulationPlanner.PlanLoudExfilSurgeWave(
                loudCenter, waveIndex: 0, worldSizeMeters: 600f, seed: 777, config: cfg, playerForwardXZ: forward);
            List<LivingWorldSpawnSpec> waveB = ExfilPopulationPlanner.PlanLoudExfilSurgeWave(
                loudCenter, waveIndex: 0, worldSizeMeters: 600f, seed: 777, config: cfg, playerForwardXZ: forward);

            Assert.That(waveA.Count, Is.InRange(5, 8));
            Assert.That(waveA.Count, Is.EqualTo(waveB.Count));
            for (int i = 0; i < waveA.Count; i++)
            {
                Assert.That(waveA[i].Position, Is.EqualTo(waveB[i].Position));
                float d = SimVector3.DistanceXZ(waveA[i].Position, loudCenter);
                Assert.That(d, Is.InRange(37.9f, 68.1f));

                SimVector3 dir = (waveA[i].Position - loudCenter).NormalizedXZ();
                float dotFwd = SimVector3.DotXZ(dir, forward);
                Assert.That(dotFwd, Is.LessThanOrEqualTo(0.27f));
            }
        }
    }
}
