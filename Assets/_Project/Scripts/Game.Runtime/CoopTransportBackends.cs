using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using ZSE.Core.Simulation;
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
using Steamworks;
#endif

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Active LAN / Direct-IP transport &amp; invite backend powered by NGO UnityTransport.
    /// Zero cloud dependency (--no-cloud compatible).
    /// </summary>
    public sealed class DirectIpCoopTransportBackend : ICoopInviteAndTransportBackend
    {
        public CoopTransportMode Mode => CoopTransportMode.DirectIp;
        public bool IsAvailable => true;
        public bool SupportsFriendInvites => false;
        public bool SupportsAsyncOperations => false;
        public bool IsRelayNetworkReady => false;
        public string LocalPersonaName => string.Empty;
        public ulong LocalSteamId => 0UL;
        public uint ActiveAppId => 0U;
        public string BackendDisplayNameDe => "DIREKTVERBINDUNG (IP / LAN)";
        public string DetailedStatusDe => "Direkt-IP / LAN aktiv (UDP, kein Steam erforderlich).";

#pragma warning disable CS0067
        public event Action<CoopInviteDescriptor> ExternalInviteJoinRequested;
        public event Action StatusChanged;
#pragma warning restore CS0067
        public event Action<CoopConnectionResult> HostStarted;
        public event Action<CoopConnectionResult> JoinCompleted;
        public event Action<IReadOnlyList<CoopFriendLobbyInfo>> FriendLobbiesRefreshed;

        public CoopConnectionResult StartHost(
            string bindAddress,
            ushort port,
            string hostDisplayName,
            string sectorId,
            int maxPlayers)
        {
            if (!CoopLobbyState.TryValidateEndpoint(bindAddress, port, out string ip, out ushort validPort, out string err))
            {
                return new CoopConnectionResult(false, Mode, "INVALID_ENDPOINT", err);
            }

            var descriptor = new CoopInviteDescriptor(
                CoopTransportMode.DirectIp,
                lobbyId: 0UL,
                hostSteamId: 0UL,
                directIpAddress: ip,
                port: validPort,
                hostDisplayName: hostDisplayName,
                sectorId: sectorId,
                currentPlayers: 1,
                maxPlayers: maxPlayers);

            return new CoopConnectionResult(
                true,
                Mode,
                "DIRECT_IP_HOST_READY",
                string.Format(CultureInfo.InvariantCulture, "LAN-Lobby bereit: {0}", descriptor.ToInviteToken()),
                descriptor);
        }

        public void BeginStartHost(
            string bindAddress,
            ushort port,
            string hostDisplayName,
            string sectorId,
            RaidTimeOfDayPreset timeOfDay,
            int maxPlayers)
        {
            CoopConnectionResult res = StartHost(bindAddress, port, hostDisplayName, sectorId, maxPlayers);
            HostStarted?.Invoke(res);
        }

        public CoopConnectionResult JoinByInvite(CoopInviteDescriptor invite)
        {
            if (invite.TransportMode != CoopTransportMode.DirectIp)
            {
                return new CoopConnectionResult(
                    false,
                    Mode,
                    "UNSUPPORTED_TRANSPORT_MODE",
                    "Dieses Token benötigt Steam-Server — im Offline-/LAN-Modus bitte Direkt-IP oder zse-lan:// nutzen.");
            }

            if (!CoopLobbyState.TryValidateEndpoint(invite.DirectIpAddress, invite.Port, out string ip, out ushort validPort, out string err))
            {
                return new CoopConnectionResult(false, Mode, "INVALID_ENDPOINT", err);
            }

            var normalized = new CoopInviteDescriptor(
                CoopTransportMode.DirectIp,
                directIpAddress: ip,
                port: validPort,
                hostDisplayName: invite.HostDisplayName,
                sectorId: invite.SectorId,
                currentPlayers: invite.CurrentPlayers,
                maxPlayers: invite.MaxPlayers);

            return new CoopConnectionResult(
                true,
                Mode,
                "DIRECT_IP_JOIN_READY",
                string.Format(CultureInfo.InvariantCulture, "Verbinde mit {0}:{1}...", ip, validPort),
                normalized);
        }

        public void BeginJoinByInvite(CoopInviteDescriptor invite)
        {
            CoopConnectionResult res = JoinByInvite(invite);
            JoinCompleted?.Invoke(res);
        }

        public void UpdateLobbyMetadata(
            string sectorId,
            RaidTimeOfDayPreset timeOfDay,
            bool isRaidInProgress,
            int currentPlayers,
            int maxPlayers)
        {
        }

        public void RequestRefreshFriendLobbies()
        {
            FriendLobbiesRefreshed?.Invoke(Array.Empty<CoopFriendLobbyInfo>());
        }

        public void SetRichPresence(string statusTextDe, ulong lobbyId, int currentPlayers, int maxPlayers)
        {
        }

        public void ClearRichPresence()
        {
        }

        public CoopActionResult RequestOpenFriendInviteOverlay(CoopInviteDescriptor activeInvite)
        {
            if (!activeInvite.IsValid)
            {
                return new CoopActionResult(
                    false,
                    "NO_ACTIVE_LOBBY",
                    "Starte zuerst eine Co-op-Lobby, um den Einladungs-Code zu erzeugen.");
            }

            return new CoopActionResult(
                true,
                "LAN_INVITE_TOKEN_READY",
                string.Format(
                    CultureInfo.InvariantCulture,
                    "LAN-Code zum Teilen: {0} (Steam-Overlay benötigt aktiven Steam-Client).",
                    activeInvite.ToInviteToken()));
        }

        public void Shutdown()
        {
        }
    }

    /// <summary>
    /// Full Steamworks SDR + Steam Matchmaking Lobby + Friend Discovery + Rich Presence backend.
    /// Automatically reports unavailable without throwing whenever SteamRuntimeManager is offline/isolated.
    /// </summary>
    public sealed class SteamP2pCoopTransportBackend : ICoopInviteAndTransportBackend
    {
        private SteamRuntimeManager _runtime;
        private CoopRaidConfig _config = CoopRaidConfig.Default();
        private ulong _activeLobbyId;
        private bool _isLobbyOwner;
        private string _pendingHostDisplayName = "Host";
        private string _pendingSectorId = ProfileSaveRecord.DefaultSectorId;
        private RaidTimeOfDayPreset _pendingTimeOfDay = RaidTimeOfDayPreset.LateAutumnDay;
        private int _pendingMaxPlayers = CoopLobbyState.MaxPlayers;

#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
        private CallResult<LobbyCreated_t> _lobbyCreatedCallResult;
        private CallResult<LobbyEnter_t> _lobbyEnterCallResult;
        private Callback<LobbyDataUpdate_t> _lobbyDataUpdateCallback;
        private readonly HashSet<ulong> _pendingFriendLobbyDataIds = new HashSet<ulong>();
#endif

        public CoopTransportMode Mode => CoopTransportMode.SteamP2pLobby;

        public bool IsAvailable => _runtime != null && _runtime.IsSteamInitialized;
        public bool SupportsFriendInvites => IsAvailable;
        public bool SupportsAsyncOperations => true;
        public bool IsRelayNetworkReady => _runtime != null && _runtime.IsRelayNetworkReady;
        public string LocalPersonaName => _runtime != null ? _runtime.LocalPersonaName : string.Empty;
        public ulong LocalSteamId => _runtime != null ? _runtime.LocalSteamId : 0UL;
        public uint ActiveAppId => _runtime != null ? _runtime.ActiveAppId : (_config != null ? _config.SteamAppId : CoopRaidConfig.DefaultSteamAppId);
        public ulong ActiveLobbyId => _activeLobbyId;

        public string BackendDisplayNameDe
        {
            get
            {
                if (!IsAvailable)
                {
                    return "STEAM OFFLINE · LAN-MODUS";
                }

                string persona = LocalPersonaName;
                return string.IsNullOrWhiteSpace(persona)
                    ? "STEAM-SERVER BEREIT"
                    : string.Format(CultureInfo.InvariantCulture, "STEAM-SERVER BEREIT · {0}", persona);
            }
        }

        public string DetailedStatusDe
        {
            get
            {
                if (_runtime == null)
                {
                    return "Steam-Client nicht aktiv — LAN-/Direkt-IP-Fallback.";
                }

                return string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} ({1})",
                    _runtime.StatusMessageDe,
                    _runtime.RelayStatusSummaryDe);
            }
        }

        public event Action<CoopInviteDescriptor> ExternalInviteJoinRequested;
        public event Action<CoopConnectionResult> HostStarted;
        public event Action<CoopConnectionResult> JoinCompleted;
        public event Action<IReadOnlyList<CoopFriendLobbyInfo>> FriendLobbiesRefreshed;
        public event Action StatusChanged;

        public void BindRuntime(SteamRuntimeManager runtime, CoopRaidConfig config)
        {
            if (_runtime != null)
            {
                _runtime.StatusChanged -= HandleRuntimeStatusChanged;
                _runtime.ExternalLobbyJoinRequested -= HandleRuntimeExternalInvite;
            }

            _runtime = runtime;
            _config = config ?? CoopRaidConfig.Default();

            if (_runtime != null)
            {
                _runtime.StatusChanged += HandleRuntimeStatusChanged;
                _runtime.ExternalLobbyJoinRequested += HandleRuntimeExternalInvite;
            }

            StatusChanged?.Invoke();
        }

        public CoopConnectionResult StartHost(
            string bindAddress,
            ushort port,
            string hostDisplayName,
            string sectorId,
            int maxPlayers)
        {
            if (!IsAvailable)
            {
                return new CoopConnectionResult(
                    false,
                    Mode,
                    "STEAM_SDK_UNAVAILABLE",
                    "Steam-Client ist nicht aktiv. Verwende Direkt-IP / LAN oder starte Steam.");
            }

            BeginStartHost(bindAddress, port, hostDisplayName, sectorId, RaidTimeOfDayPreset.LateAutumnDay, maxPlayers);
            return new CoopConnectionResult(
                true,
                Mode,
                "STEAM_LOBBY_CREATING",
                "Erstelle Steam-Freunde-Lobby über Valve-Server...");
        }

        public void BeginStartHost(
            string bindAddress,
            ushort port,
            string hostDisplayName,
            string sectorId,
            RaidTimeOfDayPreset timeOfDay,
            int maxPlayers)
        {
            if (!IsAvailable)
            {
                HostStarted?.Invoke(new CoopConnectionResult(
                    false,
                    Mode,
                    "STEAM_SDK_UNAVAILABLE",
                    "Steam-Client ist nicht aktiv. Verwende Direkt-IP / LAN oder starte Steam."));
                return;
            }

            LeaveActiveLobbyOnly();

            _pendingHostDisplayName = CoopJoinRequest.SanitizeName(hostDisplayName);
            _pendingSectorId = string.IsNullOrWhiteSpace(sectorId) ? ProfileSaveRecord.DefaultSectorId : sectorId.Trim();
            _pendingTimeOfDay = timeOfDay;
            _pendingMaxPlayers = Math.Clamp(maxPlayers <= 0 ? CoopLobbyState.MaxPlayers : maxPlayers, 1, CoopLobbyState.MaxPlayers);

#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            try
            {
                _lobbyCreatedCallResult?.Dispose();
                _lobbyCreatedCallResult = CallResult<LobbyCreated_t>.Create(HandleSteamLobbyCreated);
                SteamAPICall_t apiCall = SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, _pendingMaxPlayers);
                _lobbyCreatedCallResult.Set(apiCall);
            }
            catch (Exception ex)
            {
                HostStarted?.Invoke(new CoopConnectionResult(
                    false,
                    Mode,
                    "STEAM_LOBBY_CREATE_EXCEPTION",
                    "Steam-Lobby konnte nicht erstellt werden: " + ex.Message));
            }
