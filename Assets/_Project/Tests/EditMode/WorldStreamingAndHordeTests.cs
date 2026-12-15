using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class WorldStreamingAndHordeTests
    {
        [Test]
        public void PoiStreamingPlanner_ActivatesAndDeactivatesWithHysteresisAcrossCoopPlayers()
        {
            var zones = new List<PoiStreamingZoneSpec>
            {
                new PoiStreamingZoneSpec("poi_west", new SimVector3(100f, 0f, 300f)),
                new PoiStreamingZoneSpec("poi_center", new SimVector3(300f, 0f, 300f)),
                new PoiStreamingZoneSpec("poi_east", new SimVector3(500f, 0f, 300f)),
            };

            var planner = new PoiStreamingPlanner(zones, activateRadiusMeters: 140f, hysteresisMeters: 25f);
            Assert.That(planner.ActivateRadiusMeters, Is.EqualTo(140f));
            Assert.That(planner.DeactivateRadiusMeters, Is.EqualTo(165f));

            // Player 1 spawns at West edge (60, 300): only poi_west (40m) activates; center (240m) & east (440m) stay off
            PoiStreamingUpdate u1 = planner.Evaluate(new[] { new SimVector3(60f, 0f, 300f) });
            Assert.That(u1.ActivatedZoneIndices, Is.EqualTo(new[] { 0 }));
            Assert.That(u1.DeactivatedZoneIndices.Count, Is.EqualTo(0));
            Assert.That(u1.ActiveCount, Is.EqualTo(1));
            Assert.That(planner.IsZoneActive(0), Is.True);
            Assert.That(planner.IsZoneActive(1), Is.False);

            // Move to 250, 300 -> distance to poi_west is 150m (within 165m hysteresis, stays active!), center is 50m (activates!)
            PoiStreamingUpdate u2 = planner.Evaluate(new[] { new SimVector3(250f, 0f, 300f) });
            Assert.That(u2.ActivatedZoneIndices, Is.EqualTo(new[] { 1 }));
            Assert.That(u2.DeactivatedZoneIndices.Count, Is.EqualTo(0));
            Assert.That(u2.ActiveCount, Is.EqualTo(2));

            // Move to 300, 300 -> distance to poi_west is 200m (> 165m -> deactivates!)
            PoiStreamingUpdate u3 = planner.Evaluate(new[] { new SimVector3(300f, 0f, 300f) });
            Assert.That(u3.ActivatedZoneIndices.Count, Is.EqualTo(0));
            Assert.That(u3.DeactivatedZoneIndices, Is.EqualTo(new[] { 0 }));
            Assert.That(u3.ActiveCount, Is.EqualTo(1));

            // Second Co-op player near East (480, 300) activates poi_east while player 1 keeps center active
            PoiStreamingUpdate u4 = planner.Evaluate(new[]
            {
                new SimVector3(300f, 0f, 300f),
                new SimVector3(480f, 0f, 300f),
            });
            Assert.That(u4.ActivatedZoneIndices, Is.EqualTo(new[] { 2 }));
            Assert.That(u4.ActiveCount, Is.EqualTo(2));
        }

        [Test]
        public void RandomHordeSpawner_IsDeterministicAndSpawnsInSafePerimeterInsideWorldBounds()
        {
            var cfg = new RandomHordeConfig(
                enabled: true,
                minIntervalSeconds: 200.0,
                maxIntervalSeconds: 300.0,
                minHordeSize: 4,
                maxHordeSize: 7,
                walkerRatio: 0.7f,
                spawnMinDistanceMeters: 45f,
                spawnMaxDistanceMeters: 75f,
                maxWavesPerRaid: 3);

            var spawnerA = new RandomHordeSpawnerState(cfg, seed: 20260301);
            var spawnerB = new RandomHordeSpawnerState(cfg, seed: 20260301);

            Assert.That(spawnerA.TimeUntilNextWaveSeconds, Is.InRange(200.0, 300.0));
            Assert.That(spawnerA.TimeUntilNextWaveSeconds, Is.EqualTo(spawnerB.TimeUntilNextWaveSeconds));

            var playerPos = new SimVector3(300f, 4.5f, 300f);
            PlannedHordeWave waveA = null;
            PlannedHordeWave waveB = null;

            for (int sec = 0; sec < 320; sec++)
            {
                if (spawnerA.Tick(1.0, playerPos, 600f, out PlannedHordeWave wA))
                {
                    waveA = wA;
                }
                if (spawnerB.Tick(1.0, playerPos, 600f, out PlannedHordeWave wB))
                {
                    waveB = wB;
                }
                if (waveA != null && waveB != null) break;
            }

            Assert.That(waveA, Is.Not.Null);
            Assert.That(waveB, Is.Not.Null);
            Assert.That(waveA.WaveIndex, Is.EqualTo(1));
            Assert.That(waveA.Members.Count, Is.InRange(4, 7));
            Assert.That(waveA.Members.Count, Is.EqualTo(waveB.Members.Count));

            for (int i = 0; i < waveA.Members.Count; i++)
            {
                PlannedHordeMember mA = waveA.Members[i];
                PlannedHordeMember mB = waveB.Members[i];
                Assert.That(mA.Archetype, Is.EqualTo(mB.Archetype));
                Assert.That(mA.SpawnPosition.X, Is.EqualTo(mB.SpawnPosition.X).Within(0.001f));
                Assert.That(mA.SpawnPosition.Z, Is.EqualTo(mB.SpawnPosition.Z).Within(0.001f));
                Assert.That(mA.SpawnPosition.X, Is.InRange(20f, 580f));
                Assert.That(mA.SpawnPosition.Z, Is.InRange(20f, 580f));
            }
        }

        [Test]
        public void ExtractionConfig_WithRaidDurationOverride_AppliesSectorDurationCleanly()
        {
            ExtractionConfig baseCfg = ExtractionConfig.Default();
            ExtractionConfig map01Cfg = baseCfg.WithRaidDuration(1500.0);
            ExtractionConfig map02Cfg = baseCfg.WithRaidDuration(1680.0);

            Assert.That(map01Cfg.RaidDurationSeconds, Is.EqualTo(1500.0));
            Assert.That(map02Cfg.RaidDurationSeconds, Is.EqualTo(1680.0));
            Assert.That(map01Cfg.LoudExtraction.AlarmNoiseRadiusMeters, Is.EqualTo(baseCfg.LoudExtraction.AlarmNoiseRadiusMeters));
        }
    }
}
