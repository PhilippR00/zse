using Unity.Netcode;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Host-authoritative NGO state replication bridge (One Writer Per Value: Server writes, Clients read).
    /// Mirrors compact gameplay state from <see cref="RaidGameCoordinator"/> into NGO NetworkVariables.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public sealed class RaidAuthorityNetworkState : NetworkBehaviour
    {
        [SerializeField] private RaidGameCoordinator _coordinator;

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

        private void Awake()
        {
            if (_coordinator == null)
            {
                _coordinator = GetComponent<RaidGameCoordinator>();
            }
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (_coordinator == null)
            {
                _coordinator = FindAnyObjectByType<RaidGameCoordinator>();
            }

            if (IsServer)
            {
                PushAuthoritativeState();
            }
        }

        private void LateUpdate()
        {
            if (!IsSpawned || !IsServer)
            {
                return;
            }

            PushAuthoritativeState();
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
        }
    }
}
