using System;

namespace ZSE.Core.Simulation
{
    public enum AmbientSectorProfile
    {
        Generic = 0,
        Lindenstrasse = 1,
        Altstadt = 2,
        Klaerwerk = 3,
        Klinik = 4,
        Bahnhof = 5,
        Chemiepark = 6
    }

    public enum AmbientStingerCategory
    {
        None = 0,
        DayGustFoliage = 1,
        DayMetalRattle = 2,
        DayBranchCreak = 3,
        NightGateCreak = 4,
        NightDistantThud = 5,
        NightDraftHush = 6
    }

    public enum ItemUseFoleyKind
    {
        None = 0,
        Bandage = 1,
        Medkit = 2,
        Antidote = 3,
        Food = 4,
        Drink = 5
    }

    public enum ItemUseFoleyStage
    {
        None = 0,
        Start = 1,
        Mid = 2,
        Complete = 3,
        Cancel = 4
    }

    public enum WeaponReloadFoleyStage
    {
        MagOut = 0,
        MagIn = 1,
        BoltRack = 2,
        ShotgunShell = 3,
        ShotgunPump = 4
    }

    /// <summary>
    /// Tuning configuration for organic raid ambient stingers and indoor/outdoor filtering.
    /// Zero UnityEngine references and zero static mutable/reference fields (UAL0010-UAL0013 safe).
    /// </summary>
    public sealed class AmbientSoundscapeConfig
    {
        public const float MinAllowedGraceDelaySeconds = 6.0f;
        public const float DefaultInitialGraceDelaySeconds = 7.5f;
        public const float DefaultMinIntervalSeconds = 18.0f;
        public const float DefaultMaxIntervalSeconds = 42.0f;
        public const float DefaultIndoorVolumeMultiplier = 0.45f;
        public const float DefaultOutdoorVolumeMultiplier = 1.0f;
        public const float DefaultIndoorLowPassCutoffHz = 1600f;
        public const float DefaultOutdoorLowPassCutoffHz = 22000f;
        public const float DefaultBaseVolume = 0.34f;
        public const int DefaultVariantsPerCategory = 2;
        public const float DefaultPitchMin = 0.94f;
        public const float DefaultPitchMax = 1.06f;
        public const float DefaultBedBaseVolume = 0.24f;
        public const float MinAllowedBedRetriggerIntervalSeconds = 1.0f;
        public const float DefaultBedRetriggerIntervalSeconds = 7.2f;
        public const float DefaultSectorStingerProbability = 0.65f;
        public const int DefaultSectorStingerCount = 3;

        public float InitialGraceDelaySeconds { get; set; } = DefaultInitialGraceDelaySeconds;
        public float MinIntervalSeconds { get; set; } = DefaultMinIntervalSeconds;
        public float MaxIntervalSeconds { get; set; } = DefaultMaxIntervalSeconds;
        public float IndoorVolumeMultiplier { get; set; } = DefaultIndoorVolumeMultiplier;
        public float OutdoorVolumeMultiplier { get; set; } = DefaultOutdoorVolumeMultiplier;
        public float IndoorLowPassCutoffHz { get; set; } = DefaultIndoorLowPassCutoffHz;
        public float OutdoorLowPassCutoffHz { get; set; } = DefaultOutdoorLowPassCutoffHz;
        public float BaseVolume { get; set; } = DefaultBaseVolume;
        public int VariantsPerCategory { get; set; } = DefaultVariantsPerCategory;
        public float PitchMin { get; set; } = DefaultPitchMin;
        public float PitchMax { get; set; } = DefaultPitchMax;
        public float BedBaseVolume { get; set; } = DefaultBedBaseVolume;
        public float BedRetriggerIntervalSeconds { get; set; } = DefaultBedRetriggerIntervalSeconds;
        public float SectorStingerProbability { get; set; } = DefaultSectorStingerProbability;
        public int SectorStingerCount { get; set; } = DefaultSectorStingerCount;

        public static AmbientSoundscapeConfig CreateDefault()
        {
            return new AmbientSoundscapeConfig();
        }

        public AmbientSoundscapeConfig Clone()
        {
            var copy = new AmbientSoundscapeConfig
            {
                InitialGraceDelaySeconds = InitialGraceDelaySeconds,
                MinIntervalSeconds = MinIntervalSeconds,
                MaxIntervalSeconds = MaxIntervalSeconds,
                IndoorVolumeMultiplier = IndoorVolumeMultiplier,
                OutdoorVolumeMultiplier = OutdoorVolumeMultiplier,
                IndoorLowPassCutoffHz = IndoorLowPassCutoffHz,
                OutdoorLowPassCutoffHz = OutdoorLowPassCutoffHz,
                BaseVolume = BaseVolume,
                VariantsPerCategory = VariantsPerCategory,
                PitchMin = PitchMin,
                PitchMax = PitchMax,
                BedBaseVolume = BedBaseVolume,
                BedRetriggerIntervalSeconds = BedRetriggerIntervalSeconds,
                SectorStingerProbability = SectorStingerProbability,
                SectorStingerCount = SectorStingerCount
            };
            copy.Normalize();
            return copy;
        }

        public void Normalize()
        {
            InitialGraceDelaySeconds = SimMath.IsFinite(InitialGraceDelaySeconds)
                ? Math.Max(MinAllowedGraceDelaySeconds, InitialGraceDelaySeconds)
                : DefaultInitialGraceDelaySeconds;

            MinIntervalSeconds = SimMath.IsFinite(MinIntervalSeconds)
                ? Math.Max(MinAllowedGraceDelaySeconds, MinIntervalSeconds)
                : DefaultMinIntervalSeconds;

            MaxIntervalSeconds = SimMath.IsFinite(MaxIntervalSeconds)
                ? Math.Max(MinIntervalSeconds, MaxIntervalSeconds)
                : Math.Max(MinIntervalSeconds, DefaultMaxIntervalSeconds);

            IndoorVolumeMultiplier = SimMath.ClampFinite(IndoorVolumeMultiplier, 0f, 1f, DefaultIndoorVolumeMultiplier);
            OutdoorVolumeMultiplier = SimMath.ClampFinite(OutdoorVolumeMultiplier, 0f, 1f, DefaultOutdoorVolumeMultiplier);
            IndoorLowPassCutoffHz = SimMath.ClampFinite(IndoorLowPassCutoffHz, 200f, 22000f, DefaultIndoorLowPassCutoffHz);
            OutdoorLowPassCutoffHz = SimMath.ClampFinite(OutdoorLowPassCutoffHz, 200f, 22000f, DefaultOutdoorLowPassCutoffHz);
            BaseVolume = SimMath.ClampFinite(BaseVolume, 0f, 1f, DefaultBaseVolume);
            VariantsPerCategory = Math.Clamp(VariantsPerCategory, 1, 16);
            BedBaseVolume = SimMath.ClampFinite(BedBaseVolume, 0f, 1f, DefaultBedBaseVolume);
            BedRetriggerIntervalSeconds = SimMath.ClampFinite(
                BedRetriggerIntervalSeconds,
                MinAllowedBedRetriggerIntervalSeconds,
                60f,
                DefaultBedRetriggerIntervalSeconds);
            SectorStingerProbability = SimMath.ClampFinite(
                SectorStingerProbability,
                0f,
                1f,
                DefaultSectorStingerProbability);
            SectorStingerCount = Math.Clamp(SectorStingerCount, 1, 16);

            float pMin = SimMath.ClampFinite(PitchMin, 0.5f, 2.0f, DefaultPitchMin);
            float pMax = SimMath.ClampFinite(PitchMax, 0.5f, 2.0f, DefaultPitchMax);
            if (pMax < pMin)
            {
                float swap = pMin;
                pMin = pMax;
                pMax = swap;
            }

            PitchMin = pMin;
            PitchMax = pMax;
        }
    }

