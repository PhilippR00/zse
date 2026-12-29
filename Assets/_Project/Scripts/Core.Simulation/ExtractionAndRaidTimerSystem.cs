using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    public enum ExtractionZoneType
    {
        QuietEdge = 0,
        LoudEarly = 1
    }

    public enum RaidTimerUpdateResult
    {
        Running = 0,
        ExpiredMia = 1,
        Extracted = 2
    }

    [Serializable]
    public sealed class ExtractionZoneConfigData
    {
        public string zoneId = "exfil_quiet_edge";
        public string displayName = "RUHIGE RAND-EXTRAKTION";
        public string zoneType = "QuietEdge";
        public double countdownSeconds = 8.0;
        public float zoneRadiusMeters = 4.2f;
        public float alarmNoiseRadiusMeters = 0.0f;
        public float alarmNoiseIntensity = 0.0f;
        public double alarmPulseIntervalSeconds = 0.0;
    }

    [Serializable]
    public sealed class ExtractionConfigData
    {
        public double raidDurationSeconds = 1500.0;
        public double raidTimerCriticalSeconds = 180.0;
        public ExtractionZoneConfigData quietExtraction = new ExtractionZoneConfigData();
        public ExtractionZoneConfigData loudExtraction = new ExtractionZoneConfigData
        {
            zoneId = "exfil_loud_early",
            displayName = "LAUTE KURZ-EXTRAKTION · ALARM!",
            zoneType = "LoudEarly",
            countdownSeconds = 20.0,
            zoneRadiusMeters = 4.0f,
            alarmNoiseRadiusMeters = 130.0f,
            alarmNoiseIntensity = 1.0f,
            alarmPulseIntervalSeconds = 2.5
        };
    }

    public sealed class ExtractionZoneConfig
    {
        public string ZoneId { get; }
        public string DisplayName { get; }
        public ExtractionZoneType ZoneType { get; }
        public double CountdownSeconds { get; }
        public float ZoneRadiusMeters { get; }
        public float AlarmNoiseRadiusMeters { get; }
        public float AlarmNoiseIntensity { get; }
        public double AlarmPulseIntervalSeconds { get; }
        public bool EmitsAlarmNoise => ZoneType == ExtractionZoneType.LoudEarly && AlarmNoiseRadiusMeters > 0f;

        private ExtractionZoneConfig(ExtractionZoneConfigData data, ExtractionZoneType fallbackType)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.countdownSeconds <= 0.0) throw new ArgumentOutOfRangeException(nameof(data.countdownSeconds));
            if (data.zoneRadiusMeters <= 0f) throw new ArgumentOutOfRangeException(nameof(data.zoneRadiusMeters));

            ZoneId = string.IsNullOrWhiteSpace(data.zoneId) ? fallbackType.ToString() : data.zoneId.Trim();
            DisplayName = string.IsNullOrWhiteSpace(data.displayName) ? ZoneId : data.displayName.Trim();
            ZoneType = Enum.TryParse(data.zoneType, ignoreCase: true, out ExtractionZoneType parsed) ? parsed : fallbackType;
            CountdownSeconds = data.countdownSeconds;
            ZoneRadiusMeters = data.zoneRadiusMeters;
            AlarmNoiseRadiusMeters = Math.Max(0f, data.alarmNoiseRadiusMeters);
            AlarmNoiseIntensity = Math.Clamp(data.alarmNoiseIntensity, 0f, 1f);
            AlarmPulseIntervalSeconds = Math.Max(0.0, data.alarmPulseIntervalSeconds);
        }

        public static ExtractionZoneConfig FromData(ExtractionZoneConfigData data, ExtractionZoneType fallback) =>
            new ExtractionZoneConfig(data, fallback);
    }

    public sealed class ExtractionConfig
    {
        public double RaidDurationSeconds { get; }
        public double RaidTimerCriticalSeconds { get; }
        public ExtractionZoneConfig QuietExtraction { get; }
        public ExtractionZoneConfig LoudExtraction { get; }

        private ExtractionConfig(ExtractionConfigData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.raidDurationSeconds <= 0.0) throw new ArgumentOutOfRangeException(nameof(data.raidDurationSeconds));
            if (data.raidTimerCriticalSeconds < 0.0 || data.raidTimerCriticalSeconds >= data.raidDurationSeconds)
            {
                throw new ArgumentOutOfRangeException(nameof(data.raidTimerCriticalSeconds));
            }

            RaidDurationSeconds = data.raidDurationSeconds;
            RaidTimerCriticalSeconds = data.raidTimerCriticalSeconds;
            QuietExtraction = ExtractionZoneConfig.FromData(data.quietExtraction, ExtractionZoneType.QuietEdge);
            LoudExtraction = ExtractionZoneConfig.FromData(data.loudExtraction, ExtractionZoneType.LoudEarly);
        }

        public ExtractionZoneConfig GetZone(ExtractionZoneType type) =>
            type == ExtractionZoneType.LoudEarly ? LoudExtraction : QuietExtraction;

        public ExtractionConfig WithRaidDuration(double raidDurationSeconds)
        {
            double clampedDuration = Math.Max(60.0, raidDurationSeconds);
            double critical = Math.Min(RaidTimerCriticalSeconds, clampedDuration * 0.25);
            return new ExtractionConfig(new ExtractionConfigData
            {
                raidDurationSeconds = clampedDuration,
                raidTimerCriticalSeconds = critical,
                quietExtraction = new ExtractionZoneConfigData
                {
                    zoneId = QuietExtraction.ZoneId,
                    displayName = QuietExtraction.DisplayName,
                    zoneType = QuietExtraction.ZoneType.ToString(),
                    countdownSeconds = QuietExtraction.CountdownSeconds,
                    zoneRadiusMeters = QuietExtraction.ZoneRadiusMeters,
                    alarmNoiseRadiusMeters = QuietExtraction.AlarmNoiseRadiusMeters,
                    alarmNoiseIntensity = QuietExtraction.AlarmNoiseIntensity,
                    alarmPulseIntervalSeconds = QuietExtraction.AlarmPulseIntervalSeconds
                },
                loudExtraction = new ExtractionZoneConfigData
                {
                    zoneId = LoudExtraction.ZoneId,
                    displayName = LoudExtraction.DisplayName,
                    zoneType = LoudExtraction.ZoneType.ToString(),
                    countdownSeconds = LoudExtraction.CountdownSeconds,
                    zoneRadiusMeters = LoudExtraction.ZoneRadiusMeters,
                    alarmNoiseRadiusMeters = LoudExtraction.AlarmNoiseRadiusMeters,
                    alarmNoiseIntensity = LoudExtraction.AlarmNoiseIntensity,
                    alarmPulseIntervalSeconds = LoudExtraction.AlarmPulseIntervalSeconds
                }
            });
        }

        public static ExtractionConfig FromData(ExtractionConfigData data) => new ExtractionConfig(data);
        public static ExtractionConfig Default() => new ExtractionConfig(new ExtractionConfigData());
    }

    /// <summary>
    /// Deterministic Raid-Timer and Mixed Extraction state machine (Quiet Edge Exfil vs. Loud Early Exfil).
    /// Handles zone entry/exit abort, recurring loud alarm noise events, and MIA expiry.
    /// </summary>
    public sealed class RaidExtractionState
    {
        private readonly HashSet<int> _consumedSurgeWaveIndices = new HashSet<int>();
        private double _alarmPulseCooldown;
        private long _tickCounter;

        public ExtractionConfig Config { get; }
        public double RaidElapsedSeconds { get; private set; }
        public double RaidRemainingSeconds => Math.Max(0.0, Config.RaidDurationSeconds - RaidElapsedSeconds);
        public bool IsRaidTimerCritical => RaidRemainingSeconds <= Config.RaidTimerCriticalSeconds;
        public bool IsRaidExpiredMia { get; private set; }

        public bool IsExtracting { get; private set; }
        public ExtractionZoneConfig ActiveZone { get; private set; }
        public SimVector3 ActiveZonePosition { get; private set; }
        public double ExtractionElapsedSeconds { get; private set; }
        public double ExtractionRemainingSeconds => ActiveZone != null
            ? Math.Max(0.0, ActiveZone.CountdownSeconds - ExtractionElapsedSeconds)
            : 0.0;
        public float ExtractionProgress01 => ActiveZone != null && ActiveZone.CountdownSeconds > 0.0
            ? (float)Math.Clamp(ExtractionElapsedSeconds / ActiveZone.CountdownSeconds, 0.0, 1.0)
            : 0f;
        public bool HasCompletedExtraction { get; private set; }
        public int AlarmPulsesEmitted { get; private set; }
        public int LoudSurgeWavesTriggered { get; private set; }

        public RaidExtractionState(ExtractionConfig config)
        {
            Config = config ?? throw new ArgumentNullException(nameof(config));
            ResetForRaid();
        }

        public void ResetForRaid()
        {
            RaidElapsedSeconds = 0.0;
            IsRaidExpiredMia = false;
            IsExtracting = false;
            ActiveZone = null;
            ActiveZonePosition = SimVector3.Zero;
            ExtractionElapsedSeconds = 0.0;
            HasCompletedExtraction = false;
            AlarmPulsesEmitted = 0;
            LoudSurgeWavesTriggered = 0;
            _consumedSurgeWaveIndices.Clear();
            _alarmPulseCooldown = 0.0;
            _tickCounter = 0;
        }

        public RaidTimerUpdateResult Tick(
            double deltaSeconds,
            ExtractionZoneType? playerInsideZoneType,
            SimVector3 activeZoneWorldPosition,
            NoiseEventBus noiseBus,
            double noiseTimestampSeconds)
        {
            if (IsRaidExpiredMia)
            {
                return RaidTimerUpdateResult.ExpiredMia;
            }

            if (HasCompletedExtraction)
            {
                return RaidTimerUpdateResult.Extracted;
            }

            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds <= 0.0)
            {
                return RaidTimerUpdateResult.Running;
            }

            _tickCounter++;
            double remainingRaidBeforeTick = Math.Max(0.0, Config.RaidDurationSeconds - RaidElapsedSeconds);
            RaidElapsedSeconds += deltaSeconds;

            // Simultaneous extraction completion beats raid-timer expiry when player finishes extraction on or before timer expiry.
            if (IsExtracting &&
                ActiveZone != null &&
                playerInsideZoneType.HasValue &&
                ActiveZone.ZoneType == playerInsideZoneType.Value)
            {
                double remainingExfilBeforeTick = Math.Max(0.0, ActiveZone.CountdownSeconds - ExtractionElapsedSeconds);
                if (deltaSeconds >= remainingExfilBeforeTick && remainingExfilBeforeTick <= remainingRaidBeforeTick + 1e-6)
                {
                    RaidElapsedSeconds = Math.Min(RaidElapsedSeconds, Config.RaidDurationSeconds);
                    ExtractionElapsedSeconds = ActiveZone.CountdownSeconds;
                    HasCompletedExtraction = true;
                    IsExtracting = false;
                    return RaidTimerUpdateResult.Extracted;
                }
            }

            if (RaidElapsedSeconds >= Config.RaidDurationSeconds)
            {
                RaidElapsedSeconds = Config.RaidDurationSeconds;
                IsRaidExpiredMia = true;
                CancelExtraction();
                return RaidTimerUpdateResult.ExpiredMia;
            }

            if (!playerInsideZoneType.HasValue)
            {
                if (IsExtracting)
                {
                    CancelExtraction();
                }

                return RaidTimerUpdateResult.Running;
            }

            ExtractionZoneConfig zoneCfg = Config.GetZone(playerInsideZoneType.Value);

            if (!IsExtracting || ActiveZone == null || ActiveZone.ZoneType != zoneCfg.ZoneType)
            {
                // Entered a zone: start countdown and fire initial alarm immediately if loud
                IsExtracting = true;
                ActiveZone = zoneCfg;
                ActiveZonePosition = activeZoneWorldPosition;
                ExtractionElapsedSeconds = 0.0;
                LoudSurgeWavesTriggered = 0;
                _consumedSurgeWaveIndices.Clear();
                _alarmPulseCooldown = zoneCfg.AlarmPulseIntervalSeconds;

                if (zoneCfg.EmitsAlarmNoise)
                {
                    EmitAlarmPulse(zoneCfg, activeZoneWorldPosition, noiseBus, noiseTimestampSeconds);
                }
            }
            else
            {
                ActiveZonePosition = activeZoneWorldPosition;
                ExtractionElapsedSeconds += deltaSeconds;

                if (ExtractionElapsedSeconds + 1e-6 < zoneCfg.CountdownSeconds &&
                    zoneCfg.EmitsAlarmNoise &&
                    zoneCfg.AlarmPulseIntervalSeconds > 0.0)
                {
                    _alarmPulseCooldown -= deltaSeconds;
                    if (_alarmPulseCooldown <= 0.0)
                    {
                        _alarmPulseCooldown = Math.Max(0.05, zoneCfg.AlarmPulseIntervalSeconds);
                        EmitAlarmPulse(zoneCfg, activeZoneWorldPosition, noiseBus, noiseTimestampSeconds);
                    }
                }
            }

            if (ExtractionElapsedSeconds >= zoneCfg.CountdownSeconds)
            {
                ExtractionElapsedSeconds = zoneCfg.CountdownSeconds;
                HasCompletedExtraction = true;
                IsExtracting = false;
                return RaidTimerUpdateResult.Extracted;
            }

            return RaidTimerUpdateResult.Running;
        }

        /// <summary>
        /// Co-op squad timer continuation: keeps advancing <see cref="RaidElapsedSeconds"/> after a single
        /// participant (e.g. the Host) has already extracted, so remaining teammates still hit MIA expiry on time.
        /// </summary>
        public RaidTimerUpdateResult TickSquadRaidTimerOnly(double deltaSeconds)
        {
            if (IsRaidExpiredMia)
            {
                return RaidTimerUpdateResult.ExpiredMia;
            }

            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds <= 0.0)
            {
                return RaidTimerUpdateResult.Running;
            }

            _tickCounter++;
            RaidElapsedSeconds += deltaSeconds;
            if (RaidElapsedSeconds >= Config.RaidDurationSeconds)
            {
                RaidElapsedSeconds = Config.RaidDurationSeconds;
                IsRaidExpiredMia = true;
                CancelExtraction();
                return RaidTimerUpdateResult.ExpiredMia;
            }

            return RaidTimerUpdateResult.Running;
        }

        /// <summary>
        /// Consumes the next due loud-extraction surge wave index based on elapsed countdown time.
        /// Each index in <paramref name="waveTimesSeconds"/> fires at most once per active LoudEarly attempt
        /// and resets on zone exit/cancel or raid reset.
        /// </summary>
        public bool TryConsumeLoudSurgeTrigger(IReadOnlyList<double> waveTimesSeconds, out int waveIndex)
        {
            waveIndex = -1;
            if (!IsExtracting ||
                ActiveZone == null ||
                ActiveZone.ZoneType != ExtractionZoneType.LoudEarly ||
                waveTimesSeconds == null ||
                waveTimesSeconds.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < waveTimesSeconds.Count; i++)
            {
                if (_consumedSurgeWaveIndices.Contains(i))
                {
                    continue;
                }

                double threshold = waveTimesSeconds[i];
                if (!SimMath.IsFinite(threshold) || threshold < 0.0)
                {
                    continue;
                }

                if (ExtractionElapsedSeconds >= threshold)
                {
                    _consumedSurgeWaveIndices.Add(i);
                    LoudSurgeWavesTriggered++;
                    waveIndex = i;
                    return true;
                }
            }

            return false;
        }

        public void CancelExtraction()
        {
            IsExtracting = false;
            ActiveZone = null;
            ExtractionElapsedSeconds = 0.0;
            LoudSurgeWavesTriggered = 0;
            _consumedSurgeWaveIndices.Clear();
            _alarmPulseCooldown = 0.0;
        }

        private void EmitAlarmPulse(
            ExtractionZoneConfig zoneCfg,
            SimVector3 position,
            NoiseEventBus noiseBus,
            double timestampSeconds)
        {
            AlarmPulsesEmitted++;
            noiseBus?.Emit(
                position,
                zoneCfg.AlarmNoiseRadiusMeters,
                zoneCfg.AlarmNoiseIntensity,
                NoiseSourceType.LoudExtractionAlarm,
                timestampSeconds,
                _tickCounter);
        }
    }
}
