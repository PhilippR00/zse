using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Core.Simulation.Tests
{
    [TestFixture]
    public sealed class CoopFullParityAuditTests
    {
        private static ActiveRaidLoadout CreateDualLoadout(
            string slot1WeaponId,
            WeaponAttachmentFlags slot1Att,
            string slot2WeaponId,
            WeaponAttachmentFlags slot2Att,
            ItemsAndLoadoutsConfig itemsCfg = null)
        {
            ItemsAndLoadoutsConfig cfg = itemsCfg ?? ItemsAndLoadoutsConfig.Default();
            return ActiveRaidLoadout.CreateWithDualSlots(
                slot1WeaponId,
                slot1Att,
                slot2WeaponId,
                slot2Att,
                cfg.SecureContainerCapacity,
                cfg);
        }

        [Test]
        public void DualSlots_TwoDistinctFirearms_SwitchReloadFireModeAndModdingStayIsolated()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var coop = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), SurvivalConfig.Default(), InfectionConfig.Default(), iCfg);

            ActiveRaidLoadout loadout = CreateDualLoadout(
                "gun_smg_9mm", WeaponAttachmentFlags.ExtendedMagazine,
                "gun_carbine_556", WeaponAttachmentFlags.Suppressor,
                iCfg);
            Assert.That(loadout.TryAddInitialBackpackItem("ammo_9mm", 60), Is.True);
            Assert.That(loadout.TryAddInitialBackpackItem("ammo_556", 50), Is.True);
            Assert.That(loadout.TryAddInitialBackpackItem("mod_red_dot", 1), Is.True);

            CoopRaidParticipantState p = coop.RegisterOrUpdateParticipantDualSlots(
                clientId: 2,
                displayName: "Bravo",
                loadout: loadout,
                activeSlotIndex: 0,
                baseMaxHealth: 100f,
                weaponCatalog: wCat,
                isInitialRegistration: true);

            Assert.That(p, Is.Not.Null);
            Assert.That(p.HasCompletedInitialRegistration, Is.True);
            Assert.That(p.ActiveSlotIndex, Is.EqualTo(0));
            Assert.That(p.EquippedWeaponIndex, Is.EqualTo(1));
            Assert.That(p.Slot1WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(p.Slot2WeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(p.Slot1AmmoItemId, Is.EqualTo("ammo_9mm"));
            Assert.That(p.Slot2AmmoItemId, Is.EqualTo("ammo_556"));
            Assert.That(p.Slot1FireMode, Is.EqualTo(WeaponFireMode.FullAuto));
            Assert.That(p.Slot2FireMode, Is.EqualTo(WeaponFireMode.Semi));

            int smgCap = wCat.BuildWeaponStatsSnapshot("gun_smg_9mm", WeaponAttachmentFlags.ExtendedMagazine).MagazineCapacity;
            int carbineCap = wCat.BuildWeaponStatsSnapshot("gun_carbine_556", WeaponAttachmentFlags.Suppressor).MagazineCapacity;
            Assert.That(p.Slot1AmmoInMag, Is.EqualTo(smgCap));
            Assert.That(p.Slot2AmmoInMag, Is.EqualTo(carbineCap));
            Assert.That(p.GetSlotAmmoReserve(0, wCat), Is.EqualTo(60 - smgCap));
            Assert.That(p.GetSlotAmmoReserve(1, wCat), Is.EqualTo(50 - carbineCap));
            Assert.That(p.GetActiveSlotWeaponId(), Is.EqualTo("gun_smg_9mm"));
            Assert.That(p.IsActiveSlotFirearm(wCat), Is.True);
            Assert.That(p.GetActiveSlotAmmoItemId(), Is.EqualTo("ammo_9mm"));
            Assert.That(p.GetActiveSlotAmmoInMag(), Is.EqualTo(smgCap));
            Assert.That(p.GetActiveSlotAmmoReserve(), Is.EqualTo(60 - smgCap));
            Assert.That(p.GetActiveSlotAttachments(), Is.EqualTo(WeaponAttachmentFlags.ExtendedMagazine));
            Assert.That(p.GetActiveSlotFireMode(), Is.EqualTo(WeaponFireMode.FullAuto));

            // FireMode cycling works on Slot 1 firearm (not hardcoded to EquippedWeaponIndex / slot 1)
            Assert.That(coop.TryCycleFireMode(2, wCat, out WeaponFireMode cycled1), Is.True);
            Assert.That(p.Slot1FireMode, Is.EqualTo(cycled1));
            Assert.That(p.Slot2FireMode, Is.EqualTo(WeaponFireMode.Semi));

            // Start reload on Slot 1 after spending 5 rounds, then switch to Slot 2 -> reload MUST cancel
            p.Slot1AmmoInMag = smgCap - 5;
            p.SyncLegacySlotViews(wCat);
            Assert.That(coop.TryStartParticipantReload(2, wCat), Is.True);
            Assert.That(p.IsReloading, Is.True);

            Assert.That(coop.SwitchParticipantSlot(2, 1, wCat), Is.True);
            Assert.That(p.IsReloading, Is.False);
            Assert.That(p.ActiveSlotIndex, Is.EqualTo(1));
            Assert.That(p.ActiveFirearmWeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(p.ActiveFireMode, Is.EqualTo(WeaponFireMode.Semi));
            Assert.That(p.AmmoInMag, Is.EqualTo(carbineCap));
            Assert.That(p.AmmoReserve, Is.EqualTo(50 - carbineCap));

            // Complete reload on Slot 2 without touching Slot 1 magazine
            p.Slot2AmmoInMag = carbineCap - 6;
            p.SyncLegacySlotViews(wCat);
            var events = new List<CoopParticipantReloadStageEvent>();
            Assert.That(coop.TryStartParticipantReload(2, wCat), Is.True);
            Assert.That(coop.TickParticipantReloads(5.0, wCat, events), Is.EqualTo(1));
            Assert.That(p.Slot2AmmoInMag, Is.EqualTo(carbineCap));
            Assert.That(p.Slot1AmmoInMag, Is.EqualTo(smgCap - 5));
            Assert.That(events.Count, Is.EqualTo(3));

            // Authoritative modding: attach mod_red_dot to Slot 2 while Slot 2 is active, detach ExtendedMag from Slot 1
            Assert.That(coop.TryApplyClientModChangeAuthoritative(
                2, RaidModWeaponTarget.EquippedSlot2, string.Empty, "mod_red_dot",
                attach: true, modInSecure: false, wCat, iCfg, out RaidWeaponModdingActionResult attachRes), Is.True);
            Assert.That(attachRes.Succeeded, Is.True);
            Assert.That((p.Slot2Attachments & WeaponAttachmentFlags.Optic) != 0, Is.True);
            Assert.That(p.Loadout.BackpackGrid.GetCount("mod_red_dot"), Is.EqualTo(0));

            p.Slot1AmmoInMag = smgCap;
            Assert.That(coop.TryApplyClientModChangeAuthoritative(
                2, RaidModWeaponTarget.EquippedSlot1, string.Empty, "mod_extended_mag",
                attach: false, modInSecure: false, wCat, iCfg, out RaidWeaponModdingActionResult detachRes), Is.True);
            Assert.That(detachRes.Succeeded, Is.True);
            int smgBaseCap = wCat.BuildWeaponStatsSnapshot("gun_smg_9mm", WeaponAttachmentFlags.None).MagazineCapacity;
            Assert.That(p.Slot1AmmoInMag, Is.EqualTo(smgBaseCap));
            Assert.That(p.Loadout.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(60));
            Assert.That(p.Loadout.BackpackGrid.GetCount("mod_extended_mag"), Is.EqualTo(1));

            // Switching to fists (slot 2) always succeeds even without melee weapon
            Assert.That(coop.SwitchParticipantSlot(2, 2, wCat), Is.True);
            Assert.That(p.ActiveSlotIndex, Is.EqualTo(2));
            Assert.That(p.EquippedWeaponIndex, Is.EqualTo(2));
            Assert.That(p.IsActiveSlotFirearm(wCat), Is.False);
        }

        [Test]
        public void DualSlots_SameCaliber_NoDoubleDraw_AndSecureAmmoBlocked()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var coop = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), SurvivalConfig.Default(), InfectionConfig.Default(), iCfg);

            ActiveRaidLoadout loadout = CreateDualLoadout(
                "gun_pistol_9mm", WeaponAttachmentFlags.None,
                "gun_smg_9mm", WeaponAttachmentFlags.None,
                iCfg);
            // Put only 20 rounds in backpack (12 pistol + 8 smg, 0 reserve), and 50 rounds in secure container!
            Assert.That(loadout.TryAddInitialBackpackItem("ammo_9mm", 20), Is.True);
            Assert.That(loadout.TryAddInitialSecureItem("ammo_9mm", 50), Is.True);

            CoopRaidParticipantState p = coop.RegisterOrUpdateParticipantDualSlots(
                1, "Alpha", loadout, activeSlotIndex: 1, baseMaxHealth: 100f, weaponCatalog: wCat);

            Assert.That(p.Slot1AmmoInMag, Is.EqualTo(12));
            Assert.That(p.Slot2AmmoInMag, Is.EqualTo(8));
            Assert.That(p.GetSlotAmmoReserve(0, wCat), Is.EqualTo(0));
            Assert.That(p.GetSlotAmmoReserve(1, wCat), Is.EqualTo(0));
            Assert.That(coop.TryStartParticipantReload(1, wCat), Is.False);

            // Also verify PlayerCombatState.SyncAmmoFromBackpackCount when holding Unarmed/Fists (A2-2)
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(loadout, null, wCat);
            Assert.That(combat.GetAmmoInMagazineForSlot(0), Is.EqualTo(12));
            Assert.That(combat.GetAmmoInMagazineForSlot(1), Is.EqualTo(8));
            Assert.That(combat.SwitchToLoadoutSlot(2), Is.True);
            combat.SyncAmmoFromBackpackCount(loadout.BackpackGrid.GetCount("ammo_9mm"));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(0));
        }

        [Test]
        public void DualSlots_CompletelyUnarmedAndDualMelee_AndMaxHpBonusPreserved()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var coop = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), SurvivalConfig.Default(), InfectionConfig.Default(), iCfg);

            // Unarmed
            ActiveRaidLoadout empty = CreateDualLoadout(string.Empty, WeaponAttachmentFlags.None, string.Empty, WeaponAttachmentFlags.None, iCfg);
            CoopRaidParticipantState p1 = coop.RegisterOrUpdateParticipantDualSlots(1, "Solo", empty, activeSlotIndex: 0, baseMaxHealth: 100f, weaponCatalog: wCat);
            Assert.That(p1.ActiveSlotIndex, Is.EqualTo(2));
            Assert.That(p1.EquippedWeaponIndex, Is.EqualTo(2));
            Assert.That(p1.ActiveMeleeWeaponId, Is.EqualTo(string.Empty));
            Assert.That(p1.ActiveFirearmWeaponId, Is.EqualTo(string.Empty));
            Assert.That(p1.Loadout.SecureGrid.MaxEntries, Is.EqualTo(iCfg.SecureContainerCapacity));

            // Fallback default loadout uses SecureContainerCapacity (3), not hardcoded 2
            CoopRaidParticipantState pFallback = coop.RegisterParticipant(3, "Fallback");
            Assert.That(pFallback.Loadout.SecureGrid.MaxEntries, Is.EqualTo(iCfg.SecureContainerCapacity));

            // Dual melee
            ActiveRaidLoadout dualMelee = CreateDualLoadout("melee_crowbar", WeaponAttachmentFlags.None, "melee_combat_knife", WeaponAttachmentFlags.None, iCfg);
            CoopRaidParticipantState p2 = coop.RegisterOrUpdateParticipantDualSlots(2, "Brute", dualMelee, activeSlotIndex: 1, baseMaxHealth: 100f, weaponCatalog: wCat);
            Assert.That(p2.ActiveSlotIndex, Is.EqualTo(1));
            Assert.That(p2.EquippedWeaponIndex, Is.EqualTo(0));
            Assert.That(p2.ActiveMeleeWeaponId, Is.EqualTo("melee_combat_knife"));
            Assert.That(p2.IsActiveSlotFirearm(wCat), Is.False);

            // BUG-8.1: MaxHpBonus preserved across both RegisterOrUpdateParticipantDualSlots and ApplyParticipantLoadoutAndAmmo
            PlayerProgressionModifiers mods = BuildProgressionModifiers(
                iCfg,
                "skill_melee_basics", 3,
                "skill_strength_carry", 4,
                "skill_physique_vitality", 4);
            Assert.That(mods.MaxHpBonus, Is.GreaterThan(0));
            int expectedMaxHp = 100 + mods.MaxHpBonus;
            p2.ApplyProgressionModifiers(mods);
            Assert.That(p2.BaseMaxHealth, Is.EqualTo(100));
            Assert.That(p2.MaxHealth, Is.EqualTo(expectedMaxHp).Within(0.01f));
            Assert.That(p2.Health, Is.EqualTo(expectedMaxHp).Within(0.01f));

            coop.ApplyParticipantLoadoutAndAmmo(2, "Brute", dualMelee, 0, 0, equippedWeaponIndex: 0, maxHealthOverride: 100f, weaponCatalog: wCat);
            Assert.That(p2.BaseMaxHealth, Is.EqualTo(100));
            Assert.That(p2.MaxHealth, Is.EqualTo(expectedMaxHp).Within(0.01f));
            Assert.That(p2.Health, Is.EqualTo(expectedMaxHp).Within(0.01f));

            coop.RegisterOrUpdateParticipantDualSlots(2, "Brute", dualMelee, activeSlotIndex: 0, baseMaxHealth: 100f, weaponCatalog: wCat);
            Assert.That(p2.BaseMaxHealth, Is.EqualTo(100));
            Assert.That(p2.MaxHealth, Is.EqualTo(expectedMaxHp).Within(0.01f));
            Assert.That(p2.Health, Is.EqualTo(expectedMaxHp).Within(0.01f));
        }

        [Test]
        public void ModChangeAndLegacyAttachmentUpdate_BlockDuringItemUseAndBlockSpoofedAmmo()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var coop = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), SurvivalConfig.Default(), InfectionConfig.Default(), iCfg);

            ActiveRaidLoadout loadout = CreateDualLoadout("gun_pistol_9mm", WeaponAttachmentFlags.None, string.Empty, WeaponAttachmentFlags.None, iCfg);
            Assert.That(loadout.TryAddInitialBackpackItem("ammo_9mm", 20), Is.True);
            Assert.That(loadout.TryAddInitialBackpackItem("mod_suppressor", 1), Is.True);
            Assert.That(loadout.TryAddInitialBackpackItem("med_bandage", 1), Is.True);

            CoopRaidParticipantState p = coop.RegisterOrUpdateParticipantDualSlots(1, "Alpha", loadout, 0, 100f, wCat);
            coop.ApplyDamage(1, 30f, causesBleed: true, bleedRoll01: 0.0);

            Assert.That(coop.TryStartTimedConsumableItem(1, "med_bandage", out _), Is.True);
            Assert.That(p.UsingItemId, Is.EqualTo("med_bandage"));
            Assert.That(p.ItemUseDurationSeconds, Is.GreaterThan(0f));
            Assert.That(p.ItemUseProgress01, Is.EqualTo(0f).Within(0.001f));

            Assert.That(coop.TryApplyClientModChangeAuthoritative(
                1, RaidModWeaponTarget.EquippedSlot1, string.Empty, "mod_suppressor", true, false, wCat, iCfg, out RaidWeaponModdingActionResult modRes), Is.False);
            Assert.That(modRes.FailureReason, Is.EqualTo(WeaponModFailureReason.BlockedWhileUsingItem));

            Assert.That(coop.TryApplyClientFirearmAttachmentsUpdate(
                1, WeaponAttachmentFlags.Suppressor, 999, wCat, out _, out _, out _, out _), Is.False);

            // Cancel item use, then verify spoofed ammo 999 is ignored
            Assert.That(coop.CancelActiveItemUse(1), Is.True);
            Assert.That(coop.TryApplyClientFirearmAttachmentsUpdate(
                1, WeaponAttachmentFlags.Suppressor, 999, wCat, out WeaponAttachmentFlags val, out _, out int inMag, out int reserve), Is.True);
            Assert.That(val, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(inMag + reserve, Is.EqualTo(20));
        }

        [Test]
        public void TimedConsumable_FromBackpackAndSecure_ConsumesExactContainer()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var coop = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), SurvivalConfig.Default(), InfectionConfig.Default(), iCfg);

            ActiveRaidLoadout loadout = CreateDualLoadout("melee_crowbar", WeaponAttachmentFlags.None, "gun_pistol_9mm", WeaponAttachmentFlags.None, iCfg);
            Assert.That(loadout.TryAddInitialBackpackItem("med_bandage", 1), Is.True);
            Assert.That(loadout.TryAddInitialSecureItem("med_bandage", 1), Is.True);

            CoopRaidParticipantState p = coop.RegisterOrUpdateParticipantDualSlots(1, "Alpha", loadout, 0, 100f);
            string secureInst = loadout.SecureGrid.Placements[0].InstanceId;

            coop.ApplyDamage(1, 25f, causesBleed: true, bleedRoll01: 0.0);
            Assert.That(coop.TryStartTimedConsumableItem(1, "med_bandage", out _, fromSecure: true, instanceId: secureInst), Is.True);
            Assert.That(coop.TickParticipantItemUses(10.0), Is.EqualTo(1));

            Assert.That(loadout.SecureGrid.GetCount("med_bandage"), Is.EqualTo(0));
            Assert.That(loadout.BackpackGrid.GetCount("med_bandage"), Is.EqualTo(1));
            Assert.That(p.Survival.IsBleeding, Is.False);
        }

        [Test]
        public void ExtractionTimer_ContinuesAfterHostExtraction_AndDisconnectCancelsExfil()
        {
            var exCfg = ExtractionConfig.Default().WithRaidDuration(60.0);
            var exState = new RaidExtractionState(exCfg);
            var noise = new NoiseEventBus();

            // Complete quiet extraction (first tick enters zone at 0.0s, next ticks advance 8.0s countdown)
            Assert.That(exState.Tick(4.0, ExtractionZoneType.QuietEdge, SimVector3.Zero, noise, 4.0), Is.EqualTo(RaidTimerUpdateResult.Running));
            Assert.That(exState.Tick(4.5, ExtractionZoneType.QuietEdge, SimVector3.Zero, noise, 8.5), Is.EqualTo(RaidTimerUpdateResult.Running));
            Assert.That(exState.Tick(4.0, ExtractionZoneType.QuietEdge, SimVector3.Zero, noise, 12.5), Is.EqualTo(RaidTimerUpdateResult.Extracted));
            Assert.That(exState.HasCompletedExtraction, Is.True);

            // Normal Tick freezes, TickSquadRaidTimerOnly continues until ExpiredMia
            Assert.That(exState.Tick(10.0, null, SimVector3.Zero, noise, 22.5), Is.EqualTo(RaidTimerUpdateResult.Extracted));
            double elapsedAfterExtract = exState.RaidElapsedSeconds;
            Assert.That(exState.TickSquadRaidTimerOnly(20.0), Is.EqualTo(RaidTimerUpdateResult.Running));
            Assert.That(exState.RaidElapsedSeconds, Is.EqualTo(elapsedAfterExtract + 20.0).Within(0.01));
            Assert.That(exState.TickSquadRaidTimerOnly(40.0), Is.EqualTo(RaidTimerUpdateResult.ExpiredMia));
            Assert.That(exState.IsRaidExpiredMia, Is.True);

            // Disconnect cancels active extraction and sets IsDisconnected
            var coop = new CoopRaidParticipantSystem();
            CoopRaidParticipantState host = coop.RegisterParticipant(1, "Host");
            CoopRaidParticipantState guest = coop.RegisterParticipant(2, "Guest");
            guest.ConfigureExtraction(exCfg);
            guest.ExtractionState.Tick(2.0, ExtractionZoneType.QuietEdge, SimVector3.Zero, noise, 2.0);
            Assert.That(guest.IsExtracting, Is.True);

            Assert.That(coop.RemoveOrDisconnectParticipant(2), Is.True);
            Assert.That(guest.IsDisconnected, Is.True);
            Assert.That(guest.IsExtracting, Is.False);
            Assert.That(host.LifeState, Is.EqualTo(PlayerLifeState.Alive));
        }

        [Test]
        public void Atmosphere_PerParticipantSightMultiplier_AndPresetPreservesModifiers()
        {
            float dayOff = AtmosphereAndFlashlightState.ComputeEnemySightRangeMultiplier(isNight: false, isFlashlightOn: false, nightEnemySightMultiplier: 0.7f);
            float nightOff = AtmosphereAndFlashlightState.ComputeEnemySightRangeMultiplier(isNight: true, isFlashlightOn: false, nightEnemySightMultiplier: 0.8f);
            float nightOn = AtmosphereAndFlashlightState.ComputeEnemySightRangeMultiplier(isNight: true, isFlashlightOn: true, nightEnemySightMultiplier: 0.8f);

            Assert.That(dayOff, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(nightOff, Is.EqualTo(0.58f * 0.8f).Within(0.001f));
            Assert.That(nightOn, Is.EqualTo(1.15f * 0.8f).Within(0.001f));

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
            Assert.That(nightMods.NightEnemySightMultiplier, Is.LessThan(1.0f));
            Assert.That(nightMods.FlashlightDrainMultiplier, Is.LessThan(1.0f));
            atm.ApplyProgressionModifiers(nightMods);
            atm.SetFlashlight(true);
            atm.Tick(20.0);
            float batteryBefore = atm.BatteryPercent;
            Assert.That(batteryBefore, Is.LessThan(100f));

            atm.ApplyPresetKeepingModifiers(RaidTimeOfDayPreset.QuarantineNight);
            Assert.That(atm.IsNight, Is.True);
            Assert.That(atm.ProgressionModifiers.NightEnemySightMultiplier, Is.EqualTo(nightMods.NightEnemySightMultiplier).Within(0.001f));
            Assert.That(atm.BatteryPercent, Is.EqualTo(batteryBefore).Within(0.001f));
        }

        [Test]
        public void FootstepNoise_KillBreakdown_ReviveRateLimit_AndSprintThirstParity()
        {
            var combatCfg = CombatAndNoiseConfig.Default();
            var survCfg = SurvivalConfig.Default();
            var coop = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), survCfg);
            CoopRaidParticipantState p1 = coop.RegisterParticipant(1, "Alpha", initialPosition: SimVector3.Zero);
            CoopRaidParticipantState p2 = coop.RegisterParticipant(2, "Bravo", initialPosition: new SimVector3(1f, 0f, 0f));

            PlayerProgressionModifiers stealthMods = BuildProgressionModifiers(
                ItemsAndLoadoutsConfig.Default(),
                "skill_silent_step", 2,
                "skill_stamina_economy", 2,
                "skill_shadow_walker", 2);
            Assert.That(stealthMods.MovementNoiseRadiusMultiplier, Is.LessThan(1.0f));
            Assert.That(stealthMods.CrouchNoiseRadiusMultiplier, Is.LessThan(1.0f));
            p1.ApplyProgressionModifiers(stealthMods);
            Assert.That(coop.StepRemoteFootstepNoise(1, 0.30f, 3.0f, isCrouching: false, isSprinting: true, isGrounded: true, out _, out _, combatCfg), Is.False);
            Assert.That(coop.StepRemoteFootstepNoise(1, 0.30f, 3.0f, isCrouching: false, isSprinting: true, isGrounded: true, out NoiseSourceType sprintType, out float sprintRad, combatCfg), Is.True);
            Assert.That(sprintType, Is.EqualTo(NoiseSourceType.FootstepSprint));
            Assert.That(sprintRad, Is.EqualTo(combatCfg.SprintNoiseRadiusMeters * stealthMods.MovementNoiseRadiusMultiplier).Within(0.01f));

            Assert.That(coop.StepRemoteFootstepNoise(1, 0.60f, 2.0f, isCrouching: true, isSprinting: false, isGrounded: true, out NoiseSourceType crouchType, out float crouchRad, combatCfg), Is.True);
            Assert.That(crouchType, Is.EqualTo(NoiseSourceType.FootstepWalk));
            Assert.That(crouchRad, Is.EqualTo(combatCfg.WalkNoiseRadiusMeters * stealthMods.MovementNoiseRadiusMultiplier * stealthMods.CrouchNoiseRadiusMultiplier).Within(0.01f));

            // Kill breakdown
            coop.RecordParticipantKill(1, isRaider: false, isHeadshot: true);
            coop.RecordParticipantKill(1, isRaider: true, isHeadshot: false);
            coop.RecordParticipantKill(1, isRaider: true, isHeadshot: true);
            Assert.That(p1.Kills, Is.EqualTo(3));
            Assert.That(p1.ZombieKills, Is.EqualTo(1));
            Assert.That(p1.RaiderKills, Is.EqualTo(2));
            Assert.That(p1.HeadshotKills, Is.EqualTo(2));

            // Flashlight toggle
            Assert.That(coop.SetParticipantFlashlight(1, true), Is.True);
            Assert.That(p1.IsFlashlightOn, Is.True);

            // Server-authoritative revive rate limiting & timeout
            coop.ApplyDamage(2, 100f);
            Assert.That(p2.LifeState, Is.EqualTo(PlayerLifeState.Downed));
            CoopReviveStepResult r0 = coop.TickReviveHoldServerAuthoritative(1, 2, serverNowSeconds: 10.0f);
            Assert.That(r0.Status, Is.EqualTo(CoopReviveStepStatus.InProgress));
            Assert.That(r0.Progress01, Is.EqualTo(0f).Within(0.001f));
            // Same-timestamp spam RPC advances 0 progress!
            CoopReviveStepResult rSpam = coop.TickReviveHoldServerAuthoritative(1, 2, serverNowSeconds: 10.0f);
            Assert.That(rSpam.Progress01, Is.EqualTo(0f).Within(0.001f));
            // Normal server delta advances cleanly
            CoopReviveStepResult r1 = coop.TickReviveHoldServerAuthoritative(1, 2, serverNowSeconds: 10.4f);
            Assert.That(r1.Progress01, Is.GreaterThan(0.05f));
            // Heartbeat timeout cancels revive via Tick
            coop.Tick(0.1, serverNowSeconds: 11.2f);
            Assert.That(p2.HasActiveReviver, Is.False);
            Assert.That(p2.ReviveProgress01, Is.EqualTo(0f).Within(0.001f));

            // Sprint thirst drain parity on TickRemoteParticipant
            var sWalk = new PlayerSurvivalState(survCfg);
            var sSprint = new PlayerSurvivalState(survCfg);
            sWalk.TickRemoteParticipant(10.0, null, null, isSprinting: false);
            sSprint.TickRemoteParticipant(10.0, null, null, isSprinting: true);
            Assert.That(sSprint.Thirst, Is.LessThan(sWalk.Thirst));
            float walkDrop = survCfg.MaxThirst - sWalk.Thirst;
            float sprintDrop = survCfg.MaxThirst - sSprint.Thirst;
            Assert.That(sprintDrop / walkDrop, Is.EqualTo(survCfg.SprintThirstDrainMultiplier).Within(0.01f));
        }

        [Test]
        public void CombatSystem_ReviveFromDowned_DualSlotSnapshot_AndExplicitAttachmentUpdate()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());

            // Dual-slot setup: Slot 1 = SMG (9mm), Slot 2 = Carbine (5.56)
            ActiveRaidLoadout loadout = CreateDualLoadout(
                "gun_smg_9mm", WeaponAttachmentFlags.ExtendedMagazine,
                "gun_carbine_556", WeaponAttachmentFlags.None,
                iCfg);
            loadout.TryAddInitialBackpackItem("ammo_9mm", 60);
            loadout.TryAddInitialBackpackItem("ammo_556", 60);
            combat.ResetFromRaidLoadout(loadout, null, wCat);

            // ReviveFromDowned works even at 0 HP while Heal() remains blocked
            combat.ApplyDamage(100);
            Assert.That(combat.IsDead, Is.True);
            combat.Heal(30);
            Assert.That(combat.CurrentHp, Is.EqualTo(0));
            combat.ReviveFromDowned(30);
            Assert.That(combat.IsDead, Is.False);
            Assert.That(combat.CurrentHp, Is.EqualTo(30));

            // Dual-slot ApplyReplicatedParticipantSnapshot keeps Slot 1 & Slot 2 calibers/mags/firemodes separate
            bool changedToSlot2 = combat.ApplyReplicatedParticipantSnapshot(
                currentHp: 75,
                maxHp: 100,
                legStamina: 80f,
                armStamina: 90f,
                activeSlotIndex: 1,
                slot1AmmoInMag: 19,
                slot2AmmoInMag: 14,
                slot1FireMode: WeaponFireMode.Burst,
                slot2FireMode: WeaponFireMode.FullAuto,
                activeAmmoReserve: 30,
                isReloading: true,
                reloadProgress01: 0.5f,
                shotgunReloadPhase: ShotgunReloadPhase.None);
            Assert.That(changedToSlot2, Is.True);
            Assert.That(combat.ActiveSlotIndex, Is.EqualTo(1));
            Assert.That(combat.ActiveFirearmWeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(14));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(30));
            Assert.That(combat.ActiveFireMode, Is.EqualTo(WeaponFireMode.FullAuto));
            Assert.That(combat.IsReloading, Is.True);
            Assert.That(combat.ReloadProgress01, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(combat.GetAmmoInMagazineForSlot(0), Is.EqualTo(19));

            // Explicit slot attachment update modifies Slot 1 ONLY and never overwrites Slot 2 (A2-3)
            loadout.SetAttachmentsInSlot(0, WeaponAttachmentFlags.None);
            combat.UpdateActiveFirearmAttachmentsInRaid(loadout, wCat, out _, out _, explicitSlotIndex: 0);
            Assert.That(combat.GetWeaponIdInSlot(0), Is.EqualTo("gun_smg_9mm"));
            Assert.That(combat.GetAttachmentsForSlot(0), Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(combat.GetWeaponIdInSlot(1), Is.EqualTo("gun_carbine_556"));
            Assert.That(combat.ActiveSlotIndex, Is.EqualTo(1));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(14));
        }

        [Test]
        public void UpdateWeaponState_ClearEmptyRemovesStaleIds()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var coop = new CoopRaidParticipantSystem();
            CoopRaidParticipantState p = coop.RegisterParticipant(1, "Alpha", weaponCatalog: wCat);
            Assert.That(p.ActiveMeleeWeaponId, Is.EqualTo("melee_crowbar"));
            Assert.That(p.ActiveFirearmWeaponId, Is.EqualTo("gun_pistol_9mm"));

            Assert.That(coop.UpdateWeaponState(1, 1, string.Empty, "gun_pistol_9mm", WeaponAttachmentFlags.None, wCat, clearEmpty: true), Is.True);
            Assert.That(p.ActiveMeleeWeaponId, Is.EqualTo(string.Empty));
            Assert.That(p.ActiveFirearmWeaponId, Is.EqualTo("gun_pistol_9mm"));
        }

        [Test]
        public void VerifierFix1_ConsumableClientGuidFallback_RespectsContainerAndPreservesEchoId()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var coop = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), SurvivalConfig.Default(), InfectionConfig.Default(), iCfg);
            ActiveRaidLoadout loadout = CreateDualLoadout("melee_crowbar", WeaponAttachmentFlags.None, "gun_pistol_9mm", WeaponAttachmentFlags.None, iCfg);
            Assert.That(loadout.TryAddInitialBackpackItem("med_bandage", 1), Is.True);
            Assert.That(loadout.TryAddInitialSecureItem("med_bandage", 1), Is.True);

            CoopRaidParticipantState p = coop.RegisterOrUpdateParticipantDualSlots(2, "Bravo", loadout, 0, 100f);
            coop.ApplyDamage(2, 30f, causesBleed: true, bleedRoll01: 0.0);

            // Unknown client GUID for Backpack must consume ONLY Backpack, and preserve echo instanceId.
            const string clientBpGuid = "client-only-bp-guid";
            Assert.That(coop.TryStartTimedConsumableItem(2, "med_bandage", out _, fromSecure: false, instanceId: clientBpGuid), Is.True);
            Assert.That(p.UsingItemInstanceId, Is.EqualTo(clientBpGuid));
            Assert.That(coop.TickParticipantItemUses(10.0), Is.EqualTo(1));
            Assert.That(loadout.BackpackGrid.GetCount("med_bandage"), Is.EqualTo(0));
            Assert.That(loadout.SecureGrid.GetCount("med_bandage"), Is.EqualTo(1));

            // Subsequent Backpack request fails cleanly even though Secure still has a bandage (no container leak).
            coop.ApplyDamage(2, 10f, causesBleed: true, bleedRoll01: 0.0);
            Assert.That(coop.TryStartTimedConsumableItem(2, "med_bandage", out _, fromSecure: false, instanceId: "client-only-bp-guid-2"), Is.False);

            // Unknown client GUID for Secure consumes Secure cleanly and echoes client GUID.
            const string clientSecGuid = "client-only-sec-guid";
            Assert.That(coop.TryStartTimedConsumableItem(2, "med_bandage", out _, fromSecure: true, instanceId: clientSecGuid), Is.True);
            Assert.That(p.UsingItemInstanceId, Is.EqualTo(clientSecGuid));
            Assert.That(coop.TickParticipantItemUses(10.0), Is.EqualTo(1));
            Assert.That(loadout.SecureGrid.GetCount("med_bandage"), Is.EqualTo(0));
        }

        [Test]
        public void VerifierFix2_ReconcileDualSlotAmmoWithBackpack_BlocksInfiniteAmmoAndProtectsOtherCaliber()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var coop = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), SurvivalConfig.Default(), InfectionConfig.Default(), iCfg);

            // Case A: Distinct calibers (Slot1 = 9mm pistol, Slot2 = 5.56 carbine, active = Slot2)
            ActiveRaidLoadout distinct = CreateDualLoadout("gun_pistol_9mm", WeaponAttachmentFlags.None, "gun_carbine_556", WeaponAttachmentFlags.None, iCfg);
            Assert.That(distinct.TryAddInitialBackpackItem("ammo_9mm", 20), Is.True);
            Assert.That(distinct.TryAddInitialBackpackItem("ammo_556", 40), Is.True);
            CoopRaidParticipantState p = coop.RegisterOrUpdateParticipantDualSlots(1, "Alpha", distinct, activeSlotIndex: 1, baseMaxHealth: 100f, weaponCatalog: wCat);
            int carbineMagBefore = p.Slot2AmmoInMag;
            Assert.That(p.Slot1AmmoInMag, Is.EqualTo(12));

            // Move/drop all 9mm from Backpack -> clamps Slot1 ONLY, Slot2 (5.56) untouched!
            Assert.That(distinct.BackpackGrid.TryRemoveByItemId("ammo_9mm", 20), Is.True);
            coop.ReconcileParticipantAmmoWithBackpack(1, "ammo_9mm", wCat);
            Assert.That(p.Slot1AmmoInMag, Is.EqualTo(0));
            Assert.That(p.Slot2AmmoInMag, Is.EqualTo(carbineMagBefore));
            Assert.That(p.AmmoInMag, Is.EqualTo(carbineMagBefore));
            Assert.That(p.AmmoReserve, Is.EqualTo(40 - carbineMagBefore));

            // Case B: Shared caliber (Slot1 = 9mm pistol [12], Slot2 = 9mm smg [30], active = Slot2)
            ActiveRaidLoadout shared = CreateDualLoadout("gun_pistol_9mm", WeaponAttachmentFlags.None, "gun_smg_9mm", WeaponAttachmentFlags.None, iCfg);
            Assert.That(shared.TryAddInitialBackpackItem("ammo_9mm", 50), Is.True);
            CoopRaidParticipantState p2 = coop.RegisterOrUpdateParticipantDualSlots(2, "Bravo", shared, activeSlotIndex: 1, baseMaxHealth: 100f, weaponCatalog: wCat);
            int pistolMag = p2.Slot1AmmoInMag;
            int smgMag = p2.Slot2AmmoInMag;
            Assert.That(pistolMag + smgMag, Is.LessThanOrEqualTo(50));

            // Move 35 rounds to Secure so Backpack only holds 15 -> active Slot2 kept up to 15, inactive Slot1 gets remainder!
            Assert.That(shared.BackpackGrid.TryRemoveByItemId("ammo_9mm", 35), Is.True);
            coop.ReconcileParticipantAmmoWithBackpack(2, "ammo_9mm", wCat);
            Assert.That(p2.Slot2AmmoInMag, Is.EqualTo(Math.Min(smgMag, 15)));
            Assert.That(p2.Slot1AmmoInMag, Is.EqualTo(Math.Max(0, 15 - p2.Slot2AmmoInMag)));
            Assert.That(p2.Slot1AmmoInMag + p2.Slot2AmmoInMag, Is.EqualTo(15));
            Assert.That(p2.AmmoReserve, Is.EqualTo(0));
        }

        [Test]
        public void VerifierFix3_DualSlotUpdateMidRaid_PreservesUnchangedMagAndFireMode()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var coop = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), SurvivalConfig.Default(), InfectionConfig.Default(), iCfg);

            ActiveRaidLoadout initial = CreateDualLoadout("gun_smg_9mm", WeaponAttachmentFlags.None, "melee_crowbar", WeaponAttachmentFlags.None, iCfg);
            Assert.That(initial.TryAddInitialBackpackItem("ammo_9mm", 50), Is.True);
            Assert.That(initial.TryAddInitialBackpackItem("ammo_556", 40), Is.True);

            CoopRaidParticipantState p = coop.RegisterOrUpdateParticipantDualSlots(2, "Bravo", initial, activeSlotIndex: 0, baseMaxHealth: 100f, weaponCatalog: wCat, isInitialRegistration: true);
            Assert.That(coop.TrySetFireMode(2, WeaponFireMode.Semi, wCat), Is.True);
            p.Slot1AmmoInMag = 11;
            p.SyncLegacySlotViews(wCat);

            // Swap Slot 2 from melee_crowbar to gun_carbine_556 mid-raid (isInitialRegistration: false)
            ActiveRaidLoadout swapped = CreateDualLoadout("gun_smg_9mm", WeaponAttachmentFlags.None, "gun_carbine_556", WeaponAttachmentFlags.None, iCfg);
            Assert.That(swapped.TryAddInitialBackpackItem("ammo_9mm", 50), Is.True);
            Assert.That(swapped.TryAddInitialBackpackItem("ammo_556", 40), Is.True);
            coop.RegisterOrUpdateParticipantDualSlots(2, "Bravo", swapped, activeSlotIndex: 1, baseMaxHealth: 100f, weaponCatalog: wCat, isInitialRegistration: false);

            Assert.That(p.Slot1AmmoInMag, Is.EqualTo(11));
            Assert.That(p.Slot1FireMode, Is.EqualTo(WeaponFireMode.Semi));
            Assert.That(p.Slot2WeaponId, Is.EqualTo("gun_carbine_556"));
            int carbineCap = wCat.BuildWeaponStatsSnapshot("gun_carbine_556").MagazineCapacity;
            Assert.That(p.Slot2AmmoInMag, Is.EqualTo(Math.Min(carbineCap, 40)));
            Assert.That(p.ActiveSlotIndex, Is.EqualTo(1));
        }

        [Test]
        public void VerifierFix4b_ModChangeAuthoritative_FallsBackFromClientGuidOnBackpackAndSecureWeapons()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var coop = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), SurvivalConfig.Default(), InfectionConfig.Default(), iCfg);

            ActiveRaidLoadout loadout = CreateDualLoadout("melee_crowbar", WeaponAttachmentFlags.None, string.Empty, WeaponAttachmentFlags.None, iCfg);
            Assert.That(loadout.TryAddInitialBackpackItem("gun_pistol_9mm", 1), Is.True);
            Assert.That(loadout.BackpackGrid.TryPlaceNew("gun_pistol_9mm", 1, 0, 0, false, iCfg, out GridItemPlacement moddedPistol, WeaponAttachmentFlags.Suppressor), Is.True);
            Assert.That(loadout.TryAddInitialBackpackItem("mod_red_dot", 1), Is.True);
            Assert.That(loadout.TryAddInitialSecureItem("gun_pistol_9mm", 1), Is.True);
            Assert.That(loadout.TryAddInitialSecureItem("mod_extended_mag", 1), Is.True);

            coop.RegisterOrUpdateParticipantDualSlots(2, "Bravo", loadout, activeSlotIndex: 0, baseMaxHealth: 100f, weaponCatalog: wCat);

            // Attach mod_red_dot specifically to the suppressed pistol using a fake client GUID
            Assert.That(coop.TryApplyClientModChangeAuthoritative(
                2, RaidModWeaponTarget.BackpackItem, "client-fake-bp-guid", "mod_red_dot",
                attach: true, modInSecure: false, wCat, iCfg,
                out RaidWeaponModdingActionResult bpRes,
                targetWeaponId: "gun_pistol_9mm",
                targetPriorAttachments: WeaponAttachmentFlags.Suppressor), Is.True);
            Assert.That(bpRes.Succeeded, Is.True);
            Assert.That(moddedPistol.Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));

            // Attach mod_extended_mag from Secure onto Secure pistol using a fake client GUID
            Assert.That(coop.TryApplyClientModChangeAuthoritative(
                2, RaidModWeaponTarget.SecureItem, "client-fake-sec-guid", "mod_extended_mag",
                attach: true, modInSecure: true, wCat, iCfg,
                out RaidWeaponModdingActionResult secRes,
                targetWeaponId: "gun_pistol_9mm",
                targetPriorAttachments: WeaponAttachmentFlags.None), Is.True);
            Assert.That(secRes.Succeeded, Is.True);
            Assert.That(loadout.SecureGrid.FindByInstanceId(secRes.TargetInstanceId).Attachments, Is.EqualTo(WeaponAttachmentFlags.ExtendedMagazine));
        }

        [Test]
        public void VerifierFix5_HasEnteredCombatOrLoot_AndHasCompletedActiveRaidResyncFlags()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var coop = new CoopRaidParticipantSystem(CoopRaidConfig.Default(), SurvivalConfig.Default(), InfectionConfig.Default(), iCfg);

            ActiveRaidLoadout loadout = CreateDualLoadout("gun_pistol_9mm", WeaponAttachmentFlags.None, string.Empty, WeaponAttachmentFlags.None, iCfg);
            Assert.That(loadout.TryAddInitialBackpackItem("ammo_9mm", 24), Is.True);
            Assert.That(loadout.TryAddInitialBackpackItem("mod_suppressor", 1), Is.True);
            Assert.That(loadout.TryAddInitialBackpackItem("med_bandage", 1), Is.True);

            CoopRaidParticipantState pDamage = coop.RegisterOrUpdateParticipantDualSlots(1, "Alpha", loadout, 0, 100f, wCat);
            Assert.That(pDamage.HasEnteredCombatOrLoot, Is.False);
            Assert.That(pDamage.HasCompletedActiveRaidResync, Is.False);
            coop.ApplyDamage(1, 10f);
            Assert.That(pDamage.HasEnteredCombatOrLoot, Is.True);
            coop.MarkParticipantCompletedActiveRaidResync(1);
            Assert.That(pDamage.HasCompletedActiveRaidResync, Is.True);

            CoopRaidParticipantState pMod = coop.RegisterOrUpdateParticipantDualSlots(2, "Bravo", CreateDualLoadout("gun_pistol_9mm", WeaponAttachmentFlags.None, string.Empty, WeaponAttachmentFlags.None, iCfg), 0, 100f, wCat);
            pMod.Loadout.TryAddInitialBackpackItem("mod_suppressor", 1);
            Assert.That(coop.TryApplyClientModChangeAuthoritative(2, RaidModWeaponTarget.EquippedSlot1, string.Empty, "mod_suppressor", true, false, wCat, iCfg, out _), Is.True);
            Assert.That(pMod.HasEnteredCombatOrLoot, Is.True);

            CoopRaidParticipantState pReload = coop.RegisterOrUpdateParticipantDualSlots(3, "Charlie", CreateDualLoadout("gun_pistol_9mm", WeaponAttachmentFlags.None, string.Empty, WeaponAttachmentFlags.None, iCfg), 0, 100f, wCat);
            pReload.Loadout.TryAddInitialBackpackItem("ammo_9mm", 24);
            pReload.Slot1AmmoInMag = 6;
            pReload.SyncLegacySlotViews(wCat);
            Assert.That(coop.TryStartParticipantReload(3, wCat), Is.True);
            Assert.That(pReload.HasEnteredCombatOrLoot, Is.True);

            CoopRaidParticipantState pManual = coop.RegisterParticipant(4, "Delta");
            Assert.That(pManual.HasEnteredCombatOrLoot, Is.False);
            coop.MarkParticipantEnteredCombatOrLoot(4);
            Assert.That(pManual.HasEnteredCombatOrLoot, Is.True);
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
