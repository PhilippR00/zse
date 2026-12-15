using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSE.Core.Simulation
{
    public enum SkillDiscipline
    {
        StealthAndSurvival = 0,
        CombatAndWeapons = 1,
        ScavengingAndTech = 2
    }

    public enum SkillActionFailureReason
    {
        None = 0,
        InvalidProfile = 1,
        SkillNotFound = 2,
        AlreadyMaxRank = 3,
        NoSkillPointsAvailable = 4,
        NoAllocatedSkills = 5,
        InsufficientCredits = 6
    }

    public readonly struct SkillRankSaveData
    {
        public string SkillId { get; }
        public int Rank { get; }

        public SkillRankSaveData(string skillId, int rank)
        {
            SkillId = skillId != null ? skillId.Trim() : string.Empty;
            Rank = Math.Max(0, rank);
        }
    }

    [Serializable]
    public sealed class SkillDefinitionConfigData
    {
        public string skillId = string.Empty;
        public string discipline = "StealthAndSurvival";
        public string displayName = string.Empty;
        public string description = string.Empty;
        public string effectPerRankDe = string.Empty;
        public int maxRank = 3;

        public float movementNoiseReductionPerRank;
        public float sprintStaminaReductionPerRank;
        public double infectionTimerBonusSecondsPerRank;
        public float meleeDamageBonusPerRank;
        public float firearmDamageBonusPerRank;
        public float bowDamageBonusPerRank;
        public float reloadSpeedBonusPerRank;
        public float armStaminaCostReductionPerRank;
        public float raidXpBonusPerRank;
        public float itemUseDurationReductionPerRank;
        public float healAmountBonusPerRank;
        public float bleedChanceReductionPerRank;
        public float traderSellPriceBonusPerRank;
        public float bunkerAndVehicleCostDiscountPerRank;
    }

    [Serializable]
    public sealed class CrewAndSkillsConfigData
    {
        public int xpPerPlayerLevel = 500;
        public int startingSkillPointsAtLevel1 = 1;
        public int skillPointsPerLevelUp = 1;
        public int respecCostCredits = 150;
        public CrewConfigData crew = new CrewConfigData();
        public SkillDefinitionConfigData[] skills = Array.Empty<SkillDefinitionConfigData>();
    }

    public sealed class SkillDefinition
    {
        public string SkillId { get; }
        public SkillDiscipline Discipline { get; }
        public string DisplayName { get; }
        public string Description { get; }
        public string EffectPerRankDe { get; }
        public int MaxRank { get; }

        public float MovementNoiseReductionPerRank { get; }
        public float SprintStaminaReductionPerRank { get; }
        public double InfectionTimerBonusSecondsPerRank { get; }
        public float MeleeDamageBonusPerRank { get; }
        public float FirearmDamageBonusPerRank { get; }
        public float BowDamageBonusPerRank { get; }
        public float ReloadSpeedBonusPerRank { get; }
        public float ArmStaminaCostReductionPerRank { get; }
        public float RaidXpBonusPerRank { get; }
        public float ItemUseDurationReductionPerRank { get; }
        public float HealAmountBonusPerRank { get; }
        public float BleedChanceReductionPerRank { get; }
        public float TraderSellPriceBonusPerRank { get; }
        public float BunkerAndVehicleCostDiscountPerRank { get; }

        public SkillDefinition(SkillDefinitionConfigData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (string.IsNullOrWhiteSpace(data.skillId))
            {
                throw new ArgumentException("SkillId must not be empty.", nameof(data));
            }

            SkillId = data.skillId.Trim();
            Discipline = ParseDiscipline(data.discipline);
            DisplayName = string.IsNullOrWhiteSpace(data.displayName) ? SkillId : data.displayName.Trim();
            Description = data.description?.Trim() ?? string.Empty;
            EffectPerRankDe = data.effectPerRankDe?.Trim() ?? string.Empty;
            MaxRank = Math.Clamp(data.maxRank <= 0 ? 3 : data.maxRank, 1, 5);

            MovementNoiseReductionPerRank = Math.Clamp(data.movementNoiseReductionPerRank, 0f, 0.30f);
            SprintStaminaReductionPerRank = Math.Clamp(data.sprintStaminaReductionPerRank, 0f, 0.30f);
            InfectionTimerBonusSecondsPerRank = Math.Max(0.0, data.infectionTimerBonusSecondsPerRank);
            MeleeDamageBonusPerRank = Math.Clamp(data.meleeDamageBonusPerRank, 0f, 0.50f);
            FirearmDamageBonusPerRank = Math.Clamp(data.firearmDamageBonusPerRank, 0f, 0.50f);
            BowDamageBonusPerRank = Math.Clamp(data.bowDamageBonusPerRank, 0f, 0.50f);
            ReloadSpeedBonusPerRank = Math.Clamp(data.reloadSpeedBonusPerRank, 0f, 0.25f);
            ArmStaminaCostReductionPerRank = Math.Clamp(data.armStaminaCostReductionPerRank, 0f, 0.25f);
            RaidXpBonusPerRank = Math.Clamp(data.raidXpBonusPerRank, 0f, 0.50f);
            ItemUseDurationReductionPerRank = Math.Clamp(data.itemUseDurationReductionPerRank, 0f, 0.25f);
            HealAmountBonusPerRank = Math.Clamp(data.healAmountBonusPerRank, 0f, 0.50f);
            BleedChanceReductionPerRank = Math.Clamp(data.bleedChanceReductionPerRank, 0f, 0.25f);
            TraderSellPriceBonusPerRank = Math.Clamp(data.traderSellPriceBonusPerRank, 0f, 0.30f);
            BunkerAndVehicleCostDiscountPerRank = Math.Clamp(data.bunkerAndVehicleCostDiscountPerRank, 0f, 0.20f);
        }

        public static SkillDiscipline ParseDiscipline(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return SkillDiscipline.StealthAndSurvival;
            }

            if (Enum.TryParse(raw.Trim(), ignoreCase: true, out SkillDiscipline parsed))
            {
                return parsed;
            }

            return SkillDiscipline.StealthAndSurvival;
        }
    }

    public sealed class CrewAndSkillsConfig
    {
        private readonly Dictionary<string, SkillDefinition> _skillsById =
            new Dictionary<string, SkillDefinition>(StringComparer.Ordinal);
        private readonly List<SkillDefinition> _skills = new List<SkillDefinition>();

        public int XpPerPlayerLevel { get; }
        public int StartingSkillPointsAtLevel1 { get; }
        public int SkillPointsPerLevelUp { get; }
        public int RespecCostCredits { get; }
        public CrewConfig Crew { get; }
        public IReadOnlyList<SkillDefinition> Skills => _skills;

        private CrewAndSkillsConfig(CrewAndSkillsConfigData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));

            XpPerPlayerLevel = Math.Max(100, data.xpPerPlayerLevel <= 0 ? 500 : data.xpPerPlayerLevel);
            StartingSkillPointsAtLevel1 = Math.Max(0, data.startingSkillPointsAtLevel1);
            SkillPointsPerLevelUp = Math.Max(1, data.skillPointsPerLevelUp <= 0 ? 1 : data.skillPointsPerLevelUp);
            RespecCostCredits = Math.Max(0, data.respecCostCredits);
            Crew = new CrewConfig(data.crew ?? new CrewConfigData());

            if (data.skills != null)
            {
                for (int i = 0; i < data.skills.Length; i++)
                {
                    SkillDefinitionConfigData entry = data.skills[i];
                    if (entry == null || string.IsNullOrWhiteSpace(entry.skillId))
                    {
                        continue;
                    }

                    var def = new SkillDefinition(entry);
                    if (!_skillsById.ContainsKey(def.SkillId))
                    {
                        _skillsById[def.SkillId] = def;
                        _skills.Add(def);
                    }
                }
            }
        }

        public int ComputePlayerLevel(int xp)
        {
            return (Math.Max(0, xp) / XpPerPlayerLevel) + 1;
        }

        public int ComputeTotalEarnedSkillPoints(int xp)
        {
            int level = ComputePlayerLevel(xp);
            return StartingSkillPointsAtLevel1 + ((level - 1) * SkillPointsPerLevelUp);
        }

        public SkillDefinition FindSkillById(string skillId)
        {
            if (string.IsNullOrWhiteSpace(skillId))
            {
                return null;
            }

            return _skillsById.TryGetValue(skillId.Trim(), out SkillDefinition def) ? def : null;
        }

        public List<SkillDefinition> GetSkillsByDiscipline(SkillDiscipline discipline)
        {
            var list = new List<SkillDefinition>(3);
            for (int i = 0; i < _skills.Count; i++)
            {
                if (_skills[i].Discipline == discipline)
                {
                    list.Add(_skills[i]);
                }
            }

            return list;
        }

        public static CrewAndSkillsConfig FromData(CrewAndSkillsConfigData data) => new CrewAndSkillsConfig(data);

        public static CrewAndSkillsConfig Default()
        {
            return new CrewAndSkillsConfig(new CrewAndSkillsConfigData
            {
                xpPerPlayerLevel = 500,
                startingSkillPointsAtLevel1 = 1,
                skillPointsPerLevelUp = 1,
                respecCostCredits = 150,
                crew = new CrewConfigData
                {
                    maxActiveSlots = 4,
                    foodItemId = "loot_canned_food",
                    waterItemId = "loot_water_bottle",
                    roles = new[]
                    {
                        new CrewRoleConfigData
                        {
                            roleId = "crew_medic",
                            roleType = "Medic",
                            displayName = "Dr. Lukas Weber",
                            roleTitle = "Arzt",
                            specialty = "Quarantäne-Medizin & Trauma-Stabilisierung",
                            description = "Senkt Hub-Infektionsbehandlungskosten zusätzlich um 20 %, verstärkt Feld-Heilung im Raid (+15 %) und stabilisiert den Infektions-Countdown (+30 s).",
                            bonusSummaryDe = "-20% Hub-Behandlung · +15% Heilung · +30s Infektions-Timer",
                            hireCostCredits = 320,
                            foodPerRaid = 1,
                            waterPerRaid = 0,
                            hubTreatmentCostDiscountRatio = 0.20f,
                            healAmountBonusRatio = 0.15f,
                            infectionTimerBonusSeconds = 30.0
                        },
                        new CrewRoleConfigData
                        {
                            roleId = "crew_weapons",
                            roleType = "WeaponSpecialist",
                            displayName = "Klara Novak",
                            roleTitle = "Waffenspezialist",
                            specialty = "Ballistik, Nahkampf-Wartung & Nachlade-Drill",
                            description = "Wartet Schuss-, Bogen- und Nahkampfwaffen zwischen Einsätzen: +10 % 9mm-, Bogen- & Brechstangen-Schaden sowie 10 % schnelleres Nachladen.",
                            bonusSummaryDe = "+10% Waffen-, Bogen- & Nahkampfschaden · -10% Nachladezeit",
                            hireCostCredits = 350,
                            foodPerRaid = 0,
                            waterPerRaid = 1,
                            firearmDamageBonusRatio = 0.10f,
                            meleeDamageBonusRatio = 0.10f,
                            bowDamageBonusRatio = 0.10f,
                            reloadSpeedBonusRatio = 0.10f
                        },
                        new CrewRoleConfigData
                        {
                            roleId = "crew_armor",
                            roleType = "ArmorSpecialist",
                            displayName = "Sven Richter",
                            roleTitle = "Rüstungsspezialist",
                            specialty = "Biss-Schutzplatten & Stichschutz-Polsterung",
                            description = "Verstärkt Jacken- und Westen-Layer gegen Zombie-Bisse: -12 % erlittener Zombie-Schaden und -15 % Blutungs-Chance im Raid.",
                            bonusSummaryDe = "-12% Zombie-Schaden · -15% Blutungs-Chance",
                            hireCostCredits = 360,
                            foodPerRaid = 1,
                            waterPerRaid = 0,
                            incomingDamageReductionRatio = 0.12f,
                            bleedChanceReduction = 0.15f
                        },
                        new CrewRoleConfigData
                        {
                            roleId = "crew_cook",
                            roleType = "Cook",
                            displayName = "Hannah Beck",
                            roleTitle = "Koch",
                            specialty = "Bunker-Küche & Einsatz-Rationierung",
                            description = "Bereitet nährreiche Vor-Raid-Rationen zu (-15 % Hunger- & Durst-Abbau im Raid) und spart pro Raid 1 Konserve im Crew-Unterhalt.",
                            bonusSummaryDe = "-15% Hunger/Durst im Raid · -1 Konserve Crew-Unterhalt",
                            hireCostCredits = 280,
                            foodPerRaid = 0,
                            waterPerRaid = 1,
                            hungerThirstDrainReductionRatio = 0.15f,
                            crewFoodRationSavings = 1
                        },
                        new CrewRoleConfigData
                        {
                            roleId = "crew_mechanic",
                            roleType = "Mechanic",
                            displayName = "Marek Kowalski",
                            roleTitle = "Mechaniker",
                            specialty = "Technik-Verwertung, Werkbank & Fuhrpark",
                            description = "Prüft geborgene Elektronik, Schrott & Fahrzeugteile für +15 % Händler-Ankaufswert und senkt Bunker-/Fahrzeug-Credit-Kosten um 10 %.",
                            bonusSummaryDe = "+15% Technik/Schrott-Erlös · -10% Bunker-/KFZ-Kosten",
                            hireCostCredits = 340,
                            foodPerRaid = 1,
                            waterPerRaid = 0,
                            techAndLootSellPriceBonusRatio = 0.15f,
                            bunkerAndVehicleCostDiscountRatio = 0.10f
                        }
                    }
                },
                skills = new[]
                {
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_silent_step",
                        discipline = "StealthAndSurvival",
                        displayName = "Lautloser Schritt",
                        description = "Reduziert den Bewegungs-Lärmradius beim Gehen und Sprinten um 10 % pro Rang.",
                        effectPerRankDe = "-10 % Bewegungs-Lärmradius / Rang",
                        maxRank = 3,
                        movementNoiseReductionPerRank = 0.10f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_stamina_economy",
                        discipline = "StealthAndSurvival",
                        displayName = "Ausdauer-Ökonomie",
                        description = "Senkt den Lauf- & Überlast-Stamina-Verbrauch beim Sprinten um 10 % pro Rang.",
                        effectPerRankDe = "-10 % Lauf-/Überlast-Stamina / Rang",
                        maxRank = 3,
                        sprintStaminaReductionPerRank = 0.10f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_infection_resistance",
                        discipline = "StealthAndSurvival",
                        displayName = "Infektions-Resistenz",
                        description = "Verlängert den In-Raid-Infektions-Countdown nach einem Biss um +25 Sekunden pro Rang.",
                        effectPerRankDe = "+25 s Infektions-Countdown / Rang",
                        maxRank = 3,
                        infectionTimerBonusSecondsPerRank = 25.0
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_crowbar_impact",
                        discipline = "CombatAndWeapons",
                        displayName = "Brechstangen-Wucht",
                        description = "Erhöht den Nahkampf-Schaden der Brechstange um +10 % pro Rang.",
                        effectPerRankDe = "+10 % Nahkampf-Schaden / Rang",
                        maxRank = 3,
                        meleeDamageBonusPerRank = 0.10f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_pistol_control",
                        discipline = "CombatAndWeapons",
                        displayName = "9mm-Rückstoßkontrolle",
                        description = "Erhöht 9mm-Schaden um +8 % und verkürzt die Nachladezeit um 8 % pro Rang.",
                        effectPerRankDe = "+8 % 9mm-Schaden · -8 % Nachladezeit / Rang",
                        maxRank = 3,
                        firearmDamageBonusPerRank = 0.08f,
                        reloadSpeedBonusPerRank = 0.08f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_bow_precision",
                        discipline = "CombatAndWeapons",
                        displayName = "Bogen-Präzision",
                        description = "Senkt den Kampf-/Arm-Stamina-Verbrauch (Bogen & Nahkampf) um 10 % und erhöht Bogen-Schaden um +8 % pro Rang.",
                        effectPerRankDe = "-10 % Arm-Stamina · +8 % Bogen-Schaden / Rang",
                        maxRank = 3,
                        armStaminaCostReductionPerRank = 0.10f,
                        bowDamageBonusPerRank = 0.08f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_fast_scavenge",
                        discipline = "ScavengingAndTech",
                        displayName = "Schnelles Durchsuchen",
                        description = "Erhöht Raid-XP-Ertrag um +10 % und verkürzt die Item-Anwendungszeit im Raid um 12 % pro Rang.",
                        effectPerRankDe = "+10 % Raid-XP · -12 % Item-Anwendungszeit / Rang",
                        maxRank = 3,
                        raidXpBonusPerRank = 0.10f,
                        itemUseDurationReductionPerRank = 0.12f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_field_repair",
                        discipline = "ScavengingAndTech",
                        displayName = "Feld-Reparatur",
                        description = "Verstärkt Med-/Heilwirkung um +12 % und senkt die Blutungs-Chance bei Bissen um 6 % pro Rang.",
                        effectPerRankDe = "+12 % Heilwirkung · -6 % Blutungs-Chance / Rang",
                        maxRank = 3,
                        healAmountBonusPerRank = 0.12f,
                        bleedChanceReductionPerRank = 0.06f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_vehicle_mechanics",
                        discipline = "ScavengingAndTech",
                        displayName = "Fahrzeug-Mechanik",
                        description = "Erhöht Händler-Verkaufserlöse um +6 % und senkt Bunker-/Fahrzeug-Credit-Kosten um 6 % pro Rang.",
                        effectPerRankDe = "+6 % Händler-Erlös · -6 % Bunker-/KFZ-Kosten / Rang",
                        maxRank = 3,
                        traderSellPriceBonusPerRank = 0.06f,
                        bunkerAndVehicleCostDiscountPerRank = 0.06f
                    }
                }
            });
        }
    }

    public readonly struct SkillPointSummary
    {
        public int PlayerLevel { get; }
        public int TotalEarnedPoints { get; }
        public int SpentPoints { get; }
        public int AvailablePoints { get; }

        public SkillPointSummary(int playerLevel, int totalEarnedPoints, int spentPoints)
        {
            PlayerLevel = Math.Max(1, playerLevel);
            TotalEarnedPoints = Math.Max(0, totalEarnedPoints);
            SpentPoints = Math.Max(0, spentPoints);
            AvailablePoints = Math.Max(0, TotalEarnedPoints - SpentPoints);
        }
    }

    public sealed class SkillActionResult
    {
        public bool Succeeded { get; }
        public SkillActionFailureReason FailureReason { get; }
        public string SkillId { get; }
        public int NewRank { get; }
        public int AvailablePointsAfter { get; }
        public int CreditsDelta { get; }
        public string MessageDe { get; }

        public SkillActionResult(
            bool succeeded,
            SkillActionFailureReason failureReason,
            string skillId,
            int newRank,
            int availablePointsAfter,
            int creditsDelta,
            string messageDe)
        {
            Succeeded = succeeded;
            FailureReason = failureReason;
            SkillId = skillId ?? string.Empty;
            NewRank = Math.Max(0, newRank);
            AvailablePointsAfter = Math.Max(0, availablePointsAfter);
            CreditsDelta = creditsDelta;
            MessageDe = messageDe ?? string.Empty;
        }
    }

    /// <summary>
    /// Single pure-C# modifier aggregator combining active, SUPPLIED NPC Hub Crew roles
    /// and invested Character Skilltree ranks. Applied deterministically in Hub economy
    /// (ZseGameApp / TraderService / BunkerProgressionService) and in-raid simulation
    /// (CombatSystem, SurvivalSystem, InfectionSystem, HubRaidSession).
    /// </summary>
    public sealed class PlayerProgressionModifiers
    {
        public static PlayerProgressionModifiers Identity => new PlayerProgressionModifiers();

        public bool CrewBonusesActive { get; }
        public int ActiveSuppliedCrewCount { get; }
        public int TotalInvestedSkillRanks { get; }

        public float HubTreatmentCostMultiplier { get; } = 1.0f;
        public float TraderSellPriceGeneralMultiplier { get; } = 1.0f;
        public float TraderSellPriceLootBonusRatio { get; } = 0.0f;
        public float BunkerAndVehicleCreditCostMultiplier { get; } = 1.0f;

        public float MeleeDamageMultiplier { get; } = 1.0f;
        public float FirearmDamageMultiplier { get; } = 1.0f;
        public float BowDamageMultiplier { get; } = 1.0f;
        public float ReloadDurationMultiplier { get; } = 1.0f;
        public float CombatArmStaminaCostMultiplier { get; } = 1.0f;
        public float MovementNoiseRadiusMultiplier { get; } = 1.0f;
        public float SprintStaminaDrainMultiplier { get; } = 1.0f;
        public float IncomingDamageMultiplier { get; } = 1.0f;
        public float BiteBleedChanceReduction { get; } = 0.0f;
        public float HungerThirstDrainMultiplier { get; } = 1.0f;
        public double InfectionTimerBonusSeconds { get; } = 0.0;
        public float HealAmountMultiplier { get; } = 1.0f;
        public float ItemUseDurationMultiplier { get; } = 1.0f;
        public float RaidXpRewardMultiplier { get; } = 1.0f;

        private PlayerProgressionModifiers()
        {
        }

        private PlayerProgressionModifiers(
            bool crewBonusesActive,
            int activeSuppliedCrewCount,
            int totalInvestedSkillRanks,
            float hubTreatmentCostMultiplier,
            float traderSellPriceGeneralMultiplier,
            float traderSellPriceLootBonusRatio,
            float bunkerAndVehicleCreditCostMultiplier,
            float meleeDamageMultiplier,
            float firearmDamageMultiplier,
            float bowDamageMultiplier,
            float reloadDurationMultiplier,
            float combatArmStaminaCostMultiplier,
            float movementNoiseRadiusMultiplier,
            float sprintStaminaDrainMultiplier,
            float incomingDamageMultiplier,
            float biteBleedChanceReduction,
            float hungerThirstDrainMultiplier,
            double infectionTimerBonusSeconds,
            float healAmountMultiplier,
            float itemUseDurationMultiplier,
            float raidXpRewardMultiplier)
        {
            CrewBonusesActive = crewBonusesActive;
            ActiveSuppliedCrewCount = activeSuppliedCrewCount;
            TotalInvestedSkillRanks = totalInvestedSkillRanks;
            HubTreatmentCostMultiplier = Math.Clamp(hubTreatmentCostMultiplier, 0.40f, 1.0f);
            TraderSellPriceGeneralMultiplier = Math.Clamp(traderSellPriceGeneralMultiplier, 1.0f, 2.0f);
            TraderSellPriceLootBonusRatio = Math.Clamp(traderSellPriceLootBonusRatio, 0.0f, 1.0f);
            BunkerAndVehicleCreditCostMultiplier = Math.Clamp(bunkerAndVehicleCreditCostMultiplier, 0.55f, 1.0f);
            MeleeDamageMultiplier = Math.Clamp(meleeDamageMultiplier, 1.0f, 2.5f);
            FirearmDamageMultiplier = Math.Clamp(firearmDamageMultiplier, 1.0f, 2.5f);
            BowDamageMultiplier = Math.Clamp(bowDamageMultiplier, 1.0f, 2.5f);
            ReloadDurationMultiplier = Math.Clamp(reloadDurationMultiplier, 0.50f, 1.0f);
            CombatArmStaminaCostMultiplier = Math.Clamp(combatArmStaminaCostMultiplier, 0.50f, 1.0f);
            MovementNoiseRadiusMultiplier = Math.Clamp(movementNoiseRadiusMultiplier, 0.50f, 1.0f);
            SprintStaminaDrainMultiplier = Math.Clamp(sprintStaminaDrainMultiplier, 0.50f, 1.0f);
            IncomingDamageMultiplier = Math.Clamp(incomingDamageMultiplier, 0.50f, 1.0f);
            BiteBleedChanceReduction = Math.Clamp(biteBleedChanceReduction, 0.0f, 0.85f);
            HungerThirstDrainMultiplier = Math.Clamp(hungerThirstDrainMultiplier, 0.50f, 1.0f);
            InfectionTimerBonusSeconds = Math.Max(0.0, infectionTimerBonusSeconds);
            HealAmountMultiplier = Math.Clamp(healAmountMultiplier, 1.0f, 2.5f);
            ItemUseDurationMultiplier = Math.Clamp(itemUseDurationMultiplier, 0.45f, 1.0f);
            RaidXpRewardMultiplier = Math.Clamp(raidXpRewardMultiplier, 1.0f, 2.5f);
        }

        public static PlayerProgressionModifiers Compute(PlayerProfileState profile, CrewAndSkillsConfig config)
        {
            if (profile == null)
            {
                return Identity;
            }

            CrewAndSkillsConfig cfg = config ?? CrewAndSkillsConfig.Default();

            float treatmentDiscount = 0f;
            float traderSellGeneralBonus = 0f;
            float traderSellLootBonus = 0f;
            float bunkerCostDiscount = 0f;
            float meleeBonus = 0f;
            float firearmBonus = 0f;
            float bowBonus = 0f;
            float reloadSpeedBonus = 0f;
            float armStaminaReduction = 0f;
            float moveNoiseReduction = 0f;
            float sprintStaminaReduction = 0f;
            float incomingDmgReduction = 0f;
            float bleedReduction = 0f;
            float hungerThirstReduction = 0f;
            double infectionTimerBonus = 0.0;
            float healBonus = 0f;
            float itemUseReduction = 0f;
            float raidXpBonus = 0f;

            // 1. Active NPC Hub Crew bonuses (ONLY active when supplied!)
            bool crewSupplied = profile.RecruitedCrewCount > 0 && !profile.IsCrewUndersupplied;
            int suppliedCrewCount = 0;
            if (crewSupplied)
            {
                for (int i = 0; i < cfg.Crew.Roles.Count; i++)
                {
                    CrewRoleDefinition role = cfg.Crew.Roles[i];
                    if (!profile.HasCrewRole(role.RoleId))
                    {
                        continue;
                    }

                    suppliedCrewCount++;
                    treatmentDiscount += role.HubTreatmentCostDiscountRatio;
                    healBonus += role.HealAmountBonusRatio;
                    infectionTimerBonus += role.InfectionTimerBonusSeconds;
                    firearmBonus += role.FirearmDamageBonusRatio;
                    meleeBonus += role.MeleeDamageBonusRatio;
                    bowBonus += role.BowDamageBonusRatio;
                    reloadSpeedBonus += role.ReloadSpeedBonusRatio;
                    incomingDmgReduction += role.IncomingDamageReductionRatio;
                    bleedReduction += role.BleedChanceReduction;
                    hungerThirstReduction += role.HungerThirstDrainReductionRatio;
                    traderSellLootBonus += role.TechAndLootSellPriceBonusRatio;
                    bunkerCostDiscount += role.BunkerAndVehicleCostDiscountRatio;
                }
            }

            // 2. Permanent Character Skilltree ranks (always active)
            int totalSkillRanks = 0;
            for (int i = 0; i < cfg.Skills.Count; i++)
            {
                SkillDefinition skill = cfg.Skills[i];
                int rank = Math.Clamp(profile.GetSkillRank(skill.SkillId), 0, skill.MaxRank);
                if (rank <= 0)
                {
                    continue;
                }

                totalSkillRanks += rank;
                moveNoiseReduction += skill.MovementNoiseReductionPerRank * rank;
                sprintStaminaReduction += skill.SprintStaminaReductionPerRank * rank;
                infectionTimerBonus += skill.InfectionTimerBonusSecondsPerRank * rank;
                meleeBonus += skill.MeleeDamageBonusPerRank * rank;
                firearmBonus += skill.FirearmDamageBonusPerRank * rank;
                bowBonus += skill.BowDamageBonusPerRank * rank;
                reloadSpeedBonus += skill.ReloadSpeedBonusPerRank * rank;
                armStaminaReduction += skill.ArmStaminaCostReductionPerRank * rank;
                raidXpBonus += skill.RaidXpBonusPerRank * rank;
                itemUseReduction += skill.ItemUseDurationReductionPerRank * rank;
                healBonus += skill.HealAmountBonusPerRank * rank;
                bleedReduction += skill.BleedChanceReductionPerRank * rank;
                traderSellGeneralBonus += skill.TraderSellPriceBonusPerRank * rank;
                bunkerCostDiscount += skill.BunkerAndVehicleCostDiscountPerRank * rank;
            }

            return new PlayerProgressionModifiers(
                crewBonusesActive: crewSupplied && suppliedCrewCount > 0,
                activeSuppliedCrewCount: suppliedCrewCount,
                totalInvestedSkillRanks: totalSkillRanks,
                hubTreatmentCostMultiplier: 1.0f - treatmentDiscount,
                traderSellPriceGeneralMultiplier: 1.0f + traderSellGeneralBonus,
                traderSellPriceLootBonusRatio: traderSellLootBonus,
                bunkerAndVehicleCreditCostMultiplier: 1.0f - bunkerCostDiscount,
                meleeDamageMultiplier: 1.0f + meleeBonus,
                firearmDamageMultiplier: 1.0f + firearmBonus,
                bowDamageMultiplier: 1.0f + bowBonus,
                reloadDurationMultiplier: 1.0f - reloadSpeedBonus,
                combatArmStaminaCostMultiplier: 1.0f - armStaminaReduction,
                movementNoiseRadiusMultiplier: 1.0f - moveNoiseReduction,
                sprintStaminaDrainMultiplier: 1.0f - sprintStaminaReduction,
                incomingDamageMultiplier: 1.0f - incomingDmgReduction,
                biteBleedChanceReduction: bleedReduction,
                hungerThirstDrainMultiplier: 1.0f - hungerThirstReduction,
                infectionTimerBonusSeconds: infectionTimerBonus,
                healAmountMultiplier: 1.0f + healBonus,
                itemUseDurationMultiplier: 1.0f - itemUseReduction,
                raidXpRewardMultiplier: 1.0f + raidXpBonus);
        }

        public int ApplyHubTreatmentDiscount(int baseCostCredits)
        {
            if (baseCostCredits <= 0)
            {
                return 0;
            }

            return Math.Max(1, (int)Math.Round(baseCostCredits * HubTreatmentCostMultiplier, MidpointRounding.AwayFromZero));
        }

        public float GetTraderSellPriceMultiplier(ItemCategory category)
        {
            float mul = TraderSellPriceGeneralMultiplier;
            if (category == ItemCategory.Loot)
            {
                mul += TraderSellPriceLootBonusRatio;
            }

            return mul;
        }

        public int ApplyBunkerAndVehicleCostDiscount(int baseCreditsCost)
        {
            if (baseCreditsCost <= 0)
            {
                return 0;
            }

            return Math.Max(1, (int)Math.Round(baseCreditsCost * BunkerAndVehicleCreditCostMultiplier, MidpointRounding.AwayFromZero));
        }

        public List<string> BuildActiveBonusSummaryLinesDe()
        {
            var lines = new List<string>(12);

            if (MeleeDamageMultiplier > 1.001f)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Nahkampf-Schaden: +{0:0} %", (MeleeDamageMultiplier - 1f) * 100f));
            }

            if (FirearmDamageMultiplier > 1.001f)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "9mm-Schaden: +{0:0} %", (FirearmDamageMultiplier - 1f) * 100f));
            }

            if (BowDamageMultiplier > 1.001f)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Bogen-Schaden: +{0:0} %", (BowDamageMultiplier - 1f) * 100f));
            }

            if (ReloadDurationMultiplier < 0.999f)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Nachladezeit: -{0:0} %", (1f - ReloadDurationMultiplier) * 100f));
            }

            if (CombatArmStaminaCostMultiplier < 0.999f)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Arm-Stamina / Angriff: -{0:0} %", (1f - CombatArmStaminaCostMultiplier) * 100f));
            }

            if (MovementNoiseRadiusMultiplier < 0.999f)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Bewegungs-Lärmradius: -{0:0} %", (1f - MovementNoiseRadiusMultiplier) * 100f));
            }

            if (SprintStaminaDrainMultiplier < 0.999f)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Sprint-/Überlast-Stamina: -{0:0} %", (1f - SprintStaminaDrainMultiplier) * 100f));
            }

            if (InfectionTimerBonusSeconds > 0.1)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Infektions-Timer: +{0:0} s", InfectionTimerBonusSeconds));
            }

            if (IncomingDamageMultiplier < 0.999f)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Zombie-Schaden: -{0:0} %", (1f - IncomingDamageMultiplier) * 100f));
            }

            if (BiteBleedChanceReduction > 0.001f)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Blutungs-Chance: -{0:0} %", BiteBleedChanceReduction * 100f));
            }

            if (HungerThirstDrainMultiplier < 0.999f)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Hunger-/Durst-Abbau: -{0:0} %", (1f - HungerThirstDrainMultiplier) * 100f));
            }

            if (HealAmountMultiplier > 1.001f)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Feld-Heilwirkung: +{0:0} %", (HealAmountMultiplier - 1f) * 100f));
            }

            if (ItemUseDurationMultiplier < 0.999f)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Item-Anwendungszeit: -{0:0} %", (1f - ItemUseDurationMultiplier) * 100f));
            }

            if (RaidXpRewardMultiplier > 1.001f)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Raid-XP-Ertrag: +{0:0} %", (RaidXpRewardMultiplier - 1f) * 100f));
            }

            if (HubTreatmentCostMultiplier < 0.999f)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Hub-Behandlung: -{0:0} %", (1f - HubTreatmentCostMultiplier) * 100f));
            }

            if (TraderSellPriceGeneralMultiplier > 1.001f || TraderSellPriceLootBonusRatio > 0.001f)
            {
                int generalPct = (int)Math.Round((TraderSellPriceGeneralMultiplier - 1f) * 100f);
                int lootPct = (int)Math.Round(((TraderSellPriceGeneralMultiplier + TraderSellPriceLootBonusRatio) - 1f) * 100f);
                if (TraderSellPriceLootBonusRatio > 0.001f && generalPct > 0)
                {
                    lines.Add(string.Format(CultureInfo.InvariantCulture, "Händler-Erlös: +{0} % (Technik/Loot +{1} %)", generalPct, lootPct));
                }
                else if (TraderSellPriceLootBonusRatio > 0.001f)
                {
                    lines.Add(string.Format(CultureInfo.InvariantCulture, "Technik/Loot-Erlös: +{0} %", lootPct));
                }
                else
                {
                    lines.Add(string.Format(CultureInfo.InvariantCulture, "Händler-Erlös: +{0} %", generalPct));
                }
            }

            if (BunkerAndVehicleCreditCostMultiplier < 0.999f)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Bunker-/KFZ-Kosten: -{0:0} %", (1f - BunkerAndVehicleCreditCostMultiplier) * 100f));
            }

            return lines;
        }
    }

    /// <summary>
    /// Pure deterministic Character Skilltree service (3 disciplines x 3 skills, ranks 0..3,
    /// deterministic XP-derived skill points, atomic allocation, optional credit respec).
    /// </summary>
    public static class SkillTreeSystem
    {
        public static SkillPointSummary ComputeSkillPoints(PlayerProfileState profile, CrewAndSkillsConfig config)
        {
            CrewAndSkillsConfig cfg = config ?? CrewAndSkillsConfig.Default();
            if (profile == null)
            {
                return new SkillPointSummary(1, cfg.StartingSkillPointsAtLevel1, 0);
            }

            int level = cfg.ComputePlayerLevel(profile.Xp);
            int totalEarned = cfg.ComputeTotalEarnedSkillPoints(profile.Xp);
            int spent = profile.GetTotalSpentSkillPoints(cfg);
            return new SkillPointSummary(level, totalEarned, spent);
        }

        public static bool CanAllocateSkill(
            PlayerProfileState profile,
            string skillId,
            CrewAndSkillsConfig config,
            out SkillActionFailureReason reason,
            out string reasonDe)
        {
            reason = SkillActionFailureReason.None;
            reasonDe = string.Empty;

            if (profile == null)
            {
                reason = SkillActionFailureReason.InvalidProfile;
                reasonDe = "Kein aktives Profil geladen.";
                return false;
            }

            CrewAndSkillsConfig cfg = config ?? CrewAndSkillsConfig.Default();
            SkillDefinition skill = cfg.FindSkillById(skillId);
            if (skill == null)
            {
                reason = SkillActionFailureReason.SkillNotFound;
                reasonDe = "Unbekannter Skill.";
                return false;
            }

            int currentRank = profile.GetSkillRank(skill.SkillId);
            if (currentRank >= skill.MaxRank)
            {
                reason = SkillActionFailureReason.AlreadyMaxRank;
                reasonDe = string.Format(CultureInfo.InvariantCulture, "{0} ist bereits auf Max-Rang ({1}/{1}).", skill.DisplayName, skill.MaxRank);
                return false;
            }

            SkillPointSummary summary = ComputeSkillPoints(profile, cfg);
            if (summary.AvailablePoints <= 0)
            {
                reason = SkillActionFailureReason.NoSkillPointsAvailable;
                reasonDe = "Keine freien Skillpunkte verfügbar. Sammle XP im Raid für die nächste Stufe!";
                return false;
            }

            return true;
        }

        public static SkillActionResult TryAllocateSkill(PlayerProfileState profile, string skillId, CrewAndSkillsConfig config)
        {
            CrewAndSkillsConfig cfg = config ?? CrewAndSkillsConfig.Default();
            SkillPointSummary before = ComputeSkillPoints(profile, cfg);

            if (!CanAllocateSkill(profile, skillId, cfg, out SkillActionFailureReason reason, out string reasonDe))
            {
                int curRank = profile != null ? profile.GetSkillRank(skillId) : 0;
                return new SkillActionResult(false, reason, skillId, curRank, before.AvailablePoints, 0, reasonDe);
            }

            SkillDefinition skill = cfg.FindSkillById(skillId);
            int nextRank = profile.GetSkillRank(skill.SkillId) + 1;
            profile.SetSkillRank(skill.SkillId, nextRank);
            SkillPointSummary after = ComputeSkillPoints(profile, cfg);

            string msg = string.Format(
                CultureInfo.InvariantCulture,
                "Skill gelernt: {0} (Rang {1}/{2}) · Verbleibend: {3} SP.",
                skill.DisplayName,
                nextRank,
                skill.MaxRank,
                after.AvailablePoints);

            return new SkillActionResult(true, SkillActionFailureReason.None, skill.SkillId, nextRank, after.AvailablePoints, 0, msg);
        }

        public static bool CanRespecSkills(
            PlayerProfileState profile,
            CrewAndSkillsConfig config,
            out SkillActionFailureReason reason,
            out string reasonDe)
        {
            reason = SkillActionFailureReason.None;
            reasonDe = string.Empty;

            if (profile == null)
            {
                reason = SkillActionFailureReason.InvalidProfile;
                reasonDe = "Kein aktives Profil geladen.";
                return false;
            }

            CrewAndSkillsConfig cfg = config ?? CrewAndSkillsConfig.Default();
            int spent = profile.GetTotalSpentSkillPoints(cfg);
            if (spent <= 0)
            {
                reason = SkillActionFailureReason.NoAllocatedSkills;
                reasonDe = "Noch keine Skillpunkte verteilt.";
                return false;
            }

            if (profile.Credits < cfg.RespecCostCredits)
            {
                reason = SkillActionFailureReason.InsufficientCredits;
                reasonDe = string.Format(
                    CultureInfo.InvariantCulture,
                    "Zurücksetzen kostet {0} CR ({1} CR vorhanden).",
                    cfg.RespecCostCredits,
                    profile.Credits);
                return false;
            }

            return true;
        }

        public static SkillActionResult TryRespecSkills(PlayerProfileState profile, CrewAndSkillsConfig config)
        {
            CrewAndSkillsConfig cfg = config ?? CrewAndSkillsConfig.Default();
            SkillPointSummary before = ComputeSkillPoints(profile, cfg);

            if (!CanRespecSkills(profile, cfg, out SkillActionFailureReason reason, out string reasonDe))
            {
                return new SkillActionResult(false, reason, string.Empty, 0, before.AvailablePoints, 0, reasonDe);
            }

            if (!profile.TrySpendCredits(cfg.RespecCostCredits))
            {
                return new SkillActionResult(false, SkillActionFailureReason.InsufficientCredits, string.Empty, 0, before.AvailablePoints, 0, "Nicht genug Credits.");
            }

            profile.ClearAllSkillRanks();
            SkillPointSummary after = ComputeSkillPoints(profile, cfg);

            string msg = string.Format(
                CultureInfo.InvariantCulture,
                "Skilltree zurückgesetzt (-{0} CR) · {1} Skillpunkte wieder frei verfügbar!",
                cfg.RespecCostCredits,
                after.AvailablePoints);

            return new SkillActionResult(true, SkillActionFailureReason.None, string.Empty, 0, after.AvailablePoints, -cfg.RespecCostCredits, msg);
        }

        public static PlayerProgressionModifiers ComputeModifiers(PlayerProfileState profile, CrewAndSkillsConfig config)
        {
            return PlayerProgressionModifiers.Compute(profile, config);
        }
    }
}
