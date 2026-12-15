using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSE.Core.Simulation
{
    public enum CrewRoleType
    {
        Medic = 0,
        WeaponSpecialist = 1,
        ArmorSpecialist = 2,
        Cook = 3,
        Mechanic = 4
    }

    public enum CrewSupplyStatus
    {
        NoCrew = 0,
        Supplied = 1,
        Undersupplied = 2
    }

    public enum CrewFailureReason
    {
        None = 0,
        InvalidProfile = 1,
        RoleNotFound = 2,
        AlreadyRecruited = 3,
        NotRecruited = 4,
        CrewFull = 5,
        InsufficientCredits = 6,
        NotUndersupplied = 7,
        InsufficientRations = 8
    }

    [Serializable]
    public sealed class CrewRoleConfigData
    {
        public string roleId = string.Empty;
        public string roleType = "Medic";
        public string displayName = string.Empty;
        public string roleTitle = string.Empty;
        public string specialty = string.Empty;
        public string description = string.Empty;
        public string bonusSummaryDe = string.Empty;
        public int hireCostCredits = 300;
        public int foodPerRaid = 1;
        public int waterPerRaid = 0;

        public float hubTreatmentCostDiscountRatio;
        public float healAmountBonusRatio;
        public double infectionTimerBonusSeconds;
        public float firearmDamageBonusRatio;
        public float meleeDamageBonusRatio;
        public float bowDamageBonusRatio;
        public float reloadSpeedBonusRatio;
        public float incomingDamageReductionRatio;
        public float bleedChanceReduction;
        public float hungerThirstDrainReductionRatio;
        public int crewFoodRationSavings;
        public float techAndLootSellPriceBonusRatio;
        public float bunkerAndVehicleCostDiscountRatio;
    }

    [Serializable]
    public sealed class CrewConfigData
    {
        public int maxActiveSlots = 4;
        public string foodItemId = "loot_canned_food";
        public string waterItemId = "loot_water_bottle";
        public CrewRoleConfigData[] roles = Array.Empty<CrewRoleConfigData>();
    }

    public sealed class CrewRoleDefinition
    {
        public string RoleId { get; }
        public CrewRoleType RoleType { get; }
        public string DisplayName { get; }
        public string RoleTitle { get; }
        public string Specialty { get; }
        public string Description { get; }
        public string BonusSummaryDe { get; }
        public int HireCostCredits { get; }
        public int FoodPerRaid { get; }
        public int WaterPerRaid { get; }

        public float HubTreatmentCostDiscountRatio { get; }
        public float HealAmountBonusRatio { get; }
        public double InfectionTimerBonusSeconds { get; }
        public float FirearmDamageBonusRatio { get; }
        public float MeleeDamageBonusRatio { get; }
        public float BowDamageBonusRatio { get; }
        public float ReloadSpeedBonusRatio { get; }
        public float IncomingDamageReductionRatio { get; }
        public float BleedChanceReduction { get; }
        public float HungerThirstDrainReductionRatio { get; }
        public int CrewFoodRationSavings { get; }
        public float TechAndLootSellPriceBonusRatio { get; }
        public float BunkerAndVehicleCostDiscountRatio { get; }

        public CrewRoleDefinition(CrewRoleConfigData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (string.IsNullOrWhiteSpace(data.roleId))
            {
                throw new ArgumentException("Crew roleId must not be empty.", nameof(data));
            }

            RoleId = data.roleId.Trim();
            RoleType = ParseRoleType(data.roleType);
            DisplayName = string.IsNullOrWhiteSpace(data.displayName) ? RoleId : data.displayName.Trim();
            RoleTitle = string.IsNullOrWhiteSpace(data.roleTitle) ? RoleType.ToString() : data.roleTitle.Trim();
            Specialty = data.specialty?.Trim() ?? string.Empty;
            Description = data.description?.Trim() ?? string.Empty;
            BonusSummaryDe = data.bonusSummaryDe?.Trim() ?? string.Empty;
            HireCostCredits = Math.Max(0, data.hireCostCredits);
            FoodPerRaid = Math.Max(0, data.foodPerRaid);
            WaterPerRaid = Math.Max(0, data.waterPerRaid);

            HubTreatmentCostDiscountRatio = Math.Clamp(data.hubTreatmentCostDiscountRatio, 0f, 0.75f);
            HealAmountBonusRatio = Math.Clamp(data.healAmountBonusRatio, 0f, 1.0f);
            InfectionTimerBonusSeconds = Math.Max(0.0, data.infectionTimerBonusSeconds);
            FirearmDamageBonusRatio = Math.Clamp(data.firearmDamageBonusRatio, 0f, 1.0f);
            MeleeDamageBonusRatio = Math.Clamp(data.meleeDamageBonusRatio, 0f, 1.0f);
            BowDamageBonusRatio = Math.Clamp(
                data.bowDamageBonusRatio > 0f ? data.bowDamageBonusRatio : (RoleType == CrewRoleType.WeaponSpecialist ? data.firearmDamageBonusRatio : 0f),
                0f,
                1.0f);
            ReloadSpeedBonusRatio = Math.Clamp(data.reloadSpeedBonusRatio, 0f, 0.50f);
            IncomingDamageReductionRatio = Math.Clamp(data.incomingDamageReductionRatio, 0f, 0.50f);
            BleedChanceReduction = Math.Clamp(data.bleedChanceReduction, 0f, 0.75f);
            HungerThirstDrainReductionRatio = Math.Clamp(data.hungerThirstDrainReductionRatio, 0f, 0.50f);
            CrewFoodRationSavings = Math.Max(0, data.crewFoodRationSavings);
            TechAndLootSellPriceBonusRatio = Math.Clamp(data.techAndLootSellPriceBonusRatio, 0f, 1.0f);
            BunkerAndVehicleCostDiscountRatio = Math.Clamp(data.bunkerAndVehicleCostDiscountRatio, 0f, 0.50f);
        }

        public string GetUpkeepLabelDe()
        {
            if (FoodPerRaid > 0 && WaterPerRaid > 0)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0} Konserve + {1} Wasser / Raid", FoodPerRaid, WaterPerRaid);
            }

            if (FoodPerRaid > 0)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0} Konserve / Raid", FoodPerRaid);
            }

            if (WaterPerRaid > 0)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0} Wasser / Raid", WaterPerRaid);
            }

            return "0 Rationen / Raid";
        }

        public static CrewRoleType ParseRoleType(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return CrewRoleType.Medic;
            }

            if (Enum.TryParse(raw.Trim(), ignoreCase: true, out CrewRoleType parsed))
            {
                return parsed;
            }

            return CrewRoleType.Medic;
        }
    }

    public sealed class CrewConfig
    {
        private readonly Dictionary<string, CrewRoleDefinition> _rolesById =
            new Dictionary<string, CrewRoleDefinition>(StringComparer.Ordinal);
        private readonly List<CrewRoleDefinition> _roles = new List<CrewRoleDefinition>();

        public int MaxActiveSlots { get; }
        public string FoodItemId { get; }
        public string WaterItemId { get; }
        public IReadOnlyList<CrewRoleDefinition> Roles => _roles;

        public CrewConfig(CrewConfigData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));

            MaxActiveSlots = Math.Clamp(data.maxActiveSlots <= 0 ? 4 : data.maxActiveSlots, 1, 8);
            FoodItemId = string.IsNullOrWhiteSpace(data.foodItemId) ? "loot_canned_food" : data.foodItemId.Trim();
            WaterItemId = string.IsNullOrWhiteSpace(data.waterItemId) ? "loot_water_bottle" : data.waterItemId.Trim();

            if (data.roles != null)
            {
                for (int i = 0; i < data.roles.Length; i++)
                {
                    CrewRoleConfigData entry = data.roles[i];
                    if (entry == null || string.IsNullOrWhiteSpace(entry.roleId))
                    {
                        continue;
                    }

                    var def = new CrewRoleDefinition(entry);
                    if (!_rolesById.ContainsKey(def.RoleId))
                    {
                        _rolesById[def.RoleId] = def;
                        _roles.Add(def);
                    }
                }
            }
        }

        public CrewRoleDefinition FindById(string roleId)
        {
            if (string.IsNullOrWhiteSpace(roleId))
            {
                return null;
            }

            return _rolesById.TryGetValue(roleId.Trim(), out CrewRoleDefinition def) ? def : null;
        }
    }

    public readonly struct CrewUpkeepRequirement
    {
        public int FoodCount { get; }
        public int WaterCount { get; }
        public int RawFoodCount { get; }
        public int CookFoodSavings { get; }
        public string FoodItemId { get; }
        public string WaterItemId { get; }
        public int TotalRations => FoodCount + WaterCount;

        public CrewUpkeepRequirement(
            int foodCount,
            int waterCount,
            int rawFoodCount,
            int cookFoodSavings,
            string foodItemId,
            string waterItemId)
        {
            FoodCount = Math.Max(0, foodCount);
            WaterCount = Math.Max(0, waterCount);
            RawFoodCount = Math.Max(0, rawFoodCount);
            CookFoodSavings = Math.Max(0, cookFoodSavings);
            FoodItemId = foodItemId ?? "loot_canned_food";
            WaterItemId = waterItemId ?? "loot_water_bottle";
        }
    }

    public sealed class CrewActionResult
    {
        public bool Succeeded { get; }
        public CrewFailureReason FailureReason { get; }
        public string RoleId { get; }
        public int CreditsDelta { get; }
        public string MessageDe { get; }

        public CrewActionResult(
            bool succeeded,
            CrewFailureReason failureReason,
            string roleId,
            int creditsDelta,
            string messageDe)
        {
            Succeeded = succeeded;
            FailureReason = failureReason;
            RoleId = roleId ?? string.Empty;
            CreditsDelta = creditsDelta;
            MessageDe = messageDe ?? string.Empty;
        }
    }

    public sealed class CrewUpkeepResult
    {
        public bool Consumed { get; }
        public CrewSupplyStatus StatusAfter { get; }
        public int FoodRequired { get; }
        public int WaterRequired { get; }
        public int FoodConsumed { get; }
        public int WaterConsumed { get; }
        public int FoodAvailable { get; }
        public int WaterAvailable { get; }
        public string MessageDe { get; }

        public CrewUpkeepResult(
            bool consumed,
            CrewSupplyStatus statusAfter,
            int foodRequired,
            int waterRequired,
            int foodConsumed,
            int waterConsumed,
            int foodAvailable,
            int waterAvailable,
            string messageDe)
        {
            Consumed = consumed;
            StatusAfter = statusAfter;
            FoodRequired = Math.Max(0, foodRequired);
            WaterRequired = Math.Max(0, waterRequired);
            FoodConsumed = Math.Max(0, foodConsumed);
            WaterConsumed = Math.Max(0, waterConsumed);
            FoodAvailable = Math.Max(0, foodAvailable);
            WaterAvailable = Math.Max(0, waterAvailable);
            MessageDe = messageDe ?? string.Empty;
        }
    }

    /// <summary>
    /// Pure deterministic NPC Hub Crew system (5 start roles, slot limit, credit hiring/dismissal,
    /// deterministic post-raid ration consumption &amp; hub resupply). Zero UnityEngine dependencies.
    /// </summary>
    public static class CrewSystem
    {
        public static CrewSupplyStatus GetSupplyStatus(PlayerProfileState profile)
        {
            if (profile == null || profile.RecruitedCrewCount <= 0)
            {
                return CrewSupplyStatus.NoCrew;
            }

            return profile.IsCrewUndersupplied ? CrewSupplyStatus.Undersupplied : CrewSupplyStatus.Supplied;
        }

        public static CrewUpkeepRequirement ComputeUpkeepRequirement(PlayerProfileState profile, CrewAndSkillsConfig config)
        {
            CrewAndSkillsConfig cfg = config ?? CrewAndSkillsConfig.Default();
            CrewConfig crewCfg = cfg.Crew;

            if (profile == null || profile.RecruitedCrewCount <= 0)
            {
                return new CrewUpkeepRequirement(0, 0, 0, 0, crewCfg.FoodItemId, crewCfg.WaterItemId);
            }

            int rawFood = 0;
            int rawWater = 0;
            int cookSavings = 0;

            for (int i = 0; i < crewCfg.Roles.Count; i++)
            {
                CrewRoleDefinition role = crewCfg.Roles[i];
                if (!profile.HasCrewRole(role.RoleId))
                {
                    continue;
                }

                rawFood += role.FoodPerRaid;
                rawWater += role.WaterPerRaid;
                cookSavings += role.CrewFoodRationSavings;
            }

            int appliedFoodSavings = Math.Min(rawFood, cookSavings);
            int effectiveFood = Math.Max(0, rawFood - appliedFoodSavings);
            int effectiveWater = Math.Max(0, rawWater);

            // Ensure any active crew with configured upkeep consumes at least 1 ration total
            if (effectiveFood + effectiveWater == 0 && (rawFood + rawWater) > 0)
            {
                effectiveFood = 1;
                appliedFoodSavings = Math.Max(0, rawFood - 1);
            }

            return new CrewUpkeepRequirement(
                effectiveFood,
                effectiveWater,
                rawFood,
                appliedFoodSavings,
                crewCfg.FoodItemId,
                crewCfg.WaterItemId);
        }

        public static bool CanHireRole(
            PlayerProfileState profile,
            string roleId,
            CrewAndSkillsConfig config,
            out CrewFailureReason reason,
            out string reasonDe)
        {
            reason = CrewFailureReason.None;
            reasonDe = string.Empty;

            if (profile == null)
            {
                reason = CrewFailureReason.InvalidProfile;
                reasonDe = "Kein aktives Profil geladen.";
                return false;
            }

            CrewAndSkillsConfig cfg = config ?? CrewAndSkillsConfig.Default();
            CrewRoleDefinition role = cfg.Crew.FindById(roleId);
            if (role == null)
            {
                reason = CrewFailureReason.RoleNotFound;
                reasonDe = "Unbekannte Crew-Rolle.";
                return false;
            }

            if (profile.HasCrewRole(role.RoleId))
            {
                reason = CrewFailureReason.AlreadyRecruited;
                reasonDe = string.Format(CultureInfo.InvariantCulture, "{0} ({1}) ist bereits im Bunker aktiv.", role.DisplayName, role.RoleTitle);
                return false;
            }

            if (profile.RecruitedCrewCount >= cfg.Crew.MaxActiveSlots)
            {
                reason = CrewFailureReason.CrewFull;
                reasonDe = string.Format(
                    CultureInfo.InvariantCulture,
                    "Crew-Limit erreicht ({0} / {1} Plätze belegt). Entlasse zuerst ein Mitglied.",
                    profile.RecruitedCrewCount,
                    cfg.Crew.MaxActiveSlots);
                return false;
            }

            if (profile.Credits < role.HireCostCredits)
            {
                reason = CrewFailureReason.InsufficientCredits;
                reasonDe = string.Format(
                    CultureInfo.InvariantCulture,
                    "Nicht genug Credits ({0} CR benötigt, {1} CR vorhanden).",
                    role.HireCostCredits,
                    profile.Credits);
                return false;
            }

            return true;
        }

        public static CrewActionResult TryHireRole(PlayerProfileState profile, string roleId, CrewAndSkillsConfig config)
        {
            CrewAndSkillsConfig cfg = config ?? CrewAndSkillsConfig.Default();
            if (!CanHireRole(profile, roleId, cfg, out CrewFailureReason reason, out string reasonDe))
            {
                return new CrewActionResult(false, reason, roleId, 0, reasonDe);
            }

            CrewRoleDefinition role = cfg.Crew.FindById(roleId);
            bool hadNoCrewBefore = profile.RecruitedCrewCount == 0;

            if (!profile.TrySpendCredits(role.HireCostCredits))
            {
                return new CrewActionResult(false, CrewFailureReason.InsufficientCredits, role.RoleId, 0, "Nicht genug Credits.");
            }

            profile.AddCrewRole(role.RoleId);
            if (hadNoCrewBefore)
            {
                profile.SetCrewUndersupplied(false);
            }

            string msg = profile.IsCrewUndersupplied
                ? string.Format(CultureInfo.InvariantCulture, "{0} ({1}) rekrutiert (-{2} CR). Crew ist unterversorgt — bitte nachversorgen!", role.DisplayName, role.RoleTitle, role.HireCostCredits)
                : string.Format(CultureInfo.InvariantCulture, "{0} ({1}) rekrutiert (-{2} CR). Boni sofort aktiv!", role.DisplayName, role.RoleTitle, role.HireCostCredits);

            return new CrewActionResult(true, CrewFailureReason.None, role.RoleId, -role.HireCostCredits, msg);
        }

        public static CrewActionResult TryDismissRole(PlayerProfileState profile, string roleId, CrewAndSkillsConfig config)
        {
            if (profile == null)
            {
                return new CrewActionResult(false, CrewFailureReason.InvalidProfile, roleId, 0, "Kein aktives Profil geladen.");
            }

            CrewAndSkillsConfig cfg = config ?? CrewAndSkillsConfig.Default();
            CrewRoleDefinition role = cfg.Crew.FindById(roleId);
            if (role == null)
            {
                return new CrewActionResult(false, CrewFailureReason.RoleNotFound, roleId, 0, "Unbekannte Crew-Rolle.");
            }

            if (!profile.HasCrewRole(role.RoleId))
            {
                return new CrewActionResult(false, CrewFailureReason.NotRecruited, role.RoleId, 0,
                    string.Format(CultureInfo.InvariantCulture, "{0} ist aktuell nicht rekrutiert.", role.DisplayName));
            }

            profile.RemoveCrewRole(role.RoleId);
            if (profile.RecruitedCrewCount == 0)
            {
                profile.SetCrewUndersupplied(false);
            }

            return new CrewActionResult(
                true,
                CrewFailureReason.None,
                role.RoleId,
                0,
                string.Format(CultureInfo.InvariantCulture, "{0} ({1}) aus der Bunker-Crew entlassen.", role.DisplayName, role.RoleTitle));
        }

        /// <summary>
        /// Deterministically consumes post-raid rations from Stash + StashGrid after every completed raid (extraction or death).
        /// If rations are sufficient, Crew stays SUPPLIED (bonuses active).
        /// If rations are insufficient, nothing is partially consumed and Crew transitions to UNDERSUPPLIED (bonuses paused, NPCs kept).
        /// </summary>
        public static CrewUpkeepResult ConsumePostRaidUpkeep(PlayerProfileState profile, CrewAndSkillsConfig config)
        {
            CrewAndSkillsConfig cfg = config ?? CrewAndSkillsConfig.Default();
            if (profile == null || profile.RecruitedCrewCount <= 0)
            {
                profile?.SetCrewUndersupplied(false);
                return new CrewUpkeepResult(
                    consumed: false,
                    statusAfter: CrewSupplyStatus.NoCrew,
                    foodRequired: 0,
                    waterRequired: 0,
                    foodConsumed: 0,
                    waterConsumed: 0,
                    foodAvailable: profile != null ? profile.Stash.GetCount(cfg.Crew.FoodItemId) : 0,
                    waterAvailable: profile != null ? profile.Stash.GetCount(cfg.Crew.WaterItemId) : 0,
                    messageDe: "Keine aktive NPC-Crew — kein Rationsverbrauch.");
            }

            profile.ReconcileStashGridWithLegacyContainer();
            CrewUpkeepRequirement req = ComputeUpkeepRequirement(profile, cfg);
            int availFood = profile.Stash.GetCount(req.FoodItemId);
            int availWater = profile.Stash.GetCount(req.WaterItemId);

            if (availFood >= req.FoodCount && availWater >= req.WaterCount)
            {
                if (req.FoodCount > 0)
                {
                    profile.TryRemoveFromStash(req.FoodItemId, req.FoodCount);
                }

                if (req.WaterCount > 0)
                {
                    profile.TryRemoveFromStash(req.WaterItemId, req.WaterCount);
                }

                profile.SetCrewUndersupplied(false);
                string okMsg = string.Format(
                    CultureInfo.InvariantCulture,
                    "Crew versorgt: -{0} Konserven, -{1} Wasser verbraucht. Alle Boni bleiben aktiv.",
                    req.FoodCount,
                    req.WaterCount);
                return new CrewUpkeepResult(
                    consumed: true,
                    statusAfter: CrewSupplyStatus.Supplied,
                    foodRequired: req.FoodCount,
                    waterRequired: req.WaterCount,
                    foodConsumed: req.FoodCount,
                    waterConsumed: req.WaterCount,
                    foodAvailable: profile.Stash.GetCount(req.FoodItemId),
                    waterAvailable: profile.Stash.GetCount(req.WaterItemId),
                    messageDe: okMsg);
            }

            profile.SetCrewUndersupplied(true);
            string warnMsg = string.Format(
                CultureInfo.InvariantCulture,
                "CREW UNTERVERSORGT! Benötigt {0} Konserven ({1} im Stash) & {2} Wasser ({3} im Stash). Boni pausiert bis Nachversorgung.",
                req.FoodCount,
                availFood,
                req.WaterCount,
                availWater);
            return new CrewUpkeepResult(
                consumed: false,
                statusAfter: CrewSupplyStatus.Undersupplied,
                foodRequired: req.FoodCount,
                waterRequired: req.WaterCount,
                foodConsumed: 0,
                waterConsumed: 0,
                foodAvailable: availFood,
                waterAvailable: availWater,
                messageDe: warnMsg);
        }

        public static bool CanResupplyCrew(
            PlayerProfileState profile,
            CrewAndSkillsConfig config,
            out CrewFailureReason reason,
            out string reasonDe)
        {
            reason = CrewFailureReason.None;
            reasonDe = string.Empty;

            if (profile == null)
            {
                reason = CrewFailureReason.InvalidProfile;
                reasonDe = "Kein aktives Profil geladen.";
                return false;
            }

            if (profile.RecruitedCrewCount <= 0 || !profile.IsCrewUndersupplied)
            {
                reason = CrewFailureReason.NotUndersupplied;
                reasonDe = "Crew ist bereits vollständig versorgt.";
                return false;
            }

            CrewAndSkillsConfig cfg = config ?? CrewAndSkillsConfig.Default();
            CrewUpkeepRequirement req = ComputeUpkeepRequirement(profile, cfg);
            int availFood = profile.Stash.GetCount(req.FoodItemId);
            int availWater = profile.Stash.GetCount(req.WaterItemId);

            if (availFood < req.FoodCount || availWater < req.WaterCount)
            {
                reason = CrewFailureReason.InsufficientRations;
                reasonDe = string.Format(
                    CultureInfo.InvariantCulture,
                    "Vorräte im Stash reichen nicht: Konserven {0}/{1}, Wasser {2}/{3}.",
                    availFood,
                    req.FoodCount,
                    availWater,
                    req.WaterCount);
                return false;
            }

            return true;
        }

        public static CrewActionResult TryResupplyCrew(PlayerProfileState profile, CrewAndSkillsConfig config)
        {
            CrewAndSkillsConfig cfg = config ?? CrewAndSkillsConfig.Default();
            if (!CanResupplyCrew(profile, cfg, out CrewFailureReason reason, out string reasonDe))
            {
                return new CrewActionResult(false, reason, string.Empty, 0, reasonDe);
            }

            profile.ReconcileStashGridWithLegacyContainer();
            CrewUpkeepRequirement req = ComputeUpkeepRequirement(profile, cfg);
            if (req.FoodCount > 0)
            {
                profile.TryRemoveFromStash(req.FoodItemId, req.FoodCount);
            }

            if (req.WaterCount > 0)
            {
                profile.TryRemoveFromStash(req.WaterItemId, req.WaterCount);
            }

            profile.SetCrewUndersupplied(false);
            string msg = string.Format(
                CultureInfo.InvariantCulture,
                "Crew nachversorgt (-{0} Konserven, -{1} Wasser). Alle Crew-Boni sind wieder AKTIV!",
                req.FoodCount,
                req.WaterCount);
            return new CrewActionResult(true, CrewFailureReason.None, string.Empty, 0, msg);
        }
    }
}
