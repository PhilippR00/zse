using System;
using System.Collections.Generic;
using System.Globalization;
using ZSE.Core.Simulation;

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
        public string BackendDisplayNameDe => "DIREKT-IP / LAN (UnityTransport)";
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
    /// Steamworks SDR &amp; Lobby backend adapter (expanded with full async lifecycle in Step 2).
    /// </summary>
    public sealed class SteamP2pCoopTransportBackend : ICoopInviteAndTransportBackend
    {
        public CoopTransportMode Mode => CoopTransportMode.SteamP2pLobby;

        public bool IsAvailable => false;
        public bool SupportsFriendInvites => IsAvailable;
        public bool SupportsAsyncOperations => true;
        public bool IsRelayNetworkReady => false;
        public string LocalPersonaName => string.Empty;
        public ulong LocalSteamId => 0UL;
        public uint ActiveAppId => CoopRaidConfig.DefaultSteamAppId;

        public string BackendDisplayNameDe => IsAvailable
            ? "STEAM-SERVER (SDR)"
            : "STEAM OFFLINE · LAN-MODUS";

        public string DetailedStatusDe => IsAvailable
            ? "Steam-Server bereit (Valve SDR)."
            : "Steam nicht aktiv — automatischer LAN-/Direkt-IP-Fallback.";

        public event Action<CoopInviteDescriptor> ExternalInviteJoinRequested;
        public event Action<CoopConnectionResult> HostStarted;
        public event Action<CoopConnectionResult> JoinCompleted;
        public event Action<IReadOnlyList<CoopFriendLobbyInfo>> FriendLobbiesRefreshed;
#pragma warning disable CS0067
        public event Action StatusChanged;
#pragma warning restore CS0067

        public CoopConnectionResult StartHost(
            string bindAddress,
            ushort port,
            string hostDisplayName,
            string sectorId,
            int maxPlayers)
        {
            return new CoopConnectionResult(
                false,
                Mode,
                "STEAM_SDK_UNAVAILABLE",
                "Steam-Client ist nicht aktiv. Verwende Direkt-IP / LAN oder starte Steam.");
        }

        public void BeginStartHost(
            string bindAddress,
            ushort port,
            string hostDisplayName,
            string sectorId,
            RaidTimeOfDayPreset timeOfDay,
            int maxPlayers)
        {
            HostStarted?.Invoke(StartHost(bindAddress, port, hostDisplayName, sectorId, maxPlayers));
        }

        public CoopConnectionResult JoinByInvite(CoopInviteDescriptor invite)
        {
            return new CoopConnectionResult(
                false,
                Mode,
                "STEAM_SDK_UNAVAILABLE",
                "Steam-Beitritt benötigt einen laufenden Steam-Client. Lokal bitte Direkt-IP / zse-lan:// nutzen.");
        }

        public void BeginJoinByInvite(CoopInviteDescriptor invite)
        {
            JoinCompleted?.Invoke(JoinByInvite(invite));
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
            return new CoopActionResult(
                false,
                "STEAM_SDK_UNAVAILABLE",
                activeInvite.IsValid
                    ? string.Format(CultureInfo.InvariantCulture, "Steam-Overlay lokal inaktiv — teile stattdessen: {0}", activeInvite.ToInviteToken())
                    : "Steam-Overlay im Offline-Modus deaktiviert. Starte eine LAN-Lobby für Direkt-IP-Beitritt.");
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
        }
    }
}
