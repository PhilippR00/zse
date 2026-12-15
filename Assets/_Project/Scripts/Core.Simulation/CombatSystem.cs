using System;

namespace ZSE.Core.Simulation
{
    public enum ActiveWeaponSlot
    {
        Unarmed = 0,
        Melee = 1,
        Firearm = 2,
        Bow = 3
    }

    public enum AttackFailureReason
    {
        None = 0,
        Dead = 1,
        Cooldown = 2,
        Reloading = 3,
        InsufficientStamina = 4,
        OutOfAmmo = 5,
        WeaponNotEquipped = 6,
        InsufficientDraw = 7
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
        public float rangeMeters = 28.0f;
        public float cooldownSeconds = 0.26f;
        public int magazineCapacity = 12;
        public float reloadSeconds = 1.5f;
        public float noiseRadiusMeters = 32.0f;
        public float noiseIntensity = 1.0f;
    }

    [Serializable]
    public sealed class BowWeaponConfigData
    {
        public string weaponId = "weapon_bow";
        public string displayName = "Jagdbogen";
        public int minDamage = 28;
        public int maxDamage = 82;
        public float minRangeMeters = 14.0f;
        public float maxRangeMeters = 42.0f;
        public float minDrawSeconds = 0.25f;
        public float fullDrawSeconds = 1.05f;
        public float cooldownSeconds = 0.55f;
        public float drawStaminaPerSecond = 14.0f;
        public float releaseStaminaCost = 8.0f;
        public float minStaminaToStartDraw = 12.0f;
        public float noiseRadiusMeters = 8.5f;
        public float noiseIntensity = 0.22f;
    }

    [Serializable]
    public sealed class CombatAndNoiseConfigData
    {
        public int playerMaxHp = 100;
        public float playerMaxMoveStamina = 100.0f;
        public float sprintStaminaPerSecond = 22.0f;
        public float moveStaminaRegenPerSecond = 16.0f;
        public float moveStaminaRegenDelaySeconds = 0.75f;
        public float sprintMinStaminaToStart = 10.0f;
        public float playerMaxCombatStamina = 100.0f;
        public float combatStaminaRegenPerSecond = 20.0f;
        public float combatStaminaRegenDelaySeconds = 0.65f;
        public float walkNoiseRadiusMeters = 4.0f;
        public float walkNoiseIntensity = 0.25f;
        public float sprintNoiseRadiusMeters = 11.0f;
        public float sprintNoiseIntensity = 0.60f;
        public float footstepNoiseIntervalSeconds = 0.55f;
        public MeleeWeaponConfigData melee = new MeleeWeaponConfigData();
        public FirearmWeaponConfigData firearm = new FirearmWeaponConfigData();
        public BowWeaponConfigData bow = new BowWeaponConfigData();
    }

    public sealed class CombatAndNoiseConfig
    {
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

        public string BowWeaponId { get; }
        public string BowDisplayName { get; }
        public int BowMinDamage { get; }
        public int BowMaxDamage { get; }
        public float BowMinRangeMeters { get; }
        public float BowMaxRangeMeters { get; }
        public float BowMinDrawSeconds { get; }
        public float BowFullDrawSeconds { get; }
        public float BowCooldownSeconds { get; }
        public float BowDrawStaminaPerSecond { get; }
        public float BowReleaseStaminaCost { get; }
        public float BowMinStaminaToStartDraw { get; }
        public float BowNoiseRadiusMeters { get; }
        public float BowNoiseIntensity { get; }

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

