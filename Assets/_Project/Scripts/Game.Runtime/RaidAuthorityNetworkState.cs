using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    public struct CoopPlayerPoseNetData : INetworkSerializable, IEquatable<CoopPlayerPoseNetData>
    {
        public bool Occupied;
        public ulong ClientId;
        public string DisplayName;
        public Vector3 Position;
        public float YawDegrees;
        public int Hp;
        public int MaxHp;
        public bool IsDead;
        public bool IsInfected;
        public bool HasMelee;
        public bool HasFirearm;
        public byte LifeState;
        public byte BleedoutPct;
        public byte RevivePct;
        public byte WeaponIndex;
        public ushort AttachmentFlags;
        public string MeleeWeaponId;
        public string FirearmWeaponId;
        public bool IsAiming;
        public byte ActionEventSeq;
        public byte ActionEventKind; // 0 = None, 1 = Fire, 2 = Melee, 3 = Hit
        public sbyte LeanNormalized; // -100..+100
        public string Slot1WeaponId;
        public string Slot2WeaponId;
        public ushort Slot1AttachmentFlags;
        public ushort Slot2AttachmentFlags;
        public byte ActiveSlotIndex; // 0 = Slot1, 1 = Slot2, 2 = Unarmed
        public bool IsFlashlightOn;
        public bool IsExtracting;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Occupied);
            serializer.SerializeValue(ref ClientId);
            string name = DisplayName ?? string.Empty;
            serializer.SerializeValue(ref name);
            DisplayName = name;
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref YawDegrees);
            serializer.SerializeValue(ref Hp);
            serializer.SerializeValue(ref MaxHp);
            serializer.SerializeValue(ref IsDead);
            serializer.SerializeValue(ref IsInfected);
            serializer.SerializeValue(ref HasMelee);
            serializer.SerializeValue(ref HasFirearm);
            serializer.SerializeValue(ref LifeState);
            serializer.SerializeValue(ref BleedoutPct);
            serializer.SerializeValue(ref RevivePct);
            serializer.SerializeValue(ref WeaponIndex);
            serializer.SerializeValue(ref AttachmentFlags);
            string meleeId = MeleeWeaponId ?? string.Empty;
            serializer.SerializeValue(ref meleeId);
            MeleeWeaponId = meleeId;
            string firearmId = FirearmWeaponId ?? string.Empty;
            serializer.SerializeValue(ref firearmId);
            FirearmWeaponId = firearmId;
            serializer.SerializeValue(ref IsAiming);
            serializer.SerializeValue(ref ActionEventSeq);
            serializer.SerializeValue(ref ActionEventKind);
            serializer.SerializeValue(ref LeanNormalized);
            string slot1Id = Slot1WeaponId ?? string.Empty;
            serializer.SerializeValue(ref slot1Id);
            Slot1WeaponId = slot1Id;
            string slot2Id = Slot2WeaponId ?? string.Empty;
            serializer.SerializeValue(ref slot2Id);
            Slot2WeaponId = slot2Id;
            serializer.SerializeValue(ref Slot1AttachmentFlags);
            serializer.SerializeValue(ref Slot2AttachmentFlags);
            serializer.SerializeValue(ref ActiveSlotIndex);
            serializer.SerializeValue(ref IsFlashlightOn);
            serializer.SerializeValue(ref IsExtracting);
        }

        public bool Equals(CoopPlayerPoseNetData other)
        {
            return Occupied == other.Occupied &&
                   ClientId == other.ClientId &&
                   string.Equals(DisplayName ?? string.Empty, other.DisplayName ?? string.Empty, StringComparison.Ordinal) &&
                   (Position - other.Position).sqrMagnitude < 0.0004f &&
                   Mathf.Abs(Mathf.DeltaAngle(YawDegrees, other.YawDegrees)) < 0.25f &&
                   Hp == other.Hp &&
                   MaxHp == other.MaxHp &&
                   IsDead == other.IsDead &&
                   IsInfected == other.IsInfected &&
                   HasMelee == other.HasMelee &&
                   HasFirearm == other.HasFirearm &&
                   LifeState == other.LifeState &&
                   BleedoutPct == other.BleedoutPct &&
                   RevivePct == other.RevivePct &&
                   WeaponIndex == other.WeaponIndex &&
                   AttachmentFlags == other.AttachmentFlags &&
                   string.Equals(MeleeWeaponId ?? string.Empty, other.MeleeWeaponId ?? string.Empty, StringComparison.Ordinal) &&
                   string.Equals(FirearmWeaponId ?? string.Empty, other.FirearmWeaponId ?? string.Empty, StringComparison.Ordinal) &&
                   IsAiming == other.IsAiming &&
                   ActionEventSeq == other.ActionEventSeq &&
                   ActionEventKind == other.ActionEventKind &&
                   LeanNormalized == other.LeanNormalized &&
                   string.Equals(Slot1WeaponId ?? string.Empty, other.Slot1WeaponId ?? string.Empty, StringComparison.Ordinal) &&
                   string.Equals(Slot2WeaponId ?? string.Empty, other.Slot2WeaponId ?? string.Empty, StringComparison.Ordinal) &&
                   Slot1AttachmentFlags == other.Slot1AttachmentFlags &&
                   Slot2AttachmentFlags == other.Slot2AttachmentFlags &&
                   ActiveSlotIndex == other.ActiveSlotIndex &&
                   IsFlashlightOn == other.IsFlashlightOn &&
                   IsExtracting == other.IsExtracting;
        }
    }

    public struct CoopParticipantSnapshotNetData : INetworkSerializable, IEquatable<CoopParticipantSnapshotNetData>
    {
        public bool Occupied;
        public ulong ClientId;
        public float Health;
        public float MaxHealth;
        public float LegStamina;
        public float ArmStamina;
        public int AmmoInMag;
        public int AmmoReserve;
        public float Hunger;
        public float Thirst;
        public byte Bleeding;
        public byte Infected;
        public float InfectionSeconds;
        public byte LifeState;
        public float BleedoutSeconds;
        public float ReviveProgress01;
        public byte WeaponIndex;
        public ushort AttachmentFlags;
        public byte FireMode;
        public byte Extracting; // 0 = none, 1 = quiet, 2 = loud
        public float ExtractionRemainingSeconds;
        public float ExtractionProgress01;
        public string ExtractionZoneLabel;
        public byte ActiveSlotIndex;
        public int Slot1AmmoInMag;
        public int Slot2AmmoInMag;
        public byte Slot1FireMode;
        public byte Slot2FireMode;
        public bool IsReloading;
        public float ReloadProgress01;
        public byte ShotgunReloadPhase;
        public bool IsUsingItem;
        public float ItemUseProgress01;
        public float ItemUseRemainingSeconds;
        public string UsingItemId;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Occupied);
            serializer.SerializeValue(ref ClientId);
            serializer.SerializeValue(ref Health);
            serializer.SerializeValue(ref MaxHealth);
            serializer.SerializeValue(ref LegStamina);
            serializer.SerializeValue(ref ArmStamina);
            serializer.SerializeValue(ref AmmoInMag);
            serializer.SerializeValue(ref AmmoReserve);
            serializer.SerializeValue(ref Hunger);
            serializer.SerializeValue(ref Thirst);
            serializer.SerializeValue(ref Bleeding);
            serializer.SerializeValue(ref Infected);
            serializer.SerializeValue(ref InfectionSeconds);
            serializer.SerializeValue(ref LifeState);
            serializer.SerializeValue(ref BleedoutSeconds);
            serializer.SerializeValue(ref ReviveProgress01);
            serializer.SerializeValue(ref WeaponIndex);
            serializer.SerializeValue(ref AttachmentFlags);
            serializer.SerializeValue(ref FireMode);
            serializer.SerializeValue(ref Extracting);
            serializer.SerializeValue(ref ExtractionRemainingSeconds);
            serializer.SerializeValue(ref ExtractionProgress01);
            string exLabel = ExtractionZoneLabel ?? string.Empty;
            serializer.SerializeValue(ref exLabel);
            ExtractionZoneLabel = exLabel;
            serializer.SerializeValue(ref ActiveSlotIndex);
            serializer.SerializeValue(ref Slot1AmmoInMag);
            serializer.SerializeValue(ref Slot2AmmoInMag);
            serializer.SerializeValue(ref Slot1FireMode);
            serializer.SerializeValue(ref Slot2FireMode);
            serializer.SerializeValue(ref IsReloading);
            serializer.SerializeValue(ref ReloadProgress01);
            serializer.SerializeValue(ref ShotgunReloadPhase);
            serializer.SerializeValue(ref IsUsingItem);
            serializer.SerializeValue(ref ItemUseProgress01);
            serializer.SerializeValue(ref ItemUseRemainingSeconds);
            string useItemId = UsingItemId ?? string.Empty;
            serializer.SerializeValue(ref useItemId);
            UsingItemId = useItemId;
        }

        public bool Equals(CoopParticipantSnapshotNetData other)
        {
            return Occupied == other.Occupied &&
                   ClientId == other.ClientId &&
                   Mathf.Abs(Health - other.Health) < 0.05f &&
                   Mathf.Abs(MaxHealth - other.MaxHealth) < 0.05f &&
                   Mathf.Abs(LegStamina - other.LegStamina) < 0.25f &&
                   Mathf.Abs(ArmStamina - other.ArmStamina) < 0.25f &&
                   AmmoInMag == other.AmmoInMag &&
                   AmmoReserve == other.AmmoReserve &&
                   Mathf.Abs(Hunger - other.Hunger) < 0.2f &&
                   Mathf.Abs(Thirst - other.Thirst) < 0.2f &&
                   Bleeding == other.Bleeding &&
                   Infected == other.Infected &&
                   Mathf.Abs(InfectionSeconds - other.InfectionSeconds) < 0.1f &&
                   LifeState == other.LifeState &&
                   Mathf.Abs(BleedoutSeconds - other.BleedoutSeconds) < 0.08f &&
                   Mathf.Abs(ReviveProgress01 - other.ReviveProgress01) < 0.01f &&
                   WeaponIndex == other.WeaponIndex &&
                   AttachmentFlags == other.AttachmentFlags &&
                   FireMode == other.FireMode &&
                   Extracting == other.Extracting &&
                   Mathf.Abs(ExtractionRemainingSeconds - other.ExtractionRemainingSeconds) < 0.05f &&
                   Mathf.Abs(ExtractionProgress01 - other.ExtractionProgress01) < 0.01f &&
                   string.Equals(ExtractionZoneLabel ?? string.Empty, other.ExtractionZoneLabel ?? string.Empty, StringComparison.Ordinal) &&
                   ActiveSlotIndex == other.ActiveSlotIndex &&
                   Slot1AmmoInMag == other.Slot1AmmoInMag &&
                   Slot2AmmoInMag == other.Slot2AmmoInMag &&
                   Slot1FireMode == other.Slot1FireMode &&
                   Slot2FireMode == other.Slot2FireMode &&
                   IsReloading == other.IsReloading &&
                   Mathf.Abs(ReloadProgress01 - other.ReloadProgress01) < 0.01f &&
                   ShotgunReloadPhase == other.ShotgunReloadPhase &&
                   IsUsingItem == other.IsUsingItem &&
                   Mathf.Abs(ItemUseProgress01 - other.ItemUseProgress01) < 0.01f &&
                   Mathf.Abs(ItemUseRemainingSeconds - other.ItemUseRemainingSeconds) < 0.05f &&
                   string.Equals(UsingItemId ?? string.Empty, other.UsingItemId ?? string.Empty, StringComparison.Ordinal);
        }
    }

    public struct CoopEnemyNetEntry : INetworkSerializable, IEquatable<CoopEnemyNetEntry>
    {
        public int EntityId;
        public byte Kind; // 0 = Zombie, 1 = Raider
        public byte StyleOrArchetype;
        public Vector3 Position;
        public float YawDegrees;
        public float MoveSpeed;
        public bool IsAlertOrAiming;
        public bool IsDead;
        public byte EventSeq;
        public byte EventKind;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref EntityId);
            serializer.SerializeValue(ref Kind);
            serializer.SerializeValue(ref StyleOrArchetype);
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref YawDegrees);
            serializer.SerializeValue(ref MoveSpeed);
            serializer.SerializeValue(ref IsAlertOrAiming);
            serializer.SerializeValue(ref IsDead);
            serializer.SerializeValue(ref EventSeq);
            serializer.SerializeValue(ref EventKind);
        }

        public bool Equals(CoopEnemyNetEntry other)
        {
            return EntityId == other.EntityId &&
                   Kind == other.Kind &&
                   StyleOrArchetype == other.StyleOrArchetype &&
                   (Position - other.Position).sqrMagnitude < 0.0025f &&
                   Mathf.Abs(YawDegrees - other.YawDegrees) < 1.0f &&
                   Mathf.Abs(MoveSpeed - other.MoveSpeed) < 0.1f &&
                   IsAlertOrAiming == other.IsAlertOrAiming &&
                   IsDead == other.IsDead &&
                   EventSeq == other.EventSeq &&
                   EventKind == other.EventKind;
        }
    }

    public struct CoopWorldDropNetEntry : INetworkSerializable, IEquatable<CoopWorldDropNetEntry>
    {
        public int DropId;
        public string ItemId;
        public int Quantity;
        public Vector3 Position;
        public float YawDegrees;
        public ushort AttachmentFlags;
        public bool IsRaiderLootBag;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref DropId);
            string id = ItemId ?? string.Empty;
            serializer.SerializeValue(ref id);
            ItemId = id;
            serializer.SerializeValue(ref Quantity);
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref YawDegrees);
            serializer.SerializeValue(ref AttachmentFlags);
            serializer.SerializeValue(ref IsRaiderLootBag);
        }

        public bool Equals(CoopWorldDropNetEntry other)
        {
            return DropId == other.DropId &&
                   string.Equals(ItemId ?? string.Empty, other.ItemId ?? string.Empty, StringComparison.Ordinal) &&
                   Quantity == other.Quantity &&
                   (Position - other.Position).sqrMagnitude < 0.0004f &&
                   Mathf.Abs(YawDegrees - other.YawDegrees) < 1.0f &&
                   AttachmentFlags == other.AttachmentFlags &&
                   IsRaiderLootBag == other.IsRaiderLootBag;
        }
    }

    public struct CoopContainerStateNetEntry : INetworkSerializable, IEquatable<CoopContainerStateNetEntry>
    {
        public const byte FlagSearched = 0x80;
        public const byte TakenMaskBits = 0x07;

        public int SlotId;
        public byte Flags;

        public bool IsSearched => (Flags & FlagSearched) != 0;
        public byte TakenMask => (byte)(Flags & TakenMaskBits);

        public static byte PackFlags(bool isSearched, byte takenMask)
        {
            return (byte)((isSearched ? FlagSearched : 0) | (takenMask & TakenMaskBits));
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref SlotId);
            serializer.SerializeValue(ref Flags);
        }

        public bool Equals(CoopContainerStateNetEntry other)
        {
            return SlotId == other.SlotId && Flags == other.Flags;
        }
    }

    public struct CoopContainerGrantedItemNetEntry : INetworkSerializable
    {
        public int ItemSlotIndex;
        public string ItemId;
        public int Quantity;
        public ushort AttachmentFlags;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref ItemSlotIndex);
            string id = ItemId ?? string.Empty;
            serializer.SerializeValue(ref id);
            ItemId = id;
            serializer.SerializeValue(ref Quantity);
            serializer.SerializeValue(ref AttachmentFlags);
        }
    }

    /// <summary>
    /// Compact Host-authoritative snapshot of active enemies, looted container indices, dynamic world drops & searchable container states pushed at fixed cadence.
    /// </summary>
    public struct CoopWorldEntitiesSnapshot : INetworkSerializable, IEquatable<CoopWorldEntitiesSnapshot>
    {
        public int Revision;
        public CoopEnemyNetEntry[] Enemies;
        public int[] LootedContainerIndices;
        public int[] LootedWorldSeedSlotIds;
        public CoopWorldDropNetEntry[] DynamicDrops;
        public CoopContainerStateNetEntry[] ContainerStates;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Revision);

            int enemyCount = Enemies != null ? Enemies.Length : 0;
            serializer.SerializeValue(ref enemyCount);
            if (serializer.IsReader)
            {
                Enemies = enemyCount > 0 ? new CoopEnemyNetEntry[enemyCount] : Array.Empty<CoopEnemyNetEntry>();
            }

            for (int i = 0; i < enemyCount; i++)
            {
                CoopEnemyNetEntry entry = Enemies[i];
                entry.NetworkSerialize(serializer);
                if (serializer.IsReader)
                {
                    Enemies[i] = entry;
                }
            }

            int lootCount = LootedContainerIndices != null ? LootedContainerIndices.Length : 0;
            serializer.SerializeValue(ref lootCount);
            if (serializer.IsReader)
            {
                LootedContainerIndices = lootCount > 0 ? new int[lootCount] : Array.Empty<int>();
            }

            for (int i = 0; i < lootCount; i++)
            {
                int idx = LootedContainerIndices[i];
                serializer.SerializeValue(ref idx);
                if (serializer.IsReader)
                {
                    LootedContainerIndices[i] = idx;
                }
            }

            int seedLootCount = LootedWorldSeedSlotIds != null ? LootedWorldSeedSlotIds.Length : 0;
            serializer.SerializeValue(ref seedLootCount);
            if (serializer.IsReader)
            {
                LootedWorldSeedSlotIds = seedLootCount > 0 ? new int[seedLootCount] : Array.Empty<int>();
            }

            for (int i = 0; i < seedLootCount; i++)
            {
                int slotId = LootedWorldSeedSlotIds[i];
                serializer.SerializeValue(ref slotId);
                if (serializer.IsReader)
                {
                    LootedWorldSeedSlotIds[i] = slotId;
                }
            }

            int dropCount = DynamicDrops != null ? DynamicDrops.Length : 0;
            serializer.SerializeValue(ref dropCount);
            if (serializer.IsReader)
            {
                DynamicDrops = dropCount > 0 ? new CoopWorldDropNetEntry[dropCount] : Array.Empty<CoopWorldDropNetEntry>();
            }

            for (int i = 0; i < dropCount; i++)
            {
                CoopWorldDropNetEntry drop = DynamicDrops[i];
                drop.NetworkSerialize(serializer);
                if (serializer.IsReader)
                {
                    DynamicDrops[i] = drop;
                }
            }

            int containerStateCount = ContainerStates != null ? ContainerStates.Length : 0;
            serializer.SerializeValue(ref containerStateCount);
            if (serializer.IsReader)
            {
                ContainerStates = containerStateCount > 0 ? new CoopContainerStateNetEntry[containerStateCount] : Array.Empty<CoopContainerStateNetEntry>();
            }

            for (int i = 0; i < containerStateCount; i++)
            {
                CoopContainerStateNetEntry entry = ContainerStates[i];
                entry.NetworkSerialize(serializer);
                if (serializer.IsReader)
                {
                    ContainerStates[i] = entry;
                }
            }
        }

        public bool Equals(CoopWorldEntitiesSnapshot other)
        {
            return Revision == other.Revision;
        }
    }

    /// <summary>
    /// Zero-GC network event replicating firearm muzzle flashes, world tracers, melee impacts,
    /// headshots, and surface hits for Co-op teammates and Raiders across all clients.
    /// </summary>
    public struct CoopCombatVfxNetEvent : INetworkSerializable
    {
        public const ulong RaiderAttackerId = ulong.MaxValue;
        public const byte FlagMelee = 1 << 0;
        public const byte FlagHitTarget = 1 << 1;
        public const byte FlagKill = 1 << 2;
        public const byte FlagEnvironmentHit = 1 << 3;
        public const byte FlagRaider = 1 << 4;
        public const byte FlagHasMuzzle = 1 << 5;

        public ulong AttackerClientId;
        public byte WeaponIdCode;
        public ushort AttachmentFlags;
        public Vector3 MuzzlePosition;
        public Vector3 MuzzleForward;
        public Vector3 ImpactPoint;
        public Vector3 ImpactNormal;
        public byte SurfaceType;
        public byte HitZone;
        public byte Flags;
        public byte PelletCount;

        public bool IsMelee => (Flags & FlagMelee) != 0;
        public bool IsHitTarget => (Flags & FlagHitTarget) != 0;
        public bool IsKill => (Flags & FlagKill) != 0;
        public bool IsEnvironmentHit => (Flags & FlagEnvironmentHit) != 0;
        public bool IsRaider => (Flags & FlagRaider) != 0;
        public bool HasMuzzle => (Flags & FlagHasMuzzle) != 0;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref AttackerClientId);
            serializer.SerializeValue(ref WeaponIdCode);
            serializer.SerializeValue(ref AttachmentFlags);
            serializer.SerializeValue(ref MuzzlePosition);
            serializer.SerializeValue(ref MuzzleForward);
            serializer.SerializeValue(ref ImpactPoint);
            serializer.SerializeValue(ref ImpactNormal);
            serializer.SerializeValue(ref SurfaceType);
            serializer.SerializeValue(ref HitZone);
            serializer.SerializeValue(ref Flags);
            serializer.SerializeValue(ref PelletCount);
        }

        public static byte EncodeWeaponId(string weaponId)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                return 0;
            }

            string id = weaponId.Trim();
            if (string.Equals(id, "melee_crowbar", StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(id, "melee_combat_knife", StringComparison.OrdinalIgnoreCase)) return 2;
            if (string.Equals(id, "melee_fire_axe", StringComparison.OrdinalIgnoreCase)) return 3;
            if (string.Equals(id, "melee_police_baton", StringComparison.OrdinalIgnoreCase)) return 4;
            if (string.Equals(id, "melee_machete", StringComparison.OrdinalIgnoreCase)) return 5;
            if (string.Equals(id, "melee_pipe_wrench", StringComparison.OrdinalIgnoreCase)) return 6;
            if (string.Equals(id, "melee_baseball_bat", StringComparison.OrdinalIgnoreCase)) return 7;
            if (string.Equals(id, "melee_sledgehammer", StringComparison.OrdinalIgnoreCase)) return 8;
            if (string.Equals(id, "gun_pistol_9mm", StringComparison.OrdinalIgnoreCase)) return 9;
            if (string.Equals(id, "gun_smg_9mm", StringComparison.OrdinalIgnoreCase)) return 10;
            if (string.Equals(id, "gun_shotgun_12g", StringComparison.OrdinalIgnoreCase)) return 11;
            if (string.Equals(id, "gun_carbine_556", StringComparison.OrdinalIgnoreCase)) return 12;
            if (string.Equals(id, "gun_dmr_sks", StringComparison.OrdinalIgnoreCase)) return 13;
            if (string.Equals(id, "gun_sniper_308", StringComparison.OrdinalIgnoreCase)) return 14;
            return 0;
        }

        public static string DecodeWeaponId(byte code)
        {
            switch (code)
            {
                case 1: return "melee_crowbar";
                case 2: return "melee_combat_knife";
                case 3: return "melee_fire_axe";
                case 4: return "melee_police_baton";
                case 5: return "melee_machete";
                case 6: return "melee_pipe_wrench";
                case 7: return "melee_baseball_bat";
                case 8: return "melee_sledgehammer";
                case 9: return "gun_pistol_9mm";
                case 10: return "gun_smg_9mm";
                case 11: return "gun_shotgun_12g";
                case 12: return "gun_carbine_556";
                case 13: return "gun_dmr_sks";
                case 14: return "gun_sniper_308";
                default: return string.Empty;
            }
        }
    }

    public struct CoopRaiderOutpostNetState : INetworkSerializable, IEquatable<CoopRaiderOutpostNetState>
    {
        public bool HasOutpost;
        public int OutpostSeed;
        public string BuildingId;
        public Vector3 Center;
        public float YawDegrees;
        public bool ChestOpened;
        public byte TripwireStateMask;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref HasOutpost);
            serializer.SerializeValue(ref OutpostSeed);
            string buildingId = BuildingId ?? string.Empty;
            serializer.SerializeValue(ref buildingId);
            BuildingId = buildingId;
            serializer.SerializeValue(ref Center);
            serializer.SerializeValue(ref YawDegrees);
            serializer.SerializeValue(ref ChestOpened);
            serializer.SerializeValue(ref TripwireStateMask);
        }

        public bool Equals(CoopRaiderOutpostNetState other)
        {
            return HasOutpost == other.HasOutpost &&
                   OutpostSeed == other.OutpostSeed &&
                   string.Equals(BuildingId ?? string.Empty, other.BuildingId ?? string.Empty, StringComparison.Ordinal) &&
                   (Center - other.Center).sqrMagnitude < 0.0004f &&
                   Mathf.Abs(YawDegrees - other.YawDegrees) < 0.25f &&
                   ChestOpened == other.ChestOpened &&
                   TripwireStateMask == other.TripwireStateMask;
        }
    }

    public struct CoopSquadContractEventNetData : INetworkSerializable
    {
        public const byte KindZombieKill = 0;
        public const byte KindRaiderKill = 1;
        public const byte KindOutpostChestOpened = 2;
        public const byte KindVisitPoi = 3;

        public byte EventKind;
        public byte SubType; // (byte)EnemyArchetype or (byte)RaiderRole
        public string SectorId;
        public int SectorRiskLevel;
        public string PoiId;
        public bool IsNight;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref EventKind);
            serializer.SerializeValue(ref SubType);
            string sectorId = SectorId ?? string.Empty;
            serializer.SerializeValue(ref sectorId);
            SectorId = sectorId;
            serializer.SerializeValue(ref SectorRiskLevel);
            string poiId = PoiId ?? string.Empty;
            serializer.SerializeValue(ref poiId);
            PoiId = poiId;
            serializer.SerializeValue(ref IsNight);
        }
    }

    public struct CoopOutpostLootNetEntry : INetworkSerializable
    {
        public string ItemId;
        public int Quantity;
        public bool PreferSecure;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            string id = ItemId ?? string.Empty;
            serializer.SerializeValue(ref id);
            ItemId = id;
            serializer.SerializeValue(ref Quantity);
            serializer.SerializeValue(ref PreferSecure);
        }
    }

    public struct CoopOutpostLootResultNetData : INetworkSerializable
    {
        public bool Opened;
        public string FeedbackMessage;
        public CoopOutpostLootNetEntry[] Items;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Opened);
            string msg = FeedbackMessage ?? string.Empty;
            serializer.SerializeValue(ref msg);
            FeedbackMessage = msg;

            int count = Items != null ? Items.Length : 0;
            serializer.SerializeValue(ref count);
            if (serializer.IsReader)
            {
                Items = count > 0 ? new CoopOutpostLootNetEntry[count] : Array.Empty<CoopOutpostLootNetEntry>();
            }

            for (int i = 0; i < count; i++)
            {
                CoopOutpostLootNetEntry item = Items[i];
                item.NetworkSerialize(serializer);
                if (serializer.IsReader)
                {
                    Items[i] = item;
                }
            }
        }
    }

    /// <summary>
    /// Host-authoritative NGO 3.3.0 state replication bridge (One Writer Per Value: Server writes, Clients read).
    /// Mirrors compact gameplay, survival, Sprint-3 world streaming, squad pose, enemy and loot states
    /// from <see cref="RaidGameCoordinator"/> into NGO NetworkVariables and spawns visible 3D Char_Survivor_Hub
    /// avatars for remote Co-op teammates while keeping the local player in First-Person.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public sealed class RaidAuthorityNetworkState : NetworkBehaviour
    {
        private const int MaxReplicatedEnemies = 96;
        private const int GuaranteedRaiderSlots = 16;
        private const int DynamicEnemyIdThreshold = 500;
        private const float EntitySyncIntervalSeconds = 0.08f;

        [SerializeField] private RaidGameCoordinator _coordinator;
        [SerializeField] private GameObject _remoteSurvivorAvatarTemplate;
        [SerializeField] private RuntimeAnimatorController _remoteSurvivorAnimatorController;

        // --- Core Sprint 1-3 Authoritative Raid State (Server-Write Only) ---
        public readonly NetworkVariable<int> LoopPhase = new NetworkVariable<int>(
            (int)GameLoopPhase.Hub,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<int> PlayerHp = new NetworkVariable<int>(
            100,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<bool> PlayerInfected = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<float> InfectionRemainingSeconds = new NetworkVariable<float>(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<float> RaidRemainingSeconds = new NetworkVariable<float>(
            480f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<bool> ExtractionActive = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<bool> ExtractionIsLoud = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<int> RaidKills = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<int> PlayerEffectiveMaxHp = new NetworkVariable<int>(
            100,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<float> PlayerHunger = new NetworkVariable<float>(
            100f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<float> PlayerThirst = new NetworkVariable<float>(
            100f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<int> PlayerBleedStacks = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<float> PlayerWeightKg = new NetworkVariable<float>(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<bool> PlayerUsingItem = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        // --- Milestone 3.7 Co-op World & Sprint-3 Hardening Telemetry (Server-Write Only) ---
        public readonly NetworkVariable<int> TimeOfDayPreset = new NetworkVariable<int>(
            (int)RaidTimeOfDayPreset.LateAutumnDay,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<int> ActivePoiZonesCount = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<int> SpawnedHordeWaves = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<int> AliveZombiesCount = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<int> AliveRaidersCount = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<int> LootedContainersCount = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<int> RaidLootSeed = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        // --- 4-Player Squad Poses (Drives Remote 3D Char_Survivor_Hub Avatars) ---
        public readonly NetworkVariable<CoopPlayerPoseNetData> SquadPose0 = new NetworkVariable<CoopPlayerPoseNetData>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<CoopPlayerPoseNetData> SquadPose1 = new NetworkVariable<CoopPlayerPoseNetData>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<CoopPlayerPoseNetData> SquadPose2 = new NetworkVariable<CoopPlayerPoseNetData>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<CoopPlayerPoseNetData> SquadPose3 = new NetworkVariable<CoopPlayerPoseNetData>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        // --- Per-Client Authoritative Raid Snapshots (Host -> Clients HUD Parity) ---
        public readonly NetworkVariable<CoopParticipantSnapshotNetData> ParticipantSnapshot0 = new NetworkVariable<CoopParticipantSnapshotNetData>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<CoopParticipantSnapshotNetData> ParticipantSnapshot1 = new NetworkVariable<CoopParticipantSnapshotNetData>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<CoopParticipantSnapshotNetData> ParticipantSnapshot2 = new NetworkVariable<CoopParticipantSnapshotNetData>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<CoopParticipantSnapshotNetData> ParticipantSnapshot3 = new NetworkVariable<CoopParticipantSnapshotNetData>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        // --- BUG-048: Host-Authoritative Squad Spawn Sync (Server-Write Only) ---
        public readonly NetworkVariable<Vector3> SquadSpawnPosition = new NetworkVariable<Vector3>(
            Vector3.zero,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<float> SquadSpawnYawDegrees = new NetworkVariable<float>(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<bool> HasValidSquadSpawn = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        // --- Host-Authoritative Raider Outpost State ---
        public readonly NetworkVariable<CoopRaiderOutpostNetState> RaiderOutpostState = new NetworkVariable<CoopRaiderOutpostNetState>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        // --- Host-Authoritative Enemy & Loot Snapshot ---
        public readonly NetworkVariable<CoopWorldEntitiesSnapshot> WorldEntitiesSnapshot = new NetworkVariable<CoopWorldEntitiesSnapshot>(
            new CoopWorldEntitiesSnapshot { Revision = 0, Enemies = Array.Empty<CoopEnemyNetEntry>(), LootedContainerIndices = Array.Empty<int>(), LootedWorldSeedSlotIds = Array.Empty<int>(), DynamicDrops = Array.Empty<CoopWorldDropNetEntry>(), ContainerStates = Array.Empty<CoopContainerStateNetEntry>() },
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private readonly Dictionary<ulong, CoopPlayerPoseNetData> _serverClientPoses = new Dictionary<ulong, CoopPlayerPoseNetData>(4);
        private readonly Dictionary<ulong, CoopRemotePlayerAvatar> _remoteAvatars = new Dictionary<ulong, CoopRemotePlayerAvatar>(4);
        private readonly Dictionary<int, LootContainerInteractable> _clientReplicatedDrops = new Dictionary<int, LootContainerInteractable>(16);
        private readonly Dictionary<int, ZombieEnemyController> _sceneZombiesById = new Dictionary<int, ZombieEnemyController>(64);
        private readonly Dictionary<int, RaiderEnemyController> _sceneRaidersById = new Dictionary<int, RaiderEnemyController>(24);
        private readonly Dictionary<int, ZombieEnemyController> _clientDynamicZombiesById = new Dictionary<int, ZombieEnemyController>(96);
        private readonly Dictionary<int, RaiderEnemyController> _clientDynamicRaidersById = new Dictionary<int, RaiderEnemyController>(24);
        private readonly HashSet<int> _seenClientDynamicZombieIdsScratch = new HashSet<int>();
        private readonly List<int> _removeClientDynamicZombieIdsScratch = new List<int>(32);
        private readonly HashSet<int> _seenClientDynamicRaiderIdsScratch = new HashSet<int>();
        private readonly List<int> _removeClientDynamicRaiderIdsScratch = new List<int>(16);
        private readonly List<ScoredZombie> _zombieDistScratch = new List<ScoredZombie>(128);
        private readonly List<ScoredRaider> _raiderDistScratch = new List<ScoredRaider>(32);
        private readonly List<CoopEnemyNetEntry> _enemyPushBuffer = new List<CoopEnemyNetEntry>(MaxReplicatedEnemies);
        private readonly List<int> _lootedIdxBuffer = new List<int>(64);
        private readonly List<int> _lootedSeedSlotIdsBuffer = new List<int>(64);
        private readonly List<CoopContainerStateNetEntry> _containerStatesBuffer = new List<CoopContainerStateNetEntry>(64);
        private readonly List<CoopWorldDropNetEntry> _worldDropsPushBuffer = new List<CoopWorldDropNetEntry>(32);
        private readonly List<ScoredWorldDrop> _worldDropSortScratch = new List<ScoredWorldDrop>(64);
        private readonly List<CoopEnemyNetEntry> _lastPushedEnemies = new List<CoopEnemyNetEntry>(MaxReplicatedEnemies);
        private readonly List<int> _lastPushedLootedIndices = new List<int>(64);
        private readonly List<int> _lastPushedLootedSeedSlotIds = new List<int>(64);
        private readonly List<CoopContainerStateNetEntry> _lastPushedContainerStates = new List<CoopContainerStateNetEntry>(64);
        private readonly List<CoopWorldDropNetEntry> _lastPushedWorldDrops = new List<CoopWorldDropNetEntry>(32);
        private readonly HashSet<int> _seenClientDropIdsScratch = new HashSet<int>();
        private readonly List<int> _removeClientDropIdsScratch = new List<int>(16);
        private readonly List<Vector3> _squadPositionsBuffer = new List<Vector3>(4);
        private readonly CoopPlayerPoseNetData[] _posesScratch = new CoopPlayerPoseNetData[4];
        private readonly HashSet<ulong> _seenRemoteIdsScratch = new HashSet<ulong>();
        private readonly List<ulong> _removeRemoteIdsScratch = new List<ulong>(4);
        private bool _sceneEnemyLookupBuilt;
        private Transform _clientDynamicZombiesRoot;
        private Transform _inactiveReplicaStaging;
        private Transform _clientDynamicRaidersRoot;
        private readonly GameObject[] _cachedRaiderRolePrefabs = new GameObject[4];
        private readonly bool[] _raiderRolePrefabAttempted = new bool[4];
        private GameObject _cachedRaiderFallbackPrefab;
        private bool _raiderFallbackPrefabAttempted;
        private bool _hasAppliedOutpostState;
        private CoopRaiderOutpostNetState _lastAppliedOutpostState;
        private readonly GameObject[] _cachedArchetypePrefabs = new GameObject[9];
        private readonly bool[] _resourcesPrefabAttempted = new bool[9];

        private struct ScoredZombie
        {
            public ZombieEnemyController Controller;
            public float PriorityScoreSq;
        }

        private struct ScoredRaider
        {
            public RaiderEnemyController Controller;
            public float PriorityScoreSq;
        }

        private struct ScoredWorldDrop
        {
            public LootContainerInteractable Drop;
            public bool IsKeyOutpost;
            public bool IsRaiderBag;
            public float MinDistSq;
        }

        private static int CompareScoredZombies(ScoredZombie a, ScoredZombie b) => a.PriorityScoreSq.CompareTo(b.PriorityScoreSq);
        private static int CompareScoredRaiders(ScoredRaider a, ScoredRaider b) => a.PriorityScoreSq.CompareTo(b.PriorityScoreSq);
        private static int CompareScoredWorldDrops(ScoredWorldDrop a, ScoredWorldDrop b)
        {
            if (a.IsKeyOutpost != b.IsKeyOutpost) return a.IsKeyOutpost ? -1 : 1;
            if (a.IsRaiderBag != b.IsRaiderBag) return a.IsRaiderBag ? -1 : 1;
            int distCmp = a.MinDistSq.CompareTo(b.MinDistSq);
            if (distCmp != 0) return distCmp;
            int idA = a.Drop != null ? a.Drop.DynamicDropId : 0;
            int idB = b.Drop != null ? b.Drop.DynamicDropId : 0;
            return idA.CompareTo(idB);
        }
        private const float ClientPoseSendIntervalSeconds = 0.05f;
        private const float EntitySnapshotHeartbeatIntervalSeconds = 1.0f;
        private const float MaxClientLootDistanceFromServerPoseMeters = 6.0f;
        private const float MaxValidWorldCoordAbs = 10000.0f;
        private float _entitySyncCooldown;
        private float _clientPoseSendCooldown;
        private bool _hasSentClientPose;
        private bool _hasJoinedRaidParticipant;
        private bool _clientHasAppliedSquadSpawn;
        private bool _hasPendingHostSquadSpawn;
        private Vector3 _pendingHostSquadSpawnPos;
        private float _pendingHostSquadSpawnYaw;
        private Vector3 _lastSentClientPos;
        private float _lastSentClientYaw;
        private bool _lastSentClientMelee;
        private bool _lastSentClientFirearm;
        private byte _lastSentWeaponIndex;
        private ushort _lastSentAttachments;
        private bool _lastSentIsAiming;
        private bool _lastSentSprintRequested;
        private bool _lastSentIsGrounded = true;
        private sbyte _lastSentLeanNormalized;
        private byte _lastSentActionSeq;
        private byte _lastHostCombatActionSeq;
        private byte _hostOverlayEventSeq;
        private byte _hostOverlayEventKind;
        private int _lastHostPoseHp = -1;
        private readonly Dictionary<ulong, int> _lastClientPoseHpById = new Dictionary<ulong, int>(4);
        private readonly Dictionary<ulong, byte> _serverClientLastActionSeq = new Dictionary<ulong, byte>(4);
        private readonly Dictionary<ulong, byte> _serverClientEffectiveEventSeq = new Dictionary<ulong, byte>(4);
        private readonly Dictionary<ulong, byte> _serverClientEffectiveEventKind = new Dictionary<ulong, byte>(4);
        private int _entitySnapshotRevision;
        private int _lastAppliedEntityRevision = -1;
        private bool _hasPushedEntitySnapshot;
        private float _lastEntitySnapshotPushTime = -10f;
        private int _lastSpawnedClientLootSeed;
        private bool _lastSpawnedClientLootIsNight;
        private Transform _remoteAvatarsRoot;
        private LargeMapWorldRuntime _cachedLargeMapRuntime;
        private ThirdPersonCapsuleController _cachedLocalController;
        private ZseCombatAndWorldVfx _cachedVfx;
        private ZseProceduralAudio _cachedAudio;
        private bool _serverDisconnectSubscribed;

        public GameObject RemoteSurvivorAvatarTemplate => _remoteSurvivorAvatarTemplate;
        public RuntimeAnimatorController RemoteSurvivorAnimatorController => _remoteSurvivorAnimatorController;
        public IReadOnlyDictionary<ulong, CoopRemotePlayerAvatar> ActiveRemoteAvatars => _remoteAvatars;
        public IReadOnlyDictionary<int, ZombieEnemyController> ClientDynamicZombies => _clientDynamicZombiesById;
        public IReadOnlyDictionary<int, RaiderEnemyController> ClientDynamicRaiders => _clientDynamicRaidersById;
        public bool ClientHasAppliedSquadSpawn => IsServer || _clientHasAppliedSquadSpawn;

        public void SetSquadSpawnAsHost(Vector3 worldPos, float yawDegrees)
        {
            float normYaw = Mathf.Repeat(yawDegrees, 360f);
            _pendingHostSquadSpawnPos = worldPos;
            _pendingHostSquadSpawnYaw = normYaw;
            _hasPendingHostSquadSpawn = true;

            if (!IsSpawned || !IsServer)
            {
                return;
            }

            SquadSpawnPosition.Value = worldPos;
            SquadSpawnYawDegrees.Value = normYaw;
            HasValidSquadSpawn.Value = true;
        }

        public static Vector3 ComputeSquadFormationOffset(int squadSlotIndex, float yawDegrees)
        {
            int normalizedSlot = ((Math.Max(1, squadSlotIndex) - 1) % 3) + 1;
            Quaternion yawRot = Quaternion.Euler(0f, yawDegrees, 0f);
            Vector3 localOffset = normalizedSlot switch
            {
                1 => new Vector3(1.9f, 0f, -0.55f),
                2 => new Vector3(-1.9f, 0f, -0.55f),
                _ => new Vector3(0.0f, 0f, -2.05f)
            };
            return yawRot * localOffset;
        }

        public static Vector3 ComputeGroundedFormationSpawnPosition(
            Vector3 hostSpawnPos,
            float hostYawDegrees,
            int squadSlotIndex,
            Transform ignorePlayerRoot = null)
        {
            int baseSlot = ((Math.Max(1, squadSlotIndex) - 1) % 3) + 1;
            Quaternion yawRot = Quaternion.Euler(0f, hostYawDegrees, 0f);
            Vector3[] candidates = new Vector3[6];
            candidates[0] = hostSpawnPos + ComputeSquadFormationOffset(baseSlot, hostYawDegrees);
            candidates[1] = hostSpawnPos + ComputeSquadFormationOffset((baseSlot % 3) + 1, hostYawDegrees);
            candidates[2] = hostSpawnPos + ComputeSquadFormationOffset(((baseSlot + 1) % 3) + 1, hostYawDegrees);
            candidates[3] = hostSpawnPos + (yawRot * new Vector3(1.35f, 0f, -0.35f));
            candidates[4] = hostSpawnPos + (yawRot * new Vector3(-1.35f, 0f, -0.35f));
            candidates[5] = hostSpawnPos + (yawRot * new Vector3(0.0f, 0f, -1.45f));

            RaycastHit[] rayHits = new RaycastHit[16];
            Collider[] overlapHits = new Collider[12];
            Terrain activeTerrain = Terrain.activeTerrain;
            Vector3 bestFallback = hostSpawnPos;

            for (int c = 0; c < candidates.Length; c++)
            {
                Vector3 candidate = candidates[c];
                bool hasTerrainHeight = TrySampleTerrainHeight(activeTerrain, candidate, out float terrainY);
                float groundY = hasTerrainHeight ? terrainY : hostSpawnPos.y;
                bool foundRayGround = false;
                float bestRayY = float.MinValue;

                Vector3 rayOrigin = new Vector3(candidate.x, Math.Max(hostSpawnPos.y, groundY) + 6.0f, candidate.z);
                int hitCount = Physics.RaycastNonAlloc(
                    rayOrigin,
                    Vector3.down,
                    rayHits,
                    24.0f,
                    Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore);

                for (int i = 0; i < hitCount; i++)
                {
                    Collider col = rayHits[i].collider;
                    if (col == null) continue;
                    if (ignorePlayerRoot != null && (col.transform == ignorePlayerRoot || col.transform.IsChildOf(ignorePlayerRoot)))
                    {
                        continue;
                    }

                    float hy = rayHits[i].point.y;
                    if (hasTerrainHeight && hy < terrainY - 0.5f)
                    {
                        continue;
                    }

                    if (hy > hostSpawnPos.y + 3.2f)
                    {
                        continue;
                    }

                    if (hy > bestRayY)
                    {
                        bestRayY = hy;
                        foundRayGround = true;
                    }
                }

                if (foundRayGround)
                {
                    groundY = bestRayY;
                }

                Vector3 grounded = new Vector3(candidate.x, groundY + 0.08f, candidate.z);
                if (c == 0)
                {
                    bestFallback = grounded;
                }

                // Check player capsule clearance (ignore terrain & self)
                Vector3 p0 = grounded + (Vector3.up * 0.55f);
                Vector3 p1 = grounded + (Vector3.up * 1.55f);
                int overlaps = Physics.OverlapCapsuleNonAlloc(
                    p0,
                    p1,
                    0.34f,
                    overlapHits,
                    Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore);

                bool blocked = false;
                for (int i = 0; i < overlaps; i++)
                {
                    Collider col = overlapHits[i];
                    if (col == null) continue;
                    if (col is TerrainCollider) continue;
                    if (ignorePlayerRoot != null && (col.transform == ignorePlayerRoot || col.transform.IsChildOf(ignorePlayerRoot)))
                    {
                        continue;
                    }

                    // Floor colliders below foot clearance do not block standing space
                    if (col.bounds.max.y <= grounded.y + 0.18f)
                    {
                        continue;
                    }

                    blocked = true;
                    break;
                }

                if (!blocked)
                {
                    return grounded;
                }
            }

            return bestFallback;
        }

        private static bool TrySampleTerrainHeight(Terrain terrain, Vector3 worldPos, out float heightY)
        {
            heightY = 0f;
            if (terrain == null || terrain.terrainData == null)
            {
                return false;
            }

            Vector3 tPos = terrain.transform.position;
            Vector3 tSize = terrain.terrainData.size;
            if (worldPos.x < tPos.x || worldPos.x > tPos.x + tSize.x ||
                worldPos.z < tPos.z || worldPos.z > tPos.z + tSize.z)
            {
                return false;
            }

            heightY = terrain.SampleHeight(worldPos) + tPos.y;
            return true;
        }

        public void SetRemoteSurvivorAvatarTemplate(GameObject template, RuntimeAnimatorController controller)
        {
            _remoteSurvivorAvatarTemplate = template;
            _remoteSurvivorAnimatorController = controller;
        }

        public void BindRuntimeReferences(RaidGameCoordinator coordinator, ThirdPersonCapsuleController localController)
        {
            if (coordinator != null) _coordinator = coordinator;
            if (localController != null) _cachedLocalController = localController;
        }

        private void Awake()
        {
            if (_coordinator == null)
            {
                _coordinator = GetComponent<RaidGameCoordinator>();
            }
        }

        public override void OnDestroy()
        {
            UnsubscribeServerDisconnect();
            ClearRemoteAvatars();
            ClearClientDynamicZombies();
            ClearClientDynamicRaiders();
            base.OnDestroy();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (_coordinator == null)
            {
                _coordinator = FindAnyObjectByType<RaidGameCoordinator>();
            }

            _cachedLargeMapRuntime = FindAnyObjectByType<LargeMapWorldRuntime>();
            _cachedLocalController = FindAnyObjectByType<ThirdPersonCapsuleController>();

            if (IsServer)
            {
                SubscribeServerDisconnect();
                if (_hasPendingHostSquadSpawn)
                {
                    SquadSpawnPosition.Value = _pendingHostSquadSpawnPos;
                    SquadSpawnYawDegrees.Value = _pendingHostSquadSpawnYaw;
                    HasValidSquadSpawn.Value = true;
                }
                else if (_coordinator != null && _coordinator.HasValidHostSquadSpawn)
                {
                    SquadSpawnPosition.Value = _coordinator.HostSquadSpawnPosition;
                    SquadSpawnYawDegrees.Value = _coordinator.HostSquadSpawnYawDegrees;
                    HasValidSquadSpawn.Value = true;
                }

                PushAuthoritativeState();
            }
            else
            {
                _hasSentClientPose = false;
                _hasJoinedRaidParticipant = false;
                _clientHasAppliedSquadSpawn = false;
                _lastSentIsGrounded = true;
                _lastSentLeanNormalized = 0;
                _clientPoseSendCooldown = 0f;
                _lastSpawnedClientLootSeed = 0;
                _lastSpawnedClientLootIsNight = false;
                if (_cachedLocalController != null)
                {
                    // BUG-048: Lock local client movement & gravity until authoritative squad spawn arrives.
                    _cachedLocalController.enabled = false;
                }

                SubmitLocalParticipantRegistrationIfNeeded();
                TryApplyClientSquadSpawnIfReady();
                ApplyClientVisualReplicas();
            }
        }

        public override void OnNetworkDespawn()
        {
            UnsubscribeServerDisconnect();
            _serverClientPoses.Clear();
            _entitySnapshotRevision = 0;
            _lastAppliedEntityRevision = -1;
            _hasPushedEntitySnapshot = false;
            _lastEntitySnapshotPushTime = -10f;
            _lastPushedEnemies.Clear();
            _lastPushedLootedIndices.Clear();
            _lastPushedLootedSeedSlotIds.Clear();
            _lastPushedContainerStates.Clear();
            _lastPushedWorldDrops.Clear();
            _lastSpawnedClientLootSeed = 0;
            _lastSpawnedClientLootIsNight = false;
            if (!IsServer && _cachedLargeMapRuntime != null)
            {
                _cachedLargeMapRuntime.ClearSeededWorldLoot(_coordinator);
            }
            _hasSentClientPose = false;
            _hasJoinedRaidParticipant = false;
            _clientHasAppliedSquadSpawn = false;
            _lastSentIsAiming = false;
            _lastSentSprintRequested = false;
            _lastSentIsGrounded = true;
            _lastSentActionSeq = 0;
            _lastHostCombatActionSeq = 0;
            _hostOverlayEventSeq = 0;
            _hostOverlayEventKind = 0;
            _lastHostPoseHp = -1;
            _lastClientPoseHpById.Clear();
            _serverClientLastActionSeq.Clear();
            _serverClientEffectiveEventSeq.Clear();
            _serverClientEffectiveEventKind.Clear();
            ClearRemoteAvatars();
            ClearClientReplicatedDrops();
            ClearClientDynamicZombies();
            ClearClientDynamicRaiders();
            _hasAppliedOutpostState = false;
            _lastAppliedOutpostState = default;
            _sceneZombiesById.Clear();
            _sceneRaidersById.Clear();
            _sceneEnemyLookupBuilt = false;
            base.OnNetworkDespawn();
        }

        private void SubscribeServerDisconnect()
        {
            if (!_serverDisconnectSubscribed && NetworkManager != null)
            {
                NetworkManager.OnClientDisconnectCallback += HandleServerClientDisconnected;
                _serverDisconnectSubscribed = true;
            }
        }

        private void UnsubscribeServerDisconnect()
        {
            if (_serverDisconnectSubscribed && NetworkManager != null)
            {
                NetworkManager.OnClientDisconnectCallback -= HandleServerClientDisconnected;
            }

            _serverDisconnectSubscribed = false;
        }

        private void HandleServerClientDisconnected(ulong clientId)
        {
            if (!IsServer)
            {
                return;
            }

            _coordinator?.NotifyClientDisconnectedOnHost(clientId);
            RemoveRemoteSquadPoseAsHost(clientId);
        }

        public bool RemoveRemoteSquadPoseAsHost(ulong clientId)
        {
            _lastClientPoseHpById.Remove(clientId);
            _serverClientLastActionSeq.Remove(clientId);
            _serverClientEffectiveEventSeq.Remove(clientId);
            _serverClientEffectiveEventKind.Remove(clientId);

            if (!_serverClientPoses.Remove(clientId))
            {
                return false;
            }

            if (IsSpawned && IsServer)
            {
                PushSquadPosesAsHost();
                SyncRemotePlayerAvatars(NetworkManager != null ? NetworkManager.LocalClientId : 0UL);
            }

            return true;
        }

        private void LateUpdate()
        {
            if (!IsSpawned)
            {
                return;
            }

            if (IsServer)
            {
                PushAuthoritativeState();
                _entitySyncCooldown -= Time.deltaTime;
                if (_entitySyncCooldown <= 0f)
                {
                    _entitySyncCooldown = EntitySyncIntervalSeconds;
                    PushEnemyAndLootSnapshot();
                }

                SyncRemotePlayerAvatars(NetworkManager != null ? NetworkManager.LocalClientId : 0UL);
            }
            else
            {
                SubmitLocalParticipantRegistrationIfNeeded();
                TryApplyClientSquadSpawnIfReady();
                if (_clientHasAppliedSquadSpawn)
                {
                    SubmitLocalClientPoseIfNeeded();
                }
                ApplyClientVisualReplicas();
            }
        }

        public bool TryGetLocalParticipantSnapshot(out CoopParticipantSnapshotNetData snapshot)
        {
            ulong localId = NetworkManager != null && NetworkManager.IsListening ? NetworkManager.LocalClientId : 0UL;
            return TryGetParticipantSnapshot(localId, out snapshot);
        }

        public bool TryGetParticipantSnapshot(ulong clientId, out CoopParticipantSnapshotNetData snapshot)
        {
            CoopParticipantSnapshotNetData s0 = ParticipantSnapshot0.Value;
            if (s0.Occupied && s0.ClientId == clientId) { snapshot = s0; return true; }
            CoopParticipantSnapshotNetData s1 = ParticipantSnapshot1.Value;
            if (s1.Occupied && s1.ClientId == clientId) { snapshot = s1; return true; }
            CoopParticipantSnapshotNetData s2 = ParticipantSnapshot2.Value;
            if (s2.Occupied && s2.ClientId == clientId) { snapshot = s2; return true; }
            CoopParticipantSnapshotNetData s3 = ParticipantSnapshot3.Value;
            if (s3.Occupied && s3.ClientId == clientId) { snapshot = s3; return true; }
            snapshot = default;
            return false;
        }

        public void GatherSquadPosesNonAlloc(List<CoopPlayerPoseNetData> destination)
        {
            if (destination == null)
            {
                return;
            }

            destination.Clear();
            if (SquadPose0.Value.Occupied) destination.Add(SquadPose0.Value);
            if (SquadPose1.Value.Occupied) destination.Add(SquadPose1.Value);
            if (SquadPose2.Value.Occupied) destination.Add(SquadPose2.Value);
            if (SquadPose3.Value.Occupied) destination.Add(SquadPose3.Value);
        }

        /// <summary>
        /// Returns world positions of all active squad players (Host + connected Co-op clients)
        /// so <see cref="LargeMapWorldRuntime"/> streams POIs around every teammate.
        /// </summary>
        public IReadOnlyList<Vector3> GatherActiveSquadPositions(Vector3 hostFallbackPos)
        {
            GatherActiveSquadPositions(hostFallbackPos, _squadPositionsBuffer);
            return _squadPositionsBuffer;
        }

        public void GatherActiveSquadPositions(Vector3 hostFallbackPos, List<Vector3> output)
        {
            if (output == null)
            {
                return;
            }

            output.Clear();
            bool hostActive = _coordinator == null || _coordinator.IsHostActiveInWorld;
            if (hostActive)
            {
                output.Add(hostFallbackPos);
            }

            CoopRaidParticipantSystem pSys = _coordinator != null ? _coordinator.ParticipantSystem : null;
            foreach (KeyValuePair<ulong, CoopPlayerPoseNetData> kvp in _serverClientPoses)
            {
                CoopPlayerPoseNetData pose = kvp.Value;
                if (!IsRemotePoseActiveInWorld(pose, pSys))
                {
                    continue;
                }

                output.Add(pose.Position);
            }
        }

        public void GatherActiveSquadPositionsAndForwards(
            Vector3 hostFallbackPos,
            Vector3 hostFallbackForward,
            bool hostIsActive,
            List<Vector3> positionsOut,
            List<Vector3> forwardsOut)
        {
            if (positionsOut == null || forwardsOut == null)
            {
                return;
            }

            positionsOut.Clear();
            forwardsOut.Clear();

            if (hostIsActive)
            {
                positionsOut.Add(hostFallbackPos);
                Vector3 hostFwdXz = new Vector3(hostFallbackForward.x, 0f, hostFallbackForward.z);
                if (hostFwdXz.sqrMagnitude > 0.0001f)
                {
                    hostFwdXz.Normalize();
                }
                else
                {
                    hostFwdXz = Vector3.forward;
                }

                forwardsOut.Add(hostFwdXz);
            }

            CoopRaidParticipantSystem pSys = _coordinator != null ? _coordinator.ParticipantSystem : null;
            foreach (KeyValuePair<ulong, CoopPlayerPoseNetData> kvp in _serverClientPoses)
            {
                CoopPlayerPoseNetData pose = kvp.Value;
                if (!IsRemotePoseActiveInWorld(pose, pSys))
                {
                    continue;
                }

                float yawRad = pose.YawDegrees * Mathf.Deg2Rad;
                positionsOut.Add(pose.Position);
                forwardsOut.Add(new Vector3(Mathf.Sin(yawRad), 0f, Mathf.Cos(yawRad)));
            }
        }

        private static bool IsRemotePoseActiveInWorld(CoopPlayerPoseNetData pose, CoopRaidParticipantSystem pSys)
        {
            if (!pose.Occupied || pose.IsDead)
            {
                return false;
            }

            var life = (PlayerLifeState)pose.LifeState;
            if (life == PlayerLifeState.Dead || life == PlayerLifeState.Extracted)
            {
                return false;
            }

            if (pSys != null && pSys.TryGetParticipant(pose.ClientId, out CoopRaidParticipantState pState))
            {
                if (pState.IsDisconnected || pState.LifeState == PlayerLifeState.Dead || pState.LifeState == PlayerLifeState.Extracted)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Host-only synchronization of compact simulation state into NGO NetworkVariables.
        /// </summary>
        public void PushAuthoritativeState()
        {
            if (!IsSpawned || !IsServer || _coordinator == null)
            {
                return;
            }

            int phase = (int)_coordinator.CurrentPhase;
            if (LoopPhase.Value != phase) LoopPhase.Value = phase;

            if (!HasValidSquadSpawn.Value && _coordinator.HasValidHostSquadSpawn)
            {
                SquadSpawnPosition.Value = _coordinator.HostSquadSpawnPosition;
                SquadSpawnYawDegrees.Value = _coordinator.HostSquadSpawnYawDegrees;
                HasValidSquadSpawn.Value = true;
            }

            int hp = _coordinator.CombatBridge != null && _coordinator.CombatBridge.CombatState != null
                ? _coordinator.CombatBridge.CombatState.CurrentHp
                : 100;
            if (PlayerHp.Value != hp) PlayerHp.Value = hp;

            bool infected = _coordinator.Infection != null && _coordinator.Infection.IsInfected;
            if (PlayerInfected.Value != infected) PlayerInfected.Value = infected;

            float infRem = _coordinator.Infection != null ? (float)_coordinator.Infection.RemainingSeconds : 0f;
            if (Mathf.Abs(InfectionRemainingSeconds.Value - infRem) > 0.05f) InfectionRemainingSeconds.Value = infRem;

            float raidRem = _coordinator.Extraction != null ? (float)_coordinator.Extraction.RaidRemainingSeconds : 0f;
            if (Mathf.Abs(RaidRemainingSeconds.Value - raidRem) > 0.05f) RaidRemainingSeconds.Value = raidRem;

            bool exActive = _coordinator.Extraction != null && _coordinator.Extraction.IsExtracting;
            if (ExtractionActive.Value != exActive) ExtractionActive.Value = exActive;

            bool exLoud = exActive && _coordinator.Extraction.ActiveZone != null && _coordinator.Extraction.ActiveZone.EmitsAlarmNoise;
            if (ExtractionIsLoud.Value != exLoud) ExtractionIsLoud.Value = exLoud;

            int kills = _coordinator.CurrentRaidKills;
            if (RaidKills.Value != kills) RaidKills.Value = kills;

            int effMaxHp = _coordinator.CombatBridge != null && _coordinator.CombatBridge.CombatState != null
                ? _coordinator.CombatBridge.CombatState.EffectiveMaxHp
                : 100;
            if (PlayerEffectiveMaxHp.Value != effMaxHp) PlayerEffectiveMaxHp.Value = effMaxHp;

            PlayerSurvivalState survival = _coordinator.Survival;
            if (survival != null)
            {
                if (Mathf.Abs(PlayerHunger.Value - survival.Hunger) > 0.2f) PlayerHunger.Value = survival.Hunger;
                if (Mathf.Abs(PlayerThirst.Value - survival.Thirst) > 0.2f) PlayerThirst.Value = survival.Thirst;
                if (PlayerBleedStacks.Value != survival.BleedStacks) PlayerBleedStacks.Value = survival.BleedStacks;
                if (Mathf.Abs(PlayerWeightKg.Value - survival.CurrentCarryWeightKg) > 0.05f) PlayerWeightKg.Value = survival.CurrentCarryWeightKg;
                if (PlayerUsingItem.Value != survival.IsUsingItem) PlayerUsingItem.Value = survival.IsUsingItem;
            }

            if (_coordinator.Atmosphere != null)
            {
                int tod = (int)_coordinator.Atmosphere.TimeOfDay;
                if (TimeOfDayPreset.Value != tod) TimeOfDayPreset.Value = tod;
            }

            if (_cachedLargeMapRuntime == null)
            {
                _cachedLargeMapRuntime = FindAnyObjectByType<LargeMapWorldRuntime>();
            }

            if (_cachedLargeMapRuntime != null)
            {
                if (ActivePoiZonesCount.Value != _cachedLargeMapRuntime.ActivePoiZoneCount) ActivePoiZonesCount.Value = _cachedLargeMapRuntime.ActivePoiZoneCount;
                if (SpawnedHordeWaves.Value != _cachedLargeMapRuntime.SpawnedHordeWaves) SpawnedHordeWaves.Value = _cachedLargeMapRuntime.SpawnedHordeWaves;
                if (RaidLootSeed.Value != _cachedLargeMapRuntime.ActiveWorldLootSeed) RaidLootSeed.Value = _cachedLargeMapRuntime.ActiveWorldLootSeed;
            }

            int aliveZombies = 0;
            IReadOnlyList<ZombieEnemyController> zombies = _coordinator.ActiveZombies;
            for (int i = 0; i < zombies.Count; i++)
            {
                if (zombies[i] != null && zombies[i].isActiveAndEnabled && zombies[i].IsAlive) aliveZombies++;
            }
            if (AliveZombiesCount.Value != aliveZombies) AliveZombiesCount.Value = aliveZombies;

            int aliveRaiders = 0;
            IReadOnlyList<RaiderEnemyController> raiders = _coordinator.ActiveRaiders;
            for (int i = 0; i < raiders.Count; i++)
            {
                if (raiders[i] != null && raiders[i].isActiveAndEnabled && raiders[i].IsAlive) aliveRaiders++;
            }
            if (AliveRaidersCount.Value != aliveRaiders) AliveRaidersCount.Value = aliveRaiders;

            PushRaiderOutpostStateAsHost();
            PushSquadPosesAsHost();
            PushParticipantSnapshotsAsHost();
        }

        public void PushRaiderOutpostStateAsHost()
        {
            if (!IsSpawned || !IsServer)
            {
                return;
            }

            if (_cachedLargeMapRuntime == null)
            {
                _cachedLargeMapRuntime = FindAnyObjectByType<LargeMapWorldRuntime>();
            }

            RaiderOutpostRuntime outpost = _cachedLargeMapRuntime != null ? _cachedLargeMapRuntime.OutpostRuntime : null;
            CoopRaiderOutpostNetState next = default;
            if (outpost != null && outpost.HasActiveOutpost)
            {
                next = new CoopRaiderOutpostNetState
                {
                    HasOutpost = true,
                    OutpostSeed = outpost.ActivePlan != null ? outpost.ActivePlan.RaidSeed : _cachedLargeMapRuntime.ActiveWorldLootSeed,
                    BuildingId = outpost.ActiveBuildingId ?? string.Empty,
                    Center = outpost.ActiveOutpostCenter,
                    YawDegrees = outpost.ActiveOutpostYawDegrees,
                    ChestOpened = outpost.OutpostChest != null && outpost.OutpostChest.IsOpened,
                    TripwireStateMask = outpost.BuildTripwireStateMask()
                };
            }

            if (!RaiderOutpostState.Value.Equals(next))
            {
                RaiderOutpostState.Value = next;
            }
        }

        /// <summary>
        /// Allows host or tests to register/update a remote Co-op teammate pose directly (Host-only)
        /// and verify 3D Char_Survivor_Hub spawning while keeping local player First-Person.
        /// </summary>
        public void UpsertRemoteSquadPoseAsHost(CoopPlayerPoseNetData pose)
        {
            if (!IsSpawned || !IsServer || !pose.Occupied)
            {
                return;
            }

            _serverClientPoses[pose.ClientId] = pose;
            PushSquadPosesAsHost();
            SyncRemotePlayerAvatars(NetworkManager != null ? NetworkManager.LocalClientId : 0UL);
        }

        public void PushEnemyAndLootSnapshot()
        {
            if (!IsSpawned || !IsServer || _coordinator == null)
            {
                return;
            }

            // BUG-054: Prioritize enemies by minimum distance to ANY active squad member (Host + Clients)
            // with a guaranteed Raider quota and scaled capacity (96) while staying well inside NGO/SDR packet limits.
            Vector3 hostPos = _cachedLocalController != null
                ? _cachedLocalController.transform.position
                : (_coordinator.PlayerController != null ? _coordinator.PlayerController.transform.position : Vector3.zero);
            IReadOnlyList<Vector3> squadPositions = GatherActiveSquadPositions(hostPos);

            _zombieDistScratch.Clear();
            IReadOnlyList<ZombieEnemyController> zombies = _coordinator.ActiveZombies;
            for (int i = 0; i < zombies.Count; i++)
            {
                ZombieEnemyController z = zombies[i];
                if (z == null || !z.gameObject.activeInHierarchy || !z.enabled || z.IsClientReplicaOnly) continue;
                float minSq = ComputeMinSquaredDistanceToSquad(z.transform.position, squadPositions);
                // BUG-061: Prioritize freshly killed enemies for 4s even beyond 35m so Clients never miss IsDead=true;
                // afterwards deprioritize distant corpses so they don't crowd out live threats.
                float score = !z.IsAlive
                    ? (z.DeadCorpseElapsed < 4.0f ? minSq * 0.25f : (minSq > 1225f ? minSq + 25000f : minSq))
                    : minSq;
                _zombieDistScratch.Add(new ScoredZombie { Controller = z, PriorityScoreSq = score });
            }
            _zombieDistScratch.Sort(CompareScoredZombies);

            _raiderDistScratch.Clear();
            IReadOnlyList<RaiderEnemyController> raiders = _coordinator.ActiveRaiders;
            for (int i = 0; i < raiders.Count; i++)
            {
                RaiderEnemyController r = raiders[i];
                if (r == null || !r.gameObject.activeInHierarchy || !r.enabled) continue;
                float minSq = ComputeMinSquaredDistanceToSquad(r.transform.position, squadPositions);
                float score = !r.IsAlive
                    ? (r.DeadCorpseElapsed < 4.0f ? minSq * 0.25f : (minSq > 1225f ? minSq + 25000f : minSq))
                    : minSq;
                _raiderDistScratch.Add(new ScoredRaider { Controller = r, PriorityScoreSq = score });
            }
            _raiderDistScratch.Sort(CompareScoredRaiders);

            _enemyPushBuffer.Clear();
            int reservedRaiders = Math.Min(_raiderDistScratch.Count, GuaranteedRaiderSlots);
            int maxZombies = Math.Max(0, MaxReplicatedEnemies - reservedRaiders);
            int zombieTake = Math.Min(_zombieDistScratch.Count, maxZombies);

            for (int i = 0; i < zombieTake; i++)
            {
                ZombieEnemyController z = _zombieDistScratch[i].Controller;
                _enemyPushBuffer.Add(new CoopEnemyNetEntry
                {
                    EntityId = z.EnemyId,
                    Kind = 0,
                    StyleOrArchetype = ZombieEnemyController.PackZombieArchetypeVariantByte(z.Archetype, z.VariantIndex),
                    Position = z.transform.position,
                    YawDegrees = z.transform.eulerAngles.y,
                    MoveSpeed = z.CurrentMoveSpeed,
                    IsAlertOrAiming = z.IsChasingOrAttacking,
                    IsDead = !z.IsAlive,
                    EventSeq = z.CurrentAnimEventSeq,
                    EventKind = z.LastAnimEventKind
                });
            }

            int remainingForRaiders = Math.Max(0, MaxReplicatedEnemies - _enemyPushBuffer.Count);
            int raiderTake = Math.Min(_raiderDistScratch.Count, remainingForRaiders);
            for (int i = 0; i < raiderTake; i++)
            {
                RaiderEnemyController r = _raiderDistScratch[i].Controller;
                _enemyPushBuffer.Add(new CoopEnemyNetEntry
                {
                    EntityId = r.RaiderId,
                    Kind = 1,
                    StyleOrArchetype = RaiderEnemyController.PackRaiderStyleRoleByte(r.ActiveRole, r.IsFlashlightLit),
                    Position = r.transform.position,
                    YawDegrees = r.transform.eulerAngles.y,
                    MoveSpeed = r.CurrentMoveSpeed,
                    IsAlertOrAiming = r.IsAimingOrEngaging,
                    IsDead = !r.IsAlive,
                    EventSeq = r.CurrentAnimEventSeq,
                    EventKind = r.LastAnimEventKind
                });
            }

            _lootedIdxBuffer.Clear();
            IReadOnlyList<LootContainerInteractable> containers = _coordinator.LootContainers;
            for (int i = 0; i < containers.Count; i++)
            {
                if (containers[i] != null && containers[i].IsLooted)
                {
                    _lootedIdxBuffer.Add(i);
                }
            }

            if (LootedContainersCount.Value != _lootedIdxBuffer.Count)
            {
                LootedContainersCount.Value = _lootedIdxBuffer.Count;
            }

            _lootedSeedSlotIdsBuffer.Clear();
            _coordinator.FillLootedWorldSeedSlotIds(_lootedSeedSlotIdsBuffer);

            _containerStatesBuffer.Clear();
            _coordinator.FillReplicatedContainerStates(_containerStatesBuffer);

            _worldDropsPushBuffer.Clear();
            _worldDropSortScratch.Clear();
            IReadOnlyList<LootContainerInteractable> dynDrops = _coordinator.DynamicLootContainers;
            for (int i = 0; i < dynDrops.Count; i++)
            {
                LootContainerInteractable d = dynDrops[i];
                if (d == null || d.IsLooted || !d.DestroyOnLoot || d.DynamicDropId <= 0)
                {
                    continue;
                }

                _worldDropSortScratch.Add(new ScoredWorldDrop
                {
                    Drop = d,
                    IsKeyOutpost = string.Equals(d.ItemId, "key_raider_outpost", StringComparison.Ordinal),
                    IsRaiderBag = d.IsRaiderLootBag,
                    MinDistSq = ComputeMinSquaredDistanceToSquad(d.transform.position, squadPositions)
                });
            }

            if (_worldDropSortScratch.Count > 32)
            {
                _worldDropSortScratch.Sort(CompareScoredWorldDrops);
            }

            int dropTake = Math.Min(_worldDropSortScratch.Count, 32);
            for (int i = 0; i < dropTake; i++)
            {
                LootContainerInteractable d = _worldDropSortScratch[i].Drop;
                _worldDropsPushBuffer.Add(new CoopWorldDropNetEntry
                {
                    DropId = d.DynamicDropId,
                    ItemId = d.ItemId,
                    Quantity = d.Quantity,
                    Position = d.transform.position,
                    YawDegrees = d.transform.eulerAngles.y,
                    AttachmentFlags = (ushort)d.Attachments,
                    IsRaiderLootBag = d.IsRaiderLootBag
                });
            }

            // A10-08: Idle-Diff-Guard — avoid re-serializing identical snapshots every 80ms; send >=1.0s heartbeat.
            float now = Time.unscaledTime;
            bool heartbeatDue = (now - _lastEntitySnapshotPushTime) >= EntitySnapshotHeartbeatIntervalSeconds;
            if (_hasPushedEntitySnapshot && !heartbeatDue && IsEntitySnapshotContentEqualToLastPushed())
            {
                return;
            }

            CopyLastPushedEntitySnapshot();
            _hasPushedEntitySnapshot = true;
            _lastEntitySnapshotPushTime = now;
            _entitySnapshotRevision++;
            WorldEntitiesSnapshot.Value = new CoopWorldEntitiesSnapshot
            {
                Revision = _entitySnapshotRevision,
                Enemies = _enemyPushBuffer.ToArray(),
                LootedContainerIndices = _lootedIdxBuffer.ToArray(),
                LootedWorldSeedSlotIds = _lootedSeedSlotIdsBuffer.ToArray(),
                DynamicDrops = _worldDropsPushBuffer.ToArray(),
                ContainerStates = _containerStatesBuffer.ToArray()
            };
        }

        private bool IsEntitySnapshotContentEqualToLastPushed()
        {
            if (_enemyPushBuffer.Count != _lastPushedEnemies.Count ||
                _lootedIdxBuffer.Count != _lastPushedLootedIndices.Count ||
                _lootedSeedSlotIdsBuffer.Count != _lastPushedLootedSeedSlotIds.Count ||
                _containerStatesBuffer.Count != _lastPushedContainerStates.Count ||
                _worldDropsPushBuffer.Count != _lastPushedWorldDrops.Count)
            {
                return false;
            }

            for (int i = 0; i < _enemyPushBuffer.Count; i++)
            {
                if (!_enemyPushBuffer[i].Equals(_lastPushedEnemies[i]))
                {
                    return false;
                }
            }

            for (int i = 0; i < _lootedIdxBuffer.Count; i++)
            {
                if (_lootedIdxBuffer[i] != _lastPushedLootedIndices[i])
                {
                    return false;
                }
            }

            for (int i = 0; i < _lootedSeedSlotIdsBuffer.Count; i++)
            {
                if (_lootedSeedSlotIdsBuffer[i] != _lastPushedLootedSeedSlotIds[i])
                {
                    return false;
                }
            }

            for (int i = 0; i < _containerStatesBuffer.Count; i++)
            {
                if (!_containerStatesBuffer[i].Equals(_lastPushedContainerStates[i]))
                {
                    return false;
                }
            }

            for (int i = 0; i < _worldDropsPushBuffer.Count; i++)
            {
                if (!_worldDropsPushBuffer[i].Equals(_lastPushedWorldDrops[i]))
                {
                    return false;
                }
            }

            return true;
        }

        private void CopyLastPushedEntitySnapshot()
        {
            _lastPushedEnemies.Clear();
            for (int i = 0; i < _enemyPushBuffer.Count; i++) _lastPushedEnemies.Add(_enemyPushBuffer[i]);

            _lastPushedLootedIndices.Clear();
            for (int i = 0; i < _lootedIdxBuffer.Count; i++) _lastPushedLootedIndices.Add(_lootedIdxBuffer[i]);

            _lastPushedLootedSeedSlotIds.Clear();
            for (int i = 0; i < _lootedSeedSlotIdsBuffer.Count; i++) _lastPushedLootedSeedSlotIds.Add(_lootedSeedSlotIdsBuffer[i]);

            _lastPushedContainerStates.Clear();
            for (int i = 0; i < _containerStatesBuffer.Count; i++) _lastPushedContainerStates.Add(_containerStatesBuffer[i]);

            _lastPushedWorldDrops.Clear();
            for (int i = 0; i < _worldDropsPushBuffer.Count; i++) _lastPushedWorldDrops.Add(_worldDropsPushBuffer[i]);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone, Delivery = RpcDelivery.Unreliable)]
        public void SubmitClientPoseServerRpc(
            Vector3 worldPosition,
            float yawDegrees,
            bool hasMelee,
            bool hasFirearm,
            string displayName,
            RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (NetworkManager != null && senderId == NetworkManager.LocalClientId)
            {
                return;
            }

            ApplyValidatedClientPoseOnServer(senderId, worldPosition, yawDegrees, hasMelee, hasFirearm, displayName);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone, Delivery = RpcDelivery.Unreliable)]
        public void SubmitClientEquippedPoseServerRpc(
            Vector3 worldPosition,
            float yawDegrees,
            bool hasMelee,
            bool hasFirearm,
            byte weaponIndex,
            ushort attachmentFlags,
            string meleeWeaponId,
            string firearmWeaponId,
            string displayName,
            RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (NetworkManager != null && senderId == NetworkManager.LocalClientId)
            {
                return;
            }

            if (ApplyValidatedClientPoseOnServer(senderId, worldPosition, yawDegrees, hasMelee, hasFirearm, displayName) &&
                _serverClientPoses.TryGetValue(senderId, out CoopPlayerPoseNetData pose))
            {
                pose.WeaponIndex = weaponIndex;
                pose.AttachmentFlags = attachmentFlags;
                pose.MeleeWeaponId = meleeWeaponId ?? string.Empty;
                pose.FirearmWeaponId = firearmWeaponId ?? string.Empty;
                _serverClientPoses[senderId] = pose;

                if (_coordinator != null && _coordinator.ParticipantSystem != null &&
                    _coordinator.ParticipantSystem.TryGetParticipant(senderId, out CoopRaidParticipantState pState) &&
                    pState.CanMoveAndAct)
                {
                    // BUG-062: Single Writer for weapon slots on Host — NEVER let an Unreliable pose packet
                    // overwrite authoritative weapon switches; mirror Host's authoritative slot onto pose instead.
                    pose.WeaponIndex = pState.EquippedWeaponIndex;
                    pose.AttachmentFlags = (ushort)pState.ActiveAttachments;
                    pose.MeleeWeaponId = pState.ActiveMeleeWeaponId ?? string.Empty;
                    pose.FirearmWeaponId = pState.ActiveFirearmWeaponId ?? string.Empty;
                    _serverClientPoses[senderId] = pose;
                }
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone, Delivery = RpcDelivery.Unreliable)]
        public void SubmitClientCombatPoseServerRpc(
            Vector3 worldPosition,
            float yawDegrees,
            bool hasMelee,
            bool hasFirearm,
            byte weaponIndex,
            ushort attachmentFlags,
            string meleeWeaponId,
            string firearmWeaponId,
            bool isAiming,
            byte actionEventSeq,
            byte actionEventKind,
            bool sprintRequested,
            string displayName,
            bool isGrounded = true,
            sbyte leanNormalized = 0,
            RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (NetworkManager != null && senderId == NetworkManager.LocalClientId)
            {
                return;
            }

            if (ApplyValidatedClientPoseOnServer(senderId, worldPosition, yawDegrees, hasMelee, hasFirearm, displayName) &&
                _serverClientPoses.TryGetValue(senderId, out CoopPlayerPoseNetData pose))
            {
                CoopRaidParticipantState pState = null;
                bool hasParticipant = _coordinator != null && _coordinator.ParticipantSystem != null &&
                                      _coordinator.ParticipantSystem.TryGetParticipant(senderId, out pState);
                bool canAct = !hasParticipant || pState.CanMoveAndAct;

                pose.WeaponIndex = weaponIndex;
                pose.AttachmentFlags = attachmentFlags;
                pose.MeleeWeaponId = meleeWeaponId ?? string.Empty;
                pose.FirearmWeaponId = firearmWeaponId ?? string.Empty;
                pose.IsAiming = canAct && isAiming;
                pose.ActionEventSeq = actionEventSeq;
                pose.ActionEventKind = canAct ? actionEventKind : (byte)0;
                pose.LeanNormalized = canAct ? (sbyte)Mathf.Clamp(leanNormalized, -100, 100) : (sbyte)0;

                // Issue #38: Client sends only its sprint/grounded INTENT; Host simulates and owns LegStamina (one writer).
                if (_coordinator != null && _coordinator.ParticipantSystem != null)
                {
                    _coordinator.ParticipantSystem.ReportLocomotionIntent(senderId, canAct && sprintRequested, isGrounded);
                }

                if (hasParticipant && pState.CanMoveAndAct)
                {
                    // BUG-062: Single Writer for weapon slots on Host — NEVER let an Unreliable pose packet
                    // overwrite authoritative weapon switches; mirror Host's authoritative slot onto pose instead.
                    pose.WeaponIndex = pState.EquippedWeaponIndex;
                    pose.AttachmentFlags = (ushort)pState.ActiveAttachments;
                    pose.MeleeWeaponId = pState.ActiveMeleeWeaponId ?? string.Empty;
                    pose.FirearmWeaponId = pState.ActiveFirearmWeaponId ?? string.Empty;
                    pose.Slot1WeaponId = pState.Slot1WeaponId ?? string.Empty;
                    pose.Slot2WeaponId = pState.Slot2WeaponId ?? string.Empty;
                    pose.Slot1AttachmentFlags = (ushort)pState.Slot1Attachments;
                    pose.Slot2AttachmentFlags = (ushort)pState.Slot2Attachments;
                    pose.ActiveSlotIndex = pState.ActiveSlotIndex;
                    pose.IsFlashlightOn = pState.IsFlashlightOn;
                    pose.IsExtracting = pState.IsExtracting;
                }

                _serverClientPoses[senderId] = pose;
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void SubmitClientJumpServerRpc(Vector3 worldPos, RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (!TryValidateClientJumpOrLandOnServer(senderId, worldPos, out Vector3 authoritativePos))
            {
                return;
            }

            CombatAndNoiseConfig combatConfig = _coordinator.CombatBridge != null && _coordinator.CombatBridge.Config != null
                ? _coordinator.CombatBridge.Config
                : CombatAndNoiseConfig.Default();
            var simPos = new SimVector3(authoritativePos.x, authoritativePos.y, authoritativePos.z);

            if (!_coordinator.ParticipantSystem.TryConsumeParticipantJump(
                    senderId,
                    combatConfig,
                    simPos,
                    _coordinator.NoiseBus,
                    _coordinator.CurrentRaidElapsedSeconds,
                    0))
            {
                return;
            }

            // Immediately mark client airborne on Host so TickRemoteLegStamina won't drain sprint stamina before the next pose packet.
            _coordinator.ParticipantSystem.ReportLocomotionIntent(senderId, sprintRequested: false, isGrounded: false);

            if (_cachedAudio == null)
            {
                _cachedAudio = FindAnyObjectByType<ZseProceduralAudio>();
            }

            _cachedAudio?.PlayWorldJumpTakeoff(authoritativePos);
            BroadcastWorldLocomotionAudioClientRpc(senderId, isLanding: false, authoritativePos, 0f);
            PushParticipantSnapshotsAsHost();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void SubmitClientLandedServerRpc(Vector3 worldPos, float impactSpeedMps, RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (!TryValidateClientJumpOrLandOnServer(senderId, worldPos, out Vector3 authoritativePos))
            {
                return;
            }

            if (!SimMath.IsFinite(impactSpeedMps) || impactSpeedMps <= 0f)
            {
                return;
            }

            float clampedImpactSpeed = Mathf.Clamp(impactSpeedMps, 0f, 35f);
            CombatAndNoiseConfig combatConfig = _coordinator.CombatBridge != null && _coordinator.CombatBridge.Config != null
                ? _coordinator.CombatBridge.Config
                : CombatAndNoiseConfig.Default();
            var simPos = new SimVector3(authoritativePos.x, authoritativePos.y, authoritativePos.z);

            if (!_coordinator.ParticipantSystem.NotifyParticipantLanded(
                    senderId,
                    combatConfig,
                    simPos,
                    clampedImpactSpeed,
                    _coordinator.NoiseBus,
                    _coordinator.CurrentRaidElapsedSeconds,
                    0))
            {
                return;
            }

            if (_cachedAudio == null)
            {
                _cachedAudio = FindAnyObjectByType<ZseProceduralAudio>();
            }

            _cachedAudio?.PlayWorldLand(authoritativePos, clampedImpactSpeed);
            BroadcastWorldLocomotionAudioClientRpc(senderId, isLanding: true, authoritativePos, clampedImpactSpeed);
        }

        public void BroadcastWorldJumpAudioAsHost(Vector3 worldPos)
        {
            if (!IsSpawned || !IsServer)
            {
                return;
            }

            ulong hostId = NetworkManager != null ? NetworkManager.LocalClientId : 0UL;
            BroadcastWorldLocomotionAudioClientRpc(hostId, isLanding: false, worldPos, 0f);
        }

        public void BroadcastWorldLandAudioAsHost(Vector3 worldPos, float impactSpeedMps)
        {
            if (!IsSpawned || !IsServer || !SimMath.IsFinite(impactSpeedMps) ||
                impactSpeedMps < LegStaminaRules.MinLandNoiseImpactSpeedMps)
            {
                return;
            }

            ulong hostId = NetworkManager != null ? NetworkManager.LocalClientId : 0UL;
            BroadcastWorldLocomotionAudioClientRpc(hostId, isLanding: true, worldPos, Mathf.Clamp(impactSpeedMps, 0f, 35f));
        }

        [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Unreliable)]
        public void BroadcastWorldLocomotionAudioClientRpc(
            ulong actorClientId,
            bool isLanding,
            Vector3 worldPos,
            float impactSpeedMps)
        {
            if (IsServer)
            {
                return;
            }

            ulong localClientId = NetworkManager != null ? NetworkManager.LocalClientId : ulong.MaxValue;
            if (actorClientId == localClientId)
            {
                return;
            }

            if (_cachedAudio == null)
            {
                _cachedAudio = FindAnyObjectByType<ZseProceduralAudio>();
            }

            if (_cachedAudio == null)
            {
                return;
            }

            if (isLanding)
            {
                _cachedAudio.PlayWorldLand(worldPos, impactSpeedMps);
            }
            else
            {
                _cachedAudio.PlayWorldJumpTakeoff(worldPos);
            }
        }

        private bool TryValidateClientJumpOrLandOnServer(ulong senderId, Vector3 claimedWorldPos, out Vector3 authoritativePos)
        {
            authoritativePos = Vector3.zero;
            if (_coordinator == null || _coordinator.ParticipantSystem == null)
            {
                return false;
            }

            if (NetworkManager != null && senderId == NetworkManager.LocalClientId)
            {
                return false;
            }

            if (!SimMath.IsFinite(claimedWorldPos.x) || !SimMath.IsFinite(claimedWorldPos.y) || !SimMath.IsFinite(claimedWorldPos.z) ||
                Mathf.Abs(claimedWorldPos.x) > MaxValidWorldCoordAbs ||
                Mathf.Abs(claimedWorldPos.y) > MaxValidWorldCoordAbs ||
                Mathf.Abs(claimedWorldPos.z) > MaxValidWorldCoordAbs)
            {
                return false;
            }

            if (!_coordinator.ParticipantSystem.TryGetParticipant(senderId, out CoopRaidParticipantState pState) ||
                !pState.CanMoveAndAct)
            {
                return false;
            }

            // Plausibility check against Host-known participant position (prevents remote noise-lure spoofing).
            Vector3 knownPos = new Vector3(pState.PosX, pState.PosY, pState.PosZ);
            float maxDistSq = MaxClientLootDistanceFromServerPoseMeters * MaxClientLootDistanceFromServerPoseMeters;
            authoritativePos = (claimedWorldPos - knownPos).sqrMagnitude > maxDistSq ? knownPos : claimedWorldPos;
            return true;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void SubmitClientProgressionServerRpc(
            string skillRanksPacked,
            string crewRolesPacked,
            bool isCrewUndersupplied,
            RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (_coordinator == null || (NetworkManager != null && senderId == NetworkManager.LocalClientId))
            {
                return;
            }

            _coordinator.ApplyClientProgressionOnHost(senderId, skillRanksPacked, crewRolesPacked, isCrewUndersupplied);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientJoinRaidParticipantServerRpc(
            string displayName,
            string meleeWeaponId,
            string firearmWeaponId,
            string ammoItemId,
            ushort attachmentFlags,
            int totalAmmo,
            bool hasMelee,
            bool hasFirearm,
            int bandageCount,
            int medkitCount,
            int foodCount,
            int waterCount,
            bool hasAntidoteInSecure,
            RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (_coordinator == null || (NetworkManager != null && senderId == NetworkManager.LocalClientId))
            {
                return;
            }

            // A10-05: Block mid-raid resupply exploit via re-registration after combat/loot or after the single pre-combat resync.
            CoopRaidParticipantState existingParticipant = null;
            bool hadExistingParticipant = _coordinator.ParticipantSystem != null &&
                                          _coordinator.ParticipantSystem.TryGetParticipant(senderId, out existingParticipant);
            if (hadExistingParticipant &&
                (existingParticipant.HasEnteredCombatOrLoot ||
                 (existingParticipant.HasCompletedInitialRegistration && existingParticipant.HasCompletedActiveRaidResync)))
            {
                return;
            }

            int assignedSlot = ResolveServerClientSquadSlot(senderId);
            Vector3 initialPos;
            if (_serverClientPoses.TryGetValue(senderId, out CoopPlayerPoseNetData pose) && pose.Occupied)
            {
                initialPos = pose.Position;
            }
            else if (HasValidSquadSpawn.Value)
            {
                initialPos = ComputeGroundedFormationSpawnPosition(
                    SquadSpawnPosition.Value,
                    SquadSpawnYawDegrees.Value,
                    assignedSlot);
            }
            else if (_coordinator.HasValidHostSquadSpawn)
            {
                initialPos = ComputeGroundedFormationSpawnPosition(
                    _coordinator.HostSquadSpawnPosition,
                    _coordinator.HostSquadSpawnYawDegrees,
                    assignedSlot);
            }
            else
            {
                initialPos = Vector3.zero;
            }

            _coordinator.RegisterOrUpdateClientParticipantOnHost(
                senderId,
                displayName,
                meleeWeaponId,
                firearmWeaponId,
                ammoItemId,
                (WeaponAttachmentFlags)attachmentFlags,
                totalAmmo,
                hasMelee,
                hasFirearm,
                initialPos,
                bandageCount,
                medkitCount,
                foodCount,
                waterCount,
                hasAntidoteInSecure,
                enforceAntiResupply: true);

            if (hadExistingParticipant && existingParticipant.HasCompletedInitialRegistration)
            {
                _coordinator.ParticipantSystem?.MarkParticipantCompletedActiveRaidResync(senderId);
            }

            PushAuthoritativeState();

            if (HasValidSquadSpawn.Value)
            {
                TeleportClientToSquadSpawnClientRpc(
                    SquadSpawnPosition.Value,
                    SquadSpawnYawDegrees.Value,
                    assignedSlot,
                    RpcTarget.Single(senderId, RpcTargetUse.Temp));
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientJoinRaidParticipantDualSlotServerRpc(
            string displayName,
            string slot1WeaponId,
            ushort slot1AttachmentFlags,
            string slot2WeaponId,
            ushort slot2AttachmentFlags,
            byte activeSlotIndex,
            string slot1AmmoItemId,
            int slot1AmmoCount,
            string slot2AmmoItemId,
            int slot2AmmoCount,
            int bandageCount,
            int medkitCount,
            int foodCount,
            int waterCount,
            int antidoteCountInSecure,
            bool isInitialSync = true,
            RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (_coordinator == null || (NetworkManager != null && senderId == NetworkManager.LocalClientId))
            {
                return;
            }

            // A10-05: Block mid-raid resupply exploit after combat/loot or after the single server-tracked pre-combat resync.
            CoopRaidParticipantState existingParticipant = null;
            bool hadExistingParticipant = _coordinator.ParticipantSystem != null &&
                                          _coordinator.ParticipantSystem.TryGetParticipant(senderId, out existingParticipant);
            if (hadExistingParticipant &&
                (existingParticipant.HasEnteredCombatOrLoot ||
                 (existingParticipant.HasCompletedInitialRegistration && existingParticipant.HasCompletedActiveRaidResync)))
            {
                return;
            }

            int assignedSlot = ResolveServerClientSquadSlot(senderId);
            Vector3 initialPos;
            bool hadExistingPose = _serverClientPoses.TryGetValue(senderId, out CoopPlayerPoseNetData existingPose) && existingPose.Occupied;
            if (hadExistingPose)
            {
                initialPos = existingPose.Position;
            }
            else if (HasValidSquadSpawn.Value)
            {
                initialPos = ComputeGroundedFormationSpawnPosition(
                    SquadSpawnPosition.Value,
                    SquadSpawnYawDegrees.Value,
                    assignedSlot);
            }
            else if (_coordinator.HasValidHostSquadSpawn)
            {
                initialPos = ComputeGroundedFormationSpawnPosition(
                    _coordinator.HostSquadSpawnPosition,
                    _coordinator.HostSquadSpawnYawDegrees,
                    assignedSlot);
            }
            else
            {
                initialPos = Vector3.zero;
            }

            _coordinator.RegisterOrUpdateClientParticipantDualSlotOnHost(
                senderId,
                displayName,
                slot1WeaponId,
                slot1AttachmentFlags,
                slot2WeaponId,
                slot2AttachmentFlags,
                activeSlotIndex,
                slot1AmmoItemId,
                slot1AmmoCount,
                slot2AmmoItemId,
                slot2AmmoCount,
                bandageCount,
                medkitCount,
                foodCount,
                waterCount,
                antidoteCountInSecure,
                isInitialSync);

            if (hadExistingParticipant && existingParticipant.HasCompletedInitialRegistration)
            {
                _coordinator.ParticipantSystem?.MarkParticipantCompletedActiveRaidResync(senderId);
            }

            if (!hadExistingPose && initialPos.sqrMagnitude > 0.0001f)
            {
                _coordinator.ParticipantSystem?.UpdateValidatedPosition(senderId, initialPos.x, initialPos.y, initialPos.z);
            }

            PushAuthoritativeState();

            if (isInitialSync)
            {
                // MS1-07: Replay already-visited POIs to slower-loading clients so VisitPoi contracts remain completable.
                _coordinator.ReplayVisitedPoisToClient(senderId);
            }

            if (isInitialSync && HasValidSquadSpawn.Value)
            {
                TeleportClientToSquadSpawnClientRpc(
                    SquadSpawnPosition.Value,
                    SquadSpawnYawDegrees.Value,
                    assignedSlot,
                    RpcTarget.Single(senderId, RpcTargetUse.Temp));
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientModifyWeaponAttachmentServerRpc(
            byte targetKind,
            string weaponPlacementId,
            string modItemId,
            bool attach,
            bool modInSecure,
            string targetWeaponId = "",
            ushort targetPriorAttachmentFlags = 0,
            RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (_coordinator == null || (NetworkManager != null && senderId == NetworkManager.LocalClientId))
            {
                return;
            }

            _coordinator.ApplyClientModifyWeaponAttachmentOnHost(
                senderId,
                targetKind,
                weaponPlacementId,
                modItemId,
                attach,
                modInSecure,
                targetWeaponId,
                (WeaponAttachmentFlags)targetPriorAttachmentFlags);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientInventoryTransferServerRpc(
            string itemId,
            int quantity,
            ushort attachmentFlags,
            bool fromSecure,
            RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (_coordinator == null || (NetworkManager != null && senderId == NetworkManager.LocalClientId))
            {
                return;
            }

            _coordinator.ApplyClientInventoryTransferOnHost(senderId, itemId, quantity, attachmentFlags, fromSecure);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientInventorySplitServerRpc(
            string itemId,
            int splitAmount,
            bool inSecure,
            RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (_coordinator == null || (NetworkManager != null && senderId == NetworkManager.LocalClientId))
            {
                return;
            }

            _coordinator.ApplyClientInventorySplitOnHost(senderId, itemId, splitAmount, inSecure);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientInventoryCrossGridSplitServerRpc(
            string itemId,
            int splitAmount,
            bool fromSecure,
            bool targetInSecure,
            RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (_coordinator == null || (NetworkManager != null && senderId == NetworkManager.LocalClientId))
            {
                return;
            }

            _coordinator.ApplyClientInventorySplitOnHost(senderId, itemId, splitAmount, fromSecure, targetInSecure);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientSetFlashlightServerRpc(bool isOn, RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (_coordinator == null || (NetworkManager != null && senderId == NetworkManager.LocalClientId))
            {
                return;
            }

            _coordinator.ApplyClientSetFlashlightOnHost(senderId, isOn);
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void NotifyClientMovementImpulseClientRpc(
            ulong targetClientId,
            float slowSeconds,
            float slowMultiplier,
            Vector3 knockbackImpulse)
        {
            if (NetworkManager != null && NetworkManager.LocalClientId == targetClientId && !IsServer)
            {
                _coordinator?.ApplyClientMovementImpulse(slowSeconds, slowMultiplier, knockbackImpulse);
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        public void NotifyClientRaidOutcomeDetailedClientRpc(
            ulong targetClientId,
            bool extracted,
            bool infected,
            int kills,
            int zombieKills,
            int raiderKills,
            int headshotKills,
            float raidDurationSeconds,
            bool isNightRaid,
            byte outcomeOverride = 255)
        {
            if (NetworkManager != null && NetworkManager.LocalClientId == targetClientId && !IsServer)
            {
                _coordinator?.ApplyAuthoritativeClientRaidOutcomeDetailed(
                    extracted,
                    infected,
                    kills,
                    zombieKills,
                    raiderKills,
                    headshotKills,
                    raidDurationSeconds,
                    isNightRaid,
                    outcomeOverride);
            }
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void TeleportClientToSquadSpawnClientRpc(
            Vector3 hostSpawnPos,
            float hostSpawnYawDegrees,
            int squadSlotIndex,
            RpcParams rpcParams = default)
        {
            if (IsServer)
            {
                return;
            }

            ApplyClientSquadSpawn(hostSpawnPos, hostSpawnYawDegrees, squadSlotIndex);
        }

        public bool TryApplyClientSquadSpawnIfReady()
        {
            if (IsServer)
            {
                return true;
            }

            if (_clientHasAppliedSquadSpawn)
            {
                return true;
            }

            if (!IsSpawned || !HasValidSquadSpawn.Value)
            {
                return false;
            }

            int slotIndex = ResolveLocalClientSquadSlot();
            ApplyClientSquadSpawn(SquadSpawnPosition.Value, SquadSpawnYawDegrees.Value, slotIndex);
            return _clientHasAppliedSquadSpawn;
        }

        private void ApplyClientSquadSpawn(Vector3 hostSpawnPos, float hostSpawnYawDegrees, int squadSlotIndex)
        {
            if (IsServer || _clientHasAppliedSquadSpawn)
            {
                return;
            }

            if (_cachedLocalController == null)
            {
                _cachedLocalController = FindAnyObjectByType<ThirdPersonCapsuleController>();
            }

            if (_cachedLocalController == null)
            {
                return;
            }

            Vector3 groundedFootPos = ComputeGroundedFormationSpawnPosition(
                hostSpawnPos,
                hostSpawnYawDegrees,
                squadSlotIndex,
                _cachedLocalController.transform);
            // BUG-051: Lift by CapsuleCenterHeightAboveFeet so CharacterController sits flush on ground with 0 depenetration pop!
            Vector3 capsuleSpawnPos = groundedFootPos + (Vector3.up * _cachedLocalController.CapsuleCenterHeightAboveFeet);
            Quaternion spawnRot = Quaternion.Euler(0f, Mathf.Repeat(hostSpawnYawDegrees, 360f), 0f);
            _cachedLocalController.TeleportTo(capsuleSpawnPos, spawnRot);
            _clientHasAppliedSquadSpawn = true;
            _hasSentClientPose = false;
            _clientPoseSendCooldown = 0f;

            _coordinator?.OnClientSquadSpawnApplied(capsuleSpawnPos, hostSpawnYawDegrees);
        }

        private int ResolveServerClientSquadSlot(ulong clientId)
        {
            CoopRaidParticipantSystem pSys = _coordinator != null ? _coordinator.ParticipantSystem : null;
            ulong hostId = NetworkManager != null ? NetworkManager.LocalClientId : 0UL;
            if (pSys != null)
            {
                int slot = 1;
                for (int i = 0; i < pSys.Participants.Count; i++)
                {
                    CoopRaidParticipantState p = pSys.Participants[i];
                    if (p == null || p.ClientId == hostId) continue;
                    if (p.ClientId == clientId)
                    {
                        return Math.Clamp(slot, 1, 3);
                    }

                    slot++;
                }

                return Math.Clamp(slot, 1, 3);
            }

            return clientId > 0UL ? 1 + (int)((clientId - 1UL) % 3UL) : 1;
        }

        private int ResolveLocalClientSquadSlot()
        {
            ulong localId = NetworkManager != null ? NetworkManager.LocalClientId : 1UL;
            if (SquadPose1.Value.Occupied && SquadPose1.Value.ClientId == localId) return 1;
            if (SquadPose2.Value.Occupied && SquadPose2.Value.ClientId == localId) return 2;
            if (SquadPose3.Value.Occupied && SquadPose3.Value.ClientId == localId) return 3;

            if (ParticipantSnapshot1.Value.Occupied && ParticipantSnapshot1.Value.ClientId == localId) return 1;
            if (ParticipantSnapshot2.Value.Occupied && ParticipantSnapshot2.Value.ClientId == localId) return 2;
            if (ParticipantSnapshot3.Value.Occupied && ParticipantSnapshot3.Value.ClientId == localId) return 3;

            return localId > 0UL ? 1 + (int)((localId - 1UL) % 3UL) : 1;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientWeaponSwitchServerRpc(byte targetSlotIndex, RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            _coordinator?.ApplyClientWeaponSwitchOnHost(senderId, targetSlotIndex);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientCycleFireModeServerRpc(RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            _coordinator?.ApplyClientCycleFireModeOnHost(senderId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientReloadServerRpc(RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            _coordinator?.ApplyClientReloadOnHost(senderId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientAttackServerRpc(Vector3 muzzleOrigin, Vector3 aimDirection, byte weaponIndex, RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            _coordinator?.ApplyClientAttackOnHost(senderId, muzzleOrigin, aimDirection, weaponIndex);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientUseItemServerRpc(string itemId, string instanceId, bool fromSecure, RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            _coordinator?.ApplyClientUseItemOnHost(senderId, itemId, instanceId, fromSecure);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientCancelItemUseServerRpc(RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            _coordinator?.ApplyClientCancelItemUseOnHost(senderId);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void NotifyClientDirectionalDamageClientRpc(
            Vector3 attackerWorldPos,
            int damage,
            byte sourceKind,
            RpcParams rpcParams = default)
        {
            if (IsServer || _coordinator == null)
            {
                return;
            }

            _coordinator.TriggerLocalDirectionalDamage(
                attackerWorldPos,
                damage,
                (DirectionalDamageSourceKind)sourceKind);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void NotifyClientReloadStageClientRpc(
            byte stage,
            byte variantIndex,
            RpcParams rpcParams = default)
        {
            if (IsServer || _coordinator == null)
            {
                return;
            }

            _coordinator.ApplyClientReloadStageFeedback(
                (WeaponReloadFoleyStage)stage,
                variantIndex);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void NotifyClientCombatFeedbackClientRpc(
            byte feedbackKind,
            byte weaponSlot,
            bool hitTarget,
            bool killedTarget,
            Vector3 impactPoint,
            Vector3 impactNormal,
            byte surfaceType,
            byte hitZone,
            bool hitEnvironment,
            string messageDe,
            RpcParams rpcParams = default)
        {
            if (IsServer || _coordinator == null)
            {
                return;
            }

            _coordinator.ApplyClientCombatFeedback(
                feedbackKind,
                weaponSlot,
                hitTarget,
                killedTarget,
                impactPoint,
                impactNormal,
                (CombatSurfaceType)surfaceType,
                (CombatHitZone)hitZone,
                hitEnvironment,
                messageDe);
        }

        [Rpc(SendTo.NotServer)]
        public void BroadcastWorldCombatVfxClientRpc(CoopCombatVfxNetEvent evt)
        {
            if (IsServer)
            {
                return;
            }

            ulong localClientId = NetworkManager != null ? NetworkManager.LocalClientId : ulong.MaxValue;
            if (!evt.IsRaider && evt.AttackerClientId == localClientId)
            {
                return;
            }

            ZseCombatAndWorldVfx vfx = ZseCombatAndWorldVfx.FindOrResolve(ref _cachedVfx);
            if (_cachedAudio == null)
            {
                _cachedAudio = FindAnyObjectByType<ZseProceduralAudio>();
            }

            string weaponId = CoopCombatVfxNetEvent.DecodeWeaponId(evt.WeaponIdCode);
            var attachments = (WeaponAttachmentFlags)evt.AttachmentFlags;
            int pellets = Math.Max(1, (int)evt.PelletCount);

            Vector3 muzzleFwd = evt.MuzzleForward.sqrMagnitude > 0.0001f
                ? evt.MuzzleForward.normalized
                : Vector3.forward;
            Vector3 upRef = Mathf.Abs(muzzleFwd.y) > 0.94f ? Vector3.right : Vector3.up;
            Vector3 muzzleRight = Vector3.Cross(upRef, muzzleFwd).normalized;
            Vector3 muzzleUp = Vector3.Cross(muzzleFwd, muzzleRight).normalized;

            Vector3 tracerStart = evt.MuzzlePosition;
            if (!evt.IsRaider && !evt.IsMelee)
            {
                if (_remoteAvatars.TryGetValue(evt.AttackerClientId, out CoopRemotePlayerAvatar avatar) && avatar != null)
                {
                    avatar.PlayRemoteMuzzleVfx(evt.ImpactPoint, hasExplicitImpact: true);
                    if (avatar.TryGetMuzzleWorldPose(out Vector3 mPos, out _))
                    {
                        tracerStart = mPos;
                    }
                }
                else if (evt.HasMuzzle && vfx != null)
                {
                    var muzzleEvt = new CombatMuzzleFireEvent
                    {
                        MuzzlePosition = evt.MuzzlePosition,
                        MuzzleForward = muzzleFwd,
                        MuzzleRight = muzzleRight,
                        MuzzleUp = muzzleUp,
                        WeaponId = weaponId,
                        Attachments = attachments,
                        PelletCount = pellets,
                        IsFirstPerson = false,
                        BarrelHeat01 = 0.2f
                    };
                    vfx.PlayMuzzleFire(in muzzleEvt);
                }
            }
            else if (evt.IsRaider)
            {
                EnsureSceneEnemyLookups();
                RaiderEnemyController raider = null;
                if (evt.AttackerClientId != CoopCombatVfxNetEvent.RaiderAttackerId && evt.AttackerClientId <= int.MaxValue)
                {
                    int raiderId = (int)evt.AttackerClientId;
                    if ((!_sceneRaidersById.TryGetValue(raiderId, out raider) || raider == null) &&
                        !_clientDynamicRaidersById.TryGetValue(raiderId, out raider))
                    {
                        RebuildSceneEnemyLookups();
                        if (!_sceneRaidersById.TryGetValue(raiderId, out raider) || raider == null)
                        {
                            _clientDynamicRaidersById.TryGetValue(raiderId, out raider);
                        }
                    }
                }

                if (raider == null)
                {
                    float bestDistSq = 3.5f * 3.5f;
                    foreach (KeyValuePair<int, RaiderEnemyController> kvp in _sceneRaidersById)
                    {
                        RaiderEnemyController candidate = kvp.Value;
                        if (candidate == null || !candidate.isActiveAndEnabled)
                        {
                            continue;
                        }

                        float dSq = (candidate.transform.position - evt.MuzzlePosition).sqrMagnitude;
                        if (dSq <= bestDistSq)
                        {
                            bestDistSq = dSq;
                            raider = candidate;
                        }
                    }

                    foreach (KeyValuePair<int, RaiderEnemyController> kvp in _clientDynamicRaidersById)
                    {
                        RaiderEnemyController candidate = kvp.Value;
                        if (candidate == null || !candidate.isActiveAndEnabled)
                        {
                            continue;
                        }

                        float dSq = (candidate.transform.position - evt.MuzzlePosition).sqrMagnitude;
                        if (dSq <= bestDistSq)
                        {
                            bestDistSq = dSq;
                            raider = candidate;
                        }
                    }
                }

                raider?.MarkExplicitWorldVfxPlayed();

                if (evt.IsMelee)
                {
                    _cachedAudio?.PlayRaiderMelee(evt.MuzzlePosition);
                }
                else if (evt.HasMuzzle)
                {
                    string raiderWeaponId = string.IsNullOrEmpty(weaponId) ? "gun_carbine_556" : weaponId;
                    if (vfx != null)
                    {
                        var raiderMuzzleEvt = new CombatMuzzleFireEvent
                        {
                            MuzzlePosition = evt.MuzzlePosition,
                            MuzzleForward = muzzleFwd,
                            MuzzleRight = muzzleRight,
                            MuzzleUp = muzzleUp,
                            WeaponId = raiderWeaponId,
                            Attachments = WeaponAttachmentFlags.None,
                            PelletCount = 1,
                            IsFirstPerson = false,
                            BarrelHeat01 = 0.2f
                        };
                        vfx.PlayMuzzleFire(in raiderMuzzleEvt);
                    }

                    _cachedAudio?.PlayRaiderGunshot(evt.MuzzlePosition);
                }
            }

            if (!evt.IsMelee && evt.HasMuzzle && vfx != null)
            {
                string tracerWeaponId = evt.IsRaider && string.IsNullOrEmpty(weaponId) ? "gun_carbine_556" : weaponId;
                vfx.SpawnWorldTracer(tracerStart, evt.ImpactPoint, tracerWeaponId, attachments, pellets);
            }

            if (evt.IsHitTarget || evt.IsEnvironmentHit)
            {
                Vector3 attackDir = evt.HasMuzzle ? (evt.ImpactPoint - evt.MuzzlePosition) : muzzleFwd;
                if (attackDir.sqrMagnitude < 0.0001f)
                {
                    attackDir = muzzleFwd;
                }
                else
                {
                    attackDir.Normalize();
                }

                Vector3 impactNormal = evt.ImpactNormal.sqrMagnitude > 0.0001f
                    ? evt.ImpactNormal.normalized
                    : -attackDir;

                var impactEvt = new CombatImpactEvent
                {
                    HitPoint = evt.ImpactPoint,
                    HitNormal = impactNormal,
                    AttackDirection = attackDir,
                    SurfaceType = (CombatSurfaceType)evt.SurfaceType,
                    HitZone = (CombatHitZone)evt.HitZone,
                    WeaponId = weaponId,
                    Attachments = attachments,
                    PelletCount = pellets,
                    IsMelee = evt.IsMelee,
                    IsBlade = evt.IsMelee && CombatImpactRules.ClassifyMeleeCategory(weaponId) == MeleeWeaponCategory.Blade,
                    IsKill = evt.IsKill,
                    IsLocalPlayerAttacker = false,
                    IsEnvironmentHit = evt.IsEnvironmentHit
                };

                vfx?.PlayImpact(in impactEvt);
                _cachedAudio?.PlayWorldCombatImpact(impactEvt.SurfaceType, impactEvt.HitZone, impactEvt.IsMelee, impactEvt.HitPoint);
            }
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void NotifyClientItemUseResultClientRpc(
            bool succeeded,
            string itemId,
            string instanceId,
            bool fromSecure,
            string feedbackDe,
            RpcParams rpcParams = default)
        {
            if (IsServer || _coordinator == null)
            {
                return;
            }

            _coordinator.ApplyClientItemUseResult(succeeded, itemId, instanceId, fromSecure, feedbackDe);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void NotifyClientToastClientRpc(string messageDe, float durationSeconds, RpcParams rpcParams = default)
        {
            if (IsServer || _coordinator == null)
            {
                return;
            }

            _coordinator.ShowToast(messageDe, durationSeconds);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void NotifyClientRaidOutcomeClientRpc(
            bool extracted,
            bool isInfected,
            byte deathOutcome,
            double elapsedSeconds,
            int kills,
            bool isNightRaid = false,
            RpcParams rpcParams = default)
        {
            if (IsServer || _coordinator == null)
            {
                return;
            }

            _coordinator.ApplyAuthoritativeClientRaidOutcome(
                extracted,
                isInfected,
                (RaidOutcome)deathOutcome,
                elapsedSeconds,
                kills,
                isNightRaid);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientReviveHoldServerRpc(ulong targetClientId, float deltaSeconds, RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            _coordinator?.ApplyReviveHoldOnHost(senderId, targetClientId, deltaSeconds, useServerClockRateLimit: true);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientReviveCancelServerRpc(RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            _coordinator?.ApplyReviveCancelOnHost(senderId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientExtractServerRpc(Vector3 claimedPos, RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (!ValidateClientLootRequestOnServer(senderId, claimedPos, out _))
            {
                return;
            }

            if (_coordinator != null && _coordinator.ParticipantSystem != null &&
                _coordinator.ParticipantSystem.TryGetParticipant(senderId, out CoopRaidParticipantState pState) &&
                !pState.CanMoveAndAct)
            {
                return;
            }

            _coordinator?.ApplyClientExtractOnHost(senderId, enforceZoneAndCountdown: true);
        }

        public bool ApplyValidatedClientPoseOnServer(
            ulong senderId,
            Vector3 worldPosition,
            float yawDegrees,
            bool hasMelee,
            bool hasFirearm,
            string displayName)
        {
            if (!SimMath.IsFinite(worldPosition.x) || !SimMath.IsFinite(worldPosition.y) || !SimMath.IsFinite(worldPosition.z) ||
                !SimMath.IsFinite(yawDegrees) ||
                Mathf.Abs(worldPosition.x) > MaxValidWorldCoordAbs ||
                Mathf.Abs(worldPosition.y) > MaxValidWorldCoordAbs ||
                Mathf.Abs(worldPosition.z) > MaxValidWorldCoordAbs)
            {
                return false;
            }

            string sanitizedName = string.IsNullOrWhiteSpace(displayName) ? $"Freund #{senderId}" : displayName.Trim();
            if (sanitizedName.Length > 24)
            {
                sanitizedName = sanitizedName.Substring(0, 24);
            }

            Vector3 effectivePos = worldPosition;
            int hp = 100;
            int maxHp = 100;
            bool isDead = false;
            bool isInfected = false;
            byte lifeStateByte = (byte)PlayerLifeState.Alive;
            byte bleedPct = 0;
            byte revivePct = 0;
            byte weaponIdx = hasFirearm ? (byte)1 : (byte)0;
            ushort attachments = 0;
            string meleeId = "melee_crowbar";
            string firearmId = "gun_pistol_9mm";
            bool isAiming = false;
            byte actionEventSeq = 0;
            byte actionEventKind = 0;
            sbyte leanNormalized = 0;

            bool isFlashlightOn = false;
            bool isExtracting = false;
            string slot1WeaponId = string.Empty;
            string slot2WeaponId = string.Empty;
            ushort slot1Attachments = 0;
            ushort slot2Attachments = 0;
            byte activeSlotIdx = weaponIdx;
            bool allowActionEvents = true;

            CoopRaidParticipantSystem pSys = _coordinator != null ? _coordinator.ParticipantSystem : null;
            if (pSys != null && pSys.TryGetParticipant(senderId, out CoopRaidParticipantState pState))
            {
                allowActionEvents = pState.CanMoveAndAct;
                if (!pState.CanMoveAndAct)
                {
                    effectivePos = new Vector3(pState.PosX, pState.PosY, pState.PosZ);
                }
                else
                {
                    pSys.UpdateValidatedPosition(senderId, effectivePos.x, effectivePos.y, effectivePos.z);
                }

                hp = Mathf.RoundToInt(pState.Health);
                maxHp = Mathf.Max(1, Mathf.RoundToInt(pState.MaxHealth));
                isDead = pState.LifeState == PlayerLifeState.Dead;
                isInfected = pState.Infection != null && pState.Infection.IsInfected;
                lifeStateByte = (byte)pState.LifeState;
                bleedPct = EncodeBleedoutByte(pState, _coordinator.CoopRaidConfig);
                revivePct = EncodeNormalizedByte(pState.ReviveProgress01);
                weaponIdx = pState.EquippedWeaponIndex;
                attachments = (ushort)pState.ActiveAttachments;
                meleeId = pState.ActiveMeleeWeaponId;
                firearmId = pState.ActiveFirearmWeaponId;
                slot1WeaponId = pState.Slot1WeaponId ?? string.Empty;
                slot2WeaponId = pState.Slot2WeaponId ?? string.Empty;
                slot1Attachments = (ushort)pState.Slot1Attachments;
                slot2Attachments = (ushort)pState.Slot2Attachments;
                activeSlotIdx = pState.ActiveSlotIndex;
                isFlashlightOn = pState.IsFlashlightOn;
                isExtracting = pState.IsExtracting;
            }
            if (_serverClientPoses.TryGetValue(senderId, out CoopPlayerPoseNetData existing) && existing.Occupied)
            {
                if (pSys == null || !pSys.TryGetParticipant(senderId, out _))
                {
                    hp = existing.Hp;
                    maxHp = existing.MaxHp > 0 ? existing.MaxHp : 100;
                    isDead = existing.IsDead;
                    isInfected = existing.IsInfected;
                    lifeStateByte = existing.LifeState;
                    bleedPct = existing.BleedoutPct;
                    revivePct = existing.RevivePct;
                    weaponIdx = existing.WeaponIndex;
                    attachments = existing.AttachmentFlags;
                    meleeId = existing.MeleeWeaponId ?? meleeId;
                    firearmId = existing.FirearmWeaponId ?? firearmId;
                    slot1WeaponId = existing.Slot1WeaponId ?? string.Empty;
                    slot2WeaponId = existing.Slot2WeaponId ?? string.Empty;
                    slot1Attachments = existing.Slot1AttachmentFlags;
                    slot2Attachments = existing.Slot2AttachmentFlags;
                    activeSlotIdx = existing.ActiveSlotIndex;
                    isFlashlightOn = existing.IsFlashlightOn;
                    isExtracting = existing.IsExtracting;
                }

                isAiming = allowActionEvents && existing.IsAiming;
                actionEventSeq = existing.ActionEventSeq;
                actionEventKind = allowActionEvents ? existing.ActionEventKind : (byte)0;
                leanNormalized = allowActionEvents ? existing.LeanNormalized : (sbyte)0;
            }

            _serverClientPoses[senderId] = new CoopPlayerPoseNetData
            {
                Occupied = true,
                ClientId = senderId,
                DisplayName = sanitizedName,
                Position = effectivePos,
                YawDegrees = Mathf.Repeat(yawDegrees, 360f),
                Hp = hp,
                MaxHp = maxHp,
                IsDead = isDead,
                IsInfected = isInfected,
                HasMelee = hasMelee,
                HasFirearm = hasFirearm,
                LifeState = lifeStateByte,
                BleedoutPct = bleedPct,
                RevivePct = revivePct,
                WeaponIndex = weaponIdx,
                AttachmentFlags = attachments,
                MeleeWeaponId = meleeId,
                FirearmWeaponId = firearmId,
                IsAiming = isAiming,
                ActionEventSeq = actionEventSeq,
                ActionEventKind = actionEventKind,
                LeanNormalized = leanNormalized,
                Slot1WeaponId = slot1WeaponId,
                Slot2WeaponId = slot2WeaponId,
                Slot1AttachmentFlags = slot1Attachments,
                Slot2AttachmentFlags = slot2Attachments,
                ActiveSlotIndex = activeSlotIdx,
                IsFlashlightOn = isFlashlightOn,
                IsExtracting = isExtracting
            };
            return true;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientLootNearestServerRpc(Vector3 clientPosition, RpcParams rpcParams = default)
        {
            if (_coordinator == null || _coordinator.CurrentPhase != GameLoopPhase.InRaid)
            {
                return;
            }

            ulong senderId = rpcParams.Receive.SenderClientId;
            if (!ValidateClientLootRequestOnServer(senderId, clientPosition, out Vector3 authoritativePos))
            {
                return;
            }

            if (NetworkManager != null && senderId == NetworkManager.LocalClientId)
            {
                _coordinator.TryLootNearestContainerAtPosition(authoritativePos);
                return;
            }

            if (_coordinator.TryLootNearestContainerForClientOnHost(
                senderId,
                authoritativePos,
                out string lootedItemId,
                out int lootedQty,
                out bool preferSecure,
                out WeaponAttachmentFlags lootedAttachments))
            {
                GrantClientLootPickupClientRpc(
                    lootedItemId,
                    lootedQty,
                    preferSecure,
                    (ushort)lootedAttachments,
                    RpcTarget.Single(senderId, RpcTargetUse.Temp));
                PushEnemyAndLootSnapshot();
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientOpenOutpostChestServerRpc(Vector3 clientPos, RpcParams rpcParams = default)
        {
            if (_coordinator == null || _coordinator.CurrentPhase != GameLoopPhase.InRaid)
            {
                return;
            }

            ulong senderId = rpcParams.Receive.SenderClientId;
            if (!ValidateClientLootRequestOnServer(senderId, clientPos, out Vector3 authoritativePos))
            {
                return;
            }

            if (NetworkManager != null && senderId != NetworkManager.LocalClientId &&
                (_coordinator.ParticipantSystem == null ||
                 !_coordinator.ParticipantSystem.TryGetParticipant(senderId, out CoopRaidParticipantState pState) ||
                 !pState.CanMoveAndAct))
            {
                return;
            }

            if (_cachedLargeMapRuntime == null)
            {
                _cachedLargeMapRuntime = FindAnyObjectByType<LargeMapWorldRuntime>();
            }

            RaiderOutpostRuntime outpost = _cachedLargeMapRuntime != null ? _cachedLargeMapRuntime.OutpostRuntime : null;
            RaiderOutpostChestInteractable chest = outpost != null ? outpost.OutpostChest : null;
            if (chest == null || !chest.IsLocked || !chest.IsPlayerInRange(authoritativePos))
            {
                return;
            }

            if (NetworkManager != null && senderId == NetworkManager.LocalClientId)
            {
                bool hostOpened = chest.TryOpenOnHost(_coordinator, out string hostMsg);
                if (!string.IsNullOrEmpty(hostMsg))
                {
                    if (hostOpened)
                    {
                        _coordinator.InventoryOverlay?.SetFeedback(hostMsg);
                    }

                    _coordinator.ShowToast(hostMsg, hostOpened ? 6.5f : 3.2f);
                }

                if (hostOpened)
                {
                    PushRaiderOutpostStateAsHost();
                    PushEnemyAndLootSnapshot();
                }

                return;
            }

            if (_coordinator.ParticipantSystem == null ||
                !_coordinator.ParticipantSystem.TryGetParticipant(senderId, out CoopRaidParticipantState participant) ||
                !participant.CanMoveAndAct)
            {
                return;
            }

            bool opened = chest.TryOpenForRemoteClient(
                participant,
                _coordinator,
                out List<OutpostLootStackSpec> grantedLoot,
                out string feedbackMessage);

            var result = new CoopOutpostLootResultNetData
            {
                Opened = opened,
                FeedbackMessage = feedbackMessage ?? string.Empty,
                Items = Array.Empty<CoopOutpostLootNetEntry>()
            };

            if (opened)
            {
                _coordinator.ParticipantSystem?.MarkParticipantEnteredCombatOrLoot(senderId);
                if (grantedLoot != null && grantedLoot.Count > 0)
                {
                    var items = new CoopOutpostLootNetEntry[grantedLoot.Count];
                    for (int i = 0; i < grantedLoot.Count; i++)
                    {
                        items[i] = new CoopOutpostLootNetEntry
                        {
                            ItemId = grantedLoot[i].ItemId,
                            Quantity = grantedLoot[i].Quantity,
                            PreferSecure = grantedLoot[i].PreferSecure
                        };
                    }

                    result.Items = items;
                }

                PushRaiderOutpostStateAsHost();
                PushAuthoritativeState();
                PushEnemyAndLootSnapshot();
            }

            NotifyClientOutpostChestResultClientRpc(result, RpcTarget.Single(senderId, RpcTargetUse.Temp));
        }

        public void BroadcastSquadContractEvent(CoopSquadContractEventNetData evt)
        {
            if (!IsSpawned || !IsServer)
            {
                return;
            }

            ReceiveSquadContractEventClientRpc(evt);
        }

        public void SendSquadContractEventToClient(ulong targetClientId, CoopSquadContractEventNetData evt)
        {
            if (!IsSpawned || !IsServer || (NetworkManager != null && targetClientId == NetworkManager.LocalClientId))
            {
                return;
            }

            ReceiveSquadContractEventSingleClientRpc(evt, RpcTarget.Single(targetClientId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void ReceiveSquadContractEventSingleClientRpc(CoopSquadContractEventNetData evt, RpcParams rpcParams = default)
        {
            if (IsServer)
            {
                return;
            }

            if (_coordinator == null)
            {
                _coordinator = FindAnyObjectByType<RaidGameCoordinator>();
            }

            _coordinator?.ApplyRemoteSquadContractEvent(evt);
        }

        [Rpc(SendTo.NotServer)]
        public void ReceiveSquadContractEventClientRpc(CoopSquadContractEventNetData evt)
        {
            if (IsServer)
            {
                return;
            }

            if (_coordinator == null)
            {
                _coordinator = FindAnyObjectByType<RaidGameCoordinator>();
            }

            _coordinator?.ApplyRemoteSquadContractEvent(evt);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void NotifyClientOutpostChestResultClientRpc(CoopOutpostLootResultNetData result, RpcParams rpcParams = default)
        {
            if (IsServer || _coordinator == null)
            {
                return;
            }

            OutpostLootStackSpec[] specs = Array.Empty<OutpostLootStackSpec>();
            if (result.Items != null && result.Items.Length > 0)
            {
                specs = new OutpostLootStackSpec[result.Items.Length];
                for (int i = 0; i < result.Items.Length; i++)
                {
                    specs[i] = new OutpostLootStackSpec(
                        result.Items[i].ItemId,
                        Math.Max(1, result.Items[i].Quantity),
                        result.Items[i].PreferSecure);
                }
            }

            _coordinator.ApplyClientOutpostChestOpened(result.Opened, specs, result.FeedbackMessage);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientDisarmTripwireServerRpc(int tripwireIndex, Vector3 clientPos, RpcParams rpcParams = default)
        {
            if (_coordinator == null || _coordinator.CurrentPhase != GameLoopPhase.InRaid)
            {
                return;
            }

            ulong senderId = rpcParams.Receive.SenderClientId;
            if (!ValidateClientLootRequestOnServer(senderId, clientPos, out Vector3 authoritativePos))
            {
                return;
            }

            if (NetworkManager != null && senderId != NetworkManager.LocalClientId &&
                (_coordinator.ParticipantSystem == null ||
                 !_coordinator.ParticipantSystem.TryGetParticipant(senderId, out CoopRaidParticipantState pState) ||
                 !pState.CanMoveAndAct))
            {
                return;
            }

            if (_cachedLargeMapRuntime == null)
            {
                _cachedLargeMapRuntime = FindAnyObjectByType<LargeMapWorldRuntime>();
            }

            RaiderOutpostRuntime outpost = _cachedLargeMapRuntime != null ? _cachedLargeMapRuntime.OutpostRuntime : null;
            if (outpost == null || outpost.Tripwires == null)
            {
                return;
            }

            RaiderTripwireInteractable target = null;
            for (int i = 0; i < outpost.Tripwires.Count; i++)
            {
                RaiderTripwireInteractable tw = outpost.Tripwires[i];
                if (tw != null && tw.TripwireIndex == tripwireIndex)
                {
                    target = tw;
                    break;
                }
            }

            if (target == null || !target.IsArmed || !target.IsPlayerInDisarmRange(authoritativePos))
            {
                return;
            }

            if (target.TryDisarmOnHost(_coordinator))
            {
                PushRaiderOutpostStateAsHost();
                if (NetworkManager != null && senderId != NetworkManager.LocalClientId)
                {
                    NotifyClientToastClientRpc(
                        "Stolperdraht leise entschärft.",
                        2.4f,
                        RpcTarget.Single(senderId, RpcTargetUse.Temp));
                }
            }
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void GrantClientLootPickupClientRpc(
            string itemId,
            int quantity,
            bool preferSecure,
            ushort attachmentFlags = 0,
            RpcParams rpcParams = default)
        {
            if (IsServer || _coordinator == null)
            {
                return;
            }

            _coordinator.ApplyClientGrantedLootPickup(itemId, quantity, preferSecure, (WeaponAttachmentFlags)attachmentFlags);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientCompleteSearchContainerServerRpc(
            int containerSlotId,
            Vector3 playerFootPos,
            RpcParams rpcParams = default)
        {
            if (!IsServer || _coordinator == null || _coordinator.CurrentPhase != GameLoopPhase.InRaid)
            {
                return;
            }

            ulong senderId = rpcParams.Receive.SenderClientId;
            if (!ValidateClientLootRequestOnServer(senderId, playerFootPos, out Vector3 authoritativePos))
            {
                return;
            }

            if (NetworkManager != null && senderId == NetworkManager.LocalClientId)
            {
                if (_coordinator.TryGetSeededSearchableContainer(containerSlotId, out LootContainerInteractable hostContainer))
                {
                    hostContainer.RuntimeState?.MarkSearched();
                    hostContainer.SyncLootedFlagFromRuntimeState();
                    PushEnemyAndLootSnapshot();
                    _coordinator.TryStartOrOpenSearchableContainer(hostContainer);
                }

                return;
            }

            if (_coordinator.TryCompleteSearchContainerForClientOnHost(
                senderId,
                containerSlotId,
                authoritativePos,
                out byte takenMask,
                out string feedback))
            {
                PushEnemyAndLootSnapshot();
                NotifyClientContainerStateClientRpc(
                    containerSlotId,
                    isSearched: true,
                    takenMask,
                    openPopup: true,
                    feedback ?? string.Empty,
                    RpcTarget.Single(senderId, RpcTargetUse.Temp));
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientTakeContainerItemServerRpc(
            int containerSlotId,
            int itemSlotIndex,
            bool toSecure,
            Vector3 playerFootPos,
            RpcParams rpcParams = default)
        {
            if (!IsServer || _coordinator == null || _coordinator.CurrentPhase != GameLoopPhase.InRaid)
            {
                return;
            }

            ulong senderId = rpcParams.Receive.SenderClientId;
            if (!ValidateClientLootRequestOnServer(senderId, playerFootPos, out Vector3 authoritativePos))
            {
                return;
            }

            if (NetworkManager != null && senderId == NetworkManager.LocalClientId)
            {
                _coordinator.TryTakeContainerItemSlotLocal(containerSlotId, itemSlotIndex, toSecure);
                return;
            }

            bool ok = _coordinator.TryTakeContainerItemForClientOnHost(
                senderId,
                containerSlotId,
                itemSlotIndex,
                toSecure,
                authoritativePos,
                out LootContainerSlotItem takenItem,
                out byte takenMask,
                out string feedback,
                out bool needsAuthStatePush);

            if (ok && takenItem != null)
            {
                if (needsAuthStatePush)
                {
                    PushAuthoritativeState();
                }

                PushEnemyAndLootSnapshot();
                NotifyClientContainerItemGrantedClientRpc(
                    containerSlotId,
                    itemSlotIndex,
                    takenItem.ItemId,
                    takenItem.Quantity,
                    toSecure,
                    (ushort)takenItem.Attachments,
                    takenMask,
                    RpcTarget.Single(senderId, RpcTargetUse.Temp));
            }
            else if (!string.IsNullOrEmpty(feedback))
            {
                NotifyClientContainerStateClientRpc(
                    containerSlotId,
                    isSearched: true,
                    takenMask,
                    openPopup: false,
                    feedback,
                    RpcTarget.Single(senderId, RpcTargetUse.Temp));
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientTakeAllContainerItemsServerRpc(
            int containerSlotId,
            Vector3 playerFootPos,
            RpcParams rpcParams = default)
        {
            if (!IsServer || _coordinator == null || _coordinator.CurrentPhase != GameLoopPhase.InRaid)
            {
                return;
            }

            ulong senderId = rpcParams.Receive.SenderClientId;
            if (!ValidateClientLootRequestOnServer(senderId, playerFootPos, out Vector3 authoritativePos))
            {
                return;
            }

            if (NetworkManager != null && senderId == NetworkManager.LocalClientId)
            {
                _coordinator.TryTakeAllContainerItemsLocal(containerSlotId);
                return;
            }

            bool anyGranted = _coordinator.TryTakeAllContainerItemsForClientOnHost(
                senderId,
                containerSlotId,
                authoritativePos,
                out List<LootContainerSlotItem> grantedItems,
                out byte takenMask,
                out string feedback,
                out bool needsAuthStatePush);

            var payload = grantedItems != null && grantedItems.Count > 0
                ? new CoopContainerGrantedItemNetEntry[grantedItems.Count]
                : Array.Empty<CoopContainerGrantedItemNetEntry>();
            for (int i = 0; i < payload.Length; i++)
            {
                LootContainerSlotItem g = grantedItems[i];
                payload[i] = new CoopContainerGrantedItemNetEntry
                {
                    ItemSlotIndex = g.SlotIndex,
                    ItemId = g.ItemId,
                    Quantity = g.Quantity,
                    AttachmentFlags = (ushort)g.Attachments
                };
            }

            if (anyGranted)
            {
                if (needsAuthStatePush)
                {
                    PushAuthoritativeState();
                }

                PushEnemyAndLootSnapshot();
            }

            NotifyClientContainerTakeAllResultClientRpc(
                containerSlotId,
                takenMask,
                payload,
                feedback ?? string.Empty,
                RpcTarget.Single(senderId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void NotifyClientContainerStateClientRpc(
            int containerSlotId,
            bool isSearched,
            byte takenMask,
            bool openPopup,
            string feedbackMessage,
            RpcParams rpcParams = default)
        {
            if (IsServer || _coordinator == null)
            {
                return;
            }

            _coordinator.ApplyClientContainerStateUpdate(containerSlotId, isSearched, takenMask, openPopup, feedbackMessage);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void NotifyClientContainerItemGrantedClientRpc(
            int containerSlotId,
            int itemSlotIndex,
            string itemId,
            int quantity,
            bool toSecure,
            ushort attachmentFlags,
            byte takenMask,
            RpcParams rpcParams = default)
        {
            if (IsServer || _coordinator == null)
            {
                return;
            }

            _coordinator.ApplyClientContainerItemGranted(
                containerSlotId,
                itemSlotIndex,
                itemId,
                quantity,
                toSecure,
                (WeaponAttachmentFlags)attachmentFlags,
                takenMask);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        public void NotifyClientContainerTakeAllResultClientRpc(
            int containerSlotId,
            byte takenMask,
            CoopContainerGrantedItemNetEntry[] grantedItems,
            string feedbackMessage,
            RpcParams rpcParams = default)
        {
            if (IsServer || _coordinator == null)
            {
                return;
            }

            _coordinator.ApplyClientContainerTakeAllResult(containerSlotId, takenMask, grantedItems, feedbackMessage);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientDropWorldItemServerRpc(
            string itemId,
            int quantity,
            Vector3 clientPosition,
            Vector3 forwardDirection,
            ushort attachmentFlags = 0,
            RpcParams rpcParams = default)
        {
            if (_coordinator == null || _coordinator.CurrentPhase != GameLoopPhase.InRaid)
            {
                return;
            }

            ulong senderId = rpcParams.Receive.SenderClientId;
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return;
            }

            if (!ValidateClientLootRequestOnServer(senderId, clientPosition, out Vector3 authoritativePos))
            {
                return;
            }

            string trimmedId = itemId.Trim();
            int safeQty = Math.Clamp(quantity, 1, 999);
            ItemsAndLoadoutsConfig iCfg = _coordinator.Session != null ? _coordinator.Session.Config : ItemsAndLoadoutsConfig.Default();
            bool isFirearm = iCfg.TryGetItem(trimmedId, out ItemDefinition itemDef) && itemDef.Category == ItemCategory.Firearm;
            bool isWeaponOverflow = itemDef != null && (itemDef.Category == ItemCategory.MeleeWeapon || itemDef.Category == ItemCategory.Firearm);
            WeaponAttachmentFlags dropAttachments = isFirearm
                ? _coordinator.SanitizeDropAttachments(trimmedId, (WeaponAttachmentFlags)attachmentFlags)
                : WeaponAttachmentFlags.None;

            // BUG-057 + Issue #110 + R1-03: Remote clients MUST be registered participants and actually own the dropped item.
            bool isHostSender = NetworkManager != null && senderId == NetworkManager.LocalClientId;
            CoopRaidParticipantSystem pSys = _coordinator.ParticipantSystem;
            if (!isHostSender && (pSys == null || !pSys.TryGetParticipant(senderId, out _)))
            {
                return;
            }

            if (pSys != null && pSys.TryGetParticipant(senderId, out CoopRaidParticipantState pState))
            {
                if (!pState.CanMoveAndAct || pState.Loadout == null)
                {
                    return;
                }

                bool removed = pState.Loadout.TryDropItemWithAttachments(trimmedId, safeQty, dropAttachments, out WeaponAttachmentFlags removedAttachments);
                if (!removed)
                {
                    // A10-04 / A2-5: No unauthorized weapon-overflow bypass — only drop if explicitly equipped in Slot 1 or Slot 2 with matching mods!
                    if (!isWeaponOverflow)
                    {
                        return;
                    }

                    int matchedSlot = -1;
                    for (int slotIdx = 0; slotIdx <= 1; slotIdx++)
                    {
                        string slotWeaponId = pState.Loadout.GetWeaponIdInSlot(slotIdx);
                        if (!string.Equals(slotWeaponId, trimmedId, StringComparison.Ordinal))
                        {
                            continue;
                        }

                        if (isFirearm)
                        {
                            WeaponAttachmentFlags slotMods = _coordinator.SanitizeDropAttachments(trimmedId, pState.Loadout.GetAttachmentsInSlot(slotIdx));
                            if (slotMods != dropAttachments)
                            {
                                continue;
                            }
                        }

                        matchedSlot = slotIdx;
                        break;
                    }

                    if (matchedSlot < 0)
                    {
                        return;
                    }

                    WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
                    if (!pState.Loadout.TryDropWeaponFromSlot(matchedSlot, out GridItemPlacement droppedFromSlot, weaponCatalog: wCat))
                    {
                        return;
                    }

                    dropAttachments = isFirearm
                        ? _coordinator.SanitizeDropAttachments(trimmedId, droppedFromSlot.Attachments)
                        : WeaponAttachmentFlags.None;
                    byte nextActiveSlot = pState.ActiveSlotIndex == matchedSlot ? (byte)2 : pState.ActiveSlotIndex;
                    pSys.RegisterOrUpdateParticipantDualSlots(
                        senderId,
                        pState.DisplayName,
                        pState.Loadout,
                        nextActiveSlot,
                        weaponCatalog: wCat,
                        isInitialRegistration: false);
                    PushAuthoritativeState();
                }
                else
                {
                    if (isFirearm)
                    {
                        dropAttachments = _coordinator.SanitizeDropAttachments(trimmedId, removedAttachments);
                    }

                    bool matchesSlot1Ammo = !string.IsNullOrEmpty(pState.Slot1AmmoItemId) && string.Equals(trimmedId, pState.Slot1AmmoItemId, StringComparison.Ordinal);
                    bool matchesSlot2Ammo = !string.IsNullOrEmpty(pState.Slot2AmmoItemId) && string.Equals(trimmedId, pState.Slot2AmmoItemId, StringComparison.Ordinal);
                    if (matchesSlot1Ammo || matchesSlot2Ammo || string.Equals(trimmedId, pState.Loadout.AmmoItemId, StringComparison.Ordinal))
                    {
                        // Issue #52 / Finding #2c: Clamp ONLY slots matching dropped caliber without wiping other calibers.
                        pSys.ReconcileParticipantAmmoWithBackpack(senderId, trimmedId, _coordinator.WeaponCatalog);
                        PushAuthoritativeState();
                    }
                }
            }

            Vector3 safeForward = SimMath.IsFinite(forwardDirection.x) && SimMath.IsFinite(forwardDirection.z) && forwardDirection.sqrMagnitude > 0.001f
                ? forwardDirection.normalized
                : Vector3.forward;

            _coordinator.SpawnWorldDropItemOnHost(trimmedId, safeQty, authoritativePos, safeForward, dropAttachments);
            pSys?.MarkParticipantEnteredCombatOrLoot(senderId);
            PushEnemyAndLootSnapshot();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientSwapWeaponServerRpc(
            string meleeWeaponId,
            string firearmWeaponId,
            string ammoItemId,
            ushort attachmentFlags,
            int totalAmmo,
            byte activeSlotIndex,
            bool previousWeaponPlacedInGrid = true,
            RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (_coordinator == null || (NetworkManager != null && senderId == NetworkManager.LocalClientId))
            {
                return;
            }

            if (_coordinator.ParticipantSystem != null &&
                _coordinator.ParticipantSystem.TryGetParticipant(senderId, out CoopRaidParticipantState pState) &&
                (!pState.CanMoveAndAct || pState.IsUsingItem))
            {
                return;
            }

            _coordinator.ApplyClientWeaponLoadoutSwapOnHost(
                senderId,
                meleeWeaponId,
                firearmWeaponId,
                ammoItemId,
                (WeaponAttachmentFlags)attachmentFlags,
                Math.Max(0, totalAmmo),
                activeSlotIndex,
                previousWeaponPlacedInGrid);
            _coordinator.ParticipantSystem?.MarkParticipantEnteredCombatOrLoot(senderId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientUpdateDualWeaponSlotsServerRpc(
            string slot1WeaponId,
            ushort slot1Attachments,
            string slot2WeaponId,
            ushort slot2Attachments,
            string activeAmmoItemId,
            int totalAmmo,
            byte activeSlotIndex,
            byte actionKind,
            int targetSlotIndex,
            bool toOrFromSecure,
            bool previousWeaponPlacedInGrid,
            RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (_coordinator == null || (NetworkManager != null && senderId == NetworkManager.LocalClientId))
            {
                return;
            }

            if (_coordinator.ParticipantSystem != null &&
                _coordinator.ParticipantSystem.TryGetParticipant(senderId, out CoopRaidParticipantState pState) &&
                (!pState.CanMoveAndAct || pState.IsUsingItem))
            {
                return;
            }

            _coordinator.ApplyClientDualSlotLoadoutUpdateOnHost(
                senderId,
                slot1WeaponId,
                (WeaponAttachmentFlags)slot1Attachments,
                slot2WeaponId,
                (WeaponAttachmentFlags)slot2Attachments,
                activeAmmoItemId,
                Math.Max(0, totalAmmo),
                activeSlotIndex,
                actionKind,
                targetSlotIndex,
                toOrFromSecure,
                previousWeaponPlacedInGrid);
            _coordinator.ParticipantSystem?.MarkParticipantEnteredCombatOrLoot(senderId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestClientUpdateFirearmAttachmentsServerRpc(
            ushort attachmentFlags,
            int totalBackpackAmmo,
            RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (_coordinator == null || (NetworkManager != null && senderId == NetworkManager.LocalClientId))
            {
                return;
            }

            int clampedAmmo = Math.Max(0, totalBackpackAmmo);
            if (_coordinator.ParticipantSystem != null &&
                _coordinator.ParticipantSystem.TryGetParticipant(senderId, out CoopRaidParticipantState pState))
            {
                if (!pState.CanMoveAndAct || pState.IsUsingItem)
                {
                    return;
                }

                // Never let client raise ammo above Host-authoritative reserve + mag.
                int authoritativeTotal = Math.Max(0, pState.AmmoInMag) + Math.Max(0, pState.AmmoReserve);
                clampedAmmo = Math.Min(clampedAmmo, authoritativeTotal);
            }

            _coordinator.ApplyClientFirearmAttachmentsUpdateOnHost(
                senderId,
                (WeaponAttachmentFlags)attachmentFlags,
                clampedAmmo);
        }

        public bool ValidateClientLootRequestOnServer(ulong senderId, Vector3 claimedPosition, out Vector3 authoritativePos)
        {
            authoritativePos = Vector3.zero;
            if (!SimMath.IsFinite(claimedPosition.x) || !SimMath.IsFinite(claimedPosition.y) || !SimMath.IsFinite(claimedPosition.z))
            {
                return false;
            }

            if (NetworkManager != null && senderId == NetworkManager.LocalClientId)
            {
                authoritativePos = claimedPosition;
                return true;
            }

            if (!_serverClientPoses.TryGetValue(senderId, out CoopPlayerPoseNetData pose) || !pose.Occupied || pose.IsDead)
            {
                return false;
            }

            // A10-06: Reject Downed/Dead/Extracted or disconnected participants (R1-03 unregistered drops are blocked in RequestClientDropWorldItemServerRpc).
            if (_coordinator != null && _coordinator.ParticipantSystem != null &&
                _coordinator.ParticipantSystem.TryGetParticipant(senderId, out CoopRaidParticipantState pState) &&
                (!pState.CanMoveAndAct || pState.IsDisconnected))
            {
                return false;
            }

            float maxDistSq = MaxClientLootDistanceFromServerPoseMeters * MaxClientLootDistanceFromServerPoseMeters;
            if ((claimedPosition - pose.Position).sqrMagnitude > maxDistSq)
            {
                return false;
            }

            authoritativePos = pose.Position;
            return true;
        }

        private void PushSquadPosesAsHost()
        {
            ulong hostId = NetworkManager != null ? NetworkManager.LocalClientId : 0UL;
            Vector3 hostPos = Vector3.zero;
            float hostYaw = 0f;
            if (_cachedLocalController == null)
            {
                _cachedLocalController = FindAnyObjectByType<ThirdPersonCapsuleController>();
            }

            if (_cachedLocalController != null)
            {
                // BUG-051: Replicate foot-level world position (matches Char_Survivor_Hub foot pivot & Spectator camera eye offset)
                hostPos = _cachedLocalController.FootWorldPosition;
                hostYaw = _cachedLocalController.transform.eulerAngles.y;
            }

            bool hasMelee = _coordinator != null && _coordinator.Session != null && _coordinator.Session.CurrentRaid != null && _coordinator.Session.CurrentRaid.HasMeleeWeapon;
            bool hasFirearm = _coordinator != null && _coordinator.Session != null && _coordinator.Session.CurrentRaid != null && _coordinator.Session.CurrentRaid.HasFirearm;
            string hostName = ZseGameApp.Instance != null && ZseGameApp.Instance.ActiveProfile != null
                ? ZseGameApp.Instance.ActiveProfile.DisplayName
                : "Host";

            PlayerCombatBridge combatBridge = _coordinator != null ? _coordinator.CombatBridge : null;
            PlayerCombatState combatState = combatBridge != null ? combatBridge.CombatState : null;
            CoopRaidParticipantSystem pSys = _coordinator != null ? _coordinator.ParticipantSystem : null;
            CoopRaidConfig coopCfg = _coordinator != null ? _coordinator.CoopRaidConfig : null;
            CoopRaidParticipantState hostParticipant = pSys != null ? pSys.GetParticipant(hostId) : null;

            int hostHp = hostParticipant != null ? Mathf.RoundToInt(hostParticipant.Health) : PlayerHp.Value;
            PlayerLifeState hostLife = hostParticipant != null
                ? hostParticipant.LifeState
                : (PlayerHp.Value <= 0 ? PlayerLifeState.Dead : PlayerLifeState.Alive);

            if (combatBridge != null && combatBridge.CurrentActionEventSeq != _lastHostCombatActionSeq)
            {
                _lastHostCombatActionSeq = combatBridge.CurrentActionEventSeq;
                _hostOverlayEventKind = combatBridge.CurrentActionEventKind;
                unchecked { _hostOverlayEventSeq++; }
            }
            else if (_lastHostPoseHp > 0 && hostHp < _lastHostPoseHp && hostLife == PlayerLifeState.Alive)
            {
                _hostOverlayEventKind = 3;
                unchecked { _hostOverlayEventSeq++; }
            }
            _lastHostPoseHp = hostHp;

            string hostSlot1Id = combatState != null
                ? combatState.GetWeaponIdInSlot(0)
                : (hostParticipant != null ? (hostParticipant.Slot1WeaponId ?? string.Empty) : string.Empty);
            string hostSlot2Id = combatState != null
                ? combatState.GetWeaponIdInSlot(1)
                : (hostParticipant != null ? (hostParticipant.Slot2WeaponId ?? string.Empty) : string.Empty);
            ushort hostSlot1Mods = combatState != null
                ? (ushort)combatState.GetAttachmentsForSlot(0)
                : (hostParticipant != null ? (ushort)hostParticipant.Slot1Attachments : (ushort)0);
            ushort hostSlot2Mods = combatState != null
                ? (ushort)combatState.GetAttachmentsForSlot(1)
                : (hostParticipant != null ? (ushort)hostParticipant.Slot2Attachments : (ushort)0);
            byte hostActiveSlot = combatState != null
                ? (byte)Math.Clamp(combatState.ActiveSlotIndex, 0, 2)
                : (hostParticipant != null ? hostParticipant.ActiveSlotIndex : (byte)2);
            bool hostFlashlightOn = _coordinator != null && _coordinator.Atmosphere != null
                ? _coordinator.Atmosphere.IsFlashlightOn
                : (hostParticipant != null && hostParticipant.IsFlashlightOn);
            bool hostExtracting = ExtractionActive.Value || (hostParticipant != null && hostParticipant.IsExtracting);

            var hostPose = new CoopPlayerPoseNetData
            {
                Occupied = true,
                ClientId = hostId,
                DisplayName = hostParticipant != null ? hostParticipant.DisplayName : hostName,
                Position = hostPos,
                YawDegrees = hostYaw,
                Hp = hostHp,
                MaxHp = hostParticipant != null ? Mathf.Max(1, Mathf.RoundToInt(hostParticipant.MaxHealth)) : Mathf.Max(1, PlayerEffectiveMaxHp.Value),
                IsDead = hostLife == PlayerLifeState.Dead,
                IsInfected = PlayerInfected.Value,
                HasMelee = hasMelee,
                HasFirearm = hasFirearm,
                LifeState = (byte)hostLife,
                BleedoutPct = EncodeBleedoutByte(hostParticipant, coopCfg),
                RevivePct = hostParticipant != null ? EncodeNormalizedByte(hostParticipant.ReviveProgress01) : (byte)0,
                WeaponIndex = combatState != null
                    ? (combatState.ActiveSlot == ActiveWeaponSlot.Firearm ? (byte)1 : (combatState.ActiveSlot == ActiveWeaponSlot.Unarmed ? (byte)2 : (byte)0))
                    : (byte)0,
                AttachmentFlags = combatState != null ? (ushort)combatState.ActiveFirearmAttachments : (ushort)0,
                MeleeWeaponId = combatState != null ? combatState.ActiveMeleeWeaponId : "melee_crowbar",
                FirearmWeaponId = combatState != null ? combatState.ActiveFirearmWeaponId : "gun_pistol_9mm",
                IsAiming = combatBridge != null && combatBridge.IsAimingDownSights && hostLife == PlayerLifeState.Alive,
                ActionEventSeq = _hostOverlayEventSeq,
                ActionEventKind = _hostOverlayEventKind,
                LeanNormalized = _coordinator?.PlayerController != null && hostLife == PlayerLifeState.Alive
                    ? _coordinator.PlayerController.QuantizedLeanNormalized
                    : (sbyte)0,
                Slot1WeaponId = hostSlot1Id,
                Slot2WeaponId = hostSlot2Id,
                Slot1AttachmentFlags = hostSlot1Mods,
                Slot2AttachmentFlags = hostSlot2Mods,
                ActiveSlotIndex = hostActiveSlot,
                IsFlashlightOn = hostFlashlightOn,
                IsExtracting = hostExtracting
            };
            WritePoseIfChanged(SquadPose0, hostPose);

            CoopPlayerPoseNetData p1 = default;
            CoopPlayerPoseNetData p2 = default;
            CoopPlayerPoseNetData p3 = default;
            int idx = 0;

            if (pSys != null && pSys.Participants.Count > 1)
            {
                for (int i = 0; i < pSys.Participants.Count; i++)
                {
                    CoopRaidParticipantState p = pSys.Participants[i];
                    // A1-07: Skip disconnected participants so remote avatar & squad HUD row disappear cleanly.
                    if (p == null || p.ClientId == hostId || p.IsDisconnected) continue;

                    CoopPlayerPoseNetData existingPose = default;
                    _serverClientPoses.TryGetValue(p.ClientId, out existingPose);

                    int clientHp = Mathf.RoundToInt(p.Health);
                    _serverClientEffectiveEventSeq.TryGetValue(p.ClientId, out byte effSeq);
                    _serverClientEffectiveEventKind.TryGetValue(p.ClientId, out byte effKind);

                    if (existingPose.Occupied)
                    {
                        _serverClientLastActionSeq.TryGetValue(p.ClientId, out byte lastCliSeq);
                        if (existingPose.ActionEventSeq != lastCliSeq)
                        {
                            _serverClientLastActionSeq[p.ClientId] = existingPose.ActionEventSeq;
                            effKind = p.CanMoveAndAct ? existingPose.ActionEventKind : (byte)0;
                            unchecked { effSeq++; }
                            _serverClientEffectiveEventSeq[p.ClientId] = effSeq;
                            _serverClientEffectiveEventKind[p.ClientId] = effKind;
                        }
                    }

                    if (_lastClientPoseHpById.TryGetValue(p.ClientId, out int prevCliHp) &&
                        prevCliHp > 0 && clientHp < prevCliHp && p.LifeState == PlayerLifeState.Alive)
                    {
                        effKind = 3;
                        unchecked { effSeq++; }
                        _serverClientEffectiveEventSeq[p.ClientId] = effSeq;
                        _serverClientEffectiveEventKind[p.ClientId] = effKind;
                    }
                    _lastClientPoseHpById[p.ClientId] = clientHp;

                    CoopPlayerPoseNetData slotPose = new CoopPlayerPoseNetData
                    {
                        Occupied = true,
                        ClientId = p.ClientId,
                        DisplayName = p.DisplayName,
                        Position = existingPose.Occupied ? existingPose.Position : new Vector3(p.PosX, p.PosY, p.PosZ),
                        YawDegrees = existingPose.Occupied ? existingPose.YawDegrees : 0f,
                        Hp = clientHp,
                        MaxHp = Mathf.Max(1, Mathf.RoundToInt(p.MaxHealth)),
                        IsDead = p.LifeState == PlayerLifeState.Dead,
                        IsInfected = p.Infection != null && p.Infection.IsInfected,
                        HasMelee = p.Loadout != null && p.Loadout.HasAnyMeleeWeapon,
                        HasFirearm = p.Loadout != null && (p.Loadout.Slot1IsFirearm || p.Loadout.Slot2IsFirearm),
                        LifeState = (byte)p.LifeState,
                        BleedoutPct = EncodeBleedoutByte(p, coopCfg),
                        RevivePct = EncodeNormalizedByte(p.ReviveProgress01),
                        WeaponIndex = p.EquippedWeaponIndex,
                        AttachmentFlags = (ushort)p.ActiveAttachments,
                        MeleeWeaponId = p.ActiveMeleeWeaponId,
                        FirearmWeaponId = p.ActiveFirearmWeaponId,
                        IsAiming = existingPose.Occupied && existingPose.IsAiming && p.LifeState == PlayerLifeState.Alive,
                        ActionEventSeq = effSeq,
                        ActionEventKind = effKind,
                        LeanNormalized = existingPose.Occupied && p.LifeState == PlayerLifeState.Alive
                            ? existingPose.LeanNormalized
                            : (sbyte)0,
                        Slot1WeaponId = p.Slot1WeaponId ?? string.Empty,
                        Slot2WeaponId = p.Slot2WeaponId ?? string.Empty,
                        Slot1AttachmentFlags = (ushort)p.Slot1Attachments,
                        Slot2AttachmentFlags = (ushort)p.Slot2Attachments,
                        ActiveSlotIndex = p.ActiveSlotIndex,
                        IsFlashlightOn = p.IsFlashlightOn,
                        IsExtracting = p.IsExtracting
                    };

                    if (idx == 0) p1 = slotPose;
                    else if (idx == 1) p2 = slotPose;
                    else if (idx == 2) p3 = slotPose;
                    idx++;
                }
            }
            else
            {
                foreach (KeyValuePair<ulong, CoopPlayerPoseNetData> kvp in _serverClientPoses)
                {
                    if (!kvp.Value.Occupied) continue;
                    if (idx == 0) p1 = kvp.Value;
                    else if (idx == 1) p2 = kvp.Value;
                    else if (idx == 2) p3 = kvp.Value;
                    idx++;
                }
            }

            WritePoseIfChanged(SquadPose1, p1);
            WritePoseIfChanged(SquadPose2, p2);
            WritePoseIfChanged(SquadPose3, p3);
        }

        private void PushParticipantSnapshotsAsHost()
        {
            CoopRaidParticipantSystem pSys = _coordinator != null ? _coordinator.ParticipantSystem : null;
            if (pSys == null)
            {
                return;
            }

            ulong hostId = NetworkManager != null ? NetworkManager.LocalClientId : 0UL;
            PlayerCombatState hostCombatState = _coordinator.CombatBridge != null ? _coordinator.CombatBridge.CombatState : null;

            for (int slot = 0; slot < 4; slot++)
            {
                CoopParticipantSnapshotNetData snap = default;
                if (slot < pSys.Participants.Count && pSys.Participants[slot] != null)
                {
                    CoopRaidParticipantState p = pSys.Participants[slot];
                    bool isHostRow = p.ClientId == hostId;
                    byte fireMode = isHostRow && hostCombatState != null
                        ? (byte)hostCombatState.ActiveFireMode
                        : (byte)p.ActiveFireMode;
                    byte slot1FireMode = isHostRow && hostCombatState != null && hostCombatState.ActiveSlotIndex == 0
                        ? (byte)hostCombatState.ActiveFireMode
                        : (byte)p.Slot1FireMode;
                    byte slot2FireMode = isHostRow && hostCombatState != null && hostCombatState.ActiveSlotIndex == 1
                        ? (byte)hostCombatState.ActiveFireMode
                        : (byte)p.Slot2FireMode;
                    PlayerSurvivalState hostSurv = isHostRow ? _coordinator.Survival : null;
                    snap = new CoopParticipantSnapshotNetData
                    {
                        Occupied = true,
                        ClientId = p.ClientId,
                        Health = p.Health,
                        MaxHealth = p.MaxHealth,
                        LegStamina = p.LegStamina,
                        ArmStamina = p.ArmStamina,
                        AmmoInMag = p.AmmoInMag,
                        AmmoReserve = p.AmmoReserve,
                        Hunger = p.Survival != null ? p.Survival.Hunger : 100f,
                        Thirst = p.Survival != null ? p.Survival.Thirst : 100f,
                        Bleeding = (byte)(p.Survival != null ? Math.Clamp(p.Survival.BleedStacks, 0, 255) : 0),
                        Infected = (byte)(p.Infection != null && p.Infection.IsInfected ? 1 : 0),
                        InfectionSeconds = p.Infection != null ? (float)p.Infection.RemainingSeconds : 0f,
                        LifeState = (byte)p.LifeState,
                        BleedoutSeconds = (float)p.BleedoutRemainingSeconds,
                        ReviveProgress01 = p.ReviveProgress01,
                        WeaponIndex = p.EquippedWeaponIndex,
                        AttachmentFlags = (ushort)p.ActiveAttachments,
                        FireMode = fireMode,
                        Extracting = (byte)(p.IsExtracting ? (p.IsExtractingLoud ? 2 : 1) : 0),
                        ExtractionRemainingSeconds = p.ExtractionRemainingSeconds,
                        ExtractionProgress01 = p.ExtractionProgress01,
                        ExtractionZoneLabel = p.IsExtracting ? p.ExtractionZoneLabel : string.Empty,
                        ActiveSlotIndex = isHostRow && hostCombatState != null
                            ? (byte)Math.Clamp(hostCombatState.ActiveSlotIndex, 0, 2)
                            : p.ActiveSlotIndex,
                        Slot1AmmoInMag = isHostRow && hostCombatState != null
                            ? hostCombatState.GetAmmoInMagazineForSlot(0)
                            : p.Slot1AmmoInMag,
                        Slot2AmmoInMag = isHostRow && hostCombatState != null
                            ? hostCombatState.GetAmmoInMagazineForSlot(1)
                            : p.Slot2AmmoInMag,
                        Slot1FireMode = slot1FireMode,
                        Slot2FireMode = slot2FireMode,
                        IsReloading = isHostRow && hostCombatState != null ? hostCombatState.IsReloading : p.IsReloading,
                        ReloadProgress01 = isHostRow && hostCombatState != null ? hostCombatState.ReloadProgress01 : p.ReloadProgress01,
                        ShotgunReloadPhase = isHostRow && hostCombatState != null
                            ? (byte)hostCombatState.ActiveShotgunReloadPhase
                            : (byte)p.ActiveShotgunReloadPhase,
                        IsUsingItem = hostSurv != null ? hostSurv.IsUsingItem : p.IsUsingItem,
                        ItemUseProgress01 = hostSurv != null ? hostSurv.UseProgress01 : p.ItemUseProgress01,
                        ItemUseRemainingSeconds = hostSurv != null ? hostSurv.UseRemainingSeconds : p.UseRemainingSeconds,
                        UsingItemId = hostSurv != null ? (hostSurv.UsingItemId ?? string.Empty) : (p.UsingItemId ?? string.Empty)
                    };
                }

                NetworkVariable<CoopParticipantSnapshotNetData> targetVar = slot switch
                {
                    0 => ParticipantSnapshot0,
                    1 => ParticipantSnapshot1,
                    2 => ParticipantSnapshot2,
                    _ => ParticipantSnapshot3
                };

                if (!targetVar.Value.Equals(snap))
                {
                    targetVar.Value = snap;
                }
            }
        }

        private void SubmitLocalParticipantRegistrationIfNeeded()
        {
            if (_hasJoinedRaidParticipant || !IsSpawned || IsServer || NetworkManager == null || !NetworkManager.IsConnectedClient)
            {
                return;
            }

            _hasJoinedRaidParticipant = true;
            SendLocalParticipantRegistrationRpc(isInitialSync: true);
        }

        /// <summary>
        /// Issue #31: Re-submits the Client's actual unpacked CurrentRaid weapons, ammo, and supplies
        /// to the Host right after OnClientSquadSpawnApplied finishes unpacking Hub Loadout grids.
        /// Prevents 0/0 ammo desync when ammo was packed directly into Hub Backpack/Secure grids (Issue #8).
        /// </summary>
        public void ResyncLocalParticipantRegistrationFromActiveRaid()
        {
            if (!IsSpawned || IsServer || NetworkManager == null || !NetworkManager.IsConnectedClient)
            {
                return;
            }

            _hasJoinedRaidParticipant = true;
            SendLocalParticipantRegistrationRpc(isInitialSync: false);
        }

        private void SendLocalParticipantRegistrationRpc(bool isInitialSync = true)
        {
            ZseGameApp app = ZseGameApp.Instance;
            ItemsAndLoadoutsConfig iCfg = _coordinator != null && _coordinator.Session != null
                ? _coordinator.Session.Config
                : (app != null && app.Session != null ? app.Session.Config : ItemsAndLoadoutsConfig.Default());
            WeaponCatalogConfig wCat = _coordinator != null && _coordinator.Session != null && _coordinator.Session.WeaponCatalog != null
                ? _coordinator.Session.WeaponCatalog
                : (app != null && app.Session != null && app.Session.WeaponCatalog != null ? app.Session.WeaponCatalog : WeaponCatalogConfig.Default());

            // A1-06: Respect deliberately unarmed deployments — never fabricate a default crowbar/pistol!
            LoadoutSelection loadout = app != null
                ? app.SelectedLoadout
                : (_coordinator != null && _coordinator.Session != null
                    ? _coordinator.Session.Config.CreateDefaultLoadoutSelection()
                    : iCfg.CreateDefaultLoadoutSelection());

            string slot1WeaponId = loadout.TakeSlot1 ? (loadout.Slot1WeaponId ?? string.Empty).Trim() : string.Empty;
            ushort slot1Mods = loadout.TakeSlot1 ? (ushort)loadout.Slot1Attachments : (ushort)0;
            string slot2WeaponId = loadout.TakeSlot2 ? (loadout.Slot2WeaponId ?? string.Empty).Trim() : string.Empty;
            ushort slot2Mods = loadout.TakeSlot2 ? (ushort)loadout.Slot2Attachments : (ushort)0;
            WeaponDefinition s1Def = null;
            WeaponDefinition s2Def = null;
            bool s1IsFirearm = !string.IsNullOrEmpty(slot1WeaponId) && wCat.TryGetWeapon(slot1WeaponId, out s1Def) && s1Def.Slot == ActiveWeaponSlot.Firearm;
            bool s2IsFirearm = !string.IsNullOrEmpty(slot2WeaponId) && wCat.TryGetWeapon(slot2WeaponId, out s2Def) && s2Def.Slot == ActiveWeaponSlot.Firearm;
            string slot1AmmoId = s1IsFirearm
                ? (!string.IsNullOrWhiteSpace(loadout.Slot1AmmoItemId) ? loadout.Slot1AmmoItemId : (s1Def != null ? s1Def.AmmoItemId : iCfg.AmmoItemId))
                : string.Empty;
            string slot2AmmoId = s2IsFirearm
                ? (!string.IsNullOrWhiteSpace(loadout.Slot2AmmoItemId) ? loadout.Slot2AmmoItemId : (s2Def != null ? s2Def.AmmoItemId : iCfg.AmmoItemId))
                : string.Empty;
            int slot1AmmoCount = s1IsFirearm ? Math.Max(0, loadout.AmmoCount) : 0;
            int slot2AmmoCount = s2IsFirearm && (!s1IsFirearm || !string.Equals(slot2AmmoId, slot1AmmoId, StringComparison.Ordinal))
                ? Math.Max(0, loadout.AmmoCount)
                : 0;
            byte activeSlotIndex = !string.IsNullOrEmpty(slot1WeaponId) ? (byte)0 : (!string.IsNullOrEmpty(slot2WeaponId) ? (byte)1 : (byte)2);

            int bandages = loadout.BandageCount;
            int medkits = loadout.MedkitCount;
            int food = loadout.FoodCount;
            int water = loadout.WaterCount;
            int antidoteCountInSecure = loadout.PutAntidoteInSecureContainer ? 1 : 0;

            // Issue #31: Prefer the Client's actual ActiveRaidLoadout (or packed Hub Loadout grids) so
            // both weapon slots, exact mods, ammo for both calibers, and consumables are accurately synced!
            ActiveRaidLoadout activeRaid = _coordinator != null && _coordinator.Session != null && _coordinator.Session.CurrentRaid != null
                ? _coordinator.Session.CurrentRaid
                : (app != null && app.Session != null ? app.Session.CurrentRaid : null);

            if (activeRaid != null)
            {
                slot1WeaponId = activeRaid.Slot1WeaponId ?? string.Empty;
                slot1Mods = (ushort)activeRaid.Slot1Attachments;
                slot2WeaponId = activeRaid.Slot2WeaponId ?? string.Empty;
                slot2Mods = (ushort)activeRaid.Slot2Attachments;
                slot1AmmoId = activeRaid.Slot1IsFirearm ? (activeRaid.Slot1AmmoItemId ?? string.Empty) : string.Empty;
                slot2AmmoId = activeRaid.Slot2IsFirearm ? (activeRaid.Slot2AmmoItemId ?? string.Empty) : string.Empty;
                slot1AmmoCount = !string.IsNullOrWhiteSpace(slot1AmmoId) ? activeRaid.BackpackGrid.GetCount(slot1AmmoId) : 0;
                slot2AmmoCount = !string.IsNullOrWhiteSpace(slot2AmmoId) ? activeRaid.BackpackGrid.GetCount(slot2AmmoId) : 0;
                if (_coordinator != null && _coordinator.CombatBridge != null && _coordinator.CombatBridge.CombatState != null)
                {
                    activeSlotIndex = (byte)Math.Clamp(_coordinator.CombatBridge.CombatState.ActiveSlotIndex, 0, 2);
                }
                else
                {
                    activeSlotIndex = !string.IsNullOrEmpty(slot1WeaponId) ? (byte)0 : (!string.IsNullOrEmpty(slot2WeaponId) ? (byte)1 : (byte)2);
                }

                bandages = activeRaid.GetTotalCount(iCfg.BandageItemId);
                medkits = activeRaid.GetTotalCount(iCfg.MedkitItemId);
                food = activeRaid.GetTotalCount(iCfg.FoodItemId);
                water = activeRaid.GetTotalCount(iCfg.WaterItemId);
                antidoteCountInSecure = activeRaid.GetTotalCount(iCfg.AntidoteItemId);
            }
            else if (app != null && app.Session != null && app.Session.Profile != null && app.Session.Profile.HasPackedHubLoadoutItems)
            {
                PlayerProfileState prof = app.Session.Profile;
                slot1AmmoCount = !string.IsNullOrWhiteSpace(slot1AmmoId) && prof.LoadoutBackpackGrid != null
                    ? prof.LoadoutBackpackGrid.GetCount(slot1AmmoId)
                    : 0;
                slot2AmmoCount = !string.IsNullOrWhiteSpace(slot2AmmoId) && prof.LoadoutBackpackGrid != null
                    ? prof.LoadoutBackpackGrid.GetCount(slot2AmmoId)
                    : 0;
                bandages = prof.GetTotalPackedLoadoutCount(iCfg.BandageItemId);
                medkits = prof.GetTotalPackedLoadoutCount(iCfg.MedkitItemId);
                food = prof.GetTotalPackedLoadoutCount(iCfg.FoodItemId);
                water = prof.GetTotalPackedLoadoutCount(iCfg.WaterItemId);
                antidoteCountInSecure = prof.GetTotalPackedLoadoutCount(iCfg.AntidoteItemId);
            }

            string displayName = app != null && app.ActiveProfile != null ? app.ActiveProfile.DisplayName : "Mitspieler";
            PlayerProfileState localProfile = _coordinator != null && _coordinator.Session != null && _coordinator.Session.Profile != null
                ? _coordinator.Session.Profile
                : (app != null && app.Session != null ? app.Session.Profile : null);
            SendLocalProgressionRpc(localProfile);
            RequestClientJoinRaidParticipantDualSlotServerRpc(
                displayName,
                slot1WeaponId,
                slot1Mods,
                slot2WeaponId,
                slot2Mods,
                activeSlotIndex,
                slot1AmmoId,
                slot1AmmoCount,
                slot2AmmoId,
                slot2AmmoCount,
                bandages,
                medkits,
                food,
                water,
                antidoteCountInSecure,
                isInitialSync);
        }

        private void SendLocalProgressionRpc(PlayerProfileState profile)
        {
            if (profile == null)
            {
                SubmitClientProgressionServerRpc(string.Empty, string.Empty, false);
                return;
            }

            List<SkillRankSaveData> skills = profile.ExportSkillRanks();
            var skillSb = new System.Text.StringBuilder(skills.Count * 28);
            for (int i = 0; i < skills.Count; i++)
            {
                if (i > 0) skillSb.Append(',');
                skillSb.Append(skills[i].SkillId).Append(':').Append(skills[i].Rank);
            }

            List<string> roles = profile.ExportRecruitedCrewRoles();
            string rolesPacked = roles.Count > 0 ? string.Join(",", roles) : string.Empty;
            SubmitClientProgressionServerRpc(skillSb.ToString(), rolesPacked, profile.IsCrewUndersupplied);
        }

        private void SubmitLocalClientPoseIfNeeded()
        {
            if (!_clientHasAppliedSquadSpawn || !HasValidSquadSpawn.Value)
            {
                return;
            }

            _clientPoseSendCooldown -= Time.deltaTime;
            if (_clientPoseSendCooldown > 0f && _hasSentClientPose)
            {
                return;
            }

            if (_cachedLocalController == null)
            {
                _cachedLocalController = FindAnyObjectByType<ThirdPersonCapsuleController>();
            }

            if (_cachedLocalController == null)
            {
                return;
            }

            if (TryGetLocalParticipantSnapshot(out CoopParticipantSnapshotNetData snap) &&
                !((PlayerLifeState)snap.LifeState).CanMoveAndAct())
            {
                return;
            }

            // BUG-051: Send foot-level world position so Host's Remote Avatar stands flush on terrain instead of floating +1.08m
            Vector3 pos = _cachedLocalController.FootWorldPosition;
            float yaw = _cachedLocalController.transform.eulerAngles.y;
            ZseGameApp app = ZseGameApp.Instance;
            LoadoutSelection loadout = app != null ? app.SelectedLoadout : default;
            bool hasMelee = app == null || loadout.TakeMelee;
            bool hasFirearm = app == null || loadout.TakeFirearm;
            PlayerCombatBridge combatBridge = _coordinator != null ? _coordinator.CombatBridge : null;
            PlayerCombatState combatState = combatBridge != null ? combatBridge.CombatState : null;
            string meleeId = combatState != null ? combatState.ActiveMeleeWeaponId : (loadout.MeleeWeaponId ?? "melee_crowbar");
            string firearmId = combatState != null ? combatState.ActiveFirearmWeaponId : (loadout.FirearmWeaponId ?? "gun_pistol_9mm");
            byte weaponIdx = combatState != null
                ? (combatState.ActiveSlot == ActiveWeaponSlot.Firearm ? (byte)1 : (combatState.ActiveSlot == ActiveWeaponSlot.Unarmed ? (byte)2 : (byte)0))
                : (hasFirearm ? (byte)1 : (hasMelee ? (byte)0 : (byte)2));
            ushort attachments = combatState != null ? (ushort)combatState.ActiveFirearmAttachments : (ushort)loadout.FirearmAttachments;
            bool isAiming = combatBridge != null && combatBridge.IsAimingDownSights;
            byte actionEventSeq = combatBridge != null ? combatBridge.CurrentActionEventSeq : (byte)0;
            byte actionEventKind = combatBridge != null ? combatBridge.CurrentActionEventKind : (byte)0;
            bool sprintRequested = _cachedLocalController.isActiveAndEnabled && _cachedLocalController.IsSprintRequested;
            bool isGrounded = !_cachedLocalController.isActiveAndEnabled || _cachedLocalController.IsGrounded;
            sbyte leanNormalized = _cachedLocalController.isActiveAndEnabled ? _cachedLocalController.QuantizedLeanNormalized : (sbyte)0;

            // Issue #38: While sprint is requested, always send (keep-alive) so the Host's intent never times out
            // mid-sprint; the stop-sprint edge is a change and is sent immediately.
            if (_hasSentClientPose &&
                !sprintRequested &&
                sprintRequested == _lastSentSprintRequested &&
                isGrounded == _lastSentIsGrounded &&
                leanNormalized == _lastSentLeanNormalized &&
                (pos - _lastSentClientPos).sqrMagnitude < 0.0025f &&
                Mathf.Abs(Mathf.DeltaAngle(yaw, _lastSentClientYaw)) < 1.0f &&
                hasMelee == _lastSentClientMelee &&
                hasFirearm == _lastSentClientFirearm &&
                weaponIdx == _lastSentWeaponIndex &&
                attachments == _lastSentAttachments &&
                isAiming == _lastSentIsAiming &&
                actionEventSeq == _lastSentActionSeq)
            {
                return;
            }

            string name = app != null && app.ActiveProfile != null ? app.ActiveProfile.DisplayName : "Mitspieler";
            _clientPoseSendCooldown = ClientPoseSendIntervalSeconds;
            _hasSentClientPose = true;
            _lastSentClientPos = pos;
            _lastSentClientYaw = yaw;
            _lastSentClientMelee = hasMelee;
            _lastSentClientFirearm = hasFirearm;
            _lastSentWeaponIndex = weaponIdx;
            _lastSentAttachments = attachments;
            _lastSentIsAiming = isAiming;
            _lastSentSprintRequested = sprintRequested;
            _lastSentIsGrounded = isGrounded;
            _lastSentLeanNormalized = leanNormalized;
            _lastSentActionSeq = actionEventSeq;

            SubmitClientCombatPoseServerRpc(
                pos,
                yaw,
                hasMelee,
                hasFirearm,
                weaponIdx,
                attachments,
                meleeId,
                firearmId,
                isAiming,
                actionEventSeq,
                actionEventKind,
                sprintRequested,
                name,
                isGrounded,
                leanNormalized);
        }

        private void ApplyClientVisualReplicas()
        {
            ulong localId = NetworkManager != null ? NetworkManager.LocalClientId : ulong.MaxValue;
            SyncRemotePlayerAvatars(localId);

            int replicatedSeed = RaidLootSeed.Value;
            bool replicatedIsNight = TimeOfDayPreset.Value == (int)RaidTimeOfDayPreset.QuarantineNight;
            bool spawnedSeedLootNow = false;
            if (replicatedSeed != 0 &&
                (_lastSpawnedClientLootSeed != replicatedSeed || _lastSpawnedClientLootIsNight != replicatedIsNight) &&
                _coordinator != null)
            {
                if (_cachedLargeMapRuntime == null)
                {
                    _cachedLargeMapRuntime = FindAnyObjectByType<LargeMapWorldRuntime>();
                }

                if (_cachedLargeMapRuntime != null)
                {
                    // Guard against single-scene 2-peer PlayMode tests where Host and Client share one LargeMapWorldRuntime:
                    // on real remote clients ActiveWorldLootSeed starts at 0 so SpawnSeededWorldLoot always materializes cleanly.
                    bool alreadyMaterializedSameSeed =
                        _cachedLargeMapRuntime.ActiveWorldLootSeed == replicatedSeed &&
                        _cachedLargeMapRuntime.ActiveWorldLootIsNight == replicatedIsNight &&
                        _cachedLargeMapRuntime.ActiveSearchableContainerCount > 0;
                    if (!alreadyMaterializedSameSeed)
                    {
                        _cachedLargeMapRuntime.SpawnSeededWorldLoot(_coordinator, replicatedSeed, replicatedIsNight);
                    }

                    _lastSpawnedClientLootSeed = replicatedSeed;
                    _lastSpawnedClientLootIsNight = replicatedIsNight;
                    spawnedSeedLootNow = true;
                }
            }

            CoopRaiderOutpostNetState outpostState = RaiderOutpostState.Value;
            if (outpostState.HasOutpost && (!_hasAppliedOutpostState || !_lastAppliedOutpostState.Equals(outpostState)))
            {
                if (_cachedLargeMapRuntime == null)
                {
                    _cachedLargeMapRuntime = FindAnyObjectByType<LargeMapWorldRuntime>();
                }

                if (_cachedLargeMapRuntime != null && _cachedLargeMapRuntime.OutpostRuntime != null)
                {
                    _cachedLargeMapRuntime.OutpostRuntime.ApplyClientReplicatedOutpost(
                        outpostState.OutpostSeed,
                        outpostState.BuildingId,
                        outpostState.Center,
                        outpostState.YawDegrees,
                        outpostState.ChestOpened,
                        outpostState.TripwireStateMask);
                    _hasAppliedOutpostState = true;
                    _lastAppliedOutpostState = outpostState;
                }
            }

            CoopWorldEntitiesSnapshot snap = WorldEntitiesSnapshot.Value;
            if (snap.Revision == _lastAppliedEntityRevision && !spawnedSeedLootNow || _coordinator == null)
            {
                return;
            }

            _lastAppliedEntityRevision = snap.Revision;

            if (snap.Enemies != null)
            {
                EnsureSceneEnemyLookups();
                bool rebuiltLookupsThisSnapshot = false;
                _seenClientDynamicZombieIdsScratch.Clear();
                _seenClientDynamicRaiderIdsScratch.Clear();

                for (int i = 0; i < snap.Enemies.Length; i++)
                {
                    CoopEnemyNetEntry e = snap.Enemies[i];
                    if (e.Kind == 0)
                    {
                        // BUG-061: Strictly separate static scene zombies (< DynamicEnemyIdThreshold) from dynamic POI/Horde zombies.
                        // Static scene IDs must NEVER spawn a ClientReplica_* duplicate!
                        if (e.EntityId < DynamicEnemyIdThreshold)
                        {
                            if ((!_sceneZombiesById.TryGetValue(e.EntityId, out ZombieEnemyController staticZombie) || staticZombie == null) &&
                                !rebuiltLookupsThisSnapshot)
                            {
                                rebuiltLookupsThisSnapshot = true;
                                RebuildSceneEnemyLookups();
                                _sceneZombiesById.TryGetValue(e.EntityId, out staticZombie);
                            }

                            if (staticZombie != null)
                            {
                                ZombieEnemyController.UnpackZombieArchetypeVariantByte(e.StyleOrArchetype, out EnemyArchetype staticExpectedArchetype, out int staticRawVariant);
                                int staticMaxVar = ZombieVisualVariantPlanner.GetVariantCount(staticExpectedArchetype) - 1;
                                int staticExpectedVariant = staticRawVariant > staticMaxVar ? staticMaxVar : staticRawVariant;
                                if (staticZombie.Archetype != staticExpectedArchetype || staticZombie.VariantIndex != staticExpectedVariant)
                                {
                                    staticZombie.ConfigureAsClientReplica(e.EntityId, staticExpectedArchetype, staticExpectedVariant);
                                }

                                staticZombie.ApplyClientReplicatedState(e.Position, e.YawDegrees, e.MoveSpeed, e.IsAlertOrAiming, e.IsDead, e.EventSeq, e.EventKind);
                            }
                        }
                        else
                        {
                            // BUG-054: Dynamic POI (>= 500) & Horde (>= 9000) zombies spawn as pure visual Client replicas.
                            _seenClientDynamicZombieIdsScratch.Add(e.EntityId);
                            ZombieEnemyController.UnpackZombieArchetypeVariantByte(e.StyleOrArchetype, out EnemyArchetype expectedArchetype, out int rawVariantIndex);
                            int maxVar = ZombieVisualVariantPlanner.GetVariantCount(expectedArchetype) - 1;
                            int expectedVariantIndex = rawVariantIndex > maxVar ? maxVar : rawVariantIndex;
                            if (_clientDynamicZombiesById.TryGetValue(e.EntityId, out ZombieEnemyController dynReplica) &&
                                dynReplica != null &&
                                (dynReplica.Archetype != expectedArchetype || dynReplica.VariantIndex != expectedVariantIndex || (!dynReplica.IsAlive && !e.IsDead)))
                            {
                                dynReplica.gameObject.SetActive(false);
                                Destroy(dynReplica.gameObject);
                                dynReplica = null;
                                _clientDynamicZombiesById.Remove(e.EntityId);
                            }

                            if (dynReplica == null)
                            {
                                dynReplica = SpawnClientDynamicZombieReplica(e);
                                if (dynReplica != null)
                                {
                                    _clientDynamicZombiesById[e.EntityId] = dynReplica;
                                }
                            }

                            if (dynReplica != null)
                            {
                                if (!dynReplica.gameObject.activeSelf)
                                {
                                    dynReplica.gameObject.SetActive(true);
                                }

                                if ((dynReplica.transform.position - e.Position).sqrMagnitude > 25f * 25f)
                                {
                                    dynReplica.ConfigureAsClientReplica(e.EntityId, expectedArchetype, expectedVariantIndex);
                                }

                                dynReplica.ApplyClientReplicatedState(e.Position, e.YawDegrees, e.MoveSpeed, e.IsAlertOrAiming, e.IsDead, e.EventSeq, e.EventKind);
                            }
                        }
                    }
                    else
                    {
                        RaiderEnemyController.UnpackRaiderStyleRoleByte(e.StyleOrArchetype, out RaiderRole role, out bool isFlashlightOn);
                        // BUG-063: Rebuild lookups if a scene Raider was missed (e.g., OnNetworkSpawn before Start)
                        if ((!_sceneRaidersById.TryGetValue(e.EntityId, out RaiderEnemyController raider) || raider == null) &&
                            !_clientDynamicRaidersById.ContainsKey(e.EntityId) &&
                            !rebuiltLookupsThisSnapshot)
                        {
                            rebuiltLookupsThisSnapshot = true;
                            RebuildSceneEnemyLookups();
                            _sceneRaidersById.TryGetValue(e.EntityId, out raider);
                        }

                        if (raider != null)
                        {
                            raider.ApplyClientReplicatedState(role, isFlashlightOn, e.Position, e.YawDegrees, e.MoveSpeed, e.IsAlertOrAiming, e.IsDead, e.EventSeq, e.EventKind);
                        }
                        else
                        {
                            _seenClientDynamicRaiderIdsScratch.Add(e.EntityId);
                            if (!_clientDynamicRaidersById.TryGetValue(e.EntityId, out RaiderEnemyController dynRaider) || dynRaider == null)
                            {
                                dynRaider = SpawnClientDynamicRaiderReplica(e, role);
                                if (dynRaider != null)
                                {
                                    _clientDynamicRaidersById[e.EntityId] = dynRaider;
                                }
                            }

                            if (dynRaider != null)
                            {
                                if (!dynRaider.gameObject.activeSelf)
                                {
                                    dynRaider.gameObject.SetActive(true);
                                }

                                dynRaider.ApplyClientReplicatedState(role, isFlashlightOn, e.Position, e.YawDegrees, e.MoveSpeed, e.IsAlertOrAiming, e.IsDead, e.EventSeq, e.EventKind);
                            }
                        }
                    }
                }

                // Clean up dynamic client zombie replicas that were despawned / recycled / streamed out on Host
                if (_clientDynamicZombiesById.Count > 0)
                {
                    _removeClientDynamicZombieIdsScratch.Clear();
                    foreach (KeyValuePair<int, ZombieEnemyController> kvp in _clientDynamicZombiesById)
                    {
                        if (kvp.Value == null || !_seenClientDynamicZombieIdsScratch.Contains(kvp.Key))
                        {
                            _removeClientDynamicZombieIdsScratch.Add(kvp.Key);
                        }
                    }

                    for (int i = 0; i < _removeClientDynamicZombieIdsScratch.Count; i++)
                    {
                        int staleId = _removeClientDynamicZombieIdsScratch[i];
                        if (_clientDynamicZombiesById.TryGetValue(staleId, out ZombieEnemyController stale) && stale != null)
                        {
                            stale.gameObject.SetActive(false);
                            Destroy(stale.gameObject);
                        }

                        _clientDynamicZombiesById.Remove(staleId);
                    }
                }

                // Clean up dynamic client raider replicas that were despawned / streamed out on Host
                if (_clientDynamicRaidersById.Count > 0)
                {
                    _removeClientDynamicRaiderIdsScratch.Clear();
                    foreach (KeyValuePair<int, RaiderEnemyController> kvp in _clientDynamicRaidersById)
                    {
                        if (kvp.Value == null || !_seenClientDynamicRaiderIdsScratch.Contains(kvp.Key))
                        {
                            _removeClientDynamicRaiderIdsScratch.Add(kvp.Key);
                        }
                    }

                    for (int i = 0; i < _removeClientDynamicRaiderIdsScratch.Count; i++)
                    {
                        int staleId = _removeClientDynamicRaiderIdsScratch[i];
                        if (_clientDynamicRaidersById.TryGetValue(staleId, out RaiderEnemyController stale) && stale != null)
                        {
                            stale.gameObject.SetActive(false);
                            Destroy(stale.gameObject);
                        }

                        _clientDynamicRaidersById.Remove(staleId);
                    }
                }
            }
            else
            {
                if (_clientDynamicZombiesById.Count > 0)
                {
                    ClearClientDynamicZombies();
                }

                if (_clientDynamicRaidersById.Count > 0)
                {
                    ClearClientDynamicRaiders();
                }
            }

            if (snap.LootedContainerIndices != null)
            {
                IReadOnlyList<LootContainerInteractable> containers = _coordinator.LootContainers;
                for (int i = 0; i < snap.LootedContainerIndices.Length; i++)
                {
                    int idx = snap.LootedContainerIndices[i];
                    if (idx >= 0 && idx < containers.Count && containers[idx] != null)
                    {
                        containers[idx].ApplyClientReplicatedLootedState(true);
                    }
                }
            }

            if (snap.LootedWorldSeedSlotIds != null && snap.LootedWorldSeedSlotIds.Length > 0)
            {
                _coordinator.ApplyClientReplicatedWorldSeedLootedIds(snap.LootedWorldSeedSlotIds);
            }

            if (snap.ContainerStates != null && snap.ContainerStates.Length > 0)
            {
                _coordinator.ApplyClientReplicatedContainerStates(snap.ContainerStates);
            }

            SyncClientReplicatedWorldDrops(snap.DynamicDrops);
        }

        private void SyncClientReplicatedWorldDrops(CoopWorldDropNetEntry[] drops)
        {
            _seenClientDropIdsScratch.Clear();
            if (drops != null && _coordinator != null)
            {
                for (int i = 0; i < drops.Length; i++)
                {
                    CoopWorldDropNetEntry d = drops[i];
                    if (d.DropId <= 0 || string.IsNullOrWhiteSpace(d.ItemId))
                    {
                        continue;
                    }

                    _seenClientDropIdsScratch.Add(d.DropId);
                    if (!_clientReplicatedDrops.TryGetValue(d.DropId, out LootContainerInteractable existing) || existing == null)
                    {
                        LootContainerInteractable created = _coordinator.SpawnClientReplicatedWorldDrop(
                            d.DropId,
                            d.ItemId,
                            d.Quantity,
                            d.Position,
                            d.YawDegrees,
                            (WeaponAttachmentFlags)d.AttachmentFlags,
                            d.IsRaiderLootBag);
                        if (created != null)
                        {
                            _clientReplicatedDrops[d.DropId] = created;
                        }
                    }
                }
            }

            if (_clientReplicatedDrops.Count > _seenClientDropIdsScratch.Count)
            {
                _removeClientDropIdsScratch.Clear();
                foreach (KeyValuePair<int, LootContainerInteractable> kvp in _clientReplicatedDrops)
                {
                    if (!_seenClientDropIdsScratch.Contains(kvp.Key))
                    {
                        _removeClientDropIdsScratch.Add(kvp.Key);
                    }
                }

                for (int i = 0; i < _removeClientDropIdsScratch.Count; i++)
                {
                    int id = _removeClientDropIdsScratch[i];
                    if (_clientReplicatedDrops.TryGetValue(id, out LootContainerInteractable stale) && stale != null)
                    {
                        _coordinator?.UnregisterDynamicLootContainer(stale);
                        Destroy(stale.gameObject);
                    }

                    _clientReplicatedDrops.Remove(id);
                }
            }
        }

        private static float ComputeMinSquaredDistanceToSquad(Vector3 worldPos, IReadOnlyList<Vector3> squadPositions)
        {
            if (squadPositions == null || squadPositions.Count == 0)
            {
                return 0f;
            }

            float minSq = float.MaxValue;
            for (int i = 0; i < squadPositions.Count; i++)
            {
                float dSq = (worldPos - squadPositions[i]).sqrMagnitude;
                if (dSq < minSq)
                {
                    minSq = dSq;
                }
            }

            return minSq;
        }

        public void InvalidateSceneEnemyLookups()
        {
            _sceneEnemyLookupBuilt = false;
        }

        private void RebuildSceneEnemyLookups()
        {
            _sceneEnemyLookupBuilt = false;
            if (_coordinator != null)
            {
                _coordinator.RefreshSceneCaches();
            }
            EnsureSceneEnemyLookups();
        }

        private void EnsureSceneEnemyLookups()
        {
            if (_sceneEnemyLookupBuilt || _coordinator == null)
            {
                return;
            }

            if (_coordinator.ActiveZombies.Count == 0 && _coordinator.ActiveRaiders.Count == 0)
            {
                _coordinator.RefreshSceneCaches();
            }

            _sceneZombiesById.Clear();
            IReadOnlyList<ZombieEnemyController> zombies = _coordinator.ActiveZombies;
            for (int i = 0; i < zombies.Count; i++)
            {
                ZombieEnemyController z = zombies[i];
                if (z != null && !z.IsClientReplicaOnly && z.EnemyId > 0 && z.EnemyId < DynamicEnemyIdThreshold)
                {
                    _sceneZombiesById[z.EnemyId] = z;
                }
            }

            _sceneRaidersById.Clear();
            IReadOnlyList<RaiderEnemyController> raiders = _coordinator.ActiveRaiders;
            for (int i = 0; i < raiders.Count; i++)
            {
                RaiderEnemyController r = raiders[i];
                if (r != null &&
                    r.RaiderId > 0 &&
                    !r.name.StartsWith("ClientReplica_Raider_", StringComparison.Ordinal))
                {
                    _sceneRaidersById[r.RaiderId] = r;
                }
            }

            // BUG-061 / BUG-063: Never freeze an empty lookup table when scene enemies are not yet cached.
            _sceneEnemyLookupBuilt = _sceneZombiesById.Count > 0 || _sceneRaidersById.Count > 0;
        }

        private GameObject ResolveZombieReplicaPrefab(EnemyArchetype archetype, int variantIndex = 0)
        {
            int maxVar = ZombieVisualVariantPlanner.GetVariantCount(archetype) - 1;
            int clampedVariant = Math.Clamp(variantIndex, 0, maxVar);
            int idx = LargeMapWorldRuntime.GetVariantPoolIndex(archetype, clampedVariant);
            if (_cachedArchetypePrefabs[idx] != null)
            {
                return _cachedArchetypePrefabs[idx];
            }

            if (_cachedLargeMapRuntime == null)
            {
                _cachedLargeMapRuntime = FindAnyObjectByType<LargeMapWorldRuntime>();
            }

            if (_cachedLargeMapRuntime != null)
            {
                GameObject exact = GetExactSerializedPrefab(_cachedLargeMapRuntime, archetype, clampedVariant);
                if (exact != null)
                {
                    _cachedArchetypePrefabs[idx] = exact;
                    return exact;
                }
            }

            BuildingEnemySpawnZone[] zones = FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Include);
            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i] == null) continue;
                GameObject exactZone = GetExactSerializedPrefab(zones[i], archetype, clampedVariant);
                if (exactZone != null)
                {
                    _cachedArchetypePrefabs[idx] = exactZone;
                    return exactZone;
                }
            }

            if (!_resourcesPrefabAttempted[idx])
            {
                _resourcesPrefabAttempted[idx] = true;
                GameObject resPrefab = Resources.Load<GameObject>(GetZombieResourcePath(archetype, clampedVariant));
                if (resPrefab != null)
                {
                    _cachedArchetypePrefabs[idx] = resPrefab;
                    return resPrefab;
                }
            }

            if (_cachedLargeMapRuntime != null)
            {
                GameObject resolved = _cachedLargeMapRuntime.ResolvePrefabForArchetype(archetype, clampedVariant);
                if (resolved != null)
                {
                    return resolved;
                }
            }

            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i] == null) continue;
                GameObject zoneResolved = zones[i].ResolvePrefabForArchetype(archetype, clampedVariant);
                if (zoneResolved != null)
                {
                    return zoneResolved;
                }
            }

            return null;
        }

        private static GameObject GetExactSerializedPrefab(LargeMapWorldRuntime rt, EnemyArchetype archetype, int variantIndex)
        {
            switch (archetype)
            {
                case EnemyArchetype.Walker:
                {
                    int v = Math.Clamp(variantIndex, 0, ZombieVisualVariantPlanner.GetVariantCount(EnemyArchetype.Walker) - 1);
                    if (v == 1) return rt.WalkerFemaleAPrefab;
                    if (v == 2) return rt.WalkerMaleBPrefab;
                    return rt.WalkerMaleAPrefab;
                }
                case EnemyArchetype.Runner:
                {
                    int v = Math.Clamp(variantIndex, 0, ZombieVisualVariantPlanner.GetVariantCount(EnemyArchetype.Runner) - 1);
                    return v == 1 ? rt.RunnerFemalePrefab : rt.RunnerMalePrefab;
                }
                case EnemyArchetype.Howler: return rt.HowlerPrefab;
                case EnemyArchetype.Riot: return rt.RiotPrefab;
                case EnemyArchetype.Crawler: return rt.CrawlerPrefab;
                case EnemyArchetype.Bruiser: return rt.BruiserPrefab;
                default: return rt.WalkerMaleAPrefab;
            }
        }

        private static GameObject GetExactSerializedPrefab(BuildingEnemySpawnZone zone, EnemyArchetype archetype, int variantIndex)
        {
            switch (archetype)
            {
                case EnemyArchetype.Walker:
                {
                    int v = Math.Clamp(variantIndex, 0, ZombieVisualVariantPlanner.GetVariantCount(EnemyArchetype.Walker) - 1);
                    if (v == 1) return zone.WalkerFemaleAPrefab;
                    if (v == 2) return zone.WalkerMaleBPrefab;
                    return zone.WalkerMaleAPrefab;
                }
                case EnemyArchetype.Runner:
                {
                    int v = Math.Clamp(variantIndex, 0, ZombieVisualVariantPlanner.GetVariantCount(EnemyArchetype.Runner) - 1);
                    return v == 1 ? zone.RunnerFemalePrefab : zone.RunnerMalePrefab;
                }
                case EnemyArchetype.Howler: return zone.HowlerPrefab;
                case EnemyArchetype.Riot: return zone.RiotPrefab;
                case EnemyArchetype.Crawler: return zone.CrawlerPrefab;
                case EnemyArchetype.Bruiser: return zone.BruiserPrefab;
                default: return zone.WalkerMaleAPrefab;
            }
        }

        private static string GetZombieResourcePath(EnemyArchetype archetype, int variantIndex)
        {
            return "Enemies/" + ZombieVisualVariantPlanner.GetPrefabBaseName(archetype, variantIndex);
        }

        private ZombieEnemyController SpawnClientDynamicZombieReplica(CoopEnemyNetEntry entry)
        {
            ZombieEnemyController.UnpackZombieArchetypeVariantByte(entry.StyleOrArchetype, out EnemyArchetype archetype, out int rawVariantIndex);
            int maxVar = ZombieVisualVariantPlanner.GetVariantCount(archetype) - 1;
            int variantIndex = rawVariantIndex > maxVar ? maxVar : rawVariantIndex;
            GameObject prefab = ResolveZombieReplicaPrefab(archetype, variantIndex);
            if (prefab == null)
            {
                return null;
            }

            if (_clientDynamicZombiesRoot == null)
            {
                var rootGo = new GameObject("ClientReplicatedZombies");
                _clientDynamicZombiesRoot = rootGo.transform;
            }

            GameObject inst = EnemySpawnClearance.InstantiateWithDisabledNavAgent(
                prefab,
                entry.Position,
                Quaternion.Euler(0f, entry.YawDegrees, 0f),
                _clientDynamicZombiesRoot,
                ref _inactiveReplicaStaging,
                transform);
            inst.name = $"ClientReplica_{ZombieVisualVariantPlanner.GetPrefabBaseName(archetype, variantIndex)}_{entry.EntityId}";
            ZombieEnemyController ctrl = inst.GetComponent<ZombieEnemyController>();
            if (ctrl == null)
            {
                Destroy(inst);
                return null;
            }

            inst.SetActive(true);
            ctrl.ConfigureAsClientReplica(entry.EntityId, archetype, variantIndex);
            return ctrl;
        }

        private void ClearClientDynamicZombies()
        {
            foreach (KeyValuePair<int, ZombieEnemyController> kvp in _clientDynamicZombiesById)
            {
                if (kvp.Value != null)
                {
                    Destroy(kvp.Value.gameObject);
                }
            }

            _clientDynamicZombiesById.Clear();
            if (_clientDynamicZombiesRoot != null)
            {
                Destroy(_clientDynamicZombiesRoot.gameObject);
                _clientDynamicZombiesRoot = null;
            }
        }

        private GameObject ResolveClientRaiderPrefab(RaiderRole role)
        {
            int idx = Mathf.Clamp((int)role, 0, _cachedRaiderRolePrefabs.Length - 1);
            if (!_raiderRolePrefabAttempted[idx])
            {
                _raiderRolePrefabAttempted[idx] = true;
                _cachedRaiderRolePrefabs[idx] = Resources.Load<GameObject>($"Enemies/Raider_{role}");
                if (_cachedRaiderRolePrefabs[idx] == null)
                {
                    Debug.LogWarning($"[RaidAuthorityNetworkState] Role prefab 'Enemies/Raider_{role}' missing; falling back to 'Enemies/Raider_Hostile'.");
                }
            }

            if (_cachedRaiderRolePrefabs[idx] != null)
            {
                return _cachedRaiderRolePrefabs[idx];
            }

            if (!_raiderFallbackPrefabAttempted)
            {
                _raiderFallbackPrefabAttempted = true;
                _cachedRaiderFallbackPrefab = Resources.Load<GameObject>("Enemies/Raider_Hostile");
            }

            return _cachedRaiderFallbackPrefab;
        }

        private RaiderEnemyController SpawnClientDynamicRaiderReplica(CoopEnemyNetEntry entry, RaiderRole role)
        {
            GameObject prefab = ResolveClientRaiderPrefab(role);
            if (prefab == null)
            {
                return null;
            }

            if (_clientDynamicRaidersRoot == null)
            {
                var rootGo = new GameObject("ClientReplicatedRaiders");
                _clientDynamicRaidersRoot = rootGo.transform;
            }

            GameObject inst = EnemySpawnClearance.InstantiateWithDisabledNavAgent(
                prefab,
                entry.Position,
                Quaternion.Euler(0f, entry.YawDegrees, 0f),
                _clientDynamicRaidersRoot,
                ref _inactiveReplicaStaging,
                transform);
            inst.name = $"ClientReplica_Raider_{role}_{entry.EntityId}";
            RaiderEnemyController ctrl = inst.GetComponent<RaiderEnemyController>();
            if (ctrl == null)
            {
                Destroy(inst);
                return null;
            }

            inst.SetActive(true);
            ctrl.ConfigureRaiderRole(entry.EntityId, role, isDynamicRaider: true);
            return ctrl;
        }

        private void ClearClientDynamicRaiders()
        {
            foreach (KeyValuePair<int, RaiderEnemyController> kvp in _clientDynamicRaidersById)
            {
                if (kvp.Value != null)
                {
                    Destroy(kvp.Value.gameObject);
                }
            }

            _clientDynamicRaidersById.Clear();
            if (_clientDynamicRaidersRoot != null)
            {
                Destroy(_clientDynamicRaidersRoot.gameObject);
                _clientDynamicRaidersRoot = null;
            }
        }

        private void ClearClientReplicatedDrops()
        {
            foreach (KeyValuePair<int, LootContainerInteractable> kvp in _clientReplicatedDrops)
            {
                if (kvp.Value != null)
                {
                    _coordinator?.UnregisterDynamicLootContainer(kvp.Value);
                    Destroy(kvp.Value.gameObject);
                }
            }

            _clientReplicatedDrops.Clear();
        }

        private void SyncRemotePlayerAvatars(ulong localClientId)
        {
            _posesScratch[0] = SquadPose0.Value;
            _posesScratch[1] = SquadPose1.Value;
            _posesScratch[2] = SquadPose2.Value;
            _posesScratch[3] = SquadPose3.Value;
            _seenRemoteIdsScratch.Clear();

            for (int i = 0; i < _posesScratch.Length; i++)
            {
                CoopPlayerPoseNetData pose = _posesScratch[i];
                // Local player ALWAYS stays First-Person -> never spawn a 3D avatar for localClientId!
                if (!pose.Occupied || pose.ClientId == localClientId)
                {
                    continue;
                }

                _seenRemoteIdsScratch.Add(pose.ClientId);
                if (!_remoteAvatars.TryGetValue(pose.ClientId, out CoopRemotePlayerAvatar avatar) || avatar == null)
                {
                    avatar = CreateRemoteAvatar(pose.ClientId, pose.DisplayName);
                    _remoteAvatars[pose.ClientId] = avatar;
                }

                if (avatar.CallsignSlotIndex != i)
                {
                    avatar.ApplyCallsignSlot(i);
                }

                avatar.ApplyReplicatedPose(in pose);
            }

            if (_remoteAvatars.Count > _seenRemoteIdsScratch.Count)
            {
                _removeRemoteIdsScratch.Clear();
                foreach (KeyValuePair<ulong, CoopRemotePlayerAvatar> kvp in _remoteAvatars)
                {
                    if (!_seenRemoteIdsScratch.Contains(kvp.Key))
                    {
                        _removeRemoteIdsScratch.Add(kvp.Key);
                    }
                }

                for (int i = 0; i < _removeRemoteIdsScratch.Count; i++)
                {
                    ulong id = _removeRemoteIdsScratch[i];
                    if (_remoteAvatars.TryGetValue(id, out CoopRemotePlayerAvatar deadAvatar) && deadAvatar != null)
                    {
                        Destroy(deadAvatar.gameObject);
                    }

                    _remoteAvatars.Remove(id);
                }
            }
        }

        private CoopRemotePlayerAvatar CreateRemoteAvatar(ulong clientId, string displayName)
        {
            if (_remoteAvatarsRoot == null)
            {
                var rootGo = new GameObject("CoopRemoteTeammates");
                _remoteAvatarsRoot = rootGo.transform;
            }

            var go = new GameObject($"CoopTeammate_{clientId}");
            go.transform.SetParent(_remoteAvatarsRoot, false);
            CoopRemotePlayerAvatar avatar = go.AddComponent<CoopRemotePlayerAvatar>();
            avatar.Initialize(clientId, displayName, _remoteSurvivorAvatarTemplate, _remoteSurvivorAnimatorController);
            return avatar;
        }

        private void ClearRemoteAvatars()
        {
            foreach (KeyValuePair<ulong, CoopRemotePlayerAvatar> kvp in _remoteAvatars)
            {
                if (kvp.Value != null)
                {
                    Destroy(kvp.Value.gameObject);
                }
            }

            _remoteAvatars.Clear();
            if (_remoteAvatarsRoot != null)
            {
                Destroy(_remoteAvatarsRoot.gameObject);
                _remoteAvatarsRoot = null;
            }
        }

        private static byte EncodeBleedoutByte(CoopRaidParticipantState participant, CoopRaidConfig config)
        {
            if (participant == null || participant.LifeState != PlayerLifeState.Downed)
            {
                return 0;
            }

            float maxSec = config != null && config.BleedoutDurationSeconds > 0.1f ? config.BleedoutDurationSeconds : 30f;
            return EncodeNormalizedByte((float)(participant.BleedoutRemainingSeconds / maxSec));
        }

        private static byte EncodeNormalizedByte(float value01)
        {
            return (byte)Mathf.RoundToInt(Mathf.Clamp01(value01) * 255f);
        }

        private static void WritePoseIfChanged(NetworkVariable<CoopPlayerPoseNetData> target, CoopPlayerPoseNetData next)
        {
            if (!target.Value.Equals(next))
            {
                target.Value = next;
            }
        }
    }
}