    public readonly struct AmbientStingerDecision
    {
        public AmbientStingerDecision(
            bool shouldPlay,
            AmbientStingerCategory category,
            int variantIndex,
            float baseVolume,
            float pitch,
            float lowPassCutoffHz)
        {
            ShouldPlay = shouldPlay;
            Category = category;
            VariantIndex = variantIndex;
            BaseVolume = baseVolume;
            Pitch = pitch;
            LowPassCutoffHz = lowPassCutoffHz;
        }

        public bool ShouldPlay { get; }
        public AmbientStingerCategory Category { get; }
        public int VariantIndex { get; }
        public float BaseVolume { get; }
        public float Pitch { get; }
        public float LowPassCutoffHz { get; }

        public static AmbientStingerDecision None => default;
    }

    public readonly struct AmbientBedDecision
    {
        public AmbientBedDecision(bool shouldTrigger, float baseVolume, float lowPassCutoffHz)
        {
            ShouldTrigger = shouldTrigger;
            BaseVolume = baseVolume;
            LowPassCutoffHz = lowPassCutoffHz;
        }

        public bool ShouldTrigger { get; }
        public float BaseVolume { get; }
        public float LowPassCutoffHz { get; }

        public static AmbientBedDecision None => default;
    }

    /// <summary>
    /// Deterministic director scheduling raid ambient stingers with initial grace delay,
    /// organic intervals, day/night pools, anti-repeat selection, and indoor attenuation/LPF.
    /// Zero UnityEngine references and zero static mutable/reference fields (UAL0010-UAL0013 safe).
    /// </summary>
    public sealed class AmbientSoundscapeDirector
    {
        public const uint DefaultSeed = 0xA3B1E75Du;
        private const int CategoriesPerTimeOfDay = 3;
        private const float TimingEpsilon = 1e-5f;

        private uint _initialSeed;
        private uint _rngState;
        private bool _wasInRaid;
        private bool _hasLastStinger;
        private AmbientStingerCategory _lastCategory;
        private int _lastVariantIndex;
        private float _timeUntilNextStingerSeconds;
        private float _elapsedRaidSeconds;
        private bool _bedWasInRaid;
        private bool _bedTriggeredOnce;
        private float _bedElapsedRaidSeconds;
        private float _timeUntilNextBedSeconds;
        private bool _hasLastSectorStingerVariant;
        private AmbientSectorProfile _lastSectorStingerProfile;
        private int _lastSectorStingerVariant;

        public AmbientSoundscapeDirector(uint seed = DefaultSeed, AmbientSoundscapeConfig config = null)
        {
            Config = config != null ? config.Clone() : AmbientSoundscapeConfig.CreateDefault();
            Reset(seed);
        }

        public AmbientSoundscapeConfig Config { get; }
        public float TimeUntilNextStingerSeconds => _timeUntilNextStingerSeconds;
        public float ElapsedRaidSeconds => _elapsedRaidSeconds;
        public AmbientStingerCategory LastCategory => _lastCategory;
        public int LastVariantIndex => _lastVariantIndex;
        public float BedElapsedRaidSeconds => _bedElapsedRaidSeconds;
        public float TimeUntilNextBedSeconds => _timeUntilNextBedSeconds;

        public void Reset()
        {
            Reset(_initialSeed);
        }

        public void Reset(uint seed)
        {
            _initialSeed = seed == 0u ? DefaultSeed : seed;
            _rngState = _initialSeed;
            _wasInRaid = false;
            _hasLastStinger = false;
            _lastCategory = AmbientStingerCategory.None;
            _lastVariantIndex = -1;
            _elapsedRaidSeconds = 0f;
            _timeUntilNextStingerSeconds = GetEffectiveInitialGraceDelay();
            _bedWasInRaid = false;
            _bedTriggeredOnce = false;
            _bedElapsedRaidSeconds = 0f;
            _timeUntilNextBedSeconds = GetEffectiveInitialGraceDelay();
            _hasLastSectorStingerVariant = false;
            _lastSectorStingerProfile = AmbientSectorProfile.Generic;
            _lastSectorStingerVariant = -1;
        }

        public static AmbientSectorProfile ResolveSectorProfile(string sceneOrSectorId)
        {
            if (string.IsNullOrWhiteSpace(sceneOrSectorId))
            {
                return AmbientSectorProfile.Generic;
            }

            string id = sceneOrSectorId.Trim();
            if (ContainsIgnoreCase(id, "Map01") || ContainsIgnoreCase(id, "Lindenstrasse") || ContainsIgnoreCase(id, "sector_01"))
            {
                return AmbientSectorProfile.Lindenstrasse;
            }

            if (ContainsIgnoreCase(id, "Map02") || ContainsIgnoreCase(id, "Altstadt") || ContainsIgnoreCase(id, "sector_02"))
            {
                return AmbientSectorProfile.Altstadt;
            }

            if (ContainsIgnoreCase(id, "Map03") || ContainsIgnoreCase(id, "Klaerwerk") || ContainsIgnoreCase(id, "sector_03"))
            {
                return AmbientSectorProfile.Klaerwerk;
            }

            if (ContainsIgnoreCase(id, "Map04") || ContainsIgnoreCase(id, "Klinik") || ContainsIgnoreCase(id, "sector_04"))
            {
                return AmbientSectorProfile.Klinik;
            }

            if (ContainsIgnoreCase(id, "Map05") || ContainsIgnoreCase(id, "Bahnhof") || ContainsIgnoreCase(id, "sector_05"))
            {
                return AmbientSectorProfile.Bahnhof;
            }

            if (ContainsIgnoreCase(id, "Map06") || ContainsIgnoreCase(id, "Chemiepark") || ContainsIgnoreCase(id, "sector_06"))
            {
                return AmbientSectorProfile.Chemiepark;
            }

            return AmbientSectorProfile.Generic;
        }

        public static float ResolveTargetLowPassCutoffHz(bool isIndoor, AmbientSoundscapeConfig config = null)
        {
            if (config == null)
            {
                return isIndoor
                    ? AmbientSoundscapeConfig.DefaultIndoorLowPassCutoffHz
                    : AmbientSoundscapeConfig.DefaultOutdoorLowPassCutoffHz;
            }

            float raw = isIndoor ? config.IndoorLowPassCutoffHz : config.OutdoorLowPassCutoffHz;
            float fallback = isIndoor
                ? AmbientSoundscapeConfig.DefaultIndoorLowPassCutoffHz
                : AmbientSoundscapeConfig.DefaultOutdoorLowPassCutoffHz;
            return SimMath.ClampFinite(raw, 200f, 22000f, fallback);
        }

