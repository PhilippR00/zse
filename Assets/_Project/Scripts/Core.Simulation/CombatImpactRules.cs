using System;

namespace ZSE.Core.Simulation
{
    public enum CombatHitZone : byte
    {
        Body = 0,
        Head = 1
    }

    public enum CombatSurfaceType : byte
    {
        None = 0,
        Flesh = 1,
        ConcreteAsphalt = 2,
        Metal = 3,
        Wood = 4,
        DirtFoliage = 5
    }

    public enum MeleeWeaponCategory : byte
    {
        Blunt = 0,
        Blade = 1
    }

    public readonly struct CombatWeaponFeelProfile
    {
        public string WeaponId { get; }
        public MeleeWeaponCategory MeleeCategory { get; }
        public float MuzzleFlashScale { get; }
        public float MuzzleLightIntensity { get; }
        public float MuzzleLightRange { get; }
        public float MuzzleLightDurationSeconds { get; }
        public float HeatPerShot { get; }
        public float KnockbackImpulseMeters { get; }
        public float CameraKickPitchDegrees { get; }
        public float CameraKickYawDegrees { get; }
        public float CameraKickRollDegrees { get; }
        public float MeleeHitStopSeconds { get; }
        public float TracerSpeedMps { get; }
        public float TracerLengthMeters { get; }
        public float TracerWidthMeters { get; }
        public float BloodScale { get; }
        public bool HasMuzzleBrakeJets { get; }
        public bool IsSuppressed { get; }

        public CombatWeaponFeelProfile(
            string weaponId,
            MeleeWeaponCategory meleeCategory,
            float muzzleFlashScale,
            float muzzleLightIntensity,
            float muzzleLightRange,
            float muzzleLightDurationSeconds,
            float heatPerShot,
            float knockbackImpulseMeters,
            float cameraKickPitchDegrees,
            float cameraKickYawDegrees,
            float cameraKickRollDegrees,
            float meleeHitStopSeconds,
            float tracerSpeedMps,
            float tracerLengthMeters,
            float tracerWidthMeters,
            float bloodScale,
            bool hasMuzzleBrakeJets,
            bool isSuppressed)
        {
            WeaponId = weaponId ?? string.Empty;
            MeleeCategory = meleeCategory;
            MuzzleFlashScale = muzzleFlashScale;
            MuzzleLightIntensity = muzzleLightIntensity;
            MuzzleLightRange = muzzleLightRange;
            MuzzleLightDurationSeconds = muzzleLightDurationSeconds;
            HeatPerShot = heatPerShot;
            KnockbackImpulseMeters = knockbackImpulseMeters;
            CameraKickPitchDegrees = cameraKickPitchDegrees;
            CameraKickYawDegrees = cameraKickYawDegrees;
            CameraKickRollDegrees = cameraKickRollDegrees;
            MeleeHitStopSeconds = meleeHitStopSeconds;
            TracerSpeedMps = tracerSpeedMps;
            TracerLengthMeters = tracerLengthMeters;
            TracerWidthMeters = tracerWidthMeters;
            BloodScale = bloodScale;
            HasMuzzleBrakeJets = hasMuzzleBrakeJets;
            IsSuppressed = isSuppressed;
        }
    }

