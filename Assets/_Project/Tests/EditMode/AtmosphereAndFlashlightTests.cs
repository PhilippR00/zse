using NUnit.Framework;
using ZSE.Core.Simulation;
#if UNITY_EDITOR
using System;
using System.Reflection;
#endif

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

#if UNITY_EDITOR
        [Test]
        public void RenderingLayers_VehicleMask_IsIsolatedFromDecals_AndLitByWorldAndFlashlight()
        {
            Type layersType = Type.GetType("ZSE.Game.Runtime.ZseRenderingLayers, ZSE.Game.Runtime");
            Assert.That(layersType, Is.Not.Null, "Could not locate ZSE.Game.Runtime.ZseRenderingLayers.");

            uint envMask = ReadConstUInt(layersType, "EnvironmentMask");
            uint charMask = ReadConstUInt(layersType, "CharacterMask");
            uint fpMask = ReadConstUInt(layersType, "FirstPersonViewmodelMask");
            uint vehicleMask = ReadConstUInt(layersType, "VehicleMask");
            uint decalMask = ReadConstUInt(layersType, "DecalMask");
            uint flashlightMask = ReadConstUInt(layersType, "FlashlightLightMask");
            uint worldLightMask = ReadConstUInt(layersType, "WorldLightMask");

            Assert.That(vehicleMask, Is.Not.EqualTo(0u), "VehicleMask must be non-zero.");
            Assert.That(vehicleMask & (vehicleMask - 1u), Is.EqualTo(0u), "VehicleMask must occupy a single dedicated bit.");
            Assert.That(vehicleMask, Is.EqualTo(1u << 3), "VehicleMask must stay on URP Rendering Layer bit 3.");

            Assert.That(vehicleMask & envMask, Is.EqualTo(0u), "VehicleMask must be disjoint from EnvironmentMask.");
            Assert.That(vehicleMask & charMask, Is.EqualTo(0u), "VehicleMask must be disjoint from CharacterMask.");
            Assert.That(vehicleMask & fpMask, Is.EqualTo(0u), "VehicleMask must be disjoint from FirstPersonViewmodelMask.");

            Assert.That(decalMask, Is.EqualTo(envMask), "DecalMask must stay strictly EnvironmentMask.");
            Assert.That(decalMask & vehicleMask, Is.EqualTo(0u), "Road/environment decals must never project onto vehicles (Issue #81).");

            Assert.That(flashlightMask & vehicleMask, Is.EqualTo(vehicleMask), "FlashlightLightMask must illuminate vehicles.");
            Assert.That(worldLightMask & vehicleMask, Is.EqualTo(vehicleMask), "WorldLightMask must illuminate vehicles.");
        }

        private static uint ReadConstUInt(Type type, string fieldName)
        {
            FieldInfo field = type.GetField(fieldName, BindingFlags.Public | BindingFlags.Static);
            Assert.That(field, Is.Not.Null, $"Missing public static const field ZseRenderingLayers.{fieldName}.");
            Assert.That(field.IsLiteral, Is.True, $"ZseRenderingLayers.{fieldName} must be a const.");
            return Convert.ToUInt32(field.GetRawConstantValue());
        }
#endif
    }
}
