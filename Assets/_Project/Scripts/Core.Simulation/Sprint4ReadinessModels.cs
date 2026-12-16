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
    /// Immutable effective weapon statistics snapshot computed from base config + attachments (e.g. suppressor noise reduction).
    /// Pure C#, zero engine references — ready for Sprint-4 modular weapon catalog and modding.
    /// </summary>
    public readonly struct WeaponStatsSnapshot
    {
        public string WeaponId { get; }
        public ActiveWeaponSlot Slot { get; }
        public int Damage { get; }
        public float RangeMeters { get; }
        public float CooldownSeconds { get; }
        public int MagazineCapacity { get; }
        public float ReloadSeconds { get; }
        public float NoiseRadiusMeters { get; }
        public float NoiseIntensity { get; }
        public WeaponAttachmentFlags Attachments { get; }

        public bool IsSuppressed => (Attachments & WeaponAttachmentFlags.Suppressor) != 0;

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
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            WeaponId = weaponId ?? string.Empty;
            Slot = slot;
            Damage = Math.Max(1, damage);
            RangeMeters = Math.Max(0.5f, SimMath.SanitizeFinite(rangeMeters, 2.0f));
            CooldownSeconds = Math.Max(0.05f, SimMath.SanitizeFinite(cooldownSeconds, 0.5f));
            MagazineCapacity = Math.Max(0, magazineCapacity);
            ReloadSeconds = Math.Max(0f, SimMath.SanitizeFinite(reloadSeconds, 1.5f));
            NoiseRadiusMeters = Math.Max(0f, SimMath.SanitizeFinite(noiseRadiusMeters, 0f));
            NoiseIntensity = SimMath.ClampFinite(noiseIntensity, 0f, 1f, 0f);
            Attachments = attachments;
        }

        public static WeaponStatsSnapshot FromCombatConfig(
            CombatAndNoiseConfig config,
            ActiveWeaponSlot slot,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None,
            float suppressorNoiseMultiplier = 0.35f)
        {
            CombatAndNoiseConfig cfg = config ?? CombatAndNoiseConfig.Default();
            if (slot == ActiveWeaponSlot.Firearm)
            {
                float noiseMul = (attachments & WeaponAttachmentFlags.Suppressor) != 0
                    ? SimMath.ClampFinite(suppressorNoiseMultiplier, 0.1f, 1.0f, 0.35f)
                    : 1.0f;
                int mag = (attachments & WeaponAttachmentFlags.ExtendedMagazine) != 0
                    ? cfg.FirearmMagazineCapacity + Math.Max(3, cfg.FirearmMagazineCapacity / 3)
                    : cfg.FirearmMagazineCapacity;
                return new WeaponStatsSnapshot(
                    cfg.FirearmWeaponId,
                    ActiveWeaponSlot.Firearm,
                    cfg.FirearmDamage,
                    cfg.FirearmRangeMeters,
                    cfg.FirearmCooldownSeconds,
                    mag,
                    cfg.FirearmReloadSeconds,
                    cfg.FirearmNoiseRadiusMeters * noiseMul,
                    cfg.FirearmNoiseIntensity * Math.Max(0.4f, noiseMul),
                    attachments);
            }

            return new WeaponStatsSnapshot(
                cfg.MeleeWeaponId,
                ActiveWeaponSlot.Melee,
                cfg.MeleeDamage,
                cfg.MeleeRangeMeters,
                cfg.MeleeCooldownSeconds,
                magazineCapacity: 0,
                reloadSeconds: 0f,
                cfg.MeleeNoiseRadiusMeters,
                cfg.MeleeNoiseIntensity,
                WeaponAttachmentFlags.None);
        }
    }
}
