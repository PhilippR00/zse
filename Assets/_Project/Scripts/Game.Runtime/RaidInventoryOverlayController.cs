using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// UI Toolkit presentation controller for the In-Raid Weight-Based List Inventory &amp; Modding Overlay ([Tab] / [I]).
    /// Thin presentation layer: reads Core.Simulation lists &amp; survival state, emits clean user intents.
    /// Zero static mutable or static readonly reference fields (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class RaidInventoryOverlayController : MonoBehaviour
    {
        private const float DragStartThresholdPixels = 9.0f;
        private const float DragGhostWidth = 240.0f;
        private const float DragGhostHeight = 46.0f;

        [Header("Item Icons (optional graceful fallbacks if unset)")]
        [SerializeField] private Texture2D _iconCrowbar;
        [SerializeField] private Texture2D _iconPistol;
        [SerializeField] private Texture2D _iconAmmo;
        [SerializeField] private Texture2D _iconAntidote;
        [SerializeField] private Texture2D _iconMedkit;
        [SerializeField] private Texture2D _iconBandage;
        [SerializeField] private Texture2D _iconFood;
        [SerializeField] private Texture2D _iconWater;
        [SerializeField] private Texture2D _iconScrap;
        [SerializeField] private Texture2D _iconVehicleParts;
        [SerializeField] private Texture2D _iconMedSupplies;

        private readonly ItemIconLookup _iconLookup = new ItemIconLookup();
        private PanelRenderer _panelRenderer;
        private int _lastReloadVersion = -1;

        private VisualElement _backdrop;
        private Label _weightPill;
        private Label _usePill;
        private Button _closeButton;

        private VisualElement _backpackPanel;
        private Label _backpackCellsLabel;
        private ScrollView _backpackScroll;
        private VisualElement _backpackList;

        private Label _weightBarLabel;
        private VisualElement _weightBarFill;
        private VisualElement _weightTickComfort;
        private VisualElement _weightTickHeavy;
        private Label _weightBarEffects;

        private VisualElement _securePanel;
        private Label _secureCellsLabel;
        private VisualElement _secureList;

        private VisualElement _equipMeleeSlot;
        private VisualElement _equipMeleeIcon;
        private Label _equipMeleeName;
        private VisualElement _equipSlot1ModsRow;
        private Label _equipMeleeHint;
        private VisualElement _equipFirearmSlot;
        private VisualElement _equipFirearmIcon;
        private Label _equipFirearmName;
        private Label _equipFirearmMag;
        private Label _equipFirearmMeta;
        private Label _equipModSd;
        private Label _equipModOpt;
        private Label _equipModMag;
        private Label _equipModLgt;
        private Label _equipModGrp;
        private Label _equipModStk;

        private VisualElement _dragGhost;
        private VisualElement _dragGhostIcon;
        private Label _dragGhostName;
        private Label _dragGhostMeta;
        private Label _dragGhostQty;

        private Label _statHp;
        private VisualElement _barHpFill;
        private VisualElement _barHpCapLock;
        private Label _statHunger;
        private VisualElement _barHungerFill;
        private Label _statThirst;
        private VisualElement _barThirstFill;
        private Label _statBleed;
        private Label _statInfection;
        private Label _statEncumbrance;

        private VisualElement _inspectIcon;
        private Label _inspectName;
        private Label _inspectCategory;
        private Label _inspectQtyCaption;
        private Label _inspectQty;
        private Label _inspectWeight;
        private Label _inspectValue;
        private Label _inspectDescription;
        private Label _inspectEffect;

        private VisualElement _moddingSection;
        private Label _moddingHeading;
        private VisualElement _weaponStatsBox;
        private Label _wstatDmg;
        private Label _wstatMag;
        private Label _wstatReload;
        private Label _wstatNoise;
        private Label _wstatZoom;
        private Label _modLockNotice;
        private Button _btnQuickAttachMod;
        private VisualElement _modSlotsList;
        private VisualElement _compatibleWeaponsBox;

        private Label _feedbackLabel;
        private Button _btnUse;
        private Button _btnTransfer;
        private Button _btnSplit;
        private Button _btnDrop;

        private enum SelectionKind
        {
            None = 0,
            BackpackItem = 1,
            SecureItem = 2,
            EquippedMelee = 3,
            EquippedFirearm = 4
        }

        private enum DragSourceKind
        {
            None = 0,
            BackpackItem = 1,
            SecureItem = 2,
            EquipSlot1 = 3,
            EquipSlot2 = 4
        }

        private enum DragTargetKind
        {
            None = 0,
            BackpackList = 1,
            SecureList = 2,
            EquipMeleeSlot = 3,
            EquipFirearmSlot = 4
        }

        private bool _isOpen;
        private bool _isDownedOrDead;
        private bool _hasClientVitalsOverride;
        private float _clientHungerPct = 100f;
        private float _clientThirstPct = 100f;
        private int _clientBleedStacks;
        private bool _clientIsInfected;
        private float _clientInfectionSeconds;
        private bool _clientIsUsingItem;
        private string _clientUsingItemId = string.Empty;
        private float _clientUseRemainingSeconds;
        private HubRaidSession _session;
        private PlayerCombatState _combat;
        private InfectionState _infection;
        private PlayerSurvivalState _survival;
        private SelectionKind _selectionKind = SelectionKind.None;
        private string _selectedInstanceId = string.Empty;
        private string _feedbackMessage = string.Empty;

        private bool _dragPending;
        private bool _dragActive;
        private int _dragPointerId = -1;
        private Vector2 _dragStartPanelPos;
        private Vector2 _dragLastPanelPos;
        private DragSourceKind _dragSourceKind = DragSourceKind.None;
        private string _dragInstanceId = string.Empty;
        private string _dragItemId = string.Empty;
        private int _dragQuantity;
        private bool _dragSourceInSecure;
        private WeaponAttachmentFlags _dragAttachments;
        private VisualElement _dragSourceElement;
        private DragTargetKind _dragHoverTarget = DragTargetKind.None;
        private bool _dragHoverValid;
        private string _suppressClickInstanceId = string.Empty;
        private int _suppressClickFrame = -1;
        private int _suppressEquipClickSlot = -1;
        private int _suppressEquipClickFrame = -1;

        public VisualElement Root { get; private set; }
        public bool IsOpen => _isOpen;
        public string SelectedInstanceId => _selectionKind == SelectionKind.BackpackItem || _selectionKind == SelectionKind.SecureItem
            ? _selectedInstanceId
            : string.Empty;
        public bool SelectedInSecureContainer => _selectionKind == SelectionKind.SecureItem;
        public bool IsEquippedFirearmSelected => _selectionKind == SelectionKind.EquippedFirearm;
        public bool IsEquippedMeleeSelected => _selectionKind == SelectionKind.EquippedMelee;
        public bool IsDragging => _dragActive;
        public bool DragPreviewIsValid => _dragActive && _dragHoverTarget != DragTargetKind.None && _dragHoverValid;

        public event Action CloseRequested;
        public event Action<string, string, bool> UseItemRequested;
        public event Action<string, bool> EquipWeaponRequested;
        public event Action<int, string, bool> EquipWeaponToSlotRequested;
        public event Action<int, bool> UnequipWeaponSlotRequested;
        public event Action SwapWeaponSlotsRequested;
        public event Action<int> DropEquippedWeaponSlotRequested;
        public event Action<string, bool, int?, int?, bool?> TransferItemRequested;
        public event Action<bool, string, int?, int?, bool?, bool?> SplitItemRequested;
        public event Action<string, bool> DropItemRequested;
        public event Action<RaidModWeaponTarget, string, string, string, bool?> AttachModRequested;
        public event Action<RaidModWeaponTarget, string, WeaponAttachmentFlags> DetachModRequested;
        public event Action UiClickFeedbackRequested;
        public event Action UiConfirmFeedbackRequested;
        public event Action UiErrorFeedbackRequested;

        private void Awake()
        {
            _panelRenderer = GetComponent<PanelRenderer>();
            if (_panelRenderer != null) _panelRenderer.sortingOrder = 40;
        }

        private void OnEnable()
        {
            if (_panelRenderer == null)
            {
                _panelRenderer = GetComponent<PanelRenderer>();
                if (_panelRenderer != null) _panelRenderer.sortingOrder = 40;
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

            UnbindButtons();
            Root = null;
            _backdrop = null;
            _lastReloadVersion = -1;
        }

        public void SetItemIcons(
            Texture2D crowbar,
            Texture2D pistol,
            Texture2D ammo,
            Texture2D antidote,
            Texture2D medkit,
            Texture2D bandage,
            Texture2D food,
            Texture2D water,
            Texture2D scrap)
        {
            _iconCrowbar = crowbar;
            _iconPistol = pistol;
            _iconAmmo = ammo;
            _iconAntidote = antidote;
            _iconMedkit = medkit;
            _iconBandage = bandage;
            _iconFood = food;
            _iconWater = water;
            _iconScrap = scrap;
            Render();
        }

        public void SetOpen(bool open)
        {
            _isOpen = open;
            if (!open)
            {
                CancelActiveDrag();
                _feedbackMessage = string.Empty;
            }

            Render();
        }

        public void SetFeedback(string message)
        {
            _feedbackMessage = message ?? string.Empty;
            RenderFeedback();
        }

        public void SelectItem(string instanceId, bool inSecureContainer)
        {
            _suppressClickInstanceId = string.Empty;
            _suppressClickFrame = -1;
            _suppressEquipClickSlot = -1;
            _suppressEquipClickFrame = -1;
            if (!_dragActive)
            {
                _dragPending = false;
                _dragPointerId = -1;
                _dragSourceKind = DragSourceKind.None;
                _dragSourceElement = null;
            }
            if (string.IsNullOrEmpty(instanceId))
            {
                _selectionKind = SelectionKind.None;
                _selectedInstanceId = string.Empty;
            }
            else
            {
                _selectionKind = inSecureContainer ? SelectionKind.SecureItem : SelectionKind.BackpackItem;
                _selectedInstanceId = instanceId;
            }

            Render();
        }

        public void SelectEquippedMelee()
        {
            _selectionKind = SelectionKind.EquippedMelee;
            _selectedInstanceId = string.Empty;
            Render();
        }

        public void SelectEquippedFirearm()
        {
            _selectionKind = SelectionKind.EquippedFirearm;
            _selectedInstanceId = string.Empty;
            Render();
        }

        /// <summary>
        /// Kept as a no-op for legacy callers; weight-based list inventory has no item rotation.
        /// </summary>
        public void TriggerRotateSelected()
        {
        }

        public void ApplyState(
            HubRaidSession session,
            PlayerCombatState combat,
            InfectionState infection,
            PlayerSurvivalState survival,
            bool isDownedOrDead = false)
        {
            _session = session;
            _combat = combat;
            _infection = infection;
            _survival = survival;
            _isDownedOrDead = isDownedOrDead;
            ValidateSelectionStillExists();
            Render();
        }

        public void RefreshLiveVitals(
            HubRaidSession session,
            PlayerCombatState combat,
            InfectionState infection,
            PlayerSurvivalState survival,
            bool isDownedOrDead = false)
        {
            _session = session;
            _combat = combat;
            _infection = infection;
            _survival = survival;
            _isDownedOrDead = isDownedOrDead;
            if (!_isOpen || Root == null || Root.panel == null)
            {
                return;
            }

            ActiveRaidLoadout raid = _session != null ? _session.CurrentRaid : null;
            ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = ResolveWeaponCatalog();
            RenderEquipmentSlots(raid, cfg);
            RenderHeaderWeightAndUse(raid, cfg, wCat);
            RenderCarryWeightBar(raid, cfg, wCat);
            RenderSurvivalStats();
        }

        private void OnUIReloaded(PanelRenderer renderer, VisualElement rootElement, int version)
        {
            if (version == _lastReloadVersion)
            {
                return;
            }

            UnbindButtons();
            _lastReloadVersion = version;
            Root = rootElement;
            if (Root == null)
            {
                return;
            }

            _backdrop = Root.Q("raid-inventory-backdrop");
            _weightPill = Root.Q<Label>("inv-weight-pill");
            _usePill = Root.Q<Label>("inv-use-pill");
            _closeButton = Root.Q<Button>("inv-btn-close");

            _backpackPanel = Root.Q("inv-backpack-panel");
            _backpackCellsLabel = Root.Q<Label>("inv-backpack-cells");
            _backpackScroll = Root.Q<ScrollView>("inv-backpack-scroll");
            _backpackList = Root.Q("inv-backpack-list");

            _weightBarLabel = Root.Q<Label>("inv-weight-bar-label");
            _weightBarFill = Root.Q("inv-weight-bar-fill");
            _weightTickComfort = Root.Q("inv-weight-tick-comfort");
            _weightTickHeavy = Root.Q("inv-weight-tick-heavy");
            _weightBarEffects = Root.Q<Label>("inv-weight-bar-effects");

            _securePanel = Root.Q("inv-secure-panel");
            _secureCellsLabel = Root.Q<Label>("inv-secure-cells");
            _secureList = Root.Q("inv-secure-list");

            _equipMeleeSlot = Root.Q("inv-equip-slot-melee");
            _equipMeleeIcon = Root.Q("inv-equip-melee-icon");
            _equipMeleeName = Root.Q<Label>("inv-equip-melee-name");
            _equipSlot1ModsRow = Root.Q("inv-equip-slot1-mods");
            _equipMeleeHint = Root.Q<Label>("inv-equip-melee-hint");
            _equipFirearmSlot = Root.Q("inv-equip-slot-firearm");
            _equipFirearmIcon = Root.Q("inv-equip-firearm-icon");
            _equipFirearmName = Root.Q<Label>("inv-equip-firearm-name");
            _equipFirearmMag = Root.Q<Label>("inv-equip-firearm-mag");
            _equipFirearmMeta = Root.Q<Label>("inv-equip-firearm-meta");
            _equipModSd = Root.Q<Label>("inv-equip-mod-sd");
            _equipModOpt = Root.Q<Label>("inv-equip-mod-opt");
            _equipModMag = Root.Q<Label>("inv-equip-mod-mag");
            _equipModLgt = Root.Q<Label>("inv-equip-mod-lgt");
            _equipModGrp = Root.Q<Label>("inv-equip-mod-grp");
            _equipModStk = Root.Q<Label>("inv-equip-mod-stk");

            _dragGhost = Root.Q("inv-drag-ghost");
            _dragGhostIcon = Root.Q("inv-drag-ghost-icon");
            _dragGhostName = Root.Q<Label>("inv-drag-ghost-name");
            _dragGhostMeta = Root.Q<Label>("inv-drag-ghost-meta");
            _dragGhostQty = Root.Q<Label>("inv-drag-ghost-qty");

            _statHp = Root.Q<Label>("inv-stat-hp");
            _barHpFill = Root.Q("inv-bar-hp-fill");
            _barHpCapLock = Root.Q("inv-bar-hp-cap-lock");
            _statHunger = Root.Q<Label>("inv-stat-hunger");
            _barHungerFill = Root.Q("inv-bar-hunger-fill");
            _statThirst = Root.Q<Label>("inv-stat-thirst");
            _barThirstFill = Root.Q("inv-bar-thirst-fill");
            _statBleed = Root.Q<Label>("inv-stat-bleed");
            _statInfection = Root.Q<Label>("inv-stat-infection");
            _statEncumbrance = Root.Q<Label>("inv-stat-encumbrance");

            _inspectIcon = Root.Q("inv-inspect-icon");
            _inspectName = Root.Q<Label>("inv-inspect-name");
            _inspectCategory = Root.Q<Label>("inv-inspect-category");
            _inspectQtyCaption = Root.Q<Label>("inv-inspect-qty-caption");
            _inspectQty = Root.Q<Label>("inv-inspect-qty");
            _inspectWeight = Root.Q<Label>("inv-inspect-weight");
            _inspectValue = Root.Q<Label>("inv-inspect-value");
            _inspectDescription = Root.Q<Label>("inv-inspect-description");
            _inspectEffect = Root.Q<Label>("inv-inspect-effect");

            _moddingSection = Root.Q("inv-modding-section");
            _moddingHeading = Root.Q<Label>("inv-modding-heading");
            _weaponStatsBox = Root.Q("inv-weapon-stats-box");
            _wstatDmg = Root.Q<Label>("inv-wstat-dmg");
            _wstatMag = Root.Q<Label>("inv-wstat-mag");
            _wstatReload = Root.Q<Label>("inv-wstat-reload");
            _wstatNoise = Root.Q<Label>("inv-wstat-noise");
            _wstatZoom = Root.Q<Label>("inv-wstat-zoom");
            _modLockNotice = Root.Q<Label>("inv-mod-lock-notice");
            _btnQuickAttachMod = Root.Q<Button>("inv-btn-quick-attach-mod");
            _modSlotsList = Root.Q("inv-mod-slots-list");
            _compatibleWeaponsBox = Root.Q("inv-compatible-weapons-box");

            _feedbackLabel = Root.Q<Label>("inv-feedback-label");
            _btnUse = Root.Q<Button>("inv-btn-use");
            _btnTransfer = Root.Q<Button>("inv-btn-transfer");
            _btnSplit = Root.Q<Button>("inv-btn-split");
            _btnDrop = Root.Q<Button>("inv-btn-drop");

            BindButtons();
            Render();
        }

        private void BindButtons()
        {
            if (_closeButton != null) _closeButton.clicked += HandleCloseClicked;
            if (_btnUse != null) _btnUse.clicked += HandleUseClicked;
            if (_btnTransfer != null) _btnTransfer.clicked += HandleTransferClicked;
            if (_btnSplit != null) _btnSplit.clicked += HandleSplitClicked;
            if (_btnDrop != null) _btnDrop.clicked += HandleDropClicked;

            if (_equipMeleeSlot != null)
            {
                _equipMeleeSlot.RegisterCallback<PointerDownEvent>(OnEquipSlot1PointerDown, TrickleDown.TrickleDown);
                _equipMeleeSlot.RegisterCallback<ClickEvent>(OnEquipMeleeSlotClicked);
                _equipMeleeSlot.RegisterCallback<NavigationSubmitEvent>(OnEquipMeleeSlotSubmit);
            }

            if (_equipFirearmSlot != null)
            {
                _equipFirearmSlot.RegisterCallback<PointerDownEvent>(OnEquipSlot2PointerDown, TrickleDown.TrickleDown);
                _equipFirearmSlot.RegisterCallback<ClickEvent>(OnEquipFirearmSlotClicked);
                _equipFirearmSlot.RegisterCallback<NavigationSubmitEvent>(OnEquipFirearmSlotSubmit);
            }

            if (_backdrop != null)
            {
                _backdrop.RegisterCallback<PointerMoveEvent>(OnBackdropPointerMove, TrickleDown.TrickleDown);
                _backdrop.RegisterCallback<PointerUpEvent>(OnBackdropPointerUp, TrickleDown.TrickleDown);
                _backdrop.RegisterCallback<PointerCancelEvent>(OnBackdropPointerCancel, TrickleDown.TrickleDown);
                _backdrop.RegisterCallback<PointerCaptureOutEvent>(OnBackdropPointerCaptureOut);
                _backdrop.RegisterCallback<KeyDownEvent>(OnBackdropKeyDown);
            }
        }

        private void UnbindButtons()
        {
            CancelActiveDrag();
            if (_closeButton != null) _closeButton.clicked -= HandleCloseClicked;
            if (_btnUse != null) _btnUse.clicked -= HandleUseClicked;
            if (_btnTransfer != null) _btnTransfer.clicked -= HandleTransferClicked;
            if (_btnSplit != null) _btnSplit.clicked -= HandleSplitClicked;
            if (_btnDrop != null) _btnDrop.clicked -= HandleDropClicked;

            if (_equipMeleeSlot != null)
            {
                _equipMeleeSlot.UnregisterCallback<PointerDownEvent>(OnEquipSlot1PointerDown, TrickleDown.TrickleDown);
                _equipMeleeSlot.UnregisterCallback<ClickEvent>(OnEquipMeleeSlotClicked);
                _equipMeleeSlot.UnregisterCallback<NavigationSubmitEvent>(OnEquipMeleeSlotSubmit);
            }

            if (_equipFirearmSlot != null)
            {
                _equipFirearmSlot.UnregisterCallback<PointerDownEvent>(OnEquipSlot2PointerDown, TrickleDown.TrickleDown);
                _equipFirearmSlot.UnregisterCallback<ClickEvent>(OnEquipFirearmSlotClicked);
                _equipFirearmSlot.UnregisterCallback<NavigationSubmitEvent>(OnEquipFirearmSlotSubmit);
            }

            if (_backdrop != null)
            {
                _backdrop.UnregisterCallback<PointerMoveEvent>(OnBackdropPointerMove, TrickleDown.TrickleDown);
                _backdrop.UnregisterCallback<PointerUpEvent>(OnBackdropPointerUp, TrickleDown.TrickleDown);
                _backdrop.UnregisterCallback<PointerCancelEvent>(OnBackdropPointerCancel, TrickleDown.TrickleDown);
                _backdrop.UnregisterCallback<PointerCaptureOutEvent>(OnBackdropPointerCaptureOut);
                _backdrop.UnregisterCallback<KeyDownEvent>(OnBackdropKeyDown);
            }
        }

        public void SetClientVitalsOverride(
            bool active,
            float hungerPct,
            float thirstPct,
            int bleedStacks,
            bool isInfected,
            float infectionSeconds,
            bool isUsingItem,
            string usingItemId,
            float useRemainingSeconds)
        {
            _hasClientVitalsOverride = active;
            _clientHungerPct = Mathf.Clamp(hungerPct, 0f, 100f);
            _clientThirstPct = Mathf.Clamp(thirstPct, 0f, 100f);
            _clientBleedStacks = Math.Max(0, bleedStacks);
            _clientIsInfected = isInfected;
            _clientInfectionSeconds = Math.Max(0f, infectionSeconds);
            _clientIsUsingItem = isUsingItem;
            _clientUsingItemId = usingItemId ?? string.Empty;
            _clientUseRemainingSeconds = Math.Max(0f, useRemainingSeconds);
        }

        private bool IsInteractionLocked()
        {
            bool usingItem = _hasClientVitalsOverride
                ? _clientIsUsingItem
                : (_survival != null && _survival.IsUsingItem);
            return _isDownedOrDead || (_combat != null && _combat.IsDead) || usingItem;
        }

        private void OnEquipSlot1PointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0 || IsInteractionLocked())
            {
                return;
            }

            BeginEquipSlotPendingDrag(evt.pointerId, evt.position, slotIndex: 0, _equipMeleeSlot);
        }

        private void OnEquipSlot2PointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0 || IsInteractionLocked())
            {
                return;
            }

            BeginEquipSlotPendingDrag(evt.pointerId, evt.position, slotIndex: 1, _equipFirearmSlot);
        }

        private void OnEquipMeleeSlotClicked(ClickEvent evt)
        {
            if (_dragActive)
            {
                return;
            }

            if (_suppressEquipClickSlot == 0 && _suppressEquipClickFrame == Time.frameCount)
            {
                _suppressEquipClickSlot = -1;
                _suppressEquipClickFrame = -1;
                return;
            }

            _suppressEquipClickSlot = -1;
            _suppressEquipClickFrame = -1;
            UiClickFeedbackRequested?.Invoke();
            SelectEquippedMelee();
        }

        private void OnEquipMeleeSlotSubmit(NavigationSubmitEvent evt)
        {
            UiClickFeedbackRequested?.Invoke();
            SelectEquippedMelee();
        }

        private void OnEquipFirearmSlotClicked(ClickEvent evt)
        {
            if (_dragActive)
            {
                return;
            }

            if (_suppressEquipClickSlot == 1 && _suppressEquipClickFrame == Time.frameCount)
            {
                _suppressEquipClickSlot = -1;
                _suppressEquipClickFrame = -1;
                return;
            }

            _suppressEquipClickSlot = -1;
            _suppressEquipClickFrame = -1;
            UiClickFeedbackRequested?.Invoke();
            SelectEquippedFirearm();
        }

        private void OnEquipFirearmSlotSubmit(NavigationSubmitEvent evt)
        {
            UiClickFeedbackRequested?.Invoke();
            SelectEquippedFirearm();
        }

        private void HandleCloseClicked()
        {
            UiClickFeedbackRequested?.Invoke();
            CloseRequested?.Invoke();
        }

        private void HandleUseClicked()
        {
            if (IsInteractionLocked())
            {
                return;
            }

            GridItemPlacement sel = GetSelectedPlacement();
            if (sel == null)
            {
                return;
            }

            ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            if (cfg.TryGetItem(sel.ItemId, out ItemDefinition def) &&
                (def.Category == ItemCategory.MeleeWeapon || def.Category == ItemCategory.Firearm))
            {
                EquipWeaponRequested?.Invoke(sel.InstanceId, SelectedInSecureContainer);
                return;
            }

            UseItemRequested?.Invoke(sel.ItemId, sel.InstanceId, SelectedInSecureContainer);
        }

        private void HandleTransferClicked()
        {
            if (IsInteractionLocked())
            {
                return;
            }

            if (_selectionKind == SelectionKind.EquippedMelee)
            {
                UnequipWeaponSlotRequested?.Invoke(0, false);
                return;
            }

            if (_selectionKind == SelectionKind.EquippedFirearm)
            {
                UnequipWeaponSlotRequested?.Invoke(1, false);
                return;
            }

            if (!string.IsNullOrEmpty(SelectedInstanceId))
            {
                TransferItemRequested?.Invoke(SelectedInstanceId, SelectedInSecureContainer, null, null, null);
            }
        }

        private void HandleSplitClicked()
        {
            if (IsInteractionLocked())
            {
                return;
            }

            if (!string.IsNullOrEmpty(SelectedInstanceId))
            {
                SplitItemRequested?.Invoke(SelectedInSecureContainer, SelectedInstanceId, null, null, null, null);
            }
        }

        private void HandleDropClicked()
        {
            if (IsInteractionLocked())
            {
                return;
            }

            if (_selectionKind == SelectionKind.EquippedMelee)
            {
                DropEquippedWeaponSlotRequested?.Invoke(0);
                return;
            }

            if (_selectionKind == SelectionKind.EquippedFirearm)
            {
                DropEquippedWeaponSlotRequested?.Invoke(1);
                return;
            }

            if (!string.IsNullOrEmpty(SelectedInstanceId))
            {
                DropItemRequested?.Invoke(SelectedInstanceId, SelectedInSecureContainer);
            }
        }

        private void Render()
        {
            if (Root == null || Root.panel == null)
            {
                return;
            }

            SetVisible(_backdrop, _isOpen);
            if (!_isOpen)
            {
                return;
            }

            ActiveRaidLoadout raid = _session != null ? _session.CurrentRaid : null;
            ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = ResolveWeaponCatalog();

            if (raid != null)
            {
                RenderItemList(raid.BackpackGrid, _backpackList, cfg, wCat, isSecure: false);
                RenderItemList(raid.SecureGrid, _secureList, cfg, wCat, isSecure: true);

                if (_backpackCellsLabel != null)
                {
                    float bagWeightKg = raid.BackpackGrid.ComputeTotalWeightKg(cfg, wCat);
                    _backpackCellsLabel.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} POSTEN · {1:0.0} kg",
                        raid.BackpackGrid.EntryCount,
                        bagWeightKg);
                }

                if (_secureCellsLabel != null)
                {
                    int maxEntries = raid.SecureGrid.IsListMode ? raid.SecureGrid.MaxEntries : 3;
                    _secureCellsLabel.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} / {1} ITEMS",
                        raid.SecureGrid.EntryCount,
                        maxEntries);
                }
            }

            RenderEquipmentSlots(raid, cfg);
            RenderHeaderWeightAndUse(raid, cfg, wCat);
            RenderCarryWeightBar(raid, cfg, wCat);
            RenderSurvivalStats();
            RenderInspector(raid, cfg, wCat);
            RenderFeedback();
        }

        private void RenderEquipmentSlots(ActiveRaidLoadout raid, ItemsAndLoadoutsConfig cfg)
        {
            if (_equipMeleeSlot != null)
            {
                _equipMeleeSlot.EnableInClassList("inv-equip-slot-selected", _selectionKind == SelectionKind.EquippedMelee);
            }

            if (_equipFirearmSlot != null)
            {
                _equipFirearmSlot.EnableInClassList("inv-equip-slot-selected", _selectionKind == SelectionKind.EquippedFirearm);
            }

            string slot1Id = raid != null ? raid.GetWeaponIdInSlot(0) : string.Empty;
            bool hasSlot1 = !string.IsNullOrWhiteSpace(slot1Id);
            bool slot1IsGun = hasSlot1 && raid.IsSlotFirearm(0);
            WeaponAttachmentFlags slot1Mods = slot1IsGun ? raid.GetAttachmentsInSlot(0) : WeaponAttachmentFlags.None;
            if (_equipSlot1ModsRow != null)
            {
                _equipSlot1ModsRow.Clear();
                if (slot1IsGun && slot1Mods != WeaponAttachmentFlags.None)
                {
                    AddModBadgesToRow(_equipSlot1ModsRow, slot1Mods, "inv-equip-slot1-mod-");
                }
            }
            if (_equipMeleeName != null)
            {
                _equipMeleeName.text = hasSlot1 ? cfg.GetDisplayName(slot1Id) : "Leer";
                if (_equipMeleeIcon != null)
                {
                    Texture2D tex = hasSlot1 ? ResolveIcon(slot1Id, slot1IsGun ? ItemCategory.Firearm : ItemCategory.MeleeWeapon) : null;
                    _equipMeleeIcon.style.backgroundImage = tex != null ? new StyleBackground(tex) : StyleKeyword.None;
                }
                if (_equipMeleeHint != null)
                {
                    if (!hasSlot1)
                    {
                        _equipMeleeHint.text = "Waffe hierher ziehen";
                    }
                    else if (slot1IsGun)
                    {
                        int mag = _combat != null ? _combat.GetAmmoInMagazineForSlot(0) : 0;
                        WeaponStatsSnapshot s1 = _combat != null ? _combat.GetWeaponStatsForSlot(0) : default;
                        _equipMeleeHint.text = _combat != null && s1.MagazineCapacity > 0
                            ? string.Format(CultureInfo.InvariantCulture, "{0} / {1}", mag, s1.MagazineCapacity)
                            : WeaponUiFormatter.GetCaliberLabel(raid.GetAmmoItemIdInSlot(0));
                    }
                    else
                    {
                        _equipMeleeHint.text = "Ziehen / Klick";
                    }
                }
            }

            string slot2Id = raid != null ? raid.GetWeaponIdInSlot(1) : string.Empty;
            bool hasSlot2 = !string.IsNullOrWhiteSpace(slot2Id);
            bool slot2IsGun = hasSlot2 && raid.IsSlotFirearm(1);
            WeaponAttachmentFlags slot2Mods = slot2IsGun ? raid.GetAttachmentsInSlot(1) : WeaponAttachmentFlags.None;

            if (_equipFirearmName != null)
            {
                _equipFirearmName.text = hasSlot2 ? cfg.GetDisplayName(slot2Id) : "Leer";
                if (_equipFirearmIcon != null)
                {
                    Texture2D tex = hasSlot2 ? ResolveIcon(slot2Id, slot2IsGun ? ItemCategory.Firearm : ItemCategory.MeleeWeapon) : null;
                    _equipFirearmIcon.style.backgroundImage = tex != null ? new StyleBackground(tex) : StyleKeyword.None;
                }
            }

            RenderEquippedFirearmModBadges(slot2Mods);

            if (_equipFirearmMag != null)
            {
                if (!hasSlot2)
                {
                    _equipFirearmMag.text = "—";
                }
                else if (slot2IsGun && _combat != null)
                {
                    int mag2 = _combat.GetAmmoInMagazineForSlot(1);
                    WeaponStatsSnapshot s2 = _combat.GetWeaponStatsForSlot(1);
                    _equipFirearmMag.text = s2.MagazineCapacity > 0
                        ? string.Format(CultureInfo.InvariantCulture, "{0} / {1}", mag2, s2.MagazineCapacity)
                        : "— / —";
                }
                else if (slot2IsGun)
                {
                    _equipFirearmMag.text = "— / —";
                }
                else
                {
                    _equipFirearmMag.text = "NAH";
                }
            }

            if (_equipFirearmMeta != null)
            {
                _equipFirearmMeta.text = !hasSlot2
                    ? "LEER"
                    : (slot2IsGun ? WeaponUiFormatter.GetCaliberLabel(raid.GetAmmoItemIdInSlot(1)) : "NAHKAMPF");
            }
        }

        private void RenderItemList(
            InventoryGrid grid,
            VisualElement listContainer,
            ItemsAndLoadoutsConfig cfg,
            WeaponCatalogConfig wCat,
            bool isSecure)
        {
            if (listContainer == null || grid == null)
            {
                return;
            }

            listContainer.Clear();
            IReadOnlyList<GridItemPlacement> placements = grid.Placements;
            string prefix = isSecure ? "list-item-sec-" : "list-item-bp-";

            if (!isSecure && placements.Count == 0)
            {
                var emptyLbl = new Label("Rucksack ist leer — keine Gegenstände dabei.");
                emptyLbl.AddToClassList("inv-list-empty-state");
                listContainer.Add(emptyLbl);
                return;
            }

            for (int i = 0; i < placements.Count; i++)
            {
                GridItemPlacement p = placements[i];
                bool hasDef = cfg.TryGetItem(p.ItemId, out ItemDefinition def);
                ItemCategory cat = hasDef ? def.Category : ItemCategory.Loot;
                bool isSelected = ((isSecure && _selectionKind == SelectionKind.SecureItem) ||
                                   (!isSecure && _selectionKind == SelectionKind.BackpackItem)) &&
                                  string.Equals(p.InstanceId, _selectedInstanceId, StringComparison.Ordinal);

                string capturedId = p.InstanceId;
                bool capturedSec = isSecure;
                string capturedItemId = p.ItemId;
                int capturedQty = p.Quantity;
                WeaponAttachmentFlags capturedAttachments = p.Attachments;

                var row = new Button(() =>
                {
                    if (_dragActive)
                    {
                        return;
                    }

                    if (_dragPending)
                    {
                        _dragPending = false;
                        _dragPointerId = -1;
                        _dragSourceKind = DragSourceKind.None;
                        _dragSourceElement = null;
                    }

                    if (!string.IsNullOrEmpty(_suppressClickInstanceId) &&
                        _suppressClickFrame == Time.frameCount &&
                        string.Equals(_suppressClickInstanceId, capturedId, StringComparison.Ordinal))
                    {
                        _suppressClickInstanceId = string.Empty;
                        _suppressClickFrame = -1;
                        return;
                    }

                    _suppressClickInstanceId = string.Empty;
                    _suppressClickFrame = -1;
                    UiClickFeedbackRequested?.Invoke();
                    SelectItem(capturedId, capturedSec);
                });

                row.RegisterCallback<PointerDownEvent>(evt =>
                {
                    if (evt.button != 0 || IsInteractionLocked())
                    {
                        return;
                    }

                    BeginPendingDrag(
                        evt.pointerId,
                        evt.position,
                        row,
                        capturedId,
                        capturedItemId,
                        capturedQty,
                        capturedSec,
                        capturedAttachments);
                }, TrickleDown.TrickleDown);

                row.name = prefix + p.InstanceId;
                row.AddToClassList("inv-list-row");
                if (isSecure)
                {
                    row.AddToClassList("inv-list-row-compact");
                }

                string catClass = GetCategoryAccentClass(cat);
                if (!string.IsNullOrEmpty(catClass))
                {
                    row.AddToClassList(catClass);
                }

                if (isSelected)
                {
                    row.AddToClassList("inv-list-row-selected");
                }

                var iconEl = new VisualElement();
                iconEl.AddToClassList("inv-row-icon");
                iconEl.pickingMode = PickingMode.Ignore;
                Texture2D iconTex = ResolveIcon(p.ItemId, cat);
                if (iconTex != null)
                {
                    iconEl.style.backgroundImage = new StyleBackground(iconTex);
                }

                var mainCol = new VisualElement();
                mainCol.AddToClassList("inv-row-main");
                mainCol.pickingMode = PickingMode.Ignore;

                var titleLine = new VisualElement();
                titleLine.AddToClassList("inv-row-title-line");
                titleLine.pickingMode = PickingMode.Ignore;

                var nameLbl = new Label(hasDef ? def.DisplayName : p.ItemId);
                nameLbl.AddToClassList("inv-row-name");
                nameLbl.pickingMode = PickingMode.Ignore;
                titleLine.Add(nameLbl);

                if (p.Quantity > 1)
                {
                    var qtyLbl = new Label(string.Format(CultureInfo.InvariantCulture, "x{0}", p.Quantity));
                    qtyLbl.AddToClassList("inv-row-qty");
                    qtyLbl.pickingMode = PickingMode.Ignore;
                    titleLine.Add(qtyLbl);
                }

                string hotkeyBadge = GetTileHotkeyBadge(p.ItemId);
                if (!string.IsNullOrEmpty(hotkeyBadge))
                {
                    var hkLbl = new Label(hotkeyBadge);
                    hkLbl.AddToClassList("inv-row-hotkey");
                    hkLbl.pickingMode = PickingMode.Ignore;
                    titleLine.Add(hkLbl);
                }

                if (hasDef && def.IsRaidOnlyItem)
                {
                    var roBadge = new Label("NUR IN-RAID");
                    roBadge.name = "inv-raid-only-badge-" + p.InstanceId;
                    roBadge.AddToClassList("inv-item-raid-only-badge");
                    roBadge.pickingMode = PickingMode.Ignore;
                    titleLine.Add(roBadge);
                }

                var metaLine = new VisualElement();
                metaLine.AddToClassList("inv-row-meta-line");
                metaLine.pickingMode = PickingMode.Ignore;

                var catLbl = new Label(GetCategoryLabelDe(cat));
                catLbl.AddToClassList("inv-row-cat");
                catLbl.pickingMode = PickingMode.Ignore;
                metaLine.Add(catLbl);

                if (cat == ItemCategory.Firearm && p.Attachments != WeaponAttachmentFlags.None)
                {
                    AddModBadgesToRow(metaLine, p.Attachments, "inv-row-mod-" + p.InstanceId + "-");
                }

                mainCol.Add(titleLine);
                mainCol.Add(metaLine);

                var rightCol = new VisualElement();
                rightCol.AddToClassList("inv-row-right");
                rightCol.pickingMode = PickingMode.Ignore;

                float unitWeight = hasDef ? def.WeightKg : 0f;
                float modWeight = (cat == ItemCategory.Firearm && p.Attachments != WeaponAttachmentFlags.None)
                    ? wCat.GetAttachmentWeightKg(p.Attachments, cfg)
                    : 0f;
                float totalWeight = (unitWeight * p.Quantity) + modWeight;
                int totalValue = (hasDef ? def.ValueCredits : 0) * p.Quantity;

                string weightText = p.Quantity > 1
                    ? string.Format(CultureInfo.InvariantCulture, "{0:0.00} kg ({1:0.00})", totalWeight, unitWeight)
                    : string.Format(CultureInfo.InvariantCulture, "{0:0.00} kg", totalWeight);
                var weightLbl = new Label(weightText);
                weightLbl.AddToClassList("inv-row-weight");
                weightLbl.pickingMode = PickingMode.Ignore;

                var valueLbl = new Label(string.Format(CultureInfo.InvariantCulture, "{0} CR", totalValue));
                valueLbl.AddToClassList("inv-row-value");
                valueLbl.pickingMode = PickingMode.Ignore;

                rightCol.Add(weightLbl);
                rightCol.Add(valueLbl);

                row.Add(iconEl);
                row.Add(mainCol);
                row.Add(rightCol);
                listContainer.Add(row);
            }

            if (isSecure)
            {
                int maxEntries = grid.IsListMode ? grid.MaxEntries : 3;
                for (int slotIdx = placements.Count; slotIdx < maxEntries; slotIdx++)
                {
                    var emptySlot = new VisualElement();
                    emptySlot.name = string.Format(CultureInfo.InvariantCulture, "sec-empty-slot-{0}", slotIdx);
                    emptySlot.AddToClassList("inv-secure-empty-slot");
                    var lbl = new Label(string.Format(CultureInfo.InvariantCulture, "FREIER SLOT {0} / {1}", slotIdx + 1, maxEntries));
                    lbl.AddToClassList("inv-secure-empty-label");
                    emptySlot.Add(lbl);
                    listContainer.Add(emptySlot);
                }
            }
        }

        private static void AddModBadgesToRow(VisualElement container, WeaponAttachmentFlags mods, string namePrefix)
        {
            WeaponAttachmentFlags[] orderedFlags =
            {
                (mods & WeaponAttachmentFlags.Suppressor) != 0 ? WeaponAttachmentFlags.Suppressor :
                    ((mods & WeaponAttachmentFlags.MuzzleBrake) != 0 ? WeaponAttachmentFlags.MuzzleBrake : WeaponAttachmentFlags.None),
                (mods & WeaponAttachmentFlags.Scope6x) != 0 ? WeaponAttachmentFlags.Scope6x :
                    ((mods & WeaponAttachmentFlags.Scope3x) != 0 ? WeaponAttachmentFlags.Scope3x :
                    ((mods & WeaponAttachmentFlags.Optic) != 0 ? WeaponAttachmentFlags.Optic : WeaponAttachmentFlags.None)),
                (mods & WeaponAttachmentFlags.ExtendedMagazine) != 0 ? WeaponAttachmentFlags.ExtendedMagazine :
                    ((mods & WeaponAttachmentFlags.QuickMag) != 0 ? WeaponAttachmentFlags.QuickMag : WeaponAttachmentFlags.None),
                (mods & WeaponAttachmentFlags.TacticalLight) != 0 ? WeaponAttachmentFlags.TacticalLight :
                    ((mods & WeaponAttachmentFlags.LaserSight) != 0 ? WeaponAttachmentFlags.LaserSight : WeaponAttachmentFlags.None),
                (mods & WeaponAttachmentFlags.VerticalGrip) != 0 ? WeaponAttachmentFlags.VerticalGrip :
                    ((mods & WeaponAttachmentFlags.Bipod) != 0 ? WeaponAttachmentFlags.Bipod : WeaponAttachmentFlags.None),
                (mods & WeaponAttachmentFlags.TacticalStock) != 0 ? WeaponAttachmentFlags.TacticalStock : WeaponAttachmentFlags.None
            };

            for (int i = 0; i < orderedFlags.Length; i++)
            {
                WeaponAttachmentFlags flag = orderedFlags[i];
                if (flag == WeaponAttachmentFlags.None)
                {
                    continue;
                }

                string tag = WeaponUiFormatter.GetAttachmentBadgeTag(flag);
                if (string.IsNullOrEmpty(tag))
                {
                    continue;
                }

                var badge = new Label(tag);
                badge.name = namePrefix + flag;
                badge.AddToClassList("inv-mod-badge");
                if (flag == WeaponAttachmentFlags.Suppressor)
                {
                    badge.AddToClassList("inv-mod-badge-stealth");
                }
                badge.pickingMode = PickingMode.Ignore;
                container.Add(badge);
            }
        }

        private void RenderHeaderWeightAndUse(ActiveRaidLoadout raid, ItemsAndLoadoutsConfig cfg, WeaponCatalogConfig wCat)
        {
            if (_weightPill != null)
            {
                float weightKg = ComputeDisplayedWeightKg(raid, cfg, wCat);
                EncumbranceLevel level = ResolveWeightLevel(weightKg);
                string tier = level switch
                {
                    EncumbranceLevel.Overweight => "ÜBERLADEN",
                    EncumbranceLevel.Heavy => "SCHWER",
                    _ => "NORMAL"
                };

                _weightPill.text = string.Format(CultureInfo.InvariantCulture, "{0:0.0} kg · {1}", weightKg, tier);
                _weightPill.RemoveFromClassList("inv-pill-normal");
                _weightPill.RemoveFromClassList("inv-pill-heavy");
                _weightPill.RemoveFromClassList("inv-pill-overweight");
                _weightPill.AddToClassList(level switch
                {
                    EncumbranceLevel.Overweight => "inv-pill-overweight",
                    EncumbranceLevel.Heavy => "inv-pill-heavy",
                    _ => "inv-pill-normal"
                });
            }

            if (_usePill != null)
            {
                bool usingItem = _hasClientVitalsOverride
                    ? _clientIsUsingItem
                    : (_survival != null && _survival.IsUsingItem);
                SetVisible(_usePill, usingItem);
                if (usingItem)
                {
                    string usingId = _hasClientVitalsOverride ? _clientUsingItemId : _survival.UsingItemId;
                    float remSec = _hasClientVitalsOverride ? _clientUseRemainingSeconds : _survival.UseRemainingSeconds;
                    string name = cfg.GetDisplayName(usingId);
                    _usePill.text = string.Format(CultureInfo.InvariantCulture, "ANWENDUNG: {0} ({1:0.0}s)", name, remSec);
                }
            }
        }

        private void RenderCarryWeightBar(ActiveRaidLoadout raid, ItemsAndLoadoutsConfig cfg, WeaponCatalogConfig wCat)
        {
            float weightKg = ComputeDisplayedWeightKg(raid, cfg, wCat);
            float comfortKg = _survival != null ? _survival.EffectiveComfortableWeightKg : 12.0f;
            float heavyKg = _survival != null ? _survival.EffectiveHeavyWeightKg : 20.0f;
            float overweightKg = _survival != null ? _survival.EffectiveOverweightMaxKg : 30.0f;
            float bonusKg = _survival != null && _survival.ProgressionModifiers != null
                ? _survival.ProgressionModifiers.CarryWeightBonusKg
                : 0f;
            float safeMaxKg = Math.Max(0.1f, overweightKg);

            EncumbranceLevel level = ResolveWeightLevel(weightKg);
            float moveMul = 1.0f;
            float sprintMul = 1.0f;
            if (_survival != null)
            {
                _survival.ComputeWeightModifiers(weightKg, out sprintMul, out moveMul);
            }

            if (_weightBarLabel != null)
            {
                string tier = level switch
                {
                    EncumbranceLevel.Overweight => "ÜBERLADEN",
                    EncumbranceLevel.Heavy => "SCHWER",
                    _ => "LEICHT"
                };
                _weightBarLabel.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:0.0} / {1:0.0} kg · {2}",
                    weightKg,
                    overweightKg,
                    tier);
                ApplySeverityClass(_weightBarLabel, (int)level);
            }

            if (_weightBarFill != null)
            {
                float fillPct = Mathf.Clamp01(weightKg / safeMaxKg) * 100f;
                _weightBarFill.style.width = new Length(fillPct, LengthUnit.Percent);
                _weightBarFill.RemoveFromClassList("inv-weight-fill-light");
                _weightBarFill.RemoveFromClassList("inv-weight-fill-heavy");
                _weightBarFill.RemoveFromClassList("inv-weight-fill-overweight");
                _weightBarFill.AddToClassList(level switch
                {
                    EncumbranceLevel.Overweight => "inv-weight-fill-overweight",
                    EncumbranceLevel.Heavy => "inv-weight-fill-heavy",
                    _ => "inv-weight-fill-light"
                });
            }

            if (_weightTickComfort != null)
            {
                _weightTickComfort.style.left = new Length(Mathf.Clamp01(comfortKg / safeMaxKg) * 100f, LengthUnit.Percent);
            }

            if (_weightTickHeavy != null)
            {
                _weightTickHeavy.style.left = new Length(Mathf.Clamp01(heavyKg / safeMaxKg) * 100f, LengthUnit.Percent);
            }

            if (_weightBarEffects != null)
            {
                int tempoPct = Mathf.RoundToInt(moveMul * 100f);
                int sprintPct = Mathf.RoundToInt(sprintMul * 100f);
                string bonusSuffix = bonusKg > 0.05f
                    ? string.Format(CultureInfo.InvariantCulture, " (+{0:0.0} kg Skill)", bonusKg)
                    : string.Empty;
                _weightBarEffects.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Tempo {0}% · Sprint-Beinausdauer {1}% (Arm-Ausdauer unberührt) · Schwellen {2:0}/{3:0}/{4:0} kg{5}",
                    tempoPct,
                    sprintPct,
                    comfortKg,
                    heavyKg,
                    overweightKg,
                    bonusSuffix);
            }
        }

        private float ComputeDisplayedWeightKg(ActiveRaidLoadout raid, ItemsAndLoadoutsConfig cfg, WeaponCatalogConfig wCat)
        {
            if (raid != null)
            {
                return raid.ComputeTotalCarriedWeightKg(cfg, wCat);
            }

            return _survival != null ? _survival.CurrentCarryWeightKg : 0f;
        }

        private EncumbranceLevel ResolveWeightLevel(float weightKg)
        {
            if (_survival != null)
            {
                if (weightKg >= _survival.EffectiveOverweightMaxKg) return EncumbranceLevel.Overweight;
                if (weightKg >= _survival.EffectiveHeavyWeightKg) return EncumbranceLevel.Heavy;
                return EncumbranceLevel.Light;
            }

            if (weightKg >= 30f) return EncumbranceLevel.Overweight;
            if (weightKg >= 20f) return EncumbranceLevel.Heavy;
            return EncumbranceLevel.Light;
        }

        private void RenderSurvivalStats()
        {
            int hp = _combat != null ? _combat.CurrentHp : 100;
            int effMax = _combat != null ? _combat.EffectiveMaxHp : 100;
            int baseMax = _combat != null ? _combat.MaxHp : 100;
            int capLoss = Math.Max(0, baseMax - effMax);

            if (_statHp != null)
            {
                _statHp.text = capLoss > 0
                    ? string.Format(CultureInfo.InvariantCulture, "{0} / {1} (-{2} Deckel)", hp, effMax, capLoss)
                    : string.Format(CultureInfo.InvariantCulture, "{0} / {1}", hp, effMax);
                ApplySeverityClass(_statHp, capLoss >= 25 || hp <= 35 ? 2 : (capLoss > 0 ? 1 : 0));
            }

            if (_barHpFill != null)
            {
                float hpPct = baseMax > 0 ? Mathf.Clamp01((float)hp / baseMax) : 0f;
                _barHpFill.style.width = new Length(hpPct * 100f, LengthUnit.Percent);
                if (hpPct <= 0.35f) _barHpFill.AddToClassList("inv-bar-hp-low");
                else _barHpFill.RemoveFromClassList("inv-bar-hp-low");
            }

            if (_barHpCapLock != null)
            {
                float lockPct = baseMax > 0 ? Mathf.Clamp01((float)capLoss / baseMax) : 0f;
                bool showLock = lockPct > 0.005f;
                SetVisible(_barHpCapLock, showLock);
                if (showLock)
                {
                    _barHpCapLock.style.width = new Length(lockPct * 100f, LengthUnit.Percent);
                }
            }

            float hunger = _hasClientVitalsOverride ? _clientHungerPct : (_survival != null ? _survival.HungerPercent : 100f);
            int hungerSev = _hasClientVitalsOverride
                ? (hunger <= 20f ? 2 : (hunger <= 45f ? 1 : 0))
                : (_survival != null ? (int)_survival.HungerLevel : 0);
            if (_statHunger != null)
            {
                _statHunger.text = string.Format(CultureInfo.InvariantCulture, "{0:0}%", hunger);
                ApplySeverityClass(_statHunger, hungerSev);
            }
            UpdateMiniBar(_barHungerFill, hunger, hungerSev);

            float thirst = _hasClientVitalsOverride ? _clientThirstPct : (_survival != null ? _survival.ThirstPercent : 100f);
            int thirstSev = _hasClientVitalsOverride
                ? (thirst <= 20f ? 2 : (thirst <= 45f ? 1 : 0))
                : (_survival != null ? (int)_survival.ThirstLevel : 0);
            if (_statThirst != null)
            {
                _statThirst.text = string.Format(CultureInfo.InvariantCulture, "{0:0}%", thirst);
                ApplySeverityClass(_statThirst, thirstSev);
            }
            UpdateMiniBar(_barThirstFill, thirst, thirstSev);

            if (_statBleed != null)
            {
                int stacks = _hasClientVitalsOverride ? _clientBleedStacks : (_survival != null ? _survival.BleedStacks : 0);
                _statBleed.text = stacks >= 2 ? "SCHWERE BLUTUNG" : (stacks == 1 ? "AKTIV ([B] VERBAND)" : "KEINE");
                ApplySeverityClass(_statBleed, stacks > 0 ? 2 : 0);
            }

            if (_statInfection != null)
            {
                bool inf = _hasClientVitalsOverride ? _clientIsInfected : (_infection != null && _infection.IsInfected);
                if (!inf)
                {
                    _statInfection.text = "SAUBER";
                    ApplySeverityClass(_statInfection, 0);
                }
                else
                {
                    double remSec = _hasClientVitalsOverride ? _clientInfectionSeconds : _infection.RemainingSeconds;
                    int mins = (int)(remSec / 60.0);
                    int secs = (int)(remSec % 60.0);
                    _statInfection.text = string.Format(CultureInfo.InvariantCulture, "AKTIV ({0:00}:{1:00})", mins, secs);
                    bool critical = _hasClientVitalsOverride
                        ? (remSec > 0.0 && remSec < 60.0)
                        : (_infection.Stage == InfectionStage.InfectedCritical);
                    ApplySeverityClass(_statInfection, critical ? 2 : 1);
                }
            }

            if (_statEncumbrance != null)
            {
                EncumbranceLevel level = _survival != null ? _survival.WeightLevel : EncumbranceLevel.Light;
                float sprintMul = _survival != null ? _survival.CurrentSprintStaminaMultiplier : 1.0f;
                int extraStamPct = Mathf.Max(0, Mathf.RoundToInt((sprintMul - 1.0f) * 100f));

                string labelText;
                if (level == EncumbranceLevel.Overweight)
                {
                    labelText = extraStamPct > 0
                        ? string.Format(CultureInfo.InvariantCulture, "Überladen · +{0} % Ausdauer", extraStamPct)
                        : "Überladen · Stark gebremst";
                }
                else if (level == EncumbranceLevel.Heavy)
                {
                    labelText = extraStamPct > 0
                        ? string.Format(CultureInfo.InvariantCulture, "Schwer · +{0} % Ausdauerverbrauch", extraStamPct)
                        : "Schwer · Gedrosseltes Tempo";
                }
                else
                {
                    labelText = extraStamPct > 0
                        ? string.Format(CultureInfo.InvariantCulture, "Normal · +{0} % Ausdauer", extraStamPct)
                        : "Normal · Volles Tempo";
                }

                _statEncumbrance.text = labelText;
                ApplySeverityClass(_statEncumbrance, (int)level);
            }
        }

        private static void UpdateMiniBar(VisualElement fill, float percent, int severity)
        {
            if (fill == null)
            {
                return;
            }

            fill.style.width = new Length(Mathf.Clamp(percent, 0f, 100f), LengthUnit.Percent);
            fill.RemoveFromClassList("inv-bar-warn");
            fill.RemoveFromClassList("inv-bar-crit");
            if (severity >= 2) fill.AddToClassList("inv-bar-crit");
            else if (severity == 1) fill.AddToClassList("inv-bar-warn");
        }

        private void RenderInspector(ActiveRaidLoadout raid, ItemsAndLoadoutsConfig cfg, WeaponCatalogConfig wCat)
        {
            HideModdingSection();

            if (_selectionKind == SelectionKind.EquippedFirearm && raid != null && !string.IsNullOrWhiteSpace(raid.GetWeaponIdInSlot(1)))
            {
                if (raid.IsSlotFirearm(1)) RenderEquippedFirearmInspector(raid, cfg, wCat, slotIndex: 1);
                else RenderEquippedMeleeInspector(raid, cfg, wCat, slotIndex: 1);
                return;
            }

            if (_selectionKind == SelectionKind.EquippedMelee && raid != null && !string.IsNullOrWhiteSpace(raid.GetWeaponIdInSlot(0)))
            {
                if (raid.IsSlotFirearm(0)) RenderEquippedFirearmInspector(raid, cfg, wCat, slotIndex: 0);
                else RenderEquippedMeleeInspector(raid, cfg, wCat, slotIndex: 0);
                return;
            }

            GridItemPlacement sel = GetSelectedPlacement();
            bool hasSelection = sel != null && cfg.TryGetItem(sel.ItemId, out _);

            if (!hasSelection)
            {
                if (_inspectIcon != null) _inspectIcon.style.backgroundImage = StyleKeyword.None;
                if (_inspectName != null) _inspectName.text = "Kein Gegenstand gewählt";
                if (_inspectCategory != null) _inspectCategory.text = "Wähle ein Item oder einen Waffen-Slot";
                if (_inspectQtyCaption != null) _inspectQtyCaption.text = "MENGE";
                if (_inspectQty != null) _inspectQty.text = "—";
                if (_inspectWeight != null) _inspectWeight.text = "—";
                if (_inspectValue != null) _inspectValue.text = "—";
                if (_inspectDescription != null) _inspectDescription.text = "Klicke auf einen Gegenstand in der Liste oder oben auf eine ausgerüstete Waffe, um Details anzuzeigen oder Mods direkt im Raid zu montieren.";
                _inspectEffect?.RemoveFromClassList("inv-inspect-effect-raid-only");
                SetVisible(_inspectEffect, false);

                if (_btnUse != null) { _btnUse.SetEnabled(false); _btnUse.text = "BENUTZEN"; _btnUse.RemoveFromClassList("inv-action-equip"); }
                if (_btnTransfer != null) { _btnTransfer.SetEnabled(false); _btnTransfer.text = "→ SECURE"; }
                if (_btnSplit != null) { _btnSplit.SetEnabled(false); _btnSplit.text = "HALBIEREN"; }
                if (_btnDrop != null) _btnDrop.SetEnabled(false);
                return;
            }

            cfg.TryGetItem(sel.ItemId, out ItemDefinition selectedDef);
            if (_inspectIcon != null)
            {
                Texture2D tex = ResolveIcon(selectedDef.Id, selectedDef.Category);
                _inspectIcon.style.backgroundImage = tex != null ? new StyleBackground(tex) : StyleKeyword.None;
            }

            if (_inspectName != null)
            {
                _inspectName.text = sel.Quantity > 1
                    ? string.Format(CultureInfo.InvariantCulture, "{0} (x{1})", selectedDef.DisplayName, sel.Quantity)
                    : selectedDef.DisplayName;
            }

            if (_inspectCategory != null)
            {
                string where = SelectedInSecureContainer ? "SECURE CONTAINER" : "RUCKSACK";
                _inspectCategory.text = string.Format(CultureInfo.InvariantCulture, "{0} · {1}", GetCategoryLabelDe(selectedDef.Category), where);
            }

            if (_inspectQtyCaption != null) _inspectQtyCaption.text = "MENGE";
            if (_inspectQty != null)
            {
                int maxStack = Math.Max(1, selectedDef.MaxStack);
                _inspectQty.text = string.Format(CultureInfo.InvariantCulture, "{0} / {1}", sel.Quantity, maxStack);
            }

            if (_inspectWeight != null)
            {
                float modKg = (selectedDef.Category == ItemCategory.Firearm && sel.Attachments != WeaponAttachmentFlags.None)
                    ? wCat.GetAttachmentWeightKg(sel.Attachments, cfg)
                    : 0f;
                float totalKg = (selectedDef.WeightKg * sel.Quantity) + modKg;
                _inspectWeight.text = sel.Quantity > 1
                    ? string.Format(CultureInfo.InvariantCulture, "{0:0.00} kg ({1:0.00})", totalKg, selectedDef.WeightKg)
                    : string.Format(CultureInfo.InvariantCulture, "{0:0.00} kg", totalKg);
            }

            if (_inspectValue != null)
            {
                _inspectValue.text = string.Format(CultureInfo.InvariantCulture, "{0} CR", selectedDef.ValueCredits * sel.Quantity);
            }

            if (_inspectDescription != null)
            {
                _inspectDescription.text = string.IsNullOrWhiteSpace(selectedDef.Description)
                    ? "Bergungsgut aus der Quarantänezone."
                    : selectedDef.Description;
            }

            string effectSummary = BuildEffectSummary(selectedDef);
            if (sel.Attachments != WeaponAttachmentFlags.None)
            {
                string modsLine = "Mods: " + WeaponUiFormatter.FormatAttachmentBadgesSummary(sel.Attachments);
                effectSummary = string.IsNullOrEmpty(effectSummary)
                    ? modsLine
                    : modsLine + " · " + effectSummary;
            }

            if (selectedDef.IsRaidOnlyItem)
            {
                const string raidOnlyNotice = "NUR IN-RAID · Verfällt bei Raid-Ende (kein Secure Container)";
                effectSummary = string.IsNullOrEmpty(effectSummary)
                    ? raidOnlyNotice
                    : effectSummary + " · " + raidOnlyNotice;
            }

            bool hasEffect = !string.IsNullOrEmpty(effectSummary);
            SetVisible(_inspectEffect, hasEffect);
            if (_inspectEffect != null)
            {
                _inspectEffect.EnableInClassList("inv-inspect-effect-raid-only", selectedDef.IsRaidOnlyItem);
                if (hasEffect)
                {
                    _inspectEffect.text = effectSummary;
                }
            }

            if (selectedDef.Category == ItemCategory.Firearm && raid != null)
            {
                RaidModWeaponTarget modTarget = SelectedInSecureContainer
                    ? RaidModWeaponTarget.SecureItem
                    : RaidModWeaponTarget.BackpackItem;
                RenderFirearmModdingPanel(raid, cfg, wCat, modTarget, sel.InstanceId, selectedDef.Id, sel.Attachments);
            }
            else if (selectedDef.Category == ItemCategory.WeaponAttachment && raid != null)
            {
                RenderModItemQuickAttachPanel(raid, cfg, wCat, sel);
            }

            bool locked = IsInteractionLocked();
            if (_btnUse != null)
            {
                _btnUse.RemoveFromClassList("inv-action-equip");
                bool isWeapon = selectedDef.Category == ItemCategory.MeleeWeapon || selectedDef.Category == ItemCategory.Firearm;
                if (isWeapon)
                {
                    _btnUse.SetEnabled(!locked);
                    if (raid != null && !raid.HasSlot1Weapon)
                    {
                        _btnUse.text = "AUSRÜSTEN (SLOT 1)";
                    }
                    else if (raid != null && !raid.HasSlot2Weapon)
                    {
                        _btnUse.text = "AUSRÜSTEN (SLOT 2)";
                    }
                    else
                    {
                        _btnUse.text = "AUSRÜSTEN / TAUSCHEN";
                    }
                    _btnUse.AddToClassList("inv-action-equip");
                }
                else
                {
                    bool canUse = selectedDef.IsUsableInRaid && !locked;
                    _btnUse.SetEnabled(canUse);
                    _btnUse.text = selectedDef.IsUsableInRaid
                        ? string.Format(CultureInfo.InvariantCulture, "BENUTZEN ({0:0.0}s)", selectedDef.UseDurationSeconds)
                        : "NICHT BENUTZBAR";
                }
            }

            if (_btnTransfer != null)
            {
                bool blockedRaidOnly = !SelectedInSecureContainer && selectedDef.IsRaidOnlyItem;
                bool secureFull = false;
                if (!SelectedInSecureContainer && !blockedRaidOnly && raid != null)
                {
                    secureFull = !raid.SecureGrid.CanAutoAdd(sel.ItemId, sel.Quantity, cfg, sel.Attachments);
                }

                _btnTransfer.SetEnabled(!locked && !blockedRaidOnly && !secureFull);
                if (SelectedInSecureContainer)
                {
                    _btnTransfer.text = "→ RUCKSACK";
                }
                else if (blockedRaidOnly)
                {
                    _btnTransfer.text = "NUR IN-RAID";
                }
                else if (secureFull)
                {
                    _btnTransfer.text = "SECURE VOLL (3/3)";
                }
                else
                {
                    _btnTransfer.text = "→ SECURE";
                }
            }

            if (_btnSplit != null)
            {
                bool canSplit = !locked && sel.Quantity >= 2;
                _btnSplit.SetEnabled(canSplit);
                if (sel.Quantity >= 2)
                {
                    int splitQty = Math.Max(1, sel.Quantity / 2);
                    int remainQty = sel.Quantity - splitQty;
                    _btnSplit.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "HALBIEREN ({0} → {1} + {2})",
                        sel.Quantity,
                        remainQty,
                        splitQty);
                }
                else
                {
                    _btnSplit.text = "HALBIEREN";
                }
            }

            if (_btnDrop != null) _btnDrop.SetEnabled(!locked);
        }

        private void RenderEquippedFirearmInspector(ActiveRaidLoadout raid, ItemsAndLoadoutsConfig cfg, WeaponCatalogConfig wCat, int slotIndex = 1)
        {
            string weaponId = raid.GetWeaponIdInSlot(slotIndex);
            string ammoId = raid.GetAmmoItemIdInSlot(slotIndex);
            WeaponAttachmentFlags atts = raid.GetAttachmentsInSlot(slotIndex);
            int slotNum = slotIndex + 1;
            cfg.TryGetItem(weaponId, out ItemDefinition def);
            if (_inspectIcon != null)
            {
                Texture2D tex = ResolveIcon(weaponId, ItemCategory.Firearm);
                _inspectIcon.style.backgroundImage = tex != null ? new StyleBackground(tex) : StyleKeyword.None;
            }

            if (_inspectName != null)
            {
                _inspectName.text = def != null ? def.DisplayName : WeaponUiFormatter.GetWeaponDisplayName(weaponId, cfg);
            }

            if (_inspectCategory != null)
            {
                _inspectCategory.text = string.Format(CultureInfo.InvariantCulture, "SCHUSSWAFFE · SLOT [{0}]", slotNum);
            }

            if (_inspectQtyCaption != null) _inspectQtyCaption.text = "KALIBER";
            if (_inspectQty != null) _inspectQty.text = WeaponUiFormatter.GetCaliberLabel(ammoId);

            if (_inspectWeight != null)
            {
                float totalKg = (def != null ? def.WeightKg : 0f) + wCat.GetAttachmentWeightKg(atts, cfg);
                _inspectWeight.text = string.Format(CultureInfo.InvariantCulture, "{0:0.00} kg", totalKg);
            }

            if (_inspectValue != null)
            {
                _inspectValue.text = def != null
                    ? string.Format(CultureInfo.InvariantCulture, "{0} CR", def.ValueCredits)
                    : "—";
            }

            if (_inspectDescription != null)
            {
                _inspectDescription.text = def != null && !string.IsNullOrWhiteSpace(def.Description)
                    ? def.Description
                    : string.Format(CultureInfo.InvariantCulture, "Aktive Schusswaffe im Feld-Slot [{0}]. Mods können hier live montiert oder abgelegt werden.", slotNum);
            }

            string modsLine = "Mods: " + WeaponUiFormatter.FormatAttachmentBadgesSummary(atts);
            if (_inspectEffect != null)
            {
                _inspectEffect.RemoveFromClassList("inv-inspect-effect-raid-only");
                _inspectEffect.text = modsLine;
            }
            SetVisible(_inspectEffect, true);

            RaidModWeaponTarget slotModTarget = slotIndex == 0
                ? RaidModWeaponTarget.EquippedSlot1
                : RaidModWeaponTarget.EquippedSlot2;
            RenderFirearmModdingPanel(raid, cfg, wCat, slotModTarget, string.Empty, weaponId, atts);

            bool gunLocked = IsInteractionLocked();
            if (_btnUse != null) { _btnUse.SetEnabled(false); _btnUse.text = "AKTIV AUSGERÜSTET"; _btnUse.RemoveFromClassList("inv-action-equip"); }
            if (_btnTransfer != null) { _btnTransfer.SetEnabled(!gunLocked); _btnTransfer.text = "IN RUCKSACK LEGEN"; }
            if (_btnSplit != null) { _btnSplit.SetEnabled(false); _btnSplit.text = "HALBIEREN"; }
            if (_btnDrop != null) { _btnDrop.SetEnabled(!gunLocked); _btnDrop.text = "ABLEGEN / DROPPEN"; }
        }

        private void RenderEquippedMeleeInspector(ActiveRaidLoadout raid, ItemsAndLoadoutsConfig cfg, WeaponCatalogConfig wCat, int slotIndex = 0)
        {
            string weaponId = raid.GetWeaponIdInSlot(slotIndex);
            int slotNum = slotIndex + 1;
            cfg.TryGetItem(weaponId, out ItemDefinition def);
            if (_inspectIcon != null)
            {
                Texture2D tex = ResolveIcon(weaponId, ItemCategory.MeleeWeapon);
                _inspectIcon.style.backgroundImage = tex != null ? new StyleBackground(tex) : StyleKeyword.None;
            }

            if (_inspectName != null)
            {
                _inspectName.text = def != null ? def.DisplayName : WeaponUiFormatter.GetWeaponDisplayName(weaponId, cfg);
            }

            if (_inspectCategory != null)
            {
                _inspectCategory.text = string.Format(CultureInfo.InvariantCulture, "NAHKAMPFWAFFE · SLOT [{0}]", slotNum);
            }

            if (_inspectQtyCaption != null) _inspectQtyCaption.text = "SLOT";
            if (_inspectQty != null) _inspectQty.text = string.Format(CultureInfo.InvariantCulture, "[{0}] AKTIV", slotNum);

            if (_inspectWeight != null)
            {
                _inspectWeight.text = def != null
                    ? string.Format(CultureInfo.InvariantCulture, "{0:0.00} kg", def.WeightKg)
                    : "—";
            }

            if (_inspectValue != null)
            {
                _inspectValue.text = def != null
                    ? string.Format(CultureInfo.InvariantCulture, "{0} CR", def.ValueCredits)
                    : "—";
            }

            if (_inspectDescription != null)
            {
                _inspectDescription.text = def != null && !string.IsNullOrWhiteSpace(def.Description)
                    ? def.Description
                    : string.Format(CultureInfo.InvariantCulture, "Aktive Nahkampfwaffe im Feld-Slot [{0}]. Ziehe sie in den Rucksack, in den anderen Slot oder klicke auf \"IN RUCKSACK LEGEN\".", slotNum);
            }

            WeaponStatsSnapshot meleeStats = wCat.BuildWeaponStatsSnapshot(weaponId, WeaponAttachmentFlags.None);
            string summary = WeaponUiFormatter.FormatMeleeProfileSummaryDe(meleeStats);
            if (_inspectEffect != null)
            {
                _inspectEffect.RemoveFromClassList("inv-inspect-effect-raid-only");
                _inspectEffect.text = summary;
            }
            SetVisible(_inspectEffect, !string.IsNullOrEmpty(summary));

            bool meleeLocked = IsInteractionLocked();
            if (_btnUse != null) { _btnUse.SetEnabled(false); _btnUse.text = "AKTIV AUSGERÜSTET"; _btnUse.RemoveFromClassList("inv-action-equip"); }
            if (_btnTransfer != null) { _btnTransfer.SetEnabled(!meleeLocked); _btnTransfer.text = "IN RUCKSACK LEGEN"; }
            if (_btnSplit != null) { _btnSplit.SetEnabled(false); _btnSplit.text = "HALBIEREN"; }
            if (_btnDrop != null) { _btnDrop.SetEnabled(!meleeLocked); _btnDrop.text = "ABLEGEN / DROPPEN"; }
        }

        private void HideModdingSection()
        {
            SetVisible(_moddingSection, false);
            SetVisible(_weaponStatsBox, false);
            SetVisible(_modLockNotice, false);
            SetVisible(_btnQuickAttachMod, false);
            SetVisible(_compatibleWeaponsBox, false);
            _modSlotsList?.Clear();
            _compatibleWeaponsBox?.Clear();
            if (_btnQuickAttachMod != null)
            {
                _btnQuickAttachMod.clicked -= HandleQuickAttachActiveMod;
            }
        }

        private string _quickAttachModItemId = string.Empty;
        private string _quickAttachModInstanceId = string.Empty;
        private bool _quickAttachModFromSecure;
        private int _quickAttachTargetSlot = -1;

        private void HandleQuickAttachActiveMod()
        {
            if (string.IsNullOrEmpty(_quickAttachModItemId) || IsInteractionLocked())
            {
                return;
            }

            RaidModWeaponTarget quickTarget = _quickAttachTargetSlot == 0
                ? RaidModWeaponTarget.EquippedSlot1
                : (_quickAttachTargetSlot == 1 ? RaidModWeaponTarget.EquippedSlot2 : RaidModWeaponTarget.EquippedFirearm);
            AttachModRequested?.Invoke(
                quickTarget,
                string.Empty,
                _quickAttachModItemId,
                _quickAttachModInstanceId,
                _quickAttachModFromSecure);
        }

        private static bool IsEquippedWeaponModTarget(RaidModWeaponTarget target) =>
            target == RaidModWeaponTarget.EquippedFirearm ||
            target == RaidModWeaponTarget.EquippedSlot1 ||
            target == RaidModWeaponTarget.EquippedSlot2;

        private void RenderFirearmModdingPanel(
            ActiveRaidLoadout raid,
            ItemsAndLoadoutsConfig cfg,
            WeaponCatalogConfig wCat,
            RaidModWeaponTarget target,
            string targetInstanceId,
            string weaponId,
            WeaponAttachmentFlags currentAttachments)
        {
            if (_moddingSection == null || !wCat.TryGetWeapon(weaponId, out WeaponDefinition weaponDef) ||
                weaponDef.Slot != ActiveWeaponSlot.Firearm)
            {
                return;
            }

            bool isEquippedTarget = IsEquippedWeaponModTarget(target);
            SetVisible(_moddingSection, true);
            SetVisible(_weaponStatsBox, true);
            SetVisible(_btnQuickAttachMod, false);
            SetVisible(_compatibleWeaponsBox, false);

            if (_moddingHeading != null)
            {
                _moddingHeading.text = isEquippedTarget
                    ? "WAFFEN-MODS · AKTIVE WAFFE"
                    : "WAFFEN-MODS · IM INVENTAR";
            }

            PlayerProgressionModifiers progMods = isEquippedTarget && _combat != null
                ? _combat.ProgressionModifiers
                : PlayerProgressionModifiers.Identity;
            WeaponStatsSnapshot stats = wCat.BuildWeaponStatsSnapshot(weaponId, currentAttachments, progMods);

            if (_wstatDmg != null)
            {
                _wstatDmg.text = stats.PelletCount > 1
                    ? string.Format(CultureInfo.InvariantCulture, "{0}×{1}", stats.Damage, stats.PelletCount)
                    : stats.Damage.ToString(CultureInfo.InvariantCulture);
            }

            if (_wstatMag != null)
            {
                _wstatMag.text = string.Format(CultureInfo.InvariantCulture, "{0} Schuss", stats.MagazineCapacity);
            }

            if (_wstatReload != null)
            {
                _wstatReload.text = string.Format(CultureInfo.InvariantCulture, "{0:0.0} s", stats.ReloadSeconds);
            }

            if (_wstatNoise != null)
            {
                _wstatNoise.text = string.Format(CultureInfo.InvariantCulture, "{0:0} m", stats.EffectiveNoiseRadius);
            }

            if (_wstatZoom != null)
            {
                _wstatZoom.text = WeaponUiFormatter.GetZoomLabelDe(stats);
            }

            bool isDeadOrDowned = _isDownedOrDead || (_combat != null && _combat.IsDead);
            bool blockedUsingItem = _hasClientVitalsOverride
                ? _clientIsUsingItem
                : (_survival != null && _survival.IsUsingItem);
            bool moddingBlocked = isDeadOrDowned || blockedUsingItem;

            if (_modLockNotice != null)
            {
                if (isDeadOrDowned)
                {
                    _modLockNotice.text = "Modding im verletzten oder toten Zustand nicht möglich.";
                    SetVisible(_modLockNotice, true);
                }
                else if (blockedUsingItem)
                {
                    _modLockNotice.text = "Modding ist während einer laufenden Anwendung gesperrt.";
                    SetVisible(_modLockNotice, true);
                }
                else
                {
                    SetVisible(_modLockNotice, false);
                }
            }

            if (_modSlotsList == null)
            {
                return;
            }

            _modSlotsList.Clear();
            WeaponModSlot[] slots =
            {
                WeaponModSlot.Muzzle,
                WeaponModSlot.Optic,
                WeaponModSlot.Magazine,
                WeaponModSlot.Rail,
                WeaponModSlot.Underbarrel,
                WeaponModSlot.Stock
            };

            for (int s = 0; s < slots.Length; s++)
            {
                WeaponModSlot slot = slots[s];
                List<WeaponAttachmentDefinition> slotMods = wCat.GetAttachmentsForSlot(slot);
                var supported = new List<WeaponAttachmentDefinition>(slotMods.Count);
                for (int i = 0; i < slotMods.Count; i++)
                {
                    if (weaponDef.SupportsAttachment(slotMods[i].Flag))
                    {
                        supported.Add(slotMods[i]);
                    }
                }

                if (supported.Count == 0)
                {
                    continue;
                }

                WeaponAttachmentFlags mountedFlag = wCat.GetMountedFlagInSlot(currentAttachments, slot);
                var card = new VisualElement();
                card.name = "inv-mod-slot-card-" + slot;
                card.AddToClassList("inv-mod-slot-card");

                var header = new VisualElement();
                header.AddToClassList("inv-mod-slot-header");

                var titleLbl = new Label(WeaponUiFormatter.GetSlotLabelDe(slot));
                titleLbl.AddToClassList("inv-mod-slot-title");
                header.Add(titleLbl);

                string badgeText = mountedFlag != WeaponAttachmentFlags.None
                    ? WeaponUiFormatter.GetAttachmentBadgeTag(mountedFlag)
                    : "LEER";
                var slotBadge = new Label(badgeText);
                slotBadge.AddToClassList("inv-mod-badge");
                if (mountedFlag == WeaponAttachmentFlags.Suppressor)
                {
                    slotBadge.AddToClassList("inv-mod-badge-stealth");
                }
                header.Add(slotBadge);
                card.Add(header);

                if (mountedFlag != WeaponAttachmentFlags.None &&
                    wCat.TryGetAttachmentByFlag(mountedFlag, out WeaponAttachmentDefinition mountedDef))
                {
                    var mountedRow = new VisualElement();
                    mountedRow.AddToClassList("inv-mod-slot-mounted-row");

                    var mountedName = new Label(mountedDef.DisplayName);
                    mountedName.AddToClassList("inv-mod-slot-mounted-name");
                    mountedRow.Add(mountedName);

                    WeaponAttachmentFlags capturedFlag = mountedFlag;
                    var detachBtn = new Button(() =>
                    {
                        DetachModRequested?.Invoke(target, targetInstanceId, capturedFlag);
                    });
                    detachBtn.name = "inv-mod-detach-" + slot;
                    detachBtn.text = "ABLEGEN";
                    detachBtn.AddToClassList("inv-mod-mini-btn");
                    detachBtn.AddToClassList("inv-mod-btn-detach");
                    detachBtn.SetEnabled(!moddingBlocked);
                    mountedRow.Add(detachBtn);
                    card.Add(mountedRow);
                }

                int availableOptions = 0;
                for (int i = 0; i < supported.Count; i++)
                {
                    WeaponAttachmentDefinition candidate = supported[i];
                    if (candidate.Flag == mountedFlag)
                    {
                        continue;
                    }

                    int bpCount = raid.BackpackGrid.GetCount(candidate.ItemId);
                    int secCount = raid.SecureGrid.GetCount(candidate.ItemId);
                    int totalCount = bpCount + secCount;
                    if (totalCount <= 0)
                    {
                        continue;
                    }

                    availableOptions++;
                    var optRow = new VisualElement();
                    optRow.AddToClassList("inv-mod-slot-option-row");

                    string srcLabel = bpCount > 0 ? "RUCKSACK" : "SECURE";
                    var optLbl = new Label(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} (x{1} · {2})",
                        candidate.DisplayName,
                        totalCount,
                        srcLabel));
                    optLbl.AddToClassList("inv-mod-slot-option-label");
                    optRow.Add(optLbl);

                    string capturedModItemId = candidate.ItemId;
                    var attachBtn = new Button(() =>
                    {
                        AttachModRequested?.Invoke(target, targetInstanceId, capturedModItemId, null, null);
                    });
                    attachBtn.name = "inv-mod-attach-" + slot + "-" + candidate.ItemId;
                    attachBtn.text = mountedFlag != WeaponAttachmentFlags.None ? "TAUSCHEN" : "MONTIEREN";
                    attachBtn.AddToClassList("inv-mod-mini-btn");
                    attachBtn.AddToClassList("inv-mod-btn-attach");
                    attachBtn.SetEnabled(!moddingBlocked);
                    optRow.Add(attachBtn);
                    card.Add(optRow);
                }

                if (mountedFlag == WeaponAttachmentFlags.None && availableOptions == 0)
                {
                    var emptyLbl = new Label("Leer · kein passender Mod im Inventar");
                    emptyLbl.AddToClassList("inv-mod-slot-empty-label");
                    card.Add(emptyLbl);
                }

                _modSlotsList.Add(card);
            }
        }

        private void RenderModItemQuickAttachPanel(
            ActiveRaidLoadout raid,
            ItemsAndLoadoutsConfig cfg,
            WeaponCatalogConfig wCat,
            GridItemPlacement modPlacement)
        {
            if (_moddingSection == null || !wCat.TryGetAttachmentByItemId(modPlacement.ItemId, out WeaponAttachmentDefinition attDef))
            {
                return;
            }

            SetVisible(_moddingSection, true);
            SetVisible(_weaponStatsBox, false);
            _modSlotsList?.Clear();

            if (_moddingHeading != null)
            {
                _moddingHeading.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "KOMPATIBLE WAFFEN · SLOT {0}",
                    WeaponUiFormatter.GetSlotLabelDe(attDef.ModSlot));
            }

            bool isDeadOrDowned = _isDownedOrDead || (_combat != null && _combat.IsDead);
            bool blockedUsingItem = _hasClientVitalsOverride
                ? _clientIsUsingItem
                : (_survival != null && _survival.IsUsingItem);
            bool quickModLocked = isDeadOrDowned || blockedUsingItem;

            bool activeGunCompatible = false;
            bool activeGunAlreadyHas = false;
            bool activeGunWillReplace = false;
            string activeGunName = string.Empty;
            int preferredSlot = -1;
            if (_combat != null && (_combat.ActiveSlotIndex == 0 || _combat.ActiveSlotIndex == 1) && raid.IsSlotFirearm(_combat.ActiveSlotIndex))
            {
                preferredSlot = _combat.ActiveSlotIndex;
            }
            else if (raid.IsSlotFirearm(1))
            {
                preferredSlot = 1;
            }
            else if (raid.IsSlotFirearm(0))
            {
                preferredSlot = 0;
            }

            _quickAttachTargetSlot = -1;
            if (preferredSlot >= 0)
            {
                string slotWid = raid.GetWeaponIdInSlot(preferredSlot);
                WeaponAttachmentFlags slotAtts = raid.GetAttachmentsInSlot(preferredSlot);
                if (wCat.TryGetWeapon(slotWid, out WeaponDefinition activeDef))
                {
                    activeGunName = activeDef.DisplayName;
                    activeGunCompatible = activeDef.SupportsAttachment(attDef.Flag);
                    activeGunAlreadyHas = (slotAtts & attDef.Flag) != 0;
                    WeaponAttachmentFlags mountedInSlot = wCat.GetMountedFlagInSlot(slotAtts, attDef.ModSlot);
                    activeGunWillReplace = mountedInSlot != WeaponAttachmentFlags.None && mountedInSlot != attDef.Flag;
                    if (activeGunCompatible)
                    {
                        _quickAttachTargetSlot = preferredSlot;
                    }
                }
            }

            if (!activeGunCompatible)
            {
                int otherSlot = preferredSlot == 0 ? 1 : 0;
                if (raid.IsSlotFirearm(otherSlot))
                {
                    string otherWid = raid.GetWeaponIdInSlot(otherSlot);
                    WeaponAttachmentFlags otherAtts = raid.GetAttachmentsInSlot(otherSlot);
                    if (wCat.TryGetWeapon(otherWid, out WeaponDefinition otherDef) && otherDef.SupportsAttachment(attDef.Flag))
                    {
                        activeGunName = otherDef.DisplayName;
                        activeGunCompatible = true;
                        activeGunAlreadyHas = (otherAtts & attDef.Flag) != 0;
                        WeaponAttachmentFlags mountedInOther = wCat.GetMountedFlagInSlot(otherAtts, attDef.ModSlot);
                        activeGunWillReplace = mountedInOther != WeaponAttachmentFlags.None && mountedInOther != attDef.Flag;
                        _quickAttachTargetSlot = otherSlot;
                    }
                }
            }

            _quickAttachModItemId = modPlacement.ItemId;
            _quickAttachModInstanceId = modPlacement.InstanceId;
            _quickAttachModFromSecure = SelectedInSecureContainer;

            if (_btnQuickAttachMod != null)
            {
                _btnQuickAttachMod.clicked -= HandleQuickAttachActiveMod;
                _btnQuickAttachMod.clicked += HandleQuickAttachActiveMod;

                if (activeGunCompatible)
                {
                    bool canQuickAttach = !isDeadOrDowned && !blockedUsingItem && !activeGunAlreadyHas;
                    _btnQuickAttachMod.SetEnabled(canQuickAttach);
                    if (activeGunAlreadyHas)
                    {
                        _btnQuickAttachMod.text = "BEREITS AN AKTIVER WAFFE MONTIERT";
                    }
                    else if (activeGunWillReplace)
                    {
                        _btnQuickAttachMod.text = string.Format(CultureInfo.InvariantCulture, "AN {0} ERSETZEN", activeGunName.ToUpperInvariant());
                    }
                    else
                    {
                        _btnQuickAttachMod.text = "AN AKTIVER WAFFE MONTIEREN";
                    }
                    SetVisible(_btnQuickAttachMod, true);
                }
                else
                {
                    SetVisible(_btnQuickAttachMod, false);
                }
            }

            if (_modLockNotice != null)
            {
                if (isDeadOrDowned)
                {
                    _modLockNotice.text = "Modding im verletzten oder toten Zustand nicht möglich.";
                    SetVisible(_modLockNotice, true);
                }
                else if (blockedUsingItem && activeGunCompatible)
                {
                    _modLockNotice.text = "Aktive Waffe kann während einer laufenden Anwendung nicht modifiziert werden.";
                    SetVisible(_modLockNotice, true);
                }
                else
                {
                    SetVisible(_modLockNotice, false);
                }
            }

            if (_compatibleWeaponsBox == null)
            {
                return;
            }

            _compatibleWeaponsBox.Clear();
            SetVisible(_compatibleWeaponsBox, true);

            int compatibleCount = activeGunCompatible ? 1 : 0;
            AddCompatibleWeaponRowsFromList(raid.BackpackGrid, false, wCat, cfg, attDef, modPlacement, quickModLocked, ref compatibleCount);
            AddCompatibleWeaponRowsFromList(raid.SecureGrid, true, wCat, cfg, attDef, modPlacement, quickModLocked, ref compatibleCount);

            if (compatibleCount == 0)
            {
                var noneLbl = new Label("Keine kompatible Schusswaffe ausgerüstet oder im Inventar.");
                noneLbl.AddToClassList("inv-mod-slot-empty-label");
                _compatibleWeaponsBox.Add(noneLbl);
            }
        }

        private void AddCompatibleWeaponRowsFromList(
            InventoryGrid grid,
            bool inSecure,
            WeaponCatalogConfig wCat,
            ItemsAndLoadoutsConfig cfg,
            WeaponAttachmentDefinition attDef,
            GridItemPlacement modPlacement,
            bool isDeadOrDowned,
            ref int compatibleCount)
        {
            if (grid == null || _compatibleWeaponsBox == null)
            {
                return;
            }

            RaidModWeaponTarget target = inSecure ? RaidModWeaponTarget.SecureItem : RaidModWeaponTarget.BackpackItem;
            string where = inSecure ? "SECURE" : "RUCKSACK";

            for (int i = 0; i < grid.Placements.Count; i++)
            {
                GridItemPlacement p = grid.Placements[i];
                if (!cfg.TryGetItem(p.ItemId, out ItemDefinition def) || def.Category != ItemCategory.Firearm)
                {
                    continue;
                }

                if (!wCat.TryGetWeapon(p.ItemId, out WeaponDefinition wDef) || !wDef.SupportsAttachment(attDef.Flag))
                {
                    continue;
                }

                compatibleCount++;
                bool alreadyHas = (p.Attachments & attDef.Flag) != 0;
                WeaponAttachmentFlags existingInSlot = wCat.GetMountedFlagInSlot(p.Attachments, attDef.ModSlot);

                var card = new VisualElement();
                card.AddToClassList("inv-mod-slot-card");

                var row = new VisualElement();
                row.AddToClassList("inv-mod-slot-mounted-row");

                var lbl = new Label(string.Format(CultureInfo.InvariantCulture, "{0} · {1}", wDef.DisplayName, where));
                lbl.AddToClassList("inv-mod-slot-option-label");
                row.Add(lbl);

                string capturedTargetId = p.InstanceId;
                string capturedModItemId = modPlacement.ItemId;
                string capturedModInstId = modPlacement.InstanceId;
                bool capturedModFromSec = SelectedInSecureContainer;

                var btn = new Button(() =>
                {
                    AttachModRequested?.Invoke(target, capturedTargetId, capturedModItemId, capturedModInstId, capturedModFromSec);
                });
                btn.name = "inv-compat-attach-" + p.InstanceId;
                btn.text = alreadyHas ? "MONTIERT" : (existingInSlot != WeaponAttachmentFlags.None ? "TAUSCHEN" : "MONTIEREN");
                btn.AddToClassList("inv-mod-mini-btn");
                btn.AddToClassList("inv-mod-btn-attach");
                btn.SetEnabled(!isDeadOrDowned && !alreadyHas);
                row.Add(btn);
                card.Add(row);
                _compatibleWeaponsBox.Add(card);
            }
        }

        private void RenderFeedback()
        {
            if (_feedbackLabel == null)
            {
                return;
            }

            bool hasMsg = !string.IsNullOrWhiteSpace(_feedbackMessage);
            SetVisible(_feedbackLabel, hasMsg);
            if (hasMsg)
            {
                _feedbackLabel.text = _feedbackMessage;
            }
        }

        private void ValidateSelectionStillExists()
        {
            ActiveRaidLoadout raid = _session != null ? _session.CurrentRaid : null;
            if (raid == null)
            {
                _selectionKind = SelectionKind.None;
                _selectedInstanceId = string.Empty;
                return;
            }

            if (_selectionKind == SelectionKind.EquippedFirearm)
            {
                if (string.IsNullOrWhiteSpace(raid.GetWeaponIdInSlot(1))) _selectionKind = SelectionKind.None;
                return;
            }

            if (_selectionKind == SelectionKind.EquippedMelee)
            {
                if (string.IsNullOrWhiteSpace(raid.GetWeaponIdInSlot(0))) _selectionKind = SelectionKind.None;
                return;
            }

            if (_selectionKind == SelectionKind.BackpackItem || _selectionKind == SelectionKind.SecureItem)
            {
                if (string.IsNullOrEmpty(_selectedInstanceId))
                {
                    _selectionKind = SelectionKind.None;
                    return;
                }

                InventoryGrid grid = _selectionKind == SelectionKind.SecureItem ? raid.SecureGrid : raid.BackpackGrid;
                if (grid.FindByInstanceId(_selectedInstanceId) == null)
                {
                    _selectionKind = SelectionKind.None;
                    _selectedInstanceId = string.Empty;
                }
            }
        }

        private GridItemPlacement GetSelectedPlacement()
        {
            if ((_selectionKind != SelectionKind.BackpackItem && _selectionKind != SelectionKind.SecureItem) ||
                string.IsNullOrEmpty(_selectedInstanceId) || _session == null || _session.CurrentRaid == null)
            {
                return null;
            }

            InventoryGrid grid = _selectionKind == SelectionKind.SecureItem
                ? _session.CurrentRaid.SecureGrid
                : _session.CurrentRaid.BackpackGrid;
            return grid.FindByInstanceId(_selectedInstanceId);
        }

        private WeaponCatalogConfig ResolveWeaponCatalog()
        {
            if (_session != null && _session.WeaponCatalog != null)
            {
                return _session.WeaponCatalog;
            }

            return WeaponCatalogConfig.Default();
        }

        private void BeginEquipSlotPendingDrag(
            int pointerId,
            Vector2 panelPos,
            int slotIndex,
            VisualElement sourceSlotElement)
        {
            ActiveRaidLoadout raid = _session != null ? _session.CurrentRaid : null;
            if (raid == null)
            {
                return;
            }

            string weaponId = raid.GetWeaponIdInSlot(slotIndex);
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                return;
            }

            CancelActiveDrag();
            _suppressClickInstanceId = string.Empty;
            _suppressClickFrame = -1;
            _suppressEquipClickSlot = -1;
            _suppressEquipClickFrame = -1;
            _dragPending = true;
            _dragActive = false;
            _dragPointerId = pointerId;
            _dragStartPanelPos = panelPos;
            _dragLastPanelPos = panelPos;
            _dragSourceKind = slotIndex == 0 ? DragSourceKind.EquipSlot1 : DragSourceKind.EquipSlot2;
            _dragSourceElement = sourceSlotElement;
            _dragInstanceId = string.Empty;
            _dragItemId = weaponId;
            _dragQuantity = 1;
            _dragSourceInSecure = false;
            _dragAttachments = raid.IsSlotFirearm(slotIndex) ? raid.GetAttachmentsInSlot(slotIndex) : WeaponAttachmentFlags.None;
        }

        private void BeginPendingDrag(
            int pointerId,
            Vector2 panelPos,
            VisualElement sourceRow,
            string instanceId,
            string itemId,
            int quantity,
            bool sourceInSecure,
            WeaponAttachmentFlags attachments)
        {
            CancelActiveDrag();
            _suppressClickInstanceId = string.Empty;
            _suppressClickFrame = -1;
            _suppressEquipClickSlot = -1;
            _suppressEquipClickFrame = -1;
            _dragPending = true;
            _dragActive = false;
            _dragPointerId = pointerId;
            _dragStartPanelPos = panelPos;
            _dragLastPanelPos = panelPos;
            _dragSourceKind = sourceInSecure ? DragSourceKind.SecureItem : DragSourceKind.BackpackItem;
            _dragSourceElement = sourceRow;
            _dragInstanceId = instanceId ?? string.Empty;
            _dragItemId = itemId ?? string.Empty;
            _dragQuantity = quantity;
            _dragSourceInSecure = sourceInSecure;
            _dragAttachments = attachments;
        }

        private void OnBackdropPointerMove(PointerMoveEvent evt)
        {
            if ((!_dragPending && !_dragActive) || evt.pointerId != _dragPointerId)
            {
                return;
            }

            if ((evt.pressedButtons & 1) == 0)
            {
                CancelActiveDrag();
                return;
            }

            _dragLastPanelPos = evt.position;

            if (!_dragActive)
            {
                if (Vector2.Distance(_dragStartPanelPos, evt.position) < DragStartThresholdPixels)
                {
                    return;
                }

                ActivateDragVisuals(evt.pointerId);
            }

            UpdateDragGhostAndDropPreview(evt.position);
        }

        private void OnBackdropPointerUp(PointerUpEvent evt)
        {
            if ((!_dragPending && !_dragActive) || evt.pointerId != _dragPointerId)
            {
                return;
            }

            if (evt.button != 0 && (evt.pressedButtons & 1) != 0)
            {
                return;
            }

            if (!_dragActive)
            {
                _dragPending = false;
                _dragPointerId = -1;
                _dragSourceKind = DragSourceKind.None;
                _dragSourceElement = null;
                return;
            }

            _dragLastPanelPos = evt.position;
            UpdateDragGhostAndDropPreview(evt.position);
            bool splitHalf = (evt.ctrlKey || evt.shiftKey) && _dragQuantity >= 2 &&
                             (_dragSourceKind == DragSourceKind.BackpackItem || _dragSourceKind == DragSourceKind.SecureItem);
            CommitActiveDragDrop(splitHalf);
            evt.StopPropagation();
        }

        private void OnBackdropPointerCancel(PointerCancelEvent evt)
        {
            if ((_dragPending || _dragActive) && evt.pointerId == _dragPointerId)
            {
                CancelActiveDrag();
            }
        }

        private void OnBackdropPointerCaptureOut(PointerCaptureOutEvent evt)
        {
            if (evt.target == _backdrop && _dragActive && evt.pointerId == _dragPointerId)
            {
                CancelActiveDrag();
            }
        }

        private void OnBackdropKeyDown(KeyDownEvent evt)
        {
            if (_dragActive && evt.keyCode == KeyCode.Escape)
            {
                CancelActiveDrag();
                evt.StopPropagation();
            }
        }

        private void ActivateDragVisuals(int pointerId)
        {
            _dragPending = false;
            _dragActive = true;

            if (_dragSourceKind == DragSourceKind.EquipSlot1)
            {
                _suppressEquipClickSlot = 0;
                _suppressEquipClickFrame = Time.frameCount;
                _selectionKind = SelectionKind.EquippedMelee;
                _selectedInstanceId = string.Empty;
            }
            else if (_dragSourceKind == DragSourceKind.EquipSlot2)
            {
                _suppressEquipClickSlot = 1;
                _suppressEquipClickFrame = Time.frameCount;
                _selectionKind = SelectionKind.EquippedFirearm;
                _selectedInstanceId = string.Empty;
            }
            else
            {
                _suppressClickInstanceId = _dragInstanceId;
                _suppressClickFrame = Time.frameCount;
                _selectionKind = _dragSourceInSecure ? SelectionKind.SecureItem : SelectionKind.BackpackItem;
                _selectedInstanceId = _dragInstanceId;
            }

            if (_backdrop != null && pointerId >= 0)
            {
                _backdrop.CapturePointer(pointerId);
            }

            ActiveRaidLoadout raid = _session != null ? _session.CurrentRaid : null;
            ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = ResolveWeaponCatalog();
            RenderInspector(raid, cfg, wCat);

            if (_dragSourceElement != null)
            {
                _dragSourceElement.AddToClassList("inv-list-row-dragging");
            }

            if (_dragGhost != null)
            {
                bool hasDef = cfg.TryGetItem(_dragItemId, out ItemDefinition def);
                ItemCategory cat = hasDef ? def.Category : ItemCategory.Loot;
                if (_dragGhostIcon != null)
                {
                    Texture2D tex = ResolveIcon(_dragItemId, cat);
                    _dragGhostIcon.style.backgroundImage = tex != null ? new StyleBackground(tex) : StyleKeyword.None;
                }

                if (_dragGhostName != null)
                {
                    _dragGhostName.text = hasDef ? def.DisplayName : _dragItemId;
                }

                if (_dragGhostMeta != null)
                {
                    float totalKg = ((hasDef ? def.WeightKg : 0f) * _dragQuantity) +
                                    (cat == ItemCategory.Firearm && _dragAttachments != WeaponAttachmentFlags.None
                                        ? wCat.GetAttachmentWeightKg(_dragAttachments, cfg)
                                        : 0f);
                    _dragGhostMeta.text = string.Format(CultureInfo.InvariantCulture, "{0} · {1:0.00} kg", GetCategoryLabelDe(cat), totalKg);
                }

                if (_dragGhostQty != null)
                {
                    bool showQty = _dragQuantity > 1;
                    SetVisible(_dragGhostQty, showQty);
                    if (showQty)
                    {
                        _dragGhostQty.text = string.Format(CultureInfo.InvariantCulture, "x{0}", _dragQuantity);
                    }
                }

                SetVisible(_dragGhost, true);
            }
        }

        private void UpdateDragGhostAndDropPreview(Vector2 panelPos)
        {
            if (!_dragActive)
            {
                return;
            }

            if (_dragGhost != null && _backdrop != null)
            {
                Rect backdropB = _backdrop.worldBound;
                _dragGhost.style.left = (panelPos.x - backdropB.xMin) - (DragGhostWidth * 0.5f);
                _dragGhost.style.top = (panelPos.y - backdropB.yMin) - (DragGhostHeight * 0.5f);
            }

            EvaluateDropTargetAtPanelPos(panelPos);
            RenderDropPreviewVisuals();
        }

        private void EvaluateDropTargetAtPanelPos(Vector2 panelPos)
        {
            _dragHoverTarget = DragTargetKind.None;
            _dragHoverValid = false;

            ActiveRaidLoadout raid = _session != null ? _session.CurrentRaid : null;
            ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            if (raid == null)
            {
                return;
            }

            cfg.TryGetItem(_dragItemId, out ItemDefinition draggedDef);
            bool draggingFromSlot = _dragSourceKind == DragSourceKind.EquipSlot1 || _dragSourceKind == DragSourceKind.EquipSlot2;

            if (_equipMeleeSlot != null && _equipMeleeSlot.worldBound.Contains(panelPos))
            {
                if (_dragSourceKind == DragSourceKind.EquipSlot1)
                {
                    return;
                }

                _dragHoverTarget = DragTargetKind.EquipMeleeSlot;
                bool isDraggedWeapon = draggingFromSlot ||
                                       (draggedDef != null &&
                                        (draggedDef.Category == ItemCategory.MeleeWeapon || draggedDef.Category == ItemCategory.Firearm));
                _dragHoverValid = isDraggedWeapon;
                return;
            }

            if (_equipFirearmSlot != null && _equipFirearmSlot.worldBound.Contains(panelPos))
            {
                if (_dragSourceKind == DragSourceKind.EquipSlot2)
                {
                    return;
                }

                _dragHoverTarget = DragTargetKind.EquipFirearmSlot;
                bool isDraggedWeapon = draggingFromSlot ||
                                       (draggedDef != null &&
                                        (draggedDef.Category == ItemCategory.MeleeWeapon || draggedDef.Category == ItemCategory.Firearm));
                _dragHoverValid = isDraggedWeapon;
                return;
            }

            if (_securePanel != null && _securePanel.worldBound.Contains(panelPos))
            {
                _dragHoverTarget = DragTargetKind.SecureList;
                bool raidOnly = draggedDef != null && draggedDef.IsRaidOnlyItem;
                _dragHoverValid = !_dragSourceInSecure &&
                                  !raidOnly &&
                                  raid.SecureGrid.CanAutoAdd(_dragItemId, _dragQuantity, cfg, _dragAttachments);
                return;
            }

            if (_backpackPanel != null && _backpackPanel.worldBound.Contains(panelPos))
            {
                _dragHoverTarget = DragTargetKind.BackpackList;
                _dragHoverValid = _dragSourceInSecure || draggingFromSlot;
            }
        }

        private void RenderDropPreviewVisuals()
        {
            ClearDropHighlights();
            if (!_dragActive || _dragHoverTarget == DragTargetKind.None)
            {
                return;
            }

            if (_dragHoverTarget == DragTargetKind.EquipMeleeSlot && _equipMeleeSlot != null)
            {
                _equipMeleeSlot.AddToClassList(_dragHoverValid ? "inv-equip-slot-drop-valid" : "inv-equip-slot-drop-invalid");
                return;
            }

            if (_dragHoverTarget == DragTargetKind.EquipFirearmSlot && _equipFirearmSlot != null)
            {
                _equipFirearmSlot.AddToClassList(_dragHoverValid ? "inv-equip-slot-drop-valid" : "inv-equip-slot-drop-invalid");
                return;
            }

            if (_dragHoverTarget == DragTargetKind.SecureList && _secureList != null)
            {
                _secureList.AddToClassList(_dragHoverValid ? "inv-list-drop-valid" : "inv-list-drop-invalid");
                return;
            }

            bool canHighlightBackpack = _dragSourceInSecure ||
                                        _dragSourceKind == DragSourceKind.EquipSlot1 ||
                                        _dragSourceKind == DragSourceKind.EquipSlot2;
            if (_dragHoverTarget == DragTargetKind.BackpackList && _backpackScroll != null && canHighlightBackpack)
            {
                _backpackScroll.AddToClassList(_dragHoverValid ? "inv-list-drop-valid" : "inv-list-drop-invalid");
            }
        }

        private void CommitActiveDragDrop(bool splitHalfRequested = false)
        {
            DragSourceKind sourceKind = _dragSourceKind;
            DragTargetKind target = _dragHoverTarget;
            bool valid = _dragHoverValid;
            string instId = _dragInstanceId;
            string draggedItemId = _dragItemId;
            bool srcSecure = _dragSourceInSecure;
            int qty = _dragQuantity;

            CancelActiveDrag();

            if (!valid || (sourceKind == DragSourceKind.BackpackItem || sourceKind == DragSourceKind.SecureItem) && string.IsNullOrEmpty(instId))
            {
                if (!valid && target == DragTargetKind.SecureList && !srcSecure && !string.IsNullOrEmpty(draggedItemId))
                {
                    UiErrorFeedbackRequested?.Invoke();
                    ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
                    if (cfg.TryGetItem(draggedItemId, out ItemDefinition draggedDef) && draggedDef.IsRaidOnlyItem)
                    {
                        SetFeedback("Nur In-Raid — kann nicht im Secure Container verstaut werden!");
                    }
                    else
                    {
                        SetFeedback("Secure Container voll (max. 3 Items)!");
                    }
                }
                else if (!valid && target != DragTargetKind.None)
                {
                    UiErrorFeedbackRequested?.Invoke();
                }

                return;
            }

            // Issue #212: Equipped Slot 1 / Slot 2 drag sources
            if (sourceKind == DragSourceKind.EquipSlot1 || sourceKind == DragSourceKind.EquipSlot2)
            {
                int sourceSlotIndex = sourceKind == DragSourceKind.EquipSlot1 ? 0 : 1;
                if ((sourceSlotIndex == 0 && target == DragTargetKind.EquipFirearmSlot) ||
                    (sourceSlotIndex == 1 && target == DragTargetKind.EquipMeleeSlot))
                {
                    UiConfirmFeedbackRequested?.Invoke();
                    SwapWeaponSlotsRequested?.Invoke();
                    return;
                }

                if (target == DragTargetKind.BackpackList || target == DragTargetKind.SecureList)
                {
                    bool destSecure = target == DragTargetKind.SecureList;
                    UiConfirmFeedbackRequested?.Invoke();
                    UnequipWeaponSlotRequested?.Invoke(sourceSlotIndex, destSecure);
                }

                return;
            }

            // Backpack / Secure -> Weapon Slot 1 or Slot 2
            if (target == DragTargetKind.EquipMeleeSlot || target == DragTargetKind.EquipFirearmSlot)
            {
                int targetSlotIndex = target == DragTargetKind.EquipMeleeSlot ? 0 : 1;
                UiConfirmFeedbackRequested?.Invoke();
                if (EquipWeaponToSlotRequested != null)
                {
                    EquipWeaponToSlotRequested.Invoke(targetSlotIndex, instId, srcSecure);
                }
                else
                {
                    EquipWeaponRequested?.Invoke(instId, srcSecure);
                }
                return;
            }

            if (target == DragTargetKind.BackpackList || target == DragTargetKind.SecureList)
            {
                bool destSecure = target == DragTargetKind.SecureList;
                if (destSecure == srcSecure)
                {
                    return;
                }

                UiConfirmFeedbackRequested?.Invoke();
                if (splitHalfRequested && qty >= 2)
                {
                    SplitItemRequested?.Invoke(srcSecure, instId, null, null, null, destSecure);
                }
                else
                {
                    TransferItemRequested?.Invoke(instId, srcSecure, null, null, null);
                }
            }
        }

        private void CancelActiveDrag()
        {
            int pointerIdToRelease = _dragPointerId;
            _dragPending = false;
            _dragActive = false;
            _dragPointerId = -1;
            _dragSourceKind = DragSourceKind.None;
            _dragHoverTarget = DragTargetKind.None;
            _dragHoverValid = false;

            if (_backdrop != null && pointerIdToRelease >= 0 && _backdrop.HasPointerCapture(pointerIdToRelease))
            {
                _backdrop.ReleasePointer(pointerIdToRelease);
            }

            if (_dragSourceElement != null)
            {
                _dragSourceElement.RemoveFromClassList("inv-list-row-dragging");
                _dragSourceElement = null;
            }

            SetVisible(_dragGhost, false);
            ClearDropHighlights();
        }

        private void ClearDropHighlights()
        {
            if (_equipMeleeSlot != null)
            {
                _equipMeleeSlot.RemoveFromClassList("inv-equip-slot-drop-valid");
                _equipMeleeSlot.RemoveFromClassList("inv-equip-slot-drop-invalid");
            }

            if (_equipFirearmSlot != null)
            {
                _equipFirearmSlot.RemoveFromClassList("inv-equip-slot-drop-valid");
                _equipFirearmSlot.RemoveFromClassList("inv-equip-slot-drop-invalid");
            }

            if (_backpackScroll != null)
            {
                _backpackScroll.RemoveFromClassList("inv-list-drop-valid");
                _backpackScroll.RemoveFromClassList("inv-list-drop-invalid");
            }

            if (_secureList != null)
            {
                _secureList.RemoveFromClassList("inv-list-drop-valid");
                _secureList.RemoveFromClassList("inv-list-drop-invalid");
            }
        }

        private Texture2D ResolveIcon(string itemId, ItemCategory cat)
        {
            Texture2D serialized = itemId switch
            {
                "melee_crowbar" => _iconCrowbar,
                "gun_pistol_9mm" => _iconPistol,
                "ammo_9mm" => _iconAmmo,
                "med_antidote" => _iconAntidote,
                "med_bandage" => _iconBandage,
                "loot_med_kit" => _iconMedkit,
                "loot_canned_food" => _iconFood,
                "loot_water_bottle" => _iconWater,
                "loot_vehicle_parts" => _iconVehicleParts,
                "loot_med_supplies" => _iconMedSupplies,
                "loot_scrap_metal" => _iconScrap,
                _ => null
            };

            return _iconLookup.Resolve(itemId, cat, serialized);
        }

        private static string GetCategoryAccentClass(ItemCategory cat)
        {
            return cat switch
            {
                ItemCategory.Medical => "inv-cat-med",
                ItemCategory.Antidote => "inv-cat-antidote",
                ItemCategory.Consumable => "inv-cat-consumable",
                ItemCategory.Ammo => "inv-cat-ammo",
                ItemCategory.MeleeWeapon => "inv-cat-weapon",
                ItemCategory.Firearm => "inv-cat-weapon",
                ItemCategory.WeaponAttachment => "inv-cat-mod",
                _ => string.Empty
            };
        }

        private static string GetTileHotkeyBadge(string itemId)
        {
            return itemId switch
            {
                "med_bandage" => "[B]",
                "loot_med_kit" => "[V]",
                "med_antidote" => "[H]",
                _ => string.Empty
            };
        }

        private static string GetCategoryLabelDe(ItemCategory cat)
        {
            return cat switch
            {
                ItemCategory.MeleeWeapon => "NAHKAMPFWAFFE",
                ItemCategory.Firearm => "SCHUSSWAFFE",
                ItemCategory.Ammo => "MUNITION",
                ItemCategory.WeaponAttachment => "WAFFEN-MOD",
                ItemCategory.Antidote => "GEGENMITTEL",
                ItemCategory.Medical => "MEDIZIN",
                ItemCategory.Consumable => "PROVIANT",
                _ => "BERGUNGSGUT"
            };
        }

        private static string BuildEffectSummary(ItemDefinition def)
        {
            if (def == null || !def.IsUsableInRaid) return string.Empty;
            var parts = new List<string>(4);
            if (def.CuresInfection) parts.Add("Heilt Infektion");
            if (def.StopsBleeding) parts.Add("Stoppt Blutung");
            if (def.HealHp > 0) parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0} HP", def.HealHp));
            if (def.RestoreHunger > 0f) parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0:0} Hunger", def.RestoreHunger));
            if (def.RestoreThirst > 0f) parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0:0} Durst", def.RestoreThirst));
            return string.Join(" · ", parts);
        }

        private static void ApplySeverityClass(Label label, int severity)
        {
            if (label == null) return;
            label.RemoveFromClassList("inv-val-ok");
            label.RemoveFromClassList("inv-val-warn");
            label.RemoveFromClassList("inv-val-crit");
            label.AddToClassList(severity >= 2 ? "inv-val-crit" : (severity == 1 ? "inv-val-warn" : "inv-val-ok"));
        }

        private void RenderEquippedFirearmModBadges(WeaponAttachmentFlags mods)
        {
            if (_equipModSd != null)
            {
                bool hasSuppressor = (mods & WeaponAttachmentFlags.Suppressor) != 0;
                bool hasBrake = (mods & WeaponAttachmentFlags.MuzzleBrake) != 0;
                SetVisible(_equipModSd, hasSuppressor || hasBrake);
                _equipModSd.text = hasSuppressor ? "[SD]" : (hasBrake ? "[MB]" : "[SD]");
                _equipModSd.EnableInClassList("inv-mod-badge-stealth", hasSuppressor);
            }

            if (_equipModOpt != null)
            {
                WeaponAttachmentFlags optFlag =
                    (mods & WeaponAttachmentFlags.Scope6x) != 0 ? WeaponAttachmentFlags.Scope6x :
                    ((mods & WeaponAttachmentFlags.Scope3x) != 0 ? WeaponAttachmentFlags.Scope3x :
                    ((mods & WeaponAttachmentFlags.Optic) != 0 ? WeaponAttachmentFlags.Optic : WeaponAttachmentFlags.None));
                SetVisible(_equipModOpt, optFlag != WeaponAttachmentFlags.None);
                if (optFlag != WeaponAttachmentFlags.None)
                {
                    _equipModOpt.text = WeaponUiFormatter.GetAttachmentBadgeTag(optFlag);
                }
            }

            if (_equipModMag != null)
            {
                bool hasExt = (mods & WeaponAttachmentFlags.ExtendedMagazine) != 0;
                bool hasQuick = (mods & WeaponAttachmentFlags.QuickMag) != 0;
                SetVisible(_equipModMag, hasExt || hasQuick);
                _equipModMag.text = hasExt ? "[MAG]" : (hasQuick ? "[QMG]" : "[MAG]");
            }

            if (_equipModLgt != null)
            {
                bool hasLight = (mods & WeaponAttachmentFlags.TacticalLight) != 0;
                bool hasLaser = (mods & WeaponAttachmentFlags.LaserSight) != 0;
                SetVisible(_equipModLgt, hasLight || hasLaser);
                _equipModLgt.text = hasLight ? "[LGT]" : (hasLaser ? "[LSR]" : "[LGT]");
            }

            if (_equipModGrp != null)
            {
                bool hasGrip = (mods & WeaponAttachmentFlags.VerticalGrip) != 0;
                bool hasBipod = (mods & WeaponAttachmentFlags.Bipod) != 0;
                SetVisible(_equipModGrp, hasGrip || hasBipod);
                _equipModGrp.text = hasGrip ? "[GRP]" : (hasBipod ? "[BIP]" : "[GRP]");
            }

            if (_equipModStk != null)
            {
                bool hasStock = (mods & WeaponAttachmentFlags.TacticalStock) != 0;
                SetVisible(_equipModStk, hasStock);
                _equipModStk.text = "[STK]";
            }
        }

        private static void SetVisible(VisualElement element, bool visible)
        {
            if (element == null) return;
            if (visible) element.RemoveFromClassList("hidden");
            else element.AddToClassList("hidden");
        }
    }
}
