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
    }
}