        public static float ResolveIndoorVolumeScale(bool isIndoor, AmbientSoundscapeConfig config = null)
        {
            if (config == null)
            {
                return isIndoor
                    ? AmbientSoundscapeConfig.DefaultIndoorVolumeMultiplier
                    : AmbientSoundscapeConfig.DefaultOutdoorVolumeMultiplier;
            }

            float raw = isIndoor ? config.IndoorVolumeMultiplier : config.OutdoorVolumeMultiplier;
            float fallback = isIndoor
                ? AmbientSoundscapeConfig.DefaultIndoorVolumeMultiplier
                : AmbientSoundscapeConfig.DefaultOutdoorVolumeMultiplier;
            return SimMath.ClampFinite(raw, 0f, 1f, fallback);
        }

        public AmbientStingerDecision Step(float deltaSeconds, bool inRaid, bool isNight, bool isIndoor)
        {
            float dt = SanitizeDelta(deltaSeconds);

            if (!inRaid)
            {
                _wasInRaid = false;
                _elapsedRaidSeconds = 0f;
                _timeUntilNextStingerSeconds = GetEffectiveInitialGraceDelay();
                return AmbientStingerDecision.None;
            }

            if (!_wasInRaid)
            {
                _wasInRaid = true;
                _elapsedRaidSeconds = 0f;
                _timeUntilNextStingerSeconds = GetEffectiveInitialGraceDelay();
            }

            _elapsedRaidSeconds += dt;
            _timeUntilNextStingerSeconds -= dt;

            if (_timeUntilNextStingerSeconds > TimingEpsilon)
            {
                return AmbientStingerDecision.None;
            }

            SelectNextStingerNoRepeat(isNight, out AmbientStingerCategory category, out int variantIndex);

            _lastCategory = category;
            _lastVariantIndex = variantIndex;
            _hasLastStinger = true;

            GetEffectiveIntervals(out float minInterval, out float maxInterval);
            _timeUntilNextStingerSeconds = NextRange(minInterval, maxInterval);

            float baseVol = SimMath.ClampFinite(Config.BaseVolume, 0f, 1f, AmbientSoundscapeConfig.DefaultBaseVolume);
            float volume = Math.Clamp(baseVol * ResolveIndoorVolumeScale(isIndoor, Config), 0f, 1f);
            float cutoffHz = ResolveTargetLowPassCutoffHz(isIndoor, Config);

            GetEffectivePitchRange(out float pitchMin, out float pitchMax);
            float pitch = NextRange(pitchMin, pitchMax);

            return new AmbientStingerDecision(
                shouldPlay: true,
                category: category,
                variantIndex: variantIndex,
                baseVolume: volume,
                pitch: pitch,
                lowPassCutoffHz: cutoffHz);
        }

        public AmbientBedDecision StepBed(float deltaSeconds, bool inRaid, bool isIndoor)
        {
            float dt = SanitizeDelta(deltaSeconds);

            if (!inRaid)
            {
                _bedWasInRaid = false;
                _bedTriggeredOnce = false;
                _bedElapsedRaidSeconds = 0f;
                _timeUntilNextBedSeconds = GetEffectiveInitialGraceDelay();
                return AmbientBedDecision.None;
            }

            if (!_bedWasInRaid)
            {
                _bedWasInRaid = true;
                _bedTriggeredOnce = false;
                _bedElapsedRaidSeconds = 0f;
                _timeUntilNextBedSeconds = GetEffectiveInitialGraceDelay();
            }

            _bedElapsedRaidSeconds += dt;
            float graceDelay = GetEffectiveInitialGraceDelay();

            if (!_bedTriggeredOnce)
            {
                if (_bedElapsedRaidSeconds + TimingEpsilon < graceDelay)
                {
                    _timeUntilNextBedSeconds = Math.Max(0f, graceDelay - _bedElapsedRaidSeconds);
                    return AmbientBedDecision.None;
                }

                _bedTriggeredOnce = true;
                _timeUntilNextBedSeconds = GetEffectiveBedRetriggerInterval();
                return BuildBedDecision(isIndoor);
            }

            _timeUntilNextBedSeconds -= dt;
            if (_timeUntilNextBedSeconds > TimingEpsilon)
            {
                return AmbientBedDecision.None;
            }

            _timeUntilNextBedSeconds = GetEffectiveBedRetriggerInterval();
            return BuildBedDecision(isIndoor);
        }

        public bool RollUseSectorStinger(AmbientSectorProfile sector)
        {
            if (sector == AmbientSectorProfile.Generic)
            {
                return false;
            }

            float probability = SimMath.ClampFinite(
                Config.SectorStingerProbability,
                0f,
                1f,
                AmbientSoundscapeConfig.DefaultSectorStingerProbability);
            if (probability <= 0f)
            {
                return false;
            }

            if (probability >= 1f)
            {
                return true;
            }

            return DeterministicRng.NextUnitDouble(ref _rngState) < probability;
        }

        public int PickSectorStingerVariant(AmbientSectorProfile sector)
        {
            int count = Math.Clamp(Config.SectorStingerCount, 1, 16);
            if (count <= 1)
            {
                _lastSectorStingerVariant = 0;
                _lastSectorStingerProfile = sector;
                _hasLastSectorStingerVariant = true;
                return 0;
            }

            int pick;
            if (_hasLastSectorStingerVariant &&
                _lastSectorStingerProfile == sector &&
                _lastSectorStingerVariant >= 0 &&
                _lastSectorStingerVariant < count)
            {
                int draw = (int)(DeterministicRng.NextUInt(ref _rngState) % (uint)(count - 1));
                pick = draw >= _lastSectorStingerVariant ? draw + 1 : draw;
            }
            else
            {
                pick = (int)(DeterministicRng.NextUInt(ref _rngState) % (uint)count);
            }

            _lastSectorStingerVariant = pick;
            _lastSectorStingerProfile = sector;
            _hasLastSectorStingerVariant = true;
            return pick;
        }

        private AmbientBedDecision BuildBedDecision(bool isIndoor)
        {
            float baseVol = SimMath.ClampFinite(
                Config.BedBaseVolume,
                0f,
                1f,
                AmbientSoundscapeConfig.DefaultBedBaseVolume);
            float volume = Math.Clamp(baseVol * ResolveIndoorVolumeScale(isIndoor, Config), 0f, 1f);
            float cutoffHz = ResolveTargetLowPassCutoffHz(isIndoor, Config);
            return new AmbientBedDecision(shouldTrigger: true, baseVolume: volume, lowPassCutoffHz: cutoffHz);
        }

        private float GetEffectiveBedRetriggerInterval()
        {
            return SimMath.ClampFinite(
                Config.BedRetriggerIntervalSeconds,
                AmbientSoundscapeConfig.MinAllowedBedRetriggerIntervalSeconds,
                60f,
                AmbientSoundscapeConfig.DefaultBedRetriggerIntervalSeconds);
        }

