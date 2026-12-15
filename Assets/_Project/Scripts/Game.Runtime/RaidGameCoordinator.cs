using System;
using System.Globalization;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Host-authoritative coordinator for the Hub <-> Raid <-> Summary game loop in the greybox scene.
    /// Keeps all rules in Core.Simulation and syncs Unity presentation, AI, loot, and input state.
    /// </summary>
    public sealed class RaidGameCoordinator : MonoBehaviour
    {
        [SerializeField] private TextAsset _itemsAndLoadoutsJson;
        [SerializeField] private TextAsset _infectionConfigJson;
        [SerializeField] private TextAsset _extractionConfigJson;
        [SerializeField] private TextAsset _atmosphereConfigJson;
        [SerializeField] private HubOverlayController _hubOverlay;
        [SerializeField] private RaidHudController _raidHud;
        [SerializeField] private ThirdPersonCapsuleController _playerController;
        [SerializeField] private PlayerCombatBridge _combatBridge;
        [SerializeField] private BootstrapHudController _bootstrapHud;
        [SerializeField] private SuburbAtmosphereController _atmosphereController;
        [SerializeField] private ZseProceduralAudio _proceduralAudio;
        [SerializeField] private GameObject _hubDioramaRoot;
        [SerializeField] private GameObject _raidCameraRig;
        [SerializeField] private Vector3 _raidSpawnPosition = new Vector3(0f, 1.0f, -22f);
        [SerializeField] private int _hubTreatmentCostCredits = 200;

        private HubRaidSession _session;
        private InfectionState _infection;
        private RaidExtractionState _extraction;
        private AtmosphereAndFlashlightState _atmosphere;
        private NoiseEventBus _noiseBus;
        private double _currentRaidElapsedSeconds;
        private int _currentRaidKills;
        private bool _bootstrapHudHidden;
        private ZombieEnemyController[] _zombies = Array.Empty<ZombieEnemyController>();
        private LootContainerInteractable[] _lootContainers = Array.Empty<LootContainerInteractable>();
        private ExtractionZoneBehaviour[] _extractionZones = Array.Empty<ExtractionZoneBehaviour>();
        private string _toastMessage = string.Empty;
        private float _toastRemainingSeconds;
        private bool _usingPersistentGameApp;
        private SectorDefinition _activeSector;
        private LargeMapWorldRuntime _largeMapRuntime;
        private ExtractionConfig _baseExtractionConfig;

        public HubRaidSession Session => _session;
        public InfectionState Infection => _infection;
        public RaidExtractionState Extraction => _extraction;
        public AtmosphereAndFlashlightState Atmosphere => _atmosphere;
        public NoiseEventBus NoiseBus => _noiseBus;
        public PlayerCombatBridge CombatBridge => _combatBridge;
        public GameLoopPhase CurrentPhase => _session != null ? _session.Phase : GameLoopPhase.Hub;
        public double CurrentRaidElapsedSeconds => _currentRaidElapsedSeconds;
        public int CurrentRaidKills => _currentRaidKills;
        public int BiteEventsReceived { get; private set; }
        public bool IsUsingPersistentGameApp => _usingPersistentGameApp;
        public SectorDefinition ActiveSector => _activeSector;

        public event Action<float, EnemyArchetype> PlayerBitten;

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
            InfectionConfig infectionCfg = JsonConfigLoader.LoadInfection(_infectionConfigJson);
            _infection = new InfectionState(infectionCfg);
            _hubTreatmentCostCredits = infectionCfg.HubTreatmentCostCredits;
            ExtractionConfig extractionCfg = JsonConfigLoader.LoadExtraction(_extractionConfigJson);
            _baseExtractionConfig = extractionCfg;
            _extraction = new RaidExtractionState(extractionCfg);
            AtmosphereConfig atmosphereCfg = JsonConfigLoader.LoadAtmosphere(_atmosphereConfigJson);
            _atmosphere = new AtmosphereAndFlashlightState(atmosphereCfg);
            _noiseBus = new NoiseEventBus();
        }

        private void OnEnable()
        {
            if (_hubOverlay == null) _hubOverlay = FindAnyObjectByType<HubOverlayController>();
            if (_raidHud == null) _raidHud = FindAnyObjectByType<RaidHudController>();
            if (_playerController == null) _playerController = FindAnyObjectByType<ThirdPersonCapsuleController>();
            if (_combatBridge == null) _combatBridge = FindAnyObjectByType<PlayerCombatBridge>();
            if (_bootstrapHud == null) _bootstrapHud = FindAnyObjectByType<BootstrapHudController>();
            if (_atmosphereController == null) _atmosphereController = FindAnyObjectByType<SuburbAtmosphereController>();
            if (_proceduralAudio == null) _proceduralAudio = FindAnyObjectByType<ZseProceduralAudio>();
            if (_atmosphereController != null && _atmosphere != null)
            {
                _atmosphereController.BindState(_atmosphere, this);
            }

            if (_hubOverlay != null)
            {
                _hubOverlay.StartRaidRequested += HandleStartRaidRequested;
                _hubOverlay.ReturnToHubRequested += HandleReturnToHubRequested;
                _hubOverlay.HubTreatmentRequested += HandleHubTreatmentRequested;
                _hubOverlay.ToggleTimeOfDayRequested += HandleToggleTimeOfDayRequested;
            }

            if (_raidHud != null)
            {
                _raidHud.UseAntidoteRequested += HandleUseAntidoteRequested;
            }

            if (_atmosphere != null && _raidHud != null)
            {
                _raidHud.SetAtmosphereStatus(_atmosphere.IsNight, _atmosphere.IsFlashlightOn, _atmosphere.BatteryPercent);
            }

            if (_combatBridge != null)
            {
                _combatBridge.BindSharedNoiseBus(_noiseBus);
                _combatBridge.AttackResolved += HandleAttackResolved;
                _combatBridge.PlayerDied += HandlePlayerDied;
                _combatBridge.TargetKilled += HandleTargetKilled;
            }
        }

        private void Start()
        {
            RefreshSceneCaches();

            ZseGameApp app = ZseGameApp.Instance;
            if (app != null && app.HasPendingSceneRaid &&
                app.ConsumePendingSceneRaid(
                    out HubRaidSession persistentSession,
                    out LoadoutSelection selectedLoadout,
                    out RaidTimeOfDayPreset selectedTimeOfDay,
                    out SectorDefinition selectedSector))
            {
                _usingPersistentGameApp = true;
                _activeSector = selectedSector;
                _session = persistentSession;

                if (_hubOverlay != null)
                {
                    _hubOverlay.SetSelectedLoadout(selectedLoadout);
                }

                InitializeSceneForActiveRaid(selectedTimeOfDay);
                return;
            }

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
                if (_toastRemainingSeconds > 0f)
                {
                    _toastRemainingSeconds = Mathf.Max(0f, _toastRemainingSeconds - Time.deltaTime);
                    if (_toastRemainingSeconds <= 0f)
                    {
                        _toastMessage = string.Empty;
                    }
                }

                if (TickInfection(Time.deltaTime))
                {
                    return;
                }

                if (TickExtractionAndRaidTimer(Time.deltaTime) != RaidTimerUpdateResult.Running)
                {
                    return;
                }

                _atmosphere?.Tick(Time.deltaTime);
                if (_largeMapRuntime != null && _playerController != null)
                {
                    _largeMapRuntime.TickHost(Time.deltaTime, _playerController.transform.position, this);
                }
                HandleInteractionInput();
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
                _hubOverlay.ToggleTimeOfDayRequested -= HandleToggleTimeOfDayRequested;
            }

            if (_raidHud != null)
            {
                _raidHud.UseAntidoteRequested -= HandleUseAntidoteRequested;
            }

            if (_combatBridge != null)
            {
                _combatBridge.AttackResolved -= HandleAttackResolved;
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

            InitializeSceneForActiveRaid(_atmosphere != null ? _atmosphere.TimeOfDay : RaidTimeOfDayPreset.LateAutumnDay);
            return true;
        }

        private void InitializeSceneForActiveRaid(RaidTimeOfDayPreset timeOfDay)
        {
            _currentRaidElapsedSeconds = 0.0;
            _currentRaidKills = 0;
            BiteEventsReceived = 0;
            _toastMessage = string.Empty;
            _toastRemainingSeconds = 0f;
            _noiseBus.Clear();
            _infection?.ResetForRaid();
            _largeMapRuntime = FindAnyObjectByType<LargeMapWorldRuntime>();

            // Honor per-sector RaidDurationSeconds on 600–1000m maps
            double sectorDuration = 0.0;
            if (_activeSector != null && _activeSector.RaidDurationSeconds > 0)
            {
                sectorDuration = _activeSector.RaidDurationSeconds;
            }
            else if (_largeMapRuntime != null && _largeMapRuntime.SectorRaidDurationSeconds > 0)
            {
                sectorDuration = _largeMapRuntime.SectorRaidDurationSeconds;
            }

            if (sectorDuration > 0.0 && _baseExtractionConfig != null)
            {
                _extraction = new RaidExtractionState(_baseExtractionConfig.WithRaidDuration(sectorDuration));
            }
            else
            {
                _extraction?.ResetForRaid();
            }

            if (_atmosphere != null)
            {
                _atmosphere.ResetForRaid(timeOfDay);
                if (timeOfDay == RaidTimeOfDayPreset.QuarantineNight && _atmosphere.HasBattery)
                {
                    _atmosphere.SetFlashlight(true);
                }

                _atmosphereController?.ApplyPresetImmediate(_atmosphere.TimeOfDay);
            }

            ResetPlayerToSpawn();
            if (_largeMapRuntime != null)
            {
                Vector3 spawnPos = _playerController != null ? _playerController.transform.position : _raidSpawnPosition;
                _largeMapRuntime.InitializeForNewRaid(spawnPos);
            }
            else
            {
                RespawnBuildingEnemyZones();
            }

            RefreshSceneCaches();
            ResetArenaEntities();

            if (_atmosphere != null && _raidHud != null)
            {
                _raidHud.SetAtmosphereStatus(_atmosphere.IsNight, _atmosphere.IsFlashlightOn, _atmosphere.BatteryPercent);
            }

            if (_combatBridge != null && _session != null)
            {
                _combatBridge.BindSharedNoiseBus(_noiseBus);
                _combatBridge.InitializeForRaid(_session.CurrentRaid, _session.Config.AmmoItemId);
            }

            SyncSceneState();
        }

        public bool RequestAddRaidLoot(string itemId, int quantity, bool preferSecureContainer = false)
        {
            if (!IsAuthority || _session == null)
            {
                return false;
            }

            bool added = _session.TryAddRaidLoot(itemId, quantity, preferSecureContainer);
            if (added && _combatBridge != null && string.Equals(itemId, _session.Config.AmmoItemId, StringComparison.Ordinal))
            {
                _combatBridge.CombatState.AddReserveAmmo(quantity);
            }

            RefreshRaidHud();
            return added;
        }

        public bool TryLootNearestContainer()
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid || _playerController == null)
            {
                return false;
            }

            LootContainerInteractable nearest = FindNearestAvailableLoot(_playerController.transform.position);
            if (nearest == null)
            {
                return false;
            }

            if (!nearest.TryLoot(this))
            {
                return false;
            }

            string itemName = _session.Config.GetDisplayName(nearest.ItemId);
            string dest = nearest.PreferSecureContainer ? " (Secure)" : string.Empty;
            _proceduralAudio?.PlayLootPickup();
            ShowToast(string.Format(CultureInfo.InvariantCulture, "Gefunden: {0} x{1}{2}", itemName, nearest.Quantity, dest), 2.5f);
            return true;
        }

        public void NotifyPlayerBitten(float infectionChance, EnemyArchetype sourceArchetype)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            BiteEventsReceived++;
            if (_infection != null && _infection.ApplyBiteDeterministic(infectionChance))
            {
                ShowToast("GEBISSEN! Infektion aktiv — nutze [H] Gegenmittel oder extrahiere!", 3.5f);
                if (_infection.IsZombified)
                {
                    RequestCompleteDeath(RaidOutcome.DiedZombified);
                    return;
                }

                RefreshRaidHud();
            }

            PlayerBitten?.Invoke(infectionChance, sourceArchetype);
        }

        public bool RequestUseAntidote()
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid || _infection == null)
            {
                return false;
            }

            if (!_infection.TryUseAntidote(_session))
            {
                return false;
            }

            ShowToast("Gegenmittel injiziert — Infektion geheilt!", 3.0f);
            RefreshRaidHud();
            return true;
        }

        public bool TickInfection(double deltaSeconds)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid || _infection == null)
            {
                return false;
            }

            if (_infection.Tick(deltaSeconds))
            {
                RequestCompleteDeath(RaidOutcome.DiedZombified);
                return true;
            }

            return false;
        }

        public RaidTimerUpdateResult TickExtractionAndRaidTimer(double deltaSeconds)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid || _extraction == null)
            {
                return RaidTimerUpdateResult.Running;
            }

            ExtractionZoneBehaviour activeZone = _playerController != null
                ? FindActiveExtractionZone(_playerController.transform.position)
                : null;

            ExtractionZoneType? insideType = activeZone != null ? activeZone.ZoneType : (ExtractionZoneType?)null;
            SimVector3 zonePos = activeZone != null
                ? new SimVector3(activeZone.transform.position.x, activeZone.transform.position.y, activeZone.transform.position.z)
                : SimVector3.Zero;

            double simClock = _combatBridge != null && _combatBridge.CombatState != null
                ? _combatBridge.CombatState.ElapsedTimeSeconds
                : _currentRaidElapsedSeconds;

            RaidTimerUpdateResult result = _extraction.Tick(deltaSeconds, insideType, zonePos, _noiseBus, simClock);
            if (result == RaidTimerUpdateResult.ExpiredMia)
            {
                RequestCompleteDeath(RaidOutcome.DiedMia);
            }
            else if (result == RaidTimerUpdateResult.Extracted)
            {
                RequestCompleteExtraction();
            }

            return result;
        }

        public void RecordKill()
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            _currentRaidKills++;
        }

        public bool RequestCompleteExtraction()
        {
            return RequestCompleteExtraction(_infection != null && _infection.IsInfected);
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

            if (_usingPersistentGameApp && ZseGameApp.Instance != null)
            {
                ZseGameApp.Instance.RecordRaidCompletedAndSave();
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

            if (_usingPersistentGameApp && ZseGameApp.Instance != null)
            {
                ZseGameApp.Instance.RecordRaidCompletedAndSave();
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

            if (_usingPersistentGameApp && ZseGameApp.Instance != null)
            {
                ZseGameApp.Instance.ReturnToHubBunker();
                return true;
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

        public void ShowToast(string message, float durationSeconds = 2.5f)
        {
            _toastMessage = message ?? string.Empty;
            _toastRemainingSeconds = Mathf.Max(0.1f, durationSeconds);
        }

        private void HandleInteractionInput()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.eKey.wasPressedThisFrame)
                {
                    TryLootNearestContainer();
                }

                if (kb.hKey.wasPressedThisFrame)
                {
                    RequestUseAntidote();
                }

                if (kb.fKey.wasPressedThisFrame)
                {
                    RequestToggleFlashlight();
                }

                if (kb.nKey.wasPressedThisFrame)
                {
                    RequestToggleTimeOfDay();
                }
            }
        }

        public bool RequestToggleFlashlight()
        {
            if (_atmosphere == null) return false;
            bool isOn = _atmosphere.ToggleFlashlight();
            _proceduralAudio?.PlayFlashlightClick();
            ShowToast(isOn ? "Taschenlampe EIN (Achtung: Sichtbarkeit erhöht)" : "Taschenlampe AUS", 1.8f);
            RefreshRaidHud();
            return isOn;
        }

        public RaidTimeOfDayPreset RequestToggleTimeOfDay()
        {
            if (_atmosphere == null) return RaidTimeOfDayPreset.LateAutumnDay;
            RaidTimeOfDayPreset next = _atmosphere.ToggleTimeOfDay();
            if (next == RaidTimeOfDayPreset.QuarantineNight && !_atmosphere.IsFlashlightOn && _atmosphere.HasBattery)
            {
                _atmosphere.SetFlashlight(true);
            }

            _atmosphereController?.ApplyPresetImmediate(next);
            if (_hubOverlay != null)
            {
                _hubOverlay.SetTimeOfDayPreset(next);
            }

            if (_session != null && _session.Phase == GameLoopPhase.InRaid)
            {
                ShowToast(next == RaidTimeOfDayPreset.QuarantineNight ? "QUARANTÄNE-NACHT · Taschenlampe [F]" : "SPÄTHERBST-TAG", 2.0f);
                RefreshRaidHud();
            }

            return next;
        }

        private LootContainerInteractable FindNearestAvailableLoot(Vector3 playerPos)
        {
            LootContainerInteractable best = null;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < _lootContainers.Length; i++)
            {
                LootContainerInteractable c = _lootContainers[i];
                if (c == null || c.IsLooted || !c.IsPlayerInRange(playerPos))
                {
                    continue;
                }

                float dSq = (c.transform.position - playerPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = c;
                }
            }

            return best;
        }

        private ExtractionZoneBehaviour FindActiveExtractionZone(Vector3 playerPos)
        {
            for (int i = 0; i < _extractionZones.Length; i++)
            {
                ExtractionZoneBehaviour zone = _extractionZones[i];
                if (zone != null && zone.ContainsPositionXZ(playerPos))
                {
                    return zone;
                }
            }

            return null;
        }

        private void RespawnBuildingEnemyZones()
        {
            if (!IsAuthority)
            {
                return;
            }

            BuildingEnemySpawnZone[] zones = FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Exclude);
            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i] != null)
                {
                    zones[i].RespawnForNewRaid();
                }
            }
        }

        private void RefreshSceneCaches()
        {
            _zombies = FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Include);
            _lootContainers = FindObjectsByType<LootContainerInteractable>(FindObjectsInactive.Include);
            _extractionZones = FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Include);
        }

        private void ResetArenaEntities()
        {
            for (int i = 0; i < _zombies.Length; i++)
            {
                if (_zombies[i] != null)
                {
                    _zombies[i].ResetForNewRaid();
                }
            }

            for (int i = 0; i < _lootContainers.Length; i++)
            {
                if (_lootContainers[i] != null)
                {
                    _lootContainers[i].ResetForNewRaid();
                }
            }
        }

        private void HandleStartRaidRequested(LoadoutSelection selection) => RequestStartRaid(selection);
        private void HandleReturnToHubRequested() => RequestReturnToHub();
        private void HandleHubTreatmentRequested() => RequestHubTreatment();
        private void HandleToggleTimeOfDayRequested() => RequestToggleTimeOfDay();
        private void HandleUseAntidoteRequested() => RequestUseAntidote();
        private void HandleTargetKilled() => RecordKill();

        private void HandleAttackResolved(AttackAttemptResult result, bool hitTarget, bool killedTarget)
        {
            if (hitTarget && _raidHud != null)
            {
                _raidHud.TriggerHitmarker(killedTarget);
            }
        }

        private void HandlePlayerDied()
        {
            if (_session != null && _session.Phase == GameLoopPhase.InRaid)
            {
                RequestCompleteDeath(RaidOutcome.Died);
            }
        }

        private void ResetPlayerToSpawn()
        {
            if (_playerController == null)
            {
                return;
            }

            Vector3 targetPos = _raidSpawnPosition;
            Quaternion targetRot = Quaternion.identity;
            if (_largeMapRuntime != null &&
                _largeMapRuntime.TryPickSpawnPoint(Environment.TickCount, out Vector3 sectorSpawnPos, out Quaternion sectorSpawnRot))
            {
                targetPos = sectorSpawnPos;
                targetRot = sectorSpawnRot;
            }

            CharacterController cc = _playerController.GetComponent<CharacterController>();
            if (cc != null)
            {
                bool wasEnabled = cc.enabled;
                cc.enabled = false;
                _playerController.transform.SetPositionAndRotation(targetPos, targetRot);
                cc.enabled = wasEnabled;
            }
            else
            {
                _playerController.transform.SetPositionAndRotation(targetPos, targetRot);
            }

            _playerController.SyncLookFromTransform();
        }

        private void SyncSceneState()
        {
            bool inRaid = _session != null && _session.Phase == GameLoopPhase.InRaid;
            if (_playerController != null)
            {
                _playerController.enabled = inRaid;
            }

            if (_hubDioramaRoot != null)
            {
                _hubDioramaRoot.SetActive(!inRaid);
            }

            if (_raidCameraRig != null)
            {
                _raidCameraRig.SetActive(inRaid);
            }

            if (_hubOverlay != null && _session != null)
            {
                if (_atmosphere != null)
                {
                    _hubOverlay.SetTimeOfDayPreset(_atmosphere.TimeOfDay);
                }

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

            double timerDisplay = _extraction != null ? _extraction.RaidRemainingSeconds : _currentRaidElapsedSeconds;
            bool timerCritical = _extraction != null && _extraction.IsRaidTimerCritical;

            _raidHud.ApplyCombatState(
                _combatBridge != null ? _combatBridge.CombatState : null,
                antidotes,
                timerDisplay,
                timerCritical);

            if (_infection != null)
            {
                _raidHud.SetInfectionBanner(
                    _infection.IsInfected,
                    _infection.RemainingSeconds,
                    antidotes,
                    _infection.Stage == InfectionStage.InfectedCritical);
            }

            if (_extraction != null)
            {
                _raidHud.SetExtractionBanner(
                    _extraction.IsExtracting,
                    _extraction.ActiveZone != null ? _extraction.ActiveZone.DisplayName : string.Empty,
                    _extraction.ActiveZone != null && _extraction.ActiveZone.EmitsAlarmNoise,
                    _extraction.ExtractionProgress01,
                    _extraction.ExtractionRemainingSeconds);
            }

            if (_atmosphere != null)
            {
                _raidHud.SetAtmosphereStatus(_atmosphere.IsNight, _atmosphere.IsFlashlightOn, _atmosphere.BatteryPercent);
            }

            if (_combatBridge != null)
            {
                bool meleeReady = _combatBridge.HasLivingTargetInMeleeRange(out _);
                _raidHud.SetMeleeTargetInRange(meleeReady);
            }

            string prompt = _toastMessage;
            if (string.IsNullOrEmpty(prompt) && _playerController != null)
            {
                LootContainerInteractable near = FindNearestAvailableLoot(_playerController.transform.position);
                if (near != null)
                {
                    prompt = $"[E] Durchsuchen: {near.ContainerLabel}";
                }
            }

            _raidHud.SetInteractionPrompt(prompt);
        }
    }
}
