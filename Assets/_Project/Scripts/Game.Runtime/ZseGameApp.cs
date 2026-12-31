using System;
using System.Globalization;
using Unity.Netcode;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Persistent DontDestroyOnLoad session carrier bridging Hub_Bunker.unity and Raid scenes (e.g. Map01_Lindenstrasse.unity).
    /// Owns ProfileSaveStore, ProfileCatalogState, HubRaidSession, SectorCatalogConfig, loadout & time-of-day selection,
    /// and auto-saves deterministically on every profile/loadout/treatment/raid transition.
    /// Host-authority compatible with NGO without touching NetcodeConfig.asset auto-bootstrap.
    /// </summary>
    [AutoStaticsCleanup]
    public sealed partial class ZseGameApp : MonoBehaviour
    {
        public const string DefaultHubSceneName = "Hub_Bunker";

        [SerializeField] private TextAsset _itemsAndLoadoutsJson;
        [SerializeField] private TextAsset _infectionConfigJson;
        [SerializeField] private TextAsset _sectorCatalogJson;
        [SerializeField] private TextAsset _tradersConfigJson;
        [SerializeField] private TextAsset _contractsConfigJson;
        [SerializeField] private TextAsset _bunkerAndCraftingConfigJson;
        [SerializeField] private TextAsset _crewAndSkillsConfigJson;
        [SerializeField] private TextAsset _weaponsConfigJson;
        [SerializeField] private TextAsset _coopRaidConfigJson;
        [SerializeField] private string _hubSceneName = DefaultHubSceneName;
        [SerializeField] private string _customSaveRootOverride = string.Empty;
        [SerializeField] private string _customSettingsRootOverride = string.Empty;

        public static ZseGameApp Instance { get; private set; }

        private bool _initialized;
        private ProfileSaveStore _saveStore;
        private GameSettingsStore _settingsStore;
        private GameSettingsState _gameSettings;
        private DisplayApplyOutcome _lastAppliedDisplay;
        private ProfileCatalogState _catalog;
        private ItemsAndLoadoutsConfig _itemsConfig;
        private InfectionConfig _infectionConfig;
        private SectorCatalogConfig _sectorCatalog;
        private TraderCatalogConfig _traderCatalog;
        private ContractCatalogConfig _contractCatalog;
        private BunkerAndCraftingConfig _bunkerConfig;
        private CrewAndSkillsConfig _crewAndSkillsConfig;
        private WeaponCatalogConfig _weaponCatalog;
        private CoopRaidConfig _coopRaidConfig;
        private HubRaidSession _session;
        private LoadoutSelection _selectedLoadout;
        private string _selectedSectorId = ProfileSaveRecord.DefaultSectorId;
        private RaidTimeOfDayPreset _selectedTimeOfDay = RaidTimeOfDayPreset.LateAutumnDay;
        private SteamRuntimeManager _steamRuntime;
        private CoopSessionController _coopSession;
        private HubMusicController _hubMusicController;
        private AudioMixer _masterMixer;

        public ProfileSaveStore SaveStore => _saveStore;
        public GameSettingsStore SettingsStore => _settingsStore;
        public GameSettingsState GameSettings => _gameSettings ?? (_gameSettings = GameSettingsState.CreateDefault());
        public DisplayApplyOutcome LastAppliedDisplay => _lastAppliedDisplay;
        public SteamRuntimeManager SteamRuntime => EnsureSteamRuntime();
        public SteamRuntimeManager SteamRuntimeOrNull => _steamRuntime;
        public CoopSessionController CoopSession => EnsureCoopSession();
        public CoopSessionController CoopSessionOrNull => _coopSession;
        public HubMusicController HubMusicController => EnsureHubMusicController();
        public HubMusicController HubMusicControllerOrNull => _hubMusicController;
        public AudioMixer MasterMixer => EnsureMasterMixer();
        public CoopRaidConfig CoopRaidConfig => _coopRaidConfig ?? (_coopRaidConfig = JsonConfigLoader.LoadCoopRaidConfig(_coopRaidConfigJson));
        public bool CanEditLocalHubProfile => _session != null && _session.Phase != GameLoopPhase.InRaid;
        public ProfileCatalogState Catalog => _catalog;
        public ProfileSaveRecord ActiveProfile => _catalog != null ? _catalog.ActiveProfile : null;
        public ItemsAndLoadoutsConfig ItemsConfig => _itemsConfig;
        public InfectionConfig InfectionConfig => _infectionConfig;
        public SectorCatalogConfig SectorCatalog => _sectorCatalog;
        public TraderCatalogConfig TraderCatalog => _traderCatalog;
        public ContractCatalogConfig ContractCatalog =>
            _contractCatalog ?? (_contractCatalog = LoadContractCatalogOrFallback());
        public BunkerAndCraftingConfig BunkerConfig => _bunkerConfig;
        public CrewAndSkillsConfig CrewAndSkillsConfig => _crewAndSkillsConfig;
        public WeaponCatalogConfig WeaponCatalog => _weaponCatalog;
        public HubRaidSession Session => _session;
        public PlayerProgressionModifiers CurrentProgressionModifiers =>
            _session != null ? _session.ComputeProgressionModifiers() : PlayerProgressionModifiers.Identity;
        public LoadoutSelection SelectedLoadout => _selectedLoadout;
        public string SelectedSectorId => _selectedSectorId;
        public RaidTimeOfDayPreset SelectedTimeOfDay => _selectedTimeOfDay;
        public string HubSceneName => string.IsNullOrWhiteSpace(_hubSceneName) ? DefaultHubSceneName : _hubSceneName.Trim();
        public int HubTreatmentCostCredits
        {
            get
            {
                int fallback = _infectionConfig != null ? _infectionConfig.HubTreatmentCostCredits : 200;
                int medbayLevel = _session != null && _session.Profile != null
                    ? _session.Profile.BunkerMedbayLevel
                    : (ActiveProfile != null ? ActiveProfile.BunkerMedbayLevel : 1);
                PlayerProgressionModifiers mods = CurrentProgressionModifiers;
                return _bunkerConfig != null
                    ? _bunkerConfig.GetHubTreatmentCostCredits(medbayLevel, fallback, mods)
                    : mods.ApplyHubTreatmentDiscount(fallback);
            }
        }

        public bool HasPendingSceneRaid { get; private set; }
        public bool StartInHubOnNextLoad { get; private set; }
        public string LastSaveStatusMessage { get; private set; } = "BEREIT";

        public event Action StateChanged;
        public event Action<GameSettingsState> SettingsChanged;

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
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            if (transform.parent != null)
            {
                transform.SetParent(null, worldPositionStays: true);
            }

            DontDestroyOnLoad(gameObject);
            InitializeIfNeeded();
        }

        private void Start()
        {
            if (_initialized && _gameSettings != null)
            {
                // Guard against Unity resetting AudioMixer exposed parameters to default snapshot on Awake.
                AudioSettingsApplier.Apply(_gameSettings, Application.isFocused, EnsureMasterMixer());
            }
        }

        private void OnDestroy()
        {
            if (_hubMusicController != null)
            {
                _hubMusicController.UnbindGameApp();
                _hubMusicController = null;
            }

            _masterMixer = null;

            if (Instance == this)
            {
                Instance = null;
            }
        }

        private AudioMixer EnsureMasterMixer()
        {
            if (_masterMixer == null)
            {
                _masterMixer = Resources.Load<AudioMixer>(AudioMixerRoutingRules.MasterMixerResourcePath);
            }

            return _masterMixer;
        }

        public void InitializeIfNeeded()
        {
            if (_initialized)
            {
                return;
            }

            _itemsConfig = JsonConfigLoader.LoadItemsAndLoadouts(_itemsAndLoadoutsJson);
            _infectionConfig = JsonConfigLoader.LoadInfection(_infectionConfigJson);
            _sectorCatalog = JsonConfigLoader.LoadSectorCatalog(_sectorCatalogJson);
            _traderCatalog = JsonConfigLoader.LoadTraderCatalog(_tradersConfigJson);
            _contractCatalog = LoadContractCatalogOrFallback();
            _bunkerConfig = JsonConfigLoader.LoadBunkerAndCrafting(_bunkerAndCraftingConfigJson);
            _crewAndSkillsConfig = JsonConfigLoader.LoadCrewAndSkills(_crewAndSkillsConfigJson);
            _coopRaidConfig = JsonConfigLoader.LoadCoopRaidConfig(_coopRaidConfigJson);

            _saveStore = string.IsNullOrWhiteSpace(_customSaveRootOverride)
                ? new ProfileSaveStore()
                : new ProfileSaveStore(_customSaveRootOverride);

            _settingsStore = string.IsNullOrWhiteSpace(_customSettingsRootOverride)
                ? new GameSettingsStore()
                : new GameSettingsStore(_customSettingsRootOverride);
            _gameSettings = _settingsStore.Load();
            _lastAppliedDisplay = DisplaySettingsApplier.Apply(_gameSettings);
            AudioSettingsApplier.Apply(_gameSettings, Application.isFocused, EnsureMasterMixer());

            ReloadCatalogFromDisk();
            _initialized = true;
            EnsureSteamRuntime();
            EnsureCoopSession();
            EnsureHubMusicController();
            AlphaBugReportController.EnsurePersistentInstance();
        }

        public SteamRuntimeManager EnsureSteamRuntime()
        {
            if (_steamRuntime == null)
            {
                _steamRuntime = GetComponent<SteamRuntimeManager>();
                if (_steamRuntime == null)
                {
                    _steamRuntime = gameObject.AddComponent<SteamRuntimeManager>();
                }

                _steamRuntime.InitializeIfNeeded(CoopRaidConfig);
            }

            return _steamRuntime;
        }

        public CoopSessionController EnsureCoopSession()
        {
            if (_coopSession == null)
            {
                EnsureSteamRuntime();
                _coopSession = GetComponent<CoopSessionController>();
                if (_coopSession == null)
                {
                    _coopSession = gameObject.AddComponent<CoopSessionController>();
                }

                _coopSession.BindGameApp(this);
            }

            return _coopSession;
        }

        public HubMusicController EnsureHubMusicController()
        {
            if (_hubMusicController == null)
            {
                _hubMusicController = GetComponent<HubMusicController>();
                if (_hubMusicController == null)
                {
                    _hubMusicController = gameObject.AddComponent<HubMusicController>();
                }

                _hubMusicController.BindGameApp(this);
            }

            return _hubMusicController;
        }

        /// <summary>
        /// Redirects persistence to a custom directory (primarily for isolated PlayMode tests)
        /// and optionally reloads the catalog from that directory.
        /// </summary>
        public void ConfigureIsolatedSaveStore(string rootDirectoryPath, bool reloadCatalog = true)
        {
            InitializeIfNeeded();
            _customSaveRootOverride = rootDirectoryPath ?? string.Empty;
            _saveStore = string.IsNullOrWhiteSpace(_customSaveRootOverride)
                ? new ProfileSaveStore()
                : new ProfileSaveStore(_customSaveRootOverride);

            if (!string.IsNullOrWhiteSpace(_customSaveRootOverride) && string.IsNullOrWhiteSpace(_customSettingsRootOverride))
            {
                _settingsStore = new GameSettingsStore(System.IO.Path.Combine(_customSaveRootOverride, "_Settings"));
                _gameSettings = _settingsStore.Load();
                _lastAppliedDisplay = DisplaySettingsApplier.Apply(_gameSettings);
                AudioSettingsApplier.Apply(_gameSettings);
                _hubMusicController?.ApplyAudioSettings(_gameSettings);
            }

            HasPendingSceneRaid = false;
            StartInHubOnNextLoad = false;

            if (reloadCatalog)
            {
                ReloadCatalogFromDisk();
            }

            NotifyStateChanged();
        }

        /// <summary>
        /// Redirects profile-independent settings persistence to a custom directory (primarily for isolated tests).
        /// </summary>
        public void ConfigureIsolatedSettingsStore(string settingsRootDirectoryPath, bool reloadSettings = true)
        {
            InitializeIfNeeded();
            _customSettingsRootOverride = settingsRootDirectoryPath ?? string.Empty;
            _settingsStore = string.IsNullOrWhiteSpace(_customSettingsRootOverride)
                ? new GameSettingsStore()
                : new GameSettingsStore(_customSettingsRootOverride);

            if (reloadSettings)
            {
                _gameSettings = _settingsStore.Load();
                _lastAppliedDisplay = DisplaySettingsApplier.Apply(_gameSettings);
                AudioSettingsApplier.Apply(_gameSettings);
            }

            SettingsChanged?.Invoke(_gameSettings);
            NotifyStateChanged();
        }

        public DisplayApplyOutcome SetDisplayMode(GameDisplayMode mode)
        {
            InitializeIfNeeded();
            GameSettingsState next = (_gameSettings != null ? _gameSettings.Clone() : GameSettingsState.CreateDefault());
            next.DisplayMode = mode;
            return ApplyAndSaveGameSettings(next);
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (_initialized && _gameSettings != null)
            {
                AudioSettingsApplier.Apply(_gameSettings, hasFocus, EnsureMasterMixer());
            }
        }

        public void SetAudioSettings(float masterVolume, float effectsVolume, float musicVolume)
        {
            InitializeIfNeeded();
            GameSettingsState next = (_gameSettings != null ? _gameSettings.Clone() : GameSettingsState.CreateDefault());
            if (next.Audio == null) next.Audio = AudioSettingsState.CreateDefault();
            next.Audio.MasterVolume = masterVolume;
            next.Audio.EffectsVolume = effectsVolume;
            next.Audio.AmbientVolume = effectsVolume;
            next.Audio.MusicVolume = musicVolume;
            next.Audio.Muted = false;
            ApplyAndSaveGameSettings(next);
        }

        public DisplayApplyOutcome ResetGameSettingsToDefaults()
        {
            return ApplyAndSaveGameSettings(GameSettingsState.CreateDefault());
        }

        public void SetMouseSensitivity(float mouseSensitivity)
        {
            InitializeIfNeeded();
            GameSettingsState next = (_gameSettings != null ? _gameSettings.Clone() : GameSettingsState.CreateDefault());
            if (next.Controls == null) next.Controls = ControlsSettingsState.CreateDefault();
            next.Controls.MouseSensitivity = mouseSensitivity;
            ApplyAndSaveGameSettings(next);
        }

        public DisplayApplyOutcome ApplyAndSaveGameSettings(GameSettingsState updated)
        {
            InitializeIfNeeded();
            GameSettingsState normalized = updated != null ? updated.Clone() : GameSettingsState.CreateDefault();
            normalized.Normalize();
            _gameSettings = normalized;

            if (_settingsStore == null)
            {
                _settingsStore = string.IsNullOrWhiteSpace(_customSettingsRootOverride)
                    ? new GameSettingsStore()
                    : new GameSettingsStore(_customSettingsRootOverride);
            }

            try
            {
                _settingsStore.Save(_gameSettings);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to persist game settings: {ex.Message}");
            }
            _lastAppliedDisplay = DisplaySettingsApplier.Apply(_gameSettings);
            AudioSettingsApplier.Apply(_gameSettings, Application.isFocused, EnsureMasterMixer());

            string hhmm = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
            LastSaveStatusMessage = string.Format(CultureInfo.InvariantCulture, "EINSTELLUNGEN GESPEICHERT · {0}", hhmm);
            SettingsChanged?.Invoke(_gameSettings);
            NotifyStateChanged();
            return _lastAppliedDisplay;
        }

        public void ReloadCatalogFromDisk()
        {
            if (_itemsConfig == null)
            {
                _itemsConfig = JsonConfigLoader.LoadItemsAndLoadouts(_itemsAndLoadoutsJson);
            }

            if (_sectorCatalog == null)
            {
                _sectorCatalog = JsonConfigLoader.LoadSectorCatalog(_sectorCatalogJson);
            }

            if (_traderCatalog == null)
            {
                _traderCatalog = JsonConfigLoader.LoadTraderCatalog(_tradersConfigJson);
            }

            if (_contractCatalog == null)
            {
                _contractCatalog = LoadContractCatalogOrFallback();
            }

            if (_bunkerConfig == null)
            {
                _bunkerConfig = JsonConfigLoader.LoadBunkerAndCrafting(_bunkerAndCraftingConfigJson);
            }

            if (_crewAndSkillsConfig == null)
            {
                _crewAndSkillsConfig = JsonConfigLoader.LoadCrewAndSkills(_crewAndSkillsConfigJson);
            }

            if (_weaponCatalog == null)
            {
                _weaponCatalog = JsonConfigLoader.LoadWeaponCatalog(_weaponsConfigJson);
            }

            if (_saveStore == null)
            {
                _saveStore = new ProfileSaveStore();
            }

            _catalog = _saveStore.LoadCatalog() ?? new ProfileCatalogState();
            HydrateRuntimeFromActiveProfile();
        }

        public ProfileSaveRecord CreateProfile(string displayName)
        {
            InitializeIfNeeded();
            CaptureActiveProfileBeforeSwitch();
            ProfileSaveRecord created = _catalog.CreateProfile(displayName, _itemsConfig, DateTime.UtcNow);
            HydrateRuntimeFromActiveProfile();
            SyncActiveProfileFromSessionAndSave("PROFIL GESPEICHERT");
            NotifyStateChanged();
            return created;
        }

        public bool SelectProfile(string profileId)
        {
            InitializeIfNeeded();
            if (_catalog.FindById(profileId) == null)
            {
                return false;
            }

            // Issue #40: flush the live session into the previously active profile BEFORE swapping, so switching
            // back and forth between profiles never discards state of either profile.
            CaptureActiveProfileBeforeSwitch();
            if (!_catalog.TrySelectProfile(profileId))
            {
                return false;
            }

            HydrateRuntimeFromActiveProfile();
            SyncActiveProfileFromSessionAndSave("PROFIL GELADEN");
            NotifyStateChanged();
            return true;
        }

        private void CaptureActiveProfileBeforeSwitch()
        {
            if (_catalog == null || _session == null || !CanEditLocalHubProfile)
            {
                return;
            }

            _catalog.CaptureActiveProfileFromSession(
                _session,
                _selectedLoadout,
                _selectedSectorId,
                _selectedTimeOfDay,
                DateTime.UtcNow);
        }

        public bool DeleteProfile(string profileId)
        {
            InitializeIfNeeded();
            if (!_catalog.TryDeleteProfile(profileId))
            {
                return false;
            }

            _saveStore.DeleteProfile(profileId);
            HydrateRuntimeFromActiveProfile();
            PersistCatalogToDisk("PROFIL GELÖSCHT");
            NotifyStateChanged();
            return true;
        }

        public void UpdateSelectedLoadout(LoadoutSelection loadout)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile)
            {
                return;
            }
            _selectedLoadout = loadout;
            SyncActiveProfileFromSessionAndSave("LOADOUT GESPEICHERT");
            _coopSession?.SyncLocalProfileToLobby();
            NotifyStateChanged();
        }

        public WeaponModdingActionResult TrySelectWeapon(ActiveWeaponSlot slot, string weaponId)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile)
            {
                return new WeaponModdingActionResult(
                    false,
                    WeaponModFailureReason.InvalidSessionOrPhase,
                    "Waffenwahl nur im Bunker-Hub möglich.",
                    weaponId ?? string.Empty,
                    WeaponAttachmentFlags.None);
            }

            WeaponModdingActionResult result = _session.TrySelectWeapon(slot, weaponId);
            if (result.Succeeded)
            {
                string activeAmmoId = _session.Profile.SelectedAmmoItemId;
                int availAmmo = _session.Profile.Stash.GetCount(activeAmmoId);
                int clampedAmmo = _session.Profile.HasPackedHubLoadoutItems
                    ? 0
                    : Math.Clamp(_selectedLoadout.AmmoCount, 0, availAmmo);
                bool takeMelee = slot == ActiveWeaponSlot.Melee ? true : _selectedLoadout.TakeMelee;
                bool takeFirearm = slot == ActiveWeaponSlot.Firearm ? true : _selectedLoadout.TakeFirearm;
                _selectedLoadout = _session.CreateCurrentLoadoutSelection(
                    takeMelee,
                    takeFirearm,
                    clampedAmmo,
                    _selectedLoadout.PutAntidoteInSecureContainer,
                    _selectedLoadout.BandageCount,
                    _selectedLoadout.MedkitCount,
                    _selectedLoadout.FoodCount,
                    _selectedLoadout.WaterCount);

                SyncActiveProfileFromSessionAndSave("WAFFE GEWECHSELT");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public WeaponModdingActionResult TryAttachMod(string modItemId)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile)
            {
                return new WeaponModdingActionResult(
                    false,
                    WeaponModFailureReason.InvalidSessionOrPhase,
                    "Modding ist nur im Bunker-Hub verfügbar.",
                    _session?.Profile?.SelectedFirearmWeaponId ?? string.Empty,
                    _session?.Profile?.EquippedFirearmAttachments ?? WeaponAttachmentFlags.None);
            }

            WeaponModdingActionResult result = _session.TryAttachMod(modItemId);
            if (result.Succeeded)
            {
                _selectedLoadout = BuildCurrentLoadoutSelectionForSlots(
                    _selectedLoadout.TakeSlot1,
                    _selectedLoadout.TakeSlot2,
                    _selectedLoadout.AmmoCount,
                    _selectedLoadout.PutAntidoteInSecureContainer,
                    _selectedLoadout.BandageCount,
                    _selectedLoadout.MedkitCount,
                    _selectedLoadout.FoodCount,
                    _selectedLoadout.WaterCount);

                SyncActiveProfileFromSessionAndSave("MOD MONTIERT");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public WeaponModdingActionResult TryDetachMod(WeaponAttachmentFlags flag)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile)
            {
                return new WeaponModdingActionResult(
                    false,
                    WeaponModFailureReason.InvalidSessionOrPhase,
                    "Modding ist nur im Bunker-Hub verfügbar.",
                    _session?.Profile?.SelectedFirearmWeaponId ?? string.Empty,
                    _session?.Profile?.EquippedFirearmAttachments ?? WeaponAttachmentFlags.None);
            }

            WeaponModdingActionResult result = _session.TryDetachMod(flag);
            if (result.Succeeded)
            {
                _selectedLoadout = BuildCurrentLoadoutSelectionForSlots(
                    _selectedLoadout.TakeSlot1,
                    _selectedLoadout.TakeSlot2,
                    _selectedLoadout.AmmoCount,
                    _selectedLoadout.PutAntidoteInSecureContainer,
                    _selectedLoadout.BandageCount,
                    _selectedLoadout.MedkitCount,
                    _selectedLoadout.FoodCount,
                    _selectedLoadout.WaterCount);

                SyncActiveProfileFromSessionAndSave("MOD ENTFERNT");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public WeaponModdingActionResult TryAttachModToInstance(HubWeaponTarget target, string modItemId)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile || _session == null)
            {
                return new WeaponModdingActionResult(
                    false,
                    WeaponModFailureReason.InvalidSessionOrPhase,
                    "Modding ist nur im Bunker-Hub verfügbar.",
                    string.Empty,
                    WeaponAttachmentFlags.None);
            }

            WeaponModdingActionResult result = _session.TryAttachModToInstance(target, modItemId);
            if (result.Succeeded)
            {
                ReconcileSelectedLoadoutWithProfile();
                SyncActiveProfileFromSessionAndSave("MOD MONTIERT");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public WeaponModdingActionResult TryDetachModFromInstance(HubWeaponTarget target, WeaponAttachmentFlags flag)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile || _session == null)
            {
                return new WeaponModdingActionResult(
                    false,
                    WeaponModFailureReason.InvalidSessionOrPhase,
                    "Modding ist nur im Bunker-Hub verfügbar.",
                    string.Empty,
                    WeaponAttachmentFlags.None);
            }

            WeaponModdingActionResult result = _session.TryDetachModFromInstance(target, flag);
            if (result.Succeeded)
            {
                ReconcileSelectedLoadoutWithProfile();
                SyncActiveProfileFromSessionAndSave("MOD ENTFERNT");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public WeaponModdingActionResult TryDetachAllModsFromInstance(HubWeaponTarget target)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile || _session == null)
            {
                return new WeaponModdingActionResult(
                    false,
                    WeaponModFailureReason.InvalidSessionOrPhase,
                    "Modding ist nur im Bunker-Hub verfügbar.",
                    string.Empty,
                    WeaponAttachmentFlags.None);
            }

            WeaponModdingActionResult result = _session.TryDetachAllModsFromInstance(target);
            if (result.Succeeded)
            {
                ReconcileSelectedLoadoutWithProfile();
                SyncActiveProfileFromSessionAndSave("ALLE MODS ENTFERNT");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public WeaponModdingActionResult TrySelectWeaponInstanceInSlot(int slotIndex, string stashInstanceId)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile || _session == null || _session.Profile == null)
            {
                return new WeaponModdingActionResult(
                    false,
                    WeaponModFailureReason.InvalidSessionOrPhase,
                    "Waffenwahl nur im Bunker-Hub möglich.",
                    string.Empty,
                    WeaponAttachmentFlags.None);
            }

            WeaponModdingActionResult result = _session.TrySelectWeaponInstanceInSlot(slotIndex, stashInstanceId);
            if (result.Succeeded)
            {
                PlayerProfileState p = _session.Profile;
                string activeAmmoId = p.SelectedAmmoItemId;
                int availAmmo = !string.IsNullOrWhiteSpace(activeAmmoId) ? p.Stash.GetCount(activeAmmoId) : 0;
                int clampedAmmo = p.HasPackedHubLoadoutItems
                    ? 0
                    : Math.Clamp(_selectedLoadout.AmmoCount, 0, availAmmo);
                bool takeSlot1 = slotIndex == 0
                    ? true
                    : (_selectedLoadout.TakeSlot1 && !string.IsNullOrWhiteSpace(p.SelectedSlot1WeaponId));
                bool takeSlot2 = slotIndex == 1
                    ? true
                    : (_selectedLoadout.TakeSlot2 && !string.IsNullOrWhiteSpace(p.SelectedSlot2WeaponId));

                _selectedLoadout = BuildCurrentLoadoutSelectionForSlots(
                    takeSlot1,
                    takeSlot2,
                    clampedAmmo,
                    _selectedLoadout.PutAntidoteInSecureContainer,
                    _selectedLoadout.BandageCount,
                    _selectedLoadout.MedkitCount,
                    _selectedLoadout.FoodCount,
                    _selectedLoadout.WaterCount);

                SyncActiveProfileFromSessionAndSave("WAFFE GEWECHSELT");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public bool SelectSector(string sectorId)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile)
            {
                return false;
            }
            SectorDefinition sector = _sectorCatalog.FindById(sectorId);
            if (sector == null)
            {
                return false;
            }

            _selectedSectorId = sector.SectorId;
            SyncActiveProfileFromSessionAndSave("SEKTOR GESPEICHERT");
            _coopSession?.SyncHostMissionSelection(_selectedSectorId, _selectedTimeOfDay);
            NotifyStateChanged();
            return true;
        }

        public void SetTimeOfDay(RaidTimeOfDayPreset preset)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile)
            {
                return;
            }
            _selectedTimeOfDay = preset;
            SyncActiveProfileFromSessionAndSave("EINSATZZEIT GESPEICHERT");
            _coopSession?.SyncHostMissionSelection(_selectedSectorId, _selectedTimeOfDay);
            NotifyStateChanged();
        }

        public RaidTimeOfDayPreset ToggleTimeOfDay()
        {
            RaidTimeOfDayPreset next = _selectedTimeOfDay == RaidTimeOfDayPreset.LateAutumnDay
                ? RaidTimeOfDayPreset.QuarantineNight
                : RaidTimeOfDayPreset.LateAutumnDay;
            SetTimeOfDay(next);
            return next;
        }

        public bool TryPayHubTreatment()
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile)
            {
                return false;
            }

            if (!_session.TryPayHubTreatment(HubTreatmentCostCredits))
            {
                return false;
            }

            SyncActiveProfileFromSessionAndSave("BEHANDLUNG GESPEICHERT");
            _coopSession?.SyncLocalProfileToLobby();
            NotifyStateChanged();
            return true;
        }

        public TradeTransactionResult TryBuyFromTrader(string traderId, string offerId)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile)
            {
                return new TradeTransactionResult(false, true, TradeFailureReason.InvalidProfile,
                    traderId, string.Empty, 0, 0, 1, 1, "Handel nur im Bunker-Hub möglich.");
            }

            TradeTransactionResult result = TraderService.TryBuyOffer(
                _session.Profile,
                traderId,
                offerId,
                _traderCatalog,
                _itemsConfig,
                CurrentProgressionModifiers);

            if (result.Succeeded)
            {
                SyncActiveProfileFromSessionAndSave(result.RepLeveledUp ? "RUF-AUFSTIEG GESPEICHERT" : "KAUF GESPEICHERT");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public TradeTransactionResult TrySellToTrader(string traderId, string itemId, int quantity)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile)
            {
                return new TradeTransactionResult(false, false, TradeFailureReason.InvalidProfile,
                    traderId, itemId, 0, 0, 1, 1, "Handel nur im Bunker-Hub möglich.");
            }

            TradeTransactionResult result = TraderService.TrySellFromStash(
                _session.Profile,
                traderId,
                itemId,
                quantity,
                _traderCatalog,
                _itemsConfig,
                CurrentProgressionModifiers,
                _weaponCatalog);

            if (result.Succeeded)
            {
                // Issue #1: Immediately refresh _selectedLoadout if an equipped weapon was sold & cleared.
                ReconcileSelectedLoadoutWithProfile();
                SyncActiveProfileFromSessionAndSave(result.RepLeveledUp ? "RUF-AUFSTIEG GESPEICHERT" : "VERKAUF GESPEICHERT");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public TradeTransactionResult TrySellStashInstanceToTrader(string traderId, string stashInstanceId)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile || _session == null || _session.Profile == null)
            {
                return new TradeTransactionResult(false, false, TradeFailureReason.InvalidProfile,
                    traderId, string.Empty, 0, 0, 1, 1, "Handel nur im Bunker-Hub möglich.");
            }

            TradeTransactionResult result = TraderService.TrySellStashInstance(
                _session.Profile,
                traderId,
                stashInstanceId,
                _traderCatalog,
                _itemsConfig,
                CurrentProgressionModifiers,
                _weaponCatalog);

            if (result.Succeeded)
            {
                ReconcileSelectedLoadoutWithProfile();
                SyncActiveProfileFromSessionAndSave(result.RepLeveledUp ? "RUF-AUFSTIEG GESPEICHERT" : "VERKAUF GESPEICHERT");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public ContractActionResult TryAcceptContract(string contractId)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile || _session == null || _session.Profile == null)
            {
                return new ContractActionResult(
                    false,
                    ContractFailureReason.InvalidProfile,
                    contractId,
                    string.Empty,
                    0,
                    0,
                    0,
                    1,
                    1,
                    string.Empty,
                    "Aufträge können nur im Bunker-Hub angenommen werden.");
            }

            ContractActionResult result = ContractService.TryAcceptContract(
                _session.Profile,
                contractId,
                ContractCatalog);

            if (result.Succeeded)
            {
                SyncActiveProfileFromSessionAndSave("AUFTRAG ANGENOMMEN");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public ContractActionResult TryAbandonContract(string contractId)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile || _session == null || _session.Profile == null)
            {
                return new ContractActionResult(
                    false,
                    ContractFailureReason.InvalidProfile,
                    contractId,
                    string.Empty,
                    0,
                    0,
                    0,
                    1,
                    1,
                    string.Empty,
                    "Aufträge können nur im Bunker-Hub abgebrochen werden.");
            }

            ContractActionResult result = ContractService.TryAbandonContract(
                _session.Profile,
                contractId,
                ContractCatalog);

            if (result.Succeeded)
            {
                SyncActiveProfileFromSessionAndSave("AUFTRAG ABGEBROCHEN");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public ContractActionResult TryClaimContract(string contractId)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile || _session == null || _session.Profile == null)
            {
                return new ContractActionResult(
                    false,
                    ContractFailureReason.InvalidProfile,
                    contractId,
                    string.Empty,
                    0,
                    0,
                    0,
                    1,
                    1,
                    string.Empty,
                    "Aufträge können nur im Bunker-Hub abgeschlossen werden.");
            }

            ContractActionResult result = ContractService.TryClaimContract(
                _session.Profile,
                contractId,
                ContractCatalog,
                _traderCatalog,
                _itemsConfig);

            if (result.Succeeded)
            {
                SyncActiveProfileFromSessionAndSave(result.RepLeveledUp ? "RUF-AUFSTIEG GESPEICHERT" : "AUFTRAG ABGESCHLOSSEN");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public bool SetGameplayShowContractTracker(bool show)
        {
            InitializeIfNeeded();
            GameSettingsState next = _gameSettings != null ? _gameSettings.Clone() : GameSettingsState.CreateDefault();
            if (next.Gameplay == null)
            {
                next.Gameplay = GameplaySettingsState.CreateDefault();
            }

            if (_gameSettings != null && _gameSettings.Gameplay != null && _gameSettings.Gameplay.ShowContractTracker == show)
            {
                return show;
            }

            next.Gameplay.ShowContractTracker = show;
            next.Normalize();
            _gameSettings = next;

            if (_settingsStore == null)
            {
                _settingsStore = string.IsNullOrWhiteSpace(_customSettingsRootOverride)
                    ? new GameSettingsStore()
                    : new GameSettingsStore(_customSettingsRootOverride);
            }

            _settingsStore.Save(_gameSettings);
            string hhmm = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
            LastSaveStatusMessage = string.Format(CultureInfo.InvariantCulture, "EINSTELLUNGEN GESPEICHERT · {0}", hhmm);
            SettingsChanged?.Invoke(_gameSettings);
            NotifyStateChanged();
            return _gameSettings.Gameplay.ShowContractTracker;
        }

        // Issue #8: Hub Loadout Grid Packing Operations (Stash <-> LoadoutBackpackGrid <-> LoadoutSecureGrid)
        public bool TryPackItemToHubLoadout(
            string itemId,
            int quantity,
            bool toSecureContainer,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile || _session == null) return false;
            if (!_session.Profile.TryPackItemFromStashToLoadout(itemId, quantity, toSecureContainer, targetX, targetY, targetRotated))
            {
                return false;
            }

            ReconcileSelectedLoadoutWithProfile();
            SyncActiveProfileFromSessionAndSave("LOADOUT GEPACKT");
            _coopSession?.SyncLocalProfileToLobby();
            NotifyStateChanged();
            return true;
        }

        public bool TryPackStashInstanceToHubLoadout(
            string stashInstanceId,
            bool toSecureContainer,
            int? explicitQuantity = null,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile || _session == null) return false;
            if (!_session.Profile.TryPackStashInstanceToLoadout(stashInstanceId, toSecureContainer, explicitQuantity, targetX, targetY, targetRotated))
            {
                return false;
            }

            ReconcileSelectedLoadoutWithProfile();
            SyncActiveProfileFromSessionAndSave("LOADOUT GEPACKT");
            _coopSession?.SyncLocalProfileToLobby();
            NotifyStateChanged();
            return true;
        }

        public bool TryUnpackHubLoadoutInstanceToStash(
            string loadoutInstanceId,
            bool fromSecureContainer,
            int? explicitQuantity = null,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile || _session == null) return false;
            if (!_session.Profile.TryUnpackLoadoutInstanceToStash(loadoutInstanceId, fromSecureContainer, explicitQuantity, targetX, targetY, targetRotated))
            {
                return false;
            }

            ReconcileSelectedLoadoutWithProfile();
            SyncActiveProfileFromSessionAndSave("INS LAGER GELEGT");
            _coopSession?.SyncLocalProfileToLobby();
            NotifyStateChanged();
            return true;
        }

        public bool TryMoveHubLoadoutItem(bool inSecureContainer, string instanceId, int targetX, int targetY, bool targetRotated)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile || _session == null) return false;
            if (!_session.Profile.TryMoveInLoadoutGrid(inSecureContainer, instanceId, targetX, targetY, targetRotated))
            {
                return false;
            }

            SyncActiveProfileFromSessionAndSave("LOADOUT SORTIERT");
            NotifyStateChanged();
            return true;
        }

        public bool TryRotateHubLoadoutItem(bool inSecureContainer, string instanceId)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile || _session == null) return false;
            if (!_session.Profile.TryRotateInLoadoutGrid(inSecureContainer, instanceId))
            {
                return false;
            }

            SyncActiveProfileFromSessionAndSave("ITEM GEDREHT");
            NotifyStateChanged();
            return true;
        }

        public bool TryTransferHubLoadoutItem(
            string instanceId,
            bool fromSecureContainer,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile || _session == null) return false;
            if (!_session.Profile.TryTransferBetweenLoadoutGrids(instanceId, fromSecureContainer, targetX, targetY, targetRotated))
            {
                return false;
            }

            ReconcileSelectedLoadoutWithProfile();
            SyncActiveProfileFromSessionAndSave("LOADOUT AKTUALISIERT");
            _coopSession?.SyncLocalProfileToLobby();
            NotifyStateChanged();
            return true;
        }

        public bool TrySplitHubLoadoutItem(
            bool inSecureContainer,
            string instanceId,
            int? explicitQuantity = null,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null,
            bool? targetInSecureContainer = null)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile || _session == null) return false;
            if (!_session.Profile.TrySplitInLoadoutGrid(inSecureContainer, instanceId, out _, explicitQuantity, targetX, targetY, targetRotated, targetInSecureContainer))
            {
                return false;
            }

            SyncActiveProfileFromSessionAndSave("STAPEL HALBIERT");
            NotifyStateChanged();
            return true;
        }

        public bool TryEquipHubLoadoutWeapon(
            ActiveWeaponSlot targetSlot,
            string loadoutInstanceId,
            bool fromSecureContainer,
            bool swapPreviousEquippedIntoGrid,
            out string feedbackMessageDe)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile || _session == null || _session.Profile == null)
            {
                feedbackMessageDe = "Waffenwechsel nur im Bunker-Hub möglich.";
                return false;
            }

            if (!_session.Profile.TryEquipLoadoutGridWeapon(
                    targetSlot,
                    loadoutInstanceId,
                    fromSecureContainer,
                    swapPreviousEquippedIntoGrid,
                    _weaponCatalog,
                    out _,
                    out _,
                    out _,
                    out feedbackMessageDe))
            {
                return false;
            }

            PlayerProfileState p = _session.Profile;
            bool packedMode = p.HasPackedHubLoadoutItems;
            bool takeMelee = targetSlot == ActiveWeaponSlot.Melee
                ? true
                : (_selectedLoadout.TakeMelee && !string.IsNullOrWhiteSpace(p.SelectedMeleeWeaponId) && p.Stash.GetCount(p.SelectedMeleeWeaponId) > 0);
            bool takeFirearm = targetSlot == ActiveWeaponSlot.Firearm
                ? true
                : (_selectedLoadout.TakeFirearm && !string.IsNullOrWhiteSpace(p.SelectedFirearmWeaponId) && p.Stash.GetCount(p.SelectedFirearmWeaponId) > 0);

            _selectedLoadout = _session.CreateCurrentLoadoutSelection(
                takeMelee,
                takeFirearm,
                packedMode ? 0 : Math.Min(_selectedLoadout.AmmoCount, p.Stash.GetCount(p.SelectedAmmoItemId)),
                packedMode ? false : _selectedLoadout.PutAntidoteInSecureContainer,
                packedMode ? 0 : _selectedLoadout.BandageCount,
                packedMode ? 0 : _selectedLoadout.MedkitCount,
                packedMode ? 0 : _selectedLoadout.FoodCount,
                packedMode ? 0 : _selectedLoadout.WaterCount);

            SyncActiveProfileFromSessionAndSave("WAFFE AUSGERÜSTET");
            _coopSession?.SyncLocalProfileToLobby();
            NotifyStateChanged();
            return true;
        }

        private void ReconcileSelectedLoadoutWithProfile(bool syncTakeFlagsToProfileSelection = false)
        {
            if (_session == null || _session.Profile == null) return;
            PlayerProfileState p = _session.Profile;
            bool inRaid = _session.Phase == GameLoopPhase.InRaid;
            string s1Id = p.SelectedSlot1WeaponId ?? string.Empty;
            string s2Id = p.SelectedSlot2WeaponId ?? string.Empty;
            bool hasSlot1 = inRaid
                ? !string.IsNullOrWhiteSpace(s1Id)
                : (!string.IsNullOrWhiteSpace(s1Id) && p.Stash.GetCount(s1Id) > 0);
            bool reqTake1 = syncTakeFlagsToProfileSelection ? hasSlot1 : (_selectedLoadout.TakeSlot1 && hasSlot1);
            bool sameId = !string.IsNullOrWhiteSpace(s1Id) && string.Equals(s1Id, s2Id, StringComparison.Ordinal);
            bool hasSlot2 = inRaid
                ? !string.IsNullOrWhiteSpace(s2Id)
                : (!string.IsNullOrWhiteSpace(s2Id) && p.Stash.GetCount(s2Id) >= ((reqTake1 && sameId) ? 2 : 1));
            bool reqTake2 = syncTakeFlagsToProfileSelection ? hasSlot2 : (_selectedLoadout.TakeSlot2 && hasSlot2);
            bool packedMode = p.HasPackedHubLoadoutItems;

            _selectedLoadout = BuildCurrentLoadoutSelectionForSlots(
                reqTake1,
                reqTake2,
                packedMode ? 0 : Math.Min(_selectedLoadout.AmmoCount, p.Stash.GetCount(p.SelectedAmmoItemId)),
                packedMode ? false : _selectedLoadout.PutAntidoteInSecureContainer,
                packedMode ? 0 : _selectedLoadout.BandageCount,
                packedMode ? 0 : _selectedLoadout.MedkitCount,
                packedMode ? 0 : _selectedLoadout.FoodCount,
                packedMode ? 0 : _selectedLoadout.WaterCount);
        }

        private LoadoutSelection BuildCurrentLoadoutSelectionForSlots(
            bool takeSlot1,
            bool takeSlot2,
            int ammoCount,
            bool putAntidoteInSecureContainer,
            int bandageCount,
            int medkitCount,
            int foodCount,
            int waterCount)
        {
            PlayerProfileState p = _session.Profile;
            string s1Id = p.SelectedSlot1WeaponId ?? string.Empty;
            string s2Id = p.SelectedSlot2WeaponId ?? string.Empty;
            return new LoadoutSelection(
                takeSlot1 && !string.IsNullOrWhiteSpace(s1Id),
                s1Id,
                p.EquippedSlot1Attachments,
                takeSlot2 && !string.IsNullOrWhiteSpace(s2Id),
                s2Id,
                p.EquippedSlot2Attachments,
                ammoCount,
                putAntidoteInSecureContainer,
                bandageCount,
                medkitCount,
                foodCount,
                waterCount,
                p.SelectedSlot1AmmoItemId,
                p.SelectedSlot2AmmoItemId);
        }

        public BunkerActionResult TryUpgradeBunkerStation(
            BunkerStationType stationType,
            BunkerUpgradePath preferredPath = BunkerUpgradePath.Auto)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile)
            {
                return new BunkerActionResult(false, "Ausbau nur im Bunker-Hub möglich.");
            }

            BunkerActionResult result = BunkerProgressionService.TryUpgradeStation(
                _session.Profile,
                stationType,
                _bunkerConfig,
                preferredPath,
                CurrentProgressionModifiers,
                _crewAndSkillsConfig?.LevelCurve);

            if (result.Succeeded)
            {
                SyncActiveProfileFromSessionAndSave("BUNKER-AUSBAU GESPEICHERT");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public BunkerActionResult TryUnlockVehicle()
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile)
            {
                return new BunkerActionResult(false, "Fahrzeug-Freischaltung nur im Bunker-Hub möglich.");
            }

            BunkerActionResult result = BunkerProgressionService.TryUnlockVehicle(
                _session.Profile,
                _bunkerConfig,
                CurrentProgressionModifiers);
            if (result.Succeeded)
            {
                SyncActiveProfileFromSessionAndSave("FAHRZEUG FREIGESCHALTET");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public CraftExecutionResult TryCraftRecipe(string recipeId)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile)
            {
                return new CraftExecutionResult(false, CraftFailureReason.InvalidProfile,
                    recipeId, string.Empty, 0, "Herstellung nur im Bunker-Hub möglich.");
            }

            CraftExecutionResult result = CraftingSystem.TryCraft(
                _session.Profile,
                recipeId,
                _bunkerConfig,
                _itemsConfig);

            if (result.Succeeded)
            {
                SyncActiveProfileFromSessionAndSave("CRAFTING GESPEICHERT");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public CrewActionResult TryHireCrewRole(string roleId)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile)
            {
                return new CrewActionResult(false, CrewFailureReason.InvalidProfile, roleId, 0, "Crew-Rekrutierung nur im Bunker-Hub möglich.");
            }

            CrewActionResult result = CrewSystem.TryHireRole(_session.Profile, roleId, _crewAndSkillsConfig);
            if (result.Succeeded)
            {
                SyncActiveProfileFromSessionAndSave("CREW REKRUTIERT");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public CrewActionResult TryDismissCrewRole(string roleId)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile)
            {
                return new CrewActionResult(false, CrewFailureReason.InvalidProfile, roleId, 0, "Crew-Verwaltung nur im Bunker-Hub möglich.");
            }

            CrewActionResult result = CrewSystem.TryDismissRole(_session.Profile, roleId, _crewAndSkillsConfig);
            if (result.Succeeded)
            {
                SyncActiveProfileFromSessionAndSave("CREW ENTLASSEN");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public CrewActionResult TryResupplyCrew()
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile)
            {
                return new CrewActionResult(false, CrewFailureReason.InvalidProfile, string.Empty, 0, "Nachversorgung nur im Bunker-Hub möglich.");
            }

            CrewActionResult result = CrewSystem.TryResupplyCrew(_session.Profile, _crewAndSkillsConfig);
            if (result.Succeeded)
            {
                SyncActiveProfileFromSessionAndSave("CREW NACHVERSORGT");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public SkillActionResult TryAllocateSkill(string skillId)
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile)
            {
                return new SkillActionResult(false, SkillActionFailureReason.InvalidProfile, skillId, 0, 0, 0, "Skill-Vergabe nur im Bunker-Hub möglich.");
            }

            SkillActionResult result = SkillTreeSystem.TryAllocateSkill(_session.Profile, skillId, _crewAndSkillsConfig);
            if (result.Succeeded)
            {
                SyncActiveProfileFromSessionAndSave("SKILL GELERNT");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public SkillActionResult TryRespecSkills()
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile)
            {
                return new SkillActionResult(false, SkillActionFailureReason.InvalidProfile, string.Empty, 0, 0, 0, "Respec nur im Bunker-Hub möglich.");
            }

            SkillActionResult result = SkillTreeSystem.TryRespecSkills(_session.Profile, _crewAndSkillsConfig);
            if (result.Succeeded)
            {
                SyncActiveProfileFromSessionAndSave("SKILLS ZURÜCKGESETZT");
                _coopSession?.SyncLocalProfileToLobby();
                NotifyStateChanged();
            }

            return result;
        }

        public void DismissSkillTreeMigrationNotice()
        {
            InitializeIfNeeded();
            if (!CanEditLocalHubProfile || _session == null || _session.Profile == null)
            {
                return;
            }

            bool pendingOnProfile = _session.Profile.HasPendingSkillTreeMigrationNotice;
            bool pendingOnCatalog = _catalog != null && _catalog.ActiveProfile != null && _catalog.ActiveProfile.PendingSkillTreeMigrationNotice;
            if (!pendingOnProfile && !pendingOnCatalog)
            {
                return;
            }

            _session.Profile.DismissSkillTreeMigrationNotice();
            SyncActiveProfileFromSessionAndSave("HINWEIS BESTÄTIGT");
            NotifyStateChanged();
        }

        public SectorDefinition GetSelectedSector()
        {
            InitializeIfNeeded();
            return _sectorCatalog.FindById(_selectedSectorId)
                   ?? (_sectorCatalog.Sectors.Count > 0 ? _sectorCatalog.Sectors[0] : null);
        }

        public SectorDeployCheck EvaluateSelectedSectorDeployment()
        {
            InitializeIfNeeded();
            bool infectedInHub = _session != null && _session.Profile != null && _session.Profile.IsInfectedInHub;
            if (_session != null && _session.Profile != null)
            {
                return _sectorCatalog.EvaluateDeployment(_selectedSectorId, _session.Profile, infectedInHub);
            }

            return _sectorCatalog.EvaluateDeployment(_selectedSectorId, ActiveProfile, infectedInHub);
        }

        public bool DeployToSelectedSector(bool loadScene = true)
        {
            InitializeIfNeeded();
            if (!IsAuthority || _session == null)
            {
                return false;
            }

            if (ActiveProfile == null)
            {
                CreateProfile(ProfileCatalogState.DefaultDisplayName);
            }

            SectorDeployCheck check = EvaluateSelectedSectorDeployment();
            if (!check.CanDeploy)
            {
                return false;
            }

            SectorDefinition sector = GetSelectedSector();
            if (sector == null || string.IsNullOrWhiteSpace(sector.SceneName))
            {
                return false;
            }

            if (_coopSession != null && _coopSession.LobbyState.IsHost)
            {
                // Pre-validate Co-op squad readiness BEFORE consuming Host stash items or switching phase to InRaid!
                CoopStartCheck squadCheck = _coopSession.EvaluateCoopDeployReadiness(check);
                if (!squadCheck.CanStart)
                {
                    return false;
                }
            }

            if (_session.Phase == GameLoopPhase.RaidSummary)
            {
                _session.ReturnToHub();
            }

            if (sector.RequiredFuelCanisters > 0 &&
                SectorCatalogConfig.GetFuelCanisterCount(_session.Profile) < sector.RequiredFuelCanisters)
            {
                return false;
            }

            if (!_session.TryStartRaid(_selectedLoadout))
            {
                return false;
            }

            bool fuelConsumed = false;
            if (sector.RequiredFuelCanisters > 0)
            {
                if (!SectorCatalogConfig.TryConsumeFuelForDeployment(_session.Profile, sector))
                {
                    _session.AbortRaidSafelyToHub();
                    ReconcileSelectedLoadoutWithProfile();
                    NotifyStateChanged();
                    return false;
                }

                fuelConsumed = true;
            }

            // Issue #60: Clear deployed weapon's attachments from _selectedLoadout immediately so a mid-raid save
            // or post-death save never leaves stale attachments that could resurrect onto a backup weapon.
            ReconcileSelectedLoadoutWithProfile();
            SyncActiveProfileFromSessionAndSave("EINSATZ GESPEICHERT");
            HasPendingSceneRaid = true;
            StartInHubOnNextLoad = true;
            NotifyStateChanged();

            if (_coopSession != null && _coopSession.LobbyState.IsHost)
            {
                if (loadScene)
                {
                    _hubMusicController?.BeginFadeOutForRaidDeploy();
                }

                if (!_coopSession.TryDeployCoopSquad(sector, check, loadScene))
                {
                    if (fuelConsumed)
                    {
                        _session.Profile.AddToStash(SectorCatalogConfig.FuelCanisterItemId, sector.RequiredFuelCanisters);
                    }

                    _session.AbortRaidSafelyToHub();
                    ReconcileSelectedLoadoutWithProfile();
                    HasPendingSceneRaid = false;
                    SyncActiveProfileFromSessionAndSave("EINSATZ ABGEBROCHEN");
                    if (loadScene)
                    {
                        _hubMusicController?.NotifySceneChanged(SceneManager.GetActiveScene().name);
                    }

                    NotifyStateChanged();
                    return false;
                }

                return true;
            }

            if (loadScene)
            {
                _hubMusicController?.BeginFadeOutForRaidDeploy();
                SceneLoadingContext loadingCtx = SceneLoadingContext.CreateForSectorDeploy(sector, _selectedTimeOfDay, isCoop: false);
                SceneLoadingOverlayController.LoadSoloScene(sector.SceneName, loadingCtx);
            }

            return true;
        }

        public bool ConsumePendingSceneRaid(
            out HubRaidSession session,
            out LoadoutSelection loadout,
            out RaidTimeOfDayPreset timeOfDay,
            out SectorDefinition sector)
        {
            InitializeIfNeeded();
            if (!HasPendingSceneRaid || _session == null || _session.Phase != GameLoopPhase.InRaid)
            {
                session = null;
                loadout = default;
                timeOfDay = _selectedTimeOfDay;
                sector = null;
                return false;
            }

            HasPendingSceneRaid = false;
            session = _session;
            loadout = _selectedLoadout;
            timeOfDay = _selectedTimeOfDay;
            sector = GetSelectedSector();
            return true;
        }

        /// <summary>
        /// Persists the updated profile immediately after extraction, death, zombification, or MIA.
        /// </summary>
        public void RecordRaidCompletedAndSave()
        {
            InitializeIfNeeded();
            // Issue #60 / #126: Sync _selectedLoadout back from Stash (on extraction, mirror exact raid-end equipped slots).
            bool survived = _session != null && _session.LastSummary != null && _session.LastSummary.Survived;
            ReconcileSelectedLoadoutWithProfile(syncTakeFlagsToProfileSelection: survived);
            string status = _session != null && _session.Profile != null && _session.Profile.IsCrewUndersupplied
                ? "RAID GESPEICHERT · CREW UNTERVERSORGT"
                : "RAID-ERGEBNIS GESPEICHERT";
            SyncActiveProfileFromSessionAndSave(status);
            NotifyStateChanged();
        }

        /// <summary>
        /// Reconciles the local selected loadout with the active profile and saves immediately
        /// (e.g. after a client returns to Hub_Bunker following a host emergency abort).
        /// </summary>
        public void ReconcileAndSaveAfterCoopAbort()
        {
            InitializeIfNeeded();
            ReconcileSelectedLoadoutWithProfile();
            SyncActiveProfileFromSessionAndSave("BUNKER-STAND GESPEICHERT");
            NotifyStateChanged();
        }

        public void ReturnToHubBunker(bool loadScene = true)
        {
            if (loadScene && SceneLoadingOverlayController.Instance != null && SceneLoadingOverlayController.Instance.IsTransitionRunning)
            {
                return;
            }

            InitializeIfNeeded();
            if (_session != null)
            {
                if (_session.Phase == GameLoopPhase.InRaid)
                {
                    _session.AbortRaidSafelyToHub();
                }
                else if (_session.Phase == GameLoopPhase.RaidSummary)
                {
                    _session.ReturnToHub();
                }
            }

            ReconcileSelectedLoadoutWithProfile();

            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            HasPendingSceneRaid = false;
            StartInHubOnNextLoad = true;
            SyncActiveProfileFromSessionAndSave("BUNKER-STAND GESPEICHERT");
            _coopSession?.NotifyReturnedToHub();
            NotifyStateChanged();

            if (loadScene)
            {
                NetworkManager nm = (_coopSession != null && _coopSession.ActiveNetworkManager != null)
                    ? _coopSession.ActiveNetworkManager
                    : NetworkManager.Singleton;
                bool isCoopHost = nm != null && nm.IsListening && nm.IsServer && nm.SceneManager != null;
                SceneLoadingContext loadingCtx = SceneLoadingContext.CreateForReturnToHub(isCoopHost);
                if (isCoopHost)
                {
                    SceneLoadingOverlayController.BeginCoopSceneTransition(nm, HubSceneName, loadingCtx);
                }
                else
                {
                    SceneLoadingOverlayController.LoadSoloScene(HubSceneName, loadingCtx);
                }
            }
        }

        /// <summary>
        /// Injectable test hook so PlayMode tests can verify quit behavior without terminating the Unity Editor.
        /// </summary>
        public Action QuitActionOverride { get; set; }

        /// <summary>
        /// BUG-067: Centralized graceful application shutdown — flushes profile &amp; game settings,
        /// cleanly stops any active Co-op session, and terminates the application.
        /// </summary>
        public void RequestQuitApplication()
        {
            InitializeIfNeeded();
            // R4-03: Safety net — if still InRaid when quitting directly, finalize as DiedMia so Secure Container items return to Stash.
            if (_session != null && _session.Phase == GameLoopPhase.InRaid && _session.CurrentRaid != null)
            {
                _session.CompleteDeath(RaidOutcome.DiedMia, 0.0, 0);
            }

            SyncActiveProfileFromSessionAndSave("SPIELSTAND VOR BEENDEN GESPEICHERT");
            try
            {
                _settingsStore?.Save(GameSettings);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[ZseGameApp] Failed to save game settings on quit: {ex.Message}");
            }
            _coopSession?.StopCoopSession();
            Time.timeScale = 1f;

            if (QuitActionOverride != null)
            {
                QuitActionOverride.Invoke();
                return;
            }

            Application.Quit();
        }

        public void ConsumeStartInHubFlag()
        {
            StartInHubOnNextLoad = false;
        }

        public void MarkEnterHubIntent()
        {
            StartInHubOnNextLoad = true;
        }

        public static void DestroySingletonForTests()
        {
            SceneLoadingOverlayController.DestroySingletonForTests();
            if (Instance != null)
            {
                if (Instance._hubMusicController != null)
                {
                    Instance._hubMusicController.UnbindGameApp();
                    Instance._hubMusicController = null;
                }

                GameObject go = Instance.gameObject;
                Instance = null;
                if (Application.isPlaying)
                {
                    Destroy(go);
                }
                else
                {
                    DestroyImmediate(go);
                }
            }
        }

        private void HydrateRuntimeFromActiveProfile()
        {
            ProfileSaveRecord active = _catalog != null ? _catalog.ActiveProfile : null;
            if (active != null)
            {
                _session = _catalog.ApplyProfileToSession(active, _itemsConfig);
                _session.ConfigureCrewAndSkills(_crewAndSkillsConfig);
                _session.ConfigureWeaponCatalog(_weaponCatalog);
                bool takeSlot1 = active.LastLoadout.HasExplicitDualSlots ? active.LastLoadout.TakeSlot1 : active.LastLoadout.TakeMelee;
                bool takeSlot2 = active.LastLoadout.HasExplicitDualSlots ? active.LastLoadout.TakeSlot2 : active.LastLoadout.TakeFirearm;
                _selectedLoadout = BuildCurrentLoadoutSelectionForSlots(
                    takeSlot1,
                    takeSlot2,
                    active.LastLoadout.AmmoCount,
                    active.LastLoadout.PutAntidoteInSecureContainer,
                    active.LastLoadout.BandageCount,
                    active.LastLoadout.MedkitCount,
                    active.LastLoadout.FoodCount,
                    active.LastLoadout.WaterCount);
                _selectedSectorId = _sectorCatalog.FindById(active.SelectedSectorId) != null
                    ? active.SelectedSectorId
                    : ProfileSaveRecord.DefaultSectorId;
                _selectedTimeOfDay = active.PreferredTimeOfDay;
            }
            else
            {
                _session = new HubRaidSession(_itemsConfig, _crewAndSkillsConfig);
                _session.ConfigureWeaponCatalog(_weaponCatalog);
                _selectedLoadout = _itemsConfig.CreateDefaultLoadoutSelection();
                _selectedSectorId = ProfileSaveRecord.DefaultSectorId;
                _selectedTimeOfDay = RaidTimeOfDayPreset.LateAutumnDay;
            }

            if (_session != null && _session.Profile != null)
            {
                ContractService.EnsureRepeatableOffersInitialized(_session.Profile, ContractCatalog, _sectorCatalog);
            }
        }

        private ContractCatalogConfig LoadContractCatalogOrFallback()
        {
            if (_contractsConfigJson != null && !string.IsNullOrWhiteSpace(_contractsConfigJson.text))
            {
                return JsonConfigLoader.LoadContractCatalog(_contractsConfigJson);
            }

            try
            {
                string path = System.IO.Path.Combine(Application.dataPath, "_Project", "Data", "contracts.json");
                if (System.IO.File.Exists(path))
                {
                    string json = System.IO.File.ReadAllText(path);
                    if (ContractCatalogConfig.TryFromJson(json, out ContractCatalogConfig loaded, out _))
                    {
                        return loaded;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to read contracts.json from disk; using defaults. {ex.Message}");
            }

            return ContractCatalogConfig.Default();
        }

        private void SyncActiveProfileFromSessionAndSave(string statusLabel)
        {
            if (_catalog == null || _session == null)
            {
                return;
            }

            ProfileSaveRecord active = _catalog.ActiveProfile;
            if (active != null)
            {
                _catalog.UpdateProfileFromSession(
                    active.ProfileId,
                    _session,
                    _selectedLoadout,
                    _selectedSectorId,
                    _selectedTimeOfDay,
                    DateTime.UtcNow);
            }

            PersistCatalogToDisk(statusLabel);
        }

        private void PersistCatalogToDisk(string statusLabel)
        {
            if (_saveStore == null || _catalog == null)
            {
                return;
            }

            try
            {
                _saveStore.SaveCatalog(_catalog);
                string hhmm = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
                LastSaveStatusMessage = string.Format(CultureInfo.InvariantCulture, "{0} · {1}", statusLabel, hhmm);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[ZseGameApp] Failed to persist profile catalog ({statusLabel}): {ex.Message}");
                LastSaveStatusMessage = "SPEICHERFEHLER!";
            }
        }

        private void NotifyStateChanged()
        {
            StateChanged?.Invoke();
        }
    }
}