            BowWeaponConfigData bowData = data.bow ?? new BowWeaponConfigData();
            BowWeaponId = string.IsNullOrWhiteSpace(bowData.weaponId) ? "weapon_bow" : bowData.weaponId.Trim();
            BowDisplayName = string.IsNullOrWhiteSpace(bowData.displayName) ? "Jagdbogen" : bowData.displayName.Trim();
            BowMinDamage = Math.Max(1, bowData.minDamage > 0 ? bowData.minDamage : 28);
            BowMaxDamage = Math.Max(BowMinDamage, bowData.maxDamage > 0 ? bowData.maxDamage : 82);
            BowMinRangeMeters = Math.Max(2f, bowData.minRangeMeters > 0f ? bowData.minRangeMeters : 14f);
            BowMaxRangeMeters = Math.Max(BowMinRangeMeters, bowData.maxRangeMeters > 0f ? bowData.maxRangeMeters : 42f);
            BowMinDrawSeconds = Math.Max(0.05f, bowData.minDrawSeconds > 0f ? bowData.minDrawSeconds : 0.25f);
            BowFullDrawSeconds = Math.Max(BowMinDrawSeconds + 0.05f, bowData.fullDrawSeconds > 0f ? bowData.fullDrawSeconds : 1.05f);
            BowCooldownSeconds = Math.Max(0.1f, bowData.cooldownSeconds > 0f ? bowData.cooldownSeconds : 0.55f);
            BowDrawStaminaPerSecond = Math.Max(0f, bowData.drawStaminaPerSecond);
            BowReleaseStaminaCost = Math.Max(0f, bowData.releaseStaminaCost);
            BowMinStaminaToStartDraw = Math.Max(0f, bowData.minStaminaToStartDraw);
            BowNoiseRadiusMeters = Math.Max(0f, bowData.noiseRadiusMeters);
            BowNoiseIntensity = Math.Clamp(bowData.noiseIntensity, 0f, 1f);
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

        public AttackAttemptResult(
            bool succeeded,
            ActiveWeaponSlot weaponSlot,
            int damage,
            float rangeMeters,
            NoiseEvent emittedNoise,
            AttackFailureReason failureReason)
        {
            Succeeded = succeeded;
            WeaponSlot = weaponSlot;
            Damage = damage;
            RangeMeters = rangeMeters;
            EmittedNoise = emittedNoise;
            FailureReason = failureReason;
        }
    }

    /// <summary>
    /// Deterministic player combat, split stamina (Move/Leg stamina vs. Combat/Arm stamina),
    /// ammo/reload, and noise emission state for a single raid.
    /// </summary>
    public sealed class PlayerCombatState
    {
        private const int UnarmedFallbackDamage = 14;
        private const float UnarmedFallbackRange = 1.9f;

        private float _moveStaminaRegenDelayRemaining;
        private float _combatStaminaRegenDelayRemaining;
        private float _footstepNoiseTimer;
        private bool _wasSprinting;

        public CombatAndNoiseConfig Config { get; }
        public int MaxHp => Config.PlayerMaxHp;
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
        public PlayerProgressionModifiers ProgressionModifiers { get; private set; } = PlayerProgressionModifiers.Identity;
        public bool IsSprinting { get; private set; }

        public bool HasMeleeWeapon { get; private set; }
        public bool HasFirearm { get; private set; }
        public bool HasBow { get; private set; }
        public ActiveWeaponSlot ActiveSlot { get; private set; }

        public int AmmoInMagazine { get; private set; }
        public int AmmoInReserve { get; private set; }
        public int TotalAmmo => AmmoInMagazine + AmmoInReserve;
        public int ArrowCount { get; private set; }
        public bool IsDrawingBow { get; private set; }
        public float BowDrawElapsedSeconds { get; private set; }
        public float BowDrawProgress01 => IsDrawingBow && Config.BowFullDrawSeconds > 0.001f
            ? Math.Clamp(BowDrawElapsedSeconds / Config.BowFullDrawSeconds, 0f, 1f)
            : 0f;
        public bool IsBowReadyToFire => IsDrawingBow && BowDrawElapsedSeconds >= Config.BowMinDrawSeconds;
        public bool IsReloading { get; private set; }
        public float ReloadRemainingSeconds { get; private set; }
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
            ResetForRaid(hasMelee, hasFirearm, totalAmmo, hasBow: false, arrowCount: 0);
        }

