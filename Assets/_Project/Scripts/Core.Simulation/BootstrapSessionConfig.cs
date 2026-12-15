using System;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Lifecycle phases for the Sprint 0 deterministic bootstrap session.
    /// </summary>
    public enum BootstrapSessionPhase
    {
        Idle = 0,
        Running = 1,
        Paused = 2,
        Stopped = 3
    }

    /// <summary>
    /// Serializable JSON DTO for bootstrap configuration (compatible with Unity JsonUtility and System.Text.Json).
    /// </summary>
    [Serializable]
    public sealed class BootstrapConfigData
    {
        public string sessionId = "ZSE-SPRINT0-BOOTSTRAP";
        public string zoneName = "Map01_Lindenstrasse";
        public int targetTickRateHz = 20;
        public int maxPlayers = 4;
        public bool autoStartHost = true;
    }

    /// <summary>
    /// Validated, immutable runtime configuration for <see cref="BootstrapSessionState"/>.
    /// </summary>
    public sealed class BootstrapSessionConfig
    {
        public const int MinTickRateHz = 1;
        public const int MaxTickRateHz = 120;
        public const int MinPlayers = 1;
        public const int MaxSupportedPlayers = 4;

        public string SessionId { get; }
        public string ZoneName { get; }
        public int TargetTickRateHz { get; }
        public int MaxPlayers { get; }
        public bool AutoStartHost { get; }
        public double FixedDeltaSeconds => 1.0 / TargetTickRateHz;

        public BootstrapSessionConfig(
            string sessionId,
            string zoneName,
            int targetTickRateHz,
            int maxPlayers,
            bool autoStartHost)
        {
            if (string.IsNullOrWhiteSpace(sessionId))
            {
                throw new ArgumentException("SessionId must not be null or whitespace.", nameof(sessionId));
            }

            if (string.IsNullOrWhiteSpace(zoneName))
            {
                throw new ArgumentException("ZoneName must not be null or whitespace.", nameof(zoneName));
            }

            if (targetTickRateHz < MinTickRateHz || targetTickRateHz > MaxTickRateHz)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(targetTickRateHz),
                    $"TargetTickRateHz must be between {MinTickRateHz} and {MaxTickRateHz}.");
            }

            if (maxPlayers < MinPlayers || maxPlayers > MaxSupportedPlayers)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxPlayers),
                    $"MaxPlayers must be between {MinPlayers} and {MaxSupportedPlayers}.");
            }

            SessionId = sessionId.Trim();
            ZoneName = zoneName.Trim();
            TargetTickRateHz = targetTickRateHz;
            MaxPlayers = maxPlayers;
            AutoStartHost = autoStartHost;
        }

        public static BootstrapSessionConfig Default() => FromData(new BootstrapConfigData());

        public static BootstrapSessionConfig FromData(BootstrapConfigData data)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            return new BootstrapSessionConfig(
                data.sessionId,
                data.zoneName,
                data.targetTickRateHz,
                data.maxPlayers,
                data.autoStartHost);
        }
    }
}