        private static bool ContainsIgnoreCase(string haystack, string needle)
        {
            return haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void SelectNextStingerNoRepeat(
            bool isNight,
            out AmbientStingerCategory category,
            out int variantIndex)
        {
            int variants = Math.Clamp(Config.VariantsPerCategory, 1, 16);
            int totalCandidates = CategoriesPerTimeOfDay * variants;

            int excludedIndex = -1;
            if (_hasLastStinger && totalCandidates > 1)
            {
                int lastCatSlot = GetPoolSlotForCategory(isNight, _lastCategory);
                if (lastCatSlot >= 0 && _lastVariantIndex >= 0 && _lastVariantIndex < variants)
                {
                    excludedIndex = (lastCatSlot * variants) + _lastVariantIndex;
                }
            }

            int pick;
            if (excludedIndex >= 0)
            {
                int draw = (int)(DeterministicRng.NextUInt(ref _rngState) % (uint)(totalCandidates - 1));
                pick = draw >= excludedIndex ? draw + 1 : draw;
            }
            else
            {
                pick = (int)(DeterministicRng.NextUInt(ref _rngState) % (uint)totalCandidates);
            }

            int catSlot = pick / variants;
            variantIndex = pick % variants;
            category = GetCategoryAtSlot(isNight, catSlot);
        }

        private static AmbientStingerCategory GetCategoryAtSlot(bool isNight, int slot)
        {
            if (isNight)
            {
                switch (slot)
                {
                    case 0: return AmbientStingerCategory.NightGateCreak;
                    case 1: return AmbientStingerCategory.NightDistantThud;
                    default: return AmbientStingerCategory.NightDraftHush;
                }
            }

            switch (slot)
            {
                case 0: return AmbientStingerCategory.DayGustFoliage;
                case 1: return AmbientStingerCategory.DayMetalRattle;
                default: return AmbientStingerCategory.DayBranchCreak;
            }
        }

        private static int GetPoolSlotForCategory(bool isNight, AmbientStingerCategory category)
        {
            if (isNight)
            {
                switch (category)
                {
                    case AmbientStingerCategory.NightGateCreak: return 0;
                    case AmbientStingerCategory.NightDistantThud: return 1;
                    case AmbientStingerCategory.NightDraftHush: return 2;
                    default: return -1;
                }
            }

            switch (category)
            {
                case AmbientStingerCategory.DayGustFoliage: return 0;
                case AmbientStingerCategory.DayMetalRattle: return 1;
                case AmbientStingerCategory.DayBranchCreak: return 2;
                default: return -1;
            }
        }

        private float GetEffectiveInitialGraceDelay()
        {
            float raw = Config.InitialGraceDelaySeconds;
            if (!SimMath.IsFinite(raw))
            {
                return AmbientSoundscapeConfig.DefaultInitialGraceDelaySeconds;
            }

            return Math.Max(AmbientSoundscapeConfig.MinAllowedGraceDelaySeconds, raw);
        }

        private void GetEffectiveIntervals(out float minInterval, out float maxInterval)
        {
            minInterval = SimMath.IsFinite(Config.MinIntervalSeconds)
                ? Math.Max(AmbientSoundscapeConfig.MinAllowedGraceDelaySeconds, Config.MinIntervalSeconds)
                : AmbientSoundscapeConfig.DefaultMinIntervalSeconds;

            maxInterval = SimMath.IsFinite(Config.MaxIntervalSeconds)
                ? Math.Max(minInterval, Config.MaxIntervalSeconds)
                : Math.Max(minInterval, AmbientSoundscapeConfig.DefaultMaxIntervalSeconds);
        }

        private void GetEffectivePitchRange(out float pitchMin, out float pitchMax)
        {
            pitchMin = SimMath.ClampFinite(Config.PitchMin, 0.5f, 2.0f, AmbientSoundscapeConfig.DefaultPitchMin);
            pitchMax = SimMath.ClampFinite(Config.PitchMax, 0.5f, 2.0f, AmbientSoundscapeConfig.DefaultPitchMax);
            if (pitchMax < pitchMin)
            {
                float swap = pitchMin;
                pitchMin = pitchMax;
                pitchMax = swap;
            }
        }

        private float NextRange(float min, float max)
        {
            if (max <= min)
            {
                return min;
            }

            double u = DeterministicRng.NextUnitDouble(ref _rngState);
            return min + (float)((max - min) * u);
        }

        private static float SanitizeDelta(float value)
        {
            return !SimMath.IsFinite(value) || value <= 0f ? 0f : value;
        }
    }

    /// <summary>
    /// Tuning configuration for player heartbeat, exertion heavy breathing, and item-use foley cues.
    /// Zero UnityEngine references and zero static mutable/reference fields (UAL0010-UAL0013 safe).
    /// </summary>
    public sealed class SurvivalFoleyConfig
    {
        public const float DefaultLowHpThresholdRatio = 0.35f;
        public const float DefaultCriticalHpThresholdRatio = 0.15f;
        public const float DefaultHeartbeatIntervalAtThresholdSec = 0.95f;
        public const float DefaultHeartbeatIntervalAtCriticalSec = 0.55f;
        public const float DefaultHeartbeatVolumeAtThreshold = 0.34f;
        public const float DefaultHeartbeatVolumeAtCritical = 0.70f;
        public const float DefaultExhaustedStaminaThresholdRatio = 0.12f;
        public const float DefaultExhaustedStaminaRecoveryRatio = 0.25f;
        public const float DefaultHeavyBreathMinIntervalSec = 1.65f;
        public const float DefaultHeavyBreathMaxIntervalSec = 2.45f;
        public const float DefaultHeavyBreathVolumeMin = 0.36f;
        public const float DefaultHeavyBreathVolumeMax = 0.56f;
        public const float DefaultItemUseMidCueMinDurationSec = 2.0f;
        public const float DefaultItemUseMidCueProgressThreshold = 0.50f;
        public const float DefaultItemUseCompleteProgressFallback = 0.92f;
        public const float DefaultItemUseVolume = 0.72f;
        public const int DefaultHeartbeatVariantCount = 2;
        public const int DefaultHeavyBreathVariantCount = 2;
        public const int DefaultItemUseVariantCount = 2;

        public float LowHpThresholdRatio { get; set; } = DefaultLowHpThresholdRatio;
        public float CriticalHpThresholdRatio { get; set; } = DefaultCriticalHpThresholdRatio;
        public float HeartbeatIntervalAtThresholdSec { get; set; } = DefaultHeartbeatIntervalAtThresholdSec;
        public float HeartbeatIntervalAtCriticalSec { get; set; } = DefaultHeartbeatIntervalAtCriticalSec;
        public float HeartbeatVolumeAtThreshold { get; set; } = DefaultHeartbeatVolumeAtThreshold;
        public float HeartbeatVolumeAtCritical { get; set; } = DefaultHeartbeatVolumeAtCritical;
        public float ExhaustedStaminaThresholdRatio { get; set; } = DefaultExhaustedStaminaThresholdRatio;
        public float ExhaustedStaminaRecoveryRatio { get; set; } = DefaultExhaustedStaminaRecoveryRatio;
        public float HeavyBreathMinIntervalSec { get; set; } = DefaultHeavyBreathMinIntervalSec;
        public float HeavyBreathMaxIntervalSec { get; set; } = DefaultHeavyBreathMaxIntervalSec;
        public float HeavyBreathVolumeMin { get; set; } = DefaultHeavyBreathVolumeMin;
        public float HeavyBreathVolumeMax { get; set; } = DefaultHeavyBreathVolumeMax;
        public float ItemUseMidCueMinDurationSec { get; set; } = DefaultItemUseMidCueMinDurationSec;
        public float ItemUseMidCueProgressThreshold { get; set; } = DefaultItemUseMidCueProgressThreshold;
        public float ItemUseCompleteProgressFallback { get; set; } = DefaultItemUseCompleteProgressFallback;
        public float ItemUseVolume { get; set; } = DefaultItemUseVolume;
        public int HeartbeatVariantCount { get; set; } = DefaultHeartbeatVariantCount;
        public int HeavyBreathVariantCount { get; set; } = DefaultHeavyBreathVariantCount;
        public int ItemUseVariantCount { get; set; } = DefaultItemUseVariantCount;

