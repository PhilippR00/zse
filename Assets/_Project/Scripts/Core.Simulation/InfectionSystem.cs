using System;

namespace ZSE.Core.Simulation
{
    public enum InfectionStage
    {
        Clean = 0,
        InfectedWarning = 1,
        InfectedCritical = 2,
        Zombified = 3
    }

    [Serializable]
    public sealed class InfectionConfigData
    {
        public float defaultBiteInfectionChance = 0.35f;
        public double infectionTimerSeconds = 420.0;
        public double criticalStageThresholdSeconds = 90.0;
        public double subsequentBiteTimePenaltySeconds = 25.0;
        public string antidoteItemId = "med_antidote";
        public int hubTreatmentCostCredits = 200;
        public int deterministicSeed = 20261215;
    }

    public sealed class InfectionConfig
    {
        public float DefaultBiteInfectionChance { get; }
        public double InfectionTimerSeconds { get; }
        public double CriticalStageThresholdSeconds { get; }
        public double SubsequentBiteTimePenaltySeconds { get; }
        public string AntidoteItemId { get; }
        public int HubTreatmentCostCredits { get; }
        public int DeterministicSeed { get; }

        private InfectionConfig(InfectionConfigData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.infectionTimerSeconds <= 0.0) throw new ArgumentOutOfRangeException(nameof(data.infectionTimerSeconds));
            if (data.criticalStageThresholdSeconds < 0.0 || data.criticalStageThresholdSeconds >= data.infectionTimerSeconds)
            {
                throw new ArgumentOutOfRangeException(nameof(data.criticalStageThresholdSeconds));
            }

            if (data.hubTreatmentCostCredits < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(data.hubTreatmentCostCredits));
            }

