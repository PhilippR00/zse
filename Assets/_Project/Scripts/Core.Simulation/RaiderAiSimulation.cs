using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    public enum RaiderCombatStyle
    {
        FirearmLoud = 0,
        MeleeStealth = 1
    }

    public enum RaiderRole
    {
        Scout = 0,
        Breacher = 1,
        Marksman = 2,
        Leader = 3
    }

    public enum RaiderAiState
    {
        Patrol = 0,
        InvestigateNoise = 1,
        Engage = 2,
        HoldDistance = 3,
        Dead = 4
    }

    [Serializable]
    public sealed class RaiderStyleConfigData
    {
        public string style = "FirearmLoud";
        public string role = "Scout";
        public string displayName = "Plünderer (9mm)";
        public string weaponId = "gun_smg_9mm";
        public string secondaryMeleeWeaponId = "melee_combat_knife";
        public int maxHp = 85;
        public float patrolSpeed = 2.2f;
        public float combatSpeed = 3.8f;
        public float sightRangeMeters = 26.0f;
        public float sightHalfAngleDegrees = 70.0f;
        public float hearingMultiplier = 1.25f;
        public float preferredMinRangeMeters = 8.5f;
        public float preferredMaxRangeMeters = 18.0f;
        public float attackRangeMeters = 24.0f;
        public int attackDamage = 16;
        public float attackCooldownSeconds = 0.55f;
        public int burstCount = 3;
        public float burstPauseSeconds = 1.35f;
        public float attackNoiseRadiusMeters = 42.0f;
        public float attackNoiseIntensity = 0.95f;
        public float footstepNoiseRadiusMeters = 8.0f;
        public float bleedChanceOnPlayerHit = 0.28f;
        public float loseSightGraceSeconds = 5.0f;
        public float investigateTimeoutSeconds = 9.0f;
        public float reactionTimeSeconds = 0.0f;
        public float baseSpreadDegrees = 3.2f;
        public float distanceSpreadPerMeterDegrees = 0.04f;
        public int magazineSize = 0;
        public float reloadDurationSeconds = 0.0f;
        public float bodyArmorDamageReduction = 0.0f;
        public float squadCalloutRadiusMeters = 0.0f;
        public float squadCalloutCooldownSeconds = 8.0f;
        public float strafeIntervalSeconds = 1.6f;
        public float strafeDistanceMeters = 2.6f;
        public float flankAngleDegrees = 0.0f;
        public bool isLeader = false;
        public string guaranteedDropItemId = "";
        public float meleeSwitchDistanceMeters = 0.0f;
    }

    public sealed class RaiderStyleConfig
    {
        public RaiderCombatStyle Style { get; }
        public RaiderRole Role { get; }
        public string DisplayName { get; }
        public string WeaponId { get; }
        public string SecondaryMeleeWeaponId { get; }
        public int MaxHp { get; }
        public float PatrolSpeed { get; }
        public float CombatSpeed { get; }
        public float SightRangeMeters { get; }
        public float SightHalfAngleDegrees { get; }
        public float SightCosThreshold { get; }
        public float HearingMultiplier { get; }
        public float PreferredMinRangeMeters { get; }
        public float PreferredMaxRangeMeters { get; }
        public float AttackRangeMeters { get; }
        public int AttackDamage { get; }
        public float AttackCooldownSeconds { get; }
        public int BurstCount { get; }
        public float BurstPauseSeconds { get; }
        public float AttackNoiseRadiusMeters { get; }
        public float AttackNoiseIntensity { get; }
        public float FootstepNoiseRadiusMeters { get; }
        public float BleedChanceOnPlayerHit { get; }
        public float LoseSightGraceSeconds { get; }
        public float InvestigateTimeoutSeconds { get; }
        public float ReactionTimeSeconds { get; }
        public float BaseSpreadDegrees { get; }
        public float DistanceSpreadPerMeterDegrees { get; }
        public int MagazineSize { get; }
        public float ReloadDurationSeconds { get; }
        public float BodyArmorDamageReduction { get; }
        public float SquadCalloutRadiusMeters { get; }
        public float SquadCalloutCooldownSeconds { get; }
        public float StrafeIntervalSeconds { get; }
        public float StrafeDistanceMeters { get; }
        public float FlankAngleDegrees { get; }
        public bool IsLeader { get; }
        public string GuaranteedDropItemId { get; }
        public float MeleeSwitchDistanceMeters { get; }

        private RaiderStyleConfig(RaiderStyleConfigData data, RaiderCombatStyle fallbackStyle, RaiderRole fallbackRole)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.maxHp <= 0) throw new ArgumentOutOfRangeException(nameof(data.maxHp));
            if (data.patrolSpeed <= 0f || data.combatSpeed <= 0f) throw new ArgumentOutOfRangeException(nameof(data.combatSpeed));
            if (data.attackDamage <= 0 || data.attackCooldownSeconds <= 0f) throw new ArgumentOutOfRangeException(nameof(data.attackDamage));

            Style = Enum.TryParse(data.style, ignoreCase: true, out RaiderCombatStyle parsed) ? parsed : fallbackStyle;
            Role = Enum.TryParse(data.role, ignoreCase: true, out RaiderRole parsedRole) &&
                   Enum.IsDefined(typeof(RaiderRole), parsedRole)
                ? parsedRole
                : fallbackRole;
            DisplayName = string.IsNullOrWhiteSpace(data.displayName)
                ? (Style == RaiderCombatStyle.FirearmLoud ? "Plünderer (9mm)" : "Plünderer (Nahkampf)")
                : data.displayName.Trim();
            WeaponId = string.IsNullOrWhiteSpace(data.weaponId)
                ? (Style == RaiderCombatStyle.FirearmLoud ? "gun_smg_9mm" : "melee_machete")
                : data.weaponId.Trim();
            SecondaryMeleeWeaponId = data.secondaryMeleeWeaponId != null ? data.secondaryMeleeWeaponId.Trim() : string.Empty;
            MaxHp = data.maxHp;
            PatrolSpeed = data.patrolSpeed;
            CombatSpeed = data.combatSpeed;
            SightRangeMeters = Math.Max(2f, data.sightRangeMeters);
            SightHalfAngleDegrees = Math.Clamp(data.sightHalfAngleDegrees, 10f, 180f);
            SightCosThreshold = (float)Math.Cos(SightHalfAngleDegrees * (Math.PI / 180.0));
            HearingMultiplier = Math.Max(0f, data.hearingMultiplier);
            PreferredMinRangeMeters = Math.Max(0f, data.preferredMinRangeMeters);
            PreferredMaxRangeMeters = Math.Max(PreferredMinRangeMeters + 0.5f, data.preferredMaxRangeMeters);
            AttackRangeMeters = Math.Max(1.0f, data.attackRangeMeters);
            AttackDamage = data.attackDamage;
            AttackCooldownSeconds = data.attackCooldownSeconds;
            BurstCount = Math.Max(1, data.burstCount);
            BurstPauseSeconds = Math.Max(0f, data.burstPauseSeconds);
            AttackNoiseRadiusMeters = Math.Max(0f, data.attackNoiseRadiusMeters);
            AttackNoiseIntensity = Math.Clamp(data.attackNoiseIntensity, 0f, 1f);
            FootstepNoiseRadiusMeters = Math.Max(0f, data.footstepNoiseRadiusMeters);
            BleedChanceOnPlayerHit = Math.Clamp(data.bleedChanceOnPlayerHit, 0f, 1f);
            LoseSightGraceSeconds = Math.Max(0.5f, data.loseSightGraceSeconds);
            InvestigateTimeoutSeconds = Math.Max(1.0f, data.investigateTimeoutSeconds);
            ReactionTimeSeconds = Math.Clamp(SimMath.SanitizeFinite(data.reactionTimeSeconds, 0f), 0f, 5.0f);
            BaseSpreadDegrees = Math.Clamp(SimMath.SanitizeFinite(data.baseSpreadDegrees, 0f), 0f, 30.0f);
            DistanceSpreadPerMeterDegrees = Math.Clamp(SimMath.SanitizeFinite(data.distanceSpreadPerMeterDegrees, 0f), 0f, 2.0f);
            MagazineSize = Math.Max(0, data.magazineSize);
            ReloadDurationSeconds = Math.Clamp(SimMath.SanitizeFinite(data.reloadDurationSeconds, 0f), 0f, 10.0f);
            BodyArmorDamageReduction = Math.Clamp(SimMath.SanitizeFinite(data.bodyArmorDamageReduction, 0f), 0f, 0.90f);
            SquadCalloutRadiusMeters = Math.Clamp(SimMath.SanitizeFinite(data.squadCalloutRadiusMeters, 0f), 0f, 80.0f);
            SquadCalloutCooldownSeconds = Math.Clamp(SimMath.SanitizeFinite(data.squadCalloutCooldownSeconds, 8.0f), 0f, 60.0f);
            StrafeIntervalSeconds = Math.Clamp(SimMath.SanitizeFinite(data.strafeIntervalSeconds, 1.6f), 0.25f, 10.0f);
            StrafeDistanceMeters = Math.Clamp(SimMath.SanitizeFinite(data.strafeDistanceMeters, 0f), 0f, 12.0f);
            FlankAngleDegrees = Math.Clamp(SimMath.SanitizeFinite(data.flankAngleDegrees, 0f), 0f, 75.0f);
            IsLeader = data.isLeader || Role == RaiderRole.Leader;
            GuaranteedDropItemId = data.guaranteedDropItemId != null ? data.guaranteedDropItemId.Trim() : string.Empty;
            MeleeSwitchDistanceMeters = Math.Clamp(SimMath.SanitizeFinite(data.meleeSwitchDistanceMeters, 0f), 0f, 5.0f);
        }

        public static RaiderStyleConfig FromData(RaiderStyleConfigData data, RaiderCombatStyle fallback) =>
            new RaiderStyleConfig(data, fallback, fallback == RaiderCombatStyle.MeleeStealth ? RaiderRole.Breacher : RaiderRole.Scout);

        public static RaiderStyleConfig FromData(RaiderStyleConfigData data, RaiderCombatStyle fallback, RaiderRole fallbackRole) =>
            new RaiderStyleConfig(data, fallback, fallbackRole);

        public static RaiderStyleConfigData DefaultFirearmData() => new RaiderStyleConfigData
        {
            style = "FirearmLoud",
            role = "Scout",
            displayName = "Plünderer (9mm)",
            weaponId = "gun_smg_9mm",
            secondaryMeleeWeaponId = "melee_combat_knife",
            maxHp = 85,
            patrolSpeed = 2.2f,
            combatSpeed = 3.8f,
            sightRangeMeters = 26.0f,
            sightHalfAngleDegrees = 70.0f,
            hearingMultiplier = 1.25f,
            preferredMinRangeMeters = 8.5f,
            preferredMaxRangeMeters = 18.0f,
            attackRangeMeters = 24.0f,
            attackDamage = 16,
            attackCooldownSeconds = 0.55f,
            burstCount = 3,
            burstPauseSeconds = 1.35f,
            attackNoiseRadiusMeters = 42.0f,
            attackNoiseIntensity = 0.95f,
            footstepNoiseRadiusMeters = 8.0f,
            bleedChanceOnPlayerHit = 0.28f,
            loseSightGraceSeconds = 5.0f,
            investigateTimeoutSeconds = 9.0f,
            reactionTimeSeconds = 0.0f,
            baseSpreadDegrees = 3.4f,
            distanceSpreadPerMeterDegrees = 0.05f,
            magazineSize = 18,
            reloadDurationSeconds = 2.2f,
            bodyArmorDamageReduction = 0.0f,
            squadCalloutRadiusMeters = 0.0f,
            squadCalloutCooldownSeconds = 8.0f,
            strafeIntervalSeconds = 1.6f,
            strafeDistanceMeters = 2.6f,
            flankAngleDegrees = 0.0f,
            isLeader = false,
            guaranteedDropItemId = "",
            meleeSwitchDistanceMeters = 0.0f
        };

        public static RaiderStyleConfigData DefaultMeleeData() => new RaiderStyleConfigData
        {
            style = "MeleeStealth",
            role = "Breacher",
            displayName = "Plünderer (Nahkampf)",
            weaponId = "melee_machete",
            secondaryMeleeWeaponId = "melee_machete",
            maxHp = 95,
            patrolSpeed = 2.5f,
            combatSpeed = 4.7f,
            sightRangeMeters = 20.0f,
            sightHalfAngleDegrees = 72.0f,
            hearingMultiplier = 1.15f,
            preferredMinRangeMeters = 0.0f,
            preferredMaxRangeMeters = 2.0f,
            attackRangeMeters = 2.15f,
            attackDamage = 22,
            attackCooldownSeconds = 1.05f,
            burstCount = 1,
            burstPauseSeconds = 0.0f,
            attackNoiseRadiusMeters = 6.5f,
            attackNoiseIntensity = 0.32f,
            footstepNoiseRadiusMeters = 4.0f,
            bleedChanceOnPlayerHit = 0.38f,
            loseSightGraceSeconds = 5.5f,
            investigateTimeoutSeconds = 8.5f,
            reactionTimeSeconds = 0.0f,
            baseSpreadDegrees = 0.0f,
            distanceSpreadPerMeterDegrees = 0.0f,
            magazineSize = 0,
            reloadDurationSeconds = 0.0f,
            bodyArmorDamageReduction = 0.0f,
            squadCalloutRadiusMeters = 0.0f,
            squadCalloutCooldownSeconds = 8.0f,
            strafeIntervalSeconds = 1.3f,
            strafeDistanceMeters = 2.2f,
            flankAngleDegrees = 28.0f,
            isLeader = false,
            guaranteedDropItemId = "",
            meleeSwitchDistanceMeters = 0.0f
        };

        public static RaiderStyleConfigData DefaultScoutData() => new RaiderStyleConfigData
        {
            style = "FirearmLoud",
            role = "Scout",
            displayName = "Plünderer-Späher (9mm MP)",
            weaponId = "gun_smg_9mm",
            secondaryMeleeWeaponId = "melee_combat_knife",
            maxHp = 85,
            patrolSpeed = 2.4f,
            combatSpeed = 4.1f,
            sightRangeMeters = 28.0f,
            sightHalfAngleDegrees = 75.0f,
            hearingMultiplier = 1.35f,
            preferredMinRangeMeters = 9.0f,
            preferredMaxRangeMeters = 18.5f,
            attackRangeMeters = 25.0f,
            attackDamage = 12,
            attackCooldownSeconds = 0.32f,
            burstCount = 3,
            burstPauseSeconds = 1.15f,
            attackNoiseRadiusMeters = 40.0f,
            attackNoiseIntensity = 0.90f,
            footstepNoiseRadiusMeters = 7.0f,
            bleedChanceOnPlayerHit = 0.22f,
            loseSightGraceSeconds = 5.5f,
            investigateTimeoutSeconds = 10.0f,
            reactionTimeSeconds = 0.55f,
            baseSpreadDegrees = 3.4f,
            distanceSpreadPerMeterDegrees = 0.05f,
            magazineSize = 18,
            reloadDurationSeconds = 2.2f,
            bodyArmorDamageReduction = 0.0f,
            squadCalloutRadiusMeters = 32.0f,
            squadCalloutCooldownSeconds = 8.0f,
            strafeIntervalSeconds = 1.4f,
            strafeDistanceMeters = 3.0f,
            flankAngleDegrees = 18.0f,
            isLeader = false,
            guaranteedDropItemId = "",
            meleeSwitchDistanceMeters = 0.0f
        };

        public static RaiderStyleConfigData DefaultBreacherData() => new RaiderStyleConfigData
        {
            style = "FirearmLoud",
            role = "Breacher",
            displayName = "Plünderer-Stürmer (12G / Machete)",
            weaponId = "gun_shotgun_12g",
            secondaryMeleeWeaponId = "melee_machete",
            maxHp = 105,
            patrolSpeed = 2.5f,
            combatSpeed = 4.6f,
            sightRangeMeters = 22.0f,
            sightHalfAngleDegrees = 72.0f,
            hearingMultiplier = 1.20f,
            preferredMinRangeMeters = 2.8f,
            preferredMaxRangeMeters = 10.5f,
            attackRangeMeters = 13.0f,
            attackDamage = 26,
            attackCooldownSeconds = 1.15f,
            burstCount = 1,
            burstPauseSeconds = 0.0f,
            attackNoiseRadiusMeters = 50.0f,
            attackNoiseIntensity = 1.0f,
            footstepNoiseRadiusMeters = 8.5f,
            bleedChanceOnPlayerHit = 0.36f,
            loseSightGraceSeconds = 5.5f,
            investigateTimeoutSeconds = 9.0f,
            reactionTimeSeconds = 0.62f,
            baseSpreadDegrees = 4.8f,
            distanceSpreadPerMeterDegrees = 0.09f,
            magazineSize = 6,
            reloadDurationSeconds = 2.6f,
            bodyArmorDamageReduction = 0.0f,
            squadCalloutRadiusMeters = 25.0f,
            squadCalloutCooldownSeconds = 8.0f,
            strafeIntervalSeconds = 1.1f,
            strafeDistanceMeters = 3.6f,
            flankAngleDegrees = 38.0f,
            isLeader = false,
            guaranteedDropItemId = "",
            meleeSwitchDistanceMeters = 2.5f
        };

        public static RaiderStyleConfigData DefaultMarksmanData() => new RaiderStyleConfigData
        {
            style = "FirearmLoud",
            role = "Marksman",
            displayName = "Plünderer-Schütze (7.62 SKS)",
            weaponId = "gun_dmr_sks",
            secondaryMeleeWeaponId = "melee_combat_knife",
            maxHp = 90,
            patrolSpeed = 2.0f,
            combatSpeed = 3.5f,
            sightRangeMeters = 38.0f,
            sightHalfAngleDegrees = 62.0f,
            hearingMultiplier = 1.15f,
            preferredMinRangeMeters = 16.0f,
            preferredMaxRangeMeters = 32.0f,
            attackRangeMeters = 36.0f,
            attackDamage = 24,
            attackCooldownSeconds = 1.25f,
            burstCount = 1,
            burstPauseSeconds = 0.0f,
            attackNoiseRadiusMeters = 52.0f,
            attackNoiseIntensity = 1.0f,
            footstepNoiseRadiusMeters = 7.0f,
            bleedChanceOnPlayerHit = 0.35f,
            loseSightGraceSeconds = 6.0f,
            investigateTimeoutSeconds = 9.5f,
            reactionTimeSeconds = 0.82f,
            baseSpreadDegrees = 1.6f,
            distanceSpreadPerMeterDegrees = 0.025f,
            magazineSize = 10,
            reloadDurationSeconds = 2.5f,
            bodyArmorDamageReduction = 0.0f,
            squadCalloutRadiusMeters = 28.0f,
            squadCalloutCooldownSeconds = 8.0f,
            strafeIntervalSeconds = 2.2f,
            strafeDistanceMeters = 2.2f,
            flankAngleDegrees = 0.0f,
            isLeader = false,
            guaranteedDropItemId = "",
            meleeSwitchDistanceMeters = 0.0f
        };

        public static RaiderStyleConfigData DefaultLeaderData() => new RaiderStyleConfigData
        {
            style = "FirearmLoud",
            role = "Leader",
            displayName = "Außenposten-Anführer (5.56)",
            weaponId = "gun_carbine_556",
            secondaryMeleeWeaponId = "melee_machete",
            maxHp = 165,
            patrolSpeed = 2.2f,
            combatSpeed = 3.9f,
            sightRangeMeters = 30.0f,
            sightHalfAngleDegrees = 74.0f,
            hearingMultiplier = 1.30f,
            preferredMinRangeMeters = 10.0f,
            preferredMaxRangeMeters = 22.0f,
            attackRangeMeters = 30.0f,
            attackDamage = 19,
            attackCooldownSeconds = 0.42f,
            burstCount = 3,
            burstPauseSeconds = 1.25f,
            attackNoiseRadiusMeters = 48.0f,
            attackNoiseIntensity = 0.98f,
            footstepNoiseRadiusMeters = 8.0f,
            bleedChanceOnPlayerHit = 0.32f,
            loseSightGraceSeconds = 6.5f,
            investigateTimeoutSeconds = 11.0f,
            reactionTimeSeconds = 0.68f,
            baseSpreadDegrees = 2.6f,
            distanceSpreadPerMeterDegrees = 0.035f,
            magazineSize = 24,
            reloadDurationSeconds = 2.8f,
            bodyArmorDamageReduction = 0.55f,
            squadCalloutRadiusMeters = 35.0f,
            squadCalloutCooldownSeconds = 8.0f,
            strafeIntervalSeconds = 1.7f,
            strafeDistanceMeters = 2.6f,
            flankAngleDegrees = 15.0f,
            isLeader = true,
            guaranteedDropItemId = "key_raider_outpost",
            meleeSwitchDistanceMeters = 0.0f
        };
    }

    public readonly struct RaiderTickDecision
    {
        public RaiderAiState State { get; }
        public SimVector3 TargetDestination { get; }
        public float DesiredMoveSpeed { get; }
        public bool ShouldAttackTarget { get; }
        public CombatFaction TargetFaction { get; }
        public int TargetEntityId { get; }
        public int AttackDamage { get; }
        public float BleedChanceOnPlayerHit { get; }
        public bool IsRangedShot { get; }
        public NoiseEvent EmittedNoise { get; }
        public bool HasEmittedNoise { get; }
        public SimVector3 FacingTargetPosition { get; }
        public bool HasFacingTarget { get; }
        public bool IsRoamingPaused { get; }
        public SimVector3 AmbientLookTarget { get; }
        public bool StartedReloadThisTick { get; }
        public bool IsReloading { get; }
        public int CurrentAmmoInMag { get; }
        public bool TriggeredSquadCalloutThisTick { get; }
        public SimVector3 CalloutTargetPosition { get; }
        public float CalloutRadiusMeters { get; }
        public bool IsMeleeFallbackActive { get; }
        public string ActiveWeaponId { get; }

        public bool ShouldAttackPlayer => ShouldAttackTarget && TargetFaction == CombatFaction.Player;
        public bool ShouldAttackZombie => ShouldAttackTarget && TargetFaction == CombatFaction.Zombie;

        public RaiderTickDecision(
            RaiderAiState state,
            SimVector3 targetDestination,
            float desiredMoveSpeed,
            bool shouldAttackTarget,
            CombatFaction targetFaction,
            int targetEntityId,
            int attackDamage,
            float bleedChanceOnPlayerHit,
            bool isRangedShot,
            NoiseEvent emittedNoise,
            bool hasEmittedNoise,
            SimVector3 facingTargetPosition,
            bool hasFacingTarget)
            : this(
                state,
                targetDestination,
                desiredMoveSpeed,
                shouldAttackTarget,
                targetFaction,
                targetEntityId,
                attackDamage,
                bleedChanceOnPlayerHit,
                isRangedShot,
                emittedNoise,
                hasEmittedNoise,
                facingTargetPosition,
                hasFacingTarget,
                false,
                facingTargetPosition,
                false,
                false,
                0,
                false,
                SimVector3.Zero,
                0f,
                false,
                string.Empty)
        {
        }

        public RaiderTickDecision(
            RaiderAiState state,
            SimVector3 targetDestination,
            float desiredMoveSpeed,
            bool shouldAttackTarget,
            CombatFaction targetFaction,
            int targetEntityId,
            int attackDamage,
            float bleedChanceOnPlayerHit,
            bool isRangedShot,
            NoiseEvent emittedNoise,
            bool hasEmittedNoise,
            SimVector3 facingTargetPosition,
            bool hasFacingTarget,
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
                bleedChanceOnPlayerHit,
                isRangedShot,
                emittedNoise,
                hasEmittedNoise,
                facingTargetPosition,
                hasFacingTarget,
                isRoamingPaused,
                ambientLookTarget,
                false,
                false,
                0,
                false,
                SimVector3.Zero,
                0f,
                false,
                string.Empty)
        {
        }

        public RaiderTickDecision(
            RaiderAiState state,
            SimVector3 targetDestination,
            float desiredMoveSpeed,
            bool shouldAttackTarget,
            CombatFaction targetFaction,
            int targetEntityId,
            int attackDamage,
            float bleedChanceOnPlayerHit,
            bool isRangedShot,
            NoiseEvent emittedNoise,
            bool hasEmittedNoise,
            SimVector3 facingTargetPosition,
            bool hasFacingTarget,
            bool isRoamingPaused,
            SimVector3 ambientLookTarget,
            bool startedReloadThisTick,
            bool isReloading,
            int currentAmmoInMag,
            bool triggeredSquadCalloutThisTick,
            SimVector3 calloutTargetPosition,
            float calloutRadiusMeters,
            bool isMeleeFallbackActive,
            string activeWeaponId)
        {
            State = state;
            TargetDestination = targetDestination;
            DesiredMoveSpeed = desiredMoveSpeed;
            ShouldAttackTarget = shouldAttackTarget;
            TargetFaction = targetFaction;
            TargetEntityId = targetEntityId;
            AttackDamage = attackDamage;
            BleedChanceOnPlayerHit = bleedChanceOnPlayerHit;
            IsRangedShot = isRangedShot;
            EmittedNoise = emittedNoise;
            HasEmittedNoise = hasEmittedNoise;
            FacingTargetPosition = facingTargetPosition;
            HasFacingTarget = hasFacingTarget;
            IsRoamingPaused = isRoamingPaused;
            AmbientLookTarget = ambientLookTarget;
            StartedReloadThisTick = startedReloadThisTick;
            IsReloading = isReloading;
            CurrentAmmoInMag = currentAmmoInMag;
            TriggeredSquadCalloutThisTick = triggeredSquadCalloutThisTick;
            CalloutTargetPosition = calloutTargetPosition;
            CalloutRadiusMeters = calloutRadiusMeters;
            IsMeleeFallbackActive = isMeleeFallbackActive;
            ActiveWeaponId = activeWeaponId ?? string.Empty;
        }
    }

    public static class RaiderStyleSelector
    {
        /// <summary>
        /// Deterministically selects FirearmLoud vs MeleeStealth from a per-spawn seed.
        /// </summary>
        public static RaiderCombatStyle SelectStyle(int seed, float firearmProbability = 0.55f)
        {
            float prob = Math.Clamp(firearmProbability, 0f, 1f);
            uint x = DeterministicRng.NormalizeSeed(seed, 0x52414944u);
            DeterministicRng.NextUInt(ref x);
            x = unchecked(x * 2654435761u);
            double roll = (x & 0x00FFFFFFu) / (double)0x01000000u;
            return roll < prob ? RaiderCombatStyle.FirearmLoud : RaiderCombatStyle.MeleeStealth;
        }
    }

    /// <summary>
    /// Stateless deterministic armor-mitigation rules for armored Raiders (e.g. Outpost Leader).
    /// Zero static reference fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public static class RaiderArmorMitigationRules
    {
        public const float ArmorPiercingReduction = 0.15f;

        public static bool IsArmorPiercingWeapon(string weaponId)
        {
            return ZombieArmorMitigationRules.IsArmorPiercingWeapon(weaponId);
        }

        public static ArmorMitigationResult EvaluateRaiderHit(
            RaiderRole role,
            RaiderStyleConfig config,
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
                int pierced = Math.Max(1, (int)Math.Round(rawDamage * (1f - effectiveReduction), MidpointRounding.AwayFromZero));
                return new ArmorMitigationResult(pierced, false);
            }

            float reduction = Math.Clamp(config.BodyArmorDamageReduction - safePen, 0f, 0.95f);
            int reduced = Math.Max(1, (int)Math.Round(rawDamage * (1f - reduction), MidpointRounding.AwayFromZero));
            return new ArmorMitigationResult(reduced, reduction > 0.05f);
        }
    }

    /// <summary>
    /// Deterministic Tarkov-light cone dispersion helpers for Raider ranged fire.
    /// Sprint (+45 %) and crouch/cover (+30 %) meaningfully reward tactical movement.
    /// Zero static reference fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public static class RaiderBallisticsRules
    {
        public const float SprintSpreadBonusMultiplier = 1.45f;
        public const float CrouchOrCoverSpreadBonusMultiplier = 1.30f;

        public static SimVector3 ComputeShotSpreadDirection(
            SimVector3 baseDir,
            float distanceMeters,
            RaiderStyleConfig config,
            bool targetSprinting,
            bool targetCrouchingOrCovered,
            int shotSeed,
            out float effectiveSpreadDegrees)
        {
            SimVector3 dir = Normalize3D(baseDir);
            if (dir.Equals(SimVector3.Zero))
            {
                dir = new SimVector3(0f, 0f, 1f);
            }

            float dist = Math.Max(0f, SimMath.SanitizeFinite(distanceMeters, 0f));
            float baseSpread = config != null ? Math.Max(0f, config.BaseSpreadDegrees) : 3.2f;
            float perMeter = config != null ? Math.Max(0f, config.DistanceSpreadPerMeterDegrees) : 0.04f;
            float spread = baseSpread + (dist * perMeter);

            if (targetSprinting)
            {
                spread *= SprintSpreadBonusMultiplier;
            }

            if (targetCrouchingOrCovered)
            {
                spread *= CrouchOrCoverSpreadBonusMultiplier;
            }

            effectiveSpreadDegrees = Math.Clamp(spread, 0f, 45.0f);
            if (effectiveSpreadDegrees <= 0.0001f)
            {
                return dir;
            }

            uint rng = DeterministicRng.MixSeed(shotSeed, 0x53505244u);
            double angle = DeterministicRng.NextUnitDouble(ref rng) * Math.PI * 2.0;
            float tanCone = (float)Math.Tan(effectiveSpreadDegrees * (Math.PI / 180.0));
            float radius = (float)Math.Sqrt(DeterministicRng.NextUnitDouble(ref rng)) * tanCone;

            SimVector3 refUp = Math.Abs(dir.Y) < 0.92f
                ? new SimVector3(0f, 1f, 0f)
                : new SimVector3(1f, 0f, 0f);
            SimVector3 right = Normalize3D(Cross(refUp, dir));
            SimVector3 up = Normalize3D(Cross(dir, right));

            float ox = (float)Math.Cos(angle) * radius;
            float oy = (float)Math.Sin(angle) * radius;
            SimVector3 perturbed = new SimVector3(
                dir.X + (right.X * ox) + (up.X * oy),
                dir.Y + (right.Y * ox) + (up.Y * oy),
                dir.Z + (right.Z * ox) + (up.Z * oy));
            return Normalize3D(perturbed);
        }

        private static SimVector3 Cross(SimVector3 a, SimVector3 b)
        {
            return new SimVector3(
                (a.Y * b.Z) - (a.Z * b.Y),
                (a.Z * b.X) - (a.X * b.Z),
                (a.X * b.Y) - (a.Y * b.X));
        }

        private static SimVector3 Normalize3D(SimVector3 v)
        {
            float lenSq = (v.X * v.X) + (v.Y * v.Y) + (v.Z * v.Z);
            if (!SimMath.IsFinite(lenSq) || lenSq < 1e-8f)
            {
                return SimVector3.Zero;
            }

            float inv = 1f / (float)Math.Sqrt(lenSq);
            return new SimVector3(v.X * inv, v.Y * inv, v.Z * inv);
        }
    }

    public readonly struct RaiderLootDropSpec
    {
        public string ContainerLabel { get; }
        public string ItemId { get; }
        public int Quantity { get; }

        public RaiderLootDropSpec(string containerLabel, string itemId, int quantity)
        {
            ContainerLabel = containerLabel ?? "Plünderer-Tasche";
            ItemId = itemId ?? "ammo_9mm";
            Quantity = Math.Max(1, quantity);
        }
    }

    public static class RaiderLootPlanner
    {
        public const string OutpostKeyItemId = "key_raider_outpost";

        /// <summary>
        /// Deterministically rolls a searchable raider pouch drop upon death.
        /// </summary>
        public static RaiderLootDropSpec RollDrop(RaiderCombatStyle style, int seed)
        {
            uint x = DeterministicRng.MixSeed(seed, 0x524C4F54u);
            DeterministicRng.NextUInt(ref x);
            int bucket = (int)(x % 100u);

            if (style == RaiderCombatStyle.FirearmLoud)
            {
                if (bucket < 50) return new RaiderLootDropSpec("Plünderer-Magazintasche", "ammo_9mm", 12);
                if (bucket < 75) return new RaiderLootDropSpec("Plünderer-Verbandspack", "med_bandage", 1);
                return new RaiderLootDropSpec("Plünderer-Rucksack", "loot_scrap_metal", 2);
            }

            if (bucket < 38) return new RaiderLootDropSpec("Plünderer-Verbandspack", "med_bandage", 1);
            if (bucket < 68) return new RaiderLootDropSpec("Plünderer-Beutetasche", "loot_scrap_metal", 2);
            if (bucket < 86) return new RaiderLootDropSpec("Plünderer-Proviantbeutel", "loot_canned_food", 1);
            return new RaiderLootDropSpec("Plünderer-Munitionspack", "ammo_9mm", 8);
        }

        /// <summary>
        /// Deterministically rolls a role-specific pouch drop.
        /// Outpost Leaders always drop <c>key_raider_outpost</c> (qty 1).
        /// </summary>
        public static RaiderLootDropSpec RollDropForRole(RaiderRole role, int seed)
        {
            if (role == RaiderRole.Leader)
            {
                return new RaiderLootDropSpec("Plünderer-Anführer-Schlüsselbund", OutpostKeyItemId, 1);
            }

            uint x = DeterministicRng.MixSeed(seed, 0x524F4C45u ^ unchecked((uint)((int)role + 1) * 0x9E3779B9u));
            DeterministicRng.NextUInt(ref x);
            int bucket = (int)(x % 100u);

            switch (role)
            {
                case RaiderRole.Breacher:
                    if (bucket < 48) return new RaiderLootDropSpec("Plünderer-Stürmer-Patronengurt", "ammo_12g", 6);
                    if (bucket < 70) return new RaiderLootDropSpec("Plünderer-Stürmer-Verbandspack", "med_bandage", 1);
                    if (bucket < 86) return new RaiderLootDropSpec("Plünderer-Stürmer-Sanitätstasche", "loot_med_kit", 1);
                    return new RaiderLootDropSpec("Plünderer-Stürmer-Rucksack", "loot_scrap_metal", 2);

                case RaiderRole.Marksman:
                    if (bucket < 50) return new RaiderLootDropSpec("Plünderer-Schützen-Munitionstasche", "ammo_762", 10);
                    if (bucket < 70) return new RaiderLootDropSpec("Plünderer-Schützen-Sanitätstasche", "loot_med_kit", 1);
                    if (bucket < 88) return new RaiderLootDropSpec("Plünderer-Schützen-Verbandspack", "med_bandage", 1);
                    return new RaiderLootDropSpec("Plünderer-Schützen-Funktasche", "loot_electronics", 1);

                default: // Scout
                    if (bucket < 50) return new RaiderLootDropSpec("Plünderer-Späher-Magazintasche", "ammo_9mm", 16);
                    if (bucket < 72) return new RaiderLootDropSpec("Plünderer-Späher-Verbandspack", "med_bandage", 1);
                    if (bucket < 88) return new RaiderLootDropSpec("Plünderer-Späher-Feldflasche", "loot_water_bottle", 1);
                    return new RaiderLootDropSpec("Plünderer-Späher-Beutetasche", "loot_scrap_metal", 2);
            }
        }
    }

    /// <summary>
    /// Issue #154: Pure-C# runtime watchdog gating preventing Raiders from teleport-looping when brushing
    /// walls, doors, fences, or outpost props. Immediate relocation stays enabled for hard obstructions
    /// (vehicle boxes, hollow shells, elevated roofs, excluded basins).
    /// </summary>
    public static class RaiderObstacleWatchdogRules
    {
        public const int MinConsecutiveSolidStuckTicks = 2;
        public const int MinConsecutivePausedSolidStuckTicks = 3;
        public const float NonVehicleRelocationCooldownSeconds = 3.5f;
        public const int MaxNonVehiclePingPongRelocations = 2;
        public const float PingPongRegionRadiusMeters = 3.0f;
        public const float PingPongBackoffCooldownSeconds = 12.0f;

        public static bool ShouldRelocateRuntimeObstacle(
            bool isEnclosedBySameCollider,
            bool isStandingOnObstacleRoof,
            bool isStandingOnExcludedStructure,
            bool overlapsVehicleCollider,
            bool overlapsOtherSolidCollider,
            bool isMovingActively,
            int consecutiveSolidOverlaps,
            float secondsSinceLastRelocation,
            out int nextConsecutiveSolidOverlaps)
        {
            return ShouldRelocateRuntimeObstacleWithGuard(
                isEnclosedBySameCollider,
                isStandingOnObstacleRoof,
                isStandingOnExcludedStructure,
                overlapsVehicleCollider,
                overlapsOtherSolidCollider,
                isMovingActively,
                isRoamingPaused: false,
                consecutiveSolidOverlaps,
                secondsSinceLastRelocation,
                recentRelocationsInRegion: 0,
                out nextConsecutiveSolidOverlaps);
        }

        /// <summary>
        /// Issue #207: Extended watchdog gate that avoids false-positive teleport loops during Patrol pauses
        /// near walls/fences/props and applies anti-ping-pong backoff when a non-vehicle relocation keeps
        /// happening within the same 3.0m region. Hard obstructions (vehicle, hollow shell, roof, excluded basin)
        /// still relocate immediately to preserve Issues #109 and #164.
        /// </summary>
        public static bool ShouldRelocateRuntimeObstacleWithGuard(
            bool isEnclosedBySameCollider,
            bool isStandingOnObstacleRoof,
            bool isStandingOnExcludedStructure,
            bool overlapsVehicleCollider,
            bool overlapsOtherSolidCollider,
            bool isMovingActively,
            bool isRoamingPaused,
            int consecutiveSolidOverlaps,
            float secondsSinceLastRelocation,
            int recentRelocationsInRegion,
            out int nextConsecutiveSolidOverlaps)
        {
            if (isEnclosedBySameCollider || isStandingOnObstacleRoof || isStandingOnExcludedStructure || overlapsVehicleCollider)
            {
                nextConsecutiveSolidOverlaps = 0;
                return true;
            }

            if (!overlapsOtherSolidCollider || isMovingActively)
            {
                nextConsecutiveSolidOverlaps = 0;
                return false;
            }

            nextConsecutiveSolidOverlaps = Math.Max(0, consecutiveSolidOverlaps) + 1;
            int minTicks = isRoamingPaused ? MinConsecutivePausedSolidStuckTicks : MinConsecutiveSolidStuckTicks;
            float requiredCooldown = recentRelocationsInRegion >= MaxNonVehiclePingPongRelocations
                ? PingPongBackoffCooldownSeconds
                : NonVehicleRelocationCooldownSeconds;
            return nextConsecutiveSolidOverlaps >= minTicks &&
                   secondsSinceLastRelocation >= requiredCooldown;
        }

        public static bool IsWithinPingPongRegion(SimVector3 currentPos, SimVector3 lastRelocatedFromPos, float radiusMeters = PingPongRegionRadiusMeters)
        {
            float r = Math.Max(0.5f, SimMath.SanitizeFinite(radiusMeters, PingPongRegionRadiusMeters));
            return SimVector3.DistanceSquaredXZ(currentPos, lastRelocatedFromPos) <= r * r;
        }
    }

    /// <summary>
    /// Deterministic pure-C# hostile human Raider AI supporting:
    /// - Legacy FirearmLoud/MeleeStealth styles plus 4 tactical roles (Scout, Breacher, Marksman, Leader).
    /// - Reaction delay, cone spread, magazine/reload cycle, strafing/flanking, Breacher melee fallback,
    ///   and squad callouts (incl. tripwire alarms).
    /// - True 3-faction threat evaluation (engages both Player and Zombies).
    /// - Zero zombie infection on hit (only physical damage + optional bleeding).
    /// </summary>
    public sealed class RaiderAgentState
    {
        public const float MaxMeleeVerticalDeltaMeters = 1.85f;
        private const double NoiseMemorySeconds = 4.5;
        private const float ArrivalToleranceMeters = 1.4f;
        private const uint RoamSeedSalt = 0x52524F4Du;

        private readonly RoamWanderController _roam;
        private float _attackCooldownRemaining;
        private int _shotsInCurrentBurst;
        private float _loseSightTimerRemaining;
        private float _investigateTimerRemaining;
        private float _strafeTimerRemaining;
        private long _lastProcessedNoiseId;
        private long _tickCounter;
        private bool _hadVisibleTargetLastTick;
        private bool _hasSeenAnyTarget;
        private int _lastSeenTargetEntityId;
        private CombatFaction _lastSeenTargetFaction;

        public int RaiderId { get; }
        public RaiderCombatStyle Style => Config.Style;
        public RaiderRole Role => Config.Role;
        public RaiderStyleConfig Config { get; }
        public RaiderAiState State { get; private set; }
        public int CurrentHp { get; private set; }
        public bool IsDead => State == RaiderAiState.Dead || CurrentHp <= 0;
        public SimVector3 HomePosition { get; }
        public SimVector3 CurrentTargetPosition { get; private set; }
        public CombatFaction CurrentTargetFaction { get; private set; }
        public int CurrentTargetEntityId { get; private set; }
        public long LastHeardNoiseId => _lastProcessedNoiseId;
        public int AttacksPerformed { get; private set; }
        public RoamBehaviorConfig RoamConfig => _roam.Config;
        public SimVector3 RoamAnchorPosition => _roam.AnchorPosition;
        public SimVector3 CurrentRoamWaypoint => _roam.CurrentWaypoint;
        public bool IsRoamingPaused => _roam.IsPaused;
        public SimVector3 AmbientLookTarget => _roam.AmbientLookTarget;
        public int CurrentAmmoInMag { get; private set; }
        public bool IsReloading { get; private set; }
        public float ReloadRemainingSeconds { get; private set; }
        public float ReactionRemainingSeconds { get; private set; }
        public float CalloutCooldownRemainingSeconds { get; private set; }
        public bool HasIssuedCalloutForCurrentTarget { get; private set; }
        public int StrafeDirectionSign { get; private set; }
        public double LastCalloutReceivedTimeSeconds { get; private set; }

        public RaiderAgentState(int raiderId, RaiderStyleConfig config, SimVector3 homePosition)
        {
            RaiderId = raiderId;
            Config = config ?? throw new ArgumentNullException(nameof(config));
            HomePosition = homePosition;
            _roam = new RoamWanderController(RoamBehaviorConfig.DefaultOutdoor);
            Reset();
        }

        public void Reset()
        {
            CurrentHp = Config.MaxHp;
            State = RaiderAiState.Patrol;
            CurrentTargetPosition = HomePosition;
            CurrentTargetFaction = CombatFaction.Player;
            CurrentTargetEntityId = -1;
            _attackCooldownRemaining = 0f;
            _shotsInCurrentBurst = 0;
            _loseSightTimerRemaining = 0f;
            _investigateTimerRemaining = 0f;
            _lastProcessedNoiseId = 0;
            _tickCounter = 0;
            AttacksPerformed = 0;
            CurrentAmmoInMag = Config.MagazineSize > 0 ? Config.MagazineSize : 0;
            IsReloading = false;
            ReloadRemainingSeconds = 0f;
            ReactionRemainingSeconds = 0f;
            CalloutCooldownRemainingSeconds = 0f;
            HasIssuedCalloutForCurrentTarget = false;
            _hadVisibleTargetLastTick = false;
            _hasSeenAnyTarget = false;
            _lastSeenTargetEntityId = -1;
            _lastSeenTargetFaction = CombatFaction.Player;
            StrafeDirectionSign = ((DeterministicRng.MixSeed(RaiderId, 0x53545246u) & 1u) == 0u) ? 1 : -1;
            _strafeTimerRemaining = Config.StrafeIntervalSeconds;
            LastCalloutReceivedTimeSeconds = -1.0;
            _roam.Reset(HomePosition, RaiderId, RoamSeedSalt);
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

        public bool ReceiveSquadCallout(
            SimVector3 threatPosition,
            CombatFaction threatFaction,
            int threatEntityId,
            double currentTimeSeconds)
        {
            if (IsDead)
            {
                return false;
            }

            CurrentTargetPosition = threatPosition;
            CurrentTargetFaction = threatFaction;
            CurrentTargetEntityId = threatEntityId;
            LastCalloutReceivedTimeSeconds = Math.Max(0.0, currentTimeSeconds);
            _loseSightTimerRemaining = Config.LoseSightGraceSeconds;
            _investigateTimerRemaining = Config.InvestigateTimeoutSeconds;
            HasIssuedCalloutForCurrentTarget = true;
            if (threatEntityId >= 0)
            {
                _hasSeenAnyTarget = true;
                _lastSeenTargetEntityId = threatEntityId;
                _lastSeenTargetFaction = threatFaction;
            }

            if (State != RaiderAiState.Engage && State != RaiderAiState.HoldDistance)
            {
                State = threatEntityId >= 0 ? RaiderAiState.Engage : RaiderAiState.InvestigateNoise;
            }

            return true;
        }

        public bool ApplyDamage(int damage, SimVector3 attackerPosition, CombatFaction attackerFaction = CombatFaction.Player, int attackerEntityId = 0)
        {
            if (IsDead || damage <= 0)
            {
                return false;
            }

            CurrentHp = Math.Max(0, CurrentHp - damage);
            if (CurrentHp <= 0)
            {
                State = RaiderAiState.Dead;
                return true;
            }

            CurrentTargetPosition = attackerPosition;
            CurrentTargetFaction = attackerFaction;
            CurrentTargetEntityId = attackerEntityId;
            _loseSightTimerRemaining = Config.LoseSightGraceSeconds;
            State = RaiderAiState.Engage;
            return false;
        }

        public bool CanSeeTarget(
            SimVector3 selfPosition,
            SimVector3 selfForwardXZ,
            SimVector3 targetPosition,
            bool hasUnobstructedLineOfSight,
            float sightRangeMultiplier = 1.0f)
        {
            if (!hasUnobstructedLineOfSight)
            {
                return false;
            }

            float mul = SimMath.IsFinite(sightRangeMultiplier) && sightRangeMultiplier > 0f ? sightRangeMultiplier : 1.0f;
            float dist = SimVector3.DistanceXZ(selfPosition, targetPosition);
            if (dist > Config.SightRangeMeters * mul)
            {
                return false;
            }

            // Close proximity (< 3.5m) alerts human raiders regardless of facing cone.
            if (dist <= 3.5f)
            {
                return true;
            }

            SimVector3 dirToTarget = (targetPosition - selfPosition).NormalizedXZ();
            SimVector3 forward = selfForwardXZ.NormalizedXZ();
            if (forward.Equals(SimVector3.Zero))
            {
                return true;
            }

            return SimVector3.DotXZ(forward, dirToTarget) >= Config.SightCosThreshold;
        }

        public RaiderTickDecision Tick(
            double deltaSeconds,
            double currentTimeSeconds,
            SimVector3 selfPosition,
            SimVector3 selfForwardXZ,
            IReadOnlyList<AiTargetCandidate> hostileTargets,
            NoiseEventBus noiseBus)
        {
            if (IsDead)
            {
                return new RaiderTickDecision(
                    RaiderAiState.Dead, selfPosition, 0f, false,
                    CombatFaction.Player, -1, 0, 0f, false, default, false, selfPosition, false,
                    false, selfPosition, false, IsReloading, CurrentAmmoInMag, false, SimVector3.Zero, 0f, false, Config.WeaponId);
            }

            _tickCounter++;
            float dt = (float)SimMath.SanitizeDelta(deltaSeconds);
            if (_attackCooldownRemaining > 0f)
            {
                _attackCooldownRemaining = Math.Max(0f, _attackCooldownRemaining - dt);
            }

            if (CalloutCooldownRemainingSeconds > 0f)
            {
                CalloutCooldownRemainingSeconds = Math.Max(0f, CalloutCooldownRemainingSeconds - dt);
            }

            bool finishedReloadThisTick = false;
            if (IsReloading)
            {
                ReloadRemainingSeconds = Math.Max(0f, ReloadRemainingSeconds - dt);
                if (ReloadRemainingSeconds <= 0f)
                {
                    IsReloading = false;
                    CurrentAmmoInMag = Config.MagazineSize > 0 ? Config.MagazineSize : 0;
                    finishedReloadThisTick = true;
                }
            }

            _strafeTimerRemaining -= dt;
            if (_strafeTimerRemaining <= 0f)
            {
                StrafeDirectionSign = -StrafeDirectionSign;
                _strafeTimerRemaining = Config.StrafeIntervalSeconds;
            }

            // 1) Evaluate all hostile targets (both Player AND Zombies!)
            bool hasVisibleTarget = TrySelectBestVisibleTarget(
                selfPosition,
                selfForwardXZ,
                hostileTargets,
                out AiTargetCandidate bestTarget,
                out float distToTarget);

            if (hasVisibleTarget)
            {
                bool targetChanged = !_hasSeenAnyTarget ||
                                     _lastSeenTargetEntityId != bestTarget.TargetId ||
                                     _lastSeenTargetFaction != bestTarget.Faction;
                bool newlyAcquired = !_hadVisibleTargetLastTick || targetChanged;
                if (newlyAcquired)
                {
                    ReactionRemainingSeconds = Config.ReactionTimeSeconds;
                    if (targetChanged)
                    {
                        HasIssuedCalloutForCurrentTarget = false;
                    }
                }

                if (ReactionRemainingSeconds > 0f)
                {
                    ReactionRemainingSeconds = Math.Max(0f, ReactionRemainingSeconds - dt);
                }

                _hadVisibleTargetLastTick = true;
                _hasSeenAnyTarget = true;
                _lastSeenTargetEntityId = bestTarget.TargetId;
                _lastSeenTargetFaction = bestTarget.Faction;

                CurrentTargetPosition = bestTarget.Position;
                CurrentTargetFaction = bestTarget.Faction;
                CurrentTargetEntityId = bestTarget.TargetId;
                _loseSightTimerRemaining = Config.LoseSightGraceSeconds;

                bool triggeredCallout = false;
                SimVector3 calloutPos = SimVector3.Zero;
                float calloutRadius = 0f;
                if (Config.SquadCalloutRadiusMeters > 0f &&
                    !HasIssuedCalloutForCurrentTarget &&
                    CalloutCooldownRemainingSeconds <= 0f)
                {
                    HasIssuedCalloutForCurrentTarget = true;
                    CalloutCooldownRemainingSeconds = Config.SquadCalloutCooldownSeconds;
                    triggeredCallout = true;
                    calloutPos = bestTarget.Position;
                    calloutRadius = Config.SquadCalloutRadiusMeters;
                    noiseBus?.Emit(
                        selfPosition,
                        calloutRadius,
                        0.78f,
                        NoiseSourceType.RaiderCallout,
                        currentTimeSeconds,
                        _tickCounter,
                        CombatFaction.Raider,
                        RaiderId);
                }

                bool useMeleeFallback = Config.Style == RaiderCombatStyle.FirearmLoud &&
                                        Config.MeleeSwitchDistanceMeters > 0f &&
                                        !string.IsNullOrEmpty(Config.SecondaryMeleeWeaponId) &&
                                        distToTarget < Config.MeleeSwitchDistanceMeters;

                if (Config.Style == RaiderCombatStyle.FirearmLoud && !useMeleeFallback)
                {
                    return TickFirearmEngagement(
                        currentTimeSeconds,
                        selfPosition,
                        bestTarget,
                        distToTarget,
                        noiseBus,
                        triggeredCallout,
                        calloutPos,
                        calloutRadius,
                        finishedReloadThisTick);
                }

                return TickMeleeEngagement(
                    currentTimeSeconds,
                    selfPosition,
                    bestTarget,
                    distToTarget,
                    noiseBus,
                    triggeredCallout,
                    calloutPos,
                    calloutRadius,
                    useMeleeFallback);
            }

            _hadVisibleTargetLastTick = false;

            // 2) Listen to shared NoiseEventBus (ignoring our own shots/footsteps/callouts via RaiderId)
            if (noiseBus != null &&
                noiseBus.TryFindStrongestAudibleEvent(
                    selfPosition,
                    currentTimeSeconds,
                    NoiseMemorySeconds,
                    Config.HearingMultiplier,
                    out NoiseEvent heard,
                    ignoreSourceEntityId: RaiderId) &&
                heard.Id != _lastProcessedNoiseId)
            {
                _lastProcessedNoiseId = heard.Id;
                CurrentTargetPosition = heard.Position;
                _investigateTimerRemaining = FloorAwareNavigationRules.ComputeFloorAwareInvestigateTimeout(
                    Config.InvestigateTimeoutSeconds,
                    selfPosition,
                    heard.Position);
                if (State != RaiderAiState.Engage)
                {
                    State = heard.SourceType == NoiseSourceType.TripwireAlarm
                        ? RaiderAiState.Engage
                        : RaiderAiState.InvestigateNoise;
                    if (heard.SourceType == NoiseSourceType.TripwireAlarm)
                    {
                        _loseSightTimerRemaining = Config.LoseSightGraceSeconds;
                    }
                }
            }

            // 3) Grace period after losing sight -> push toward last known position
            if (State == RaiderAiState.Engage || State == RaiderAiState.HoldDistance)
            {
                _loseSightTimerRemaining -= dt;
                if (_loseSightTimerRemaining <= 0f)
                {
                    State = RaiderAiState.InvestigateNoise;
                    _investigateTimerRemaining = FloorAwareNavigationRules.ComputeFloorAwareInvestigateTimeout(
                        Config.InvestigateTimeoutSeconds * 0.65f,
                        selfPosition,
                        CurrentTargetPosition);
                }
                else
                {
                    State = RaiderAiState.Engage;
                    return new RaiderTickDecision(
                        RaiderAiState.Engage, CurrentTargetPosition, Config.CombatSpeed, false,
                        CurrentTargetFaction, CurrentTargetEntityId, 0, 0f, false, default, false,
                        CurrentTargetPosition, true,
                        false, CurrentTargetPosition, false, IsReloading, CurrentAmmoInMag, false, SimVector3.Zero, 0f, false, Config.WeaponId);
                }
            }

            // 4) Investigate heard sound
            if (State == RaiderAiState.InvestigateNoise)
            {
                _investigateTimerRemaining -= dt;
                bool arrived = FloorAwareNavigationRules.IsWithinArrival3D(
                    selfPosition,
                    CurrentTargetPosition,
                    ArrivalToleranceMeters,
                    FloorAwareNavigationRules.MaxSameFloorVerticalDeltaMeters);
                if (_investigateTimerRemaining <= 0f || arrived)
                {
                    State = RaiderAiState.Patrol;
                    _roam.OnAlertEnded(selfPosition);
                }
                else
                {
                    return new RaiderTickDecision(
                        RaiderAiState.InvestigateNoise, CurrentTargetPosition, Config.CombatSpeed * 0.85f, false,
                        CombatFaction.Player, -1, 0, 0f, false, default, false, CurrentTargetPosition, true,
                        false, CurrentTargetPosition, false, IsReloading, CurrentAmmoInMag, false, SimVector3.Zero, 0f, false, Config.WeaponId);
                }
            }

            // 5) Default: Free-roam patrol around RoamAnchorPosition
            State = RaiderAiState.Patrol;
            _roam.Tick(
                dt,
                selfPosition,
                Config.PatrolSpeed,
                out SimVector3 roamDest,
                out float roamSpeed,
                out bool isPaused,
                out SimVector3 ambientLook);
            CurrentTargetPosition = roamDest;
            return new RaiderTickDecision(
                RaiderAiState.Patrol, roamDest, roamSpeed, false,
                CombatFaction.Player, -1, 0, 0f, false, default, false, ambientLook, isPaused, isPaused, ambientLook,
                false, IsReloading, CurrentAmmoInMag, false, SimVector3.Zero, 0f, false, Config.WeaponId);
        }

        private RaiderTickDecision TickFirearmEngagement(
            double currentTimeSeconds,
            SimVector3 selfPosition,
            AiTargetCandidate target,
            float distToTarget,
            NoiseEventBus noiseBus,
            bool triggeredCallout,
            SimVector3 calloutPos,
            float calloutRadius,
            bool finishedReloadThisTick)
        {
            SimVector3 away = (selfPosition - target.Position).NormalizedXZ();
            if (away.Equals(SimVector3.Zero))
            {
                away = new SimVector3(0f, 0f, -1f);
            }

            SimVector3 toward = new SimVector3(-away.X, 0f, -away.Z);
            SimVector3 perp = new SimVector3(-away.Z, 0f, away.X);

            // Tactical range management with strafing and flanking arcs
            SimVector3 desiredDest;
            float moveSpeed;
            if (distToTarget > Config.PreferredMaxRangeMeters)
            {
                State = RaiderAiState.Engage;
                if (Config.FlankAngleDegrees > 0.1f)
                {
                    double rad = Config.FlankAngleDegrees * StrafeDirectionSign * (Math.PI / 180.0);
                    float c = (float)Math.Cos(rad);
                    float s = (float)Math.Sin(rad);
                    var flankDir = new SimVector3(
                        (toward.X * c) - (toward.Z * s),
                        0f,
                        (toward.X * s) + (toward.Z * c));
                    float stepDist = Math.Min(distToTarget, Math.Max(4.0f, distToTarget - (Config.PreferredMaxRangeMeters * 0.5f)));
                    desiredDest = selfPosition + (flankDir * stepDist);
                }
                else
                {
                    desiredDest = target.Position;
                }

                moveSpeed = Config.CombatSpeed;
            }
            else if (distToTarget < Config.PreferredMinRangeMeters)
            {
                State = RaiderAiState.HoldDistance;
                float retreatDist = Config.PreferredMinRangeMeters - distToTarget + 2.5f;
                desiredDest = selfPosition + (away * retreatDist) + (perp * (StrafeDirectionSign * Math.Min(0.8f, Config.StrafeDistanceMeters * 0.25f)));
                moveSpeed = Config.CombatSpeed * 0.85f;
            }
            else
            {
                State = RaiderAiState.HoldDistance;
                if (IsReloading)
                {
                    desiredDest = selfPosition + (away * 1.6f) + (perp * (StrafeDirectionSign * Math.Max(1.0f, Config.StrafeDistanceMeters * 0.6f)));
                    moveSpeed = Config.CombatSpeed * 0.52f;
                }
                else if (Config.StrafeDistanceMeters > 0.01f)
                {
                    desiredDest = selfPosition + (perp * (StrafeDirectionSign * Config.StrafeDistanceMeters));
                    moveSpeed = Config.CombatSpeed * 0.55f;
                }
                else
                {
                    desiredDest = selfPosition;
                    moveSpeed = 0f;
                }
            }

            bool fireShot = false;
            bool startedReloadThisTick = false;
            NoiseEvent emitted = default;
            bool hasNoise = false;

            if (!IsReloading && Config.MagazineSize > 0 && CurrentAmmoInMag <= 0)
            {
                StartReload(out startedReloadThisTick);
            }
            else if (!IsReloading &&
                     !finishedReloadThisTick &&
                     ReactionRemainingSeconds <= 0f &&
                     distToTarget <= Config.AttackRangeMeters &&
                     _attackCooldownRemaining <= 0f)
            {
                fireShot = true;
                AttacksPerformed++;
                _shotsInCurrentBurst++;

                if (Config.MagazineSize > 0)
                {
                    CurrentAmmoInMag = Math.Max(0, CurrentAmmoInMag - 1);
                    if (CurrentAmmoInMag == 0 && Config.ReloadDurationSeconds > 0f)
                    {
                        StartReload(out startedReloadThisTick);
                    }
                }

                if (!IsReloading)
                {
                    if (_shotsInCurrentBurst >= Config.BurstCount && Config.BurstPauseSeconds > 0f)
                    {
                        _shotsInCurrentBurst = 0;
                        _attackCooldownRemaining = Config.BurstPauseSeconds;
                    }
                    else
                    {
                        _attackCooldownRemaining = Config.AttackCooldownSeconds;
                    }
                }

                if (noiseBus != null)
                {
                    emitted = noiseBus.Emit(
                        selfPosition,
                        Config.AttackNoiseRadiusMeters,
                        Config.AttackNoiseIntensity,
                        NoiseSourceType.Gunshot,
                        currentTimeSeconds,
                        _tickCounter,
                        CombatFaction.Raider,
                        RaiderId);
                    hasNoise = true;
                }
                else
                {
                    emitted = new NoiseEvent(
                        0, selfPosition, Config.AttackNoiseRadiusMeters, Config.AttackNoiseIntensity,
                        NoiseSourceType.Gunshot, currentTimeSeconds, _tickCounter, CombatFaction.Raider, RaiderId);
                    hasNoise = true;
                }
            }

            return new RaiderTickDecision(
                State,
                desiredDest,
                moveSpeed,
                fireShot,
                target.Faction,
                target.TargetId,
                fireShot ? Config.AttackDamage : 0,
                fireShot && target.Faction == CombatFaction.Player ? Config.BleedChanceOnPlayerHit : 0f,
                isRangedShot: true,
                emittedNoise: emitted,
                hasEmittedNoise: hasNoise,
                facingTargetPosition: target.Position,
                hasFacingTarget: true,
                isRoamingPaused: false,
                ambientLookTarget: target.Position,
                startedReloadThisTick: startedReloadThisTick,
                isReloading: IsReloading,
                currentAmmoInMag: CurrentAmmoInMag,
                triggeredSquadCalloutThisTick: triggeredCallout,
                calloutTargetPosition: calloutPos,
                calloutRadiusMeters: calloutRadius,
                isMeleeFallbackActive: false,
                activeWeaponId: Config.WeaponId);
        }

        private RaiderTickDecision TickMeleeEngagement(
            double currentTimeSeconds,
            SimVector3 selfPosition,
            AiTargetCandidate target,
            float distToTarget,
            NoiseEventBus noiseBus,
            bool triggeredCallout,
            SimVector3 calloutPos,
            float calloutRadius,
            bool isMeleeFallback)
        {
            State = RaiderAiState.Engage;

            float effectiveRange = isMeleeFallback ? 2.5f : Config.AttackRangeMeters;
            float effectiveNoiseRadius = isMeleeFallback ? 6.5f : Config.AttackNoiseRadiusMeters;
            float effectiveNoiseIntensity = isMeleeFallback ? 0.32f : Config.AttackNoiseIntensity;
            int effectiveDamage = isMeleeFallback ? 22 : Config.AttackDamage;
            string activeWeaponId = isMeleeFallback ? Config.SecondaryMeleeWeaponId : Config.WeaponId;

            bool strike = false;
            NoiseEvent emitted = default;
            bool hasNoise = false;

            if (ReactionRemainingSeconds <= 0f &&
                distToTarget <= effectiveRange &&
                IsWithinMeleeVerticalReach(selfPosition, target.Position) &&
                _attackCooldownRemaining <= 0f)
            {
                strike = true;
                AttacksPerformed++;
                _attackCooldownRemaining = isMeleeFallback ? 0.95f : Config.AttackCooldownSeconds;

                if (noiseBus != null)
                {
                    emitted = noiseBus.Emit(
                        selfPosition,
                        effectiveNoiseRadius,
                        effectiveNoiseIntensity,
                        NoiseSourceType.MeleeSwing,
                        currentTimeSeconds,
                        _tickCounter,
                        CombatFaction.Raider,
                        RaiderId);
                    hasNoise = true;
                }
                else
                {
                    emitted = new NoiseEvent(
                        0, selfPosition, effectiveNoiseRadius, effectiveNoiseIntensity,
                        NoiseSourceType.MeleeSwing, currentTimeSeconds, _tickCounter, CombatFaction.Raider, RaiderId);
                    hasNoise = true;
                }
            }

            return new RaiderTickDecision(
                RaiderAiState.Engage,
                target.Position,
                Config.CombatSpeed,
                strike,
                target.Faction,
                target.TargetId,
                strike ? effectiveDamage : 0,
                strike && target.Faction == CombatFaction.Player ? Config.BleedChanceOnPlayerHit : 0f,
                isRangedShot: false,
                emittedNoise: emitted,
                hasEmittedNoise: hasNoise,
                facingTargetPosition: target.Position,
                hasFacingTarget: true,
                isRoamingPaused: false,
                ambientLookTarget: target.Position,
                startedReloadThisTick: false,
                isReloading: IsReloading,
                currentAmmoInMag: CurrentAmmoInMag,
                triggeredSquadCalloutThisTick: triggeredCallout,
                calloutTargetPosition: calloutPos,
                calloutRadiusMeters: calloutRadius,
                isMeleeFallbackActive: isMeleeFallback,
                activeWeaponId: activeWeaponId);
        }

        private void StartReload(out bool startedReloadThisTick)
        {
            IsReloading = true;
            ReloadRemainingSeconds = Math.Max(0.1f, Config.ReloadDurationSeconds);
            _shotsInCurrentBurst = 0;
            startedReloadThisTick = true;
        }

        private static bool IsWithinMeleeVerticalReach(SimVector3 selfPosition, SimVector3 targetPosition)
        {
            float verticalDelta = Math.Abs(targetPosition.Y - selfPosition.Y);
            return SimMath.IsFinite(verticalDelta) && verticalDelta <= MaxMeleeVerticalDeltaMeters;
        }

        private bool TrySelectBestVisibleTarget(
            SimVector3 selfPosition,
            SimVector3 selfForwardXZ,
            IReadOnlyList<AiTargetCandidate> candidates,
            out AiTargetCandidate best,
            out float bestDistance)
        {
            best = default;
            bestDistance = float.MaxValue;
            if (candidates == null || candidates.Count == 0)
            {
                return false;
            }

            bool found = false;
            float bestPriority = float.MinValue;

            for (int i = 0; i < candidates.Count; i++)
            {
                AiTargetCandidate c = candidates[i];
                if (!c.IsAlive || c.Faction == CombatFaction.Raider)
                {
                    continue;
                }

                if (!CanSeeTarget(selfPosition, selfForwardXZ, c.Position, c.HasLineOfSight, c.SightRangeMultiplier))
                {
                    continue;
                }

                float dist = SimVector3.DistanceXZ(selfPosition, c.Position);
                // Priority: closer threats score much higher; an immediately lunging zombie (< 6m)
                // takes top survival priority, while at mid-range a player has a slight threat bonus.
                float baseWeight = c.ThreatWeight > 0f ? c.ThreatWeight : 1.0f;
                float factionBias = c.Faction == CombatFaction.Player ? 1.15f : 1.0f;
                if (c.Faction == CombatFaction.Zombie && dist <= 6.0f)
                {
                    factionBias = 1.45f;
                }

                float priority = (factionBias * baseWeight) / (dist + 1.5f);
                if (!found || priority > bestPriority)
                {
                    found = true;
                    bestPriority = priority;
                    best = c;
                    bestDistance = dist;
                }
            }

            return found;
        }
    }
}
