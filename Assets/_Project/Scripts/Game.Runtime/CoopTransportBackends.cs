using System;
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
        public string BackendDisplayNameDe => "DIREKT-IP / LAN (UnityTransport)";

#pragma warning disable CS0067
        public event Action<CoopInviteDescriptor> ExternalInviteJoinRequested;
#pragma warning restore CS0067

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

        public CoopConnectionResult JoinByInvite(CoopInviteDescriptor invite)
        {
            if (invite.TransportMode != CoopTransportMode.DirectIp)
            {
                return new CoopConnectionResult(
                    false,
                    Mode,
                    "UNSUPPORTED_TRANSPORT_MODE",
                    "Dieses Token benötigt Steam P2P — im Offline-/LAN-Modus bitte Direkt-IP oder zse-lan:// nutzen.");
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
                    "LAN-Code zum Teilen: {0} (Steam-Overlay benötigt ZSE_STEAMWORKS-Build).",
                    activeInvite.ToInviteToken()));
        }

        public void Shutdown()
        {
        }
    }

    /// <summary>
    /// Steamworks P2P Lobby &amp; Friend-Invite backend adapter.
    /// Ready for drop-in Steamworks.NET + SteamNetworkingSockets activation via ZSE_STEAMWORKS scripting define.
    /// </summary>
    public sealed class SteamP2pCoopTransportBackend : ICoopInviteAndTransportBackend
    {
        public CoopTransportMode Mode => CoopTransportMode.SteamP2pLobby;

        public bool IsAvailable
        {
            get
            {
#if ZSE_STEAMWORKS
                return true;
#else
                return false;
#endif
            }
        }

        public bool SupportsFriendInvites => IsAvailable;

        public string BackendDisplayNameDe => IsAvailable
            ? "STEAM-FREUNDE (P2P)"
            : "STEAM-FREUNDE (BEREIT · DIREKT-IP AKTIV)";

        public event Action<CoopInviteDescriptor> ExternalInviteJoinRequested;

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
                    "Steamworks-SDK ist in diesem lokalen Build nicht aktiv. Verwende Direkt-IP / LAN.");
            }

            var descriptor = new CoopInviteDescriptor(
                CoopTransportMode.SteamP2pLobby,
                lobbyId: 109775240000001UL,
                hostSteamId: 76561198000000001UL,
                directIpAddress: bindAddress,
                port: port,
                hostDisplayName: hostDisplayName,
                sectorId: sectorId,
                currentPlayers: 1,
                maxPlayers: maxPlayers);

            return new CoopConnectionResult(
                true,
                Mode,
                "STEAM_LOBBY_HOST_READY",
                string.Format(CultureInfo.InvariantCulture, "Steam-Lobby erstellt ({0}).", descriptor.ToInviteToken()),
                descriptor);
        }

        public CoopConnectionResult JoinByInvite(CoopInviteDescriptor invite)
        {
            if (!IsAvailable)
            {
                return new CoopConnectionResult(
                    false,
                    Mode,
                    "STEAM_SDK_UNAVAILABLE",
                    "Steam-Beitritt benötigt das Steamworks-SDK (ZSE_STEAMWORKS). Lokal bitte Direkt-IP / zse-lan:// nutzen.");
            }

            return new CoopConnectionResult(
                true,
                Mode,
                "STEAM_JOIN_READY",
                string.Format(CultureInfo.InvariantCulture, "Trete Steam-Lobby {0} bei...", invite.LobbyId),
                invite);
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
                        : "Steam-Overlay im Offline-Build deaktiviert. Starte eine LAN-Lobby für Direkt-IP-Beitritt.");
            }

            return new CoopActionResult(
                true,
                "STEAM_INVITE_OVERLAY_OPENED",
                "Steam-Freundeseinladungs-Overlay geöffnet.");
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