    /// <summary>
    /// Stateless deterministic combat impact, headshot, surface classification, barrel-heat,
    /// two-phase melee swing, and weapon-feel rules.
    /// Zero UnityEngine references and zero static object fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public static class CombatImpactRules
    {
        public const float DefaultHeadshotDamageMultiplier = 1.75f;
        public const float DefaultHeadCenterOffsetMeters = 1.56f;
        public const float DefaultRunnerHeadCenterOffsetMeters = 1.42f;
        public const float HeadBoneToCenterOffsetMeters = 0.09f;
        public const float DefaultHeadRadiusMeters = 0.12f;
        public const float HeadHeightLowerFactor = 0.85f;
        public const float HeadHeightUpperFactor = 1.15f;
        public const float DefaultMeleeCloseRangeMeters = 0.70f;
        public const float DefaultMeleeMaxVerticalDeltaMeters = 2.20f;
        public const float BarrelAfterSmokeThreshold01 = 0.28f;

        private const float BarrelHeatLinearCoolPerSecond = 0.10f;
        private const float BarrelHeatProportionalCoolPerSecond = 0.25f;
        private const float MeleeWindupEnd = 0.24f;
        private const float MeleeSnapEnd = 0.52f;

        public static float ComputeEffectiveHeadshotMultiplier(
            float baseMultiplier,
            float skillBonusMultiplier)
        {
            float safeBase = SimMath.IsFinite(baseMultiplier)
                ? Math.Max(1.0f, baseMultiplier)
                : DefaultHeadshotDamageMultiplier;
            float safeBonus = SimMath.IsFinite(skillBonusMultiplier)
                ? Math.Max(1.0f, skillBonusMultiplier)
                : 1.0f;
            return Math.Clamp(safeBase * safeBonus, 1.0f, 4.0f);
        }

        public static int ApplyHitZoneDamage(
            int baseDamage,
            CombatHitZone hitZone,
            float headshotMultiplier = DefaultHeadshotDamageMultiplier)
        {
            if (baseDamage <= 0)
            {
                return 0;
            }

            if (hitZone != CombatHitZone.Head)
            {
                return baseDamage;
            }

            float multiplier = SimMath.IsFinite(headshotMultiplier)
                ? Math.Max(1.0f, headshotMultiplier)
                : DefaultHeadshotDamageMultiplier;

            int scaled = (int)Math.Round(baseDamage * (double)multiplier, MidpointRounding.AwayFromZero);
            return Math.Max(1, scaled);
        }

        public static MeleeWeaponCategory ClassifyMeleeCategory(string weaponId)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                return MeleeWeaponCategory.Blunt;
            }

            string id = weaponId.Trim();
            if (string.Equals(id, "melee_combat_knife", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "melee_machete", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "melee_fire_axe", StringComparison.OrdinalIgnoreCase))
            {
                return MeleeWeaponCategory.Blade;
            }

