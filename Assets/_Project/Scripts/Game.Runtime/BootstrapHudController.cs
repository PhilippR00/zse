using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// UI Toolkit HUD controller using Unity 6.7 <see cref="PanelRenderer"/>.
    /// Displays read-only telemetry from <see cref="BootstrapSessionSnapshot"/> and forwards pause clicks.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class BootstrapHudController : MonoBehaviour
    {
        private PanelRenderer _panelRenderer;
        private int _lastReloadVersion = -1;

        private Label _zoneLabel;
        private Label _sessionLabel;
        private Label _phaseLabel;
        private Label _hostLabel;
        private Label _ngoLabel;
        private Label _tickLabel;
        private Label _timeLabel;
        private Label _playersLabel;
        private Button _pauseButton;

        private bool _hasSnapshot;
        private BootstrapSessionSnapshot _latestSnapshot;
        private bool _latestNgoListening;

        public VisualElement Root { get; private set; }
        public string CurrentPhaseText => _phaseLabel != null ? _phaseLabel.text : string.Empty;
        public string CurrentTickText => _tickLabel != null ? _tickLabel.text : string.Empty;
        public string CurrentNgoText => _ngoLabel != null ? _ngoLabel.text : string.Empty;

        public event Action PauseToggleRequested;

        private void Awake()
        {
            _panelRenderer = GetComponent<PanelRenderer>();
        }

        private void OnEnable()
        {
            if (_panelRenderer == null)
            {
                _panelRenderer = GetComponent<PanelRenderer>();
            }

            if (_panelRenderer != null)
            {
                _panelRenderer.RegisterUIReloadCallback(OnUIReloaded);
            }
        }

        private void OnDisable()
        {
            if (_panelRenderer != null)
            {
                _panelRenderer.UnregisterUIReloadCallback(OnUIReloaded);
            }

            if (_pauseButton != null)
            {
                _pauseButton.clicked -= HandlePauseClicked;
            }

            _lastReloadVersion = -1;
        }

        public void ApplySnapshot(BootstrapSessionSnapshot snapshot, bool ngoListening)
        {
            _hasSnapshot = true;
            _latestSnapshot = snapshot;
            _latestNgoListening = ngoListening;
            RenderSnapshot();
        }

        public void ResetState()
        {
            var defaultConfig = BootstrapSessionConfig.Default();
            var initial = new BootstrapSessionState(defaultConfig).CreateSnapshot();
            ApplySnapshot(initial, ngoListening: false);
        }

        private void OnUIReloaded(PanelRenderer panelRenderer, VisualElement rootElement, int version)
        {
            if (version == _lastReloadVersion)
            {
                return;
            }

            if (_pauseButton != null)
            {
                _pauseButton.clicked -= HandlePauseClicked;
            }

            _lastReloadVersion = version;
            Root = rootElement;

            if (Root == null)
            {
                return;
            }

            _zoneLabel = Root.Q<Label>("zone-value");
            _sessionLabel = Root.Q<Label>("session-value");
            _phaseLabel = Root.Q<Label>("phase-value");
            _hostLabel = Root.Q<Label>("host-value");
            _ngoLabel = Root.Q<Label>("ngo-value");
            _tickLabel = Root.Q<Label>("tick-value");
            _timeLabel = Root.Q<Label>("time-value");
            _playersLabel = Root.Q<Label>("players-value");
            _pauseButton = Root.Q<Button>("pause-button");

            if (_pauseButton != null)
            {
                _pauseButton.clicked += HandlePauseClicked;
            }

            if (_hasSnapshot)
            {
                RenderSnapshot();
            }
        }

        private void HandlePauseClicked()
        {
            PauseToggleRequested?.Invoke();
        }

        private void RenderSnapshot()
        {
            if (Root == null || !_hasSnapshot)
            {
                return;
            }

            if (_zoneLabel != null)
            {
                _zoneLabel.text = _latestSnapshot.ZoneName;
            }

            if (_sessionLabel != null)
            {
                _sessionLabel.text = _latestSnapshot.SessionId;
            }

            if (_phaseLabel != null)
            {
                _phaseLabel.text = _latestSnapshot.Phase.ToString().ToUpperInvariant();
                _phaseLabel.RemoveFromClassList("status-running");
                _phaseLabel.RemoveFromClassList("status-paused");
                _phaseLabel.RemoveFromClassList("status-idle");

                switch (_latestSnapshot.Phase)
                {
                    case BootstrapSessionPhase.Running:
                        _phaseLabel.AddToClassList("status-running");
                        break;
                    case BootstrapSessionPhase.Paused:
                        _phaseLabel.AddToClassList("status-paused");
                        break;
                    default:
                        _phaseLabel.AddToClassList("status-idle");
                        break;
                }
            }

            if (_hostLabel != null)
            {
                _hostLabel.text = _latestSnapshot.IsHostActive ? "ACTIVE" : "OFFLINE";
            }

            if (_ngoLabel != null)
            {
                _ngoLabel.text = _latestNgoListening ? "LISTENING" : "STANDBY";
            }

            if (_tickLabel != null)
            {
                _tickLabel.text = _latestSnapshot.TickCount.ToString();
            }

            if (_timeLabel != null)
            {
                _timeLabel.text = string.Format(CultureInfo.InvariantCulture, "{0:0.0}s", _latestSnapshot.ElapsedSeconds);
            }

            if (_playersLabel != null)
            {
                _playersLabel.text = $"{_latestSnapshot.ConnectedPlayers} / {_latestSnapshot.MaxPlayers}";
            }

            if (_pauseButton != null)
            {
                _pauseButton.text = _latestSnapshot.Phase == BootstrapSessionPhase.Paused ? "RESUME SIM" : "PAUSE SIM";
                _pauseButton.SetEnabled(
                    _latestSnapshot.Phase == BootstrapSessionPhase.Running ||
                    _latestSnapshot.Phase == BootstrapSessionPhase.Paused);
            }
        }
    }
}
