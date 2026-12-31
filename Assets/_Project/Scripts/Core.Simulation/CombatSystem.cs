using System;

namespace ZSE.Core.Simulation
{
    public enum ActiveWeaponSlot
    {
        Unarmed = 0,
        Melee = 1,
        Firearm = 2
    }

    public enum AttackFailureReason
    {
        None = 0,
        Dead = 1,
        Cooldown = 2,
        Reloading = 3,
        InsufficientStamina = 4,
        OutOfAmmo = 5,
        WeaponNotEquipped = 6
    }

    public enum ShotgunReloadPhase
    {
        None = 0,
        Start = 1,
        InsertShell = 2,
        EndPump = 3
    }

    [Serializable]
    public sealed class MeleeWeaponConfigData
    {
        public string weaponId = "melee_crowbar";
        public string displayName = "Brechstange";
        public int damage = 34;
        public float rangeMeters = 2.4f;
        public float cooldownSeconds = 0.60f;
        public float staminaCost = 20.0f;
        public float noiseRadiusMeters = 5.5f;
        public float noiseIntensity = 0.35f;
    }

    [Serializable]
    public sealed class FirearmWeaponConfigData
    {
        public string weaponId = "gun_pistol_9mm";
        public string displayName = "9mm Pistole";
        public int damage = 45;
        public float rangeMeters = 34.0f;
        public float cooldownSeconds = 0.26f;
        public int magazineCapacity = 12;
        public float reloadSeconds = 1.5f;
        public float noiseRadiusMeters = 44.0f;
        public float noiseIntensity = 1.0f;
    }

    [Serializable]
    public sealed class CombatAndNoiseConfigData
    {
        public int playerMaxHp = 100;
        public float playerMaxMoveStamina = 100.0f;
        public float sprintStaminaPerSecond = 15.0f;
        public float moveStaminaRegenPerSecond = 20.0f;
        public float moveStaminaRegenDelaySeconds = 0.65f;
        public float sprintMinStaminaToStart = 10.0f;
        public float playerMaxCombatStamina = 100.0f;
        public float combatStaminaRegenPerSecond = 20.0f;
        public float combatStaminaRegenDelaySeconds = 0.65f;
        public float walkNoiseRadiusMeters = 5.0f;
        public float walkNoiseIntensity = 0.25f;
        public float sprintNoiseRadiusMeters = 15.0f;
        public float sprintNoiseIntensity = 0.62f;
        public float footstepNoiseIntervalSeconds = 0.55f;
        public float jumpStaminaCost = 18.0f;
        public float jumpCooldownSeconds = 0.25f;
        public float jumpNoiseRadiusMeters = 8.0f;
        public float jumpNoiseIntensity = 0.38f;
        public float landNoiseRadiusMeters = 11.5f;
        public float landNoiseIntensity = 0.52f;
        public float headshotDamageMultiplier = 1.75f;
        public MeleeWeaponConfigData melee = new MeleeWeaponConfigData();
        public FirearmWeaponConfigData firearm = new FirearmWeaponConfigData();
    }

    public sealed class CombatAndNoiseConfig
    {
        public const float DefaultJumpStaminaCost = 18.0f;
        public const float DefaultJumpCooldownSeconds = 0.25f;
        public const float DefaultJumpNoiseRadiusMeters = 8.0f;
        public const float DefaultJumpNoiseIntensity = 0.38f;
        public const float DefaultLandNoiseRadiusMeters = 11.5f;
        public const float DefaultLandNoiseIntensity = 0.52f;

        public int PlayerMaxHp { get; }
        public float PlayerMaxMoveStamina { get; }
        public float SprintStaminaPerSecond { get; }
        public float MoveStaminaRegenPerSecond { get; }
        public float MoveStaminaRegenDelaySeconds { get; }
        public float SprintMinStaminaToStart { get; }
        public float PlayerMaxCombatStamina { get; }
        public float CombatStaminaRegenPerSecond { get; }
        public float CombatStaminaRegenDelaySeconds { get; }
        public float WalkNoiseRadiusMeters { get; }
        public float WalkNoiseIntensity { get; }
        public float SprintNoiseRadiusMeters { get; }
        public float SprintNoiseIntensity { get; }
        public float FootstepNoiseIntervalSeconds { get; }
        public float JumpStaminaCost { get; }
        public float JumpCooldownSeconds { get; }
        public float JumpNoiseRadiusMeters { get; }
        public float JumpNoiseIntensity { get; }
        public float LandNoiseRadiusMeters { get; }
        public float LandNoiseIntensity { get; }
        public float HeadshotDamageMultiplier { get; }

        public string MeleeWeaponId { get; }
        public string MeleeDisplayName { get; }
        public int MeleeDamage { get; }
        public float MeleeRangeMeters { get; }
        public float MeleeCooldownSeconds { get; }
        public float MeleeStaminaCost { get; }
        public float MeleeNoiseRadiusMeters { get; }
        public float MeleeNoiseIntensity { get; }

        public string FirearmWeaponId { get; }
        public string FirearmDisplayName { get; }
        public int FirearmDamage { get; }
        public float FirearmRangeMeters { get; }
        public float FirearmCooldownSeconds { get; }
        public int FirearmMagazineCapacity { get; }
        public float FirearmReloadSeconds { get; }
        public float FirearmNoiseRadiusMeters { get; }
        public float FirearmNoiseIntensity { get; }

        private CombatAndNoiseConfig(CombatAndNoiseConfigData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.playerMaxHp <= 0) throw new ArgumentOutOfRangeException(nameof(data.playerMaxHp));
            if (data.playerMaxMoveStamina <= 0f) throw new ArgumentOutOfRangeException(nameof(data.playerMaxMoveStamina));
            if (data.playerMaxCombatStamina <= 0f) throw new ArgumentOutOfRangeException(nameof(data.playerMaxCombatStamina));
            if (data.melee == null) throw new ArgumentNullException(nameof(data.melee));
            if (data.firearm == null) throw new ArgumentNullException(nameof(data.firearm));
            if (data.melee.damage <= 0 || data.melee.rangeMeters <= 0f || data.melee.cooldownSeconds <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(data.melee), "Invalid melee weapon config.");
            }

