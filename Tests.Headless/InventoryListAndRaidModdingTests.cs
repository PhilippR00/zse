using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    public sealed class InventoryListAndRaidModdingTests
    {
        [Test]
        public void UnlimitedBackpackList_AcceptsFortyPlusDistinctItems_WithoutCellLimit_AndReindexesDeterministically()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            var bag = InventoryGrid.CreateUnlimitedList();

            Assert.That(bag.StorageMode, Is.EqualTo(InventoryStorageMode.UnlimitedList));
            Assert.That(bag.IsListMode, Is.True);
            Assert.That(bag.IsUnlimitedList, Is.True);
            Assert.That(bag.CanAutoAddBatch(new[]
            {
                new ItemStack("gun_sniper_308", 2),
                new ItemStack("loot_fuel_canister", 4),
                new ItemStack("loot_vehicle_parts", 4)
            }, cfg), Is.True);

            // Add every item from the catalog (40+ distinct items!) plus extra duplicate weapons.
            int expectedEntries = 0;
            foreach (KeyValuePair<string, ItemDefinition> pair in cfg.ItemsById)
            {
                Assert.That(bag.CanAutoAdd(pair.Key, 1, cfg), Is.True);
                Assert.That(bag.TryAutoAdd(pair.Key, 1, cfg), Is.True);
                expectedEntries++;
            }

            Assert.That(expectedEntries, Is.GreaterThanOrEqualTo(40));
            Assert.That(bag.EntryCount, Is.EqualTo(expectedEntries));
            Assert.That(bag.DistinctItemCount, Is.EqualTo(expectedEntries));

            // 2D move / rotate must be disabled in list mode.
            GridItemPlacement first = bag.Placements[0];
            Assert.That(bag.TryMove(first.InstanceId, 0, 5, false, cfg), Is.False);
            Assert.That(bag.TryRotateInPlace(first.InstanceId, cfg), Is.False);

            // Weapons always occupy separate entries even when identical; modded flags stay intact.
            Assert.That(bag.TryAutoAdd("gun_dmr_sks", 1, cfg, WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Scope3x), Is.True);
            Assert.That(bag.TryAutoAdd("gun_dmr_sks", 1, cfg, WeaponAttachmentFlags.None), Is.True);
            Assert.That(bag.GetCount("gun_dmr_sks"), Is.EqualTo(3));

            // Stackable unmodded items stack up to MaxStack without adding new entries.
            int entriesBeforeAmmo = bag.EntryCount;
            Assert.That(bag.TryAutoAdd("ammo_9mm", 20, cfg), Is.True);
            Assert.That(bag.EntryCount, Is.EqualTo(entriesBeforeAmmo));
            Assert.That(bag.GetCount("ammo_9mm"), Is.EqualTo(21));

            // Overflow past MaxStack (60) appends a new entry.
            Assert.That(bag.TryAutoAdd("ammo_9mm", 50, cfg), Is.True);
            Assert.That(bag.EntryCount, Is.EqualTo(entriesBeforeAmmo + 1));
            Assert.That(bag.GetCount("ammo_9mm"), Is.EqualTo(71));

            // Split works cleanly in unlimited list mode.
            GridItemPlacement ammoStack = FindFirst(bag, "ammo_9mm");
            Assert.That(ammoStack, Is.Not.Null);
            Assert.That(bag.TrySplitStack(ammoStack.InstanceId, cfg, out GridItemPlacement split, explicitSplitQuantity: 10), Is.True);
            Assert.That(split, Is.Not.Null);
            Assert.That(split.Quantity, Is.EqualTo(10));
            Assert.That(ammoStack.Quantity, Is.EqualTo(50));

            // Remove an item and verify deterministic X=0, Y=i, IsRotated=false re-indexing and mod preservation.
            Assert.That(bag.TryRemoveInstance(bag.Placements[2].InstanceId, bag.Placements[2].Quantity, out _), Is.True);
            List<GridPlacementSaveData> exported = bag.ExportPlacements();
            Assert.That(exported.Count, Is.EqualTo(bag.EntryCount));
            bool foundModdedSks = false;
            for (int i = 0; i < exported.Count; i++)
            {
                Assert.That(exported[i].X, Is.EqualTo(0));
                Assert.That(exported[i].Y, Is.EqualTo(i));
                Assert.That(exported[i].IsRotated, Is.False);
                if (exported[i].ItemId == "gun_dmr_sks" &&
                    exported[i].Attachments == (WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Scope3x))
                {
                    foundModdedSks = true;
                }
            }

            Assert.That(foundModdedSks, Is.True);
        }

        [Test]
        public void SoftEncumbrance_LightHeavyOverweight_RespectsCarryWeightBonusSkill()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            CrewAndSkillsConfig csCfg = CrewAndSkillsConfig.Default();
            SurvivalConfig sCfg = SurvivalConfig.Default();
            var session = new HubRaidSession(cfg, csCfg);
            var survival = new PlayerSurvivalState(sCfg);

            // Level up enough to invest 4 ranks of skill_strength_carry (+10.0 kg bonus).
            Assert.That(session.Profile.GetSkillRank("skill_strength_carry"), Is.EqualTo(0));
            session.Profile.SetSkillRank("skill_strength_carry", 4);
            PlayerProgressionModifiers mods = session.ComputeProgressionModifiers();
            Assert.That(mods.CarryWeightBonusKg, Is.EqualTo(10.0f).Within(0.01f));

            Assert.That(session.TryStartRaid(new LoadoutSelection(false, false, 0, false, 0, 0, 0, 0)), Is.True);
            // Base gear weight: 4.2 kg -> Light
            survival.UpdateCarryWeight(session.CurrentRaid.ComputeTotalCarriedWeightKg(cfg, session.WeaponCatalog));
            Assert.That(survival.WeightLevel, Is.EqualTo(EncumbranceLevel.Light));

            // Heavy without skill: 18 kg -> Heavy; with +10 kg bonus: still Light!
            survival.UpdateCarryWeight(18.5f);
            Assert.That(survival.WeightLevel, Is.EqualTo(EncumbranceLevel.Heavy));
            survival.ApplyProgressionModifiers(mods);
            survival.UpdateCarryWeight(18.5f);
            Assert.That(survival.WeightLevel, Is.EqualTo(EncumbranceLevel.Light));
            Assert.That(survival.CurrentMoveSpeedMultiplier, Is.EqualTo(1.0f).Within(0.001f));

            // 29 kg with +10 kg bonus (Heavy threshold = 28 kg, Overweight = 38 kg) -> Heavy!
            survival.UpdateCarryWeight(29.0f);
            Assert.That(survival.WeightLevel, Is.EqualTo(EncumbranceLevel.Heavy));

            // 39 kg with +10 kg bonus -> Overweight (no hard pickup block!)
            for (int i = 0; i < 12; i++)
            {
                Assert.That(session.TryAddRaidLoot("loot_fuel_canister", 1, preferSecureContainer: false), Is.True);
            }

            float realWeight = session.CurrentRaid.ComputeTotalCarriedWeightKg(cfg, session.WeaponCatalog);
            Assert.That(realWeight, Is.GreaterThan(38.0f));
            survival.UpdateCarryWeight(realWeight);
            Assert.That(survival.WeightLevel, Is.EqualTo(EncumbranceLevel.Overweight));
            Assert.That(survival.CurrentSprintStaminaMultiplier, Is.GreaterThan(1.5f));
            Assert.That(survival.CurrentMoveSpeedMultiplier, Is.LessThan(1.0f));
        }

        [Test]
        public void SecureContainer_FixedThreeEntries_AllowsLargeWeapons_BlocksFourthAndRaidOnly_AndKeepsAmmoIsolated()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            Assert.That(cfg.SecureContainerCapacity, Is.EqualTo(3));

            Assert.That(cfg.TryGetItem("gun_sniper_308", out ItemDefinition awpDef), Is.True);
            Assert.That(StackTransferRules.FitsSecureContainer(awpDef), Is.True);
            Assert.That(cfg.TryGetItem("key_raider_outpost", out ItemDefinition keyDef), Is.True);
            Assert.That(StackTransferRules.FitsSecureContainer(keyDef), Is.False);

            var session = new HubRaidSession(cfg);
            Assert.That(session.TryStartRaid(new LoadoutSelection(false, true, 0, false, 0, 0, 0, 0)), Is.True);
            ActiveRaidLoadout raid = session.CurrentRaid;
            Assert.That(raid.SecureGrid.StorageMode, Is.EqualTo(InventoryStorageMode.FixedEntryList));
            Assert.That(raid.SecureGrid.MaxEntries, Is.EqualTo(3));

            // Raid-only key blocked from Secure Container everywhere
            Assert.That(raid.TryAddInitialSecureItem("key_raider_outpost", 1), Is.False);
            Assert.That(raid.TryAddFoundLoot("key_raider_outpost", 1, preferSecureContainer: true), Is.True);
            Assert.That(raid.SecureGrid.GetCount("key_raider_outpost"), Is.EqualTo(0));
            Assert.That(raid.BackpackGrid.GetCount("key_raider_outpost"), Is.EqualTo(1));
            GridItemPlacement keyInBag = FindFirst(raid.BackpackGrid, "key_raider_outpost");
            Assert.That(raid.TryTransferBetweenGrids(keyInBag.InstanceId, fromSecureContainer: false), Is.False);
            Assert.That(session.Profile.CanLoadoutSecureAccept("key_raider_outpost"), Is.False);

            // 2 identical firearms occupy 2 entries, 1 ammo stack occupies entry 3 (large .308 AWP is allowed!)
            Assert.That(raid.TryAddInitialSecureItem("gun_sniper_308", 1), Is.True);
            Assert.That(raid.TryAddInitialSecureItem("gun_sniper_308", 1), Is.True);
            Assert.That(raid.TryAddInitialSecureItem("ammo_9mm", 20), Is.True);
            Assert.That(raid.SecureGrid.EntryCount, Is.EqualTo(3));
            Assert.That(raid.SecureGrid.FreeEntries, Is.EqualTo(0));

            // Topping up an existing incomplete stack up to MaxStack (60) succeeds without a new entry!
            Assert.That(raid.SecureGrid.CanAutoAdd("ammo_9mm", 40, cfg), Is.True);
            Assert.That(raid.SecureGrid.CanAutoAdd("ammo_9mm", 41, cfg), Is.False);
            Assert.That(raid.TryAddInitialSecureItem("ammo_9mm", 40), Is.True);
            Assert.That(raid.SecureGrid.EntryCount, Is.EqualTo(3));
            Assert.That(raid.SecureGrid.GetCount("ammo_9mm"), Is.EqualTo(60));

            // 4th entry rejected atomically (CanAutoAddBatch & TryAddInitialSecureItem & TrySplitStack)
            Assert.That(raid.TryAddInitialSecureItem("med_antidote", 1), Is.False);
            Assert.That(raid.SecureGrid.CanAutoAddBatch(new[] { new ItemStack("med_antidote", 1) }, cfg), Is.False);
            GridItemPlacement secureAmmo = FindFirst(raid.SecureGrid, "ammo_9mm");
            Assert.That(raid.SecureGrid.TrySplitStack(secureAmmo.InstanceId, cfg, out _), Is.False);
            Assert.That(raid.SecureGrid.GetCount("med_antidote"), Is.EqualTo(0));

            // Issue #52: Ammo in Secure Container never counts as active firearm reserve
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(raid, "ammo_9mm", session.WeaponCatalog);
            Assert.That(raid.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(0));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(0));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(0));
            Assert.That(combat.TryStartReload(), Is.False);
        }

        [Test]
        public void SaveMigration_V7ToV8_UpgradesSecureCapacity_AndMovesOverflowAndRaidOnlyToBackpackLosslessly()
        {
            const string v7Json = @"{
  ""schemaVersion"": 7,
  ""profileId"": ""mig_v7_inv"",
  ""displayName"": ""MIG_V7"",
  ""createdUtc"": ""2026-12-01T10:00:00Z"",
  ""lastPlayedUtc"": ""2026-12-23T10:00:00Z"",
  ""credits"": 500,
  ""xp"": 300,
  ""raidsCompleted"": 2,
  ""raidsExtracted"": 2,
  ""raidsDied"": 0,
  ""isInfectedInHub"": false,
  ""secureContainerCapacity"": 2,
  ""backpackGridWidth"": 6,
  ""backpackGridHeight"": 5,
  ""secureGridWidth"": 2,
  ""secureGridHeight"": 2,
  ""stashGridWidth"": 10,
  ""stashGridHeight"": 12,
  ""stash"": [],
  ""stashGridPlacements"": [],
  ""loadoutBackpackPlacements"": [
    {""itemId"": ""gun_dmr_sks"", ""quantity"": 1, ""x"": 2, ""y"": 1, ""rotated"": true, ""attachments"": 5}
  ],
  ""loadoutSecurePlacements"": [
    {""itemId"": ""med_antidote"", ""quantity"": 1, ""x"": 0, ""y"": 0, ""rotated"": false},
    {""itemId"": ""key_raider_outpost"", ""quantity"": 1, ""x"": 1, ""y"": 0, ""rotated"": false},
    {""itemId"": ""med_bandage"", ""quantity"": 2, ""x"": 0, ""y"": 1, ""rotated"": false},
    {""itemId"": ""loot_canned_food"", ""quantity"": 1, ""x"": 1, ""y"": 1, ""rotated"": false},
    {""itemId"": ""gun_pistol_9mm"", ""quantity"": 1, ""x"": 0, ""y"": 0, ""rotated"": false, ""attachments"": 3}
  ],
  ""lastLoadout"": {
    ""takeMelee"": false,
    ""takeFirearm"": false,
    ""ammoCount"": 0,
    ""putAntidoteInSecureContainer"": false,
    ""bandageCount"": 0,
    ""medkitCount"": 0,
    ""foodCount"": 0,
    ""waterCount"": 0,
    ""meleeWeaponId"": """",
    ""firearmWeaponId"": """",
    ""ammoItemId"": ""ammo_9mm"",
    ""firearmAttachments"": 0
  }
}";

            Assert.That(ProfileSaveSerializer.TryDeserializeProfile(v7Json, out ProfileSaveRecord parsed, out string err), Is.True, err);
            Assert.That(parsed.SecureContainerCapacity, Is.EqualTo(3));

            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            var profile = new PlayerProfileState(cfg);
            profile.RestoreFromSave(parsed);

            Assert.That(profile.SecureContainerCapacity, Is.EqualTo(3));
            Assert.That(profile.LoadoutSecureGrid.MaxEntries, Is.EqualTo(3));
            Assert.That(profile.LoadoutSecureGrid.EntryCount, Is.EqualTo(3));
            Assert.That(profile.LoadoutSecureGrid.GetCount("key_raider_outpost"), Is.EqualTo(0));
            Assert.That(profile.LoadoutSecureGrid.GetCount("med_antidote"), Is.EqualTo(1));
            Assert.That(profile.LoadoutSecureGrid.GetCount("med_bandage"), Is.EqualTo(2));
            Assert.That(profile.LoadoutSecureGrid.GetCount("loot_canned_food"), Is.EqualTo(1));

            // Overflow pistol (with attachments 3) + raid-only key + existing modded SKS (with attachments 5) all survive in backpack!
            Assert.That(profile.LoadoutBackpackGrid.GetCount("key_raider_outpost"), Is.EqualTo(1));
            GridItemPlacement sks = FindFirst(profile.LoadoutBackpackGrid, "gun_dmr_sks");
            Assert.That(sks, Is.Not.Null);
            Assert.That(sks.X, Is.EqualTo(0));
            Assert.That(sks.IsRotated, Is.False);
            Assert.That(sks.Attachments, Is.EqualTo((WeaponAttachmentFlags)5));

            GridItemPlacement pistol = FindFirst(profile.LoadoutBackpackGrid, "gun_pistol_9mm");
            Assert.That(pistol, Is.Not.Null);
            Assert.That(pistol.Attachments, Is.EqualTo((WeaponAttachmentFlags)3));

            // Direct RestoreFromSave with SchemaVersion = 7 & SecureContainerCapacity = 2 also upgrades to 3.
            var directRecord = new ProfileSaveRecord { ProfileId = "direct_v7", SchemaVersion = 7, SecureContainerCapacity = 2 };
            var directProfile = new PlayerProfileState(cfg);
            directProfile.RestoreFromSave(directRecord);
            Assert.That(directProfile.SecureContainerCapacity, Is.EqualTo(3));
            Assert.That(directProfile.LoadoutSecureGrid.MaxEntries, Is.EqualTo(3));

            // Re-saving stamps SchemaVersion = 8 and secureContainerCapacity = 3.
            var catalog = new ProfileCatalogState();
            catalog.UpsertProfile(parsed);
            var session = new HubRaidSession(cfg);
            session.LoadProfileState(parsed);
            Assert.That(catalog.UpdateProfileFromSession(
                parsed.ProfileId,
                session,
                parsed.LastLoadout,
                parsed.SelectedSectorId,
                parsed.PreferredTimeOfDay,
                new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc)), Is.True);
            string v8Json = ProfileSaveSerializer.SerializeProfile(catalog.FindById(parsed.ProfileId));
            Assert.That(v8Json, Does.Contain("\"schemaVersion\": 8"));
            Assert.That(v8Json, Does.Contain("\"secureContainerCapacity\": 3"));
        }

        [Test]
        public void InRaidModding_ActiveBackpackSecure_SlotSwapDetachAmmoOverflowAndGuards()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            SurvivalConfig sCfg = SurvivalConfig.Default();
            var session = new HubRaidSession(cfg, weaponCatalog: wCat);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            var survival = new PlayerSurvivalState(sCfg);

            Assert.That(session.TryStartRaid(new LoadoutSelection(true, true, 30, false, 1, 0, 0, 0)), Is.True);
            ActiveRaidLoadout raid = session.CurrentRaid;
            combat.ResetFromRaidLoadout(raid, raid.AmmoItemId, wCat);
            survival.UpdateCarryWeight(raid.ComputeTotalCarriedWeightKg(cfg, wCat));

            // Add mods (some in backpack, one in secure) + spare weapons in backpack & secure
            Assert.That(raid.TryAddFoundLoot("mod_suppressor", 1, preferSecureContainer: false), Is.True);
            Assert.That(raid.TryAddFoundLoot("mod_muzzle_brake", 1, preferSecureContainer: false), Is.True);
            Assert.That(raid.TryAddFoundLoot("mod_extended_mag", 1, preferSecureContainer: true), Is.True);
            Assert.That(raid.TryAddFoundLoot("mod_scope_6x", 1, preferSecureContainer: false), Is.True);
            Assert.That(raid.TryAddFoundLoot("gun_dmr_sks", 1, preferSecureContainer: false), Is.True);
            Assert.That(raid.TryAddFoundLoot("gun_carbine_556", 1, preferSecureContainer: true), Is.True);
            Assert.That(raid.TryAddFoundLoot("mod_red_dot", 1, preferSecureContainer: false), Is.True);
            Assert.That(raid.TryAddFoundLoot("mod_bipod", 1, preferSecureContainer: false), Is.True);

            // Dead/downed guard blocks all targets
            RaidWeaponModdingActionResult downedBlocked = session.TryAttachModInRaid(
                RaidModWeaponTarget.EquippedFirearm, null, "mod_suppressor", combat, survival, isDownedOrDead: true);
            Assert.That(downedBlocked.Succeeded, Is.False);
            Assert.That(downedBlocked.FailureReason, Is.EqualTo(WeaponModFailureReason.BlockedWhileDeadOrDowned));

            // Incompatible mod rejected
            RaidWeaponModdingActionResult incompat = session.TryAttachModInRaid(
                RaidModWeaponTarget.EquippedFirearm, null, "mod_scope_6x", combat, survival);
            Assert.That(incompat.Succeeded, Is.False);
            Assert.That(incompat.FailureReason, Is.EqualTo(WeaponModFailureReason.ModIncompatibleWithWeapon));

            // Timed-use guard blocks EquippedFirearm, allows BackpackItem / SecureItem
            Assert.That(survival.TryUseItem(session, combat, new InfectionState(InfectionConfig.Default()), "med_bandage").StartedTimedUse, Is.False);
            combat.ApplyDamage(10);
            survival.InflictBleeding(1);
            Assert.That(survival.TryUseItem(session, combat, new InfectionState(InfectionConfig.Default()), "med_bandage").StartedTimedUse, Is.True);
            RaidWeaponModdingActionResult usingBlocked = session.TryAttachModInRaid(
                RaidModWeaponTarget.EquippedFirearm, null, "mod_suppressor", combat, survival);
            Assert.That(usingBlocked.Succeeded, Is.False);
            Assert.That(usingBlocked.FailureReason, Is.EqualTo(WeaponModFailureReason.BlockedWhileUsingItem));

            // Modding a Backpack weapon works even while IsUsingItem is true
            GridItemPlacement bpSks = FindFirst(raid.BackpackGrid, "gun_dmr_sks");
            RaidWeaponModdingActionResult sksMod = session.TryAttachModInRaid(
                RaidModWeaponTarget.BackpackItem, bpSks.InstanceId, "mod_bipod", combat, survival);
            Assert.That(sksMod.Succeeded, Is.True);
            Assert.That(bpSks.Attachments, Is.EqualTo(WeaponAttachmentFlags.Bipod));
            Assert.That(sksMod.AffectedActiveFirearm, Is.False);

            // Modding a Secure weapon works too
            GridItemPlacement secCarbine = FindFirst(raid.SecureGrid, "gun_carbine_556");
            RaidWeaponModdingActionResult carbineMod = session.TryAttachModInRaid(
                RaidModWeaponTarget.SecureItem, secCarbine.InstanceId, "mod_red_dot", combat, survival);
            Assert.That(carbineMod.Succeeded, Is.True);
            Assert.That(secCarbine.Attachments, Is.EqualTo(WeaponAttachmentFlags.Optic));

            survival.CancelActiveItemUse();

            // Attach suppressor while reloading -> mag unchanged so reload is NOT cancelled
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            var noise = new NoiseEventBus();
            Assert.That(combat.TryAttack(SimVector3.Zero, noise).Succeeded, Is.True);
            raid.SyncAmmoCount(combat.ActiveAmmoItemId, combat.TotalAmmo);
            Assert.That(combat.TryStartReload(), Is.True);
            RaidWeaponModdingActionResult attachSupp = session.TryAttachModInRaid(
                RaidModWeaponTarget.EquippedFirearm, null, "mod_suppressor", combat, survival);
            Assert.That(attachSupp.Succeeded, Is.True);
            Assert.That(attachSupp.ReloadCancelled, Is.False);
            Assert.That(combat.IsReloading, Is.True);

            // Slot-swap suppressor -> muzzle brake returns suppressor to BackpackGrid
            RaidWeaponModdingActionResult swapMuzzle = session.TryAttachModInRaid(
                RaidModWeaponTarget.EquippedFirearm, null, "mod_muzzle_brake", combat, survival);
            Assert.That(swapMuzzle.Succeeded, Is.True);
            Assert.That(swapMuzzle.AttachmentsAfter, Is.EqualTo(WeaponAttachmentFlags.MuzzleBrake));
            Assert.That(swapMuzzle.ReturnedModItemIds, Does.Contain("mod_suppressor"));
            Assert.That(raid.BackpackGrid.GetCount("mod_suppressor"), Is.EqualTo(1));

            // Attach extended mag (fallback from Secure Container) while reloading -> cancels reload & raises mag cap to 16
            RaidWeaponModdingActionResult attachExt = session.TryAttachModInRaid(
                RaidModWeaponTarget.EquippedFirearm, null, "mod_extended_mag", combat, survival);
            Assert.That(attachExt.Succeeded, Is.True);
            Assert.That(attachExt.ReloadCancelled, Is.True);
            Assert.That(combat.IsReloading, Is.False);
            Assert.That(raid.SecureGrid.GetCount("mod_extended_mag"), Is.EqualTo(0));
            Assert.That(combat.ActiveFirearmMagazineCapacity, Is.EqualTo(16));

            // Reload full extended magazine (16/16, 13 in reserve -> 29 total in backpack)
            Assert.That(combat.TryStartReload(), Is.True);
            combat.Tick(3.0, false, false, SimVector3.Zero, noise);
            Assert.That(combat.IsReloading, Is.False);
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(16));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(13));
            raid.SyncAmmoCount("ammo_9mm", combat.TotalAmmo);

            // Detach extended mag -> returns mod to Backpack, overflows 4 rounds losslessly into reserve/backpack!
            float weightBeforeDetach = survival.CurrentCarryWeightKg;
            RaidWeaponModdingActionResult detachExt = session.TryDetachModInRaid(
                RaidModWeaponTarget.EquippedFirearm, null, WeaponAttachmentFlags.ExtendedMagazine, combat, survival);
            Assert.That(detachExt.Succeeded, Is.True);
            Assert.That(detachExt.MagOverflowRounds, Is.EqualTo(4));
            Assert.That(combat.ActiveFirearmMagazineCapacity, Is.EqualTo(12));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(12));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(17));
            Assert.That(raid.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(29));
            Assert.That(raid.BackpackGrid.GetCount("mod_extended_mag"), Is.EqualTo(1));
            Assert.That(survival.CurrentCarryWeightKg, Is.EqualTo(raid.ComputeTotalCarriedWeightKg(cfg, wCat)).Within(0.001f));
            Assert.That(weightBeforeDetach, Is.EqualTo(survival.CurrentCarryWeightKg).Within(0.001f));

            // Hardcore death: modded Backpack SKS & equipped pistol are lost; modded Secure Carbine (Optic) survives into Stash!
            Assert.That(session.CompleteDeath(RaidOutcome.Died, 120.0, 2), Is.True);
            Assert.That(session.Profile.StashGrid.GetCount("gun_carbine_556"), Is.EqualTo(1));
            GridItemPlacement savedCarbine = session.Profile.StashGrid.FindWeaponPlacement("gun_carbine_556");
            Assert.That(savedCarbine, Is.Not.Null);
            Assert.That(savedCarbine.Attachments, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(session.Profile.StashGrid.GetCount("gun_dmr_sks"), Is.EqualTo(0));
            Assert.That(session.Profile.StashGrid.GetCount("mod_bipod"), Is.EqualTo(0));
        }

        [Test]
        public void InRaidModding_ExtractionPersistsModsOnAllWeapons()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(cfg, weaponCatalog: wCat);
            Assert.That(session.TryStartRaid(new LoadoutSelection(false, true, 0, false, 0, 0, 0, 0)), Is.True);
            ActiveRaidLoadout raid = session.CurrentRaid;
            Assert.That(raid.TryAddFoundLoot("mod_suppressor", 1, false), Is.True);
            Assert.That(raid.TryAddFoundLoot("gun_dmr_sks", 1, false), Is.True);
            Assert.That(raid.TryAddFoundLoot("mod_scope_3x", 1, false), Is.True);

            Assert.That(session.TryAttachModInRaid(RaidModWeaponTarget.EquippedFirearm, null, "mod_suppressor").Succeeded, Is.True);
            GridItemPlacement bpSks = FindFirst(raid.BackpackGrid, "gun_dmr_sks");
            Assert.That(session.TryAttachModInRaid(RaidModWeaponTarget.BackpackItem, bpSks.InstanceId, "mod_scope_3x").Succeeded, Is.True);

            Assert.That(session.CompleteExtraction(false, 90.0, 1), Is.True);
            GridItemPlacement extSks = session.Profile.StashGrid.FindWeaponPlacement("gun_dmr_sks");
            Assert.That(extSks, Is.Not.Null);
            Assert.That(extSks.Attachments, Is.EqualTo(WeaponAttachmentFlags.Scope3x));
            Assert.That(session.Profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
        }

        [Test]
        public void CoopHostValidation_SanitizesIncompatibleAndDuplicateSlotMods_AndClampsMagOverflow()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var coop = new CoopRaidParticipantSystem(itemsConfig: cfg);
            var loadout = new ActiveRaidLoadout("melee_crowbar", "gun_pistol_9mm", 3, cfg, ammoItemId: "ammo_9mm", firearmAttachments: WeaponAttachmentFlags.ExtendedMagazine);
            Assert.That(loadout.TryAddInitialBackpackItem("ammo_9mm", 20), Is.True);

            CoopRaidParticipantState p = coop.RegisterParticipant(
                clientId: 7,
                displayName: "Mate",
                loadout: loadout,
                ammoInMag: 16,
                ammoReserve: 4,
                weaponCatalog: wCat);
            Assert.That(p, Is.Not.Null);

            // Request includes incompatible Scope6x + VerticalGrip, plus conflicting Muzzle (Suppressor|MuzzleBrake) and Magazine (Extended|Quick)
            WeaponAttachmentFlags malicious =
                WeaponAttachmentFlags.Scope6x |
                WeaponAttachmentFlags.VerticalGrip |
                WeaponAttachmentFlags.Suppressor |
                WeaponAttachmentFlags.MuzzleBrake |
                WeaponAttachmentFlags.ExtendedMagazine |
                WeaponAttachmentFlags.QuickMag;

            Assert.That(coop.TryApplyClientFirearmAttachmentsUpdate(
                7,
                malicious,
                reportedBackpackAmmoTotal: 20,
                weaponCatalog: wCat,
                out WeaponAttachmentFlags validated,
                out int newMagCap,
                out int newAmmoInMag,
                out int newAmmoReserve), Is.True);

            Assert.That((validated & WeaponAttachmentFlags.Scope6x) == 0, Is.True);
            Assert.That((validated & WeaponAttachmentFlags.VerticalGrip) == 0, Is.True);
            Assert.That(CountBits(validated & WeaponAttachmentFlags.MuzzleSlotMask), Is.EqualTo(1));
            Assert.That(CountBits(validated & WeaponAttachmentFlags.MagazineSlotMask), Is.EqualTo(1));
            Assert.That(p.ActiveAttachments, Is.EqualTo(validated));
            Assert.That(p.Loadout.FirearmAttachments, Is.EqualTo(validated));

            // Detaching magazine mod clamps 16 -> 12 and returns 4 overflow rounds to reserve losslessly
            Assert.That(coop.TryApplyClientFirearmAttachmentsUpdate(
                7,
                WeaponAttachmentFlags.Suppressor,
                reportedBackpackAmmoTotal: 20,
                weaponCatalog: wCat,
                out WeaponAttachmentFlags validated2,
                out newMagCap,
                out newAmmoInMag,
                out newAmmoReserve), Is.True);
            Assert.That(validated2, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(newMagCap, Is.EqualTo(12));
            Assert.That(newAmmoInMag, Is.EqualTo(12));
            Assert.That(newAmmoReserve, Is.EqualTo(8));
            Assert.That(p.Loadout.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(20));

            // Dead participant is rejected
            Assert.That(coop.MarkDead(7), Is.True);
            Assert.That(coop.TryApplyClientFirearmAttachmentsUpdate(7, WeaponAttachmentFlags.None, 0, wCat, out _, out _, out _, out _), Is.False);
        }

        private static GridItemPlacement FindFirst(InventoryGrid grid, string itemId)
        {
            for (int i = 0; i < grid.Placements.Count; i++)
            {
                if (string.Equals(grid.Placements[i].ItemId, itemId, StringComparison.Ordinal))
                {
                    return grid.Placements[i];
                }
            }

            return null;
        }

        private static int CountBits(WeaponAttachmentFlags flags)
        {
            int v = (int)flags;
            int count = 0;
            while (v != 0)
            {
                count += v & 1;
                v >>= 1;
            }

            return count;
        }
    }
}
