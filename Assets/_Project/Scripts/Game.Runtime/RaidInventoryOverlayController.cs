using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// UI Toolkit presentation controller for the Tarkov-inspired In-Raid 2D Tetris Inventory Overlay ([Tab] / [I]).
    /// Thin presentation layer: reads Core.Simulation grids &amp; survival state, emits clean user intents.
    /// Zero static mutable or static readonly reference fields (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class RaidInventoryOverlayController : MonoBehaviour
    {
        private const int CellPixelSize = 58;
        private const float DragStartThresholdPixels = 5.0f;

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

        private Label _backpackCellsLabel;
        private VisualElement _backpackGridFrame;
        private VisualElement _backpackCellsLayer;
        private VisualElement _backpackDropPreview;
        private VisualElement _backpackItemsLayer;

        private Label _secureCellsLabel;
        private VisualElement _secureGridFrame;
        private VisualElement _secureCellsLayer;
        private VisualElement _secureDropPreview;
        private VisualElement _secureItemsLayer;

        private VisualElement _equipMeleeSlot;
        private VisualElement _equipMeleeIcon;
        private Label _equipMeleeName;
        private Label _equipMeleeHint;
        private VisualElement _equipFirearmSlot;
        private VisualElement _equipFirearmIcon;
        private Label _equipFirearmName;
        private Label _equipFirearmMag;
        private Label _equipFirearmMeta;
        private VisualElement _equipFirearmModsRow;
        private Label _equipModSd;
        private Label _equipModOpt;
        private Label _equipModMag;
        private Label _equipModLgt;
        private WeaponAttachmentFlags _lastRenderedEquipModFlags;
        private bool _hasRenderedEquipExtraModBadges;

        private VisualElement _dragGhost;
        private VisualElement _dragGhostIcon;
        private Label _dragGhostName;
        private Label _dragGhostQty;
        private Label _dragGhostRot;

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
        private Label _inspectSize;
        private Label _inspectWeight;
        private Label _inspectValue;
        private Label _inspectDescription;
        private Label _inspectEffect;
        private Label _feedbackLabel;
        private Button _btnUse;
        private Button _btnRotate;
        private Button _btnTransfer;
        private Button _btnSplit;
        private Button _btnDrop;

        private bool _isOpen;
        private HubRaidSession _session;
        private PlayerCombatState _combat;
        private InfectionState _infection;
        private PlayerSurvivalState _survival;
        private string _selectedInstanceId = string.Empty;
        private bool _selectedInSecure;
        private string _feedbackMessage = string.Empty;
        private bool _backpackCellsBuilt;
        private bool _secureCellsBuilt;
        private int _builtBpW;
        private int _builtBpH;
        private int _builtSecW;
        private int _builtSecH;

        private enum DragTargetKind
        {
            None = 0,
            BackpackGrid = 1,
            SecureGrid = 2,
            EquipMeleeSlot = 3,
            EquipFirearmSlot = 4
        }

        private bool _dragPending;
        private bool _dragActive;
        private int _dragPointerId = -1;
        private Vector2 _dragStartPanelPos;
        private Vector2 _dragLastPanelPos;
        private string _dragInstanceId = string.Empty;
        private string _dragItemId = string.Empty;
        private int _dragQuantity;
        private bool _dragSourceInSecure;
        private int _dragBaseW = 1;
        private int _dragBaseH = 1;
        private bool _dragRotated;
        private int _dragGrabCellX;
        private int _dragGrabCellY;
        private VisualElement _dragSourceTile;
        private DragTargetKind _dragHoverTarget = DragTargetKind.None;
        private int _dragHoverTargetX;
        private int _dragHoverTargetY;
        private bool _dragHoverIsMerge;
        private bool _dragHoverValid;
        private bool _suppressNextTileClick;

        public VisualElement Root { get; private set; }
        public bool IsOpen => _isOpen;
        public string SelectedInstanceId => _selectedInstanceId;
        public bool SelectedInSecureContainer => _selectedInSecure;
        public bool IsDragging => _dragActive;
        public bool DragIsRotated => _dragRotated;
        public bool DragPreviewIsValid => _dragActive && _dragHoverTarget != DragTargetKind.None && _dragHoverValid;

        public event Action CloseRequested;
        public event Action<string, string, bool> UseItemRequested;
        public event Action<string, bool> EquipWeaponRequested;
        public event Action<bool, string> RotateItemRequested;
        public event Action<bool, string, int, int, bool> MoveItemRequested;
        public event Action<string, bool, int?, int?, bool?> TransferItemRequested;
        public event Action<bool, string, int?, int?, bool?, bool?> SplitItemRequested;
        public event Action<string, bool> DropItemRequested;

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
            _backpackCellsBuilt = false;
            _secureCellsBuilt = false;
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
            _selectedInstanceId = instanceId ?? string.Empty;
            _selectedInSecure = inSecureContainer;
            Render();
        }

        public void TriggerRotateSelected()
        {
            if (!_isOpen)
            {
                return;
            }

            if (_dragActive)
            {
                ToggleLiveDragRotation();
                return;
            }

            if (string.IsNullOrEmpty(_selectedInstanceId))
            {
                return;
            }

            RotateItemRequested?.Invoke(_selectedInSecure, _selectedInstanceId);
        }

        public void ApplyState(
            HubRaidSession session,
            PlayerCombatState combat,
            InfectionState infection,
            PlayerSurvivalState survival)
        {
            _session = session;
            _combat = combat;
            _infection = infection;
            _survival = survival;
            ValidateSelectionStillExists();
            Render();
        }

        public void RefreshLiveVitals(
            HubRaidSession session,
            PlayerCombatState combat,
            InfectionState infection,
            PlayerSurvivalState survival)
        {
            _session = session;
            _combat = combat;
            _infection = infection;
            _survival = survival;
            if (!_isOpen || Root == null || Root.panel == null)
            {
                return;
            }

            ActiveRaidLoadout raid = _session != null ? _session.CurrentRaid : null;
            ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            RenderEquipmentSlots(raid, cfg);
            RenderHeaderWeightAndUse(raid, cfg);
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
            _backpackCellsBuilt = false;
            _secureCellsBuilt = false;
            Root = rootElement;
            if (Root == null)
            {
                return;
            }

            _backdrop = Root.Q("raid-inventory-backdrop");
            _weightPill = Root.Q<Label>("inv-weight-pill");
            _usePill = Root.Q<Label>("inv-use-pill");
            _closeButton = Root.Q<Button>("inv-btn-close");

            _backpackCellsLabel = Root.Q<Label>("inv-backpack-cells");
            _backpackGridFrame = Root.Q("inv-backpack-grid-frame");
            _backpackCellsLayer = Root.Q("inv-backpack-cells-layer");
            _backpackDropPreview = Root.Q("inv-backpack-drop-preview");
            _backpackItemsLayer = Root.Q("inv-backpack-items-layer");

            _secureCellsLabel = Root.Q<Label>("inv-secure-cells");
            _secureGridFrame = Root.Q("inv-secure-grid-frame");
            _secureCellsLayer = Root.Q("inv-secure-cells-layer");
            _secureDropPreview = Root.Q("inv-secure-drop-preview");
            _secureItemsLayer = Root.Q("inv-secure-items-layer");

            _equipMeleeSlot = Root.Q("inv-equip-slot-melee");
            _equipMeleeIcon = Root.Q("inv-equip-melee-icon");
            _equipMeleeName = Root.Q<Label>("inv-equip-melee-name");
            _equipMeleeHint = Root.Q<Label>("inv-equip-melee-hint");
            _equipFirearmSlot = Root.Q("inv-equip-slot-firearm");
            _equipFirearmIcon = Root.Q("inv-equip-firearm-icon");
            _equipFirearmName = Root.Q<Label>("inv-equip-firearm-name");
            _equipFirearmMag = Root.Q<Label>("inv-equip-firearm-mag");
            _equipFirearmMeta = Root.Q<Label>("inv-equip-firearm-meta");
            _equipFirearmModsRow = Root.Q("inv-equip-firearm-mods");
            _equipModSd = Root.Q<Label>("inv-equip-mod-sd");
            _equipModOpt = Root.Q<Label>("inv-equip-mod-opt");
            _equipModMag = Root.Q<Label>("inv-equip-mod-mag");
            _equipModLgt = Root.Q<Label>("inv-equip-mod-lgt");
            _hasRenderedEquipExtraModBadges = false;

            _dragGhost = Root.Q("inv-drag-ghost");
            _dragGhostIcon = Root.Q("inv-drag-ghost-icon");
            _dragGhostName = Root.Q<Label>("inv-drag-ghost-name");
            _dragGhostQty = Root.Q<Label>("inv-drag-ghost-qty");
            _dragGhostRot = Root.Q<Label>("inv-drag-ghost-rot");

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
            _inspectSize = Root.Q<Label>("inv-inspect-size");
            _inspectWeight = Root.Q<Label>("inv-inspect-weight");
            _inspectValue = Root.Q<Label>("inv-inspect-value");
            _inspectDescription = Root.Q<Label>("inv-inspect-description");
            _inspectEffect = Root.Q<Label>("inv-inspect-effect");
            _feedbackLabel = Root.Q<Label>("inv-feedback-label");

            _btnUse = Root.Q<Button>("inv-btn-use");
            _btnRotate = Root.Q<Button>("inv-btn-rotate");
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
            if (_btnRotate != null) _btnRotate.clicked += HandleRotateClicked;
            if (_btnTransfer != null) _btnTransfer.clicked += HandleTransferClicked;
            if (_btnSplit != null) _btnSplit.clicked += HandleSplitClicked;
            if (_btnDrop != null) _btnDrop.clicked += HandleDropClicked;

            if (_backdrop != null)
            {
                _backdrop.RegisterCallback<PointerMoveEvent>(OnBackdropPointerMove);
                _backdrop.RegisterCallback<PointerUpEvent>(OnBackdropPointerUp);
                _backdrop.RegisterCallback<PointerCancelEvent>(OnBackdropPointerCancel);
                _backdrop.RegisterCallback<KeyDownEvent>(OnBackdropKeyDown);
            }
        }

        private void UnbindButtons()
        {
            CancelActiveDrag();
            if (_closeButton != null) _closeButton.clicked -= HandleCloseClicked;
            if (_btnUse != null) _btnUse.clicked -= HandleUseClicked;
            if (_btnRotate != null) _btnRotate.clicked -= HandleRotateClicked;
            if (_btnTransfer != null) _btnTransfer.clicked -= HandleTransferClicked;
            if (_btnSplit != null) _btnSplit.clicked -= HandleSplitClicked;
            if (_btnDrop != null) _btnDrop.clicked -= HandleDropClicked;

            if (_backdrop != null)
            {
                _backdrop.UnregisterCallback<PointerMoveEvent>(OnBackdropPointerMove);
                _backdrop.UnregisterCallback<PointerUpEvent>(OnBackdropPointerUp);
                _backdrop.UnregisterCallback<PointerCancelEvent>(OnBackdropPointerCancel);
                _backdrop.UnregisterCallback<KeyDownEvent>(OnBackdropKeyDown);
            }
        }

        private void HandleCloseClicked() => CloseRequested?.Invoke();

        private void HandleUseClicked()
        {
            GridItemPlacement sel = GetSelectedPlacement();
            if (sel == null)
            {
                return;
            }

            ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            if (cfg.TryGetItem(sel.ItemId, out ItemDefinition def) &&
                (def.Category == ItemCategory.MeleeWeapon || def.Category == ItemCategory.Firearm))
            {
                EquipWeaponRequested?.Invoke(sel.InstanceId, _selectedInSecure);
                return;
            }

            UseItemRequested?.Invoke(sel.ItemId, sel.InstanceId, _selectedInSecure);
        }

        private void HandleRotateClicked()
        {
            if (!string.IsNullOrEmpty(_selectedInstanceId))
            {
                RotateItemRequested?.Invoke(_selectedInSecure, _selectedInstanceId);
            }
        }

        private void HandleTransferClicked()
        {
            if (!string.IsNullOrEmpty(_selectedInstanceId))
            {
                TransferItemRequested?.Invoke(_selectedInstanceId, _selectedInSecure, null, null, null);
            }
        }

        private void HandleSplitClicked()
        {
            if (!string.IsNullOrEmpty(_selectedInstanceId))
            {
                SplitItemRequested?.Invoke(_selectedInSecure, _selectedInstanceId, null, null, null, null);
            }
        }

        private void HandleDropClicked()
        {
            if (!string.IsNullOrEmpty(_selectedInstanceId))
            {
                DropItemRequested?.Invoke(_selectedInstanceId, _selectedInSecure);
            }
        }

        private void HandleCellClicked(bool targetInSecure, int cellX, int cellY)
        {
            if (string.IsNullOrEmpty(_selectedInstanceId))
            {
                return;
            }

            GridItemPlacement sel = GetSelectedPlacement();
            if (sel == null)
            {
                return;
            }

            if (targetInSecure == _selectedInSecure)
            {
                MoveItemRequested?.Invoke(targetInSecure, sel.InstanceId, cellX, cellY, sel.IsRotated);
            }
            else
            {
                TransferItemRequested?.Invoke(sel.InstanceId, _selectedInSecure, cellX, cellY, sel.IsRotated);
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

            if (raid != null)
            {
                EnsureGridCellsBuilt(raid.BackpackGrid, isSecure: false);
                EnsureGridCellsBuilt(raid.SecureGrid, isSecure: true);

                RenderGridItems(raid.BackpackGrid, _backpackItemsLayer, cfg, isSecure: false);
                RenderGridItems(raid.SecureGrid, _secureItemsLayer, cfg, isSecure: true);

                if (_backpackCellsLabel != null)
                {
                    _backpackCellsLabel.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} / {1} ZELLEN",
                        raid.BackpackGrid.UsedCells,
                        raid.BackpackGrid.TotalCells);
                }

                if (_secureCellsLabel != null)
                {
                    _secureCellsLabel.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} / {1} ZELLEN",
                        raid.SecureGrid.UsedCells,
                        raid.SecureGrid.TotalCells);
                }
            }

            RenderEquipmentSlots(raid, cfg);
            RenderHeaderWeightAndUse(raid, cfg);
            RenderSurvivalStats();
            RenderInspector(cfg);
            RenderFeedback();
        }

        private void RenderEquipmentSlots(ActiveRaidLoadout raid, ItemsAndLoadoutsConfig cfg)
        {
            if (_equipMeleeName != null)
            {
                bool hasMelee = raid != null && raid.HasMeleeWeapon;
                string meleeId = hasMelee ? raid.MeleeWeaponId : string.Empty;
                _equipMeleeName.text = hasMelee ? cfg.GetDisplayName(meleeId) : "Keine Nahkampfwaffe";
                if (_equipMeleeIcon != null)
                {
                    Texture2D tex = hasMelee ? ResolveIcon(meleeId, ItemCategory.MeleeWeapon) : null;
                    _equipMeleeIcon.style.backgroundImage = tex != null ? new StyleBackground(tex) : StyleKeyword.None;
                }
                if (_equipMeleeHint != null)
                {
                    _equipMeleeHint.text = hasMelee ? "Ziehen zum Tauschen" : "Waffe hierher ziehen";
                }
            }

            bool hasGun = raid != null && raid.HasFirearm;
            WeaponAttachmentFlags mods = hasGun ? raid.FirearmAttachments : WeaponAttachmentFlags.None;

            if (_equipFirearmName != null)
            {
                string gunId = hasGun ? raid.FirearmWeaponId : string.Empty;
                _equipFirearmName.text = hasGun ? cfg.GetDisplayName(gunId) : "Keine Schusswaffe";
                if (_equipFirearmIcon != null)
                {
                    Texture2D tex = hasGun ? ResolveIcon(gunId, ItemCategory.Firearm) : null;
                    _equipFirearmIcon.style.backgroundImage = tex != null ? new StyleBackground(tex) : StyleKeyword.None;
                }
            }

            RenderEquippedFirearmModBadges(mods);

            if (_equipFirearmMag != null)
            {
                if (!hasGun)
                {
                    _equipFirearmMag.text = "—";
                }
                else if (_combat != null && _combat.HasFirearm)
                {
                    _equipFirearmMag.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} / {1}",
                        _combat.AmmoInMagazine,
                        _combat.ActiveFirearmMagazineCapacity);
                }
                else
                {
                    _equipFirearmMag.text = "— / —";
                }
            }

            if (_equipFirearmMeta != null)
            {
                if (!hasGun)
                {
                    _equipFirearmMeta.text = "LEER";
                }
                else
                {
                    _equipFirearmMeta.text = WeaponUiFormatter.GetCaliberLabel(raid.AmmoItemId);
                }
            }
        }

        private void EnsureGridCellsBuilt(InventoryGrid grid, bool isSecure)
        {
            VisualElement frame = isSecure ? _secureGridFrame : _backpackGridFrame;
            VisualElement cellsLayer = isSecure ? _secureCellsLayer : _backpackCellsLayer;
            if (frame == null || cellsLayer == null || grid == null)
            {
                return;
            }

            bool alreadyBuilt = isSecure
                ? (_secureCellsBuilt && _builtSecW == grid.Width && _builtSecH == grid.Height)
                : (_backpackCellsBuilt && _builtBpW == grid.Width && _builtBpH == grid.Height);
            if (alreadyBuilt)
            {
                return;
            }

            frame.style.width = grid.Width * CellPixelSize;
            frame.style.height = grid.Height * CellPixelSize;
            cellsLayer.Clear();

            string prefix = isSecure ? "sec-cell" : "bp-cell";
            for (int y = 0; y < grid.Height; y++)
            {
                for (int x = 0; x < grid.Width; x++)
                {
                    int cx = x;
                    int cy = y;
                    bool targetSecure = isSecure;
                    var cellBtn = new Button(() => HandleCellClicked(targetSecure, cx, cy));
                    cellBtn.name = string.Format(CultureInfo.InvariantCulture, "{0}-{1}-{2}", prefix, x, y);
                    cellBtn.AddToClassList("inv-grid-cell");
                    cellBtn.style.left = x * CellPixelSize;
                    cellBtn.style.top = y * CellPixelSize;
                    cellBtn.style.width = CellPixelSize;
                    cellBtn.style.height = CellPixelSize;
                    cellsLayer.Add(cellBtn);
                }
            }

            if (isSecure)
            {
                _secureCellsBuilt = true;
                _builtSecW = grid.Width;
                _builtSecH = grid.Height;
            }
            else
            {
                _backpackCellsBuilt = true;
                _builtBpW = grid.Width;
                _builtBpH = grid.Height;
            }
        }

        private void RenderGridItems(InventoryGrid grid, VisualElement itemsLayer, ItemsAndLoadoutsConfig cfg, bool isSecure)
        {
            if (itemsLayer == null || grid == null)
            {
                return;
            }

            itemsLayer.Clear();
            IReadOnlyList<GridItemPlacement> placements = grid.Placements;
            string prefix = isSecure ? "grid-item-sec-" : "grid-item-bp-";

            for (int i = 0; i < placements.Count; i++)
            {
                GridItemPlacement p = placements[i];
                bool hasDef = cfg.TryGetItem(p.ItemId, out ItemDefinition def);
                ItemCategory cat = hasDef ? def.Category : ItemCategory.Loot;
                bool isSelected = string.Equals(p.InstanceId, _selectedInstanceId, StringComparison.Ordinal) &&
                                  isSecure == _selectedInSecure;

                string capturedId = p.InstanceId;
                bool capturedSec = isSecure;
                string capturedItemId = p.ItemId;
                int capturedQty = p.Quantity;
                int capturedBaseW = p.BaseWidth;
                int capturedBaseH = p.BaseHeight;
                bool capturedRot = p.IsRotated;
                int capturedW = p.Width;
                int capturedH = p.Height;

                var tile = new Button(() =>
                {
                    if (_suppressNextTileClick)
                    {
                        _suppressNextTileClick = false;
                        return;
                    }

                    if (!string.IsNullOrEmpty(_selectedInstanceId) &&
                        !(string.Equals(_selectedInstanceId, capturedId, StringComparison.Ordinal) && _selectedInSecure == capturedSec))
                    {
                        GridItemPlacement currentSel = GetSelectedPlacement();
                        if (currentSel != null &&
                            string.Equals(currentSel.ItemId, p.ItemId, StringComparison.Ordinal) &&
                            hasDef && def.MaxStack > 1 && p.Quantity < def.MaxStack)
                        {
                            HandleCellClicked(capturedSec, p.X, p.Y);
                            return;
                        }
                    }

                    SelectItem(capturedId, capturedSec);
                });

                tile.RegisterCallback<PointerDownEvent>(evt =>
                {
                    if (evt.button != 0)
                    {
                        return;
                    }

                    Vector2 localPos = evt.localPosition;
                    int grabX = Mathf.Clamp(Mathf.FloorToInt(localPos.x / CellPixelSize), 0, Math.Max(0, capturedW - 1));
                    int grabY = Mathf.Clamp(Mathf.FloorToInt(localPos.y / CellPixelSize), 0, Math.Max(0, capturedH - 1));
                    BeginPendingDrag(
                        evt.pointerId,
                        evt.position,
                        tile,
                        capturedId,
                        capturedItemId,
                        capturedQty,
                        capturedSec,
                        capturedBaseW,
                        capturedBaseH,
                        capturedRot,
                        grabX,
                        grabY);
                }, TrickleDown.TrickleDown);

                tile.name = prefix + p.InstanceId;
                tile.AddToClassList("inv-item-tile");
                string catClass = GetTileCategoryClass(cat);
                if (!string.IsNullOrEmpty(catClass))
                {
                    tile.AddToClassList(catClass);
                }

                if (isSelected)
                {
                    tile.AddToClassList("inv-item-tile-selected");
                }

                tile.style.left = (p.X * CellPixelSize) + 2;
                tile.style.top = (p.Y * CellPixelSize) + 2;
                tile.style.width = (p.Width * CellPixelSize) - 4;
                tile.style.height = (p.Height * CellPixelSize) - 4;

                var iconEl = new VisualElement();
                iconEl.AddToClassList("inv-tile-icon");
                iconEl.pickingMode = PickingMode.Ignore;
                Texture2D iconTex = ResolveIcon(p.ItemId, cat);
                if (iconTex != null)
                {
                    iconEl.style.backgroundImage = new StyleBackground(iconTex);
                }

                var shortName = new Label(GetCompactTileLabel(p.ItemId, hasDef ? def.DisplayName : p.ItemId, p.Width, p.Height));
                shortName.AddToClassList("inv-tile-name");
                shortName.pickingMode = PickingMode.Ignore;

                tile.Add(iconEl);
                tile.Add(shortName);

                string hotkeyBadge = GetTileHotkeyBadge(p.ItemId);
                if (!string.IsNullOrEmpty(hotkeyBadge) && p.IsRotated)
                {
                    var cornerBl = new VisualElement();
                    cornerBl.AddToClassList("inv-tile-corners-bl");
                    cornerBl.pickingMode = PickingMode.Ignore;

                    var hk = new Label(hotkeyBadge);
                    hk.AddToClassList("inv-tile-hotkey");
                    hk.pickingMode = PickingMode.Ignore;

                    var rot = new Label("R");
                    rot.AddToClassList("inv-tile-rot");
                    rot.pickingMode = PickingMode.Ignore;

                    cornerBl.Add(hk);
                    cornerBl.Add(rot);
                    tile.Add(cornerBl);
                }
                else if (!string.IsNullOrEmpty(hotkeyBadge))
                {
                    var cornerBl = new VisualElement();
                    cornerBl.AddToClassList("inv-tile-corners-bl");
                    cornerBl.pickingMode = PickingMode.Ignore;

                    var hk = new Label(hotkeyBadge);
                    hk.AddToClassList("inv-tile-hotkey");
                    hk.pickingMode = PickingMode.Ignore;
                    cornerBl.Add(hk);
                    tile.Add(cornerBl);
                }
                else if (p.IsRotated)
                {
                    var rot = new Label("R");
                    rot.AddToClassList("inv-tile-rot");
                    rot.AddToClassList("inv-tile-rot-abs");
                    rot.pickingMode = PickingMode.Ignore;
                    tile.Add(rot);
                }

                if (p.Quantity > 1)
                {
                    var qty = new Label(string.Format(CultureInfo.InvariantCulture, "x{0}", p.Quantity));
                    qty.AddToClassList("inv-tile-qty");
                    qty.pickingMode = PickingMode.Ignore;
                    tile.Add(qty);
                }

                if (p.Attachments != WeaponAttachmentFlags.None)
                {
                    var modTag = new Label(p.Width >= 2 ? WeaponUiFormatter.FormatAttachmentBadgesSummary(p.Attachments) : "MOD");
                    modTag.name = "inv-tile-mods-" + p.InstanceId;
                    modTag.AddToClassList("inv-mod-badge");
                    modTag.style.position = Position.Absolute;
                    modTag.style.right = 2;
                    modTag.style.top = 2;
                    modTag.style.marginRight = 0;
                    modTag.style.fontSize = 8;
                    modTag.pickingMode = PickingMode.Ignore;
                    tile.Add(modTag);
                }

                if (hasDef && def.IsRaidOnlyItem)
                {
                    var raidOnlyBadge = new Label("NUR IN-RAID");
                    raidOnlyBadge.name = "inv-raid-only-badge-" + p.InstanceId;
                    raidOnlyBadge.AddToClassList("inv-item-raid-only-badge");
                    raidOnlyBadge.pickingMode = PickingMode.Ignore;
                    tile.Add(raidOnlyBadge);
                }

                itemsLayer.Add(tile);
            }
        }

        private void RenderHeaderWeightAndUse(ActiveRaidLoadout raid, ItemsAndLoadoutsConfig cfg)
        {
            if (_weightPill != null)
            {
                float weightKg = _survival != null
                    ? _survival.CurrentCarryWeightKg
                    : (raid != null ? raid.ComputeTotalCarriedWeightKg(cfg) : 0f);
                EncumbranceLevel level = _survival != null ? _survival.WeightLevel : EncumbranceLevel.Light;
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
                bool usingItem = _survival != null && _survival.IsUsingItem;
                SetVisible(_usePill, usingItem);
                if (usingItem)
                {
                    string name = cfg.GetDisplayName(_survival.UsingItemId);
                    _usePill.text = string.Format(CultureInfo.InvariantCulture, "ANWENDUNG: {0} ({1:0.0}s)", name, _survival.UseRemainingSeconds);
                }
            }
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

            float hunger = _survival != null ? _survival.HungerPercent : 100f;
            int hungerSev = _survival != null ? (int)_survival.HungerLevel : 0;
            if (_statHunger != null)
            {
                _statHunger.text = string.Format(CultureInfo.InvariantCulture, "{0:0}%", hunger);
                ApplySeverityClass(_statHunger, hungerSev);
            }
            UpdateMiniBar(_barHungerFill, hunger, hungerSev);

            float thirst = _survival != null ? _survival.ThirstPercent : 100f;
            int thirstSev = _survival != null ? (int)_survival.ThirstLevel : 0;
            if (_statThirst != null)
            {
                _statThirst.text = string.Format(CultureInfo.InvariantCulture, "{0:0}%", thirst);
                ApplySeverityClass(_statThirst, thirstSev);
            }
            UpdateMiniBar(_barThirstFill, thirst, thirstSev);

            if (_statBleed != null)
            {
                int stacks = _survival != null ? _survival.BleedStacks : 0;
                _statBleed.text = stacks >= 2 ? "SCHWERE BLUTUNG" : (stacks == 1 ? "AKTIV ([B] VERBAND)" : "KEINE");
                ApplySeverityClass(_statBleed, stacks > 0 ? 2 : 0);
            }

            if (_statInfection != null)
            {
                bool inf = _infection != null && _infection.IsInfected;
                if (!inf)
                {
                    _statInfection.text = "SAUBER";
                    ApplySeverityClass(_statInfection, 0);
                }
                else
                {
                    int mins = (int)(_infection.RemainingSeconds / 60.0);
                    int secs = (int)(_infection.RemainingSeconds % 60.0);
                    _statInfection.text = string.Format(CultureInfo.InvariantCulture, "AKTIV ({0:00}:{1:00})", mins, secs);
                    ApplySeverityClass(_statInfection, _infection.Stage == InfectionStage.InfectedCritical ? 2 : 1);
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

        private void RenderInspector(ItemsAndLoadoutsConfig cfg)
        {
            GridItemPlacement sel = GetSelectedPlacement();
            bool hasSelection = sel != null && cfg.TryGetItem(sel.ItemId, out _);

            if (!hasSelection)
            {
                if (_inspectIcon != null) _inspectIcon.style.backgroundImage = StyleKeyword.None;
                if (_inspectName != null) _inspectName.text = "Kein Gegenstand gewählt";
                if (_inspectCategory != null) _inspectCategory.text = "Wähle ein Item im Raster";
                if (_inspectSize != null) _inspectSize.text = "—";
                if (_inspectWeight != null) _inspectWeight.text = "—";
                if (_inspectValue != null) _inspectValue.text = "—";
                if (_inspectDescription != null) _inspectDescription.text = "Klicke auf einen Gegenstand im Rucksack oder Secure Container, um ihn zu benutzen, zu drehen [R], zu verschieben oder abzulegen.";
                _inspectEffect?.RemoveFromClassList("inv-inspect-effect-raid-only");
                SetVisible(_inspectEffect, false);

                if (_btnUse != null) { _btnUse.SetEnabled(false); _btnUse.text = "BENUTZEN"; _btnUse.RemoveFromClassList("inv-action-equip"); }
                if (_btnRotate != null) _btnRotate.SetEnabled(false);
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
                string where = _selectedInSecure ? "SECURE CONTAINER" : "RUCKSACK";
                _inspectCategory.text = string.Format(CultureInfo.InvariantCulture, "{0} · {1}", GetCategoryLabelDe(selectedDef.Category), where);
            }

            if (_inspectSize != null)
            {
                _inspectSize.text = sel.IsRotated
                    ? string.Format(CultureInfo.InvariantCulture, "{0}×{1} (R)", sel.Width, sel.Height)
                    : string.Format(CultureInfo.InvariantCulture, "{0}×{1}", sel.Width, sel.Height);
            }

            if (_inspectWeight != null)
            {
                float stackKg = selectedDef.WeightKg * sel.Quantity;
                if (sel.Attachments != WeaponAttachmentFlags.None)
                {
                    WeaponCatalogConfig wCat = _session != null && _session.WeaponCatalog != null
                        ? _session.WeaponCatalog
                        : WeaponCatalogConfig.Default();
                    stackKg += wCat.GetAttachmentWeightKg(sel.Attachments, cfg);
                }

                _inspectWeight.text = string.Format(CultureInfo.InvariantCulture, "{0:0.00} kg", stackKg);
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

            if (_btnUse != null)
            {
                _btnUse.RemoveFromClassList("inv-action-equip");
                bool isWeapon = selectedDef.Category == ItemCategory.MeleeWeapon || selectedDef.Category == ItemCategory.Firearm;
                if (isWeapon)
                {
                    ActiveRaidLoadout raid = _session != null ? _session.CurrentRaid : null;
                    bool hasSlotWeapon = selectedDef.Category == ItemCategory.Firearm
                        ? (raid != null && raid.HasFirearm)
                        : (raid != null && raid.HasMeleeWeapon);
                    _btnUse.SetEnabled(true);
                    _btnUse.text = hasSlotWeapon ? "AUSRÜSTEN / TAUSCHEN" : "AUSRÜSTEN";
                    _btnUse.AddToClassList("inv-action-equip");
                }
                else
                {
                    bool canUse = selectedDef.IsUsableInRaid && (_survival == null || !_survival.IsUsingItem);
                    _btnUse.SetEnabled(canUse);
                    _btnUse.text = selectedDef.IsUsableInRaid
                        ? string.Format(CultureInfo.InvariantCulture, "BENUTZEN ({0:0.0}s)", selectedDef.UseDurationSeconds)
                        : "NICHT BENUTZBAR";
                }
            }

            if (_btnRotate != null) _btnRotate.SetEnabled(true);

            if (_btnTransfer != null)
            {
                bool blockedRaidOnly = !_selectedInSecure && selectedDef.IsRaidOnlyItem;
                _btnTransfer.SetEnabled(!blockedRaidOnly);
                _btnTransfer.text = _selectedInSecure
                    ? "→ RUCKSACK"
                    : (blockedRaidOnly ? "NUR IN-RAID" : "→ SECURE");
            }

            if (_btnSplit != null)
            {
                bool canSplit = sel.Quantity >= 2;
                _btnSplit.SetEnabled(canSplit);
                if (canSplit)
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

            if (_btnDrop != null) _btnDrop.SetEnabled(true);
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
            if (string.IsNullOrEmpty(_selectedInstanceId) || _session == null || _session.CurrentRaid == null)
            {
                _selectedInstanceId = string.Empty;
                return;
            }

            InventoryGrid grid = _selectedInSecure ? _session.CurrentRaid.SecureGrid : _session.CurrentRaid.BackpackGrid;
            if (grid.FindByInstanceId(_selectedInstanceId) == null)
            {
                _selectedInstanceId = string.Empty;
            }
        }

        private GridItemPlacement GetSelectedPlacement()
        {
            if (string.IsNullOrEmpty(_selectedInstanceId) || _session == null || _session.CurrentRaid == null)
            {
                return null;
            }

            InventoryGrid grid = _selectedInSecure ? _session.CurrentRaid.SecureGrid : _session.CurrentRaid.BackpackGrid;
            return grid.FindByInstanceId(_selectedInstanceId);
        }

        private int CurrentDragWidth => _dragRotated ? _dragBaseH : _dragBaseW;
        private int CurrentDragHeight => _dragRotated ? _dragBaseW : _dragBaseH;

        private void BeginPendingDrag(
            int pointerId,
            Vector2 panelPos,
            VisualElement sourceTile,
            string instanceId,
            string itemId,
            int quantity,
            bool sourceInSecure,
            int baseW,
            int baseH,
            bool rotated,
            int grabCellX,
            int grabCellY)
        {
            CancelActiveDrag();
            _dragPending = true;
            _dragActive = false;
            _dragPointerId = pointerId;
            _dragStartPanelPos = panelPos;
            _dragLastPanelPos = panelPos;
            _dragSourceTile = sourceTile;
            _dragInstanceId = instanceId ?? string.Empty;
            _dragItemId = itemId ?? string.Empty;
            _dragQuantity = quantity;
            _dragSourceInSecure = sourceInSecure;
            _dragBaseW = Math.Max(1, baseW);
            _dragBaseH = Math.Max(1, baseH);
            _dragRotated = rotated;
            _dragGrabCellX = grabCellX;
            _dragGrabCellY = grabCellY;
        }

        private void OnBackdropPointerMove(PointerMoveEvent evt)
        {
            if ((!_dragPending && !_dragActive) || evt.pointerId != _dragPointerId)
            {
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

            if (_backdrop != null && _backdrop.HasPointerCapture(_dragPointerId))
            {
                _backdrop.ReleasePointer(_dragPointerId);
            }

            if (!_dragActive)
            {
                _dragPending = false;
                _dragPointerId = -1;
                return;
            }

            _dragLastPanelPos = evt.position;
            UpdateDragGhostAndDropPreview(evt.position);
            bool splitHalf = (evt.ctrlKey || evt.shiftKey) && _dragQuantity >= 2;
            CommitActiveDragDrop(splitHalf);
        }

        private void OnBackdropPointerCancel(PointerCancelEvent evt)
        {
            if ((_dragPending || _dragActive) && evt.pointerId == _dragPointerId)
            {
                CancelActiveDrag();
            }
        }

        private void OnBackdropKeyDown(KeyDownEvent evt)
        {
            if (_dragActive && evt.keyCode == KeyCode.R)
            {
                ToggleLiveDragRotation();
                evt.StopPropagation();
            }
            else if (_dragActive && evt.keyCode == KeyCode.Escape)
            {
                CancelActiveDrag();
                evt.StopPropagation();
            }
        }

        private void ToggleLiveDragRotation()
        {
            if (!_dragActive)
            {
                return;
            }

            _dragRotated = !_dragRotated;
            int newW = CurrentDragWidth;
            int newH = CurrentDragHeight;
            _dragGrabCellX = Mathf.Clamp(_dragGrabCellX, 0, Math.Max(0, newW - 1));
            _dragGrabCellY = Mathf.Clamp(_dragGrabCellY, 0, Math.Max(0, newH - 1));
            RefreshDragGhostGeometry();
            UpdateDragGhostAndDropPreview(_dragLastPanelPos);
        }

        private void ActivateDragVisuals(int pointerId)
        {
            _dragPending = false;
            _dragActive = true;
            _suppressNextTileClick = true;

            if (_backdrop != null && pointerId >= 0)
            {
                _backdrop.CapturePointer(pointerId);
            }

            _selectedInstanceId = _dragInstanceId;
            _selectedInSecure = _dragSourceInSecure;
            ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            RenderInspector(cfg);

            if (_dragSourceTile != null)
            {
                _dragSourceTile.AddToClassList("inv-item-tile-dragging");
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
                    _dragGhostName.text = GetCompactTileLabel(_dragItemId, hasDef ? def.DisplayName : _dragItemId, CurrentDragWidth, CurrentDragHeight);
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

                RefreshDragGhostGeometry();
                SetVisible(_dragGhost, true);
            }
        }

        private void RefreshDragGhostGeometry()
        {
            if (_dragGhost == null)
            {
                return;
            }

            int w = CurrentDragWidth;
            int h = CurrentDragHeight;
            _dragGhost.style.width = (w * CellPixelSize) - 4;
            _dragGhost.style.height = (h * CellPixelSize) - 4;
            SetVisible(_dragGhostRot, _dragRotated);
            if (_dragGhostName != null)
            {
                ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
                _dragGhostName.text = GetCompactTileLabel(_dragItemId, cfg.GetDisplayName(_dragItemId), w, h);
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
                float ghostLeft = (panelPos.x - backdropB.xMin) - ((_dragGrabCellX + 0.5f) * CellPixelSize);
                float ghostTop = (panelPos.y - backdropB.yMin) - ((_dragGrabCellY + 0.5f) * CellPixelSize);
                _dragGhost.style.left = ghostLeft;
                _dragGhost.style.top = ghostTop;
            }

            EvaluateDropTargetAtPanelPos(panelPos);
            RenderDropPreviewVisuals();
        }

        private void EvaluateDropTargetAtPanelPos(Vector2 panelPos)
        {
            _dragHoverTarget = DragTargetKind.None;
            _dragHoverValid = false;
            _dragHoverIsMerge = false;
            _dragHoverTargetX = 0;
            _dragHoverTargetY = 0;

            ActiveRaidLoadout raid = _session != null ? _session.CurrentRaid : null;
            ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            if (raid == null)
            {
                return;
            }

            cfg.TryGetItem(_dragItemId, out ItemDefinition draggedDef);

            if (_equipMeleeSlot != null && _equipMeleeSlot.worldBound.Contains(panelPos))
            {
                _dragHoverTarget = DragTargetKind.EquipMeleeSlot;
                _dragHoverValid = draggedDef != null && draggedDef.Category == ItemCategory.MeleeWeapon;
                return;
            }

            if (_equipFirearmSlot != null && _equipFirearmSlot.worldBound.Contains(panelPos))
            {
                _dragHoverTarget = DragTargetKind.EquipFirearmSlot;
                _dragHoverValid = draggedDef != null && draggedDef.Category == ItemCategory.Firearm;
                return;
            }

            if (_backpackGridFrame != null && _backpackGridFrame.worldBound.Contains(panelPos))
            {
                EvaluateGridDropTarget(raid, cfg, draggedDef, isTargetSecure: false, _backpackGridFrame.worldBound, panelPos);
                return;
            }

            if (_secureGridFrame != null && _secureGridFrame.worldBound.Contains(panelPos))
            {
                EvaluateGridDropTarget(raid, cfg, draggedDef, isTargetSecure: true, _secureGridFrame.worldBound, panelPos);
            }
        }

        private void EvaluateGridDropTarget(
            ActiveRaidLoadout raid,
            ItemsAndLoadoutsConfig cfg,
            ItemDefinition draggedDef,
            bool isTargetSecure,
            Rect frameBounds,
            Vector2 panelPos)
        {
            InventoryGrid targetGrid = isTargetSecure ? raid.SecureGrid : raid.BackpackGrid;
            if (targetGrid == null)
            {
                return;
            }

            _dragHoverTarget = isTargetSecure ? DragTargetKind.SecureGrid : DragTargetKind.BackpackGrid;
            int hoverX = Mathf.Clamp(Mathf.FloorToInt((panelPos.x - frameBounds.xMin) / CellPixelSize), 0, targetGrid.Width - 1);
            int hoverY = Mathf.Clamp(Mathf.FloorToInt((panelPos.y - frameBounds.yMin) / CellPixelSize), 0, targetGrid.Height - 1);

            bool sameGrid = isTargetSecure == _dragSourceInSecure;

            GridItemPlacement occupant = targetGrid.GetItemAtCell(hoverX, hoverY);
            if (occupant != null &&
                !(sameGrid && string.Equals(occupant.InstanceId, _dragInstanceId, StringComparison.Ordinal)) &&
                string.Equals(occupant.ItemId, _dragItemId, StringComparison.Ordinal) &&
                draggedDef != null && draggedDef.MaxStack > 1 &&
                occupant.Quantity < draggedDef.MaxStack)
            {
                bool secureAllowed = !isTargetSecure || sameGrid || ((draggedDef == null || !draggedDef.IsRaidOnlyItem) && raid.SecureContainer.CanAdd(_dragItemId, _dragQuantity));
                _dragHoverTargetX = occupant.X;
                _dragHoverTargetY = occupant.Y;
                _dragHoverIsMerge = true;
                _dragHoverValid = secureAllowed;
                return;
            }

            int targetX = hoverX - _dragGrabCellX;
            int targetY = hoverY - _dragGrabCellY;
            int w = CurrentDragWidth;
            int h = CurrentDragHeight;

            bool fitsRect = targetGrid.CanPlaceRect(targetX, targetY, w, h, ignoreInstanceId: sameGrid ? _dragInstanceId : null);
            bool secureCapOk = !isTargetSecure || sameGrid || ((draggedDef == null || !draggedDef.IsRaidOnlyItem) && raid.SecureContainer.CanAdd(_dragItemId, _dragQuantity));

            _dragHoverTargetX = targetX;
            _dragHoverTargetY = targetY;
            _dragHoverIsMerge = false;
            _dragHoverValid = fitsRect && secureCapOk;
        }

        private void RenderDropPreviewVisuals()
        {
            ClearSlotDropHighlights();
            SetVisible(_backpackDropPreview, false);
            SetVisible(_secureDropPreview, false);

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

            bool isSec = _dragHoverTarget == DragTargetKind.SecureGrid;
            VisualElement preview = isSec ? _secureDropPreview : _backpackDropPreview;
            ActiveRaidLoadout raid = _session != null ? _session.CurrentRaid : null;
            InventoryGrid grid = raid != null ? (isSec ? raid.SecureGrid : raid.BackpackGrid) : null;
            if (preview == null || grid == null)
            {
                return;
            }

            int px = Mathf.Clamp(_dragHoverTargetX, 0, Math.Max(0, grid.Width - 1));
            int py = Mathf.Clamp(_dragHoverTargetY, 0, Math.Max(0, grid.Height - 1));
            int pw = _dragHoverIsMerge ? 1 : CurrentDragWidth;
            int ph = _dragHoverIsMerge ? 1 : CurrentDragHeight;
            int clampedW = Mathf.Clamp(pw, 1, Math.Max(1, grid.Width - px));
            int clampedH = Mathf.Clamp(ph, 1, Math.Max(1, grid.Height - py));

            preview.style.left = (px * CellPixelSize) + 1;
            preview.style.top = (py * CellPixelSize) + 1;
            preview.style.width = (clampedW * CellPixelSize) - 2;
            preview.style.height = (clampedH * CellPixelSize) - 2;
            preview.RemoveFromClassList("inv-drop-preview-valid");
            preview.RemoveFromClassList("inv-drop-preview-invalid");
            preview.AddToClassList(_dragHoverValid ? "inv-drop-preview-valid" : "inv-drop-preview-invalid");
            SetVisible(preview, true);
        }

        private void CommitActiveDragDrop(bool splitHalfRequested = false)
        {
            DragTargetKind target = _dragHoverTarget;
            bool valid = _dragHoverValid;
            string instId = _dragInstanceId;
            string draggedItemId = _dragItemId;
            bool srcSecure = _dragSourceInSecure;
            int tx = _dragHoverTargetX;
            int ty = _dragHoverTargetY;
            bool rot = _dragRotated;
            int qty = _dragQuantity;

            CancelActiveDrag();

            if (!valid || string.IsNullOrEmpty(instId))
            {
                if (!valid && target == DragTargetKind.SecureGrid && !srcSecure && !string.IsNullOrEmpty(draggedItemId))
                {
                    ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
                    if (cfg.TryGetItem(draggedItemId, out ItemDefinition draggedDef) && draggedDef.IsRaidOnlyItem)
                    {
                        SetFeedback("Nur In-Raid — kann nicht im Secure Container verstaut werden!");
                    }
                }

                return;
            }

            if (target == DragTargetKind.EquipMeleeSlot || target == DragTargetKind.EquipFirearmSlot)
            {
                EquipWeaponRequested?.Invoke(instId, srcSecure);
                return;
            }

            if (target == DragTargetKind.BackpackGrid || target == DragTargetKind.SecureGrid)
            {
                bool destSecure = target == DragTargetKind.SecureGrid;
                if (splitHalfRequested && qty >= 2)
                {
                    SplitItemRequested?.Invoke(srcSecure, instId, tx, ty, rot, destSecure);
                }
                else if (destSecure == srcSecure)
                {
                    MoveItemRequested?.Invoke(destSecure, instId, tx, ty, rot);
                }
                else
                {
                    TransferItemRequested?.Invoke(instId, srcSecure, tx, ty, rot);
                }
            }
        }

        private void CancelActiveDrag()
        {
            if (_backdrop != null && _dragPointerId >= 0 && _backdrop.HasPointerCapture(_dragPointerId))
            {
                _backdrop.ReleasePointer(_dragPointerId);
            }

            if (_dragSourceTile != null)
            {
                _dragSourceTile.RemoveFromClassList("inv-item-tile-dragging");
                _dragSourceTile = null;
            }

            _dragPending = false;
            _dragActive = false;
            _dragPointerId = -1;
            _dragHoverTarget = DragTargetKind.None;
            _dragHoverValid = false;
            _dragHoverIsMerge = false;

            SetVisible(_dragGhost, false);
            SetVisible(_backpackDropPreview, false);
            SetVisible(_secureDropPreview, false);
            ClearSlotDropHighlights();
        }

        private void ClearSlotDropHighlights()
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

        private static string GetTileCategoryClass(ItemCategory cat)
        {
            return cat switch
            {
                ItemCategory.Medical => "inv-tile-cat-med",
                ItemCategory.Antidote => "inv-tile-cat-antidote",
                ItemCategory.Consumable => "inv-tile-cat-consumable",
                ItemCategory.Ammo => "inv-tile-cat-ammo",
                ItemCategory.MeleeWeapon => "inv-tile-cat-weapon",
                ItemCategory.Firearm => "inv-tile-cat-weapon",
                ItemCategory.WeaponAttachment => "inv-tile-cat-mod",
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

        public static string GetCompactTileLabel(string itemId, string displayName, int tileWidthCells, int tileHeightCells = 1)
        {
            bool wide = tileWidthCells >= 2;
            bool extraWide = tileWidthCells >= 3;

            switch (itemId)
            {
                case "melee_crowbar": return wide ? "Brechstange" : "Stange";
                case "melee_combat_knife": return "Messer";
                case "melee_police_baton": return wide ? "Schlagstock" : "Schlagst.";
                case "melee_machete": return "Machete";
                case "melee_pipe_wrench": return wide ? "Rohrzange" : "Rohrz.";
                case "melee_baseball_bat": return "Schläger";
                case "melee_fire_axe": return extraWide ? "Feueraxt" : "Axt";
                case "melee_sledgehammer": return extraWide ? "Vorschlagh." : "V-Hammer";
                case "gun_pistol_9mm": return wide ? "9mm Pistole" : "Pistole";
                case "gun_smg_9mm": return wide ? "9mm MP" : "MP";
                case "gun_shotgun_12g": return extraWide ? "12G Flinte" : (wide ? "12G Pump" : "12G");
                case "gun_carbine_556": return extraWide ? "5.56 Kar." : "5.56";
                case "gun_dmr_sks": return extraWide ? "7.62 SKS" : "SKS";
                case "gun_sniper_308": return extraWide ? ".308 AWP" : "AWP";
                case "ammo_9mm": return "9mm";
                case "ammo_12g": return "12G";
                case "ammo_556": return "5.56";
                case "ammo_762": return "7.62";
                case "ammo_308": return ".308";
                case "mod_suppressor": return "SD";
                case "mod_muzzle_brake": return "Bremse";
                case "mod_red_dot": return "Optik";
                case "mod_scope_3x": return "3× ZF";
                case "mod_scope_6x": return "6× ZF";
                case "mod_extended_mag": return "Mag+";
                case "mod_quick_mag": return "S-Mag";
                case "mod_tactical_light": return "Licht";
                case "mod_laser_sight": return "Laser";
                case "mod_vertical_grip": return "Griff";
                case "mod_bipod": return "Zweibein";
                case "mod_tactical_stock": return "Schaft";
                case "med_antidote": return "Antidot";
                case "med_bandage": return "Verband";
                case "loot_med_kit": return wide ? "Medkit" : "Med";
                case "loot_electronics": return wide ? "Elektronik" : "Elektr.";
                case "loot_canned_food": return "Konserve";
                case "loot_water_bottle": return wide ? "Wasserfl." : "Wasser";
                case "loot_scrap_metal": return "Schrott";
                case "loot_med_supplies": return "Chem.";
                case "loot_vehicle_parts": return wide ? "KFZ-Teile" : "KFZ";
                case "loot_fuel_canister": return wide ? "Kanister" : "Sprit";
                case "key_raider_outpost": return wide ? "Außenposten" : "Schlüssel";
            }

            if (string.IsNullOrWhiteSpace(displayName))
            {
                return "?";
            }

            int maxChars = extraWide ? 14 : (wide ? 11 : 8);
            if (displayName.Length <= maxChars)
            {
                return displayName;
            }

            int cut = displayName.LastIndexOf(' ', maxChars);
            if (cut >= 3)
            {
                return displayName.Substring(0, cut);
            }

            return displayName.Substring(0, maxChars - 1) + "…";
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

            if (_equipFirearmModsRow == null)
            {
                return;
            }

            WeaponAttachmentFlags extraFlags = mods & (WeaponAttachmentFlags.UnderbarrelSlotMask | WeaponAttachmentFlags.StockSlotMask);
            if (_hasRenderedEquipExtraModBadges && _lastRenderedEquipModFlags == extraFlags)
            {
                return;
            }

            _hasRenderedEquipExtraModBadges = true;
            _lastRenderedEquipModFlags = extraFlags;

            for (int i = _equipFirearmModsRow.childCount - 1; i >= 0; i--)
            {
                VisualElement child = _equipFirearmModsRow[i];
                if (child != null && child.ClassListContains("inv-mod-badge-dyn"))
                {
                    _equipFirearmModsRow.RemoveAt(i);
                }
            }

            if (extraFlags == WeaponAttachmentFlags.None)
            {
                return;
            }

            WeaponAttachmentFlags[] singleFlags = WeaponCatalogConfig.GetSingleFlags();
            for (int i = 0; i < singleFlags.Length; i++)
            {
                WeaponAttachmentFlags flag = singleFlags[i];
                if ((extraFlags & flag) == 0)
                {
                    continue;
                }

                string tag = WeaponUiFormatter.GetAttachmentBadgeTag(flag);
                if (string.IsNullOrEmpty(tag))
                {
                    continue;
                }

                var badge = new Label(tag);
                badge.name = "inv-equip-mod-dyn-" + flag;
                badge.AddToClassList("inv-mod-badge");
                badge.AddToClassList("inv-mod-badge-dyn");
                badge.pickingMode = PickingMode.Ignore;
                _equipFirearmModsRow.Add(badge);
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