        public static SurvivalFoleyConfig CreateDefault()
        {
            return new SurvivalFoleyConfig();
        }

        public SurvivalFoleyConfig Clone()
        {
            var copy = new SurvivalFoleyConfig
            {
                LowHpThresholdRatio = LowHpThresholdRatio,
                CriticalHpThresholdRatio = CriticalHpThresholdRatio,
                HeartbeatIntervalAtThresholdSec = HeartbeatIntervalAtThresholdSec,
                HeartbeatIntervalAtCriticalSec = HeartbeatIntervalAtCriticalSec,
                HeartbeatVolumeAtThreshold = HeartbeatVolumeAtThreshold,
                HeartbeatVolumeAtCritical = HeartbeatVolumeAtCritical,
                ExhaustedStaminaThresholdRatio = ExhaustedStaminaThresholdRatio,
                ExhaustedStaminaRecoveryRatio = ExhaustedStaminaRecoveryRatio,
                HeavyBreathMinIntervalSec = HeavyBreathMinIntervalSec,
                HeavyBreathMaxIntervalSec = HeavyBreathMaxIntervalSec,
                HeavyBreathVolumeMin = HeavyBreathVolumeMin,
                HeavyBreathVolumeMax = HeavyBreathVolumeMax,
                ItemUseMidCueMinDurationSec = ItemUseMidCueMinDurationSec,
                ItemUseMidCueProgressThreshold = ItemUseMidCueProgressThreshold,
                ItemUseCompleteProgressFallback = ItemUseCompleteProgressFallback,
                ItemUseVolume = ItemUseVolume,
                HeartbeatVariantCount = HeartbeatVariantCount,
                HeavyBreathVariantCount = HeavyBreathVariantCount,
                ItemUseVariantCount = ItemUseVariantCount
            };
            copy.Normalize();
            return copy;
        }

        public void Normalize()
        {
            LowHpThresholdRatio = SimMath.ClampFinite(LowHpThresholdRatio, 0.01f, 1.0f, DefaultLowHpThresholdRatio);
            CriticalHpThresholdRatio = SimMath.ClampFinite(CriticalHpThresholdRatio, 0.0f, LowHpThresholdRatio, DefaultCriticalHpThresholdRatio);
            if (CriticalHpThresholdRatio > LowHpThresholdRatio)
            {
                CriticalHpThresholdRatio = LowHpThresholdRatio;
            }

            HeartbeatIntervalAtThresholdSec = SimMath.ClampFinite(HeartbeatIntervalAtThresholdSec, 0.25f, 5.0f, DefaultHeartbeatIntervalAtThresholdSec);
            HeartbeatIntervalAtCriticalSec = SimMath.ClampFinite(HeartbeatIntervalAtCriticalSec, 0.20f, HeartbeatIntervalAtThresholdSec, DefaultHeartbeatIntervalAtCriticalSec);
            if (HeartbeatIntervalAtCriticalSec > HeartbeatIntervalAtThresholdSec)
            {
                HeartbeatIntervalAtCriticalSec = HeartbeatIntervalAtThresholdSec;
            }

            HeartbeatVolumeAtThreshold = SimMath.ClampFinite(HeartbeatVolumeAtThreshold, 0f, 1f, DefaultHeartbeatVolumeAtThreshold);
            HeartbeatVolumeAtCritical = SimMath.ClampFinite(HeartbeatVolumeAtCritical, HeartbeatVolumeAtThreshold, 1f, DefaultHeartbeatVolumeAtCritical);
            if (HeartbeatVolumeAtCritical < HeartbeatVolumeAtThreshold)
            {
                HeartbeatVolumeAtCritical = HeartbeatVolumeAtThreshold;
            }

            ExhaustedStaminaThresholdRatio = SimMath.ClampFinite(ExhaustedStaminaThresholdRatio, 0f, 1f, DefaultExhaustedStaminaThresholdRatio);
            ExhaustedStaminaRecoveryRatio = SimMath.ClampFinite(ExhaustedStaminaRecoveryRatio, ExhaustedStaminaThresholdRatio, 1f, DefaultExhaustedStaminaRecoveryRatio);
            if (ExhaustedStaminaRecoveryRatio < ExhaustedStaminaThresholdRatio)
            {
                ExhaustedStaminaRecoveryRatio = ExhaustedStaminaThresholdRatio;
            }

            HeavyBreathMinIntervalSec = SimMath.ClampFinite(HeavyBreathMinIntervalSec, 0.5f, 10.0f, DefaultHeavyBreathMinIntervalSec);
            HeavyBreathMaxIntervalSec = SimMath.ClampFinite(HeavyBreathMaxIntervalSec, HeavyBreathMinIntervalSec, 15.0f, DefaultHeavyBreathMaxIntervalSec);
            if (HeavyBreathMaxIntervalSec < HeavyBreathMinIntervalSec)
            {
                HeavyBreathMaxIntervalSec = HeavyBreathMinIntervalSec;
            }

            HeavyBreathVolumeMin = SimMath.ClampFinite(HeavyBreathVolumeMin, 0f, 1f, DefaultHeavyBreathVolumeMin);
            HeavyBreathVolumeMax = SimMath.ClampFinite(HeavyBreathVolumeMax, HeavyBreathVolumeMin, 1f, DefaultHeavyBreathVolumeMax);
            if (HeavyBreathVolumeMax < HeavyBreathVolumeMin)
            {
                HeavyBreathVolumeMax = HeavyBreathVolumeMin;
            }

            ItemUseMidCueMinDurationSec = SimMath.ClampFinite(ItemUseMidCueMinDurationSec, 0.1f, 30.0f, DefaultItemUseMidCueMinDurationSec);
            ItemUseMidCueProgressThreshold = SimMath.ClampFinite(ItemUseMidCueProgressThreshold, 0.05f, 0.95f, DefaultItemUseMidCueProgressThreshold);
            ItemUseCompleteProgressFallback = SimMath.ClampFinite(ItemUseCompleteProgressFallback, 0.50f, 1.0f, DefaultItemUseCompleteProgressFallback);
            ItemUseVolume = SimMath.ClampFinite(ItemUseVolume, 0f, 1f, DefaultItemUseVolume);

            HeartbeatVariantCount = Math.Clamp(HeartbeatVariantCount, 1, 16);
            HeavyBreathVariantCount = Math.Clamp(HeavyBreathVariantCount, 1, 16);
            ItemUseVariantCount = Math.Clamp(ItemUseVariantCount, 1, 16);
        }
    }

