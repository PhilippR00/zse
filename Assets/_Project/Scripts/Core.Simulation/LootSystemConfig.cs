using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    public sealed class LootContainerTypeSpec
    {
        public LootContainerVisualKind Kind { get; }
        public LootContainerSizeClass SizeClass { get; }
        public float FootprintWidth { get; }
        public float FootprintDepth { get; }
        public string DisplayLabel { get; }

        public LootContainerTypeSpec(
            LootContainerVisualKind kind,
            LootContainerSizeClass sizeClass,
            float footprintWidth,
            float footprintDepth,
            string displayLabel)
        {
            Kind = kind;
            SizeClass = sizeClass;
            FootprintWidth = footprintWidth > 0f ? footprintWidth : 0.70f;
            FootprintDepth = footprintDepth > 0f ? footprintDepth : 0.50f;
            DisplayLabel = string.IsNullOrWhiteSpace(displayLabel) ? kind.ToString() : displayLabel.Trim();
        }
    }

    public sealed class LootSizeSlotRange
    {
        public int MinItems { get; }
        public int MaxItems { get; }

        public LootSizeSlotRange(int minItems, int maxItems)
        {
            MinItems = Math.Clamp(minItems, 0, 3);
            MaxItems = Math.Clamp(maxItems, MinItems, 3);
        }
    }

    public sealed class LootVisualWeightEntry
    {
        public LootContainerVisualKind Kind { get; }
        public float Weight { get; }

        public LootVisualWeightEntry(LootContainerVisualKind kind, float weight)
        {
            Kind = kind;
            Weight = Math.Max(0f, weight);
        }
    }

    public sealed class LootRoomVisualRule
    {
        public LootBuildingClass BuildingClass { get; }
        public LootRoomType RoomType { get; }
        public IReadOnlyList<LootVisualWeightEntry> Visuals { get; }

        public LootRoomVisualRule(
            LootBuildingClass buildingClass,
            LootRoomType roomType,
            IReadOnlyList<LootVisualWeightEntry> visuals)
        {
            BuildingClass = buildingClass;
            RoomType = roomType;
            Visuals = visuals ?? Array.Empty<LootVisualWeightEntry>();
        }
    }

    public sealed class LootItemTableEntry
    {
        public string ItemId { get; }
        public float Weight { get; }
        public int MinQuantity { get; }
        public int MaxQuantity { get; }
        public int MinSector { get; }
        public int MaxSector { get; }
        public bool IsRare { get; }
        public IReadOnlyList<float> SectorWeights { get; }

        public LootItemTableEntry(
            string itemId,
            float weight,
            int minQuantity,
            int maxQuantity,
            int minSector,
            int maxSector,
            bool isRare,
            IReadOnlyList<float> sectorWeights)
        {
            ItemId = itemId ?? string.Empty;
            Weight = Math.Max(0f, weight);
            MinQuantity = Math.Max(1, minQuantity);
            MaxQuantity = Math.Max(MinQuantity, maxQuantity);
            MinSector = Math.Clamp(minSector, 1, 6);
            MaxSector = Math.Clamp(maxSector, MinSector, 6);
            IsRare = isRare;

            var weights = new float[6];
            for (int i = 0; i < 6; i++)
            {
                weights[i] = sectorWeights != null && i < sectorWeights.Count
                    ? Math.Max(0f, sectorWeights[i])
                    : 1f;
            }

            SectorWeights = weights;
        }

        public float GetEffectiveWeight(int sectorIndex, bool isNight, float nightRareMultiplier)
        {
            int sec = Math.Clamp(sectorIndex, 1, 6);
            if (sec < MinSector || sec > MaxSector)
            {
                return 0f;
            }

            float w = Weight * SectorWeights[sec - 1];
            if (w <= 0f)
            {
                return 0f;
            }

            if (isNight && IsRare)
            {
                w *= Math.Max(1f, nightRareMultiplier);
            }

            return w;
        }
    }

    public sealed class LootSpecialRollsConfig
    {
        public IReadOnlyList<float> MedCoolerAntidoteChanceBySector { get; }
        public IReadOnlyList<float> MedCabinetAntidoteChanceBySector { get; }
        public IReadOnlyList<float> MedCartAntidoteChanceBySector { get; }
        public IReadOnlyList<float> WeaponLockerFirearmChanceBySector { get; }
        public IReadOnlyList<float> WeaponLockerModChanceBySector { get; }
        public IReadOnlyList<float> SecuritySafeFirearmChanceBySector { get; }
        public IReadOnlyList<float> SecuritySafeModChanceBySector { get; }
        public IReadOnlyList<float> AmmoCrateModChanceBySector { get; }

        public LootSpecialRollsConfig(
            IReadOnlyList<float> medCoolerAntidoteChanceBySector,
            IReadOnlyList<float> medCabinetAntidoteChanceBySector,
            IReadOnlyList<float> medCartAntidoteChanceBySector,
            IReadOnlyList<float> weaponLockerFirearmChanceBySector,
            IReadOnlyList<float> weaponLockerModChanceBySector,
            IReadOnlyList<float> securitySafeFirearmChanceBySector,
            IReadOnlyList<float> securitySafeModChanceBySector,
            IReadOnlyList<float> ammoCrateModChanceBySector)
        {
            MedCoolerAntidoteChanceBySector = NormalizeSix(medCoolerAntidoteChanceBySector);
            MedCabinetAntidoteChanceBySector = NormalizeSix(medCabinetAntidoteChanceBySector);
            MedCartAntidoteChanceBySector = NormalizeSix(medCartAntidoteChanceBySector);
            WeaponLockerFirearmChanceBySector = NormalizeSix(weaponLockerFirearmChanceBySector);
            WeaponLockerModChanceBySector = NormalizeSix(weaponLockerModChanceBySector);
            SecuritySafeFirearmChanceBySector = NormalizeSix(securitySafeFirearmChanceBySector);
            SecuritySafeModChanceBySector = NormalizeSix(securitySafeModChanceBySector);
            AmmoCrateModChanceBySector = NormalizeSix(ammoCrateModChanceBySector);
        }

        private static float[] NormalizeSix(IReadOnlyList<float> src)
        {
            var dst = new float[6];
            for (int i = 0; i < 6; i++)
            {
                dst[i] = src != null && i < src.Count ? Math.Clamp(src[i], 0f, 1f) : 0f;
            }

            return dst;
        }
    }

    /// <summary>
    /// Data-driven configuration for the raid loot container &amp; loose item overhaul
    /// (loaded from Assets/_Project/Data/loot_system.json via SimpleJsonCodec).
    /// Zero UnityEngine dependencies, zero System.Random, zero GetHashCode(), zero mutable static state.
    /// </summary>
    public sealed class LootSystemConfig
    {
        public int SchemaVersion { get; }
        public float ActiveSlotBaseRateDay { get; }
        public float ActiveSlotNightBonus { get; }
        public float BuildingDensityMinFactor { get; }
        public float BuildingDensityMaxFactor { get; }
        public float BuildingDensityMinRate { get; }
        public float BuildingDensityMaxRate { get; }
        public float EmptyContainerRateResidential { get; }
        public float EmptyContainerRatePoi { get; }
        public float NightRareWeightMultiplier { get; }
        public float PrivateSafeChanceInHomeOffice { get; }
        public float PrivateSafePistolChance { get; }
        public float SearchDurationSmallSec { get; }
        public float SearchDurationMediumSec { get; }
        public float SearchDurationLargeSecuredSec { get; }

        public IReadOnlyDictionary<LootContainerSizeClass, LootSizeSlotRange> SizeSlots { get; }
        public IReadOnlyList<string> SectorOrder { get; }
        public IReadOnlyCollection<string> ExcludedItemIds => _excludedItemIds;
        public IReadOnlyCollection<string> HighTierLockedInFootSectors => _highTierLockedInFootSectors;
        public IReadOnlyCollection<string> RareItemIds => _rareItemIds;
        public LootSpecialRollsConfig SpecialRolls { get; }
        public IReadOnlyDictionary<LootContainerVisualKind, LootContainerTypeSpec> ContainerSpecs { get; }
        public IReadOnlyDictionary<LootBuildingClass, uint> ForbiddenMasksByBuildingClass { get; }
        public IReadOnlyList<LootRoomVisualRule> RoomVisualRules { get; }
        public IReadOnlyDictionary<string, IReadOnlyList<LootItemTableEntry>> LootTables { get; }
        public IReadOnlyDictionary<string, IReadOnlyList<LootItemTableEntry>> LooseItemTables { get; }

        private readonly HashSet<string> _excludedItemIds;
        private readonly HashSet<string> _highTierLockedInFootSectors;
        private readonly HashSet<string> _rareItemIds;
        private readonly Dictionary<long, LootRoomVisualRule> _roomRuleLookup;

        public LootSystemConfig(
            int schemaVersion,
            float activeSlotBaseRateDay,
            float activeSlotNightBonus,
            float buildingDensityMinFactor,
            float buildingDensityMaxFactor,
            float buildingDensityMinRate,
            float buildingDensityMaxRate,
            float emptyContainerRateResidential,
            float emptyContainerRatePoi,
            float nightRareWeightMultiplier,
            float privateSafeChanceInHomeOffice,
            float privateSafePistolChance,
            float searchDurationSmallSec,
            float searchDurationMediumSec,
            float searchDurationLargeSecuredSec,
            IReadOnlyDictionary<LootContainerSizeClass, LootSizeSlotRange> sizeSlots,
            IReadOnlyList<string> sectorOrder,
            IEnumerable<string> excludedItemIds,
            IEnumerable<string> highTierLockedInFootSectors,
            IEnumerable<string> rareItemIds,
            LootSpecialRollsConfig specialRolls,
            IReadOnlyDictionary<LootContainerVisualKind, LootContainerTypeSpec> containerSpecs,
            IReadOnlyDictionary<LootBuildingClass, uint> forbiddenMasksByBuildingClass,
            IReadOnlyList<LootRoomVisualRule> roomVisualRules,
            IReadOnlyDictionary<string, IReadOnlyList<LootItemTableEntry>> lootTables,
            IReadOnlyDictionary<string, IReadOnlyList<LootItemTableEntry>> looseItemTables)
        {
            SchemaVersion = schemaVersion;
            ActiveSlotBaseRateDay = Math.Clamp(activeSlotBaseRateDay, 0.05f, 1f);
            ActiveSlotNightBonus = Math.Clamp(activeSlotNightBonus, 0f, 0.4f);
            BuildingDensityMinFactor = Math.Max(0.1f, buildingDensityMinFactor);
            BuildingDensityMaxFactor = Math.Max(BuildingDensityMinFactor, buildingDensityMaxFactor);
            BuildingDensityMinRate = Math.Clamp(buildingDensityMinRate, 0.05f, 1f);
            BuildingDensityMaxRate = Math.Clamp(Math.Max(BuildingDensityMinRate, buildingDensityMaxRate), 0.05f, 1f);
            EmptyContainerRateResidential = Math.Clamp(emptyContainerRateResidential, 0f, 0.9f);
            EmptyContainerRatePoi = Math.Clamp(emptyContainerRatePoi, 0f, 0.9f);
            NightRareWeightMultiplier = Math.Max(1f, nightRareWeightMultiplier);
            PrivateSafeChanceInHomeOffice = Math.Clamp(privateSafeChanceInHomeOffice, 0f, 1f);
            PrivateSafePistolChance = Math.Clamp(privateSafePistolChance, 0f, 1f);
            SearchDurationSmallSec = searchDurationSmallSec > 0f ? searchDurationSmallSec : 0.8f;
            SearchDurationMediumSec = searchDurationMediumSec > 0f ? searchDurationMediumSec : 1.4f;
            SearchDurationLargeSecuredSec = searchDurationLargeSecuredSec > 0f ? searchDurationLargeSecuredSec : 2.0f;

            SizeSlots = sizeSlots ?? throw new ArgumentNullException(nameof(sizeSlots));
            SectorOrder = sectorOrder ?? throw new ArgumentNullException(nameof(sectorOrder));
            _excludedItemIds = BuildStringSet(excludedItemIds);
            _highTierLockedInFootSectors = BuildStringSet(highTierLockedInFootSectors);
            _rareItemIds = BuildStringSet(rareItemIds);
            SpecialRolls = specialRolls ?? throw new ArgumentNullException(nameof(specialRolls));
            ContainerSpecs = containerSpecs ?? throw new ArgumentNullException(nameof(containerSpecs));
            ForbiddenMasksByBuildingClass = forbiddenMasksByBuildingClass ?? throw new ArgumentNullException(nameof(forbiddenMasksByBuildingClass));
            RoomVisualRules = roomVisualRules ?? Array.Empty<LootRoomVisualRule>();
            LootTables = lootTables ?? throw new ArgumentNullException(nameof(lootTables));
            LooseItemTables = looseItemTables ?? throw new ArgumentNullException(nameof(looseItemTables));

            _roomRuleLookup = new Dictionary<long, LootRoomVisualRule>(RoomVisualRules.Count);
            for (int i = 0; i < RoomVisualRules.Count; i++)
            {
                LootRoomVisualRule r = RoomVisualRules[i];
                if (r != null)
                {
                    _roomRuleLookup[MakeRoomKey(r.BuildingClass, r.RoomType)] = r;
                }
            }
        }

        private static HashSet<string> BuildStringSet(IEnumerable<string> values)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (values != null)
            {
                foreach (string v in values)
                {
                    if (!string.IsNullOrWhiteSpace(v))
                    {
                        set.Add(v.Trim());
                    }
                }
            }

            return set;
        }

        private static long MakeRoomKey(LootBuildingClass bc, LootRoomType rt) =>
            ((long)(int)bc << 32) | (uint)(int)rt;

        public int ResolveSectorIndex(string sectorId)
        {
            if (string.IsNullOrWhiteSpace(sectorId))
            {
                return 1;
            }

            string trimmed = sectorId.Trim();
            for (int i = 0; i < SectorOrder.Count; i++)
            {
                if (string.Equals(SectorOrder[i], trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return i + 1;
                }
            }

            if (ContainsOrdinalIgnoreCase(trimmed, "06") || ContainsOrdinalIgnoreCase(trimmed, "chemie")) return 6;
            if (ContainsOrdinalIgnoreCase(trimmed, "05") || ContainsOrdinalIgnoreCase(trimmed, "bahnhof")) return 5;
            if (ContainsOrdinalIgnoreCase(trimmed, "04") || ContainsOrdinalIgnoreCase(trimmed, "klinik")) return 4;
            if (ContainsOrdinalIgnoreCase(trimmed, "03") || ContainsOrdinalIgnoreCase(trimmed, "klaer")) return 3;
            if (ContainsOrdinalIgnoreCase(trimmed, "02") || ContainsOrdinalIgnoreCase(trimmed, "altstadt")) return 2;
            return 1;
        }

        public bool IsItemExcluded(string itemId) =>
            string.IsNullOrWhiteSpace(itemId) || _excludedItemIds.Contains(itemId);

        public bool IsHighTierLockedInFootSectors(string itemId) =>
            !string.IsNullOrWhiteSpace(itemId) && _highTierLockedInFootSectors.Contains(itemId);

        public bool IsRareItem(string itemId) =>
            !string.IsNullOrWhiteSpace(itemId) && _rareItemIds.Contains(itemId);

        public bool IsForbiddenInConfig(LootContainerVisualKind kind, LootBuildingClass buildingClass)
        {
            if (ForbiddenMasksByBuildingClass.TryGetValue(buildingClass, out uint mask))
            {
                return (mask & LootCandidateSlotSpec.BitFor(kind)) != 0u;
            }

            return false;
        }

        public LootRoomVisualRule FindRoomVisualRule(LootBuildingClass buildingClass, LootRoomType roomType)
        {
            if (_roomRuleLookup.TryGetValue(MakeRoomKey(buildingClass, roomType), out LootRoomVisualRule exact))
            {
                return exact;
            }

            return null;
        }

        public LootContainerTypeSpec GetContainerSpec(LootContainerVisualKind kind)
        {
            if (ContainerSpecs.TryGetValue(kind, out LootContainerTypeSpec spec))
            {
                return spec;
            }

            (float w, float d) = GetFootprintMeters(kind);
            return new LootContainerTypeSpec(kind, GetSizeClass(kind), w, d, kind.ToString());
        }

        public LootSizeSlotRange GetSizeSlotRange(LootContainerSizeClass sizeClass)
        {
            if (SizeSlots.TryGetValue(sizeClass, out LootSizeSlotRange range))
            {
                return range;
            }

            return sizeClass == LootContainerSizeClass.Small
                ? new LootSizeSlotRange(1, 2)
                : new LootSizeSlotRange(1, 3);
        }

        public float GetSearchDurationForSize(LootContainerSizeClass sizeClass)
        {
            switch (sizeClass)
            {
                case LootContainerSizeClass.Small:
                    return SearchDurationSmallSec;
                case LootContainerSizeClass.Medium:
                    return SearchDurationMediumSec;
                case LootContainerSizeClass.LargeSecured:
                    return SearchDurationLargeSecuredSec;
                default:
                    return SearchDurationMediumSec;
            }
        }

        public float GetSearchDurationForKind(LootContainerVisualKind kind)
        {
            return GetSearchDurationForSize(GetContainerSpec(kind).SizeClass);
        }

        public IReadOnlyList<LootItemTableEntry> GetLootTable(string tableId)
        {
            if (!string.IsNullOrEmpty(tableId) && LootTables.TryGetValue(tableId, out IReadOnlyList<LootItemTableEntry> table))
            {
                return table;
            }

            return Array.Empty<LootItemTableEntry>();
        }

        public IReadOnlyList<LootItemTableEntry> GetLooseItemTable(string tableId)
        {
            if (!string.IsNullOrEmpty(tableId) && LooseItemTables.TryGetValue(tableId, out IReadOnlyList<LootItemTableEntry> table))
            {
                return table;
            }

            return Array.Empty<LootItemTableEntry>();
        }

        // -------------------------------------------------------------------
        // Static classification & geometry helpers (shared across Wave 2)
        // -------------------------------------------------------------------

        public static LootContainerSizeClass GetSizeClass(LootContainerVisualKind kind)
        {
            switch (kind)
            {
                case LootContainerVisualKind.CardboardBoxes:
                case LootContainerVisualKind.MedCase:
                case LootContainerVisualKind.AmmoCrate:
                case LootContainerVisualKind.DuffelBag:
                    return LootContainerSizeClass.Small;

                case LootContainerVisualKind.Safe:
                case LootContainerVisualKind.WeaponLocker:
                case LootContainerVisualKind.MedCooler:
                case LootContainerVisualKind.Wardrobe:
                case LootContainerVisualKind.Workbench:
                case LootContainerVisualKind.PartsShelf:
                case LootContainerVisualKind.PalletStack:
                case LootContainerVisualKind.ServerRack:
                case LootContainerVisualKind.ControlConsole:
                case LootContainerVisualKind.Fridge:
                    return LootContainerSizeClass.LargeSecured;

                case LootContainerVisualKind.FilingCabinet:
                case LootContainerVisualKind.MedCabinet:
                case LootContainerVisualKind.MedCart:
                case LootContainerVisualKind.Locker:
                case LootContainerVisualKind.Toolbox:
                case LootContainerVisualKind.ComputerDesk:
                case LootContainerVisualKind.Dresser:
                case LootContainerVisualKind.WoodShelf:
                case LootContainerVisualKind.KitchenPantry:
                case LootContainerVisualKind.ChemHazardDrum:
                case LootContainerVisualKind.RadioStation:
                default:
                    return LootContainerSizeClass.Medium;
            }
        }

        public static float GetSearchDurationSeconds(LootContainerVisualKind kind)
        {
            switch (GetSizeClass(kind))
            {
                case LootContainerSizeClass.Small:
                    return 0.8f;
                case LootContainerSizeClass.Medium:
                    return 1.4f;
                case LootContainerSizeClass.LargeSecured:
                    return 2.0f;
                default:
                    return 1.4f;
            }
        }

        public static (float width, float depth) GetFootprintMeters(LootContainerVisualKind kind)
        {
            switch (kind)
            {
                case LootContainerVisualKind.CardboardBoxes: return (0.90f, 0.56f);
                case LootContainerVisualKind.FilingCabinet: return (0.58f, 0.72f);
                case LootContainerVisualKind.MedCabinet: return (0.76f, 0.42f);
                case LootContainerVisualKind.MedCase: return (0.58f, 0.40f);
                case LootContainerVisualKind.MedCooler: return (0.66f, 0.68f);
                case LootContainerVisualKind.MedCart: return (0.90f, 0.50f);
                case LootContainerVisualKind.Safe: return (0.66f, 0.64f);
                case LootContainerVisualKind.AmmoCrate: return (0.86f, 0.46f);
                case LootContainerVisualKind.WeaponLocker: return (0.94f, 0.56f);
                case LootContainerVisualKind.Locker: return (0.80f, 0.68f);
                case LootContainerVisualKind.Wardrobe: return (1.10f, 0.76f);
                case LootContainerVisualKind.Toolbox: return (0.76f, 0.48f);
                case LootContainerVisualKind.Workbench: return (1.24f, 0.66f);
                case LootContainerVisualKind.PartsShelf: return (1.12f, 0.48f);
                case LootContainerVisualKind.KitchenPantry: return (1.03f, 0.58f);
                case LootContainerVisualKind.PalletStack: return (1.20f, 0.80f);
                case LootContainerVisualKind.ChemHazardDrum: return (0.94f, 0.66f);
                case LootContainerVisualKind.ServerRack: return (0.72f, 0.72f);
                case LootContainerVisualKind.ComputerDesk: return (1.14f, 0.62f);
                case LootContainerVisualKind.ControlConsole: return (1.10f, 0.66f);
                case LootContainerVisualKind.RadioStation: return (0.78f, 0.48f);
                case LootContainerVisualKind.Fridge: return (0.62f, 0.64f);
                case LootContainerVisualKind.Dresser: return (0.95f, 0.49f);
                case LootContainerVisualKind.WoodShelf: return (1.00f, 0.38f);
                case LootContainerVisualKind.DuffelBag: return (0.68f, 0.34f);
                default: return (0.80f, 0.50f);
            }
        }

        public static bool IsVisualKindForbiddenInBuildingClass(LootContainerVisualKind kind, LootBuildingClass buildingClass)
        {
            switch (buildingClass)
            {
                case LootBuildingClass.Residential:
                    return kind == LootContainerVisualKind.WeaponLocker ||
                           kind == LootContainerVisualKind.AmmoCrate ||
                           kind == LootContainerVisualKind.ServerRack ||
                           kind == LootContainerVisualKind.ControlConsole ||
                           kind == LootContainerVisualKind.MedCooler ||
                           kind == LootContainerVisualKind.MedCart ||
                           kind == LootContainerVisualKind.ChemHazardDrum ||
                           kind == LootContainerVisualKind.RadioStation;

                case LootBuildingClass.MedicalPoi:
                    return kind == LootContainerVisualKind.WeaponLocker ||
                           kind == LootContainerVisualKind.AmmoCrate ||
                           kind == LootContainerVisualKind.RadioStation;

                case LootBuildingClass.RetailCivilPoi:
                    return kind == LootContainerVisualKind.WeaponLocker ||
                           kind == LootContainerVisualKind.AmmoCrate ||
                           kind == LootContainerVisualKind.MedCooler ||
                           kind == LootContainerVisualKind.MedCart ||
                           kind == LootContainerVisualKind.ChemHazardDrum ||
                           kind == LootContainerVisualKind.RadioStation ||
                           kind == LootContainerVisualKind.ControlConsole;

                case LootBuildingClass.WorkshopIndustrialPoi:
                    return kind == LootContainerVisualKind.WeaponLocker ||
                           kind == LootContainerVisualKind.AmmoCrate ||
                           kind == LootContainerVisualKind.MedCooler ||
                           kind == LootContainerVisualKind.MedCart ||
                           kind == LootContainerVisualKind.Wardrobe ||
                           kind == LootContainerVisualKind.Dresser;

                case LootBuildingClass.SecurityMilitaryPoi:
                    return kind == LootContainerVisualKind.KitchenPantry ||
                           kind == LootContainerVisualKind.Fridge ||
                           kind == LootContainerVisualKind.Wardrobe ||
                           kind == LootContainerVisualKind.Dresser ||
                           kind == LootContainerVisualKind.MedCooler ||
                           kind == LootContainerVisualKind.MedCart ||
                           kind == LootContainerVisualKind.ChemHazardDrum;

                case LootBuildingClass.OutdoorCheckpoint:
                    return kind != LootContainerVisualKind.AmmoCrate &&
                           kind != LootContainerVisualKind.WeaponLocker &&
                           kind != LootContainerVisualKind.RadioStation &&
                           kind != LootContainerVisualKind.Locker &&
                           kind != LootContainerVisualKind.Safe &&
                           kind != LootContainerVisualKind.MedCase &&
                           kind != LootContainerVisualKind.DuffelBag;

                case LootBuildingClass.OutdoorConstructionLoading:
                    return kind != LootContainerVisualKind.Toolbox &&
                           kind != LootContainerVisualKind.PalletStack &&
                           kind != LootContainerVisualKind.PartsShelf &&
                           kind != LootContainerVisualKind.CardboardBoxes &&
                           kind != LootContainerVisualKind.ChemHazardDrum;

                case LootBuildingClass.OutdoorGardenShed:
                    return kind != LootContainerVisualKind.Toolbox &&
                           kind != LootContainerVisualKind.WoodShelf &&
                           kind != LootContainerVisualKind.CardboardBoxes &&
                           kind != LootContainerVisualKind.DuffelBag;

                default:
                    return false;
            }
        }

        public static LootBuildingClass ClassifyBuilding(string buildingId, bool isResidential)
        {
            string raw = (buildingId ?? string.Empty).Trim().ToLowerInvariant();
            if (isResidential)
            {
                return LootBuildingClass.Residential;
            }

            string normalized = NormalizePoiId(raw);

            // Exact mapping for all 60 sector POIs (S01..S06)
            switch (normalized)
            {
                // Sector 01 — Lindenstraße
                case "arztpraxis_nord":
                case "linden_apotheke":
                case "sanitaetsstation_sued":
                    return LootBuildingClass.MedicalPoi;
                case "efh_park":
                case "reihenhaus_west":
                    return LootBuildingClass.Residential;
                case "nahkauf_markt":
                    return LootBuildingClass.RetailCivilPoi;
                case "garagenhof_sw":
                case "kfz_werkstatt":
                case "trafo_nordost":
                    return LootBuildingClass.WorkshopIndustrialPoi;
                case "wachposten_so":
                    return LootBuildingClass.SecurityMilitaryPoi;

                // Sector 02 — Altstadt
                case "markt_apotheke":
                case "turnhalle_lazarett":
                    return LootBuildingClass.MedicalPoi;
                case "altstadt_rathaus":
                case "baeckerei_sw":
                case "buergerhaus_no":
                case "grundschule":
                case "kirche_pfarrheim":
                case "postamt_ost":
                    return LootBuildingClass.RetailCivilPoi;
                case "eisenwaren_sued":
                    return LootBuildingClass.WorkshopIndustrialPoi;
                case "nordtor_wache":
                    return LootBuildingClass.SecurityMilitaryPoi;

                // Sector 03 — Klärwerk & Kleingärten
                case "vereinsheim_triage":
                    return LootBuildingClass.MedicalPoi;
                case "anglerheim":
                    return LootBuildingClass.RetailCivilPoi;
                case "duengerlager":
                case "gaertnerei":
                case "klaerwerk_labor":
                case "pumpwerk_rechen":
                case "schlammhalle":
                case "trafo_nord":
                    return LootBuildingClass.WorkshopIndustrialPoi;
                case "ostufer_bunker":
                case "schleusenhaus":
                    return LootBuildingClass.SecurityMilitaryPoi;

                // Sector 04 — St. Elisabeth Klinik & Gewerbe
                case "klinik_apotheke":
                case "klinik_hauptbau":
                case "klinik_nordfluegel":
                case "pathologie_labor":
                case "rettungswache":
                case "sanitaetshaus":
                    return LootBuildingClass.MedicalPoi;
                case "verwaltung_ost":
                    return LootBuildingClass.RetailCivilPoi;
                case "energiezentrale":
                case "gewerbe_medtech":
                case "spedition_nord":
                    return LootBuildingClass.WorkshopIndustrialPoi;

                // Sector 05 — Güterbahnhof & Sperr-Checkpoint
                case "feldlazarett":
                case "sanitaets_station_ost":
                    return LootBuildingClass.MedicalPoi;
                case "gueterabfertigung":
                    return LootBuildingClass.RetailCivilPoi;
                case "container_kranwache":
                case "lokschuppen":
                case "rangierhalle":
                case "stellwerk":
                    return LootBuildingClass.WorkshopIndustrialPoi;
                case "bahnuebergang_wache":
                case "checkpoint_kommando":
                case "munitionsdepot":
                    return LootBuildingClass.SecurityMilitaryPoi;

                // Sector 06 — Chemiepark & B54
                case "serum_labor":
                    return LootBuildingClass.MedicalPoi;
                case "lkw_waage":
                    return LootBuildingClass.RetailCivilPoi;
                case "gefahrstoff_lager":
                case "kuehlwerk_no":
                case "leitstand":
                case "reaktorhalle":
                case "tank_pumpstation":
                case "werksfeuerwehr":
                    return LootBuildingClass.WorkshopIndustrialPoi;
                case "b54_rastposten":
                case "werkstor_sued":
                    return LootBuildingClass.SecurityMilitaryPoi;
            }

            // Fallback keyword classification for Walkable_* residential archetypes & outdoor curated spots
            if (raw.Contains("outdoor") && raw.Contains("checkpoint"))
                return LootBuildingClass.OutdoorCheckpoint;
            if (raw.Contains("outdoor") && (raw.Contains("loading") || raw.Contains("construction") || raw.Contains("baustelle")))
                return LootBuildingClass.OutdoorConstructionLoading;
            if (raw.Contains("outdoor") && (raw.Contains("shed") || raw.Contains("garten") || raw.Contains("parzelle")))
                return LootBuildingClass.OutdoorGardenShed;

            if (raw.Contains("apotheke") || raw.Contains("klinik") || raw.Contains("arzt") ||
                raw.Contains("sanitaet") || raw.Contains("lazarett") || raw.Contains("triage") ||
                raw.Contains("pathologie") || raw.Contains("serum") || raw.Contains("rettungswache"))
                return LootBuildingClass.MedicalPoi;

            if (raw.Contains("wachposten") || raw.Contains("wache") || raw.Contains("munitions") ||
                raw.Contains("checkpoint") || raw.Contains("armory") || raw.Contains("bunker") ||
                raw.Contains("werkstor") || raw.Contains("rastposten"))
                return LootBuildingClass.SecurityMilitaryPoi;

            if (raw.Contains("werkstatt") || raw.Contains("halle") || raw.Contains("lager") ||
                raw.Contains("trafo") || raw.Contains("pump") || raw.Contains("reaktor") ||
                raw.Contains("leitstand") || raw.Contains("kuehlwerk") || raw.Contains("energie") ||
                raw.Contains("spedition") || raw.Contains("eisenwaren") || raw.Contains("lokschuppen") ||
                raw.Contains("stellwerk") || raw.Contains("klaerwerk") || raw.Contains("gaertnerei") ||
                raw.Contains("garagenhof") || raw.Contains("gewerbe") || raw.Contains("feuerwehr"))
                return LootBuildingClass.WorkshopIndustrialPoi;

            if (raw.Contains("nahkauf") || raw.Contains("markt") || raw.Contains("baeckerei") ||
                raw.Contains("schule") || raw.Contains("kirche") || raw.Contains("rathaus") ||
                raw.Contains("postamt") || raw.Contains("buergerhaus") || raw.Contains("verwaltung") ||
                raw.Contains("abfertigung") || raw.Contains("waage") || raw.Contains("anglerheim"))
                return LootBuildingClass.RetailCivilPoi;

            if (raw.StartsWith("walkable_") || raw.Contains("efh") || raw.Contains("reihenhaus") ||
                raw.Contains("doppelhaus") || raw.Contains("mfh") || raw.Contains("bungalow") ||
                raw.Contains("wohn") || raw.Contains("gartenhaus") || raw.Contains("schuppen") ||
                raw.Contains("garage"))
                return LootBuildingClass.Residential;

            return LootBuildingClass.RetailCivilPoi;
        }

        public static LootRoomType ClassifyRoom(string roomTypeOrLabel, LootBuildingClass buildingClass)
        {
            if (buildingClass == LootBuildingClass.OutdoorCheckpoint) return LootRoomType.OutdoorCheckpoint;
            if (buildingClass == LootBuildingClass.OutdoorConstructionLoading) return LootRoomType.OutdoorLoading;
            if (buildingClass == LootBuildingClass.OutdoorGardenShed) return LootRoomType.OutdoorShed;

            string r = (roomTypeOrLabel ?? string.Empty).Trim().ToLowerInvariant();
            if (r.Length == 0)
            {
                return DefaultRoomForBuildingClass(buildingClass);
            }

            if (r.Contains("outdoor") && r.Contains("checkpoint")) return LootRoomType.OutdoorCheckpoint;
            if (r.Contains("outdoor") && (r.Contains("loading") || r.Contains("construction"))) return LootRoomType.OutdoorLoading;
            if (r.Contains("outdoor") && (r.Contains("shed") || r.Contains("garten"))) return LootRoomType.OutdoorShed;

            // Security / Armory / Guard rooms
            if (r.Contains("armory") || r.Contains("ammo_bunker") || r.Contains("command_post") ||
                r.Contains("waffenkammer") || r.Contains("asservat"))
                return buildingClass == LootBuildingClass.SecurityMilitaryPoi ? LootRoomType.SecurityArmory : LootRoomType.StudyOffice;

            if (r.Contains("guard_room") || r.Contains("guard_airlock") || r.Contains("gatehouse") ||
                r.Contains("security_airlock") || r.Contains("roadside_post") || r.Contains("bunker_hall") ||
                r.Contains("wache"))
                return buildingClass == LootBuildingClass.SecurityMilitaryPoi ? LootRoomType.GuardPost : LootRoomType.Breakroom;

            // Pharmacy & Labs
            if (r.Contains("pharmacy_sales") || r.Contains("pharmacy_backroom") || r.Contains("apothecary") ||
                r.Contains("clinic_lab") || r.Contains("research_lab") || r.Contains("analytics_lab") ||
                r.Contains("serum") || r.Contains("med_vault") || r.Contains("rezeptur") || r.Contains("labor"))
            {
                if (buildingClass == LootBuildingClass.MedicalPoi) return LootRoomType.PharmacyLab;
                if (r.Contains("water_lab") || buildingClass == LootBuildingClass.WorkshopIndustrialPoi) return LootRoomType.TechControlRoom;
            }

            // Medical treatment rooms
            if (r.Contains("clinic_exam") || r.Contains("emergency_op") || r.Contains("operating_room") ||
                r.Contains("shock_room") || r.Contains("triage") || r.Contains("field_hospital") ||
                r.Contains("hospital_ward") || r.Contains("recovery_ward") || r.Contains("icu_ward") ||
                r.Contains("isolation_room") || r.Contains("autopsy") || r.Contains("morgue") ||
                r.Contains("sterilization") || r.Contains("xray") || r.Contains("ambulance") ||
                r.Contains("decon") || r.Contains("biohazard") || r.Contains("cleanroom") ||
                r.Contains("behandlung") || r.Contains("notaufnahme") || r.Contains("op_"))
            {
                return buildingClass == LootBuildingClass.MedicalPoi ? LootRoomType.MedicalTreatment : LootRoomType.StorageWarehouse;
            }

            // Kitchen & Pantry
            if (r.Contains("kitchen") || r.Contains("pantry") || r.Contains("küche") || r.Contains("kueche") || r.Contains("speisekammer"))
                return LootRoomType.KitchenPantry;

            // Bathroom / Washroom
            if (r.Contains("bathroom") || r.Contains("guest_wc") || r.Contains("bad") || r.Contains("dusche"))
                return LootRoomType.Bathroom;

            if (r.Contains("locker_washroom") || r.Contains("gym_locker") || r.Contains("umkleide"))
                return buildingClass == LootBuildingClass.Residential ? LootRoomType.Bathroom : LootRoomType.Breakroom;

            // Tech / Control / Radio rooms
            if (r.Contains("control_room") || r.Contains("server_room") || r.Contains("electrical_room") ||
                r.Contains("relay_room") || r.Contains("switchgear") || r.Contains("safety_control") ||
                r.Contains("signal_deck") || r.Contains("sluice_control") || r.Contains("crane_gallery") ||
                r.Contains("radio_room") || r.Contains("leitstand") || r.Contains("funk") || r.Contains("server"))
            {
                if (buildingClass == LootBuildingClass.Residential) return LootRoomType.StudyOffice;
                return LootRoomType.TechControlRoom;
            }

            // Breakroom / Lounge
            if (r.Contains("break_room") || r.Contains("living_quarter") || r.Contains("tavern_hall") ||
                r.Contains("teachers_lounge") || r.Contains("pausenraum"))
                return buildingClass == LootBuildingClass.Residential ? LootRoomType.LivingBedroomHall : LootRoomType.Breakroom;

            // Study / Office
            if (r.Contains("study_room") || r.Contains("office") || r.Contains("secretariat") ||
                r.Contains("reception") || r.Contains("büro") || r.Contains("buero") ||
                r.Contains("arbeitszimmer") || r.Contains("archiv"))
                return LootRoomType.StudyOffice;

            // Garage / Basement / Shed / Workshop bays
            if (r.Contains("garage") || r.Contains("laundry") || r.Contains("garden_shed") ||
                r.Contains("tire_alcove") || r.Contains("battery_tools") || r.Contains("oil_parts") ||
                r.Contains("tool_cage") || r.Contains("mezzanine_parts") || r.Contains("craft_workshop") ||
                r.Contains("woodshop") || r.Contains("boathouse") || r.Contains("fire_truck_bay") ||
                r.Contains("hwr") || r.Contains("keller") || r.Contains("schuppen"))
            {
                if (buildingClass == LootBuildingClass.Residential) return LootRoomType.GarageBasementShed;
                if (buildingClass == LootBuildingClass.OutdoorGardenShed) return LootRoomType.OutdoorShed;
                return LootRoomType.WorkshopIndustrial;
            }

            // Workshop / Industrial halls
            if (r.Contains("workshop") || r.Contains("boiler_hall") || r.Contains("cooling_plant") ||
                r.Contains("generator_hall") || r.Contains("hv_transformer") || r.Contains("loco_pit") ||
                r.Contains("pipe_gallery") || r.Contains("catwalk") || r.Contains("pump_hall") ||
                r.Contains("reactor_hall") || r.Contains("sludge_bay") || r.Contains("tank_pump") ||
                r.Contains("werkstatt"))
            {
                return buildingClass == LootBuildingClass.Residential ? LootRoomType.GarageBasementShed : LootRoomType.WorkshopIndustrial;
            }

            // Storage & Warehouse
            if (r.Contains("storage") || r.Contains("stockroom") || r.Contains("mail_sorting") ||
                r.Contains("freight_bay") || r.Contains("rail_loading") || r.Contains("logistics") ||
                r.Contains("loading_dock") || r.Contains("container_interior") || r.Contains("fertilizer") ||
                r.Contains("greenhouse") || r.Contains("hazmat") || r.Contains("chemical_storage") ||
                r.Contains("chem_module") || r.Contains("lager"))
            {
                return buildingClass == LootBuildingClass.Residential ? LootRoomType.GarageBasementShed : LootRoomType.StorageWarehouse;
            }

            // Retail / Sales / Classrooms
            if (r.Contains("market") || r.Contains("corner_shop") || r.Contains("bakery") ||
                r.Contains("post_counter") || r.Contains("hardware_shop") || r.Contains("cold_meat") ||
                r.Contains("classroom") || r.Contains("verkauf") || r.Contains("laden"))
            {
                return buildingClass == LootBuildingClass.WorkshopIndustrialPoi ? LootRoomType.StorageWarehouse : LootRoomType.RetailSales;
            }

            // Living / Bedroom / Hall / Civic
            if (r.Contains("living") || r.Contains("bedroom") || r.Contains("entry_hall") ||
                r.Contains("corridor") || r.Contains("stairwell") || r.Contains("barracks") ||
                r.Contains("church") || r.Contains("parish") || r.Contains("waiting_lounge") ||
                r.Contains("er_foyer") || r.Contains("civic_foyer") || r.Contains("gym_") ||
                r.Contains("school_hall") || r.Contains("council_hall") || r.Contains("observation") ||
                r.Contains("arcade") || r.Contains("sacristy") || r.Contains("flur") ||
                r.Contains("wohn") || r.Contains("schlaf"))
            {
                if (buildingClass == LootBuildingClass.Residential) return LootRoomType.LivingBedroomHall;
                if (buildingClass == LootBuildingClass.SecurityMilitaryPoi) return LootRoomType.GuardPost;
                if (buildingClass == LootBuildingClass.MedicalPoi) return LootRoomType.StorageWarehouse;
                if (buildingClass == LootBuildingClass.WorkshopIndustrialPoi) return LootRoomType.Breakroom;
                return LootRoomType.RetailSales;
            }

            return DefaultRoomForBuildingClass(buildingClass);
        }

        private static LootRoomType DefaultRoomForBuildingClass(LootBuildingClass buildingClass)
        {
            switch (buildingClass)
            {
                case LootBuildingClass.Residential: return LootRoomType.LivingBedroomHall;
                case LootBuildingClass.MedicalPoi: return LootRoomType.MedicalTreatment;
                case LootBuildingClass.RetailCivilPoi: return LootRoomType.RetailSales;
                case LootBuildingClass.WorkshopIndustrialPoi: return LootRoomType.WorkshopIndustrial;
                case LootBuildingClass.SecurityMilitaryPoi: return LootRoomType.GuardPost;
                case LootBuildingClass.OutdoorCheckpoint: return LootRoomType.OutdoorCheckpoint;
                case LootBuildingClass.OutdoorConstructionLoading: return LootRoomType.OutdoorLoading;
                case LootBuildingClass.OutdoorGardenShed: return LootRoomType.OutdoorShed;
                default: return LootRoomType.Unknown;
            }
        }

        private static string NormalizePoiId(string rawLower)
        {
            if (rawLower.StartsWith("building_")) return rawLower.Substring("building_".Length);
            if (rawLower.StartsWith("poi_")) return rawLower.Substring("poi_".Length);
            return rawLower;
        }

        private static bool ContainsOrdinalIgnoreCase(string text, string term) =>
            text.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;

        // -------------------------------------------------------------------
        // JSON Parsing (SimpleJsonCodec — zero UnityEngine / System.Text.Json)
        // -------------------------------------------------------------------

        public static LootSystemConfig FromJson(string json)
        {
            if (!TryFromJson(json, out LootSystemConfig config, out string error))
            {
                throw new FormatException(error);
            }

            return config;
        }

        public static bool TryFromJson(string json, out LootSystemConfig config, out string error)
        {
            config = null;
            error = string.Empty;

            if (!SimpleJsonCodec.TryParseObject(json, out Dictionary<string, object> root, out string parseError))
            {
                error = "Invalid loot_system JSON: " + parseError;
                return false;
            }

            int schemaVersion = SimpleJsonCodec.TryGetInt(root, "schemaVersion", out int sv) ? sv : 1;
            float activeBase = ReadFloat(root, "activeSlotBaseRateDay", 0.58f);
            float activeNight = ReadFloat(root, "activeSlotNightBonus", 0.06f);
            float bMinFactor = ReadFloat(root, "buildingDensityMinFactor", 0.52f);
            float bMaxFactor = ReadFloat(root, "buildingDensityMaxFactor", 1.48f);
            float bMinRate = ReadFloat(root, "buildingDensityMinRate", 0.25f);
            float bMaxRate = ReadFloat(root, "buildingDensityMaxRate", 0.85f);
            float emptyRes = ReadFloat(root, "emptyContainerRateResidential", 0.20f);
            float emptyPoi = ReadFloat(root, "emptyContainerRatePoi", 0.125f);
            float nightRareMult = ReadFloat(root, "nightRareWeightMultiplier", 1.30f);
            float safeChance = ReadFloat(root, "privateSafeChanceInHomeOffice", 0.04f);
            float safePistolChance = ReadFloat(root, "privateSafePistolChance", 0.10f);
            float durSmall = ReadFloat(root, "searchDurationSmallSec", 0.8f);
            float durMed = ReadFloat(root, "searchDurationMediumSec", 1.4f);
            float durLarge = ReadFloat(root, "searchDurationLargeSecuredSec", 2.0f);

            var sizeSlots = new Dictionary<LootContainerSizeClass, LootSizeSlotRange>();
            if (SimpleJsonCodec.TryGetObject(root, "sizeSlots", out Dictionary<string, object> rawSizes))
            {
                foreach (KeyValuePair<string, object> kv in rawSizes)
                {
                    if (!Enum.TryParse(kv.Key, ignoreCase: true, out LootContainerSizeClass sc))
                    {
                        error = $"Unknown sizeClass '{kv.Key}' in sizeSlots.";
                        return false;
                    }

                    if (kv.Value is Dictionary<string, object> rangeObj)
                    {
                        int minI = SimpleJsonCodec.TryGetInt(rangeObj, "minItems", out int mn) ? mn : 1;
                        int maxI = SimpleJsonCodec.TryGetInt(rangeObj, "maxItems", out int mx) ? mx : 3;
                        sizeSlots[sc] = new LootSizeSlotRange(minI, maxI);
                    }
                }
            }

            if (sizeSlots.Count == 0)
            {
                sizeSlots[LootContainerSizeClass.Small] = new LootSizeSlotRange(1, 2);
                sizeSlots[LootContainerSizeClass.Medium] = new LootSizeSlotRange(1, 3);
                sizeSlots[LootContainerSizeClass.LargeSecured] = new LootSizeSlotRange(1, 3);
            }

            var sectorOrder = ReadStringArray(root, "sectorOrder");
            if (sectorOrder.Count != 6)
            {
                error = "loot_system JSON 'sectorOrder' must contain exactly 6 sector IDs.";
                return false;
            }

            var excludedIds = ReadStringArray(root, "excludedItemIds");
            var highTierLocked = ReadStringArray(root, "highTierLockedInFootSectors");
            var rareItemIds = ReadStringArray(root, "rareItemIds");

            if (!SimpleJsonCodec.TryGetObject(root, "specialRolls", out Dictionary<string, object> rawSpecial))
            {
                error = "loot_system JSON missing 'specialRolls' object.";
                return false;
            }

            var specialRolls = new LootSpecialRollsConfig(
                ReadFloatArray6(rawSpecial, "medCoolerAntidoteChanceBySector"),
                ReadFloatArray6(rawSpecial, "medCabinetAntidoteChanceBySector"),
                ReadFloatArray6(rawSpecial, "medCartAntidoteChanceBySector"),
                ReadFloatArray6(rawSpecial, "weaponLockerFirearmChanceBySector"),
                ReadFloatArray6(rawSpecial, "weaponLockerModChanceBySector"),
                ReadFloatArray6(rawSpecial, "securitySafeFirearmChanceBySector"),
                ReadFloatArray6(rawSpecial, "securitySafeModChanceBySector"),
                ReadFloatArray6(rawSpecial, "ammoCrateModChanceBySector"));

            var containerSpecs = new Dictionary<LootContainerVisualKind, LootContainerTypeSpec>();
            if (!SimpleJsonCodec.TryGetArray(root, "containerSpecs", out List<object> rawSpecs) || rawSpecs.Count == 0)
            {
                error = "loot_system JSON missing 'containerSpecs' array.";
                return false;
            }

            for (int i = 0; i < rawSpecs.Count; i++)
            {
                if (!(rawSpecs[i] is Dictionary<string, object> obj))
                {
                    error = $"containerSpecs[{i}] is not an object.";
                    return false;
                }

                if (!SimpleJsonCodec.TryGetString(obj, "kind", out string kindStr) ||
                    !Enum.TryParse(kindStr, ignoreCase: true, out LootContainerVisualKind kind))
                {
                    error = $"Invalid containerSpecs[{i}].kind.";
                    return false;
                }

                if (!SimpleJsonCodec.TryGetString(obj, "sizeClass", out string sizeStr) ||
                    !Enum.TryParse(sizeStr, ignoreCase: true, out LootContainerSizeClass sc))
                {
                    error = $"Invalid containerSpecs[{i}].sizeClass.";
                    return false;
                }

                float fw = ReadFloat(obj, "footprintWidth", 0.8f);
                float fd = ReadFloat(obj, "footprintDepth", 0.5f);
                string label = SimpleJsonCodec.TryGetString(obj, "displayLabel", out string lbl) ? lbl : kind.ToString();
                containerSpecs[kind] = new LootContainerTypeSpec(kind, sc, fw, fd, label);
            }

            var forbiddenMasks = new Dictionary<LootBuildingClass, uint>();
            if (SimpleJsonCodec.TryGetObject(root, "forbiddenVisualKindsByBuildingClass", out Dictionary<string, object> rawForbidden))
            {
                foreach (KeyValuePair<string, object> kv in rawForbidden)
                {
                    if (!Enum.TryParse(kv.Key, ignoreCase: true, out LootBuildingClass bc))
                    {
                        error = $"Unknown buildingClass '{kv.Key}' in forbiddenVisualKindsByBuildingClass.";
                        return false;
                    }

                    uint mask = 0u;
                    if (kv.Value is List<object> arr)
                    {
                        for (int i = 0; i < arr.Count; i++)
                        {
                            if (arr[i] is string kindName &&
                                Enum.TryParse(kindName, ignoreCase: true, out LootContainerVisualKind kind))
                            {
                                mask |= LootCandidateSlotSpec.BitFor(kind);
                            }
                            else
                            {
                                error = $"Invalid visual kind in forbidden list for '{kv.Key}'.";
                                return false;
                            }
                        }
                    }

                    forbiddenMasks[bc] = mask;
                }
            }

            var roomRules = new List<LootRoomVisualRule>();
            if (!SimpleJsonCodec.TryGetArray(root, "roomVisualRules", out List<object> rawRoomRules) || rawRoomRules.Count == 0)
            {
                error = "loot_system JSON missing 'roomVisualRules' array.";
                return false;
            }

            for (int i = 0; i < rawRoomRules.Count; i++)
            {
                if (!(rawRoomRules[i] is Dictionary<string, object> obj))
                {
                    error = $"roomVisualRules[{i}] is not an object.";
                    return false;
                }

                if (!SimpleJsonCodec.TryGetString(obj, "buildingClass", out string bcStr) ||
                    !Enum.TryParse(bcStr, ignoreCase: true, out LootBuildingClass bc))
                {
                    error = $"Invalid roomVisualRules[{i}].buildingClass.";
                    return false;
                }

                if (!SimpleJsonCodec.TryGetString(obj, "roomType", out string rtStr) ||
                    !Enum.TryParse(rtStr, ignoreCase: true, out LootRoomType rt))
                {
                    error = $"Invalid roomVisualRules[{i}].roomType.";
                    return false;
                }

                var visuals = new List<LootVisualWeightEntry>();
                if (SimpleJsonCodec.TryGetArray(obj, "visuals", out List<object> rawVis))
                {
                    for (int v = 0; v < rawVis.Count; v++)
                    {
                        if (rawVis[v] is Dictionary<string, object> vObj &&
                            SimpleJsonCodec.TryGetString(vObj, "kind", out string vkStr) &&
                            Enum.TryParse(vkStr, ignoreCase: true, out LootContainerVisualKind vk))
                        {
                            visuals.Add(new LootVisualWeightEntry(vk, ReadFloat(vObj, "weight", 1f)));
                        }
                        else
                        {
                            error = $"Invalid visual entry at roomVisualRules[{i}].visuals[{v}].";
                            return false;
                        }
                    }
                }

                roomRules.Add(new LootRoomVisualRule(bc, rt, visuals));
            }

            if (!TryReadItemTableMap(root, "lootTables", out Dictionary<string, IReadOnlyList<LootItemTableEntry>> lootTables, out error))
            {
                return false;
            }

            if (!TryReadItemTableMap(root, "looseItemTables", out Dictionary<string, IReadOnlyList<LootItemTableEntry>> looseTables, out error))
            {
                return false;
            }

            config = new LootSystemConfig(
                schemaVersion,
                activeBase,
                activeNight,
                bMinFactor,
                bMaxFactor,
                bMinRate,
                bMaxRate,
                emptyRes,
                emptyPoi,
                nightRareMult,
                safeChance,
                safePistolChance,
                durSmall,
                durMed,
                durLarge,
                sizeSlots,
                sectorOrder,
                excludedIds,
                highTierLocked,
                rareItemIds,
                specialRolls,
                containerSpecs,
                forbiddenMasks,
                roomRules,
                lootTables,
                looseTables);

            return true;
        }

        private static bool TryReadItemTableMap(
            Dictionary<string, object> root,
            string key,
            out Dictionary<string, IReadOnlyList<LootItemTableEntry>> map,
            out string error)
        {
            map = new Dictionary<string, IReadOnlyList<LootItemTableEntry>>(StringComparer.Ordinal);
            error = string.Empty;

            if (!SimpleJsonCodec.TryGetObject(root, key, out Dictionary<string, object> rawMap) || rawMap.Count == 0)
            {
                error = $"loot_system JSON missing '{key}' object.";
                return false;
            }

            foreach (KeyValuePair<string, object> kv in rawMap)
            {
                if (!(kv.Value is List<object> rawArr))
                {
                    error = $"{key}.{kv.Key} must be an array.";
                    return false;
                }

                var entries = new List<LootItemTableEntry>(rawArr.Count);
                for (int i = 0; i < rawArr.Count; i++)
                {
                    if (!(rawArr[i] is Dictionary<string, object> obj) ||
                        !SimpleJsonCodec.TryGetString(obj, "itemId", out string itemId) ||
                        string.IsNullOrWhiteSpace(itemId))
                    {
                        error = $"Invalid entry at {key}.{kv.Key}[{i}].";
                        return false;
                    }

                    float weight = ReadFloat(obj, "weight", 1f);
                    int minQty = SimpleJsonCodec.TryGetInt(obj, "minQty", out int mnq) ? mnq : 1;
                    int maxQty = SimpleJsonCodec.TryGetInt(obj, "maxQty", out int mxq) ? mxq : minQty;
                    int minSec = SimpleJsonCodec.TryGetInt(obj, "minSector", out int mns) ? mns : 1;
                    int maxSec = SimpleJsonCodec.TryGetInt(obj, "maxSector", out int mxs) ? mxs : 6;
                    bool isRare = SimpleJsonCodec.TryGetBool(obj, "isRare", out bool r) && r;
                    float[] secWeights = ReadFloatArray6(obj, "sectorWeights", 1f);

                    entries.Add(new LootItemTableEntry(itemId, weight, minQty, maxQty, minSec, maxSec, isRare, secWeights));
                }

                map[kv.Key] = entries;
            }

            return true;
        }

        private static float ReadFloat(Dictionary<string, object> obj, string key, float fallback) =>
            SimpleJsonCodec.TryGetFloat(obj, key, out float v) ? v : fallback;

        private static List<string> ReadStringArray(Dictionary<string, object> obj, string key)
        {
            var result = new List<string>();
            if (SimpleJsonCodec.TryGetArray(obj, key, out List<object> arr))
            {
                for (int i = 0; i < arr.Count; i++)
                {
                    if (arr[i] is string s)
                    {
                        result.Add(s);
                    }
                }
            }

            return result;
        }

        private static float[] ReadFloatArray6(Dictionary<string, object> obj, string key, float fallback = 0f)
        {
            var result = new float[6];
            for (int i = 0; i < 6; i++) result[i] = fallback;
            if (SimpleJsonCodec.TryGetArray(obj, key, out List<object> arr))
            {
                for (int i = 0; i < 6 && i < arr.Count; i++)
                {
                    if (arr[i] is double d && !double.IsNaN(d) && !double.IsInfinity(d))
                    {
                        result[i] = (float)d;
                    }
                    else if (arr[i] is long l)
                    {
                        result[i] = l;
                    }
                }
            }

            return result;
        }

        // -------------------------------------------------------------------
        // Exact headless fallback matching Assets/_Project/Data/loot_system.json
        // -------------------------------------------------------------------

        public static LootSystemConfig Default()
        {
            var sizeSlots = new Dictionary<LootContainerSizeClass, LootSizeSlotRange>
            {
                [LootContainerSizeClass.Small] = new LootSizeSlotRange(1, 2),
                [LootContainerSizeClass.Medium] = new LootSizeSlotRange(1, 3),
                [LootContainerSizeClass.LargeSecured] = new LootSizeSlotRange(1, 3)
            };

            var sectorOrder = new[]
            {
                "sector_01_lindenstrasse",
                "sector_02_altstadt",
                "sector_03_klaerwerk",
                "sector_04_klinik",
                "sector_05_bahnhof",
                "sector_06_chemiepark"
            };

            var excluded = new[] { "key_raider_outpost" };
            var footLocked = new[] { "gun_sniper_308", "gun_dmr_sks", "mod_scope_6x", "ammo_308" };
            var rareIds = new[]
            {
                "med_antidote",
                "gun_pistol_9mm", "gun_smg_9mm", "gun_shotgun_12g", "gun_carbine_556", "gun_dmr_sks", "gun_sniper_308",
                "ammo_556", "ammo_762", "ammo_308",
                "mod_suppressor", "mod_red_dot", "mod_extended_mag", "mod_tactical_light",
                "mod_muzzle_brake", "mod_scope_3x", "mod_scope_6x", "mod_quick_mag",
                "mod_laser_sight", "mod_vertical_grip", "mod_bipod", "mod_tactical_stock"
            };

            var special = new LootSpecialRollsConfig(
                new[] { 0.050f, 0.060f, 0.072f, 0.190f, 0.088f, 0.180f },
                new[] { 0.018f, 0.022f, 0.028f, 0.070f, 0.032f, 0.065f },
                new[] { 0.017f, 0.021f, 0.026f, 0.064f, 0.029f, 0.058f },
                new[] { 0.095f, 0.115f, 0.130f, 0.150f, 0.175f, 0.180f },
                new[] { 0.220f, 0.240f, 0.260f, 0.280f, 0.305f, 0.320f },
                new[] { 0.040f, 0.048f, 0.055f, 0.065f, 0.076f, 0.080f },
                new[] { 0.150f, 0.170f, 0.190f, 0.210f, 0.228f, 0.240f },
                new[] { 0.060f, 0.070f, 0.080f, 0.085f, 0.095f, 0.100f });

            var specs = new Dictionary<LootContainerVisualKind, LootContainerTypeSpec>
            {
                [LootContainerVisualKind.CardboardBoxes] = Spec(LootContainerVisualKind.CardboardBoxes, LootContainerSizeClass.Small, 0.90f, 0.56f, "Kartonstapel"),
                [LootContainerVisualKind.FilingCabinet] = Spec(LootContainerVisualKind.FilingCabinet, LootContainerSizeClass.Medium, 0.58f, 0.72f, "Aktenschrank"),
                [LootContainerVisualKind.MedCabinet] = Spec(LootContainerVisualKind.MedCabinet, LootContainerSizeClass.Medium, 0.76f, 0.42f, "Medizinschrank"),
                [LootContainerVisualKind.MedCase] = Spec(LootContainerVisualKind.MedCase, LootContainerSizeClass.Small, 0.58f, 0.40f, "Verbandkasten"),
                [LootContainerVisualKind.MedCooler] = Spec(LootContainerVisualKind.MedCooler, LootContainerSizeClass.LargeSecured, 0.66f, 0.68f, "Medizin-Kühlschrank"),
                [LootContainerVisualKind.MedCart] = Spec(LootContainerVisualKind.MedCart, LootContainerSizeClass.Medium, 0.90f, 0.50f, "Behandlungswagen"),
                [LootContainerVisualKind.Safe] = Spec(LootContainerVisualKind.Safe, LootContainerSizeClass.LargeSecured, 0.66f, 0.64f, "Tresor"),
                [LootContainerVisualKind.AmmoCrate] = Spec(LootContainerVisualKind.AmmoCrate, LootContainerSizeClass.Small, 0.86f, 0.46f, "Munitionskiste"),
                [LootContainerVisualKind.WeaponLocker] = Spec(LootContainerVisualKind.WeaponLocker, LootContainerSizeClass.LargeSecured, 0.94f, 0.56f, "Waffenschrank"),
                [LootContainerVisualKind.Locker] = Spec(LootContainerVisualKind.Locker, LootContainerSizeClass.Medium, 0.80f, 0.68f, "Spind"),
                [LootContainerVisualKind.Wardrobe] = Spec(LootContainerVisualKind.Wardrobe, LootContainerSizeClass.LargeSecured, 1.10f, 0.76f, "Kleiderschrank"),
                [LootContainerVisualKind.Toolbox] = Spec(LootContainerVisualKind.Toolbox, LootContainerSizeClass.Medium, 0.76f, 0.48f, "Werkzeugwagen"),
                [LootContainerVisualKind.Workbench] = Spec(LootContainerVisualKind.Workbench, LootContainerSizeClass.LargeSecured, 1.24f, 0.66f, "Werkbank"),
                [LootContainerVisualKind.PartsShelf] = Spec(LootContainerVisualKind.PartsShelf, LootContainerSizeClass.LargeSecured, 1.12f, 0.48f, "Teile-Regal"),
                [LootContainerVisualKind.KitchenPantry] = Spec(LootContainerVisualKind.KitchenPantry, LootContainerSizeClass.Medium, 1.03f, 0.58f, "Vorratsschrank"),
                [LootContainerVisualKind.PalletStack] = Spec(LootContainerVisualKind.PalletStack, LootContainerSizeClass.LargeSecured, 1.20f, 0.80f, "Palettenlager"),
                [LootContainerVisualKind.ChemHazardDrum] = Spec(LootContainerVisualKind.ChemHazardDrum, LootContainerSizeClass.Medium, 0.94f, 0.66f, "Gefahrgut-Fass"),
                [LootContainerVisualKind.ServerRack] = Spec(LootContainerVisualKind.ServerRack, LootContainerSizeClass.LargeSecured, 0.72f, 0.72f, "Serverschrank"),
                [LootContainerVisualKind.ComputerDesk] = Spec(LootContainerVisualKind.ComputerDesk, LootContainerSizeClass.Medium, 1.14f, 0.62f, "PC-Arbeitsplatz"),
                [LootContainerVisualKind.ControlConsole] = Spec(LootContainerVisualKind.ControlConsole, LootContainerSizeClass.LargeSecured, 1.10f, 0.66f, "Steuerpult"),
                [LootContainerVisualKind.RadioStation] = Spec(LootContainerVisualKind.RadioStation, LootContainerSizeClass.Medium, 0.78f, 0.48f, "Funkstation"),
                [LootContainerVisualKind.Fridge] = Spec(LootContainerVisualKind.Fridge, LootContainerSizeClass.LargeSecured, 0.62f, 0.64f, "Kühlschrank"),
                [LootContainerVisualKind.Dresser] = Spec(LootContainerVisualKind.Dresser, LootContainerSizeClass.Medium, 0.95f, 0.49f, "Kommode"),
                [LootContainerVisualKind.WoodShelf] = Spec(LootContainerVisualKind.WoodShelf, LootContainerSizeClass.Medium, 1.00f, 0.38f, "Holzregal"),
                [LootContainerVisualKind.DuffelBag] = Spec(LootContainerVisualKind.DuffelBag, LootContainerSizeClass.Small, 0.68f, 0.34f, "Reisetasche")
            };

            var forbidden = new Dictionary<LootBuildingClass, uint>
            {
                [LootBuildingClass.Residential] = Mask(
                    LootContainerVisualKind.WeaponLocker, LootContainerVisualKind.AmmoCrate,
                    LootContainerVisualKind.ServerRack, LootContainerVisualKind.ControlConsole,
                    LootContainerVisualKind.MedCooler, LootContainerVisualKind.MedCart,
                    LootContainerVisualKind.ChemHazardDrum, LootContainerVisualKind.RadioStation),
                [LootBuildingClass.MedicalPoi] = Mask(
                    LootContainerVisualKind.WeaponLocker, LootContainerVisualKind.AmmoCrate,
                    LootContainerVisualKind.RadioStation),
                [LootBuildingClass.RetailCivilPoi] = Mask(
                    LootContainerVisualKind.WeaponLocker, LootContainerVisualKind.AmmoCrate,
                    LootContainerVisualKind.MedCooler, LootContainerVisualKind.MedCart,
                    LootContainerVisualKind.ChemHazardDrum, LootContainerVisualKind.RadioStation,
                    LootContainerVisualKind.ControlConsole),
                [LootBuildingClass.WorkshopIndustrialPoi] = Mask(
                    LootContainerVisualKind.WeaponLocker, LootContainerVisualKind.AmmoCrate,
                    LootContainerVisualKind.MedCooler, LootContainerVisualKind.MedCart,
                    LootContainerVisualKind.Wardrobe, LootContainerVisualKind.Dresser),
                [LootBuildingClass.SecurityMilitaryPoi] = Mask(
                    LootContainerVisualKind.KitchenPantry, LootContainerVisualKind.Fridge,
                    LootContainerVisualKind.Wardrobe, LootContainerVisualKind.Dresser,
                    LootContainerVisualKind.MedCooler, LootContainerVisualKind.MedCart,
                    LootContainerVisualKind.ChemHazardDrum),
                [LootBuildingClass.OutdoorCheckpoint] = Mask(
                    LootContainerVisualKind.CardboardBoxes, LootContainerVisualKind.FilingCabinet,
                    LootContainerVisualKind.MedCabinet, LootContainerVisualKind.MedCooler,
                    LootContainerVisualKind.MedCart, LootContainerVisualKind.Wardrobe,
                    LootContainerVisualKind.Toolbox, LootContainerVisualKind.Workbench,
                    LootContainerVisualKind.PartsShelf, LootContainerVisualKind.KitchenPantry,
                    LootContainerVisualKind.PalletStack, LootContainerVisualKind.ChemHazardDrum,
                    LootContainerVisualKind.ServerRack, LootContainerVisualKind.ComputerDesk,
                    LootContainerVisualKind.ControlConsole, LootContainerVisualKind.Fridge,
                    LootContainerVisualKind.Dresser, LootContainerVisualKind.WoodShelf),
                [LootBuildingClass.OutdoorConstructionLoading] = Mask(
                    LootContainerVisualKind.FilingCabinet, LootContainerVisualKind.MedCabinet,
                    LootContainerVisualKind.MedCase, LootContainerVisualKind.MedCooler,
                    LootContainerVisualKind.MedCart, LootContainerVisualKind.Safe,
                    LootContainerVisualKind.AmmoCrate, LootContainerVisualKind.WeaponLocker,
                    LootContainerVisualKind.Locker, LootContainerVisualKind.Wardrobe,
                    LootContainerVisualKind.Workbench, LootContainerVisualKind.KitchenPantry,
                    LootContainerVisualKind.ServerRack, LootContainerVisualKind.ComputerDesk,
                    LootContainerVisualKind.ControlConsole, LootContainerVisualKind.RadioStation,
                    LootContainerVisualKind.Fridge, LootContainerVisualKind.Dresser,
                    LootContainerVisualKind.WoodShelf, LootContainerVisualKind.DuffelBag),
                [LootBuildingClass.OutdoorGardenShed] = Mask(
                    LootContainerVisualKind.FilingCabinet, LootContainerVisualKind.MedCabinet,
                    LootContainerVisualKind.MedCase, LootContainerVisualKind.MedCooler,
                    LootContainerVisualKind.MedCart, LootContainerVisualKind.Safe,
                    LootContainerVisualKind.AmmoCrate, LootContainerVisualKind.WeaponLocker,
                    LootContainerVisualKind.Locker, LootContainerVisualKind.Wardrobe,
                    LootContainerVisualKind.Workbench, LootContainerVisualKind.PartsShelf,
                    LootContainerVisualKind.KitchenPantry, LootContainerVisualKind.PalletStack,
                    LootContainerVisualKind.ChemHazardDrum, LootContainerVisualKind.ServerRack,
                    LootContainerVisualKind.ComputerDesk, LootContainerVisualKind.ControlConsole,
                    LootContainerVisualKind.RadioStation, LootContainerVisualKind.Fridge,
                    LootContainerVisualKind.Dresser)
            };

            var roomRules = new List<LootRoomVisualRule>
            {
                Rule(LootBuildingClass.Residential, LootRoomType.KitchenPantry,
                    Vw(LootContainerVisualKind.KitchenPantry, 34), Vw(LootContainerVisualKind.Fridge, 32),
                    Vw(LootContainerVisualKind.WoodShelf, 20), Vw(LootContainerVisualKind.CardboardBoxes, 14)),
                Rule(LootBuildingClass.Residential, LootRoomType.LivingBedroomHall,
                    Vw(LootContainerVisualKind.Dresser, 28), Vw(LootContainerVisualKind.Wardrobe, 26),
                    Vw(LootContainerVisualKind.WoodShelf, 20), Vw(LootContainerVisualKind.CardboardBoxes, 14),
                    Vw(LootContainerVisualKind.DuffelBag, 12)),
                Rule(LootBuildingClass.Residential, LootRoomType.Bathroom,
                    Vw(LootContainerVisualKind.MedCabinet, 62), Vw(LootContainerVisualKind.MedCase, 38)),
                Rule(LootBuildingClass.Residential, LootRoomType.StudyOffice,
                    Vw(LootContainerVisualKind.FilingCabinet, 34), Vw(LootContainerVisualKind.ComputerDesk, 38),
                    Vw(LootContainerVisualKind.WoodShelf, 28)),
                Rule(LootBuildingClass.Residential, LootRoomType.GarageBasementShed,
                    Vw(LootContainerVisualKind.Toolbox, 28), Vw(LootContainerVisualKind.PartsShelf, 24),
                    Vw(LootContainerVisualKind.CardboardBoxes, 22), Vw(LootContainerVisualKind.WoodShelf, 14),
                    Vw(LootContainerVisualKind.DuffelBag, 12)),

                Rule(LootBuildingClass.MedicalPoi, LootRoomType.MedicalTreatment,
                    Vw(LootContainerVisualKind.MedCabinet, 30), Vw(LootContainerVisualKind.MedCase, 24),
                    Vw(LootContainerVisualKind.MedCooler, 22), Vw(LootContainerVisualKind.MedCart, 24)),
                Rule(LootBuildingClass.MedicalPoi, LootRoomType.PharmacyLab,
                    Vw(LootContainerVisualKind.MedCabinet, 30), Vw(LootContainerVisualKind.MedCooler, 32),
                    Vw(LootContainerVisualKind.MedCart, 20), Vw(LootContainerVisualKind.MedCase, 18)),
                Rule(LootBuildingClass.MedicalPoi, LootRoomType.StudyOffice,
                    Vw(LootContainerVisualKind.FilingCabinet, 36), Vw(LootContainerVisualKind.ComputerDesk, 38),
                    Vw(LootContainerVisualKind.CardboardBoxes, 16), Vw(LootContainerVisualKind.Fridge, 10)),
                Rule(LootBuildingClass.MedicalPoi, LootRoomType.StorageWarehouse,
                    Vw(LootContainerVisualKind.CardboardBoxes, 34), Vw(LootContainerVisualKind.MedCase, 24),
                    Vw(LootContainerVisualKind.MedCabinet, 20), Vw(LootContainerVisualKind.FilingCabinet, 12),
                    Vw(LootContainerVisualKind.Fridge, 10)),
                Rule(LootBuildingClass.MedicalPoi, LootRoomType.Breakroom,
                    Vw(LootContainerVisualKind.Fridge, 36), Vw(LootContainerVisualKind.KitchenPantry, 26),
                    Vw(LootContainerVisualKind.Locker, 20), Vw(LootContainerVisualKind.CardboardBoxes, 18)),

                Rule(LootBuildingClass.RetailCivilPoi, LootRoomType.RetailSales,
                    Vw(LootContainerVisualKind.WoodShelf, 28), Vw(LootContainerVisualKind.KitchenPantry, 24),
                    Vw(LootContainerVisualKind.Fridge, 22), Vw(LootContainerVisualKind.CardboardBoxes, 26)),
                Rule(LootBuildingClass.RetailCivilPoi, LootRoomType.StorageWarehouse,
                    Vw(LootContainerVisualKind.PalletStack, 30), Vw(LootContainerVisualKind.CardboardBoxes, 32),
                    Vw(LootContainerVisualKind.WoodShelf, 22), Vw(LootContainerVisualKind.KitchenPantry, 16)),
                Rule(LootBuildingClass.RetailCivilPoi, LootRoomType.StudyOffice,
                    Vw(LootContainerVisualKind.FilingCabinet, 36), Vw(LootContainerVisualKind.ComputerDesk, 36),
                    Vw(LootContainerVisualKind.CardboardBoxes, 16), Vw(LootContainerVisualKind.Locker, 12)),
                Rule(LootBuildingClass.RetailCivilPoi, LootRoomType.KitchenPantry,
                    Vw(LootContainerVisualKind.KitchenPantry, 38), Vw(LootContainerVisualKind.Fridge, 34),
                    Vw(LootContainerVisualKind.WoodShelf, 16), Vw(LootContainerVisualKind.CardboardBoxes, 12)),
                Rule(LootBuildingClass.RetailCivilPoi, LootRoomType.Breakroom,
                    Vw(LootContainerVisualKind.Fridge, 30), Vw(LootContainerVisualKind.KitchenPantry, 26),
                    Vw(LootContainerVisualKind.Locker, 26), Vw(LootContainerVisualKind.CardboardBoxes, 18)),
                Rule(LootBuildingClass.RetailCivilPoi, LootRoomType.Bathroom,
                    Vw(LootContainerVisualKind.MedCabinet, 55), Vw(LootContainerVisualKind.MedCase, 45)),

                Rule(LootBuildingClass.WorkshopIndustrialPoi, LootRoomType.WorkshopIndustrial,
                    Vw(LootContainerVisualKind.Toolbox, 24), Vw(LootContainerVisualKind.Workbench, 22),
                    Vw(LootContainerVisualKind.PartsShelf, 24), Vw(LootContainerVisualKind.PalletStack, 14),
                    Vw(LootContainerVisualKind.ChemHazardDrum, 16)),
                Rule(LootBuildingClass.WorkshopIndustrialPoi, LootRoomType.StorageWarehouse,
                    Vw(LootContainerVisualKind.PalletStack, 28), Vw(LootContainerVisualKind.PartsShelf, 24),
                    Vw(LootContainerVisualKind.ChemHazardDrum, 20), Vw(LootContainerVisualKind.CardboardBoxes, 16),
                    Vw(LootContainerVisualKind.Toolbox, 12)),
                Rule(LootBuildingClass.WorkshopIndustrialPoi, LootRoomType.TechControlRoom,
                    Vw(LootContainerVisualKind.ServerRack, 34), Vw(LootContainerVisualKind.ControlConsole, 34),
                    Vw(LootContainerVisualKind.ComputerDesk, 20), Vw(LootContainerVisualKind.Toolbox, 12)),
                Rule(LootBuildingClass.WorkshopIndustrialPoi, LootRoomType.Breakroom,
                    Vw(LootContainerVisualKind.Fridge, 34), Vw(LootContainerVisualKind.Locker, 40),
                    Vw(LootContainerVisualKind.KitchenPantry, 14), Vw(LootContainerVisualKind.CardboardBoxes, 12)),
                Rule(LootBuildingClass.WorkshopIndustrialPoi, LootRoomType.StudyOffice,
                    Vw(LootContainerVisualKind.FilingCabinet, 34), Vw(LootContainerVisualKind.ComputerDesk, 38),
                    Vw(LootContainerVisualKind.Locker, 16), Vw(LootContainerVisualKind.CardboardBoxes, 12)),

                Rule(LootBuildingClass.SecurityMilitaryPoi, LootRoomType.SecurityArmory,
                    Vw(LootContainerVisualKind.WeaponLocker, 34), Vw(LootContainerVisualKind.AmmoCrate, 30),
                    Vw(LootContainerVisualKind.Safe, 14), Vw(LootContainerVisualKind.Locker, 12),
                    Vw(LootContainerVisualKind.DuffelBag, 10)),
                Rule(LootBuildingClass.SecurityMilitaryPoi, LootRoomType.GuardPost,
                    Vw(LootContainerVisualKind.Locker, 24), Vw(LootContainerVisualKind.RadioStation, 16),
                    Vw(LootContainerVisualKind.AmmoCrate, 22), Vw(LootContainerVisualKind.WeaponLocker, 16),
                    Vw(LootContainerVisualKind.Safe, 10), Vw(LootContainerVisualKind.MedCase, 6),
                    Vw(LootContainerVisualKind.DuffelBag, 6)),
                Rule(LootBuildingClass.SecurityMilitaryPoi, LootRoomType.TechControlRoom,
                    Vw(LootContainerVisualKind.RadioStation, 42), Vw(LootContainerVisualKind.Locker, 22),
                    Vw(LootContainerVisualKind.Safe, 14), Vw(LootContainerVisualKind.AmmoCrate, 12),
                    Vw(LootContainerVisualKind.DuffelBag, 10)),

                Rule(LootBuildingClass.OutdoorCheckpoint, LootRoomType.OutdoorCheckpoint,
                    Vw(LootContainerVisualKind.AmmoCrate, 30), Vw(LootContainerVisualKind.WeaponLocker, 16),
                    Vw(LootContainerVisualKind.RadioStation, 14), Vw(LootContainerVisualKind.Locker, 14),
                    Vw(LootContainerVisualKind.Safe, 8), Vw(LootContainerVisualKind.MedCase, 9),
                    Vw(LootContainerVisualKind.DuffelBag, 9)),
                Rule(LootBuildingClass.OutdoorConstructionLoading, LootRoomType.OutdoorLoading,
                    Vw(LootContainerVisualKind.Toolbox, 24), Vw(LootContainerVisualKind.PalletStack, 22),
                    Vw(LootContainerVisualKind.PartsShelf, 20), Vw(LootContainerVisualKind.CardboardBoxes, 18),
                    Vw(LootContainerVisualKind.ChemHazardDrum, 16)),
                Rule(LootBuildingClass.OutdoorGardenShed, LootRoomType.OutdoorShed,
                    Vw(LootContainerVisualKind.Toolbox, 28), Vw(LootContainerVisualKind.WoodShelf, 26),
                    Vw(LootContainerVisualKind.CardboardBoxes, 26), Vw(LootContainerVisualKind.DuffelBag, 20))
            };

            var lootTables = new Dictionary<string, IReadOnlyList<LootItemTableEntry>>(StringComparer.Ordinal)
            {
                ["res_kitchen"] = new LootItemTableEntry[]
                {
                    E("loot_canned_food", 40, 1, 2),
                    E("loot_water_bottle", 40, 1, 2),
                    E("med_bandage", 10, 1, 1),
                    E("loot_scrap_metal", 6, 1, 2),
                    E("melee_combat_knife", 4, 1, 1)
                },
                ["res_living"] = new LootItemTableEntry[]
                {
                    E("loot_canned_food", 26, 1, 2),
                    E("loot_water_bottle", 26, 1, 2),
                    E("med_bandage", 18, 1, 2),
                    E("loot_scrap_metal", 14, 1, 2),
                    E("loot_electronics", 6, 1, 1, 1, 6, false, 1f, 1.2f, 1f, 1f, 1f, 1.1f),
                    E("loot_med_kit", 4, 1, 1, 1, 6, false, 1f, 1.1f, 1f, 1.2f, 1f, 1f),
                    E("melee_baseball_bat", 3, 1, 1),
                    E("melee_combat_knife", 3, 1, 1)
                },
                ["res_bath"] = new LootItemTableEntry[]
                {
                    E("med_bandage", 62, 1, 2),
                    E("loot_med_kit", 18, 1, 1, 1, 6, false, 1f, 1.1f, 1.1f, 1.3f, 1f, 1.1f),
                    E("loot_water_bottle", 12, 1, 1),
                    E("loot_scrap_metal", 8, 1, 1)
                },
                ["res_office"] = new LootItemTableEntry[]
                {
                    E("loot_electronics", 30, 1, 1, 1, 6, false, 1f, 1.4f, 1.1f, 1.2f, 1.2f, 1.4f),
                    E("loot_scrap_metal", 20, 1, 2),
                    E("loot_canned_food", 18, 1, 1),
                    E("loot_water_bottle", 18, 1, 1),
                    E("med_bandage", 10, 1, 1),
                    E("loot_med_kit", 4, 1, 1, 1, 6, false, 1f, 1f, 1f, 1.2f, 1f, 1f)
                },
                ["res_private_safe"] = new LootItemTableEntry[]
                {
                    E("loot_electronics", 34, 1, 2, 1, 6, false, 1f, 1.3f, 1.1f, 1.2f, 1.2f, 1.4f),
                    E("loot_med_kit", 22, 1, 1, 1, 6, false, 1f, 1.1f, 1f, 1.2f, 1f, 1f),
                    E("med_bandage", 18, 1, 2),
                    E("loot_canned_food", 10, 1, 2),
                    E("loot_water_bottle", 10, 1, 2),
                    E("loot_scrap_metal", 6, 1, 2)
                },
                ["res_garage"] = new LootItemTableEntry[]
                {
                    E("loot_scrap_metal", 28, 1, 3, 1, 6, false, 1f, 1f, 1.4f, 1f, 1f, 1f),
                    E("loot_vehicle_parts", 9, 1, 1, 1, 6, false, 0.9f, 1f, 1.8f, 1.1f, 1.1f, 1.3f),
                    E("loot_fuel_canister", 8, 1, 1, 1, 6, false, 0.9f, 1f, 1.8f, 1.1f, 1.1f, 1.3f),
                    E("loot_canned_food", 14, 1, 1),
                    E("loot_water_bottle", 13, 1, 1),
                    E("med_bandage", 8, 1, 1),
                    E("loot_electronics", 4, 1, 1, 1, 6, false, 1f, 1.2f, 1f, 1f, 1f, 1.2f),
                    E("melee_crowbar", 5, 1, 1, 1, 6, false, 1f, 1f, 1.2f, 1f, 1f, 1f),
                    E("melee_pipe_wrench", 4, 1, 1, 1, 6, false, 1f, 1f, 1.2f, 1f, 1f, 1f),
                    E("melee_baseball_bat", 4, 1, 1),
                    E("melee_combat_knife", 3, 1, 1)
                },
                ["med_core"] = new LootItemTableEntry[]
                {
                    E("med_bandage", 42, 1, 2),
                    E("loot_med_kit", 26, 1, 2, 1, 6, false, 1f, 1.1f, 1.1f, 1.4f, 1.1f, 1.2f),
                    E("loot_med_supplies", 28, 1, 2, 1, 6, false, 0.9f, 1f, 1.3f, 1.5f, 1.1f, 1.6f),
                    E("loot_water_bottle", 4, 1, 1)
                },
                ["med_office"] = new LootItemTableEntry[]
                {
                    E("loot_electronics", 32, 1, 1, 1, 6, false, 1f, 1.2f, 1.1f, 1.4f, 1.1f, 1.5f),
                    E("loot_med_supplies", 20, 1, 2, 1, 6, false, 0.9f, 1f, 1.2f, 1.4f, 1f, 1.5f),
                    E("med_bandage", 20, 1, 2),
                    E("loot_water_bottle", 14, 1, 1),
                    E("loot_canned_food", 14, 1, 1)
                },
                ["retail_general"] = new LootItemTableEntry[]
                {
                    E("loot_canned_food", 32, 1, 2, 1, 6, false, 1f, 1.1f, 1f, 1f, 1f, 1f),
                    E("loot_water_bottle", 32, 1, 2, 1, 6, false, 1f, 1.1f, 1f, 1f, 1f, 1f),
                    E("med_bandage", 14, 1, 2),
                    E("loot_scrap_metal", 10, 1, 2, 1, 6, false, 1f, 1f, 1.1f, 1f, 1f, 1f),
                    E("loot_electronics", 8, 1, 1, 1, 6, false, 1f, 1.3f, 1f, 1f, 1f, 1.2f),
                    E("loot_med_kit", 4, 1, 1, 1, 6, false, 1f, 1f, 1f, 1.2f, 1f, 1f)
                },
                ["workshop_general"] = new LootItemTableEntry[]
                {
                    E("loot_scrap_metal", 26, 1, 3, 1, 6, false, 1f, 1.1f, 1.5f, 1f, 1f, 1.1f),
                    E("loot_vehicle_parts", 15, 1, 1, 1, 6, false, 0.9f, 1f, 1.8f, 1.1f, 1.1f, 1.4f),
                    E("loot_fuel_canister", 14, 1, 1, 1, 6, false, 0.9f, 1f, 1.8f, 1.1f, 1.1f, 1.5f),
                    E("loot_electronics", 14, 1, 2, 1, 6, false, 0.9f, 1.3f, 1.1f, 1.2f, 1.1f, 1.5f),
                    E("loot_med_supplies", 8, 1, 2, 1, 6, false, 0.8f, 0.9f, 1.5f, 1.2f, 1f, 1.5f),
                    E("melee_crowbar", 6, 1, 1, 1, 6, false, 1f, 1f, 1.2f, 1f, 1f, 1f),
                    E("melee_pipe_wrench", 5, 1, 1, 1, 6, false, 1f, 1.1f, 1.2f, 1f, 1f, 1f),
                    E("melee_machete", 3.5f, 1, 1, 1, 6, false, 0.9f, 1f, 1.2f, 1f, 1f, 1.1f),
                    E("melee_fire_axe", 3.5f, 1, 1, 1, 6, false, 0.9f, 1f, 1.2f, 1f, 1f, 1.1f),
                    E("melee_sledgehammer", 2.5f, 1, 1, 1, 6, false, 0.8f, 1f, 1.3f, 1.1f, 1.1f, 1.2f),
                    E("med_bandage", 2.5f, 1, 1)
                },
                ["workshop_tech"] = new LootItemTableEntry[]
                {
                    E("loot_electronics", 44, 1, 2, 1, 6, false, 1f, 1.3f, 1.2f, 1.3f, 1.2f, 1.6f),
                    E("loot_scrap_metal", 22, 1, 3, 1, 6, false, 1f, 1f, 1.3f, 1f, 1f, 1.1f),
                    E("loot_vehicle_parts", 14, 1, 1, 1, 6, false, 0.9f, 1f, 1.6f, 1f, 1f, 1.3f),
                    E("loot_med_supplies", 10, 1, 2, 1, 6, false, 0.8f, 0.9f, 1.4f, 1.2f, 1f, 1.5f),
                    E("loot_fuel_canister", 6, 1, 1, 1, 6, false, 0.8f, 0.9f, 1.5f, 1f, 1f, 1.4f),
                    E("melee_pipe_wrench", 4, 1, 1, 1, 6, false, 1f, 1f, 1.1f, 1f, 1f, 1f)
                },
                ["sec_firearms"] = new LootItemTableEntry[]
                {
                    E("gun_pistol_9mm", 34, 1, 1, 1, 6, true, 1.4f, 1.2f, 1f, 1f, 0.9f, 0.9f),
                    E("gun_shotgun_12g", 25, 1, 1, 1, 6, true, 1f, 1.1f, 1.1f, 1f, 1.1f, 1f),
                    E("gun_smg_9mm", 24, 1, 1, 2, 6, true, 0f, 1f, 1.1f, 1.1f, 1.2f, 1.1f),
                    E("gun_carbine_556", 10, 1, 1, 3, 6, true, 0f, 0f, 0.9f, 1f, 1.5f, 1.4f),
                    E("gun_dmr_sks", 5, 1, 1, 4, 6, true, 0f, 0f, 0f, 0.9f, 1.5f, 1.4f),
                    E("gun_sniper_308", 2.5f, 1, 1, 4, 6, true, 0f, 0f, 0f, 0.8f, 1.6f, 1.5f)
                },
                ["sec_ammo"] = new LootItemTableEntry[]
                {
                    E("ammo_9mm", 38, 6, 14, 1, 6, false, 1.3f, 1.2f, 1f, 1f, 1f, 1f),
                    E("ammo_12g", 24, 4, 8, 1, 6, false, 1.1f, 1.1f, 1f, 1f, 1.1f, 1f),
                    E("ammo_556", 18, 6, 14, 3, 6, true, 0f, 0f, 1f, 1.1f, 1.6f, 1.4f),
                    E("ammo_762", 14, 6, 12, 3, 6, true, 0f, 0f, 0.9f, 1f, 1.5f, 1.3f),
                    E("ammo_308", 6, 4, 8, 4, 6, true, 0f, 0f, 0f, 0.8f, 1.5f, 1.3f)
                },
                ["sec_mods"] = new LootItemTableEntry[]
                {
                    E("mod_tactical_light", 16, 1, 1, 1, 6, true, 1.2f, 1.1f, 1f, 1f, 1f, 1f),
                    E("mod_red_dot", 14, 1, 1, 1, 6, true, 1.1f, 1.1f, 1f, 1f, 1.1f, 1f),
                    E("mod_quick_mag", 14, 1, 1, 1, 6, true, 1.1f, 1.1f, 1f, 1f, 1f, 1f),
                    E("mod_extended_mag", 12, 1, 1, 2, 6, true, 0f, 1f, 1f, 1f, 1.2f, 1.1f),
                    E("mod_muzzle_brake", 10, 1, 1, 2, 6, true, 0f, 1f, 1f, 1f, 1.1f, 1.1f),
                    E("mod_vertical_grip", 10, 1, 1, 2, 6, true, 0f, 1f, 1f, 1f, 1.2f, 1.1f),
                    E("mod_laser_sight", 10, 1, 1, 2, 6, true, 0f, 1f, 1f, 1f, 1.2f, 1.1f),
                    E("mod_suppressor", 8, 1, 1, 3, 6, true, 0f, 0f, 1f, 1.1f, 1.4f, 1.3f),
                    E("mod_tactical_stock", 8, 1, 1, 3, 6, true, 0f, 0f, 1f, 1f, 1.3f, 1.2f),
                    E("mod_scope_3x", 8, 1, 1, 4, 6, true, 0f, 0f, 0f, 1f, 1.4f, 1.2f),
                    E("mod_bipod", 7, 1, 1, 4, 6, true, 0f, 0f, 0f, 0.9f, 1.4f, 1.2f),
                    E("mod_scope_6x", 5, 1, 1, 4, 6, true, 0f, 0f, 0f, 0.8f, 1.5f, 1.3f)
                },
                ["sec_mods_small"] = new LootItemTableEntry[]
                {
                    E("mod_quick_mag", 36, 1, 1, 1, 6, true, 1f, 1f, 1f, 1f, 1.1f, 1.1f),
                    E("mod_tactical_light", 36, 1, 1, 1, 6, true, 1f, 1f, 1f, 1f, 1.1f, 1.1f),
                    E("mod_extended_mag", 28, 1, 1, 2, 6, true, 0f, 1f, 1f, 1.1f, 1.2f, 1.2f)
                },
                ["sec_support"] = new LootItemTableEntry[]
                {
                    E("ammo_9mm", 30, 6, 12, 1, 6, false, 1.2f, 1.1f, 1f, 1f, 1f, 1f),
                    E("ammo_12g", 18, 4, 8, 1, 6, false, 1f, 1f, 1f, 1f, 1.1f, 1f),
                    E("ammo_556", 14, 6, 12, 3, 6, true, 0f, 0f, 1f, 1.1f, 1.5f, 1.4f),
                    E("ammo_762", 10, 6, 10, 3, 6, true, 0f, 0f, 0.9f, 1f, 1.4f, 1.3f),
                    E("ammo_308", 5, 4, 6, 4, 6, true, 0f, 0f, 0f, 0.8f, 1.4f, 1.2f),
                    E("melee_police_baton", 10, 1, 1),
                    E("loot_electronics", 8, 1, 1, 1, 6, false, 1f, 1.1f, 1f, 1f, 1.2f, 1.4f),
                    E("med_bandage", 8, 1, 2),
                    E("loot_med_kit", 6, 1, 1)
                },
                ["sec_safe_filler"] = new LootItemTableEntry[]
                {
                    E("ammo_9mm", 34, 8, 16, 1, 6, false, 1.2f, 1.1f, 1f, 1f, 1f, 1f),
                    E("ammo_12g", 18, 4, 8),
                    E("ammo_556", 14, 6, 14, 3, 6, true, 0f, 0f, 1f, 1.1f, 1.5f, 1.4f),
                    E("ammo_762", 10, 6, 12, 3, 6, true, 0f, 0f, 0.9f, 1f, 1.4f, 1.3f),
                    E("ammo_308", 5, 4, 8, 4, 6, true, 0f, 0f, 0f, 0.8f, 1.4f, 1.2f),
                    E("loot_electronics", 16, 1, 2, 1, 6, false, 1f, 1.2f, 1f, 1.1f, 1.2f, 1.5f),
                    E("loot_med_kit", 10, 1, 1),
                    E("med_bandage", 8, 1, 2)
                },
                ["outdoor_construction"] = new LootItemTableEntry[]
                {
                    E("loot_scrap_metal", 28, 1, 3, 1, 6, false, 1f, 1f, 1.4f, 1f, 1f, 1.1f),
                    E("loot_vehicle_parts", 16, 1, 1, 1, 6, false, 0.9f, 1f, 1.7f, 1.1f, 1.1f, 1.3f),
                    E("loot_fuel_canister", 16, 1, 1, 1, 6, false, 0.9f, 1f, 1.7f, 1.1f, 1.1f, 1.4f),
                    E("loot_electronics", 10, 1, 1, 1, 6, false, 0.9f, 1.2f, 1.1f, 1.1f, 1.1f, 1.4f),
                    E("loot_med_supplies", 6, 1, 1, 1, 6, false, 0.8f, 0.9f, 1.4f, 1.1f, 1f, 1.4f),
                    E("melee_crowbar", 6, 1, 1, 1, 6, false, 1f, 1f, 1.1f, 1f, 1f, 1f),
                    E("melee_pipe_wrench", 5, 1, 1, 1, 6, false, 1f, 1f, 1.1f, 1f, 1f, 1f),
                    E("melee_fire_axe", 4, 1, 1, 1, 6, false, 0.9f, 1f, 1.2f, 1f, 1f, 1f),
                    E("melee_sledgehammer", 3, 1, 1, 1, 6, false, 0.8f, 1f, 1.2f, 1.1f, 1.1f, 1.2f),
                    E("melee_machete", 3, 1, 1, 1, 6, false, 0.9f, 1f, 1.1f, 1f, 1f, 1.1f),
                    E("med_bandage", 3, 1, 1)
                }
            };

            var looseTables = new Dictionary<string, IReadOnlyList<LootItemTableEntry>>(StringComparer.Ordinal)
            {
                ["res_floor"] = new LootItemTableEntry[]
                {
                    E("loot_canned_food", 26, 1, 2),
                    E("loot_water_bottle", 26, 1, 2),
                    E("med_bandage", 15, 1, 2),
                    E("loot_scrap_metal", 15, 1, 2, 1, 6, false, 1f, 1f, 1.2f, 1f, 1f, 1f),
                    E("loot_electronics", 5, 1, 1, 1, 6, false, 1f, 1.2f, 1f, 1f, 1f, 1.2f),
                    E("loot_med_kit", 4, 1, 1, 1, 6, false, 1f, 1f, 1f, 1.2f, 1f, 1f),
                    E("melee_crowbar", 3, 1, 1),
                    E("melee_baseball_bat", 3, 1, 1),
                    E("melee_combat_knife", 3, 1, 1)
                },
                ["res_counter"] = new LootItemTableEntry[]
                {
                    E("loot_canned_food", 26, 1, 2),
                    E("loot_water_bottle", 26, 1, 2),
                    E("med_bandage", 22, 1, 2),
                    E("loot_scrap_metal", 10, 1, 2),
                    E("loot_electronics", 6, 1, 1, 1, 6, false, 1f, 1.2f, 1f, 1f, 1f, 1.1f),
                    E("loot_med_kit", 6, 1, 1, 1, 6, false, 1f, 1f, 1f, 1.2f, 1f, 1f),
                    E("melee_combat_knife", 4, 1, 1)
                },
                ["res_garage"] = new LootItemTableEntry[]
                {
                    E("loot_scrap_metal", 26, 1, 3, 1, 6, false, 1f, 1f, 1.4f, 1f, 1f, 1f),
                    E("loot_vehicle_parts", 12, 1, 1, 1, 6, false, 0.9f, 1f, 1.8f, 1.1f, 1.1f, 1.3f),
                    E("loot_fuel_canister", 12, 1, 1, 1, 6, false, 0.9f, 1f, 1.8f, 1.1f, 1.1f, 1.3f),
                    E("loot_canned_food", 12, 1, 1),
                    E("loot_water_bottle", 12, 1, 1),
                    E("med_bandage", 8, 1, 1),
                    E("loot_electronics", 4, 1, 1, 1, 6, false, 1f, 1.2f, 1f, 1f, 1f, 1.2f),
                    E("melee_crowbar", 5, 1, 1, 1, 6, false, 1f, 1f, 1.2f, 1f, 1f, 1f),
                    E("melee_pipe_wrench", 4, 1, 1, 1, 6, false, 1f, 1f, 1.2f, 1f, 1f, 1f),
                    E("melee_baseball_bat", 3, 1, 1),
                    E("melee_combat_knife", 2, 1, 1)
                },
                ["poi_medical"] = new LootItemTableEntry[]
                {
                    E("med_bandage", 40, 1, 2),
                    E("loot_med_kit", 24, 1, 1, 1, 6, false, 1f, 1.1f, 1.1f, 1.4f, 1.1f, 1.2f),
                    E("loot_med_supplies", 26, 1, 2, 1, 6, false, 0.9f, 1f, 1.3f, 1.5f, 1.1f, 1.5f),
                    E("loot_water_bottle", 6, 1, 1),
                    E("loot_electronics", 4, 1, 1, 1, 6, false, 1f, 1.1f, 1f, 1.3f, 1f, 1.4f)
                },
                ["poi_retail"] = new LootItemTableEntry[]
                {
                    E("loot_canned_food", 32, 1, 2, 1, 6, false, 1f, 1.1f, 1f, 1f, 1f, 1f),
                    E("loot_water_bottle", 32, 1, 2, 1, 6, false, 1f, 1.1f, 1f, 1f, 1f, 1f),
                    E("med_bandage", 14, 1, 2),
                    E("loot_scrap_metal", 10, 1, 2),
                    E("loot_electronics", 8, 1, 1, 1, 6, false, 1f, 1.3f, 1f, 1f, 1f, 1.2f),
                    E("loot_med_kit", 4, 1, 1, 1, 6, false, 1f, 1f, 1f, 1.2f, 1f, 1f)
                },
                ["poi_workshop"] = new LootItemTableEntry[]
                {
                    E("loot_scrap_metal", 26, 1, 3, 1, 6, false, 1f, 1f, 1.4f, 1f, 1f, 1.1f),
                    E("loot_vehicle_parts", 15, 1, 1, 1, 6, false, 0.9f, 1f, 1.8f, 1.1f, 1.1f, 1.4f),
                    E("loot_fuel_canister", 15, 1, 1, 1, 6, false, 0.9f, 1f, 1.8f, 1.1f, 1.1f, 1.5f),
                    E("loot_electronics", 14, 1, 1, 1, 6, false, 0.9f, 1.3f, 1.1f, 1.2f, 1.1f, 1.5f),
                    E("loot_med_supplies", 7, 1, 2, 1, 6, false, 0.8f, 0.9f, 1.4f, 1.2f, 1f, 1.5f),
                    E("melee_crowbar", 6, 1, 1, 1, 6, false, 1f, 1f, 1.1f, 1f, 1f, 1f),
                    E("melee_pipe_wrench", 5, 1, 1, 1, 6, false, 1f, 1f, 1.1f, 1f, 1f, 1f),
                    E("melee_machete", 3, 1, 1, 1, 6, false, 0.9f, 1f, 1.1f, 1f, 1f, 1.1f),
                    E("melee_fire_axe", 3, 1, 1, 1, 6, false, 0.9f, 1f, 1.1f, 1f, 1f, 1.1f),
                    E("melee_sledgehammer", 3, 1, 1, 1, 6, false, 0.8f, 1f, 1.2f, 1.1f, 1.1f, 1.2f),
                    E("med_bandage", 3, 1, 1)
                },
                ["poi_security"] = new LootItemTableEntry[]
                {
                    E("ammo_9mm", 26, 6, 12, 1, 6, false, 1.3f, 1.2f, 1f, 1f, 1f, 1f),
                    E("ammo_12g", 16, 4, 8, 1, 6, false, 1.1f, 1.1f, 1f, 1f, 1.1f, 1f),
                    E("ammo_556", 14, 6, 12, 3, 6, true, 0f, 0f, 1f, 1.1f, 1.6f, 1.4f),
                    E("ammo_762", 10, 6, 12, 3, 6, true, 0f, 0f, 0.9f, 1f, 1.5f, 1.3f),
                    E("ammo_308", 5, 4, 8, 4, 6, true, 0f, 0f, 0f, 0.8f, 1.5f, 1.3f),
                    E("melee_police_baton", 7, 1, 1),
                    E("mod_tactical_light", 4, 1, 1, 1, 6, true, 1.1f, 1.1f, 1f, 1f, 1.1f, 1.1f),
                    E("mod_red_dot", 3.5f, 1, 1, 1, 6, true, 1.1f, 1.1f, 1f, 1f, 1.1f, 1.1f),
                    E("mod_quick_mag", 3.5f, 1, 1, 1, 6, true, 1.1f, 1.1f, 1f, 1f, 1.1f, 1.1f),
                    E("mod_extended_mag", 3, 1, 1, 2, 6, true, 0f, 1f, 1f, 1f, 1.2f, 1.1f),
                    E("mod_muzzle_brake", 2.5f, 1, 1, 2, 6, true, 0f, 1f, 1f, 1f, 1.2f, 1.1f),
                    E("mod_vertical_grip", 2.5f, 1, 1, 2, 6, true, 0f, 1f, 1f, 1f, 1.2f, 1.1f),
                    E("mod_laser_sight", 2.5f, 1, 1, 2, 6, true, 0f, 1f, 1f, 1f, 1.2f, 1.1f),
                    E("mod_suppressor", 2, 1, 1, 3, 6, true, 0f, 0f, 1f, 1.1f, 1.4f, 1.3f),
                    E("mod_tactical_stock", 2, 1, 1, 3, 6, true, 0f, 0f, 1f, 1f, 1.3f, 1.2f),
                    E("mod_scope_3x", 2, 1, 1, 4, 6, true, 0f, 0f, 0f, 1f, 1.4f, 1.2f),
                    E("mod_bipod", 2, 1, 1, 4, 6, true, 0f, 0f, 0f, 0.9f, 1.4f, 1.2f),
                    E("mod_scope_6x", 1.5f, 1, 1, 4, 6, true, 0f, 0f, 0f, 0.8f, 1.5f, 1.3f),
                    E("gun_pistol_9mm", 3, 1, 1, 1, 6, true, 1.2f, 1.1f, 1f, 1f, 1f, 1f),
                    E("gun_shotgun_12g", 2.2f, 1, 1, 1, 6, true, 1f, 1.1f, 1.1f, 1f, 1.1f, 1f),
                    E("gun_smg_9mm", 2.2f, 1, 1, 2, 6, true, 0f, 1f, 1.1f, 1.1f, 1.2f, 1.1f),
                    E("gun_carbine_556", 1.4f, 1, 1, 3, 6, true, 0f, 0f, 0.9f, 1f, 1.5f, 1.4f),
                    E("gun_dmr_sks", 1.0f, 1, 1, 4, 6, true, 0f, 0f, 0f, 0.9f, 1.5f, 1.4f),
                    E("gun_sniper_308", 0.7f, 1, 1, 4, 6, true, 0f, 0f, 0f, 0.8f, 1.6f, 1.5f)
                },
                ["outdoor_roadside"] = new LootItemTableEntry[]
                {
                    E("loot_scrap_metal", 24, 1, 3, 1, 6, false, 1f, 1f, 1.3f, 1f, 1f, 1f),
                    E("loot_vehicle_parts", 16, 1, 1, 1, 6, false, 0.9f, 1f, 1.7f, 1.1f, 1.1f, 1.3f),
                    E("loot_fuel_canister", 18, 1, 1, 1, 6, false, 0.9f, 1f, 1.7f, 1.1f, 1.1f, 1.4f),
                    E("loot_water_bottle", 14, 1, 2),
                    E("loot_canned_food", 10, 1, 1),
                    E("med_bandage", 8, 1, 2),
                    E("loot_med_kit", 3, 1, 1, 1, 6, false, 1f, 1f, 1f, 1.2f, 1f, 1f),
                    E("melee_crowbar", 4, 1, 1),
                    E("melee_pipe_wrench", 3, 1, 1)
                },
                ["outdoor_garden"] = new LootItemTableEntry[]
                {
                    E("loot_canned_food", 22, 1, 2),
                    E("loot_water_bottle", 22, 1, 2),
                    E("loot_scrap_metal", 20, 1, 3, 1, 6, false, 1f, 1f, 1.3f, 1f, 1f, 1f),
                    E("med_bandage", 10, 1, 1),
                    E("melee_fire_axe", 5, 1, 1, 1, 6, false, 1f, 1f, 1.2f, 1f, 1f, 1f),
                    E("melee_combat_knife", 5, 1, 1),
                    E("melee_baseball_bat", 4, 1, 1),
                    E("melee_machete", 4, 1, 1, 1, 6, false, 1f, 1f, 1.2f, 1f, 1f, 1f),
                    E("loot_vehicle_parts", 4, 1, 1, 1, 6, false, 0.8f, 0.9f, 1.6f, 1f, 1f, 1.1f),
                    E("loot_fuel_canister", 4, 1, 1, 1, 6, false, 0.8f, 0.9f, 1.6f, 1f, 1f, 1.1f)
                },
                ["outdoor_forest"] = new LootItemTableEntry[]
                {
                    E("loot_canned_food", 26, 1, 2),
                    E("loot_water_bottle", 26, 1, 2),
                    E("med_bandage", 18, 1, 2),
                    E("loot_med_kit", 8, 1, 1, 1, 6, false, 1f, 1f, 1f, 1.2f, 1f, 1f),
                    E("loot_scrap_metal", 8, 1, 2),
                    E("melee_machete", 6, 1, 1),
                    E("melee_fire_axe", 5, 1, 1),
                    E("melee_combat_knife", 3, 1, 1)
                },
                ["outdoor_industrial"] = new LootItemTableEntry[]
                {
                    E("loot_scrap_metal", 26, 1, 3, 1, 6, false, 1f, 1f, 1.4f, 1f, 1f, 1.1f),
                    E("loot_vehicle_parts", 17, 1, 1, 1, 6, false, 0.9f, 1f, 1.8f, 1.1f, 1.1f, 1.3f),
                    E("loot_fuel_canister", 18, 1, 1, 1, 6, false, 0.9f, 1f, 1.8f, 1.1f, 1.1f, 1.4f),
                    E("loot_electronics", 14, 1, 1, 1, 6, false, 0.9f, 1.2f, 1.1f, 1.2f, 1.1f, 1.5f),
                    E("loot_med_supplies", 7, 1, 2, 1, 6, false, 0.8f, 0.9f, 1.4f, 1.2f, 1f, 1.5f),
                    E("melee_crowbar", 5, 1, 1, 1, 6, false, 1f, 1f, 1.1f, 1f, 1f, 1f),
                    E("melee_pipe_wrench", 5, 1, 1, 1, 6, false, 1f, 1f, 1.1f, 1f, 1f, 1f),
                    E("melee_sledgehammer", 4, 1, 1, 1, 6, false, 0.8f, 1f, 1.2f, 1.1f, 1.1f, 1.2f),
                    E("med_bandage", 4, 1, 1)
                },
                ["outdoor_park"] = new LootItemTableEntry[]
                {
                    E("loot_water_bottle", 28, 1, 2),
                    E("loot_canned_food", 26, 1, 2),
                    E("med_bandage", 16, 1, 2),
                    E("loot_med_kit", 7, 1, 1, 1, 6, false, 1f, 1f, 1f, 1.2f, 1f, 1f),
                    E("loot_scrap_metal", 10, 1, 2),
                    E("loot_electronics", 4, 1, 1, 1, 6, false, 1f, 1.2f, 1f, 1f, 1f, 1.1f),
                    E("melee_combat_knife", 5, 1, 1),
                    E("melee_baseball_bat", 4, 1, 1)
                }
            };

            return new LootSystemConfig(
                schemaVersion: 1,
                activeSlotBaseRateDay: 0.58f,
                activeSlotNightBonus: 0.06f,
                buildingDensityMinFactor: 0.52f,
                buildingDensityMaxFactor: 1.48f,
                buildingDensityMinRate: 0.25f,
                buildingDensityMaxRate: 0.85f,
                emptyContainerRateResidential: 0.20f,
                emptyContainerRatePoi: 0.125f,
                nightRareWeightMultiplier: 1.30f,
                privateSafeChanceInHomeOffice: 0.04f,
                privateSafePistolChance: 0.10f,
                searchDurationSmallSec: 0.8f,
                searchDurationMediumSec: 1.4f,
                searchDurationLargeSecuredSec: 2.0f,
                sizeSlots: sizeSlots,
                sectorOrder: sectorOrder,
                excludedItemIds: excluded,
                highTierLockedInFootSectors: footLocked,
                rareItemIds: rareIds,
                specialRolls: special,
                containerSpecs: specs,
                forbiddenMasksByBuildingClass: forbidden,
                roomVisualRules: roomRules,
                lootTables: lootTables,
                looseItemTables: looseTables);
        }

        private static LootContainerTypeSpec Spec(
            LootContainerVisualKind kind,
            LootContainerSizeClass size,
            float w,
            float d,
            string label) => new LootContainerTypeSpec(kind, size, w, d, label);

        private static uint Mask(params LootContainerVisualKind[] kinds)
        {
            uint m = 0u;
            for (int i = 0; i < kinds.Length; i++) m |= LootCandidateSlotSpec.BitFor(kinds[i]);
            return m;
        }

        private static LootVisualWeightEntry Vw(LootContainerVisualKind kind, float weight) =>
            new LootVisualWeightEntry(kind, weight);

        private static LootRoomVisualRule Rule(
            LootBuildingClass bc,
            LootRoomType rt,
            params LootVisualWeightEntry[] visuals) => new LootRoomVisualRule(bc, rt, visuals);

        private static LootItemTableEntry E(
            string itemId,
            float weight,
            int minQty,
            int maxQty,
            int minSec = 1,
            int maxSec = 6,
            bool isRare = false,
            params float[] sectorWeights) =>
            new LootItemTableEntry(itemId, weight, minQty, maxQty, minSec, maxSec, isRare, sectorWeights.Length == 6 ? sectorWeights : null);
    }
}
