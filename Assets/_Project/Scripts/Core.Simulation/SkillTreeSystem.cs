using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSE.Core.Simulation
{
    public enum SkillDiscipline
    {
        Firearms = 0,
        MeleeAndStrength = 1,
        StealthAndSurvival = 2,
        ScavengingAndLogistics = 3
    }

    public enum SkillActionFailureReason
    {
        None = 0,
        InvalidProfile = 1,
        SkillNotFound = 2,
        AlreadyMaxRank = 3,
        NoSkillPointsAvailable = 4,
        NoAllocatedSkills = 5,
        InsufficientCredits = 6,
        InsufficientBranchPoints = 7,
        PrerequisiteNotMet = 8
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

    public readonly struct ActiveBonusEntry
    {
        public string CategoryDe { get; }
        public string SourceTag { get; }
        public string TextDe { get; }

        public ActiveBonusEntry(string categoryDe, string sourceTag, string textDe)
        {
            CategoryDe = categoryDe ?? string.Empty;
            SourceTag = sourceTag ?? string.Empty;
            TextDe = textDe ?? string.Empty;
        }
    }

    public readonly struct WeaponClassModifiers
    {
        public static WeaponClassModifiers Identity => new WeaponClassModifiers(
            damageMul: 1.0f,
            cooldownMul: 1.0f,
            reloadDurationMul: 1.0f,
            spreadHipMul: 1.0f,
            spreadAdsMul: 1.0f,
            recoilMul: 1.0f,
            sustainedBloomMul: 1.0f,
            fullAutoSpreadMul: 1.0f,
            adsSpeedMul: 1.0f,
            rangeMul: 1.0f,
            muzzleVelocityMul: 1.0f,
            headshotBonusMul: 1.0f,
            armorPenetrationBonus: 0.0f,
            magazineCapacityBonusRatio: 0.0f,
            magazineMinFlatBonus: 0,
            extraPelletCount: 0,
            armStaminaCostMul: 1.0f,
            noiseRadiusMul: 1.0f,
            crouchSpreadRecoilBonusMul: 1.0f);

        public float DamageMul { get; }
        public float CooldownMul { get; }
        public float ReloadDurationMul { get; }
        public float SpreadHipMul { get; }
        public float SpreadAdsMul { get; }
        public float RecoilMul { get; }
        public float SustainedBloomMul { get; }
        public float FullAutoSpreadMul { get; }
        public float AdsSpeedMul { get; }
        public float RangeMul { get; }
        public float MuzzleVelocityMul { get; }
        public float HeadshotBonusMul { get; }
        public float ArmorPenetrationBonus { get; }
        public float MagazineCapacityBonusRatio { get; }
        public int MagazineMinFlatBonus { get; }
        public int ExtraPelletCount { get; }
        public float ArmStaminaCostMul { get; }
        public float NoiseRadiusMul { get; }
        public float CrouchSpreadRecoilBonusMul { get; }

        public WeaponClassModifiers(
            float damageMul,
            float cooldownMul,
            float reloadDurationMul,
            float spreadHipMul,
            float spreadAdsMul,
            float recoilMul,
            float sustainedBloomMul,
            float fullAutoSpreadMul,
            float adsSpeedMul,
            float rangeMul,
            float muzzleVelocityMul,
            float headshotBonusMul,
            float armorPenetrationBonus,
            float magazineCapacityBonusRatio,
            int magazineMinFlatBonus,
            int extraPelletCount,
            float armStaminaCostMul,
            float noiseRadiusMul,
            float crouchSpreadRecoilBonusMul)
        {
            DamageMul = Math.Clamp(damageMul, 1.0f, 2.5f);
            CooldownMul = Math.Clamp(cooldownMul, 0.45f, 1.0f);
            ReloadDurationMul = Math.Clamp(reloadDurationMul, 0.40f, 1.0f);
            SpreadHipMul = Math.Clamp(spreadHipMul, 0.35f, 1.0f);
            SpreadAdsMul = Math.Clamp(spreadAdsMul, 0.35f, 1.0f);
            RecoilMul = Math.Clamp(recoilMul, 0.35f, 1.0f);
            SustainedBloomMul = Math.Clamp(sustainedBloomMul, 0.30f, 1.0f);
            FullAutoSpreadMul = Math.Clamp(fullAutoSpreadMul, 0.40f, 1.0f);
            AdsSpeedMul = Math.Clamp(adsSpeedMul, 1.0f, 2.0f);
            RangeMul = Math.Clamp(rangeMul, 1.0f, 1.8f);
            MuzzleVelocityMul = Math.Clamp(muzzleVelocityMul, 1.0f, 1.6f);
            HeadshotBonusMul = Math.Clamp(headshotBonusMul, 1.0f, 2.2f);
            ArmorPenetrationBonus = Math.Clamp(armorPenetrationBonus, 0.0f, 0.80f);
            MagazineCapacityBonusRatio = Math.Clamp(magazineCapacityBonusRatio, 0.0f, 1.0f);
            MagazineMinFlatBonus = Math.Max(0, magazineMinFlatBonus);
            ExtraPelletCount = Math.Max(0, extraPelletCount);
            ArmStaminaCostMul = Math.Clamp(armStaminaCostMul, 0.40f, 1.0f);
            NoiseRadiusMul = Math.Clamp(noiseRadiusMul, 0.40f, 1.0f);
            CrouchSpreadRecoilBonusMul = Math.Clamp(crouchSpreadRecoilBonusMul, 0.45f, 1.0f);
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
        public int maxRank = 4;

        // Tree metadata (Tiers I..IV)
        public int tier = 1;
        public int branchColumn;
        public string pathId = string.Empty;
        public string pathLabelDe = string.Empty;
        public bool isCapstone;
        public int requiredBranchPoints;
        public string prerequisiteSkillId = string.Empty;
        public int prerequisiteMinRank;
        public string[] targetWeaponClasses = Array.Empty<string>();

        // Weapon & Combat (scoped to targetWeaponClasses if non-empty)
        public float meleeDamageBonusPerRank;
        public float firearmDamageBonusPerRank;
        public float weaponDamageBonusPerRank;
        public float weaponCooldownReductionPerRank;
        public float reloadSpeedBonusPerRank;
        public float spreadHipReductionPerRank;
        public float spreadAdsReductionPerRank;
        public float recoilReductionPerRank;
        public float sustainedBloomReductionPerRank;
        public float fullAutoSpreadReductionPerRank;
        public float adsSpeedBonusPerRank;
        public float rangeBonusPerRank;
        public float muzzleVelocityBonusPerRank;
        public float headshotBonusPerRank;
        public float armorPenetrationBonusPerRank;
        public float magazineCapacityBonusRatioPerRank;
        public int magazineMinFlatBonusPerRank;
        public int extraPelletCountPerRank;
        public float armStaminaCostReductionPerRank;
        public float weaponNoiseReductionPerRank;
        public float crouchSpreadRecoilReductionPerRank;

        // Physique / Combat-Global
        public int maxHpBonusPerRank;
        public float incomingDamageReductionPerRank;
        public float armStaminaRegenBonusPerRank;
        public float armStaminaRegenDelayReductionPerRank;
        public float meleeKillArmStaminaRefundPerRank;
        public float moveSlowResistancePerRank;
        public float bruiserStaminaDrainResistancePerRank;
        public float carryWeightBonusKgPerRank;

        // Stealth / Survival / Infection / Light
        public float movementNoiseReductionPerRank;
        public float crouchSpeedBonusPerRank;
        public float crouchNoiseReductionPerRank;
        public float suppressorNoiseReductionPerRank;
        public float nightEnemySightReductionPerRank;
        public float sprintStaminaReductionPerRank;
        public float jumpStaminaReductionPerRank;
        public float legStaminaRegenBonusPerRank;
        public float legStaminaRegenDelayReductionPerRank;
        public double infectionTimerBonusSecondsPerRank;
        public float biteInfectionChanceReductionPerRank;
        public float survivalCapPenaltyReductionPerRank;
        public float hungerThirstDrainReductionPerRank;
        public float bleedChanceReductionPerRank;
        public float bleedDpsReductionPerRank;
        public float flashlightDrainReductionPerRank;
        public float flashlightRangeBonusPerRank;

        // Scavenging / Logistics / Medicine / Economy
        public float raidXpBonusPerRank;
        public float itemUseDurationReductionPerRank;
        public float healAmountBonusPerRank;
        public float consumableRestoreBonusPerRank;
        public bool medkitCuresBleeding;
        public int antidoteHealHpPerRank;
        public float traderBuyDiscountPerRank;
        public float traderSellPriceBonusPerRank;
        public float traderLootSellPriceBonusPerRank;
        public float bunkerAndVehicleCostDiscountPerRank;
        public float hubTreatmentCostDiscountPerRank;
        public float extractionCreditsBonusPerRank;
    }

    [Serializable]
    public sealed class CrewAndSkillsConfigData
    {
        public PlayerLevelCurveConfigData leveling = new PlayerLevelCurveConfigData();
        public int xpPerPlayerLevel = 650;
        public int startingSkillPointsAtLevel1 = 1;
        public int skillPointsPerLevelUp = 1;
        public int respecCostCredits = 100;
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

        public int Tier { get; }
        public int BranchColumn { get; }
        public string PathId { get; }
        public string PathLabelDe { get; }
        public bool IsCapstone { get; }
        public int RequiredBranchPoints { get; }
        public string PrerequisiteSkillId { get; }
        public int PrerequisiteMinRank { get; }
        public IReadOnlyList<WeaponClass> TargetWeaponClasses { get; }

        public float MeleeDamageBonusPerRank { get; }
        public float FirearmDamageBonusPerRank { get; }
        public float WeaponDamageBonusPerRank { get; }
        public float WeaponCooldownReductionPerRank { get; }
        public float ReloadSpeedBonusPerRank { get; }
        public float SpreadHipReductionPerRank { get; }
        public float SpreadAdsReductionPerRank { get; }
        public float RecoilReductionPerRank { get; }
        public float SustainedBloomReductionPerRank { get; }
        public float FullAutoSpreadReductionPerRank { get; }
        public float AdsSpeedBonusPerRank { get; }
        public float RangeBonusPerRank { get; }
        public float MuzzleVelocityBonusPerRank { get; }
        public float HeadshotBonusPerRank { get; }
        public float ArmorPenetrationBonusPerRank { get; }
        public float MagazineCapacityBonusRatioPerRank { get; }
        public int MagazineMinFlatBonusPerRank { get; }
        public int ExtraPelletCountPerRank { get; }
        public float ArmStaminaCostReductionPerRank { get; }
        public float WeaponNoiseReductionPerRank { get; }
        public float CrouchSpreadRecoilReductionPerRank { get; }

        public int MaxHpBonusPerRank { get; }
        public float IncomingDamageReductionPerRank { get; }
        public float ArmStaminaRegenBonusPerRank { get; }
        public float ArmStaminaRegenDelayReductionPerRank { get; }
        public float MeleeKillArmStaminaRefundPerRank { get; }
        public float MoveSlowResistancePerRank { get; }
        public float BruiserStaminaDrainResistancePerRank { get; }
        public float CarryWeightBonusKgPerRank { get; }

        public float MovementNoiseReductionPerRank { get; }
        public float CrouchSpeedBonusPerRank { get; }
        public float CrouchNoiseReductionPerRank { get; }
        public float SuppressorNoiseReductionPerRank { get; }
        public float NightEnemySightReductionPerRank { get; }
        public float SprintStaminaReductionPerRank { get; }
        public float JumpStaminaReductionPerRank { get; }
        public float LegStaminaRegenBonusPerRank { get; }
        public float LegStaminaRegenDelayReductionPerRank { get; }
        public double InfectionTimerBonusSecondsPerRank { get; }
        public float BiteInfectionChanceReductionPerRank { get; }
        public float SurvivalCapPenaltyReductionPerRank { get; }
        public float HungerThirstDrainReductionPerRank { get; }
        public float BleedChanceReductionPerRank { get; }
        public float BleedDpsReductionPerRank { get; }
        public float FlashlightDrainReductionPerRank { get; }
        public float FlashlightRangeBonusPerRank { get; }

        public float RaidXpBonusPerRank { get; }
        public float ItemUseDurationReductionPerRank { get; }
        public float HealAmountBonusPerRank { get; }
        public float ConsumableRestoreBonusPerRank { get; }
        public bool MedkitCuresBleeding { get; }
        public int AntidoteHealHpPerRank { get; }
        public float TraderBuyDiscountPerRank { get; }
        public float TraderSellPriceBonusPerRank { get; }
        public float TraderLootSellPriceBonusPerRank { get; }
        public float BunkerAndVehicleCostDiscountPerRank { get; }
        public float HubTreatmentCostDiscountPerRank { get; }
        public float ExtractionCreditsBonusPerRank { get; }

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
            MaxRank = Math.Clamp(data.maxRank <= 0 ? 4 : data.maxRank, 1, 5);

            Tier = Math.Clamp(data.tier <= 0 ? 1 : data.tier, 1, 4);
            BranchColumn = Math.Clamp(data.branchColumn, 0, 3);
            PathId = data.pathId?.Trim() ?? string.Empty;
            PathLabelDe = data.pathLabelDe?.Trim() ?? string.Empty;
            IsCapstone = data.isCapstone;
            RequiredBranchPoints = Math.Max(0, data.requiredBranchPoints);
            PrerequisiteSkillId = data.prerequisiteSkillId?.Trim() ?? string.Empty;
            PrerequisiteMinRank = Math.Max(0, data.prerequisiteMinRank);
            TargetWeaponClasses = ParseWeaponClassList(data.targetWeaponClasses);

            MeleeDamageBonusPerRank = Math.Clamp(data.meleeDamageBonusPerRank, 0f, 0.50f);
            FirearmDamageBonusPerRank = Math.Clamp(data.firearmDamageBonusPerRank, 0f, 0.50f);
            WeaponDamageBonusPerRank = Math.Clamp(data.weaponDamageBonusPerRank, 0f, 0.50f);
            WeaponCooldownReductionPerRank = Math.Clamp(data.weaponCooldownReductionPerRank, 0f, 0.30f);
            ReloadSpeedBonusPerRank = Math.Clamp(data.reloadSpeedBonusPerRank, 0f, 0.30f);
            SpreadHipReductionPerRank = Math.Clamp(data.spreadHipReductionPerRank, 0f, 0.30f);
            SpreadAdsReductionPerRank = Math.Clamp(data.spreadAdsReductionPerRank, 0f, 0.30f);
            RecoilReductionPerRank = Math.Clamp(data.recoilReductionPerRank, 0f, 0.30f);
            SustainedBloomReductionPerRank = Math.Clamp(data.sustainedBloomReductionPerRank, 0f, 0.30f);
            FullAutoSpreadReductionPerRank = Math.Clamp(data.fullAutoSpreadReductionPerRank, 0f, 0.30f);
            AdsSpeedBonusPerRank = Math.Clamp(data.adsSpeedBonusPerRank, 0f, 0.50f);
            RangeBonusPerRank = Math.Clamp(data.rangeBonusPerRank, 0f, 0.40f);
            MuzzleVelocityBonusPerRank = Math.Clamp(data.muzzleVelocityBonusPerRank, 0f, 0.40f);
            HeadshotBonusPerRank = Math.Clamp(data.headshotBonusPerRank, 0f, 0.50f);
            ArmorPenetrationBonusPerRank = Math.Clamp(data.armorPenetrationBonusPerRank, 0f, 0.60f);
            MagazineCapacityBonusRatioPerRank = Math.Clamp(data.magazineCapacityBonusRatioPerRank, 0f, 0.50f);
            MagazineMinFlatBonusPerRank = Math.Clamp(data.magazineMinFlatBonusPerRank, 0, 20);
            ExtraPelletCountPerRank = Math.Clamp(data.extraPelletCountPerRank, 0, 6);
            ArmStaminaCostReductionPerRank = Math.Clamp(data.armStaminaCostReductionPerRank, 0f, 0.30f);
            WeaponNoiseReductionPerRank = Math.Clamp(data.weaponNoiseReductionPerRank, 0f, 0.30f);
            CrouchSpreadRecoilReductionPerRank = Math.Clamp(data.crouchSpreadRecoilReductionPerRank, 0f, 0.30f);

            MaxHpBonusPerRank = Math.Clamp(data.maxHpBonusPerRank, 0, 100);
            IncomingDamageReductionPerRank = Math.Clamp(data.incomingDamageReductionPerRank, 0f, 0.25f);
            ArmStaminaRegenBonusPerRank = Math.Clamp(data.armStaminaRegenBonusPerRank, 0f, 0.50f);
            ArmStaminaRegenDelayReductionPerRank = Math.Clamp(data.armStaminaRegenDelayReductionPerRank, 0f, 0.30f);
            MeleeKillArmStaminaRefundPerRank = Math.Clamp(data.meleeKillArmStaminaRefundPerRank, 0f, 60f);
            MoveSlowResistancePerRank = Math.Clamp(data.moveSlowResistancePerRank, 0f, 0.75f);
            BruiserStaminaDrainResistancePerRank = Math.Clamp(data.bruiserStaminaDrainResistancePerRank, 0f, 0.75f);
            CarryWeightBonusKgPerRank = Math.Clamp(data.carryWeightBonusKgPerRank, 0f, 20f);

            MovementNoiseReductionPerRank = Math.Clamp(data.movementNoiseReductionPerRank, 0f, 0.30f);
            CrouchSpeedBonusPerRank = Math.Clamp(data.crouchSpeedBonusPerRank, 0f, 0.30f);
            CrouchNoiseReductionPerRank = Math.Clamp(data.crouchNoiseReductionPerRank, 0f, 0.30f);
            SuppressorNoiseReductionPerRank = Math.Clamp(data.suppressorNoiseReductionPerRank, 0f, 0.40f);
            NightEnemySightReductionPerRank = Math.Clamp(data.nightEnemySightReductionPerRank, 0f, 0.40f);
            SprintStaminaReductionPerRank = Math.Clamp(data.sprintStaminaReductionPerRank, 0f, 0.30f);
            JumpStaminaReductionPerRank = Math.Clamp(SimMath.SanitizeFinite(data.jumpStaminaReductionPerRank, 0f), 0f, 0.30f);
            LegStaminaRegenBonusPerRank = Math.Clamp(data.legStaminaRegenBonusPerRank, 0f, 0.50f);
            LegStaminaRegenDelayReductionPerRank = Math.Clamp(data.legStaminaRegenDelayReductionPerRank, 0f, 0.30f);
            InfectionTimerBonusSecondsPerRank = Math.Max(0.0, data.infectionTimerBonusSecondsPerRank);
            BiteInfectionChanceReductionPerRank = Math.Clamp(data.biteInfectionChanceReductionPerRank, 0f, 0.30f);
            SurvivalCapPenaltyReductionPerRank = Math.Clamp(data.survivalCapPenaltyReductionPerRank, 0f, 0.75f);
            HungerThirstDrainReductionPerRank = Math.Clamp(data.hungerThirstDrainReductionPerRank, 0f, 0.30f);
            BleedChanceReductionPerRank = Math.Clamp(data.bleedChanceReductionPerRank, 0f, 0.30f);
            BleedDpsReductionPerRank = Math.Clamp(data.bleedDpsReductionPerRank, 0f, 0.30f);
            FlashlightDrainReductionPerRank = Math.Clamp(data.flashlightDrainReductionPerRank, 0f, 0.40f);
            FlashlightRangeBonusPerRank = Math.Clamp(data.flashlightRangeBonusPerRank, 0f, 0.40f);

            RaidXpBonusPerRank = Math.Clamp(data.raidXpBonusPerRank, 0f, 0.50f);
            ItemUseDurationReductionPerRank = Math.Clamp(data.itemUseDurationReductionPerRank, 0f, 0.30f);
            HealAmountBonusPerRank = Math.Clamp(data.healAmountBonusPerRank, 0f, 0.50f);
            ConsumableRestoreBonusPerRank = Math.Clamp(data.consumableRestoreBonusPerRank, 0f, 0.50f);
            MedkitCuresBleeding = data.medkitCuresBleeding;
            AntidoteHealHpPerRank = Math.Clamp(data.antidoteHealHpPerRank, 0, 100);
            TraderBuyDiscountPerRank = Math.Clamp(data.traderBuyDiscountPerRank, 0f, 0.25f);
            TraderSellPriceBonusPerRank = Math.Clamp(data.traderSellPriceBonusPerRank, 0f, 0.30f);
            TraderLootSellPriceBonusPerRank = Math.Clamp(data.traderLootSellPriceBonusPerRank, 0f, 0.30f);
            BunkerAndVehicleCostDiscountPerRank = Math.Clamp(data.bunkerAndVehicleCostDiscountPerRank, 0f, 0.25f);
            HubTreatmentCostDiscountPerRank = Math.Clamp(data.hubTreatmentCostDiscountPerRank, 0f, 0.25f);
            ExtractionCreditsBonusPerRank = Math.Clamp(data.extractionCreditsBonusPerRank, 0f, 0.50f);

            string explicitSummary = data.effectPerRankDe?.Trim() ?? string.Empty;
            EffectPerRankDe = !string.IsNullOrEmpty(explicitSummary)
                ? explicitSummary
                : (MaxRank == 1 ? FormatRankEffectDe(1) : FormatRankEffectDe(1) + " / Rang");
        }

        public bool AppliesToWeaponClass(WeaponClass weaponClass)
        {
            if (TargetWeaponClasses == null || TargetWeaponClasses.Count == 0)
            {
                return true;
            }

            if (weaponClass == WeaponClass.None)
            {
                return false;
            }

            for (int i = 0; i < TargetWeaponClasses.Count; i++)
            {
                if (TargetWeaponClasses[i] == weaponClass)
                {
                    return true;
                }
            }

            return false;
        }

        public string FormatRankEffectDe(int rank)
        {
            int r = Math.Max(0, rank);
            if (r <= 0)
            {
                return "Kein Bonus";
            }

            var parts = new List<string>(6);

            AddPct(parts, WeaponDamageBonusPerRank * r, "+", "Schaden");
            AddPct(parts, FirearmDamageBonusPerRank * r, "+", "Schusswaffen-Schaden");
            AddPct(parts, MeleeDamageBonusPerRank * r, "+", "Nahkampf-Schaden");
            if (ExtraPelletCountPerRank > 0) parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0} Pellet", ExtraPelletCountPerRank * r));
            AddPct(parts, WeaponCooldownReductionPerRank * r, "-", "Schuss-/Schlagintervall");
            AddPct(parts, ReloadSpeedBonusPerRank * r, "-", "Nachladezeit");
            AddPct(parts, SpreadHipReductionPerRank * r, "-", "Hüftstreuung");
            AddPct(parts, SpreadAdsReductionPerRank * r, "-", "ADS-Streuung");
            AddPct(parts, RecoilReductionPerRank * r, "-", "Rückstoß");
            AddPct(parts, SustainedBloomReductionPerRank * r, "-", "Bloom");
            AddPct(parts, FullAutoSpreadReductionPerRank * r, "-", "Dauerfeuer-Streuung");
            AddPct(parts, CrouchSpreadRecoilReductionPerRank * r, "-", "Hocken-Streuung/Rückstoß");
            AddPct(parts, AdsSpeedBonusPerRank * r, "+", "ADS-Tempo");
            AddPct(parts, RangeBonusPerRank * r, "+", "Reichweite");
            AddPct(parts, MuzzleVelocityBonusPerRank * r, "+", "Mündungsgeschw.");
            AddPct(parts, HeadshotBonusPerRank * r, "+", "Kopfschuss-Schaden");
            AddPct(parts, ArmorPenetrationBonusPerRank * r, "+", "Rüstungsdurchschlag");
            if (MagazineCapacityBonusRatioPerRank > 0f || MagazineMinFlatBonusPerRank > 0)
            {
                if (MagazineCapacityBonusRatioPerRank > 0f && MagazineMinFlatBonusPerRank > 0)
                {
                    parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0:0} % Magazin (min. +{1})", MagazineCapacityBonusRatioPerRank * r * 100f, MagazineMinFlatBonusPerRank * r));
                }
                else if (MagazineCapacityBonusRatioPerRank > 0f)
                {
                    AddPct(parts, MagazineCapacityBonusRatioPerRank * r, "+", "Magazin");
                }
                else
                {
                    parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0} Magazin", MagazineMinFlatBonusPerRank * r));
                }
            }

            AddPct(parts, ArmStaminaCostReductionPerRank * r, "-", "Arm-Stamina");
            AddPct(parts, WeaponNoiseReductionPerRank * r, "-", "Waffenlärm");

            if (MaxHpBonusPerRank > 0) parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0} Max-HP", MaxHpBonusPerRank * r));
            AddPct(parts, IncomingDamageReductionPerRank * r, "-", "Erlittener Schaden");
            AddPct(parts, ArmStaminaRegenBonusPerRank * r, "+", "Arm-Stamina-Regen");
            AddPct(parts, ArmStaminaRegenDelayReductionPerRank * r, "-", "Arm-Regen-Verzögerung");
            if (MeleeKillArmStaminaRefundPerRank > 0f) parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0:0} Arm-Stamina / Nahkampf-Kill", MeleeKillArmStaminaRefundPerRank * r));
            AddPct(parts, MoveSlowResistancePerRank * r, "-", "Verlangsamung");
            AddPct(parts, BruiserStaminaDrainResistancePerRank * r, "-", "Bruiser-Stamina-Abzug");
            if (CarryWeightBonusKgPerRank > 0f) parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0:0.#} kg Traglast", CarryWeightBonusKgPerRank * r));

            AddPct(parts, MovementNoiseReductionPerRank * r, "-", "Bewegungslärm");
            AddPct(parts, CrouchSpeedBonusPerRank * r, "+", "Schleich-Tempo");
            AddPct(parts, CrouchNoiseReductionPerRank * r, "-", "Schleich-Lärm");
            AddPct(parts, SuppressorNoiseReductionPerRank * r, "-", "Schalldämpfer-Lärm");
            AddPct(parts, NightEnemySightReductionPerRank * r, "-", "Nacht-Sichtweite Gegner");
            AddPct(parts, SprintStaminaReductionPerRank * r, "-", "Sprint-Stamina");
            AddPct(parts, LegStaminaRegenBonusPerRank * r, "+", "Ausdauer-Regen");
            AddPct(parts, LegStaminaRegenDelayReductionPerRank * r, "-", "Ausdauer-Verzögerung");
            AddPct(parts, JumpStaminaReductionPerRank * r, "-", "Sprung-Stamina");
            if (InfectionTimerBonusSecondsPerRank > 0.0) parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0:0} s Infektions-Timer", InfectionTimerBonusSecondsPerRank * r));
            AddPct(parts, BiteInfectionChanceReductionPerRank * r, "-", "Infektions-Chance");
            AddPct(parts, SurvivalCapPenaltyReductionPerRank * r, "-", "Hunger-/Durst-Deckelung");
            AddPct(parts, HungerThirstDrainReductionPerRank * r, "-", "Hunger-/Durst-Abbau");
            AddPct(parts, BleedChanceReductionPerRank * r, "-", "Blutungs-Chance");
            AddPct(parts, BleedDpsReductionPerRank * r, "-", "Blutungs-Schaden");
            AddPct(parts, FlashlightDrainReductionPerRank * r, "-", "Taschenlampen-Verbrauch");
            AddPct(parts, FlashlightRangeBonusPerRank * r, "+", "Taschenlampen-Reichweite");

            AddPct(parts, RaidXpBonusPerRank * r, "+", "Raid-XP");
            AddPct(parts, ItemUseDurationReductionPerRank * r, "-", "Item-Nutzungszeit");
            AddPct(parts, HealAmountBonusPerRank * r, "+", "Heilwirkung");
            AddPct(parts, ConsumableRestoreBonusPerRank * r, "+", "Nahrungs-/Wasser-Wirkung");
            if (MedkitCuresBleeding) parts.Add("Medkit stoppt Blutung");
            if (AntidoteHealHpPerRank > 0) parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0} HP durch Gegenmittel", AntidoteHealHpPerRank * r));
            AddPct(parts, TraderBuyDiscountPerRank * r, "-", "Händler-Kaufpreis");
            AddPct(parts, TraderSellPriceBonusPerRank * r, "+", "Händler-Erlös");
            AddPct(parts, TraderLootSellPriceBonusPerRank * r, "+", "Loot-Erlös");
            AddPct(parts, BunkerAndVehicleCostDiscountPerRank * r, "-", "Bunker-/KFZ-Kosten");
            AddPct(parts, HubTreatmentCostDiscountPerRank * r, "-", "Hub-Behandlung");
            AddPct(parts, ExtractionCreditsBonusPerRank * r, "+", "Exfil-Credits");

            return parts.Count > 0 ? string.Join(" · ", parts) : "Kein Bonus";
        }

        private static void AddPct(List<string> parts, float value, string sign, string label)
        {
            if (value > 0.0001f)
            {
                parts.Add(string.Format(CultureInfo.InvariantCulture, "{0}{1:0} % {2}", sign, value * 100f, label));
            }
        }

        private static IReadOnlyList<WeaponClass> ParseWeaponClassList(string[] raw)
        {
            if (raw == null || raw.Length == 0)
            {
                return Array.Empty<WeaponClass>();
            }

            var list = new List<WeaponClass>(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                string token = raw[i];
                if (string.IsNullOrWhiteSpace(token))
                {
                    continue;
                }

                if (Enum.TryParse(token.Trim(), ignoreCase: true, out WeaponClass parsed) &&
                    parsed != WeaponClass.None &&
                    !list.Contains(parsed))
                {
                    list.Add(parsed);
                }
            }

            return list.Count > 0 ? list.ToArray() : Array.Empty<WeaponClass>();
        }

        public static SkillDiscipline ParseDiscipline(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return SkillDiscipline.StealthAndSurvival;
            }

            string trimmed = raw.Trim();
            if (string.Equals(trimmed, "CombatAndWeapons", StringComparison.OrdinalIgnoreCase))
            {
                return SkillDiscipline.Firearms;
            }

            if (string.Equals(trimmed, "ScavengingAndTech", StringComparison.OrdinalIgnoreCase))
            {
                return SkillDiscipline.ScavengingAndLogistics;
            }

            if (Enum.TryParse(trimmed, ignoreCase: true, out SkillDiscipline parsed))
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

        public PlayerLevelCurve LevelCurve { get; }
        public int XpPerPlayerLevel => LevelCurve.BaseXp;
        public int StartingSkillPointsAtLevel1 => LevelCurve.StartingSkillPointsAtLevel1;
        public int SkillPointsPerLevelUp => LevelCurve.SkillPointsPerLevelUp;
        public int RespecCostCredits => LevelCurve.RespecBaseCostCredits;
        public CrewConfig Crew { get; }
        public IReadOnlyList<SkillDefinition> Skills => _skills;

        private CrewAndSkillsConfig(CrewAndSkillsConfigData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));

            PlayerLevelCurveConfigData levelData = data.leveling;
            if (levelData == null)
            {
                levelData = new PlayerLevelCurveConfigData
                {
                    baseXp = data.xpPerPlayerLevel > 0 ? data.xpPerPlayerLevel : 650,
                    startingSkillPointsAtLevel1 = data.startingSkillPointsAtLevel1,
                    skillPointsPerLevelUp = data.skillPointsPerLevelUp > 0 ? data.skillPointsPerLevelUp : 1,
                    respecBaseCostCredits = data.respecCostCredits >= 0 ? data.respecCostCredits : 100
                };
            }

            LevelCurve = PlayerLevelCurve.FromData(levelData);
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

        public int ComputePlayerLevel(int xp) => LevelCurve.ComputeLevel(xp);

        public int ComputeTotalEarnedSkillPoints(int xp) => LevelCurve.ComputeTotalEarnedSkillPoints(xp);

        public int ComputeRespecCostCredits(int spentPoints) => LevelCurve.ComputeDynamicRespecCost(spentPoints);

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
            var list = new List<SkillDefinition>(14);
            for (int i = 0; i < _skills.Count; i++)
            {
                if (_skills[i].Discipline == discipline)
                {
                    list.Add(_skills[i]);
                }
            }

            return list;
        }

        public static CrewAndSkillsConfig FromData(CrewAndSkillsConfigData data)
        {
            var cfg = new CrewAndSkillsConfig(data);
            if (cfg.Skills.Count == 0 || cfg.Crew.Roles.Count == 0)
            {
                throw new ArgumentException("CrewAndSkillsConfigData must define at least one skill and one crew role.");
            }

            return cfg;
        }

        public static CrewAndSkillsConfig Default()
        {
            string[] allFirearms = { "Pistol", "Smg", "Shotgun", "Carbine", "Dmr", "Sniper" };
            string[] cqb9mm = { "Pistol", "Smg" };
            string[] shotgun12g = { "Shotgun" };
            string[] carbine556 = { "Carbine" };
            string[] marksman = { "Dmr", "Sniper" };
            string[] allMelee = { "MeleeLight", "MeleeHeavy" };
            string[] meleeLight = { "MeleeLight" };
            string[] meleeHeavy = { "MeleeHeavy" };

            return new CrewAndSkillsConfig(new CrewAndSkillsConfigData
            {
                leveling = new PlayerLevelCurveConfigData(),
                xpPerPlayerLevel = 650,
                startingSkillPointsAtLevel1 = 1,
                skillPointsPerLevelUp = 1,
                respecCostCredits = 100,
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
                            description = "Wartet alle Nahkampf- und Schusswaffen zwischen Einsätzen: +10 % Nahkampf- & Schusswaffenschaden sowie 10 % schnelleres Nachladen.",
                            bonusSummaryDe = "+10% Nahkampf- & Schusswaffenschaden · -10% Nachladezeit",
                            hireCostCredits = 350,
                            foodPerRaid = 0,
                            waterPerRaid = 1,
                            firearmDamageBonusRatio = 0.10f,
                            meleeDamageBonusRatio = 0.10f,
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
                    // ===== FIREARMS (14 Skills, 42 Ränge) =====
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_firearms_handling",
                        discipline = "Firearms",
                        displayName = "Waffenhandhabung",
                        description = "Routinierte Bedienung aller Schusswaffen: schnelleres Nachladen und spürbar ruhigerer Rückstoß.",
                        effectPerRankDe = "-6 % Nachladezeit · -4 % Rückstoß / Rang",
                        maxRank = 4,
                        tier = 1,
                        branchColumn = 0,
                        pathId = "base",
                        pathLabelDe = "Grundlagen",
                        requiredBranchPoints = 0,
                        targetWeaponClasses = allFirearms,
                        reloadSpeedBonusPerRank = 0.06f,
                        recoilReductionPerRank = 0.04f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_firearms_sightline",
                        discipline = "Firearms",
                        displayName = "Zielerfassung",
                        description = "Sauberes Anlegen ins Visier beschleunigt ADS und verengt die Streuung beim Zielen.",
                        effectPerRankDe = "+8 % ADS-Tempo · -5 % ADS-Streuung / Rang",
                        maxRank = 4,
                        tier = 1,
                        branchColumn = 2,
                        pathId = "base",
                        pathLabelDe = "Grundlagen",
                        requiredBranchPoints = 0,
                        targetWeaponClasses = allFirearms,
                        adsSpeedBonusPerRank = 0.08f,
                        spreadAdsReductionPerRank = 0.05f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_cqb_9mm_basics",
                        discipline = "Firearms",
                        displayName = "9mm Nahbereich-Drill",
                        description = "Trainiert schnelles Zielen mit 9mm-Pistolen und Maschinenpistolen im engen Häuserkampf.",
                        effectPerRankDe = "+6 % Schaden · -8 % Hüftstreuung / Rang",
                        maxRank = 4,
                        tier = 2,
                        branchColumn = 0,
                        pathId = "cqb_9mm",
                        pathLabelDe = "9mm CQB",
                        requiredBranchPoints = 3,
                        targetWeaponClasses = cqb9mm,
                        weaponDamageBonusPerRank = 0.06f,
                        spreadHipReductionPerRank = 0.08f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_breacher_12g_basics",
                        discipline = "Firearms",
                        displayName = "12G Schrot-Kontrolle",
                        description = "Verbessert Durchschlag und Nachladerhythmus bei 12-Gauge-Schrotflinten.",
                        effectPerRankDe = "+6 % Schaden · -7 % Nachladezeit / Rang",
                        maxRank = 4,
                        tier = 2,
                        branchColumn = 1,
                        pathId = "shotgun_12g",
                        pathLabelDe = "12G Breacher",
                        requiredBranchPoints = 3,
                        targetWeaponClasses = shotgun12g,
                        weaponDamageBonusPerRank = 0.06f,
                        reloadSpeedBonusPerRank = 0.07f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_carbine_556_basics",
                        discipline = "Firearms",
                        displayName = "5.56 Karabiner-Drill",
                        description = "Stabilisiert Schulteranschlag und Treffbild beim Einsatz von 5.56-Karabinern.",
                        effectPerRankDe = "+5 % Schaden · -7 % Rückstoß / Rang",
                        maxRank = 4,
                        tier = 2,
                        branchColumn = 2,
                        pathId = "carbine_556",
                        pathLabelDe = "5.56 Karabiner",
                        requiredBranchPoints = 3,
                        targetWeaponClasses = carbine556,
                        weaponDamageBonusPerRank = 0.05f,
                        recoilReductionPerRank = 0.07f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_marksman_precision_basics",
                        discipline = "Firearms",
                        displayName = "Präzisions-Schütze",
                        description = "Erhöht Schaden und effektive Reichweite für DMR- und Scharfschützengewehre.",
                        effectPerRankDe = "+6 % Schaden · +8 % Reichweite / Rang",
                        maxRank = 4,
                        tier = 2,
                        branchColumn = 3,
                        pathId = "precision_762_308",
                        pathLabelDe = "7.62/.308 Präzision",
                        requiredBranchPoints = 3,
                        targetWeaponClasses = marksman,
                        weaponDamageBonusPerRank = 0.06f,
                        rangeBonusPerRank = 0.08f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_cqb_9mm_rapid",
                        discipline = "Firearms",
                        displayName = "Schnellfeuer & Magazin-Drill",
                        description = "Beschleunigt 9mm-Schussfolgen, bändigt Bloom und vergrößert Pistolen-/MP-Magazine.",
                        effectPerRankDe = "-6 % Schussintervall · -10 % Bloom · +8 % Magazin (min. +1) / Rang",
                        maxRank = 3,
                        tier = 3,
                        branchColumn = 0,
                        pathId = "cqb_9mm",
                        pathLabelDe = "9mm CQB",
                        requiredBranchPoints = 7,
                        prerequisiteSkillId = "skill_cqb_9mm_basics",
                        prerequisiteMinRank = 2,
                        targetWeaponClasses = cqb9mm,
                        weaponCooldownReductionPerRank = 0.06f,
                        sustainedBloomReductionPerRank = 0.10f,
                        magazineCapacityBonusRatioPerRank = 0.08f,
                        magazineMinFlatBonusPerRank = 1
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_breacher_12g_choke",
                        discipline = "Firearms",
                        displayName = "Enger Choke & Durchschlag",
                        description = "Bündelt Schrotgarben enger, verlängert die Reichweite und durchschlägt Panzerung besser.",
                        effectPerRankDe = "-9 % Hüftstreuung · -9 % ADS-Streuung · +8 % Reichweite · +5 % Durchschlag / Rang",
                        maxRank = 4,
                        tier = 3,
                        branchColumn = 1,
                        pathId = "shotgun_12g",
                        pathLabelDe = "12G Breacher",
                        requiredBranchPoints = 7,
                        prerequisiteSkillId = "skill_breacher_12g_basics",
                        prerequisiteMinRank = 2,
                        targetWeaponClasses = shotgun12g,
                        spreadHipReductionPerRank = 0.09f,
                        spreadAdsReductionPerRank = 0.09f,
                        rangeBonusPerRank = 0.08f,
                        armorPenetrationBonusPerRank = 0.05f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_carbine_556_auto",
                        discipline = "Firearms",
                        displayName = "Dauerfeuer-Stabilisierung",
                        description = "Reduziert Dauerfeuer-Streuung, Bloom und Arm-Ausdauerverbrauch bei 5.56-Karabinern.",
                        effectPerRankDe = "-9 % Dauerfeuer-Streuung · -9 % Bloom · -6 % Arm-Stamina / Rang",
                        maxRank = 4,
                        tier = 3,
                        branchColumn = 2,
                        pathId = "carbine_556",
                        pathLabelDe = "5.56 Karabiner",
                        requiredBranchPoints = 7,
                        prerequisiteSkillId = "skill_carbine_556_basics",
                        prerequisiteMinRank = 2,
                        targetWeaponClasses = carbine556,
                        fullAutoSpreadReductionPerRank = 0.09f,
                        sustainedBloomReductionPerRank = 0.09f,
                        armStaminaCostReductionPerRank = 0.06f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_marksman_ballistics",
                        discipline = "Firearms",
                        displayName = "Match-Ballistik & Kopfschuss",
                        description = "Perfektioniert Mündungsgeschwindigkeit, Kopfschusswirkung und ruhige Anschläge im Hocken.",
                        effectPerRankDe = "+10 % Kopfschuss-Schaden · +8 % Mündungsgeschw. · -10 % Hocken-Streuung/Rückstoß / Rang",
                        maxRank = 3,
                        tier = 3,
                        branchColumn = 3,
                        pathId = "precision_762_308",
                        pathLabelDe = "7.62/.308 Präzision",
                        requiredBranchPoints = 7,
                        prerequisiteSkillId = "skill_marksman_precision_basics",
                        prerequisiteMinRank = 2,
                        targetWeaponClasses = marksman,
                        headshotBonusPerRank = 0.10f,
                        muzzleVelocityBonusPerRank = 0.08f,
                        crouchSpreadRecoilReductionPerRank = 0.10f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_capstone_9mm_operator",
                        discipline = "Firearms",
                        displayName = "CQB-Operator",
                        description = "Meisterung von Pistole und MP mit erweitertem Magazin, Blitzwechsel und hohem Stoppschaden.",
                        effectPerRankDe = "+12 % Schaden · -15 % Nachladezeit · +20 % Magazin (min. +3)",
                        maxRank = 1,
                        tier = 4,
                        branchColumn = 0,
                        pathId = "cqb_9mm",
                        pathLabelDe = "9mm CQB",
                        isCapstone = true,
                        requiredBranchPoints = 12,
                        prerequisiteSkillId = "skill_cqb_9mm_rapid",
                        prerequisiteMinRank = 2,
                        targetWeaponClasses = cqb9mm,
                        weaponDamageBonusPerRank = 0.12f,
                        reloadSpeedBonusPerRank = 0.15f,
                        magazineCapacityBonusRatioPerRank = 0.20f,
                        magazineMinFlatBonusPerRank = 3
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_capstone_12g_breacher",
                        discipline = "Firearms",
                        displayName = "Breacher-Kommando",
                        description = "Feuert ein zusätzliches Schrot-Pellet pro Schuss bei höherem Durchschlag und weniger Rückstoß.",
                        effectPerRankDe = "+1 Pellet · +15 % Rüstungsdurchschlag · -15 % Rückstoß",
                        maxRank = 1,
                        tier = 4,
                        branchColumn = 1,
                        pathId = "shotgun_12g",
                        pathLabelDe = "12G Breacher",
                        isCapstone = true,
                        requiredBranchPoints = 12,
                        prerequisiteSkillId = "skill_breacher_12g_choke",
                        prerequisiteMinRank = 2,
                        targetWeaponClasses = shotgun12g,
                        extraPelletCountPerRank = 1,
                        armorPenetrationBonusPerRank = 0.15f,
                        recoilReductionPerRank = 0.15f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_capstone_556_assault",
                        discipline = "Firearms",
                        displayName = "Sturm-Karabiner",
                        description = "Verwandelt den 5.56-Karabiner in ein überlegenes Sturmgewehr mit kontrolliertem Dauerfeuer.",
                        effectPerRankDe = "+10 % Schaden · -12 % Schussintervall · -15 % Dauerfeuer-Streuung · +15 % Magazin (min. +4)",
                        maxRank = 1,
                        tier = 4,
                        branchColumn = 2,
                        pathId = "carbine_556",
                        pathLabelDe = "5.56 Karabiner",
                        isCapstone = true,
                        requiredBranchPoints = 12,
                        prerequisiteSkillId = "skill_carbine_556_auto",
                        prerequisiteMinRank = 2,
                        targetWeaponClasses = carbine556,
                        weaponDamageBonusPerRank = 0.10f,
                        weaponCooldownReductionPerRank = 0.12f,
                        fullAutoSpreadReductionPerRank = 0.15f,
                        magazineCapacityBonusRatioPerRank = 0.15f,
                        magazineMinFlatBonusPerRank = 4
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_capstone_marksman_ap",
                        discipline = "Firearms",
                        displayName = "Panzerbrechender Scharfschütze",
                        description = "Hartkern-Geschosse brechen Schutzwesten auf und steigern Kadenz sowie Kopfschuss-Wirkung.",
                        effectPerRankDe = "+20 % Kopfschuss-Schaden · +35 % Rüstungsdurchschlag · -15 % Schussintervall",
                        maxRank = 1,
                        tier = 4,
                        branchColumn = 3,
                        pathId = "precision_762_308",
                        pathLabelDe = "7.62/.308 Präzision",
                        isCapstone = true,
                        requiredBranchPoints = 12,
                        prerequisiteSkillId = "skill_marksman_ballistics",
                        prerequisiteMinRank = 2,
                        targetWeaponClasses = marksman,
                        headshotBonusPerRank = 0.20f,
                        armorPenetrationBonusPerRank = 0.35f,
                        weaponCooldownReductionPerRank = 0.15f
                    },

                    // ===== MELEE & STRENGTH (10 Skills, 33 Ränge) =====
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_melee_basics",
                        discipline = "MeleeAndStrength",
                        displayName = "Nahkampf-Wucht",
                        description = "Kräftigere, ökonomischere Schläge mit allen leichten und schweren Nahkampfwaffen.",
                        effectPerRankDe = "+6 % Nahkampf-Schaden · -5 % Arm-Stamina / Rang",
                        maxRank = 4,
                        tier = 1,
                        branchColumn = 0,
                        pathId = "melee_base",
                        pathLabelDe = "Nahkampf-Fundament",
                        requiredBranchPoints = 0,
                        targetWeaponClasses = allMelee,
                        meleeDamageBonusPerRank = 0.06f,
                        armStaminaCostReductionPerRank = 0.05f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_strength_carry",
                        discipline = "MeleeAndStrength",
                        displayName = "Packesel",
                        description = "Erhöht die schmerzfreie Traglast für schwerere Ausrüstung und mehr Beute.",
                        effectPerRankDe = "+2.5 kg Traglast / Rang",
                        maxRank = 4,
                        tier = 1,
                        branchColumn = 2,
                        pathId = "physique",
                        pathLabelDe = "Physis & Traglast",
                        requiredBranchPoints = 0,
                        carryWeightBonusKgPerRank = 2.5f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_melee_light_finesse",
                        discipline = "MeleeAndStrength",
                        displayName = "Klingen-Finesse",
                        description = "Flotte Stich- und Hiebfolgen mit Kampfmesser, Schlagstock und Machete.",
                        effectPerRankDe = "+7 % Schaden · -6 % Schlagintervall · -6 % Arm-Stamina / Rang",
                        maxRank = 4,
                        tier = 2,
                        branchColumn = 0,
                        pathId = "melee_light",
                        pathLabelDe = "Leichte Klingen",
                        requiredBranchPoints = 3,
                        targetWeaponClasses = meleeLight,
                        weaponDamageBonusPerRank = 0.07f,
                        weaponCooldownReductionPerRank = 0.06f,
                        armStaminaCostReductionPerRank = 0.06f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_melee_heavy_impact",
                        discipline = "MeleeAndStrength",
                        displayName = "Wuchtschlag & Rüstungsbruch",
                        description = "Brechstange, Axt, Schläger und Hammer spalten Panzerung mit höherer Schlagkraft.",
                        effectPerRankDe = "+8 % Schaden · +8 % Rüstungsdurchschlag / Rang",
                        maxRank = 4,
                        tier = 2,
                        branchColumn = 1,
                        pathId = "melee_heavy",
                        pathLabelDe = "Schwere Wucht",
                        requiredBranchPoints = 3,
                        targetWeaponClasses = meleeHeavy,
                        weaponDamageBonusPerRank = 0.08f,
                        armorPenetrationBonusPerRank = 0.08f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_physique_vitality",
                        discipline = "MeleeAndStrength",
                        displayName = "Abhärtung",
                        description = "Steigert maximale Lebenspunkte und mindert erlittenen Trefferschaden.",
                        effectPerRankDe = "+6 Max-HP · -3 % Erlittener Schaden / Rang",
                        maxRank = 4,
                        tier = 2,
                        branchColumn = 2,
                        pathId = "physique",
                        pathLabelDe = "Physis & Traglast",
                        requiredBranchPoints = 3,
                        maxHpBonusPerRank = 6,
                        incomingDamageReductionPerRank = 0.03f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_melee_light_precision",
                        discipline = "MeleeAndStrength",
                        displayName = "Präziser Schnitt",
                        description = "Gezielte Treffer mit leichten Klingen richten mehr Kopfschaden an und bleiben leiser.",
                        effectPerRankDe = "+10 % Kopfschuss-Schaden · -10 % Waffenlärm / Rang",
                        maxRank = 4,
                        tier = 3,
                        branchColumn = 0,
                        pathId = "melee_light",
                        pathLabelDe = "Leichte Klingen",
                        requiredBranchPoints = 7,
                        prerequisiteSkillId = "skill_melee_light_finesse",
                        prerequisiteMinRank = 2,
                        targetWeaponClasses = meleeLight,
                        headshotBonusPerRank = 0.10f,
                        weaponNoiseReductionPerRank = 0.10f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_melee_heavy_momentum",
                        discipline = "MeleeAndStrength",
                        displayName = "Schwerer Schwung",
                        description = "Bessere Gewichtsverlagerung senkt Kraftaufwand, beschleunigt Schwünge und steigert Reichweite.",
                        effectPerRankDe = "-8 % Arm-Stamina · -6 % Schlagintervall · +5 % Reichweite / Rang",
                        maxRank = 4,
                        tier = 3,
                        branchColumn = 1,
                        pathId = "melee_heavy",
                        pathLabelDe = "Schwere Wucht",
                        requiredBranchPoints = 7,
                        prerequisiteSkillId = "skill_melee_heavy_impact",
                        prerequisiteMinRank = 2,
                        targetWeaponClasses = meleeHeavy,
                        armStaminaCostReductionPerRank = 0.08f,
                        weaponCooldownReductionPerRank = 0.06f,
                        rangeBonusPerRank = 0.05f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_physique_arm_conditioning",
                        discipline = "MeleeAndStrength",
                        displayName = "Arm-Konditionierung",
                        description = "Beschleunigt die Erholung der Arm-Ausdauer und verkürzt die Regeneration-Verzögerung.",
                        effectPerRankDe = "+12 % Arm-Stamina-Regen · -10 % Arm-Regen-Verzögerung / Rang",
                        maxRank = 3,
                        tier = 3,
                        branchColumn = 2,
                        pathId = "physique",
                        pathLabelDe = "Physis & Traglast",
                        requiredBranchPoints = 7,
                        prerequisiteSkillId = "skill_physique_vitality",
                        prerequisiteMinRank = 2,
                        armStaminaRegenBonusPerRank = 0.12f,
                        armStaminaRegenDelayReductionPerRank = 0.10f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_capstone_melee_master",
                        discipline = "MeleeAndStrength",
                        displayName = "Nahkampf-Meister",
                        description = "Jede Nahkampf-Ausschaltung erstattet Arm-Ausdauer und steigert den Schaden spürbar.",
                        effectPerRankDe = "+20 Arm-Stamina / Nahkampf-Kill · +12 % Nahkampf-Schaden",
                        maxRank = 1,
                        tier = 4,
                        branchColumn = 0,
                        pathId = "melee_base",
                        pathLabelDe = "Nahkampf-Meister",
                        isCapstone = true,
                        requiredBranchPoints = 12,
                        prerequisiteSkillId = "skill_melee_basics",
                        prerequisiteMinRank = 3,
                        targetWeaponClasses = allMelee,
                        meleeKillArmStaminaRefundPerRank = 20.0f,
                        meleeDamageBonusPerRank = 0.12f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_capstone_unstoppable",
                        discipline = "MeleeAndStrength",
                        displayName = "Unaufhaltsam",
                        description = "Maximale Standfestigkeit im Handgemenge: widersteht Verlangsamung und Bruiser-Ausdauerraub.",
                        effectPerRankDe = "+15 Max-HP · -45 % Verlangsamung · -45 % Bruiser-Stamina-Abzug",
                        maxRank = 1,
                        tier = 4,
                        branchColumn = 2,
                        pathId = "physique",
                        pathLabelDe = "Physis & Traglast",
                        isCapstone = true,
                        requiredBranchPoints = 12,
                        prerequisiteSkillId = "skill_physique_arm_conditioning",
                        prerequisiteMinRank = 2,
                        maxHpBonusPerRank = 15,
                        moveSlowResistancePerRank = 0.45f,
                        bruiserStaminaDrainResistancePerRank = 0.45f
                    },

                    // ===== STEALTH & SURVIVAL (10 Skills, 33 Ränge) =====
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_silent_step",
                        discipline = "StealthAndSurvival",
                        displayName = "Lautloser Schritt",
                        description = "Reduziert den Bewegungs-Lärmradius beim Gehen und Sprinten.",
                        effectPerRankDe = "-8 % Bewegungslärm / Rang",
                        maxRank = 4,
                        tier = 1,
                        branchColumn = 0,
                        pathId = "stealth",
                        pathLabelDe = "Schleichen",
                        requiredBranchPoints = 0,
                        movementNoiseReductionPerRank = 0.08f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_stamina_economy",
                        discipline = "StealthAndSurvival",
                        displayName = "Ausdauer-Ökonomie",
                        description = "Senkt den Lauf-, Überlast- und Sprung-Stamina-Verbrauch.",
                        effectPerRankDe = "-8 % Sprint- & Sprung-Stamina / Rang",
                        maxRank = 4,
                        tier = 1,
                        branchColumn = 2,
                        pathId = "endurance",
                        pathLabelDe = "Ausdauer",
                        requiredBranchPoints = 0,
                        sprintStaminaReductionPerRank = 0.08f,
                        jumpStaminaReductionPerRank = 0.08f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_shadow_walker",
                        discipline = "StealthAndSurvival",
                        displayName = "Schattenläufer",
                        description = "Erhöht das Schleich-Tempo in der Hocke und dämpft Schrittgeräusche zusätzlich.",
                        effectPerRankDe = "+6 % Schleich-Tempo · -10 % Schleich-Lärm / Rang",
                        maxRank = 4,
                        tier = 2,
                        branchColumn = 0,
                        pathId = "stealth",
                        pathLabelDe = "Schleichen",
                        requiredBranchPoints = 3,
                        crouchSpeedBonusPerRank = 0.06f,
                        crouchNoiseReductionPerRank = 0.10f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_infection_resistance",
                        discipline = "StealthAndSurvival",
                        displayName = "Infektions-Resistenz",
                        description = "Verlängert den Infektions-Countdown und senkt die Ansteckungsgefahr bei Bissen.",
                        effectPerRankDe = "+25 s Infektions-Timer · -4 % Infektions-Chance / Rang",
                        maxRank = 4,
                        tier = 2,
                        branchColumn = 1,
                        pathId = "survival",
                        pathLabelDe = "Immunität & Survival",
                        requiredBranchPoints = 3,
                        infectionTimerBonusSecondsPerRank = 25.0,
                        biteInfectionChanceReductionPerRank = 0.04f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_metabolism",
                        discipline = "StealthAndSurvival",
                        displayName = "Stoffwechsel",
                        description = "Verlangsamt Hunger- und Durstverlust während langer Sperrzonen-Raids.",
                        effectPerRankDe = "-8 % Hunger-/Durst-Abbau / Rang",
                        maxRank = 4,
                        tier = 2,
                        branchColumn = 2,
                        pathId = "endurance",
                        pathLabelDe = "Ausdauer",
                        requiredBranchPoints = 3,
                        hungerThirstDrainReductionPerRank = 0.08f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_night_adaptation",
                        discipline = "StealthAndSurvival",
                        displayName = "Nacht-Adaption",
                        description = "Effizienterer Taschenlampen-Einsatz mit geringerem Batterieverbrauch und höherer Reichweite.",
                        effectPerRankDe = "-15 % Taschenlampen-Verbrauch · +10 % Taschenlampen-Reichweite / Rang",
                        maxRank = 3,
                        tier = 3,
                        branchColumn = 0,
                        pathId = "stealth",
                        pathLabelDe = "Schleichen",
                        requiredBranchPoints = 7,
                        prerequisiteSkillId = "skill_shadow_walker",
                        prerequisiteMinRank = 2,
                        flashlightDrainReductionPerRank = 0.15f,
                        flashlightRangeBonusPerRank = 0.10f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_blood_clotting",
                        discipline = "StealthAndSurvival",
                        displayName = "Blutgerinnung",
                        description = "Reduziert die Wahrscheinlichkeit und den Schaden aktiver Blutungen deutlich.",
                        effectPerRankDe = "-6 % Blutungs-Chance · -10 % Blutungs-Schaden / Rang",
                        maxRank = 4,
                        tier = 3,
                        branchColumn = 1,
                        pathId = "survival",
                        pathLabelDe = "Immunität & Survival",
                        requiredBranchPoints = 7,
                        prerequisiteSkillId = "skill_infection_resistance",
                        prerequisiteMinRank = 2,
                        bleedChanceReductionPerRank = 0.06f,
                        bleedDpsReductionPerRank = 0.10f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_second_wind",
                        discipline = "StealthAndSurvival",
                        displayName = "Zweite Luft",
                        description = "Steigert die Regeneration der Bein-Ausdauer, verkürzt die Pause nach dem Sprinten und senkt Sprungkosten.",
                        effectPerRankDe = "+10 % Ausdauer-Regen · -10 % Ausdauer-Verzögerung · -5 % Sprung-Stamina / Rang",
                        maxRank = 4,
                        tier = 3,
                        branchColumn = 2,
                        pathId = "endurance",
                        pathLabelDe = "Ausdauer",
                        requiredBranchPoints = 7,
                        prerequisiteSkillId = "skill_metabolism",
                        prerequisiteMinRank = 2,
                        legStaminaRegenBonusPerRank = 0.10f,
                        legStaminaRegenDelayReductionPerRank = 0.10f,
                        jumpStaminaReductionPerRank = 0.05f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_capstone_zone_ghost",
                        discipline = "StealthAndSurvival",
                        displayName = "Geist der Sperrzone",
                        description = "Schalldämpfer werden flüsterleise und Gegner bemerken dich nachts deutlich später.",
                        effectPerRankDe = "-20 % Schalldämpfer-Lärm · -15 % Bewegungslärm · -20 % Nacht-Sichtweite Gegner",
                        maxRank = 1,
                        tier = 4,
                        branchColumn = 0,
                        pathId = "stealth",
                        pathLabelDe = "Schleichen",
                        isCapstone = true,
                        requiredBranchPoints = 12,
                        prerequisiteSkillId = "skill_night_adaptation",
                        prerequisiteMinRank = 2,
                        suppressorNoiseReductionPerRank = 0.20f,
                        movementNoiseReductionPerRank = 0.15f,
                        nightEnemySightReductionPerRank = 0.20f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_capstone_iron_constitution",
                        discipline = "StealthAndSurvival",
                        displayName = "Eiserne Konstitution",
                        description = "Halbiert Malus-Deckelungen durch Hunger/Durst und schenkt wertvolle Infektions-Zeit.",
                        effectPerRankDe = "-50 % Hunger-/Durst-Deckelung · +45 s Infektions-Timer",
                        maxRank = 1,
                        tier = 4,
                        branchColumn = 2,
                        pathId = "survival",
                        pathLabelDe = "Immunität & Survival",
                        isCapstone = true,
                        requiredBranchPoints = 12,
                        prerequisiteSkillId = "skill_blood_clotting",
                        prerequisiteMinRank = 2,
                        survivalCapPenaltyReductionPerRank = 0.50f,
                        infectionTimerBonusSecondsPerRank = 45.0
                    },

                    // ===== SCAVENGING & LOGISTICS (10 Skills, 33 Ränge) =====
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_fast_scavenge",
                        discipline = "ScavengingAndLogistics",
                        displayName = "Routine-Plünderer",
                        description = "Erhöht Raid-XP-Ertrag und verkürzt die Anwendungsdauer von Items im Einsatz.",
                        effectPerRankDe = "+6 % Raid-XP · -8 % Item-Nutzungszeit / Rang",
                        maxRank = 4,
                        tier = 1,
                        branchColumn = 0,
                        pathId = "scavenging",
                        pathLabelDe = "Plündern & Handel",
                        requiredBranchPoints = 0,
                        raidXpBonusPerRank = 0.06f,
                        itemUseDurationReductionPerRank = 0.08f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_first_aid",
                        discipline = "ScavengingAndLogistics",
                        displayName = "Erste Hilfe",
                        description = "Verstärkt die Heilwirkung von Verbänden und Medkits im Raid.",
                        effectPerRankDe = "+9 % Heilwirkung / Rang",
                        maxRank = 4,
                        tier = 1,
                        branchColumn = 2,
                        pathId = "medicine",
                        pathLabelDe = "Feldmedizin",
                        requiredBranchPoints = 0,
                        healAmountBonusPerRank = 0.09f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_barter_mastery",
                        discipline = "ScavengingAndLogistics",
                        displayName = "Verhandlungsgeschick",
                        description = "Bessere Kurse beim Hub-Händler: höhere Verkaufserlöse und günstigere Einkaufspreise.",
                        effectPerRankDe = "+5 % Händler-Erlös · -4 % Händler-Kaufpreis / Rang",
                        maxRank = 4,
                        tier = 2,
                        branchColumn = 0,
                        pathId = "scavenging",
                        pathLabelDe = "Plündern & Handel",
                        requiredBranchPoints = 3,
                        traderSellPriceBonusPerRank = 0.05f,
                        traderBuyDiscountPerRank = 0.04f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_bunker_engineer",
                        discipline = "ScavengingAndLogistics",
                        displayName = "Bunker-Ingenieur",
                        description = "Senkt Credit-Kosten für Bunker-Upgrades, Fahrzeuge und Sanitätsbehandlungen.",
                        effectPerRankDe = "-5 % Bunker-/KFZ-Kosten · -5 % Hub-Behandlung / Rang",
                        maxRank = 4,
                        tier = 2,
                        branchColumn = 1,
                        pathId = "logistics",
                        pathLabelDe = "Bunker & Logistik",
                        requiredBranchPoints = 3,
                        bunkerAndVehicleCostDiscountPerRank = 0.05f,
                        hubTreatmentCostDiscountPerRank = 0.05f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_field_medic",
                        discipline = "ScavengingAndLogistics",
                        displayName = "Feld-Sanitäter",
                        description = "Beschleunigt die Nutzung von Ausrüstung und erhöht den Nährwert von Proviant.",
                        effectPerRankDe = "-8 % Item-Nutzungszeit · +10 % Nahrungs-/Wasser-Wirkung / Rang",
                        maxRank = 4,
                        tier = 2,
                        branchColumn = 2,
                        pathId = "medicine",
                        pathLabelDe = "Feldmedizin",
                        requiredBranchPoints = 3,
                        itemUseDurationReductionPerRank = 0.08f,
                        consumableRestoreBonusPerRank = 0.10f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_scrap_salvager",
                        discipline = "ScavengingAndLogistics",
                        displayName = "Schrott-Verwerter",
                        description = "Steigert Händler-Erlöse auf Loot-Gegenstände und erhöht die Exfil-Credit-Prämie.",
                        effectPerRankDe = "+7 % Loot-Erlös · +8 % Exfil-Credits / Rang",
                        maxRank = 4,
                        tier = 3,
                        branchColumn = 0,
                        pathId = "scavenging",
                        pathLabelDe = "Plündern & Handel",
                        requiredBranchPoints = 7,
                        prerequisiteSkillId = "skill_barter_mastery",
                        prerequisiteMinRank = 2,
                        traderLootSellPriceBonusPerRank = 0.07f,
                        extractionCreditsBonusPerRank = 0.08f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_quarantine_logistics",
                        discipline = "ScavengingAndLogistics",
                        displayName = "Quarantäne-Logistik",
                        description = "Optimierte Packordnung schafft zusätzliche Traglast und steigert Raid-Erfahrung.",
                        effectPerRankDe = "+2 kg Traglast · +5 % Raid-XP / Rang",
                        maxRank = 4,
                        tier = 3,
                        branchColumn = 1,
                        pathId = "logistics",
                        pathLabelDe = "Bunker & Logistik",
                        requiredBranchPoints = 7,
                        prerequisiteSkillId = "skill_bunker_engineer",
                        prerequisiteMinRank = 2,
                        carryWeightBonusKgPerRank = 2.0f,
                        raidXpBonusPerRank = 0.05f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_trauma_care",
                        discipline = "ScavengingAndLogistics",
                        displayName = "Trauma-Versorgung",
                        description = "Medkits stoppen ab sofort auch Blutungen und stellen zusätzlich mehr HP wieder her.",
                        effectPerRankDe = "+8 % Heilwirkung · Medkit stoppt Blutung / Rang",
                        maxRank = 3,
                        tier = 3,
                        branchColumn = 2,
                        pathId = "medicine",
                        pathLabelDe = "Feldmedizin",
                        requiredBranchPoints = 7,
                        prerequisiteSkillId = "skill_field_medic",
                        prerequisiteMinRank = 2,
                        medkitCuresBleeding = true,
                        healAmountBonusPerRank = 0.08f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_capstone_master_quartermaster",
                        discipline = "ScavengingAndLogistics",
                        displayName = "Meister-Versorger",
                        description = "Maximale Wirtschaftseffizienz zwischen Bunker-Händler und Exfil-Prämien.",
                        effectPerRankDe = "-10 % Händler-Kaufpreis · +12 % Händler-Erlös · +25 % Exfil-Credits",
                        maxRank = 1,
                        tier = 4,
                        branchColumn = 0,
                        pathId = "scavenging",
                        pathLabelDe = "Plündern & Handel",
                        isCapstone = true,
                        requiredBranchPoints = 12,
                        prerequisiteSkillId = "skill_scrap_salvager",
                        prerequisiteMinRank = 2,
                        traderBuyDiscountPerRank = 0.10f,
                        traderSellPriceBonusPerRank = 0.12f,
                        extractionCreditsBonusPerRank = 0.25f
                    },
                    new SkillDefinitionConfigData
                    {
                        skillId = "skill_capstone_field_surgeon",
                        discipline = "ScavengingAndLogistics",
                        displayName = "Feld-Chirurg",
                        description = "Gegenmittel stabilisieren zusätzlich +25 HP, Medkits stoppen Blutungen und heilen stärker.",
                        effectPerRankDe = "+25 HP durch Gegenmittel · Medkit stoppt Blutung · +15 % Heilwirkung",
                        maxRank = 1,
                        tier = 4,
                        branchColumn = 2,
                        pathId = "medicine",
                        pathLabelDe = "Feldmedizin",
                        isCapstone = true,
                        requiredBranchPoints = 12,
                        prerequisiteSkillId = "skill_trauma_care",
                        prerequisiteMinRank = 2,
                        antidoteHealHpPerRank = 25,
                        medkitCuresBleeding = true,
                        healAmountBonusPerRank = 0.15f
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
    /// and invested Character Skilltree ranks (including per-weapon-class specializations).
    /// Applied deterministically in Hub economy and in-raid simulation.
    /// </summary>
    public sealed class PlayerProgressionModifiers
    {
        private const int WeaponClassArrayLength = 9; // WeaponClass 0..8

        private readonly WeaponClassModifiers[] _weaponModifiers;
        private readonly bool[] _hasClassSpecificSkill;
        private readonly bool _hasCrewMeleeDamage;
        private readonly bool _hasSkillMeleeDamage;
        private readonly bool _hasCrewFirearmDamage;
        private readonly bool _hasSkillFirearmDamage;
        private readonly bool _hasCrewReload;
        private readonly bool _hasSkillReload;
        private readonly bool _hasCrewIncomingDamage;
        private readonly bool _hasSkillIncomingDamage;
        private readonly bool _hasCrewBleedChance;
        private readonly bool _hasSkillBleedChance;
        private readonly bool _hasCrewHungerThirst;
        private readonly bool _hasSkillHungerThirst;
        private readonly bool _hasCrewInfectionTimer;
        private readonly bool _hasSkillInfectionTimer;
        private readonly bool _hasCrewHealAmount;
        private readonly bool _hasSkillHealAmount;
        private readonly bool _hasCrewHubTreatment;
        private readonly bool _hasSkillHubTreatment;
        private readonly bool _hasCrewTraderLoot;
        private readonly bool _hasSkillTraderLoot;
        private readonly bool _hasCrewBunkerCost;
        private readonly bool _hasSkillBunkerCost;

        public static PlayerProgressionModifiers Identity => new PlayerProgressionModifiers();

        public bool CrewBonusesActive { get; }
        public int ActiveSuppliedCrewCount { get; }
        public int TotalInvestedSkillRanks { get; }

        public float HubTreatmentCostMultiplier { get; } = 1.0f;
        public float TraderBuyPriceMultiplier { get; } = 1.0f;
        public float TraderSellPriceGeneralMultiplier { get; } = 1.0f;
        public float TraderSellPriceLootBonusRatio { get; } = 0.0f;
        public float BunkerAndVehicleCreditCostMultiplier { get; } = 1.0f;
        public float ExtractionCreditsRewardMultiplier { get; } = 1.0f;

        public float MeleeDamageMultiplier { get; } = 1.0f;
        public float FirearmDamageMultiplier { get; } = 1.0f;
        public float ReloadDurationMultiplier { get; } = 1.0f;
        public float FirearmRecoilMultiplier { get; } = 1.0f;
        public float FirearmSpreadAdsMultiplier { get; } = 1.0f;
        public float FirearmAdsSpeedMultiplier { get; } = 1.0f;
        public float CombatArmStaminaCostMultiplier { get; } = 1.0f;
        public int MaxHpBonus { get; }
        public float ArmStaminaRegenMultiplier { get; } = 1.0f;
        public float ArmStaminaRegenDelayMultiplier { get; } = 1.0f;
        public float LegStaminaRegenMultiplier { get; } = 1.0f;
        public float LegStaminaRegenDelayMultiplier { get; } = 1.0f;
        public float MeleeKillArmStaminaRefund { get; }
        public float MoveSlowResistanceRatio { get; }
        public float BruiserStaminaDrainMultiplier { get; } = 1.0f;
        public float CarryWeightBonusKg { get; }

        public float MovementNoiseRadiusMultiplier { get; } = 1.0f;
        public float CrouchSpeedMultiplier { get; } = 1.0f;
        public float CrouchNoiseRadiusMultiplier { get; } = 1.0f;
        public float SuppressorNoiseRadiusMultiplier { get; } = 1.0f;
        public float NightEnemySightMultiplier { get; } = 1.0f;
        public float SprintStaminaDrainMultiplier { get; } = 1.0f;
        public float JumpStaminaCostMultiplier { get; } = 1.0f;
        public float IncomingDamageMultiplier { get; } = 1.0f;
        public float BiteBleedChanceReduction { get; }
        public float BleedDpsMultiplier { get; } = 1.0f;
        public float BiteInfectionChanceReduction { get; }
        public float SurvivalCapPenaltyMultiplier { get; } = 1.0f;
        public float HungerThirstDrainMultiplier { get; } = 1.0f;
        public double InfectionTimerBonusSeconds { get; }
        public float FlashlightDrainMultiplier { get; } = 1.0f;
        public float FlashlightRangeMultiplier { get; } = 1.0f;

        public float HealAmountMultiplier { get; } = 1.0f;
        public float ConsumableRestoreMultiplier { get; } = 1.0f;
        public bool MedkitCuresBleeding { get; }
        public int AntidoteHealHp { get; }
        public float ItemUseDurationMultiplier { get; } = 1.0f;
        public float RaidXpRewardMultiplier { get; } = 1.0f;

        private PlayerProgressionModifiers()
        {
            _weaponModifiers = CreateIdentityWeaponModifiersArray();
            _hasClassSpecificSkill = new bool[WeaponClassArrayLength];
        }

        private PlayerProgressionModifiers(
            bool crewBonusesActive,
            int activeSuppliedCrewCount,
            int totalInvestedSkillRanks,
            WeaponClassModifiers[] weaponModifiers,
            bool[] hasClassSpecificSkill,
            float hubTreatmentCostMultiplier,
            float traderBuyPriceMultiplier,
            float traderSellPriceGeneralMultiplier,
            float traderSellPriceLootBonusRatio,
            float bunkerAndVehicleCreditCostMultiplier,
            float extractionCreditsRewardMultiplier,
            float meleeDamageMultiplier,
            float firearmDamageMultiplier,
            float reloadDurationMultiplier,
            float firearmRecoilMultiplier,
            float firearmSpreadAdsMultiplier,
            float firearmAdsSpeedMultiplier,
            float combatArmStaminaCostMultiplier,
            int maxHpBonus,
            float armStaminaRegenMultiplier,
            float armStaminaRegenDelayMultiplier,
            float legStaminaRegenMultiplier,
            float legStaminaRegenDelayMultiplier,
            float meleeKillArmStaminaRefund,
            float moveSlowResistanceRatio,
            float bruiserStaminaDrainMultiplier,
            float carryWeightBonusKg,
            float movementNoiseRadiusMultiplier,
            float crouchSpeedMultiplier,
            float crouchNoiseRadiusMultiplier,
            float suppressorNoiseRadiusMultiplier,
            float nightEnemySightMultiplier,
            float sprintStaminaDrainMultiplier,
            float incomingDamageMultiplier,
            float biteBleedChanceReduction,
            float bleedDpsMultiplier,
            float biteInfectionChanceReduction,
            float survivalCapPenaltyMultiplier,
            float hungerThirstDrainMultiplier,
            double infectionTimerBonusSeconds,
            float flashlightDrainMultiplier,
            float flashlightRangeMultiplier,
            float healAmountMultiplier,
            float consumableRestoreMultiplier,
            bool medkitCuresBleeding,
            int antidoteHealHp,
            float itemUseDurationMultiplier,
            float raidXpRewardMultiplier,
            bool hasCrewMeleeDamage,
            bool hasSkillMeleeDamage,
            bool hasCrewFirearmDamage,
            bool hasSkillFirearmDamage,
            bool hasCrewReload,
            bool hasSkillReload,
            bool hasCrewIncomingDamage,
            bool hasSkillIncomingDamage,
            bool hasCrewBleedChance,
            bool hasSkillBleedChance,
            bool hasCrewHungerThirst,
            bool hasSkillHungerThirst,
            bool hasCrewInfectionTimer,
            bool hasSkillInfectionTimer,
            bool hasCrewHealAmount,
            bool hasSkillHealAmount,
            bool hasCrewHubTreatment,
            bool hasSkillHubTreatment,
            bool hasCrewTraderLoot,
            bool hasSkillTraderLoot,
            bool hasCrewBunkerCost,
            bool hasSkillBunkerCost,
            float jumpStaminaCostMultiplier = 1.0f)
        {
            CrewBonusesActive = crewBonusesActive;
            ActiveSuppliedCrewCount = activeSuppliedCrewCount;
            TotalInvestedSkillRanks = totalInvestedSkillRanks;
            _weaponModifiers = weaponModifiers ?? CreateIdentityWeaponModifiersArray();
            _hasClassSpecificSkill = hasClassSpecificSkill ?? new bool[WeaponClassArrayLength];

            HubTreatmentCostMultiplier = Math.Clamp(hubTreatmentCostMultiplier, 0.40f, 1.0f);
            TraderBuyPriceMultiplier = Math.Clamp(traderBuyPriceMultiplier, 0.65f, 1.0f);
            TraderSellPriceGeneralMultiplier = Math.Clamp(traderSellPriceGeneralMultiplier, 1.0f, 2.0f);
            TraderSellPriceLootBonusRatio = Math.Clamp(traderSellPriceLootBonusRatio, 0.0f, 1.0f);
            BunkerAndVehicleCreditCostMultiplier = Math.Clamp(bunkerAndVehicleCreditCostMultiplier, 0.55f, 1.0f);
            ExtractionCreditsRewardMultiplier = Math.Clamp(extractionCreditsRewardMultiplier, 1.0f, 2.0f);

            MeleeDamageMultiplier = Math.Clamp(meleeDamageMultiplier, 1.0f, 2.5f);
            FirearmDamageMultiplier = Math.Clamp(firearmDamageMultiplier, 1.0f, 2.5f);
            ReloadDurationMultiplier = Math.Clamp(reloadDurationMultiplier, 0.40f, 1.0f);
            FirearmRecoilMultiplier = Math.Clamp(firearmRecoilMultiplier, 0.35f, 1.0f);
            FirearmSpreadAdsMultiplier = Math.Clamp(firearmSpreadAdsMultiplier, 0.35f, 1.0f);
            FirearmAdsSpeedMultiplier = Math.Clamp(firearmAdsSpeedMultiplier, 1.0f, 2.0f);
            CombatArmStaminaCostMultiplier = Math.Clamp(combatArmStaminaCostMultiplier, 0.40f, 1.0f);
            MaxHpBonus = Math.Max(0, maxHpBonus);
            ArmStaminaRegenMultiplier = Math.Clamp(armStaminaRegenMultiplier, 1.0f, 2.0f);
            ArmStaminaRegenDelayMultiplier = Math.Clamp(armStaminaRegenDelayMultiplier, 0.40f, 1.0f);
            LegStaminaRegenMultiplier = Math.Clamp(legStaminaRegenMultiplier, 1.0f, 2.0f);
            LegStaminaRegenDelayMultiplier = Math.Clamp(legStaminaRegenDelayMultiplier, 0.40f, 1.0f);
            MeleeKillArmStaminaRefund = Math.Clamp(meleeKillArmStaminaRefund, 0.0f, 60.0f);
            MoveSlowResistanceRatio = Math.Clamp(moveSlowResistanceRatio, 0.0f, 0.75f);
            BruiserStaminaDrainMultiplier = Math.Clamp(bruiserStaminaDrainMultiplier, 0.25f, 1.0f);
            CarryWeightBonusKg = Math.Clamp(carryWeightBonusKg, 0.0f, 40.0f);

            MovementNoiseRadiusMultiplier = Math.Clamp(movementNoiseRadiusMultiplier, 0.45f, 1.0f);
            CrouchSpeedMultiplier = Math.Clamp(crouchSpeedMultiplier, 1.0f, 1.50f);
            CrouchNoiseRadiusMultiplier = Math.Clamp(crouchNoiseRadiusMultiplier, 0.40f, 1.0f);
            SuppressorNoiseRadiusMultiplier = Math.Clamp(suppressorNoiseRadiusMultiplier, 0.50f, 1.0f);
            NightEnemySightMultiplier = Math.Clamp(nightEnemySightMultiplier, 0.50f, 1.0f);
            SprintStaminaDrainMultiplier = Math.Clamp(sprintStaminaDrainMultiplier, 0.50f, 1.0f);
            JumpStaminaCostMultiplier = SimMath.ClampFinite(jumpStaminaCostMultiplier, 0.40f, 1.0f, 1.0f);
            IncomingDamageMultiplier = Math.Clamp(incomingDamageMultiplier, 0.50f, 1.0f);
            BiteBleedChanceReduction = Math.Clamp(biteBleedChanceReduction, 0.0f, 0.85f);
            BleedDpsMultiplier = Math.Clamp(bleedDpsMultiplier, 0.35f, 1.0f);
            BiteInfectionChanceReduction = Math.Clamp(biteInfectionChanceReduction, 0.0f, 0.60f);
            SurvivalCapPenaltyMultiplier = Math.Clamp(survivalCapPenaltyMultiplier, 0.25f, 1.0f);
            HungerThirstDrainMultiplier = Math.Clamp(hungerThirstDrainMultiplier, 0.50f, 1.0f);
            InfectionTimerBonusSeconds = Math.Max(0.0, infectionTimerBonusSeconds);
            FlashlightDrainMultiplier = Math.Clamp(flashlightDrainMultiplier, 0.35f, 1.0f);
            FlashlightRangeMultiplier = Math.Clamp(flashlightRangeMultiplier, 1.0f, 1.60f);

            HealAmountMultiplier = Math.Clamp(healAmountMultiplier, 1.0f, 2.5f);
            ConsumableRestoreMultiplier = Math.Clamp(consumableRestoreMultiplier, 1.0f, 2.0f);
            MedkitCuresBleeding = medkitCuresBleeding;
            AntidoteHealHp = Math.Max(0, antidoteHealHp);
            ItemUseDurationMultiplier = Math.Clamp(itemUseDurationMultiplier, 0.40f, 1.0f);
            RaidXpRewardMultiplier = Math.Clamp(raidXpRewardMultiplier, 1.0f, 2.5f);

            _hasCrewMeleeDamage = hasCrewMeleeDamage;
            _hasSkillMeleeDamage = hasSkillMeleeDamage;
            _hasCrewFirearmDamage = hasCrewFirearmDamage;
            _hasSkillFirearmDamage = hasSkillFirearmDamage;
            _hasCrewReload = hasCrewReload;
            _hasSkillReload = hasSkillReload;
            _hasCrewIncomingDamage = hasCrewIncomingDamage;
            _hasSkillIncomingDamage = hasSkillIncomingDamage;
            _hasCrewBleedChance = hasCrewBleedChance;
            _hasSkillBleedChance = hasSkillBleedChance;
            _hasCrewHungerThirst = hasCrewHungerThirst;
            _hasSkillHungerThirst = hasSkillHungerThirst;
            _hasCrewInfectionTimer = hasCrewInfectionTimer;
            _hasSkillInfectionTimer = hasSkillInfectionTimer;
            _hasCrewHealAmount = hasCrewHealAmount;
            _hasSkillHealAmount = hasSkillHealAmount;
            _hasCrewHubTreatment = hasCrewHubTreatment;
            _hasSkillHubTreatment = hasSkillHubTreatment;
            _hasCrewTraderLoot = hasCrewTraderLoot;
            _hasSkillTraderLoot = hasSkillTraderLoot;
            _hasCrewBunkerCost = hasCrewBunkerCost;
            _hasSkillBunkerCost = hasSkillBunkerCost;
        }

        private struct WeaponClassAccumulator
        {
            public float DamageBonus;
            public float CooldownReduction;
            public float ReloadSpeedBonus;
            public float SpreadHipReduction;
            public float SpreadAdsReduction;
            public float RecoilReduction;
            public float SustainedBloomReduction;
            public float FullAutoSpreadReduction;
            public float AdsSpeedBonus;
            public float RangeBonus;
            public float MuzzleVelocityBonus;
            public float HeadshotBonus;
            public float ArmorPenetrationBonus;
            public float MagazineCapacityBonusRatio;
            public int MagazineMinFlatBonus;
            public int ExtraPelletCount;
            public float ArmStaminaReduction;
            public float NoiseReduction;
            public float CrouchSpreadRecoilReduction;

            public WeaponClassModifiers Build()
            {
                return new WeaponClassModifiers(
                    damageMul: 1.0f + DamageBonus,
                    cooldownMul: 1.0f - CooldownReduction,
                    reloadDurationMul: 1.0f - ReloadSpeedBonus,
                    spreadHipMul: 1.0f - SpreadHipReduction,
                    spreadAdsMul: 1.0f - SpreadAdsReduction,
                    recoilMul: 1.0f - RecoilReduction,
                    sustainedBloomMul: 1.0f - SustainedBloomReduction,
                    fullAutoSpreadMul: 1.0f - FullAutoSpreadReduction,
                    adsSpeedMul: 1.0f + AdsSpeedBonus,
                    rangeMul: 1.0f + RangeBonus,
                    muzzleVelocityMul: 1.0f + MuzzleVelocityBonus,
                    headshotBonusMul: 1.0f + HeadshotBonus,
                    armorPenetrationBonus: ArmorPenetrationBonus,
                    magazineCapacityBonusRatio: MagazineCapacityBonusRatio,
                    magazineMinFlatBonus: MagazineMinFlatBonus,
                    extraPelletCount: ExtraPelletCount,
                    armStaminaCostMul: 1.0f - ArmStaminaReduction,
                    noiseRadiusMul: 1.0f - NoiseReduction,
                    crouchSpreadRecoilBonusMul: 1.0f - CrouchSpreadRecoilReduction);
            }
        }

        private static WeaponClassModifiers[] CreateIdentityWeaponModifiersArray()
        {
            var arr = new WeaponClassModifiers[WeaponClassArrayLength];
            for (int i = 0; i < arr.Length; i++)
            {
                arr[i] = WeaponClassModifiers.Identity;
            }

            return arr;
        }

        private static bool IsMeleeClass(WeaponClass wc) =>
            wc == WeaponClass.MeleeLight || wc == WeaponClass.MeleeHeavy;

        private static bool IsFirearmClass(WeaponClass wc) =>
            wc == WeaponClass.Pistol || wc == WeaponClass.Smg || wc == WeaponClass.Shotgun ||
            wc == WeaponClass.Carbine || wc == WeaponClass.Dmr || wc == WeaponClass.Sniper;

        internal static bool TargetsAllMelee(SkillDefinition skill)
        {
            if (skill.TargetWeaponClasses == null || skill.TargetWeaponClasses.Count == 0)
            {
                return true;
            }

            return skill.AppliesToWeaponClass(WeaponClass.MeleeLight) &&
                   skill.AppliesToWeaponClass(WeaponClass.MeleeHeavy);
        }

        internal static bool TargetsAllFirearms(SkillDefinition skill)
        {
            if (skill.TargetWeaponClasses == null || skill.TargetWeaponClasses.Count == 0)
            {
                return true;
            }

            return skill.AppliesToWeaponClass(WeaponClass.Pistol) &&
                   skill.AppliesToWeaponClass(WeaponClass.Smg) &&
                   skill.AppliesToWeaponClass(WeaponClass.Shotgun) &&
                   skill.AppliesToWeaponClass(WeaponClass.Carbine) &&
                   skill.AppliesToWeaponClass(WeaponClass.Dmr) &&
                   skill.AppliesToWeaponClass(WeaponClass.Sniper);
        }

        public WeaponClassModifiers GetWeaponModifiers(WeaponClass weaponClass)
        {
            int idx = (int)weaponClass;
            if (idx <= 0 || idx >= _weaponModifiers.Length)
            {
                return WeaponClassModifiers.Identity;
            }

            return _weaponModifiers[idx];
        }

        public static PlayerProgressionModifiers Compute(PlayerProfileState profile, CrewAndSkillsConfig config)
        {
            if (profile == null)
            {
                return Identity;
            }

            CrewAndSkillsConfig cfg = config ?? CrewAndSkillsConfig.Default();
            var classAcc = new WeaponClassAccumulator[WeaponClassArrayLength];
            var hasClassSpecificSkill = new bool[WeaponClassArrayLength];

            float treatmentDiscount = 0f;
            float traderBuyDiscount = 0f;
            float traderSellGeneralBonus = 0f;
            float traderSellLootBonus = 0f;
            float bunkerCostDiscount = 0f;
            float extractionCreditsBonus = 0f;

            float meleeGlobalBonus = 0f;
            float firearmGlobalBonus = 0f;
            float reloadGlobalSpeedBonus = 0f;
            float firearmGlobalRecoilReduction = 0f;
            float firearmGlobalSpreadAdsReduction = 0f;
            float firearmGlobalAdsSpeedBonus = 0f;
            float armStaminaGlobalReduction = 0f;
            int maxHpBonus = 0;
            float armStaminaRegenBonus = 0f;
            float armStaminaRegenDelayRed = 0f;
            float legStaminaRegenBonus = 0f;
            float legStaminaRegenDelayRed = 0f;
            float meleeKillArmStaminaRefund = 0f;
            float moveSlowResistance = 0f;
            float bruiserStaminaDrainRes = 0f;
            float carryWeightBonusKg = 0f;

            float moveNoiseReduction = 0f;
            float crouchSpeedBonus = 0f;
            float crouchNoiseReduction = 0f;
            float suppressorNoiseReduction = 0f;
            float nightEnemySightReduction = 0f;
            float sprintStaminaReduction = 0f;
            float jumpStaminaReduction = 0f;
            float incomingDmgReduction = 0f;
            float bleedChanceReduction = 0f;
            float bleedDpsReduction = 0f;
            float biteInfectionChanceRed = 0f;
            float survivalCapPenaltyRed = 0f;
            float hungerThirstReduction = 0f;
            double infectionTimerBonus = 0.0;
            float flashlightDrainReduction = 0f;
            float flashlightRangeBonus = 0f;

            float healBonus = 0f;
            float consumableRestoreBonus = 0f;
            bool medkitCuresBleeding = false;
            int antidoteHealHp = 0;
            float itemUseReduction = 0f;
            float raidXpBonus = 0f;

            bool hasCrewMelee = false, hasSkillMelee = false;
            bool hasCrewFirearm = false, hasSkillFirearm = false;
            bool hasCrewReload = false, hasSkillReload = false;
            bool hasCrewIncoming = false, hasSkillIncoming = false;
            bool hasCrewBleed = false, hasSkillBleed = false;
            bool hasCrewHunger = false, hasSkillHunger = false;
            bool hasCrewInfection = false, hasSkillInfection = false;
            bool hasCrewHeal = false, hasSkillHeal = false;
            bool hasCrewTreatment = false, hasSkillTreatment = false;
            bool hasCrewLoot = false, hasSkillLoot = false;
            bool hasCrewBunker = false, hasSkillBunker = false;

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
                    if (role.HubTreatmentCostDiscountRatio > 0f) { treatmentDiscount += role.HubTreatmentCostDiscountRatio; hasCrewTreatment = true; }
                    if (role.HealAmountBonusRatio > 0f) { healBonus += role.HealAmountBonusRatio; hasCrewHeal = true; }
                    if (role.InfectionTimerBonusSeconds > 0.0) { infectionTimerBonus += role.InfectionTimerBonusSeconds; hasCrewInfection = true; }
                    if (role.FirearmDamageBonusRatio > 0f)
                    {
                        firearmGlobalBonus += role.FirearmDamageBonusRatio;
                        hasCrewFirearm = true;
                        for (int c = 1; c < WeaponClassArrayLength; c++)
                        {
                            if (IsFirearmClass((WeaponClass)c))
                            {
                                classAcc[c].DamageBonus += role.FirearmDamageBonusRatio;
                            }
                        }
                    }

                    if (role.MeleeDamageBonusRatio > 0f)
                    {
                        meleeGlobalBonus += role.MeleeDamageBonusRatio;
                        hasCrewMelee = true;
                        for (int c = 1; c < WeaponClassArrayLength; c++)
                        {
                            if (IsMeleeClass((WeaponClass)c))
                            {
                                classAcc[c].DamageBonus += role.MeleeDamageBonusRatio;
                            }
                        }
                    }

                    if (role.ReloadSpeedBonusRatio > 0f)
                    {
                        reloadGlobalSpeedBonus += role.ReloadSpeedBonusRatio;
                        hasCrewReload = true;
                        for (int c = 1; c < WeaponClassArrayLength; c++)
                        {
                            if (IsFirearmClass((WeaponClass)c))
                            {
                                classAcc[c].ReloadSpeedBonus += role.ReloadSpeedBonusRatio;
                            }
                        }
                    }

                    if (role.IncomingDamageReductionRatio > 0f) { incomingDmgReduction += role.IncomingDamageReductionRatio; hasCrewIncoming = true; }
                    if (role.BleedChanceReduction > 0f) { bleedChanceReduction += role.BleedChanceReduction; hasCrewBleed = true; }
                    if (role.HungerThirstDrainReductionRatio > 0f) { hungerThirstReduction += role.HungerThirstDrainReductionRatio; hasCrewHunger = true; }
                    if (role.TechAndLootSellPriceBonusRatio > 0f) { traderSellLootBonus += role.TechAndLootSellPriceBonusRatio; hasCrewLoot = true; }
                    if (role.BunkerAndVehicleCostDiscountRatio > 0f) { bunkerCostDiscount += role.BunkerAndVehicleCostDiscountRatio; hasCrewBunker = true; }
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
                bool hasExplicitTargets = skill.TargetWeaponClasses != null && skill.TargetWeaponClasses.Count > 0;
                bool allMelee = TargetsAllMelee(skill);
                bool allFirearms = TargetsAllFirearms(skill);
                bool isSpecificTarget = hasExplicitTargets && !allMelee && !allFirearms;

                // Global summary projections for melee/firearm/reload/recoil/ads/armStamina
                if (skill.MeleeDamageBonusPerRank > 0f && allMelee) { meleeGlobalBonus += skill.MeleeDamageBonusPerRank * rank; hasSkillMelee = true; }
                if (skill.FirearmDamageBonusPerRank > 0f && allFirearms) { firearmGlobalBonus += skill.FirearmDamageBonusPerRank * rank; hasSkillFirearm = true; }
                if (skill.ReloadSpeedBonusPerRank > 0f && allFirearms) { reloadGlobalSpeedBonus += skill.ReloadSpeedBonusPerRank * rank; hasSkillReload = true; }
                if (skill.RecoilReductionPerRank > 0f && allFirearms) { firearmGlobalRecoilReduction += skill.RecoilReductionPerRank * rank; }
                if (skill.SpreadAdsReductionPerRank > 0f && allFirearms) { firearmGlobalSpreadAdsReduction += skill.SpreadAdsReductionPerRank * rank; }
                if (skill.AdsSpeedBonusPerRank > 0f && allFirearms) { firearmGlobalAdsSpeedBonus += skill.AdsSpeedBonusPerRank * rank; }
                if (skill.ArmStaminaCostReductionPerRank > 0f && (!hasExplicitTargets || allMelee)) { armStaminaGlobalReduction += skill.ArmStaminaCostReductionPerRank * rank; }

                // Per-weapon-class accumulation (single-counted!)
                for (int c = 1; c < WeaponClassArrayLength; c++)
                {
                    WeaponClass wc = (WeaponClass)c;
                    if (!skill.AppliesToWeaponClass(wc))
                    {
                        continue;
                    }

                    bool isMelee = IsMeleeClass(wc);
                    bool isFirearm = IsFirearmClass(wc);
                    bool appliedSpecific = false;

                    if (skill.MeleeDamageBonusPerRank > 0f && (hasExplicitTargets || isMelee))
                    {
                        classAcc[c].DamageBonus += skill.MeleeDamageBonusPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.FirearmDamageBonusPerRank > 0f && (hasExplicitTargets || isFirearm))
                    {
                        classAcc[c].DamageBonus += skill.FirearmDamageBonusPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.WeaponDamageBonusPerRank > 0f)
                    {
                        classAcc[c].DamageBonus += skill.WeaponDamageBonusPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.WeaponCooldownReductionPerRank > 0f)
                    {
                        classAcc[c].CooldownReduction += skill.WeaponCooldownReductionPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.ReloadSpeedBonusPerRank > 0f && (hasExplicitTargets || isFirearm))
                    {
                        classAcc[c].ReloadSpeedBonus += skill.ReloadSpeedBonusPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.SpreadHipReductionPerRank > 0f && (hasExplicitTargets || isFirearm))
                    {
                        classAcc[c].SpreadHipReduction += skill.SpreadHipReductionPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.SpreadAdsReductionPerRank > 0f && (hasExplicitTargets || isFirearm))
                    {
                        classAcc[c].SpreadAdsReduction += skill.SpreadAdsReductionPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.RecoilReductionPerRank > 0f && (hasExplicitTargets || isFirearm))
                    {
                        classAcc[c].RecoilReduction += skill.RecoilReductionPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.SustainedBloomReductionPerRank > 0f && (hasExplicitTargets || isFirearm))
                    {
                        classAcc[c].SustainedBloomReduction += skill.SustainedBloomReductionPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.FullAutoSpreadReductionPerRank > 0f && (hasExplicitTargets || isFirearm))
                    {
                        classAcc[c].FullAutoSpreadReduction += skill.FullAutoSpreadReductionPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.AdsSpeedBonusPerRank > 0f && (hasExplicitTargets || isFirearm))
                    {
                        classAcc[c].AdsSpeedBonus += skill.AdsSpeedBonusPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.RangeBonusPerRank > 0f)
                    {
                        classAcc[c].RangeBonus += skill.RangeBonusPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.MuzzleVelocityBonusPerRank > 0f && (hasExplicitTargets || isFirearm))
                    {
                        classAcc[c].MuzzleVelocityBonus += skill.MuzzleVelocityBonusPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.HeadshotBonusPerRank > 0f)
                    {
                        classAcc[c].HeadshotBonus += skill.HeadshotBonusPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.ArmorPenetrationBonusPerRank > 0f)
                    {
                        classAcc[c].ArmorPenetrationBonus += skill.ArmorPenetrationBonusPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.MagazineCapacityBonusRatioPerRank > 0f && (hasExplicitTargets || isFirearm))
                    {
                        classAcc[c].MagazineCapacityBonusRatio += skill.MagazineCapacityBonusRatioPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.MagazineMinFlatBonusPerRank > 0 && (hasExplicitTargets || isFirearm))
                    {
                        classAcc[c].MagazineMinFlatBonus += skill.MagazineMinFlatBonusPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.ExtraPelletCountPerRank > 0 && (hasExplicitTargets || isFirearm))
                    {
                        classAcc[c].ExtraPelletCount += skill.ExtraPelletCountPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.ArmStaminaCostReductionPerRank > 0f)
                    {
                        classAcc[c].ArmStaminaReduction += skill.ArmStaminaCostReductionPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.WeaponNoiseReductionPerRank > 0f)
                    {
                        classAcc[c].NoiseReduction += skill.WeaponNoiseReductionPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (skill.CrouchSpreadRecoilReductionPerRank > 0f && (hasExplicitTargets || isFirearm))
                    {
                        classAcc[c].CrouchSpreadRecoilReduction += skill.CrouchSpreadRecoilReductionPerRank * rank;
                        if (isSpecificTarget) appliedSpecific = true;
                    }

                    if (appliedSpecific)
                    {
                        hasClassSpecificSkill[c] = true;
                    }
                }

                // Physique / Global combat
                maxHpBonus += skill.MaxHpBonusPerRank * rank;
                if (skill.IncomingDamageReductionPerRank > 0f) { incomingDmgReduction += skill.IncomingDamageReductionPerRank * rank; hasSkillIncoming = true; }
                armStaminaRegenBonus += skill.ArmStaminaRegenBonusPerRank * rank;
                armStaminaRegenDelayRed += skill.ArmStaminaRegenDelayReductionPerRank * rank;
                meleeKillArmStaminaRefund += skill.MeleeKillArmStaminaRefundPerRank * rank;
                moveSlowResistance += skill.MoveSlowResistancePerRank * rank;
                bruiserStaminaDrainRes += skill.BruiserStaminaDrainResistancePerRank * rank;
                carryWeightBonusKg += skill.CarryWeightBonusKgPerRank * rank;

                // Stealth / Survival / Infection / Light
                moveNoiseReduction += skill.MovementNoiseReductionPerRank * rank;
                crouchSpeedBonus += skill.CrouchSpeedBonusPerRank * rank;
                crouchNoiseReduction += skill.CrouchNoiseReductionPerRank * rank;
                suppressorNoiseReduction += skill.SuppressorNoiseReductionPerRank * rank;
                nightEnemySightReduction += skill.NightEnemySightReductionPerRank * rank;
                sprintStaminaReduction += skill.SprintStaminaReductionPerRank * rank;
                jumpStaminaReduction += skill.JumpStaminaReductionPerRank * rank;
                legStaminaRegenBonus += skill.LegStaminaRegenBonusPerRank * rank;
                legStaminaRegenDelayRed += skill.LegStaminaRegenDelayReductionPerRank * rank;
                if (skill.InfectionTimerBonusSecondsPerRank > 0.0) { infectionTimerBonus += skill.InfectionTimerBonusSecondsPerRank * rank; hasSkillInfection = true; }
                biteInfectionChanceRed += skill.BiteInfectionChanceReductionPerRank * rank;
                survivalCapPenaltyRed += skill.SurvivalCapPenaltyReductionPerRank * rank;
                if (skill.HungerThirstDrainReductionPerRank > 0f) { hungerThirstReduction += skill.HungerThirstDrainReductionPerRank * rank; hasSkillHunger = true; }
                if (skill.BleedChanceReductionPerRank > 0f) { bleedChanceReduction += skill.BleedChanceReductionPerRank * rank; hasSkillBleed = true; }
                bleedDpsReduction += skill.BleedDpsReductionPerRank * rank;
                flashlightDrainReduction += skill.FlashlightDrainReductionPerRank * rank;
                flashlightRangeBonus += skill.FlashlightRangeBonusPerRank * rank;

                // Scavenging / Logistics / Medicine / Economy
                raidXpBonus += skill.RaidXpBonusPerRank * rank;
                itemUseReduction += skill.ItemUseDurationReductionPerRank * rank;
                if (skill.HealAmountBonusPerRank > 0f) { healBonus += skill.HealAmountBonusPerRank * rank; hasSkillHeal = true; }
                consumableRestoreBonus += skill.ConsumableRestoreBonusPerRank * rank;
                if (skill.MedkitCuresBleeding) { medkitCuresBleeding = true; }
                antidoteHealHp += skill.AntidoteHealHpPerRank * rank;
                traderBuyDiscount += skill.TraderBuyDiscountPerRank * rank;
                traderSellGeneralBonus += skill.TraderSellPriceBonusPerRank * rank;
                if (skill.TraderLootSellPriceBonusPerRank > 0f) { traderSellLootBonus += skill.TraderLootSellPriceBonusPerRank * rank; hasSkillLoot = true; }
                if (skill.BunkerAndVehicleCostDiscountPerRank > 0f) { bunkerCostDiscount += skill.BunkerAndVehicleCostDiscountPerRank * rank; hasSkillBunker = true; }
                if (skill.HubTreatmentCostDiscountPerRank > 0f) { treatmentDiscount += skill.HubTreatmentCostDiscountPerRank * rank; hasSkillTreatment = true; }
                extractionCreditsBonus += skill.ExtractionCreditsBonusPerRank * rank;
            }

            var builtWeaponModifiers = new WeaponClassModifiers[WeaponClassArrayLength];
            builtWeaponModifiers[0] = WeaponClassModifiers.Identity;
            for (int c = 1; c < WeaponClassArrayLength; c++)
            {
                builtWeaponModifiers[c] = classAcc[c].Build();
            }

            return new PlayerProgressionModifiers(
                crewBonusesActive: crewSupplied && suppliedCrewCount > 0,
                activeSuppliedCrewCount: suppliedCrewCount,
                totalInvestedSkillRanks: totalSkillRanks,
                weaponModifiers: builtWeaponModifiers,
                hasClassSpecificSkill: hasClassSpecificSkill,
                hubTreatmentCostMultiplier: 1.0f - treatmentDiscount,
                traderBuyPriceMultiplier: 1.0f - traderBuyDiscount,
                traderSellPriceGeneralMultiplier: 1.0f + traderSellGeneralBonus,
                traderSellPriceLootBonusRatio: traderSellLootBonus,
                bunkerAndVehicleCreditCostMultiplier: 1.0f - bunkerCostDiscount,
                extractionCreditsRewardMultiplier: 1.0f + extractionCreditsBonus,
                meleeDamageMultiplier: 1.0f + meleeGlobalBonus,
                firearmDamageMultiplier: 1.0f + firearmGlobalBonus,
                reloadDurationMultiplier: 1.0f - reloadGlobalSpeedBonus,
                firearmRecoilMultiplier: 1.0f - firearmGlobalRecoilReduction,
                firearmSpreadAdsMultiplier: 1.0f - firearmGlobalSpreadAdsReduction,
                firearmAdsSpeedMultiplier: 1.0f + firearmGlobalAdsSpeedBonus,
                combatArmStaminaCostMultiplier: 1.0f - armStaminaGlobalReduction,
                maxHpBonus: maxHpBonus,
                armStaminaRegenMultiplier: 1.0f + armStaminaRegenBonus,
                armStaminaRegenDelayMultiplier: 1.0f - armStaminaRegenDelayRed,
                legStaminaRegenMultiplier: 1.0f + legStaminaRegenBonus,
                legStaminaRegenDelayMultiplier: 1.0f - legStaminaRegenDelayRed,
                meleeKillArmStaminaRefund: meleeKillArmStaminaRefund,
                moveSlowResistanceRatio: moveSlowResistance,
                bruiserStaminaDrainMultiplier: 1.0f - bruiserStaminaDrainRes,
                carryWeightBonusKg: carryWeightBonusKg,
                movementNoiseRadiusMultiplier: 1.0f - moveNoiseReduction,
                crouchSpeedMultiplier: 1.0f + crouchSpeedBonus,
                crouchNoiseRadiusMultiplier: 1.0f - crouchNoiseReduction,
                suppressorNoiseRadiusMultiplier: 1.0f - suppressorNoiseReduction,
                nightEnemySightMultiplier: 1.0f - nightEnemySightReduction,
                sprintStaminaDrainMultiplier: 1.0f - sprintStaminaReduction,
                incomingDamageMultiplier: 1.0f - incomingDmgReduction,
                biteBleedChanceReduction: bleedChanceReduction,
                bleedDpsMultiplier: 1.0f - bleedDpsReduction,
                biteInfectionChanceReduction: biteInfectionChanceRed,
                survivalCapPenaltyMultiplier: 1.0f - survivalCapPenaltyRed,
                hungerThirstDrainMultiplier: 1.0f - hungerThirstReduction,
                infectionTimerBonusSeconds: infectionTimerBonus,
                flashlightDrainMultiplier: 1.0f - flashlightDrainReduction,
                flashlightRangeMultiplier: 1.0f + flashlightRangeBonus,
                healAmountMultiplier: 1.0f + healBonus,
                consumableRestoreMultiplier: 1.0f + consumableRestoreBonus,
                medkitCuresBleeding: medkitCuresBleeding,
                antidoteHealHp: antidoteHealHp,
                itemUseDurationMultiplier: 1.0f - itemUseReduction,
                raidXpRewardMultiplier: 1.0f + raidXpBonus,
                hasCrewMeleeDamage: hasCrewMelee,
                hasSkillMeleeDamage: hasSkillMelee,
                hasCrewFirearmDamage: hasCrewFirearm,
                hasSkillFirearmDamage: hasSkillFirearm,
                hasCrewReload: hasCrewReload,
                hasSkillReload: hasSkillReload,
                hasCrewIncomingDamage: hasCrewIncoming,
                hasSkillIncomingDamage: hasSkillIncoming,
                hasCrewBleedChance: hasCrewBleed,
                hasSkillBleedChance: hasSkillBleed,
                hasCrewHungerThirst: hasCrewHunger,
                hasSkillHungerThirst: hasSkillHunger,
                hasCrewInfectionTimer: hasCrewInfection,
                hasSkillInfectionTimer: hasSkillInfection,
                hasCrewHealAmount: hasCrewHeal,
                hasSkillHealAmount: hasSkillHeal,
                hasCrewHubTreatment: hasCrewTreatment,
                hasSkillHubTreatment: hasSkillTreatment,
                hasCrewTraderLoot: hasCrewLoot,
                hasSkillTraderLoot: hasSkillLoot,
                hasCrewBunkerCost: hasCrewBunker,
                hasSkillBunkerCost: hasSkillBunker,
                jumpStaminaCostMultiplier: 1.0f - jumpStaminaReduction);
        }

        public int ApplyHubTreatmentDiscount(int baseCostCredits)
        {
            if (baseCostCredits <= 0)
            {
                return 0;
            }

            return Math.Max(1, (int)Math.Round(baseCostCredits * HubTreatmentCostMultiplier, MidpointRounding.AwayFromZero));
        }

        public int ApplyTraderBuyDiscount(int basePriceCredits)
        {
            if (basePriceCredits <= 0)
            {
                return 0;
            }

            return Math.Max(1, (int)Math.Round(basePriceCredits * TraderBuyPriceMultiplier, MidpointRounding.AwayFromZero));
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

        public int ApplyExtractionCreditsBonus(int baseCredits)
        {
            if (baseCredits <= 0)
            {
                return 0;
            }

            return Math.Max(1, (int)Math.Round(baseCredits * ExtractionCreditsRewardMultiplier, MidpointRounding.AwayFromZero));
        }

        public List<ActiveBonusEntry> BuildActiveBonusEntriesDe()
        {
            var entries = new List<ActiveBonusEntry>(24);

            // Kampf (global)
            if (MeleeDamageMultiplier > 1.001f)
            {
                entries.Add(new ActiveBonusEntry("Kampf", FormatSource(_hasCrewMeleeDamage, _hasSkillMeleeDamage),
                    string.Format(CultureInfo.InvariantCulture, "Nahkampf-Schaden: +{0:0} %", (MeleeDamageMultiplier - 1f) * 100f)));
            }

            if (FirearmDamageMultiplier > 1.001f)
            {
                entries.Add(new ActiveBonusEntry("Kampf", FormatSource(_hasCrewFirearmDamage, _hasSkillFirearmDamage),
                    string.Format(CultureInfo.InvariantCulture, "Schusswaffen-Schaden: +{0:0} %", (FirearmDamageMultiplier - 1f) * 100f)));
            }

            if (ReloadDurationMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Kampf", FormatSource(_hasCrewReload, _hasSkillReload),
                    string.Format(CultureInfo.InvariantCulture, "Nachladezeit: -{0:0} %", (1f - ReloadDurationMultiplier) * 100f)));
            }

            if (FirearmRecoilMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Kampf", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Schusswaffen-Rückstoß: -{0:0} %", (1f - FirearmRecoilMultiplier) * 100f)));
            }

            if (FirearmSpreadAdsMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Kampf", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "ADS-Streuung: -{0:0} %", (1f - FirearmSpreadAdsMultiplier) * 100f)));
            }

            if (FirearmAdsSpeedMultiplier > 1.001f)
            {
                entries.Add(new ActiveBonusEntry("Kampf", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "ADS-Tempo: +{0:0} %", (FirearmAdsSpeedMultiplier - 1f) * 100f)));
            }

            if (CombatArmStaminaCostMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Kampf", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Arm-Stamina / Angriff: -{0:0} %", (1f - CombatArmStaminaCostMultiplier) * 100f)));
            }

            if (MeleeKillArmStaminaRefund > 0.1f)
            {
                entries.Add(new ActiveBonusEntry("Kampf", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Arm-Stamina / Nahkampf-Kill: +{0:0}", MeleeKillArmStaminaRefund)));
            }

            // Waffenklassen-Spezialisierungen
            for (int c = 1; c < WeaponClassArrayLength; c++)
            {
                if (!_hasClassSpecificSkill[c])
                {
                    continue;
                }

                WeaponClass wc = (WeaponClass)c;
                WeaponClassModifiers wm = _weaponModifiers[c];
                var parts = new List<string>(6);
                if (wm.DamageMul > 1.001f) parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0:0} % Schaden", (wm.DamageMul - 1f) * 100f));
                if (wm.ExtraPelletCount > 0) parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0} Pellet", wm.ExtraPelletCount));
                if (wm.CooldownMul < 0.999f) parts.Add(string.Format(CultureInfo.InvariantCulture, "-{0:0} % Intervall", (1f - wm.CooldownMul) * 100f));
                if (wm.ReloadDurationMul < 0.999f) parts.Add(string.Format(CultureInfo.InvariantCulture, "-{0:0} % Nachladezeit", (1f - wm.ReloadDurationMul) * 100f));
                if (wm.SpreadHipMul < 0.999f) parts.Add(string.Format(CultureInfo.InvariantCulture, "-{0:0} % Hüftstreuung", (1f - wm.SpreadHipMul) * 100f));
                if (wm.SpreadAdsMul < 0.999f) parts.Add(string.Format(CultureInfo.InvariantCulture, "-{0:0} % ADS-Streuung", (1f - wm.SpreadAdsMul) * 100f));
                if (wm.RecoilMul < 0.999f) parts.Add(string.Format(CultureInfo.InvariantCulture, "-{0:0} % Rückstoß", (1f - wm.RecoilMul) * 100f));
                if (wm.SustainedBloomMul < 0.999f) parts.Add(string.Format(CultureInfo.InvariantCulture, "-{0:0} % Bloom", (1f - wm.SustainedBloomMul) * 100f));
                if (wm.FullAutoSpreadMul < 0.999f) parts.Add(string.Format(CultureInfo.InvariantCulture, "-{0:0} % Dauerfeuer-Streuung", (1f - wm.FullAutoSpreadMul) * 100f));
                if (wm.CrouchSpreadRecoilBonusMul < 0.999f) parts.Add(string.Format(CultureInfo.InvariantCulture, "-{0:0} % Hocken-Streuung/Rückstoß", (1f - wm.CrouchSpreadRecoilBonusMul) * 100f));
                if (wm.AdsSpeedMul > 1.001f) parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0:0} % ADS-Tempo", (wm.AdsSpeedMul - 1f) * 100f));
                if (wm.RangeMul > 1.001f) parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0:0} % Reichweite", (wm.RangeMul - 1f) * 100f));
                if (wm.MuzzleVelocityMul > 1.001f) parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0:0} % Mündungsgeschw.", (wm.MuzzleVelocityMul - 1f) * 100f));
                if (wm.HeadshotBonusMul > 1.001f) parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0:0} % Kopfschuss", (wm.HeadshotBonusMul - 1f) * 100f));
                if (wm.ArmorPenetrationBonus > 0.001f) parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0:0} % Durchschlag", wm.ArmorPenetrationBonus * 100f));
                if (wm.MagazineCapacityBonusRatio > 0.001f || wm.MagazineMinFlatBonus > 0)
                {
                    parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0:0} % Magazin (min. +{1})", wm.MagazineCapacityBonusRatio * 100f, wm.MagazineMinFlatBonus));
                }

                if (wm.ArmStaminaCostMul < 0.999f) parts.Add(string.Format(CultureInfo.InvariantCulture, "-{0:0} % Arm-Stamina", (1f - wm.ArmStaminaCostMul) * 100f));
                if (wm.NoiseRadiusMul < 0.999f) parts.Add(string.Format(CultureInfo.InvariantCulture, "-{0:0} % Waffenlärm", (1f - wm.NoiseRadiusMul) * 100f));

                if (parts.Count > 0)
                {
                    entries.Add(new ActiveBonusEntry("Waffenklasse", "SKILL",
                        string.Format(CultureInfo.InvariantCulture, "{0}: {1}", WeaponDefinition.GetWeaponClassLabelDe(wc), string.Join(" · ", parts))));
                }
            }

            // Physis
            if (MaxHpBonus > 0)
            {
                entries.Add(new ActiveBonusEntry("Physis", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Max-HP: +{0}", MaxHpBonus)));
            }

            if (IncomingDamageMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Physis", FormatSource(_hasCrewIncomingDamage, _hasSkillIncomingDamage),
                    string.Format(CultureInfo.InvariantCulture, "Zombie-Schaden: -{0:0} %", (1f - IncomingDamageMultiplier) * 100f)));
            }

            if (ArmStaminaRegenMultiplier > 1.001f)
            {
                entries.Add(new ActiveBonusEntry("Physis", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Arm-Stamina-Regen: +{0:0} %", (ArmStaminaRegenMultiplier - 1f) * 100f)));
            }

            if (ArmStaminaRegenDelayMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Physis", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Arm-Regen-Verzögerung: -{0:0} %", (1f - ArmStaminaRegenDelayMultiplier) * 100f)));
            }

            if (MoveSlowResistanceRatio > 0.001f)
            {
                entries.Add(new ActiveBonusEntry("Physis", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Verlangsamungs-Resistenz: -{0:0} %", MoveSlowResistanceRatio * 100f)));
            }

            if (BruiserStaminaDrainMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Physis", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Bruiser-Stamina-Abzug: -{0:0} %", (1f - BruiserStaminaDrainMultiplier) * 100f)));
            }

            if (CarryWeightBonusKg > 0.05f)
            {
                entries.Add(new ActiveBonusEntry("Physis", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Traglast-Bonus: +{0:0.#} kg", CarryWeightBonusKg)));
            }

            // Schleichen
            if (MovementNoiseRadiusMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Schleichen", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Bewegungs-Lärmradius: -{0:0} %", (1f - MovementNoiseRadiusMultiplier) * 100f)));
            }

            if (CrouchSpeedMultiplier > 1.001f)
            {
                entries.Add(new ActiveBonusEntry("Schleichen", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Schleich-Tempo: +{0:0} %", (CrouchSpeedMultiplier - 1f) * 100f)));
            }

            if (CrouchNoiseRadiusMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Schleichen", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Schleich-Lärmradius: -{0:0} %", (1f - CrouchNoiseRadiusMultiplier) * 100f)));
            }

            if (SuppressorNoiseRadiusMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Schleichen", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Schalldämpfer-Lärm: -{0:0} %", (1f - SuppressorNoiseRadiusMultiplier) * 100f)));
            }

            if (NightEnemySightMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Schleichen", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Nacht-Sichtweite Gegner: -{0:0} %", (1f - NightEnemySightMultiplier) * 100f)));
            }

            // Überleben
            if (SprintStaminaDrainMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Überleben", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Sprint-/Überlast-Stamina: -{0:0} %", (1f - SprintStaminaDrainMultiplier) * 100f)));
            }

            if (JumpStaminaCostMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Überleben", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Sprung-Stamina: -{0:0} %", (1f - JumpStaminaCostMultiplier) * 100f)));
            }

            if (LegStaminaRegenMultiplier > 1.001f)
            {
                entries.Add(new ActiveBonusEntry("Überleben", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Ausdauer-Regen: +{0:0} %", (LegStaminaRegenMultiplier - 1f) * 100f)));
            }

            if (LegStaminaRegenDelayMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Überleben", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Ausdauer-Verzögerung: -{0:0} %", (1f - LegStaminaRegenDelayMultiplier) * 100f)));
            }

            if (InfectionTimerBonusSeconds > 0.1)
            {
                entries.Add(new ActiveBonusEntry("Überleben", FormatSource(_hasCrewInfectionTimer, _hasSkillInfectionTimer),
                    string.Format(CultureInfo.InvariantCulture, "Infektions-Timer: +{0:0} s", InfectionTimerBonusSeconds)));
            }

            if (BiteInfectionChanceReduction > 0.001f)
            {
                entries.Add(new ActiveBonusEntry("Überleben", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Biss-Infektions-Chance: -{0:0} %", BiteInfectionChanceReduction * 100f)));
            }

            if (BiteBleedChanceReduction > 0.001f)
            {
                entries.Add(new ActiveBonusEntry("Überleben", FormatSource(_hasCrewBleedChance, _hasSkillBleedChance),
                    string.Format(CultureInfo.InvariantCulture, "Blutungs-Chance: -{0:0} %", BiteBleedChanceReduction * 100f)));
            }

            if (BleedDpsMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Überleben", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Blutungs-Schaden: -{0:0} %", (1f - BleedDpsMultiplier) * 100f)));
            }

            if (SurvivalCapPenaltyMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Überleben", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Hunger-/Durst-Deckelung: -{0:0} %", (1f - SurvivalCapPenaltyMultiplier) * 100f)));
            }

            if (HungerThirstDrainMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Überleben", FormatSource(_hasCrewHungerThirst, _hasSkillHungerThirst),
                    string.Format(CultureInfo.InvariantCulture, "Hunger-/Durst-Abbau: -{0:0} %", (1f - HungerThirstDrainMultiplier) * 100f)));
            }

            if (FlashlightDrainMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Überleben", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Taschenlampen-Verbrauch: -{0:0} %", (1f - FlashlightDrainMultiplier) * 100f)));
            }

            if (FlashlightRangeMultiplier > 1.001f)
            {
                entries.Add(new ActiveBonusEntry("Überleben", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Taschenlampen-Reichweite: +{0:0} %", (FlashlightRangeMultiplier - 1f) * 100f)));
            }

            // Plündern & Handel / Medizin
            if (HealAmountMultiplier > 1.001f)
            {
                entries.Add(new ActiveBonusEntry("Plündern & Handel", FormatSource(_hasCrewHealAmount, _hasSkillHealAmount),
                    string.Format(CultureInfo.InvariantCulture, "Feld-Heilwirkung: +{0:0} %", (HealAmountMultiplier - 1f) * 100f)));
            }

            if (ConsumableRestoreMultiplier > 1.001f)
            {
                entries.Add(new ActiveBonusEntry("Plündern & Handel", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Nahrungs-/Wasser-Wirkung: +{0:0} %", (ConsumableRestoreMultiplier - 1f) * 100f)));
            }

            if (MedkitCuresBleeding)
            {
                entries.Add(new ActiveBonusEntry("Plündern & Handel", "SKILL", "Medkit stoppt Blutung"));
            }

            if (AntidoteHealHp > 0)
            {
                entries.Add(new ActiveBonusEntry("Plündern & Handel", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Gegenmittel-Heilung: +{0} HP", AntidoteHealHp)));
            }

            if (ItemUseDurationMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Plündern & Handel", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Item-Anwendungszeit: -{0:0} %", (1f - ItemUseDurationMultiplier) * 100f)));
            }

            if (RaidXpRewardMultiplier > 1.001f)
            {
                entries.Add(new ActiveBonusEntry("Plündern & Handel", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Raid-XP-Ertrag: +{0:0} %", (RaidXpRewardMultiplier - 1f) * 100f)));
            }

            if (HubTreatmentCostMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Plündern & Handel", FormatSource(_hasCrewHubTreatment, _hasSkillHubTreatment),
                    string.Format(CultureInfo.InvariantCulture, "Hub-Behandlung: -{0:0} %", (1f - HubTreatmentCostMultiplier) * 100f)));
            }

            if (TraderBuyPriceMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Plündern & Handel", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Händler-Kaufpreis: -{0:0} %", (1f - TraderBuyPriceMultiplier) * 100f)));
            }

            if (TraderSellPriceGeneralMultiplier > 1.001f || TraderSellPriceLootBonusRatio > 0.001f)
            {
                int generalPct = (int)Math.Round((TraderSellPriceGeneralMultiplier - 1f) * 100f);
                int lootPct = (int)Math.Round(((TraderSellPriceGeneralMultiplier + TraderSellPriceLootBonusRatio) - 1f) * 100f);
                bool hasSkillSell = generalPct > 0 || _hasSkillTraderLoot;
                string src = FormatSource(_hasCrewTraderLoot, hasSkillSell);
                if (TraderSellPriceLootBonusRatio > 0.001f && generalPct > 0)
                {
                    entries.Add(new ActiveBonusEntry("Plündern & Handel", src,
                        string.Format(CultureInfo.InvariantCulture, "Händler-Erlös: +{0} % (Technik/Loot +{1} %)", generalPct, lootPct)));
                }
                else if (TraderSellPriceLootBonusRatio > 0.001f)
                {
                    entries.Add(new ActiveBonusEntry("Plündern & Handel", src,
                        string.Format(CultureInfo.InvariantCulture, "Technik/Loot-Erlös: +{0} %", lootPct)));
                }
                else
                {
                    entries.Add(new ActiveBonusEntry("Plündern & Handel", "SKILL",
                        string.Format(CultureInfo.InvariantCulture, "Händler-Erlös: +{0} %", generalPct)));
                }
            }

            if (BunkerAndVehicleCreditCostMultiplier < 0.999f)
            {
                entries.Add(new ActiveBonusEntry("Plündern & Handel", FormatSource(_hasCrewBunkerCost, _hasSkillBunkerCost),
                    string.Format(CultureInfo.InvariantCulture, "Bunker-/KFZ-Kosten: -{0:0} %", (1f - BunkerAndVehicleCreditCostMultiplier) * 100f)));
            }

            if (ExtractionCreditsRewardMultiplier > 1.001f)
            {
                entries.Add(new ActiveBonusEntry("Plündern & Handel", "SKILL",
                    string.Format(CultureInfo.InvariantCulture, "Exfil-Credits-Bonus: +{0:0} %", (ExtractionCreditsRewardMultiplier - 1f) * 100f)));
            }

            return entries;
        }

        public List<string> BuildActiveBonusSummaryLinesDe()
        {
            List<ActiveBonusEntry> entries = BuildActiveBonusEntriesDe();
            var lines = new List<string>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                lines.Add(entries[i].TextDe);
            }

            return lines;
        }

        private static string FormatSource(bool hasCrew, bool hasSkill)
        {
            if (hasCrew && hasSkill) return "CREW+SKILL";
            if (hasCrew) return "CREW";
            return "SKILL";
        }
    }

    /// <summary>
    /// Pure deterministic Character Skilltree service (4 disciplines x Tier I-IV, 44 skills / 141 ranks,
    /// progressive XP-derived skill points with milestones, branch/prereq gating, atomic allocation, dynamic credit respec).
    /// </summary>
    public static class SkillTreeSystem
    {
        public const string FirearmsBasePathId = "base";

        public static bool IsFirearmsTrackScoped(SkillDefinition skill)
        {
            return skill != null &&
                   skill.Discipline == SkillDiscipline.Firearms &&
                   !string.IsNullOrWhiteSpace(skill.PathId) &&
                   !string.Equals(skill.PathId, FirearmsBasePathId, StringComparison.OrdinalIgnoreCase);
        }

        public static string GetDisciplineLabelDe(SkillDiscipline discipline)
        {
            return discipline switch
            {
                SkillDiscipline.Firearms => "Feuerwaffen",
                SkillDiscipline.MeleeAndStrength => "Nahkampf & Kraft",
                SkillDiscipline.StealthAndSurvival => "Schleichen & Überleben",
                SkillDiscipline.ScavengingAndLogistics => "Plündern & Logistik",
                _ => discipline.ToString()
            };
        }

        public static string FormatSkillTargetWeaponsDe(SkillDefinition skill, WeaponCatalogConfig weaponCatalog)
        {
            if (skill == null || skill.TargetWeaponClasses == null || skill.TargetWeaponClasses.Count == 0)
            {
                return string.Empty;
            }

            if (PlayerProgressionModifiers.TargetsAllMelee(skill) ||
                PlayerProgressionModifiers.TargetsAllFirearms(skill))
            {
                return string.Empty;
            }

            WeaponCatalogConfig effectiveCatalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            return effectiveCatalog.FormatWeaponNamesForClasses(skill.TargetWeaponClasses);
        }

        public static int GetSpentPointsInDiscipline(
            PlayerProfileState profile,
            SkillDiscipline discipline,
            CrewAndSkillsConfig config)
        {
            if (profile == null)
            {
                return 0;
            }

            CrewAndSkillsConfig cfg = config ?? CrewAndSkillsConfig.Default();
            int total = 0;
            for (int i = 0; i < cfg.Skills.Count; i++)
            {
                SkillDefinition def = cfg.Skills[i];
                if (def.Discipline == discipline)
                {
                    total += Math.Clamp(profile.GetSkillRank(def.SkillId), 0, def.MaxRank);
                }
            }

            return total;
        }

        /// <summary>
        /// Counts invested points eligible for a Firearms weapon specialization track:
        /// strictly shared Firearms base skills (Grundlagen, pathId "base" or empty)
        /// plus skills belonging to the exact same specialization track pathId.
        /// Points in other Firearms tracks never unlock this track's tiers.
        /// </summary>
        public static int GetSpentPointsInFirearmsTrack(
            PlayerProfileState profile,
            string trackPathId,
            CrewAndSkillsConfig config)
        {
            if (profile == null)
            {
                return 0;
            }

            string normalizedTrack = trackPathId != null ? trackPathId.Trim() : string.Empty;
            bool includeSpecialization = !string.IsNullOrEmpty(normalizedTrack) &&
                                         !string.Equals(normalizedTrack, FirearmsBasePathId, StringComparison.OrdinalIgnoreCase);

            CrewAndSkillsConfig cfg = config ?? CrewAndSkillsConfig.Default();
            int total = 0;
            for (int i = 0; i < cfg.Skills.Count; i++)
            {
                SkillDefinition def = cfg.Skills[i];
                if (def.Discipline != SkillDiscipline.Firearms)
                {
                    continue;
                }

                bool isBase = string.IsNullOrWhiteSpace(def.PathId) ||
                              string.Equals(def.PathId, FirearmsBasePathId, StringComparison.OrdinalIgnoreCase);
                bool isSameTrack = includeSpecialization &&
                                   string.Equals(def.PathId, normalizedTrack, StringComparison.OrdinalIgnoreCase);
                if (isBase || isSameTrack)
                {
                    total += Math.Clamp(profile.GetSkillRank(def.SkillId), 0, def.MaxRank);
                }
            }

            return total;
        }

        /// <summary>
        /// Single source of truth for the branch-point total that gates a skill's tier unlock:
        /// Firearms specialization skills count only Grundlagen + their own track;
        /// all other disciplines keep their discipline-wide total.
        /// </summary>
        public static int GetSpentPointsForSkillBranch(
            PlayerProfileState profile,
            SkillDefinition skill,
            CrewAndSkillsConfig config)
        {
            if (profile == null || skill == null)
            {
                return 0;
            }

            return IsFirearmsTrackScoped(skill)
                ? GetSpentPointsInFirearmsTrack(profile, skill.PathId, config)
                : GetSpentPointsInDiscipline(profile, skill.Discipline, config);
        }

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

            if (skill.RequiredBranchPoints > 0)
            {
                int spentInBranch = GetSpentPointsForSkillBranch(profile, skill, cfg);
                if (spentInBranch < skill.RequiredBranchPoints)
                {
                    reason = SkillActionFailureReason.InsufficientBranchPoints;
                    if (IsFirearmsTrackScoped(skill))
                    {
                        string trackLabel = !string.IsNullOrWhiteSpace(skill.PathLabelDe)
                            ? skill.PathLabelDe
                            : skill.PathId;
                        reasonDe = string.Format(
                            CultureInfo.InvariantCulture,
                            "Benötigt {0} Punkte in Grundlagen + {1} (aktuell {2}).",
                            skill.RequiredBranchPoints,
                            trackLabel,
                            spentInBranch);
                    }
                    else
                    {
                        reasonDe = string.Format(
                            CultureInfo.InvariantCulture,
                            "Benötigt {0} Punkte in {1} (aktuell {2}).",
                            skill.RequiredBranchPoints,
                            GetDisciplineLabelDe(skill.Discipline),
                            spentInBranch);
                    }
                    return false;
                }
            }

            if (!string.IsNullOrEmpty(skill.PrerequisiteSkillId) && skill.PrerequisiteMinRank > 0)
            {
                SkillDefinition prereq = cfg.FindSkillById(skill.PrerequisiteSkillId);
                int prereqRank = profile.GetSkillRank(skill.PrerequisiteSkillId);
                if (prereqRank < skill.PrerequisiteMinRank)
                {
                    string prereqName = prereq != null ? prereq.DisplayName : skill.PrerequisiteSkillId;
                    reason = SkillActionFailureReason.PrerequisiteNotMet;
                    reasonDe = string.Format(
                        CultureInfo.InvariantCulture,
                        "Benötigt {0} Rang {1} (aktuell {2}).",
                        prereqName,
                        skill.PrerequisiteMinRank,
                        prereqRank);
                    return false;
                }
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

            int respecCost = cfg.ComputeRespecCostCredits(spent);
            if (profile.Credits < respecCost)
            {
                reason = SkillActionFailureReason.InsufficientCredits;
                reasonDe = string.Format(
                    CultureInfo.InvariantCulture,
                    "Zurücksetzen kostet {0} CR ({1} CR vorhanden).",
                    respecCost,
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

            int respecCost = cfg.ComputeRespecCostCredits(before.SpentPoints);
            if (!profile.TrySpendCredits(respecCost))
            {
                return new SkillActionResult(false, SkillActionFailureReason.InsufficientCredits, string.Empty, 0, before.AvailablePoints, 0, "Nicht genug Credits.");
            }

            profile.ClearAllSkillRanks();
            SkillPointSummary after = ComputeSkillPoints(profile, cfg);

            string msg = string.Format(
                CultureInfo.InvariantCulture,
                "Skilltree zurückgesetzt (-{0} CR) · {1} Skillpunkte wieder frei verfügbar!",
                respecCost,
                after.AvailablePoints);

            return new SkillActionResult(true, SkillActionFailureReason.None, string.Empty, 0, after.AvailablePoints, -respecCost, msg);
        }

        public static PlayerProgressionModifiers ComputeModifiers(PlayerProfileState profile, CrewAndSkillsConfig config)
        {
            return PlayerProgressionModifiers.Compute(profile, config);
        }
    }
}
