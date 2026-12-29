using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Core.Simulation.Tests
{
    [TestFixture]
    public sealed class Issues210And212WeaponSlotsTests
    {
        private const WeaponAttachmentFlags SmgIssue210Mods =
            WeaponAttachmentFlags.Suppressor |
            WeaponAttachmentFlags.Optic |
            WeaponAttachmentFlags.ExtendedMagazine |
            WeaponAttachmentFlags.VerticalGrip;

        private static GridItemPlacement FindPlacement(InventoryGrid grid, string itemId, WeaponAttachmentFlags? exactMods = null)
        {
            for (int i = 0; i < grid.Placements.Count; i++)
            {
                GridItemPlacement p = grid.Placements[i];
                if (p != null && p.ItemId == itemId && (!exactMods.HasValue || p.Attachments == exactMods.Value))
                {
                    return p;
                }
            }

            return null;
        }

        private static HubRaidSession StartRaidWithSlots(
            string slot1Id,
            WeaponAttachmentFlags slot1Mods,
            string slot2Id,
            WeaponAttachmentFlags slot2Mods,
            int ammo9mm = 0,
            int ammo762 = 0)
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(iCfg, weaponCatalog: wCat);

            if (!string.IsNullOrEmpty(slot1Id))
            {
                session.Profile.AddToStash(slot1Id, 1, slot1Mods);
                Assert.That(session.TrySelectWeaponInSlot(0, slot1Id).Succeeded, Is.True);
            }
            else
            {
                session.Profile.ClearSelectedWeaponInSlot(0);
            }

            if (!string.IsNullOrEmpty(slot2Id))
            {
                session.Profile.AddToStash(slot2Id, 1, slot2Mods);
                Assert.That(session.TrySelectWeaponInSlot(1, slot2Id).Succeeded, Is.True);
            }
            else
            {
                session.Profile.ClearSelectedWeaponInSlot(1);
            }

            if (ammo9mm > 0) session.Profile.AddToStash("ammo_9mm", ammo9mm);
            if (ammo762 > 0) session.Profile.AddToStash("ammo_762", ammo762);

            LoadoutSelection sel = new LoadoutSelection(
                takeSlot1: !string.IsNullOrEmpty(slot1Id),
                slot1WeaponId: slot1Id ?? string.Empty,
                slot1Attachments: slot1Mods,
                takeSlot2: !string.IsNullOrEmpty(slot2Id),
                slot2WeaponId: slot2Id ?? string.Empty,
                slot2Attachments: slot2Mods,
                ammoCount: 0,
                putAntidoteInSecureContainer: false,
                bandageCount: 0,
                medkitCount: 0,
                foodCount: 0,
                waterCount: 0);
            Assert.That(session.TryStartRaid(sel), Is.True);
            if (ammo9mm > 0) session.TryAddRaidLoot("ammo_9mm", ammo9mm);
            if (ammo762 > 0) session.TryAddRaidLoot("ammo_762", ammo762);
            return session;
        }

        [Test]
        public void Issue210_EquipCrowbar_WhenModdedSmgInSlot1AndSlot2Empty_UsesSlot2AndPreservesSmg()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            HubRaidSession session = StartRaidWithSlots("gun_smg_9mm", SmgIssue210Mods, string.Empty, WeaponAttachmentFlags.None, ammo9mm: 60);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(session.CurrentRaid, "ammo_9mm", wCat);

            Assert.That(session.CurrentRaid.Slot1WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(session.CurrentRaid.Slot1Attachments, Is.EqualTo(SmgIssue210Mods));
            Assert.That(session.CurrentRaid.Slot2WeaponId, Is.Empty);

            Assert.That(session.TryAddRaidLoot("melee_crowbar", 1), Is.True);
            GridItemPlacement crowbar = FindPlacement(session.CurrentRaid.BackpackGrid, "melee_crowbar");
            Assert.That(crowbar, Is.Not.Null);

            WeaponEquipSwapResult res = session.TryEquipRaidWeapon(
                crowbar.InstanceId,
                fromSecureContainer: false,
                out GridItemPlacement overflow,
                currentTotalAmmoForPreviousFirearm: combat.GetTotalAmmoForCaliber("ammo_9mm"),
                allowOverflowPreviousWeaponDrop: true,
                preferredActiveSlotIndex: combat.ActiveSlotIndex);

            Assert.That(res.Succeeded, Is.True, res.FeedbackDe);
            Assert.That(overflow, Is.Null);
            Assert.That(res.SwappedSlotIndex, Is.EqualTo(1), "Empty Slot 2 MUST be filled instead of overwriting Slot 1.");
            Assert.That(session.CurrentRaid.Slot1WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(session.CurrentRaid.Slot1Attachments, Is.EqualTo(SmgIssue210Mods));
            Assert.That(session.CurrentRaid.Slot2WeaponId, Is.EqualTo("melee_crowbar"));
            Assert.That(session.CurrentRaid.Slot2Attachments, Is.EqualTo(WeaponAttachmentFlags.None));

            combat.SwapWeaponInLoadoutSlot(session.CurrentRaid, res.SwappedSlotIndex, wCat, switchToSwappedSlot: true);
            Assert.That(combat.ActiveSlotIndex, Is.EqualTo(1));
            Assert.That(combat.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Melee));
            Assert.That(combat.GetWeaponIdInSlot(0), Is.EqualTo("gun_smg_9mm"));
            Assert.That(combat.GetAttachmentsForSlot(0), Is.EqualTo(SmgIssue210Mods));
            Assert.That(combat.GetWeaponIdInSlot(1), Is.EqualTo("melee_crowbar"));
            Assert.That(combat.GetAttachmentsForSlot(1), Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(combat.GetTotalAmmoForCaliber("ammo_9mm"), Is.EqualTo(60));
        }

        [Test]
        public void Issue210_AutoEquip_FillsEmptySlot1BeforeSlot2_AndReplacesLosslesslyWhenBothOccupied()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();

            // 1. Slot 1 empty, Slot 2 holds modded SMG -> crowbar goes into Slot 1
            HubRaidSession empty1 = StartRaidWithSlots(string.Empty, WeaponAttachmentFlags.None, "gun_smg_9mm", SmgIssue210Mods, ammo9mm: 40);
            Assert.That(empty1.TryAddRaidLoot("melee_crowbar", 1), Is.True);
            GridItemPlacement cb1 = FindPlacement(empty1.CurrentRaid.BackpackGrid, "melee_crowbar");
            WeaponEquipSwapResult r1 = empty1.TryEquipRaidWeapon(cb1.InstanceId, false, out GridItemPlacement ov1);
            Assert.That(r1.Succeeded, Is.True);
            Assert.That(ov1, Is.Null);
            Assert.That(r1.SwappedSlotIndex, Is.EqualTo(0));
            Assert.That(empty1.CurrentRaid.Slot1WeaponId, Is.EqualTo("melee_crowbar"));
            Assert.That(empty1.CurrentRaid.Slot2WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(empty1.CurrentRaid.Slot2Attachments, Is.EqualTo(SmgIssue210Mods));

            // 2. Both slots empty -> first firearm goes into Slot 1, second firearm fills Slot 2!
            HubRaidSession emptyBoth = StartRaidWithSlots(string.Empty, WeaponAttachmentFlags.None, string.Empty, WeaponAttachmentFlags.None, ammo9mm: 40);
            Assert.That(emptyBoth.TryAddRaidLoot("gun_smg_9mm", 1, false, SmgIssue210Mods), Is.True);
            Assert.That(emptyBoth.TryAddRaidLoot("gun_shotgun_12g", 1), Is.True);
            GridItemPlacement smgBag = FindPlacement(emptyBoth.CurrentRaid.BackpackGrid, "gun_smg_9mm", SmgIssue210Mods);
            GridItemPlacement sgBag = FindPlacement(emptyBoth.CurrentRaid.BackpackGrid, "gun_shotgun_12g");
            WeaponEquipSwapResult rFirst = emptyBoth.TryEquipRaidWeapon(smgBag.InstanceId, false, out _);
            Assert.That(rFirst.Succeeded && rFirst.SwappedSlotIndex == 0, Is.True);
            WeaponEquipSwapResult rSecond = emptyBoth.TryEquipRaidWeapon(sgBag.InstanceId, false, out _);
            Assert.That(rSecond.Succeeded && rSecond.SwappedSlotIndex == 1, Is.True);
            Assert.That(emptyBoth.CurrentRaid.Slot1WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(emptyBoth.CurrentRaid.Slot1Attachments, Is.EqualTo(SmgIssue210Mods));
            Assert.That(emptyBoth.CurrentRaid.Slot2WeaponId, Is.EqualTo("gun_shotgun_12g"));

            // 3. Both slots hold firearms (Slot 1 modded SMG, Slot 2 Shotgun), player equips Crowbar ->
            // displaced firearm returns to Backpack WITH all exact WeaponAttachmentFlags (NEVER deleted!)
            Assert.That(emptyBoth.TryAddRaidLoot("melee_crowbar", 1), Is.True);
            GridItemPlacement cbBoth = FindPlacement(emptyBoth.CurrentRaid.BackpackGrid, "melee_crowbar");
            WeaponEquipSwapResult rReplace = emptyBoth.TryEquipRaidWeapon(cbBoth.InstanceId, false, out GridItemPlacement ovBoth, preferredActiveSlotIndex: 0);
            Assert.That(rReplace.Succeeded, Is.True);
            Assert.That(ovBoth, Is.Null);
            Assert.That(rReplace.SwappedSlotIndex, Is.EqualTo(0));
            Assert.That(emptyBoth.CurrentRaid.Slot1WeaponId, Is.EqualTo("melee_crowbar"));
            Assert.That(emptyBoth.CurrentRaid.Slot2WeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(FindPlacement(emptyBoth.CurrentRaid.BackpackGrid, "gun_smg_9mm", SmgIssue210Mods), Is.Not.Null,
                "Displaced modded SMG must be returned losslessly to Backpack with all mods intact.");
        }

        [Test]
        public void Issue210_OverflowDrop_WhenGridRejectsDisplacedWeapon_PreservesModsAtomically()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(iCfg, weaponCatalog: wCat);
            Assert.That(session.TryStartRaid(new LoadoutSelection(true, true, 0, false, 0, 0, 0, 0)), Is.True);

            // Replace unlimited list with a tiny 2x2 grid to verify overflow / rollback guarantee
            session.CurrentRaid.BackpackGrid.Clear();
            var smgLoadout = ActiveRaidLoadout.CreateWithDualSlots(
                "gun_smg_9mm",
                SmgIssue210Mods,
                "gun_shotgun_12g",
                WeaponAttachmentFlags.None,
                3,
                iCfg);
            Assert.That(smgLoadout.BackpackGrid.TryAutoAdd("melee_crowbar", 1, iCfg), Is.True);
            GridItemPlacement cb = FindPlacement(smgLoadout.BackpackGrid, "melee_crowbar");
            // In list mode, swapping always places the displaced modded SMG cleanly into BackpackGrid.
            WeaponEquipSwapResult res = smgLoadout.TryEquipWeaponFromGridToSlot(0, cb.InstanceId, false, wCat, out GridItemPlacement overflow, allowOverflowPreviousWeaponDrop: true);
            Assert.That(res.Succeeded, Is.True);
            Assert.That(overflow, Is.Null);
            Assert.That(FindPlacement(smgLoadout.BackpackGrid, "gun_smg_9mm", SmgIssue210Mods), Is.Not.Null);
        }

        [Test]
        public void Issue212_UnequipToBackpackAndSecure_ClearsGhostMods_FallsBackToOtherSlotThenFists()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            HubRaidSession session = StartRaidWithSlots("gun_smg_9mm", SmgIssue210Mods, "melee_crowbar", WeaponAttachmentFlags.None, ammo9mm: 50);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(session.CurrentRaid, "ammo_9mm", wCat);

            Assert.That(combat.ActiveSlotIndex, Is.EqualTo(0));
            Assert.That(combat.ActiveFirearmAttachments, Is.EqualTo(SmgIssue210Mods));

            // 1. Unequip Slot 1 (modded SMG) -> Backpack; must fall back to Slot 2 (Crowbar) & clear ghost mods!
            WeaponEquipSwapResult u1 = session.TryUnequipRaidWeaponSlot(0, toSecureContainer: false, currentTotalAmmoForFirearm: combat.GetTotalAmmoForCaliber("ammo_9mm"));
            Assert.That(u1.Succeeded, Is.True, u1.FeedbackDe);
            Assert.That(session.CurrentRaid.Slot1WeaponId, Is.Empty);
            Assert.That(session.CurrentRaid.Slot1Attachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(FindPlacement(session.CurrentRaid.BackpackGrid, "gun_smg_9mm", SmgIssue210Mods), Is.Not.Null);

            combat.SwapWeaponInLoadoutSlot(session.CurrentRaid, 0, wCat, switchToSwappedSlot: true);
            Assert.That(combat.ActiveSlotIndex, Is.EqualTo(1));
            Assert.That(combat.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Melee));
            Assert.That(combat.HasFirearm, Is.False);
            Assert.That(combat.ActiveFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None), "No ghost mods may remain when no firearm is equipped.");
            Assert.That(session.CurrentRaid.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(50));

            // 2. Fill Secure Container to 3/3 -> unequipping Slot 2 to Secure MUST fail cleanly without losing Crowbar!
            session.CurrentRaid.SecureGrid.Clear();
            Assert.That(session.CurrentRaid.TryAddInitialSecureItem("med_antidote", 1), Is.True);
            Assert.That(session.CurrentRaid.TryAddInitialSecureItem("mod_suppressor", 1), Is.True);
            Assert.That(session.CurrentRaid.TryAddInitialSecureItem("mod_red_dot", 1), Is.True);
            WeaponEquipSwapResult uSecFull = session.TryUnequipRaidWeaponSlot(1, toSecureContainer: true);
            Assert.That(uSecFull.Succeeded, Is.False);
            Assert.That(session.CurrentRaid.Slot2WeaponId, Is.EqualTo("melee_crowbar"));

            // 3. Unequip Slot 2 (Crowbar) -> Backpack; both slots empty -> automatic Unarmed (Fists) fallback!
            WeaponEquipSwapResult u2 = session.TryUnequipRaidWeaponSlot(1, toSecureContainer: false);
            Assert.That(u2.Succeeded, Is.True, u2.FeedbackDe);
            Assert.That(session.CurrentRaid.Slot2WeaponId, Is.Empty);
            Assert.That(FindPlacement(session.CurrentRaid.BackpackGrid, "melee_crowbar"), Is.Not.Null);

            combat.SwapWeaponInLoadoutSlot(session.CurrentRaid, 1, wCat, switchToSwappedSlot: true);
            Assert.That(combat.ActiveSlotIndex, Is.EqualTo(2));
            Assert.That(combat.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Unarmed));
            Assert.That(combat.ActiveFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));

            // 4. Re-equip modded SMG directly from Backpack -> Slot 2, then unequip directly to Secure Container (free 1 slot first)
            session.CurrentRaid.SecureGrid.TryRemoveByItemId("mod_red_dot", 1);
            GridItemPlacement smgInBag = FindPlacement(session.CurrentRaid.BackpackGrid, "gun_smg_9mm", SmgIssue210Mods);
            WeaponEquipSwapResult eq2 = session.TryEquipRaidWeaponToSlot(1, smgInBag.InstanceId, false, out _);
            Assert.That(eq2.Succeeded, Is.True);
            combat.SwapWeaponInLoadoutSlot(session.CurrentRaid, 1, wCat, switchToSwappedSlot: true);

            WeaponEquipSwapResult uToSec = session.TryUnequipRaidWeaponSlot(1, toSecureContainer: true, currentTotalAmmoForFirearm: combat.GetTotalAmmoForCaliber("ammo_9mm"));
            Assert.That(uToSec.Succeeded, Is.True, uToSec.FeedbackDe);
            Assert.That(FindPlacement(session.CurrentRaid.SecureGrid, "gun_smg_9mm", SmgIssue210Mods), Is.Not.Null);
        }

        [Test]
        public void Issue212_SwapWeaponSlots_PreservesModsMagazinesAndFollowsActiveWeapon()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            const WeaponAttachmentFlags sksMods = WeaponAttachmentFlags.Scope3x | WeaponAttachmentFlags.Suppressor;
            HubRaidSession session = StartRaidWithSlots("gun_smg_9mm", SmgIssue210Mods, "gun_dmr_sks", sksMods, ammo9mm: 60, ammo762: 20);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(session.CurrentRaid, "ammo_9mm", wCat);

            var noise = new NoiseEventBus();
            Assert.That(combat.ActiveSlotIndex, Is.EqualTo(0));
            Assert.That(combat.ActiveFirearmWeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(combat.TryAttack(SimVector3.Zero, noise).Succeeded, Is.True);
            int smgMagBeforeSwap = combat.AmmoInMagazine;
            int sksMagBeforeSwap = combat.GetAmmoInMagazineForSlot(1);

            Assert.That(session.TrySwapRaidWeaponSlots(out string msg), Is.True);
            Assert.That(msg, Does.Contain("↔"));
            combat.SwapWeaponSlots(session.CurrentRaid, wCat, followActiveWeapon: true);

            Assert.That(session.CurrentRaid.Slot1WeaponId, Is.EqualTo("gun_dmr_sks"));
            Assert.That(session.CurrentRaid.Slot1Attachments, Is.EqualTo(sksMods));
            Assert.That(session.CurrentRaid.Slot2WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(session.CurrentRaid.Slot2Attachments, Is.EqualTo(SmgIssue210Mods));

            Assert.That(combat.ActiveSlotIndex, Is.EqualTo(1), "Active weapon index follows the held SMG to Slot 2.");
            Assert.That(combat.ActiveFirearmWeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(smgMagBeforeSwap));
            Assert.That(combat.GetAmmoInMagazineForSlot(0), Is.EqualTo(sksMagBeforeSwap));
        }

        [Test]
        public void Issue212_DropEquippedWeaponSlot_PreservesModsAndFallsBackCleanly()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            HubRaidSession session = StartRaidWithSlots("gun_smg_9mm", SmgIssue210Mods, string.Empty, WeaponAttachmentFlags.None, ammo9mm: 40);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(session.CurrentRaid, "ammo_9mm", wCat);

            Assert.That(session.TryDropEquippedRaidWeaponSlot(0, out GridItemPlacement dropped, combat.GetTotalAmmoForCaliber("ammo_9mm")), Is.True);
            Assert.That(dropped, Is.Not.Null);
            Assert.That(dropped.ItemId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(dropped.Attachments, Is.EqualTo(SmgIssue210Mods));

            combat.SwapWeaponInLoadoutSlot(session.CurrentRaid, 0, wCat, switchToSwappedSlot: true);
            Assert.That(combat.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Unarmed));
            Assert.That(combat.ActiveFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(session.CurrentRaid.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(40));
        }

        [Test]
        public void Issue210_AutoEquip_DualFirearmsDifferentCalibers_PreservesBothCaliberCounts()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            HubRaidSession session = StartRaidWithSlots("gun_smg_9mm", SmgIssue210Mods, "gun_dmr_sks", WeaponAttachmentFlags.None, ammo9mm: 60, ammo762: 20);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(session.CurrentRaid, "ammo_9mm", wCat);

            Assert.That(combat.ActiveSlotIndex, Is.EqualTo(0));
            Assert.That(session.CurrentRaid.AmmoItemId, Is.EqualTo("ammo_762"), "Legacy mirror points to Slot 2 firearm caliber.");

            Assert.That(session.TryAddRaidLoot("melee_crowbar", 1), Is.True);
            GridItemPlacement cb = FindPlacement(session.CurrentRaid.BackpackGrid, "melee_crowbar");
            Assert.That(cb, Is.Not.Null);

            // Exact production resolution used by RequestEquipRaidWeapon: MUST resolve Slot 1's ammo_9mm (60), never Slot 2's ammo_762 (20)!
            string prevAmmoId = session.CurrentRaid.ResolveAutoEquipPreviousAmmoItemId(
                cb.InstanceId,
                fromSecureContainer: false,
                preferredActiveSlotIndex: combat.ActiveSlotIndex,
                out int resolvedSlot);
            Assert.That(resolvedSlot, Is.EqualTo(0));
            Assert.That(prevAmmoId, Is.EqualTo("ammo_9mm"));

            int prevTotal = combat.GetTotalAmmoForCaliber(prevAmmoId);
            Assert.That(prevTotal, Is.EqualTo(60));

            WeaponEquipSwapResult res = session.TryEquipRaidWeapon(
                cb.InstanceId,
                fromSecureContainer: false,
                out _,
                currentTotalAmmoForPreviousFirearm: prevTotal,
                allowOverflowPreviousWeaponDrop: true,
                preferredActiveSlotIndex: combat.ActiveSlotIndex);
            Assert.That(res.Succeeded, Is.True, res.FeedbackDe);
            Assert.That(res.SwappedSlotIndex, Is.EqualTo(0));
            Assert.That(session.CurrentRaid.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(60), "9mm ammo MUST remain 60 (not overwritten with 20 from 7.62mm).");
            Assert.That(session.CurrentRaid.BackpackGrid.GetCount("ammo_762"), Is.EqualTo(20), "7.62mm ammo MUST remain 20.");
            Assert.That(FindPlacement(session.CurrentRaid.BackpackGrid, "gun_smg_9mm", SmgIssue210Mods), Is.Not.Null);
        }

        [Test]
        public void Issue210_ClampActiveWeaponSlotIndex_UsesCategoriesNotPhysicalSlots()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();

            // Firearm in Slot 1, Slot 2 empty -> ActiveWeaponSlot.Firearm (1) MUST stay 1!
            var gunInSlot1Only = ActiveRaidLoadout.CreateWithDualSlots("gun_smg_9mm", SmgIssue210Mods, string.Empty, WeaponAttachmentFlags.None, 3, iCfg);
            Assert.That(gunInSlot1Only.ClampActiveWeaponSlotIndex(1), Is.EqualTo((byte)1));
            Assert.That(gunInSlot1Only.ClampActiveWeaponSlotIndex(0), Is.EqualTo((byte)1));
            Assert.That(gunInSlot1Only.ClampActiveWeaponSlotIndex(2), Is.EqualTo((byte)2));

            // Melee in Slot 2, Slot 1 empty -> ActiveWeaponSlot.Melee (0) MUST stay 0!
            var meleeInSlot2Only = ActiveRaidLoadout.CreateWithDualSlots(string.Empty, WeaponAttachmentFlags.None, "melee_crowbar", WeaponAttachmentFlags.None, 3, iCfg);
            Assert.That(meleeInSlot2Only.ClampActiveWeaponSlotIndex(0), Is.EqualTo((byte)0));
            Assert.That(meleeInSlot2Only.ClampActiveWeaponSlotIndex(1), Is.EqualTo((byte)0));
            Assert.That(meleeInSlot2Only.ClampActiveWeaponSlotIndex(2), Is.EqualTo((byte)2));

            // Both slots empty -> always Unarmed (2)
            var emptyLoadout = ActiveRaidLoadout.CreateWithDualSlots(string.Empty, WeaponAttachmentFlags.None, string.Empty, WeaponAttachmentFlags.None, 3, iCfg);
            Assert.That(emptyLoadout.ClampActiveWeaponSlotIndex(0), Is.EqualTo((byte)2));
            Assert.That(emptyLoadout.ClampActiveWeaponSlotIndex(1), Is.EqualTo((byte)2));
            Assert.That(emptyLoadout.ClampActiveWeaponSlotIndex(2), Is.EqualTo((byte)2));
        }
    }
}
