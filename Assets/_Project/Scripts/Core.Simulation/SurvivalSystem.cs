using System;

namespace ZSE.Core.Simulation
{
    public enum SurvivalNeedLevel
    {
        Normal = 0,
        Warning = 1,
        Critical = 2
    }

    public enum EncumbranceLevel
    {
        Light = 0,
        Heavy = 1,
        Overweight = 2
    }

    public readonly struct ItemUseResult
    {
        public bool Succeeded { get; }
        public bool StartedTimedUse { get; }
        public string ItemId { get; }
        public string FeedbackDe { get; }

        public ItemUseResult(bool succeeded, bool startedTimedUse, string itemId, string feedbackDe)
        {
            Succeeded = succeeded;
            StartedTimedUse = startedTimedUse;
            ItemId = itemId ?? string.Empty;
            FeedbackDe = feedbackDe ?? string.Empty;
        }
    }

    public readonly struct SurvivalTickResult
    {
        public int BleedDamageApplied { get; }
        public int EffectiveMaxHp { get; }
        public float EffectiveMaxMoveStamina { get; }
        public float EffectiveMaxCombatStamina { get; }
        public float SprintStaminaMultiplier { get; }
        public float MoveSpeedMultiplier { get; }
        public bool CompletedItemUse { get; }
        public string CompletedItemId { get; }
        public string CompletedFeedbackDe { get; }

        public SurvivalTickResult(
            int bleedDamageApplied,
            int effectiveMaxHp,
            float effectiveMaxMoveStamina,
            float effectiveMaxCombatStamina,
            float sprintStaminaMultiplier,
            float moveSpeedMultiplier,
            bool completedItemUse,
            string completedItemId,
            string completedFeedbackDe)
        {
            BleedDamageApplied = bleedDamageApplied;
            EffectiveMaxHp = effectiveMaxHp;
            EffectiveMaxMoveStamina = effectiveMaxMoveStamina;
            EffectiveMaxCombatStamina = effectiveMaxCombatStamina;
            SprintStaminaMultiplier = sprintStaminaMultiplier;
            MoveSpeedMultiplier = moveSpeedMultiplier;
            CompletedItemUse = completedItemUse;
            CompletedItemId = completedItemId ?? string.Empty;
            CompletedFeedbackDe = completedFeedbackDe ?? string.Empty;
        }
    }

    [Serializable]
    public sealed class SurvivalConfigData
    {
        public float maxHunger = 100.0f;
        public float hungerDrainPerSecond = 0.055f;
        public float hungerDebuffStartThreshold = 60.0f;
        public float hungerWarningThreshold = 45.0f;
        public float hungerCriticalThreshold = 20.0f;
        public int maxHungerHpCapPenalty = 35;

        public float maxThirst = 100.0f;
        public float thirstDrainPerSecond = 0.075f;
        public float sprintThirstDrainMultiplier = 1.45f;
        public float thirstDebuffStartThreshold = 60.0f;
        public float thirstWarningThreshold = 45.0f;
        public float thirstCriticalThreshold = 20.0f;
        public float maxThirstStaminaCapPenalty = 40.0f;

        public int infectionWarningHpCapPenalty = 15;
        public int infectionCriticalHpCapPenalty = 30;
        public float infectionWarningStaminaCapPenalty = 15.0f;
        public float infectionCriticalStaminaCapPenalty = 30.0f;

        public int minEffectiveMaxHp = 25;
        public float minEffectiveMaxStamina = 25.0f;

        public float defaultBiteBleedChance = 0.45f;
        public float bleedDamagePerSecond = 1.6f;
        public int maxBleedStacks = 2;
        public float heavyBleedMultiplier = 1.6f;

        public float comfortableWeightKg = 10.0f;
        public float heavyWeightKg = 18.0f;
        public float overweightMaxKg = 28.0f;
        public float maxWeightSprintStaminaMultiplier = 1.85f;
        public float maxWeightMoveSpeedPenalty = 0.22f;

        public int deterministicSeed = 20261233;
    }

    public sealed class SurvivalConfig
    {
        public float MaxHunger { get; }
        public float HungerDrainPerSecond { get; }
        public float HungerDebuffStartThreshold { get; }
        public float HungerWarningThreshold { get; }
        public float HungerCriticalThreshold { get; }
        public int MaxHungerHpCapPenalty { get; }

        public float MaxThirst { get; }
        public float ThirstDrainPerSecond { get; }
        public float SprintThirstDrainMultiplier { get; }
        public float ThirstDebuffStartThreshold { get; }
        public float ThirstWarningThreshold { get; }
        public float ThirstCriticalThreshold { get; }
        public float MaxThirstStaminaCapPenalty { get; }

        public int InfectionWarningHpCapPenalty { get; }
        public int InfectionCriticalHpCapPenalty { get; }
        public float InfectionWarningStaminaCapPenalty { get; }
        public float InfectionCriticalStaminaCapPenalty { get; }

        public int MinEffectiveMaxHp { get; }
        public float MinEffectiveMaxStamina { get; }

        public float DefaultBiteBleedChance { get; }
        public float BleedDamagePerSecond { get; }
        public int MaxBleedStacks { get; }
        public float HeavyBleedMultiplier { get; }