#else
            HostStarted?.Invoke(new CoopConnectionResult(
                false,
                Mode,
                "STEAM_SDK_UNAVAILABLE",
                "Steamworks-SDK ist in diesem Build nicht aktiv."));
#endif
        }

        public CoopConnectionResult JoinByInvite(CoopInviteDescriptor invite)
        {
            if (!IsAvailable)
            {
                return new CoopConnectionResult(
                    false,
                    Mode,
                    "STEAM_SDK_UNAVAILABLE",
                    "Steam-Beitritt benötigt einen laufenden Steam-Client. Lokal bitte Direkt-IP / zse-lan:// nutzen.");
            }

            if (invite.LobbyId == 0UL)
            {
                return new CoopConnectionResult(
                    false,
                    Mode,
                    "INVALID_INVITE_TOKEN",
                    "Ungültige Steam-Lobby-ID.");
            }

            BeginJoinByInvite(invite);
            return new CoopConnectionResult(
                true,
                Mode,
                "STEAM_JOINING",
                string.Format(CultureInfo.InvariantCulture, "Trete Steam-Lobby {0} bei...", invite.LobbyId),
                invite);
        }

        public void BeginJoinByInvite(CoopInviteDescriptor invite)
        {
            if (!IsAvailable)
            {
                JoinCompleted?.Invoke(new CoopConnectionResult(
                    false,
                    Mode,
                    "STEAM_SDK_UNAVAILABLE",
                    "Steam-Beitritt benötigt einen laufenden Steam-Client. Lokal bitte Direkt-IP / zse-lan:// nutzen."));
                return;
            }

            if (invite.LobbyId == 0UL)
            {
                JoinCompleted?.Invoke(new CoopConnectionResult(
                    false,
                    Mode,
                    "INVALID_INVITE_TOKEN",
                    "Ungültige Steam-Lobby-ID."));
                return;
            }

            LeaveActiveLobbyOnly();

#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            try
            {
                _lobbyEnterCallResult?.Dispose();
                _lobbyEnterCallResult = CallResult<LobbyEnter_t>.Create(HandleSteamLobbyEntered);
                SteamAPICall_t apiCall = SteamMatchmaking.JoinLobby(new CSteamID(invite.LobbyId));
                _lobbyEnterCallResult.Set(apiCall);
            }
            catch (Exception ex)
            {
                JoinCompleted?.Invoke(new CoopConnectionResult(
                    false,
                    Mode,
                    "STEAM_JOIN_EXCEPTION",
                    "Beitritt zur Steam-Lobby fehlgeschlagen: " + ex.Message));
            }
#else
            JoinCompleted?.Invoke(new CoopConnectionResult(
                false,
                Mode,
                "STEAM_SDK_UNAVAILABLE",
                "Steamworks-SDK ist in diesem Build nicht aktiv."));
#endif
        }

        public void UpdateLobbyMetadata(
            string sectorId,
            RaidTimeOfDayPreset timeOfDay,
            bool isRaidInProgress,
            int currentPlayers,
            int maxPlayers)
        {
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            if (!IsAvailable || _activeLobbyId == 0UL)
            {
                return;
            }

            string normalizedSector = string.IsNullOrWhiteSpace(sectorId) ? ProfileSaveRecord.DefaultSectorId : sectorId.Trim();
            int clampedMax = Math.Clamp(maxPlayers <= 0 ? CoopLobbyState.MaxPlayers : maxPlayers, 1, CoopLobbyState.MaxPlayers);
            int clampedPlayers = Math.Clamp(currentPlayers <= 0 ? 1 : currentPlayers, 1, clampedMax);

            if (_isLobbyOwner)
            {
                var lobbySteamId = new CSteamID(_activeLobbyId);
                try
                {
                    SteamMatchmaking.SetLobbyJoinable(lobbySteamId, !isRaidInProgress);
                    SteamMatchmaking.SetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.SectorId, normalizedSector);
                    SteamMatchmaking.SetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.TimeOfDay, ((int)timeOfDay).ToString(CultureInfo.InvariantCulture));
                    SteamMatchmaking.SetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.InRaid, isRaidInProgress ? "1" : "0");
                    SteamMatchmaking.SetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.PlayerCount, clampedPlayers.ToString(CultureInfo.InvariantCulture));
                    SteamMatchmaking.SetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.MaxPlayers, clampedMax.ToString(CultureInfo.InvariantCulture));
                    SteamMatchmaking.SetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.ProtocolVersion, CoopSteamLobbyMetadataKeys.CurrentProtocolVersion);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ZSE SteamBackend] UpdateLobbyMetadata failed: " + ex.Message);
                }
            }

            string statusTxt = isRaidInProgress
                ? string.Format(CultureInfo.InvariantCulture, "Im Einsatz ({0}/{1})", clampedPlayers, clampedMax)
                : string.Format(CultureInfo.InvariantCulture, "In der Bunker-Lobby ({0}/{1})", clampedPlayers, clampedMax);

            SetRichPresence(statusTxt, isRaidInProgress ? 0UL : _activeLobbyId, clampedPlayers, clampedMax);
