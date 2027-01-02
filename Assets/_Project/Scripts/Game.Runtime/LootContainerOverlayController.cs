using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Thin UI Toolkit presentation controller for the non-blocking loot container search bar
    /// and slim right-docked container popup (0-3 dynamic items with direct backpack/SECURE take).
    /// Zero static mutable or static readonly reference fields (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class LootContainerOverlayController : MonoBehaviour
    {
        private const int DefaultSortingOrder = 25;
        private const string OverlayResourcesPath = "UI/HUD/LootContainerOverlay";
        private const string OverlayEditorAssetPath = "Assets/_Project/UI/HUD/LootContainerOverlay.uxml";
        private const string FallbackPanelSettingsPrefabPath = "UI/AlphaBugReportOverlay";
        private const string FallbackPanelSettingsEditorPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const float DefaultSoftCapKg = 24.0f;

        private readonly ItemIconLookup _iconLookup = new ItemIconLookup();

        private PanelRenderer _panelRenderer;
        private bool _reloadCallbackRegistered;
        private int _lastReloadVersion = -1;
        private StyleSheet _overrideTheme;
        private WeaponCatalogConfig _weaponCatalog;

        private VisualElement _root;
        private VisualElement _searchBarCard;
        private Label _searchTitle;
        private VisualElement _searchBarFill;
        private Label _searchProgressValue;

        private VisualElement _popupBackdrop;
        private Label _popupTitle;
        private Label _popupSubtitle;
        private Button _closeButton;
        private Label _feedbackLabel;
        private VisualElement _itemsList;
        private Label _emptyStateLabel;
        private Label _weightLabel;
        private VisualElement _weightBarFill;
        private Label _securePill;
        private Button _takeAllButton;

        private bool _isSearchBarVisible;
        private string _searchContainerLabel = string.Empty;
        private float _searchProgress01;
        private float _searchRemainingSeconds;

        private LootContainerRuntimeState _activeState;
        private ItemsAndLoadoutsConfig _itemsConfig;
        private float _currentWeightKg;
        private float _softCapKg = DefaultSoftCapKg;
        private int _secureUsedCount;
        private int _secureMaxCount = 3;
        private string _feedbackMessage = string.Empty;

        public bool IsOpen { get; private set; }
        public bool IsSearchBarVisible { get; private set; }
        public int ActiveContainerSlotId { get; private set; }
        public PanelRenderer PanelRendererComponent => _panelRenderer;

        public event Action<int, int, bool> OnTakeSlotRequested; // (containerSlotId, itemSlotIndex, toSecure)
        public event Action<int> OnTakeAllRequested;             // (containerSlotId)
        public event Action OnCloseRequested;

        private void Awake()
        {
            EnsurePanelRenderer();
        }

        private void OnEnable()
        {
            EnsurePanelRenderer();
            RegisterReloadCallback();
        }

        private void OnDisable()
        {
            UnregisterReloadCallback();
            UnbindStaticControls();
            _root = null;
            _popupBackdrop = null;
            _searchBarCard = null;
            _lastReloadVersion = -1;
        }

        public void EnsureVisualTreeBound(VisualTreeAsset overrideUxml = null, StyleSheet overrideTheme = null)
        {
            EnsurePanelRenderer();
            if (_panelRenderer == null)
            {
                return;
            }

            if (_panelRenderer.panelSettings == null)
            {
                PanelSettings resolvedSettings = ResolvePanelSettings();
                if (resolvedSettings != null)
                {
                    _panelRenderer.panelSettings = resolvedSettings;
                }
            }

            if (overrideUxml != null)
            {
                if (_panelRenderer.visualTreeAsset != overrideUxml)
                {
                    _panelRenderer.visualTreeAsset = overrideUxml;
                    _lastReloadVersion = -1;
                }
            }
            else if (_panelRenderer.visualTreeAsset == null)
            {
                VisualTreeAsset loaded = Resources.Load<VisualTreeAsset>(OverlayResourcesPath);
#if UNITY_EDITOR
                if (loaded == null)
                {
                    loaded = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(OverlayEditorAssetPath);
                }
#endif
                if (loaded != null)
                {
                    _panelRenderer.visualTreeAsset = loaded;
                    _lastReloadVersion = -1;
                }
            }

            if (overrideTheme != null)
            {
                _overrideTheme = overrideTheme;
                ApplyOverrideThemeIfNeeded();
            }

            RegisterReloadCallback();
        }

        public void ShowSearchProgress(string containerLabel, float normalizedProgress, float remainingSeconds)
        {
            _isSearchBarVisible = true;
            IsSearchBarVisible = true;
            _searchContainerLabel = containerLabel ?? string.Empty;
            _searchProgress01 = Mathf.Clamp01(normalizedProgress);
            _searchRemainingSeconds = Mathf.Max(0f, remainingSeconds);
            RenderSearchBar();
        }

        public void HideSearchProgress()
        {
            _isSearchBarVisible = false;
            IsSearchBarVisible = false;
            _searchProgress01 = 0f;
            _searchRemainingSeconds = 0f;
            RenderSearchBar();
        }

        public void OpenContainer(
            LootContainerRuntimeState state,
            ItemsAndLoadoutsConfig itemsConfig,
            float currentWeightKg,
            float softCapKg,
            int secureUsedCount,
            int secureMaxCount,
            string feedbackMessage = null)
        {
            if (state == null)
            {
                Close();
                return;
            }

            HideSearchProgress();
            IsOpen = true;
            ActiveContainerSlotId = state.SlotId;
            _activeState = state;
            _itemsConfig = itemsConfig ?? ItemsAndLoadoutsConfig.Default();
            _currentWeightKg = Mathf.Max(0f, currentWeightKg);
            _softCapKg = softCapKg > 0.01f ? softCapKg : DefaultSoftCapKg;
            _secureUsedCount = Mathf.Max(0, secureUsedCount);
            _secureMaxCount = Mathf.Max(0, secureMaxCount);
            _feedbackMessage = feedbackMessage ?? string.Empty;
            RenderPopup();
        }

        public void RefreshContainer(
            LootContainerRuntimeState state,
            ItemsAndLoadoutsConfig itemsConfig,
            float currentWeightKg,
            float softCapKg,
            int secureUsedCount,
            int secureMaxCount,
            string feedbackMessage = null)
        {
            if (state == null)
            {
                Close();
                return;
            }

            ActiveContainerSlotId = state.SlotId;
            _activeState = state;
            _itemsConfig = itemsConfig ?? _itemsConfig ?? ItemsAndLoadoutsConfig.Default();
            _currentWeightKg = Mathf.Max(0f, currentWeightKg);
            _softCapKg = softCapKg > 0.01f ? softCapKg : DefaultSoftCapKg;
            _secureUsedCount = Mathf.Max(0, secureUsedCount);
            _secureMaxCount = Mathf.Max(0, secureMaxCount);
            if (feedbackMessage != null)
            {
                _feedbackMessage = feedbackMessage;
            }

            RenderPopup();
        }

        public void SetFeedback(string message)
        {
            _feedbackMessage = message ?? string.Empty;
            RenderFeedback();
        }

        public void Close()
        {
            IsOpen = false;
            ActiveContainerSlotId = 0;
            _activeState = null;
            _feedbackMessage = string.Empty;
            RenderPopup();
        }

        private void EnsurePanelRenderer()
        {
            if (_panelRenderer == null)
            {
                _panelRenderer = GetComponent<PanelRenderer>();
            }

            if (_panelRenderer != null && _panelRenderer.sortingOrder == 0)
            {
                _panelRenderer.sortingOrder = DefaultSortingOrder;
            }
        }

        private void RegisterReloadCallback()
        {
            if (_panelRenderer != null && !_reloadCallbackRegistered)
            {
                _panelRenderer.RegisterUIReloadCallback(OnUIReloaded);
                _reloadCallbackRegistered = true;
            }
        }

        private void UnregisterReloadCallback()
        {
            if (_panelRenderer != null && _reloadCallbackRegistered)
            {
                _panelRenderer.UnregisterUIReloadCallback(OnUIReloaded);
                _reloadCallbackRegistered = false;
            }
        }

        private PanelSettings ResolvePanelSettings()
        {
            if (AlphaBugReportController.Instance != null)
            {
                PanelRenderer bugPr = AlphaBugReportController.Instance.GetComponent<PanelRenderer>();
                if (bugPr != null && bugPr.panelSettings != null)
                {
                    return bugPr.panelSettings;
                }
            }

            GameObject bugPrefab = Resources.Load<GameObject>(FallbackPanelSettingsPrefabPath);
            if (bugPrefab != null)
            {
                PanelRenderer prefabPr = bugPrefab.GetComponent<PanelRenderer>();
                if (prefabPr != null && prefabPr.panelSettings != null)
                {
                    return prefabPr.panelSettings;
                }
            }

            PanelRenderer[] renderers = FindObjectsByType<PanelRenderer>(FindObjectsInactive.Exclude);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null && renderers[i] != _panelRenderer && renderers[i].panelSettings != null)
                {
                    return renderers[i].panelSettings;
                }
            }

