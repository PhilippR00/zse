using System;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Immutable read-only snapshot of <see cref="BootstrapSessionState"/> for UI and telemetry layers.
    /// </summary>
    public readonly struct BootstrapSessionSnapshot
    {
        public string SessionId { get; }
        public string ZoneName { get; }
        public BootstrapSessionPhase Phase { get; }
        public long TickCount { get; }
        public double ElapsedSeconds { get; }
        public int ConnectedPlayers { get; }
        public int MaxPlayers { get; }
        public bool IsHostActive { get; }
        public string LastEvent { get; }

        public BootstrapSessionSnapshot(
            string sessionId,
            string zoneName,
            BootstrapSessionPhase phase,
            long tickCount,
            double elapsedSeconds,
            int connectedPlayers,
            int maxPlayers,
            bool isHostActive,
            string lastEvent)
        {
            SessionId = sessionId;
            ZoneName = zoneName;
            Phase = phase;
            TickCount = tickCount;
            ElapsedSeconds = elapsedSeconds;
            ConnectedPlayers = connectedPlayers;
            MaxPlayers = maxPlayers;
            IsHostActive = isHostActive;
            LastEvent = lastEvent;
        }
    }

    /// <summary>
    /// Deterministic pure-C# simulation model proving the Sprint 0 Core.Simulation boundary.
    /// Zero UnityEngine dependencies; executes identically in headless dotnet tests and Unity runtime.
    /// </summary>
    public sealed class BootstrapSessionState
    {
        private const int MaxStepsPerUpdate = 100;

        private readonly BootstrapSessionConfig _config;
        private double _accumulatorSeconds;

        public BootstrapSessionConfig Config => _config;
        public BootstrapSessionPhase Phase { get; private set; }
        public long TickCount { get; private set; }
        public double ElapsedSeconds => TickCount * _config.FixedDeltaSeconds;
        public int ConnectedPlayers { get; private set; }
        public bool IsHostActive { get; private set; }
        public string LastEvent { get; private set; }

        public BootstrapSessionState(BootstrapSessionConfig config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            Phase = BootstrapSessionPhase.Idle;
            TickCount = 0;
            ConnectedPlayers = 0;
            IsHostActive = false;
            _accumulatorSeconds = 0.0;
            LastEvent = "Initialized";
        }

        public bool StartHost()
        {
            if (Phase == BootstrapSessionPhase.Running)
            {
                return false;
            }

            if (Phase == BootstrapSessionPhase.Stopped)
            {
                TickCount = 0;
                _accumulatorSeconds = 0.0;
            }

            Phase = BootstrapSessionPhase.Running;
            IsHostActive = true;
            ConnectedPlayers = 1;
            LastEvent = "HostStarted";
            return true;
        }

        public bool SetPaused(bool paused)
        {
            if (paused && Phase == BootstrapSessionPhase.Running)
            {
                Phase = BootstrapSessionPhase.Paused;
                LastEvent = "SessionPaused";
                return true;
            }

            if (!paused && Phase == BootstrapSessionPhase.Paused)
            {
                Phase = BootstrapSessionPhase.Running;
                LastEvent = "SessionResumed";
                return true;
            }

            return false;
        }

        public bool StopSession()
        {
            if (Phase == BootstrapSessionPhase.Stopped || Phase == BootstrapSessionPhase.Idle)
            {
                return false;
            }

            Phase = BootstrapSessionPhase.Stopped;
            IsHostActive = false;
            ConnectedPlayers = 0;
            _accumulatorSeconds = 0.0;
            LastEvent = "SessionStopped";
            return true;
        }

        public bool TryAddPlayer()
        {
            if (Phase != BootstrapSessionPhase.Running && Phase != BootstrapSessionPhase.Paused)
            {
                return false;
            }

            if (ConnectedPlayers >= _config.MaxPlayers)
            {
                return false;
            }

            ConnectedPlayers++;
            LastEvent = $"PlayerJoined ({ConnectedPlayers}/{_config.MaxPlayers})";
            return true;
        }

        public bool TryRemovePlayer()
        {
            if (Phase != BootstrapSessionPhase.Running && Phase != BootstrapSessionPhase.Paused)
            {
                return false;
            }

            // Host occupies slot 1 while the session is active.
            if (ConnectedPlayers <= 1)
            {
                return false;
            }

            ConnectedPlayers--;
            LastEvent = $"PlayerLeft ({ConnectedPlayers}/{_config.MaxPlayers})";
            return true;
        }

        public bool AdvanceStep()
        {
            if (Phase != BootstrapSessionPhase.Running)
            {
                return false;
            }

            TickCount++;
            LastEvent = $"Tick #{TickCount}";
            return true;
        }

        public int AdvanceTime(double deltaSeconds)
        {
            if (Phase != BootstrapSessionPhase.Running)
            {
                return 0;
            }

            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds <= 0.0)
            {
                return 0;
            }

            _accumulatorSeconds += deltaSeconds;
            int stepsExecuted = 0;
            double fixedDt = _config.FixedDeltaSeconds;

            while (_accumulatorSeconds + 1e-12 >= fixedDt && stepsExecuted < MaxStepsPerUpdate)
            {
                _accumulatorSeconds -= fixedDt;
                if (_accumulatorSeconds < 0.0)
                {
                    _accumulatorSeconds = 0.0;
                }

                TickCount++;
                stepsExecuted++;
            }

            if (stepsExecuted > 0)
            {
                LastEvent = $"Tick #{TickCount}";
            }

            return stepsExecuted;
        }

        public BootstrapSessionSnapshot CreateSnapshot()
        {
            return new BootstrapSessionSnapshot(
                _config.SessionId,
                _config.ZoneName,
                Phase,
                TickCount,
                ElapsedSeconds,
                ConnectedPlayers,
                _config.MaxPlayers,
                IsHostActive,
                LastEvent);
        }
    }
}