#endif
        }

        public void RequestRefreshFriendLobbies()
        {
            if (!IsAvailable)
            {
                FriendLobbiesRefreshed?.Invoke(Array.Empty<CoopFriendLobbyInfo>());
                return;
            }

#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            try
            {
                EnsureLobbyDataCallbackRegistered();
                List<CoopFriendLobbyInfo> list = CollectFriendLobbies(requestMissingData: true);
                FriendLobbiesRefreshed?.Invoke(list);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ZSE SteamBackend] RequestRefreshFriendLobbies failed: " + ex.Message);
                FriendLobbiesRefreshed?.Invoke(Array.Empty<CoopFriendLobbyInfo>());
            }
#else
            FriendLobbiesRefreshed?.Invoke(Array.Empty<CoopFriendLobbyInfo>());
#endif
        }

        public void SetRichPresence(string statusTextDe, ulong lobbyId, int currentPlayers, int maxPlayers)
        {
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            if (!IsAvailable)
            {
                return;
            }

            try
            {
                SteamFriends.SetRichPresence(CoopSteamLobbyMetadataKeys.RichPresenceStatusKey, statusTextDe ?? string.Empty);
                if (lobbyId != 0UL)
                {
                    SteamFriends.SetRichPresence(
                        CoopSteamLobbyMetadataKeys.RichPresenceConnectKey,
                        string.Format(CultureInfo.InvariantCulture, "+connect_lobby {0}", lobbyId));
                    SteamFriends.SetRichPresence(
                        CoopSteamLobbyMetadataKeys.RichPresenceGroupKey,
                        lobbyId.ToString(CultureInfo.InvariantCulture));
                    SteamFriends.SetRichPresence(
                        CoopSteamLobbyMetadataKeys.RichPresenceGroupSizeKey,
                        Math.Clamp(currentPlayers, 1, Math.Max(1, maxPlayers)).ToString(CultureInfo.InvariantCulture));
                }
                else
                {
                    SteamFriends.SetRichPresence(CoopSteamLobbyMetadataKeys.RichPresenceConnectKey, string.Empty);
                    SteamFriends.SetRichPresence(CoopSteamLobbyMetadataKeys.RichPresenceGroupKey, string.Empty);
                    SteamFriends.SetRichPresence(CoopSteamLobbyMetadataKeys.RichPresenceGroupSizeKey, string.Empty);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ZSE SteamBackend] SetRichPresence failed: " + ex.Message);
            }
#endif
        }

        public void ClearRichPresence()
        {
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            if (!IsAvailable)
            {
                return;
            }

            try
            {
                SteamFriends.ClearRichPresence();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ZSE SteamBackend] ClearRichPresence failed: " + ex.Message);
            }
