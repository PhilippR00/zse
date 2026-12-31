using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSE.Core.Simulation
{
    public enum CoopSessionRole
    {
        Solo = 0,
        Host = 1,
        Client = 2
    }

    public enum CoopConnectionPhase
    {
        Offline = 0,
        Hosting = 1,
        Connecting = 2,
        Connected = 3
    }

    public enum CoopPlayerRaidOutcome
    {
        InLobby = 0,
        InRaid = 1,
        Extracted = 2,
        ExtractedInfected = 3,
        Died = 4,
        DiedZombified = 5,
        DiedMia = 6,
        Disconnected = 7
    }

    public readonly struct CoopJoinRequest
    {
        public string DisplayName { get; }
        public int PlayerLevel { get; }
        public int Xp { get; }
        public int RaidsCompleted { get; }
        public string LoadoutSummary { get; }
        public bool IsInfectedInHub { get; }
        public bool HasVehicleUnlocked { get; }

        public CoopJoinRequest(
            string displayName,
            int playerLevel,
            int xp,
            int raidsCompleted,
            string loadoutSummary,
            bool isInfectedInHub,
            bool hasVehicleUnlocked = false)
        {
            DisplayName = SanitizeName(displayName);
            PlayerLevel = Math.Max(1, playerLevel);
            Xp = Math.Max(0, xp);
            RaidsCompleted = Math.Max(0, raidsCompleted);
            LoadoutSummary = string.IsNullOrWhiteSpace(loadoutSummary)
                ? "Standard-Ausrüstung"
                : loadoutSummary.Trim();
            IsInfectedInHub = isInfectedInHub;
            HasVehicleUnlocked = hasVehicleUnlocked;
        }

        public static string SanitizeName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return "Überlebender";
            }

            string trimmed = raw.Trim();
            return trimmed.Length > 24 ? trimmed.Substring(0, 24) : trimmed;
        }
    }

    public sealed class CoopLobbyMember
    {
        public int SlotIndex { get; }
        public ulong ClientId { get; }
        public bool IsHost { get; }
        public string DisplayName { get; set; }
        public int PlayerLevel { get; set; }
        public int Xp { get; set; }
        public int RaidsCompleted { get; set; }
        public string LoadoutSummary { get; set; }
        public bool IsReady { get; set; }
        public bool IsInfectedInHub { get; set; }
        public bool HasVehicleUnlocked { get; set; }
        public CoopPlayerRaidOutcome RaidOutcome { get; set; }

        public CoopLobbyMember(int slotIndex, ulong clientId, bool isHost, CoopJoinRequest profile, bool isReady)
        {
            SlotIndex = slotIndex;
            ClientId = clientId;
            IsHost = isHost;
            DisplayName = profile.DisplayName;
            PlayerLevel = profile.PlayerLevel;
            Xp = profile.Xp;
            RaidsCompleted = profile.RaidsCompleted;
            LoadoutSummary = profile.LoadoutSummary;
            IsReady = isReady;
            IsInfectedInHub = profile.IsInfectedInHub;
            HasVehicleUnlocked = profile.HasVehicleUnlocked;
            RaidOutcome = CoopPlayerRaidOutcome.InLobby;
        }

        public CoopLobbyMember Clone()
        {
            var copy = new CoopLobbyMember(
                SlotIndex,
                ClientId,
                IsHost,
                new CoopJoinRequest(
                    DisplayName,
                    PlayerLevel,
                    Xp,
                    RaidsCompleted,
                    LoadoutSummary,
                    IsInfectedInHub,
                    HasVehicleUnlocked),
                IsReady);
            copy.RaidOutcome = RaidOutcome;
            return copy;
        }
    }

    public readonly struct CoopActionResult
    {
        public bool Succeeded { get; }
        public string ReasonCode { get; }
        public string MessageDe { get; }

        public CoopActionResult(bool succeeded, string reasonCode, string messageDe)
        {
            Succeeded = succeeded;
            ReasonCode = reasonCode ?? string.Empty;
            MessageDe = messageDe ?? string.Empty;
        }
    }

    public readonly struct CoopStartCheck
    {
        public bool CanStart { get; }
        public string ReasonCode { get; }
        public string ReasonMessageDe { get; }

        public CoopStartCheck(bool canStart, string reasonCode, string reasonMessageDe)
        {
            CanStart = canStart;
            ReasonCode = reasonCode ?? string.Empty;
            ReasonMessageDe = reasonMessageDe ?? string.Empty;
        }
    }

    public readonly struct CoopPlayerHardcoreEvaluation
    {
        public ulong ClientId { get; }
        public string DisplayName { get; }
        public CoopPlayerRaidOutcome Outcome { get; }
        public bool KeepsCarriedGear { get; }
        public bool KeepsSecureContainerAndStash { get; }
        public bool KeepsXp { get; }
        public bool MarksInfectedInHub { get; }

        public CoopPlayerHardcoreEvaluation(
            ulong clientId,
            string displayName,
            CoopPlayerRaidOutcome outcome,
            bool keepsCarriedGear,
            bool keepsSecureContainerAndStash,
            bool keepsXp,
            bool marksInfectedInHub)
        {
            ClientId = clientId;
            DisplayName = displayName ?? string.Empty;
            Outcome = outcome;
            KeepsCarriedGear = keepsCarriedGear;
            KeepsSecureContainerAndStash = keepsSecureContainerAndStash;
            KeepsXp = keepsXp;
            MarksInfectedInHub = marksInfectedInHub;
        }
    }

    /// <summary>
    /// Pure deterministic C# 2-4 player PvE Listen-Server Co-op lobby & raid outcome state machine.
    /// Zero UnityEngine references; runs headless via dotnet test and Unity EditMode/PlayMode.
    /// Host holds sole authority over slots, sector/time-of-day sync, kicks, and raid deployment.
    /// </summary>
    public sealed class CoopLobbyState
    {
        public const int MaxPlayers = 4;
        public const ushort DefaultPort = 7777;
        public const ushort MinAllowedPort = 1024;
        public const ushort MaxAllowedPort = 65535;
        public const string DefaultAddress = "127.0.0.1";

        private readonly CoopLobbyMember[] _slots = new CoopLobbyMember[MaxPlayers];

        public CoopSessionRole Role { get; private set; } = CoopSessionRole.Solo;
        public CoopConnectionPhase ConnectionPhase { get; private set; } = CoopConnectionPhase.Offline;
        public ulong LocalClientId { get; private set; }
        public ulong HostClientId { get; private set; }
        public string EndpointAddress { get; private set; } = DefaultAddress;
        public ushort EndpointPort { get; private set; } = DefaultPort;
        public string SelectedSectorId { get; private set; } = ProfileSaveRecord.DefaultSectorId;
        public RaidTimeOfDayPreset SelectedTimeOfDay { get; private set; } = RaidTimeOfDayPreset.LateAutumnDay;
        public bool IsRaidInProgress { get; private set; }
        public int StateRevision { get; private set; }
        public CoopTransportMode TransportMode { get; private set; } = CoopTransportMode.DirectIp;
        public CoopInviteDescriptor ActiveInvite { get; private set; }

        public int MemberCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < MaxPlayers; i++)
                {
                    if (_slots[i] != null)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        public bool IsLobbyActive => ConnectionPhase == CoopConnectionPhase.Hosting || ConnectionPhase == CoopConnectionPhase.Connected;
        public bool IsHost => Role == CoopSessionRole.Host && ConnectionPhase == CoopConnectionPhase.Hosting;
        public bool IsClient => Role == CoopSessionRole.Client && (ConnectionPhase == CoopConnectionPhase.Connecting || ConnectionPhase == CoopConnectionPhase.Connected);

        public CoopLobbyMember GetSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= MaxPlayers)
            {
                return null;
            }

            return _slots[slotIndex];
        }

        public CoopLobbyMember FindMemberByClientId(ulong clientId)
        {
            for (int i = 0; i < MaxPlayers; i++)
            {
                if (_slots[i] != null && _slots[i].ClientId == clientId)
                {
                    return _slots[i];
                }
            }

            return null;
        }

        public List<CoopLobbyMember> GetActiveMembersSnapshot()
        {
            var list = new List<CoopLobbyMember>(MaxPlayers);
            for (int i = 0; i < MaxPlayers; i++)
            {
                if (_slots[i] != null)
                {
                    list.Add(_slots[i].Clone());
                }
            }

            return list;
        }

        public static bool TryValidateEndpoint(string rawAddress, int rawPort, out string normalizedIp, out ushort validPort, out string errorDe)
        {
            normalizedIp = DefaultAddress;
            validPort = DefaultPort;
            errorDe = string.Empty;

            string ip = string.IsNullOrWhiteSpace(rawAddress) ? DefaultAddress : rawAddress.Trim();
            if (string.Equals(ip, "localhost", StringComparison.OrdinalIgnoreCase))
            {
                ip = DefaultAddress;
            }

            if (ip.Length > 64 || ip.IndexOf(' ') >= 0)
            {
                errorDe = "Ungültige Host-Adresse (z. B. 127.0.0.1 oder LAN-IP angeben).";
                return false;
            }

            if (rawPort < MinAllowedPort || rawPort > MaxAllowedPort)
            {
                errorDe = string.Format(
                    CultureInfo.InvariantCulture,
                    "Ungültiger Port ({0}–{1} erforderlich).",
                    MinAllowedPort,
                    MaxAllowedPort);
                return false;
            }

            if (rawPort == 7979)
            {
                errorDe = "Port 7979 ist für Unity-Systemdienste reserviert — bitte z. B. 7777 nutzen.";
                return false;
            }

            normalizedIp = ip;
            validPort = (ushort)rawPort;
            return true;
        }

        public CoopActionResult StartHosting(
            ulong hostClientId,
            CoopJoinRequest hostProfile,
            string sectorId,
            RaidTimeOfDayPreset timeOfDay,
            string bindAddress = DefaultAddress,
            ushort port = DefaultPort,
            CoopTransportMode transportMode = CoopTransportMode.DirectIp,
            ulong lobbyId = 0UL,
            ulong hostSteamId = 0UL,
            uint appId = 0U)
        {
            if (!TryValidateEndpoint(bindAddress, port, out string ip, out ushort validPort, out string err))
            {
                return new CoopActionResult(false, "INVALID_ENDPOINT", err);
            }

            ClearSlots();
            Role = CoopSessionRole.Host;
            ConnectionPhase = CoopConnectionPhase.Hosting;
            LocalClientId = hostClientId;
            HostClientId = hostClientId;
            EndpointAddress = ip;
            EndpointPort = validPort;
            SelectedSectorId = string.IsNullOrWhiteSpace(sectorId) ? ProfileSaveRecord.DefaultSectorId : sectorId.Trim();
            SelectedTimeOfDay = timeOfDay;
            IsRaidInProgress = false;
            TransportMode = transportMode;

            _slots[0] = new CoopLobbyMember(0, hostClientId, isHost: true, hostProfile, isReady: true);
            ActiveInvite = new CoopInviteDescriptor(
                transportMode,
                lobbyId,
                hostSteamId,
                ip,
                validPort,
                hostProfile.DisplayName,
                SelectedSectorId,
                currentPlayers: 1,
                maxPlayers: MaxPlayers,
                appId: appId);
            StateRevision++;

            string hostMsg = transportMode == CoopTransportMode.SteamP2pLobby
                ? "Co-op-Lobby über Steam-Server (SDR) gestartet — Freunde können per Steam-Einladung beitreten."
                : string.Format(CultureInfo.InvariantCulture, "Co-op-Lobby gestartet (Port {0}) — Freunde können per IP beitreten.", validPort);

            return new CoopActionResult(true, "HOST_STARTED", hostMsg);
        }

        public void SetTransportAndInvite(CoopTransportMode transportMode, ulong lobbyId = 0UL, ulong hostSteamId = 0UL, uint appId = 0U)
        {
            TransportMode = transportMode;
            string hostName = _slots[0] != null ? _slots[0].DisplayName : "Host";
            ActiveInvite = new CoopInviteDescriptor(
                transportMode,
                lobbyId,
                hostSteamId,
                EndpointAddress,
                EndpointPort,
                hostName,
                SelectedSectorId,
                currentPlayers: Math.Max(1, MemberCount),
                maxPlayers: MaxPlayers,
                appId: appId);
            StateRevision++;
        }

        public CoopActionResult BeginClientConnecting(
            string hostAddress,
            ushort port,
            ulong pendingLocalClientId,
            CoopJoinRequest localProfile,
            CoopTransportMode transportMode = CoopTransportMode.DirectIp,
            ulong lobbyId = 0UL,
            ulong hostSteamId = 0UL,
            uint appId = 0U)
        {
            if (!TryValidateEndpoint(hostAddress, port, out string ip, out ushort validPort, out string err))
            {
                return new CoopActionResult(false, "INVALID_ENDPOINT", err);
            }

            ClearSlots();
            Role = CoopSessionRole.Client;
            ConnectionPhase = CoopConnectionPhase.Connecting;
            LocalClientId = pendingLocalClientId;
            HostClientId = 0;
            EndpointAddress = ip;
            EndpointPort = validPort;
            IsRaidInProgress = false;
            TransportMode = transportMode;
            _slots[0] = new CoopLobbyMember(0, pendingLocalClientId, isHost: false, localProfile, isReady: false);
            ActiveInvite = new CoopInviteDescriptor(
                transportMode,
                lobbyId,
                hostSteamId,
                ip,
                validPort,
                "Host",
                SelectedSectorId,
                currentPlayers: 1,
                maxPlayers: MaxPlayers,
                appId: appId);
            StateRevision++;

            string connectMsg = transportMode == CoopTransportMode.SteamP2pLobby
                ? string.Format(CultureInfo.InvariantCulture, "Verbinde über Steam-Server mit Lobby {0}...", lobbyId)
                : string.Format(CultureInfo.InvariantCulture, "Verbinde mit Host {0}:{1}...", ip, validPort);

            return new CoopActionResult(true, "CLIENT_CONNECTING", connectMsg);
        }

        public void ApplyHostSnapshotAsClient(
            ulong localClientId,
            ulong hostClientId,
            string sectorId,
            RaidTimeOfDayPreset timeOfDay,
            bool isRaidInProgress,
            IReadOnlyList<CoopLobbyMember> replicatedSlots)
        {
            Role = CoopSessionRole.Client;
            ConnectionPhase = CoopConnectionPhase.Connected;
            LocalClientId = localClientId;
            HostClientId = hostClientId;
            SelectedSectorId = string.IsNullOrWhiteSpace(sectorId) ? ProfileSaveRecord.DefaultSectorId : sectorId.Trim();
            SelectedTimeOfDay = timeOfDay;
            IsRaidInProgress = isRaidInProgress;

            ClearSlots();
            if (replicatedSlots != null)
            {
                for (int i = 0; i < replicatedSlots.Count; i++)
                {
                    CoopLobbyMember m = replicatedSlots[i];
                    if (m != null && m.SlotIndex >= 0 && m.SlotIndex < MaxPlayers)
                    {
                        _slots[m.SlotIndex] = m.Clone();
                    }
                }
            }

            StateRevision++;
        }

        public CoopActionResult TryAddClient(ulong clientId, CoopJoinRequest request)
        {
            if (!IsHost)
            {
                return new CoopActionResult(false, "NOT_HOST", "Nur der Host kann Mitspieler aufnehmen.");
            }

            CoopLobbyMember existing = FindMemberByClientId(clientId);
            if (existing != null)
            {
                ApplyProfileToMember(existing, request);
                StateRevision++;
                return new CoopActionResult(true, "CLIENT_UPDATED", $"{existing.DisplayName} aktualisiert.");
            }

            if (IsRaidInProgress)
            {
                return new CoopActionResult(false, "RAID_IN_PROGRESS", "Beitritt während eines laufenden Raids nicht möglich.");
            }

            int freeSlot = -1;
            for (int i = 1; i < MaxPlayers; i++)
            {
                if (_slots[i] == null)
                {
                    freeSlot = i;
                    break;
                }
            }

            if (freeSlot < 0)
            {
                return new CoopActionResult(false, "LOBBY_FULL", "Trupp ist bereits voll (maximal 4 Spieler).");
            }

            _slots[freeSlot] = new CoopLobbyMember(freeSlot, clientId, isHost: false, request, isReady: false);
            RefreshInviteSnapshot();
            StateRevision++;
            return new CoopActionResult(true, "CLIENT_JOINED", $"{_slots[freeSlot].DisplayName} ist Platz {freeSlot + 1:00} beigetreten.");
        }

        public CoopActionResult TryUpdateMemberProfile(ulong clientId, CoopJoinRequest updatedProfile)
        {
            CoopLobbyMember member = FindMemberByClientId(clientId);
            if (member == null)
            {
                return new CoopActionResult(false, "MEMBER_NOT_FOUND", "Mitspieler nicht in der Lobby gefunden.");
            }

            ApplyProfileToMember(member, updatedProfile);
            StateRevision++;
            return new CoopActionResult(true, "PROFILE_UPDATED", $"{member.DisplayName} synchronisiert.");
        }

        public CoopActionResult TrySetReady(ulong clientId, bool ready)
        {
            if (!IsHost && clientId != LocalClientId)
            {
                return new CoopActionResult(false, "NOT_AUTHORIZED", "Fremder Bereit-Status kann nicht geändert werden.");
            }

            CoopLobbyMember member = FindMemberByClientId(clientId);
            if (member == null)
            {
                return new CoopActionResult(false, "MEMBER_NOT_FOUND", "Spieler-Slot nicht gefunden.");
            }

            if (ready && member.IsInfectedInHub)
            {
                member.IsReady = false;
                StateRevision++;
                return new CoopActionResult(false, "INFECTED_IN_HUB", "Infizierte Spieler müssen sich vor Einsatzbereitschaft im Bunker behandeln lassen.");
            }

            member.IsReady = ready;
            StateRevision++;
            return new CoopActionResult(
                true,
                ready ? "READY_ON" : "READY_OFF",
                ready ? $"{member.DisplayName} ist einsatzbereit." : $"{member.DisplayName} wartet.");
        }

        public CoopActionResult TryKickMember(ulong requesterClientId, ulong targetClientId)
        {
            if (!IsHost || requesterClientId != HostClientId)
            {
                return new CoopActionResult(false, "NOT_HOST", "Nur der Host kann Mitspieler entfernen.");
            }

            if (targetClientId == HostClientId)
            {
                return new CoopActionResult(false, "CANNOT_KICK_HOST", "Der Host kann sich nicht selbst entfernen.");
            }

            for (int i = 1; i < MaxPlayers; i++)
            {
                if (_slots[i] != null && _slots[i].ClientId == targetClientId)
                {
                    string removedName = _slots[i].DisplayName;
                    _slots[i] = null;
                    RefreshInviteSnapshot();
                    StateRevision++;
                    return new CoopActionResult(true, "MEMBER_KICKED", $"{removedName} wurde aus der Lobby entfernt.");
                }
            }

            return new CoopActionResult(false, "MEMBER_NOT_FOUND", "Mitspieler nicht gefunden.");
        }

        public CoopActionResult HandleMemberDisconnected(ulong clientId)
        {
            if (clientId == HostClientId && Role == CoopSessionRole.Client)
            {
                ResetToSolo();
                return new CoopActionResult(true, "HOST_DISCONNECTED", "Verbindung zum Host getrennt — zurück im Solo-Modus.");
            }

            for (int i = 0; i < MaxPlayers; i++)
            {
                CoopLobbyMember m = _slots[i];
                if (m != null && m.ClientId == clientId)
                {
                    string name = m.DisplayName;
                    if (m.IsHost)
                    {
                        ResetToSolo();
                        return new CoopActionResult(true, "HOST_STOPPED", "Host-Lobby beendet.");
                    }

                    if (IsRaidInProgress)
                    {
                        m.RaidOutcome = CoopPlayerRaidOutcome.Disconnected;
                        m.IsReady = false;
                    }
                    else
                    {
                        _slots[i] = null;
                    }

                    RefreshInviteSnapshot();
                    StateRevision++;
                    return new CoopActionResult(true, "CLIENT_DISCONNECTED", $"{name} hat die Verbindung getrennt.");
                }
            }

            return new CoopActionResult(false, "MEMBER_NOT_FOUND", "Unbekannter Client getrennt.");
        }

        public CoopActionResult TrySetHostMissionSettings(ulong requesterClientId, string sectorId, RaidTimeOfDayPreset timeOfDay)
        {
            if (IsClient || (IsHost && requesterClientId != HostClientId))
            {
                return new CoopActionResult(false, "HOST_ONLY", "Nur der Host legt Einsatz-Sektor und Tageszeit fest.");
            }

            SelectedSectorId = string.IsNullOrWhiteSpace(sectorId) ? ProfileSaveRecord.DefaultSectorId : sectorId.Trim();
            SelectedTimeOfDay = timeOfDay;
            RefreshInviteSnapshot();
            StateRevision++;
            return new CoopActionResult(true, "MISSION_SYNCED", "Einsatz-Sektor & Tageszeit für den Trupp synchronisiert.");
        }

        public CoopStartCheck EvaluateStartCoopRaid(ulong requesterClientId, SectorDeployCheck hostSectorCheck)
        {
            if (!IsHost || requesterClientId != HostClientId)
            {
                return new CoopStartCheck(false, "HOST_ONLY", "Nur der Host kann den gemeinsamen Einsatz starten.");
            }

            if (IsRaidInProgress)
            {
                return new CoopStartCheck(false, "ALREADY_IN_RAID", "Einsatz läuft bereits.");
            }

            if (!hostSectorCheck.CanDeploy)
            {
                return new CoopStartCheck(false, hostSectorCheck.ReasonCode, hostSectorCheck.ReasonMessageDe);
            }

            for (int i = 0; i < MaxPlayers; i++)
            {
                CoopLobbyMember m = _slots[i];
                if (m == null)
                {
                    continue;
                }

                if (m.IsInfectedInHub)
                {
                    return new CoopStartCheck(
                        false,
                        "MEMBER_INFECTED",
                        $"{m.DisplayName} ist im Bunker infiziert und muss zuerst behandelt werden.");
                }

                if (!m.IsReady)
                {
                    return new CoopStartCheck(
                        false,
                        "MEMBER_NOT_READY",
                        $"{m.DisplayName} ist noch nicht einsatzbereit.");
                }
            }

            return new CoopStartCheck(true, "READY_TO_DEPLOY", "Trupp bereit — Einsatz kann gestartet werden.");
        }

        public CoopActionResult BeginCoopRaid(ulong requesterClientId, SectorDeployCheck hostSectorCheck)
        {
            CoopStartCheck check = EvaluateStartCoopRaid(requesterClientId, hostSectorCheck);
            if (!check.CanStart)
            {
                return new CoopActionResult(false, check.ReasonCode, check.ReasonMessageDe);
            }

            IsRaidInProgress = true;
            for (int i = 0; i < MaxPlayers; i++)
            {
                if (_slots[i] != null)
                {
                    _slots[i].RaidOutcome = CoopPlayerRaidOutcome.InRaid;
                }
            }

            StateRevision++;
            return new CoopActionResult(true, "COOP_RAID_STARTED", "Trupp-Einsatz gestartet.");
        }

        /// <summary>
        /// Evaluates Hardcore extraction / death rules individually per player:
        /// Extracted keeps carried gear, Secure Container, Stash & XP (marks hub infection if extracted infected);
        /// Death / Zombification / MIA loses carried gear while strictly preserving Secure Container, Stash & XP.
        /// </summary>
        public CoopPlayerHardcoreEvaluation EvaluateMemberRaidOutcome(ulong clientId, RaidOutcome outcome, bool extractedInfected)
        {
            CoopLobbyMember member = FindMemberByClientId(clientId);
            string displayName = member != null ? member.DisplayName : "Überlebender";

            CoopPlayerRaidOutcome coopOutcome;
            bool keepsGear;
            bool markInfected = false;

            switch (outcome)
            {
                case RaidOutcome.Extracted:
                    coopOutcome = extractedInfected ? CoopPlayerRaidOutcome.ExtractedInfected : CoopPlayerRaidOutcome.Extracted;
                    keepsGear = true;
                    markInfected = extractedInfected;
                    break;
                case RaidOutcome.ExtractedInfected:
                    coopOutcome = CoopPlayerRaidOutcome.ExtractedInfected;
                    keepsGear = true;
                    markInfected = true;
                    break;
                case RaidOutcome.DiedZombified:
                    coopOutcome = CoopPlayerRaidOutcome.DiedZombified;
                    keepsGear = false;
                    break;
                case RaidOutcome.DiedMia:
                    coopOutcome = CoopPlayerRaidOutcome.DiedMia;
                    keepsGear = false;
                    break;
                default:
                    coopOutcome = CoopPlayerRaidOutcome.Died;
                    keepsGear = false;
                    break;
            }

            if (member != null)
            {
                member.RaidOutcome = coopOutcome;
                member.IsInfectedInHub = markInfected;
                if (markInfected)
                {
                    member.IsReady = false;
                }

                StateRevision++;
            }

            return new CoopPlayerHardcoreEvaluation(
                clientId,
                displayName,
                coopOutcome,
                keepsCarriedGear: keepsGear,
                keepsSecureContainerAndStash: true,
                keepsXp: true,
                marksInfectedInHub: markInfected);
        }

        public bool AreAllSquadMembersFinished()
        {
            bool anyMember = false;
            for (int i = 0; i < MaxPlayers; i++)
            {
                CoopLobbyMember m = _slots[i];
                if (m == null)
                {
                    continue;
                }

                anyMember = true;
                if (m.RaidOutcome == CoopPlayerRaidOutcome.InLobby || m.RaidOutcome == CoopPlayerRaidOutcome.InRaid)
                {
                    return false;
                }
            }

            return anyMember;
        }

        public void ReturnLobbyFromRaid()
        {
            IsRaidInProgress = false;
            for (int i = 0; i < MaxPlayers; i++)
            {
                CoopLobbyMember m = _slots[i];
                if (m == null)
                {
                    continue;
                }

                if (m.RaidOutcome == CoopPlayerRaidOutcome.Disconnected && !m.IsHost)
                {
                    _slots[i] = null;
                    continue;
                }

                m.RaidOutcome = CoopPlayerRaidOutcome.InLobby;
                m.IsReady = m.IsHost && !m.IsInfectedInHub;
            }

            RefreshInviteSnapshot();
            StateRevision++;
        }

        public void ResetToSolo()
        {
            ClearSlots();
            Role = CoopSessionRole.Solo;
            ConnectionPhase = CoopConnectionPhase.Offline;
            LocalClientId = 0;
            HostClientId = 0;
            IsRaidInProgress = false;
            TransportMode = CoopTransportMode.DirectIp;
            ActiveInvite = default;
            StateRevision++;
        }

        private void RefreshInviteSnapshot()
        {
            if (!IsLobbyActive && ConnectionPhase != CoopConnectionPhase.Connecting)
            {
                return;
            }

            ActiveInvite = ActiveInvite.WithPlayerCount(Math.Max(1, MemberCount), SelectedSectorId);
        }

        private void ClearSlots()
        {
            for (int i = 0; i < MaxPlayers; i++)
            {
                _slots[i] = null;
            }
        }

        private static void ApplyProfileToMember(CoopLobbyMember member, CoopJoinRequest request)
        {
            bool wasInfectedInHub = member.IsInfectedInHub;
            member.DisplayName = request.DisplayName;
            member.PlayerLevel = request.PlayerLevel;
            member.Xp = request.Xp;
            member.RaidsCompleted = request.RaidsCompleted;
            member.LoadoutSummary = request.LoadoutSummary;
            member.IsInfectedInHub = request.IsInfectedInHub;
            member.HasVehicleUnlocked = request.HasVehicleUnlocked;
            if (member.IsInfectedInHub)
            {
                member.IsReady = false;
            }
            else if (member.IsHost && wasInfectedInHub)
            {
                // MS1-10: Host is auto-ready in Hub once Medbay treatment clears hub infection.
                member.IsReady = true;
            }
        }
    }
}