        public float ComfortableWeightKg { get; }
        public float HeavyWeightKg { get; }
        public float OverweightMaxKg { get; }
        public float MaxWeightSprintStaminaMultiplier { get; }
        public float MaxWeightMoveSpeedPenalty { get; }
        public int DeterministicSeed { get; }

        private SurvivalConfig(SurvivalConfigData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.maxHunger <= 0f) throw new ArgumentOutOfRangeException(nameof(data.maxHunger));
            if (data.maxThirst <= 0f) throw new ArgumentOutOfRangeException(nameof(data.maxThirst));
            if (data.overweightMaxKg <= data.comfortableWeightKg)
            {
                throw new ArgumentOutOfRangeException(nameof(data.overweightMaxKg), "overweightMaxKg must be > comfortableWeightKg.");
            }

            MaxHunger = data.maxHunger;
            HungerDrainPerSecond = Math.Max(0f, data.hungerDrainPerSecond);
            HungerDebuffStartThreshold = Math.Clamp(data.hungerDebuffStartThreshold, 1f, MaxHunger);
            HungerWarningThreshold = Math.Clamp(data.hungerWarningThreshold, 0f, MaxHunger);
            HungerCriticalThreshold = Math.Clamp(data.hungerCriticalThreshold, 0f, HungerWarningThreshold);
            MaxHungerHpCapPenalty = Math.Max(0, data.maxHungerHpCapPenalty);

            MaxThirst = data.maxThirst;
            ThirstDrainPerSecond = Math.Max(0f, data.thirstDrainPerSecond);
            SprintThirstDrainMultiplier = Math.Max(1f, data.sprintThirstDrainMultiplier);
            ThirstDebuffStartThreshold = Math.Clamp(data.thirstDebuffStartThreshold, 1f, MaxThirst);
            ThirstWarningThreshold = Math.Clamp(data.thirstWarningThreshold, 0f, MaxThirst);
            ThirstCriticalThreshold = Math.Clamp(data.thirstCriticalThreshold, 0f, ThirstWarningThreshold);
            MaxThirstStaminaCapPenalty = Math.Max(0f, data.maxThirstStaminaCapPenalty);

            InfectionWarningHpCapPenalty = Math.Max(0, data.infectionWarningHpCapPenalty);
            InfectionCriticalHpCapPenalty = Math.Max(InfectionWarningHpCapPenalty, data.infectionCriticalHpCapPenalty);
            InfectionWarningStaminaCapPenalty = Math.Max(0f, data.infectionWarningStaminaCapPenalty);
            InfectionCriticalStaminaCapPenalty = Math.Max(InfectionWarningStaminaCapPenalty, data.infectionCriticalStaminaCapPenalty);

            MinEffectiveMaxHp = Math.Max(1, data.minEffectiveMaxHp);
            MinEffectiveMaxStamina = Math.Max(1f, data.minEffectiveMaxStamina);

            DefaultBiteBleedChance = Math.Clamp(data.defaultBiteBleedChance, 0f, 1f);
            BleedDamagePerSecond = Math.Max(0f, data.bleedDamagePerSecond);
            MaxBleedStacks = Math.Max(1, data.maxBleedStacks);
            HeavyBleedMultiplier = Math.Max(1f, data.heavyBleedMultiplier);

            ComfortableWeightKg = Math.Max(0f, data.comfortableWeightKg);
            HeavyWeightKg = Math.Max(ComfortableWeightKg + 0.1f, data.heavyWeightKg);
            OverweightMaxKg = Math.Max(HeavyWeightKg + 0.1f, data.overweightMaxKg);
            MaxWeightSprintStaminaMultiplier = Math.Max(1f, data.maxWeightSprintStaminaMultiplier);
            MaxWeightMoveSpeedPenalty = Math.Clamp(data.maxWeightMoveSpeedPenalty, 0f, 0.65f);
            DeterministicSeed = data.deterministicSeed == 0 ? 1 : data.deterministicSeed;
        }

