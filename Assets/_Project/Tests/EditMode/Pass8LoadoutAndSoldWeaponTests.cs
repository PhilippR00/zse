using System;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// Regression tests for GitHub Issues #1 (sold equipped weapon automatically removed from
    /// Einsatz-Loadout with mounted mods safely returned to Stash) and #8 (Hub Loadout grid packing
    /// for meds/food/water/unlimited ammo without 12-step or MaxAmmoPerRaid cap).
    /// </summary>
    [TestFixture]
    public sealed class Pass8LoadoutAndSoldWeaponTests
    {
        [Test]
        public void Issue01_SellingEquippedFirearm_ClearsSelectedFirearm_AndReturnsMountedModsToStash()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig weaponCfg = WeaponCatalogConfig.Default();
            TraderCatalogConfig traderCfg = TraderCatalogConfig.Default();
            var session = new HubRaidSession(itemsCfg, weaponCatalog: weaponCfg);

            // Give player 1x 9mm SMG + 2 mods, select SMG, attach both mods
            session.Profile.AddToStash("gun_smg_9mm", 1);
            session.Profile.AddToStash("mod_suppressor", 1);
            session.Profile.AddToStash("mod_extended_mag", 1);

            Assert.That(session.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_smg_9mm").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_suppressor").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_extended_mag").Succeeded, Is.True);
            Assert.That(session.Profile.SelectedFirearmWeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(session.Profile.EquippedFirearmAttachments,
                Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.ExtendedMagazine));
            Assert.That(session.Profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(0));
            Assert.That(session.Profile.Stash.GetCount("mod_extended_mag"), Is.EqualTo(0));

            // Sell the SMG at the Quartermaster
            TradeTransactionResult sale = TraderService.TrySellFromStash(
                session.Profile,
                "trader_quartermaster",
                "gun_smg_9mm",
                1,
                traderCfg,
                itemsCfg,
                weaponCatalog: weaponCfg);

            Assert.That(sale.Succeeded, Is.True, sale.MessageDe);
            Assert.That(session.Profile.Stash.GetCount("gun_smg_9mm"), Is.EqualTo(0));
            Assert.That(session.Profile.SelectedFirearmWeaponId, Is.EqualTo(string.Empty),
                "Sold firearm must be cleared from SelectedFirearmWeaponId immediately.");
            Assert.That(session.Profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None),
                "Mounted mods must be cleared from the sold firearm.");
            Assert.That(session.Profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(1),
                "Suppressor mounted on sold firearm must be safely returned to Stash.");
            Assert.That(session.Profile.Stash.GetCount("mod_extended_mag"), Is.EqualTo(1),
                "Extended mag mounted on sold firearm must be safely returned to Stash.");

            LoadoutSelection loadout = session.CreateCurrentLoadoutSelection(takeMelee: true, takeFirearm: true);
            Assert.That(loadout.TakeFirearm, Is.False);
            Assert.That(loadout.FirearmWeaponId, Is.EqualTo(string.Empty));
        }

        [Test]
        public void Issue01_SellingEquippedMelee_ClearsMeleeSlot_AndPersistsEmptyAcrossSaveReload()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig weaponCfg = WeaponCatalogConfig.Default();
            TraderCatalogConfig traderCfg = TraderCatalogConfig.Default();
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord rec = catalog.CreateProfile("SalesTest", itemsCfg, new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(rec, itemsCfg);
            session.ConfigureWeaponCatalog(weaponCfg);

            // Sell all crowbars (starting stash has 2)
            TradeTransactionResult sale = TraderService.TrySellFromStash(
                session.Profile,
                "trader_quartermaster",
                "melee_crowbar",
                2,
                traderCfg,
                itemsCfg,
                weaponCatalog: weaponCfg);

            Assert.That(sale.Succeeded, Is.True);
            Assert.That(session.Profile.SelectedMeleeWeaponId, Is.EqualTo(string.Empty));

            LoadoutSelection loadout = session.CreateCurrentLoadoutSelection(takeMelee: true, takeFirearm: true);
            catalog.UpdateProfileFromSession(rec.ProfileId, session, loadout, rec.SelectedSectorId, rec.PreferredTimeOfDay, DateTime.UtcNow);
            string json = ProfileSaveSerializer.SerializeProfile(rec);
            ProfileSaveRecord reloaded = ProfileSaveSerializer.DeserializeProfile(json);
            HubRaidSession session2 = catalog.ApplyProfileToSession(reloaded, itemsCfg);

            Assert.That(session2.Profile.SelectedMeleeWeaponId, Is.EqualTo(string.Empty),
                "Cleared melee weapon slot must survive save/reload without falling back to crowbar.");
            Assert.That(reloaded.LastLoadout.TakeMelee, Is.False);
        }

        [Test]
        public void Issue08_HubLoadoutGridPacking_SupportsMedsFoodWaterAndUnlimitedAmmo_AndTransfersExactPlacementsToRaid()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(itemsCfg);

            // Give player plenty of 9mm ammo (120 rounds > legacy 48 MaxAmmoPerRaid cap!) + medkit + food + water
            session.Profile.AddToStash("ammo_9mm", 72); // total 48 + 72 = 120
            Assert.That(session.Profile.Stash.GetCount("ammo_9mm"), Is.EqualTo(120));

            // Pack 95 rounds (arbitrary non-12-step, > 48!) + Medkit + Canned Food + Water + Bandage into Backpack
            Assert.That(session.Profile.TryPackItemFromStashToLoadout("ammo_9mm", 95, toSecureContainer: false), Is.True);
            Assert.That(session.Profile.TryPackItemFromStashToLoadout("loot_med_kit", 1, toSecureContainer: false), Is.True);
            Assert.That(session.Profile.TryPackItemFromStashToLoadout("loot_canned_food", 2, toSecureContainer: false), Is.True);
            Assert.That(session.Profile.TryPackItemFromStashToLoadout("loot_water_bottle", 1, toSecureContainer: false), Is.True);
            Assert.That(session.Profile.TryPackItemFromStashToLoadout("med_bandage", 1, toSecureContainer: false), Is.True);

            // Pack Antidote into Secure Container
            Assert.That(session.Profile.TryPackItemFromStashToLoadout("med_antidote", 1, toSecureContainer: true), Is.True);

            Assert.That(session.Profile.Stash.GetCount("ammo_9mm"), Is.EqualTo(25));
            Assert.That(session.Profile.LoadoutBackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(95));
            Assert.That(session.Profile.LoadoutBackpackGrid.GetCount("loot_med_kit"), Is.EqualTo(1));
            Assert.That(session.Profile.LoadoutBackpackGrid.GetCount("loot_canned_food"), Is.EqualTo(2));
            Assert.That(session.Profile.LoadoutBackpackGrid.GetCount("loot_water_bottle"), Is.EqualTo(1));
            Assert.That(session.Profile.LoadoutSecureGrid.GetCount("med_antidote"), Is.EqualTo(1));

            // Weight includes all packed backpack + secure items
            LoadoutSelection loadout = session.CreateCurrentLoadoutSelection(takeMelee: true, takeFirearm: true);
            float previewWeight = itemsCfg.ComputeLoadoutPreviewWeightKg(loadout, session.Profile);
            Assert.That(previewWeight, Is.GreaterThan(itemsCfg.BaseGearWeightKg + 4.0f));

            // Save & reload preserves packed Hub loadout grids
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord rec = catalog.CreateProfile("PackTest", itemsCfg, DateTime.UtcNow);
            catalog.UpdateProfileFromSession(rec.ProfileId, session, loadout, rec.SelectedSectorId, rec.PreferredTimeOfDay, DateTime.UtcNow);
            string json = ProfileSaveSerializer.SerializeProfile(rec);
            ProfileSaveRecord reloadedRec = ProfileSaveSerializer.DeserializeProfile(json);
            HubRaidSession reloadedSession = catalog.ApplyProfileToSession(reloadedRec, itemsCfg);

            Assert.That(reloadedSession.Profile.LoadoutBackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(95));
            Assert.That(reloadedSession.Profile.LoadoutBackpackGrid.GetCount("loot_med_kit"), Is.EqualTo(1));
            Assert.That(reloadedSession.Profile.LoadoutSecureGrid.GetCount("med_antidote"), Is.EqualTo(1));

            // Start raid: exact packed items move into CurrentRaid without losing a single bullet or item
            Assert.That(reloadedSession.TryStartRaid(loadout), Is.True);
            Assert.That(reloadedSession.CurrentRaid.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(95),
                "All 95 packed rounds must enter the raid with no artificial MaxAmmoPerRaid cap.");
            Assert.That(reloadedSession.CurrentRaid.BackpackGrid.GetCount("loot_med_kit"), Is.EqualTo(1));
            Assert.That(reloadedSession.CurrentRaid.BackpackGrid.GetCount("loot_canned_food"), Is.EqualTo(2));
            Assert.That(reloadedSession.CurrentRaid.BackpackGrid.GetCount("loot_water_bottle"), Is.EqualTo(1));
            Assert.That(reloadedSession.CurrentRaid.BackpackGrid.GetCount("med_bandage"), Is.EqualTo(1));
            Assert.That(reloadedSession.CurrentRaid.SecureGrid.GetCount("med_antidote"), Is.EqualTo(1));
            Assert.That(reloadedSession.Profile.HasPackedHubLoadoutItems, Is.False,
                "Hub loadout grids must be emptied once transferred into the active raid.");
        }

        [Test]
        public void Issue08_UnpackSplitAndMove_BetweenStashAndLoadoutGrids_IsAtomic()
        {
            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(itemsCfg);

            // Pack 48x 9mm into backpack, split stack in half (24 + 24), then unpack one half back to Stash
            Assert.That(session.Profile.TryPackItemFromStashToLoadout("ammo_9mm", 48, toSecureContainer: false), Is.True);
            Assert.That(session.Profile.Stash.GetCount("ammo_9mm"), Is.EqualTo(0));

            GridItemPlacement bpStack = session.Profile.LoadoutBackpackGrid.Placements[0];
            Assert.That(session.Profile.TrySplitInLoadoutGrid(false, bpStack.InstanceId, out GridItemPlacement splitStack), Is.True);
            Assert.That(bpStack.Quantity, Is.EqualTo(24));
            Assert.That(splitStack.Quantity, Is.EqualTo(24));

            Assert.That(session.Profile.TryUnpackLoadoutInstanceToStash(splitStack.InstanceId, fromSecureContainer: false), Is.True);
            Assert.That(session.Profile.LoadoutBackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(24));
            Assert.That(session.Profile.Stash.GetCount("ammo_9mm"), Is.EqualTo(24));
        }
    }
}
