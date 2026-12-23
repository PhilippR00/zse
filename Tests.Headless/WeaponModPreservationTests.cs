using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Core.Simulation.Tests
{
    [TestFixture]
    public sealed class WeaponModPreservationTests
    {
        private const WeaponAttachmentFlags SksFullMods =
            WeaponAttachmentFlags.Suppressor |
            WeaponAttachmentFlags.Scope3x |
            WeaponAttachmentFlags.ExtendedMagazine |
            WeaponAttachmentFlags.TacticalLight |
            WeaponAttachmentFlags.Bipod |
            WeaponAttachmentFlags.TacticalStock;

        private static GridItemPlacement FindPlacement(InventoryGrid grid, string itemId, WeaponAttachmentFlags? exactMods = null)
        {
            for (int i = 0; i < grid.Placements.Count; i++)
            {
                GridItemPlacement p = grid.Placements[i];
                if (p != null &&
                    p.ItemId == itemId &&
                    (!exactMods.HasValue || p.Attachments == exactMods.Value))
                {
                    return p;
                }
            }

            return null;
        }

        private static HubRaidSession StartRaidWithModdedSks(WeaponCatalogConfig wCat, int ammo762 = 30)
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(cfg, weaponCatalog: wCat);

            session.Profile.AddToStash("gun_dmr_sks", 1);
            session.Profile.AddToStash("ammo_762", ammo762);
            session.Profile.AddToStash("mod_suppressor", 1);
            session.Profile.AddToStash("mod_scope_3x", 1);
            session.Profile.AddToStash("mod_extended_mag", 1);
            session.Profile.AddToStash("mod_tactical_light", 1);
            session.Profile.AddToStash("mod_bipod", 1);
            session.Profile.AddToStash("mod_tactical_stock", 1);

            Assert.That(session.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_dmr_sks").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_suppressor").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_scope_3x").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_extended_mag").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_tactical_light").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_bipod").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_tactical_stock").Succeeded, Is.True);
            Assert.That(session.Profile.EquippedFirearmAttachments, Is.EqualTo(SksFullMods));

            LoadoutSelection sel = session.CreateCurrentLoadoutSelection(
                takeMelee: true,
                takeFirearm: true,
                ammoCount: ammo762,
                putAntidoteInSecureContainer: false,
                bandageCount: 0,
                medkitCount: 0,
                foodCount: 0,
                waterCount: 0);
            Assert.That(session.TryStartRaid(sel), Is.True);
            Assert.That(session.CurrentRaid.FirearmWeaponId, Is.EqualTo("gun_dmr_sks"));
            Assert.That(session.CurrentRaid.FirearmAttachments, Is.EqualTo(SksFullMods));
            return session;
        }

        [Test]
        public void ModdedSks_SwapToBackpack_Drop_Pickup_ReEquip_PreservesAllModsAndStats()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            HubRaidSession session = StartRaidWithModdedSks(wCat, ammo762: 30);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(session.CurrentRaid, session.CurrentRaid.AmmoItemId, wCat);

            WeaponStatsSnapshot baseSks = wCat.BuildWeaponStatsSnapshot("gun_dmr_sks", WeaponAttachmentFlags.None);
            WeaponStatsSnapshot initialModdedStats = combat.GetWeaponStatsSnapshot(ActiveWeaponSlot.Firearm);
            int expectedModdedMag = combat.ActiveFirearmMagazineCapacity;
            float expectedSuppressedNoise = initialModdedStats.NoiseRadiusMeters;
            Assert.That(expectedModdedMag, Is.GreaterThan(baseSks.MagazineCapacity));
            Assert.That(expectedSuppressedNoise, Is.LessThan(baseSks.NoiseRadiusMeters));
            Assert.That(initialModdedStats.HasTacticalLight, Is.True);

            // 1. Loot stock shotgun and swap -> modded SKS moves to Backpack keeping all mods
            Assert.That(session.TryAddRaidLoot("gun_shotgun_12g", 1), Is.True);
            GridItemPlacement shotgunInBag = FindPlacement(session.CurrentRaid.BackpackGrid, "gun_shotgun_12g", WeaponAttachmentFlags.None);
            Assert.That(shotgunInBag, Is.Not.Null);

            WeaponEquipSwapResult toShotgun = session.TryEquipRaidWeapon(
                shotgunInBag.InstanceId,
                fromSecureContainer: false,
                out GridItemPlacement overflow1,
                currentTotalAmmoForPreviousFirearm: combat.TotalAmmo);
            Assert.That(toShotgun.Succeeded, Is.True, toShotgun.FeedbackDe);
            Assert.That(overflow1, Is.Null);
            Assert.That(session.CurrentRaid.FirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));

            combat.SwapActiveWeaponInRaid(session.CurrentRaid, toShotgun.SwappedSlot, wCat, switchToSwappedSlot: true);
            Assert.That(combat.ActiveFirearmWeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(combat.ActiveFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));

            // 2. Drop modded SKS from Backpack to world -> simulate World-Drop pickup with attachments
            GridItemPlacement sksInBag = FindPlacement(session.CurrentRaid.BackpackGrid, "gun_dmr_sks", SksFullMods);
            Assert.That(sksInBag, Is.Not.Null);
            Assert.That(session.TryDropRaidItem(sksInBag.InstanceId, fromSecureContainer: false, out GridItemPlacement dropped), Is.True);
            Assert.That(dropped.ItemId, Is.EqualTo("gun_dmr_sks"));
            Assert.That(dropped.Attachments, Is.EqualTo(SksFullMods));
            Assert.That(session.CurrentRaid.BackpackGrid.GetCount("gun_dmr_sks"), Is.EqualTo(0));

            Assert.That(session.TryAddRaidLoot(dropped.ItemId, dropped.Quantity, preferSecureContainer: false, attachments: dropped.Attachments), Is.True);
            GridItemPlacement rePickedSks = FindPlacement(session.CurrentRaid.BackpackGrid, "gun_dmr_sks", SksFullMods);
            Assert.That(rePickedSks, Is.Not.Null, "Picked-up world drop must preserve all WeaponAttachmentFlags.");

            // 3. Re-equip modded SKS -> mods, mag capacity, noise radius, and tactical light all return
            WeaponEquipSwapResult backToSks = session.TryEquipRaidWeapon(
                rePickedSks.InstanceId,
                fromSecureContainer: false,
                out GridItemPlacement overflow2,
                currentTotalAmmoForPreviousFirearm: combat.TotalAmmo);
            Assert.That(backToSks.Succeeded, Is.True, backToSks.FeedbackDe);
            Assert.That(overflow2, Is.Null);
            Assert.That(session.CurrentRaid.FirearmWeaponId, Is.EqualTo("gun_dmr_sks"));
            Assert.That(session.CurrentRaid.FirearmAttachments, Is.EqualTo(SksFullMods));

            combat.SwapActiveWeaponInRaid(session.CurrentRaid, backToSks.SwappedSlot, wCat, switchToSwappedSlot: true);
            WeaponStatsSnapshot reEquippedStats = combat.GetWeaponStatsSnapshot(ActiveWeaponSlot.Firearm);
            Assert.That(combat.ActiveFirearmAttachments, Is.EqualTo(SksFullMods));
            Assert.That(combat.ActiveFirearmMagazineCapacity, Is.EqualTo(expectedModdedMag));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(expectedModdedMag));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(30 - expectedModdedMag));
            Assert.That(reEquippedStats.NoiseRadiusMeters, Is.EqualTo(expectedSuppressedNoise).Within(0.01f));
            Assert.That(reEquippedStats.HasTacticalLight, Is.True);
        }

        [Test]
        public void ModdedSks_OverflowDropOnFullBackpack_PreservesModsThroughPickupAndReEquip()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            HubRaidSession session = StartRaidWithModdedSks(wCat, ammo762: 20);
            ItemsAndLoadoutsConfig cfg = session.Config;

            // Clear backpack and place a 2x1 pistol, then fill every single remaining cell so 4x1 SKS MUST overflow-drop.
            session.CurrentRaid.BackpackGrid.Clear();
            Assert.That(session.CurrentRaid.BackpackGrid.TryPlaceNew("gun_pistol_9mm", 1, 0, 0, false, cfg, out GridItemPlacement pistol), Is.True);
            for (int y = 0; y < session.CurrentRaid.BackpackGrid.Height; y++)
            {
                for (int x = 0; x < session.CurrentRaid.BackpackGrid.Width; x++)
                {
                    if (session.CurrentRaid.BackpackGrid.GetItemAtCell(x, y) == null)
                    {
                        Assert.That(session.CurrentRaid.BackpackGrid.TryPlaceNew("loot_bandage", 1, x, y, false, cfg, out _), Is.True);
                    }
                }
            }

            Assert.That(session.CurrentRaid.BackpackGrid.FreeCells, Is.EqualTo(0));

            WeaponEquipSwapResult swapOverflow = session.TryEquipRaidWeapon(
                pistol.InstanceId,
                fromSecureContainer: false,
                out GridItemPlacement overflowDrop,
                allowOverflowPreviousWeaponDrop: true);
            Assert.That(swapOverflow.Succeeded, Is.True);
            Assert.That(swapOverflow.PreviousWeaponPlacedInGrid, Is.False);
            Assert.That(overflowDrop, Is.Not.Null);
            Assert.That(overflowDrop.ItemId, Is.EqualTo("gun_dmr_sks"));
            Assert.That(overflowDrop.Attachments, Is.EqualTo(SksFullMods));

            // Make space for the dropped 4x1 SKS, pick it up, and re-equip it.
            session.CurrentRaid.BackpackGrid.Clear();
            Assert.That(session.TryAddRaidLoot(overflowDrop.ItemId, overflowDrop.Quantity, false, overflowDrop.Attachments), Is.True);
            GridItemPlacement pickedSks = FindPlacement(session.CurrentRaid.BackpackGrid, "gun_dmr_sks", SksFullMods);
            Assert.That(pickedSks, Is.Not.Null);

            WeaponEquipSwapResult reEquip = session.TryEquipRaidWeapon(pickedSks.InstanceId, false, out _);
            Assert.That(reEquip.Succeeded, Is.True);
            Assert.That(session.CurrentRaid.FirearmWeaponId, Is.EqualTo("gun_dmr_sks"));
            Assert.That(session.CurrentRaid.FirearmAttachments, Is.EqualTo(SksFullMods));
        }

        [Test]
        public void ModdedSks_SecureContainerTransferRotateAndDirectEquip_PreservesAllMods()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(cfg, weaponCatalog: wCat);
            session.Profile.RestoreFromSave(
                session.Profile.Credits,
                session.Profile.Xp,
                session.Profile.RaidsCompleted,
                session.Profile.RaidsExtracted,
                session.Profile.RaidsDied,
                session.Profile.IsInfectedInHub,
                secureContainerCapacity: 3,
                stash: session.Profile.Stash.ToSortedList(),
                backpackGridWidth: 6,
                backpackGridHeight: 5,
                secureGridWidth: 4,
                secureGridHeight: 4);
            Assert.That(session.TryStartRaid(new LoadoutSelection(true, true, 0, false, 0, 0, 0, 0)), Is.True);

            // Add modded SKS directly into raid (e.g., from a looted weapon drop)
            Assert.That(session.TryAddRaidLoot("gun_dmr_sks", 1, preferSecureContainer: false, attachments: SksFullMods), Is.True);
            GridItemPlacement bpSks = FindPlacement(session.CurrentRaid.BackpackGrid, "gun_dmr_sks", SksFullMods);
            Assert.That(bpSks, Is.Not.Null);

            // Transfer into Secure Container -> rotate -> transfer back -> transfer to Secure again -> equip directly from Secure
            Assert.That(session.TryTransferRaidItem(bpSks.InstanceId, fromSecureContainer: false), Is.True);
            GridItemPlacement secSks = FindPlacement(session.CurrentRaid.SecureGrid, "gun_dmr_sks", SksFullMods);
            Assert.That(secSks, Is.Not.Null);
            Assert.That(session.TryRotateRaidItem(inSecureContainer: true, secSks.InstanceId), Is.True);
            Assert.That(secSks.Attachments, Is.EqualTo(SksFullMods));

            Assert.That(session.TryTransferRaidItem(secSks.InstanceId, fromSecureContainer: true), Is.True);
            GridItemPlacement bpSksAgain = FindPlacement(session.CurrentRaid.BackpackGrid, "gun_dmr_sks", SksFullMods);
            Assert.That(bpSksAgain, Is.Not.Null);

            Assert.That(session.TryTransferRaidItem(bpSksAgain.InstanceId, fromSecureContainer: false), Is.True);
            GridItemPlacement secSksFinal = FindPlacement(session.CurrentRaid.SecureGrid, "gun_dmr_sks", SksFullMods);
            Assert.That(secSksFinal, Is.Not.Null);

            WeaponEquipSwapResult equipFromSecure = session.TryEquipRaidWeapon(secSksFinal.InstanceId, fromSecureContainer: true, out _);
            Assert.That(equipFromSecure.Succeeded, Is.True, equipFromSecure.FeedbackDe);
            Assert.That(session.CurrentRaid.FirearmWeaponId, Is.EqualTo("gun_dmr_sks"));
            Assert.That(session.CurrentRaid.FirearmAttachments, Is.EqualTo(SksFullMods));
        }

        [Test]
        public void TryDropItemWithAttachments_RemovesExactMatchingCopy_WhenStockAndModdedCopiesCoexist()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            HubRaidSession session = StartRaidWithModdedSks(wCat, ammo762: 0);
            session.CurrentRaid.BackpackGrid.Clear();

            Assert.That(session.TryAddRaidLoot("gun_dmr_sks", 1, false, WeaponAttachmentFlags.None), Is.True);
            Assert.That(session.TryAddRaidLoot("gun_dmr_sks", 1, false, SksFullMods), Is.True);
            Assert.That(session.CurrentRaid.BackpackGrid.GetCount("gun_dmr_sks"), Is.EqualTo(2));

            // Dropping the modded copy MUST remove ONLY the modded instance, leaving the stock copy untouched.
            Assert.That(session.CurrentRaid.TryDropItemWithAttachments("gun_dmr_sks", 1, SksFullMods, out WeaponAttachmentFlags removedModded), Is.True);
            Assert.That(removedModded, Is.EqualTo(SksFullMods));
            Assert.That(FindPlacement(session.CurrentRaid.BackpackGrid, "gun_dmr_sks", WeaponAttachmentFlags.None), Is.Not.Null);
            Assert.That(FindPlacement(session.CurrentRaid.BackpackGrid, "gun_dmr_sks", SksFullMods), Is.Null);

            // Re-add modded copy, then drop stock copy (None) -> MUST remove ONLY the stock copy!
            Assert.That(session.TryAddRaidLoot("gun_dmr_sks", 1, false, SksFullMods), Is.True);
            Assert.That(session.CurrentRaid.TryDropItemWithAttachments("gun_dmr_sks", 1, WeaponAttachmentFlags.None, out WeaponAttachmentFlags removedStock), Is.True);
            Assert.That(removedStock, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(FindPlacement(session.CurrentRaid.BackpackGrid, "gun_dmr_sks", SksFullMods), Is.Not.Null);
            Assert.That(FindPlacement(session.CurrentRaid.BackpackGrid, "gun_dmr_sks", WeaponAttachmentFlags.None), Is.Null);

            // Insufficient quantity -> returns false with zero mutations.
            Assert.That(session.CurrentRaid.BackpackGrid.TryRemoveByItemIdWithAttachments("gun_dmr_sks", 2, SksFullMods, out WeaponAttachmentFlags noneRemoved), Is.False);
            Assert.That(noneRemoved, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(session.CurrentRaid.BackpackGrid.GetCount("gun_dmr_sks"), Is.EqualTo(1));
        }

        [Test]
        public void InventoryGrid_ExportImportAndWeight_PreserveAttachmentsOnLootedFirearms()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var grid = new InventoryGrid(6, 5);

            Assert.That(grid.TryAutoAdd("gun_dmr_sks", 1, cfg, WeaponAttachmentFlags.None), Is.True);
            float stockWeight = grid.ComputeTotalWeightKg(cfg, wCat);

            grid.Clear();
            Assert.That(grid.TryAutoAdd("gun_dmr_sks", 1, cfg, SksFullMods), Is.True);
            float moddedWeight = grid.ComputeTotalWeightKg(cfg, wCat);
            Assert.That(moddedWeight, Is.GreaterThan(stockWeight));

            var exported = grid.ExportPlacements();
            var restored = new InventoryGrid(6, 5);
            restored.ImportPlacements(exported, null, cfg);
            GridItemPlacement placed = FindPlacement(restored, "gun_dmr_sks", SksFullMods);
            Assert.That(placed, Is.Not.Null);
            Assert.That(restored.ComputeTotalWeightKg(cfg, wCat), Is.EqualTo(moddedWeight).Within(0.001f));
        }

        [Test]
        public void AbortRaidAndExtraction_PreserveAttachmentsOnDroppedAndRePickedSks()
        {
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            HubRaidSession session = StartRaidWithModdedSks(wCat, ammo762: 10);

            Assert.That(session.TryAddRaidLoot("gun_shotgun_12g", 1), Is.True);
            GridItemPlacement sg = FindPlacement(session.CurrentRaid.BackpackGrid, "gun_shotgun_12g");
            Assert.That(session.TryEquipRaidWeapon(sg.InstanceId, false, out _).Succeeded, Is.True);

            GridItemPlacement sks = FindPlacement(session.CurrentRaid.BackpackGrid, "gun_dmr_sks", SksFullMods);
            Assert.That(session.TryDropRaidItem(sks.InstanceId, false, out GridItemPlacement dropped), Is.True);
            Assert.That(session.TryAddRaidLoot(dropped.ItemId, dropped.Quantity, false, dropped.Attachments), Is.True);

            Assert.That(session.AbortRaidSafelyToHub(), Is.True);
            Assert.That(session.Profile.GetBoundAttachmentsForWeapon("gun_dmr_sks"), Is.EqualTo(SksFullMods));
        }
    }
}
