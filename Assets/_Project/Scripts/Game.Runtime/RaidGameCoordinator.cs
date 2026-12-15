using Unity.Netcode;
using UnityEngine;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Host-authoritative coordinator for the Hub <-> Raid <-> Summary game loop in the greybox scene.
    /// Keeps all rules in <see cref="HubRaidSession"/> and <see cref="PlayerCombatState"/> (Core.Simulation)
    /// and syncs Unity presentation/input state.
    /// </summary>
    public sealed class RaidGameCoordinator : MonoBehaviour
    {
        [SerializeField] private TextAsset _itemsAndLoadoutsJson;
        [SerializeField] private HubOverlayController _hubOverlay;
        [SerializeField] private RaidHudController _raidHud;
        [SerializeField] private ThirdPersonCapsuleController _playerController;
        [SerializeField] private PlayerCombatBridge _combatBridge;
        [SerializeField] private BootstrapHudController _bootstrapHud;
        [SerializeField] private Vector3 _raidSpawnPosition = new Vector3(0f, 1.0f, 0f);
        [SerializeField] private int _hubTreatmentCostCredits = 200;

        private HubRaidSession _session;
        private NoiseEventBus _noiseBus;
        private double _currentRaidElapsedSeconds;
        private int _currentRaidKills;
        private bool _bootstrapHudHidden;

        public HubRaidSession Session => _session;
        public NoiseEventBus NoiseBus => _noiseBus;
        public PlayerCombatBridge CombatBridge => _combatBridge;
        public GameLoopPhase CurrentPhase => _session != null ? _session.Phase : GameLoopPhase.Hub;
        public double CurrentRaidElapsedSeconds => _currentRaidElapsedSeconds;
        public int CurrentRaidKills => _currentRaidKills;

        public bool IsAuthority
        {
            get
            {
                NetworkManager nm = NetworkManager.Singleton;
                return nm == null || !nm.IsListening || nm.IsServer;
            }
        }

        private void Awake()
        {
            ItemsAndLoadoutsConfig config = JsonConfigLoader.LoadItemsAndLoadouts(_itemsAndLoadoutsJson);
            _session = new HubRaidSession(config);
            _noiseBus = new NoiseEventBus();
        }

        private void OnEnable()
        {
            if (_hubOverlay == null) _hubOverlay = FindAnyObjectByType<HubOverlayController>();
            if (_raidHud == null) _raidHud = FindAnyObjectByType<RaidHudController>();
            if (_playerController == null) _playerController = FindAnyObjectByType<ThirdPersonCapsuleController>();
            if (_combatBridge == null) _combatBridge = FindAnyObjectByType<PlayerCombatBridge>();
            if (_bootstrapHud == null) _bootstrapHud = FindAnyObjectByType<BootstrapHudController>();

            if (_hubOverlay != null)
            {
                _hubOverlay.StartRaidRequested += HandleStartRaidRequested;
                _hubOverlay.ReturnToHubRequested += HandleReturnToHubRequested;
                _hubOverlay.HubTreatmentRequested += HandleHubTreatmentRequested;
            }

            if (_combatBridge != null)
            {
                _combatBridge.BindSharedNoiseBus(_noiseBus);
                _combatBridge.PlayerDied += HandlePlayerDied;
                _combatBridge.TargetKilled += HandleTargetKilled;
            }
        }

        private void Start()
        {
            if (_hubOverlay != null && _session != null)
            {
                _hubOverlay.SetSelectedLoadout(_session.Config.CreateDefaultLoadoutSelection());
            }

            SyncSceneState();
        }

        private void Update()
        {
            if (!_bootstrapHudHidden && _bootstrapHud != null && _bootstrapHud.Root != null)
            {
                _bootstrapHud.Root.style.display = DisplayStyle.None;
                _bootstrapHudHidden = true;
            }

            if (_session != null && _session.Phase == GameLoopPhase.InRaid)
            {
                _currentRaidElapsedSeconds += Time.deltaTime;
                RefreshRaidHud();
            }
        }

        private void OnDisable()
        {
            if (_hubOverlay != null)
            {
                _hubOverlay.StartRaidRequested -= HandleStartRaidRequested;
                _hubOverlay.ReturnToHubRequested -= HandleReturnToHubRequested;
                _hubOverlay.HubTreatmentRequested -= HandleHubTreatmentRequested;
            }

            if (_combatBridge != null)
            {
                _combatBridge.PlayerDied -= HandlePlayerDied;
                _combatBridge.TargetKilled -= HandleTargetKilled;
            }
        }

        public bool RequestStartRaid(LoadoutSelection selection)
        {
            if (!IsAuthority || _session == null)
            {
                return false;
            }

            if (!_session.TryStartRaid(selection))
            {
                return false;
            }

            _currentRaidElapsedSeconds = 0.0;
            _currentRaidKills = 0;
            _noiseBus.Clear();
            ResetPlayerToSpawn();

            if (_combatBridge != null)
            {
                _combatBridge.BindSharedNoiseBus(_noiseBus);
                _combatBridge.InitializeForRaid(_session.CurrentRaid, _session.Config.AmmoItemId);
            }

            SyncSceneState();
            return true;
        }

        public bool RequestAddRaidLoot(string itemId, int quantity, bool preferSecureContainer = false)
        {
            if (!IsAuthority || _session == null)
            {
                return false;
            }

            bool added = _session.TryAddRaidLoot(itemId, quantity, preferSecureContainer);
            if (added && _combatBridge != null && string.Equals(itemId, _session.Config.AmmoItemId, System.StringComparison.Ordinal))
            {
                _combatBridge.CombatState.AddReserveAmmo(quantity);
            }

            RefreshRaidHud();
            return added;
        }

        public void RecordKill()
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            _currentRaidKills++;
        }

        public bool RequestCompleteExtraction(bool isInfected)
        {
            if (!IsAuthority || _session == null)
            {
                return false;
            }

            if (_combatBridge != null && _session.CurrentRaid != null)
            {
                _combatBridge.SyncRemainingAmmoToLoadout(_session.CurrentRaid, _session.Config.AmmoItemId);
            }

            if (!_session.CompleteExtraction(isInfected, _currentRaidElapsedSeconds, _currentRaidKills))
            {
                return false;
            }

            SyncSceneState();
            return true;
        }

        public bool RequestCompleteDeath(RaidOutcome deathOutcome = RaidOutcome.Died)
        {
            if (!IsAuthority || _session == null)
            {
                return false;
            }

            if (!_session.CompleteDeath(deathOutcome, _currentRaidElapsedSeconds, _currentRaidKills))
            {
                return false;
            }

            SyncSceneState();
            return true;
        }

        public bool RequestReturnToHub()
        {
            if (!IsAuthority || _session == null)
            {
                return false;
            }

            if (!_session.ReturnToHub())
            {
                return false;
            }

            SyncSceneState();
            return true;
        }

        public bool RequestHubTreatment()
        {
            if (!IsAuthority || _session == null)
            {
                return false;
            }

            if (!_session.TryPayHubTreatment(_hubTreatmentCostCredits))
            {
                return false;
            }

            SyncSceneState();
            return true;
        }

        private void HandleStartRaidRequested(LoadoutSelection selection)
        {
            RequestStartRaid(selection);
        }

        private void HandleReturnToHubRequested()
        {
            RequestReturnToHub();
        }

        private void HandleHubTreatmentRequested()
        {
            RequestHubTreatment();
        }

        private void HandlePlayerDied()
        {
            if (_session != null && _session.Phase == GameLoopPhase.InRaid)
            {
                RequestCompleteDeath(RaidOutcome.Died);
            }
        }

        private void HandleTargetKilled()
        {
            RecordKill();
        }

        private void ResetPlayerToSpawn()
        {
            if (_playerController == null)
            {
                return;
            }

            CharacterController cc = _playerController.GetComponent<CharacterController>();
            if (cc != null)
            {
                bool wasEnabled = cc.enabled;
                cc.enabled = false;
                _playerController.transform.SetPositionAndRotation(_raidSpawnPosition, Quaternion.identity);
                cc.enabled = wasEnabled;
            }
            else
            {
                _playerController.transform.SetPositionAndRotation(_raidSpawnPosition, Quaternion.identity);
            }
        }

        private void SyncSceneState()
        {
            bool inRaid = _session != null && _session.Phase == GameLoopPhase.InRaid;
            if (_playerController != null)
            {
                _playerController.enabled = inRaid;
            }

            if (_hubOverlay != null && _session != null)
            {
                _hubOverlay.ApplySessionState(_session, _hubTreatmentCostCredits);
            }

            if (_raidHud != null)
            {
                _raidHud.SetHudVisible(inRaid);
                if (inRaid)
                {
                    RefreshRaidHud();
                }
            }
        }

        private void RefreshRaidHud()
        {
            if (_raidHud == null || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            int antidotes = _session.CurrentRaid != null
                ? _session.CurrentRaid.GetTotalCount(_session.Config.AntidoteItemId)
                : 0;

            _raidHud.ApplyCombatState(
                _combatBridge != null ? _combatBridge.CombatState : null,
                antidotes,
                _currentRaidElapsedSeconds,
                timerCritical: false);
        }
    }
}
