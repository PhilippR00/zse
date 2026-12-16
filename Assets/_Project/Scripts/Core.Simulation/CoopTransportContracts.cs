using System;
using System.Globalization;

namespace ZSE.Core.Simulation
{
    public enum CoopTransportMode
    {
        DirectIp = 0,
        SteamP2pLobby = 1
    }

    /// <summary>
    /// Transport-agnostic invite descriptor supporting both local Direct-IP/LAN endpoints
    /// and Steamworks P2P lobby / Steam Friend invites. Pure deterministic C#, zero Unity dependencies.
    /// </summary>
    public readonly struct CoopInviteDescriptor : IEquatable<CoopInviteDescriptor>
    {
        public CoopTransportMode TransportMode { get; }
        public ulong LobbyId { get; }
        public ulong HostSteamId { get; }
        public string DirectIpAddress { get; }
        public ushort Port { get; }
        public string HostDisplayName { get; }
        public string SectorId { get; }
        public int CurrentPlayers { get; }
        public int MaxPlayers { get; }

        public bool IsValid => TransportMode == CoopTransportMode.SteamP2pLobby
            ? LobbyId != 0UL
            : !string.IsNullOrWhiteSpace(DirectIpAddress) && Port >= CoopLobbyState.MinAllowedPort && Port != 7979;

        public CoopInviteDescriptor(
            CoopTransportMode transportMode,
            ulong lobbyId = 0UL,
            ulong hostSteamId = 0UL,
            string directIpAddress = CoopLobbyState.DefaultAddress,
            ushort port = CoopLobbyState.DefaultPort,
            string hostDisplayName = "Host",
            string sectorId = ProfileSaveRecord.DefaultSectorId,
            int currentPlayers = 1,
            int maxPlayers = CoopLobbyState.MaxPlayers)
        {
            TransportMode = transportMode;
            LobbyId = lobbyId;
            HostSteamId = hostSteamId;
            DirectIpAddress = string.IsNullOrWhiteSpace(directIpAddress) ? CoopLobbyState.DefaultAddress : directIpAddress.Trim();
            Port = port == 0 ? CoopLobbyState.DefaultPort : port;
            HostDisplayName = CoopJoinRequest.SanitizeName(hostDisplayName);
            SectorId = string.IsNullOrWhiteSpace(sectorId) ? ProfileSaveRecord.DefaultSectorId : sectorId.Trim();
            MaxPlayers = Math.Clamp(maxPlayers <= 0 ? CoopLobbyState.MaxPlayers : maxPlayers, 1, CoopLobbyState.MaxPlayers);
            CurrentPlayers = Math.Clamp(currentPlayers <= 0 ? 1 : currentPlayers, 1, MaxPlayers);
        }

        public CoopInviteDescriptor WithPlayerCount(int currentPlayers, string sectorId = null)
        {
            return new CoopInviteDescriptor(
                TransportMode,
                LobbyId,
                HostSteamId,
                DirectIpAddress,
                Port,
                HostDisplayName,
                string.IsNullOrWhiteSpace(sectorId) ? SectorId : sectorId,
                currentPlayers,
                MaxPlayers);
        }

        public string ToInviteToken()
        {
            if (TransportMode == CoopTransportMode.SteamP2pLobby)
            {
                if (HostSteamId != 0UL)
                {
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "steam://joinlobby/0/{0}/{1}",
                        LobbyId,
                        HostSteamId);
                }

                return string.Format(CultureInfo.InvariantCulture, "zse-steam://{0}", LobbyId);
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "zse-lan://{0}:{1}",
                DirectIpAddress,
                Port);
        }

        public static bool TryParseInviteToken(string token, out CoopInviteDescriptor descriptor)
        {
            return TryParseInviteToken(token, out descriptor, out _);
        }

        public static bool TryParseInviteToken(string token, out CoopInviteDescriptor descriptor, out string errorDe)
        {
            descriptor = default;
            errorDe = string.Empty;

            if (string.IsNullOrWhiteSpace(token))
            {
                errorDe = "Einladungs-Token oder IP-Adresse darf nicht leer sein.";
                return false;
            }

            string trimmed = token.Trim();

            const string steamJoinPrefix = "steam://joinlobby/";
            if (trimmed.StartsWith(steamJoinPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string rest = trimmed.Substring(steamJoinPrefix.Length).Trim('/');
                string[] parts = rest.Split('/');
                if (parts.Length < 2 || parts.Length > 3)
                {
                    errorDe = "Ungültiges Steam-Lobby-Format (erwartet: steam://joinlobby/<appId>/<lobbyId>[/<steamId>]).";
                    return false;
                }

                if (!ulong.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out _) ||
                    !ulong.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong lobbyId) ||
                    lobbyId == 0UL)
                {
                    errorDe = "Ungültige Steam-Lobby-ID im Invite-Link.";
                    return false;
                }

                ulong hostSteamId = 0UL;
                if (parts.Length == 3 &&
                    !ulong.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out hostSteamId))
                {
                    errorDe = "Ungültige Host-Steam-ID im Invite-Link.";
                    return false;
                }

