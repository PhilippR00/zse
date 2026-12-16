using System;
using System.Collections.Generic;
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
        [SerializeField] private TextAsset _survivalConfigJson;
        [SerializeField] private TextAsset _crewAndSkillsConfigJson;
        [SerializeField] private HubOverlayController _hubOverlay;
        [SerializeField] private RaidHudController _raidHud;
        [SerializeField] private RaidInventoryOverlayController _inventoryOverlay;
        [SerializeField] private ThirdPersonCapsuleController _playerController;
        [SerializeField] private PlayerCombatBridge _combatBridge;
        [SerializeField] private SuburbAtmosphereController _atmosphereController;
        [SerializeField] private ZseProceduralAudio _proceduralAudio;
        [SerializeField] private GameObject _raidCameraRig;
        [SerializeField] private Vector3 _raidSpawnPosition = new Vector3(0f, 1.0f, -22f);
        [SerializeField] private int _hubTreatmentCostCredits = 200;

        private HubRaidSession _session;
        private InfectionState _infection;
        private RaidExtractionState _extraction;
        private AtmosphereAndFlashlightState _atmosphere;
        private PlayerSurvivalState _survival;
        private NoiseEventBus _noiseBus;
        private RaidAuthorityNetworkState _cachedNetAuth;
        private double _currentRaidElapsedSeconds;
        private int _currentRaidKills;
        private readonly List<ZombieEnemyController> _zombies = new List<ZombieEnemyController>(64);
        private RaiderEnemyController[] _raiders = Array.Empty<RaiderEnemyController>();
        private LootContainerInteractable[] _lootContainers = Array.Empty<LootContainerInteractable>();
        private readonly List<LootContainerInteractable> _dynamicLootContainers = new List<LootContainerInteractable>();
        private ExtractionZoneBehaviour[] _extractionZones = Array.Empty<ExtractionZoneBehaviour>();
        private float _meleeRangeCheckCooldown;
        private bool _cachedMeleeTargetInRange;
        private LootContainerInteractable _lastPromptContainer;
        private string _cachedContainerPrompt = string.Empty;
        private string _toastMessage = string.Empty;
        private float _toastRemainingSeconds;
        private bool _usingPersistentGameApp;
        private SectorDefinition _activeSector;
        private LargeMapWorldRuntime _largeMapRuntime;
        private ExtractionConfig _baseExtractionConfig;
        private PlayerProgressionModifiers _activeProgressionModifiers = PlayerProgressionModifiers.Identity;

        public HubRaidSession Session => _session;
        public InfectionState Infection => _infection;
        public RaidExtractionState Extraction => _extraction;
        public AtmosphereAndFlashlightState Atmosphere => _atmosphere;
        public PlayerSurvivalState Survival => _survival;
        public RaidInventoryOverlayController InventoryOverlay => _inventoryOverlay;
        public NoiseEventBus NoiseBus => _noiseBus;
        public PlayerCombatBridge CombatBridge => _combatBridge;
        public ZseProceduralAudio ProceduralAudio => _proceduralAudio;
        public IReadOnlyList<ZombieEnemyController> ActiveZombies => _zombies;
        public IReadOnlyList<RaiderEnemyController> ActiveRaiders => _raiders;
        public IReadOnlyList<LootContainerInteractable> LootContainers => _lootContainers;
        public GameLoopPhase CurrentPhase => _session != null ? _session.Phase : GameLoopPhase.Hub;
        public double CurrentRaidElapsedSeconds => _currentRaidElapsedSeconds;
        public int CurrentRaidKills => _currentRaidKills;
        public int BiteEventsReceived { get; private set; }
        public int RaiderHitEventsReceived { get; private set; }
        public bool IsUsingPersistentGameApp => _usingPersistentGameApp;
        public SectorDefinition ActiveSector => _activeSector;
        public PlayerProgressionModifiers ActiveProgressionModifiers => _activeProgressionModifiers;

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
            CrewAndSkillsConfig crewAndSkillsCfg = JsonConfigLoader.LoadCrewAndSkills(_crewAndSkillsConfigJson);
            _session = new HubRaidSession(config, crewAndSkillsCfg);
            InfectionConfig infectionCfg = JsonConfigLoader.LoadInfection(_infectionConfigJson);
            _infection = new InfectionState(infectionCfg);
            _hubTreatmentCostCredits = infectionCfg.HubTreatmentCostCredits;
            ExtractionConfig extractionCfg = JsonConfigLoader.LoadExtraction(_extractionConfigJson);
            _baseExtractionConfig = extractionCfg;
            _extraction = new RaidExtractionState(extractionCfg);
            AtmosphereConfig atmosphereCfg = JsonConfigLoader.LoadAtmosphere(_atmosphereConfigJson);
            _atmosphere = new AtmosphereAndFlashlightState(atmosphereCfg);
            SurvivalConfig survivalCfg = JsonConfigLoader.LoadSurvival(_survivalConfigJson);
            _survival = new PlayerSurvivalState(survivalCfg);
            _noiseBus = new NoiseEventBus();
            _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            DeduplicateSceneNetworkManagerIfPersistentCoopActive();
        }

        private static void DeduplicateSceneNetworkManagerIfPersistentCoopActive()
        {
            CoopSessionController coop = ZseGameApp.Instance != null ? ZseGameApp.Instance.CoopSessionOrNull : null;
            NetworkManager persistentNm = coop != null ? coop.ActiveNetworkManager : null;
            if (persistentNm == null || !persistentNm.IsListening)
            {
                return;
            }

            NetworkManager[] allManagers = FindObjectsByType<NetworkManager>(FindObjectsInactive.Include);
            for (int i = 0; i < allManagers.Length; i++)
            {
                NetworkManager candidate = allManagers[i];
                if (candidate != null && candidate != persistentNm && !candidate.IsListening)
                {
                    candidate.gameObject.SetActive(false);
                    Destroy(candidate.gameObject);
                }
            }
        }

        private void OnEnable()
        {
            if (_hubOverlay == null) _hubOverlay = FindAnyObjectByType<HubOverlayController>();
            if (_raidHud == null) _raidHud = FindAnyObjectByType<RaidHudController>();
            if (_inventoryOverlay == null) _inventoryOverlay = FindAnyObjectByType<RaidInventoryOverlayController>();
            if (_playerController == null) _playerController = FindAnyObjectByType<ThirdPersonCapsuleController>();
            if (_combatBridge == null) _combatBridge = FindAnyObjectByType<PlayerCombatBridge>();
            if (_atmosphereController == null) _atmosphereController = FindAnyObjectByType<SuburbAtmosphereController>();
            if (_proceduralAudio == null) _proceduralAudio = FindAnyObjectByType<ZseProceduralAudio>();
            if (_atmosphereController != null && _atmosphere != null)
            {
                _atmosphereController.BindState(_atmosphere, this);
            }

            if (_hubOverlay != null)
            {
                _hubOverlay.ReturnToHubRequested += HandleReturnToHubRequested;
            }

            if (_raidHud != null)
            {
                _raidHud.UseAntidoteRequested += HandleUseAntidoteRequested;
            }

            if (_inventoryOverlay != null)
            {
                _inventoryOverlay.CloseRequested += HandleInventoryCloseRequested;
                _inventoryOverlay.UseItemRequested += HandleInventoryUseItemRequested;
                _inventoryOverlay.RotateItemRequested += HandleInventoryRotateItemRequested;
                _inventoryOverlay.MoveItemRequested += HandleInventoryMoveItemRequested;
                _inventoryOverlay.TransferItemRequested += HandleInventoryTransferItemRequested;
                _inventoryOverlay.DropItemRequested += HandleInventoryDropItemRequested;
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
                    out LoadoutSelection _,
                    out RaidTimeOfDayPreset selectedTimeOfDay,
                    out SectorDefinition selectedSector))
            {
                _usingPersistentGameApp = true;
                _activeSector = selectedSector;
                _session = persistentSession;

                InitializeSceneForActiveRaid(selectedTimeOfDay);
                return;
            }

            // Direct Editor / PlayMode raid-map start: deploy cleanly straight into Raid (BUG-009: no legacy Hub popup!)
            if (_session != null && IsAuthority)
            {
                RequestStartRaid(_session.Config.CreateDefaultLoadoutSelection());
            }
            else
            {
                SyncSceneState();
            }
        }

        private void Update()
        {
            if (!IsAuthority)
            {
                // Connected NGO clients never mutate host simulation state (One writer per value).
                RefreshClientHudFromNetworkState();
                return;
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

                // Tick survival BEFORE infection so an antidote finishing on the exact same tick saves the player.
                if (TickSurvival(Time.deltaTime))
                {
                    return;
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
                    if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                    IReadOnlyList<Vector3> squadPos = _cachedNetAuth != null && _cachedNetAuth.IsSpawned
                        ? _cachedNetAuth.GatherActiveSquadPositions(_playerController.transform.position)
                        : null;
                    _largeMapRuntime.TickHost(Time.deltaTime, _playerController.transform.position, this, squadPos);
                }
                HandleInteractionInput();
                RefreshRaidHud();
            }
        }

        private void OnDisable()
        {
            if (_hubOverlay != null)
            {
                _hubOverlay.ReturnToHubRequested -= HandleReturnToHubRequested;
            }

            if (_raidHud != null)
            {
                _raidHud.UseAntidoteRequested -= HandleUseAntidoteRequested;
            }

            if (_inventoryOverlay != null)
            {
                _inventoryOverlay.CloseRequested -= HandleInventoryCloseRequested;
                _inventoryOverlay.UseItemRequested -= HandleInventoryUseItemRequested;
                _inventoryOverlay.RotateItemRequested -= HandleInventoryRotateItemRequested;
                _inventoryOverlay.MoveItemRequested -= HandleInventoryMoveItemRequested;
                _inventoryOverlay.TransferItemRequested -= HandleInventoryTransferItemRequested;
                _inventoryOverlay.DropItemRequested -= HandleInventoryDropItemRequested;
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
            RaiderHitEventsReceived = 0;
            _toastMessage = string.Empty;
            _toastRemainingSeconds = 0f;
            _noiseBus.Clear();
            _activeProgressionModifiers = _session != null
                ? _session.ComputeProgressionModifiers()
                : PlayerProgressionModifiers.Identity;
            _infection?.ResetForRaid();
            _infection?.ApplyProgressionModifiers(_activeProgressionModifiers);
            _survival?.ResetForRaid();
            _survival?.ApplyProgressionModifiers(_activeProgressionModifiers);
            SetInventoryOverlayOpen(false);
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
                _combatBridge.InitializeForRaid(_session.CurrentRaid, _session.Config.AmmoItemId, _activeProgressionModifiers);
            }

            if (_survival != null && _session != null)
            {
                SurvivalTickResult initSurv = _survival.Tick(0.0, _session, _combatBridge != null ? _combatBridge.CombatState : null, _infection);
                _playerController?.SetMoveSpeedMultiplier(initSurv.MoveSpeedMultiplier);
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
            if (added && _combatBridge != null)
            {
                if (string.Equals(itemId, _session.Config.AmmoItemId, StringComparison.Ordinal))
                {
                    _combatBridge.CombatState.AddReserveAmmo(quantity);
                }
            }

            RefreshRaidHud();
            return added;
        }

        public void RegisterDynamicLootContainer(LootContainerInteractable container)
        {
            if (container != null && !_dynamicLootContainers.Contains(container))
            {
                _dynamicLootContainers.Add(container);
            }
        }

        public void NotifyPlayerHitByRaider(float bleedChance, RaiderCombatStyle style)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            RaiderHitEventsReceived++;
            // Raiders deal physical damage + optional bleeding, NEVER zombie infection!
            bool bleedTriggered = _survival != null && bleedChance > 0f && _survival.ApplyRaiderHitBleedDeterministic(bleedChance);
            if (bleedTriggered)
            {
                ShowToast("PLÜNDERER-TREFFER · BLUTUNG! [B] Verband nutzen!", 3.2f);
            }
            else if (string.IsNullOrEmpty(_toastMessage))
            {
                ShowToast(style == RaiderCombatStyle.FirearmLoud ? "PLÜNDERER-BESCHUSS! Deckung suchen!" : "PLÜNDERER-NAHKAMPF!", 2.2f);
            }

            RefreshRaidHud();
        }

        public bool TryLootNearestContainer()
        {
            if (!IsAuthority)
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned && _playerController != null)
                {
                    _cachedNetAuth.RequestClientLootNearestServerRpc(_playerController.transform.position);
                }

                return false;
            }

            if (_playerController == null)
            {
                return false;
            }

            return TryLootNearestContainerAtPosition(_playerController.transform.position);
        }

        public bool TryLootNearestContainerAtPosition(Vector3 worldPosition)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return false;
            }

            LootContainerInteractable nearest = FindNearestAvailableLoot(worldPosition);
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

        private void RefreshClientHudFromNetworkState()
        {
            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth == null || !_cachedNetAuth.IsSpawned)
            {
                return;
            }

            if (_atmosphereController != null)
            {
                var replicatedTod = (RaidTimeOfDayPreset)_cachedNetAuth.TimeOfDayPreset.Value;
                if (_atmosphere != null && _atmosphere.TimeOfDay != replicatedTod)
                {
                    _atmosphere.ResetForRaid(replicatedTod);
                    _atmosphereController.ApplyPresetImmediate(replicatedTod);
                }
            }
        }

        public void NotifyPlayerBitten(float infectionChance, EnemyArchetype sourceArchetype)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            BiteEventsReceived++;
            bool infectedTriggered = _infection != null && _infection.ApplyBiteDeterministic(infectionChance);
            bool bleedTriggered = _survival != null && _survival.ApplyBiteBleedDeterministic();

            if (infectedTriggered && bleedTriggered)
            {
                ShowToast("GEBISSEN! Infektion & BLUTUNG aktiv — [H] Gegenmittel · [B] Verband!", 3.8f);
            }
            else if (infectedTriggered)
            {
                ShowToast("GEBISSEN! Infektion aktiv — nutze [H] Gegenmittel oder extrahiere!", 3.5f);
            }
            else if (bleedTriggered)
            {
                ShowToast("BLUTUNG! Nutze [B] Verband oder [Tab] Inventar!", 3.2f);
            }

            if (_infection != null && _infection.IsZombified)
            {
                RequestCompleteDeath(RaidOutcome.DiedZombified);
                return;
            }

            if (infectedTriggered || bleedTriggered)
            {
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

        public bool TickSurvival(double deltaSeconds)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid || _survival == null)
            {
                return false;
            }

            PlayerCombatState combat = _combatBridge != null ? _combatBridge.CombatState : null;
            SurvivalTickResult res = _survival.Tick(deltaSeconds, _session, combat, _infection);
            _playerController?.SetMoveSpeedMultiplier(res.MoveSpeedMultiplier);

            if (res.CompletedItemUse && !string.IsNullOrEmpty(res.CompletedFeedbackDe))
            {
                ShowToast(res.CompletedFeedbackDe, 2.8f);
                _inventoryOverlay?.SetFeedback(res.CompletedFeedbackDe);
                if (_inventoryOverlay != null && _inventoryOverlay.IsOpen)
                {
                    RefreshInventoryOverlay();
                }
            }

            if (res.BleedDamageApplied > 0 && combat != null && combat.IsDead)
            {
                RequestCompleteDeath(RaidOutcome.Died);
                return true;
            }

            return false;
        }

        public void ToggleInventoryOverlay()
        {
            if (_session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            bool next = _inventoryOverlay == null || !_inventoryOverlay.IsOpen;
            SetInventoryOverlayOpen(next);
        }

        public void SetInventoryOverlayOpen(bool open)
        {
            bool effectiveOpen = open && _session != null && _session.Phase == GameLoopPhase.InRaid;
            _playerController?.SetInventoryOverlayOpen(effectiveOpen);
            _raidHud?.SetCrosshairSuppressed(effectiveOpen);
            if (_inventoryOverlay != null)
            {
                _inventoryOverlay.SetOpen(effectiveOpen);
                if (effectiveOpen)
                {
                    RefreshInventoryOverlay();
                }
            }
        }

        public ItemUseResult RequestUseRaidItem(
            string itemId,
            string instanceId = null,
            bool fromSecureContainer = false,
            bool completeImmediately = false)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid || _survival == null)
            {
                return new ItemUseResult(false, false, itemId, "Nur im laufenden Raid nutzbar.");
            }

            PlayerCombatState combat = _combatBridge != null ? _combatBridge.CombatState : null;
            ItemUseResult result = _survival.TryUseItem(_session, combat, _infection, itemId, instanceId, fromSecureContainer, completeImmediately);
            if (!string.IsNullOrEmpty(result.FeedbackDe))
            {
                ShowToast(result.FeedbackDe, 2.5f);
                _inventoryOverlay?.SetFeedback(result.FeedbackDe);
            }

            RefreshRaidHud();
            RefreshInventoryOverlay();
            return result;
        }

        public bool RequestRotateRaidItem(bool inSecureContainer, string instanceId)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return false;
            }

            bool rotated = _session.TryRotateRaidItem(inSecureContainer, instanceId);
            _inventoryOverlay?.SetFeedback(rotated ? "Gegenstand gedreht." : "Kein Platz zum Drehen an dieser Position.");
            RefreshInventoryOverlay();
            return rotated;
        }

        public bool RequestMoveRaidItem(bool inSecureContainer, string instanceId, int targetX, int targetY, bool targetRotated)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return false;
            }

            bool moved = _session.TryMoveRaidItem(inSecureContainer, instanceId, targetX, targetY, targetRotated);
            if (!moved)
            {
                _inventoryOverlay?.SetFeedback("Zielzellen sind belegt oder außerhalb des Rasters.");
            }
            else
            {
                _inventoryOverlay?.SetFeedback(string.Empty);
            }

            RefreshInventoryOverlay();
            return moved;
        }

        public bool RequestTransferRaidItem(
            string instanceId,
            bool fromSecureContainer,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return false;
            }

            bool moved = _session.TryTransferRaidItem(instanceId, fromSecureContainer, targetX, targetY, targetRotated);
            string destName = fromSecureContainer ? "Rucksack" : "Secure Container";
            _inventoryOverlay?.SetFeedback(moved
                ? $"In {destName} verschoben."
                : $"Kein freier Platz im {destName}.");
            RefreshRaidHud();
            RefreshInventoryOverlay();
            return moved;
        }

        public bool RequestDropRaidItem(string instanceId, bool fromSecureContainer)
        {
            if (!IsAuthority || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return false;
            }

            if (!_session.TryDropRaidItem(instanceId, fromSecureContainer, out GridItemPlacement dropped))
            {
                return false;
            }

            string name = _session.Config.GetDisplayName(dropped.ItemId);
            if (_combatBridge != null &&
                string.Equals(dropped.ItemId, _session.Config.AmmoItemId, StringComparison.Ordinal))
            {
                _combatBridge.SyncReserveAmmoFromLoadout(_session.CurrentRaid, _session.Config.AmmoItemId);
            }

            if (_survival != null)
            {
                SurvivalTickResult r = _survival.Tick(0.0, _session, _combatBridge != null ? _combatBridge.CombatState : null, _infection);
                _playerController?.SetMoveSpeedMultiplier(r.MoveSpeedMultiplier);
            }

            string msg = string.Format(CultureInfo.InvariantCulture, "Abgelegt: {0} x{1}", name, dropped.Quantity);
            ShowToast(msg, 2.2f);
            _inventoryOverlay?.SetFeedback(msg);
            RefreshRaidHud();
            RefreshInventoryOverlay();
            return true;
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

            int effectiveCost = _session.ComputeProgressionModifiers().ApplyHubTreatmentDiscount(_hubTreatmentCostCredits);
            if (!_session.TryPayHubTreatment(effectiveCost))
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
            if (kb == null)
            {
                return;
            }

            if (kb.tabKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame)
            {
                ToggleInventoryOverlay();
                return;
            }

            bool invOpen = _inventoryOverlay != null && _inventoryOverlay.IsOpen;
            if (invOpen)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    SetInventoryOverlayOpen(false);
                }
                else if (kb.rKey.wasPressedThisFrame)
                {
                    _inventoryOverlay.TriggerRotateSelected();
                }

                return;
            }

            if (kb.eKey.wasPressedThisFrame)
            {
                TryLootNearestContainer();
            }

            if (kb.hKey.wasPressedThisFrame)
            {
                RequestUseAntidote();
            }

            if (kb.bKey.wasPressedThisFrame && _session != null)
            {
                RequestUseRaidItem(_session.Config.BandageItemId);
            }

            if (kb.vKey.wasPressedThisFrame && _session != null)
            {
                RequestUseRaidItem(_session.Config.MedkitItemId);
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

        public bool RequestToggleFlashlight()
        {
            if (!IsAuthority || _atmosphere == null) return false;
            bool isOn = _atmosphere.ToggleFlashlight();
            _proceduralAudio?.PlayFlashlightClick();
            ShowToast(isOn ? "Taschenlampe EIN (Achtung: Sichtbarkeit erhöht)" : "Taschenlampe AUS", 1.8f);
            RefreshRaidHud();
            return isOn;
        }

        public RaidTimeOfDayPreset RequestToggleTimeOfDay()
        {
            if (!IsAuthority || _atmosphere == null) return RaidTimeOfDayPreset.LateAutumnDay;
            RaidTimeOfDayPreset next = _atmosphere.ToggleTimeOfDay();
            if (next == RaidTimeOfDayPreset.QuarantineNight && !_atmosphere.IsFlashlightOn && _atmosphere.HasBattery)
            {
                _atmosphere.SetFlashlight(true);
            }

            _atmosphereController?.ApplyPresetImmediate(next);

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

            for (int i = 0; i < _dynamicLootContainers.Count; i++)
            {
                LootContainerInteractable c = _dynamicLootContainers[i];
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

        public void RegisterDynamicZombie(ZombieEnemyController zombie)
        {
            if (zombie != null && !_zombies.Contains(zombie))
            {
                _zombies.Add(zombie);
            }
        }

        public void UnregisterDynamicZombie(ZombieEnemyController zombie)
        {
            if (zombie != null)
            {
                _zombies.Remove(zombie);
            }
        }

        public void RefreshSceneCaches()
        {
            _zombies.Clear();
            ZombieEnemyController[] foundZombies = FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Include);
            for (int i = 0; i < foundZombies.Length; i++)
            {
                if (foundZombies[i] != null)
                {
                    _zombies.Add(foundZombies[i]);
                }
            }

            _raiders = FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include);
            _lootContainers = FindObjectsByType<LootContainerInteractable>(FindObjectsInactive.Include);
            _extractionZones = FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Include);
        }

        private void ResetArenaEntities()
        {
            for (int i = 0; i < _dynamicLootContainers.Count; i++)
            {
                if (_dynamicLootContainers[i] != null)
                {
                    Destroy(_dynamicLootContainers[i].gameObject);
                }
            }
            _dynamicLootContainers.Clear();

            for (int i = _zombies.Count - 1; i >= 0; i--)
            {
                if (_zombies[i] == null)
                {
                    _zombies.RemoveAt(i);
                }
                else
                {
                    _zombies[i].ResetForNewRaid();
                }
            }

            int raidSeedBase = Environment.TickCount;
            for (int i = 0; i < _raiders.Length; i++)
            {
                if (_raiders[i] != null)
                {
                    _raiders[i].ResetForNewRaid(raidSeedBase ^ (_raiders[i].RaiderId * 7919));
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

        private void HandleReturnToHubRequested() => RequestReturnToHub();
        private void HandleUseAntidoteRequested() => RequestUseAntidote();
        private void HandleTargetKilled() => RecordKill();
        private void HandleInventoryCloseRequested() => SetInventoryOverlayOpen(false);
        private void HandleInventoryUseItemRequested(string itemId, string instanceId, bool fromSecure) => RequestUseRaidItem(itemId, instanceId, fromSecure);
        private void HandleInventoryRotateItemRequested(bool inSecure, string instanceId) => RequestRotateRaidItem(inSecure, instanceId);
        private void HandleInventoryMoveItemRequested(bool inSecure, string instanceId, int x, int y, bool rot) => RequestMoveRaidItem(inSecure, instanceId, x, y, rot);
        private void HandleInventoryTransferItemRequested(string instanceId, bool fromSecure, int? x, int? y, bool? rot) => RequestTransferRaidItem(instanceId, fromSecure, x, y, rot);
        private void HandleInventoryDropItemRequested(string instanceId, bool fromSecure) => RequestDropRaidItem(instanceId, fromSecure);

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

            if (_raidCameraRig != null)
            {
                _raidCameraRig.SetActive(inRaid);
            }

            if (_hubOverlay != null && _session != null)
            {
                _hubOverlay.ApplySessionState(_session);
            }

            if (_raidHud != null)
            {
                _raidHud.SetHudVisible(inRaid);
                if (inRaid)
                {
                    RefreshRaidHud();
                }
            }

            if (!inRaid)
            {
                SetInventoryOverlayOpen(false);
            }
        }

        private void RefreshInventoryOverlay()
        {
            if (_inventoryOverlay == null || !_inventoryOverlay.IsOpen || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                return;
            }

            _inventoryOverlay.ApplyState(
                _session,
                _combatBridge != null ? _combatBridge.CombatState : null,
                _infection,
                _survival);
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

            _raidHud.BeginBatchUpdate();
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

            if (_survival != null)
            {
                string useTitle = _survival.IsUsingItem
                    ? _session.Config.GetDisplayName(_survival.UsingItemId)
                    : string.Empty;
                _raidHud.SetSurvivalStatus(
                    _survival.HungerPercent,
                    _survival.HungerLevel,
                    _survival.ThirstPercent,
                    _survival.ThirstLevel,
                    _survival.BleedStacks,
                    _survival.CurrentCarryWeightKg,
                    _survival.WeightLevel,
                    _survival.IsUsingItem,
                    useTitle,
                    _survival.UseProgress01,
                    _survival.UseRemainingSeconds);
            }

            if (_inventoryOverlay != null && _inventoryOverlay.IsOpen)
            {
                _inventoryOverlay.RefreshLiveVitals(
                    _session,
                    _combatBridge != null ? _combatBridge.CombatState : null,
                    _infection,
                    _survival);
            }

            if (_combatBridge != null)
            {
                _meleeRangeCheckCooldown -= Time.deltaTime;
                if (_meleeRangeCheckCooldown <= 0f)
                {
                    _meleeRangeCheckCooldown = 0.10f;
                    _cachedMeleeTargetInRange = _combatBridge.HasLivingTargetInMeleeRange(out _);
                }

                _raidHud.SetMeleeTargetInRange(_cachedMeleeTargetInRange);
            }

            string prompt = _toastMessage;
            if (string.IsNullOrEmpty(prompt) && _playerController != null)
            {
                LootContainerInteractable near = FindNearestAvailableLoot(_playerController.transform.position);
                if (near != null)
                {
                    if (near != _lastPromptContainer)
                    {
                        _lastPromptContainer = near;
                        _cachedContainerPrompt = $"[E] Durchsuchen: {near.ContainerLabel}";
                    }

                    prompt = _cachedContainerPrompt;
                }
                else
                {
                    _lastPromptContainer = null;
                    _cachedContainerPrompt = string.Empty;
                }
            }

            _raidHud.SetInteractionPrompt(prompt);
            _raidHud.EndBatchUpdate();
        }
    }
}
