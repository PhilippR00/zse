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
    /// Thin presentation layer: reads Core.Simulation grids & survival state, emits clean user intents.
    /// Zero static mutable state (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class RaidInventoryOverlayController : MonoBehaviour
    {
        private const int CellPixelSize = 58;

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

        private PanelRenderer _panelRenderer;
        private int _lastReloadVersion = -1;

        private VisualElement _backdrop;
        private Label _weightPill;
        private Label _usePill;
        private Button _closeButton;

        private Label _backpackCellsLabel;
        private VisualElement _backpackGridFrame;
        private VisualElement _backpackCellsLayer;
        private VisualElement _backpackItemsLayer;

        private Label _secureCellsLabel;
        private VisualElement _secureGridFrame;
        private VisualElement _secureCellsLayer;
        private VisualElement _secureItemsLayer;

        private Label _statHp;
        private Label _statHunger;
        private Label _statThirst;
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

        public VisualElement Root { get; private set; }
        public bool IsOpen => _isOpen;
        public string SelectedInstanceId => _selectedInstanceId;
        public bool SelectedInSecureContainer => _selectedInSecure;

        public event Action CloseRequested;
        public event Action<string, string, bool> UseItemRequested;
        public event Action<bool, string> RotateItemRequested;
        public event Action<bool, string, int, int, bool> MoveItemRequested;
        public event Action<string, bool, int?, int?, bool?> TransferItemRequested;
        public event Action<string, bool> DropItemRequested;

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
            if (!_isOpen || string.IsNullOrEmpty(_selectedInstanceId))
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

        /// <summary>
        /// Lightweight per-frame vitals refresh while the inventory overlay is open:
        /// updates header weight/use progress and survival labels WITHOUT rebuilding item DOM buttons.
        /// </summary>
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
            _backpackItemsLayer = Root.Q("inv-backpack-items-layer");

            _secureCellsLabel = Root.Q<Label>("inv-secure-cells");
            _secureGridFrame = Root.Q("inv-secure-grid-frame");
            _secureCellsLayer = Root.Q("inv-secure-cells-layer");
            _secureItemsLayer = Root.Q("inv-secure-items-layer");

            _statHp = Root.Q<Label>("inv-stat-hp");
            _statHunger = Root.Q<Label>("inv-stat-hunger");
            _statThirst = Root.Q<Label>("inv-stat-thirst");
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
            if (_btnDrop != null) _btnDrop.clicked += HandleDropClicked;
        }

        private void UnbindButtons()
        {
            if (_closeButton != null) _closeButton.clicked -= HandleCloseClicked;
            if (_btnUse != null) _btnUse.clicked -= HandleUseClicked;
            if (_btnRotate != null) _btnRotate.clicked -= HandleRotateClicked;
            if (_btnTransfer != null) _btnTransfer.clicked -= HandleTransferClicked;
            if (_btnDrop != null) _btnDrop.clicked -= HandleDropClicked;
        }

        private void HandleCloseClicked() => CloseRequested?.Invoke();

        private void HandleUseClicked()
        {
            GridItemPlacement sel = GetSelectedPlacement();
            if (sel != null)
            {
                UseItemRequested?.Invoke(sel.ItemId, sel.InstanceId, _selectedInSecure);
            }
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

            RenderHeaderWeightAndUse(raid, cfg);
            RenderSurvivalStats();
            RenderInspector(cfg);
            RenderFeedback();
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

                var tile = new Button(() =>
                {
                    // If clicking a DIFFERENT stack of the same item while another is selected -> merge/move!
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

                tile.name = prefix + p.InstanceId;
                tile.AddToClassList("inv-item-tile");
                tile.AddToClassList(GetTileCategoryClass(cat));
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

                var shortName = new Label(GetShortItemName(hasDef ? def.DisplayName : p.ItemId, p.Width));
                shortName.AddToClassList("inv-tile-name");
                shortName.pickingMode = PickingMode.Ignore;

                tile.Add(iconEl);
                tile.Add(shortName);

                if (p.Quantity > 1)
                {
                    var qty = new Label(string.Format(CultureInfo.InvariantCulture, "x{0}", p.Quantity));
                    qty.AddToClassList("inv-tile-qty");
                    qty.pickingMode = PickingMode.Ignore;
                    tile.Add(qty);
                }

                if (p.IsRotated)
                {
                    var rot = new Label("R");
                    rot.AddToClassList("inv-tile-rot");
                    rot.pickingMode = PickingMode.Ignore;
                    tile.Add(rot);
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
            if (_statHp != null)
            {
                int hp = _combat != null ? _combat.CurrentHp : 100;
                int effMax = _combat != null ? _combat.EffectiveMaxHp : 100;
                int baseMax = _combat != null ? _combat.MaxHp : 100;
                int capLoss = baseMax - effMax;
                _statHp.text = capLoss > 0
                    ? string.Format(CultureInfo.InvariantCulture, "{0} / {1} (-{2} Deckel)", hp, effMax, capLoss)
                    : string.Format(CultureInfo.InvariantCulture, "{0} / {1}", hp, effMax);
                ApplySeverityClass(_statHp, capLoss >= 25 || hp <= 35 ? 2 : (capLoss > 0 ? 1 : 0));
            }

            if (_statHunger != null)
            {
                float hunger = _survival != null ? _survival.HungerPercent : 100f;
                int sev = _survival != null ? (int)_survival.HungerLevel : 0;
                _statHunger.text = string.Format(CultureInfo.InvariantCulture, "{0:0}%", hunger);
                ApplySeverityClass(_statHunger, sev);
            }

            if (_statThirst != null)
            {
                float thirst = _survival != null ? _survival.ThirstPercent : 100f;
                int sev = _survival != null ? (int)_survival.ThirstLevel : 0;
                _statThirst.text = string.Format(CultureInfo.InvariantCulture, "{0:0}%", thirst);
                ApplySeverityClass(_statThirst, sev);
            }

            if (_statBleed != null)
            {
                int stacks = _survival != null ? _survival.BleedStacks : 0;
                _statBleed.text = stacks >= 2 ? "SCHWERE BLUTUNG" : (stacks == 1 ? "AKTIV (VERBAND!)" : "KEINE");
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
                float sprintMul = _survival != null ? _survival.CurrentSprintStaminaMultiplier : 1.0f;
                float speedPct = (_survival != null ? _survival.CurrentMoveSpeedMultiplier : 1.0f) * 100f;
                _statEncumbrance.text = string.Format(CultureInfo.InvariantCulture, "Sprint ×{0:0.00} · Tempo {1:0}%", sprintMul, speedPct);
                ApplySeverityClass(_statEncumbrance, _survival != null ? (int)_survival.WeightLevel : 0);
            }
        }

        private void RenderInspector(ItemsAndLoadoutsConfig cfg)
        {
            GridItemPlacement sel = GetSelectedPlacement();
            bool hasSelection = sel != null && cfg.TryGetItem(sel.ItemId, out ItemDefinition def);

            if (!hasSelection)
            {
                if (_inspectIcon != null) _inspectIcon.style.backgroundImage = StyleKeyword.None;
                if (_inspectName != null) _inspectName.text = "Kein Gegenstand gewählt";
                if (_inspectCategory != null) _inspectCategory.text = "Wähle ein Item im Raster";
                if (_inspectSize != null) _inspectSize.text = "—";
                if (_inspectWeight != null) _inspectWeight.text = "—";
                if (_inspectValue != null) _inspectValue.text = "—";
                if (_inspectDescription != null) _inspectDescription.text = "Klicke auf einen Gegenstand im Rucksack oder Secure Container, um ihn zu benutzen, zu drehen [R], zu verschieben oder abzulegen.";
                SetVisible(_inspectEffect, false);

                if (_btnUse != null) { _btnUse.SetEnabled(false); _btnUse.text = "BENUTZEN"; }
                if (_btnRotate != null) _btnRotate.SetEnabled(false);
                if (_btnTransfer != null) { _btnTransfer.SetEnabled(false); _btnTransfer.text = "→ SECURE"; }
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
            bool hasEffect = !string.IsNullOrEmpty(effectSummary);
            SetVisible(_inspectEffect, hasEffect);
            if (_inspectEffect != null && hasEffect)
            {
                _inspectEffect.text = effectSummary;
            }

            if (_btnUse != null)
            {
                bool canUse = selectedDef.IsUsableInRaid && (_survival == null || !_survival.IsUsingItem);
                _btnUse.SetEnabled(canUse);
                _btnUse.text = selectedDef.IsUsableInRaid
                    ? string.Format(CultureInfo.InvariantCulture, "BENUTZEN ({0:0.0}s)", selectedDef.UseDurationSeconds)
                    : "NICHT BENUTZBAR";
            }

            if (_btnRotate != null)
            {
                _btnRotate.SetEnabled(true);
            }

            if (_btnTransfer != null)
            {
                _btnTransfer.SetEnabled(true);
                _btnTransfer.text = _selectedInSecure ? "→ RUCKSACK" : "→ SECURE";
            }

            if (_btnDrop != null)
            {
                _btnDrop.SetEnabled(true);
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

        private Texture2D ResolveIcon(string itemId, ItemCategory cat)
        {
            if (string.Equals(itemId, "melee_crowbar", StringComparison.Ordinal)) return _iconCrowbar;
            if (string.Equals(itemId, "gun_pistol_9mm", StringComparison.Ordinal)) return _iconPistol;
            if (string.Equals(itemId, "ammo_9mm", StringComparison.Ordinal)) return _iconAmmo;
            if (string.Equals(itemId, "med_antidote", StringComparison.Ordinal)) return _iconAntidote;
            if (string.Equals(itemId, "med_bandage", StringComparison.Ordinal)) return _iconBandage != null ? _iconBandage : _iconMedkit;
            if (string.Equals(itemId, "loot_med_kit", StringComparison.Ordinal)) return _iconMedkit;
            if (string.Equals(itemId, "loot_canned_food", StringComparison.Ordinal)) return _iconFood != null ? _iconFood : _iconScrap;
            if (string.Equals(itemId, "loot_water_bottle", StringComparison.Ordinal)) return _iconWater != null ? _iconWater : _iconScrap;
            if (string.Equals(itemId, "loot_vehicle_parts", StringComparison.Ordinal)) return _iconVehicleParts != null ? _iconVehicleParts : _iconScrap;
            if (string.Equals(itemId, "loot_med_supplies", StringComparison.Ordinal)) return _iconMedSupplies != null ? _iconMedSupplies : _iconMedkit;
            if (string.Equals(itemId, "loot_scrap_metal", StringComparison.Ordinal)) return _iconScrap;
            if (string.Equals(itemId, "loot_electronics", StringComparison.Ordinal)) return _iconScrap;

            return cat switch
            {
                ItemCategory.MeleeWeapon => _iconCrowbar,
                ItemCategory.Firearm => _iconPistol,
                ItemCategory.Ammo => _iconAmmo,
                ItemCategory.Antidote => _iconAntidote,
                ItemCategory.Medical => _iconMedkit,
                _ => _iconScrap
            };
        }

        private static string GetTileCategoryClass(ItemCategory cat)
        {
            return cat switch
            {
                ItemCategory.Medical => "inv-tile-cat-med",
                ItemCategory.Antidote => "inv-tile-cat-antidote",
                ItemCategory.Consumable => "inv-tile-cat-consumable",
                ItemCategory.Ammo => "inv-tile-cat-ammo",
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
                ItemCategory.Antidote => "GEGENMITTEL",
                ItemCategory.Medical => "MEDIZIN",
                ItemCategory.Consumable => "PROVIANT",
                _ => "BERGUNGSGUT"
            };
        }

        private static string GetShortItemName(string displayName, int tileWidthCells)
        {
            if (string.IsNullOrWhiteSpace(displayName)) return "?";
            int maxChars = tileWidthCells >= 2 ? 14 : 7;
            if (displayName.Length <= maxChars) return displayName;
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

        private static void SetVisible(VisualElement element, bool visible)
        {
            if (element == null) return;
            if (visible) element.RemoveFromClassList("hidden");
            else element.AddToClassList("hidden");
        }
    }
}
