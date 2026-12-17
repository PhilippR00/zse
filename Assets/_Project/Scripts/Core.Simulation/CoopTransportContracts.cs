using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSE.Core.Simulation
{
    public enum CoopTransportMode
    {
        DirectIp = 0,
        SteamP2pLobby = 1
    }

    /// <summary>
    /// Issue #19: Online/in-game Steam friend entry for direct in-game SteamMatchmaking.InviteUserToLobby
    /// when the native Steam Overlay (Shift+Tab) is not injected (e.g., launching standalone outside Steam).
    /// </summary>
    public readonly struct CoopSteamFriendInfo : IEquatable<CoopSteamFriendInfo>
    {
        public ulong SteamId { get; }
        public string PersonaName { get; }
        public bool IsOnline { get; }
        public bool IsInGame { get; }
        public bool IsPlayingSameGame { get; }

        public CoopSteamFriendInfo(
            ulong steamId,
            string personaName,
            bool isOnline,
            bool isInGame,
            bool isPlayingSameGame)
        {
            SteamId = steamId;
            PersonaName = string.IsNullOrWhiteSpace(personaName) ? "Steam-Freund" : personaName.Trim();
            IsOnline = isOnline;
            IsInGame = isInGame;
            IsPlayingSameGame = isPlayingSameGame;
        }

        public bool Equals(CoopSteamFriendInfo other) =>
            SteamId == other.SteamId &&
            string.Equals(PersonaName, other.PersonaName, StringComparison.Ordinal) &&
            IsOnline == other.IsOnline &&
            IsInGame == other.IsInGame &&
            IsPlayingSameGame == other.IsPlayingSameGame;

        public override bool Equals(object obj) => obj is CoopSteamFriendInfo other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(SteamId, PersonaName, IsOnline, IsInGame, IsPlayingSameGame);
    }

    /// <summary>
    /// Canonical Steam Lobby metadata keys and protocol constants shared between Host and Clients.
    /// </summary>
    public static class CoopSteamLobbyMetadataKeys
    {
        public const string CurrentProtocolVersion = "zse-coop-v1";
        public const string HostSteamId = "zse_host_steam_id";
        public const string HostName = "zse_host_name";
        public const string SectorId = "zse_sector_id";
        public const string TimeOfDay = "zse_time_of_day";
        public const string ProtocolVersion = "zse_protocol_version";
        public const string InRaid = "zse_in_raid";
        public const string PlayerCount = "zse_player_count";
        public const string MaxPlayers = "zse_max_players";
        public const string RichPresenceConnectKey = "connect";
        public const string RichPresenceGroupKey = "steam_player_group";
        public const string RichPresenceGroupSizeKey = "steam_player_group_size";
        public const string RichPresenceStatusKey = "status";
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
        public uint AppId { get; }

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
            int maxPlayers = CoopLobbyState.MaxPlayers,
            uint appId = 0U)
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
            AppId = appId;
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
                MaxPlayers,
                AppId);
        }

        public CoopInviteDescriptor WithAppId(uint appId)
        {
            return new CoopInviteDescriptor(
                TransportMode,
                LobbyId,
                HostSteamId,
                DirectIpAddress,
                Port,
                HostDisplayName,
                SectorId,
                CurrentPlayers,
                MaxPlayers,
                appId);
        }

        public string ToInviteToken()
        {
            if (TransportMode == CoopTransportMode.SteamP2pLobby)
            {
                if (HostSteamId != 0UL)
                {
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "steam://joinlobby/{0}/{1}/{2}",
                        AppId,
                        LobbyId,
                        HostSteamId);
                }

                if (AppId != 0U)
                {
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "steam://joinlobby/{0}/{1}",
                        AppId,
                        LobbyId);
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

            const string connectLobbyPrefix = "+connect_lobby";
            if (trimmed.StartsWith(connectLobbyPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string rest = trimmed.Substring(connectLobbyPrefix.Length).Trim();
                if (ulong.TryParse(rest, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong cliLobbyId) &&
                    cliLobbyId != 0UL)
                {
                    descriptor = new CoopInviteDescriptor(
                        CoopTransportMode.SteamP2pLobby,
                        lobbyId: cliLobbyId);
                    return true;
                }

                errorDe = "Ungültiges +connect_lobby-Argument (erwartet: +connect_lobby <lobbyId>).";
                return false;
            }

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

                if (!uint.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedAppId) ||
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
                    hostSteamId: hostSteamId,
                    appId: parsedAppId);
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

        /// <summary>
        /// Parses Steam cold-launch CLI arguments (e.g. "+connect_lobby 109775241023456789" or "+connect_lobby=109775241023456789").
        /// Pure deterministic C# for Headless &amp; EditMode verification.
        /// </summary>
        public static bool TryParseSteamConnectLobbyArgs(
            IReadOnlyList<string> args,
            out CoopInviteDescriptor descriptor,
            uint appId = CoopRaidConfig.DefaultSteamAppId)
        {
            descriptor = default;
            if (args == null || args.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < args.Count; i++)
            {
                string arg = args[i];
                if (string.IsNullOrWhiteSpace(arg))
                {
                    continue;
                }

                string trimmed = arg.Trim();
                if (string.Equals(trimmed, "+connect_lobby", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Count &&
                        !string.IsNullOrWhiteSpace(args[i + 1]) &&
                        ulong.TryParse(args[i + 1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong lobbyId) &&
                        lobbyId != 0UL)
                    {
                        descriptor = new CoopInviteDescriptor(
                            CoopTransportMode.SteamP2pLobby,
                            lobbyId: lobbyId,
                            appId: appId);
                        return true;
                    }

                    return false;
                }

                const string equalsPrefix = "+connect_lobby=";
                if (trimmed.StartsWith(equalsPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    string valuePart = trimmed.Substring(equalsPrefix.Length).Trim();
                    if (ulong.TryParse(valuePart, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong lobbyId) &&
                        lobbyId != 0UL)
                    {
                        descriptor = new CoopInviteDescriptor(
                            CoopTransportMode.SteamP2pLobby,
                            lobbyId: lobbyId,
                            appId: appId);
                        return true;
                    }

                    return false;
                }

                if (trimmed.StartsWith("+connect_lobby ", StringComparison.OrdinalIgnoreCase))
                {
                    string valuePart = trimmed.Substring("+connect_lobby ".Length).Trim();
                    if (ulong.TryParse(valuePart, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong lobbyId) &&
                        lobbyId != 0UL)
                    {
                        descriptor = new CoopInviteDescriptor(
                            CoopTransportMode.SteamP2pLobby,
                            lobbyId: lobbyId,
                            appId: appId);
                        return true;
                    }

                    return false;
                }
            }

            return false;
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
                   MaxPlayers == other.MaxPlayers &&
                   AppId == other.AppId;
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
            hash.Add(AppId);
            return hash.ToHashCode();
        }
    }

    public readonly struct CoopFriendLobbyInfo : IEquatable<CoopFriendLobbyInfo>
    {
        public ulong LobbyId { get; }
        public ulong HostSteamId { get; }
        public string HostPersonaName { get; }
        public string SectorId { get; }
        public RaidTimeOfDayPreset TimeOfDay { get; }
        public int CurrentPlayers { get; }
        public int MaxPlayers { get; }
        public bool InRaid { get; }
        public string ProtocolVersion { get; }
        public uint AppId { get; }

        public bool IsZseLobby => !string.IsNullOrEmpty(ProtocolVersion);

        public bool IsProtocolCompatible =>
            !string.IsNullOrEmpty(ProtocolVersion) &&
            string.Equals(ProtocolVersion, CoopSteamLobbyMetadataKeys.CurrentProtocolVersion, StringComparison.Ordinal);

        public bool CanJoin => LobbyId != 0UL && !InRaid && CurrentPlayers < MaxPlayers && IsProtocolCompatible;

        public CoopFriendLobbyInfo(
            ulong lobbyId,
            ulong hostSteamId,
            string hostPersonaName,
            string sectorId = ProfileSaveRecord.DefaultSectorId,
            RaidTimeOfDayPreset timeOfDay = RaidTimeOfDayPreset.LateAutumnDay,
            int currentPlayers = 1,
            int maxPlayers = CoopLobbyState.MaxPlayers,
            bool inRaid = false,
            string protocolVersion = CoopSteamLobbyMetadataKeys.CurrentProtocolVersion,
            uint appId = CoopRaidConfig.DefaultSteamAppId)
        {
            LobbyId = lobbyId;
            HostSteamId = hostSteamId;
            HostPersonaName = CoopJoinRequest.SanitizeName(hostPersonaName);
            SectorId = string.IsNullOrWhiteSpace(sectorId) ? ProfileSaveRecord.DefaultSectorId : sectorId.Trim();
            TimeOfDay = timeOfDay;
            MaxPlayers = Math.Clamp(maxPlayers <= 0 ? CoopLobbyState.MaxPlayers : maxPlayers, 1, CoopLobbyState.MaxPlayers);
            CurrentPlayers = Math.Clamp(currentPlayers <= 0 ? 1 : currentPlayers, 1, MaxPlayers);
            InRaid = inRaid;
            ProtocolVersion = protocolVersion ?? string.Empty;
            AppId = appId;
        }

        public CoopInviteDescriptor ToInviteDescriptor()
        {
            return new CoopInviteDescriptor(
                CoopTransportMode.SteamP2pLobby,
                lobbyId: LobbyId,
                hostSteamId: HostSteamId,
                hostDisplayName: HostPersonaName,
                sectorId: SectorId,
                currentPlayers: CurrentPlayers,
                maxPlayers: MaxPlayers,
                appId: AppId);
        }

        public bool Equals(CoopFriendLobbyInfo other)
        {
            return LobbyId == other.LobbyId &&
                   HostSteamId == other.HostSteamId &&
                   string.Equals(HostPersonaName, other.HostPersonaName, StringComparison.Ordinal) &&
                   string.Equals(SectorId, other.SectorId, StringComparison.Ordinal) &&
                   TimeOfDay == other.TimeOfDay &&
                   CurrentPlayers == other.CurrentPlayers &&
                   MaxPlayers == other.MaxPlayers &&
                   InRaid == other.InRaid &&
                   string.Equals(ProtocolVersion, other.ProtocolVersion, StringComparison.Ordinal) &&
                   AppId == other.AppId;
        }

        public override bool Equals(object obj) => obj is CoopFriendLobbyInfo other && Equals(other);

        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(LobbyId);
            hash.Add(HostSteamId);
            hash.Add(HostPersonaName);
            hash.Add(SectorId);
            hash.Add((int)TimeOfDay);
            hash.Add(CurrentPlayers);
            hash.Add(MaxPlayers);
            hash.Add(InRaid);
            hash.Add(ProtocolVersion);
            hash.Add(AppId);
            return hash.ToHashCode();
        }
    }

    public readonly struct CoopSteamLobbyMetadataSnapshot
    {
        public ulong LobbyId { get; }
        public ulong OwnerSteamId { get; }
        public ulong HostSteamIdMetadata { get; }
        public string HostName { get; }
        public string SectorId { get; }
        public RaidTimeOfDayPreset TimeOfDay { get; }
        public string ProtocolVersion { get; }
        public bool InRaid { get; }
        public int CurrentPlayers { get; }
        public int MaxPlayers { get; }
        public uint AppId { get; }

        public ulong EffectiveHostSteamId => HostSteamIdMetadata != 0UL ? HostSteamIdMetadata : OwnerSteamId;

        public CoopSteamLobbyMetadataSnapshot(
            ulong lobbyId,
            ulong ownerSteamId,
            ulong hostSteamIdMetadata,
            string hostName,
            string sectorId,
            RaidTimeOfDayPreset timeOfDay,
            string protocolVersion,
            bool inRaid,
            int currentPlayers,
            int maxPlayers,
            uint appId = CoopRaidConfig.DefaultSteamAppId)
        {
            LobbyId = lobbyId;
            OwnerSteamId = ownerSteamId;
            HostSteamIdMetadata = hostSteamIdMetadata;
            HostName = CoopJoinRequest.SanitizeName(hostName);
            SectorId = string.IsNullOrWhiteSpace(sectorId) ? ProfileSaveRecord.DefaultSectorId : sectorId.Trim();
            TimeOfDay = timeOfDay;
            ProtocolVersion = protocolVersion != null ? protocolVersion.Trim() : string.Empty;
            InRaid = inRaid;
            MaxPlayers = Math.Clamp(maxPlayers <= 0 ? CoopLobbyState.MaxPlayers : maxPlayers, 1, CoopLobbyState.MaxPlayers);
            CurrentPlayers = Math.Max(0, currentPlayers);
            AppId = appId;
        }
    }

    /// <summary>
    /// Pure C# validation rules for Steam Lobby joinability, protocol version compatibility,
    /// capacity checks, and transport selection fallback rules.
    /// </summary>
    public static class CoopSteamLobbyValidator
    {
        public static int ResolveEffectivePlayerCount(int steamReportedMembers, int metadataPlayerCount)
        {
            if (steamReportedMembers > 0)
            {
                return steamReportedMembers;
            }

            return metadataPlayerCount > 0 ? metadataPlayerCount : 1;
        }

        public static CoopActionResult ValidateJoinMetadata(
            CoopSteamLobbyMetadataSnapshot meta,
            string expectedProtocolVersion = CoopSteamLobbyMetadataKeys.CurrentProtocolVersion,
            ulong localSteamId = 0UL)
        {
            if (meta.LobbyId == 0UL || meta.EffectiveHostSteamId == 0UL)
            {
                return new CoopActionResult(
                    false,
                    "STEAM_LOBBY_INVALID_HOST",
                    "Steam-Lobby konnte keinem gültigen Host zugeordnet werden.");
            }

            if (localSteamId != 0UL &&
                (meta.EffectiveHostSteamId == localSteamId || meta.OwnerSteamId == localSteamId))
            {
                return new CoopActionResult(
                    false,
                    "SELF_JOIN_NOT_ALLOWED",
                    "Beitritt zur eigenen Steam-Lobby nicht möglich.");
            }

            if (meta.HostSteamIdMetadata != 0UL &&
                meta.OwnerSteamId != 0UL &&
                meta.HostSteamIdMetadata != meta.OwnerSteamId)
            {
                return new CoopActionResult(
                    false,
                    "HOST_LEFT_LOBBY",
                    "Der ursprüngliche Host hat die Steam-Lobby bereits verlassen.");
            }

            if (!string.IsNullOrEmpty(expectedProtocolVersion) &&
                !string.Equals(meta.ProtocolVersion, expectedProtocolVersion, StringComparison.Ordinal))
            {
                string got = string.IsNullOrEmpty(meta.ProtocolVersion) ? "unbekannt" : meta.ProtocolVersion;
                return new CoopActionResult(
                    false,
                    "PROTOCOL_VERSION_MISMATCH",
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Versionskonflikt: Host nutzt '{0}', lokal wird '{1}' erwartet.",
                        got,
                        expectedProtocolVersion));
            }

            if (meta.InRaid)
            {
                return new CoopActionResult(
                    false,
                    "RAID_IN_PROGRESS",
                    "Beitritt nicht möglich: Der Trupp befindet sich bereits in einem laufenden Raid.");
            }

            // Note: After SteamMatchmaking.JoinLobby succeeds, GetNumLobbyMembers already includes the local client.
            // So > MaxPlayers means over capacity; for pre-join checks callers pass currentPlayersBeforeJoin + 1 or check via CanAcceptAnotherPlayer.
            if (meta.CurrentPlayers > meta.MaxPlayers)
            {
                return new CoopActionResult(
                    false,
                    "LOBBY_FULL",
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Steam-Lobby ist voll (maximal {0} Spieler).",
                        meta.MaxPlayers));
            }

            return new CoopActionResult(
                true,
                "STEAM_LOBBY_VALIDATED",
                string.Format(CultureInfo.InvariantCulture, "Steam-Lobby von {0} geprüft — verbinde über Steam-Server...", meta.HostName));
        }

        public static CoopActionResult ValidatePreJoinFriendLobby(
            CoopFriendLobbyInfo info,
            string expectedProtocolVersion = CoopSteamLobbyMetadataKeys.CurrentProtocolVersion)
        {
            if (info.LobbyId == 0UL)
            {
                return new CoopActionResult(false, "STEAM_LOBBY_INVALID_HOST", "Ungültige Steam-Freundes-Lobby.");
            }

            if (string.IsNullOrEmpty(info.ProtocolVersion))
            {
                return new CoopActionResult(
                    false,
                    "NON_ZSE_LOBBY",
                    "Diese Steam-Lobby gehört nicht zu ZSE (Protokoll-Metadaten fehlen).");
            }

            if (!string.IsNullOrEmpty(expectedProtocolVersion) &&
                !string.Equals(info.ProtocolVersion, expectedProtocolVersion, StringComparison.Ordinal))
            {
                return new CoopActionResult(
                    false,
                    "PROTOCOL_VERSION_MISMATCH",
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Versionskonflikt bei {0} ({1} ≠ {2}).",
                        info.HostPersonaName,
                        info.ProtocolVersion,
                        expectedProtocolVersion));
            }

            if (info.InRaid)
            {
                return new CoopActionResult(
                    false,
                    "RAID_IN_PROGRESS",
                    string.Format(CultureInfo.InvariantCulture, "{0} ist bereits im laufenden Raid.", info.HostPersonaName));
            }

            if (info.CurrentPlayers >= info.MaxPlayers)
            {
                return new CoopActionResult(
                    false,
                    "LOBBY_FULL",
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Lobby von {0} ist voll ({1}/{2}).",
                        info.HostPersonaName,
                        info.CurrentPlayers,
                        info.MaxPlayers));
            }

            return new CoopActionResult(true, "STEAM_FRIEND_LOBBY_JOINABLE", "Lobby ist offen.");
        }
    }

    public static class CoopTransportSelectionPolicy
    {
        public static CoopTransportMode ResolveDefaultTransport(
            CoopRaidConfig config,
            bool isSteamRuntimeReady,
            bool isBatchMode)
        {
            CoopRaidConfig cfg = config ?? CoopRaidConfig.Default();
            if (isBatchMode || !isSteamRuntimeReady)
            {
                return CoopTransportMode.DirectIp;
            }

            return (cfg.PreferSteamWhenAvailable || cfg.SteamTransportEnabledByDefault)
                ? CoopTransportMode.SteamP2pLobby
                : CoopTransportMode.DirectIp;
        }
    }

    /// <summary>
    /// Deterministic pure-C# timeout state machine for async Steam/NGO join operations.
    /// </summary>
    public sealed class CoopJoinTimeoutTracker
    {
        public bool IsActive { get; private set; }
        public float TimeoutSeconds { get; private set; } = CoopRaidConfig.DefaultSteamJoinTimeoutSeconds;
        public float ElapsedSeconds { get; private set; }
        public string TargetDescription { get; private set; } = string.Empty;
        public float RemainingSeconds => IsActive ? Math.Max(0f, TimeoutSeconds - ElapsedSeconds) : 0f;

        public void Begin(float timeoutSeconds, string targetDescription = "")
        {
            TimeoutSeconds = Math.Max(1.0f, SimMath.SanitizeFinite(timeoutSeconds, CoopRaidConfig.DefaultSteamJoinTimeoutSeconds));
            ElapsedSeconds = 0f;
            TargetDescription = targetDescription ?? string.Empty;
            IsActive = true;
        }

        public bool Tick(float deltaTime)
        {
            if (!IsActive)
            {
                return false;
            }

            if (deltaTime > 0f && !float.IsNaN(deltaTime) && !float.IsInfinity(deltaTime))
            {
                ElapsedSeconds += deltaTime;
            }

            if (ElapsedSeconds >= TimeoutSeconds)
            {
                IsActive = false;
                return true;
            }

            return false;
        }

        public void Complete()
        {
            IsActive = false;
            ElapsedSeconds = 0f;
            TargetDescription = string.Empty;
        }

        public void Cancel()
        {
            Complete();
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
    /// Pure C# transport &amp; friend-invite backend contract so Direct-IP/LAN (UnityTransport),
    /// Steamworks SDR + Lobby / Friend Invite Overlay, and deterministic PlayMode fakes plug in
    /// cleanly without rewriting Co-op gameplay or lobby logic.
    /// </summary>
    public interface ICoopInviteAndTransportBackend
    {
        CoopTransportMode Mode { get; }
        bool IsAvailable { get; }
        bool SupportsFriendInvites { get; }
        bool SupportsAsyncOperations { get; }
        bool IsRelayNetworkReady { get; }
        string LocalPersonaName { get; }
        ulong LocalSteamId { get; }
        uint ActiveAppId { get; }
        string BackendDisplayNameDe { get; }
        string DetailedStatusDe { get; }

        event Action<CoopInviteDescriptor> ExternalInviteJoinRequested;
        event Action<CoopConnectionResult> HostStarted;
        event Action<CoopConnectionResult> JoinCompleted;
        event Action<IReadOnlyList<CoopFriendLobbyInfo>> FriendLobbiesRefreshed;
        event Action StatusChanged;

        CoopConnectionResult StartHost(
            string bindAddress,
            ushort port,
            string hostDisplayName,
            string sectorId,
            int maxPlayers);

        void BeginStartHost(
            string bindAddress,
            ushort port,
            string hostDisplayName,
            string sectorId,
            RaidTimeOfDayPreset timeOfDay,
            int maxPlayers);

        CoopConnectionResult JoinByInvite(CoopInviteDescriptor invite);

        void BeginJoinByInvite(CoopInviteDescriptor invite);

        void UpdateLobbyMetadata(
            string sectorId,
            RaidTimeOfDayPreset timeOfDay,
            bool isRaidInProgress,
            int currentPlayers,
            int maxPlayers);

        void RequestRefreshFriendLobbies();

        void SetRichPresence(string statusTextDe, ulong lobbyId, int currentPlayers, int maxPlayers);

        void ClearRichPresence();

        CoopActionResult RequestOpenFriendInviteOverlay(CoopInviteDescriptor activeInvite);

        void Shutdown();
    }
}
