using System;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Sprint-4 Co-op participant life state (extends binary Alive/Dead to support Downed/Revive and Spectator transitions).
    /// </summary>
    public enum PlayerLifeState
    {
        Alive = 0,
        Downed = 1,
        Dead = 2,
        Extracted = 3
    }

    public static class PlayerLifeStateExtensions
    {
        public static bool CanMoveAndAct(this PlayerLifeState state) => state == PlayerLifeState.Alive;
        public static bool IsFinished(this PlayerLifeState state) => state == PlayerLifeState.Dead || state == PlayerLifeState.Extracted;
    }

    /// <summary>
    /// Weapon attachment bitmask covering all 12 modular attachments across 6 mutually exclusive slots (bits 0..11).
    /// </summary>
    [Flags]
    public enum WeaponAttachmentFlags
    {
        None = 0,
        Suppressor = 1 << 0,
        Optic = 1 << 1,
        TacticalLight = 1 << 2,
        ExtendedMagazine = 1 << 3,
        MuzzleBrake = 1 << 4,
        Scope3x = 1 << 5,
        Scope6x = 1 << 6,
        QuickMag = 1 << 7,
        LaserSight = 1 << 8,
        VerticalGrip = 1 << 9,
        Bipod = 1 << 10,
        TacticalStock = 1 << 11,

        MuzzleSlotMask = Suppressor | MuzzleBrake,
        OpticSlotMask = Optic | Scope3x | Scope6x,
        AnyOpticMask = Optic | Scope3x | Scope6x,
        MagazineSlotMask = ExtendedMagazine | QuickMag,
        RailSlotMask = TacticalLight | LaserSight,
        UnderbarrelSlotMask = VerticalGrip | Bipod,
        StockSlotMask = TacticalStock,
        AllAttachmentsMask = MuzzleSlotMask | OpticSlotMask | MagazineSlotMask | RailSlotMask | UnderbarrelSlotMask | StockSlotMask
    }

    /// <summary>
    /// Selective fire modes supported by firearms in Core.Simulation and Game.Runtime.
    /// </summary>
    public enum WeaponFireMode
    {
        Semi = 0,
        Burst = 1,
        FullAuto = 2
    }

    /// <summary>
    /// Bitmask of fire modes supported by a weapon definition or snapshot.
    /// </summary>
    [Flags]
    public enum WeaponFireModeFlags
    {
        None = 0,
        Semi = 1 << 0,
        Burst = 1 << 1,
        FullAuto = 1 << 2
    }

    /// <summary>
    /// Immutable effective weapon statistics snapshot computed from base config + attachments + progression modifiers.
    /// Pure C#, zero engine references — used by Core.Simulation combat, Hub modding UI, and Game.Runtime.
    /// </summary>
    public readonly struct WeaponStatsSnapshot
    {
        private const WeaponFireModeFlags AllFireModeFlags =
            WeaponFireModeFlags.Semi | WeaponFireModeFlags.Burst | WeaponFireModeFlags.FullAuto;

        public string WeaponId { get; }
        public ActiveWeaponSlot Slot { get; }
        public string AmmoItemId { get; }
        public int Damage { get; }
        public int PelletCount { get; }
        public float RangeMeters { get; }
        public float CooldownSeconds { get; }
        public int MagazineCapacity { get; }
        public float ReloadSeconds { get; }
        public float ArmStaminaCost { get; }
        public float SpreadHipDegrees { get; }
        public float SpreadAdsDegrees { get; }
        public float RecoilScale { get; }
        public float WeightKg { get; }
        public float NoiseRadiusMeters { get; }
        public float NoiseIntensity { get; }
        public float EffectiveNoiseRadius => NoiseRadiusMeters;
        public float EffectiveNoiseIntensity => NoiseIntensity;
        public float TacticalLightRangeMultiplier { get; }
        public float TacticalLightDrainMultiplier { get; }
        public WeaponAttachmentFlags Attachments { get; }

        public float MeleeArcMinDot { get; }
        public int MeleeMaxTargets { get; }
        public WeaponFireModeFlags SupportedFireModes { get; }
        public WeaponFireMode DefaultFireMode { get; }
        public float FullAutoCooldownSeconds { get; }
        public int BurstCount { get; }
        public float BurstShotIntervalSeconds { get; }
        public float BurstCooldownSeconds { get; }
        public float FullAutoSpreadMultiplier { get; }
        public float FullAutoRecoilMultiplier { get; }
        public float SustainedBloomPerShotDegrees { get; }
        public float MaxSustainedBloomDegrees { get; }
        public float BloomDecayPerSecondDegrees { get; }

        public float EffectiveRangeMeters => RangeMeters;
        public float MaxBallisticRangeMeters { get; }
        public float MuzzleVelocityMps { get; }
        public float BulletDropGravityScale { get; }
        public float ZeroingRangeMeters { get; }
        public float MinDamageFalloffMultiplier { get; }
        public float AdsZoomFovDropDegrees { get; }
        public float AdsSpeedMultiplier { get; }
        public float BloomMultiplier { get; }
        public float CrouchRecoilMultiplier { get; }
        public float CrouchSpreadMultiplier { get; }
        public float CrouchBloomMultiplier { get; }
        public WeaponClass WeaponClass { get; }
        public float HeadshotBonusMultiplier { get; }
        public float ArmorPenetrationBonus { get; }

        public bool IsSuppressed => (Attachments & WeaponAttachmentFlags.Suppressor) != 0;
        public bool HasOptic => (Attachments & WeaponAttachmentFlags.AnyOpticMask) != 0;
        public bool HasAnyOptic => HasOptic;
        public bool HasRedDot => (Attachments & WeaponAttachmentFlags.Optic) != 0;
        public bool HasScope3x => (Attachments & WeaponAttachmentFlags.Scope3x) != 0;
        public bool HasScope6x => (Attachments & WeaponAttachmentFlags.Scope6x) != 0;
        public WeaponAttachmentFlags ActiveOpticFlag =>
            HasScope6x ? WeaponAttachmentFlags.Scope6x :
            (HasScope3x ? WeaponAttachmentFlags.Scope3x :
            (HasRedDot ? WeaponAttachmentFlags.Optic : WeaponAttachmentFlags.None));
        public bool HasExtendedMagazine => (Attachments & WeaponAttachmentFlags.ExtendedMagazine) != 0;
        public bool HasTacticalLight => (Attachments & WeaponAttachmentFlags.TacticalLight) != 0;
        public bool HasMuzzleBrake => (Attachments & WeaponAttachmentFlags.MuzzleBrake) != 0;
        public bool HasQuickMag => (Attachments & WeaponAttachmentFlags.QuickMag) != 0;
        public bool HasLaserSight => (Attachments & WeaponAttachmentFlags.LaserSight) != 0;
        public bool HasVerticalGrip => (Attachments & WeaponAttachmentFlags.VerticalGrip) != 0;
        public bool HasBipod => (Attachments & WeaponAttachmentFlags.Bipod) != 0;
        public bool HasTacticalStock => (Attachments & WeaponAttachmentFlags.TacticalStock) != 0;
        public bool CanToggleFireMode => Slot == ActiveWeaponSlot.Firearm && CountSetFireModes(SupportedFireModes) >= 2;

        public WeaponStatsSnapshot(
            string weaponId,
            ActiveWeaponSlot slot,
            int damage,
            float rangeMeters,
            float cooldownSeconds,
            int magazineCapacity,
            float reloadSeconds,
            float noiseRadiusMeters,
            float noiseIntensity,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None,
            string ammoItemId = "",
            int pelletCount = 1,
            float armStaminaCost = 0f,
            float spreadHipDegrees = 0f,
            float spreadAdsDegrees = 0f,
            float recoilScale = 1.0f,
            float weightKg = 1.0f,
            float tacticalLightRangeMultiplier = 1.0f,
            float tacticalLightDrainMultiplier = 1.0f,
            float meleeArcMinDot = 0.25f,
            int meleeMaxTargets = 1,
            WeaponFireModeFlags supportedFireModes = WeaponFireModeFlags.None,
            WeaponFireMode defaultFireMode = WeaponFireMode.Semi,
            float fullAutoCooldownSeconds = 0f,
            int burstCount = 3,
            float burstShotIntervalSeconds = 0f,
            float burstCooldownSeconds = 0f,
            float fullAutoSpreadMultiplier = 1.0f,
            float fullAutoRecoilMultiplier = 1.0f,
            float sustainedBloomPerShotDegrees = -1f,
            float maxSustainedBloomDegrees = -1f,
            float bloomDecayPerSecondDegrees = -1f,
            float maxBallisticRangeMeters = -1f,
            float muzzleVelocityMps = -1f,
            float bulletDropGravityScale = 1.0f,
            float zeroingRangeMeters = -1f,
            float minDamageFalloffMultiplier = 0.5f,
            float adsZoomFovDropDegrees = 0f,
            float adsSpeedMultiplier = 1.0f,
            float bloomMultiplier = 1.0f,
            float crouchRecoilMultiplier = 1.0f,
            float crouchSpreadMultiplier = 1.0f,
            float crouchBloomMultiplier = 1.0f,
            WeaponClass weaponClass = WeaponClass.None,
            float headshotBonusMultiplier = 1.0f,
            float armorPenetrationBonus = 0.0f)
        {
            WeaponId = weaponId ?? string.Empty;
            Slot = slot;
            AmmoItemId = ammoItemId != null ? ammoItemId.Trim() : string.Empty;
            Damage = Math.Max(1, damage);
            PelletCount = Math.Max(1, pelletCount);
            RangeMeters = Math.Max(0.5f, SimMath.SanitizeFinite(rangeMeters, 2.0f));
            CooldownSeconds = Math.Max(0.05f, SimMath.SanitizeFinite(cooldownSeconds, 0.5f));
            MagazineCapacity = Math.Max(0, magazineCapacity);
            ReloadSeconds = Math.Max(0f, SimMath.SanitizeFinite(reloadSeconds, 1.5f));
            ArmStaminaCost = Math.Max(0f, SimMath.SanitizeFinite(armStaminaCost, 0f));
            SpreadHipDegrees = Math.Max(0f, SimMath.SanitizeFinite(spreadHipDegrees, 0f));
            SpreadAdsDegrees = Math.Max(0f, SimMath.SanitizeFinite(spreadAdsDegrees, 0f));
            RecoilScale = Math.Max(0.1f, SimMath.SanitizeFinite(recoilScale, 1.0f));
            WeightKg = Math.Max(0f, SimMath.SanitizeFinite(weightKg, 1.0f));
            NoiseRadiusMeters = Math.Max(0f, SimMath.SanitizeFinite(noiseRadiusMeters, 0f));
            NoiseIntensity = SimMath.ClampFinite(noiseIntensity, 0f, 1f, 0f);
            TacticalLightRangeMultiplier = Math.Max(1.0f, SimMath.SanitizeFinite(tacticalLightRangeMultiplier, 1.0f));
            TacticalLightDrainMultiplier = SimMath.ClampFinite(tacticalLightDrainMultiplier, 0.25f, 1.0f, 1.0f);
            Attachments = attachments;
            WeaponClass = weaponClass;
            HeadshotBonusMultiplier = SimMath.ClampFinite(headshotBonusMultiplier, 1.0f, 2.5f, 1.0f);
            ArmorPenetrationBonus = SimMath.ClampFinite(armorPenetrationBonus, 0.0f, 0.90f, 0.0f);

            MeleeArcMinDot = SimMath.ClampFinite(meleeArcMinDot, -0.2f, 0.95f, 0.25f);
            MeleeMaxTargets = Math.Clamp(meleeMaxTargets, 1, 4);

            if (slot == ActiveWeaponSlot.Firearm)
            {
                WeaponFireModeFlags masked = supportedFireModes & AllFireModeFlags;
                SupportedFireModes = masked != WeaponFireModeFlags.None ? masked : WeaponFireModeFlags.Semi;
                DefaultFireMode = NormalizeModeAgainstFlags(defaultFireMode, SupportedFireModes, WeaponFireMode.Semi);
                float faRaw = SimMath.SanitizeFinite(fullAutoCooldownSeconds, 0f);
                FullAutoCooldownSeconds = faRaw > 0f ? Math.Max(0.05f, faRaw) : CooldownSeconds;
                BurstCount = Math.Clamp(burstCount, 2, 5);
                float burstIntervalDefault = Math.Max(0.05f, CooldownSeconds * 0.65f);
                float biRaw = SimMath.SanitizeFinite(burstShotIntervalSeconds, 0f);
                BurstShotIntervalSeconds = biRaw > 0f ? Math.Max(0.05f, biRaw) : burstIntervalDefault;
                float burstCdDefault = Math.Max(CooldownSeconds * 1.5f, 0.24f);
                float bcRaw = SimMath.SanitizeFinite(burstCooldownSeconds, 0f);
                BurstCooldownSeconds = bcRaw > 0f ? Math.Max(0.05f, bcRaw) : burstCdDefault;
                FullAutoSpreadMultiplier = SimMath.ClampFinite(fullAutoSpreadMultiplier, 0.5f, 3.0f, 1.0f);
                FullAutoRecoilMultiplier = SimMath.ClampFinite(fullAutoRecoilMultiplier, 1.0f, 3.0f, 1.0f);
                SustainedBloomPerShotDegrees = float.IsNaN(sustainedBloomPerShotDegrees) || float.IsInfinity(sustainedBloomPerShotDegrees) || sustainedBloomPerShotDegrees < 0f
                    ? 0.35f
                    : sustainedBloomPerShotDegrees;
                MaxSustainedBloomDegrees = float.IsNaN(maxSustainedBloomDegrees) || float.IsInfinity(maxSustainedBloomDegrees) || maxSustainedBloomDegrees < 0f
                    ? 2.0f
                    : maxSustainedBloomDegrees;
                BloomDecayPerSecondDegrees = float.IsNaN(bloomDecayPerSecondDegrees) || float.IsInfinity(bloomDecayPerSecondDegrees) || bloomDecayPerSecondDegrees < 0f
                    ? 4.5f
                    : bloomDecayPerSecondDegrees;

                MaxBallisticRangeMeters = SimMath.IsFinite(maxBallisticRangeMeters) && maxBallisticRangeMeters > 0f
                    ? Math.Max(RangeMeters, maxBallisticRangeMeters)
                    : Math.Max(RangeMeters * 2.5f, RangeMeters + 20f);
                MuzzleVelocityMps = SimMath.IsFinite(muzzleVelocityMps) && muzzleVelocityMps > 0f
                    ? Math.Max(10f, muzzleVelocityMps)
                    : 400f;
                BulletDropGravityScale = SimMath.ClampFinite(bulletDropGravityScale, 0f, 5.0f, 1.0f);
                ZeroingRangeMeters = SimMath.IsFinite(zeroingRangeMeters) && zeroingRangeMeters >= 0f
                    ? zeroingRangeMeters
                    : 25f;
                MinDamageFalloffMultiplier = SimMath.ClampFinite(minDamageFalloffMultiplier, 0.05f, 1.0f, 0.5f);
                AdsZoomFovDropDegrees = Math.Max(0f, SimMath.SanitizeFinite(adsZoomFovDropDegrees, 0f));
                AdsSpeedMultiplier = SimMath.ClampFinite(adsSpeedMultiplier, 0.3f, 2.5f, 1.0f);
                BloomMultiplier = SimMath.ClampFinite(bloomMultiplier, 0.1f, 2.5f, 1.0f);
                CrouchRecoilMultiplier = SimMath.ClampFinite(crouchRecoilMultiplier, 0.2f, 1.5f, 1.0f);
                CrouchSpreadMultiplier = SimMath.ClampFinite(crouchSpreadMultiplier, 0.2f, 1.5f, 1.0f);
                CrouchBloomMultiplier = SimMath.ClampFinite(crouchBloomMultiplier, 0.2f, 1.5f, 1.0f);
            }
            else
            {
                SupportedFireModes = WeaponFireModeFlags.None;
                DefaultFireMode = WeaponFireMode.Semi;
                FullAutoCooldownSeconds = CooldownSeconds;
                BurstCount = Math.Clamp(burstCount, 2, 5);
                BurstShotIntervalSeconds = Math.Max(0.05f, CooldownSeconds * 0.65f);
                BurstCooldownSeconds = Math.Max(CooldownSeconds * 1.5f, 0.24f);
                FullAutoSpreadMultiplier = 1.0f;
                FullAutoRecoilMultiplier = 1.0f;
                SustainedBloomPerShotDegrees = 0f;
                MaxSustainedBloomDegrees = 0f;
                BloomDecayPerSecondDegrees = 0f;

                MaxBallisticRangeMeters = RangeMeters;
                MuzzleVelocityMps = 0f;
                BulletDropGravityScale = 0f;
                ZeroingRangeMeters = 0f;
                MinDamageFalloffMultiplier = 1.0f;
                AdsZoomFovDropDegrees = 0f;
                AdsSpeedMultiplier = 1.0f;
                BloomMultiplier = 1.0f;
                CrouchRecoilMultiplier = 1.0f;
                CrouchSpreadMultiplier = 1.0f;
                CrouchBloomMultiplier = 1.0f;
            }
        }

        public static WeaponFireModeFlags ToFireModeFlag(WeaponFireMode mode)
        {
            return mode switch
            {
                WeaponFireMode.Semi => WeaponFireModeFlags.Semi,
                WeaponFireMode.Burst => WeaponFireModeFlags.Burst,
                WeaponFireMode.FullAuto => WeaponFireModeFlags.FullAuto,
                _ => WeaponFireModeFlags.None
            };
        }

        public bool SupportsFireMode(WeaponFireMode mode)
        {
            WeaponFireModeFlags flag = ToFireModeFlag(mode);
            return flag != WeaponFireModeFlags.None && (SupportedFireModes & flag) == flag;
        }

        public WeaponFireMode NormalizeFireMode(WeaponFireMode requested)
        {
            return NormalizeModeAgainstFlags(requested, SupportedFireModes, DefaultFireMode);
        }

        public WeaponFireMode GetNextFireMode(WeaponFireMode current)
        {
            if (SupportedFireModes == WeaponFireModeFlags.None)
            {
                return WeaponFireMode.Semi;
            }

            WeaponFireMode normalized = NormalizeFireMode(current);
            int startIndex = normalized switch
            {
                WeaponFireMode.Semi => 0,
                WeaponFireMode.Burst => 1,
                WeaponFireMode.FullAuto => 2,
                _ => 0
            };

            for (int step = 1; step <= 3; step++)
            {
                WeaponFireMode candidate = ((startIndex + step) % 3) switch
                {
                    0 => WeaponFireMode.Semi,
                    1 => WeaponFireMode.Burst,
                    _ => WeaponFireMode.FullAuto
                };

                if (SupportsFireMode(candidate))
                {
                    return candidate;
                }
            }

            return normalized;
        }

        public float GetEffectiveCooldownSeconds(WeaponFireMode mode)
        {
            return mode == WeaponFireMode.FullAuto ? FullAutoCooldownSeconds : CooldownSeconds;
        }

        public float GetEffectiveSpreadMultiplier(WeaponFireMode mode)
        {
            return mode switch
            {
                WeaponFireMode.Burst => 1.0f + ((FullAutoSpreadMultiplier - 1.0f) * 0.45f),
                WeaponFireMode.FullAuto => FullAutoSpreadMultiplier,
                _ => 1.0f
            };
        }

        public float GetEffectiveRecoilMultiplier(WeaponFireMode mode)
        {
            return mode switch
            {
                WeaponFireMode.Burst => 1.0f + ((FullAutoRecoilMultiplier - 1.0f) * 0.45f),
                WeaponFireMode.FullAuto => FullAutoRecoilMultiplier,
                _ => 1.0f
            };
        }

        private static int CountSetFireModes(WeaponFireModeFlags flags)
        {
            int count = 0;
            if ((flags & WeaponFireModeFlags.Semi) != 0) count++;
            if ((flags & WeaponFireModeFlags.Burst) != 0) count++;
            if ((flags & WeaponFireModeFlags.FullAuto) != 0) count++;
            return count;
        }

        private static WeaponFireMode NormalizeModeAgainstFlags(
            WeaponFireMode requested,
            WeaponFireModeFlags supportedFlags,
            WeaponFireMode fallbackDefault)
        {
            WeaponFireModeFlags reqFlag = ToFireModeFlag(requested);
            if (reqFlag != WeaponFireModeFlags.None && (supportedFlags & reqFlag) != 0)
            {
                return requested;
            }

            WeaponFireModeFlags defFlag = ToFireModeFlag(fallbackDefault);
            if (defFlag != WeaponFireModeFlags.None && (supportedFlags & defFlag) != 0)
            {
                return fallbackDefault;
            }

            if ((supportedFlags & WeaponFireModeFlags.Semi) != 0) return WeaponFireMode.Semi;
            if ((supportedFlags & WeaponFireModeFlags.Burst) != 0) return WeaponFireMode.Burst;
            if ((supportedFlags & WeaponFireModeFlags.FullAuto) != 0) return WeaponFireMode.FullAuto;
            return WeaponFireMode.Semi;
        }

        public static WeaponStatsSnapshot FromCombatConfig(
            CombatAndNoiseConfig config,
            ActiveWeaponSlot slot,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None,
            float suppressorNoiseMultiplier = 0.35f,
            PlayerProgressionModifiers progressionModifiers = null)
        {
            CombatAndNoiseConfig cfg = config ?? CombatAndNoiseConfig.Default();
            PlayerProgressionModifiers mods = progressionModifiers ?? PlayerProgressionModifiers.Identity;

            if (slot == ActiveWeaponSlot.Firearm)
            {
                WeaponClass weaponClass = WeaponClass.Pistol;
                WeaponClassModifiers wm = mods.GetWeaponModifiers(weaponClass);

                bool hasSuppressor = (attachments & WeaponAttachmentFlags.Suppressor) != 0;
                bool hasMuzzleBrake = (attachments & WeaponAttachmentFlags.MuzzleBrake) != 0;
                bool hasRedDot = (attachments & WeaponAttachmentFlags.Optic) != 0;
                bool hasScope3x = (attachments & WeaponAttachmentFlags.Scope3x) != 0;
                bool hasScope6x = (attachments & WeaponAttachmentFlags.Scope6x) != 0;
                bool hasExtMag = (attachments & WeaponAttachmentFlags.ExtendedMagazine) != 0;
                bool hasQuickMag = (attachments & WeaponAttachmentFlags.QuickMag) != 0;
                bool hasTacLight = (attachments & WeaponAttachmentFlags.TacticalLight) != 0;
                bool hasLaser = (attachments & WeaponAttachmentFlags.LaserSight) != 0;
                bool hasVertGrip = (attachments & WeaponAttachmentFlags.VerticalGrip) != 0;
                bool hasBipod = (attachments & WeaponAttachmentFlags.Bipod) != 0;
                bool hasStock = (attachments & WeaponAttachmentFlags.TacticalStock) != 0;

                float noiseMul = hasSuppressor
                    ? SimMath.ClampFinite(suppressorNoiseMultiplier, 0.1f, 1.0f, 0.35f) * mods.SuppressorNoiseRadiusMultiplier
                    : 1.0f;
                float noiseIntMul = hasSuppressor ? Math.Max(0.4f, SimMath.ClampFinite(suppressorNoiseMultiplier, 0.1f, 1.0f, 0.35f)) : 1.0f;
                if (hasMuzzleBrake)
                {
                    noiseMul *= 1.18f;
                    noiseIntMul *= 1.08f;
                }

                int skillMagBonus = wm.MagazineCapacityBonusRatio > 0f || wm.MagazineMinFlatBonus > 0
                    ? Math.Max(wm.MagazineMinFlatBonus, (int)Math.Round(cfg.FirearmMagazineCapacity * wm.MagazineCapacityBonusRatio, MidpointRounding.AwayFromZero))
                    : 0;
                int mag = (hasExtMag
                    ? cfg.FirearmMagazineCapacity + Math.Max(3, cfg.FirearmMagazineCapacity / 3)
                    : cfg.FirearmMagazineCapacity) + skillMagBonus;
                float reloadMul = (hasExtMag ? 1.12f : 1.0f) * (hasQuickMag ? 0.75f : 1.0f);
                float reloadSec = Math.Max(0.25f, cfg.FirearmReloadSeconds * reloadMul * wm.ReloadDurationMul);
                int dmg = Math.Max(1, (int)Math.Round(cfg.FirearmDamage * wm.DamageMul, MidpointRounding.AwayFromZero));

                float spreadHip = 3.2f
                                  * (hasRedDot ? 0.90f : 1.0f)
                                  * (hasScope3x ? 1.02f : 1.0f)
                                  * (hasScope6x ? 1.06f : 1.0f)
                                  * (hasTacLight ? 0.96f : 1.0f)
                                  * (hasLaser ? 0.68f : 1.0f)
                                  * (hasVertGrip ? 0.85f : 1.0f)
                                  * wm.SpreadHipMul;
                float spreadAds = 0.9f
                                  * (hasRedDot ? 0.55f : 1.0f)
                                  * (hasScope3x ? 0.38f : 1.0f)
                                  * (hasScope6x ? 0.22f : 1.0f)
                                  * (hasSuppressor ? 0.95f : 1.0f)
                                  * (hasStock ? 0.88f : 1.0f)
                                  * wm.SpreadAdsMul;
                float recoil = 1.0f
                               * (hasSuppressor ? 0.90f : 1.0f)
                               * (hasMuzzleBrake ? 0.72f : 1.0f)
                               * (hasRedDot ? 0.92f : 1.0f)
                               * (hasScope3x ? 0.96f : 1.0f)
                               * (hasScope6x ? 0.98f : 1.0f)
                               * (hasExtMag ? 1.02f : 1.0f)
                               * (hasTacLight ? 0.95f : 1.0f)
                               * (hasLaser ? 0.96f : 1.0f)
                               * (hasVertGrip ? 0.82f : 1.0f)
                               * (hasStock ? 0.86f : 1.0f)
                               * wm.RecoilMul;
                float weight = 1.15f
                               + (hasSuppressor ? 0.32f : 0f)
                               + (hasMuzzleBrake ? 0.24f : 0f)
                               + (hasRedDot ? 0.22f : 0f)
                               + (hasScope3x ? 0.42f : 0f)
                               + (hasScope6x ? 0.62f : 0f)
                               + (hasExtMag ? 0.28f : 0f)
                               + (hasQuickMag ? 0.20f : 0f)
                               + (hasTacLight ? 0.18f : 0f)
                               + (hasLaser ? 0.16f : 0f)
                               + (hasVertGrip ? 0.24f : 0f)
                               + (hasBipod ? 0.55f : 0f)
                               + (hasStock ? 0.38f : 0f);
                float muzzleVelocityMul = (hasSuppressor ? 0.95f : 1.0f) * wm.MuzzleVelocityMul;
                float bloomMul = (hasMuzzleBrake ? 0.80f : 1.0f)
                                 * (hasLaser ? 0.88f : 1.0f)
                                 * (hasVertGrip ? 0.85f : 1.0f)
                                 * wm.SustainedBloomMul;
                float adsZoomDrop = 0f;
                if (hasRedDot) adsZoomDrop = Math.Max(adsZoomDrop, 18.0f);
                if (hasScope3x) adsZoomDrop = Math.Max(adsZoomDrop, 30.0f);
                if (hasScope6x) adsZoomDrop = Math.Max(adsZoomDrop, 44.0f);
                float adsSpeedMul = (hasRedDot ? 1.15f : 1.0f)
                                    * (hasScope3x ? 0.88f : 1.0f)
                                    * (hasScope6x ? 0.78f : 1.0f)
                                    * (hasBipod ? 0.94f : 1.0f)
                                    * (hasStock ? 1.12f : 1.0f)
                                    * wm.AdsSpeedMul;
                float crouchRecoilMul = (hasBipod ? 0.55f : 1.0f) * wm.CrouchSpreadRecoilBonusMul;
                float crouchSpreadMul = (hasBipod ? 0.50f : 1.0f) * wm.CrouchSpreadRecoilBonusMul;
                float crouchBloomMul = (hasBipod ? 0.50f : 1.0f) * wm.CrouchSpreadRecoilBonusMul;

                return new WeaponStatsSnapshot(
                    cfg.FirearmWeaponId,
                    ActiveWeaponSlot.Firearm,
                    dmg,
                    cfg.FirearmRangeMeters * wm.RangeMul,
                    Math.Max(0.05f, cfg.FirearmCooldownSeconds * wm.CooldownMul),
                    mag,
                    reloadSec,
                    cfg.FirearmNoiseRadiusMeters * noiseMul * wm.NoiseRadiusMul,
                    cfg.FirearmNoiseIntensity * noiseIntMul,
                    attachments,
                    ammoItemId: "ammo_9mm",
                    pelletCount: 1 + wm.ExtraPelletCount,
                    armStaminaCost: 0f,
                    spreadHipDegrees: spreadHip,
                    spreadAdsDegrees: spreadAds,
                    recoilScale: recoil,
                    weightKg: weight,
                    tacticalLightRangeMultiplier: hasTacLight ? 1.35f : 1.0f,
                    tacticalLightDrainMultiplier: hasTacLight ? 0.75f : 1.0f,
                    fullAutoCooldownSeconds: Math.Max(0.05f, cfg.FirearmCooldownSeconds * wm.CooldownMul),
                    fullAutoSpreadMultiplier: Math.Max(0.5f, 1.0f * wm.FullAutoSpreadMul),
                    maxBallisticRangeMeters: 120.0f * wm.RangeMul,
                    muzzleVelocityMps: 360.0f * muzzleVelocityMul,
                    bulletDropGravityScale: 1.0f,
                    zeroingRangeMeters: 25.0f,
                    minDamageFalloffMultiplier: 0.45f,
                    adsZoomFovDropDegrees: adsZoomDrop,
                    adsSpeedMultiplier: adsSpeedMul,
                    bloomMultiplier: bloomMul,
                    crouchRecoilMultiplier: crouchRecoilMul,
                    crouchSpreadMultiplier: crouchSpreadMul,
                    crouchBloomMultiplier: crouchBloomMul,
                    weaponClass: weaponClass,
                    headshotBonusMultiplier: wm.HeadshotBonusMul,
                    armorPenetrationBonus: wm.ArmorPenetrationBonus);
            }

            WeaponClass meleeClass = WeaponClass.MeleeHeavy;
            WeaponClassModifiers meleeWm = mods.GetWeaponModifiers(meleeClass);
            int meleeDmg = Math.Max(1, (int)Math.Round(cfg.MeleeDamage * meleeWm.DamageMul, MidpointRounding.AwayFromZero));
            float meleeStamina = cfg.MeleeStaminaCost * meleeWm.ArmStaminaCostMul;

            return new WeaponStatsSnapshot(
                cfg.MeleeWeaponId,
                ActiveWeaponSlot.Melee,
                meleeDmg,
                cfg.MeleeRangeMeters * meleeWm.RangeMul,
                Math.Max(0.08f, cfg.MeleeCooldownSeconds * meleeWm.CooldownMul),
                magazineCapacity: 0,
                reloadSeconds: 0f,
                cfg.MeleeNoiseRadiusMeters * meleeWm.NoiseRadiusMul,
                cfg.MeleeNoiseIntensity,
                WeaponAttachmentFlags.None,
                ammoItemId: string.Empty,
                pelletCount: 1,
                armStaminaCost: meleeStamina,
                spreadHipDegrees: 0f,
                spreadAdsDegrees: 0f,
                recoilScale: 1.0f,
                weightKg: 1.80f,
                tacticalLightRangeMultiplier: 1.0f,
                tacticalLightDrainMultiplier: 1.0f,
                weaponClass: meleeClass,
                headshotBonusMultiplier: meleeWm.HeadshotBonusMul,
                armorPenetrationBonus: meleeWm.ArmorPenetrationBonus);
        }

        public static WeaponStatsSnapshot FromWeaponCatalog(
            WeaponCatalogConfig catalog,
            string weaponId,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None,
            PlayerProgressionModifiers progressionModifiers = null)
        {
            WeaponCatalogConfig effectiveCatalog = catalog ?? WeaponCatalogConfig.Default();
            return effectiveCatalog.BuildWeaponStatsSnapshot(weaponId, attachments, progressionModifiers);
        }
    }
}
