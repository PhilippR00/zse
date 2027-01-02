using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Pure deterministic raid-time loot container planner.
    /// Zero UnityEngine dependencies, zero System.Random, zero GetHashCode(), zero mutable static state.
    /// </summary>
    public static class RaidLootContainerPlanner
    {
        private const float FootprintEpsilon = 0.001f;

        public static List<PlannedContainerSpawn> PlanContainers(
            int raidLootSeed,
            string sectorId,
            bool isNight,
            IReadOnlyList<LootCandidateSlotSpec> candidateSlots,
            LootSystemConfig config = null)
        {
            var results = new List<PlannedContainerSpawn>();
            if (candidateSlots == null || candidateSlots.Count == 0)
            {
                return results;
            }

            LootSystemConfig cfg = config ?? LootSystemConfig.Default();
            int sectorIndex = cfg.ResolveSectorIndex(sectorId);

            // Deduplicate and sort stably by SlotId so output is invariant to caller input ordering.
            var sorted = new List<LootCandidateSlotSpec>(candidateSlots.Count);
            var seenSlotIds = new HashSet<int>();
            for (int i = 0; i < candidateSlots.Count; i++)
            {
                LootCandidateSlotSpec slot = candidateSlots[i];
                if (slot != null && seenSlotIds.Add(slot.SlotId))
                {
                    sorted.Add(slot);
                }
            }

            if (sorted.Count == 0)
            {
                return results;
            }

            sorted.Sort((a, b) => a.SlotId.CompareTo(b.SlotId));

            // Per-building deterministic density factor (some houses picked clean, others well stocked).
            var buildingActiveRates = new Dictionary<string, float>(StringComparer.Ordinal);
            float baseRate = Math.Clamp(cfg.ActiveSlotBaseRateDay + (isNight ? cfg.ActiveSlotNightBonus : 0f), 0.05f, 1f);

            for (int i = 0; i < sorted.Count; i++)
            {
                LootCandidateSlotSpec slot = sorted[i];
                string buildingKey = string.IsNullOrEmpty(slot.BuildingId)
                    ? $"__slot_{slot.SlotId}"
                    : slot.BuildingId;

                if (!buildingActiveRates.TryGetValue(buildingKey, out float activeRate))
                {
                    uint bHash = DeterministicHashString(buildingKey);
                    uint bRng = DeterministicRng.MixSeed(raidLootSeed, bHash ^ 0xB01D1007u);
                    float factor = cfg.BuildingDensityMinFactor +
                                   (float)(DeterministicRng.NextUnitDouble(ref bRng) *
                                           (cfg.BuildingDensityMaxFactor - cfg.BuildingDensityMinFactor));
                    float clampedMin = Math.Clamp(cfg.BuildingDensityMinRate + (isNight ? cfg.ActiveSlotNightBonus * 0.5f : 0f), 0.05f, 1f);
                    float clampedMax = Math.Clamp(cfg.BuildingDensityMaxRate + (isNight ? cfg.ActiveSlotNightBonus : 0f), clampedMin, 1f);
                    activeRate = Math.Clamp(baseRate * factor, clampedMin, clampedMax);
                    buildingActiveRates[buildingKey] = activeRate;
                }

                uint slotRng = DeterministicRng.MixSeed(raidLootSeed, unchecked((uint)slot.SlotId * 0x9E3779B1u) ^ 0xC07A17E3u);
                if (DeterministicRng.NextUnitDouble(ref slotRng) >= activeRate)
                {
                    continue;
                }

                LootContainerVisualKind visualKind = ResolveVisualKind(slot, cfg, ref slotRng);
                LootContainerTypeSpec spec = cfg.GetContainerSpec(visualKind);
                float searchDuration = cfg.GetSearchDurationForSize(spec.SizeClass);

                List<LootContainerSlotItem> items = RollContainerItems(
                    slot,
                    visualKind,
                    spec.SizeClass,
                    sectorIndex,
                    isNight,
                    cfg,
                    ref slotRng);

                string displayLabel = ResolveDisplayLabel(slot, visualKind, spec);
                string subtitleLabel = BuildSubtitleLabel(slot);

                results.Add(new PlannedContainerSpawn(
                    slot.SlotId,
                    slot.BuildingId,
                    slot.BuildingClass,
                    slot.RoomType,
                    visualKind,
                    spec.SizeClass,
                    displayLabel,
                    subtitleLabel,
                    slot.Position,
                    slot.YawDegrees,
                    searchDuration,
                    slot.IsOutdoorCurated,
                    items));
            }

            return results;
        }

        private static LootContainerVisualKind ResolveVisualKind(
            LootCandidateSlotSpec slot,
            LootSystemConfig cfg,
            ref uint rng)
        {
            bool safeAllowedHere = IsSafeAllowed(slot);

            // Very rare private Safe roll in Residential home-office when explicitly permitted by the slot.
            if (slot.BuildingClass == LootBuildingClass.Residential &&
                slot.RoomType == LootRoomType.StudyOffice &&
                slot.AllowPrivateSafe &&
                IsKindEligible(LootContainerVisualKind.Safe, slot, cfg, allowSafe: true))
            {
                if (DeterministicRng.NextUnitDouble(ref rng) < cfg.PrivateSafeChanceInHomeOffice)
                {
                    return LootContainerVisualKind.Safe;
                }
            }

            // Very rare Safe roll in RetailCivilPoi (e.g. town hall / post office) when AllowPrivateSafe == true.
            if (slot.BuildingClass == LootBuildingClass.RetailCivilPoi &&
                slot.AllowPrivateSafe &&
                IsKindEligible(LootContainerVisualKind.Safe, slot, cfg, allowSafe: true))
            {
                if (DeterministicRng.NextUnitDouble(ref rng) < cfg.PrivateSafeChanceInHomeOffice * 1.5f)
                {
                    return LootContainerVisualKind.Safe;
                }
            }

            LootRoomVisualRule rule = cfg.FindRoomVisualRule(slot.BuildingClass, slot.RoomType);
            if (rule != null && rule.Visuals.Count > 0)
            {
                var eligible = new List<LootVisualWeightEntry>(rule.Visuals.Count);
                float totalWeight = 0f;
                for (int i = 0; i < rule.Visuals.Count; i++)
                {
                    LootVisualWeightEntry vw = rule.Visuals[i];
                    if (vw.Weight <= 0f)
                    {
                        continue;
                    }

                    if (!IsKindEligible(vw.Kind, slot, cfg, safeAllowedHere))
                    {
                        continue;
                    }

                    eligible.Add(vw);
                    totalWeight += vw.Weight;
                }

                if (eligible.Count > 0 && totalWeight > 0f)
                {
                    float roll = (float)(DeterministicRng.NextUnitDouble(ref rng) * totalWeight);
                    float acc = 0f;
                    for (int i = 0; i < eligible.Count; i++)
                    {
                        acc += eligible[i].Weight;
                        if (roll <= acc)
                        {
                            return eligible[i].Kind;
                        }
                    }

                    return eligible[eligible.Count - 1].Kind;
                }
            }

            // Fallback 1: any non-forbidden visual kind matching mask and footprint, preferring Small containers.
            LootContainerVisualKind[] allKinds = (LootContainerVisualKind[])Enum.GetValues(typeof(LootContainerVisualKind));
            LootContainerVisualKind? bestFitting = null;
            LootContainerSizeClass bestSize = (LootContainerSizeClass)99;
            float bestArea = float.MaxValue;

            for (int i = 0; i < allKinds.Length; i++)
            {
                LootContainerVisualKind k = allKinds[i];
                if (k == LootContainerVisualKind.Safe && !safeAllowedHere)
                {
                    continue;
                }

                if (!IsKindEligible(k, slot, cfg, safeAllowedHere))
                {
                    continue;
                }

                LootContainerTypeSpec sp = cfg.GetContainerSpec(k);
                float area = sp.FootprintWidth * sp.FootprintDepth;
                if (bestFitting == null ||
                    sp.SizeClass < bestSize ||
                    (sp.SizeClass == bestSize && area < bestArea))
                {
                    bestFitting = k;
                    bestSize = sp.SizeClass;
                    bestArea = area;
                }
            }

            if (bestFitting.HasValue)
            {
                return bestFitting.Value;
            }

            // Fallback 2: smallest non-forbidden container matching mask (ignoring tight footprint).
            LootContainerVisualKind? bestSmall = null;
            float smallestArea = float.MaxValue;
            for (int i = 0; i < allKinds.Length; i++)
            {
                LootContainerVisualKind k = allKinds[i];
                if (k == LootContainerVisualKind.Safe && !safeAllowedHere)
                {
                    continue;
                }

                if (cfg.IsForbiddenInConfig(k, slot.BuildingClass) ||
                    LootSystemConfig.IsVisualKindForbiddenInBuildingClass(k, slot.BuildingClass))
                {
                    continue;
                }

                if (!slot.AllowsVisualKind(k))
                {
                    continue;
                }

                LootContainerTypeSpec sp = cfg.GetContainerSpec(k);
                float area = sp.FootprintWidth * sp.FootprintDepth;
                if (bestSmall == null || area < smallestArea)
                {
                    bestSmall = k;
                    smallestArea = area;
                }
            }

            if (bestSmall.HasValue)
            {
                return bestSmall.Value;
            }

            // Fallback 3: absolute safe non-forbidden default per building class.
            if (slot.BuildingClass == LootBuildingClass.MedicalPoi) return LootContainerVisualKind.MedCase;
            if (slot.BuildingClass == LootBuildingClass.SecurityMilitaryPoi ||
                slot.BuildingClass == LootBuildingClass.OutdoorCheckpoint) return LootContainerVisualKind.DuffelBag;
            return LootContainerVisualKind.DuffelBag;
        }

        private static bool IsSafeAllowed(LootCandidateSlotSpec slot)
        {
            if (slot.BuildingClass == LootBuildingClass.SecurityMilitaryPoi ||
                slot.BuildingClass == LootBuildingClass.OutdoorCheckpoint)
            {
                return true;
            }

            if (slot.BuildingClass == LootBuildingClass.Residential)
            {
                return slot.AllowPrivateSafe && slot.RoomType == LootRoomType.StudyOffice;
            }

            if (slot.BuildingClass == LootBuildingClass.RetailCivilPoi)
            {
                return slot.AllowPrivateSafe;
            }

            if (slot.BuildingClass == LootBuildingClass.MedicalPoi ||
                slot.BuildingClass == LootBuildingClass.WorkshopIndustrialPoi)
            {
                return slot.AllowPrivateSafe;
            }

            return false;
        }

        private static bool IsKindEligible(
            LootContainerVisualKind kind,
            LootCandidateSlotSpec slot,
            LootSystemConfig cfg,
            bool allowSafe)
        {
            if (kind == LootContainerVisualKind.Safe && !allowSafe)
            {
                return false;
            }

            // Defense in depth: enforce both data-driven forbidden mask and hard static ban guard.
            if (cfg.IsForbiddenInConfig(kind, slot.BuildingClass) ||
                LootSystemConfig.IsVisualKindForbiddenInBuildingClass(kind, slot.BuildingClass))
            {
                return false;
            }

            if (!slot.AllowsVisualKind(kind))
            {
                return false;
            }

            LootContainerTypeSpec spec = cfg.GetContainerSpec(kind);
            return spec.FootprintWidth <= slot.MaxFootprintWidth + FootprintEpsilon &&
                   spec.FootprintDepth <= slot.MaxFootprintDepth + FootprintEpsilon;
        }

        private static List<LootContainerSlotItem> RollContainerItems(
            LootCandidateSlotSpec slot,
            LootContainerVisualKind visualKind,
            LootContainerSizeClass sizeClass,
            int sectorIndex,
            bool isNight,
            LootSystemConfig cfg,
            ref uint rng)
        {
            var items = new List<LootContainerSlotItem>(3);

            float emptyRate = slot.BuildingClass == LootBuildingClass.Residential
                ? cfg.EmptyContainerRateResidential
                : cfg.EmptyContainerRatePoi;
            if (DeterministicRng.NextUnitDouble(ref rng) < emptyRate)
            {
                return items;
            }

            LootSizeSlotRange slotRange = cfg.GetSizeSlotRange(sizeClass);
            int maxItems = Math.Clamp(slotRange.MaxItems, 1, 3);
            int minItems = Math.Clamp(slotRange.MinItems, 1, maxItems);
            int targetCount = NextIntInclusive(ref rng, minItems, maxItems);

            // 1. Security / Military / Checkpoint specialized rarity pyramid:
            //    P(Ammo) > P(Mod) > P(Firearm), AmmoCrate = 0% Firearms!
            if (slot.BuildingClass == LootBuildingClass.SecurityMilitaryPoi ||
                slot.BuildingClass == LootBuildingClass.OutdoorCheckpoint)
            {
                return RollSecurityContainerItems(visualKind, targetCount, sectorIndex, isNight, cfg, ref rng);
            }

            // 2. Residential private Safe: only rare exception allowing gun_pistol_9mm + small ammo_9mm pack.
            if (slot.BuildingClass == LootBuildingClass.Residential && visualKind == LootContainerVisualKind.Safe)
            {
                if (DeterministicRng.NextUnitDouble(ref rng) < cfg.PrivateSafePistolChance)
                {
                    items.Add(CreateSlotItem(0, "gun_pistol_9mm", 1));
                    if (maxItems >= 2)
                    {
                        items.Add(CreateSlotItem(1, "ammo_9mm", NextIntInclusive(ref rng, 4, 10)));
                    }

                    return items;
                }

                FillFromTable(items, "res_private_safe", targetCount, sectorIndex, isNight, cfg, ref rng, allowDuplicates: false);
                return items;
            }

            // 3. Medical POI: rare med_antidote ONLY in MedCooler / MedCabinet / MedCart (never guaranteed, never >= 40%).
            if (slot.BuildingClass == LootBuildingClass.MedicalPoi &&
                (visualKind == LootContainerVisualKind.MedCooler ||
                 visualKind == LootContainerVisualKind.MedCabinet ||
                 visualKind == LootContainerVisualKind.MedCart))
            {
                float antidoteChance = GetMedicalAntidoteChance(visualKind, sectorIndex, isNight, cfg);
                if (DeterministicRng.NextUnitDouble(ref rng) < antidoteChance)
                {
                    items.Add(CreateSlotItem(items.Count, "med_antidote", 1));
                }

                FillFromTable(items, "med_core", targetCount, sectorIndex, isNight, cfg, ref rng, allowDuplicates: false);
                return items;
            }

            // 4. All other logical rooms & building classes
            string tableId = ResolveStandardTableId(slot, visualKind);
            FillFromTable(items, tableId, targetCount, sectorIndex, isNight, cfg, ref rng, allowDuplicates: false);
            return items;
        }

        private static List<LootContainerSlotItem> RollSecurityContainerItems(
            LootContainerVisualKind visualKind,
            int targetCount,
            int sectorIndex,
            bool isNight,
            LootSystemConfig cfg,
            ref uint rng)
        {
            var items = new List<LootContainerSlotItem>(3);
            int idx = Math.Clamp(sectorIndex - 1, 0, 5);
            float nightMult = isNight ? cfg.NightRareWeightMultiplier : 1.0f;

            if (visualKind == LootContainerVisualKind.WeaponLocker)
            {
                // Cap firearm chance strictly < 0.28 even at night so P(Firearm) < 30% invariant always holds.
                float firearmChance = Math.Min(0.28f, cfg.SpecialRolls.WeaponLockerFirearmChanceBySector[idx] * nightMult);
                float modChance = Math.Min(0.45f, cfg.SpecialRolls.WeaponLockerModChanceBySector[idx] * nightMult);

                bool gotFirearm = DeterministicRng.NextUnitDouble(ref rng) < firearmChance;
                bool gotMod = DeterministicRng.NextUnitDouble(ref rng) < modChance;

                // Ensure ammo dominates by reserving at least one ammo slot whenever targetCount < 3 or normal roll.
                if (gotFirearm)
                {
                    TryAddSingleFromTable(items, "sec_firearms", sectorIndex, isNight, cfg, ref rng);
                }

                if (gotMod && items.Count < 2)
                {
                    TryAddSingleFromTable(items, "sec_mods", sectorIndex, isNight, cfg, ref rng);
                }

                // Always fill at least 1 ammo slot (and additional slots up to targetCount) so P(Ammo) > P(Mod) > P(Firearm).
                int desiredTotal = Math.Max(items.Count + 1, targetCount);
                desiredTotal = Math.Min(3, desiredTotal);
                FillFromTable(items, "sec_ammo", desiredTotal, sectorIndex, isNight, cfg, ref rng, allowDuplicates: false);
                return items;
            }

            if (visualKind == LootContainerVisualKind.Safe)
            {
                float firearmChance = Math.Min(0.20f, cfg.SpecialRolls.SecuritySafeFirearmChanceBySector[idx] * nightMult);
                float modChance = Math.Min(0.38f, cfg.SpecialRolls.SecuritySafeModChanceBySector[idx] * nightMult);

                if (DeterministicRng.NextUnitDouble(ref rng) < firearmChance)
                {
                    TryAddSingleFromTable(items, "sec_firearms", sectorIndex, isNight, cfg, ref rng);
                }

                if (DeterministicRng.NextUnitDouble(ref rng) < modChance && items.Count < 2)
                {
                    TryAddSingleFromTable(items, "sec_mods", sectorIndex, isNight, cfg, ref rng);
                }

                int desiredTotal = Math.Min(3, Math.Max(items.Count + 1, targetCount));
                FillFromTable(items, "sec_safe_filler", desiredTotal, sectorIndex, isNight, cfg, ref rng, allowDuplicates: false);
                return items;
            }

            if (visualKind == LootContainerVisualKind.AmmoCrate)
            {
                // STRICT: 0% firearms in AmmoCrate!
                float modChance = Math.Min(0.18f, cfg.SpecialRolls.AmmoCrateModChanceBySector[idx] * nightMult);
                if (DeterministicRng.NextUnitDouble(ref rng) < modChance)
                {
                    TryAddSingleFromTable(items, "sec_mods_small", sectorIndex, isNight, cfg, ref rng);
                }

                int desiredTotal = Math.Min(2, Math.Max(items.Count + 1, targetCount));
                FillFromTable(items, "sec_ammo", desiredTotal, sectorIndex, isNight, cfg, ref rng, allowDuplicates: false);
                return items;
            }

            // Other security containers (Locker, RadioStation, MedCase, DuffelBag, CardboardBoxes)
            if (visualKind == LootContainerVisualKind.MedCase)
            {
                FillFromTable(items, "med_core", targetCount, sectorIndex, isNight, cfg, ref rng, allowDuplicates: false);
                return items;
            }

            FillFromTable(items, "sec_support", targetCount, sectorIndex, isNight, cfg, ref rng, allowDuplicates: false);
            return items;
        }

        private static float GetMedicalAntidoteChance(
            LootContainerVisualKind visualKind,
            int sectorIndex,
            bool isNight,
            LootSystemConfig cfg)
        {
            int idx = Math.Clamp(sectorIndex - 1, 0, 5);
            float baseChance;
            switch (visualKind)
            {
                case LootContainerVisualKind.MedCooler:
                    baseChance = cfg.SpecialRolls.MedCoolerAntidoteChanceBySector[idx];
                    break;
                case LootContainerVisualKind.MedCabinet:
                    baseChance = cfg.SpecialRolls.MedCabinetAntidoteChanceBySector[idx];
                    break;
                case LootContainerVisualKind.MedCart:
                    baseChance = cfg.SpecialRolls.MedCartAntidoteChanceBySector[idx];
                    break;
                default:
                    return 0f;
            }

            float scaled = isNight ? baseChance * cfg.NightRareWeightMultiplier : baseChance;
            // Hard safety ceiling: never guaranteed, always well below 40%.
            return Math.Clamp(scaled, 0f, 0.35f);
        }

        private static string ResolveStandardTableId(LootCandidateSlotSpec slot, LootContainerVisualKind visualKind)
        {
            switch (slot.BuildingClass)
            {
                case LootBuildingClass.Residential:
                    if (slot.RoomType == LootRoomType.KitchenPantry || visualKind == LootContainerVisualKind.Fridge || visualKind == LootContainerVisualKind.KitchenPantry)
                        return "res_kitchen";
                    if (slot.RoomType == LootRoomType.Bathroom || visualKind == LootContainerVisualKind.MedCabinet || visualKind == LootContainerVisualKind.MedCase)
                        return "res_bath";
                    if (slot.RoomType == LootRoomType.StudyOffice || visualKind == LootContainerVisualKind.FilingCabinet || visualKind == LootContainerVisualKind.ComputerDesk)
                        return "res_office";
                    if (slot.RoomType == LootRoomType.GarageBasementShed || visualKind == LootContainerVisualKind.Toolbox || visualKind == LootContainerVisualKind.PartsShelf)
                        return "res_garage";
                    return "res_living";

                case LootBuildingClass.MedicalPoi:
                    if (slot.RoomType == LootRoomType.StudyOffice || visualKind == LootContainerVisualKind.FilingCabinet || visualKind == LootContainerVisualKind.ComputerDesk)
                        return "med_office";
                    if (slot.RoomType == LootRoomType.Breakroom || visualKind == LootContainerVisualKind.Fridge || visualKind == LootContainerVisualKind.KitchenPantry)
                        return "retail_general";
                    return "med_core";

                case LootBuildingClass.RetailCivilPoi:
                    if (slot.RoomType == LootRoomType.StudyOffice || visualKind == LootContainerVisualKind.FilingCabinet || visualKind == LootContainerVisualKind.ComputerDesk)
                        return "res_office";
                    if (slot.RoomType == LootRoomType.Bathroom || visualKind == LootContainerVisualKind.MedCabinet || visualKind == LootContainerVisualKind.MedCase)
                        return "res_bath";
                    return "retail_general";

                case LootBuildingClass.WorkshopIndustrialPoi:
                    if (slot.RoomType == LootRoomType.TechControlRoom || visualKind == LootContainerVisualKind.ServerRack || visualKind == LootContainerVisualKind.ControlConsole)
                        return "workshop_tech";
                    if (slot.RoomType == LootRoomType.StudyOffice || visualKind == LootContainerVisualKind.FilingCabinet || visualKind == LootContainerVisualKind.ComputerDesk)
                        return "res_office";
                    if (slot.RoomType == LootRoomType.Breakroom || visualKind == LootContainerVisualKind.Fridge || visualKind == LootContainerVisualKind.KitchenPantry)
                        return "retail_general";
                    return "workshop_general";

                case LootBuildingClass.OutdoorConstructionLoading:
                    return "outdoor_construction";

                case LootBuildingClass.OutdoorGardenShed:
                    return "res_garage";

                default:
                    return "res_living";
            }
        }

        private static void TryAddSingleFromTable(
            List<LootContainerSlotItem> items,
            string tableId,
            int sectorIndex,
            bool isNight,
            LootSystemConfig cfg,
            ref uint rng)
        {
            if (items.Count >= 3)
            {
                return;
            }

            IReadOnlyList<LootItemTableEntry> table = cfg.GetLootTable(tableId);
            LootItemTableEntry rolled = RollTableEntry(table, sectorIndex, isNight, cfg, excludedSet: null, ref rng);
            if (rolled != null)
            {
                int qty = NextIntInclusive(ref rng, rolled.MinQuantity, rolled.MaxQuantity);
                items.Add(CreateSlotItem(items.Count, rolled.ItemId, qty));
            }
        }

        private static void FillFromTable(
            List<LootContainerSlotItem> items,
            string tableId,
            int targetCount,
            int sectorIndex,
            bool isNight,
            LootSystemConfig cfg,
            ref uint rng,
            bool allowDuplicates)
        {
            IReadOnlyList<LootItemTableEntry> table = cfg.GetLootTable(tableId);
            if (table.Count == 0)
            {
                return;
            }

            HashSet<string> usedIds = null;
            if (!allowDuplicates)
            {
                usedIds = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < items.Count; i++)
                {
                    usedIds.Add(items[i].ItemId);
                }
            }

            while (items.Count < targetCount && items.Count < 3)
            {
                LootItemTableEntry rolled = RollTableEntry(table, sectorIndex, isNight, cfg, usedIds, ref rng);
                if (rolled == null)
                {
                    if (usedIds != null)
                    {
                        // Table exhausted unique entries for this sector; stop cleanly rather than forcing illogical fallback.
                        break;
                    }

                    break;
                }

                int qty = NextIntInclusive(ref rng, rolled.MinQuantity, rolled.MaxQuantity);
                items.Add(CreateSlotItem(items.Count, rolled.ItemId, qty));
                usedIds?.Add(rolled.ItemId);
            }
        }

        internal static LootItemTableEntry RollTableEntry(
            IReadOnlyList<LootItemTableEntry> table,
            int sectorIndex,
            bool isNight,
            LootSystemConfig cfg,
            HashSet<string> excludedSet,
            ref uint rng)
        {
            if (table == null || table.Count == 0)
            {
                return null;
            }

            float totalWeight = 0f;
            for (int i = 0; i < table.Count; i++)
            {
                LootItemTableEntry e = table[i];
                if (e == null || cfg.IsItemExcluded(e.ItemId))
                {
                    continue;
                }

                if (sectorIndex <= 3 && cfg.IsHighTierLockedInFootSectors(e.ItemId))
                {
                    continue;
                }

                if (excludedSet != null && excludedSet.Contains(e.ItemId))
                {
                    continue;
                }

                float w = e.GetEffectiveWeight(sectorIndex, isNight, cfg.NightRareWeightMultiplier);
                totalWeight += w;
            }

            if (totalWeight <= 0f)
            {
                return null;
            }

            float roll = (float)(DeterministicRng.NextUnitDouble(ref rng) * totalWeight);
            float acc = 0f;
            LootItemTableEntry lastEligible = null;
            for (int i = 0; i < table.Count; i++)
            {
                LootItemTableEntry e = table[i];
                if (e == null || cfg.IsItemExcluded(e.ItemId))
                {
                    continue;
                }

                if (sectorIndex <= 3 && cfg.IsHighTierLockedInFootSectors(e.ItemId))
                {
                    continue;
                }

                if (excludedSet != null && excludedSet.Contains(e.ItemId))
                {
                    continue;
                }

                float w = e.GetEffectiveWeight(sectorIndex, isNight, cfg.NightRareWeightMultiplier);
                if (w <= 0f)
                {
                    continue;
                }

                lastEligible = e;
                acc += w;
                if (roll <= acc)
                {
                    return e;
                }
            }

            return lastEligible;
        }

        private static LootContainerSlotItem CreateSlotItem(int slotIndex, string itemId, int qty)
        {
            bool preferSecure = string.Equals(itemId, "med_antidote", StringComparison.Ordinal) ||
                                (itemId != null && itemId.StartsWith("mod_", StringComparison.Ordinal));
            return new LootContainerSlotItem(slotIndex, itemId, qty, preferSecure, WeaponAttachmentFlags.None, isTaken: false);
        }

        private static string ResolveDisplayLabel(
            LootCandidateSlotSpec slot,
            LootContainerVisualKind visualKind,
            LootContainerTypeSpec spec)
        {
            if (slot.BuildingClass == LootBuildingClass.Residential && visualKind == LootContainerVisualKind.MedCabinet)
                return "Hausapotheke";
            if (slot.BuildingClass == LootBuildingClass.Residential && visualKind == LootContainerVisualKind.Safe)
                return "Haustresor";
            if (slot.BuildingClass == LootBuildingClass.MedicalPoi && visualKind == LootContainerVisualKind.MedCooler)
                return "Medikamenten-Kühlschrank";
            return spec.DisplayLabel;
        }

        private static string BuildSubtitleLabel(LootCandidateSlotSpec slot)
        {
            string roomLabel = FormatRoomLabelDe(slot.RoomType);
            string classLabel = FormatBuildingClassLabelDe(slot.BuildingClass);
            if (!string.IsNullOrWhiteSpace(slot.DisplayContextLabel))
            {
                return $"{slot.DisplayContextLabel.Trim()} · {classLabel}";
            }

            return $"{roomLabel} · {classLabel}";
        }

        private static string FormatRoomLabelDe(LootRoomType rt)
        {
            switch (rt)
            {
                case LootRoomType.KitchenPantry: return "Küche";
                case LootRoomType.LivingBedroomHall: return "Wohnbereich";
                case LootRoomType.Bathroom: return "Badezimmer";
                case LootRoomType.StudyOffice: return "Büro";
                case LootRoomType.GarageBasementShed: return "Garage & Keller";
                case LootRoomType.MedicalTreatment: return "Behandlung";
                case LootRoomType.PharmacyLab: return "Apotheke & Labor";
                case LootRoomType.RetailSales: return "Verkaufsraum";
                case LootRoomType.StorageWarehouse: return "Lager";
                case LootRoomType.WorkshopIndustrial: return "Werkstatt";
                case LootRoomType.TechControlRoom: return "Technikraum";
                case LootRoomType.SecurityArmory: return "Waffenkammer";
                case LootRoomType.GuardPost: return "Wachposten";
                case LootRoomType.Breakroom: return "Pausenraum";
                case LootRoomType.OutdoorCheckpoint: return "Sperrposten";
                case LootRoomType.OutdoorLoading: return "Ladezone";
                case LootRoomType.OutdoorShed: return "Gartenschuppen";
                default: return "Bereich";
            }
        }

        private static string FormatBuildingClassLabelDe(LootBuildingClass bc)
        {
            switch (bc)
            {
                case LootBuildingClass.Residential: return "Wohnhaus";
                case LootBuildingClass.MedicalPoi: return "Medizin";
                case LootBuildingClass.RetailCivilPoi: return "Zivil";
                case LootBuildingClass.WorkshopIndustrialPoi: return "Werkstatt & Industrie";
                case LootBuildingClass.SecurityMilitaryPoi: return "Sicherheit";
                case LootBuildingClass.OutdoorCheckpoint: return "Checkpoint";
                case LootBuildingClass.OutdoorConstructionLoading: return "Baustelle";
                case LootBuildingClass.OutdoorGardenShed: return "Parzelle";
                default: return "Sektor";
            }
        }

        // FNV-1a 32-bit hash — 100% deterministic across runs, OSes, and .NET runtimes (never string.GetHashCode).
        private static uint DeterministicHashString(string value)
        {
            uint hash = 2166136261u;
            if (string.IsNullOrEmpty(value))
            {
                return hash;
            }

            for (int i = 0; i < value.Length; i++)
            {
                hash ^= value[i];
                hash = unchecked(hash * 16777619u);
            }

            return hash == 0u ? DeterministicRng.DefaultFallbackSeed : hash;
        }

        private static int NextIntInclusive(ref uint rng, int min, int max)
        {
            if (max <= min)
            {
                return min;
            }

            uint span = unchecked((uint)(max - min + 1));
            uint offset = DeterministicRng.NextUInt(ref rng) % span;
            return min + (int)offset;
        }
    }
}