            if (data.firearm.damage <= 0 || data.firearm.rangeMeters <= 0f ||
                data.firearm.cooldownSeconds <= 0f || data.firearm.magazineCapacity <= 0 ||
                data.firearm.reloadSeconds <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(data.firearm), "Invalid firearm weapon config.");
            }

            PlayerMaxHp = data.playerMaxHp;
            PlayerMaxMoveStamina = data.playerMaxMoveStamina;
            SprintStaminaPerSecond = Math.Max(0f, data.sprintStaminaPerSecond);
            MoveStaminaRegenPerSecond = Math.Max(0f, data.moveStaminaRegenPerSecond);
            MoveStaminaRegenDelaySeconds = Math.Max(0f, data.moveStaminaRegenDelaySeconds);
            SprintMinStaminaToStart = Math.Max(0f, data.sprintMinStaminaToStart);

            PlayerMaxCombatStamina = data.playerMaxCombatStamina;
            CombatStaminaRegenPerSecond = Math.Max(0f, data.combatStaminaRegenPerSecond);
            CombatStaminaRegenDelaySeconds = Math.Max(0f, data.combatStaminaRegenDelaySeconds);

            WalkNoiseRadiusMeters = Math.Max(0f, data.walkNoiseRadiusMeters);
            WalkNoiseIntensity = Math.Clamp(data.walkNoiseIntensity, 0f, 1f);
            SprintNoiseRadiusMeters = Math.Max(0f, data.sprintNoiseRadiusMeters);
            SprintNoiseIntensity = Math.Clamp(data.sprintNoiseIntensity, 0f, 1f);
            FootstepNoiseIntervalSeconds = Math.Max(0.1f, data.footstepNoiseIntervalSeconds);
            JumpStaminaCost = SimMath.IsFinite(data.jumpStaminaCost) && data.jumpStaminaCost > 0f
                ? data.jumpStaminaCost
                : DefaultJumpStaminaCost;
            JumpCooldownSeconds = SimMath.IsFinite(data.jumpCooldownSeconds) && data.jumpCooldownSeconds >= 0f
                ? Math.Clamp(data.jumpCooldownSeconds, 0f, 5.0f)
                : DefaultJumpCooldownSeconds;
            JumpNoiseRadiusMeters = SimMath.IsFinite(data.jumpNoiseRadiusMeters) && data.jumpNoiseRadiusMeters >= 0f
                ? data.jumpNoiseRadiusMeters
                : DefaultJumpNoiseRadiusMeters;
            JumpNoiseIntensity = SimMath.ClampFinite(data.jumpNoiseIntensity, 0f, 1f, DefaultJumpNoiseIntensity);
            LandNoiseRadiusMeters = SimMath.IsFinite(data.landNoiseRadiusMeters) && data.landNoiseRadiusMeters >= 0f
                ? data.landNoiseRadiusMeters
                : DefaultLandNoiseRadiusMeters;
            LandNoiseIntensity = SimMath.ClampFinite(data.landNoiseIntensity, 0f, 1f, DefaultLandNoiseIntensity);
            HeadshotDamageMultiplier = SimMath.IsFinite(data.headshotDamageMultiplier)
                ? Math.Max(1.0f, data.headshotDamageMultiplier)
                : CombatImpactRules.DefaultHeadshotDamageMultiplier;

            MeleeWeaponId = string.IsNullOrWhiteSpace(data.melee.weaponId) ? "melee_crowbar" : data.melee.weaponId.Trim();
            MeleeDisplayName = string.IsNullOrWhiteSpace(data.melee.displayName) ? "Brechstange" : data.melee.displayName.Trim();
            MeleeDamage = data.melee.damage;
            MeleeRangeMeters = data.melee.rangeMeters;
            MeleeCooldownSeconds = data.melee.cooldownSeconds;
            MeleeStaminaCost = Math.Max(0f, data.melee.staminaCost);
            MeleeNoiseRadiusMeters = Math.Max(0f, data.melee.noiseRadiusMeters);
            MeleeNoiseIntensity = Math.Clamp(data.melee.noiseIntensity, 0f, 1f);

            FirearmWeaponId = string.IsNullOrWhiteSpace(data.firearm.weaponId) ? "gun_pistol_9mm" : data.firearm.weaponId.Trim();
            FirearmDisplayName = string.IsNullOrWhiteSpace(data.firearm.displayName) ? "9mm Pistole" : data.firearm.displayName.Trim();
            FirearmDamage = data.firearm.damage;
            FirearmRangeMeters = data.firearm.rangeMeters;
            FirearmCooldownSeconds = data.firearm.cooldownSeconds;
            FirearmMagazineCapacity = data.firearm.magazineCapacity;
            FirearmReloadSeconds = data.firearm.reloadSeconds;
            FirearmNoiseRadiusMeters = Math.Max(0f, data.firearm.noiseRadiusMeters);
            FirearmNoiseIntensity = Math.Clamp(data.firearm.noiseIntensity, 0f, 1f);
        }

        public static CombatAndNoiseConfig FromData(CombatAndNoiseConfigData data) => new CombatAndNoiseConfig(data);
        public static CombatAndNoiseConfig Default() => new CombatAndNoiseConfig(new CombatAndNoiseConfigData());
    }

    public readonly struct AttackAttemptResult
    {
        public bool Succeeded { get; }
        public ActiveWeaponSlot WeaponSlot { get; }
        public int Damage { get; }
        public float RangeMeters { get; }
        public NoiseEvent EmittedNoise { get; }
        public AttackFailureReason FailureReason { get; }
        public int PelletCount { get; }

        public AttackAttemptResult(
            bool succeeded,
            ActiveWeaponSlot weaponSlot,
            int damage,
            float rangeMeters,
            NoiseEvent emittedNoise,
            AttackFailureReason failureReason,
            int pelletCount = 1)
        {
            Succeeded = succeeded;
            WeaponSlot = weaponSlot;
            Damage = damage;
            RangeMeters = rangeMeters;
            EmittedNoise = emittedNoise;
            FailureReason = failureReason;
            PelletCount = Math.Max(1, pelletCount);
        }
    }

    /// <summary>
    /// Issue #38: Single deterministic leg-stamina sprint rule shared by the local/Host player
    /// (<see cref="PlayerCombatState"/>), Co-op Client prediction and Host-authoritative remote
    /// participants (<see cref="CoopRaidParticipantSystem"/>), so no copy of the rule can drift.
    /// </summary>
    public static class LegStaminaRules
    {
        public const float SprintEndThreshold = 0.01f;
        public const float MinLandNoiseImpactSpeedMps = 1.5f;
        public const float ReferenceLandImpactSpeedMps = 6.434283f; // sqrt(2 * 18 * 1.15)
        public const float MinLandNoiseRadiusScale = 0.35f;
        public const float MaxLandNoiseRadiusScale = 2.0f;
        public const float MinLandNoiseIntensityScale = 0.35f;
        public const float MaxLandNoiseIntensityScale = 1.75f;

        /// <summary>Computes the effective leg-stamina cost of a jump, sanitized and clamped > 0.</summary>
        public static float ComputeEffectiveJumpStaminaCost(
            CombatAndNoiseConfig config,
            float carryWeightStaminaMultiplier = 1.0f,
            float jumpStaminaCostMultiplier = 1.0f)
        {
            if (config == null)
            {
                return 0f;
            }

            float baseCost = SimMath.IsFinite(config.JumpStaminaCost) && config.JumpStaminaCost > 0f
                ? config.JumpStaminaCost
                : CombatAndNoiseConfig.DefaultJumpStaminaCost;
            float weightMul = SimMath.ClampFinite(carryWeightStaminaMultiplier, 0.5f, 10.0f, 1.0f);
            float skillMul = SimMath.ClampFinite(jumpStaminaCostMultiplier, 0.40f, 1.0f, 1.0f);
            float effective = baseCost * weightMul * skillMul;
            return SimMath.IsFinite(effective) && effective > 0.01f ? effective : 0.01f;
        }

        /// <summary>
        /// Single deterministic jump stamina consumption rule shared by local/Host (<see cref="PlayerCombatState"/>),
        /// Co-op Client prediction, and Host-authoritative remote participants (<see cref="CoopRaidParticipantSystem"/>).
        /// </summary>
        public static bool TryConsumeJump(
            CombatAndNoiseConfig config,
            bool isAlive,
            float carryWeightStaminaMultiplier,
            float jumpStaminaCostMultiplier,
            float regenDelayMultiplier,
            ref float currentStamina,
            ref float regenDelayRemaining,
            ref float jumpCooldownRemaining)
        {
            if (config == null || !isAlive)
            {
                return false;
            }

            if (SimMath.IsFinite(jumpCooldownRemaining) && jumpCooldownRemaining > 0f)
            {
                return false;
            }

            float current = SimMath.ClampFinite(currentStamina, 0f, float.MaxValue, 0f);
            float effectiveCost = ComputeEffectiveJumpStaminaCost(config, carryWeightStaminaMultiplier, jumpStaminaCostMultiplier);
            if (current < effectiveCost)
            {
                return false;
            }

            float delayMul = SimMath.ClampFinite(regenDelayMultiplier, 0.1f, 2.0f, 1.0f);
            currentStamina = Math.Max(0f, current - effectiveCost);
            regenDelayRemaining = config.MoveStaminaRegenDelaySeconds * delayMul;
            jumpCooldownRemaining = Math.Max(0f, config.JumpCooldownSeconds);
            return true;
        }

        /// <summary>
        /// Computes landing noise radius and intensity scaled by downward impact speed relative to a normal jump
        /// (<see cref="ReferenceLandImpactSpeedMps"/>) and the player's movement noise multiplier.
        /// Ignores NaN, negative, and tiny impacts below <see cref="MinLandNoiseImpactSpeedMps"/>.
        /// </summary>
        public static bool TryComputeLandingNoise(
            CombatAndNoiseConfig config,
            float impactSpeedMps,
            float movementNoiseRadiusMultiplier,
            out float radiusMeters,
            out float intensity)
        {
            radiusMeters = 0f;
            intensity = 0f;
            if (config == null || !SimMath.IsFinite(impactSpeedMps) || impactSpeedMps < MinLandNoiseImpactSpeedMps)
            {
                return false;
            }

            float speedRatio = impactSpeedMps / ReferenceLandImpactSpeedMps;
            float radiusScale = Math.Clamp(speedRatio, MinLandNoiseRadiusScale, MaxLandNoiseRadiusScale);
            float intensityScale = Math.Clamp(0.45f + (0.55f * speedRatio), MinLandNoiseIntensityScale, MaxLandNoiseIntensityScale);
            float moveNoiseMul = SimMath.ClampFinite(movementNoiseRadiusMultiplier, 0.45f, 1.0f, 1.0f);

            radiusMeters = Math.Max(0f, config.LandNoiseRadiusMeters * radiusScale * moveNoiseMul);
            intensity = Math.Clamp(config.LandNoiseIntensity * intensityScale, 0f, 1f);
            return true;
        }

        /// <summary>Advances one sprint/regen step and returns whether the player is actually sprinting.</summary>
        public static bool Step(
            CombatAndNoiseConfig config,
            float dt,
            bool isMoving,
            bool wantsSprint,
            float effectiveMaxStamina,
            float drainMultiplier,
            ref float currentStamina,
            ref float regenDelayRemaining,
            ref bool wasSprinting,
            float regenMultiplier = 1.0f,
            float regenDelayMultiplier = 1.0f)
        {
            if (config == null || float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
            {
                return wasSprinting;
            }

            float max = SimMath.ClampFinite(effectiveMaxStamina, 1f, config.PlayerMaxMoveStamina, config.PlayerMaxMoveStamina);
            float current = SimMath.ClampFinite(currentStamina, 0f, max, max);
            bool canSprint = isMoving && wantsSprint &&
                             (wasSprinting ? current > SprintEndThreshold : current >= config.SprintMinStaminaToStart);

            bool sprinting;
            if (canSprint)
            {
                float drainRate = config.SprintStaminaPerSecond * Math.Max(0.1f, SimMath.SanitizeFinite(drainMultiplier, 1f));
                float delayMul = SimMath.ClampFinite(regenDelayMultiplier, 0.1f, 2.0f, 1.0f);
                current = Math.Max(0f, current - (drainRate * dt));
                regenDelayRemaining = config.MoveStaminaRegenDelaySeconds * delayMul;
                sprinting = current > SprintEndThreshold;
            }
            else
            {
                sprinting = false;
                float regenDt = dt;
                if (regenDelayRemaining > 0f)
                {
                    if (regenDt <= regenDelayRemaining)
                    {
                        regenDelayRemaining -= regenDt;
                        regenDt = 0f;
                    }
                    else
                    {
                        regenDt -= regenDelayRemaining;
                        regenDelayRemaining = 0f;
                    }
                }

                if (regenDt > 0f && current < max)
                {
                    float regMul = SimMath.ClampFinite(regenMultiplier, 0.1f, 3.0f, 1.0f);
                    current = Math.Min(max, current + (config.MoveStaminaRegenPerSecond * regMul * regenDt));
                }
            }

            currentStamina = current;
            wasSprinting = sprinting;
            return sprinting;
        }
    }

    /// <summary>
    /// Deterministic player combat, split stamina (Move/Leg stamina vs. Combat/Arm stamina),
    /// ammo/reload, and noise emission state for a single raid.
    /// </summary>
    public sealed class PlayerCombatState
    {
        public const float AirborneSpreadMultiplier = 1.40f;
        public const float BaseShotgunReloadSeconds = 2.45f;
        public const float ShotgunReloadStartSeconds = 0.28f;
        public const float ShotgunReloadInsertShellSeconds = 0.42f;
        public const float ShotgunReloadEndPumpSeconds = 0.34f;
        public const float MagazineReloadMagOutThreshold01 = 0.18f;
        public const float MagazineReloadMagInThreshold01 = 0.62f;
        public const float MagazineReloadBoltRackThreshold01 = 0.88f;

        public const int UnarmedFallbackDamage = 14;
        public const float UnarmedFallbackRangeMeters = 1.9f;
        public const float UnarmedFallbackCooldownSeconds = 0.42f;
        public const float UnarmedFallbackStaminaCost = 10.0f;
        public const float UnarmedFallbackNoiseRadiusMeters = 3.5f;
        public const float UnarmedFallbackNoiseIntensity = 0.20f;
        private const float UnarmedFallbackRange = UnarmedFallbackRangeMeters;

        private struct EquippedWeaponSlotRuntime
        {
            public bool HasWeapon;
            public bool IsFirearm;
            public bool FromCatalog;
            public string WeaponId;
            public string DisplayName;
            public WeaponStatsSnapshot BaseStats;
            public WeaponStatsSnapshot EffectiveStats;
            public int AmmoInMagazine;
            public WeaponFireMode ActiveFireMode;
        }

        private EquippedWeaponSlotRuntime _slot0;
        private EquippedWeaponSlotRuntime _slot1;
        private ActiveRaidLoadout _boundLoadout;

        private float _moveStaminaRegenDelayRemaining;
        private float _combatStaminaRegenDelayRemaining;
        private float _footstepNoiseTimer;
        private bool _wasSprinting;
        private WeaponStatsSnapshot _baseMeleeStats;
        private WeaponStatsSnapshot _baseFirearmStats;
        private WeaponStatsSnapshot _meleeStats;
        private WeaponStatsSnapshot _firearmStats;
        private WeaponCatalogConfig _weaponCatalog;
        private bool _meleeFromCatalog;
        private bool _firearmFromCatalog;
        private string _meleeDisplayName;
        private string _firearmDisplayName;
        private WeaponFireMode _activeFireMode = WeaponFireMode.Semi;
        private int _burstShotsRemaining;
        private float _currentSpreadBloomDegrees;
        private float _moveSlowMultiplier = 1.0f;
        private float _shotgunPhaseDurationSeconds;
        private float _shotgunPhaseRemainingSeconds;
        private float _shotgunReloadScale = 1.0f;
        private bool _magOutEmitted;
        private bool _magInEmitted;
        private bool _boltRackEmitted;
        private int _reloadStageVariantCounter;

        public event Action<WeaponReloadFoleyStage, int> ReloadStageTriggered;

        public CombatAndNoiseConfig Config { get; }
        public int MaxHp => Config.PlayerMaxHp + ProgressionModifiers.MaxHpBonus;
        public int EffectiveMaxHp { get; private set; }
        public int CurrentHp { get; private set; }
        public bool IsDead => CurrentHp <= 0;

        public float MaxMoveStamina => Config.PlayerMaxMoveStamina;
        public float EffectiveMaxMoveStamina { get; private set; }
        public float CurrentMoveStamina { get; private set; }
        public float MaxCombatStamina => Config.PlayerMaxCombatStamina;
        public float EffectiveMaxCombatStamina { get; private set; }
        public float CurrentCombatStamina { get; private set; }
        public float SprintStaminaCostMultiplier { get; private set; } = 1.0f;
        public float JumpCooldownRemaining { get; private set; }
        public PlayerProgressionModifiers ProgressionModifiers { get; private set; } = PlayerProgressionModifiers.Identity;
        public bool IsSprinting { get; private set; }

        public int ActiveSlotIndex { get; private set; }
        public WeaponLoadoutSlot ActiveLoadoutSlot => ActiveSlotIndex switch
        {
            0 => WeaponLoadoutSlot.Slot1,
            1 => WeaponLoadoutSlot.Slot2,
            _ => WeaponLoadoutSlot.Fists
        };
        public bool HasSlot1Weapon => _slot0.HasWeapon;
        public bool HasSlot2Weapon => _slot1.HasWeapon;
        public bool HasAnyMeleeWeapon => (_slot0.HasWeapon && !_slot0.IsFirearm) || (_slot1.HasWeapon && !_slot1.IsFirearm);
        public bool HasUnarmedFistsFallback => !HasAnyMeleeWeapon;

        public bool HasMeleeWeapon { get; private set; }
        public bool HasFirearm { get; private set; }
        public ActiveWeaponSlot ActiveSlot { get; private set; }
        public string ActiveMeleeWeaponId => _meleeStats.WeaponId;
        public string ActiveFirearmWeaponId => _firearmStats.WeaponId;

        public static WeaponStatsSnapshot BuildUnarmedStatsSnapshot(PlayerProgressionModifiers modifiers = null)
        {
            PlayerProgressionModifiers mods = modifiers ?? PlayerProgressionModifiers.Identity;
            WeaponClassModifiers wm = mods.GetWeaponModifiers(WeaponClass.MeleeLight);
            int dmg = Math.Max(1, (int)Math.Round(UnarmedFallbackDamage * wm.DamageMul, MidpointRounding.AwayFromZero));
            float stamCost = Math.Max(1f, UnarmedFallbackStaminaCost * mods.CombatArmStaminaCostMultiplier);
            float cooldown = Math.Max(0.18f, UnarmedFallbackCooldownSeconds);
            return new WeaponStatsSnapshot(
                "unarmed",
                ActiveWeaponSlot.Unarmed,
                dmg,
                UnarmedFallbackRangeMeters,
                cooldown,
                0,
                0f,
                UnarmedFallbackNoiseRadiusMeters,
                UnarmedFallbackNoiseIntensity,
                WeaponAttachmentFlags.None,
                string.Empty,
                1,
                stamCost,
                0f,
                0f,
                0.7f,
                0f,
                1.0f,
                1.0f,
                CoopFriendlyFireRules.MeleeMinFacingDot,
                1,
                weaponClass: WeaponClass.None);
        }

        public string GetWeaponIdInSlot(int slotIndex) =>
            slotIndex == 0 ? (_slot0.HasWeapon ? _slot0.WeaponId : string.Empty) : (slotIndex == 1 && _slot1.HasWeapon ? _slot1.WeaponId : string.Empty);

        public bool IsSlotFirearm(int slotIndex) =>
            slotIndex == 0 ? (_slot0.HasWeapon && _slot0.IsFirearm) : (slotIndex == 1 && _slot1.HasWeapon && _slot1.IsFirearm);

        public int GetAmmoInMagazineForSlot(int slotIndex) =>
            slotIndex == ActiveSlotIndex
                ? AmmoInMagazine
                : (slotIndex == 0 ? _slot0.AmmoInMagazine : (slotIndex == 1 ? _slot1.AmmoInMagazine : 0));

        public string GetAmmoItemIdForSlot(int slotIndex) =>
            slotIndex == 0
                ? (_slot0.HasWeapon && _slot0.IsFirearm ? _slot0.EffectiveStats.AmmoItemId : string.Empty)
                : (slotIndex == 1 && _slot1.HasWeapon && _slot1.IsFirearm ? _slot1.EffectiveStats.AmmoItemId : string.Empty);

        public WeaponAttachmentFlags GetAttachmentsForSlot(int slotIndex) =>
            slotIndex == 0
                ? (_slot0.HasWeapon && _slot0.IsFirearm ? _slot0.EffectiveStats.Attachments : WeaponAttachmentFlags.None)
                : (slotIndex == 1 && _slot1.HasWeapon && _slot1.IsFirearm ? _slot1.EffectiveStats.Attachments : WeaponAttachmentFlags.None);

        public WeaponStatsSnapshot GetWeaponStatsForSlot(int slotIndex)
        {
            if (slotIndex == 0 && _slot0.HasWeapon) return _slot0.EffectiveStats;
            if (slotIndex == 1 && _slot1.HasWeapon) return _slot1.EffectiveStats;
            return BuildUnarmedStatsSnapshot(ProgressionModifiers);
        }

        public int GetTotalAmmoForCaliber(string ammoItemId)
        {
            if (string.IsNullOrWhiteSpace(ammoItemId)) return TotalAmmo;
            string target = ammoItemId.Trim();
            SaveActiveSlotState();
            int magSum = 0;
            if (_slot0.HasWeapon && _slot0.IsFirearm && string.Equals(_slot0.EffectiveStats.AmmoItemId, target, StringComparison.Ordinal))
            {
                magSum += _slot0.AmmoInMagazine;
            }
            if (_slot1.HasWeapon && _slot1.IsFirearm && string.Equals(_slot1.EffectiveStats.AmmoItemId, target, StringComparison.Ordinal))
            {
                magSum += _slot1.AmmoInMagazine;
            }

            if (ActiveSlot == ActiveWeaponSlot.Firearm && string.Equals(ActiveAmmoItemId, target, StringComparison.Ordinal))
            {
                return magSum + AmmoInReserve;
            }

            if (_boundLoadout != null)
            {
                return _boundLoadout.BackpackGrid.GetCount(target);
            }

            return string.Equals(ActiveAmmoItemId, target, StringComparison.Ordinal) ? TotalAmmo : magSum;
        }

        private int GetFirearmViewSlotIndex()
        {
            if (ActiveSlotIndex == 0 && _slot0.HasWeapon && _slot0.IsFirearm) return 0;
            if (ActiveSlotIndex == 1 && _slot1.HasWeapon && _slot1.IsFirearm) return 1;
            if (_slot1.HasWeapon && _slot1.IsFirearm) return 1;
            if (_slot0.HasWeapon && _slot0.IsFirearm) return 0;
            return -1;
        }

        private int GetOtherFirearmMagAmmo(int slotIndex, string ammoItemId)
        {
            if (string.IsNullOrWhiteSpace(ammoItemId)) return 0;
            int otherIdx = slotIndex == 0 ? 1 : (slotIndex == 1 ? 0 : -1);
            if (otherIdx < 0) return 0;
            ref EquippedWeaponSlotRuntime other = ref (otherIdx == 0 ? ref _slot0 : ref _slot1);
            if (other.HasWeapon && other.IsFirearm && string.Equals(other.EffectiveStats.AmmoItemId, ammoItemId, StringComparison.Ordinal))
            {
                return other.AmmoInMagazine;
            }

            return 0;
        }
        public string ActiveAmmoItemId => _firearmStats.AmmoItemId;
        public WeaponAttachmentFlags ActiveFirearmAttachments => _firearmStats.Attachments;
        public int ActiveFirearmMagazineCapacity => Math.Max(1, _firearmStats.MagazineCapacity);
        public WeaponFireMode ActiveFireMode => _activeFireMode;
        public WeaponFireModeFlags SupportedFireModes => ActiveSlot == ActiveWeaponSlot.Firearm ? _firearmStats.SupportedFireModes : WeaponFireModeFlags.None;
        public bool CanToggleFireMode => !IsDead && HasFirearm && ActiveSlot == ActiveWeaponSlot.Firearm && _firearmStats.CanToggleFireMode;
        public bool IsBurstActive => _burstShotsRemaining > 0;
        public int BurstShotsRemaining => _burstShotsRemaining;
        public float CurrentSpreadBloomDegrees => _currentSpreadBloomDegrees;
        public float MoveSlowRemainingSeconds { get; private set; }
        public float ActiveMoveSlowMultiplier => MoveSlowRemainingSeconds > 0f ? _moveSlowMultiplier : 1.0f;

        public int AmmoInMagazine { get; private set; }
        public int AmmoInReserve { get; private set; }
        public int TotalAmmo => AmmoInMagazine + AmmoInReserve;
        public bool IsReloading { get; private set; }
        public bool IsShotgunShellReload { get; private set; }
        public ShotgunReloadPhase ActiveShotgunReloadPhase { get; private set; }
        public float ReloadTotalDurationSeconds { get; private set; }
        public float ReloadRemainingSeconds { get; private set; }
        public float ReloadProgress01 => IsReloading && ReloadTotalDurationSeconds > 0.0001f
            ? Math.Clamp(1f - (ReloadRemainingSeconds / ReloadTotalDurationSeconds), 0f, 1f)
            : 0f;
        public float ShotgunShellStageProgress01 => IsReloading && IsShotgunShellReload && _shotgunPhaseDurationSeconds > 0.0001f
            ? Math.Clamp(1f - (_shotgunPhaseRemainingSeconds / _shotgunPhaseDurationSeconds), 0f, 1f)
            : 0f;
        public int ShotgunShellsInsertedThisReload { get; private set; }
        public bool CanInterruptReloadToFire =>
            IsReloading &&
            IsShotgunShellReload &&
            ActiveSlot == ActiveWeaponSlot.Firearm &&
            HasFirearm &&
            AmmoInMagazine >= 1;
        public float AttackCooldownRemaining { get; private set; }

        public double ElapsedTimeSeconds { get; private set; }
        public long TickCount { get; private set; }
        public float LastNoiseIntensity { get; private set; }
        public float LastNoiseRadiusMeters { get; private set; }
        public NoiseSourceType LastNoiseSource { get; private set; }

        public PlayerCombatState(CombatAndNoiseConfig config)
        {
            Config = config ?? throw new ArgumentNullException(nameof(config));
            ResetForRaid(hasMelee: true, hasFirearm: true, totalAmmo: 24);
        }

        public void ResetForRaid(bool hasMelee, bool hasFirearm, int totalAmmo)
        {
            EffectiveMaxHp = Config.PlayerMaxHp;
            EffectiveMaxMoveStamina = Config.PlayerMaxMoveStamina;
            EffectiveMaxCombatStamina = Config.PlayerMaxCombatStamina;
            SprintStaminaCostMultiplier = 1.0f;
            JumpCooldownRemaining = 0f;
            ProgressionModifiers = PlayerProgressionModifiers.Identity;
            CurrentHp = Config.PlayerMaxHp;
            CurrentMoveStamina = Config.PlayerMaxMoveStamina;
            CurrentCombatStamina = Config.PlayerMaxCombatStamina;
            _moveStaminaRegenDelayRemaining = 0f;
            _combatStaminaRegenDelayRemaining = 0f;
            _footstepNoiseTimer = 0f;
            _wasSprinting = false;
            IsSprinting = false;

            HasMeleeWeapon = hasMelee;
            HasFirearm = hasFirearm;
            _boundLoadout = null;
            _weaponCatalog = null;
            _meleeFromCatalog = false;
            _firearmFromCatalog = false;
            _baseMeleeStats = WeaponStatsSnapshot.FromCombatConfig(Config, ActiveWeaponSlot.Melee);
            _baseFirearmStats = WeaponStatsSnapshot.FromCombatConfig(Config, ActiveWeaponSlot.Firearm);
            _meleeStats = _baseMeleeStats;
            _firearmStats = _baseFirearmStats;
            _meleeDisplayName = Config.MeleeDisplayName;
            _firearmDisplayName = Config.FirearmDisplayName;
            _activeFireMode = _firearmStats.DefaultFireMode;
            _burstShotsRemaining = 0;
            _currentSpreadBloomDegrees = 0f;
            MoveSlowRemainingSeconds = 0f;
            _moveSlowMultiplier = 1.0f;

            int clampedAmmo = Math.Max(0, totalAmmo);
            if (hasFirearm)
            {
                AmmoInMagazine = Math.Min(_firearmStats.MagazineCapacity, clampedAmmo);
                AmmoInReserve = clampedAmmo - AmmoInMagazine;
            }
            else
            {
                AmmoInMagazine = 0;
                AmmoInReserve = clampedAmmo;
            }

            _slot0 = new EquippedWeaponSlotRuntime
            {
                HasWeapon = hasMelee,
                IsFirearm = false,
                FromCatalog = false,
                WeaponId = _baseMeleeStats.WeaponId,
                DisplayName = _meleeDisplayName,
                BaseStats = _baseMeleeStats,
                EffectiveStats = _meleeStats,
                AmmoInMagazine = 0,
                ActiveFireMode = WeaponFireMode.Semi
            };
            _slot1 = new EquippedWeaponSlotRuntime
            {
                HasWeapon = hasFirearm,
                IsFirearm = true,
                FromCatalog = false,
                WeaponId = _baseFirearmStats.WeaponId,
                DisplayName = _firearmDisplayName,
                BaseStats = _baseFirearmStats,
                EffectiveStats = _firearmStats,
                AmmoInMagazine = AmmoInMagazine,
                ActiveFireMode = _activeFireMode
            };

            ClearReloadState();
            _reloadStageVariantCounter = 0;
            AttackCooldownRemaining = 0f;

            if (hasMelee)
            {
                ActiveSlotIndex = 0;
                ActiveSlot = ActiveWeaponSlot.Melee;
            }
            else if (hasFirearm)
            {
                ActiveSlotIndex = 1;
                ActiveSlot = ActiveWeaponSlot.Firearm;
            }
            else
            {
                ActiveSlotIndex = 2;
                ActiveSlot = ActiveWeaponSlot.Unarmed;
            }

            ElapsedTimeSeconds = 0.0;
            TickCount = 0;
            LastNoiseIntensity = 0f;
            LastNoiseRadiusMeters = 0f;
            LastNoiseSource = NoiseSourceType.FootstepWalk;
        }

        public void ResetFromRaidLoadout(
            ActiveRaidLoadout loadout,
            string ammoItemId = null,
            WeaponCatalogConfig weaponCatalog = null,
            PlayerProgressionModifiers progressionModifiers = null)
        {
            if (loadout == null)
            {
                ResetForRaid(false, false, 0);
                return;
            }

            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            int fallbackAmmo = !string.IsNullOrWhiteSpace(ammoItemId)
                ? loadout.CarriedItems.GetCount(ammoItemId.Trim())
                : loadout.CarriedItems.GetCount(!string.IsNullOrWhiteSpace(loadout.AmmoItemId) ? loadout.AmmoItemId : "ammo_9mm");

            ResetForRaid(loadout.HasMeleeWeapon, loadout.HasFirearm, fallbackAmmo);
            _boundLoadout = loadout;
            _weaponCatalog = catalog;

            BuildRuntimeSlot(0, loadout.Slot1WeaponId, loadout.Slot1Attachments, loadout.Slot1AmmoItemId, catalog, out _slot0);
            BuildRuntimeSlot(1, loadout.Slot2WeaponId, loadout.Slot2Attachments, loadout.Slot2AmmoItemId, catalog, out _slot1);

            if (progressionModifiers != null)
            {
                ProgressionModifiers = progressionModifiers;
                ApplyProgressionModifiers(progressionModifiers);
            }
            else
            {
                RebuildEffectiveWeaponStats();
            }

            // Initialize magazines cleanly across both slots (handling shared caliber without duplicating rounds!).
            var allocatedByCaliber = new System.Collections.Generic.Dictionary<string, int>(StringComparer.Ordinal);
            InitializeSlotMagazine(ref _slot0, loadout, allocatedByCaliber);
            InitializeSlotMagazine(ref _slot1, loadout, allocatedByCaliber);

            HasMeleeWeapon = (_slot0.HasWeapon && !_slot0.IsFirearm) || (_slot1.HasWeapon && !_slot1.IsFirearm);
            HasFirearm = (_slot0.HasWeapon && _slot0.IsFirearm) || (_slot1.HasWeapon && _slot1.IsFirearm);

            if (_slot0.HasWeapon)
            {
                ActiveSlotIndex = 0;
            }
            else if (_slot1.HasWeapon)
            {
                ActiveSlotIndex = 1;
            }
            else
            {
                ActiveSlotIndex = 2;
            }

            LoadActiveSlotIntoView(recomputeReserveFromLoadout: true);
        }

        private void BuildRuntimeSlot(
            int slotIndex,
            string weaponId,
            WeaponAttachmentFlags attachments,
            string explicitAmmoId,
            WeaponCatalogConfig catalog,
            out EquippedWeaponSlotRuntime runtime)
        {
            runtime = default;
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                return;
            }

            string normalized = weaponId.Trim();
            if (catalog != null && catalog.TryGetWeapon(normalized, out WeaponDefinition def))
            {
                bool isFirearm = def.Slot == ActiveWeaponSlot.Firearm;
                WeaponStatsSnapshot baseSnap = catalog.BuildWeaponStatsSnapshot(def.WeaponId, isFirearm ? attachments : WeaponAttachmentFlags.None);
                runtime = new EquippedWeaponSlotRuntime
                {
                    HasWeapon = true,
                    IsFirearm = isFirearm,
                    FromCatalog = true,
                    WeaponId = def.WeaponId,
                    DisplayName = def.DisplayName,
                    BaseStats = baseSnap,
                    EffectiveStats = baseSnap,
                    AmmoInMagazine = 0,
                    ActiveFireMode = isFirearm ? baseSnap.DefaultFireMode : WeaponFireMode.Semi
                };
                return;
            }

            bool fallbackIsFirearm = string.Equals(normalized, Config.FirearmWeaponId, StringComparison.Ordinal) ||
                                     (!string.Equals(normalized, Config.MeleeWeaponId, StringComparison.Ordinal) && slotIndex == 1);
            ActiveWeaponSlot catSlot = fallbackIsFirearm ? ActiveWeaponSlot.Firearm : ActiveWeaponSlot.Melee;
            WeaponStatsSnapshot fb = WeaponStatsSnapshot.FromCombatConfig(Config, catSlot, fallbackIsFirearm ? attachments : WeaponAttachmentFlags.None);
            runtime = new EquippedWeaponSlotRuntime
            {
                HasWeapon = true,
                IsFirearm = fallbackIsFirearm,
                FromCatalog = false,
                WeaponId = normalized,
                DisplayName = fallbackIsFirearm ? Config.FirearmDisplayName : Config.MeleeDisplayName,
                BaseStats = fb,
                EffectiveStats = fb,
                AmmoInMagazine = 0,
                ActiveFireMode = fb.DefaultFireMode
            };
        }

        private static void InitializeSlotMagazine(
            ref EquippedWeaponSlotRuntime slot,
            ActiveRaidLoadout loadout,
            System.Collections.Generic.Dictionary<string, int> allocatedByCaliber)
        {
            if (!slot.HasWeapon || !slot.IsFirearm)
            {
                slot.AmmoInMagazine = 0;
                return;
            }

            string ammoId = slot.EffectiveStats.AmmoItemId;
            if (string.IsNullOrWhiteSpace(ammoId) || loadout == null)
            {
                slot.AmmoInMagazine = 0;
                return;
            }

            int totalOwned = Math.Max(0, loadout.BackpackGrid.GetCount(ammoId));
            int alreadyAllocated = allocatedByCaliber.TryGetValue(ammoId, out int used) ? used : 0;
            int available = Math.Max(0, totalOwned - alreadyAllocated);
            int magCap = Math.Max(1, slot.EffectiveStats.MagazineCapacity);
            int loaded = Math.Min(magCap, available);
            slot.AmmoInMagazine = loaded;
            allocatedByCaliber[ammoId] = alreadyAllocated + loaded;
        }

        private void SaveActiveSlotState()
        {
            if (ActiveSlotIndex == 0 && _slot0.HasWeapon)
            {
                _slot0.AmmoInMagazine = _slot0.IsFirearm ? AmmoInMagazine : 0;
                _slot0.ActiveFireMode = _activeFireMode;
            }
            else if (ActiveSlotIndex == 1 && _slot1.HasWeapon)
            {
                _slot1.AmmoInMagazine = _slot1.IsFirearm ? AmmoInMagazine : 0;
                _slot1.ActiveFireMode = _activeFireMode;
            }
        }

        private void LoadActiveSlotIntoView(bool recomputeReserveFromLoadout = false)
        {
            HasMeleeWeapon = (_slot0.HasWeapon && !_slot0.IsFirearm) || (_slot1.HasWeapon && !_slot1.IsFirearm);
            HasFirearm = (_slot0.HasWeapon && _slot0.IsFirearm) || (_slot1.HasWeapon && _slot1.IsFirearm);

            // Sync melee view snapshot
            if (ActiveSlotIndex == 0 && _slot0.HasWeapon && !_slot0.IsFirearm)
            {
                _baseMeleeStats = _slot0.BaseStats;
                _meleeStats = _slot0.EffectiveStats;
                _meleeFromCatalog = _slot0.FromCatalog;
                _meleeDisplayName = _slot0.DisplayName;
            }
            else if (ActiveSlotIndex == 1 && _slot1.HasWeapon && !_slot1.IsFirearm)
            {
                _baseMeleeStats = _slot1.BaseStats;
                _meleeStats = _slot1.EffectiveStats;
                _meleeFromCatalog = _slot1.FromCatalog;
                _meleeDisplayName = _slot1.DisplayName;
            }
            else if (_slot0.HasWeapon && !_slot0.IsFirearm)
            {
                _baseMeleeStats = _slot0.BaseStats;
                _meleeStats = _slot0.EffectiveStats;
                _meleeFromCatalog = _slot0.FromCatalog;
                _meleeDisplayName = _slot0.DisplayName;
            }
            else if (_slot1.HasWeapon && !_slot1.IsFirearm)
            {
                _baseMeleeStats = _slot1.BaseStats;
                _meleeStats = _slot1.EffectiveStats;
                _meleeFromCatalog = _slot1.FromCatalog;
                _meleeDisplayName = _slot1.DisplayName;
            }
            else
            {
                _baseMeleeStats = WeaponStatsSnapshot.FromCombatConfig(Config, ActiveWeaponSlot.Melee);
                _meleeStats = _baseMeleeStats;
                _meleeFromCatalog = false;
                _meleeDisplayName = Config.MeleeDisplayName;
            }

            // Sync firearm view snapshot
            int firearmViewIdx = -1;
            if (ActiveSlotIndex == 0 && _slot0.HasWeapon && _slot0.IsFirearm) firearmViewIdx = 0;
            else if (ActiveSlotIndex == 1 && _slot1.HasWeapon && _slot1.IsFirearm) firearmViewIdx = 1;
            else if (_slot1.HasWeapon && _slot1.IsFirearm) firearmViewIdx = 1;
            else if (_slot0.HasWeapon && _slot0.IsFirearm) firearmViewIdx = 0;

            if (firearmViewIdx >= 0)
            {
                ref EquippedWeaponSlotRuntime fSlot = ref (firearmViewIdx == 0 ? ref _slot0 : ref _slot1);
                _baseFirearmStats = fSlot.BaseStats;
                _firearmStats = fSlot.EffectiveStats;
                _firearmFromCatalog = fSlot.FromCatalog;
                _firearmDisplayName = fSlot.DisplayName;
                _activeFireMode = fSlot.ActiveFireMode;
                AmmoInMagazine = fSlot.AmmoInMagazine;
                if (recomputeReserveFromLoadout && _boundLoadout != null && !string.IsNullOrWhiteSpace(_firearmStats.AmmoItemId))
                {
                    int bpTotal = _boundLoadout.BackpackGrid.GetCount(_firearmStats.AmmoItemId);
                    int otherMag = GetOtherFirearmMagAmmo(firearmViewIdx, _firearmStats.AmmoItemId);
                    int maxAllowedMag = Math.Max(0, bpTotal - otherMag);
                    if (AmmoInMagazine > maxAllowedMag)
                    {
                        AmmoInMagazine = maxAllowedMag;
                        fSlot.AmmoInMagazine = maxAllowedMag;
                    }

                    AmmoInReserve = Math.Max(0, maxAllowedMag - AmmoInMagazine);
                }
            }
            else
            {
                // Issue #210: Clear stale firearm stats/attachments so ghost mods never linger on Unarmed or Melee.
                _baseFirearmStats = WeaponStatsSnapshot.FromCombatConfig(Config, ActiveWeaponSlot.Firearm);
                _firearmStats = _baseFirearmStats;
                _firearmFromCatalog = false;
                _firearmDisplayName = Config.FirearmDisplayName;
                _activeFireMode = _firearmStats.DefaultFireMode;
                AmmoInMagazine = 0;
                AmmoInReserve = 0;
            }

            if (ActiveSlotIndex == 0 && _slot0.HasWeapon)
            {
                ActiveSlot = _slot0.IsFirearm ? ActiveWeaponSlot.Firearm : ActiveWeaponSlot.Melee;
            }
            else if (ActiveSlotIndex == 1 && _slot1.HasWeapon)
            {
                ActiveSlot = _slot1.IsFirearm ? ActiveWeaponSlot.Firearm : ActiveWeaponSlot.Melee;
            }
            else
            {
                ActiveSlotIndex = 2;
                ActiveSlot = ActiveWeaponSlot.Unarmed;
            }
        }

        /// <summary>
        /// Live in-raid weapon swap (BUG-045): switches Melee or Firearm weapon stats, ammo caliber/mag/reserve,
        /// and active slot WITHOUT resetting HP, split stamina, timers, or progression modifiers.
        /// </summary>
        public void SwapActiveWeaponInRaid(
            ActiveRaidLoadout loadout,
            ActiveWeaponSlot swappedSlot,
            WeaponCatalogConfig weaponCatalog = null,
            bool switchToSwappedSlot = true)
        {
            if (loadout == null)
            {
                return;
            }

            WeaponCatalogConfig catalog = weaponCatalog ?? _weaponCatalog ?? WeaponCatalogConfig.Default();
            SaveActiveSlotState();
            CancelReload();
            AttackCooldownRemaining = 0f;
            _burstShotsRemaining = 0;
            _currentSpreadBloomDegrees = 0f;
            _boundLoadout = loadout;
            _weaponCatalog = catalog;

            BuildRuntimeSlot(0, loadout.Slot1WeaponId, loadout.Slot1Attachments, loadout.Slot1AmmoItemId, catalog, out EquippedWeaponSlotRuntime next0);
            BuildRuntimeSlot(1, loadout.Slot2WeaponId, loadout.Slot2Attachments, loadout.Slot2AmmoItemId, catalog, out EquippedWeaponSlotRuntime next1);

            bool s0Changed = !string.Equals(next0.WeaponId, _slot0.WeaponId, StringComparison.Ordinal) || next0.IsFirearm != _slot0.IsFirearm || next0.BaseStats.Attachments != _slot0.BaseStats.Attachments;
            bool s1Changed = !string.Equals(next1.WeaponId, _slot1.WeaponId, StringComparison.Ordinal) || next1.IsFirearm != _slot1.IsFirearm || next1.BaseStats.Attachments != _slot1.BaseStats.Attachments;
            bool firearmSwapOrChange = swappedSlot == ActiveWeaponSlot.Firearm ||
                                       (s0Changed && (next0.IsFirearm || _slot0.IsFirearm)) ||
                                       (s1Changed && (next1.IsFirearm || _slot1.IsFirearm));

            if (!s0Changed) { next0.AmmoInMagazine = _slot0.AmmoInMagazine; next0.ActiveFireMode = _slot0.ActiveFireMode; }
            if (!s1Changed) { next1.AmmoInMagazine = _slot1.AmmoInMagazine; next1.ActiveFireMode = _slot1.ActiveFireMode; }

            _slot0 = next0;
            _slot1 = next1;
            RebuildEffectiveWeaponStats();

            if (s0Changed && _slot0.HasWeapon && _slot0.IsFirearm)
            {
                int bpTotal = loadout.BackpackGrid.GetCount(_slot0.EffectiveStats.AmmoItemId);
                int otherMag = GetOtherFirearmMagAmmo(0, _slot0.EffectiveStats.AmmoItemId);
                _slot0.AmmoInMagazine = Math.Min(Math.Max(1, _slot0.EffectiveStats.MagazineCapacity), Math.Max(0, bpTotal - otherMag));
            }
            if (s1Changed && _slot1.HasWeapon && _slot1.IsFirearm)
            {
                int bpTotal = loadout.BackpackGrid.GetCount(_slot1.EffectiveStats.AmmoItemId);
                int otherMag = GetOtherFirearmMagAmmo(1, _slot1.EffectiveStats.AmmoItemId);
                _slot1.AmmoInMagazine = Math.Min(Math.Max(1, _slot1.EffectiveStats.MagazineCapacity), Math.Max(0, bpTotal - otherMag));
            }

            if (switchToSwappedSlot)
            {
                if (swappedSlot == ActiveWeaponSlot.Firearm)
                {
                    if (_slot1.HasWeapon && _slot1.IsFirearm) ActiveSlotIndex = 1;
                    else if (_slot0.HasWeapon && _slot0.IsFirearm) ActiveSlotIndex = 0;
                }
                else if (swappedSlot == ActiveWeaponSlot.Melee)
                {
                    if (_slot0.HasWeapon && !_slot0.IsFirearm) ActiveSlotIndex = 0;
                    else if (_slot1.HasWeapon && !_slot1.IsFirearm) ActiveSlotIndex = 1;
                    else ActiveSlotIndex = 2;
                }
            }

            LoadActiveSlotIntoView(recomputeReserveFromLoadout: firearmSwapOrChange);
        }

        public void SwapWeaponInLoadoutSlot(
            ActiveRaidLoadout loadout,
            int slotIndex,
            WeaponCatalogConfig weaponCatalog = null,
            bool switchToSwappedSlot = true)
        {
            if (loadout == null || (slotIndex != 0 && slotIndex != 1))
            {
                return;
            }

            WeaponCatalogConfig catalog = weaponCatalog ?? _weaponCatalog ?? WeaponCatalogConfig.Default();
            SaveActiveSlotState();
            CancelReload();
            AttackCooldownRemaining = 0f;
            _burstShotsRemaining = 0;
            _currentSpreadBloomDegrees = 0f;
            _boundLoadout = loadout;
            _weaponCatalog = catalog;

            string wid = loadout.GetWeaponIdInSlot(slotIndex);
            BuildRuntimeSlot(slotIndex, wid, loadout.GetAttachmentsInSlot(slotIndex), loadout.GetAmmoItemIdInSlot(slotIndex), catalog, out EquippedWeaponSlotRuntime updated);
            if (slotIndex == 0) _slot0 = updated;
            else _slot1 = updated;
            RebuildEffectiveWeaponStats();

            if (updated.HasWeapon && updated.IsFirearm)
            {
                int bpTotal = loadout.BackpackGrid.GetCount(updated.EffectiveStats.AmmoItemId);
                int otherMag = GetOtherFirearmMagAmmo(slotIndex, updated.EffectiveStats.AmmoItemId);
                int loaded = Math.Min(Math.Max(1, updated.EffectiveStats.MagazineCapacity), Math.Max(0, bpTotal - otherMag));
                if (slotIndex == 0) _slot0.AmmoInMagazine = loaded;
                else _slot1.AmmoInMagazine = loaded;
            }

            if (switchToSwappedSlot)
            {
                if (updated.HasWeapon)
                {
                    ActiveSlotIndex = slotIndex;
                }
                else
                {
                    int otherSlotIdx = slotIndex == 0 ? 1 : 0;
                    bool otherHasWeapon = otherSlotIdx == 0 ? _slot0.HasWeapon : _slot1.HasWeapon;
                    ActiveSlotIndex = otherHasWeapon ? otherSlotIdx : 2;
                }
            }
            else if (ActiveSlotIndex == slotIndex && !updated.HasWeapon)
            {
                int otherSlotIdx = slotIndex == 0 ? 1 : 0;
                bool otherHasWeapon = otherSlotIdx == 0 ? _slot0.HasWeapon : _slot1.HasWeapon;
                ActiveSlotIndex = otherHasWeapon ? otherSlotIdx : 2;
            }

            LoadActiveSlotIntoView(recomputeReserveFromLoadout: true);
        }

        /// <summary>
        /// Issue #212: Swaps or moves Slot 1 and Slot 2 runtime weapons while preserving exact magazine counts,
        /// fire modes, and attachments.
        /// </summary>
        public void SwapWeaponSlots(
            ActiveRaidLoadout loadout,
            WeaponCatalogConfig weaponCatalog = null,
            bool followActiveWeapon = true)
        {
            if (loadout == null)
            {
                return;
            }

            WeaponCatalogConfig catalog = weaponCatalog ?? _weaponCatalog ?? WeaponCatalogConfig.Default();
            SaveActiveSlotState();
            CancelReload();
            AttackCooldownRemaining = 0f;
            _burstShotsRemaining = 0;
            _currentSpreadBloomDegrees = 0f;
            _boundLoadout = loadout;
            _weaponCatalog = catalog;

            EquippedWeaponSlotRuntime tmp = _slot0;
            _slot0 = _slot1;
            _slot1 = tmp;

            if (followActiveWeapon && (ActiveSlotIndex == 0 || ActiveSlotIndex == 1))
            {
                ActiveSlotIndex = ActiveSlotIndex == 0 ? 1 : 0;
            }

            if (ActiveSlotIndex == 0 && !_slot0.HasWeapon)
            {
                ActiveSlotIndex = _slot1.HasWeapon ? 1 : 2;
            }
            else if (ActiveSlotIndex == 1 && !_slot1.HasWeapon)
            {
                ActiveSlotIndex = _slot0.HasWeapon ? 0 : 2;
            }

            RebuildEffectiveWeaponStats();
            LoadActiveSlotIntoView(recomputeReserveFromLoadout: true);
        }

        /// <summary>
        /// Issue #111 / A2-3: Live in-raid weapon attachment update on a firearm slot without resetting HP,
        /// stamina, timers, or active weapon slot. When <paramref name="explicitSlotIndex"/> (0 or 1) is supplied,
        /// updates ONLY that slot without ever overwriting slot 0 with slot 1 (or vice versa).
        /// Cancels active reloads if magazine capacity or slot changes, returns overflow rounds losslessly to
        /// reserve/backpack, and syncs ammo against BackpackGrid.
        /// </summary>
        public void UpdateActiveFirearmAttachmentsInRaid(
            ActiveRaidLoadout loadout,
            WeaponCatalogConfig weaponCatalog,
            out int magOverflowRounds,
            out bool reloadCancelled,
            int? explicitSlotIndex = null)
        {
            magOverflowRounds = 0;
            reloadCancelled = false;

            if (loadout == null)
            {
                return;
            }

            WeaponCatalogConfig catalog = weaponCatalog ?? _weaponCatalog ?? WeaponCatalogConfig.Default();
            int targetSlotIdx;
            if (explicitSlotIndex.HasValue)
            {
                targetSlotIdx = explicitSlotIndex.Value;
                if ((targetSlotIdx != 0 && targetSlotIdx != 1) || !loadout.IsSlotFirearm(targetSlotIdx))
                {
                    return;
                }
            }
            else
            {
                if (!loadout.HasFirearm)
                {
                    return;
                }

                if (ActiveSlotIndex == 0 && loadout.IsSlotFirearm(0))
                {
                    targetSlotIdx = 0;
                }
                else if (ActiveSlotIndex == 1 && loadout.IsSlotFirearm(1))
                {
                    targetSlotIdx = 1;
                }
                else if (loadout.IsSlotFirearm(1))
                {
                    targetSlotIdx = 1;
                }
                else if (loadout.IsSlotFirearm(0))
                {
                    targetSlotIdx = 0;
                }
                else
                {
                    return;
                }
            }

            SaveActiveSlotState();
            string weaponId = loadout.GetWeaponIdInSlot(targetSlotIdx);
            WeaponAttachmentFlags nextAttachments = loadout.GetAttachmentsInSlot(targetSlotIdx);
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                return;
            }

            ref EquippedWeaponSlotRuntime slot = ref (targetSlotIdx == 0 ? ref _slot0 : ref _slot1);
            int oldMagCap = Math.Max(1, slot.EffectiveStats.MagazineCapacity > 0 ? slot.EffectiveStats.MagazineCapacity : ActiveFirearmMagazineCapacity);
            WeaponAttachmentFlags oldMagSlotFlag = catalog.GetMountedFlagInSlot(slot.BaseStats.Attachments, WeaponModSlot.Magazine);

            _boundLoadout = loadout;
            if (catalog.TryGetWeapon(weaponId, out WeaponDefinition firearmDef))
            {
                _weaponCatalog = catalog;
                slot.HasWeapon = true;
                slot.IsFirearm = true;
                slot.FromCatalog = true;
                slot.WeaponId = firearmDef.WeaponId;
                slot.DisplayName = firearmDef.DisplayName;
                slot.BaseStats = catalog.BuildWeaponStatsSnapshot(firearmDef.WeaponId, nextAttachments);
            }
            else
            {
                slot.HasWeapon = true;
                slot.IsFirearm = true;
                slot.FromCatalog = false;
                slot.WeaponId = weaponId;
                slot.DisplayName = Config.FirearmDisplayName;
                slot.BaseStats = WeaponStatsSnapshot.FromCombatConfig(Config, ActiveWeaponSlot.Firearm, nextAttachments);
            }

            RebuildEffectiveWeaponStats();

            int newMagCap = Math.Max(1, slot.EffectiveStats.MagazineCapacity);
            WeaponAttachmentFlags newMagSlotFlag = catalog.GetMountedFlagInSlot(slot.BaseStats.Attachments, WeaponModSlot.Magazine);
            bool magChanged = newMagCap != oldMagCap || newMagSlotFlag != oldMagSlotFlag;

            if (magChanged && IsReloading && ActiveSlotIndex == targetSlotIdx)
            {
                CancelReload();
                reloadCancelled = true;
            }

            if (slot.AmmoInMagazine > newMagCap)
            {
                magOverflowRounds = slot.AmmoInMagazine - newMagCap;
                slot.AmmoInMagazine = newMagCap;
                if (GetFirearmViewSlotIndex() == targetSlotIdx)
                {
                    AmmoInMagazine = newMagCap;
                    AmmoInReserve += magOverflowRounds;
                }
            }

            string ammoId = slot.EffectiveStats.AmmoItemId;
            if (!string.IsNullOrWhiteSpace(ammoId) && magOverflowRounds > 0)
            {
                int slot0Same = _slot0.HasWeapon && _slot0.IsFirearm && string.Equals(_slot0.EffectiveStats.AmmoItemId, ammoId, StringComparison.Ordinal)
                    ? _slot0.AmmoInMagazine
                    : 0;
                int slot1Same = _slot1.HasWeapon && _slot1.IsFirearm && string.Equals(_slot1.EffectiveStats.AmmoItemId, ammoId, StringComparison.Ordinal)
                    ? _slot1.AmmoInMagazine
                    : 0;
                int viewReserve = GetFirearmViewSlotIndex() == targetSlotIdx ? AmmoInReserve : 0;
                loadout.EnsureBackpackAmmoAtLeast(ammoId, slot0Same + slot1Same + viewReserve);
            }

            bool isViewSlot = GetFirearmViewSlotIndex() == targetSlotIdx;
            if (isViewSlot)
            {
                LoadActiveSlotIntoView(recomputeReserveFromLoadout: false);
                if (!string.IsNullOrWhiteSpace(ammoId))
                {
                    SyncAmmoFromBackpackCount(loadout.BackpackGrid.GetCount(ammoId));
                }
            }
        }

        public WeaponStatsSnapshot GetWeaponStatsSnapshot(ActiveWeaponSlot slot)
        {
            if (slot == ActiveWeaponSlot.Unarmed)
            {
                return BuildUnarmedStatsSnapshot(ProgressionModifiers);
            }

            return slot == ActiveWeaponSlot.Firearm ? _firearmStats : _meleeStats;
        }

        public void ApplyProgressionModifiers(PlayerProgressionModifiers modifiers)
        {
            int oldMaxHp = MaxHp;
            bool wasFullHp = !IsDead && CurrentHp >= oldMaxHp;
            ProgressionModifiers = modifiers ?? PlayerProgressionModifiers.Identity;
            int newMaxHp = MaxHp;

            if (!IsDead && newMaxHp != oldMaxHp)
            {
                if (EffectiveMaxHp >= oldMaxHp)
                {
                    EffectiveMaxHp = newMaxHp;
                }
                else
                {
                    EffectiveMaxHp = Math.Clamp(EffectiveMaxHp + (newMaxHp - oldMaxHp), 1, newMaxHp);
                }

                if (wasFullHp)
                {
                    CurrentHp = EffectiveMaxHp;
                }
                else if (newMaxHp > oldMaxHp)
                {
                    CurrentHp = Math.Min(EffectiveMaxHp, CurrentHp + (newMaxHp - oldMaxHp));
                }
                else
                {
                    CurrentHp = Math.Min(EffectiveMaxHp, CurrentHp);
                }
            }

            RebuildEffectiveWeaponStats();

            int magCap = ActiveFirearmMagazineCapacity;
            if (AmmoInMagazine > magCap)
            {
                int overflow = AmmoInMagazine - magCap;
                AmmoInMagazine = magCap;
                AmmoInReserve += overflow;
            }
        }

        public void NotifyMeleeKill()
        {
            if (IsDead || ProgressionModifiers.MeleeKillArmStaminaRefund <= 0f)
            {
                return;
            }

            CurrentCombatStamina = Math.Min(
                EffectiveMaxCombatStamina,
                CurrentCombatStamina + ProgressionModifiers.MeleeKillArmStaminaRefund);
        }

        private void RebuildEffectiveWeaponStats()
        {
            PlayerProgressionModifiers mods = ProgressionModifiers ?? PlayerProgressionModifiers.Identity;

            if (_slot0.HasWeapon)
            {
                _slot0.EffectiveStats = _slot0.FromCatalog && _weaponCatalog != null && !string.IsNullOrWhiteSpace(_slot0.BaseStats.WeaponId)
                    ? _weaponCatalog.BuildWeaponStatsSnapshot(_slot0.BaseStats.WeaponId, _slot0.IsFirearm ? _slot0.BaseStats.Attachments : WeaponAttachmentFlags.None, mods)
                    : ApplyWeaponClassModifiers(_slot0.BaseStats, mods);
            }
            if (_slot1.HasWeapon)
            {
                _slot1.EffectiveStats = _slot1.FromCatalog && _weaponCatalog != null && !string.IsNullOrWhiteSpace(_slot1.BaseStats.WeaponId)
                    ? _weaponCatalog.BuildWeaponStatsSnapshot(_slot1.BaseStats.WeaponId, _slot1.IsFirearm ? _slot1.BaseStats.Attachments : WeaponAttachmentFlags.None, mods)
                    : ApplyWeaponClassModifiers(_slot1.BaseStats, mods);
            }

            if (_meleeFromCatalog && _weaponCatalog != null && !string.IsNullOrWhiteSpace(_baseMeleeStats.WeaponId))
            {
                _meleeStats = _weaponCatalog.BuildWeaponStatsSnapshot(_baseMeleeStats.WeaponId, WeaponAttachmentFlags.None, mods);
            }
            else
            {
                _meleeStats = ApplyWeaponClassModifiers(_baseMeleeStats, mods);
            }

            if (_firearmFromCatalog && _weaponCatalog != null && !string.IsNullOrWhiteSpace(_baseFirearmStats.WeaponId))
            {
                _firearmStats = _weaponCatalog.BuildWeaponStatsSnapshot(_baseFirearmStats.WeaponId, _baseFirearmStats.Attachments, mods);
            }
            else
            {
                _firearmStats = ApplyWeaponClassModifiers(_baseFirearmStats, mods);
            }
        }

        private WeaponStatsSnapshot ApplyWeaponClassModifiers(WeaponStatsSnapshot baseStats, PlayerProgressionModifiers mods)
        {
            WeaponClass wc = baseStats.WeaponClass != WeaponClass.None
                ? baseStats.WeaponClass
                : WeaponDefinition.ParseWeaponClass(null, baseStats.WeaponId, baseStats.Slot);
            WeaponClassModifiers wm = mods.GetWeaponModifiers(wc);

            if (baseStats.Slot == ActiveWeaponSlot.Firearm)
            {
                bool hasSuppressor = (baseStats.Attachments & WeaponAttachmentFlags.Suppressor) != 0;
                int baseMagForRatio = string.Equals(baseStats.WeaponId, Config.FirearmWeaponId, StringComparison.Ordinal)
                    ? Config.FirearmMagazineCapacity
                    : baseStats.MagazineCapacity;
                int skillMagBonus = (wm.MagazineCapacityBonusRatio > 0f || wm.MagazineMinFlatBonus > 0)
                    ? Math.Max(wm.MagazineMinFlatBonus, (int)Math.Round(baseMagForRatio * wm.MagazineCapacityBonusRatio, MidpointRounding.AwayFromZero))
                    : 0;
                int dmg = Math.Max(1, (int)Math.Round(baseStats.Damage * wm.DamageMul, MidpointRounding.AwayFromZero));
                float cooldown = Math.Max(0.05f, baseStats.CooldownSeconds * wm.CooldownMul);
                float fullAutoCooldown = Math.Max(0.05f, baseStats.FullAutoCooldownSeconds * wm.CooldownMul);
                float reloadSec = Math.Max(0.25f, baseStats.ReloadSeconds * wm.ReloadDurationMul);
                float armCost = baseStats.ArmStaminaCost * wm.ArmStaminaCostMul;
                float noiseRadius = baseStats.NoiseRadiusMeters * wm.NoiseRadiusMul * (hasSuppressor ? mods.SuppressorNoiseRadiusMultiplier : 1.0f);

                return new WeaponStatsSnapshot(
                    baseStats.WeaponId,
                    baseStats.Slot,
                    dmg,
                    baseStats.RangeMeters * wm.RangeMul,
                    cooldown,
                    baseStats.MagazineCapacity + skillMagBonus,
                    reloadSec,
                    noiseRadius,
                    baseStats.NoiseIntensity,
                    baseStats.Attachments,
                    baseStats.AmmoItemId,
                    baseStats.PelletCount + wm.ExtraPelletCount,
                    armCost,
                    baseStats.SpreadHipDegrees * wm.SpreadHipMul,
                    baseStats.SpreadAdsDegrees * wm.SpreadAdsMul,
                    baseStats.RecoilScale * wm.RecoilMul,
                    baseStats.WeightKg,
                    baseStats.TacticalLightRangeMultiplier,
                    baseStats.TacticalLightDrainMultiplier,
                    baseStats.MeleeArcMinDot,
                    baseStats.MeleeMaxTargets,
                    baseStats.SupportedFireModes,
                    baseStats.DefaultFireMode,
                    fullAutoCooldown,
                    baseStats.BurstCount,
                    baseStats.BurstShotIntervalSeconds,
                    baseStats.BurstCooldownSeconds,
                    Math.Max(0.5f, baseStats.FullAutoSpreadMultiplier * wm.FullAutoSpreadMul),
                    baseStats.FullAutoRecoilMultiplier,
                    baseStats.SustainedBloomPerShotDegrees,
                    baseStats.MaxSustainedBloomDegrees,
                    baseStats.BloomDecayPerSecondDegrees,
                    baseStats.MaxBallisticRangeMeters * wm.RangeMul,
                    baseStats.MuzzleVelocityMps * wm.MuzzleVelocityMul,
                    baseStats.BulletDropGravityScale,
                    baseStats.ZeroingRangeMeters,
                    baseStats.MinDamageFalloffMultiplier,
                    baseStats.AdsZoomFovDropDegrees,
                    baseStats.AdsSpeedMultiplier * wm.AdsSpeedMul,
                    baseStats.BloomMultiplier * wm.SustainedBloomMul,
                    baseStats.CrouchRecoilMultiplier * wm.CrouchSpreadRecoilBonusMul,
                    baseStats.CrouchSpreadMultiplier * wm.CrouchSpreadRecoilBonusMul,
                    baseStats.CrouchBloomMultiplier * wm.CrouchSpreadRecoilBonusMul,
                    weaponClass: wc,
                    headshotBonusMultiplier: baseStats.HeadshotBonusMultiplier * wm.HeadshotBonusMul,
                    armorPenetrationBonus: baseStats.ArmorPenetrationBonus + wm.ArmorPenetrationBonus);
            }

            int meleeDmg = Math.Max(1, (int)Math.Round(baseStats.Damage * wm.DamageMul, MidpointRounding.AwayFromZero));
            float meleeCooldown = Math.Max(0.08f, baseStats.CooldownSeconds * wm.CooldownMul);
            float meleeStam = baseStats.ArmStaminaCost * wm.ArmStaminaCostMul;
            return new WeaponStatsSnapshot(
                baseStats.WeaponId,
                baseStats.Slot,
                meleeDmg,
                baseStats.RangeMeters * wm.RangeMul,
                meleeCooldown,
                0,
                0f,
                baseStats.NoiseRadiusMeters * wm.NoiseRadiusMul,
                baseStats.NoiseIntensity,
                WeaponAttachmentFlags.None,
                string.Empty,
                baseStats.PelletCount,
                meleeStam,
                baseStats.SpreadHipDegrees,
                baseStats.SpreadAdsDegrees,
                baseStats.RecoilScale,
                baseStats.WeightKg,
                1.0f,
                1.0f,
                baseStats.MeleeArcMinDot,
                baseStats.MeleeMaxTargets,
                WeaponFireModeFlags.None,
                WeaponFireMode.Semi,
                meleeCooldown,
                baseStats.BurstCount,
                baseStats.BurstShotIntervalSeconds,
                baseStats.BurstCooldownSeconds,
                1.0f,
                1.0f,
                0f,
                0f,
                0f,
                weaponClass: wc,
                headshotBonusMultiplier: baseStats.HeadshotBonusMultiplier * wm.HeadshotBonusMul,
                armorPenetrationBonus: baseStats.ArmorPenetrationBonus + wm.ArmorPenetrationBonus);
        }

        public bool SwitchToLoadoutSlot(int slotIndex)
        {
            if (IsDead)
            {
                return false;
            }

            if (slotIndex == 2)
            {
                SaveActiveSlotState();
                ActiveSlotIndex = 2;
                ActiveSlot = ActiveWeaponSlot.Unarmed;
                _burstShotsRemaining = 0;
                CancelReload();
                return true;
            }

            if (slotIndex != 0 && slotIndex != 1)
            {
                return false;
            }

            bool hasWeapon = slotIndex == 0 ? _slot0.HasWeapon : _slot1.HasWeapon;
            if (!hasWeapon)
            {
                // Empty slot falls back cleanly to fists if player has no melee, or rejects cleanly
                return false;
            }

            if (ActiveSlotIndex == slotIndex)
            {
                return true;
            }

            SaveActiveSlotState();
            CancelReload();
            _burstShotsRemaining = 0;
            _currentSpreadBloomDegrees = 0f;
            bool switchCaliber = (_slot0.HasWeapon && _slot0.IsFirearm && _slot1.HasWeapon && _slot1.IsFirearm) &&
                                 !string.Equals(_slot0.EffectiveStats.AmmoItemId, _slot1.EffectiveStats.AmmoItemId, StringComparison.Ordinal);
            ActiveSlotIndex = slotIndex;
            LoadActiveSlotIntoView(recomputeReserveFromLoadout: switchCaliber);
            return true;
        }

        public bool CycleWeaponSlot(int delta)
        {
            if (IsDead || delta == 0)
            {
                return false;
            }

            var available = new System.Collections.Generic.List<int>(3);
            if (_slot0.HasWeapon) available.Add(0);
            if (_slot1.HasWeapon) available.Add(1);
            if (HasUnarmedFistsFallback || available.Count == 0) available.Add(2);

            if (available.Count <= 1)
            {
                return SwitchToLoadoutSlot(available[0]);
            }

            int curIdx = available.IndexOf(ActiveSlotIndex);
            if (curIdx < 0) curIdx = 0;
            int step = delta > 0 ? 1 : -1;
            int nextIdx = (curIdx + step + available.Count) % available.Count;
            return SwitchToLoadoutSlot(available[nextIdx]);
        }

        public bool SwitchWeapon(ActiveWeaponSlot targetSlot)
        {
            if (IsDead)
            {
                return false;
            }

            if (targetSlot == ActiveWeaponSlot.Unarmed)
            {
                return SwitchToLoadoutSlot(2);
            }

            if (targetSlot == ActiveWeaponSlot.Melee)
            {
                if (_slot0.HasWeapon && !_slot0.IsFirearm) return SwitchToLoadoutSlot(0);
                if (_slot1.HasWeapon && !_slot1.IsFirearm) return SwitchToLoadoutSlot(1);
                // Issue #199: Automatic fists fallback when no melee weapon is equipped in Slot 1/2!
                return SwitchToLoadoutSlot(2);
            }

            if (targetSlot == ActiveWeaponSlot.Firearm)
            {
                if (ActiveSlotIndex == 0 && _slot0.HasWeapon && _slot0.IsFirearm) return true;
                if (ActiveSlotIndex == 1 && _slot1.HasWeapon && _slot1.IsFirearm) return true;
                if (_slot1.HasWeapon && _slot1.IsFirearm) return SwitchToLoadoutSlot(1);
                if (_slot0.HasWeapon && _slot0.IsFirearm) return SwitchToLoadoutSlot(0);
                return false;
            }

            return SwitchToLoadoutSlot(2);
        }

        public bool TryCycleFireMode()
        {
            if (!CanToggleFireMode)
            {
                return false;
            }

            WeaponFireMode current = _firearmStats.NormalizeFireMode(_activeFireMode);
            WeaponFireMode next = _firearmStats.GetNextFireMode(current);
            if (next == current)
            {
                return false;
            }

            _activeFireMode = next;
            _burstShotsRemaining = 0;
            return true;
        }

        public bool TrySetFireMode(WeaponFireMode mode)
        {
            if (IsDead || !HasFirearm || ActiveSlot != ActiveWeaponSlot.Firearm || !_firearmStats.SupportsFireMode(mode))
            {
                return false;
            }

            _activeFireMode = mode;
            _burstShotsRemaining = 0;
            return true;
        }

        public bool ShouldAttemptFire(bool triggerPressedThisFrame, bool triggerHeld)
        {
            if (IsDead || (IsReloading && !CanInterruptReloadToFire))
            {
                return false;
            }

            if (ActiveSlot != ActiveWeaponSlot.Firearm || !HasFirearm)
            {
                return triggerPressedThisFrame;
            }

            if (IsBurstActive)
            {
                if (AmmoInMagazine <= 0)
                {
                    _burstShotsRemaining = 0;
                    return false;
                }

                return AttackCooldownRemaining <= 0f;
            }

            WeaponFireMode mode = _firearmStats.NormalizeFireMode(_activeFireMode);
            if (mode == WeaponFireMode.FullAuto)
            {
                if (AmmoInMagazine <= 0)
                {
                    return triggerPressedThisFrame;
                }

                return (triggerPressedThisFrame || triggerHeld) && AttackCooldownRemaining <= 0f;
            }

            return triggerPressedThisFrame;
        }

        public float GetEffectiveSpreadDegrees(float adsBlend01, bool isCrouching = false, bool isAirborne = false)
        {
            if (ActiveSlot != ActiveWeaponSlot.Firearm || !HasFirearm)
            {
                return 0f;
            }

            float t = SimMath.ClampFinite(adsBlend01, 0f, 1f, 0f);
            float baseSpread = _firearmStats.SpreadHipDegrees + ((_firearmStats.SpreadAdsDegrees - _firearmStats.SpreadHipDegrees) * t);
            WeaponFireMode mode = _firearmStats.NormalizeFireMode(_activeFireMode);
            float crouchMul = isCrouching ? _firearmStats.CrouchSpreadMultiplier : 1.0f;
            float airborneMul = isAirborne ? AirborneSpreadMultiplier : 1.0f;
            return Math.Max(0f, ((baseSpread * _firearmStats.GetEffectiveSpreadMultiplier(mode) * crouchMul) + _currentSpreadBloomDegrees) * airborneMul);
        }

        public float GetEffectiveRecoilScale(float adsBlend01, bool isCrouching = false)
        {
            if (ActiveSlot != ActiveWeaponSlot.Firearm || !HasFirearm)
            {
                return ActiveSlot == ActiveWeaponSlot.Melee ? _meleeStats.RecoilScale : 1.0f;
            }

            float t = SimMath.ClampFinite(adsBlend01, 0f, 1f, 0f);
            WeaponFireMode mode = _firearmStats.NormalizeFireMode(_activeFireMode);
            float adsFactor = 1.0f + ((0.62f - 1.0f) * t);
            float crouchMul = isCrouching ? _firearmStats.CrouchRecoilMultiplier : 1.0f;
            return Math.Max(0.1f, _firearmStats.RecoilScale * adsFactor * _firearmStats.GetEffectiveRecoilMultiplier(mode) * crouchMul);
        }

        public string GetActiveWeaponDisplayName()
        {
            return ActiveSlot switch
            {
                ActiveWeaponSlot.Melee => string.IsNullOrWhiteSpace(_meleeDisplayName) ? Config.MeleeDisplayName : _meleeDisplayName,
                ActiveWeaponSlot.Firearm => string.IsNullOrWhiteSpace(_firearmDisplayName) ? Config.FirearmDisplayName : _firearmDisplayName,
                _ => "Fäuste (Not-Nahkampf)"
            };
        }

        public float ComputeEffectiveJumpStaminaCost()
        {
            return LegStaminaRules.ComputeEffectiveJumpStaminaCost(
                Config,
                SprintStaminaCostMultiplier,
                ProgressionModifiers != null ? ProgressionModifiers.JumpStaminaCostMultiplier : 1.0f);
        }

        public bool TryJump(SimVector3 position, NoiseEventBus noiseBus)
        {
            float stamina = CurrentMoveStamina;
            float delay = _moveStaminaRegenDelayRemaining;
            float cooldown = JumpCooldownRemaining;
            PlayerProgressionModifiers mods = ProgressionModifiers ?? PlayerProgressionModifiers.Identity;

            bool jumped = LegStaminaRules.TryConsumeJump(
                Config,
                !IsDead,
                SprintStaminaCostMultiplier,
                mods.JumpStaminaCostMultiplier,
                mods.LegStaminaRegenDelayMultiplier,
                ref stamina,
                ref delay,
                ref cooldown);
            if (!jumped)
            {
                return false;
            }

            CurrentMoveStamina = stamina;
            _moveStaminaRegenDelayRemaining = delay;
            JumpCooldownRemaining = cooldown;
            IsSprinting = false;
            _wasSprinting = false;

            EmitNoise(
                noiseBus,
                position,
                Config.JumpNoiseRadiusMeters * mods.MovementNoiseRadiusMultiplier,
                Config.JumpNoiseIntensity,
                NoiseSourceType.FootstepJump);
            return true;
        }

        public bool TryJumpPrediction()
        {
            float stamina = CurrentMoveStamina;
            float delay = _moveStaminaRegenDelayRemaining;
            float cooldown = JumpCooldownRemaining;
            PlayerProgressionModifiers mods = ProgressionModifiers ?? PlayerProgressionModifiers.Identity;

            bool jumped = LegStaminaRules.TryConsumeJump(
                Config,
                !IsDead,
                SprintStaminaCostMultiplier,
                mods.JumpStaminaCostMultiplier,
                mods.LegStaminaRegenDelayMultiplier,
                ref stamina,
                ref delay,
                ref cooldown);
            if (!jumped)
            {
                return false;
            }

            CurrentMoveStamina = stamina;
            _moveStaminaRegenDelayRemaining = delay;
            JumpCooldownRemaining = cooldown;
            IsSprinting = false;
            _wasSprinting = false;
            return true;
        }

        public bool NotifyLanded(SimVector3 position, float impactSpeedMps, NoiseEventBus noiseBus)
        {
            if (IsDead)
            {
                return false;
            }

            PlayerProgressionModifiers mods = ProgressionModifiers ?? PlayerProgressionModifiers.Identity;
            if (!LegStaminaRules.TryComputeLandingNoise(
                    Config,
                    impactSpeedMps,
                    mods.MovementNoiseRadiusMultiplier,
                    out float radiusMeters,
                    out float intensity))
            {
                return false;
            }

            _footstepNoiseTimer = Config.FootstepNoiseIntervalSeconds;
            EmitNoise(
                noiseBus,
                position,
                radiusMeters,
                intensity,
                NoiseSourceType.FootstepLand);
            return true;
        }

        public bool Tick(
            double deltaSeconds,
            bool isMoving,
            bool wantsSprint,
            SimVector3 position,
            NoiseEventBus noiseBus,
            bool isCrouching = false,
            bool isGrounded = true)
        {
            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds <= 0.0)
            {
                return IsSprinting;
            }

            ElapsedTimeSeconds += deltaSeconds;
            TickCount++;

            if (IsDead)
            {
                IsSprinting = false;
                _wasSprinting = false;
                JumpCooldownRemaining = 0f;
                _burstShotsRemaining = 0;
                MoveSlowRemainingSeconds = 0f;
                _moveSlowMultiplier = 1.0f;
                return false;
            }

            float dt = (float)deltaSeconds;

            if (JumpCooldownRemaining > 0f)
            {
                JumpCooldownRemaining = Math.Max(0f, JumpCooldownRemaining - dt);
            }

            if (MoveSlowRemainingSeconds > 0f)
            {
                MoveSlowRemainingSeconds = Math.Max(0f, MoveSlowRemainingSeconds - dt);
                if (MoveSlowRemainingSeconds <= 0f)
                {
                    _moveSlowMultiplier = 1.0f;
                }
            }

            if (AttackCooldownRemaining > 0f)
            {
                AttackCooldownRemaining = Math.Max(0f, AttackCooldownRemaining - dt);
            }

            if (IsReloading)
            {
                _burstShotsRemaining = 0;
                if (IsShotgunShellReload)
                {
                    AdvanceShotgunReload(dt);
                }
                else
                {
                    ReloadRemainingSeconds -= dt;
                    float progress = ReloadTotalDurationSeconds > 0.0001f
                        ? Math.Clamp(1f - (ReloadRemainingSeconds / ReloadTotalDurationSeconds), 0f, 1f)
                        : 1f;
                    EmitPendingMagazineReloadStages(progress);
                    if (ReloadRemainingSeconds <= 0f)
                    {
                        EmitPendingMagazineReloadStages(1f);
                        CompleteReload();
                    }
                }
            }

            if (ActiveSlot != ActiveWeaponSlot.Firearm || !HasFirearm || AmmoInMagazine <= 0)
            {
                _burstShotsRemaining = 0;
            }

            if (_currentSpreadBloomDegrees > 0f && _firearmStats.BloomDecayPerSecondDegrees > 0f)
            {
                _currentSpreadBloomDegrees = Math.Max(
                    0f,
                    _currentSpreadBloomDegrees - (_firearmStats.BloomDecayPerSecondDegrees * dt));
            }

            // 1) Movement / Leg Stamina (Sprint — affected by carry weight multiplier; Combat/Arm stamina stays independent)
            StepLegStamina(dt, isMoving, wantsSprint, isGrounded);

            // 2) Combat / Arm Stamina (independent regeneration, unaffected by carry weight)
            CurrentCombatStamina = RegeneratePool(
                CurrentCombatStamina,
                EffectiveMaxCombatStamina,
                Config.CombatStaminaRegenPerSecond * ProgressionModifiers.ArmStaminaRegenMultiplier,
                dt,
                ref _combatStaminaRegenDelayRemaining);

            // 3) Footstep noise cadence (grounded only)
            if (isGrounded && isMoving)
            {
                _footstepNoiseTimer -= dt;
                if (_footstepNoiseTimer <= 0f)
                {
                    _footstepNoiseTimer = Config.FootstepNoiseIntervalSeconds;
                    float moveNoiseMul = ProgressionModifiers.MovementNoiseRadiusMultiplier *
                                         (isCrouching ? ProgressionModifiers.CrouchNoiseRadiusMultiplier : 1.0f);
                    if (IsSprinting)
                    {
                        EmitNoise(
                            noiseBus,
                            position,
                            Config.SprintNoiseRadiusMeters * moveNoiseMul,
                            Config.SprintNoiseIntensity,
                            NoiseSourceType.FootstepSprint);
                    }
                    else
                    {
                        EmitNoise(
                            noiseBus,
                            position,
                            Config.WalkNoiseRadiusMeters * moveNoiseMul,
                            Config.WalkNoiseIntensity,
                            NoiseSourceType.FootstepWalk);
                    }
                }
            }
            else
            {
                _footstepNoiseTimer = 0f;
                if (LastNoiseIntensity > 0.01f)
                {
                    float prev = LastNoiseIntensity;
                    LastNoiseIntensity = Math.Max(0f, LastNoiseIntensity - (dt * 0.45f));
                    LastNoiseRadiusMeters = LastNoiseIntensity <= 0.01f
                        ? 0f
                        : LastNoiseRadiusMeters * (LastNoiseIntensity / prev);
                }
                else
                {
                    LastNoiseIntensity = 0f;
                    LastNoiseRadiusMeters = 0f;
                }
            }

            return IsSprinting;
        }

        /// <summary>
        /// Issue #38: Co-op Client-side sprint prediction. Runs ONLY the deterministic leg-stamina sprint rule
        /// (drain, hysteresis, regen delay, jump cooldown) without reload/noise/combat simulation, so a non-authoritative Client
        /// can no longer sprint forever. The Host-replicated LegStamina still overwrites the pool every snapshot.
        /// </summary>
        public bool TickLocomotionPrediction(double deltaSeconds, bool isMoving, bool wantsSprint, bool isGrounded = true)
        {
            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds <= 0.0)
            {
                return IsSprinting;
            }

            if (IsDead)
            {
                IsSprinting = false;
                _wasSprinting = false;
                JumpCooldownRemaining = 0f;
                return false;
            }

            float dt = (float)deltaSeconds;
            if (JumpCooldownRemaining > 0f)
            {
                JumpCooldownRemaining = Math.Max(0f, JumpCooldownRemaining - dt);
            }

            StepLegStamina(dt, isMoving, wantsSprint, isGrounded);
            return IsSprinting;
        }

        private void StepLegStamina(float dt, bool isMoving, bool wantsSprint, bool isGrounded = true)
        {
            float stamina = CurrentMoveStamina;
            float delay = _moveStaminaRegenDelayRemaining;
            bool wasSprinting = _wasSprinting;
            IsSprinting = LegStaminaRules.Step(
                Config,
                dt,
                isMoving,
                isGrounded && wantsSprint,
                EffectiveMaxMoveStamina,
                Math.Max(0.1f, SprintStaminaCostMultiplier) * ProgressionModifiers.SprintStaminaDrainMultiplier,
                ref stamina,
                ref delay,
                ref wasSprinting,
                ProgressionModifiers.LegStaminaRegenMultiplier,
                ProgressionModifiers.LegStaminaRegenDelayMultiplier);
            CurrentMoveStamina = stamina;
            _moveStaminaRegenDelayRemaining = delay;
            _wasSprinting = wasSprinting;
        }

        public AttackAttemptResult TryAttack(SimVector3 origin, NoiseEventBus noiseBus, bool isCrouching = false)
        {
            if (IsDead)
            {
                return FailedAttack(AttackFailureReason.Dead);
            }

            if (IsReloading)
            {
                if (!CanInterruptReloadToFire)
                {
                    return FailedAttack(AttackFailureReason.Reloading);
                }

                if (AttackCooldownRemaining > 0f)
                {
                    return FailedAttack(AttackFailureReason.Cooldown);
                }

                CancelReload();
            }

            if (AttackCooldownRemaining > 0f)
            {
                return FailedAttack(AttackFailureReason.Cooldown);
            }

            if (ActiveSlot == ActiveWeaponSlot.Firearm)
            {
                if (!HasFirearm)
                {
                    return FailedAttack(AttackFailureReason.WeaponNotEquipped);
                }

                if (AmmoInMagazine <= 0)
                {
                    _burstShotsRemaining = 0;
                    return FailedAttack(AttackFailureReason.OutOfAmmo);
                }

                WeaponFireMode effectiveMode = _firearmStats.NormalizeFireMode(_activeFireMode);
                _activeFireMode = effectiveMode;
                AmmoInMagazine--;

                if (effectiveMode == WeaponFireMode.Burst)
                {
                    if (_burstShotsRemaining <= 0)
                    {
                        _burstShotsRemaining = Math.Max(0, _firearmStats.BurstCount - 1);
                    }
                    else
                    {
                        _burstShotsRemaining = Math.Max(0, _burstShotsRemaining - 1);
                    }

                    if (AmmoInMagazine <= 0 || _burstShotsRemaining <= 0)
                    {
                        _burstShotsRemaining = 0;
                        AttackCooldownRemaining = _firearmStats.BurstCooldownSeconds;
                    }
                    else
                    {
                        AttackCooldownRemaining = _firearmStats.BurstShotIntervalSeconds;
                    }
                }
                else if (effectiveMode == WeaponFireMode.FullAuto)
                {
                    _burstShotsRemaining = 0;
                    AttackCooldownRemaining = _firearmStats.FullAutoCooldownSeconds;
                }
                else
                {
                    _burstShotsRemaining = 0;
                    AttackCooldownRemaining = _firearmStats.CooldownSeconds;
                }

                if (_firearmStats.SustainedBloomPerShotDegrees > 0f && _firearmStats.MaxSustainedBloomDegrees > 0f)
                {
                    float crouchBloomMul = isCrouching ? _firearmStats.CrouchBloomMultiplier : 1.0f;
                    float bloomGain = _firearmStats.SustainedBloomPerShotDegrees
                                      * _firearmStats.GetEffectiveSpreadMultiplier(effectiveMode)
                                      * _firearmStats.BloomMultiplier
                                      * crouchBloomMul;
                    _currentSpreadBloomDegrees = Math.Min(_firearmStats.MaxSustainedBloomDegrees, _currentSpreadBloomDegrees + bloomGain);
                }
                float firearmArmCost = _firearmStats.ArmStaminaCost;
                if (firearmArmCost > 0.001f)
                {
                    CurrentCombatStamina = Math.Max(0f, CurrentCombatStamina - firearmArmCost);
                    _combatStaminaRegenDelayRemaining = Config.CombatStaminaRegenDelaySeconds * ProgressionModifiers.ArmStaminaRegenDelayMultiplier;
                }

                NoiseEvent gunshotNoise = EmitNoise(
                    noiseBus,
                    origin,
                    _firearmStats.NoiseRadiusMeters,
                    _firearmStats.NoiseIntensity,
                    NoiseSourceType.Gunshot);

                return new AttackAttemptResult(
                    succeeded: true,
                    weaponSlot: ActiveWeaponSlot.Firearm,
                    damage: _firearmStats.Damage,
                    rangeMeters: _firearmStats.RangeMeters,
                    emittedNoise: gunshotNoise,
                    failureReason: AttackFailureReason.None,
                    pelletCount: _firearmStats.PelletCount);
            }

            // Melee or Unarmed/Fists fallback -> uses Combat / Arm Stamina ONLY!
            WeaponStatsSnapshot unarmedStats = ActiveSlot == ActiveWeaponSlot.Unarmed
                ? BuildUnarmedStatsSnapshot(ProgressionModifiers)
                : default;
            float effectiveMeleeStaminaCost = ActiveSlot == ActiveWeaponSlot.Melee
                ? _meleeStats.ArmStaminaCost
                : unarmedStats.ArmStaminaCost;
            if (CurrentCombatStamina < effectiveMeleeStaminaCost)
            {
                return FailedAttack(AttackFailureReason.InsufficientStamina);
            }

            CurrentCombatStamina = Math.Max(0f, CurrentCombatStamina - effectiveMeleeStaminaCost);
            _combatStaminaRegenDelayRemaining = Config.CombatStaminaRegenDelaySeconds * ProgressionModifiers.ArmStaminaRegenDelayMultiplier;
            AttackCooldownRemaining = ActiveSlot == ActiveWeaponSlot.Melee ? _meleeStats.CooldownSeconds : unarmedStats.CooldownSeconds;

            int dmg = ActiveSlot == ActiveWeaponSlot.Melee ? _meleeStats.Damage : unarmedStats.Damage;
            float range = ActiveSlot == ActiveWeaponSlot.Melee ? _meleeStats.RangeMeters : unarmedStats.RangeMeters;
            float meleeNoiseRad = ActiveSlot == ActiveWeaponSlot.Melee ? _meleeStats.NoiseRadiusMeters : unarmedStats.NoiseRadiusMeters;
            float meleeNoiseInt = ActiveSlot == ActiveWeaponSlot.Melee ? _meleeStats.NoiseIntensity : unarmedStats.NoiseIntensity;

            NoiseEvent meleeNoise = EmitNoise(
                noiseBus,
                origin,
                meleeNoiseRad,
                meleeNoiseInt,
                NoiseSourceType.MeleeSwing);

            return new AttackAttemptResult(
                succeeded: true,
                weaponSlot: ActiveSlot,
                damage: dmg,
                rangeMeters: range,
                emittedNoise: meleeNoise,
                failureReason: AttackFailureReason.None);
        }

        public bool TryStartReload()
        {
            if (IsDead || !HasFirearm || ActiveSlot != ActiveWeaponSlot.Firearm)
            {
                return false;
            }

            if (IsReloading || AmmoInMagazine >= ActiveFirearmMagazineCapacity || AmmoInReserve <= 0)
            {
                return false;
            }

            ClearReloadState();
            IsReloading = true;
            _burstShotsRemaining = 0;

            if (IsActiveFirearmShotgun())
            {
                IsShotgunShellReload = true;
                _shotgunReloadScale = ComputeShotgunReloadScale();
                int shellsNeeded = Math.Max(1, Math.Min(ActiveFirearmMagazineCapacity - AmmoInMagazine, AmmoInReserve));
                float startDur = ShotgunReloadStartSeconds * _shotgunReloadScale;
                float insertDur = ShotgunReloadInsertShellSeconds * _shotgunReloadScale;
                float pumpDur = ShotgunReloadEndPumpSeconds * _shotgunReloadScale;

                ActiveShotgunReloadPhase = ShotgunReloadPhase.Start;
                _shotgunPhaseDurationSeconds = startDur;
                _shotgunPhaseRemainingSeconds = startDur;
                ReloadTotalDurationSeconds = startDur + (shellsNeeded * insertDur) + pumpDur;
                ReloadRemainingSeconds = ReloadTotalDurationSeconds;
            }
            else
            {
                IsShotgunShellReload = false;
                ActiveShotgunReloadPhase = ShotgunReloadPhase.None;
                ReloadTotalDurationSeconds = Math.Max(0.25f, _firearmStats.ReloadSeconds);
                ReloadRemainingSeconds = ReloadTotalDurationSeconds;
            }

            return true;
        }

        public void AddReserveAmmo(int amount)
        {
            if (amount > 0)
            {
                AmmoInReserve += amount;
            }
        }

        public void CancelActiveReload()
        {
            CancelReload();
        }

        /// <summary>
        /// R3-03: Keeps CombatState's monotonic simulation clock in lockstep with RaidGameCoordinator's
        /// elapsed raid time even when the local PlayerController is disabled (inventory/downed/spectator),
        /// preventing NoiseBus events from being rejected as negative-age future events.
        /// </summary>
        public void SyncElapsedClock(double raidElapsedSeconds)
        {
            if (!double.IsNaN(raidElapsedSeconds) && !double.IsInfinity(raidElapsedSeconds) && raidElapsedSeconds > ElapsedTimeSeconds)
            {
                ElapsedTimeSeconds = raidElapsedSeconds;
            }
        }

        public void SetReserveAmmo(int reserve)
        {
            AmmoInReserve = Math.Max(0, reserve);
            if (IsReloading && AmmoInReserve <= 0 && ActiveShotgunReloadPhase != ShotgunReloadPhase.EndPump)
            {
                CancelReload();
            }
            else if (IsReloading && IsShotgunShellReload)
            {
                RecomputeShotgunReloadRemaining();
            }
        }

        /// <summary>
        /// Reconciles BOTH firearm slots' magazines and active reserve against BackpackGrid counts
        /// so moving/dropping/splitting ammo for an inactive firearm can never leave phantom rounds in its magazine.
        /// </summary>
        public void ReconcileAllSlotsAmmoWithBackpack(ActiveRaidLoadout loadout, string filterAmmoItemId = null)
        {
            if (loadout == null)
            {
                return;
            }

            SaveActiveSlotState();
            _boundLoadout = loadout;

            int viewIdx = GetFirearmViewSlotIndex();
            bool hasFilter = !string.IsNullOrWhiteSpace(filterAmmoItemId);
            string normalizedFilter = hasFilter ? filterAmmoItemId.Trim() : string.Empty;

            void ClampCaliber(string caliberId)
            {
                if (string.IsNullOrWhiteSpace(caliberId))
                {
                    return;
                }

                if (hasFilter && !string.Equals(caliberId, normalizedFilter, StringComparison.Ordinal))
                {
                    return;
                }

                int bpTotal = Math.Max(0, loadout.BackpackGrid.GetCount(caliberId));
                bool s0Match = _slot0.HasWeapon && _slot0.IsFirearm && string.Equals(_slot0.EffectiveStats.AmmoItemId, caliberId, StringComparison.Ordinal);
                bool s1Match = _slot1.HasWeapon && _slot1.IsFirearm && string.Equals(_slot1.EffectiveStats.AmmoItemId, caliberId, StringComparison.Ordinal);

                // Prioritize active slot first, then the other slot, so sum of loaded mags never exceeds bpTotal.
                int remaining = bpTotal;
                if (viewIdx == 1)
                {
                    if (s1Match)
                    {
                        _slot1.AmmoInMagazine = Math.Clamp(_slot1.AmmoInMagazine, 0, remaining);
                        remaining = Math.Max(0, remaining - _slot1.AmmoInMagazine);
                    }

                    if (s0Match)
                    {
                        _slot0.AmmoInMagazine = Math.Clamp(_slot0.AmmoInMagazine, 0, remaining);
                    }
                }
                else
                {
                    if (s0Match)
                    {
                        _slot0.AmmoInMagazine = Math.Clamp(_slot0.AmmoInMagazine, 0, remaining);
                        remaining = Math.Max(0, remaining - _slot0.AmmoInMagazine);
                    }

                    if (s1Match)
                    {
                        _slot1.AmmoInMagazine = Math.Clamp(_slot1.AmmoInMagazine, 0, remaining);
                    }
                }
            }

            if (_slot0.HasWeapon && _slot0.IsFirearm)
            {
                ClampCaliber(_slot0.EffectiveStats.AmmoItemId);
            }

            if (_slot1.HasWeapon && _slot1.IsFirearm &&
                (!_slot0.HasWeapon || !_slot0.IsFirearm || !string.Equals(_slot1.EffectiveStats.AmmoItemId, _slot0.EffectiveStats.AmmoItemId, StringComparison.Ordinal)))
            {
                ClampCaliber(_slot1.EffectiveStats.AmmoItemId);
            }

            if (viewIdx >= 0)
            {
                ref EquippedWeaponSlotRuntime activeSlot = ref (viewIdx == 0 ? ref _slot0 : ref _slot1);
                AmmoInMagazine = activeSlot.AmmoInMagazine;
                string activeCal = activeSlot.EffectiveStats.AmmoItemId;
                int bpTotal = !string.IsNullOrWhiteSpace(activeCal) ? Math.Max(0, loadout.BackpackGrid.GetCount(activeCal)) : 0;
                int otherMag = GetOtherFirearmMagAmmo(viewIdx, activeCal);
                SetReserveAmmo(Math.Max(0, bpTotal - AmmoInMagazine - otherMag));
            }
        }

        /// <summary>
        /// Issue #52 / A2-2: Reconciles live magazine + reserve ammo strictly against the active backpack count
        /// (never Secure Container ammo), subtracting loaded rounds in any OTHER same-caliber firearm slot even
        /// when the player currently holds Melee or Unarmed/Fists.
        /// </summary>
        public void SyncAmmoFromBackpackCount(int backpackTotal)
        {
            SaveActiveSlotState();
            int viewIdx = GetFirearmViewSlotIndex();
            if (viewIdx < 0)
            {
                AmmoInMagazine = 0;
                SetReserveAmmo(0);
                return;
            }

            int otherMag = GetOtherFirearmMagAmmo(viewIdx, ActiveAmmoItemId);
            int clampedTotal = Math.Max(0, backpackTotal - otherMag);
            if (AmmoInMagazine > clampedTotal)
            {
                AmmoInMagazine = clampedTotal;
                if (viewIdx == 0) _slot0.AmmoInMagazine = AmmoInMagazine;
                else _slot1.AmmoInMagazine = AmmoInMagazine;
            }

            SetReserveAmmo(clampedTotal - AmmoInMagazine);
        }

        /// <summary>
        /// Mirrors a Host-authoritative Co-op participant snapshot onto a connected Client's local
        /// combat state strictly for HUD and first-person viewmodel presentation (BUG-048).
        /// Does not run host combat/damage/reload simulation rules.
        /// </summary>
        public bool ApplyReplicatedParticipantSnapshot(
            int currentHp,
            int maxHp,
            float legStamina,
            float armStamina,
            int ammoInMag,
            int ammoReserve,
            ActiveWeaponSlot targetSlot,
            WeaponFireMode? replicatedFireMode = null)
        {
            EffectiveMaxHp = Math.Clamp(maxHp, 1, Math.Max(Config.PlayerMaxHp, MaxHp));
            CurrentHp = Math.Clamp(currentHp, 0, EffectiveMaxHp);
            CurrentMoveStamina = SimMath.ClampFinite(legStamina, 0f, EffectiveMaxMoveStamina, CurrentMoveStamina);
            CurrentCombatStamina = SimMath.ClampFinite(armStamina, 0f, EffectiveMaxCombatStamina, CurrentCombatStamina);
            AmmoInMagazine = Math.Max(0, ammoInMag);
            AmmoInReserve = Math.Max(0, ammoReserve);

            ActiveWeaponSlot resolvedSlot;
            if (targetSlot == ActiveWeaponSlot.Unarmed)
            {
                ActiveSlotIndex = 2;
                resolvedSlot = ActiveWeaponSlot.Unarmed;
            }
            else if (targetSlot == ActiveWeaponSlot.Firearm && HasFirearm)
            {
                if (ActiveSlotIndex != 0 && ActiveSlotIndex != 1 || !IsSlotFirearm(ActiveSlotIndex))
                {
                    ActiveSlotIndex = IsSlotFirearm(1) ? 1 : 0;
                }
                resolvedSlot = ActiveWeaponSlot.Firearm;
            }
            else if (targetSlot == ActiveWeaponSlot.Melee && HasMeleeWeapon)
            {
                if (ActiveSlotIndex != 0 && ActiveSlotIndex != 1 || IsSlotFirearm(ActiveSlotIndex))
                {
                    ActiveSlotIndex = (_slot0.HasWeapon && !_slot0.IsFirearm) ? 0 : 1;
                }
                resolvedSlot = ActiveWeaponSlot.Melee;
            }
            else if (HasMeleeWeapon)
            {
                ActiveSlotIndex = (_slot0.HasWeapon && !_slot0.IsFirearm) ? 0 : 1;
                resolvedSlot = ActiveWeaponSlot.Melee;
            }
            else if (HasFirearm)
            {
                ActiveSlotIndex = IsSlotFirearm(1) ? 1 : 0;
                resolvedSlot = ActiveWeaponSlot.Firearm;
            }
            else
            {
                ActiveSlotIndex = 2;
                resolvedSlot = ActiveWeaponSlot.Unarmed;
            }

            if (replicatedFireMode.HasValue)
            {
                _activeFireMode = HasFirearm
                    ? _firearmStats.NormalizeFireMode(replicatedFireMode.Value)
                    : WeaponFireMode.Semi;
                _burstShotsRemaining = 0;
            }

            bool slotChanged = ActiveSlot != resolvedSlot;
            ActiveSlot = resolvedSlot;
            return slotChanged;
        }

        /// <summary>
        /// Dual-slot Co-op client snapshot mirror: updates Slot 1 &amp; Slot 2 magazines and fire modes independently
        /// without mixing calibers, sets the active loadout slot index (0=Slot1, 1=Slot2, 2=Unarmed), and mirrors
        /// reload progress / shotgun phase for HUD &amp; first-person presentation.
        /// </summary>
        public bool ApplyReplicatedParticipantSnapshot(
            int currentHp,
            int maxHp,
            float legStamina,
            float armStamina,
            byte activeSlotIndex,
            int slot1AmmoInMag,
            int slot2AmmoInMag,
            WeaponFireMode slot1FireMode,
            WeaponFireMode slot2FireMode,
            int activeAmmoReserve,
            bool isReloading,
            float reloadProgress01,
            ShotgunReloadPhase shotgunReloadPhase = ShotgunReloadPhase.None)
        {
            EffectiveMaxHp = Math.Clamp(maxHp, 1, Math.Max(Config.PlayerMaxHp, MaxHp));
            CurrentHp = Math.Clamp(currentHp, 0, EffectiveMaxHp);
            CurrentMoveStamina = SimMath.ClampFinite(legStamina, 0f, EffectiveMaxMoveStamina, CurrentMoveStamina);
            CurrentCombatStamina = SimMath.ClampFinite(armStamina, 0f, EffectiveMaxCombatStamina, CurrentCombatStamina);

            if (_slot0.HasWeapon && _slot0.IsFirearm)
            {
                _slot0.AmmoInMagazine = Math.Max(0, slot1AmmoInMag);
                _slot0.ActiveFireMode = _slot0.EffectiveStats.NormalizeFireMode(slot1FireMode);
            }
            else
            {
                _slot0.AmmoInMagazine = 0;
                _slot0.ActiveFireMode = WeaponFireMode.Semi;
            }

            if (_slot1.HasWeapon && _slot1.IsFirearm)
            {
                _slot1.AmmoInMagazine = Math.Max(0, slot2AmmoInMag);
                _slot1.ActiveFireMode = _slot1.EffectiveStats.NormalizeFireMode(slot2FireMode);
            }
            else
            {
                _slot1.AmmoInMagazine = 0;
                _slot1.ActiveFireMode = WeaponFireMode.Semi;
            }

            int prevSlotIndex = ActiveSlotIndex;
            ActiveWeaponSlot prevSlot = ActiveSlot;

            int resolvedSlotIndex;
            if (activeSlotIndex == 2)
            {
                resolvedSlotIndex = 2;
            }
            else if (activeSlotIndex == 0)
            {
                resolvedSlotIndex = _slot0.HasWeapon ? 0 : (_slot1.HasWeapon ? 1 : 2);
            }
            else if (activeSlotIndex == 1)
            {
                resolvedSlotIndex = _slot1.HasWeapon ? 1 : (_slot0.HasWeapon ? 0 : 2);
            }
            else
            {
                resolvedSlotIndex = 2;
            }

            ActiveSlotIndex = resolvedSlotIndex;
            _burstShotsRemaining = 0;
            LoadActiveSlotIntoView(recomputeReserveFromLoadout: false);
            AmmoInReserve = HasFirearm ? Math.Max(0, activeAmmoReserve) : 0;

            if (isReloading && ActiveSlot == ActiveWeaponSlot.Firearm && HasFirearm)
            {
                float progress01 = SimMath.ClampFinite(reloadProgress01, 0f, 1f, 0f);
                float dur = ReloadTotalDurationSeconds > 0.001f
                    ? ReloadTotalDurationSeconds
                    : Math.Max(0.25f, _firearmStats.ReloadSeconds);
                IsReloading = true;
                IsShotgunShellReload = shotgunReloadPhase != ShotgunReloadPhase.None || IsActiveFirearmShotgun();
                ActiveShotgunReloadPhase = shotgunReloadPhase;
                ReloadTotalDurationSeconds = dur;
                ReloadRemainingSeconds = dur * (1f - progress01);
            }
            else
            {
                ClearReloadState();
            }

            return prevSlotIndex != ActiveSlotIndex || prevSlot != ActiveSlot;
        }

        public int ApplyDamage(int amount, bool applyArmorMitigation = false)
        {
            if (IsDead || amount <= 0)
            {
                return 0;
            }

            int effectiveAmount = applyArmorMitigation && ProgressionModifiers.IncomingDamageMultiplier < 0.999f
                ? Math.Max(1, (int)Math.Round(amount * ProgressionModifiers.IncomingDamageMultiplier, MidpointRounding.AwayFromZero))
                : amount;

            int before = CurrentHp;
            CurrentHp = Math.Max(0, CurrentHp - effectiveAmount);
            if (IsDead)
            {
                CancelReload();
                IsSprinting = false;
                _wasSprinting = false;
                JumpCooldownRemaining = 0f;
            }

            return before - CurrentHp;
        }

        public void Heal(int amount)
        {
            if (IsDead || amount <= 0)
            {
                return;
            }

            CurrentHp = Math.Min(EffectiveMaxHp, CurrentHp + amount);
        }

        /// <summary>
        /// BUG-7.4: Restores HP when a Downed Co-op player is revived, even if <see cref="CurrentHp"/> reached 0
        /// (<see cref="IsDead"/> == true), without relaxing normal <see cref="Heal"/> guards for Solo deaths.
        /// </summary>
        public void ReviveFromDowned(int restoredHp)
        {
            int maxCap = Math.Max(1, EffectiveMaxHp);
            CurrentHp = Math.Clamp(Math.Max(1, restoredHp), 1, maxCap);
            MoveSlowRemainingSeconds = 0f;
            _moveSlowMultiplier = 1.0f;
            IsSprinting = false;
            _wasSprinting = false;
        }

        public void ApplyMoveSlow(float durationSeconds, float speedMultiplier)
        {
            if (IsDead || !SimMath.IsFinite(durationSeconds) || durationSeconds <= 0f)
            {
                return;
            }

            float resistance = Math.Clamp(ProgressionModifiers.MoveSlowResistanceRatio, 0f, 0.75f);
            float effectiveDuration = durationSeconds * (1f - resistance);
            if (effectiveDuration <= 0.001f)
            {
                return;
            }

            float clampedMultiplier = SimMath.ClampFinite(speedMultiplier, 0.45f, 1.0f, 1.0f);
            float effectiveMultiplier = 1f - ((1f - clampedMultiplier) * (1f - resistance));
            if (MoveSlowRemainingSeconds <= 0f)
            {
                _moveSlowMultiplier = effectiveMultiplier;
                MoveSlowRemainingSeconds = effectiveDuration;
            }
            else
            {
                _moveSlowMultiplier = Math.Min(_moveSlowMultiplier, effectiveMultiplier);
                MoveSlowRemainingSeconds = Math.Max(MoveSlowRemainingSeconds, effectiveDuration);
            }
        }

        public void DrainCombatStamina(float amount)
        {
            if (IsDead || !SimMath.IsFinite(amount) || amount <= 0f)
            {
                return;
            }

            float effectiveAmount = amount * ProgressionModifiers.BruiserStaminaDrainMultiplier;
            CurrentCombatStamina = Math.Max(0f, CurrentCombatStamina - effectiveAmount);
            _combatStaminaRegenDelayRemaining = Config.CombatStaminaRegenDelaySeconds * ProgressionModifiers.ArmStaminaRegenDelayMultiplier;
        }

        /// <summary>
        /// Applies deterministic survival caps (Hunger/Infection Max-HP cap, Thirst/Infection Max-Stamina cap)
        /// and carry-weight leg-stamina sprint drain multiplier. Clamps live pools to the effective caps.
        /// </summary>
        public void ApplySurvivalModifiers(
            int effectiveMaxHp,
            float effectiveMaxMoveStamina,
            float effectiveMaxCombatStamina,
            float sprintStaminaCostMultiplier)
        {
            EffectiveMaxHp = Math.Clamp(effectiveMaxHp, 1, Math.Max(Config.PlayerMaxHp, MaxHp));
            EffectiveMaxMoveStamina = SimMath.ClampFinite(effectiveMaxMoveStamina, 1f, Config.PlayerMaxMoveStamina, Config.PlayerMaxMoveStamina);
            EffectiveMaxCombatStamina = SimMath.ClampFinite(effectiveMaxCombatStamina, 1f, Config.PlayerMaxCombatStamina, Config.PlayerMaxCombatStamina);
            SprintStaminaCostMultiplier = SimMath.ClampFinite(sprintStaminaCostMultiplier, 0.5f, 10f, 1.0f);

            if (!IsDead && CurrentHp > EffectiveMaxHp)
            {
                CurrentHp = EffectiveMaxHp;
            }

            if (CurrentMoveStamina > EffectiveMaxMoveStamina)
            {
                CurrentMoveStamina = EffectiveMaxMoveStamina;
            }

            if (CurrentCombatStamina > EffectiveMaxCombatStamina)
            {
                CurrentCombatStamina = EffectiveMaxCombatStamina;
            }
        }

        private static float RegeneratePool(
            float current,
            float max,
            float regenPerSecond,
            float dt,
            ref float delayRemaining)
        {
            float regenDt = dt;
            if (delayRemaining > 0f)
            {
                if (regenDt <= delayRemaining)
                {
                    delayRemaining -= regenDt;
                    regenDt = 0f;
                }
                else
                {
                    regenDt -= delayRemaining;
                    delayRemaining = 0f;
                }
            }

            if (regenDt > 0f && current < max)
            {
                return Math.Min(max, current + (regenPerSecond * regenDt));
            }

            return current;
        }

        private bool IsActiveFirearmShotgun()
        {
            return _firearmStats.WeaponClass == WeaponClass.Shotgun ||
                   string.Equals(_firearmStats.WeaponId, "gun_shotgun_12g", StringComparison.OrdinalIgnoreCase);
        }

        private float ComputeShotgunReloadScale()
        {
            float effectiveReload = Math.Max(0.25f, _firearmStats.ReloadSeconds);
            return Math.Clamp(effectiveReload / BaseShotgunReloadSeconds, 0.20f, 4.0f);
        }

        private void EmitPendingMagazineReloadStages(float progress01)
        {
            if (!_magOutEmitted && progress01 >= MagazineReloadMagOutThreshold01)
            {
                _magOutEmitted = true;
                EmitReloadStage(WeaponReloadFoleyStage.MagOut);
            }

            if (!_magInEmitted && progress01 >= MagazineReloadMagInThreshold01)
            {
                _magInEmitted = true;
                EmitReloadStage(WeaponReloadFoleyStage.MagIn);
            }

            if (!_boltRackEmitted && progress01 >= MagazineReloadBoltRackThreshold01)
            {
                _boltRackEmitted = true;
                EmitReloadStage(WeaponReloadFoleyStage.BoltRack);
            }
        }

        private void AdvanceShotgunReload(float dt)
        {
            float remainingDt = Math.Max(0f, dt);
            float insertDur = ShotgunReloadInsertShellSeconds * _shotgunReloadScale;
            float pumpDur = ShotgunReloadEndPumpSeconds * _shotgunReloadScale;
            int guard = 0;

            while (IsReloading && IsShotgunShellReload && guard++ < 64)
            {
                if (_shotgunPhaseRemainingSeconds <= remainingDt + 1e-6f)
                {
                    float consumed = Math.Max(0f, _shotgunPhaseRemainingSeconds);
                    remainingDt = Math.Max(0f, remainingDt - consumed);
                    _shotgunPhaseRemainingSeconds = 0f;

                    if (ActiveShotgunReloadPhase == ShotgunReloadPhase.Start)
                    {
                        if (AmmoInMagazine < ActiveFirearmMagazineCapacity && AmmoInReserve > 0)
                        {
                            ActiveShotgunReloadPhase = ShotgunReloadPhase.InsertShell;
                            _shotgunPhaseDurationSeconds = insertDur;
                            _shotgunPhaseRemainingSeconds = insertDur;
                        }
                        else
                        {
                            ActiveShotgunReloadPhase = ShotgunReloadPhase.EndPump;
                            _shotgunPhaseDurationSeconds = pumpDur;
                            _shotgunPhaseRemainingSeconds = pumpDur;
                        }
                    }
                    else if (ActiveShotgunReloadPhase == ShotgunReloadPhase.InsertShell)
                    {
                        if (AmmoInMagazine < ActiveFirearmMagazineCapacity && AmmoInReserve > 0)
                        {
                            AmmoInMagazine++;
                            AmmoInReserve--;
                            ShotgunShellsInsertedThisReload++;
                            EmitReloadStage(WeaponReloadFoleyStage.ShotgunShell);
                        }

                        if (AmmoInMagazine < ActiveFirearmMagazineCapacity && AmmoInReserve > 0)
                        {
                            ActiveShotgunReloadPhase = ShotgunReloadPhase.InsertShell;
                            _shotgunPhaseDurationSeconds = insertDur;
                            _shotgunPhaseRemainingSeconds = insertDur;
                        }
                        else
                        {
                            ActiveShotgunReloadPhase = ShotgunReloadPhase.EndPump;
                            _shotgunPhaseDurationSeconds = pumpDur;
                            _shotgunPhaseRemainingSeconds = pumpDur;
                        }
                    }
                    else if (ActiveShotgunReloadPhase == ShotgunReloadPhase.EndPump)
                    {
                        EmitReloadStage(WeaponReloadFoleyStage.ShotgunPump);
                        ClearReloadState();
                        return;
                    }

                    if (remainingDt <= 1e-6f)
                    {
                        break;
                    }
                }
                else
                {
                    _shotgunPhaseRemainingSeconds -= remainingDt;
                    remainingDt = 0f;
                    break;
                }
            }

            if (IsReloading && IsShotgunShellReload)
            {
                RecomputeShotgunReloadRemaining();
            }
        }

        private void RecomputeShotgunReloadRemaining()
        {
            float insertDur = ShotgunReloadInsertShellSeconds * _shotgunReloadScale;
            float pumpDur = ShotgunReloadEndPumpSeconds * _shotgunReloadScale;
            int remainingShells = Math.Max(0, Math.Min(ActiveFirearmMagazineCapacity - AmmoInMagazine, AmmoInReserve));

            if (ActiveShotgunReloadPhase == ShotgunReloadPhase.Start)
            {
                ReloadRemainingSeconds = _shotgunPhaseRemainingSeconds + (remainingShells * insertDur) + pumpDur;
            }
            else if (ActiveShotgunReloadPhase == ShotgunReloadPhase.InsertShell)
            {
                int extraFullShells = Math.Max(0, remainingShells - 1);
                ReloadRemainingSeconds = _shotgunPhaseRemainingSeconds + (extraFullShells * insertDur) + pumpDur;
            }
            else if (ActiveShotgunReloadPhase == ShotgunReloadPhase.EndPump)
            {
                ReloadRemainingSeconds = _shotgunPhaseRemainingSeconds;
            }
            else
            {
                ReloadRemainingSeconds = 0f;
            }
        }

        private void EmitReloadStage(WeaponReloadFoleyStage stage)
        {
            int variant = _reloadStageVariantCounter;
            _reloadStageVariantCounter = (_reloadStageVariantCounter + 1) & 0x7FFFFFFF;
            ReloadStageTriggered?.Invoke(stage, variant);
        }

        private void CompleteReload()
        {
            ClearReloadState();

            int needed = ActiveFirearmMagazineCapacity - AmmoInMagazine;
            int loaded = Math.Min(needed, AmmoInReserve);
            AmmoInMagazine += loaded;
            AmmoInReserve -= loaded;
        }

        private void CancelReload()
        {
            ClearReloadState();
            _burstShotsRemaining = 0;
        }

        private void ClearReloadState()
        {
            IsReloading = false;
            IsShotgunShellReload = false;
            ActiveShotgunReloadPhase = ShotgunReloadPhase.None;
            ReloadTotalDurationSeconds = 0f;
            ReloadRemainingSeconds = 0f;
            _shotgunPhaseDurationSeconds = 0f;
            _shotgunPhaseRemainingSeconds = 0f;
            _shotgunReloadScale = 1.0f;
            ShotgunShellsInsertedThisReload = 0;
            _magOutEmitted = false;
            _magInEmitted = false;
            _boltRackEmitted = false;
        }

        private NoiseEvent EmitNoise(
            NoiseEventBus noiseBus,
            SimVector3 position,
            float radiusMeters,
            float intensity,
            NoiseSourceType sourceType)
        {
            LastNoiseRadiusMeters = radiusMeters;
            LastNoiseIntensity = intensity;
            LastNoiseSource = sourceType;

            if (noiseBus != null)
            {
                return noiseBus.Emit(position, radiusMeters, intensity, sourceType, ElapsedTimeSeconds, TickCount);
            }

            return new NoiseEvent(0, position, radiusMeters, intensity, sourceType, ElapsedTimeSeconds, TickCount);
        }

        private AttackAttemptResult FailedAttack(AttackFailureReason reason)
        {
            return new AttackAttemptResult(false, ActiveSlot, 0, 0f, default, reason);
        }
    }
}
