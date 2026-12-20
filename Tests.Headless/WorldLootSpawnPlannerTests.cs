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
                parts.Add($"L:{l.SpawnSlotId}:{l.AnchorId}:{l.ZoneKind}:{l.ItemId}x{l.Quantity}:{l.PreferSecure}");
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
        public void Plan_EnforcesQuadrantsSpacingSecretsBuildingCapsAndUniqueIds()
        {
            List<WorldLootCrateAnchorSpec> crates = BuildRealisticCrateAnchors();
            List<WorldLooseItemAnchorSpec> loose = BuildRealisticLooseAnchors();
            var cfg = new WorldLootPlanConfig();

            for (int seed = 500; seed < 540; seed++)
            {
                WorldLootPlanResult plan = WorldLootSpawnPlanner.Plan(seed, 600f, crates, loose, cfg);

                Assert.That(plan.OutdoorCrates.Count, Is.InRange(cfg.MinOutdoorCrates, cfg.MaxOutdoorCrates));
                Assert.That(plan.LooseItems.Count, Is.InRange(cfg.MinLooseItems, cfg.MaxLooseItems));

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
                        Assert.That(dist, Is.GreaterThanOrEqualTo(cfg.MinCrateSpacingMeters - 0.001f),
                            $"Crate spacing violated at seed {seed}: {dist:F2}m");
                    }
                }

                Assert.That(secretCount, Is.InRange(cfg.MinSecretCaches, cfg.MaxSecretCaches));
                for (int q = 0; q < 4; q++)
                {
                    Assert.That(quadCounts[q], Is.GreaterThanOrEqualTo(cfg.MinPerQuadrant),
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

                for (int i = 0; i < plan.LooseItems.Count; i++)
                {
                    PlannedLooseItemSpawn l = plan.LooseItems[i];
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

                    for (int j = i + 1; j < plan.LooseItems.Count; j++)
                    {
                        PlannedLooseItemSpawn other = plan.LooseItems[j];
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
            var seenCrateItemIds = new HashSet<string>(StringComparer.Ordinal);

            for (int seed = 1; seed <= 250; seed++)
            {
                WorldLootPlanResult plan = WorldLootSpawnPlanner.Plan(seed, 600f, crates, loose);

                for (int i = 0; i < plan.OutdoorCrates.Count; i++)
                {
                    PlannedWorldCrateSpawn c = plan.OutdoorCrates[i];
                    Assert.That(itemsCfg.TryGetItem(c.ItemId, out ItemDefinition def), Is.True, $"Unknown crate item '{c.ItemId}'");
                    Assert.That(c.Quantity, Is.InRange(1, def.MaxStack), $"Crate quantity out of stack bounds for '{c.ItemId}'");
                    seenCrateItemIds.Add(c.ItemId);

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
                    seenLooseItemIds.Add(l.ItemId);
                }
            }

            foreach (string validId in itemsCfg.ItemsById.Keys)
            {
                Assert.That(seenLooseItemIds.Contains(validId), Is.True,
                    $"Item '{validId}' never appeared in loose item spawns across 250 seeds.");
            }
        }
    }
}
