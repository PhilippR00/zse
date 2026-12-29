using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace ZSE.Core.Simulation
{
    public enum EnemyAiLodTier
    {
        Near = 0,
        Mid = 1,
        Far = 2
    }

    /// <summary>
    /// Serializable JSON DTO for living_world.json.
    /// Field names are strictly case-sensitive to match UnityEngine.JsonUtility and System.Text.Json.
    /// Zero static reference fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    [Serializable]
    public sealed class LivingWorldConfigData
    {
        public bool enabled = true;

        public int targetActiveZombiesMin = 65;
        public int targetActiveZombiesMax = 80;
        public int hardActiveZombieCap = 84;

        public float roamRadiusMeters = 125.0f;
        public float roamMinStepMeters = 14.0f;
        public float roamMaxStepMeters = 34.0f;
        public float roamMinPauseSeconds = 3.0f;
        public float roamMaxPauseSeconds = 9.0f;
        public float herdingRadiusMeters = 16.0f;

        public int outdoorTargetActiveCount = 26;
        public float outdoorSpawnMinDistanceMeters = 36.0f;
        public float outdoorSpawnMaxDistanceMeters = 138.0f;
        public float outdoorRecycleDistanceMeters = 158.0f;
        public float outdoorWalkerRatio = 0.68f;
        public float outdoorEvalIntervalSeconds = 2.5f;
        public int outdoorMaxSpawnsPerTick = 4;

        public int wanderingHordeCount = 4;
        public int wanderingHordeMinSize = 10;
        public int wanderingHordeMaxSize = 16;
        public float wanderingHordeWalkerRatio = 0.72f;
        public float wanderingHordeSpeedMps = 1.15f;
        public float wanderingHordeActivateRadiusMeters = 155.0f;
        public float wanderingHordeDeactivateRadiusMeters = 180.0f;
        public float wanderingHordeMemberSpreadMeters = 8.5f;

        public float residentialOccupancyRate = 0.62f;
        public int residentialMinZombies = 1;
        public int residentialMaxZombies = 3;
        public float residentialWalkerRatio = 0.72f;

        public float poiDensityMultiplier = 2.2f;
        public int poiMaxCapPerBuilding = 14;

        public int quietExfilGuardMin = 10;
        public int quietExfilGuardMax = 15;
        public float quietExfilGuardMinRadiusMeters = 16.0f;
        public float quietExfilGuardMaxRadiusMeters = 58.0f;
        public float quietExfilWalkerRatio = 0.72f;

        public int loudExfilGuardMin = 12;
        public int loudExfilGuardMax = 18;
        public float loudExfilGuardMinRadiusMeters = 16.0f;
        public float loudExfilGuardMaxRadiusMeters = 62.0f;
        public float loudExfilWalkerRatio = 0.65f;

        public double[] loudExfilSurgeWaveTimestamps = new double[] { 2.0, 8.0, 14.0 };
        public int loudExfilSurgeMinSize = 5;
        public int loudExfilSurgeMaxSize = 8;
        public float loudExfilSurgeWalkerRatio = 0.55f;
        public float loudExfilSurgeMinDistanceMeters = 38.0f;
        public float loudExfilSurgeMaxDistanceMeters = 68.0f;

        public float nightDensityMultiplier = 1.25f;
        public float nightRunnerRatioBonus = 0.10f;

        public float aiLodNearMaxMeters = 55.0f;
        public float aiLodMidMaxMeters = 125.0f;
        public float aiLodMidTickIntervalSeconds = 0.25f;
        public float aiLodFarTickIntervalSeconds = 0.55f;

        public bool specialArchetypesEnabled = true;
        public float outdoorSpecialShare = 0.22f;
        public float wanderingHordeSpecialShare = 0.24f;
        public float residentialCrawlerShare = 0.28f;
        public float poiSpecialShare = 0.28f;
        public float exfilGuardRiotShare = 0.22f;
        public float exfilGuardHowlerShare = 0.12f;
        public float loudExfilSurgeSpecialShare = 0.30f;
        public List<string> allowedZombieArchetypes = new List<string>();
        public bool raiderOutpostEnabled = true;
        public float raiderOutpostMinPlayerSpawnDistanceMeters = 90.0f;
        public float raiderOutpostMinExfilDistanceMeters = 75.0f;
        public float raiderOutpostMinMainPoiDistanceMeters = 35.0f;
        public int raiderOutpostCandidatePoolMin = 3;
        public int raiderOutpostCandidatePoolMax = 5;
        public float raiderTripwireNoiseRadiusMeters = 45.0f;
        public int raiderRoamingSquadCountMin = 0;
        public int raiderRoamingSquadCountMax = 0;
        public int raiderMaxSpotLights = 5;
    }

    /// <summary>
    /// Immutable validated runtime configuration for the Phase-1 Living-World-Director.
    /// Zero static reference fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public sealed class LivingWorldConfig
    {
        private readonly ReadOnlyCollection<double> _loudExfilSurgeWaveTimestamps;

        public bool Enabled { get; }

        public int TargetActiveZombiesMin { get; }
        public int TargetActiveZombiesMax { get; }
        public int HardActiveZombieCap { get; }

        public float RoamRadiusMeters { get; }
        public float RoamMinStepMeters { get; }
        public float RoamMaxStepMeters { get; }
        public float RoamMinPauseSeconds { get; }
        public float RoamMaxPauseSeconds { get; }
        public float HerdingRadiusMeters { get; }

        public int OutdoorTargetActiveCount { get; }
        public float OutdoorSpawnMinDistanceMeters { get; }
        public float OutdoorSpawnMaxDistanceMeters { get; }
        public float OutdoorRecycleDistanceMeters { get; }
        public float OutdoorWalkerRatio { get; }
        public float OutdoorEvalIntervalSeconds { get; }
        public int OutdoorMaxSpawnsPerTick { get; }

        public int WanderingHordeCount { get; }
        public int WanderingHordeMinSize { get; }
        public int WanderingHordeMaxSize { get; }
        public float WanderingHordeWalkerRatio { get; }
        public float WanderingHordeSpeedMps { get; }
        public float WanderingHordeActivateRadiusMeters { get; }
        public float WanderingHordeDeactivateRadiusMeters { get; }
        public float WanderingHordeMemberSpreadMeters { get; }

        public float ResidentialOccupancyRate { get; }
        public int ResidentialMinZombies { get; }
        public int ResidentialMaxZombies { get; }
        public float ResidentialWalkerRatio { get; }

        public float PoiDensityMultiplier { get; }
        public int PoiMaxCapPerBuilding { get; }

        public int QuietExfilGuardMin { get; }
        public int QuietExfilGuardMax { get; }
        public float QuietExfilGuardMinRadiusMeters { get; }
        public float QuietExfilGuardMaxRadiusMeters { get; }
        public float QuietExfilWalkerRatio { get; }

        public int LoudExfilGuardMin { get; }
        public int LoudExfilGuardMax { get; }
        public float LoudExfilGuardMinRadiusMeters { get; }
        public float LoudExfilGuardMaxRadiusMeters { get; }
        public float LoudExfilWalkerRatio { get; }

        public IReadOnlyList<double> LoudExfilSurgeWaveTimestamps => _loudExfilSurgeWaveTimestamps;
        public int LoudExfilSurgeMinSize { get; }
        public int LoudExfilSurgeMaxSize { get; }
        public float LoudExfilSurgeWalkerRatio { get; }
        public float LoudExfilSurgeMinDistanceMeters { get; }
        public float LoudExfilSurgeMaxDistanceMeters { get; }

        public float NightDensityMultiplier { get; }
        public float NightRunnerRatioBonus { get; }

        public float AiLodNearMaxMeters { get; }
        public float AiLodMidMaxMeters { get; }
        public float AiLodMidTickIntervalSeconds { get; }
        public float AiLodFarTickIntervalSeconds { get; }

        public bool SpecialArchetypesEnabled { get; }
        public float OutdoorSpecialShare { get; }
        public float WanderingHordeSpecialShare { get; }
        public float ResidentialCrawlerShare { get; }
        public float PoiSpecialShare { get; }
        public float ExfilGuardRiotShare { get; }
        public float ExfilGuardHowlerShare { get; }
        public float LoudExfilSurgeSpecialShare { get; }
        public EnemyArchetypeMask AllowedArchetypesMask { get; }
        public bool RaiderOutpostEnabled { get; }
        public float RaiderOutpostMinPlayerSpawnDistanceMeters { get; }
        public float RaiderOutpostMinExfilDistanceMeters { get; }
        public float RaiderOutpostMinMainPoiDistanceMeters { get; }
        public int RaiderOutpostCandidatePoolMin { get; }
        public int RaiderOutpostCandidatePoolMax { get; }
        public float RaiderTripwireNoiseRadiusMeters { get; }
        public int RaiderRoamingSquadCountMin { get; }
        public int RaiderRoamingSquadCountMax { get; }
        public int RaiderMaxSpotLights { get; }

        private LivingWorldConfig(LivingWorldConfigData data)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            Enabled = data.enabled;

            TargetActiveZombiesMin = Math.Max(0, data.targetActiveZombiesMin);
            TargetActiveZombiesMax = Math.Max(TargetActiveZombiesMin, data.targetActiveZombiesMax);
            HardActiveZombieCap = Math.Max(TargetActiveZombiesMax, data.hardActiveZombieCap);

            RoamRadiusMeters = SimMath.ClampFinite(data.roamRadiusMeters, 10f, 300f, 125.0f);
            RoamMinStepMeters = SimMath.ClampFinite(data.roamMinStepMeters, 1f, RoamRadiusMeters, 14.0f);
            RoamMaxStepMeters = SimMath.ClampFinite(data.roamMaxStepMeters, RoamMinStepMeters, RoamRadiusMeters, 34.0f);
            RoamMinPauseSeconds = SimMath.ClampFinite(data.roamMinPauseSeconds, 0f, 60f, 3.0f);
            RoamMaxPauseSeconds = SimMath.ClampFinite(data.roamMaxPauseSeconds, RoamMinPauseSeconds, 120f, 9.0f);
            HerdingRadiusMeters = SimMath.ClampFinite(data.herdingRadiusMeters, 0f, 80f, 16.0f);

            OutdoorTargetActiveCount = Math.Clamp(data.outdoorTargetActiveCount, 0, HardActiveZombieCap);
            OutdoorSpawnMinDistanceMeters = SimMath.ClampFinite(data.outdoorSpawnMinDistanceMeters, 10f, 300f, 36.0f);
            OutdoorSpawnMaxDistanceMeters = SimMath.ClampFinite(data.outdoorSpawnMaxDistanceMeters, OutdoorSpawnMinDistanceMeters + 1f, 400f, 138.0f);
            OutdoorRecycleDistanceMeters = SimMath.ClampFinite(data.outdoorRecycleDistanceMeters, OutdoorSpawnMaxDistanceMeters + 1f, 500f, 158.0f);
            OutdoorWalkerRatio = SimMath.ClampFinite(data.outdoorWalkerRatio, 0f, 1f, 0.68f);
            OutdoorEvalIntervalSeconds = SimMath.ClampFinite(data.outdoorEvalIntervalSeconds, 0.25f, 30f, 2.5f);
            OutdoorMaxSpawnsPerTick = Math.Max(0, data.outdoorMaxSpawnsPerTick);

            WanderingHordeCount = Math.Clamp(data.wanderingHordeCount, 0, 16);
            WanderingHordeMinSize = Math.Max(1, data.wanderingHordeMinSize);
            WanderingHordeMaxSize = Math.Max(WanderingHordeMinSize, data.wanderingHordeMaxSize);
            WanderingHordeWalkerRatio = SimMath.ClampFinite(data.wanderingHordeWalkerRatio, 0f, 1f, 0.72f);
            WanderingHordeSpeedMps = SimMath.ClampFinite(data.wanderingHordeSpeedMps, 0.2f, 6.0f, 1.15f);
            WanderingHordeActivateRadiusMeters = SimMath.ClampFinite(data.wanderingHordeActivateRadiusMeters, 20f, 400f, 155.0f);
            WanderingHordeDeactivateRadiusMeters = SimMath.ClampFinite(
                data.wanderingHordeDeactivateRadiusMeters,
                WanderingHordeActivateRadiusMeters + 5f,
                500f,
                180.0f);
            WanderingHordeMemberSpreadMeters = SimMath.ClampFinite(data.wanderingHordeMemberSpreadMeters, 1.5f, 30f, 8.5f);

            ResidentialOccupancyRate = SimMath.ClampFinite(data.residentialOccupancyRate, 0f, 1f, 0.62f);
            ResidentialMinZombies = Math.Max(0, data.residentialMinZombies);
            ResidentialMaxZombies = Math.Max(ResidentialMinZombies, data.residentialMaxZombies);
            ResidentialWalkerRatio = SimMath.ClampFinite(data.residentialWalkerRatio, 0f, 1f, 0.72f);

            PoiDensityMultiplier = SimMath.ClampFinite(data.poiDensityMultiplier, 0.5f, 10f, 2.2f);
            PoiMaxCapPerBuilding = Math.Max(1, data.poiMaxCapPerBuilding);

            QuietExfilGuardMin = Math.Max(0, data.quietExfilGuardMin);
            QuietExfilGuardMax = Math.Max(QuietExfilGuardMin, data.quietExfilGuardMax);
            QuietExfilGuardMinRadiusMeters = SimMath.ClampFinite(data.quietExfilGuardMinRadiusMeters, 4f, 150f, 16.0f);
            QuietExfilGuardMaxRadiusMeters = SimMath.ClampFinite(data.quietExfilGuardMaxRadiusMeters, QuietExfilGuardMinRadiusMeters + 1f, 200f, 58.0f);
            QuietExfilWalkerRatio = SimMath.ClampFinite(data.quietExfilWalkerRatio, 0f, 1f, 0.72f);

            LoudExfilGuardMin = Math.Max(0, data.loudExfilGuardMin);
            LoudExfilGuardMax = Math.Max(LoudExfilGuardMin, data.loudExfilGuardMax);
            LoudExfilGuardMinRadiusMeters = SimMath.ClampFinite(data.loudExfilGuardMinRadiusMeters, 4f, 150f, 16.0f);
            LoudExfilGuardMaxRadiusMeters = SimMath.ClampFinite(data.loudExfilGuardMaxRadiusMeters, LoudExfilGuardMinRadiusMeters + 1f, 200f, 62.0f);
            LoudExfilWalkerRatio = SimMath.ClampFinite(data.loudExfilWalkerRatio, 0f, 1f, 0.65f);

            _loudExfilSurgeWaveTimestamps = NormalizeWaveTimestamps(data.loudExfilSurgeWaveTimestamps);
            LoudExfilSurgeMinSize = Math.Max(0, data.loudExfilSurgeMinSize);
            LoudExfilSurgeMaxSize = Math.Max(LoudExfilSurgeMinSize, data.loudExfilSurgeMaxSize);
            LoudExfilSurgeWalkerRatio = SimMath.ClampFinite(data.loudExfilSurgeWalkerRatio, 0f, 1f, 0.55f);
            LoudExfilSurgeMinDistanceMeters = SimMath.ClampFinite(data.loudExfilSurgeMinDistanceMeters, 10f, 200f, 38.0f);
            LoudExfilSurgeMaxDistanceMeters = SimMath.ClampFinite(data.loudExfilSurgeMaxDistanceMeters, LoudExfilSurgeMinDistanceMeters + 1f, 250f, 68.0f);

            NightDensityMultiplier = SimMath.ClampFinite(data.nightDensityMultiplier, 0.5f, 3.0f, 1.25f);
            NightRunnerRatioBonus = SimMath.ClampFinite(data.nightRunnerRatioBonus, 0f, 0.5f, 0.10f);

            AiLodNearMaxMeters = SimMath.ClampFinite(data.aiLodNearMaxMeters, 5f, 300f, 55.0f);
            AiLodMidMaxMeters = SimMath.ClampFinite(data.aiLodMidMaxMeters, AiLodNearMaxMeters + 1f, 400f, 125.0f);
            AiLodMidTickIntervalSeconds = SimMath.ClampFinite(data.aiLodMidTickIntervalSeconds, 0f, 5f, 0.25f);
            AiLodFarTickIntervalSeconds = SimMath.ClampFinite(data.aiLodFarTickIntervalSeconds, AiLodMidTickIntervalSeconds, 10f, 0.55f);

            SpecialArchetypesEnabled = data.specialArchetypesEnabled;
            OutdoorSpecialShare = SimMath.ClampFinite(data.outdoorSpecialShare, 0f, 0.85f, 0.22f);
            WanderingHordeSpecialShare = SimMath.ClampFinite(data.wanderingHordeSpecialShare, 0f, 0.85f, 0.24f);
            ResidentialCrawlerShare = SimMath.ClampFinite(data.residentialCrawlerShare, 0f, 0.85f, 0.28f);
            PoiSpecialShare = SimMath.ClampFinite(data.poiSpecialShare, 0f, 0.85f, 0.28f);
            ExfilGuardRiotShare = SimMath.ClampFinite(data.exfilGuardRiotShare, 0f, 0.75f, 0.22f);
            ExfilGuardHowlerShare = SimMath.ClampFinite(data.exfilGuardHowlerShare, 0f, 0.75f, 0.12f);
            LoudExfilSurgeSpecialShare = SimMath.ClampFinite(data.loudExfilSurgeSpecialShare, 0f, 0.85f, 0.30f);
            AllowedArchetypesMask = EnemyArchetypeMaskHelper.FromNames(data.allowedZombieArchetypes);
            RaiderOutpostEnabled = data.raiderOutpostEnabled;
            RaiderOutpostMinPlayerSpawnDistanceMeters = SimMath.ClampFinite(data.raiderOutpostMinPlayerSpawnDistanceMeters, 10f, 300f, 90.0f);
            RaiderOutpostMinExfilDistanceMeters = SimMath.ClampFinite(data.raiderOutpostMinExfilDistanceMeters, 10f, 300f, 75.0f);
            RaiderOutpostMinMainPoiDistanceMeters = SimMath.ClampFinite(data.raiderOutpostMinMainPoiDistanceMeters, 5f, 200f, 35.0f);
            RaiderOutpostCandidatePoolMin = Math.Clamp(data.raiderOutpostCandidatePoolMin, 1, 10);
            RaiderOutpostCandidatePoolMax = Math.Clamp(data.raiderOutpostCandidatePoolMax, RaiderOutpostCandidatePoolMin, 16);
            RaiderTripwireNoiseRadiusMeters = SimMath.ClampFinite(data.raiderTripwireNoiseRadiusMeters, 10f, 120f, 45.0f);
            // Issue #124: Raiders spawn exclusively inside Raider Outposts (never as random roaming squads on the map).
            RaiderRoamingSquadCountMin = 0;
            RaiderRoamingSquadCountMax = 0;
            RaiderMaxSpotLights = Math.Clamp(data.raiderMaxSpotLights, 0, 12);
        }

        private LivingWorldConfig(LivingWorldConfig source, EnemyArchetypeMask allowedArchetypesMask)
        {
            Enabled = source.Enabled;

            TargetActiveZombiesMin = source.TargetActiveZombiesMin;
            TargetActiveZombiesMax = source.TargetActiveZombiesMax;
            HardActiveZombieCap = source.HardActiveZombieCap;

            RoamRadiusMeters = source.RoamRadiusMeters;
            RoamMinStepMeters = source.RoamMinStepMeters;
            RoamMaxStepMeters = source.RoamMaxStepMeters;
            RoamMinPauseSeconds = source.RoamMinPauseSeconds;
            RoamMaxPauseSeconds = source.RoamMaxPauseSeconds;
            HerdingRadiusMeters = source.HerdingRadiusMeters;

            OutdoorTargetActiveCount = source.OutdoorTargetActiveCount;
            OutdoorSpawnMinDistanceMeters = source.OutdoorSpawnMinDistanceMeters;
            OutdoorSpawnMaxDistanceMeters = source.OutdoorSpawnMaxDistanceMeters;
            OutdoorRecycleDistanceMeters = source.OutdoorRecycleDistanceMeters;
            OutdoorWalkerRatio = source.OutdoorWalkerRatio;
            OutdoorEvalIntervalSeconds = source.OutdoorEvalIntervalSeconds;
            OutdoorMaxSpawnsPerTick = source.OutdoorMaxSpawnsPerTick;

            WanderingHordeCount = source.WanderingHordeCount;
            WanderingHordeMinSize = source.WanderingHordeMinSize;
            WanderingHordeMaxSize = source.WanderingHordeMaxSize;
            WanderingHordeWalkerRatio = source.WanderingHordeWalkerRatio;
            WanderingHordeSpeedMps = source.WanderingHordeSpeedMps;
            WanderingHordeActivateRadiusMeters = source.WanderingHordeActivateRadiusMeters;
            WanderingHordeDeactivateRadiusMeters = source.WanderingHordeDeactivateRadiusMeters;
            WanderingHordeMemberSpreadMeters = source.WanderingHordeMemberSpreadMeters;

            ResidentialOccupancyRate = source.ResidentialOccupancyRate;
            ResidentialMinZombies = source.ResidentialMinZombies;
            ResidentialMaxZombies = source.ResidentialMaxZombies;
            ResidentialWalkerRatio = source.ResidentialWalkerRatio;

            PoiDensityMultiplier = source.PoiDensityMultiplier;
            PoiMaxCapPerBuilding = source.PoiMaxCapPerBuilding;

            QuietExfilGuardMin = source.QuietExfilGuardMin;
            QuietExfilGuardMax = source.QuietExfilGuardMax;
            QuietExfilGuardMinRadiusMeters = source.QuietExfilGuardMinRadiusMeters;
            QuietExfilGuardMaxRadiusMeters = source.QuietExfilGuardMaxRadiusMeters;
            QuietExfilWalkerRatio = source.QuietExfilWalkerRatio;

            LoudExfilGuardMin = source.LoudExfilGuardMin;
            LoudExfilGuardMax = source.LoudExfilGuardMax;
            LoudExfilGuardMinRadiusMeters = source.LoudExfilGuardMinRadiusMeters;
            LoudExfilGuardMaxRadiusMeters = source.LoudExfilGuardMaxRadiusMeters;
            LoudExfilWalkerRatio = source.LoudExfilWalkerRatio;

            _loudExfilSurgeWaveTimestamps = source._loudExfilSurgeWaveTimestamps;
            LoudExfilSurgeMinSize = source.LoudExfilSurgeMinSize;
            LoudExfilSurgeMaxSize = source.LoudExfilSurgeMaxSize;
            LoudExfilSurgeWalkerRatio = source.LoudExfilSurgeWalkerRatio;
            LoudExfilSurgeMinDistanceMeters = source.LoudExfilSurgeMinDistanceMeters;
            LoudExfilSurgeMaxDistanceMeters = source.LoudExfilSurgeMaxDistanceMeters;

            NightDensityMultiplier = source.NightDensityMultiplier;
            NightRunnerRatioBonus = source.NightRunnerRatioBonus;

            AiLodNearMaxMeters = source.AiLodNearMaxMeters;
            AiLodMidMaxMeters = source.AiLodMidMaxMeters;
            AiLodMidTickIntervalSeconds = source.AiLodMidTickIntervalSeconds;
            AiLodFarTickIntervalSeconds = source.AiLodFarTickIntervalSeconds;

            SpecialArchetypesEnabled = source.SpecialArchetypesEnabled;
            OutdoorSpecialShare = source.OutdoorSpecialShare;
            WanderingHordeSpecialShare = source.WanderingHordeSpecialShare;
            ResidentialCrawlerShare = source.ResidentialCrawlerShare;
            PoiSpecialShare = source.PoiSpecialShare;
            ExfilGuardRiotShare = source.ExfilGuardRiotShare;
            ExfilGuardHowlerShare = source.ExfilGuardHowlerShare;
            LoudExfilSurgeSpecialShare = source.LoudExfilSurgeSpecialShare;
            AllowedArchetypesMask = EnemyArchetypeMaskHelper.Sanitize(allowedArchetypesMask);
            RaiderOutpostEnabled = source.RaiderOutpostEnabled;
            RaiderOutpostMinPlayerSpawnDistanceMeters = source.RaiderOutpostMinPlayerSpawnDistanceMeters;
            RaiderOutpostMinExfilDistanceMeters = source.RaiderOutpostMinExfilDistanceMeters;
            RaiderOutpostMinMainPoiDistanceMeters = source.RaiderOutpostMinMainPoiDistanceMeters;
            RaiderOutpostCandidatePoolMin = source.RaiderOutpostCandidatePoolMin;
            RaiderOutpostCandidatePoolMax = source.RaiderOutpostCandidatePoolMax;
            RaiderTripwireNoiseRadiusMeters = source.RaiderTripwireNoiseRadiusMeters;
            RaiderRoamingSquadCountMin = source.RaiderRoamingSquadCountMin;
            RaiderRoamingSquadCountMax = source.RaiderRoamingSquadCountMax;
            RaiderMaxSpotLights = source.RaiderMaxSpotLights;
        }

        public static LivingWorldConfig FromData(LivingWorldConfigData data) => new LivingWorldConfig(data);

        public static LivingWorldConfig Default() => new LivingWorldConfig(new LivingWorldConfigData());

        public bool IsArchetypeAllowed(EnemyArchetype archetype) => AllowedArchetypesMask.Contains(archetype);

        public LivingWorldConfig WithAllowedArchetypes(EnemyArchetypeMask allowedArchetypesMask)
        {
            return new LivingWorldConfig(this, allowedArchetypesMask);
        }

        public float GetEffectiveWalkerRatio(float baseWalkerRatio, bool isNight)
        {
            float clampedBase = SimMath.ClampFinite(baseWalkerRatio, 0f, 1f, 0.7f);
            return isNight ? Math.Clamp(clampedBase - NightRunnerRatioBonus, 0f, 1f) : clampedBase;
        }

        private static ReadOnlyCollection<double> NormalizeWaveTimestamps(double[] raw)
        {
            if (raw == null)
            {
                return Array.AsReadOnly(new double[] { 2.0, 8.0, 14.0 });
            }

            var cleaned = new List<double>(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                double t = raw[i];
                if (SimMath.IsFinite(t) && t >= 0.0)
                {
                    cleaned.Add(t);
                }
            }

            cleaned.Sort();
            return cleaned.AsReadOnly();
        }
    }

    public readonly struct LivingWorldSpawnSpec
    {
        public EnemyArchetype Archetype { get; }
        public SimVector3 Position { get; }
        public float YawDegrees { get; }
        public float RoamRadiusMeters { get; }

        public LivingWorldSpawnSpec(
            EnemyArchetype archetype,
            SimVector3 position,
            float yawDegrees,
            float roamRadiusMeters)
        {
            Archetype = archetype;
            Position = position;
            YawDegrees = NormalizeYawDegrees(yawDegrees);
            RoamRadiusMeters = SimMath.IsFinite(roamRadiusMeters) && roamRadiusMeters > 0f ? roamRadiusMeters : 0f;
        }

        private static float NormalizeYawDegrees(float yaw)
        {
            if (!SimMath.IsFinite(yaw))
            {
                return 0f;
            }

            float normalized = yaw % 360f;
            return normalized < 0f ? normalized + 360f : normalized;
        }
    }

    /// <summary>
    /// Deterministic 3-tier AI LOD classifier for living-world zombies (Near &lt; 55m, Mid 55-125m, Far &gt; 125m).
    /// </summary>
    public static class AiLodEvaluator
    {
        private const float DefaultNearMaxMeters = 55.0f;
        private const float DefaultMidMaxMeters = 125.0f;
        private const float DefaultMidTickIntervalSeconds = 0.25f;
        private const float DefaultFarTickIntervalSeconds = 0.55f;

        public static EnemyAiLodTier EvaluateTier(float distanceSq, LivingWorldConfig config)
        {
            if (float.IsNaN(distanceSq) || float.IsInfinity(distanceSq))
            {
                return EnemyAiLodTier.Far;
            }

            if (distanceSq < 0f)
            {
                return EnemyAiLodTier.Near;
            }

            float nearMax = config != null ? config.AiLodNearMaxMeters : DefaultNearMaxMeters;
            float nearSq = nearMax * nearMax;
            if (distanceSq < nearSq)
            {
                return EnemyAiLodTier.Near;
            }

            float midMax = config != null ? config.AiLodMidMaxMeters : DefaultMidMaxMeters;
            float midSq = midMax * midMax;
            if (distanceSq <= midSq)
            {
                return EnemyAiLodTier.Mid;
            }

            return EnemyAiLodTier.Far;
        }

        public static float GetTickIntervalSeconds(EnemyAiLodTier tier, LivingWorldConfig config)
        {
            switch (tier)
            {
                case EnemyAiLodTier.Near:
                    return 0f;
                case EnemyAiLodTier.Mid:
                    return config != null ? config.AiLodMidTickIntervalSeconds : DefaultMidTickIntervalSeconds;
                default:
                    return config != null ? config.AiLodFarTickIntervalSeconds : DefaultFarTickIntervalSeconds;
            }
        }

        public static bool ShouldEnableIk(EnemyAiLodTier tier)
        {
            return tier == EnemyAiLodTier.Near;
        }
    }

    /// <summary>
    /// Deterministic context-aware selector choosing among all 6 zombie archetypes (Walker, Runner,
    /// Howler, Riot, Crawler, Bruiser). Falls back to pure Walker/Runner when SpecialArchetypesEnabled is false.
    /// Zero static reference fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public static class ZombieArchetypeSelector
    {
        public static EnemyArchetype CoerceToAllowedArchetype(EnemyArchetype candidate, EnemyArchetypeMask allowedMask)
        {
            EnemyArchetypeMask sanitized = EnemyArchetypeMaskHelper.Sanitize(allowedMask);
            if (sanitized.Contains(candidate))
            {
                return candidate;
            }

            if (sanitized.Contains(EnemyArchetype.Walker))
            {
                return EnemyArchetype.Walker;
            }

            if (sanitized.Contains(EnemyArchetype.Runner))
            {
                return EnemyArchetype.Runner;
            }

            return EnemyArchetypeMaskHelper.FirstAllowed(sanitized);
        }

        public static EnemyArchetype SelectBaseArchetype(
            float effectiveWalkerRatio,
            EnemyArchetypeMask allowedMask,
            ref uint rngState)
        {
            EnemyArchetypeMask sanitized = EnemyArchetypeMaskHelper.Sanitize(allowedMask);
            bool walkerAllowed = sanitized.Contains(EnemyArchetype.Walker);
            bool runnerAllowed = sanitized.Contains(EnemyArchetype.Runner);

            if (walkerAllowed && runnerAllowed)
            {
                return DeterministicRng.NextUnitDouble(ref rngState) < effectiveWalkerRatio
                    ? EnemyArchetype.Walker
                    : EnemyArchetype.Runner;
            }

            if (walkerAllowed)
            {
                return EnemyArchetype.Walker;
            }

            if (runnerAllowed)
            {
                return EnemyArchetype.Runner;
            }

            return EnemyArchetypeMaskHelper.FirstAllowed(sanitized);
        }

        public static EnemyArchetype SelectArchetype(
            ZombieSpawnContext context,
            float baseWalkerRatio,
            bool isNight,
            LivingWorldConfig config,
            ref uint rngState)
        {
            LivingWorldConfig cfg = config ?? LivingWorldConfig.Default();
            EnemyArchetypeMask allowedMask = cfg.AllowedArchetypesMask;
            float effectiveWalkerRatio = cfg.GetEffectiveWalkerRatio(baseWalkerRatio, isNight);

            if (!cfg.SpecialArchetypesEnabled)
            {
                return SelectBaseArchetype(effectiveWalkerRatio, allowedMask, ref rngState);
            }

            if (context == ZombieSpawnContext.CheckpointOrExfil)
            {
                float riotShare = Math.Clamp(cfg.ExfilGuardRiotShare, 0f, 0.75f);
                float howlerShare = Math.Clamp(cfg.ExfilGuardHowlerShare, 0f, Math.Max(0f, 0.90f - riotShare));
                double roll = DeterministicRng.NextUnitDouble(ref rngState);
                if (allowedMask.Contains(EnemyArchetype.Riot))
                {
                    if (roll < riotShare)
                    {
                        return EnemyArchetype.Riot;
                    }
                }
                else if (allowedMask.Contains(EnemyArchetype.Bruiser) &&
                         roll < Math.Min(riotShare * 0.30f, 0.08f))
                {
                    return EnemyArchetype.Bruiser;
                }

                if (roll >= riotShare &&
                    roll < riotShare + howlerShare &&
                    allowedMask.Contains(EnemyArchetype.Howler))
                {
                    return EnemyArchetype.Howler;
                }

                return SelectBaseArchetype(effectiveWalkerRatio, allowedMask, ref rngState);
            }

            float specialShare;
            switch (context)
            {
                case ZombieSpawnContext.WanderingHorde:
                    specialShare = cfg.WanderingHordeSpecialShare;
                    break;
                case ZombieSpawnContext.ResidentialHouse:
                    specialShare = cfg.ResidentialCrawlerShare;
                    break;
                case ZombieSpawnContext.MainPoiCommercial:
                case ZombieSpawnContext.MainPoiIndustrial:
                case ZombieSpawnContext.MainPoiMedical:
                    specialShare = cfg.PoiSpecialShare;
                    break;
                case ZombieSpawnContext.LoudExfilSurge:
                    specialShare = cfg.LoudExfilSurgeSpecialShare;
                    break;
                default:
                    specialShare = cfg.OutdoorSpecialShare;
                    break;
            }

            if (specialShare > 0f && DeterministicRng.NextUnitDouble(ref rngState) < specialShare)
            {
                double sub = DeterministicRng.NextUnitDouble(ref rngState);
                EnemyArchetype candidate;
                switch (context)
                {
                    case ZombieSpawnContext.WanderingHorde:
                        if (sub < 0.40) candidate = EnemyArchetype.Howler;
                        else if (sub < 0.75) candidate = EnemyArchetype.Bruiser;
                        else if (sub < 0.95) candidate = EnemyArchetype.Riot;
                        else candidate = EnemyArchetype.Crawler;
                        break;

                    case ZombieSpawnContext.ResidentialHouse:
                        if (sub < 0.82) candidate = EnemyArchetype.Crawler;
                        else if (sub < 0.94) candidate = EnemyArchetype.Howler;
                        else candidate = EnemyArchetype.Bruiser;
                        break;

                    case ZombieSpawnContext.MainPoiIndustrial:
                        if (sub < 0.50) candidate = EnemyArchetype.Bruiser;
                        else if (sub < 0.70) candidate = EnemyArchetype.Riot;
                        else if (sub < 0.88) candidate = EnemyArchetype.Crawler;
                        else candidate = EnemyArchetype.Howler;
                        break;

                    case ZombieSpawnContext.MainPoiCommercial:
                        if (sub < 0.40) candidate = EnemyArchetype.Howler;
                        else if (sub < 0.78) candidate = EnemyArchetype.Crawler;
                        else if (sub < 0.88) candidate = EnemyArchetype.Riot;
                        else candidate = EnemyArchetype.Bruiser;
                        break;

                    case ZombieSpawnContext.MainPoiMedical:
                        if (sub < 0.42) candidate = EnemyArchetype.Howler;
                        else if (sub < 0.78) candidate = EnemyArchetype.Crawler;
                        else if (sub < 0.90) candidate = EnemyArchetype.Riot;
                        else candidate = EnemyArchetype.Bruiser;
                        break;

                    case ZombieSpawnContext.LoudExfilSurge:
                        if (sub < 0.34) candidate = EnemyArchetype.Howler;
                        else if (sub < 0.67) candidate = EnemyArchetype.Riot;
                        else candidate = EnemyArchetype.Bruiser;
                        break;

                    default: // OutdoorStreet
                        if (sub < 0.30) candidate = EnemyArchetype.Howler;
                        else if (sub < 0.58) candidate = EnemyArchetype.Crawler;
                        else if (sub < 0.80) candidate = EnemyArchetype.Riot;
                        else candidate = EnemyArchetype.Bruiser;
                        break;
                }

                if (allowedMask.Contains(candidate))
                {
                    return candidate;
                }
            }

            return SelectBaseArchetype(effectiveWalkerRatio, allowedMask, ref rngState);
        }
    }

    internal static class LivingWorldInternalMath
    {
        public static uint ComputeStableHash(string value)
        {
            uint hash = 2166136261u;
            if (!string.IsNullOrEmpty(value))
            {
                for (int i = 0; i < value.Length; i++)
                {
                    hash ^= value[i];
                    hash = unchecked(hash * 16777619u);
                }
            }

            return hash == 0u ? DeterministicRng.DefaultFallbackSeed : hash;
        }

        public static int RollInclusive(ref uint rngState, int min, int max)
        {
            if (max <= min)
            {
                return min;
            }

            int span = max - min + 1;
            int offset = (int)(DeterministicRng.NextUnitDouble(ref rngState) * span);
            return Math.Clamp(min + offset, min, max);
        }

        public static float ComputeYawDegrees(float dx, float dz)
        {
            if (dx * dx + dz * dz < 1e-8f)
            {
                return 0f;
            }

            float deg = (float)(Math.Atan2(dx, dz) * (180.0 / Math.PI));
            return deg < 0f ? deg + 360f : deg;
        }

        public static float ComputeSafeMargin(float worldSizeMeters, float preferredMargin)
        {
            float safeWorld = SimMath.IsFinite(worldSizeMeters) && worldSizeMeters > 4f ? worldSizeMeters : 600f;
            if (safeWorld >= preferredMargin * 3.5f)
            {
                return preferredMargin;
            }

            return Math.Max(1f, safeWorld * 0.15f);
        }

        public static float ComputeNearestDistanceSqXZ(SimVector3 point, IReadOnlyList<SimVector3> squadPositions)
        {
            float nearestSq = float.MaxValue;
            if (squadPositions == null)
            {
                return nearestSq;
            }

            for (int i = 0; i < squadPositions.Count; i++)
            {
                float dSq = SimVector3.DistanceSquaredXZ(point, squadPositions[i]);
                if (dSq < nearestSq)
                {
                    nearestSq = dSq;
                }
            }

            return nearestSq;
        }
    }

    public sealed class WanderingHordePackState
    {
        private readonly ReadOnlyCollection<SimVector3> _waypoints;
        private readonly ReadOnlyCollection<EnemyArchetype> _archetypes;
        private readonly ReadOnlyCollection<SimVector3> _memberOffsets;
        private readonly bool[] _aliveFlags;
        private readonly ReadOnlyCollection<bool> _aliveFlagsReadOnly;

        public int PackIndex { get; }
        public string PackId { get; }
        public IReadOnlyList<SimVector3> Waypoints => _waypoints;
        public int CurrentWaypointIndex { get; private set; }
        public SimVector3 RallyPoint { get; private set; }
        public float FacingYawDegrees { get; private set; }
        public bool IsActive { get; private set; }
        public int TotalMemberCount => _aliveFlags.Length;
        public int AliveMemberCount { get; private set; }
        public IReadOnlyList<EnemyArchetype> MemberArchetypes => _archetypes;
        public IReadOnlyList<SimVector3> MemberOffsets => _memberOffsets;
        public IReadOnlyList<bool> MemberAliveFlags => _aliveFlagsReadOnly;

        internal WanderingHordePackState(
            int packIndex,
            string packId,
            List<SimVector3> waypoints,
            int initialWaypointIndex,
            SimVector3 initialRallyPoint,
            float initialFacingYawDegrees,
            List<EnemyArchetype> archetypes,
            List<SimVector3> memberOffsets)
        {
            PackIndex = packIndex;
            PackId = packId ?? string.Empty;
            _waypoints = waypoints.AsReadOnly();
            CurrentWaypointIndex = waypoints.Count > 0 ? (initialWaypointIndex % waypoints.Count) : 0;
            RallyPoint = initialRallyPoint;
            FacingYawDegrees = initialFacingYawDegrees;
            _archetypes = archetypes.AsReadOnly();
            _memberOffsets = memberOffsets.AsReadOnly();
            _aliveFlags = new bool[archetypes.Count];
            for (int i = 0; i < _aliveFlags.Length; i++)
            {
                _aliveFlags[i] = true;
            }

            _aliveFlagsReadOnly = Array.AsReadOnly(_aliveFlags);
            AliveMemberCount = _aliveFlags.Length;
            IsActive = false;
        }

        public bool IsMemberAlive(int memberSlotIndex)
        {
            return memberSlotIndex >= 0 && memberSlotIndex < _aliveFlags.Length && _aliveFlags[memberSlotIndex];
        }

        public EnemyArchetype GetMemberArchetype(int memberSlotIndex)
        {
            if (memberSlotIndex < 0 || memberSlotIndex >= _archetypes.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(memberSlotIndex));
            }

            return _archetypes[memberSlotIndex];
        }

        public SimVector3 GetMemberWorldPosition(int memberSlotIndex, float worldSizeMeters)
        {
            if (memberSlotIndex < 0 || memberSlotIndex >= _memberOffsets.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(memberSlotIndex));
            }

            float safeWorld = SimMath.IsFinite(worldSizeMeters) && worldSizeMeters > 4f ? worldSizeMeters : 600f;
            float margin = LivingWorldInternalMath.ComputeSafeMargin(safeWorld, 12f);
            float maxBound = Math.Max(margin + 1f, safeWorld - margin);
            SimVector3 off = _memberOffsets[memberSlotIndex];
            return new SimVector3(
                Math.Clamp(RallyPoint.X + off.X, margin, maxBound),
                RallyPoint.Y,
                Math.Clamp(RallyPoint.Z + off.Z, margin, maxBound));
        }

        public List<LivingWorldSpawnSpec> BuildAliveMemberSpawnSpecs(float worldSizeMeters, float memberRoamRadiusMeters)
        {
            var specs = new List<LivingWorldSpawnSpec>(AliveMemberCount);
            for (int i = 0; i < _aliveFlags.Length; i++)
            {
                if (!_aliveFlags[i])
                {
                    continue;
                }

                specs.Add(new LivingWorldSpawnSpec(
                    _archetypes[i],
                    GetMemberWorldPosition(i, worldSizeMeters),
                    FacingYawDegrees,
                    memberRoamRadiusMeters));
            }

            return specs;
        }

        internal bool MarkMemberDead(int memberSlotIndex)
        {
            if (memberSlotIndex < 0 || memberSlotIndex >= _aliveFlags.Length || !_aliveFlags[memberSlotIndex])
            {
                return false;
            }

            _aliveFlags[memberSlotIndex] = false;
            AliveMemberCount = Math.Max(0, AliveMemberCount - 1);
            return true;
        }

        internal void SetActive(bool active)
        {
            IsActive = active;
        }

        internal void AdvanceAlongRoute(float travelDistanceMeters)
        {
            if (_waypoints.Count < 2 || !SimMath.IsFinite(travelDistanceMeters) || travelDistanceMeters <= 0f)
            {
                return;
            }

            float remaining = travelDistanceMeters;
            int maxIterations = _waypoints.Count * 2 + 4;
            for (int step = 0; step < maxIterations && remaining > 0.0001f; step++)
            {
                SimVector3 target = _waypoints[CurrentWaypointIndex];
                float dx = target.X - RallyPoint.X;
                float dz = target.Z - RallyPoint.Z;
                float dist = (float)Math.Sqrt((dx * dx) + (dz * dz));

                if (dist <= 0.0001f)
                {
                    CurrentWaypointIndex = (CurrentWaypointIndex + 1) % _waypoints.Count;
                    continue;
                }

                FacingYawDegrees = LivingWorldInternalMath.ComputeYawDegrees(dx, dz);

                if (dist <= remaining)
                {
                    RallyPoint = new SimVector3(target.X, RallyPoint.Y, target.Z);
                    remaining -= dist;
                    CurrentWaypointIndex = (CurrentWaypointIndex + 1) % _waypoints.Count;
                }
                else
                {
                    float t = remaining / dist;
                    RallyPoint = new SimVector3(
                        RallyPoint.X + dx * t,
                        RallyPoint.Y,
                        RallyPoint.Z + dz * t);
                    remaining = 0f;
                }
            }
        }
    }

    public sealed class WanderingHordeTickUpdate
    {
        public IReadOnlyList<int> ActivatedPackIndices { get; }
        public IReadOnlyList<int> DeactivatedPackIndices { get; }
        public IReadOnlyList<WanderingHordePackState> ActivePackStates { get; }

        public WanderingHordeTickUpdate(
            IReadOnlyList<int> activatedPackIndices,
            IReadOnlyList<int> deactivatedPackIndices,
            IReadOnlyList<WanderingHordePackState> activePackStates)
        {
            ActivatedPackIndices = activatedPackIndices ?? Array.Empty<int>();
            DeactivatedPackIndices = deactivatedPackIndices ?? Array.Empty<int>();
            ActivePackStates = activePackStates ?? Array.Empty<WanderingHordePackState>();
        }
    }

    /// <summary>
    /// Host-authoritative director for 3-4 persistent wandering hordes roaming closed road/district loops
    /// across the 600 m map, seamlessly streaming in/out with radius hysteresis around Co-op players.
    /// </summary>
    public sealed class WanderingHordeDirector
    {
        private readonly List<WanderingHordePackState> _packs = new List<WanderingHordePackState>();
        private readonly ReadOnlyCollection<WanderingHordePackState> _packsReadOnly;

        public LivingWorldConfig Config { get; }
        public float WorldSizeMeters { get; }
        public bool IsNight { get; private set; }
        public int PackCount => _packs.Count;
        public IReadOnlyList<WanderingHordePackState> Packs => _packsReadOnly;

        public WanderingHordeDirector(
            LivingWorldConfig config,
            float worldSizeMeters = 600f,
            int seed = 20260401,
            float baseElevationY = 0f,
            bool isNight = false)
        {
            Config = config ?? LivingWorldConfig.Default();
            WorldSizeMeters = SimMath.IsFinite(worldSizeMeters) && worldSizeMeters > 20f ? worldSizeMeters : 600f;
            _packsReadOnly = _packs.AsReadOnly();
            Reset(seed, baseElevationY, isNight);
        }

        public void Reset(int seed, float baseElevationY = 0f, bool isNight = false)
        {
            IsNight = isNight;
            _packs.Clear();
            int count = Config.WanderingHordeCount;
            if (count <= 0)
            {
                return;
            }

            uint rng = DeterministicRng.MixSeed(seed, 0x484F5244u);
            float margin = LivingWorldInternalMath.ComputeSafeMargin(WorldSizeMeters, 32f);
            float minBound = margin;
            float maxBound = Math.Max(minBound + 4f, WorldSizeMeters - margin);
            float mapCenter = WorldSizeMeters * 0.5f;
            float usableHalf = Math.Max(8f, (maxBound - minBound) * 0.5f);

            double baseAngleOffset = DeterministicRng.NextUnitDouble(ref rng) * Math.PI * 2.0;

            for (int i = 0; i < count; i++)
            {
                uint packRng = DeterministicRng.MixSeed((int)rng, unchecked((uint)(i + 1) * 0x9E3779B9u));

                // Distribute loop centers around map sectors so hordes cover distinct districts and main roads.
                double sectorAngle = baseAngleOffset + ((Math.PI * 2.0 * i) / count) +
                                     ((DeterministicRng.NextUnitDouble(ref packRng) - 0.5) * 0.45);
                float centerDist = usableHalf * (0.28f + (float)(DeterministicRng.NextUnitDouble(ref packRng) * 0.24));
                float loopCenterX = Math.Clamp(mapCenter + (float)Math.Cos(sectorAngle) * centerDist, minBound, maxBound);
                float loopCenterZ = Math.Clamp(mapCenter + (float)Math.Sin(sectorAngle) * centerDist, minBound, maxBound);

                int wpCount = LivingWorldInternalMath.RollInclusive(ref packRng, 4, 6);
                var waypoints = new List<SimVector3>(wpCount);
                double startWpAngle = DeterministicRng.NextUnitDouble(ref packRng) * Math.PI * 2.0;
                double directionSign = (i % 2 == 0) ? 1.0 : -1.0;

                for (int w = 0; w < wpCount; w++)
                {
                    double wpAngle = startWpAngle + directionSign * ((Math.PI * 2.0 * w) / wpCount) +
                                     ((DeterministicRng.NextUnitDouble(ref packRng) - 0.5) * 0.35);
                    float wpRadius = usableHalf * (0.36f + (float)(DeterministicRng.NextUnitDouble(ref packRng) * 0.38));
                    float wx = Math.Clamp(loopCenterX + (float)Math.Cos(wpAngle) * wpRadius, minBound, maxBound);
                    float wz = Math.Clamp(loopCenterZ + (float)Math.Sin(wpAngle) * wpRadius, minBound, maxBound);
                    waypoints.Add(new SimVector3(wx, baseElevationY, wz));
                }

                // Start on an interpolated point along segment 0 -> 1 so every horde is mid-march at t=0.
                float startLerp = (float)DeterministicRng.NextUnitDouble(ref packRng);
                SimVector3 w0 = waypoints[0];
                SimVector3 w1 = waypoints[1 % wpCount];
                var startPos = new SimVector3(
                    w0.X + (w1.X - w0.X) * startLerp,
                    baseElevationY,
                    w0.Z + (w1.Z - w0.Z) * startLerp);
                float startYaw = LivingWorldInternalMath.ComputeYawDegrees(w1.X - w0.X, w1.Z - w0.Z);

                int baseMemberCount = LivingWorldInternalMath.RollInclusive(
                    ref packRng,
                    Config.WanderingHordeMinSize,
                    Config.WanderingHordeMaxSize);
                int memberCount = isNight
                    ? Math.Min(
                        Config.HardActiveZombieCap,
                        Math.Min(
                            Math.Max(Config.WanderingHordeMaxSize, (int)Math.Ceiling(Config.WanderingHordeMaxSize * Config.NightDensityMultiplier)),
                            Math.Max(baseMemberCount, (int)Math.Round(baseMemberCount * Config.NightDensityMultiplier, MidpointRounding.AwayFromZero))))
                    : baseMemberCount;
                var archetypes = new List<EnemyArchetype>(memberCount);
                var offsets = new List<SimVector3>(memberCount);

                for (int m = 0; m < memberCount; m++)
                {
                    EnemyArchetype arch = ZombieArchetypeSelector.SelectArchetype(
                        ZombieSpawnContext.WanderingHorde,
                        Config.WanderingHordeWalkerRatio,
                        isNight,
                        Config,
                        ref packRng);
                    archetypes.Add(arch);

                    double offAngle = ((Math.PI * 2.0 * m) / memberCount) +
                                      ((DeterministicRng.NextUnitDouble(ref packRng) - 0.5) * 0.6);
                    float offDist = 1.2f + (float)(DeterministicRng.NextUnitDouble(ref packRng) *
                                                   Math.Max(0.5f, Config.WanderingHordeMemberSpreadMeters - 1.2f));
                    offsets.Add(new SimVector3(
                        (float)Math.Cos(offAngle) * offDist,
                        0f,
                        (float)Math.Sin(offAngle) * offDist));
                }

                _packs.Add(new WanderingHordePackState(
                    i,
                    $"horde_pack_{i:D2}",
                    waypoints,
                    1 % wpCount,
                    startPos,
                    startYaw,
                    archetypes,
                    offsets));
            }
        }

        public WanderingHordePackState GetPack(int packIndex)
        {
            if (packIndex < 0 || packIndex >= _packs.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(packIndex));
            }

            return _packs[packIndex];
        }

        public bool MarkPackMemberDead(int packIndex, int memberSlotIndex)
        {
            if (packIndex < 0 || packIndex >= _packs.Count)
            {
                return false;
            }

            return _packs[packIndex].MarkMemberDead(memberSlotIndex);
        }

        public WanderingHordeTickUpdate Tick(double deltaSeconds, IReadOnlyList<SimVector3> squadPositions)
        {
            var activated = new List<int>();
            var deactivated = new List<int>();
            var activeStates = new List<WanderingHordePackState>();

            if (!Config.Enabled)
            {
                for (int i = 0; i < _packs.Count; i++)
                {
                    if (_packs[i].IsActive)
                    {
                        _packs[i].SetActive(false);
                        deactivated.Add(i);
                    }
                }

                return new WanderingHordeTickUpdate(activated, deactivated, activeStates);
            }

            double dt = SimMath.SanitizeDelta(deltaSeconds);
            float moveDistance = (float)(Config.WanderingHordeSpeedMps * dt);
            float actSq = Config.WanderingHordeActivateRadiusMeters * Config.WanderingHordeActivateRadiusMeters;
            float deactSq = Config.WanderingHordeDeactivateRadiusMeters * Config.WanderingHordeDeactivateRadiusMeters;

            for (int i = 0; i < _packs.Count; i++)
            {
                WanderingHordePackState pack = _packs[i];
                if (pack.AliveMemberCount <= 0)
                {
                    if (pack.IsActive)
                    {
                        pack.SetActive(false);
                        deactivated.Add(i);
                    }

                    continue;
                }

                if (moveDistance > 0f)
                {
                    pack.AdvanceAlongRoute(moveDistance);
                }

                float nearestSq = LivingWorldInternalMath.ComputeNearestDistanceSqXZ(pack.RallyPoint, squadPositions);
                if (!pack.IsActive && nearestSq <= actSq)
                {
                    pack.SetActive(true);
                    activated.Add(i);
                }
                else if (pack.IsActive && nearestSq > deactSq)
                {
                    pack.SetActive(false);
                    deactivated.Add(i);
                }

                if (pack.IsActive)
                {
                    activeStates.Add(pack);
                }
            }

            return new WanderingHordeTickUpdate(activated, deactivated, activeStates);
        }
    }

    public readonly struct OutdoorRoamerSnapshot
    {
        public int EnemyId { get; }
        public SimVector3 Position { get; }
        public bool IsAlerted { get; }
        public bool IsInPlayerView { get; }

        public OutdoorRoamerSnapshot(int enemyId, SimVector3 position, bool isAlerted)
            : this(enemyId, position, isAlerted, isInPlayerView: false)
        {
        }

        public OutdoorRoamerSnapshot(int enemyId, SimVector3 position, bool isAlerted, bool isInPlayerView)
        {
            EnemyId = enemyId;
            Position = position;
            IsAlerted = isAlerted;
            IsInPlayerView = isInPlayerView;
        }
    }

    public sealed class OutdoorRoamerRingUpdate
    {
        public IReadOnlyList<int> RecycleIds { get; }
        public IReadOnlyList<LivingWorldSpawnSpec> NewSpawns { get; }

        public OutdoorRoamerRingUpdate(
            IReadOnlyList<int> recycleIds,
            IReadOnlyList<LivingWorldSpawnSpec> newSpawns)
        {
            RecycleIds = recycleIds ?? Array.Empty<int>();
            NewSpawns = newSpawns ?? Array.Empty<LivingWorldSpawnSpec>();
        }
    }

    /// <summary>
    /// Stateless deterministic planner maintaining an outdoor roamer ring (36-138 m spawn, &gt; 158 m recycle)
    /// around Co-op players while strictly honoring hardActiveZombieCap, map bounds, alert state, and player view cones.
    /// Zero static reference fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public static class OutdoorRoamerRingPlanner
    {
        public const float DefaultVisibleRecycleGuardMeters = 235.0f;
        public const float DefaultAlertedHardRecycleMeters = 260.0f;
        public const float DefaultAlertedVisibleRecycleMeters = 300.0f;
        public const float DefaultEmergencyMinRecycleDistanceMeters = 110.0f;
        public const float DefaultViewConeMinCos = 0.30f;

        private const int MaxCandidateAttemptsPerSpawn = 12;

        public static bool IsPointInAnyPlayerView(
            SimVector3 point,
            IReadOnlyList<SimVector3> squadPositions,
            IReadOnlyList<SimVector3> squadLookForwardsXZ,
            float maxViewDistanceMeters,
            float minForwardDot = DefaultViewConeMinCos)
        {
            if (squadPositions == null || squadLookForwardsXZ == null || maxViewDistanceMeters <= 0f)
            {
                return false;
            }

            int count = Math.Min(squadPositions.Count, squadLookForwardsXZ.Count);
            if (count <= 0)
            {
                return false;
            }

            float maxDistSq = maxViewDistanceMeters * maxViewDistanceMeters;
            float clampedMinDot = SimMath.ClampFinite(minForwardDot, -1f, 1f, DefaultViewConeMinCos);

            for (int i = 0; i < count; i++)
            {
                SimVector3 fwd = squadLookForwardsXZ[i];
                float fwdLenSq = (fwd.X * fwd.X) + (fwd.Z * fwd.Z);
                if (fwdLenSq <= 1e-6f)
                {
                    continue;
                }

                SimVector3 origin = squadPositions[i];
                float dx = point.X - origin.X;
                float dz = point.Z - origin.Z;
                float distSq = (dx * dx) + (dz * dz);
                if (distSq > maxDistSq)
                {
                    continue;
                }

                if (distSq <= 1e-4f)
                {
                    return true;
                }

                float invDist = 1.0f / (float)Math.Sqrt(distSq);
                float invFwd = 1.0f / (float)Math.Sqrt(fwdLenSq);
                float dot = ((dx * invDist) * (fwd.X * invFwd)) + ((dz * invDist) * (fwd.Z * invFwd));
                if (dot >= clampedMinDot)
                {
                    return true;
                }
            }

            return false;
        }

        public static bool ShouldProtectActiveZombieFromDespawn(
            SimVector3 zombiePosition,
            bool isAlerted,
            IReadOnlyList<SimVector3> squadPositions,
            IReadOnlyList<SimVector3> squadLookForwardsXZ,
            float safeRecycleDistanceMeters,
            float visibleRecycleDistanceMeters = DefaultVisibleRecycleGuardMeters,
            float alertedRecycleDistanceMeters = DefaultAlertedHardRecycleMeters,
            float alertedVisibleRecycleDistanceMeters = DefaultAlertedVisibleRecycleMeters,
            float minForwardDot = DefaultViewConeMinCos)
        {
            if (squadPositions == null || squadPositions.Count == 0)
            {
                return false;
            }

            float nearestSq = LivingWorldInternalMath.ComputeNearestDistanceSqXZ(zombiePosition, squadPositions);
            float baseDist = Math.Max(0f, safeRecycleDistanceMeters);
            float visDist = Math.Max(visibleRecycleDistanceMeters, baseDist + 77.0f);
            float alertDist = Math.Max(alertedRecycleDistanceMeters, baseDist + 102.0f);
            float alertVisDist = Math.Max(alertedVisibleRecycleDistanceMeters, alertDist + 40.0f);

            bool inView = IsPointInAnyPlayerView(zombiePosition, squadPositions, squadLookForwardsXZ, alertVisDist, minForwardDot);
            float limit = isAlerted
                ? (inView ? alertVisDist : alertDist)
                : (inView ? visDist : baseDist);

            return nearestSq <= (limit * limit);
        }

        /// <summary>
        /// Issue #211: Selects at most <paramref name="requestedCount"/> calm, out-of-view outdoor roamers
        /// strictly farther than <paramref name="minRecycleDistanceMeters"/> from ALL squad members,
        /// sorted farthest-from-squad first. Alerted, investigating, or visible zombies are never returned.
        /// </summary>
        public static void PlanSafeEmergencyRecycles(
            int requestedCount,
            IReadOnlyList<SimVector3> squadPositions,
            IReadOnlyList<SimVector3> squadLookForwardsXZ,
            IReadOnlyList<OutdoorRoamerSnapshot> activeOutdoorRoamers,
            List<int> outRecycleIds,
            LivingWorldConfig config = null,
            float minRecycleDistanceMeters = -1f,
            float viewGuardDistanceMeters = DefaultVisibleRecycleGuardMeters,
            float minForwardDot = DefaultViewConeMinCos)
        {
            if (outRecycleIds == null)
            {
                return;
            }

            outRecycleIds.Clear();
            if (requestedCount <= 0 ||
                squadPositions == null ||
                squadPositions.Count == 0 ||
                activeOutdoorRoamers == null ||
                activeOutdoorRoamers.Count == 0)
            {
                return;
            }

            LivingWorldConfig cfg = config ?? LivingWorldConfig.Default();
            float effectiveMinDist = minRecycleDistanceMeters >= 0f
                ? minRecycleDistanceMeters
                : Math.Max(DefaultEmergencyMinRecycleDistanceMeters, cfg.OutdoorSpawnMaxDistanceMeters * 0.80f);
            float minDistSq = effectiveMinDist * effectiveMinDist;
            float effectiveViewDist = Math.Max(viewGuardDistanceMeters, cfg.OutdoorRecycleDistanceMeters + 77.0f);

            // Track top candidates in parallel caller-local arrays to avoid heap allocations per roamer and avoid LINQ.
            int cap = Math.Min(requestedCount, activeOutdoorRoamers.Count);
            int[] bestIds = new int[cap];
            float[] bestDistSq = new float[cap];
            int bestCount = 0;

            for (int i = 0; i < activeOutdoorRoamers.Count; i++)
            {
                OutdoorRoamerSnapshot roamer = activeOutdoorRoamers[i];
                if (roamer.IsAlerted || roamer.IsInPlayerView)
                {
                    continue;
                }

                float nearestSq = LivingWorldInternalMath.ComputeNearestDistanceSqXZ(roamer.Position, squadPositions);
                if (nearestSq < minDistSq)
                {
                    continue;
                }

                if (IsPointInAnyPlayerView(roamer.Position, squadPositions, squadLookForwardsXZ, effectiveViewDist, minForwardDot))
                {
                    continue;
                }

                if (bestCount < cap || nearestSq > bestDistSq[bestCount - 1])
                {
                    int insertAt = bestCount < cap ? bestCount : bestCount - 1;
                    if (bestCount < cap)
                    {
                        bestCount++;
                    }

                    while (insertAt > 0 && nearestSq > bestDistSq[insertAt - 1])
                    {
                        bestIds[insertAt] = bestIds[insertAt - 1];
                        bestDistSq[insertAt] = bestDistSq[insertAt - 1];
                        insertAt--;
                    }

                    bestIds[insertAt] = roamer.EnemyId;
                    bestDistSq[insertAt] = nearestSq;
                }
            }

            for (int i = 0; i < bestCount; i++)
            {
                outRecycleIds.Add(bestIds[i]);
            }
        }

        public static OutdoorRoamerRingUpdate PlanRingUpdate(
            IReadOnlyList<SimVector3> squadPositions,
            IReadOnlyList<OutdoorRoamerSnapshot> activeOutdoorRoamers,
            int totalActiveZombieCount,
            float worldSizeMeters,
            bool isNight,
            int seed,
            LivingWorldConfig config = null)
        {
            LivingWorldConfig cfg = config ?? LivingWorldConfig.Default();
            var recycleIds = new List<int>();
            var newSpawns = new List<LivingWorldSpawnSpec>();

            if (!cfg.Enabled || squadPositions == null || squadPositions.Count == 0)
            {
                return new OutdoorRoamerRingUpdate(recycleIds, newSpawns);
            }

            float recycleDist = cfg.OutdoorRecycleDistanceMeters;
            float visibleRecycleDist = Math.Max(DefaultVisibleRecycleGuardMeters, recycleDist + 77.0f);
            float alertedRecycleDist = Math.Max(DefaultAlertedHardRecycleMeters, recycleDist + 102.0f);
            float alertedVisibleRecycleDist = Math.Max(DefaultAlertedVisibleRecycleMeters, alertedRecycleDist + 40.0f);
            float recycleSq = recycleDist * recycleDist;
            float visibleRecycleSq = visibleRecycleDist * visibleRecycleDist;
            float alertedRecycleSq = alertedRecycleDist * alertedRecycleDist;
            float alertedVisibleRecycleSq = alertedVisibleRecycleDist * alertedVisibleRecycleDist;

            int currentOutdoorCount = activeOutdoorRoamers != null ? activeOutdoorRoamers.Count : 0;
            if (activeOutdoorRoamers != null)
            {
                for (int i = 0; i < activeOutdoorRoamers.Count; i++)
                {
                    OutdoorRoamerSnapshot roamer = activeOutdoorRoamers[i];
                    float nearestSq = LivingWorldInternalMath.ComputeNearestDistanceSqXZ(roamer.Position, squadPositions);
                    float limitSq = roamer.IsAlerted
                        ? (roamer.IsInPlayerView ? alertedVisibleRecycleSq : alertedRecycleSq)
                        : (roamer.IsInPlayerView ? visibleRecycleSq : recycleSq);
                    if (nearestSq > limitSq)
                    {
                        recycleIds.Add(roamer.EnemyId);
                    }
                }
            }

            int survivingOutdoor = Math.Max(0, currentOutdoorCount - recycleIds.Count);
            int safeTotalActive = Math.Max(0, totalActiveZombieCount);
            int projectedTotalActive = Math.Max(0, safeTotalActive - recycleIds.Count);

            float densityMult = isNight ? cfg.NightDensityMultiplier : 1.0f;
            int desiredOutdoor = (int)Math.Round(cfg.OutdoorTargetActiveCount * densityMult, MidpointRounding.AwayFromZero);
            int outdoorDeficit = Math.Max(0, desiredOutdoor - survivingOutdoor);
            int capRoom = Math.Max(0, cfg.HardActiveZombieCap - projectedTotalActive);
            int toSpawn = Math.Min(cfg.OutdoorMaxSpawnsPerTick, Math.Min(outdoorDeficit, capRoom));

            if (toSpawn <= 0)
            {
                return new OutdoorRoamerRingUpdate(recycleIds, newSpawns);
            }

            float safeWorld = SimMath.IsFinite(worldSizeMeters) && worldSizeMeters > 10f ? worldSizeMeters : 600f;
            float margin = LivingWorldInternalMath.ComputeSafeMargin(safeWorld, 24f);
            float minBound = margin;
            float maxBound = Math.Max(minBound + 1f, safeWorld - margin);

            float minDist = cfg.OutdoorSpawnMinDistanceMeters;
            float maxDist = cfg.OutdoorSpawnMaxDistanceMeters;
            float minDistSq = (minDist * minDist) - 0.01f;
            float maxDistSq = (maxDist * maxDist) + 0.01f;

            uint rng = DeterministicRng.MixSeed(seed, 0x52494E47u);

            for (int s = 0; s < toSpawn; s++)
            {
                int anchorIdx = (int)(DeterministicRng.NextUInt(ref rng) % (uint)squadPositions.Count);
                SimVector3 anchor = squadPositions[anchorIdx];

                bool found = false;
                SimVector3 chosenPos = SimVector3.Zero;

                for (int attempt = 0; attempt < MaxCandidateAttemptsPerSpawn; attempt++)
                {
                    double angle = DeterministicRng.NextUnitDouble(ref rng) * Math.PI * 2.0;
                    float dist = minDist + (float)(DeterministicRng.NextUnitDouble(ref rng) * (maxDist - minDist));
                    float cx = Math.Clamp(anchor.X + (float)Math.Cos(angle) * dist, minBound, maxBound);
                    float cz = Math.Clamp(anchor.Z + (float)Math.Sin(angle) * dist, minBound, maxBound);
                    var candidate = new SimVector3(cx, anchor.Y, cz);

                    float anchorDistSq = SimVector3.DistanceSquaredXZ(candidate, anchor);
                    if (anchorDistSq < minDistSq || anchorDistSq > maxDistSq)
                    {
                        continue;
                    }

                    bool tooCloseToAnyPlayer = false;
                    for (int p = 0; p < squadPositions.Count; p++)
                    {
                        if (SimVector3.DistanceSquaredXZ(candidate, squadPositions[p]) < minDistSq)
                        {
                            tooCloseToAnyPlayer = true;
                            break;
                        }
                    }

                    if (!tooCloseToAnyPlayer)
                    {
                        chosenPos = candidate;
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    continue;
                }

                EnemyArchetype arch = ZombieArchetypeSelector.SelectArchetype(
                    ZombieSpawnContext.OutdoorStreet,
                    cfg.OutdoorWalkerRatio,
                    isNight,
                    cfg,
                    ref rng);
                float yaw = (float)(DeterministicRng.NextUnitDouble(ref rng) * 360.0);
                newSpawns.Add(new LivingWorldSpawnSpec(arch, chosenPos, yaw, cfg.RoamRadiusMeters));
            }

            return new OutdoorRoamerRingUpdate(recycleIds, newSpawns);
        }
    }

    /// <summary>
    /// Deterministic occupancy and POI density scaling planner for the 62 walkable residential houses
    /// and major loot POIs.
    /// </summary>
    public static class ResidentialOccupancyPlanner
    {
        public static bool PlanBuildingSpawnCount(
            string buildingId,
            int seed,
            LivingWorldConfig config,
            out int count,
            out float walkerRatio,
            bool isNight = false)
        {
            LivingWorldConfig cfg = config ?? LivingWorldConfig.Default();
            walkerRatio = cfg.GetEffectiveWalkerRatio(cfg.ResidentialWalkerRatio, isNight);

            if (!cfg.Enabled || cfg.ResidentialMaxZombies <= 0 || cfg.ResidentialOccupancyRate <= 0f)
            {
                count = 0;
                return false;
            }

            uint idHash = LivingWorldInternalMath.ComputeStableHash(buildingId);
            uint rng = DeterministicRng.MixSeed(seed, idHash ^ 0x52455349u);

            float effectiveOccupancy = isNight
                ? Math.Clamp(cfg.ResidentialOccupancyRate * cfg.NightDensityMultiplier, 0f, 0.95f)
                : cfg.ResidentialOccupancyRate;
            double occRoll = DeterministicRng.NextUnitDouble(ref rng);
            if (occRoll >= effectiveOccupancy)
            {
                count = 0;
                return false;
            }

            int baseCount = LivingWorldInternalMath.RollInclusive(ref rng, cfg.ResidentialMinZombies, cfg.ResidentialMaxZombies);
            if (isNight)
            {
                int nightCap = Math.Min(
                    Math.Max(1, cfg.HardActiveZombieCap),
                    Math.Max(cfg.ResidentialMaxZombies, (int)Math.Ceiling(cfg.ResidentialMaxZombies * cfg.NightDensityMultiplier)));
                count = Math.Clamp((int)Math.Round(baseCount * cfg.NightDensityMultiplier, MidpointRounding.AwayFromZero), cfg.ResidentialMinZombies, nightCap);
            }
            else
            {
                count = baseCount;
            }

            return count > 0;
        }

        public static void ScalePoiBudget(
            int baseMin,
            int baseMax,
            LivingWorldConfig config,
            out int scaledMin,
            out int scaledMax,
            bool isNight = false)
        {
            LivingWorldConfig cfg = config ?? LivingWorldConfig.Default();
            int cleanMin = Math.Max(0, baseMin);
            int cleanMax = Math.Max(cleanMin, baseMax);

            if (!cfg.Enabled)
            {
                scaledMin = cleanMin;
                scaledMax = cleanMax;
                return;
            }

            int cap = Math.Min(Math.Max(1, cfg.PoiMaxCapPerBuilding), Math.Max(1, cfg.HardActiveZombieCap));
            float mult = cfg.PoiDensityMultiplier * (isNight ? cfg.NightDensityMultiplier : 1.0f);
            int rawMin = (int)Math.Round(cleanMin * mult, MidpointRounding.AwayFromZero);
            int rawMax = (int)Math.Round(cleanMax * mult, MidpointRounding.AwayFromZero);

            scaledMin = Math.Clamp(rawMin, 0, cap);
            scaledMax = Math.Clamp(Math.Max(scaledMin, rawMax), scaledMin, cap);
        }
    }

    /// <summary>
    /// Deterministic exfiltration guard-belt and loud-exfil siren surge-wave planner.
    /// </summary>
    public static class ExfilPopulationPlanner
    {
        private const double ForwardExclusionHalfAngleRadians = 75.0 * (Math.PI / 180.0);
        private const double BackSideArcRadians = (360.0 - 150.0) * (Math.PI / 180.0);
        private const int MaxSurgeAttempts = 10;

        public static List<LivingWorldSpawnSpec> PlanExfilGuards(
            string exfilId,
            SimVector3 exfilCenter,
            bool isLoud,
            float worldSizeMeters,
            int seed,
            LivingWorldConfig config = null,
            bool isNight = false)
        {
            LivingWorldConfig cfg = config ?? LivingWorldConfig.Default();
            var result = new List<LivingWorldSpawnSpec>();
            if (!cfg.Enabled)
            {
                return result;
            }

            int minCount = isLoud ? cfg.LoudExfilGuardMin : cfg.QuietExfilGuardMin;
            int maxCount = isLoud ? cfg.LoudExfilGuardMax : cfg.QuietExfilGuardMax;
            float minRadius = isLoud ? cfg.LoudExfilGuardMinRadiusMeters : cfg.QuietExfilGuardMinRadiusMeters;
            float maxRadius = isLoud ? cfg.LoudExfilGuardMaxRadiusMeters : cfg.QuietExfilGuardMaxRadiusMeters;
            float walkerRatio = isLoud ? cfg.LoudExfilWalkerRatio : cfg.QuietExfilWalkerRatio;

            if (maxCount <= 0)
            {
                return result;
            }

            uint idHash = LivingWorldInternalMath.ComputeStableHash(
                string.IsNullOrEmpty(exfilId) ? (isLoud ? "exfil_loud" : "exfil_quiet") : exfilId);
            uint rng = DeterministicRng.MixSeed(seed, idHash ^ (isLoud ? 0xA5A55A5Au : 0x5A5AA5A5u));

            int baseCount = LivingWorldInternalMath.RollInclusive(ref rng, minCount, maxCount);
            int count = isNight
                ? Math.Min(
                    Math.Max(1, cfg.HardActiveZombieCap),
                    Math.Min(
                        Math.Max(maxCount, (int)Math.Ceiling(maxCount * cfg.NightDensityMultiplier)),
                        Math.Max(baseCount, (int)Math.Round(baseCount * cfg.NightDensityMultiplier, MidpointRounding.AwayFromZero))))
                : baseCount;
            if (count <= 0)
            {
                return result;
            }

            float safeWorld = SimMath.IsFinite(worldSizeMeters) && worldSizeMeters > 10f ? worldSizeMeters : 600f;
            float margin = LivingWorldInternalMath.ComputeSafeMargin(safeWorld, 16f);
            float minBound = margin;
            float maxBound = Math.Max(minBound + 1f, safeWorld - margin);
            float guardRoamRadius = Math.Min(cfg.RoamRadiusMeters, Math.Max(22f, maxRadius * 0.75f));

            double angleOffset = DeterministicRng.NextUnitDouble(ref rng) * Math.PI * 2.0;
            double sectorSpan = (Math.PI * 2.0) / count;

            for (int i = 0; i < count; i++)
            {
                double jitter = (DeterministicRng.NextUnitDouble(ref rng) - 0.5) * sectorSpan * 0.75;
                double angle = angleOffset + (sectorSpan * i) + jitter;
                float dist = minRadius + (float)(DeterministicRng.NextUnitDouble(ref rng) * (maxRadius - minRadius));

                float x = Math.Clamp(exfilCenter.X + (float)Math.Cos(angle) * dist, minBound, maxBound);
                float z = Math.Clamp(exfilCenter.Z + (float)Math.Sin(angle) * dist, minBound, maxBound);
                EnemyArchetype arch = ZombieArchetypeSelector.SelectArchetype(
                    ZombieSpawnContext.CheckpointOrExfil,
                    walkerRatio,
                    isNight,
                    cfg,
                    ref rng);
                float yaw = (float)(DeterministicRng.NextUnitDouble(ref rng) * 360.0);

                result.Add(new LivingWorldSpawnSpec(arch, new SimVector3(x, exfilCenter.Y, z), yaw, guardRoamRadius));
            }

            return result;
        }

        public static List<LivingWorldSpawnSpec> PlanLoudExfilSurgeWave(
            SimVector3 exfilCenter,
            int waveIndex,
            float worldSizeMeters,
            int seed,
            LivingWorldConfig config = null,
            SimVector3? playerForwardXZ = null,
            bool isNight = false)
        {
            LivingWorldConfig cfg = config ?? LivingWorldConfig.Default();
            var result = new List<LivingWorldSpawnSpec>();
            if (!cfg.Enabled || cfg.LoudExfilSurgeMaxSize <= 0)
            {
                return result;
            }

            uint rng = DeterministicRng.MixSeed(
                seed,
                unchecked((uint)(waveIndex + 1) * 0x85EBCA6Bu) ^ 0xC2B2AE35u);

            int baseCount = LivingWorldInternalMath.RollInclusive(
                ref rng,
                cfg.LoudExfilSurgeMinSize,
                cfg.LoudExfilSurgeMaxSize);
            int count = isNight
                ? Math.Min(
                    Math.Max(1, cfg.HardActiveZombieCap),
                    Math.Min(
                        Math.Max(cfg.LoudExfilSurgeMaxSize, (int)Math.Ceiling(cfg.LoudExfilSurgeMaxSize * cfg.NightDensityMultiplier)),
                        Math.Max(baseCount, (int)Math.Round(baseCount * cfg.NightDensityMultiplier, MidpointRounding.AwayFromZero))))
                : baseCount;
            if (count <= 0)
            {
                return result;
            }

            float safeWorld = SimMath.IsFinite(worldSizeMeters) && worldSizeMeters > 10f ? worldSizeMeters : 600f;
            float margin = LivingWorldInternalMath.ComputeSafeMargin(safeWorld, 16f);
            float minBound = margin;
            float maxBound = Math.Max(minBound + 1f, safeWorld - margin);

            float minDist = cfg.LoudExfilSurgeMinDistanceMeters;
            float maxDist = cfg.LoudExfilSurgeMaxDistanceMeters;
            float minDistSq = (minDist * minDist) - 0.01f;

            bool useForwardExclusion = false;
            double forwardAngle = 0.0;
            if (playerForwardXZ.HasValue)
            {
                SimVector3 fwd = playerForwardXZ.Value.NormalizedXZ();
                if ((fwd.X * fwd.X) + (fwd.Z * fwd.Z) > 0.25f)
                {
                    useForwardExclusion = true;
                    forwardAngle = Math.Atan2(fwd.Z, fwd.X);
                }
            }

            double baseAngleOffset = DeterministicRng.NextUnitDouble(ref rng) * Math.PI * 2.0;
            double fullSector = (Math.PI * 2.0) / count;
            double arcSector = BackSideArcRadians / count;

            for (int i = 0; i < count; i++)
            {
                SimVector3 chosenPos = SimVector3.Zero;
                bool placed = false;

                for (int attempt = 0; attempt < MaxSurgeAttempts; attempt++)
                {
                    double angle;
                    if (useForwardExclusion)
                    {
                        double rel = attempt == 0
                            ? ForwardExclusionHalfAngleRadians + (arcSector * (i + DeterministicRng.NextUnitDouble(ref rng)))
                            : ForwardExclusionHalfAngleRadians + (DeterministicRng.NextUnitDouble(ref rng) * BackSideArcRadians);
                        angle = forwardAngle + rel;
                    }
                    else
                    {
                        angle = attempt == 0
                            ? baseAngleOffset + (fullSector * (i + DeterministicRng.NextUnitDouble(ref rng)))
                            : DeterministicRng.NextUnitDouble(ref rng) * Math.PI * 2.0;
                    }

                    float dist = minDist + (float)(DeterministicRng.NextUnitDouble(ref rng) * (maxDist - minDist));
                    float cx = Math.Clamp(exfilCenter.X + (float)Math.Cos(angle) * dist, minBound, maxBound);
                    float cz = Math.Clamp(exfilCenter.Z + (float)Math.Sin(angle) * dist, minBound, maxBound);
                    var candidate = new SimVector3(cx, exfilCenter.Y, cz);

                    if (SimVector3.DistanceSquaredXZ(candidate, exfilCenter) >= minDistSq)
                    {
                        chosenPos = candidate;
                        placed = true;
                        break;
                    }

                    chosenPos = candidate;
                }

                if (!placed)
                {
                    // Edge-of-map fallback: still stay clamped within safe bounds.
                    chosenPos = new SimVector3(
                        Math.Clamp(chosenPos.X, minBound, maxBound),
                        exfilCenter.Y,
                        Math.Clamp(chosenPos.Z, minBound, maxBound));
                }

                EnemyArchetype arch = ZombieArchetypeSelector.SelectArchetype(
                    ZombieSpawnContext.LoudExfilSurge,
                    cfg.LoudExfilSurgeWalkerRatio,
                    isNight,
                    cfg,
                    ref rng);
                float yaw = LivingWorldInternalMath.ComputeYawDegrees(
                    exfilCenter.X - chosenPos.X,
                    exfilCenter.Z - chosenPos.Z);

                result.Add(new LivingWorldSpawnSpec(arch, chosenPos, yaw, cfg.RoamRadiusMeters));
            }

            return result;
        }
    }
}
