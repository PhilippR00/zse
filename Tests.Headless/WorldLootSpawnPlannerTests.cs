using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class WorldLootSpawnPlannerTests
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = false
        };

        private static ItemsAndLoadoutsConfig LoadItemsConfig()
        {
            string repoRoot = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", ".."));
            string path = Path.Combine(repoRoot, "Assets", "_Project", "Data", "items_and_loadouts.json");
            Assert.That(File.Exists(path), Is.True, $"Missing items config at {path}");
            var data = JsonSerializer.Deserialize<ItemsAndLoadoutsConfigData>(File.ReadAllText(path), JsonOptions);
            Assert.That(data, Is.Not.Null);
            return ItemsAndLoadoutsConfig.FromData(data);
        }

        private static List<WorldLootCrateAnchorSpec> BuildRealisticCrateAnchors(int riskTier = 1)
        {
            var list = new List<WorldLootCrateAnchorSpec>();
            int id = 1;

            // 4 quadrants of a 600x600m sector: 7 normal anchors per quadrant + 2 secret anchors per quadrant (8 secrets total)
            float[][] quadOffsets =
            {
                new[] { 0f, 0f },       // SW
                new[] { 300f, 0f },     // SE
                new[] { 0f, 300f },     // NW
                new[] { 300f, 300f }    // NE
            };

            OutdoorCacheArchetype[] normalTypes =
            {
                OutdoorCacheArchetype.Roadside,
                OutdoorCacheArchetype.Garden,
                OutdoorCacheArchetype.ForestCamp,
                OutdoorCacheArchetype.Industrial
            };

            for (int q = 0; q < 4; q++)
            {
                float ox = quadOffsets[q][0];
                float oz = quadOffsets[q][1];

                float[][] normalCoords =
                {
                    new[] { 55f, 55f },
                    new[] { 125f, 55f },
                    new[] { 215f, 65f },
                    new[] { 65f, 145f },
                    new[] { 165f, 150f },
                    new[] { 245f, 165f },
                    new[] { 115f, 235f }
                };

                for (int i = 0; i < normalCoords.Length; i++)
                {
                    OutdoorCacheArchetype arch = normalTypes[(q + i) % normalTypes.Length];
                    list.Add(new WorldLootCrateAnchorSpec(
                        id++,
                        $"Q{q}_{arch}_{i}",
                        arch,
                        new SimVector3(ox + normalCoords[i][0], 5f, oz + normalCoords[i][1]),
                        (i * 45f) % 360f,
                        riskTier));
                }

                list.Add(new WorldLootCrateAnchorSpec(
                    id++,
                    $"Q{q}_Secret_A",
                    OutdoorCacheArchetype.SecretHighTier,
                    new SimVector3(ox + 225f, 8f, oz + 245f),
                    90f,
                    riskTier));
                list.Add(new WorldLootCrateAnchorSpec(
                    id++,
                    $"Q{q}_Secret_B",
                    OutdoorCacheArchetype.SecretHighTier,
                    new SimVector3(ox + 35f, 9f, oz + 255f),
                    270f,
                    riskTier));
            }

            return list;
        }

        private static List<WorldLooseItemAnchorSpec> BuildRealisticLooseAnchors(int riskTier = 1)
        {
            var list = new List<WorldLooseItemAnchorSpec>();
            int id = 100;

            // 10 buildings x 6 indoor anchors each (60 indoor anchors; max 3 per building -> capped at 30)
            for (int b = 0; b < 10; b++)
            {
                string bid = $"building_{b:00}";
                float bx = 80f + ((b % 5) * 95f);
                float bz = 140f + ((b / 5) * 180f);

                for (int a = 0; a < 6; a++)
                {
                    LooseItemZoneKind kind = a % 2 == 0 ? LooseItemZoneKind.HouseFloor : LooseItemZoneKind.HouseCounter;
                    float ax = bx + ((a % 3) * 3.0f);
                    float az = bz + ((a / 3) * 3.0f);
                    list.Add(new WorldLooseItemAnchorSpec(id++, kind, new SimVector3(ax, 5f, az), a * 60f, bid, riskTier));
                }
            }

            // 65 outdoor anchors spread across all 5 outdoor zone kinds (>= 12m apart)
            LooseItemZoneKind[] outdoorKinds =
            {
                LooseItemZoneKind.OutdoorRoadside,
                LooseItemZoneKind.OutdoorGarden,
                LooseItemZoneKind.OutdoorForest,
                LooseItemZoneKind.OutdoorIndustrial,
                LooseItemZoneKind.OutdoorPark
            };

            for (int i = 0; i < 65; i++)
            {
                int col = i % 13;
                int row = i / 13;
                float x = 35f + (col * 44f);
                float z = 45f + (row * 120f);
                LooseItemZoneKind kind = outdoorKinds[i % outdoorKinds.Length];
                list.Add(new WorldLooseItemAnchorSpec(id++, kind, new SimVector3(x, 5.2f, z), (i * 33f) % 360f, "", riskTier));
            }

            return list;
        }

        private static string BuildSignature(WorldLootPlanResult plan)
        {
            var parts = new List<string>(plan.OutdoorCrates.Count + plan.LooseItems.Count);
            for (int i = 0; i < plan.OutdoorCrates.Count; i++)
            {
                PlannedWorldCrateSpawn c = plan.OutdoorCrates[i];
                parts.Add($"C:{c.SpawnSlotId}:{c.AnchorId}:{c.CrateKind}:{c.ItemId}x{c.Quantity}:{c.PreferSecure}:{c.IsSecretHighTier}");
            }

            for (int i = 0; i < plan.LooseItems.Count; i++)
            {
                PlannedLooseItemSpawn l = plan.LooseItems[i];
                parts.Add($"L:{l.SpawnSlotId}:{l.AnchorId}:{l.ZoneKind}:{l.ItemId}x{l.Quantity}:{l.PreferSecure}:{l.Position.X:F3},{l.Position.Y:F3},{l.Position.Z:F3}:{l.YawDegrees:F2}");
            }

            return string.Join("|", parts);
        }

        [Test]
        public void Plan_IsStrictlyDeterministic_ForSameSeedAndReorderedInputs()
        {
            List<WorldLootCrateAnchorSpec> crates = BuildRealisticCrateAnchors();
            List<WorldLooseItemAnchorSpec> loose = BuildRealisticLooseAnchors();

            WorldLootPlanResult p1 = WorldLootSpawnPlanner.Plan(133742, 600f, crates, loose);
            WorldLootPlanResult p2 = WorldLootSpawnPlanner.Plan(133742, 600f, crates, loose);

            var cratesReversed = new List<WorldLootCrateAnchorSpec>(crates);
            var looseReversed = new List<WorldLooseItemAnchorSpec>(loose);
            cratesReversed.Reverse();
            looseReversed.Reverse();
            WorldLootPlanResult p3 = WorldLootSpawnPlanner.Plan(133742, 600f, cratesReversed, looseReversed);

            Assert.That(BuildSignature(p2), Is.EqualTo(BuildSignature(p1)));
            Assert.That(BuildSignature(p3), Is.EqualTo(BuildSignature(p1)));
        }

        [Test]
        public void Plan_VariesSignificantlyAcrossSeeds()
        {
            List<WorldLootCrateAnchorSpec> crates = BuildRealisticCrateAnchors();
            List<WorldLooseItemAnchorSpec> loose = BuildRealisticLooseAnchors();

            var signatures = new HashSet<string>(StringComparer.Ordinal);
            for (int seed = 1001; seed <= 1012; seed++)
            {
                WorldLootPlanResult plan = WorldLootSpawnPlanner.Plan(seed, 600f, crates, loose);
                signatures.Add(BuildSignature(plan));
            }

            Assert.That(signatures.Count, Is.EqualTo(12));
        }

        [Test]
        public void Plan_DefaultConfig_SpawnsZeroOutdoorCrates()
        {
            List<WorldLootCrateAnchorSpec> crates = BuildRealisticCrateAnchors();
            List<WorldLooseItemAnchorSpec> loose = BuildRealisticLooseAnchors();

            for (int seed = 700; seed < 720; seed++)
            {
                WorldLootPlanResult plan = WorldLootSpawnPlanner.Plan(seed, 600f, crates, loose);
                Assert.That(plan.OutdoorCrates.Count, Is.EqualTo(0),
                    $"Issue #61: Expected 0 random outdoor crates at seed {seed}, got {plan.OutdoorCrates.Count}.");
                Assert.That(plan.LooseItems.Count, Is.GreaterThan(0));
            }
        }

        [Test]
        public void Plan_EnforcesQuadrantsSpacingSecretsBuildingCapsAndUniqueIds()
        {
            List<WorldLootCrateAnchorSpec> crates = BuildRealisticCrateAnchors();
            List<WorldLooseItemAnchorSpec> loose = BuildRealisticLooseAnchors();
            var cfg = new WorldLootPlanConfig();

            // Verify explicit outdoor crate opt-in still obeys quadrants, spacing & secret rules.
            var explicitCrateCfg = new WorldLootPlanConfig
            {
                MinOutdoorCrates = 11,
                MaxOutdoorCrates = 14,
                MinSecretCaches = 2,
                MaxSecretCaches = 3
            };

            for (int seed = 500; seed < 540; seed++)
            {
                WorldLootPlanResult defaultPlan = WorldLootSpawnPlanner.Plan(seed, 600f, crates, loose, cfg);
                Assert.That(defaultPlan.OutdoorCrates.Count, Is.EqualTo(0), "Outdoor crates must stay disabled by default (Issue #61).");
                Assert.That(defaultPlan.LooseItems.Count, Is.InRange(cfg.MinLooseItems, cfg.MaxLooseItems));

                WorldLootPlanResult plan = WorldLootSpawnPlanner.Plan(seed, 600f, crates, loose, explicitCrateCfg);
                Assert.That(plan.OutdoorCrates.Count, Is.InRange(explicitCrateCfg.MinOutdoorCrates, explicitCrateCfg.MaxOutdoorCrates));
                Assert.That(plan.LooseItems.Count, Is.InRange(explicitCrateCfg.MinLooseItems, explicitCrateCfg.MaxLooseItems));

                var crateAnchorIds = new HashSet<int>();
                var crateSlotIds = new HashSet<int>();
                var quadCounts = new int[4];
                int secretCount = 0;

                for (int i = 0; i < plan.OutdoorCrates.Count; i++)
                {
                    PlannedWorldCrateSpawn c = plan.OutdoorCrates[i];
                    Assert.That(crateAnchorIds.Add(c.AnchorId), Is.True, $"Duplicate crate AnchorId {c.AnchorId}");
                    Assert.That(crateSlotIds.Add(c.SpawnSlotId), Is.True, $"Duplicate crate SpawnSlotId {c.SpawnSlotId}");
                    Assert.That(c.SpawnSlotId, Is.InRange(10000, 19999));
                    Assert.That(c.CrateKind, Is.AnyOf("Supply", "Med", "Tech"));

                    if (c.IsSecretHighTier)
                    {
                        secretCount++;
                        Assert.That(c.Archetype, Is.EqualTo(OutdoorCacheArchetype.SecretHighTier));
                    }

                    int q = (c.Position.X >= 300f ? 1 : 0) + (c.Position.Z >= 300f ? 2 : 0);
                    quadCounts[q]++;

                    for (int j = i + 1; j < plan.OutdoorCrates.Count; j++)
                    {
                        float dist = SimVector3.DistanceXZ(c.Position, plan.OutdoorCrates[j].Position);
                        Assert.That(dist, Is.GreaterThanOrEqualTo(explicitCrateCfg.MinCrateSpacingMeters - 0.001f),
                            $"Crate spacing violated at seed {seed}: {dist:F2}m");
                    }
                }

                Assert.That(secretCount, Is.InRange(explicitCrateCfg.MinSecretCaches, explicitCrateCfg.MaxSecretCaches));
                for (int q = 0; q < 4; q++)
                {
                    Assert.That(quadCounts[q], Is.GreaterThanOrEqualTo(explicitCrateCfg.MinPerQuadrant),
                        $"Quadrant {q} under-populated at seed {seed}: {quadCounts[q]}");
                }

                var looseAnchorIds = new HashSet<int>();
                var looseSlotIds = new HashSet<int>();
                var buildingCounts = new Dictionary<string, int>(StringComparer.Ordinal);
                var looseLookup = new Dictionary<int, WorldLooseItemAnchorSpec>();
                for (int i = 0; i < loose.Count; i++)
                {
                    looseLookup[loose[i].AnchorId] = loose[i];
                }

                for (int i = 0; i < defaultPlan.LooseItems.Count; i++)
                {
                    PlannedLooseItemSpawn l = defaultPlan.LooseItems[i];
                    Assert.That(looseAnchorIds.Add(l.AnchorId), Is.True, $"Duplicate loose AnchorId {l.AnchorId}");
                    Assert.That(looseSlotIds.Add(l.SpawnSlotId), Is.True, $"Duplicate loose SpawnSlotId {l.SpawnSlotId}");
                    Assert.That(l.SpawnSlotId, Is.InRange(20000, 29999));

                    WorldLooseItemAnchorSpec src = looseLookup[l.AnchorId];
                    bool indoor = l.ZoneKind == LooseItemZoneKind.HouseFloor || l.ZoneKind == LooseItemZoneKind.HouseCounter;
                    if (indoor && !string.IsNullOrEmpty(src.BuildingId))
                    {
                        buildingCounts.TryGetValue(src.BuildingId, out int cnt);
                        buildingCounts[src.BuildingId] = cnt + 1;
                        Assert.That(buildingCounts[src.BuildingId], Is.LessThanOrEqualTo(cfg.MaxLooseItemsPerBuilding));
                    }

                    for (int j = i + 1; j < defaultPlan.LooseItems.Count; j++)
                    {
                        PlannedLooseItemSpawn other = defaultPlan.LooseItems[j];
                        bool otherIndoor = other.ZoneKind == LooseItemZoneKind.HouseFloor || other.ZoneKind == LooseItemZoneKind.HouseCounter;
                        float req = (!indoor && !otherIndoor) ? cfg.MinOutdoorLooseSpacingMeters : cfg.MinIndoorLooseSpacingMeters;
                        float dist = SimVector3.DistanceXZ(l.Position, other.Position);
                        Assert.That(dist, Is.GreaterThanOrEqualTo(req - 0.001f),
                            $"Loose spacing violated at seed {seed}: {dist:F2}m < {req:F2}m");
                    }
                }
            }
        }

        [Test]
        public void Plan_DifferentSeeds_VaryLooseItemTypesPositionsAndYaw()
        {
            List<WorldLooseItemAnchorSpec> loose = BuildRealisticLooseAnchors();
            WorldLootPlanResult p1 = WorldLootSpawnPlanner.Plan(202601, 600f, null, loose);
            WorldLootPlanResult p2 = WorldLootSpawnPlanner.Plan(202602, 600f, null, loose);

            var byAnchor1 = new Dictionary<int, PlannedLooseItemSpawn>();
            for (int i = 0; i < p1.LooseItems.Count; i++)
            {
                byAnchor1[p1.LooseItems[i].AnchorId] = p1.LooseItems[i];
            }

            int sharedAnchors = 0;
            int movedAnchors = 0;
            int rotatedAnchors = 0;
            int differentItems = 0;

            for (int i = 0; i < p2.LooseItems.Count; i++)
            {
                PlannedLooseItemSpawn l2 = p2.LooseItems[i];
                if (!byAnchor1.TryGetValue(l2.AnchorId, out PlannedLooseItemSpawn l1))
                {
                    continue;
                }

                sharedAnchors++;
                if (SimVector3.DistanceXZ(l1.Position, l2.Position) > 0.05f) movedAnchors++;
                if (Math.Abs(l1.YawDegrees - l2.YawDegrees) > 1.0f) rotatedAnchors++;
                if (!string.Equals(l1.ItemId, l2.ItemId, StringComparison.Ordinal)) differentItems++;
            }

            Assert.That(sharedAnchors, Is.GreaterThanOrEqualTo(5), "Expected enough shared anchors across seeds to verify re-rolling.");
            Assert.That(movedAnchors, Is.EqualTo(sharedAnchors), "Every shared loose anchor should shift position across raid seeds.");
            Assert.That(rotatedAnchors, Is.EqualTo(sharedAnchors), "Every shared loose anchor should randomize yaw across raid seeds.");
            Assert.That(differentItems, Is.GreaterThanOrEqualTo(1), "Item types should vary across raid seeds for the same anchor.");
        }

        [Test]
        public void Plan_RejectsLooseItemsInsideBlockedObstacles_AndSkipsBoxedInAnchors()
        {
            var registry = new WorldPlacementRegistry();
            // Place a solid building directly covering anchor 100 and a vehicle covering anchor 101.
            WorldObb2D bigBuilding = WorldObb2D.FromAxisAligned(100f, 100f, 12f, 12f);
            WorldObb2D car = WorldObb2D.FromAxisAligned(220f, 220f, 1.4f, 2.8f);
            registry.Register("BlockedBuilding", in bigBuilding, PlacementCategory.PoiBuilding);
            registry.Register("BlockedCar", in car, PlacementCategory.Vehicle);
            IReadOnlyList<WorldObb2D> obstacles = WorldLootSpawnPlanner.ExtractObstacles(registry);

            var loose = new List<WorldLooseItemAnchorSpec>
            {
                // Completely boxed inside building (even max jitter of 7.5m stays inside 12m half-extent).
                new WorldLooseItemAnchorSpec(100, LooseItemZoneKind.OutdoorRoadside, new SimVector3(100f, 0f, 100f), 0f),
                // Inside car -> must be pushed clear outside car OBB + margin.
                new WorldLooseItemAnchorSpec(101, LooseItemZoneKind.OutdoorRoadside, new SimVector3(220f, 0f, 220f), 0f),
                // Clear open field anchor.
                new WorldLooseItemAnchorSpec(102, LooseItemZoneKind.OutdoorPark, new SimVector3(340f, 0f, 340f), 0f),
            };

            var cfg = new WorldLootPlanConfig
            {
                MinLooseItems = 3,
                MaxLooseItems = 3,
                EnableOutdoorRandomScatter = false,
                LooseItemClearanceRadiusMeters = 0.40f,
                LooseObstacleExtraMarginMeters = 0.25f
            };

            for (int seed = 1; seed <= 25; seed++)
            {
                WorldLootPlanResult plan = WorldLootSpawnPlanner.Plan(seed, 600f, null, loose, cfg, obstacles);
                Assert.That(plan.OutdoorCrates.Count, Is.EqualTo(0));

                bool foundBoxedIn = false;
                for (int i = 0; i < plan.LooseItems.Count; i++)
                {
                    PlannedLooseItemSpawn item = plan.LooseItems[i];
                    if (item.AnchorId == 100) foundBoxedIn = true;
                    Assert.That(
                        WorldLootSpawnPlanner.IsPositionClearOfObstacles(
                            item.Position,
                            cfg.LooseItemClearanceRadiusMeters,
                            obstacles,
                            cfg.LooseObstacleExtraMarginMeters),
                        Is.True,
                        $"Seed {seed}: Loose item from anchor {item.AnchorId} spawned inside/too close to an obstacle at ({item.Position.X:F2}, {item.Position.Z:F2}).");
                }

                Assert.That(foundBoxedIn, Is.False, $"Seed {seed}: Boxed-in anchor 100 must be skipped when no clear fallback exists.");
            }
        }

        [Test]
        public void Plan_OutdoorRandomScatter_ProducesPositionsBeyondJitter_AndClearsObstacles()
        {
            var registry = new WorldPlacementRegistry();
            for (int i = 0; i < 6; i++)
            {
                WorldObb2D obb = WorldObb2D.FromAxisAligned(120f + i * 70f, 200f + (i % 2) * 140f, 10f, 10f);
                registry.Register($"Obs_{i}", in obb, PlacementCategory.PoiBuilding);
            }
            IReadOnlyList<WorldObb2D> obstacles = WorldLootSpawnPlanner.ExtractObstacles(registry);

            List<WorldLooseItemAnchorSpec> outdoorOnly = new List<WorldLooseItemAnchorSpec>();
            for (int i = 0; i < 30; i++)
            {
                outdoorOnly.Add(new WorldLooseItemAnchorSpec(
                    500 + i,
                    LooseItemZoneKind.OutdoorForest,
                    new SimVector3(80f + (i % 6) * 80f, 0f, 80f + (i / 6) * 85f),
                    0f));
            }

            var cfg = new WorldLootPlanConfig
            {
                MinLooseItems = 20,
                MaxLooseItems = 20,
                EnableOutdoorRandomScatter = true,
                OutdoorScatterRatio = 0.6f,
                OutdoorAnchorJitterMaxMeters = 7.5f
            };

            var sourceLookup = new Dictionary<int, WorldLooseItemAnchorSpec>();
            for (int i = 0; i < outdoorOnly.Count; i++) sourceLookup[outdoorOnly[i].AnchorId] = outdoorOnly[i];

            int farScatteredCount = 0;
            for (int seed = 900; seed < 910; seed++)
            {
                WorldLootPlanResult plan = WorldLootSpawnPlanner.Plan(seed, 600f, null, outdoorOnly, cfg, obstacles);
                for (int i = 0; i < plan.LooseItems.Count; i++)
                {
                    PlannedLooseItemSpawn item = plan.LooseItems[i];
                    Assert.That(
                        WorldLootSpawnPlanner.IsPositionClearOfObstacles(
                            item.Position,
                            cfg.LooseItemClearanceRadiusMeters,
                            obstacles,
                            cfg.LooseObstacleExtraMarginMeters),
                        Is.True);

                    float distFromAnchor = SimVector3.DistanceXZ(item.Position, sourceLookup[item.AnchorId].Position);
                    if (distFromAnchor > cfg.OutdoorAnchorJitterMaxMeters + 5f)
                    {
                        farScatteredCount++;
                    }
                }
            }

            Assert.That(farScatteredCount, Is.GreaterThanOrEqualTo(20),
                "Expected outdoor random scatter to place loose items well beyond anchor jitter radius across seeds.");
        }

        [Test]
        public void Plan_IndoorAnchors_IgnoreOuterBuildingObb_AndRespectCustomClearanceDelegate()
        {
            var registry = new WorldPlacementRegistry();
            WorldObb2D building = WorldObb2D.FromAxisAligned(150f, 150f, 10f, 10f);
            registry.Register("Pharmacy", in building, PlacementCategory.PoiBuilding);
            IReadOnlyList<WorldObb2D> obstacles = WorldLootSpawnPlanner.ExtractObstacles(registry);

            var loose = new List<WorldLooseItemAnchorSpec>
            {
                new WorldLooseItemAnchorSpec(1, LooseItemZoneKind.HouseFloor, new SimVector3(150f, 0f, 150f), 0f, "pharmacy"),
                new WorldLooseItemAnchorSpec(2, LooseItemZoneKind.HouseCounter, new SimVector3(154f, 0.9f, 150f), 0f, "pharmacy"),
                // Custom delegate will block every position around anchor 3.
                new WorldLooseItemAnchorSpec(3, LooseItemZoneKind.HouseFloor, new SimVector3(145f, 0f, 145f), 0f, "pharmacy"),
            };

            var cfg = new WorldLootPlanConfig
            {
                MinLooseItems = 3,
                MaxLooseItems = 3,
                MaxLooseItemsPerBuilding = 3,
                EnableOutdoorRandomScatter = false
            };

            WorldLootPlanResult plan = WorldLootSpawnPlanner.Plan(
                4242,
                600f,
                null,
                loose,
                cfg,
                obstacles,
                (pos, zoneKind, radius) => SimVector3.DistanceXZ(pos, new SimVector3(145f, 0f, 145f)) > 2.5f);

            var keptIds = new HashSet<int>();
            for (int i = 0; i < plan.LooseItems.Count; i++) keptIds.Add(plan.LooseItems[i].AnchorId);

            Assert.That(keptIds.Contains(1), Is.True, "HouseFloor inside its own PoiBuilding OBB must remain valid.");
            Assert.That(keptIds.Contains(2), Is.True, "HouseCounter inside its own PoiBuilding OBB must remain valid.");
            Assert.That(keptIds.Contains(3), Is.False, "Indoor anchor blocked by custom clearance delegate must be skipped.");
        }

        [Test]
        public void Plan_IsStrictlyDeterministic_WithObstaclesAndScatter()
        {
            var registry = new WorldPlacementRegistry();
            WorldObb2D obsA = WorldObb2D.FromAxisAligned(180f, 200f, 8f, 6f);
            WorldObb2D obsB = WorldObb2D.FromCenterExtentsYaw(380f, 410f, 5f, 3f, 35f);
            registry.Register("A", in obsA, PlacementCategory.PoiBuilding);
            registry.Register("B", in obsB, PlacementCategory.Vehicle);
            var obs1 = new List<WorldObb2D>(WorldLootSpawnPlanner.ExtractObstacles(registry));
            var obs2 = new List<WorldObb2D>(obs1);
            obs2.Reverse();

            List<WorldLooseItemAnchorSpec> loose1 = BuildRealisticLooseAnchors();
            var loose2 = new List<WorldLooseItemAnchorSpec>(loose1);
            loose2.Reverse();

            WorldLootPlanResult p1 = WorldLootSpawnPlanner.Plan(98765, 600f, null, loose1, new WorldLootPlanConfig(), obs1);
            WorldLootPlanResult p2 = WorldLootSpawnPlanner.Plan(98765, 600f, null, loose2, new WorldLootPlanConfig(), obs2);

            Assert.That(BuildSignature(p2), Is.EqualTo(BuildSignature(p1)));
        }

        [Test]
        public void Plan_OnlyRollsValidItemsFromConfig_AndCoversAllItemsAcrossSeeds()
        {
            ItemsAndLoadoutsConfig itemsCfg = LoadItemsConfig();
            Assert.That(itemsCfg.ItemsById.Count, Is.GreaterThanOrEqualTo(23));

            List<WorldLootCrateAnchorSpec> crates = BuildRealisticCrateAnchors(riskTier: 2);
            List<WorldLooseItemAnchorSpec> loose = BuildRealisticLooseAnchors(riskTier: 2);

            var secretAllowed = new HashSet<string>(StringComparer.Ordinal)
            {
                "gun_carbine_556",
                "gun_dmr_sks",
                "gun_sniper_308",
                "gun_shotgun_12g",
                "gun_smg_9mm",
                "ammo_762",
                "ammo_308",
                "mod_suppressor",
                "mod_muzzle_brake",
                "mod_red_dot",
                "mod_scope_3x",
                "mod_scope_6x",
                "mod_extended_mag",
                "mod_quick_mag",
                "mod_tactical_light",
                "mod_laser_sight",
                "mod_vertical_grip",
                "mod_bipod",
                "mod_tactical_stock",
                "med_antidote",
                "loot_vehicle_parts"
            };

            var seenLooseItemIds = new HashSet<string>(StringComparer.Ordinal);
            var seenContainerItemIds = new HashSet<string>(StringComparer.Ordinal);
            string[] allSectors =
            {
                "sector_01_lindenstrasse",
                "sector_02_altstadt",
                "sector_03_klaerwerk",
                "sector_04_klinik",
                "sector_05_bahnhof",
                "sector_06_chemiepark"
            };

            // Add POI-typed loose anchors + medical container slots so realistic class/sector gating
            // covers all 41 regular items without leaking firearms/mods/antidote into homes.
            var overhaulLoose = new List<WorldLooseItemAnchorSpec>(loose);
            int nextAnchorId = 5000;
            overhaulLoose.Add(new WorldLooseItemAnchorSpec(nextAnchorId++, LooseItemZoneKind.HouseFloor, new SimVector3(110f, 0f, 110f), 0f, "building_wachposten_so", 3, LootBuildingClass.SecurityMilitaryPoi));
            overhaulLoose.Add(new WorldLooseItemAnchorSpec(nextAnchorId++, LooseItemZoneKind.HouseCounter, new SimVector3(114f, 0.9f, 110f), 0f, "building_wachposten_so", 3, LootBuildingClass.SecurityMilitaryPoi));
            overhaulLoose.Add(new WorldLooseItemAnchorSpec(nextAnchorId++, LooseItemZoneKind.HouseFloor, new SimVector3(118f, 0f, 110f), 0f, "building_munitionsdepot", 3, LootBuildingClass.SecurityMilitaryPoi));
            overhaulLoose.Add(new WorldLooseItemAnchorSpec(nextAnchorId++, LooseItemZoneKind.HouseCounter, new SimVector3(122f, 0.9f, 110f), 0f, "building_checkpoint_kommando", 3, LootBuildingClass.SecurityMilitaryPoi));
            overhaulLoose.Add(new WorldLooseItemAnchorSpec(nextAnchorId++, LooseItemZoneKind.HouseFloor, new SimVector3(210f, 0f, 110f), 0f, "building_kfz_werkstatt", 2, LootBuildingClass.WorkshopIndustrialPoi));
            overhaulLoose.Add(new WorldLooseItemAnchorSpec(nextAnchorId++, LooseItemZoneKind.HouseFloor, new SimVector3(310f, 0f, 110f), 0f, "building_linden_apotheke", 2, LootBuildingClass.MedicalPoi));
            overhaulLoose.Add(new WorldLooseItemAnchorSpec(nextAnchorId++, LooseItemZoneKind.HouseCounter, new SimVector3(314f, 0.9f, 110f), 0f, "building_nahkauf_markt", 1, LootBuildingClass.RetailCivilPoi));

            var medSlots = new List<LootCandidateSlotSpec>
            {
                new LootCandidateSlotSpec(1, "building_klinik_apotheke", LootBuildingClass.MedicalPoi, LootRoomType.PharmacyLab, new SimVector3(10f, 0f, 10f), 0f, 1.5f, 1.0f, LootCandidateSlotSpec.BitFor(LootContainerVisualKind.MedCooler))
            };

            var overhaulCfg = new WorldLootPlanConfig
            {
                MinLooseItems = 60,
                MaxLooseItems = 70,
                MaxLooseItemsPerBuilding = 4
            };

            for (int seed = 1; seed <= 600; seed++)
            {
                string sectorId = allSectors[seed % allSectors.Length];
                WorldLootPlanResult plan = WorldLootSpawnPlanner.Plan(seed, 600f, crates, overhaulLoose, overhaulCfg, isNight: seed % 2 == 0, sectorId: sectorId);

                for (int i = 0; i < plan.OutdoorCrates.Count; i++)
                {
                    PlannedWorldCrateSpawn c = plan.OutdoorCrates[i];
                    Assert.That(itemsCfg.TryGetItem(c.ItemId, out ItemDefinition def), Is.True, $"Unknown crate item '{c.ItemId}'");
                    Assert.That(c.Quantity, Is.InRange(1, def.MaxStack), $"Crate quantity out of stack bounds for '{c.ItemId}'");
                    seenContainerItemIds.Add(c.ItemId);

                    if (c.IsSecretHighTier)
                    {
                        Assert.That(secretAllowed.Contains(c.ItemId), Is.True, $"Unexpected secret cache item '{c.ItemId}'");
                    }

                    if (c.ItemId == "med_antidote" || c.ItemId.StartsWith("mod_", StringComparison.Ordinal))
                    {
                        Assert.That(c.PreferSecure, Is.True, $"Expected PreferSecure=true for '{c.ItemId}'");
                    }
                }

                for (int i = 0; i < plan.LooseItems.Count; i++)
                {
                    PlannedLooseItemSpawn l = plan.LooseItems[i];
                    Assert.That(itemsCfg.TryGetItem(l.ItemId, out ItemDefinition def), Is.True, $"Unknown loose item '{l.ItemId}'");
                    Assert.That(l.Quantity, Is.InRange(1, def.MaxStack), $"Loose quantity out of stack bounds for '{l.ItemId}'");
                    Assert.That(l.ItemId, Is.Not.EqualTo("med_antidote"), "med_antidote must only spawn in medical containers, never as loose floor loot.");
                    seenLooseItemIds.Add(l.ItemId);
                }

                List<PlannedContainerSpawn> medPlanned = RaidLootContainerPlanner.PlanContainers(seed, "sector_04_klinik", isNight: true, medSlots);
                for (int i = 0; i < medPlanned.Count; i++)
                {
                    for (int j = 0; j < medPlanned[i].Items.Count; j++)
                    {
                        seenContainerItemIds.Add(medPlanned[i].Items[j].ItemId);
                    }
                }
            }

            foreach (KeyValuePair<string, ItemDefinition> entry in itemsCfg.ItemsById)
            {
                if (entry.Value.IsRaidOnlyItem)
                {
                    Assert.That(seenLooseItemIds.Contains(entry.Key), Is.False,
                        $"Raid-only item '{entry.Key}' must never spawn as random loose world loot.");
                    Assert.That(seenContainerItemIds.Contains(entry.Key), Is.False,
                        $"Raid-only item '{entry.Key}' must never spawn in loot containers.");
                    continue;
                }

                if (string.Equals(entry.Key, "med_antidote", StringComparison.Ordinal))
                {
                    Assert.That(seenContainerItemIds.Contains(entry.Key), Is.True,
                        "med_antidote must remain obtainable via medical MedCooler containers.");
                    continue;
                }

                Assert.That(seenLooseItemIds.Contains(entry.Key), Is.True,
                    $"Item '{entry.Key}' never appeared in loose item spawns across 300 multi-sector seeds.");
            }
        }
    }
}
