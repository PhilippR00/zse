using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    public enum ZombieVocalKind : byte
    {
        Idle = 0,
        Investigate = 1,
        Aggro = 2,
        Chase = 3,
        Attack = 4,
        Pain = 5,
        Death = 6,
        Feeder = 7,
        SleeperWake = 8,
        DoorKnock = 9,
        HowlerWindup = 10,
        HowlerScream = 11,
        BruiserRoar = 12
    }

    public enum FootstepGaitProfile : byte
    {
        PlayerWalk = 0,
        PlayerSprint = 1,
        PlayerCrouch = 2,
        WalkerShuffle = 3,
        RunnerSprint = 4,
        RiotBoot = 5,
        BruiserStomp = 6,
        CrawlerScrape = 7,
        HowlerLight = 8,
        RaiderBoot = 9
    }

    public enum ZombieVocalPriority : byte
    {
        Ambient = 0,
        Chase = 1,
        Reaction = 2,
        Combat = 3,
        Signature = 4
    }

    public readonly struct OcclusionAttenuation
    {
        public OcclusionAttenuation(float cutoffHz, float volumeFactor)
        {
            CutoffHz = cutoffHz;
            VolumeFactor = volumeFactor;
        }

        public float CutoffHz { get; }
        public float VolumeFactor { get; }
    }

    public readonly struct VocalPlayDecision
    {
        public VocalPlayDecision(
            bool allowed,
            int voiceSlot,
            bool displacedPrevious,
            int variantIndex,
            float pitch,
            float gain,
            float maxDistance,
            ZombieVocalPriority priority,
            float estimatedDurationSec,
            int displacedEntityId,
            string rejectReason)
        {
            Allowed = allowed;
            VoiceSlot = voiceSlot;
            DisplacedPrevious = displacedPrevious;
            VariantIndex = variantIndex;
            Pitch = pitch;
            Gain = gain;
            MaxDistance = maxDistance;
            Priority = priority;
            EstimatedDurationSec = estimatedDurationSec;
            DisplacedEntityId = displacedEntityId;
            RejectReason = rejectReason ?? string.Empty;
        }

        public bool Allowed { get; }
        public int VoiceSlot { get; }
        public bool DisplacedPrevious { get; }
        public int VariantIndex { get; }
        public float Pitch { get; }
        public float Gain { get; }
        public float MaxDistance { get; }
        public ZombieVocalPriority Priority { get; }
        public float EstimatedDurationSec { get; }
        public int DisplacedEntityId { get; }
        public string RejectReason { get; }
    }

    public readonly struct FootstepPlayDecision
    {
        public FootstepPlayDecision(
            bool allowed,
            int voiceSlot,
            bool displacedPrevious,
            int variantIndex,
            float pitch,
            float gain,
            float maxDistance,
            bool isLeftFoot,
            int displacedEntityId,
            string rejectReason)
        {
            Allowed = allowed;
            VoiceSlot = voiceSlot;
            DisplacedPrevious = displacedPrevious;
            VariantIndex = variantIndex;
            Pitch = pitch;
            Gain = gain;
            MaxDistance = maxDistance;
            IsLeftFoot = isLeftFoot;
            DisplacedEntityId = displacedEntityId;
            RejectReason = rejectReason ?? string.Empty;
        }

        public bool Allowed { get; }
        public int VoiceSlot { get; }
        public bool DisplacedPrevious { get; }
        public int VariantIndex { get; }
        public float Pitch { get; }
        public float Gain { get; }
        public float MaxDistance { get; }
        public bool IsLeftFoot { get; }
        public int DisplacedEntityId { get; }
        public string RejectReason { get; }
    }

    [Serializable]
    public sealed class ZombieAudioRangeData
    {
        public float min;
        public float max;

        public ZombieAudioRangeData()
        {
        }

        public ZombieAudioRangeData(float min, float max)
        {
            this.min = min;
            this.max = max;
        }
    }

    [Serializable]
    public sealed class ZombieAudioCooldownsData
    {
        public float idleMinSec = 8.0f;
        public float idleMaxSec = 16.0f;
        public float chaseMinSec = 3.5f;
        public float chaseMaxSec = 6.5f;
        public float feederMinSec = 3.0f;
        public float feederMaxSec = 5.5f;
        public float aggroSec = 6.0f;
        public float investigateSec = 5.0f;
        public float painSec = 0.65f;
        public float doorKnockSec = 3.8f;
        public float attackSec = 0.45f;
        public float deathSec = 0.0f;
        public float sleeperWakeSec = 4.0f;
        public float howlerWindupSec = 3.0f;
        public float howlerScreamSec = 6.0f;
        public float bruiserRoarSec = 5.0f;
    }

    [Serializable]
    public sealed class ZombieAudioFootstepDistancesData
    {
        public float playerWalk = 14.0f;
        public float playerSprint = 22.0f;
        public float playerCrouch = 7.0f;
        public float walkerShuffle = 17.0f;
        public float runnerSprint = 24.0f;
        public float riotBoot = 24.0f;
        public float bruiserStomp = 32.0f;
        public float bruiserChargeRangeBonusMeters = 6.0f;
        public float crawlerScrape = 16.0f;
        public float howlerLight = 18.0f;
        public float raiderBoot = 24.0f;
    }

    [Serializable]
    public sealed class ZombieAudioVocalDistancesData
    {
        public float idle = 20.0f;
        public float feeder = 20.0f;
        public float doorKnock = 26.0f;
        public float investigate = 26.0f;
        public float pain = 26.0f;
        public float death = 26.0f;
        public float sleeperWake = 30.0f;
        public float howlerWindup = 32.0f;
        public float aggro = 35.0f;
        public float chase = 35.0f;
        public float attack = 35.0f;
        public float bruiserRoar = 52.0f;
        public float howlerScream = 85.0f;
    }

    [Serializable]
    public sealed class ZombieAudioOcclusionData
    {
        public float openCutoffHz = 22000.0f;
        public float openVolumeFactor = 1.0f;
        public float singleWallCutoffHz = 1650.0f;
        public float singleWallVolumeFactor = 0.58f;
        public float multiWallCutoffHz = 950.0f;
        public float multiWallVolumeFactor = 0.38f;
    }

    [Serializable]
    public sealed class ZombieAudioPitchRangesData
    {
        public ZombieAudioRangeData walker = new ZombieAudioRangeData(0.90f, 1.10f);
        public ZombieAudioRangeData runner = new ZombieAudioRangeData(1.04f, 1.14f);
        public ZombieAudioRangeData howler = new ZombieAudioRangeData(1.02f, 1.12f);
        public ZombieAudioRangeData riot = new ZombieAudioRangeData(0.94f, 1.02f);
        public ZombieAudioRangeData crawler = new ZombieAudioRangeData(0.86f, 0.96f);
        public ZombieAudioRangeData bruiser = new ZombieAudioRangeData(0.72f, 0.82f);
    }

    /// <summary>
    /// UnityEngine.JsonUtility-compatible DTO for Assets/_Project/Data/zombie_audio.json.
    /// Contains only public fields and serializable nested classes (no dictionaries).
    /// </summary>
    [Serializable]
    public sealed class ZombieAudioConfigData
    {
        public int maxConcurrentVocals = 4;
        public int maxConcurrentFootsteps = 8;
        public float globalIdleStaggerSec = 1.8f;
        public float globalChaseStaggerSec = 0.55f;
        public float nightCooldownMultiplier = 0.85f;
        public float combatDisplacementMarginMeters = 2.0f;
        public float lrLeftGain = 0.96f;
        public float lrRightGain = 1.04f;
        public float lrLeftPitch = 0.97f;
        public float lrRightPitch = 1.02f;
        public ZombieAudioCooldownsData cooldowns = new ZombieAudioCooldownsData();
        public ZombieAudioFootstepDistancesData footstepMaxDistances = new ZombieAudioFootstepDistancesData();
        public ZombieAudioVocalDistancesData vocalMaxDistances = new ZombieAudioVocalDistancesData();
        public ZombieAudioOcclusionData occlusion = new ZombieAudioOcclusionData();
        public ZombieAudioPitchRangesData archetypePitchRanges = new ZombieAudioPitchRangesData();
    }

    /// <summary>
    /// Validated immutable audio director configuration parsed from zombie_audio.json via SimpleJsonCodec.
    /// Pure C#, zero UnityEngine references and zero static mutable/reference fields (UAL0010/UAL0013 safe).
    /// </summary>
    public sealed class ZombieAudioConfig
    {
        public const int DefaultMaxConcurrentVocals = 4;
        public const int DefaultMaxConcurrentFootsteps = 8;
        public const float DefaultGlobalIdleStaggerSec = 1.8f;
        public const float DefaultGlobalChaseStaggerSec = 0.55f;
        public const float DefaultNightCooldownMultiplier = 0.85f;
        public const float DefaultCombatDisplacementMarginMeters = 2.0f;

        public int MaxConcurrentVocals { get; private set; } = DefaultMaxConcurrentVocals;
        public int MaxConcurrentFootsteps { get; private set; } = DefaultMaxConcurrentFootsteps;
        public float GlobalIdleStaggerSec { get; private set; } = DefaultGlobalIdleStaggerSec;
        public float GlobalChaseStaggerSec { get; private set; } = DefaultGlobalChaseStaggerSec;
        public float NightCooldownMultiplier { get; private set; } = DefaultNightCooldownMultiplier;
        public float CombatDisplacementMarginMeters { get; private set; } = DefaultCombatDisplacementMarginMeters;

        public float LrLeftGain { get; private set; } = 0.96f;
        public float LrRightGain { get; private set; } = 1.04f;
        public float LrLeftPitch { get; private set; } = 0.97f;
        public float LrRightPitch { get; private set; } = 1.02f;

        public float IdleCooldownMinSec { get; private set; } = 8.0f;
        public float IdleCooldownMaxSec { get; private set; } = 16.0f;
        public float ChaseCooldownMinSec { get; private set; } = 3.5f;
        public float ChaseCooldownMaxSec { get; private set; } = 6.5f;
        public float FeederCooldownMinSec { get; private set; } = 3.0f;
        public float FeederCooldownMaxSec { get; private set; } = 5.5f;
        public float AggroCooldownSec { get; private set; } = 6.0f;
        public float InvestigateCooldownSec { get; private set; } = 5.0f;
        public float PainCooldownSec { get; private set; } = 0.65f;
        public float DoorKnockCooldownSec { get; private set; } = 3.8f;
        public float AttackCooldownSec { get; private set; } = 0.45f;
        public float DeathCooldownSec { get; private set; } = 0.0f;
        public float SleeperWakeCooldownSec { get; private set; } = 4.0f;
        public float HowlerWindupCooldownSec { get; private set; } = 3.0f;
        public float HowlerScreamCooldownSec { get; private set; } = 6.0f;
        public float BruiserRoarCooldownSec { get; private set; } = 5.0f;

        public float PlayerWalkMaxDistance { get; private set; } = 14.0f;
        public float PlayerSprintMaxDistance { get; private set; } = 22.0f;
        public float PlayerCrouchMaxDistance { get; private set; } = 7.0f;
        public float WalkerShuffleMaxDistance { get; private set; } = 17.0f;
        public float RunnerSprintMaxDistance { get; private set; } = 24.0f;
        public float RiotBootMaxDistance { get; private set; } = 24.0f;
        public float BruiserStompMaxDistance { get; private set; } = 32.0f;
        public float BruiserChargeRangeBonusMeters { get; private set; } = 6.0f;
        public float CrawlerScrapeMaxDistance { get; private set; } = 16.0f;
        public float HowlerLightMaxDistance { get; private set; } = 18.0f;
        public float RaiderBootMaxDistance { get; private set; } = 24.0f;

        public float IdleVocalMaxDistance { get; private set; } = 20.0f;
        public float FeederVocalMaxDistance { get; private set; } = 20.0f;
        public float DoorKnockVocalMaxDistance { get; private set; } = 26.0f;
        public float InvestigateVocalMaxDistance { get; private set; } = 26.0f;
        public float PainVocalMaxDistance { get; private set; } = 26.0f;
        public float DeathVocalMaxDistance { get; private set; } = 26.0f;
        public float SleeperWakeVocalMaxDistance { get; private set; } = 30.0f;
        public float HowlerWindupVocalMaxDistance { get; private set; } = 32.0f;
        public float AggroVocalMaxDistance { get; private set; } = 35.0f;
        public float ChaseVocalMaxDistance { get; private set; } = 35.0f;
        public float AttackVocalMaxDistance { get; private set; } = 35.0f;
        public float BruiserRoarVocalMaxDistance { get; private set; } = 52.0f;
        public float HowlerScreamVocalMaxDistance { get; private set; } = 85.0f;

        public float OcclusionOpenCutoffHz { get; private set; } = 22000.0f;
        public float OcclusionOpenVolumeFactor { get; private set; } = 1.0f;
        public float OcclusionSingleWallCutoffHz { get; private set; } = 1650.0f;
        public float OcclusionSingleWallVolumeFactor { get; private set; } = 0.58f;
        public float OcclusionMultiWallCutoffHz { get; private set; } = 950.0f;
        public float OcclusionMultiWallVolumeFactor { get; private set; } = 0.38f;

        public float WalkerPitchMin { get; private set; } = 0.90f;
        public float WalkerPitchMax { get; private set; } = 1.10f;
        public float RunnerPitchMin { get; private set; } = 1.04f;
        public float RunnerPitchMax { get; private set; } = 1.14f;
        public float HowlerPitchMin { get; private set; } = 1.02f;
        public float HowlerPitchMax { get; private set; } = 1.12f;
        public float RiotPitchMin { get; private set; } = 0.94f;
        public float RiotPitchMax { get; private set; } = 1.02f;
        public float CrawlerPitchMin { get; private set; } = 0.86f;
        public float CrawlerPitchMax { get; private set; } = 0.96f;
        public float BruiserPitchMin { get; private set; } = 0.72f;
        public float BruiserPitchMax { get; private set; } = 0.82f;

        public static ZombieAudioConfig Default()
        {
            return new ZombieAudioConfig();
        }

        public static ZombieAudioConfig FromData(ZombieAudioConfigData data)
        {
            if (data == null)
            {
                return Default();
            }

            ZombieAudioCooldownsData cd = data.cooldowns ?? new ZombieAudioCooldownsData();
            ZombieAudioFootstepDistancesData fs = data.footstepMaxDistances ?? new ZombieAudioFootstepDistancesData();
            ZombieAudioVocalDistancesData vc = data.vocalMaxDistances ?? new ZombieAudioVocalDistancesData();
            ZombieAudioOcclusionData oc = data.occlusion ?? new ZombieAudioOcclusionData();
            ZombieAudioPitchRangesData pr = data.archetypePitchRanges ?? new ZombieAudioPitchRangesData();

            NormalizeRange(pr.walker, 0.90f, 1.10f, out float walkerMin, out float walkerMax);
            NormalizeRange(pr.runner, 1.04f, 1.14f, out float runnerMin, out float runnerMax);
            NormalizeRange(pr.howler, 1.02f, 1.12f, out float howlerMin, out float howlerMax);
            NormalizeRange(pr.riot, 0.94f, 1.02f, out float riotMin, out float riotMax);
            NormalizeRange(pr.crawler, 0.86f, 0.96f, out float crawlerMin, out float crawlerMax);
            NormalizeRange(pr.bruiser, 0.72f, 0.82f, out float bruiserMin, out float bruiserMax);

            NormalizeNonNegativePair(cd.idleMinSec, cd.idleMaxSec, 8.0f, 16.0f, out float idleMin, out float idleMax);
            NormalizeNonNegativePair(cd.chaseMinSec, cd.chaseMaxSec, 3.5f, 6.5f, out float chaseMin, out float chaseMax);
            NormalizeNonNegativePair(cd.feederMinSec, cd.feederMaxSec, 3.0f, 5.5f, out float feederMin, out float feederMax);

            return new ZombieAudioConfig
            {
                MaxConcurrentVocals = Math.Clamp(data.maxConcurrentVocals, 0, 64),
                MaxConcurrentFootsteps = Math.Clamp(data.maxConcurrentFootsteps, 0, 64),
                GlobalIdleStaggerSec = SanitizeNonNegative(data.globalIdleStaggerSec, DefaultGlobalIdleStaggerSec),
                GlobalChaseStaggerSec = SanitizeNonNegative(data.globalChaseStaggerSec, DefaultGlobalChaseStaggerSec),
                NightCooldownMultiplier = SanitizePositiveRange(data.nightCooldownMultiplier, 0.1f, 2.0f, DefaultNightCooldownMultiplier),
                CombatDisplacementMarginMeters = SanitizeNonNegative(data.combatDisplacementMarginMeters, DefaultCombatDisplacementMarginMeters),

                LrLeftGain = SimMath.ClampFinite(data.lrLeftGain, 0.1f, 2.0f, 0.96f),
                LrRightGain = SimMath.ClampFinite(data.lrRightGain, 0.1f, 2.0f, 1.04f),
                LrLeftPitch = SimMath.ClampFinite(data.lrLeftPitch, 0.25f, 3.0f, 0.97f),
                LrRightPitch = SimMath.ClampFinite(data.lrRightPitch, 0.25f, 3.0f, 1.02f),

                IdleCooldownMinSec = idleMin,
                IdleCooldownMaxSec = idleMax,
                ChaseCooldownMinSec = chaseMin,
                ChaseCooldownMaxSec = chaseMax,
                FeederCooldownMinSec = feederMin,
                FeederCooldownMaxSec = feederMax,
                AggroCooldownSec = SanitizeNonNegative(cd.aggroSec, 6.0f),
                InvestigateCooldownSec = SanitizeNonNegative(cd.investigateSec, 5.0f),
                PainCooldownSec = SanitizeNonNegative(cd.painSec, 0.65f),
                DoorKnockCooldownSec = SanitizeNonNegative(cd.doorKnockSec, 3.8f),
                AttackCooldownSec = SanitizeNonNegative(cd.attackSec, 0.45f),
                DeathCooldownSec = SanitizeNonNegative(cd.deathSec, 0.0f),
                SleeperWakeCooldownSec = SanitizeNonNegative(cd.sleeperWakeSec, 4.0f),
                HowlerWindupCooldownSec = SanitizeNonNegative(cd.howlerWindupSec, 3.0f),
                HowlerScreamCooldownSec = SanitizeNonNegative(cd.howlerScreamSec, 6.0f),
                BruiserRoarCooldownSec = SanitizeNonNegative(cd.bruiserRoarSec, 5.0f),

                PlayerWalkMaxDistance = SanitizeNonNegative(fs.playerWalk, 14.0f),
                PlayerSprintMaxDistance = SanitizeNonNegative(fs.playerSprint, 22.0f),
                PlayerCrouchMaxDistance = SanitizeNonNegative(fs.playerCrouch, 7.0f),
                WalkerShuffleMaxDistance = SanitizeNonNegative(fs.walkerShuffle, 17.0f),
                RunnerSprintMaxDistance = SanitizeNonNegative(fs.runnerSprint, 24.0f),
                RiotBootMaxDistance = SanitizeNonNegative(fs.riotBoot, 24.0f),
                BruiserStompMaxDistance = SanitizeNonNegative(fs.bruiserStomp, 32.0f),
                BruiserChargeRangeBonusMeters = SanitizeNonNegative(fs.bruiserChargeRangeBonusMeters, 6.0f),
                CrawlerScrapeMaxDistance = SanitizeNonNegative(fs.crawlerScrape, 16.0f),
                HowlerLightMaxDistance = SanitizeNonNegative(fs.howlerLight, 18.0f),
                RaiderBootMaxDistance = SanitizeNonNegative(fs.raiderBoot, 24.0f),

                IdleVocalMaxDistance = SanitizeNonNegative(vc.idle, 20.0f),
                FeederVocalMaxDistance = SanitizeNonNegative(vc.feeder, 20.0f),
                DoorKnockVocalMaxDistance = SanitizeNonNegative(vc.doorKnock, 26.0f),
                InvestigateVocalMaxDistance = SanitizeNonNegative(vc.investigate, 26.0f),
                PainVocalMaxDistance = SanitizeNonNegative(vc.pain, 26.0f),
                DeathVocalMaxDistance = SanitizeNonNegative(vc.death, 26.0f),
                SleeperWakeVocalMaxDistance = SanitizeNonNegative(vc.sleeperWake, 30.0f),
                HowlerWindupVocalMaxDistance = SanitizeNonNegative(vc.howlerWindup, 32.0f),
                AggroVocalMaxDistance = SanitizeNonNegative(vc.aggro, 35.0f),
                ChaseVocalMaxDistance = SanitizeNonNegative(vc.chase, 35.0f),
                AttackVocalMaxDistance = SanitizeNonNegative(vc.attack, 35.0f),
                BruiserRoarVocalMaxDistance = SanitizeNonNegative(vc.bruiserRoar, 52.0f),
                HowlerScreamVocalMaxDistance = SanitizeNonNegative(vc.howlerScream, 85.0f),

                OcclusionOpenCutoffHz = SimMath.ClampFinite(oc.openCutoffHz, 100.0f, 24000.0f, 22000.0f),
                OcclusionOpenVolumeFactor = SimMath.ClampFinite(oc.openVolumeFactor, 0.0f, 1.0f, 1.0f),
                OcclusionSingleWallCutoffHz = SimMath.ClampFinite(oc.singleWallCutoffHz, 100.0f, 24000.0f, 1650.0f),
                OcclusionSingleWallVolumeFactor = SimMath.ClampFinite(oc.singleWallVolumeFactor, 0.0f, 1.0f, 0.58f),
                OcclusionMultiWallCutoffHz = SimMath.ClampFinite(oc.multiWallCutoffHz, 100.0f, 24000.0f, 950.0f),
                OcclusionMultiWallVolumeFactor = SimMath.ClampFinite(oc.multiWallVolumeFactor, 0.0f, 1.0f, 0.38f),

                WalkerPitchMin = walkerMin,
                WalkerPitchMax = walkerMax,
                RunnerPitchMin = runnerMin,
                RunnerPitchMax = runnerMax,
                HowlerPitchMin = howlerMin,
                HowlerPitchMax = howlerMax,
                RiotPitchMin = riotMin,
                RiotPitchMax = riotMax,
                CrawlerPitchMin = crawlerMin,
                CrawlerPitchMax = crawlerMax,
                BruiserPitchMin = bruiserMin,
                BruiserPitchMax = bruiserMax
            };
        }

        public static ZombieAudioConfig ParseConfigJson(string json)
        {
            if (!SimpleJsonCodec.TryParseObject(json, out Dictionary<string, object> root, out string error))
            {
                throw new FormatException("Failed to parse zombie audio config JSON: " + error);
            }

            var data = new ZombieAudioConfigData();

            if (SimpleJsonCodec.TryGetInt(root, "maxConcurrentVocals", out int maxVocals))
                data.maxConcurrentVocals = maxVocals;
            if (SimpleJsonCodec.TryGetInt(root, "maxConcurrentFootsteps", out int maxFootsteps))
                data.maxConcurrentFootsteps = maxFootsteps;
            if (SimpleJsonCodec.TryGetFloat(root, "globalIdleStaggerSec", out float idleStagger))
                data.globalIdleStaggerSec = idleStagger;
            if (SimpleJsonCodec.TryGetFloat(root, "globalChaseStaggerSec", out float chaseStagger))
                data.globalChaseStaggerSec = chaseStagger;
            if (SimpleJsonCodec.TryGetFloat(root, "nightCooldownMultiplier", out float nightMult))
                data.nightCooldownMultiplier = nightMult;
            if (SimpleJsonCodec.TryGetFloat(root, "combatDisplacementMarginMeters", out float combatMargin))
                data.combatDisplacementMarginMeters = combatMargin;
            if (SimpleJsonCodec.TryGetFloat(root, "lrLeftGain", out float lrLeftGain))
                data.lrLeftGain = lrLeftGain;
            if (SimpleJsonCodec.TryGetFloat(root, "lrRightGain", out float lrRightGain))
                data.lrRightGain = lrRightGain;
            if (SimpleJsonCodec.TryGetFloat(root, "lrLeftPitch", out float lrLeftPitch))
                data.lrLeftPitch = lrLeftPitch;
            if (SimpleJsonCodec.TryGetFloat(root, "lrRightPitch", out float lrRightPitch))
                data.lrRightPitch = lrRightPitch;

            if (SimpleJsonCodec.TryGetObject(root, "cooldowns", out Dictionary<string, object> cdObj))
            {
                ZombieAudioCooldownsData cd = data.cooldowns;
                ReadFloat(cdObj, "idleMinSec", ref cd.idleMinSec);
                ReadFloat(cdObj, "idleMaxSec", ref cd.idleMaxSec);
                ReadFloat(cdObj, "chaseMinSec", ref cd.chaseMinSec);
                ReadFloat(cdObj, "chaseMaxSec", ref cd.chaseMaxSec);
                ReadFloat(cdObj, "feederMinSec", ref cd.feederMinSec);
                ReadFloat(cdObj, "feederMaxSec", ref cd.feederMaxSec);
                ReadFloat(cdObj, "aggroSec", ref cd.aggroSec);
                ReadFloat(cdObj, "investigateSec", ref cd.investigateSec);
                ReadFloat(cdObj, "painSec", ref cd.painSec);
                ReadFloat(cdObj, "doorKnockSec", ref cd.doorKnockSec);
                ReadFloat(cdObj, "attackSec", ref cd.attackSec);
                ReadFloat(cdObj, "deathSec", ref cd.deathSec);
                ReadFloat(cdObj, "sleeperWakeSec", ref cd.sleeperWakeSec);
                ReadFloat(cdObj, "howlerWindupSec", ref cd.howlerWindupSec);
                ReadFloat(cdObj, "howlerScreamSec", ref cd.howlerScreamSec);
                ReadFloat(cdObj, "bruiserRoarSec", ref cd.bruiserRoarSec);
            }

            if (SimpleJsonCodec.TryGetObject(root, "footstepMaxDistances", out Dictionary<string, object> fsObj))
            {
                ZombieAudioFootstepDistancesData fs = data.footstepMaxDistances;
                ReadFloat(fsObj, "playerWalk", ref fs.playerWalk);
                ReadFloat(fsObj, "playerSprint", ref fs.playerSprint);
                ReadFloat(fsObj, "playerCrouch", ref fs.playerCrouch);
                ReadFloat(fsObj, "walkerShuffle", ref fs.walkerShuffle);
                ReadFloat(fsObj, "runnerSprint", ref fs.runnerSprint);
                ReadFloat(fsObj, "riotBoot", ref fs.riotBoot);
                ReadFloat(fsObj, "bruiserStomp", ref fs.bruiserStomp);
                ReadFloat(fsObj, "bruiserChargeRangeBonusMeters", ref fs.bruiserChargeRangeBonusMeters);
                ReadFloat(fsObj, "crawlerScrape", ref fs.crawlerScrape);
                ReadFloat(fsObj, "howlerLight", ref fs.howlerLight);
                ReadFloat(fsObj, "raiderBoot", ref fs.raiderBoot);
            }

            if (SimpleJsonCodec.TryGetObject(root, "vocalMaxDistances", out Dictionary<string, object> vcObj))
            {
                ZombieAudioVocalDistancesData vc = data.vocalMaxDistances;
                ReadFloat(vcObj, "idle", ref vc.idle);
                ReadFloat(vcObj, "feeder", ref vc.feeder);
                ReadFloat(vcObj, "doorKnock", ref vc.doorKnock);
                ReadFloat(vcObj, "investigate", ref vc.investigate);
                ReadFloat(vcObj, "pain", ref vc.pain);
                ReadFloat(vcObj, "death", ref vc.death);
                ReadFloat(vcObj, "sleeperWake", ref vc.sleeperWake);
                ReadFloat(vcObj, "howlerWindup", ref vc.howlerWindup);
                ReadFloat(vcObj, "aggro", ref vc.aggro);
                ReadFloat(vcObj, "chase", ref vc.chase);
                ReadFloat(vcObj, "attack", ref vc.attack);
                ReadFloat(vcObj, "bruiserRoar", ref vc.bruiserRoar);
                ReadFloat(vcObj, "howlerScream", ref vc.howlerScream);
            }

            if (SimpleJsonCodec.TryGetObject(root, "occlusion", out Dictionary<string, object> ocObj))
            {
                ZombieAudioOcclusionData oc = data.occlusion;
                ReadFloat(ocObj, "openCutoffHz", ref oc.openCutoffHz);
                ReadFloat(ocObj, "openVolumeFactor", ref oc.openVolumeFactor);
                ReadFloat(ocObj, "singleWallCutoffHz", ref oc.singleWallCutoffHz);
                ReadFloat(ocObj, "singleWallVolumeFactor", ref oc.singleWallVolumeFactor);
                ReadFloat(ocObj, "multiWallCutoffHz", ref oc.multiWallCutoffHz);
                ReadFloat(ocObj, "multiWallVolumeFactor", ref oc.multiWallVolumeFactor);
            }

            if (SimpleJsonCodec.TryGetObject(root, "archetypePitchRanges", out Dictionary<string, object> prObj))
            {
                ZombieAudioPitchRangesData pr = data.archetypePitchRanges;
                ReadRange(prObj, "walker", pr.walker);
                ReadRange(prObj, "runner", pr.runner);
                ReadRange(prObj, "howler", pr.howler);
                ReadRange(prObj, "riot", pr.riot);
                ReadRange(prObj, "crawler", pr.crawler);
                ReadRange(prObj, "bruiser", pr.bruiser);
            }

            return FromData(data);
        }

        private static void ReadFloat(Dictionary<string, object> obj, string key, ref float target)
        {
            if (SimpleJsonCodec.TryGetFloat(obj, key, out float value))
            {
                target = value;
            }
        }

        private static void ReadRange(Dictionary<string, object> parent, string key, ZombieAudioRangeData target)
        {
            if (target == null || !SimpleJsonCodec.TryGetObject(parent, key, out Dictionary<string, object> rangeObj))
            {
                return;
            }

            ReadFloat(rangeObj, "min", ref target.min);
            ReadFloat(rangeObj, "max", ref target.max);
        }

        private static float SanitizeNonNegative(float value, float fallback)
        {
            if (!SimMath.IsFinite(value))
            {
                return fallback;
            }

            return value < 0f ? 0f : value;
        }

        private static float SanitizePositiveRange(float value, float min, float max, float fallback)
        {
            if (!SimMath.IsFinite(value) || value <= 0f)
            {
                return fallback;
            }

            return Math.Clamp(value, min, max);
        }

        private static void NormalizeNonNegativePair(
            float rawMin,
            float rawMax,
            float fallbackMin,
            float fallbackMax,
            out float min,
            out float max)
        {
            min = SanitizeNonNegative(rawMin, fallbackMin);
            max = SanitizeNonNegative(rawMax, fallbackMax);
            if (max < min)
            {
                float swap = min;
                min = max;
                max = swap;
            }
        }

        private static void NormalizeRange(
            ZombieAudioRangeData range,
            float fallbackMin,
            float fallbackMax,
            out float min,
            out float max)
        {
            float rawMin = range != null ? range.min : fallbackMin;
            float rawMax = range != null ? range.max : fallbackMax;
            min = SimMath.ClampFinite(rawMin, 0.25f, 3.0f, fallbackMin);
            max = SimMath.ClampFinite(rawMax, 0.25f, 3.0f, fallbackMax);
            if (max < min)
            {
                float swap = min;
                min = max;
                max = swap;
            }
        }
    }

    /// <summary>
    /// Pure deterministic voice-budget, anti-chorus stagger, cooldown, distance, occlusion,
    /// pitch, L/R micro-variation, and anti-repeat variant director for zombie vocals and footsteps.
    /// Zero UnityEngine references and zero static mutable/reference fields (UAL0010/UAL0013 safe).
    /// </summary>
    public sealed class ZombieAudioDirector
    {
        private const int MinVocalKindValue = (int)ZombieVocalKind.Idle;
        private const int MaxVocalKindValue = (int)ZombieVocalKind.BruiserRoar;
        private const int VocalStreamBaseKey = 0x40000000;
        private const int FootstepStreamBaseKey = 0x20000000;
        private const float DefaultVocalDurationSec = 0.9f;
        private const float DefaultFootstepDurationSec = 0.30f;
        private const double TimingEpsilon = 1e-5;

        private struct ActiveVocalSlot
        {
            public bool Active;
            public int EntityId;
            public ZombieVocalPriority Priority;
            public float DistanceMeters;
            public double StartedAtSec;
            public double ExpiresAtSec;
        }

        private struct ActiveFootstepSlot
        {
            public bool Active;
            public int EntityId;
            public float DistanceMeters;
            public double StartedAtSec;
            public double ExpiresAtSec;
        }

        private struct CooldownEntry
        {
            public double LastEmitSec;
            public float BaseCooldownSec;
            public int EmitCount;
        }

        private struct VariantStreamState
        {
            public uint RngState;
            public int LastVariant;
            public bool HasLast;
        }

        private readonly struct EntityVocalKey : IEquatable<EntityVocalKey>
        {
            public EntityVocalKey(int entityId, ZombieVocalKind kind)
            {
                EntityId = entityId;
                Kind = kind;
            }

            public int EntityId { get; }
            public ZombieVocalKind Kind { get; }

            public bool Equals(EntityVocalKey other)
            {
                return EntityId == other.EntityId && Kind == other.Kind;
            }

            public override bool Equals(object obj)
            {
                return obj is EntityVocalKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    return (EntityId * 397) ^ (int)Kind;
                }
            }
        }

        private readonly ActiveVocalSlot[] _vocalSlots;
        private readonly ActiveFootstepSlot[] _footstepSlots;
        private readonly Dictionary<EntityVocalKey, CooldownEntry> _vocalCooldowns;
        private readonly Dictionary<int, VariantStreamState> _variantStreams;

        private double _lastGlobalIdleVocalSec = double.NegativeInfinity;
        private double _lastGlobalChaseVocalSec = double.NegativeInfinity;

        public ZombieAudioConfig Config { get; }
        public int ActiveVocalCount { get; private set; }
        public int ActiveFootstepCount { get; private set; }

        public ZombieAudioDirector(ZombieAudioConfig config = null)
        {
            Config = config ?? ZombieAudioConfig.Default();
            _vocalSlots = new ActiveVocalSlot[Math.Max(0, Config.MaxConcurrentVocals)];
            _footstepSlots = new ActiveFootstepSlot[Math.Max(0, Config.MaxConcurrentFootsteps)];
            _vocalCooldowns = new Dictionary<EntityVocalKey, CooldownEntry>(32);
            _variantStreams = new Dictionary<int, VariantStreamState>(32);
        }

        public static ZombieAudioConfig ParseConfigJson(string json)
        {
            return ZombieAudioConfig.ParseConfigJson(json);
        }

        public static ZombieVocalPriority GetVocalPriority(ZombieVocalKind kind)
        {
            switch (kind)
            {
                case ZombieVocalKind.HowlerScream:
                case ZombieVocalKind.BruiserRoar:
                    return ZombieVocalPriority.Signature;

                case ZombieVocalKind.Aggro:
                case ZombieVocalKind.Attack:
                case ZombieVocalKind.Death:
                    return ZombieVocalPriority.Combat;

                case ZombieVocalKind.Pain:
                case ZombieVocalKind.SleeperWake:
                case ZombieVocalKind.HowlerWindup:
                    return ZombieVocalPriority.Reaction;

                case ZombieVocalKind.Chase:
                case ZombieVocalKind.Investigate:
                    return ZombieVocalPriority.Chase;

                case ZombieVocalKind.Idle:
                case ZombieVocalKind.Feeder:
                case ZombieVocalKind.DoorKnock:
                default:
                    return ZombieVocalPriority.Ambient;
            }
        }

        public void Reset()
        {
            Array.Clear(_vocalSlots, 0, _vocalSlots.Length);
            Array.Clear(_footstepSlots, 0, _footstepSlots.Length);
            _vocalCooldowns.Clear();
            _variantStreams.Clear();
            ActiveVocalCount = 0;
            ActiveFootstepCount = 0;
            _lastGlobalIdleVocalSec = double.NegativeInfinity;
            _lastGlobalChaseVocalSec = double.NegativeInfinity;
        }

        public void Tick(double nowSec)
        {
            if (!SimMath.IsFinite(nowSec))
            {
                return;
            }

            for (int i = 0; i < _vocalSlots.Length; i++)
            {
                if (_vocalSlots[i].Active && nowSec + TimingEpsilon >= _vocalSlots[i].ExpiresAtSec)
                {
                    _vocalSlots[i] = default;
                    ActiveVocalCount--;
                }
            }

            for (int i = 0; i < _footstepSlots.Length; i++)
            {
                if (_footstepSlots[i].Active && nowSec + TimingEpsilon >= _footstepSlots[i].ExpiresAtSec)
                {
                    _footstepSlots[i] = default;
                    ActiveFootstepCount--;
                }
            }
        }

        public VocalPlayDecision TryAcquireVocal(
            int entityId,
            EnemyArchetype archetype,
            ZombieVocalKind kind,
            float distanceMeters,
            bool isNight,
            double nowSec,
            int variantCount,
            float estimatedDurationSec = DefaultVocalDurationSec)
        {
            ZombieVocalPriority priority = GetVocalPriority(kind);
            float maxDistance = GetVocalMaxDistance(kind);

            if (!SimMath.IsFinite(nowSec))
            {
                return RejectVocal(maxDistance, priority, "invalid_time");
            }

            if (!SimMath.IsFinite(distanceMeters) || distanceMeters < 0f)
            {
                return RejectVocal(maxDistance, priority, "invalid_distance");
            }

            if (variantCount <= 0)
            {
                return RejectVocal(maxDistance, priority, "no_variants");
            }

            Tick(nowSec);

            if (distanceMeters > maxDistance)
            {
                return RejectVocal(maxDistance, priority, "out_of_range");
            }

            if (_vocalSlots.Length == 0)
            {
                return RejectVocal(maxDistance, priority, "pool_disabled");
            }

            var cdKey = new EntityVocalKey(entityId, kind);
            int previousEmitCount = 0;
            if (_vocalCooldowns.TryGetValue(cdKey, out CooldownEntry existingCd))
            {
                previousEmitCount = existingCd.EmitCount;
                double requiredCooldown = existingCd.BaseCooldownSec;
                if (kind == ZombieVocalKind.Idle && isNight)
                {
                    requiredCooldown *= Config.NightCooldownMultiplier;
                }

                if (nowSec - existingCd.LastEmitSec + TimingEpsilon < requiredCooldown)
                {
                    return RejectVocal(maxDistance, priority, "entity_cooldown");
                }
            }

            bool usesIdleStagger =
                kind == ZombieVocalKind.Idle ||
                kind == ZombieVocalKind.Feeder ||
                kind == ZombieVocalKind.DoorKnock;
            bool usesChaseStagger = kind == ZombieVocalKind.Chase;

            if (usesIdleStagger)
            {
                double idleStagger = isNight
                    ? (double)Config.GlobalIdleStaggerSec * Config.NightCooldownMultiplier
                    : Config.GlobalIdleStaggerSec;
                if (nowSec - _lastGlobalIdleVocalSec + TimingEpsilon < idleStagger)
                {
                    return RejectVocal(maxDistance, priority, "global_idle_stagger");
                }
            }
            else if (usesChaseStagger)
            {
                if (nowSec - _lastGlobalChaseVocalSec + TimingEpsilon < Config.GlobalChaseStaggerSec)
                {
                    return RejectVocal(maxDistance, priority, "global_chase_stagger");
                }
            }

            int chosenSlot = -1;
            bool displacedPrevious = false;
            int displacedEntityId = -1;

            for (int i = 0; i < _vocalSlots.Length; i++)
            {
                if (!_vocalSlots[i].Active)
                {
                    chosenSlot = i;
                    break;
                }
            }

            if (chosenSlot < 0)
            {
                int worstIndex = FindWorstVocalSlotIndex();
                ActiveVocalSlot worst = _vocalSlots[worstIndex];

                bool canDisplace = false;
                if (priority > worst.Priority)
                {
                    canDisplace = true;
                }
                else if (priority == worst.Priority &&
                         (priority == ZombieVocalPriority.Combat || priority == ZombieVocalPriority.Signature) &&
                         distanceMeters + Config.CombatDisplacementMarginMeters < worst.DistanceMeters)
                {
                    canDisplace = true;
                }

                if (!canDisplace)
                {
                    return RejectVocal(maxDistance, priority, "voice_pool_full");
                }

                chosenSlot = worstIndex;
                displacedPrevious = true;
                displacedEntityId = worst.EntityId;
            }

            float baseDuration = SimMath.IsFinite(estimatedDurationSec) && estimatedDurationSec > 0f
                ? estimatedDurationSec
                : DefaultVocalDurationSec;
            float pitch = GetArchetypeBasePitch(entityId, archetype);
            // MS2-07: Account for lower archetype pitch (e.g. Bruiser 0.72x plays 1.39x longer in ZseSpatialAudioPool)
            // so the director never recycles an active Bruiser/Crawler vocal slot prematurely under horde load.
            float effectiveDuration = pitch < 1.0f ? baseDuration / Math.Max(0.25f, pitch) : baseDuration;

            _vocalSlots[chosenSlot] = new ActiveVocalSlot
            {
                Active = true,
                EntityId = entityId,
                Priority = priority,
                DistanceMeters = distanceMeters,
                StartedAtSec = nowSec,
                ExpiresAtSec = nowSec + effectiveDuration
            };

            if (!displacedPrevious)
            {
                ActiveVocalCount++;
            }

            int nextEmitCount = previousEmitCount + 1;
            _vocalCooldowns[cdKey] = new CooldownEntry
            {
                LastEmitSec = nowSec,
                BaseCooldownSec = SampleEntityCooldown(entityId, kind, nextEmitCount),
                EmitCount = nextEmitCount
            };

            if (usesIdleStagger)
            {
                _lastGlobalIdleVocalSec = nowSec;
            }
            else if (usesChaseStagger)
            {
                _lastGlobalChaseVocalSec = nowSec;
            }

            int variantIndex = PickNextVariant(MakeVocalStreamKey(archetype, kind), variantCount);

            return new VocalPlayDecision(
                allowed: true,
                voiceSlot: chosenSlot,
                displacedPrevious: displacedPrevious,
                variantIndex: variantIndex,
                pitch: pitch,
                gain: 1.0f,
                maxDistance: maxDistance,
                priority: priority,
                estimatedDurationSec: effectiveDuration,
                displacedEntityId: displacedEntityId,
                rejectReason: string.Empty);
        }

        public FootstepPlayDecision TryAcquireFootstep(
            int entityId,
            FootstepGaitProfile profile,
            float distanceMeters,
            bool isCharging,
            bool isLeftFoot,
            double nowSec,
            int variantCount,
            float estimatedDurationSec = DefaultFootstepDurationSec)
        {
            float maxDistance = GetFootstepMaxDistance(profile, isCharging);

            if (!SimMath.IsFinite(nowSec))
            {
                return RejectFootstep(maxDistance, isLeftFoot, "invalid_time");
            }

            if (!SimMath.IsFinite(distanceMeters) || distanceMeters < 0f)
            {
                return RejectFootstep(maxDistance, isLeftFoot, "invalid_distance");
            }

            if (variantCount <= 0)
            {
                return RejectFootstep(maxDistance, isLeftFoot, "no_variants");
            }

            Tick(nowSec);

            if (distanceMeters > maxDistance)
            {
                return RejectFootstep(maxDistance, isLeftFoot, "out_of_range");
            }

            if (_footstepSlots.Length == 0)
            {
                return RejectFootstep(maxDistance, isLeftFoot, "pool_disabled");
            }

            int chosenSlot = -1;
            bool displacedPrevious = false;
            int displacedEntityId = -1;

            for (int i = 0; i < _footstepSlots.Length; i++)
            {
                if (!_footstepSlots[i].Active)
                {
                    chosenSlot = i;
                    break;
                }
            }

            if (chosenSlot < 0)
            {
                int farthestIndex = FindFarthestFootstepSlotIndex();
                ActiveFootstepSlot farthest = _footstepSlots[farthestIndex];
                if (distanceMeters < farthest.DistanceMeters)
                {
                    chosenSlot = farthestIndex;
                    displacedPrevious = true;
                    displacedEntityId = farthest.EntityId;
                }
                else
                {
                    return RejectFootstep(maxDistance, isLeftFoot, "footstep_pool_full");
                }
            }

            float duration = SimMath.IsFinite(estimatedDurationSec) && estimatedDurationSec > 0f
                ? estimatedDurationSec
                : DefaultFootstepDurationSec;

            _footstepSlots[chosenSlot] = new ActiveFootstepSlot
            {
                Active = true,
                EntityId = entityId,
                DistanceMeters = distanceMeters,
                StartedAtSec = nowSec,
                ExpiresAtSec = nowSec + duration
            };

            if (!displacedPrevious)
            {
                ActiveFootstepCount++;
            }

            int variantIndex = PickNextVariant(MakeFootstepStreamKey(profile), variantCount);
            float gain = isLeftFoot ? Config.LrLeftGain : Config.LrRightGain;
            float pitch = isLeftFoot ? Config.LrLeftPitch : Config.LrRightPitch;

            return new FootstepPlayDecision(
                allowed: true,
                voiceSlot: chosenSlot,
                displacedPrevious: displacedPrevious,
                variantIndex: variantIndex,
                pitch: pitch,
                gain: gain,
                maxDistance: maxDistance,
                isLeftFoot: isLeftFoot,
                displacedEntityId: displacedEntityId,
                rejectReason: string.Empty);
        }

        public void ReleaseVocalSlot(int voiceSlot)
        {
            if (voiceSlot < 0 || voiceSlot >= _vocalSlots.Length)
            {
                return;
            }

            if (_vocalSlots[voiceSlot].Active)
            {
                _vocalSlots[voiceSlot] = default;
                ActiveVocalCount--;
            }
        }

        public void ReleaseFootstepSlot(int voiceSlot)
        {
            if (voiceSlot < 0 || voiceSlot >= _footstepSlots.Length)
            {
                return;
            }

            if (_footstepSlots[voiceSlot].Active)
            {
                _footstepSlots[voiceSlot] = default;
                ActiveFootstepCount--;
            }
        }

        public void NotifyEntityRemoved(int entityId)
        {
            for (int i = 0; i < _vocalSlots.Length; i++)
            {
                if (_vocalSlots[i].Active && _vocalSlots[i].EntityId == entityId)
                {
                    _vocalSlots[i] = default;
                    ActiveVocalCount--;
                }
            }

            for (int i = 0; i < _footstepSlots.Length; i++)
            {
                if (_footstepSlots[i].Active && _footstepSlots[i].EntityId == entityId)
                {
                    _footstepSlots[i] = default;
                    ActiveFootstepCount--;
                }
            }

            for (int k = MinVocalKindValue; k <= MaxVocalKindValue; k++)
            {
                _vocalCooldowns.Remove(new EntityVocalKey(entityId, (ZombieVocalKind)k));
            }
        }

        public float GetVocalMaxDistance(ZombieVocalKind kind)
        {
            switch (kind)
            {
                case ZombieVocalKind.Idle: return Config.IdleVocalMaxDistance;
                case ZombieVocalKind.Feeder: return Config.FeederVocalMaxDistance;
                case ZombieVocalKind.DoorKnock: return Config.DoorKnockVocalMaxDistance;
                case ZombieVocalKind.Investigate: return Config.InvestigateVocalMaxDistance;
                case ZombieVocalKind.Pain: return Config.PainVocalMaxDistance;
                case ZombieVocalKind.Death: return Config.DeathVocalMaxDistance;
                case ZombieVocalKind.SleeperWake: return Config.SleeperWakeVocalMaxDistance;
                case ZombieVocalKind.HowlerWindup: return Config.HowlerWindupVocalMaxDistance;
                case ZombieVocalKind.Aggro: return Config.AggroVocalMaxDistance;
                case ZombieVocalKind.Chase: return Config.ChaseVocalMaxDistance;
                case ZombieVocalKind.Attack: return Config.AttackVocalMaxDistance;
                case ZombieVocalKind.BruiserRoar: return Config.BruiserRoarVocalMaxDistance;
                case ZombieVocalKind.HowlerScream: return Config.HowlerScreamVocalMaxDistance;
                default: return Config.IdleVocalMaxDistance;
            }
        }

        public float GetFootstepMaxDistance(FootstepGaitProfile profile, bool isCharging = false)
        {
            switch (profile)
            {
                case FootstepGaitProfile.PlayerWalk: return Config.PlayerWalkMaxDistance;
                case FootstepGaitProfile.PlayerSprint: return Config.PlayerSprintMaxDistance;
                case FootstepGaitProfile.PlayerCrouch: return Config.PlayerCrouchMaxDistance;
                case FootstepGaitProfile.WalkerShuffle: return Config.WalkerShuffleMaxDistance;
                case FootstepGaitProfile.RunnerSprint: return Config.RunnerSprintMaxDistance;
                case FootstepGaitProfile.RiotBoot: return Config.RiotBootMaxDistance;
                case FootstepGaitProfile.BruiserStomp:
                    return isCharging
                        ? Config.BruiserStompMaxDistance + Config.BruiserChargeRangeBonusMeters
                        : Config.BruiserStompMaxDistance;
                case FootstepGaitProfile.CrawlerScrape: return Config.CrawlerScrapeMaxDistance;
                case FootstepGaitProfile.HowlerLight: return Config.HowlerLightMaxDistance;
                case FootstepGaitProfile.RaiderBoot: return Config.RaiderBootMaxDistance;
                default: return Config.WalkerShuffleMaxDistance;
            }
        }

        public float GetArchetypeBasePitch(int entityId, EnemyArchetype archetype)
        {
            float min;
            float max;
            switch (archetype)
            {
                case EnemyArchetype.Walker:
                    min = Config.WalkerPitchMin;
                    max = Config.WalkerPitchMax;
                    break;
                case EnemyArchetype.Runner:
                    min = Config.RunnerPitchMin;
                    max = Config.RunnerPitchMax;
                    break;
                case EnemyArchetype.Howler:
                    min = Config.HowlerPitchMin;
                    max = Config.HowlerPitchMax;
                    break;
                case EnemyArchetype.Riot:
                    min = Config.RiotPitchMin;
                    max = Config.RiotPitchMax;
                    break;
                case EnemyArchetype.Crawler:
                    min = Config.CrawlerPitchMin;
                    max = Config.CrawlerPitchMax;
                    break;
                case EnemyArchetype.Bruiser:
                    min = Config.BruiserPitchMin;
                    max = Config.BruiserPitchMax;
                    break;
                default:
                    min = Config.WalkerPitchMin;
                    max = Config.WalkerPitchMax;
                    break;
            }

            uint state = DeterministicRng.MixSeed(entityId, 0x7F4A7C15u ^ ((uint)archetype * 0x9E3779B9u));
            float t = (float)DeterministicRng.NextUnitDouble(ref state);
            return min + ((max - min) * t);
        }

        public OcclusionAttenuation ComputeOcclusionAttenuation(int occluderCount)
        {
            int clamped = occluderCount < 0 ? 0 : occluderCount;
            if (clamped == 0)
            {
                return new OcclusionAttenuation(Config.OcclusionOpenCutoffHz, Config.OcclusionOpenVolumeFactor);
            }

            if (clamped == 1)
            {
                return new OcclusionAttenuation(Config.OcclusionSingleWallCutoffHz, Config.OcclusionSingleWallVolumeFactor);
            }

            return new OcclusionAttenuation(Config.OcclusionMultiWallCutoffHz, Config.OcclusionMultiWallVolumeFactor);
        }

        public int PickNextVariant(int streamKey, int variantCount)
        {
            if (variantCount <= 0)
            {
                return -1;
            }

            if (!_variantStreams.TryGetValue(streamKey, out VariantStreamState state))
            {
                state = new VariantStreamState
                {
                    RngState = DeterministicRng.MixSeed(streamKey, 0xA5A53C3Cu),
                    LastVariant = -1,
                    HasLast = false
                };
            }

            int next;
            if (variantCount == 1)
            {
                next = 0;
            }
            else if (!state.HasLast || state.LastVariant < 0 || state.LastVariant >= variantCount)
            {
                next = (int)(DeterministicRng.NextUInt(ref state.RngState) % (uint)variantCount);
            }
            else
            {
                int offset = 1 + (int)(DeterministicRng.NextUInt(ref state.RngState) % (uint)(variantCount - 1));
                next = (state.LastVariant + offset) % variantCount;
            }

            state.LastVariant = next;
            state.HasLast = true;
            _variantStreams[streamKey] = state;
            return next;
        }

        private int FindWorstVocalSlotIndex()
        {
            int worstIndex = 0;
            ActiveVocalSlot worst = _vocalSlots[0];

            for (int i = 1; i < _vocalSlots.Length; i++)
            {
                ActiveVocalSlot candidate = _vocalSlots[i];
                if (candidate.Priority < worst.Priority)
                {
                    worstIndex = i;
                    worst = candidate;
                }
                else if (candidate.Priority == worst.Priority)
                {
                    if (candidate.DistanceMeters > worst.DistanceMeters ||
                        (candidate.DistanceMeters == worst.DistanceMeters && candidate.StartedAtSec < worst.StartedAtSec))
                    {
                        worstIndex = i;
                        worst = candidate;
                    }
                }
            }

            return worstIndex;
        }

        private int FindFarthestFootstepSlotIndex()
        {
            int farthestIndex = 0;
            ActiveFootstepSlot farthest = _footstepSlots[0];

            for (int i = 1; i < _footstepSlots.Length; i++)
            {
                ActiveFootstepSlot candidate = _footstepSlots[i];
                if (candidate.DistanceMeters > farthest.DistanceMeters ||
                    (candidate.DistanceMeters == farthest.DistanceMeters && candidate.StartedAtSec < farthest.StartedAtSec))
                {
                    farthestIndex = i;
                    farthest = candidate;
                }
            }

            return farthestIndex;
        }

        private float SampleEntityCooldown(int entityId, ZombieVocalKind kind, int emitCount)
        {
            switch (kind)
            {
                case ZombieVocalKind.Idle:
                    return SampleJitteredCooldown(entityId, kind, emitCount, Config.IdleCooldownMinSec, Config.IdleCooldownMaxSec);
                case ZombieVocalKind.Chase:
                    return SampleJitteredCooldown(entityId, kind, emitCount, Config.ChaseCooldownMinSec, Config.ChaseCooldownMaxSec);
                case ZombieVocalKind.Feeder:
                    return SampleJitteredCooldown(entityId, kind, emitCount, Config.FeederCooldownMinSec, Config.FeederCooldownMaxSec);
                case ZombieVocalKind.Aggro:
                    return Config.AggroCooldownSec;
                case ZombieVocalKind.Investigate:
                    return Config.InvestigateCooldownSec;
                case ZombieVocalKind.Pain:
                    return Config.PainCooldownSec;
                case ZombieVocalKind.DoorKnock:
                    return Config.DoorKnockCooldownSec;
                case ZombieVocalKind.Attack:
                    return Config.AttackCooldownSec;
                case ZombieVocalKind.Death:
                    return Config.DeathCooldownSec;
                case ZombieVocalKind.SleeperWake:
                    return Config.SleeperWakeCooldownSec;
                case ZombieVocalKind.HowlerWindup:
                    return Config.HowlerWindupCooldownSec;
                case ZombieVocalKind.HowlerScream:
                    return Config.HowlerScreamCooldownSec;
                case ZombieVocalKind.BruiserRoar:
                    return Config.BruiserRoarCooldownSec;
                default:
                    return Config.IdleCooldownMinSec;
            }
        }

        private static float SampleJitteredCooldown(int entityId, ZombieVocalKind kind, int emitCount, float min, float max)
        {
            if (max <= min)
            {
                return min;
            }

            uint salt = 0x517CC1B7u ^ ((uint)kind * 0x85EBCA6Bu) ^ unchecked((uint)emitCount * 0xC2B2AE35u);
            uint state = DeterministicRng.MixSeed(entityId, salt);
            float t = (float)DeterministicRng.NextUnitDouble(ref state);
            return min + ((max - min) * t);
        }

        private static int MakeVocalStreamKey(EnemyArchetype archetype, ZombieVocalKind kind)
        {
            return VocalStreamBaseKey | (((int)archetype & 0xFF) << 8) | ((int)kind & 0xFF);
        }

        private static int MakeFootstepStreamKey(FootstepGaitProfile profile)
        {
            return FootstepStreamBaseKey | ((int)profile & 0xFF);
        }

        private static VocalPlayDecision RejectVocal(float maxDistance, ZombieVocalPriority priority, string reason)
        {
            return new VocalPlayDecision(
                allowed: false,
                voiceSlot: -1,
                displacedPrevious: false,
                variantIndex: -1,
                pitch: 1.0f,
                gain: 0.0f,
                maxDistance: maxDistance,
                priority: priority,
                estimatedDurationSec: 0.0f,
                displacedEntityId: -1,
                rejectReason: reason);
        }

        private static FootstepPlayDecision RejectFootstep(float maxDistance, bool isLeftFoot, string reason)
        {
            return new FootstepPlayDecision(
                allowed: false,
                voiceSlot: -1,
                displacedPrevious: false,
                variantIndex: -1,
                pitch: 1.0f,
                gain: 0.0f,
                maxDistance: maxDistance,
                isLeftFoot: isLeftFoot,
                displacedEntityId: -1,
                rejectReason: reason);
        }
    }
}