#endif
        }

        public CoopActionResult RequestOpenFriendInviteOverlay(CoopInviteDescriptor activeInvite)
        {
            if (!IsAvailable)
            {
                return new CoopActionResult(
                    false,
                    "STEAM_SDK_UNAVAILABLE",
                    activeInvite.IsValid
                        ? string.Format(CultureInfo.InvariantCulture, "Steam-Overlay lokal inaktiv — teile stattdessen: {0}", activeInvite.ToInviteToken())
                        : "Steam-Overlay im Offline-Modus deaktiviert. Starte eine LAN-Lobby für Direkt-IP-Beitritt.");
            }

            ulong targetLobby = _activeLobbyId != 0UL ? _activeLobbyId : activeInvite.LobbyId;
            if (targetLobby == 0UL)
            {
                return new CoopActionResult(
                    false,
                    "NO_ACTIVE_STEAM_LOBBY",
                    "Starte zuerst eine Steam-Lobby, um Freunde über das Steam-Overlay einzuladen.");
            }

#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            try
            {
                // Issue #19: Verify SteamUtils.IsOverlayEnabled() before claiming the Steam Overlay opened!
                // When launched outside Steam (e.g. ZSE Launcher), GameOverlayRenderer64.dll is not injected,
                // so ActivateGameOverlayInviteDialog is a silent no-op — provide direct in-game Steam Friend
                // invites (SteamMatchmaking.InviteUserToLobby) + clipboard invite link fallback instead!
                if (SteamUtils.IsOverlayEnabled())
                {
                    SteamFriends.ActivateGameOverlayInviteDialog(new CSteamID(targetLobby));
                    return new CoopActionResult(
                        true,
                        "STEAM_INVITE_OVERLAY_OPENED",
                        "Steam-Freundeseinladungs-Overlay geöffnet (Shift+Tab).");
                }

                string inviteToken = activeInvite.IsValid ? activeInvite.ToInviteToken() : string.Empty;
                bool copiedToken = !string.IsNullOrWhiteSpace(inviteToken);
                if (copiedToken)
                {
                    GUIUtility.systemCopyBuffer = inviteToken;
                }

                return new CoopActionResult(
                    true,
                    "STEAM_OVERLAY_FALLBACK_DIRECT_LIST",
                    copiedToken
                        ? "Steam-Overlay (Shift+Tab) nur bei Start über Steam (als Steam-fremdes Spiel) verfügbar — Freunde unten direkt einladen! Link kopiert."
                        : "Steam-Overlay (Shift+Tab) nur bei Start über Steam (als Steam-fremdes Spiel) verfügbar — Freunde unten direkt einladen!");
            }
            catch (Exception ex)
            {
                return new CoopActionResult(
                    false,
                    "STEAM_OVERLAY_FAILED",
                    "Steam-Overlay konnte nicht geöffnet werden: " + ex.Message);
            }
#else
            return new CoopActionResult(false, "STEAM_SDK_UNAVAILABLE", "Steamworks-SDK ist in diesem Build deaktiviert.");
#endif
        }

        /// <summary>
        /// Issue #19: Enumerates online/in-game Steam friends for 1-click in-game lobby invitations
        /// via SteamMatchmaking.InviteUserToLobby (works even without Steam Overlay injection!).
        /// </summary>
        public List<CoopSteamFriendInfo> CollectOnlineSteamFriends()
        {
            var result = new List<CoopSteamFriendInfo>(16);
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            if (!IsAvailable)
            {
                return result;
            }

            try
            {
                uint myAppId = _runtime != null ? _runtime.ActiveAppId : CoopRaidConfig.DefaultSteamAppId;
                int count = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate);
                for (int i = 0; i < count; i++)
                {
                    CSteamID friendId = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
                    if (!friendId.IsValid() || (LocalSteamId != 0UL && friendId.m_SteamID == LocalSteamId)) continue;

                    EPersonaState personaState = SteamFriends.GetFriendPersonaState(friendId);
                    bool online = personaState != EPersonaState.k_EPersonaStateOffline &&
                                  personaState != EPersonaState.k_EPersonaStateInvisible;
                    if (!online) continue;

                    string name = SteamFriends.GetFriendPersonaName(friendId);
                    bool inGame = SteamFriends.GetFriendGamePlayed(friendId, out FriendGameInfo_t gameInfo);
                    bool sameGame = inGame && gameInfo.m_gameID.AppID().m_AppId == myAppId;

                    result.Add(new CoopSteamFriendInfo(friendId.m_SteamID, name, true, inGame, sameGame));
                }

                result.Sort((a, b) =>
                {
                    int sameCmp = b.IsPlayingSameGame.CompareTo(a.IsPlayingSameGame);
                    if (sameCmp != 0) return sameCmp;
                    int inGameCmp = b.IsInGame.CompareTo(a.IsInGame);
                    if (inGameCmp != 0) return inGameCmp;
                    return string.Compare(a.PersonaName, b.PersonaName, StringComparison.OrdinalIgnoreCase);
                });
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ZSE SteamBackend] CollectOnlineSteamFriends failed: " + ex.Message);
            }
