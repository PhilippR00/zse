using System;
using System.Globalization;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ZSE.Core.Simulation;
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
using Steamworks;
#endif

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Persistent Steamworks runtime lifecycle manager attached to ZseGameApp.
    /// Initializes SteamAPI + Valve SDR relay access once, pumps SteamAPI.RunCallbacks() safely in Update(),
    /// parses cold-launch +connect_lobby CLI arguments, forwards GameLobbyJoinRequested_t invites,
    /// and falls back silently without errors when Steam is offline, in BatchMode, or in automated test runners.
    /// </summary>
    [AutoStaticsCleanup]
    public sealed partial class SteamRuntimeManager : MonoBehaviour
    {
        public static SteamRuntimeManager Instance { get; private set; }

        private bool _initAttempted;
        private bool _isSteamInitialized;
        private bool _isRelayNetworkReady;
        private bool _isOverlayActive;
        private ulong _localSteamId;
        private string _localPersonaName = string.Empty;
        private uint _activeAppId = CoopRaidConfig.DefaultSteamAppId;
        private string _statusMessageDe = "Steam nicht initialisiert — LAN-/Direkt-IP-Fallback aktiv.";
        private string _relayStatusSummaryDe = "Valve SDR inaktiv";
        private bool _hasPendingColdLaunchInvite;
        private CoopInviteDescriptor _pendingColdLaunchInvite;
        private bool _isPumpingCallbacks;

#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
        private Callback<SteamRelayNetworkStatus_t> _relayStatusCallback;
        private Callback<GameLobbyJoinRequested_t> _lobbyJoinRequestedCallback;
        private Callback<GameOverlayActivated_t> _overlayActivatedCallback;
#endif

        public bool IsSteamInitialized => _isSteamInitialized;
        public bool IsRelayNetworkReady => _isRelayNetworkReady;
        public bool IsOverlayActive => _isOverlayActive;
        public bool IsOverlayEnabled
        {
            get
            {
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
                if (!_isSteamInitialized) return false;
                try { return SteamUtils.IsOverlayEnabled(); }
                catch { return false; }
#else
                return false;
#endif
            }
        }
        public ulong LocalSteamId => _localSteamId;
        public string LocalPersonaName => _localPersonaName;
        public uint ActiveAppId => _activeAppId;
        public string StatusMessageDe => _statusMessageDe;
        public string RelayStatusSummaryDe => _relayStatusSummaryDe;
        public bool HasPendingColdLaunchInvite => _hasPendingColdLaunchInvite;

        public event Action StatusChanged;
        public event Action<CoopInviteDescriptor> ExternalLobbyJoinRequested;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                return;
            }

            Instance = this;
        }

        public void InitializeIfNeeded(CoopRaidConfig config)
        {
            if (_initAttempted)
            {
                return;
            }

            _initAttempted = true;
            CoopRaidConfig cfg = config ?? CoopRaidConfig.Default();
            _activeAppId = cfg.SteamAppId;

            string[] cliArgs = SafeGetCommandLineArgs();
            ParseCommandLineArgs(cliArgs, _activeAppId);

            if (Application.isBatchMode)
            {
                _isSteamInitialized = false;
                _isRelayNetworkReady = false;
                _statusMessageDe = "Batch-Modus aktiv — automatischer LAN-/Direkt-IP-Fallback.";
                _relayStatusSummaryDe = "Offline (BatchMode)";
                NotifyStatusChanged();
                return;
            }

            if (HasOfflineCliSwitch(cliArgs))
            {
                _isSteamInitialized = false;
                _isRelayNetworkReady = false;
                _statusMessageDe = "Steam per Startparameter deaktiviert — LAN-/Direkt-IP-Modus.";
                _relayStatusSummaryDe = "Deaktiviert (--no-cloud)";
                NotifyStatusChanged();
                return;
            }

            if (IsAutomatedTestRunnerActive())
            {
                _isSteamInitialized = false;
                _isRelayNetworkReady = false;
                _statusMessageDe = "Test-Runner aktiv — Steam isoliert (LAN-Fallback).";
                _relayStatusSummaryDe = "Isoliert (Test-Modus)";
                NotifyStatusChanged();
                return;
            }

#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            try
            {
                if (!SteamAPI.IsSteamRunning())
                {
                    _isSteamInitialized = false;
                    _isRelayNetworkReady = false;
                    _statusMessageDe = "Steam-Client läuft nicht — automatischer LAN-/Direkt-IP-Fallback.";
                    _relayStatusSummaryDe = "Steam offline";
                    NotifyStatusChanged();
                    return;
                }

                if (!SteamAPI.Init())
                {
                    _isSteamInitialized = false;
                    _isRelayNetworkReady = false;
                    _statusMessageDe = "SteamAPI.Init fehlgeschlagen (steam_appid.txt / Steam prüfen) — LAN-Fallback aktiv.";
                    _relayStatusSummaryDe = "Steam-Init fehlgeschlagen";
                    NotifyStatusChanged();
                    return;
                }

                _isSteamInitialized = true;
                _localSteamId = SteamUser.GetSteamID().m_SteamID;
                _localPersonaName = SteamFriends.GetPersonaName() ?? "Überlebender";

                uint runtimeAppId = SteamUtils.GetAppID().m_AppId;
                if (runtimeAppId != 0U)
                {
                    _activeAppId = runtimeAppId;
                    if (_hasPendingColdLaunchInvite && _pendingColdLaunchInvite.AppId != _activeAppId)
                    {
                        _pendingColdLaunchInvite = _pendingColdLaunchInvite.WithAppId(_activeAppId);
                    }
                }

                _relayStatusCallback = Callback<SteamRelayNetworkStatus_t>.Create(HandleRelayNetworkStatusChanged);
                _lobbyJoinRequestedCallback = Callback<GameLobbyJoinRequested_t>.Create(HandleGameLobbyJoinRequested);
                _overlayActivatedCallback = Callback<GameOverlayActivated_t>.Create(HandleGameOverlayActivated);

                SteamNetworkingUtils.InitRelayNetworkAccess();
                ESteamNetworkingAvailability avail = SteamNetworkingUtils.GetRelayNetworkStatus(out SteamRelayNetworkStatus_t relayStatus);
                ApplyRelayStatus(avail, relayStatus);

                _statusMessageDe = string.Format(
                    CultureInfo.InvariantCulture,
                    "Steam-Server bereit · {0} (AppID {1})",
                    _localPersonaName,
                    _activeAppId);
                NotifyStatusChanged();
            }
            catch (DllNotFoundException)
            {
                _isSteamInitialized = false;
                _isRelayNetworkReady = false;
                _statusMessageDe = "steam_api64.dll nicht gefunden — LAN-/Direkt-IP-Fallback aktiv.";
                _relayStatusSummaryDe = "DLL fehlt";
                NotifyStatusChanged();
            }
            catch (Exception ex)
            {
                _isSteamInitialized = false;
                _isRelayNetworkReady = false;
                _statusMessageDe = "Steam nicht verfügbar (" + ex.Message + ") — LAN-Fallback aktiv.";
                _relayStatusSummaryDe = "Offline";
                NotifyStatusChanged();
            }
#else
            _isSteamInitialized = false;
            _isRelayNetworkReady = false;
            _statusMessageDe = "Steamworks-SDK in diesem Build deaktiviert — LAN-/Direkt-IP-Modus.";
            _relayStatusSummaryDe = "SDK inaktiv";
            NotifyStatusChanged();
#endif
        }

        public void ParseCommandLineArgs(string[] args, uint fallbackAppId)
        {
            if (CoopInviteDescriptor.TryParseSteamConnectLobbyArgs(args, out CoopInviteDescriptor invite, fallbackAppId))
            {
                _pendingColdLaunchInvite = invite;
                _hasPendingColdLaunchInvite = true;
            }
        }

        public void EnqueueColdLaunchInvite(CoopInviteDescriptor invite)
        {
            if (!invite.IsValid || invite.TransportMode != CoopTransportMode.SteamP2pLobby)
            {
                return;
            }

            _pendingColdLaunchInvite = invite.AppId == 0U ? invite.WithAppId(_activeAppId) : invite;
            _hasPendingColdLaunchInvite = true;
        }

        public bool TryConsumePendingColdLaunchInvite(out CoopInviteDescriptor invite)
        {
            if (!_hasPendingColdLaunchInvite)
            {
                invite = default;
                return false;
            }

            invite = _pendingColdLaunchInvite;
            _pendingColdLaunchInvite = default;
            _hasPendingColdLaunchInvite = false;
            return true;
        }

        /// <summary>
        /// Safely drains pending Steamworks callbacks on the Unity main thread with re-entrancy protection.
        /// Invoked both by Update() and by SteamNetworkingSocketsTransport.OnEarlyUpdate() before message polling
        /// so SDR Connect/Disconnect callbacks strictly precede inbound Data packets for NGO 3.3.0.
        /// </summary>
        public void PumpCallbacks()
        {
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            if (!_isSteamInitialized || _isPumpingCallbacks)
            {
                return;
            }

            _isPumpingCallbacks = true;
            try
            {
                SteamAPI.RunCallbacks();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ZSE SteamRuntime] RunCallbacks exception: " + ex.Message);
            }
            finally
            {
                _isPumpingCallbacks = false;
            }
