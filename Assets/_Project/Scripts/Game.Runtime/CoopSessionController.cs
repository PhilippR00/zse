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
    /// Respects DisableAutomaticBootstrap in NetcodeConfig.asset (never creates background worlds until invoked)
    /// and guarantees clean UDP socket shutdown on leave/stop/destroy without Port-7979 conflicts.
    /// </summary>
    public sealed class CoopSessionController : MonoBehaviour
    {
        private const string LobbyNetworkPrefabResourcePath = "Network/CoopLobbyNetworkState";

        private readonly CoopLobbyState _lobbyState = new CoopLobbyState();
        private readonly DirectIpCoopTransportBackend _directIpBackend = new DirectIpCoopTransportBackend();
        private readonly SteamP2pCoopTransportBackend _steamBackend = new SteamP2pCoopTransportBackend();

        [SerializeField] private GameObject _coopLobbyNetworkPrefab;

        private ZseGameApp _app;
        private ICoopInviteAndTransportBackend _activeBackend;
        private NetworkManager _managedNetworkManager;
        private NetworkManager _destroyingNetworkManager;
        private UnityTransport _managedTransport;
        private CoopLobbyNetworkState _lobbyNetState;
        private bool _ownsNetworkManagerGameObject;
        private bool _callbacksBound;
        private string _lastFeedbackMessage = "Solo-Modus aktiv. Starte eine Freunde-Lobby oder tritt per IP & Port bei.";
        private bool _lastFeedbackIsWarning;

        public CoopLobbyState LobbyState => _lobbyState;
        public ICoopInviteAndTransportBackend ActiveTransportBackend => _activeBackend ?? (_activeBackend = ResolveInitialBackend());
        public CoopInviteDescriptor ActiveInviteDescriptor => _lobbyState.ActiveInvite;
        public string ActiveInviteToken => _lobbyState.IsLobbyActive ? _lobbyState.ActiveInvite.ToInviteToken() : string.Empty;
        public string BackendStatusLabelDe => ActiveTransportBackend.BackendDisplayNameDe;
        public bool IsSteamInviteAvailable => _steamBackend.IsAvailable;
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

        private ICoopInviteAndTransportBackend ResolveInitialBackend()
        {
            CoopRaidConfig cfg = JsonConfigLoader.LoadCoopRaidConfig(null);
            if (cfg.SteamTransportEnabledByDefault && _steamBackend.IsAvailable)
            {
                return _steamBackend;
            }

            return _directIpBackend;
        }

        public void BindGameApp(ZseGameApp app)
        {
            _app = app;
            _activeBackend ??= ResolveInitialBackend();
            SyncLocalProfileToLobby();
        }

        private void OnDestroy()
        {
            ShutdownTransportAndLobby(silent: true);
        }

        private void OnApplicationQuit()
        {
            ShutdownTransportAndLobby(silent: true);
        }

        public CoopActionResult StartHostLobby(ushort port = CoopLobbyState.DefaultPort)
        {
            if (!CoopLobbyState.TryValidateEndpoint(CoopLobbyState.DefaultAddress, port, out string ip, out ushort validPort, out string err))
            {
                SetFeedback(err, isWarning: true);
                return new CoopActionResult(false, "INVALID_ENDPOINT", err);
            }

            if (IsNgoListening)
            {
                ShutdownTransportAndLobby(silent: true);
            }

            EnsureNetworkManagerAndTransport(ip, validPort, listenAllInterfaces: true);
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

            ICoopInviteAndTransportBackend backend = ActiveTransportBackend;
            CoopConnectionResult backendRes = backend.StartHost(ip, validPort, hostProfile.DisplayName, sectorId, CoopLobbyState.MaxPlayers);

            CoopActionResult res = _lobbyState.StartHosting(
                _managedNetworkManager.LocalClientId,
                hostProfile,
                sectorId,
                tod,
                ip,
                validPort,
                backendRes.Succeeded ? backendRes.TransportMode : CoopTransportMode.DirectIp,
                backendRes.Succeeded ? backendRes.InviteDescriptor.LobbyId : 0UL,
                backendRes.Succeeded ? backendRes.InviteDescriptor.HostSteamId : 0UL);

            if (backendRes.Succeeded)
            {
                _lobbyState.SetTransportAndInvite(
                    backendRes.TransportMode,
                    backendRes.InviteDescriptor.LobbyId,
                    backendRes.InviteDescriptor.HostSteamId);
            }

            PushLobbyToNetworkIfHost();
            SetFeedback(res.MessageDe, isWarning: !res.Succeeded);
            NotifyLobbyChanged();
            return res;
        }

        public CoopActionResult JoinByInviteToken(string tokenOrAddress, ushort fallbackPort = CoopLobbyState.DefaultPort)
        {
            string trimmed = tokenOrAddress != null ? tokenOrAddress.Trim() : string.Empty;
            if (!string.IsNullOrEmpty(trimmed) && !trimmed.Contains(":", StringComparison.Ordinal) && !trimmed.Contains("://", StringComparison.Ordinal))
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
                CoopConnectionResult steamRes = _steamBackend.JoinByInvite(invite);
                SetFeedback(steamRes.MessageDe, isWarning: !steamRes.Succeeded);
                NotifyLobbyChanged();
                return new CoopActionResult(steamRes.Succeeded, steamRes.ReasonCode, steamRes.MessageDe);
            }

            return JoinLobbyByAddress(invite.DirectIpAddress, invite.Port);
        }

        public CoopActionResult RequestFriendInvite()
        {
            ICoopInviteAndTransportBackend backend = _steamBackend.IsAvailable ? _steamBackend : ActiveTransportBackend;
            CoopActionResult res = backend.RequestOpenFriendInviteOverlay(_lobbyState.ActiveInvite);
            SetFeedback(res.MessageDe, isWarning: !res.Succeeded);
            NotifyLobbyChanged();
            return res;
        }

        public CoopActionResult JoinLobbyByAddress(string ipAddress, ushort port = CoopLobbyState.DefaultPort)
        {
            if (!CoopLobbyState.TryValidateEndpoint(ipAddress, port, out string ip, out ushort validPort, out string err))
            {
                SetFeedback(err, isWarning: true);
                return new CoopActionResult(false, "INVALID_ENDPOINT", err);
            }

            if (IsNgoListening)
            {
                ShutdownTransportAndLobby(silent: true);
            }

            EnsureNetworkManagerAndTransport(ip, validPort, listenAllInterfaces: false);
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
                _directIpBackend.Shutdown();
            _steamBackend.Shutdown();
            _lobbyState.ResetToSolo();
                SetFeedback($"Verbindung fehlgeschlagen: {ex.Message}", isWarning: true);
                ShutdownTransportAndLobby(silent: true);
                return new CoopActionResult(false, "NGO_START_CLIENT_FAILED", _lastFeedbackMessage);
            }

            if (!started)
            {
                _directIpBackend.Shutdown();
            _steamBackend.Shutdown();
            _lobbyState.ResetToSolo();
                string msg = $"Client-Start für {ip}:{validPort} fehlgeschlagen.";
                SetFeedback(msg, isWarning: true);
                ShutdownTransportAndLobby(silent: true);
                return new CoopActionResult(false, "NGO_CLIENT_REFUSED", msg);
            }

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
            SetFeedback($"Trupp-Einsatz in {sector.DisplayName} gestartet!", isWarning: false);
            NotifyLobbyChanged();

            if (loadScene && sector != null && !string.IsNullOrWhiteSpace(sector.SceneName))
            {
                NetworkManager nm = ActiveNetworkManager;
                if (nm != null && nm.IsListening && nm.IsServer && nm.SceneManager != null)
                {
                    nm.SceneManager.LoadScene(sector.SceneName, LoadSceneMode.Single);
                }
                else
                {
                    SceneManager.LoadScene(sector.SceneName, LoadSceneMode.Single);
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
                NotifyLobbyChanged();
            }
        }

        public CoopJoinRequest BuildLocalJoinRequest()
        {
            ProfileSaveRecord active = _app != null ? _app.ActiveProfile : null;
            HubRaidSession session = _app != null ? _app.Session : null;

            string displayName = active != null ? active.DisplayName : "Überlebender";
            int xp = session != null && session.Profile != null ? session.Profile.Xp : (active != null ? active.Xp : 0);
            int level = Math.Max(1, (xp / 500) + 1);
            int raids = session != null && session.Profile != null ? session.Profile.RaidsCompleted : (active != null ? active.RaidsCompleted : 0);
            bool infected = session != null && session.Profile != null && session.Profile.IsInfectedInHub;
            bool vehicle = session != null && session.Profile != null && session.Profile.VehicleUnlocked;

            LoadoutSelection loadout = _app != null ? _app.SelectedLoadout : default;
            var parts = new List<string>(4);
            if (loadout.TakeMelee) parts.Add(WeaponUiFormatter.GetWeaponDisplayName(loadout.MeleeWeaponId));
            if (loadout.TakeFirearm)
            {
                string gunName = WeaponUiFormatter.GetWeaponDisplayName(loadout.FirearmWeaponId);
                string modTags = WeaponUiFormatter.FormatAttachmentBadgesSummary(loadout.FirearmAttachments);
                parts.Add(loadout.FirearmAttachments != WeaponAttachmentFlags.None ? $"{gunName} ({modTags})" : gunName);
            }
            if (loadout.AmmoCount > 0) parts.Add(string.Format(CultureInfo.InvariantCulture, "{0} Schuss", loadout.AmmoCount));
            if (loadout.PutAntidoteInSecureContainer) parts.Add("Secure: Gegenmittel");
            string summary = parts.Count > 0 ? string.Join(" · ", parts) : "Basis-Ausrüstung";

            return new CoopJoinRequest(displayName, level, xp, raids, summary, infected, vehicle);
        }

        public void NotifyLobbyNetworkStateSpawned(CoopLobbyNetworkState spawned)
        {
            if (spawned == null || spawned.IsServer)
            {
                return;
            }

            if (_lobbyNetState != spawned)
            {
                UnbindLobbyNetEvents(_lobbyNetState);
                _lobbyNetState = spawned;
                BindLobbyNetEvents(_lobbyNetState);
            }

            NetworkManager nm = ActiveNetworkManager;
            if (nm != null && nm.IsConnectedClient && _lobbyNetState.IsSpawned)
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
                NotifyLobbyChanged();
            }
        }

        private void EnsureNetworkManagerAndTransport(string address, ushort port, bool listenAllInterfaces)
        {
            NetworkManager nm = _managedNetworkManager;
            if (nm == null)
            {
                NetworkManager candidate = NetworkManager.Singleton;
                if (candidate != null && candidate != _destroyingNetworkManager && !candidate.ShutdownInProgress)
                {
                    nm = candidate;
                }
            }

            if (nm == null)
            {
                var nmGo = new GameObject("ZseCoopNetworkManager");
                DontDestroyOnLoad(nmGo);
                _managedTransport = nmGo.AddComponent<UnityTransport>();
                nm = nmGo.AddComponent<NetworkManager>();
                nm.NetworkConfig = new NetworkConfig
                {
                    NetworkTransport = _managedTransport,
                    EnableSceneManagement = true,
                    ConnectionApproval = false
                };
                _managedNetworkManager = nm;
                _ownsNetworkManagerGameObject = true;
            }
            else
            {
                _managedNetworkManager = nm;
                _managedTransport = nm.GetComponent<UnityTransport>();
                if (_managedTransport == null)
                {
                    _managedTransport = nm.gameObject.AddComponent<UnityTransport>();
                }

                if (nm.NetworkConfig != null)
                {
                    nm.NetworkConfig.NetworkTransport = _managedTransport;
                    nm.NetworkConfig.EnableSceneManagement = true;
                }
            }

            if (listenAllInterfaces)
            {
                _managedTransport.SetConnectionData(address, port, "0.0.0.0");
            }
            else
            {
                _managedTransport.SetConnectionData(address, port);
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

        private void HandleNgoClientConnected(ulong clientId)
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
                    SetFeedback(addRes.MessageDe, isWarning: false);
                    NotifyLobbyChanged();
                }

                return;
            }

            // Connected as remote Client -> find spawned CoopLobbyNetworkState and send profile
            if (clientId == nm.LocalClientId)
            {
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

        private void HandleNgoClientDisconnected(ulong clientId)
        {
            NetworkManager nm = ActiveNetworkManager;
            if (nm != null && nm.IsServer)
            {
                if (clientId != nm.LocalClientId)
                {
                    CoopActionResult res = _lobbyState.HandleMemberDisconnected(clientId);
                    PushLobbyToNetworkIfHost();
                    SetFeedback(res.MessageDe, isWarning: true);
                    NotifyLobbyChanged();
                }

                return;
            }

            // Client lost connection to host
            if (nm != null && clientId != nm.LocalClientId)
            {
                return;
            }

            bool wasInRaid = _lobbyState.IsRaidInProgress ||
                             !string.Equals(SceneManager.GetActiveScene().name, _app != null ? _app.HubSceneName : ZseGameApp.DefaultHubSceneName, StringComparison.Ordinal);
            ShutdownTransportAndLobby(silent: true);
            SetFeedback("Verbindung zum Host beendet — zurück im Solo-Modus.", isWarning: true);
            NotifyLobbyChanged();

            if (wasInRaid && _app != null)
            {
                _app.ReturnToHubBunker(loadScene: true);
            }
        }

        private void HandleNgoServerStopped(bool _)
        {
            if (_lobbyState.IsLobbyActive)
            {
                _directIpBackend.Shutdown();
            _steamBackend.Shutdown();
            _lobbyState.ResetToSolo();
                NotifyLobbyChanged();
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
            NetworkManager nm = _managedNetworkManager;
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

            if (nm != null && nm.IsListening)
            {
                nm.Shutdown();
            }

            if (_ownsNetworkManagerGameObject && nm != null)
            {
                _destroyingNetworkManager = nm;
                Destroy(nm.gameObject);
                _managedNetworkManager = null;
                _managedTransport = null;
                _ownsNetworkManagerGameObject = false;
            }

            _directIpBackend.Shutdown();
            _steamBackend.Shutdown();
            _lobbyState.ResetToSolo();

            if (!silent)
            {
                NotifyLobbyChanged();
            }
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