#endif
            return result;
        }

        /// <summary>
        /// Issue #19: Sends a native Steam Chat Lobby Invite directly via SteamMatchmaking.InviteUserToLobby,
        /// requiring zero Steam Overlay injection.
        /// </summary>
        public CoopActionResult TryInviteSteamFriendToActiveLobby(ulong friendSteamId, string friendName)
        {
            if (!IsAvailable)
            {
                return new CoopActionResult(false, "STEAM_SDK_UNAVAILABLE", "Steam-Client ist nicht aktiv.");
            }

            if (_activeLobbyId == 0UL)
            {
                return new CoopActionResult(false, "NO_ACTIVE_STEAM_LOBBY", "Starte zuerst eine Steam-Lobby, um Freunde einzuladen.");
            }

            if (friendSteamId == 0UL)
            {
                return new CoopActionResult(false, "INVALID_FRIEND_ID", "Ungültige Steam-Freund-ID.");
            }

            if (LocalSteamId != 0UL && friendSteamId == LocalSteamId)
            {
                return new CoopActionResult(false, "SELF_INVITE_NOT_ALLOWED", "Du kannst dich nicht selbst einladen.");
            }

#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            try
            {
                var lobbySteamId = new CSteamID(_activeLobbyId);
                var friendId = new CSteamID(friendSteamId);
                // Works directly over Steam Client IPC without requiring GameOverlayRenderer64.dll injection.
                bool sent = SteamMatchmaking.InviteUserToLobby(lobbySteamId, friendId);
                if (!sent)
                {
                    string connectArg = string.Format(CultureInfo.InvariantCulture, "+connect_lobby {0}", _activeLobbyId);
                    sent = SteamFriends.InviteUserToGame(friendId, connectArg);
                }

                string safeName = string.IsNullOrWhiteSpace(friendName) ? $"Freund #{friendSteamId}" : friendName.Trim();
                return sent
                    ? new CoopActionResult(true, "STEAM_DIRECT_INVITE_SENT", string.Format(CultureInfo.InvariantCulture, "Steam-Einladung direkt an {0} gesendet!", safeName))
                    : new CoopActionResult(false, "STEAM_DIRECT_INVITE_FAILED", string.Format(CultureInfo.InvariantCulture, "Steam-Einladung an {0} konnte nicht gesendet werden.", safeName));
            }
            catch (Exception ex)
            {
                return new CoopActionResult(false, "STEAM_DIRECT_INVITE_EXCEPTION", "Steam-Einladung fehlgeschlagen: " + ex.Message);
            }
#else
            return new CoopActionResult(false, "STEAM_SDK_UNAVAILABLE", "Steamworks-SDK ist in diesem Build deaktiviert.");
#endif
        }

        public bool ForwardRawExternalInviteToken(string token)
        {
            if (!CoopInviteDescriptor.TryParseInviteToken(token, out CoopInviteDescriptor parsed))
            {
                return false;
            }

            ExternalInviteJoinRequested?.Invoke(parsed);
            return true;
        }

        public void Shutdown()
        {
#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            if (_lobbyCreatedCallResult != null)
            {
                _lobbyCreatedCallResult.Dispose();
                _lobbyCreatedCallResult = null;
            }

            if (_lobbyEnterCallResult != null)
            {
                _lobbyEnterCallResult.Dispose();
                _lobbyEnterCallResult = null;
            }

            if (_lobbyDataUpdateCallback != null)
            {
                _lobbyDataUpdateCallback.Dispose();
                _lobbyDataUpdateCallback = null;
            }

            _pendingFriendLobbyDataIds.Clear();
#endif
            LeaveActiveLobbyOnly();
            ClearRichPresence();
        }

        private void LeaveActiveLobbyOnly()
        {
            if (_activeLobbyId == 0UL)
            {
                _isLobbyOwner = false;
                return;
            }

#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
            if (IsAvailable)
            {
                try
                {
                    SteamMatchmaking.LeaveLobby(new CSteamID(_activeLobbyId));
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ZSE SteamBackend] LeaveLobby failed: " + ex.Message);
                }
            }
