using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    public enum EnemyArchetype
    {
        Walker = 0,
        Runner = 1,
        Howler = 2,
        Riot = 3,
        Crawler = 4,
        Bruiser = 5
    }

    [Flags]
    public enum EnemyArchetypeMask
    {
        None = 0,
        Walker = 1 << 0,
        Runner = 1 << 1,
        Howler = 1 << 2,
        Riot = 1 << 3,
        Crawler = 1 << 4,
        Bruiser = 1 << 5,
        BaseFootSector = Walker | Runner | Bruiser,
        All = Walker | Runner | Howler | Riot | Crawler | Bruiser
    }

    /// <summary>
    /// Stateless helpers for sector-scoped zombie archetype bitmasks.
    /// Zero static reference fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public static class EnemyArchetypeMaskHelper
    {
        public static EnemyArchetypeMask ToMask(EnemyArchetype archetype)
        {
            switch (archetype)
            {
                case EnemyArchetype.Walker: return EnemyArchetypeMask.Walker;
                case EnemyArchetype.Runner: return EnemyArchetypeMask.Runner;
                case EnemyArchetype.Howler: return EnemyArchetypeMask.Howler;
                case EnemyArchetype.Riot: return EnemyArchetypeMask.Riot;
                case EnemyArchetype.Crawler: return EnemyArchetypeMask.Crawler;
                case EnemyArchetype.Bruiser: return EnemyArchetypeMask.Bruiser;
                default: return EnemyArchetypeMask.None;
            }
        }

        public static bool Contains(this EnemyArchetypeMask mask, EnemyArchetype archetype)
        {
            EnemyArchetypeMask bit = ToMask(archetype);
            return bit != EnemyArchetypeMask.None && (mask & bit) == bit;
        }

        public static EnemyArchetypeMask Sanitize(EnemyArchetypeMask mask)
        {
            EnemyArchetypeMask sanitized = mask & EnemyArchetypeMask.All;
            return sanitized == EnemyArchetypeMask.None ? EnemyArchetypeMask.All : sanitized;
        }

        public static bool TryParseName(string raw, out EnemyArchetype archetype)
        {
            archetype = EnemyArchetype.Walker;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            string trimmed = raw.Trim();
            if (trimmed.IndexOf(',') >= 0 ||
                long.TryParse(
                    trimmed,
                    System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out _))
            {
                return false;
            }

            if (!Enum.TryParse(trimmed, ignoreCase: true, out EnemyArchetype parsed) ||
                !Enum.IsDefined(typeof(EnemyArchetype), parsed))
            {
                return false;
            }

            archetype = parsed;
            return true;
        }

        public static EnemyArchetypeMask FromNames(IReadOnlyList<string> names)
        {
            if (names == null || names.Count == 0)
            {
                return EnemyArchetypeMask.All;
            }

            EnemyArchetypeMask combined = EnemyArchetypeMask.None;
            for (int i = 0; i < names.Count; i++)
            {
                string raw = names[i];
                if (!TryParseName(raw, out EnemyArchetype archetype))
                {
                    throw new ArgumentException(
                        $"Invalid zombie archetype name '{raw ?? "<null>"}' at index {i}.",
                        nameof(names));
                }

                combined |= ToMask(archetype);
            }

            return Sanitize(combined);
        }

        public static List<EnemyArchetype> ToCanonicalList(EnemyArchetypeMask mask)
        {
            EnemyArchetypeMask sanitized = Sanitize(mask);
            var list = new List<EnemyArchetype>(6);
            if ((sanitized & EnemyArchetypeMask.Walker) != 0) list.Add(EnemyArchetype.Walker);
            if ((sanitized & EnemyArchetypeMask.Runner) != 0) list.Add(EnemyArchetype.Runner);
            if ((sanitized & EnemyArchetypeMask.Bruiser) != 0) list.Add(EnemyArchetype.Bruiser);
            if ((sanitized & EnemyArchetypeMask.Crawler) != 0) list.Add(EnemyArchetype.Crawler);
            if ((sanitized & EnemyArchetypeMask.Howler) != 0) list.Add(EnemyArchetype.Howler);
            if ((sanitized & EnemyArchetypeMask.Riot) != 0) list.Add(EnemyArchetype.Riot);
            return list;
        }

        public static EnemyArchetype FirstAllowed(EnemyArchetypeMask mask)
        {
            EnemyArchetypeMask sanitized = Sanitize(mask);
            if ((sanitized & EnemyArchetypeMask.Walker) != 0) return EnemyArchetype.Walker;
            if ((sanitized & EnemyArchetypeMask.Runner) != 0) return EnemyArchetype.Runner;
            if ((sanitized & EnemyArchetypeMask.Bruiser) != 0) return EnemyArchetype.Bruiser;
            if ((sanitized & EnemyArchetypeMask.Crawler) != 0) return EnemyArchetype.Crawler;
            if ((sanitized & EnemyArchetypeMask.Howler) != 0) return EnemyArchetype.Howler;
            if ((sanitized & EnemyArchetypeMask.Riot) != 0) return EnemyArchetype.Riot;
            return EnemyArchetype.Walker;
        }

        public static string FormatThreatSummaryDe(EnemyArchetypeMask mask)
        {
            EnemyArchetypeMask sanitized = Sanitize(mask);
            if (sanitized == EnemyArchetypeMask.All)
            {
                return "Alle 6 Typen · inkl. Crawler, Howler, Riot";
            }

            List<EnemyArchetype> list = ToCanonicalList(sanitized);
            var parts = new string[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                parts[i] = list[i].ToString();
            }

            return string.Join(" · ", parts);
        }
    }

    public enum EnemySpecialPhase
    {
        None = 0,
        HowlerWindup = 1,
        HowlerScreamEmit = 2,
        BruiserChargeWindup = 3,
        BruiserCharging = 4,
        BruiserChargeRecovery = 5,
        CrawlerAmbushCrouch = 6,
        DormantResting = 7
    }

    public enum ZombieAmbientTrait
    {
        Standard = 0,
        DormantSleeper = 1,
        Feeder = 2,
        DoorKnocker = 3
    }

    public enum EnemyAiState
    {
        IdlePatrol = 0,
        InvestigateNoise = 1,
        Chase = 2,
        Attack = 3,
        Dead = 4
    }

    [Serializable]
    public sealed class EnemyArchetypeConfigData
    {
        public string archetype = "Walker";
        public string displayName = "Walker";
        public int maxHp = 95;
        public float patrolSpeed = 1.1f;
        public float chaseSpeed = 1.85f;
        public float sightRangeMeters = 14.0f;
        public float sightHalfAngleDegrees = 58.0f;
        public float hearingMultiplier = 1.0f;
        public float attackRangeMeters = 1.85f;
        public int attackDamage = 18;
        public float attackCooldownSeconds = 1.4f;
        public float loseSightGraceSeconds = 4.0f;
        public float investigateTimeoutSeconds = 8.0f;
        public float infectionChanceOnHit = 0.30f;
        public float bodyArmorDamageReduction = 0f;
        public float attackMoveSlowSeconds = 0f;
        public float attackMoveSlowMultiplier = 1.0f;
        public float attackCombatStaminaDrain = 0f;
        public float attackPlayerKnockbackMeters = 0f;
        public float ambushRangeMeters = 0f;
        public float screamWindupSeconds = 0f;
        public float screamNoiseRadiusMeters = 0f;
        public float screamCooldownSeconds = 0f;
        public float screamFrenzyDurationSeconds = 0f;
        public float chargeMinRangeMeters = 0f;
        public float chargeMaxRangeMeters = 0f;
        public float chargeWindupSeconds = 0f;
        public float chargeSpeed = 0f;
        public float chargeDurationSeconds = 0f;
        public float chargeRecoverySeconds = 0f;
        public float chargeCooldownSeconds = 0f;
    }

    public readonly struct AiTargetCandidate
    {
        public int TargetId { get; }
        public CombatFaction Faction { get; }
        public SimVector3 Position { get; }
        public bool IsAlive { get; }
        public bool HasLineOfSight { get; }
        public float ThreatWeight { get; }
        public float SightRangeMultiplier { get; }

        public AiTargetCandidate(
            int targetId,
            CombatFaction faction,
            SimVector3 position,
            bool isAlive,
            bool hasLineOfSight,
            float threatWeight = 1.0f,
            float sightRangeMultiplier = 1.0f)
        {
            TargetId = targetId;
            Faction = faction;
            Position = position;
            IsAlive = isAlive;
            HasLineOfSight = hasLineOfSight;
            ThreatWeight = SimMath.IsFinite(threatWeight) && threatWeight > 0f ? threatWeight : 1.0f;
            SightRangeMultiplier = SimMath.IsFinite(sightRangeMultiplier) && sightRangeMultiplier > 0f ? sightRangeMultiplier : 1.0f;
        }
    }

    [Serializable]
    public sealed class EnemiesConfigData
    {
        public EnemyArchetypeConfigData walker = new EnemyArchetypeConfigData();
        public EnemyArchetypeConfigData runner = new EnemyArchetypeConfigData
        {
            archetype = "Runner",
            displayName = "Runner",
            maxHp = 55,
            patrolSpeed = 1.9f,
            chaseSpeed = 5.2f,
            sightRangeMeters = 18.0f,
            sightHalfAngleDegrees = 68.0f,
            hearingMultiplier = 1.35f,
            attackRangeMeters = 1.75f,
            attackDamage = 15,
            attackCooldownSeconds = 0.95f,
            loseSightGraceSeconds = 5.5f,
            investigateTimeoutSeconds = 10.0f,
            infectionChanceOnHit = 0.42f
        };
        public EnemyArchetypeConfigData howler = EnemyArchetypeConfig.DefaultHowlerData();
        public EnemyArchetypeConfigData riot = EnemyArchetypeConfig.DefaultRiotData();
        public EnemyArchetypeConfigData crawler = EnemyArchetypeConfig.DefaultCrawlerData();
        public EnemyArchetypeConfigData bruiser = EnemyArchetypeConfig.DefaultBruiserData();
        public float raiderFirearmStyleProbability = 0.55f;
        public RaiderStyleConfigData raiderFirearm = RaiderStyleConfig.DefaultFirearmData();
        public RaiderStyleConfigData raiderMelee = RaiderStyleConfig.DefaultMeleeData();
        public RaiderStyleConfigData raiderScout = RaiderStyleConfig.DefaultScoutData();
        public RaiderStyleConfigData raiderBreacher = RaiderStyleConfig.DefaultBreacherData();
        public RaiderStyleConfigData raiderMarksman = RaiderStyleConfig.DefaultMarksmanData();
        public RaiderStyleConfigData raiderLeader = RaiderStyleConfig.DefaultLeaderData();
    }

    public sealed class EnemyArchetypeConfig
    {
        public EnemyArchetype Archetype { get; }
        public string DisplayName { get; }
        public int MaxHp { get; }
        public float PatrolSpeed { get; }
        public float ChaseSpeed { get; }
        public float SightRangeMeters { get; }
        public float SightHalfAngleDegrees { get; }
        public float SightCosThreshold { get; }
        public float HearingMultiplier { get; }
        public float AttackRangeMeters { get; }
        public int AttackDamage { get; }
        public float AttackCooldownSeconds { get; }
        public float LoseSightGraceSeconds { get; }
        public float InvestigateTimeoutSeconds { get; }
        public float InfectionChanceOnHit { get; }
        public float BodyArmorDamageReduction { get; }
        public float AttackMoveSlowSeconds { get; }
        public float AttackMoveSlowMultiplier { get; }
        public float AttackCombatStaminaDrain { get; }
        public float AttackPlayerKnockbackMeters { get; }
        public float AmbushRangeMeters { get; }
        public float ScreamWindupSeconds { get; }
        public float ScreamNoiseRadiusMeters { get; }
        public float ScreamCooldownSeconds { get; }
        public float ScreamFrenzyDurationSeconds { get; }
        public float ChargeMinRangeMeters { get; }
        public float ChargeMaxRangeMeters { get; }
        public float ChargeWindupSeconds { get; }
        public float ChargeSpeed { get; }
        public float ChargeDurationSeconds { get; }
        public float ChargeRecoverySeconds { get; }
        public float ChargeCooldownSeconds { get; }

        private EnemyArchetypeConfig(EnemyArchetypeConfigData data, EnemyArchetype fallbackArchetype)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.maxHp <= 0) throw new ArgumentOutOfRangeException(nameof(data.maxHp));
            if (data.chaseSpeed <= 0f || data.patrolSpeed <= 0f) throw new ArgumentOutOfRangeException(nameof(data.chaseSpeed));
            if (data.attackDamage <= 0 || data.attackCooldownSeconds <= 0f) throw new ArgumentOutOfRangeException(nameof(data.attackDamage));

            Archetype = Enum.TryParse(data.archetype, ignoreCase: true, out EnemyArchetype parsed) ? parsed : fallbackArchetype;
            DisplayName = string.IsNullOrWhiteSpace(data.displayName) ? Archetype.ToString() : data.displayName.Trim();
            MaxHp = data.maxHp;
            PatrolSpeed = data.patrolSpeed;
            ChaseSpeed = data.chaseSpeed;
            SightRangeMeters = Math.Max(1f, data.sightRangeMeters);
            SightHalfAngleDegrees = Math.Clamp(data.sightHalfAngleDegrees, 5f, 180f);
            SightCosThreshold = (float)Math.Cos(SightHalfAngleDegrees * (Math.PI / 180.0));
            HearingMultiplier = Math.Max(0f, data.hearingMultiplier);
            AttackRangeMeters = Math.Max(0.5f, data.attackRangeMeters);
            AttackDamage = data.attackDamage;
            AttackCooldownSeconds = data.attackCooldownSeconds;
            LoseSightGraceSeconds = Math.Max(0.5f, data.loseSightGraceSeconds);
            InvestigateTimeoutSeconds = Math.Max(1.0f, data.investigateTimeoutSeconds);
            InfectionChanceOnHit = Math.Clamp(data.infectionChanceOnHit, 0f, 1f);
            BodyArmorDamageReduction = Math.Clamp(SimMath.SanitizeFinite(data.bodyArmorDamageReduction, 0f), 0f, 0.95f);
            AttackMoveSlowSeconds = Math.Max(0f, SimMath.SanitizeFinite(data.attackMoveSlowSeconds, 0f));
            AttackMoveSlowMultiplier = SimMath.IsFinite(data.attackMoveSlowMultiplier) && data.attackMoveSlowMultiplier > 0f
                ? Math.Clamp(data.attackMoveSlowMultiplier, 0.45f, 1.0f)
                : 1.0f;
            AttackCombatStaminaDrain = Math.Max(0f, SimMath.SanitizeFinite(data.attackCombatStaminaDrain, 0f));
            AttackPlayerKnockbackMeters = Math.Max(0f, SimMath.SanitizeFinite(data.attackPlayerKnockbackMeters, 0f));
            AmbushRangeMeters = Math.Max(0f, SimMath.SanitizeFinite(data.ambushRangeMeters, 0f));
            ScreamWindupSeconds = Math.Max(0f, SimMath.SanitizeFinite(data.screamWindupSeconds, 0f));
            ScreamNoiseRadiusMeters = Math.Max(0f, SimMath.SanitizeFinite(data.screamNoiseRadiusMeters, 0f));
            ScreamCooldownSeconds = Math.Max(0f, SimMath.SanitizeFinite(data.screamCooldownSeconds, 0f));
            ScreamFrenzyDurationSeconds = Math.Max(0f, SimMath.SanitizeFinite(data.screamFrenzyDurationSeconds, 0f));
            ChargeMinRangeMeters = Math.Max(0f, SimMath.SanitizeFinite(data.chargeMinRangeMeters, 0f));
            float rawChargeMax = Math.Max(0f, SimMath.SanitizeFinite(data.chargeMaxRangeMeters, 0f));
            ChargeMaxRangeMeters = rawChargeMax > 0f ? Math.Max(ChargeMinRangeMeters, rawChargeMax) : 0f;
            ChargeWindupSeconds = Math.Max(0f, SimMath.SanitizeFinite(data.chargeWindupSeconds, 0f));
            ChargeSpeed = Math.Max(0f, SimMath.SanitizeFinite(data.chargeSpeed, 0f));
            ChargeDurationSeconds = Math.Max(0f, SimMath.SanitizeFinite(data.chargeDurationSeconds, 0f));
            ChargeRecoverySeconds = Math.Max(0f, SimMath.SanitizeFinite(data.chargeRecoverySeconds, 0f));
            ChargeCooldownSeconds = Math.Max(0f, SimMath.SanitizeFinite(data.chargeCooldownSeconds, 0f));
        }

        public static EnemyArchetypeConfigData DefaultHowlerData() => new EnemyArchetypeConfigData
        {
            archetype = "Howler",
            displayName = "Howler",
            maxHp = 45,
            patrolSpeed = 1.5f,
            chaseSpeed = 3.4f,
            sightRangeMeters = 20.0f,
            sightHalfAngleDegrees = 72.0f,
            hearingMultiplier = 1.45f,
            attackRangeMeters = 1.65f,
            attackDamage = 12,
            attackCooldownSeconds = 1.3f,
            loseSightGraceSeconds = 5.0f,
            investigateTimeoutSeconds = 9.0f,
            infectionChanceOnHit = 0.25f,
            screamWindupSeconds = 1.2f,
            screamNoiseRadiusMeters = 85.0f,
            screamCooldownSeconds = 14.0f,
            screamFrenzyDurationSeconds = 6.0f
        };

        public static EnemyArchetypeConfigData DefaultRiotData() => new EnemyArchetypeConfigData
        {
            archetype = "Riot",
            displayName = "Riot",
            maxHp = 170,
            patrolSpeed = 1.0f,
            chaseSpeed = 1.7f,
            sightRangeMeters = 14.0f,
            sightHalfAngleDegrees = 54.0f,
            hearingMultiplier = 0.95f,
            attackRangeMeters = 1.95f,
            attackDamage = 22,
            attackCooldownSeconds = 1.5f,
            loseSightGraceSeconds = 4.5f,
            investigateTimeoutSeconds = 8.5f,
            infectionChanceOnHit = 0.22f,
            bodyArmorDamageReduction = 0.70f
        };

        public static EnemyArchetypeConfigData DefaultCrawlerData() => new EnemyArchetypeConfigData
        {
            archetype = "Crawler",
            displayName = "Crawler",
            maxHp = 65,
            patrolSpeed = 0.9f,
            chaseSpeed = 2.6f,
            sightRangeMeters = 7.5f,
            sightHalfAngleDegrees = 85.0f,
            hearingMultiplier = 1.15f,
            attackRangeMeters = 1.65f,
            attackDamage = 16,
            attackCooldownSeconds = 1.1f,
            loseSightGraceSeconds = 4.5f,
            investigateTimeoutSeconds = 7.5f,
            infectionChanceOnHit = 0.50f,
            ambushRangeMeters = 5.5f,
            attackMoveSlowSeconds = 1.8f,
            attackMoveSlowMultiplier = 0.58f
        };

        public static EnemyArchetypeConfigData DefaultBruiserData() => new EnemyArchetypeConfigData
        {
            archetype = "Bruiser",
            displayName = "Bruiser",
            maxHp = 240,
            patrolSpeed = 1.0f,
            chaseSpeed = 2.9f,
            sightRangeMeters = 16.0f,
            sightHalfAngleDegrees = 60.0f,
            hearingMultiplier = 1.05f,
            attackRangeMeters = 2.25f,
            attackDamage = 30,
            attackCooldownSeconds = 1.75f,
            loseSightGraceSeconds = 5.5f,
            investigateTimeoutSeconds = 9.5f,
            infectionChanceOnHit = 0.25f,
            attackCombatStaminaDrain = 32.0f,
            attackPlayerKnockbackMeters = 2.4f,
            chargeMinRangeMeters = 5.5f,
            chargeMaxRangeMeters = 16.0f,
            chargeWindupSeconds = 0.75f,
            chargeSpeed = 4.8f,
            chargeDurationSeconds = 2.0f,
            chargeRecoverySeconds = 1.5f,
            chargeCooldownSeconds = 8.0f
        };

        public static EnemyArchetypeConfig FromData(EnemyArchetypeConfigData data, EnemyArchetype fallback) =>
            new EnemyArchetypeConfig(data, fallback);
    }

    public readonly struct ArmorMitigationResult
    {
        public int FinalDamage { get; }
        public bool WasMitigatedByArmor { get; }

        public ArmorMitigationResult(int finalDamage, bool wasMitigatedByArmor)
        {
            FinalDamage = finalDamage;
            WasMitigatedByArmor = wasMitigatedByArmor;
        }
    }

    /// <summary>
    /// Stateless deterministic armor-mitigation rules for armored zombies (e.g. Riot).
    /// Zero static reference fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public static class ZombieArmorMitigationRules
    {
        public const float ArmorPiercingReduction = 0.15f;

        public static bool IsArmorPiercingWeapon(string weaponId)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                return false;
            }

            switch (weaponId.Trim())
            {
                case "gun_dmr_sks":
                case "gun_sniper_308":
                case "gun_shotgun_12g":
                case "melee_crowbar":
                case "melee_sledgehammer":
                case "melee_fire_axe":
                case "melee_pipe_wrench":
                    return true;
                default:
                    return false;
            }
        }

        public static ArmorMitigationResult EvaluateZombieHit(
            EnemyArchetype archetype,
            EnemyArchetypeConfig config,
            int rawDamage,
            CombatHitZone hitZone,
            string weaponId,
            bool isMelee,
            float armorPenetrationBonus = 0f)
        {
            if (rawDamage <= 0)
            {
                return new ArmorMitigationResult(0, false);
            }

            if (hitZone == CombatHitZone.Head || config == null || config.BodyArmorDamageReduction <= 0f)
            {
                return new ArmorMitigationResult(rawDamage, false);
            }

            float safePen = Math.Max(0f, SimMath.SanitizeFinite(armorPenetrationBonus, 0f));
            if (IsArmorPiercingWeapon(weaponId))
            {
                float effectiveReduction = Math.Clamp(ArmorPiercingReduction - safePen, 0f, 0.95f);
                int pierced = Math.Max(1, (int)Math.Round(rawDamage * (1f - effectiveReduction)));
                return new ArmorMitigationResult(pierced, false);
            }

            float reduction = Math.Clamp(config.BodyArmorDamageReduction - safePen, 0f, 0.95f);
            int reduced = Math.Max(1, (int)Math.Round(rawDamage * (1f - reduction)));
            return new ArmorMitigationResult(reduced, reduction > 0.05f);
        }
    }

    public static class EnemyArmorRules
    {
        public static ArmorMitigationResult EvaluateZombieHit(
            EnemyArchetype archetype,
            EnemyArchetypeConfig config,
            int rawDamage,
            CombatHitZone hitZone,
            string weaponId,
            bool isMelee,
            float armorPenetrationBonus = 0f)
        {
            return ZombieArmorMitigationRules.EvaluateZombieHit(
                archetype,
                config,
                rawDamage,
                hitZone,
                weaponId,
                isMelee,
                armorPenetrationBonus);
        }
    }

    public sealed class EnemiesConfig
    {
        public EnemyArchetypeConfig Walker { get; }
        public EnemyArchetypeConfig Runner { get; }
        public EnemyArchetypeConfig Howler { get; }
        public EnemyArchetypeConfig Riot { get; }
        public EnemyArchetypeConfig Crawler { get; }
        public EnemyArchetypeConfig Bruiser { get; }
        public float RaiderFirearmStyleProbability { get; }
        public RaiderStyleConfig RaiderFirearm { get; }
        public RaiderStyleConfig RaiderMelee { get; }
        public RaiderStyleConfig RaiderScout { get; }
        public RaiderStyleConfig RaiderBreacher { get; }
        public RaiderStyleConfig RaiderMarksman { get; }
        public RaiderStyleConfig RaiderLeader { get; }

        public EnemiesConfig(
            EnemyArchetypeConfig walker,
            EnemyArchetypeConfig runner,
            RaiderStyleConfig raiderFirearm = null,
            RaiderStyleConfig raiderMelee = null,
            float raiderFirearmStyleProbability = 0.55f,
            EnemyArchetypeConfig howler = null,
            EnemyArchetypeConfig riot = null,
            EnemyArchetypeConfig crawler = null,
            EnemyArchetypeConfig bruiser = null,
            RaiderStyleConfig raiderScout = null,
            RaiderStyleConfig raiderBreacher = null,
            RaiderStyleConfig raiderMarksman = null,
            RaiderStyleConfig raiderLeader = null)
        {
            Walker = walker ?? throw new ArgumentNullException(nameof(walker));
            Runner = runner ?? throw new ArgumentNullException(nameof(runner));
            Howler = howler ?? EnemyArchetypeConfig.FromData(EnemyArchetypeConfig.DefaultHowlerData(), EnemyArchetype.Howler);
            Riot = riot ?? EnemyArchetypeConfig.FromData(EnemyArchetypeConfig.DefaultRiotData(), EnemyArchetype.Riot);
            Crawler = crawler ?? EnemyArchetypeConfig.FromData(EnemyArchetypeConfig.DefaultCrawlerData(), EnemyArchetype.Crawler);
            Bruiser = bruiser ?? EnemyArchetypeConfig.FromData(EnemyArchetypeConfig.DefaultBruiserData(), EnemyArchetype.Bruiser);
            RaiderFirearm = raiderFirearm ?? RaiderStyleConfig.FromData(RaiderStyleConfig.DefaultFirearmData(), RaiderCombatStyle.FirearmLoud, RaiderRole.Scout);
            RaiderMelee = raiderMelee ?? RaiderStyleConfig.FromData(RaiderStyleConfig.DefaultMeleeData(), RaiderCombatStyle.MeleeStealth, RaiderRole.Breacher);
            RaiderScout = raiderScout ?? RaiderStyleConfig.FromData(RaiderStyleConfig.DefaultScoutData(), RaiderCombatStyle.FirearmLoud, RaiderRole.Scout);
            RaiderBreacher = raiderBreacher ?? RaiderStyleConfig.FromData(RaiderStyleConfig.DefaultBreacherData(), RaiderCombatStyle.FirearmLoud, RaiderRole.Breacher);
            RaiderMarksman = raiderMarksman ?? RaiderStyleConfig.FromData(RaiderStyleConfig.DefaultMarksmanData(), RaiderCombatStyle.FirearmLoud, RaiderRole.Marksman);
            RaiderLeader = raiderLeader ?? RaiderStyleConfig.FromData(RaiderStyleConfig.DefaultLeaderData(), RaiderCombatStyle.FirearmLoud, RaiderRole.Leader);
            RaiderFirearmStyleProbability = Math.Clamp(raiderFirearmStyleProbability, 0f, 1f);
        }

        public EnemyArchetypeConfig Get(EnemyArchetype archetype)
        {
            switch (archetype)
            {
                case EnemyArchetype.Runner:
                    return Runner;
                case EnemyArchetype.Howler:
                    return Howler;
                case EnemyArchetype.Riot:
                    return Riot;
                case EnemyArchetype.Crawler:
                    return Crawler;
                case EnemyArchetype.Bruiser:
                    return Bruiser;
                default:
                    return Walker;
            }
        }

        public RaiderStyleConfig GetRaider(RaiderCombatStyle style) =>
            style == RaiderCombatStyle.FirearmLoud ? RaiderFirearm : RaiderMelee;

        public RaiderStyleConfig GetRaiderByRole(RaiderRole role)
        {
            switch (role)
            {
                case RaiderRole.Breacher:
                    return RaiderBreacher;
                case RaiderRole.Marksman:
                    return RaiderMarksman;
                case RaiderRole.Leader:
                    return RaiderLeader;
                default:
                    return RaiderScout;
            }
        }

        public static EnemiesConfig FromData(EnemiesConfigData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            return new EnemiesConfig(
                EnemyArchetypeConfig.FromData(data.walker, EnemyArchetype.Walker),
                EnemyArchetypeConfig.FromData(data.runner, EnemyArchetype.Runner),
                RaiderStyleConfig.FromData(data.raiderFirearm ?? RaiderStyleConfig.DefaultFirearmData(), RaiderCombatStyle.FirearmLoud, RaiderRole.Scout),
                RaiderStyleConfig.FromData(data.raiderMelee ?? RaiderStyleConfig.DefaultMeleeData(), RaiderCombatStyle.MeleeStealth, RaiderRole.Breacher),
                data.raiderFirearmStyleProbability > 0f ? data.raiderFirearmStyleProbability : 0.55f,
                EnemyArchetypeConfig.FromData(data.howler ?? EnemyArchetypeConfig.DefaultHowlerData(), EnemyArchetype.Howler),
                EnemyArchetypeConfig.FromData(data.riot ?? EnemyArchetypeConfig.DefaultRiotData(), EnemyArchetype.Riot),
                EnemyArchetypeConfig.FromData(data.crawler ?? EnemyArchetypeConfig.DefaultCrawlerData(), EnemyArchetype.Crawler),
                EnemyArchetypeConfig.FromData(data.bruiser ?? EnemyArchetypeConfig.DefaultBruiserData(), EnemyArchetype.Bruiser),
                RaiderStyleConfig.FromData(data.raiderScout ?? RaiderStyleConfig.DefaultScoutData(), RaiderCombatStyle.FirearmLoud, RaiderRole.Scout),
                RaiderStyleConfig.FromData(data.raiderBreacher ?? RaiderStyleConfig.DefaultBreacherData(), RaiderCombatStyle.FirearmLoud, RaiderRole.Breacher),
                RaiderStyleConfig.FromData(data.raiderMarksman ?? RaiderStyleConfig.DefaultMarksmanData(), RaiderCombatStyle.FirearmLoud, RaiderRole.Marksman),
                RaiderStyleConfig.FromData(data.raiderLeader ?? RaiderStyleConfig.DefaultLeaderData(), RaiderCombatStyle.FirearmLoud, RaiderRole.Leader));
        }

        public static EnemiesConfig Default() => FromData(new EnemiesConfigData());
    }

    /// <summary>
    /// Immutable roaming configuration shared by zombie and raider AI agents.
    /// Zero static reference fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public readonly struct RoamBehaviorConfig
    {
        public bool Enabled { get; }
        public float RoamRadiusMeters { get; }
        public float MinStepMeters { get; }
        public float MaxStepMeters { get; }
        public float MinPauseSeconds { get; }
        public float MaxPauseSeconds { get; }
        public bool ReanchorAfterAlert { get; }
        public float WorldMinBoundMeters { get; }
        public float WorldMaxBoundMeters { get; }
        public bool HasWorldBounds => WorldMaxBoundMeters > WorldMinBoundMeters;

        public static RoamBehaviorConfig DefaultOutdoor => new RoamBehaviorConfig(
            enabled: true,
            roamRadiusMeters: 125f,
            minStepMeters: 12f,
            maxStepMeters: 34f,
            minPauseSeconds: 3.0f,
            maxPauseSeconds: 9.0f,
            reanchorAfterAlert: true,
            worldMinBoundMeters: 0f,
            worldMaxBoundMeters: 0f);

        public static RoamBehaviorConfig DefaultIndoor => new RoamBehaviorConfig(
            enabled: true,
            roamRadiusMeters: 18f,
            minStepMeters: 3f,
            maxStepMeters: 9f,
            minPauseSeconds: 3.0f,
            maxPauseSeconds: 9.0f,
            reanchorAfterAlert: true,
            worldMinBoundMeters: 0f,
            worldMaxBoundMeters: 0f);

        public RoamBehaviorConfig(
            bool enabled = true,
            float roamRadiusMeters = 125f,
            float minStepMeters = 12f,
            float maxStepMeters = 34f,
            float minPauseSeconds = 3.0f,
            float maxPauseSeconds = 9.0f,
            bool reanchorAfterAlert = true,
            float worldMinBoundMeters = 0f,
            float worldMaxBoundMeters = 0f)
        {
            Enabled = enabled;
            RoamRadiusMeters = Math.Max(0f, SimMath.SanitizeFinite(roamRadiusMeters, 125f));
            MinStepMeters = Math.Max(0.5f, SimMath.SanitizeFinite(minStepMeters, 12f));
            MaxStepMeters = Math.Max(MinStepMeters, SimMath.SanitizeFinite(maxStepMeters, 34f));
            MinPauseSeconds = Math.Max(0f, SimMath.SanitizeFinite(minPauseSeconds, 3.0f));
            MaxPauseSeconds = Math.Max(MinPauseSeconds, SimMath.SanitizeFinite(maxPauseSeconds, 9.0f));
            ReanchorAfterAlert = reanchorAfterAlert;
            WorldMinBoundMeters = SimMath.SanitizeFinite(worldMinBoundMeters, 0f);
            WorldMaxBoundMeters = SimMath.SanitizeFinite(worldMaxBoundMeters, 0f);
        }

        public RoamBehaviorConfig WithWorldBounds(float minBoundMeters, float maxBoundMeters)
        {
            return new RoamBehaviorConfig(
                Enabled,
                RoamRadiusMeters,
                MinStepMeters,
                MaxStepMeters,
                MinPauseSeconds,
                MaxPauseSeconds,
                ReanchorAfterAlert,
                minBoundMeters,
                maxBoundMeters);
        }
    }

    /// <summary>
    /// Shared deterministic free-roaming motor for zombies and raiders:
    /// handles step waypoints within roam radius, micro-pauses, ambient look targets,
    /// stagnation recovery, world-bounds clamping, re-anchoring after alerts, and optional horde march rally points.
    /// </summary>
    internal sealed class RoamWanderController
    {
        public const float ArrivalRadiusMeters = 1.6f;
        public const float StagnationTimeoutSeconds = 18.0f;
        private const float ProgressEpsilonMeters = 0.35f;
        private const float HordeOffsetMinMeters = 2.0f;
        private const float HordeOffsetMaxMeters = 8.0f;
        private const float HordeRallyRepathThresholdMeters = 6.0f;
        private const float AmbientLookMinMeters = 6.0f;
        private const float AmbientLookMaxMeters = 18.0f;

        private uint _rngState;
        private SimVector3 _homePosition;
        private SimVector3 _anchorPosition;
        private SimVector3 _currentWaypoint;
        private bool _hasWaypoint;
        private bool _isPaused;
        private float _pauseRemainingSeconds;
        private float _stagnationTimerSeconds;
        private float _bestDistanceToWaypoint;
        private SimVector3 _ambientLookTarget;
        private SimVector3 _lastTickPosition;
        private bool _hasLastTickPosition;
        private SimVector3? _hordeMarchTarget;
        private SimVector3 _hordePersonalOffset;

        public RoamBehaviorConfig Config { get; private set; }
        public SimVector3 AnchorPosition => _anchorPosition;
        public SimVector3 CurrentWaypoint => _currentWaypoint;
        public bool IsPaused => _isPaused;
        public SimVector3 AmbientLookTarget => _ambientLookTarget;
        public SimVector3? HordeMarchTarget => _hordeMarchTarget;

        public RoamWanderController(RoamBehaviorConfig config)
        {
            Config = config;
        }

        public void Reset(SimVector3 homePosition, int agentId, uint seedSalt)
        {
            _homePosition = homePosition;
            _anchorPosition = ClampToWorldBounds(homePosition);
            _rngState = DeterministicRng.MixSeed(agentId, seedSalt);
            _currentWaypoint = _anchorPosition;
            _hasWaypoint = false;
            _isPaused = false;
            _pauseRemainingSeconds = 0f;
            _stagnationTimerSeconds = 0f;
            _bestDistanceToWaypoint = float.MaxValue;
            _lastTickPosition = homePosition;
            _hasLastTickPosition = false;
            _hordeMarchTarget = null;
            _hordePersonalOffset = SimVector3.Zero;
            _ambientLookTarget = RollAmbientLookTarget(_anchorPosition);
        }

        public void Configure(RoamBehaviorConfig config, SimVector3? customAnchor = null)
        {
            Config = config;
            if (customAnchor.HasValue && IsFiniteVector(customAnchor.Value))
            {
                _anchorPosition = ClampToWorldBounds(customAnchor.Value);
            }
            else
            {
                _anchorPosition = ClampToWorldBounds(_anchorPosition);
            }

            _hasWaypoint = false;
            _isPaused = false;
            _pauseRemainingSeconds = 0f;
            _stagnationTimerSeconds = 0f;
            _bestDistanceToWaypoint = float.MaxValue;
            _currentWaypoint = _anchorPosition;
            _ambientLookTarget = RollAmbientLookTarget(_anchorPosition);
        }

        public void SetWorldBounds(float minBoundMeters, float maxBoundMeters)
        {
            Config = Config.WithWorldBounds(minBoundMeters, maxBoundMeters);
            _anchorPosition = ClampToWorldBounds(_anchorPosition);
            _currentWaypoint = ClampToWorldBounds(_currentWaypoint);
            _ambientLookTarget = ClampToWorldBounds(_ambientLookTarget);
            if (_hordeMarchTarget.HasValue)
            {
                _hordeMarchTarget = ClampToWorldBounds(_hordeMarchTarget.Value);
            }
        }

        public void OverrideCurrentWaypoint(SimVector3 snappedWaypoint)
        {
            if (!IsFiniteVector(snappedWaypoint))
            {
                return;
            }

            _currentWaypoint = ClampToWorldBounds(snappedWaypoint);
            _hasWaypoint = true;
            _isPaused = false;
            _pauseRemainingSeconds = 0f;
            _stagnationTimerSeconds = 0f;
            _bestDistanceToWaypoint = float.MaxValue;
            _ambientLookTarget = _currentWaypoint;
        }

        public void NotifyWaypointUnreachable()
        {
            _hasWaypoint = false;
            _isPaused = false;
            _pauseRemainingSeconds = 0f;
            _stagnationTimerSeconds = 0f;
            _bestDistanceToWaypoint = float.MaxValue;
        }

        public void SetHordeMarchTarget(SimVector3? rallyPoint)
        {
            if (!rallyPoint.HasValue)
            {
                ClearHordeMarchTarget();
                return;
            }

            if (!IsFiniteVector(rallyPoint.Value))
            {
                return;
            }

            SimVector3 clampedRally = ClampToWorldBounds(rallyPoint.Value);
            bool enteringMarch = !_hordeMarchTarget.HasValue;
            bool rallyShiftedFar = _hordeMarchTarget.HasValue &&
                SimVector3.DistanceXZ(_hordeMarchTarget.Value, clampedRally) >= HordeRallyRepathThresholdMeters;

            if (enteringMarch)
            {
                _hordePersonalOffset = RollHordePersonalOffset();
            }

            _hordeMarchTarget = clampedRally;
            if (enteringMarch || rallyShiftedFar)
            {
                _isPaused = false;
                _pauseRemainingSeconds = 0f;
                _stagnationTimerSeconds = 0f;
                _bestDistanceToWaypoint = float.MaxValue;
                _currentWaypoint = ClampToWorldBounds(clampedRally + _hordePersonalOffset);
                _hasWaypoint = true;
                _ambientLookTarget = _currentWaypoint;
            }
        }

        public void ClearHordeMarchTarget()
        {
            if (!_hordeMarchTarget.HasValue)
            {
                return;
            }

            _hordeMarchTarget = null;
            _hordePersonalOffset = SimVector3.Zero;
            if (Config.ReanchorAfterAlert && _hasLastTickPosition)
            {
                _anchorPosition = ClampToWorldBounds(_lastTickPosition);
            }

            _hasWaypoint = false;
            _isPaused = false;
            _pauseRemainingSeconds = 0f;
            _stagnationTimerSeconds = 0f;
            _bestDistanceToWaypoint = float.MaxValue;
        }

        public void OnAlertEnded(SimVector3 currentPosition)
        {
            if (IsFiniteVector(currentPosition))
            {
                _lastTickPosition = currentPosition;
                _hasLastTickPosition = true;
                if (Config.ReanchorAfterAlert)
                {
                    _anchorPosition = ClampToWorldBounds(currentPosition);
                }
            }

            _hasWaypoint = false;
            _isPaused = false;
            _pauseRemainingSeconds = 0f;
            _stagnationTimerSeconds = 0f;
            _bestDistanceToWaypoint = float.MaxValue;
        }

        public void Tick(
            float dt,
            SimVector3 selfPosition,
            float patrolSpeed,
            out SimVector3 targetDestination,
            out float desiredMoveSpeed,
            out bool isPaused,
            out SimVector3 ambientLookTarget)
        {
            if (IsFiniteVector(selfPosition))
            {
                _lastTickPosition = selfPosition;
                _hasLastTickPosition = true;
            }

            if (_hordeMarchTarget.HasValue)
            {
                TickHordeMarch(dt, selfPosition, patrolSpeed, out targetDestination, out desiredMoveSpeed, out isPaused, out ambientLookTarget);
                return;
            }

            if (!Config.Enabled)
            {
                _isPaused = false;
                _currentWaypoint = _homePosition;
                _ambientLookTarget = _homePosition;
                targetDestination = _homePosition;
                desiredMoveSpeed = patrolSpeed;
                isPaused = false;
                ambientLookTarget = _homePosition;
                return;
            }

            if (_isPaused)
            {
                _pauseRemainingSeconds -= dt;
                if (_pauseRemainingSeconds > 0f)
                {
                    targetDestination = selfPosition;
                    desiredMoveSpeed = 0f;
                    isPaused = true;
                    ambientLookTarget = _ambientLookTarget;
                    return;
                }

                _isPaused = false;
                _pauseRemainingSeconds = 0f;
                SelectNewFreeRoamWaypoint(selfPosition);
            }
            else if (!_hasWaypoint)
            {
                SelectNewFreeRoamWaypoint(selfPosition);
            }

            float distToWp = SimVector3.DistanceXZ(selfPosition, _currentWaypoint);
            if (distToWp <= ArrivalRadiusMeters)
            {
                EnterPause(selfPosition, RollPauseSeconds(Config.MinPauseSeconds, Config.MaxPauseSeconds));
                targetDestination = selfPosition;
                desiredMoveSpeed = 0f;
                isPaused = true;
                ambientLookTarget = _ambientLookTarget;
                return;
            }

            if (distToWp < _bestDistanceToWaypoint - ProgressEpsilonMeters)
            {
                _bestDistanceToWaypoint = distToWp;
                _stagnationTimerSeconds = 0f;
            }
            else
            {
                _stagnationTimerSeconds += dt;
                if (_stagnationTimerSeconds >= StagnationTimeoutSeconds)
                {
                    EnterPause(selfPosition, RollPauseSeconds(Config.MinPauseSeconds, Config.MaxPauseSeconds));
                    targetDestination = selfPosition;
                    desiredMoveSpeed = 0f;
                    isPaused = true;
                    ambientLookTarget = _ambientLookTarget;
                    return;
                }
            }

            targetDestination = _currentWaypoint;
            desiredMoveSpeed = patrolSpeed;
            isPaused = false;
            ambientLookTarget = _currentWaypoint;
        }

        private void TickHordeMarch(
            float dt,
            SimVector3 selfPosition,
            float patrolSpeed,
            out SimVector3 targetDestination,
            out float desiredMoveSpeed,
            out bool isPaused,
            out SimVector3 ambientLookTarget)
        {
            SimVector3 rally = _hordeMarchTarget.Value;

            if (_isPaused)
            {
                _pauseRemainingSeconds -= dt;
                if (_pauseRemainingSeconds > 0f)
                {
                    targetDestination = selfPosition;
                    desiredMoveSpeed = 0f;
                    isPaused = true;
                    ambientLookTarget = _ambientLookTarget;
                    return;
                }

                _isPaused = false;
                _pauseRemainingSeconds = 0f;
                _hordePersonalOffset = RollHordePersonalOffset();
                AssignWaypoint(ClampToWorldBounds(new SimVector3(rally.X + _hordePersonalOffset.X, selfPosition.Y, rally.Z + _hordePersonalOffset.Z)));
            }
            else if (!_hasWaypoint)
            {
                AssignWaypoint(ClampToWorldBounds(new SimVector3(rally.X + _hordePersonalOffset.X, selfPosition.Y, rally.Z + _hordePersonalOffset.Z)));
            }

            float distToWp = SimVector3.DistanceXZ(selfPosition, _currentWaypoint);
            if (distToWp <= ArrivalRadiusMeters)
            {
                float pauseMin = Math.Min(Config.MinPauseSeconds, 2.0f);
                float pauseMax = Math.Max(pauseMin, Math.Min(Config.MaxPauseSeconds, 4.5f));
                EnterPause(selfPosition, RollPauseSeconds(pauseMin, pauseMax));
                targetDestination = selfPosition;
                desiredMoveSpeed = 0f;
                isPaused = true;
                ambientLookTarget = _ambientLookTarget;
                return;
            }

            if (distToWp < _bestDistanceToWaypoint - ProgressEpsilonMeters)
            {
                _bestDistanceToWaypoint = distToWp;
                _stagnationTimerSeconds = 0f;
            }
            else
            {
                _stagnationTimerSeconds += dt;
                if (_stagnationTimerSeconds >= StagnationTimeoutSeconds)
                {
                    _hordePersonalOffset = RollHordePersonalOffset();
                    float pauseMin = Math.Min(Config.MinPauseSeconds, 1.5f);
                    float pauseMax = Math.Max(pauseMin, Math.Min(Config.MaxPauseSeconds, 3.5f));
                    EnterPause(selfPosition, RollPauseSeconds(pauseMin, pauseMax));
                    targetDestination = selfPosition;
                    desiredMoveSpeed = 0f;
                    isPaused = true;
                    ambientLookTarget = _ambientLookTarget;
                    return;
                }
            }

            targetDestination = _currentWaypoint;
            desiredMoveSpeed = patrolSpeed;
            isPaused = false;
            ambientLookTarget = _currentWaypoint;
        }

        private void EnterPause(SimVector3 selfPosition, float durationSeconds)
        {
            _isPaused = true;
            _hasWaypoint = false;
            _pauseRemainingSeconds = Math.Max(0f, durationSeconds);
            _stagnationTimerSeconds = 0f;
            _bestDistanceToWaypoint = float.MaxValue;
            _ambientLookTarget = RollAmbientLookTarget(selfPosition);
        }

        private void SelectNewFreeRoamWaypoint(SimVector3 selfPosition)
        {
            float radius = Config.RoamRadiusMeters;
            if (radius <= 0.1f)
            {
                AssignWaypoint(ClampToWorldBounds(_anchorPosition));
                return;
            }

            float maxStep = Math.Min(Config.MaxStepMeters, Math.Max(Config.MinStepMeters, radius));
            float minStep = Math.Min(Config.MinStepMeters, maxStep);
            float minAcceptableDist = Math.Min(ArrivalRadiusMeters + 0.75f, Math.Max(0.5f, maxStep * 0.4f));

            SimVector3 fromAnchor = new SimVector3(selfPosition.X - _anchorPosition.X, 0f, selfPosition.Z - _anchorPosition.Z);
            float distFromAnchor = SimVector3.DistanceXZ(selfPosition, _anchorPosition);
            bool biasInward = distFromAnchor > radius * 0.72f;
            double inwardAngle = Math.Atan2(-fromAnchor.Z, -fromAnchor.X);

            SimVector3 bestCandidate = _anchorPosition;
            float bestDist = -1f;

            for (int attempt = 0; attempt < 6; attempt++)
            {
                double angle;
                if (biasInward && attempt < 4)
                {
                    double jitter = (DeterministicRng.NextUnitDouble(ref _rngState) * 2.0 - 1.0) * (70.0 * Math.PI / 180.0);
                    angle = inwardAngle + jitter;
                }
                else
                {
                    angle = DeterministicRng.NextUnitDouble(ref _rngState) * Math.PI * 2.0;
                }

                float step = (float)(minStep + DeterministicRng.NextUnitDouble(ref _rngState) * (maxStep - minStep));
                SimVector3 candidate = new SimVector3(
                    selfPosition.X + (float)Math.Cos(angle) * step,
                    selfPosition.Y,
                    selfPosition.Z + (float)Math.Sin(angle) * step);

                float candFromAnchor = SimVector3.DistanceXZ(candidate, _anchorPosition);
                if (candFromAnchor > radius)
                {
                    SimVector3 dir = new SimVector3(candidate.X - _anchorPosition.X, 0f, candidate.Z - _anchorPosition.Z).NormalizedXZ();
                    float pulledRadius = radius * 0.95f;
                    candidate = new SimVector3(
                        _anchorPosition.X + dir.X * pulledRadius,
                        selfPosition.Y,
                        _anchorPosition.Z + dir.Z * pulledRadius);
                }

                candidate = ClampToWorldBounds(candidate);
                float moveDist = SimVector3.DistanceXZ(selfPosition, candidate);
                if (moveDist > bestDist)
                {
                    bestDist = moveDist;
                    bestCandidate = candidate;
                }

                if (moveDist >= minAcceptableDist)
                {
                    AssignWaypoint(candidate);
                    return;
                }
            }

            if (bestDist < minAcceptableDist && Config.HasWorldBounds)
            {
                float center = (Config.WorldMinBoundMeters + Config.WorldMaxBoundMeters) * 0.5f;
                SimVector3 toCenter = new SimVector3(center - selfPosition.X, 0f, center - selfPosition.Z).NormalizedXZ();
                if (!toCenter.Equals(SimVector3.Zero))
                {
                    bestCandidate = ClampToWorldBounds(new SimVector3(
                        selfPosition.X + toCenter.X * minStep,
                        selfPosition.Y,
                        selfPosition.Z + toCenter.Z * minStep));
                }
            }

            AssignWaypoint(bestCandidate);
        }

        private void AssignWaypoint(SimVector3 waypoint)
        {
            _currentWaypoint = waypoint;
            _hasWaypoint = true;
            _stagnationTimerSeconds = 0f;
            _bestDistanceToWaypoint = float.MaxValue;
            _ambientLookTarget = waypoint;
        }

        private float RollPauseSeconds(float minPause, float maxPause)
        {
            if (maxPause <= minPause)
            {
                return Math.Max(0f, minPause);
            }

            return (float)(minPause + DeterministicRng.NextUnitDouble(ref _rngState) * (maxPause - minPause));
        }

        private SimVector3 RollHordePersonalOffset()
        {
            double angle = DeterministicRng.NextUnitDouble(ref _rngState) * Math.PI * 2.0;
            float dist = (float)(HordeOffsetMinMeters + DeterministicRng.NextUnitDouble(ref _rngState) * (HordeOffsetMaxMeters - HordeOffsetMinMeters));
            return new SimVector3((float)Math.Cos(angle) * dist, 0f, (float)Math.Sin(angle) * dist);
        }

        private SimVector3 RollAmbientLookTarget(SimVector3 origin)
        {
            double angle = DeterministicRng.NextUnitDouble(ref _rngState) * Math.PI * 2.0;
            float dist = (float)(AmbientLookMinMeters + DeterministicRng.NextUnitDouble(ref _rngState) * (AmbientLookMaxMeters - AmbientLookMinMeters));
            SimVector3 look = new SimVector3(
                origin.X + (float)Math.Cos(angle) * dist,
                origin.Y,
                origin.Z + (float)Math.Sin(angle) * dist);
            return ClampToWorldBounds(look);
        }

        private SimVector3 ClampToWorldBounds(SimVector3 position)
        {
            if (!Config.HasWorldBounds)
            {
                return position;
            }

            return new SimVector3(
                Math.Clamp(position.X, Config.WorldMinBoundMeters, Config.WorldMaxBoundMeters),
                position.Y,
                Math.Clamp(position.Z, Config.WorldMinBoundMeters, Config.WorldMaxBoundMeters));
        }

        private static bool IsFiniteVector(SimVector3 v) =>
            SimMath.IsFinite(v.X) && SimMath.IsFinite(v.Y) && SimMath.IsFinite(v.Z);
    }

    public readonly struct EnemyTickDecision
    {
        public EnemyAiState State { get; }
        public SimVector3 TargetDestination { get; }
        public float DesiredMoveSpeed { get; }
        public bool ShouldAttackPlayer { get; }
        public bool ShouldAttackTarget { get; }
        public CombatFaction TargetFaction { get; }
        public int TargetEntityId { get; }
        public int AttackDamage { get; }
        public float InfectionChance { get; }
        public bool EnteredChaseThisTick { get; }
        public bool IsRoamingPaused { get; }
        public SimVector3 AmbientLookTarget { get; }
        public EnemySpecialPhase SpecialPhase { get; }
        public bool EmittedHowlerScreamThisTick { get; }
        public float HowlerScreamRadiusMeters { get; }
        public float AttackMoveSlowSeconds { get; }
        public float AttackMoveSlowMultiplier { get; }
        public float AttackCombatStaminaDrain { get; }
        public float AttackPlayerKnockbackMeters { get; }
        public bool IsFrenzied { get; }
        public bool EmittedDoorKnockThisTick { get; }

        public bool ShouldAttackRaider => ShouldAttackTarget && TargetFaction == CombatFaction.Raider;

        public EnemyTickDecision(
            EnemyAiState state,
            SimVector3 targetDestination,
            float desiredMoveSpeed,
            bool shouldAttackPlayer,
            int attackDamage,
            float infectionChance)
            : this(state, targetDestination, desiredMoveSpeed, shouldAttackPlayer, CombatFaction.Player, 0, attackDamage, infectionChance, false, false, targetDestination)
        {
        }

        public EnemyTickDecision(
            EnemyAiState state,
            SimVector3 targetDestination,
            float desiredMoveSpeed,
            bool shouldAttackTarget,
            CombatFaction targetFaction,
            int targetEntityId,
            int attackDamage,
            float infectionChance)
            : this(state, targetDestination, desiredMoveSpeed, shouldAttackTarget, targetFaction, targetEntityId, attackDamage, infectionChance, false, false, targetDestination)
        {
        }

        public EnemyTickDecision(
            EnemyAiState state,
            SimVector3 targetDestination,
            float desiredMoveSpeed,
            bool shouldAttackTarget,
            CombatFaction targetFaction,
            int targetEntityId,
            int attackDamage,
            float infectionChance,
            bool enteredChaseThisTick,
            bool isRoamingPaused,
            SimVector3 ambientLookTarget)
            : this(
                state,
                targetDestination,
                desiredMoveSpeed,
                shouldAttackTarget,
                targetFaction,
                targetEntityId,
                attackDamage,
                infectionChance,
                enteredChaseThisTick,
                isRoamingPaused,
                ambientLookTarget,
                EnemySpecialPhase.None,
                false,
                0f,
                0f,
                1.0f,
                0f,
                0f,
                false,
                false)
        {
        }

        public EnemyTickDecision(
            EnemyAiState state,
            SimVector3 targetDestination,
            float desiredMoveSpeed,
            bool shouldAttackTarget,
            CombatFaction targetFaction,
            int targetEntityId,
            int attackDamage,
            float infectionChance,
            bool enteredChaseThisTick,
            bool isRoamingPaused,
            SimVector3 ambientLookTarget,
            EnemySpecialPhase specialPhase,
            bool emittedHowlerScreamThisTick,
            float howlerScreamRadiusMeters,
            float attackMoveSlowSeconds,
            float attackMoveSlowMultiplier,
            float attackCombatStaminaDrain,
            float attackPlayerKnockbackMeters,
            bool isFrenzied,
            bool emittedDoorKnockThisTick)
        {
            State = state;
            TargetDestination = targetDestination;
            DesiredMoveSpeed = desiredMoveSpeed;
            ShouldAttackTarget = shouldAttackTarget;
            TargetFaction = targetFaction;
            TargetEntityId = targetEntityId;
            ShouldAttackPlayer = shouldAttackTarget && targetFaction == CombatFaction.Player;
            AttackDamage = attackDamage;
            InfectionChance = infectionChance;
            EnteredChaseThisTick = enteredChaseThisTick;
            IsRoamingPaused = isRoamingPaused;
            AmbientLookTarget = ambientLookTarget;
            SpecialPhase = specialPhase;
            EmittedHowlerScreamThisTick = emittedHowlerScreamThisTick;
            HowlerScreamRadiusMeters = howlerScreamRadiusMeters;
            AttackMoveSlowSeconds = attackMoveSlowSeconds;
            AttackMoveSlowMultiplier = attackMoveSlowMultiplier;
            AttackCombatStaminaDrain = attackCombatStaminaDrain;
            AttackPlayerKnockbackMeters = attackPlayerKnockbackMeters;
            IsFrenzied = isFrenzied;
            EmittedDoorKnockThisTick = emittedDoorKnockThisTick;
        }
    }

    /// <summary>
    /// Shared pure-C# multi-floor navigation, target-floor NavMesh sampling tolerance, and 3D arrival rules
    /// (Issue #165: prevents zombies/raiders from flattening noise/target Y onto their own floor or declaring
    /// arrival while still standing directly above/below the sound on another storey).
    /// </summary>
    public static class FloorAwareNavigationRules
    {
        public const float MaxSameFloorVerticalDeltaMeters = 1.6f;
        public const float DefaultFloorSampleRadiusMeters = 1.75f;
        public const float FallbackFloorSampleRadiusMeters = 2.6f;
        public const float FallbackFloorVerticalDeltaMeters = 2.2f;
        public const float CrossFloorInvestigateTimeoutBonusSeconds = 6.0f;

        public static bool IsWithinArrival3D(
            SimVector3 selfPosition,
            SimVector3 targetPosition,
            float horizontalToleranceMeters,
            float maxVerticalDeltaMeters = MaxSameFloorVerticalDeltaMeters)
        {
            if (!SimMath.IsFinite(selfPosition.X) || !SimMath.IsFinite(selfPosition.Y) || !SimMath.IsFinite(selfPosition.Z) ||
                !SimMath.IsFinite(targetPosition.X) || !SimMath.IsFinite(targetPosition.Y) || !SimMath.IsFinite(targetPosition.Z))
            {
                return false;
            }

            float dx = selfPosition.X - targetPosition.X;
            float dz = selfPosition.Z - targetPosition.Z;
            float hTol = Math.Max(0f, horizontalToleranceMeters);
            if ((dx * dx) + (dz * dz) > (hTol * hTol))
            {
                return false;
            }

            return Math.Abs(targetPosition.Y - selfPosition.Y) <= Math.Max(0f, maxVerticalDeltaMeters);
        }

        public static bool IsSampledNavPointOnTargetFloor(
            SimVector3 rawTarget,
            SimVector3 sampledNavPoint,
            float maxVerticalDeltaMeters = MaxSameFloorVerticalDeltaMeters)
        {
            float dy = Math.Abs(sampledNavPoint.Y - rawTarget.Y);
            return SimMath.IsFinite(dy) && dy <= Math.Max(0f, maxVerticalDeltaMeters);
        }

        public static float ComputeFloorAwareInvestigateTimeout(
            float baseTimeoutSeconds,
            SimVector3 selfPosition,
            SimVector3 noisePosition)
        {
            float safeBase = Math.Max(1.0f, SimMath.SanitizeFinite(baseTimeoutSeconds, 8.0f));
            float dy = Math.Abs(noisePosition.Y - selfPosition.Y);
            if (SimMath.IsFinite(dy) && dy > MaxSameFloorVerticalDeltaMeters)
            {
                return Math.Max(safeBase, safeBase + CrossFloorInvestigateTimeoutBonusSeconds);
            }

            return safeBase;
        }

        public static bool HasDestinationChanged3D(
            SimVector3 currentDest,
            SimVector3 desiredDest,
            float horizontalThresholdSq = 0.16f,
            float verticalThresholdMeters = 0.6f)
        {
            float dx = currentDest.X - desiredDest.X;
            float dz = currentDest.Z - desiredDest.Z;
            if ((dx * dx) + (dz * dz) > Math.Max(0f, horizontalThresholdSq))
            {
                return true;
            }

            return Math.Abs(currentDest.Y - desiredDest.Y) > Math.Max(0f, verticalThresholdMeters);
        }
    }

    /// <summary>
    /// Deterministic pure-C# zombie AI state machine (Walker, Runner, Howler, Riot, Crawler, Bruiser) supporting sight cone,
    /// noise perception via <see cref="NoiseEventBus"/>, special archetype phases, ambient traits, chase/attack cooldowns, and death.
    /// </summary>
    public sealed class EnemyAgentState
    {
        public const float MaxMeleeVerticalDeltaMeters = 1.85f;
        private const double NoiseMemorySeconds = 4.0;
        private const float ArrivalToleranceMeters = 1.25f;
        private const uint RoamSeedSalt = 0x5A524F4Du;
        private const float FrenzyChaseSpeedMultiplier = 1.18f;
        private const float DefaultHowlerFrenzySeconds = 6.0f;
        private const float HowlerScreamMinRangeMeters = 2.5f;
        private const float DormantWakeDistanceMeters = 6.0f;
        private const float DormantSightRangeMultiplier = 0.55f;
        private const float FeederSightRangeMultiplier = 0.60f;
        private const float DoorKnockIntervalSeconds = 8.0f;

        private readonly RoamWanderController _roam;
        private float _attackCooldownRemaining;
        private float _loseSightTimerRemaining;
        private float _investigateTimerRemaining;
        private long _lastProcessedNoiseId;
        private bool _enteredChaseViaHerding;
        private long _tickCounter;
        private float _frenzyRemainingSeconds;
        private float _screamWindupRemainingSeconds;
        private float _screamCooldownRemainingSeconds;
        private float _chargeWindupRemainingSeconds;
        private float _chargeActiveRemainingSeconds;
        private float _chargeRecoveryRemainingSeconds;
        private float _chargeCooldownRemainingSeconds;
        private SimVector3 _chargeLockedTargetPosition;
        private SimVector3 _chargeLockedDirection;
        private float _doorKnockTimerSeconds;

        public int EnemyId { get; }
        public EnemyArchetypeConfig Config { get; }
        public EnemyAiState State { get; private set; }
        public int CurrentHp { get; private set; }
        public bool IsDead => State == EnemyAiState.Dead || CurrentHp <= 0;
        public SimVector3 HomePosition { get; }
        public SimVector3 CurrentTargetPosition { get; private set; }
        public long LastHeardNoiseId => _lastProcessedNoiseId;
        public RoamBehaviorConfig RoamConfig => _roam.Config;
        public SimVector3 RoamAnchorPosition => _roam.AnchorPosition;
        public SimVector3 CurrentRoamWaypoint => _roam.CurrentWaypoint;
        public bool IsRoamingPaused => _roam.IsPaused;
        public SimVector3 AmbientLookTarget => _roam.AmbientLookTarget;
        public ZombieAmbientTrait AmbientTrait { get; private set; }
        public bool IsAwakened { get; private set; }
        public bool IsFrenzied => _frenzyRemainingSeconds > 0f;
        public EnemySpecialPhase ActiveSpecialPhase { get; private set; }

        public EnemyAgentState(int enemyId, EnemyArchetypeConfig config, SimVector3 homePosition)
        {
            EnemyId = enemyId;
            Config = config ?? throw new ArgumentNullException(nameof(config));
            HomePosition = homePosition;
            _roam = new RoamWanderController(RoamBehaviorConfig.DefaultOutdoor);
            AmbientTrait = ZombieAmbientTrait.Standard;
            Reset();
        }

        public void Reset()
        {
            CurrentHp = Config.MaxHp;
            State = EnemyAiState.IdlePatrol;
            CurrentTargetPosition = HomePosition;
            _attackCooldownRemaining = 0f;
            _loseSightTimerRemaining = 0f;
            _investigateTimerRemaining = 0f;
            _lastProcessedNoiseId = 0;
            _enteredChaseViaHerding = false;
            _tickCounter = 0;
            _frenzyRemainingSeconds = 0f;
            _screamWindupRemainingSeconds = 0f;
            _screamCooldownRemainingSeconds = 0f;
            _chargeWindupRemainingSeconds = 0f;
            _chargeActiveRemainingSeconds = 0f;
            _chargeRecoveryRemainingSeconds = 0f;
            _chargeCooldownRemainingSeconds = 0f;
            _chargeLockedTargetPosition = HomePosition;
            _chargeLockedDirection = SimVector3.Zero;
            IsAwakened = AmbientTrait != ZombieAmbientTrait.DormantSleeper;
            ActiveSpecialPhase = AmbientTrait == ZombieAmbientTrait.DormantSleeper
                ? EnemySpecialPhase.DormantResting
                : EnemySpecialPhase.None;
            _doorKnockTimerSeconds = AmbientTrait == ZombieAmbientTrait.DoorKnocker
                ? DoorKnockIntervalSeconds
                : 0f;
            _roam.Reset(HomePosition, EnemyId, RoamSeedSalt);
        }

        public void ConfigureAmbientTrait(ZombieAmbientTrait trait)
        {
            AmbientTrait = trait;
            IsAwakened = trait != ZombieAmbientTrait.DormantSleeper;
            ActiveSpecialPhase = trait == ZombieAmbientTrait.DormantSleeper
                ? EnemySpecialPhase.DormantResting
                : EnemySpecialPhase.None;
            _doorKnockTimerSeconds = trait == ZombieAmbientTrait.DoorKnocker
                ? DoorKnockIntervalSeconds
                : 0f;
        }

        public void ApplyFrenzyBoost(float durationSeconds)
        {
            if (IsDead || !SimMath.IsFinite(durationSeconds) || durationSeconds <= 0f)
            {
                return;
            }

            _frenzyRemainingSeconds = Math.Max(_frenzyRemainingSeconds, durationSeconds);
        }

        public void ConfigureRoaming(RoamBehaviorConfig config, SimVector3? customAnchor = null)
        {
            _roam.Configure(config, customAnchor);
        }

        public void SetWorldBounds(float minBoundMeters, float maxBoundMeters)
        {
            _roam.SetWorldBounds(minBoundMeters, maxBoundMeters);
        }

        public void OverrideCurrentRoamWaypoint(SimVector3 snappedNavMeshWaypoint)
        {
            _roam.OverrideCurrentWaypoint(snappedNavMeshWaypoint);
        }

        public void NotifyRoamWaypointUnreachable()
        {
            _roam.NotifyWaypointUnreachable();
        }

        public void SetHordeMarchTarget(SimVector3? rallyPoint)
        {
            _roam.SetHordeMarchTarget(rallyPoint);
        }

        public void ClearHordeMarchTarget()
        {
            _roam.ClearHordeMarchTarget();
        }

        /// <summary>
        /// Pulls a calm or investigating zombie into Chase toward a nearby alert without triggering
        /// cascading EnteredChaseThisTick herding chains.
        /// </summary>
        public bool ReceiveHerdingPull(SimVector3 threatPosition, float graceSecondsMultiplier = 0.75f)
        {
            if (IsDead)
            {
                return false;
            }

            if (State != EnemyAiState.IdlePatrol && State != EnemyAiState.InvestigateNoise)
            {
                return false;
            }

            if (!SimMath.IsFinite(threatPosition.X) || !SimMath.IsFinite(threatPosition.Y) || !SimMath.IsFinite(threatPosition.Z))
            {
                return false;
            }

            WakeUpIfDormant();
            float mul = SimMath.ClampFinite(graceSecondsMultiplier, 0.1f, 2.0f, 0.75f);
            CurrentTargetPosition = threatPosition;
            _loseSightTimerRemaining = Math.Max(0.25f, Config.LoseSightGraceSeconds * mul);
            State = EnemyAiState.Chase;
            _enteredChaseViaHerding = true;
            return true;
        }

        public bool ApplyDamage(int damage, SimVector3 attackerPosition)
        {
            if (IsDead || damage <= 0)
            {
                return false;
            }

            CurrentHp = Math.Max(0, CurrentHp - damage);
            if (CurrentHp <= 0)
            {
                State = EnemyAiState.Dead;
                ActiveSpecialPhase = EnemySpecialPhase.None;
                _screamWindupRemainingSeconds = 0f;
                _chargeWindupRemainingSeconds = 0f;
                _chargeActiveRemainingSeconds = 0f;
                _chargeRecoveryRemainingSeconds = 0f;
                _frenzyRemainingSeconds = 0f;
                return true;
            }

            // Taking damage immediately wakes sleepers and alerts the zombie toward the attacker.
            WakeUpIfDormant();
            CurrentTargetPosition = attackerPosition;
            _loseSightTimerRemaining = Config.LoseSightGraceSeconds;
            _enteredChaseViaHerding = false;
            State = EnemyAiState.Chase;
            return false;
        }

        public bool CanSeePlayer(
            SimVector3 selfPosition,
            SimVector3 selfForwardXZ,
            SimVector3 playerPosition,
            bool hasUnobstructedLineOfSight,
            float sightRangeMultiplier = 1.0f)
        {
            if (!hasUnobstructedLineOfSight)
            {
                return false;
            }

            float mul = SimMath.IsFinite(sightRangeMultiplier) && sightRangeMultiplier > 0f ? sightRangeMultiplier : 1.0f;
            float dist = SimVector3.DistanceXZ(selfPosition, playerPosition);
            if (dist > Config.SightRangeMeters * mul)
            {
                return false;
            }

            // Close proximity (< 2.5m) always detects regardless of facing angle.
            if (dist <= 2.5f)
            {
                return true;
            }

            SimVector3 dirToPlayer = (playerPosition - selfPosition).NormalizedXZ();
            SimVector3 forward = selfForwardXZ.NormalizedXZ();
            if (forward.Equals(SimVector3.Zero))
            {
                return true;
            }

            float dot = SimVector3.DotXZ(forward, dirToPlayer);
            return dot >= Config.SightCosThreshold;
        }

        public EnemyTickDecision Tick(
            double deltaSeconds,
            double currentTimeSeconds,
            SimVector3 selfPosition,
            SimVector3 selfForwardXZ,
            SimVector3 playerPosition,
            bool playerAlive,
            bool hasLineOfSightToPlayer,
            NoiseEventBus noiseBus)
        {
            var singleTarget = new[]
            {
                new AiTargetCandidate(0, CombatFaction.Player, playerPosition, playerAlive, hasLineOfSightToPlayer)
            };

            return TickMultiTarget(
                deltaSeconds,
                currentTimeSeconds,
                selfPosition,
                selfForwardXZ,
                singleTarget,
                noiseBus);
        }

        /// <summary>
        /// 3-faction Zombie AI tick: sees, chases, and attacks both Players and human Raiders,
        /// handles archetype-specific phases (Howler scream, Bruiser charge, Crawler ambush/slow),
        /// ambient traits (DormantSleeper, Feeder, DoorKnocker), and noise perception via <see cref="NoiseEventBus"/>.
        /// </summary>
        public EnemyTickDecision TickMultiTarget(
            double deltaSeconds,
            double currentTimeSeconds,
            SimVector3 selfPosition,
            SimVector3 selfForwardXZ,
            IReadOnlyList<AiTargetCandidate> hostileTargets,
            NoiseEventBus noiseBus)
        {
            if (IsDead)
            {
                ActiveSpecialPhase = EnemySpecialPhase.None;
                return new EnemyTickDecision(EnemyAiState.Dead, selfPosition, 0f, false, CombatFaction.Player, -1, 0, 0f, false, false, selfPosition);
            }

            _tickCounter++;
            EnemyAiState previousState = State;
            float dt = (float)SimMath.SanitizeDelta(deltaSeconds);

            if (_attackCooldownRemaining > 0f)
            {
                _attackCooldownRemaining = Math.Max(0f, _attackCooldownRemaining - dt);
            }

            if (_frenzyRemainingSeconds > 0f)
            {
                _frenzyRemainingSeconds = Math.Max(0f, _frenzyRemainingSeconds - dt);
            }

            if (_screamCooldownRemainingSeconds > 0f && ActiveSpecialPhase != EnemySpecialPhase.HowlerWindup)
            {
                _screamCooldownRemainingSeconds = Math.Max(0f, _screamCooldownRemainingSeconds - dt);
            }

            if (_chargeCooldownRemainingSeconds > 0f &&
                ActiveSpecialPhase != EnemySpecialPhase.BruiserChargeWindup &&
                ActiveSpecialPhase != EnemySpecialPhase.BruiserCharging &&
                ActiveSpecialPhase != EnemySpecialPhase.BruiserChargeRecovery)
            {
                _chargeCooldownRemainingSeconds = Math.Max(0f, _chargeCooldownRemainingSeconds - dt);
            }

            float effectiveChaseSpeed = GetEffectiveChaseSpeed();
            float ambientSightMultiplier = GetAmbientSightMultiplier();

            bool anyLivingTarget = false;
            bool seesTarget = false;
            bool dormantProximityWake = false;
            AiTargetCandidate bestTarget = default;
            float bestDist = float.MaxValue;

            if (hostileTargets != null)
            {
                for (int i = 0; i < hostileTargets.Count; i++)
                {
                    AiTargetCandidate cand = hostileTargets[i];
                    if (!cand.IsAlive || cand.Faction == CombatFaction.Zombie)
                    {
                        continue;
                    }

                    anyLivingTarget = true;
                    float dist = SimVector3.DistanceXZ(selfPosition, cand.Position);
                    if (!IsAwakened && dist < DormantWakeDistanceMeters)
                    {
                        dormantProximityWake = true;
                    }

                    if (!CanSeePlayer(selfPosition, selfForwardXZ, cand.Position, cand.HasLineOfSight, cand.SightRangeMultiplier * ambientSightMultiplier))
                    {
                        continue;
                    }

                    if (!seesTarget || dist < bestDist)
                    {
                        seesTarget = true;
                        bestDist = dist;
                        bestTarget = cand;
                    }
                }
            }

            if (dormantProximityWake || seesTarget)
            {
                WakeUpIfDormant();
            }

            // Active Howler Wind-Up continues until completion (aborted only on death).
            if (ActiveSpecialPhase == EnemySpecialPhase.HowlerWindup)
            {
                if (seesTarget)
                {
                    CurrentTargetPosition = bestTarget.Position;
                    _loseSightTimerRemaining = Config.LoseSightGraceSeconds;
                }

                _screamWindupRemainingSeconds -= dt;
                if (_screamWindupRemainingSeconds <= 0f)
                {
                    _screamWindupRemainingSeconds = 0f;
                    _screamCooldownRemainingSeconds = Config.ScreamCooldownSeconds;
                    ActiveSpecialPhase = EnemySpecialPhase.HowlerScreamEmit;
                    if (noiseBus != null)
                    {
                        noiseBus.Emit(
                            selfPosition,
                            Config.ScreamNoiseRadiusMeters,
                            1.0f,
                            NoiseSourceType.HowlerScream,
                            currentTimeSeconds,
                            _tickCounter,
                            CombatFaction.Zombie,
                            EnemyId);
                    }

                    State = EnemyAiState.Chase;
                    return new EnemyTickDecision(
                        EnemyAiState.Chase,
                        CurrentTargetPosition,
                        0f,
                        false,
                        seesTarget ? bestTarget.Faction : CombatFaction.Player,
                        seesTarget ? bestTarget.TargetId : -1,
                        0,
                        0f,
                        false,
                        false,
                        CurrentTargetPosition,
                        EnemySpecialPhase.HowlerScreamEmit,
                        true,
                        Config.ScreamNoiseRadiusMeters,
                        0f,
                        1.0f,
                        0f,
                        0f,
                        IsFrenzied,
                        false);
                }

                State = EnemyAiState.Chase;
                return new EnemyTickDecision(
                    EnemyAiState.Chase,
                    CurrentTargetPosition,
                    0f,
                    false,
                    seesTarget ? bestTarget.Faction : CombatFaction.Player,
                    seesTarget ? bestTarget.TargetId : -1,
                    0,
                    0f,
                    false,
                    false,
                    CurrentTargetPosition,
                    EnemySpecialPhase.HowlerWindup,
                    false,
                    0f,
                    0f,
                    1.0f,
                    0f,
                    0f,
                    IsFrenzied,
                    false);
            }

            if (ActiveSpecialPhase == EnemySpecialPhase.HowlerScreamEmit)
            {
                ActiveSpecialPhase = EnemySpecialPhase.None;
            }

            // Active Bruiser Charge State Machine: Windup -> Charging -> Recovery.
            if (ActiveSpecialPhase == EnemySpecialPhase.BruiserChargeWindup)
            {
                _chargeWindupRemainingSeconds -= dt;
                if (_chargeWindupRemainingSeconds > 0f)
                {
                    State = EnemyAiState.Chase;
                    return new EnemyTickDecision(
                        EnemyAiState.Chase,
                        _chargeLockedTargetPosition,
                        0f,
                        false,
                        seesTarget ? bestTarget.Faction : CombatFaction.Player,
                        seesTarget ? bestTarget.TargetId : -1,
                        0,
                        0f,
                        false,
                        false,
                        _chargeLockedTargetPosition,
                        EnemySpecialPhase.BruiserChargeWindup,
                        false,
                        0f,
                        0f,
                        1.0f,
                        0f,
                        0f,
                        IsFrenzied,
                        false);
                }

                _chargeWindupRemainingSeconds = 0f;
                _chargeActiveRemainingSeconds = Config.ChargeDurationSeconds;
                ActiveSpecialPhase = EnemySpecialPhase.BruiserCharging;
                State = EnemyAiState.Chase;
                return new EnemyTickDecision(
                    EnemyAiState.Chase,
                    GetChargeDestination(selfPosition),
                    Config.ChargeSpeed,
                    false,
                    seesTarget ? bestTarget.Faction : CombatFaction.Player,
                    seesTarget ? bestTarget.TargetId : -1,
                    0,
                    0f,
                    false,
                    false,
                    _chargeLockedTargetPosition,
                    EnemySpecialPhase.BruiserCharging,
                    false,
                    0f,
                    0f,
                    1.0f,
                    0f,
                    0f,
                    IsFrenzied,
                    false);
            }

            if (ActiveSpecialPhase == EnemySpecialPhase.BruiserCharging)
            {
                if (seesTarget &&
                    bestDist <= Config.AttackRangeMeters &&
                    IsWithinMeleeVerticalReach(selfPosition, bestTarget.Position))
                {
                    _chargeActiveRemainingSeconds = 0f;
                    _chargeRecoveryRemainingSeconds = Config.ChargeRecoverySeconds;
                    _chargeCooldownRemainingSeconds = Config.ChargeCooldownSeconds;
                    _attackCooldownRemaining = Config.AttackCooldownSeconds;
                    ActiveSpecialPhase = EnemySpecialPhase.BruiserChargeRecovery;
                    State = EnemyAiState.Attack;
                    bool isPlayerTarget = bestTarget.Faction == CombatFaction.Player;
                    return new EnemyTickDecision(
                        EnemyAiState.Attack,
                        bestTarget.Position,
                        Config.ChargeSpeed,
                        true,
                        bestTarget.Faction,
                        bestTarget.TargetId,
                        Config.AttackDamage,
                        isPlayerTarget ? Config.InfectionChanceOnHit : 0f,
                        false,
                        false,
                        bestTarget.Position,
                        EnemySpecialPhase.BruiserCharging,
                        false,
                        0f,
                        0f,
                        1.0f,
                        isPlayerTarget ? Config.AttackCombatStaminaDrain : 0f,
                        isPlayerTarget ? Config.AttackPlayerKnockbackMeters : 0f,
                        IsFrenzied,
                        false);
                }

                _chargeActiveRemainingSeconds -= dt;
                if (_chargeActiveRemainingSeconds <= 0f)
                {
                    _chargeActiveRemainingSeconds = 0f;
                    _chargeRecoveryRemainingSeconds = Config.ChargeRecoverySeconds;
                    _chargeCooldownRemainingSeconds = Config.ChargeCooldownSeconds;
                    ActiveSpecialPhase = EnemySpecialPhase.BruiserChargeRecovery;
                    State = EnemyAiState.Chase;
                    return new EnemyTickDecision(
                        EnemyAiState.Chase,
                        selfPosition,
                        0f,
                        false,
                        CombatFaction.Player,
                        -1,
                        0,
                        0f,
                        false,
                        false,
                        _chargeLockedTargetPosition,
                        EnemySpecialPhase.BruiserChargeRecovery,
                        false,
                        0f,
                        0f,
                        1.0f,
                        0f,
                        0f,
                        IsFrenzied,
                        false);
                }

                State = EnemyAiState.Chase;
                return new EnemyTickDecision(
                    EnemyAiState.Chase,
                    GetChargeDestination(selfPosition),
                    Config.ChargeSpeed,
                    false,
                    seesTarget ? bestTarget.Faction : CombatFaction.Player,
                    seesTarget ? bestTarget.TargetId : -1,
                    0,
                    0f,
                    false,
                    false,
                    _chargeLockedTargetPosition,
                    EnemySpecialPhase.BruiserCharging,
                    false,
                    0f,
                    0f,
                    1.0f,
                    0f,
                    0f,
                    IsFrenzied,
                    false);
            }

            if (ActiveSpecialPhase == EnemySpecialPhase.BruiserChargeRecovery)
            {
                _chargeRecoveryRemainingSeconds -= dt;
                if (_chargeRecoveryRemainingSeconds > 0f)
                {
                    State = EnemyAiState.Chase;
                    return new EnemyTickDecision(
                        EnemyAiState.Chase,
                        selfPosition,
                        0f,
                        false,
                        seesTarget ? bestTarget.Faction : CombatFaction.Player,
                        seesTarget ? bestTarget.TargetId : -1,
                        0,
                        0f,
                        false,
                        false,
                        CurrentTargetPosition,
                        EnemySpecialPhase.BruiserChargeRecovery,
                        false,
                        0f,
                        0f,
                        1.0f,
                        0f,
                        0f,
                        IsFrenzied,
                        false);
                }

                _chargeRecoveryRemainingSeconds = 0f;
                ActiveSpecialPhase = EnemySpecialPhase.None;
            }

            // 1) Sight has highest priority (closest visible Player or Raider)
            if (seesTarget)
            {
                bool enteredChase = (previousState == EnemyAiState.IdlePatrol || previousState == EnemyAiState.InvestigateNoise) &&
                    !_enteredChaseViaHerding;
                _enteredChaseViaHerding = false;
                CurrentTargetPosition = bestTarget.Position;
                _loseSightTimerRemaining = Config.LoseSightGraceSeconds;
                ActiveSpecialPhase = EnemySpecialPhase.None;

                // Howler scream trigger when spotting a target beyond 2.5m off cooldown.
                if (Config.Archetype == EnemyArchetype.Howler &&
                    Config.ScreamWindupSeconds > 0f &&
                    Config.ScreamNoiseRadiusMeters > 0f &&
                    bestDist > HowlerScreamMinRangeMeters &&
                    _screamCooldownRemainingSeconds <= 0f)
                {
                    _screamWindupRemainingSeconds = Config.ScreamWindupSeconds;
                    ActiveSpecialPhase = EnemySpecialPhase.HowlerWindup;
                    State = EnemyAiState.Chase;
                    return new EnemyTickDecision(
                        EnemyAiState.Chase,
                        bestTarget.Position,
                        0f,
                        false,
                        bestTarget.Faction,
                        bestTarget.TargetId,
                        0,
                        0f,
                        enteredChase,
                        false,
                        bestTarget.Position,
                        EnemySpecialPhase.HowlerWindup,
                        false,
                        0f,
                        0f,
                        1.0f,
                        0f,
                        0f,
                        IsFrenzied,
                        false);
                }

                // Bruiser charge trigger when spotting a target inside [ChargeMinRange, ChargeMaxRange].
                if (Config.Archetype == EnemyArchetype.Bruiser &&
                    Config.ChargeSpeed > 0f &&
                    Config.ChargeDurationSeconds > 0f &&
                    Config.ChargeWindupSeconds > 0f &&
                    _chargeCooldownRemainingSeconds <= 0f &&
                    bestDist >= Config.ChargeMinRangeMeters &&
                    bestDist <= Config.ChargeMaxRangeMeters)
                {
                    _chargeLockedTargetPosition = bestTarget.Position;
                    SimVector3 dir = (bestTarget.Position - selfPosition).NormalizedXZ();
                    if (dir.Equals(SimVector3.Zero))
                    {
                        dir = selfForwardXZ.NormalizedXZ();
                    }

                    _chargeLockedDirection = dir;
                    _chargeWindupRemainingSeconds = Config.ChargeWindupSeconds;
                    ActiveSpecialPhase = EnemySpecialPhase.BruiserChargeWindup;
                    State = EnemyAiState.Chase;
                    return new EnemyTickDecision(
                        EnemyAiState.Chase,
                        _chargeLockedTargetPosition,
                        0f,
                        false,
                        bestTarget.Faction,
                        bestTarget.TargetId,
                        0,
                        0f,
                        enteredChase,
                        false,
                        _chargeLockedTargetPosition,
                        EnemySpecialPhase.BruiserChargeWindup,
                        false,
                        0f,
                        0f,
                        1.0f,
                        0f,
                        0f,
                        IsFrenzied,
                        false);
                }

                if (bestDist <= Config.AttackRangeMeters &&
                    IsWithinMeleeVerticalReach(selfPosition, bestTarget.Position))
                {
                    State = EnemyAiState.Attack;
                    bool performAttack = false;
                    if (_attackCooldownRemaining <= 0f)
                    {
                        performAttack = true;
                        _attackCooldownRemaining = Config.AttackCooldownSeconds;
                    }

                    bool isPlayerTarget = bestTarget.Faction == CombatFaction.Player;
                    float infectionChance = performAttack && isPlayerTarget
                        ? Config.InfectionChanceOnHit
                        : 0f;
                    float slowSeconds = performAttack && isPlayerTarget ? Config.AttackMoveSlowSeconds : 0f;
                    float slowMultiplier = performAttack && isPlayerTarget ? Config.AttackMoveSlowMultiplier : 1.0f;
                    float staminaDrain = performAttack && isPlayerTarget ? Config.AttackCombatStaminaDrain : 0f;
                    float knockbackMeters = performAttack && isPlayerTarget ? Config.AttackPlayerKnockbackMeters : 0f;

                    return new EnemyTickDecision(
                        EnemyAiState.Attack,
                        bestTarget.Position,
                        effectiveChaseSpeed,
                        performAttack,
                        bestTarget.Faction,
                        bestTarget.TargetId,
                        performAttack ? Config.AttackDamage : 0,
                        infectionChance,
                        enteredChase,
                        false,
                        bestTarget.Position,
                        EnemySpecialPhase.None,
                        false,
                        0f,
                        slowSeconds,
                        slowMultiplier,
                        staminaDrain,
                        knockbackMeters,
                        IsFrenzied,
                        false);
                }

                State = EnemyAiState.Chase;
                return new EnemyTickDecision(
                    EnemyAiState.Chase,
                    bestTarget.Position,
                    effectiveChaseSpeed,
                    false,
                    bestTarget.Faction,
                    bestTarget.TargetId,
                    0,
                    0f,
                    enteredChase,
                    false,
                    bestTarget.Position,
                    EnemySpecialPhase.None,
                    false,
                    0f,
                    0f,
                    1.0f,
                    0f,
                    0f,
                    IsFrenzied,
                    false);
            }

            // 2) Check noise bus if not actively seeing any living target (reacts to Player, Raider, and other Howlers!)
            if (noiseBus != null &&
                noiseBus.TryFindStrongestAudibleEvent(
                    selfPosition,
                    currentTimeSeconds,
                    NoiseMemorySeconds,
                    Config.HearingMultiplier,
                    out NoiseEvent heard) &&
                heard.Id != _lastProcessedNoiseId)
            {
                _lastProcessedNoiseId = heard.Id;
                if (heard.SourceType == NoiseSourceType.HowlerScream)
                {
                    if (heard.SourceEntityId != EnemyId)
                    {
                        WakeUpIfDormant();
                        CurrentTargetPosition = heard.Position;
                        _loseSightTimerRemaining = Math.Max(_loseSightTimerRemaining, Config.LoseSightGraceSeconds);
                        _enteredChaseViaHerding = false;
                        State = EnemyAiState.Chase;
                        ApplyFrenzyBoost(DefaultHowlerFrenzySeconds);
                        effectiveChaseSpeed = GetEffectiveChaseSpeed();
                    }
                }
                else
                {
                    WakeUpIfDormant();
                    CurrentTargetPosition = heard.Position;
                    _investigateTimerRemaining = FloorAwareNavigationRules.ComputeFloorAwareInvestigateTimeout(
                        Config.InvestigateTimeoutSeconds,
                        selfPosition,
                        heard.Position);
                    if (State != EnemyAiState.Chase)
                    {
                        _enteredChaseViaHerding = false;
                        State = EnemyAiState.InvestigateNoise;
                    }
                }
            }

            // 3) State continuation when sight is lost
            if (State == EnemyAiState.Chase || State == EnemyAiState.Attack)
            {
                if (!anyLivingTarget)
                {
                    _enteredChaseViaHerding = false;
                    State = EnemyAiState.IdlePatrol;
                    _roam.OnAlertEnded(selfPosition);
                }
                else
                {
                    _loseSightTimerRemaining -= dt;
                    if (_loseSightTimerRemaining <= 0f)
                    {
                        _enteredChaseViaHerding = false;
                        State = EnemyAiState.InvestigateNoise;
                        _investigateTimerRemaining = FloorAwareNavigationRules.ComputeFloorAwareInvestigateTimeout(
                            Config.InvestigateTimeoutSeconds * 0.6f,
                            selfPosition,
                            CurrentTargetPosition);
                    }
                    else
                    {
                        State = EnemyAiState.Chase;
                        ActiveSpecialPhase = EnemySpecialPhase.None;
                        return new EnemyTickDecision(
                            EnemyAiState.Chase,
                            CurrentTargetPosition,
                            effectiveChaseSpeed,
                            false,
                            CombatFaction.Player,
                            -1,
                            0,
                            0f,
                            false,
                            false,
                            CurrentTargetPosition,
                            EnemySpecialPhase.None,
                            false,
                            0f,
                            0f,
                            1.0f,
                            0f,
                            0f,
                            IsFrenzied,
                            false);
                    }
                }
            }

            if (State == EnemyAiState.InvestigateNoise)
            {
                _investigateTimerRemaining -= dt;
                bool arrived = FloorAwareNavigationRules.IsWithinArrival3D(
                    selfPosition,
                    CurrentTargetPosition,
                    ArrivalToleranceMeters,
                    FloorAwareNavigationRules.MaxSameFloorVerticalDeltaMeters);
                if (_investigateTimerRemaining <= 0f || arrived)
                {
                    _enteredChaseViaHerding = false;
                    State = EnemyAiState.IdlePatrol;
                    _roam.OnAlertEnded(selfPosition);
                }
                else
                {
                    float investigateSpeed = Config.Archetype == EnemyArchetype.Runner ? effectiveChaseSpeed * 0.85f : effectiveChaseSpeed * 0.9f;
                    ActiveSpecialPhase = EnemySpecialPhase.None;
                    return new EnemyTickDecision(
                        EnemyAiState.InvestigateNoise,
                        CurrentTargetPosition,
                        investigateSpeed,
                        false,
                        CombatFaction.Player,
                        -1,
                        0,
                        0f,
                        false,
                        false,
                        CurrentTargetPosition,
                        EnemySpecialPhase.None,
                        false,
                        0f,
                        0f,
                        1.0f,
                        0f,
                        0f,
                        IsFrenzied,
                        false);
                }
            }

            // DormantSleeper stays completely still until awakened by proximity, sight, noise, damage, or herding.
            if (!IsAwakened)
            {
                _enteredChaseViaHerding = false;
                State = EnemyAiState.IdlePatrol;
                ActiveSpecialPhase = EnemySpecialPhase.DormantResting;
                CurrentTargetPosition = selfPosition;
                return new EnemyTickDecision(
                    EnemyAiState.IdlePatrol,
                    selfPosition,
                    0f,
                    false,
                    CombatFaction.Player,
                    -1,
                    0,
                    0f,
                    false,
                    true,
                    selfPosition,
                    EnemySpecialPhase.DormantResting,
                    false,
                    0f,
                    0f,
                    1.0f,
                    0f,
                    0f,
                    IsFrenzied,
                    false);
            }

            // Default: IdlePatrol free-roam (or loose horde march around rally point)
            _enteredChaseViaHerding = false;
            State = EnemyAiState.IdlePatrol;
            _roam.Tick(
                dt,
                selfPosition,
                Config.PatrolSpeed,
                out SimVector3 roamDest,
                out float roamSpeed,
                out bool isPaused,
                out SimVector3 ambientLook);
            CurrentTargetPosition = roamDest;

            bool emittedDoorKnock = false;
            if (isPaused && AmbientTrait == ZombieAmbientTrait.DoorKnocker)
            {
                _doorKnockTimerSeconds -= dt;
                if (_doorKnockTimerSeconds <= 0f)
                {
                    emittedDoorKnock = true;
                    _doorKnockTimerSeconds = DoorKnockIntervalSeconds;
                }
            }

            ActiveSpecialPhase = isPaused && Config.Archetype == EnemyArchetype.Crawler
                ? EnemySpecialPhase.CrawlerAmbushCrouch
                : EnemySpecialPhase.None;

            return new EnemyTickDecision(
                EnemyAiState.IdlePatrol,
                roamDest,
                roamSpeed,
                false,
                CombatFaction.Player,
                -1,
                0,
                0f,
                false,
                isPaused,
                ambientLook,
                ActiveSpecialPhase,
                false,
                0f,
                0f,
                1.0f,
                0f,
                0f,
                IsFrenzied,
                emittedDoorKnock);
        }

        private static bool IsWithinMeleeVerticalReach(SimVector3 selfPosition, SimVector3 targetPosition)
        {
            float verticalDelta = Math.Abs(targetPosition.Y - selfPosition.Y);
            return SimMath.IsFinite(verticalDelta) && verticalDelta <= MaxMeleeVerticalDeltaMeters;
        }

        private float GetEffectiveChaseSpeed() =>
            IsFrenzied ? Config.ChaseSpeed * FrenzyChaseSpeedMultiplier : Config.ChaseSpeed;

        private float GetAmbientSightMultiplier()
        {
            if (!IsAwakened)
            {
                return DormantSightRangeMultiplier;
            }

            if (State == EnemyAiState.IdlePatrol && AmbientTrait == ZombieAmbientTrait.Feeder)
            {
                return FeederSightRangeMultiplier;
            }

            return 1.0f;
        }

        private void WakeUpIfDormant()
        {
            if (!IsAwakened)
            {
                IsAwakened = true;
                if (ActiveSpecialPhase == EnemySpecialPhase.DormantResting)
                {
                    ActiveSpecialPhase = EnemySpecialPhase.None;
                }
            }
        }

        private SimVector3 GetChargeDestination(SimVector3 selfPosition)
        {
            if (SimVector3.DistanceXZ(selfPosition, _chargeLockedTargetPosition) > 0.5f)
            {
                return _chargeLockedTargetPosition;
            }

            if (!_chargeLockedDirection.Equals(SimVector3.Zero))
            {
                return selfPosition + (_chargeLockedDirection * 6.0f);
            }

            return _chargeLockedTargetPosition;
        }
    }

    /// <summary>
    /// Issue #267: Pure, deterministic rules governing dead-enemy corpse grounding and recycling.
    /// Prevents upright/kneeling skeletons from being shoved waist-deep into ground slabs before the
    /// Death clip finishes (or when Animator bone updates lag/cull), guarantees stale corpses finish
    /// settling via procedural tip fallback, and keeps recycling thresholds shared across Solo &amp; Co-op.
    /// </summary>
    public static class CorpseGroundingRules
    {
        public const float DefaultSettleDelaySeconds = 0.55f;
        public const float DefaultFallDurationSeconds = 0.72f;
        public const float DefaultMinCompleteSeconds = 2.15f;
        public const float DefaultMaxSettleTimeoutSeconds = 2.80f;
        public const float FlatPoseNormalSpanMeters = 0.35f;
        public const float UprightPoseNormalSpanMeters = 0.75f;
        public const float MaxUprightSinkAllowanceMeters = 0.05f;
        public const float SettledFlatnessThreshold = 0.90f;
        public const float ForceTipFlatnessThreshold = 0.65f;

        public static float ComputePoseFlatness01(float normalSpanMeters)
        {
            if (!SimMath.IsFinite(normalSpanMeters))
            {
                return 0f;
            }

            if (normalSpanMeters <= FlatPoseNormalSpanMeters)
            {
                return 1f;
            }

            if (normalSpanMeters >= UprightPoseNormalSpanMeters)
            {
                return 0f;
            }

            return (UprightPoseNormalSpanMeters - normalSpanMeters) /
                   (UprightPoseNormalSpanMeters - FlatPoseNormalSpanMeters);
        }

        public static float ClampVerticalDeltaForPose(float rawTargetDeltaY, float poseFlatness01)
        {
            if (!SimMath.IsFinite(rawTargetDeltaY))
            {
                return 0f;
            }

            if (rawTargetDeltaY >= -MaxUprightSinkAllowanceMeters)
            {
                return rawTargetDeltaY;
            }

            float flatness = SimMath.ClampFinite(poseFlatness01, 0f, 1f, 0f);
            return -MaxUprightSinkAllowanceMeters +
                   ((rawTargetDeltaY + MaxUprightSinkAllowanceMeters) * flatness);
        }

        public static bool ShouldFinishSettling(
            bool hasActiveAnimator,
            float deadElapsedSeconds,
            float poseFlatness01,
            out bool shouldForceProceduralTip)
        {
            shouldForceProceduralTip = false;
            if (!hasActiveAnimator)
            {
                return true;
            }

            float flatness = SimMath.ClampFinite(poseFlatness01, 0f, 1f, 0f);
            if (deadElapsedSeconds >= DefaultMinCompleteSeconds && flatness >= SettledFlatnessThreshold)
            {
                return true;
            }

            if (deadElapsedSeconds >= DefaultMaxSettleTimeoutSeconds)
            {
                shouldForceProceduralTip = flatness < ForceTipFlatnessThreshold;
                return true;
            }

            return false;
        }

        public static bool ShouldRecycleDeadCorpse(
            float deadElapsedSeconds,
            float minRecycleSeconds,
            float distanceSqToNearestPlayer,
            float farRecycleDistanceMeters)
        {
            if (deadElapsedSeconds >= minRecycleSeconds)
            {
                return true;
            }

            float farSq = farRecycleDistanceMeters * farRecycleDistanceMeters;
            return distanceSqToNearestPlayer > farSq;
        }
    }
}
