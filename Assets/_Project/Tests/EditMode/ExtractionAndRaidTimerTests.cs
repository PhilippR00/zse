using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class ExtractionAndRaidTimerTests
    {
        [Test]
        public void QuietExtraction_CompletesWithoutEmittingAlarmNoise()
        {
            var cfg = ExtractionConfig.Default();
            var exfil = new RaidExtractionState(cfg);
            var bus = new NoiseEventBus();

            var zonePos = new SimVector3(0f, 0f, 29f);
            // Step 1: Enter zone
            Assert.That(exfil.Tick(0.5, ExtractionZoneType.QuietEdge, zonePos, bus, 10.0), Is.EqualTo(RaidTimerUpdateResult.Running));
            Assert.That(exfil.IsExtracting, Is.True);
            Assert.That(exfil.AlarmPulsesEmitted, Is.EqualTo(0));
            Assert.That(bus.EventCount, Is.EqualTo(0));

            // Advance until extraction finishes
            RaidTimerUpdateResult done = exfil.Tick(cfg.QuietExtraction.CountdownSeconds + 0.1, ExtractionZoneType.QuietEdge, zonePos, bus, 18.0);
            Assert.That(done, Is.EqualTo(RaidTimerUpdateResult.Extracted));
            Assert.That(exfil.HasCompletedExtraction, Is.True);
            Assert.That(bus.EventCount, Is.EqualTo(0));
        }

        [Test]
        public void LoudExtraction_EmitsInitialAndRecurringAlarmNoiseEvents()
        {
            var cfg = ExtractionConfig.Default();
            var exfil = new RaidExtractionState(cfg);
            var bus = new NoiseEventBus();
            var zonePos = new SimVector3(12f, 0f, -2f);

            // Enter loud exfil -> immediate alarm pulse
            Assert.That(exfil.Tick(0.1, ExtractionZoneType.LoudEarly, zonePos, bus, 20.0), Is.EqualTo(RaidTimerUpdateResult.Running));
            Assert.That(exfil.AlarmPulsesEmitted, Is.EqualTo(1));
            Assert.That(bus.TryGetLatest(out NoiseEvent latest), Is.True);
            Assert.That(latest.SourceType, Is.EqualTo(NoiseSourceType.LoudExtractionAlarm));
            Assert.That(latest.RadiusMeters, Is.EqualTo(cfg.LoudExtraction.AlarmNoiseRadiusMeters));

            // Advance past two alarm intervals
            exfil.Tick(cfg.LoudExtraction.AlarmPulseIntervalSeconds + 0.1, ExtractionZoneType.LoudEarly, zonePos, bus, 23.0);
            exfil.Tick(cfg.LoudExtraction.AlarmPulseIntervalSeconds + 0.1, ExtractionZoneType.LoudEarly, zonePos, bus, 26.0);
            Assert.That(exfil.AlarmPulsesEmitted, Is.GreaterThanOrEqualTo(3));

            // Finish loud extraction
            RaidTimerUpdateResult done = exfil.Tick(cfg.LoudExtraction.CountdownSeconds, ExtractionZoneType.LoudEarly, zonePos, bus, 35.0);
            Assert.That(done, Is.EqualTo(RaidTimerUpdateResult.Extracted));
        }

        [Test]
        public void LeavingZone_AbortsAndResetsExtractionProgress()
        {
            var cfg = ExtractionConfig.Default();
            var exfil = new RaidExtractionState(cfg);
            var bus = new NoiseEventBus();
            var zonePos = new SimVector3(0f, 0f, 29f);

            exfil.Tick(0.1, ExtractionZoneType.QuietEdge, zonePos, bus, 1.0);
            exfil.Tick(3.5, ExtractionZoneType.QuietEdge, zonePos, bus, 4.5);
            Assert.That(exfil.IsExtracting, Is.True);
            Assert.That(exfil.ExtractionProgress01, Is.GreaterThan(0.4f));

            // Leave zone -> aborted & reset to 0
            exfil.Tick(0.1, playerInsideZoneType: null, SimVector3.Zero, bus, 4.6);
            Assert.That(exfil.IsExtracting, Is.False);
            Assert.That(exfil.ExtractionProgress01, Is.EqualTo(0f));
            Assert.That(exfil.HasCompletedExtraction, Is.False);
        }

        [Test]
        public void RaidTimerExpiry_TriggersMiaAndBlocksExtraction()
        {
            var cfg = ExtractionConfig.Default();
            var exfil = new RaidExtractionState(cfg);
            var bus = new NoiseEventBus();

            // Advance into critical warning window
            Assert.That(exfil.Tick(cfg.RaidDurationSeconds - 30.0, null, SimVector3.Zero, bus, 1.0), Is.EqualTo(RaidTimerUpdateResult.Running));
            Assert.That(exfil.IsRaidTimerCritical, Is.True);

            // Expire completely -> MIA
            RaidTimerUpdateResult res = exfil.Tick(35.0, ExtractionZoneType.QuietEdge, SimVector3.Zero, bus, 480.0);
            Assert.That(res, Is.EqualTo(RaidTimerUpdateResult.ExpiredMia));
            Assert.That(exfil.IsRaidExpiredMia, Is.True);
            Assert.That(exfil.RaidRemainingSeconds, Is.EqualTo(0.0));
        }
    }
}