#endif
            _activeLobbyId = 0UL;
            _isLobbyOwner = false;
        }

        private void HandleRuntimeStatusChanged()
        {
            StatusChanged?.Invoke();
        }

        private void HandleRuntimeExternalInvite(CoopInviteDescriptor invite)
        {
            ExternalInviteJoinRequested?.Invoke(invite);
        }

#if ZSE_STEAMWORKS && !DISABLESTEAMWORKS
        private void EnsureLobbyDataCallbackRegistered()
        {
            if (_lobbyDataUpdateCallback == null)
            {
                _lobbyDataUpdateCallback = Callback<LobbyDataUpdate_t>.Create(HandleLobbyDataUpdated);
            }
        }

        private void HandleSteamLobbyCreated(LobbyCreated_t result, bool ioFailure)
        {
            if (ioFailure || result.m_eResult != EResult.k_EResultOK || result.m_ulSteamIDLobby == 0UL)
            {
                string errMsg = ioFailure
                    ? "Verbindung zu den Steam-Matchmaking-Servern fehlgeschlagen (IO-Fehler)."
                    : string.Format(CultureInfo.InvariantCulture, "Steam-Lobby konnte nicht erstellt werden ({0}).", result.m_eResult);
                HostStarted?.Invoke(new CoopConnectionResult(false, Mode, "STEAM_LOBBY_CREATE_FAILED", errMsg));
                return;
            }

            _activeLobbyId = result.m_ulSteamIDLobby;
            _isLobbyOwner = true;
            ulong localSteamId = LocalSteamId;
            uint appId = ActiveAppId;
            var lobbySteamId = new CSteamID(_activeLobbyId);

            try
            {
                SteamMatchmaking.SetLobbyJoinable(lobbySteamId, true);
                SteamMatchmaking.SetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.HostSteamId, localSteamId.ToString(CultureInfo.InvariantCulture));
                SteamMatchmaking.SetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.HostName, _pendingHostDisplayName);
                SteamMatchmaking.SetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.SectorId, _pendingSectorId);
                SteamMatchmaking.SetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.TimeOfDay, ((int)_pendingTimeOfDay).ToString(CultureInfo.InvariantCulture));
                SteamMatchmaking.SetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.ProtocolVersion, CoopSteamLobbyMetadataKeys.CurrentProtocolVersion);
                SteamMatchmaking.SetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.InRaid, "0");
                SteamMatchmaking.SetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.PlayerCount, "1");
                SteamMatchmaking.SetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.MaxPlayers, _pendingMaxPlayers.ToString(CultureInfo.InvariantCulture));
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ZSE SteamBackend] Failed setting Steam lobby metadata: " + ex.Message);
            }

            SetRichPresence(
                string.Format(CultureInfo.InvariantCulture, "In der Bunker-Lobby (1/{0})", _pendingMaxPlayers),
                _activeLobbyId,
                1,
                _pendingMaxPlayers);

            var descriptor = new CoopInviteDescriptor(
                CoopTransportMode.SteamP2pLobby,
                lobbyId: _activeLobbyId,
                hostSteamId: localSteamId,
                hostDisplayName: _pendingHostDisplayName,
                sectorId: _pendingSectorId,
                currentPlayers: 1,
                maxPlayers: _pendingMaxPlayers,
                appId: appId);

            HostStarted?.Invoke(new CoopConnectionResult(
                true,
                Mode,
                "STEAM_LOBBY_HOST_READY",
                string.Format(CultureInfo.InvariantCulture, "Steam-Lobby aktiv ({0}). Freunde über Steam-Overlay einladen!", descriptor.ToInviteToken()),
                descriptor));
        }

        private void HandleSteamLobbyEntered(LobbyEnter_t result, bool ioFailure)
        {
            if (ioFailure)
            {
                JoinCompleted?.Invoke(new CoopConnectionResult(
                    false,
                    Mode,
                    "STEAM_JOIN_IO_FAILURE",
                    "Steam-Lobby-Beitritt fehlgeschlagen (Netzwerkfehler zu Valve-Servern)."));
                return;
            }

            var response = (EChatRoomEnterResponse)result.m_EChatRoomEnterResponse;
            if (response != EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess || result.m_ulSteamIDLobby == 0UL)
            {
                string reasonDe = MapEnterResponseToDe(response);
                JoinCompleted?.Invoke(new CoopConnectionResult(
                    false,
                    Mode,
                    "STEAM_LOBBY_ENTER_FAILED",
                    reasonDe));
                return;
            }

            var lobbySteamId = new CSteamID(result.m_ulSteamIDLobby);
            CoopSteamLobbyMetadataSnapshot snapshot = ReadLobbyMetadataSnapshot(lobbySteamId);
            CoopActionResult validation = CoopSteamLobbyValidator.ValidateJoinMetadata(
                snapshot,
                localSteamId: LocalSteamId);

            if (!validation.Succeeded)
            {
                try
                {
                    SteamMatchmaking.LeaveLobby(lobbySteamId);
                }
                catch
                {
                    // Ignore secondary leave errors
                }

                JoinCompleted?.Invoke(new CoopConnectionResult(
                    false,
                    Mode,
                    validation.ReasonCode,
                    validation.MessageDe));
                return;
            }

            _activeLobbyId = result.m_ulSteamIDLobby;
            _isLobbyOwner = snapshot.OwnerSteamId == LocalSteamId;

            SetRichPresence(
                string.Format(CultureInfo.InvariantCulture, "In der Bunker-Lobby ({0}/{1})", snapshot.CurrentPlayers, snapshot.MaxPlayers),
                _activeLobbyId,
                snapshot.CurrentPlayers,
                snapshot.MaxPlayers);

            var descriptor = new CoopInviteDescriptor(
                CoopTransportMode.SteamP2pLobby,
                lobbyId: _activeLobbyId,
                hostSteamId: snapshot.EffectiveHostSteamId,
                hostDisplayName: snapshot.HostName,
                sectorId: snapshot.SectorId,
                currentPlayers: Math.Max(1, snapshot.CurrentPlayers),
                maxPlayers: snapshot.MaxPlayers,
                appId: ActiveAppId);

            JoinCompleted?.Invoke(new CoopConnectionResult(
                true,
                Mode,
                "STEAM_LOBBY_ENTERED",
                validation.MessageDe,
                descriptor));
        }

        private CoopSteamLobbyMetadataSnapshot ReadLobbyMetadataSnapshot(CSteamID lobbySteamId)
        {
            ulong ownerId = SteamMatchmaking.GetLobbyOwner(lobbySteamId).m_SteamID;
            string hostSteamRaw = SteamMatchmaking.GetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.HostSteamId);
            ulong.TryParse(hostSteamRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong metaHostSteamId);

            string hostName = SteamMatchmaking.GetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.HostName);
            if (string.IsNullOrWhiteSpace(hostName) && ownerId != 0UL)
            {
                hostName = SteamFriends.GetFriendPersonaName(new CSteamID(ownerId));
            }

            string sectorId = SteamMatchmaking.GetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.SectorId);
            string todRaw = SteamMatchmaking.GetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.TimeOfDay);
            int.TryParse(todRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int todInt);
            RaidTimeOfDayPreset tod = Enum.IsDefined(typeof(RaidTimeOfDayPreset), todInt)
                ? (RaidTimeOfDayPreset)todInt
                : RaidTimeOfDayPreset.LateAutumnDay;

            string protocolVersion = SteamMatchmaking.GetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.ProtocolVersion);
            string inRaidRaw = SteamMatchmaking.GetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.InRaid);
            bool inRaid = string.Equals(inRaidRaw, "1", StringComparison.Ordinal) ||
                          string.Equals(inRaidRaw, "true", StringComparison.OrdinalIgnoreCase);

            int currentMembers = SteamMatchmaking.GetNumLobbyMembers(lobbySteamId);
            string playerCountRaw = SteamMatchmaking.GetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.PlayerCount);
            int.TryParse(playerCountRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int metaPlayerCount);
            int effectivePlayers = CoopSteamLobbyValidator.ResolveEffectivePlayerCount(currentMembers, metaPlayerCount);

            int limit = SteamMatchmaking.GetLobbyMemberLimit(lobbySteamId);
            string maxPlayersRaw = SteamMatchmaking.GetLobbyData(lobbySteamId, CoopSteamLobbyMetadataKeys.MaxPlayers);
            if (int.TryParse(maxPlayersRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int metaMax) && metaMax > 0)
            {
                limit = limit > 0 ? Math.Min(limit, metaMax) : metaMax;
            }

            if (limit <= 0)
            {
                limit = CoopLobbyState.MaxPlayers;
            }

            return new CoopSteamLobbyMetadataSnapshot(
                lobbyId: lobbySteamId.m_SteamID,
                ownerSteamId: ownerId,
                hostSteamIdMetadata: metaHostSteamId,
                hostName: hostName,
                sectorId: sectorId,
                timeOfDay: tod,
                protocolVersion: protocolVersion,
                inRaid: inRaid,
                currentPlayers: effectivePlayers,
                maxPlayers: limit,
                appId: ActiveAppId);
        }

        private List<CoopFriendLobbyInfo> CollectFriendLobbies(bool requestMissingData)
        {
            var results = new List<CoopFriendLobbyInfo>(8);
            var seenLobbies = new HashSet<ulong>();
            uint myAppId = ActiveAppId;
            int friendCount = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate);

            for (int i = 0; i < friendCount; i++)
            {
                CSteamID friendId = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
                if (!SteamFriends.GetFriendGamePlayed(friendId, out FriendGameInfo_t gameInfo))
                {
                    continue;
                }

                if (gameInfo.m_gameID.AppID().m_AppId != myAppId ||
                    !gameInfo.m_steamIDLobby.IsValid() ||
                    gameInfo.m_steamIDLobby.m_SteamID == 0UL)
                {
                    continue;
                }

                ulong lobbyId = gameInfo.m_steamIDLobby.m_SteamID;
                if (lobbyId == _activeLobbyId || !seenLobbies.Add(lobbyId))
                {
                    continue;
                }

                CoopSteamLobbyMetadataSnapshot snap = ReadLobbyMetadataSnapshot(gameInfo.m_steamIDLobby);
                if (string.IsNullOrEmpty(snap.ProtocolVersion))
                {
                    if (requestMissingData)
                    {
                        _pendingFriendLobbyDataIds.Add(lobbyId);
                        SteamMatchmaking.RequestLobbyData(gameInfo.m_steamIDLobby);
                    }

                    // Do not list unverified / non-ZSE Spacewar-480 lobbies until ZSE protocol metadata is present.
                    continue;
                }

                ulong hostSteamId = snap.EffectiveHostSteamId != 0UL ? snap.EffectiveHostSteamId : friendId.m_SteamID;
                if (LocalSteamId != 0UL && hostSteamId == LocalSteamId)
                {
                    continue;
                }

                string displayName = !string.IsNullOrWhiteSpace(snap.HostName) && !string.Equals(snap.HostName, "Überlebender", StringComparison.Ordinal)
                    ? snap.HostName
                    : SteamFriends.GetFriendPersonaName(friendId);

                results.Add(new CoopFriendLobbyInfo(
                    lobbyId: lobbyId,
                    hostSteamId: hostSteamId,
                    hostPersonaName: displayName,
                    sectorId: snap.SectorId,
                    timeOfDay: snap.TimeOfDay,
                    currentPlayers: Math.Max(1, snap.CurrentPlayers),
                    maxPlayers: snap.MaxPlayers,
                    inRaid: snap.InRaid,
                    protocolVersion: snap.ProtocolVersion,
                    appId: myAppId));
            }

            return results;
        }

        private void HandleLobbyDataUpdated(LobbyDataUpdate_t evt)
        {
            if (evt.m_bSuccess == 0 || !_pendingFriendLobbyDataIds.Remove(evt.m_ulSteamIDLobby))
            {
                return;
            }

            if (!IsAvailable)
            {
                return;
            }

            List<CoopFriendLobbyInfo> refreshed = CollectFriendLobbies(requestMissingData: false);
            FriendLobbiesRefreshed?.Invoke(refreshed);
        }

        private static string MapEnterResponseToDe(EChatRoomEnterResponse response)
        {
            switch (response)
            {
                case EChatRoomEnterResponse.k_EChatRoomEnterResponseFull:
                    return "Steam-Lobby ist bereits voll (maximal 4 Spieler).";
                case EChatRoomEnterResponse.k_EChatRoomEnterResponseDoesntExist:
                    return "Steam-Lobby existiert nicht mehr (Host hat sie beendet).";
                case EChatRoomEnterResponse.k_EChatRoomEnterResponseNotAllowed:
                    return "Beitritt nicht erlaubt — Lobby ist privat oder Raid läuft bereits.";
                case EChatRoomEnterResponse.k_EChatRoomEnterResponseBanned:
                    return "Beitritt zu dieser Steam-Lobby wurde abgelehnt.";
                case EChatRoomEnterResponse.k_EChatRoomEnterResponseError:
                default:
                    return string.Format(CultureInfo.InvariantCulture, "Steam-Lobby-Beitritt fehlgeschlagen ({0}).", response);
            }
        }
#endif
    }
}
