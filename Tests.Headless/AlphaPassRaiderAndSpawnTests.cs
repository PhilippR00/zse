using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Core.Simulation.Tests
{
    [TestFixture]
    public sealed class AlphaPassRaiderAndSpawnTests
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = false
        };

        private static string DataPath(string fileName)
        {
            string repoRoot = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", ".."));
            return Path.Combine(repoRoot, "Assets", "_Project", "Data", fileName);
        }

        private static T LoadJson<T>(string fileName)
        {
            string raw = File.ReadAllText(DataPath(fileName));
            return JsonSerializer.Deserialize<T>(raw, JsonOptions);
        }

        [Test]
        public void OutpostChest_FormatLootSummaryDe_ListsExactItemsQuantitiesSecureTagAndOverflow_Issue121()
        {
            ItemsAndLoadoutsConfig items = ItemsAndLoadoutsConfig.FromData(LoadJson<ItemsAndLoadoutsConfigData>("items_and_loadouts.json"));

            var added = new List<OutpostLootStackSpec>
            {
                new OutpostLootStackSpec("mod_suppressor", 1, preferSecure: true),
                new OutpostLootStackSpec("ammo_762", 16, preferSecure: false)
            };
            var overflow = new List<OutpostLootStackSpec>
            {
                new OutpostLootStackSpec("loot_med_kit", 2, preferSecure: false)
            };

            string msg = RaiderOutpostChestLootPlanner.FormatLootSummaryDe(added, overflow, items.GetDisplayName);
            Assert.That(msg, Does.Contain("Außenposten-Truhe geöffnet!"));
            Assert.That(msg, Does.Contain($"{items.GetDisplayName("mod_suppressor")} x1 (Schutzfach)"));
            Assert.That(msg, Does.Contain($"{items.GetDisplayName("ammo_762")} x16"));
            Assert.That(msg, Does.Not.Contain($"{items.GetDisplayName("ammo_762")} x16 (Schutzfach)"));
            Assert.That(msg, Does.Not.Contain("(Secure)"));
            Assert.That(msg, Does.Contain("Vor der Truhe abgelegt (Rucksack voll):"));
            Assert.That(msg, Does.Contain($"{items.GetDisplayName("loot_med_kit")} x2"));
            Assert.That(msg, Does.Not.Contain("High-Tier-Beute erhalten"));

            string addedOnly = RaiderOutpostChestLootPlanner.FormatLootSummaryDe(added, Array.Empty<OutpostLootStackSpec>(), items.GetDisplayName);
            Assert.That(addedOnly, Does.Contain("Erhalten:"));
            Assert.That(addedOnly, Does.Not.Contain("Rucksack voll"));

            string overflowOnly = RaiderOutpostChestLootPlanner.FormatLootSummaryDe(Array.Empty<OutpostLootStackSpec>(), overflow, items.GetDisplayName);
            Assert.That(overflowOnly, Does.Contain("Rucksack voll"));
            Assert.That(overflowOnly, Does.Contain("Vor der Truhe abgelegt:"));
            Assert.That(overflowOnly, Does.Not.Contain("Erhalten:"));

            string emptyMsg = RaiderOutpostChestLootPlanner.FormatLootSummaryDe(Array.Empty<OutpostLootStackSpec>(), Array.Empty<OutpostLootStackSpec>(), items.GetDisplayName);
            Assert.That(emptyMsg, Does.Contain("Keine Beute gefunden"));
        }

        [Test]
        public void OutpostChest_AllRolledItemsHaveRealDisplayNamesAndAppearInSummary_Issue121()
        {
            ItemsAndLoadoutsConfig items = ItemsAndLoadoutsConfig.FromData(LoadJson<ItemsAndLoadoutsConfigData>("items_and_loadouts.json"));

            for (int tier = 1; tier <= 6; tier++)
            {
                for (int nightFlag = 0; nightFlag <= 1; nightFlag++)
                {
                    bool isNight = nightFlag == 1;
                    for (int seed = 1; seed <= 35; seed++)
                    {
                        List<OutpostLootStackSpec> rolled = RaiderOutpostChestLootPlanner.RollChestLoot(tier, isNight, seed);
                        Assert.That(rolled.Count, Is.InRange(2, 3));

                        string summary = RaiderOutpostChestLootPlanner.FormatLootSummaryDe(rolled, Array.Empty<OutpostLootStackSpec>(), items.GetDisplayName);
                        for (int i = 0; i < rolled.Count; i++)
                        {
                            OutpostLootStackSpec st = rolled[i];
                            Assert.That(items.TryGetItem(st.ItemId, out ItemDefinition def), Is.True, $"Missing item definition for '{st.ItemId}'.");
                            Assert.That(string.IsNullOrWhiteSpace(def.DisplayName), Is.False);
                            Assert.That(def.DisplayName, Is.Not.EqualTo(st.ItemId));
                            Assert.That(summary, Does.Contain($"{def.DisplayName} x{st.Quantity}"));
                        }
                    }
                }
            }
        }

        [Test]
        public void RoamingRaiderSquads_AlwaysDisabled_WhileOutpostRaidersStayActive_Issue124()
        {
            var forcedData = new LivingWorldConfigData
            {
                enabled = true,
                raiderOutpostEnabled = true,
                raiderRoamingSquadCountMin = 3,
                raiderRoamingSquadCountMax = 5
            };
            LivingWorldConfig cfg = LivingWorldConfig.FromData(forcedData);
            Assert.That(cfg.RaiderRoamingSquadCountMin, Is.EqualTo(0));
            Assert.That(cfg.RaiderRoamingSquadCountMax, Is.EqualTo(0));

            var playerSpawns = new[] { new SimVector3(80f, 0f, 80f) };
            var exfils = new[] { new SimVector3(520f, 0f, 520f) };
            var mainPois = new[] { new SimVector3(380f, 0f, 380f) };
            var candidates = new List<OutpostBuildingCandidate>
            {
                new OutpostBuildingCandidate("house_01", new SimVector3(240f, 0f, 260f), 120f, 0f, false, 4),
                new OutpostBuildingCandidate("house_02", new SimVector3(300f, 0f, 240f), 130f, 90f, false, 4),
                new OutpostBuildingCandidate("house_03", new SimVector3(260f, 0f, 330f), 110f, 180f, false, 4)
            };

            string[] sectors =
            {
                "sector_01_lindenstrasse",
                "sector_02_altstadt",
                "sector_03_klaerwerk",
                "sector_04_klinik",
                "sector_05_bahnhof",
                "sector_06_chemiepark"
            };

            for (int s = 0; s < sectors.Length; s++)
            {
                for (int seed = 10; seed < 25; seed++)
                {
                    Assert.That(
                        RaiderRoamingSquadPlanner.PlanRoamingSquads(sectors[s], seed, 600f, playerSpawns, cfg),
                        Is.Empty);

                    RaiderOutpostPlan outpost = RaiderOutpostPlanner.PlanOutpost(
                        sectors[s], seed, isNight: s % 2 == 1, candidates, playerSpawns, exfils, mainPois, cfg);
                    Assert.That(outpost, Is.Not.Null);
                    Assert.That(outpost.IsValid, Is.True);
                    Assert.That(outpost.Roster.Count, Is.InRange(4, 7));
                    Assert.That(outpost.Roster, Has.Member(RaiderRole.Leader));
                }
            }
        }
    }
}
