using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// Pure deterministic Core.Simulation Co-op full parity audit tests (compiled both by
    /// Tests.Headless/ZSE.Core.Simulation.Tests.csproj without UnityEngine and by Unity EditMode).
    /// </summary>
    [TestFixture]
    public sealed class CoopFullParityAuditEditModeTests
    {
        private static ActiveRaidLoadout CreateDualLoadout(
            string slot1WeaponId,
            WeaponAttachmentFlags slot1Attachments,
            string slot2WeaponId,
            WeaponAttachmentFlags slot2Attachments,
            ItemsAndLoadoutsConfig itemsCfg = null)
        {
            ItemsAndLoadoutsConfig cfg = itemsCfg ?? ItemsAndLoadoutsConfig.Default();
            return ActiveRaidLoadout.CreateWithDualSlots(
                slot1WeaponId,
                slot1Attachments,
                slot2WeaponId,
                slot2Attachments,
                cfg.SecureContainerCapacity,
                cfg);
        }

        [Test]
        public void DualFirearm_Sks762AndSmg9mm_SwitchFireModeTimedReload_AndShotgunSwitchAbort()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var coop = new CoopRaidParticipantSystem(
                CoopRaidConfig.Default(),
                SurvivalConfig.Default(),
                InfectionConfig.Default(),
                iCfg);

            // 1. Register dual-firearm participant: Slot 1 = 7.62 SKS (Optic), Slot 2 = 9mm SMG (ExtendedMag)
            ActiveRaidLoadout dualLoadout = CreateDualLoadout(
                "gun_dmr_sks", WeaponAttachmentFlags.Optic,
                "gun_smg_9mm", WeaponAttachmentFlags.ExtendedMagazine,
                iCfg);
            Assert.That(dualLoadout.TryAddInitialBackpackItem("ammo_762", 40), Is.True);
            Assert.That(dualLoadout.TryAddInitialBackpackItem("ammo_9mm", 60), Is.True);

            CoopRaidParticipantState p = coop.RegisterOrUpdateParticipantDualSlots(
                clientId: 10,
                displayName: "Sniper",
                loadout: dualLoadout,
                activeSlotIndex: 0,
                baseMaxHealth: 100f,
                weaponCatalog: wCat,
                isInitialRegistration: true);

            Assert.That(p, Is.Not.Null);
            Assert.That(p.Slot1WeaponId, Is.EqualTo("gun_dmr_sks"));
            Assert.That(p.Slot2WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(p.Slot1Attachments, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(p.Slot2Attachments, Is.EqualTo(WeaponAttachmentFlags.ExtendedMagazine));
            Assert.That(p.Slot1AmmoItemId, Is.EqualTo("ammo_762"));
            Assert.That(p.Slot2AmmoItemId, Is.EqualTo("ammo_9mm"));
            Assert.That(p.Slot1FireMode, Is.EqualTo(WeaponFireMode.Semi));
            Assert.That(p.Slot2FireMode, Is.EqualTo(WeaponFireMode.FullAuto));

            int sksCap = wCat.BuildWeaponStatsSnapshot("gun_dmr_sks", WeaponAttachmentFlags.Optic).MagazineCapacity;
            int smgCap = wCat.BuildWeaponStatsSnapshot("gun_smg_9mm", WeaponAttachmentFlags.ExtendedMagazine).MagazineCapacity;
            Assert.That(p.Slot1AmmoInMag, Is.EqualTo(sksCap));
            Assert.That(p.Slot2AmmoInMag, Is.EqualTo(smgCap));
            Assert.That(p.GetSlotAmmoReserve(0, wCat), Is.EqualTo(40 - sksCap));
            Assert.That(p.GetSlotAmmoReserve(1, wCat), Is.EqualTo(60 - smgCap));

            // 2. Slot switch [1] <-> [2] <-> [3] (Unarmed)
            Assert.That(coop.SwitchParticipantSlot(10, 1, wCat), Is.True);
            Assert.That(p.ActiveSlotIndex, Is.EqualTo((byte)1));
            Assert.That(p.GetActiveSlotWeaponId(), Is.EqualTo("gun_smg_9mm"));
            Assert.That(coop.TryCycleFireMode(10, wCat, out WeaponFireMode smgCycledMode), Is.True);
            Assert.That(p.Slot2FireMode, Is.EqualTo(smgCycledMode));
            Assert.That(p.Slot1FireMode, Is.EqualTo(WeaponFireMode.Semi));

            Assert.That(coop.SwitchParticipantSlot(10, 2, wCat), Is.True);
            Assert.That(p.ActiveSlotIndex, Is.EqualTo((byte)2));
            Assert.That(p.IsActiveSlotFirearm(wCat), Is.False);

            // 3. Timed magazine reload on Slot 1 does NOT finish instantly and does NOT touch Slot 2
            Assert.That(coop.SwitchParticipantSlot(10, 0, wCat), Is.True);
            p.Slot1AmmoInMag = Math.Max(0, sksCap - 4);
            p.Slot2AmmoInMag = Math.Max(0, smgCap - 3);
            p.SyncLegacySlotViews(wCat);

            Assert.That(coop.TryStartParticipantReload(10, wCat), Is.True);
            Assert.That(p.IsReloading, Is.True);
            Assert.That(coop.TickParticipantReloads(0.15, wCat), Is.EqualTo(0));
            Assert.That(p.IsReloading, Is.True);
            Assert.That(p.Slot1AmmoInMag, Is.EqualTo(sksCap - 4));

            var reloadEvents = new List<CoopParticipantReloadStageEvent>();
            Assert.That(coop.TickParticipantReloads(5.0, wCat, reloadEvents), Is.EqualTo(1));
            Assert.That(p.IsReloading, Is.False);
            Assert.That(p.Slot1AmmoInMag, Is.EqualTo(sksCap));
            Assert.That(p.Slot2AmmoInMag, Is.EqualTo(smgCap - 3));
            Assert.That(reloadEvents.Count, Is.GreaterThanOrEqualTo(1));

            // 4. 12G Shotgun shell-by-shell reload aborts cleanly on [1] <-> [2] switch preserving shells
            ActiveRaidLoadout sgLoadout = CreateDualLoadout(
                "gun_shotgun_12g", WeaponAttachmentFlags.None,
                "gun_smg_9mm", WeaponAttachmentFlags.None,
                iCfg);
            Assert.That(sgLoadout.TryAddInitialBackpackItem("ammo_12g", 16), Is.True);
            Assert.That(sgLoadout.TryAddInitialBackpackItem("ammo_9mm", 30), Is.True);

            CoopRaidParticipantState psg = coop.RegisterOrUpdateParticipantDualSlots(
                clientId: 11,
                displayName: "Breacher",
                loadout: sgLoadout,
                activeSlotIndex: 0,
                baseMaxHealth: 100f,
                weaponCatalog: wCat,
                isInitialRegistration: true);

            int sgCap = wCat.BuildWeaponStatsSnapshot("gun_shotgun_12g", WeaponAttachmentFlags.None).MagazineCapacity;
            psg.Slot1AmmoInMag = Math.Max(0, sgCap - 3);
            psg.SyncLegacySlotViews(wCat);

            Assert.That(coop.TryStartParticipantReload(11, wCat), Is.True);
            Assert.That(psg.IsReloading, Is.True);
            int shellsBeforeSwitch = psg.Slot1AmmoInMag;
            Assert.That(coop.SwitchParticipantSlot(11, 1, wCat), Is.True);
            Assert.That(psg.IsReloading, Is.False);
            Assert.That(psg.Slot1AmmoInMag, Is.GreaterThanOrEqualTo(shellsBeforeSwitch));
            Assert.That(psg.ActiveSlotIndex, Is.EqualTo((byte)1));
            Assert.That(psg.GetActiveSlotWeaponId(), Is.EqualTo("gun_smg_9mm"));
        }

        [Test]
        public void MaxHpBonus_PreservedAcrossProgressionDualSlotRegistrationAndResync()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var coop = new CoopRaidParticipantSystem(
                CoopRaidConfig.Default(),
                SurvivalConfig.Default(),
                InfectionConfig.Default(),
                iCfg);

            ActiveRaidLoadout loadout = CreateDualLoadout(
                "gun_dmr_sks", WeaponAttachmentFlags.None,
                "gun_smg_9mm", WeaponAttachmentFlags.None,
                iCfg);
            CoopRaidParticipantState p = coop.RegisterOrUpdateParticipantDualSlots(
                20, "Tank", loadout, 0, baseMaxHealth: 100f, weaponCatalog: wCat, isInitialRegistration: true);

            PlayerProgressionModifiers mods = BuildProgressionModifiers(
                iCfg,
                "skill_melee_basics", 3,
                "skill_strength_carry", 4,
                "skill_physique_vitality", 4);
            Assert.That(mods.MaxHpBonus, Is.GreaterThan(0));
            int expectedMaxHp = 100 + mods.MaxHpBonus;

            p.ApplyProgressionModifiers(mods);
            Assert.That(p.MaxHealth, Is.EqualTo(expectedMaxHp).Within(0.01f));
            Assert.That(p.Health, Is.EqualTo(expectedMaxHp).Within(0.01f));

            // Re-registering / resyncing with baseMaxHealth=100 MUST preserve MaxHpBonus
            coop.RegisterOrUpdateParticipantDualSlots(
                20, "Tank", loadout, 1, baseMaxHealth: 100f, weaponCatalog: wCat, isInitialRegistration: false);
            Assert.That(p.BaseMaxHealth, Is.EqualTo(100f).Within(0.01f));
            Assert.That(p.MaxHealth, Is.EqualTo(expectedMaxHp).Within(0.01f));
            Assert.That(p.Health, Is.EqualTo(expectedMaxHp).Within(0.01f));

            coop.ApplyParticipantLoadoutAndAmmo(
                20, "Tank", loadout, p.Slot2AmmoInMag, 0, equippedWeaponIndex: 1, maxHealthOverride: 100f, weaponCatalog: wCat);
            Assert.That(p.MaxHealth, Is.EqualTo(expectedMaxHp).Within(0.01f));
            Assert.That(p.Health, Is.EqualTo(expectedMaxHp).Within(0.01f));
        }

        [Test]
        public void TryApplyClientModChangeAuthoritative_ConsumesReturnsRejectsUnownedAndCancelsReload()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var coop = new CoopRaidParticipantSystem(
                CoopRaidConfig.Default(),
                SurvivalConfig.Default(),
                InfectionConfig.Default(),
                iCfg);

            ActiveRaidLoadout loadout = CreateDualLoadout(
                "gun_smg_9mm", WeaponAttachmentFlags.ExtendedMagazine,
                "gun_dmr_sks", WeaponAttachmentFlags.None,
                iCfg);
            Assert.That(loadout.TryAddInitialBackpackItem("ammo_9mm", 60), Is.True);
            Assert.That(loadout.TryAddInitialBackpackItem("ammo_762", 30), Is.True);
            Assert.That(loadout.TryAddInitialBackpackItem("mod_suppressor", 1), Is.True);

            CoopRaidParticipantState p = coop.RegisterOrUpdateParticipantDualSlots(
                30, "Modder", loadout, 0, 100f, wCat, isInitialRegistration: true);

            // Reject unowned mod (mod_red_dot not in backpack/secure)
            Assert.That(coop.TryApplyClientModChangeAuthoritative(
                30, RaidModWeaponTarget.EquippedSlot1, string.Empty, "mod_red_dot",
                attach: true, modInSecure: false, wCat, iCfg, out RaidWeaponModdingActionResult unownedRes), Is.False);
            Assert.That(unownedRes.Succeeded, Is.False);
            Assert.That((p.Slot1Attachments & WeaponAttachmentFlags.Optic) == 0, Is.True);

            // Start reload on Slot 1, then attach owned mod_suppressor -> consumes mod, cancels reload, keeps Slot 2 untouched
            int smgExtCap = wCat.BuildWeaponStatsSnapshot("gun_smg_9mm", WeaponAttachmentFlags.ExtendedMagazine).MagazineCapacity;
            p.Slot1AmmoInMag = Math.Max(0, smgExtCap - 5);
            p.SyncLegacySlotViews(wCat);
            Assert.That(coop.TryStartParticipantReload(30, wCat), Is.True);
            Assert.That(p.IsReloading, Is.True);

            Assert.That(coop.TryApplyClientModChangeAuthoritative(
                30, RaidModWeaponTarget.EquippedSlot1, string.Empty, "mod_suppressor",
                attach: true, modInSecure: false, wCat, iCfg, out RaidWeaponModdingActionResult attachRes), Is.True);
            Assert.That(attachRes.Succeeded, Is.True);
            Assert.That(p.IsReloading, Is.False);
            Assert.That((p.Slot1Attachments & WeaponAttachmentFlags.Suppressor) != 0, Is.True);
            Assert.That(p.Loadout.BackpackGrid.GetCount("mod_suppressor"), Is.EqualTo(0));
            Assert.That(p.Slot2WeaponId, Is.EqualTo("gun_dmr_sks"));
            Assert.That(p.Slot2Attachments, Is.EqualTo(WeaponAttachmentFlags.None));

            // Detach ExtendedMagazine at full mag -> returns mod + overflows extra rounds to backpack authoritatively
            p.Slot1AmmoInMag = smgExtCap;
            int smgBaseCap = wCat.BuildWeaponStatsSnapshot("gun_smg_9mm", WeaponAttachmentFlags.Suppressor).MagazineCapacity;
            Assert.That(coop.TryApplyClientModChangeAuthoritative(
                30, RaidModWeaponTarget.EquippedSlot1, string.Empty, "mod_extended_mag",
                attach: false, modInSecure: false, wCat, iCfg, out RaidWeaponModdingActionResult detachRes), Is.True);
            Assert.That(detachRes.Succeeded, Is.True);
            Assert.That(p.Slot1AmmoInMag, Is.EqualTo(smgBaseCap));
            Assert.That(p.Loadout.BackpackGrid.GetCount("mod_extended_mag"), Is.EqualTo(1));
            Assert.That(p.Loadout.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(60));
        }

        [Test]
        public void TryStartTimedConsumableItem_FromSecureAndBackpack_TickAndCancel()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var coop = new CoopRaidParticipantSystem(
                CoopRaidConfig.Default(),
                SurvivalConfig.Default(),
                InfectionConfig.Default(),
                iCfg);

            ActiveRaidLoadout loadout = CreateDualLoadout(
                "gun_pistol_9mm", WeaponAttachmentFlags.None,
                "melee_crowbar", WeaponAttachmentFlags.None,
                iCfg);
            Assert.That(loadout.TryAddInitialBackpackItem("med_bandage", 1), Is.True);
            Assert.That(loadout.TryAddInitialSecureItem("med_bandage", 1), Is.True);

            CoopRaidParticipantState p = coop.RegisterOrUpdateParticipantDualSlots(
                40, "Medic", loadout, 0, 100f, WeaponCatalogConfig.Default(), isInitialRegistration: true);
            string secureInstId = loadout.SecureGrid.Placements[0].InstanceId;

            coop.ApplyDamage(40, 35f, causesBleed: true, bleedRoll01: 0.0);

            // Start fromSecure=true and cancel before completion -> neither container loses item, bleeding remains
            Assert.That(coop.TryStartTimedConsumableItem(40, "med_bandage", out _, fromSecure: true, instanceId: secureInstId), Is.True);
            Assert.That(p.IsUsingItem, Is.True);
            Assert.That(p.UsingItemFromSecure, Is.True);
            Assert.That(coop.CancelActiveItemUse(40), Is.True);
            Assert.That(p.IsUsingItem, Is.False);
            Assert.That(p.Survival.IsBleeding, Is.True);
            Assert.That(loadout.SecureGrid.GetCount("med_bandage"), Is.EqualTo(1));
            Assert.That(loadout.BackpackGrid.GetCount("med_bandage"), Is.EqualTo(1));

            // Complete fromSecure=true -> consumes ONLY Secure bandage
            Assert.That(coop.TryStartTimedConsumableItem(40, "med_bandage", out _, fromSecure: true, instanceId: secureInstId), Is.True);
            Assert.That(coop.TickParticipantItemUses(10.0), Is.EqualTo(1));
            Assert.That(loadout.SecureGrid.GetCount("med_bandage"), Is.EqualTo(0));
            Assert.That(loadout.BackpackGrid.GetCount("med_bandage"), Is.EqualTo(1));
            Assert.That(p.Survival.IsBleeding, Is.False);

            // Complete fromSecure=false -> consumes Backpack bandage
            coop.ApplyDamage(40, 20f, causesBleed: true, bleedRoll01: 0.0);
            Assert.That(coop.TryStartTimedConsumableItem(40, "med_bandage", out _, fromSecure: false, instanceId: null), Is.True);
            Assert.That(coop.TickParticipantItemUses(10.0), Is.EqualTo(1));
            Assert.That(loadout.BackpackGrid.GetCount("med_bandage"), Is.EqualTo(0));
            Assert.That(p.Survival.IsBleeding, Is.False);
        }

        [Test]
        public void TickSquadRaidTimerOnly_AndRemoveOrDisconnectParticipant()
        {
            var exCfg = ExtractionConfig.Default().WithRaidDuration(50.0);
            var exState = new RaidExtractionState(exCfg);
            var noise = new NoiseEventBus();

            Assert.That(exState.Tick(4.0, ExtractionZoneType.QuietEdge, SimVector3.Zero, noise, 4.0), Is.EqualTo(RaidTimerUpdateResult.Running));
            Assert.That(exState.Tick(4.5, ExtractionZoneType.QuietEdge, SimVector3.Zero, noise, 8.5), Is.EqualTo(RaidTimerUpdateResult.Running));
            Assert.That(exState.Tick(4.0, ExtractionZoneType.QuietEdge, SimVector3.Zero, noise, 12.5), Is.EqualTo(RaidTimerUpdateResult.Extracted));
            Assert.That(exState.HasCompletedExtraction, Is.True);

            double frozenElapsed = exState.RaidElapsedSeconds;
            Assert.That(exState.Tick(10.0, null, SimVector3.Zero, noise, 22.5), Is.EqualTo(RaidTimerUpdateResult.Extracted));
            Assert.That(exState.RaidElapsedSeconds, Is.EqualTo(frozenElapsed).Within(0.01));

            Assert.That(exState.TickSquadRaidTimerOnly(15.0), Is.EqualTo(RaidTimerUpdateResult.Running));
            Assert.That(exState.RaidElapsedSeconds, Is.EqualTo(frozenElapsed + 15.0).Within(0.01));
            Assert.That(exState.TickSquadRaidTimerOnly(35.0), Is.EqualTo(RaidTimerUpdateResult.ExpiredMia));
            Assert.That(exState.IsRaidExpiredMia, Is.True);

            var coop = new CoopRaidParticipantSystem();
            coop.RegisterParticipant(1, "Host");
            CoopRaidParticipantState guest = coop.RegisterParticipant(2, "Guest");
            guest.ConfigureExtraction(exCfg);
            guest.ExtractionState.Tick(2.0, ExtractionZoneType.QuietEdge, SimVector3.Zero, noise, 2.0);
            Assert.That(guest.IsExtracting, Is.True);

            Assert.That(coop.RemoveOrDisconnectParticipant(2), Is.True);
            Assert.That(guest.IsDisconnected, Is.True);
            Assert.That(guest.IsExtracting, Is.False);
        }

        [Test]
        public void Atmosphere_ComputeEnemySightRangeMultiplier_PerParticipant()
        {
            float dayOff = AtmosphereAndFlashlightState.ComputeEnemySightRangeMultiplier(false, false, 0.65f);
            float nightOff = AtmosphereAndFlashlightState.ComputeEnemySightRangeMultiplier(true, false, 0.75f);
            float nightOn = AtmosphereAndFlashlightState.ComputeEnemySightRangeMultiplier(true, true, 0.75f);
            float nightStealthOff = AtmosphereAndFlashlightState.ComputeEnemySightRangeMultiplier(true, false, 0.50f);

            Assert.That(dayOff, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(nightOn, Is.GreaterThan(nightOff));
            Assert.That(nightStealthOff, Is.LessThan(nightOff));

            var atm = new AtmosphereAndFlashlightState(AtmosphereConfig.Default());
            PlayerProgressionModifiers nightMods = BuildProgressionModifiers(
                ItemsAndLoadoutsConfig.Default(),
                "skill_silent_step", 2,
                "skill_stamina_economy", 2,
                "skill_shadow_walker", 2,
                "skill_infection_resistance", 2,
                "skill_blood_clotting", 2,
                "skill_night_adaptation", 2,
                "skill_capstone_zone_ghost", 1);
            atm.ApplyProgressionModifiers(nightMods);
            atm.SetFlashlight(true);
            atm.Tick(10.0);
            float batteryBefore = atm.BatteryPercent;

            atm.ResetForRaid(RaidTimeOfDayPreset.QuarantineNight, preserveProgressionAndBattery: true);
            Assert.That(atm.IsNight, Is.True);
            Assert.That(atm.BatteryPercent, Is.EqualTo(batteryBefore).Within(0.001f));
            Assert.That(atm.ProgressionModifiers.NightEnemySightMultiplier, Is.EqualTo(nightMods.NightEnemySightMultiplier).Within(0.001f));
        }

        [Test]
        public void StepRemoteFootstepNoise_WalkSprintCrouch_AndStealthScaling()
        {
            CombatAndNoiseConfig combatCfg = CombatAndNoiseConfig.Default();
            var coop = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), SurvivalConfig.Default());
            CoopRaidParticipantState p = coop.RegisterParticipant(50, "Scout", initialPosition: SimVector3.Zero);

            PlayerProgressionModifiers stealthMods = BuildProgressionModifiers(
                ItemsAndLoadoutsConfig.Default(),
                "skill_silent_step", 2,
                "skill_stamina_economy", 2,
                "skill_shadow_walker", 2);
            p.ApplyProgressionModifiers(stealthMods);

            Assert.That(coop.StepRemoteFootstepNoise(50, 0.70f, 3.0f, false, false, true, out NoiseSourceType walkType, out float walkRadius, combatCfg), Is.True);
            Assert.That(walkType, Is.EqualTo(NoiseSourceType.FootstepWalk));
            Assert.That(walkRadius, Is.EqualTo(combatCfg.WalkNoiseRadiusMeters * stealthMods.MovementNoiseRadiusMultiplier).Within(0.01f));

            Assert.That(coop.StepRemoteFootstepNoise(50, 0.70f, 5.5f, false, true, true, out NoiseSourceType sprintType, out float sprintRadius, combatCfg), Is.True);
            Assert.That(sprintType, Is.EqualTo(NoiseSourceType.FootstepSprint));
            Assert.That(sprintRadius, Is.EqualTo(combatCfg.SprintNoiseRadiusMeters * stealthMods.MovementNoiseRadiusMultiplier).Within(0.01f));

            Assert.That(coop.StepRemoteFootstepNoise(50, 0.70f, 1.8f, true, false, true, out NoiseSourceType crouchType, out float crouchRadius, combatCfg), Is.True);
            Assert.That(crouchType, Is.EqualTo(NoiseSourceType.FootstepWalk));
            Assert.That(crouchRadius, Is.EqualTo(combatCfg.WalkNoiseRadiusMeters * stealthMods.MovementNoiseRadiusMultiplier * stealthMods.CrouchNoiseRadiusMultiplier).Within(0.01f));
        }

        [Test]
        public void TickReviveHoldServerAuthoritative_BlocksSpam_AndCancelStaleRevives()
        {
            var coop = new CoopRaidParticipantSystem();
            coop.RegisterParticipant(1, "Rescuer", initialPosition: SimVector3.Zero);
            CoopRaidParticipantState downed = coop.RegisterParticipant(2, "Downed", initialPosition: new SimVector3(1f, 0f, 0f));

            coop.ApplyDamage(2, 100f);
            Assert.That(downed.LifeState, Is.EqualTo(PlayerLifeState.Downed));

            CoopReviveStepResult start = coop.TickReviveHoldServerAuthoritative(1, 2, serverNowSeconds: 5.0f);
            Assert.That(start.Status, Is.EqualTo(CoopReviveStepStatus.InProgress));
            Assert.That(start.Progress01, Is.EqualTo(0f).Within(0.001f));

            // Same-frame spam RPC cannot advance revive progress
            CoopReviveStepResult spam = coop.TickReviveHoldServerAuthoritative(1, 2, serverNowSeconds: 5.0f);
            Assert.That(spam.Progress01, Is.EqualTo(0f).Within(0.001f));

            // Real server clock delta advances revive
            CoopReviveStepResult step = coop.TickReviveHoldServerAuthoritative(1, 2, serverNowSeconds: 5.5f);
            Assert.That(step.Progress01, Is.GreaterThan(0.05f));

            // Stale heartbeat timeout cancels active revive
            int cancelled = coop.CancelStaleRevives(serverNowSeconds: 6.5f);
            Assert.That(cancelled, Is.EqualTo(1));
            Assert.That(downed.HasActiveReviver, Is.False);
            Assert.That(downed.ReviveProgress01, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void PlayerCombatState_ReviveFromDownedAtZeroHp_AndDualSlotSnapshotIsolation()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());

            ActiveRaidLoadout loadout = CreateDualLoadout(
                "gun_dmr_sks", WeaponAttachmentFlags.None,
                "gun_smg_9mm", WeaponAttachmentFlags.ExtendedMagazine,
                iCfg);
            Assert.That(loadout.TryAddInitialBackpackItem("ammo_762", 40), Is.True);
            Assert.That(loadout.TryAddInitialBackpackItem("ammo_9mm", 60), Is.True);
            combat.ResetFromRaidLoadout(loadout, null, wCat);

            combat.ApplyDamage(100);
            Assert.That(combat.IsDead, Is.True);
            combat.Heal(35);
            Assert.That(combat.CurrentHp, Is.EqualTo(0));

            combat.ReviveFromDowned(35);
            Assert.That(combat.IsDead, Is.False);
            Assert.That(combat.CurrentHp, Is.EqualTo(35));

            bool changed = combat.ApplyReplicatedParticipantSnapshot(
                currentHp: 60,
                maxHp: 100,
                legStamina: 75f,
                armStamina: 85f,
                activeSlotIndex: 1,
                slot1AmmoInMag: 6,
                slot2AmmoInMag: 22,
                slot1FireMode: WeaponFireMode.Semi,
                slot2FireMode: WeaponFireMode.Burst,
                activeAmmoReserve: 18,
                isReloading: true,
                reloadProgress01: 0.4f,
                shotgunReloadPhase: ShotgunReloadPhase.None);

            Assert.That(changed, Is.True);
            Assert.That(combat.ActiveSlotIndex, Is.EqualTo(1));
            Assert.That(combat.ActiveFirearmWeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(22));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(18));
            Assert.That(combat.ActiveFireMode, Is.EqualTo(WeaponFireMode.Burst));
            Assert.That(combat.GetAmmoInMagazineForSlot(0), Is.EqualTo(6));
            Assert.That(combat.IsReloading, Is.True);
            Assert.That(combat.ReloadProgress01, Is.EqualTo(0.4f).Within(0.01f));
        }

        private static PlayerProgressionModifiers BuildProgressionModifiers(ItemsAndLoadoutsConfig itemsCfg, params object[] skillAndRanks)
        {
            CrewAndSkillsConfig csCfg = CrewAndSkillsConfig.Default();
            var profile = new PlayerProfileState(itemsCfg);
            profile.AddXp(csCfg.LevelCurve.GetTotalXpForLevel(50));
            for (int i = 0; i + 1 < skillAndRanks.Length; i += 2)
            {
                string skillId = (string)skillAndRanks[i];
                int ranks = (int)skillAndRanks[i + 1];
                for (int r = 0; r < ranks; r++)
                {
                    SkillActionResult res = SkillTreeSystem.TryAllocateSkill(profile, skillId, csCfg);
                    Assert.That(res.Succeeded, Is.True, $"Failed allocating '{skillId}' rank {r + 1}: {res.MessageDe}");
                }
            }

            return SkillTreeSystem.ComputeModifiers(profile, csCfg);
        }
    }
}

