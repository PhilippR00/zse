using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    [Serializable]
    public sealed class CoopRaidConfigData
    {
        public int maxPlayers = 4;
        public int defaultDirectIpPort = 7777;
        public bool steamTransportEnabledByDefault = false;
        public int steamAppId = 480;
        public float steamJoinTimeoutSeconds = 20.0f;
        public bool preferSteamWhenAvailable = true;
        public float bleedoutDurationSeconds = 30.0f;
        public float reviveHoldDurationSeconds = 4.5f;
        public float reviveRangeMeters = 2.5f;
        public float reviveCancelDistanceMeters = 3.0f;
        public float reviveRestoredHealth = 30.0f;
        public bool zombiesIgnoreDownedPlayers = true;
        public bool reviveInterruptedOnRescuerDamage = true;
        public bool friendlyFireEnabled = true;
        public float friendlyFireDamageMultiplier = 1.0f;
    }

    /// <summary>
    /// Text-first Co-op raid Downed/Revive and transport defaults loaded from coop_raid.json.
    /// Pure deterministic C#, zero UnityEngine dependencies.
    /// </summary>
    public sealed class CoopRaidConfig
    {
        public const uint DefaultSteamAppId = 480U;
        public const float DefaultSteamJoinTimeoutSeconds = 20.0f;

        public int MaxPlayers { get; }
        public ushort DefaultDirectIpPort { get; }
        public bool SteamTransportEnabledByDefault { get; }
        public uint SteamAppId { get; }
        public float SteamJoinTimeoutSeconds { get; }
        public bool PreferSteamWhenAvailable { get; }
        public float BleedoutDurationSeconds { get; }
        public float ReviveHoldDurationSeconds { get; }
        public float ReviveRangeMeters { get; }
        public float ReviveCancelDistanceMeters { get; }
        public float ReviveRestoredHealth { get; }
        public bool ZombiesIgnoreDownedPlayers { get; }
        public bool ReviveInterruptedOnRescuerDamage { get; }

        /// <summary>Issue #37: Realistic Co-op — teammates can hurt each other (firearms + melee), Host-authoritative.</summary>
        public bool FriendlyFireEnabled { get; }
        public float FriendlyFireDamageMultiplier { get; }

        private CoopRaidConfig(CoopRaidConfigData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));

            MaxPlayers = Math.Clamp(data.maxPlayers <= 0 ? 4 : data.maxPlayers, 1, CoopLobbyState.MaxPlayers);
            int rawPort = data.defaultDirectIpPort;
            DefaultDirectIpPort = rawPort >= CoopLobbyState.MinAllowedPort && rawPort <= CoopLobbyState.MaxAllowedPort && rawPort != 7979
                ? (ushort)rawPort
                : CoopLobbyState.DefaultPort;
            SteamTransportEnabledByDefault = data.steamTransportEnabledByDefault;
            SteamAppId = data.steamAppId > 0 ? (uint)data.steamAppId : DefaultSteamAppId;
            SteamJoinTimeoutSeconds = Math.Max(3.0f, SimMath.SanitizeFinite(data.steamJoinTimeoutSeconds, DefaultSteamJoinTimeoutSeconds));
            PreferSteamWhenAvailable = data.preferSteamWhenAvailable;
            BleedoutDurationSeconds = Math.Max(3.0f, SimMath.SanitizeFinite(data.bleedoutDurationSeconds, 30.0f));
            ReviveHoldDurationSeconds = Math.Max(0.5f, SimMath.SanitizeFinite(data.reviveHoldDurationSeconds, 4.5f));
            ReviveRangeMeters = Math.Max(0.75f, SimMath.SanitizeFinite(data.reviveRangeMeters, 2.5f));
            ReviveCancelDistanceMeters = Math.Max(ReviveRangeMeters, SimMath.SanitizeFinite(data.reviveCancelDistanceMeters, 3.0f));
            ReviveRestoredHealth = Math.Max(1.0f, SimMath.SanitizeFinite(data.reviveRestoredHealth, 30.0f));
            ZombiesIgnoreDownedPlayers = data.zombiesIgnoreDownedPlayers;
            ReviveInterruptedOnRescuerDamage = data.reviveInterruptedOnRescuerDamage;
            FriendlyFireEnabled = data.friendlyFireEnabled;
            FriendlyFireDamageMultiplier = Math.Clamp(SimMath.SanitizeFinite(data.friendlyFireDamageMultiplier, 1.0f), 0f, 2.0f);
        }

        public static CoopRaidConfig FromData(CoopRaidConfigData data) => new CoopRaidConfig(data);
        public static CoopRaidConfig Default() => new CoopRaidConfig(new CoopRaidConfigData());

        public static bool TryFromJson(string json, out CoopRaidConfig config, out string error)
        {
            config = null;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(json))
            {
                error = "coop_raid.json is empty.";
                return false;
            }

            if (!SimpleJsonCodec.TryParseObject(json, out Dictionary<string, object> root, out string parseError))
            {
                error = parseError;
                return false;
            }

            var data = new CoopRaidConfigData();
            if (SimpleJsonCodec.TryGetInt(root, "maxPlayers", out int maxP)) data.maxPlayers = maxP;
            if (SimpleJsonCodec.TryGetInt(root, "defaultDirectIpPort", out int port)) data.defaultDirectIpPort = port;
            if (SimpleJsonCodec.TryGetBool(root, "steamTransportEnabledByDefault", out bool steamDef)) data.steamTransportEnabledByDefault = steamDef;
            if (SimpleJsonCodec.TryGetInt(root, "steamAppId", out int appId)) data.steamAppId = appId;
            if (SimpleJsonCodec.TryGetFloat(root, "steamJoinTimeoutSeconds", out float joinTimeout)) data.steamJoinTimeoutSeconds = joinTimeout;
            if (SimpleJsonCodec.TryGetBool(root, "preferSteamWhenAvailable", out bool preferSteam)) data.preferSteamWhenAvailable = preferSteam;
            if (SimpleJsonCodec.TryGetFloat(root, "bleedoutDurationSeconds", out float bleed)) data.bleedoutDurationSeconds = bleed;
            if (SimpleJsonCodec.TryGetFloat(root, "reviveHoldDurationSeconds", out float hold)) data.reviveHoldDurationSeconds = hold;
            if (SimpleJsonCodec.TryGetFloat(root, "reviveRangeMeters", out float range)) data.reviveRangeMeters = range;
            if (SimpleJsonCodec.TryGetFloat(root, "reviveCancelDistanceMeters", out float cancelDist)) data.reviveCancelDistanceMeters = cancelDist;
            if (SimpleJsonCodec.TryGetFloat(root, "reviveRestoredHealth", out float revHp)) data.reviveRestoredHealth = revHp;
            if (SimpleJsonCodec.TryGetBool(root, "zombiesIgnoreDownedPlayers", out bool ignoreDowned)) data.zombiesIgnoreDownedPlayers = ignoreDowned;
            if (SimpleJsonCodec.TryGetBool(root, "reviveInterruptedOnRescuerDamage", out bool interr)) data.reviveInterruptedOnRescuerDamage = interr;
            if (SimpleJsonCodec.TryGetBool(root, "friendlyFireEnabled", out bool ff)) data.friendlyFireEnabled = ff;
            if (SimpleJsonCodec.TryGetFloat(root, "friendlyFireDamageMultiplier", out float ffMul)) data.friendlyFireDamageMultiplier = ffMul;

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
    }

    /// <summary>
    /// Issue #37: Deterministic Co-op friendly-fire hit geometry (pure math, zero UnityEngine).
    /// Players are vertical cylinders standing on their validated foot position, so the Host can resolve
    /// teammate hits without enabling physics colliders on remote avatars (no movement snagging).
    /// </summary>
    public static class CoopFriendlyFireRules
    {
        public const float PlayerHitboxRadius = 0.36f;
        public const float PlayerHitboxHeight = 1.80f;
        public const float MeleeCloseRangeMeters = 0.8f;
        public const float MeleeMinFacingDot = 0.25f;

        public static bool TryIntersectRayWithPlayer(
            SimVector3 origin,
            SimVector3 direction,
            float maxDistance,
            SimVector3 footPosition,
            out float distance)
        {
            return TryIntersectRayWithVerticalCylinder(
                origin,
                direction,
                maxDistance,
                footPosition,
                PlayerHitboxRadius,
                PlayerHitboxHeight,
                out distance);
        }

        public static bool TryIntersectRayWithVerticalCylinder(
            SimVector3 origin,
            SimVector3 direction,
            float maxDistance,
            SimVector3 footPosition,
            float radius,
            float height,
            out float distance)
        {
            distance = float.PositiveInfinity;
            double dx = direction.X;
            double dy = direction.Y;
            double dz = direction.Z;
            double len = Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
            if (!(len > 1e-6) || double.IsNaN(len) || double.IsInfinity(len) ||
                float.IsNaN(maxDistance) || maxDistance <= 0f || radius <= 0f || height <= 0f)
            {
                return false;
            }

            dx /= len;
            dy /= len;
            dz /= len;

            double ox = origin.X - footPosition.X;
            double oz = origin.Z - footPosition.Z;
            double oy = origin.Y;
            double y0 = footPosition.Y;
            double y1 = footPosition.Y + height;

            // Horizontal (XZ) circle interval
            double tEnter;
            double tExit;
            double a = (dx * dx) + (dz * dz);
            double c = (ox * ox) + (oz * oz) - ((double)radius * radius);
            if (a < 1e-9)
            {
                if (c > 0.0)
                {
                    return false;
                }

                tEnter = double.NegativeInfinity;
                tExit = double.PositiveInfinity;
            }
            else
            {
                double b = 2.0 * ((ox * dx) + (oz * dz));
                double disc = (b * b) - (4.0 * a * c);
                if (disc < 0.0)
                {
                    return false;
                }

                double sq = Math.Sqrt(disc);
                tEnter = (-b - sq) / (2.0 * a);
                tExit = (-b + sq) / (2.0 * a);
            }

            // Vertical slab interval
            double tyEnter;
            double tyExit;
            if (Math.Abs(dy) < 1e-9)
            {
                if (oy < y0 || oy > y1)
                {
                    return false;
                }

                tyEnter = double.NegativeInfinity;
                tyExit = double.PositiveInfinity;
            }
            else
            {
                double ta = (y0 - oy) / dy;
                double tb = (y1 - oy) / dy;
                tyEnter = Math.Min(ta, tb);
                tyExit = Math.Max(ta, tb);
            }

            double enter = Math.Max(0.0, Math.Max(tEnter, tyEnter));
            double exit = Math.Min(tExit, tyExit);
            if (enter > exit || enter > maxDistance)
            {
                return false;
            }

            distance = (float)enter;
            return true;
        }

        /// <summary>Same front-arc rule as the local melee swing (close range always hits, otherwise facing dot ≥ minFacingDot).</summary>
        public static bool IsInsideMeleeArc(
            SimVector3 attackerPosition,
            SimVector3 forward,
            float rangeMeters,
            SimVector3 targetFootPosition,
            out float flatDistance,
            float minFacingDot = MeleeMinFacingDot)
        {
            flatDistance = SimVector3.DistanceXZ(attackerPosition, targetFootPosition);
            if (float.IsNaN(rangeMeters) || rangeMeters <= 0f || flatDistance > rangeMeters)
            {
                return false;
            }

            if (flatDistance < MeleeCloseRangeMeters)
            {
                return true;
            }

            double fx = forward.X;
            double fz = forward.Z;
            double fl = Math.Sqrt((fx * fx) + (fz * fz));
            if (fl < 1e-6)
            {
                return false;
            }

            float effectiveMinDot = SimMath.ClampFinite(minFacingDot, -0.2f, 0.95f, MeleeMinFacingDot);
            double tx = (targetFootPosition.X - attackerPosition.X) / flatDistance;
            double tz = (targetFootPosition.Z - attackerPosition.Z) / flatDistance;
            return ((fx / fl) * tx) + ((fz / fl) * tz) >= effectiveMinDot;
        }
    }

    public readonly struct CoopDamageResult
    {
        public bool Applied { get; }
        public float DamageApplied { get; }
        public PlayerLifeState LifeStateAfter { get; }
        public bool TransitionedToDowned { get; }
        public bool TransitionedToDead { get; }
        public bool TriggeredSquadWipe { get; }
        public bool InterruptedActiveRevive { get; }

        public CoopDamageResult(
            bool applied,
            float damageApplied,
            PlayerLifeState lifeStateAfter,
            bool transitionedToDowned,
            bool transitionedToDead,
            bool triggeredSquadWipe,
            bool interruptedActiveRevive)
        {
            Applied = applied;
            DamageApplied = damageApplied;
            LifeStateAfter = lifeStateAfter;
            TransitionedToDowned = transitionedToDowned;
            TransitionedToDead = transitionedToDead;
            TriggeredSquadWipe = triggeredSquadWipe;
            InterruptedActiveRevive = interruptedActiveRevive;
        }
    }

    public enum CoopReviveStepStatus
    {
        Failed = 0,
        InProgress = 1,
        Completed = 2,
        CancelledDistance = 3
    }

    public readonly struct CoopReviveStepResult
    {
        public CoopReviveStepStatus Status { get; }
        public float Progress01 { get; }
        public string ReasonCode { get; }
        public bool Succeeded => Status == CoopReviveStepStatus.InProgress || Status == CoopReviveStepStatus.Completed;
        public bool Completed => Status == CoopReviveStepStatus.Completed;

        public CoopReviveStepResult(CoopReviveStepStatus status, float progress01, string reasonCode)
        {
            Status = status;
            Progress01 = Math.Clamp(progress01, 0f, 1f);
            ReasonCode = reasonCode ?? string.Empty;
        }
    }

    public readonly struct CoopRaidTickResult
    {
        public int NewlyExpiredToDeadCount { get; }
        public bool TriggeredSquadWipe { get; }
        public bool AllMembersFinished { get; }

        public CoopRaidTickResult(int newlyExpiredToDeadCount, bool triggeredSquadWipe, bool allMembersFinished)
        {
            NewlyExpiredToDeadCount = newlyExpiredToDeadCount;
            TriggeredSquadWipe = triggeredSquadWipe;
            AllMembersFinished = allMembersFinished;
        }
    }

    public readonly struct CoopRemoteSurvivalTickResult
    {
        public int NewlyZombifiedCount { get; }
        public int NewlyBleedDownedOrDeadCount { get; }
        public bool TriggeredSquadWipe { get; }
        public bool AllMembersFinished { get; }

        public CoopRemoteSurvivalTickResult(
            int newlyZombifiedCount,
            int newlyBleedDownedOrDeadCount,
            bool triggeredSquadWipe,
            bool allMembersFinished)
        {
            NewlyZombifiedCount = newlyZombifiedCount;
            NewlyBleedDownedOrDeadCount = newlyBleedDownedOrDeadCount;
            TriggeredSquadWipe = triggeredSquadWipe;
            AllMembersFinished = allMembersFinished;
        }
    }

    public readonly struct CoopParticipantReloadStageEvent
    {
        public ulong ClientId { get; }
        public WeaponReloadFoleyStage Stage { get; }
        public int VariantIndex { get; }
        public int AmmoInMagAfter { get; }
        public int AmmoReserveAfter { get; }

        public CoopParticipantReloadStageEvent(
            ulong clientId,
            WeaponReloadFoleyStage stage,
            int variantIndex,
            int ammoInMagAfter,
            int ammoReserveAfter)
        {
            ClientId = clientId;
            Stage = stage;
            VariantIndex = variantIndex;
            AmmoInMagAfter = ammoInMagAfter;
            AmmoReserveAfter = ammoReserveAfter;
        }
    }

    /// <summary>
    /// Host-authoritative state container for a single Co-op participant (up to 4 slots).
    /// </summary>
    public sealed class CoopRaidParticipantState
    {
        public const ulong NoReviverClientId = ulong.MaxValue;

        public ulong ClientId { get; }
        public string DisplayName { get; set; }
        public float Health { get; internal set; }
        public float MaxHealth { get; internal set; }
        public float LegStamina { get; internal set; }
        public float ArmStamina { get; internal set; }
        public float MaxLegStamina { get; internal set; } = 100f;
        public float MaxArmStamina { get; internal set; } = 100f;
        public float ArmStaminaRegenDelayRemaining { get; internal set; }
        public float LegStaminaRegenDelayRemaining { get; internal set; }
        public float JumpCooldownRemaining { get; internal set; }

        /// <summary>Issue #38: Host-simulated sprint state of a remote Client (drives leg-stamina drain).</summary>
        public bool IsSprinting { get; internal set; }

        /// <summary>Issue #38: True once the Client has reported locomotion intent; Host then owns its LegStamina.</summary>
        public bool HasReportedLocomotionIntent { get; internal set; }

        public bool ReportedSprintRequested { get; internal set; }
        public bool ReportedIsGrounded { get; internal set; } = true;
        public float LocomotionIntentAgeSeconds { get; internal set; }
        public PlayerLifeState LifeState { get; internal set; }
        public float BleedoutRemainingSeconds { get; internal set; }
        public ulong ActiveReviverClientId { get; internal set; } = NoReviverClientId;
        public float ReviveProgress01 { get; internal set; }

        public byte EquippedWeaponIndex { get; internal set; }
        public string ActiveMeleeWeaponId { get; internal set; }
        public string ActiveFirearmWeaponId { get; internal set; }
        public WeaponAttachmentFlags ActiveAttachments { get; internal set; }
        public WeaponFireMode ActiveFireMode { get; internal set; }
        public double NextAllowedAttackTimeSeconds { get; internal set; }
        public int BurstShotsRemaining { get; internal set; }
        public int AmmoInMag { get; internal set; }
        public int AmmoReserve { get; internal set; }
        public bool IsReloading { get; internal set; }
        public bool IsShotgunShellReload { get; internal set; }
        public ShotgunReloadPhase ActiveShotgunReloadPhase { get; internal set; }
        public float ReloadTotalDurationSeconds { get; internal set; }
        public float ReloadRemainingSeconds { get; internal set; }
        public float ReloadProgress01 => IsReloading && ReloadTotalDurationSeconds > 0.0001f
            ? Math.Clamp(1f - (ReloadRemainingSeconds / ReloadTotalDurationSeconds), 0f, 1f)
            : 0f;
        public float ShotgunPhaseDurationSeconds { get; internal set; }
        public float ShotgunPhaseRemainingSeconds { get; internal set; }
        public float ShotgunReloadScale { get; internal set; } = 1.0f;
        public int ShotgunShellsInsertedThisReload { get; internal set; }
        internal bool ReloadMagOutEmitted { get; set; }
        internal bool ReloadMagInEmitted { get; set; }
        internal bool ReloadBoltRackEmitted { get; set; }
        internal int ReloadStageVariantCounter { get; set; }

        public bool IsUsingItem { get; internal set; }
        public string UsingItemId { get; internal set; } = string.Empty;
        public float UseDurationSeconds { get; internal set; }
        public float UseRemainingSeconds { get; internal set; }
        public float UseProgress01 => IsUsingItem && UseDurationSeconds > 0.0001f
            ? Math.Clamp(1f - (UseRemainingSeconds / UseDurationSeconds), 0f, 1f)
            : 0f;

        public int Kills { get; internal set; }

        public PlayerSurvivalState Survival { get; }
        public InfectionState Infection { get; }
        public PlayerProgressionModifiers ProgressionModifiers { get; internal set; } = PlayerProgressionModifiers.Identity;
        public int BaseMaxHealth { get; internal set; } = 100;
        public ActiveRaidLoadout Loadout { get; internal set; }
        public RaidExtractionState ExtractionState { get; internal set; }
        public CoopPlayerRaidOutcome Outcome { get; internal set; }

        public void ApplyProgressionModifiers(PlayerProgressionModifiers modifiers)
        {
            PlayerProgressionModifiers oldMods = ProgressionModifiers ?? PlayerProgressionModifiers.Identity;
            PlayerProgressionModifiers newMods = modifiers ?? PlayerProgressionModifiers.Identity;
            int oldBonus = oldMods.MaxHpBonus;
            int newBonus = newMods.MaxHpBonus;
            ProgressionModifiers = newMods;
            Survival?.ApplyProgressionModifiers(newMods);
            Infection?.ApplyProgressionModifiers(newMods);

            if (newBonus != oldBonus)
            {
                float oldMax = MaxHealth;
                float newMax = Math.Max(1f, BaseMaxHealth + newBonus);
                bool wasFull = Health >= oldMax - 0.01f;
                MaxHealth = newMax;
                if (LifeState == PlayerLifeState.Alive)
                {
                    if (wasFull)
                    {
                        Health = newMax;
                    }
                    else if (newMax > oldMax)
                    {
                        Health = Math.Min(newMax, Health + (newMax - oldMax));
                    }
                    else
                    {
                        Health = Math.Min(newMax, Health);
                    }
                }
            }
        }

        public bool IsExtracting => ExtractionState != null && ExtractionState.IsExtracting;
        public bool IsExtractingLoud => IsExtracting && ExtractionState.ActiveZone != null && ExtractionState.ActiveZone.EmitsAlarmNoise;
        public float ExtractionProgress01 => ExtractionState != null ? ExtractionState.ExtractionProgress01 : 0f;
        public float ExtractionRemainingSeconds => ExtractionState != null ? (float)ExtractionState.ExtractionRemainingSeconds : 0f;
        public string ExtractionZoneLabel => IsExtracting && ExtractionState.ActiveZone != null ? ExtractionState.ActiveZone.DisplayName : string.Empty;

        public void ConfigureExtraction(ExtractionConfig config)
        {
            if (config == null)
            {
                return;
            }

            ExtractionState = new RaidExtractionState(config);
        }

        public float PosX { get; internal set; }
        public float PosY { get; internal set; }
        public float PosZ { get; internal set; }
        public SimVector3 Position => new SimVector3(PosX, PosY, PosZ);

        public bool CanMoveAndAct => LifeState == PlayerLifeState.Alive;
        public bool IsFinished => LifeState == PlayerLifeState.Dead || LifeState == PlayerLifeState.Extracted;
        public bool HasActiveReviver => ActiveReviverClientId != NoReviverClientId;

        internal CoopRaidParticipantState(
            ulong clientId,
            string displayName,
            ActiveRaidLoadout loadout,
            SurvivalConfig survivalConfig,
            InfectionConfig infectionConfig,
            float maxHealth,
            float maxLegStamina,
            float maxArmStamina,
            int ammoInMag,
            int ammoReserve,
            SimVector3 initialPosition)
        {
            ClientId = clientId;
            DisplayName = CoopJoinRequest.SanitizeName(displayName);
            Loadout = loadout ?? new ActiveRaidLoadout("melee_crowbar", "gun_pistol_9mm", 2);
            Survival = new PlayerSurvivalState(survivalConfig ?? SurvivalConfig.Default());
            Infection = new InfectionState(infectionConfig ?? InfectionConfig.Default());

            MaxHealth = Math.Max(1f, SimMath.SanitizeFinite(maxHealth, 100f));
            BaseMaxHealth = Math.Max(1, (int)Math.Round(MaxHealth, MidpointRounding.AwayFromZero));
            Health = MaxHealth;
            MaxLegStamina = Math.Max(1f, SimMath.SanitizeFinite(maxLegStamina, 100f));
            MaxArmStamina = Math.Max(1f, SimMath.SanitizeFinite(maxArmStamina, 100f));
            LegStamina = MaxLegStamina;
            ArmStamina = MaxArmStamina;
            ArmStaminaRegenDelayRemaining = 0f;
            LegStaminaRegenDelayRemaining = 0f;
            JumpCooldownRemaining = 0f;
            LifeState = PlayerLifeState.Alive;
            BleedoutRemainingSeconds = 0f;
            ActiveReviverClientId = NoReviverClientId;
            ReviveProgress01 = 0f;

            EquippedWeaponIndex = (byte)(Loadout.HasMeleeWeapon ? 0 : (Loadout.HasFirearm ? 1 : 0));
            ActiveMeleeWeaponId = Loadout.MeleeWeaponId ?? string.Empty;
            ActiveFirearmWeaponId = Loadout.FirearmWeaponId ?? string.Empty;
            ActiveAttachments = Loadout.FirearmAttachments;
            AmmoInMag = Math.Max(0, ammoInMag);
            AmmoReserve = Math.Max(0, ammoReserve);
            Outcome = CoopPlayerRaidOutcome.InRaid;

            PosX = SimMath.SanitizeFinite(initialPosition.X, 0f);
            PosY = SimMath.SanitizeFinite(initialPosition.Y, 0f);
            PosZ = SimMath.SanitizeFinite(initialPosition.Z, 0f);
        }
    }

    /// <summary>
    /// Host-authoritative 1-4 slot Co-op raid simulation managing per-client health, weapons, survival,
    /// Downed/Bleedout, [E] Revive, Squad-Wipe, enemy target eligibility, and Hardcore outcomes.
    /// Zero UnityEngine references.
    /// </summary>
    public sealed class CoopRaidParticipantSystem
    {
        public const float ServerAttackCooldownToleranceFactor = 0.90f;

        private readonly List<CoopRaidParticipantState> _participants = new List<CoopRaidParticipantState>(CoopLobbyState.MaxPlayers);
        private readonly SurvivalConfig _survivalConfig;
        private readonly InfectionConfig _infectionConfig;
        private readonly ItemsAndLoadoutsConfig _itemsConfig;

        public CoopRaidConfig Config { get; }
        public IReadOnlyList<CoopRaidParticipantState> Participants => _participants;
        public int ParticipantCount => _participants.Count;
        public bool IsSoloSession => _participants.Count <= 1;
        public bool IsSquadWiped { get; private set; }

        public CoopRaidParticipantSystem(
            CoopRaidConfig config = null,
            SurvivalConfig survivalConfig = null,
            InfectionConfig infectionConfig = null,
            ItemsAndLoadoutsConfig itemsConfig = null)
        {
            Config = config ?? CoopRaidConfig.Default();
            _survivalConfig = survivalConfig ?? SurvivalConfig.Default();
            _infectionConfig = infectionConfig ?? InfectionConfig.Default();
            _itemsConfig = itemsConfig ?? ItemsAndLoadoutsConfig.Default();
        }

        public CoopRaidParticipantState RegisterParticipant(
            ulong clientId,
            string displayName,
            ActiveRaidLoadout loadout = null,
            float maxHealth = 100f,
            float maxLegStamina = 100f,
            float maxArmStamina = 100f,
            int ammoInMag = 0,
            int ammoReserve = 0,
            SimVector3? initialPosition = null,
            WeaponCatalogConfig weaponCatalog = null)
        {
            CoopRaidParticipantState existing = GetParticipant(clientId);
            if (existing != null)
            {
                existing.DisplayName = CoopJoinRequest.SanitizeName(displayName);
                return existing;
            }

            if (_participants.Count >= Config.MaxPlayers)
            {
                return null;
            }

            ActiveRaidLoadout effectiveLoadout = loadout ?? new ActiveRaidLoadout("melee_crowbar", "gun_pistol_9mm", 2, _itemsConfig);
            var participant = new CoopRaidParticipantState(
                clientId,
                displayName,
                effectiveLoadout,
                _survivalConfig,
                _infectionConfig,
                maxHealth,
                maxLegStamina,
                maxArmStamina,
                ammoInMag,
                ammoReserve,
                initialPosition ?? SimVector3.Zero)
            {
                ActiveFireMode = ResolveDefaultFireMode(effectiveLoadout.FirearmWeaponId, weaponCatalog),
                NextAllowedAttackTimeSeconds = 0.0,
                BurstShotsRemaining = 0
            };

            _participants.Add(participant);
            return participant;
        }

        /// <summary>
        /// BUG-052: Registers a new participant OR cleanly overwrites a lobby pre-registration (0/0 ammo, default loadout)
        /// with the authoritative client loadout, starting consumables, magazine/reserve ammo, and weapon state.
        /// </summary>
        public CoopRaidParticipantState RegisterOrUpdateParticipant(
            ulong clientId,
            string displayName,
            ActiveRaidLoadout loadout = null,
            float maxHealth = 100f,
            float maxLegStamina = 100f,
            float maxArmStamina = 100f,
            int ammoInMag = 0,
            int ammoReserve = 0,
            SimVector3? initialPosition = null,
            byte? equippedWeaponIndex = null,
            WeaponCatalogConfig weaponCatalog = null)
        {
            CoopRaidParticipantState existing = GetParticipant(clientId);
            if (existing == null)
            {
                CoopRaidParticipantState created = RegisterParticipant(
                    clientId,
                    displayName,
                    loadout,
                    maxHealth,
                    maxLegStamina,
                    maxArmStamina,
                    ammoInMag,
                    ammoReserve,
                    initialPosition,
                    weaponCatalog);
                if (created != null && equippedWeaponIndex.HasValue)
                {
                    created.EquippedWeaponIndex = equippedWeaponIndex.Value == 1 ? (byte)1 : (byte)0;
                }

                return created;
            }

            ApplyParticipantLoadoutAndAmmo(
                clientId,
                displayName,
                loadout,
                ammoInMag,
                ammoReserve,
                equippedWeaponIndex,
                maxHealth,
                maxLegStamina,
                maxArmStamina,
                initialPosition,
                weaponCatalog);
            return existing;
        }

        public bool ApplyParticipantLoadoutAndAmmo(
            ulong clientId,
            string displayName,
            ActiveRaidLoadout loadout,
            int ammoInMag,
            int ammoReserve,
            byte? equippedWeaponIndex = null,
            float? maxHealthOverride = null,
            float? legStaminaOverride = null,
            float? armStaminaOverride = null,
            SimVector3? positionOverride = null,
            WeaponCatalogConfig weaponCatalog = null)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null)
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(displayName))
            {
                p.DisplayName = CoopJoinRequest.SanitizeName(displayName);
            }

            if (loadout != null)
            {
                p.Loadout = loadout;
                p.ActiveMeleeWeaponId = loadout.MeleeWeaponId ?? string.Empty;
                p.ActiveFirearmWeaponId = loadout.FirearmWeaponId ?? string.Empty;
                p.ActiveAttachments = loadout.FirearmAttachments;
                p.ActiveFireMode = ResolveDefaultFireMode(p.ActiveFirearmWeaponId, weaponCatalog);
                p.NextAllowedAttackTimeSeconds = 0.0;
                p.BurstShotsRemaining = 0;
                p.EquippedWeaponIndex = equippedWeaponIndex.HasValue
                    ? (equippedWeaponIndex.Value == 1 ? (byte)1 : (byte)0)
                    : (byte)(loadout.HasFirearm ? 1 : 0);
            }
            else if (equippedWeaponIndex.HasValue)
            {
                p.EquippedWeaponIndex = equippedWeaponIndex.Value == 1 ? (byte)1 : (byte)0;
            }

            p.AmmoInMag = Math.Max(0, ammoInMag);
            p.AmmoReserve = Math.Max(0, ammoReserve);

            if (maxHealthOverride.HasValue && p.LifeState == PlayerLifeState.Alive)
            {
                float oldMax = p.MaxHealth;
                float newMax = Math.Max(1f, SimMath.SanitizeFinite(maxHealthOverride.Value, oldMax));
                bool wasFull = p.Health >= oldMax - 0.01f;
                p.MaxHealth = newMax;
                p.BaseMaxHealth = Math.Max(1, (int)Math.Round(newMax, MidpointRounding.AwayFromZero) - p.ProgressionModifiers.MaxHpBonus);
                p.Health = wasFull ? newMax : Math.Min(p.Health, newMax);
            }

            if (legStaminaOverride.HasValue)
            {
                p.LegStamina = Math.Max(0f, SimMath.SanitizeFinite(legStaminaOverride.Value, p.LegStamina));
            }

            if (armStaminaOverride.HasValue)
            {
                p.ArmStamina = Math.Max(0f, SimMath.SanitizeFinite(armStaminaOverride.Value, p.ArmStamina));
            }

            if (positionOverride.HasValue && p.LifeState == PlayerLifeState.Alive)
            {
                SimVector3 pos = positionOverride.Value;
                if (SimMath.IsFinite(pos.X) && SimMath.IsFinite(pos.Y) && SimMath.IsFinite(pos.Z))
                {
                    p.PosX = pos.X;
                    p.PosY = pos.Y;
                    p.PosZ = pos.Z;
                }
            }

            return true;
        }

        /// <summary>
        /// BUG-053: Authoritative host-side consumable validation & application for remote Co-op clients
        /// (Bandage, Medkit, Antidote, Food, Water). Never consumes an item unless it can have an effect.
        /// </summary>
        public bool TryUseConsumableItem(ulong clientId, string itemId, out string feedbackDe)
        {
            feedbackDe = string.Empty;
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (!TryValidateConsumableItem(p, itemId, out ItemDefinition def, out feedbackDe))
            {
                return false;
            }

            if (def.CuresInfection)
            {
                if (!p.Loadout.TryConsumeItemFromAnyContainer(def.Id, 1))
                {
                    feedbackDe = $"Kein {def.DisplayName} im Inventar.";
                    return false;
                }

                p.Infection.ForceCureFromExternalConsumption();
                int antidoteHealed = 0;
                PlayerProgressionModifiers cureMods = p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity;
                if (cureMods.AntidoteHealHp > 0 && p.LifeState == PlayerLifeState.Alive)
                {
                    int effectiveAntidoteHeal = Math.Max(
                        1,
                        (int)Math.Round(cureMods.AntidoteHealHp * cureMods.HealAmountMultiplier, MidpointRounding.AwayFromZero));
                    float hpBefore = p.Health;
                    HealParticipant(clientId, effectiveAntidoteHeal);
                    antidoteHealed = (int)Math.Round(p.Health - hpBefore, MidpointRounding.AwayFromZero);
                }

                feedbackDe = antidoteHealed > 0
                    ? $"Gegenmittel injiziert — Infektion geheilt (+{antidoteHealed} HP)!"
                    : "Gegenmittel injiziert — Infektion geheilt!";
                return true;
            }

            PlayerProgressionModifiers mods = p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity;
            bool effectiveStopsBleeding = def.StopsBleeding || (mods.MedkitCuresBleeding && def.Category == ItemCategory.Medical && def.HealHp > 0);

            if (!p.Loadout.TryConsumeItemFromAnyContainer(def.Id, 1))
            {
                feedbackDe = $"Kein {def.DisplayName} im Inventar.";
                return false;
            }

            bool stoppedBleed = effectiveStopsBleeding && p.Survival != null && p.Survival.StopBleeding();
            float restoreMul = mods.ConsumableRestoreMultiplier;
            float hungerRestored = def.RestoreHunger > 0f ? def.RestoreHunger * restoreMul : 0f;
            float thirstRestored = def.RestoreThirst > 0f ? def.RestoreThirst * restoreMul : 0f;
            if (hungerRestored > 0f && p.Survival != null)
            {
                p.Survival.RestoreHunger(hungerRestored);
            }

            if (thirstRestored > 0f && p.Survival != null)
            {
                p.Survival.RestoreThirst(thirstRestored);
            }

            int healed = 0;
            if (def.HealHp > 0)
            {
                int effectiveHeal = mods.HealAmountMultiplier > 1.001f
                    ? Math.Max(1, (int)Math.Round(def.HealHp * mods.HealAmountMultiplier, MidpointRounding.AwayFromZero))
                    : def.HealHp;
                float hpBefore = p.Health;
                HealParticipant(clientId, effectiveHeal);
                healed = (int)Math.Round(p.Health - hpBefore, MidpointRounding.AwayFromZero);
            }

            if (stoppedBleed && healed > 0)
            {
                feedbackDe = $"{def.DisplayName} angelegt — Blutung gestoppt (+{healed} HP).";
            }
            else if (stoppedBleed)
            {
                feedbackDe = $"{def.DisplayName} angelegt — Blutung gestoppt.";
            }
            else if (healed > 0)
            {
                feedbackDe = $"{def.DisplayName} genutzt (+{healed} HP).";
            }
            else if (hungerRestored > 0f)
            {
                feedbackDe = $"{def.DisplayName} gegessen (+{hungerRestored:0} Hunger).";
            }
            else if (thirstRestored > 0f)
            {
                feedbackDe = $"{def.DisplayName} getrunken (+{thirstRestored:0} Durst).";
            }
            else
            {
                feedbackDe = $"{def.DisplayName} verwendet.";
            }

            return true;
        }

        public bool TryStartTimedConsumableItem(ulong clientId, string itemId, out string feedbackDe)
        {
            feedbackDe = string.Empty;
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p != null && p.IsUsingItem)
            {
                feedbackDe = "Anwendung läuft bereits...";
                return false;
            }

            if (!TryValidateConsumableItem(p, itemId, out ItemDefinition def, out feedbackDe))
            {
                return false;
            }

            PlayerProgressionModifiers mods = p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity;
            float effectiveDuration = def.UseDurationSeconds * mods.ItemUseDurationMultiplier;
            if (effectiveDuration <= 0.001f)
            {
                return TryUseConsumableItem(clientId, def.Id, out feedbackDe);
            }

            ClearParticipantReloadState(p);
            p.IsUsingItem = true;
            p.UsingItemId = def.Id;
            p.UseDurationSeconds = effectiveDuration;
            p.UseRemainingSeconds = effectiveDuration;
            feedbackDe = $"{def.DisplayName} wird angewendet...";
            return true;
        }

        public bool CancelActiveItemUse(ulong clientId)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || !p.IsUsingItem)
            {
                return false;
            }

            ClearParticipantItemUseState(p);
            return true;
        }

        public int TickParticipantItemUses(double deltaSeconds, List<string> completedFeedbackOut = null)
        {
            completedFeedbackOut?.Clear();
            double safeDt = SimMath.SanitizeDelta(deltaSeconds);
            if (safeDt <= 0.0)
            {
                return 0;
            }

            float dt = (float)safeDt;
            int completed = 0;
            for (int i = 0; i < _participants.Count; i++)
            {
                CoopRaidParticipantState p = _participants[i];
                if (p == null || !p.IsUsingItem)
                {
                    continue;
                }

                if (!p.CanMoveAndAct)
                {
                    ClearParticipantItemUseState(p);
                    continue;
                }

                p.UseRemainingSeconds = Math.Max(0f, p.UseRemainingSeconds - dt);
                if (p.UseRemainingSeconds <= 0f)
                {
                    string itemId = p.UsingItemId;
                    ClearParticipantItemUseState(p);
                    if (TryUseConsumableItem(p.ClientId, itemId, out string fb))
                    {
                        completed++;
                        completedFeedbackOut?.Add(fb);
                    }
                }
            }

            return completed;
        }

        private bool TryValidateConsumableItem(
            CoopRaidParticipantState p,
            string itemId,
            out ItemDefinition def,
            out string feedbackDe)
        {
            def = null;
            feedbackDe = string.Empty;

            if (p == null || !p.CanMoveAndAct || p.Loadout == null)
            {
                feedbackDe = "Aktion nicht möglich.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(itemId) || !_itemsConfig.TryGetItem(itemId.Trim(), out def) || !def.IsUsableInRaid)
            {
                feedbackDe = "Gegenstand ist im Raid nicht direkt benutzbar.";
                return false;
            }

            if (p.Loadout.GetTotalCount(def.Id) <= 0)
            {
                feedbackDe = $"Kein {def.DisplayName} im Inventar.";
                return false;
            }

            if (def.CuresInfection)
            {
                if (p.Infection == null || !p.Infection.IsInfected)
                {
                    feedbackDe = "Keine aktive Infektion vorhanden.";
                    return false;
                }

                return true;
            }

            PlayerProgressionModifiers mods = p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity;
            bool isBleeding = p.Survival != null && p.Survival.IsBleeding;
            bool effectiveStopsBleeding = def.StopsBleeding || (mods.MedkitCuresBleeding && def.Category == ItemCategory.Medical && def.HealHp > 0);
            bool canHeal = def.HealHp > 0 && p.Health < p.MaxHealth - 0.01f;
            bool canEat = def.RestoreHunger > 0f && p.Survival != null && p.Survival.Hunger < p.Survival.Config.MaxHunger - 0.5f;
            bool canDrink = def.RestoreThirst > 0f && p.Survival != null && p.Survival.Thirst < p.Survival.Config.MaxThirst - 0.5f;
            bool useful = (effectiveStopsBleeding && isBleeding) || canHeal || canEat || canDrink;

            if (!useful)
            {
                if (effectiveStopsBleeding && !isBleeding && def.HealHp <= 0)
                {
                    feedbackDe = "Keine aktive Blutung.";
                }
                else if (def.HealHp > 0)
                {
                    feedbackDe = "Gesundheit ist bereits am Maximum.";
                }
                else if (def.RestoreHunger > 0f)
                {
                    feedbackDe = "Du bist bereits satt.";
                }
                else if (def.RestoreThirst > 0f)
                {
                    feedbackDe = "Kein Durst vorhanden.";
                }
                else
                {
                    feedbackDe = "Aktuell nicht erforderlich.";
                }

                return false;
            }

            return true;
        }

        public CoopRaidParticipantState GetParticipant(ulong clientId)
        {
            for (int i = 0; i < _participants.Count; i++)
            {
                if (_participants[i].ClientId == clientId)
                {
                    return _participants[i];
                }
            }

            return null;
        }

        public void RecordKill(ulong clientId)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p != null)
            {
                p.Kills++;
            }
        }

        public bool TryGetParticipant(ulong clientId, out CoopRaidParticipantState participant)
        {
            participant = GetParticipant(clientId);
            return participant != null;
        }

        public bool UpdateValidatedPosition(ulong clientId, float posX, float posY, float posZ)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || p.LifeState != PlayerLifeState.Alive)
            {
                return false;
            }

            if (float.IsNaN(posX) || float.IsInfinity(posX) ||
                float.IsNaN(posY) || float.IsInfinity(posY) ||
                float.IsNaN(posZ) || float.IsInfinity(posZ))
            {
                return false;
            }

            p.PosX = posX;
            p.PosY = posY;
            p.PosZ = posZ;
            return true;
        }

        public float GetDistanceMeters(ulong clientIdA, ulong clientIdB)
        {
            CoopRaidParticipantState a = GetParticipant(clientIdA);
            CoopRaidParticipantState b = GetParticipant(clientIdB);
            if (a == null || b == null)
            {
                return float.PositiveInfinity;
            }

            return SimVector3.Distance(a.Position, b.Position);
        }

        public CoopDamageResult ApplyDamage(
            ulong clientId,
            float amount,
            bool causesBleed = false,
            bool causesInfection = false,
            double bleedRoll01 = 0.0,
            double infectionRoll01 = 0.0,
            RaidOutcome deathOutcomeIfFatal = RaidOutcome.Died,
            bool applyArmorMitigation = false)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || p.LifeState != PlayerLifeState.Alive || float.IsNaN(amount) || float.IsInfinity(amount) || amount <= 0f)
            {
                return new CoopDamageResult(false, 0f, p != null ? p.LifeState : PlayerLifeState.Dead, false, false, false, false);
            }

            PlayerProgressionModifiers mods = p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity;
            float effectiveAmount = applyArmorMitigation && mods.IncomingDamageMultiplier < 0.999f
                ? Math.Max(1f, amount * mods.IncomingDamageMultiplier)
                : amount;

            float before = p.Health;
            p.Health = Math.Max(0f, p.Health - effectiveAmount);
            float applied = Math.Max(0f, before - p.Health);

            if (causesBleed)
            {
                float bleedChance = Math.Clamp(
                    p.Survival.Config.DefaultBiteBleedChance - p.Survival.ProgressionModifiers.BiteBleedChanceReduction,
                    0f,
                    1f);
                p.Survival.ApplyBiteBleedWithRoll(bleedChance, bleedRoll01);
            }

            if (causesInfection)
            {
                float infectionChance = Math.Clamp(
                    p.Infection.Config.DefaultBiteInfectionChance - p.Infection.BiteInfectionChanceReduction,
                    0f,
                    1f);
                p.Infection.ApplyBiteWithRoll(infectionChance, infectionRoll01);
            }

            bool interrupted = false;
            if (Config.ReviveInterruptedOnRescuerDamage)
            {
                interrupted = CancelReviveForRescuer(clientId);
            }

            if (p.Health > 0.001f)
            {
                return new CoopDamageResult(true, applied, p.LifeState, false, false, false, interrupted);
            }

            p.Health = 0f;
            CancelReviveForRescuer(clientId);
            ClearParticipantReloadState(p);
            ClearParticipantItemUseState(p);

            if (IsSoloSession)
            {
                p.LifeState = PlayerLifeState.Dead;
                p.BleedoutRemainingSeconds = 0f;
                p.Outcome = MapDeathOutcome(deathOutcomeIfFatal);
                return new CoopDamageResult(true, applied, PlayerLifeState.Dead, false, true, true, interrupted);
            }

            p.LifeState = PlayerLifeState.Downed;
            p.BleedoutRemainingSeconds = Config.BleedoutDurationSeconds;
            p.ActiveReviverClientId = CoopRaidParticipantState.NoReviverClientId;
            p.ReviveProgress01 = 0f;

            bool wiped = CheckAndApplySquadWipe();
            return new CoopDamageResult(
                applied: true,
                damageApplied: applied,
                lifeStateAfter: p.LifeState,
                transitionedToDowned: p.LifeState == PlayerLifeState.Downed,
                transitionedToDead: p.LifeState == PlayerLifeState.Dead,
                triggeredSquadWipe: wiped,
                interruptedActiveRevive: interrupted);
        }

        public CoopReviveStepResult TryStartOrHoldRevive(
            ulong rescuerClientId,
            ulong targetClientId,
            double deltaSeconds)
        {
            float distance = GetDistanceMeters(rescuerClientId, targetClientId);
            return TryStartOrHoldRevive(rescuerClientId, targetClientId, deltaSeconds, distance);
        }

        public CoopReviveStepResult TryStartOrHoldRevive(
            ulong rescuerClientId,
            ulong targetClientId,
            double deltaSeconds,
            float distanceMeters)
        {
            if (rescuerClientId == targetClientId)
            {
                return new CoopReviveStepResult(CoopReviveStepStatus.Failed, 0f, "SELF_REVIVE_FORBIDDEN");
            }

            CoopRaidParticipantState rescuer = GetParticipant(rescuerClientId);
            CoopRaidParticipantState target = GetParticipant(targetClientId);
            if (rescuer == null || target == null)
            {
                return new CoopReviveStepResult(CoopReviveStepStatus.Failed, 0f, "PARTICIPANT_NOT_FOUND");
            }

            if (rescuer.LifeState != PlayerLifeState.Alive)
            {
                CancelReviveForRescuer(rescuerClientId);
                return new CoopReviveStepResult(CoopReviveStepStatus.Failed, 0f, "RESCUER_NOT_ALIVE");
            }

            if (target.LifeState != PlayerLifeState.Downed)
            {
                return new CoopReviveStepResult(CoopReviveStepStatus.Failed, 0f, "TARGET_NOT_DOWNED");
            }

            if (target.HasActiveReviver && target.ActiveReviverClientId != rescuerClientId)
            {
                return new CoopReviveStepResult(CoopReviveStepStatus.Failed, target.ReviveProgress01, "ALREADY_BEING_REVIVED");
            }

            float safeDist = float.IsNaN(distanceMeters) || float.IsInfinity(distanceMeters) ? float.PositiveInfinity : Math.Max(0f, distanceMeters);
            bool alreadyActiveByRescuer = target.ActiveReviverClientId == rescuerClientId;

            if (alreadyActiveByRescuer)
            {
                if (safeDist > Config.ReviveCancelDistanceMeters)
                {
                    target.ActiveReviverClientId = CoopRaidParticipantState.NoReviverClientId;
                    target.ReviveProgress01 = 0f;
                    return new CoopReviveStepResult(CoopReviveStepStatus.CancelledDistance, 0f, "TOO_FAR_CANCELLED");
                }
            }
            else
            {
                if (safeDist > Config.ReviveRangeMeters)
                {
                    return new CoopReviveStepResult(CoopReviveStepStatus.Failed, 0f, "OUT_OF_RANGE");
                }

                // Ensure rescuer does not hold two revives at once
                CancelReviveForOtherTargets(rescuerClientId, targetClientId);
                target.ActiveReviverClientId = rescuerClientId;
            }

            double safeDt = SimMath.SanitizeDelta(deltaSeconds);
            if (safeDt > 0.0)
            {
                target.ReviveProgress01 = Math.Clamp(
                    target.ReviveProgress01 + (float)(safeDt / Config.ReviveHoldDurationSeconds),
                    0f,
                    1f);
            }

            if (target.ReviveProgress01 >= 0.9999f)
            {
                target.LifeState = PlayerLifeState.Alive;
                target.Health = Math.Min(target.MaxHealth, Config.ReviveRestoredHealth);
                target.BleedoutRemainingSeconds = 0f;
                target.ActiveReviverClientId = CoopRaidParticipantState.NoReviverClientId;
                target.ReviveProgress01 = 0f;
                return new CoopReviveStepResult(CoopReviveStepStatus.Completed, 1f, "REVIVE_COMPLETED");
            }

            return new CoopReviveStepResult(CoopReviveStepStatus.InProgress, target.ReviveProgress01, "REVIVING");
        }

        public bool CancelReviveForRescuer(ulong rescuerClientId)
        {
            bool cancelled = false;
            for (int i = 0; i < _participants.Count; i++)
            {
                CoopRaidParticipantState p = _participants[i];
                if (p.ActiveReviverClientId == rescuerClientId)
                {
                    p.ActiveReviverClientId = CoopRaidParticipantState.NoReviverClientId;
                    p.ReviveProgress01 = 0f;
                    cancelled = true;
                }
            }

            return cancelled;
        }

        /// <summary>
        /// Issue #23: Authoritatively consumes combat/arm stamina on a Co-op participant and sets the
        /// regeneration delay timer so ArmStamina recovers deterministically on subsequent Tick() calls.
        /// </summary>
        public bool ConsumeArmStamina(ulong clientId, float amount, float regenDelaySeconds = 0.65f)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || p.LifeState != PlayerLifeState.Alive || float.IsNaN(amount) || float.IsInfinity(amount) || amount <= 0f)
            {
                return false;
            }

            if (p.ArmStamina < amount)
            {
                return false;
            }

            p.ArmStamina = Math.Max(0f, p.ArmStamina - amount);
            float delayMul = (p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity).ArmStaminaRegenDelayMultiplier;
            p.ArmStaminaRegenDelayRemaining = Math.Max(0f, SimMath.SanitizeFinite(regenDelaySeconds, 0.65f)) * delayMul;
            return true;
        }

        public void NotifyMeleeKill(ulong clientId)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || p.LifeState != PlayerLifeState.Alive)
            {
                return;
            }

            float refund = (p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity).MeleeKillArmStaminaRefund;
            if (refund > 0f)
            {
                p.ArmStamina = Math.Min(p.MaxArmStamina, p.ArmStamina + refund);
            }
        }

        public void DrainArmStaminaWithResistance(ulong clientId, float amount, float regenDelaySeconds = 0.65f)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || p.LifeState != PlayerLifeState.Alive || float.IsNaN(amount) || float.IsInfinity(amount) || amount <= 0f)
            {
                return;
            }

            PlayerProgressionModifiers mods = p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity;
            float effectiveAmount = amount * mods.BruiserStaminaDrainMultiplier;
            p.ArmStamina = Math.Max(0f, p.ArmStamina - effectiveAmount);
            p.ArmStaminaRegenDelayRemaining = Math.Max(0f, SimMath.SanitizeFinite(regenDelaySeconds, 0.65f)) * mods.ArmStaminaRegenDelayMultiplier;
        }

        public WeaponStatsSnapshot GetWeaponStatsSnapshot(ulong clientId, ActiveWeaponSlot slot, WeaponCatalogConfig weaponCatalog = null)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            if (p == null)
            {
                return catalog.BuildWeaponStatsSnapshot(
                    slot == ActiveWeaponSlot.Firearm ? "gun_pistol_9mm" : "melee_crowbar",
                    WeaponAttachmentFlags.None,
                    PlayerProgressionModifiers.Identity);
            }

            string weaponId = slot == ActiveWeaponSlot.Firearm ? p.ActiveFirearmWeaponId : p.ActiveMeleeWeaponId;
            WeaponAttachmentFlags atts = slot == ActiveWeaponSlot.Firearm ? p.ActiveAttachments : WeaponAttachmentFlags.None;
            return catalog.BuildWeaponStatsSnapshot(weaponId, atts, p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity);
        }

        /// <summary>
        /// Issue #37: Finds the closest living teammate (never the attacker itself) whose hitbox is crossed by a shot ray.
        /// </summary>
        public bool TryFindFriendlyFireRayTarget(
            ulong attackerClientId,
            SimVector3 origin,
            SimVector3 direction,
            float maxDistance,
            out ulong targetClientId,
            out float distance)
        {
            targetClientId = CoopRaidParticipantState.NoReviverClientId;
            distance = float.PositiveInfinity;
            if (!Config.FriendlyFireEnabled || IsSoloSession)
            {
                return false;
            }

            for (int i = 0; i < _participants.Count; i++)
            {
                CoopRaidParticipantState p = _participants[i];
                if (p == null || p.ClientId == attackerClientId || p.LifeState != PlayerLifeState.Alive)
                {
                    continue;
                }

                if (CoopFriendlyFireRules.TryIntersectRayWithPlayer(origin, direction, maxDistance, p.Position, out float d) &&
                    d < distance)
                {
                    distance = d;
                    targetClientId = p.ClientId;
                }
            }

            return targetClientId != CoopRaidParticipantState.NoReviverClientId;
        }

        /// <summary>Issue #37: Finds the closest living teammate inside the attacker's melee arc (never the attacker).</summary>
        public bool TryFindFriendlyFireMeleeTarget(
            ulong attackerClientId,
            SimVector3 attackerPosition,
            SimVector3 forward,
            float rangeMeters,
            out ulong targetClientId,
            out float flatDistance)
        {
            targetClientId = CoopRaidParticipantState.NoReviverClientId;
            flatDistance = float.PositiveInfinity;
            if (!Config.FriendlyFireEnabled || IsSoloSession)
            {
                return false;
            }

            for (int i = 0; i < _participants.Count; i++)
            {
                CoopRaidParticipantState p = _participants[i];
                if (p == null || p.ClientId == attackerClientId || p.LifeState != PlayerLifeState.Alive)
                {
                    continue;
                }

                if (CoopFriendlyFireRules.IsInsideMeleeArc(attackerPosition, forward, rangeMeters, p.Position, out float d) &&
                    d < flatDistance)
                {
                    flatDistance = d;
                    targetClientId = p.ClientId;
                }
            }

            return targetClientId != CoopRaidParticipantState.NoReviverClientId;
        }

        /// <summary>
        /// Issue #37: Host-authoritative friendly-fire damage (single writer). Rejects self-damage, dead/downed attackers,
        /// disabled friendly fire and Solo sessions; otherwise uses the regular <see cref="ApplyDamage"/> path so
        /// bleeding, Downed/Bleedout and Squad-Wipe transitions are identical to enemy hits. Never infects.
        /// </summary>
        public CoopDamageResult ApplyFriendlyFireDamage(
            ulong attackerClientId,
            ulong targetClientId,
            float baseDamage,
            bool causesBleed = false,
            double bleedRoll01 = 0.0)
        {
            CoopRaidParticipantState target = GetParticipant(targetClientId);
            PlayerLifeState stateNow = target != null ? target.LifeState : PlayerLifeState.Dead;
            var rejected = new CoopDamageResult(false, 0f, stateNow, false, false, false, false);

            if (!Config.FriendlyFireEnabled || IsSoloSession || attackerClientId == targetClientId || target == null)
            {
                return rejected;
            }

            CoopRaidParticipantState attacker = GetParticipant(attackerClientId);
            if (attacker == null || attacker.LifeState != PlayerLifeState.Alive)
            {
                return rejected;
            }

            float amount = SimMath.SanitizeFinite(baseDamage, 0f) * Config.FriendlyFireDamageMultiplier;
            if (amount <= 0f)
            {
                return rejected;
            }

            return ApplyDamage(
                targetClientId,
                amount,
                causesBleed: causesBleed,
                causesInfection: false,
                bleedRoll01: bleedRoll01,
                infectionRoll01: 1.0,
                deathOutcomeIfFatal: RaidOutcome.Died);
        }

        /// <summary>
        /// Issue #38: Unreliable Client pose packets older than this no longer count as "sprint held"
        /// (a lost stop-sprint packet can never keep draining a standing Client forever).
        /// </summary>
        public const float LocomotionIntentTimeoutSeconds = 0.35f;

        /// <summary>
        /// Issue #38: Records a remote Client's sprint/grounded request from its pose packet.
        /// The Host stays the single writer of LegStamina; the Client only sends intent.
        /// </summary>
        public bool ReportLocomotionIntent(ulong clientId, bool sprintRequested, bool isGrounded = true)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || p.LifeState != PlayerLifeState.Alive)
            {
                return false;
            }

            p.HasReportedLocomotionIntent = true;
            p.ReportedSprintRequested = sprintRequested;
            p.ReportedIsGrounded = isGrounded;
            p.LocomotionIntentAgeSeconds = 0f;
            return true;
        }

        /// <summary>
        /// Host-authoritative remote jump validation/consumption using the shared <see cref="LegStaminaRules.TryConsumeJump"/>
        /// rule (carry weight, skill multiplier, cooldown, regen delay) and emitting <see cref="NoiseSourceType.FootstepJump"/>.
        /// </summary>
        public bool TryConsumeParticipantJump(
            ulong clientId,
            CombatAndNoiseConfig combatConfig,
            SimVector3 position,
            NoiseEventBus noiseBus,
            double timestampSeconds = 0.0,
            long tick = 0)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || combatConfig == null)
            {
                return false;
            }

            PlayerProgressionModifiers mods = p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity;
            float carryWeightMul = p.Survival != null ? p.Survival.CurrentSprintStaminaMultiplier : 1.0f;
            float stamina = p.LegStamina;
            float delay = p.LegStaminaRegenDelayRemaining;
            float cooldown = p.JumpCooldownRemaining;

            bool jumped = LegStaminaRules.TryConsumeJump(
                combatConfig,
                p.LifeState == PlayerLifeState.Alive,
                carryWeightMul,
                mods.JumpStaminaCostMultiplier,
                mods.LegStaminaRegenDelayMultiplier,
                ref stamina,
                ref delay,
                ref cooldown);
            if (!jumped)
            {
                return false;
            }

            p.LegStamina = stamina;
            p.LegStaminaRegenDelayRemaining = delay;
            p.JumpCooldownRemaining = cooldown;
            p.IsSprinting = false;
            p.HasReportedLocomotionIntent = true;

            if (noiseBus != null)
            {
                noiseBus.Emit(
                    position,
                    combatConfig.JumpNoiseRadiusMeters * mods.MovementNoiseRadiusMultiplier,
                    combatConfig.JumpNoiseIntensity,
                    NoiseSourceType.FootstepJump,
                    timestampSeconds,
                    tick,
                    CombatFaction.Player,
                    0);
            }

            return true;
        }

        /// <summary>
        /// Host-authoritative remote landing noise emission scaled by downward impact speed and
        /// <see cref="PlayerProgressionModifiers.MovementNoiseRadiusMultiplier"/> via <see cref="LegStaminaRules.TryComputeLandingNoise"/>.
        /// </summary>
        public bool NotifyParticipantLanded(
            ulong clientId,
            CombatAndNoiseConfig combatConfig,
            SimVector3 position,
            float impactSpeedMps,
            NoiseEventBus noiseBus,
            double timestampSeconds = 0.0,
            long tick = 0)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || combatConfig == null || p.LifeState != PlayerLifeState.Alive)
            {
                return false;
            }

            PlayerProgressionModifiers mods = p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity;
            if (!LegStaminaRules.TryComputeLandingNoise(
                    combatConfig,
                    impactSpeedMps,
                    mods.MovementNoiseRadiusMultiplier,
                    out float radiusMeters,
                    out float intensity))
            {
                return false;
            }

            if (noiseBus != null)
            {
                noiseBus.Emit(
                    position,
                    radiusMeters,
                    intensity,
                    NoiseSourceType.FootstepLand,
                    timestampSeconds,
                    tick,
                    CombatFaction.Player,
                    0);
            }

            return true;
        }

        /// <summary>
        /// Issue #38: Host-authoritatively drains/regenerates leg (sprint) stamina and jump cooldown of remote Co-op Clients
        /// using the shared <see cref="LegStaminaRules"/> (same rule as Solo/Host). The Host's own participant is skipped
        /// because its LegStamina is mirrored from the local <see cref="PlayerCombatState"/> every frame.
        /// </summary>
        public int TickRemoteLegStamina(ulong hostClientId, double deltaSeconds, CombatAndNoiseConfig combatConfig)
        {
            double safeDt = SimMath.SanitizeDelta(deltaSeconds);
            if (safeDt <= 0.0 || combatConfig == null)
            {
                return 0;
            }

            float dt = (float)safeDt;
            int sprintingCount = 0;
            for (int i = 0; i < _participants.Count; i++)
            {
                CoopRaidParticipantState p = _participants[i];
                if (p == null || p.ClientId == hostClientId)
                {
                    continue;
                }

                if (p.LifeState != PlayerLifeState.Alive)
                {
                    p.IsSprinting = false;
                    p.ReportedSprintRequested = false;
                    p.ReportedIsGrounded = true;
                    p.JumpCooldownRemaining = 0f;
                    continue;
                }

                if (p.JumpCooldownRemaining > 0f)
                {
                    p.JumpCooldownRemaining = Math.Max(0f, p.JumpCooldownRemaining - dt);
                }

                if (!p.HasReportedLocomotionIntent)
                {
                    continue;
                }

                p.LocomotionIntentAgeSeconds += dt;
                bool grounded = p.ReportedIsGrounded || p.LocomotionIntentAgeSeconds > LocomotionIntentTimeoutSeconds;
                bool requested = grounded && p.ReportedSprintRequested && p.LocomotionIntentAgeSeconds <= LocomotionIntentTimeoutSeconds;

                float max = Math.Min(p.MaxLegStamina, combatConfig.PlayerMaxMoveStamina);
                PlayerProgressionModifiers mods = p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity;
                float drainMul = mods.SprintStaminaDrainMultiplier;
                if (p.Survival != null)
                {
                    if (p.Survival.EffectiveMaxMoveStamina > 0.5f)
                    {
                        max = Math.Min(max, p.Survival.EffectiveMaxMoveStamina);
                    }

                    drainMul *= p.Survival.CurrentSprintStaminaMultiplier;
                }

                float stamina = p.LegStamina;
                float delay = p.LegStaminaRegenDelayRemaining;
                bool wasSprinting = p.IsSprinting;
                bool sprinting = LegStaminaRules.Step(
                    combatConfig,
                    dt,
                    requested,
                    requested,
                    max,
                    drainMul,
                    ref stamina,
                    ref delay,
                    ref wasSprinting,
                    mods.LegStaminaRegenMultiplier,
                    mods.LegStaminaRegenDelayMultiplier);
                p.LegStamina = stamina;
                p.LegStaminaRegenDelayRemaining = delay;
                p.IsSprinting = sprinting;
                if (sprinting)
                {
                    sprintingCount++;
                }
            }

            return sprintingCount;
        }

        public CoopRaidTickResult Tick(
            double deltaSeconds,
            float armStaminaRegenPerSecond = 20.0f)
        {
            double safeDt = SimMath.SanitizeDelta(deltaSeconds);
            int expired = 0;
            float safeRegenRate = Math.Max(0f, SimMath.SanitizeFinite(armStaminaRegenPerSecond, 20.0f));

            if (safeDt > 0.0)
            {
                float dt = (float)safeDt;
                for (int i = 0; i < _participants.Count; i++)
                {
                    CoopRaidParticipantState p = _participants[i];
                    if (p.LifeState == PlayerLifeState.Alive)
                    {
                        // Issue #23: Regenerate combat/arm stamina after regen delay for living Co-op participants.
                        float cap = p.MaxArmStamina > 1f ? p.MaxArmStamina : 100f;
                        if (p.Survival != null && p.Survival.EffectiveMaxCombatStamina > 0.5f)
                        {
                            cap = Math.Clamp(p.Survival.EffectiveMaxCombatStamina, 1f, cap);
                        }

                        if (p.ArmStamina > cap)
                        {
                            p.ArmStamina = cap;
                        }
                        else if (p.ArmStamina < cap && safeRegenRate > 0f)
                        {
                            float regenDt = dt;
                            if (p.ArmStaminaRegenDelayRemaining > 0f)
                            {
                                if (regenDt <= p.ArmStaminaRegenDelayRemaining)
                                {
                                    p.ArmStaminaRegenDelayRemaining -= regenDt;
                                    regenDt = 0f;
                                }
                                else
                                {
                                    regenDt -= p.ArmStaminaRegenDelayRemaining;
                                    p.ArmStaminaRegenDelayRemaining = 0f;
                                }
                            }

                            if (regenDt > 0f)
                            {
                                float regenMul = (p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity).ArmStaminaRegenMultiplier;
                                p.ArmStamina = Math.Min(cap, p.ArmStamina + (safeRegenRate * regenMul * regenDt));
                            }
                        }

                        continue;
                    }

                    if (p.LifeState != PlayerLifeState.Downed)
                    {
                        continue;
                    }

                    p.BleedoutRemainingSeconds = Math.Max(0f, p.BleedoutRemainingSeconds - dt);
                    if (p.BleedoutRemainingSeconds <= 0.0001f)
                    {
                        p.BleedoutRemainingSeconds = 0f;
                        p.ActiveReviverClientId = CoopRaidParticipantState.NoReviverClientId;
                        p.ReviveProgress01 = 0f;
                        p.LifeState = PlayerLifeState.Dead;
                        p.Outcome = CoopPlayerRaidOutcome.Died;
                        expired++;
                    }
                }
            }

            bool wiped = CheckAndApplySquadWipe();
            return new CoopRaidTickResult(expired, wiped, AreAllSquadMembersFinished());
        }

        /// <summary>
        /// Issues #27 &amp; #28: Host-authoritatively ticks Hunger, Thirst, Bleeding DoT, and Infection timers
        /// for all remote (non-host) living Co-op participants so Client survival and zombification timers never freeze.
        /// </summary>
        public CoopRemoteSurvivalTickResult TickRemoteSurvivalAndInfection(
            ulong hostClientId,
            double deltaSeconds,
            List<ulong> newlyZombifiedOut = null,
            List<ulong> newlyBleedDeadOut = null,
            WeaponCatalogConfig weaponCatalog = null)
        {
            newlyZombifiedOut?.Clear();
            newlyBleedDeadOut?.Clear();

            double safeDt = SimMath.SanitizeDelta(deltaSeconds);
            if (safeDt <= 0.0)
            {
                return new CoopRemoteSurvivalTickResult(0, 0, IsSquadWiped, AreAllSquadMembersFinished());
            }

            int zombifiedCount = 0;
            int bleedDownedOrDead = 0;
            bool wiped = false;

            for (int i = 0; i < _participants.Count; i++)
            {
                CoopRaidParticipantState p = _participants[i];
                if (p == null || p.ClientId == hostClientId || p.LifeState != PlayerLifeState.Alive)
                {
                    continue;
                }

                // 1) Survival: Hunger, Thirst, EffectiveMaxHp/Stamina caps, Bleeding DoT
                if (p.Survival != null)
                {
                    SurvivalTickResult surv = p.Survival.TickRemoteParticipant(safeDt, p.Loadout, p.Infection, _itemsConfig, weaponCatalog);
                    int maxHealthCap = Math.Max(100, p.BaseMaxHealth + (p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity).MaxHpBonus);
                    p.MaxHealth = Math.Clamp(surv.EffectiveMaxHp, 1, maxHealthCap);
                    if (p.Health > p.MaxHealth)
                    {
                        p.Health = p.MaxHealth;
                    }

                    if (surv.BleedDamageApplied > 0)
                    {
                        CoopDamageResult dmg = ApplyDamage(
                            p.ClientId,
                            surv.BleedDamageApplied,
                            causesBleed: false,
                            causesInfection: false,
                            deathOutcomeIfFatal: RaidOutcome.Died);
                        if (dmg.TransitionedToDowned || dmg.TransitionedToDead)
                        {
                            bleedDownedOrDead++;
                            if (dmg.TransitionedToDead)
                            {
                                newlyBleedDeadOut?.Add(p.ClientId);
                            }
                        }

                        if (dmg.TriggeredSquadWipe)
                        {
                            wiped = true;
                        }
                    }
                }

                // 2) Infection: tick countdown and trigger DiedZombified when reaching 0
                if (p.LifeState == PlayerLifeState.Alive && p.Infection != null && p.Infection.IsInfected)
                {
                    bool zombified = p.Infection.Tick(safeDt);
                    if (zombified)
                    {
                        MarkDead(p.ClientId, RaidOutcome.DiedZombified);
                        zombifiedCount++;
                        newlyZombifiedOut?.Add(p.ClientId);
                    }
                }
            }

            if (CheckAndApplySquadWipe())
            {
                wiped = true;
            }

            return new CoopRemoteSurvivalTickResult(zombifiedCount, bleedDownedOrDead, wiped, AreAllSquadMembersFinished());
        }

        public bool CheckAndApplySquadWipe()
        {
            if (_participants.Count == 0)
            {
                return false;
            }

            int aliveCount = 0;
            int downedCount = 0;
            for (int i = 0; i < _participants.Count; i++)
            {
                CoopRaidParticipantState p = _participants[i];
                if (p.LifeState == PlayerLifeState.Alive)
                {
                    aliveCount++;
                }
                else if (p.LifeState == PlayerLifeState.Downed)
                {
                    downedCount++;
                }
            }

            if (aliveCount == 0 && downedCount > 0)
            {
                for (int i = 0; i < _participants.Count; i++)
                {
                    CoopRaidParticipantState p = _participants[i];
                    if (p.LifeState == PlayerLifeState.Downed)
                    {
                        p.LifeState = PlayerLifeState.Dead;
                        p.BleedoutRemainingSeconds = 0f;
                        p.ActiveReviverClientId = CoopRaidParticipantState.NoReviverClientId;
                        p.ReviveProgress01 = 0f;
                        p.Outcome = CoopPlayerRaidOutcome.Died;
                    }
                }

                IsSquadWiped = true;
                return true;
            }

            return false;
        }

        public bool IsValidEnemyTarget(ulong clientId)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null)
            {
                return false;
            }

            if (p.LifeState == PlayerLifeState.Alive)
            {
                return true;
            }

            return p.LifeState == PlayerLifeState.Downed && !Config.ZombiesIgnoreDownedPlayers;
        }

        public bool AreAllSquadMembersFinished()
        {
            if (_participants.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < _participants.Count; i++)
            {
                if (!_participants[i].IsFinished)
                {
                    return false;
                }
            }

            return true;
        }

        public bool MarkExtracted(ulong clientId, bool isInfected)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || p.LifeState != PlayerLifeState.Alive)
            {
                return false;
            }

            CancelReviveForRescuer(clientId);
            ClearParticipantReloadState(p);
            ClearParticipantItemUseState(p);
            p.ExtractionState?.CancelExtraction();
            p.LifeState = PlayerLifeState.Extracted;
            p.BleedoutRemainingSeconds = 0f;
            p.JumpCooldownRemaining = 0f;
            p.IsSprinting = false;
            p.ReportedIsGrounded = true;
            p.ActiveReviverClientId = CoopRaidParticipantState.NoReviverClientId;
            p.ReviveProgress01 = 0f;
            p.Outcome = isInfected || p.Infection.IsInfected
                ? CoopPlayerRaidOutcome.ExtractedInfected
                : CoopPlayerRaidOutcome.Extracted;

            CheckAndApplySquadWipe();
            return true;
        }

        public bool MarkDead(ulong clientId, RaidOutcome deathOutcome = RaidOutcome.Died)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || p.IsFinished)
            {
                return false;
            }

            CancelReviveForRescuer(clientId);
            ClearParticipantReloadState(p);
            ClearParticipantItemUseState(p);
            p.ExtractionState?.CancelExtraction();
            p.Health = 0f;
            p.LifeState = PlayerLifeState.Dead;
            p.BleedoutRemainingSeconds = 0f;
            p.JumpCooldownRemaining = 0f;
            p.IsSprinting = false;
            p.ReportedIsGrounded = true;
            p.ActiveReviverClientId = CoopRaidParticipantState.NoReviverClientId;
            p.ReviveProgress01 = 0f;
            p.Outcome = MapDeathOutcome(deathOutcome);

            CheckAndApplySquadWipe();
            return true;
        }

        public bool RemoveOrDisconnectParticipant(ulong clientId)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null)
            {
                return false;
            }

            CancelReviveForRescuer(clientId);
            ClearParticipantReloadState(p);
            ClearParticipantItemUseState(p);
            if (!p.IsFinished)
            {
                p.Health = 0f;
                p.LifeState = PlayerLifeState.Dead;
                p.BleedoutRemainingSeconds = 0f;
                p.JumpCooldownRemaining = 0f;
                p.IsSprinting = false;
                p.ReportedIsGrounded = true;
                p.ActiveReviverClientId = CoopRaidParticipantState.NoReviverClientId;
                p.ReviveProgress01 = 0f;
                p.Outcome = CoopPlayerRaidOutcome.Disconnected;
            }

            CheckAndApplySquadWipe();
            return true;
        }

        public bool TryValidateAndConsumeUnarmedAttack(ulong clientId, double raidElapsedSeconds, PlayerProgressionModifiers mods = null)
        {
            WeaponStatsSnapshot unarmed = PlayerCombatState.BuildUnarmedStatsSnapshot(mods);
            return TryValidateAndConsumeAttackCooldown(clientId, raidElapsedSeconds, unarmed, isFirearm: false);
        }

        public bool UpdateWeaponState(
            ulong clientId,
            byte equippedWeaponIndex,
            string meleeWeaponId,
            string firearmWeaponId,
            WeaponAttachmentFlags attachments,
            WeaponCatalogConfig weaponCatalog = null)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || p.LifeState != PlayerLifeState.Alive)
            {
                return false;
            }

            byte prevSlot = p.EquippedWeaponIndex;
            string prevFirearm = p.ActiveFirearmWeaponId;

            p.EquippedWeaponIndex = equippedWeaponIndex;
            if (!string.IsNullOrWhiteSpace(meleeWeaponId))
            {
                p.ActiveMeleeWeaponId = meleeWeaponId.Trim();
            }

            if (!string.IsNullOrWhiteSpace(firearmWeaponId))
            {
                p.ActiveFirearmWeaponId = firearmWeaponId.Trim();
            }

            p.ActiveAttachments = attachments;

            if (!string.Equals(prevFirearm, p.ActiveFirearmWeaponId, StringComparison.Ordinal))
            {
                ClearParticipantReloadState(p);
                p.ActiveFireMode = ResolveDefaultFireMode(p.ActiveFirearmWeaponId, weaponCatalog);
                p.NextAllowedAttackTimeSeconds = 0.0;
                p.BurstShotsRemaining = 0;
            }
            else if (prevSlot != equippedWeaponIndex)
            {
                ClearParticipantReloadState(p);
                p.BurstShotsRemaining = 0;
            }

            return true;
        }

        /// <summary>
        /// Issue #111: Host-authoritative validation and application of in-raid firearm attachment updates
        /// sent by a Co-op client. Enforces weapon compatibility and single-mod-per-slot exclusivity.
        /// </summary>
        public bool TryApplyClientFirearmAttachmentsUpdate(
            ulong clientId,
            WeaponAttachmentFlags requestedAttachments,
            int reportedBackpackAmmoTotal,
            WeaponCatalogConfig weaponCatalog,
            out WeaponAttachmentFlags validatedAttachments,
            out int newMagCapacity,
            out int newAmmoInMag,
            out int newAmmoReserve)
        {
            validatedAttachments = WeaponAttachmentFlags.None;
            newMagCapacity = 0;
            newAmmoInMag = 0;
            newAmmoReserve = 0;

            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || p.LifeState != PlayerLifeState.Alive || string.IsNullOrWhiteSpace(p.ActiveFirearmWeaponId))
            {
                return false;
            }

            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            if (!catalog.TryGetWeapon(p.ActiveFirearmWeaponId, out WeaponDefinition firearmDef) ||
                firearmDef.Slot != ActiveWeaponSlot.Firearm)
            {
                return false;
            }

            validatedAttachments = catalog.SanitizeAttachmentsForWeapon(p.ActiveFirearmWeaponId, requestedAttachments);
            p.ActiveAttachments = validatedAttachments;
            p.Loadout?.SetFirearmAttachments(validatedAttachments);

            WeaponStatsSnapshot snap = catalog.BuildWeaponStatsSnapshot(
                p.ActiveFirearmWeaponId,
                validatedAttachments,
                p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity);
            newMagCapacity = Math.Max(1, snap.MagazineCapacity);

            if (p.AmmoInMag > newMagCapacity)
            {
                int overflow = p.AmmoInMag - newMagCapacity;
                p.AmmoInMag = newMagCapacity;
                p.AmmoReserve += overflow;
            }

            int effectiveTotal = reportedBackpackAmmoTotal >= 0
                ? reportedBackpackAmmoTotal
                : (p.AmmoInMag + p.AmmoReserve);
            if (p.AmmoInMag > effectiveTotal)
            {
                p.AmmoInMag = effectiveTotal;
            }

            p.AmmoReserve = Math.Max(0, effectiveTotal - p.AmmoInMag);

            if (p.Loadout != null)
            {
                string ammoId = !string.IsNullOrWhiteSpace(firearmDef.AmmoItemId)
                    ? firearmDef.AmmoItemId
                    : p.Loadout.AmmoItemId;
                if (!string.IsNullOrWhiteSpace(ammoId))
                {
                    p.Loadout.SyncAmmoCount(ammoId, p.AmmoInMag + p.AmmoReserve);
                }
            }

            newAmmoInMag = p.AmmoInMag;
            newAmmoReserve = p.AmmoReserve;
            return true;
        }

        public bool TryCycleFireMode(ulong clientId, WeaponCatalogConfig weaponCatalog, out WeaponFireMode newMode)
        {
            newMode = WeaponFireMode.Semi;
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || !p.CanMoveAndAct || p.EquippedWeaponIndex != 1)
            {
                return false;
            }

            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            WeaponStatsSnapshot snap = catalog.BuildWeaponStatsSnapshot(
                p.ActiveFirearmWeaponId,
                p.ActiveAttachments,
                p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity);
            if (!snap.CanToggleFireMode)
            {
                newMode = snap.NormalizeFireMode(p.ActiveFireMode);
                return false;
            }

            WeaponFireMode current = snap.NormalizeFireMode(p.ActiveFireMode);
            WeaponFireMode next = snap.GetNextFireMode(current);
            if (next == current)
            {
                newMode = current;
                return false;
            }

            p.ActiveFireMode = next;
            p.BurstShotsRemaining = 0;
            newMode = next;
            return true;
        }

        public bool TrySetFireMode(ulong clientId, WeaponFireMode mode, WeaponCatalogConfig weaponCatalog)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || !p.CanMoveAndAct || p.EquippedWeaponIndex != 1)
            {
                return false;
            }

            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            WeaponStatsSnapshot snap = catalog.BuildWeaponStatsSnapshot(
                p.ActiveFirearmWeaponId,
                p.ActiveAttachments,
                p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity);
            if (!snap.SupportsFireMode(mode))
            {
                return false;
            }

            p.ActiveFireMode = mode;
            p.BurstShotsRemaining = 0;
            return true;
        }

        public bool TryValidateAndConsumeAttackCooldown(
            ulong clientId,
            double raidElapsedSeconds,
            WeaponStatsSnapshot snap,
            bool isFirearm)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || !p.CanMoveAndAct ||
                double.IsNaN(raidElapsedSeconds) || double.IsInfinity(raidElapsedSeconds))
            {
                return false;
            }

            if (raidElapsedSeconds < p.NextAllowedAttackTimeSeconds - 1e-6)
            {
                return false;
            }

            float cooldownSeconds;
            if (!isFirearm)
            {
                p.BurstShotsRemaining = 0;
                cooldownSeconds = Math.Max(0.05f, snap.CooldownSeconds);
            }
            else
            {
                WeaponFireMode mode = snap.NormalizeFireMode(p.ActiveFireMode);
                p.ActiveFireMode = mode;
                if (mode == WeaponFireMode.Burst)
                {
                    if (p.BurstShotsRemaining <= 0)
                    {
                        p.BurstShotsRemaining = Math.Max(0, snap.BurstCount - 1);
                    }
                    else
                    {
                        p.BurstShotsRemaining = Math.Max(0, p.BurstShotsRemaining - 1);
                    }

                    cooldownSeconds = p.BurstShotsRemaining <= 0
                        ? snap.BurstCooldownSeconds
                        : snap.BurstShotIntervalSeconds;
                }
                else if (mode == WeaponFireMode.FullAuto)
                {
                    p.BurstShotsRemaining = 0;
                    cooldownSeconds = snap.FullAutoCooldownSeconds;
                }
                else
                {
                    p.BurstShotsRemaining = 0;
                    cooldownSeconds = snap.CooldownSeconds;
                }
            }

            p.NextAllowedAttackTimeSeconds = raidElapsedSeconds + (cooldownSeconds * ServerAttackCooldownToleranceFactor);
            return true;
        }

        private static WeaponFireMode ResolveDefaultFireMode(string firearmWeaponId, WeaponCatalogConfig weaponCatalog)
        {
            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            if (!string.IsNullOrWhiteSpace(firearmWeaponId) &&
                catalog.TryGetWeapon(firearmWeaponId, out WeaponDefinition def) &&
                def.Slot == ActiveWeaponSlot.Firearm)
            {
                return def.DefaultFireMode;
            }

            return WeaponFireMode.Semi;
        }

        public bool TryStartParticipantReload(ulong clientId, WeaponCatalogConfig weaponCatalog = null)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || !p.CanMoveAndAct || p.EquippedWeaponIndex != 1 || p.IsReloading || p.IsUsingItem || p.AmmoReserve <= 0)
            {
                return false;
            }

            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            WeaponStatsSnapshot snap = catalog.BuildWeaponStatsSnapshot(
                p.ActiveFirearmWeaponId,
                p.ActiveAttachments,
                p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity);
            int magCap = Math.Max(1, snap.MagazineCapacity);
            if (p.AmmoInMag >= magCap)
            {
                return false;
            }

            ClearParticipantReloadState(p);
            p.IsReloading = true;
            p.BurstShotsRemaining = 0;

            bool isShotgun = snap.WeaponClass == WeaponClass.Shotgun ||
                             string.Equals(snap.WeaponId, "gun_shotgun_12g", StringComparison.OrdinalIgnoreCase);
            if (isShotgun)
            {
                float scale = Math.Clamp(Math.Max(0.25f, snap.ReloadSeconds) / PlayerCombatState.BaseShotgunReloadSeconds, 0.20f, 4.0f);
                int shellsNeeded = Math.Max(1, Math.Min(magCap - p.AmmoInMag, p.AmmoReserve));
                float startDur = PlayerCombatState.ShotgunReloadStartSeconds * scale;
                float insertDur = PlayerCombatState.ShotgunReloadInsertShellSeconds * scale;
                float pumpDur = PlayerCombatState.ShotgunReloadEndPumpSeconds * scale;

                p.IsShotgunShellReload = true;
                p.ShotgunReloadScale = scale;
                p.ActiveShotgunReloadPhase = ShotgunReloadPhase.Start;
                p.ShotgunPhaseDurationSeconds = startDur;
                p.ShotgunPhaseRemainingSeconds = startDur;
                p.ReloadTotalDurationSeconds = startDur + (shellsNeeded * insertDur) + pumpDur;
                p.ReloadRemainingSeconds = p.ReloadTotalDurationSeconds;
            }
            else
            {
                p.IsShotgunShellReload = false;
                p.ActiveShotgunReloadPhase = ShotgunReloadPhase.None;
                p.ReloadTotalDurationSeconds = Math.Max(0.25f, snap.ReloadSeconds);
                p.ReloadRemainingSeconds = p.ReloadTotalDurationSeconds;
            }

            return true;
        }

        public bool CancelParticipantReload(ulong clientId)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || !p.IsReloading)
            {
                return false;
            }

            ClearParticipantReloadState(p);
            p.BurstShotsRemaining = 0;
            return true;
        }

        public bool TryInterruptParticipantShotgunReloadForFire(ulong clientId)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || !p.CanMoveAndAct || !p.IsReloading || !p.IsShotgunShellReload || p.EquippedWeaponIndex != 1 || p.AmmoInMag < 1)
            {
                return false;
            }

            ClearParticipantReloadState(p);
            p.BurstShotsRemaining = 0;
            return true;
        }

        public int TickParticipantReloads(
            double deltaSeconds,
            WeaponCatalogConfig weaponCatalog = null,
            List<CoopParticipantReloadStageEvent> stageEventsOut = null)
        {
            stageEventsOut?.Clear();
            double safeDt = SimMath.SanitizeDelta(deltaSeconds);
            if (safeDt <= 0.0)
            {
                return 0;
            }

            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            float dt = (float)safeDt;
            int completed = 0;

            for (int i = 0; i < _participants.Count; i++)
            {
                CoopRaidParticipantState p = _participants[i];
                if (p == null || !p.IsReloading)
                {
                    continue;
                }

                if (!p.CanMoveAndAct || p.EquippedWeaponIndex != 1)
                {
                    ClearParticipantReloadState(p);
                    continue;
                }

                WeaponStatsSnapshot snap = catalog.BuildWeaponStatsSnapshot(
                    p.ActiveFirearmWeaponId,
                    p.ActiveAttachments,
                    p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity);
                int magCap = Math.Max(1, snap.MagazineCapacity);

                if (p.IsShotgunShellReload)
                {
                    if (AdvanceParticipantShotgunReload(p, magCap, dt, stageEventsOut))
                    {
                        completed++;
                    }
                }
                else
                {
                    p.ReloadRemainingSeconds -= dt;
                    float progress = p.ReloadTotalDurationSeconds > 0.0001f
                        ? Math.Clamp(1f - (p.ReloadRemainingSeconds / p.ReloadTotalDurationSeconds), 0f, 1f)
                        : 1f;
                    EmitPendingParticipantMagStages(p, progress, stageEventsOut);

                    if (p.ReloadRemainingSeconds <= 0f)
                    {
                        EmitPendingParticipantMagStages(p, 1f, stageEventsOut);
                        int needed = Math.Max(0, magCap - p.AmmoInMag);
                        int loaded = Math.Min(needed, p.AmmoReserve);
                        p.AmmoInMag += loaded;
                        p.AmmoReserve -= loaded;
                        ClearParticipantReloadState(p);
                        completed++;
                    }
                }
            }

            return completed;
        }

        private static bool AdvanceParticipantShotgunReload(
            CoopRaidParticipantState p,
            int magCap,
            float dt,
            List<CoopParticipantReloadStageEvent> stageEventsOut)
        {
            float remainingDt = Math.Max(0f, dt);
            float insertDur = PlayerCombatState.ShotgunReloadInsertShellSeconds * p.ShotgunReloadScale;
            float pumpDur = PlayerCombatState.ShotgunReloadEndPumpSeconds * p.ShotgunReloadScale;
            int guard = 0;

            while (p.IsReloading && p.IsShotgunShellReload && guard++ < 64)
            {
                if (p.ShotgunPhaseRemainingSeconds <= remainingDt + 1e-6f)
                {
                    float consumed = Math.Max(0f, p.ShotgunPhaseRemainingSeconds);
                    remainingDt = Math.Max(0f, remainingDt - consumed);
                    p.ShotgunPhaseRemainingSeconds = 0f;

                    if (p.ActiveShotgunReloadPhase == ShotgunReloadPhase.Start)
                    {
                        if (p.AmmoInMag < magCap && p.AmmoReserve > 0)
                        {
                            p.ActiveShotgunReloadPhase = ShotgunReloadPhase.InsertShell;
                            p.ShotgunPhaseDurationSeconds = insertDur;
                            p.ShotgunPhaseRemainingSeconds = insertDur;
                        }
                        else
                        {
                            p.ActiveShotgunReloadPhase = ShotgunReloadPhase.EndPump;
                            p.ShotgunPhaseDurationSeconds = pumpDur;
                            p.ShotgunPhaseRemainingSeconds = pumpDur;
                        }
                    }
                    else if (p.ActiveShotgunReloadPhase == ShotgunReloadPhase.InsertShell)
                    {
                        if (p.AmmoInMag < magCap && p.AmmoReserve > 0)
                        {
                            p.AmmoInMag++;
                            p.AmmoReserve--;
                            p.ShotgunShellsInsertedThisReload++;
                            EmitParticipantReloadStage(p, WeaponReloadFoleyStage.ShotgunShell, stageEventsOut);
                        }

                        if (p.AmmoInMag < magCap && p.AmmoReserve > 0)
                        {
                            p.ActiveShotgunReloadPhase = ShotgunReloadPhase.InsertShell;
                            p.ShotgunPhaseDurationSeconds = insertDur;
                            p.ShotgunPhaseRemainingSeconds = insertDur;
                        }
                        else
                        {
                            p.ActiveShotgunReloadPhase = ShotgunReloadPhase.EndPump;
                            p.ShotgunPhaseDurationSeconds = pumpDur;
                            p.ShotgunPhaseRemainingSeconds = pumpDur;
                        }
                    }
                    else if (p.ActiveShotgunReloadPhase == ShotgunReloadPhase.EndPump)
                    {
                        EmitParticipantReloadStage(p, WeaponReloadFoleyStage.ShotgunPump, stageEventsOut);
                        ClearParticipantReloadState(p);
                        return true;
                    }

                    if (remainingDt <= 1e-6f)
                    {
                        break;
                    }
                }
                else
                {
                    p.ShotgunPhaseRemainingSeconds -= remainingDt;
                    remainingDt = 0f;
                    break;
                }
            }

            if (p.IsReloading && p.IsShotgunShellReload)
            {
                int remainingShells = Math.Max(0, Math.Min(magCap - p.AmmoInMag, p.AmmoReserve));
                if (p.ActiveShotgunReloadPhase == ShotgunReloadPhase.Start)
                {
                    p.ReloadRemainingSeconds = p.ShotgunPhaseRemainingSeconds + (remainingShells * insertDur) + pumpDur;
                }
                else if (p.ActiveShotgunReloadPhase == ShotgunReloadPhase.InsertShell)
                {
                    int extraFullShells = Math.Max(0, remainingShells - 1);
                    p.ReloadRemainingSeconds = p.ShotgunPhaseRemainingSeconds + (extraFullShells * insertDur) + pumpDur;
                }
                else if (p.ActiveShotgunReloadPhase == ShotgunReloadPhase.EndPump)
                {
                    p.ReloadRemainingSeconds = p.ShotgunPhaseRemainingSeconds;
                }
            }

            return false;
        }

        private static void EmitPendingParticipantMagStages(
            CoopRaidParticipantState p,
            float progress01,
            List<CoopParticipantReloadStageEvent> stageEventsOut)
        {
            if (!p.ReloadMagOutEmitted && progress01 >= PlayerCombatState.MagazineReloadMagOutThreshold01)
            {
                p.ReloadMagOutEmitted = true;
                EmitParticipantReloadStage(p, WeaponReloadFoleyStage.MagOut, stageEventsOut);
            }

            if (!p.ReloadMagInEmitted && progress01 >= PlayerCombatState.MagazineReloadMagInThreshold01)
            {
                p.ReloadMagInEmitted = true;
                EmitParticipantReloadStage(p, WeaponReloadFoleyStage.MagIn, stageEventsOut);
            }

            if (!p.ReloadBoltRackEmitted && progress01 >= PlayerCombatState.MagazineReloadBoltRackThreshold01)
            {
                p.ReloadBoltRackEmitted = true;
                EmitParticipantReloadStage(p, WeaponReloadFoleyStage.BoltRack, stageEventsOut);
            }
        }

        private static void EmitParticipantReloadStage(
            CoopRaidParticipantState p,
            WeaponReloadFoleyStage stage,
            List<CoopParticipantReloadStageEvent> stageEventsOut)
        {
            int variant = p.ReloadStageVariantCounter;
            p.ReloadStageVariantCounter = (p.ReloadStageVariantCounter + 1) & 0x7FFFFFFF;
            stageEventsOut?.Add(new CoopParticipantReloadStageEvent(p.ClientId, stage, variant, p.AmmoInMag, p.AmmoReserve));
        }

        private static void ClearParticipantReloadState(CoopRaidParticipantState p)
        {
            p.IsReloading = false;
            p.IsShotgunShellReload = false;
            p.ActiveShotgunReloadPhase = ShotgunReloadPhase.None;
            p.ReloadTotalDurationSeconds = 0f;
            p.ReloadRemainingSeconds = 0f;
            p.ShotgunPhaseDurationSeconds = 0f;
            p.ShotgunPhaseRemainingSeconds = 0f;
            p.ShotgunReloadScale = 1.0f;
            p.ShotgunShellsInsertedThisReload = 0;
            p.ReloadMagOutEmitted = false;
            p.ReloadMagInEmitted = false;
            p.ReloadBoltRackEmitted = false;
        }

        private static void ClearParticipantItemUseState(CoopRaidParticipantState p)
        {
            p.IsUsingItem = false;
            p.UsingItemId = string.Empty;
            p.UseDurationSeconds = 0f;
            p.UseRemainingSeconds = 0f;
        }

        public bool UpdateAmmoAndSurvival(
            ulong clientId,
            int ammoInMag,
            int ammoReserve,
            float legStamina,
            float armStamina,
            float? healthOverride = null)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null)
            {
                return false;
            }

            p.AmmoInMag = Math.Max(0, ammoInMag);
            p.AmmoReserve = Math.Max(0, ammoReserve);
            p.LegStamina = Math.Max(0f, SimMath.SanitizeFinite(legStamina, p.LegStamina));
            p.ArmStamina = Math.Max(0f, SimMath.SanitizeFinite(armStamina, p.ArmStamina));
            if (healthOverride.HasValue && p.LifeState == PlayerLifeState.Alive)
            {
                p.Health = Math.Clamp(SimMath.SanitizeFinite(healthOverride.Value, p.Health), 0f, p.MaxHealth);
            }

            return true;
        }

        public bool HealParticipant(ulong clientId, float amount)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || p.LifeState != PlayerLifeState.Alive || float.IsNaN(amount) || float.IsInfinity(amount) || amount <= 0f)
            {
                return false;
            }

            p.Health = Math.Min(p.MaxHealth, p.Health + amount);
            return true;
        }

        public CoopPlayerHardcoreEvaluation BuildParticipantHardcoreEvaluation(ulong clientId)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null)
            {
                return new CoopPlayerHardcoreEvaluation(
                    clientId,
                    "Überlebender",
                    CoopPlayerRaidOutcome.Disconnected,
                    keepsCarriedGear: false,
                    keepsSecureContainerAndStash: true,
                    keepsXp: true,
                    marksInfectedInHub: false);
            }

            bool extracted = p.Outcome == CoopPlayerRaidOutcome.Extracted || p.Outcome == CoopPlayerRaidOutcome.ExtractedInfected;
            bool infectedInHub = p.Outcome == CoopPlayerRaidOutcome.ExtractedInfected || (extracted && p.Infection.IsInfected);

            return new CoopPlayerHardcoreEvaluation(
                p.ClientId,
                p.DisplayName,
                p.Outcome,
                keepsCarriedGear: extracted,
                keepsSecureContainerAndStash: true,
                keepsXp: true,
                marksInfectedInHub: infectedInHub);
        }

        public void SyncOutcomesToLobby(CoopLobbyState lobby)
        {
            if (lobby == null)
            {
                return;
            }

            for (int i = 0; i < _participants.Count; i++)
            {
                CoopRaidParticipantState p = _participants[i];
                CoopLobbyMember member = lobby.FindMemberByClientId(p.ClientId);
                if (member == null)
                {
                    continue;
                }

                if (p.Outcome == CoopPlayerRaidOutcome.Extracted ||
                    p.Outcome == CoopPlayerRaidOutcome.ExtractedInfected ||
                    p.Outcome == CoopPlayerRaidOutcome.Died ||
                    p.Outcome == CoopPlayerRaidOutcome.DiedZombified ||
                    p.Outcome == CoopPlayerRaidOutcome.DiedMia ||
                    p.Outcome == CoopPlayerRaidOutcome.Disconnected)
                {
                    member.RaidOutcome = p.Outcome;
                    if (p.Outcome == CoopPlayerRaidOutcome.ExtractedInfected)
                    {
                        member.IsInfectedInHub = true;
                        member.IsReady = false;
                    }
                }
            }
        }

        private void CancelReviveForOtherTargets(ulong rescuerClientId, ulong currentTargetClientId)
        {
            for (int i = 0; i < _participants.Count; i++)
            {
                CoopRaidParticipantState p = _participants[i];
                if (p.ClientId != currentTargetClientId && p.ActiveReviverClientId == rescuerClientId)
                {
                    p.ActiveReviverClientId = CoopRaidParticipantState.NoReviverClientId;
                    p.ReviveProgress01 = 0f;
                }
            }
        }

        private static CoopPlayerRaidOutcome MapDeathOutcome(RaidOutcome outcome)
        {
            return outcome switch
            {
                RaidOutcome.DiedZombified => CoopPlayerRaidOutcome.DiedZombified,
                RaidOutcome.DiedMia => CoopPlayerRaidOutcome.DiedMia,
                _ => CoopPlayerRaidOutcome.Died
            };
        }
    }
}
