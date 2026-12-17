using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class Pass4BugfixSimulationTests
    {
        [Test]
        public void Bug048_ApplyReplicatedParticipantSnapshot_MirrorsVitalsAmmoAndWeaponSlotDeterministically()
        {
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetForRaid(hasMelee: true, hasFirearm: true, totalAmmo: 36);
            Assert.That(combat.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Melee));

            bool slotChanged = combat.ApplyReplicatedParticipantSnapshot(
                currentHp: 64,
                maxHp: 100,
                legStamina: 42.5f,
                armStamina: 77.0f,
                ammoInMag: 9,
                ammoReserve: 24,
                targetSlot: ActiveWeaponSlot.Firearm);

            Assert.That(slotChanged, Is.True);
            Assert.That(combat.CurrentHp, Is.EqualTo(64));
            Assert.That(combat.EffectiveMaxHp, Is.EqualTo(100));
            Assert.That(combat.CurrentMoveStamina, Is.EqualTo(42.5f).Within(0.01f));
            Assert.That(combat.CurrentCombatStamina, Is.EqualTo(77.0f).Within(0.01f));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(9));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(24));
            Assert.That(combat.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Firearm));

            // Repeated identical slot reports slotChanged == false
            bool unchanged = combat.ApplyReplicatedParticipantSnapshot(
                currentHp: 64,
                maxHp: 100,
                legStamina: 42.5f,
                armStamina: 77.0f,
                ammoInMag: 8,
                ammoReserve: 24,
                targetSlot: ActiveWeaponSlot.Firearm);
            Assert.That(unchanged, Is.False);
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(8));
        }

        [Test]
        public void Bug044_InventoryGrid_AllowsSelfOverlapMove_CrossGridTransfer_AndStackMerge()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(cfg);
            Assert.That(session.TryStartRaid(cfg.CreateDefaultLoadoutSelection()), Is.True);

            // Place a 3x1 shotgun at (0,3) and move it 1 cell right to (1,3) -> overlaps own old footprint!
            Assert.That(session.CurrentRaid.BackpackGrid.TryPlaceNew("gun_shotgun_12g", 1, 0, 3, false, cfg, out GridItemPlacement sg), Is.True);
            Assert.That(session.TryMoveRaidItem(false, sg.InstanceId, 1, 3, false), Is.True,
                "Moving a 3x1 weapon by 1 cell right (overlapping own old footprint) must succeed.");
            Assert.That(sg.X, Is.EqualTo(1));
            Assert.That(sg.Y, Is.EqualTo(3));

            // Rotate during move into vertical (1x3) at (5,1)
            Assert.That(session.TryMoveRaidItem(false, sg.InstanceId, 5, 1, true), Is.True);
            Assert.That(sg.IsRotated, Is.True);
            Assert.That(sg.Width, Is.EqualTo(1));
            Assert.That(sg.Height, Is.EqualTo(3));

            // Stack merge of two bandage stacks in Backpack
            Assert.That(session.CurrentRaid.BackpackGrid.TryPlaceNew("med_bandage", 1, 0, 4, false, cfg, out GridItemPlacement b1), Is.True);
            Assert.That(session.CurrentRaid.BackpackGrid.TryPlaceNew("med_bandage", 1, 1, 4, false, cfg, out GridItemPlacement b2), Is.True);
            Assert.That(session.TryMoveRaidItem(false, b1.InstanceId, 1, 4, false), Is.True);
            Assert.That(b2.Quantity, Is.EqualTo(2));
            Assert.That(session.CurrentRaid.BackpackGrid.FindByInstanceId(b1.InstanceId), Is.Null);

            // Transfer 2x1 medkit into Secure Container at row 1 (0,1) and back
            Assert.That(session.CurrentRaid.BackpackGrid.TryPlaceNew("loot_med_kit", 1, 2, 4, false, cfg, out GridItemPlacement med), Is.True);
            Assert.That(session.TryTransferRaidItem(med.InstanceId, false, 0, 1, false), Is.True);
            Assert.That(session.CurrentRaid.SecureGrid.GetCount("loot_med_kit"), Is.EqualTo(1));
            GridItemPlacement secMed = session.CurrentRaid.SecureGrid.GetItemAtCell(0, 1);
            Assert.That(secMed, Is.Not.Null);
            Assert.That(session.TryTransferRaidItem(secMed.InstanceId, true, 2, 4, false), Is.True);
            Assert.That(session.CurrentRaid.SecureGrid.GetCount("loot_med_kit"), Is.EqualTo(0));
            Assert.That(session.CurrentRaid.BackpackGrid.GetItemAtCell(2, 4)?.ItemId, Is.EqualTo("loot_med_kit"));
        }

        [Test]
        public void Bug045_TryEquipRaidWeapon_MeleeAndFirearmSwap_PreservesVitalsAmmoAndModsAtomically()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(cfg, weaponCatalog: wCat);

            // Start raid with Crowbar + 9mm Pistol (with Suppressor + Optic mounted!) + 24x 9mm ammo
            session.Profile.AddToStash("mod_suppressor", 1);
            session.Profile.AddToStash("mod_red_dot", 1);
            Assert.That(session.TryAttachMod("mod_suppressor").Succeeded, Is.True);
            Assert.That(session.TryAttachMod("mod_red_dot").Succeeded, Is.True);
            Assert.That(session.TryStartRaid(session.CreateCurrentLoadoutSelection(ammoCount: 24)), Is.True);

            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(session.CurrentRaid, session.CurrentRaid.AmmoItemId, wCat);

            // Simulate mid-raid state: damaged HP, lowered stamina, fired 4 shots of 9mm (20 total left: 8 in mag + 12 reserve)
            combat.ApplyDamage(37);
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            var noise = new NoiseEventBus();
            for (int i = 0; i < 4; i++)
            {
                combat.Tick(0.4, false, false, SimVector3.Zero, noise);
                Assert.That(combat.TryAttack(SimVector3.Zero, noise).Succeeded, Is.True);
            }
            int hpBefore = combat.CurrentHp;
            int total9mmBefore = combat.TotalAmmo;
            Assert.That(total9mmBefore, Is.EqualTo(20));

            // 1) Find Fire Axe (1x3) in backpack -> equip -> swaps with Crowbar (1x2) cleanly into freed space!
            Assert.That(session.TryAddRaidLoot("melee_fire_axe", 1), Is.True);
            GridItemPlacement axeTile = FindPlacement(session.CurrentRaid.BackpackGrid, "melee_fire_axe");
            Assert.That(axeTile, Is.Not.Null);

            WeaponEquipSwapResult meleeRes = session.TryEquipRaidWeapon(
                axeTile.InstanceId,
                fromSecureContainer: false,
                out GridItemPlacement meleeOverflow);
            Assert.That(meleeRes.Succeeded, Is.True, meleeRes.FeedbackDe);
            Assert.That(meleeOverflow, Is.Null);
            Assert.That(session.CurrentRaid.MeleeWeaponId, Is.EqualTo("melee_fire_axe"));
            Assert.That(session.CurrentRaid.BackpackGrid.GetCount("melee_crowbar"), Is.EqualTo(1));
            Assert.That(session.CurrentRaid.BackpackGrid.GetCount("melee_fire_axe"), Is.EqualTo(0));

            combat.SwapActiveWeaponInRaid(session.CurrentRaid, meleeRes.SwappedSlot, wCat, switchToSwappedSlot: true);
            Assert.That(combat.ActiveMeleeWeaponId, Is.EqualTo("melee_fire_axe"));
            Assert.That(combat.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Melee));
            Assert.That(combat.CurrentHp, Is.EqualTo(hpBefore), "Weapon swap must NOT reset HP.");

            // 2) Find 12G Shotgun (3x1) + 10x 12G shells -> equip -> 9mm ammo reconciled to 20, Pistol placed in grid,
            //    caliber switched to ammo_12g, incompatible mods (if any) preserved in backpack (0 mods lost)!
            Assert.That(session.TryAddRaidLoot("gun_shotgun_12g", 1), Is.True);
            Assert.That(session.TryAddRaidLoot("ammo_12g", 10), Is.True);
            GridItemPlacement sgTile = FindPlacement(session.CurrentRaid.BackpackGrid, "gun_shotgun_12g");
            Assert.That(sgTile, Is.Not.Null);

            WeaponEquipSwapResult gunRes = session.TryEquipRaidWeapon(
                sgTile.InstanceId,
                fromSecureContainer: false,
                out GridItemPlacement gunOverflow,
                currentTotalAmmoForPreviousFirearm: combat.TotalAmmo,
                allowOverflowPreviousWeaponDrop: false);
            Assert.That(gunRes.Succeeded, Is.True, gunRes.FeedbackDe);
            Assert.That(gunOverflow, Is.Null);
            Assert.That(session.CurrentRaid.FirearmWeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(session.CurrentRaid.AmmoItemId, Is.EqualTo("ammo_12g"));
            Assert.That(session.CurrentRaid.BackpackGrid.GetCount("gun_pistol_9mm"), Is.EqualTo(1));
            Assert.That(session.CurrentRaid.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(20),
                "Previous firearm's magazine + reserve 9mm ammo must be cleanly preserved in backpack.");

            // Issue #18: Mods stay bound to their own weapon! Freshly looted shotgun starts unmodded,
            // while the previously equipped pistol in the backpack retains its Suppressor + Optic (zero mods lost!).
            GridItemPlacement pistolInBag = FindPlacement(session.CurrentRaid.BackpackGrid, "gun_pistol_9mm");
            Assert.That(pistolInBag, Is.Not.Null);
            Assert.That(session.CurrentRaid.FirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None),
                "Freshly looted shotgun must NOT inherit mods from the previous pistol.");
            Assert.That(pistolInBag.Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic),
                "Pistol's mounted Suppressor & Optic must remain bound to the pistol inside the backpack.");

            combat.SwapActiveWeaponInRaid(session.CurrentRaid, gunRes.SwappedSlot, wCat, switchToSwappedSlot: true);
            Assert.That(combat.ActiveFirearmWeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(combat.ActiveAmmoItemId, Is.EqualTo("ammo_12g"));
            Assert.That(combat.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Firearm));
            Assert.That(combat.TotalAmmo, Is.EqualTo(10));
            Assert.That(combat.AmmoInMagazine, Is.GreaterThan(0));
            Assert.That(combat.CurrentHp, Is.EqualTo(hpBefore), "Firearm swap must preserve HP.");
        }

        [Test]
        public void Bug045_FullBackpackWeaponSwap_RollsBackWithoutOverflow_OrReturnsOverflowDropWhenAllowed()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(cfg, weaponCatalog: wCat);
            // Equip 1x3 Fire Axe, then fill EVERY remaining cell of 6x5 backpack with a 1x2 Combat Knife + 1x1 bandages
            session.Profile.AddToStash("melee_fire_axe", 1);
            Assert.That(session.TryStartRaid(new LoadoutSelection(true, false, 0, false, 0, 0, 0, 0, "melee_fire_axe", "gun_pistol_9mm")), Is.True);
            Assert.That(session.CurrentRaid.MeleeWeaponId, Is.EqualTo("melee_fire_axe"));
            // Put Combat Knife (1x2 = 2 cells) in backpack, fill remaining 28 cells with 1x1 bandages
            Assert.That(session.CurrentRaid.BackpackGrid.TryPlaceNew("melee_combat_knife", 1, 0, 0, false, cfg, out GridItemPlacement knifeTile), Is.True);
            for (int y = 0; y < 5; y++)
            {
                for (int x = 0; x < 6; x++)
                {
                    if (session.CurrentRaid.BackpackGrid.GetItemAtCell(x, y) == null)
                    {
                        Assert.That(session.CurrentRaid.BackpackGrid.TryPlaceNew("loot_bandage", 1, x, y, false, cfg, out _), Is.True);
                    }
                }
            }
            Assert.That(session.CurrentRaid.BackpackGrid.FreeCells, Is.EqualTo(0));

            // 1) allowOverflowPreviousWeaponDrop == false -> Fire Axe (1x3) doesn't fit in Knife's 1x2 -> atomic rollback!
            WeaponEquipSwapResult failRes = session.TryEquipRaidWeapon(knifeTile.InstanceId, false, out GridItemPlacement noneDrop, allowOverflowPreviousWeaponDrop: false);
            Assert.That(failRes.Succeeded, Is.False);
            Assert.That(noneDrop, Is.Null);
            Assert.That(session.CurrentRaid.MeleeWeaponId, Is.EqualTo("melee_fire_axe"));
            Assert.That(session.CurrentRaid.BackpackGrid.GetCount("melee_combat_knife"), Is.EqualTo(1));

            // 2) allowOverflowPreviousWeaponDrop == true -> equips Combat Knife and returns Fire Axe for World-Drop!
            GridItemPlacement knifeAgain = FindPlacement(session.CurrentRaid.BackpackGrid, "melee_combat_knife");
            WeaponEquipSwapResult dropRes = session.TryEquipRaidWeapon(knifeAgain.InstanceId, false, out GridItemPlacement overflowAxe, allowOverflowPreviousWeaponDrop: true);
            Assert.That(dropRes.Succeeded, Is.True);
            Assert.That(dropRes.PreviousWeaponPlacedInGrid, Is.False);
            Assert.That(overflowAxe, Is.Not.Null);
            Assert.That(overflowAxe.ItemId, Is.EqualTo("melee_fire_axe"));
            Assert.That(session.CurrentRaid.MeleeWeaponId, Is.EqualTo("melee_combat_knife"));
        }

        private static GridItemPlacement FindPlacement(InventoryGrid grid, string itemId)
        {
            for (int i = 0; i < grid.Placements.Count; i++)
            {
                if (grid.Placements[i].ItemId == itemId) return grid.Placements[i];
            }
            return null;
        }
    }
}
