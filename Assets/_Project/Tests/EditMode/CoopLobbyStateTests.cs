using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class CoopLobbyStateTests
    {
        [Test]
        public void Hosting_JoinUpToFour_RejectsFifthAndSupportsKickAndDisconnect()
        {
            var lobby = new CoopLobbyState();
            CoopActionResult hostRes = lobby.StartHosting(
                hostClientId: 0UL,
                hostProfile: new CoopJoinRequest("Philipp", 3, 1200, 5, "Brechstange · 9mm", false, true),
                sectorId: "sector_01_lindenstrasse",
                timeOfDay: RaidTimeOfDayPreset.LateAutumnDay,
                bindAddress: "127.0.0.1",
                port: 7777);

            Assert.That(hostRes.Succeeded, Is.True);
            Assert.That(lobby.IsHost, Is.True);
            Assert.That(lobby.MemberCount, Is.EqualTo(1));
            Assert.That(lobby.GetSlot(0).IsReady, Is.True);

            Assert.That(lobby.TryAddClient(101UL, new CoopJoinRequest("Lukas", 2, 600, 2, "9mm Pistole", false)).Succeeded, Is.True);
            Assert.That(lobby.TryAddClient(102UL, new CoopJoinRequest("Mara", 4, 1800, 9, "Brechstange", false)).Succeeded, Is.True);
            Assert.That(lobby.TryAddClient(103UL, new CoopJoinRequest("Sven", 1, 100, 0, "9mm · 24 Schuss", false)).Succeeded, Is.True);
            Assert.That(lobby.MemberCount, Is.EqualTo(4));

            CoopActionResult fifth = lobby.TryAddClient(104UL, new CoopJoinRequest("Extra", 1, 0, 0, "Test", false));
            Assert.That(fifth.Succeeded, Is.False);
            Assert.That(fifth.ReasonCode, Is.EqualTo("LOBBY_FULL"));

            // Non-host cannot kick
            Assert.That(lobby.TryKickMember(101UL, 102UL).Succeeded, Is.False);
            // Host cannot kick self
            Assert.That(lobby.TryKickMember(0UL, 0UL).Succeeded, Is.False);
            // Host kicks slot 2 client
            CoopActionResult kicked = lobby.TryKickMember(0UL, 102UL);
            Assert.That(kicked.Succeeded, Is.True);
            Assert.That(lobby.MemberCount, Is.EqualTo(3));
            Assert.That(lobby.GetSlot(2), Is.Null);

            // Disconnect removes client cleanly in lobby
            Assert.That(lobby.HandleMemberDisconnected(103UL).Succeeded, Is.True);
            Assert.That(lobby.MemberCount, Is.EqualTo(2));
        }

        [Test]
        public void ReadyGating_InfectionBlocker_AndHostSectorSync_EnforceAuthority()
        {
            var lobby = new CoopLobbyState();
            lobby.StartHosting(
                0UL,
                new CoopJoinRequest("Host", 2, 500, 3, "Loadout A", false),
                "sector_01_lindenstrasse",
                RaidTimeOfDayPreset.LateAutumnDay);
            lobby.TryAddClient(201UL, new CoopJoinRequest("Gast", 2, 500, 2, "Loadout B", isInfectedInHub: true));

            var playableSectorCheck = new SectorDeployCheck(true, "OK", "Bereit");

            // Blocked while guest is infected in hub
            CoopStartCheck infectedCheck = lobby.EvaluateStartCoopRaid(0UL, playableSectorCheck);
            Assert.That(infectedCheck.CanStart, Is.False);
            Assert.That(infectedCheck.ReasonCode, Is.EqualTo("MEMBER_INFECTED"));
            Assert.That(lobby.TrySetReady(201UL, true).Succeeded, Is.False);

            // Guest cures infection -> still not ready until toggled
            lobby.TryUpdateMemberProfile(201UL, new CoopJoinRequest("Gast", 2, 500, 2, "Loadout B", isInfectedInHub: false));
            CoopStartCheck unreadyCheck = lobby.EvaluateStartCoopRaid(0UL, playableSectorCheck);
            Assert.That(unreadyCheck.CanStart, Is.False);
            Assert.That(unreadyCheck.ReasonCode, Is.EqualTo("MEMBER_NOT_READY"));

            // Guest toggles ready -> Host can deploy, non-host cannot
            Assert.That(lobby.TrySetReady(201UL, true).Succeeded, Is.True);
            Assert.That(lobby.EvaluateStartCoopRaid(201UL, playableSectorCheck).CanStart, Is.False);
            Assert.That(lobby.EvaluateStartCoopRaid(0UL, playableSectorCheck).CanStart, Is.True);

            // Host-only sector & time-of-day sync
            Assert.That(lobby.TrySetHostMissionSettings(201UL, "sector_02_altstadt", RaidTimeOfDayPreset.QuarantineNight).Succeeded, Is.False);
            Assert.That(lobby.TrySetHostMissionSettings(0UL, "sector_02_altstadt", RaidTimeOfDayPreset.QuarantineNight).Succeeded, Is.True);
            Assert.That(lobby.SelectedSectorId, Is.EqualTo("sector_02_altstadt"));
            Assert.That(lobby.SelectedTimeOfDay, Is.EqualTo(RaidTimeOfDayPreset.QuarantineNight));
        }

        [Test]
        public void IndividualHardcoreRaidOutcome_EvaluatesPerPlayerWithoutAffectingTeammates()
        {
            var lobby = new CoopLobbyState();
            lobby.StartHosting(
                0UL,
                new CoopJoinRequest("Host", 3, 1000, 4, "9mm", false),
                "sector_02_altstadt",
                RaidTimeOfDayPreset.LateAutumnDay);
            lobby.TryAddClient(301UL, new CoopJoinRequest("Partner", 2, 700, 2, "Brechstange", false));
            lobby.TrySetReady(301UL, true);

            Assert.That(lobby.BeginCoopRaid(0UL, new SectorDeployCheck(true, "OK", "OK")).Succeeded, Is.True);
            Assert.That(lobby.IsRaidInProgress, Is.True);

            // Host extracts infected -> keeps gear + marks infected in hub
            CoopPlayerHardcoreEvaluation hostEval = lobby.EvaluateMemberRaidOutcome(0UL, RaidOutcome.Extracted, extractedInfected: true);
            Assert.That(hostEval.Outcome, Is.EqualTo(CoopPlayerRaidOutcome.ExtractedInfected));
            Assert.That(hostEval.KeepsCarriedGear, Is.True);
            Assert.That(hostEval.KeepsSecureContainerAndStash, Is.True);
            Assert.That(hostEval.KeepsXp, Is.True);
            Assert.That(hostEval.MarksInfectedInHub, Is.True);

            // Partner dies -> loses carried gear, keeps Secure Container, Stash & XP, NOT infected in hub
            CoopPlayerHardcoreEvaluation partnerEval = lobby.EvaluateMemberRaidOutcome(301UL, RaidOutcome.Died, extractedInfected: false);
            Assert.That(partnerEval.Outcome, Is.EqualTo(CoopPlayerRaidOutcome.Died));
            Assert.That(partnerEval.KeepsCarriedGear, Is.False);
            Assert.That(partnerEval.KeepsSecureContainerAndStash, Is.True);
            Assert.That(partnerEval.KeepsXp, Is.True);
            Assert.That(partnerEval.MarksInfectedInHub, Is.False);

            // Return from raid resets lobby cleanly; infected host must not auto-ready
            lobby.ReturnLobbyFromRaid();
            Assert.That(lobby.IsRaidInProgress, Is.False);
            Assert.That(lobby.GetSlot(0).IsInfectedInHub, Is.True);
            Assert.That(lobby.GetSlot(0).IsReady, Is.False);
            Assert.That(lobby.GetSlot(1).RaidOutcome, Is.EqualTo(CoopPlayerRaidOutcome.InLobby));
        }

        [Test]
        public void EndpointValidation_RejectsReservedPort7979AndInvalidPorts()
        {
            Assert.That(CoopLobbyState.TryValidateEndpoint("127.0.0.1", 7979, out _, out _, out _), Is.False);
            Assert.That(CoopLobbyState.TryValidateEndpoint("127.0.0.1", 80, out _, out _, out _), Is.False);
            Assert.That(CoopLobbyState.TryValidateEndpoint("localhost", 7777, out string ip, out ushort port, out _), Is.True);
            Assert.That(ip, Is.EqualTo("127.0.0.1"));
            Assert.That(port, Is.EqualTo(7777));
        }

        [Test]
        public void Issue248_UnknownClientDisconnectDuringHandshake_LeavesHostLobbyIntactAndAllowsSubsequentJoin()
        {
            var lobby = new CoopLobbyState();
            Assert.That(lobby.StartHosting(
                0UL,
                new CoopJoinRequest("Drakton", 18, 79284, 64, "5.56 Karabiner", false, true),
                "sector_01_lindenstrasse",
                RaidTimeOfDayPreset.LateAutumnDay,
                transportMode: CoopTransportMode.SteamP2pLobby,
                lobbyId: 109775249000123456UL,
                hostSteamId: 76561198000000777UL,
                appId: 480U).Succeeded, Is.True);

            int revisionBefore = lobby.StateRevision;
            CoopActionResult unknownDisconnect = lobby.HandleMemberDisconnected(1UL);
            Assert.That(unknownDisconnect.Succeeded, Is.False);
            Assert.That(unknownDisconnect.ReasonCode, Is.EqualTo("MEMBER_NOT_FOUND"));
            Assert.That(unknownDisconnect.MessageDe, Is.EqualTo("Unbekannter Client getrennt."));
            Assert.That(lobby.StateRevision, Is.EqualTo(revisionBefore));
            Assert.That(lobby.IsHost, Is.True);
            Assert.That(lobby.MemberCount, Is.EqualTo(1));
            Assert.That(lobby.GetSlot(0).IsReady, Is.True);

            // Subsequent valid client handshake joins slot 1 and disconnects cleanly
            CoopActionResult joinRes = lobby.TryAddClient(
                2UL,
                new CoopJoinRequest("FallenOne", 12, 12000, 20, "9mm Pistole", false));
            Assert.That(joinRes.Succeeded, Is.True);
            Assert.That(lobby.MemberCount, Is.EqualTo(2));

            CoopActionResult cleanDisconnect = lobby.HandleMemberDisconnected(2UL);
            Assert.That(cleanDisconnect.Succeeded, Is.True);
            Assert.That(cleanDisconnect.ReasonCode, Is.EqualTo("CLIENT_DISCONNECTED"));
            Assert.That(lobby.MemberCount, Is.EqualTo(1));
        }
    }
}
