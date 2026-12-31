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
        Coop = 7,
        Modding = 8
    }

    public enum StashFilterCategory
    {
        All = 0,
        Weapons = 1,
        Ammo = 2,
        Meds = 3,
        Loot = 4
    }

    public enum CraftingStationFilter
    {
        All = 0,
        Workbench = 1,
        Medbay = 2
    }

    public enum CraftingGroupFilter
    {
        All = 0,
        Weapons = 1,
        Ammo = 2,
        Mods = 3,
        Parts = 4,
        Medicine = 5,
        Antidote = 6,
        Provisions = 7
    }

    public enum TraderItemFilter
    {
        All = 0,
        Weapons = 1,
        Ammo = 2,
        Meds = 3,
        Materials = 4,
        Mods = 5
    }

    public enum FirearmsSkillFilter
    {
        All = 0,
        Cqb9mm = 1,
        Shotgun12g = 2,
        Carbine556 = 3,
        Precision = 4
    }

    /// <summary>
    /// Thin UI Toolkit presentation controller for the Main Menu / Profile Selector
    /// and the full-window 9-tab Tarkov-style Bunker Hub.
    /// Reads simulation models (<see cref="ProfileCatalogState"/>, <see cref="HubRaidSession"/>,
    /// <see cref="SectorCatalogConfig"/>) and emits clean user intent events.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public sealed partial class HubBunkerUiController : MonoBehaviour
    {
        private const int StashGridTotalCells = 120;
        private const float DefaultMapAspect = 16f / 9f;

        [Header("Hub Visual Textures (optional graceful fallbacks if unset)")]
        [SerializeField] private Texture2D sectorMapTexture;
        [SerializeField] private Texture2D zseEmblemTexture;
        [SerializeField] private Texture2D zseTitleLogoTexture;
        [SerializeField] private Texture2D traderMedicPortrait;
        [SerializeField] private Texture2D traderTechPortrait;
        [SerializeField] private Texture2D traderQuartermasterPortrait;
        [SerializeField] private Texture2D iconCrowbarTexture;
        [SerializeField] private Texture2D iconCombatKnifeTexture;
        [SerializeField] private Texture2D iconFireAxeTexture;
        [SerializeField] private Texture2D iconPistolTexture;
        [SerializeField] private Texture2D iconSmg9mmTexture;
        [SerializeField] private Texture2D iconShotgun12gTexture;
        [SerializeField] private Texture2D iconCarbine556Texture;
        [SerializeField] private Texture2D iconAmmoTexture;
        [SerializeField] private Texture2D iconAmmo12gTexture;
        [SerializeField] private Texture2D iconAmmo556Texture;
        [SerializeField] private Texture2D iconModSuppressorTexture;
        [SerializeField] private Texture2D iconModRedDotTexture;
        [SerializeField] private Texture2D iconModExtMagTexture;
        [SerializeField] private Texture2D iconModTacLightTexture;
        [SerializeField] private Texture2D iconAntidoteTexture;
        [SerializeField] private Texture2D iconMedkitTexture;
        [SerializeField] private Texture2D iconBandageTexture;
        [SerializeField] private Texture2D iconFoodTexture;
        [SerializeField] private Texture2D iconWaterTexture;
        [SerializeField] private Texture2D iconScrapTexture;
        [SerializeField] private Texture2D iconVehiclePartsTexture;
        [SerializeField] private Texture2D iconMedSuppliesTexture;

        private readonly ItemIconLookup _iconLookup = new ItemIconLookup();
        private readonly Dictionary<string, Texture2D> _crewPortraitCache = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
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
        private Button _menuOptionsButton;
        private Button _menuQuitButton;
        private Label _menuActiveProfileHint;
        private Label _menuVersionBadge;

        // Top bar & footer
        private VisualElement _hubEmblem;
        private Label _hubEmblemFallback;
        private Label _hubProfileName;
        private Button _returnMainMenuButton;
        private Button _hubOptionsButton;
        private Button _hubInfectionPill;
        private Label _hubCreditsValue;
        private Label _hubXpValue;
        private Label _hubRaidsValue;
        private Label _footerDeploymentSummary;
        private Label _footerSaveStatus;
        private VisualElement _tabAlertBunker;
        private VisualElement _tabAlertCrew;
        private VisualElement _tabAlertTraders;
        private VisualElement _tabAlertCharacter;
        private VisualElement _tabAlertCoop;

        // 9 Navigation tabs & views
        private readonly Dictionary<HubBunkerTab, Button> _tabButtons = new Dictionary<HubBunkerTab, Button>(9);
        private readonly Dictionary<HubBunkerTab, VisualElement> _tabViews = new Dictionary<HubBunkerTab, VisualElement>(9);
        private readonly Dictionary<HubBunkerTab, Action> _tabClickHandlers = new Dictionary<HubBunkerTab, Action>(9);

        // Tab 1: Deploy / Sector Map
        private VisualElement _deployMapColumn;
        private VisualElement _sectorMapFrame;
        private VisualElement _sectorMapCanvas;
        private VisualElement _mapHomebaseMarker;
        private Label _mapHomebaseLabel;
        private Label _mapEastStrip;
        private VisualElement _sectorPinsLayer;
        private bool _useProjected3DMap;
        private readonly Dictionary<string, Button> _sectorPinButtonsById = new Dictionary<string, Button>(StringComparer.Ordinal);
        private Button _loadoutRotateLeftBtn;
        private Button _loadoutRotateRightBtn;
        private Button _loadoutZoomToggleBtn;
        private VisualElement _paperdollOpenWindow;
        private bool _loadoutModZoomActive;
        private bool _isDraggingSurvivor;
        private int _survivorDragPointerId = -1;
        private float _lastSurvivorDragX;
        private Button _bunkerFocusOverviewBtn;
        private Button _bunkerFocusWorkbenchBtn;
        private Button _bunkerFocusMedbayBtn;
        private Button _bunkerFocusGarageBtn;
        private BunkerStationType? _activeBunkerFocus;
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
        private VisualElement _deployThreatsCell;
        private Label _deployThreatsValue;
        private Label _deployExfilValue;
        private VisualElement _deployFuelCell;
        private Label _deployFuelValue;
        private VisualElement _deployContractsBox;
        private VisualElement _deployContractsList;
        private string _currentDeploySectorContractsSummary = string.Empty;
        private Label _deployTodHint;
        private Button _deployTimeOfDayButton;
        private Button _deployEditLoadoutButton;
        private Label _deployLoadoutSummary;
        private VisualElement _deployLoadoutBadges;
        private VisualElement _deployBlockerBanner;
        private Label _deployBlockerTitle;
        private Label _deployBlockerText;
        private Button _deployBlockerActionBtn;
        private Button _deployStartRaidButton;

        // Tab 2: Loadout / Stash / 3D Character Stage
        private Label _loadoutStashSummary;
        private readonly Dictionary<StashFilterCategory, Button> _stashFilterButtons = new Dictionary<StashFilterCategory, Button>(5);
        private readonly Dictionary<StashFilterCategory, Action> _stashFilterHandlers = new Dictionary<StashFilterCategory, Action>(5);
        private VisualElement _stashList;
        private VisualElement _hubWeightBonusPill;
        private Label _hubWeightSummaryValue;
        private VisualElement _hubWeightBarFill;
        private VisualElement _hubWeightMarkerComfort;
        private VisualElement _hubWeightMarkerHeavy;
        private Label _hubWeightThresholdComfort;
        private Label _hubWeightThresholdHeavy;
        private Label _hubWeightThresholdOverweight;
        private Label _hubWeightImpactLabel;
        private ScrollView _hubBackpackListScroll;
        private VisualElement _hubBackpackList;
        private Label _hubBackpackCellsValue;
        private VisualElement _hubSecureList;
        private Label _hubSecureCellsValue;
        private Label _hubLoadoutWeightPill;
        private VisualElement _hubLoadoutTileBar;
        private Label _hubLoadoutTileLabel;
        private Button _hubTileUnpackBtn;
        private Button _hubTileUnpackOneBtn;
        private Button _hubTileUnpackHalfBtn;
        private Button _hubTileSplitBtn;
        private Button _hubTileTransferBtn;
        private VisualElement _hubStashPanel;
        private string _selectedLoadoutTileId = string.Empty;
        private bool _selectedLoadoutTileInSecure;
        private bool _isDraggingHubItem;
        private int _hubDragPointerId = -1;
        private int _hubDragSourceKind; // 0=StashItemCard, 1=StashGridTile, 2=LoadoutBackpack, 3=LoadoutSecure, 4=MeleeSlot, 5=FirearmSlot
        private string _hubDragItemId = string.Empty;
        private string _hubDragInstanceId = string.Empty;
        private int _hubDragQuantity;
        private bool _hubDragSplitMode;
        private VisualElement _hubDragGhost;
        private VisualElement _slotMelee;
        private VisualElement _slotMeleeIcon;
        private Label _slotMeleeValue;
        private VisualElement _slotFirearm;
        private VisualElement _slotFirearmIcon;
        private Label _slotFirearmValue;
        private VisualElement _slotArmorSpecialist;
        private Label _slotArmorSpecialistValue;
        private Label _statDamageMitigationValue;
        private Label _statBleedMitigationValue;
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
        private VisualElement _loadoutModFeedbackBanner;
        private Label _loadoutModFeedbackText;
        private VisualElement _loadoutMeleeDropSlot;
        private Label _loadoutMeleeEmptyGlyph;
        private Label _loadoutMeleeTitle;
        private Label _loadoutMeleeSub;
        private Label _loadoutMeleeStatusPill;
        private Button _loadoutMeleeUnequipButton;
        private VisualElement _loadoutFirearmDropSlot;
        private Label _loadoutFirearmEmptyGlyph;
        private Label _loadoutFirearmTitle;
        private Label _loadoutFirearmSub;
        private Label _loadoutFirearmStatusPill;
        private Button _loadoutFirearmUnequipButton;
        private Label _loadoutAmmoTitle;
        private Label _loadoutSlot1ModBadges;
        private Label _loadoutSlot2ModBadges;
        private Button _loadoutSlot1ModBtn;
        private Button _loadoutSlot2ModBtn;
        private Label _loadoutFistsAutoBadge;
        private VisualElement _itemTooltip;
        private Label _ammoAvailSub;
        private Label _ammoCountValue;
        private Button _loadoutToCraftingButton;
        private Button _loadoutToMapButton;

        // Tab 3: Bunker
        private VisualElement _bunkerBottomDock;
        private VisualElement _bunkerOverviewStrip;
        private Button _bunkerOvWorkbenchBtn;
        private Button _bunkerOvMedbayBtn;
        private Button _bunkerOvGarageBtn;
        private Button _bunkerOvVehicleBtn;
        private Label _bunkerOvWorkbenchVal;
        private Label _bunkerOvMedbayVal;
        private Label _bunkerOvGarageVal;
        private Label _bunkerOvVehicleVal;
        private VisualElement _bunkerCoreRow;
        private VisualElement _bunkerCardWorkbench;
        private VisualElement _bunkerCardMedbay;
        private VisualElement _bunkerCardGarage;
        private VisualElement _bunkerStationTiersDetail;
        private VisualElement _bunkerBottomSplit;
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
        private Button _bunkerLinkWorkbenchCraftBtn;
        private Label _bunkerMedbayLevel;
        private VisualElement _bunkerMedbayBars;
        private Label _bunkerMedbayBonus;
        private Label _bunkerMedbayReq;
        private Label _bunkerMedbayStatus;
        private Button _bunkerMedbayTreatButton;
        private Button _bunkerUpgradeMedbayBtn;
        private Button _bunkerLinkMedbayCraftBtn;
        private Label _bunkerGarageLevel;
        private VisualElement _bunkerGarageBars;
        private Label _bunkerGarageBonus;
        private Label _bunkerGarageReq;
        private Button _bunkerUpgradeGarageBtn;
        private Button _bunkerLinkGarageDeployBtn;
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
        private VisualElement _traderOffersFilterBar;
        private VisualElement _traderOffersList;
        private Label _traderSellBonusHint;
        private VisualElement _traderSellFilterBar;
        private VisualElement _traderSellList;
        private Button _traderModeTradeBtn;
        private Button _traderModeContractsBtn;
        private VisualElement _traderTradeWorkspace;
        private VisualElement _traderContractsWorkspace;
        private Label _traderActiveContractsLabel;
        private VisualElement _traderActiveContractsChips;
        private VisualElement _traderContractsList;
        private VisualElement _traderContractDossierContent;
        private Label _traderContractActionHint;
        private Button _contractAcceptBtn;
        private Button _contractClaimBtn;
        private Button _contractAbandonBtn;
        private bool _traderContractsMode;
        private string _selectedContractId = string.Empty;
        private TraderItemFilter _traderOffersFilter = TraderItemFilter.All;
        private TraderItemFilter _traderSellFilter = TraderItemFilter.All;

        // Tab 6: Crafting
        private Label _craftingWorkbenchPill;
        private Label _craftingMedbayPill;
        private Label _craftingStashCellsPill;
        private VisualElement _craftingFeedbackBanner;
        private Label _craftingFeedbackText;
        private VisualElement _craftingRecipeList;
        private VisualElement _craftingMaterialsSummary;
        private Button _craftingFilterAllBtn;
        private Button _craftingFilterWorkbenchBtn;
        private Button _craftingFilterMedbayBtn;
        private TextField _craftingSearchInput;
        private VisualElement _craftingGroupFilterBar;
        private VisualElement _craftingTierFilterBar;
        private CraftingStationFilter _craftingStationFilter = CraftingStationFilter.Workbench;
        private CraftingGroupFilter _craftingGroupFilter = CraftingGroupFilter.All;
        private int _craftingTierFilter;
        private string _craftingSearchText = string.Empty;

        // Tab 7: Character (Progression v2)
        private Label _charProfileName;
        private Label _charStatusPill;
        private VisualElement _charLevelBox;
        private Label _charLevelLabel;
        private Label _charXpDetail;
        private VisualElement _charXpBarFill;
        private Label _charXpMetaLine;
        private VisualElement _charMigrationBanner;
        private Button _charMigrationDismissBtn;
        private Label _charRaidsValue;
        private Label _charExtractedValue;
        private Label _charDiedValue;
        private Label _charSurvivalRateValue;
        private Label _charCrewBonusBadge;
        private VisualElement _charActiveBonusesList;
        private Label _charDossierIdentityLine;
        private Button _charOpenCrewBtn;
        private Label _charSkillPointsPill;
        private Label _charBranchSummaryPill;
        private Button _charRespecButton;
        private VisualElement _charFeedbackBanner;
        private Label _charFeedbackText;
        private Button _skillTabFirearmsBtn;
        private Button _skillTabMeleeBtn;
        private Button _skillTabStealthBtn;
        private Button _skillTabLogisticsBtn;
        private VisualElement _skillFirearmsFilterBar;
        private Button _skillFilterAllBtn;
        private Button _skillFilter9mmBtn;
        private Button _skillFilter12gBtn;
        private Button _skillFilter556Btn;
        private Button _skillFilterPrecisionBtn;
        private VisualElement _skillTreeContent;
        private SkillDiscipline _activeSkillDiscipline = SkillDiscipline.Firearms;
        private FirearmsSkillFilter _activeFirearmsFilter = FirearmsSkillFilter.Cqb9mm;

        // Tab 8: Interactive Co-op Lobby
        private Label _coopModePill;
        private Label _coopTransportPill;
        private Label _coopRelayPill;
        private Label _coopPlayerCountPill;
        private Button _coopTransportSteamBtn;
        private Button _coopTransportLanBtn;
        private Label _coopSteamDetailLabel;
        private VisualElement _coopConnectingStrip;
        private Label _coopConnectingLabel;
        private Button _coopCancelConnectButton;
        private VisualElement _coopFeedbackBanner;
        private Label _coopFeedbackText;
        private VisualElement _coopHostPortGroup;
        private TextField _coopHostPortInput;
        private Button _coopHostStartButton;
        private Button _coopInviteButton;
        private Button _coopCopyTokenButton;
        private Button _coopSessionStopButton;
        private Label _coopJoinInputCaption;
        private TextField _coopJoinIpInput;
        private VisualElement _coopJoinPortGroup;
        private TextField _coopJoinPortInput;
        private Button _coopJoinButton;
        private VisualElement _coopFriendsStrip;
        private Label _coopFriendsCountPill;
        private Button _coopFriendsRefreshButton;
        private VisualElement _coopFriendsList;
        private VisualElement _coopSlotsRow;
        private VisualElement _coopTopDock;
        private VisualElement _coopBottomDock;
        private VisualElement _coopLampLabelsLayer;
        private readonly VisualElement[] _coopLampChips = new VisualElement[4];
        private readonly Label[] _coopLampNameLabels = new Label[4];
        private readonly Label[] _coopLampStatusLabels = new Label[4];
        private Label _coopMissionSectorValue;
        private Label _coopMissionTodValue;
        private Button _coopReadyToggleButton;
        private Button _coopDeployButton;
        private CoopLobbyState _coopLobbyState;
        private string _coopFeedbackMessage = string.Empty;
        private bool _coopFeedbackIsWarning;
        private string _coopTransportStatusText = "STEAM OFFLINE · DIREKT-IP";
        private bool _coopSteamAvailable;
        private bool _coopSteamRelayReady;
        private string _coopSteamDetailText = "Über Steam ohne Port-Freigabe oder direkt per IP / LAN verbinden.";
        private CoopTransportMode _coopPreferredTransportMode = CoopTransportMode.DirectIp;
        private bool? _coopJoinInputSyncedForSteam;
        private string _coopActiveInviteToken = string.Empty;
        private bool _coopIsConnectingOrPending;
        private readonly List<CoopFriendLobbyInfo> _coopFriendLobbies = new List<CoopFriendLobbyInfo>(8);
        private readonly List<CoopSteamFriendInfo> _coopOnlineSteamFriends = new List<CoopSteamFriendInfo>(16);
        private string _loadoutModFeedbackMessage = string.Empty;
        private bool _loadoutModFeedbackIsWarning;

        // Presentation state
        private ProfileCatalogState _catalog;
        private HubRaidSession _session;
        private SectorCatalogConfig _sectorCatalog;
        private TraderCatalogConfig _traderCatalog;
        private ContractCatalogConfig _contractCatalog;
        private BunkerAndCraftingConfig _bunkerConfig;
        private CrewAndSkillsConfig _crewAndSkillsConfig;
        private int _hubTreatmentCostCredits = 200;
        private bool _showMainMenu = true;
        private HubBunkerTab _activeTab = HubBunkerTab.Loadout;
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
        private string _traderFeedbackMessage = string.Empty;
        private bool _traderFeedbackIsWarning;
        private string _bunkerFeedbackMessage = string.Empty;
        private bool _bunkerFeedbackIsWarning;
        private string _craftingFeedbackMessage = string.Empty;
        private bool _craftingFeedbackIsWarning;
        private string _crewFeedbackMessage = string.Empty;
        private bool _crewFeedbackIsWarning;
        private string _characterFeedbackMessage = string.Empty;
        private bool _characterFeedbackIsWarning;

        public VisualElement Root { get; private set; }
        public bool IsMainMenuVisible => _showMainMenu;
        public bool IsHubVisible => !_showMainMenu;
        public HubBunkerTab ActiveTab => _activeTab;
        public string SelectedSectorId => _selectedSectorId;
        public string SelectedTraderId => _selectedTraderId;
        public bool IsTraderContractsModeActive => _traderContractsMode;
        public bool IsTradersTabAlertDotVisible => _tabAlertTraders != null && !_tabAlertTraders.ClassListContains("hidden");
        public string CurrentDeploySectorContractsSummary => _currentDeploySectorContractsSummary;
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

        public Texture2D ZseTitleLogoTexture
        {
            get => zseTitleLogoTexture;
            set { zseTitleLogoTexture = value; ApplyStaticTextures(); }
        }

        public event Action<string> ProfileCreateRequested;
        public event Action<string> ProfileSelectRequested;
        public event Action<string> ProfileDeleteRequested;
        public event Action EnterHubRequested;
        public event Action ReturnToMainMenuRequested;
        public event Action OptionsRequested;
        public event Action QuitGameRequested;
        public event Action<HubBunkerTab> TabChanged;
        public event Action<string> SectorSelected;
        public event Action<string, LoadoutSelection> StartRaidRequested;
        public event Action HubTreatmentRequested;
        public event Action ToggleTimeOfDayRequested;
        public event Action<LoadoutSelection> LoadoutChanged;
        public event Action<string, int, bool, int?, int?, bool?> PackItemToLoadoutRequested;
        public event Action<string, bool, int?, int?, int?, bool?> PackStashInstanceToLoadoutRequested;
        public event Action<string, bool, int?, int?, int?, bool?> UnpackLoadoutInstanceRequested;
        public event Action<string, bool, int?, int?, bool?> TransferLoadoutItemRequested;
        public event Action<bool, string, int?, int?, int?, bool?, bool?> SplitLoadoutItemRequested;
#pragma warning disable CS0067 // Legacy compatibility events retained for external subscribers/tests
        public event Action<ActiveWeaponSlot, string> WeaponSelectRequested;
        public event Action<string> ModAttachRequested;
        public event Action<WeaponAttachmentFlags> ModDetachRequested;
#pragma warning restore CS0067
        public event Action<HubWeaponTarget, string> ModAttachInstanceRequested;
        public event Action<HubWeaponTarget, WeaponAttachmentFlags> ModDetachInstanceRequested;
        public event Action<HubWeaponTarget> ModDetachAllInstanceRequested;
        public event Action<int, string> WeaponInstanceSelectInSlotRequested;
        public event Action<string, string> TraderSellInstanceRequested;
        public event Action<string, WeaponAttachmentFlags> ModdingSelectionChanged;
        public event Action<float, float> ModdingOrbitDeltaRequested;
        public event Action ModdingOrbitResetRequested;
        public event Action<bool> ModdingZoomToggled;
        public event Action UiClickFeedbackRequested;
        public event Action<string> TraderSelected;
        public event Action<BunkerStationType?> BunkerStationFocusRequested;
        public event Action<float> SurvivorRotateDeltaRequested;
        public event Action<bool> LoadoutModFocusToggled;
        public event Action<string, string> TraderBuyRequested;
        public event Action<string, string, int> TraderSellRequested;
        public event Action<string> ContractAcceptRequested;
        public event Action<string> ContractAbandonRequested;
        public event Action<string> ContractClaimRequested;
        public event Action<BunkerStationType> BunkerStationUpgradeRequested;
        public event Action VehicleUnlockRequested;
        public event Action<string> CraftRecipeRequested;
        public event Action<string> CrewHireRequested;
        public event Action<string> CrewDismissRequested;
        public event Action CrewResupplyRequested;
        public event Action<string> SkillAllocateRequested;
        public event Action SkillRespecRequested;
        public event Action SkillTreeMigrationNoticeDismissed;
        public event Action<ushort> CoopHostStartRequested;
        public event Action CoopInviteRequested;
        public event Action CoopCopyInviteTokenRequested;
        public event Action<CoopTransportMode> CoopTransportModeSelected;
        public event Action CoopRefreshFriendLobbiesRequested;
        public event Action<CoopSteamFriendInfo> CoopInviteSteamFriendRequested;
        public event Action<CoopFriendLobbyInfo> CoopJoinFriendLobbyRequested;
        public event Action CoopCancelConnectRequested;
        public event Action<string, ushort> CoopJoinRequested;
        public event Action<string> CoopJoinByTokenRequested;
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
            ClearModdingHoverPreview();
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
            TraderSelected?.Invoke(_selectedTraderId);
        }

        public void SetContractCatalog(ContractCatalogConfig contractCatalog)
        {
            _contractCatalog = contractCatalog;
            if (Root != null && !_showMainMenu)
            {
                RenderTopBar();
                if (_activeTab == HubBunkerTab.Deploy)
                {
                    RenderDeployView();
                }
                else if (_activeTab == HubBunkerTab.Traders)
                {
                    RenderTradersView();
                }
            }
        }

        public void SetContractFeedback(string message, bool isWarning)
        {
            SetTraderFeedback(message, isWarning);
        }

        public void SetTraderContractsMode(bool contractsMode)
        {
            _traderContractsMode = contractsMode;
            RenderTradersView();
        }

        public bool IsUsingProjected3DMap => _useProjected3DMap;

        public void SetProjected3DMapMode(bool enabled)
        {
            _useProjected3DMap = enabled;
            ApplyProjected3DMapClasses();
            UpdateMapCanvasAspect();
        }

        public void ApplyProjectedMapMarkers(Vector2 homeViewport01, IReadOnlyDictionary<string, Vector2> sectorViewports01)
        {
            if (!_useProjected3DMap || Root == null || _sectorMapCanvas == null)
            {
                return;
            }

            Rect rootRect = Root.worldBound;
            Rect canvasRect = _sectorMapCanvas.worldBound;
            if (rootRect.width <= 1f || rootRect.height <= 1f || canvasRect.width <= 1f || canvasRect.height <= 1f)
            {
                return;
            }

            if (_mapHomebaseMarker != null)
            {
                float hx = (homeViewport01.x * rootRect.width) - canvasRect.xMin;
                float hy = (homeViewport01.y * rootRect.height) - canvasRect.yMin;
                _mapHomebaseMarker.style.left = Mathf.Clamp(hx, 24f, canvasRect.width - 24f);
                _mapHomebaseMarker.style.top = Mathf.Clamp(hy, 24f, canvasRect.height - 24f);
            }

            if (sectorViewports01 != null)
            {
                foreach (KeyValuePair<string, Vector2> kvp in sectorViewports01)
                {
                    if (_sectorPinButtonsById.TryGetValue(kvp.Key, out Button pinBtn) && pinBtn != null)
                    {
                        float px = (kvp.Value.x * rootRect.width) - canvasRect.xMin;
                        float py = (kvp.Value.y * rootRect.height) - canvasRect.yMin;
                        pinBtn.style.left = Mathf.Clamp(px, 28f, canvasRect.width - 28f);
                        pinBtn.style.top = Mathf.Clamp(py, 24f, canvasRect.height - 24f);
                    }
                }
            }
        }

        public void ApplyProjectedCoopLampLabels(Vector2[] lampViewportsTopDown01, CoopLobbyState lobby, bool localInfected)
        {
            if (Root == null || _coopLampLabelsLayer == null || lampViewportsTopDown01 == null || lampViewportsTopDown01.Length < 4)
            {
                return;
            }

            Rect rootRect = Root.worldBound;
            Rect layerRect = _coopLampLabelsLayer.worldBound;
            if (rootRect.width <= 1f || rootRect.height <= 1f || layerRect.width <= 1f || layerRect.height <= 1f)
            {
                return;
            }

            bool isActive = lobby != null && (lobby.IsHost || lobby.IsClient);
            ProfileSaveRecord activeProfile = _catalog != null ? _catalog.ActiveProfile : null;
            string localName = (activeProfile != null && !string.IsNullOrWhiteSpace(activeProfile.DisplayName))
                ? activeProfile.DisplayName.Trim()
                : "ÜBERLEBENDER";

            // Compute dynamic horizontal spacing between projected lamps so 4 long Steam names never overlap at any resolution!
            float minLampStepPx = 160f;
            for (int i = 0; i < 3; i++)
            {
                if (lampViewportsTopDown01[i].x >= 0.02f && lampViewportsTopDown01[i + 1].x >= 0.02f)
                {
                    float dxPx = Mathf.Abs(lampViewportsTopDown01[i + 1].x - lampViewportsTopDown01[i].x) * rootRect.width;
                    if (dxPx > 24f && dxPx < minLampStepPx)
                    {
                        minLampStepPx = dxPx;
                    }
                }
            }
            float dynamicMaxChipWidth = Mathf.Clamp(minLampStepPx - 12f, 88f, 152f);
            float dynamicMaxLabelWidth = Mathf.Max(68f, dynamicMaxChipWidth - 18f);

            // Clamp vertically strictly below .coop-top-dock and above .coop-bottom-dock so chips never clip UI docks!
            float topDockBottomLocal = (_coopTopDock != null && _coopTopDock.worldBound.height > 1f)
                ? (_coopTopDock.worldBound.yMax - layerRect.yMin)
                : 0f;
            float bottomDockTopLocal = (_coopBottomDock != null && _coopBottomDock.worldBound.height > 1f)
                ? (_coopBottomDock.worldBound.yMin - layerRect.yMin)
                : layerRect.height;

            for (int i = 0; i < 4; i++)
            {
                VisualElement chip = _coopLampChips[i];
                if (chip == null) continue;

                CoopLobbyMember member = isActive ? lobby.GetSlot(i) : null;
                bool occupied = member != null || (!isActive && i == 0);
                Vector2 vp = lampViewportsTopDown01[i];
                bool onScreen = vp.x >= 0.02f && vp.x <= 0.98f && vp.y >= 0.02f && vp.y <= 0.98f;

                if (!occupied || !onScreen)
                {
                    chip.AddToClassList("hidden");
                    continue;
                }

                chip.RemoveFromClassList("hidden");
                chip.style.maxWidth = dynamicMaxChipWidth;
                float chipH = chip.worldBound.height > 10f ? chip.worldBound.height : 38f;
                float halfW = Mathf.Max(46f, dynamicMaxChipWidth * 0.5f);
                // Account for .coop-lamp-chip { translate: -50% -100%; margin-top: -6px; }
                const float chipMarginTopOffset = 6f;
                float minLy = topDockBottomLocal + chipH + chipMarginTopOffset + 8f;
                float maxLy = Mathf.Max(minLy, bottomDockTopLocal + chipMarginTopOffset - 8f);

                float lx = (vp.x * rootRect.width) - layerRect.xMin;
                float ly = (vp.y * rootRect.height) - layerRect.yMin;
                chip.style.left = Mathf.Clamp(lx, halfW, Mathf.Max(halfW, layerRect.width - halfW));
                chip.style.top = Mathf.Clamp(ly, minLy, maxLy);

                string playerName = member != null
                    ? (string.IsNullOrWhiteSpace(member.DisplayName) ? $"SPIELER {i + 1}" : member.DisplayName.Trim())
                    : localName;
                bool isHost = member != null && member.IsHost;
                bool isInf = member != null ? member.IsInfectedInHub : localInfected;
                bool isReady = member != null ? member.IsReady : !localInfected;

                if (_coopLampNameLabels[i] != null)
                {
                    _coopLampNameLabels[i].style.maxWidth = dynamicMaxLabelWidth;
                    _coopLampNameLabels[i].text = playerName.ToUpperInvariant();
                }

                if (_coopLampStatusLabels[i] != null)
                {
                    _coopLampStatusLabels[i].style.maxWidth = dynamicMaxLabelWidth;
                    string prefix = !isActive ? "SOLO" : (isHost ? "HOST" : $"PLATZ {i + 1}");
                    string state = isInf ? "INFIZIERT" : (isReady ? "BEREIT" : "WARTE");
                    _coopLampStatusLabels[i].text = $"{prefix} · {state}";
                }

                chip.EnableInClassList("coop-lamp-chip-red", isInf);
                chip.EnableInClassList("coop-lamp-chip-amber", !isInf && !isReady);
            }
        }

        public void SetBunkerFocusHighlight(BunkerStationType? station)
        {
            _activeBunkerFocus = station;
            UpdateBunkerFocusPills();
        }

        public void SetTraderFeedback(string message, bool isWarning = false)
        {
            _traderFeedbackMessage = message ?? string.Empty;
            _traderFeedbackIsWarning = isWarning;
            bool show = !string.IsNullOrWhiteSpace(_traderFeedbackMessage);
            SetVisible(_traderFeedbackBanner, show);
            if (show) RenderFeedbackBanner(_traderFeedbackBanner, _traderFeedbackText, _traderFeedbackMessage, _traderFeedbackIsWarning);
        }

        public void SetBunkerFeedback(string message, bool isWarning = false)
        {
            _bunkerFeedbackMessage = message ?? string.Empty;
            _bunkerFeedbackIsWarning = isWarning;
            bool show = !string.IsNullOrWhiteSpace(_bunkerFeedbackMessage);
            SetVisible(_bunkerFeedbackBanner, show);
            if (show) RenderFeedbackBanner(_bunkerFeedbackBanner, _bunkerFeedbackText, _bunkerFeedbackMessage, _bunkerFeedbackIsWarning);
        }

        public void SetCraftingFeedback(string message, bool isWarning = false)
        {
            _craftingFeedbackMessage = message ?? string.Empty;
            _craftingFeedbackIsWarning = isWarning;
            bool show = !string.IsNullOrWhiteSpace(_craftingFeedbackMessage);
            SetVisible(_craftingFeedbackBanner, show);
            if (show) RenderFeedbackBanner(_craftingFeedbackBanner, _craftingFeedbackText, _craftingFeedbackMessage, _craftingFeedbackIsWarning);
        }

        public void SetCrewFeedback(string message, bool isWarning = false)
        {
            _crewFeedbackMessage = message ?? string.Empty;
            _crewFeedbackIsWarning = isWarning;
            bool show = !string.IsNullOrWhiteSpace(_crewFeedbackMessage);
            SetVisible(_crewFeedbackBanner, show);
            if (show) RenderFeedbackBanner(_crewFeedbackBanner, _crewFeedbackText, _crewFeedbackMessage, _crewFeedbackIsWarning);
        }

        public void SetCharacterFeedback(string message, bool isWarning = false)
        {
            _characterFeedbackMessage = message ?? string.Empty;
            _characterFeedbackIsWarning = isWarning;
            bool show = !string.IsNullOrWhiteSpace(_characterFeedbackMessage);
            SetVisible(_charFeedbackBanner, show);
            if (show) RenderFeedbackBanner(_charFeedbackBanner, _charFeedbackText, _characterFeedbackMessage, _characterFeedbackIsWarning);
        }

        public void SetCoopFeedback(string message, bool isWarning = false)
        {
            _coopFeedbackMessage = message ?? string.Empty;
            _coopFeedbackIsWarning = isWarning;
            bool show = !string.IsNullOrWhiteSpace(_coopFeedbackMessage);
            SetVisible(_coopFeedbackBanner, show);
            if (show) RenderFeedbackBanner(_coopFeedbackBanner, _coopFeedbackText, _coopFeedbackMessage, _coopFeedbackIsWarning);
        }

        public void SetLoadoutModFeedback(string message, bool isWarning = false)
        {
            _loadoutModFeedbackMessage = message ?? string.Empty;
            _loadoutModFeedbackIsWarning = isWarning;
            bool show = !string.IsNullOrWhiteSpace(_loadoutModFeedbackMessage);
            SetVisible(_loadoutModFeedbackBanner, show);
            if (show)
            {
                RenderFeedbackBanner(_loadoutModFeedbackBanner, _loadoutModFeedbackText, _loadoutModFeedbackMessage, _loadoutModFeedbackIsWarning);
            }
        }

        public string CurrentLoadoutModFeedback => _loadoutModFeedbackText != null ? _loadoutModFeedbackText.text : string.Empty;

        public void SetCoopLobbyState(CoopLobbyState lobbyState)
        {
            _coopLobbyState = lobbyState;
            RenderCoopView();
        }

        public void SetCoopTransportStatus(string statusText, bool steamAvailable)
        {
            string normalized = string.IsNullOrWhiteSpace(statusText) ? "DIREKT-IP / LAN" : statusText.Trim();
            if (!steamAvailable && normalized.IndexOf("Test-Runner", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                normalized = "DIREKTVERBINDUNG (IP / LAN)";
            }
            _coopTransportStatusText = normalized;
            _coopSteamAvailable = steamAvailable;
            RenderCoopView();
        }

        public void SetCoopSteamPresentationState(
            CoopTransportMode preferredMode,
            bool steamAvailable,
            bool relayReady,
            string detailText,
            string activeInviteToken,
            bool isConnectingOrPending,
            IReadOnlyList<CoopFriendLobbyInfo> friendLobbies,
            IReadOnlyList<CoopSteamFriendInfo> onlineSteamFriends = null)
        {
            _coopPreferredTransportMode = preferredMode;
            _coopSteamAvailable = steamAvailable;
            _coopSteamRelayReady = relayReady;
            string sanitizedDetail = string.IsNullOrWhiteSpace(detailText)
                ? "Über Steam ohne Port-Freigabe oder direkt per IP / LAN verbinden."
                : detailText.Trim();
            if (!steamAvailable && sanitizedDetail.IndexOf("Test-Runner", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                sanitizedDetail = "Steam offline · Direktverbindung (IP / LAN) bereit.";
            }
            _coopSteamDetailText = sanitizedDetail;
            _coopActiveInviteToken = activeInviteToken ?? string.Empty;
            _coopIsConnectingOrPending = isConnectingOrPending;
            _coopFriendLobbies.Clear();
            if (friendLobbies != null)
            {
                for (int i = 0; i < friendLobbies.Count; i++)
                {
                    _coopFriendLobbies.Add(friendLobbies[i]);
                }
            }

            _coopOnlineSteamFriends.Clear();
            if (onlineSteamFriends != null)
            {
                for (int i = 0; i < onlineSteamFriends.Count; i++)
                {
                    _coopOnlineSteamFriends.Add(onlineSteamFriends[i]);
                }
            }

            RenderCoopView();
        }

        public LoadoutSelection GetSelectedLoadout()
        {
            ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            PlayerProfileState p = _session != null ? _session.Profile : null;
            string slot1Id = p != null ? p.SelectedSlot1WeaponId : cfg.MeleeWeaponId;
            string slot2Id = p != null ? p.SelectedSlot2WeaponId : cfg.FirearmWeaponId;
            string slot1Ammo = p != null ? p.SelectedSlot1AmmoItemId : string.Empty;
            string slot2Ammo = p != null ? p.SelectedSlot2AmmoItemId : cfg.AmmoItemId;
            WeaponAttachmentFlags slot1Att = p != null ? p.EquippedSlot1Attachments : WeaponAttachmentFlags.None;
            WeaponAttachmentFlags slot2Att = p != null ? p.EquippedSlot2Attachments : WeaponAttachmentFlags.None;

            return new LoadoutSelection(
                _takeMelee && !string.IsNullOrWhiteSpace(slot1Id),
                slot1Id,
                slot1Att,
                _takeFirearm && !string.IsNullOrWhiteSpace(slot2Id),
                slot2Id,
                slot2Att,
                _ammoCount,
                _secureAntidote,
                _bandageCount,
                _medkitCount,
                _foodCount,
                _waterCount,
                slot1Ammo,
                slot2Ammo);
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
            // Issue #201: _takeMelee/_takeFirearm represent general Slot 1 / Slot 2 equipped flags.
            // Reading legacy TakeMelee/TakeFirearm cleared Slot 1 whenever two firearms were equipped
            // (and cleared Slot 2 whenever two melee weapons were equipped).
            _takeMelee = selection.TakeSlot1;
            _takeFirearm = selection.TakeSlot2;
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
            CancelHubItemDrag();
            bool enteringHub = _showMainMenu && !showMainMenu;
            _showMainMenu = showMainMenu;
            _pendingDeleteProfileId = string.Empty;
            if (enteringHub)
            {
                _activeTab = HubBunkerTab.Loadout;
            }
            Render();
        }

        public void SelectTab(HubBunkerTab tab, bool notify = true)
        {
            CancelHubItemDrag();
            HideItemTooltip();
            bool changed = _activeTab != tab;
            if (changed && _activeTab == HubBunkerTab.Modding)
            {
                ClearModdingHoverPreview();
                SetModdingZoomState(false, notify: false);
                _hasBroadcastModdingVisual = false;
            }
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
            _takeMelee = def.TakeSlot1;
            _takeFirearm = def.TakeSlot2;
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
            _menuOptionsButton = Root.Q<Button>("menu-options-button");
            _menuQuitButton = Root.Q<Button>("menu-quit-button");
            _menuActiveProfileHint = Root.Q<Label>("menu-active-profile-hint");
            _menuVersionBadge = Root.Q<Label>("menu-version-badge");

            _hubEmblem = Root.Q("hub-emblem");
            _hubEmblemFallback = Root.Q<Label>("hub-emblem-fallback");
            _hubProfileName = Root.Q<Label>("hub-profile-name");
            _returnMainMenuButton = Root.Q<Button>("return-main-menu-button");
            _hubOptionsButton = Root.Q<Button>("hub-options-button");
            _hubInfectionPill = Root.Q<Button>("hub-infection-pill");
            _hubCreditsValue = Root.Q<Label>("hub-credits-value");
            _hubXpValue = Root.Q<Label>("hub-xp-value");
            _hubRaidsValue = Root.Q<Label>("hub-raids-value");
            _footerDeploymentSummary = Root.Q<Label>("footer-deployment-summary");
            _footerSaveStatus = Root.Q<Label>("footer-save-status");
            _tabAlertBunker = Root.Q("tab-alert-bunker");
            _tabAlertCrew = Root.Q("tab-alert-crew");
            _tabAlertTraders = Root.Q("tab-alert-traders");
            _tabAlertCharacter = Root.Q("tab-alert-character");
            _tabAlertCoop = Root.Q("tab-alert-coop");

            _tabButtons.Clear();
            _tabViews.Clear();
            RegisterTabElements(HubBunkerTab.Deploy, "tab-deploy", "view-deploy");
            RegisterTabElements(HubBunkerTab.Loadout, "tab-loadout", "view-loadout");
            RegisterTabElements(HubBunkerTab.Modding, "tab-modding", "view-modding");
            RegisterTabElements(HubBunkerTab.Bunker, "tab-bunker", "view-bunker");
            RegisterTabElements(HubBunkerTab.Crew, "tab-crew", "view-crew");
            RegisterTabElements(HubBunkerTab.Traders, "tab-traders", "view-traders");
            RegisterTabElements(HubBunkerTab.Crafting, "tab-crafting", "view-crafting");
            RegisterTabElements(HubBunkerTab.Character, "tab-character", "view-character");
            RegisterTabElements(HubBunkerTab.Coop, "tab-coop", "view-coop");

            _deployMapColumn = Root.Q("deploy-map-column");
            _sectorMapFrame = Root.Q("sector-map-frame");
            _sectorMapCanvas = Root.Q("sector-map-canvas");
            _mapHomebaseMarker = Root.Q("map-homebase-marker");
            _mapHomebaseLabel = Root.Q<Label>("map-homebase-label");
            _mapEastStrip = Root.Q<Label>("map-east-strip");
            _sectorPinsLayer = Root.Q("sector-pins-layer");
            _loadoutRotateLeftBtn = Root.Q<Button>("loadout-rotate-left-btn");
            _loadoutRotateRightBtn = Root.Q<Button>("loadout-rotate-right-btn");
            _loadoutZoomToggleBtn = Root.Q<Button>("loadout-zoom-toggle-btn");
            _paperdollOpenWindow = Root.Q("paperdoll-open-window");
            _bunkerFocusOverviewBtn = Root.Q<Button>("bunker-focus-overview-btn");
            _bunkerFocusWorkbenchBtn = Root.Q<Button>("bunker-focus-workbench-btn");
            _bunkerFocusMedbayBtn = Root.Q<Button>("bunker-focus-medbay-btn");
            _bunkerFocusGarageBtn = Root.Q<Button>("bunker-focus-garage-btn");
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
            _deployThreatsCell = Root.Q("deploy-threats-cell");
            _deployThreatsValue = Root.Q<Label>("deploy-threats-value");
            _deployExfilValue = Root.Q<Label>("deploy-exfil-value");
            _deployFuelCell = Root.Q("deploy-fuel-cell");
            _deployFuelValue = Root.Q<Label>("deploy-fuel-value");
            _deployContractsBox = Root.Q("deploy-contracts-box");
            _deployContractsList = Root.Q("deploy-contracts-list");
            _deployTodHint = Root.Q<Label>("deploy-tod-hint");
            _deployTimeOfDayButton = Root.Q<Button>("deploy-timeofday-button");
            _deployEditLoadoutButton = Root.Q<Button>("deploy-edit-loadout-button");
            _deployLoadoutSummary = Root.Q<Label>("deploy-loadout-summary");
            _deployLoadoutBadges = Root.Q("deploy-loadout-badges");
            _deployBlockerBanner = Root.Q("deploy-blocker-banner");
            _deployBlockerTitle = Root.Q<Label>("deploy-blocker-title");
            _deployBlockerText = Root.Q<Label>("deploy-blocker-text");
            _deployBlockerActionBtn = Root.Q<Button>("deploy-blocker-action-btn");
            _deployStartRaidButton = Root.Q<Button>("deploy-start-raid-button");

            _loadoutStashSummary = Root.Q<Label>("loadout-stash-summary");
            _stashFilterButtons.Clear();
            RegisterFilterButton(StashFilterCategory.All, "stash-filter-all");
            RegisterFilterButton(StashFilterCategory.Weapons, "stash-filter-weapons");
            RegisterFilterButton(StashFilterCategory.Ammo, "stash-filter-ammo");
            RegisterFilterButton(StashFilterCategory.Meds, "stash-filter-meds");
            RegisterFilterButton(StashFilterCategory.Loot, "stash-filter-loot");
            _stashList = Root.Q("stash-list");
            _hubStashPanel = Root.Q("stash-panel");
            _hubWeightBonusPill = Root.Q("hub-weight-bonus-pill");
            _hubWeightSummaryValue = Root.Q<Label>("hub-weight-summary-value");
            _hubWeightBarFill = Root.Q("hub-weight-bar-fill");
            _hubWeightMarkerComfort = Root.Q("hub-weight-marker-comfort");
            _hubWeightMarkerHeavy = Root.Q("hub-weight-marker-heavy");
            _hubWeightThresholdComfort = Root.Q<Label>("hub-weight-threshold-comfort");
            _hubWeightThresholdHeavy = Root.Q<Label>("hub-weight-threshold-heavy");
            _hubWeightThresholdOverweight = Root.Q<Label>("hub-weight-threshold-overweight");
            _hubWeightImpactLabel = Root.Q<Label>("hub-weight-impact-label");
            _hubBackpackListScroll = Root.Q<ScrollView>("hub-backpack-list-scroll");
            _hubBackpackList = Root.Q("hub-backpack-list");
            _hubBackpackCellsValue = Root.Q<Label>("hub-backpack-cells-value");
            _hubSecureList = Root.Q("hub-secure-list");
            _hubSecureCellsValue = Root.Q<Label>("hub-secure-cells-value");
            _hubLoadoutWeightPill = Root.Q<Label>("hub-loadout-weight-pill");
            _hubLoadoutTileBar = Root.Q("hub-loadout-tile-bar");
            _hubLoadoutTileLabel = Root.Q<Label>("hub-loadout-tile-label");
            _hubTileUnpackBtn = Root.Q<Button>("hub-tile-unpack-btn");
            _hubTileUnpackOneBtn = Root.Q<Button>("hub-tile-unpack-one-btn");
            _hubTileUnpackHalfBtn = Root.Q<Button>("hub-tile-unpack-half-btn");
            _hubTileSplitBtn = Root.Q<Button>("hub-tile-split-btn");
            _hubTileTransferBtn = Root.Q<Button>("hub-tile-transfer-btn");
            _slotMelee = Root.Q("slot-melee");
            _slotMeleeIcon = Root.Q("slot-melee-icon");
            _slotMeleeValue = Root.Q<Label>("slot-melee-value");
            _slotFirearm = Root.Q("slot-firearm");
            _slotFirearmIcon = Root.Q("slot-firearm-icon");
            _slotFirearmValue = Root.Q<Label>("slot-firearm-value");
            _slotArmorSpecialist = Root.Q("slot-armor-specialist");
            _slotArmorSpecialistValue = Root.Q<Label>("slot-armor-specialist-value");
            _statDamageMitigationValue = Root.Q<Label>("stat-damage-mitigation-value");
            _statBleedMitigationValue = Root.Q<Label>("stat-bleed-mitigation-value");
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
            _loadoutModFeedbackBanner = Root.Q("loadout-mod-feedback-banner");
            _loadoutModFeedbackText = Root.Q<Label>("loadout-mod-feedback-text");
            _loadoutMeleeDropSlot = Root.Q("loadout-melee-drop-slot");
            _loadoutMeleeEmptyGlyph = Root.Q<Label>("loadout-melee-empty-glyph");
            _loadoutMeleeTitle = Root.Q<Label>("loadout-melee-title");
            _loadoutMeleeSub = Root.Q<Label>("loadout-melee-sub");
            _loadoutMeleeStatusPill = Root.Q<Label>("loadout-melee-status-pill");
            _loadoutMeleeUnequipButton = Root.Q<Button>("loadout-melee-unequip-button");
            _loadoutFirearmDropSlot = Root.Q("loadout-firearm-drop-slot");
            _loadoutFirearmEmptyGlyph = Root.Q<Label>("loadout-firearm-empty-glyph");
            _loadoutFirearmTitle = Root.Q<Label>("loadout-firearm-title");
            _loadoutFirearmSub = Root.Q<Label>("loadout-firearm-sub");
            _loadoutFirearmStatusPill = Root.Q<Label>("loadout-firearm-status-pill");
            _loadoutFirearmUnequipButton = Root.Q<Button>("loadout-firearm-unequip-button");
            _loadoutAmmoTitle = Root.Q<Label>("loadout-ammo-title");
            _loadoutSlot1ModBadges = Root.Q<Label>("loadout-slot1-mod-badges");
            _loadoutSlot2ModBadges = Root.Q<Label>("loadout-slot2-mod-badges");
            _loadoutSlot1ModBtn = Root.Q<Button>("loadout-slot1-mod-btn");
            _loadoutSlot2ModBtn = Root.Q<Button>("loadout-slot2-mod-btn");
            _loadoutFistsAutoBadge = Root.Q<Label>("loadout-fists-auto-badge");
            _itemTooltip = Root.Q("hub-item-tooltip");
            _tooltipGeometryHooked = false;
            _ammoAvailSub = Root.Q<Label>("ammo-avail-sub");
            _ammoCountValue = Root.Q<Label>("ammo-count-value");
            _loadoutToCraftingButton = Root.Q<Button>("loadout-to-crafting-button");
            _loadoutToMapButton = Root.Q<Button>("loadout-to-map-button");
            QueryModdingElements();

            _bunkerBottomDock = Root.Q("bunker-bottom-dock");
            _bunkerOverviewStrip = Root.Q("bunker-overview-strip");
            _bunkerOvWorkbenchBtn = Root.Q<Button>("bunker-ov-workbench");
            _bunkerOvMedbayBtn = Root.Q<Button>("bunker-ov-medbay");
            _bunkerOvGarageBtn = Root.Q<Button>("bunker-ov-garage");
            _bunkerOvVehicleBtn = Root.Q<Button>("bunker-ov-vehicle");
            _bunkerOvWorkbenchVal = Root.Q<Label>("bunker-ov-workbench-val");
            _bunkerOvMedbayVal = Root.Q<Label>("bunker-ov-medbay-val");
            _bunkerOvGarageVal = Root.Q<Label>("bunker-ov-garage-val");
            _bunkerOvVehicleVal = Root.Q<Label>("bunker-ov-vehicle-val");
            _bunkerCoreRow = Root.Q("bunker-core-row");
            _bunkerCardWorkbench = Root.Q("bunker-card-workbench");
            _bunkerCardMedbay = Root.Q("bunker-card-medbay");
            _bunkerCardGarage = Root.Q("bunker-card-garage");
            _bunkerStationTiersDetail = Root.Q("bunker-station-tiers-detail");
            _bunkerBottomSplit = Root.Q("bunker-bottom-split");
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
            _bunkerLinkWorkbenchCraftBtn = Root.Q<Button>("bunker-link-workbench-craft");
            _bunkerMedbayLevel = Root.Q<Label>("bunker-medbay-level");
            _bunkerMedbayBars = Root.Q("bunker-medbay-bars");
            _bunkerMedbayBonus = Root.Q<Label>("bunker-medbay-bonus");
            _bunkerMedbayReq = Root.Q<Label>("bunker-medbay-req");
            _bunkerMedbayStatus = Root.Q<Label>("bunker-medbay-status");
            _bunkerMedbayTreatButton = Root.Q<Button>("bunker-medbay-treat-button");
            _bunkerUpgradeMedbayBtn = Root.Q<Button>("bunker-upgrade-medbay-btn");
            _bunkerLinkMedbayCraftBtn = Root.Q<Button>("bunker-link-medbay-craft");
            _bunkerGarageLevel = Root.Q<Label>("bunker-garage-level");
            _bunkerGarageBars = Root.Q("bunker-garage-bars");
            _bunkerGarageBonus = Root.Q<Label>("bunker-garage-bonus");
            _bunkerGarageReq = Root.Q<Label>("bunker-garage-req");
            _bunkerUpgradeGarageBtn = Root.Q<Button>("bunker-upgrade-garage-btn");
            _bunkerLinkGarageDeployBtn = Root.Q<Button>("bunker-link-garage-deploy");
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
            _traderOffersFilterBar = Root.Q("trader-offers-filter-bar");
            _traderOffersList = Root.Q("trader-offers-list");
            _traderSellBonusHint = Root.Q<Label>("trader-sell-bonus-hint");
            _traderSellFilterBar = Root.Q("trader-sell-filter-bar");
            _traderSellList = Root.Q("trader-sell-list");
            _traderModeTradeBtn = Root.Q<Button>("trader-mode-trade-btn");
            _traderModeContractsBtn = Root.Q<Button>("trader-mode-contracts-btn");
            _traderTradeWorkspace = Root.Q("trader-trade-workspace");
            _traderContractsWorkspace = Root.Q("trader-contracts-workspace");
            _traderActiveContractsLabel = Root.Q<Label>("trader-active-contracts-label");
            _traderActiveContractsChips = Root.Q("trader-active-contracts-chips");
            _traderContractsList = Root.Q("trader-contracts-list");
            _traderContractDossierContent = Root.Q("trader-contract-dossier-content");
            _traderContractActionHint = Root.Q<Label>("trader-contract-action-hint");
            _contractAcceptBtn = Root.Q<Button>("contract-accept-btn");
            _contractClaimBtn = Root.Q<Button>("contract-claim-btn");
            _contractAbandonBtn = Root.Q<Button>("contract-abandon-btn");

            _craftingWorkbenchPill = Root.Q<Label>("crafting-workbench-pill");
            _craftingMedbayPill = Root.Q<Label>("crafting-medbay-pill");
            _craftingStashCellsPill = Root.Q<Label>("crafting-stash-cells-pill");
            _craftingFeedbackBanner = Root.Q("crafting-feedback-banner");
            _craftingFeedbackText = Root.Q<Label>("crafting-feedback-text");
            _craftingRecipeList = Root.Q("crafting-recipe-list");
            _craftingMaterialsSummary = Root.Q("crafting-materials-summary");
            _craftingFilterAllBtn = Root.Q<Button>("crafting-filter-all");
            _craftingFilterWorkbenchBtn = Root.Q<Button>("crafting-filter-workbench");
            _craftingFilterMedbayBtn = Root.Q<Button>("crafting-filter-medbay");
            _craftingSearchInput = Root.Q<TextField>("crafting-search-input");
            _craftingGroupFilterBar = Root.Q("crafting-group-filter-bar");
            _craftingTierFilterBar = Root.Q("crafting-tier-filter-bar");

            _charProfileName = Root.Q<Label>("char-profile-name");
            _charStatusPill = Root.Q<Label>("char-status-pill");
            _charLevelBox = Root.Q("char-level-box");
            _charLevelLabel = Root.Q<Label>("char-level-label");
            _charXpDetail = Root.Q<Label>("char-xp-detail");
            _charXpBarFill = Root.Q("char-xp-bar-fill");
            _charXpMetaLine = Root.Q<Label>("char-xp-meta-line");
            _charMigrationBanner = Root.Q("char-migration-banner");
            _charMigrationDismissBtn = Root.Q<Button>("char-migration-dismiss-btn");
            _charRaidsValue = Root.Q<Label>("char-raids-value");
            _charExtractedValue = Root.Q<Label>("char-extracted-value");
            _charDiedValue = Root.Q<Label>("char-died-value");
            _charSurvivalRateValue = Root.Q<Label>("char-survival-rate-value");
            _charCrewBonusBadge = Root.Q<Label>("char-crew-bonus-badge");
            _charActiveBonusesList = Root.Q("char-active-bonuses-list");
            _charDossierIdentityLine = Root.Q<Label>("char-dossier-identity-line");
            _charOpenCrewBtn = Root.Q<Button>("char-open-crew-btn");
            _charSkillPointsPill = Root.Q<Label>("char-skillpoints-pill");
            _charBranchSummaryPill = Root.Q<Label>("char-branch-summary-pill");
            _charRespecButton = Root.Q<Button>("char-respec-button");
            _charFeedbackBanner = Root.Q("char-feedback-banner");
            _charFeedbackText = Root.Q<Label>("char-feedback-text");
            _skillTabFirearmsBtn = Root.Q<Button>("skill-tab-firearms");
            _skillTabMeleeBtn = Root.Q<Button>("skill-tab-melee");
            _skillTabStealthBtn = Root.Q<Button>("skill-tab-stealth");
            _skillTabLogisticsBtn = Root.Q<Button>("skill-tab-logistics");
            _skillFirearmsFilterBar = Root.Q("skill-firearms-filter-bar");
            _skillFilterAllBtn = Root.Q<Button>("skill-filter-all");
            _skillFilter9mmBtn = Root.Q<Button>("skill-filter-9mm");
            _skillFilter12gBtn = Root.Q<Button>("skill-filter-12g");
            _skillFilter556Btn = Root.Q<Button>("skill-filter-556");
            _skillFilterPrecisionBtn = Root.Q<Button>("skill-filter-precision");
            _skillTreeContent = Root.Q("skill-tree-content");

            _coopModePill = Root.Q<Label>("coop-mode-pill");
            _coopTransportPill = Root.Q<Label>("coop-transport-pill");
            _coopRelayPill = Root.Q<Label>("coop-relay-pill");
            _coopPlayerCountPill = Root.Q<Label>("coop-player-count-pill");
            _coopTransportSteamBtn = Root.Q<Button>("coop-transport-steam-btn");
            _coopTransportLanBtn = Root.Q<Button>("coop-transport-lan-btn");
            _coopSteamDetailLabel = Root.Q<Label>("coop-steam-detail-label");
            _coopConnectingStrip = Root.Q("coop-connecting-strip");
            _coopConnectingLabel = Root.Q<Label>("coop-connecting-label");
            _coopCancelConnectButton = Root.Q<Button>("coop-cancel-connect-button");
            _coopFeedbackBanner = Root.Q("coop-feedback-banner");
            _coopFeedbackText = Root.Q<Label>("coop-feedback-text");
            _coopHostPortGroup = Root.Q("coop-host-port-group");
            _coopHostPortInput = Root.Q<TextField>("coop-host-port-input");
            _coopHostStartButton = Root.Q<Button>("coop-host-start-button");
            _coopInviteButton = Root.Q<Button>("coop-invite-button");
            _coopCopyTokenButton = Root.Q<Button>("coop-copy-token-button");
            _coopSessionStopButton = Root.Q<Button>("coop-session-stop-button");
            _coopJoinInputCaption = Root.Q<Label>("coop-join-input-caption");
            _coopJoinIpInput = Root.Q<TextField>("coop-join-ip-input");
            _coopJoinPortGroup = Root.Q("coop-join-port-group");
            _coopJoinPortInput = Root.Q<TextField>("coop-join-port-input");
            _coopJoinButton = Root.Q<Button>("coop-join-button");
            _coopFriendsStrip = Root.Q("coop-friends-strip");
            _coopFriendsCountPill = Root.Q<Label>("coop-friends-count-pill");
            _coopFriendsRefreshButton = Root.Q<Button>("coop-friends-refresh-button");
            _coopFriendsList = Root.Q("coop-friends-list");
            _coopSlotsRow = Root.Q("coop-slots-row");
            _coopTopDock = Root.Q(className: "coop-top-dock");
            _coopBottomDock = Root.Q(className: "coop-bottom-dock");
            _coopLampLabelsLayer = Root.Q("coop-lamp-labels-layer");
            for (int i = 0; i < 4; i++)
            {
                _coopLampChips[i] = Root.Q($"coop-lamp-chip-{i}");
                _coopLampNameLabels[i] = Root.Q<Label>($"coop-lamp-name-{i}");
                _coopLampStatusLabels[i] = Root.Q<Label>($"coop-lamp-status-{i}");
            }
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
            if (_menuOptionsButton != null) _menuOptionsButton.clicked += HandleOpenOptions;
            if (_menuQuitButton != null) _menuQuitButton.clicked += HandleQuitGame;
            if (_returnMainMenuButton != null) _returnMainMenuButton.clicked += HandleReturnToMainMenu;
            if (_hubOptionsButton != null) _hubOptionsButton.clicked += HandleOpenOptions;
            if (_hubInfectionPill != null) _hubInfectionPill.clicked += HandleJumpToMedbay;
            if (_deployTimeOfDayButton != null) _deployTimeOfDayButton.clicked += HandleToggleTimeOfDay;
            if (_deployEditLoadoutButton != null) _deployEditLoadoutButton.clicked += HandleJumpToLoadout;
            if (_deployBlockerActionBtn != null) _deployBlockerActionBtn.clicked += HandleDeployBlockerAction;
            if (_deployStartRaidButton != null) _deployStartRaidButton.clicked += HandleStartRaid;
            if (_hubTreatButton != null) _hubTreatButton.clicked += HandleHubTreat;
            if (_bunkerMedbayTreatButton != null) _bunkerMedbayTreatButton.clicked += HandleHubTreat;
            if (_loadoutMeleeUnequipButton != null) _loadoutMeleeUnequipButton.clicked += HandleUnequipMelee;
            if (_loadoutFirearmUnequipButton != null) _loadoutFirearmUnequipButton.clicked += HandleUnequipFirearm;
            if (_loadoutMeleeDropSlot != null) _loadoutMeleeDropSlot.RegisterCallback<PointerDownEvent>(OnMeleeDropSlotPointerDown);
            if (_loadoutFirearmDropSlot != null) _loadoutFirearmDropSlot.RegisterCallback<PointerDownEvent>(OnFirearmDropSlotPointerDown);
            if (_loadoutToCraftingButton != null) _loadoutToCraftingButton.clicked += HandleJumpToCraftingWorkbench;
            if (_loadoutToMapButton != null) _loadoutToMapButton.clicked += HandleJumpToDeploy;
            if (_bunkerUpgradeWorkbenchBtn != null) _bunkerUpgradeWorkbenchBtn.clicked += HandleUpgradeWorkbench;
            if (_bunkerLinkWorkbenchCraftBtn != null) _bunkerLinkWorkbenchCraftBtn.clicked += HandleJumpToCraftingWorkbench;
            if (_bunkerUpgradeMedbayBtn != null) _bunkerUpgradeMedbayBtn.clicked += HandleUpgradeMedbay;
            if (_bunkerLinkMedbayCraftBtn != null) _bunkerLinkMedbayCraftBtn.clicked += HandleJumpToCraftingMedbay;
            if (_bunkerUpgradeGarageBtn != null) _bunkerUpgradeGarageBtn.clicked += HandleUpgradeGarage;
            if (_bunkerLinkGarageDeployBtn != null) _bunkerLinkGarageDeployBtn.clicked += HandleJumpToDeploy;
            if (_bunkerUnlockVehicleBtn != null) _bunkerUnlockVehicleBtn.clicked += HandleUnlockVehicle;
            if (_bunkerFocusOverviewBtn != null) _bunkerFocusOverviewBtn.clicked += HandleFocusBunkerOverview;
            if (_bunkerFocusWorkbenchBtn != null) _bunkerFocusWorkbenchBtn.clicked += HandleFocusBunkerWorkbench;
            if (_bunkerFocusMedbayBtn != null) _bunkerFocusMedbayBtn.clicked += HandleFocusBunkerMedbay;
            if (_bunkerFocusGarageBtn != null) _bunkerFocusGarageBtn.clicked += HandleFocusBunkerGarage;
            if (_bunkerOvWorkbenchBtn != null) _bunkerOvWorkbenchBtn.clicked += HandleFocusBunkerWorkbench;
            if (_bunkerOvMedbayBtn != null) _bunkerOvMedbayBtn.clicked += HandleFocusBunkerMedbay;
            if (_bunkerOvGarageBtn != null) _bunkerOvGarageBtn.clicked += HandleFocusBunkerGarage;
            if (_bunkerOvVehicleBtn != null) _bunkerOvVehicleBtn.clicked += HandleFocusBunkerGarage;
            if (_loadoutSlot1ModBtn != null) _loadoutSlot1ModBtn.clicked += HandleOpenModdingForSlot1;
            if (_loadoutSlot2ModBtn != null) _loadoutSlot2ModBtn.clicked += HandleOpenModdingForSlot2;
            BindModdingControls();
            if (_craftingSearchInput != null) _craftingSearchInput.RegisterValueChangedCallback(OnCraftingSearchChanged);
            if (_loadoutRotateLeftBtn != null) _loadoutRotateLeftBtn.clicked += HandleRotateSurvivorLeft;
            if (_loadoutRotateRightBtn != null) _loadoutRotateRightBtn.clicked += HandleRotateSurvivorRight;
            if (_loadoutZoomToggleBtn != null) _loadoutZoomToggleBtn.clicked += HandleToggleLoadoutZoom;
            if (_paperdollOpenWindow != null)
            {
                _paperdollOpenWindow.RegisterCallback<PointerDownEvent>(OnSurvivorStagePointerDown);
                _paperdollOpenWindow.RegisterCallback<PointerMoveEvent>(OnSurvivorStagePointerMove);
                _paperdollOpenWindow.RegisterCallback<PointerUpEvent>(OnSurvivorStagePointerUp);
                _paperdollOpenWindow.RegisterCallback<PointerCaptureOutEvent>(OnSurvivorStagePointerCaptureOut);
            }
            if (_crewResupplyButton != null) _crewResupplyButton.clicked += HandleCrewResupply;
            if (_charOpenCrewBtn != null) _charOpenCrewBtn.clicked += HandleJumpToCrew;
            if (_charMigrationDismissBtn != null) _charMigrationDismissBtn.clicked += HandleSkillMigrationDismiss;
            if (_charRespecButton != null) _charRespecButton.clicked += HandleSkillRespec;
            if (_craftingFilterAllBtn != null) _craftingFilterAllBtn.clicked += HandleCraftingFilterAll;
            if (_craftingFilterWorkbenchBtn != null) _craftingFilterWorkbenchBtn.clicked += HandleCraftingFilterWorkbench;
            if (_craftingFilterMedbayBtn != null) _craftingFilterMedbayBtn.clicked += HandleCraftingFilterMedbay;
            if (_skillTabFirearmsBtn != null) _skillTabFirearmsBtn.clicked += HandleSkillTabFirearms;
            if (_skillTabMeleeBtn != null) _skillTabMeleeBtn.clicked += HandleSkillTabMelee;
            if (_skillTabStealthBtn != null) _skillTabStealthBtn.clicked += HandleSkillTabStealth;
            if (_skillTabLogisticsBtn != null) _skillTabLogisticsBtn.clicked += HandleSkillTabLogistics;
            if (_skillFilterAllBtn != null) _skillFilterAllBtn.clicked += HandleSkillFilterAll;
            if (_skillFilter9mmBtn != null) _skillFilter9mmBtn.clicked += HandleSkillFilter9mm;
            if (_skillFilter12gBtn != null) _skillFilter12gBtn.clicked += HandleSkillFilter12g;
            if (_skillFilter556Btn != null) _skillFilter556Btn.clicked += HandleSkillFilter556;
            if (_skillFilterPrecisionBtn != null) _skillFilterPrecisionBtn.clicked += HandleSkillFilterPrecision;
            if (_hubTileUnpackBtn != null) _hubTileUnpackBtn.clicked += HandleSelectedLoadoutTileUnpack;
            if (_hubTileUnpackOneBtn != null) _hubTileUnpackOneBtn.clicked += HandleSelectedLoadoutTileUnpackOne;
            if (_hubTileUnpackHalfBtn != null) _hubTileUnpackHalfBtn.clicked += HandleSelectedLoadoutTileUnpackHalf;
            if (_hubTileSplitBtn != null) _hubTileSplitBtn.clicked += HandleSelectedLoadoutTileSplit;
            if (_hubTileTransferBtn != null) _hubTileTransferBtn.clicked += HandleSelectedLoadoutTileTransfer;
            if (Root != null)
            {
                Root.RegisterCallback<PointerMoveEvent>(OnHubDragPointerMove);
                Root.RegisterCallback<PointerUpEvent>(OnHubDragPointerUp);
                Root.RegisterCallback<PointerCaptureOutEvent>(OnHubDragPointerCaptureOut);
                Root.RegisterCallback<PointerCancelEvent>(OnHubDragPointerCancel);
                Root.RegisterCallback<KeyDownEvent>(OnHubDragKeyDown);
            }
            if (_coopTransportSteamBtn != null) _coopTransportSteamBtn.clicked += HandleCoopSelectSteamTransport;
            if (_coopTransportLanBtn != null) _coopTransportLanBtn.clicked += HandleCoopSelectLanTransport;
            if (_coopCancelConnectButton != null) _coopCancelConnectButton.clicked += HandleCoopCancelConnect;
            if (_coopHostStartButton != null) _coopHostStartButton.clicked += HandleCoopHostStart;
            if (_coopInviteButton != null) _coopInviteButton.clicked += HandleCoopInvite;
            if (_coopCopyTokenButton != null) _coopCopyTokenButton.clicked += HandleCoopCopyInviteToken;
            if (_coopSessionStopButton != null) _coopSessionStopButton.clicked += HandleCoopStopSession;
            if (_coopJoinButton != null) _coopJoinButton.clicked += HandleCoopJoin;
            if (_coopFriendsRefreshButton != null) _coopFriendsRefreshButton.clicked += HandleCoopRefreshFriendLobbies;
            if (_coopReadyToggleButton != null) _coopReadyToggleButton.clicked += HandleCoopReadyToggle;
            if (_coopDeployButton != null) _coopDeployButton.clicked += HandleCoopDeploy;
            if (_traderModeTradeBtn != null) _traderModeTradeBtn.clicked += HandleTraderModeTrade;
            if (_traderModeContractsBtn != null) _traderModeContractsBtn.clicked += HandleTraderModeContracts;
            if (_contractAcceptBtn != null) _contractAcceptBtn.clicked += HandleContractAcceptClicked;
            if (_contractClaimBtn != null) _contractClaimBtn.clicked += HandleContractClaimClicked;
            if (_contractAbandonBtn != null) _contractAbandonBtn.clicked += HandleContractAbandonClicked;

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
            if (_menuOptionsButton != null) _menuOptionsButton.clicked -= HandleOpenOptions;
            if (_menuQuitButton != null) _menuQuitButton.clicked -= HandleQuitGame;
            if (_returnMainMenuButton != null) _returnMainMenuButton.clicked -= HandleReturnToMainMenu;
            if (_hubOptionsButton != null) _hubOptionsButton.clicked -= HandleOpenOptions;
            if (_hubInfectionPill != null) _hubInfectionPill.clicked -= HandleJumpToMedbay;
            if (_deployTimeOfDayButton != null) _deployTimeOfDayButton.clicked -= HandleToggleTimeOfDay;
            if (_deployEditLoadoutButton != null) _deployEditLoadoutButton.clicked -= HandleJumpToLoadout;
            if (_deployBlockerActionBtn != null) _deployBlockerActionBtn.clicked -= HandleDeployBlockerAction;
            if (_deployStartRaidButton != null) _deployStartRaidButton.clicked -= HandleStartRaid;
            if (_hubTreatButton != null) _hubTreatButton.clicked -= HandleHubTreat;
            if (_bunkerMedbayTreatButton != null) _bunkerMedbayTreatButton.clicked -= HandleHubTreat;
            if (_loadoutMeleeUnequipButton != null) _loadoutMeleeUnequipButton.clicked -= HandleUnequipMelee;
            if (_loadoutFirearmUnequipButton != null) _loadoutFirearmUnequipButton.clicked -= HandleUnequipFirearm;
            if (_loadoutMeleeDropSlot != null) _loadoutMeleeDropSlot.UnregisterCallback<PointerDownEvent>(OnMeleeDropSlotPointerDown);
            if (_loadoutFirearmDropSlot != null) _loadoutFirearmDropSlot.UnregisterCallback<PointerDownEvent>(OnFirearmDropSlotPointerDown);
            if (_loadoutToCraftingButton != null) _loadoutToCraftingButton.clicked -= HandleJumpToCraftingWorkbench;
            if (_loadoutToMapButton != null) _loadoutToMapButton.clicked -= HandleJumpToDeploy;
            if (_bunkerUpgradeWorkbenchBtn != null) _bunkerUpgradeWorkbenchBtn.clicked -= HandleUpgradeWorkbench;
            if (_bunkerLinkWorkbenchCraftBtn != null) _bunkerLinkWorkbenchCraftBtn.clicked -= HandleJumpToCraftingWorkbench;
            if (_bunkerUpgradeMedbayBtn != null) _bunkerUpgradeMedbayBtn.clicked -= HandleUpgradeMedbay;
            if (_bunkerLinkMedbayCraftBtn != null) _bunkerLinkMedbayCraftBtn.clicked -= HandleJumpToCraftingMedbay;
            if (_bunkerUpgradeGarageBtn != null) _bunkerUpgradeGarageBtn.clicked -= HandleUpgradeGarage;
            if (_bunkerLinkGarageDeployBtn != null) _bunkerLinkGarageDeployBtn.clicked -= HandleJumpToDeploy;
            if (_bunkerUnlockVehicleBtn != null) _bunkerUnlockVehicleBtn.clicked -= HandleUnlockVehicle;
            if (_bunkerFocusOverviewBtn != null) _bunkerFocusOverviewBtn.clicked -= HandleFocusBunkerOverview;
            if (_bunkerFocusWorkbenchBtn != null) _bunkerFocusWorkbenchBtn.clicked -= HandleFocusBunkerWorkbench;
            if (_bunkerFocusMedbayBtn != null) _bunkerFocusMedbayBtn.clicked -= HandleFocusBunkerMedbay;
            if (_bunkerFocusGarageBtn != null) _bunkerFocusGarageBtn.clicked -= HandleFocusBunkerGarage;
            if (_bunkerOvWorkbenchBtn != null) _bunkerOvWorkbenchBtn.clicked -= HandleFocusBunkerWorkbench;
            if (_bunkerOvMedbayBtn != null) _bunkerOvMedbayBtn.clicked -= HandleFocusBunkerMedbay;
            if (_bunkerOvGarageBtn != null) _bunkerOvGarageBtn.clicked -= HandleFocusBunkerGarage;
            if (_bunkerOvVehicleBtn != null) _bunkerOvVehicleBtn.clicked -= HandleFocusBunkerGarage;
            if (_loadoutSlot1ModBtn != null) _loadoutSlot1ModBtn.clicked -= HandleOpenModdingForSlot1;
            if (_loadoutSlot2ModBtn != null) _loadoutSlot2ModBtn.clicked -= HandleOpenModdingForSlot2;
            UnbindModdingControls();
            if (_craftingSearchInput != null) _craftingSearchInput.UnregisterValueChangedCallback(OnCraftingSearchChanged);
            if (_loadoutRotateLeftBtn != null) _loadoutRotateLeftBtn.clicked -= HandleRotateSurvivorLeft;
            if (_loadoutRotateRightBtn != null) _loadoutRotateRightBtn.clicked -= HandleRotateSurvivorRight;
            if (_loadoutZoomToggleBtn != null) _loadoutZoomToggleBtn.clicked -= HandleToggleLoadoutZoom;
            if (_paperdollOpenWindow != null)
            {
                _paperdollOpenWindow.UnregisterCallback<PointerDownEvent>(OnSurvivorStagePointerDown);
                _paperdollOpenWindow.UnregisterCallback<PointerMoveEvent>(OnSurvivorStagePointerMove);
                _paperdollOpenWindow.UnregisterCallback<PointerUpEvent>(OnSurvivorStagePointerUp);
                _paperdollOpenWindow.UnregisterCallback<PointerCaptureOutEvent>(OnSurvivorStagePointerCaptureOut);
            }
            if (_crewResupplyButton != null) _crewResupplyButton.clicked -= HandleCrewResupply;
            if (_charOpenCrewBtn != null) _charOpenCrewBtn.clicked -= HandleJumpToCrew;
            if (_charMigrationDismissBtn != null) _charMigrationDismissBtn.clicked -= HandleSkillMigrationDismiss;
            if (_charRespecButton != null) _charRespecButton.clicked -= HandleSkillRespec;
            if (_craftingFilterAllBtn != null) _craftingFilterAllBtn.clicked -= HandleCraftingFilterAll;
            if (_craftingFilterWorkbenchBtn != null) _craftingFilterWorkbenchBtn.clicked -= HandleCraftingFilterWorkbench;
            if (_craftingFilterMedbayBtn != null) _craftingFilterMedbayBtn.clicked -= HandleCraftingFilterMedbay;
            if (_skillTabFirearmsBtn != null) _skillTabFirearmsBtn.clicked -= HandleSkillTabFirearms;
            if (_skillTabMeleeBtn != null) _skillTabMeleeBtn.clicked -= HandleSkillTabMelee;
            if (_skillTabStealthBtn != null) _skillTabStealthBtn.clicked -= HandleSkillTabStealth;
            if (_skillTabLogisticsBtn != null) _skillTabLogisticsBtn.clicked -= HandleSkillTabLogistics;
            if (_skillFilterAllBtn != null) _skillFilterAllBtn.clicked -= HandleSkillFilterAll;
            if (_skillFilter9mmBtn != null) _skillFilter9mmBtn.clicked -= HandleSkillFilter9mm;
            if (_skillFilter12gBtn != null) _skillFilter12gBtn.clicked -= HandleSkillFilter12g;
            if (_skillFilter556Btn != null) _skillFilter556Btn.clicked -= HandleSkillFilter556;
            if (_skillFilterPrecisionBtn != null) _skillFilterPrecisionBtn.clicked -= HandleSkillFilterPrecision;
            if (_hubTileUnpackBtn != null) _hubTileUnpackBtn.clicked -= HandleSelectedLoadoutTileUnpack;
            if (_hubTileUnpackOneBtn != null) _hubTileUnpackOneBtn.clicked -= HandleSelectedLoadoutTileUnpackOne;
            if (_hubTileUnpackHalfBtn != null) _hubTileUnpackHalfBtn.clicked -= HandleSelectedLoadoutTileUnpackHalf;
            if (_hubTileSplitBtn != null) _hubTileSplitBtn.clicked -= HandleSelectedLoadoutTileSplit;
            if (_hubTileTransferBtn != null) _hubTileTransferBtn.clicked -= HandleSelectedLoadoutTileTransfer;
            if (Root != null)
            {
                Root.UnregisterCallback<PointerMoveEvent>(OnHubDragPointerMove);
                Root.UnregisterCallback<PointerUpEvent>(OnHubDragPointerUp);
                Root.UnregisterCallback<PointerCaptureOutEvent>(OnHubDragPointerCaptureOut);
                Root.UnregisterCallback<PointerCancelEvent>(OnHubDragPointerCancel);
                Root.UnregisterCallback<KeyDownEvent>(OnHubDragKeyDown);
            }
            if (_itemTooltip != null && _tooltipGeometryHooked)
            {
                _itemTooltip.UnregisterCallback<GeometryChangedEvent>(HandleTooltipGeometryChanged);
                _tooltipGeometryHooked = false;
            }
            CancelHubItemDrag();
            if (_coopTransportSteamBtn != null) _coopTransportSteamBtn.clicked -= HandleCoopSelectSteamTransport;
            if (_coopTransportLanBtn != null) _coopTransportLanBtn.clicked -= HandleCoopSelectLanTransport;
            if (_coopCancelConnectButton != null) _coopCancelConnectButton.clicked -= HandleCoopCancelConnect;
            if (_coopHostStartButton != null) _coopHostStartButton.clicked -= HandleCoopHostStart;
            if (_coopInviteButton != null) _coopInviteButton.clicked -= HandleCoopInvite;
            if (_coopCopyTokenButton != null) _coopCopyTokenButton.clicked -= HandleCoopCopyInviteToken;
            if (_coopSessionStopButton != null) _coopSessionStopButton.clicked -= HandleCoopStopSession;
            if (_coopJoinButton != null) _coopJoinButton.clicked -= HandleCoopJoin;
            if (_coopFriendsRefreshButton != null) _coopFriendsRefreshButton.clicked -= HandleCoopRefreshFriendLobbies;
            if (_coopReadyToggleButton != null) _coopReadyToggleButton.clicked -= HandleCoopReadyToggle;
            if (_coopDeployButton != null) _coopDeployButton.clicked -= HandleCoopDeploy;
            if (_traderModeTradeBtn != null) _traderModeTradeBtn.clicked -= HandleTraderModeTrade;
            if (_traderModeContractsBtn != null) _traderModeContractsBtn.clicked -= HandleTraderModeContracts;
            if (_contractAcceptBtn != null) _contractAcceptBtn.clicked -= HandleContractAcceptClicked;
            if (_contractClaimBtn != null) _contractClaimBtn.clicked -= HandleContractClaimClicked;
            if (_contractAbandonBtn != null) _contractAbandonBtn.clicked -= HandleContractAbandonClicked;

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

            if (_useProjected3DMap)
            {
                _sectorMapCanvas.style.width = Length.Percent(100f);
                _sectorMapCanvas.style.height = Length.Percent(100f);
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

        private void ApplyProjected3DMapClasses()
        {
            if (_deployMapColumn != null)
            {
                _deployMapColumn.EnableInClassList("deploy-map-column-3d-stage", _useProjected3DMap);
            }

            if (_sectorMapFrame != null)
            {
                _sectorMapFrame.EnableInClassList("sector-map-frame-3d-stage", _useProjected3DMap);
            }

            if (_sectorMapCanvas != null)
            {
                _sectorMapCanvas.EnableInClassList("sector-map-canvas-3d-stage", _useProjected3DMap);
                if (_useProjected3DMap)
                {
                    _sectorMapCanvas.style.backgroundImage = StyleKeyword.None;
                }
                else
                {
                    ApplyTexture(_sectorMapCanvas, sectorMapTexture);
                }
            }
        }

        private void ApplyStaticTextures()
        {
            if (Root == null)
            {
                return;
            }

            ApplyTextureWithFallback(_menuEmblem, _menuEmblemFallback, zseTitleLogoTexture != null ? zseTitleLogoTexture : zseEmblemTexture);
            ApplyTextureWithFallback(_hubEmblem, _hubEmblemFallback, zseEmblemTexture);
            if (!_useProjected3DMap)
            {
                ApplyTexture(_sectorMapCanvas, sectorMapTexture);
            }
            ApplyProjected3DMapClasses();

            ApplyTextureWithFallback(_traderPortraitMedic, _traderPortraitMedicFallback, traderMedicPortrait);
            ApplyTextureWithFallback(_traderPortraitTech, _traderPortraitTechFallback, traderTechPortrait);
            ApplyTextureWithFallback(_traderPortraitQuartermaster, _traderPortraitQuartermasterFallback, traderQuartermasterPortrait);

            string defaultMeleeId = _session != null ? _session.Config.MeleeWeaponId : "melee_crowbar";
            string defaultFirearmId = _session != null ? _session.Config.FirearmWeaponId : "gun_pistol_9mm";
            string defaultAmmoId = _session != null ? _session.Config.AmmoItemId : "ammo_9mm";
            ApplyTexture(_loadoutIconMelee, ResolveItemIcon(defaultMeleeId, ItemCategory.MeleeWeapon));
            ApplyTexture(_loadoutIconFirearm, ResolveItemIcon(defaultFirearmId, ItemCategory.Firearm));
            ApplyTexture(_loadoutIconAmmo, ResolveItemIcon(defaultAmmoId, ItemCategory.Ammo));
            ApplyTexture(_loadoutIconAntidote, ResolveItemIcon("med_antidote", ItemCategory.Antidote));
            ApplyTexture(_slotMeleeIcon, ResolveItemIcon(defaultMeleeId, ItemCategory.MeleeWeapon));
            ApplyTexture(_slotFirearmIcon, ResolveItemIcon(defaultFirearmId, ItemCategory.Firearm));
            ApplyTexture(_bunkerVehicleIcon, ResolveItemIcon("loot_vehicle_parts", ItemCategory.Loot));
            ApplyTexture(_crewStockFoodIcon, ResolveItemIcon("loot_canned_food", ItemCategory.Consumable));
            ApplyTexture(_crewStockWaterIcon, ResolveItemIcon("loot_water_bottle", ItemCategory.Consumable));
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

        private void HandleOpenOptions()
        {
            EmitClickFeedback();
            OptionsRequested?.Invoke();
        }

        private void HandleQuitGame()
        {
            EmitClickFeedback();
            QuitGameRequested?.Invoke();
        }

        private void HandleJumpToMedbay()
        {
            EmitClickFeedback();
            JumpToBunkerStation(BunkerStationType.Medbay);
        }

        private void JumpToBunkerStation(BunkerStationType station)
        {
            _activeBunkerFocus = station;
            SelectTab(HubBunkerTab.Bunker, notify: true);
            UpdateBunkerFocusPills();
            BunkerStationFocusRequested?.Invoke(station);
        }

        private void HandleJumpToCraftingWorkbench()
        {
            EmitClickFeedback();
            _craftingStationFilter = CraftingStationFilter.Workbench;
            SelectTab(HubBunkerTab.Crafting, notify: true);
        }

        private void HandleJumpToCraftingMedbay()
        {
            EmitClickFeedback();
            _craftingStationFilter = CraftingStationFilter.Medbay;
            SelectTab(HubBunkerTab.Crafting, notify: true);
        }

        private void HandleJumpToCrew()
        {
            EmitClickFeedback();
            SelectTab(HubBunkerTab.Crew, notify: true);
        }

        private void HandleJumpToTraderProvisions()
        {
            EmitClickFeedback();
            _selectedTraderId = "trader_medic";
            SelectTab(HubBunkerTab.Traders, notify: true);
            TraderSelected?.Invoke(_selectedTraderId);
        }

        private void HandleDeployBlockerAction()
        {
            EmitClickFeedback();
            SectorDeployCheck check = EvaluateCurrentSectorDeployment();
            if (string.Equals(check.ReasonCode, SectorDeployCheck.CodeInfectedInHub, StringComparison.Ordinal))
            {
                JumpToBunkerStation(BunkerStationType.Medbay);
            }
            else if (string.Equals(check.ReasonCode, SectorDeployCheck.CodeVehicleRequired, StringComparison.Ordinal))
            {
                JumpToBunkerStation(BunkerStationType.Garage);
            }
            else if (string.Equals(check.ReasonCode, SectorDeployCheck.CodeFuelRequired, StringComparison.Ordinal))
            {
                _selectedTraderId = "trader_tech";
                SelectTab(HubBunkerTab.Traders, notify: true);
                TraderSelected?.Invoke(_selectedTraderId);
            }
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

        private void HandleFocusBunkerOverview()
        {
            EmitClickFeedback();
            _activeBunkerFocus = null;
            UpdateBunkerFocusPills();
            RenderBunkerView();
            BunkerStationFocusRequested?.Invoke(null);
        }

        private void HandleFocusBunkerWorkbench()
        {
            EmitClickFeedback();
            _activeBunkerFocus = BunkerStationType.Workbench;
            UpdateBunkerFocusPills();
            RenderBunkerView();
            BunkerStationFocusRequested?.Invoke(BunkerStationType.Workbench);
        }

        private void HandleFocusBunkerMedbay()
        {
            EmitClickFeedback();
            _activeBunkerFocus = BunkerStationType.Medbay;
            UpdateBunkerFocusPills();
            RenderBunkerView();
            BunkerStationFocusRequested?.Invoke(BunkerStationType.Medbay);
        }

        private void HandleFocusBunkerGarage()
        {
            EmitClickFeedback();
            _activeBunkerFocus = BunkerStationType.Garage;
            UpdateBunkerFocusPills();
            RenderBunkerView();
            BunkerStationFocusRequested?.Invoke(BunkerStationType.Garage);
        }

        private void HandleOpenModdingForSlot1()
        {
            OpenModdingForEquippedSlot(0);
        }

        private void HandleOpenModdingForSlot2()
        {
            OpenModdingForEquippedSlot(1);
        }

        private void OpenModdingForEquippedSlot(int slotIndex)
        {
            if (_session == null || _session.Profile == null)
            {
                return;
            }

            EmitClickFeedback();
            PlayerProfileState profile = _session.Profile;
            profile.ReconcileStashGridWithLegacyContainer();
            string instId = profile.GetSelectedInstanceIdInSlot(slotIndex);
            if (string.IsNullOrWhiteSpace(instId))
            {
                string weaponId = profile.GetSelectedWeaponIdInSlot(slotIndex);
                GridItemPlacement fallback = !string.IsNullOrWhiteSpace(weaponId)
                    ? profile.StashGrid.FindWeaponPlacement(weaponId)
                    : null;
                instId = fallback != null ? fallback.InstanceId : string.Empty;
            }

            OpenModdingForWeapon(!string.IsNullOrWhiteSpace(instId) ? HubWeaponTarget.ForStash(instId) : default);
        }

        private void OnCraftingSearchChanged(ChangeEvent<string> evt)
        {
            _craftingSearchText = evt != null && evt.newValue != null ? evt.newValue : string.Empty;
            RenderCraftingView();
        }

        private void UpdateBunkerFocusPills()
        {
            SetFocusPillState(_bunkerFocusOverviewBtn, !_activeBunkerFocus.HasValue);
            SetFocusPillState(_bunkerFocusWorkbenchBtn, _activeBunkerFocus == BunkerStationType.Workbench);
            SetFocusPillState(_bunkerFocusMedbayBtn, _activeBunkerFocus == BunkerStationType.Medbay);
            SetFocusPillState(_bunkerFocusGarageBtn, _activeBunkerFocus == BunkerStationType.Garage);
        }

        private static void SetFocusPillState(Button btn, bool active)
        {
            if (btn == null) return;
            btn.EnableInClassList("stage-focus-pill-active", active);
        }

        private void HandleRotateSurvivorLeft()
        {
            EmitClickFeedback();
            SurvivorRotateDeltaRequested?.Invoke(35f);
        }

        private void HandleRotateSurvivorRight()
        {
            EmitClickFeedback();
            SurvivorRotateDeltaRequested?.Invoke(-35f);
        }

        private void HandleToggleLoadoutZoom()
        {
            EmitClickFeedback();
            _loadoutModZoomActive = !_loadoutModZoomActive;
            if (_loadoutZoomToggleBtn != null)
            {
                _loadoutZoomToggleBtn.text = _loadoutModZoomActive ? "TOTALE" : "WAFFEN-FOKUS";
                _loadoutZoomToggleBtn.EnableInClassList("stage-focus-pill-active", _loadoutModZoomActive);
            }
            LoadoutModFocusToggled?.Invoke(_loadoutModZoomActive);
        }

        private void OnSurvivorStagePointerDown(PointerDownEvent evt)
        {
            if (evt == null || evt.button != 1 || _paperdollOpenWindow == null) return;
            _isDraggingSurvivor = true;
            _survivorDragPointerId = evt.pointerId;
            _lastSurvivorDragX = evt.position.x;
            _paperdollOpenWindow.CapturePointer(evt.pointerId);
            evt.StopPropagation();
        }

        private void OnSurvivorStagePointerMove(PointerMoveEvent evt)
        {
            if (!_isDraggingSurvivor || evt == null || evt.pointerId != _survivorDragPointerId) return;
            float dx = evt.position.x - _lastSurvivorDragX;
            _lastSurvivorDragX = evt.position.x;
            if (Mathf.Abs(dx) > 0.25f)
            {
                SurvivorRotateDeltaRequested?.Invoke(-dx * 0.55f);
            }
            evt.StopPropagation();
        }

        private void OnSurvivorStagePointerUp(PointerUpEvent evt)
        {
            if (!_isDraggingSurvivor || evt == null || evt.pointerId != _survivorDragPointerId || evt.button != 1) return;
            _isDraggingSurvivor = false;
            _survivorDragPointerId = -1;
            if (_paperdollOpenWindow != null && _paperdollOpenWindow.HasPointerCapture(evt.pointerId))
            {
                _paperdollOpenWindow.ReleasePointer(evt.pointerId);
            }
            evt.StopPropagation();
        }

        private void OnSurvivorStagePointerCaptureOut(PointerCaptureOutEvent evt)
        {
            if (!_isDraggingSurvivor) return;
            if (evt != null && _survivorDragPointerId >= 0 && evt.pointerId != _survivorDragPointerId) return;
            _isDraggingSurvivor = false;
            _survivorDragPointerId = -1;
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

        public void SetCraftingStationFilter(CraftingStationFilter filter)
        {
            _craftingStationFilter = filter == CraftingStationFilter.Medbay
                ? CraftingStationFilter.Medbay
                : CraftingStationFilter.Workbench;
            _craftingGroupFilter = CraftingGroupFilter.All;
            _craftingTierFilter = 0;
            RenderCraftingView();
        }

        public CraftingStationFilter ActiveCraftingStationFilter => _craftingStationFilter;

        public void SetActiveSkillDiscipline(SkillDiscipline discipline)
        {
            _activeSkillDiscipline = discipline;
            RenderCharacterView();
        }

        public SkillDiscipline ActiveSkillDiscipline => _activeSkillDiscipline;

        public void SetFirearmsSkillFilter(FirearmsSkillFilter filter)
        {
            _activeFirearmsFilter = filter == FirearmsSkillFilter.All
                ? FirearmsSkillFilter.Cqb9mm
                : filter;
            RenderCharacterView();
        }

        public FirearmsSkillFilter ActiveFirearmsSkillFilter => _activeFirearmsFilter;

        private void HandleCraftingFilterAll()
        {
            EmitClickFeedback();
            SetCraftingStationFilter(CraftingStationFilter.All);
        }

        private void HandleCraftingFilterWorkbench()
        {
            EmitClickFeedback();
            SetCraftingStationFilter(CraftingStationFilter.Workbench);
        }

        private void HandleCraftingFilterMedbay()
        {
            EmitClickFeedback();
            SetCraftingStationFilter(CraftingStationFilter.Medbay);
        }

        private void HandleSkillTabFirearms()
        {
            EmitClickFeedback();
            SetActiveSkillDiscipline(SkillDiscipline.Firearms);
        }

        private void HandleSkillTabMelee()
        {
            EmitClickFeedback();
            SetActiveSkillDiscipline(SkillDiscipline.MeleeAndStrength);
        }

        private void HandleSkillTabStealth()
        {
            EmitClickFeedback();
            SetActiveSkillDiscipline(SkillDiscipline.StealthAndSurvival);
        }

        private void HandleSkillTabLogistics()
        {
            EmitClickFeedback();
            SetActiveSkillDiscipline(SkillDiscipline.ScavengingAndLogistics);
        }

        private void HandleSkillFilterAll()
        {
            EmitClickFeedback();
            SetFirearmsSkillFilter(FirearmsSkillFilter.All);
        }

        private void HandleSkillFilter9mm()
        {
            EmitClickFeedback();
            SetFirearmsSkillFilter(FirearmsSkillFilter.Cqb9mm);
        }

        private void HandleSkillFilter12g()
        {
            EmitClickFeedback();
            SetFirearmsSkillFilter(FirearmsSkillFilter.Shotgun12g);
        }

        private void HandleSkillFilter556()
        {
            EmitClickFeedback();
            SetFirearmsSkillFilter(FirearmsSkillFilter.Carbine556);
        }

        private void HandleSkillFilterPrecision()
        {
            EmitClickFeedback();
            SetFirearmsSkillFilter(FirearmsSkillFilter.Precision);
        }

        private void HandleSkillMigrationDismiss()
        {
            EmitClickFeedback();
            // MS1-09: Update live session profile immediately (for standalone UI views/tests), but leave
            // _catalog.ActiveProfile.PendingSkillTreeMigrationNotice for ZseGameApp.DismissSkillTreeMigrationNotice()
            // so the event handler reliably persists the dismissal to disk.
            if (_session != null && _session.Profile != null)
            {
                _session.Profile.DismissSkillTreeMigrationNotice();
            }

            if (SkillTreeMigrationNoticeDismissed == null && _catalog != null && _catalog.ActiveProfile != null)
            {
                _catalog.ActiveProfile.PendingSkillTreeMigrationNotice = false;
            }

            SetVisible(_charMigrationBanner, false);
            SkillTreeMigrationNoticeDismissed?.Invoke();
        }

        private void HandleCoopSelectSteamTransport()
        {
            EmitClickFeedback();
            CoopTransportModeSelected?.Invoke(CoopTransportMode.SteamP2pLobby);
        }

        private void HandleCoopSelectLanTransport()
        {
            EmitClickFeedback();
            CoopTransportModeSelected?.Invoke(CoopTransportMode.DirectIp);
        }

        private void HandleCoopCancelConnect()
        {
            EmitClickFeedback();
            CoopCancelConnectRequested?.Invoke();
        }

        private void HandleCoopCopyInviteToken()
        {
            EmitClickFeedback();
            CoopCopyInviteTokenRequested?.Invoke();
        }

        private void HandleCoopRefreshFriendLobbies()
        {
            EmitClickFeedback();
            CoopRefreshFriendLobbiesRequested?.Invoke();
        }

        private void HandleCoopHostStart()
        {
            EmitClickFeedback();
            if (_coopPreferredTransportMode == CoopTransportMode.SteamP2pLobby && _coopSteamAvailable)
            {
                CoopHostStartRequested?.Invoke(CoopLobbyState.DefaultPort);
                return;
            }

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

        private void HandleCoopInvite()
        {
            EmitClickFeedback();
            CoopInviteRequested?.Invoke();
        }

        private void HandleCoopJoin()
        {
            EmitClickFeedback();
            bool isSteamModeSelected = _coopPreferredTransportMode == CoopTransportMode.SteamP2pLobby && _coopSteamAvailable;
            string rawIp = _coopJoinIpInput != null
                ? _coopJoinIpInput.value
                : (isSteamModeSelected ? string.Empty : CoopLobbyState.DefaultAddress);
            string rawPort = _coopJoinPortInput != null ? _coopJoinPortInput.value : "7777";
            string trimmedIp = rawIp != null ? rawIp.Trim() : string.Empty;

            if (isSteamModeSelected && string.IsNullOrEmpty(trimmedIp))
            {
                SetCoopFeedback("Bitte Steam-Einladungs-Link (steam://joinlobby/...) einfügen oder oben einen Freund auswählen.", isWarning: true);
                return;
            }

            if (isSteamModeSelected &&
                ulong.TryParse(trimmedIp, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong numericLobbyId) &&
                numericLobbyId != 0UL &&
                CoopJoinByTokenRequested != null)
            {
                CoopJoinByTokenRequested.Invoke(string.Format(CultureInfo.InvariantCulture, "zse-steam://{0}", numericLobbyId));
                return;
            }

            if (!string.IsNullOrEmpty(trimmedIp) &&
                (trimmedIp.StartsWith("+connect_lobby", StringComparison.OrdinalIgnoreCase) ||
                 trimmedIp.Contains("://", StringComparison.Ordinal) ||
                 trimmedIp.Contains(":", StringComparison.Ordinal)) &&
                CoopJoinByTokenRequested != null)
            {
                CoopJoinByTokenRequested.Invoke(trimmedIp);
                return;
            }

            if (isSteamModeSelected &&
                !string.Equals(trimmedIp, "localhost", StringComparison.OrdinalIgnoreCase) &&
                !trimmedIp.Contains(".", StringComparison.Ordinal))
            {
                SetCoopFeedback("Ungültiger Steam-Einladungs-Link (erwartet: steam://joinlobby/..., Lobby-ID oder zse-lan://ip:port).", isWarning: true);
                return;
            }

            string err = string.Empty;
            if (!int.TryParse(rawPort, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedPort) ||
                !CoopLobbyState.TryValidateEndpoint(rawIp, parsedPort, out string normalizedIp, out ushort validPort, out err))
            {
                SetCoopFeedback(string.IsNullOrEmpty(err) ? "Bitte gültige Host-IP, Port oder Steam-Einladungs-Link angeben." : err, isWarning: true);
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

        private void HandleTraderModeTrade()
        {
            EmitClickFeedback();
            SetTraderContractsMode(false);
        }

        private void HandleTraderModeContracts()
        {
            EmitClickFeedback();
            SetTraderContractsMode(true);
        }

        private void HandleContractAcceptClicked()
        {
            if (string.IsNullOrWhiteSpace(_selectedContractId))
            {
                return;
            }

            EmitClickFeedback();
            ContractAcceptRequested?.Invoke(_selectedContractId);
        }

        private void HandleContractClaimClicked()
        {
            if (string.IsNullOrWhiteSpace(_selectedContractId))
            {
                return;
            }

            EmitClickFeedback();
            ContractClaimRequested?.Invoke(_selectedContractId);
        }

        private void HandleContractAbandonClicked()
        {
            if (string.IsNullOrWhiteSpace(_selectedContractId))
            {
                return;
            }

            EmitClickFeedback();
            ContractAbandonRequested?.Invoke(_selectedContractId);
        }

        private void HandleToggleTimeOfDay()
        {
            EmitClickFeedback();
            ToggleTimeOfDayRequested?.Invoke();
        }

        private void HandleUnequipMelee()
        {
            UnequipWeaponSlot(ActiveWeaponSlot.Melee);
        }

        private void HandleUnequipFirearm()
        {
            UnequipWeaponSlot(ActiveWeaponSlot.Firearm);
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
            string slot1Id = _session.Profile.SelectedSlot1WeaponId;
            string slot2Id = _session.Profile.SelectedSlot2WeaponId;
            string ammoId = _session.Profile.SelectedAmmoItemId;

            if (string.IsNullOrWhiteSpace(slot1Id) || stash.GetCount(slot1Id) <= 0) _takeMelee = false;
            bool sameSlotWeapon = _takeMelee && !string.IsNullOrWhiteSpace(slot1Id) && string.Equals(slot1Id, slot2Id, StringComparison.Ordinal);
            if (string.IsNullOrWhiteSpace(slot2Id) || stash.GetCount(slot2Id) < (sameSlotWeapon ? 2 : 1)) _takeFirearm = false;
            if (stash.GetCount(cfg.AntidoteItemId) <= 0) _secureAntidote = false;

            int maxAmmo = stash.GetCount(ammoId);
            _ammoCount = Math.Clamp(_ammoCount, 0, maxAmmo);
            _bandageCount = Math.Clamp(_bandageCount, 0, stash.GetCount(cfg.BandageItemId));
            _medkitCount = Math.Clamp(_medkitCount, 0, stash.GetCount(cfg.MedkitItemId));
            _foodCount = Math.Clamp(_foodCount, 0, stash.GetCount(cfg.FoodItemId));
            _waterCount = Math.Clamp(_waterCount, 0, stash.GetCount(cfg.WaterItemId));
        }

        private SectorDeployCheck EvaluateCurrentSectorDeployment()
        {
            SectorCatalogConfig catalog = _sectorCatalog ?? SectorCatalogConfig.Default();
            bool infected = IsCurrentlyInfected();
            if (_session != null && _session.Profile != null)
            {
                return catalog.EvaluateDeployment(_selectedSectorId, _session.Profile, infected);
            }

            ProfileSaveRecord active = _catalog != null ? _catalog.ActiveProfile : null;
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

            HideItemTooltip();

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
                case HubBunkerTab.Modding:
                    RenderModdingView();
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

    }
}
