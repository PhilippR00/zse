using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Issue #52 PlayMode regression tests on Map01_Lindenstrasse verifying that Secure Container ammo
    /// cannot be loaded/reloaded, moving or splitting it into the Backpack immediately enables reloading
    /// and updates the HUD, moving or dropping it from the Backpack immediately reduces reserve/magazine,
    /// and total ammo is strictly conserved across firing, transfers, splits, drops, pickups, and extraction.
    /// </summary>
    [TestFixture]
    public sealed class Pass12SecureAmmoPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator Issue52_SecureAmmo_TransferAndSplitToBackpack_ImmediatelyUpdatesHudAndReloads()
        {
            yield return LoadSceneAsync(Map01ScenePath);

            RaidGameCoordinator coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
            RaidHudController hud = Object.FindAnyObjectByType<RaidHudController>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(hud, Is.Not.Null);

            // Start a deterministic raid with gun_dmr_sks (ammo_762), 0 in Backpack, 50 in Secure Container (40 + 10 stacks).
            if (coord.CurrentPhase == GameLoopPhase.InRaid)
            {
                Assert.That(coord.RequestCompleteExtraction(isInfected: false), Is.True);
            }
            if (coord.CurrentPhase == GameLoopPhase.RaidSummary)
            {
                Assert.That(coord.RequestReturnToHub(), Is.True);
            }
            coord.Session.Profile.AddToStash("gun_dmr_sks", 1);
            ItemsAndLoadoutsConfig iCfg = coord.Session.Config;
            var sel = new LoadoutSelection(
                takeMelee: true,
                takeFirearm: true,
                ammoCount: 0,
                putAntidoteInSecureContainer: false,
                bandageCount: 0,
                medkitCount: 0,
                foodCount: 0,
                waterCount: 0,
                meleeWeaponId: "melee_crowbar",
                firearmWeaponId: "gun_dmr_sks",
                ammoItemId: "ammo_762");
            Assert.That(coord.RequestStartRaid(sel), Is.True);
            Assert.That(coord.Session.CurrentRaid.TryAddInitialSecureItem("ammo_762", 50), Is.True);
            coord.CombatBridge.InitializeForRaid(coord.Session.CurrentRaid, "ammo_762", coord.ActiveProgressionModifiers, coord.WeaponCatalog);
            Assert.That(coord.CombatBridge.RequestSwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            yield return null;

            // 1. Secure-only ammo cannot be loaded or reloaded.
            Assert.That(coord.CombatBridge.CombatState.AmmoInMagazine, Is.EqualTo(0));
            Assert.That(coord.CombatBridge.CombatState.AmmoInReserve, Is.EqualTo(0));
            Assert.That(coord.CombatBridge.RequestReload(), Is.False);
            Assert.That(hud.CurrentAmmoText, Is.EqualTo("0 / 0"));

            // 2. Issue #182 (unlimited stack): all 50 rounds stay in 1 Secure stack; Ctrl+Drag split moves 25 to Backpack & updates HUD reserve.
            GridItemPlacement secStack = FindLargestPlacement(coord.Session.CurrentRaid.SecureGrid, "ammo_762");
            Assert.That(secStack, Is.Not.Null);
            Assert.That(secStack.Quantity, Is.EqualTo(50));
            Assert.That(coord.RequestSplitRaidItem(
                inSecureContainer: true,
                secStack.InstanceId,
                targetX: null,
                targetY: null,
                targetRotated: null,
                targetInSecureContainer: false), Is.True);
            yield return null;

            Assert.That(coord.CombatBridge.CombatState.AmmoInReserve, Is.EqualTo(25));
            Assert.That(coord.Session.CurrentRaid.SecureGrid.GetCount("ammo_762"), Is.EqualTo(25));
            Assert.That(hud.CurrentAmmoText, Is.EqualTo("0 / 25"));

            // 3. Reloading consumes from Backpack reserve only.
            Assert.That(coord.CombatBridge.RequestReload(), Is.True);
            for (int i = 0; i < 60 && coord.CombatBridge.CombatState.IsReloading; i++)
            {
                coord.CombatBridge.TickLocomotionAndTimers(0.1, false, false);
            }
            yield return null;

            int magCap = coord.CombatBridge.CombatState.ActiveFirearmMagazineCapacity;
            Assert.That(coord.CombatBridge.CombatState.AmmoInMagazine, Is.EqualTo(magCap));
            Assert.That(coord.CombatBridge.CombatState.AmmoInReserve, Is.EqualTo(25 - magCap));
            Assert.That(coord.Session.CurrentRaid.SecureGrid.GetCount("ammo_762"), Is.EqualTo(25));

            // 4. Fire 3 shots, then transfer remaining 30 (20 + 10) from Secure -> Backpack: zero duplication!
            int shots = 3;
            for (int i = 0; i < shots; i++)
            {
                Assert.That(coord.CombatBridge.RequestAttack(Vector3.forward).Succeeded, Is.True);
                coord.CombatBridge.TickLocomotionAndTimers(1.0, false, false);
            }

            int expectedRemaining = 50 - shots;
            while ((secStack = FindLargestPlacement(coord.Session.CurrentRaid.SecureGrid, "ammo_762")) != null)
            {
                Assert.That(coord.RequestTransferRaidItem(secStack.InstanceId, fromSecureContainer: true), Is.True);
            }
            yield return null;

            Assert.That(coord.CombatBridge.CombatState.TotalAmmo, Is.EqualTo(expectedRemaining));
            Assert.That(coord.Session.CurrentRaid.BackpackGrid.GetCount("ammo_762"), Is.EqualTo(expectedRemaining));
            Assert.That(coord.Session.CurrentRaid.SecureGrid.GetCount("ammo_762"), Is.EqualTo(0));
            Assert.That(hud.CurrentAmmoText, Is.EqualTo($"{magCap - shots} / {expectedRemaining - (magCap - shots)}"));
            Assert.That(iCfg.GetDisplayName("ammo_762"), Is.Not.Empty);
        }

        [UnityTest]
        public IEnumerator Issue52_MoveToSecureOrDropFromBackpack_ConservesAmmoWithoutDuplication()
        {
            yield return LoadSceneAsync(Map01ScenePath);

            RaidGameCoordinator coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
            RaidHudController hud = Object.FindAnyObjectByType<RaidHudController>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(hud, Is.Not.Null);

            if (coord.CurrentPhase == GameLoopPhase.InRaid)
            {
                Assert.That(coord.RequestCompleteExtraction(isInfected: false), Is.True);
            }
            if (coord.CurrentPhase == GameLoopPhase.RaidSummary)
            {
                Assert.That(coord.RequestReturnToHub(), Is.True);
            }
            var sel = new LoadoutSelection(
                takeMelee: true,
                takeFirearm: true,
                ammoCount: 20,
                putAntidoteInSecureContainer: false,
                bandageCount: 0,
                medkitCount: 0,
                foodCount: 0,
                waterCount: 0,
                meleeWeaponId: "melee_crowbar",
                firearmWeaponId: "gun_pistol_9mm",
                ammoItemId: "ammo_9mm");
            Assert.That(coord.RequestStartRaid(sel), Is.True);
            Assert.That(coord.CombatBridge.RequestSwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            int stashDuringRaid = coord.Session.Profile.Stash.GetCount("ammo_9mm");
            yield return null;

            // Fire 2 shots (total remaining = 18)
            for (int i = 0; i < 2; i++)
            {
                Assert.That(coord.CombatBridge.RequestAttack(Vector3.forward).Succeeded, Is.True);
                coord.CombatBridge.TickLocomotionAndTimers(0.6, false, false);
            }

            // Move entire ammo stack from Backpack -> Secure: Mag & Reserve drop immediately to 0!
            GridItemPlacement bpStack = FindLargestPlacement(coord.Session.CurrentRaid.BackpackGrid, "ammo_9mm");
            Assert.That(bpStack, Is.Not.Null);
            Assert.That(coord.RequestTransferRaidItem(bpStack.InstanceId, fromSecureContainer: false), Is.True);
            yield return null;

            Assert.That(coord.CombatBridge.CombatState.AmmoInMagazine, Is.EqualTo(0));
            Assert.That(coord.CombatBridge.CombatState.AmmoInReserve, Is.EqualTo(0));
            Assert.That(coord.Session.CurrentRaid.SecureGrid.GetCount("ammo_9mm"), Is.EqualTo(18));
            Assert.That(coord.Session.CurrentRaid.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(0));
            Assert.That(hud.CurrentAmmoText, Is.EqualTo("0 / 0"));

            // Transfer back -> drop onto floor -> pick up again -> reload works with exact 18 rounds!
            GridItemPlacement secStack = FindLargestPlacement(coord.Session.CurrentRaid.SecureGrid, "ammo_9mm");
            Assert.That(coord.RequestTransferRaidItem(secStack.InstanceId, fromSecureContainer: true), Is.True);
            bpStack = FindLargestPlacement(coord.Session.CurrentRaid.BackpackGrid, "ammo_9mm");
            Assert.That(coord.RequestDropRaidItem(bpStack.InstanceId, fromSecureContainer: false), Is.True);
            yield return null;

            Assert.That(coord.CombatBridge.CombatState.AmmoInMagazine, Is.EqualTo(0));
            Assert.That(coord.CombatBridge.CombatState.AmmoInReserve, Is.EqualTo(0));
            Assert.That(coord.TryLootNearestContainer(), Is.True);
            yield return null;

            Assert.That(coord.Session.CurrentRaid.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(18));
            Assert.That(coord.CombatBridge.CombatState.TotalAmmo, Is.EqualTo(18));
            Assert.That(coord.CombatBridge.RequestReload(), Is.True);
            for (int i = 0; i < 60 && coord.CombatBridge.CombatState.IsReloading; i++)
            {
                coord.CombatBridge.TickLocomotionAndTimers(0.1, false, false);
            }

            Assert.That(coord.CombatBridge.CombatState.AmmoInMagazine, Is.EqualTo(12));
            Assert.That(coord.CombatBridge.CombatState.AmmoInReserve, Is.EqualTo(6));

            // Loot routed into Secure Container must NOT increase reserve ammo; Backpack loot DOES.
            Assert.That(coord.RequestAddRaidLoot("ammo_9mm", 10, preferSecureContainer: true), Is.True);
            Assert.That(coord.Session.CurrentRaid.SecureGrid.GetCount("ammo_9mm"), Is.EqualTo(10));
            Assert.That(coord.CombatBridge.CombatState.AmmoInReserve, Is.EqualTo(6));

            Assert.That(coord.RequestAddRaidLoot("ammo_9mm", 5, preferSecureContainer: false), Is.True);
            Assert.That(coord.CombatBridge.CombatState.AmmoInReserve, Is.EqualTo(11));

            Assert.That(coord.RequestCompleteExtraction(isInfected: false), Is.True);
            Assert.That(coord.Session.Profile.Stash.GetCount("ammo_9mm"), Is.EqualTo(stashDuringRaid + 33));
        }

        private static GridItemPlacement FindLargestPlacement(InventoryGrid grid, string itemId)
        {
            GridItemPlacement best = null;
            for (int i = 0; i < grid.Placements.Count; i++)
            {
                GridItemPlacement p = grid.Placements[i];
                if (p.ItemId == itemId && (best == null || p.Quantity > best.Quantity))
                {
                    best = p;
                }
            }

            return best;
        }

        private static IEnumerator LoadSceneAsync(string scenePath)
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                scenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene("Map01_Lindenstrasse", LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;
        }
    }
}