#if UNITY_5_3_OR_NEWER
namespace ZSE.Tests.EditMode
{
    using System.Reflection;
    using Unity.Netcode;
    using UnityEngine;
    using ZSE.Game.Runtime;

    [TestFixture]
    public sealed class CoopFullParityAuditNetcodeReflectionEditModeTests
    {
        [Test]
        public void CoopLobbyNetworkState_AllNetworkVariables_UseServerWritePermission()
        {
            AssertAllNetworkVariablesServerOwned<CoopLobbyNetworkState>(minExpectedCount: 5);
        }

        [Test]
        public void RaidAuthorityNetworkState_AllNetworkVariables_UseServerWritePermission()
        {
            AssertAllNetworkVariablesServerOwned<RaidAuthorityNetworkState>(minExpectedCount: 20);
        }

        [Test]
        public void CoopPlayerPoseNetData_Equals_DetectsEveryNewFieldMutation()
        {
            var baseline = new CoopPlayerPoseNetData
            {
                Occupied = true,
                ClientId = 2UL,
                DisplayName = "Bravo",
                Position = new Vector3(1f, 0f, 2f),
                YawDegrees = 359.9f,
                Hp = 100,
                MaxHp = 100,
                WeaponIndex = 1,
                Slot1WeaponId = "gun_dmr_sks",
                Slot2WeaponId = "gun_smg_9mm",
                Slot1AttachmentFlags = (ushort)WeaponAttachmentFlags.Optic,
                Slot2AttachmentFlags = (ushort)WeaponAttachmentFlags.Suppressor,
                ActiveSlotIndex = 0,
                IsFlashlightOn = false,
                IsExtracting = false
            };

            CoopPlayerPoseNetData wrapped = baseline;
            wrapped.YawDegrees = 0.05f;
            Assert.That(baseline.Equals(wrapped), Is.True, "Yaw wrap-around within 0.25 deg must remain equal.");

            CoopPlayerPoseNetData mutated;

            mutated = baseline;
            mutated.Slot1WeaponId = "gun_carbine_556";
            Assert.That(baseline.Equals(mutated), Is.False, "Slot1WeaponId");

            mutated = baseline;
            mutated.Slot2WeaponId = "gun_pistol_9mm";
            Assert.That(baseline.Equals(mutated), Is.False, "Slot2WeaponId");

            mutated = baseline;
            mutated.Slot1AttachmentFlags = (ushort)WeaponAttachmentFlags.Suppressor;
            Assert.That(baseline.Equals(mutated), Is.False, "Slot1AttachmentFlags");

            mutated = baseline;
            mutated.Slot2AttachmentFlags = (ushort)WeaponAttachmentFlags.ExtendedMagazine;
            Assert.That(baseline.Equals(mutated), Is.False, "Slot2AttachmentFlags");

            mutated = baseline;
            mutated.ActiveSlotIndex = 2;
            Assert.That(baseline.Equals(mutated), Is.False, "ActiveSlotIndex");

            mutated = baseline;
            mutated.IsFlashlightOn = true;
            Assert.That(baseline.Equals(mutated), Is.False, "IsFlashlightOn");

            mutated = baseline;
            mutated.IsExtracting = true;
            Assert.That(baseline.Equals(mutated), Is.False, "IsExtracting");
        }

