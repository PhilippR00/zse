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
    /// Host-authoritative coordinator for the Hub <-> Raid <-> Summary game loop in raid scenes.
    /// Keeps all rules in Core.Simulation and syncs Unity presentation, AI, loot, and input state.
    /// </summary>
    public sealed partial class RaidGameCoordinator : MonoBehaviour
    {
        [SerializeField] private TextAsset _itemsAndLoadoutsJson;
        [SerializeField] private TextAsset _infectionConfigJson;
        [SerializeField] private TextAsset _extractionConfigJson;
        [SerializeField] private TextAsset _atmosphereConfigJson;
        [SerializeField] private TextAsset _survivalConfigJson;
        [SerializeField] private TextAsset _crewAndSkillsConfigJson;
        [SerializeField] private TextAsset _weaponsConfigJson;
        [SerializeField] private TextAsset _coopRaidConfigJson;
        [SerializeField] private TextAsset _zombieAudioConfigJson;
        [SerializeField] private HubOverlayController _hubOverlay;
        [SerializeField] private RaidHudController _raidHud;
        [SerializeField] private RaidInventoryOverlayController _inventoryOverlay;
        [SerializeField] private LootContainerOverlayController _lootContainerOverlay;
        [SerializeField] private OptionsModalController _optionsModal;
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
        private readonly List<RaiderEnemyController> _raiders = new List<RaiderEnemyController>(24);
        private LootContainerInteractable[] _lootContainers = Array.Empty<LootContainerInteractable>();
        private readonly List<LootContainerInteractable> _dynamicLootContainers = new List<LootContainerInteractable>();
        private readonly List<LootContainerInteractable> _worldSeedLootContainers = new List<LootContainerInteractable>();
        private readonly List<LootContainerInteractable> _searchableLootContainers = new List<LootContainerInteractable>();
        private readonly Dictionary<int, LootContainerInteractable> _searchableContainersBySlotId = new Dictionary<int, LootContainerInteractable>();
        private readonly HashSet<int> _lootedWorldSeedSlotIds = new HashSet<int>();
        private readonly LootSearchSessionState _lootSearchSession = new LootSearchSessionState();
        private LootContainerInteractable _activeSearchContainer;
        private LootContainerInteractable _activePopupContainer;
        private bool _weaponActionSinceLastSearchTick;
        private LootContainerOverlayController _subscribedLootContainerOverlay;
        private int _nextDynamicDropId = 1;
        private int _worldDropSequence;
        private Material _worldDropPouchBodyMaterial;
        private Material _worldDropPouchTrimMaterial;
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
        private WeaponCatalogConfig _weaponCatalog;
        private CoopRaidConfig _coopRaidConfig;
        private ZombieAudioConfig _zombieAudioConfig;
        private ZseProceduralAudio _lastConfiguredAudio;
        private CoopRaidParticipantSystem _participantSystem;
        private CoopRaidParticipantSystem _clientSpectatorMirror;
        private readonly CoopSpectatorState _spectatorState = new CoopSpectatorState();
        private readonly DirectionalDamageIndicatorTracker _directionalDamageTracker = new DirectionalDamageIndicatorTracker();
        private readonly List<CoopParticipantReloadStageEvent> _participantReloadEventsBuffer = new List<CoopParticipantReloadStageEvent>(8);
        private ZseAmbientAndFoleyController _ambientAndFoleyController;
        private ThirdPersonCapsuleController _subscribedItemUseController;
        private bool _clientLocalIsUsingItem;
        private CoopSpectatorCameraController _spectatorCamera;
        private bool _hostPendingFinishWasExtraction;
        private bool _hostPendingFinishIsInfected;
        private RaidOutcome _hostPendingFinishDeathOutcome = RaidOutcome.Died;
        private bool _hostPendingFinishRecorded;
        private bool _clientOutcomeRecorded;
        private bool _clientOutcomeCameraPoseApplied;
        private bool _clientViewingSpectatorInsteadOfSummary;
        private bool _isHoldingRevive;
        private ulong _reviveTargetClientId = CoopRaidParticipantState.NoReviverClientId;
        private float _clientReviveSendCooldown;
        private float _clientMoveSlowRemainingSeconds;
        private float _clientMoveSlowMultiplier = 1.0f;
        private struct ActiveClientItemUseMeta
        {
            public ulong ClientId;
            public string ItemId;
            public string InstanceId;
            public bool FromSecure;
            public int TotalCountBefore;
        }
        private struct ClientSpreadBloomState
        {
            public float BloomDegrees;
            public float LastShotServerTime;
        }
        private readonly List<ActiveClientItemUseMeta> _itemUseTickBuffer = new List<ActiveClientItemUseMeta>(4);
        private readonly List<string> _completedItemUseFeedbackBuffer = new List<string>(4);
        private readonly Dictionary<ulong, ClientSpreadBloomState> _clientSpreadBloomByClientId = new Dictionary<ulong, ClientSpreadBloomState>(4);
        private readonly HashSet<ulong> _notifiedOutcomeClientIds = new HashSet<ulong>();
        private readonly HashSet<ulong> _spectatorPresentClientIdsBuffer = new HashSet<ulong>();
        private readonly List<CoopSquadContractEventNetData> _pendingRemoteContractEvents = new List<CoopSquadContractEventNetData>(8);
        private PlayerProgressionModifiers _activeProgressionModifiers = PlayerProgressionModifiers.Identity;
        private RaidContractTracker _contractTracker;
        private readonly HashSet<string> _visitedPoiIdsThisRaid = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Vector3> _poiSquadPositionsBuffer = new List<Vector3>(4);
        private readonly List<HudCompassPoiMarker> _compassPoiMarkersBuffer = new List<HudCompassPoiMarker>(8);
        private readonly List<ContractCompassPoiTarget> _cachedCompassPoiTargets = new List<ContractCompassPoiTarget>(8);
        private bool _contractTrackerDirty = true;
        private float _poiVisitCheckCooldown;
        private bool _lastPushedShowContractTracker = true;
        private const float PoiVisitCheckIntervalSeconds = 0.35f;

        public HubRaidSession Session => _session;
        public InfectionState Infection => _infection;
        public RaidExtractionState Extraction => _extraction;
        public AtmosphereAndFlashlightState Atmosphere => _atmosphere;
        public PlayerSurvivalState Survival => _survival;
        public RaidInventoryOverlayController InventoryOverlay => _inventoryOverlay;
        public LootContainerOverlayController LootContainerOverlay => _lootContainerOverlay;
        public LootSearchSessionState LootSearchSession => _lootSearchSession;
        public bool IsLootContainerPopupOpen => _lootContainerOverlay != null && _lootContainerOverlay.IsOpen;
        public IReadOnlyList<LootContainerInteractable> ActiveSearchableContainers => _searchableLootContainers;
        public HubOverlayController HubOverlay => _hubOverlay;
        public OptionsModalController OptionsModal => _optionsModal;
        public bool IsOptionsModalOpen => _optionsModal != null && _optionsModal.IsOpen;
        private bool IsAnyRaidModalOpen =>
            (_inventoryOverlay != null && _inventoryOverlay.IsOpen) ||
            IsLootContainerPopupOpen ||
            IsOptionsModalOpen ||
            AlphaBugReportController.IsAnyModalOpenOrCapturing;
        public NoiseEventBus NoiseBus => _noiseBus;
        public ThirdPersonCapsuleController PlayerController => _playerController;
        public PlayerCombatBridge CombatBridge => _combatBridge;
        public ZseProceduralAudio ProceduralAudio => _proceduralAudio;
        public IReadOnlyList<ZombieEnemyController> ActiveZombies => _zombies;
        public IReadOnlyList<RaiderEnemyController> ActiveRaiders => _raiders;
        public IReadOnlyList<LootContainerInteractable> LootContainers => _lootContainers;
        public IReadOnlyList<LootContainerInteractable> DynamicLootContainers => _dynamicLootContainers;
        public IReadOnlyList<LootContainerInteractable> WorldSeedLootContainers => _worldSeedLootContainers;
        public GameLoopPhase CurrentPhase => _session != null ? _session.Phase : GameLoopPhase.Hub;
        public double CurrentRaidElapsedSeconds => _currentRaidElapsedSeconds;
        public int CurrentRaidKills => _currentRaidKills;
        public int BiteEventsReceived { get; private set; }
        public int RaiderHitEventsReceived { get; private set; }
        public bool IsUsingPersistentGameApp => _usingPersistentGameApp;
        public SectorDefinition ActiveSector => _activeSector;
        public LargeMapWorldRuntime LargeMapRuntime => _largeMapRuntime;
        public WeaponCatalogConfig WeaponCatalog => _weaponCatalog;
        public CoopRaidConfig CoopRaidConfig => _coopRaidConfig;
        public CoopRaidParticipantSystem ParticipantSystem => _participantSystem;
        public CoopSpectatorState SpectatorState => _spectatorState;
        public DirectionalDamageIndicatorTracker DirectionalDamageTracker => _directionalDamageTracker;
        public bool IsLocalItemUseActive => IsAuthority ? (_survival != null && _survival.IsUsingItem) : _clientLocalIsUsingItem;
        public CoopSpectatorCameraController SpectatorCamera => _spectatorCamera;
        public bool IsSpectating => _spectatorState.IsSpectating;
        public ulong LocalClientId
        {
            get
            {
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned && _cachedNetAuth.NetworkManager != null)
                {
                    return _cachedNetAuth.NetworkManager.LocalClientId;
                }

                return NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening
                    ? NetworkManager.Singleton.LocalClientId
                    : 0UL;
            }
        }
        public PlayerProgressionModifiers ActiveProgressionModifiers => _activeProgressionModifiers;
        public Vector3 HostSquadSpawnPosition { get; private set; }
        public float HostSquadSpawnYawDegrees { get; private set; }
        public bool HasValidHostSquadSpawn { get; private set; }
        public bool HasAppliedClientRaidInit { get; private set; }
        public bool ClientOutcomeRecorded => _clientOutcomeRecorded;
        public bool HasRecordedClientOutcome => _clientOutcomeRecorded;
        public bool IsHostActiveInWorld =>
            IsAuthority &&
            _session != null &&
            _session.Phase == GameLoopPhase.InRaid &&
            !_spectatorState.IsSpectating &&
            !_hostPendingFinishRecorded;
        public bool IsAnySquadMemberExtractingLoud
        {
            get
            {
                if (IsAuthority)
                {
                    if (_extraction != null &&
                        _extraction.IsExtracting &&
                        _extraction.ActiveZone != null &&
                        _extraction.ActiveZone.ZoneType == ExtractionZoneType.LoudEarly)
                    {
                        return true;
                    }

                    if (_participantSystem != null)
                    {
                        IReadOnlyList<CoopRaidParticipantState> participants = _participantSystem.Participants;
                        for (int i = 0; i < participants.Count; i++)
                        {
                            CoopRaidParticipantState p = participants[i];
                            if (p != null &&
                                !p.IsDisconnected &&
                                p.LifeState == PlayerLifeState.Alive &&
                                p.ExtractionState != null &&
                                p.ExtractionState.IsExtracting &&
                                p.ExtractionState.ActiveZone != null &&
                                p.ExtractionState.ActiveZone.ZoneType == ExtractionZoneType.LoudEarly)
                            {
                                return true;
                            }
                        }
                    }

                    return false;
                }

                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    if (_cachedNetAuth.ExtractionIsLoud.Value)
                    {
                        return true;
                    }

                    if (_cachedNetAuth.TryGetLocalParticipantSnapshot(out CoopParticipantSnapshotNetData snap) &&
                        snap.Extracting == 2)
                    {
                        return true;
                    }

                    CoopParticipantSnapshotNetData s0 = _cachedNetAuth.ParticipantSnapshot0.Value;
                    if (s0.Occupied && s0.Extracting == 2) return true;
                    CoopParticipantSnapshotNetData s1 = _cachedNetAuth.ParticipantSnapshot1.Value;
                    if (s1.Occupied && s1.Extracting == 2) return true;
                    CoopParticipantSnapshotNetData s2 = _cachedNetAuth.ParticipantSnapshot2.Value;
                    if (s2.Occupied && s2.Extracting == 2) return true;
                    CoopParticipantSnapshotNetData s3 = _cachedNetAuth.ParticipantSnapshot3.Value;
                    if (s3.Occupied && s3.Extracting == 2) return true;
                }

                return false;
            }
        }
        public float ResolveParticipantEnemySightMultiplier(ulong clientId, bool isNight)
        {
            AtmosphereConfig atmCfg = _atmosphere != null ? _atmosphere.Config : AtmosphereConfig.Default();
            if (_participantSystem != null && _participantSystem.TryGetParticipant(clientId, out CoopRaidParticipantState p))
            {
                float nightMul = p.ProgressionModifiers != null ? p.ProgressionModifiers.NightEnemySightMultiplier : 1.0f;
                return AtmosphereAndFlashlightState.ComputeEnemySightRangeMultiplier(atmCfg, isNight, p.IsFlashlightOn, nightMul);
            }

            bool fallbackLight = _atmosphere != null && _atmosphere.IsFlashlightOn;
            float fallbackNightMul = _activeProgressionModifiers != null ? _activeProgressionModifiers.NightEnemySightMultiplier : 1.0f;
            return AtmosphereAndFlashlightState.ComputeEnemySightRangeMultiplier(atmCfg, isNight, fallbackLight, fallbackNightMul);
        }
        public bool TryGetLocalClientInfectionSnapshot(out bool isInfected, out float infectionSeconds, out float effectiveMaxHp)
        {
            isInfected = false;
            infectionSeconds = 0f;
            effectiveMaxHp = _combatBridge != null && _combatBridge.CombatState != null ? _combatBridge.CombatState.EffectiveMaxHp : 100f;

            if (IsAuthority)
            {
                if (_infection != null)
                {
                    isInfected = _infection.IsInfected;
                    infectionSeconds = (float)_infection.RemainingSeconds;
                }

                return true;
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned &&
                _cachedNetAuth.TryGetLocalParticipantSnapshot(out CoopParticipantSnapshotNetData snap))
            {
                isInfected = snap.Infected != 0;
                infectionSeconds = Math.Max(0f, snap.InfectionSeconds);
                if (snap.MaxHealth > 0.01f)
                {
                    effectiveMaxHp = snap.MaxHealth;
                }

                return true;
            }

            return false;
        }
        public bool TryGetActiveClientItemUseState(
            out string itemId,
            out float durationSeconds,
            out float progress01,
            out float remainingSeconds)
        {
            itemId = string.Empty;
            durationSeconds = 0f;
            progress01 = 0f;
            remainingSeconds = 0f;

            if (IsAuthority)
            {
                if (_survival != null && _survival.IsUsingItem)
                {
                    itemId = _survival.UsingItemId ?? string.Empty;
                    durationSeconds = _survival.UseDurationSeconds;
                    progress01 = _survival.UseProgress01;
                    remainingSeconds = _survival.UseRemainingSeconds;
                    return true;
                }

                return false;
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned &&
                _cachedNetAuth.TryGetLocalParticipantSnapshot(out CoopParticipantSnapshotNetData snap) &&
                snap.IsUsingItem)
            {
                itemId = snap.UsingItemId ?? string.Empty;
                progress01 = Mathf.Clamp01(snap.ItemUseProgress01);
                remainingSeconds = Mathf.Max(0f, snap.ItemUseRemainingSeconds);
                float derivedDur = remainingSeconds > 0.001f && progress01 < 0.99f
                    ? remainingSeconds / Math.Max(0.01f, 1f - progress01)
                    : 0f;
                if (derivedDur <= 0.01f && _session != null && _session.Config != null &&
                    !string.IsNullOrWhiteSpace(itemId) && _session.Config.TryGetItem(itemId, out ItemDefinition def))
                {
                    derivedDur = def.UseDurationSeconds * (_activeProgressionModifiers != null ? _activeProgressionModifiers.ItemUseDurationMultiplier : 1.0f);
                }

                durationSeconds = Math.Max(remainingSeconds, derivedDur);
                return true;
            }

            return false;
        }
        public RaidContractTracker ContractTracker => _contractTracker;
        public ContractCatalogConfig ContractCatalog =>
            ZseGameApp.Instance != null ? ZseGameApp.Instance.ContractCatalog : ContractCatalogConfig.Default();

        public int AllocateNextDynamicDropId() => _nextDynamicDropId++;

        public void NotifyDynamicDropSpawnedOnHost()
        {
            if (!IsAuthority)
            {
                return;
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                _cachedNetAuth.PushEnemyAndLootSnapshot();
            }
        }

        public event Action<float, EnemyArchetype> PlayerBitten;
        public event Action<string, int, bool> OnOutpostChestOpened;
        public event Action<RaiderRole, bool> OnRaiderKilled;

        public void RegisterDynamicRaider(RaiderEnemyController raider)
        {
            if (raider == null)
            {
                return;
            }

            if (!_raiders.Contains(raider))
            {
                _raiders.Add(raider);
                _cachedNetAuth?.InvalidateSceneEnemyLookups();
            }
        }

        public void UnregisterDynamicRaider(RaiderEnemyController raider)
        {
            if (raider == null)
            {
                return;
            }

            if (_raiders.Remove(raider))
            {
                _cachedNetAuth?.InvalidateSceneEnemyLookups();
            }
        }

        public void NotifyOutpostChestOpenedOnHost(string buildingId, int itemStackCount, bool isNight)
        {
            if (!IsAuthority)
            {
                return;
            }

            OnOutpostChestOpened?.Invoke(buildingId ?? string.Empty, Math.Max(0, itemStackCount), isNight);
            string sectorId = ResolveActiveSectorId();
            int riskLevel = ResolveActiveSectorRiskLevel();
            if (_contractTracker != null && _contractTracker.RecordOutpostChestOpened(sectorId, riskLevel, isNight) > 0)
            {
                _contractTrackerDirty = true;
            }
            BroadcastOrSkipSquadContractEvent(
                CoopSquadContractEventNetData.KindOutpostChestOpened,
                0,
                sectorId,
                riskLevel,
                string.Empty,
                isNight);
            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                _cachedNetAuth.PushRaiderOutpostStateAsHost();
                _cachedNetAuth.PushEnemyAndLootSnapshot();
            }
        }

        public void NotifyRaiderKilledEventOnHost(RaiderRole role, bool isLeader)
        {
            if (!IsAuthority)
            {
                return;
            }

            OnRaiderKilled?.Invoke(role, isLeader);
        }

        public void NotifyTripwireStateChangedOnHost()
        {
            if (!IsAuthority)
            {
                return;
            }

            if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
            {
                _cachedNetAuth.PushRaiderOutpostStateAsHost();
            }
        }

        public bool IsAuthority
        {
            get
            {
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    return _cachedNetAuth.IsServer;
                }

                NetworkManager nm = NetworkManager.Singleton;
                return nm == null || !nm.IsListening || nm.IsServer;
            }
        }

        public void BindClientTestDependencies(
            RaidAuthorityNetworkState netAuth,
            ThirdPersonCapsuleController localController,
            PlayerCombatBridge combatBridge,
            RaidHudController raidHud,
            GameObject raidCameraRig,
            HubOverlayController hubOverlay = null)
        {
            _cachedNetAuth = netAuth;
            if (localController != null)
            {
                _playerController = localController;
                EnsureItemUseCancelSubscription();
            }
            if (combatBridge != null)
            {
                _combatBridge = combatBridge;
                _combatBridge.BindNetworkAuthority(netAuth);
            }
            if (raidHud != null)
            {
                if (_raidHud != null && _raidHud != raidHud)
                {
                    _raidHud.ContractTrackerToggled -= HandleContractTrackerToggled;
                }
                _raidHud = raidHud;
                _raidHud.ContractTrackerToggled -= HandleContractTrackerToggled;
                _raidHud.ContractTrackerToggled += HandleContractTrackerToggled;
            }
            if (raidCameraRig != null) _raidCameraRig = raidCameraRig;
            if (hubOverlay != null)
            {
                if (_hubOverlay != null && _hubOverlay != hubOverlay)
                {
                    _hubOverlay.ReturnToHubRequested -= HandleReturnToHubRequested;
                    _hubOverlay.SpectateSquadRequested -= HandleClientSpectateSquadRequested;
                }
                _hubOverlay = hubOverlay;
                _hubOverlay.ReturnToHubRequested -= HandleReturnToHubRequested;
                _hubOverlay.ReturnToHubRequested += HandleReturnToHubRequested;
                _hubOverlay.SpectateSquadRequested -= HandleClientSpectateSquadRequested;
                _hubOverlay.SpectateSquadRequested += HandleClientSpectateSquadRequested;
            }
        }

        public void ForceClientHudSyncTick()
        {
            if (!IsAuthority)
            {
                RefreshClientHudFromNetworkState();
            }
        }

        private void Awake()
        {
            ItemsAndLoadoutsConfig config = JsonConfigLoader.LoadItemsAndLoadouts(_itemsAndLoadoutsJson);
            CrewAndSkillsConfig crewAndSkillsCfg = JsonConfigLoader.LoadCrewAndSkills(_crewAndSkillsConfigJson);
            _weaponCatalog = JsonConfigLoader.LoadWeaponCatalog(_weaponsConfigJson);
            _session = new HubRaidSession(config, crewAndSkillsCfg, _weaponCatalog);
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
            _coopRaidConfig = JsonConfigLoader.LoadCoopRaidConfig(_coopRaidConfigJson);
            _zombieAudioConfig = JsonConfigLoader.LoadZombieAudio(_zombieAudioConfigJson);
            if (_proceduralAudio != null)
            {
                _proceduralAudio.SetZombieAudioConfig(_zombieAudioConfig);
                _lastConfiguredAudio = _proceduralAudio;
            }
            _participantSystem = new CoopRaidParticipantSystem(_coopRaidConfig, survivalCfg, infectionCfg, config);
            _noiseBus = new NoiseEventBus();
            _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
            DeduplicateSceneNetworkManagerIfPersistentCoopActive();
            // BUG-061 / BUG-063: Populate scene enemy & loot caches in Awake so NGO OnNetworkSpawn()
            // (which can fire before Start() on Co-op clients) never freezes empty lookup tables.
            RefreshSceneCaches();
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
            EnsureLootContainerOverlay();
            if (_optionsModal == null) _optionsModal = FindAnyObjectByType<OptionsModalController>();
            if (_playerController == null) _playerController = FindAnyObjectByType<ThirdPersonCapsuleController>();
            if (_combatBridge == null) _combatBridge = FindAnyObjectByType<PlayerCombatBridge>();
            if (_atmosphereController == null) _atmosphereController = FindAnyObjectByType<SuburbAtmosphereController>();
            if (_ambientAndFoleyController == null) _ambientAndFoleyController = FindAnyObjectByType<ZseAmbientAndFoleyController>();
            if (_proceduralAudio == null) _proceduralAudio = FindAnyObjectByType<ZseProceduralAudio>();
            EnsureItemUseCancelSubscription();
            if (_proceduralAudio != null && _proceduralAudio != _lastConfiguredAudio)
            {
                _proceduralAudio.SetZombieAudioConfig(_zombieAudioConfig ?? JsonConfigLoader.LoadZombieAudio(_zombieAudioConfigJson));
                _lastConfiguredAudio = _proceduralAudio;
            }
            if (_atmosphereController != null && _atmosphere != null)
            {
                _atmosphereController.BindState(_atmosphere, this);
            }

            if (_hubOverlay != null)
            {
                _hubOverlay.ReturnToHubRequested += HandleReturnToHubRequested;
                _hubOverlay.SpectateSquadRequested += HandleClientSpectateSquadRequested;
            }

            if (_raidHud != null)
            {
                _raidHud.UseAntidoteRequested += HandleUseAntidoteRequested;
                _raidHud.SpectatorShowSummaryRequested += HandleSpectatorShowSummaryRequested;
                _raidHud.SpectatorLeaveRequested += HandleSpectatorLeaveRequested;
                _raidHud.SpectatorHostEmergencyAbortRequested += OnSpectatorHostEmergencyAbortEvent;
                // Issue #39: Clickable prev/next buttons in the spectator card
                _raidHud.SpectatorCycleTargetRequested += HandleSpectatorCycleTargetRequested;
                _raidHud.ContractTrackerToggled += HandleContractTrackerToggled;
            }

            _spectatorCamera = GetComponent<CoopSpectatorCameraController>();
            if (_spectatorCamera == null)
            {
                _spectatorCamera = gameObject.AddComponent<CoopSpectatorCameraController>();
            }
            _spectatorCamera.CycleTargetRequested += HandleSpectatorCycleTargetRequested;
            _spectatorCamera.PointerOverInteractiveUiProbe = IsPointerOverInteractiveRaidHud;
            _spectatorCamera.IsExternalModalOpenProbe = () => IsAnyRaidModalOpen;

            if (_inventoryOverlay != null)
            {
                _inventoryOverlay.CloseRequested += HandleInventoryCloseRequested;
                _inventoryOverlay.UseItemRequested += HandleInventoryUseItemRequested;
                _inventoryOverlay.EquipWeaponRequested += HandleInventoryEquipWeaponRequested;
                _inventoryOverlay.EquipWeaponToSlotRequested += HandleInventoryEquipWeaponToSlotRequested;
                _inventoryOverlay.UnequipWeaponSlotRequested += HandleInventoryUnequipWeaponSlotRequested;
                _inventoryOverlay.SwapWeaponSlotsRequested += HandleInventorySwapWeaponSlotsRequested;
                _inventoryOverlay.DropEquippedWeaponSlotRequested += HandleInventoryDropEquippedWeaponSlotRequested;
                _inventoryOverlay.TransferItemRequested += HandleInventoryTransferItemRequested;
                _inventoryOverlay.SplitItemRequested += HandleInventorySplitItemRequested;
                _inventoryOverlay.DropItemRequested += HandleInventoryDropItemRequested;
                _inventoryOverlay.AttachModRequested += HandleInventoryAttachModRequested;
                _inventoryOverlay.DetachModRequested += HandleInventoryDetachModRequested;
                _inventoryOverlay.UiClickFeedbackRequested += HandleUiClickFeedback;
                _inventoryOverlay.UiConfirmFeedbackRequested += HandleUiConfirmFeedback;
                _inventoryOverlay.UiErrorFeedbackRequested += HandleUiErrorFeedback;
            }

            if (_optionsModal != null)
            {
                _optionsModal.DisplayModeSelected += HandleRaidOptionsDisplayModeSelected;
                _optionsModal.SettingsChanged += HandleRaidOptionsSettingsChanged;
                _optionsModal.QuitGameRequested += HandleRaidOptionsQuitGameRequested;
                _optionsModal.Closed += HandleRaidOptionsClosed;
                _optionsModal.UiClickFeedbackRequested += HandleUiClickFeedback;
                _optionsModal.UiConfirmFeedbackRequested += HandleUiConfirmFeedback;
                _optionsModal.UiErrorFeedbackRequested += HandleUiErrorFeedback;
            }

            if (_atmosphere != null && _raidHud != null)
            {
                _raidHud.SetAtmosphereStatus(_atmosphere.IsNight, _atmosphere.IsFlashlightOn, _atmosphere.BatteryPercent);
            }

            if (_combatBridge != null)
            {
                _combatBridge.BindSharedNoiseBus(_noiseBus);
                _combatBridge.ConfigureWeaponCatalog(_weaponCatalog);
                _combatBridge.AttackResolved += HandleAttackResolved;
                _combatBridge.PlayerDied += HandlePlayerDied;
                _combatBridge.TargetKilled += HandleTargetKilled;
                _combatBridge.WeaponStateChanged += HandleWeaponStateChanged;
                // Issue #37: Host's own shots/swings resolve Co-op friendly fire through this coordinator.
                _combatBridge.BindFriendlyFireAuthority(this);
            }
        }

        private void Start()
        {
            AlphaBugReportController.EnsurePersistentInstance();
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
                if (_weaponCatalog != null && _session != null)
                {
                    _session.ConfigureWeaponCatalog(_weaponCatalog);
                }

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
                if (_toastRemainingSeconds > 0f)
                {
                    _toastRemainingSeconds = Mathf.Max(0f, _toastRemainingSeconds - Time.deltaTime);
                    if (_toastRemainingSeconds <= 0f)
                    {
                        _toastMessage = string.Empty;
                    }
                }

                // BUG-058 / MS2-02: Keep client's local flashlight battery & spotlight ticking cleanly and sync any
                // state change (night auto-on, battery depletion, ToD toggle) to Host so AI sight & 3P cones stay accurate.
                float clientFlashlightDrainMul = _combatBridge != null ? _combatBridge.ActiveTacticalLightDrainMultiplier : 1.0f;
                _atmosphere?.Tick(Time.deltaTime * clientFlashlightDrainMul);
                SyncClientFlashlightStateToHostIfChanged();
                if (_clientMoveSlowRemainingSeconds > 0f)
                {
                    _clientMoveSlowRemainingSeconds = Mathf.Max(0f, _clientMoveSlowRemainingSeconds - Time.deltaTime);
                    if (_clientMoveSlowRemainingSeconds <= 0f)
                    {
                        _clientMoveSlowMultiplier = 1.0f;
                    }
                }
                _directionalDamageTracker.Tick(Time.deltaTime);
                SyncLocalMovementAndCombatFeelContext();

                TickLootContainerPopup();
                TickLootSearch(Time.deltaTime);
                HandleClientInteractionInput();
                RefreshClientHudFromNetworkState();
                return;
            }

            if (_session != null && _session.Phase == GameLoopPhase.InRaid)
            {
                _currentRaidElapsedSeconds += Time.deltaTime;
                _combatBridge?.SyncElapsedClock(_currentRaidElapsedSeconds);
                _directionalDamageTracker.Tick(Time.deltaTime);
                if (_toastRemainingSeconds > 0f)
                {
                    _toastRemainingSeconds = Mathf.Max(0f, _toastRemainingSeconds - Time.deltaTime);
                    if (_toastRemainingSeconds <= 0f)
                    {
                        _toastMessage = string.Empty;
                    }
                }

                SyncHostParticipantToSystem();
                EvaluateSpectatorLifecycleHost();

                // While Host is in Co-op Spectator mode or Downed in Co-op, pause Host survival & infection timers.
                CoopRaidParticipantState hostStateForPause = _participantSystem != null ? _participantSystem.GetParticipant(LocalClientId) : null;
                bool hostDownedInCoop = _participantSystem != null &&
                                        !_participantSystem.IsSoloSession &&
                                        hostStateForPause != null &&
                                        hostStateForPause.LifeState == PlayerLifeState.Downed;
                if (!_spectatorState.IsSpectating && !hostDownedInCoop)
                {
                    // Tick survival BEFORE infection so an antidote finishing on the exact same tick saves the player.
                    if (TickSurvival(Time.deltaTime))
                    {
                        return;
                    }

                    if (TickInfection(Time.deltaTime))
                    {
                        return;
                    }
                }

                if (TickCoopParticipants(Time.deltaTime))
                {
                    return;
                }

                // BUG-058: Always tick extraction & raid timer even while Host is in Spectator mode
                // so remaining living Co-op Clients can extract (prevents Host-Spectator softlock!).
                if (TickExtractionAndRaidTimer(Time.deltaTime) != RaidTimerUpdateResult.Running)
                {
                    return;
                }

                float flashlightDrainMul = _combatBridge != null ? _combatBridge.ActiveTacticalLightDrainMultiplier : 1.0f;
                _atmosphere?.Tick(Time.deltaTime * flashlightDrainMul);
                if (_largeMapRuntime != null && _playerController != null)
                {
                    if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                    IReadOnlyList<Vector3> squadPos = _cachedNetAuth != null && _cachedNetAuth.IsSpawned
                        ? _cachedNetAuth.GatherActiveSquadPositions(_playerController.transform.position)
                        : null;
                    _largeMapRuntime.TickHost(Time.deltaTime, _playerController.transform.position, this, squadPos);
                }

                TickFixedPoiVisitDetection(Time.deltaTime);
                SyncLocalMovementAndCombatFeelContext();

                TickLootContainerPopup();
                TickLootSearch(Time.deltaTime);

                if (!_spectatorState.IsSpectating)
                {
                    HandleInteractionInput();
                }
                else
                {
                    HandleSpectatorEscapeInput();
                }
                RefreshRaidHud();
            }
        }

        private void OnDisable()
        {
            DetachItemUseCancelSubscription();
            DetachGameSettingsSubscription();
            DetachLootContainerOverlaySubscription();
            if (_hubOverlay != null)
            {
                _hubOverlay.ReturnToHubRequested -= HandleReturnToHubRequested;
                _hubOverlay.SpectateSquadRequested -= HandleClientSpectateSquadRequested;
            }

            if (_raidHud != null)
            {
                _raidHud.UseAntidoteRequested -= HandleUseAntidoteRequested;
                _raidHud.SpectatorShowSummaryRequested -= HandleSpectatorShowSummaryRequested;
                _raidHud.SpectatorLeaveRequested -= HandleSpectatorLeaveRequested;
                _raidHud.SpectatorHostEmergencyAbortRequested -= OnSpectatorHostEmergencyAbortEvent;
                _raidHud.SpectatorCycleTargetRequested -= HandleSpectatorCycleTargetRequested;
                _raidHud.ContractTrackerToggled -= HandleContractTrackerToggled;
            }

            if (_spectatorCamera != null)
            {
                _spectatorCamera.CycleTargetRequested -= HandleSpectatorCycleTargetRequested;
                _spectatorCamera.ExitSpectatorMode();
            }

            if (_inventoryOverlay != null)
            {
                _inventoryOverlay.CloseRequested -= HandleInventoryCloseRequested;
                _inventoryOverlay.UseItemRequested -= HandleInventoryUseItemRequested;
                _inventoryOverlay.EquipWeaponRequested -= HandleInventoryEquipWeaponRequested;
                _inventoryOverlay.EquipWeaponToSlotRequested -= HandleInventoryEquipWeaponToSlotRequested;
                _inventoryOverlay.UnequipWeaponSlotRequested -= HandleInventoryUnequipWeaponSlotRequested;
                _inventoryOverlay.SwapWeaponSlotsRequested -= HandleInventorySwapWeaponSlotsRequested;
                _inventoryOverlay.DropEquippedWeaponSlotRequested -= HandleInventoryDropEquippedWeaponSlotRequested;
                _inventoryOverlay.TransferItemRequested -= HandleInventoryTransferItemRequested;
                _inventoryOverlay.SplitItemRequested -= HandleInventorySplitItemRequested;
                _inventoryOverlay.DropItemRequested -= HandleInventoryDropItemRequested;
                _inventoryOverlay.AttachModRequested -= HandleInventoryAttachModRequested;
                _inventoryOverlay.DetachModRequested -= HandleInventoryDetachModRequested;
                _inventoryOverlay.UiClickFeedbackRequested -= HandleUiClickFeedback;
                _inventoryOverlay.UiConfirmFeedbackRequested -= HandleUiConfirmFeedback;
                _inventoryOverlay.UiErrorFeedbackRequested -= HandleUiErrorFeedback;
            }

            if (_optionsModal != null)
            {
                _optionsModal.DisplayModeSelected -= HandleRaidOptionsDisplayModeSelected;
                _optionsModal.SettingsChanged -= HandleRaidOptionsSettingsChanged;
                _optionsModal.QuitGameRequested -= HandleRaidOptionsQuitGameRequested;
                _optionsModal.Closed -= HandleRaidOptionsClosed;
                _optionsModal.UiClickFeedbackRequested -= HandleUiClickFeedback;
                _optionsModal.UiConfirmFeedbackRequested -= HandleUiConfirmFeedback;
                _optionsModal.UiErrorFeedbackRequested -= HandleUiErrorFeedback;
            }

            if (_combatBridge != null)
            {
                _combatBridge.AttackResolved -= HandleAttackResolved;
                _combatBridge.PlayerDied -= HandlePlayerDied;
                _combatBridge.TargetKilled -= HandleTargetKilled;
                _combatBridge.WeaponStateChanged -= HandleWeaponStateChanged;
                _combatBridge.BindFriendlyFireAuthority(null);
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
            _clientLocalIsUsingItem = false;
            _clientOutcomeCameraPoseApplied = false;
            _clientMoveSlowRemainingSeconds = 0f;
            _clientMoveSlowMultiplier = 1.0f;
            _itemUseTickBuffer.Clear();
            _completedItemUseFeedbackBuffer.Clear();
            _clientSpreadBloomByClientId.Clear();
            _pendingRemoteContractEvents.Clear();
            _directionalDamageTracker.Clear();
            _noiseBus.Clear();
            _activeProgressionModifiers = _session != null
                ? _session.ComputeProgressionModifiers()
                : PlayerProgressionModifiers.Identity;
            _infection?.ResetForRaid();
            _infection?.ApplyProgressionModifiers(_activeProgressionModifiers);
            _survival?.ResetForRaid();
            _survival?.ApplyProgressionModifiers(_activeProgressionModifiers);
            SetInventoryOverlayOpen(false);
            SetOptionsModalOpen(false);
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
                _atmosphere.ApplyProgressionModifiers(_activeProgressionModifiers);
                if (timeOfDay == RaidTimeOfDayPreset.QuarantineNight && _atmosphere.HasBattery)
                {
                    _atmosphere.SetFlashlight(true);
                }

                _atmosphereController?.ApplyPresetImmediate(_atmosphere.TimeOfDay);
            }

            ResetPlayerToSpawn();
            if (_largeMapRuntime != null)
            {
                _largeMapRuntime.ClearLivingWorldEntitiesForReset(this);
            }
            else
            {
                RespawnBuildingEnemyZones();
            }

            RefreshSceneCaches();
            ResetArenaEntities();
            if (_largeMapRuntime != null)
            {
                Vector3 spawnPos = _playerController != null ? _playerController.transform.position : _raidSpawnPosition;
                _largeMapRuntime.InitializeForNewRaid(spawnPos);
                _largeMapRuntime.ApplyLivingWorldRoamingToRaiders(_raiders);
                _largeMapRuntime.ConfigureStaticSceneZombiesForLivingWorld(_zombies);
                _largeMapRuntime.SpawnSeededWorldLoot(this, _largeMapRuntime.ActiveWorldLootSeed);
            }

            if (_atmosphere != null && _raidHud != null)
            {
                _raidHud.SetAtmosphereStatus(_atmosphere.IsNight, _atmosphere.IsFlashlightOn, _atmosphere.BatteryPercent);
            }

            if (_combatBridge != null && _session != null)
            {
                _combatBridge.BindSharedNoiseBus(_noiseBus);
                string activeAmmoId = _session.CurrentRaid != null && !string.IsNullOrWhiteSpace(_session.CurrentRaid.AmmoItemId)
                    ? _session.CurrentRaid.AmmoItemId
                    : _session.Config.AmmoItemId;
                WeaponCatalogConfig catalog = _weaponCatalog ?? _session.WeaponCatalog;
                _combatBridge.InitializeForRaid(_session.CurrentRaid, activeAmmoId, _activeProgressionModifiers, catalog);
            }

            SyncTacticalLightToAtmosphere();
            InitializeCoopParticipantSystemForRaid();
            InitializeContractTrackerForRaid();

            if (_survival != null && _session != null)
            {
                SurvivalTickResult initSurv = _survival.Tick(0.0, _session, _combatBridge != null ? _combatBridge.CombatState : null, _infection);
                _playerController?.SetMoveSpeedMultiplier(initSurv.MoveSpeedMultiplier);
            }

            SyncSceneState();
        }

        public bool RequestAddRaidLoot(
            string itemId,
            int quantity,
            bool preferSecureContainer = false,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            if (!IsAuthority || _session == null)
            {
                return false;
            }

            string activeAmmoId = GetActiveRaidAmmoItemId();
            bool affectsActiveAmmo = _combatBridge != null &&
                                     _session.CurrentRaid != null &&
                                     string.Equals(itemId, activeAmmoId, StringComparison.Ordinal);
            if (affectsActiveAmmo)
            {
                // Issue #52: Reconcile spent rounds before adding loot so BackpackGrid never duplicates them.
                _combatBridge.SyncRemainingAmmoToLoadout(_session.CurrentRaid, activeAmmoId);
            }

            WeaponAttachmentFlags effectiveAttachments = SanitizeDropAttachments(itemId, attachments);
            int bpBefore = affectsActiveAmmo ? _session.CurrentRaid.BackpackGrid.GetCount(activeAmmoId) : 0;
            bool added = _session.TryAddRaidLoot(itemId, quantity, preferSecureContainer, effectiveAttachments);
            if (added && affectsActiveAmmo)
            {
                int bpAfter = _session.CurrentRaid.BackpackGrid.GetCount(activeAmmoId);
                if (bpAfter > bpBefore)
                {
                    _combatBridge.SyncReserveAmmoFromLoadout(_session.CurrentRaid, activeAmmoId);
                }
            }

            if (added && _survival != null && _session.CurrentRaid != null)
            {
                _survival.UpdateCarryWeight(_session.CurrentRaid.ComputeTotalCarriedWeightKg(_session.Config, _weaponCatalog ?? _session.WeaponCatalog));
            }

            RefreshRaidHud();
            return added;
        }

        internal WeaponAttachmentFlags SanitizeDropAttachments(string itemId, WeaponAttachmentFlags attachments)
        {
            if (attachments == WeaponAttachmentFlags.None || string.IsNullOrWhiteSpace(itemId))
            {
                return WeaponAttachmentFlags.None;
            }

            string normalized = itemId.Trim();
            ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            if (!iCfg.TryGetItem(normalized, out ItemDefinition def) || def.Category != ItemCategory.Firearm)
            {
                return WeaponAttachmentFlags.None;
            }

            WeaponCatalogConfig wCfg = _weaponCatalog ?? (_session != null ? _session.WeaponCatalog : WeaponCatalogConfig.Default());
            WeaponAttachmentFlags supportedMask = wCfg.TryGetWeapon(normalized, out WeaponDefinition wDef)
                ? wDef.SupportedAttachments
                : WeaponAttachmentFlags.AllAttachmentsMask;
            return attachments & supportedMask & WeaponAttachmentFlags.AllAttachmentsMask;
        }

        public void RegisterDynamicLootContainer(LootContainerInteractable container)
        {
            if (container != null && !_dynamicLootContainers.Contains(container))
            {
                _dynamicLootContainers.Add(container);
            }
        }

        public void UnregisterDynamicLootContainer(LootContainerInteractable container)
        {
            if (container != null)
            {
                _dynamicLootContainers.Remove(container);
            }
        }

        public void NotifyDynamicDropPickedUp(LootContainerInteractable container)
        {
            UnregisterDynamicLootContainer(container);
            if (_lastPromptContainer == container)
            {
                _lastPromptContainer = null;
                _cachedContainerPrompt = string.Empty;
            }

            if (IsAuthority)
            {
                if (_cachedNetAuth == null) _cachedNetAuth = GetComponent<RaidAuthorityNetworkState>();
                if (_cachedNetAuth != null && _cachedNetAuth.IsSpawned)
                {
                    _cachedNetAuth.PushEnemyAndLootSnapshot();
                }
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

        private string GetActiveRaidAmmoItemId()
        {
            if (_combatBridge != null && _combatBridge.CombatState != null &&
                !string.IsNullOrWhiteSpace(_combatBridge.CombatState.ActiveAmmoItemId))
            {
                return _combatBridge.CombatState.ActiveAmmoItemId;
            }

            if (_session != null && _session.CurrentRaid != null &&
                !string.IsNullOrWhiteSpace(_session.CurrentRaid.AmmoItemId))
            {
                return _session.CurrentRaid.AmmoItemId;
            }

            return _session != null ? _session.Config.AmmoItemId : "ammo_9mm";
        }

        private void HandleUiClickFeedback()
        {
            _proceduralAudio?.PlayUiClick();
        }

        private void HandleUiConfirmFeedback()
        {
            _proceduralAudio?.PlayUiConfirm();
        }

        private void HandleUiErrorFeedback()
        {
            _proceduralAudio?.PlayUiError();
        }

        private void SyncTacticalLightToAtmosphere()
        {
            if (_atmosphereController == null)
            {
                return;
            }

            _atmosphereController.ClearManualTacticalLightOverride();
            bool upgraded = _combatBridge != null && _combatBridge.IsTacticalLightEquippedAndActive;
            float modRangeMul = upgraded ? _combatBridge.ActiveTacticalLightRangeMultiplier : 1.0f;
            _atmosphereController.SetTacticalLightUpgrade(upgraded, modRangeMul, upgraded ? 1.30f : 1.0f);
            _atmosphereController.ClearManualTacticalLightOverride();
        }

    }
}
