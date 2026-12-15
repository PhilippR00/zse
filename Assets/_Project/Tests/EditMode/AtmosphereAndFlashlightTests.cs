using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class AtmosphereAndFlashlightTests
    {
        [Test]
        public void DayAndNight_VisibilityMultipliers_FollowFlashlightStealthTradeoff()
        {
            var state = new AtmosphereAndFlashlightState(AtmosphereConfig.Default());

            Assert.That(state.TimeOfDay, Is.EqualTo(RaidTimeOfDayPreset.LateAutumnDay));
            Assert.That(state.IsFlashlightOn, Is.False);
            Assert.That(state.EnemySightRangeMultiplier, Is.EqualTo(1.0f).Within(0.001f));

            state.ResetForRaid(RaidTimeOfDayPreset.QuarantineNight);
            Assert.That(state.IsNight, Is.True);
            Assert.That(state.IsFlashlightOn, Is.True);
            Assert.That(state.EnemySightRangeMultiplier, Is.GreaterThan(1.0f));

            // Turning flashlight off at night reduces enemy sight range (stealth tradeoff)
            Assert.That(state.ToggleFlashlight(), Is.False);
            Assert.That(state.IsFlashlightOn, Is.False);
            Assert.That(state.EnemySightRangeMultiplier, Is.LessThan(0.75f));
        }

        [Test]
        public void Flashlight_DrainsBatteryToZero_AndTurnsOffAutomatically()
        {
            var cfg = AtmosphereConfig.Default();
            cfg.FlashlightDrainPerSecond = 25f;
            var state = new AtmosphereAndFlashlightState(cfg);

            Assert.That(state.ToggleFlashlight(), Is.True);
            state.Tick(2.0);
            Assert.That(state.BatteryPercent, Is.EqualTo(50f).Within(0.1f));
            Assert.That(state.IsFlashlightOn, Is.True);

            state.Tick(3.0);
            Assert.That(state.BatteryPercent, Is.EqualTo(0f).Within(0.01f));
            Assert.That(state.IsFlashlightOn, Is.False);
            Assert.That(state.ToggleFlashlight(), Is.False, "Empty battery cannot turn back on.");

            // New raid recharges battery
            state.ResetForRaid(RaidTimeOfDayPreset.LateAutumnDay);
            Assert.That(state.BatteryPercent, Is.EqualTo(100f).Within(0.01f));
            Assert.That(state.ToggleFlashlight(), Is.True);
        }
    }
}
