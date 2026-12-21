using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Core.Simulation.Tests
{
    [TestFixture]
    public sealed class Issue52SecureAmmoReloadTests
    {
        private static ActiveRaidLoadout CreateDmrLoadout(int backpack762, int secure762, int backpack9mm = 0, int secure9mm = 0)
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            var loadout = new ActiveRaidLoadout(
                meleeWeaponId: "melee_crowbar",
                firearmWeaponId: "gun_dmr_sks",
                secureContainerCapacity: iCfg.SecureContainerCapacity,
                config: iCfg,
                backpackWidth: iCfg.BackpackGridWidth,
                backpackHeight: iCfg.BackpackGridHeight,
                secureWidth: iCfg.SecureGridWidth,
                secureHeight: iCfg.SecureGridHeight,
                ammoItemId: "ammo_762");

            if (backpack762 > 0) Assert.That(loadout.TryAddInitialBackpackItem("ammo_762", backpack762), Is.True);
            if (secure762 > 0) Assert.That(loadout.TryAddInitialSecureItem("ammo_762", secure762), Is.True);
            if (backpack9mm > 0) Assert.That(loadout.TryAddInitialBackpackItem("ammo_9mm", backpack9mm), Is.True);
            if (secure9mm > 0) Assert.That(loadout.TryAddInitialSecureItem("ammo_9mm", secure9mm), Is.True);
            return loadout;
        }

        private static GridItemPlacement FindPlacement(InventoryGrid grid, string itemId)
        {
            for (int i = 0; i < grid.Placements.Count; i++)
            {
                if (grid.Placements[i].ItemId == itemId)
                {
                    return grid.Placements[i];
                }
            }

            return null;
        }

        private static void AdvanceReloadToCompletion(PlayerCombatState combat)
        {
            for (int i = 0; i < 60 && combat.IsReloading; i++)
            {
                combat.Tick(0.1, isMoving: false, wantsSprint: false, SimVector3.Zero, null);
            }
        }

        [Test]
        public void RaidStart_AmmoOnlyInSecureContainer_CannotLoadOrReload()
        {
            ActiveRaidLoadout loadout = CreateDmrLoadout(backpack762: 0, secure762: 50);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(loadout, "ammo_762", WeaponCatalogConfig.Default());
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);

            Assert.That(combat.AmmoInMagazine, Is.EqualTo(0));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(0));
            Assert.That(combat.TotalAmmo, Is.EqualTo(0));
            Assert.That(combat.TryStartReload(), Is.False);
            Assert.That(loadout.SecureGrid.GetCount("ammo_762"), Is.EqualTo(50));
        }

        [Test]
        public void TransferFromSecureToBackpack_UpdatesReserveImmediatelyAndAllowsReload()
        {
            ActiveRaidLoadout loadout = CreateDmrLoadout(backpack762: 0, secure762: 50);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(loadout, "ammo_762", WeaponCatalogConfig.Default());
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);

            // ammo_762 has maxStack 40, so 50 rounds in Secure Container live as two stacks (40 + 10).
            GridItemPlacement firstStack = FindPlacement(loadout.SecureGrid, "ammo_762");
            Assert.That(firstStack, Is.Not.Null);
            Assert.That(loadout.TryTransferBetweenGrids(firstStack.InstanceId, fromSecureContainer: true), Is.True);

            combat.SyncAmmoFromBackpackCount(loadout.BackpackGrid.GetCount("ammo_762"));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(0));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(40));
            Assert.That(loadout.SecureGrid.GetCount("ammo_762"), Is.EqualTo(10));

            GridItemPlacement secondStack = FindPlacement(loadout.SecureGrid, "ammo_762");
            Assert.That(secondStack, Is.Not.Null);
            Assert.That(loadout.TryTransferBetweenGrids(secondStack.InstanceId, fromSecureContainer: true), Is.True);

            combat.SyncAmmoFromBackpackCount(loadout.BackpackGrid.GetCount("ammo_762"));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(0));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(50));
            Assert.That(loadout.SecureGrid.GetCount("ammo_762"), Is.EqualTo(0));

            Assert.That(combat.TryStartReload(), Is.True);
            AdvanceReloadToCompletion(combat);

            int magCap = combat.ActiveFirearmMagazineCapacity;
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(magCap));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(50 - magCap));
            Assert.That(combat.TotalAmmo, Is.EqualTo(50));
        }

        [Test]
        public void FireThenTransferFromSecureToBackpack_DoesNotDuplicateSpentRounds()
        {
            ActiveRaidLoadout loadout = CreateDmrLoadout(backpack762: 10, secure762: 40);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(loadout, "ammo_762", WeaponCatalogConfig.Default());
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(10));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(0));

            // Fire 3 rounds (7 left in magazine, BackpackGrid still shows 10 until synced)
            for (int i = 0; i < 3; i++)
            {
                Assert.That(combat.TryAttack(SimVector3.Zero, null).Succeeded, Is.True);
                combat.Tick(1.0, isMoving: false, wantsSprint: false, SimVector3.Zero, null);
            }

            Assert.That(combat.AmmoInMagazine, Is.EqualTo(7));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(0));

            // Sync remaining ammo before transfer, then move 40 from Secure -> Backpack
            loadout.SyncAmmoCount("ammo_762", combat.TotalAmmo);
            GridItemPlacement secStack = FindPlacement(loadout.SecureGrid, "ammo_762");
            Assert.That(secStack, Is.Not.Null);
            Assert.That(loadout.TryTransferBetweenGrids(secStack.InstanceId, fromSecureContainer: true), Is.True);

            combat.SyncAmmoFromBackpackCount(loadout.BackpackGrid.GetCount("ammo_762"));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(7));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(40));
            Assert.That(combat.TotalAmmo, Is.EqualTo(47));
            Assert.That(loadout.BackpackGrid.GetCount("ammo_762") + loadout.SecureGrid.GetCount("ammo_762"), Is.EqualTo(47));
        }

        [Test]
        public void SplitBetweenSecureAndBackpack_SyncsReserveInBothDirections_WithExactConservation()
        {
            ActiveRaidLoadout loadout = CreateDmrLoadout(backpack762: 0, secure762: 40);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(loadout, "ammo_762", WeaponCatalogConfig.Default());
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);

            // Split 40 from Secure -> Backpack (20 moved, 20 stay in Secure)
            GridItemPlacement secStack = FindPlacement(loadout.SecureGrid, "ammo_762");
            Assert.That(loadout.TrySplitInGrid(
                inSecureContainer: true,
                secStack.InstanceId,
                out GridItemPlacement movedToBp,
                explicitSplitQuantity: 20,
                targetInSecureContainer: false), Is.True);

            combat.SyncAmmoFromBackpackCount(loadout.BackpackGrid.GetCount("ammo_762"));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(0));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(20));
            Assert.That(loadout.SecureGrid.GetCount("ammo_762"), Is.EqualTo(20));

            // Split 12 back from Backpack -> Secure (8 stay in Backpack, 32 in Secure)
            Assert.That(loadout.TrySplitInGrid(
                inSecureContainer: false,
                movedToBp.InstanceId,
                out _,
                explicitSplitQuantity: 12,
                targetInSecureContainer: true), Is.True);

            combat.SyncAmmoFromBackpackCount(loadout.BackpackGrid.GetCount("ammo_762"));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(0));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(8));
            Assert.That(loadout.BackpackGrid.GetCount("ammo_762"), Is.EqualTo(8));
            Assert.That(loadout.SecureGrid.GetCount("ammo_762"), Is.EqualTo(32));
        }

        [Test]
        public void MovingAllBackpackAmmoToSecure_ReducesMagAndReserveToZero_AndCancelsReload()
        {
            ActiveRaidLoadout loadout = CreateDmrLoadout(backpack762: 30, secure762: 0);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(loadout, "ammo_762", WeaponCatalogConfig.Default());
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);

            // Fire 1 shot so magazine is non-full, then start reload
            Assert.That(combat.TryAttack(SimVector3.Zero, null).Succeeded, Is.True);
            combat.Tick(1.0, isMoving: false, wantsSprint: false, SimVector3.Zero, null);
            int remaining = combat.TotalAmmo;
            Assert.That(remaining, Is.EqualTo(29));
            Assert.That(combat.TryStartReload(), Is.True);
            Assert.That(combat.IsReloading, Is.True);

            // Sync spent round, move entire stack Backpack -> Secure
            loadout.SyncAmmoCount("ammo_762", combat.TotalAmmo);
            GridItemPlacement bpStack = FindPlacement(loadout.BackpackGrid, "ammo_762");
            Assert.That(loadout.TryTransferBetweenGrids(bpStack.InstanceId, fromSecureContainer: false), Is.True);

            combat.SyncAmmoFromBackpackCount(loadout.BackpackGrid.GetCount("ammo_762"));
            Assert.That(combat.IsReloading, Is.False);
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(0));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(0));
            Assert.That(combat.TotalAmmo, Is.EqualTo(0));
            Assert.That(loadout.SecureGrid.GetCount("ammo_762"), Is.EqualTo(29));

            // Simulate extraction sync: Secure must remain untouched and Backpack stays 0 (no duplication!)
            loadout.SyncAmmoCount("ammo_762", combat.TotalAmmo);
            Assert.That(loadout.BackpackGrid.GetCount("ammo_762"), Is.EqualTo(0));
            Assert.That(loadout.SecureGrid.GetCount("ammo_762"), Is.EqualTo(29));
        }

        [Test]
        public void SwapActiveWeaponInRaid_IgnoresSecureContainerAmmoForNewFirearm()
        {
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCfg = WeaponCatalogConfig.Default();
            var loadout = new ActiveRaidLoadout("melee_crowbar", "gun_pistol_9mm", iCfg.SecureContainerCapacity, iCfg, ammoItemId: "ammo_9mm");
            Assert.That(loadout.TryAddInitialBackpackItem("gun_dmr_sks", 1), Is.True);
            Assert.That(loadout.TryAddInitialBackpackItem("ammo_9mm", 24), Is.True);
            Assert.That(loadout.TryAddInitialSecureItem("ammo_762", 50), Is.True);

            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(loadout, "ammo_9mm", wCfg);

            GridItemPlacement dmrItem = FindPlacement(loadout.BackpackGrid, "gun_dmr_sks");
            WeaponEquipSwapResult swap = loadout.TryEquipWeaponFromGrid(dmrItem.InstanceId, false, wCfg, out _, currentTotalAmmoForPreviousFirearm: combat.TotalAmmo);
            Assert.That(swap.Succeeded, Is.True);

            combat.SwapActiveWeaponInRaid(loadout, ActiveWeaponSlot.Firearm, wCfg, switchToSwappedSlot: true);
            Assert.That(combat.ActiveFirearmWeaponId, Is.EqualTo("gun_dmr_sks"));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(0));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(0));
            Assert.That(loadout.SecureGrid.GetCount("ammo_762"), Is.EqualTo(50));
            Assert.That(loadout.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(24));

            // Now add 15 ammo_762 to Backpack and re-check swap loads strictly Backpack (15), never Secure (50)
            loadout.TryAddInitialBackpackItem("ammo_762", 15);
            combat.SwapActiveWeaponInRaid(loadout, ActiveWeaponSlot.Firearm, wCfg, switchToSwappedSlot: true);
            Assert.That(combat.TotalAmmo, Is.EqualTo(15));
            Assert.That(loadout.SecureGrid.GetCount("ammo_762"), Is.EqualTo(50));
        }

        [Test]
        public void SetReserveAmmo_HandlesZeroAndNegativeClampingAndCancelsReload()
        {
            ActiveRaidLoadout loadout = CreateDmrLoadout(backpack762: 20, secure762: 0);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(loadout, "ammo_762", WeaponCatalogConfig.Default());
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            Assert.That(combat.TryAttack(SimVector3.Zero, null).Succeeded, Is.True);
            Assert.That(combat.TryStartReload(), Is.True);

            combat.SetReserveAmmo(-5);
            Assert.That(combat.AmmoInReserve, Is.EqualTo(0));
            Assert.That(combat.IsReloading, Is.False);

            combat.SetReserveAmmo(17);
            Assert.That(combat.AmmoInReserve, Is.EqualTo(17));
        }

        [Test]
        public void DifferentCaliberInSecure_DoesNotAffectActiveWeaponAmmo()
        {
            ActiveRaidLoadout loadout = CreateDmrLoadout(backpack762: 15, secure762: 0, backpack9mm: 0, secure9mm: 30);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetFromRaidLoadout(loadout, "ammo_762", WeaponCatalogConfig.Default());

            int magBefore = combat.AmmoInMagazine;
            int resBefore = combat.AmmoInReserve;

            GridItemPlacement sec9mm = FindPlacement(loadout.SecureGrid, "ammo_9mm");
            Assert.That(loadout.TryTransferBetweenGrids(sec9mm.InstanceId, fromSecureContainer: true), Is.True);

            // Syncing active caliber (ammo_762) must stay unchanged
            combat.SyncAmmoFromBackpackCount(loadout.BackpackGrid.GetCount(combat.ActiveAmmoItemId));
            Assert.That(combat.AmmoInMagazine, Is.EqualTo(magBefore));
            Assert.That(combat.AmmoInReserve, Is.EqualTo(resBefore));
        }
    }
}
