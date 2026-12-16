using System;
using System.IO;
using NUnit.Framework;
using ZSE.Core.Simulation;
#if UNITY_EDITOR
using ZSE.Game.Editor;
#endif

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class SteamCoopContractsTests
    {
        [Test]
        public void CoopInviteDescriptor_AppIdRoundTrip_AndBackwardsCompatibility()
        {
            var withAppId = new CoopInviteDescriptor(
                CoopTransportMode.SteamP2pLobby,
                lobbyId: 109775241023456789UL,
                hostSteamId: 76561198012345678UL,
                hostDisplayName: "Philipp",
                sectorId: "sector_01_lindenstrasse",
                currentPlayers: 2,
                maxPlayers: 4,
                appId: 480U);

            string token = withAppId.ToInviteToken();
            Assert.That(token, Is.EqualTo("steam://joinlobby/480/109775241023456789/76561198012345678"));

            Assert.That(CoopInviteDescriptor.TryParseInviteToken(token, out CoopInviteDescriptor parsed, out string err), Is.True, err);
            Assert.That(parsed.TransportMode, Is.EqualTo(CoopTransportMode.SteamP2pLobby));
            Assert.That(parsed.AppId, Is.EqualTo(480U));
            Assert.That(parsed.LobbyId, Is.EqualTo(109775241023456789UL));
            Assert.That(parsed.HostSteamId, Is.EqualTo(76561198012345678UL));

            // Without hostSteamId but with AppId -> steam://joinlobby/<appId>/<lobbyId>
            var lobbyOnly = new CoopInviteDescriptor(
                CoopTransportMode.SteamP2pLobby,
                lobbyId: 109775241023456789UL,
                hostSteamId: 0UL,
                appId: 480U);
            string shortToken = lobbyOnly.ToInviteToken();
            Assert.That(shortToken, Is.EqualTo("steam://joinlobby/480/109775241023456789"));
            Assert.That(CoopInviteDescriptor.TryParseInviteToken(shortToken, out CoopInviteDescriptor parsedShort), Is.True);
            Assert.That(parsedShort.AppId, Is.EqualTo(480U));
            Assert.That(parsedShort.LobbyId, Is.EqualTo(109775241023456789UL));
            Assert.That(parsedShort.HostSteamId, Is.EqualTo(0UL));

            // Preserves AppId across WithPlayerCount
            CoopInviteDescriptor updated = withAppId.WithPlayerCount(3, "sector_02_altstadt");
            Assert.That(updated.AppId, Is.EqualTo(480U));
            Assert.That(updated.CurrentPlayers, Is.EqualTo(3));
            Assert.That(updated.SectorId, Is.EqualTo("sector_02_altstadt"));
        }

        [Test]
        public void TryParseSteamConnectLobbyArgs_HandlesSplitEqualsAndCombinedFormats()
        {
            Assert.That(
                CoopInviteDescriptor.TryParseSteamConnectLobbyArgs(
                    new[] { "ZSE.exe", "-screen-fullscreen", "0", "+connect_lobby", "109775249988776655" },
                    out CoopInviteDescriptor splitDesc,
                    appId: 480U),
                Is.True);
            Assert.That(splitDesc.TransportMode, Is.EqualTo(CoopTransportMode.SteamP2pLobby));
            Assert.That(splitDesc.LobbyId, Is.EqualTo(109775249988776655UL));
            Assert.That(splitDesc.AppId, Is.EqualTo(480U));

            Assert.That(
                CoopInviteDescriptor.TryParseSteamConnectLobbyArgs(
                    new[] { "+connect_lobby=109775249988776656" },
                    out CoopInviteDescriptor equalsDesc,
                    appId: 123456U),
                Is.True);
            Assert.That(equalsDesc.LobbyId, Is.EqualTo(109775249988776656UL));
            Assert.That(equalsDesc.AppId, Is.EqualTo(123456U));

            Assert.That(
                CoopInviteDescriptor.TryParseSteamConnectLobbyArgs(
                    new[] { "+connect_lobby 109775249988776657" },
                    out CoopInviteDescriptor combinedDesc,
                    appId: 480U),
                Is.True);
            Assert.That(combinedDesc.LobbyId, Is.EqualTo(109775249988776657UL));

            // Direct token parser also accepts "+connect_lobby <id>"
            Assert.That(CoopInviteDescriptor.TryParseInviteToken("+connect_lobby 109775249988776658", out CoopInviteDescriptor tokenCli), Is.True);
            Assert.That(tokenCli.LobbyId, Is.EqualTo(109775249988776658UL));

            // Invalid / missing CLI args rejected cleanly
            Assert.That(CoopInviteDescriptor.TryParseSteamConnectLobbyArgs(new[] { "+connect_lobby" }, out _), Is.False);
            Assert.That(CoopInviteDescriptor.TryParseSteamConnectLobbyArgs(new[] { "+connect_lobby", "0" }, out _), Is.False);
            Assert.That(CoopInviteDescriptor.TryParseSteamConnectLobbyArgs(new[] { "+connect_lobby", "not-a-number" }, out _), Is.False);
            Assert.That(CoopInviteDescriptor.TryParseSteamConnectLobbyArgs(Array.Empty<string>(), out _), Is.False);
            Assert.That(CoopInviteDescriptor.TryParseSteamConnectLobbyArgs(null, out _), Is.False);
        }

        [Test]
        public void CoopSteamLobbyValidator_ValidatesHostVersionRaidAndCapacity()
        {
            var valid = new CoopSteamLobbyMetadataSnapshot(
                lobbyId: 109775240000010UL,
                ownerSteamId: 76561198000000010UL,
                hostSteamIdMetadata: 76561198000000010UL,
                hostName: "Philipp",
                sectorId: "sector_01_lindenstrasse",
                timeOfDay: RaidTimeOfDayPreset.LateAutumnDay,
                protocolVersion: CoopSteamLobbyMetadataKeys.CurrentProtocolVersion,
                inRaid: false,
                currentPlayers: 2,
                maxPlayers: 4);
            Assert.That(CoopSteamLobbyValidator.ValidateJoinMetadata(valid).Succeeded, Is.True);

            // Missing host SteamID (both owner & metadata == 0)
            var noHost = new CoopSteamLobbyMetadataSnapshot(
                109775240000010UL, 0UL, 0UL, "Ghost", "sector_01_lindenstrasse",
                RaidTimeOfDayPreset.LateAutumnDay, CoopSteamLobbyMetadataKeys.CurrentProtocolVersion, false, 1, 4);
            CoopActionResult noHostRes = CoopSteamLobbyValidator.ValidateJoinMetadata(noHost);
            Assert.That(noHostRes.Succeeded, Is.False);
            Assert.That(noHostRes.ReasonCode, Is.EqualTo("STEAM_LOBBY_INVALID_HOST"));

            // Protocol mismatch
            var badVersion = new CoopSteamLobbyMetadataSnapshot(
                109775240000010UL, 76561198000000010UL, 76561198000000010UL, "Philipp", "sector_01_lindenstrasse",
                RaidTimeOfDayPreset.LateAutumnDay, "zse-coop-v99", false, 2, 4);
            CoopActionResult badVerRes = CoopSteamLobbyValidator.ValidateJoinMetadata(badVersion);
            Assert.That(badVerRes.Succeeded, Is.False);
            Assert.That(badVerRes.ReasonCode, Is.EqualTo("PROTOCOL_VERSION_MISMATCH"));

            // Raid already in progress
            var inRaid = new CoopSteamLobbyMetadataSnapshot(
                109775240000010UL, 76561198000000010UL, 76561198000000010UL, "Philipp", "sector_01_lindenstrasse",
                RaidTimeOfDayPreset.QuarantineNight, CoopSteamLobbyMetadataKeys.CurrentProtocolVersion, true, 2, 4);
            CoopActionResult raidRes = CoopSteamLobbyValidator.ValidateJoinMetadata(inRaid);
            Assert.That(raidRes.Succeeded, Is.False);
            Assert.That(raidRes.ReasonCode, Is.EqualTo("RAID_IN_PROGRESS"));

            // Lobby full (> MaxPlayers after local join)
            var full = new CoopSteamLobbyMetadataSnapshot(
                109775240000010UL, 76561198000000010UL, 76561198000000010UL, "Philipp", "sector_01_lindenstrasse",
                RaidTimeOfDayPreset.LateAutumnDay, CoopSteamLobbyMetadataKeys.CurrentProtocolVersion, false, 5, 4);
            CoopActionResult fullRes = CoopSteamLobbyValidator.ValidateJoinMetadata(full);
            Assert.That(fullRes.Succeeded, Is.False);
            Assert.That(fullRes.ReasonCode, Is.EqualTo("LOBBY_FULL"));

            // Pre-join friend lobby check rejects 4/4 full lobby
            var fullFriend = new CoopFriendLobbyInfo(
                109775240000010UL, 76561198000000010UL, "Philipp", "sector_01_lindenstrasse",
                RaidTimeOfDayPreset.LateAutumnDay, currentPlayers: 4, maxPlayers: 4, inRaid: false);
            Assert.That(fullFriend.CanJoin, Is.False);
            Assert.That(CoopSteamLobbyValidator.ValidatePreJoinFriendLobby(fullFriend).ReasonCode, Is.EqualTo("LOBBY_FULL"));

            // Self-join rejection
            CoopActionResult selfJoinRes = CoopSteamLobbyValidator.ValidateJoinMetadata(valid, localSteamId: 76561198000000010UL);
            Assert.That(selfJoinRes.Succeeded, Is.False);
            Assert.That(selfJoinRes.ReasonCode, Is.EqualTo("SELF_JOIN_NOT_ALLOWED"));

            // Original host left lobby (Steam promoted another owner while metadata still references old host)
            var migratedOwner = new CoopSteamLobbyMetadataSnapshot(
                109775240000010UL, ownerSteamId: 76561198000000099UL, hostSteamIdMetadata: 76561198000000010UL,
                "Philipp", "sector_01_lindenstrasse", RaidTimeOfDayPreset.LateAutumnDay,
                CoopSteamLobbyMetadataKeys.CurrentProtocolVersion, false, 2, 4);
            CoopActionResult hostLeftRes = CoopSteamLobbyValidator.ValidateJoinMetadata(migratedOwner, localSteamId: 76561198000000020UL);
            Assert.That(hostLeftRes.Succeeded, Is.False);
            Assert.That(hostLeftRes.ReasonCode, Is.EqualTo("HOST_LEFT_LOBBY"));

            // Non-ZSE Spacewar-480 lobby (empty protocolVersion) must NOT be joinable
            var nonZseSpacewar = new CoopFriendLobbyInfo(
                109775240000011UL, 76561198000000055UL, "OtherGameFriend", "sector_01_lindenstrasse",
                RaidTimeOfDayPreset.LateAutumnDay, currentPlayers: 1, maxPlayers: 4, inRaid: false, protocolVersion: "");
            Assert.That(nonZseSpacewar.IsZseLobby, Is.False);
            Assert.That(nonZseSpacewar.IsProtocolCompatible, Is.False);
            Assert.That(nonZseSpacewar.CanJoin, Is.False);
            Assert.That(CoopSteamLobbyValidator.ValidatePreJoinFriendLobby(nonZseSpacewar).ReasonCode, Is.EqualTo("NON_ZSE_LOBBY"));

            // Remote friend lobby discovery: GetNumLobbyMembers returns 0 when local user is not in lobby,
            // so ResolveEffectivePlayerCount falls back to zse_player_count metadata (accurately detecting 4/4 full).
            Assert.That(CoopSteamLobbyMetadataKeys.PlayerCount, Is.EqualTo("zse_player_count"));
            Assert.That(CoopSteamLobbyValidator.ResolveEffectivePlayerCount(steamReportedMembers: 0, metadataPlayerCount: 4), Is.EqualTo(4));
            Assert.That(CoopSteamLobbyValidator.ResolveEffectivePlayerCount(steamReportedMembers: 0, metadataPlayerCount: 2), Is.EqualTo(2));
            Assert.That(CoopSteamLobbyValidator.ResolveEffectivePlayerCount(steamReportedMembers: 3, metadataPlayerCount: 2), Is.EqualTo(3));
            Assert.That(CoopSteamLobbyValidator.ResolveEffectivePlayerCount(steamReportedMembers: 0, metadataPlayerCount: 0), Is.EqualTo(1));
        }

        [Test]
        public void HubRaidSession_AbortRaidSafelyToHub_RestoresGearAndPreventsHubSoftLock()
        {
            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(itemsCfg, CrewAndSkillsConfig.Default(), WeaponCatalogConfig.Default());
            int initialFirearms = session.Profile.Stash.GetCount(itemsCfg.FirearmWeaponId);
            int initialMelee = session.Profile.Stash.GetCount(itemsCfg.MeleeWeaponId);
            int initialAmmo = session.Profile.Stash.GetCount(itemsCfg.AmmoItemId);
            int initialAntidote = session.Profile.Stash.GetCount(itemsCfg.AntidoteItemId);
            int initialXp = session.Profile.Xp;
            int initialCredits = session.Profile.Credits;
            int initialRaids = session.Profile.RaidsCompleted;

            LoadoutSelection sel = session.CreateCurrentLoadoutSelection(
                takeMelee: true,
                takeFirearm: true,
                ammoCount: 18,
                putAntidoteInSecureContainer: true);
            Assert.That(session.TryStartRaid(sel), Is.True);
            Assert.That(session.Phase, Is.EqualTo(GameLoopPhase.InRaid));
            Assert.That(session.Profile.Stash.GetCount(itemsCfg.FirearmWeaponId), Is.EqualTo(initialFirearms - 1));
            Assert.That(session.Profile.Stash.GetCount(itemsCfg.AntidoteItemId), Is.EqualTo(initialAntidote - 1));

            // Simulate mid-raid unexpected Co-op host disconnect -> safe abort back to Hub
            Assert.That(session.AbortRaidSafelyToHub(), Is.True);
            Assert.That(session.Phase, Is.EqualTo(GameLoopPhase.Hub));
            Assert.That(session.CurrentRaid, Is.Null);
            Assert.That(session.Profile.Stash.GetCount(itemsCfg.FirearmWeaponId), Is.EqualTo(initialFirearms));
            Assert.That(session.Profile.Stash.GetCount(itemsCfg.MeleeWeaponId), Is.EqualTo(initialMelee));
            Assert.That(session.Profile.Stash.GetCount(itemsCfg.AmmoItemId), Is.EqualTo(initialAmmo));
            Assert.That(session.Profile.Stash.GetCount(itemsCfg.AntidoteItemId), Is.EqualTo(initialAntidote));
            Assert.That(session.Profile.Xp, Is.EqualTo(initialXp));
            Assert.That(session.Profile.Credits, Is.EqualTo(initialCredits));
            Assert.That(session.Profile.RaidsCompleted, Is.EqualTo(initialRaids));

            // Must not be soft-locked: a new raid can start immediately
            Assert.That(session.TryStartRaid(sel), Is.True);
            Assert.That(session.Phase, Is.EqualTo(GameLoopPhase.InRaid));
        }

        [Test]
        public void CoopLobbyState_ReturnLobbyFromRaid_RefreshesInvitePlayerCountAfterDisconnect()
        {
            var lobby = new CoopLobbyState();
            var host = new CoopJoinRequest("Host", 1, 0, 0, "Pistole", false);
            var friend = new CoopJoinRequest("Freund", 1, 0, 0, "Pistole", false);
            lobby.StartHosting(0UL, host, "sector_01_lindenstrasse", RaidTimeOfDayPreset.LateAutumnDay,
                transportMode: CoopTransportMode.SteamP2pLobby, lobbyId: 109775249000111UL, hostSteamId: 76561198000000111UL, appId: 480U);
            lobby.TryAddClient(1UL, friend);
            lobby.TrySetReady(1UL, true);
            Assert.That(lobby.ActiveInvite.CurrentPlayers, Is.EqualTo(2));

            Assert.That(lobby.BeginCoopRaid(0UL, new SectorDeployCheck(true, "OK", "OK")).Succeeded, Is.True);
            lobby.HandleMemberDisconnected(1UL);
            lobby.ReturnLobbyFromRaid();

            Assert.That(lobby.MemberCount, Is.EqualTo(1));
            Assert.That(lobby.ActiveInvite.CurrentPlayers, Is.EqualTo(1));
        }

        [Test]
        public void CoopTransportSelectionPolicy_AndJoinTimeoutTracker_WorkDeterministically()
        {
            CoopRaidConfig defaultCfg = CoopRaidConfig.Default();
            Assert.That(defaultCfg.SteamAppId, Is.EqualTo(480U));
            Assert.That(defaultCfg.SteamJoinTimeoutSeconds, Is.EqualTo(20.0f).Within(0.001f));
            Assert.That(defaultCfg.PreferSteamWhenAvailable, Is.True);

            // Steam ready + interactive -> SteamP2pLobby
            Assert.That(
                CoopTransportSelectionPolicy.ResolveDefaultTransport(defaultCfg, isSteamRuntimeReady: true, isBatchMode: false),
                Is.EqualTo(CoopTransportMode.SteamP2pLobby));

            // Steam offline -> DirectIp fallback
            Assert.That(
                CoopTransportSelectionPolicy.ResolveDefaultTransport(defaultCfg, isSteamRuntimeReady: false, isBatchMode: false),
                Is.EqualTo(CoopTransportMode.DirectIp));

            // BatchMode -> always DirectIp fallback even if Steam flag true
            Assert.That(
                CoopTransportSelectionPolicy.ResolveDefaultTransport(defaultCfg, isSteamRuntimeReady: true, isBatchMode: true),
                Is.EqualTo(CoopTransportMode.DirectIp));

            // PreferSteamWhenAvailable = false -> DirectIp
            var lanOnlyData = new CoopRaidConfigData { preferSteamWhenAvailable = false, steamTransportEnabledByDefault = false };
            Assert.That(
                CoopTransportSelectionPolicy.ResolveDefaultTransport(CoopRaidConfig.FromData(lanOnlyData), isSteamRuntimeReady: true, isBatchMode: false),
                Is.EqualTo(CoopTransportMode.DirectIp));

            // Timeout tracker deterministic ticks
            var tracker = new CoopJoinTimeoutTracker();
            Assert.That(tracker.IsActive, Is.False);
            tracker.Begin(20.0f, "Steam-Lobby 123");
            Assert.That(tracker.IsActive, Is.True);
            Assert.That(tracker.Tick(10.0f), Is.False);
            Assert.That(tracker.RemainingSeconds, Is.EqualTo(10.0f).Within(0.01f));
            Assert.That(tracker.Tick(9.5f), Is.False);
            Assert.That(tracker.Tick(0.6f), Is.True);
            Assert.That(tracker.IsActive, Is.False);

            // Cancel prevents timeout
            tracker.Begin(5.0f, "Steam-Lobby 456");
            tracker.Cancel();
            Assert.That(tracker.Tick(100.0f), Is.False);
        }

#if UNITY_EDITOR
        [Test]
        public void SteamBuildPostProcessor_WritesSteamAppIdFromCoopRaidJson_AndVerifiesSteamApiDll()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "zse_steam_buildhook_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string tempJson = Path.Combine(tempDir, "coop_raid.json");
                File.WriteAllText(tempJson, "{ \"steamAppId\": 480, \"steamJoinTimeoutSeconds\": 20.0, \"preferSteamWhenAvailable\": true }");

                string outDir = Path.Combine(tempDir, "WinBuild");
                string pluginsDir = Path.Combine(outDir, "ZSE_Data", "Plugins", "x86_64");
                Directory.CreateDirectory(pluginsDir);

                // Without steam_api64.dll -> steamAppId written, dll check reports false
                bool okNoDll = SteamBuildPostProcessor.PrepareSteamBuildOutput(
                    outDir,
                    tempJson,
                    verifyWindowsSteamDll: true,
                    out uint appId1,
                    out string appIdPath1,
                    out bool dllFound1,
                    out _);
                Assert.That(okNoDll, Is.True);
                Assert.That(appId1, Is.EqualTo(480U));
                Assert.That(File.Exists(appIdPath1), Is.True);
                Assert.That(File.ReadAllText(appIdPath1).Trim(), Is.EqualTo("480"));
                Assert.That(dllFound1, Is.False);

                // With custom AppID & steam_api64.dll present -> dll check succeeds
                File.WriteAllText(tempJson, "{ \"steamAppId\": 2987650 }");
                File.WriteAllBytes(Path.Combine(pluginsDir, "steam_api64.dll"), new byte[] { 0x4D, 0x5A });

                bool okWithDll = SteamBuildPostProcessor.PrepareSteamBuildOutput(
                    outDir,
                    tempJson,
                    verifyWindowsSteamDll: true,
                    out uint appId2,
                    out string appIdPath2,
                    out bool dllFound2,
                    out _);
                Assert.That(okWithDll, Is.True);
                Assert.That(appId2, Is.EqualTo(2987650U));
                Assert.That(File.ReadAllText(appIdPath2).Trim(), Is.EqualTo("2987650"));
                Assert.That(dllFound2, Is.True);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        }
#endif
    }
}
