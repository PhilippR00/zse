using System;

namespace ZSE.Core.Simulation
{
    public enum RaidTimeOfDayPreset
    {
        LateAutumnDay = 0,
        QuarantineNight = 1
    }

    [Serializable]
    public sealed class AtmosphereConfigData
    {
        public string DefaultTimeOfDay = "LateAutumnDay";
        public float FlashlightDrainPerSecond = 0.45f;
        public bool FlashlightStartsOnAtNight = true;
        public bool FlashlightStartsOnAtDay = false;
        public float NightSightMultiplierFlashlightOff = 0.58f;
        public float NightSightMultiplierFlashlightOn = 1.15f;
        public float DaySightMultiplier = 1.0f;
    }

    /// <summary>
    /// Text-first configuration for Time-of-Day visibility and Tactical Flashlight battery rules.
    /// Pure C#, zero Unity dependencies.
    /// </summary>
    public sealed class AtmosphereConfig
    {
        public RaidTimeOfDayPreset DefaultTimeOfDay { get; set; } = RaidTimeOfDayPreset.LateAutumnDay;
        public float FlashlightDrainPerSecond { get; set; } = 0.45f;
        public bool FlashlightStartsOnAtNight { get; set; } = true;
        public bool FlashlightStartsOnAtDay { get; set; } = false;
        public float NightSightMultiplierFlashlightOff { get; set; } = 0.58f;
        public float NightSightMultiplierFlashlightOn { get; set; } = 1.15f;
        public float DaySightMultiplier { get; set; } = 1.0f;

        public static AtmosphereConfig Default() => new AtmosphereConfig();

        public static AtmosphereConfig FromData(AtmosphereConfigData data)
        {
            if (data == null)
            {
                return Default();
            }

            RaidTimeOfDayPreset preset = string.Equals(data.DefaultTimeOfDay, "QuarantineNight", StringComparison.OrdinalIgnoreCase)
                ? RaidTimeOfDayPreset.QuarantineNight
                : RaidTimeOfDayPreset.LateAutumnDay;

            return new AtmosphereConfig
            {
                DefaultTimeOfDay = preset,
                FlashlightDrainPerSecond = Math.Max(0f, data.FlashlightDrainPerSecond),
                FlashlightStartsOnAtNight = data.FlashlightStartsOnAtNight,
                FlashlightStartsOnAtDay = data.FlashlightStartsOnAtDay,
                NightSightMultiplierFlashlightOff = Math.Clamp(data.NightSightMultiplierFlashlightOff, 0.25f, 1.5f),
                NightSightMultiplierFlashlightOn = Math.Clamp(data.NightSightMultiplierFlashlightOn, 0.5f, 2.0f),
                DaySightMultiplier = Math.Clamp(data.DaySightMultiplier, 0.5f, 2.0f)
            };
        }
    }

    /// <summary>
    /// Deterministic raid atmosphere & tactical flashlight battery simulation.
    /// </summary>
    public sealed class AtmosphereAndFlashlightState
    {
        private readonly AtmosphereConfig _config;

        public AtmosphereConfig Config => _config;
        public PlayerProgressionModifiers ProgressionModifiers { get; private set; } = PlayerProgressionModifiers.Identity;
        public RaidTimeOfDayPreset TimeOfDay { get; private set; }
        public bool IsFlashlightOn { get; private set; }
        public float BatteryPercent { get; private set; } = 100f;
        public float FlashlightRangeMultiplier => ProgressionModifiers.FlashlightRangeMultiplier;

        public bool IsNight => TimeOfDay == RaidTimeOfDayPreset.QuarantineNight;
        public bool HasBattery => BatteryPercent > 0.01f;

        public float EnemySightRangeMultiplier =>
            ComputeEnemySightRangeMultiplier(_config, IsNight, IsFlashlightOn, ProgressionModifiers.NightEnemySightMultiplier);