    public readonly struct SurvivalFoleyFrameEvents
    {
        public SurvivalFoleyFrameEvents(
            bool playHeartbeat,
            int heartbeatVariantIndex,
            float heartbeatVolume,
            float heartbeatPitch,
            bool playHeavyBreath,
            int heavyBreathVariantIndex,
            float heavyBreathVolume,
            float heavyBreathPitch,
            ItemUseFoleyStage itemUseStage,
            ItemUseFoleyKind itemUseKind,
            int itemUseVariantIndex,
            float itemUseVolume,
            bool stopItemUseAudio)
        {
            PlayHeartbeat = playHeartbeat;
            HeartbeatVariantIndex = heartbeatVariantIndex;
            HeartbeatVolume = heartbeatVolume;
            HeartbeatPitch = heartbeatPitch;
            PlayHeavyBreath = playHeavyBreath;
            HeavyBreathVariantIndex = heavyBreathVariantIndex;
            HeavyBreathVolume = heavyBreathVolume;
            HeavyBreathPitch = heavyBreathPitch;
            ItemUseStage = itemUseStage;
            ItemUseKind = itemUseKind;
            ItemUseVariantIndex = itemUseVariantIndex;
            ItemUseVolume = itemUseVolume;
            StopItemUseAudio = stopItemUseAudio;
        }

        public bool PlayHeartbeat { get; }
        public int HeartbeatVariantIndex { get; }
        public float HeartbeatVolume { get; }
        public float HeartbeatPitch { get; }

        public bool PlayHeavyBreath { get; }
        public int HeavyBreathVariantIndex { get; }
        public float HeavyBreathVolume { get; }
        public float HeavyBreathPitch { get; }

        public ItemUseFoleyStage ItemUseStage { get; }
        public ItemUseFoleyKind ItemUseKind { get; }
        public int ItemUseVariantIndex { get; }
        public float ItemUseVolume { get; }
        public bool StopItemUseAudio { get; }
    }

    /// <summary>
    /// Deterministic director emitting player low-HP heartbeat, exertion heavy breathing,
    /// and multi-stage item-use foley cues with anti-repeat variant selection.
    /// Zero UnityEngine references and zero static mutable/reference fields (UAL0010-UAL0013 safe).
    /// </summary>
    public sealed class SurvivalFoleyDirector
    {
        public const uint DefaultSeed = 0xF01E7A55u;
        private const float TimingEpsilon = 1e-5f;

        private uint _initialSeed;
        private uint _rngState;

        private bool _heartbeatActive;
        private float _heartbeatTimerSec;
        private bool _hasLastHeartbeatVariant;
        private int _lastHeartbeatVariant;

        private bool _sprintExertionActive;
        private bool _heavyBreathActive;
        private float _heavyBreathTimerSec;
        private bool _hasLastHeavyBreathVariant;
        private int _lastHeavyBreathVariant;

        private bool _wasUsingItem;
        private string _activeItemId = string.Empty;
        private ItemUseFoleyKind _activeItemKind = ItemUseFoleyKind.None;
        private float _activeUseDurationSec;
        private float _lastUseProgress01;
        private bool _itemUseMidEmitted;
        private bool _hasLastItemUseVariant;
        private int _lastItemUseVariant;

        public SurvivalFoleyDirector(uint seed = DefaultSeed, SurvivalFoleyConfig config = null)
        {
            Config = config != null ? config.Clone() : SurvivalFoleyConfig.CreateDefault();
            Reset(seed);
        }

        public SurvivalFoleyConfig Config { get; }
        public bool IsStaminaExhausted { get; private set; }
        public bool IsItemUseActive => _wasUsingItem;
        public ItemUseFoleyKind ActiveItemUseKind => _activeItemKind;

        public void Reset()
        {
            Reset(_initialSeed);
        }

        public void Reset(uint seed)
        {
            _initialSeed = seed == 0u ? DefaultSeed : seed;
            _rngState = _initialSeed;

            _heartbeatActive = false;
            _heartbeatTimerSec = 0f;
            _hasLastHeartbeatVariant = false;
            _lastHeartbeatVariant = -1;

            _sprintExertionActive = false;
            IsStaminaExhausted = false;
            _heavyBreathActive = false;
            _heavyBreathTimerSec = 0f;
            _hasLastHeavyBreathVariant = false;
            _lastHeavyBreathVariant = -1;

            ClearItemUseState();
            _hasLastItemUseVariant = false;
            _lastItemUseVariant = -1;
        }

        public void CancelItemUse()
        {
            ClearItemUseState();
        }

        public static ItemUseFoleyKind ResolveItemUseKind(string itemId)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                return ItemUseFoleyKind.None;
            }

            string trimmed = itemId.Trim();
            if (string.Equals(trimmed, "med_bandage", StringComparison.OrdinalIgnoreCase) ||
                ContainsIgnoreCase(trimmed, "bandage"))
            {
                return ItemUseFoleyKind.Bandage;
            }

            if (string.Equals(trimmed, "loot_med_kit", StringComparison.OrdinalIgnoreCase) ||
                ContainsIgnoreCase(trimmed, "med_kit") ||
                ContainsIgnoreCase(trimmed, "medkit"))
            {
                return ItemUseFoleyKind.Medkit;
            }

            if (string.Equals(trimmed, "med_antidote", StringComparison.OrdinalIgnoreCase) ||
                ContainsIgnoreCase(trimmed, "antidote"))
            {
                return ItemUseFoleyKind.Antidote;
            }

            if (string.Equals(trimmed, "loot_canned_food", StringComparison.OrdinalIgnoreCase) ||
                ContainsIgnoreCase(trimmed, "food") ||
                ContainsIgnoreCase(trimmed, "ration"))
            {
                return ItemUseFoleyKind.Food;
            }

            if (string.Equals(trimmed, "loot_water_bottle", StringComparison.OrdinalIgnoreCase) ||
                ContainsIgnoreCase(trimmed, "water") ||
                ContainsIgnoreCase(trimmed, "drink"))
            {
                return ItemUseFoleyKind.Drink;
            }

            return ItemUseFoleyKind.None;
        }

