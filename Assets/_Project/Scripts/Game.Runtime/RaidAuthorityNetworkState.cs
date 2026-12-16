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
        public bool IsDead;
        public bool IsInfected;
        public bool HasMelee;
        public bool HasFirearm;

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
            serializer.SerializeValue(ref IsDead);
            serializer.SerializeValue(ref IsInfected);
            serializer.SerializeValue(ref HasMelee);
            serializer.SerializeValue(ref HasFirearm);
        }

        public bool Equals(CoopPlayerPoseNetData other)
        {
            return Occupied == other.Occupied &&
                   ClientId == other.ClientId &&
                   string.Equals(DisplayName ?? string.Empty, other.DisplayName ?? string.Empty, StringComparison.Ordinal) &&
                   (Position - other.Position).sqrMagnitude < 0.0004f &&
                   Mathf.Abs(YawDegrees - other.YawDegrees) < 0.25f &&
                   Hp == other.Hp &&
                   IsDead == other.IsDead &&
                   IsInfected == other.IsInfected &&
                   HasMelee == other.HasMelee &&
                   HasFirearm == other.HasFirearm;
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

    /// <summary>
    /// Compact Host-authoritative snapshot of active enemies & looted container indices pushed at fixed cadence.
    /// </summary>
    public struct CoopWorldEntitiesSnapshot : INetworkSerializable, IEquatable<CoopWorldEntitiesSnapshot>
    {
        public int Revision;
        public CoopEnemyNetEntry[] Enemies;
        public int[] LootedContainerIndices;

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
        }

        public bool Equals(CoopWorldEntitiesSnapshot other)
        {
            return Revision == other.Revision;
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
        private const int MaxReplicatedEnemies = 36;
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

        // --- 4-Player Squad Poses (Drives Remote 3D Char_Survivor_Hub Avatars) ---
        public readonly NetworkVariable<CoopPlayerPoseNetData> SquadPose0 = new NetworkVariable<CoopPlayerPoseNetData>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<CoopPlayerPoseNetData> SquadPose1 = new NetworkVariable<CoopPlayerPoseNetData>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<CoopPlayerPoseNetData> SquadPose2 = new NetworkVariable<CoopPlayerPoseNetData>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<CoopPlayerPoseNetData> SquadPose3 = new NetworkVariable<CoopPlayerPoseNetData>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        // --- Host-Authoritative Enemy & Loot Snapshot ---
        public readonly NetworkVariable<CoopWorldEntitiesSnapshot> WorldEntitiesSnapshot = new NetworkVariable<CoopWorldEntitiesSnapshot>(
            new CoopWorldEntitiesSnapshot { Revision = 0, Enemies = Array.Empty<CoopEnemyNetEntry>(), LootedContainerIndices = Array.Empty<int>() },
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private readonly Dictionary<ulong, CoopPlayerPoseNetData> _serverClientPoses = new Dictionary<ulong, CoopPlayerPoseNetData>(4);
        private readonly Dictionary<ulong, CoopRemotePlayerAvatar> _remoteAvatars = new Dictionary<ulong, CoopRemotePlayerAvatar>(4);
        private readonly List<CoopEnemyNetEntry> _enemyPushBuffer = new List<CoopEnemyNetEntry>(MaxReplicatedEnemies);
        private readonly List<int> _lootedIdxBuffer = new List<int>(64);
        private readonly List<Vector3> _squadPositionsBuffer = new List<Vector3>(4);
        private readonly CoopPlayerPoseNetData[] _posesScratch = new CoopPlayerPoseNetData[4];
        private readonly HashSet<ulong> _seenRemoteIdsScratch = new HashSet<ulong>();
        private readonly List<ulong> _removeRemoteIdsScratch = new List<ulong>(4);
        private const float ClientPoseSendIntervalSeconds = 0.05f;
        private const float MaxClientLootDistanceFromServerPoseMeters = 6.0f;
        private const float MaxValidWorldCoordAbs = 10000.0f;
        private float _entitySyncCooldown;
        private float _clientPoseSendCooldown;
        private bool _hasSentClientPose;
        private Vector3 _lastSentClientPos;
        private float _lastSentClientYaw;
        private bool _lastSentClientMelee;
        private bool _lastSentClientFirearm;
        private int _entitySnapshotRevision;
        private int _lastAppliedEntityRevision = -1;
        private Transform _remoteAvatarsRoot;
        private LargeMapWorldRuntime _cachedLargeMapRuntime;
        private ThirdPersonCapsuleController _cachedLocalController;
        private bool _serverDisconnectSubscribed;

        public GameObject RemoteSurvivorAvatarTemplate => _remoteSurvivorAvatarTemplate;
        public RuntimeAnimatorController RemoteSurvivorAnimatorController => _remoteSurvivorAnimatorController;
        public IReadOnlyDictionary<ulong, CoopRemotePlayerAvatar> ActiveRemoteAvatars => _remoteAvatars;

        public void SetRemoteSurvivorAvatarTemplate(GameObject template, RuntimeAnimatorController controller)
        {
            _remoteSurvivorAvatarTemplate = template;
            _remoteSurvivorAnimatorController = controller;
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
                PushAuthoritativeState();
            }
            else
            {
                _hasSentClientPose = false;
                _clientPoseSendCooldown = 0f;
                ApplyClientVisualReplicas();
            }
        }

        public override void OnNetworkDespawn()
        {
            UnsubscribeServerDisconnect();
            _serverClientPoses.Clear();
            _entitySnapshotRevision = 0;
            _lastAppliedEntityRevision = -1;
            _hasSentClientPose = false;
            ClearRemoteAvatars();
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

            RemoveRemoteSquadPoseAsHost(clientId);
        }

        public bool RemoveRemoteSquadPoseAsHost(ulong clientId)
        {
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
                SubmitLocalClientPoseIfNeeded();
                ApplyClientVisualReplicas();
            }
        }

        /// <summary>
        /// Returns world positions of all active squad players (Host + connected Co-op clients)
        /// so <see cref="LargeMapWorldRuntime"/> streams POIs around every teammate.
        /// </summary>
        public IReadOnlyList<Vector3> GatherActiveSquadPositions(Vector3 hostFallbackPos)
        {
            _squadPositionsBuffer.Clear();
            _squadPositionsBuffer.Add(hostFallbackPos);
            foreach (KeyValuePair<ulong, CoopPlayerPoseNetData> kvp in _serverClientPoses)
            {
                if (kvp.Value.Occupied && !kvp.Value.IsDead)
                {
                    _squadPositionsBuffer.Add(kvp.Value.Position);
                }
            }

            return _squadPositionsBuffer;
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

            PushSquadPosesAsHost();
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

            _enemyPushBuffer.Clear();
            IReadOnlyList<ZombieEnemyController> zombies = _coordinator.ActiveZombies;
            for (int i = 0; i < zombies.Count && _enemyPushBuffer.Count < MaxReplicatedEnemies; i++)
            {
                ZombieEnemyController z = zombies[i];
                if (z == null || !z.isActiveAndEnabled) continue;
                _enemyPushBuffer.Add(new CoopEnemyNetEntry
                {
                    EntityId = z.EnemyId,
                    Kind = 0,
                    StyleOrArchetype = (byte)z.Archetype,
                    Position = z.transform.position,
                    YawDegrees = z.transform.eulerAngles.y,
                    MoveSpeed = z.CurrentMoveSpeed,
                    IsAlertOrAiming = z.IsChasingOrAttacking,
                    IsDead = !z.IsAlive,
                    EventSeq = z.CurrentAnimEventSeq,
                    EventKind = z.LastAnimEventKind
                });
            }

            IReadOnlyList<RaiderEnemyController> raiders = _coordinator.ActiveRaiders;
            for (int i = 0; i < raiders.Count && _enemyPushBuffer.Count < MaxReplicatedEnemies; i++)
            {
                RaiderEnemyController r = raiders[i];
                if (r == null || !r.isActiveAndEnabled) continue;
                _enemyPushBuffer.Add(new CoopEnemyNetEntry
                {
                    EntityId = r.RaiderId,
                    Kind = 1,
                    StyleOrArchetype = (byte)r.ActiveStyle,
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

            _entitySnapshotRevision++;
            WorldEntitiesSnapshot.Value = new CoopWorldEntitiesSnapshot
            {
                Revision = _entitySnapshotRevision,
                Enemies = _enemyPushBuffer.ToArray(),
                LootedContainerIndices = _lootedIdxBuffer.ToArray()
            };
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

            // Preserve server-authoritative vitals if this client already has a server entry.
            int hp = 100;
            bool isDead = false;
            bool isInfected = false;
            if (_serverClientPoses.TryGetValue(senderId, out CoopPlayerPoseNetData existing) && existing.Occupied)
            {
                hp = existing.Hp;
                isDead = existing.IsDead;
                isInfected = existing.IsInfected;
            }

            _serverClientPoses[senderId] = new CoopPlayerPoseNetData
            {
                Occupied = true,
                ClientId = senderId,
                DisplayName = sanitizedName,
                Position = worldPosition,
                YawDegrees = Mathf.Repeat(yawDegrees, 360f),
                Hp = hp,
                IsDead = isDead,
                IsInfected = isInfected,
                HasMelee = hasMelee,
                HasFirearm = hasFirearm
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

            _coordinator.TryLootNearestContainerAtPosition(authoritativePos);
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
                hostPos = _cachedLocalController.transform.position;
                hostYaw = _cachedLocalController.transform.eulerAngles.y;
            }

            bool hasMelee = _coordinator != null && _coordinator.Session != null && _coordinator.Session.CurrentRaid != null && _coordinator.Session.CurrentRaid.HasMeleeWeapon;
            bool hasFirearm = _coordinator != null && _coordinator.Session != null && _coordinator.Session.CurrentRaid != null && _coordinator.Session.CurrentRaid.HasFirearm;
            string hostName = ZseGameApp.Instance != null && ZseGameApp.Instance.ActiveProfile != null
                ? ZseGameApp.Instance.ActiveProfile.DisplayName
                : "Host";

            var hostPose = new CoopPlayerPoseNetData
            {
                Occupied = true,
                ClientId = hostId,
                DisplayName = hostName,
                Position = hostPos,
                YawDegrees = hostYaw,
                Hp = PlayerHp.Value,
                IsDead = PlayerHp.Value <= 0,
                IsInfected = PlayerInfected.Value,
                HasMelee = hasMelee,
                HasFirearm = hasFirearm
            };
            WritePoseIfChanged(SquadPose0, hostPose);

            CoopPlayerPoseNetData p1 = default;
            CoopPlayerPoseNetData p2 = default;
            CoopPlayerPoseNetData p3 = default;
            int idx = 0;
            foreach (KeyValuePair<ulong, CoopPlayerPoseNetData> kvp in _serverClientPoses)
            {
                if (!kvp.Value.Occupied) continue;
                if (idx == 0) p1 = kvp.Value;
                else if (idx == 1) p2 = kvp.Value;
                else if (idx == 2) p3 = kvp.Value;
                idx++;
            }

            WritePoseIfChanged(SquadPose1, p1);
            WritePoseIfChanged(SquadPose2, p2);
            WritePoseIfChanged(SquadPose3, p3);
        }

        private void SubmitLocalClientPoseIfNeeded()
        {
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

            Vector3 pos = _cachedLocalController.transform.position;
            float yaw = _cachedLocalController.transform.eulerAngles.y;
            ZseGameApp app = ZseGameApp.Instance;
            bool hasMelee = app == null || app.SelectedLoadout.TakeMelee;
            bool hasFirearm = app == null || app.SelectedLoadout.TakeFirearm;

            if (_hasSentClientPose &&
                (pos - _lastSentClientPos).sqrMagnitude < 0.0025f &&
                Mathf.Abs(Mathf.DeltaAngle(yaw, _lastSentClientYaw)) < 1.0f &&
                hasMelee == _lastSentClientMelee &&
                hasFirearm == _lastSentClientFirearm)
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

            SubmitClientPoseServerRpc(pos, yaw, hasMelee, hasFirearm, name);
        }

        private void ApplyClientVisualReplicas()
        {
            ulong localId = NetworkManager != null ? NetworkManager.LocalClientId : ulong.MaxValue;
            SyncRemotePlayerAvatars(localId);

            CoopWorldEntitiesSnapshot snap = WorldEntitiesSnapshot.Value;
            if (snap.Revision == _lastAppliedEntityRevision || _coordinator == null)
            {
                return;
            }

            _lastAppliedEntityRevision = snap.Revision;

            if (snap.Enemies != null)
            {
                IReadOnlyList<ZombieEnemyController> zombies = _coordinator.ActiveZombies;
                IReadOnlyList<RaiderEnemyController> raiders = _coordinator.ActiveRaiders;

                for (int i = 0; i < snap.Enemies.Length; i++)
                {
                    CoopEnemyNetEntry e = snap.Enemies[i];
                    if (e.Kind == 0)
                    {
                        for (int z = 0; z < zombies.Count; z++)
                        {
                            if (zombies[z] != null && zombies[z].EnemyId == e.EntityId)
                            {
                                zombies[z].ApplyClientReplicatedState(e.Position, e.YawDegrees, e.MoveSpeed, e.IsAlertOrAiming, e.IsDead, e.EventSeq, e.EventKind);
                                break;
                            }
                        }
                    }
                    else
                    {
                        for (int r = 0; r < raiders.Count; r++)
                        {
                            if (raiders[r] != null && raiders[r].RaiderId == e.EntityId)
                            {
                                raiders[r].ApplyClientReplicatedState((RaiderCombatStyle)e.StyleOrArchetype, e.Position, e.YawDegrees, e.MoveSpeed, e.IsAlertOrAiming, e.IsDead, e.EventSeq, e.EventKind);
                                break;
                            }
                        }
                    }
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

                avatar.ApplyReplicatedState(
                    pose.Position,
                    pose.YawDegrees,
                    pose.HasMelee,
                    pose.HasFirearm,
                    pose.IsDead,
                    pose.DisplayName);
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

        private static void WritePoseIfChanged(NetworkVariable<CoopPlayerPoseNetData> target, CoopPlayerPoseNetData next)
        {
            if (!target.Value.Equals(next))
            {
                target.Value = next;
            }
        }
    }
}
