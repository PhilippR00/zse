using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    public sealed class WorldPlacementRegistryTests
    {
        [Test]
        public void Obb2D_DetectsRotatedOverlapAndExactDistance()
        {
            WorldObb2D house = WorldObb2D.FromCenterExtentsYaw(100f, 100f, 6.0f, 5.0f, 0f);
            WorldObb2D collidingCar = WorldObb2D.FromCenterExtentsYaw(106.5f, 100f, 1.1f, 2.5f, 0f);
            WorldObb2D tooCloseCar = WorldObb2D.FromCenterExtentsYaw(107.8f, 100f, 1.1f, 2.5f, 0f);
            WorldObb2D safeCar = WorldObb2D.FromCenterExtentsYaw(108.6f, 100f, 1.1f, 2.5f, 0f);

            Assert.That(WorldObb2D.Intersects(in house, in collidingCar), Is.True);
            Assert.That(WorldObb2D.Distance(in house, in collidingCar), Is.EqualTo(0f));
            Assert.That(WorldObb2D.Distance(in house, in tooCloseCar), Is.EqualTo(0.7f).Within(0.02f));
            Assert.That(WorldObb2D.Distance(in house, in safeCar), Is.EqualTo(1.5f).Within(0.02f));
        }

        [Test]
        public void Registry_EnforcesBuildingVehicleAndVehicleContainerClearances()
        {
            var reg = new WorldPlacementRegistry();
            WorldObb2D house = WorldObb2D.FromCenterExtentsYaw(200f, 200f, 6.5f, 7.15f, 0f);
            reg.Register("ParcelHouse_00", in house, PlacementCategory.FillerBuilding);

            // Car touching house wall -> rejected (BUG-001)
            WorldObb2D clippedVan = WorldObb2D.FromCenterExtentsYaw(207.2f, 200f, 1.1f, 2.7f, 0f);
            Assert.That(reg.CanPlace(in clippedVan, PlacementCategory.Vehicle), Is.False);

            // Car 0.8m from house wall (< 1.25m required) -> rejected
            WorldObb2D closeVan = WorldObb2D.FromCenterExtentsYaw(208.4f, 200f, 1.1f, 2.7f, 0f);
            Assert.That(reg.CanPlace(in closeVan, PlacementCategory.Vehicle), Is.False);

            // Car 1.5m from house wall (>= 1.25m) -> accepted
            WorldObb2D validVan = WorldObb2D.FromCenterExtentsYaw(209.1f, 200f, 1.1f, 2.7f, 0f);
            Assert.That(reg.TryRegister("DrivewayCar_01", in validVan, PlacementCategory.Vehicle), Is.True);

            // Container cutting into or closer than 1.05m to van -> rejected (BUG-002)
            WorldObb2D clippedContainer = WorldObb2D.FromCenterExtentsYaw(211.0f, 200f, 1.3f, 3.05f, 0f);
            Assert.That(reg.CanPlace(in clippedContainer, PlacementCategory.Container), Is.False);

            // Container >= 1.2m away from van -> accepted
            WorldObb2D validContainer = WorldObb2D.FromCenterExtentsYaw(212.8f, 200f, 1.3f, 3.05f, 0f);
            Assert.That(reg.TryRegister("InfillContainer_01", in validContainer, PlacementCategory.Container), Is.True);
        }

        [Test]
        public void Registry_AllowsCarInsidePairedCarportButBlocksUnrelatedVehicles()
        {
            var reg = new WorldPlacementRegistry();
            WorldObb2D carport = WorldObb2D.FromCenterExtentsYaw(150f, 150f, 1.85f, 2.85f, 0f);
            reg.Register("Carport_1", in carport, PlacementCategory.Carport, groupId: 42);

            WorldObb2D pairedCar = WorldObb2D.FromCenterExtentsYaw(150f, 150f, 1.0f, 2.25f, 0f);
            Assert.That(reg.CanPlace(in pairedCar, PlacementCategory.Vehicle, groupId: 42), Is.True);
            Assert.That(reg.CanPlace(in pairedCar, PlacementCategory.Vehicle, groupId: 0), Is.False);
        }

        [Test]
        public void Registry_BlocksGroundCoverInsideStructuresVehiclesContainersAndFences()
        {
            var reg = new WorldPlacementRegistry();
            reg.Register("Poi_Apotheke", WorldObb2D.FromAxisAligned(300f, 300f, 7f, 7f), PlacementCategory.PoiBuilding);
            reg.Register("LotVehicle_1", WorldObb2D.FromAxisAligned(320f, 300f, 1.1f, 2.7f), PlacementCategory.Vehicle);
            reg.Register("FrontFence_1", WorldObb2D.FromAxisAligned(340f, 300f, 2.0f, 0.1f), PlacementCategory.Fence);

            // Inside POI and within 0.85m buffer outside POI -> blocked
            Assert.That(reg.IsPointBlockedForGroundCover(300f, 300f), Is.True);
            Assert.That(reg.IsPointBlockedForGroundCover(307.7f, 300f), Is.True);
            // Clearly outside POI buffer -> allowed
            Assert.That(reg.IsPointBlockedForGroundCover(309.5f, 300f), Is.False);

            // Inside vehicle & fence post buffer -> blocked
            Assert.That(reg.IsPointBlockedForGroundCover(320.5f, 301.0f), Is.True);
            Assert.That(reg.IsPointBlockedForGroundCover(341.8f, 300.3f), Is.True);
            // Outside fence buffer -> allowed
            Assert.That(reg.IsPointBlockedForGroundCover(341.8f, 301.2f), Is.False);
        }
    }
}
