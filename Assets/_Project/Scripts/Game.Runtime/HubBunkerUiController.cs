using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    public enum HubBunkerTab
    {
        Deploy = 0,
        Loadout = 1,
        Bunker = 2,
        Crew = 3,
        Traders = 4,
        Crafting = 5,
        Character = 6,
        Coop = 7
    }

    public enum StashFilterCategory
    {
        All = 0,
        Weapons = 1,
        Ammo = 2,
        Meds = 3,
        Loot = 4
    }

    /// <summary>
    /// Thin UI Toolkit presentation controller for the Main Menu / Profile Selector
    /// and the full-window 8-tab Tarkov-style Bunker Hub.
    /// Reads simulation models (<see cref="ProfileCatalogState"/>, <see cref="HubRaidSession"/>,
    /// <see cref="SectorCatalogConfig"/>) and emits clean user intent events.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class HubBunkerUiController : MonoBehaviour
    {
        private const int AmmoStep = 12;
        private const int StashGridTotalCells = 120;
        private const int XpPerLevel = 500;
        private const float DefaultMapAspect = 16f / 9f;

        [Header("Hub Visual Textures (optional graceful fallbacks if unset)")]
        [SerializeField] private Texture2D sectorMapTexture;
        [SerializeField] private Texture2D zseEmblemTexture;
        [SerializeField] private Texture2D traderMedicPortrait;
        [SerializeField] private Texture2D traderTechPortrait;
        [SerializeField] private Texture2D traderQuartermasterPortrait;
        [SerializeField] private Texture2D iconCrowbarTexture;
        [SerializeField] private Texture2D iconPistolTexture;
        [SerializeField] private Texture2D iconAmmoTexture;
        [SerializeField] private Texture2D iconAntidoteTexture;
        [SerializeField] private Texture2D iconMedkitTexture;
        [SerializeField] private Texture2D iconBandageTexture;
        [SerializeField] private Texture2D iconFoodTexture;
        [SerializeField] private Texture2D iconWaterTexture;
        [SerializeField] private Texture2D iconScrapTexture;
        [SerializeField] private Texture2D iconVehiclePartsTexture;
        [SerializeField] private Texture2D iconMedSuppliesTexture;

        private PanelRenderer _panelRenderer;
        private int _lastReloadVersion = -1;

        // Top-level screens
        private VisualElement _mainMenuScreen;
        private VisualElement _hubShell;

        // Main menu elements
        private VisualElement _menuEmblem;
        private Label _menuEmblemFallback;
        private Label _menuProfileCount;
        private VisualElement _profileList;
        private TextField _profileNameInput;
        private Button _profileCreateButton;
        private Label _profileFeedbackLabel;
        private Button _enterHubButton;
        private Label _menuActiveProfileHint;

        // Top bar & footer
        private VisualElement _hubEmblem;
        private Label _hubEmblemFallback;
        private Label _hubProfileName;
        private Button _returnMainMenuButton;
        private Button _hubInfectionPill;
        private Label _hubCreditsValue;
        private Label _hubXpValue;
        private Label _hubRaidsValue;
        private Label _footerDeploymentSummary;
        private Label _footerSaveStatus;
        private Button _footerQuickDeployButton;

        // 8 Navigation tabs & views
        private readonly Dictionary<HubBunkerTab, Button> _tabButtons = new Dictionary<HubBunkerTab, Button>(8);
        private readonly Dictionary<HubBunkerTab, VisualElement> _tabViews = new Dictionary<HubBunkerTab, VisualElement>(8);
        private readonly Dictionary<HubBunkerTab, Action> _tabClickHandlers = new Dictionary<HubBunkerTab, Action>(8);

        // Tab 1: Deploy / Sector Map
        private VisualElement _sectorMapFrame;
        private VisualElement _sectorMapCanvas;
        private VisualElement _mapHomebaseMarker;
        private Label _mapHomebaseLabel;
        private Label _mapEastStrip;
        private VisualElement _sectorPinsLayer;
        private Label _deploySectorCode;
        private Label _deployTransportBadge;
        private Label _deployStatusBadge;
        private Label _deploySectorName;
        private Label _deploySectorSubtitle;
        private Label _deploySectorDescription;
        private Label _deployRiskLabel;
        private readonly VisualElement[] _riskBars = new VisualElement[5];
        private Label _deployTempoValue;
        private Label _deployAccessValue;
        private Label _deployLootValue;
        private Label _deployExfilValue;
        private Label _deployTodHint;
        private Button _deployTimeOfDayButton;
        private Button _deployEditLoadoutButton;
        private Label _deployLoadoutSummary;
        private VisualElement _deployBlockerBanner;
        private Label _deployBlockerTitle;
        private Label _deployBlockerText;
        private Button _deployStartRaidButton;

        // Tab 2: Loadout / Stash / 3D Character Stage
        private Label _loadoutStashSummary;
        private readonly Dictionary<StashFilterCategory, Button> _stashFilterButtons = new Dictionary<StashFilterCategory, Button>(5);
        private readonly Dictionary<StashFilterCategory, Action> _stashFilterHandlers = new Dictionary<StashFilterCategory, Action>(5);
        private VisualElement _stashList;
        private VisualElement _hubStashGridFrame;
        private Label _stashCapacityValue;
        private VisualElement _stashCapacityFill;
        private VisualElement _hubBackpackGridFrame;
        private Label _hubBackpackCellsValue;
        private VisualElement _hubSecureGridFrame;
        private Label _hubSecureCellsValue;
        private VisualElement _slotMelee;
        private VisualElement _slotMeleeIcon;
        private Label _slotMeleeValue;
        private VisualElement _slotFirearm;
        private VisualElement _slotFirearmIcon;
        private Label _slotFirearmValue;
        private Label _statNoiseValue;
        private Label _statWeightValue;
        private Label _loadoutSectorPill;
        private VisualElement _hubInfectionBanner;
        private Label _hubInfectionDetail;
        private Button _hubTreatButton;
        private VisualElement _loadoutIconMelee;
        private VisualElement _loadoutIconFirearm;
        private VisualElement _loadoutIconAmmo;
        private VisualElement _loadoutIconAntidote;
        private Button _toggleMeleeButton;
        private Button _toggleFirearmButton;
        private Label _ammoAvailSub;
        private Button _ammoMinusButton;
        private Label _ammoCountValue;
        private Button _ammoPlusButton;
        private Button _toggleSecureAntidoteButton;
        private Button _toggleTimeOfDayButton;
        private Button _loadoutToMapButton;
        private Button _loadoutStartRaidButton;

        // Tab 3: Bunker
        private Label _bunkerPlayerLevelPill;
        private Label _bunkerActiveCount;
        private Label _bunkerVehiclePill;
        private VisualElement _bunkerFeedbackBanner;
        private Label _bunkerFeedbackText;
        private Label _bunkerWorkbenchLevel;
        private VisualElement _bunkerWorkbenchBars;
        private Label _bunkerWorkbenchBonus;
        private Label _bunkerWorkbenchReq;
        private Button _bunkerUpgradeWorkbenchBtn;
        private Label _bunkerMedbayLevel;
        private VisualElement _bunkerMedbayBars;
        private Label _bunkerMedbayBonus;
        private Label _bunkerMedbayReq;
        private Label _bunkerMedbayStatus;
        private Button _bunkerMedbayTreatButton;
        private Button _bunkerUpgradeMedbayBtn;
        private Label _bunkerGarageLevel;
        private VisualElement _bunkerGarageBars;
        private Label _bunkerGarageBonus;
        private Label _bunkerGarageReq;
        private Button _bunkerUpgradeGarageBtn;
        private VisualElement _bunkerVehiclePanel;
        private Label _bunkerVehicleTitle;
        private Label _bunkerVehicleStatusPill;
        private VisualElement _bunkerVehicleIcon;
        private Label _bunkerVehicleDesc;
        private VisualElement _bunkerVehicleReqsList;
        private Button _bunkerUnlockVehicleBtn;

        // Tab 4: Crew
        private Label _crewCountPill;
        private Label _crewSupplyStatusPill;
        private Label _crewUpkeepPill;
        private VisualElement _crewSupplyStrip;
        private VisualElement _crewStockFoodIcon;
        private Label _crewStockFoodValue;
        private VisualElement _crewStockWaterIcon;
        private Label _crewStockWaterValue;
        private Label _crewCookSavingsPill;
        private Button _crewResupplyButton;
        private VisualElement _crewFeedbackBanner;
        private Label _crewFeedbackText;
        private VisualElement _crewRolesRowTop;
        private VisualElement _crewRolesRowBottom;

        // Tab 5: Traders
        private Label _traderCreditsPill;
        private Label _traderStashCellsPill;
        private VisualElement _traderFeedbackBanner;
        private Label _traderFeedbackText;
        private VisualElement _traderPortraitMedic;
        private Label _traderPortraitMedicFallback;
        private VisualElement _traderPortraitTech;
        private Label _traderPortraitTechFallback;
        private VisualElement _traderPortraitQuartermaster;
        private Label _traderPortraitQuartermasterFallback;
        private readonly Dictionary<string, Button> _traderSelectButtons = new Dictionary<string, Button>(StringComparer.Ordinal);
        private readonly Dictionary<string, Action> _traderSelectHandlers = new Dictionary<string, Action>(StringComparer.Ordinal);
        private Label _traderOffersHeading;
        private Label _traderOffersRepHint;
        private VisualElement _traderOffersList;
        private Label _traderSellBonusHint;
        private VisualElement _traderSellList;

        // Tab 6: Crafting
        private Label _craftingWorkbenchPill;
        private Label _craftingMedbayPill;
        private Label _craftingStashCellsPill;
        private VisualElement _craftingFeedbackBanner;
        private Label _craftingFeedbackText;
        private VisualElement _craftingRecipeList;
        private VisualElement _craftingMaterialsSummary;
        private VisualElement _moddingWeaponPreview;

        // Tab 7: Character
        private Label _charProfileName;
        private Label _charStatusPill;
        private Label _charLevelLabel;
        private Label _charXpDetail;
        private VisualElement _charXpBarFill;
        private Label _charRaidsValue;
        private Label _charExtractedValue;
        private Label _charDiedValue;
        private Label _charSurvivalRateValue;
        private Label _charCrewBonusBadge;
        private VisualElement _charActiveBonusesList;
        private Label _charSkillPointsPill;
        private Button _charRespecButton;
        private VisualElement _charFeedbackBanner;
        private Label _charFeedbackText;
        private VisualElement _skillBranchStealth;
        private VisualElement _skillBranchCombat;
        private VisualElement _skillBranchTech;

        // Tab 8: Interactive Co-op Lobby
        private Label _coopModePill;
        private Label _coopPlayerCountPill;
        private VisualElement _coopFeedbackBanner;
        private Label _coopFeedbackText;
        private TextField _coopHostPortInput;
        private Button _coopHostStartButton;
        private Button _coopSessionStopButton;
        private TextField _coopJoinIpInput;
        private TextField _coopJoinPortInput;
        private Button _coopJoinButton;
        private VisualElement _coopSlotsRow;
        private Label _coopMissionSectorValue;
        private Label _coopMissionTodValue;
        private Button _coopReadyToggleButton;
        private Button _coopDeployButton;
        private CoopLobbyState _coopLobbyState;
        private string _coopFeedbackMessage = "Starte eine Freunde-Lobby als Listen-Server-Host oder tritt über Host-IP & Port einem bestehenden Trupp bei.";
        private bool _coopFeedbackIsWarning;

        // Presentation state
        private ProfileCatalogState _catalog;
        private HubRaidSession _session;
        private SectorCatalogConfig _sectorCatalog;
        private TraderCatalogConfig _traderCatalog;
        private BunkerAndCraftingConfig _bunkerConfig;
        private CrewAndSkillsConfig _crewAndSkillsConfig;
        private int _hubTreatmentCostCredits = 200;
        private bool _showMainMenu = true;
        private HubBunkerTab _activeTab = HubBunkerTab.Deploy;
        private StashFilterCategory _stashFilter = StashFilterCategory.All;
        private string _selectedSectorId = ProfileSaveRecord.DefaultSectorId;
        private string _selectedTraderId = "trader_medic";
        private string _pendingDeleteProfileId = string.Empty;
        private bool _takeMelee = true;
        private bool _takeFirearm = true;
        private int _ammoCount = 24;
        private bool _secureAntidote = true;
        private int _bandageCount = 1;
        private int _medkitCount = 0;
        private int _foodCount = 1;
        private int _waterCount = 1;
        private RaidTimeOfDayPreset _timeOfDayPreset = RaidTimeOfDayPreset.LateAutumnDay;
        private string _profileFeedbackMessage = "Profil auswählen oder neuen Namen eingeben.";
        private bool _profileFeedbackIsWarning;
        private string _saveStatusMessage = "PROFIL GESPEICHERT · BEREIT FÜR EINSATZ";
        private bool _saveStatusIsWarning;
        private string _traderFeedbackMessage = "Händler wählen, Waren kaufen oder Bergungsgut aus dem Stash verkaufen. Handelsumsatz steigert Ruf-Stufe 1–3.";
        private bool _traderFeedbackIsWarning;
        private string _bunkerFeedbackMessage = "Baue Stationen über Spieler-Stufe (XP) ODER Material + Credits auf Stufe 1–3 aus.";
        private bool _bunkerFeedbackIsWarning;
        private string _craftingFeedbackMessage = "Stelle Munition, Medizin, Gegenmittel und Fahrzeugteile direkt in dein 2D-Stash-Raster her.";
        private bool _craftingFeedbackIsWarning;
        private string _crewFeedbackMessage = "Rekrutiere bis zu 4 Spezialisten für permanente Hub- & Raid-Boni. Nach jedem Raid verbraucht die Crew Vorräte aus dem Stash.";
        private bool _crewFeedbackIsWarning;
        private string _characterFeedbackMessage = "Investiere Skillpunkte (1 SP pro Spieler-Stufe, ab Stufe 1) in 3 Disziplinen. Alle Boni wirken direkt im Hub und im Raid.";
        private bool _characterFeedbackIsWarning;

        public VisualElement Root { get; private set; }
        public bool IsMainMenuVisible => _showMainMenu;
        public bool IsHubVisible => !_showMainMenu;
        public HubBunkerTab ActiveTab => _activeTab;
        public string SelectedSectorId => _selectedSectorId;
        public string SelectedTraderId => _selectedTraderId;
        public RaidTimeOfDayPreset TimeOfDayPreset => _timeOfDayPreset;
        public StashFilterCategory ActiveStashFilter => _stashFilter;

        public Texture2D SectorMapTexture
        {
            get => sectorMapTexture;
            set { sectorMapTexture = value; ApplyStaticTextures(); UpdateMapCanvasAspect(); }
        }

        public Texture2D ZseEmblemTexture
        {
            get => zseEmblemTexture;
            set { zseEmblemTexture = value; ApplyStaticTextures(); }
        }

        public event Action<string> ProfileCreateRequested;
        public event Action<string> ProfileSelectRequested;
        public event Action<string> ProfileDeleteRequested;
        public event Action EnterHubRequested;
        public event Action ReturnToMainMenuRequested;
        public event Action<HubBunkerTab> TabChanged;
        public event Action<string> SectorSelected;
        public event Action<string, LoadoutSelection> StartRaidRequested;
        public event Action HubTreatmentRequested;
        public event Action ToggleTimeOfDayRequested;
        public event Action<LoadoutSelection> LoadoutChanged;
        public event Action UiClickFeedbackRequested;
        public event Action<string, string> TraderBuyRequested;
        public event Action<string, string, int> TraderSellRequested;
        public event Action<BunkerStationType> BunkerStationUpgradeRequested;
        public event Action VehicleUnlockRequested;
        public event Action<string> CraftRecipeRequested;
        public event Action<string> CrewHireRequested;
        public event Action<string> CrewDismissRequested;
        public event Action CrewResupplyRequested;
        public event Action<string> SkillAllocateRequested;
        public event Action SkillRespecRequested;
        public event Action<ushort> CoopHostStartRequested;
        public event Action<string, ushort> CoopJoinRequested;
        public event Action CoopStopSessionRequested;
        public event Action CoopReadyToggleRequested;
        public event Action<ulong> CoopKickRequested;
        public event Action CoopDeployRequested;

        private void Awake()
        {
            _panelRenderer = GetComponent<PanelRenderer>();
        }

        private void OnEnable()
        {
            if (_panelRenderer == null)
            {
                _panelRenderer = GetComponent<PanelRenderer>();
            }

            if (_panelRenderer != null)
            {
                _panelRenderer.RegisterUIReloadCallback(OnUIReloaded);
            }
        }

        private void OnDisable()
        {
            if (_panelRenderer != null)
            {
                _panelRenderer.UnregisterUIReloadCallback(OnUIReloaded);
            }

            UnbindStaticControls();
            Root = null;
            _lastReloadVersion = -1;
        }

        public void SetVisualTextures(
            Texture2D sectorMap,
            Texture2D emblem,
            Texture2D medicPortrait,
            Texture2D techPortrait,
            Texture2D quartermasterPortrait,
            Texture2D crowbarIcon,
            Texture2D pistolIcon,
            Texture2D ammoIcon,
            Texture2D antidoteIcon,
            Texture2D medkitIcon,
            Texture2D scrapIcon)
        {
            sectorMapTexture = sectorMap;
            zseEmblemTexture = emblem;
            traderMedicPortrait = medicPortrait;
            traderTechPortrait = techPortrait;
            traderQuartermasterPortrait = quartermasterPortrait;
            iconCrowbarTexture = crowbarIcon;
            iconPistolTexture = pistolIcon;
            iconAmmoTexture = ammoIcon;
            iconAntidoteTexture = antidoteIcon;
            iconMedkitTexture = medkitIcon;
            iconScrapTexture = scrapIcon;
            ApplyStaticTextures();
            UpdateMapCanvasAspect();
            RenderStashList();
        }

        public void SetAdditionalSurvivalIcons(Texture2D bandageIcon, Texture2D foodIcon, Texture2D waterIcon)
        {
            iconBandageTexture = bandageIcon;
            iconFoodTexture = foodIcon;
            iconWaterTexture = waterIcon;
            RenderLoadoutView();
        }

        public void SetAdditionalEconomyIcons(Texture2D vehiclePartsIcon, Texture2D medSuppliesIcon)
        {
            iconVehiclePartsTexture = vehiclePartsIcon;
            iconMedSuppliesTexture = medSuppliesIcon;
            ApplyStaticTextures();
            Render();
        }

        public void SelectTrader(string traderId)
        {
            if (string.IsNullOrWhiteSpace(traderId))
            {
                return;
            }

            _selectedTraderId = traderId.Trim();
            RenderTradersView();
        }

        public void SetTraderFeedback(string message, bool isWarning = false)
        {
            _traderFeedbackMessage = message ?? string.Empty;
            _traderFeedbackIsWarning = isWarning;
            RenderFeedbackBanner(_traderFeedbackBanner, _traderFeedbackText, _traderFeedbackMessage, _traderFeedbackIsWarning);
        }

        public void SetBunkerFeedback(string message, bool isWarning = false)
        {
            _bunkerFeedbackMessage = message ?? string.Empty;
            _bunkerFeedbackIsWarning = isWarning;
            RenderFeedbackBanner(_bunkerFeedbackBanner, _bunkerFeedbackText, _bunkerFeedbackMessage, _bunkerFeedbackIsWarning);
        }

        public void SetCraftingFeedback(string message, bool isWarning = false)
        {
            _craftingFeedbackMessage = message ?? string.Empty;
            _craftingFeedbackIsWarning = isWarning;
            RenderFeedbackBanner(_craftingFeedbackBanner, _craftingFeedbackText, _craftingFeedbackMessage, _craftingFeedbackIsWarning);
        }

        public void SetCrewFeedback(string message, bool isWarning = false)
        {
            _crewFeedbackMessage = message ?? string.Empty;
            _crewFeedbackIsWarning = isWarning;
            RenderFeedbackBanner(_crewFeedbackBanner, _crewFeedbackText, _crewFeedbackMessage, _crewFeedbackIsWarning);
        }

        public void SetCharacterFeedback(string message, bool isWarning = false)
        {
            _characterFeedbackMessage = message ?? string.Empty;
            _characterFeedbackIsWarning = isWarning;
            RenderFeedbackBanner(_charFeedbackBanner, _charFeedbackText, _characterFeedbackMessage, _characterFeedbackIsWarning);
        }

        public void SetCoopFeedback(string message, bool isWarning = false)
        {
            _coopFeedbackMessage = message ?? string.Empty;
            _coopFeedbackIsWarning = isWarning;
            RenderFeedbackBanner(_coopFeedbackBanner, _coopFeedbackText, _coopFeedbackMessage, _coopFeedbackIsWarning);
        }

        public void SetCoopLobbyState(CoopLobbyState lobbyState)
        {
            _coopLobbyState = lobbyState;
            RenderCoopView();
        }

        public LoadoutSelection GetSelectedLoadout()
        {
            return new LoadoutSelection(
                _takeMelee,
                _takeFirearm,
                _ammoCount,
                _secureAntidote,
                _bandageCount,
                _medkitCount,
                _foodCount,
                _waterCount);
        }

        private int _batchDepth;
        private bool _batchDirty;

        public void BeginBatchUpdate()
        {
            _batchDepth++;
        }

        public void EndBatchUpdate()
        {
            if (_batchDepth > 0)
            {
                _batchDepth--;
            }

            if (_batchDepth == 0 && _batchDirty)
            {
                _batchDirty = false;
                Render();
            }
        }

        public void SetSelectedLoadout(LoadoutSelection selection, bool notify = false)
        {
            _takeMelee = selection.TakeMelee;
            _takeFirearm = selection.TakeFirearm;
            _ammoCount = Math.Max(0, selection.AmmoCount);
            _secureAntidote = selection.PutAntidoteInSecureContainer;
            _bandageCount = Math.Max(0, selection.BandageCount);
            _medkitCount = Math.Max(0, selection.MedkitCount);
            _foodCount = Math.Max(0, selection.FoodCount);
            _waterCount = Math.Max(0, selection.WaterCount);
            ClampLoadoutToStash();
            Render();

            if (notify)
            {
                LoadoutChanged?.Invoke(GetSelectedLoadout());
            }
        }

        public void SetTimeOfDayPreset(RaidTimeOfDayPreset preset)
        {
            _timeOfDayPreset = preset;
            Render();
        }

        public void SetMainMenuVisible(bool showMainMenu)
        {
            _showMainMenu = showMainMenu;
            _pendingDeleteProfileId = string.Empty;
            Render();
        }

        public void SelectTab(HubBunkerTab tab, bool notify = true)
        {
            bool changed = _activeTab != tab;
            _activeTab = tab;
            if (_batchDepth > 0)
            {
                _batchDirty = true;
            }
            else
            {
                RenderTabsVisibility();
                RenderActiveTab();
                RenderFooter();
                if (_activeTab == HubBunkerTab.Deploy)
                {
                    UpdateMapCanvasAspect();
                }
            }

            if (changed && notify)
            {
                TabChanged?.Invoke(_activeTab);
            }
        }

        public void SelectSector(string sectorId, bool notify = true)
        {
            if (string.IsNullOrWhiteSpace(sectorId))
            {
                return;
            }

            string trimmed = sectorId.Trim();
            if (_sectorCatalog != null && _sectorCatalog.FindById(trimmed) == null)
            {
                return;
            }

            _selectedSectorId = trimmed;
            if (_batchDepth > 0)
            {
                _batchDirty = true;
            }
            else
            {
                if (_activeTab == HubBunkerTab.Deploy) RenderDeployView();
                else if (_activeTab == HubBunkerTab.Loadout) RenderLoadoutView();
                RenderFooter();
            }

            if (notify)
            {
                SectorSelected?.Invoke(_selectedSectorId);
            }
        }

        public void SetStashFilter(StashFilterCategory filter)
        {
            _stashFilter = filter;
            RenderStashFilterPills();
            RenderStashList();
        }

        public void SetProfileFeedback(string message, bool isWarning = false)
        {
            _profileFeedbackMessage = message ?? string.Empty;
            _profileFeedbackIsWarning = isWarning;
            RenderProfileFeedback();
        }

        public void SetSaveStatusText(string message, bool isWarning = false)
        {
            _saveStatusMessage = message ?? string.Empty;
            _saveStatusIsWarning = isWarning;
            RenderFooter();
        }

        public void ApplyState(
            ProfileCatalogState catalog,
            HubRaidSession session,
            SectorCatalogConfig sectorCatalog,
            int hubTreatmentCostCredits = 200,
            TraderCatalogConfig traderCatalog = null,
            BunkerAndCraftingConfig bunkerConfig = null,
            CrewAndSkillsConfig crewAndSkillsConfig = null,
            CoopLobbyState coopLobbyState = null)
        {
            _catalog = catalog;
            _session = session;
            _sectorCatalog = sectorCatalog ?? SectorCatalogConfig.Default();
            _traderCatalog = traderCatalog ?? TraderCatalogConfig.Default();
            _bunkerConfig = bunkerConfig ?? BunkerAndCraftingConfig.Default();
            _crewAndSkillsConfig = crewAndSkillsConfig
                ?? (session != null ? session.CrewAndSkillsConfig : null)
                ?? CrewAndSkillsConfig.Default();
            if (coopLobbyState != null)
            {
                _coopLobbyState = coopLobbyState;
            }
            _hubTreatmentCostCredits = Math.Max(0, hubTreatmentCostCredits);

            if (_traderCatalog.FindById(_selectedTraderId) == null && _traderCatalog.Traders.Count > 0)
            {
                _selectedTraderId = _traderCatalog.Traders[0].TraderId;
            }

            ProfileSaveRecord active = _catalog != null ? _catalog.ActiveProfile : null;
            if (active != null && !string.IsNullOrWhiteSpace(active.SelectedSectorId))
            {
                if (_sectorCatalog.FindById(active.SelectedSectorId) != null)
                {
                    _selectedSectorId = active.SelectedSectorId;
                }
            }

            if (_sectorCatalog.FindById(_selectedSectorId) == null && _sectorCatalog.Sectors.Count > 0)
            {
                _selectedSectorId = _sectorCatalog.Sectors[0].SectorId;
            }

            ClampLoadoutToStash();
            Render();
        }

        public void ResetPreviewState()
        {
            ItemsAndLoadoutsConfig itemsConfig = ItemsAndLoadoutsConfig.Default();
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord profile = catalog.CreateProfile("Philipp", itemsConfig, new DateTime(2026, 12, 15, 16, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(profile, itemsConfig);
            LoadoutSelection def = itemsConfig.CreateDefaultLoadoutSelection();
            _takeMelee = def.TakeMelee;
            _takeFirearm = def.TakeFirearm;
            _ammoCount = def.AmmoCount;
            _secureAntidote = def.PutAntidoteInSecureContainer;
            _bandageCount = def.BandageCount;
            _medkitCount = def.MedkitCount;
            _foodCount = def.FoodCount;
            _waterCount = def.WaterCount;
            _timeOfDayPreset = profile.PreferredTimeOfDay;
            _selectedSectorId = profile.SelectedSectorId;
            ApplyState(catalog, session, SectorCatalogConfig.Default(), hubTreatmentCostCredits: 200);
        }

        private void OnUIReloaded(PanelRenderer renderer, VisualElement rootElement, int version)
        {
            if (version == _lastReloadVersion)
            {
                return;
            }

            UnbindStaticControls();
            _lastReloadVersion = version;
            Root = rootElement;
            if (Root == null)
            {
                return;
            }

            QueryElements();
            BindStaticControls();
            ApplyStaticTextures();
            Render();
            UpdateMapCanvasAspect();
        }

        private void QueryElements()
        {
            _mainMenuScreen = Root.Q("main-menu-screen");
            _hubShell = Root.Q("hub-shell");

            _menuEmblem = Root.Q("menu-emblem");
            _menuEmblemFallback = Root.Q<Label>("menu-emblem-fallback");
            _menuProfileCount = Root.Q<Label>("menu-profile-count");
            _profileList = Root.Q("profile-list");
            _profileNameInput = Root.Q<TextField>("profile-name-input");
            _profileCreateButton = Root.Q<Button>("profile-create-button");
            _profileFeedbackLabel = Root.Q<Label>("profile-feedback-label");
            _enterHubButton = Root.Q<Button>("enter-hub-button");
            _menuActiveProfileHint = Root.Q<Label>("menu-active-profile-hint");

            _hubEmblem = Root.Q("hub-emblem");
            _hubEmblemFallback = Root.Q<Label>("hub-emblem-fallback");
            _hubProfileName = Root.Q<Label>("hub-profile-name");
            _returnMainMenuButton = Root.Q<Button>("return-main-menu-button");
            _hubInfectionPill = Root.Q<Button>("hub-infection-pill");
            _hubCreditsValue = Root.Q<Label>("hub-credits-value");
            _hubXpValue = Root.Q<Label>("hub-xp-value");
            _hubRaidsValue = Root.Q<Label>("hub-raids-value");
            _footerDeploymentSummary = Root.Q<Label>("footer-deployment-summary");
            _footerSaveStatus = Root.Q<Label>("footer-save-status");
            _footerQuickDeployButton = Root.Q<Button>("footer-quick-deploy-button");

            _tabButtons.Clear();
            _tabViews.Clear();
            RegisterTabElements(HubBunkerTab.Deploy, "tab-deploy", "view-deploy");
            RegisterTabElements(HubBunkerTab.Loadout, "tab-loadout", "view-loadout");
            RegisterTabElements(HubBunkerTab.Bunker, "tab-bunker", "view-bunker");
            RegisterTabElements(HubBunkerTab.Crew, "tab-crew", "view-crew");
            RegisterTabElements(HubBunkerTab.Traders, "tab-traders", "view-traders");
            RegisterTabElements(HubBunkerTab.Crafting, "tab-crafting", "view-crafting");
            RegisterTabElements(HubBunkerTab.Character, "tab-character", "view-character");
            RegisterTabElements(HubBunkerTab.Coop, "tab-coop", "view-coop");

            _sectorMapFrame = Root.Q("sector-map-frame");
            _sectorMapCanvas = Root.Q("sector-map-canvas");
            _mapHomebaseMarker = Root.Q("map-homebase-marker");
            _mapHomebaseLabel = Root.Q<Label>("map-homebase-label");
            _mapEastStrip = Root.Q<Label>("map-east-strip");
            _sectorPinsLayer = Root.Q("sector-pins-layer");
            _deploySectorCode = Root.Q<Label>("deploy-sector-code");
            _deployTransportBadge = Root.Q<Label>("deploy-transport-badge");
            _deployStatusBadge = Root.Q<Label>("deploy-status-badge");
            _deploySectorName = Root.Q<Label>("deploy-sector-name");
            _deploySectorSubtitle = Root.Q<Label>("deploy-sector-subtitle");
            _deploySectorDescription = Root.Q<Label>("deploy-sector-description");
            _deployRiskLabel = Root.Q<Label>("deploy-risk-label");
            for (int i = 0; i < 5; i++)
            {
                _riskBars[i] = Root.Q(string.Format(CultureInfo.InvariantCulture, "risk-bar-{0}", i + 1));
            }
            _deployTempoValue = Root.Q<Label>("deploy-tempo-value");
            _deployAccessValue = Root.Q<Label>("deploy-access-value");
            _deployLootValue = Root.Q<Label>("deploy-loot-value");
            _deployExfilValue = Root.Q<Label>("deploy-exfil-value");
            _deployTodHint = Root.Q<Label>("deploy-tod-hint");
            _deployTimeOfDayButton = Root.Q<Button>("deploy-timeofday-button");
            _deployEditLoadoutButton = Root.Q<Button>("deploy-edit-loadout-button");
            _deployLoadoutSummary = Root.Q<Label>("deploy-loadout-summary");
            _deployBlockerBanner = Root.Q("deploy-blocker-banner");
            _deployBlockerTitle = Root.Q<Label>("deploy-blocker-title");
            _deployBlockerText = Root.Q<Label>("deploy-blocker-text");
            _deployStartRaidButton = Root.Q<Button>("deploy-start-raid-button");

            _loadoutStashSummary = Root.Q<Label>("loadout-stash-summary");
            _stashFilterButtons.Clear();
            RegisterFilterButton(StashFilterCategory.All, "stash-filter-all");
            RegisterFilterButton(StashFilterCategory.Weapons, "stash-filter-weapons");
            RegisterFilterButton(StashFilterCategory.Ammo, "stash-filter-ammo");
            RegisterFilterButton(StashFilterCategory.Meds, "stash-filter-meds");
            RegisterFilterButton(StashFilterCategory.Loot, "stash-filter-loot");
            _stashList = Root.Q("stash-list");
            _hubStashGridFrame = Root.Q("hub-stash-grid-frame");
            _stashCapacityValue = Root.Q<Label>("stash-capacity-value");
            _stashCapacityFill = Root.Q("stash-capacity-fill");
            _hubBackpackGridFrame = Root.Q("hub-backpack-grid-frame");
            _hubBackpackCellsValue = Root.Q<Label>("hub-backpack-cells-value");
            _hubSecureGridFrame = Root.Q("hub-secure-grid-frame");
            _hubSecureCellsValue = Root.Q<Label>("hub-secure-cells-value");
            _slotMelee = Root.Q("slot-melee");
            _slotMeleeIcon = Root.Q("slot-melee-icon");
            _slotMeleeValue = Root.Q<Label>("slot-melee-value");
            _slotFirearm = Root.Q("slot-firearm");
            _slotFirearmIcon = Root.Q("slot-firearm-icon");
            _slotFirearmValue = Root.Q<Label>("slot-firearm-value");
            _statNoiseValue = Root.Q<Label>("stat-noise-value");
            _statWeightValue = Root.Q<Label>("stat-weight-value");
            _loadoutSectorPill = Root.Q<Label>("loadout-sector-pill");
            _hubInfectionBanner = Root.Q("hub-infection-banner");
            _hubInfectionDetail = Root.Q<Label>("hub-infection-detail");
            _hubTreatButton = Root.Q<Button>("hub-treat-button");
            _loadoutIconMelee = Root.Q("loadout-icon-melee");
            _loadoutIconFirearm = Root.Q("loadout-icon-firearm");
            _loadoutIconAmmo = Root.Q("loadout-icon-ammo");
            _loadoutIconAntidote = Root.Q("loadout-icon-antidote");
            _toggleMeleeButton = Root.Q<Button>("toggle-melee-button");
            _toggleFirearmButton = Root.Q<Button>("toggle-firearm-button");
            _ammoAvailSub = Root.Q<Label>("ammo-avail-sub");
            _ammoMinusButton = Root.Q<Button>("ammo-minus-button");
            _ammoCountValue = Root.Q<Label>("ammo-count-value");
            _ammoPlusButton = Root.Q<Button>("ammo-plus-button");
            _toggleSecureAntidoteButton = Root.Q<Button>("toggle-secure-antidote-button");
            _toggleTimeOfDayButton = Root.Q<Button>("toggle-timeofday-button");
            _loadoutToMapButton = Root.Q<Button>("loadout-to-map-button");
            _loadoutStartRaidButton = Root.Q<Button>("loadout-start-raid-button");

            _bunkerPlayerLevelPill = Root.Q<Label>("bunker-player-level-pill");
            _bunkerActiveCount = Root.Q<Label>("bunker-active-count");
            _bunkerVehiclePill = Root.Q<Label>("bunker-vehicle-pill");
            _bunkerFeedbackBanner = Root.Q("bunker-feedback-banner");
            _bunkerFeedbackText = Root.Q<Label>("bunker-feedback-text");
            _bunkerWorkbenchLevel = Root.Q<Label>("bunker-workbench-level");
            _bunkerWorkbenchBars = Root.Q("bunker-workbench-bars");
            _bunkerWorkbenchBonus = Root.Q<Label>("bunker-workbench-bonus");
            _bunkerWorkbenchReq = Root.Q<Label>("bunker-workbench-req");
            _bunkerUpgradeWorkbenchBtn = Root.Q<Button>("bunker-upgrade-workbench-btn");
            _bunkerMedbayLevel = Root.Q<Label>("bunker-medbay-level");
            _bunkerMedbayBars = Root.Q("bunker-medbay-bars");
            _bunkerMedbayBonus = Root.Q<Label>("bunker-medbay-bonus");
            _bunkerMedbayReq = Root.Q<Label>("bunker-medbay-req");
            _bunkerMedbayStatus = Root.Q<Label>("bunker-medbay-status");
            _bunkerMedbayTreatButton = Root.Q<Button>("bunker-medbay-treat-button");
            _bunkerUpgradeMedbayBtn = Root.Q<Button>("bunker-upgrade-medbay-btn");
            _bunkerGarageLevel = Root.Q<Label>("bunker-garage-level");
            _bunkerGarageBars = Root.Q("bunker-garage-bars");
            _bunkerGarageBonus = Root.Q<Label>("bunker-garage-bonus");
            _bunkerGarageReq = Root.Q<Label>("bunker-garage-req");
            _bunkerUpgradeGarageBtn = Root.Q<Button>("bunker-upgrade-garage-btn");
            _bunkerVehiclePanel = Root.Q("bunker-vehicle-panel");
            _bunkerVehicleTitle = Root.Q<Label>("bunker-vehicle-title");
            _bunkerVehicleStatusPill = Root.Q<Label>("bunker-vehicle-status-pill");
            _bunkerVehicleIcon = Root.Q("bunker-vehicle-icon");
            _bunkerVehicleDesc = Root.Q<Label>("bunker-vehicle-desc");
            _bunkerVehicleReqsList = Root.Q("bunker-vehicle-reqs-list");
            _bunkerUnlockVehicleBtn = Root.Q<Button>("bunker-unlock-vehicle-btn");

            _crewCountPill = Root.Q<Label>("crew-count-pill");
            _crewSupplyStatusPill = Root.Q<Label>("crew-supply-status-pill");
            _crewUpkeepPill = Root.Q<Label>("crew-upkeep-pill");
            _crewSupplyStrip = Root.Q("crew-supply-strip");
            _crewStockFoodIcon = Root.Q("crew-stock-food-icon");
            _crewStockFoodValue = Root.Q<Label>("crew-stock-food-value");
            _crewStockWaterIcon = Root.Q("crew-stock-water-icon");
            _crewStockWaterValue = Root.Q<Label>("crew-stock-water-value");
            _crewCookSavingsPill = Root.Q<Label>("crew-cook-savings-pill");
            _crewResupplyButton = Root.Q<Button>("crew-resupply-button");
            _crewFeedbackBanner = Root.Q("crew-feedback-banner");
            _crewFeedbackText = Root.Q<Label>("crew-feedback-text");
            _crewRolesRowTop = Root.Q("crew-roles-row-top");
            _crewRolesRowBottom = Root.Q("crew-roles-row-bottom");

            _traderCreditsPill = Root.Q<Label>("trader-credits-pill");
            _traderStashCellsPill = Root.Q<Label>("trader-stash-cells-pill");
            _traderFeedbackBanner = Root.Q("trader-feedback-banner");
            _traderFeedbackText = Root.Q<Label>("trader-feedback-text");
            _traderPortraitMedic = Root.Q("trader-portrait-medic");
            _traderPortraitMedicFallback = Root.Q<Label>("trader-portrait-medic-fallback");
            _traderPortraitTech = Root.Q("trader-portrait-tech");
            _traderPortraitTechFallback = Root.Q<Label>("trader-portrait-tech-fallback");
            _traderPortraitQuartermaster = Root.Q("trader-portrait-quartermaster");
            _traderPortraitQuartermasterFallback = Root.Q<Label>("trader-portrait-quartermaster-fallback");
            _traderSelectButtons.Clear();
            RegisterTraderSelectButton("trader_medic");
            RegisterTraderSelectButton("trader_tech");
            RegisterTraderSelectButton("trader_quartermaster");
            _traderOffersHeading = Root.Q<Label>("trader-offers-heading");
            _traderOffersRepHint = Root.Q<Label>("trader-offers-rep-hint");
            _traderOffersList = Root.Q("trader-offers-list");
            _traderSellBonusHint = Root.Q<Label>("trader-sell-bonus-hint");
            _traderSellList = Root.Q("trader-sell-list");

            _craftingWorkbenchPill = Root.Q<Label>("crafting-workbench-pill");
            _craftingMedbayPill = Root.Q<Label>("crafting-medbay-pill");
            _craftingStashCellsPill = Root.Q<Label>("crafting-stash-cells-pill");
            _craftingFeedbackBanner = Root.Q("crafting-feedback-banner");
            _craftingFeedbackText = Root.Q<Label>("crafting-feedback-text");
            _craftingRecipeList = Root.Q("crafting-recipe-list");
            _craftingMaterialsSummary = Root.Q("crafting-materials-summary");
            _moddingWeaponPreview = Root.Q("modding-weapon-preview");

            _charProfileName = Root.Q<Label>("char-profile-name");
            _charStatusPill = Root.Q<Label>("char-status-pill");
            _charLevelLabel = Root.Q<Label>("char-level-label");
            _charXpDetail = Root.Q<Label>("char-xp-detail");
            _charXpBarFill = Root.Q("char-xp-bar-fill");
            _charRaidsValue = Root.Q<Label>("char-raids-value");
            _charExtractedValue = Root.Q<Label>("char-extracted-value");
            _charDiedValue = Root.Q<Label>("char-died-value");
            _charSurvivalRateValue = Root.Q<Label>("char-survival-rate-value");
            _charCrewBonusBadge = Root.Q<Label>("char-crew-bonus-badge");
            _charActiveBonusesList = Root.Q("char-active-bonuses-list");
            _charSkillPointsPill = Root.Q<Label>("char-skillpoints-pill");
            _charRespecButton = Root.Q<Button>("char-respec-button");
            _charFeedbackBanner = Root.Q("char-feedback-banner");
            _charFeedbackText = Root.Q<Label>("char-feedback-text");
            _skillBranchStealth = Root.Q("skill-branch-stealth");
            _skillBranchCombat = Root.Q("skill-branch-combat");
            _skillBranchTech = Root.Q("skill-branch-tech");

            _coopModePill = Root.Q<Label>("coop-mode-pill");
            _coopPlayerCountPill = Root.Q<Label>("coop-player-count-pill");
            _coopFeedbackBanner = Root.Q("coop-feedback-banner");
            _coopFeedbackText = Root.Q<Label>("coop-feedback-text");
            _coopHostPortInput = Root.Q<TextField>("coop-host-port-input");
            _coopHostStartButton = Root.Q<Button>("coop-host-start-button");
            _coopSessionStopButton = Root.Q<Button>("coop-session-stop-button");
            _coopJoinIpInput = Root.Q<TextField>("coop-join-ip-input");
            _coopJoinPortInput = Root.Q<TextField>("coop-join-port-input");
            _coopJoinButton = Root.Q<Button>("coop-join-button");
            _coopSlotsRow = Root.Q("coop-slots-row");
            _coopMissionSectorValue = Root.Q<Label>("coop-mission-sector-value");
            _coopMissionTodValue = Root.Q<Label>("coop-mission-tod-value");
            _coopReadyToggleButton = Root.Q<Button>("coop-ready-toggle-button");
            _coopDeployButton = Root.Q<Button>("coop-deploy-button");
        }

        private void RegisterTabElements(HubBunkerTab tab, string buttonName, string viewName)
        {
            Button btn = Root.Q<Button>(buttonName);
            VisualElement view = Root.Q(viewName);
            if (btn != null) _tabButtons[tab] = btn;
            if (view != null) _tabViews[tab] = view;
        }

        private void RegisterFilterButton(StashFilterCategory category, string buttonName)
        {
            Button btn = Root.Q<Button>(buttonName);
            if (btn != null) _stashFilterButtons[category] = btn;
        }

        private void RegisterTraderSelectButton(string traderId)
        {
            Button btn = Root.Q<Button>("trader-select-" + traderId);
            if (btn != null) _traderSelectButtons[traderId] = btn;
        }

        private void BindStaticControls()
        {
            if (_profileCreateButton != null) _profileCreateButton.clicked += HandleCreateProfile;
            if (_enterHubButton != null) _enterHubButton.clicked += HandleEnterHub;
            if (_returnMainMenuButton != null) _returnMainMenuButton.clicked += HandleReturnToMainMenu;
            if (_hubInfectionPill != null) _hubInfectionPill.clicked += HandleJumpToMedbay;
            if (_footerQuickDeployButton != null) _footerQuickDeployButton.clicked += HandleQuickDeploy;
            if (_deployTimeOfDayButton != null) _deployTimeOfDayButton.clicked += HandleToggleTimeOfDay;
            if (_deployEditLoadoutButton != null) _deployEditLoadoutButton.clicked += HandleJumpToLoadout;
            if (_deployStartRaidButton != null) _deployStartRaidButton.clicked += HandleStartRaid;
            if (_hubTreatButton != null) _hubTreatButton.clicked += HandleHubTreat;
            if (_bunkerMedbayTreatButton != null) _bunkerMedbayTreatButton.clicked += HandleHubTreat;
            if (_toggleMeleeButton != null) _toggleMeleeButton.clicked += HandleToggleMelee;
            if (_toggleFirearmButton != null) _toggleFirearmButton.clicked += HandleToggleFirearm;
            if (_ammoMinusButton != null) _ammoMinusButton.clicked += HandleAmmoMinus;
            if (_ammoPlusButton != null) _ammoPlusButton.clicked += HandleAmmoPlus;
            if (_toggleSecureAntidoteButton != null) _toggleSecureAntidoteButton.clicked += HandleToggleSecureAntidote;
            if (_toggleTimeOfDayButton != null) _toggleTimeOfDayButton.clicked += HandleToggleTimeOfDay;
            if (_loadoutToMapButton != null) _loadoutToMapButton.clicked += HandleJumpToDeploy;
            if (_loadoutStartRaidButton != null) _loadoutStartRaidButton.clicked += HandleStartRaid;
            if (_bunkerUpgradeWorkbenchBtn != null) _bunkerUpgradeWorkbenchBtn.clicked += HandleUpgradeWorkbench;
            if (_bunkerUpgradeMedbayBtn != null) _bunkerUpgradeMedbayBtn.clicked += HandleUpgradeMedbay;
            if (_bunkerUpgradeGarageBtn != null) _bunkerUpgradeGarageBtn.clicked += HandleUpgradeGarage;
            if (_bunkerUnlockVehicleBtn != null) _bunkerUnlockVehicleBtn.clicked += HandleUnlockVehicle;
            if (_crewResupplyButton != null) _crewResupplyButton.clicked += HandleCrewResupply;
            if (_charRespecButton != null) _charRespecButton.clicked += HandleSkillRespec;
            if (_coopHostStartButton != null) _coopHostStartButton.clicked += HandleCoopHostStart;
            if (_coopSessionStopButton != null) _coopSessionStopButton.clicked += HandleCoopStopSession;
            if (_coopJoinButton != null) _coopJoinButton.clicked += HandleCoopJoin;
            if (_coopReadyToggleButton != null) _coopReadyToggleButton.clicked += HandleCoopReadyToggle;
            if (_coopDeployButton != null) _coopDeployButton.clicked += HandleCoopDeploy;

            _traderSelectHandlers.Clear();
            foreach (KeyValuePair<string, Button> pair in _traderSelectButtons)
            {
                string capturedTraderId = pair.Key;
                Action handler = () =>
                {
                    EmitClickFeedback();
                    SelectTrader(capturedTraderId);
                };
                _traderSelectHandlers[capturedTraderId] = handler;
                pair.Value.clicked += handler;
            }

            if (_sectorMapFrame != null)
            {
                _sectorMapFrame.RegisterCallback<GeometryChangedEvent>(OnMapFrameGeometryChanged);
            }

            _tabClickHandlers.Clear();
            foreach (KeyValuePair<HubBunkerTab, Button> pair in _tabButtons)
            {
                HubBunkerTab captured = pair.Key;
                Action handler = () =>
                {
                    EmitClickFeedback();
                    SelectTab(captured, notify: true);
                };
                _tabClickHandlers[captured] = handler;
                pair.Value.clicked += handler;
            }

            _stashFilterHandlers.Clear();
            foreach (KeyValuePair<StashFilterCategory, Button> pair in _stashFilterButtons)
            {
                StashFilterCategory captured = pair.Key;
                Action handler = () =>
                {
                    EmitClickFeedback();
                    SetStashFilter(captured);
                };
                _stashFilterHandlers[captured] = handler;
                pair.Value.clicked += handler;
            }
        }

        private void UnbindStaticControls()
        {
            if (_profileCreateButton != null) _profileCreateButton.clicked -= HandleCreateProfile;
            if (_enterHubButton != null) _enterHubButton.clicked -= HandleEnterHub;
            if (_returnMainMenuButton != null) _returnMainMenuButton.clicked -= HandleReturnToMainMenu;
            if (_hubInfectionPill != null) _hubInfectionPill.clicked -= HandleJumpToMedbay;
            if (_footerQuickDeployButton != null) _footerQuickDeployButton.clicked -= HandleQuickDeploy;
            if (_deployTimeOfDayButton != null) _deployTimeOfDayButton.clicked -= HandleToggleTimeOfDay;
            if (_deployEditLoadoutButton != null) _deployEditLoadoutButton.clicked -= HandleJumpToLoadout;
            if (_deployStartRaidButton != null) _deployStartRaidButton.clicked -= HandleStartRaid;
            if (_hubTreatButton != null) _hubTreatButton.clicked -= HandleHubTreat;
            if (_bunkerMedbayTreatButton != null) _bunkerMedbayTreatButton.clicked -= HandleHubTreat;
            if (_toggleMeleeButton != null) _toggleMeleeButton.clicked -= HandleToggleMelee;
            if (_toggleFirearmButton != null) _toggleFirearmButton.clicked -= HandleToggleFirearm;
            if (_ammoMinusButton != null) _ammoMinusButton.clicked -= HandleAmmoMinus;
            if (_ammoPlusButton != null) _ammoPlusButton.clicked -= HandleAmmoPlus;
            if (_toggleSecureAntidoteButton != null) _toggleSecureAntidoteButton.clicked -= HandleToggleSecureAntidote;
            if (_toggleTimeOfDayButton != null) _toggleTimeOfDayButton.clicked -= HandleToggleTimeOfDay;
            if (_loadoutToMapButton != null) _loadoutToMapButton.clicked -= HandleJumpToDeploy;
            if (_loadoutStartRaidButton != null) _loadoutStartRaidButton.clicked -= HandleStartRaid;
            if (_bunkerUpgradeWorkbenchBtn != null) _bunkerUpgradeWorkbenchBtn.clicked -= HandleUpgradeWorkbench;
            if (_bunkerUpgradeMedbayBtn != null) _bunkerUpgradeMedbayBtn.clicked -= HandleUpgradeMedbay;
            if (_bunkerUpgradeGarageBtn != null) _bunkerUpgradeGarageBtn.clicked -= HandleUpgradeGarage;
            if (_bunkerUnlockVehicleBtn != null) _bunkerUnlockVehicleBtn.clicked -= HandleUnlockVehicle;
            if (_crewResupplyButton != null) _crewResupplyButton.clicked -= HandleCrewResupply;
            if (_charRespecButton != null) _charRespecButton.clicked -= HandleSkillRespec;
            if (_coopHostStartButton != null) _coopHostStartButton.clicked -= HandleCoopHostStart;
            if (_coopSessionStopButton != null) _coopSessionStopButton.clicked -= HandleCoopStopSession;
            if (_coopJoinButton != null) _coopJoinButton.clicked -= HandleCoopJoin;
            if (_coopReadyToggleButton != null) _coopReadyToggleButton.clicked -= HandleCoopReadyToggle;
            if (_coopDeployButton != null) _coopDeployButton.clicked -= HandleCoopDeploy;

            foreach (KeyValuePair<string, Action> pair in _traderSelectHandlers)
            {
                if (_traderSelectButtons.TryGetValue(pair.Key, out Button btn) && btn != null)
                {
                    btn.clicked -= pair.Value;
                }
            }
            _traderSelectHandlers.Clear();

            if (_sectorMapFrame != null)
            {
                _sectorMapFrame.UnregisterCallback<GeometryChangedEvent>(OnMapFrameGeometryChanged);
            }

            foreach (KeyValuePair<HubBunkerTab, Action> pair in _tabClickHandlers)
            {
                if (_tabButtons.TryGetValue(pair.Key, out Button btn) && btn != null)
                {
                    btn.clicked -= pair.Value;
                }
            }
            _tabClickHandlers.Clear();

            foreach (KeyValuePair<StashFilterCategory, Action> pair in _stashFilterHandlers)
            {
                if (_stashFilterButtons.TryGetValue(pair.Key, out Button btn) && btn != null)
                {
                    btn.clicked -= pair.Value;
                }
            }
            _stashFilterHandlers.Clear();
        }

        private void OnMapFrameGeometryChanged(GeometryChangedEvent evt)
        {
            UpdateMapCanvasAspect();
        }

        private void UpdateMapCanvasAspect()
        {
            if (_sectorMapFrame == null || _sectorMapCanvas == null)
            {
                return;
            }

            float frameWidth = _sectorMapFrame.contentRect.width;
            float frameHeight = _sectorMapFrame.contentRect.height;
            if (frameWidth <= 1f || frameHeight <= 1f)
            {
                return;
            }

            float targetAspect = sectorMapTexture != null && sectorMapTexture.height > 0
                ? (float)sectorMapTexture.width / sectorMapTexture.height
                : DefaultMapAspect;

            float frameAspect = frameWidth / frameHeight;
            float canvasW;
            float canvasH;
            if (frameAspect > targetAspect)
            {
                canvasH = frameHeight;
                canvasW = frameHeight * targetAspect;
            }
            else
            {
                canvasW = frameWidth;
                canvasH = frameWidth / targetAspect;
            }

            _sectorMapCanvas.style.width = canvasW;
            _sectorMapCanvas.style.height = canvasH;
        }

        private void ApplyStaticTextures()
        {
            if (Root == null)
            {
                return;
            }

            ApplyTextureWithFallback(_menuEmblem, _menuEmblemFallback, zseEmblemTexture);
            ApplyTextureWithFallback(_hubEmblem, _hubEmblemFallback, zseEmblemTexture);
            ApplyTexture(_sectorMapCanvas, sectorMapTexture);

            ApplyTextureWithFallback(_traderPortraitMedic, _traderPortraitMedicFallback, traderMedicPortrait);
            ApplyTextureWithFallback(_traderPortraitTech, _traderPortraitTechFallback, traderTechPortrait);
            ApplyTextureWithFallback(_traderPortraitQuartermaster, _traderPortraitQuartermasterFallback, traderQuartermasterPortrait);

            ApplyTexture(_loadoutIconMelee, iconCrowbarTexture);
            ApplyTexture(_loadoutIconFirearm, iconPistolTexture);
            ApplyTexture(_loadoutIconAmmo, iconAmmoTexture);
            ApplyTexture(_loadoutIconAntidote, iconAntidoteTexture);
            ApplyTexture(_slotMeleeIcon, iconCrowbarTexture);
            ApplyTexture(_slotFirearmIcon, iconPistolTexture);
            ApplyTexture(_bunkerVehicleIcon, iconVehiclePartsTexture != null ? iconVehiclePartsTexture : iconScrapTexture);
            ApplyTexture(_moddingWeaponPreview, iconPistolTexture);
            ApplyTexture(_crewStockFoodIcon, iconFoodTexture != null ? iconFoodTexture : iconScrapTexture);
            ApplyTexture(_crewStockWaterIcon, iconWaterTexture != null ? iconWaterTexture : iconScrapTexture);
        }

        private void HandleCreateProfile()
        {
            EmitClickFeedback();
            _pendingDeleteProfileId = string.Empty;
            string rawName = _profileNameInput != null ? _profileNameInput.value : string.Empty;
            string trimmed = string.IsNullOrWhiteSpace(rawName) ? string.Empty : rawName.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                SetProfileFeedback("Bitte gib einen Profilnamen ein.", isWarning: true);
                return;
            }

            if (_profileNameInput != null)
            {
                _profileNameInput.SetValueWithoutNotify(string.Empty);
            }

            SetProfileFeedback(string.Format(CultureInfo.InvariantCulture, "Profil '{0}' wird angelegt...", trimmed), isWarning: false);
            ProfileCreateRequested?.Invoke(trimmed);
        }

        private void HandleEnterHub()
        {
            EmitClickFeedback();
            _pendingDeleteProfileId = string.Empty;
            EnterHubRequested?.Invoke();
        }

        private void HandleReturnToMainMenu()
        {
            EmitClickFeedback();
            _pendingDeleteProfileId = string.Empty;
            ReturnToMainMenuRequested?.Invoke();
        }

        private void HandleJumpToMedbay()
        {
            EmitClickFeedback();
            SelectTab(HubBunkerTab.Bunker, notify: true);
        }

        private void HandleJumpToLoadout()
        {
            EmitClickFeedback();
            SelectTab(HubBunkerTab.Loadout, notify: true);
        }

        private void HandleJumpToDeploy()
        {
            EmitClickFeedback();
            SelectTab(HubBunkerTab.Deploy, notify: true);
        }

        private void HandleQuickDeploy()
        {
            EmitClickFeedback();
            SectorDeployCheck deployCheck = EvaluateCurrentSectorDeployment();
            if (deployCheck.CanDeploy)
            {
                StartRaidRequested?.Invoke(_selectedSectorId, GetSelectedLoadout());
            }
            else
            {
                SelectTab(HubBunkerTab.Deploy, notify: true);
            }
        }

        private void HandleStartRaid()
        {
            EmitClickFeedback();
            SectorDeployCheck deployCheck = EvaluateCurrentSectorDeployment();
            if (!deployCheck.CanDeploy)
            {
                return;
            }

            StartRaidRequested?.Invoke(_selectedSectorId, GetSelectedLoadout());
        }

        private void HandleHubTreat()
        {
            EmitClickFeedback();
            HubTreatmentRequested?.Invoke();
        }

        private void HandleUpgradeWorkbench()
        {
            EmitClickFeedback();
            BunkerStationUpgradeRequested?.Invoke(BunkerStationType.Workbench);
        }

        private void HandleUpgradeMedbay()
        {
            EmitClickFeedback();
            BunkerStationUpgradeRequested?.Invoke(BunkerStationType.Medbay);
        }

        private void HandleUpgradeGarage()
        {
            EmitClickFeedback();
            BunkerStationUpgradeRequested?.Invoke(BunkerStationType.Garage);
        }

        private void HandleUnlockVehicle()
        {
            EmitClickFeedback();
            VehicleUnlockRequested?.Invoke();
        }

        private void HandleCrewResupply()
        {
            EmitClickFeedback();
            CrewResupplyRequested?.Invoke();
        }

        private void HandleSkillRespec()
        {
            EmitClickFeedback();
            SkillRespecRequested?.Invoke();
        }

        private void HandleCoopHostStart()
        {
            EmitClickFeedback();
            string rawPort = _coopHostPortInput != null ? _coopHostPortInput.value : "7777";
            string err = string.Empty;
            if (!int.TryParse(rawPort, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedPort) ||
                !CoopLobbyState.TryValidateEndpoint(CoopLobbyState.DefaultAddress, parsedPort, out _, out ushort validPort, out err))
            {
                SetCoopFeedback(string.IsNullOrEmpty(err) ? "Bitte gültigen Host-Port (1024–65535, nicht 7979) eingeben." : err, isWarning: true);
                return;
            }

            CoopHostStartRequested?.Invoke(validPort);
        }

        private void HandleCoopStopSession()
        {
            EmitClickFeedback();
            CoopStopSessionRequested?.Invoke();
        }

        private void HandleCoopJoin()
        {
            EmitClickFeedback();
            string rawIp = _coopJoinIpInput != null ? _coopJoinIpInput.value : CoopLobbyState.DefaultAddress;
            string rawPort = _coopJoinPortInput != null ? _coopJoinPortInput.value : "7777";
            string err = string.Empty;
            if (!int.TryParse(rawPort, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedPort) ||
                !CoopLobbyState.TryValidateEndpoint(rawIp, parsedPort, out string normalizedIp, out ushort validPort, out err))
            {
                SetCoopFeedback(string.IsNullOrEmpty(err) ? "Bitte gültige Host-IP & Port angeben." : err, isWarning: true);
                return;
            }

            CoopJoinRequested?.Invoke(normalizedIp, validPort);
        }

        private void HandleCoopReadyToggle()
        {
            EmitClickFeedback();
            CoopReadyToggleRequested?.Invoke();
        }

        private void HandleCoopDeploy()
        {
            EmitClickFeedback();
            CoopDeployRequested?.Invoke();
        }

        private void HandleToggleTimeOfDay()
        {
            EmitClickFeedback();
            ToggleTimeOfDayRequested?.Invoke();
        }

        private void HandleToggleMelee()
        {
            EmitClickFeedback();
            _takeMelee = !_takeMelee;
            ClampLoadoutToStash();
            Render();
            LoadoutChanged?.Invoke(GetSelectedLoadout());
        }

        private void HandleToggleFirearm()
        {
            EmitClickFeedback();
            _takeFirearm = !_takeFirearm;
            ClampLoadoutToStash();
            Render();
            LoadoutChanged?.Invoke(GetSelectedLoadout());
        }

        private void HandleAmmoMinus()
        {
            EmitClickFeedback();
            _ammoCount = Math.Max(0, _ammoCount - AmmoStep);
            Render();
            LoadoutChanged?.Invoke(GetSelectedLoadout());
        }

        private void HandleAmmoPlus()
        {
            EmitClickFeedback();
            int maxAmmo = _session != null
                ? Math.Min(_session.Config.MaxAmmoPerRaid, _session.Profile.Stash.GetCount(_session.Config.AmmoItemId))
                : 48;
            _ammoCount = Math.Min(maxAmmo, _ammoCount + AmmoStep);
            Render();
            LoadoutChanged?.Invoke(GetSelectedLoadout());
        }

        private void HandleToggleSecureAntidote()
        {
            EmitClickFeedback();
            _secureAntidote = !_secureAntidote;
            ClampLoadoutToStash();
            Render();
            LoadoutChanged?.Invoke(GetSelectedLoadout());
        }

        private void EmitClickFeedback()
        {
            UiClickFeedbackRequested?.Invoke();
        }

        private void ClampLoadoutToStash()
        {
            if (_session == null)
            {
                return;
            }

            InventoryContainer stash = _session.Profile.Stash;
            ItemsAndLoadoutsConfig cfg = _session.Config;

            if (stash.GetCount(cfg.MeleeWeaponId) <= 0) _takeMelee = false;
            if (stash.GetCount(cfg.FirearmWeaponId) <= 0) _takeFirearm = false;
            if (stash.GetCount(cfg.AntidoteItemId) <= 0) _secureAntidote = false;

            int maxAmmo = Math.Min(cfg.MaxAmmoPerRaid, stash.GetCount(cfg.AmmoItemId));
            _ammoCount = Math.Clamp(_ammoCount, 0, maxAmmo);
            _bandageCount = Math.Clamp(_bandageCount, 0, stash.GetCount(cfg.BandageItemId));
            _medkitCount = Math.Clamp(_medkitCount, 0, stash.GetCount(cfg.MedkitItemId));
            _foodCount = Math.Clamp(_foodCount, 0, stash.GetCount(cfg.FoodItemId));
            _waterCount = Math.Clamp(_waterCount, 0, stash.GetCount(cfg.WaterItemId));
        }

        private SectorDeployCheck EvaluateCurrentSectorDeployment()
        {
            SectorCatalogConfig catalog = _sectorCatalog ?? SectorCatalogConfig.Default();
            ProfileSaveRecord active = _catalog != null ? _catalog.ActiveProfile : null;
            bool infected = IsCurrentlyInfected();
            bool vehicleUnlocked = IsVehicleCurrentlyUnlocked();
            if (active != null && active.VehicleUnlocked != vehicleUnlocked)
            {
                ProfileSaveRecord copy = active.Clone();
                copy.VehicleUnlocked = vehicleUnlocked;
                return catalog.EvaluateDeployment(_selectedSectorId, copy, infected);
            }

            return catalog.EvaluateDeployment(_selectedSectorId, active, infected);
        }

        private bool IsVehicleCurrentlyUnlocked()
        {
            if (_session != null && _session.Profile != null)
            {
                return _session.Profile.VehicleUnlocked;
            }

            ProfileSaveRecord active = _catalog != null ? _catalog.ActiveProfile : null;
            return active != null && active.VehicleUnlocked;
        }

        private bool IsCurrentlyInfected()
        {
            if (_session != null)
            {
                return _session.Profile.IsInfectedInHub;
            }

            ProfileSaveRecord active = _catalog != null ? _catalog.ActiveProfile : null;
            return active != null && active.IsInfectedInHub;
        }

        private void Render()
        {
            if (Root == null)
            {
                return;
            }

            if (_batchDepth > 0)
            {
                _batchDirty = true;
                return;
            }

            SetVisible(_mainMenuScreen, _showMainMenu);
            SetVisible(_hubShell, !_showMainMenu);

            if (_showMainMenu)
            {
                RenderMainMenu();
                return;
            }

            RenderTopBar();
            RenderTabsVisibility();
            RenderActiveTab();
            RenderFooter();
        }

        private void RenderActiveTab()
        {
            switch (_activeTab)
            {
                case HubBunkerTab.Deploy:
                    RenderDeployView();
                    break;
                case HubBunkerTab.Loadout:
                    RenderLoadoutView();
                    break;
                case HubBunkerTab.Bunker:
                    RenderBunkerView();
                    break;
                case HubBunkerTab.Crew:
                    RenderCrewView();
                    break;
                case HubBunkerTab.Traders:
                    RenderTradersView();
                    break;
                case HubBunkerTab.Crafting:
                    RenderCraftingView();
                    break;
                case HubBunkerTab.Character:
                    RenderCharacterView();
                    break;
                case HubBunkerTab.Coop:
                    RenderCoopView();
                    break;
            }
        }

        private void RenderMainMenu()
        {
            IReadOnlyList<ProfileSaveRecord> profiles = _catalog != null ? _catalog.Profiles : Array.Empty<ProfileSaveRecord>();
            ProfileSaveRecord active = _catalog != null ? _catalog.ActiveProfile : null;

            if (_menuProfileCount != null)
            {
                string label = profiles.Count == 1 ? "1 PROFIL" : string.Format(CultureInfo.InvariantCulture, "{0} PROFILE", profiles.Count);
                _menuProfileCount.text = label;
            }

            if (_menuActiveProfileHint != null)
            {
                _menuActiveProfileHint.text = active != null
                    ? string.Format(CultureInfo.InvariantCulture, "AKTIV: {0}", active.DisplayName.ToUpperInvariant())
                    : "KEIN PROFIL AUSGEWÄHLT";
            }

            if (_enterHubButton != null)
            {
                _enterHubButton.SetEnabled(active != null);
            }

            RenderProfileFeedback();

            if (_profileList == null)
            {
                return;
            }

            _profileList.Clear();
            if (profiles.Count == 0)
            {
                var empty = new Label("Noch kein Profil vorhanden. Lege unten dein erstes Überlebenden-Profil an.");
                empty.AddToClassList("empty-hint");
                _profileList.Add(empty);
                return;
            }

            for (int i = 0; i < profiles.Count; i++)
            {
                ProfileSaveRecord record = profiles[i];
                bool isSelected = active != null && string.Equals(active.ProfileId, record.ProfileId, StringComparison.Ordinal);
                bool isPendingDelete = string.Equals(_pendingDeleteProfileId, record.ProfileId, StringComparison.Ordinal);

                var card = new VisualElement();
                card.name = "profile-card-" + record.ProfileId;
                card.AddToClassList("profile-card");
                if (isSelected)
                {
                    card.AddToClassList("profile-card-selected");
                }

                var topRow = new VisualElement();
                topRow.AddToClassList("profile-card-top");

                var nameGroup = new VisualElement();
                nameGroup.AddToClassList("profile-card-name-group");

                var nameLabel = new Label(record.DisplayName);
                nameLabel.AddToClassList("profile-card-name");
                nameGroup.Add(nameLabel);

                if (record.IsInfectedInHub)
                {
                    var infBadge = new Label("INFIZIERT");
                    infBadge.AddToClassList("status-pill");
                    infBadge.AddToClassList("pill-vehicle");
                    nameGroup.Add(infBadge);
                }
                else if (isSelected)
                {
                    var activeBadge = new Label("AKTIV");
                    activeBadge.AddToClassList("status-pill");
                    activeBadge.AddToClassList("pill-ready");
                    nameGroup.Add(activeBadge);
                }

                var actions = new VisualElement();
                actions.AddToClassList("profile-card-actions");

                string capturedId = record.ProfileId;
                string capturedName = record.DisplayName;

                var selectBtn = new Button(() =>
                {
                    EmitClickFeedback();
                    _pendingDeleteProfileId = string.Empty;
                    ProfileSelectRequested?.Invoke(capturedId);
                });
                selectBtn.name = "profile-select-" + record.ProfileId;
                selectBtn.text = isSelected ? "GELADEN" : "LADEN";
                selectBtn.AddToClassList("ghost-button");
                selectBtn.AddToClassList("profile-select-btn");
                selectBtn.SetEnabled(!isSelected);
                actions.Add(selectBtn);

                var deleteBtn = new Button(() =>
                {
                    EmitClickFeedback();
                    if (string.Equals(_pendingDeleteProfileId, capturedId, StringComparison.Ordinal))
                    {
                        _pendingDeleteProfileId = string.Empty;
                        SetProfileFeedback(string.Format(CultureInfo.InvariantCulture, "Profil '{0}' gelöscht.", capturedName), isWarning: false);
                        ProfileDeleteRequested?.Invoke(capturedId);
                    }
                    else
                    {
                        _pendingDeleteProfileId = capturedId;
                        SetProfileFeedback(string.Format(CultureInfo.InvariantCulture, "Erneut klicken zum Löschen von '{0}'.", capturedName), isWarning: true);
                        RenderMainMenu();
                    }
                });
                deleteBtn.name = "profile-delete-" + record.ProfileId;
                deleteBtn.text = isPendingDelete ? "BESTÄTIGEN?" : "LÖSCHEN";
                deleteBtn.AddToClassList("profile-delete-btn");
                if (isPendingDelete)
                {
                    deleteBtn.AddToClassList("profile-delete-confirm");
                }
                actions.Add(deleteBtn);

                topRow.Add(nameGroup);
                topRow.Add(actions);

                var statsRow = new VisualElement();
                statsRow.AddToClassList("profile-card-stats");

                var crLabel = new Label(string.Format(CultureInfo.InvariantCulture, "{0} CR", record.Credits));
                crLabel.AddToClassList("profile-stat-text");
                crLabel.AddToClassList("profile-stat-amber");

                var xpLabel = new Label(string.Format(CultureInfo.InvariantCulture, "{0} XP", record.Xp));
                xpLabel.AddToClassList("profile-stat-text");

                var raidsLabel = new Label(string.Format(CultureInfo.InvariantCulture, "RAIDS: {0} ({1} EXFIL)", record.RaidsCompleted, record.RaidsExtracted));
                raidsLabel.AddToClassList("profile-stat-text");

                statsRow.Add(crLabel);
                statsRow.Add(xpLabel);
                statsRow.Add(raidsLabel);

                card.Add(topRow);
                card.Add(statsRow);
                _profileList.Add(card);
            }
        }

        private void RenderProfileFeedback()
        {
            if (_profileFeedbackLabel == null)
            {
                return;
            }

            _profileFeedbackLabel.text = _profileFeedbackMessage;
            _profileFeedbackLabel.RemoveFromClassList("profile-feedback-warn");
            if (_profileFeedbackIsWarning)
            {
                _profileFeedbackLabel.AddToClassList("profile-feedback-warn");
            }
        }

        private void RenderTopBar()
        {
            ProfileSaveRecord active = _catalog != null ? _catalog.ActiveProfile : null;
            int credits = _session != null ? _session.Profile.Credits : (active != null ? active.Credits : 0);
            int xp = _session != null ? _session.Profile.Xp : (active != null ? active.Xp : 0);
            int raids = _session != null ? _session.Profile.RaidsCompleted : (active != null ? active.RaidsCompleted : 0);
            bool infected = IsCurrentlyInfected();

            if (_hubProfileName != null)
            {
                _hubProfileName.text = active != null ? active.DisplayName.ToUpperInvariant() : "ÜBERLEBENDER";
            }

            if (_hubCreditsValue != null)
            {
                _hubCreditsValue.text = string.Format(CultureInfo.InvariantCulture, "{0} CR", credits);
            }

            if (_hubXpValue != null)
            {
                _hubXpValue.text = string.Format(CultureInfo.InvariantCulture, "{0} XP", xp);
            }

            if (_hubRaidsValue != null)
            {
                _hubRaidsValue.text = string.Format(CultureInfo.InvariantCulture, "RAIDS {0}", raids);
            }

            SetVisible(_hubInfectionPill, infected);
        }

        private void RenderTabsVisibility()
        {
            foreach (KeyValuePair<HubBunkerTab, Button> pair in _tabButtons)
            {
                if (pair.Value == null) continue;
                pair.Value.RemoveFromClassList("nav-tab-active");
                if (pair.Key == _activeTab)
                {
                    pair.Value.AddToClassList("nav-tab-active");
                }
            }

            foreach (KeyValuePair<HubBunkerTab, VisualElement> pair in _tabViews)
            {
                SetVisible(pair.Value, pair.Key == _activeTab);
            }
        }

        private void RenderDeployView()
        {
            SectorCatalogConfig catalog = _sectorCatalog ?? SectorCatalogConfig.Default();
            if (_mapHomebaseMarker != null)
            {
                _mapHomebaseMarker.style.left = Length.Percent(catalog.HomeBaseMapX * 100f);
                _mapHomebaseMarker.style.top = Length.Percent(catalog.HomeBaseMapY * 100f);
            }

            if (_mapHomebaseLabel != null)
            {
                _mapHomebaseLabel.text = "BUNKER 04";
            }

            RebuildSectorPins(catalog);

            SectorDefinition selected = catalog.FindById(_selectedSectorId) ?? catalog.Sectors[0];
            _selectedSectorId = selected.SectorId;
            SectorDeployCheck deployCheck = EvaluateCurrentSectorDeployment();

            if (_deploySectorCode != null)
            {
                _deploySectorCode.text = selected.Code;
            }

            if (_deploySectorName != null)
            {
                _deploySectorName.text = selected.DisplayName;
            }

            if (_deploySectorSubtitle != null)
            {
                _deploySectorSubtitle.text = selected.Subtitle;
            }

            if (_deploySectorDescription != null)
            {
                _deploySectorDescription.text = selected.Description;
            }

            bool vehicleUnlocked = IsVehicleCurrentlyUnlocked();
            if (_mapEastStrip != null)
            {
                _mapEastStrip.RemoveFromClassList("map-strip-warn");
                _mapEastStrip.RemoveFromClassList("map-strip-ready");
                if (vehicleUnlocked)
                {
                    _mapEastStrip.text = "OST-SPERRZONE: EINSATZFAHRZEUG BEREIT · SEKTOREN 04–06 FREIGESCHALTET";
                    _mapEastStrip.AddToClassList("map-strip-ready");
                }
                else
                {
                    _mapEastStrip.text = "OST-SPERRZONE: EINSATZFAHRZEUG AUS GARAGE ERFORDERLICH (SEKTOR 04–06)";
                    _mapEastStrip.AddToClassList("map-strip-warn");
                }
            }

            if (_deployTransportBadge != null)
            {
                bool isVehicle = selected.TravelMode == SectorTravelMode.Vehicle;
                _deployTransportBadge.RemoveFromClassList("pill-foot");
                _deployTransportBadge.RemoveFromClassList("pill-vehicle");
                _deployTransportBadge.RemoveFromClassList("pill-ready");
                if (isVehicle)
                {
                    _deployTransportBadge.text = vehicleUnlocked ? "FAHRZEUG BEREIT" : "FAHRZEUG NÖTIG";
                    _deployTransportBadge.AddToClassList(vehicleUnlocked ? "pill-ready" : "pill-vehicle");
                }
                else
                {
                    _deployTransportBadge.text = "ZU FUSS";
                    _deployTransportBadge.AddToClassList("pill-foot");
                }
            }

            if (_deployStatusBadge != null)
            {
                _deployStatusBadge.RemoveFromClassList("pill-ready");
                _deployStatusBadge.RemoveFromClassList("pill-upcoming");
                _deployStatusBadge.RemoveFromClassList("pill-vehicle");

                if (selected.IsPlayableInBuild && deployCheck.CanDeploy)
                {
                    _deployStatusBadge.text = "EINSATZBEREIT";
                    _deployStatusBadge.AddToClassList("pill-ready");
                }
                else if (string.Equals(deployCheck.ReasonCode, SectorDeployCheck.CodeInfectedInHub, StringComparison.Ordinal))
                {
                    _deployStatusBadge.text = "QUARANTÄNE";
                    _deployStatusBadge.AddToClassList("pill-vehicle");
                }
                else if (string.Equals(deployCheck.ReasonCode, SectorDeployCheck.CodeVehicleRequired, StringComparison.Ordinal))
                {
                    _deployStatusBadge.text = "GESPERRT · KFZ";
                    _deployStatusBadge.AddToClassList("pill-vehicle");
                }
                else if (selected.TravelMode == SectorTravelMode.Vehicle && vehicleUnlocked)
                {
                    _deployStatusBadge.text = "KFZ FREI · SPRINT 3";
                    _deployStatusBadge.AddToClassList("pill-ready");
                }
                else
                {
                    _deployStatusBadge.text = "SPRINT 3";
                    _deployStatusBadge.AddToClassList("pill-upcoming");
                }
            }

            if (_deployRiskLabel != null)
            {
                _deployRiskLabel.text = selected.RiskLabel;
                _deployRiskLabel.RemoveFromClassList("risk-text-high");
                if (selected.RiskLevel >= 4)
                {
                    _deployRiskLabel.AddToClassList("risk-text-high");
                }
            }

            for (int i = 0; i < _riskBars.Length; i++)
            {
                VisualElement bar = _riskBars[i];
                if (bar == null) continue;
                bar.RemoveFromClassList("risk-bar-low");
                bar.RemoveFromClassList("risk-bar-mid");
                bar.RemoveFromClassList("risk-bar-high");
                if (i < selected.RiskLevel)
                {
                    string levelClass = selected.RiskLevel <= 2
                        ? "risk-bar-low"
                        : (selected.RiskLevel == 3 ? "risk-bar-mid" : "risk-bar-high");
                    bar.AddToClassList(levelClass);
                }
            }

            if (_deployTempoValue != null)
            {
                _deployTempoValue.text = selected.RaidTempoLabel;
            }

            if (_deployAccessValue != null)
            {
                _deployAccessValue.text = selected.TravelMode == SectorTravelMode.Vehicle
                    ? (vehicleUnlocked ? "Einsatzfahrzeug bereit · Zugang frei" : "Fahrzeug erforderlich (Garage)")
                    : (selected.IsPlayableInBuild ? "Zu Fuß · Direkt erreichbar" : "Zu Fuß · Sprint-3-Ausbau");
            }

            if (_deployLootValue != null)
            {
                _deployLootValue.text = selected.LootFocus;
            }

            if (_deployExfilValue != null)
            {
                _deployExfilValue.text = selected.ExfilSummary;
            }

            bool isNight = _timeOfDayPreset == RaidTimeOfDayPreset.QuarantineNight;
            if (_deployTimeOfDayButton != null)
            {
                ApplyTimeOfDayButtonStyle(_deployTimeOfDayButton, isNight);
            }

            if (_deployTodHint != null)
            {
                _deployTodHint.text = isNight
                    ? "Tiefes Blau-Schwarz · Taschenlampe [F] zieht Aufmerksamkeit an"
                    : "Kühles Spätherbst-Licht · klare Sichtlinien in der Vorstadt";
            }

            if (_deployLoadoutSummary != null)
            {
                _deployLoadoutSummary.text = BuildLoadoutSummaryText();
            }

            bool showBlocker = !deployCheck.CanDeploy;
            SetVisible(_deployBlockerBanner, showBlocker);
            if (showBlocker && _deployBlockerBanner != null)
            {
                bool isDanger = string.Equals(deployCheck.ReasonCode, SectorDeployCheck.CodeInfectedInHub, StringComparison.Ordinal) ||
                                string.Equals(deployCheck.ReasonCode, SectorDeployCheck.CodeVehicleRequired, StringComparison.Ordinal);
                _deployBlockerBanner.RemoveFromClassList("blocker-banner-info");
                if (!isDanger)
                {
                    _deployBlockerBanner.AddToClassList("blocker-banner-info");
                }

                if (_deployBlockerTitle != null)
                {
                    _deployBlockerTitle.text = deployCheck.ReasonCode switch
                    {
                        SectorDeployCheck.CodeInfectedInHub => "QUARANTÄNE-SPERRE AKTIV",
                        SectorDeployCheck.CodeVehicleRequired => "EINSATZFAHRZEUG BENÖTIGT",
                        _ => "SEKTOR IN VORBEREITUNG (SPRINT 3)"
                    };
                }

                if (_deployBlockerText != null)
                {
                    _deployBlockerText.text = deployCheck.ReasonMessageDe;
                }
            }

            if (_deployStartRaidButton != null)
            {
                _deployStartRaidButton.SetEnabled(deployCheck.CanDeploy);
                _deployStartRaidButton.text = deployCheck.CanDeploy ? "EINSATZ STARTEN" : "EINSATZ GESPERRT";
            }
        }

        private void RebuildSectorPins(SectorCatalogConfig catalog)
        {
            if (_sectorPinsLayer == null)
            {
                return;
            }

            _sectorPinsLayer.Clear();
            bool vehicleUnlocked = IsVehicleCurrentlyUnlocked();
            for (int i = 0; i < catalog.Sectors.Count; i++)
            {
                SectorDefinition sector = catalog.Sectors[i];
                bool isSelected = string.Equals(sector.SectorId, _selectedSectorId, StringComparison.Ordinal);
                bool isVehicle = sector.TravelMode == SectorTravelMode.Vehicle;
                string capturedId = sector.SectorId;

                var pinButton = new Button(() =>
                {
                    EmitClickFeedback();
                    SelectSector(capturedId, notify: true);
                });
                pinButton.name = "sector-pin-" + sector.SectorId;
                pinButton.AddToClassList("sector-pin");
                if (sector.IsPlayableInBuild)
                {
                    pinButton.AddToClassList("sector-pin-playable");
                }
                else if (isVehicle)
                {
                    pinButton.AddToClassList(vehicleUnlocked ? "sector-pin-vehicle-unlocked" : "sector-pin-vehicle");
                }
                else
                {
                    pinButton.AddToClassList("sector-pin-upcoming");
                }

                if (isSelected)
                {
                    pinButton.AddToClassList("sector-pin-selected");
                }

                pinButton.style.left = Length.Percent(sector.MapX * 100f);
                pinButton.style.top = Length.Percent(sector.MapY * 100f);

                var nodeDot = new VisualElement();
                nodeDot.AddToClassList("sector-pin-node");
                nodeDot.pickingMode = PickingMode.Ignore;

                var card = new VisualElement();
                card.AddToClassList("sector-pin-card");
                card.pickingMode = PickingMode.Ignore;

                var topRow = new VisualElement();
                topRow.AddToClassList("sector-pin-top-row");
                topRow.pickingMode = PickingMode.Ignore;

                string shortNum = string.Format(CultureInfo.InvariantCulture, "{0:00}", i + 1);
                var numLabel = new Label(shortNum);
                numLabel.AddToClassList("sector-pin-num");
                numLabel.pickingMode = PickingMode.Ignore;

                var transportBadge = new Label(isVehicle ? (vehicleUnlocked ? "KFZ OK" : "KFZ") : "FUSS");
                transportBadge.AddToClassList("sector-pin-badge");
                transportBadge.AddToClassList(isVehicle ? (vehicleUnlocked ? "pin-badge-kfz-ready" : "pin-badge-kfz") : "pin-badge-foot");
                transportBadge.pickingMode = PickingMode.Ignore;

                topRow.Add(numLabel);
                topRow.Add(transportBadge);

                var nameLabel = new Label(GetShortSectorLabel(sector.DisplayName));
                nameLabel.AddToClassList("sector-pin-name");
                nameLabel.pickingMode = PickingMode.Ignore;

                card.Add(topRow);
                card.Add(nameLabel);

                pinButton.Add(nodeDot);
                pinButton.Add(card);
                _sectorPinsLayer.Add(pinButton);
            }
        }

        private void RenderLoadoutView()
        {
            RenderStashFilterPills();
            RenderStashList();

            ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            PlayerProfileState profile = _session != null ? _session.Profile : null;

            bool hasMelee = profile != null && profile.Stash.GetCount(cfg.MeleeWeaponId) > 0;
            bool hasFirearm = profile != null && profile.Stash.GetCount(cfg.FirearmWeaponId) > 0;
            bool hasAntidote = profile != null && profile.Stash.GetCount(cfg.AntidoteItemId) > 0;
            int availAmmo = profile != null ? profile.Stash.GetCount(cfg.AmmoItemId) : 0;
            bool infected = IsCurrentlyInfected();
            int credits = profile != null ? profile.Credits : 0;

            if (_loadoutSectorPill != null)
            {
                SectorDefinition sec = (_sectorCatalog ?? SectorCatalogConfig.Default()).FindById(_selectedSectorId);
                _loadoutSectorPill.text = sec != null ? sec.Code : "SEKTOR 01";
            }

            // Quarantine Banner
            SetVisible(_hubInfectionBanner, infected);
            if (_hubTreatButton != null)
            {
                bool canAfford = credits >= _hubTreatmentCostCredits;
                _hubTreatButton.text = string.Format(CultureInfo.InvariantCulture, "BEHANDELN ({0} CR)", _hubTreatmentCostCredits);
                _hubTreatButton.SetEnabled(infected && canAfford);
            }

            if (_hubInfectionDetail != null && infected)
            {
                bool canAfford = credits >= _hubTreatmentCostCredits;
                _hubInfectionDetail.text = canAfford
                    ? "Infiziert extrahiert. Dekontamination in der Sanitätsstation vor dem nächsten Raid erforderlich."
                    : string.Format(CultureInfo.InvariantCulture, "Nicht genug Credits ({0} CR für Behandlung erforderlich).", _hubTreatmentCostCredits);
            }

            // Loadout toggles & stepper
            UpdateToggle(_toggleMeleeButton, _takeMelee && hasMelee, hasMelee, "AKTIV", "OHNE", "toggle-on");
            UpdateToggle(_toggleFirearmButton, _takeFirearm && hasFirearm, hasFirearm, "AKTIV", "OHNE", "toggle-on");
            UpdateToggle(_toggleSecureAntidoteButton, _secureAntidote && hasAntidote, hasAntidote, "GESCHÜTZT", "NICHT DABEI", "toggle-secure");

            if (_ammoAvailSub != null)
            {
                _ammoAvailSub.text = string.Format(CultureInfo.InvariantCulture, "Verfügbar im Lager: {0}", availAmmo);
            }

            if (_ammoCountValue != null)
            {
                _ammoCountValue.text = _ammoCount.ToString(CultureInfo.InvariantCulture);
            }

            if (_ammoMinusButton != null)
            {
                _ammoMinusButton.SetEnabled(_ammoCount > 0);
            }

            if (_ammoPlusButton != null)
            {
                _ammoPlusButton.SetEnabled(_ammoCount < Math.Min(cfg.MaxAmmoPerRaid, availAmmo));
            }

            if (_toggleTimeOfDayButton != null)
            {
                ApplyTimeOfDayButtonStyle(_toggleTimeOfDayButton, _timeOfDayPreset == RaidTimeOfDayPreset.QuarantineNight);
            }

            // Paper-Doll live slots & Gear Stats
            bool meleeEquipped = _takeMelee && hasMelee;
            bool firearmEquipped = _takeFirearm && hasFirearm;

            UpdatePaperDollSlot(_slotMelee, _slotMeleeValue, meleeEquipped, "Brechstange", "Leer");
            UpdatePaperDollSlot(_slotFirearm, _slotFirearmValue, firearmEquipped, "9mm Pistole", "Leer");

            float totalWeightKg = cfg.ComputeLoadoutPreviewWeightKg(GetSelectedLoadout(), profile);

            if (_statWeightValue != null)
            {
                _statWeightValue.text = string.Format(CultureInfo.InvariantCulture, "{0:0.0} kg", totalWeightKg);
            }

            RenderLoadoutPreviewGrids(cfg);

            if (_statNoiseValue != null)
            {
                _statNoiseValue.RemoveFromClassList("stat-amber");
                _statNoiseValue.RemoveFromClassList("stat-moss");
                if (firearmEquipped && _ammoCount > 0)
                {
                    _statNoiseValue.text = "MITTEL";
                    _statNoiseValue.AddToClassList("stat-amber");
                }
                else
                {
                    _statNoiseValue.text = "LEISE";
                    _statNoiseValue.AddToClassList("stat-moss");
                }
            }

            SectorDeployCheck deployCheck = EvaluateCurrentSectorDeployment();
            if (_loadoutStartRaidButton != null)
            {
                _loadoutStartRaidButton.SetEnabled(deployCheck.CanDeploy);
                _loadoutStartRaidButton.text = deployCheck.CanDeploy ? "EINSATZ STARTEN" : "EINSATZ GESPERRT";
            }
        }

        private void RenderStashFilterPills()
        {
            foreach (KeyValuePair<StashFilterCategory, Button> pair in _stashFilterButtons)
            {
                if (pair.Value == null) continue;
                pair.Value.RemoveFromClassList("filter-pill-active");
                if (pair.Key == _stashFilter)
                {
                    pair.Value.AddToClassList("filter-pill-active");
                }
            }
        }

        private void RenderStashList()
        {
            if (_stashList == null)
            {
                return;
            }

            _stashList.Clear();
            ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            List<ItemStack> allItems = _session != null ? _session.Profile.Stash.ToSortedList() : new List<ItemStack>();

            int totalCellsUsed = 0;
            int visibleCount = 0;

            for (int i = 0; i < allItems.Count; i++)
            {
                ItemStack stack = allItems[i];
                bool hasDef = cfg.TryGetItem(stack.ItemId, out ItemDefinition def);
                ItemCategory cat = hasDef ? def.Category : ItemCategory.Loot;
                totalCellsUsed += EstimateGridCells(cat, stack.Quantity);

                if (!MatchesStashFilter(stack.ItemId, cat, _stashFilter))
                {
                    continue;
                }

                visibleCount++;
                var card = new VisualElement();
                card.AddToClassList("stash-item-card");
                card.AddToClassList(GetStashCategoryClass(stack.ItemId, cat));

                var iconBox = new VisualElement();
                iconBox.AddToClassList("stash-item-icon");
                Texture2D iconTex = ResolveItemIcon(stack.ItemId, cat);
                if (iconTex != null)
                {
                    iconBox.style.backgroundImage = new StyleBackground(iconTex);
                }
                else
                {
                    var fallback = new Label(GetCategoryShortTag(cat));
                    fallback.AddToClassList("stash-item-icon-fallback");
                    iconBox.Add(fallback);
                }

                var copy = new VisualElement();
                copy.AddToClassList("stash-item-copy");

                var nameLabel = new Label(hasDef ? def.DisplayName : stack.ItemId);
                nameLabel.AddToClassList("stash-item-name");

                int unitValue = hasDef ? def.ValueCredits : 0;
                string dimText = hasDef ? string.Format(CultureInfo.InvariantCulture, "{0}×{1}", def.GridWidth, def.GridHeight) : "1×1";
                float stackWeight = hasDef ? def.WeightKg * stack.Quantity : 0.25f * stack.Quantity;
                var metaLabel = new Label(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} · {1} · {2:0.0} kg · {3} CR",
                    GetCategoryGermanLabel(stack.ItemId, cat),
                    dimText,
                    stackWeight,
                    unitValue));
                metaLabel.AddToClassList("stash-item-meta");

                copy.Add(nameLabel);
                copy.Add(metaLabel);

                var qtyBadge = new Label(string.Format(CultureInfo.InvariantCulture, "x{0}", stack.Quantity));
                qtyBadge.AddToClassList("stash-qty-badge");

                card.Add(iconBox);
                card.Add(copy);
                card.Add(qtyBadge);
                _stashList.Add(card);
            }

            if (visibleCount == 0)
            {
                var empty = new Label("Keine Gegenstände in dieser Kategorie vorhanden.");
                empty.AddToClassList("empty-hint");
                _stashList.Add(empty);
            }

            if (_loadoutStashSummary != null)
            {
                _loadoutStashSummary.text = string.Format(CultureInfo.InvariantCulture, "{0} POSTEN", allItems.Count);
            }

            int totalGridCells = _session != null ? _session.Profile.StashGrid.TotalCells : StashGridTotalCells;
            int usedGridCells = _session != null ? _session.Profile.StashGrid.UsedCells : totalCellsUsed;
            int clampedCells = Math.Clamp(usedGridCells, 0, totalGridCells);
            if (_stashCapacityValue != null)
            {
                _stashCapacityValue.text = string.Format(CultureInfo.InvariantCulture, "{0} / {1}", clampedCells, totalGridCells);
            }

            if (_stashCapacityFill != null)
            {
                float pct = (clampedCells / (float)Math.Max(1, totalGridCells)) * 100f;
                _stashCapacityFill.style.width = Length.Percent(Math.Clamp(pct, 4f, 100f));
            }

            if (_session != null)
            {
                _session.Profile.ReconcileStashGridWithLegacyContainer();
                RenderMiniGridPreview(_hubStashGridFrame, _session.Profile.StashGrid, cfg, cellSizePx: 26, maxRowsToDisplay: 4);
            }
        }

        private void RenderLoadoutPreviewGrids(ItemsAndLoadoutsConfig cfg)
        {
            if (_session == null)
            {
                return;
            }

            _session.BuildLoadoutPreviewGrids(GetSelectedLoadout(), out InventoryGrid bpGrid, out InventoryGrid secGrid);

            if (_hubBackpackCellsValue != null)
            {
                _hubBackpackCellsValue.text = string.Format(CultureInfo.InvariantCulture, "{0} / {1}", bpGrid.UsedCells, bpGrid.TotalCells);
            }

            if (_hubSecureCellsValue != null)
            {
                _hubSecureCellsValue.text = string.Format(CultureInfo.InvariantCulture, "{0} / {1}", secGrid.UsedCells, secGrid.TotalCells);
            }

            RenderMiniGridPreview(_hubBackpackGridFrame, bpGrid, cfg, cellSizePx: 22, maxRowsToDisplay: bpGrid.Height);
            RenderMiniGridPreview(_hubSecureGridFrame, secGrid, cfg, cellSizePx: 30, maxRowsToDisplay: secGrid.Height);
        }

        private void RenderMiniGridPreview(
            VisualElement frame,
            InventoryGrid grid,
            ItemsAndLoadoutsConfig cfg,
            int cellSizePx,
            int maxRowsToDisplay)
        {
            if (frame == null || grid == null)
            {
                return;
            }

            int visibleRows = Math.Clamp(maxRowsToDisplay, 1, grid.Height);
            frame.style.width = grid.Width * cellSizePx;
            frame.style.height = visibleRows * cellSizePx;

            int layoutKey = (grid.Width * 10000) + (visibleRows * 100) + cellSizePx;
            VisualElement cellsLayer = frame.Q("hub-mini-cells-layer");
            VisualElement itemsLayer = frame.Q("hub-mini-items-layer");
            bool needsCellRebuild = cellsLayer == null || itemsLayer == null || !(frame.userData is int prevKey) || prevKey != layoutKey;

            if (needsCellRebuild)
            {
                frame.Clear();
                cellsLayer = new VisualElement { name = "hub-mini-cells-layer", pickingMode = PickingMode.Ignore };
                cellsLayer.style.position = Position.Absolute;
                cellsLayer.style.left = 0;
                cellsLayer.style.top = 0;
                cellsLayer.style.right = 0;
                cellsLayer.style.bottom = 0;

                for (int y = 0; y < visibleRows; y++)
                {
                    for (int x = 0; x < grid.Width; x++)
                    {
                        var cell = new VisualElement();
                        cell.AddToClassList("hub-mini-cell");
                        cell.pickingMode = PickingMode.Ignore;
                        cell.style.left = x * cellSizePx;
                        cell.style.top = y * cellSizePx;
                        cell.style.width = cellSizePx;
                        cell.style.height = cellSizePx;
                        cellsLayer.Add(cell);
                    }
                }

                itemsLayer = new VisualElement { name = "hub-mini-items-layer", pickingMode = PickingMode.Ignore };
                itemsLayer.style.position = Position.Absolute;
                itemsLayer.style.left = 0;
                itemsLayer.style.top = 0;
                itemsLayer.style.right = 0;
                itemsLayer.style.bottom = 0;

                frame.Add(cellsLayer);
                frame.Add(itemsLayer);
                frame.userData = layoutKey;
            }
            else
            {
                itemsLayer.Clear();
            }

            IReadOnlyList<GridItemPlacement> placements = grid.Placements;
            for (int i = 0; i < placements.Count; i++)
            {
                GridItemPlacement p = placements[i];
                if (p.Y >= visibleRows)
                {
                    continue;
                }

                int drawH = Math.Min(p.Height, visibleRows - p.Y);
                bool hasDef = cfg.TryGetItem(p.ItemId, out ItemDefinition def);
                ItemCategory cat = hasDef ? def.Category : ItemCategory.Loot;

                var tile = new VisualElement();
                tile.AddToClassList("hub-mini-tile");
                if (cat == ItemCategory.Medical) tile.AddToClassList("hub-mini-tile-med");
                else if (cat == ItemCategory.Antidote) tile.AddToClassList("hub-mini-tile-antidote");
                else if (cat == ItemCategory.Consumable) tile.AddToClassList("hub-mini-tile-consumable");
                else if (cat == ItemCategory.Ammo) tile.AddToClassList("hub-mini-tile-ammo");

                tile.style.left = (p.X * cellSizePx) + 1;
                tile.style.top = (p.Y * cellSizePx) + 1;
                tile.style.width = (p.Width * cellSizePx) - 2;
                tile.style.height = (drawH * cellSizePx) - 2;

                var icon = new VisualElement();
                icon.AddToClassList("hub-mini-tile-icon");
                Texture2D tex = ResolveItemIcon(p.ItemId, cat);
                if (tex != null)
                {
                    icon.style.backgroundImage = new StyleBackground(tex);
                }
                tile.Add(icon);

                if (p.Quantity > 1)
                {
                    var qty = new Label(string.Format(CultureInfo.InvariantCulture, "x{0}", p.Quantity));
                    qty.AddToClassList("hub-mini-tile-qty");
                    tile.Add(qty);
                }

                itemsLayer.Add(tile);
            }
        }

        private void RenderBunkerView()
        {
            BunkerAndCraftingConfig bCfg = _bunkerConfig ?? BunkerAndCraftingConfig.Default();
            ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            PlayerProfileState profile = _session != null ? _session.Profile : null;
            ProfileSaveRecord active = _catalog != null ? _catalog.ActiveProfile : null;

            int workbenchLevel = profile != null ? profile.BunkerWorkbenchLevel : (active != null ? active.BunkerWorkbenchLevel : 1);
            int medbayLevel = profile != null ? profile.BunkerMedbayLevel : (active != null ? active.BunkerMedbayLevel : 1);
            int garageLevel = profile != null ? profile.BunkerGarageLevel : (active != null ? active.BunkerGarageLevel : 0);
            bool vehicleUnlocked = profile != null ? profile.VehicleUnlocked : (active != null && active.VehicleUnlocked);
            bool infected = IsCurrentlyInfected();
            int credits = profile != null ? profile.Credits : (active != null ? active.Credits : 0);
            int xp = profile != null ? profile.Xp : (active != null ? active.Xp : 0);
            int playerLevel = bCfg.ComputePlayerLevel(xp);
            CrewAndSkillsConfig csCfg = _crewAndSkillsConfig ?? CrewAndSkillsConfig.Default();
            PlayerProgressionModifiers mods = SkillTreeSystem.ComputeModifiers(profile, csCfg);
            int treatmentCost = bCfg.GetHubTreatmentCostCredits(medbayLevel, _hubTreatmentCostCredits, mods);

            if (_bunkerPlayerLevelPill != null)
            {
                _bunkerPlayerLevelPill.text = string.Format(CultureInfo.InvariantCulture, "SPIELER ST. {0} ({1} XP)", playerLevel, xp);
            }

            int activeStations = (workbenchLevel > 0 ? 1 : 0) + (medbayLevel > 0 ? 1 : 0) + (garageLevel > 0 ? 1 : 0);
            if (_bunkerActiveCount != null)
            {
                _bunkerActiveCount.text = string.Format(CultureInfo.InvariantCulture, "{0} / 6 STATIONEN AKTIV", activeStations);
            }

            if (_bunkerVehiclePill != null)
            {
                _bunkerVehiclePill.text = vehicleUnlocked ? "FUHRPARK: FAHRZEUG BEREIT" : "FUHRPARK: KEIN FAHRZEUG";
                _bunkerVehiclePill.RemoveFromClassList("micro-pill-danger");
                _bunkerVehiclePill.RemoveFromClassList("micro-pill-moss");
                _bunkerVehiclePill.AddToClassList(vehicleUnlocked ? "micro-pill-moss" : "micro-pill-danger");
            }

            RenderFeedbackBanner(_bunkerFeedbackBanner, _bunkerFeedbackText, _bunkerFeedbackMessage, _bunkerFeedbackIsWarning);

            // 1. Werkbank
            if (_bunkerWorkbenchLevel != null)
            {
                _bunkerWorkbenchLevel.text = string.Format(CultureInfo.InvariantCulture, "STUFE {0} / 3", workbenchLevel);
            }
            UpdateLevelBars(_bunkerWorkbenchBars, workbenchLevel, "level-seg-on");
            if (_bunkerWorkbenchBonus != null)
            {
                _bunkerWorkbenchBonus.text = workbenchLevel switch
                {
                    >= 3 => "Aktiv (Max): 9mm-Handladung, Großpaket ×24, KFZ-Teile & 9mm-Dienstpistolen-Montage.",
                    2 => "Aktiv: 9mm-Handladung ×12/×24 & KFZ-Reparatursatz. Stufe 3 schaltet 9mm-Pistolen-Bau frei.",
                    _ => "Aktiv: 9mm-Handladung (×12). Stufe 2 schaltet Großmunition (×24) & KFZ-Teile frei."
                };
            }
            RenderBunkerUpgradeControls(
                BunkerProgressionService.EvaluateStationUpgrade(profile, BunkerStationType.Workbench, bCfg, mods),
                _bunkerWorkbenchReq,
                _bunkerUpgradeWorkbenchBtn,
                iCfg);

            // 2. Sanitätsstation
            if (_bunkerMedbayLevel != null)
            {
                _bunkerMedbayLevel.text = string.Format(CultureInfo.InvariantCulture, "STUFE {0} / 3", medbayLevel);
            }
            UpdateLevelBars(_bunkerMedbayBars, medbayLevel, "level-seg-on");
            if (_bunkerMedbayBonus != null)
            {
                _bunkerMedbayBonus.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Behandlungskosten: {0} CR (St. 1: {1} · St. 2: {2} · St. 3: {3} CR). {4}",
                    treatmentCost,
                    bCfg.MedbayLevel1TreatmentCostCredits,
                    bCfg.MedbayLevel2TreatmentCostCredits,
                    bCfg.MedbayLevel3TreatmentCostCredits,
                    medbayLevel >= 3 ? "Gegenmittel-Synthese aktiv." : (medbayLevel == 2 ? "Medkit-Crafting aktiv." : "Verband-Herstellung aktiv."));
            }

            if (_bunkerMedbayStatus != null)
            {
                _bunkerMedbayStatus.RemoveFromClassList("module-meta-danger");
                if (infected)
                {
                    _bunkerMedbayStatus.text = "ALARM: INFEKTION ERKANNT · DEKONTAMINATION NÖTIG";
                    _bunkerMedbayStatus.AddToClassList("module-meta-danger");
                }
                else
                {
                    _bunkerMedbayStatus.text = "STATUS: SAUBER · KEINE INFEKTION";
                }
            }

            SetVisible(_bunkerMedbayTreatButton, infected);
            if (_bunkerMedbayTreatButton != null)
            {
                _bunkerMedbayTreatButton.text = string.Format(CultureInfo.InvariantCulture, "BEHANDELN ({0} CR)", treatmentCost);
                _bunkerMedbayTreatButton.SetEnabled(infected && credits >= treatmentCost);
            }
            RenderBunkerUpgradeControls(
                BunkerProgressionService.EvaluateStationUpgrade(profile, BunkerStationType.Medbay, bCfg, mods),
                _bunkerMedbayReq,
                _bunkerUpgradeMedbayBtn,
                iCfg);

            // 3. Garage
            if (_bunkerGarageLevel != null)
            {
                _bunkerGarageLevel.RemoveFromClassList("pill-vehicle");
                _bunkerGarageLevel.RemoveFromClassList("pill-ready");
                _bunkerGarageLevel.text = garageLevel > 0
                    ? string.Format(CultureInfo.InvariantCulture, "STUFE {0} / 3", garageLevel)
                    : "STUFE 0 · GESPERRT";
                _bunkerGarageLevel.AddToClassList(garageLevel > 0 ? "pill-ready" : "pill-vehicle");
            }
            UpdateLevelBars(_bunkerGarageBars, garageLevel, "level-seg-amber");
            if (_bunkerGarageBonus != null)
            {
                _bunkerGarageBonus.text = garageLevel switch
                {
                    >= 3 => "Voll ausgerüsteter Fuhrpark für tiefe Sperrzonen-Expeditionen.",
                    2 => "Verstärkte Hebebühne aktiv. Einsatzfahrzeug-Wartung bereit.",
                    1 => "Werkstatt-Bucht offen: Einsatzfahrzeug-Montage freigeschaltet!",
                    _ => "Schaltet ab Stufe 1 die Fahrzeug-Montage frei, um äußere Sektoren (04–06) zu erreichen."
                };
            }
            RenderBunkerUpgradeControls(
                BunkerProgressionService.EvaluateStationUpgrade(profile, BunkerStationType.Garage, bCfg, mods),
                _bunkerGarageReq,
                _bunkerUpgradeGarageBtn,
                iCfg);

            // 4. Dedicated Vehicle Assembly & Unlock Panel
            VehicleUnlockEvaluation vehEval = BunkerProgressionService.EvaluateVehicleUnlock(profile, bCfg, mods);
            VehicleUnlockConfig vehCfg = bCfg.VehicleUnlock;

            if (_bunkerVehiclePanel != null)
            {
                _bunkerVehiclePanel.RemoveFromClassList("vehicle-assembly-unlocked");
                if (vehEval.AlreadyUnlocked)
                {
                    _bunkerVehiclePanel.AddToClassList("vehicle-assembly-unlocked");
                }
            }

            if (_bunkerVehicleTitle != null)
            {
                _bunkerVehicleTitle.text = vehCfg.DisplayName.ToUpperInvariant();
            }

            if (_bunkerVehicleDesc != null)
            {
                _bunkerVehicleDesc.text = vehEval.AlreadyUnlocked
                    ? "Einsatzfahrzeug ist vollständig montiert und fahrbereit! Im Tab EINSATZ ist die Fahrzeug-Sperre für die äußeren Sektoren 04–06 dauerhaft aufgehoben."
                    : vehCfg.EffectSummaryDe;
            }

            if (_bunkerVehicleStatusPill != null)
            {
                _bunkerVehicleStatusPill.RemoveFromClassList("pill-vehicle");
                _bunkerVehicleStatusPill.RemoveFromClassList("pill-ready");
                _bunkerVehicleStatusPill.RemoveFromClassList("pill-foot");
                if (vehEval.AlreadyUnlocked)
                {
                    _bunkerVehicleStatusPill.text = "EINSATZBEREIT";
                    _bunkerVehicleStatusPill.AddToClassList("pill-ready");
                }
                else if (vehEval.CanUnlock)
                {
                    _bunkerVehicleStatusPill.text = "MONTAGEBEREIT";
                    _bunkerVehicleStatusPill.AddToClassList("pill-foot");
                }
                else
                {
                    _bunkerVehicleStatusPill.text = "GESPERRT";
                    _bunkerVehicleStatusPill.AddToClassList("pill-vehicle");
                }
            }

            if (_bunkerVehicleReqsList != null)
            {
                _bunkerVehicleReqsList.Clear();
                if (vehEval.AlreadyUnlocked)
                {
                    AddRequirementChip(_bunkerVehicleReqsList, "FAHRZEUG AKTIV · SEKTOREN 04–06 FREIGESCHALTET", isMet: true);
                }
                else
                {
                    AddRequirementChip(
                        _bunkerVehicleReqsList,
                        string.Format(CultureInfo.InvariantCulture, "GARAGE ST. {0}/{1}", garageLevel, vehCfg.RequiredGarageLevel),
                        vehEval.MeetsGarageLevel);

                    for (int i = 0; i < vehCfg.RequiredMaterials.Count; i++)
                    {
                        ItemStack req = vehCfg.RequiredMaterials[i];
                        int owned = profile != null ? profile.Stash.GetCount(req.ItemId) : 0;
                        string matName = iCfg.GetDisplayName(req.ItemId);
                        AddRequirementChip(
                            _bunkerVehicleReqsList,
                            string.Format(CultureInfo.InvariantCulture, "{0}: {1}/{2}", matName, owned, req.Quantity),
                            owned >= req.Quantity);
                    }

                    AddRequirementChip(
                        _bunkerVehicleReqsList,
                        string.Format(CultureInfo.InvariantCulture, "CREDITS: {0}/{1} CR", credits, vehEval.EffectiveCreditsCost),
                        vehEval.MeetsCredits);
                }
            }

            if (_bunkerUnlockVehicleBtn != null)
            {
                if (vehEval.AlreadyUnlocked)
                {
                    _bunkerUnlockVehicleBtn.text = "FAHRZEUG AKTIV";
                    _bunkerUnlockVehicleBtn.SetEnabled(false);
                }
                else
                {
                    _bunkerUnlockVehicleBtn.text = vehEval.CanUnlock
                        ? string.Format(CultureInfo.InvariantCulture, "FREISCHALTEN ({0} CR)", vehEval.EffectiveCreditsCost)
                        : "TEILE / GARAGE FEHLEN";
                    _bunkerUnlockVehicleBtn.SetEnabled(vehEval.CanUnlock);
                }
            }
        }

        private void RenderBunkerUpgradeControls(
            BunkerUpgradeEvaluation eval,
            Label reqLabel,
            Button upgradeButton,
            ItemsAndLoadoutsConfig iCfg)
        {
            if (eval == null)
            {
                return;
            }

            if (eval.IsMaxLevel || eval.NextTier == null)
            {
                if (reqLabel != null)
                {
                    reqLabel.text = "MAXIMALE AUSBAUSTUFE (STUFE 3) ERREICHT";
                }

                if (upgradeButton != null)
                {
                    upgradeButton.text = "MAX. STUFE 3";
                    upgradeButton.SetEnabled(false);
                    upgradeButton.RemoveFromClassList("station-upgrade-btn-ready");
                }

                return;
            }

            BunkerStationTier tier = eval.NextTier;
            var matParts = new List<string>(tier.RequiredMaterials.Count);
            PlayerProfileState profile = _session != null ? _session.Profile : null;
            for (int i = 0; i < tier.RequiredMaterials.Count; i++)
            {
                ItemStack req = tier.RequiredMaterials[i];
                int owned = profile != null ? profile.Stash.GetCount(req.ItemId) : 0;
                matParts.Add(string.Format(CultureInfo.InvariantCulture, "{0} {1}/{2}", iCfg.GetDisplayName(req.ItemId), owned, req.Quantity));
            }

            if (reqLabel != null)
            {
                reqLabel.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "ST. {0}: SPIELER-ST. {1} ODER {2} + {3} CR",
                    tier.TargetLevel,
                    tier.RequiredPlayerLevel,
                    string.Join(" + ", matParts),
                    eval.EffectiveCreditsCost);
            }

            if (upgradeButton != null)
            {
                upgradeButton.RemoveFromClassList("station-upgrade-btn-ready");
                upgradeButton.SetEnabled(eval.CanUpgrade);
                if (eval.MeetsLevelRequirement)
                {
                    upgradeButton.text = string.Format(CultureInfo.InvariantCulture, "AUSBAU ST. {0} (STUFEN-BONUS)", tier.TargetLevel);
                    upgradeButton.AddToClassList("station-upgrade-btn-ready");
                }
                else if (eval.MeetsMaterialAndCreditsRequirement)
                {
                    upgradeButton.text = string.Format(CultureInfo.InvariantCulture, "AUSBAU ST. {0} ({1} CR + MAT.)", tier.TargetLevel, eval.EffectiveCreditsCost);
                    upgradeButton.AddToClassList("station-upgrade-btn-ready");
                }
                else
                {
                    upgradeButton.text = string.Format(CultureInfo.InvariantCulture, "AUSBAU AUF ST. {0} GESPERRT", tier.TargetLevel);
                }
            }
        }

        private void RenderTradersView()
        {
            TraderCatalogConfig tCfg = _traderCatalog ?? TraderCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            PlayerProfileState profile = _session != null ? _session.Profile : null;
            int credits = profile != null ? profile.Credits : 0;
            int freeCells = profile != null ? profile.StashGrid.FreeCells : StashGridTotalCells;
            int totalCells = profile != null ? profile.StashGrid.TotalCells : StashGridTotalCells;

            if (_traderCreditsPill != null)
            {
                _traderCreditsPill.text = string.Format(CultureInfo.InvariantCulture, "GUTHABEN: {0} CR", credits);
            }

            if (_traderStashCellsPill != null)
            {
                _traderStashCellsPill.text = string.Format(CultureInfo.InvariantCulture, "STASH FREI: {0} / {1}", freeCells, totalCells);
            }

            RenderFeedbackBanner(_traderFeedbackBanner, _traderFeedbackText, _traderFeedbackMessage, _traderFeedbackIsWarning);

            TraderDefinition activeTrader = tCfg.FindById(_selectedTraderId) ?? tCfg.Traders[0];
            _selectedTraderId = activeTrader.TraderId;

            // Update all 3 Trader Selector Cards (live reputation & selection border)
            for (int i = 0; i < tCfg.Traders.Count; i++)
            {
                TraderDefinition trader = tCfg.Traders[i];
                int volume = profile != null ? profile.GetTraderVolume(trader.TraderId) : 0;
                int repLevel = trader.GetReputationLevel(volume);
                int nextThreshold = trader.GetNextThresholdCredits(volume);
                float progress01 = trader.GetProgressToNextLevel01(volume);
                bool isSelected = string.Equals(trader.TraderId, activeTrader.TraderId, StringComparison.Ordinal);

                if (_traderSelectButtons.TryGetValue(trader.TraderId, out Button selBtn) && selBtn != null)
                {
                    selBtn.RemoveFromClassList("trader-card-selected");
                    if (isSelected)
                    {
                        selBtn.AddToClassList("trader-card-selected");
                    }
                }

                Label nameLbl = Root.Q<Label>("trader-name-" + trader.TraderId);
                if (nameLbl != null) nameLbl.text = trader.DisplayName;
                Label facLbl = Root.Q<Label>("trader-faction-" + trader.TraderId);
                if (facLbl != null) facLbl.text = trader.FactionName;
                Label specLbl = Root.Q<Label>("trader-spec-" + trader.TraderId);
                if (specLbl != null) specLbl.text = trader.Specialty;

                Label repLbl = Root.Q<Label>("trader-rep-label-" + trader.TraderId);
                if (repLbl != null)
                {
                    repLbl.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "RUF STUFE {0} ({1})",
                        repLevel,
                        trader.GetReputationTierLabelDe(repLevel));
                }

                Label repVal = Root.Q<Label>("trader-rep-value-" + trader.TraderId);
                if (repVal != null)
                {
                    repVal.text = repLevel >= 3
                        ? string.Format(CultureInfo.InvariantCulture, "MAX ({0} CR)", volume)
                        : string.Format(CultureInfo.InvariantCulture, "{0} / {1} CR", volume, nextThreshold);
                }

                VisualElement repFill = Root.Q("trader-rep-fill-" + trader.TraderId);
                if (repFill != null)
                {
                    repFill.style.width = Length.Percent(Math.Clamp(progress01 * 100f, 3f, 100f));
                }
            }

            int activeVol = profile != null ? profile.GetTraderVolume(activeTrader.TraderId) : 0;
            int activeRep = activeTrader.GetReputationLevel(activeVol);

            if (_traderOffersHeading != null)
            {
                _traderOffersHeading.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "SORTIMENT · {0} (RUF ST. {1})",
                    activeTrader.DisplayName.ToUpperInvariant(),
                    activeRep);
            }

            if (_traderOffersRepHint != null)
            {
                _traderOffersRepHint.text = activeRep >= 3
                    ? "ALLE STUFEN FREIGESCHALTET"
                    : string.Format(CultureInfo.InvariantCulture, "NÄCHSTE STUFE BEI {0} CR UMSATZ", activeTrader.GetNextThresholdCredits(activeVol));
            }

            if (_traderSellBonusHint != null)
            {
                _traderSellBonusHint.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "BONUS-ANKAUF: {0}",
                    activeTrader.Specialty.ToUpperInvariant());
            }

            // Populate Buy Offers
            if (_traderOffersList != null)
            {
                _traderOffersList.Clear();
                for (int i = 0; i < activeTrader.Offers.Count; i++)
                {
                    TraderOfferDefinition offer = activeTrader.Offers[i];
                    bool hasDef = iCfg.TryGetItem(offer.ItemId, out ItemDefinition def);
                    ItemCategory cat = hasDef ? def.Category : ItemCategory.Loot;
                    bool repMet = activeRep >= offer.RequiredRepLevel;
                    bool canBuy = TraderService.CanBuyOffer(profile, activeTrader.TraderId, offer.OfferId, tCfg, iCfg, out TradeFailureReason failReason, out _);

                    var row = new VisualElement();
                    row.AddToClassList("trade-item-row");
                    if (!repMet)
                    {
                        row.AddToClassList("trade-item-row-locked");
                    }

                    var iconBox = new VisualElement();
                    iconBox.AddToClassList("trade-item-icon");
                    Texture2D tex = ResolveItemIcon(offer.ItemId, cat);
                    if (tex != null) iconBox.style.backgroundImage = new StyleBackground(tex);

                    var copy = new VisualElement();
                    copy.AddToClassList("trade-item-copy");

                    var titleRow = new VisualElement();
                    titleRow.AddToClassList("trade-item-title-row");

                    string titleText = offer.BundleQuantity > 1
                        ? string.Format(CultureInfo.InvariantCulture, "{0} (×{1})", hasDef ? def.DisplayName : offer.ItemId, offer.BundleQuantity)
                        : (hasDef ? def.DisplayName : offer.ItemId);
                    var nameLabel = new Label(titleText);
                    nameLabel.AddToClassList("trade-item-name");
                    titleRow.Add(nameLabel);

                    var repPill = new Label(string.Format(CultureInfo.InvariantCulture, "RUF ST. {0}", offer.RequiredRepLevel));
                    repPill.AddToClassList("status-pill");
                    repPill.AddToClassList(repMet ? "pill-ready" : "pill-vehicle");
                    titleRow.Add(repPill);

                    string dimStr = hasDef ? string.Format(CultureInfo.InvariantCulture, "{0}×{1}", def.GridWidth, def.GridHeight) : "1×1";
                    float weightVal = hasDef ? def.WeightKg * offer.BundleQuantity : 0.25f;
                    var metaLabel = new Label(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} · Raster {1} · {2:0.0} kg",
                        GetCategoryGermanLabel(offer.ItemId, cat),
                        dimStr,
                        weightVal));
                    metaLabel.AddToClassList("trade-item-meta");

                    copy.Add(titleRow);
                    copy.Add(metaLabel);

                    string capturedTraderId = activeTrader.TraderId;
                    string capturedOfferId = offer.OfferId;
                    var buyBtn = new Button(() =>
                    {
                        EmitClickFeedback();
                        TraderBuyRequested?.Invoke(capturedTraderId, capturedOfferId);
                    });
                    buyBtn.name = "trader-buy-" + offer.OfferId;
                    buyBtn.AddToClassList("secondary-button");
                    buyBtn.AddToClassList("trade-buy-btn");
                    if (!repMet)
                    {
                        buyBtn.text = string.Format(CultureInfo.InvariantCulture, "GESPERRT ST.{0}", offer.RequiredRepLevel);
                    }
                    else if (failReason == TradeFailureReason.InsufficientStashSpace)
                    {
                        buyBtn.text = "STASH VOLL";
                    }
                    else
                    {
                        buyBtn.text = string.Format(CultureInfo.InvariantCulture, "KAUFEN ({0} CR)", offer.PriceCredits);
                        if (canBuy) buyBtn.AddToClassList("station-upgrade-btn-ready");
                    }
                    buyBtn.SetEnabled(canBuy);

                    row.Add(iconBox);
                    row.Add(copy);
                    row.Add(buyBtn);
                    _traderOffersList.Add(row);
                }
            }

            // Populate Player Stash Sell List
            if (_traderSellList != null)
            {
                _traderSellList.Clear();
                List<ItemStack> stashStacks = profile != null ? profile.Stash.ToSortedList() : new List<ItemStack>();
                if (stashStacks.Count == 0)
                {
                    var empty = new Label("Stash ist leer. Finde Bergungsgut im Einsatz, um es hier zu verkaufen.");
                    empty.AddToClassList("empty-hint");
                    _traderSellList.Add(empty);
                }
                else
                {
                    PlayerProgressionModifiers tradeMods = SkillTreeSystem.ComputeModifiers(profile, _crewAndSkillsConfig ?? CrewAndSkillsConfig.Default());
                    for (int i = 0; i < stashStacks.Count; i++)
                    {
                        ItemStack stack = stashStacks[i];
                        bool hasDef = iCfg.TryGetItem(stack.ItemId, out ItemDefinition def);
                        ItemCategory cat = hasDef ? def.Category : ItemCategory.Loot;
                        int unitSellPrice = TraderService.ComputeSellTotalCredits(profile, activeTrader.TraderId, stack.ItemId, 1, tCfg, iCfg, tradeMods);
                        int allSellPrice = unitSellPrice * stack.Quantity;
                        bool preferred = hasDef && activeTrader.PrefersItem(def);

                        var row = new VisualElement();
                        row.AddToClassList("trade-item-row");
                        if (preferred)
                        {
                            row.AddToClassList("trade-item-row-preferred");
                        }

                        var iconBox = new VisualElement();
                        iconBox.AddToClassList("trade-item-icon");
                        Texture2D tex = ResolveItemIcon(stack.ItemId, cat);
                        if (tex != null) iconBox.style.backgroundImage = new StyleBackground(tex);

                        var copy = new VisualElement();
                        copy.AddToClassList("trade-item-copy");

                        var titleRow = new VisualElement();
                        titleRow.AddToClassList("trade-item-title-row");
                        var nameLabel = new Label(string.Format(CultureInfo.InvariantCulture, "{0} ×{1}", hasDef ? def.DisplayName : stack.ItemId, stack.Quantity));
                        nameLabel.AddToClassList("trade-item-name");
                        titleRow.Add(nameLabel);

                        if (preferred)
                        {
                            var bonusPill = new Label("TOP-PREIS");
                            bonusPill.AddToClassList("status-pill");
                            bonusPill.AddToClassList("pill-ready");
                            titleRow.Add(bonusPill);
                        }

                        var metaLabel = new Label(string.Format(
                            CultureInfo.InvariantCulture,
                            "Ankauf: +{0} CR / Stk. · Gesamt: +{1} CR",
                            unitSellPrice,
                            allSellPrice));
                        metaLabel.AddToClassList("trade-item-meta");

                        copy.Add(titleRow);
                        copy.Add(metaLabel);

                        var actions = new VisualElement();
                        actions.AddToClassList("trade-item-actions");

                        string capturedTraderId = activeTrader.TraderId;
                        string capturedItemId = stack.ItemId;
                        int capturedQty = stack.Quantity;

                        var sellOneBtn = new Button(() =>
                        {
                            EmitClickFeedback();
                            TraderSellRequested?.Invoke(capturedTraderId, capturedItemId, 1);
                        });
                        sellOneBtn.name = "trader-sell-one-" + stack.ItemId;
                        sellOneBtn.text = string.Format(CultureInfo.InvariantCulture, "×1 (+{0})", unitSellPrice);
                        sellOneBtn.AddToClassList("secondary-button");
                        sellOneBtn.AddToClassList("trade-sell-btn");
                        actions.Add(sellOneBtn);

                        if (stack.Quantity > 1)
                        {
                            var sellAllBtn = new Button(() =>
                            {
                                EmitClickFeedback();
                                TraderSellRequested?.Invoke(capturedTraderId, capturedItemId, capturedQty);
                            });
                            sellAllBtn.name = "trader-sell-all-" + stack.ItemId;
                            sellAllBtn.text = "ALLE";
                            sellAllBtn.AddToClassList("ghost-button");
                            sellAllBtn.AddToClassList("trade-sell-all-btn");
                            actions.Add(sellAllBtn);
                        }

                        row.Add(iconBox);
                        row.Add(copy);
                        row.Add(actions);
                        _traderSellList.Add(row);
                    }
                }
            }
        }

        private void RenderCraftingView()
        {
            BunkerAndCraftingConfig bCfg = _bunkerConfig ?? BunkerAndCraftingConfig.Default();
            ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            PlayerProfileState profile = _session != null ? _session.Profile : null;

            int wbLevel = profile != null ? profile.BunkerWorkbenchLevel : 1;
            int medLevel = profile != null ? profile.BunkerMedbayLevel : 1;
            int freeCells = profile != null ? profile.StashGrid.FreeCells : StashGridTotalCells;
            int totalCells = profile != null ? profile.StashGrid.TotalCells : StashGridTotalCells;

            if (_craftingWorkbenchPill != null)
            {
                _craftingWorkbenchPill.text = string.Format(CultureInfo.InvariantCulture, "WERKBANK ST. {0}", wbLevel);
            }

            if (_craftingMedbayPill != null)
            {
                _craftingMedbayPill.text = string.Format(CultureInfo.InvariantCulture, "MEDBAY ST. {0}", medLevel);
            }

            if (_craftingStashCellsPill != null)
            {
                _craftingStashCellsPill.text = string.Format(CultureInfo.InvariantCulture, "FREI: {0}/{1}", freeCells, totalCells);
            }

            RenderFeedbackBanner(_craftingFeedbackBanner, _craftingFeedbackText, _craftingFeedbackMessage, _craftingFeedbackIsWarning);

            if (_craftingRecipeList != null)
            {
                _craftingRecipeList.Clear();
                for (int i = 0; i < bCfg.Recipes.Count; i++)
                {
                    CraftingRecipeDefinition recipe = bCfg.Recipes[i];
                    CraftCheckResult check = CraftingSystem.EvaluateRecipe(profile, recipe.RecipeId, bCfg, iCfg);
                    bool stationMet = profile != null && profile.GetBunkerStationLevel(recipe.RequiredStation) >= recipe.RequiredStationLevel;
                    bool hasOut = iCfg.TryGetItem(recipe.OutputItemId, out ItemDefinition outDef);
                    ItemCategory outCat = hasOut ? outDef.Category : ItemCategory.Loot;

                    var card = new VisualElement();
                    card.AddToClassList("craft-card-live");
                    if (!stationMet)
                    {
                        card.AddToClassList("craft-card-locked");
                    }

                    var icon = new VisualElement();
                    icon.AddToClassList("recipe-icon");
                    Texture2D tex = ResolveItemIcon(recipe.OutputItemId, outCat);
                    if (tex != null) icon.style.backgroundImage = new StyleBackground(tex);

                    var copy = new VisualElement();
                    copy.AddToClassList("recipe-copy");

                    var titleLbl = new Label(recipe.DisplayName);
                    titleLbl.AddToClassList("recipe-title");
                    copy.Add(titleLbl);

                    string outMeta = hasOut
                        ? string.Format(CultureInfo.InvariantCulture, "{0} · Ergebnis: {1}×{2} ({3:0.0} kg)", recipe.Description, outDef.GridWidth, outDef.GridHeight, outDef.WeightKg * recipe.OutputQuantity)
                        : recipe.Description;
                    var descLbl = new Label(outMeta);
                    descLbl.AddToClassList("recipe-sub");
                    copy.Add(descLbl);

                    var ingRow = new VisualElement();
                    ingRow.AddToClassList("craft-ingredients-row");
                    for (int k = 0; k < recipe.Ingredients.Count; k++)
                    {
                        ItemStack ing = recipe.Ingredients[k];
                        int owned = profile != null ? profile.Stash.GetCount(ing.ItemId) : 0;
                        AddRequirementChip(
                            ingRow,
                            string.Format(CultureInfo.InvariantCulture, "{0}: {1}/{2}", iCfg.GetDisplayName(ing.ItemId), owned, ing.Quantity),
                            owned >= ing.Quantity);
                    }
                    copy.Add(ingRow);

                    var actionCol = new VisualElement();
                    actionCol.AddToClassList("craft-action-col");

                    string stationTag = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} ST. {1}",
                        recipe.RequiredStation == BunkerStationType.Medbay ? "MEDBAY" : "WERKBANK",
                        recipe.RequiredStationLevel);
                    var stationPill = new Label(stationTag);
                    stationPill.AddToClassList("status-pill");
                    stationPill.AddToClassList("status-pill-last");
                    stationPill.AddToClassList(stationMet ? "pill-ready" : "pill-vehicle");
                    actionCol.Add(stationPill);

                    string capturedRecipeId = recipe.RecipeId;
                    var craftBtn = new Button(() =>
                    {
                        EmitClickFeedback();
                        CraftRecipeRequested?.Invoke(capturedRecipeId);
                    });
                    craftBtn.name = "craft-btn-" + recipe.RecipeId;
                    craftBtn.AddToClassList("secondary-button");
                    craftBtn.AddToClassList("craft-execute-btn");
                    if (check.CanCraft)
                    {
                        craftBtn.text = "HERSTELLEN";
                        craftBtn.AddToClassList("station-upgrade-btn-ready");
                    }
                    else if (check.FailureReason == CraftFailureReason.StationLevelTooLow)
                    {
                        craftBtn.text = "STATION GESPERRT";
                    }
                    else if (check.FailureReason == CraftFailureReason.InsufficientStashSpace)
                    {
                        craftBtn.text = "STASH VOLL";
                    }
                    else
                    {
                        craftBtn.text = "MATERIAL FEHLT";
                    }
                    craftBtn.SetEnabled(check.CanCraft);
                    actionCol.Add(craftBtn);

                    card.Add(icon);
                    card.Add(copy);
                    card.Add(actionCol);
                    _craftingRecipeList.Add(card);
                }
            }

            if (_craftingMaterialsSummary != null)
            {
                _craftingMaterialsSummary.Clear();
                string[] trackedMaterials =
                {
                    "loot_scrap_metal",
                    "loot_electronics",
                    "loot_med_supplies",
                    "loot_vehicle_parts",
                    "med_bandage",
                    "loot_water_bottle"
                };

                for (int i = 0; i < trackedMaterials.Length; i++)
                {
                    string itemId = trackedMaterials[i];
                    int count = profile != null ? profile.Stash.GetCount(itemId) : 0;
                    bool hasDef = iCfg.TryGetItem(itemId, out ItemDefinition def);
                    ItemCategory cat = hasDef ? def.Category : ItemCategory.Loot;

                    var tile = new VisualElement();
                    tile.AddToClassList("craft-mat-tile");

                    var icon = new VisualElement();
                    icon.AddToClassList("craft-mat-icon");
                    Texture2D tex = ResolveItemIcon(itemId, cat);
                    if (tex != null) icon.style.backgroundImage = new StyleBackground(tex);

                    var nameLbl = new Label(hasDef ? def.DisplayName : itemId);
                    nameLbl.AddToClassList("craft-mat-name");

                    var qtyLbl = new Label(string.Format(CultureInfo.InvariantCulture, "×{0}", count));
                    qtyLbl.AddToClassList("craft-mat-qty");

                    tile.Add(icon);
                    tile.Add(nameLbl);
                    tile.Add(qtyLbl);
                    _craftingMaterialsSummary.Add(tile);
                }
            }
        }

        private static void AddRequirementChip(VisualElement parent, string text, bool isMet)
        {
            if (parent == null) return;
            var chip = new Label(text);
            chip.AddToClassList("req-chip");
            chip.AddToClassList(isMet ? "req-chip-ok" : "req-chip-miss");
            parent.Add(chip);
        }

        private static void RenderFeedbackBanner(VisualElement banner, Label textLabel, string message, bool isWarning)
        {
            if (textLabel != null)
            {
                textLabel.text = message ?? string.Empty;
            }

            if (banner != null)
            {
                banner.RemoveFromClassList("econ-feedback-warn");
                if (isWarning)
                {
                    banner.AddToClassList("econ-feedback-warn");
                }
            }
        }

        private void RenderCrewView()
        {
            CrewAndSkillsConfig csCfg = _crewAndSkillsConfig ?? CrewAndSkillsConfig.Default();
            PlayerProfileState profile = _session != null ? _session.Profile : null;
            int activeCount = profile != null ? profile.RecruitedCrewCount : 0;
            int maxSlots = csCfg.Crew.MaxActiveSlots;
            CrewSupplyStatus supplyStatus = CrewSystem.GetSupplyStatus(profile);
            CrewUpkeepRequirement upkeep = CrewSystem.ComputeUpkeepRequirement(profile, csCfg);
            int foodStock = profile != null ? profile.Stash.GetCount(csCfg.Crew.FoodItemId) : 0;
            int waterStock = profile != null ? profile.Stash.GetCount(csCfg.Crew.WaterItemId) : 0;

            if (_crewCountPill != null)
            {
                _crewCountPill.text = string.Format(CultureInfo.InvariantCulture, "AKTIVE CREW: {0} / {1}", activeCount, maxSlots);
            }

            if (_crewSupplyStatusPill != null)
            {
                _crewSupplyStatusPill.RemoveFromClassList("micro-pill-moss");
                _crewSupplyStatusPill.RemoveFromClassList("micro-pill-danger");
                _crewSupplyStatusPill.RemoveFromClassList("micro-pill-amber");
                if (supplyStatus == CrewSupplyStatus.Supplied)
                {
                    _crewSupplyStatusPill.text = "STATUS: VERSORGT";
                    _crewSupplyStatusPill.AddToClassList("micro-pill-moss");
                }
                else if (supplyStatus == CrewSupplyStatus.Undersupplied)
                {
                    _crewSupplyStatusPill.text = "STATUS: UNTERVERSORGT";
                    _crewSupplyStatusPill.AddToClassList("micro-pill-danger");
                }
                else
                {
                    _crewSupplyStatusPill.text = "KEINE CREW AKTIV";
                }
            }

            if (_crewUpkeepPill != null)
            {
                _crewUpkeepPill.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "BEDARF: {0} KONS. · {1} WASSER / RAID",
                    upkeep.FoodCount,
                    upkeep.WaterCount);
            }

            if (_crewSupplyStrip != null)
            {
                _crewSupplyStrip.RemoveFromClassList("crew-supply-strip-warn");
                if (supplyStatus == CrewSupplyStatus.Undersupplied)
                {
                    _crewSupplyStrip.AddToClassList("crew-supply-strip-warn");
                }
            }

            if (_crewStockFoodValue != null)
            {
                _crewStockFoodValue.text = string.Format(CultureInfo.InvariantCulture, "Konserven: {0} (Bedarf: {1})", foodStock, upkeep.FoodCount);
            }

            if (_crewStockWaterValue != null)
            {
                _crewStockWaterValue.text = string.Format(CultureInfo.InvariantCulture, "Wasser: {0} (Bedarf: {1})", waterStock, upkeep.WaterCount);
            }

            SetVisible(_crewCookSavingsPill, upkeep.CookFoodSavings > 0);
            if (_crewCookSavingsPill != null && upkeep.CookFoodSavings > 0)
            {
                _crewCookSavingsPill.text = string.Format(CultureInfo.InvariantCulture, "KOCH-EFFIZIENZ: -{0} KONSERVE / RAID", upkeep.CookFoodSavings);
            }

            bool isUndersupplied = supplyStatus == CrewSupplyStatus.Undersupplied;
            SetVisible(_crewResupplyButton, isUndersupplied);
            if (_crewResupplyButton != null && isUndersupplied)
            {
                bool canResupply = CrewSystem.CanResupplyCrew(profile, csCfg, out _, out _);
                _crewResupplyButton.SetEnabled(canResupply);
                _crewResupplyButton.text = canResupply
                    ? string.Format(CultureInfo.InvariantCulture, "NACHVERSORGEN ({0}K/{1}W)", upkeep.FoodCount, upkeep.WaterCount)
                    : "VORRÄTE FEHLEN";
            }

            string feedbackMsg = isUndersupplied && !_crewFeedbackIsWarning
                ? "WARNUNG: CREW UNTERVERSORGT! Alle Crew-Boni sind pausiert. Nachversorgen aus dem Stash reaktiviert alle Boni sofort."
                : _crewFeedbackMessage;
            bool feedbackWarn = _crewFeedbackIsWarning || isUndersupplied;
            RenderFeedbackBanner(_crewFeedbackBanner, _crewFeedbackText, feedbackMsg, feedbackWarn);

            if (_crewRolesRowTop == null || _crewRolesRowBottom == null)
            {
                return;
            }

            _crewRolesRowTop.Clear();
            _crewRolesRowBottom.Clear();

            IReadOnlyList<CrewRoleDefinition> roles = csCfg.Crew.Roles;
            for (int i = 0; i < roles.Count; i++)
            {
                CrewRoleDefinition role = roles[i];
                bool hired = profile != null && profile.HasCrewRole(role.RoleId);
                CrewFailureReason hireFail = CrewFailureReason.None;
                bool canHire = !hired && CrewSystem.CanHireRole(profile, role.RoleId, csCfg, out hireFail, out _);
                bool isTopRow = i < 3;
                bool isLastInRow = (i == 2);

                var card = new VisualElement();
                card.name = "crew-card-" + role.RoleId;
                card.AddToClassList("crew-card-live");
                if (isLastInRow) card.AddToClassList("crew-card-last");

                if (hired)
                {
                    card.AddToClassList(isUndersupplied ? "crew-card-undersupplied" : "crew-card-supplied");
                }

                var topBlock = new VisualElement();
                var headerRow = new VisualElement();
                headerRow.AddToClassList("module-card-top");

                var titleStack = new VisualElement();
                var roleEyebrow = new Label(role.RoleTitle.ToUpperInvariant());
                roleEyebrow.AddToClassList("crew-role-eyebrow");
                var nameLabel = new Label(role.DisplayName);
                nameLabel.AddToClassList("crew-role-name");
                titleStack.Add(roleEyebrow);
                titleStack.Add(nameLabel);

                var statusPill = new Label();
                statusPill.name = "crew-status-" + role.RoleId;
                statusPill.AddToClassList("status-pill");
                statusPill.AddToClassList("status-pill-last");
                if (hired && !isUndersupplied)
                {
                    statusPill.text = "AKTIV · VERSORGT";
                    statusPill.AddToClassList("pill-ready");
                }
                else if (hired)
                {
                    statusPill.text = "UNTERVERSORGT";
                    statusPill.AddToClassList("pill-vehicle");
                }
                else
                {
                    statusPill.text = "VERFÜGBAR";
                    statusPill.AddToClassList("pill-upcoming");
                }

                headerRow.Add(titleStack);
                headerRow.Add(statusPill);
                topBlock.Add(headerRow);

                var descLabel = new Label(role.Description);
                descLabel.AddToClassList("crew-role-desc");
                topBlock.Add(descLabel);

                var bonusLabel = new Label(
                    hired && isUndersupplied
                        ? "PAUSIERT: " + role.BonusSummaryDe
                        : "BONUS: " + role.BonusSummaryDe);
                bonusLabel.AddToClassList("crew-role-bonus");
                if (hired && isUndersupplied)
                {
                    bonusLabel.AddToClassList("crew-role-bonus-paused");
                }
                topBlock.Add(bonusLabel);

                var footerRow = new VisualElement();
                footerRow.AddToClassList("crew-card-actions");

                var costLabel = new Label(role.GetUpkeepLabelDe().ToUpperInvariant());
                costLabel.AddToClassList("crew-cost");
                footerRow.Add(costLabel);

                string capturedRoleId = role.RoleId;
                if (hired)
                {
                    var dismissBtn = new Button(() =>
                    {
                        EmitClickFeedback();
                        CrewDismissRequested?.Invoke(capturedRoleId);
                    });
                    dismissBtn.name = "crew-dismiss-" + role.RoleId;
                    dismissBtn.text = "ENTLASSEN";
                    dismissBtn.AddToClassList("ghost-button");
                    dismissBtn.AddToClassList("crew-action-btn");
                    footerRow.Add(dismissBtn);
                }
                else
                {
                    var hireBtn = new Button(() =>
                    {
                        EmitClickFeedback();
                        CrewHireRequested?.Invoke(capturedRoleId);
                    });
                    hireBtn.name = "crew-hire-" + role.RoleId;
                    hireBtn.AddToClassList("secondary-button");
                    hireBtn.AddToClassList("crew-action-btn");
                    if (canHire)
                    {
                        hireBtn.text = string.Format(CultureInfo.InvariantCulture, "REKRUTIEREN ({0} CR)", role.HireCostCredits);
                        hireBtn.AddToClassList("station-upgrade-btn-ready");
                    }
                    else if (hireFail == CrewFailureReason.CrewFull)
                    {
                        hireBtn.text = "PLÄTZE VOLL (4/4)";
                    }
                    else
                    {
                        hireBtn.text = string.Format(CultureInfo.InvariantCulture, "BENÖTIGT {0} CR", role.HireCostCredits);
                    }
                    hireBtn.SetEnabled(canHire);
                    footerRow.Add(hireBtn);
                }

                card.Add(topBlock);
                card.Add(footerRow);

                if (isTopRow)
                {
                    _crewRolesRowTop.Add(card);
                }
                else
                {
                    _crewRolesRowBottom.Add(card);
                }
            }

            // 6th Slot in 3x2 grid: Active Crew Bonuses & Supply Protocol Summary
            var summaryCard = new VisualElement();
            summaryCard.name = "crew-summary-card";
            summaryCard.AddToClassList("crew-card-live");
            summaryCard.AddToClassList("crew-card-summary");
            summaryCard.AddToClassList("crew-card-last");

            var sumHeader = new VisualElement();
            sumHeader.AddToClassList("module-card-top");
            var sumTitleStack = new VisualElement();
            var sumEye = new Label("BUNKER-PROTOKOLL // LIVE");
            sumEye.AddToClassList("crew-role-eyebrow");
            var sumTitle = new Label("AKTIVE CREW-BONI");
            sumTitle.AddToClassList("crew-role-name");
            sumTitleStack.Add(sumEye);
            sumTitleStack.Add(sumTitle);

            var sumPill = new Label();
            sumPill.AddToClassList("status-pill");
            sumPill.AddToClassList("status-pill-last");
            if (supplyStatus == CrewSupplyStatus.Supplied)
            {
                sumPill.text = "BONI AKTIV";
                sumPill.AddToClassList("pill-ready");
            }
            else if (supplyStatus == CrewSupplyStatus.Undersupplied)
            {
                sumPill.text = "PAUSIERT";
                sumPill.AddToClassList("pill-vehicle");
            }
            else
            {
                sumPill.text = "INAKTIV";
                sumPill.AddToClassList("pill-upcoming");
            }

            sumHeader.Add(sumTitleStack);
            sumHeader.Add(sumPill);
            summaryCard.Add(sumHeader);

            var sumList = new VisualElement();
            sumList.AddToClassList("crew-summary-list");
            if (activeCount == 0)
            {
                var emptyLine = new Label("Noch keine Spezialisten rekrutiert. Rekrutierte NPCs bleiben dauerhaft im Bunker (kein Permadeath) und unterstützen dich im Hub & Raid.");
                emptyLine.AddToClassList("crew-role-desc");
                sumList.Add(emptyLine);
            }
            else if (isUndersupplied)
            {
                var warnLine = new Label("Alle Crew-Boni pausiert! Deine Spezialisten bleiben im Bunker — klicke oben auf NACHVERSORGEN, sobald genug Konserven & Wasser im Stash sind.");
                warnLine.AddToClassList("crew-summary-line");
                warnLine.AddToClassList("crew-summary-line-warn");
                sumList.Add(warnLine);
            }
            else
            {
                for (int i = 0; i < roles.Count; i++)
                {
                    if (profile != null && profile.HasCrewRole(roles[i].RoleId))
                    {
                        var line = new Label(string.Format(CultureInfo.InvariantCulture, "• {0}: {1}", roles[i].RoleTitle, roles[i].BonusSummaryDe));
                        line.AddToClassList("crew-summary-line");
                        sumList.Add(line);
                    }
                }
            }

            summaryCard.Add(sumList);
            var sumFoot = new Label("MAX. 4 PLÄTZE · VERBRAUCH NACH JEDEM RAID");
            sumFoot.AddToClassList("crew-cost");
            summaryCard.Add(sumFoot);
            _crewRolesRowBottom.Add(summaryCard);
        }

        private void RenderCharacterView()
        {
            CrewAndSkillsConfig csCfg = _crewAndSkillsConfig ?? CrewAndSkillsConfig.Default();
            ProfileSaveRecord active = _catalog != null ? _catalog.ActiveProfile : null;
            PlayerProfileState profile = _session != null ? _session.Profile : null;
            string displayName = active != null ? active.DisplayName : "Überlebender";
            int xp = profile != null ? profile.Xp : (active != null ? active.Xp : 0);
            int raids = profile != null ? profile.RaidsCompleted : (active != null ? active.RaidsCompleted : 0);
            int extracted = profile != null ? profile.RaidsExtracted : (active != null ? active.RaidsExtracted : 0);
            int died = profile != null ? profile.RaidsDied : (active != null ? active.RaidsDied : 0);
            bool infected = IsCurrentlyInfected();

            int xpStep = csCfg.XpPerPlayerLevel > 0 ? csCfg.XpPerPlayerLevel : XpPerLevel;
            int level = csCfg.ComputePlayerLevel(xp);
            int xpIntoLevel = xp % xpStep;
            float xpPercent = (xpIntoLevel / (float)xpStep) * 100f;

            if (_charProfileName != null) _charProfileName.text = displayName.ToUpperInvariant();
            if (_charLevelLabel != null)
            {
                _charLevelLabel.text = string.Format(CultureInfo.InvariantCulture, "STUFE {0} · VORSTADT-ÜBERLEBENDER", level);
            }

            if (_charXpDetail != null)
            {
                _charXpDetail.text = string.Format(CultureInfo.InvariantCulture, "{0} / {1} XP", xpIntoLevel, xpStep);
            }

            if (_charXpBarFill != null)
            {
                _charXpBarFill.style.width = Length.Percent(Math.Clamp(xpPercent, 2f, 100f));
            }

            if (_charStatusPill != null)
            {
                _charStatusPill.RemoveFromClassList("pill-ready");
                _charStatusPill.RemoveFromClassList("pill-vehicle");
                _charStatusPill.text = infected ? "QUARANTÄNE" : "EINSATZBEREIT";
                _charStatusPill.AddToClassList(infected ? "pill-vehicle" : "pill-ready");
            }

            if (_charRaidsValue != null) _charRaidsValue.text = raids.ToString(CultureInfo.InvariantCulture);
            if (_charExtractedValue != null) _charExtractedValue.text = extracted.ToString(CultureInfo.InvariantCulture);
            if (_charDiedValue != null) _charDiedValue.text = died.ToString(CultureInfo.InvariantCulture);
            if (_charSurvivalRateValue != null)
            {
                _charSurvivalRateValue.text = raids > 0
                    ? string.Format(CultureInfo.InvariantCulture, "{0:0}%", ((float)extracted / raids) * 100f)
                    : "—";
            }

            SkillPointSummary sp = SkillTreeSystem.ComputeSkillPoints(profile, csCfg);
            PlayerProgressionModifiers mods = SkillTreeSystem.ComputeModifiers(profile, csCfg);

            if (_charSkillPointsPill != null)
            {
                _charSkillPointsPill.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "FREIE PUNKTE: {0} ({1} VERTEILT)",
                    sp.AvailablePoints,
                    sp.SpentPoints);
            }

            if (_charRespecButton != null)
            {
                bool canRespec = SkillTreeSystem.CanRespecSkills(profile, csCfg, out _, out _);
                _charRespecButton.text = string.Format(CultureInfo.InvariantCulture, "ZURÜCKSETZEN ({0} CR)", csCfg.RespecCostCredits);
                _charRespecButton.SetEnabled(canRespec);
            }

            RenderFeedbackBanner(_charFeedbackBanner, _charFeedbackText, _characterFeedbackMessage, _characterFeedbackIsWarning);

            // Live Combined Active Bonuses (Crew + Skills) on Left Dossier
            if (_charCrewBonusBadge != null)
            {
                CrewSupplyStatus crewStatus = CrewSystem.GetSupplyStatus(profile);
                _charCrewBonusBadge.RemoveFromClassList("pill-ready");
                _charCrewBonusBadge.RemoveFromClassList("pill-vehicle");
                _charCrewBonusBadge.RemoveFromClassList("pill-upcoming");
                if (crewStatus == CrewSupplyStatus.Supplied)
                {
                    _charCrewBonusBadge.text = string.Format(CultureInfo.InvariantCulture, "CREW: {0} VERSORGT", mods.ActiveSuppliedCrewCount);
                    _charCrewBonusBadge.AddToClassList("pill-ready");
                }
                else if (crewStatus == CrewSupplyStatus.Undersupplied)
                {
                    _charCrewBonusBadge.text = "CREW: PAUSIERT";
                    _charCrewBonusBadge.AddToClassList("pill-vehicle");
                }
                else
                {
                    _charCrewBonusBadge.text = "CREW: 0 AKTIV";
                    _charCrewBonusBadge.AddToClassList("pill-upcoming");
                }
            }

            if (_charActiveBonusesList != null)
            {
                _charActiveBonusesList.Clear();
                List<string> bonusLines = mods.BuildActiveBonusSummaryLinesDe();
                if (bonusLines.Count == 0)
                {
                    var noneLbl = new Label("Noch keine aktiven Boni. Verteile Skillpunkte rechts oder rekrutiere Crew-Spezialisten im Tab CREW.");
                    noneLbl.AddToClassList("empty-hint");
                    _charActiveBonusesList.Add(noneLbl);
                }
                else
                {
                    for (int i = 0; i < bonusLines.Count; i++)
                    {
                        var row = new VisualElement();
                        row.AddToClassList("char-bonus-row");
                        var lbl = new Label(bonusLines[i]);
                        lbl.AddToClassList("char-bonus-text");
                        row.Add(lbl);
                        _charActiveBonusesList.Add(row);
                    }
                }
            }

            // Populate all 3 Skilltree Disciplines dynamically
            RenderSkillBranch(_skillBranchStealth, SkillDiscipline.StealthAndSurvival, profile, csCfg);
            RenderSkillBranch(_skillBranchCombat, SkillDiscipline.CombatAndWeapons, profile, csCfg);
            RenderSkillBranch(_skillBranchTech, SkillDiscipline.ScavengingAndTech, profile, csCfg);
        }

        private void RenderSkillBranch(
            VisualElement container,
            SkillDiscipline discipline,
            PlayerProfileState profile,
            CrewAndSkillsConfig csCfg)
        {
            if (container == null)
            {
                return;
            }

            container.Clear();
            List<SkillDefinition> skills = csCfg.GetSkillsByDiscipline(discipline);
            for (int i = 0; i < skills.Count; i++)
            {
                SkillDefinition skill = skills[i];
                int rank = profile != null ? Math.Clamp(profile.GetSkillRank(skill.SkillId), 0, skill.MaxRank) : 0;
                bool isMax = rank >= skill.MaxRank;
                bool canLearn = SkillTreeSystem.CanAllocateSkill(profile, skill.SkillId, csCfg, out _, out _);

                var node = new VisualElement();
                node.name = "skill-node-" + skill.SkillId;
                node.AddToClassList("skill-node-live");
                if (i == skills.Count - 1) node.AddToClassList("skill-node-last");
                if (isMax) node.AddToClassList("skill-node-maxed");
                else if (rank > 0) node.AddToClassList("skill-node-invested");

                var topBlock = new VisualElement();
                var topRow = new VisualElement();
                topRow.AddToClassList("skill-node-top");

                var titleLbl = new Label(skill.DisplayName);
                titleLbl.AddToClassList("skill-title");

                var rankLbl = new Label(string.Format(CultureInfo.InvariantCulture, "{0}/{1}", rank, skill.MaxRank));
                rankLbl.name = "skill-rank-" + skill.SkillId;
                rankLbl.AddToClassList("skill-rank");

                topRow.Add(titleLbl);
                topRow.Add(rankLbl);
                topBlock.Add(topRow);

                // Visual rank progress bars
                var bars = new VisualElement();
                bars.AddToClassList("skill-rank-bars");
                for (int r = 0; r < skill.MaxRank; r++)
                {
                    var seg = new VisualElement();
                    seg.AddToClassList("skill-rank-seg");
                    if (r == skill.MaxRank - 1) seg.AddToClassList("skill-rank-seg-last");
                    if (r < rank)
                    {
                        seg.AddToClassList(isMax ? "skill-rank-seg-max" : "skill-rank-seg-on");
                    }
                    bars.Add(seg);
                }
                topBlock.Add(bars);

                var descLbl = new Label(skill.Description);
                descLbl.AddToClassList("skill-desc");
                topBlock.Add(descLbl);

                var effectLbl = new Label(skill.EffectPerRankDe);
                effectLbl.AddToClassList("skill-effect-meta");
                topBlock.Add(effectLbl);

                string capturedSkillId = skill.SkillId;
                var learnBtn = new Button(() =>
                {
                    EmitClickFeedback();
                    SkillAllocateRequested?.Invoke(capturedSkillId);
                });
                learnBtn.name = "skill-learn-" + skill.SkillId;
                learnBtn.AddToClassList("secondary-button");
                learnBtn.AddToClassList("skill-learn-btn");
                if (isMax)
                {
                    learnBtn.text = string.Format(CultureInfo.InvariantCulture, "MAX ({0}/{0})", skill.MaxRank);
                }
                else if (canLearn)
                {
                    learnBtn.text = string.Format(CultureInfo.InvariantCulture, "+ LERNEN (RANG {0})", rank + 1);
                    learnBtn.AddToClassList("station-upgrade-btn-ready");
                }
                else
                {
                    learnBtn.text = "KEINE SKILLPUNKTE";
                }
                learnBtn.SetEnabled(canLearn);

                node.Add(topBlock);
                node.Add(learnBtn);
                container.Add(node);
            }
        }

        private void RenderCoopView()
        {
            if (Root == null)
            {
                return;
            }

            ProfileSaveRecord active = _catalog != null ? _catalog.ActiveProfile : null;
            string localName = active != null ? active.DisplayName : "Überlebender";
            int localXp = _session != null ? _session.Profile.Xp : (active != null ? active.Xp : 0);
            int localLevel = Math.Max(1, (localXp / XpPerLevel) + 1);
            int localRaids = _session != null ? _session.Profile.RaidsCompleted : (active != null ? active.RaidsCompleted : 0);
            bool localInfected = IsCurrentlyInfected();
            string localLoadout = BuildLoadoutSummaryText();

            CoopLobbyState lobby = _coopLobbyState;
            bool isHost = lobby != null && lobby.IsHost;
            bool isClient = lobby != null && lobby.IsClient;
            bool isActive = isHost || isClient;
            int memberCount = isActive ? lobby.MemberCount : 1;

            if (_coopModePill != null)
            {
                _coopModePill.RemoveFromClassList("micro-pill-moss");
                _coopModePill.RemoveFromClassList("micro-pill-amber");
                if (isHost)
                {
                    _coopModePill.text = string.Format(CultureInfo.InvariantCulture, "HOST AKTIV · PORT {0}", lobby.EndpointPort);
                    _coopModePill.AddToClassList("micro-pill-moss");
                }
                else if (isClient)
                {
                    string phaseTxt = lobby.ConnectionPhase == CoopConnectionPhase.Connecting ? "VERBINDE" : "CLIENT";
                    _coopModePill.text = string.Format(CultureInfo.InvariantCulture, "{0} · {1}:{2}", phaseTxt, lobby.EndpointAddress, lobby.EndpointPort);
                    _coopModePill.AddToClassList("micro-pill-amber");
                }
                else
                {
                    _coopModePill.text = "MODUS: SOLO";
                }
            }

            if (_coopPlayerCountPill != null)
            {
                _coopPlayerCountPill.text = string.Format(CultureInfo.InvariantCulture, "{0} / 4 SPIELER", memberCount);
            }

            RenderFeedbackBanner(_coopFeedbackBanner, _coopFeedbackText, _coopFeedbackMessage, _coopFeedbackIsWarning);

            SetVisible(_coopHostStartButton, !isActive);
            SetVisible(_coopSessionStopButton, isActive);
            if (_coopSessionStopButton != null)
            {
                _coopSessionStopButton.text = isHost ? "LOBBY BEENDEN" : "TRENNEN";
            }

            if (_coopJoinButton != null)
            {
                _coopJoinButton.SetEnabled(!isActive);
            }
            if (_coopHostPortInput != null)
            {
                _coopHostPortInput.SetEnabled(!isActive);
            }
            if (_coopJoinIpInput != null)
            {
                _coopJoinIpInput.SetEnabled(!isActive);
            }
            if (_coopJoinPortInput != null)
            {
                _coopJoinPortInput.SetEnabled(!isActive);
            }

            // Build dynamic 4-player squad cards
            if (_coopSlotsRow != null)
            {
                _coopSlotsRow.Clear();
                for (int slot = 0; slot < CoopLobbyState.MaxPlayers; slot++)
                {
                    CoopLobbyMember member = isActive ? lobby.GetSlot(slot) : null;
                    if (!isActive && slot == 0)
                    {
                        member = new CoopLobbyMember(
                            0,
                            0UL,
                            isHost: true,
                            new CoopJoinRequest(localName, localLevel, localXp, localRaids, localLoadout, localInfected),
                            isReady: !localInfected);
                    }

                    var card = new VisualElement { name = string.Format(CultureInfo.InvariantCulture, "coop-slot-{0}", slot) };
                    card.AddToClassList("coop-slot");
                    if (slot == CoopLobbyState.MaxPlayers - 1)
                    {
                        card.AddToClassList("coop-slot-last");
                    }

                    var header = new VisualElement();
                    header.AddToClassList("coop-slot-header");
                    var slotNum = new Label(string.Format(CultureInfo.InvariantCulture, "PLATZ 0{0}", slot + 1));
                    slotNum.AddToClassList("micro-label");
                    header.Add(slotNum);

                    if (member != null)
                    {
                        if (member.IsInfectedInHub)
                        {
                            card.AddToClassList("coop-slot-infected");
                        }
                        else if (member.IsHost)
                        {
                            card.AddToClassList("coop-slot-host");
                        }
                        else if (member.IsReady)
                        {
                            card.AddToClassList("coop-slot-client-ready");
                        }
                        else
                        {
                            card.AddToClassList("coop-slot-client-waiting");
                        }

                        string pillText;
                        string pillClass;
                        if (member.IsInfectedInHub)
                        {
                            pillText = member.IsHost ? "HOST · INFIZIERT" : "INFIZIERT";
                            pillClass = "pill-vehicle";
                        }
                        else if (member.IsHost)
                        {
                            pillText = member.IsReady ? "HOST · BEREIT" : "HOST · WARTET";
                            pillClass = member.IsReady ? "pill-ready" : "pill-upcoming";
                        }
                        else
                        {
                            pillText = member.IsReady ? "MITSPIELER · BEREIT" : "WARTET";
                            pillClass = member.IsReady ? "pill-ready" : "pill-upcoming";
                        }

                        var statusPill = new Label(pillText) { name = string.Format(CultureInfo.InvariantCulture, "coop-slot-status-{0}", slot) };
                        statusPill.AddToClassList("status-pill");
                        statusPill.AddToClassList(pillClass);
                        header.Add(statusPill);
                        card.Add(header);

                        var nameLbl = new Label(member.DisplayName.ToUpperInvariant())
                        {
                            name = slot == 0 ? "coop-host-name" : string.Format(CultureInfo.InvariantCulture, "coop-member-name-{0}", slot)
                        };
                        nameLbl.AddToClassList("coop-player-name");
                        card.Add(nameLbl);

                        var statsLbl = new Label(string.Format(
                            CultureInfo.InvariantCulture,
                            "Stufe {0} · {1} XP · {2} Raids",
                            member.PlayerLevel,
                            member.Xp,
                            member.RaidsCompleted))
                        {
                            name = slot == 0 ? "coop-host-stats" : string.Format(CultureInfo.InvariantCulture, "coop-member-stats-{0}", slot)
                        };
                        statsLbl.AddToClassList("coop-player-meta");
                        card.Add(statsLbl);

                        var loadoutBox = new VisualElement();
                        loadoutBox.AddToClassList("coop-loadout-box");
                        var loadoutEyebrow = new Label("AKTIVES LOADOUT");
                        loadoutEyebrow.AddToClassList("micro-label");
                        var loadoutTxt = new Label(member.LoadoutSummary)
                        {
                            name = slot == 0 ? "coop-host-loadout" : string.Format(CultureInfo.InvariantCulture, "coop-member-loadout-{0}", slot)
                        };
                        loadoutTxt.AddToClassList("coop-loadout-text");
                        loadoutBox.Add(loadoutEyebrow);
                        loadoutBox.Add(loadoutTxt);
                        card.Add(loadoutBox);

                        if (isHost && !member.IsHost)
                        {
                            ulong targetId = member.ClientId;
                            var kickBtn = new Button(() =>
                            {
                                EmitClickFeedback();
                                CoopKickRequested?.Invoke(targetId);
                            })
                            {
                                name = string.Format(CultureInfo.InvariantCulture, "coop-kick-btn-{0}", slot),
                                text = "ENTFERNEN"
                            };
                            kickBtn.AddToClassList("danger-button");
                            kickBtn.AddToClassList("coop-kick-btn");
                            card.Add(kickBtn);
                        }
                        else
                        {
                            var foot = new Label(member.IsHost
                                ? "Host ist einzige Simulation-Authority (NGO)."
                                : "Eigener Protagonist, Stash & Secure Container.");
                            foot.AddToClassList("coop-footnote");
                            card.Add(foot);
                        }
                    }
                    else
                    {
                        card.AddToClassList("coop-slot-empty");
                        var openPill = new Label("OFFEN");
                        openPill.AddToClassList("status-pill");
                        openPill.AddToClassList("pill-upcoming");
                        header.Add(openPill);
                        card.Add(header);

                        var title = new Label("FREUND EINLADEN");
                        title.AddToClassList("coop-empty-title");
                        card.Add(title);

                        string descText = isHost
                            ? string.Format(CultureInfo.InvariantCulture, "Beitritt über Host-IP & Port {0}. Sichtbarer 3D-Survivor im Raid.", lobby.EndpointPort)
                            : "Starte oben eine Lobby, damit bis zu 3 Freunde per IP & Port beitreten können.";
                        var desc = new Label(descText);
                        desc.AddToClassList("coop-empty-desc");
                        card.Add(desc);
                    }

                    _coopSlotsRow.Add(card);
                }
            }

            // Synchronized Host Mission Footer
            SectorCatalogConfig secCatalog = _sectorCatalog ?? SectorCatalogConfig.Default();
            string effectiveSectorId = isActive && !string.IsNullOrWhiteSpace(lobby.SelectedSectorId)
                ? lobby.SelectedSectorId
                : _selectedSectorId;
            SectorDefinition sec = secCatalog.FindById(effectiveSectorId) ?? secCatalog.Sectors[0];
            RaidTimeOfDayPreset effectiveTod = isActive ? lobby.SelectedTimeOfDay : _timeOfDayPreset;

            if (_coopMissionSectorValue != null)
            {
                _coopMissionSectorValue.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} · {1}",
                    sec.Code,
                    sec.DisplayName.ToUpperInvariant());
            }

            if (_coopMissionTodValue != null)
            {
                _coopMissionTodValue.text = effectiveTod == RaidTimeOfDayPreset.QuarantineNight
                    ? "QUARANTÄNE-NACHT"
                    : "SPÄTHERBST-TAG";
            }

            if (_coopReadyToggleButton != null)
            {
                CoopLobbyMember localMember = isActive ? lobby.FindMemberByClientId(lobby.LocalClientId) : null;
                bool localReady = localMember != null && localMember.IsReady;
                _coopReadyToggleButton.SetEnabled(isActive && !localInfected);
                _coopReadyToggleButton.text = !isActive
                    ? "BEREIT (LOBBY NÖTIG)"
                    : (localReady ? "STATUS: BEREIT ✓" : "ALS BEREIT MELDEN");
            }

            if (_coopDeployButton != null)
            {
                SectorDeployCheck secCheck = EvaluateCurrentSectorDeployment();
                if (isHost)
                {
                    CoopStartCheck startCheck = lobby.EvaluateStartCoopRaid(lobby.HostClientId, secCheck);
                    _coopDeployButton.SetEnabled(startCheck.CanStart);
                    _coopDeployButton.text = startCheck.CanStart ? "TRUPP-EINSATZ STARTEN" : "TRUPP NOCH NICHT BEREIT";
                }
                else if (isClient)
                {
                    _coopDeployButton.SetEnabled(false);
                    _coopDeployButton.text = "WARTE AUF HOST-START";
                }
                else
                {
                    _coopDeployButton.SetEnabled(secCheck.CanDeploy);
                    _coopDeployButton.text = "SOLO-EINSATZ STARTEN";
                }
            }
        }

        private void RenderFooter()
        {
            SectorCatalogConfig catalog = _sectorCatalog ?? SectorCatalogConfig.Default();
            SectorDefinition sec = catalog.FindById(_selectedSectorId) ?? catalog.Sectors[0];
            string todText = _timeOfDayPreset == RaidTimeOfDayPreset.QuarantineNight ? "QUARANTÄNE-NACHT" : "SPÄTHERBST-TAG";

            if (_footerDeploymentSummary != null)
            {
                _footerDeploymentSummary.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} · {1} · {2}",
                    sec.Code,
                    sec.DisplayName.ToUpperInvariant(),
                    todText);
            }

            bool infected = IsCurrentlyInfected();
            if (_footerSaveStatus != null)
            {
                _footerSaveStatus.RemoveFromClassList("footer-save-warn");
                if (infected)
                {
                    _footerSaveStatus.text = "QUARANTÄNE AKTIV · BEHANDLUNG IM BUNKER NÖTIG";
                    _footerSaveStatus.AddToClassList("footer-save-warn");
                }
                else
                {
                    _footerSaveStatus.text = _saveStatusMessage;
                    if (_saveStatusIsWarning)
                    {
                        _footerSaveStatus.AddToClassList("footer-save-warn");
                    }
                }
            }

            SectorDeployCheck deployCheck = EvaluateCurrentSectorDeployment();
            if (_footerQuickDeployButton != null)
            {
                _footerQuickDeployButton.SetEnabled(deployCheck.CanDeploy || _activeTab != HubBunkerTab.Deploy);
                _footerQuickDeployButton.text = deployCheck.CanDeploy ? "EINSATZ STARTEN" : "ZUR SEKTORKARTE";
            }
        }

        private string BuildLoadoutSummaryText()
        {
            var parts = new List<string>(4);
            if (_takeMelee) parts.Add("Brechstange");
            if (_takeFirearm) parts.Add("9mm Pistole");
            if (_ammoCount > 0) parts.Add(string.Format(CultureInfo.InvariantCulture, "{0} Schuss", _ammoCount));
            if (_secureAntidote) parts.Add("Secure: Gegenmittel");
            return parts.Count > 0 ? string.Join(" · ", parts) : "Unbewaffnet (Nur Basis-Ausrüstung)";
        }

        private Texture2D ResolveItemIcon(string itemId, ItemCategory category)
        {
            if (string.Equals(itemId, "melee_crowbar", StringComparison.Ordinal)) return iconCrowbarTexture;
            if (string.Equals(itemId, "gun_pistol_9mm", StringComparison.Ordinal)) return iconPistolTexture;
            if (string.Equals(itemId, "ammo_9mm", StringComparison.Ordinal)) return iconAmmoTexture;
            if (string.Equals(itemId, "med_antidote", StringComparison.Ordinal)) return iconAntidoteTexture;
            if (string.Equals(itemId, "med_bandage", StringComparison.Ordinal)) return iconBandageTexture != null ? iconBandageTexture : iconMedkitTexture;
            if (string.Equals(itemId, "loot_med_kit", StringComparison.Ordinal)) return iconMedkitTexture;
            if (string.Equals(itemId, "loot_canned_food", StringComparison.Ordinal)) return iconFoodTexture != null ? iconFoodTexture : iconScrapTexture;
            if (string.Equals(itemId, "loot_water_bottle", StringComparison.Ordinal)) return iconWaterTexture != null ? iconWaterTexture : iconScrapTexture;
            if (string.Equals(itemId, "loot_vehicle_parts", StringComparison.Ordinal)) return iconVehiclePartsTexture != null ? iconVehiclePartsTexture : iconScrapTexture;
            if (string.Equals(itemId, "loot_med_supplies", StringComparison.Ordinal)) return iconMedSuppliesTexture != null ? iconMedSuppliesTexture : iconMedkitTexture;
            if (string.Equals(itemId, "loot_scrap_metal", StringComparison.Ordinal)) return iconScrapTexture;

            return category switch
            {
                ItemCategory.MeleeWeapon => iconCrowbarTexture,
                ItemCategory.Firearm => iconPistolTexture,
                ItemCategory.Ammo => iconAmmoTexture,
                ItemCategory.Antidote => iconAntidoteTexture,
                ItemCategory.Medical => iconMedkitTexture,
                ItemCategory.Consumable => iconFoodTexture != null ? iconFoodTexture : iconScrapTexture,
                _ => iconScrapTexture
            };
        }

        private static bool IsMedicalItem(string itemId, ItemCategory category)
        {
            return category == ItemCategory.Antidote ||
                   category == ItemCategory.Medical ||
                   string.Equals(itemId, "loot_med_kit", StringComparison.Ordinal) ||
                   string.Equals(itemId, "med_bandage", StringComparison.Ordinal);
        }

        private static bool MatchesStashFilter(string itemId, ItemCategory category, StashFilterCategory filter)
        {
            bool isMed = IsMedicalItem(itemId, category);
            return filter switch
            {
                StashFilterCategory.All => true,
                StashFilterCategory.Weapons => category == ItemCategory.MeleeWeapon || category == ItemCategory.Firearm,
                StashFilterCategory.Ammo => category == ItemCategory.Ammo,
                StashFilterCategory.Meds => isMed,
                StashFilterCategory.Loot => (category == ItemCategory.Loot || category == ItemCategory.Consumable) && !isMed,
                _ => true
            };
        }

        private static int EstimateGridCells(ItemCategory category, int quantity)
        {
            return category switch
            {
                ItemCategory.MeleeWeapon => quantity * 3,
                ItemCategory.Firearm => quantity * 2,
                ItemCategory.Ammo => Math.Max(1, (quantity + 23) / 24),
                ItemCategory.Antidote => quantity,
                _ => Math.Max(1, quantity)
            };
        }

        private static string GetStashCategoryClass(string itemId, ItemCategory category)
        {
            if (IsMedicalItem(itemId, category))
            {
                return "stash-cat-med";
            }

            return category switch
            {
                ItemCategory.MeleeWeapon => "stash-cat-weapon",
                ItemCategory.Firearm => "stash-cat-weapon",
                ItemCategory.Ammo => "stash-cat-ammo",
                _ => "stash-cat-loot"
            };
        }

        private static string GetCategoryGermanLabel(string itemId, ItemCategory category)
        {
            if (string.Equals(itemId, "loot_med_kit", StringComparison.Ordinal))
            {
                return "Feldmedizin";
            }

            return category switch
            {
                ItemCategory.MeleeWeapon => "Nahkampf",
                ItemCategory.Firearm => "Schusswaffe",
                ItemCategory.Ammo => "Munition",
                ItemCategory.Antidote => "Medizin / Antivirus",
                ItemCategory.Medical => "Feldmedizin",
                ItemCategory.Consumable => "Proviant",
                _ => "Versorgung / Loot"
            };
        }

        private static string GetCategoryShortTag(ItemCategory category)
        {
            return category switch
            {
                ItemCategory.MeleeWeapon => "NAH",
                ItemCategory.Firearm => "9MM",
                ItemCategory.Ammo => "MUN",
                ItemCategory.Antidote => "MED",
                _ => "LOOT"
            };
        }

        private static string GetShortSectorLabel(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                return string.Empty;
            }

            int ampIndex = displayName.IndexOf('&');
            if (ampIndex > 0)
            {
                return displayName.Substring(0, ampIndex).Trim();
            }

            return displayName.Trim();
        }

        private static void ApplyTimeOfDayButtonStyle(Button button, bool isNight)
        {
            if (button == null) return;
            button.RemoveFromClassList("toggle-day");
            button.RemoveFromClassList("toggle-night");
            button.AddToClassList(isNight ? "toggle-night" : "toggle-day");
            button.text = isNight ? "QUARANTÄNE-NACHT" : "SPÄTHERBST-TAG";
        }

        private static void UpdatePaperDollSlot(VisualElement slotBox, Label valueLabel, bool equipped, string activeText, string emptyText)
        {
            if (valueLabel != null)
            {
                valueLabel.text = equipped ? activeText : emptyText;
            }

            if (slotBox == null) return;
            slotBox.RemoveFromClassList("paperdoll-slot-active");
            slotBox.RemoveFromClassList("paperdoll-slot-inactive");
            slotBox.AddToClassList(equipped ? "paperdoll-slot-active" : "paperdoll-slot-inactive");
        }

        private static void UpdateToggle(Button button, bool isOn, bool available, string onText, string offText, string activeClass)
        {
            if (button == null)
            {
                return;
            }

            button.RemoveFromClassList(activeClass);
            if (!available)
            {
                button.text = "LEER";
                button.SetEnabled(false);
                return;
            }

            button.SetEnabled(true);
            if (isOn)
            {
                button.AddToClassList(activeClass);
                button.text = onText;
            }
            else
            {
                button.text = offText;
            }
        }

        private static void ApplyTexture(VisualElement target, Texture2D texture)
        {
            if (target == null)
            {
                return;
            }

            target.style.backgroundImage = texture != null
                ? new StyleBackground(texture)
                : StyleKeyword.None;
        }

        private static void ApplyTextureWithFallback(VisualElement target, Label fallbackLabel, Texture2D texture)
        {
            ApplyTexture(target, texture);
            SetVisible(fallbackLabel, texture == null);
        }

        private static void UpdateLevelBars(VisualElement barsContainer, int activeLevels, string activeClass)
        {
            if (barsContainer == null)
            {
                return;
            }

            int index = 0;
            foreach (VisualElement child in barsContainer.Children())
            {
                child.RemoveFromClassList("level-seg-on");
                child.RemoveFromClassList("level-seg-amber");
                if (index < activeLevels)
                {
                    child.AddToClassList(activeClass);
                }

                index++;
            }
        }

        private static void SetVisible(VisualElement element, bool visible)
        {
            if (element == null)
            {
                return;
            }

            if (visible)
            {
                element.RemoveFromClassList("hidden");
            }
            else
            {
                element.AddToClassList("hidden");
            }
        }
    }
}
