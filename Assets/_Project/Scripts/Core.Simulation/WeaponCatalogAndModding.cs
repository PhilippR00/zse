using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSE.Core.Simulation
{
    public enum WeaponClass
    {
        None = 0,
        MeleeLight = 1,
        MeleeHeavy = 2,
        Pistol = 3,
        Smg = 4,
        Shotgun = 5,
        Carbine = 6,
        Dmr = 7,
        Sniper = 8
    }

    public enum WeaponModSlot
    {
        None = 0,
        Muzzle = 1,
        Optic = 2,
        Magazine = 3,
        Rail = 4,
        Underbarrel = 5,
        Stock = 6
    }

    public enum WeaponModFailureReason
    {
        None = 0,
        InvalidSessionOrPhase = 1,
        UnknownWeapon = 2,
        InvalidWeaponSlot = 3,
        WeaponNotOwnedInStash = 4,
        UnknownModItem = 5,
        ModNotOwnedInStash = 6,
        ModAlreadyAttached = 7,
        ModNotAttached = 8,
        ModIncompatibleWithWeapon = 9,
        NoFirearmSelected = 10,
        StashGridFull = 11,
        IncompatibleModsDoNotFitInStash = 12,
        BlockedWhileUsingItem = 13,
        BlockedWhileDeadOrDowned = 14,
        ModNotFoundInRaidInventory = 15,
        WeaponNotFoundInRaidInventory = 16
    }

    public enum RaidModWeaponTarget
    {
        EquippedFirearm = 0,
        BackpackItem = 1,
        SecureItem = 2,
        EquippedSlot1 = 3,
        EquippedSlot2 = 4
    }

    public enum HubWeaponTargetKind
    {
        Stash = 0,
        LoadoutBackpack = 1,
        LoadoutSecure = 2
    }

    public readonly struct HubWeaponTarget : IEquatable<HubWeaponTarget>
    {
        public HubWeaponTargetKind Kind { get; }
        public string InstanceId { get; }
        public bool IsValid =>
            !string.IsNullOrWhiteSpace(InstanceId) &&
            (Kind == HubWeaponTargetKind.Stash ||
             Kind == HubWeaponTargetKind.LoadoutBackpack ||
             Kind == HubWeaponTargetKind.LoadoutSecure);

        public HubWeaponTarget(HubWeaponTargetKind kind, string instanceId)
        {
            Kind = kind;
            InstanceId = string.IsNullOrWhiteSpace(instanceId) ? string.Empty : instanceId.Trim();
        }

        public static HubWeaponTarget ForStash(string instanceId) =>
            new HubWeaponTarget(HubWeaponTargetKind.Stash, instanceId);

        public static HubWeaponTarget ForBackpack(string instanceId) =>
            new HubWeaponTarget(HubWeaponTargetKind.LoadoutBackpack, instanceId);

        public static HubWeaponTarget ForSecure(string instanceId) =>
            new HubWeaponTarget(HubWeaponTargetKind.LoadoutSecure, instanceId);

        public bool Equals(HubWeaponTarget other) =>
            Kind == other.Kind && string.Equals(InstanceId, other.InstanceId, StringComparison.Ordinal);

        public override bool Equals(object obj) => obj is HubWeaponTarget other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Kind, InstanceId);

        public override string ToString() =>
            string.Format(CultureInfo.InvariantCulture, "{0}:{1}", Kind, InstanceId);
    }

    public readonly struct WeaponModdingPreviewResult
    {
        public WeaponStatsSnapshot CurrentStats { get; }
        public WeaponStatsSnapshot PreviewStats { get; }
        public WeaponAttachmentFlags CurrentAttachments { get; }
        public WeaponAttachmentFlags PreviewAttachments { get; }
        public WeaponAttachmentFlags ReplacedFlag { get; }
        public bool HasChanges { get; }

        public WeaponModdingPreviewResult(
            WeaponStatsSnapshot currentStats,
            WeaponStatsSnapshot previewStats,
            WeaponAttachmentFlags currentAttachments,
            WeaponAttachmentFlags previewAttachments,
            WeaponAttachmentFlags replacedFlag,
            bool hasChanges)
        {
            CurrentStats = currentStats;
            PreviewStats = previewStats;
            CurrentAttachments = currentAttachments;
            PreviewAttachments = previewAttachments;
            ReplacedFlag = replacedFlag;
            HasChanges = hasChanges;
        }
    }

    public static class WeaponModdingPreview
    {
        public static WeaponModdingPreviewResult ComputePreview(
            WeaponCatalogConfig catalog,
            string weaponId,
            WeaponAttachmentFlags currentFlags,
            WeaponAttachmentFlags candidateFlag,
            bool isDetach)
        {
            WeaponCatalogConfig effectiveCatalog = catalog ?? WeaponCatalogConfig.Default();
            WeaponAttachmentFlags sanitizedCurrent = effectiveCatalog.SanitizeAttachmentsForWeapon(weaponId, currentFlags);
            WeaponStatsSnapshot currentStats = effectiveCatalog.BuildWeaponStatsSnapshot(weaponId, sanitizedCurrent);

            if (string.IsNullOrWhiteSpace(weaponId) ||
                !effectiveCatalog.TryGetWeapon(weaponId.Trim(), out WeaponDefinition weapon) ||
                weapon.Slot != ActiveWeaponSlot.Firearm ||
                candidateFlag == WeaponAttachmentFlags.None ||
                !WeaponModdingService.IsSingleFlag(candidateFlag) ||
                !weapon.SupportsAttachment(candidateFlag))
            {
                return new WeaponModdingPreviewResult(
                    currentStats,
                    currentStats,
                    sanitizedCurrent,
                    sanitizedCurrent,
                    WeaponAttachmentFlags.None,
                    hasChanges: false);
            }

            if (isDetach)
            {
                if ((sanitizedCurrent & candidateFlag) == 0)
                {
                    return new WeaponModdingPreviewResult(
                        currentStats,
                        currentStats,
                        sanitizedCurrent,
                        sanitizedCurrent,
                        WeaponAttachmentFlags.None,
                        hasChanges: false);
                }

                WeaponAttachmentFlags detachedFlags = sanitizedCurrent & ~candidateFlag;
                WeaponStatsSnapshot detachedStats = effectiveCatalog.BuildWeaponStatsSnapshot(weapon.WeaponId, detachedFlags);
                return new WeaponModdingPreviewResult(
                    currentStats,
                    detachedStats,
                    sanitizedCurrent,
                    detachedFlags,
                    WeaponAttachmentFlags.None,
                    hasChanges: true);
            }

            if ((sanitizedCurrent & candidateFlag) != 0)
            {
                return new WeaponModdingPreviewResult(
                    currentStats,
                    currentStats,
                    sanitizedCurrent,
                    sanitizedCurrent,
                    WeaponAttachmentFlags.None,
                    hasChanges: false);
            }

            WeaponModSlot modSlot = effectiveCatalog.TryGetAttachmentByFlag(candidateFlag, out WeaponAttachmentDefinition candidateAtt)
                ? candidateAtt.ModSlot
                : WeaponModSlot.None;
            WeaponAttachmentFlags replacedFlag = modSlot != WeaponModSlot.None
                ? effectiveCatalog.GetMountedFlagInSlot(sanitizedCurrent, modSlot)
                : WeaponAttachmentFlags.None;
            if (replacedFlag == candidateFlag)
            {
                replacedFlag = WeaponAttachmentFlags.None;
            }

            WeaponAttachmentFlags attachedFlags = replacedFlag != WeaponAttachmentFlags.None
                ? ((sanitizedCurrent & ~replacedFlag) | candidateFlag)
                : (sanitizedCurrent | candidateFlag);
            WeaponStatsSnapshot attachedStats = effectiveCatalog.BuildWeaponStatsSnapshot(weapon.WeaponId, attachedFlags);
            return new WeaponModdingPreviewResult(
                currentStats,
                attachedStats,
                sanitizedCurrent,
                attachedFlags,
                replacedFlag,
                hasChanges: true);
        }
    }

    [Serializable]
    public sealed class WeaponDefinitionData
    {
        public string weaponId = string.Empty;
        public string displayName = string.Empty;
        public string slot = "Firearm";
        public string weaponClass = string.Empty;
        public string ammoItemId = string.Empty;
        public int damage = 34;
        public int pelletCount = 1;
        public float rangeMeters = 34.0f;
        public float cooldownSeconds = 0.26f;
        public int magazineCapacity = 0;
        public float reloadSeconds = 0f;
        public float armStaminaCost = 0f;
        public float spreadHipDegrees = 0f;
        public float spreadAdsDegrees = 0f;
        public float recoilScale = 1.0f;
        public float noiseRadiusMeters = 44.0f;
        public float noiseIntensity = 1.0f;
        public float weightKg = 1.15f;
        public List<string> supportedAttachments = new List<string>();
        public float meleeArcMinDot = 0.25f;
        public int meleeMaxTargets = 1;
        public List<string> supportedFireModes = new List<string>();
        public string defaultFireMode = "Semi";
        public float fullAutoCooldownSeconds = 0f;
        public int burstCount = 3;
        public float burstShotIntervalSeconds = 0f;
        public float burstCooldownSeconds = 0f;
        public float fullAutoSpreadMultiplier = 1.0f;
        public float fullAutoRecoilMultiplier = 1.0f;
        public float sustainedBloomPerShotDegrees = 0.35f;
        public float maxSustainedBloomDegrees = 2.0f;
        public float bloomDecayPerSecondDegrees = 4.5f;
        public float effectiveRangeMeters = 0f;
        public float maxBallisticRangeMeters = 0f;
        public float muzzleVelocityMps = 0f;
        public float bulletDropGravityScale = 1.0f;
        public float zeroingRangeMeters = 0f;
        public float minDamageFalloffMultiplier = 0.5f;
        public int extendedMagazineBonusOverride = 0;
    }

    [Serializable]
    public sealed class WeaponAttachmentDefinitionData
    {
        public string itemId = string.Empty;
        public string flag = "None";
        public string modSlot = "None";
        public string displayName = string.Empty;
        public float weightKg = 0.25f;
        public float noiseRadiusMultiplier = 1.0f;
        public float noiseIntensityMultiplier = 1.0f;
        public float spreadHipMultiplier = 1.0f;
        public float spreadAdsMultiplier = 1.0f;
        public float recoilMultiplier = 1.0f;
        public float reloadSecondsMultiplier = 1.0f;
        public int extraMagazineMinBonus = 0;
        public float extraMagazineRatio = 0f;
        public float tacticalLightRangeMultiplier = 1.0f;
        public float tacticalLightDrainMultiplier = 1.0f;
        public float muzzleVelocityMultiplier = 1.0f;
        public float bloomMultiplier = 1.0f;
        public float adsZoomFovDropDegrees = 0.0f;
        public float adsSpeedMultiplier = 1.0f;
        public float crouchRecoilMultiplier = 1.0f;
        public float crouchSpreadMultiplier = 1.0f;
        public float crouchBloomMultiplier = 1.0f;
        public float armStaminaCostMultiplier = 1.0f;
    }

    [Serializable]
    public sealed class WeaponCatalogConfigData
    {
        public List<WeaponDefinitionData> weapons = new List<WeaponDefinitionData>();
        public List<WeaponAttachmentDefinitionData> attachments = new List<WeaponAttachmentDefinitionData>();
    }

    public sealed class WeaponDefinition
    {
        public string WeaponId { get; }
        public string DisplayName { get; }
        public ActiveWeaponSlot Slot { get; }
        public WeaponClass WeaponClass { get; }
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
        public float NoiseRadiusMeters { get; }
        public float NoiseIntensity { get; }
        public float WeightKg { get; }
        public WeaponAttachmentFlags SupportedAttachments { get; }
        public float MeleeArcMinDot { get; }
        public int MeleeMaxTargets { get; }
        public IReadOnlyList<WeaponFireMode> SupportedFireModes { get; }
        public WeaponFireModeFlags SupportedFireModeFlags { get; }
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
        public float EffectiveRangeMeters { get; }
        public float MaxBallisticRangeMeters { get; }
        public float MuzzleVelocityMps { get; }
        public float BulletDropGravityScale { get; }
        public float ZeroingRangeMeters { get; }
        public float MinDamageFalloffMultiplier { get; }
        public int ExtendedMagazineBonusOverride { get; }

        public WeaponDefinition(WeaponDefinitionData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (string.IsNullOrWhiteSpace(data.weaponId))
            {
                throw new ArgumentException("WeaponId must not be empty.", nameof(data));
            }

            WeaponId = data.weaponId.Trim();
            DisplayName = string.IsNullOrWhiteSpace(data.displayName) ? WeaponId : data.displayName.Trim();
            Slot = ParseSlot(data.slot);
            WeaponClass = ParseWeaponClass(data.weaponClass, WeaponId, Slot);
            AmmoItemId = Slot == ActiveWeaponSlot.Firearm && !string.IsNullOrWhiteSpace(data.ammoItemId)
                ? data.ammoItemId.Trim()
                : string.Empty;
            Damage = Math.Max(1, data.damage);
            PelletCount = Math.Max(1, data.pelletCount);
            float rawEffRange = SimMath.IsFinite(data.effectiveRangeMeters) && data.effectiveRangeMeters > 0f
                ? data.effectiveRangeMeters
                : data.rangeMeters;
            EffectiveRangeMeters = Math.Max(0.5f, SimMath.SanitizeFinite(rawEffRange, 2.0f));
            RangeMeters = EffectiveRangeMeters;
            ExtendedMagazineBonusOverride = Math.Max(0, data.extendedMagazineBonusOverride);
            CooldownSeconds = Math.Max(0.05f, SimMath.SanitizeFinite(data.cooldownSeconds, 0.5f));
            MagazineCapacity = Slot == ActiveWeaponSlot.Firearm ? Math.Max(1, data.magazineCapacity) : 0;
            ReloadSeconds = Slot == ActiveWeaponSlot.Firearm ? Math.Max(0.25f, SimMath.SanitizeFinite(data.reloadSeconds, 1.5f)) : 0f;
            ArmStaminaCost = Math.Max(0f, SimMath.SanitizeFinite(data.armStaminaCost, 0f));
            SpreadHipDegrees = Math.Max(0f, SimMath.SanitizeFinite(data.spreadHipDegrees, 0f));
            SpreadAdsDegrees = Math.Max(0f, SimMath.SanitizeFinite(data.spreadAdsDegrees, 0f));
            RecoilScale = Math.Max(0.1f, SimMath.SanitizeFinite(data.recoilScale, 1.0f));
            NoiseRadiusMeters = Math.Max(0f, SimMath.SanitizeFinite(data.noiseRadiusMeters, 0f));
            NoiseIntensity = SimMath.ClampFinite(data.noiseIntensity, 0f, 1f, 0f);
            WeightKg = Math.Max(0.05f, SimMath.SanitizeFinite(data.weightKg, 1.0f));
            SupportedAttachments = Slot == ActiveWeaponSlot.Firearm
                ? ParseAttachmentFlags(data.supportedAttachments)
                : WeaponAttachmentFlags.None;

            MeleeArcMinDot = SimMath.ClampFinite(data.meleeArcMinDot, -0.2f, 0.95f, 0.25f);
            MeleeMaxTargets = Math.Clamp(data.meleeMaxTargets, 1, 4);
            BurstCount = Math.Clamp(data.burstCount, 2, 5);

            if (Slot == ActiveWeaponSlot.Firearm)
            {
                WeaponFireModeFlags parsedFlags = ParseFireModeFlags(data.supportedFireModes);
                if (parsedFlags == WeaponFireModeFlags.None)
                {
                    parsedFlags = WeaponFireModeFlags.Semi;
                }

                SupportedFireModeFlags = parsedFlags;
                var orderedModes = new List<WeaponFireMode>(3);
                if ((parsedFlags & WeaponFireModeFlags.Semi) != 0) orderedModes.Add(WeaponFireMode.Semi);
                if ((parsedFlags & WeaponFireModeFlags.Burst) != 0) orderedModes.Add(WeaponFireMode.Burst);
                if ((parsedFlags & WeaponFireModeFlags.FullAuto) != 0) orderedModes.Add(WeaponFireMode.FullAuto);
                SupportedFireModes = orderedModes;

                if (TryParseFireModeToken(data.defaultFireMode, out WeaponFireMode parsedDefault) &&
                    (parsedFlags & WeaponStatsSnapshot.ToFireModeFlag(parsedDefault)) != 0)
                {
                    DefaultFireMode = parsedDefault;
                }
                else
                {
                    DefaultFireMode = orderedModes[0];
                }

                float faRaw = SimMath.SanitizeFinite(data.fullAutoCooldownSeconds, 0f);
                FullAutoCooldownSeconds = faRaw > 0f ? Math.Max(0.05f, faRaw) : CooldownSeconds;
                float biRaw = SimMath.SanitizeFinite(data.burstShotIntervalSeconds, 0f);
                BurstShotIntervalSeconds = biRaw > 0f ? Math.Max(0.05f, biRaw) : Math.Max(0.05f, CooldownSeconds * 0.65f);
                float bcRaw = SimMath.SanitizeFinite(data.burstCooldownSeconds, 0f);
                BurstCooldownSeconds = bcRaw > 0f ? Math.Max(0.05f, bcRaw) : Math.Max(CooldownSeconds * 1.5f, 0.24f);
                FullAutoSpreadMultiplier = SimMath.ClampFinite(data.fullAutoSpreadMultiplier, 1.0f, 3.0f, 1.0f);
                FullAutoRecoilMultiplier = SimMath.ClampFinite(data.fullAutoRecoilMultiplier, 1.0f, 3.0f, 1.0f);
                SustainedBloomPerShotDegrees = Math.Max(0f, SimMath.SanitizeFinite(data.sustainedBloomPerShotDegrees, 0.35f));
                MaxSustainedBloomDegrees = Math.Max(0f, SimMath.SanitizeFinite(data.maxSustainedBloomDegrees, 2.0f));
                BloomDecayPerSecondDegrees = Math.Max(0f, SimMath.SanitizeFinite(data.bloomDecayPerSecondDegrees, 4.5f));
                MaxBallisticRangeMeters = SimMath.IsFinite(data.maxBallisticRangeMeters) && data.maxBallisticRangeMeters > 0f
                    ? Math.Max(EffectiveRangeMeters, data.maxBallisticRangeMeters)
                    : Math.Max(EffectiveRangeMeters * 2.5f, EffectiveRangeMeters + 20f);
                MuzzleVelocityMps = SimMath.IsFinite(data.muzzleVelocityMps) && data.muzzleVelocityMps > 0f
                    ? Math.Max(10f, data.muzzleVelocityMps)
                    : 400f;
                BulletDropGravityScale = SimMath.ClampFinite(data.bulletDropGravityScale, 0f, 5.0f, 1.0f);
                ZeroingRangeMeters = SimMath.IsFinite(data.zeroingRangeMeters) && data.zeroingRangeMeters > 0f
                    ? data.zeroingRangeMeters
                    : 25f;
                MinDamageFalloffMultiplier = SimMath.ClampFinite(data.minDamageFalloffMultiplier, 0.05f, 1.0f, 0.5f);
            }
            else
            {
                SupportedFireModeFlags = WeaponFireModeFlags.None;
                SupportedFireModes = Array.Empty<WeaponFireMode>();
                DefaultFireMode = WeaponFireMode.Semi;
                FullAutoCooldownSeconds = CooldownSeconds;
                BurstShotIntervalSeconds = Math.Max(0.05f, CooldownSeconds * 0.65f);
                BurstCooldownSeconds = Math.Max(CooldownSeconds * 1.5f, 0.24f);
                FullAutoSpreadMultiplier = 1.0f;
                FullAutoRecoilMultiplier = 1.0f;
                SustainedBloomPerShotDegrees = 0f;
                MaxSustainedBloomDegrees = 0f;
                BloomDecayPerSecondDegrees = 0f;
                MaxBallisticRangeMeters = EffectiveRangeMeters;
                MuzzleVelocityMps = 0f;
                BulletDropGravityScale = 0f;
                ZeroingRangeMeters = 0f;
                MinDamageFalloffMultiplier = 1.0f;
            }
        }

        public bool SupportsAttachment(WeaponAttachmentFlags flag)
        {
            return flag != WeaponAttachmentFlags.None && (SupportedAttachments & flag) == flag;
        }

        public bool SupportsFireMode(WeaponFireMode mode)
        {
            WeaponFireModeFlags flag = WeaponStatsSnapshot.ToFireModeFlag(mode);
            return flag != WeaponFireModeFlags.None && (SupportedFireModeFlags & flag) == flag;
        }

        private static bool TryParseFireModeToken(string raw, out WeaponFireMode mode)
        {
            mode = WeaponFireMode.Semi;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            switch (raw.Trim().ToLowerInvariant())
            {
                case "semi":
                    mode = WeaponFireMode.Semi;
                    return true;
                case "burst":
                    mode = WeaponFireMode.Burst;
                    return true;
                case "fullauto":
                    mode = WeaponFireMode.FullAuto;
                    return true;
                default:
                    return false;
            }
        }

        private static WeaponFireModeFlags ParseFireModeFlags(IReadOnlyList<string> rawModes)
        {
            WeaponFireModeFlags result = WeaponFireModeFlags.None;
            if (rawModes == null)
            {
                return result;
            }

            for (int i = 0; i < rawModes.Count; i++)
            {
                if (TryParseFireModeToken(rawModes[i], out WeaponFireMode parsed))
                {
                    result |= WeaponStatsSnapshot.ToFireModeFlag(parsed);
                }
            }

            return result;
        }

        public static WeaponClass ParseWeaponClass(string raw, string weaponId, ActiveWeaponSlot slot)
        {
            if (!string.IsNullOrWhiteSpace(raw) &&
                Enum.TryParse(raw.Trim(), ignoreCase: true, out WeaponClass parsed) &&
                parsed != WeaponClass.None)
            {
                return parsed;
            }

            switch (weaponId?.Trim().ToLowerInvariant())
            {
                case "melee_combat_knife":
                case "melee_police_baton":
                case "melee_machete":
                    return WeaponClass.MeleeLight;
                case "melee_crowbar":
                case "melee_pipe_wrench":
                case "melee_baseball_bat":
                case "melee_fire_axe":
                case "melee_sledgehammer":
                    return WeaponClass.MeleeHeavy;
                case "gun_pistol_9mm":
                    return WeaponClass.Pistol;
                case "gun_smg_9mm":
                    return WeaponClass.Smg;
                case "gun_shotgun_12g":
                    return WeaponClass.Shotgun;
                case "gun_carbine_556":
                    return WeaponClass.Carbine;
                case "gun_dmr_sks":
                    return WeaponClass.Dmr;
                case "gun_sniper_308":
                    return WeaponClass.Sniper;
                default:
                    return slot == ActiveWeaponSlot.Melee ? WeaponClass.MeleeHeavy : WeaponClass.Pistol;
            }
        }

        public static string GetWeaponClassLabelDe(WeaponClass weaponClass)
        {
            return weaponClass switch
            {
                WeaponClass.MeleeLight => "Leichte Klingen",
                WeaponClass.MeleeHeavy => "Schwere Wucht",
                WeaponClass.Pistol => "Pistolen",
                WeaponClass.Smg => "Maschinenpistolen",
                WeaponClass.Shotgun => "Schrotflinten",
                WeaponClass.Carbine => "Karabiner",
                WeaponClass.Dmr => "DMR",
                WeaponClass.Sniper => "Scharfschützen",
                _ => "Alle Waffen"
            };
        }

        private static ActiveWeaponSlot ParseSlot(string raw)
        {
            if (string.Equals(raw?.Trim(), "Melee", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(raw?.Trim(), "MeleeWeapon", StringComparison.OrdinalIgnoreCase))
            {
                return ActiveWeaponSlot.Melee;
            }

            if (string.Equals(raw?.Trim(), "Firearm", StringComparison.OrdinalIgnoreCase))
            {
                return ActiveWeaponSlot.Firearm;
            }

            throw new ArgumentException($"Invalid weapon slot '{raw}'.");
        }

        private static WeaponAttachmentFlags ParseAttachmentFlags(IReadOnlyList<string> rawFlags)
        {
            WeaponAttachmentFlags result = WeaponAttachmentFlags.None;
            if (rawFlags == null)
            {
                return result;
            }

            for (int i = 0; i < rawFlags.Count; i++)
            {
                string token = rawFlags[i];
                if (string.IsNullOrWhiteSpace(token))
                {
                    continue;
                }

                if (Enum.TryParse(token.Trim(), ignoreCase: true, out WeaponAttachmentFlags parsed))
                {
                    result |= parsed;
                }
            }

            return result;
        }
    }

    public sealed class WeaponAttachmentDefinition
    {
        public string ItemId { get; }
        public WeaponAttachmentFlags Flag { get; }
        public WeaponModSlot ModSlot { get; }
        public string DisplayName { get; }
        public float WeightKg { get; }
        public float NoiseRadiusMultiplier { get; }
        public float NoiseIntensityMultiplier { get; }
        public float SpreadHipMultiplier { get; }
        public float SpreadAdsMultiplier { get; }
        public float RecoilMultiplier { get; }
        public float ReloadSecondsMultiplier { get; }
        public int ExtraMagazineMinBonus { get; }
        public float ExtraMagazineRatio { get; }
        public float TacticalLightRangeMultiplier { get; }
        public float TacticalLightDrainMultiplier { get; }
        public float MuzzleVelocityMultiplier { get; }
        public float BloomMultiplier { get; }
        public float AdsZoomFovDropDegrees { get; }
        public float AdsSpeedMultiplier { get; }
        public float CrouchRecoilMultiplier { get; }
        public float CrouchSpreadMultiplier { get; }
        public float CrouchBloomMultiplier { get; }
        public float ArmStaminaCostMultiplier { get; }

        public WeaponAttachmentDefinition(WeaponAttachmentDefinitionData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (string.IsNullOrWhiteSpace(data.itemId))
            {
                throw new ArgumentException("Attachment itemId must not be empty.", nameof(data));
            }

            if (!Enum.TryParse(data.flag?.Trim(), ignoreCase: true, out WeaponAttachmentFlags parsedFlag) ||
                parsedFlag == WeaponAttachmentFlags.None)
            {
                throw new ArgumentException($"Invalid attachment flag '{data.flag}' for '{data.itemId}'.", nameof(data));
            }

            Enum.TryParse(data.modSlot?.Trim(), ignoreCase: true, out WeaponModSlot parsedSlot);

            ItemId = data.itemId.Trim();
            Flag = parsedFlag;
            ModSlot = parsedSlot;
            DisplayName = string.IsNullOrWhiteSpace(data.displayName) ? ItemId : data.displayName.Trim();
            WeightKg = Math.Max(0f, SimMath.SanitizeFinite(data.weightKg, 0.2f));
            NoiseRadiusMultiplier = SimMath.ClampFinite(data.noiseRadiusMultiplier, 0.1f, 2.0f, 1.0f);
            NoiseIntensityMultiplier = SimMath.ClampFinite(data.noiseIntensityMultiplier, 0.1f, 2.0f, 1.0f);
            SpreadHipMultiplier = SimMath.ClampFinite(data.spreadHipMultiplier, 0.2f, 2.0f, 1.0f);
            SpreadAdsMultiplier = SimMath.ClampFinite(data.spreadAdsMultiplier, 0.2f, 2.0f, 1.0f);
            RecoilMultiplier = SimMath.ClampFinite(data.recoilMultiplier, 0.3f, 2.0f, 1.0f);
            ReloadSecondsMultiplier = SimMath.ClampFinite(data.reloadSecondsMultiplier, 0.5f, 2.0f, 1.0f);
            ExtraMagazineMinBonus = Math.Max(0, data.extraMagazineMinBonus);
            ExtraMagazineRatio = SimMath.ClampFinite(data.extraMagazineRatio, 0f, 2.0f, 0f);
            TacticalLightRangeMultiplier = Math.Max(1.0f, SimMath.SanitizeFinite(data.tacticalLightRangeMultiplier, 1.0f));
            TacticalLightDrainMultiplier = SimMath.ClampFinite(data.tacticalLightDrainMultiplier, 0.25f, 1.0f, 1.0f);
            MuzzleVelocityMultiplier = SimMath.ClampFinite(data.muzzleVelocityMultiplier, 0.5f, 1.5f, 1.0f);
            BloomMultiplier = SimMath.ClampFinite(data.bloomMultiplier, 0.2f, 2.0f, 1.0f);
            AdsZoomFovDropDegrees = Math.Max(0f, SimMath.SanitizeFinite(data.adsZoomFovDropDegrees, 0f));
            AdsSpeedMultiplier = SimMath.ClampFinite(data.adsSpeedMultiplier, 0.4f, 2.0f, 1.0f);
            CrouchRecoilMultiplier = SimMath.ClampFinite(data.crouchRecoilMultiplier, 0.2f, 1.5f, 1.0f);
            CrouchSpreadMultiplier = SimMath.ClampFinite(data.crouchSpreadMultiplier, 0.2f, 1.5f, 1.0f);
            CrouchBloomMultiplier = SimMath.ClampFinite(data.crouchBloomMultiplier, 0.2f, 1.5f, 1.0f);
            ArmStaminaCostMultiplier = SimMath.ClampFinite(data.armStaminaCostMultiplier, 0.3f, 2.0f, 1.0f);
        }
    }

    public sealed class WeaponCatalogConfig
    {
        private readonly Dictionary<string, WeaponDefinition> _weaponsById =
            new Dictionary<string, WeaponDefinition>(StringComparer.Ordinal);
        private readonly List<WeaponDefinition> _weapons = new List<WeaponDefinition>();
        private readonly Dictionary<string, WeaponAttachmentDefinition> _attachmentsByItemId =
            new Dictionary<string, WeaponAttachmentDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<WeaponAttachmentFlags, WeaponAttachmentDefinition> _attachmentsByFlag =
            new Dictionary<WeaponAttachmentFlags, WeaponAttachmentDefinition>();
        private readonly List<WeaponAttachmentDefinition> _attachments = new List<WeaponAttachmentDefinition>();

        public IReadOnlyList<WeaponDefinition> Weapons => _weapons;
        public IReadOnlyList<WeaponAttachmentDefinition> Attachments => _attachments;

        private WeaponCatalogConfig(WeaponCatalogConfigData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));

            if (data.weapons != null)
            {
                for (int i = 0; i < data.weapons.Count; i++)
                {
                    WeaponDefinitionData raw = data.weapons[i];
                    if (raw == null || string.IsNullOrWhiteSpace(raw.weaponId))
                    {
                        continue;
                    }

                    var def = new WeaponDefinition(raw);
                    if (_weaponsById.ContainsKey(def.WeaponId))
                    {
                        throw new ArgumentException($"Duplicate weapon id '{def.WeaponId}'.", nameof(data));
                    }

                    _weaponsById[def.WeaponId] = def;
                    _weapons.Add(def);
                }
            }

            if (_weapons.Count == 0)
            {
                throw new ArgumentException("Weapon catalog must contain at least one weapon.", nameof(data));
            }

            if (data.attachments != null)
            {
                for (int i = 0; i < data.attachments.Count; i++)
                {
                    WeaponAttachmentDefinitionData raw = data.attachments[i];
                    if (raw == null || string.IsNullOrWhiteSpace(raw.itemId))
                    {
                        continue;
                    }

                    var att = new WeaponAttachmentDefinition(raw);
                    if (_attachmentsByItemId.ContainsKey(att.ItemId))
                    {
                        throw new ArgumentException($"Duplicate attachment itemId '{att.ItemId}'.", nameof(data));
                    }

                    _attachmentsByItemId[att.ItemId] = att;
                    _attachmentsByFlag[att.Flag] = att;
                    _attachments.Add(att);
                }
            }
        }

        public bool TryGetWeapon(string weaponId, out WeaponDefinition weapon)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                weapon = null;
                return false;
            }

            return _weaponsById.TryGetValue(weaponId.Trim(), out weapon);
        }

        public List<WeaponDefinition> GetWeaponsBySlot(ActiveWeaponSlot slot)
        {
            var result = new List<WeaponDefinition>(4);
            for (int i = 0; i < _weapons.Count; i++)
            {
                if (_weapons[i].Slot == slot)
                {
                    result.Add(_weapons[i]);
                }
            }

            return result;
        }

        public IReadOnlyList<string> GetWeaponDisplayNamesForClass(WeaponClass weaponClass)
        {
            if (weaponClass == WeaponClass.None)
            {
                return Array.Empty<string>();
            }

            var names = new List<string>(4);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _weapons.Count; i++)
            {
                WeaponDefinition weapon = _weapons[i];
                if (weapon.WeaponClass != weaponClass || string.IsNullOrWhiteSpace(weapon.DisplayName))
                {
                    continue;
                }

                string displayName = weapon.DisplayName.Trim();
                if (seen.Add(displayName))
                {
                    names.Add(displayName);
                }
            }

            return names.Count > 0 ? names : Array.Empty<string>();
        }

        public string FormatWeaponNamesForClass(WeaponClass weaponClass, string separator = ", ")
        {
            IReadOnlyList<string> names = GetWeaponDisplayNamesForClass(weaponClass);
            if (names.Count == 0)
            {
                return string.Empty;
            }

            return string.Join(separator ?? ", ", names);
        }

        public string FormatWeaponNamesForClasses(IReadOnlyList<WeaponClass> classes, string separator = ", ")
        {
            if (classes == null || classes.Count == 0)
            {
                return string.Empty;
            }

            var names = new List<string>(8);
            var seenClasses = new HashSet<WeaponClass>();
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int c = 0; c < classes.Count; c++)
            {
                WeaponClass wc = classes[c];
                if (wc == WeaponClass.None || !seenClasses.Add(wc))
                {
                    continue;
                }

                for (int i = 0; i < _weapons.Count; i++)
                {
                    WeaponDefinition weapon = _weapons[i];
                    if (weapon.WeaponClass != wc || string.IsNullOrWhiteSpace(weapon.DisplayName))
                    {
                        continue;
                    }

                    string displayName = weapon.DisplayName.Trim();
                    if (seenNames.Add(displayName))
                    {
                        names.Add(displayName);
                    }
                }
            }

            if (names.Count == 0)
            {
                return string.Empty;
            }

            return string.Join(separator ?? ", ", names);
        }

        public bool TryGetAttachmentByItemId(string itemId, out WeaponAttachmentDefinition attachment)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                attachment = null;
                return false;
            }

            return _attachmentsByItemId.TryGetValue(itemId.Trim(), out attachment);
        }

        public bool TryGetAttachmentByFlag(WeaponAttachmentFlags flag, out WeaponAttachmentDefinition attachment)
        {
            return _attachmentsByFlag.TryGetValue(flag, out attachment);
        }

        public List<WeaponAttachmentDefinition> GetAttachmentsForSlot(WeaponModSlot slot)
        {
            var result = new List<WeaponAttachmentDefinition>(3);
            if (slot == WeaponModSlot.None)
            {
                return result;
            }

            for (int i = 0; i < _attachments.Count; i++)
            {
                if (_attachments[i].ModSlot == slot)
                {
                    result.Add(_attachments[i]);
                }
            }

            return result;
        }

        public static WeaponAttachmentFlags GetSlotMask(WeaponModSlot slot)
        {
            return slot switch
            {
                WeaponModSlot.Muzzle => WeaponAttachmentFlags.MuzzleSlotMask,
                WeaponModSlot.Optic => WeaponAttachmentFlags.OpticSlotMask,
                WeaponModSlot.Magazine => WeaponAttachmentFlags.MagazineSlotMask,
                WeaponModSlot.Rail => WeaponAttachmentFlags.RailSlotMask,
                WeaponModSlot.Underbarrel => WeaponAttachmentFlags.UnderbarrelSlotMask,
                WeaponModSlot.Stock => WeaponAttachmentFlags.StockSlotMask,
                _ => WeaponAttachmentFlags.None
            };
        }

        public WeaponAttachmentFlags GetMountedFlagInSlot(WeaponAttachmentFlags equipped, WeaponModSlot slot)
        {
            if (equipped == WeaponAttachmentFlags.None || slot == WeaponModSlot.None)
            {
                return WeaponAttachmentFlags.None;
            }

            WeaponAttachmentFlags slotMask = GetSlotMask(slot);
            WeaponAttachmentFlags[] allFlags = GetSingleFlags();
            for (int i = 0; i < allFlags.Length; i++)
            {
                WeaponAttachmentFlags flag = allFlags[i];
                if ((equipped & flag) == 0)
                {
                    continue;
                }

                if ((slotMask & flag) != 0)
                {
                    return flag;
                }

                if (TryGetAttachmentByFlag(flag, out WeaponAttachmentDefinition att) && att.ModSlot == slot)
                {
                    return flag;
                }
            }

            return WeaponAttachmentFlags.None;
        }

        public WeaponAttachmentFlags SanitizeAttachmentsForWeapon(string weaponId, WeaponAttachmentFlags rawFlags)
        {
            if (rawFlags == WeaponAttachmentFlags.None ||
                !TryGetWeapon(weaponId, out WeaponDefinition weapon) ||
                weapon.Slot != ActiveWeaponSlot.Firearm)
            {
                return WeaponAttachmentFlags.None;
            }

            WeaponAttachmentFlags supported = rawFlags & weapon.SupportedAttachments;
            if (supported == WeaponAttachmentFlags.None)
            {
                return WeaponAttachmentFlags.None;
            }

            WeaponAttachmentFlags sanitized = WeaponAttachmentFlags.None;
            int usedSlotMask = 0;
            WeaponAttachmentFlags[] allFlags = GetSingleFlags();
            for (int i = 0; i < allFlags.Length; i++)
            {
                WeaponAttachmentFlags flag = allFlags[i];
                if ((supported & flag) == 0)
                {
                    continue;
                }

                WeaponModSlot modSlot = WeaponModSlot.None;
                if (TryGetAttachmentByFlag(flag, out WeaponAttachmentDefinition att) && att.ModSlot != WeaponModSlot.None)
                {
                    modSlot = att.ModSlot;
                }
                else
                {
                    if ((WeaponAttachmentFlags.MuzzleSlotMask & flag) != 0) modSlot = WeaponModSlot.Muzzle;
                    else if ((WeaponAttachmentFlags.OpticSlotMask & flag) != 0) modSlot = WeaponModSlot.Optic;
                    else if ((WeaponAttachmentFlags.MagazineSlotMask & flag) != 0) modSlot = WeaponModSlot.Magazine;
                    else if ((WeaponAttachmentFlags.RailSlotMask & flag) != 0) modSlot = WeaponModSlot.Rail;
                    else if ((WeaponAttachmentFlags.UnderbarrelSlotMask & flag) != 0) modSlot = WeaponModSlot.Underbarrel;
                    else if ((WeaponAttachmentFlags.StockSlotMask & flag) != 0) modSlot = WeaponModSlot.Stock;
                }

                if (modSlot != WeaponModSlot.None)
                {
                    int slotBit = 1 << (int)modSlot;
                    if ((usedSlotMask & slotBit) != 0)
                    {
                        continue;
                    }

                    usedSlotMask |= slotBit;
                }

                sanitized |= flag;
            }

            return sanitized;
        }

        public string GetAttachmentItemId(WeaponAttachmentFlags singleFlag)
        {
            if (_attachmentsByFlag.TryGetValue(singleFlag, out WeaponAttachmentDefinition def))
            {
                return def.ItemId;
            }

            return singleFlag switch
            {
                WeaponAttachmentFlags.Suppressor => "mod_suppressor",
                WeaponAttachmentFlags.MuzzleBrake => "mod_muzzle_brake",
                WeaponAttachmentFlags.Optic => "mod_red_dot",
                WeaponAttachmentFlags.Scope3x => "mod_scope_3x",
                WeaponAttachmentFlags.Scope6x => "mod_scope_6x",
                WeaponAttachmentFlags.ExtendedMagazine => "mod_extended_mag",
                WeaponAttachmentFlags.QuickMag => "mod_quick_mag",
                WeaponAttachmentFlags.TacticalLight => "mod_tactical_light",
                WeaponAttachmentFlags.LaserSight => "mod_laser_sight",
                WeaponAttachmentFlags.VerticalGrip => "mod_vertical_grip",
                WeaponAttachmentFlags.Bipod => "mod_bipod",
                WeaponAttachmentFlags.TacticalStock => "mod_tactical_stock",
                _ => string.Empty
            };
        }

        public WeaponAttachmentFlags GetAttachmentFlagForItemId(string itemId)
        {
            if (TryGetAttachmentByItemId(itemId, out WeaponAttachmentDefinition def))
            {
                return def.Flag;
            }

            return itemId?.Trim() switch
            {
                "mod_suppressor" => WeaponAttachmentFlags.Suppressor,
                "mod_muzzle_brake" => WeaponAttachmentFlags.MuzzleBrake,
                "mod_red_dot" => WeaponAttachmentFlags.Optic,
                "mod_scope_3x" => WeaponAttachmentFlags.Scope3x,
                "mod_scope_6x" => WeaponAttachmentFlags.Scope6x,
                "mod_extended_mag" => WeaponAttachmentFlags.ExtendedMagazine,
                "mod_quick_mag" => WeaponAttachmentFlags.QuickMag,
                "mod_tactical_light" => WeaponAttachmentFlags.TacticalLight,
                "mod_laser_sight" => WeaponAttachmentFlags.LaserSight,
                "mod_vertical_grip" => WeaponAttachmentFlags.VerticalGrip,
                "mod_bipod" => WeaponAttachmentFlags.Bipod,
                "mod_tactical_stock" => WeaponAttachmentFlags.TacticalStock,
                _ => WeaponAttachmentFlags.None
            };
        }

        public float GetAttachmentWeightKg(WeaponAttachmentFlags attachments, ItemsAndLoadoutsConfig itemsConfig = null)
        {
            if (attachments == WeaponAttachmentFlags.None)
            {
                return 0f;
            }

            float total = 0f;
            WeaponAttachmentFlags[] allFlags = GetSingleFlags();
            for (int i = 0; i < allFlags.Length; i++)
            {
                WeaponAttachmentFlags f = allFlags[i];
                if ((attachments & f) == 0)
                {
                    continue;
                }

                if (TryGetAttachmentByFlag(f, out WeaponAttachmentDefinition def))
                {
                    total += def.WeightKg;
                }
                else if (itemsConfig != null)
                {
                    string itemId = GetAttachmentItemId(f);
                    if (!string.IsNullOrEmpty(itemId))
                    {
                        total += itemsConfig.GetUnitWeightKg(itemId);
                    }
                }
            }

            return Math.Max(0f, total);
        }

        public List<string> ExpandAttachmentItemIds(WeaponAttachmentFlags attachments)
        {
            var result = new List<string>(6);
            if (attachments == WeaponAttachmentFlags.None)
            {
                return result;
            }

            WeaponAttachmentFlags[] allFlags = GetSingleFlags();
            for (int i = 0; i < allFlags.Length; i++)
            {
                WeaponAttachmentFlags f = allFlags[i];
                if ((attachments & f) != 0)
                {
                    string itemId = GetAttachmentItemId(f);
                    if (!string.IsNullOrEmpty(itemId))
                    {
                        result.Add(itemId);
                    }
                }
            }

            return result;
        }

        public WeaponStatsSnapshot BuildWeaponStatsSnapshot(
            string weaponId,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None,
            PlayerProgressionModifiers progressionModifiers = null)
        {
            PlayerProgressionModifiers mods = progressionModifiers ?? PlayerProgressionModifiers.Identity;

            if (!TryGetWeapon(weaponId, out WeaponDefinition def))
            {
                return WeaponStatsSnapshot.FromCombatConfig(
                    CombatAndNoiseConfig.Default(),
                    ActiveWeaponSlot.Firearm,
                    attachments,
                    progressionModifiers: mods);
            }

            if (def.Slot == ActiveWeaponSlot.Melee)
            {
                WeaponClassModifiers meleeWm = mods.GetWeaponModifiers(def.WeaponClass);
                int meleeDmg = Math.Max(1, (int)Math.Round(def.Damage * meleeWm.DamageMul, MidpointRounding.AwayFromZero));
                float meleeCooldown = Math.Max(0.08f, def.CooldownSeconds * meleeWm.CooldownMul);
                float meleeRange = def.RangeMeters * meleeWm.RangeMul;
                float meleeStamina = def.ArmStaminaCost * meleeWm.ArmStaminaCostMul;
                float meleeNoise = def.NoiseRadiusMeters * meleeWm.NoiseRadiusMul;

                return new WeaponStatsSnapshot(
                    def.WeaponId,
                    ActiveWeaponSlot.Melee,
                    meleeDmg,
                    meleeRange,
                    meleeCooldown,
                    magazineCapacity: 0,
                    reloadSeconds: 0f,
                    meleeNoise,
                    def.NoiseIntensity,
                    WeaponAttachmentFlags.None,
                    ammoItemId: string.Empty,
                    pelletCount: def.PelletCount,
                    armStaminaCost: meleeStamina,
                    spreadHipDegrees: def.SpreadHipDegrees,
                    spreadAdsDegrees: def.SpreadAdsDegrees,
                    recoilScale: def.RecoilScale,
                    weightKg: def.WeightKg,
                    tacticalLightRangeMultiplier: 1.0f,
                    tacticalLightDrainMultiplier: 1.0f,
                    meleeArcMinDot: def.MeleeArcMinDot,
                    meleeMaxTargets: def.MeleeMaxTargets,
                    supportedFireModes: WeaponFireModeFlags.None,
                    defaultFireMode: WeaponFireMode.Semi,
                    fullAutoCooldownSeconds: meleeCooldown,
                    burstCount: def.BurstCount,
                    burstShotIntervalSeconds: def.BurstShotIntervalSeconds,
                    burstCooldownSeconds: def.BurstCooldownSeconds,
                    fullAutoSpreadMultiplier: 1.0f,
                    fullAutoRecoilMultiplier: 1.0f,
                    sustainedBloomPerShotDegrees: 0f,
                    maxSustainedBloomDegrees: 0f,
                    bloomDecayPerSecondDegrees: 0f,
                    weaponClass: def.WeaponClass,
                    headshotBonusMultiplier: meleeWm.HeadshotBonusMul,
                    armorPenetrationBonus: meleeWm.ArmorPenetrationBonus);
            }

            WeaponAttachmentFlags effectiveAttachments = attachments & def.SupportedAttachments;
            float noiseRadiusMul = 1.0f;
            float noiseIntensityMul = 1.0f;
            float spreadHipMul = 1.0f;
            float spreadAdsMul = 1.0f;
            float recoilMul = 1.0f;
            float reloadMul = 1.0f;
            int magBonus = 0;
            float tacRangeMul = 1.0f;
            float tacDrainMul = 1.0f;
            float attachmentWeight = 0f;
            float muzzleVelocityMul = 1.0f;
            float bloomMul = 1.0f;
            float adsZoomFovDrop = 0f;
            float adsSpeedMul = 1.0f;
            float crouchRecoilMul = 1.0f;
            float crouchSpreadMul = 1.0f;
            float crouchBloomMul = 1.0f;
            float armStaminaMul = 1.0f;

            WeaponAttachmentFlags[] singleFlags = GetSingleFlags();
            for (int i = 0; i < singleFlags.Length; i++)
            {
                WeaponAttachmentFlags flag = singleFlags[i];
                if ((effectiveAttachments & flag) == 0)
                {
                    continue;
                }

                if (TryGetAttachmentByFlag(flag, out WeaponAttachmentDefinition att))
                {
                    noiseRadiusMul *= att.NoiseRadiusMultiplier;
                    noiseIntensityMul *= att.NoiseIntensityMultiplier;
                    spreadHipMul *= att.SpreadHipMultiplier;
                    spreadAdsMul *= att.SpreadAdsMultiplier;
                    recoilMul *= att.RecoilMultiplier;
                    reloadMul *= att.ReloadSecondsMultiplier;
                    muzzleVelocityMul *= att.MuzzleVelocityMultiplier;
                    bloomMul *= att.BloomMultiplier;
                    if (att.AdsZoomFovDropDegrees > adsZoomFovDrop)
                    {
                        adsZoomFovDrop = att.AdsZoomFovDropDegrees;
                    }

                    adsSpeedMul *= att.AdsSpeedMultiplier;
                    crouchRecoilMul *= att.CrouchRecoilMultiplier;
                    crouchSpreadMul *= att.CrouchSpreadMultiplier;
                    crouchBloomMul *= att.CrouchBloomMultiplier;
                    armStaminaMul *= att.ArmStaminaCostMultiplier;
                    attachmentWeight += att.WeightKg;
                    if (att.ExtraMagazineMinBonus > 0 || att.ExtraMagazineRatio > 0f)
                    {
                        if (def.ExtendedMagazineBonusOverride > 0)
                        {
                            magBonus += def.ExtendedMagazineBonusOverride;
                        }
                        else
                        {
                            int ratioBonus = (int)Math.Floor(def.MagazineCapacity * att.ExtraMagazineRatio);
                            magBonus += Math.Max(att.ExtraMagazineMinBonus, ratioBonus);
                        }
                    }

                    if (att.TacticalLightRangeMultiplier > tacRangeMul)
                    {
                        tacRangeMul = att.TacticalLightRangeMultiplier;
                    }

                    if (att.TacticalLightDrainMultiplier < tacDrainMul)
                    {
                        tacDrainMul = att.TacticalLightDrainMultiplier;
                    }
                }
                else
                {
                    // Safe fallback multipliers if attachment list omitted an entry
                    switch (flag)
                    {
                        case WeaponAttachmentFlags.Suppressor:
                            noiseRadiusMul *= 0.35f;
                            noiseIntensityMul *= 0.45f;
                            spreadAdsMul *= 0.95f;
                            recoilMul *= 0.90f;
                            muzzleVelocityMul *= 0.95f;
                            attachmentWeight += 0.32f;
                            break;
                        case WeaponAttachmentFlags.MuzzleBrake:
                            noiseRadiusMul *= 1.18f;
                            noiseIntensityMul *= 1.08f;
                            recoilMul *= 0.72f;
                            bloomMul *= 0.80f;
                            attachmentWeight += 0.24f;
                            break;
                        case WeaponAttachmentFlags.Optic:
                            spreadHipMul *= 0.90f;
                            spreadAdsMul *= 0.55f;
                            recoilMul *= 0.92f;
                            adsZoomFovDrop = Math.Max(adsZoomFovDrop, 18.0f);
                            adsSpeedMul *= 1.15f;
                            attachmentWeight += 0.22f;
                            break;
                        case WeaponAttachmentFlags.Scope3x:
                            spreadHipMul *= 1.02f;
                            spreadAdsMul *= 0.38f;
                            recoilMul *= 0.96f;
                            adsZoomFovDrop = Math.Max(adsZoomFovDrop, 30.0f);
                            adsSpeedMul *= 0.88f;
                            attachmentWeight += 0.42f;
                            break;
                        case WeaponAttachmentFlags.Scope6x:
                            spreadHipMul *= 1.06f;
                            spreadAdsMul *= 0.22f;
                            recoilMul *= 0.98f;
                            adsZoomFovDrop = Math.Max(adsZoomFovDrop, 44.0f);
                            adsSpeedMul *= 0.78f;
                            attachmentWeight += 0.62f;
                            break;
                        case WeaponAttachmentFlags.ExtendedMagazine:
                            magBonus += def.ExtendedMagazineBonusOverride > 0
                                ? def.ExtendedMagazineBonusOverride
                                : Math.Max(3, def.MagazineCapacity / 3);
                            reloadMul *= 1.12f;
                            recoilMul *= 1.02f;
                            attachmentWeight += 0.28f;
                            break;
                        case WeaponAttachmentFlags.QuickMag:
                            reloadMul *= 0.75f;
                            attachmentWeight += 0.20f;
                            break;
                        case WeaponAttachmentFlags.TacticalLight:
                            spreadHipMul *= 0.96f;
                            recoilMul *= 0.95f;
                            tacRangeMul = 1.35f;
                            tacDrainMul = 0.75f;
                            attachmentWeight += 0.18f;
                            break;
                        case WeaponAttachmentFlags.LaserSight:
                            spreadHipMul *= 0.68f;
                            bloomMul *= 0.88f;
                            recoilMul *= 0.96f;
                            attachmentWeight += 0.16f;
                            break;
                        case WeaponAttachmentFlags.VerticalGrip:
                            recoilMul *= 0.82f;
                            spreadHipMul *= 0.85f;
                            bloomMul *= 0.85f;
                            attachmentWeight += 0.24f;
                            break;
                        case WeaponAttachmentFlags.Bipod:
                            crouchRecoilMul *= 0.55f;
                            crouchSpreadMul *= 0.50f;
                            crouchBloomMul *= 0.50f;
                            adsSpeedMul *= 0.94f;
                            attachmentWeight += 0.55f;
                            break;
                        case WeaponAttachmentFlags.TacticalStock:
                            recoilMul *= 0.86f;
                            spreadAdsMul *= 0.88f;
                            adsSpeedMul *= 1.12f;
                            armStaminaMul *= 0.85f;
                            attachmentWeight += 0.38f;
                            break;
                    }
                }
            }

            WeaponClassModifiers wm = mods.GetWeaponModifiers(def.WeaponClass);
            bool hasSuppressor = (effectiveAttachments & WeaponAttachmentFlags.Suppressor) != 0;

            int firearmDmg = Math.Max(1, (int)Math.Round(def.Damage * wm.DamageMul, MidpointRounding.AwayFromZero));
            float effectiveCooldown = Math.Max(0.05f, def.CooldownSeconds * wm.CooldownMul);
            float effectiveFullAutoCooldown = Math.Max(0.05f, def.FullAutoCooldownSeconds * wm.CooldownMul);
            float effectiveReload = Math.Max(0.25f, def.ReloadSeconds * reloadMul * wm.ReloadDurationMul);
            float effectiveStamina = def.ArmStaminaCost * armStaminaMul * wm.ArmStaminaCostMul;
            int skillMagBonus = wm.MagazineCapacityBonusRatio > 0f || wm.MagazineMinFlatBonus > 0
                ? Math.Max(wm.MagazineMinFlatBonus, (int)Math.Round(def.MagazineCapacity * wm.MagazineCapacityBonusRatio, MidpointRounding.AwayFromZero))
                : 0;
            float effectiveNoiseRadius = def.NoiseRadiusMeters * noiseRadiusMul * wm.NoiseRadiusMul * (hasSuppressor ? mods.SuppressorNoiseRadiusMultiplier : 1.0f);

            return new WeaponStatsSnapshot(
                def.WeaponId,
                ActiveWeaponSlot.Firearm,
                firearmDmg,
                def.RangeMeters * wm.RangeMul,
                effectiveCooldown,
                def.MagazineCapacity + magBonus + skillMagBonus,
                effectiveReload,
                effectiveNoiseRadius,
                def.NoiseIntensity * noiseIntensityMul,
                effectiveAttachments,
                ammoItemId: def.AmmoItemId,
                pelletCount: def.PelletCount + wm.ExtraPelletCount,
                armStaminaCost: effectiveStamina,
                spreadHipDegrees: def.SpreadHipDegrees * spreadHipMul * wm.SpreadHipMul,
                spreadAdsDegrees: def.SpreadAdsDegrees * spreadAdsMul * wm.SpreadAdsMul,
                recoilScale: def.RecoilScale * recoilMul * wm.RecoilMul,
                weightKg: def.WeightKg + attachmentWeight,
                tacticalLightRangeMultiplier: tacRangeMul,
                tacticalLightDrainMultiplier: tacDrainMul,
                meleeArcMinDot: def.MeleeArcMinDot,
                meleeMaxTargets: def.MeleeMaxTargets,
                supportedFireModes: def.SupportedFireModeFlags,
                defaultFireMode: def.DefaultFireMode,
                fullAutoCooldownSeconds: effectiveFullAutoCooldown,
                burstCount: def.BurstCount,
                burstShotIntervalSeconds: def.BurstShotIntervalSeconds,
                burstCooldownSeconds: def.BurstCooldownSeconds,
                fullAutoSpreadMultiplier: Math.Max(0.5f, def.FullAutoSpreadMultiplier * wm.FullAutoSpreadMul),
                fullAutoRecoilMultiplier: def.FullAutoRecoilMultiplier,
                sustainedBloomPerShotDegrees: def.SustainedBloomPerShotDegrees,
                maxSustainedBloomDegrees: def.MaxSustainedBloomDegrees,
                bloomDecayPerSecondDegrees: def.BloomDecayPerSecondDegrees,
                maxBallisticRangeMeters: def.MaxBallisticRangeMeters * wm.RangeMul,
                muzzleVelocityMps: def.MuzzleVelocityMps * muzzleVelocityMul * wm.MuzzleVelocityMul,
                bulletDropGravityScale: def.BulletDropGravityScale,
                zeroingRangeMeters: def.ZeroingRangeMeters,
                minDamageFalloffMultiplier: def.MinDamageFalloffMultiplier,
                adsZoomFovDropDegrees: adsZoomFovDrop,
                adsSpeedMultiplier: adsSpeedMul * wm.AdsSpeedMul,
                bloomMultiplier: bloomMul * wm.SustainedBloomMul,
                crouchRecoilMultiplier: crouchRecoilMul * wm.CrouchSpreadRecoilBonusMul,
                crouchSpreadMultiplier: crouchSpreadMul * wm.CrouchSpreadRecoilBonusMul,
                crouchBloomMultiplier: crouchBloomMul * wm.CrouchSpreadRecoilBonusMul,
                weaponClass: def.WeaponClass,
                headshotBonusMultiplier: wm.HeadshotBonusMul,
                armorPenetrationBonus: wm.ArmorPenetrationBonus);
        }

        public static WeaponCatalogConfig FromData(WeaponCatalogConfigData data) => new WeaponCatalogConfig(data);

        public static bool TryFromJson(string json, out WeaponCatalogConfig config, out string error)
        {
            config = null;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(json))
            {
                error = "Weapons JSON is empty.";
                return false;
            }

            if (!SimpleJsonCodec.TryParseObject(json, out Dictionary<string, object> root, out string parseError))
            {
                error = parseError;
                return false;
            }

            var data = new WeaponCatalogConfigData();

            if (SimpleJsonCodec.TryGetArray(root, "weapons", out List<object> weaponsArray))
            {
                for (int i = 0; i < weaponsArray.Count; i++)
                {
                    if (!(weaponsArray[i] is Dictionary<string, object> wObj))
                    {
                        continue;
                    }

                    var w = new WeaponDefinitionData();
                    if (SimpleJsonCodec.TryGetString(wObj, "weaponId", out string wId)) w.weaponId = wId;
                    if (SimpleJsonCodec.TryGetString(wObj, "displayName", out string dName)) w.displayName = dName;
                    if (SimpleJsonCodec.TryGetString(wObj, "slot", out string slot)) w.slot = slot;
                    if (SimpleJsonCodec.TryGetString(wObj, "weaponClass", out string wClass)) w.weaponClass = wClass;
                    if (SimpleJsonCodec.TryGetString(wObj, "ammoItemId", out string ammoId)) w.ammoItemId = ammoId;
                    if (SimpleJsonCodec.TryGetInt(wObj, "damage", out int dmg)) w.damage = dmg;
                    if (SimpleJsonCodec.TryGetInt(wObj, "pelletCount", out int pellets)) w.pelletCount = pellets;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "rangeMeters", out float range)) w.rangeMeters = range;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "cooldownSeconds", out float cd)) w.cooldownSeconds = cd;
                    if (SimpleJsonCodec.TryGetInt(wObj, "magazineCapacity", out int mag)) w.magazineCapacity = mag;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "reloadSeconds", out float reload)) w.reloadSeconds = reload;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "armStaminaCost", out float stam)) w.armStaminaCost = stam;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "spreadHipDegrees", out float sHip)) w.spreadHipDegrees = sHip;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "spreadAdsDegrees", out float sAds)) w.spreadAdsDegrees = sAds;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "recoilScale", out float rec)) w.recoilScale = rec;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "noiseRadiusMeters", out float nRad)) w.noiseRadiusMeters = nRad;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "noiseIntensity", out float nInt)) w.noiseIntensity = nInt;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "weightKg", out float wt)) w.weightKg = wt;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "meleeArcMinDot", out float arcDot)) w.meleeArcMinDot = arcDot;
                    if (SimpleJsonCodec.TryGetInt(wObj, "meleeMaxTargets", out int maxTargets)) w.meleeMaxTargets = maxTargets;
                    if (SimpleJsonCodec.TryGetString(wObj, "defaultFireMode", out string defMode)) w.defaultFireMode = defMode;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "fullAutoCooldownSeconds", out float faCd)) w.fullAutoCooldownSeconds = faCd;
                    if (SimpleJsonCodec.TryGetInt(wObj, "burstCount", out int burstCnt)) w.burstCount = burstCnt;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "burstShotIntervalSeconds", out float burstInt)) w.burstShotIntervalSeconds = burstInt;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "burstCooldownSeconds", out float burstCd)) w.burstCooldownSeconds = burstCd;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "fullAutoSpreadMultiplier", out float faSpread)) w.fullAutoSpreadMultiplier = faSpread;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "fullAutoRecoilMultiplier", out float faRecoil)) w.fullAutoRecoilMultiplier = faRecoil;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "sustainedBloomPerShotDegrees", out float bloomShot)) w.sustainedBloomPerShotDegrees = bloomShot;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "maxSustainedBloomDegrees", out float bloomMax)) w.maxSustainedBloomDegrees = bloomMax;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "bloomDecayPerSecondDegrees", out float bloomDecay)) w.bloomDecayPerSecondDegrees = bloomDecay;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "effectiveRangeMeters", out float effRange)) w.effectiveRangeMeters = effRange;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "maxBallisticRangeMeters", out float maxBallRange)) w.maxBallisticRangeMeters = maxBallRange;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "muzzleVelocityMps", out float muzzleVel)) w.muzzleVelocityMps = muzzleVel;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "bulletDropGravityScale", out float gravScale)) w.bulletDropGravityScale = gravScale;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "zeroingRangeMeters", out float zeroRange)) w.zeroingRangeMeters = zeroRange;
                    if (SimpleJsonCodec.TryGetFloat(wObj, "minDamageFalloffMultiplier", out float minFalloff)) w.minDamageFalloffMultiplier = minFalloff;
                    if (SimpleJsonCodec.TryGetInt(wObj, "extendedMagazineBonusOverride", out int extMagOverride)) w.extendedMagazineBonusOverride = extMagOverride;

                    if (SimpleJsonCodec.TryGetArray(wObj, "supportedFireModes", out List<object> fmArray))
                    {
                        for (int j = 0; j < fmArray.Count; j++)
                        {
                            if (fmArray[j] is string s && !string.IsNullOrWhiteSpace(s))
                            {
                                w.supportedFireModes.Add(s.Trim());
                            }
                        }
                    }

                    if (SimpleJsonCodec.TryGetArray(wObj, "supportedAttachments", out List<object> attArray))
                    {
                        for (int j = 0; j < attArray.Count; j++)
                        {
                            if (attArray[j] is string s && !string.IsNullOrWhiteSpace(s))
                            {
                                w.supportedAttachments.Add(s.Trim());
                            }
                        }
                    }

                    data.weapons.Add(w);
                }
            }

            if (SimpleJsonCodec.TryGetArray(root, "attachments", out List<object> attachmentsArray))
            {
                for (int i = 0; i < attachmentsArray.Count; i++)
                {
                    if (!(attachmentsArray[i] is Dictionary<string, object> aObj))
                    {
                        continue;
                    }

                    var a = new WeaponAttachmentDefinitionData();
                    if (SimpleJsonCodec.TryGetString(aObj, "itemId", out string itemId)) a.itemId = itemId;
                    if (SimpleJsonCodec.TryGetString(aObj, "flag", out string flag)) a.flag = flag;
                    if (SimpleJsonCodec.TryGetString(aObj, "modSlot", out string modSlot)) a.modSlot = modSlot;
                    if (SimpleJsonCodec.TryGetString(aObj, "displayName", out string dName)) a.displayName = dName;
                    if (SimpleJsonCodec.TryGetFloat(aObj, "weightKg", out float wt)) a.weightKg = wt;
                    if (SimpleJsonCodec.TryGetFloat(aObj, "noiseRadiusMultiplier", out float nr)) a.noiseRadiusMultiplier = nr;
                    if (SimpleJsonCodec.TryGetFloat(aObj, "noiseIntensityMultiplier", out float ni)) a.noiseIntensityMultiplier = ni;
                    if (SimpleJsonCodec.TryGetFloat(aObj, "spreadHipMultiplier", out float sh)) a.spreadHipMultiplier = sh;
                    if (SimpleJsonCodec.TryGetFloat(aObj, "spreadAdsMultiplier", out float sa)) a.spreadAdsMultiplier = sa;
                    if (SimpleJsonCodec.TryGetFloat(aObj, "recoilMultiplier", out float rc)) a.recoilMultiplier = rc;
                    if (SimpleJsonCodec.TryGetFloat(aObj, "reloadSecondsMultiplier", out float rl)) a.reloadSecondsMultiplier = rl;
                    if (SimpleJsonCodec.TryGetInt(aObj, "extraMagazineMinBonus", out int mb)) a.extraMagazineMinBonus = mb;
                    if (SimpleJsonCodec.TryGetFloat(aObj, "extraMagazineRatio", out float mr)) a.extraMagazineRatio = mr;
                    if (SimpleJsonCodec.TryGetFloat(aObj, "tacticalLightRangeMultiplier", out float tr)) a.tacticalLightRangeMultiplier = tr;
                    if (SimpleJsonCodec.TryGetFloat(aObj, "tacticalLightDrainMultiplier", out float td)) a.tacticalLightDrainMultiplier = td;
                    if (SimpleJsonCodec.TryGetFloat(aObj, "muzzleVelocityMultiplier", out float mvm)) a.muzzleVelocityMultiplier = mvm;
                    if (SimpleJsonCodec.TryGetFloat(aObj, "bloomMultiplier", out float blm)) a.bloomMultiplier = blm;
                    if (SimpleJsonCodec.TryGetFloat(aObj, "adsZoomFovDropDegrees", out float zfd)) a.adsZoomFovDropDegrees = zfd;
                    if (SimpleJsonCodec.TryGetFloat(aObj, "adsSpeedMultiplier", out float asp)) a.adsSpeedMultiplier = asp;
                    if (SimpleJsonCodec.TryGetFloat(aObj, "crouchRecoilMultiplier", out float crm)) a.crouchRecoilMultiplier = crm;
                    if (SimpleJsonCodec.TryGetFloat(aObj, "crouchSpreadMultiplier", out float csm)) a.crouchSpreadMultiplier = csm;
                    if (SimpleJsonCodec.TryGetFloat(aObj, "crouchBloomMultiplier", out float cbm)) a.crouchBloomMultiplier = cbm;
                    if (SimpleJsonCodec.TryGetFloat(aObj, "armStaminaCostMultiplier", out float ascm)) a.armStaminaCostMultiplier = ascm;
                    data.attachments.Add(a);
                }
            }

            try
            {
                config = FromData(data);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static WeaponCatalogConfig Default()
        {
            var data = new WeaponCatalogConfigData
            {
                weapons = new List<WeaponDefinitionData>
                {
                    new WeaponDefinitionData
                    {
                        weaponId = "melee_combat_knife",
                        displayName = "Kampfmesser",
                        slot = "Melee",
                        weaponClass = "MeleeLight",
                        ammoItemId = "",
                        damage = 22,
                        pelletCount = 1,
                        rangeMeters = 1.85f,
                        cooldownSeconds = 0.34f,
                        magazineCapacity = 0,
                        reloadSeconds = 0f,
                        armStaminaCost = 9.0f,
                        spreadHipDegrees = 0f,
                        spreadAdsDegrees = 0f,
                        recoilScale = 0.7f,
                        noiseRadiusMeters = 4.5f,
                        noiseIntensity = 0.22f,
                        weightKg = 0.45f,
                        meleeArcMinDot = 0.45f,
                        meleeMaxTargets = 1,
                        sustainedBloomPerShotDegrees = 0f,
                        maxSustainedBloomDegrees = 0f,
                        bloomDecayPerSecondDegrees = 0f
                    },
                    new WeaponDefinitionData
                    {
                        weaponId = "melee_police_baton",
                        displayName = "Taktischer Schlagstock",
                        slot = "Melee",
                        weaponClass = "MeleeLight",
                        ammoItemId = "",
                        damage = 26,
                        pelletCount = 1,
                        rangeMeters = 2.05f,
                        cooldownSeconds = 0.42f,
                        magazineCapacity = 0,
                        reloadSeconds = 0f,
                        armStaminaCost = 11.0f,
                        spreadHipDegrees = 0f,
                        spreadAdsDegrees = 0f,
                        recoilScale = 0.8f,
                        noiseRadiusMeters = 5.2f,
                        noiseIntensity = 0.26f,
                        weightKg = 0.75f,
                        meleeArcMinDot = 0.30f,
                        meleeMaxTargets = 1,
                        sustainedBloomPerShotDegrees = 0f,
                        maxSustainedBloomDegrees = 0f,
                        bloomDecayPerSecondDegrees = 0f
                    },
                    new WeaponDefinitionData
                    {
                        weaponId = "melee_machete",
                        displayName = "Machete",
                        slot = "Melee",
                        weaponClass = "MeleeLight",
                        ammoItemId = "",
                        damage = 32,
                        pelletCount = 1,
                        rangeMeters = 2.25f,
                        cooldownSeconds = 0.48f,
                        magazineCapacity = 0,
                        reloadSeconds = 0f,
                        armStaminaCost = 15.0f,
                        spreadHipDegrees = 0f,
                        spreadAdsDegrees = 0f,
                        recoilScale = 0.95f,
                        noiseRadiusMeters = 6.2f,
                        noiseIntensity = 0.31f,
                        weightKg = 1.10f,
                        meleeArcMinDot = 0.22f,
                        meleeMaxTargets = 1,
                        sustainedBloomPerShotDegrees = 0f,
                        maxSustainedBloomDegrees = 0f,
                        bloomDecayPerSecondDegrees = 0f
                    },
                    new WeaponDefinitionData
                    {
                        weaponId = "melee_crowbar",
                        displayName = "Brechstange",
                        slot = "Melee",
                        weaponClass = "MeleeHeavy",
                        ammoItemId = "",
                        damage = 34,
                        pelletCount = 1,
                        rangeMeters = 2.40f,
                        cooldownSeconds = 0.60f,
                        magazineCapacity = 0,
                        reloadSeconds = 0f,
                        armStaminaCost = 20.0f,
                        spreadHipDegrees = 0f,
                        spreadAdsDegrees = 0f,
                        recoilScale = 1.0f,
                        noiseRadiusMeters = 7.0f,
                        noiseIntensity = 0.35f,
                        weightKg = 1.80f,
                        meleeArcMinDot = 0.25f,
                        meleeMaxTargets = 1,
                        sustainedBloomPerShotDegrees = 0f,
                        maxSustainedBloomDegrees = 0f,
                        bloomDecayPerSecondDegrees = 0f
                    },
                    new WeaponDefinitionData
                    {
                        weaponId = "melee_pipe_wrench",
                        displayName = "Schwere Rohrzange",
                        slot = "Melee",
                        weaponClass = "MeleeHeavy",
                        ammoItemId = "",
                        damage = 44,
                        pelletCount = 1,
                        rangeMeters = 2.15f,
                        cooldownSeconds = 0.68f,
                        magazineCapacity = 0,
                        reloadSeconds = 0f,
                        armStaminaCost = 23.0f,
                        spreadHipDegrees = 0f,
                        spreadAdsDegrees = 0f,
                        recoilScale = 1.2f,
                        noiseRadiusMeters = 7.6f,
                        noiseIntensity = 0.39f,
                        weightKg = 2.15f,
                        meleeArcMinDot = 0.32f,
                        meleeMaxTargets = 1,
                        sustainedBloomPerShotDegrees = 0f,
                        maxSustainedBloomDegrees = 0f,
                        bloomDecayPerSecondDegrees = 0f
                    },
                    new WeaponDefinitionData
                    {
                        weaponId = "melee_baseball_bat",
                        displayName = "Baseballschläger",
                        slot = "Melee",
                        weaponClass = "MeleeHeavy",
                        ammoItemId = "",
                        damage = 40,
                        pelletCount = 1,
                        rangeMeters = 2.60f,
                        cooldownSeconds = 0.66f,
                        magazineCapacity = 0,
                        reloadSeconds = 0f,
                        armStaminaCost = 22.0f,
                        spreadHipDegrees = 0f,
                        spreadAdsDegrees = 0f,
                        recoilScale = 1.15f,
                        noiseRadiusMeters = 8.0f,
                        noiseIntensity = 0.40f,
                        weightKg = 1.55f,
                        meleeArcMinDot = 0.15f,
                        meleeMaxTargets = 2,
                        sustainedBloomPerShotDegrees = 0f,
                        maxSustainedBloomDegrees = 0f,
                        bloomDecayPerSecondDegrees = 0f
                    },
                    new WeaponDefinitionData
                    {
                        weaponId = "melee_fire_axe",
                        displayName = "Feuerwehraxt",
                        slot = "Melee",
                        weaponClass = "MeleeHeavy",
                        ammoItemId = "",
                        damage = 58,
                        pelletCount = 1,
                        rangeMeters = 2.75f,
                        cooldownSeconds = 0.92f,
                        magazineCapacity = 0,
                        reloadSeconds = 0f,
                        armStaminaCost = 32.0f,
                        spreadHipDegrees = 0f,
                        spreadAdsDegrees = 0f,
                        recoilScale = 1.4f,
                        noiseRadiusMeters = 9.0f,
                        noiseIntensity = 0.45f,
                        weightKg = 2.65f,
                        meleeArcMinDot = 0.15f,
                        meleeMaxTargets = 2,
                        sustainedBloomPerShotDegrees = 0f,
                        maxSustainedBloomDegrees = 0f,
                        bloomDecayPerSecondDegrees = 0f
                    },
                    new WeaponDefinitionData
                    {
                        weaponId = "melee_sledgehammer",
                        displayName = "Vorschlaghammer",
                        slot = "Melee",
                        weaponClass = "MeleeHeavy",
                        ammoItemId = "",
                        damage = 86,
                        pelletCount = 1,
                        rangeMeters = 2.95f,
                        cooldownSeconds = 1.24f,
                        magazineCapacity = 0,
                        reloadSeconds = 0f,
                        armStaminaCost = 44.0f,
                        spreadHipDegrees = 0f,
                        spreadAdsDegrees = 0f,
                        recoilScale = 1.75f,
                        noiseRadiusMeters = 11.5f,
                        noiseIntensity = 0.56f,
                        weightKg = 4.20f,
                        meleeArcMinDot = 0.10f,
                        meleeMaxTargets = 2,
                        sustainedBloomPerShotDegrees = 0f,
                        maxSustainedBloomDegrees = 0f,
                        bloomDecayPerSecondDegrees = 0f
                    },
                    new WeaponDefinitionData
                    {
                        weaponId = "gun_pistol_9mm",
                        displayName = "9mm Pistole",
                        slot = "Firearm",
                        weaponClass = "Pistol",
                        ammoItemId = "ammo_9mm",
                        damage = 45,
                        pelletCount = 1,
                        rangeMeters = 35.0f,
                        effectiveRangeMeters = 35.0f,
                        maxBallisticRangeMeters = 120.0f,
                        muzzleVelocityMps = 360.0f,
                        bulletDropGravityScale = 1.0f,
                        zeroingRangeMeters = 25.0f,
                        minDamageFalloffMultiplier = 0.45f,
                        cooldownSeconds = 0.26f,
                        magazineCapacity = 12,
                        reloadSeconds = 1.5f,
                        armStaminaCost = 0f,
                        spreadHipDegrees = 3.2f,
                        spreadAdsDegrees = 0.9f,
                        recoilScale = 1.0f,
                        noiseRadiusMeters = 44.0f,
                        noiseIntensity = 1.0f,
                        weightKg = 1.15f,
                        supportedAttachments = new List<string> { "Suppressor", "MuzzleBrake", "Optic", "ExtendedMagazine", "QuickMag", "TacticalLight", "LaserSight" },
                        supportedFireModes = new List<string> { "Semi" },
                        defaultFireMode = "Semi",
                        fullAutoCooldownSeconds = 0.26f,
                        burstCount = 3,
                        burstShotIntervalSeconds = 0f,
                        burstCooldownSeconds = 0f,
                        fullAutoSpreadMultiplier = 1.0f,
                        fullAutoRecoilMultiplier = 1.0f,
                        sustainedBloomPerShotDegrees = 0.35f,
                        maxSustainedBloomDegrees = 1.8f,
                        bloomDecayPerSecondDegrees = 4.5f
                    },
                    new WeaponDefinitionData
                    {
                        weaponId = "gun_smg_9mm",
                        displayName = "9mm Maschinenpistole",
                        slot = "Firearm",
                        weaponClass = "Smg",
                        ammoItemId = "ammo_9mm",
                        damage = 32,
                        pelletCount = 1,
                        rangeMeters = 45.0f,
                        effectiveRangeMeters = 45.0f,
                        maxBallisticRangeMeters = 150.0f,
                        muzzleVelocityMps = 405.0f,
                        bulletDropGravityScale = 1.0f,
                        zeroingRangeMeters = 30.0f,
                        minDamageFalloffMultiplier = 0.45f,
                        cooldownSeconds = 0.13f,
                        magazineCapacity = 28,
                        reloadSeconds = 1.95f,
                        armStaminaCost = 1.0f,
                        spreadHipDegrees = 4.2f,
                        spreadAdsDegrees = 1.4f,
                        recoilScale = 0.85f,
                        noiseRadiusMeters = 40.0f,
                        noiseIntensity = 0.92f,
                        weightKg = 2.35f,
                        supportedAttachments = new List<string> { "Suppressor", "MuzzleBrake", "Optic", "ExtendedMagazine", "QuickMag", "TacticalLight", "LaserSight", "VerticalGrip", "TacticalStock" },
                        supportedFireModes = new List<string> { "Semi", "Burst", "FullAuto" },
                        defaultFireMode = "FullAuto",
                        fullAutoCooldownSeconds = 0.105f,
                        burstCount = 3,
                        burstShotIntervalSeconds = 0.095f,
                        burstCooldownSeconds = 0.26f,
                        fullAutoSpreadMultiplier = 1.28f,
                        fullAutoRecoilMultiplier = 1.18f,
                        sustainedBloomPerShotDegrees = 0.55f,
                        maxSustainedBloomDegrees = 4.2f,
                        bloomDecayPerSecondDegrees = 5.5f
                    },
                    new WeaponDefinitionData
                    {
                        weaponId = "gun_shotgun_12g",
                        displayName = "12G Pump-Action Schrotflinte",
                        slot = "Firearm",
                        weaponClass = "Shotgun",
                        ammoItemId = "ammo_12g",
                        damage = 18,
                        pelletCount = 8,
                        rangeMeters = 18.0f,
                        effectiveRangeMeters = 18.0f,
                        maxBallisticRangeMeters = 65.0f,
                        muzzleVelocityMps = 380.0f,
                        bulletDropGravityScale = 1.6f,
                        zeroingRangeMeters = 18.0f,
                        minDamageFalloffMultiplier = 0.25f,
                        cooldownSeconds = 0.82f,
                        magazineCapacity = 6,
                        reloadSeconds = 2.45f,
                        armStaminaCost = 4.5f,
                        spreadHipDegrees = 7.5f,
                        spreadAdsDegrees = 4.8f,
                        recoilScale = 2.1f,
                        noiseRadiusMeters = 58.0f,
                        noiseIntensity = 1.0f,
                        weightKg = 3.20f,
                        supportedAttachments = new List<string> { "MuzzleBrake", "Optic", "ExtendedMagazine", "TacticalLight", "LaserSight", "VerticalGrip", "TacticalStock" },
                        supportedFireModes = new List<string> { "Semi" },
                        defaultFireMode = "Semi",
                        fullAutoCooldownSeconds = 0.82f,
                        burstCount = 3,
                        burstShotIntervalSeconds = 0f,
                        burstCooldownSeconds = 0f,
                        fullAutoSpreadMultiplier = 1.0f,
                        fullAutoRecoilMultiplier = 1.0f,
                        sustainedBloomPerShotDegrees = 0.60f,
                        maxSustainedBloomDegrees = 1.8f,
                        bloomDecayPerSecondDegrees = 3.5f
                    },
                    new WeaponDefinitionData
                    {
                        weaponId = "gun_carbine_556",
                        displayName = "5.56 Karabiner",
                        slot = "Firearm",
                        weaponClass = "Carbine",
                        ammoItemId = "ammo_556",
                        damage = 56,
                        pelletCount = 1,
                        rangeMeters = 110.0f,
                        effectiveRangeMeters = 110.0f,
                        maxBallisticRangeMeters = 300.0f,
                        muzzleVelocityMps = 860.0f,
                        bulletDropGravityScale = 1.0f,
                        zeroingRangeMeters = 50.0f,
                        minDamageFalloffMultiplier = 0.60f,
                        cooldownSeconds = 0.19f,
                        magazineCapacity = 24,
                        reloadSeconds = 2.15f,
                        armStaminaCost = 2.5f,
                        spreadHipDegrees = 3.8f,
                        spreadAdsDegrees = 0.55f,
                        recoilScale = 1.35f,
                        noiseRadiusMeters = 52.0f,
                        noiseIntensity = 1.0f,
                        weightKg = 3.05f,
                        supportedAttachments = new List<string> { "Suppressor", "MuzzleBrake", "Optic", "Scope3x", "ExtendedMagazine", "QuickMag", "TacticalLight", "LaserSight", "VerticalGrip", "TacticalStock" },
                        supportedFireModes = new List<string> { "Semi", "FullAuto" },
                        defaultFireMode = "Semi",
                        fullAutoCooldownSeconds = 0.145f,
                        burstCount = 3,
                        burstShotIntervalSeconds = 0.12f,
                        burstCooldownSeconds = 0.32f,
                        fullAutoSpreadMultiplier = 1.45f,
                        fullAutoRecoilMultiplier = 1.32f,
                        sustainedBloomPerShotDegrees = 0.45f,
                        maxSustainedBloomDegrees = 5.0f,
                        bloomDecayPerSecondDegrees = 4.2f
                    },
                    new WeaponDefinitionData
                    {
                        weaponId = "gun_dmr_sks",
                        displayName = "7.62 SKS",
                        slot = "Firearm",
                        weaponClass = "Dmr",
                        ammoItemId = "ammo_762",
                        damage = 68,
                        pelletCount = 1,
                        rangeMeters = 165.0f,
                        effectiveRangeMeters = 165.0f,
                        maxBallisticRangeMeters = 420.0f,
                        muzzleVelocityMps = 760.0f,
                        bulletDropGravityScale = 1.0f,
                        zeroingRangeMeters = 100.0f,
                        minDamageFalloffMultiplier = 0.70f,
                        cooldownSeconds = 0.28f,
                        magazineCapacity = 10,
                        extendedMagazineBonusOverride = 5,
                        reloadSeconds = 2.35f,
                        armStaminaCost = 3.0f,
                        spreadHipDegrees = 4.6f,
                        spreadAdsDegrees = 0.35f,
                        recoilScale = 1.65f,
                        noiseRadiusMeters = 58.0f,
                        noiseIntensity = 1.0f,
                        weightKg = 3.75f,
                        supportedAttachments = new List<string> { "Suppressor", "MuzzleBrake", "Optic", "Scope3x", "Scope6x", "ExtendedMagazine", "QuickMag", "TacticalLight", "VerticalGrip", "Bipod", "TacticalStock" },
                        supportedFireModes = new List<string> { "Semi" },
                        defaultFireMode = "Semi",
                        fullAutoCooldownSeconds = 0.28f,
                        burstCount = 3,
                        burstShotIntervalSeconds = 0f,
                        burstCooldownSeconds = 0f,
                        fullAutoSpreadMultiplier = 1.0f,
                        fullAutoRecoilMultiplier = 1.0f,
                        sustainedBloomPerShotDegrees = 0.48f,
                        maxSustainedBloomDegrees = 3.4f,
                        bloomDecayPerSecondDegrees = 4.0f
                    },
                    new WeaponDefinitionData
                    {
                        weaponId = "gun_sniper_308",
                        displayName = ".308 AWP",
                        slot = "Firearm",
                        weaponClass = "Sniper",
                        ammoItemId = "ammo_308",
                        damage = 112,
                        pelletCount = 1,
                        rangeMeters = 260.0f,
                        effectiveRangeMeters = 260.0f,
                        maxBallisticRangeMeters = 580.0f,
                        muzzleVelocityMps = 920.0f,
                        bulletDropGravityScale = 1.0f,
                        zeroingRangeMeters = 100.0f,
                        minDamageFalloffMultiplier = 0.80f,
                        cooldownSeconds = 1.35f,
                        magazineCapacity = 5,
                        reloadSeconds = 2.85f,
                        armStaminaCost = 5.5f,
                        spreadHipDegrees = 6.8f,
                        spreadAdsDegrees = 0.12f,
                        recoilScale = 2.45f,
                        noiseRadiusMeters = 72.0f,
                        noiseIntensity = 1.0f,
                        weightKg = 4.45f,
                        supportedAttachments = new List<string> { "Suppressor", "MuzzleBrake", "Optic", "Scope3x", "Scope6x", "ExtendedMagazine", "QuickMag", "TacticalLight", "Bipod", "TacticalStock" },
                        supportedFireModes = new List<string> { "Semi" },
                        defaultFireMode = "Semi",
                        fullAutoCooldownSeconds = 1.35f,
                        burstCount = 3,
                        burstShotIntervalSeconds = 0f,
                        burstCooldownSeconds = 0f,
                        fullAutoSpreadMultiplier = 1.0f,
                        fullAutoRecoilMultiplier = 1.0f,
                        sustainedBloomPerShotDegrees = 0.35f,
                        maxSustainedBloomDegrees = 1.8f,
                        bloomDecayPerSecondDegrees = 3.2f
                    }
                },
                attachments = new List<WeaponAttachmentDefinitionData>
                {
                    new WeaponAttachmentDefinitionData
                    {
                        itemId = "mod_suppressor",
                        flag = "Suppressor",
                        modSlot = "Muzzle",
                        displayName = "Schalldämpfer",
                        weightKg = 0.32f,
                        noiseRadiusMultiplier = 0.35f,
                        noiseIntensityMultiplier = 0.45f,
                        spreadHipMultiplier = 1.0f,
                        spreadAdsMultiplier = 0.95f,
                        recoilMultiplier = 0.90f,
                        reloadSecondsMultiplier = 1.0f,
                        muzzleVelocityMultiplier = 0.95f
                    },
                    new WeaponAttachmentDefinitionData
                    {
                        itemId = "mod_muzzle_brake",
                        flag = "MuzzleBrake",
                        modSlot = "Muzzle",
                        displayName = "Kompensator",
                        weightKg = 0.24f,
                        noiseRadiusMultiplier = 1.18f,
                        noiseIntensityMultiplier = 1.08f,
                        recoilMultiplier = 0.72f,
                        bloomMultiplier = 0.80f
                    },
                    new WeaponAttachmentDefinitionData
                    {
                        itemId = "mod_red_dot",
                        flag = "Optic",
                        modSlot = "Optic",
                        displayName = "Rotpunktvisier",
                        weightKg = 0.22f,
                        spreadHipMultiplier = 0.90f,
                        spreadAdsMultiplier = 0.55f,
                        recoilMultiplier = 0.92f,
                        adsZoomFovDropDegrees = 18.0f,
                        adsSpeedMultiplier = 1.15f
                    },
                    new WeaponAttachmentDefinitionData
                    {
                        itemId = "mod_scope_3x",
                        flag = "Scope3x",
                        modSlot = "Optic",
                        displayName = "3× Taktik-Zielfernrohr",
                        weightKg = 0.42f,
                        spreadHipMultiplier = 1.02f,
                        spreadAdsMultiplier = 0.38f,
                        recoilMultiplier = 0.96f,
                        adsZoomFovDropDegrees = 30.0f,
                        adsSpeedMultiplier = 0.88f
                    },
                    new WeaponAttachmentDefinitionData
                    {
                        itemId = "mod_scope_6x",
                        flag = "Scope6x",
                        modSlot = "Optic",
                        displayName = "6× Scharfschützen-Optik",
                        weightKg = 0.62f,
                        spreadHipMultiplier = 1.06f,
                        spreadAdsMultiplier = 0.22f,
                        recoilMultiplier = 0.98f,
                        adsZoomFovDropDegrees = 44.0f,
                        adsSpeedMultiplier = 0.78f
                    },
                    new WeaponAttachmentDefinitionData
                    {
                        itemId = "mod_extended_mag",
                        flag = "ExtendedMagazine",
                        modSlot = "Magazine",
                        displayName = "Erweitertes Magazin",
                        weightKg = 0.28f,
                        recoilMultiplier = 1.02f,
                        reloadSecondsMultiplier = 1.12f,
                        extraMagazineMinBonus = 3,
                        extraMagazineRatio = 0.3334f
                    },
                    new WeaponAttachmentDefinitionData
                    {
                        itemId = "mod_quick_mag",
                        flag = "QuickMag",
                        modSlot = "Magazine",
                        displayName = "Schnellwechsel-Magazin",
                        weightKg = 0.20f,
                        reloadSecondsMultiplier = 0.75f
                    },
                    new WeaponAttachmentDefinitionData
                    {
                        itemId = "mod_tactical_light",
                        flag = "TacticalLight",
                        modSlot = "Rail",
                        displayName = "Taktische Waffenlampe",
                        weightKg = 0.18f,
                        spreadHipMultiplier = 0.96f,
                        recoilMultiplier = 0.95f,
                        tacticalLightRangeMultiplier = 1.35f,
                        tacticalLightDrainMultiplier = 0.75f
                    },
                    new WeaponAttachmentDefinitionData
                    {
                        itemId = "mod_laser_sight",
                        flag = "LaserSight",
                        modSlot = "Rail",
                        displayName = "Taktischer Ziel-Laser",
                        weightKg = 0.16f,
                        spreadHipMultiplier = 0.68f,
                        bloomMultiplier = 0.88f,
                        recoilMultiplier = 0.96f
                    },
                    new WeaponAttachmentDefinitionData
                    {
                        itemId = "mod_vertical_grip",
                        flag = "VerticalGrip",
                        modSlot = "Underbarrel",
                        displayName = "Vertikaler Frontgriff",
                        weightKg = 0.24f,
                        recoilMultiplier = 0.82f,
                        spreadHipMultiplier = 0.85f,
                        bloomMultiplier = 0.85f
                    },
                    new WeaponAttachmentDefinitionData
                    {
                        itemId = "mod_bipod",
                        flag = "Bipod",
                        modSlot = "Underbarrel",
                        displayName = "Klapp-Zweibein",
                        weightKg = 0.55f,
                        adsSpeedMultiplier = 0.94f,
                        crouchRecoilMultiplier = 0.55f,
                        crouchSpreadMultiplier = 0.50f,
                        crouchBloomMultiplier = 0.50f
                    },
                    new WeaponAttachmentDefinitionData
                    {
                        itemId = "mod_tactical_stock",
                        flag = "TacticalStock",
                        modSlot = "Stock",
                        displayName = "Taktischer Schaft",
                        weightKg = 0.38f,
                        recoilMultiplier = 0.86f,
                        spreadAdsMultiplier = 0.88f,
                        adsSpeedMultiplier = 1.12f,
                        armStaminaCostMultiplier = 0.85f
                    }
                }
            };

            return FromData(data);
        }

        public static WeaponAttachmentFlags[] GetSingleFlags() => new[]
        {
            WeaponAttachmentFlags.Suppressor,
            WeaponAttachmentFlags.MuzzleBrake,
            WeaponAttachmentFlags.Optic,
            WeaponAttachmentFlags.Scope3x,
            WeaponAttachmentFlags.Scope6x,
            WeaponAttachmentFlags.ExtendedMagazine,
            WeaponAttachmentFlags.QuickMag,
            WeaponAttachmentFlags.TacticalLight,
            WeaponAttachmentFlags.LaserSight,
            WeaponAttachmentFlags.VerticalGrip,
            WeaponAttachmentFlags.Bipod,
            WeaponAttachmentFlags.TacticalStock
        };
    }

    public sealed class WeaponModdingActionResult
    {
        public bool Succeeded { get; }
        public WeaponModFailureReason FailureReason { get; }
        public string MessageDe { get; }
        public string WeaponId { get; }
        public WeaponAttachmentFlags AttachmentsAfter { get; }
        public IReadOnlyList<string> ReturnedModItemIds { get; }

        public WeaponModdingActionResult(
            bool succeeded,
            WeaponModFailureReason failureReason,
            string messageDe,
            string weaponId,
            WeaponAttachmentFlags attachmentsAfter,
            IReadOnlyList<string> returnedModItemIds = null)
        {
            Succeeded = succeeded;
            FailureReason = failureReason;
            MessageDe = messageDe ?? string.Empty;
            WeaponId = weaponId ?? string.Empty;
            AttachmentsAfter = attachmentsAfter;
            ReturnedModItemIds = returnedModItemIds ?? Array.Empty<string>();
        }
    }

    public sealed class RaidWeaponModdingActionResult
    {
        public bool Succeeded { get; }
        public WeaponModFailureReason FailureReason { get; }
        public string MessageDe { get; }
        public string WeaponId { get; }
        public RaidModWeaponTarget Target { get; }
        public string TargetInstanceId { get; }
        public WeaponAttachmentFlags AttachmentsAfter { get; }
        public IReadOnlyList<string> ReturnedModItemIds { get; }
        public int MagOverflowRounds { get; }
        public bool ReloadCancelled { get; }
        public bool AffectedActiveFirearm { get; }

        public RaidWeaponModdingActionResult(
            bool succeeded,
            WeaponModFailureReason failureReason,
            string messageDe,
            string weaponId,
            RaidModWeaponTarget target,
            string targetInstanceId,
            WeaponAttachmentFlags attachmentsAfter,
            IReadOnlyList<string> returnedModItemIds = null,
            int magOverflowRounds = 0,
            bool reloadCancelled = false,
            bool affectedActiveFirearm = false)
        {
            Succeeded = succeeded;
            FailureReason = failureReason;
            MessageDe = messageDe ?? string.Empty;
            WeaponId = weaponId ?? string.Empty;
            Target = target;
            TargetInstanceId = targetInstanceId ?? string.Empty;
            AttachmentsAfter = attachmentsAfter;
            ReturnedModItemIds = returnedModItemIds ?? Array.Empty<string>();
            MagOverflowRounds = Math.Max(0, magOverflowRounds);
            ReloadCancelled = reloadCancelled;
            AffectedActiveFirearm = affectedActiveFirearm;
        }
    }

    /// <summary>
    /// Pure deterministic weapon selection and attachment modding service.
    /// Guarantees atomic StashGrid transfers, compatibility validation, and clean incompatible-mod return on swap.
    /// </summary>
    public static class WeaponModdingService
    {
        public static WeaponModdingActionResult TryAttachMod(
            HubRaidSession session,
            string modItemId,
            WeaponCatalogConfig weaponCatalogOverride = null)
        {
            if (session == null || session.Phase != GameLoopPhase.Hub)
            {
                return Fail(WeaponModFailureReason.InvalidSessionOrPhase, "Modding ist nur im Bunker-Hub verfügbar.");
            }

            PlayerProfileState profile = session.Profile;
            WeaponCatalogConfig catalog = weaponCatalogOverride ?? session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            int targetSlot = catalog.TryGetWeapon(profile.SelectedSlot2WeaponId, out WeaponDefinition d2) && d2.Slot == ActiveWeaponSlot.Firearm
                ? 1
                : (catalog.TryGetWeapon(profile.SelectedSlot1WeaponId, out WeaponDefinition d1) && d1.Slot == ActiveWeaponSlot.Firearm ? 0 : 1);
            return TryAttachModToSlot(session, targetSlot, modItemId, catalog);
        }

        public static WeaponModdingActionResult TryAttachModToSlot(
            HubRaidSession session,
            int slotIndex,
            string modItemId,
            WeaponCatalogConfig weaponCatalogOverride = null)
        {
            if (session == null || session.Phase != GameLoopPhase.Hub)
            {
                return Fail(WeaponModFailureReason.InvalidSessionOrPhase, "Modding ist nur im Bunker-Hub verfügbar.");
            }

            if (slotIndex != 0 && slotIndex != 1)
            {
                return Fail(WeaponModFailureReason.InvalidWeaponSlot, "Ungültiger Waffenslot.");
            }

            WeaponCatalogConfig catalog = weaponCatalogOverride ?? session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            PlayerProfileState profile = session.Profile;
            profile.ReconcileStashGridWithLegacyContainer();

            if (string.IsNullOrWhiteSpace(modItemId) ||
                !catalog.TryGetAttachmentByItemId(modItemId.Trim(), out WeaponAttachmentDefinition att))
            {
                return Fail(WeaponModFailureReason.UnknownModItem, "Unbekanntes Waffen-Attachment.");
            }

            string firearmId = profile.GetSelectedWeaponIdInSlot(slotIndex);
            WeaponAttachmentFlags currentAtt = profile.GetEquippedAttachmentsInSlot(slotIndex);
            if (string.IsNullOrWhiteSpace(firearmId) ||
                !catalog.TryGetWeapon(firearmId, out WeaponDefinition weapon) ||
                weapon.Slot != ActiveWeaponSlot.Firearm)
            {
                return Fail(WeaponModFailureReason.NoFirearmSelected, "Keine gültige Schusswaffe ausgewählt.");
            }

            if (profile.Stash.GetCount(weapon.WeaponId) <= 0)
            {
                return Fail(WeaponModFailureReason.WeaponNotOwnedInStash,
                    string.Format(CultureInfo.InvariantCulture, "Ausgewählte Waffe '{0}' befindet sich nicht im Lager.", weapon.DisplayName),
                    weapon.WeaponId,
                    currentAtt);
            }

            if (!weapon.SupportsAttachment(att.Flag))
            {
                return Fail(WeaponModFailureReason.ModIncompatibleWithWeapon,
                    string.Format(CultureInfo.InvariantCulture, "{0} ist mit {1} nicht kompatibel.", att.DisplayName, weapon.DisplayName),
                    weapon.WeaponId,
                    currentAtt);
            }

            if ((currentAtt & att.Flag) != 0)
            {
                return Fail(WeaponModFailureReason.ModAlreadyAttached,
                    string.Format(CultureInfo.InvariantCulture, "{0} ist bereits montiert.", att.DisplayName),
                    weapon.WeaponId,
                    currentAtt);
            }

            WeaponAttachmentFlags existingFlag = att.ModSlot != WeaponModSlot.None
                ? catalog.GetMountedFlagInSlot(currentAtt, att.ModSlot)
                : WeaponAttachmentFlags.None;
            WeaponAttachmentDefinition existingAtt = null;
            if (existingFlag != WeaponAttachmentFlags.None && existingFlag != att.Flag)
            {
                catalog.TryGetAttachmentByFlag(existingFlag, out existingAtt);
            }

            if (profile.Stash.GetCount(att.ItemId) <= 0 || !profile.TryRemoveFromStash(att.ItemId, 1))
            {
                return Fail(WeaponModFailureReason.ModNotOwnedInStash,
                    string.Format(CultureInfo.InvariantCulture, "{0} nicht im Lager vorhanden.", att.DisplayName),
                    weapon.WeaponId,
                    currentAtt);
            }

            if (existingAtt != null)
            {
                if (!profile.TryAddToStashAtomic(existingAtt.ItemId, 1))
                {
                    if (!profile.TryAddToStashAtomic(att.ItemId, 1))
                    {
                        profile.AddToStash(att.ItemId, 1);
                    }

                    return Fail(WeaponModFailureReason.StashGridFull,
                        string.Format(CultureInfo.InvariantCulture, "Kein Platz im Lager-Raster für {0} (1×1) beim Tausch.", existingAtt.DisplayName),
                        weapon.WeaponId,
                        currentAtt);
                }

                WeaponAttachmentFlags swapped = (currentAtt & ~existingFlag) | att.Flag;
                profile.SetEquippedAttachmentsInSlot(slotIndex, swapped);

                return new WeaponModdingActionResult(
                    succeeded: true,
                    WeaponModFailureReason.None,
                    string.Format(CultureInfo.InvariantCulture, "{0} durch {1} an {2} ersetzt.", existingAtt.DisplayName, att.DisplayName, weapon.DisplayName),
                    weapon.WeaponId,
                    swapped,
                    new[] { existingAtt.ItemId });
            }

            WeaponAttachmentFlags updated = currentAtt | att.Flag;
            profile.SetEquippedAttachmentsInSlot(slotIndex, updated);

            return new WeaponModdingActionResult(
                succeeded: true,
                WeaponModFailureReason.None,
                string.Format(CultureInfo.InvariantCulture, "{0} an {1} montiert.", att.DisplayName, weapon.DisplayName),
                weapon.WeaponId,
                updated);
        }

        public static WeaponModdingActionResult TryDetachMod(
            HubRaidSession session,
            WeaponAttachmentFlags flag,
            WeaponCatalogConfig weaponCatalogOverride = null)
        {
            if (session == null || session.Phase != GameLoopPhase.Hub)
            {
                return Fail(WeaponModFailureReason.InvalidSessionOrPhase, "Modding ist nur im Bunker-Hub verfügbar.");
            }

            PlayerProfileState profile = session.Profile;
            WeaponCatalogConfig catalog = weaponCatalogOverride ?? session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            int targetSlot = catalog.TryGetWeapon(profile.SelectedSlot2WeaponId, out WeaponDefinition d2) && d2.Slot == ActiveWeaponSlot.Firearm
                ? 1
                : (catalog.TryGetWeapon(profile.SelectedSlot1WeaponId, out WeaponDefinition d1) && d1.Slot == ActiveWeaponSlot.Firearm ? 0 : 1);
            return TryDetachModFromSlot(session, targetSlot, flag, catalog);
        }

        public static WeaponModdingActionResult TryDetachModFromSlot(
            HubRaidSession session,
            int slotIndex,
            WeaponAttachmentFlags flag,
            WeaponCatalogConfig weaponCatalogOverride = null)
        {
            if (session == null || session.Phase != GameLoopPhase.Hub)
            {
                return Fail(WeaponModFailureReason.InvalidSessionOrPhase, "Modding ist nur im Bunker-Hub verfügbar.");
            }

            if (slotIndex != 0 && slotIndex != 1)
            {
                return Fail(WeaponModFailureReason.InvalidWeaponSlot, "Ungültiger Waffenslot.");
            }

            WeaponCatalogConfig catalog = weaponCatalogOverride ?? session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            PlayerProfileState profile = session.Profile;
            profile.ReconcileStashGridWithLegacyContainer();
            string weaponId = profile.GetSelectedWeaponIdInSlot(slotIndex);
            WeaponAttachmentFlags currentAtt = profile.GetEquippedAttachmentsInSlot(slotIndex);

            if (flag == WeaponAttachmentFlags.None || !IsSingleFlag(flag) ||
                !catalog.TryGetAttachmentByFlag(flag, out WeaponAttachmentDefinition att))
            {
                return Fail(WeaponModFailureReason.UnknownModItem, "Ungültiger Attachment-Slot.", weaponId, currentAtt);
            }

            if ((currentAtt & flag) == 0)
            {
                return Fail(WeaponModFailureReason.ModNotAttached,
                    string.Format(CultureInfo.InvariantCulture, "{0} ist aktuell nicht montiert.", att.DisplayName),
                    weaponId,
                    currentAtt);
            }

            if (!profile.TryAddToStashAtomic(att.ItemId, 1))
            {
                return Fail(WeaponModFailureReason.StashGridFull,
                    string.Format(CultureInfo.InvariantCulture, "Kein Platz im Lager-Raster für {0} (1×1).", att.DisplayName),
                    weaponId,
                    currentAtt);
            }

            WeaponAttachmentFlags updated = currentAtt & ~flag;
            profile.SetEquippedAttachmentsInSlot(slotIndex, updated);

            return new WeaponModdingActionResult(
                succeeded: true,
                WeaponModFailureReason.None,
                string.Format(CultureInfo.InvariantCulture, "{0} abmontiert und ins Lager gelegt.", att.DisplayName),
                weaponId,
                updated,
                new[] { att.ItemId });
        }

        public static WeaponModdingActionResult TryAttachModToInstance(
            HubRaidSession session,
            HubWeaponTarget target,
            string modItemId,
            WeaponCatalogConfig weaponCatalogOverride = null)
        {
            if (session == null || session.Phase != GameLoopPhase.Hub)
            {
                return Fail(WeaponModFailureReason.InvalidSessionOrPhase, "Modding ist nur im Bunker-Hub verfügbar.");
            }

            WeaponCatalogConfig catalog = weaponCatalogOverride ?? session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            PlayerProfileState profile = session.Profile;
            profile.ReconcileStashGridWithLegacyContainer();

            if (!TryResolveHubTargetWeapon(
                    profile,
                    catalog,
                    target,
                    out GridItemPlacement placement,
                    out WeaponDefinition weapon,
                    out WeaponModFailureReason resolveErr,
                    out string resolveMsg))
            {
                return Fail(resolveErr, resolveMsg);
            }

            WeaponAttachmentFlags currentAtt = placement.Attachments;
            if (string.IsNullOrWhiteSpace(modItemId) ||
                !catalog.TryGetAttachmentByItemId(modItemId.Trim(), out WeaponAttachmentDefinition att))
            {
                return Fail(WeaponModFailureReason.UnknownModItem, "Unbekanntes Waffen-Attachment.", weapon.WeaponId, currentAtt);
            }

            if (!weapon.SupportsAttachment(att.Flag))
            {
                return Fail(
                    WeaponModFailureReason.ModIncompatibleWithWeapon,
                    string.Format(CultureInfo.InvariantCulture, "{0} ist mit {1} nicht kompatibel.", att.DisplayName, weapon.DisplayName),
                    weapon.WeaponId,
                    currentAtt);
            }

            if ((currentAtt & att.Flag) != 0)
            {
                return Fail(
                    WeaponModFailureReason.ModAlreadyAttached,
                    string.Format(CultureInfo.InvariantCulture, "{0} ist bereits montiert.", att.DisplayName),
                    weapon.WeaponId,
                    currentAtt);
            }

            WeaponAttachmentFlags existingFlag = att.ModSlot != WeaponModSlot.None
                ? catalog.GetMountedFlagInSlot(currentAtt, att.ModSlot)
                : WeaponAttachmentFlags.None;
            WeaponAttachmentDefinition existingAtt = null;
            if (existingFlag != WeaponAttachmentFlags.None && existingFlag != att.Flag)
            {
                catalog.TryGetAttachmentByFlag(existingFlag, out existingAtt);
            }

            if (profile.Stash.GetCount(att.ItemId) <= 0 || !profile.TryRemoveFromStash(att.ItemId, 1))
            {
                return Fail(
                    WeaponModFailureReason.ModNotOwnedInStash,
                    string.Format(CultureInfo.InvariantCulture, "{0} nicht im Lager vorhanden.", att.DisplayName),
                    weapon.WeaponId,
                    currentAtt);
            }

            if (existingAtt != null)
            {
                if (!profile.TryAddToStashAtomic(existingAtt.ItemId, 1))
                {
                    if (!profile.TryAddToStashAtomic(att.ItemId, 1))
                    {
                        profile.AddToStash(att.ItemId, 1);
                    }

                    return Fail(
                        WeaponModFailureReason.StashGridFull,
                        string.Format(CultureInfo.InvariantCulture, "Kein Platz im Lager-Raster für {0} (1×1) beim Tausch.", existingAtt.DisplayName),
                        weapon.WeaponId,
                        currentAtt);
                }

                WeaponAttachmentFlags swapped = (currentAtt & ~existingFlag) | att.Flag;
                placement.Attachments = swapped;
                if (target.Kind == HubWeaponTargetKind.Stash)
                {
                    profile.SyncEquippedAttachmentsForStashInstance(placement.InstanceId, swapped);
                }

                return new WeaponModdingActionResult(
                    succeeded: true,
                    WeaponModFailureReason.None,
                    string.Format(CultureInfo.InvariantCulture, "{0} durch {1} an {2} ersetzt.", existingAtt.DisplayName, att.DisplayName, weapon.DisplayName),
                    weapon.WeaponId,
                    swapped,
                    new[] { existingAtt.ItemId });
            }

            WeaponAttachmentFlags updated = currentAtt | att.Flag;
            placement.Attachments = updated;
            if (target.Kind == HubWeaponTargetKind.Stash)
            {
                profile.SyncEquippedAttachmentsForStashInstance(placement.InstanceId, updated);
            }

            return new WeaponModdingActionResult(
                succeeded: true,
                WeaponModFailureReason.None,
                string.Format(CultureInfo.InvariantCulture, "{0} an {1} montiert.", att.DisplayName, weapon.DisplayName),
                weapon.WeaponId,
                updated);
        }

        public static WeaponModdingActionResult TryDetachModFromInstance(
            HubRaidSession session,
            HubWeaponTarget target,
            WeaponAttachmentFlags flag,
            WeaponCatalogConfig weaponCatalogOverride = null)
        {
            if (session == null || session.Phase != GameLoopPhase.Hub)
            {
                return Fail(WeaponModFailureReason.InvalidSessionOrPhase, "Modding ist nur im Bunker-Hub verfügbar.");
            }

            WeaponCatalogConfig catalog = weaponCatalogOverride ?? session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            PlayerProfileState profile = session.Profile;
            profile.ReconcileStashGridWithLegacyContainer();

            if (!TryResolveHubTargetWeapon(
                    profile,
                    catalog,
                    target,
                    out GridItemPlacement placement,
                    out WeaponDefinition weapon,
                    out WeaponModFailureReason resolveErr,
                    out string resolveMsg))
            {
                return Fail(resolveErr, resolveMsg);
            }

            WeaponAttachmentFlags currentAtt = placement.Attachments;
            if (flag == WeaponAttachmentFlags.None || !IsSingleFlag(flag) ||
                !catalog.TryGetAttachmentByFlag(flag, out WeaponAttachmentDefinition att))
            {
                return Fail(WeaponModFailureReason.UnknownModItem, "Ungültiger Attachment-Slot.", weapon.WeaponId, currentAtt);
            }

            if ((currentAtt & flag) == 0)
            {
                return Fail(
                    WeaponModFailureReason.ModNotAttached,
                    string.Format(CultureInfo.InvariantCulture, "{0} ist aktuell nicht montiert.", att.DisplayName),
                    weapon.WeaponId,
                    currentAtt);
            }

            if (!profile.TryAddToStashAtomic(att.ItemId, 1))
            {
                return Fail(
                    WeaponModFailureReason.StashGridFull,
                    string.Format(CultureInfo.InvariantCulture, "Kein Platz im Lager-Raster für {0} (1×1).", att.DisplayName),
                    weapon.WeaponId,
                    currentAtt);
            }

            WeaponAttachmentFlags updated = currentAtt & ~flag;
            placement.Attachments = updated;
            if (target.Kind == HubWeaponTargetKind.Stash)
            {
                profile.SyncEquippedAttachmentsForStashInstance(placement.InstanceId, updated);
            }

            return new WeaponModdingActionResult(
                succeeded: true,
                WeaponModFailureReason.None,
                string.Format(CultureInfo.InvariantCulture, "{0} abmontiert und ins Lager gelegt.", att.DisplayName),
                weapon.WeaponId,
                updated,
                new[] { att.ItemId });
        }

        public static WeaponModdingActionResult TryDetachAllModsFromInstance(
            HubRaidSession session,
            HubWeaponTarget target,
            WeaponCatalogConfig weaponCatalogOverride = null)
        {
            if (session == null || session.Phase != GameLoopPhase.Hub)
            {
                return Fail(WeaponModFailureReason.InvalidSessionOrPhase, "Modding ist nur im Bunker-Hub verfügbar.");
            }

            WeaponCatalogConfig catalog = weaponCatalogOverride ?? session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            PlayerProfileState profile = session.Profile;
            profile.ReconcileStashGridWithLegacyContainer();

            if (!TryResolveHubTargetWeapon(
                    profile,
                    catalog,
                    target,
                    out GridItemPlacement placement,
                    out WeaponDefinition weapon,
                    out WeaponModFailureReason resolveErr,
                    out string resolveMsg))
            {
                return Fail(resolveErr, resolveMsg);
            }

            WeaponAttachmentFlags currentAtt = placement.Attachments;
            if (currentAtt == WeaponAttachmentFlags.None)
            {
                return Fail(
                    WeaponModFailureReason.ModNotAttached,
                    string.Format(CultureInfo.InvariantCulture, "An {0} sind aktuell keine Mods montiert.", weapon.DisplayName),
                    weapon.WeaponId,
                    currentAtt);
            }

            List<string> modItemIds = catalog.ExpandAttachmentItemIds(currentAtt);
            if (modItemIds.Count == 0)
            {
                return Fail(
                    WeaponModFailureReason.ModNotAttached,
                    string.Format(CultureInfo.InvariantCulture, "An {0} sind aktuell keine Mods montiert.", weapon.DisplayName),
                    weapon.WeaponId,
                    currentAtt);
            }

            var modStacks = new List<ItemStack>(modItemIds.Count);
            for (int i = 0; i < modItemIds.Count; i++)
            {
                modStacks.Add(new ItemStack(modItemIds[i], 1));
            }

            if (!profile.StashGrid.CanAutoAddBatch(modStacks, session.Config))
            {
                return Fail(
                    WeaponModFailureReason.StashGridFull,
                    string.Format(CultureInfo.InvariantCulture, "Kein Platz im Lager-Raster für alle {0} montierten Mods.", modItemIds.Count),
                    weapon.WeaponId,
                    currentAtt);
            }

            var addedModIds = new List<string>(modItemIds.Count);
            for (int i = 0; i < modItemIds.Count; i++)
            {
                if (!profile.TryAddToStashAtomic(modItemIds[i], 1))
                {
                    for (int k = addedModIds.Count - 1; k >= 0; k--)
                    {
                        profile.TryRemoveFromStash(addedModIds[k], 1);
                    }

                    return Fail(
                        WeaponModFailureReason.StashGridFull,
                        string.Format(CultureInfo.InvariantCulture, "Kein Platz im Lager-Raster für alle {0} montierten Mods.", modItemIds.Count),
                        weapon.WeaponId,
                        currentAtt);
                }

                addedModIds.Add(modItemIds[i]);
            }

            placement.Attachments = WeaponAttachmentFlags.None;
            if (target.Kind == HubWeaponTargetKind.Stash)
            {
                profile.SyncEquippedAttachmentsForStashInstance(placement.InstanceId, WeaponAttachmentFlags.None);
            }

            return new WeaponModdingActionResult(
                succeeded: true,
                WeaponModFailureReason.None,
                string.Format(CultureInfo.InvariantCulture, "{0} Mod(s) von {1} abmontiert und ins Lager gelegt.", modItemIds.Count, weapon.DisplayName),
                weapon.WeaponId,
                WeaponAttachmentFlags.None,
                modItemIds);
        }

        public static WeaponModdingActionResult TrySelectWeaponInstanceInSlot(
            HubRaidSession session,
            int slotIndex,
            string stashInstanceId,
            WeaponCatalogConfig weaponCatalogOverride = null)
        {
            if (session == null || session.Phase != GameLoopPhase.Hub)
            {
                return Fail(WeaponModFailureReason.InvalidSessionOrPhase, "Waffenwahl ist nur im Bunker-Hub verfügbar.");
            }

            if (slotIndex != 0 && slotIndex != 1)
            {
                return Fail(WeaponModFailureReason.InvalidWeaponSlot, "Nur Waffenslot 1 oder 2 wählbar.");
            }

            if (string.IsNullOrWhiteSpace(stashInstanceId))
            {
                return Fail(WeaponModFailureReason.WeaponNotOwnedInStash, "Ungültige Waffen-Instanz.");
            }

            WeaponCatalogConfig catalog = weaponCatalogOverride ?? session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            PlayerProfileState profile = session.Profile;
            profile.ReconcileStashGridWithLegacyContainer();

            GridItemPlacement placement = profile.StashGrid.FindByInstanceId(stashInstanceId.Trim());
            if (placement == null || placement.Quantity <= 0)
            {
                return Fail(WeaponModFailureReason.WeaponNotOwnedInStash, "Waffen-Instanz nicht im Lager gefunden.");
            }

            if (!catalog.TryGetWeapon(placement.ItemId, out WeaponDefinition targetWeapon))
            {
                return Fail(WeaponModFailureReason.UnknownWeapon, "Ausgewählter Gegenstand ist keine ausrüstbare Waffe.", placement.ItemId, profile.GetEquippedAttachmentsInSlot(slotIndex));
            }

            bool ok = profile.TrySelectWeaponInstanceInSlot(slotIndex, placement.InstanceId, catalog, out string msg);
            return new WeaponModdingActionResult(
                ok,
                ok ? WeaponModFailureReason.None : WeaponModFailureReason.WeaponNotOwnedInStash,
                msg,
                targetWeapon.WeaponId,
                profile.GetEquippedAttachmentsInSlot(slotIndex));
        }

        private static bool TryResolveHubTargetWeapon(
            PlayerProfileState profile,
            WeaponCatalogConfig catalog,
            HubWeaponTarget target,
            out GridItemPlacement placement,
            out WeaponDefinition weapon,
            out WeaponModFailureReason failureReason,
            out string failureMessageDe)
        {
            placement = null;
            weapon = null;
            failureReason = WeaponModFailureReason.None;
            failureMessageDe = string.Empty;

            if (profile == null)
            {
                failureReason = WeaponModFailureReason.InvalidSessionOrPhase;
                failureMessageDe = "Kein aktives Profil verfügbar.";
                return false;
            }

            if (!target.IsValid)
            {
                failureReason = WeaponModFailureReason.WeaponNotOwnedInStash;
                failureMessageDe = "Ungültige Zielwaffe.";
                return false;
            }

            InventoryGrid targetGrid;
            switch (target.Kind)
            {
                case HubWeaponTargetKind.Stash:
                    targetGrid = profile.StashGrid;
                    break;
                case HubWeaponTargetKind.LoadoutBackpack:
                    targetGrid = profile.LoadoutBackpackGrid;
                    break;
                case HubWeaponTargetKind.LoadoutSecure:
                    targetGrid = profile.LoadoutSecureGrid;
                    break;
                default:
                    failureReason = WeaponModFailureReason.InvalidWeaponSlot;
                    failureMessageDe = "Ungültiger Ziel-Behälter.";
                    return false;
            }

            placement = targetGrid != null ? targetGrid.FindByInstanceId(target.InstanceId) : null;
            if (placement == null || placement.Quantity <= 0)
            {
                failureReason = WeaponModFailureReason.WeaponNotOwnedInStash;
                failureMessageDe = "Zielwaffe nicht im Lager oder Loadout gefunden.";
                return false;
            }

            if (!catalog.TryGetWeapon(placement.ItemId, out weapon))
            {
                failureReason = WeaponModFailureReason.UnknownWeapon;
                failureMessageDe = "Ausgewählter Gegenstand ist keine modifizierbare Schusswaffe.";
                return false;
            }

            if (weapon.Slot != ActiveWeaponSlot.Firearm)
            {
                failureReason = WeaponModFailureReason.InvalidWeaponSlot;
                failureMessageDe = "Nahkampfwaffen können nicht modifiziert werden.";
                return false;
            }

            return true;
        }

        public static WeaponModdingActionResult TrySelectWeaponInSlot(
            HubRaidSession session,
            int slotIndex,
            string weaponId,
            WeaponCatalogConfig weaponCatalogOverride = null)
        {
            if (session == null || session.Phase != GameLoopPhase.Hub)
            {
                return Fail(WeaponModFailureReason.InvalidSessionOrPhase, "Waffenwahl ist nur im Bunker-Hub verfügbar.");
            }

            if (slotIndex != 0 && slotIndex != 1)
            {
                return Fail(WeaponModFailureReason.InvalidWeaponSlot, "Nur Waffenslot 1 oder 2 wählbar.");
            }

            WeaponCatalogConfig catalog = weaponCatalogOverride ?? session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            PlayerProfileState profile = session.Profile;
            profile.ReconcileStashGridWithLegacyContainer();

            if (string.IsNullOrWhiteSpace(weaponId) || !catalog.TryGetWeapon(weaponId.Trim(), out WeaponDefinition targetWeapon))
            {
                return Fail(WeaponModFailureReason.UnknownWeapon, "Unbekannte Waffen-ID.", weaponId, profile.GetEquippedAttachmentsInSlot(slotIndex));
            }

            string otherSlotId = profile.GetSelectedWeaponIdInSlot(slotIndex == 0 ? 1 : 0);
            int minRequired = string.Equals(otherSlotId, targetWeapon.WeaponId, StringComparison.Ordinal) ? 2 : 1;
            if (profile.Stash.GetCount(targetWeapon.WeaponId) < minRequired)
            {
                return Fail(WeaponModFailureReason.WeaponNotOwnedInStash,
                    string.Format(CultureInfo.InvariantCulture, "{0} ist nicht ausreichend im Lager vorhanden.", targetWeapon.DisplayName),
                    targetWeapon.WeaponId,
                    profile.GetEquippedAttachmentsInSlot(slotIndex));
            }

            profile.SetSelectedWeaponInSlot(slotIndex, targetWeapon.WeaponId, targetWeapon.Slot == ActiveWeaponSlot.Firearm ? targetWeapon.AmmoItemId : null);
            WeaponAttachmentFlags targetAttachments = targetWeapon.Slot == ActiveWeaponSlot.Firearm
                ? (profile.GetEquippedAttachmentsInSlot(slotIndex) & targetWeapon.SupportedAttachments)
                : WeaponAttachmentFlags.None;
            if (targetWeapon.Slot == ActiveWeaponSlot.Firearm && targetAttachments != profile.GetEquippedAttachmentsInSlot(slotIndex))
            {
                profile.SetEquippedAttachmentsInSlot(slotIndex, targetAttachments);
            }

            return new WeaponModdingActionResult(
                succeeded: true,
                WeaponModFailureReason.None,
                string.Format(CultureInfo.InvariantCulture, "Slot {0}: {1} ausgerüstet.", slotIndex + 1, targetWeapon.DisplayName),
                targetWeapon.WeaponId,
                targetAttachments);
        }

        public static WeaponModdingActionResult TrySelectWeapon(
            HubRaidSession session,
            ActiveWeaponSlot slot,
            string weaponId,
            WeaponCatalogConfig weaponCatalogOverride = null)
        {
            if (session == null || session.Phase != GameLoopPhase.Hub)
            {
                return Fail(WeaponModFailureReason.InvalidSessionOrPhase, "Waffenwahl ist nur im Bunker-Hub verfügbar.");
            }

            if (slot != ActiveWeaponSlot.Melee && slot != ActiveWeaponSlot.Firearm)
            {
                return Fail(WeaponModFailureReason.InvalidWeaponSlot, "Nur Nahkampf- oder Schusswaffen-Slot wählbar.");
            }

            WeaponCatalogConfig catalog = weaponCatalogOverride ?? session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            PlayerProfileState profile = session.Profile;
            profile.ReconcileStashGridWithLegacyContainer();

            if (string.IsNullOrWhiteSpace(weaponId) || !catalog.TryGetWeapon(weaponId.Trim(), out WeaponDefinition targetWeapon))
            {
                return Fail(WeaponModFailureReason.UnknownWeapon, "Unbekannte Waffen-ID.", weaponId, profile.EquippedFirearmAttachments);
            }

            if (targetWeapon.Slot != slot)
            {
                return Fail(WeaponModFailureReason.InvalidWeaponSlot,
                    string.Format(CultureInfo.InvariantCulture, "{0} passt nicht in den Slot {1}.", targetWeapon.DisplayName, slot),
                    targetWeapon.WeaponId,
                    profile.EquippedFirearmAttachments);
            }

            if (profile.Stash.GetCount(targetWeapon.WeaponId) <= 0)
            {
                return Fail(WeaponModFailureReason.WeaponNotOwnedInStash,
                    string.Format(CultureInfo.InvariantCulture, "{0} ist nicht im Lager vorhanden.", targetWeapon.DisplayName),
                    targetWeapon.WeaponId,
                    profile.EquippedFirearmAttachments);
            }

            if (slot == ActiveWeaponSlot.Melee)
            {
                profile.SetSelectedMeleeWeapon(targetWeapon.WeaponId);
                return new WeaponModdingActionResult(
                    succeeded: true,
                    WeaponModFailureReason.None,
                    string.Format(CultureInfo.InvariantCulture, "Nahkampfwaffe gewechselt: {0}.", targetWeapon.DisplayName),
                    targetWeapon.WeaponId,
                    profile.EquippedFirearmAttachments);
            }

            // Issue #18: Weapon modifications are strictly bound to each weapon instance in StashGrid.
            // Switching firearms NEVER transfers or detaches mods from the previous weapon; the previous
            // weapon keeps its mounted mods in Stash, and the newly selected weapon loads its own bound mods.
            profile.SetSelectedFirearmWeapon(targetWeapon.WeaponId, targetWeapon.AmmoItemId);
            WeaponAttachmentFlags targetAttachments = profile.EquippedFirearmAttachments & targetWeapon.SupportedAttachments;
            if (targetAttachments != profile.EquippedFirearmAttachments)
            {
                profile.SetEquippedFirearmAttachments(targetAttachments);
            }

            string msg = string.Format(CultureInfo.InvariantCulture, "Schusswaffe gewechselt: {0}.", targetWeapon.DisplayName);

            return new WeaponModdingActionResult(
                succeeded: true,
                WeaponModFailureReason.None,
                msg,
                targetWeapon.WeaponId,
                targetAttachments);
        }

        public static RaidWeaponModdingActionResult TryAttachModInRaid(
            HubRaidSession session,
            RaidModWeaponTarget target,
            string targetWeaponInstanceId,
            string modItemId,
            PlayerCombatState combatState = null,
            PlayerSurvivalState survivalState = null,
            bool isDownedOrDead = false,
            string preferredModInstanceId = null,
            bool? preferredModFromSecure = null,
            WeaponCatalogConfig weaponCatalogOverride = null)
        {
            if (session == null || session.Phase != GameLoopPhase.InRaid || session.CurrentRaid == null)
            {
                return FailRaid(WeaponModFailureReason.InvalidSessionOrPhase, "In-Raid-Modding ist nur während eines laufenden Raids verfügbar.", target, targetWeaponInstanceId);
            }

            WeaponCatalogConfig catalog = weaponCatalogOverride ?? session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            return TryAttachModToLoadout(
                session.CurrentRaid,
                session.Config,
                catalog,
                target,
                targetWeaponInstanceId,
                modItemId,
                combatState,
                survivalState,
                isDownedOrDead,
                preferredModInstanceId,
                preferredModFromSecure);
        }

        public static RaidWeaponModdingActionResult TryAttachModToLoadout(
            ActiveRaidLoadout raid,
            ItemsAndLoadoutsConfig itemsConfig,
            WeaponCatalogConfig catalog,
            RaidModWeaponTarget target,
            string targetWeaponInstanceId,
            string modItemId,
            PlayerCombatState combatState = null,
            PlayerSurvivalState survivalState = null,
            bool isDownedOrDead = false,
            string preferredModInstanceId = null,
            bool? preferredModFromSecure = null)
        {
            if (raid == null)
            {
                return FailRaid(WeaponModFailureReason.InvalidSessionOrPhase, "Kein aktives Raid-Loadout verfügbar.", target, targetWeaponInstanceId);
            }

            if (isDownedOrDead || (combatState != null && combatState.IsDead))
            {
                return FailRaid(WeaponModFailureReason.BlockedWhileDeadOrDowned, "Modding ist im verletzten oder toten Zustand nicht möglich.", target, targetWeaponInstanceId);
            }

            bool isEquippedTarget = IsEquippedRaidModTarget(target);
            if (isEquippedTarget && survivalState != null && survivalState.IsUsingItem)
            {
                return FailRaid(WeaponModFailureReason.BlockedWhileUsingItem, "Aktive Waffe kann während einer laufenden Anwendung nicht modifiziert werden.", target, targetWeaponInstanceId);
            }

            WeaponCatalogConfig effectiveCatalog = catalog ?? WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig effectiveItems = itemsConfig ?? ItemsAndLoadoutsConfig.Default();

            if (string.IsNullOrWhiteSpace(modItemId) ||
                !effectiveCatalog.TryGetAttachmentByItemId(modItemId.Trim(), out WeaponAttachmentDefinition att))
            {
                return FailRaid(WeaponModFailureReason.UnknownModItem, "Unbekanntes Waffen-Attachment.", target, targetWeaponInstanceId);
            }

            if (!TryResolveRaidTargetWeapon(
                    raid,
                    effectiveCatalog,
                    target,
                    targetWeaponInstanceId,
                    out WeaponDefinition weapon,
                    out GridItemPlacement targetPlacement,
                    out WeaponAttachmentFlags currentAttachments,
                    out int? explicitSlotIndex,
                    out WeaponModFailureReason resolveErr,
                    out string resolveMsg))
            {
                return FailRaid(resolveErr, resolveMsg, target, targetWeaponInstanceId);
            }

            if (!weapon.SupportsAttachment(att.Flag))
            {
                return FailRaid(
                    WeaponModFailureReason.ModIncompatibleWithWeapon,
                    string.Format(CultureInfo.InvariantCulture, "{0} ist mit {1} nicht kompatibel.", att.DisplayName, weapon.DisplayName),
                    target,
                    targetWeaponInstanceId,
                    weapon.WeaponId,
                    currentAttachments);
            }

            if ((currentAttachments & att.Flag) != 0)
            {
                return FailRaid(
                    WeaponModFailureReason.ModAlreadyAttached,
                    string.Format(CultureInfo.InvariantCulture, "{0} ist bereits montiert.", att.DisplayName),
                    target,
                    targetWeaponInstanceId,
                    weapon.WeaponId,
                    currentAttachments);
            }

            if (!TryFindRaidModPlacement(
                    raid,
                    att.ItemId,
                    preferredModInstanceId,
                    preferredModFromSecure,
                    out InventoryGrid modSourceGrid,
                    out GridItemPlacement modPlacement))
            {
                return FailRaid(
                    WeaponModFailureReason.ModNotFoundInRaidInventory,
                    string.Format(CultureInfo.InvariantCulture, "{0} nicht im Raid-Inventar vorhanden.", att.DisplayName),
                    target,
                    targetWeaponInstanceId,
                    weapon.WeaponId,
                    currentAttachments);
            }

            WeaponAttachmentFlags existingFlag = att.ModSlot != WeaponModSlot.None
                ? effectiveCatalog.GetMountedFlagInSlot(currentAttachments, att.ModSlot)
                : WeaponAttachmentFlags.None;
            WeaponAttachmentDefinition existingAtt = null;
            if (existingFlag != WeaponAttachmentFlags.None && existingFlag != att.Flag)
            {
                effectiveCatalog.TryGetAttachmentByFlag(existingFlag, out existingAtt);
            }

            if (!modSourceGrid.TryRemoveInstance(modPlacement.InstanceId, 1, out _))
            {
                return FailRaid(
                    WeaponModFailureReason.ModNotFoundInRaidInventory,
                    string.Format(CultureInfo.InvariantCulture, "{0} konnte nicht aus dem Inventar entnommen werden.", att.DisplayName),
                    target,
                    targetWeaponInstanceId,
                    weapon.WeaponId,
                    currentAttachments);
            }

            string[] returnedIds = Array.Empty<string>();
            WeaponAttachmentFlags nextFlags;
            if (existingAtt != null)
            {
                if (!raid.BackpackGrid.TryAutoAdd(existingAtt.ItemId, 1, effectiveItems))
                {
                    modSourceGrid.TryAutoAdd(att.ItemId, 1, effectiveItems);
                    return FailRaid(
                        WeaponModFailureReason.StashGridFull,
                        string.Format(CultureInfo.InvariantCulture, "Kein Platz im Rucksack für {0} beim Tausch.", existingAtt.DisplayName),
                        target,
                        targetWeaponInstanceId,
                        weapon.WeaponId,
                        currentAttachments);
                }

                nextFlags = (currentAttachments & ~existingFlag) | att.Flag;
                returnedIds = new[] { existingAtt.ItemId };
            }
            else
            {
                nextFlags = currentAttachments | att.Flag;
            }

            ApplyRaidTargetAttachments(raid, target, targetPlacement, nextFlags);
            raid.SyncLegacyMirrors();

            int magOverflow = 0;
            bool reloadCancelled = false;
            bool affectedActive = isEquippedTarget &&
                                  (target == RaidModWeaponTarget.EquippedFirearm ||
                                   combatState == null ||
                                   !explicitSlotIndex.HasValue ||
                                   combatState.ActiveSlotIndex == explicitSlotIndex.Value);
            if (isEquippedTarget && combatState != null)
            {
                combatState.UpdateActiveFirearmAttachmentsInRaid(
                    raid,
                    effectiveCatalog,
                    out magOverflow,
                    out reloadCancelled,
                    explicitSlotIndex);
            }

            if (survivalState != null)
            {
                survivalState.UpdateCarryWeight(raid.ComputeTotalCarriedWeightKg(effectiveItems, effectiveCatalog));
            }

            string msg = existingAtt != null
                ? string.Format(CultureInfo.InvariantCulture, "{0} durch {1} an {2} ersetzt.", existingAtt.DisplayName, att.DisplayName, weapon.DisplayName)
                : string.Format(CultureInfo.InvariantCulture, "{0} an {1} montiert.", att.DisplayName, weapon.DisplayName);

            return new RaidWeaponModdingActionResult(
                succeeded: true,
                WeaponModFailureReason.None,
                msg,
                weapon.WeaponId,
                target,
                isEquippedTarget ? string.Empty : targetPlacement.InstanceId,
                nextFlags,
                returnedIds,
                magOverflow,
                reloadCancelled,
                affectedActive);
        }

        public static RaidWeaponModdingActionResult TryDetachModInRaid(
            HubRaidSession session,
            RaidModWeaponTarget target,
            string targetWeaponInstanceId,
            WeaponAttachmentFlags flag,
            PlayerCombatState combatState = null,
            PlayerSurvivalState survivalState = null,
            bool isDownedOrDead = false,
            WeaponCatalogConfig weaponCatalogOverride = null)
        {
            if (session == null || session.Phase != GameLoopPhase.InRaid || session.CurrentRaid == null)
            {
                return FailRaid(WeaponModFailureReason.InvalidSessionOrPhase, "In-Raid-Modding ist nur während eines laufenden Raids verfügbar.", target, targetWeaponInstanceId);
            }

            WeaponCatalogConfig catalog = weaponCatalogOverride ?? session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            return TryDetachModFromLoadout(
                session.CurrentRaid,
                session.Config,
                catalog,
                target,
                targetWeaponInstanceId,
                flag,
                combatState,
                survivalState,
                isDownedOrDead);
        }

        public static RaidWeaponModdingActionResult TryDetachModFromLoadout(
            ActiveRaidLoadout raid,
            ItemsAndLoadoutsConfig itemsConfig,
            WeaponCatalogConfig catalog,
            RaidModWeaponTarget target,
            string targetWeaponInstanceId,
            WeaponAttachmentFlags flag,
            PlayerCombatState combatState = null,
            PlayerSurvivalState survivalState = null,
            bool isDownedOrDead = false)
        {
            if (raid == null)
            {
                return FailRaid(WeaponModFailureReason.InvalidSessionOrPhase, "Kein aktives Raid-Loadout verfügbar.", target, targetWeaponInstanceId);
            }

            if (isDownedOrDead || (combatState != null && combatState.IsDead))
            {
                return FailRaid(WeaponModFailureReason.BlockedWhileDeadOrDowned, "Modding ist im verletzten oder toten Zustand nicht möglich.", target, targetWeaponInstanceId);
            }

            bool isEquippedTarget = IsEquippedRaidModTarget(target);
            if (isEquippedTarget && survivalState != null && survivalState.IsUsingItem)
            {
                return FailRaid(WeaponModFailureReason.BlockedWhileUsingItem, "Aktive Waffe kann während einer laufenden Anwendung nicht modifiziert werden.", target, targetWeaponInstanceId);
            }

            WeaponCatalogConfig effectiveCatalog = catalog ?? WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig effectiveItems = itemsConfig ?? ItemsAndLoadoutsConfig.Default();

            if (!TryResolveRaidTargetWeapon(
                    raid,
                    effectiveCatalog,
                    target,
                    targetWeaponInstanceId,
                    out WeaponDefinition weapon,
                    out GridItemPlacement targetPlacement,
                    out WeaponAttachmentFlags currentAttachments,
                    out int? explicitSlotIndex,
                    out WeaponModFailureReason resolveErr,
                    out string resolveMsg))
            {
                return FailRaid(resolveErr, resolveMsg, target, targetWeaponInstanceId);
            }

            if (flag == WeaponAttachmentFlags.None || !IsSingleFlag(flag) ||
                !effectiveCatalog.TryGetAttachmentByFlag(flag, out WeaponAttachmentDefinition att))
            {
                return FailRaid(WeaponModFailureReason.UnknownModItem, "Ungültiger Attachment-Slot.", target, targetWeaponInstanceId, weapon.WeaponId, currentAttachments);
            }

            if ((currentAttachments & flag) == 0)
            {
                return FailRaid(
                    WeaponModFailureReason.ModNotAttached,
                    string.Format(CultureInfo.InvariantCulture, "{0} ist aktuell nicht montiert.", att.DisplayName),
                    target,
                    targetWeaponInstanceId,
                    weapon.WeaponId,
                    currentAttachments);
            }

            if (!raid.BackpackGrid.TryAutoAdd(att.ItemId, 1, effectiveItems))
            {
                return FailRaid(
                    WeaponModFailureReason.StashGridFull,
                    string.Format(CultureInfo.InvariantCulture, "Kein Platz im Rucksack für {0}.", att.DisplayName),
                    target,
                    targetWeaponInstanceId,
                    weapon.WeaponId,
                    currentAttachments);
            }

            WeaponAttachmentFlags nextFlags = currentAttachments & ~flag;
            ApplyRaidTargetAttachments(raid, target, targetPlacement, nextFlags);
            raid.SyncLegacyMirrors();

            int magOverflow = 0;
            bool reloadCancelled = false;
            bool affectedActive = isEquippedTarget &&
                                  (target == RaidModWeaponTarget.EquippedFirearm ||
                                   combatState == null ||
                                   !explicitSlotIndex.HasValue ||
                                   combatState.ActiveSlotIndex == explicitSlotIndex.Value);
            if (isEquippedTarget && combatState != null)
            {
                combatState.UpdateActiveFirearmAttachmentsInRaid(
                    raid,
                    effectiveCatalog,
                    out magOverflow,
                    out reloadCancelled,
                    explicitSlotIndex);
            }

            if (survivalState != null)
            {
                survivalState.UpdateCarryWeight(raid.ComputeTotalCarriedWeightKg(effectiveItems, effectiveCatalog));
            }

            return new RaidWeaponModdingActionResult(
                succeeded: true,
                WeaponModFailureReason.None,
                string.Format(CultureInfo.InvariantCulture, "{0} von {1} abmontiert und in den Rucksack gelegt.", att.DisplayName, weapon.DisplayName),
                weapon.WeaponId,
                target,
                isEquippedTarget ? string.Empty : targetPlacement.InstanceId,
                nextFlags,
                new[] { att.ItemId },
                magOverflow,
                reloadCancelled,
                affectedActive);
        }

        private static bool IsEquippedRaidModTarget(RaidModWeaponTarget target) =>
            target == RaidModWeaponTarget.EquippedFirearm ||
            target == RaidModWeaponTarget.EquippedSlot1 ||
            target == RaidModWeaponTarget.EquippedSlot2;

        private static void ApplyRaidTargetAttachments(
            ActiveRaidLoadout raid,
            RaidModWeaponTarget target,
            GridItemPlacement targetPlacement,
            WeaponAttachmentFlags nextFlags)
        {
            if (target == RaidModWeaponTarget.EquippedSlot1)
            {
                raid.SetAttachmentsInSlot(0, nextFlags);
            }
            else if (target == RaidModWeaponTarget.EquippedSlot2)
            {
                raid.SetAttachmentsInSlot(1, nextFlags);
            }
            else if (target == RaidModWeaponTarget.EquippedFirearm)
            {
                raid.SetFirearmAttachments(nextFlags);
            }
            else
            {
                targetPlacement.Attachments = nextFlags;
            }
        }

        private static bool TryResolveRaidTargetWeapon(
            ActiveRaidLoadout raid,
            WeaponCatalogConfig catalog,
            RaidModWeaponTarget target,
            string targetWeaponInstanceId,
            out WeaponDefinition weapon,
            out GridItemPlacement targetPlacement,
            out WeaponAttachmentFlags currentAttachments,
            out int? explicitSlotIndex,
            out WeaponModFailureReason failureReason,
            out string failureMessageDe)
        {
            weapon = null;
            targetPlacement = null;
            currentAttachments = WeaponAttachmentFlags.None;
            explicitSlotIndex = null;
            failureReason = WeaponModFailureReason.None;
            failureMessageDe = string.Empty;

            if (target == RaidModWeaponTarget.EquippedSlot1 || target == RaidModWeaponTarget.EquippedSlot2)
            {
                int slotIdx = target == RaidModWeaponTarget.EquippedSlot1 ? 0 : 1;
                explicitSlotIndex = slotIdx;
                string wid = raid.GetWeaponIdInSlot(slotIdx);
                if (string.IsNullOrWhiteSpace(wid))
                {
                    failureReason = WeaponModFailureReason.NoFirearmSelected;
                    failureMessageDe = string.Format(CultureInfo.InvariantCulture, "Keine Waffe in Slot {0} ausgerüstet.", slotIdx + 1);
                    return false;
                }

                if (!catalog.TryGetWeapon(wid, out weapon))
                {
                    failureReason = WeaponModFailureReason.UnknownWeapon;
                    failureMessageDe = "Unbekannte ausgerüstete Waffe.";
                    return false;
                }

                if (weapon.Slot != ActiveWeaponSlot.Firearm)
                {
                    failureReason = WeaponModFailureReason.InvalidWeaponSlot;
                    failureMessageDe = "Nahkampfwaffen können nicht modifiziert werden.";
                    return false;
                }

                currentAttachments = raid.GetAttachmentsInSlot(slotIdx);
                return true;
            }

            if (target == RaidModWeaponTarget.EquippedFirearm)
            {
                if (!raid.HasFirearm || string.IsNullOrWhiteSpace(raid.FirearmWeaponId))
                {
                    failureReason = WeaponModFailureReason.NoFirearmSelected;
                    failureMessageDe = "Keine aktive Schusswaffe ausgerüstet.";
                    return false;
                }

                if (!catalog.TryGetWeapon(raid.FirearmWeaponId, out weapon) || weapon.Slot != ActiveWeaponSlot.Firearm)
                {
                    failureReason = WeaponModFailureReason.UnknownWeapon;
                    failureMessageDe = "Unbekannte aktive Schusswaffe.";
                    return false;
                }

                currentAttachments = raid.FirearmAttachments;
                return true;
            }

            InventoryGrid targetGrid = target == RaidModWeaponTarget.SecureItem ? raid.SecureGrid : raid.BackpackGrid;
            targetPlacement = targetGrid.FindByInstanceId(targetWeaponInstanceId);
            if (targetPlacement == null)
            {
                failureReason = WeaponModFailureReason.WeaponNotFoundInRaidInventory;
                failureMessageDe = "Zielwaffe nicht im Raid-Inventar gefunden.";
                return false;
            }

            if (!catalog.TryGetWeapon(targetPlacement.ItemId, out weapon))
            {
                failureReason = WeaponModFailureReason.UnknownWeapon;
                failureMessageDe = "Ausgewählter Gegenstand ist keine modifizierbare Schusswaffe.";
                return false;
            }

            if (weapon.Slot != ActiveWeaponSlot.Firearm)
            {
                failureReason = WeaponModFailureReason.InvalidWeaponSlot;
                failureMessageDe = "Nahkampfwaffen können nicht modifiziert werden.";
                return false;
            }

            currentAttachments = targetPlacement.Attachments;
            return true;
        }

        private static bool TryFindRaidModPlacement(
            ActiveRaidLoadout raid,
            string modItemId,
            string preferredModInstanceId,
            bool? preferredModFromSecure,
            out InventoryGrid sourceGrid,
            out GridItemPlacement modPlacement)
        {
            sourceGrid = null;
            modPlacement = null;

            if (!string.IsNullOrWhiteSpace(preferredModInstanceId))
            {
                if (preferredModFromSecure.HasValue)
                {
                    InventoryGrid preferred = preferredModFromSecure.Value ? raid.SecureGrid : raid.BackpackGrid;
                    GridItemPlacement found = preferred.FindByInstanceId(preferredModInstanceId);
                    if (found != null && string.Equals(found.ItemId, modItemId, StringComparison.Ordinal))
                    {
                        sourceGrid = preferred;
                        modPlacement = found;
                        return true;
                    }

                    return false;
                }

                GridItemPlacement bpExact = raid.BackpackGrid.FindByInstanceId(preferredModInstanceId);
                if (bpExact != null && string.Equals(bpExact.ItemId, modItemId, StringComparison.Ordinal))
                {
                    sourceGrid = raid.BackpackGrid;
                    modPlacement = bpExact;
                    return true;
                }

                GridItemPlacement secExact = raid.SecureGrid.FindByInstanceId(preferredModInstanceId);
                if (secExact != null && string.Equals(secExact.ItemId, modItemId, StringComparison.Ordinal))
                {
                    sourceGrid = raid.SecureGrid;
                    modPlacement = secExact;
                    return true;
                }

                return false;
            }

            if (preferredModFromSecure.HasValue)
            {
                InventoryGrid preferred = preferredModFromSecure.Value ? raid.SecureGrid : raid.BackpackGrid;
                modPlacement = FindFirstByItemId(preferred, modItemId);
                if (modPlacement != null)
                {
                    sourceGrid = preferred;
                    return true;
                }

                return false;
            }

            modPlacement = FindFirstByItemId(raid.BackpackGrid, modItemId);
            if (modPlacement != null)
            {
                sourceGrid = raid.BackpackGrid;
                return true;
            }

            modPlacement = FindFirstByItemId(raid.SecureGrid, modItemId);
            if (modPlacement != null)
            {
                sourceGrid = raid.SecureGrid;
                return true;
            }

            return false;
        }

        private static GridItemPlacement FindFirstByItemId(InventoryGrid grid, string itemId)
        {
            if (grid == null || string.IsNullOrWhiteSpace(itemId))
            {
                return null;
            }

            for (int i = 0; i < grid.Placements.Count; i++)
            {
                GridItemPlacement p = grid.Placements[i];
                if (string.Equals(p.ItemId, itemId, StringComparison.Ordinal) && p.Quantity > 0)
                {
                    return p;
                }
            }

            return null;
        }

        internal static bool IsSingleFlag(WeaponAttachmentFlags flag)
        {
            int raw = (int)flag;
            return raw > 0 && (raw & (raw - 1)) == 0;
        }

        private static WeaponModdingActionResult Fail(
            WeaponModFailureReason reason,
            string messageDe,
            string weaponId = "",
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            return new WeaponModdingActionResult(false, reason, messageDe, weaponId, attachments);
        }

        private static RaidWeaponModdingActionResult FailRaid(
            WeaponModFailureReason reason,
            string messageDe,
            RaidModWeaponTarget target,
            string targetWeaponInstanceId,
            string weaponId = "",
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            return new RaidWeaponModdingActionResult(
                false,
                reason,
                messageDe,
                weaponId,
                target,
                targetWeaponInstanceId,
                attachments);
        }
    }
}
