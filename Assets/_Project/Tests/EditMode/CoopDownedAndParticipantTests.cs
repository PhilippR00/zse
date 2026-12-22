using System;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class CoopDownedAndParticipantTests
    {
        [Test]
        public void SoloSession_ZeroHpCausesImmediateHardcoreDeath_NotDowned()
        {
            var sys = new CoopRaidParticipantSystem(CoopRaidConfig.Default());
            CoopRaidParticipantState solo = sys.RegisterParticipant(0UL, "Solo", maxHealth: 100f);
            Assert.That(solo, Is.Not.Null);
            Assert.That(sys.IsSoloSession, Is.True);

            CoopDamageResult dmg = sys.ApplyDamage(0UL, 100f);
            Assert.That(dmg.Applied, Is.True);
            Assert.That(dmg.LifeStateAfter, Is.EqualTo(PlayerLifeState.Dead));
            Assert.That(dmg.TransitionedToDowned, Is.False);
            Assert.That(dmg.TransitionedToDead, Is.True);
            Assert.That(solo.Health, Is.EqualTo(0f));
            Assert.That(solo.Outcome, Is.EqualTo(CoopPlayerRaidOutcome.Died));
            Assert.That(sys.AreAllSquadMembersFinished(), Is.True);
        }

        [Test]
        public void CoopSession_ZeroHpTransitionsToDowned_ZombiesIgnoreDowned_AndReviveRestores30Hp()
        {
            var sys = new CoopRaidParticipantSystem(CoopRaidConfig.Default());
            CoopRaidParticipantState host = sys.RegisterParticipant(0UL, "Host", initialPosition: new SimVector3(0f, 0f, 0f));
            CoopRaidParticipantState ally = sys.RegisterParticipant(101UL, "Ally", initialPosition: new SimVector3(1.5f, 0f, 0f));
            Assert.That(sys.IsSoloSession, Is.False);

            // Ally drops to 0 HP -> Downed with 30s bleedout
            CoopDamageResult downRes = sys.ApplyDamage(101UL, 120f);
            Assert.That(downRes.Applied, Is.True);
            Assert.That(downRes.TransitionedToDowned, Is.True);
            Assert.That(downRes.TriggeredSquadWipe, Is.False);
            Assert.That(ally.LifeState, Is.EqualTo(PlayerLifeState.Downed));
            Assert.That(ally.BleedoutRemainingSeconds, Is.EqualTo(30.0f).Within(0.01f));
            Assert.That(ally.CanMoveAndAct, Is.False);

            // Movement locked while Downed; zombies ignore Downed player
            Assert.That(sys.UpdateValidatedPosition(101UL, 5f, 0f, 5f), Is.False);
            Assert.That(sys.IsValidEnemyTarget(101UL), Is.False);
            Assert.That(sys.IsValidEnemyTarget(0UL), Is.True);

            // Too far (> 2.5m) fails to start revive
            CoopReviveStepResult tooFar = sys.TryStartOrHoldRevive(0UL, 101UL, 1.0, distanceMeters: 3.1f);
            Assert.That(tooFar.Succeeded, Is.False);
            Assert.That(tooFar.ReasonCode, Is.EqualTo("OUT_OF_RANGE"));

            // Hold [E] within range for 2.25s -> ~50% progress
            CoopReviveStepResult half = sys.TryStartOrHoldRevive(0UL, 101UL, 2.25);
            Assert.That(half.Status, Is.EqualTo(CoopReviveStepStatus.InProgress));
            Assert.That(half.Progress01, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(ally.ActiveReviverClientId, Is.EqualTo(0UL));

            // Hold remaining 2.25s -> Alive with 30 HP!
            CoopReviveStepResult done = sys.TryStartOrHoldRevive(0UL, 101UL, 2.25);
            Assert.That(done.Status, Is.EqualTo(CoopReviveStepStatus.Completed));
            Assert.That(done.Progress01, Is.EqualTo(1f).Within(0.001f));
            Assert.That(ally.LifeState, Is.EqualTo(PlayerLifeState.Alive));
            Assert.That(ally.Health, Is.EqualTo(30f).Within(0.01f));
            Assert.That(ally.BleedoutRemainingSeconds, Is.EqualTo(0f));
            Assert.That(ally.ActiveReviverClientId, Is.EqualTo(CoopRaidParticipantState.NoReviverClientId));
            Assert.That(sys.IsValidEnemyTarget(101UL), Is.True);
        }

        [Test]
        public void Revive_CancelsOnDistanceExceed_RescuerDamage_AndManualCancel()
        {
            var sys = new CoopRaidParticipantSystem(CoopRaidConfig.Default());
            sys.RegisterParticipant(0UL, "Host", initialPosition: new SimVector3(0f, 0f, 0f));
            CoopRaidParticipantState ally = sys.RegisterParticipant(101UL, "Ally", initialPosition: new SimVector3(1.0f, 0f, 0f));

            sys.ApplyDamage(101UL, 100f);
            Assert.That(sys.TryStartOrHoldRevive(0UL, 101UL, 2.0, 1.5f).Status, Is.EqualTo(CoopReviveStepStatus.InProgress));
            Assert.That(ally.ReviveProgress01, Is.GreaterThan(0.4f));

            // 1) Moving past ReviveCancelDistanceMeters (3.0m) cancels revive
            CoopReviveStepResult farCancel = sys.TryStartOrHoldRevive(0UL, 101UL, 0.2, 3.2f);
            Assert.That(farCancel.Status, Is.EqualTo(CoopReviveStepStatus.CancelledDistance));
            Assert.That(ally.ReviveProgress01, Is.EqualTo(0f));
            Assert.That(ally.ActiveReviverClientId, Is.EqualTo(CoopRaidParticipantState.NoReviverClientId));

            // 2) Rescuer taking damage interrupts active revive
            Assert.That(sys.TryStartOrHoldRevive(0UL, 101UL, 2.0, 1.5f).Status, Is.EqualTo(CoopReviveStepStatus.InProgress));
            CoopDamageResult rescuerHit = sys.ApplyDamage(0UL, 15f);
            Assert.That(rescuerHit.InterruptedActiveRevive, Is.True);
            Assert.That(ally.ReviveProgress01, Is.EqualTo(0f));
            Assert.That(ally.ActiveReviverClientId, Is.EqualTo(CoopRaidParticipantState.NoReviverClientId));

            // 3) Manual cancel resets progress
            Assert.That(sys.TryStartOrHoldRevive(0UL, 101UL, 1.5, 1.5f).Status, Is.EqualTo(CoopReviveStepStatus.InProgress));
            Assert.That(sys.CancelReviveForRescuer(0UL), Is.True);
            Assert.That(ally.ReviveProgress01, Is.EqualTo(0f));
        }

        [Test]
        public void BleedoutExpiry_AndSimultaneousDownedSquadWipe_TransitionToDeadAndFinishSquad()
        {
            var lobby = new CoopLobbyState();
            lobby.StartHosting(0UL, new CoopJoinRequest("Host", 2, 500, 1, "9mm", false), "sector_01_lindenstrasse", RaidTimeOfDayPreset.LateAutumnDay);
            lobby.TryAddClient(101UL, new CoopJoinRequest("AllyA", 2, 500, 1, "SMG", false));
            lobby.TryAddClient(102UL, new CoopJoinRequest("AllyB", 2, 500, 1, "Shotgun", false));
            lobby.TrySetReady(101UL, true);
            lobby.TrySetReady(102UL, true);
            Assert.That(lobby.BeginCoopRaid(0UL, new SectorDeployCheck(true, "OK", "OK")).Succeeded, Is.True);

            var sys = new CoopRaidParticipantSystem(CoopRaidConfig.Default());
            CoopRaidParticipantState host = sys.RegisterParticipant(0UL, "Host");
            CoopRaidParticipantState allyA = sys.RegisterParticipant(101UL, "AllyA");
            CoopRaidParticipantState allyB = sys.RegisterParticipant(102UL, "AllyB");

            // AllyA goes Downed and bleeds out over 30s -> Dead
            sys.ApplyDamage(101UL, 100f);
            CoopRaidTickResult midTick = sys.Tick(15.0);
            Assert.That(allyA.LifeState, Is.EqualTo(PlayerLifeState.Downed));
            Assert.That(allyA.BleedoutRemainingSeconds, Is.EqualTo(15.0f).Within(0.05f));
            Assert.That(midTick.AllMembersFinished, Is.False);

            CoopRaidTickResult expireTick = sys.Tick(15.5);
            Assert.That(expireTick.NewlyExpiredToDeadCount, Is.EqualTo(1));
            Assert.That(allyA.LifeState, Is.EqualTo(PlayerLifeState.Dead));
            Assert.That(allyA.Outcome, Is.EqualTo(CoopPlayerRaidOutcome.Died));
            Assert.That(sys.IsSquadWiped, Is.False);

            // Host extracts cleanly while AllyB is still Alive
            Assert.That(sys.MarkExtracted(0UL, isInfected: false), Is.True);
            Assert.That(host.LifeState, Is.EqualTo(PlayerLifeState.Extracted));
            Assert.That(sys.AreAllSquadMembersFinished(), Is.False);

            // Now AllyB (last non-extracted Alive participant) goes Downed -> immediate Squad Wipe on remaining Downed!
            CoopDamageResult lastDown = sys.ApplyDamage(102UL, 100f);
            Assert.That(lastDown.TriggeredSquadWipe, Is.True);
            Assert.That(allyB.LifeState, Is.EqualTo(PlayerLifeState.Dead));
            Assert.That(sys.IsSquadWiped, Is.True);
            Assert.That(sys.AreAllSquadMembersFinished(), Is.True);

            sys.SyncOutcomesToLobby(lobby);
            Assert.That(lobby.AreAllSquadMembersFinished(), Is.True);
            Assert.That(sys.BuildParticipantHardcoreEvaluation(0UL).KeepsCarriedGear, Is.True);
            Assert.That(sys.BuildParticipantHardcoreEvaluation(102UL).KeepsCarriedGear, Is.False);
        }

        [Test]
        public void InviteTokensAndLobbyTransportContracts_RoundTripSteamAndDirectIpFormats()
        {
            var steamWithHost = new CoopInviteDescriptor(
                CoopTransportMode.SteamP2pLobby,
                lobbyId: 109775241023456789UL,
                hostSteamId: 76561198000000042UL,
                hostDisplayName: "Philipp",
                sectorId: "sector_02_altstadt",
                currentPlayers: 2,
                maxPlayers: 4);

            string steamToken = steamWithHost.ToInviteToken();
            Assert.That(steamToken, Is.EqualTo("steam://joinlobby/0/109775241023456789/76561198000000042"));
            Assert.That(CoopInviteDescriptor.TryParseInviteToken(steamToken, out CoopInviteDescriptor parsedSteam), Is.True);
            Assert.That(parsedSteam.TransportMode, Is.EqualTo(CoopTransportMode.SteamP2pLobby));
            Assert.That(parsedSteam.LobbyId, Is.EqualTo(109775241023456789UL));
            Assert.That(parsedSteam.HostSteamId, Is.EqualTo(76561198000000042UL));

            Assert.That(CoopInviteDescriptor.TryParseInviteToken("zse-steam://9876543210", out CoopInviteDescriptor zseSteam), Is.True);
            Assert.That(zseSteam.TransportMode, Is.EqualTo(CoopTransportMode.SteamP2pLobby));
            Assert.That(zseSteam.LobbyId, Is.EqualTo(9876543210UL));

            Assert.That(CoopInviteDescriptor.TryParseInviteToken("zse-lan://192.168.1.50:7780", out CoopInviteDescriptor zseLan), Is.True);
            Assert.That(zseLan.TransportMode, Is.EqualTo(CoopTransportMode.DirectIp));
            Assert.That(zseLan.DirectIpAddress, Is.EqualTo("192.168.1.50"));
            Assert.That(zseLan.Port, Is.EqualTo(7780));

            Assert.That(CoopInviteDescriptor.TryParseInviteToken("127.0.0.1:7777", out CoopInviteDescriptor plainIp), Is.True);
            Assert.That(plainIp.TransportMode, Is.EqualTo(CoopTransportMode.DirectIp));
            Assert.That(plainIp.DirectIpAddress, Is.EqualTo("127.0.0.1"));
            Assert.That(plainIp.Port, Is.EqualTo(7777));

            // Invalid tokens rejected cleanly
            Assert.That(CoopInviteDescriptor.TryParseInviteToken("127.0.0.1:7979", out _), Is.False);
            Assert.That(CoopInviteDescriptor.TryParseInviteToken("steam://joinlobby/480/0", out _), Is.False);
            Assert.That(CoopInviteDescriptor.TryParseInviteToken("", out _), Is.False);

            // CoopLobbyState tracks transport & active invite count
            var lobby = new CoopLobbyState();
            lobby.StartHosting(
                0UL,
                new CoopJoinRequest("Host", 2, 100, 1, "SMG", false),
                "sector_01_lindenstrasse",
                RaidTimeOfDayPreset.LateAutumnDay,
                transportMode: CoopTransportMode.SteamP2pLobby,
                lobbyId: 555111222UL,
                hostSteamId: 76561198000000001UL);
            Assert.That(lobby.TransportMode, Is.EqualTo(CoopTransportMode.SteamP2pLobby));
            Assert.That(lobby.ActiveInvite.LobbyId, Is.EqualTo(555111222UL));
            Assert.That(lobby.ActiveInvite.CurrentPlayers, Is.EqualTo(1));

            lobby.TryAddClient(2UL, new CoopJoinRequest("Ally", 1, 0, 0, "Pistol", false));
            Assert.That(lobby.ActiveInvite.CurrentPlayers, Is.EqualTo(2));
        }

        [Test]
        public void PerClientWeaponAmmoAndFourSlotCapacity_WorkDeterministically()
        {
            var sys = new CoopRaidParticipantSystem(CoopRaidConfig.Default());
            for (ulong i = 0; i < 4; i++)
            {
                Assert.That(sys.RegisterParticipant(i, $"Player_{i}"), Is.Not.Null);
            }

            // 5th participant rejected at MaxPlayers == 4
            Assert.That(sys.RegisterParticipant(99UL, "Extra"), Is.Null);
            Assert.That(sys.ParticipantCount, Is.EqualTo(4));

            Assert.That(sys.UpdateWeaponState(
                2UL,
                equippedWeaponIndex: 1,
                meleeWeaponId: "melee_fire_axe",
                firearmWeaponId: "gun_carbine_556",
                attachments: WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic), Is.True);
            Assert.That(sys.UpdateAmmoAndSurvival(2UL, ammoInMag: 19, ammoReserve: 41, legStamina: 72f, armStamina: 88f), Is.True);

            CoopRaidParticipantState p2 = sys.GetParticipant(2UL);
            Assert.That(p2.EquippedWeaponIndex, Is.EqualTo(1));
            Assert.That(p2.ActiveFirearmWeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(p2.ActiveAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));
            Assert.That(p2.AmmoInMag, Is.EqualTo(19));
            Assert.That(p2.AmmoReserve, Is.EqualTo(41));
        }

        [Test]
        public void Bug052_LobbyPreRegistrationZeroAmmo_RegisterOrUpdateOverwritesLoadoutAndAmmo()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var sys = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), SurvivalConfig.Default(), InfectionConfig.Default(), iCfg);

            // Simulate InitializeCoopParticipantSystemForRaid pre-registering a lobby member with 0/0 ammo
            CoopRaidParticipantState preReg = sys.RegisterParticipant(2UL, "Jonas", initialPosition: new SimVector3(10f, 1f, 10f));
            Assert.That(preReg.AmmoInMag, Is.EqualTo(0));
            Assert.That(preReg.AmmoReserve, Is.EqualTo(0));

            // Now Client sends Join RPC with real pistol loadout + 30 rounds of 9mm + starting bandage
            var realLoadout = new ActiveRaidLoadout("melee_crowbar", "gun_pistol_9mm", iCfg.SecureContainerCapacity, iCfg, ammoItemId: "ammo_9mm");
            realLoadout.SyncAmmoCount("ammo_9mm", 30);
            realLoadout.TryAddInitialBackpackItem(iCfg.BandageItemId, 2);

            CoopRaidParticipantState updated = sys.RegisterOrUpdateParticipant(
                2UL,
                "Jonas",
                realLoadout,
                maxHealth: 100f,
                maxLegStamina: 100f,
                maxArmStamina: 100f,
                ammoInMag: 12,
                ammoReserve: 18,
                initialPosition: new SimVector3(12f, 1f, 10f),
                equippedWeaponIndex: 1);

            Assert.That(updated, Is.SameAs(preReg));
            Assert.That(updated.AmmoInMag, Is.EqualTo(12));
            Assert.That(updated.AmmoReserve, Is.EqualTo(18));
            Assert.That(updated.EquippedWeaponIndex, Is.EqualTo(1));
            Assert.That(updated.ActiveFirearmWeaponId, Is.EqualTo("gun_pistol_9mm"));
            Assert.That(updated.Loadout.GetTotalCount(iCfg.BandageItemId), Is.EqualTo(2));
        }

        [Test]
        public void Bug053_ClientConsumables_ValidateBeforeConsume_AndSupportBandageMedkitAntidoteFoodWater()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var sys = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), SurvivalConfig.Default(), InfectionConfig.Default(), iCfg);
            sys.RegisterParticipant(0UL, "Host");

            var loadout = new ActiveRaidLoadout("melee_crowbar", "gun_pistol_9mm", iCfg.SecureContainerCapacity, iCfg);
            loadout.TryAddInitialBackpackItem(iCfg.BandageItemId, 1);
            loadout.TryAddInitialBackpackItem(iCfg.MedkitItemId, 1);
            loadout.TryAddInitialBackpackItem(iCfg.FoodItemId, 1);
            loadout.TryAddInitialBackpackItem(iCfg.WaterItemId, 1);
            loadout.TryAddInitialSecureItem(iCfg.AntidoteItemId, 1);

            CoopRaidParticipantState client = sys.RegisterOrUpdateParticipant(2UL, "Jonas", loadout, maxHealth: 100f, ammoInMag: 12, ammoReserve: 18);

            // 1. Reject Bandage when healthy and not bleeding — must NOT consume item!
            Assert.That(sys.TryUseConsumableItem(2UL, iCfg.BandageItemId, out string rejectBandage), Is.False);
            Assert.That(rejectBandage, Is.Not.Empty);
            Assert.That(client.Loadout.GetTotalCount(iCfg.BandageItemId), Is.EqualTo(1));

            // 2. Reject Antidote when not infected — must NOT consume item!
            Assert.That(sys.TryUseConsumableItem(2UL, iCfg.AntidoteItemId, out _), Is.False);
            Assert.That(client.Loadout.GetTotalCount(iCfg.AntidoteItemId), Is.EqualTo(1));

            // 3. Inflict damage + bleed + infection + lower hunger/thirst
            sys.ApplyDamage(2UL, 55f, causesBleed: true, causesInfection: true, bleedRoll01: 0.0, infectionRoll01: 0.0);
            client.Survival.SetVitalsForTesting(hunger: 50f, thirst: 45f, bleedStacks: 1);
            Assert.That(client.Survival.IsBleeding, Is.True);
            Assert.That(client.Infection.IsInfected, Is.True);
            Assert.That(client.Health, Is.EqualTo(45f).Within(0.01f));

            // 4. Bandage stops bleed + heals + consumes 1
            Assert.That(sys.TryUseConsumableItem(2UL, iCfg.BandageItemId, out string fbBandage), Is.True);
            Assert.That(fbBandage, Does.Contain("Blutung"));
            Assert.That(client.Survival.IsBleeding, Is.False);
            Assert.That(client.Health, Is.GreaterThan(45f));
            Assert.That(client.Loadout.GetTotalCount(iCfg.BandageItemId), Is.EqualTo(0));

            // 5. Medkit heals further + consumes 1
            float hpBeforeMed = client.Health;
            Assert.That(sys.TryUseConsumableItem(2UL, iCfg.MedkitItemId, out _), Is.True);
            Assert.That(client.Health, Is.GreaterThan(hpBeforeMed));
            Assert.That(client.Loadout.GetTotalCount(iCfg.MedkitItemId), Is.EqualTo(0));

            // 6. Food & Water restore Hunger & Thirst + consume 1 each
            Assert.That(sys.TryUseConsumableItem(2UL, iCfg.FoodItemId, out _), Is.True);
            Assert.That(client.Survival.Hunger, Is.GreaterThan(50f));
            Assert.That(client.Loadout.GetTotalCount(iCfg.FoodItemId), Is.EqualTo(0));

            Assert.That(sys.TryUseConsumableItem(2UL, iCfg.WaterItemId, out _), Is.True);
            Assert.That(client.Survival.Thirst, Is.GreaterThan(45f));
            Assert.That(client.Loadout.GetTotalCount(iCfg.WaterItemId), Is.EqualTo(0));

            // 7. Antidote cures infection + consumes 1
            Assert.That(sys.TryUseConsumableItem(2UL, iCfg.AntidoteItemId, out _), Is.True);
            Assert.That(client.Infection.IsInfected, Is.False);
            Assert.That(client.Loadout.GetTotalCount(iCfg.AntidoteItemId), Is.EqualTo(0));
        }

        [Test]
        public void Issue37_FriendlyFire_IsEnabledByDefault_AndJsonCanToggleIt()
        {
            CoopRaidConfig def = CoopRaidConfig.Default();
            Assert.That(def.FriendlyFireEnabled, Is.True, "Realistic Co-op: friendly fire must be ON by default.");
            Assert.That(def.FriendlyFireDamageMultiplier, Is.EqualTo(1.0f).Within(0.001f));

            Assert.That(CoopRaidConfig.TryFromJson("{\"friendlyFireEnabled\": false, \"friendlyFireDamageMultiplier\": 0.5}", out CoopRaidConfig off, out string err), Is.True, err);
            Assert.That(off.FriendlyFireEnabled, Is.False);
            Assert.That(off.FriendlyFireDamageMultiplier, Is.EqualTo(0.5f).Within(0.001f));
        }

        [Test]
        public void Issue37_FriendlyFireRay_HitsTeammateInLine_NeverTheShooter_AndRespectsWorldOcclusion()
        {
            var sys = new CoopRaidParticipantSystem();
            sys.RegisterParticipant(0UL, "Host", initialPosition: new SimVector3(0f, 0f, 0f));
            sys.RegisterParticipant(1UL, "John", initialPosition: new SimVector3(0f, 0f, 10f));
            sys.RegisterParticipant(2UL, "Kikki", initialPosition: new SimVector3(0f, 0f, 20f));

            var muzzle = new SimVector3(0f, 1.5f, 0.2f);
            var forward = new SimVector3(0f, 0f, 1f);

            // Host shoots forward: closest teammate (John at 10 m) is hit, not Kikki behind him, never the Host itself.
            Assert.That(sys.TryFindFriendlyFireRayTarget(0UL, muzzle, forward, 60f, out ulong target, out float dist), Is.True);
            Assert.That(target, Is.EqualTo(1UL));
            Assert.That(dist, Is.EqualTo(10f - 0.2f - CoopFriendlyFireRules.PlayerHitboxRadius).Within(0.01f));

            // A wall at 5 m (world hit distance) protects John.
            Assert.That(sys.TryFindFriendlyFireRayTarget(0UL, muzzle, forward, 5f, out _, out _), Is.False);

            // Shooting backwards / sideways misses everyone.
            Assert.That(sys.TryFindFriendlyFireRayTarget(0UL, muzzle, new SimVector3(0f, 0f, -1f), 60f, out _, out _), Is.False);
            Assert.That(sys.TryFindFriendlyFireRayTarget(0UL, muzzle, new SimVector3(1f, 0f, 0f), 60f, out _, out _), Is.False);

            // Shooting over the head (aimed high) misses.
            Assert.That(sys.TryFindFriendlyFireRayTarget(0UL, muzzle, new SimVector3(0f, 0.2f, 1f), 60f, out _, out _), Is.False);

            // John (Client) shoots back at the Host -> Host is a valid friendly-fire target, John is not his own target.
            var johnMuzzle = new SimVector3(0f, 1.5f, 9.8f);
            Assert.That(sys.TryFindFriendlyFireRayTarget(1UL, johnMuzzle, new SimVector3(0f, 0f, -1f), 60f, out ulong t2, out _), Is.True);
            Assert.That(t2, Is.EqualTo(0UL));
        }

        [Test]
        public void Issue37_FriendlyFireDamage_HostAuthoritative_BleedDownedAndNoSelfDamage()
        {
            var sys = new CoopRaidParticipantSystem();
            CoopRaidParticipantState host = sys.RegisterParticipant(0UL, "Host");
            CoopRaidParticipantState john = sys.RegisterParticipant(1UL, "John");

            // Self-damage is always rejected.
            Assert.That(sys.ApplyFriendlyFireDamage(1UL, 1UL, 50f).Applied, Is.False);
            Assert.That(john.Health, Is.EqualTo(100f).Within(0.01f));

            // Firearm hit: real damage + bleed roll (never infection).
            CoopDamageResult hit = sys.ApplyFriendlyFireDamage(0UL, 1UL, 45f, causesBleed: true, bleedRoll01: 0.0);
            Assert.That(hit.Applied, Is.True);
            Assert.That(john.Health, Is.EqualTo(55f).Within(0.01f));
            Assert.That(john.Survival.IsBleeding, Is.True);
            Assert.That(john.Infection.IsInfected, Is.False);

            // Second hit drops John into Downed (not instantly dead in Co-op).
            CoopDamageResult downed = sys.ApplyFriendlyFireDamage(0UL, 1UL, 60f);
            Assert.That(downed.TransitionedToDowned, Is.True);
            Assert.That(john.LifeState, Is.EqualTo(PlayerLifeState.Downed));

            // A Downed attacker cannot shoot teammates; Downed targets take no further friendly fire.
            Assert.That(sys.ApplyFriendlyFireDamage(1UL, 0UL, 30f).Applied, Is.False);
            Assert.That(host.Health, Is.EqualTo(100f).Within(0.01f));
            Assert.That(sys.TryFindFriendlyFireRayTarget(0UL, new SimVector3(0f, 1.5f, -5f), new SimVector3(0f, 0f, 1f), 60f, out _, out _), Is.False);

            // Disabled via config -> no friendly fire at all.
            var offSys = new CoopRaidParticipantSystem(CoopRaidConfig.FromData(new CoopRaidConfigData { friendlyFireEnabled = false }));
            offSys.RegisterParticipant(0UL, "Host");
            CoopRaidParticipantState offJohn = offSys.RegisterParticipant(1UL, "John");
            Assert.That(offSys.ApplyFriendlyFireDamage(0UL, 1UL, 45f).Applied, Is.False);
            Assert.That(offJohn.Health, Is.EqualTo(100f).Within(0.01f));
        }

        [Test]
        public void Issue37_FriendlyFireMelee_HitsTeammateInFrontArc_Only()
        {
            var sys = new CoopRaidParticipantSystem();
            sys.RegisterParticipant(0UL, "Host", initialPosition: new SimVector3(0f, 0f, 0f));
            sys.RegisterParticipant(1UL, "John", initialPosition: new SimVector3(0f, 0f, 1.5f));

            Assert.That(sys.TryFindFriendlyFireMeleeTarget(0UL, SimVector3.Zero, new SimVector3(0f, 0f, 1f), 2.0f, out ulong t, out float d), Is.True);
            Assert.That(t, Is.EqualTo(1UL));
            Assert.That(d, Is.EqualTo(1.5f).Within(0.01f));

            // Facing away -> no hit; out of range -> no hit.
            Assert.That(sys.TryFindFriendlyFireMeleeTarget(0UL, SimVector3.Zero, new SimVector3(0f, 0f, -1f), 2.0f, out _, out _), Is.False);
            Assert.That(sys.TryFindFriendlyFireMeleeTarget(0UL, SimVector3.Zero, new SimVector3(0f, 0f, 1f), 1.0f, out _, out _), Is.False);
        }

        [Test]
        public void RemoteParticipantJumpAndLand_MatchSoloRule_PreventAirSprintDrain_AndRespectModifiers()
        {
            CombatAndNoiseConfig combatCfg = CombatAndNoiseConfig.Default();
            CrewAndSkillsConfig csCfg = CrewAndSkillsConfig.Default();
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();

            var profile = new PlayerProfileState(itemsCfg);
            profile.AddXp(csCfg.LevelCurve.GetTotalXpForLevel(40));
            for (int r = 0; r < 4; r++)
            {
                Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_silent_step", csCfg).Succeeded, Is.True);
                Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_stamina_economy", csCfg).Succeeded, Is.True);
            }
            for (int r = 0; r < 2; r++)
            {
                Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_metabolism", csCfg).Succeeded, Is.True);
            }
            for (int r = 0; r < 4; r++)
            {
                Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_second_wind", csCfg).Succeeded, Is.True);
            }
            PlayerProgressionModifiers mods = SkillTreeSystem.ComputeModifiers(profile, csCfg);

            var sys = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), SurvivalConfig.Default(), InfectionConfig.Default(), itemsCfg);
            CoopRaidParticipantState host = sys.RegisterParticipant(0UL, "Host");
            CoopRaidParticipantState remote = sys.RegisterParticipant(2UL, "Client");
            remote.ApplyProgressionModifiers(mods);

            // Add heavy carry weight so CarryWeightStaminaMultiplier > 1
            remote.Loadout.TryAddInitialBackpackItem("loot_scrap_metal", 20);
            remote.Survival.TickRemoteParticipant(0.0, remote.Loadout, remote.Infection, itemsCfg);
            float weightMul = remote.Survival.CurrentSprintStaminaMultiplier;
            Assert.That(weightMul, Is.GreaterThan(1.0f));

            var solo = new PlayerCombatState(combatCfg);
            solo.ApplyProgressionModifiers(mods);
            solo.ApplySurvivalModifiers(100, 100f, 100f, weightMul);

            var soloBus = new NoiseEventBus();
            var coopBus = new NoiseEventBus();
            float remoteArmBefore = remote.ArmStamina;

            // Jump consumes identical leg stamina, leaves arm stamina untouched, enforces regen delay & emits FootstepJump
            Assert.That(solo.TryJump(new SimVector3(2f, 0f, 3f), soloBus), Is.True);
            Assert.That(sys.TryConsumeParticipantJump(2UL, combatCfg, new SimVector3(2f, 0f, 3f), coopBus, timestampSeconds: 1.5, tick: 42), Is.True);

            Assert.That(remote.LegStamina, Is.EqualTo(solo.CurrentMoveStamina).Within(0.0001f));
            Assert.That(remote.ArmStamina, Is.EqualTo(remoteArmBefore).Within(0.0001f));
            Assert.That(remote.JumpCooldownRemaining, Is.EqualTo(solo.JumpCooldownRemaining).Within(0.0001f));
            Assert.That(remote.LegStaminaRegenDelayRemaining,
                Is.EqualTo(combatCfg.MoveStaminaRegenDelaySeconds * mods.LegStaminaRegenDelayMultiplier).Within(0.0001f));
            Assert.That(remote.IsSprinting, Is.False);

            Assert.That(soloBus.TryGetLatest(out NoiseEvent soloJump), Is.True);
            Assert.That(coopBus.TryGetLatest(out NoiseEvent coopJump), Is.True);
            Assert.That(coopJump.SourceType, Is.EqualTo(NoiseSourceType.FootstepJump));
            Assert.That(coopJump.RadiusMeters, Is.EqualTo(soloJump.RadiusMeters).Within(0.0001f));
            Assert.That(coopJump.Intensity, Is.EqualTo(soloJump.Intensity).Within(0.0001f));
            Assert.That(coopJump.TimestampSeconds, Is.EqualTo(1.5).Within(0.0001));
            Assert.That(coopJump.Tick, Is.EqualTo(42));

            // Cooldown blocks immediate second jump
            Assert.That(sys.TryConsumeParticipantJump(2UL, combatCfg, SimVector3.Zero, coopBus), Is.False);

            // Airborne locomotion intent prevents sprint drain while JumpCooldownRemaining decays
            float staminaAfterJump = remote.LegStamina;
            Assert.That(sys.ReportLocomotionIntent(2UL, sprintRequested: true, isGrounded: false), Is.True);
            Assert.That(remote.ReportedIsGrounded, Is.False);
            Assert.That(sys.TickRemoteLegStamina(host.ClientId, 0.25, combatCfg), Is.EqualTo(0));
            Assert.That(remote.JumpCooldownRemaining, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(remote.LegStamina, Is.EqualTo(staminaAfterJump).Within(0.001f));

            // After remaining regen delay expires, stamina regenerates even while airborne
            Assert.That(sys.TickRemoteLegStamina(host.ClientId, 0.34, combatCfg), Is.EqualTo(0));
            Assert.That(remote.LegStamina, Is.GreaterThan(staminaAfterJump));

            // Landing emits FootstepLand scaled by impactSpeedMps and MovementNoiseRadiusMultiplier
            float normalImpact = (float)Math.Sqrt(2.0 * 18.0 * 1.15);
            Assert.That(solo.NotifyLanded(new SimVector3(5f, 0f, 6f), normalImpact, soloBus), Is.True);
            Assert.That(sys.NotifyParticipantLanded(2UL, combatCfg, new SimVector3(5f, 0f, 6f), normalImpact, coopBus, timestampSeconds: 2.1, tick: 77), Is.True);
            Assert.That(soloBus.TryGetLatest(out NoiseEvent soloLand), Is.True);
            Assert.That(coopBus.TryGetLatest(out NoiseEvent coopLand), Is.True);
            Assert.That(coopLand.SourceType, Is.EqualTo(NoiseSourceType.FootstepLand));
            Assert.That(coopLand.RadiusMeters, Is.EqualTo(soloLand.RadiusMeters).Within(0.0001f));
            Assert.That(coopLand.Intensity, Is.EqualTo(soloLand.Intensity).Within(0.0001f));
            Assert.That(coopLand.TimestampSeconds, Is.EqualTo(2.1).Within(0.0001));
            Assert.That(coopLand.Tick, Is.EqualTo(77));

            // Harder fall increases landing radius & intensity
            Assert.That(sys.NotifyParticipantLanded(2UL, combatCfg, new SimVector3(5f, 0f, 6f), 11.0f, coopBus), Is.True);
            Assert.That(coopBus.TryGetLatest(out NoiseEvent hardLand), Is.True);
            Assert.That(hardLand.RadiusMeters, Is.GreaterThan(coopLand.RadiusMeters));
            Assert.That(hardLand.Intensity, Is.GreaterThan(coopLand.Intensity));

            // Tiny impact ignored
            int countBeforeTiny = coopBus.EventCount;
            Assert.That(sys.NotifyParticipantLanded(2UL, combatCfg, SimVector3.Zero, 0.5f, coopBus), Is.False);
            Assert.That(coopBus.EventCount, Is.EqualTo(countBeforeTiny));

            // Dead participant is blocked from jumping and landing noise; MarkDead resets cooldown & grounded
            Assert.That(sys.TryConsumeParticipantJump(2UL, combatCfg, SimVector3.Zero, null), Is.True);
            Assert.That(remote.JumpCooldownRemaining, Is.GreaterThan(0f));
            Assert.That(sys.MarkDead(2UL), Is.True);
            Assert.That(remote.JumpCooldownRemaining, Is.EqualTo(0f));
            Assert.That(remote.ReportedIsGrounded, Is.True);
            Assert.That(sys.TryConsumeParticipantJump(2UL, combatCfg, SimVector3.Zero, coopBus), Is.False);
            Assert.That(sys.NotifyParticipantLanded(2UL, combatCfg, SimVector3.Zero, normalImpact, coopBus), Is.False);
        }
    }
}
