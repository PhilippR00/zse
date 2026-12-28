using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class TraderContractsAndMigrationTests
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = false
        };

        private static string GetRepoRoot()
        {
            return Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", ".."));
        }

        private static string GetDataPath(string fileName)
        {
            return Path.Combine(GetRepoRoot(), "Assets", "_Project", "Data", fileName);
        }

        private static ContractCatalogConfig LoadContractsFromJson()
        {
            string json = File.ReadAllText(GetDataPath("contracts.json"));
            ContractCatalogConfigData data = JsonSerializer.Deserialize<ContractCatalogConfigData>(json, JsonOptions);
            Assert.That(data, Is.Not.Null);
            return ContractCatalogConfig.FromData(data);
        }

        private static TraderCatalogConfig LoadTradersFromJson()
        {
            string json = File.ReadAllText(GetDataPath("traders.json"));
            TraderCatalogConfigData data = JsonSerializer.Deserialize<TraderCatalogConfigData>(json, JsonOptions);
            Assert.That(data, Is.Not.Null);
            return TraderCatalogConfig.FromData(data);
        }

        private static SectorCatalogConfig LoadSectorsFromJson()
        {
            return SectorCatalogConfig.FromJson(File.ReadAllText(GetDataPath("sectors.json")));
        }

        private static ItemsAndLoadoutsConfig LoadItemsFromJson()
        {
            string json = File.ReadAllText(GetDataPath("items_and_loadouts.json"));
            ItemsAndLoadoutsConfigData data = JsonSerializer.Deserialize<ItemsAndLoadoutsConfigData>(json, JsonOptions);
            Assert.That(data, Is.Not.Null);
            return ItemsAndLoadoutsConfig.FromData(data);
        }

        private static Dictionary<string, HashSet<string>> LoadAllWorldMasterPois()
        {
            var map = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            string mapsDir = Path.Combine(GetRepoRoot(), "Assets", "_Project", "Data", "Maps");
            string[] files = Directory.GetFiles(mapsDir, "world_master.json", SearchOption.AllDirectories);
            Assert.That(files.Length, Is.EqualTo(6), "Expected 6 sector world_master.json files.");

            for (int i = 0; i < files.Length; i++)
            {
                string sectorId = Path.GetFileName(Path.GetDirectoryName(files[i]));
                var pois = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(files[i])))
                {
                    if (doc.RootElement.TryGetProperty("pois", out JsonElement poisEl))
                    {
                        foreach (JsonElement poi in poisEl.EnumerateArray())
                        {
                            if (poi.TryGetProperty("id", out JsonElement idEl))
                            {
                                string id = idEl.GetString();
                                if (!string.IsNullOrWhiteSpace(id))
                                {
                                    pois.Add(ContractService.NormalizePoiId(id));
                                }
                            }
                        }
                    }
                }

                map[sectorId] = pois;
            }

            return map;
        }

        private static void AssertContractsEqual(ContractDefinition a, ContractDefinition b)
        {
            Assert.That(a.ContractId, Is.EqualTo(b.ContractId));
            Assert.That(a.TraderId, Is.EqualTo(b.TraderId));
            Assert.That(a.TitleDe, Is.EqualTo(b.TitleDe));
            Assert.That(a.DescriptionDe, Is.EqualTo(b.DescriptionDe));
            Assert.That(a.IsRepeatable, Is.EqualTo(b.IsRepeatable));
            Assert.That(a.ChainOrder, Is.EqualTo(b.ChainOrder));
            Assert.That(a.PrerequisiteContractId, Is.EqualTo(b.PrerequisiteContractId));
            Assert.That(a.PrimarySectorId, Is.EqualTo(b.PrimarySectorId));
            Assert.That(a.RequiresVehicle, Is.EqualTo(b.RequiresVehicle));
            Assert.That(a.IsNightContract, Is.EqualTo(b.IsNightContract));
            Assert.That(a.RewardCredits, Is.EqualTo(b.RewardCredits));
            Assert.That(a.RewardXp, Is.EqualTo(b.RewardXp));
            Assert.That(a.RewardReputationPoints, Is.EqualTo(b.RewardReputationPoints));
            Assert.That(a.UnlocksTraderOfferId, Is.EqualTo(b.UnlocksTraderOfferId));
            Assert.That(a.RewardItems, Is.EqualTo(b.RewardItems));
            Assert.That(a.Objectives.Count, Is.EqualTo(b.Objectives.Count));

            for (int i = 0; i < a.Objectives.Count; i++)
            {
                ContractObjectiveDefinition oa = a.Objectives[i];
                ContractObjectiveDefinition ob = b.Objectives[i];
                Assert.That(oa.ObjectiveId, Is.EqualTo(ob.ObjectiveId));
                Assert.That(oa.Type, Is.EqualTo(ob.Type));
                Assert.That(oa.DescriptionDe, Is.EqualTo(ob.DescriptionDe));
                Assert.That(oa.TargetId, Is.EqualTo(ob.TargetId));
                Assert.That(oa.TargetDisplayName, Is.EqualTo(ob.TargetDisplayName));
                Assert.That(oa.SectorId, Is.EqualTo(ob.SectorId));
                Assert.That(oa.MinSectorRiskLevel, Is.EqualTo(ob.MinSectorRiskLevel));
                Assert.That(oa.EnemyArchetype, Is.EqualTo(ob.EnemyArchetype));
                Assert.That(oa.RaiderRole, Is.EqualTo(ob.RaiderRole));
                Assert.That(oa.RequireExtract, Is.EqualTo(ob.RequireExtract));
                Assert.That(oa.RequireNight, Is.EqualTo(ob.RequireNight));
                Assert.That(oa.RequiredCount, Is.EqualTo(ob.RequiredCount));
            }
        }

        [Test]
        public void ContractsJson_MatchesDefault_AndValidatesAllIdsAgainstRealData()
        {
            string rawContractsJson = File.ReadAllText(GetDataPath("contracts.json"));
            ContractCatalogConfig fromJson = LoadContractsFromJson();
            Assert.That(ContractCatalogConfig.TryFromJson(rawContractsJson, out ContractCatalogConfig fromSimpleJson, out string err), Is.True, err);
            ContractCatalogConfig fromDefault = ContractCatalogConfig.Default();

            TraderCatalogConfig traders = LoadTradersFromJson();
            SectorCatalogConfig sectors = LoadSectorsFromJson();
            ItemsAndLoadoutsConfig items = LoadItemsFromJson();
            Dictionary<string, HashSet<string>> worldPois = LoadAllWorldMasterPois();

            Assert.That(fromJson.StoryContracts.Count, Is.EqualTo(18));
            Assert.That(fromDefault.StoryContracts.Count, Is.EqualTo(18));
            Assert.That(fromSimpleJson.StoryContracts.Count, Is.EqualTo(18));
            Assert.That(fromJson.RepeatableTemplates.Count, Is.EqualTo(fromDefault.RepeatableTemplates.Count));
            Assert.That(fromSimpleJson.RepeatableTemplates.Count, Is.EqualTo(fromDefault.RepeatableTemplates.Count));

            for (int i = 0; i < fromDefault.StoryContracts.Count; i++)
            {
                AssertContractsEqual(fromJson.StoryContracts[i], fromDefault.StoryContracts[i]);
                AssertContractsEqual(fromSimpleJson.StoryContracts[i], fromDefault.StoryContracts[i]);
            }

            // Validate exact 6-step story chains per trader
            string[] traderIds = { "trader_medic", "trader_tech", "trader_quartermaster" };
            for (int t = 0; t < traderIds.Length; t++)
            {
                string tid = traderIds[t];
                TraderDefinition trader = traders.FindById(tid);
                Assert.That(trader, Is.Not.Null, tid);

                List<ContractDefinition> chain = fromJson.GetStoryContractsForTrader(tid);
                Assert.That(chain.Count, Is.EqualTo(6), tid);
                for (int i = 0; i < chain.Count; i++)
                {
                    ContractDefinition c = chain[i];
                    Assert.That(c.ChainOrder, Is.EqualTo(i + 1), c.ContractId);
                    Assert.That(c.IsRepeatable, Is.False, c.ContractId);
                    Assert.That(c.RewardReputationPoints, Is.GreaterThan(0), c.ContractId);
                    string expectedPrereq = i == 0 ? string.Empty : chain[i - 1].ContractId;
                    Assert.That(c.PrerequisiteContractId, Is.EqualTo(expectedPrereq), c.ContractId);

                    if (!string.IsNullOrEmpty(c.PrimarySectorId))
                    {
                        Assert.That(sectors.FindById(c.PrimarySectorId), Is.Not.Null, $"{c.ContractId} primarySectorId '{c.PrimarySectorId}'");
                    }

                    if (!string.IsNullOrEmpty(c.UnlocksTraderOfferId))
                    {
                        TraderOfferDefinition unlockedOffer = trader.FindOffer(c.UnlocksTraderOfferId);
                        Assert.That(unlockedOffer, Is.Not.Null, $"{c.ContractId} unlocksTraderOfferId '{c.UnlocksTraderOfferId}'");
                        Assert.That(unlockedOffer.RequiredCompletedContractId, Is.EqualTo(c.ContractId));
                    }

                    for (int r = 0; r < c.RewardItems.Count; r++)
                    {
                        Assert.That(items.TryGetItem(c.RewardItems[r].ItemId, out _), Is.True,
                            $"{c.ContractId} reward item '{c.RewardItems[r].ItemId}' missing.");
                    }

                    ValidateObjectives(c.ContractId, c.Objectives, sectors, items, worldPois);
                }
            }

            // Validate repeatable templates too
            for (int i = 0; i < fromDefault.RepeatableTemplates.Count; i++)
            {
                RepeatableContractTemplate jt = fromJson.RepeatableTemplates[i];
                RepeatableContractTemplate dt = fromDefault.RepeatableTemplates[i];
                Assert.That(jt.TemplateId, Is.EqualTo(dt.TemplateId));
                Assert.That(jt.TraderId, Is.EqualTo(dt.TraderId));
                Assert.That(jt.TitleDe, Is.EqualTo(dt.TitleDe));
                Assert.That(jt.DescriptionDe, Is.EqualTo(dt.DescriptionDe));
                Assert.That(jt.BaseRewardCredits, Is.EqualTo(dt.BaseRewardCredits));
                Assert.That(jt.BaseRewardXp, Is.EqualTo(dt.BaseRewardXp));
                Assert.That(jt.RewardReputationPoints, Is.EqualTo(0), $"Issue #138: Repeatable template '{jt.TemplateId}' must grant 0 reputation.");
                Assert.That(dt.RewardReputationPoints, Is.EqualTo(0), $"Issue #138: Default repeatable template '{dt.TemplateId}' must grant 0 reputation.");
                Assert.That(jt.RewardItems, Is.EqualTo(dt.RewardItems));
                Assert.That(traders.FindById(jt.TraderId), Is.Not.Null);
                if (!string.IsNullOrEmpty(jt.PrimarySectorId))
                {
                    Assert.That(sectors.FindById(jt.PrimarySectorId), Is.Not.Null, jt.TemplateId);
                }

                for (int r = 0; r < jt.RewardItems.Count; r++)
                {
                    Assert.That(items.TryGetItem(jt.RewardItems[r].ItemId, out _), Is.True,
                        $"{jt.TemplateId} reward item '{jt.RewardItems[r].ItemId}' missing.");
                }

                ValidateObjectives(jt.TemplateId, jt.Objectives, sectors, items, worldPois);
            }

            // Check traders.json parity for Dual-Gate Light fields & milestone offers
            TraderCatalogConfig defaultTraders = TraderCatalogConfig.Default();
            for (int t = 0; t < traders.Traders.Count; t++)
            {
                TraderDefinition jt = traders.Traders[t];
                TraderDefinition dt = defaultTraders.FindById(jt.TraderId);
                Assert.That(jt.RepLevel2RequiredContracts, Is.EqualTo(dt.RepLevel2RequiredContracts));
                Assert.That(jt.RepLevel3RequiredContracts, Is.EqualTo(dt.RepLevel3RequiredContracts));
                for (int o = 0; o < jt.Offers.Count; o++)
                {
                    Assert.That(dt.FindOffer(jt.Offers[o].OfferId).RequiredCompletedContractId,
                        Is.EqualTo(jt.Offers[o].RequiredCompletedContractId));
                }
            }
        }

        private static void ValidateObjectives(
            string ownerId,
            IReadOnlyList<ContractObjectiveDefinition> objectives,
            SectorCatalogConfig sectors,
            ItemsAndLoadoutsConfig items,
            Dictionary<string, HashSet<string>> worldPois)
        {
            for (int o = 0; o < objectives.Count; o++)
            {
                ContractObjectiveDefinition obj = objectives[o];
                if (!string.IsNullOrEmpty(obj.SectorId))
                {
                    Assert.That(sectors.FindById(obj.SectorId), Is.Not.Null,
                        $"{ownerId}/{obj.ObjectiveId} unknown sector '{obj.SectorId}'.");
                }

                if (obj.Type == ContractObjectiveType.VisitPoi)
                {
                    Assert.That(string.IsNullOrEmpty(obj.SectorId), Is.False,
                        $"{ownerId}/{obj.ObjectiveId} VisitPoi must specify sectorId.");
                    Assert.That(worldPois.TryGetValue(obj.SectorId, out HashSet<string> sectorPois), Is.True,
                        $"{ownerId}/{obj.ObjectiveId} missing world_master for '{obj.SectorId}'.");
                    Assert.That(sectorPois.Contains(obj.NormalizedTargetPoiId), Is.True,
                        $"{ownerId}/{obj.ObjectiveId} unknown POI '{obj.TargetId}' (normalized '{obj.NormalizedTargetPoiId}') in '{obj.SectorId}'.");
                }
                else if (obj.Type == ContractObjectiveType.DeliverItems)
                {
                    Assert.That(items.TryGetItem(obj.TargetId, out _), Is.True,
                        $"{ownerId}/{obj.ObjectiveId} unknown item '{obj.TargetId}'.");
                }

                if (!string.IsNullOrEmpty(obj.EnemyArchetype))
                {
                    Assert.That(Enum.TryParse(obj.EnemyArchetype, ignoreCase: false, out EnemyArchetype _), Is.True,
                        $"{ownerId}/{obj.ObjectiveId} unknown EnemyArchetype '{obj.EnemyArchetype}'.");
                }

                if (!string.IsNullOrEmpty(obj.RaiderRole))
                {
                    Assert.That(Enum.TryParse(obj.RaiderRole, ignoreCase: false, out RaiderRole _), Is.True,
                        $"{ownerId}/{obj.ObjectiveId} unknown RaiderRole '{obj.RaiderRole}'.");
                }
            }
        }

        [Test]
        public void Max3Slots_Abandon_StoryChaining_AndPoiNormalization_WorkDeterministically()
        {
            ContractCatalogConfig catalog = LoadContractsFromJson();
            ItemsAndLoadoutsConfig items = LoadItemsFromJson();
            var profile = new PlayerProfileState(items);

            // POI normalization handles building_* prefixes, paths, and sanitaetsstation special case
            Assert.That(ContractService.NormalizePoiId("building_linden_apotheke"), Is.EqualTo("poi_linden_apotheke"));
            Assert.That(ContractService.NormalizePoiId("buildings/building_sanitaetsstation_sued.json"), Is.EqualTo("poi_sanitaetszelt_sued"));
            Assert.That(ContractService.NormalizePoiId("poi_sanitaetszelt_sued"), Is.EqualTo("poi_sanitaetszelt_sued"));

            // Step 2 locked until Step 1 completed
            ContractActionResult lockedRes = ContractService.TryAcceptContract(profile, "contract_medic_02", catalog);
            Assert.That(lockedRes.Succeeded, Is.False);
            Assert.That(lockedRes.FailureReason, Is.EqualTo(ContractFailureReason.PrerequisiteNotMet));

            // Accept 3 contracts across all 3 traders
            Assert.That(ContractService.TryAcceptContract(profile, "contract_medic_01", catalog).Succeeded, Is.True);
            Assert.That(ContractService.TryAcceptContract(profile, "contract_tech_01", catalog).Succeeded, Is.True);
            Assert.That(ContractService.TryAcceptContract(profile, "contract_qm_01", catalog).Succeeded, Is.True);
            Assert.That(profile.ActiveContracts.Count, Is.EqualTo(3));

            // 4th contract blocked (MaxActiveContracts = 3)
            ContractService.EnsureRepeatableOffersInitialized(profile, catalog);
            string repId = profile.OfferedRepeatableContracts[0].contractId;
            ContractActionResult fourth = ContractService.TryAcceptContract(profile, repId, catalog);
            Assert.That(fourth.Succeeded, Is.False);
            Assert.That(fourth.FailureReason, Is.EqualTo(ContractFailureReason.MaxActiveReached));

            // Abandon opens slot again
            ContractActionResult abandon = ContractService.TryAbandonContract(profile, "contract_tech_01", catalog);
            Assert.That(abandon.Succeeded, Is.True);
            Assert.That(profile.ActiveContracts.Count, Is.EqualTo(2));
            Assert.That(ContractService.TryAcceptContract(profile, repId, catalog).Succeeded, Is.True);
        }

        [Test]
        public void RepeatableRotation_RespectsVehicleGate_AppliesNightBonus_AndKeepsAcceptedSnapshots()
        {
            ContractCatalogConfig catalog = LoadContractsFromJson();
            SectorCatalogConfig sectors = LoadSectorsFromJson();
            ItemsAndLoadoutsConfig items = LoadItemsFromJson();
            var profile = new PlayerProfileState(items);
            profile.SetContractRotationState(0x12345678u, 0);

            // Without vehicle unlocked: zero Vehicle-sector repeatable offers across 30 rotations
            profile.SetVehicleUnlocked(false);
            bool sawNightWithoutVeh = false;
            for (int r = 0; r < 30; r++)
            {
                ContractService.RotateRepeatableOffersAfterRaid(profile, catalog, sectors);
                Assert.That(profile.OfferedRepeatableContracts.Count, Is.EqualTo(6));
                for (int i = 0; i < profile.OfferedRepeatableContracts.Count; i++)
                {
                    ContractDefinitionData offer = profile.OfferedRepeatableContracts[i];
                    Assert.That(offer.requiresVehicle, Is.False, offer.contractId);
                    Assert.That(ContractService.IsSectorVehicleRequired(offer.primarySectorId, sectors), Is.False, offer.contractId);
                    if (offer.isNightContract)
                    {
                        sawNightWithoutVeh = true;
                        RepeatableContractTemplate tpl = FindTemplateByOfferId(catalog, offer.contractId);
                        Assert.That(offer.rewardCredits, Is.EqualTo((int)Math.Round(tpl.BaseRewardCredits * 1.35, MidpointRounding.AwayFromZero)));
                        Assert.That(offer.rewardXp, Is.EqualTo((int)Math.Round(tpl.BaseRewardXp * 1.35, MidpointRounding.AwayFromZero)));
                        for (int o = 0; o < offer.objectives.Count; o++)
                        {
                            if (!string.Equals(offer.objectives[o].type, "DeliverItems", StringComparison.OrdinalIgnoreCase))
                            {
                                Assert.That(offer.objectives[o].requireNight, Is.True);
                            }
                        }
                    }
                }
            }
            Assert.That(sawNightWithoutVeh, Is.True, "Expected at least one night repeatable across 30 rotations (180 offers).");

            // Accept one repeatable contract, then rotate -> accepted contract remains resolvable & claimable!
            ContractDefinitionData acceptedRaw = profile.OfferedRepeatableContracts[0];
            Assert.That(ContractService.TryAcceptContract(profile, acceptedRaw.contractId, catalog).Succeeded, Is.True);

            // Unlock vehicle -> rotations now also roll Sectors 04-06
            profile.SetVehicleUnlocked(true);
            bool sawVehicleSectorOffer = false;
            for (int r = 0; r < 25; r++)
            {
                ContractService.RotateRepeatableOffersAfterRaid(profile, catalog, sectors);
                for (int i = 0; i < profile.OfferedRepeatableContracts.Count; i++)
                {
                    ContractDefinitionData offer = profile.OfferedRepeatableContracts[i];
                    if (offer.requiresVehicle || ContractService.IsSectorVehicleRequired(offer.primarySectorId, sectors))
                    {
                        sawVehicleSectorOffer = true;
                    }
                }
            }
            Assert.That(sawVehicleSectorOffer, Is.True, "Expected Vehicle-sector repeatables once vehicleUnlocked == true.");
            Assert.That(ContractService.ResolveContract(profile, acceptedRaw.contractId, catalog), Is.Not.Null,
                "Accepted repeatable contract must stay resolvable via snapshot after rotations.");
        }

        private static RepeatableContractTemplate FindTemplateByOfferId(ContractCatalogConfig catalog, string generatedId)
        {
            for (int i = 0; i < catalog.RepeatableTemplates.Count; i++)
            {
                if (generatedId.EndsWith("_" + catalog.RepeatableTemplates[i].TemplateId, StringComparison.Ordinal))
                {
                    return catalog.RepeatableTemplates[i];
                }
            }

            Assert.Fail($"No template matched generated contractId '{generatedId}'.");
            return null;
        }

        [Test]
        public void RaidContractTracker_DeathVsExfil_CompassExcludesOutposts_AndTrackerCapsAtThree()
        {
            ContractCatalogConfig catalog = LoadContractsFromJson();
            ItemsAndLoadoutsConfig items = LoadItemsFromJson();
            var profile = new PlayerProfileState(items);

            // Active: medic_01 (VisitPoi + Extract), qm_01 (KillZombies 8 + ExtractFromSector), tech_04 (OpenOutpostChest via prereq setup)
            Assert.That(ContractService.TryAcceptContract(profile, "contract_medic_01", catalog).Succeeded, Is.True);
            Assert.That(ContractService.TryAcceptContract(profile, "contract_qm_01", catalog).Succeeded, Is.True);
            profile.MarkStoryContractCompleted("contract_tech_01");
            profile.MarkStoryContractCompleted("contract_tech_02");
            profile.MarkStoryContractCompleted("contract_tech_03");
            Assert.That(ContractService.TryAcceptContract(profile, "contract_tech_04", catalog).Succeeded, Is.True);

            // Raid 1 (Death): Visit apotheke via building_ prefix, kill 3 zombies, open 1 chest
            var trackerDeath = RaidContractTracker.CreateForRaid(profile, catalog);
            Assert.That(trackerDeath.RecordPoiVisited("buildings/building_linden_apotheke.json", "sector_01_lindenstrasse", 2, false), Is.EqualTo(1));
            for (int i = 0; i < 3; i++)
            {
                trackerDeath.RecordZombieKill(EnemyArchetype.Walker, "sector_01_lindenstrasse", 2, false);
            }
            Assert.That(trackerDeath.RecordOutpostChestOpened("sector_01_lindenstrasse", 2, false), Is.EqualTo(1));

            // Tracker HUD shows at most 3 entries and shows pending extract hint
            List<RaidContractTrackerEntry> hudEntries = trackerDeath.GetRelevantTrackerEntries("sector_01_lindenstrasse", 2);
            Assert.That(hudEntries.Count, Is.LessThanOrEqualTo(3));
            Assert.That(hudEntries[0].IsPendingExtract, Is.True);
            Assert.That(hudEntries[0].StatusBadgeDe, Is.EqualTo("erreicht — extrahiere lebend!"));

            // Compass returns ONLY fixed VisitPoi target, NEVER OpenOutpostChest!
            List<ContractCompassPoiTarget> compass = trackerDeath.GetCompassPoiTargets("sector_01_lindenstrasse");
            Assert.That(compass.Count, Is.EqualTo(1));
            Assert.That(compass[0].PoiId, Is.EqualTo("poi_linden_apotheke"));
            Assert.That(compass[0].IsPendingExtract, Is.True);

            // Commit Death: VisitPoi & ExtractFromSector lost ("BEI TOD VERFALLEN"); kills & chest preserved!
            List<RaidContractProgressSummaryEntry> deathSummary = trackerDeath.CommitRaidEnd(false, "sector_01_lindenstrasse", 2, false);
            Assert.That(profile.FindActiveContract("contract_medic_01").FindObjective("obj_visit_apotheke").CurrentCount, Is.EqualTo(0));
            Assert.That(profile.FindActiveContract("contract_medic_01").FindObjective("obj_visit_apotheke").PendingExtractCount, Is.EqualTo(0));
            Assert.That(profile.FindActiveContract("contract_qm_01").FindObjective("obj_kill_zombies_s01").CurrentCount, Is.EqualTo(3));
            Assert.That(profile.FindActiveContract("contract_qm_01").FindObjective("obj_extract_s01_qm").CurrentCount, Is.EqualTo(0));
            Assert.That(profile.FindActiveContract("contract_tech_04").FindObjective("obj_open_chest_any").CurrentCount, Is.EqualTo(1));

            bool sawLostOnDeath = false;
            for (int i = 0; i < deathSummary.Count; i++)
            {
                if (deathSummary[i].LostOnDeath && deathSummary[i].StatusLabelDe == "BEI TOD VERFALLEN")
                {
                    sawLostOnDeath = true;
                }
            }
            Assert.That(sawLostOnDeath, Is.True);

            // Raid 2 (Survived): Visit apotheke again + remaining 5 kills + exfil -> all committed!
            var trackerSurvive = RaidContractTracker.CreateForRaid(profile, catalog);
            trackerSurvive.RecordPoiVisited("poi_linden_apotheke", "sector_01_lindenstrasse", 2, false);
            for (int i = 0; i < 5; i++)
            {
                trackerSurvive.RecordZombieKill(EnemyArchetype.Runner, "sector_01_lindenstrasse", 2, false);
            }
            List<RaidContractProgressSummaryEntry> surviveSummary = trackerSurvive.CommitRaidEnd(true, "sector_01_lindenstrasse", 2, false);
            Assert.That(profile.FindActiveContract("contract_medic_01").FindObjective("obj_visit_apotheke").CurrentCount, Is.EqualTo(1));
            Assert.That(profile.FindActiveContract("contract_qm_01").FindObjective("obj_kill_zombies_s01").CurrentCount, Is.EqualTo(8));
            Assert.That(profile.FindActiveContract("contract_qm_01").FindObjective("obj_extract_s01_qm").CurrentCount, Is.EqualTo(1));
            Assert.That(surviveSummary.Count, Is.GreaterThanOrEqualTo(3));

            // HubRaidSession carries summaries into LastSummary
            var session = new HubRaidSession(items);
            Assert.That(session.TryStartRaid(new LoadoutSelection(false, false, 0, false)), Is.True);
            Assert.That(session.CompleteExtraction(false, 120.0, 5, zombieKills: 5, contractSummaries: surviveSummary), Is.True);
            Assert.That(session.LastSummary.ContractProgressSummaries.Count, Is.EqualTo(surviveSummary.Count));
        }

        [Test]
        public void AtomicClaim_ConsumesDeliverItems_BlocksOnStashOverflow_AndUnlocksMilestoneOffer()
        {
            ContractCatalogConfig catalog = LoadContractsFromJson();
            TraderCatalogConfig traders = LoadTradersFromJson();
            ItemsAndLoadoutsConfig items = LoadItemsFromJson();
            var profile = new PlayerProfileState(items);

            // Prepare medic_02 (DeliverItems: 2x loot_med_supplies, 2x med_bandage -> reward: 1x loot_med_kit 2x1)
            profile.MarkStoryContractCompleted("contract_medic_01");
            Assert.That(ContractService.TryAcceptContract(profile, "contract_medic_02", catalog).Succeeded, Is.True);

            // Missing delivery items blocks claim
            ContractActionResult missing = ContractService.TryClaimContract(profile, "contract_medic_02", catalog, traders, items);
            Assert.That(missing.Succeeded, Is.False);
            Assert.That(missing.FailureReason, Is.EqualTo(ContractFailureReason.InsufficientDeliveryItems));

            // Test atomic StashGrid overflow rollback: 4x4 grid filled so removing 1x1 supplies at (0,0) and 1x1 bandage at (2,0) leaves NO 2x1 hole!
            var session = new HubRaidSession(items);
            var tightRecord = new ProfileSaveRecord
            {
                ProfileId = "tight_claim",
                DisplayName = "TightClaim",
                StashGridWidth = 4,
                StashGridHeight = 4,
                Stash = new List<ItemStack>
                {
                    new ItemStack("loot_med_supplies", 2),
                    new ItemStack("med_bandage", 2),
                    new ItemStack("loot_canned_food", 42)
                },
                StashGridPlacements = new List<GridPlacementSaveData>
                {
                    new GridPlacementSaveData("loot_med_supplies", 2, 0, 0, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 1, 0, false),
                    new GridPlacementSaveData("med_bandage", 2, 2, 0, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 3, 0, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 0, 1, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 1, 1, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 2, 1, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 3, 1, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 0, 2, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 1, 2, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 2, 2, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 3, 2, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 0, 3, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 1, 3, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 2, 3, false),
                    new GridPlacementSaveData("loot_canned_food", 3, 3, 3, false)
                }
            };
            session.LoadProfileState(tightRecord);
            session.Profile.MarkStoryContractCompleted("contract_medic_01");
            Assert.That(ContractService.TryAcceptContract(session.Profile, "contract_medic_02", catalog).Succeeded, Is.True);

            // Issue #198: Stash is unlimited even for legacy 4x4 saves, so claiming contract rewards succeeds!
            ContractActionResult unlimitedClaim = ContractService.TryClaimContract(session.Profile, "contract_medic_02", catalog, traders, items);
            Assert.That(unlimitedClaim.Succeeded, Is.True);
            Assert.That(session.Profile.Stash.GetCount("loot_med_kit"), Is.EqualTo(1));

            // Normal claim consumes deliveries, grants rewards + Rep + triggers Dual-Gate Rep Level 2 when volume already met
            profile.AddToStash("loot_med_supplies", 2);
            profile.SetTraderVolume("trader_medic", traders.FindById("trader_medic").RepLevel2VolumeCredits);
            int creditsBefore = profile.Credits;
            int xpBefore = profile.Xp;
            int medkitsBefore = profile.Stash.GetCount("loot_med_kit");

            ContractActionResult claimed = ContractService.TryClaimContract(profile, "contract_medic_02", catalog, traders, items);
            Assert.That(claimed.Succeeded, Is.True);
            Assert.That(claimed.RepLevelBefore, Is.EqualTo(1));
            Assert.That(claimed.RepLevelAfter, Is.EqualTo(2));
            Assert.That(claimed.RepLeveledUp, Is.True);
            Assert.That(profile.Credits, Is.EqualTo(creditsBefore + 220));
            Assert.That(profile.Xp, Is.EqualTo(xpBefore + 160));
            Assert.That(profile.Stash.GetCount("loot_med_supplies"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("med_bandage"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("loot_med_kit"), Is.EqualTo(medkitsBefore + 1));
            Assert.That(profile.GetTraderReputationPoints("trader_medic"), Is.EqualTo(35));
            Assert.That(profile.GetTraderCompletedContractsCount("trader_medic"), Is.EqualTo(1));
            Assert.That(profile.HasCompletedStoryContract("contract_medic_02"), Is.True);

            // Exclusive offer medic_serum_bundle blocked until Rep Level 5 AND contract_medic_06 completed!
            TraderDefinition medicDef = traders.FindById("trader_medic");
            profile.SetTraderVolume("trader_medic", medicDef.RepLevel5VolumeCredits + 100);
            for (int c = 0; c < 5; c++)
            {
                profile.AddTraderContractCompletion("trader_medic", 50);
            }
            profile.AddCredits(1000);
            Assert.That(medicDef.GetReputationLevel(profile), Is.EqualTo(5));

            TradeTransactionResult lockedBundle = TraderService.TryBuyOffer(profile, "trader_medic", "medic_serum_bundle", traders, items);
            Assert.That(lockedBundle.Succeeded, Is.False);
            Assert.That(lockedBundle.FailureReason, Is.EqualTo(TradeFailureReason.ContractPrerequisiteNotMet));

            // Finish contract_medic_06 -> unlocks medic_serum_bundle!
            profile.MarkStoryContractCompleted("contract_medic_03");
            profile.MarkStoryContractCompleted("contract_medic_04");
            profile.MarkStoryContractCompleted("contract_medic_05");
            profile.SetVehicleUnlocked(true);
            Assert.That(ContractService.TryAcceptContract(profile, "contract_medic_06", catalog).Succeeded, Is.True);
            var tracker = RaidContractTracker.CreateForRaid(profile, catalog);
            tracker.RecordPoiVisited("poi_serum_labor", "sector_06_chemiepark", 5, false);
            tracker.CommitRaidEnd(true, "sector_06_chemiepark", 5, false);

            ContractActionResult m6 = ContractService.TryClaimContract(profile, "contract_medic_06", catalog, traders, items);
            Assert.That(m6.Succeeded, Is.True);
            Assert.That(m6.UnlockedOfferId, Is.EqualTo("medic_serum_bundle"));
            Assert.That(m6.MessageDe, Does.Contain("freigeschaltet"));

            TradeTransactionResult boughtBundle = TraderService.TryBuyOffer(profile, "trader_medic", "medic_serum_bundle", traders, items);
            Assert.That(boughtBundle.Succeeded, Is.True);
            Assert.That(boughtBundle.Quantity, Is.EqualTo(2));
        }

        [Test]
        public void DualGateLight_RequiresVolumeAndContracts_ForNewProfiles()
        {
            TraderCatalogConfig traders = LoadTradersFromJson();
            TraderDefinition tech = traders.FindById("trader_tech");
            ItemsAndLoadoutsConfig items = LoadItemsFromJson();
            var profile = new PlayerProfileState(items);

            // Volume >= Lv5 threshold alone stays at Lv1!
            profile.SetTraderVolume("trader_tech", tech.RepLevel5VolumeCredits + 1000);
            Assert.That(tech.GetReputationLevel(profile), Is.EqualTo(1));

            // 1 contract -> Lv2
            profile.AddTraderContractCompletion("trader_tech", 25);
            Assert.That(tech.GetReputationLevel(profile), Is.EqualTo(2));

            // 2nd contract -> Lv3
            profile.AddTraderContractCompletion("trader_tech", 25);
            Assert.That(tech.GetReputationLevel(profile), Is.EqualTo(3));

            // 3rd contract -> still Lv3
            profile.AddTraderContractCompletion("trader_tech", 25);
            Assert.That(tech.GetReputationLevel(profile), Is.EqualTo(3));

            // 4th contract -> Lv4
            profile.AddTraderContractCompletion("trader_tech", 25);
            Assert.That(tech.GetReputationLevel(profile), Is.EqualTo(4));

            // 5th contract -> still Lv4
            profile.AddTraderContractCompletion("trader_tech", 25);
            Assert.That(tech.GetReputationLevel(profile), Is.EqualTo(4));

            // 6th contract -> Lv5! (exact match to 6 story contracts!)
            profile.AddTraderContractCompletion("trader_tech", 25);
            Assert.That(tech.GetReputationLevel(profile), Is.EqualTo(5));
        }

        [Test]
        public void SaveMigration_V6ToV7_PreservesLegacyRepTier_AndRoundTripsContractState()
        {
            TraderCatalogConfig traders = LoadTradersFromJson();
            ContractCatalogConfig contracts = LoadContractsFromJson();
            ItemsAndLoadoutsConfig items = LoadItemsFromJson();

            const string v6Json = @"{
  ""schemaVersion"": 6,
  ""profileId"": ""legacy_v6_vet"",
  ""displayName"": ""V6VET"",
  ""createdUtc"": ""2026-12-01T10:00:00Z"",
  ""lastPlayedUtc"": ""2026-12-22T18:00:00Z"",
  ""credits"": 1500,
  ""xp"": 1200,
  ""raidsCompleted"": 6,
  ""raidsExtracted"": 5,
  ""raidsDied"": 1,
  ""traderReputation"": [
    {""traderId"": ""trader_medic"", ""tradeVolumeCredits"": 1000},
    {""traderId"": ""trader_tech"", ""tradeVolumeCredits"": 420}
  ],
  ""vehicleUnlocked"": false,
  ""skillTreeVersion"": 2,
  ""pendingSkillTreeMigrationNotice"": false,
  ""skillRanks"": []
}";
            Assert.That(ProfileSaveSerializer.TryDeserializeProfile(v6Json, out ProfileSaveRecord migrated, out string err), Is.True, err);
            Assert.That(migrated.ContractRotationSeed, Is.Not.EqualTo(0u));

            var catalog = new ProfileCatalogState();
            catalog.UpsertProfile(migrated);
            HubRaidSession session = catalog.ApplyProfileToSession(migrated, items);

            // Legacy v6 player keeps Rep Lv3 (medic 1000 >= 950) & Rep Lv2 (tech 420 >= 400) via LegacyReputationFloor!
            Assert.That(session.Profile.GetTraderProgress("trader_medic").LegacyReputationFloor, Is.EqualTo(3));
            Assert.That(session.Profile.GetTraderProgress("trader_tech").LegacyReputationFloor, Is.EqualTo(2));
            Assert.That(traders.FindById("trader_medic").GetReputationLevel(session.Profile), Is.EqualTo(3));
            Assert.That(traders.FindById("trader_tech").GetReputationLevel(session.Profile), Is.EqualTo(2));

            // Accept a story contract + a repeatable contract, rotate, record progress, serialize to v7, reload
            ContractService.EnsureRepeatableOffersInitialized(session.Profile, contracts);
            string repId = session.Profile.OfferedRepeatableContracts[0].contractId;
            Assert.That(ContractService.TryAcceptContract(session.Profile, "contract_medic_01", contracts).Succeeded, Is.True);
            Assert.That(ContractService.TryAcceptContract(session.Profile, repId, contracts).Succeeded, Is.True);
            session.Profile.MarkStoryContractCompleted("contract_qm_01");
            session.Profile.AddTraderContractCompletion("trader_medic", 25);
            ContractService.RotateRepeatableOffersAfterRaid(session.Profile, contracts);

            Assert.That(catalog.UpdateProfileFromSession(
                migrated.ProfileId,
                session,
                migrated.LastLoadout,
                migrated.SelectedSectorId,
                migrated.PreferredTimeOfDay,
                new DateTime(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc)), Is.True);

            string v7JsonA = ProfileSaveSerializer.SerializeProfile(catalog.FindById("legacy_v6_vet"));
            string v7JsonB = ProfileSaveSerializer.SerializeProfile(catalog.FindById("legacy_v6_vet"));
            Assert.That(v7JsonA, Is.EqualTo(v7JsonB));
            Assert.That(v7JsonA, Does.Contain("\"schemaVersion\": 8"));

            Assert.That(ProfileSaveSerializer.TryDeserializeProfile(v7JsonA, out ProfileSaveRecord reloaded, out string err2), Is.True, err2);
            Assert.That(reloaded.SchemaVersion, Is.EqualTo(8));
            Assert.That(reloaded.ActiveContracts.Count, Is.EqualTo(2));
            Assert.That(reloaded.CompletedStoryContractIds, Does.Contain("contract_qm_01"));
            Assert.That(reloaded.OfferedRepeatableContracts.Count, Is.EqualTo(6));
            Assert.That(reloaded.ContractRotationCounter, Is.EqualTo(1));

            var hydrated = new PlayerProfileState(items);
            hydrated.RestoreFromSave(reloaded);
            Assert.That(hydrated.GetTraderReputationPoints("trader_medic"), Is.EqualTo(25));
            Assert.That(hydrated.GetTraderCompletedContractsCount("trader_medic"), Is.EqualTo(1));
            Assert.That(traders.FindById("trader_medic").GetReputationLevel(hydrated), Is.EqualTo(3));
            Assert.That(ContractService.ResolveContract(hydrated, repId, contracts), Is.Not.Null,
                "Active repeatable contract snapshot must survive v7 JSON save/reload even after rotation.");
        }

        [Test]
        public void RepeatableDeliverItems_CannotBeReclaimedInSameRotation_PersistsAcrossSave_AndResetsAfterRotation()
        {
            ContractCatalogConfig catalog = LoadContractsFromJson();
            TraderCatalogConfig traders = LoadTradersFromJson();
            SectorCatalogConfig sectors = LoadSectorsFromJson();
            ItemsAndLoadoutsConfig items = LoadItemsFromJson();
            var profile = new PlayerProfileState(items);

            // Deterministically roll until a pure DeliverItems repeatable (medic chem or tech scrap) is offered
            ContractDefinitionData deliveryOffer = null;
            profile.SetContractRotationState(0x42424242u, 0);
            for (int attempt = 0; attempt < 20 && deliveryOffer == null; attempt++)
            {
                ContractService.RotateRepeatableOffersAfterRaid(profile, catalog, sectors);
                for (int i = 0; i < profile.OfferedRepeatableContracts.Count; i++)
                {
                    ContractDefinitionData cand = profile.OfferedRepeatableContracts[i];
                    if (cand.objectives.Count == 1 &&
                        string.Equals(cand.objectives[0].type, "DeliverItems", StringComparison.OrdinalIgnoreCase))
                    {
                        deliveryOffer = cand;
                        break;
                    }
                }
            }

            Assert.That(deliveryOffer, Is.Not.Null, "Expected a repeatable DeliverItems contract in rotation.");
            string itemId = deliveryOffer.objectives[0].targetId;
            int qty = deliveryOffer.objectives[0].requiredCount;
            profile.AddToStash(itemId, qty * 3);

            // Accept and claim once -> succeeds
            Assert.That(ContractService.TryAcceptContract(profile, deliveryOffer.contractId, catalog).Succeeded, Is.True);
            int creditsBeforeFirst = profile.Credits;
            ContractActionResult firstClaim = ContractService.TryClaimContract(profile, deliveryOffer.contractId, catalog, traders, items);
            Assert.That(firstClaim.Succeeded, Is.True);
            int creditsAfterFirst = profile.Credits;
            Assert.That(creditsAfterFirst, Is.EqualTo(creditsBeforeFirst + firstClaim.CreditsAwarded));
            Assert.That(profile.HasClaimedRepeatableContract(deliveryOffer.contractId), Is.True);
            Assert.That(firstClaim.ReputationPointsAwarded, Is.EqualTo(0), "Issue #138: Repeatable contracts must not award reputation points.");
            Assert.That(profile.GetTraderReputationPoints(deliveryOffer.traderId), Is.EqualTo(0));
            Assert.That(profile.GetTraderCompletedContractsCount(deliveryOffer.traderId), Is.EqualTo(0), "Issue #138: Repeatable contracts must not advance Dual-Gate completed contract count.");
            Assert.That(firstClaim.MessageDe, Does.Contain("kein Händler-Ruf"));
            Assert.That(firstClaim.MessageDe, Does.Not.Contain(" Ruf)."));
            Assert.That(firstClaim.MessageDe, Does.Not.Contain("RUF-AUFSTIEG"));

            // Immediately re-evaluating or re-accepting in the same rotation MUST fail as Completed / AlreadyCompleted
            ContractEvaluation evalAfterClaim = ContractService.EvaluateContract(profile, deliveryOffer.contractId, catalog, traders, items);
            Assert.That(evalAfterClaim.Status, Is.EqualTo(ContractAvailabilityStatus.Completed));
            Assert.That(evalAfterClaim.CanAccept, Is.False);
            Assert.That(evalAfterClaim.FailureReason, Is.EqualTo(ContractFailureReason.AlreadyCompleted));

            ContractActionResult reAccept = ContractService.TryAcceptContract(profile, deliveryOffer.contractId, catalog);
            Assert.That(reAccept.Succeeded, Is.False);
            Assert.That(reAccept.FailureReason, Is.EqualTo(ContractFailureReason.AlreadyCompleted));
            Assert.That(profile.Credits, Is.EqualTo(creditsAfterFirst));
            Assert.That(profile.GetTraderReputationPoints(deliveryOffer.traderId), Is.EqualTo(0));
            Assert.That(profile.GetTraderCompletedContractsCount(deliveryOffer.traderId), Is.EqualTo(0));

            // Save/reload preserves ClaimedRepeatableContractIds
            var saveCatalog = new ProfileCatalogState();
            ProfileSaveRecord seed = saveCatalog.CreateProfile("RepGuard", items, new DateTime(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc));
            var session = new HubRaidSession(items);
            session.Profile.SetContractRotationState(profile.ContractRotationSeed, profile.ContractRotationCounter);
            session.Profile.SetOfferedRepeatableContracts(profile.ExportOfferedRepeatableContracts());
            session.Profile.MarkRepeatableContractClaimed(deliveryOffer.contractId);
            Assert.That(saveCatalog.UpdateProfileFromSession(
                seed.ProfileId,
                session,
                seed.LastLoadout,
                seed.SelectedSectorId,
                seed.PreferredTimeOfDay,
                new DateTime(2026, 12, 23, 12, 5, 0, DateTimeKind.Utc)), Is.True);

            string json = ProfileSaveSerializer.SerializeProfile(saveCatalog.FindById(seed.ProfileId));
            Assert.That(json, Does.Contain("\"claimedRepeatableContractIds\""));
            Assert.That(ProfileSaveSerializer.TryDeserializeProfile(json, out ProfileSaveRecord reloaded, out string err), Is.True, err);
            Assert.That(reloaded.ClaimedRepeatableContractIds, Does.Contain(deliveryOffer.contractId));

            var hydrated = new PlayerProfileState(items);
            hydrated.RestoreFromSave(reloaded);
            Assert.That(hydrated.HasClaimedRepeatableContract(deliveryOffer.contractId), Is.True);
            Assert.That(ContractService.TryAcceptContract(hydrated, deliveryOffer.contractId, catalog).Succeeded, Is.False);

            // After rotating for the next raid: claimed list clears and fresh offers are available
            ContractService.RotateRepeatableOffersAfterRaid(hydrated, catalog, sectors);
            Assert.That(hydrated.ClaimedRepeatableContractIds.Count, Is.EqualTo(0));
            Assert.That(hydrated.OfferedRepeatableContracts.Count, Is.EqualTo(6));
            ContractEvaluation freshEval = ContractService.EvaluateContract(hydrated, hydrated.OfferedRepeatableContracts[0].contractId, catalog, traders, items);
            Assert.That(freshEval.Status, Is.EqualTo(ContractAvailabilityStatus.Available));
            Assert.That(freshEval.CanAccept, Is.True);
        }

        [Test]
        public void RepeatableContracts_NeverGrantTraderReputation_EvenWithNonZeroConfig_WhileStoryContractsStillDo()
        {
            string rawContractsJson = File.ReadAllText(GetDataPath("contracts.json"));
            using (JsonDocument doc = JsonDocument.Parse(rawContractsJson))
            {
                JsonElement templates = doc.RootElement.GetProperty("repeatableTemplates");
                Assert.That(templates.GetArrayLength(), Is.GreaterThan(0));
                foreach (JsonElement tpl in templates.EnumerateArray())
                {
                    string id = tpl.GetProperty("templateId").GetString();
                    int rep = tpl.GetProperty("rewardReputationPoints").GetInt32();
                    Assert.That(rep, Is.EqualTo(0), $"Issue #138: contracts.json repeatable '{id}' must have rewardReputationPoints == 0.");
                }
            }

            ContractCatalogConfig catalog = LoadContractsFromJson();
            TraderCatalogConfig traders = LoadTradersFromJson();
            SectorCatalogConfig sectors = LoadSectorsFromJson();
            ItemsAndLoadoutsConfig items = LoadItemsFromJson();
            TraderDefinition medic = traders.FindById("trader_medic");

            // 1) JSON parser & constructors defensively strip non-zero reputation from repeatable definitions/templates
            const string spoofedJson = @"{
  ""storyContracts"": [
    {
      ""contractId"": ""story_ok"",
      ""traderId"": ""trader_medic"",
      ""titleDe"": ""Story"",
      ""isRepeatable"": false,
      ""chainOrder"": 1,
      ""rewardCredits"": 100,
      ""rewardXp"": 50,
      ""rewardReputationPoints"": 25,
      ""objectives"": [
        { ""objectiveId"": ""o1"", ""type"": ""DeliverItems"", ""targetId"": ""med_bandage"", ""requiredCount"": 1 }
      ]
    },
    {
      ""contractId"": ""rep_spoof_story_list"",
      ""traderId"": ""trader_medic"",
      ""titleDe"": ""Spoof"",
      ""isRepeatable"": true,
      ""rewardCredits"": 100,
      ""rewardXp"": 50,
      ""rewardReputationPoints"": 99,
      ""objectives"": [
        { ""objectiveId"": ""o2"", ""type"": ""DeliverItems"", ""targetId"": ""med_bandage"", ""requiredCount"": 1 }
      ]
    }
  ],
  ""repeatableTemplates"": [
    {
      ""templateId"": ""tpl_spoof"",
      ""traderId"": ""trader_medic"",
      ""titleDe"": ""Spoof Tpl"",
      ""baseRewardCredits"": 150,
      ""baseRewardXp"": 100,
      ""rewardReputationPoints"": 75,
      ""objectives"": [
        { ""objectiveId"": ""o3"", ""type"": ""DeliverItems"", ""targetId"": ""med_bandage"", ""requiredCount"": 1 }
      ]
    }
  ]
}";
            Assert.That(ContractCatalogConfig.TryFromJson(spoofedJson, out ContractCatalogConfig parsedSpoof, out string parseErr), Is.True, parseErr);
            Assert.That(parsedSpoof.FindStoryById("story_ok").RewardReputationPoints, Is.EqualTo(25));
            Assert.That(parsedSpoof.FindStoryById("rep_spoof_story_list").RewardReputationPoints, Is.EqualTo(0));
            Assert.That(parsedSpoof.RepeatableTemplates[0].RewardReputationPoints, Is.EqualTo(0));
            Assert.That(parsedSpoof.RepeatableTemplates[0].Instantiate("inst_spoof_day", asNightVariant: false).RewardReputationPoints, Is.EqualTo(0));
            Assert.That(parsedSpoof.RepeatableTemplates[0].Instantiate("inst_spoof_night", asNightVariant: true).RewardReputationPoints, Is.EqualTo(0));

            // 2) Even if a legacy/dynamic repeatable offer AND its active snapshot have non-zero rep configured,
            // claiming it awards CR/XP/items but adds 0 RP, 0 completed contracts, and never levels up trader rep!
            var profile = new PlayerProfileState(items);
            profile.SetTraderVolume("trader_medic", medic.RepLevel3VolumeCredits + 500);
            profile.AddToStash("loot_med_supplies", 4);

            var legacyRepOffer = new ContractDefinitionData
            {
                contractId = "rep_legacy_nonzero_01",
                traderId = "trader_medic",
                titleDe = "Legacy Wiederholbar",
                isRepeatable = true,
                rewardCredits = 180,
                rewardXp = 120,
                rewardReputationPoints = 80,
                rewardItems = new List<ContractRewardItemData>
                {
                    new ContractRewardItemData { itemId = "med_bandage", quantity = 2 }
                },
                objectives = new List<ContractObjectiveData>
                {
                    new ContractObjectiveData
                    {
                        objectiveId = "rep_leg_obj",
                        type = "DeliverItems",
                        targetId = "loot_med_supplies",
                        requiredCount = 2
                    }
                }
            };
            Assert.That(ContractDefinition.CloneData(legacyRepOffer).rewardReputationPoints, Is.EqualTo(0));
            Assert.That(ContractDefinition.FromData(legacyRepOffer).RewardReputationPoints, Is.EqualTo(0));

            profile.SetOfferedRepeatableContracts(new List<ContractDefinitionData> { legacyRepOffer });
            Assert.That(ContractService.TryAcceptContract(profile, legacyRepOffer.contractId, catalog).Succeeded, Is.True);

            // Simulate an in-memory/deserialized snapshot tampered with non-zero rep after accept
            ActiveContractState activeLegacy = profile.FindActiveContract(legacyRepOffer.contractId);
            activeLegacy.SnapshotDefinitionData.rewardReputationPoints = 120;

            int creditsBefore = profile.Credits;
            int xpBefore = profile.Xp;
            int bandagesBefore = profile.Stash.GetCount("med_bandage");
            ContractActionResult repClaim = ContractService.TryClaimContract(profile, legacyRepOffer.contractId, catalog, traders, items);

            Assert.That(repClaim.Succeeded, Is.True);
            Assert.That(repClaim.CreditsAwarded, Is.EqualTo(180));
            Assert.That(repClaim.XpAwarded, Is.EqualTo(120));
            Assert.That(repClaim.ReputationPointsAwarded, Is.EqualTo(0));
            Assert.That(repClaim.RepLevelBefore, Is.EqualTo(1));
            Assert.That(repClaim.RepLevelAfter, Is.EqualTo(1));
            Assert.That(repClaim.RepLeveledUp, Is.False);
            Assert.That(repClaim.MessageDe, Does.Contain("kein Händler-Ruf"));
            Assert.That(repClaim.MessageDe, Does.Not.Contain("+120 Ruf"));
            Assert.That(repClaim.MessageDe, Does.Not.Contain("+80 Ruf"));
            Assert.That(repClaim.MessageDe, Does.Not.Contain("+0 Ruf"));

            Assert.That(profile.Credits, Is.EqualTo(creditsBefore + 180));
            Assert.That(profile.Xp, Is.EqualTo(xpBefore + 120));
            Assert.That(profile.Stash.GetCount("med_bandage"), Is.EqualTo(bandagesBefore + 2));
            Assert.That(profile.Stash.GetCount("loot_med_supplies"), Is.EqualTo(2));
            Assert.That(profile.GetTraderReputationPoints("trader_medic"), Is.EqualTo(0));
            Assert.That(profile.GetTraderCompletedContractsCount("trader_medic"), Is.EqualTo(0));
            Assert.That(medic.GetReputationLevel(profile), Is.EqualTo(1), "Volume alone + repeatable turn-in must NOT unlock Rep Level 2.");

            // 3) Defensive check: all rotated repeatable offers (day and night) report 0 reputation reward
            profile.SetContractRotationState(0x55AA1122u, 0);
            for (int r = 0; r < 10; r++)
            {
                ContractService.RotateRepeatableOffersAfterRaid(profile, catalog, sectors);
                for (int i = 0; i < profile.OfferedRepeatableContracts.Count; i++)
                {
                    ContractDefinitionData offered = profile.OfferedRepeatableContracts[i];
                    Assert.That(offered.rewardReputationPoints, Is.EqualTo(0), offered.contractId);
                    Assert.That(ContractService.ResolveContract(profile, offered.contractId, catalog).RewardReputationPoints, Is.EqualTo(0), offered.contractId);
                }
            }

            // 3b) Defensive mismatch check: even if ActiveContractState.IsRepeatable == true while definition resolves non-repeatable,
            // TryClaimContract must still treat it as repeatable and grant 0 reputation.
            var mismatchProfile = new PlayerProfileState(items);
            mismatchProfile.SetTraderVolume("trader_medic", medic.RepLevel2VolumeCredits);
            mismatchProfile.AddActiveContract(new ActiveContractState
            {
                ContractId = "contract_medic_01",
                TraderId = "trader_medic",
                IsRepeatable = true,
                Objectives = new List<ActiveContractObjectiveState>
                {
                    new ActiveContractObjectiveState("obj_visit_apotheke", currentCount: 1, pendingExtractCount: 0)
                }
            });
            ContractActionResult mismatchClaim = ContractService.TryClaimContract(mismatchProfile, "contract_medic_01", catalog, traders, items);
            Assert.That(mismatchClaim.Succeeded, Is.True);
            Assert.That(mismatchClaim.ReputationPointsAwarded, Is.EqualTo(0));
            Assert.That(mismatchProfile.GetTraderReputationPoints("trader_medic"), Is.EqualTo(0));
            Assert.That(mismatchProfile.GetTraderCompletedContractsCount("trader_medic"), Is.EqualTo(0));
            Assert.That(mismatchProfile.HasCompletedStoryContract("contract_medic_01"), Is.False);
            Assert.That(medic.GetReputationLevel(mismatchProfile), Is.EqualTo(1));

            // 4) Main/story contracts still grant trader reputation points, advance CompletedContractsCount, and level up rep!
            Assert.That(ContractService.TryAcceptContract(profile, "contract_medic_01", catalog).Succeeded, Is.True);
            var tracker = RaidContractTracker.CreateForRaid(profile, catalog);
            Assert.That(tracker.RecordPoiVisited("poi_linden_apotheke", "sector_01_lindenstrasse", 2, false), Is.EqualTo(1));
            tracker.CommitRaidEnd(true, "sector_01_lindenstrasse", 2, false);

            ContractActionResult storyClaim = ContractService.TryClaimContract(profile, "contract_medic_01", catalog, traders, items);
            Assert.That(storyClaim.Succeeded, Is.True);
            Assert.That(storyClaim.ReputationPointsAwarded, Is.EqualTo(25));
            Assert.That(storyClaim.RepLevelBefore, Is.EqualTo(1));
            Assert.That(storyClaim.RepLevelAfter, Is.EqualTo(2));
            Assert.That(storyClaim.RepLeveledUp, Is.True);
            Assert.That(storyClaim.MessageDe, Does.Contain("+25 Ruf"));
            Assert.That(profile.GetTraderReputationPoints("trader_medic"), Is.EqualTo(25));
            Assert.That(profile.GetTraderCompletedContractsCount("trader_medic"), Is.EqualTo(1));
            Assert.That(medic.GetReputationLevel(profile), Is.EqualTo(2));
        }

        [Test]
        public void GameSettingsSerializer_ShowContractTracker_DefaultsTrue_AndRoundTrips()
        {
            GameSettingsState defaults = GameSettingsState.CreateDefault();
            Assert.That(defaults.Gameplay.ShowContractTracker, Is.True);

            const string legacyJson = "{\"schemaVersion\":2,\"displayMode\":\"Fullscreen\",\"windowWidth\":1280,\"windowHeight\":720,\"gameplay\":{\"showFpsCounter\":false}}";
            Assert.That(GameSettingsSerializer.TryDeserialize(legacyJson, out GameSettingsState legacy, out string err), Is.True, err);
            Assert.That(legacy.Gameplay.ShowContractTracker, Is.True);

            GameSettingsState custom = GameSettingsState.CreateDefault();
            custom.Gameplay.ShowContractTracker = false;
            Assert.That(custom.SettingsEqual(defaults), Is.False);

            string json = GameSettingsSerializer.Serialize(custom);
            Assert.That(json, Does.Contain("\"showContractTracker\": false"));
            Assert.That(GameSettingsSerializer.TryDeserialize(json, out GameSettingsState reloaded, out string err2), Is.True, err2);
            Assert.That(reloaded.Gameplay.ShowContractTracker, Is.False);
            Assert.That(reloaded.SettingsEqual(custom), Is.True);
        }
    }
}
