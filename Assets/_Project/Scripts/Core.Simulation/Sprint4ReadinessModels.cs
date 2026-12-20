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
    /// Sprint-4 weapon attachment bitmask (silencers, optics, tactical lights, extended magazines).
    /// </summary>
    [Flags]
    public enum WeaponAttachmentFlags
    {
        None = 0,
        Suppressor = 1 << 0,
        Optic = 1 << 1,
        TacticalLight = 1 << 2,
        ExtendedMagazine = 1 << 3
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

        public bool IsSuppressed => (Attachments & WeaponAttachmentFlags.Suppressor) != 0;
        public bool HasOptic => (Attachments & WeaponAttachmentFlags.Optic) != 0;
        public bool HasExtendedMagazine => (Attachments & WeaponAttachmentFlags.ExtendedMagazine) != 0;
        public bool HasTacticalLight => (Attachments & WeaponAttachmentFlags.TacticalLight) != 0;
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
            float bloomDecayPerSecondDegrees = -1f)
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
                FullAutoSpreadMultiplier = SimMath.ClampFinite(fullAutoSpreadMultiplier, 1.0f, 3.0f, 1.0f);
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
                bool hasSuppressor = (attachments & WeaponAttachmentFlags.Suppressor) != 0;
                bool hasOptic = (attachments & WeaponAttachmentFlags.Optic) != 0;
                bool hasExtMag = (attachments & WeaponAttachmentFlags.ExtendedMagazine) != 0;
                bool hasTacLight = (attachments & WeaponAttachmentFlags.TacticalLight) != 0;

                float noiseMul = hasSuppressor
                    ? SimMath.ClampFinite(suppressorNoiseMultiplier, 0.1f, 1.0f, 0.35f)
                    : 1.0f;
                int mag = hasExtMag
                    ? cfg.FirearmMagazineCapacity + Math.Max(3, cfg.FirearmMagazineCapacity / 3)
                    : cfg.FirearmMagazineCapacity;
                float reloadSec = Math.Max(0.25f, cfg.FirearmReloadSeconds * (hasExtMag ? 1.12f : 1.0f) * mods.ReloadDurationMultiplier);
                int dmg = mods.FirearmDamageMultiplier > 1.001f
                    ? Math.Max(1, (int)Math.Round(cfg.FirearmDamage * mods.FirearmDamageMultiplier, MidpointRounding.AwayFromZero))
                    : cfg.FirearmDamage;

                float spreadHip = 3.2f * (hasOptic ? 0.90f : 1.0f) * (hasTacLight ? 0.96f : 1.0f);
                float spreadAds = 0.9f * (hasOptic ? 0.55f : 1.0f) * (hasSuppressor ? 0.95f : 1.0f);
                float recoil = 1.0f * (hasSuppressor ? 0.90f : 1.0f) * (hasOptic ? 0.92f : 1.0f) * (hasExtMag ? 1.02f : 1.0f) * (hasTacLight ? 0.95f : 1.0f);
                float weight = 1.15f + (hasSuppressor ? 0.32f : 0f) + (hasOptic ? 0.22f : 0f) + (hasExtMag ? 0.28f : 0f) + (hasTacLight ? 0.18f : 0f);

                return new WeaponStatsSnapshot(
                    cfg.FirearmWeaponId,
                    ActiveWeaponSlot.Firearm,
                    dmg,
                    cfg.FirearmRangeMeters,
                    cfg.FirearmCooldownSeconds,
                    mag,
                    reloadSec,
                    cfg.FirearmNoiseRadiusMeters * noiseMul,
                    cfg.FirearmNoiseIntensity * Math.Max(0.4f, noiseMul),
                    attachments,
                    ammoItemId: "ammo_9mm",
                    pelletCount: 1,
                    armStaminaCost: 0f,
                    spreadHipDegrees: spreadHip,
                    spreadAdsDegrees: spreadAds,
                    recoilScale: recoil,
                    weightKg: weight,
                    tacticalLightRangeMultiplier: hasTacLight ? 1.35f : 1.0f,
                    tacticalLightDrainMultiplier: hasTacLight ? 0.75f : 1.0f);
            }

            int meleeDmg = mods.MeleeDamageMultiplier > 1.001f
                ? Math.Max(1, (int)Math.Round(cfg.MeleeDamage * mods.MeleeDamageMultiplier, MidpointRounding.AwayFromZero))
                : cfg.MeleeDamage;
            float meleeStamina = cfg.MeleeStaminaCost * mods.CombatArmStaminaCostMultiplier;

            return new WeaponStatsSnapshot(
                cfg.MeleeWeaponId,
                ActiveWeaponSlot.Melee,
                meleeDmg,
                cfg.MeleeRangeMeters,
                cfg.MeleeCooldownSeconds,
                magazineCapacity: 0,
                reloadSeconds: 0f,
                cfg.MeleeNoiseRadiusMeters,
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
                tacticalLightDrainMultiplier: 1.0f);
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