        [Test]
        public void CoopParticipantSnapshotNetData_Equals_DetectsEveryNewFieldMutation()
        {
            var baseline = new CoopParticipantSnapshotNetData
            {
                Occupied = true,
                ClientId = 2UL,
                Health = 85f,
                MaxHealth = 100f,
                ActiveSlotIndex = 0,
                Slot1AmmoInMag = 10,
                Slot2AmmoInMag = 24,
                Slot1FireMode = 0,
                Slot2FireMode = 2,
                IsReloading = false,
                ReloadProgress01 = 0f,
                ShotgunReloadPhase = 0,
                IsUsingItem = false,
                ItemUseProgress01 = 0f,
                ItemUseRemainingSeconds = 0f,
                UsingItemId = string.Empty
            };

            Assert.That(baseline.Equals(baseline), Is.True);

            CoopParticipantSnapshotNetData mutated;

            mutated = baseline;
            mutated.ActiveSlotIndex = 1;
            Assert.That(baseline.Equals(mutated), Is.False, "ActiveSlotIndex");

            mutated = baseline;
            mutated.Slot1AmmoInMag = 9;
            Assert.That(baseline.Equals(mutated), Is.False, "Slot1AmmoInMag");

            mutated = baseline;
            mutated.Slot2AmmoInMag = 23;
            Assert.That(baseline.Equals(mutated), Is.False, "Slot2AmmoInMag");

            mutated = baseline;
            mutated.Slot1FireMode = 1;
            Assert.That(baseline.Equals(mutated), Is.False, "Slot1FireMode");

            mutated = baseline;
            mutated.Slot2FireMode = 0;
            Assert.That(baseline.Equals(mutated), Is.False, "Slot2FireMode");

            mutated = baseline;
            mutated.IsReloading = true;
            Assert.That(baseline.Equals(mutated), Is.False, "IsReloading");

            mutated = baseline;
            mutated.ReloadProgress01 = 0.5f;
            Assert.That(baseline.Equals(mutated), Is.False, "ReloadProgress01");

            mutated = baseline;
            mutated.ShotgunReloadPhase = 1;
            Assert.That(baseline.Equals(mutated), Is.False, "ShotgunReloadPhase");

            mutated = baseline;
            mutated.IsUsingItem = true;
            Assert.That(baseline.Equals(mutated), Is.False, "IsUsingItem");

            mutated = baseline;
            mutated.ItemUseProgress01 = 0.4f;
            Assert.That(baseline.Equals(mutated), Is.False, "ItemUseProgress01");

            mutated = baseline;
            mutated.ItemUseRemainingSeconds = 1.5f;
            Assert.That(baseline.Equals(mutated), Is.False, "ItemUseRemainingSeconds");

            mutated = baseline;
            mutated.UsingItemId = "med_bandage";
            Assert.That(baseline.Equals(mutated), Is.False, "UsingItemId");
        }

