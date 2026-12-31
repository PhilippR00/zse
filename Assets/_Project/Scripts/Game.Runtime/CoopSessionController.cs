using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Persistent NGO 3.3.0 Listen-Server / Client Co-op Session Controller (2-4 friends PvE).
    /// Supports both Valve Steam Datagram Relay (SteamNetworkingSocketsTransport + Steam Lobbies)
    /// and Direct-IP / LAN fallback (UnityTransport) without ever touching NetcodeConfig.asset auto-bootstrap.
    /// </summary>
    public sealed class CoopSessionController : MonoBehaviour
    {
        private const string LobbyNetworkPrefabResourcePath = "Network/CoopLobbyNetworkState";
        private const float ClientLoadingSafetyTimeoutSeconds = 20f;
        private const float ClientLoadingPostSceneFallbackSeconds = 3.0f;
        private const float ClientLoadingSettleDelaySeconds = 0.14f;

        private readonly CoopLobbyState _lobbyState = new CoopLobbyState();
        private readonly DirectIpCoopTransportBackend _directIpBackend = new DirectIpCoopTransportBackend();
        private readonly SteamP2pCoopTransportBackend _defaultSteamBackend = new SteamP2pCoopTransportBackend();
        private readonly CoopJoinTimeoutTracker _joinTimeoutTracker = new CoopJoinTimeoutTracker();
        private readonly List<CoopFriendLobbyInfo> _discoveredFriendLobbies = new List<CoopFriendLobbyInfo>(8);
        private readonly List<CoopSteamFriendInfo> _onlineSteamFriends = new List<CoopSteamFriendInfo>(16);

        [SerializeField] private GameObject _coopLobbyNetworkPrefab;

        private ZseGameApp _app;
        private ICoopInviteAndTransportBackend _steamBackend;
        private ICoopInviteAndTransportBackend _activeBackend;
        private CoopTransportMode _preferredTransportMode = CoopTransportMode.DirectIp;
        private bool _usingInjectedSteamBackend;

        private NetworkManager _managedNetworkManager;
        private NetworkManager _destroyingNetworkManager;
        private NetworkSceneManager _boundSceneManager;
        private UnityTransport _managedUnityTransport;
        private SteamNetworkingSocketsTransport _managedSteamTransport;
        private CoopLobbyNetworkState _lobbyNetState;
        private bool _ownsNetworkManagerGameObject;
        private bool _callbacksBound;
        private bool _clientSceneLoadingOverlayActive;
        private bool _clientSceneLoadedFallbackBound;
        private float _clientLoadingSafetyDeadline = -1f;
        private float _clientLoadingPostSceneHideDeadline = -1f;
        private int _inNetworkCallbackDepth;
        private bool _isDestroyingOrQuitting;
        private bool _isPendingSteamHost;
        private bool _isPendingSteamJoin;
        private string _lastFeedbackMessage = "Solo-Modus aktiv. Starte eine Freunde-Lobby oder tritt per Steam / IP bei.";
        private bool _lastFeedbackIsWarning;

        public CoopLobbyState LobbyState => _lobbyState;
        public CoopRaidConfig CoopConfig => _app != null ? _app.CoopRaidConfig : CoopRaidConfig.Default();
        public ICoopInviteAndTransportBackend ActiveSteamBackend => EnsureSteamBackend();
        public ICoopInviteAndTransportBackend ActiveTransportBackend => _activeBackend ?? (_activeBackend = ResolveInitialBackend());
        public CoopTransportMode PreferredTransportMode => _preferredTransportMode;
        public CoopInviteDescriptor ActiveInviteDescriptor => _lobbyState.ActiveInvite;
        public string ActiveInviteToken => _lobbyState.IsLobbyActive ? _lobbyState.ActiveInvite.ToInviteToken() : string.Empty;
        public string BackendStatusLabelDe => ActiveSteamBackend.IsAvailable
            ? ActiveSteamBackend.BackendDisplayNameDe
            : _directIpBackend.BackendDisplayNameDe;
        public string SteamDetailedStatusDe => ActiveSteamBackend.DetailedStatusDe;
        public bool IsSteamInviteAvailable => ActiveSteamBackend.IsAvailable;
        public bool IsSteamRelayReady => ActiveSteamBackend.IsRelayNetworkReady;
        public bool IsConnectingOrPending =>
            _isPendingSteamHost ||
            _isPendingSteamJoin ||
            _lobbyState.ConnectionPhase == CoopConnectionPhase.Connecting;
        public float PendingTimeoutRemainingSeconds => _joinTimeoutTracker.RemainingSeconds;
        public IReadOnlyList<CoopFriendLobbyInfo> DiscoveredFriendLobbies => _discoveredFriendLobbies;
        public IReadOnlyList<CoopSteamFriendInfo> OnlineSteamFriends => _onlineSteamFriends;

        public NetworkManager ActiveNetworkManager
        {
            get
            {
                if (_managedNetworkManager != null)
                {
                    return _managedNetworkManager;
                }

                NetworkManager singleton = NetworkManager.Singleton;
                if (singleton != null && singleton != _destroyingNetworkManager && !singleton.ShutdownInProgress)
                {
                    return singleton;
                }

                return null;
            }
        }

        public CoopLobbyNetworkState LobbyNetworkState => _lobbyNetState;
        public string LastFeedbackMessage => _lastFeedbackMessage;
        public bool LastFeedbackIsWarning => _lastFeedbackIsWarning;
        public bool IsNgoListening => ActiveNetworkManager != null && ActiveNetworkManager.IsListening;
        public bool IsHostListening => ActiveNetworkManager != null && ActiveNetworkManager.IsListening && ActiveNetworkManager.IsHost;
        public bool IsClientListening => ActiveNetworkManager != null && ActiveNetworkManager.IsListening && ActiveNetworkManager.IsClient && !ActiveNetworkManager.IsServer;

        public event Action LobbyChanged;
        public event Action<CoopInviteDescriptor> ExternalInviteAccepted;

        private ICoopInviteAndTransportBackend EnsureSteamBackend()
        {
            if (_steamBackend == null)
            {
                BindSteamBackendEvents(_defaultSteamBackend);
                _steamBackend = _defaultSteamBackend;
            }

            return _steamBackend;
        }

        private ICoopInviteAndTransportBackend ResolveInitialBackend()
        {
            ICoopInviteAndTransportBackend steam = EnsureSteamBackend();
            CoopTransportMode resolved = CoopTransportSelectionPolicy.ResolveDefaultTransport(
                CoopConfig,
                steam.IsAvailable,
                Application.isBatchMode);
            _preferredTransportMode = resolved;
            return resolved == CoopTransportMode.SteamP2pLobby ? steam : _directIpBackend;
        }

        public void BindGameApp(ZseGameApp app)
        {
            _app = app;
            ICoopInviteAndTransportBackend steam = EnsureSteamBackend();
            if (!_usingInjectedSteamBackend && ReferenceEquals(steam, _defaultSteamBackend) && _app != null)
            {
                _defaultSteamBackend.BindRuntime(_app.SteamRuntime, _app.CoopRaidConfig);
            }

            _activeBackend = ResolveInitialBackend();
            SyncLocalProfileToLobby();
            NotifyLobbyChanged();
        }

        /// <summary>
        /// Injects a deterministic mock/fake Steam backend for automated PlayMode tests without requiring
        /// a live Steam client or Valve SDR network.
        /// </summary>
        public void InjectSteamBackendForTests(ICoopInviteAndTransportBackend fakeSteamBackend, bool selectIfAvailable = true)
        {
            UnbindSteamBackendEvents(_steamBackend);
            _steamBackend = fakeSteamBackend ?? _defaultSteamBackend;
            _usingInjectedSteamBackend = fakeSteamBackend != null;
            BindSteamBackendEvents(_steamBackend);

            if (selectIfAvailable && _steamBackend.IsAvailable)
            {
                _preferredTransportMode = CoopTransportMode.SteamP2pLobby;
                _activeBackend = _steamBackend;
            }
            else
            {
                _activeBackend = ResolveInitialBackend();
            }

            NotifyLobbyChanged();
        }

        public CoopActionResult SetPreferredTransportMode(CoopTransportMode mode)
        {
            if (_lobbyState.IsLobbyActive || IsConnectingOrPending)
            {
                const string busyMsg = "Transport-Modus kann während einer aktiven Lobby oder Verbindung nicht gewechselt werden.";
                SetFeedback(busyMsg, isWarning: true);
                NotifyLobbyChanged();
                return new CoopActionResult(false, "SESSION_ACTIVE", busyMsg);
            }

            if (mode == CoopTransportMode.SteamP2pLobby)
            {
                ICoopInviteAndTransportBackend steam = EnsureSteamBackend();
                if (!steam.IsAvailable)
                {
                    _preferredTransportMode = CoopTransportMode.DirectIp;
                    _activeBackend = _directIpBackend;
                    const string offlineMsg = "Steam-Client nicht aktiv — bleibe im DIREKT-IP / LAN-Modus.";
                    SetFeedback(offlineMsg, isWarning: true);
                    NotifyLobbyChanged();
                    return new CoopActionResult(false, "STEAM_SDK_UNAVAILABLE", offlineMsg);
                }

                _preferredTransportMode = CoopTransportMode.SteamP2pLobby;
                _activeBackend = steam;
                SetFeedback("Transport auf STEAM-SERVER (Valve SDR) umgestellt — kein Port-Forwarding nötig.", isWarning: false);
                NotifyLobbyChanged();
                return new CoopActionResult(true, "TRANSPORT_STEAM_SELECTED", _lastFeedbackMessage);
            }

            _preferredTransportMode = CoopTransportMode.DirectIp;
            _activeBackend = _directIpBackend;
            SetFeedback("Transport auf DIREKTVERBINDUNG (IP / LAN) umgestellt.", isWarning: false);
            NotifyLobbyChanged();
            return new CoopActionResult(true, "TRANSPORT_DIRECT_IP_SELECTED", _lastFeedbackMessage);
        }

        public bool TryProcessPendingColdLaunchInvite()
        {
            if (_app == null || _app.SteamRuntimeOrNull == null)
            {
                return false;
            }

            if (!_app.SteamRuntimeOrNull.TryConsumePendingColdLaunchInvite(out CoopInviteDescriptor invite))
            {
                return false;
            }

            HandleExternalInviteJoinRequested(invite);
            return true;
        }

        private void Update()
        {
            if (_clientSceneLoadingOverlayActive)
            {
                float now = Time.realtimeSinceStartup;
                bool postSceneExpired = _clientLoadingPostSceneHideDeadline > 0f && now >= _clientLoadingPostSceneHideDeadline;
                bool safetyExpired = _clientLoadingSafetyDeadline > 0f && now >= _clientLoadingSafetyDeadline;
                if (postSceneExpired || safetyExpired)
                {
                    HideClientLoadingOverlay();
                }
            }

            if (_joinTimeoutTracker.IsActive && _joinTimeoutTracker.Tick(Time.unscaledDeltaTime))
            {
                string target = string.IsNullOrWhiteSpace(_joinTimeoutTracker.TargetDescription)
                    ? "Steam-Server"
                    : _joinTimeoutTracker.TargetDescription;
                ShutdownTransportAndLobby(silent: true);
                SetFeedback(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Verbindung zu {0} hat das Zeitlimit ({1:0}s) überschritten. Bitte erneut versuchen oder DIREKT-IP nutzen.",
                        target,
                        _joinTimeoutTracker.TimeoutSeconds),
                    isWarning: true);
                NotifyLobbyChanged();
            }
        }

        private void OnDestroy()
        {
            _isDestroyingOrQuitting = true;
            UnbindSteamBackendEvents(_steamBackend);
            ShutdownTransportAndLobby(silent: true);
        }

        private void OnApplicationQuit()
        {
            _isDestroyingOrQuitting = true;
            ShutdownTransportAndLobby(silent: true);
        }

        public CoopActionResult StartHostLobby(ushort port = CoopLobbyState.DefaultPort)
        {
            if (_preferredTransportMode == CoopTransportMode.SteamP2pLobby && ActiveSteamBackend.IsAvailable)
            {
                return StartSteamHostLobby();
            }

            return StartDirectIpHostLobby(port);
        }

        public CoopActionResult StartSteamHostLobby()
        {
            ICoopInviteAndTransportBackend steam = EnsureSteamBackend();
            if (!steam.IsAvailable)
            {
                const string offlineMsg = "Steam-Client ist nicht aktiv — starte Steam oder wechsle auf DIREKT-IP / LAN.";
                SetFeedback(offlineMsg, isWarning: true);
                NotifyLobbyChanged();
                return new CoopActionResult(false, "STEAM_SDK_UNAVAILABLE", offlineMsg);
            }

            if (IsNgoListening || _lobbyState.IsLobbyActive || IsConnectingOrPending)
            {
                ShutdownTransportAndLobby(silent: true);
            }

            _preferredTransportMode = CoopTransportMode.SteamP2pLobby;
            _activeBackend = steam;
            _isPendingSteamHost = true;

            CoopJoinRequest hostProfile = BuildLocalJoinRequest();
            string sectorId = _app != null ? _app.SelectedSectorId : ProfileSaveRecord.DefaultSectorId;
            RaidTimeOfDayPreset tod = _app != null ? _app.SelectedTimeOfDay : RaidTimeOfDayPreset.LateAutumnDay;

            _joinTimeoutTracker.Begin(CoopConfig.SteamJoinTimeoutSeconds, "Steam-Lobby");
            RefreshOnlineSteamFriends();
            SetFeedback("Erstelle Steam-Freunde-Lobby über Valve-Server (SDR)...", isWarning: false);
            NotifyLobbyChanged();

            steam.BeginStartHost(
                CoopLobbyState.DefaultAddress,
                CoopConfig.DefaultDirectIpPort,
                hostProfile.DisplayName,
                sectorId,
                tod,
                CoopConfig.MaxPlayers);

            return new CoopActionResult(true, "STEAM_HOST_STARTING", _lastFeedbackMessage);
        }

        public CoopActionResult StartDirectIpHostLobby(ushort port = CoopLobbyState.DefaultPort)
        {
            if (!CoopLobbyState.TryValidateEndpoint(CoopLobbyState.DefaultAddress, port, out string ip, out ushort validPort, out string err))
            {
                SetFeedback(err, isWarning: true);
                return new CoopActionResult(false, "INVALID_ENDPOINT", err);
            }

            if (IsNgoListening || _lobbyState.IsLobbyActive || IsConnectingOrPending)
            {
                ShutdownTransportAndLobby(silent: true);
            }

            _preferredTransportMode = CoopTransportMode.DirectIp;
            _activeBackend = _directIpBackend;

            EnsureNetworkManagerAndTransport(CoopTransportMode.DirectIp, ip, validPort, listenAllInterfaces: true, targetHostSteamId: 0UL);
            BindNetworkCallbacks(_managedNetworkManager);

            bool started = false;
            try
            {
                started = _managedNetworkManager.StartHost();
            }
            catch (Exception ex)
            {
                SetFeedback($"Host-Start fehlgeschlagen: {ex.Message}", isWarning: true);
                ShutdownTransportAndLobby(silent: true);
                return new CoopActionResult(false, "NGO_START_HOST_FAILED", _lastFeedbackMessage);
            }

            if (!started)
            {
                string msg = $"Port {validPort} konnte nicht gebunden werden (bereits belegt?).";
                SetFeedback(msg, isWarning: true);
                ShutdownTransportAndLobby(silent: true);
                return new CoopActionResult(false, "PORT_BIND_FAILED", msg);
            }

            SpawnOrBindLobbyNetworkObjectAsHost();

            CoopJoinRequest hostProfile = BuildLocalJoinRequest();
            string sectorId = _app != null ? _app.SelectedSectorId : ProfileSaveRecord.DefaultSectorId;
            RaidTimeOfDayPreset tod = _app != null ? _app.SelectedTimeOfDay : RaidTimeOfDayPreset.LateAutumnDay;

            CoopConnectionResult backendRes = _directIpBackend.StartHost(ip, validPort, hostProfile.DisplayName, sectorId, CoopConfig.MaxPlayers);

            CoopActionResult res = _lobbyState.StartHosting(
                _managedNetworkManager.LocalClientId,
                hostProfile,
                sectorId,
                tod,
                ip,
                validPort,
                CoopTransportMode.DirectIp,
                lobbyId: 0UL,
                hostSteamId: 0UL,
                appId: 0U);

            if (backendRes.Succeeded)
            {
                _lobbyState.SetTransportAndInvite(CoopTransportMode.DirectIp, 0UL, 0UL, 0U);
            }

            PushLobbyToNetworkIfHost();
            SetFeedback(res.MessageDe, isWarning: !res.Succeeded);
            NotifyLobbyChanged();
            return res;
        }

        public CoopActionResult JoinByInviteToken(string tokenOrAddress, ushort fallbackPort = CoopLobbyState.DefaultPort)
        {
            string trimmed = tokenOrAddress != null ? tokenOrAddress.Trim() : string.Empty;
            if (!string.IsNullOrEmpty(trimmed) &&
                !trimmed.StartsWith("+connect_lobby", StringComparison.OrdinalIgnoreCase) &&
                !trimmed.Contains(":", StringComparison.Ordinal) &&
                !trimmed.Contains("://", StringComparison.Ordinal))
            {
                return JoinLobbyByAddress(trimmed, fallbackPort);
            }

            if (!CoopInviteDescriptor.TryParseInviteToken(trimmed, out CoopInviteDescriptor invite, out string parseErr))
            {
                SetFeedback(parseErr, isWarning: true);
                NotifyLobbyChanged();
                return new CoopActionResult(false, "INVALID_INVITE_TOKEN", parseErr);
            }

            if (invite.TransportMode == CoopTransportMode.SteamP2pLobby)
            {
                return JoinSteamLobby(invite);
            }

            return JoinLobbyByAddress(invite.DirectIpAddress, invite.Port);
        }

        public CoopActionResult JoinSteamLobby(CoopInviteDescriptor invite)
        {
            ICoopInviteAndTransportBackend steam = EnsureSteamBackend();
            if (!steam.IsAvailable)
            {
                const string msg = "Steam-Beitritt benötigt einen laufenden Steam-Client. Lokal bitte Direkt-IP / zse-lan:// nutzen.";
                SetFeedback(msg, isWarning: true);
                NotifyLobbyChanged();
                return new CoopActionResult(false, "STEAM_SDK_UNAVAILABLE", msg);
            }

            if (invite.LobbyId == 0UL)
            {
                const string msg = "Ungültige Steam-Lobby-ID im Einladungs-Link.";
                SetFeedback(msg, isWarning: true);
                NotifyLobbyChanged();
                return new CoopActionResult(false, "INVALID_INVITE_TOKEN", msg);
            }

            if (IsNgoListening || _lobbyState.IsLobbyActive || IsConnectingOrPending)
            {
                ShutdownTransportAndLobby(silent: true);
            }

            _preferredTransportMode = CoopTransportMode.SteamP2pLobby;
            _activeBackend = steam;
            _isPendingSteamJoin = true;

            uint effectiveAppId = invite.AppId != 0U ? invite.AppId : steam.ActiveAppId;
            CoopJoinRequest localProfile = BuildLocalJoinRequest();
            CoopActionResult beginRes = _lobbyState.BeginClientConnecting(
                CoopLobbyState.DefaultAddress,
                CoopConfig.DefaultDirectIpPort,
                pendingLocalClientId: 1UL,
                localProfile,
                CoopTransportMode.SteamP2pLobby,
                lobbyId: invite.LobbyId,
                hostSteamId: invite.HostSteamId,
                appId: effectiveAppId);

            _joinTimeoutTracker.Begin(
                CoopConfig.SteamJoinTimeoutSeconds,
                string.Format(CultureInfo.InvariantCulture, "Steam-Lobby {0}", invite.LobbyId));

            SetFeedback("Verbinde über Steam-Server (Valve SDR)...", isWarning: false);
            NotifyLobbyChanged();

            steam.BeginJoinByInvite(invite.WithAppId(effectiveAppId));
            return beginRes;
        }

        public CoopActionResult JoinFriendLobby(CoopFriendLobbyInfo friendLobby)
        {
            CoopActionResult preCheck = CoopSteamLobbyValidator.ValidatePreJoinFriendLobby(friendLobby);
            if (!preCheck.Succeeded)
            {
                SetFeedback(preCheck.MessageDe, isWarning: true);
                NotifyLobbyChanged();
                return preCheck;
            }

            return JoinSteamLobby(friendLobby.ToInviteDescriptor());
        }

        public void RefreshFriendLobbies()
        {
            ICoopInviteAndTransportBackend steam = EnsureSteamBackend();
            if (!steam.IsAvailable)
            {
                _discoveredFriendLobbies.Clear();
                _onlineSteamFriends.Clear();
                SetFeedback("Steam-Client nicht aktiv — keine Steam-Freunde-Lobbies abrufbar.", isWarning: true);
                NotifyLobbyChanged();
                return;
            }

            RefreshOnlineSteamFriends();
            steam.RequestRefreshFriendLobbies();
        }

        public void RefreshOnlineSteamFriends()
        {
            _onlineSteamFriends.Clear();
            if (ActiveSteamBackend is SteamP2pCoopTransportBackend realSteam && realSteam.IsAvailable)
            {
                List<CoopSteamFriendInfo> friends = realSteam.CollectOnlineSteamFriends();
                for (int i = 0; i < friends.Count; i++)
                {
                    _onlineSteamFriends.Add(friends[i]);
                }
            }
        }

        public CoopActionResult InviteSteamFriend(ulong friendSteamId, string friendName)
        {
            if (_lobbyState.IsLobbyActive && _lobbyState.IsRaidInProgress)
            {
                const string inRaidMsg = "Während eines laufenden Raids können keine weiteren Freunde eingeladen werden.";
                SetFeedback(inRaidMsg, isWarning: true);
                NotifyLobbyChanged();
                return new CoopActionResult(false, "RAID_IN_PROGRESS", inRaidMsg);
            }

            if (_lobbyState.IsLobbyActive && _lobbyState.MemberCount >= CoopLobbyState.MaxPlayers)
            {
                const string fullMsg = "Die Co-op-Lobby ist bereits voll (4/4 Spieler).";
                SetFeedback(fullMsg, isWarning: true);
                NotifyLobbyChanged();
                return new CoopActionResult(false, "LOBBY_FULL", fullMsg);
            }

            if (ActiveSteamBackend is SteamP2pCoopTransportBackend realSteam)
            {
                CoopActionResult res = realSteam.TryInviteSteamFriendToActiveLobby(friendSteamId, friendName);
                SetFeedback(res.MessageDe, isWarning: !res.Succeeded);
                NotifyLobbyChanged();
                return res;
            }

            const string noRealSteam = "Direkt-Einladung über Steam-Freundesliste ist nur im aktiven Steam-Modus verfügbar.";
            SetFeedback(noRealSteam, isWarning: true);
            NotifyLobbyChanged();
            return new CoopActionResult(false, "STEAM_BACKEND_NOT_REAL", noRealSteam);
        }

        public CoopActionResult RequestFriendInvite()
        {
            ICoopInviteAndTransportBackend backend = (_lobbyState.TransportMode == CoopTransportMode.SteamP2pLobby && ActiveSteamBackend.IsAvailable)
                ? ActiveSteamBackend
                : (ActiveSteamBackend.IsAvailable && !_lobbyState.IsLobbyActive ? ActiveSteamBackend : _directIpBackend);

            RefreshOnlineSteamFriends();
            CoopActionResult res = backend.RequestOpenFriendInviteOverlay(_lobbyState.ActiveInvite);
            SetFeedback(res.MessageDe, isWarning: !res.Succeeded);
            NotifyLobbyChanged();
            return res;
        }

        public CoopActionResult CopyActiveInviteTokenToClipboard()
        {
            string token = ActiveInviteToken;
            if (string.IsNullOrWhiteSpace(token))
            {
                const string noLobbyMsg = "Starte zuerst eine Co-op-Lobby, um einen Einladungs-Link zu kopieren.";
                SetFeedback(noLobbyMsg, isWarning: true);
                NotifyLobbyChanged();
                return new CoopActionResult(false, "NO_ACTIVE_LOBBY", noLobbyMsg);
            }

            GUIUtility.systemCopyBuffer = token;
            string okMsg = string.Format(CultureInfo.InvariantCulture, "Einladungs-Link in Zwischenablage kopiert: {0}", token);
            SetFeedback(okMsg, isWarning: false);
            NotifyLobbyChanged();
            return new CoopActionResult(true, "INVITE_TOKEN_COPIED", okMsg);
        }

        public CoopActionResult CancelPendingConnection()
        {
            if (!IsConnectingOrPending)
            {
                return StopCoopSession();
            }

            ShutdownTransportAndLobby(silent: true);
            const string msg = "Verbindungsvorgang abgebrochen — zurück im Solo-Modus.";
            SetFeedback(msg, isWarning: false);
            NotifyLobbyChanged();
            return new CoopActionResult(true, "CONNECTION_CANCELLED", msg);
        }

        public CoopActionResult JoinLobbyByAddress(string ipAddress, ushort port = CoopLobbyState.DefaultPort)
        {
            if (!CoopLobbyState.TryValidateEndpoint(ipAddress, port, out string ip, out ushort validPort, out string err))
            {
                SetFeedback(err, isWarning: true);
                return new CoopActionResult(false, "INVALID_ENDPOINT", err);
            }

            if (IsNgoListening || _lobbyState.IsLobbyActive || IsConnectingOrPending)
            {
                ShutdownTransportAndLobby(silent: true);
            }

            _preferredTransportMode = CoopTransportMode.DirectIp;
            _activeBackend = _directIpBackend;

            EnsureNetworkManagerAndTransport(CoopTransportMode.DirectIp, ip, validPort, listenAllInterfaces: false, targetHostSteamId: 0UL);
            BindNetworkCallbacks(_managedNetworkManager);

            CoopJoinRequest localProfile = BuildLocalJoinRequest();
            CoopActionResult beginRes = _lobbyState.BeginClientConnecting(ip, validPort, pendingLocalClientId: 1UL, localProfile);

            bool started = false;
            try
            {
                started = _managedNetworkManager.StartClient();
            }
            catch (Exception ex)
            {
                SetFeedback($"Verbindung fehlgeschlagen: {ex.Message}", isWarning: true);
                ShutdownTransportAndLobby(silent: true);
                return new CoopActionResult(false, "NGO_START_CLIENT_FAILED", _lastFeedbackMessage);
            }

            if (!started)
            {
                string msg = $"Client-Start für {ip}:{validPort} fehlgeschlagen.";
                SetFeedback(msg, isWarning: true);
                ShutdownTransportAndLobby(silent: true);
                return new CoopActionResult(false, "NGO_CLIENT_REFUSED", msg);
            }

            BindSceneManagerCallbacks(_managedNetworkManager);
            _joinTimeoutTracker.Begin(CoopConfig.SteamJoinTimeoutSeconds, string.Format(CultureInfo.InvariantCulture, "{0}:{1}", ip, validPort));
            SetFeedback(beginRes.MessageDe, isWarning: false);
            NotifyLobbyChanged();
            return beginRes;
        }

        public CoopActionResult StopCoopSession()
        {
            bool wasHost = _lobbyState.IsHost;
            ShutdownTransportAndLobby(silent: false);
            string msg = wasHost
                ? "Co-op-Lobby beendet — zurück im Solo-Modus."
                : "Verbindung zur Lobby getrennt — zurück im Solo-Modus.";
            SetFeedback(msg, isWarning: false);
            NotifyLobbyChanged();
            return new CoopActionResult(true, "SESSION_STOPPED", msg);
        }

        public CoopActionResult ToggleLocalReady()
        {
            if (!_lobbyState.IsLobbyActive && _lobbyState.ConnectionPhase != CoopConnectionPhase.Connecting)
            {
                const string soloMsg = "Starte zuerst eine Lobby oder tritt einer bei, um den Bereit-Status zu setzen.";
                SetFeedback(soloMsg, isWarning: true);
                return new CoopActionResult(false, "NOT_IN_LOBBY", soloMsg);
            }

            CoopLobbyMember local = _lobbyState.FindMemberByClientId(_lobbyState.LocalClientId);
            bool nextReady = local == null || !local.IsReady;

            if (_lobbyState.IsHost)
            {
                CoopActionResult res = _lobbyState.TrySetReady(_lobbyState.LocalClientId, nextReady);
                PushLobbyToNetworkIfHost();
                SetFeedback(res.MessageDe, isWarning: !res.Succeeded);
                NotifyLobbyChanged();
                return res;
            }

            if (_lobbyNetState != null && _lobbyNetState.IsSpawned)
            {
                _lobbyNetState.RequestToggleReadyServerRpc(nextReady);
                string msg = nextReady ? "Bereitschaft an Host gemeldet..." : "Warte-Status an Host gemeldet...";
                SetFeedback(msg, isWarning: false);
                NotifyLobbyChanged();
                return new CoopActionResult(true, "READY_REQUEST_SENT", msg);
            }

            SetFeedback("Keine aktive Verbindung zum Host-Lobby-Objekt.", isWarning: true);
            return new CoopActionResult(false, "NO_HOST_LINK", _lastFeedbackMessage);
        }

        public CoopActionResult KickMember(ulong targetClientId)
        {
            if (!_lobbyState.IsHost)
            {
                const string msg = "Nur der Host kann Mitspieler entfernen.";
                SetFeedback(msg, isWarning: true);
                return new CoopActionResult(false, "NOT_HOST", msg);
            }

            CoopActionResult res = _lobbyState.TryKickMember(_lobbyState.HostClientId, targetClientId);
            if (res.Succeeded)
            {
                if (_managedNetworkManager != null && _managedNetworkManager.IsServer &&
                    targetClientId != _managedNetworkManager.LocalClientId)
                {
                    _managedNetworkManager.DisconnectClient(targetClientId);
                }

                PushLobbyToNetworkIfHost();
                PushActiveSteamMetadataIfHost();
            }

            SetFeedback(res.MessageDe, isWarning: !res.Succeeded);
            NotifyLobbyChanged();
            return res;
        }

        public void SyncHostMissionSelection(string sectorId, RaidTimeOfDayPreset timeOfDay)
        {
            if (!_lobbyState.IsHost)
            {
                return;
            }

            CoopActionResult res = _lobbyState.TrySetHostMissionSettings(_lobbyState.HostClientId, sectorId, timeOfDay);
            if (res.Succeeded)
            {
                PushLobbyToNetworkIfHost();
                PushActiveSteamMetadataIfHost();
                NotifyLobbyChanged();
            }
        }

        public void SyncLocalProfileToLobby()
        {
            if (!_lobbyState.IsLobbyActive)
            {
                return;
            }

            CoopJoinRequest req = BuildLocalJoinRequest();
            if (_lobbyState.IsHost)
            {
                _lobbyState.TryUpdateMemberProfile(_lobbyState.LocalClientId, req);
                PushLobbyToNetworkIfHost();
                NotifyLobbyChanged();
            }
            else if (_lobbyNetState != null && _lobbyNetState.IsSpawned)
            {
                _lobbyNetState.SubmitClientProfileServerRpc(
                    req.DisplayName,
                    req.PlayerLevel,
                    req.Xp,
                    req.RaidsCompleted,
                    req.LoadoutSummary,
                    req.IsInfectedInHub,
                    req.HasVehicleUnlocked);
            }
        }

        public CoopStartCheck EvaluateCoopDeployReadiness(SectorDeployCheck hostSectorCheck)
        {
            if (!_lobbyState.IsLobbyActive)
            {
                return new CoopStartCheck(hostSectorCheck.CanDeploy, hostSectorCheck.ReasonCode, hostSectorCheck.ReasonMessageDe);
            }

            return _lobbyState.EvaluateStartCoopRaid(_lobbyState.LocalClientId, hostSectorCheck);
        }

        public bool TryDeployCoopSquad(SectorDefinition sector, SectorDeployCheck hostSectorCheck, bool loadScene = true)
        {
            if (!_lobbyState.IsHost)
            {
                SetFeedback("Nur der Host kann den gemeinsamen Einsatz starten.", isWarning: true);
                NotifyLobbyChanged();
                return false;
            }

            CoopActionResult res = _lobbyState.BeginCoopRaid(_lobbyState.HostClientId, hostSectorCheck);
            if (!res.Succeeded)
            {
                SetFeedback(res.MessageDe, isWarning: true);
                NotifyLobbyChanged();
                return false;
            }

            PushLobbyToNetworkIfHost();
            PushActiveSteamMetadataIfHost();
            SetFeedback($"Trupp-Einsatz in {sector.DisplayName} gestartet!", isWarning: false);
            NotifyLobbyChanged();

            if (loadScene && sector != null && !string.IsNullOrWhiteSpace(sector.SceneName))
            {
                RaidTimeOfDayPreset tod = _app != null ? _app.SelectedTimeOfDay : _lobbyState.SelectedTimeOfDay;
                NetworkManager nm = ActiveNetworkManager;
                if (nm != null && nm.IsListening && nm.IsServer && nm.SceneManager != null)
                {
                    SceneLoadingContext loadingCtx = SceneLoadingContext.CreateForSectorDeploy(sector, tod, isCoop: true);
                    SceneLoadingOverlayController.BeginCoopSceneTransition(nm, sector.SceneName, loadingCtx);
                }
                else
                {
                    SceneLoadingContext loadingCtx = SceneLoadingContext.CreateForSectorDeploy(sector, tod, isCoop: false);
                    SceneLoadingOverlayController.LoadSoloScene(sector.SceneName, loadingCtx);
                }
            }

            return true;
        }

        public void NotifyReturnedToHub()
        {
            if (_lobbyState.IsLobbyActive)
            {
                _lobbyState.ReturnLobbyFromRaid();
                SyncLocalProfileToLobby();
                PushLobbyToNetworkIfHost();
                PushActiveSteamMetadataIfHost();
                PushActiveSteamRichPresenceIfClient();
                NotifyLobbyChanged();
            }
        }

        public CoopJoinRequest BuildLocalJoinRequest()
        {
            ProfileSaveRecord active = _app != null ? _app.ActiveProfile : null;
            HubRaidSession session = _app != null ? _app.Session : null;

            string displayName = active != null ? active.DisplayName : "Überlebender";
            int xp = session != null && session.Profile != null ? session.Profile.Xp : (active != null ? active.Xp : 0);
            CrewAndSkillsConfig csCfg = _app != null && _app.CrewAndSkillsConfig != null
                ? _app.CrewAndSkillsConfig
                : CrewAndSkillsConfig.Default();
            int level = csCfg.ComputePlayerLevel(xp);
            int raids = session != null && session.Profile != null ? session.Profile.RaidsCompleted : (active != null ? active.RaidsCompleted : 0);
            bool infected = session != null && session.Profile != null && session.Profile.IsInfectedInHub;
            bool vehicle = session != null && session.Profile != null && session.Profile.VehicleUnlocked;

            LoadoutSelection loadout = _app != null ? _app.SelectedLoadout : default;
            ItemsAndLoadoutsConfig cfg = session != null ? session.Config : ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = _app != null && _app.WeaponCatalog != null
                ? _app.WeaponCatalog
                : (session != null ? session.WeaponCatalog : WeaponCatalogConfig.Default());
            PlayerProfileState profile = session != null ? session.Profile : null;
            bool inRaid = session != null && session.Phase == GameLoopPhase.InRaid;
            string slot1Id = loadout.Slot1WeaponId;
            string slot2Id = loadout.Slot2WeaponId;
            bool takeSlot1 = loadout.TakeSlot1 && !string.IsNullOrWhiteSpace(slot1Id) &&
                             (inRaid || profile == null || profile.Stash.GetCount(slot1Id) > 0);
            bool sameWeapon = takeSlot1 && string.Equals(slot1Id, slot2Id, StringComparison.Ordinal);
            bool takeSlot2 = loadout.TakeSlot2 && !string.IsNullOrWhiteSpace(slot2Id) &&
                             (inRaid || profile == null || profile.Stash.GetCount(slot2Id) >= (sameWeapon ? 2 : 1));
            string summary = WeaponUiFormatter.FormatCoopDualSlotWeaponsLoadoutSummary(
                takeSlot1,
                slot1Id,
                loadout.Slot1Attachments,
                takeSlot2,
                slot2Id,
                loadout.Slot2Attachments,
                cfg,
                wCat);

            return new CoopJoinRequest(displayName, level, xp, raids, summary, infected, vehicle);
        }

        public void NotifyLobbyNetworkStateSpawned(CoopLobbyNetworkState spawned)
        {
            NetworkManager nm = ActiveNetworkManager;
            if (spawned == null || spawned.IsServer || _lobbyState.IsHost || (nm != null && nm.IsServer))
            {
                return;
            }

            if (nm != null && spawned.NetworkManager != null && spawned.NetworkManager != nm)
            {
                return;
            }

            if (_lobbyNetState != spawned)
            {
                UnbindLobbyNetEvents(_lobbyNetState);
                _lobbyNetState = spawned;
                BindLobbyNetEvents(_lobbyNetState);
            }

            if (nm != null && nm.IsConnectedClient && _lobbyNetState.IsSpawned)
            {
                BindSceneManagerCallbacks(nm);
                _joinTimeoutTracker.Complete();
                CoopJoinRequest req = BuildLocalJoinRequest();
                _lobbyNetState.SubmitClientProfileServerRpc(
                    req.DisplayName,
                    req.PlayerLevel,
                    req.Xp,
                    req.RaidsCompleted,
                    req.LoadoutSummary,
                    req.IsInfectedInHub,
                    req.HasVehicleUnlocked);
                ApplyReplicatedLobbyToClientState();
                NotifyLobbyChanged();
            }
        }

        private void BindSteamBackendEvents(ICoopInviteAndTransportBackend backend)
        {
            if (backend == null)
            {
                return;
            }

            backend.ExternalInviteJoinRequested -= HandleExternalInviteJoinRequested;
            backend.HostStarted -= HandleSteamHostStarted;
            backend.JoinCompleted -= HandleSteamJoinCompleted;
            backend.FriendLobbiesRefreshed -= HandleFriendLobbiesRefreshed;
            backend.StatusChanged -= HandleSteamBackendStatusChanged;

            backend.ExternalInviteJoinRequested += HandleExternalInviteJoinRequested;
            backend.HostStarted += HandleSteamHostStarted;
            backend.JoinCompleted += HandleSteamJoinCompleted;
            backend.FriendLobbiesRefreshed += HandleFriendLobbiesRefreshed;
            backend.StatusChanged += HandleSteamBackendStatusChanged;
        }

        private void UnbindSteamBackendEvents(ICoopInviteAndTransportBackend backend)
        {
            if (backend == null)
            {
                return;
            }

            backend.ExternalInviteJoinRequested -= HandleExternalInviteJoinRequested;
            backend.HostStarted -= HandleSteamHostStarted;
            backend.JoinCompleted -= HandleSteamJoinCompleted;
            backend.FriendLobbiesRefreshed -= HandleFriendLobbiesRefreshed;
            backend.StatusChanged -= HandleSteamBackendStatusChanged;
        }

        private void HandleSteamBackendStatusChanged()
        {
            if (!_lobbyState.IsLobbyActive && !IsConnectingOrPending)
            {
                _activeBackend = ResolveInitialBackend();
            }

            NotifyLobbyChanged();
        }

        private void HandleExternalInviteJoinRequested(CoopInviteDescriptor invite)
        {
            if (!invite.IsValid)
            {
                return;
            }

            bool inActiveRaid = (_app != null && _app.Session != null && _app.Session.Phase == GameLoopPhase.InRaid) ||
                                _lobbyState.IsRaidInProgress;
            if (inActiveRaid && _app != null)
            {
                if (invite.TransportMode == CoopTransportMode.SteamP2pLobby)
                {
                    _app.SteamRuntime.EnqueueColdLaunchInvite(invite);
                }

                ShutdownTransportAndLobby(silent: true);
                SetFeedback("Steam-Einladung erhalten — kehre sicher zum Bunker zurück, um der Lobby beizutreten...", isWarning: false);
                NotifyLobbyChanged();
                _app.ReturnToHubBunker(loadScene: true);
                return;
            }

            if (_app != null && _app.ActiveProfile == null)
            {
                _app.CreateProfile(ProfileCatalogState.DefaultDisplayName);
            }

            ExternalInviteAccepted?.Invoke(invite);

            if (invite.TransportMode == CoopTransportMode.SteamP2pLobby)
            {
                JoinSteamLobby(invite);
            }
            else
            {
                JoinLobbyByAddress(invite.DirectIpAddress, invite.Port);
            }
        }

        private void HandleSteamHostStarted(CoopConnectionResult result)
        {
            if (!_isPendingSteamHost)
            {
                return;
            }

            _isPendingSteamHost = false;
            _joinTimeoutTracker.Complete();

            if (!result.Succeeded || !result.InviteDescriptor.IsValid)
            {
                ShutdownTransportAndLobby(silent: true);
                SetFeedback(
                    string.IsNullOrWhiteSpace(result.MessageDe)
                        ? "Steam-Lobby konnte nicht erstellt werden."
                        : result.MessageDe,
                    isWarning: true);
                NotifyLobbyChanged();
                return;
            }

            CoopInviteDescriptor desc = result.InviteDescriptor;

            // In real Steam sessions, switch NGO to SteamNetworkingSocketsTransport (Valve SDR).
            // In isolated PlayMode tests with an injected fake Steam backend (no live Steam client),
            // bind NGO locally on UnityTransport so NGO Host + LobbyNetworkState still run deterministically!
            bool useLiveSdrTransport = !_usingInjectedSteamBackend;
            if (useLiveSdrTransport)
            {
                EnsureNetworkManagerAndTransport(
                    CoopTransportMode.SteamP2pLobby,
                    CoopLobbyState.DefaultAddress,
                    CoopConfig.DefaultDirectIpPort,
                    listenAllInterfaces: true,
                    targetHostSteamId: 0UL);
            }
            else
            {
                EnsureNetworkManagerAndTransport(
                    CoopTransportMode.DirectIp,
                    CoopLobbyState.DefaultAddress,
                    0,
                    listenAllInterfaces: false,
                    targetHostSteamId: 0UL);
            }

            BindNetworkCallbacks(_managedNetworkManager);

            bool started = false;
            try
            {
                started = _managedNetworkManager.StartHost();
            }
            catch (Exception ex)
            {
                SetFeedback($"Steam-Host-Start fehlgeschlagen: {ex.Message}", isWarning: true);
                ShutdownTransportAndLobby(silent: true);
                NotifyLobbyChanged();
                return;
            }

            if (!started)
            {
                SetFeedback("NGO-Host über Steam-Server (SDR) konnte nicht gestartet werden.", isWarning: true);
                ShutdownTransportAndLobby(silent: true);
                NotifyLobbyChanged();
                return;
            }

            SpawnOrBindLobbyNetworkObjectAsHost();

            CoopJoinRequest hostProfile = BuildLocalJoinRequest();
            string sectorId = _app != null ? _app.SelectedSectorId : ProfileSaveRecord.DefaultSectorId;
            RaidTimeOfDayPreset tod = _app != null ? _app.SelectedTimeOfDay : RaidTimeOfDayPreset.LateAutumnDay;

            _lobbyState.StartHosting(
                _managedNetworkManager.LocalClientId,
                hostProfile,
                sectorId,
                tod,
                CoopLobbyState.DefaultAddress,
                CoopConfig.DefaultDirectIpPort,
                CoopTransportMode.SteamP2pLobby,
                lobbyId: desc.LobbyId,
                hostSteamId: desc.HostSteamId,
                appId: desc.AppId != 0U ? desc.AppId : ActiveSteamBackend.ActiveAppId);

            PushLobbyToNetworkIfHost();
            PushActiveSteamMetadataIfHost();
            RefreshOnlineSteamFriends();
            SetFeedback(result.MessageDe, isWarning: false);
            NotifyLobbyChanged();
        }

        private void HandleSteamJoinCompleted(CoopConnectionResult result)
        {
            if (!_isPendingSteamJoin)
            {
                return;
            }

            _isPendingSteamJoin = false;

            if (!result.Succeeded || result.InviteDescriptor.HostSteamId == 0UL)
            {
                _joinTimeoutTracker.Cancel();
                ShutdownTransportAndLobby(silent: true);
                SetFeedback(
                    string.IsNullOrWhiteSpace(result.MessageDe)
                        ? "Beitritt zur Steam-Lobby fehlgeschlagen."
                        : result.MessageDe,
                    isWarning: true);
                NotifyLobbyChanged();
                return;
            }

            CoopInviteDescriptor desc = result.InviteDescriptor;
            _lobbyState.SetTransportAndInvite(
                CoopTransportMode.SteamP2pLobby,
                desc.LobbyId,
                desc.HostSteamId,
                desc.AppId != 0U ? desc.AppId : ActiveSteamBackend.ActiveAppId);

            if (_usingInjectedSteamBackend)
            {
                // Fake backend test mode: keep Connecting + timeout tracker active without opening native Steam sockets.
                SetFeedback(result.MessageDe, isWarning: false);
                NotifyLobbyChanged();
                return;
            }

            EnsureNetworkManagerAndTransport(
                CoopTransportMode.SteamP2pLobby,
                CoopLobbyState.DefaultAddress,
                CoopConfig.DefaultDirectIpPort,
                listenAllInterfaces: false,
                targetHostSteamId: desc.HostSteamId);
            BindNetworkCallbacks(_managedNetworkManager);

            bool started = false;
            try
            {
                started = _managedNetworkManager.StartClient();
            }
            catch (Exception ex)
            {
                SetFeedback($"Steam-SDR-Verbindung fehlgeschlagen: {ex.Message}", isWarning: true);
                ShutdownTransportAndLobby(silent: true);
                NotifyLobbyChanged();
                return;
            }

            if (!started)
            {
                SetFeedback("Verbindung zum Steam-Host über Valve SDR abgelehnt.", isWarning: true);
                ShutdownTransportAndLobby(silent: true);
                NotifyLobbyChanged();
                return;
            }

            BindSceneManagerCallbacks(_managedNetworkManager);
            SetFeedback(result.MessageDe, isWarning: false);
            NotifyLobbyChanged();
        }

        private void HandleFriendLobbiesRefreshed(IReadOnlyList<CoopFriendLobbyInfo> lobbies)
        {
            _discoveredFriendLobbies.Clear();
            if (lobbies != null)
            {
                for (int i = 0; i < lobbies.Count; i++)
                {
                    _discoveredFriendLobbies.Add(lobbies[i]);
                }
            }

            NotifyLobbyChanged();
        }

        private void PushActiveSteamMetadataIfHost()
        {
            if (!_lobbyState.IsHost || _lobbyState.TransportMode != CoopTransportMode.SteamP2pLobby)
            {
                return;
            }

            ActiveSteamBackend.UpdateLobbyMetadata(
                _lobbyState.SelectedSectorId,
                _lobbyState.SelectedTimeOfDay,
                _lobbyState.IsRaidInProgress,
                _lobbyState.MemberCount,
                CoopConfig.MaxPlayers);
        }

        private void PushActiveSteamRichPresenceIfClient()
        {
            if (!_lobbyState.IsClient || _lobbyState.TransportMode != CoopTransportMode.SteamP2pLobby)
            {
                return;
            }

            int maxPlayers = Math.Max(1, CoopConfig.MaxPlayers);
            int players = Math.Clamp(_lobbyState.MemberCount, 1, maxPlayers);
            string statusTxt = _lobbyState.IsRaidInProgress
                ? string.Format(CultureInfo.InvariantCulture, "Im Einsatz ({0}/{1})", players, maxPlayers)
                : string.Format(CultureInfo.InvariantCulture, "In der Bunker-Lobby ({0}/{1})", players, maxPlayers);
            ulong joinableLobbyId = _lobbyState.IsRaidInProgress ? 0UL : _lobbyState.ActiveInvite.LobbyId;
            ActiveSteamBackend.SetRichPresence(statusTxt, joinableLobbyId, players, maxPlayers);
        }

        /// <summary>
        /// Builds the canonical NGO NetworkConfig shared by both Co-op Host and Clients so
        /// NetworkConfig.GetConfig() always produces an identical ForceSamePrefabs hash regardless
        /// of whether a peer previously loaded a Raid scene (whose NetworkManager carries DefaultNetworkPrefabs).
        /// </summary>
        public static NetworkConfig CreateCanonicalCoopNetworkConfig(NetworkTransport transport)
        {
            return new NetworkConfig
            {
                ProtocolVersion = 0,
                NetworkTransport = transport,
                PlayerPrefab = null,
                Prefabs = new NetworkPrefabs(),
                TickRate = 30,
                ConnectionApproval = false,
                ForceSamePrefabs = true,
                EnableSceneManagement = true,
                EnsureNetworkVariableLengthSafety = false,
                RpcHashSize = HashSize.VarIntFourBytes
            };
        }

        private void EnsureNetworkManagerAndTransport(
            CoopTransportMode transportMode,
            string address,
            ushort port,
            bool listenAllInterfaces,
            ulong targetHostSteamId)
        {
            NetworkManager nm = _managedNetworkManager;
            if (nm != null && (nm == _destroyingNetworkManager || nm.ShutdownInProgress))
            {
                nm = null;
            }

            if (nm == null)
            {
                NetworkManager candidate = NetworkManager.Singleton;
                if (candidate != null &&
                    candidate != _destroyingNetworkManager &&
                    !candidate.ShutdownInProgress &&
                    !candidate.IsListening)
                {
                    nm = candidate;
                }
            }

            if (nm == null)
            {
                var nmGo = new GameObject("ZseCoopNetworkManager");
                DontDestroyOnLoad(nmGo);
                _managedUnityTransport = nmGo.AddComponent<UnityTransport>();
                _managedSteamTransport = nmGo.AddComponent<SteamNetworkingSocketsTransport>();
                nm = nmGo.AddComponent<NetworkManager>();
                nm.SetSingleton();
                NetworkTransport selectedTransport = transportMode == CoopTransportMode.SteamP2pLobby
                    ? (NetworkTransport)_managedSteamTransport
                    : _managedUnityTransport;
                nm.NetworkConfig = CreateCanonicalCoopNetworkConfig(selectedTransport);
                nm.ConnectionApprovalCallback = null;
                _managedNetworkManager = nm;
                _ownsNetworkManagerGameObject = true;
            }
            else
            {
                _managedNetworkManager = nm;
                _managedUnityTransport = nm.GetComponent<UnityTransport>() ?? nm.gameObject.AddComponent<UnityTransport>();
                _managedSteamTransport = nm.GetComponent<SteamNetworkingSocketsTransport>() ?? nm.gameObject.AddComponent<SteamNetworkingSocketsTransport>();

                NetworkTransport selectedTransport = transportMode == CoopTransportMode.SteamP2pLobby
                    ? (NetworkTransport)_managedSteamTransport
                    : _managedUnityTransport;
                if (!nm.IsListening)
                {
                    // Issue #248: Replace any stale NetworkConfig (e.g. from a leftover Map01..Map06 scene
                    // NetworkManager carrying DefaultNetworkPrefabs.asset) with the canonical Co-op config
                    // so Host and Client never fail ConnectionRequestMessage.CompareConfig().
                    nm.NetworkConfig = CreateCanonicalCoopNetworkConfig(selectedTransport);
                    nm.ConnectionApprovalCallback = null;
                }
                else if (nm.NetworkConfig != null)
                {
                    nm.NetworkConfig.NetworkTransport = selectedTransport;
                    nm.NetworkConfig.EnableSceneManagement = true;
                }
            }

            if (transportMode == CoopTransportMode.SteamP2pLobby)
            {
                _managedSteamTransport.MaxConnections = Math.Max(1, CoopConfig.MaxPlayers - 1);
                _managedSteamTransport.ConfigureClientTarget(targetHostSteamId, SteamNetworkingSocketsTransport.DefaultVirtualPort);
            }
            else
            {
                if (listenAllInterfaces)
                {
                    _managedUnityTransport.SetConnectionData(address, port, "0.0.0.0");
                }
                else
                {
                    _managedUnityTransport.SetConnectionData(address, port);
                }
            }

            RegisterCoopNetworkPrefabs(_managedNetworkManager);
        }

        private GameObject ResolveLobbyNetworkPrefab()
        {
            if (_coopLobbyNetworkPrefab == null)
            {
                _coopLobbyNetworkPrefab = Resources.Load<GameObject>(LobbyNetworkPrefabResourcePath);
            }

            return _coopLobbyNetworkPrefab;
        }

        private void RegisterCoopNetworkPrefabs(NetworkManager nm)
        {
            if (nm == null)
            {
                return;
            }

            GameObject lobbyPrefab = ResolveLobbyNetworkPrefab();
            if (lobbyPrefab == null)
            {
                return;
            }

            bool alreadyRegistered = false;
            if (nm.NetworkConfig != null && nm.NetworkConfig.Prefabs != null)
            {
                var list = nm.NetworkConfig.Prefabs.Prefabs;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].Prefab == lobbyPrefab)
                    {
                        alreadyRegistered = true;
                        break;
                    }
                }
            }

            if (!alreadyRegistered)
            {
                nm.AddNetworkPrefab(lobbyPrefab);
            }
        }

        private void SpawnOrBindLobbyNetworkObjectAsHost()
        {
            if (_managedNetworkManager == null || !_managedNetworkManager.IsServer)
            {
                return;
            }

            if (_lobbyNetState == null)
            {
                GameObject lobbyPrefab = ResolveLobbyNetworkPrefab();
                GameObject lobbyGo = lobbyPrefab != null
                    ? Instantiate(lobbyPrefab)
                    : new GameObject("ZseCoopLobbyNetworkState");
                lobbyGo.name = "ZseCoopLobbyNetworkState";
                DontDestroyOnLoad(lobbyGo);

                NetworkObject netObj = lobbyGo.GetComponent<NetworkObject>() ?? lobbyGo.AddComponent<NetworkObject>();
                _lobbyNetState = lobbyGo.GetComponent<CoopLobbyNetworkState>() ?? lobbyGo.AddComponent<CoopLobbyNetworkState>();
                BindLobbyNetEvents(_lobbyNetState);
                netObj.Spawn(destroyWithScene: false);
            }
            else
            {
                BindLobbyNetEvents(_lobbyNetState);
                NetworkObject netObj = _lobbyNetState.GetComponent<NetworkObject>();
                if (netObj != null && !netObj.IsSpawned)
                {
                    netObj.Spawn(destroyWithScene: false);
                }
            }
        }

        private void BindNetworkCallbacks(NetworkManager nm)
        {
            if (nm == null || _callbacksBound)
            {
                return;
            }

            nm.OnClientConnectedCallback += HandleNgoClientConnected;
            nm.OnClientDisconnectCallback += HandleNgoClientDisconnected;
            nm.OnServerStopped += HandleNgoServerStopped;
            _callbacksBound = true;
        }

        private void UnbindNetworkCallbacks(NetworkManager nm)
        {
            if (nm == null || !_callbacksBound)
            {
                return;
            }

            nm.OnClientConnectedCallback -= HandleNgoClientConnected;
            nm.OnClientDisconnectCallback -= HandleNgoClientDisconnected;
            nm.OnServerStopped -= HandleNgoServerStopped;
            _callbacksBound = false;
        }

        private void BindLobbyNetEvents(CoopLobbyNetworkState netState)
        {
            if (netState == null)
            {
                return;
            }

            netState.ReplicatedLobbyChanged -= HandleClientReplicatedLobbyChanged;
            netState.ClientProfileSubmittedOnServer -= HandleServerReceivedClientProfile;
            netState.ClientReadyToggledOnServer -= HandleServerReceivedClientReady;

            netState.ReplicatedLobbyChanged += HandleClientReplicatedLobbyChanged;
            netState.ClientProfileSubmittedOnServer += HandleServerReceivedClientProfile;
            netState.ClientReadyToggledOnServer += HandleServerReceivedClientReady;
        }

        private void UnbindLobbyNetEvents(CoopLobbyNetworkState netState)
        {
            if (netState == null)
            {
                return;
            }

            netState.ReplicatedLobbyChanged -= HandleClientReplicatedLobbyChanged;
            netState.ClientProfileSubmittedOnServer -= HandleServerReceivedClientProfile;
            netState.ClientReadyToggledOnServer -= HandleServerReceivedClientReady;
        }

        private void BindSceneManagerCallbacks(NetworkManager nm)
        {
            if (nm == null || nm.IsServer || nm.SceneManager == null)
            {
                return;
            }

            if (_boundSceneManager == nm.SceneManager)
            {
                return;
            }

            UnbindSceneManagerCallbacks();
            _boundSceneManager = nm.SceneManager;
            _boundSceneManager.OnSceneEvent += HandleNgoSceneEvent;
        }

        private void UnbindSceneManagerCallbacks()
        {
            if (_boundSceneManager != null)
            {
                _boundSceneManager.OnSceneEvent -= HandleNgoSceneEvent;
                _boundSceneManager = null;
            }
        }

        private void BindClientSceneLoadedFallback()
        {
            if (_clientSceneLoadedFallbackBound)
            {
                return;
            }

            SceneManager.sceneLoaded += HandleClientSceneLoadedFallback;
            _clientSceneLoadedFallbackBound = true;
        }

        private void UnbindClientSceneLoadedFallback()
        {
            if (_clientSceneLoadedFallbackBound)
            {
                SceneManager.sceneLoaded -= HandleClientSceneLoadedFallback;
                _clientSceneLoadedFallbackBound = false;
            }
        }

        private void HandleNgoSceneEvent(SceneEvent sceneEvent)
        {
            _inNetworkCallbackDepth++;
            try
            {
                if (sceneEvent == null)
                {
                    return;
                }

                NetworkManager nm = ActiveNetworkManager;
                if (nm == null || !nm.IsListening || nm.IsServer)
                {
                    return;
                }

                if (sceneEvent.SceneEventType == SceneEventType.Load && !string.IsNullOrWhiteSpace(sceneEvent.SceneName))
                {
                    if (Application.isBatchMode)
                    {
                        return;
                    }

                    string sceneName = sceneEvent.SceneName.Trim();
                    string hubSceneName = _app != null ? _app.HubSceneName : ZseGameApp.DefaultHubSceneName;
                    bool isReturnToHub = string.Equals(sceneName, hubSceneName, StringComparison.OrdinalIgnoreCase);

                    SceneLoadingContext loadingCtx;
                    if (isReturnToHub)
                    {
                        loadingCtx = SceneLoadingContext.CreateForReturnToHub(isCoop: true);
                    }
                    else
                    {
                        SectorCatalogConfig catalog = _app != null && _app.SectorCatalog != null
                            ? _app.SectorCatalog
                            : SectorCatalogConfig.Default();
                        SectorDefinition sector = catalog != null ? catalog.FindBySceneName(sceneName) : null;
                        RaidTimeOfDayPreset tod = _lobbyState.IsClient
                            ? _lobbyState.SelectedTimeOfDay
                            : (_app != null ? _app.SelectedTimeOfDay : RaidTimeOfDayPreset.LateAutumnDay);
                        loadingCtx = SceneLoadingContext.CreateForSectorDeploy(sector, tod, isCoop: true);
                    }

                    // Show the overlay directly without calling BeginCoopSceneTransition on clients:
                    // BeginCoopSceneTransition invokes SceneManager.LoadScene synchronously when !IsServer,
                    // which would abort NGO's asynchronous NetworkSceneManager load.
                    SceneLoadingOverlayController overlay = SceneLoadingOverlayController.EnsureInstance();
                    if (overlay != null)
                    {
                        overlay.Show(loadingCtx);
                        _clientSceneLoadingOverlayActive = true;
                        _clientLoadingSafetyDeadline = Time.realtimeSinceStartup + ClientLoadingSafetyTimeoutSeconds;
                        _clientLoadingPostSceneHideDeadline = -1f;
                        BindClientSceneLoadedFallback();
                    }
                }
                else if (sceneEvent.SceneEventType == SceneEventType.LoadEventCompleted && _clientSceneLoadingOverlayActive)
                {
                    float hideAt = Time.realtimeSinceStartup + ClientLoadingSettleDelaySeconds;
                    if (_clientLoadingPostSceneHideDeadline <= 0f || hideAt < _clientLoadingPostSceneHideDeadline)
                    {
                        _clientLoadingPostSceneHideDeadline = hideAt;
                    }
                }
            }
            finally
            {
                _inNetworkCallbackDepth--;
            }
        }

        private void HandleClientSceneLoadedFallback(Scene scene, LoadSceneMode mode)
        {
            if (!_clientSceneLoadingOverlayActive)
            {
                return;
            }

            float fallbackHideAt = Time.realtimeSinceStartup + ClientLoadingPostSceneFallbackSeconds;
            if (_clientLoadingPostSceneHideDeadline <= 0f || fallbackHideAt < _clientLoadingPostSceneHideDeadline)
            {
                _clientLoadingPostSceneHideDeadline = fallbackHideAt;
            }
        }

        private void HideClientLoadingOverlay()
        {
            UnbindClientSceneLoadedFallback();
            _clientLoadingSafetyDeadline = -1f;
            _clientLoadingPostSceneHideDeadline = -1f;
            if (!_clientSceneLoadingOverlayActive)
            {
                return;
            }

            _clientSceneLoadingOverlayActive = false;
            if (SceneLoadingOverlayController.Instance != null)
            {
                SceneLoadingOverlayController.Instance.Hide();
            }
        }

        private void HandleNgoClientConnected(ulong clientId)
        {
            _inNetworkCallbackDepth++;
            try
            {
                NetworkManager nm = ActiveNetworkManager;
                if (nm == null)
                {
                    return;
                }

                if (nm.IsServer)
                {
                    if (clientId != nm.LocalClientId)
                    {
                        CoopActionResult addRes = _lobbyState.TryAddClient(
                            clientId,
                            new CoopJoinRequest($"Freund #{clientId}", 1, 0, 0, "Verbindet...", false));
                        if (!addRes.Succeeded)
                        {
                            nm.DisconnectClient(clientId);
                            return;
                        }

                        PushLobbyToNetworkIfHost();
                        PushActiveSteamMetadataIfHost();
                        SetFeedback(addRes.MessageDe, isWarning: false);
                        NotifyLobbyChanged();
                    }

                    return;
                }

                // Connected as remote Client -> complete timeout tracker, find spawned CoopLobbyNetworkState and send profile
                if (clientId == nm.LocalClientId)
                {
                    BindSceneManagerCallbacks(nm);
                    _joinTimeoutTracker.Complete();
                    if (_lobbyNetState == null)
                    {
                        _lobbyNetState = FindAnyObjectByType<CoopLobbyNetworkState>();
                        BindLobbyNetEvents(_lobbyNetState);
                    }

                    if (_lobbyNetState != null && _lobbyNetState.IsSpawned)
                    {
                        CoopJoinRequest req = BuildLocalJoinRequest();
                        _lobbyNetState.SubmitClientProfileServerRpc(
                            req.DisplayName,
                            req.PlayerLevel,
                            req.Xp,
                            req.RaidsCompleted,
                            req.LoadoutSummary,
                            req.IsInfectedInHub,
                            req.HasVehicleUnlocked);
                        ApplyReplicatedLobbyToClientState();
                    }

                    SetFeedback("Mit Co-op-Host verbunden.", isWarning: false);
                    NotifyLobbyChanged();
                }
            }
            finally
            {
                _inNetworkCallbackDepth--;
            }
        }

        private void HandleNgoClientDisconnected(ulong clientId)
        {
            _inNetworkCallbackDepth++;
            try
            {
                NetworkManager nm = ActiveNetworkManager;
                if (nm != null && nm.IsServer)
                {
                    if (clientId != nm.LocalClientId)
                    {
                        CoopActionResult res = _lobbyState.HandleMemberDisconnected(clientId);
                        string hostFeedback = res.MessageDe;
                        if (!res.Succeeded && string.Equals(res.ReasonCode, "MEMBER_NOT_FOUND", StringComparison.Ordinal))
                        {
                            string handshakeDetail = FormatHandshakeDisconnectDetail(nm, clientId);
                            hostFeedback = string.Format(CultureInfo.InvariantCulture, "{0} ({1})", res.MessageDe, handshakeDetail);
                            ulong configHash = nm.NetworkConfig != null ? nm.NetworkConfig.GetConfig(false) : 0UL;
                            int prefabCount = nm.NetworkConfig != null && nm.NetworkConfig.Prefabs != null && nm.NetworkConfig.Prefabs.Prefabs != null
                                ? nm.NetworkConfig.Prefabs.Prefabs.Count
                                : 0;
                            NetworkTransport activeTransport = nm.NetworkConfig != null ? nm.NetworkConfig.NetworkTransport : null;
                            string transportEvt = activeTransport != null ? activeTransport.DisconnectEvent.ToString() : "None";
                            string transportMsg = activeTransport != null ? activeTransport.DisconnectEventMessage : string.Empty;
                            Debug.LogWarning(string.Format(
                                CultureInfo.InvariantCulture,
                                "[ZSE Coop] Handshake-Trennung vor Lobby-Beitritt: clientId={0}, configHash={1}, prefabs={2}, transportEvent={3}, transportMsg='{4}', disconnectReason='{5}'.",
                                clientId,
                                configHash,
                                prefabCount,
                                transportEvt,
                                transportMsg,
                                nm.DisconnectReason));
                        }

                        // Clean up active Raid participant & remote 3D avatar if disconnecting mid-raid or mid-load.
                        RaidAuthorityNetworkState raidNet = FindAnyObjectByType<RaidAuthorityNetworkState>();
                        if (raidNet != null)
                        {
                            raidNet.RemoveRemoteSquadPoseAsHost(clientId);
                        }

                        RaidGameCoordinator raidCoord = FindAnyObjectByType<RaidGameCoordinator>();
                        if (raidCoord != null)
                        {
                            // MS3-05: Route through NotifyClientDisconnectedOnHost so caches, wipe outcomes, and softlock checks run.
                            raidCoord.NotifyClientDisconnectedOnHost(clientId);
                        }

                        PushLobbyToNetworkIfHost();
                        PushActiveSteamMetadataIfHost();
                        SetFeedback(hostFeedback, isWarning: true);
                        NotifyLobbyChanged();
                    }

                    return;
                }

                // Client lost connection to host (or Host closed lobby / cancelled raid)
                if (nm != null && clientId != nm.LocalClientId)
                {
                    return;
                }

                bool wasConnecting = _lobbyState.ConnectionPhase == CoopConnectionPhase.Connecting;
                bool wasInRaid = !wasConnecting && (
                                 _lobbyState.IsRaidInProgress ||
                                 (_app != null && _app.Session != null && _app.Session.Phase == GameLoopPhase.InRaid) ||
                                 IsActiveSceneARaidSectorScene());
                string disconnectDetail = nm != null && nm.NetworkConfig != null && nm.NetworkConfig.NetworkTransport != null
                    ? nm.NetworkConfig.NetworkTransport.DisconnectEventMessage
                    : string.Empty;

                ShutdownTransportAndLobby(silent: true);

                string feedbackMsg;
                if (wasInRaid)
                {
                    feedbackMsg = "Verbindung zum Host während des Raids verloren — Ausrüstung gesichert, Rückkehr zum Solo-Bunker.";
                }
                else if (wasConnecting)
                {
                    feedbackMsg = string.IsNullOrWhiteSpace(disconnectDetail)
                        ? "Verbindung zum Host fehlgeschlagen oder abgelehnt — zurück im Solo-Modus."
                        : string.Format(CultureInfo.InvariantCulture, "Verbindung fehlgeschlagen ({0}) — zurück im Solo-Modus.", disconnectDetail);
                }
                else
                {
                    feedbackMsg = "Host hat die Lobby geschlossen oder Verbindung getrennt — zurück im Solo-Modus.";
                }

                SetFeedback(feedbackMsg, isWarning: true);
                NotifyLobbyChanged();

                if (wasInRaid && _app != null)
                {
                    Time.timeScale = 1f;
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                    _app.ReturnToHubBunker(loadScene: true);
                }
            }
            finally
            {
                _inNetworkCallbackDepth--;
            }
        }

        private void HandleNgoServerStopped(bool _)
        {
            _inNetworkCallbackDepth++;
            try
            {
                if (_lobbyState.IsLobbyActive || IsConnectingOrPending)
                {
                    bool wasClientInRaid = _lobbyState.IsClient && _lobbyState.IsRaidInProgress;
                    ShutdownTransportAndLobby(silent: true);
                    SetFeedback("Co-op-Sitzung beendet — zurück im Solo-Modus.", isWarning: true);
                    NotifyLobbyChanged();

                    if (wasClientInRaid && _app != null)
                    {
                        _app.ReturnToHubBunker(loadScene: true);
                    }
                }
            }
            finally
            {
                _inNetworkCallbackDepth--;
            }
        }

        private void HandleServerReceivedClientProfile(ulong senderClientId, CoopJoinRequest request)
        {
            if (!_lobbyState.IsHost)
            {
                return;
            }

            CoopActionResult res = _lobbyState.TryAddClient(senderClientId, request);
            PushLobbyToNetworkIfHost();
            PushActiveSteamMetadataIfHost();
            SetFeedback(res.MessageDe, isWarning: !res.Succeeded);
            NotifyLobbyChanged();
        }

        private void HandleServerReceivedClientReady(ulong senderClientId, bool ready)
        {
            if (!_lobbyState.IsHost)
            {
                return;
            }

            CoopActionResult res = _lobbyState.TrySetReady(senderClientId, ready);
            PushLobbyToNetworkIfHost();
            SetFeedback(res.MessageDe, isWarning: !res.Succeeded);
            NotifyLobbyChanged();
        }

        private void HandleClientReplicatedLobbyChanged()
        {
            ApplyReplicatedLobbyToClientState();
        }

        private void ApplyReplicatedLobbyToClientState()
        {
            NetworkManager nm = ActiveNetworkManager;
            if (_lobbyNetState == null || nm == null || nm.IsServer)
            {
                return;
            }

            CoopLobbyHeaderNetData header = _lobbyNetState.Header.Value;
            List<CoopLobbyMember> slots = _lobbyNetState.ReadReplicatedSlots();
            _lobbyState.ApplyHostSnapshotAsClient(
                nm.LocalClientId,
                NetworkManager.ServerClientId,
                header.SelectedSectorId,
                (RaidTimeOfDayPreset)header.TimeOfDayPreset,
                header.IsRaidInProgress,
                slots);

            PushActiveSteamRichPresenceIfClient();
            NotifyLobbyChanged();
        }

        private void PushLobbyToNetworkIfHost()
        {
            if (_lobbyNetState != null && _lobbyNetState.IsSpawned && _lobbyNetState.IsServer)
            {
                _lobbyNetState.PushAuthoritativeLobby(_lobbyState);
            }
        }

        private void ShutdownTransportAndLobby(bool silent)
        {
            _isPendingSteamHost = false;
            _isPendingSteamJoin = false;
            _joinTimeoutTracker.Cancel();

            NetworkManager nm = _managedNetworkManager;
            UnbindSceneManagerCallbacks();
            HideClientLoadingOverlay();
            UnbindNetworkCallbacks(nm);

            if (_lobbyNetState != null)
            {
                _lobbyNetState.ReplicatedLobbyChanged -= HandleClientReplicatedLobbyChanged;
                _lobbyNetState.ClientProfileSubmittedOnServer -= HandleServerReceivedClientProfile;
                _lobbyNetState.ClientReadyToggledOnServer -= HandleServerReceivedClientReady;

                if (_lobbyNetState.IsSpawned && nm != null && nm.IsServer)
                {
                    NetworkObject netObj = _lobbyNetState.GetComponent<NetworkObject>();
                    if (netObj != null && netObj.IsSpawned)
                    {
                        netObj.Despawn(destroy: true);
                    }
                }
                else if (_lobbyNetState.gameObject != null)
                {
                    Destroy(_lobbyNetState.gameObject);
                }

                _lobbyNetState = null;
            }

            bool isActiveNgo = nm != null && (nm.IsListening || nm.IsServer || nm.IsClient);
            if (isActiveNgo)
            {
                nm.Shutdown(discardMessageQueue: true);
            }

            bool canDestroyImmediately = _ownsNetworkManagerGameObject &&
                                         nm != null &&
                                         nm.gameObject != null &&
                                         !_isDestroyingOrQuitting &&
                                         _inNetworkCallbackDepth == 0 &&
                                         nm.gameObject.activeInHierarchy;

            if (canDestroyImmediately)
            {
                _destroyingNetworkManager = nm;
                DestroyImmediate(nm.gameObject);
                _managedNetworkManager = null;
                _managedUnityTransport = null;
                _managedSteamTransport = null;
                _ownsNetworkManagerGameObject = false;
            }
            else
            {
                if (_managedUnityTransport != null && (nm == null || nm.ShutdownInProgress))
                {
                    _managedUnityTransport.Shutdown();
                }

                if (_managedSteamTransport != null)
                {
                    _managedSteamTransport.Shutdown();
                }

                if (_ownsNetworkManagerGameObject && nm != null)
                {
                    _destroyingNetworkManager = nm;
                    Destroy(nm.gameObject);
                    _managedNetworkManager = null;
                    _managedUnityTransport = null;
                    _managedSteamTransport = null;
                    _ownsNetworkManagerGameObject = false;
                }
                else if (!_ownsNetworkManagerGameObject)
                {
                    // Clear references to unowned scene NetworkManagers (e.g. leftover Map01..Map06 singleton)
                    // so immediate same-frame restarts skip it while ShutdownInProgress is true.
                    _managedNetworkManager = null;
                    _managedUnityTransport = null;
                    _managedSteamTransport = null;
                }
            }

            _directIpBackend.Shutdown();
            ActiveSteamBackend.Shutdown();
            _lobbyState.ResetToSolo();

            if (!silent)
            {
                NotifyLobbyChanged();
            }
        }

        private static string FormatHandshakeDisconnectDetail(NetworkManager nm, ulong clientId)
        {
            string reason = nm != null ? nm.DisconnectReason : string.Empty;
            NetworkTransport transport = nm != null && nm.NetworkConfig != null ? nm.NetworkConfig.NetworkTransport : null;
            string transportMsg = transport != null ? transport.DisconnectEventMessage : string.Empty;
            string detail = !string.IsNullOrWhiteSpace(transportMsg) ? transportMsg.Trim() : (reason != null ? reason.Trim() : string.Empty);
            if (detail.Length > 120)
            {
                detail = detail.Substring(0, 120) + "...";
            }

            return string.IsNullOrEmpty(detail)
                ? string.Format(CultureInfo.InvariantCulture, "Client #{0} · Handshake abgebrochen", clientId)
                : string.Format(CultureInfo.InvariantCulture, "Client #{0} · {1}", clientId, detail);
        }

        private bool IsActiveSceneARaidSectorScene()
        {
            string activeScene = SceneManager.GetActiveScene().name;
            if (string.IsNullOrWhiteSpace(activeScene))
            {
                return false;
            }

            SectorCatalogConfig catalog = _app != null ? _app.SectorCatalog : null;
            if (catalog != null && catalog.Sectors != null)
            {
                for (int i = 0; i < catalog.Sectors.Count; i++)
                {
                    if (string.Equals(catalog.Sectors[i].SceneName, activeScene, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }

                return false;
            }

            return activeScene.StartsWith("Map", StringComparison.Ordinal);
        }

        private void SetFeedback(string message, bool isWarning)
        {
            _lastFeedbackMessage = message ?? string.Empty;
            _lastFeedbackIsWarning = isWarning;
        }

        private void NotifyLobbyChanged()
        {
            LobbyChanged?.Invoke();
        }
    }
}