#if UNITY_EDITOR
            return AssetDatabase.LoadAssetAtPath<PanelSettings>(FallbackPanelSettingsEditorPath);
#else
            return null;
#endif
        }

        private void OnUIReloaded(PanelRenderer renderer, VisualElement rootElement, int version)
        {
            if (version == _lastReloadVersion && rootElement == _root)
            {
                return;
            }

            UnbindStaticControls();
            _lastReloadVersion = version;
            _root = rootElement;
            if (_root == null)
            {
                return;
            }

            ApplyOverrideThemeIfNeeded();

            _searchBarCard = _root.Q("loot-search-bar-card");
            _searchTitle = _root.Q<Label>("loot-search-title");
            _searchBarFill = _root.Q("loot-search-bar-fill");
            _searchProgressValue = _root.Q<Label>("loot-search-progress-value");

            _popupBackdrop = _root.Q("loot-popup-backdrop");
            _popupTitle = _root.Q<Label>("loot-popup-title");
            _popupSubtitle = _root.Q<Label>("loot-popup-subtitle");
            _closeButton = _root.Q<Button>("loot-popup-close-btn");
            _feedbackLabel = _root.Q<Label>("loot-popup-feedback");
            _itemsList = _root.Q("loot-popup-items-list");
            _emptyStateLabel = _root.Q<Label>("loot-popup-empty-state");
            _weightLabel = _root.Q<Label>("loot-weight-label");
            _weightBarFill = _root.Q("loot-weight-bar-fill");
            _securePill = _root.Q<Label>("loot-secure-pill");
            _takeAllButton = _root.Q<Button>("loot-popup-take-all-btn");

            BindStaticControls();
            RenderSearchBar();
            RenderPopup();
        }

        private void ApplyOverrideThemeIfNeeded()
        {
            if (_root != null && _overrideTheme != null && !_root.styleSheets.Contains(_overrideTheme))
            {
                _root.styleSheets.Add(_overrideTheme);
            }
        }

        private void BindStaticControls()
        {
            if (_closeButton != null)
            {
                _closeButton.clicked += HandleCloseClicked;
            }

            if (_takeAllButton != null)
            {
                _takeAllButton.clicked += HandleTakeAllClicked;
            }

            if (_popupBackdrop != null)
            {
                _popupBackdrop.RegisterCallback<ClickEvent>(HandleBackdropClicked);
            }
        }

        private void UnbindStaticControls()
        {
            if (_closeButton != null)
            {
                _closeButton.clicked -= HandleCloseClicked;
            }

            if (_takeAllButton != null)
            {
                _takeAllButton.clicked -= HandleTakeAllClicked;
            }

            if (_popupBackdrop != null)
            {
                _popupBackdrop.UnregisterCallback<ClickEvent>(HandleBackdropClicked);
            }
        }

        private void HandleCloseClicked()
        {
            OnCloseRequested?.Invoke();
        }

        private void HandleTakeAllClicked()
        {
            if (!IsOpen || ActiveContainerSlotId <= 0)
            {
                return;
            }

            if (_takeAllButton != null && !_takeAllButton.enabledSelf)
            {
                return;
            }

            OnTakeAllRequested?.Invoke(ActiveContainerSlotId);
        }

        private void HandleBackdropClicked(ClickEvent evt)
        {
            if (evt.target == _popupBackdrop && IsOpen)
            {
                OnCloseRequested?.Invoke();
            }
        }

        private void RenderSearchBar()
        {
            if (_searchBarCard == null)
            {
                return;
            }

            SetVisible(_searchBarCard, _isSearchBarVisible);
            if (!_isSearchBarVisible)
            {
                return;
            }

            if (_searchTitle != null)
            {
                string label = string.IsNullOrWhiteSpace(_searchContainerLabel) ? "Behälter" : _searchContainerLabel;
                _searchTitle.text = string.Format(CultureInfo.InvariantCulture, "Durchsuche {0}...", label);
            }

            if (_searchBarFill != null)
            {
                _searchBarFill.style.width = Length.Percent(_searchProgress01 * 100f);
            }

            if (_searchProgressValue != null)
            {
                _searchProgressValue.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:0} % · {1:0.0}s",
                    _searchProgress01 * 100f,
                    _searchRemainingSeconds);
            }
        }

        private void RenderPopup()
        {
            if (_popupBackdrop == null)
            {
                return;
            }

            SetVisible(_popupBackdrop, IsOpen);
            if (!IsOpen || _activeState == null)
            {
                if (_itemsList != null)
                {
                    _itemsList.Clear();
                }

                return;
            }

            LootContainerVisualSpec spec = LootContainerVisualResolver.GetSpec(_activeState.VisualKind);

            if (_popupTitle != null)
            {
                _popupTitle.text = string.IsNullOrWhiteSpace(_activeState.DisplayLabel)
                    ? spec.DisplayTypeDe
                    : _activeState.DisplayLabel;
            }

            if (_popupSubtitle != null)
            {
                string subtitle = string.IsNullOrWhiteSpace(_activeState.SubtitleLabel)
                    ? spec.DisplayTypeDe
                    : _activeState.SubtitleLabel;
                _popupSubtitle.text = subtitle;
                SetVisible(_popupSubtitle, !string.IsNullOrWhiteSpace(subtitle));
            }

            RenderFeedback();
            RenderItemsList();
            RenderFooter();
        }

        private void RenderFeedback()
        {
            if (_feedbackLabel == null)
            {
                return;
            }

            bool hasFeedback = !string.IsNullOrWhiteSpace(_feedbackMessage);
            _feedbackLabel.text = hasFeedback ? _feedbackMessage : string.Empty;
            SetVisible(_feedbackLabel, hasFeedback);
        }

        private void RenderItemsList()
        {
            if (_itemsList == null)
            {
                return;
            }

            _itemsList.Clear();

            ItemsAndLoadoutsConfig cfg = _itemsConfig ?? ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = ResolveWeaponCatalog();
            int containerSlotId = ActiveContainerSlotId;
            int remainingCount = 0;

            if (_activeState != null && _activeState.Slots != null)
            {
                for (int i = 0; i < _activeState.Slots.Count; i++)
                {
                    LootContainerSlotItem slot = _activeState.Slots[i];
                    if (slot == null || slot.IsTaken || string.IsNullOrWhiteSpace(slot.ItemId))
                    {
                        continue;
                    }

                    remainingCount++;
                    _itemsList.Add(BuildItemCard(containerSlotId, slot, cfg, wCat));
                }
            }

            SetVisible(_itemsList, remainingCount > 0);
            SetVisible(_emptyStateLabel, remainingCount == 0);
            if (_takeAllButton != null)
            {
                _takeAllButton.SetEnabled(remainingCount > 0);
            }
        }

        private VisualElement BuildItemCard(
            int containerSlotId,
            LootContainerSlotItem slot,
            ItemsAndLoadoutsConfig cfg,
            WeaponCatalogConfig wCat)
        {
            int capturedSlotIndex = slot.SlotIndex;
            bool hasDef = cfg.TryGetItem(slot.ItemId, out ItemDefinition def);
            ItemCategory category = hasDef ? def.Category : ItemCategory.Loot;
            bool isRaidOnly = hasDef && def.IsRaidOnlyItem;
            bool canSecure = _secureUsedCount < _secureMaxCount && !isRaidOnly;

            var card = new VisualElement();
            card.name = string.Format(CultureInfo.InvariantCulture, "loot-item-card-{0}", capturedSlotIndex);
            card.focusable = true;
            card.pickingMode = PickingMode.Position;
            card.AddToClassList("loot-item-card");

            string catClass = GetCategoryAccentClass(category);
            if (!string.IsNullOrEmpty(catClass))
            {
                card.AddToClassList(catClass);
            }

            var iconEl = new VisualElement();
            iconEl.AddToClassList("loot-item-icon");
            iconEl.pickingMode = PickingMode.Ignore;
            Texture2D iconTex = _iconLookup.Resolve(slot.ItemId, category);
            if (iconTex != null)
            {
                iconEl.style.backgroundImage = new StyleBackground(iconTex);
            }

            var infoCol = new VisualElement();
            infoCol.AddToClassList("loot-item-info");
            infoCol.pickingMode = PickingMode.Ignore;

            var titleRow = new VisualElement();
            titleRow.AddToClassList("loot-item-title-row");
            titleRow.pickingMode = PickingMode.Ignore;

            var nameLabel = new Label(hasDef ? def.DisplayName : slot.ItemId);
            nameLabel.AddToClassList("loot-item-name");
            nameLabel.pickingMode = PickingMode.Ignore;
            titleRow.Add(nameLabel);

            if (slot.Quantity > 1)
            {
                var qtyLabel = new Label(string.Format(CultureInfo.InvariantCulture, "x{0}", slot.Quantity));
                qtyLabel.AddToClassList("loot-item-qty");
                qtyLabel.pickingMode = PickingMode.Ignore;
                titleRow.Add(qtyLabel);
            }

            infoCol.Add(titleRow);

            if (category == ItemCategory.Firearm && slot.Attachments != WeaponAttachmentFlags.None)
            {
                var modsLabel = new Label(WeaponUiFormatter.FormatAttachmentBadgesSummary(slot.Attachments));
                modsLabel.AddToClassList("loot-item-mods");
                modsLabel.pickingMode = PickingMode.Ignore;
                infoCol.Add(modsLabel);
            }

            var metaRow = new VisualElement();
            metaRow.AddToClassList("loot-item-meta-row");
            metaRow.pickingMode = PickingMode.Ignore;

            float unitWeight = hasDef ? def.WeightKg : 0f;
            float modWeight = (category == ItemCategory.Firearm && slot.Attachments != WeaponAttachmentFlags.None && wCat != null)
                ? wCat.GetAttachmentWeightKg(slot.Attachments, cfg)
                : 0f;
            float totalWeight = (unitWeight * slot.Quantity) + modWeight;
            int totalValue = (hasDef ? def.ValueCredits : 0) * slot.Quantity;

            var weightLabel = new Label(string.Format(CultureInfo.InvariantCulture, "{0:0.00} kg", totalWeight));
            weightLabel.AddToClassList("loot-item-weight");
            weightLabel.pickingMode = PickingMode.Ignore;
            metaRow.Add(weightLabel);

            var valueLabel = new Label(string.Format(CultureInfo.InvariantCulture, "{0} CR", totalValue));
            valueLabel.AddToClassList("loot-item-value");
            valueLabel.pickingMode = PickingMode.Ignore;
            metaRow.Add(valueLabel);

            if (isRaidOnly)
            {
                var raidOnlyLabel = new Label("NUR IN-RAID");
                raidOnlyLabel.AddToClassList("loot-item-raid-only");
                raidOnlyLabel.pickingMode = PickingMode.Ignore;
                metaRow.Add(raidOnlyLabel);
            }

            infoCol.Add(metaRow);

            var secureBtn = new Button();
            secureBtn.name = string.Format(CultureInfo.InvariantCulture, "loot-item-secure-btn-{0}", capturedSlotIndex);
            secureBtn.text = "SCHUTZFACH";
            secureBtn.AddToClassList("loot-item-secure-btn");
            secureBtn.SetEnabled(canSecure);
            secureBtn.clicked += () =>
            {
                if (!secureBtn.enabledSelf)
                {
                    return;
                }

                OnTakeSlotRequested?.Invoke(containerSlotId, capturedSlotIndex, true);
            };
            secureBtn.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
            });
            secureBtn.RegisterCallback<NavigationSubmitEvent>(evt =>
            {
                evt.StopPropagation();
            });

            card.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.target is VisualElement target && (target == secureBtn || secureBtn.Contains(target)))
                {
                    return;
                }

                OnTakeSlotRequested?.Invoke(containerSlotId, capturedSlotIndex, false);
            });
            card.RegisterCallback<NavigationSubmitEvent>(evt =>
            {
                if (evt.target == card)
                {
                    OnTakeSlotRequested?.Invoke(containerSlotId, capturedSlotIndex, false);
                }
            });

            card.Add(iconEl);
            card.Add(infoCol);
            card.Add(secureBtn);
            return card;
        }

        private void RenderFooter()
        {
            if (_weightLabel != null)
            {
                _weightLabel.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:0.0} / {1:0.0} kg",
                    _currentWeightKg,
                    _softCapKg);
            }

            if (_weightBarFill != null)
            {
                float ratio = _softCapKg > 0.01f ? _currentWeightKg / _softCapKg : 0f;
                _weightBarFill.style.width = Length.Percent(Mathf.Clamp01(ratio) * 100f);

                _weightBarFill.RemoveFromClassList("loot-weight-normal");
                _weightBarFill.RemoveFromClassList("loot-weight-heavy");
                _weightBarFill.RemoveFromClassList("loot-weight-overweight");
                if (ratio > 1.0f)
                {
                    _weightBarFill.AddToClassList("loot-weight-overweight");
                }
                else if (ratio >= 0.75f)
                {
                    _weightBarFill.AddToClassList("loot-weight-heavy");
                }
                else
                {
                    _weightBarFill.AddToClassList("loot-weight-normal");
                }
            }

            if (_securePill != null)
            {
                _securePill.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "SCHUTZFACH {0}/{1}",
                    _secureUsedCount,
                    _secureMaxCount);
            }
        }

        private WeaponCatalogConfig ResolveWeaponCatalog()
        {
            if (_weaponCatalog == null)
            {
                _weaponCatalog = WeaponCatalogConfig.Default();
            }

            return _weaponCatalog;
        }

        private static string GetCategoryAccentClass(ItemCategory category)
        {
            switch (category)
            {
                case ItemCategory.Medical:
                    return "loot-item-cat-med";
                case ItemCategory.Antidote:
                    return "loot-item-cat-antidote";
                case ItemCategory.Consumable:
                    return "loot-item-cat-consumable";
                case ItemCategory.Ammo:
                    return "loot-item-cat-ammo";
                case ItemCategory.MeleeWeapon:
                case ItemCategory.Firearm:
                    return "loot-item-cat-weapon";
                case ItemCategory.WeaponAttachment:
                    return "loot-item-cat-mod";
                default:
                    return string.Empty;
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