#endif
        }

        private void Update()
        {
            PumpCallbacks();
        }

        private void OnApplicationQuit()
        {
            ShutdownSteam();
        }

        private void OnDestroy()
        {
            ShutdownSteam();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void ShutdownSteam()
        {
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            if (_relayStatusCallback != null)
            {
                _relayStatusCallback.Dispose();
                _relayStatusCallback = null;
            }

            if (_lobbyJoinRequestedCallback != null)
            {
                _lobbyJoinRequestedCallback.Dispose();
                _lobbyJoinRequestedCallback = null;
            }

            if (_overlayActivatedCallback != null)
            {
                _overlayActivatedCallback.Dispose();
                _overlayActivatedCallback = null;
            }
            _isOverlayActive = false;

            if (_isSteamInitialized)
            {
                _isSteamInitialized = false;
                _isRelayNetworkReady = false;
                try
                {
                    SteamAPI.Shutdown();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ZSE SteamRuntime] SteamAPI.Shutdown exception: " + ex.Message);
                }
            }
#else
            _isSteamInitialized = false;
            _isRelayNetworkReady = false;
#endif
        }

        private static string[] SafeGetCommandLineArgs()
        {
            try
            {
                return Environment.GetCommandLineArgs();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        private static bool HasOfflineCliSwitch(string[] args)
        {
            if (args == null)
            {
                return false;
            }

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "--no-cloud", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "-nosteam", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--no-steam", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsAutomatedTestRunnerActive()
        {
            // Keep live Steam API strictly isolated during Unity Test Runner PlayMode/EditMode execution
            // so tests remain 100% deterministic regardless of whether the local Steam desktop client is open.
            if (GameObject.Find("Code-based tests runner") != null)
            {
                return true;
            }

            int sceneCount = SceneManager.sceneCount;
            for (int i = 0; i < sceneCount; i++)
            {
                Scene s = SceneManager.GetSceneAt(i);
                if (s.IsValid() && s.name != null &&
                    s.name.StartsWith("InitTestScene", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
        private void HandleRelayNetworkStatusChanged(SteamRelayNetworkStatus_t evt)
        {
            ApplyRelayStatus(evt.m_eAvail, evt);
            NotifyStatusChanged();
        }

        private void ApplyRelayStatus(ESteamNetworkingAvailability avail, SteamRelayNetworkStatus_t details)
        {
            _isRelayNetworkReady = avail == ESteamNetworkingAvailability.k_ESteamNetworkingAvailability_Current;
            switch (avail)
            {
                case ESteamNetworkingAvailability.k_ESteamNetworkingAvailability_Current:
                    _relayStatusSummaryDe = "Valve SDR verbunden";
                    break;
                case ESteamNetworkingAvailability.k_ESteamNetworkingAvailability_Attempting:
                case ESteamNetworkingAvailability.k_ESteamNetworkingAvailability_Waiting:
                case ESteamNetworkingAvailability.k_ESteamNetworkingAvailability_Retrying:
                    _relayStatusSummaryDe = "Valve SDR verbindet...";
                    break;
                case ESteamNetworkingAvailability.k_ESteamNetworkingAvailability_Failed:
                case ESteamNetworkingAvailability.k_ESteamNetworkingAvailability_CannotTry:
                case ESteamNetworkingAvailability.k_ESteamNetworkingAvailability_Previously:
                    _relayStatusSummaryDe = "Valve SDR gestört";
                    break;
                default:
                    _relayStatusSummaryDe = "Valve SDR initialisiert...";
                    break;
            }
        }

        private void HandleGameOverlayActivated(GameOverlayActivated_t evt)
        {
            _isOverlayActive = evt.m_bActive != 0;
        }

        private void HandleGameLobbyJoinRequested(GameLobbyJoinRequested_t evt)
        {
            ulong lobbyId = evt.m_steamIDLobby.m_SteamID;
            ulong friendId = evt.m_steamIDFriend.m_SteamID;
            if (lobbyId == 0UL)
            {
                return;
            }

            var invite = new CoopInviteDescriptor(
                CoopTransportMode.SteamP2pLobby,
                lobbyId: lobbyId,
                hostSteamId: friendId,
                appId: _activeAppId);

            Action<CoopInviteDescriptor> handler = ExternalLobbyJoinRequested;
            if (handler != null)
            {
                handler.Invoke(invite);
            }
            else
            {
                EnqueueColdLaunchInvite(invite);
            }
        }
#endif

        private void NotifyStatusChanged()
        {
            StatusChanged?.Invoke();
        }
    }
}