                descriptor = new CoopInviteDescriptor(
                    CoopTransportMode.SteamP2pLobby,
                    lobbyId: lobbyId,
                    hostSteamId: hostSteamId);
                return true;
            }

            const string zseSteamPrefix = "zse-steam://";
            if (trimmed.StartsWith(zseSteamPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string rest = trimmed.Substring(zseSteamPrefix.Length).Trim('/');
                string[] parts = rest.Split('/');
                if (parts.Length < 1 || parts.Length > 2 ||
                    !ulong.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong lobbyId) ||
                    lobbyId == 0UL)
                {
                    errorDe = "Ungültige Steam-Lobby-ID (erwartet: zse-steam://<lobbyId>).";
                    return false;
                }

                ulong hostSteamId = 0UL;
                if (parts.Length == 2 &&
                    !ulong.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out hostSteamId))
                {
                    errorDe = "Ungültige Host-Steam-ID im zse-steam-Token.";
                    return false;
                }

                descriptor = new CoopInviteDescriptor(
                    CoopTransportMode.SteamP2pLobby,
                    lobbyId: lobbyId,
                    hostSteamId: hostSteamId);
                return true;
            }

            const string zseLanPrefix = "zse-lan://";
            string endpoint = trimmed.StartsWith(zseLanPrefix, StringComparison.OrdinalIgnoreCase)
                ? trimmed.Substring(zseLanPrefix.Length).Trim('/')
                : trimmed;

            if (endpoint.Contains("://", StringComparison.Ordinal))
            {
                errorDe = "Unbekanntes Einladungs-Protokoll.";
                return false;
            }

            string rawIp = endpoint;
            int rawPort = CoopLobbyState.DefaultPort;
            int colonIdx = endpoint.LastIndexOf(':');
            if (colonIdx >= 0)
            {
                rawIp = endpoint.Substring(0, colonIdx);
                string portPart = endpoint.Substring(colonIdx + 1);
                if (!int.TryParse(portPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out rawPort))
                {
                    errorDe = "Ungültiger Port im Verbindungs-String.";
                    return false;
                }
            }

            if (!CoopLobbyState.TryValidateEndpoint(rawIp, rawPort, out string normalizedIp, out ushort validPort, out string endpointErr))
            {
                errorDe = endpointErr;
                return false;
            }

            descriptor = new CoopInviteDescriptor(
                CoopTransportMode.DirectIp,
                directIpAddress: normalizedIp,
                port: validPort);
            return true;
        }

        public bool Equals(CoopInviteDescriptor other)
        {
            return TransportMode == other.TransportMode &&
                   LobbyId == other.LobbyId &&
                   HostSteamId == other.HostSteamId &&
                   string.Equals(DirectIpAddress, other.DirectIpAddress, StringComparison.Ordinal) &&
                   Port == other.Port &&
                   string.Equals(HostDisplayName, other.HostDisplayName, StringComparison.Ordinal) &&
                   string.Equals(SectorId, other.SectorId, StringComparison.Ordinal) &&
                   CurrentPlayers == other.CurrentPlayers &&
                   MaxPlayers == other.MaxPlayers;
        }

        public override bool Equals(object obj) => obj is CoopInviteDescriptor other && Equals(other);

        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add((int)TransportMode);
            hash.Add(LobbyId);
            hash.Add(HostSteamId);
            hash.Add(DirectIpAddress);
            hash.Add(Port);
            hash.Add(HostDisplayName);
            hash.Add(SectorId);
            hash.Add(CurrentPlayers);
            hash.Add(MaxPlayers);
            return hash.ToHashCode();
        }
    }

    public readonly struct CoopConnectionResult
    {
        public bool Succeeded { get; }
        public CoopTransportMode TransportMode { get; }
        public string ReasonCode { get; }
        public string MessageDe { get; }
        public CoopInviteDescriptor InviteDescriptor { get; }

        public CoopConnectionResult(
            bool succeeded,
            CoopTransportMode transportMode,
            string reasonCode,
            string messageDe,
            CoopInviteDescriptor inviteDescriptor = default)
        {
            Succeeded = succeeded;
            TransportMode = transportMode;
            ReasonCode = reasonCode ?? string.Empty;
            MessageDe = messageDe ?? string.Empty;
            InviteDescriptor = inviteDescriptor;
        }
    }

    /// <summary>
    /// Pure C# transport &amp; friend-invite backend contract so Direct-IP/LAN (UnityTransport)
    /// and Steamworks P2P Lobby / Friend Invite Overlay plug in cleanly without rewriting Co-op logic.
    /// </summary>
    public interface ICoopInviteAndTransportBackend
    {
        CoopTransportMode Mode { get; }
        bool IsAvailable { get; }
        bool SupportsFriendInvites { get; }
        string BackendDisplayNameDe { get; }

        event Action<CoopInviteDescriptor> ExternalInviteJoinRequested;

        CoopConnectionResult StartHost(
            string bindAddress,
            ushort port,
            string hostDisplayName,
            string sectorId,
            int maxPlayers);

        CoopConnectionResult JoinByInvite(CoopInviteDescriptor invite);

        CoopActionResult RequestOpenFriendInviteOverlay(CoopInviteDescriptor activeInvite);

        void Shutdown();
    }
}
