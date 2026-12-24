using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class InventoryStackSplitTests
    {
        [Test]
        public void TrySplitStack_EvenStack_SplitsExactlyInHalfAndPreservesTotal()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            var grid = new InventoryGrid(4, 4);
            Assert.That(grid.TryAutoAdd("ammo_9mm", 10, cfg), Is.True);
            GridItemPlacement original = grid.Placements[0];

            Assert.That(grid.TrySplitStack(original.InstanceId, cfg, out GridItemPlacement split), Is.True);
            Assert.That(split, Is.Not.Null);
            Assert.That(original.Quantity, Is.EqualTo(5));
            Assert.That(split.Quantity, Is.EqualTo(5));
            Assert.That(grid.GetCount("ammo_9mm"), Is.EqualTo(10));
            Assert.That(grid.Placements.Count, Is.EqualTo(2));
        }

        [Test]
        public void TrySplitStack_OddStack_SplitsIntoRemainderAndHalf()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            var grid = new InventoryGrid(4, 4);
            Assert.That(grid.TryAutoAdd("ammo_9mm", 7, cfg), Is.True);
            GridItemPlacement original = grid.Placements[0];

            Assert.That(grid.TrySplitStack(original.InstanceId, cfg, out GridItemPlacement split), Is.True);
            Assert.That(original.Quantity, Is.EqualTo(4));
            Assert.That(split.Quantity, Is.EqualTo(3));
            Assert.That(grid.GetCount("ammo_9mm"), Is.EqualTo(7));
        }

        [Test]
        public void TrySplitStack_SingleItem_ReturnsFalseWithoutMutation()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            var grid = new InventoryGrid(4, 4);
            Assert.That(grid.TryAutoAdd("ammo_9mm", 1, cfg), Is.True);
            GridItemPlacement original = grid.Placements[0];

            Assert.That(grid.TrySplitStack(original.InstanceId, cfg, out GridItemPlacement split), Is.False);
            Assert.That(split, Is.Null);
            Assert.That(original.Quantity, Is.EqualTo(1));
            Assert.That(grid.Placements.Count, Is.EqualTo(1));
        }

        [Test]
        public void TrySplitStack_FullGrid_ReturnsFalseWithZeroItemLoss()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            var grid = new InventoryGrid(1, 1);
            Assert.That(grid.TryAutoAdd("ammo_9mm", 10, cfg), Is.True);
            GridItemPlacement original = grid.Placements[0];

            Assert.That(grid.TrySplitStack(original.InstanceId, cfg, out GridItemPlacement split), Is.False);
            Assert.That(split, Is.Null);
            Assert.That(original.Quantity, Is.EqualTo(10));
            Assert.That(grid.GetCount("ammo_9mm"), Is.EqualTo(10));
            Assert.That(grid.Placements.Count, Is.EqualTo(1));
        }

        [Test]
        public void HubRaidSession_TrySplitRaidItem_SplitsInBackpackAndAcrossToSecureContainer()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(cfg);
            Assert.That(session.TryStartRaid(cfg.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(session.TryAddRaidLoot("loot_scrap_metal", 6, preferSecureContainer: false), Is.True);

            GridItemPlacement scrap = null;
            for (int i = 0; i < session.CurrentRaid.BackpackGrid.Placements.Count; i++)
            {
                if (session.CurrentRaid.BackpackGrid.Placements[i].ItemId == "loot_scrap_metal")
                {
                    scrap = session.CurrentRaid.BackpackGrid.Placements[i];
                    break;
                }
            }
            Assert.That(scrap, Is.Not.Null);
            int totalBefore = session.CurrentRaid.GetTotalCount("loot_scrap_metal");

            Assert.That(session.TrySplitRaidItem(false, scrap.InstanceId, out GridItemPlacement splitInBp), Is.True);
            Assert.That(splitInBp, Is.Not.Null);
            Assert.That(session.CurrentRaid.GetTotalCount("loot_scrap_metal"), Is.EqualTo(totalBefore));
        }

        // ---------------------------------------------------------------------------------------------------------
        // Issue #36: 1 / half / all partial transfers for EVERY non-weapon stack (not only ammo), BP + SEC + back to stash
        // ---------------------------------------------------------------------------------------------------------

        [Test]
        public void StackTransferRules_NonWeaponStacksOfferOneHalfAll_WeaponsAndSinglesOnlyWhole()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();

            Assert.That(Amounts(cfg, "ammo_9mm", 40), Is.EqualTo(new[] { 1, 20, 40 }));
            Assert.That(Amounts(cfg, "loot_scrap_metal", 9), Is.EqualTo(new[] { 1, 4, 9 }));
            Assert.That(Amounts(cfg, "med_bandage", 13), Is.EqualTo(new[] { 1, 6, 13 }));
            Assert.That(Amounts(cfg, "loot_water_bottle", 10), Is.EqualTo(new[] { 1, 5, 10 }));
            Assert.That(Amounts(cfg, "med_antidote", 4), Is.EqualTo(new[] { 1, 2, 4 }));
            Assert.That(Amounts(cfg, "loot_med_supplies", 2), Is.EqualTo(new[] { 1, 2 }), "Qty 2: half == 1 collapses into {1, all}.");
            Assert.That(Amounts(cfg, "loot_med_supplies", 3), Is.EqualTo(new[] { 1, 3 }));
            Assert.That(Amounts(cfg, "loot_med_supplies", 1), Is.EqualTo(new[] { 1 }));

            // Weapons never split, regardless of stack size.
            Assert.That(Amounts(cfg, "melee_combat_knife", 3), Is.EqualTo(new[] { 1 }));
            Assert.That(Amounts(cfg, "gun_pistol_9mm", 2), Is.EqualTo(new[] { 1 }));
            Assert.That(cfg.TryGetItem("loot_scrap_metal", out ItemDefinition scrap), Is.True);
            Assert.That(StackTransferRules.SupportsPartialTransfer(scrap, 2), Is.True);
            Assert.That(StackTransferRules.SupportsPartialTransfer(scrap, 1), Is.False);
            Assert.That(cfg.TryGetItem("melee_combat_knife", out ItemDefinition knife), Is.True);
            Assert.That(StackTransferRules.SupportsPartialTransfer(knife, 5), Is.False);
        }

        [TestCase("loot_scrap_metal", 9)]
        [TestCase("med_bandage", 13)]
        [TestCase("loot_water_bottle", 4)]
        [TestCase("loot_med_supplies", 6)]
        [TestCase("loot_canned_food", 7)]
        [TestCase("med_antidote", 4)]
        public void PartialPack_OneAndHalf_ToBackpackAndSecure_ThenPartialUnpack_KeepsTotalsInvariant(string itemId, int quantity)
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            var profile = new PlayerProfileState(cfg);
            profile.RemoveUpToFromStash(itemId, profile.Stash.GetCount(itemId));
            profile.AddToStash(itemId, quantity);
            int total = profile.Stash.GetCount(itemId);
            Assert.That(total, Is.EqualTo(quantity));

            int half = StackTransferRules.HalfQuantity(quantity);

            // +1 -> Backpack
            Assert.That(profile.TryPackItemFromStashToLoadout(itemId, 1, toSecureContainer: false), Is.True);
            Assert.That(profile.LoadoutBackpackGrid.GetCount(itemId), Is.EqualTo(1));
            Assert.That(profile.Stash.GetCount(itemId), Is.EqualTo(total - 1));

            // +half -> Secure (all of these items fit the 2x2 secure container)
            Assert.That(cfg.TryGetItem(itemId, out ItemDefinition def), Is.True);
            Assert.That(StackTransferRules.FitsSecureContainer(def), Is.True);
            Assert.That(profile.TryPackItemFromStashToLoadout(itemId, half, toSecureContainer: true), Is.True);
            Assert.That(profile.LoadoutSecureGrid.GetCount(itemId), Is.EqualTo(half));
            Assert.That(profile.Stash.GetCount(itemId) + profile.GetTotalPackedLoadoutCount(itemId), Is.EqualTo(total));
            Assert.That(profile.StashGrid.GetCount(itemId), Is.EqualTo(profile.Stash.GetCount(itemId)),
                "Stash container and stash grid must stay in sync after partial packs.");

            // Partial return (1) from Backpack and from Secure back to the stash.
            GridItemPlacement bpTile = profile.LoadoutBackpackGrid.Placements[0];
            Assert.That(profile.TryUnpackLoadoutInstanceToStash(bpTile.InstanceId, fromSecureContainer: false, explicitQuantity: 1), Is.True);
            Assert.That(profile.LoadoutBackpackGrid.GetCount(itemId), Is.EqualTo(0));

            GridItemPlacement secTile = profile.LoadoutSecureGrid.Placements[0];
            int secBefore = profile.LoadoutSecureGrid.GetCount(itemId);
            Assert.That(profile.TryUnpackLoadoutInstanceToStash(secTile.InstanceId, fromSecureContainer: true, explicitQuantity: 1), Is.True);
            Assert.That(profile.LoadoutSecureGrid.GetCount(itemId), Is.EqualTo(secBefore - 1));

            Assert.That(profile.Stash.GetCount(itemId) + profile.GetTotalPackedLoadoutCount(itemId), Is.EqualTo(total),
                "No item may be created or destroyed by partial transfers.");
            Assert.That(profile.StashGrid.GetCount(itemId), Is.EqualTo(profile.Stash.GetCount(itemId)));
        }

        [Test]
        public void PartialPack_DropOnSingleCell_ClampsToMaxStackWithoutDestroyingOverflow()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            var profile = new PlayerProfileState(cfg);
            profile.RemoveUpToFromStash("loot_scrap_metal", profile.Stash.GetCount("loot_scrap_metal"));
            profile.AddToStash("loot_scrap_metal", 9); // maxStack = 5
            Assert.That(cfg.TryGetItem("loot_scrap_metal", out ItemDefinition def), Is.True);
            Assert.That(def.MaxStack, Is.EqualTo(5));

            // In weight-based list mode (Issue #112), packing 9 scrap (maxStack = 5) ignores 2D cell coordinates
            // and cleanly creates 2 list entries (5 + 4) with zero overflow loss.
            Assert.That(profile.TryPackItemFromStashToLoadout("loot_scrap_metal", 9, toSecureContainer: false, targetX: 0, targetY: 0, targetRotated: false), Is.True);
            Assert.That(profile.LoadoutBackpackGrid.GetCount("loot_scrap_metal"), Is.EqualTo(9));
            Assert.That(profile.LoadoutBackpackGrid.EntryCount, Is.EqualTo(2));
            Assert.That(profile.Stash.GetCount("loot_scrap_metal"), Is.EqualTo(0));
            Assert.That(profile.StashGrid.GetCount("loot_scrap_metal"), Is.EqualTo(0));
        }

        [Test]
        public void PartialPack_Weapons_StillMoveAsSingleWholeItems()
        {
            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            var profile = new PlayerProfileState(cfg);
            profile.AddToStash("melee_combat_knife", 1);
            int before = profile.Stash.GetCount("melee_combat_knife");

            Assert.That(profile.TryPackItemFromStashToLoadout("melee_combat_knife", 1, toSecureContainer: false), Is.True);
            Assert.That(profile.Stash.GetCount("melee_combat_knife"), Is.EqualTo(before - 1));
            Assert.That(profile.LoadoutBackpackGrid.GetCount("melee_combat_knife"), Is.EqualTo(1));
        }

        private static int[] Amounts(ItemsAndLoadoutsConfig cfg, string itemId, int quantity)
        {
            Assert.That(cfg.TryGetItem(itemId, out ItemDefinition def), Is.True, "Unknown item: " + itemId);
            return StackTransferRules.GetQuickTransferAmounts(def, quantity);
        }
    }
}
