using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class LootSystemOverhaulTests
    {
        private static readonly string[] AllSectors =
        {
            "sector_01_lindenstrasse",
            "sector_02_altstadt",
            "sector_03_klaerwerk",
            "sector_04_klinik",
            "sector_05_bahnhof",
            "sector_06_chemiepark"
        };

        private static readonly HashSet<string> FootLockedHighTier = new HashSet<string>(StringComparer.Ordinal)
        {
            "gun_sniper_308",
            "gun_dmr_sks",
            "mod_scope_6x",
            "ammo_308"
        };

        private static readonly HashSet<string> FirearmIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "gun_pistol_9mm",
            "gun_smg_9mm",
            "gun_shotgun_12g",
            "gun_carbine_556",
            "gun_dmr_sks",
            "gun_sniper_308"
        };

        private static readonly HashSet<string> RifleAmmoIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "ammo_556",
            "ammo_762",
            "ammo_308"
        };

        private static readonly HashSet<string> AllAmmoIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "ammo_9mm",
            "ammo_12g",
            "ammo_556",
            "ammo_762",
            "ammo_308"
        };

        private static readonly JsonSerializerOptions ItemsJsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = false
        };

        private static string GetRepoRoot() =>
            Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", ".."));

        private static ItemsAndLoadoutsConfig LoadItemsConfig()
        {
            string path = Path.Combine(GetRepoRoot(), "Assets", "_Project", "Data", "items_and_loadouts.json");
            Assert.That(File.Exists(path), Is.True, $"Missing items_and_loadouts.json at {path}");
            var data = JsonSerializer.Deserialize<ItemsAndLoadoutsConfigData>(File.ReadAllText(path), ItemsJsonOptions);
            Assert.That(data, Is.Not.Null);
            return ItemsAndLoadoutsConfig.FromData(data);
        }

        private static LootSystemConfig LoadLootSystemConfig()
        {
            string path = Path.Combine(GetRepoRoot(), "Assets", "_Project", "Data", "loot_system.json");
            Assert.That(File.Exists(path), Is.True, $"Missing loot_system.json at {path}");
            bool ok = LootSystemConfig.TryFromJson(File.ReadAllText(path), out LootSystemConfig cfg, out string err);
            Assert.That(ok, Is.True, err);
            return cfg;
        }

        private static List<LootCandidateSlotSpec> BuildRepresentativeCandidateSlots()
        {
            var slots = new List<LootCandidateSlotSpec>();
            int id = 1;

            // 6 Residential houses x 5 rooms = 30 residential slots (incl. 1 home-office safe candidate per house)
            for (int h = 0; h < 6; h++)
            {
                string bid = $"Walkable_EFH_{h:00}";
                float bx = 50f + h * 40f;
                slots.Add(new LootCandidateSlotSpec(id++, bid, LootBuildingClass.Residential, LootRoomType.KitchenPantry, new SimVector3(bx, 0f, 50f), 0f));
                slots.Add(new LootCandidateSlotSpec(id++, bid, LootBuildingClass.Residential, LootRoomType.LivingBedroomHall, new SimVector3(bx + 4f, 0f, 50f), 90f));
                slots.Add(new LootCandidateSlotSpec(id++, bid, LootBuildingClass.Residential, LootRoomType.Bathroom, new SimVector3(bx + 8f, 0f, 50f), 180f));
                slots.Add(new LootCandidateSlotSpec(id++, bid, LootBuildingClass.Residential, LootRoomType.StudyOffice, new SimVector3(bx + 12f, 0f, 50f), 270f, allowPrivateSafe: true));
                slots.Add(new LootCandidateSlotSpec(id++, bid, LootBuildingClass.Residential, LootRoomType.GarageBasementShed, new SimVector3(bx + 16f, 0f, 50f), 0f));
            }

            // Medical POI: treatment, pharmacy/lab, office, storage, breakroom (incl. explicit Cooler/Cabinet/Cart/Case)
            slots.Add(new LootCandidateSlotSpec(id++, "building_linden_apotheke", LootBuildingClass.MedicalPoi, LootRoomType.PharmacyLab, new SimVector3(100f, 0f, 150f), 0f, 1.5f, 1.0f, LootCandidateSlotSpec.BitFor(LootContainerVisualKind.MedCooler)));
            slots.Add(new LootCandidateSlotSpec(id++, "building_linden_apotheke", LootBuildingClass.MedicalPoi, LootRoomType.PharmacyLab, new SimVector3(104f, 0f, 150f), 0f, 1.5f, 1.0f, LootCandidateSlotSpec.BitFor(LootContainerVisualKind.MedCabinet)));
            slots.Add(new LootCandidateSlotSpec(id++, "building_linden_apotheke", LootBuildingClass.MedicalPoi, LootRoomType.MedicalTreatment, new SimVector3(108f, 0f, 150f), 0f, 1.5f, 1.0f, LootCandidateSlotSpec.BitFor(LootContainerVisualKind.MedCart)));
            slots.Add(new LootCandidateSlotSpec(id++, "building_linden_apotheke", LootBuildingClass.MedicalPoi, LootRoomType.MedicalTreatment, new SimVector3(112f, 0f, 150f), 0f, 1.5f, 1.0f, LootCandidateSlotSpec.BitFor(LootContainerVisualKind.MedCase)));
            slots.Add(new LootCandidateSlotSpec(id++, "building_arztpraxis_nord", LootBuildingClass.MedicalPoi, LootRoomType.StudyOffice, new SimVector3(116f, 0f, 150f), 0f));
            slots.Add(new LootCandidateSlotSpec(id++, "building_arztpraxis_nord", LootBuildingClass.MedicalPoi, LootRoomType.StorageWarehouse, new SimVector3(120f, 0f, 150f), 0f));
            slots.Add(new LootCandidateSlotSpec(id++, "building_arztpraxis_nord", LootBuildingClass.MedicalPoi, LootRoomType.Breakroom, new SimVector3(124f, 0f, 150f), 0f));

            // Retail / Civil POI
            slots.Add(new LootCandidateSlotSpec(id++, "building_nahkauf_markt", LootBuildingClass.RetailCivilPoi, LootRoomType.RetailSales, new SimVector3(150f, 0f, 200f), 0f));
            slots.Add(new LootCandidateSlotSpec(id++, "building_nahkauf_markt", LootBuildingClass.RetailCivilPoi, LootRoomType.StorageWarehouse, new SimVector3(154f, 0f, 200f), 0f));
            slots.Add(new LootCandidateSlotSpec(id++, "building_altstadt_rathaus", LootBuildingClass.RetailCivilPoi, LootRoomType.StudyOffice, new SimVector3(158f, 0f, 200f), 0f, allowPrivateSafe: true));
            slots.Add(new LootCandidateSlotSpec(id++, "building_baeckerei_sw", LootBuildingClass.RetailCivilPoi, LootRoomType.KitchenPantry, new SimVector3(162f, 0f, 200f), 0f));
            slots.Add(new LootCandidateSlotSpec(id++, "building_grundschule", LootBuildingClass.RetailCivilPoi, LootRoomType.Breakroom, new SimVector3(166f, 0f, 200f), 0f));

            // Workshop / Industrial POI
            slots.Add(new LootCandidateSlotSpec(id++, "building_kfz_werkstatt", LootBuildingClass.WorkshopIndustrialPoi, LootRoomType.WorkshopIndustrial, new SimVector3(200f, 0f, 250f), 0f));
            slots.Add(new LootCandidateSlotSpec(id++, "building_trafo_nordost", LootBuildingClass.WorkshopIndustrialPoi, LootRoomType.TechControlRoom, new SimVector3(204f, 0f, 250f), 0f));
            slots.Add(new LootCandidateSlotSpec(id++, "building_gefahrstoff_lager", LootBuildingClass.WorkshopIndustrialPoi, LootRoomType.StorageWarehouse, new SimVector3(208f, 0f, 250f), 0f));
            slots.Add(new LootCandidateSlotSpec(id++, "building_leitstand", LootBuildingClass.WorkshopIndustrialPoi, LootRoomType.Breakroom, new SimVector3(212f, 0f, 250f), 0f));
            slots.Add(new LootCandidateSlotSpec(id++, "building_lokschuppen", LootBuildingClass.WorkshopIndustrialPoi, LootRoomType.StudyOffice, new SimVector3(216f, 0f, 250f), 0f));

            // Security / Military POI
            slots.Add(new LootCandidateSlotSpec(id++, "building_wachposten_so", LootBuildingClass.SecurityMilitaryPoi, LootRoomType.SecurityArmory, new SimVector3(250f, 0f, 300f), 0f, 1.5f, 1.0f, LootCandidateSlotSpec.BitFor(LootContainerVisualKind.WeaponLocker)));
            slots.Add(new LootCandidateSlotSpec(id++, "building_wachposten_so", LootBuildingClass.SecurityMilitaryPoi, LootRoomType.SecurityArmory, new SimVector3(254f, 0f, 300f), 0f, 1.5f, 1.0f, LootCandidateSlotSpec.BitFor(LootContainerVisualKind.AmmoCrate)));
            slots.Add(new LootCandidateSlotSpec(id++, "building_wachposten_so", LootBuildingClass.SecurityMilitaryPoi, LootRoomType.SecurityArmory, new SimVector3(258f, 0f, 300f), 0f, 1.5f, 1.0f, LootCandidateSlotSpec.BitFor(LootContainerVisualKind.Safe)));
            slots.Add(new LootCandidateSlotSpec(id++, "building_nordtor_wache", LootBuildingClass.SecurityMilitaryPoi, LootRoomType.GuardPost, new SimVector3(262f, 0f, 300f), 0f));
            slots.Add(new LootCandidateSlotSpec(id++, "building_checkpoint_kommando", LootBuildingClass.SecurityMilitaryPoi, LootRoomType.TechControlRoom, new SimVector3(266f, 0f, 300f), 0f));

            // Outdoor curated
            slots.Add(new LootCandidateSlotSpec(id++, "outdoor_cp_1", LootBuildingClass.OutdoorCheckpoint, LootRoomType.OutdoorCheckpoint, new SimVector3(300f, 0f, 350f), 0f, isOutdoorCurated: true, displayContextLabel: "Sperrposten"));
            slots.Add(new LootCandidateSlotSpec(id++, "outdoor_load_1", LootBuildingClass.OutdoorConstructionLoading, LootRoomType.OutdoorLoading, new SimVector3(310f, 0f, 350f), 0f, isOutdoorCurated: true, displayContextLabel: "Laderampe"));
            slots.Add(new LootCandidateSlotSpec(id++, "outdoor_shed_1", LootBuildingClass.OutdoorGardenShed, LootRoomType.OutdoorShed, new SimVector3(320f, 0f, 350f), 0f, isOutdoorCurated: true, displayContextLabel: "Gartenparzelle"));

            return slots;
        }

        private static List<WorldLooseItemAnchorSpec> BuildRepresentativeLooseAnchors()
        {
            var list = new List<WorldLooseItemAnchorSpec>();
            int id = 1;
            for (int i = 0; i < 6; i++)
            {
                list.Add(new WorldLooseItemAnchorSpec(id++, LooseItemZoneKind.HouseFloor, new SimVector3(50f + i * 25f, 0f, 60f), 0f, $"Walkable_EFH_{i:00}", 1, LootBuildingClass.Residential));
                list.Add(new WorldLooseItemAnchorSpec(id++, LooseItemZoneKind.HouseCounter, new SimVector3(52f + i * 25f, 0.9f, 62f), 0f, $"Walkable_EFH_{i:00}", 1, LootBuildingClass.Residential));
            }

            list.Add(new WorldLooseItemAnchorSpec(id++, LooseItemZoneKind.HouseFloor, new SimVector3(210f, 0f, 80f), 0f, "building_linden_apotheke", 2, LootBuildingClass.MedicalPoi));
            list.Add(new WorldLooseItemAnchorSpec(id++, LooseItemZoneKind.HouseCounter, new SimVector3(214f, 0.9f, 80f), 0f, "building_nahkauf_markt", 1, LootBuildingClass.RetailCivilPoi));
            list.Add(new WorldLooseItemAnchorSpec(id++, LooseItemZoneKind.HouseFloor, new SimVector3(220f, 0f, 80f), 0f, "building_kfz_werkstatt", 2, LootBuildingClass.WorkshopIndustrialPoi));
            list.Add(new WorldLooseItemAnchorSpec(id++, LooseItemZoneKind.HouseFloor, new SimVector3(230f, 0f, 80f), 0f, "building_wachposten_so", 3, LootBuildingClass.SecurityMilitaryPoi));
            list.Add(new WorldLooseItemAnchorSpec(id++, LooseItemZoneKind.HouseFloor, new SimVector3(240f, 0f, 80f), 0f, "outdoor_cp_1", 3, LootBuildingClass.OutdoorCheckpoint));
            list.Add(new WorldLooseItemAnchorSpec(id++, LooseItemZoneKind.HouseFloor, new SimVector3(250f, 0f, 80f), 0f, "outdoor_load_1", 2, LootBuildingClass.OutdoorConstructionLoading));
            list.Add(new WorldLooseItemAnchorSpec(id++, LooseItemZoneKind.HouseFloor, new SimVector3(260f, 0f, 80f), 0f, "outdoor_shed_1", 1, LootBuildingClass.OutdoorGardenShed));

            list.Add(new WorldLooseItemAnchorSpec(id++, LooseItemZoneKind.OutdoorRoadside, new SimVector3(100f, 0f, 300f), 0f, "", 1));
            list.Add(new WorldLooseItemAnchorSpec(id++, LooseItemZoneKind.OutdoorGarden, new SimVector3(140f, 0f, 300f), 0f, "", 1));
            list.Add(new WorldLooseItemAnchorSpec(id++, LooseItemZoneKind.OutdoorForest, new SimVector3(180f, 0f, 300f), 0f, "", 2));
            list.Add(new WorldLooseItemAnchorSpec(id++, LooseItemZoneKind.OutdoorIndustrial, new SimVector3(220f, 0f, 300f), 0f, "", 3));
            list.Add(new WorldLooseItemAnchorSpec(id++, LooseItemZoneKind.OutdoorPark, new SimVector3(260f, 0f, 300f), 0f, "", 1));
            return list;
        }

        private static string BuildContainerSignature(List<PlannedContainerSpawn> planned)
        {
            var parts = new List<string>(planned.Count);
            for (int i = 0; i < planned.Count; i++)
            {
                PlannedContainerSpawn p = planned[i];
                var itemParts = new List<string>(p.Items.Count);
                for (int j = 0; j < p.Items.Count; j++)
                {
                    LootContainerSlotItem it = p.Items[j];
                    itemParts.Add($"{it.SlotIndex}:{it.ItemId}x{it.Quantity}:{(it.PreferSecure ? 1 : 0)}");
                }

                parts.Add($"{p.SlotId}:{p.VisualKind}:{p.SizeClass}:{p.SearchDurationSeconds:F2}:{p.DisplayLabel}|{p.SubtitleLabel}|[{string.Join(",", itemParts)}]");
            }

            return string.Join(";", parts);
        }

        // -------------------------------------------------------------------
        // 1. JSON load, Default parity, 25 visuals, 60 POIs & 41 items
        // -------------------------------------------------------------------

        [Test]
        public void LootSystemJson_MatchesDefaultConfig_AndCoversAll25VisualsAnd41RegularItems()
        {
            LootSystemConfig jsonCfg = LoadLootSystemConfig();
            LootSystemConfig defCfg = LootSystemConfig.Default();
            ItemsAndLoadoutsConfig itemsCfg = LoadItemsConfig();

            Assert.That(jsonCfg.SchemaVersion, Is.EqualTo(defCfg.SchemaVersion));
            Assert.That(jsonCfg.ActiveSlotBaseRateDay, Is.EqualTo(defCfg.ActiveSlotBaseRateDay).Within(0.0001f));
            Assert.That(jsonCfg.ActiveSlotNightBonus, Is.EqualTo(defCfg.ActiveSlotNightBonus).Within(0.0001f));
            Assert.That(jsonCfg.BuildingDensityMinFactor, Is.EqualTo(defCfg.BuildingDensityMinFactor).Within(0.0001f));
            Assert.That(jsonCfg.BuildingDensityMaxFactor, Is.EqualTo(defCfg.BuildingDensityMaxFactor).Within(0.0001f));
            Assert.That(jsonCfg.BuildingDensityMinRate, Is.EqualTo(defCfg.BuildingDensityMinRate).Within(0.0001f));
            Assert.That(jsonCfg.BuildingDensityMaxRate, Is.EqualTo(defCfg.BuildingDensityMaxRate).Within(0.0001f));
            Assert.That(jsonCfg.EmptyContainerRateResidential, Is.EqualTo(defCfg.EmptyContainerRateResidential).Within(0.0001f));
            Assert.That(jsonCfg.EmptyContainerRatePoi, Is.EqualTo(defCfg.EmptyContainerRatePoi).Within(0.0001f));
            Assert.That(jsonCfg.NightRareWeightMultiplier, Is.EqualTo(defCfg.NightRareWeightMultiplier).Within(0.0001f));
            Assert.That(jsonCfg.PrivateSafeChanceInHomeOffice, Is.EqualTo(defCfg.PrivateSafeChanceInHomeOffice).Within(0.0001f));
            Assert.That(jsonCfg.PrivateSafePistolChance, Is.EqualTo(defCfg.PrivateSafePistolChance).Within(0.0001f));
            Assert.That(jsonCfg.SearchDurationSmallSec, Is.EqualTo(0.8f).Within(0.0001f));
            Assert.That(jsonCfg.SearchDurationMediumSec, Is.EqualTo(1.4f).Within(0.0001f));
            Assert.That(jsonCfg.SearchDurationLargeSecuredSec, Is.EqualTo(2.0f).Within(0.0001f));

            Assert.That(jsonCfg.SectorOrder, Is.EqualTo(defCfg.SectorOrder));
            Assert.That(jsonCfg.ExcludedItemIds, Is.EquivalentTo(defCfg.ExcludedItemIds));
            Assert.That(jsonCfg.ExcludedItemIds, Does.Contain("key_raider_outpost"));
            Assert.That(jsonCfg.HighTierLockedInFootSectors, Is.EquivalentTo(defCfg.HighTierLockedInFootSectors));
            Assert.That(jsonCfg.RareItemIds, Is.EquivalentTo(defCfg.RareItemIds));

            AssertFloatArrayEqual(jsonCfg.SpecialRolls.MedCoolerAntidoteChanceBySector, defCfg.SpecialRolls.MedCoolerAntidoteChanceBySector, "MedCoolerAntidote");
            AssertFloatArrayEqual(jsonCfg.SpecialRolls.MedCabinetAntidoteChanceBySector, defCfg.SpecialRolls.MedCabinetAntidoteChanceBySector, "MedCabinetAntidote");
            AssertFloatArrayEqual(jsonCfg.SpecialRolls.MedCartAntidoteChanceBySector, defCfg.SpecialRolls.MedCartAntidoteChanceBySector, "MedCartAntidote");
            AssertFloatArrayEqual(jsonCfg.SpecialRolls.WeaponLockerFirearmChanceBySector, defCfg.SpecialRolls.WeaponLockerFirearmChanceBySector, "WeaponLockerFirearm");
            AssertFloatArrayEqual(jsonCfg.SpecialRolls.WeaponLockerModChanceBySector, defCfg.SpecialRolls.WeaponLockerModChanceBySector, "WeaponLockerMod");
            AssertFloatArrayEqual(jsonCfg.SpecialRolls.SecuritySafeFirearmChanceBySector, defCfg.SpecialRolls.SecuritySafeFirearmChanceBySector, "SafeFirearm");
            AssertFloatArrayEqual(jsonCfg.SpecialRolls.SecuritySafeModChanceBySector, defCfg.SpecialRolls.SecuritySafeModChanceBySector, "SafeMod");
            AssertFloatArrayEqual(jsonCfg.SpecialRolls.AmmoCrateModChanceBySector, defCfg.SpecialRolls.AmmoCrateModChanceBySector, "AmmoCrateMod");

            // Exact 25 visual kinds 0..24
            LootContainerVisualKind[] allKinds = (LootContainerVisualKind[])Enum.GetValues(typeof(LootContainerVisualKind));
            Assert.That(allKinds.Length, Is.EqualTo(25));
            Assert.That((int)LootContainerVisualKind.CardboardBoxes, Is.EqualTo(0));
            Assert.That((int)LootContainerVisualKind.DuffelBag, Is.EqualTo(24));

            for (int i = 0; i < allKinds.Length; i++)
            {
                LootContainerVisualKind k = allKinds[i];
                Assert.That((int)k, Is.EqualTo(i));
                LootContainerTypeSpec js = jsonCfg.GetContainerSpec(k);
                LootContainerTypeSpec ds = defCfg.GetContainerSpec(k);
                Assert.That(js.SizeClass, Is.EqualTo(ds.SizeClass), $"Size mismatch for {k}");
                Assert.That(js.SizeClass, Is.EqualTo(LootSystemConfig.GetSizeClass(k)), $"Static size mismatch for {k}");
                Assert.That(js.FootprintWidth, Is.EqualTo(ds.FootprintWidth).Within(0.0001f), $"FootprintW mismatch for {k}");
                Assert.That(js.FootprintDepth, Is.EqualTo(ds.FootprintDepth).Within(0.0001f), $"FootprintD mismatch for {k}");
                Assert.That(LootSystemConfig.GetFootprintMeters(k).width, Is.EqualTo(js.FootprintWidth).Within(0.0001f));
                Assert.That(LootSystemConfig.GetFootprintMeters(k).depth, Is.EqualTo(js.FootprintDepth).Within(0.0001f));
                Assert.That(js.DisplayLabel, Is.EqualTo(ds.DisplayLabel), $"DisplayLabel mismatch for {k}");
                Assert.That(jsonCfg.GetSearchDurationForKind(k), Is.EqualTo(LootSystemConfig.GetSearchDurationSeconds(k)).Within(0.0001f));
            }

            // Forbidden masks match static guards and Default()
            foreach (LootBuildingClass bc in Enum.GetValues(typeof(LootBuildingClass)))
            {
                Assert.That(jsonCfg.ForbiddenMasksByBuildingClass[bc], Is.EqualTo(defCfg.ForbiddenMasksByBuildingClass[bc]), $"Forbidden mask mismatch for {bc}");
                foreach (LootContainerVisualKind k in allKinds)
                {
                    bool fromCfg = jsonCfg.IsForbiddenInConfig(k, bc);
                    bool fromStatic = LootSystemConfig.IsVisualKindForbiddenInBuildingClass(k, bc);
                    Assert.That(fromCfg, Is.EqualTo(fromStatic), $"Forbidden drift for {bc}/{k}");
                }
            }

            // Room visual rules match 1:1
            Assert.That(jsonCfg.RoomVisualRules.Count, Is.EqualTo(defCfg.RoomVisualRules.Count));
            for (int i = 0; i < defCfg.RoomVisualRules.Count; i++)
            {
                LootRoomVisualRule dr = defCfg.RoomVisualRules[i];
                LootRoomVisualRule jr = jsonCfg.FindRoomVisualRule(dr.BuildingClass, dr.RoomType);
                Assert.That(jr, Is.Not.Null, $"Missing room rule {dr.BuildingClass}/{dr.RoomType}");
                Assert.That(jr.Visuals.Count, Is.EqualTo(dr.Visuals.Count));
                for (int v = 0; v < dr.Visuals.Count; v++)
                {
                    Assert.That(jr.Visuals[v].Kind, Is.EqualTo(dr.Visuals[v].Kind));
                    Assert.That(jr.Visuals[v].Weight, Is.EqualTo(dr.Visuals[v].Weight).Within(0.0001f));
                }
            }

            // Loot tables & loose item tables match 1:1, contain zero unknown items and zero key_raider_outpost
            var coveredItems = new HashSet<string>(StringComparer.Ordinal) { "med_antidote" };
            AssertTableMapsEqual(jsonCfg.LootTables, defCfg.LootTables, itemsCfg, coveredItems, "lootTables");
            AssertTableMapsEqual(jsonCfg.LooseItemTables, defCfg.LooseItemTables, itemsCfg, coveredItems, "looseItemTables");

            Assert.That(coveredItems.Contains("key_raider_outpost"), Is.False);
            int regularCount = 0;
            foreach (KeyValuePair<string, ItemDefinition> kv in itemsCfg.ItemsById)
            {
                if (kv.Value.IsRaidOnlyItem)
                {
                    continue;
                }

                regularCount++;
                Assert.That(coveredItems.Contains(kv.Key), Is.True, $"Regular item '{kv.Key}' missing from loot_system.json tables.");
            }

            Assert.That(regularCount, Is.EqualTo(41));
        }

        [Test]
        public void ClassifyBuildingAndRoom_CoversAll60SectorPoisAndAllBuildingRooms()
        {
            string mapsDir = Path.Combine(GetRepoRoot(), "Assets", "_Project", "Data", "Maps");
            int poiCount = 0;
            int roomCount = 0;

            foreach (string sector in AllSectors)
            {
                string buildingsDir = Path.Combine(mapsDir, sector, "buildings");
                string[] files = Directory.GetFiles(buildingsDir, "building_*.json");
                foreach (string file in files)
                {
                    poiCount++;
                    using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file));
                    JsonElement root = doc.RootElement;
                    string buildingId = root.GetProperty("buildingId").GetString();
                    LootBuildingClass bc = LootSystemConfig.ClassifyBuilding(buildingId, isResidential: false);
                    Assert.That(Enum.IsDefined(typeof(LootBuildingClass), bc), Is.True);

                    // Ensure specific key buildings map to exact expected classes
                    if (buildingId == "building_linden_apotheke" || buildingId == "building_klinik_hauptbau" || buildingId == "building_serum_labor")
                        Assert.That(bc, Is.EqualTo(LootBuildingClass.MedicalPoi), buildingId);
                    if (buildingId == "building_nahkauf_markt" || buildingId == "building_baeckerei_sw" || buildingId == "building_grundschule" || buildingId == "building_kirche_pfarrheim")
                        Assert.That(bc, Is.EqualTo(LootBuildingClass.RetailCivilPoi), buildingId);
                    if (buildingId == "building_wachposten_so" || buildingId == "building_munitionsdepot" || buildingId == "building_checkpoint_kommando" || buildingId == "building_b54_rastposten")
                        Assert.That(bc, Is.EqualTo(LootBuildingClass.SecurityMilitaryPoi), buildingId);
                    if (buildingId == "building_efh_park" || buildingId == "building_reihenhaus_west")
                        Assert.That(bc, Is.EqualTo(LootBuildingClass.Residential), buildingId);

                    if (root.TryGetProperty("rooms", out JsonElement rooms) && rooms.ValueKind == JsonValueKind.Object)
                    {
                        foreach (JsonProperty prop in rooms.EnumerateObject())
                        {
                            roomCount++;
                            LootRoomType rt = LootSystemConfig.ClassifyRoom(prop.Name, bc);
                            Assert.That(rt, Is.Not.EqualTo(LootRoomType.Unknown), $"Room '{prop.Name}' in '{buildingId}' ({bc}) mapped to Unknown.");
                        }
                    }
                }
            }

            Assert.That(poiCount, Is.EqualTo(60));
            Assert.That(roomCount, Is.GreaterThan(250));
            Assert.That(LootSystemConfig.ClassifyBuilding("Walkable_EFH_03", isResidential: true), Is.EqualTo(LootBuildingClass.Residential));
            Assert.That(LootSystemConfig.ClassifyBuilding("Walkable_Garage_01", isResidential: true), Is.EqualTo(LootBuildingClass.Residential));
        }

        // -------------------------------------------------------------------
        // 2. Determinism, permutation invariance, seed & building variation
        // -------------------------------------------------------------------

        [Test]
        public void PlanContainers_IsDeterministic_PermutationInvariant_AndVariesBySeedAndBuilding()
        {
            LootSystemConfig cfg = LoadLootSystemConfig();
            List<LootCandidateSlotSpec> slots = BuildRepresentativeCandidateSlots();
            var reversed = new List<LootCandidateSlotSpec>(slots);
            reversed.Reverse();

            List<PlannedContainerSpawn> p1 = RaidLootContainerPlanner.PlanContainers(424242, "sector_04_klinik", false, slots, cfg);
            List<PlannedContainerSpawn> p2 = RaidLootContainerPlanner.PlanContainers(424242, "sector_04_klinik", false, slots, cfg);
            List<PlannedContainerSpawn> p3 = RaidLootContainerPlanner.PlanContainers(424242, "sector_04_klinik", false, reversed, cfg);

            string sig1 = BuildContainerSignature(p1);
            Assert.That(BuildContainerSignature(p2), Is.EqualTo(sig1));
            Assert.That(BuildContainerSignature(p3), Is.EqualTo(sig1));

            var uniqueSigs = new HashSet<string>(StringComparer.Ordinal);
            var minBuildingRatioSeen = 1.0f;
            var maxBuildingRatioSeen = 0.0f;

            var bigResidential = new List<LootCandidateSlotSpec>();
            int sid = 1;
            for (int b = 0; b < 10; b++)
            {
                for (int k = 0; k < 20; k++)
                {
                    bigResidential.Add(new LootCandidateSlotSpec(
                        sid++, $"House_{b:00}", LootBuildingClass.Residential, LootRoomType.LivingBedroomHall,
                        new SimVector3(b * 20f + k, 0f, 0f), 0f));
                }
            }

            for (int seed = 100; seed < 150; seed++)
            {
                List<PlannedContainerSpawn> p = RaidLootContainerPlanner.PlanContainers(seed, "sector_05_bahnhof", false, slots, cfg);
                uniqueSigs.Add(BuildContainerSignature(p));

                List<PlannedContainerSpawn> res = RaidLootContainerPlanner.PlanContainers(seed, "sector_01_lindenstrasse", false, bigResidential, cfg);
                var counts = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int i = 0; i < res.Count; i++)
                {
                    counts.TryGetValue(res[i].BuildingId, out int c);
                    counts[res[i].BuildingId] = c + 1;
                }

                for (int b = 0; b < 10; b++)
                {
                    counts.TryGetValue($"House_{b:00}", out int c);
                    float ratio = c / 20f;
                    if (ratio < minBuildingRatioSeen) minBuildingRatioSeen = ratio;
                    if (ratio > maxBuildingRatioSeen) maxBuildingRatioSeen = ratio;
                }
            }

            Assert.That(uniqueSigs.Count, Is.EqualTo(50));
            Assert.That(minBuildingRatioSeen, Is.LessThanOrEqualTo(0.40f), $"Expected sparse picked-clean buildings (min ratio {minBuildingRatioSeen:F2}).");
            Assert.That(maxBuildingRatioSeen, Is.GreaterThanOrEqualTo(0.75f), $"Expected well-stocked buildings (max ratio {maxBuildingRatioSeen:F2}).");
        }

        // -------------------------------------------------------------------
        // 3. Zero-Illogical-Loot Audit across 200 seeds x 6 sectors
        // -------------------------------------------------------------------

        [Test]
        public void ZeroIllogicalLootAudit_Across200SeedsAndAll6Sectors()
        {
            LootSystemConfig cfg = LoadLootSystemConfig();
            ItemsAndLoadoutsConfig itemsCfg = LoadItemsConfig();
            List<LootCandidateSlotSpec> slots = BuildRepresentativeCandidateSlots();
            List<WorldLooseItemAnchorSpec> looseAnchors = BuildRepresentativeLooseAnchors();
            var slotLookup = new Dictionary<int, LootCandidateSlotSpec>();
            for (int i = 0; i < slots.Count; i++) slotLookup[slots[i].SlotId] = slots[i];
            var looseLookup = new Dictionary<int, WorldLooseItemAnchorSpec>();
            for (int i = 0; i < looseAnchors.Count; i++) looseLookup[looseAnchors[i].AnchorId] = looseAnchors[i];

            var seenAllItems = new HashSet<string>(StringComparer.Ordinal);
            var looseCfg = new WorldLootPlanConfig { MinLooseItems = looseAnchors.Count, MaxLooseItems = looseAnchors.Count, MaxLooseItemsPerBuilding = 4 };

            for (int sIdx = 0; sIdx < AllSectors.Length; sIdx++)
            {
                string sectorId = AllSectors[sIdx];
                bool isFootSector = sIdx < 3;

                for (int seed = 1; seed <= 200; seed++)
                {
                    bool isNight = (seed & 1) == 1;
                    List<PlannedContainerSpawn> planned = RaidLootContainerPlanner.PlanContainers(seed, sectorId, isNight, slots, cfg);
                    for (int i = 0; i < planned.Count; i++)
                    {
                        PlannedContainerSpawn c = planned[i];
                        LootCandidateSlotSpec src = slotLookup[c.SlotId];
                        Assert.That(LootSystemConfig.IsVisualKindForbiddenInBuildingClass(c.VisualKind, c.BuildingClass), Is.False,
                            $"Forbidden visual {c.VisualKind} in {c.BuildingClass} ({sectorId}, seed {seed}).");
                        Assert.That(src.AllowsVisualKind(c.VisualKind), Is.True);
                        (float fw, float fd) = LootSystemConfig.GetFootprintMeters(c.VisualKind);
                        Assert.That(fw, Is.LessThanOrEqualTo(src.MaxFootprintWidth + 0.001f));
                        Assert.That(fd, Is.LessThanOrEqualTo(src.MaxFootprintDepth + 0.001f));
                        Assert.That(c.Items.Count, Is.InRange(0, 3));
                        Assert.That(c.SearchDurationSeconds, Is.EqualTo(LootSystemConfig.GetSearchDurationSeconds(c.VisualKind)).Within(0.0001f));

                        for (int j = 0; j < c.Items.Count; j++)
                        {
                            LootContainerSlotItem it = c.Items[j];
                            Assert.That(it.SlotIndex, Is.EqualTo(j));
                            Assert.That(itemsCfg.TryGetItem(it.ItemId, out _), Is.True, $"Unknown item {it.ItemId}");
                            Assert.That(it.ItemId, Is.Not.EqualTo("key_raider_outpost"));
                            seenAllItems.Add(it.ItemId);

                            if (isFootSector)
                            {
                                Assert.That(FootLockedHighTier.Contains(it.ItemId), Is.False,
                                    $"Foot sector {sectorId} leaked high-tier item {it.ItemId} in {c.VisualKind}.");
                            }

                            if (it.ItemId == "med_antidote")
                            {
                                Assert.That(c.BuildingClass, Is.EqualTo(LootBuildingClass.MedicalPoi));
                                Assert.That(c.VisualKind, Is.AnyOf(LootContainerVisualKind.MedCooler, LootContainerVisualKind.MedCabinet, LootContainerVisualKind.MedCart));
                            }

                            if (c.BuildingClass == LootBuildingClass.Residential)
                            {
                                Assert.That(it.ItemId.StartsWith("mod_", StringComparison.Ordinal), Is.False, $"Mod leaked into residential {c.VisualKind}.");
                                Assert.That(RifleAmmoIds.Contains(it.ItemId), Is.False, $"Rifle ammo leaked into residential {c.VisualKind}.");
                                Assert.That(it.ItemId, Is.Not.EqualTo("med_antidote"));
                                if (c.VisualKind == LootContainerVisualKind.Safe)
                                {
                                    if (FirearmIds.Contains(it.ItemId))
                                        Assert.That(it.ItemId, Is.EqualTo("gun_pistol_9mm"));
                                    if (AllAmmoIds.Contains(it.ItemId))
                                        Assert.That(it.ItemId, Is.EqualTo("ammo_9mm"));
                                }
                                else
                                {
                                    Assert.That(FirearmIds.Contains(it.ItemId), Is.False, $"Firearm leaked into residential {c.VisualKind}.");
                                    Assert.That(AllAmmoIds.Contains(it.ItemId), Is.False, $"Ammo leaked into residential {c.VisualKind}.");
                                }
                            }
                            else if (c.BuildingClass == LootBuildingClass.MedicalPoi ||
                                     c.BuildingClass == LootBuildingClass.RetailCivilPoi ||
                                     c.BuildingClass == LootBuildingClass.WorkshopIndustrialPoi ||
                                     c.BuildingClass == LootBuildingClass.OutdoorConstructionLoading ||
                                     c.BuildingClass == LootBuildingClass.OutdoorGardenShed)
                            {
                                Assert.That(FirearmIds.Contains(it.ItemId), Is.False, $"Firearm leaked into {c.BuildingClass}.");
                                Assert.That(it.ItemId.StartsWith("mod_", StringComparison.Ordinal), Is.False, $"Mod leaked into {c.BuildingClass}.");
                                Assert.That(AllAmmoIds.Contains(it.ItemId), Is.False, $"Ammo leaked into {c.BuildingClass}.");
                                if (c.BuildingClass != LootBuildingClass.MedicalPoi)
                                {
                                    Assert.That(it.ItemId, Is.Not.EqualTo("med_antidote"));
                                }
                            }
                            else if (c.VisualKind == LootContainerVisualKind.AmmoCrate)
                            {
                                Assert.That(FirearmIds.Contains(it.ItemId), Is.False, "AmmoCrate must have 0% firearms.");
                            }
                        }
                    }

                    WorldLootPlanResult loosePlan = WorldLootSpawnPlanner.Plan(seed, 600f, null, looseAnchors, looseCfg, isNight: isNight, sectorId: sectorId, lootConfig: cfg);
                    for (int i = 0; i < loosePlan.LooseItems.Count; i++)
                    {
                        PlannedLooseItemSpawn l = loosePlan.LooseItems[i];
                        WorldLooseItemAnchorSpec src = looseLookup[l.AnchorId];
                        Assert.That(itemsCfg.TryGetItem(l.ItemId, out _), Is.True);
                        Assert.That(l.ItemId, Is.Not.EqualTo("key_raider_outpost"));
                        Assert.That(l.ItemId, Is.Not.EqualTo("med_antidote"), "med_antidote must never spawn as loose item.");
                        seenAllItems.Add(l.ItemId);

                        if (isFootSector)
                        {
                            Assert.That(FootLockedHighTier.Contains(l.ItemId), Is.False,
                                $"Foot sector {sectorId} leaked high-tier loose item {l.ItemId}.");
                        }

                        bool isSecurityLoose = (l.ZoneKind == LooseItemZoneKind.HouseFloor || l.ZoneKind == LooseItemZoneKind.HouseCounter) &&
                                               (src.BuildingClass == LootBuildingClass.SecurityMilitaryPoi || src.BuildingClass == LootBuildingClass.OutdoorCheckpoint);
                        if (!isSecurityLoose)
                        {
                            Assert.That(FirearmIds.Contains(l.ItemId), Is.False, $"Loose firearm leaked into {l.ZoneKind}/{src.BuildingClass}.");
                            Assert.That(l.ItemId.StartsWith("mod_", StringComparison.Ordinal), Is.False, $"Loose mod leaked into {l.ZoneKind}/{src.BuildingClass}.");
                            Assert.That(AllAmmoIds.Contains(l.ItemId), Is.False, $"Loose ammo leaked into {l.ZoneKind}/{src.BuildingClass}.");
                        }
                    }
                }
            }

            foreach (KeyValuePair<string, ItemDefinition> kv in itemsCfg.ItemsById)
            {
                if (kv.Value.IsRaidOnlyItem)
                {
                    Assert.That(seenAllItems.Contains(kv.Key), Is.False);
                    continue;
                }

                Assert.That(seenAllItems.Contains(kv.Key), Is.True, $"Regular item '{kv.Key}' was unreachable across 200 seeds x 6 sectors.");
            }
        }

        // -------------------------------------------------------------------
        // 4. 1,000-seed Monte Carlo scarcity audit across all 6 sectors Day & Night
        // -------------------------------------------------------------------

        [Test]
        public void MonteCarlo1000Seeds_ScarcityAndTierInvariants_All6SectorsDayAndNight()
        {
            LootSystemConfig cfg = LoadLootSystemConfig();
            List<LootCandidateSlotSpec> slots = BuildRepresentativeCandidateSlots();
            int totalCandidates = slots.Count;

            var coolerAntidoteDay = new double[6];
            var coolerAntidoteNight = new double[6];
            var cabinetAntidoteDay = new double[6];
            var cartAntidoteDay = new double[6];
            var highTierSeenInVehicleSectors = new HashSet<string>(StringComparer.Ordinal);

            for (int sIdx = 0; sIdx < 6; sIdx++)
            {
                string sectorId = AllSectors[sIdx];
                bool isFootSector = sIdx < 3;

                double dayActiveRate = 0.0;
                double nightActiveRate = 0.0;

                for (int nightFlag = 0; nightFlag < 2; nightFlag++)
                {
                    bool isNight = nightFlag == 1;
                    long totalActive = 0;
                    long resCount = 0, resEmpty = 0;
                    long poiCount = 0, poiEmpty = 0;
                    long coolerCount = 0, coolerAntidote = 0;
                    long cabCount = 0, cabAntidote = 0;
                    long cartCount = 0, cartAntidote = 0;
                    long lockerCount = 0, lockerAmmo = 0, lockerMod = 0, lockerGun = 0;
                    long secSafeCount = 0, secSafeAmmo = 0, secSafeMod = 0, secSafeGun = 0;
                    long ammoCrateCount = 0, ammoCrateGun = 0, ammoCrateMod = 0, ammoCrateAmmo = 0;

                    for (int seed = 1; seed <= 1000; seed++)
                    {
                        List<PlannedContainerSpawn> planned = RaidLootContainerPlanner.PlanContainers(seed, sectorId, isNight, slots, cfg);
                        totalActive += planned.Count;

                        for (int i = 0; i < planned.Count; i++)
                        {
                            PlannedContainerSpawn c = planned[i];
                            bool isEmpty = c.Items.Count == 0;
                            if (c.BuildingClass == LootBuildingClass.Residential)
                            {
                                resCount++;
                                if (isEmpty) resEmpty++;
                            }
                            else
                            {
                                poiCount++;
                                if (isEmpty) poiEmpty++;
                            }

                            bool hasAntidote = false, hasAmmo = false, hasMod = false, hasGun = false;
                            for (int j = 0; j < c.Items.Count; j++)
                            {
                                string iid = c.Items[j].ItemId;
                                if (isFootSector)
                                {
                                    Assert.That(FootLockedHighTier.Contains(iid), Is.False,
                                        $"Foot sector {sectorId} leaked {iid}!");
                                }
                                else if (FootLockedHighTier.Contains(iid))
                                {
                                    highTierSeenInVehicleSectors.Add(iid);
                                }

                                if (iid == "med_antidote") hasAntidote = true;
                                if (AllAmmoIds.Contains(iid)) hasAmmo = true;
                                if (iid.StartsWith("mod_", StringComparison.Ordinal)) hasMod = true;
                                if (FirearmIds.Contains(iid)) hasGun = true;
                            }

                            if (c.BuildingClass == LootBuildingClass.MedicalPoi)
                            {
                                if (c.VisualKind == LootContainerVisualKind.MedCooler) { coolerCount++; if (hasAntidote) coolerAntidote++; }
                                else if (c.VisualKind == LootContainerVisualKind.MedCabinet) { cabCount++; if (hasAntidote) cabAntidote++; }
                                else if (c.VisualKind == LootContainerVisualKind.MedCart) { cartCount++; if (hasAntidote) cartAntidote++; }
                            }
                            else if (c.BuildingClass == LootBuildingClass.SecurityMilitaryPoi)
                            {
                                if (c.VisualKind == LootContainerVisualKind.WeaponLocker)
                                {
                                    lockerCount++;
                                    if (hasAmmo) lockerAmmo++;
                                    if (hasMod) lockerMod++;
                                    if (hasGun) lockerGun++;
                                }
                                else if (c.VisualKind == LootContainerVisualKind.Safe)
                                {
                                    secSafeCount++;
                                    if (hasAmmo) secSafeAmmo++;
                                    if (hasMod) secSafeMod++;
                                    if (hasGun) secSafeGun++;
                                }
                                else if (c.VisualKind == LootContainerVisualKind.AmmoCrate)
                                {
                                    ammoCrateCount++;
                                    if (hasAmmo) ammoCrateAmmo++;
                                    if (hasMod) ammoCrateMod++;
                                    if (hasGun) ammoCrateGun++;
                                }
                            }
                        }
                    }

                    double activeRate = totalActive / (double)(1000L * totalCandidates);
                    double resEmptyRate = resEmpty / (double)resCount;
                    double poiEmptyRate = poiEmpty / (double)poiCount;
                    double pCoolerAnt = coolerAntidote / (double)coolerCount;
                    double pCabAnt = cabAntidote / (double)cabCount;
                    double pCartAnt = cartAntidote / (double)cartCount;
                    double pLockAmmo = lockerAmmo / (double)lockerCount;
                    double pLockMod = lockerMod / (double)lockerCount;
                    double pLockGun = lockerGun / (double)lockerCount;
                    double pSafeAmmo = secSafeAmmo / (double)secSafeCount;
                    double pSafeMod = secSafeMod / (double)secSafeCount;
                    double pSafeGun = secSafeGun / (double)secSafeCount;
                    double pAmmoCrateMod = ammoCrateMod / (double)ammoCrateCount;
                    double pAmmoCrateAmmo = ammoCrateAmmo / (double)ammoCrateCount;

                    TestContext.Progress.WriteLine(
                        $"[MC] {sectorId} {(isNight ? "NIGHT" : "DAY  ")} | Active={activeRate:P1} | Empty(Res={resEmptyRate:P1}, POI={poiEmptyRate:P1}) | " +
                        $"Antidote(Cooler={pCoolerAnt:P1}, Cab={pCabAnt:P1}, Cart={pCartAnt:P1}) | " +
                        $"WepLocker(A={pLockAmmo:P1}, M={pLockMod:P1}, G={pLockGun:P1}) | " +
                        $"SecSafe(A={pSafeAmmo:P1}, M={pSafeMod:P1}, G={pSafeGun:P1}) | " +
                        $"AmmoCrate(A={pAmmoCrateAmmo:P1}, M={pAmmoCrateMod:P1}, G={ammoCrateGun})");

                    if (!isNight)
                    {
                        dayActiveRate = activeRate;
                        coolerAntidoteDay[sIdx] = pCoolerAnt;
                        cabinetAntidoteDay[sIdx] = pCabAnt;
                        cartAntidoteDay[sIdx] = pCartAnt;
                    }
                    else
                    {
                        nightActiveRate = activeRate;
                        coolerAntidoteNight[sIdx] = pCoolerAnt;
                    }

                    Assert.That(activeRate, Is.InRange(0.45, 0.75), $"{sectorId} active rate");
                    Assert.That(resEmptyRate, Is.InRange(0.15, 0.28), $"{sectorId} residential empty rate");
                    Assert.That(poiEmptyRate, Is.InRange(0.08, 0.20), $"{sectorId} POI empty rate");

                    Assert.That(pCoolerAnt, Is.GreaterThan(0.0).And.LessThan(0.40), $"{sectorId} MedCooler antidote");
                    Assert.That(pCabAnt, Is.GreaterThan(0.0).And.LessThan(pCoolerAnt), $"{sectorId} MedCabinet antidote");
                    Assert.That(pCartAnt, Is.GreaterThan(0.0).And.LessThan(pCoolerAnt), $"{sectorId} MedCart antidote");

                    Assert.That(pLockAmmo, Is.GreaterThan(pLockMod), $"{sectorId} WeaponLocker P(Ammo)>P(Mod)");
                    Assert.That(pLockMod, Is.GreaterThan(pLockGun), $"{sectorId} WeaponLocker P(Mod)>P(Gun)");
                    Assert.That(pLockGun, Is.LessThan(0.30), $"{sectorId} WeaponLocker P(Gun)<30%");

                    Assert.That(pSafeAmmo, Is.GreaterThan(pSafeMod), $"{sectorId} SecSafe P(Ammo)>P(Mod)");
                    Assert.That(pSafeMod, Is.GreaterThan(pSafeGun), $"{sectorId} SecSafe P(Mod)>P(Gun)");
                    Assert.That(pSafeGun, Is.LessThan(0.15), $"{sectorId} SecSafe P(Gun)<15%");

                    Assert.That(ammoCrateGun, Is.EqualTo(0L), $"{sectorId} AmmoCrate must have 0% firearms");
                    Assert.That(pAmmoCrateAmmo, Is.GreaterThan(pAmmoCrateMod), $"{sectorId} AmmoCrate P(Ammo)>P(Mod)");
                }

                Assert.That(nightActiveRate, Is.GreaterThan(dayActiveRate), $"{sectorId} night active rate must exceed day.");
                Assert.That(coolerAntidoteNight[sIdx], Is.GreaterThan(coolerAntidoteDay[sIdx]), $"{sectorId} night antidote rate must exceed day.");
            }

            // Sector progression: S04 Klinik & S06 Chemiepark have noticeably higher antidote rate than S01-S03
            Assert.That(coolerAntidoteDay[3], Is.GreaterThan(coolerAntidoteDay[0]));
            Assert.That(coolerAntidoteDay[3], Is.GreaterThan(coolerAntidoteDay[1]));
            Assert.That(coolerAntidoteDay[3], Is.GreaterThan(coolerAntidoteDay[2]));
            Assert.That(coolerAntidoteDay[5], Is.GreaterThan(coolerAntidoteDay[0]));
            Assert.That(coolerAntidoteDay[5], Is.GreaterThan(coolerAntidoteDay[1]));
            Assert.That(coolerAntidoteDay[5], Is.GreaterThan(coolerAntidoteDay[2]));

            // All 4 foot-locked high-tier items must appear in vehicle sectors S04-S06
            Assert.That(highTierSeenInVehicleSectors, Is.EquivalentTo(FootLockedHighTier));
        }

        // -------------------------------------------------------------------
        // 5. Private safe & tight footprint guard tests
        // -------------------------------------------------------------------

        [Test]
        public void ResidentialPrivateSafe_RespectsAllowFlagAndPistolChance_AndTinyFootprintFallsBackSafely()
        {
            LootSystemConfig cfg = LoadLootSystemConfig();
            var noSafeSlot = new[]
            {
                new LootCandidateSlotSpec(1, "house_no_safe", LootBuildingClass.Residential, LootRoomType.StudyOffice, SimVector3.Zero, 0f, allowPrivateSafe: false)
            };
            var allowSafeSlot = new[]
            {
                new LootCandidateSlotSpec(2, "house_safe", LootBuildingClass.Residential, LootRoomType.StudyOffice, SimVector3.Zero, 0f, allowPrivateSafe: true)
            };
            var forcedSafeSlot = new[]
            {
                new LootCandidateSlotSpec(3, "house_forced_safe", LootBuildingClass.Residential, LootRoomType.StudyOffice, SimVector3.Zero, 0f, 1.5f, 1.0f, LootCandidateSlotSpec.BitFor(LootContainerVisualKind.Safe), allowPrivateSafe: true)
            };
            var tinySlot = new[]
            {
                new LootCandidateSlotSpec(4, "tiny_hall", LootBuildingClass.Residential, LootRoomType.LivingBedroomHall, SimVector3.Zero, 0f, 0.25f, 0.25f)
            };

            int allowSafeSpawns = 0, allowSafeTotal = 0;
            int forcedSafeTotal = 0, forcedSafePistols = 0;

            for (int seed = 1; seed <= 1000; seed++)
            {
                var rNo = RaidLootContainerPlanner.PlanContainers(seed, "sector_01_lindenstrasse", false, noSafeSlot, cfg);
                for (int i = 0; i < rNo.Count; i++)
                    Assert.That(rNo[i].VisualKind, Is.Not.EqualTo(LootContainerVisualKind.Safe));

                var rAllow = RaidLootContainerPlanner.PlanContainers(seed, "sector_01_lindenstrasse", false, allowSafeSlot, cfg);
                if (rAllow.Count > 0)
                {
                    allowSafeTotal++;
                    if (rAllow[0].VisualKind == LootContainerVisualKind.Safe) allowSafeSpawns++;
                }

                var rForced = RaidLootContainerPlanner.PlanContainers(seed, "sector_01_lindenstrasse", false, forcedSafeSlot, cfg);
                if (rForced.Count > 0)
                {
                    Assert.That(rForced[0].VisualKind, Is.EqualTo(LootContainerVisualKind.Safe));
                    forcedSafeTotal++;
                    for (int j = 0; j < rForced[0].Items.Count; j++)
                    {
                        if (rForced[0].Items[j].ItemId == "gun_pistol_9mm") forcedSafePistols++;
                    }
                }

                var rTiny = RaidLootContainerPlanner.PlanContainers(seed, "sector_01_lindenstrasse", false, tinySlot, cfg);
                for (int i = 0; i < rTiny.Count; i++)
                {
                    Assert.That(LootSystemConfig.IsVisualKindForbiddenInBuildingClass(rTiny[i].VisualKind, LootBuildingClass.Residential), Is.False);
                    Assert.That(rTiny[i].VisualKind, Is.Not.EqualTo(LootContainerVisualKind.Safe));
                }
            }

            double safeRate = allowSafeSpawns / (double)allowSafeTotal;
            double pistolRate = forcedSafePistols / (double)forcedSafeTotal;
            Assert.That(safeRate, Is.InRange(0.015, 0.08), $"Expected ~4% home-office safe chance, got {safeRate:P1}.");
            Assert.That(pistolRate, Is.InRange(0.04, 0.16), $"Expected ~8-12% private safe pistol chance, got {pistolRate:P1}.");
        }

        // -------------------------------------------------------------------
        // 6. Search session & multi-item runtime state machine
        // -------------------------------------------------------------------

        [Test]
        public void LootSearchSessionAndRuntimeState_EnforceAllInterruptsAtomicTakesRollbackAndReplication()
        {
            Assert.That(LootSearchSessionState.MaxDriftMeters, Is.EqualTo(0.45f).Within(0.0001f));
            Assert.That(LootSearchSessionState.MaxInteractDistanceMeters, Is.EqualTo(2.8f).Within(0.0001f));
            Assert.That(LootSearchSessionState.SearchNoiseRadiusMeters, Is.EqualTo(5.0f).Within(0.0001f));

            var startPos = new SimVector3(10f, 0f, 10f);
            var containerPos = new SimVector3(11.5f, 0f, 10f);

            var session = new LootSearchSessionState();
            Assert.That(session.Start(77, "Hausapotheke", 1.4f, startPos), Is.True);

            // Damage does NOT abort search; continuous ticking reaches completion.
            Assert.That(session.Tick(0.5f, startPos, containerPos, false, false, false, true, false), Is.EqualTo(LootSearchTickOutcome.InProgress));
            Assert.That(session.Progress01, Is.EqualTo(0.5f / 1.4f).Within(0.001f));
            // Drift within 0.45m still valid.
            Assert.That(session.Tick(0.5f, new SimVector3(10.35f, 0f, 10f), containerPos, false, false, false, true, false), Is.EqualTo(LootSearchTickOutcome.InProgress));
            Assert.That(session.Tick(0.5f, new SimVector3(10.35f, 0f, 10f), containerPos, false, false, false, true, false), Is.EqualTo(LootSearchTickOutcome.Completed));
            Assert.That(session.IsActive, Is.False);
            Assert.That(session.Progress01, Is.EqualTo(1f).Within(0.0001f));

            // Test every cancellation reason
            AssertCancelReason(startPos, new SimVector3(10.50f, 0f, 10f), containerPos, false, false, false, true, false, LootSearchCancelReason.MovementDrift);
            AssertCancelReason(startPos, startPos, new SimVector3(13.0f, 0f, 10f), false, false, false, true, false, LootSearchCancelReason.OutOfRange);
            AssertCancelReason(startPos, startPos, containerPos, true, false, false, true, false, LootSearchCancelReason.Sprinting);
            AssertCancelReason(startPos, startPos, containerPos, false, true, false, true, false, LootSearchCancelReason.WeaponAction);
            AssertCancelReason(startPos, startPos, containerPos, false, false, true, true, false, LootSearchCancelReason.DownedOrDead);
            AssertCancelReason(startPos, startPos, containerPos, false, false, false, false, false, LootSearchCancelReason.LineOfSightLost);
            AssertCancelReason(startPos, startPos, containerPos, false, false, false, true, true, LootSearchCancelReason.PlayerCancelled);

            // Runtime state: search gate, atomic take, rollback, take-all, replication
            var items = new[]
            {
                new LootContainerSlotItem(0, "med_bandage", 2, preferSecure: false),
                new LootContainerSlotItem(1, "med_antidote", 1, preferSecure: true),
                new LootContainerSlotItem(2, "loot_med_kit", 1, preferSecure: false)
            };
            var state = new LootContainerRuntimeState(
                77, LootContainerVisualKind.MedCooler, LootContainerSizeClass.LargeSecured,
                "Medikamenten-Kühlschrank", "Apotheke · Medizin", 2.0f, items);

            // Cannot take before searched
            Assert.That(state.TryTakeSlot(0, out _), Is.False);
            Assert.That(state.IsFullyLooted, Is.False);

            state.MarkSearched();
            Assert.That(state.IsSearched, Is.True);
            Assert.That(state.RemainingItemCount, Is.EqualTo(3));

            Assert.That(state.TryTakeSlot(1, out LootContainerSlotItem taken), Is.True);
            Assert.That(taken.ItemId, Is.EqualTo("med_antidote"));
            Assert.That(taken.PreferSecure, Is.True);
            Assert.That(state.TakenMask, Is.EqualTo((byte)(1 << 1)));
            Assert.That(state.RemainingItemCount, Is.EqualTo(2));

            // Duplicate take prevented
            Assert.That(state.TryTakeSlot(1, out _), Is.False);

            // Rollback restores slot (e.g. inventory full)
            Assert.That(state.TryRollbackSlot(1), Is.True);
            Assert.That(state.TryRollbackSlot(1), Is.False);
            Assert.That(state.TakenMask, Is.EqualTo((byte)0));
            Assert.That(state.RemainingItemCount, Is.EqualTo(3));

            // Re-take slot 0, then TakeAllRemaining gets 1 & 2 only
            Assert.That(state.TryTakeSlot(0, out _), Is.True);
            var batch = new List<LootContainerSlotItem>();
            Assert.That(state.TakeAllRemaining(batch), Is.EqualTo(2));
            Assert.That(batch[0].ItemId, Is.EqualTo("med_antidote"));
            Assert.That(batch[1].ItemId, Is.EqualTo("loot_med_kit"));
            Assert.That(state.TakenMask, Is.EqualTo((byte)0b111));
            Assert.That(state.RemainingItemCount, Is.EqualTo(0));
            Assert.That(state.IsFullyLooted, Is.True);

            // Replication clamps out-of-range bits
            var replica = new LootContainerRuntimeState(
                77, LootContainerVisualKind.MedCooler, LootContainerSizeClass.LargeSecured,
                "Medikamenten-Kühlschrank", "Apotheke · Medizin", 2.0f, items);
            replica.ApplyReplicatedState(isSearched: true, takenMask: 0xFF);
            Assert.That(replica.IsSearched, Is.True);
            Assert.That(replica.TakenMask, Is.EqualTo((byte)0b111));
            Assert.That(replica.IsFullyLooted, Is.True);

            replica.ApplyReplicatedState(isSearched: true, takenMask: 0b101);
            Assert.That(replica.RemainingItemCount, Is.EqualTo(1));
            Assert.That(replica.Slots[0].IsTaken, Is.True);
            Assert.That(replica.Slots[1].IsTaken, Is.False);
            Assert.That(replica.Slots[2].IsTaken, Is.True);
        }

        private static void AssertCancelReason(
            SimVector3 startPos,
            SimVector3 tickPos,
            SimVector3 tickContainerPos,
            bool isSprinting,
            bool weaponAction,
            bool downedOrDead,
            bool hasLos,
            bool cancelReq,
            LootSearchCancelReason expected)
        {
            var s = new LootSearchSessionState();
            Assert.That(s.Start(99, "Container", 1.4f, startPos), Is.True);
            LootSearchTickOutcome outcome = s.Tick(0.2f, tickPos, tickContainerPos, isSprinting, weaponAction, downedOrDead, hasLos, cancelReq);
            Assert.That(outcome, Is.EqualTo(LootSearchTickOutcome.Cancelled), $"Expected cancel {expected}");
            Assert.That(s.LastCancelReason, Is.EqualTo(expected));
            Assert.That(s.IsActive, Is.False);
        }

        private static void AssertFloatArrayEqual(IReadOnlyList<float> a, IReadOnlyList<float> b, string label)
        {
            Assert.That(a.Count, Is.EqualTo(b.Count), label);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.That(a[i], Is.EqualTo(b[i]).Within(0.0001f), $"{label}[{i}]");
            }
        }

        private static void AssertTableMapsEqual(
            IReadOnlyDictionary<string, IReadOnlyList<LootItemTableEntry>> actualMap,
            IReadOnlyDictionary<string, IReadOnlyList<LootItemTableEntry>> expectedMap,
            ItemsAndLoadoutsConfig itemsCfg,
            HashSet<string> coveredItems,
            string mapName)
        {
            Assert.That(actualMap.Keys, Is.EquivalentTo(expectedMap.Keys), $"{mapName} keys mismatch");
            foreach (KeyValuePair<string, IReadOnlyList<LootItemTableEntry>> kv in expectedMap)
            {
                IReadOnlyList<LootItemTableEntry> act = actualMap[kv.Key];
                IReadOnlyList<LootItemTableEntry> exp = kv.Value;
                Assert.That(act.Count, Is.EqualTo(exp.Count), $"{mapName}.{kv.Key} count mismatch");
                for (int i = 0; i < exp.Count; i++)
                {
                    Assert.That(act[i].ItemId, Is.EqualTo(exp[i].ItemId), $"{mapName}.{kv.Key}[{i}].ItemId");
                    Assert.That(act[i].Weight, Is.EqualTo(exp[i].Weight).Within(0.0001f), $"{mapName}.{kv.Key}[{i}].Weight");
                    Assert.That(act[i].MinQuantity, Is.EqualTo(exp[i].MinQuantity), $"{mapName}.{kv.Key}[{i}].MinQty");
                    Assert.That(act[i].MaxQuantity, Is.EqualTo(exp[i].MaxQuantity), $"{mapName}.{kv.Key}[{i}].MaxQty");
                    Assert.That(act[i].MinSector, Is.EqualTo(exp[i].MinSector), $"{mapName}.{kv.Key}[{i}].MinSector");
                    Assert.That(act[i].MaxSector, Is.EqualTo(exp[i].MaxSector), $"{mapName}.{kv.Key}[{i}].MaxSector");
                    Assert.That(act[i].IsRare, Is.EqualTo(exp[i].IsRare), $"{mapName}.{kv.Key}[{i}].IsRare");
                    AssertFloatArrayEqual(act[i].SectorWeights, exp[i].SectorWeights, $"{mapName}.{kv.Key}[{i}].SectorWeights");

                    Assert.That(itemsCfg.TryGetItem(act[i].ItemId, out _), Is.True, $"Unknown item {act[i].ItemId} in {mapName}.{kv.Key}");
                    Assert.That(act[i].ItemId, Is.Not.EqualTo("key_raider_outpost"), $"Excluded key leaked into {mapName}.{kv.Key}");
                    coveredItems.Add(act[i].ItemId);
                }
            }
        }
    }
}