            DefaultBiteInfectionChance = Math.Clamp(data.defaultBiteInfectionChance, 0f, 1f);
            InfectionTimerSeconds = data.infectionTimerSeconds;
            CriticalStageThresholdSeconds = data.criticalStageThresholdSeconds;
            SubsequentBiteTimePenaltySeconds = Math.Max(0.0, data.subsequentBiteTimePenaltySeconds);
            AntidoteItemId = string.IsNullOrWhiteSpace(data.antidoteItemId) ? "med_antidote" : data.antidoteItemId.Trim();
            HubTreatmentCostCredits = data.hubTreatmentCostCredits;
            DeterministicSeed = data.deterministicSeed == 0 ? 1 : data.deterministicSeed;
        }

        public static InfectionConfig FromData(InfectionConfigData data) => new InfectionConfig(data);
        public static InfectionConfig Default() => new InfectionConfig(new InfectionConfigData());
    }

    /// <summary>
    /// Deterministic Zombie-Infection USP state machine for a single raid:
    /// Bite -> Countdown timer (warning -> critical) -> Cure with Antidote OR Extract Infected (Hub treatment) OR Zombification death.
    /// </summary>
    public sealed class InfectionState
    {
        private uint _rngState;

        public InfectionConfig Config { get; }
        public InfectionStage Stage { get; private set; }
        public bool IsInfected => Stage == InfectionStage.InfectedWarning || Stage == InfectionStage.InfectedCritical;
        public bool IsZombified => Stage == InfectionStage.Zombified;
        public double RemainingSeconds { get; private set; }
        public double BonusTimerSeconds { get; private set; }
        public float BiteInfectionChanceReduction { get; private set; }
        public double EffectiveMaxTimerSeconds => Config.InfectionTimerSeconds + BonusTimerSeconds;
        public int BiteInfectionsTriggered { get; private set; }
        public int AntidotesUsed { get; private set; }

        public double NormalizedRemaining => EffectiveMaxTimerSeconds > 0.0
            ? Math.Clamp(RemainingSeconds / EffectiveMaxTimerSeconds, 0.0, 1.0)
            : 0.0;

        public InfectionState(InfectionConfig config, int? seedOverride = null)
        {
            Config = config ?? throw new ArgumentNullException(nameof(config));
            int seed = seedOverride ?? Config.DeterministicSeed;
            _rngState = unchecked((uint)(seed == 0 ? 0x5A5E1337 : seed));
            ResetForRaid();
        }

        public void ResetForRaid(int? seedOverride = null)
        {
            if (seedOverride.HasValue)
            {
                int s = seedOverride.Value;
                _rngState = unchecked((uint)(s == 0 ? 0x5A5E1337 : s));
            }

            Stage = InfectionStage.Clean;
            RemainingSeconds = 0.0;
            BonusTimerSeconds = 0.0;
            BiteInfectionChanceReduction = 0.0f;
            BiteInfectionsTriggered = 0;
            AntidotesUsed = 0;
        }

        public void ApplyProgressionModifiers(PlayerProgressionModifiers modifiers)
        {
            BonusTimerSeconds = modifiers != null ? Math.Max(0.0, modifiers.InfectionTimerBonusSeconds) : 0.0;
            BiteInfectionChanceReduction = modifiers != null ? Math.Clamp(modifiers.BiteInfectionChanceReduction, 0f, 0.90f) : 0f;
        }

        /// <summary>
        /// Evaluates a zombie bite using the deterministic internal PRNG (xorshift32).
        /// Returns true if the bite triggered or worsened infection.
        /// </summary>
        public bool ApplyBiteDeterministic(float? biteChanceOverride = null)
        {
            float baseChance = biteChanceOverride.HasValue
                ? Math.Clamp(biteChanceOverride.Value, 0f, 1f)
                : Config.DefaultBiteInfectionChance;
            float chance = Math.Clamp(baseChance - BiteInfectionChanceReduction, 0f, 1f);

            double roll01 = NextUnitDouble();
            return ApplyBiteWithRoll(chance, roll01);
        }

        /// <summary>
        /// Evaluates a zombie bite with an explicit deterministic roll in [0.0, 1.0).
        /// </summary>
        public bool ApplyBiteWithRoll(float biteChance, double roll01)
        {
            if (IsZombified || !SimMath.IsFinite(biteChance) || !SimMath.IsFinite(roll01))
            {
                return false;
            }

            float clampedChance = Math.Clamp(biteChance, 0f, 1f);
            if (clampedChance <= 0f || roll01 >= clampedChance)
            {
                return false;
            }

            if (Stage == InfectionStage.Clean)
            {
                RemainingSeconds = EffectiveMaxTimerSeconds;
                BiteInfectionsTriggered++;
                UpdateStageFromRemaining();
                return true;
            }

            // Already infected: subsequent infectious bite accelerates timer.
            RemainingSeconds = Math.Max(0.0, RemainingSeconds - Config.SubsequentBiteTimePenaltySeconds);
            BiteInfectionsTriggered++;
            UpdateStageFromRemaining();
            return true;
        }

        /// <summary>
        /// Directly starts infection (used for tests or scripted scenarios).
        /// </summary>
        public bool ForceInfect()
        {
            if (IsZombified)
            {
                return false;
            }

            if (Stage == InfectionStage.Clean)
            {
                RemainingSeconds = EffectiveMaxTimerSeconds;
            }

            BiteInfectionsTriggered++;
            UpdateStageFromRemaining();
            return true;
        }

        /// <summary>
        /// Advances the infection countdown. Returns true on the exact tick when zombification occurs.
        /// </summary>
        public bool Tick(double deltaSeconds)
        {
            if (!IsInfected || double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds <= 0.0)
            {
                return false;
            }

            RemainingSeconds = Math.Max(0.0, RemainingSeconds - deltaSeconds);
            InfectionStage before = Stage;
            UpdateStageFromRemaining();
            return before != InfectionStage.Zombified && Stage == InfectionStage.Zombified;
        }

        /// <summary>
        /// Consumes one antidote from the active raid loadout (backpack or secure container) and immediately cures infection.
        /// </summary>
        public bool TryUseAntidote(HubRaidSession session)
        {
            if (!IsInfected || session == null || session.Phase != GameLoopPhase.InRaid)
            {
                return false;
            }

            if (!session.TryConsumeRaidItem(Config.AntidoteItemId, 1))
            {
                return false;
            }

            Stage = InfectionStage.Clean;
            RemainingSeconds = 0.0;
            AntidotesUsed++;
            return true;
        }

        /// <summary>
        /// Completes an antidote cure when the item stack was already consumed by the survival/grid system.
        /// </summary>
        public bool ForceCureFromExternalConsumption()
        {
            if (!IsInfected)
            {
                return false;
            }

            Stage = InfectionStage.Clean;
            RemainingSeconds = 0.0;
            AntidotesUsed++;
            return true;
        }

        private void UpdateStageFromRemaining()
        {
            if (RemainingSeconds <= 0.0)
            {
                Stage = InfectionStage.Zombified;
                RemainingSeconds = 0.0;
            }
            else if (RemainingSeconds <= Config.CriticalStageThresholdSeconds)
            {
                Stage = InfectionStage.InfectedCritical;
            }
            else
            {
                Stage = InfectionStage.InfectedWarning;
            }
        }

        private double NextUnitDouble()
        {
            return DeterministicRng.NextUnitDouble(ref _rngState);
        }
    }
}