        [Test]
        public void CoopWorldDropNetEntry_Equals_DetectsIsRaiderLootBagMutation()
        {
            var baseline = new CoopWorldDropNetEntry
            {
                DropId = 7,
                ItemId = "ammo_9mm",
                Quantity = 24,
                Position = new Vector3(3f, 0f, 4f),
                YawDegrees = 45f,
                AttachmentFlags = 0,
                IsRaiderLootBag = false
            };

            Assert.That(baseline.Equals(baseline), Is.True);

            CoopWorldDropNetEntry mutated = baseline;
            mutated.IsRaiderLootBag = true;
            Assert.That(baseline.Equals(mutated), Is.False, "IsRaiderLootBag");
        }

        private static void AssertAllNetworkVariablesServerOwned<TBehaviour>(int minExpectedCount)
            where TBehaviour : NetworkBehaviour
        {
            var go = new GameObject($"Audit_{typeof(TBehaviour).Name}");
            try
            {
                TBehaviour behaviour = go.AddComponent<TBehaviour>();
                FieldInfo[] fields = typeof(TBehaviour).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                int checkedCount = 0;

                for (int i = 0; i < fields.Length; i++)
                {
                    FieldInfo fi = fields[i];
                    if (!fi.FieldType.IsGenericType || fi.FieldType.GetGenericTypeDefinition() != typeof(NetworkVariable<>))
                    {
                        continue;
                    }

                    object netVar = fi.GetValue(behaviour);
                    Assert.That(netVar, Is.Not.Null, $"{typeof(TBehaviour).Name}.{fi.Name} must be initialized.");

                    PropertyInfo writePermProp = fi.FieldType.BaseType?.GetProperty(
                        "WritePerm",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                        ?? fi.FieldType.GetProperty(
                            "WritePerm",
                            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    Assert.That(writePermProp, Is.Not.Null, $"Could not find WritePerm property on {fi.FieldType.Name}.");

                    var writePerm = (NetworkVariableWritePermission)writePermProp.GetValue(netVar);
                    Assert.That(
                        writePerm,
                        Is.EqualTo(NetworkVariableWritePermission.Server),
                        $"{typeof(TBehaviour).Name}.{fi.Name} must use Server write permission (One-Writer-Per-Value).");
                    checkedCount++;
                }

                Assert.That(checkedCount, Is.GreaterThanOrEqualTo(minExpectedCount),
                    $"Expected at least {minExpectedCount} NetworkVariable<> fields on {typeof(TBehaviour).Name}.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
#endif