        public void ResetForRaid(bool hasMelee, bool hasFirearm, int totalAmmo, bool hasBow, int arrowCount)
        {
            EffectiveMaxHp = Config.PlayerMaxHp;
            EffectiveMaxMoveStamina = Config.PlayerMaxMoveStamina;
            EffectiveMaxCombatStamina = Config.PlayerMaxCombatStamina;
            SprintStaminaCostMultiplier = 1.0f;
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
            HasBow = hasBow;

            int clampedAmmo = Math.Max(0, totalAmmo);
            if (hasFirearm)
            {
                AmmoInMagazine = Math.Min(Config.FirearmMagazineCapacity, clampedAmmo);
                AmmoInReserve = clampedAmmo - AmmoInMagazine;
            }
            else
            {
                AmmoInMagazine = 0;
                AmmoInReserve = clampedAmmo;
            }

            ArrowCount = Math.Max(0, arrowCount);
            IsDrawingBow = false;
            BowDrawElapsedSeconds = 0f;

            IsReloading = false;
            ReloadRemainingSeconds = 0f;
            AttackCooldownRemaining = 0f;

            if (hasMelee)
            {
                ActiveSlot = ActiveWeaponSlot.Melee;
            }
            else if (hasFirearm)
            {
                ActiveSlot = ActiveWeaponSlot.Firearm;
            }
            else if (hasBow)
            {
                ActiveSlot = ActiveWeaponSlot.Bow;
            }
            else
            {
                ActiveSlot = ActiveWeaponSlot.Unarmed;
            }

            ElapsedTimeSeconds = 0.0;
            TickCount = 0;
            LastNoiseIntensity = 0f;
            LastNoiseRadiusMeters = 0f;
            LastNoiseSource = NoiseSourceType.FootstepWalk;
        }

        public void ResetFromRaidLoadout(ActiveRaidLoadout loadout, string ammoItemId, string arrowItemId = "ammo_arrows")
        {
            if (loadout == null)
            {
                ResetForRaid(false, false, 0, false, 0);
                return;
            }

            int totalAmmo = loadout.CarriedItems.GetCount(ammoItemId);
            int totalArrows = !string.IsNullOrWhiteSpace(arrowItemId) ? loadout.GetTotalCount(arrowItemId) : 0;
            ResetForRaid(loadout.HasMeleeWeapon, loadout.HasFirearm, totalAmmo, loadout.HasBow, totalArrows);
        }

        public void ApplyProgressionModifiers(PlayerProgressionModifiers modifiers)
        {
            ProgressionModifiers = modifiers ?? PlayerProgressionModifiers.Identity;
        }

        public bool SwitchWeapon(ActiveWeaponSlot targetSlot)
        {
            if (IsDead)
            {
                return false;
            }

            if (targetSlot == ActiveWeaponSlot.Melee)
            {
                ActiveSlot = HasMeleeWeapon ? ActiveWeaponSlot.Melee : ActiveWeaponSlot.Unarmed;
                CancelReload();
                CancelBowDraw();
                return true;
            }

            if (targetSlot == ActiveWeaponSlot.Firearm)
            {
                if (!HasFirearm)
                {
                    return false;
                }

                CancelBowDraw();
                ActiveSlot = ActiveWeaponSlot.Firearm;
                return true;
            }

            if (targetSlot == ActiveWeaponSlot.Bow)
            {
                if (!HasBow)
                {
                    return false;
                }

                CancelReload();
                ActiveSlot = ActiveWeaponSlot.Bow;
                return true;
            }

            ActiveSlot = ActiveWeaponSlot.Unarmed;
            CancelReload();
            CancelBowDraw();
            return true;
        }

        public string GetActiveWeaponDisplayName()
        {
            return ActiveSlot switch
            {
                ActiveWeaponSlot.Melee => Config.MeleeDisplayName,
                ActiveWeaponSlot.Firearm => Config.FirearmDisplayName,
                ActiveWeaponSlot.Bow => Config.BowDisplayName,
                _ => "Fäuste (Not-Nahkampf)"
            };
        }