            return MeleeWeaponCategory.Blunt;
        }

        public static CombatSurfaceType ClassifySurfaceFromNames(
            string materialName,
            string objectName,
            string tagName,
            bool isTerrain)
        {
            if (isTerrain)
            {
                return CombatSurfaceType.DirtFoliage;
            }

            CombatSurfaceType fromMaterial = TryClassifySingleName(materialName);
            if (fromMaterial != CombatSurfaceType.None)
            {
                return fromMaterial;
            }

            CombatSurfaceType fromTag = TryClassifySingleName(tagName);
            if (fromTag != CombatSurfaceType.None)
            {
                return fromTag;
            }

            CombatSurfaceType fromObject = TryClassifySingleName(objectName);
            if (fromObject != CombatSurfaceType.None)
            {
                return fromObject;
            }

            return CombatSurfaceType.ConcreteAsphalt;
        }

        public static CombatWeaponFeelProfile GetWeaponFeelProfile(
            string weaponId,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            string id = string.IsNullOrWhiteSpace(weaponId) ? string.Empty : weaponId.Trim();

            if (string.Equals(id, "melee_combat_knife", StringComparison.OrdinalIgnoreCase))
            {
                return CreateMeleeProfile(id, MeleeWeaponCategory.Blade, 0.10f, 0.35f, 0.25f, 0.30f, 0f, 0.95f);
            }

            if (string.Equals(id, "melee_police_baton", StringComparison.OrdinalIgnoreCase))
            {
                return CreateMeleeProfile(id, MeleeWeaponCategory.Blunt, 0.28f, 0.75f, 0.35f, 0.45f, 0.030f, 0.65f);
            }

            if (string.Equals(id, "melee_machete", StringComparison.OrdinalIgnoreCase))
            {
                return CreateMeleeProfile(id, MeleeWeaponCategory.Blade, 0.24f, 0.85f, 0.50f, 0.65f, 0f, 1.25f);
            }

            if (string.Equals(id, "melee_baseball_bat", StringComparison.OrdinalIgnoreCase))
            {
                return CreateMeleeProfile(id, MeleeWeaponCategory.Blunt, 0.46f, 1.15f, 0.50f, 0.70f, 0.038f, 0.80f);
            }

            if (string.Equals(id, "melee_crowbar", StringComparison.OrdinalIgnoreCase))
            {
                return CreateMeleeProfile(id, MeleeWeaponCategory.Blunt, 0.42f, 1.25f, 0.55f, 0.75f, 0.042f, 0.85f);
            }

            if (string.Equals(id, "melee_pipe_wrench", StringComparison.OrdinalIgnoreCase))
            {
                return CreateMeleeProfile(id, MeleeWeaponCategory.Blunt, 0.50f, 1.45f, 0.65f, 0.85f, 0.048f, 0.90f);
            }

            if (string.Equals(id, "melee_fire_axe", StringComparison.OrdinalIgnoreCase))
            {
                return CreateMeleeProfile(id, MeleeWeaponCategory.Blade, 0.78f, 1.85f, 0.80f, 1.15f, 0f, 1.45f);
            }

            if (string.Equals(id, "melee_sledgehammer", StringComparison.OrdinalIgnoreCase))
            {
                return CreateMeleeProfile(id, MeleeWeaponCategory.Blunt, 1.05f, 2.45f, 1.00f, 1.45f, 0.065f, 1.20f);
            }

            if (string.Equals(id, "gun_pistol_9mm", StringComparison.OrdinalIgnoreCase))
            {
                return CreateFirearmProfile(id, attachments, 0.78f, 3.4f, 5.2f, 0.040f, 0.11f, 0.18f, 1.10f, 0.32f, 0.25f, 180f, 3.8f, 0.022f, 0.95f);
            }

            if (string.Equals(id, "gun_smg_9mm", StringComparison.OrdinalIgnoreCase))
            {
                return CreateFirearmProfile(id, attachments, 0.85f, 3.8f, 5.8f, 0.038f, 0.09f, 0.16f, 0.85f, 0.42f, 0.28f, 210f, 4.4f, 0.022f, 0.90f);
            }

            if (string.Equals(id, "gun_carbine_556", StringComparison.OrdinalIgnoreCase))
            {
                return CreateFirearmProfile(id, attachments, 1.15f, 5.4f, 7.5f, 0.045f, 0.13f, 0.36f, 1.55f, 0.48f, 0.36f, 290f, 6.5f, 0.026f, 1.18f);
            }

            if (string.Equals(id, "gun_dmr_sks", StringComparison.OrdinalIgnoreCase))
            {
                return CreateFirearmProfile(id, attachments, 1.32f, 6.2f, 8.4f, 0.050f, 0.16f, 0.52f, 2.10f, 0.55f, 0.42f, 310f, 7.2f, 0.030f, 1.32f);
            }

            if (string.Equals(id, "gun_shotgun_12g", StringComparison.OrdinalIgnoreCase))
            {
                return CreateFirearmProfile(id, attachments, 1.65f, 7.6f, 9.5f, 0.058f, 0.24f, 0.88f, 3.10f, 0.78f, 0.65f, 160f, 3.2f, 0.018f, 1.45f);
            }

            if (string.Equals(id, "gun_sniper_308", StringComparison.OrdinalIgnoreCase))
            {
                return CreateFirearmProfile(id, attachments, 1.85f, 8.8f, 11.0f, 0.060f, 0.28f, 0.95f, 3.45f, 0.65f, 0.55f, 380f, 9.5f, 0.034f, 1.60f);
            }

            if (id.StartsWith("gun_", StringComparison.OrdinalIgnoreCase))
            {
                return CreateFirearmProfile(id, attachments, 0.78f, 3.4f, 5.2f, 0.040f, 0.11f, 0.18f, 1.10f, 0.32f, 0.25f, 180f, 3.8f, 0.022f, 0.95f);
            }

            return CreateMeleeProfile(id, ClassifyMeleeCategory(id), 0.18f, 0.55f, 0.30f, 0.35f, 0.030f, 0.55f);
        }

        public static float StepBarrelHeat(
            float currentHeat01,
            float deltaSeconds,
            int shotsFired,
            float heatPerShot,
            out bool shouldEmitAfterSmoke)
        {
            float heat = SimMath.ClampFinite(currentHeat01, 0f, 1f, 0f);
            float dt = SimMath.IsFinite(deltaSeconds) && deltaSeconds > 0f ? deltaSeconds : 0f;
            float perShot = SimMath.IsFinite(heatPerShot) && heatPerShot > 0f ? heatPerShot : 0f;

            if (dt > 0f && heat > 0f)
            {
                float coolRate = BarrelHeatLinearCoolPerSecond + (heat * BarrelHeatProportionalCoolPerSecond);
                heat = Math.Max(0f, heat - (coolRate * dt));
            }

            if (shotsFired > 0 && perShot > 0f)
            {
                heat = Math.Min(1f, heat + (shotsFired * perShot));
            }

            shouldEmitAfterSmoke = heat >= BarrelAfterSmokeThreshold01;
            return heat;
        }

        public static void EvaluateMeleeSwingPhase(
            float progress01,
            out float swingArc01,
            out float windup01,
            out bool inSnapThrough)
        {
            float p = SimMath.ClampFinite(progress01, 0f, 1f, 0f);

            if (p < MeleeWindupEnd)
            {
                float u = p / MeleeWindupEnd;
                windup01 = u * (2f - u);
                swingArc01 = 0f;
                inSnapThrough = false;
                return;
            }

            if (p <= MeleeSnapEnd)
            {
                float u = (p - MeleeWindupEnd) / (MeleeSnapEnd - MeleeWindupEnd);
                float inv = 1f - u;
                swingArc01 = 1f - (inv * inv * inv);
                windup01 = 1f - u;
                inSnapThrough = true;
                return;
            }

            float recoveryU = (p - MeleeSnapEnd) / (1f - MeleeSnapEnd);
            float smooth = recoveryU * recoveryU * (3f - (2f * recoveryU));
            swingArc01 = Math.Max(0f, 1f - smooth);
            windup01 = 0f;
            inSnapThrough = false;
        }

        public static CombatHitZone ClassifyHitZoneByHeight(
            float hitY,
            float rootY,
            float headCenterY,
            float headRadiusMeters = DefaultHeadRadiusMeters)
        {
            if (!SimMath.IsFinite(hitY))
            {
                return CombatHitZone.Body;
            }

            float safeRootY = SimMath.SanitizeFinite(rootY, 0f);
            float radius = SimMath.IsFinite(headRadiusMeters) ? Math.Max(0.05f, headRadiusMeters) : DefaultHeadRadiusMeters;
            float effectiveHeadY = SimMath.IsFinite(headCenterY) && headCenterY > safeRootY + 0.4f
                ? headCenterY
                : safeRootY + DefaultHeadCenterOffsetMeters;

            float minHeadY = effectiveHeadY - (radius * HeadHeightLowerFactor);
            float maxHeadY = effectiveHeadY + (radius * HeadHeightUpperFactor);
            return hitY >= minHeadY && hitY <= maxHeadY
                ? CombatHitZone.Head
                : CombatHitZone.Body;
        }

        /// <summary>
        /// Strict 3D anatomical head-sphere hit-zone check with zero horizontal cylinder bleed onto shoulders/upper chest.
        /// </summary>
        public static CombatHitZone ClassifyHitZone3D(
            SimVector3 hitPoint,
            SimVector3 headCenter,
            float headRadiusMeters = DefaultHeadRadiusMeters)
        {
            if (!SimMath.IsFinite(hitPoint.X) || !SimMath.IsFinite(hitPoint.Y) || !SimMath.IsFinite(hitPoint.Z) ||
                !SimMath.IsFinite(headCenter.X) || !SimMath.IsFinite(headCenter.Y) || !SimMath.IsFinite(headCenter.Z))
            {
                return CombatHitZone.Body;
            }

            float radius = SimMath.IsFinite(headRadiusMeters) ? Math.Max(0.05f, headRadiusMeters) : DefaultHeadRadiusMeters;
            float dx = hitPoint.X - headCenter.X;
            float dy = hitPoint.Y - headCenter.Y;
            float dz = hitPoint.Z - headCenter.Z;
            return (dx * dx) + (dy * dy) + (dz * dz) <= radius * radius
                ? CombatHitZone.Head
                : CombatHitZone.Body;
        }

        /// <summary>
        /// Tight head classification for single-capsule targets without a dedicated head collider:
        /// accepts either a direct 3D head-sphere hit or a ray passing directly through the anatomical head sphere
        /// at tight skull height (rejects wide shoulder/collarbone hits on oversized body capsules).
        /// </summary>
        public static CombatHitZone ClassifyHitZoneWithRayFallback(
            SimVector3 hitPoint,
            float rootY,
            SimVector3 headCenter,
            float headRadiusMeters,
            SimVector3 rayOrigin,
            SimVector3 rayDirection)
        {
            if (ClassifyHitZone3D(hitPoint, headCenter, headRadiusMeters) == CombatHitZone.Head)
            {
                return CombatHitZone.Head;
            }

            if (ClassifyHitZoneByHeight(hitPoint.Y, rootY, headCenter.Y, headRadiusMeters) != CombatHitZone.Head)
            {
                return CombatHitZone.Body;
            }

            float dirLenSq = (rayDirection.X * rayDirection.X) + (rayDirection.Y * rayDirection.Y) + (rayDirection.Z * rayDirection.Z);
            if (!SimMath.IsFinite(dirLenSq) || dirLenSq <= 1e-6f)
            {
                return CombatHitZone.Body;
            }

            float invLen = 1.0f / (float)Math.Sqrt(dirLenSq);
            float dx = rayDirection.X * invLen;
            float dy = rayDirection.Y * invLen;
            float dz = rayDirection.Z * invLen;

            float ox = headCenter.X - rayOrigin.X;
            float oy = headCenter.Y - rayOrigin.Y;
            float oz = headCenter.Z - rayOrigin.Z;
            float t = (ox * dx) + (oy * dy) + (oz * dz);
            if (!SimMath.IsFinite(t) || t < 0f)
            {
                return CombatHitZone.Body;
            }

            float cx = ox - (dx * t);
            float cy = oy - (dy * t);
            float cz = oz - (dz * t);
            float radius = SimMath.IsFinite(headRadiusMeters) ? Math.Max(0.05f, headRadiusMeters) : DefaultHeadRadiusMeters;
            return (cx * cx) + (cy * cy) + (cz * cz) <= radius * radius
                ? CombatHitZone.Head
                : CombatHitZone.Body;
        }

        /// <summary>
        /// Evaluates melee range to the target's collider surface while checking facing arc against target center
        /// and bounding vertical delta so players hit enemies reliably at point-blank, on slopes, and at edge of reach
        /// without hitting behind their back or across floors.
        /// </summary>
        public static bool IsWithinMeleeSurfaceRange(
            SimVector3 attackerFootPosition,
            SimVector3 attackerForwardXZ,
            float rangeMeters,
            SimVector3 targetClosestPoint,
            SimVector3 targetCenterPosition,
            float targetFootY,
            float minFacingDot,
            out float surfaceFlatDistance,
            float closeRangeMeters = DefaultMeleeCloseRangeMeters,
            float maxVerticalDeltaMeters = DefaultMeleeMaxVerticalDeltaMeters)
        {
            surfaceFlatDistance = SimVector3.DistanceXZ(attackerFootPosition, targetClosestPoint);
            if (!SimMath.IsFinite(rangeMeters) || rangeMeters <= 0f || !SimMath.IsFinite(surfaceFlatDistance))
            {
                return false;
            }

            if (Math.Abs(targetFootY - attackerFootPosition.Y) > Math.Max(0.25f, maxVerticalDeltaMeters))
            {
                return false;
            }

            if (surfaceFlatDistance > rangeMeters)
            {
                return false;
            }

            float centerFlatDistance = SimVector3.DistanceXZ(attackerFootPosition, targetCenterPosition);
            if (centerFlatDistance < Math.Max(0.1f, closeRangeMeters) || centerFlatDistance <= 1e-4f)
            {
                return true;
            }

            double fx = attackerForwardXZ.X;
            double fz = attackerForwardXZ.Z;
            double fl = Math.Sqrt((fx * fx) + (fz * fz));
            if (fl < 1e-6)
            {
                return false;
            }

            float effectiveMinDot = SimMath.ClampFinite(minFacingDot, -0.2f, 0.95f, 0.25f);
            double tx = (targetCenterPosition.X - attackerFootPosition.X) / centerFlatDistance;
            double tz = (targetCenterPosition.Z - attackerFootPosition.Z) / centerFlatDistance;
            return ((fx / fl) * tx) + ((fz / fl) * tz) >= effectiveMinDot;
        }

        private static CombatWeaponFeelProfile CreateMeleeProfile(
            string weaponId,
            MeleeWeaponCategory category,
            float knockbackImpulseMeters,
            float kickPitchDegrees,
            float kickYawDegrees,
            float kickRollDegrees,
            float hitStopSeconds,
            float bloodScale)
        {
            return new CombatWeaponFeelProfile(
                weaponId: weaponId,
                meleeCategory: category,
                muzzleFlashScale: 0f,
                muzzleLightIntensity: 0f,
                muzzleLightRange: 0f,
                muzzleLightDurationSeconds: 0f,
                heatPerShot: 0f,
                knockbackImpulseMeters: knockbackImpulseMeters,
                cameraKickPitchDegrees: kickPitchDegrees,
                cameraKickYawDegrees: kickYawDegrees,
                cameraKickRollDegrees: kickRollDegrees,
                meleeHitStopSeconds: hitStopSeconds,
                tracerSpeedMps: 0f,
                tracerLengthMeters: 0f,
                tracerWidthMeters: 0f,
                bloodScale: bloodScale,
                hasMuzzleBrakeJets: false,
                isSuppressed: false);
        }

        private static CombatWeaponFeelProfile CreateFirearmProfile(
            string weaponId,
            WeaponAttachmentFlags attachments,
            float flashScale,
            float lightIntensity,
            float lightRange,
            float lightDurationSeconds,
            float heatPerShot,
            float knockbackImpulseMeters,
            float kickPitchDegrees,
            float kickYawDegrees,
            float kickRollDegrees,
            float tracerSpeedMps,
            float tracerLengthMeters,
            float tracerWidthMeters,
            float bloodScale)
        {
            bool isSuppressed = (attachments & WeaponAttachmentFlags.Suppressor) != 0;
            bool hasMuzzleBrake = !isSuppressed && (attachments & WeaponAttachmentFlags.MuzzleBrake) != 0;

            if (isSuppressed)
            {
                flashScale *= 0.25f;
                lightIntensity = 0f;
                lightRange = 0f;
                lightDurationSeconds = 0f;
                tracerLengthMeters *= 0.45f;
                tracerWidthMeters *= 0.55f;
                kickPitchDegrees *= 0.85f;
                kickYawDegrees *= 0.85f;
                kickRollDegrees *= 0.82f;
            }
            else if (hasMuzzleBrake)
            {
                flashScale *= 1.20f;
                lightIntensity *= 1.15f;
                lightRange *= 1.10f;
                kickPitchDegrees *= 0.72f;
                kickYawDegrees *= 0.85f;
                kickRollDegrees *= 0.85f;
            }

            return new CombatWeaponFeelProfile(
                weaponId: weaponId,
                meleeCategory: MeleeWeaponCategory.Blunt,
                muzzleFlashScale: flashScale,
                muzzleLightIntensity: lightIntensity,
                muzzleLightRange: lightRange,
                muzzleLightDurationSeconds: lightDurationSeconds,
                heatPerShot: heatPerShot,
                knockbackImpulseMeters: knockbackImpulseMeters,
                cameraKickPitchDegrees: kickPitchDegrees,
                cameraKickYawDegrees: kickYawDegrees,
                cameraKickRollDegrees: kickRollDegrees,
                meleeHitStopSeconds: 0f,
                tracerSpeedMps: tracerSpeedMps,
                tracerLengthMeters: tracerLengthMeters,
                tracerWidthMeters: tracerWidthMeters,
                bloodScale: bloodScale,
                hasMuzzleBrakeJets: hasMuzzleBrake,
                isSuppressed: isSuppressed);
        }

        private static CombatSurfaceType TryClassifySingleName(string rawName)
        {
            if (string.IsNullOrWhiteSpace(rawName))
            {
                return CombatSurfaceType.None;
            }

            if (HasWoodOverride(rawName))
            {
                return CombatSurfaceType.Wood;
            }

            if (HasMetalOverride(rawName))
            {
                return CombatSurfaceType.Metal;
            }

            if (MatchesMetal(rawName))
            {
                return CombatSurfaceType.Metal;
            }

            if (MatchesWood(rawName))
            {
                return CombatSurfaceType.Wood;
            }

            if (MatchesDirtFoliage(rawName))
            {
                return CombatSurfaceType.DirtFoliage;
            }

            if (MatchesConcreteAsphalt(rawName))
            {
                return CombatSurfaceType.ConcreteAsphalt;
            }

            return CombatSurfaceType.None;
        }

        private static bool HasWoodOverride(string name)
        {
            if (ContainsRaw(name, "fence_wood") || ContainsRaw(name, "wood_fence") || ContainsRaw(name, "wooden_fence"))
            {
                return true;
            }

            bool hasWoodCue = HasToken(name, "wood") || HasToken(name, "wooden") || HasToken(name, "plank") || HasToken(name, "timber");
            if (!hasWoodCue)
            {
                return false;
            }

            return HasToken(name, "fence") || HasToken(name, "gate") || HasToken(name, "barrel") || HasToken(name, "sign");
        }

        private static bool HasMetalOverride(string name)
        {
            bool hasMetalCue = ContainsRaw(name, "metal") || ContainsRaw(name, "steel") || HasToken(name, "iron") ||
                               HasToken(name, "car") || ContainsRaw(name, "vehicle") || ContainsRaw(name, "aluminum");
            if (!hasMetalCue)
            {
                return false;
            }

            return HasToken(name, "door") || HasToken(name, "table") || HasToken(name, "shelf") ||
                   HasToken(name, "crate") || HasToken(name, "bench") || HasToken(name, "cabinet") ||
                   HasToken(name, "board");
        }

        private static bool MatchesMetal(string name)
        {
            return ContainsRaw(name, "metal") ||
                   ContainsRaw(name, "steel") ||
                   ContainsRaw(name, "gunmetal") ||
                   ContainsRaw(name, "aluminum") ||
                   ContainsRaw(name, "vehicle") ||
                   ContainsRaw(name, "container") ||
                   ContainsRaw(name, "locker") ||
                   ContainsRaw(name, "manhole") ||
                   ContainsRaw(name, "railing") ||
                   ContainsRaw(name, "barrel") ||
                   HasToken(name, "iron") ||
                   HasToken(name, "car") ||
                   HasToken(name, "fence") ||
                   HasToken(name, "gate") ||
                   HasToken(name, "pipe") ||
                   HasToken(name, "lamp") ||
                   HasToken(name, "tin") ||
                   HasToken(name, "sign");
        }

        private static bool MatchesWood(string name)
        {
            return ContainsRaw(name, "wood") ||
                   ContainsRaw(name, "plank") ||
                   ContainsRaw(name, "timber") ||
                   ContainsRaw(name, "crate") ||
                   ContainsRaw(name, "trunk") ||
                   ContainsRaw(name, "bench") ||
                   ContainsRaw(name, "table") ||
                   ContainsRaw(name, "shelf") ||
                   ContainsRaw(name, "cabinet") ||
                   HasToken(name, "door") ||
                   HasToken(name, "board") ||
                   HasToken(name, "tree") ||
                   HasToken(name, "bark");
        }

        private static bool MatchesDirtFoliage(string name)
        {
            return ContainsRaw(name, "dirt") ||
                   ContainsRaw(name, "earth") ||
                   ContainsRaw(name, "grass") ||
                   ContainsRaw(name, "ground") ||
                   ContainsRaw(name, "hedge") ||
                   ContainsRaw(name, "foliage") ||
                   ContainsRaw(name, "leaves") ||
                   ContainsRaw(name, "garden") ||
                   ContainsRaw(name, "terrain") ||
                   HasToken(name, "mud") ||
                   HasToken(name, "soil") ||
                   HasToken(name, "bush") ||
                   HasToken(name, "leaf") ||
                   HasToken(name, "moss") ||
                   HasToken(name, "lawn");
        }

        private static bool MatchesConcreteAsphalt(string name)
        {
            return ContainsRaw(name, "concrete") ||
                   ContainsRaw(name, "asphalt") ||
                   ContainsRaw(name, "plaster") ||
                   ContainsRaw(name, "brick") ||
                   ContainsRaw(name, "clinker") ||
                   ContainsRaw(name, "stone") ||
                   ContainsRaw(name, "sidewalk") ||
                   ContainsRaw(name, "jersey") ||
                   ContainsRaw(name, "sandbag") ||
                   ContainsRaw(name, "building") ||
                   ContainsRaw(name, "floor") ||
                   HasToken(name, "road") ||
                   HasToken(name, "wall") ||
                   HasToken(name, "roof") ||
                   HasToken(name, "tile") ||
                   HasToken(name, "curb");
        }

        private static bool ContainsRaw(string text, string token)
        {
            return text.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool HasToken(string text, string token)
        {
            int searchStart = 0;
            while (searchStart <= text.Length - token.Length)
            {
                int idx = text.IndexOf(token, searchStart, StringComparison.OrdinalIgnoreCase);
                if (idx < 0)
                {
                    return false;
                }

                bool startOk = IsWordStartBoundary(text, idx);
                bool endOk = IsWordEndBoundary(text, idx + token.Length);
                if (startOk && endOk)
                {
                    return true;
                }

                searchStart = idx + 1;
            }

            return false;
        }

        private static bool IsWordStartBoundary(string text, int index)
        {
            if (index <= 0)
            {
                return true;
            }

            char prev = text[index - 1];
            if (!char.IsLetter(prev))
            {
                return true;
            }

            return char.IsLower(prev) && char.IsUpper(text[index]);
        }

        private static bool IsWordEndBoundary(string text, int endExclusive)
        {
            if (endExclusive >= text.Length)
            {
                return true;
            }

            char last = text[endExclusive - 1];
            char next = text[endExclusive];
            if (!char.IsLetter(next))
            {
                return true;
            }

            return char.IsLower(last) && char.IsUpper(next);
        }
    }
}
