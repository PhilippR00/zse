using System;

namespace ZSE.Core.Simulation
{
    [Serializable]
    public sealed class PlayerLevelCurveConfigData
    {
        public int maxPlayerLevel = 50;
        public int baseXp = 650;
        public int linearStep = 250;
        public int quadStep = 18;
        public int roundingStep = 50;
        public int startingSkillPointsAtLevel1 = 1;
        public int skillPointsPerLevelUp = 1;
        public int milestoneIntervalLevels = 5;
        public int milestoneBonusSkillPoints = 1;
        public int respecBaseCostCredits = 100;
        public int respecCostPerSpentPoint = 25;
        public int respecMaxCostCredits = 1200;
    }

    public readonly struct PlayerLevelProgress
    {
        public int Level { get; }
        public int TotalXp { get; }
        public int XpInCurrentLevel { get; }
        public int XpRequiredForCurrentLevel { get; }
        public int XpToNextLevel { get; }
        public float Progress01 { get; }
        public bool IsMaxLevel { get; }
        public int NextMilestoneLevel { get; }

        public PlayerLevelProgress(
            int level,
            int totalXp,
            int xpInCurrentLevel,
            int xpRequiredForCurrentLevel,
            int xpToNextLevel,
            float progress01,
            bool isMaxLevel,
            int nextMilestoneLevel)
        {
            Level = Math.Max(1, level);
            TotalXp = Math.Max(0, totalXp);
            XpInCurrentLevel = Math.Max(0, xpInCurrentLevel);
            XpRequiredForCurrentLevel = Math.Max(0, xpRequiredForCurrentLevel);
            XpToNextLevel = Math.Max(0, xpToNextLevel);
            Progress01 = Math.Clamp(SimMath.SanitizeFinite(progress01, 0f), 0f, 1f);
            IsMaxLevel = isMaxLevel;
            NextMilestoneLevel = Math.Max(0, nextMilestoneLevel);
        }
    }

    /// <summary>
    /// Deterministic progressive player XP curve (Levels 1..MaxPlayerLevel),
    /// milestone skill-point awards, rank titles, and dynamic respec pricing.
    /// Pure C#, zero UnityEngine references.
    /// </summary>
    public sealed class PlayerLevelCurve
    {
        private readonly int[] _xpStepByLevel;
        private readonly int[] _totalXpByLevel;

        public static PlayerLevelCurve Default => new PlayerLevelCurve(new PlayerLevelCurveConfigData());

        public int MaxPlayerLevel { get; }
        public int BaseXp { get; }
        public int LinearStep { get; }
        public int QuadStep { get; }
        public int RoundingStep { get; }
        public int StartingSkillPointsAtLevel1 { get; }
        public int SkillPointsPerLevelUp { get; }
        public int MilestoneIntervalLevels { get; }
        public int MilestoneBonusSkillPoints { get; }
        public int RespecBaseCostCredits { get; }
        public int RespecCostPerSpentPoint { get; }
        public int RespecMaxCostCredits { get; }

        public PlayerLevelCurve(PlayerLevelCurveConfigData data)
        {
            PlayerLevelCurveConfigData cfg = data ?? new PlayerLevelCurveConfigData();

            MaxPlayerLevel = Math.Clamp(cfg.maxPlayerLevel <= 0 ? 50 : cfg.maxPlayerLevel, 1, 200);
            BaseXp = Math.Max(50, cfg.baseXp <= 0 ? 650 : cfg.baseXp);
            LinearStep = Math.Max(0, cfg.linearStep);
            QuadStep = Math.Max(0, cfg.quadStep);
            RoundingStep = Math.Max(1, cfg.roundingStep <= 0 ? 50 : cfg.roundingStep);
            StartingSkillPointsAtLevel1 = Math.Max(0, cfg.startingSkillPointsAtLevel1);
            SkillPointsPerLevelUp = Math.Max(1, cfg.skillPointsPerLevelUp <= 0 ? 1 : cfg.skillPointsPerLevelUp);
            MilestoneIntervalLevels = Math.Max(0, cfg.milestoneIntervalLevels);
            MilestoneBonusSkillPoints = Math.Max(0, cfg.milestoneBonusSkillPoints);
            RespecBaseCostCredits = Math.Max(0, cfg.respecBaseCostCredits);
            RespecCostPerSpentPoint = Math.Max(0, cfg.respecCostPerSpentPoint);
            RespecMaxCostCredits = Math.Max(RespecBaseCostCredits, cfg.respecMaxCostCredits);

            _xpStepByLevel = new int[MaxPlayerLevel + 1];
            _totalXpByLevel = new int[MaxPlayerLevel + 1];

            long cumulative = 0;
            for (int level = 1; level < MaxPlayerLevel; level++)
            {
                int delta = level - 1;
                double raw = BaseXp + (LinearStep * (double)delta) + (QuadStep * (double)delta * delta);
                double rounded = Math.Round(raw / RoundingStep, MidpointRounding.AwayFromZero) * RoundingStep;
                int step = (int)Math.Max(RoundingStep, Math.Min(int.MaxValue, rounded));

                _xpStepByLevel[level] = step;
                cumulative = Math.Min(int.MaxValue, cumulative + step);
                _totalXpByLevel[level + 1] = (int)cumulative;
            }
        }