        public bool Tick(
            double deltaSeconds,
            bool isMoving,
            bool wantsSprint,
            SimVector3 position,
            NoiseEventBus noiseBus)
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
                return false;
            }

            float dt = (float)deltaSeconds;

            if (AttackCooldownRemaining > 0f)
            {
                AttackCooldownRemaining = Math.Max(0f, AttackCooldownRemaining - dt);
            }

            if (IsReloading)
            {
                ReloadRemainingSeconds -= dt;
                if (ReloadRemainingSeconds <= 0f)
                {
                    CompleteReload();
                }
            }

            // 1) Movement / Leg Stamina (Sprint — affected by carry weight multiplier; Combat/Arm stamina stays independent)
            bool canSprint = isMoving && wantsSprint &&
                             (_wasSprinting ? CurrentMoveStamina > 0.01f : CurrentMoveStamina >= Config.SprintMinStaminaToStart);

            if (canSprint)
            {
                float drainRate = Config.SprintStaminaPerSecond *
                                  Math.Max(0.1f, SprintStaminaCostMultiplier) *
                                  ProgressionModifiers.SprintStaminaDrainMultiplier;
                CurrentMoveStamina = Math.Max(0f, CurrentMoveStamina - (drainRate * dt));
                _moveStaminaRegenDelayRemaining = Config.MoveStaminaRegenDelaySeconds;
                IsSprinting = CurrentMoveStamina > 0.01f;
                _wasSprinting = IsSprinting;
            }
            else
            {
                IsSprinting = false;
                _wasSprinting = false;
                CurrentMoveStamina = RegeneratePool(
                    CurrentMoveStamina,
                    EffectiveMaxMoveStamina,
                    Config.MoveStaminaRegenPerSecond,
                    dt,
                    ref _moveStaminaRegenDelayRemaining);
            }

            // 2) Combat / Arm Stamina (independent from leg/sprint stamina; drained continuously while drawing Bow)
            if (IsDrawingBow)
            {
                if (ActiveSlot != ActiveWeaponSlot.Bow || !HasBow || ArrowCount <= 0)
                {
                    CancelBowDraw();
                }
                else
                {
                    BowDrawElapsedSeconds += dt;
                    float drawDrain = Config.BowDrawStaminaPerSecond * ProgressionModifiers.CombatArmStaminaCostMultiplier * dt;
                    CurrentCombatStamina = Math.Max(0f, CurrentCombatStamina - drawDrain);
                    _combatStaminaRegenDelayRemaining = Config.CombatStaminaRegenDelaySeconds;

                    if (CurrentCombatStamina <= 0.01f)
                    {
                        CancelBowDraw();
                    }
                }
            }
            else
            {
                CurrentCombatStamina = RegeneratePool(
                    CurrentCombatStamina,
                    EffectiveMaxCombatStamina,
                    Config.CombatStaminaRegenPerSecond,
                    dt,
                    ref _combatStaminaRegenDelayRemaining);
            }

            // 3) Footstep noise cadence
            if (isMoving)
            {
                _footstepNoiseTimer -= dt;
                if (_footstepNoiseTimer <= 0f)
                {
                    _footstepNoiseTimer = Config.FootstepNoiseIntervalSeconds;
                    if (IsSprinting)
                    {
                        EmitNoise(
                            noiseBus,
                            position,
                            Config.SprintNoiseRadiusMeters * ProgressionModifiers.MovementNoiseRadiusMultiplier,
                            Config.SprintNoiseIntensity,
                            NoiseSourceType.FootstepSprint);
                    }
                    else
                    {
                        EmitNoise(
                            noiseBus,
                            position,
                            Config.WalkNoiseRadiusMeters * ProgressionModifiers.MovementNoiseRadiusMultiplier,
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

        public bool TryBeginBowDraw()
        {
            if (IsDead || ActiveSlot != ActiveWeaponSlot.Bow || !HasBow)
            {
                return false;
            }

            if (IsDrawingBow || AttackCooldownRemaining > 0f || ArrowCount <= 0)
            {
                return false;
            }

            float minStartStamina = Config.BowMinStaminaToStartDraw * ProgressionModifiers.CombatArmStaminaCostMultiplier;
            if (CurrentCombatStamina < minStartStamina)
            {
                return false;
            }

            IsDrawingBow = true;
            BowDrawElapsedSeconds = 0f;
            _combatStaminaRegenDelayRemaining = Config.CombatStaminaRegenDelaySeconds;
            return true;
        }

        public void CancelBowDraw()
        {
            IsDrawingBow = false;
            BowDrawElapsedSeconds = 0f;
        }

        public AttackAttemptResult TryReleaseBowShot(SimVector3 origin, NoiseEventBus noiseBus)
        {
            if (IsDead)
            {
                CancelBowDraw();
                return FailedAttack(AttackFailureReason.Dead);
            }

            if (ActiveSlot != ActiveWeaponSlot.Bow || !HasBow)
            {
                CancelBowDraw();
                return FailedAttack(AttackFailureReason.WeaponNotEquipped);
            }

            if (ArrowCount <= 0)
            {
                CancelBowDraw();
                return FailedAttack(AttackFailureReason.OutOfAmmo);
            }

            if (AttackCooldownRemaining > 0f)
            {
                CancelBowDraw();
                return FailedAttack(AttackFailureReason.Cooldown);
            }

            if (!IsDrawingBow || BowDrawElapsedSeconds < Config.BowMinDrawSeconds)
            {
                CancelBowDraw();
                return FailedAttack(AttackFailureReason.InsufficientDraw);
            }

            float drawSpan = Math.Max(0.05f, Config.BowFullDrawSeconds - Config.BowMinDrawSeconds);
            float drawRatio = Math.Clamp((BowDrawElapsedSeconds - Config.BowMinDrawSeconds) / drawSpan, 0f, 1f);

            float rawDamage = Config.BowMinDamage + ((Config.BowMaxDamage - Config.BowMinDamage) * drawRatio);
            int finalDamage = Math.Max(
                1,
                (int)Math.Round(rawDamage * ProgressionModifiers.BowDamageMultiplier, MidpointRounding.AwayFromZero));
            float finalRange = Config.BowMinRangeMeters + ((Config.BowMaxRangeMeters - Config.BowMinRangeMeters) * drawRatio);

            float releaseStamina = Config.BowReleaseStaminaCost * ProgressionModifiers.CombatArmStaminaCostMultiplier;
            CurrentCombatStamina = Math.Max(0f, CurrentCombatStamina - releaseStamina);
            _combatStaminaRegenDelayRemaining = Config.CombatStaminaRegenDelaySeconds;

            ArrowCount--;
            AttackCooldownRemaining = Config.BowCooldownSeconds;
            CancelBowDraw();

            NoiseEvent bowNoise = EmitNoise(
                noiseBus,
                origin,
                Config.BowNoiseRadiusMeters,
                Config.BowNoiseIntensity,
                NoiseSourceType.BowShot);

            return new AttackAttemptResult(
                succeeded: true,
                weaponSlot: ActiveWeaponSlot.Bow,
                damage: finalDamage,
                rangeMeters: finalRange,
                emittedNoise: bowNoise,
                failureReason: AttackFailureReason.None);
        }

        public AttackAttemptResult TryAttack(SimVector3 origin, NoiseEventBus noiseBus)
        {
            if (IsDead)
            {
                return FailedAttack(AttackFailureReason.Dead);
            }

            if (IsReloading)
            {
                return FailedAttack(AttackFailureReason.Reloading);
            }

            if (AttackCooldownRemaining > 0f)
            {
                return FailedAttack(AttackFailureReason.Cooldown);
            }

            if (ActiveSlot == ActiveWeaponSlot.Bow)
            {
                return TryReleaseBowShot(origin, noiseBus);
            }

            if (ActiveSlot == ActiveWeaponSlot.Firearm)
            {
                if (!HasFirearm)
                {
                    return FailedAttack(AttackFailureReason.WeaponNotEquipped);
                }

                if (AmmoInMagazine <= 0)
                {
                    return FailedAttack(AttackFailureReason.OutOfAmmo);
                }

                AmmoInMagazine--;
                AttackCooldownRemaining = Config.FirearmCooldownSeconds;

                NoiseEvent gunshotNoise = EmitNoise(
                    noiseBus,
                    origin,
                    Config.FirearmNoiseRadiusMeters,
                    Config.FirearmNoiseIntensity,
                    NoiseSourceType.Gunshot);

                int firearmDmg = ProgressionModifiers.FirearmDamageMultiplier > 1.001f
                    ? Math.Max(1, (int)Math.Round(Config.FirearmDamage * ProgressionModifiers.FirearmDamageMultiplier, MidpointRounding.AwayFromZero))
                    : Config.FirearmDamage;

                return new AttackAttemptResult(
                    succeeded: true,
                    weaponSlot: ActiveWeaponSlot.Firearm,
                    damage: firearmDmg,
                    rangeMeters: Config.FirearmRangeMeters,
                    emittedNoise: gunshotNoise,
                    failureReason: AttackFailureReason.None);
            }

            // Melee or Unarmed fallback -> uses Combat / Arm Stamina ONLY!
            float effectiveMeleeStaminaCost = Config.MeleeStaminaCost * ProgressionModifiers.CombatArmStaminaCostMultiplier;
            if (CurrentCombatStamina < effectiveMeleeStaminaCost)
            {
                return FailedAttack(AttackFailureReason.InsufficientStamina);
            }

            CurrentCombatStamina = Math.Max(0f, CurrentCombatStamina - effectiveMeleeStaminaCost);
            _combatStaminaRegenDelayRemaining = Config.CombatStaminaRegenDelaySeconds;
            AttackCooldownRemaining = Config.MeleeCooldownSeconds;

            int baseMeleeDmg = ActiveSlot == ActiveWeaponSlot.Melee ? Config.MeleeDamage : UnarmedFallbackDamage;
            int dmg = ActiveSlot == ActiveWeaponSlot.Melee && ProgressionModifiers.MeleeDamageMultiplier > 1.001f
                ? Math.Max(1, (int)Math.Round(baseMeleeDmg * ProgressionModifiers.MeleeDamageMultiplier, MidpointRounding.AwayFromZero))
                : baseMeleeDmg;
            float range = ActiveSlot == ActiveWeaponSlot.Melee ? Config.MeleeRangeMeters : UnarmedFallbackRange;

            NoiseEvent meleeNoise = EmitNoise(
                noiseBus,
                origin,
                Config.MeleeNoiseRadiusMeters,
                Config.MeleeNoiseIntensity,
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

            if (IsReloading || AmmoInMagazine >= Config.FirearmMagazineCapacity || AmmoInReserve <= 0)
            {
                return false;
            }

            IsReloading = true;
            ReloadRemainingSeconds = Math.Max(0.25f, Config.FirearmReloadSeconds * ProgressionModifiers.ReloadDurationMultiplier);
            return true;
        }

        public void AddReserveAmmo(int amount)
        {
            if (amount > 0)
            {
                AmmoInReserve += amount;
            }
        }

        public void AddArrows(int amount)
        {
            if (amount > 0)
            {
                ArrowCount += amount;
            }
        }

        public void SetArrowCount(int amount)
        {
            ArrowCount = Math.Max(0, amount);
            if (ArrowCount <= 0 && IsDrawingBow)
            {
                CancelBowDraw();
            }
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
                CancelBowDraw();
                IsSprinting = false;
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
        /// Applies deterministic survival caps (Hunger/Infection Max-HP cap, Thirst/Infection Max-Stamina cap)
        /// and carry-weight leg-stamina sprint drain multiplier. Clamps live pools to the effective caps.
        /// </summary>
        public void ApplySurvivalModifiers(
            int effectiveMaxHp,
            float effectiveMaxMoveStamina,
            float effectiveMaxCombatStamina,
            float sprintStaminaCostMultiplier)
        {
            EffectiveMaxHp = Math.Clamp(effectiveMaxHp, 1, Config.PlayerMaxHp);
            EffectiveMaxMoveStamina = Math.Clamp(effectiveMaxMoveStamina, 1f, Config.PlayerMaxMoveStamina);
            EffectiveMaxCombatStamina = Math.Clamp(effectiveMaxCombatStamina, 1f, Config.PlayerMaxCombatStamina);
            SprintStaminaCostMultiplier = Math.Max(0.5f, sprintStaminaCostMultiplier);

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

        private void CompleteReload()
        {
            IsReloading = false;
            ReloadRemainingSeconds = 0f;

            int needed = Config.FirearmMagazineCapacity - AmmoInMagazine;
            int loaded = Math.Min(needed, AmmoInReserve);
            AmmoInMagazine += loaded;
            AmmoInReserve -= loaded;
        }

        private void CancelReload()
        {
            IsReloading = false;
            ReloadRemainingSeconds = 0f;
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
