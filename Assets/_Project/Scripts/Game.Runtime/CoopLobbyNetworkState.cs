using System;
using System.Collections.Generic;
using Unity.Netcode;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    public struct CoopLobbyHeaderNetData : INetworkSerializable, IEquatable<CoopLobbyHeaderNetData>
    {
        public string SelectedSectorId;
        public int TimeOfDayPreset;
        public bool IsRaidInProgress;
        public int StateRevision;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            string sector = SelectedSectorId ?? string.Empty;
            serializer.SerializeValue(ref sector);
            SelectedSectorId = sector;
            serializer.SerializeValue(ref TimeOfDayPreset);
            serializer.SerializeValue(ref IsRaidInProgress);
            serializer.SerializeValue(ref StateRevision);
        }

        public bool Equals(CoopLobbyHeaderNetData other)
        {
            return string.Equals(SelectedSectorId ?? string.Empty, other.SelectedSectorId ?? string.Empty, StringComparison.Ordinal) &&
                   TimeOfDayPreset == other.TimeOfDayPreset &&
                   IsRaidInProgress == other.IsRaidInProgress &&
                   StateRevision == other.StateRevision;
        }
    }

    public struct CoopLobbySlotNetData : INetworkSerializable, IEquatable<CoopLobbySlotNetData>
    {
        public bool Occupied;
        public int SlotIndex;
        public ulong ClientId;
        public bool IsHost;
        public string DisplayName;
        public int PlayerLevel;
        public int Xp;
        public int RaidsCompleted;
        public string LoadoutSummary;
        public bool IsReady;
        public bool IsInfectedInHub;
        public bool HasVehicleUnlocked;
        public int RaidOutcome;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Occupied);
            serializer.SerializeValue(ref SlotIndex);
            serializer.SerializeValue(ref ClientId);
            serializer.SerializeValue(ref IsHost);

            string name = DisplayName ?? string.Empty;
            serializer.SerializeValue(ref name);
            DisplayName = name;

            serializer.SerializeValue(ref PlayerLevel);
            serializer.SerializeValue(ref Xp);
            serializer.SerializeValue(ref RaidsCompleted);

            string loadout = LoadoutSummary ?? string.Empty;
            serializer.SerializeValue(ref loadout);
            LoadoutSummary = loadout;

            serializer.SerializeValue(ref IsReady);
            serializer.SerializeValue(ref IsInfectedInHub);
            serializer.SerializeValue(ref HasVehicleUnlocked);
            serializer.SerializeValue(ref RaidOutcome);
        }

        public bool Equals(CoopLobbySlotNetData other)
        {
            return Occupied == other.Occupied &&
                   SlotIndex == other.SlotIndex &&
                   ClientId == other.ClientId &&
                   IsHost == other.IsHost &&
                   string.Equals(DisplayName ?? string.Empty, other.DisplayName ?? string.Empty, StringComparison.Ordinal) &&
                   PlayerLevel == other.PlayerLevel &&
                   Xp == other.Xp &&
                   RaidsCompleted == other.RaidsCompleted &&
                   string.Equals(LoadoutSummary ?? string.Empty, other.LoadoutSummary ?? string.Empty, StringComparison.Ordinal) &&
                   IsReady == other.IsReady &&
                   IsInfectedInHub == other.IsInfectedInHub &&
                   HasVehicleUnlocked == other.HasVehicleUnlocked &&
                   RaidOutcome == other.RaidOutcome;
        }

        public static CoopLobbySlotNetData FromMember(int slotIndex, CoopLobbyMember member)
        {
            if (member == null)
            {
                return new CoopLobbySlotNetData { Occupied = false, SlotIndex = slotIndex };
            }

            return new CoopLobbySlotNetData
            {
                Occupied = true,
                SlotIndex = slotIndex,
                ClientId = member.ClientId,
                IsHost = member.IsHost,
                DisplayName = member.DisplayName ?? string.Empty,
                PlayerLevel = member.PlayerLevel,
                Xp = member.Xp,
                RaidsCompleted = member.RaidsCompleted,
                LoadoutSummary = member.LoadoutSummary ?? string.Empty,
                IsReady = member.IsReady,
                IsInfectedInHub = member.IsInfectedInHub,
                HasVehicleUnlocked = member.HasVehicleUnlocked,
                RaidOutcome = (int)member.RaidOutcome
            };
        }

        public CoopLobbyMember ToMember()
        {
            if (!Occupied)
            {
                return null;
            }

            var member = new CoopLobbyMember(
                SlotIndex,
                ClientId,
                IsHost,
                new CoopJoinRequest(
                    DisplayName,
                    PlayerLevel,
                    Xp,
                    RaidsCompleted,
                    LoadoutSummary,
                    IsInfectedInHub,
                    HasVehicleUnlocked),
                IsReady);
            member.RaidOutcome = (CoopPlayerRaidOutcome)RaidOutcome;
            return member;
        }
    }

    /// <summary>
    /// Host-authoritative NGO 3.3.0 replication bridge for the 2-4 player Hub Co-op Lobby.
    /// Strict One-Writer-Per-Value: Server writes NetworkVariables; Clients send RPC requests only.
    /// </summary>
    public sealed class CoopLobbyNetworkState : NetworkBehaviour
    {
        public readonly NetworkVariable<CoopLobbyHeaderNetData> Header = new NetworkVariable<CoopLobbyHeaderNetData>(
            new CoopLobbyHeaderNetData
            {
                SelectedSectorId = ProfileSaveRecord.DefaultSectorId,
                TimeOfDayPreset = (int)RaidTimeOfDayPreset.LateAutumnDay,
                IsRaidInProgress = false,
                StateRevision = 0
            },
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<CoopLobbySlotNetData> Slot0 = new NetworkVariable<CoopLobbySlotNetData>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<CoopLobbySlotNetData> Slot1 = new NetworkVariable<CoopLobbySlotNetData>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<CoopLobbySlotNetData> Slot2 = new NetworkVariable<CoopLobbySlotNetData>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<CoopLobbySlotNetData> Slot3 = new NetworkVariable<CoopLobbySlotNetData>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public event Action ReplicatedLobbyChanged;
        public event Action<ulong, CoopJoinRequest> ClientProfileSubmittedOnServer;
        public event Action<ulong, bool> ClientReadyToggledOnServer;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            Header.OnValueChanged += HandleHeaderChanged;
            Slot0.OnValueChanged += HandleSlotChanged;
            Slot1.OnValueChanged += HandleSlotChanged;
            Slot2.OnValueChanged += HandleSlotChanged;
            Slot3.OnValueChanged += HandleSlotChanged;

            if (!IsServer)
            {
                ZseGameApp.Instance?.CoopSessionOrNull?.NotifyLobbyNetworkStateSpawned(this);
                ReplicatedLobbyChanged?.Invoke();
            }
        }

        public override void OnNetworkDespawn()
        {
            Header.OnValueChanged -= HandleHeaderChanged;
            Slot0.OnValueChanged -= HandleSlotChanged;
            Slot1.OnValueChanged -= HandleSlotChanged;
            Slot2.OnValueChanged -= HandleSlotChanged;
            Slot3.OnValueChanged -= HandleSlotChanged;
            base.OnNetworkDespawn();
        }

        public void PushAuthoritativeLobby(CoopLobbyState lobby)
        {
            if (!IsSpawned || !IsServer || lobby == null)
            {
                return;
            }

            var nextHeader = new CoopLobbyHeaderNetData
            {
                SelectedSectorId = lobby.SelectedSectorId ?? ProfileSaveRecord.DefaultSectorId,
                TimeOfDayPreset = (int)lobby.SelectedTimeOfDay,
                IsRaidInProgress = lobby.IsRaidInProgress,
                StateRevision = lobby.StateRevision
            };
            if (!Header.Value.Equals(nextHeader))
            {
                Header.Value = nextHeader;
            }

            WriteSlotIfChanged(Slot0, CoopLobbySlotNetData.FromMember(0, lobby.GetSlot(0)));
            WriteSlotIfChanged(Slot1, CoopLobbySlotNetData.FromMember(1, lobby.GetSlot(1)));
            WriteSlotIfChanged(Slot2, CoopLobbySlotNetData.FromMember(2, lobby.GetSlot(2)));
            WriteSlotIfChanged(Slot3, CoopLobbySlotNetData.FromMember(3, lobby.GetSlot(3)));
        }

        public List<CoopLobbyMember> ReadReplicatedSlots()
        {
            var list = new List<CoopLobbyMember>(CoopLobbyState.MaxPlayers);
            AddSlotIfOccupied(list, Slot0.Value);
            AddSlotIfOccupied(list, Slot1.Value);
            AddSlotIfOccupied(list, Slot2.Value);
            AddSlotIfOccupied(list, Slot3.Value);
            return list;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void SubmitClientProfileServerRpc(
            string displayName,
            int playerLevel,
            int xp,
            int raidsCompleted,
            string loadoutSummary,
            bool isInfectedInHub,
            bool hasVehicleUnlocked,
            RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            var req = new CoopJoinRequest(
                displayName,
                playerLevel,
                xp,
                raidsCompleted,
                loadoutSummary,
                isInfectedInHub,
                hasVehicleUnlocked);
            ClientProfileSubmittedOnServer?.Invoke(senderId, req);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestToggleReadyServerRpc(bool ready, RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            ClientReadyToggledOnServer?.Invoke(senderId, ready);
        }

        private static void WriteSlotIfChanged(NetworkVariable<CoopLobbySlotNetData> target, CoopLobbySlotNetData next)
        {
            if (!target.Value.Equals(next))
            {
                target.Value = next;
            }
        }

        private static void AddSlotIfOccupied(List<CoopLobbyMember> list, CoopLobbySlotNetData data)
        {
            CoopLobbyMember m = data.ToMember();
            if (m != null)
            {
                list.Add(m);
            }
        }

        private void HandleHeaderChanged(CoopLobbyHeaderNetData prev, CoopLobbyHeaderNetData next)
        {
            if (!IsServer)
            {
                ReplicatedLobbyChanged?.Invoke();
            }
        }

        private void HandleSlotChanged(CoopLobbySlotNetData prev, CoopLobbySlotNetData next)
        {
            if (!IsServer)
            {
                ReplicatedLobbyChanged?.Invoke();
            }
        }
    }
}