        public SurvivalFoleyFrameEvents Step(
            float deltaSeconds,
            bool isAlive,
            float hpRatio01,
            float moveStaminaRatio01,
            bool isSprinting,
            bool isUsingItem,
            string usingItemId,
            float useDurationSeconds,
            float useProgress01,
            bool itemUseCompletedThisFrame = false)
        {
            float dt = !SimMath.IsFinite(deltaSeconds) || deltaSeconds <= 0f ? 0f : deltaSeconds;
            float hpRatio = SimMath.ClampFinite(hpRatio01, 0f, 1f, 1f);
            float staminaRatio = SimMath.ClampFinite(moveStaminaRatio01, 0f, 1f, 1f);
            float durationSec = SimMath.IsFinite(useDurationSeconds) && useDurationSeconds > 0f ? useDurationSeconds : 0f;
            float progress01 = SimMath.ClampFinite(useProgress01, 0f, 1f, 0f);

            if (!isAlive)
            {
                _heartbeatActive = false;
                _heartbeatTimerSec = 0f;
                _sprintExertionActive = false;
                IsStaminaExhausted = false;
                _heavyBreathActive = false;
                _heavyBreathTimerSec = 0f;

                if (_wasUsingItem)
                {
                    ItemUseFoleyKind cancelledKind = _activeItemKind;
                    ClearItemUseState();
                    return new SurvivalFoleyFrameEvents(
                        playHeartbeat: false,
                        heartbeatVariantIndex: 0,
                        heartbeatVolume: 0f,
                        heartbeatPitch: 1f,
                        playHeavyBreath: false,
                        heavyBreathVariantIndex: 0,
                        heavyBreathVolume: 0f,
                        heavyBreathPitch: 1f,
                        itemUseStage: ItemUseFoleyStage.Cancel,
                        itemUseKind: cancelledKind,
                        itemUseVariantIndex: 0,
                        itemUseVolume: 0f,
                        stopItemUseAudio: true);
                }

                return new SurvivalFoleyFrameEvents(
                    playHeartbeat: false,
                    heartbeatVariantIndex: 0,
                    heartbeatVolume: 0f,
                    heartbeatPitch: 1f,
                    playHeavyBreath: false,
                    heavyBreathVariantIndex: 0,
                    heavyBreathVolume: 0f,
                    heavyBreathPitch: 1f,
                    itemUseStage: ItemUseFoleyStage.None,
                    itemUseKind: ItemUseFoleyKind.None,
                    itemUseVariantIndex: 0,
                    itemUseVolume: 0f,
                    stopItemUseAudio: false);
            }

            float lowHpThreshold = SimMath.ClampFinite(
                Config.LowHpThresholdRatio,
                0.01f,
                1.0f,
                SurvivalFoleyConfig.DefaultLowHpThresholdRatio);
            float criticalHpThreshold = SimMath.ClampFinite(
                Config.CriticalHpThresholdRatio,
                0.0f,
                lowHpThreshold,
                SurvivalFoleyConfig.DefaultCriticalHpThresholdRatio);

            // 1. Heartbeat
            bool playHeartbeat = false;
            int heartbeatVariant = 0;
            float heartbeatVolume = 0f;
            float heartbeatPitch = 1f;
            float hpSeverity = 0f;

            if (hpRatio <= lowHpThreshold)
            {
                float span = lowHpThreshold - criticalHpThreshold;
                hpSeverity = span > TimingEpsilon
                    ? Math.Clamp((lowHpThreshold - hpRatio) / span, 0f, 1f)
                    : 1f;

                float hbIntervalHigh = SimMath.ClampFinite(
                    Config.HeartbeatIntervalAtThresholdSec,
                    0.25f,
                    5.0f,
                    SurvivalFoleyConfig.DefaultHeartbeatIntervalAtThresholdSec);
                float hbIntervalLow = SimMath.ClampFinite(
                    Config.HeartbeatIntervalAtCriticalSec,
                    0.20f,
                    hbIntervalHigh,
                    SurvivalFoleyConfig.DefaultHeartbeatIntervalAtCriticalSec);
                float hbVolLow = SimMath.ClampFinite(
                    Config.HeartbeatVolumeAtThreshold,
                    0f,
                    1f,
                    SurvivalFoleyConfig.DefaultHeartbeatVolumeAtThreshold);
                float hbVolHigh = SimMath.ClampFinite(
                    Config.HeartbeatVolumeAtCritical,
                    hbVolLow,
                    1f,
                    SurvivalFoleyConfig.DefaultHeartbeatVolumeAtCritical);

                float targetInterval = Lerp(hbIntervalHigh, hbIntervalLow, hpSeverity);
                if (!_heartbeatActive)
                {
                    _heartbeatActive = true;
                    _heartbeatTimerSec = 0f;
                }
                else
                {
                    _heartbeatTimerSec = Math.Min(_heartbeatTimerSec, targetInterval);
                    _heartbeatTimerSec -= dt;
                }

                if (_heartbeatTimerSec <= TimingEpsilon)
                {
                    playHeartbeat = true;
                    heartbeatVariant = NextVariantNoRepeat(
                        Config.HeartbeatVariantCount,
                        ref _lastHeartbeatVariant,
                        ref _hasLastHeartbeatVariant);
                    heartbeatVolume = Lerp(hbVolLow, hbVolHigh, hpSeverity);
                    float pitchJitter = NextRange(-0.02f, 0.02f);
                    heartbeatPitch = Math.Clamp(Lerp(0.96f, 1.08f, hpSeverity) + pitchJitter, 0.85f, 1.25f);
                    _heartbeatTimerSec = targetInterval;
                }
            }
            else
            {
                _heartbeatActive = false;
                _heartbeatTimerSec = 0f;
            }

            // 2. Sprint exertion hysteresis & heavy breathing
            float exhaustedThreshold = SimMath.ClampFinite(
                Config.ExhaustedStaminaThresholdRatio,
                0f,
                1f,
                SurvivalFoleyConfig.DefaultExhaustedStaminaThresholdRatio);
            float recoveryThreshold = SimMath.ClampFinite(
                Config.ExhaustedStaminaRecoveryRatio,
                exhaustedThreshold,
                1f,
                SurvivalFoleyConfig.DefaultExhaustedStaminaRecoveryRatio);

            if (isSprinting)
            {
                _sprintExertionActive = true;
            }

            if (_sprintExertionActive && staminaRatio < exhaustedThreshold)
            {
                IsStaminaExhausted = true;
            }

            if (staminaRatio >= recoveryThreshold)
            {
                IsStaminaExhausted = false;
                if (!isSprinting)
                {
                    _sprintExertionActive = false;
                }
            }

            bool playHeavyBreath = false;
            int heavyBreathVariant = 0;
            float heavyBreathVolume = 0f;
            float heavyBreathPitch = 1f;

            if (hpRatio <= lowHpThreshold || IsStaminaExhausted)
            {
                float breathMinInterval = SimMath.ClampFinite(
                    Config.HeavyBreathMinIntervalSec,
                    0.5f,
                    10.0f,
                    SurvivalFoleyConfig.DefaultHeavyBreathMinIntervalSec);
                float breathMaxInterval = SimMath.ClampFinite(
                    Config.HeavyBreathMaxIntervalSec,
                    breathMinInterval,
                    15.0f,
                    SurvivalFoleyConfig.DefaultHeavyBreathMaxIntervalSec);
                float breathVolMin = SimMath.ClampFinite(
                    Config.HeavyBreathVolumeMin,
                    0f,
                    1f,
                    SurvivalFoleyConfig.DefaultHeavyBreathVolumeMin);
                float breathVolMax = SimMath.ClampFinite(
                    Config.HeavyBreathVolumeMax,
                    breathVolMin,
                    1f,
                    SurvivalFoleyConfig.DefaultHeavyBreathVolumeMax);

                float staminaSeverity = IsStaminaExhausted
                    ? Math.Clamp((recoveryThreshold - staminaRatio) / Math.Max(recoveryThreshold, TimingEpsilon), 0f, 1f)
                    : 0f;
                float combinedSeverity = Math.Max(hpSeverity, staminaSeverity);

                if (!_heavyBreathActive)
                {
                    _heavyBreathActive = true;
                    _heavyBreathTimerSec = 0f;
                }
                else
                {
                    _heavyBreathTimerSec -= dt;
                }

                if (_heavyBreathTimerSec <= TimingEpsilon)
                {
                    playHeavyBreath = true;
                    heavyBreathVariant = NextVariantNoRepeat(
                        Config.HeavyBreathVariantCount,
                        ref _lastHeavyBreathVariant,
                        ref _hasLastHeavyBreathVariant);
                    heavyBreathVolume = Lerp(breathVolMin, breathVolMax, combinedSeverity);
                    heavyBreathPitch = NextRange(0.95f, 1.05f);
                    _heavyBreathTimerSec = NextRange(breathMinInterval, breathMaxInterval);
                }
            }
            else
            {
                _heavyBreathActive = false;
                _heavyBreathTimerSec = 0f;
            }

            // 3. Item-use foley state transitions
            ItemUseFoleyStage itemStage = ItemUseFoleyStage.None;
            ItemUseFoleyKind itemKind = ItemUseFoleyKind.None;
            int itemVariant = 0;
            float itemVolume = 0f;
            bool stopItemAudio = false;

            string normalizedId = (usingItemId ?? string.Empty).Trim();
            float configuredItemVolume = SimMath.ClampFinite(
                Config.ItemUseVolume,
                0f,
                1f,
                SurvivalFoleyConfig.DefaultItemUseVolume);
            float midMinDuration = SimMath.ClampFinite(
                Config.ItemUseMidCueMinDurationSec,
                0.1f,
                30.0f,
                SurvivalFoleyConfig.DefaultItemUseMidCueMinDurationSec);
            float midProgressThreshold = SimMath.ClampFinite(
                Config.ItemUseMidCueProgressThreshold,
                0.05f,
                0.95f,
                SurvivalFoleyConfig.DefaultItemUseMidCueProgressThreshold);
            float completeFallback = SimMath.ClampFinite(
                Config.ItemUseCompleteProgressFallback,
                0.50f,
                1.0f,
                SurvivalFoleyConfig.DefaultItemUseCompleteProgressFallback);

            if (!_wasUsingItem && isUsingItem)
            {
                StartItemUse(normalizedId, durationSec, progress01);
                itemStage = ItemUseFoleyStage.Start;
                itemKind = _activeItemKind;
                itemVariant = NextVariantNoRepeat(
                    Config.ItemUseVariantCount,
                    ref _lastItemUseVariant,
                    ref _hasLastItemUseVariant);
                itemVolume = configuredItemVolume;
            }
            else if (_wasUsingItem && isUsingItem)
            {
                if (!string.Equals(_activeItemId, normalizedId, StringComparison.OrdinalIgnoreCase))
                {
                    StartItemUse(normalizedId, durationSec, progress01);
                    itemStage = ItemUseFoleyStage.Start;
                    itemKind = _activeItemKind;
                    itemVariant = NextVariantNoRepeat(
                        Config.ItemUseVariantCount,
                        ref _lastItemUseVariant,
                        ref _hasLastItemUseVariant);
                    itemVolume = configuredItemVolume;
                    stopItemAudio = true;
                }
                else
                {
                    if (durationSec > _activeUseDurationSec)
                    {
                        _activeUseDurationSec = durationSec;
                    }

                    if (progress01 > _lastUseProgress01)
                    {
                        _lastUseProgress01 = progress01;
                    }

                    if (!_itemUseMidEmitted &&
                        _activeUseDurationSec >= midMinDuration &&
                        progress01 >= midProgressThreshold)
                    {
                        _itemUseMidEmitted = true;
                        itemStage = ItemUseFoleyStage.Mid;
                        itemKind = _activeItemKind;
                        itemVariant = NextVariantNoRepeat(
                            Config.ItemUseVariantCount,
                            ref _lastItemUseVariant,
                            ref _hasLastItemUseVariant);
                        itemVolume = configuredItemVolume;
                    }
                }
            }
            else if (_wasUsingItem && !isUsingItem)
            {
                bool completed = itemUseCompletedThisFrame || _lastUseProgress01 >= completeFallback;
                itemKind = _activeItemKind;
                ClearItemUseState();

                if (completed)
                {
                    itemStage = ItemUseFoleyStage.Complete;
                    itemVariant = NextVariantNoRepeat(
                        Config.ItemUseVariantCount,
                        ref _lastItemUseVariant,
                        ref _hasLastItemUseVariant);
                    itemVolume = configuredItemVolume;
                }
                else
                {
                    itemStage = ItemUseFoleyStage.Cancel;
                    itemVariant = 0;
                    itemVolume = 0f;
                    stopItemAudio = true;
                }
            }

            return new SurvivalFoleyFrameEvents(
                playHeartbeat: playHeartbeat,
                heartbeatVariantIndex: heartbeatVariant,
                heartbeatVolume: heartbeatVolume,
                heartbeatPitch: heartbeatPitch,
                playHeavyBreath: playHeavyBreath,
                heavyBreathVariantIndex: heavyBreathVariant,
                heavyBreathVolume: heavyBreathVolume,
                heavyBreathPitch: heavyBreathPitch,
                itemUseStage: itemStage,
                itemUseKind: itemKind,
                itemUseVariantIndex: itemVariant,
                itemUseVolume: itemVolume,
                stopItemUseAudio: stopItemAudio);
        }