        public static float ComputeEnemySightRangeMultiplier(
            bool isNight,
            bool isFlashlightOn,
            float nightEnemySightMultiplier = 1.0f)
        {
            return ComputeEnemySightRangeMultiplier(AtmosphereConfig.Default(), isNight, isFlashlightOn, nightEnemySightMultiplier);
        }

        public static float ComputeEnemySightRangeMultiplier(
            AtmosphereConfig config,
            bool isNight,
            bool isFlashlightOn,
            float nightEnemySightMultiplier = 1.0f)
        {
            AtmosphereConfig cfg = config ?? AtmosphereConfig.Default();
            if (!isNight)
            {
                return cfg.DaySightMultiplier;
            }

            float nightMul = isFlashlightOn
                ? cfg.NightSightMultiplierFlashlightOn
                : cfg.NightSightMultiplierFlashlightOff;
            float skillMul = Math.Max(0.05f, SimMath.SanitizeFinite(nightEnemySightMultiplier, 1.0f));
            return nightMul * skillMul;
        }

        public AtmosphereAndFlashlightState(AtmosphereConfig config)
        {
            _config = config ?? AtmosphereConfig.Default();
            TimeOfDay = _config.DefaultTimeOfDay;
            ResetForRaid(TimeOfDay);
        }

        public void ApplyProgressionModifiers(PlayerProgressionModifiers modifiers)
        {
            ProgressionModifiers = modifiers ?? PlayerProgressionModifiers.Identity;
        }

        public void SetTimeOfDay(RaidTimeOfDayPreset preset)
        {
            TimeOfDay = preset;
        }

        public RaidTimeOfDayPreset ToggleTimeOfDay()
        {
            TimeOfDay = TimeOfDay == RaidTimeOfDayPreset.LateAutumnDay
                ? RaidTimeOfDayPreset.QuarantineNight
                : RaidTimeOfDayPreset.LateAutumnDay;
            return TimeOfDay;
        }

        public void ResetForRaid(RaidTimeOfDayPreset preset)
        {
            ResetForRaid(preset, preserveProgressionAndBattery: false);
        }

        public void ResetForRaid(RaidTimeOfDayPreset preset, bool preserveProgressionAndBattery)
        {
            TimeOfDay = preset;
            if (!preserveProgressionAndBattery)
            {
                BatteryPercent = 100f;
                ProgressionModifiers = PlayerProgressionModifiers.Identity;
            }

            IsFlashlightOn = HasBattery && (preset == RaidTimeOfDayPreset.QuarantineNight
                ? _config.FlashlightStartsOnAtNight
                : _config.FlashlightStartsOnAtDay);
        }

        /// <summary>
        /// Updates the raid time-of-day preset and default flashlight state without wiping
        /// skill-derived <see cref="ProgressionModifiers"/> or already drained battery (Co-op late night sync).
        /// </summary>
        public void ApplyPresetKeepingModifiers(RaidTimeOfDayPreset preset)
        {
            ResetForRaid(preset, preserveProgressionAndBattery: true);
        }

        public bool ToggleFlashlight()
        {
            if (IsFlashlightOn)
            {
                IsFlashlightOn = false;
                return false;
            }

            if (!HasBattery)
            {
                IsFlashlightOn = false;
                return false;
            }

            IsFlashlightOn = true;
            return true;
        }

        public void SetFlashlight(bool enabled)
        {
            IsFlashlightOn = enabled && HasBattery;
        }

        public void Tick(double deltaSeconds)
        {
            double safeDt = SimMath.SanitizeDelta(deltaSeconds);
            if (safeDt <= 0.0 || !IsFlashlightOn)
            {
                return;
            }

            float drain = Math.Max(0f, _config.FlashlightDrainPerSecond) * ProgressionModifiers.FlashlightDrainMultiplier * (float)safeDt;
            BatteryPercent = Math.Max(0f, BatteryPercent - drain);
            if (BatteryPercent <= 0.01f)
            {
                BatteryPercent = 0f;
                IsFlashlightOn = false;
            }
        }
    }
}
