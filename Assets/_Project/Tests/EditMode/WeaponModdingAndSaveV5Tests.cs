using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class WeaponModdingAndSaveV5Tests
    {
        [Test]
        public void WeaponCatalogConfig_DefaultContains12WeaponsAnd4Attachments_WithExpectedCalibersFireModesAndCompatibilities()
        {
            WeaponCatalogConfig catalog = WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();

            Assert.That(catalog.Weapons.Count, Is.EqualTo(14));
            Assert.That(catalog.Attachments.Count, Is.EqualTo(12));
            Assert.That(catalog.GetWeaponsBySlot(ActiveWeaponSlot.Melee).Count, Is.EqualTo(8));
            Assert.That(catalog.GetWeaponsBySlot(ActiveWeaponSlot.Firearm).Count, Is.EqualTo(6));

            for (int i = 0; i < catalog.Weapons.Count; i++)
            {
                WeaponDefinition w = catalog.Weapons[i];
                Assert.That(itemsCfg.TryGetItem(w.WeaponId, out _), Is.True, $"Missing item definition for '{w.WeaponId}'.");
                if (w.Slot == ActiveWeaponSlot.Firearm)
                {
                    Assert.That(itemsCfg.TryGetItem(w.AmmoItemId, out ItemDefinition ammoDef), Is.True, $"Missing ammo '{w.AmmoItemId}'.");
                    Assert.That(ammoDef.Category, Is.EqualTo(ItemCategory.Ammo));
                    Assert.That(w.SupportedFireModes.Count, Is.GreaterThanOrEqualTo(1));
                    Assert.That(w.SupportsFireMode(w.DefaultFireMode), Is.True);
                }
                else
                {
                    Assert.That(w.SupportedFireModeFlags, Is.EqualTo(WeaponFireModeFlags.None));
                }
            }

            Assert.That(catalog.TryGetWeapon("gun_pistol_9mm", out WeaponDefinition pistol), Is.True);
            Assert.That(pistol.AmmoItemId, Is.EqualTo("ammo_9mm"));
            Assert.That(pistol.RangeMeters, Is.EqualTo(35.0f).Within(0.001f));
            Assert.That(pistol.SupportedFireModeFlags, Is.EqualTo(WeaponFireModeFlags.Semi));
            Assert.That(pistol.DefaultFireMode, Is.EqualTo(WeaponFireMode.Semi));
            Assert.That(pistol.SupportsAttachment(WeaponAttachmentFlags.Suppressor), Is.True);
            Assert.That(pistol.SupportsAttachment(WeaponAttachmentFlags.Optic), Is.True);
            Assert.That(pistol.SupportsAttachment(WeaponAttachmentFlags.ExtendedMagazine), Is.True);
            Assert.That(pistol.SupportsAttachment(WeaponAttachmentFlags.TacticalLight), Is.True);

            Assert.That(catalog.TryGetWeapon("gun_smg_9mm", out WeaponDefinition smg), Is.True);
            Assert.That(smg.AmmoItemId, Is.EqualTo("ammo_9mm"));
            Assert.That(smg.CooldownSeconds, Is.LessThan(pistol.CooldownSeconds));
            Assert.That(smg.SupportedFireModeFlags, Is.EqualTo(WeaponFireModeFlags.Semi | WeaponFireModeFlags.Burst | WeaponFireModeFlags.FullAuto));
            Assert.That(smg.DefaultFireMode, Is.EqualTo(WeaponFireMode.FullAuto));
            Assert.That(smg.SupportsAttachment(WeaponAttachmentFlags.Suppressor), Is.True);

            Assert.That(catalog.TryGetWeapon("gun_shotgun_12g", out WeaponDefinition shotgun), Is.True);
            Assert.That(shotgun.AmmoItemId, Is.EqualTo("ammo_12g"));
            Assert.That(shotgun.PelletCount, Is.EqualTo(8));
            Assert.That(shotgun.SupportedFireModeFlags, Is.EqualTo(WeaponFireModeFlags.Semi));
            Assert.That(shotgun.DefaultFireMode, Is.EqualTo(WeaponFireMode.Semi));
            Assert.That(shotgun.SupportsAttachment(WeaponAttachmentFlags.Suppressor), Is.False);
            Assert.That(shotgun.SupportsAttachment(WeaponAttachmentFlags.Optic), Is.True);
            Assert.That(shotgun.SupportsAttachment(WeaponAttachmentFlags.ExtendedMagazine), Is.True);
            Assert.That(shotgun.SupportsAttachment(WeaponAttachmentFlags.TacticalLight), Is.True);

            Assert.That(catalog.TryGetWeapon("gun_carbine_556", out WeaponDefinition carbine), Is.True);
            Assert.That(carbine.AmmoItemId, Is.EqualTo("ammo_556"));
            Assert.That(carbine.RangeMeters, Is.GreaterThan(pistol.RangeMeters));
            Assert.That(carbine.SupportedFireModeFlags, Is.EqualTo(WeaponFireModeFlags.Semi | WeaponFireModeFlags.FullAuto));
            Assert.That(carbine.DefaultFireMode, Is.EqualTo(WeaponFireMode.Semi));
            Assert.That(carbine.SupportsAttachment(WeaponAttachmentFlags.Suppressor), Is.True);

            Assert.That(catalog.TryGetWeapon("gun_dmr_sks", out WeaponDefinition sks), Is.True);
            Assert.That(sks.AmmoItemId, Is.EqualTo("ammo_762"));
            Assert.That(sks.RangeMeters, Is.EqualTo(165.0f).Within(0.001f));
            Assert.That(sks.MaxBallisticRangeMeters, Is.EqualTo(420.0f).Within(0.001f));
            Assert.That(sks.MuzzleVelocityMps, Is.EqualTo(760.0f).Within(0.001f));
            Assert.That(sks.SupportsAttachment(WeaponAttachmentFlags.Scope6x), Is.True);
            Assert.That(sks.SupportsAttachment(WeaponAttachmentFlags.Bipod), Is.True);

            Assert.That(catalog.TryGetWeapon("gun_sniper_308", out WeaponDefinition awp), Is.True);
            Assert.That(awp.AmmoItemId, Is.EqualTo("ammo_308"));
            Assert.That(awp.RangeMeters, Is.EqualTo(260.0f).Within(0.001f));
            Assert.That(awp.MaxBallisticRangeMeters, Is.EqualTo(580.0f).Within(0.001f));
            Assert.That(awp.MuzzleVelocityMps, Is.EqualTo(920.0f).Within(0.001f));
            Assert.That(awp.SupportsAttachment(WeaponAttachmentFlags.Scope6x), Is.True);
            Assert.That(awp.SupportsAttachment(WeaponAttachmentFlags.Bipod), Is.True);
        }

        [Test]
        public void WeaponStatsSnapshot_AppliesAttachmentsAndProgressionModifiersDeterministically()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            CrewAndSkillsConfig csCfg = CrewAndSkillsConfig.Default();
            WeaponCatalogConfig catalog = WeaponCatalogConfig.Default();

            var profile = new PlayerProfileState(itemsCfg);
            profile.AddCredits(2000);
            profile.AddXp(csCfg.LevelCurve.GetTotalXpForLevel(15));
            Assert.That(CrewSystem.TryHireRole(profile, "crew_weapons", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_firearms_handling", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_firearms_handling", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_firearms_handling", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_firearms_sightline", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_carbine_556_basics", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_carbine_556_basics", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_carbine_556_basics", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_carbine_556_auto", csCfg).Succeeded, Is.True);
            Assert.That(SkillTreeSystem.TryAllocateSkill(profile, "skill_melee_basics", csCfg).Succeeded, Is.True);
            PlayerProgressionModifiers mods = SkillTreeSystem.ComputeModifiers(profile, csCfg);

            WeaponStatsSnapshot baseCarbine = WeaponStatsSnapshot.FromWeaponCatalog(catalog, "gun_carbine_556", WeaponAttachmentFlags.None);
            WeaponStatsSnapshot moddedCarbine = WeaponStatsSnapshot.FromWeaponCatalog(
                catalog,
                "gun_carbine_556",
                WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.ExtendedMagazine | WeaponAttachmentFlags.TacticalLight,
                mods);

            Assert.That(moddedCarbine.AmmoItemId, Is.EqualTo("ammo_556"));
            Assert.That(moddedCarbine.PelletCount, Is.EqualTo(1));
            Assert.That(moddedCarbine.IsSuppressed, Is.True);
            Assert.That(moddedCarbine.HasOptic, Is.True);
            Assert.That(moddedCarbine.HasExtendedMagazine, Is.True);
            Assert.That(moddedCarbine.HasTacticalLight, Is.True);

            Assert.That(moddedCarbine.Damage, Is.GreaterThan(baseCarbine.Damage));
            Assert.That(moddedCarbine.MagazineCapacity, Is.GreaterThan(baseCarbine.MagazineCapacity));
            Assert.That(moddedCarbine.SpreadHipDegrees, Is.LessThan(baseCarbine.SpreadHipDegrees));
            Assert.That(moddedCarbine.SpreadAdsDegrees, Is.LessThan(baseCarbine.SpreadAdsDegrees));
            Assert.That(moddedCarbine.RecoilScale, Is.LessThan(baseCarbine.RecoilScale));
            Assert.That(moddedCarbine.WeightKg, Is.GreaterThan(baseCarbine.WeightKg));
            Assert.That(moddedCarbine.ArmStaminaCost, Is.LessThan(baseCarbine.ArmStaminaCost));
            Assert.That(moddedCarbine.EffectiveNoiseRadius, Is.EqualTo(baseCarbine.EffectiveNoiseRadius * 0.35f).Within(0.05f));
            Assert.That(moddedCarbine.EffectiveNoiseIntensity, Is.LessThan(baseCarbine.EffectiveNoiseIntensity));
            Assert.That(moddedCarbine.TacticalLightRangeMultiplier, Is.GreaterThan(1.1f));
            Assert.That(moddedCarbine.TacticalLightDrainMultiplier, Is.LessThan(0.95f));

            // Incompatible Suppressor on Shotgun is stripped cleanly in snapshot computation
            WeaponStatsSnapshot shotgunAttempt = WeaponStatsSnapshot.FromWeaponCatalog(
                catalog,
                "gun_shotgun_12g",
                WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic);
            Assert.That(shotgunAttempt.IsSuppressed, Is.False);
            Assert.That(shotgunAttempt.HasOptic, Is.True);
            Assert.That(shotgunAttempt.PelletCount, Is.EqualTo(8));
        }

        [Test]
        public void WeaponModdingService_AttachDetachAndFirearmSwap_AreAtomicAndValidateStashSpace()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig weaponCatalog = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(itemsCfg, CrewAndSkillsConfig.Default(), weaponCatalog);
            PlayerProfileState profile = session.Profile;

            profile.AddToStash("gun_shotgun_12g", 1);
            profile.AddToStash("mod_suppressor", 1);
            profile.AddToStash("mod_red_dot", 1);

            // Attach Suppressor & Red Dot to default Pistol
            WeaponModdingActionResult attachSup = session.TryAttachMod("mod_suppressor");
            Assert.That(attachSup.Succeeded, Is.True);
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(0));
            Assert.That(profile.StashGrid.GetCount("mod_suppressor"), Is.EqualTo(0));
            Assert.That(profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));

            Assert.That(session.TryAttachMod("mod_red_dot").Succeeded, Is.True);
            Assert.That(profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));

            // Duplicate attach fails atomically
            WeaponModdingActionResult dupAttach = session.TryAttachMod("mod_suppressor");
            Assert.That(dupAttach.Succeeded, Is.False);
            Assert.That(dupAttach.FailureReason, Is.EqualTo(WeaponModFailureReason.ModAlreadyAttached));

            // Fill remaining StashGrid cells completely with 1x1 non-stackable items to test atomic failure on swap & detach
            while (profile.TryAddToStashAtomic("mod_tactical_light", 1))
            {
            }
            Assert.That(profile.StashGrid.FreeCells, Is.EqualTo(0));

            // Detaching Optic fails atomically when StashGrid is full
            WeaponModdingActionResult detachFull = session.TryDetachMod(WeaponAttachmentFlags.Optic);
            Assert.That(detachFull.Succeeded, Is.False);
            Assert.That(detachFull.FailureReason, Is.EqualTo(WeaponModFailureReason.StashGridFull));
            Assert.That(profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));

            // Issue #18: Weapon mods stay bound to each weapon instance in StashGrid!
            // Swapping to Shotgun succeeds even when StashGrid is full: Pistol retains Suppressor + Optic in Stash,
            // while Shotgun starts with its own bound attachments (None).
            WeaponModdingActionResult swapToShotgun = session.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_shotgun_12g");
            Assert.That(swapToShotgun.Succeeded, Is.True);
            Assert.That(profile.SelectedFirearmWeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(profile.SelectedAmmoItemId, Is.EqualTo("ammo_12g"));
            Assert.That(profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(profile.GetBoundAttachmentsForWeapon("gun_pistol_9mm"),
                Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(0));

            // Attempting to attach Suppressor directly to Shotgun is still rejected
            Assert.That(profile.TryRemoveFromStash("mod_tactical_light", 1), Is.True);
            profile.AddToStash("mod_suppressor", 1);
            WeaponModdingActionResult incompatAttach = session.TryAttachMod("mod_suppressor");
            Assert.That(incompatAttach.Succeeded, Is.False);
            Assert.That(incompatAttach.FailureReason, Is.EqualTo(WeaponModFailureReason.ModIncompatibleWithWeapon));

            // Switching BACK to Pistol restores its bound Suppressor + Optic cleanly!
            WeaponModdingActionResult swapBackToPistol = session.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_pistol_9mm");
            Assert.That(swapBackToPistol.Succeeded, Is.True);
            Assert.That(profile.EquippedFirearmAttachments,
                Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));

            // Detaching Optic fails while StashGrid is full, then succeeds after freeing 1 cell
            WeaponModdingActionResult detachFull2 = session.TryDetachMod(WeaponAttachmentFlags.Optic);
            Assert.That(detachFull2.Succeeded, Is.False);
            Assert.That(detachFull2.FailureReason, Is.EqualTo(WeaponModFailureReason.StashGridFull));

            Assert.That(profile.TryRemoveFromStash("mod_tactical_light", 1), Is.True);
            WeaponModdingActionResult detachOk = session.TryDetachMod(WeaponAttachmentFlags.Optic);
            Assert.That(detachOk.Succeeded, Is.True);
            Assert.That(profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(profile.Stash.GetCount("mod_red_dot"), Is.EqualTo(1));
        }

        [Test]
        public void RaidLifecycle_CombatUsesEquippedWeaponAndMods_ExtractionKeepsMods_DeathLosesMountedModsButSavesSecureContainer()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig weaponCatalog = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(itemsCfg, CrewAndSkillsConfig.Default(), weaponCatalog);
            PlayerProfileState profile = session.Profile;

            profile.AddToStash("melee_fire_axe", 1);
            profile.AddToStash("gun_smg_9mm", 1);
            profile.AddToStash("mod_suppressor", 1);
            profile.AddToStash("mod_extended_mag", 1);
            profile.AddToStash("mod_tactical_light", 1);

            Assert.That(session.TrySelectWeapon(ActiveWeaponSlot.Melee, "melee_fire_axe").Succeeded, Is.True);
            Assert.That(session.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_smg_9mm").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_suppressor").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_extended_mag").Succeeded, Is.True);

            // Raid 1: Extraction -> mounted mods move into raid and return mounted on Hub profile without duplication
            LoadoutSelection loadout = session.CreateCurrentLoadoutSelection(takeMelee: true, takeFirearm: true, ammoCount: 40, putAntidoteInSecureContainer: false);
            Assert.That(session.TryStartRaid(loadout), Is.True);
            Assert.That(session.CurrentRaid.MeleeWeaponId, Is.EqualTo("melee_fire_axe"));
            Assert.That(session.CurrentRaid.FirearmWeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(session.CurrentRaid.AmmoItemId, Is.EqualTo("ammo_9mm"));
            Assert.That(session.CurrentRaid.FirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.ExtendedMagazine));
            Assert.That(profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));

            // Combat state picks up SMG + Suppressor + ExtendedMag + FireAxe
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(session.CurrentRaid, weaponCatalog: weaponCatalog);
            var bus = new NoiseEventBus();

            AttackAttemptResult axeSwing = combat.TryAttack(SimVector3.Zero, bus);
            Assert.That(axeSwing.Succeeded, Is.True);
            Assert.That(axeSwing.Damage, Is.EqualTo(58));

            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            Assert.That(combat.ActiveFirearmMagazineCapacity, Is.GreaterThan(28)); // 28 + 9 = 37
            combat.Tick(1.0, isMoving: false, wantsSprint: false, SimVector3.Zero, bus);
            AttackAttemptResult smgShot = combat.TryAttack(SimVector3.Zero, bus);
            Assert.That(smgShot.Succeeded, Is.True);
            Assert.That(smgShot.EmittedNoise.RadiusMeters, Is.EqualTo(40.0f * 0.35f).Within(0.05f));

            Assert.That(session.CompleteExtraction(isInfected: false, raidDurationSeconds: 90.0, kills: 2), Is.True);
            Assert.That(session.ReturnToHub(), Is.True);
            Assert.That(profile.Stash.GetCount("gun_smg_9mm"), Is.EqualTo(1));
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(0));
            Assert.That(profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.ExtendedMagazine));

            // Raid 2: Put loose mod_tactical_light into SecureContainer, go into raid with modded SMG, then DIE
            Assert.That(session.TryStartRaid(session.CreateCurrentLoadoutSelection(takeMelee: true, takeFirearm: true, ammoCount: 20, putAntidoteInSecureContainer: false)), Is.True);
            Assert.That(profile.TryRemoveFromStash("mod_tactical_light", 1), Is.True);
            Assert.That(session.CurrentRaid.TryAddInitialSecureItem("mod_tactical_light", 1), Is.True);

            Assert.That(session.CompleteDeath(RaidOutcome.Died, raidDurationSeconds: 45.0, kills: 0), Is.True);
            Assert.That(session.ReturnToHub(), Is.True);

            // Equipped SMG, FireAxe, and mounted Suppressor + ExtendedMag are LOST; loose TacLight in SecureContainer SURVIVES!
            Assert.That(profile.Stash.GetCount("gun_smg_9mm"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("melee_fire_axe"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("mod_extended_mag"), Is.EqualTo(0));
            Assert.That(profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(profile.Stash.GetCount("mod_tactical_light"), Is.EqualTo(1));

            bool lostGun = false;
            bool lostSup = false;
            bool lostExtMag = false;
            for (int i = 0; i < session.LastSummary.LostOnDeath.Count; i++)
            {
                ItemStack lost = session.LastSummary.LostOnDeath[i];
                if (lost.ItemId == "gun_smg_9mm") lostGun = true;
                if (lost.ItemId == "mod_suppressor") lostSup = true;
                if (lost.ItemId == "mod_extended_mag") lostExtMag = true;
            }
            Assert.That(lostGun, Is.True);
            Assert.That(lostSup, Is.True);
            Assert.That(lostExtMag, Is.True);
        }

        [Test]
        public void ProfileSaveSerializer_MigratesV4SaveToV5_AndRoundTripsSelectedWeaponsAndAttachments()
        {
            const string legacyV4DraktonJson = @"{
  ""schemaVersion"": 4,
  ""profileId"": ""drakton"",
  ""displayName"": ""DRAKTON"",
  ""createdUtc"": ""2026-12-15T12:00:00Z"",
  ""lastPlayedUtc"": ""2026-12-16T10:00:00Z"",
  ""credits"": 1800,
  ""xp"": 1250,
  ""raidsCompleted"": 6,
  ""raidsExtracted"": 5,
  ""raidsDied"": 1,
  ""isInfectedInHub"": false,
  ""secureContainerCapacity"": 2,
  ""backpackGridWidth"": 6,
  ""backpackGridHeight"": 5,
  ""secureGridWidth"": 2,
  ""secureGridHeight"": 2,
  ""stashGridWidth"": 10,
  ""stashGridHeight"": 12,
  ""stash"": [
    {""itemId"": ""melee_crowbar"", ""quantity"": 1},
    {""itemId"": ""melee_fire_axe"", ""quantity"": 1},
    {""itemId"": ""gun_pistol_9mm"", ""quantity"": 1},
    {""itemId"": ""gun_carbine_556"", ""quantity"": 1},
    {""itemId"": ""ammo_556"", ""quantity"": 60},
    {""itemId"": ""mod_suppressor"", ""quantity"": 1},
    {""itemId"": ""mod_red_dot"", ""quantity"": 1}
  ],
  ""stashGridPlacements"": [],
  ""lastLoadout"": {
    ""takeMelee"": true,
    ""takeFirearm"": true,
    ""ammoCount"": 24,
    ""putAntidoteInSecureContainer"": true,
    ""bandageCount"": 1,
    ""medkitCount"": 0,
    ""foodCount"": 1,
    ""waterCount"": 1
  },
  ""selectedSectorId"": ""sector_02_altstadt"",
  ""preferredTimeOfDay"": ""LateAutumnDay"",
  ""vehicleUnlocked"": true,
  ""bunkerWorkbenchLevel"": 2,
  ""bunkerMedbayLevel"": 2,
  ""bunkerGarageLevel"": 1,
  ""crewCount"": 2,
  ""traderReputation"": [],
  ""recruitedCrewRoles"": [""crew_weapons""],
  ""isCrewUndersupplied"": false,
  ""skillRanks"": [{""skillId"": ""skill_pistol_control"", ""rank"": 1}]
}";

            Assert.That(ProfileSaveSerializer.TryDeserializeProfile(legacyV4DraktonJson, out ProfileSaveRecord drakton, out string err), Is.True, err);
            Assert.That(drakton.ProfileId, Is.EqualTo("drakton"));
            Assert.That(drakton.LastLoadout.MeleeWeaponId, Is.EqualTo("melee_crowbar"));
            Assert.That(drakton.LastLoadout.FirearmWeaponId, Is.EqualTo("gun_pistol_9mm"));
            Assert.That(drakton.LastLoadout.AmmoItemId, Is.EqualTo("ammo_9mm"));
            Assert.That(drakton.LastLoadout.FirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));

            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            var catalog = new ProfileCatalogState();
            catalog.UpsertProfile(drakton);
            HubRaidSession session = catalog.ApplyProfileToSession(drakton, itemsCfg);

            Assert.That(session.TrySelectWeapon(ActiveWeaponSlot.Melee, "melee_fire_axe").Succeeded, Is.True);
            Assert.That(session.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_carbine_556").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_suppressor").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_red_dot").Succeeded, Is.True);

            CultureInfo prev = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                Assert.That(catalog.UpdateProfileFromSession(
                    drakton.ProfileId,
                    session,
                    new LoadoutSelection(true, true, 30, true, 1, 0, 1, 1),
                    drakton.SelectedSectorId,
                    drakton.PreferredTimeOfDay,
                    new DateTime(2026, 12, 16, 14, 0, 0, DateTimeKind.Utc)), Is.True);

                string jsonA = ProfileSaveSerializer.SerializeCatalog(catalog);
                string jsonB = ProfileSaveSerializer.SerializeCatalog(catalog);
                Assert.That(jsonA, Is.EqualTo(jsonB));

                ProfileCatalogState restored = ProfileSaveSerializer.DeserializeCatalog(jsonA);
                ProfileSaveRecord r = restored.FindById("drakton");
                Assert.That(r, Is.Not.Null);
                Assert.That(r.SchemaVersion, Is.EqualTo(ProfileSaveRecord.CurrentSchemaVersion));
                Assert.That(r.SkillTreeVersion, Is.EqualTo(ProfileSaveRecord.CurrentSkillTreeVersion));
                Assert.That(r.PendingSkillTreeMigrationNotice, Is.True);
                Assert.That(r.SkillRanks.Count, Is.EqualTo(0));
                Assert.That(r.LastLoadout.MeleeWeaponId, Is.EqualTo("melee_fire_axe"));
                Assert.That(r.LastLoadout.FirearmWeaponId, Is.EqualTo("gun_carbine_556"));
                Assert.That(r.LastLoadout.AmmoItemId, Is.EqualTo("ammo_556"));
                Assert.That(r.LastLoadout.FirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));

                HubRaidSession hydrated = restored.ApplyProfileToSession(r, itemsCfg);
                Assert.That(hydrated.Profile.SelectedMeleeWeaponId, Is.EqualTo("melee_fire_axe"));
                Assert.That(hydrated.Profile.SelectedFirearmWeaponId, Is.EqualTo("gun_carbine_556"));
                Assert.That(hydrated.Profile.SelectedAmmoItemId, Is.EqualTo("ammo_556"));
                Assert.That(hydrated.Profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = prev;
            }
        }

        [Test]
        public void ProfileSaveSerializer_V5RoundTrip_PreservesAll12AttachmentFlags()
        {
            WeaponAttachmentFlags[] allFlags = WeaponCatalogConfig.GetSingleFlags();
            Assert.That(allFlags.Length, Is.EqualTo(12));

            for (int i = 0; i < allFlags.Length; i++)
            {
                WeaponAttachmentFlags flag = allFlags[i];
                var record = new ProfileSaveRecord
                {
                    ProfileId = "modflag_" + i,
                    DisplayName = "FlagTest" + i,
                    SchemaVersion = ProfileSaveRecord.CurrentSchemaVersion,
                    CreatedUtc = "2026-12-20T12:00:00Z",
                    LastPlayedUtc = "2026-12-20T12:00:00Z",
                    Credits = 500,
                    Stash = new List<ItemStack> { new ItemStack("gun_sniper_308", 1) },
                    StashGridPlacements = new List<GridPlacementSaveData>
                    {
                        new GridPlacementSaveData("gun_sniper_308", 1, 0, 0, false, flag)
                    },
                    LastLoadout = new LoadoutSelection(
                        takeMelee: true,
                        takeFirearm: true,
                        ammoCount: 5,
                        putAntidoteInSecureContainer: false,
                        bandageCount: 1,
                        medkitCount: 0,
                        foodCount: 1,
                        waterCount: 1,
                        meleeWeaponId: "melee_crowbar",
                        firearmWeaponId: "gun_sniper_308",
                        ammoItemId: "ammo_308",
                        firearmAttachments: flag)
                };

                string json = ProfileSaveSerializer.SerializeProfile(record);
                Assert.That(ProfileSaveSerializer.TryDeserializeProfile(json, out ProfileSaveRecord restored, out string err), Is.True, err);
                Assert.That(restored.LastLoadout.FirearmAttachments, Is.EqualTo(flag), $"Lost flag {flag} in LastLoadout V5 roundtrip.");
                Assert.That(restored.StashGridPlacements.Count, Is.EqualTo(1));
                Assert.That(restored.StashGridPlacements[0].Attachments, Is.EqualTo(flag), $"Lost flag {flag} in StashGridPlacements V5 roundtrip.");
            }
        }
    }
}
