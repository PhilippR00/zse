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
        public byte ActiveSlotIndex { get; internal set; }
        public string Slot1WeaponId { get; internal set; } = string.Empty;
        public string Slot2WeaponId { get; internal set; } = string.Empty;
        public WeaponAttachmentFlags Slot1Attachments { get; internal set; }
        public WeaponAttachmentFlags Slot2Attachments { get; internal set; }
        public int Slot1AmmoInMag { get; internal set; }
        public int Slot2AmmoInMag { get; internal set; }
        public string Slot1AmmoItemId { get; internal set; } = string.Empty;
        public string Slot2AmmoItemId { get; internal set; } = string.Empty;
        public WeaponFireMode Slot1FireMode { get; internal set; }
        public WeaponFireMode Slot2FireMode { get; internal set; }
        public bool UsesLoadoutBackedAmmo { get; internal set; }

        public string ActiveMeleeWeaponId { get; internal set; }
        public string ActiveFirearmWeaponId { get; internal set; }
        public WeaponAttachmentFlags ActiveAttachments { get; internal set; }
        public WeaponFireMode ActiveFireMode { get; internal set; }
        public double NextAllowedAttackTimeSeconds { get; internal set; }
        public int BurstShotsRemaining { get; internal set; }
        public int AmmoInMag { get; internal set; }
        public int AmmoReserve { get; internal set; }
        public bool IsFlashlightOn { get; internal set; }
        public bool IsDisconnected { get; internal set; }
        public bool HasCompletedInitialRegistration { get; internal set; }
        public bool HasCompletedActiveRaidResync { get; internal set; }
        public bool HasEnteredCombatOrLoot { get; internal set; }
        public float LastReviveAdvanceServerTime { get; internal set; }
        public float FootstepNoiseAccumulatorSeconds { get; internal set; }
        public float SustainedFireBloomDegrees { get; internal set; }
        public float LastShotServerTime { get; internal set; }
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
        public string UsingItemInstanceId { get; internal set; } = string.Empty;
        public bool UsingItemFromSecure { get; internal set; }
        internal bool UsingItemExplicitContainer { get; set; }
        public float UseDurationSeconds { get; internal set; }
        public float UseRemainingSeconds { get; internal set; }
        public float UseProgress01 => IsUsingItem && UseDurationSeconds > 0.0001f
            ? Math.Clamp(1f - (UseRemainingSeconds / UseDurationSeconds), 0f, 1f)
            : 0f;
        public float ItemUseDurationSeconds => UseDurationSeconds;
        public float ItemUseProgress01 => UseProgress01;

        public int Kills { get; internal set; }
        public int ZombieKills { get; internal set; }
        public int RaiderKills { get; internal set; }
        public int HeadshotKills { get; internal set; }

        public string GetActiveSlotWeaponId() =>
            ActiveSlotIndex == 0 ? (Slot1WeaponId ?? string.Empty)
            : (ActiveSlotIndex == 1 ? (Slot2WeaponId ?? string.Empty) : string.Empty);

        public bool IsActiveSlotFirearm(WeaponCatalogConfig catalog = null) =>
            ActiveSlotIndex == 0
                ? IsSlotWeaponFirearm(Slot1WeaponId, Loadout, 0, catalog)
                : (ActiveSlotIndex == 1 && IsSlotWeaponFirearm(Slot2WeaponId, Loadout, 1, catalog));

        public WeaponAttachmentFlags GetActiveSlotAttachments() =>
            ActiveSlotIndex == 0 ? Slot1Attachments
            : (ActiveSlotIndex == 1 ? Slot2Attachments : WeaponAttachmentFlags.None);

        public int GetActiveSlotAmmoInMag() =>
            ActiveSlotIndex == 0 ? Slot1AmmoInMag
            : (ActiveSlotIndex == 1 ? Slot2AmmoInMag : 0);

        public string GetActiveSlotAmmoItemId() =>
            ActiveSlotIndex == 0 ? (Slot1AmmoItemId ?? string.Empty)
            : (ActiveSlotIndex == 1 ? (Slot2AmmoItemId ?? string.Empty) : string.Empty);

        public WeaponFireMode GetActiveSlotFireMode() =>
            ActiveSlotIndex == 0 ? Slot1FireMode
            : (ActiveSlotIndex == 1 ? Slot2FireMode : WeaponFireMode.Semi);

        public int GetSlotAmmoReserve(int slotIndex, WeaponCatalogConfig catalog = null)
        {
            if (slotIndex != 0 && slotIndex != 1)
            {
                return 0;
            }

            string wid = slotIndex == 0 ? Slot1WeaponId : Slot2WeaponId;
            if (!IsSlotWeaponFirearm(wid, Loadout, slotIndex, catalog))
            {
                return 0;
            }

            string ammoId = slotIndex == 0 ? Slot1AmmoItemId : Slot2AmmoItemId;
            if (string.IsNullOrWhiteSpace(ammoId) && catalog != null && catalog.TryGetWeapon(wid, out WeaponDefinition def))
            {
                ammoId = def.AmmoItemId;
            }

            if (string.IsNullOrWhiteSpace(ammoId))
            {
                return 0;
            }

            if (Loadout != null && UsesLoadoutBackedAmmo)
            {
                int thisMag = slotIndex == 0 ? Slot1AmmoInMag : Slot2AmmoInMag;
                int otherSlot = slotIndex == 0 ? 1 : 0;
                string otherAmmoId = otherSlot == 0 ? Slot1AmmoItemId : Slot2AmmoItemId;
                string otherWid = otherSlot == 0 ? Slot1WeaponId : Slot2WeaponId;
                int otherMag = 0;
                if (IsSlotWeaponFirearm(otherWid, Loadout, otherSlot, catalog) &&
                    string.Equals(otherAmmoId, ammoId, StringComparison.Ordinal))
                {
                    otherMag = otherSlot == 0 ? Slot1AmmoInMag : Slot2AmmoInMag;
                }

                return Math.Max(0, Loadout.BackpackGrid.GetCount(ammoId) - thisMag - otherMag);
            }

            int viewSlot = GetFirearmViewSlotIndex(catalog);
            return slotIndex == viewSlot ? Math.Max(0, AmmoReserve) : 0;
        }

        public int GetActiveSlotAmmoReserve() =>
            ActiveSlotIndex == 0 || ActiveSlotIndex == 1 ? GetSlotAmmoReserve(ActiveSlotIndex) : 0;

        /// <summary>
        /// Central single-caliber ammo reconciliation (Security #52 &amp; cross-caliber drop protection):
        /// clamps ONLY the slot(s) matching <paramref name="ammoItemId"/> so <c>Slot1Mag + Slot2Mag &lt;= BackpackCount</c>
        /// (preferring the currently active slot first) without touching any other caliber's magazine, then syncs legacy views.
        /// </summary>
        public void ReconcileDualSlotAmmoWithBackpack(string ammoItemId, WeaponCatalogConfig catalog = null)
        {
            if (Loadout == null || string.IsNullOrWhiteSpace(ammoItemId))
            {
                return;
            }

            string targetAmmo = ammoItemId.Trim();
            WeaponCatalogConfig effectiveCatalog = catalog ?? WeaponCatalogConfig.Default();
            int backpackTotal = Math.Max(0, Loadout.BackpackGrid.GetCount(targetAmmo));

            bool s1Matches = IsSlotWeaponFirearm(Slot1WeaponId, Loadout, 0, effectiveCatalog) &&
                             string.Equals(Slot1AmmoItemId, targetAmmo, StringComparison.Ordinal);
            bool s2Matches = IsSlotWeaponFirearm(Slot2WeaponId, Loadout, 1, effectiveCatalog) &&
                             string.Equals(Slot2AmmoItemId, targetAmmo, StringComparison.Ordinal);

            if (!s1Matches && !s2Matches)
            {
                return;
            }

            if (s1Matches && s2Matches)
            {
                if (ActiveSlotIndex == 1)
                {
                    Slot2AmmoInMag = Math.Clamp(Slot2AmmoInMag, 0, backpackTotal);
                    Slot1AmmoInMag = Math.Clamp(Slot1AmmoInMag, 0, Math.Max(0, backpackTotal - Slot2AmmoInMag));
                }
                else
                {
                    Slot1AmmoInMag = Math.Clamp(Slot1AmmoInMag, 0, backpackTotal);
                    Slot2AmmoInMag = Math.Clamp(Slot2AmmoInMag, 0, Math.Max(0, backpackTotal - Slot1AmmoInMag));
                }
            }
            else if (s1Matches)
            {
                Slot1AmmoInMag = Math.Clamp(Slot1AmmoInMag, 0, backpackTotal);
            }
            else
            {
                Slot2AmmoInMag = Math.Clamp(Slot2AmmoInMag, 0, backpackTotal);
            }

            int viewSlot = GetFirearmViewSlotIndex(effectiveCatalog);
            if (viewSlot == 0 && s1Matches)
            {
                AmmoInMag = Math.Max(0, Slot1AmmoInMag);
                AmmoReserve = Math.Max(0, backpackTotal - Slot1AmmoInMag - (s2Matches ? Slot2AmmoInMag : 0));
            }
            else if (viewSlot == 1 && s2Matches)
            {
                AmmoInMag = Math.Max(0, Slot2AmmoInMag);
                AmmoReserve = Math.Max(0, backpackTotal - Slot2AmmoInMag - (s1Matches ? Slot1AmmoInMag : 0));
            }

            SyncLegacySlotViews(effectiveCatalog);
        }

        public void SyncLegacySlotViews(WeaponCatalogConfig catalog = null)
        {
            Slot1WeaponId = Slot1WeaponId ?? string.Empty;
            Slot2WeaponId = Slot2WeaponId ?? string.Empty;
            Slot1AmmoItemId = Slot1AmmoItemId ?? string.Empty;
            Slot2AmmoItemId = Slot2AmmoItemId ?? string.Empty;

            bool s1Firearm = IsSlotWeaponFirearm(Slot1WeaponId, Loadout, 0, catalog);
            bool s2Firearm = IsSlotWeaponFirearm(Slot2WeaponId, Loadout, 1, catalog);
            bool s1Has = !string.IsNullOrEmpty(Slot1WeaponId);
            bool s2Has = !string.IsNullOrEmpty(Slot2WeaponId);

            if (ActiveSlotIndex == 0 && s1Has && !s1Firearm)
            {
                ActiveMeleeWeaponId = Slot1WeaponId;
            }
            else if (ActiveSlotIndex == 1 && s2Has && !s2Firearm)
            {
                ActiveMeleeWeaponId = Slot2WeaponId;
            }
            else if (s1Has && !s1Firearm)
            {
                ActiveMeleeWeaponId = Slot1WeaponId;
            }
            else if (s2Has && !s2Firearm)
            {
                ActiveMeleeWeaponId = Slot2WeaponId;
            }
            else
            {
                ActiveMeleeWeaponId = string.Empty;
            }

            if (ActiveSlotIndex == 0 && s1Has)
            {
                EquippedWeaponIndex = (byte)(s1Firearm ? 1 : 0);
            }
            else if (ActiveSlotIndex == 1 && s2Has)
            {
                EquippedWeaponIndex = (byte)(s2Firearm ? 1 : 0);
            }
            else
            {
                EquippedWeaponIndex = 2;
            }

            int viewFirearmSlot = GetFirearmViewSlotIndex(catalog);
            if (viewFirearmSlot == 0)
            {
                ActiveFirearmWeaponId = Slot1WeaponId;
                ActiveAttachments = Slot1Attachments;
                ActiveFireMode = Slot1FireMode;
                AmmoInMag = Math.Max(0, Slot1AmmoInMag);
                if (UsesLoadoutBackedAmmo)
                {
                    AmmoReserve = GetSlotAmmoReserve(0, catalog);
                }
            }
            else if (viewFirearmSlot == 1)
            {
                ActiveFirearmWeaponId = Slot2WeaponId;
                ActiveAttachments = Slot2Attachments;
                ActiveFireMode = Slot2FireMode;
                AmmoInMag = Math.Max(0, Slot2AmmoInMag);
                if (UsesLoadoutBackedAmmo)
                {
                    AmmoReserve = GetSlotAmmoReserve(1, catalog);
                }
            }
            else
            {
                ActiveFirearmWeaponId = string.Empty;
                ActiveAttachments = WeaponAttachmentFlags.None;
                ActiveFireMode = WeaponFireMode.Semi;
                AmmoInMag = 0;
                AmmoReserve = 0;
            }
        }

        internal int GetFirearmViewSlotIndex(WeaponCatalogConfig catalog = null)
        {
            bool s1Firearm = IsSlotWeaponFirearm(Slot1WeaponId, Loadout, 0, catalog);
            bool s2Firearm = IsSlotWeaponFirearm(Slot2WeaponId, Loadout, 1, catalog);
            if (ActiveSlotIndex == 0 && s1Firearm) return 0;
            if (ActiveSlotIndex == 1 && s2Firearm) return 1;
            if (s2Firearm) return 1;
            if (s1Firearm) return 0;
            return -1;
        }

        internal static bool IsSlotWeaponFirearm(string weaponId, ActiveRaidLoadout loadout, int slotIndex, WeaponCatalogConfig catalog)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                return false;
            }

            WeaponCatalogConfig effectiveCatalog = catalog ?? WeaponCatalogConfig.Default();
            if (effectiveCatalog.TryGetWeapon(weaponId.Trim(), out WeaponDefinition def))
            {
                return def.Slot == ActiveWeaponSlot.Firearm;
            }

            return loadout != null &&
                   string.Equals(loadout.GetWeaponIdInSlot(slotIndex), weaponId.Trim(), StringComparison.Ordinal) &&
                   loadout.IsSlotFirearm(slotIndex);
        }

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
            SimVector3 initialPosition,
            int defaultSecureContainerCapacity = 3,
            WeaponCatalogConfig weaponCatalog = null)
        {
            ClientId = clientId;
            DisplayName = CoopJoinRequest.SanitizeName(displayName);
            Loadout = loadout ?? new ActiveRaidLoadout("melee_crowbar", "gun_pistol_9mm", Math.Max(1, defaultSecureContainerCapacity));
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

            Slot1WeaponId = Loadout.Slot1WeaponId ?? string.Empty;
            Slot2WeaponId = Loadout.Slot2WeaponId ?? string.Empty;
            Slot1Attachments = Loadout.Slot1Attachments;
            Slot2Attachments = Loadout.Slot2Attachments;
            Slot1AmmoItemId = Loadout.Slot1AmmoItemId ?? string.Empty;
            Slot2AmmoItemId = Loadout.Slot2AmmoItemId ?? string.Empty;
            Slot1FireMode = WeaponFireMode.Semi;
            Slot2FireMode = WeaponFireMode.Semi;

            bool s1Has = !string.IsNullOrEmpty(Slot1WeaponId);
            bool s2Has = !string.IsNullOrEmpty(Slot2WeaponId);
            bool s1Firearm = IsSlotWeaponFirearm(Slot1WeaponId, Loadout, 0, weaponCatalog);
            bool s2Firearm = IsSlotWeaponFirearm(Slot2WeaponId, Loadout, 1, weaponCatalog);

            if (s1Has && !s1Firearm)
            {
                ActiveSlotIndex = 0;
            }
            else if (s2Has && !s2Firearm)
            {
                ActiveSlotIndex = 1;
            }
            else if (s2Firearm)
            {
                ActiveSlotIndex = 1;
            }
            else if (s1Firearm)
            {
                ActiveSlotIndex = 0;
            }
            else
            {
                ActiveSlotIndex = 2;
            }

            int clampedMag = Math.Max(0, ammoInMag);
            if (ActiveSlotIndex == 0 && s1Firearm)
            {
                Slot1AmmoInMag = clampedMag;
            }
            else if (ActiveSlotIndex == 1 && s2Firearm)
            {
                Slot2AmmoInMag = clampedMag;
            }
            else if (s2Firearm)
            {
                Slot2AmmoInMag = clampedMag;
            }
            else if (s1Firearm)
            {
                Slot1AmmoInMag = clampedMag;
            }

            AmmoInMag = clampedMag;
            AmmoReserve = Math.Max(0, ammoReserve);
            SyncLegacySlotViews(weaponCatalog);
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

            ActiveRaidLoadout effectiveLoadout = loadout ?? new ActiveRaidLoadout("melee_crowbar", "gun_pistol_9mm", _itemsConfig.SecureContainerCapacity, _itemsConfig);
            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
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
                initialPosition ?? SimVector3.Zero,
                _itemsConfig.SecureContainerCapacity,
                catalog)
            {
                Slot1FireMode = ResolveDefaultFireMode(effectiveLoadout.Slot1WeaponId, catalog),
                Slot2FireMode = ResolveDefaultFireMode(effectiveLoadout.Slot2WeaponId, catalog),
                NextAllowedAttackTimeSeconds = 0.0,
                BurstShotsRemaining = 0
            };
            participant.SyncLegacySlotViews(catalog);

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
                    WeaponCatalogConfig effectiveCatalog = weaponCatalog ?? WeaponCatalogConfig.Default();
                    bool s1Firearm = CoopRaidParticipantState.IsSlotWeaponFirearm(created.Slot1WeaponId, created.Loadout, 0, effectiveCatalog);
                    bool s2Firearm = CoopRaidParticipantState.IsSlotWeaponFirearm(created.Slot2WeaponId, created.Loadout, 1, effectiveCatalog);
                    byte req = equippedWeaponIndex.Value;
                    if (req == 2)
                    {
                        created.ActiveSlotIndex = 2;
                    }
                    else if (req == 1)
                    {
                        created.ActiveSlotIndex = s2Firearm ? (byte)1 : (s1Firearm ? (byte)0 : (byte)2);
                    }
                    else
                    {
                        created.ActiveSlotIndex = (!string.IsNullOrEmpty(created.Slot1WeaponId) && !s1Firearm)
                            ? (byte)0
                            : ((!string.IsNullOrEmpty(created.Slot2WeaponId) && !s2Firearm)
                                ? (byte)1
                                : (!string.IsNullOrEmpty(created.Slot1WeaponId) ? (byte)0 : (!string.IsNullOrEmpty(created.Slot2WeaponId) ? (byte)1 : (byte)2)));
                    }

                    created.SyncLegacySlotViews(effectiveCatalog);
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

        /// <summary>
        /// Dual-slot Co-op participant registration/sync (B-03 / BUG-8.1): preserves both physical slots
        /// (2 firearms with distinct calibers/mods, 2 melee weapons, 1+1, 1+empty, or completely unarmed),
        /// initializes per-slot magazines from <see cref="ActiveRaidLoadout.BackpackGrid"/> without double-drawing
        /// shared calibers (never Secure Container ammo), sets per-slot default fire modes, and treats
        /// <paramref name="baseMaxHealth"/> strictly as BaseMaxHealth so <see cref="PlayerProgressionModifiers.MaxHpBonus"/>
        /// is never lost.
        /// </summary>
        public CoopRaidParticipantState RegisterOrUpdateParticipantDualSlots(
            ulong clientId,
            string displayName,
            ActiveRaidLoadout loadout,
            byte activeSlotIndex,
            float? baseMaxHealth = null,
            WeaponCatalogConfig weaponCatalog = null,
            bool isInitialRegistration = false)
        {
            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            CoopRaidParticipantState p = GetParticipant(clientId);
            bool hadExisting = p != null;
            if (p == null)
            {
                if (_participants.Count >= Config.MaxPlayers)
                {
                    return null;
                }

                float initBase = baseMaxHealth.HasValue
                    ? Math.Max(1f, SimMath.SanitizeFinite(baseMaxHealth.Value, 100f))
                    : 100f;
                p = RegisterParticipant(
                    clientId,
                    displayName,
                    loadout ?? new ActiveRaidLoadout(string.Empty, string.Empty, _itemsConfig.SecureContainerCapacity, _itemsConfig),
                    maxHealth: initBase,
                    weaponCatalog: catalog);
                if (p == null)
                {
                    return null;
                }
            }
            else if (!string.IsNullOrWhiteSpace(displayName))
            {
                p.DisplayName = CoopJoinRequest.SanitizeName(displayName);
            }

            bool preserveUnchanged = hadExisting && !isInitialRegistration;
            string prevS1Id = preserveUnchanged ? (p.Slot1WeaponId ?? string.Empty) : string.Empty;
            string prevS2Id = preserveUnchanged ? (p.Slot2WeaponId ?? string.Empty) : string.Empty;
            string prevS1Ammo = preserveUnchanged ? (p.Slot1AmmoItemId ?? string.Empty) : string.Empty;
            string prevS2Ammo = preserveUnchanged ? (p.Slot2AmmoItemId ?? string.Empty) : string.Empty;
            int prevS1Mag = preserveUnchanged ? p.Slot1AmmoInMag : 0;
            int prevS2Mag = preserveUnchanged ? p.Slot2AmmoInMag : 0;
            WeaponFireMode prevS1Mode = preserveUnchanged ? p.Slot1FireMode : WeaponFireMode.Semi;
            WeaponFireMode prevS2Mode = preserveUnchanged ? p.Slot2FireMode : WeaponFireMode.Semi;
            WeaponAttachmentFlags prevS1Att = preserveUnchanged ? p.Slot1Attachments : WeaponAttachmentFlags.None;
            WeaponAttachmentFlags prevS2Att = preserveUnchanged ? p.Slot2Attachments : WeaponAttachmentFlags.None;
            byte prevActiveSlot = p.ActiveSlotIndex;

            ActiveRaidLoadout effectiveLoadout = loadout ?? p.Loadout ?? new ActiveRaidLoadout(string.Empty, string.Empty, _itemsConfig.SecureContainerCapacity, _itemsConfig);
            p.Loadout = effectiveLoadout;
            p.UsesLoadoutBackedAmmo = true;

            p.Slot1WeaponId = effectiveLoadout.Slot1WeaponId ?? string.Empty;
            p.Slot2WeaponId = effectiveLoadout.Slot2WeaponId ?? string.Empty;

            bool s1Firearm = CoopRaidParticipantState.IsSlotWeaponFirearm(p.Slot1WeaponId, effectiveLoadout, 0, catalog);
            bool s2Firearm = CoopRaidParticipantState.IsSlotWeaponFirearm(p.Slot2WeaponId, effectiveLoadout, 1, catalog);

            p.Slot1Attachments = s1Firearm ? catalog.SanitizeAttachmentsForWeapon(p.Slot1WeaponId, effectiveLoadout.Slot1Attachments) : WeaponAttachmentFlags.None;
            p.Slot2Attachments = s2Firearm ? catalog.SanitizeAttachmentsForWeapon(p.Slot2WeaponId, effectiveLoadout.Slot2Attachments) : WeaponAttachmentFlags.None;
            effectiveLoadout.SetAttachmentsInSlot(0, p.Slot1Attachments);
            effectiveLoadout.SetAttachmentsInSlot(1, p.Slot2Attachments);

            p.Slot1AmmoItemId = s1Firearm ? ResolveWeaponAmmoItemId(p.Slot1WeaponId, effectiveLoadout.Slot1AmmoItemId, catalog) : string.Empty;
            p.Slot2AmmoItemId = s2Firearm ? ResolveWeaponAmmoItemId(p.Slot2WeaponId, effectiveLoadout.Slot2AmmoItemId, catalog) : string.Empty;

            bool s1Unchanged = preserveUnchanged && s1Firearm &&
                               string.Equals(prevS1Id, p.Slot1WeaponId, StringComparison.Ordinal) &&
                               string.Equals(prevS1Ammo, p.Slot1AmmoItemId, StringComparison.Ordinal);
            bool s2Unchanged = preserveUnchanged && s2Firearm &&
                               string.Equals(prevS2Id, p.Slot2WeaponId, StringComparison.Ordinal) &&
                               string.Equals(prevS2Ammo, p.Slot2AmmoItemId, StringComparison.Ordinal);

            p.Slot1FireMode = s1Firearm
                ? (s1Unchanged
                    ? catalog.BuildWeaponStatsSnapshot(p.Slot1WeaponId, p.Slot1Attachments, p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity).NormalizeFireMode(prevS1Mode)
                    : ResolveDefaultFireMode(p.Slot1WeaponId, catalog))
                : WeaponFireMode.Semi;
            p.Slot2FireMode = s2Firearm
                ? (s2Unchanged
                    ? catalog.BuildWeaponStatsSnapshot(p.Slot2WeaponId, p.Slot2Attachments, p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity).NormalizeFireMode(prevS2Mode)
                    : ResolveDefaultFireMode(p.Slot2WeaponId, catalog))
                : WeaponFireMode.Semi;

            // Two-pass allocation: unchanged firearm slots reserve their existing rounds first,
            // then newly equipped firearm slots draw only from remaining BackpackGrid ammo.
            var allocatedByCaliber = new Dictionary<string, int>(StringComparer.Ordinal);
            p.Slot1AmmoInMag = 0;
            p.Slot2AmmoInMag = 0;

            if (s1Unchanged)
            {
                p.Slot1AmmoInMag = PreserveSlotMagazineWithinBackpack(
                    effectiveLoadout, p.Slot1WeaponId, p.Slot1Attachments, p.Slot1AmmoItemId, prevS1Mag, p.ProgressionModifiers, catalog, allocatedByCaliber);
            }

            if (s2Unchanged)
            {
                p.Slot2AmmoInMag = PreserveSlotMagazineWithinBackpack(
                    effectiveLoadout, p.Slot2WeaponId, p.Slot2Attachments, p.Slot2AmmoItemId, prevS2Mag, p.ProgressionModifiers, catalog, allocatedByCaliber);
            }

            if (s1Firearm && !s1Unchanged)
            {
                p.Slot1AmmoInMag = AllocateSlotMagazineFromBackpack(
                    effectiveLoadout, p.Slot1WeaponId, p.Slot1Attachments, p.Slot1AmmoItemId, p.ProgressionModifiers, catalog, allocatedByCaliber);
            }

            if (s2Firearm && !s2Unchanged)
            {
                p.Slot2AmmoInMag = AllocateSlotMagazineFromBackpack(
                    effectiveLoadout, p.Slot2WeaponId, p.Slot2Attachments, p.Slot2AmmoItemId, p.ProgressionModifiers, catalog, allocatedByCaliber);
            }

            bool s1Has = !string.IsNullOrEmpty(p.Slot1WeaponId);
            bool s2Has = !string.IsNullOrEmpty(p.Slot2WeaponId);
            if (activeSlotIndex == 2)
            {
                p.ActiveSlotIndex = 2;
            }
            else if (activeSlotIndex == 0 && s1Has)
            {
                p.ActiveSlotIndex = 0;
            }
            else if (activeSlotIndex == 1 && s2Has)
            {
                p.ActiveSlotIndex = 1;
            }
            else if (s1Has)
            {
                p.ActiveSlotIndex = 0;
            }
            else if (s2Has)
            {
                p.ActiveSlotIndex = 1;
            }
            else
            {
                p.ActiveSlotIndex = 2;
            }

            bool activeSlotModified = !preserveUnchanged ||
                                      prevActiveSlot != p.ActiveSlotIndex ||
                                      (p.ActiveSlotIndex == 0 && (!s1Unchanged || prevS1Att != p.Slot1Attachments)) ||
                                      (p.ActiveSlotIndex == 1 && (!s2Unchanged || prevS2Att != p.Slot2Attachments));
            if (activeSlotModified)
            {
                ClearParticipantReloadState(p);
                p.NextAllowedAttackTimeSeconds = 0.0;
                p.BurstShotsRemaining = 0;
                p.SustainedFireBloomDegrees = 0f;
            }

            if (baseMaxHealth.HasValue && p.LifeState == PlayerLifeState.Alive)
            {
                ApplyBaseMaxHealthPreservingBonus(p, baseMaxHealth.Value);
            }

            if (isInitialRegistration)
            {
                p.HasCompletedInitialRegistration = true;
            }

            p.SyncLegacySlotViews(catalog);
            return p;
        }

        private static int PreserveSlotMagazineWithinBackpack(
            ActiveRaidLoadout loadout,
            string weaponId,
            WeaponAttachmentFlags attachments,
            string ammoItemId,
            int previousMag,
            PlayerProgressionModifiers mods,
            WeaponCatalogConfig catalog,
            Dictionary<string, int> allocatedByCaliber)
        {
            if (loadout == null || string.IsNullOrWhiteSpace(ammoItemId))
            {
                return 0;
            }

            int totalOwned = Math.Max(0, loadout.BackpackGrid.GetCount(ammoItemId));
            int alreadyAllocated = allocatedByCaliber.TryGetValue(ammoItemId, out int used) ? used : 0;
            int available = Math.Max(0, totalOwned - alreadyAllocated);
            WeaponStatsSnapshot snap = catalog.BuildWeaponStatsSnapshot(weaponId, attachments, mods ?? PlayerProgressionModifiers.Identity);
            int magCap = Math.Max(1, snap.MagazineCapacity);
            int kept = Math.Clamp(Math.Max(0, previousMag), 0, Math.Min(magCap, available));
            allocatedByCaliber[ammoItemId] = alreadyAllocated + kept;
            return kept;
        }

        public void ReconcileParticipantAmmoWithBackpack(ulong clientId, string ammoItemId, WeaponCatalogConfig catalog = null)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            p?.ReconcileDualSlotAmmoWithBackpack(ammoItemId, catalog);
        }

        public void MarkParticipantEnteredCombatOrLoot(ulong clientId)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p != null)
            {
                p.HasEnteredCombatOrLoot = true;
            }
        }

        public void MarkParticipantCompletedActiveRaidResync(ulong clientId)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p != null)
            {
                p.HasCompletedActiveRaidResync = true;
            }
        }

        public bool SwitchParticipantSlot(ulong clientId, byte targetSlotIndex, WeaponCatalogConfig weaponCatalog = null)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || !p.CanMoveAndAct || p.IsUsingItem)
            {
                return false;
            }

            if (targetSlotIndex == 0)
            {
                if (string.IsNullOrEmpty(p.Slot1WeaponId))
                {
                    return false;
                }
            }
            else if (targetSlotIndex == 1)
            {
                if (string.IsNullOrEmpty(p.Slot2WeaponId))
                {
                    return false;
                }
            }
            else if (targetSlotIndex != 2)
            {
                return false;
            }

            if (p.ActiveSlotIndex != targetSlotIndex)
            {
                ClearParticipantReloadState(p);
                p.BurstShotsRemaining = 0;
                p.SustainedFireBloomDegrees = 0f;
                p.ActiveSlotIndex = targetSlotIndex;
                p.SyncLegacySlotViews(weaponCatalog);
            }

            return true;
        }

        public bool SetParticipantFlashlight(ulong clientId, bool isOn)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null)
            {
                return false;
            }

            p.IsFlashlightOn = isOn && p.LifeState == PlayerLifeState.Alive;
            return p.IsFlashlightOn;
        }

        private static string ResolveWeaponAmmoItemId(string weaponId, string explicitAmmo, WeaponCatalogConfig catalog)
        {
            if (!string.IsNullOrWhiteSpace(explicitAmmo))
            {
                return explicitAmmo.Trim();
            }

            if (!string.IsNullOrWhiteSpace(weaponId) && catalog.TryGetWeapon(weaponId, out WeaponDefinition def) && !string.IsNullOrWhiteSpace(def.AmmoItemId))
            {
                return def.AmmoItemId;
            }

            return "ammo_9mm";
        }

        private static int AllocateSlotMagazineFromBackpack(
            ActiveRaidLoadout loadout,
            string weaponId,
            WeaponAttachmentFlags attachments,
            string ammoItemId,
            PlayerProgressionModifiers mods,
            WeaponCatalogConfig catalog,
            Dictionary<string, int> allocatedByCaliber)
        {
            if (loadout == null || string.IsNullOrWhiteSpace(ammoItemId))
            {
                return 0;
            }

            int totalOwned = Math.Max(0, loadout.BackpackGrid.GetCount(ammoItemId));
            int alreadyAllocated = allocatedByCaliber.TryGetValue(ammoItemId, out int used) ? used : 0;
            int available = Math.Max(0, totalOwned - alreadyAllocated);
            WeaponStatsSnapshot snap = catalog.BuildWeaponStatsSnapshot(weaponId, attachments, mods ?? PlayerProgressionModifiers.Identity);
            int magCap = Math.Max(1, snap.MagazineCapacity);
            int loaded = Math.Min(magCap, available);
            allocatedByCaliber[ammoItemId] = alreadyAllocated + loaded;
            return loaded;
        }

        private static void ApplyBaseMaxHealthPreservingBonus(CoopRaidParticipantState p, float baseMaxHealth)
        {
            float oldMax = p.MaxHealth;
            int newBase = Math.Max(1, (int)Math.Round(SimMath.SanitizeFinite(baseMaxHealth, p.BaseMaxHealth), MidpointRounding.AwayFromZero));
            int bonus = (p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity).MaxHpBonus;
            float newMax = Math.Max(1f, newBase + bonus);
            bool wasFull = p.Health >= oldMax - 0.01f;
            p.BaseMaxHealth = newBase;
            p.MaxHealth = newMax;
            p.Health = wasFull ? newMax : Math.Min(p.Health, newMax);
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

            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            if (!string.IsNullOrWhiteSpace(displayName))
            {
                p.DisplayName = CoopJoinRequest.SanitizeName(displayName);
            }

            if (loadout != null)
            {
                p.Loadout = loadout;
                p.Slot1WeaponId = loadout.Slot1WeaponId ?? string.Empty;
                p.Slot2WeaponId = loadout.Slot2WeaponId ?? string.Empty;
                bool s1Firearm = CoopRaidParticipantState.IsSlotWeaponFirearm(p.Slot1WeaponId, loadout, 0, catalog);
                bool s2Firearm = CoopRaidParticipantState.IsSlotWeaponFirearm(p.Slot2WeaponId, loadout, 1, catalog);
                p.Slot1Attachments = s1Firearm ? loadout.Slot1Attachments : WeaponAttachmentFlags.None;
                p.Slot2Attachments = s2Firearm ? loadout.Slot2Attachments : WeaponAttachmentFlags.None;
                p.Slot1AmmoItemId = s1Firearm ? ResolveWeaponAmmoItemId(p.Slot1WeaponId, loadout.Slot1AmmoItemId, catalog) : string.Empty;
                p.Slot2AmmoItemId = s2Firearm ? ResolveWeaponAmmoItemId(p.Slot2WeaponId, loadout.Slot2AmmoItemId, catalog) : string.Empty;
                p.Slot1FireMode = s1Firearm ? ResolveDefaultFireMode(p.Slot1WeaponId, catalog) : WeaponFireMode.Semi;
                p.Slot2FireMode = s2Firearm ? ResolveDefaultFireMode(p.Slot2WeaponId, catalog) : WeaponFireMode.Semi;
                p.NextAllowedAttackTimeSeconds = 0.0;
                p.BurstShotsRemaining = 0;

                if (equippedWeaponIndex.HasValue)
                {
                    byte req = equippedWeaponIndex.Value;
                    if (req == 2) p.ActiveSlotIndex = 2;
                    else if (req == 1) p.ActiveSlotIndex = s2Firearm ? (byte)1 : (s1Firearm ? (byte)0 : (byte)2);
                    else p.ActiveSlotIndex = (!string.IsNullOrEmpty(p.Slot1WeaponId) && !s1Firearm) ? (byte)0 : ((!string.IsNullOrEmpty(p.Slot2WeaponId) && !s2Firearm) ? (byte)1 : (!string.IsNullOrEmpty(p.Slot1WeaponId) ? (byte)0 : (!string.IsNullOrEmpty(p.Slot2WeaponId) ? (byte)1 : (byte)2)));
                }
                else
                {
                    p.ActiveSlotIndex = s2Firearm ? (byte)1 : (s1Firearm ? (byte)0 : (!string.IsNullOrEmpty(p.Slot1WeaponId) ? (byte)0 : (byte)2));
                }

                int viewSlot = p.GetFirearmViewSlotIndex(catalog);
                if (viewSlot == 0) p.Slot1AmmoInMag = Math.Max(0, ammoInMag);
                else if (viewSlot == 1) p.Slot2AmmoInMag = Math.Max(0, ammoInMag);
                p.UsesLoadoutBackedAmmo = false;
                p.AmmoInMag = Math.Max(0, ammoInMag);
                p.AmmoReserve = Math.Max(0, ammoReserve);
                p.SyncLegacySlotViews(catalog);
            }
            else
            {
                if (equippedWeaponIndex.HasValue)
                {
                    byte req = equippedWeaponIndex.Value;
                    if (req == 2) p.ActiveSlotIndex = 2;
                    else if (req == 1) p.ActiveSlotIndex = CoopRaidParticipantState.IsSlotWeaponFirearm(p.Slot2WeaponId, p.Loadout, 1, catalog) ? (byte)1 : (CoopRaidParticipantState.IsSlotWeaponFirearm(p.Slot1WeaponId, p.Loadout, 0, catalog) ? (byte)0 : p.ActiveSlotIndex);
                    else p.ActiveSlotIndex = !CoopRaidParticipantState.IsSlotWeaponFirearm(p.Slot1WeaponId, p.Loadout, 0, catalog) && !string.IsNullOrEmpty(p.Slot1WeaponId) ? (byte)0 : p.ActiveSlotIndex;
                }

                int viewSlot = p.GetFirearmViewSlotIndex(catalog);
                if (viewSlot == 0) p.Slot1AmmoInMag = Math.Max(0, ammoInMag);
                else if (viewSlot == 1) p.Slot2AmmoInMag = Math.Max(0, ammoInMag);
                p.UsesLoadoutBackedAmmo = false;
                p.AmmoInMag = Math.Max(0, ammoInMag);
                p.AmmoReserve = Math.Max(0, ammoReserve);
                p.SyncLegacySlotViews(catalog);
            }

            if (maxHealthOverride.HasValue && p.LifeState == PlayerLifeState.Alive)
            {
                ApplyBaseMaxHealthPreservingBonus(p, maxHealthOverride.Value);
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
        public bool TryUseConsumableItem(
            ulong clientId,
            string itemId,
            out string feedbackDe,
            bool fromSecure = false,
            string instanceId = null)
        {
            feedbackDe = string.Empty;
            CoopRaidParticipantState p = GetParticipant(clientId);
            bool explicitContainer = fromSecure || !string.IsNullOrWhiteSpace(instanceId);
            if (!TryValidateConsumableItem(p, itemId, out ItemDefinition def, out feedbackDe, fromSecure, instanceId, explicitContainer))
            {
                return false;
            }

            if (def.CuresInfection)
            {
                if (!ConsumeValidatedConsumable(p.Loadout, def.Id, fromSecure, instanceId, explicitContainer))
                {
                    feedbackDe = $"Kein {def.DisplayName} im Inventar.";
                    return false;
                }

                p.Infection.ForceCureFromExternalConsumption();
                p.HasEnteredCombatOrLoot = true;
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

            if (!ConsumeValidatedConsumable(p.Loadout, def.Id, fromSecure, instanceId, explicitContainer))
            {
                feedbackDe = $"Kein {def.DisplayName} im Inventar.";
                return false;
            }

            p.HasEnteredCombatOrLoot = true;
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

        public bool TryStartTimedConsumableItem(
            ulong clientId,
            string itemId,
            out string feedbackDe,
            bool fromSecure = false,
            string instanceId = null)
        {
            feedbackDe = string.Empty;
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p != null && p.IsUsingItem)
            {
                feedbackDe = "Anwendung läuft bereits...";
                return false;
            }

            bool explicitContainer = fromSecure || !string.IsNullOrWhiteSpace(instanceId);
            if (!TryValidateConsumableItem(p, itemId, out ItemDefinition def, out feedbackDe, fromSecure, instanceId, explicitContainer))
            {
                return false;
            }

            PlayerProgressionModifiers mods = p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity;
            float effectiveDuration = def.UseDurationSeconds * mods.ItemUseDurationMultiplier;
            if (effectiveDuration <= 0.001f)
            {
                return TryUseConsumableItem(clientId, def.Id, out feedbackDe, fromSecure, instanceId);
            }

            ClearParticipantReloadState(p);
            p.HasEnteredCombatOrLoot = true;
            p.IsUsingItem = true;
            p.UsingItemId = def.Id;
            p.UsingItemFromSecure = fromSecure;
            p.UsingItemInstanceId = instanceId ?? string.Empty;
            p.UsingItemExplicitContainer = explicitContainer;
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
                    bool fromSecure = p.UsingItemFromSecure;
                    string instanceId = p.UsingItemInstanceId;
                    bool explicitContainer = p.UsingItemExplicitContainer;
                    ClearParticipantItemUseState(p);
                    if (TryUseConsumableItem(p.ClientId, itemId, out string fb, fromSecure || (explicitContainer && fromSecure), explicitContainer && !string.IsNullOrWhiteSpace(instanceId) ? instanceId : null))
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
            out string feedbackDe,
            bool fromSecure = false,
            string instanceId = null,
            bool explicitContainer = false)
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

            if (!string.IsNullOrWhiteSpace(instanceId))
            {
                InventoryGrid grid = fromSecure ? p.Loadout.SecureGrid : p.Loadout.BackpackGrid;
                GridItemPlacement placed = grid.FindByInstanceId(instanceId);
                if (placed != null)
                {
                    if (!string.Equals(placed.ItemId, def.Id, StringComparison.Ordinal) || placed.Quantity <= 0)
                    {
                        feedbackDe = $"Kein {def.DisplayName} im gewählten Container.";
                        return false;
                    }
                }
                else if (grid.GetCount(def.Id) <= 0)
                {
                    // Client-sent GUIDs differ from Host GUIDs; fall back to itemId inside the requested container only.
                    feedbackDe = $"Kein {def.DisplayName} im gewählten Container.";
                    return false;
                }
            }
            else if (explicitContainer && fromSecure)
            {
                if (p.Loadout.SecureGrid.GetCount(def.Id) <= 0)
                {
                    feedbackDe = $"Kein {def.DisplayName} im Sicherungscontainer.";
                    return false;
                }
            }
            else if (p.Loadout.GetTotalCount(def.Id) <= 0)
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
            RecordParticipantKill(clientId, isRaider: false, isHeadshot: false);
        }

        public void RecordParticipantKill(ulong clientId, bool isRaider, bool isHeadshot)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null)
            {
                return;
            }

            p.Kills++;
            if (isRaider)
            {
                p.RaiderKills++;
            }
            else
            {
                p.ZombieKills++;
            }

            if (isHeadshot)
            {
                p.HeadshotKills++;
            }
        }

        private static bool ConsumeValidatedConsumable(
            ActiveRaidLoadout loadout,
            string itemId,
            bool fromSecure,
            string instanceId,
            bool explicitContainer)
        {
            if (loadout == null)
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(instanceId))
            {
                if (loadout.TryConsumeInstance(instanceId, fromSecure, 1))
                {
                    return true;
                }

                // Client-sent GUIDs do not match Host GUIDs; fall back to itemId strictly within the requested container.
                InventoryGrid grid = fromSecure ? loadout.SecureGrid : loadout.BackpackGrid;
                if (grid != null && grid.TryRemoveByItemId(itemId, 1))
                {
                    loadout.SyncLegacyMirrors();
                    return true;
                }

                return false;
            }

            if (explicitContainer && fromSecure)
            {
                if (loadout.SecureGrid.TryRemoveByItemId(itemId, 1))
                {
                    loadout.SyncLegacyMirrors();
                    return true;
                }

                return false;
            }

            return loadout.TryConsumeItemFromAnyContainer(itemId, 1);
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
            if (applied > 0f)
            {
                p.HasEnteredCombatOrLoot = true;
            }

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
            p.ExtractionState?.CancelExtraction();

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

        public const float ReviveServerHeartbeatTimeoutSeconds = 0.6f;

        /// <summary>
        /// Server-authoritative revive step that derives elapsed hold time strictly from server clock delta
        /// (blocking instant-complete RPC spam) and cancels stale revives if no heartbeat arrives within
        /// <see cref="ReviveServerHeartbeatTimeoutSeconds"/>.
        /// </summary>
        public CoopReviveStepResult TickReviveHoldServerAuthoritative(
            ulong rescuerClientId,
            ulong targetClientId,
            float serverNowSeconds)
        {
            float distance = GetDistanceMeters(rescuerClientId, targetClientId);
            return TickReviveHoldServerAuthoritative(rescuerClientId, targetClientId, serverNowSeconds, distance);
        }

        public CoopReviveStepResult TickReviveHoldServerAuthoritative(
            ulong rescuerClientId,
            ulong targetClientId,
            float serverNowSeconds,
            float distanceMeters)
        {
            if (!SimMath.IsFinite(serverNowSeconds))
            {
                return new CoopReviveStepResult(CoopReviveStepStatus.Failed, 0f, "INVALID_SERVER_TIME");
            }

            CoopRaidParticipantState target = GetParticipant(targetClientId);
            double serverDt = 0.0;
            if (target != null && target.ActiveReviverClientId == rescuerClientId && target.LastReviveAdvanceServerTime > 0f)
            {
                float rawDelta = serverNowSeconds - target.LastReviveAdvanceServerTime;
                if (rawDelta > ReviveServerHeartbeatTimeoutSeconds)
                {
                    target.ActiveReviverClientId = CoopRaidParticipantState.NoReviverClientId;
                    target.ReviveProgress01 = 0f;
                    target.LastReviveAdvanceServerTime = 0f;
                    return new CoopReviveStepResult(CoopReviveStepStatus.Failed, 0f, "REVIVE_HEARTBEAT_TIMEOUT");
                }

                serverDt = rawDelta > 0f ? rawDelta : 0.0;
            }

            CoopReviveStepResult res = TryStartOrHoldRevive(rescuerClientId, targetClientId, serverDt, distanceMeters);
            if (target != null)
            {
                if (res.Status == CoopReviveStepStatus.InProgress)
                {
                    target.LastReviveAdvanceServerTime = Math.Max(0.0001f, serverNowSeconds);
                }
                else
                {
                    target.LastReviveAdvanceServerTime = 0f;
                }
            }

            return res;
        }

        public int CancelStaleRevives(float serverNowSeconds, float timeoutSeconds = ReviveServerHeartbeatTimeoutSeconds)
        {
            if (!SimMath.IsFinite(serverNowSeconds))
            {
                return 0;
            }

            float safeTimeout = Math.Max(0.05f, SimMath.SanitizeFinite(timeoutSeconds, ReviveServerHeartbeatTimeoutSeconds));
            int cancelled = 0;
            for (int i = 0; i < _participants.Count; i++)
            {
                CoopRaidParticipantState p = _participants[i];
                if (p.HasActiveReviver &&
                    p.LastReviveAdvanceServerTime > 0f &&
                    (serverNowSeconds - p.LastReviveAdvanceServerTime) > safeTimeout)
                {
                    p.ActiveReviverClientId = CoopRaidParticipantState.NoReviverClientId;
                    p.ReviveProgress01 = 0f;
                    p.LastReviveAdvanceServerTime = 0f;
                    cancelled++;
                }
            }

            return cancelled;
        }

        /// <summary>
        /// MS3-02: Stamps server heartbeat on host-local revive holds so CancelStaleRevives
        /// cleanly recovers if host opens a modal or loses focus mid-revive.
        /// </summary>
        public void StampReviveHeartbeat(ulong rescuerClientId, ulong targetClientId, float serverNowSeconds)
        {
            if (!SimMath.IsFinite(serverNowSeconds) || serverNowSeconds <= 0f)
            {
                return;
            }

            CoopRaidParticipantState target = GetParticipant(targetClientId);
            if (target != null &&
                target.LifeState == PlayerLifeState.Downed &&
                target.ActiveReviverClientId == rescuerClientId)
            {
                target.LastReviveAdvanceServerTime = Math.Max(0.0001f, serverNowSeconds);
            }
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
                    target.LastReviveAdvanceServerTime = 0f;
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
                target.LastReviveAdvanceServerTime = 0f;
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
                target.LastReviveAdvanceServerTime = 0f;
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
                    p.LastReviveAdvanceServerTime = 0f;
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

        /// <summary>
        /// Emits periodic Walk/Sprint/Crouch footstep noise events for a remote participant on the Host,
        /// scaled by <see cref="PlayerProgressionModifiers.MovementNoiseRadiusMultiplier"/> and
        /// <see cref="PlayerProgressionModifiers.CrouchNoiseRadiusMultiplier"/>.
        /// </summary>
        public bool StepRemoteFootstepNoise(
            ulong clientId,
            float dt,
            float horizontalSpeedMps,
            bool isCrouching,
            bool isSprinting,
            bool isGrounded,
            out NoiseSourceType noiseType,
            out float noiseRadiusMeters,
            CombatAndNoiseConfig combatConfig = null)
        {
            noiseType = NoiseSourceType.FootstepWalk;
            noiseRadiusMeters = 0f;

            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || !p.CanMoveAndAct || !isGrounded ||
                !SimMath.IsFinite(dt) || dt <= 0f ||
                !SimMath.IsFinite(horizontalSpeedMps) || horizontalSpeedMps < 0.25f)
            {
                if (p != null)
                {
                    p.FootstepNoiseAccumulatorSeconds = 0f;
                }

                return false;
            }

            CombatAndNoiseConfig cfg = combatConfig ?? CombatAndNoiseConfig.Default();
            float interval = Math.Max(0.15f, cfg.FootstepNoiseIntervalSeconds);
            p.FootstepNoiseAccumulatorSeconds += dt;
            if (p.FootstepNoiseAccumulatorSeconds < interval)
            {
                return false;
            }

            p.FootstepNoiseAccumulatorSeconds -= interval;
            PlayerProgressionModifiers mods = p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity;
            float moveMul = mods.MovementNoiseRadiusMultiplier * (isCrouching ? mods.CrouchNoiseRadiusMultiplier : 1.0f);
            if (isSprinting && !isCrouching)
            {
                noiseType = NoiseSourceType.FootstepSprint;
                noiseRadiusMeters = cfg.SprintNoiseRadiusMeters * moveMul;
            }
            else
            {
                noiseType = NoiseSourceType.FootstepWalk;
                noiseRadiusMeters = cfg.WalkNoiseRadiusMeters * moveMul;
            }

            return true;
        }

        public CoopRaidTickResult Tick(
            double deltaSeconds,
            float armStaminaRegenPerSecond = 20.0f,
            float? serverNowSeconds = null)
        {
            if (serverNowSeconds.HasValue)
            {
                CancelStaleRevives(serverNowSeconds.Value);
            }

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
                    SurvivalTickResult surv = p.Survival.TickRemoteParticipant(
                        safeDt,
                        p.Loadout,
                        p.Infection,
                        _itemsConfig,
                        weaponCatalog,
                        isSprinting: p.IsSprinting);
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

        /// <summary>
        /// Mirrors an authoritative replicated life state on a client-side spectator mirror without going through
        /// damage/revive distance or rescuer-alive rules (which fail when the local observer is Dead/Extracted).
        /// </summary>
        public bool ApplyReplicatedLifeState(ulong clientId, PlayerLifeState lifeState, bool isInfected = false)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null)
            {
                return false;
            }

            if (lifeState == PlayerLifeState.Alive)
            {
                p.LifeState = PlayerLifeState.Alive;
                if (p.Health <= 0.001f)
                {
                    p.Health = Math.Min(p.MaxHealth, Config.ReviveRestoredHealth);
                }
                p.BleedoutRemainingSeconds = 0f;
                p.ActiveReviverClientId = CoopRaidParticipantState.NoReviverClientId;
                p.ReviveProgress01 = 0f;
                p.Outcome = CoopPlayerRaidOutcome.InRaid;
                return true;
            }

            if (lifeState == PlayerLifeState.Downed)
            {
                p.LifeState = PlayerLifeState.Downed;
                p.Health = 0f;
                if (p.BleedoutRemainingSeconds <= 0f)
                {
                    p.BleedoutRemainingSeconds = Config.BleedoutDurationSeconds;
                }
                p.ExtractionState?.CancelExtraction();
                p.Outcome = CoopPlayerRaidOutcome.InRaid;
                return true;
            }

            if (lifeState == PlayerLifeState.Extracted)
            {
                p.LifeState = PlayerLifeState.Extracted;
                p.BleedoutRemainingSeconds = 0f;
                p.ExtractionState?.CancelExtraction();
                p.Outcome = isInfected ? CoopPlayerRaidOutcome.ExtractedInfected : CoopPlayerRaidOutcome.Extracted;
                return true;
            }

            p.LifeState = PlayerLifeState.Dead;
            p.Health = 0f;
            p.BleedoutRemainingSeconds = 0f;
            p.ExtractionState?.CancelExtraction();
            if (p.Outcome == CoopPlayerRaidOutcome.InRaid || p.Outcome == CoopPlayerRaidOutcome.InLobby)
            {
                p.Outcome = CoopPlayerRaidOutcome.Died;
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

            p.IsDisconnected = true;
            p.ExtractionState?.CancelExtraction();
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
                p.IsFlashlightOn = false;
                p.ReportedIsGrounded = true;
                p.ActiveReviverClientId = CoopRaidParticipantState.NoReviverClientId;
                p.ReviveProgress01 = 0f;
                p.LastReviveAdvanceServerTime = 0f;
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
            WeaponCatalogConfig weaponCatalog = null,
            bool clearEmpty = false)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || p.LifeState != PlayerLifeState.Alive)
            {
                return false;
            }

            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            byte prevSlot = p.EquippedWeaponIndex;
            string prevFirearm = p.ActiveFirearmWeaponId;

            if (clearEmpty)
            {
                p.ActiveMeleeWeaponId = string.IsNullOrWhiteSpace(meleeWeaponId) ? string.Empty : meleeWeaponId.Trim();
                p.ActiveFirearmWeaponId = string.IsNullOrWhiteSpace(firearmWeaponId) ? string.Empty : firearmWeaponId.Trim();
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(meleeWeaponId))
                {
                    p.ActiveMeleeWeaponId = meleeWeaponId.Trim();
                }

                if (!string.IsNullOrWhiteSpace(firearmWeaponId))
                {
                    p.ActiveFirearmWeaponId = firearmWeaponId.Trim();
                }
            }

            // Mirror legacy melee/firearm update into dual-slot fields so both views stay aligned.
            bool s1IsFirearm = CoopRaidParticipantState.IsSlotWeaponFirearm(p.Slot1WeaponId, p.Loadout, 0, catalog);
            bool s2IsFirearm = CoopRaidParticipantState.IsSlotWeaponFirearm(p.Slot2WeaponId, p.Loadout, 1, catalog);
            int meleeSlot = (!string.IsNullOrEmpty(p.Slot1WeaponId) && !s1IsFirearm) ? 0
                : ((!string.IsNullOrEmpty(p.Slot2WeaponId) && !s2IsFirearm) ? 1 : 0);
            int firearmSlot = s2IsFirearm ? 1 : (s1IsFirearm ? 0 : (meleeSlot == 0 ? 1 : 0));

            if (meleeSlot == 0)
            {
                p.Slot1WeaponId = p.ActiveMeleeWeaponId ?? string.Empty;
                p.Slot1Attachments = WeaponAttachmentFlags.None;
                p.Slot1AmmoItemId = string.Empty;
            }
            else
            {
                p.Slot2WeaponId = p.ActiveMeleeWeaponId ?? string.Empty;
                p.Slot2Attachments = WeaponAttachmentFlags.None;
                p.Slot2AmmoItemId = string.Empty;
            }

            if (firearmSlot == 0)
            {
                p.Slot1WeaponId = p.ActiveFirearmWeaponId ?? string.Empty;
                p.Slot1Attachments = string.IsNullOrEmpty(p.Slot1WeaponId) ? WeaponAttachmentFlags.None : attachments;
                p.Slot1AmmoItemId = string.IsNullOrEmpty(p.Slot1WeaponId) ? string.Empty : ResolveWeaponAmmoItemId(p.Slot1WeaponId, p.Slot1AmmoItemId, catalog);
            }
            else
            {
                p.Slot2WeaponId = p.ActiveFirearmWeaponId ?? string.Empty;
                p.Slot2Attachments = string.IsNullOrEmpty(p.Slot2WeaponId) ? WeaponAttachmentFlags.None : attachments;
                p.Slot2AmmoItemId = string.IsNullOrEmpty(p.Slot2WeaponId) ? string.Empty : ResolveWeaponAmmoItemId(p.Slot2WeaponId, p.Slot2AmmoItemId, catalog);
            }

            p.ActiveAttachments = string.IsNullOrEmpty(p.ActiveFirearmWeaponId) ? WeaponAttachmentFlags.None : attachments;
            p.EquippedWeaponIndex = equippedWeaponIndex;
            if (equippedWeaponIndex == 2)
            {
                p.ActiveSlotIndex = 2;
            }
            else if (equippedWeaponIndex == 1 && !string.IsNullOrEmpty(p.ActiveFirearmWeaponId))
            {
                p.ActiveSlotIndex = (byte)firearmSlot;
            }
            else if (equippedWeaponIndex == 0 && !string.IsNullOrEmpty(p.ActiveMeleeWeaponId))
            {
                p.ActiveSlotIndex = (byte)meleeSlot;
            }
            else
            {
                p.ActiveSlotIndex = 2;
            }

            if (!string.Equals(prevFirearm, p.ActiveFirearmWeaponId, StringComparison.Ordinal))
            {
                ClearParticipantReloadState(p);
                WeaponFireMode defMode = ResolveDefaultFireMode(p.ActiveFirearmWeaponId, catalog);
                p.ActiveFireMode = defMode;
                if (firearmSlot == 0) p.Slot1FireMode = defMode;
                else p.Slot2FireMode = defMode;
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
        /// Host-authoritative in-raid weapon modding against <see cref="CoopRaidParticipantState.Loadout"/>:
        /// enforces <c>CanMoveAndAct &amp;&amp; !IsUsingItem</c>, verifies mod ownership &amp; consumes/returns mod items
        /// through <see cref="WeaponModdingService"/>, cancels active reload on the affected equipped slot,
        /// returns magazine overflow to reserve/BackpackGrid without trusting any client-reported ammo total,
        /// and keeps Dual-Slot views synchronized.
        /// </summary>
        public bool TryApplyClientModChangeAuthoritative(
            ulong clientId,
            RaidModWeaponTarget target,
            string weaponPlacementId,
            string modItemId,
            bool attach,
            bool modInSecure,
            WeaponCatalogConfig catalog,
            ItemsAndLoadoutsConfig itemsCfg,
            out RaidWeaponModdingActionResult result,
            string targetWeaponId = null,
            WeaponAttachmentFlags targetPriorAttachments = WeaponAttachmentFlags.None)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            if (p == null || !p.CanMoveAndAct || p.Loadout == null)
            {
                result = new RaidWeaponModdingActionResult(
                    false,
                    WeaponModFailureReason.BlockedWhileDeadOrDowned,
                    "Modding ist im aktuellen Zustand nicht möglich.",
                    string.Empty,
                    target,
                    weaponPlacementId,
                    WeaponAttachmentFlags.None);
                return false;
            }

            if (p.IsUsingItem)
            {
                result = new RaidWeaponModdingActionResult(
                    false,
                    WeaponModFailureReason.BlockedWhileUsingItem,
                    "Während einer laufenden Item-Anwendung ist Modding gesperrt.",
                    string.Empty,
                    target,
                    weaponPlacementId,
                    WeaponAttachmentFlags.None);
                return false;
            }

            WeaponCatalogConfig effectiveCatalog = catalog ?? WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig effectiveItems = itemsCfg ?? _itemsConfig;

            string resolvedWeaponPlacementId = weaponPlacementId;
            if ((target == RaidModWeaponTarget.BackpackItem || target == RaidModWeaponTarget.SecureItem) &&
                !string.IsNullOrWhiteSpace(targetWeaponId))
            {
                InventoryGrid targetGrid = target == RaidModWeaponTarget.SecureItem
                    ? p.Loadout.SecureGrid
                    : p.Loadout.BackpackGrid;
                if (targetGrid != null && targetGrid.FindByInstanceId(resolvedWeaponPlacementId) == null)
                {
                    string normalizedWid = targetWeaponId.Trim();
                    GridItemPlacement fallback = null;
                    for (int i = 0; i < targetGrid.Placements.Count; i++)
                    {
                        GridItemPlacement cand = targetGrid.Placements[i];
                        if (cand.Quantity <= 0 || !string.Equals(cand.ItemId, normalizedWid, StringComparison.Ordinal))
                        {
                            continue;
                        }

                        if (cand.Attachments == targetPriorAttachments)
                        {
                            fallback = cand;
                            break;
                        }

                        if (fallback == null)
                        {
                            fallback = cand;
                        }
                    }

                    if (fallback != null)
                    {
                        resolvedWeaponPlacementId = fallback.InstanceId;
                    }
                }
            }

            if (attach)
            {
                result = WeaponModdingService.TryAttachModToLoadout(
                    p.Loadout,
                    effectiveItems,
                    effectiveCatalog,
                    target,
                    resolvedWeaponPlacementId,
                    modItemId,
                    combatState: null,
                    survivalState: null,
                    isDownedOrDead: false,
                    preferredModInstanceId: null,
                    preferredModFromSecure: modInSecure);
            }
            else
            {
                WeaponAttachmentFlags detachFlag = effectiveCatalog.GetAttachmentFlagForItemId(modItemId);
                result = WeaponModdingService.TryDetachModFromLoadout(
                    p.Loadout,
                    effectiveItems,
                    effectiveCatalog,
                    target,
                    resolvedWeaponPlacementId,
                    detachFlag,
                    combatState: null,
                    survivalState: null,
                    isDownedOrDead: false);
            }

            if (!result.Succeeded)
            {
                return false;
            }

            p.HasEnteredCombatOrLoot = true;

            int affectedSlotIdx = target switch
            {
                RaidModWeaponTarget.EquippedSlot1 => 0,
                RaidModWeaponTarget.EquippedSlot2 => 1,
                RaidModWeaponTarget.EquippedFirearm => p.Loadout.Slot2IsFirearm ? 1 : (p.Loadout.Slot1IsFirearm ? 0 : -1),
                _ => -1
            };

            if (affectedSlotIdx == 0 || affectedSlotIdx == 1)
            {
                WeaponAttachmentFlags updatedFlags = p.Loadout.GetAttachmentsInSlot(affectedSlotIdx);
                if (affectedSlotIdx == 0) p.Slot1Attachments = updatedFlags;
                else p.Slot2Attachments = updatedFlags;

                if (p.ActiveSlotIndex == affectedSlotIdx)
                {
                    ClearParticipantReloadState(p);
                    p.BurstShotsRemaining = 0;
                }

                string slotWeaponId = affectedSlotIdx == 0 ? p.Slot1WeaponId : p.Slot2WeaponId;
                WeaponStatsSnapshot snap = effectiveCatalog.BuildWeaponStatsSnapshot(
                    slotWeaponId,
                    updatedFlags,
                    p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity);
                int newMagCap = Math.Max(1, snap.MagazineCapacity);

                if (affectedSlotIdx == 0 && p.Slot1AmmoInMag > newMagCap)
                {
                    int overflow = p.Slot1AmmoInMag - newMagCap;
                    p.Slot1AmmoInMag = newMagCap;
                    if (!p.UsesLoadoutBackedAmmo) p.AmmoReserve += overflow;
                }
                else if (affectedSlotIdx == 1 && p.Slot2AmmoInMag > newMagCap)
                {
                    int overflow = p.Slot2AmmoInMag - newMagCap;
                    p.Slot2AmmoInMag = newMagCap;
                    if (!p.UsesLoadoutBackedAmmo) p.AmmoReserve += overflow;
                }

                p.SyncLegacySlotViews(effectiveCatalog);
            }

            return true;
        }

        /// <summary>
        /// Issue #111: Host-authoritative validation and application of in-raid firearm attachment updates
        /// sent by a Co-op client. Enforces weapon compatibility, single-mod-per-slot exclusivity, item-use guard,
        /// reload cancellation, and clamps any client-reported ammo total so ammo cannot be spoofed upward.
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
            if (p == null || p.LifeState != PlayerLifeState.Alive || p.IsUsingItem)
            {
                return false;
            }

            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            int slotIdx = p.GetFirearmViewSlotIndex(catalog);
            string firearmId = slotIdx == 0 ? p.Slot1WeaponId : (slotIdx == 1 ? p.Slot2WeaponId : p.ActiveFirearmWeaponId);
            if (string.IsNullOrWhiteSpace(firearmId) ||
                !catalog.TryGetWeapon(firearmId, out WeaponDefinition firearmDef) ||
                firearmDef.Slot != ActiveWeaponSlot.Firearm)
            {
                return false;
            }

            validatedAttachments = catalog.SanitizeAttachmentsForWeapon(firearmId, requestedAttachments);
            if (slotIdx == 0)
            {
                p.Slot1Attachments = validatedAttachments;
                p.Loadout?.SetAttachmentsInSlot(0, validatedAttachments);
            }
            else if (slotIdx == 1)
            {
                p.Slot2Attachments = validatedAttachments;
                p.Loadout?.SetAttachmentsInSlot(1, validatedAttachments);
            }
            else
            {
                p.Loadout?.SetFirearmAttachments(validatedAttachments);
            }

            p.ActiveAttachments = validatedAttachments;
            ClearParticipantReloadState(p);
            p.BurstShotsRemaining = 0;

            WeaponStatsSnapshot snap = catalog.BuildWeaponStatsSnapshot(
                firearmId,
                validatedAttachments,
                p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity);
            newMagCapacity = Math.Max(1, snap.MagazineCapacity);

            if (p.AmmoInMag > newMagCapacity)
            {
                int overflow = p.AmmoInMag - newMagCapacity;
                p.AmmoInMag = newMagCapacity;
                p.AmmoReserve += overflow;
            }

            string ammoId = !string.IsNullOrWhiteSpace(firearmDef.AmmoItemId)
                ? firearmDef.AmmoItemId
                : (p.Loadout != null ? p.Loadout.AmmoItemId : string.Empty);

            int serverKnownTotal = p.UsesLoadoutBackedAmmo && p.Loadout != null && !string.IsNullOrWhiteSpace(ammoId)
                ? p.Loadout.BackpackGrid.GetCount(ammoId)
                : (p.AmmoInMag + p.AmmoReserve);
            int effectiveTotal = p.UsesLoadoutBackedAmmo
                ? serverKnownTotal
                : (reportedBackpackAmmoTotal >= 0 ? Math.Min(reportedBackpackAmmoTotal, serverKnownTotal) : serverKnownTotal);

            int otherMag = 0;
            if (p.UsesLoadoutBackedAmmo && (slotIdx == 0 || slotIdx == 1) && !string.IsNullOrWhiteSpace(ammoId))
            {
                int otherSlot = slotIdx == 0 ? 1 : 0;
                string otherAmmo = otherSlot == 0 ? p.Slot1AmmoItemId : p.Slot2AmmoItemId;
                if (string.Equals(otherAmmo, ammoId, StringComparison.Ordinal))
                {
                    otherMag = otherSlot == 0 ? p.Slot1AmmoInMag : p.Slot2AmmoInMag;
                }
            }

            int clampedForSlot = Math.Max(0, effectiveTotal - otherMag);
            if (p.AmmoInMag > clampedForSlot)
            {
                p.AmmoInMag = clampedForSlot;
            }

            p.AmmoReserve = Math.Max(0, clampedForSlot - p.AmmoInMag);
            if (slotIdx == 0) p.Slot1AmmoInMag = p.AmmoInMag;
            else if (slotIdx == 1) p.Slot2AmmoInMag = p.AmmoInMag;

            if (!p.UsesLoadoutBackedAmmo && p.Loadout != null && !string.IsNullOrWhiteSpace(ammoId))
            {
                p.Loadout.SyncAmmoCount(ammoId, p.AmmoInMag + p.AmmoReserve);
            }

            newAmmoInMag = p.AmmoInMag;
            newAmmoReserve = p.AmmoReserve;
            p.HasEnteredCombatOrLoot = true;
            return true;
        }

        public bool TryCycleFireMode(ulong clientId, WeaponCatalogConfig weaponCatalog, out WeaponFireMode newMode)
        {
            newMode = WeaponFireMode.Semi;
            CoopRaidParticipantState p = GetParticipant(clientId);
            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            if (p == null || !p.CanMoveAndAct || p.EquippedWeaponIndex != 1 || !p.IsActiveSlotFirearm(catalog))
            {
                return false;
            }

            string weaponId = p.GetActiveSlotWeaponId();
            WeaponAttachmentFlags atts = p.GetActiveSlotAttachments();
            WeaponFireMode curRaw = p.GetActiveSlotFireMode();
            WeaponStatsSnapshot snap = catalog.BuildWeaponStatsSnapshot(
                weaponId,
                atts,
                p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity);
            if (!snap.CanToggleFireMode)
            {
                newMode = snap.NormalizeFireMode(curRaw);
                return false;
            }

            WeaponFireMode current = snap.NormalizeFireMode(curRaw);
            WeaponFireMode next = snap.GetNextFireMode(current);
            if (next == current)
            {
                newMode = current;
                return false;
            }

            if (p.ActiveSlotIndex == 0) p.Slot1FireMode = next;
            else p.Slot2FireMode = next;
            p.ActiveFireMode = next;
            p.BurstShotsRemaining = 0;
            newMode = next;
            return true;
        }

        public bool TrySetFireMode(ulong clientId, WeaponFireMode mode, WeaponCatalogConfig weaponCatalog)
        {
            CoopRaidParticipantState p = GetParticipant(clientId);
            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            if (p == null || !p.CanMoveAndAct || p.EquippedWeaponIndex != 1 || !p.IsActiveSlotFirearm(catalog))
            {
                return false;
            }

            string weaponId = p.GetActiveSlotWeaponId();
            WeaponAttachmentFlags atts = p.GetActiveSlotAttachments();
            WeaponStatsSnapshot snap = catalog.BuildWeaponStatsSnapshot(
                weaponId,
                atts,
                p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity);
            if (!snap.SupportsFireMode(mode))
            {
                return false;
            }

            if (p.ActiveSlotIndex == 0) p.Slot1FireMode = mode;
            else p.Slot2FireMode = mode;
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
            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            if (p == null || !p.CanMoveAndAct || p.EquippedWeaponIndex != 1 || !p.IsActiveSlotFirearm(catalog) || p.IsReloading || p.IsUsingItem)
            {
                return false;
            }

            int activeIdx = p.ActiveSlotIndex;
            if (!p.UsesLoadoutBackedAmmo)
            {
                if (activeIdx == 0) p.Slot1AmmoInMag = Math.Max(0, p.AmmoInMag);
                else if (activeIdx == 1) p.Slot2AmmoInMag = Math.Max(0, p.AmmoInMag);
            }

            int availableReserve = p.GetSlotAmmoReserve(activeIdx, catalog);
            if (availableReserve <= 0)
            {
                p.AmmoReserve = 0;
                return false;
            }

            p.AmmoReserve = availableReserve;
            string weaponId = p.GetActiveSlotWeaponId();
            WeaponAttachmentFlags atts = p.GetActiveSlotAttachments();
            int currentMag = activeIdx == 0 ? p.Slot1AmmoInMag : p.Slot2AmmoInMag;
            WeaponStatsSnapshot snap = catalog.BuildWeaponStatsSnapshot(
                weaponId,
                atts,
                p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity);
            int magCap = Math.Max(1, snap.MagazineCapacity);
            if (currentMag >= magCap)
            {
                return false;
            }

            ClearParticipantReloadState(p);
            p.IsReloading = true;
            p.HasEnteredCombatOrLoot = true;
            p.BurstShotsRemaining = 0;

            bool isShotgun = snap.WeaponClass == WeaponClass.Shotgun ||
                             string.Equals(snap.WeaponId, "gun_shotgun_12g", StringComparison.OrdinalIgnoreCase);
            if (isShotgun)
            {
                float scale = Math.Clamp(Math.Max(0.25f, snap.ReloadSeconds) / PlayerCombatState.BaseShotgunReloadSeconds, 0.20f, 4.0f);
                int shellsNeeded = Math.Max(1, Math.Min(magCap - currentMag, availableReserve));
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
            if (p == null || !p.CanMoveAndAct || !p.IsReloading || !p.IsShotgunShellReload || p.EquippedWeaponIndex != 1)
            {
                return false;
            }

            int currentMag = p.UsesLoadoutBackedAmmo ? p.GetActiveSlotAmmoInMag() : p.AmmoInMag;
            if (currentMag < 1)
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

                if (!p.CanMoveAndAct || p.EquippedWeaponIndex != 1 || !p.IsActiveSlotFirearm(catalog))
                {
                    ClearParticipantReloadState(p);
                    continue;
                }

                int activeIdx = p.ActiveSlotIndex;
                if (p.UsesLoadoutBackedAmmo)
                {
                    p.AmmoInMag = p.GetActiveSlotAmmoInMag();
                    p.AmmoReserve = p.GetSlotAmmoReserve(activeIdx, catalog);
                }

                WeaponStatsSnapshot snap = catalog.BuildWeaponStatsSnapshot(
                    p.GetActiveSlotWeaponId(),
                    p.GetActiveSlotAttachments(),
                    p.ProgressionModifiers ?? PlayerProgressionModifiers.Identity);
                int magCap = Math.Max(1, snap.MagazineCapacity);

                if (p.IsShotgunShellReload)
                {
                    if (AdvanceParticipantShotgunReload(p, activeIdx, magCap, dt, catalog, stageEventsOut))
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
                        int availReserve = p.UsesLoadoutBackedAmmo ? p.GetSlotAmmoReserve(activeIdx, catalog) : p.AmmoReserve;
                        int needed = Math.Max(0, magCap - p.AmmoInMag);
                        int loaded = Math.Min(needed, availReserve);
                        p.AmmoInMag += loaded;
                        p.AmmoReserve = Math.Max(0, availReserve - loaded);
                        if (activeIdx == 0) p.Slot1AmmoInMag = p.AmmoInMag;
                        else if (activeIdx == 1) p.Slot2AmmoInMag = p.AmmoInMag;
                        ClearParticipantReloadState(p);
                        completed++;
                    }
                }
            }

            return completed;
        }

        private static bool AdvanceParticipantShotgunReload(
            CoopRaidParticipantState p,
            int activeIdx,
            int magCap,
            float dt,
            WeaponCatalogConfig catalog,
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

                    int availReserve = p.UsesLoadoutBackedAmmo ? p.GetSlotAmmoReserve(activeIdx, catalog) : p.AmmoReserve;
                    if (p.ActiveShotgunReloadPhase == ShotgunReloadPhase.Start)
                    {
                        if (p.AmmoInMag < magCap && availReserve > 0)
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
                        if (p.AmmoInMag < magCap && availReserve > 0)
                        {
                            p.AmmoInMag++;
                            p.AmmoReserve = Math.Max(0, availReserve - 1);
                            if (activeIdx == 0) p.Slot1AmmoInMag = p.AmmoInMag;
                            else if (activeIdx == 1) p.Slot2AmmoInMag = p.AmmoInMag;
                            p.ShotgunShellsInsertedThisReload++;
                            EmitParticipantReloadStage(p, WeaponReloadFoleyStage.ShotgunShell, stageEventsOut);
                            availReserve = p.UsesLoadoutBackedAmmo ? p.GetSlotAmmoReserve(activeIdx, catalog) : p.AmmoReserve;
                        }

                        if (p.AmmoInMag < magCap && availReserve > 0)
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
                int availReserve = p.UsesLoadoutBackedAmmo ? p.GetSlotAmmoReserve(activeIdx, catalog) : p.AmmoReserve;
                int remainingShells = Math.Max(0, Math.Min(magCap - p.AmmoInMag, availReserve));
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
            p.UsingItemInstanceId = string.Empty;
            p.UsingItemFromSecure = false;
            p.UsingItemExplicitContainer = false;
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
            int viewSlot = p.GetFirearmViewSlotIndex();
            if (viewSlot == 0) p.Slot1AmmoInMag = p.AmmoInMag;
            else if (viewSlot == 1) p.Slot2AmmoInMag = p.AmmoInMag;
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
                    p.LastReviveAdvanceServerTime = 0f;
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
