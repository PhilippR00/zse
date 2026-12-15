using Unity.Netcode;
using UnityEngine;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Host-authoritative coordinator for the Hub <-> Raid <-> Summary game loop in the greybox scene.
    /// Keeps all rules in <see cref="HubRaidSession"/> (Core.Simulation) and syncs Unity presentation/input state.
    /// </summary>
    public sealed class RaidGameCoordinator : MonoBehaviour
    {
        [SerializeField] private TextAsset _itemsAndLoadoutsJson;
        [SerializeField] private HubOverlayController _hubOverlay;
        [SerializeField] private ThirdPersonCapsuleController _playerController;
        [SerializeField] private BootstrapHudController _bootstrapHud;
        [SerializeField] private Vector3 _raidSpawnPosition = new Vector3(0f, 1.0f, 0f);
        [SerializeField] private int _hubTreatmentCostCredits = 200;

        private HubRaidSession _session;
        private double _currentRaidElapsedSeconds;
        private int _currentRaidKills;
        private bool _bootstrapHudHidden;

        public HubRaidSession Session => _session;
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
        }

        private void OnEnable()
        {
            if (_hubOverlay == null)
            {
                _hubOverlay = FindAnyObjectByType<HubOverlayController>();
            }

            if (_playerController == null)
            {
                _playerController = FindAnyObjectByType<ThirdPersonCapsuleController>();
            }

            if (_bootstrapHud == null)
            {
                _bootstrapHud = FindAnyObjectByType<BootstrapHudController>();
            }

            if (_hubOverlay != null)
            {
                _hubOverlay.StartRaidRequested += HandleStartRaidRequested;
                _hubOverlay.ReturnToHubRequested += HandleReturnToHubRequested;
                _hubOverlay.HubTreatmentRequested += HandleHubTreatmentRequested;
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
                // Keep BootstrapHudController labels live for Sprint 0 smoke checks without cluttering Sprint 1 UI.
                _bootstrapHud.Root.style.display = DisplayStyle.None;
                _bootstrapHudHidden = true;
            }

            if (_session != null && _session.Phase == GameLoopPhase.InRaid)
            {
                _currentRaidElapsedSeconds += Time.deltaTime;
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
            ResetPlayerToSpawn();
            SyncSceneState();
            return true;
        }

        public bool RequestAddRaidLoot(string itemId, int quantity, bool preferSecureContainer = false)
        {
            if (!IsAuthority || _session == null)
            {
                return false;
            }

            return _session.TryAddRaidLoot(itemId, quantity, preferSecureContainer);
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
        }
    }
}
