using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class DynamicSpawnZonePlannerTests
    {
        private static BuildingSpawnSpec BuildPharmacySpec()
        {
            var f0Candidates = new List<SimVector3>();
            for (int x = 0; x < 6; x++)
            {
                for (int z = 1; z < 6; z++)
                {
                    f0Candidates.Add(new SimVector3(14f + x * 2f, 0f, 1f + z * 2f));
                }
            }

            var f1Candidates = new List<SimVector3>();
            for (int x = 0; x < 6; x++)
            {
                for (int z = 1; z < 6; z++)
                {
                    f1Candidates.Add(new SimVector3(14f + x * 2f, 3.5f, 1f + z * 2f));
                }
            }

            return new BuildingSpawnSpec(
                buildingMinEnemies: 1,
                buildingMaxEnemies: 4,
                zones: new[]
                {
                    new RoomSpawnZoneSpec("f0_sales_and_back", 0, 2, 0.75f, 0.25f, f0Candidates),
                    new RoomSpawnZoneSpec("f1_upper_rooms", 0, 2, 0.55f, 0.45f, f1Candidates),
                },
                cellJitterRadiusMeters: 0.35f);
        }

        [Test]
        public void PlanSpawns_IsDeterministic_ForSameSeed()
        {
            BuildingSpawnSpec spec = BuildPharmacySpec();
            List<PlannedEnemySpawn> a = DynamicSpawnZonePlanner.PlanSpawns(spec, 421337);
            List<PlannedEnemySpawn> b = DynamicSpawnZonePlanner.PlanSpawns(spec, 421337);

            Assert.That(a.Count, Is.EqualTo(b.Count));
            for (int i = 0; i < a.Count; i++)
            {
                Assert.That(a[i].ZoneId, Is.EqualTo(b[i].ZoneId));
                Assert.That(a[i].Archetype, Is.EqualTo(b[i].Archetype));
                Assert.That(a[i].Position.X, Is.EqualTo(b[i].Position.X).Within(1e-5f));
                Assert.That(a[i].Position.Y, Is.EqualTo(b[i].Position.Y).Within(1e-5f));
                Assert.That(a[i].Position.Z, Is.EqualTo(b[i].Position.Z).Within(1e-5f));
            }
        }

        [Test]
        public void PlanSpawns_AlwaysRespectsBuildingAndZoneBudgets()
        {
            BuildingSpawnSpec spec = BuildPharmacySpec();
            var observedTotals = new HashSet<int>();
            var observedArchetypes = new HashSet<EnemyArchetype>();
            var observedPositions = new HashSet<string>();

            for (int seed = 1; seed <= 200; seed++)
            {
                List<PlannedEnemySpawn> spawns = DynamicSpawnZonePlanner.PlanSpawns(spec, seed);
                Assert.That(spawns.Count, Is.InRange(1, 4), $"Seed {seed} violated building min/max.");
                observedTotals.Add(spawns.Count);

                int f0Count = spawns.Count(s => s.ZoneId == "f0_sales_and_back");
                int f1Count = spawns.Count(s => s.ZoneId == "f1_upper_rooms");
                Assert.That(f0Count, Is.InRange(0, 2));
                Assert.That(f1Count, Is.InRange(0, 2));

                foreach (PlannedEnemySpawn s in spawns)
                {
                    observedArchetypes.Add(s.Archetype);
                    observedPositions.Add($"{(int)s.Position.X}_{(int)s.Position.Y}_{(int)s.Position.Z}");
                }
            }

            // Unpredictability check: multiple totals, both archetypes, and many distinct rooms/cells occur
            Assert.That(observedTotals.Count, Is.GreaterThanOrEqualTo(3), "Should vary enemy counts across raids.");
            Assert.That(observedArchetypes.Contains(EnemyArchetype.Walker), Is.True);
            Assert.That(observedArchetypes.Contains(EnemyArchetype.Runner), Is.True);
            Assert.That(observedPositions.Count, Is.GreaterThanOrEqualTo(20), "Should spread spawns across rooms.");
        }
    }
}