        public static SurvivalConfig FromData(SurvivalConfigData data) => new SurvivalConfig(data);
        public static SurvivalConfig Default() => new SurvivalConfig(new SurvivalConfigData());
    }

    /// <summary>
    /// Deterministic raid survival state machine:
    /// - Hunger (progressively caps Max-HP) & Thirst (progressively caps Max-Stamina)
    /// - Infection Max-HP & Max-Stamina debuffs
    /// - Bleeding stacks with continuous damage-over-time
    /// - Carry-weight coupling on Leg/Move stamina & slight overweight slowdown (Arm/Combat stamina stays untouched)
    /// - Timed in-raid consumption of bandages, medkits, food, water, and antidote.
    /// </summary>
    public sealed class PlayerSurvivalState
    {
        private uint _rngState;
        private float _bleedDamageAccumulator;

        public SurvivalConfig Config { get; }
        public float Hunger { get; private set; }
        public float Thirst { get; private set; }
        public int BleedStacks { get; private set; }
        public bool IsBleeding => BleedStacks > 0;
        public float CurrentCarryWeightKg { get; private set; }
        public float CurrentSprintStaminaMultiplier { get; private set; } = 1.0f;
        public float CurrentMoveSpeedMultiplier { get; private set; } = 1.0f;
        public PlayerProgressionModifiers ProgressionModifiers { get; private set; } = PlayerProgressionModifiers.Identity;

        public int EffectiveMaxHp { get; private set; } = 100;
        public float EffectiveMaxMoveStamina { get; private set; } = 100f;
        public float EffectiveMaxCombatStamina { get; private set; } = 100f;

        // Active timed item use state
        public bool IsUsingItem { get; private set; }
        public string UsingItemId { get; private set; } = string.Empty;
        public string UsingInstanceId { get; private set; } = string.Empty;
        public bool UsingFromSecureContainer { get; private set; }
        public float UseDurationSeconds { get; private set; }
        public float UseRemainingSeconds { get; private set; }

        public float UseProgress01 => IsUsingItem && UseDurationSeconds > 0.001f
            ? Math.Clamp(1f - (UseRemainingSeconds / UseDurationSeconds), 0f, 1f)
            : 0f;

        public float HungerPercent => Config.MaxHunger > 0f ? Math.Clamp((Hunger / Config.MaxHunger) * 100f, 0f, 100f) : 0f;
        public float ThirstPercent => Config.MaxThirst > 0f ? Math.Clamp((Thirst / Config.MaxThirst) * 100f, 0f, 100f) : 0f;

        public SurvivalNeedLevel HungerLevel
        {
            get
            {
                if (Hunger <= Config.HungerCriticalThreshold) return SurvivalNeedLevel.Critical;
                if (Hunger <= Config.HungerWarningThreshold) return SurvivalNeedLevel.Warning;
                return SurvivalNeedLevel.Normal;
            }
        }

        public SurvivalNeedLevel ThirstLevel
        {
            get
            {
                if (Thirst <= Config.ThirstCriticalThreshold) return SurvivalNeedLevel.Critical;
                if (Thirst <= Config.ThirstWarningThreshold) return SurvivalNeedLevel.Warning;
                return SurvivalNeedLevel.Normal;
            }
        }

        public float EffectiveComfortableWeightKg => Config.ComfortableWeightKg + ProgressionModifiers.CarryWeightBonusKg;
        public float EffectiveHeavyWeightKg => Config.HeavyWeightKg + ProgressionModifiers.CarryWeightBonusKg;
        public float EffectiveOverweightMaxKg => Config.OverweightMaxKg + ProgressionModifiers.CarryWeightBonusKg;

        public EncumbranceLevel WeightLevel
        {
            get
            {
                if (CurrentCarryWeightKg >= EffectiveOverweightMaxKg) return EncumbranceLevel.Overweight;
                if (CurrentCarryWeightKg >= EffectiveHeavyWeightKg) return EncumbranceLevel.Heavy;
                return EncumbranceLevel.Light;
            }
        }

        public PlayerSurvivalState(SurvivalConfig config, int? seedOverride = null)
        {
            Config = config ?? throw new ArgumentNullException(nameof(config));
            int seed = seedOverride ?? Config.DeterministicSeed;
            _rngState = unchecked((uint)(seed == 0 ? 0x53555256 : seed));
            ResetForRaid();
        }

        public void ResetForRaid(int? seedOverride = null)
        {
            if (seedOverride.HasValue)
            {
                int s = seedOverride.Value;
                _rngState = unchecked((uint)(s == 0 ? 0x53555256 : s));
            }

            Hunger = Config.MaxHunger;
            Thirst = Config.MaxThirst;
            BleedStacks = 0;
            _bleedDamageAccumulator = 0f;
            CurrentCarryWeightKg = 0f;
            CurrentSprintStaminaMultiplier = 1.0f;
            CurrentMoveSpeedMultiplier = 1.0f;
            ProgressionModifiers = PlayerProgressionModifiers.Identity;
            EffectiveMaxHp = 100;
            EffectiveMaxMoveStamina = 100f;
            EffectiveMaxCombatStamina = 100f;
            CancelActiveItemUse();
        }

        /// <summary>
        /// Directly sets Hunger/Thirst for deterministic unit/UI tests.
        /// </summary>
        public void SetVitalsForTesting(float hunger, float thirst, int bleedStacks = 0)
        {
            Hunger = SimMath.ClampFinite(hunger, 0f, Config.MaxHunger, Config.MaxHunger);
            Thirst = SimMath.ClampFinite(thirst, 0f, Config.MaxThirst, Config.MaxThirst);
            BleedStacks = Math.Clamp(bleedStacks, 0, Config.MaxBleedStacks);
            if (BleedStacks == 0)
            {
                _bleedDamageAccumulator = 0f;
            }
        }

        public void ApplyProgressionModifiers(PlayerProgressionModifiers modifiers)
        {
            ProgressionModifiers = modifiers ?? PlayerProgressionModifiers.Identity;
        }

        public void UpdateCarryWeight(float totalWeightKg)
        {
            CurrentCarryWeightKg = Math.Max(0f, SimMath.SanitizeFinite(totalWeightKg, 0f));
            ComputeWeightModifiers(CurrentCarryWeightKg, out float sprintMul, out float speedMul);
            CurrentSprintStaminaMultiplier = sprintMul;
            CurrentMoveSpeedMultiplier = speedMul;
        }

        public bool ApplyBiteBleedDeterministic(float? bleedChanceOverride = null)
        {
            float baseChance = bleedChanceOverride.HasValue
                ? Math.Clamp(bleedChanceOverride.Value, 0f, 1f)
                : Config.DefaultBiteBleedChance;
            float chance = Math.Clamp(baseChance - ProgressionModifiers.BiteBleedChanceReduction, 0f, 1f);
            double roll = NextUnitDouble();
            return ApplyBiteBleedWithRoll(chance, roll);
        }

        /// <summary>
        /// Deterministic bleeding roll from human Raider weapon hits (mitigated by Armor Specialist / Field Repair;
        /// never causes zombie infection).
        /// </summary>
        public bool ApplyRaiderHitBleedDeterministic(float bleedChance)
        {
            return ApplyBiteBleedDeterministic(bleedChance);
        }

        public bool ApplyBiteBleedWithRoll(float bleedChance, double roll01)
        {
            if (!SimMath.IsFinite(bleedChance) || !SimMath.IsFinite(roll01))
            {
                return false;
            }

            float clamped = Math.Clamp(bleedChance, 0f, 1f);
            if (clamped <= 0f || roll01 >= clamped)
            {
                return false;
            }

            return InflictBleeding(1);
        }

        public bool InflictBleeding(int stacks = 1)
        {
            if (stacks <= 0)
            {
                return false;
            }

            int before = BleedStacks;
            BleedStacks = Math.Clamp(BleedStacks + stacks, 0, Config.MaxBleedStacks);
            return BleedStacks > before || before > 0;
        }

        public bool StopBleeding()
        {
            if (BleedStacks <= 0)
            {
                return false;
            }

            BleedStacks = 0;
            _bleedDamageAccumulator = 0f;
            return true;
        }

        public void RestoreHunger(float amount)
        {
            if (amount > 0f)
            {
                Hunger = Math.Clamp(Hunger + amount, 0f, Config.MaxHunger);
            }
        }

        public void RestoreThirst(float amount)
        {
            if (amount > 0f)
            {
                Thirst = Math.Clamp(Thirst + amount, 0f, Config.MaxThirst);
            }
        }

        public void CancelActiveItemUse()
        {
            IsUsingItem = false;
            UsingItemId = string.Empty;
            UsingInstanceId = string.Empty;
            UsingFromSecureContainer = false;
            UseDurationSeconds = 0f;
            UseRemainingSeconds = 0f;
        }

        public int ComputeHungerHpCapPenalty()
        {
            if (Hunger >= Config.HungerDebuffStartThreshold || Config.MaxHungerHpCapPenalty <= 0)
            {
                return 0;
            }

            float ratio = Math.Clamp((Config.HungerDebuffStartThreshold - Hunger) / Config.HungerDebuffStartThreshold, 0f, 1f);
            return (int)Math.Round(ratio * Config.MaxHungerHpCapPenalty);
        }

        public float ComputeThirstStaminaCapPenalty()
        {
            if (Thirst >= Config.ThirstDebuffStartThreshold || Config.MaxThirstStaminaCapPenalty <= 0f)
            {
                return 0f;
            }

            float ratio = Math.Clamp((Config.ThirstDebuffStartThreshold - Thirst) / Config.ThirstDebuffStartThreshold, 0f, 1f);
            return ratio * Config.MaxThirstStaminaCapPenalty;
        }

        public int ComputeInfectionHpCapPenalty(InfectionStage stage)
        {
            return stage switch
            {
                InfectionStage.InfectedWarning => Config.InfectionWarningHpCapPenalty,
                InfectionStage.InfectedCritical => Config.InfectionCriticalHpCapPenalty,
                _ => 0
            };
        }

        public float ComputeInfectionStaminaCapPenalty(InfectionStage stage)
        {
            return stage switch
            {
                InfectionStage.InfectedWarning => Config.InfectionWarningStaminaCapPenalty,
                InfectionStage.InfectedCritical => Config.InfectionCriticalStaminaCapPenalty,
                _ => 0f
            };
        }

        public void ComputeWeightModifiers(float totalWeightKg, out float sprintStaminaMultiplier, out float moveSpeedMultiplier)
        {
            float w = Math.Max(0f, SimMath.SanitizeFinite(totalWeightKg, 0f));
            float comfortableKg = EffectiveComfortableWeightKg;
            float heavyKg = EffectiveHeavyWeightKg;
            float overweightKg = EffectiveOverweightMaxKg;
            if (w <= comfortableKg)
            {
                sprintStaminaMultiplier = 1.0f;
                moveSpeedMultiplier = 1.0f;
                return;
            }

            float staminaRatio = Math.Clamp(
                (w - comfortableKg) / Math.Max(0.1f, overweightKg - comfortableKg),
                0f,
                1f);
            sprintStaminaMultiplier = 1.0f + (staminaRatio * (Config.MaxWeightSprintStaminaMultiplier - 1.0f));

            if (w <= heavyKg)
            {
                moveSpeedMultiplier = 1.0f;
                return;
            }

            float speedRatio = Math.Clamp(
                (w - heavyKg) / Math.Max(0.1f, overweightKg - heavyKg),
                0f,
                1f);
            moveSpeedMultiplier = 1.0f - (speedRatio * Config.MaxWeightMoveSpeedPenalty);
        }

        public void RecalculateDerivedStats(
            CombatAndNoiseConfig combatConfig,
            InfectionStage infectionStage,
            float totalCarryWeightKg)
        {
            int baseMaxHp = (combatConfig != null ? combatConfig.PlayerMaxHp : 100) + ProgressionModifiers.MaxHpBonus;
            float baseMaxMove = combatConfig != null ? combatConfig.PlayerMaxMoveStamina : 100f;
            float baseMaxCombat = combatConfig != null ? combatConfig.PlayerMaxCombatStamina : 100f;

            CurrentCarryWeightKg = Math.Max(0f, totalCarryWeightKg);
            ComputeWeightModifiers(CurrentCarryWeightKg, out float sprintMul, out float speedMul);
            CurrentSprintStaminaMultiplier = sprintMul;
            CurrentMoveSpeedMultiplier = speedMul;

            float capPenaltyMul = ProgressionModifiers.SurvivalCapPenaltyMultiplier;
            int rawHpPenalty = ComputeHungerHpCapPenalty() + ComputeInfectionHpCapPenalty(infectionStage);
            float rawStamPenalty = ComputeThirstStaminaCapPenalty() + ComputeInfectionStaminaCapPenalty(infectionStage);
            int hpPenalty = (int)Math.Round(rawHpPenalty * capPenaltyMul, MidpointRounding.AwayFromZero);
            float stamPenalty = rawStamPenalty * capPenaltyMul;

            EffectiveMaxHp = Math.Clamp(baseMaxHp - hpPenalty, Math.Min(Config.MinEffectiveMaxHp, baseMaxHp), baseMaxHp);
            EffectiveMaxMoveStamina = Math.Clamp(baseMaxMove - stamPenalty, Math.Min(Config.MinEffectiveMaxStamina, baseMaxMove), baseMaxMove);
            EffectiveMaxCombatStamina = Math.Clamp(baseMaxCombat - stamPenalty, Math.Min(Config.MinEffectiveMaxStamina, baseMaxCombat), baseMaxCombat);
        }

        /// <summary>
        /// Validates and starts using a raid item (either timed or immediate if duration == 0 or immediate == true).
        /// </summary>
        public ItemUseResult TryUseItem(
            HubRaidSession session,
            PlayerCombatState combat,
            InfectionState infection,
            string itemId,
            string instanceId = null,
            bool fromSecureContainer = false,
            bool completeImmediately = false)
        {
            if (session == null || session.Phase != GameLoopPhase.InRaid || session.CurrentRaid == null)
            {
                return new ItemUseResult(false, false, itemId, "Nur im laufenden Raid nutzbar.");
            }

            if (combat != null && combat.IsDead)
            {
                return new ItemUseResult(false, false, itemId, "Aktion nicht möglich.");
            }

            if (IsUsingItem)
            {
                return new ItemUseResult(false, false, itemId, "Anwendung läuft bereits...");
            }

            if (!session.Config.TryGetItem(itemId, out ItemDefinition def) || !def.IsUsableInRaid)
            {
                return new ItemUseResult(false, false, itemId, "Gegenstand ist im Raid nicht direkt benutzbar.");
            }

            // Confirm the item actually exists in the requested container (or any container if instanceId is null)
            if (!string.IsNullOrWhiteSpace(instanceId))
            {
                InventoryGrid grid = fromSecureContainer ? session.CurrentRaid.SecureGrid : session.CurrentRaid.BackpackGrid;
                GridItemPlacement placed = grid.FindByInstanceId(instanceId);
                if (placed == null || !string.Equals(placed.ItemId, def.Id, StringComparison.Ordinal))
                {
                    return new ItemUseResult(false, false, def.Id, "Gegenstand nicht mehr im Slot.");
                }
            }
            else if (session.CurrentRaid.GetTotalCount(def.Id) <= 0)
            {
                return new ItemUseResult(false, false, def.Id, $"Kein {def.DisplayName} im Inventar.");
            }

            if (!CanItemHaveEffect(def, combat, infection, out string rejectReason))
            {
                return new ItemUseResult(false, false, def.Id, rejectReason);
            }

            if (completeImmediately || def.UseDurationSeconds <= 0.001f)
            {
                return ApplyItemEffectAndConsume(session, combat, infection, def, instanceId, fromSecureContainer);
            }

            float effectiveDuration = def.UseDurationSeconds * ProgressionModifiers.ItemUseDurationMultiplier;
            IsUsingItem = true;
            UsingItemId = def.Id;
            UsingInstanceId = instanceId ?? string.Empty;
            UsingFromSecureContainer = fromSecureContainer;
            UseDurationSeconds = effectiveDuration;
            UseRemainingSeconds = effectiveDuration;
            return new ItemUseResult(true, startedTimedUse: true, def.Id, $"{def.DisplayName} wird angewendet...");
        }

        /// <summary>
        /// Issue #27: Advances Hunger, Thirst, Bleeding DoT, and effective Max-HP/Max-Stamina caps
        /// for a remote Host-authoritative Co-op participant (who has no local PlayerCombatState on the Host).
        /// </summary>
        public SurvivalTickResult TickRemoteParticipant(
            double deltaSeconds,
            ActiveRaidLoadout loadout,
            InfectionState infection,
            ItemsAndLoadoutsConfig itemsConfig = null,
            WeaponCatalogConfig weaponCatalog = null,
            bool isSprinting = false)
        {
            InfectionStage stage = infection != null ? infection.Stage : InfectionStage.Clean;
            float weightKg = loadout != null
                ? loadout.ComputeTotalCarriedWeightKg(itemsConfig, weaponCatalog)
                : CurrentCarryWeightKg;

            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds <= 0.0)
            {
                RecalculateDerivedStats(null, stage, weightKg);
                return new SurvivalTickResult(
                    0,
                    EffectiveMaxHp,
                    EffectiveMaxMoveStamina,
                    EffectiveMaxCombatStamina,
                    CurrentSprintStaminaMultiplier,
                    CurrentMoveSpeedMultiplier,
                    completedItemUse: false,
                    completedItemId: string.Empty,
                    completedFeedbackDe: string.Empty);
            }

            float dt = (float)deltaSeconds;
            float drainMul = ProgressionModifiers.HungerThirstDrainMultiplier;
            float thirstMul = isSprinting ? Config.SprintThirstDrainMultiplier : 1.0f;
            Hunger = Math.Max(0f, Hunger - (Config.HungerDrainPerSecond * drainMul * dt));
            Thirst = Math.Max(0f, Thirst - (Config.ThirstDrainPerSecond * thirstMul * drainMul * dt));

            RecalculateDerivedStats(null, stage, weightKg);

            int bleedApplied = 0;
            if (BleedStacks > 0 && Config.BleedDamagePerSecond > 0f)
            {
                float rate = Config.BleedDamagePerSecond * (BleedStacks > 1 ? Config.HeavyBleedMultiplier : 1.0f) * ProgressionModifiers.BleedDpsMultiplier;
                _bleedDamageAccumulator += rate * dt;
                int wholeDmg = (int)Math.Floor(_bleedDamageAccumulator);
                if (wholeDmg > 0)
                {
                    _bleedDamageAccumulator -= wholeDmg;
                    bleedApplied = wholeDmg;
                }
            }

            return new SurvivalTickResult(
                bleedApplied,
                EffectiveMaxHp,
                EffectiveMaxMoveStamina,
                EffectiveMaxCombatStamina,
                CurrentSprintStaminaMultiplier,
                CurrentMoveSpeedMultiplier,
                completedItemUse: false,
                completedItemId: string.Empty,
                completedFeedbackDe: string.Empty);
        }

        /// <summary>
        /// Advances Hunger, Thirst, Bleeding DoT, effective Max-HP/Max-Stamina caps, carry-weight modifiers,
        /// and any active timed item consumption, and pushes caps/multipliers into PlayerCombatState.
        /// </summary>
        public SurvivalTickResult Tick(
            double deltaSeconds,
            HubRaidSession session,
            PlayerCombatState combat,
            InfectionState infection)
        {
            InfectionStage stage = infection != null ? infection.Stage : InfectionStage.Clean;
            float weightKg = session != null && session.CurrentRaid != null
                ? session.CurrentRaid.ComputeTotalCarriedWeightKg(session.Config, session.WeaponCatalog)
                : CurrentCarryWeightKg;

            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds <= 0.0)
            {
                RecalculateDerivedStats(combat != null ? combat.Config : null, stage, weightKg);
                PushModifiersToCombat(combat);
                return new SurvivalTickResult(
                    0,
                    EffectiveMaxHp,
                    EffectiveMaxMoveStamina,
                    EffectiveMaxCombatStamina,
                    CurrentSprintStaminaMultiplier,
                    CurrentMoveSpeedMultiplier,
                    completedItemUse: false,
                    completedItemId: string.Empty,
                    completedFeedbackDe: string.Empty);
            }

            float dt = (float)deltaSeconds;
            bool isDead = combat != null && combat.IsDead;

            int bleedApplied = 0;
            bool completedUse = false;
            string completedItemId = string.Empty;
            string completedFeedback = string.Empty;

            if (!isDead)
            {
                // 1) Hunger & Thirst deterministic decay (scaled by Cook crew bonus when supplied)
                float drainMul = ProgressionModifiers.HungerThirstDrainMultiplier;
                Hunger = Math.Max(0f, Hunger - (Config.HungerDrainPerSecond * drainMul * dt));
                float thirstMul = (combat != null && combat.IsSprinting) ? Config.SprintThirstDrainMultiplier : 1.0f;
                Thirst = Math.Max(0f, Thirst - (Config.ThirstDrainPerSecond * thirstMul * drainMul * dt));

                // 2) Active timed item application
                if (IsUsingItem)
                {
                    UseRemainingSeconds = Math.Max(0f, UseRemainingSeconds - dt);
                    if (UseRemainingSeconds <= 0f)
                    {
                        string itemId = UsingItemId;
                        string instId = UsingInstanceId;
                        bool fromSecure = UsingFromSecureContainer;
                        CancelActiveItemUse();

                        if (session != null && session.Config.TryGetItem(itemId, out ItemDefinition def))
                        {
                            ItemUseResult useRes = ApplyItemEffectAndConsume(session, combat, infection, def, instId, fromSecure);
                            if (useRes.Succeeded)
                            {
                                completedUse = true;
                                completedItemId = def.Id;
                                completedFeedback = useRes.FeedbackDe;
                                stage = infection != null ? infection.Stage : InfectionStage.Clean;
                                weightKg = session.CurrentRaid != null
                                    ? session.CurrentRaid.ComputeTotalCarriedWeightKg(session.Config, session.WeaponCatalog)
                                    : weightKg;
                            }
                        }
                    }
                }

                // 3) Recompute caps & carry weight modifiers before bleeding damage
                RecalculateDerivedStats(combat != null ? combat.Config : null, stage, weightKg);
                PushModifiersToCombat(combat);

                // 4) Bleeding DoT
                if (BleedStacks > 0 && Config.BleedDamagePerSecond > 0f && combat != null && !combat.IsDead)
                {
                    float rate = Config.BleedDamagePerSecond * (BleedStacks > 1 ? Config.HeavyBleedMultiplier : 1.0f) * ProgressionModifiers.BleedDpsMultiplier;
                    _bleedDamageAccumulator += rate * dt;
                    int wholeDmg = (int)Math.Floor(_bleedDamageAccumulator);
                    if (wholeDmg > 0)
                    {
                        _bleedDamageAccumulator -= wholeDmg;
                        bleedApplied = combat.ApplyDamage(wholeDmg);
                        if (combat.IsDead)
                        {
                            CancelActiveItemUse();
                        }
                    }
                }
            }
            else
            {
                CancelActiveItemUse();
                RecalculateDerivedStats(combat != null ? combat.Config : null, stage, weightKg);
                PushModifiersToCombat(combat);
            }

            return new SurvivalTickResult(
                bleedApplied,
                EffectiveMaxHp,
                EffectiveMaxMoveStamina,
                EffectiveMaxCombatStamina,
                CurrentSprintStaminaMultiplier,
                CurrentMoveSpeedMultiplier,
                completedUse,
                completedItemId,
                completedFeedback);
        }

        private bool CanItemHaveEffect(
            ItemDefinition def,
            PlayerCombatState combat,
            InfectionState infection,
            out string rejectReason)
        {
            rejectReason = string.Empty;

            if (def.CuresInfection)
            {
                if (infection != null && infection.IsInfected)
                {
                    return true;
                }

                rejectReason = "Keine aktive Infektion vorhanden.";
                return false;
            }

            bool stopsBleed = DoesItemStopBleeding(def);
            bool useful = false;
            if (stopsBleed && IsBleeding)
            {
                useful = true;
            }

            if (def.HealHp > 0 && combat != null && combat.CurrentHp < combat.EffectiveMaxHp)
            {
                useful = true;
            }

            if (def.RestoreHunger > 0f && Hunger < Config.MaxHunger - 0.5f)
            {
                useful = true;
            }

            if (def.RestoreThirst > 0f && Thirst < Config.MaxThirst - 0.5f)
            {
                useful = true;
            }

            if (useful)
            {
                return true;
            }

            if (stopsBleed && !IsBleeding && def.HealHp <= 0)
            {
                rejectReason = "Keine aktive Blutung.";
            }
            else if (def.HealHp > 0)
            {
                rejectReason = "Gesundheit ist bereits am Maximum.";
            }
            else if (def.RestoreHunger > 0f)
            {
                rejectReason = "Du bist bereits satt.";
            }
            else if (def.RestoreThirst > 0f)
            {
                rejectReason = "Kein Durst vorhanden.";
            }
            else
            {
                rejectReason = "Aktuell nicht erforderlich.";
            }

            return false;
        }

        private ItemUseResult ApplyItemEffectAndConsume(
            HubRaidSession session,
            PlayerCombatState combat,
            InfectionState infection,
            ItemDefinition def,
            string instanceId,
            bool fromSecureContainer)
        {
            // Antidote goes through InfectionState to keep AntidotesUsed counter consistent
            if (def.CuresInfection)
            {
                if (infection == null || !infection.IsInfected)
                {
                    return new ItemUseResult(false, false, def.Id, "Keine aktive Infektion vorhanden.");
                }

                bool cured;
                if (!string.IsNullOrWhiteSpace(instanceId))
                {
                    if (!session.TryConsumeRaidInstance(instanceId, fromSecureContainer, 1))
                    {
                        return new ItemUseResult(false, false, def.Id, "Gegenmittel nicht mehr verfügbar.");
                    }

                    cured = infection.ForceCureFromExternalConsumption();
                }
                else
                {
                    cured = infection.TryUseAntidote(session);
                }

                if (!cured)
                {
                    return new ItemUseResult(false, false, def.Id, "Gegenmittel konnte nicht genutzt werden.");
                }

                RecalculateDerivedStats(
                    combat != null ? combat.Config : null,
                    infection.Stage,
                    session.CurrentRaid != null ? session.CurrentRaid.ComputeTotalCarriedWeightKg(session.Config, session.WeaponCatalog) : CurrentCarryWeightKg);
                PushModifiersToCombat(combat);

                int antidoteHealed = 0;
                if (ProgressionModifiers.AntidoteHealHp > 0 && combat != null && !combat.IsDead)
                {
                    int effectiveAntidoteHeal = Math.Max(
                        1,
                        (int)Math.Round(ProgressionModifiers.AntidoteHealHp * ProgressionModifiers.HealAmountMultiplier, MidpointRounding.AwayFromZero));
                    int hpBefore = combat.CurrentHp;
                    combat.Heal(effectiveAntidoteHeal);
                    antidoteHealed = combat.CurrentHp - hpBefore;
                }

                string cureFeedback = antidoteHealed > 0
                    ? $"Gegenmittel injiziert — Infektion geheilt (+{antidoteHealed} HP)!"
                    : "Gegenmittel injiziert — Infektion geheilt!";
                return new ItemUseResult(true, false, def.Id, cureFeedback);
            }

            if (!CanItemHaveEffect(def, combat, infection, out string noEffectReason))
            {
                return new ItemUseResult(false, false, def.Id, noEffectReason);
            }

            bool consumed = !string.IsNullOrWhiteSpace(instanceId)
                ? session.TryConsumeRaidInstance(instanceId, fromSecureContainer, 1)
                : session.TryConsumeRaidItem(def.Id, 1);

            if (!consumed)
            {
                return new ItemUseResult(false, false, def.Id, $"{def.DisplayName} nicht mehr verfügbar.");
            }

            bool stoppedBleed = DoesItemStopBleeding(def) && StopBleeding();
            float restoreMul = ProgressionModifiers.ConsumableRestoreMultiplier;
            float hungerRestored = def.RestoreHunger > 0f ? def.RestoreHunger * restoreMul : 0f;
            float thirstRestored = def.RestoreThirst > 0f ? def.RestoreThirst * restoreMul : 0f;
            if (hungerRestored > 0f)
            {
                RestoreHunger(hungerRestored);
            }

            if (thirstRestored > 0f)
            {
                RestoreThirst(thirstRestored);
            }

            // Recalculate caps BEFORE healing so eating food can lift HP cap first if combined
            InfectionStage stage = infection != null ? infection.Stage : InfectionStage.Clean;
            float newWeight = session.CurrentRaid != null
                ? session.CurrentRaid.ComputeTotalCarriedWeightKg(session.Config, session.WeaponCatalog)
                : CurrentCarryWeightKg;
            RecalculateDerivedStats(combat != null ? combat.Config : null, stage, newWeight);
            PushModifiersToCombat(combat);

            int healed = 0;
            if (def.HealHp > 0 && combat != null && !combat.IsDead)
            {
                int effectiveHeal = ProgressionModifiers.HealAmountMultiplier > 1.001f
                    ? Math.Max(1, (int)Math.Round(def.HealHp * ProgressionModifiers.HealAmountMultiplier, MidpointRounding.AwayFromZero))
                    : def.HealHp;
                int hpBefore = combat.CurrentHp;
                combat.Heal(effectiveHeal);
                healed = combat.CurrentHp - hpBefore;
            }

            string feedback;
            if (stoppedBleed && healed > 0)
            {
                feedback = $"{def.DisplayName} angelegt — Blutung gestoppt (+{healed} HP).";
            }
            else if (stoppedBleed)
            {
                feedback = $"{def.DisplayName} angelegt — Blutung gestoppt.";
            }
            else if (healed > 0)
            {
                feedback = $"{def.DisplayName} genutzt (+{healed} HP).";
            }
            else if (hungerRestored > 0f)
            {
                feedback = $"{def.DisplayName} gegessen (+{hungerRestored:0} Hunger).";
            }
            else if (thirstRestored > 0f)
            {
                feedback = $"{def.DisplayName} getrunken (+{thirstRestored:0} Durst).";
            }
            else
            {
                feedback = $"{def.DisplayName} verwendet.";
            }

            return new ItemUseResult(true, false, def.Id, feedback);
        }

        private bool DoesItemStopBleeding(ItemDefinition def)
        {
            if (def == null)
            {
                return false;
            }

            return def.StopsBleeding ||
                   (ProgressionModifiers.MedkitCuresBleeding && def.Category == ItemCategory.Medical && def.HealHp > 0);
        }

        private void PushModifiersToCombat(PlayerCombatState combat)
        {
            if (combat == null)
            {
                return;
            }

            combat.ApplySurvivalModifiers(
                EffectiveMaxHp,
                EffectiveMaxMoveStamina,
                EffectiveMaxCombatStamina,
                CurrentSprintStaminaMultiplier);
        }

        private double NextUnitDouble()
        {
            return DeterministicRng.NextUnitDouble(ref _rngState);
        }
    }
}
