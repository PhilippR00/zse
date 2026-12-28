using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Core.Simulation.Tests
{
    [TestFixture]
    public sealed class HubWeaponModdingInstanceTests
    {
        private static HubRaidSession CreateCleanHubSession()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(cfg, weaponCatalog: wCat);
            session.Profile.Stash.Clear();
            session.Profile.StashGrid.Clear();
            session.Profile.LoadoutBackpackGrid.Clear();
            session.Profile.LoadoutSecureGrid.Clear();
            session.Profile.ClearSelectedWeaponInSlot(0);
            session.Profile.ClearSelectedWeaponInSlot(1);
            return session;
        }

        private static GridItemPlacement AddSingleStashItem(PlayerProfileState profile, string itemId, WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < profile.StashGrid.Placements.Count; i++)
            {
                seen.Add(profile.StashGrid.Placements[i].InstanceId);
            }

            profile.AddToStash(itemId, 1, attachments);

            for (int i = profile.StashGrid.Placements.Count - 1; i >= 0; i--)
            {
                GridItemPlacement p = profile.StashGrid.Placements[i];
                if (!seen.Contains(p.InstanceId) && string.Equals(p.ItemId, itemId, StringComparison.Ordinal))
                {
                    return p;
                }
            }

            Assert.Fail($"Failed to locate newly added stash placement for '{itemId}'.");
            return null;
        }

        [Test]
        public void HubInstanceModding_EquippedSlots_SyncsAttachmentsAndHandlesSwapDetachAndDetachAll()
        {
            HubRaidSession session = CreateCleanHubSession();
            PlayerProfileState profile = session.Profile;

            GridItemPlacement slot1Sks = AddSingleStashItem(profile, "gun_dmr_sks");
            GridItemPlacement slot2Pistol = AddSingleStashItem(profile, "gun_pistol_9mm");
            profile.AddToStash("mod_suppressor", 2);
            profile.AddToStash("mod_red_dot", 2);
            profile.AddToStash("mod_scope_3x", 1);
            profile.AddToStash("mod_tactical_light", 1);

            Assert.That(session.TrySelectWeaponInstanceInSlot(0, slot1Sks.InstanceId).Succeeded, Is.True);
            Assert.That(session.TrySelectWeaponInstanceInSlot(1, slot2Pistol.InstanceId).Succeeded, Is.True);

            HubWeaponTarget target1 = HubWeaponTarget.ForStash(slot1Sks.InstanceId);
            HubWeaponTarget target2 = HubWeaponTarget.ForStash(slot2Pistol.InstanceId);

            // Attach on Slot 1 & Slot 2 -> EquippedSlotXAttachments stay synced.
            WeaponModdingActionResult attachS1Sup = session.TryAttachModToInstance(target1, "mod_suppressor");
            Assert.That(attachS1Sup.Succeeded, Is.True, attachS1Sup.MessageDe);
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(slot1Sks.Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));

            WeaponModdingActionResult attachS1Optic = session.TryAttachModToInstance(target1, "mod_red_dot");
            Assert.That(attachS1Optic.Succeeded, Is.True, attachS1Optic.MessageDe);
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));

            // Swap Optic -> Scope3x on Slot 1 -> old mod returns to Stash atomically.
            int redDotBeforeSwap = profile.Stash.GetCount("mod_red_dot");
            WeaponModdingActionResult swapScope = session.TryAttachModToInstance(target1, "mod_scope_3x");
            Assert.That(swapScope.Succeeded, Is.True, swapScope.MessageDe);
            Assert.That(swapScope.ReturnedModItemIds, Has.Member("mod_red_dot"));
            Assert.That(profile.Stash.GetCount("mod_red_dot"), Is.EqualTo(redDotBeforeSwap + 1));
            Assert.That(profile.Stash.GetCount("mod_scope_3x"), Is.EqualTo(0));
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Scope3x));

            // Attach on Slot 2 -> does not disturb Slot 1.
            WeaponModdingActionResult attachS2Sup = session.TryAttachModToInstance(target2, "mod_suppressor");
            Assert.That(attachS2Sup.Succeeded, Is.True, attachS2Sup.MessageDe);
            WeaponModdingActionResult attachS2Light = session.TryAttachModToInstance(target2, "mod_tactical_light");
            Assert.That(attachS2Light.Succeeded, Is.True, attachS2Light.MessageDe);
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.TacticalLight));
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Scope3x));

            // Single detach on Slot 2.
            WeaponModdingActionResult detachS2Light = session.TryDetachModFromInstance(target2, WeaponAttachmentFlags.TacticalLight);
            Assert.That(detachS2Light.Succeeded, Is.True, detachS2Light.MessageDe);
            Assert.That(detachS2Light.ReturnedModItemIds, Has.Member("mod_tactical_light"));
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(profile.Stash.GetCount("mod_tactical_light"), Is.EqualTo(1));

            // DetachAll on Slot 1 returns both mods and clears EquippedSlot1Attachments.
            WeaponModdingActionResult detachAll = session.TryDetachAllModsFromInstance(target1);
            Assert.That(detachAll.Succeeded, Is.True, detachAll.MessageDe);
            Assert.That(detachAll.AttachmentsAfter, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(detachAll.ReturnedModItemIds.Count, Is.EqualTo(2));
            Assert.That(detachAll.ReturnedModItemIds, Has.Member("mod_suppressor"));
            Assert.That(detachAll.ReturnedModItemIds, Has.Member("mod_scope_3x"));
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(slot1Sks.Attachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(1));
            Assert.That(profile.Stash.GetCount("mod_scope_3x"), Is.EqualTo(1));

            // DetachAll on clean weapon fails cleanly with ModNotAttached.
            WeaponModdingActionResult detachAllEmpty = session.TryDetachAllModsFromInstance(target1);
            Assert.That(detachAllEmpty.Succeeded, Is.False);
            Assert.That(detachAllEmpty.FailureReason, Is.EqualTo(WeaponModFailureReason.ModNotAttached));
        }

        [Test]
        public void HubInstanceModding_UnequippedSecondCopy_DoesNotAffectEquippedCopy()
        {
            HubRaidSession session = CreateCleanHubSession();
            PlayerProfileState profile = session.Profile;

            GridItemPlacement equippedCopy = AddSingleStashItem(profile, "gun_pistol_9mm", WeaponAttachmentFlags.Suppressor);
            GridItemPlacement freeCopy = AddSingleStashItem(profile, "gun_pistol_9mm", WeaponAttachmentFlags.None);
            profile.AddToStash("mod_red_dot", 1);
            profile.AddToStash("mod_extended_mag", 1);

            Assert.That(session.TrySelectWeaponInstanceInSlot(1, equippedCopy.InstanceId).Succeeded, Is.True);
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));

            HubWeaponTarget freeTarget = HubWeaponTarget.ForStash(freeCopy.InstanceId);
            Assert.That(session.TryAttachModToInstance(freeTarget, "mod_red_dot").Succeeded, Is.True);
            Assert.That(session.TryAttachModToInstance(freeTarget, "mod_extended_mag").Succeeded, Is.True);

            Assert.That(freeCopy.Attachments, Is.EqualTo(WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.ExtendedMagazine));
            Assert.That(equippedCopy.Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));

            WeaponModdingActionResult detachAllFree = session.TryDetachAllModsFromInstance(freeTarget);
            Assert.That(detachAllFree.Succeeded, Is.True);
            Assert.That(freeCopy.Attachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(equippedCopy.Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(profile.Stash.GetCount("mod_red_dot"), Is.EqualTo(1));
            Assert.That(profile.Stash.GetCount("mod_extended_mag"), Is.EqualTo(1));
        }

        [Test]
        public void HubInstanceModding_PackedBackpackAndSecureWeapons_SupportAttachSwapDetachAndDetachAll()
        {
            HubRaidSession session = CreateCleanHubSession();
            PlayerProfileState profile = session.Profile;

            Assert.That(profile.LoadoutBackpackGrid.TryAutoAdd("gun_dmr_sks", 1, session.Config), Is.True);
            Assert.That(profile.LoadoutSecureGrid.TryAutoAdd("gun_pistol_9mm", 1, session.Config), Is.True);
            GridItemPlacement bpSks = profile.LoadoutBackpackGrid.Placements[0];
            GridItemPlacement secPistol = profile.LoadoutSecureGrid.Placements[0];

            profile.AddToStash("mod_suppressor", 2);
            profile.AddToStash("mod_red_dot", 1);
            profile.AddToStash("mod_scope_3x", 1);
            profile.AddToStash("mod_laser_sight", 1);

            HubWeaponTarget bpTarget = HubWeaponTarget.ForBackpack(bpSks.InstanceId);
            HubWeaponTarget secTarget = HubWeaponTarget.ForSecure(secPistol.InstanceId);

            // Backpack attach, swap, detach all
            Assert.That(session.TryAttachModToInstance(bpTarget, "mod_suppressor").Succeeded, Is.True);
            Assert.That(session.TryAttachModToInstance(bpTarget, "mod_red_dot").Succeeded, Is.True);
            WeaponModdingActionResult bpSwap = session.TryAttachModToInstance(bpTarget, "mod_scope_3x");
            Assert.That(bpSwap.Succeeded, Is.True, bpSwap.MessageDe);
            Assert.That(bpSwap.ReturnedModItemIds, Has.Member("mod_red_dot"));
            Assert.That(bpSks.Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Scope3x));

            WeaponModdingActionResult bpDetachAll = session.TryDetachAllModsFromInstance(bpTarget);
            Assert.That(bpDetachAll.Succeeded, Is.True, bpDetachAll.MessageDe);
            Assert.That(bpSks.Attachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(bpDetachAll.ReturnedModItemIds, Has.Member("mod_suppressor"));
            Assert.That(bpDetachAll.ReturnedModItemIds, Has.Member("mod_scope_3x"));

            // Secure attach, single detach, detach all
            Assert.That(session.TryAttachModToInstance(secTarget, "mod_suppressor").Succeeded, Is.True);
            Assert.That(session.TryAttachModToInstance(secTarget, "mod_laser_sight").Succeeded, Is.True);
            Assert.That(secPistol.Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.LaserSight));

            Assert.That(session.TryDetachModFromInstance(secTarget, WeaponAttachmentFlags.LaserSight).Succeeded, Is.True);
            Assert.That(secPistol.Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(profile.Stash.GetCount("mod_laser_sight"), Is.EqualTo(1));

            Assert.That(session.TryDetachAllModsFromInstance(secTarget).Succeeded, Is.True);
            Assert.That(secPistol.Attachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(2));
        }

        [Test]
        public void TrySelectWeaponInstanceInSlot_BindsExactInstancesAndSwapsCleanlyWithoutDuplication()
        {
            HubRaidSession session = CreateCleanHubSession();
            PlayerProfileState profile = session.Profile;

            GridItemPlacement pistolSd = AddSingleStashItem(profile, "gun_pistol_9mm", WeaponAttachmentFlags.Suppressor);
            GridItemPlacement pistolOpt = AddSingleStashItem(profile, "gun_pistol_9mm", WeaponAttachmentFlags.Optic);

            Assert.That(session.TrySelectWeaponInstanceInSlot(0, pistolSd.InstanceId).Succeeded, Is.True);
            Assert.That(profile.SelectedSlot1InstanceId, Is.EqualTo(pistolSd.InstanceId));
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(profile.GetEquippedSlotIndexForStashInstance(pistolSd.InstanceId), Is.EqualTo(0));
            Assert.That(profile.GetEquippedSlotIndexForStashInstance(pistolOpt.InstanceId), Is.EqualTo(-1));

            // Re-selecting same instance in same slot succeeds cleanly.
            Assert.That(session.TrySelectWeaponInstanceInSlot(0, pistolSd.InstanceId).Succeeded, Is.True);
            Assert.That(profile.SelectedSlot1InstanceId, Is.EqualTo(pistolSd.InstanceId));
            Assert.That(profile.SelectedSlot2InstanceId, Is.Empty);

            // Moving Slot 1 instance into empty Slot 2 clears Slot 1 (no duplicate instance across slots).
            Assert.That(session.TrySelectWeaponInstanceInSlot(1, pistolSd.InstanceId).Succeeded, Is.True);
            Assert.That(profile.SelectedSlot1InstanceId, Is.Empty);
            Assert.That(profile.SelectedSlot1WeaponId, Is.Empty);
            Assert.That(profile.SelectedSlot2InstanceId, Is.EqualTo(pistolSd.InstanceId));
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));

            // Equip [OPT] in Slot 1, then move [SD] into Slot 1 -> clean slot swap.
            Assert.That(session.TrySelectWeaponInstanceInSlot(0, pistolOpt.InstanceId).Succeeded, Is.True);
            Assert.That(profile.SelectedSlot1InstanceId, Is.EqualTo(pistolOpt.InstanceId));
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(profile.SelectedSlot2InstanceId, Is.EqualTo(pistolSd.InstanceId));
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));

            Assert.That(session.TrySelectWeaponInstanceInSlot(0, pistolSd.InstanceId).Succeeded, Is.True);
            Assert.That(profile.SelectedSlot1InstanceId, Is.EqualTo(pistolSd.InstanceId));
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(profile.SelectedSlot2InstanceId, Is.EqualTo(pistolOpt.InstanceId));
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(profile.SelectedSlot1InstanceId, Is.Not.EqualTo(profile.SelectedSlot2InstanceId));
        }

        [Test]
        public void TrySellStashInstance_SellsExactCopy_ClearsOnlyBoundSlot_AndReturnsMountedMods()
        {
            HubRaidSession session = CreateCleanHubSession();
            PlayerProfileState profile = session.Profile;
            TraderCatalogConfig traders = TraderCatalogConfig.Default();
            ItemsAndLoadoutsConfig items = session.Config;
            WeaponCatalogConfig wCat = session.WeaponCatalog;

            GridItemPlacement pistolSd = AddSingleStashItem(profile, "gun_pistol_9mm", WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.ExtendedMagazine);
            GridItemPlacement pistolOpt = AddSingleStashItem(profile, "gun_pistol_9mm", WeaponAttachmentFlags.Optic);
            Assert.That(session.TrySelectWeaponInstanceInSlot(0, pistolSd.InstanceId).Succeeded, Is.True);
            Assert.That(session.TrySelectWeaponInstanceInSlot(1, pistolOpt.InstanceId).Succeeded, Is.True);

            int creditsBefore = profile.Credits;
            int expectedPayout = TraderService.ComputeSellTotalCredits(profile, "trader_quartermaster", "gun_pistol_9mm", 1, traders, items);

            // Sell Slot 1 [SD|EXT] -> Slot 1 cleared, both mods returned to Stash, Slot 2 [OPT] untouched.
            TradeTransactionResult sellSlot1 = TraderService.TrySellStashInstance(
                profile,
                "trader_quartermaster",
                pistolSd.InstanceId,
                traders,
                items,
                weaponCatalog: wCat);
            Assert.That(sellSlot1.Succeeded, Is.True, sellSlot1.MessageDe);
            Assert.That(sellSlot1.CreditsDelta, Is.EqualTo(expectedPayout));
            Assert.That(profile.Credits, Is.EqualTo(creditsBefore + expectedPayout));
            Assert.That(profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(1));
            Assert.That(profile.StashGrid.FindByInstanceId(pistolSd.InstanceId), Is.Null);
            Assert.That(profile.StashGrid.FindByInstanceId(pistolOpt.InstanceId), Is.Not.Null);
            Assert.That(profile.SelectedSlot1WeaponId, Is.Empty);
            Assert.That(profile.SelectedSlot1InstanceId, Is.Empty);
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(profile.SelectedSlot2InstanceId, Is.EqualTo(pistolOpt.InstanceId));
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(1));
            Assert.That(profile.Stash.GetCount("mod_extended_mag"), Is.EqualTo(1));
            Assert.That(sellSlot1.MessageDe, Does.Contain("Slot 1"));
            Assert.That(sellSlot1.MessageDe, Does.Contain("2 Mod(s)"));

            // Selling the same removed instance again fails cleanly.
            TradeTransactionResult sellAgain = TraderService.TrySellStashInstance(
                profile,
                "trader_quartermaster",
                pistolSd.InstanceId,
                traders,
                items,
                weaponCatalog: wCat);
            Assert.That(sellAgain.Succeeded, Is.False);
            Assert.That(sellAgain.FailureReason, Is.EqualTo(TradeFailureReason.InsufficientItemQuantity));

            // Sell a free unequipped copy when another copy is equipped -> equipped copy stays intact.
            GridItemPlacement unequippedThird = AddSingleStashItem(profile, "gun_pistol_9mm", WeaponAttachmentFlags.TacticalLight);
            TradeTransactionResult sellFree = TraderService.TrySellStashInstance(
                profile,
                "trader_quartermaster",
                unequippedThird.InstanceId,
                traders,
                items,
                weaponCatalog: wCat);
            Assert.That(sellFree.Succeeded, Is.True, sellFree.MessageDe);
            Assert.That(profile.SelectedSlot2InstanceId, Is.EqualTo(pistolOpt.InstanceId));
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(profile.Stash.GetCount("mod_tactical_light"), Is.EqualTo(1));
        }

        [Test]
        public void WeaponModdingPreview_ComputesAddSwapDetachAndIncompatibleWithoutMutation()
        {
            WeaponCatalogConfig catalog = WeaponCatalogConfig.Default();

            // Add Suppressor on pistol -> lower noise, higher weight.
            WeaponModdingPreviewResult addSup = WeaponModdingPreview.ComputePreview(
                catalog,
                "gun_pistol_9mm",
                WeaponAttachmentFlags.None,
                WeaponAttachmentFlags.Suppressor,
                isDetach: false);
            Assert.That(addSup.HasChanges, Is.True);
            Assert.That(addSup.ReplacedFlag, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(addSup.CurrentAttachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(addSup.PreviewAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(addSup.PreviewStats.NoiseRadiusMeters, Is.LessThan(addSup.CurrentStats.NoiseRadiusMeters));
            Assert.That(addSup.PreviewStats.WeightKg, Is.GreaterThan(addSup.CurrentStats.WeightKg));

            // Swap Optic -> Scope3x on SKS -> reports ReplacedFlag == Optic.
            WeaponModdingPreviewResult swapOptic = WeaponModdingPreview.ComputePreview(
                catalog,
                "gun_dmr_sks",
                WeaponAttachmentFlags.Optic,
                WeaponAttachmentFlags.Scope3x,
                isDetach: false);
            Assert.That(swapOptic.HasChanges, Is.True);
            Assert.That(swapOptic.ReplacedFlag, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(swapOptic.PreviewAttachments, Is.EqualTo(WeaponAttachmentFlags.Scope3x));
            Assert.That(swapOptic.PreviewStats.SpreadAdsDegrees, Is.LessThan(swapOptic.CurrentStats.SpreadAdsDegrees));
            Assert.That(swapOptic.PreviewStats.WeightKg, Is.GreaterThan(swapOptic.CurrentStats.WeightKg));

            // Detach Optic -> HasChanges == true, reverts to None.
            WeaponModdingPreviewResult detachOptic = WeaponModdingPreview.ComputePreview(
                catalog,
                "gun_dmr_sks",
                WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.Suppressor,
                WeaponAttachmentFlags.Optic,
                isDetach: true);
            Assert.That(detachOptic.HasChanges, Is.True);
            Assert.That(detachOptic.ReplacedFlag, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(detachOptic.PreviewAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(detachOptic.PreviewStats.WeightKg, Is.LessThan(detachOptic.CurrentStats.WeightKg));

            // Already attached -> HasChanges == false.
            WeaponModdingPreviewResult alreadyAttached = WeaponModdingPreview.ComputePreview(
                catalog,
                "gun_pistol_9mm",
                WeaponAttachmentFlags.Suppressor,
                WeaponAttachmentFlags.Suppressor,
                isDetach: false);
            Assert.That(alreadyAttached.HasChanges, Is.False);

            // Detach unmounted -> HasChanges == false.
            WeaponModdingPreviewResult detachMissing = WeaponModdingPreview.ComputePreview(
                catalog,
                "gun_pistol_9mm",
                WeaponAttachmentFlags.None,
                WeaponAttachmentFlags.Suppressor,
                isDetach: true);
            Assert.That(detachMissing.HasChanges, Is.False);

            // Incompatible mod (Scope3x on pistol & Suppressor on melee) -> HasChanges == false.
            WeaponModdingPreviewResult incompatible = WeaponModdingPreview.ComputePreview(
                catalog,
                "gun_pistol_9mm",
                WeaponAttachmentFlags.None,
                WeaponAttachmentFlags.Scope3x,
                isDetach: false);
            Assert.That(incompatible.HasChanges, Is.False);
            Assert.That(incompatible.PreviewAttachments, Is.EqualTo(WeaponAttachmentFlags.None));

            WeaponModdingPreviewResult meleePreview = WeaponModdingPreview.ComputePreview(
                catalog,
                "melee_crowbar",
                WeaponAttachmentFlags.None,
                WeaponAttachmentFlags.Suppressor,
                isDetach: false);
            Assert.That(meleePreview.HasChanges, Is.False);
        }

        [Test]
        public void SaveLoadRoundtrip_PreservesDistinctWeaponInstancesModsSlotBindingsAndPackedBackpackWeapon()
        {
            HubRaidSession session = CreateCleanHubSession();
            PlayerProfileState profile = session.Profile;

            // Intentionally put [SD] first in stash and [OPT] second, then bind Slot 1 -> [OPT] and Slot 2 -> [SD]
            // to prove RestoreFromSave restores exact mod-matching slot bindings.
            GridItemPlacement pistolSd = AddSingleStashItem(profile, "gun_pistol_9mm", WeaponAttachmentFlags.Suppressor);
            GridItemPlacement pistolOpt = AddSingleStashItem(profile, "gun_pistol_9mm", WeaponAttachmentFlags.Optic);
            Assert.That(session.TrySelectWeaponInstanceInSlot(0, pistolOpt.InstanceId).Succeeded, Is.True);
            Assert.That(session.TrySelectWeaponInstanceInSlot(1, pistolSd.InstanceId).Succeeded, Is.True);

            WeaponAttachmentFlags packedSksMods = WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Scope3x;
            Assert.That(profile.LoadoutBackpackGrid.TryAutoAdd("gun_dmr_sks", 1, session.Config, packedSksMods), Is.True);
            Assert.That(profile.LoadoutSecureGrid.TryAutoAdd("gun_pistol_9mm", 1, session.Config, WeaponAttachmentFlags.LaserSight), Is.True);

            var catalog = new ProfileCatalogState();
            ProfileSaveRecord record = catalog.CreateProfile("ModdingTest", session.Config, new DateTime(2026, 12, 28, 21, 0, 0, DateTimeKind.Utc));
            LoadoutSelection loadout = session.CreateCurrentLoadoutSelection();
            Assert.That(catalog.UpdateProfileFromSession(record.ProfileId, session, loadout, ProfileSaveRecord.DefaultSectorId, RaidTimeOfDayPreset.LateAutumnDay, new DateTime(2026, 12, 28, 21, 5, 0, DateTimeKind.Utc)), Is.True);

            string json = ProfileSaveSerializer.SerializeCatalog(catalog);
            ProfileCatalogState restoredCatalog = ProfileSaveSerializer.DeserializeCatalog(json);
            ProfileSaveRecord restoredRecord = restoredCatalog.ActiveProfile;
            Assert.That(restoredRecord, Is.Not.Null);

            var reloaded = new HubRaidSession(session.Config, weaponCatalog: session.WeaponCatalog);
            reloaded.LoadProfileState(restoredRecord);

            Assert.That(reloaded.Profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(2));
            Assert.That(reloaded.Profile.SelectedSlot1WeaponId, Is.EqualTo("gun_pistol_9mm"));
            Assert.That(reloaded.Profile.SelectedSlot2WeaponId, Is.EqualTo("gun_pistol_9mm"));
            Assert.That(reloaded.Profile.SelectedSlot1InstanceId, Is.Not.EqualTo(reloaded.Profile.SelectedSlot2InstanceId));
            Assert.That(reloaded.Profile.EquippedSlot1Attachments, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(reloaded.Profile.EquippedSlot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));

            Assert.That(reloaded.Profile.LoadoutBackpackGrid.Placements.Count, Is.EqualTo(1));
            Assert.That(reloaded.Profile.LoadoutBackpackGrid.Placements[0].ItemId, Is.EqualTo("gun_dmr_sks"));
            Assert.That(reloaded.Profile.LoadoutBackpackGrid.Placements[0].Attachments, Is.EqualTo(packedSksMods));

            Assert.That(reloaded.Profile.LoadoutSecureGrid.Placements.Count, Is.EqualTo(1));
            Assert.That(reloaded.Profile.LoadoutSecureGrid.Placements[0].ItemId, Is.EqualTo("gun_pistol_9mm"));
            Assert.That(reloaded.Profile.LoadoutSecureGrid.Placements[0].Attachments, Is.EqualTo(WeaponAttachmentFlags.LaserSight));
        }

        [Test]
        public void ReconcileEquippedWeaponsWithStash_PreservesLiveExactBindingsAndClearsRemovedSlot1WithoutStealingSlot2()
        {
            HubRaidSession session = CreateCleanHubSession();
            PlayerProfileState profile = session.Profile;

            GridItemPlacement pistolSd = AddSingleStashItem(profile, "gun_pistol_9mm", WeaponAttachmentFlags.Suppressor);
            GridItemPlacement pistolOpt = AddSingleStashItem(profile, "gun_pistol_9mm", WeaponAttachmentFlags.Optic);
            Assert.That(session.TrySelectWeaponInstanceInSlot(0, pistolSd.InstanceId).Succeeded, Is.True);
            Assert.That(session.TrySelectWeaponInstanceInSlot(1, pistolOpt.InstanceId).Succeeded, Is.True);

            WeaponReconcileResult noop = profile.ReconcileEquippedWeaponsWithStash(session.WeaponCatalog);
            Assert.That(noop.AnyCleared, Is.False);
            Assert.That(profile.SelectedSlot1InstanceId, Is.EqualTo(pistolSd.InstanceId));
            Assert.That(profile.SelectedSlot2InstanceId, Is.EqualTo(pistolOpt.InstanceId));

            // Remove Slot 1's exact instance directly from stash -> Slot 1 clears and returns its Suppressor;
            // Slot 2 retains its exact [OPT] instance without being stolen by Slot 1.
            Assert.That(profile.TryRemoveStashInstance(pistolSd.InstanceId, 1, out _), Is.True);
            WeaponReconcileResult reconciled = profile.ReconcileEquippedWeaponsWithStash(session.WeaponCatalog);
            Assert.That(reconciled.Slot1Cleared, Is.True);
            Assert.That(reconciled.Slot2Cleared, Is.False);
            Assert.That(reconciled.ReturnedModsCount, Is.EqualTo(1));
            Assert.That(profile.SelectedSlot1InstanceId, Is.Empty);
            Assert.That(profile.SelectedSlot2InstanceId, Is.EqualTo(pistolOpt.InstanceId));
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(1));
        }

        [Test]
        public void HubInstanceModding_RejectsMeleeAndNonHubPhase()
        {
            HubRaidSession session = CreateCleanHubSession();
            GridItemPlacement crowbar = AddSingleStashItem(session.Profile, "melee_crowbar");
            GridItemPlacement pistol = AddSingleStashItem(session.Profile, "gun_pistol_9mm");
            session.Profile.AddToStash("mod_suppressor", 1);

            WeaponModdingActionResult meleeAttach = session.TryAttachModToInstance(HubWeaponTarget.ForStash(crowbar.InstanceId), "mod_suppressor");
            Assert.That(meleeAttach.Succeeded, Is.False);
            Assert.That(meleeAttach.FailureReason, Is.EqualTo(WeaponModFailureReason.InvalidWeaponSlot));

            Assert.That(session.TryStartRaid(new LoadoutSelection(false, false, 0, false, 0, 0, 0, 0)), Is.True);
            HubWeaponTarget pistolTarget = HubWeaponTarget.ForStash(pistol.InstanceId);
            Assert.That(session.TryAttachModToInstance(pistolTarget, "mod_suppressor").FailureReason, Is.EqualTo(WeaponModFailureReason.InvalidSessionOrPhase));
            Assert.That(session.TryDetachModFromInstance(pistolTarget, WeaponAttachmentFlags.Suppressor).FailureReason, Is.EqualTo(WeaponModFailureReason.InvalidSessionOrPhase));
            Assert.That(session.TryDetachAllModsFromInstance(pistolTarget).FailureReason, Is.EqualTo(WeaponModFailureReason.InvalidSessionOrPhase));
            Assert.That(session.TrySelectWeaponInstanceInSlot(0, pistol.InstanceId).FailureReason, Is.EqualTo(WeaponModFailureReason.InvalidSessionOrPhase));
        }
    }
}
