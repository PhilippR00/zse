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

    [Serializable]
    public sealed class MeleeWeaponConfigData
    {
        public string weaponId = "melee_crowbar";
        public string displayName = "Brechstange";
        public int damage = 34;
        public float rangeMeters = 2.4f;
        public float cooldownSeconds = 0.60f;
        public float staminaCost = 18.0f;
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
    public sealed class CombatAndNoiseConfigData
    {
        public int playerMaxHp = 100;
        public float playerMaxStamina = 100.0f;
        public float sprintStaminaPerSecond = 22.0f;
        public float staminaRegenPerSecond = 16.0f;
        public float staminaRegenDelaySeconds = 0.75f;
        public float sprintMinStaminaToStart = 10.0f;
        public float walkNoiseRadiusMeters = 4.0f;
        public float walkNoiseIntensity = 0.25f;
        public float sprintNoiseRadiusMeters = 11.0f;
        public float sprintNoiseIntensity = 0.60f;
        public float footstepNoiseIntervalSeconds = 0.55f;
        public MeleeWeaponConfigData melee = new MeleeWeaponConfigData();
        public FirearmWeaponConfigData firearm = new FirearmWeaponConfigData();
    }

    public sealed class CombatAndNoiseConfig
    {
        public int PlayerMaxHp { get; }
        public float PlayerMaxStamina { get; }
        public float SprintStaminaPerSecond { get; }
        public float StaminaRegenPerSecond { get; }
        public float StaminaRegenDelaySeconds { get; }
        public float SprintMinStaminaToStart { get; }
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

        private CombatAndNoiseConfig(CombatAndNoiseConfigData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.playerMaxHp <= 0) throw new ArgumentOutOfRangeException(nameof(data.playerMaxHp));
            if (data.playerMaxStamina <= 0f) throw new ArgumentOutOfRangeException(nameof(data.playerMaxStamina));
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
            PlayerMaxStamina = data.playerMaxStamina;
            SprintStaminaPerSecond = Math.Max(0f, data.sprintStaminaPerSecond);
            StaminaRegenPerSecond = Math.Max(0f, data.staminaRegenPerSecond);
            StaminaRegenDelaySeconds = Math.Max(0f, data.staminaRegenDelaySeconds);
            SprintMinStaminaToStart = Math.Max(0f, data.sprintMinStaminaToStart);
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
    /// Deterministic player combat, stamina, ammo/reload, and noise emission state for a single raid.
    /// </summary>
    public sealed class PlayerCombatState
    {
        private const int UnarmedFallbackDamage = 14;
        private const float UnarmedFallbackRange = 1.9f;

        private float _staminaRegenDelayRemaining;
        private float _footstepNoiseTimer;
        private bool _wasSprinting;

        public CombatAndNoiseConfig Config { get; }
        public int MaxHp => Config.PlayerMaxHp;
        public int CurrentHp { get; private set; }
        public bool IsDead => CurrentHp <= 0;

        public float MaxStamina => Config.PlayerMaxStamina;
        public float CurrentStamina { get; private set; }
        public bool IsSprinting { get; private set; }

        public bool HasMeleeWeapon { get; private set; }
        public bool HasFirearm { get; private set; }
        public ActiveWeaponSlot ActiveSlot { get; private set; }

        public int AmmoInMagazine { get; private set; }
        public int AmmoInReserve { get; private set; }
        public int TotalAmmo => AmmoInMagazine + AmmoInReserve;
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
            CurrentHp = Config.PlayerMaxHp;
            CurrentStamina = Config.PlayerMaxStamina;
            _staminaRegenDelayRemaining = 0f;
            _footstepNoiseTimer = 0f;
            _wasSprinting = false;
            IsSprinting = false;

            HasMeleeWeapon = hasMelee;
            HasFirearm = hasFirearm;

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

        public void ResetFromRaidLoadout(ActiveRaidLoadout loadout, string ammoItemId)
        {
            if (loadout == null)
            {
                ResetForRaid(false, false, 0);
                return;
            }

            int totalAmmo = loadout.CarriedItems.GetCount(ammoItemId);
            ResetForRaid(loadout.HasMeleeWeapon, loadout.HasFirearm, totalAmmo);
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
                return true;
            }

            if (targetSlot == ActiveWeaponSlot.Firearm)
            {
                if (!HasFirearm)
                {
                    return false;
                }

                ActiveSlot = ActiveWeaponSlot.Firearm;
                return true;
            }

            ActiveSlot = ActiveWeaponSlot.Unarmed;
            CancelReload();
            return true;
        }

        public string GetActiveWeaponDisplayName()
        {
            return ActiveSlot switch
            {
                ActiveWeaponSlot.Melee => Config.MeleeDisplayName,
                ActiveWeaponSlot.Firearm => Config.FirearmDisplayName,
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

            // Cooldown & Reload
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

            // Stamina & Sprint
            bool canSprint = isMoving && wantsSprint &&
                             (_wasSprinting ? CurrentStamina > 0.01f : CurrentStamina >= Config.SprintMinStaminaToStart);

            if (canSprint)
            {
                CurrentStamina = Math.Max(0f, CurrentStamina - (Config.SprintStaminaPerSecond * dt));
                _staminaRegenDelayRemaining = Config.StaminaRegenDelaySeconds;
                IsSprinting = CurrentStamina > 0.01f;
                _wasSprinting = IsSprinting;
            }
            else
            {
                IsSprinting = false;
                _wasSprinting = false;

                float regenDt = dt;
                if (_staminaRegenDelayRemaining > 0f)
                {
                    if (regenDt <= _staminaRegenDelayRemaining)
                    {
                        _staminaRegenDelayRemaining -= regenDt;
                        regenDt = 0f;
                    }
                    else
                    {
                        regenDt -= _staminaRegenDelayRemaining;
                        _staminaRegenDelayRemaining = 0f;
                    }
                }

                if (regenDt > 0f && CurrentStamina < Config.PlayerMaxStamina)
                {
                    CurrentStamina = Math.Min(Config.PlayerMaxStamina, CurrentStamina + (Config.StaminaRegenPerSecond * regenDt));
                }
            }

            // Footstep noise cadence
            if (isMoving)
            {
                _footstepNoiseTimer -= dt;
                if (_footstepNoiseTimer <= 0f)
                {
                    _footstepNoiseTimer = Config.FootstepNoiseIntervalSeconds;
                    if (IsSprinting)
                    {
                        EmitNoise(noiseBus, position, Config.SprintNoiseRadiusMeters, Config.SprintNoiseIntensity, NoiseSourceType.FootstepSprint);
                    }
                    else
                    {
                        EmitNoise(noiseBus, position, Config.WalkNoiseRadiusMeters, Config.WalkNoiseIntensity, NoiseSourceType.FootstepWalk);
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

                return new AttackAttemptResult(
                    succeeded: true,
                    weaponSlot: ActiveWeaponSlot.Firearm,
                    damage: Config.FirearmDamage,
                    rangeMeters: Config.FirearmRangeMeters,
                    emittedNoise: gunshotNoise,
                    failureReason: AttackFailureReason.None);
            }

            // Melee or Unarmed fallback
            if (CurrentStamina < Config.MeleeStaminaCost)
            {
                return FailedAttack(AttackFailureReason.InsufficientStamina);
            }

            CurrentStamina = Math.Max(0f, CurrentStamina - Config.MeleeStaminaCost);
            _staminaRegenDelayRemaining = Config.StaminaRegenDelaySeconds;
            AttackCooldownRemaining = Config.MeleeCooldownSeconds;

            int dmg = ActiveSlot == ActiveWeaponSlot.Melee ? Config.MeleeDamage : UnarmedFallbackDamage;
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
            ReloadRemainingSeconds = Config.FirearmReloadSeconds;
            return true;
        }

        public void AddReserveAmmo(int amount)
        {
            if (amount > 0)
            {
                AmmoInReserve += amount;
            }
        }

        public int ApplyDamage(int amount)
        {
            if (IsDead || amount <= 0)
            {
                return 0;
            }

            int before = CurrentHp;
            CurrentHp = Math.Max(0, CurrentHp - amount);
            if (IsDead)
            {
                CancelReload();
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

            CurrentHp = Math.Min(Config.PlayerMaxHp, CurrentHp + amount);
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
