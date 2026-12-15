using Unity.Netcode;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Thin Unity runtime bridge connecting <see cref="BootstrapSessionState"/>, NGO <see cref="NetworkManager"/>,
    /// and the UI Toolkit <see cref="BootstrapHudController"/>.
    /// </summary>
    public sealed class BootstrapSessionRunner : MonoBehaviour
    {
        [SerializeField] private TextAsset _configJsonAsset;
        [SerializeField] private NetworkManager _networkManager;
        [SerializeField] private BootstrapHudController _hudController;

        private BootstrapSessionState _sessionState;
        private bool _startedNgoHost;
        private long _lastPublishedTick = -1;
        private BootstrapSessionPhase _lastPublishedPhase = BootstrapSessionPhase.Stopped;
        private bool _lastPublishedNgoState;

        public BootstrapSessionState SessionState => _sessionState;
        public bool IsNgoHostListening => _networkManager != null && _networkManager.IsHost && _networkManager.IsListening;

        private void Awake()
        {
            BootstrapSessionConfig config = BootstrapConfigLoader.LoadOrDefault(_configJsonAsset);
            _sessionState = new BootstrapSessionState(config);
        }

        private void OnEnable()
        {
            if (_hudController == null)
            {
                _hudController = FindAnyObjectByType<BootstrapHudController>();
            }

            if (_hudController != null)
            {
                _hudController.PauseToggleRequested += HandlePauseToggleRequested;
            }
        }

        private void Start()
        {
            if (_networkManager == null)
            {
                _networkManager = FindAnyObjectByType<NetworkManager>();
            }

            if (_sessionState.Config.AutoStartHost)
            {
                StartHostSession();
            }
            else
            {
                PublishSnapshot(force: true);
            }
        }

        private void Update()
        {
            if (_sessionState == null)
            {
                return;
            }

            int steps = _sessionState.AdvanceTime(Time.deltaTime);
            bool ngoListening = IsNgoHostListening;

            if (steps > 0 ||
                _sessionState.TickCount != _lastPublishedTick ||
                _sessionState.Phase != _lastPublishedPhase ||
                ngoListening != _lastPublishedNgoState)
            {
                PublishSnapshot(force: false);
            }
        }

        private void OnDisable()
        {
            if (_hudController != null)
            {
                _hudController.PauseToggleRequested -= HandlePauseToggleRequested;
            }
        }

        private void OnDestroy()
        {
            if (_startedNgoHost && _networkManager != null && _networkManager.IsListening)
            {
                _networkManager.Shutdown();
                _startedNgoHost = false;
            }
        }

        public bool StartHostSession()
        {
            if (_sessionState == null)
            {
                return false;
            }

            if (_networkManager != null && !_networkManager.IsListening)
            {
                _startedNgoHost = _networkManager.StartHost();
            }

            bool started = _sessionState.StartHost();
            PublishSnapshot(force: true);
            return started;
        }

        public bool StopHostSession()
        {
            if (_sessionState == null)
            {
                return false;
            }

            if (_startedNgoHost && _networkManager != null && _networkManager.IsListening)
            {
                _networkManager.Shutdown();
                _startedNgoHost = false;
            }

            bool stopped = _sessionState.StopSession();
            PublishSnapshot(force: true);
            return stopped;
        }

        public bool TogglePause()
        {
            if (_sessionState == null)
            {
                return false;
            }

            bool changed = _sessionState.Phase == BootstrapSessionPhase.Running
                ? _sessionState.SetPaused(true)
                : _sessionState.SetPaused(false);

            if (changed)
            {
                PublishSnapshot(force: true);
            }

            return changed;
        }

        public BootstrapSessionSnapshot GetSnapshot()
        {
            return _sessionState.CreateSnapshot();
        }

        private void HandlePauseToggleRequested()
        {
            TogglePause();
        }

        private void PublishSnapshot(bool force)
        {
            if (_sessionState == null)
            {
                return;
            }

            BootstrapSessionSnapshot snapshot = _sessionState.CreateSnapshot();
            bool ngoListening = IsNgoHostListening;

            if (!force &&
                snapshot.TickCount == _lastPublishedTick &&
                snapshot.Phase == _lastPublishedPhase &&
                ngoListening == _lastPublishedNgoState)
            {
                return;
            }

            _lastPublishedTick = snapshot.TickCount;
            _lastPublishedPhase = snapshot.Phase;
            _lastPublishedNgoState = ngoListening;

            if (_hudController != null)
            {
                _hudController.ApplySnapshot(snapshot, ngoListening);
            }
        }
    }
}