        private void StartItemUse(string normalizedId, float durationSec, float progress01)
        {
            _wasUsingItem = true;
            _activeItemId = normalizedId;
            _activeItemKind = ResolveItemUseKind(normalizedId);
            _activeUseDurationSec = durationSec;
            _lastUseProgress01 = progress01;
            _itemUseMidEmitted = false;
        }

        private void ClearItemUseState()
        {
            _wasUsingItem = false;
            _activeItemId = string.Empty;
            _activeItemKind = ItemUseFoleyKind.None;
            _activeUseDurationSec = 0f;
            _lastUseProgress01 = 0f;
            _itemUseMidEmitted = false;
        }

        private int NextVariantNoRepeat(int rawVariantCount, ref int lastVariant, ref bool hasLast)
        {
            int count = Math.Clamp(rawVariantCount, 1, 16);
            if (count <= 1)
            {
                lastVariant = 0;
                hasLast = true;
                return 0;
            }

            int pick;
            if (hasLast && lastVariant >= 0 && lastVariant < count)
            {
                int draw = (int)(DeterministicRng.NextUInt(ref _rngState) % (uint)(count - 1));
                pick = draw >= lastVariant ? draw + 1 : draw;
            }
            else
            {
                pick = (int)(DeterministicRng.NextUInt(ref _rngState) % (uint)count);
            }

            lastVariant = pick;
            hasLast = true;
            return pick;
        }

        private float NextRange(float min, float max)
        {
            if (max <= min)
            {
                return min;
            }

            double u = DeterministicRng.NextUnitDouble(ref _rngState);
            return min + (float)((max - min) * u);
        }

        private static float Lerp(float a, float b, float t)
        {
            return a + ((b - a) * Math.Clamp(t, 0f, 1f));
        }

        private static bool ContainsIgnoreCase(string haystack, string needle)
        {
            return haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