        public int ComputeLevel(int totalXp)
        {
            int clampedXp = Math.Max(0, totalXp);
            int low = 1;
            int high = MaxPlayerLevel;

            while (low < high)
            {
                int mid = low + ((high - low + 1) / 2);
                if (_totalXpByLevel[mid] <= clampedXp)
                {
                    low = mid;
                }
                else
                {
                    high = mid - 1;
                }
            }

            return low;
        }

        public int GetTotalXpForLevel(int level)
        {
            if (level <= 1)
            {
                return 0;
            }

            if (level >= MaxPlayerLevel)
            {
                return _totalXpByLevel[MaxPlayerLevel];
            }

            return _totalXpByLevel[level];
        }

        public int GetXpRequiredForNextLevel(int level)
        {
            if (level >= MaxPlayerLevel)
            {
                return 0;
            }

            int clamped = level < 1 ? 1 : level;
            return _xpStepByLevel[clamped];
        }

        public PlayerLevelProgress ComputeProgress(int totalXp)
        {
            int clampedXp = Math.Max(0, totalXp);
            int level = ComputeLevel(clampedXp);
            if (level >= MaxPlayerLevel)
            {
                return new PlayerLevelProgress(
                    level: MaxPlayerLevel,
                    totalXp: clampedXp,
                    xpInCurrentLevel: 0,
                    xpRequiredForCurrentLevel: 0,
                    xpToNextLevel: 0,
                    progress01: 1.0f,
                    isMaxLevel: true,
                    nextMilestoneLevel: 0);
            }

            int startXp = _totalXpByLevel[level];
            int required = _xpStepByLevel[level];
            int inLevel = Math.Max(0, clampedXp - startXp);
            int toNext = Math.Max(0, required - inLevel);
            float progress01 = required > 0 ? Math.Clamp(inLevel / (float)required, 0f, 1f) : 1.0f;

            int nextMilestone = 0;
            if (MilestoneIntervalLevels > 0)
            {
                int candidate = ((level / MilestoneIntervalLevels) + 1) * MilestoneIntervalLevels;
                if (candidate <= MaxPlayerLevel)
                {
                    nextMilestone = candidate;
                }
            }

            return new PlayerLevelProgress(
                level: level,
                totalXp: clampedXp,
                xpInCurrentLevel: inLevel,
                xpRequiredForCurrentLevel: required,
                xpToNextLevel: toNext,
                progress01: progress01,
                isMaxLevel: false,
                nextMilestoneLevel: nextMilestone);
        }

        public int ComputeTotalEarnedSkillPoints(int totalXp)
        {
            return ComputeTotalEarnedSkillPointsForLevel(ComputeLevel(totalXp));
        }

        public int ComputeTotalEarnedSkillPointsForLevel(int level)
        {
            int clampedLevel = Math.Clamp(level, 1, MaxPlayerLevel);
            int milestoneBonus = MilestoneIntervalLevels > 0
                ? (clampedLevel / MilestoneIntervalLevels) * MilestoneBonusSkillPoints
                : 0;
            return StartingSkillPointsAtLevel1 + ((clampedLevel - 1) * SkillPointsPerLevelUp) + milestoneBonus;
        }

        public int ComputeDynamicRespecCost(int spentPoints)
        {
            long raw = RespecBaseCostCredits + ((long)Math.Max(0, spentPoints) * RespecCostPerSpentPoint);
            return (int)Math.Min(RespecMaxCostCredits, raw);
        }

        public static string GetRankTitleDe(int level)
        {
            if (level < 5) return "Vorstadt-Überlebender";
            if (level < 10) return "Plünderer";
            if (level < 15) return "Sektor-Späher";
            if (level < 25) return "Einsatz-Veteran";
            if (level < 35) return "Quarantäne-Spezialist";
            if (level < 45) return "Sperrzonen-Kommandant";
            return "Bunker-Legende";
        }

        public static PlayerLevelCurve FromData(PlayerLevelCurveConfigData data) =>
            new PlayerLevelCurve(data ?? new PlayerLevelCurveConfigData());
    }
}
