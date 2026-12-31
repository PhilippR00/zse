using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Core.Simulation.Tests
{
    [TestFixture]
    public sealed class HubLoadoutWeaponSlotSwapTests
    {
        private const WeaponAttachmentFlags FullCarbineMods =
            WeaponAttachmentFlags.Suppressor |
            WeaponAttachmentFlags.Scope3x |
            WeaponAttachmentFlags.ExtendedMagazine |
            WeaponAttachmentFlags.TacticalLight |
            WeaponAttachmentFlags.VerticalGrip |
            WeaponAttachmentFlags.TacticalStock;

        private static HubRaidSession CreateCleanHubSession()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(iCfg, weaponCatalog: wCat);
            session.Profile.Stash.Clear();
            session.Profile.StashGrid.Clear();
            session.Profile.ClearSelectedWeaponInSlot(0);
            session.Profile.ClearSelectedWeaponInSlot(1);
            return session;
        }

        private static GridItemPlacement AddSingleStashWeapon(
            PlayerProfileState profile,
            string weaponId,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            var before = new HashSet<string>(profile.StashGrid.Placements.Count, StringComparer.Ordinal);
            for (int i = 0; i < profile.StashGrid.Placements.Count; i++)
            {
                before.Add(profile.StashGrid.Placements[i].InstanceId);
            }

            Assert.That(profile.TryAddToStashAtomic(weaponId, 1, attachments), Is.True);
            for (int i = profile.StashGrid.Placements.Count - 1; i >= 0; i--)
            {
                GridItemPlacement p = profile.StashGrid.Placements[i];
                if (!before.Contains(p.InstanceId) && string.Equals(p.ItemId, weaponId, StringComparison.Ordinal))
                {
                    return p;
                }
            }

            Assert.Fail($"Failed to locate added stash placement for '{weaponId}'.");
            return null;
        }

        private static void SaveAndReload(
            HubRaidSession session,
            out PlayerProfileState reloadedProfile,
            out ProfileSaveRecord savedRecord)
        {
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord rec = catalog.CreateProfile(
                "SlotSwapTester",
                session.Config,
                new DateTime(2026, 12, 31, 16, 0, 0, DateTimeKind.Utc));

            PlayerProfileState p = session.Profile;
            bool take1 = !string.IsNullOrWhiteSpace(p.SelectedSlot1WeaponId);
            bool take2 = !string.IsNullOrWhiteSpace(p.SelectedSlot2WeaponId);
            var loadout = new LoadoutSelection(
                take1,
                p.SelectedSlot1WeaponId,
                p.EquippedSlot1Attachments,
                take2,
                p.SelectedSlot2WeaponId,
                p.EquippedSlot2Attachments,
                ammoCount: 0,
                putAntidoteInSecureContainer: false,
                bandageCount: 0,
                medkitCount: 0,
                foodCount: 0,
                waterCount: 0,
                slot1AmmoItemId: p.SelectedSlot1AmmoItemId,
                slot2AmmoItemId: p.SelectedSlot2AmmoItemId);

            Assert.That(catalog.UpdateProfileFromSession(
                rec.ProfileId,
                session,
                loadout,
                ProfileSaveRecord.DefaultSectorId,
                RaidTimeOfDayPreset.LateAutumnDay,
                new DateTime(2026, 12, 31, 16, 5, 0, DateTimeKind.Utc)), Is.True);

            savedRecord = catalog.ActiveProfile;
            reloadedProfile = new PlayerProfileState(session.Config);
            reloadedProfile.RestoreFromSave(savedRecord);
        }

        [Test]
        public void Issue249_MoveSlot1ToEmptySlot2_WithSecondUnmoddedCopyInStash_MovesExactInstanceAndPreservesSaveLoad()
        {
            HubRaidSession session = CreateCleanHubSession();
            PlayerProfileState profile = session.Profile;

            GridItemPlacement moddedCarbine = AddSingleStashWeapon(profile, "gun_carbine_556", FullCarbineMods);
            GridItemPlacement stockCarbine = AddSingleStashWeapon(profile, "gun_carbine_556", WeaponAttachmentFlags.None);
            Assert.That(profile.Stash.GetCount("gun_carbine_556"), Is.EqualTo(2));

            Assert.That(session.TrySelectWeaponInstanceInSlot(0, moddedCarbine.InstanceId).Succeeded, Is.True);
            Assert.That(profile.SelectedSlot1WeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(profile.SelectedSlot1InstanceId, Is.EqualTo(moddedCarbine.InstanceId));
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(FullCarbineMods));
            Assert.That(profile.SelectedSlot2WeaponId, Is.Empty);

            bool ok = profile.TryMoveOrSwapWeaponSlots(0, 1, out string msgDe, targetSlotActive: false, weaponCatalog: session.WeaponCatalog);

            Assert.That(ok, Is.True, msgDe);
            Assert.That(msgDe, Does.Contain("Slot 2 verschoben"));
            Assert.That(profile.SelectedSlot1WeaponId, Is.Empty);
            Assert.That(profile.SelectedSlot1InstanceId, Is.Empty);
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(profile.SelectedSlot1AmmoItemId, Is.Empty);

            Assert.That(profile.SelectedSlot2WeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(profile.SelectedSlot2InstanceId, Is.EqualTo(moddedCarbine.InstanceId));
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(FullCarbineMods));
            Assert.That(profile.SelectedSlot2AmmoItemId, Is.EqualTo("ammo_556"));

            Assert.That(profile.GetEquippedSlotIndexForStashInstance(moddedCarbine.InstanceId), Is.EqualTo(1));
            Assert.That(profile.GetEquippedSlotIndexForStashInstance(stockCarbine.InstanceId), Is.EqualTo(-1));
            Assert.That(profile.Stash.GetCount("gun_carbine_556"), Is.EqualTo(2));
            Assert.That(profile.StashGrid.Placements.Count, Is.EqualTo(2));
            Assert.That(profile.StashGrid.FindByInstanceId(stockCarbine.InstanceId).Attachments, Is.EqualTo(WeaponAttachmentFlags.None));

            SaveAndReload(session, out PlayerProfileState reloaded, out _);
            Assert.That(reloaded.SelectedSlot1WeaponId, Is.Empty);
            Assert.That(reloaded.SelectedSlot2WeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(reloaded.EquippedSlot2Attachments, Is.EqualTo(FullCarbineMods));
            Assert.That(reloaded.SelectedSlot2AmmoItemId, Is.EqualTo("ammo_556"));
            Assert.That(reloaded.Stash.GetCount("gun_carbine_556"), Is.EqualTo(2));
        }

        [Test]
        public void Issue249_MoveSlot2ToEmptySlot1_WithSecondCopyInStash_MovesExactInstanceAndPreservesSaveLoad()
        {
            HubRaidSession session = CreateCleanHubSession();
            PlayerProfileState profile = session.Profile;

            GridItemPlacement moddedCarbine = AddSingleStashWeapon(profile, "gun_carbine_556", FullCarbineMods);
            GridItemPlacement stockCarbine = AddSingleStashWeapon(profile, "gun_carbine_556", WeaponAttachmentFlags.None);

            Assert.That(session.TrySelectWeaponInstanceInSlot(1, stockCarbine.InstanceId).Succeeded, Is.True);
            Assert.That(profile.SelectedSlot1WeaponId, Is.Empty);
            Assert.That(profile.SelectedSlot2InstanceId, Is.EqualTo(stockCarbine.InstanceId));

            bool ok = profile.TryMoveOrSwapWeaponSlots(1, 0, out string msgDe, targetSlotActive: false, weaponCatalog: session.WeaponCatalog);

            Assert.That(ok, Is.True, msgDe);
            Assert.That(msgDe, Does.Contain("Slot 1 verschoben"));
            Assert.That(profile.SelectedSlot1WeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(profile.SelectedSlot1InstanceId, Is.EqualTo(stockCarbine.InstanceId));
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(profile.SelectedSlot2WeaponId, Is.Empty);
            Assert.That(profile.SelectedSlot2InstanceId, Is.Empty);
            Assert.That(profile.GetEquippedSlotIndexForStashInstance(moddedCarbine.InstanceId), Is.EqualTo(-1));
            Assert.That(profile.Stash.GetCount("gun_carbine_556"), Is.EqualTo(2));

            SaveAndReload(session, out PlayerProfileState reloaded, out _);
            Assert.That(reloaded.SelectedSlot1WeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(reloaded.EquippedSlot1Attachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(reloaded.SelectedSlot2WeaponId, Is.Empty);
            Assert.That(reloaded.Stash.GetCount("gun_carbine_556"), Is.EqualTo(2));
        }

        [Test]
        public void Issue249_SwapSameItemIdDifferentMods_ExchangesExactInstancesAndRoundtripsSave()
        {
            HubRaidSession session = CreateCleanHubSession();
            PlayerProfileState profile = session.Profile;

            GridItemPlacement moddedCarbine = AddSingleStashWeapon(profile, "gun_carbine_556", FullCarbineMods);
            GridItemPlacement stockCarbine = AddSingleStashWeapon(profile, "gun_carbine_556", WeaponAttachmentFlags.None);

            Assert.That(session.TrySelectWeaponInstanceInSlot(0, moddedCarbine.InstanceId).Succeeded, Is.True);
            Assert.That(session.TrySelectWeaponInstanceInSlot(1, stockCarbine.InstanceId).Succeeded, Is.True);

            bool ok = profile.TryMoveOrSwapWeaponSlots(0, 1, out string msgDe, targetSlotActive: true, weaponCatalog: session.WeaponCatalog);
            Assert.That(ok, Is.True, msgDe);
            Assert.That(msgDe, Does.Contain("getauscht"));

            Assert.That(profile.SelectedSlot1InstanceId, Is.EqualTo(stockCarbine.InstanceId));
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(profile.SelectedSlot2InstanceId, Is.EqualTo(moddedCarbine.InstanceId));
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(FullCarbineMods));
            Assert.That(profile.Stash.GetCount("gun_carbine_556"), Is.EqualTo(2));

            SaveAndReload(session, out PlayerProfileState reloaded, out _);
            Assert.That(reloaded.SelectedSlot1WeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(reloaded.EquippedSlot1Attachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(reloaded.SelectedSlot2WeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(reloaded.EquippedSlot2Attachments, Is.EqualTo(FullCarbineMods));
            Assert.That(reloaded.SelectedSlot1InstanceId, Is.Not.EqualTo(reloaded.SelectedSlot2InstanceId));

            // Swap back from Slot 2 to Slot 1
            bool okBack = profile.TryMoveOrSwapWeaponSlots(1, 0, out string msgBack, targetSlotActive: true, weaponCatalog: session.WeaponCatalog);
            Assert.That(okBack, Is.True, msgBack);
            Assert.That(profile.SelectedSlot1InstanceId, Is.EqualTo(moddedCarbine.InstanceId));
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(FullCarbineMods));
            Assert.That(profile.SelectedSlot2InstanceId, Is.EqualTo(stockCarbine.InstanceId));
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(WeaponAttachmentFlags.None));
        }

        [Test]
        public void Issue249_SwapDifferentWeapons_FirearmAndMelee_ExchangesAmmoModsAndInstances()
        {
            HubRaidSession session = CreateCleanHubSession();
            PlayerProfileState profile = session.Profile;

            GridItemPlacement crowbar = AddSingleStashWeapon(profile, "melee_crowbar");
            GridItemPlacement smg = AddSingleStashWeapon(profile, "gun_smg_9mm", WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic);

            Assert.That(session.TrySelectWeaponInstanceInSlot(0, crowbar.InstanceId).Succeeded, Is.True);
            Assert.That(session.TrySelectWeaponInstanceInSlot(1, smg.InstanceId).Succeeded, Is.True);

            bool ok = profile.TryMoveOrSwapWeaponSlots(0, 1, out string msgDe, targetSlotActive: true, weaponCatalog: session.WeaponCatalog);
            Assert.That(ok, Is.True, msgDe);
            Assert.That(msgDe, Does.Contain("getauscht"));

            Assert.That(profile.SelectedSlot1WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(profile.SelectedSlot1InstanceId, Is.EqualTo(smg.InstanceId));
            Assert.That(profile.SelectedSlot1AmmoItemId, Is.EqualTo("ammo_9mm"));
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));

            Assert.That(profile.SelectedSlot2WeaponId, Is.EqualTo("melee_crowbar"));
            Assert.That(profile.SelectedSlot2InstanceId, Is.EqualTo(crowbar.InstanceId));
            Assert.That(profile.SelectedSlot2AmmoItemId, Is.Empty);
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(WeaponAttachmentFlags.None));

            Assert.That(profile.SelectedMeleeWeaponId, Is.EqualTo("melee_crowbar"));
            Assert.That(profile.SelectedFirearmWeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(profile.SelectedAmmoItemId, Is.EqualTo("ammo_9mm"));
            Assert.That(profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));
        }

        [Test]
        public void Issue249_SameSlotNoOp_AndGuardChecks()
        {
            HubRaidSession session = CreateCleanHubSession();
            PlayerProfileState profile = session.Profile;

            GridItemPlacement moddedCarbine = AddSingleStashWeapon(profile, "gun_carbine_556", FullCarbineMods);
            Assert.That(session.TrySelectWeaponInstanceInSlot(0, moddedCarbine.InstanceId).Succeeded, Is.True);

            Assert.That(profile.TryMoveOrSwapWeaponSlots(0, 0, out string noOpMsg, targetSlotActive: true, weaponCatalog: session.WeaponCatalog), Is.True);
            Assert.That(noOpMsg, Is.Empty);
            Assert.That(profile.SelectedSlot1InstanceId, Is.EqualTo(moddedCarbine.InstanceId));
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(FullCarbineMods));
            Assert.That(profile.SelectedSlot2WeaponId, Is.Empty);

            // Empty source slot fails cleanly without altering Slot 1
            Assert.That(profile.TryMoveOrSwapWeaponSlots(1, 0, out _, targetSlotActive: true, weaponCatalog: session.WeaponCatalog), Is.False);
            Assert.That(profile.SelectedSlot1InstanceId, Is.EqualTo(moddedCarbine.InstanceId));

            // Invalid slot indices fail cleanly
            Assert.That(profile.TryMoveOrSwapWeaponSlots(-1, 1, out _, targetSlotActive: true, weaponCatalog: session.WeaponCatalog), Is.False);
            Assert.That(profile.TryMoveOrSwapWeaponSlots(0, 2, out _, targetSlotActive: true, weaponCatalog: session.WeaponCatalog), Is.False);

            // Inactive target flag treats stale target weapon as empty (move without resurrecting stale entry)
            Assert.That(profile.TryMoveOrSwapWeaponSlots(0, 1, out string moveMsg, targetSlotActive: false, weaponCatalog: session.WeaponCatalog), Is.True);
            Assert.That(moveMsg, Does.Contain("Slot 2 verschoben"));
            Assert.That(profile.SelectedSlot1WeaponId, Is.Empty);
            Assert.That(profile.SelectedSlot2InstanceId, Is.EqualTo(moddedCarbine.InstanceId));
        }

        [Test]
        public void Issue249_SingleCopyInStash_StaleDuplicateSlot2Rejected_DoesNotOverwriteSlot1()
        {
            HubRaidSession session = CreateCleanHubSession();
            PlayerProfileState profile = session.Profile;

            GridItemPlacement moddedCarbine = AddSingleStashWeapon(profile, "gun_carbine_556", FullCarbineMods);
            Assert.That(session.TrySelectWeaponInstanceInSlot(0, moddedCarbine.InstanceId).Succeeded, Is.True);
            // Simulate a stale Slot 2 referencing the same weapon ID while stash only owns 1 copy
            profile.SetSelectedWeaponInSlot(1, "gun_carbine_556", "ammo_556");

            bool ok = profile.TryMoveOrSwapWeaponSlots(1, 0, out _, targetSlotActive: true, weaponCatalog: session.WeaponCatalog);
            Assert.That(ok, Is.False);
            Assert.That(profile.SelectedSlot1InstanceId, Is.EqualTo(moddedCarbine.InstanceId));
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(FullCarbineMods));
        }
    }
}
