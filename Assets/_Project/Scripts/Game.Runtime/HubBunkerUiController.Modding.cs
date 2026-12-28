using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    public sealed partial class HubBunkerUiController
    {
        private readonly struct ModdingWeaponEntry
        {
            public readonly HubWeaponTarget Target;
            public readonly string WeaponId;
            public readonly string DisplayName;
            public readonly string CaliberLabel;
            public readonly WeaponAttachmentFlags Attachments;
            public readonly int EquippedSlotIndex; // 0, 1, or -1
            public readonly int SortRank;

            public ModdingWeaponEntry(
                HubWeaponTarget target,
                string weaponId,
                string displayName,
                string caliberLabel,
                WeaponAttachmentFlags attachments,
                int equippedSlotIndex,
                int sortRank)
            {
                Target = target;
                WeaponId = weaponId;
                DisplayName = displayName;
                CaliberLabel = caliberLabel;
                Attachments = attachments;
                EquippedSlotIndex = equippedSlotIndex;
                SortRank = sortRank;
            }
        }

        // Tab 9: Modding elements
        private Label _moddingWeaponCountPill;
        private VisualElement _moddingWeaponList;
        private VisualElement _moddingEmptyState;
        private Button _moddingEmptyGotoTraderBtn;
        private Button _moddingEmptyGotoCraftingBtn;
        private Label _moddingSelectedLocationLabel;
        private Button _moddingEquipSlot1Btn;
        private Button _moddingEquipSlot2Btn;
        private VisualElement _moddingStageWindow;
        private Button _moddingRotateLeftBtn;
        private Button _moddingZoomBtn;
        private Button _moddingResetOrbitBtn;
        private Button _moddingRotateRightBtn;
        private VisualElement _moddingStatsPanel;
        private Label _moddingStatDamage;
        private Label _moddingStatMagazine;
        private Label _moddingStatReload;
        private Label _moddingStatNoise;
        private Label _moddingStatWeight;
        private Label _moddingStatEffRange;
        private Label _moddingStatMaxRange;
        private Label _moddingStatVelocity;
        private Label _moddingStatZoom;
        private Label _moddingStatHandling;
        private Label _moddingDetailWeaponName;
        private Label _moddingDetailFiremodes;
        private Label _moddingDetailBadgesPill;
        private Button _moddingStripAllBtn;
        private VisualElement _moddingFeedbackBanner;
        private Label _moddingFeedbackText;
        private VisualElement _moddingSlotsList;

        // Modding presentation state
        private HubWeaponTarget _selectedModdingTarget;
        private bool _moddingZoomActive;
        private bool _isDraggingModdingWeapon;
        private int _moddingDragPointerId = -1;
        private Vector2 _lastModdingDragPos;
        private string _moddingFeedbackMessage = string.Empty;
        private bool _moddingFeedbackIsWarning;
        private bool _moddingPreviewActive;
        private WeaponAttachmentFlags _moddingPreviewCandidateFlag;
        private int _moddingRenderFrame = -10;
        private string _lastBroadcastModdingWeaponId = string.Empty;
        private WeaponAttachmentFlags _lastBroadcastModdingMods;
        private bool _hasBroadcastModdingVisual;

        public HubWeaponTarget SelectedModdingTarget => _selectedModdingTarget;
        public bool IsModdingPreviewActive => _moddingPreviewActive;
        public bool IsModdingZoomActive => _moddingZoomActive;
        public string CurrentModdingFeedback => _moddingFeedbackText != null ? _moddingFeedbackText.text : string.Empty;

        public void SetModdingFeedback(string message, bool isWarning = false)
        {
            _moddingFeedbackMessage = message ?? string.Empty;
            _moddingFeedbackIsWarning = isWarning;
            bool show = !string.IsNullOrWhiteSpace(_moddingFeedbackMessage);
            SetVisible(_moddingFeedbackBanner, show);
            if (show)
            {
                RenderFeedbackBanner(_moddingFeedbackBanner, _moddingFeedbackText, _moddingFeedbackMessage, _moddingFeedbackIsWarning);
            }
        }

        public void OpenModdingForWeapon(HubWeaponTarget target)
        {
            if (target.IsValid)
            {
                _selectedModdingTarget = target;
            }

            ClearModdingHoverPreview();
            _hasBroadcastModdingVisual = false;
            SelectTab(HubBunkerTab.Modding, notify: true);
        }

        public bool TryGetSelectedModdingWeaponVisual(out string weaponId, out WeaponAttachmentFlags attachments)
        {
            weaponId = string.Empty;
            attachments = WeaponAttachmentFlags.None;

            List<ModdingWeaponEntry> entries = CollectOwnedFirearmEntries();
            if (entries.Count == 0)
            {
                return false;
            }

            int idx = FindModdingEntryIndex(entries, _selectedModdingTarget);
            if (idx < 0)
            {
                idx = 0;
                _selectedModdingTarget = entries[0].Target;
            }

            weaponId = entries[idx].WeaponId;
            attachments = entries[idx].Attachments;
            return !string.IsNullOrWhiteSpace(weaponId);
        }

        public void SetModdingHoverPreview(WeaponAttachmentFlags candidateFlag, bool isDetach)
        {
            if (_session == null || _session.Profile == null || candidateFlag == WeaponAttachmentFlags.None)
            {
                return;
            }

            List<ModdingWeaponEntry> entries = CollectOwnedFirearmEntries();
            int idx = FindModdingEntryIndex(entries, _selectedModdingTarget);
            if (idx < 0)
            {
                return;
            }

            WeaponCatalogConfig wCfg = _session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            ModdingWeaponEntry entry = entries[idx];
            WeaponModdingPreviewResult preview = WeaponModdingPreview.ComputePreview(
                wCfg,
                entry.WeaponId,
                entry.Attachments,
                candidateFlag,
                isDetach);

            if (!preview.HasChanges)
            {
                ClearModdingHoverPreview();
                return;
            }

            _moddingPreviewActive = true;
            _moddingPreviewCandidateFlag = candidateFlag;
            RenderModdingStats(preview.CurrentStats, preview.PreviewStats, showDelta: true);
        }

        public void ClearModdingHoverPreview()
        {
            if (!_moddingPreviewActive && _moddingPreviewCandidateFlag == WeaponAttachmentFlags.None)
            {
                return;
            }

            _moddingPreviewActive = false;
            _moddingPreviewCandidateFlag = WeaponAttachmentFlags.None;

            if (_session == null || _session.Profile == null || Root == null)
            {
                return;
            }

            List<ModdingWeaponEntry> entries = CollectOwnedFirearmEntries();
            int idx = FindModdingEntryIndex(entries, _selectedModdingTarget);
            if (idx < 0)
            {
                return;
            }

            WeaponCatalogConfig wCfg = _session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            WeaponStatsSnapshot curStats = wCfg.BuildWeaponStatsSnapshot(entries[idx].WeaponId, entries[idx].Attachments);
            RenderModdingStats(curStats, curStats, showDelta: false);
        }

        private void QueryModdingElements()
        {
            _moddingWeaponCountPill = Root.Q<Label>("modding-weapon-count-pill");
            _moddingWeaponList = Root.Q("modding-weapon-list");
            _moddingEmptyState = Root.Q("modding-empty-state");
            _moddingEmptyGotoTraderBtn = Root.Q<Button>("modding-empty-goto-trader-btn");
            _moddingEmptyGotoCraftingBtn = Root.Q<Button>("modding-empty-goto-crafting-btn");
            _moddingSelectedLocationLabel = Root.Q<Label>("modding-selected-location-label");
            _moddingEquipSlot1Btn = Root.Q<Button>("modding-equip-slot1-btn");
            _moddingEquipSlot2Btn = Root.Q<Button>("modding-equip-slot2-btn");
            _moddingStageWindow = Root.Q("modding-stage-window");
            _moddingRotateLeftBtn = Root.Q<Button>("modding-rotate-left-btn");
            _moddingZoomBtn = Root.Q<Button>("modding-zoom-btn");
            _moddingResetOrbitBtn = Root.Q<Button>("modding-reset-orbit-btn");
            _moddingRotateRightBtn = Root.Q<Button>("modding-rotate-right-btn");
            _moddingStatsPanel = Root.Q("modding-stats-panel");
            _moddingStatDamage = Root.Q<Label>("modding-stat-damage");
            _moddingStatMagazine = Root.Q<Label>("modding-stat-magazine");
            _moddingStatReload = Root.Q<Label>("modding-stat-reload");
            _moddingStatNoise = Root.Q<Label>("modding-stat-noise");
            _moddingStatWeight = Root.Q<Label>("modding-stat-weight");
            _moddingStatEffRange = Root.Q<Label>("modding-stat-eff-range");
            _moddingStatMaxRange = Root.Q<Label>("modding-stat-max-range");
            _moddingStatVelocity = Root.Q<Label>("modding-stat-velocity");
            _moddingStatZoom = Root.Q<Label>("modding-stat-zoom");
            _moddingStatHandling = Root.Q<Label>("modding-stat-handling");
            _moddingDetailWeaponName = Root.Q<Label>("modding-detail-weapon-name");
            _moddingDetailFiremodes = Root.Q<Label>("modding-detail-firemodes");
            _moddingDetailBadgesPill = Root.Q<Label>("modding-detail-badges-pill");
            _moddingStripAllBtn = Root.Q<Button>("modding-strip-all-btn");
            _moddingFeedbackBanner = Root.Q("modding-feedback-banner");
            _moddingFeedbackText = Root.Q<Label>("modding-feedback-text");
            _moddingSlotsList = Root.Q("modding-slots-list");
        }

        private void BindModdingControls()
        {
            if (_moddingEquipSlot1Btn != null) _moddingEquipSlot1Btn.clicked += HandleModdingEquipSlot1;
            if (_moddingEquipSlot2Btn != null) _moddingEquipSlot2Btn.clicked += HandleModdingEquipSlot2;
            if (_moddingStripAllBtn != null) _moddingStripAllBtn.clicked += HandleModdingStripAll;
            if (_moddingRotateLeftBtn != null) _moddingRotateLeftBtn.clicked += HandleModdingRotateLeft;
            if (_moddingRotateRightBtn != null) _moddingRotateRightBtn.clicked += HandleModdingRotateRight;
            if (_moddingResetOrbitBtn != null) _moddingResetOrbitBtn.clicked += HandleModdingResetOrbit;
            if (_moddingZoomBtn != null) _moddingZoomBtn.clicked += HandleModdingZoomToggle;
            if (_moddingEmptyGotoTraderBtn != null) _moddingEmptyGotoTraderBtn.clicked += HandleModdingEmptyGotoTrader;
            if (_moddingEmptyGotoCraftingBtn != null) _moddingEmptyGotoCraftingBtn.clicked += HandleModdingEmptyGotoCrafting;
            if (_moddingStageWindow != null)
            {
                _moddingStageWindow.RegisterCallback<PointerDownEvent>(OnModdingStagePointerDown);
                _moddingStageWindow.RegisterCallback<PointerMoveEvent>(OnModdingStagePointerMove);
                _moddingStageWindow.RegisterCallback<PointerUpEvent>(OnModdingStagePointerUp);
                _moddingStageWindow.RegisterCallback<PointerCaptureOutEvent>(OnModdingStagePointerCaptureOut);
            }
        }

        private void UnbindModdingControls()
        {
            if (_moddingEquipSlot1Btn != null) _moddingEquipSlot1Btn.clicked -= HandleModdingEquipSlot1;
            if (_moddingEquipSlot2Btn != null) _moddingEquipSlot2Btn.clicked -= HandleModdingEquipSlot2;
            if (_moddingStripAllBtn != null) _moddingStripAllBtn.clicked -= HandleModdingStripAll;
            if (_moddingRotateLeftBtn != null) _moddingRotateLeftBtn.clicked -= HandleModdingRotateLeft;
            if (_moddingRotateRightBtn != null) _moddingRotateRightBtn.clicked -= HandleModdingRotateRight;
            if (_moddingResetOrbitBtn != null) _moddingResetOrbitBtn.clicked -= HandleModdingResetOrbit;
            if (_moddingZoomBtn != null) _moddingZoomBtn.clicked -= HandleModdingZoomToggle;
            if (_moddingEmptyGotoTraderBtn != null) _moddingEmptyGotoTraderBtn.clicked -= HandleModdingEmptyGotoTrader;
            if (_moddingEmptyGotoCraftingBtn != null) _moddingEmptyGotoCraftingBtn.clicked -= HandleModdingEmptyGotoCrafting;
            if (_moddingStageWindow != null)
            {
                _moddingStageWindow.UnregisterCallback<PointerDownEvent>(OnModdingStagePointerDown);
                _moddingStageWindow.UnregisterCallback<PointerMoveEvent>(OnModdingStagePointerMove);
                _moddingStageWindow.UnregisterCallback<PointerUpEvent>(OnModdingStagePointerUp);
                _moddingStageWindow.UnregisterCallback<PointerCaptureOutEvent>(OnModdingStagePointerCaptureOut);
            }

            if (_isDraggingModdingWeapon && _moddingStageWindow != null && _moddingDragPointerId >= 0 && _moddingStageWindow.HasPointerCapture(_moddingDragPointerId))
            {
                _moddingStageWindow.ReleasePointer(_moddingDragPointerId);
            }
            _isDraggingModdingWeapon = false;
            _moddingDragPointerId = -1;
        }

        private void HandleModdingRotateLeft()
        {
            EmitClickFeedback();
            ModdingOrbitDeltaRequested?.Invoke(-35f, 0f);
        }

        private void HandleModdingRotateRight()
        {
            EmitClickFeedback();
            ModdingOrbitDeltaRequested?.Invoke(35f, 0f);
        }

        private void HandleModdingResetOrbit()
        {
            EmitClickFeedback();
            ModdingOrbitResetRequested?.Invoke();
        }

        private void HandleModdingZoomToggle()
        {
            EmitClickFeedback();
            SetModdingZoomState(!_moddingZoomActive, notify: true);
        }

        private void SetModdingZoomState(bool zoomed, bool notify)
        {
            _moddingZoomActive = zoomed;
            if (_moddingZoomBtn != null)
            {
                _moddingZoomBtn.text = _moddingZoomActive ? "TOTALE" : "ZOOM";
                _moddingZoomBtn.EnableInClassList("stage-focus-pill-active", _moddingZoomActive);
            }

            if (notify)
            {
                ModdingZoomToggled?.Invoke(_moddingZoomActive);
            }
        }

        private void OnModdingStagePointerDown(PointerDownEvent evt)
        {
            if (evt == null || (evt.button != 0 && evt.button != 1) || _moddingStageWindow == null)
            {
                return;
            }

            _isDraggingModdingWeapon = true;
            _moddingDragPointerId = evt.pointerId;
            _lastModdingDragPos = evt.position;
            _moddingStageWindow.CapturePointer(evt.pointerId);
            evt.StopPropagation();
        }

        private void OnModdingStagePointerMove(PointerMoveEvent evt)
        {
            if (!_isDraggingModdingWeapon || evt == null || evt.pointerId != _moddingDragPointerId)
            {
                return;
            }

            float dx = evt.position.x - _lastModdingDragPos.x;
            float dy = evt.position.y - _lastModdingDragPos.y;
            _lastModdingDragPos = evt.position;
            if (Mathf.Abs(dx) > 0.25f || Mathf.Abs(dy) > 0.25f)
            {
                ModdingOrbitDeltaRequested?.Invoke(dx * 0.55f, -dy * 0.35f);
            }

            evt.StopPropagation();
        }

        private void OnModdingStagePointerUp(PointerUpEvent evt)
        {
            if (!_isDraggingModdingWeapon || evt == null || evt.pointerId != _moddingDragPointerId)
            {
                return;
            }

            _isDraggingModdingWeapon = false;
            _moddingDragPointerId = -1;
            if (_moddingStageWindow != null && _moddingStageWindow.HasPointerCapture(evt.pointerId))
            {
                _moddingStageWindow.ReleasePointer(evt.pointerId);
            }

            evt.StopPropagation();
        }

        private void OnModdingStagePointerCaptureOut(PointerCaptureOutEvent evt)
        {
            if (!_isDraggingModdingWeapon)
            {
                return;
            }

            if (evt != null && _moddingDragPointerId >= 0 && evt.pointerId != _moddingDragPointerId)
            {
                return;
            }

            _isDraggingModdingWeapon = false;
            _moddingDragPointerId = -1;
        }

        private void HandleModdingEmptyGotoTrader()
        {
            EmitClickFeedback();
            _traderContractsMode = false;
            _traderOffersFilter = TraderItemFilter.Weapons;
            SelectTab(HubBunkerTab.Traders, notify: true);
        }

        private void HandleModdingEmptyGotoCrafting()
        {
            EmitClickFeedback();
            _craftingStationFilter = CraftingStationFilter.Workbench;
            _craftingGroupFilter = CraftingGroupFilter.Weapons;
            _craftingTierFilter = 0;
            _craftingSearchText = string.Empty;
            _craftingSearchInput?.SetValueWithoutNotify(string.Empty);
            SelectTab(HubBunkerTab.Crafting, notify: true);
        }

        private void HandleModdingEquipSlot1()
        {
            HandleModdingToggleSlot(0);
        }

        private void HandleModdingEquipSlot2()
        {
            HandleModdingToggleSlot(1);
        }

        private void HandleModdingToggleSlot(int slotIndex)
        {
            if (_session == null || _session.Profile == null || !_selectedModdingTarget.IsValid || _selectedModdingTarget.Kind != HubWeaponTargetKind.Stash)
            {
                return;
            }

            EmitClickFeedback();
            int equippedSlot = _session.Profile.GetEquippedSlotIndexForStashInstance(_selectedModdingTarget.InstanceId);
            bool isEquippedHere = equippedSlot == slotIndex && (slotIndex == 0 ? _takeMelee : _takeFirearm);

            if (isEquippedHere)
            {
                UnequipWeaponSlot(slotIndex == 0 ? ActiveWeaponSlot.Melee : ActiveWeaponSlot.Firearm);
                SetModdingFeedback(
                    string.Format(CultureInfo.InvariantCulture, "Waffe aus Slot {0} abgelegt (verbleibt im Lager).", slotIndex + 1),
                    isWarning: false);
                return;
            }

            ExecuteEquipWeaponInstanceInSlot(slotIndex, _selectedModdingTarget.InstanceId, fromModdingTab: true);
        }

        private void ExecuteEquipWeaponInstanceInSlot(int slotIndex, string stashInstanceId, bool fromModdingTab)
        {
            if (string.IsNullOrWhiteSpace(stashInstanceId))
            {
                return;
            }

            if (WeaponInstanceSelectInSlotRequested != null)
            {
                WeaponInstanceSelectInSlotRequested.Invoke(slotIndex, stashInstanceId);
                return;
            }

            if (_session == null)
            {
                return;
            }

            WeaponModdingActionResult res = _session.TrySelectWeaponInstanceInSlot(slotIndex, stashInstanceId);
            if (res.Succeeded)
            {
                if (slotIndex == 0) _takeMelee = true;
                else _takeFirearm = true;
                PersistDualSlotLoadoutChange();
            }

            if (fromModdingTab)
            {
                SetModdingFeedback(res.MessageDe, isWarning: !res.Succeeded);
            }
            else
            {
                SetLoadoutModFeedback(res.MessageDe, isWarning: !res.Succeeded);
            }

            Render();
        }

        private void HandleModdingStripAll()
        {
            if (!_selectedModdingTarget.IsValid)
            {
                return;
            }

            EmitClickFeedback();
            ClearModdingHoverPreview();

            if (ModDetachAllInstanceRequested != null)
            {
                ModDetachAllInstanceRequested.Invoke(_selectedModdingTarget);
                return;
            }

            if (_session == null)
            {
                return;
            }

            WeaponModdingActionResult res = _session.TryDetachAllModsFromInstance(_selectedModdingTarget);
            SetModdingFeedback(res.MessageDe, isWarning: !res.Succeeded);
            if (res.Succeeded)
            {
                PersistDualSlotLoadoutChange();
                _hasBroadcastModdingVisual = false;
            }

            Render();
        }

        private void ExecuteModAttachInstance(HubWeaponTarget target, string modItemId)
        {
            ClearModdingHoverPreview();

            if (ModAttachInstanceRequested != null)
            {
                ModAttachInstanceRequested.Invoke(target, modItemId);
                return;
            }

            if (_session == null)
            {
                return;
            }

            WeaponModdingActionResult res = _session.TryAttachModToInstance(target, modItemId);
            SetModdingFeedback(res.MessageDe, isWarning: !res.Succeeded);
            if (res.Succeeded)
            {
                PersistDualSlotLoadoutChange();
                _hasBroadcastModdingVisual = false;
            }

            Render();
        }

        private void ExecuteModDetachInstance(HubWeaponTarget target, WeaponAttachmentFlags flag)
        {
            ClearModdingHoverPreview();

            if (ModDetachInstanceRequested != null)
            {
                ModDetachInstanceRequested.Invoke(target, flag);
                return;
            }

            if (_session == null)
            {
                return;
            }

            WeaponModdingActionResult res = _session.TryDetachModFromInstance(target, flag);
            SetModdingFeedback(res.MessageDe, isWarning: !res.Succeeded);
            if (res.Succeeded)
            {
                PersistDualSlotLoadoutChange();
                _hasBroadcastModdingVisual = false;
            }

            Render();
        }

        private List<ModdingWeaponEntry> CollectOwnedFirearmEntries()
        {
            var entries = new List<ModdingWeaponEntry>(8);
            PlayerProfileState profile = _session != null ? _session.Profile : null;
            if (profile == null)
            {
                return entries;
            }

            profile.ReconcileStashGridWithLegacyContainer();
            ItemsAndLoadoutsConfig iCfg = _session.Config ?? ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCfg = _session.WeaponCatalog ?? WeaponCatalogConfig.Default();

            AppendFirearmEntriesFromGrid(entries, profile.StashGrid, HubWeaponTargetKind.Stash, profile, iCfg, wCfg);
            AppendFirearmEntriesFromGrid(entries, profile.LoadoutBackpackGrid, HubWeaponTargetKind.LoadoutBackpack, profile, iCfg, wCfg);
            AppendFirearmEntriesFromGrid(entries, profile.LoadoutSecureGrid, HubWeaponTargetKind.LoadoutSecure, profile, iCfg, wCfg);

            entries.Sort((a, b) =>
            {
                int rankCmp = a.SortRank.CompareTo(b.SortRank);
                if (rankCmp != 0) return rankCmp;
                int nameCmp = string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
                if (nameCmp != 0) return nameCmp;
                return string.Compare(a.Target.InstanceId, b.Target.InstanceId, StringComparison.Ordinal);
            });

            return entries;
        }

        private void AppendFirearmEntriesFromGrid(
            List<ModdingWeaponEntry> targetList,
            InventoryGrid grid,
            HubWeaponTargetKind kind,
            PlayerProfileState profile,
            ItemsAndLoadoutsConfig iCfg,
            WeaponCatalogConfig wCfg)
        {
            if (grid == null || grid.Placements == null)
            {
                return;
            }

            IReadOnlyList<GridItemPlacement> placements = grid.Placements;
            for (int i = 0; i < placements.Count; i++)
            {
                GridItemPlacement p = placements[i];
                if (p == null || p.Quantity <= 0 || string.IsNullOrWhiteSpace(p.ItemId))
                {
                    continue;
                }

                if (!wCfg.TryGetWeapon(p.ItemId, out WeaponDefinition wDef) || wDef.Slot != ActiveWeaponSlot.Firearm)
                {
                    continue;
                }

                int equippedSlot = kind == HubWeaponTargetKind.Stash
                    ? profile.GetEquippedSlotIndexForStashInstance(p.InstanceId)
                    : -1;
                if (equippedSlot == 0 && !_takeMelee) equippedSlot = -1;
                if (equippedSlot == 1 && !_takeFirearm) equippedSlot = -1;

                int sortRank = kind switch
                {
                    HubWeaponTargetKind.Stash when equippedSlot == 0 => 0,
                    HubWeaponTargetKind.Stash when equippedSlot == 1 => 1,
                    HubWeaponTargetKind.Stash => 2,
                    HubWeaponTargetKind.LoadoutBackpack => 3,
                    _ => 4
                };

                string displayName = WeaponUiFormatter.GetWeaponDisplayName(p.ItemId, iCfg);
                string caliber = WeaponUiFormatter.GetCaliberLabel(wDef.AmmoItemId);
                var target = new HubWeaponTarget(kind, p.InstanceId);

                targetList.Add(new ModdingWeaponEntry(
                    target,
                    p.ItemId,
                    displayName,
                    caliber,
                    p.Attachments,
                    equippedSlot,
                    sortRank));
            }
        }

        private static int FindModdingEntryIndex(List<ModdingWeaponEntry> entries, HubWeaponTarget target)
        {
            if (!target.IsValid)
            {
                return -1;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Target.Equals(target))
                {
                    return i;
                }
            }

            return -1;
        }

        private void RenderModdingView()
        {
            _moddingRenderFrame = Time.frameCount;
            _moddingPreviewActive = false;
            _moddingPreviewCandidateFlag = WeaponAttachmentFlags.None;

            if (_moddingZoomBtn != null)
            {
                _moddingZoomBtn.text = _moddingZoomActive ? "TOTALE" : "ZOOM";
                _moddingZoomBtn.EnableInClassList("stage-focus-pill-active", _moddingZoomActive);
            }

            bool showFeedback = !string.IsNullOrWhiteSpace(_moddingFeedbackMessage);
            SetVisible(_moddingFeedbackBanner, showFeedback);
            if (showFeedback)
            {
                RenderFeedbackBanner(_moddingFeedbackBanner, _moddingFeedbackText, _moddingFeedbackMessage, _moddingFeedbackIsWarning);
            }

            PlayerProfileState profile = _session != null ? _session.Profile : null;
            WeaponCatalogConfig wCfg = _session != null ? _session.WeaponCatalog : WeaponCatalogConfig.Default();

            List<ModdingWeaponEntry> entries = CollectOwnedFirearmEntries();

            if (_moddingWeaponCountPill != null)
            {
                _moddingWeaponCountPill.text = entries.Count == 1
                    ? "1 WAFFE"
                    : string.Format(CultureInfo.InvariantCulture, "{0} WAFFEN", entries.Count);
            }

            bool hasWeapons = entries.Count > 0;
            SetVisible(_moddingEmptyState, !hasWeapons);
            SetVisible(_moddingStatsPanel, hasWeapons);

            if (_moddingWeaponList != null)
            {
                _moddingWeaponList.Clear();
            }

            if (!hasWeapons)
            {
                _selectedModdingTarget = default;
                if (!_hasBroadcastModdingVisual ||
                    !string.IsNullOrEmpty(_lastBroadcastModdingWeaponId) ||
                    _lastBroadcastModdingMods != WeaponAttachmentFlags.None)
                {
                    _hasBroadcastModdingVisual = true;
                    _lastBroadcastModdingWeaponId = string.Empty;
                    _lastBroadcastModdingMods = WeaponAttachmentFlags.None;
                    ModdingSelectionChanged?.Invoke(string.Empty, WeaponAttachmentFlags.None);
                }

                if (_moddingSelectedLocationLabel != null)
                {
                    _moddingSelectedLocationLabel.text = "Keine Schusswaffe im Arsenal.";
                }
                if (_moddingEquipSlot1Btn != null) _moddingEquipSlot1Btn.SetEnabled(false);
                if (_moddingEquipSlot2Btn != null) _moddingEquipSlot2Btn.SetEnabled(false);
                if (_moddingDetailWeaponName != null) _moddingDetailWeaponName.text = "KEINE SCHUSSWAFFE";
                if (_moddingDetailFiremodes != null) _moddingDetailFiremodes.text = "—";
                if (_moddingDetailBadgesPill != null) _moddingDetailBadgesPill.text = "—";
                SetVisible(_moddingStripAllBtn, false);
                if (_moddingSlotsList != null)
                {
                    _moddingSlotsList.Clear();
                }
                return;
            }

            int selectedIndex = FindModdingEntryIndex(entries, _selectedModdingTarget);
            if (selectedIndex < 0)
            {
                selectedIndex = 0;
                _selectedModdingTarget = entries[0].Target;
            }

            ModdingWeaponEntry selected = entries[selectedIndex];

            // Broadcast selected weapon visual to 3D workbench showcase
            if (!_hasBroadcastModdingVisual ||
                !string.Equals(_lastBroadcastModdingWeaponId, selected.WeaponId, StringComparison.Ordinal) ||
                _lastBroadcastModdingMods != selected.Attachments)
            {
                _hasBroadcastModdingVisual = true;
                _lastBroadcastModdingWeaponId = selected.WeaponId;
                _lastBroadcastModdingMods = selected.Attachments;
                ModdingSelectionChanged?.Invoke(selected.WeaponId, selected.Attachments);
            }

            // 1. Left column: weapon instance list
            if (_moddingWeaponList != null)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    ModdingWeaponEntry entry = entries[i];
                    bool isSelected = i == selectedIndex;

                    var card = new Button(() =>
                    {
                        EmitClickFeedback();
                        _selectedModdingTarget = entry.Target;
                        _hasBroadcastModdingVisual = false;
                        ClearModdingHoverPreview();
                        RenderModdingView();
                    });
                    card.name = string.Format(
                        CultureInfo.InvariantCulture,
                        "modding-weapon-card-{0}-{1}",
                        entry.Target.Kind,
                        entry.Target.InstanceId);
                    card.AddToClassList("modding-weapon-card");
                    if (isSelected)
                    {
                        card.AddToClassList("modding-weapon-card-selected");
                    }
                    if (entry.EquippedSlotIndex == 0 || entry.EquippedSlotIndex == 1)
                    {
                        card.AddToClassList("modding-weapon-card-equipped");
                    }

                    var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                    icon.AddToClassList("modding-weapon-card-icon");
                    Texture2D tex = ResolveItemIcon(entry.WeaponId, ItemCategory.Firearm);
                    if (tex != null)
                    {
                        icon.style.backgroundImage = new StyleBackground(tex);
                    }

                    var copy = new VisualElement { pickingMode = PickingMode.Ignore };
                    copy.AddToClassList("modding-weapon-card-copy");

                    var titleRow = new VisualElement { pickingMode = PickingMode.Ignore };
                    titleRow.AddToClassList("modding-weapon-card-top");

                    var nameLbl = new Label(entry.DisplayName) { pickingMode = PickingMode.Ignore };
                    nameLbl.AddToClassList("modding-weapon-card-name");
                    titleRow.Add(nameLbl);

                    var locBadge = new Label(FormatModdingLocationBadge(entry)) { pickingMode = PickingMode.Ignore };
                    locBadge.AddToClassList("modding-loc-badge");
                    locBadge.AddToClassList(GetModdingLocationBadgeClass(entry));
                    titleRow.Add(locBadge);

                    var metaRow = new VisualElement { pickingMode = PickingMode.Ignore };
                    metaRow.AddToClassList("modding-weapon-card-meta");

                    var calLbl = new Label(entry.CaliberLabel) { pickingMode = PickingMode.Ignore };
                    calLbl.AddToClassList("modding-caliber-tag");
                    metaRow.Add(calLbl);

                    string badgesText = WeaponUiFormatter.FormatAttachmentBadgesSummary(entry.Attachments);
                    var modLbl = new Label(badgesText) { pickingMode = PickingMode.Ignore };
                    modLbl.AddToClassList("stash-mod-badges");
                    if (entry.Attachments != WeaponAttachmentFlags.None)
                    {
                        modLbl.AddToClassList("stash-mod-badges-modded");
                    }
                    metaRow.Add(modLbl);

                    copy.Add(titleRow);
                    copy.Add(metaRow);
                    card.Add(icon);
                    card.Add(copy);
                    _moddingWeaponList.Add(card);
                }
            }

            // Left footer: Slot 1 / Slot 2 actions
            bool isInStash = selected.Target.Kind == HubWeaponTargetKind.Stash;
            if (_moddingSelectedLocationLabel != null)
            {
                if (selected.Target.Kind == HubWeaponTargetKind.LoadoutBackpack)
                {
                    _moddingSelectedLocationLabel.text = "Im Rucksack gepackt — zum Ausrüsten zuerst ins Lager legen";
                }
                else if (selected.Target.Kind == HubWeaponTargetKind.LoadoutSecure)
                {
                    _moddingSelectedLocationLabel.text = "Im Secure gepackt — zum Ausrüsten zuerst ins Lager legen";
                }
                else if (selected.EquippedSlotIndex == 0)
                {
                    _moddingSelectedLocationLabel.text = "STANDORT: AUSGERÜSTET IN SLOT 1";
                }
                else if (selected.EquippedSlotIndex == 1)
                {
                    _moddingSelectedLocationLabel.text = "STANDORT: AUSGERÜSTET IN SLOT 2";
                }
                else
                {
                    _moddingSelectedLocationLabel.text = "STANDORT: IM LAGER (NICHT AUSGERÜSTET)";
                }
            }

            if (_moddingEquipSlot1Btn != null)
            {
                bool inSlot1 = isInStash && selected.EquippedSlotIndex == 0;
                _moddingEquipSlot1Btn.text = inSlot1 ? "AUS SLOT 1 ABLEGEN" : "IN SLOT 1";
                _moddingEquipSlot1Btn.SetEnabled(isInStash);
                _moddingEquipSlot1Btn.EnableInClassList("modding-slot-action-equipped", inSlot1);
            }

            if (_moddingEquipSlot2Btn != null)
            {
                bool inSlot2 = isInStash && selected.EquippedSlotIndex == 1;
                _moddingEquipSlot2Btn.text = inSlot2 ? "AUS SLOT 2 ABLEGEN" : "IN SLOT 2";
                _moddingEquipSlot2Btn.SetEnabled(isInStash);
                _moddingEquipSlot2Btn.EnableInClassList("modding-slot-action-equipped", inSlot2);
            }

            // 2. Center bottom: live stats
            WeaponStatsSnapshot currentStats = wCfg.BuildWeaponStatsSnapshot(selected.WeaponId, selected.Attachments);
            RenderModdingStats(currentStats, currentStats, showDelta: false);

            // 3. Right column: detail header + 6 mod slots
            if (_moddingDetailWeaponName != null)
            {
                _moddingDetailWeaponName.text = selected.DisplayName.ToUpperInvariant();
            }

            if (_moddingDetailFiremodes != null)
            {
                _moddingDetailFiremodes.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} · {1}",
                    selected.CaliberLabel,
                    WeaponUiFormatter.FormatSupportedFireModesDe(currentStats.SupportedFireModes));
            }

            if (_moddingDetailBadgesPill != null)
            {
                _moddingDetailBadgesPill.text = WeaponUiFormatter.FormatAttachmentBadgesSummary(selected.Attachments);
                _moddingDetailBadgesPill.EnableInClassList("micro-pill-moss", (selected.Attachments & WeaponAttachmentFlags.Suppressor) != 0);
            }

            bool hasAnyMountedMod = selected.Attachments != WeaponAttachmentFlags.None;
            SetVisible(_moddingStripAllBtn, hasAnyMountedMod);
            if (_moddingStripAllBtn != null)
            {
                _moddingStripAllBtn.SetEnabled(hasAnyMountedMod);
            }

            if (_moddingSlotsList != null)
            {
                _moddingSlotsList.Clear();
                wCfg.TryGetWeapon(selected.WeaponId, out WeaponDefinition weaponDef);
                for (int s = (int)WeaponModSlot.Muzzle; s <= (int)WeaponModSlot.Stock; s++)
                {
                    RenderModdingSlotCard(
                        _moddingSlotsList,
                        (WeaponModSlot)s,
                        selected,
                        weaponDef,
                        wCfg,
                        profile);
                }
            }
        }

        private void RenderModdingSlotCard(
            VisualElement parent,
            WeaponModSlot modSlot,
            ModdingWeaponEntry selected,
            WeaponDefinition weaponDef,
            WeaponCatalogConfig wCfg,
            PlayerProfileState profile)
        {
            List<WeaponAttachmentDefinition> slotDefs = wCfg.GetAttachmentsForSlot(modSlot);
            var compatible = new List<WeaponAttachmentDefinition>(slotDefs.Count);
            for (int i = 0; i < slotDefs.Count; i++)
            {
                if (weaponDef != null && weaponDef.SupportsAttachment(slotDefs[i].Flag))
                {
                    compatible.Add(slotDefs[i]);
                }
            }

            var card = new VisualElement();
            card.name = "modding-slot-card-" + modSlot;
            card.AddToClassList("modding-slot-card");

            var header = new VisualElement();
            header.AddToClassList("modding-slot-header");

            var slotNameLbl = new Label(WeaponUiFormatter.GetSlotLabelDe(modSlot));
            slotNameLbl.AddToClassList("modding-slot-header-title");
            header.Add(slotNameLbl);

            if (compatible.Count == 0)
            {
                card.AddToClassList("modding-slot-card-unsupported");
                var unsupLbl = new Label("Nicht unterstützt");
                unsupLbl.AddToClassList("modding-slot-unsupported-text");
                header.Add(unsupLbl);
                card.Add(header);
                parent.Add(card);
                return;
            }

            WeaponAttachmentFlags mountedFlag = wCfg.GetMountedFlagInSlot(selected.Attachments, modSlot);
            bool isMounted = mountedFlag != WeaponAttachmentFlags.None;
            WeaponAttachmentDefinition mountedDef = null;
            if (isMounted)
            {
                card.AddToClassList("modding-slot-card-mounted");
                wCfg.TryGetAttachmentByFlag(mountedFlag, out mountedDef);
            }

            var statusPill = new Label(isMounted ? "BELEGT" : "FREI");
            statusPill.AddToClassList("modding-slot-status-pill");
            statusPill.AddToClassList(isMounted ? "modding-slot-status-mounted" : "modding-slot-status-free");
            header.Add(statusPill);
            card.Add(header);

            if (isMounted && mountedDef != null)
            {
                var mountedRow = new VisualElement();
                mountedRow.AddToClassList("modding-mounted-row");

                var mIcon = new VisualElement { pickingMode = PickingMode.Ignore };
                mIcon.AddToClassList("modding-option-icon");
                Texture2D mTex = ResolveItemIcon(mountedDef.ItemId, ItemCategory.WeaponAttachment);
                if (mTex != null) mIcon.style.backgroundImage = new StyleBackground(mTex);

                var mCopy = new VisualElement { pickingMode = PickingMode.Ignore };
                mCopy.AddToClassList("modding-option-copy");
                var mTitle = new Label(string.Format(CultureInfo.InvariantCulture, "MONTIERT: {0}", mountedDef.DisplayName)) { pickingMode = PickingMode.Ignore };
                mTitle.AddToClassList("modding-option-name");
                var mTag = new Label(FormatCompactModEffectTag(mountedDef)) { pickingMode = PickingMode.Ignore };
                mTag.AddToClassList("modding-option-meta");
                mCopy.Add(mTitle);
                mCopy.Add(mTag);

                HubWeaponTarget capturedTarget = selected.Target;
                WeaponAttachmentFlags capturedFlag = mountedFlag;
                var detachBtn = new Button(() =>
                {
                    EmitClickFeedback();
                    ExecuteModDetachInstance(capturedTarget, capturedFlag);
                });
                detachBtn.name = "modding-detach-btn-" + modSlot;
                detachBtn.text = "ABMONTIEREN";
                detachBtn.AddToClassList("ghost-button");
                detachBtn.AddToClassList("modding-option-btn");
                detachBtn.AddToClassList("modding-detach-btn");
                RegisterModHoverPreview(detachBtn, mountedFlag, isDetach: true);
                RegisterModHoverPreview(mountedRow, mountedFlag, isDetach: true);

                mountedRow.Add(mIcon);
                mountedRow.Add(mCopy);
                mountedRow.Add(detachBtn);
                card.Add(mountedRow);
            }

            // Split remaining compatible mods into owned (first) and missing (below)
            var ownedList = new List<WeaponAttachmentDefinition>(compatible.Count);
            var missingList = new List<WeaponAttachmentDefinition>(compatible.Count);
            for (int i = 0; i < compatible.Count; i++)
            {
                WeaponAttachmentDefinition att = compatible[i];
                if (att.Flag == mountedFlag)
                {
                    continue;
                }

                int stashCount = profile != null ? profile.Stash.GetCount(att.ItemId) : 0;
                if (stashCount > 0)
                {
                    ownedList.Add(att);
                }
                else
                {
                    missingList.Add(att);
                }
            }

            for (int i = 0; i < ownedList.Count; i++)
            {
                WeaponAttachmentDefinition att = ownedList[i];
                int stashCount = profile != null ? profile.Stash.GetCount(att.ItemId) : 0;
                var row = new VisualElement();
                row.AddToClassList("modding-option-row");

                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("modding-option-icon");
                Texture2D tex = ResolveItemIcon(att.ItemId, ItemCategory.WeaponAttachment);
                if (tex != null) icon.style.backgroundImage = new StyleBackground(tex);

                var copy = new VisualElement { pickingMode = PickingMode.Ignore };
                copy.AddToClassList("modding-option-copy");
                var nameRow = new VisualElement { pickingMode = PickingMode.Ignore };
                nameRow.AddToClassList("modding-option-name-row");
                var nameLbl = new Label(att.DisplayName) { pickingMode = PickingMode.Ignore };
                nameLbl.AddToClassList("modding-option-name");
                var qtyLbl = new Label(string.Format(CultureInfo.InvariantCulture, "×{0}", stashCount)) { pickingMode = PickingMode.Ignore };
                qtyLbl.AddToClassList("modding-option-qty");
                nameRow.Add(nameLbl);
                nameRow.Add(qtyLbl);
                var metaLbl = new Label(FormatCompactModEffectTag(att)) { pickingMode = PickingMode.Ignore };
                metaLbl.AddToClassList("modding-option-meta");
                copy.Add(nameRow);
                copy.Add(metaLbl);

                HubWeaponTarget capturedTarget = selected.Target;
                string capturedModId = att.ItemId;
                var attachBtn = new Button(() =>
                {
                    EmitClickFeedback();
                    ExecuteModAttachInstance(capturedTarget, capturedModId);
                });
                attachBtn.name = "modding-attach-btn-" + att.ItemId;
                attachBtn.text = isMounted ? "TAUSCHEN" : "MONTIEREN";
                attachBtn.AddToClassList("secondary-button");
                attachBtn.AddToClassList("station-upgrade-btn-ready");
                attachBtn.AddToClassList("modding-option-btn");

                RegisterModHoverPreview(row, att.Flag, isDetach: false);
                RegisterModHoverPreview(attachBtn, att.Flag, isDetach: false);
                RegisterItemTooltip(row, att.ItemId, stashCount);

                row.Add(icon);
                row.Add(copy);
                row.Add(attachBtn);
                card.Add(row);
            }

            for (int i = 0; i < missingList.Count; i++)
            {
                WeaponAttachmentDefinition att = missingList[i];
                var row = new VisualElement();
                row.AddToClassList("modding-option-row");
                row.AddToClassList("modding-option-missing");

                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("modding-option-icon");
                Texture2D tex = ResolveItemIcon(att.ItemId, ItemCategory.WeaponAttachment);
                if (tex != null) icon.style.backgroundImage = new StyleBackground(tex);

                var copy = new VisualElement { pickingMode = PickingMode.Ignore };
                copy.AddToClassList("modding-option-copy");
                var nameRow = new VisualElement { pickingMode = PickingMode.Ignore };
                nameRow.AddToClassList("modding-option-name-row");
                var nameLbl = new Label(att.DisplayName) { pickingMode = PickingMode.Ignore };
                nameLbl.AddToClassList("modding-option-name");
                var qtyLbl = new Label("0 im Lager") { pickingMode = PickingMode.Ignore };
                qtyLbl.AddToClassList("modding-option-missing-qty");
                nameRow.Add(nameLbl);
                nameRow.Add(qtyLbl);
                var metaLbl = new Label(FormatCompactModEffectTag(att)) { pickingMode = PickingMode.Ignore };
                metaLbl.AddToClassList("modding-option-meta");
                copy.Add(nameRow);
                copy.Add(metaLbl);

                var linkActions = new VisualElement();
                linkActions.AddToClassList("modding-link-actions");

                CraftingRecipeDefinition recipe = FindCraftingRecipeForMod(att.ItemId);
                if (recipe != null)
                {
                    string capturedDisplayName = att.DisplayName;
                    var craftBtn = new Button(() =>
                    {
                        EmitClickFeedback();
                        _craftingStationFilter = CraftingStationFilter.Workbench;
                        _craftingGroupFilter = CraftingGroupFilter.Mods;
                        _craftingTierFilter = 0;
                        _craftingSearchText = capturedDisplayName;
                        _craftingSearchInput?.SetValueWithoutNotify(capturedDisplayName);
                        SelectTab(HubBunkerTab.Crafting, notify: true);
                    });
                    craftBtn.name = "modding-craft-link-" + att.ItemId;
                    craftBtn.text = "CRAFTEN →";
                    craftBtn.AddToClassList("ghost-button");
                    craftBtn.AddToClassList("modding-link-btn");
                    linkActions.Add(craftBtn);
                }

                string traderId = FindBestTraderIdForMod(att.ItemId);
                if (!string.IsNullOrEmpty(traderId))
                {
                    string capturedTraderId = traderId;
                    var traderBtn = new Button(() =>
                    {
                        EmitClickFeedback();
                        _traderContractsMode = false;
                        _selectedTraderId = capturedTraderId;
                        _traderOffersFilter = TraderItemFilter.Mods;
                        SelectTab(HubBunkerTab.Traders, notify: true);
                        TraderSelected?.Invoke(_selectedTraderId);
                    });
                    traderBtn.name = "modding-trader-link-" + att.ItemId;
                    traderBtn.text = "HÄNDLER →";
                    traderBtn.AddToClassList("ghost-button");
                    traderBtn.AddToClassList("modding-link-btn");
                    linkActions.Add(traderBtn);
                }

                RegisterModHoverPreview(row, att.Flag, isDetach: false);
                RegisterItemTooltip(row, att.ItemId, 1);

                row.Add(icon);
                row.Add(copy);
                row.Add(linkActions);
                card.Add(row);
            }

            parent.Add(card);
        }

        private void RegisterModHoverPreview(VisualElement element, WeaponAttachmentFlags flag, bool isDetach)
        {
            if (element == null || flag == WeaponAttachmentFlags.None)
            {
                return;
            }

            // Suppress synthetic PointerEnter fired immediately on the layout pass after RenderModdingView()
            // (e.g. when switching tabs or rebuilding slots directly beneath a stationary cursor).
            element.RegisterCallback<PointerEnterEvent>(_ =>
            {
                if (Time.frameCount > _moddingRenderFrame + 1)
                {
                    SetModdingHoverPreview(flag, isDetach);
                }
            });
            element.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (evt != null && evt.deltaPosition.sqrMagnitude > 0.01f &&
                    (!_moddingPreviewActive || _moddingPreviewCandidateFlag != flag))
                {
                    SetModdingHoverPreview(flag, isDetach);
                }
            });
            element.RegisterCallback<PointerLeaveEvent>(_ => ClearModdingHoverPreview());
        }

        private CraftingRecipeDefinition FindCraftingRecipeForMod(string modItemId)
        {
            BunkerAndCraftingConfig bCfg = _bunkerConfig ?? BunkerAndCraftingConfig.Default();
            if (bCfg == null || bCfg.Recipes == null || string.IsNullOrWhiteSpace(modItemId))
            {
                return null;
            }

            for (int i = 0; i < bCfg.Recipes.Count; i++)
            {
                if (string.Equals(bCfg.Recipes[i].OutputItemId, modItemId, StringComparison.Ordinal))
                {
                    return bCfg.Recipes[i];
                }
            }

            return null;
        }

        private string FindBestTraderIdForMod(string modItemId)
        {
            TraderCatalogConfig tCfg = _traderCatalog ?? TraderCatalogConfig.Default();
            if (tCfg == null || tCfg.Traders == null || string.IsNullOrWhiteSpace(modItemId))
            {
                return string.Empty;
            }

            string bestTraderId = string.Empty;
            int bestRep = int.MaxValue;
            for (int t = 0; t < tCfg.Traders.Count; t++)
            {
                TraderDefinition trader = tCfg.Traders[t];
                for (int o = 0; o < trader.Offers.Count; o++)
                {
                    TraderOfferDefinition offer = trader.Offers[o];
                    if (string.Equals(offer.ItemId, modItemId, StringComparison.Ordinal) &&
                        offer.RequiredRepLevel < bestRep)
                    {
                        bestRep = offer.RequiredRepLevel;
                        bestTraderId = trader.TraderId;
                    }
                }
            }

            return bestTraderId;
        }

        private void RenderModdingStats(WeaponStatsSnapshot cur, WeaponStatsSnapshot preview, bool showDelta)
        {
            string curDmg = cur.PelletCount > 1
                ? string.Format(CultureInfo.InvariantCulture, "{0}×{1}", cur.Damage, cur.PelletCount)
                : cur.Damage.ToString(CultureInfo.InvariantCulture);
            string prevDmg = preview.PelletCount > 1
                ? string.Format(CultureInfo.InvariantCulture, "{0}×{1}", preview.Damage, preview.PelletCount)
                : preview.Damage.ToString(CultureInfo.InvariantCulture);
            int curTotalDmg = cur.Damage * Math.Max(1, cur.PelletCount);
            int prevTotalDmg = preview.Damage * Math.Max(1, preview.PelletCount);
            ApplyStatLabel(_moddingStatDamage, curDmg, prevDmg, showDelta && curTotalDmg != prevTotalDmg, prevTotalDmg > curTotalDmg);

            ApplyStatLabel(
                _moddingStatMagazine,
                cur.MagazineCapacity.ToString(CultureInfo.InvariantCulture),
                preview.MagazineCapacity.ToString(CultureInfo.InvariantCulture),
                showDelta && cur.MagazineCapacity != preview.MagazineCapacity,
                preview.MagazineCapacity > cur.MagazineCapacity);

            ApplyStatLabel(
                _moddingStatReload,
                string.Format(CultureInfo.InvariantCulture, "{0:0.0} s", cur.ReloadSeconds),
                string.Format(CultureInfo.InvariantCulture, "{0:0.0} s", preview.ReloadSeconds),
                showDelta && Mathf.Abs(preview.ReloadSeconds - cur.ReloadSeconds) > 0.01f,
                preview.ReloadSeconds < cur.ReloadSeconds);

            string curNoise = cur.IsSuppressed
                ? string.Format(CultureInfo.InvariantCulture, "{0:0} m [SD]", cur.EffectiveNoiseRadius)
                : string.Format(CultureInfo.InvariantCulture, "{0:0} m", cur.EffectiveNoiseRadius);
            string prevNoise = preview.IsSuppressed
                ? string.Format(CultureInfo.InvariantCulture, "{0:0} m", preview.EffectiveNoiseRadius)
                : string.Format(CultureInfo.InvariantCulture, "{0:0} m", preview.EffectiveNoiseRadius);
            bool noiseChanged = showDelta && Mathf.Abs(preview.EffectiveNoiseRadius - cur.EffectiveNoiseRadius) > 0.25f;
            ApplyStatLabel(_moddingStatNoise, curNoise, prevNoise, noiseChanged, preview.EffectiveNoiseRadius < cur.EffectiveNoiseRadius);
            if (!noiseChanged && _moddingStatNoise != null)
            {
                _moddingStatNoise.EnableInClassList("stat-moss", cur.IsSuppressed);
                _moddingStatNoise.EnableInClassList("stat-amber", !cur.IsSuppressed);
            }
            else if (_moddingStatNoise != null)
            {
                _moddingStatNoise.RemoveFromClassList("stat-moss");
                _moddingStatNoise.RemoveFromClassList("stat-amber");
            }

            ApplyStatLabel(
                _moddingStatWeight,
                string.Format(CultureInfo.InvariantCulture, "{0:0.0} kg", cur.WeightKg),
                string.Format(CultureInfo.InvariantCulture, "{0:0.0} kg", preview.WeightKg),
                showDelta && Mathf.Abs(preview.WeightKg - cur.WeightKg) > 0.01f,
                preview.WeightKg < cur.WeightKg);

            ApplyStatLabel(
                _moddingStatEffRange,
                string.Format(CultureInfo.InvariantCulture, "{0:0} m", cur.EffectiveRangeMeters),
                string.Format(CultureInfo.InvariantCulture, "{0:0} m", preview.EffectiveRangeMeters),
                showDelta && Mathf.Abs(preview.EffectiveRangeMeters - cur.EffectiveRangeMeters) > 0.25f,
                preview.EffectiveRangeMeters > cur.EffectiveRangeMeters);

            ApplyStatLabel(
                _moddingStatMaxRange,
                string.Format(CultureInfo.InvariantCulture, "{0:0} m", cur.MaxBallisticRangeMeters),
                string.Format(CultureInfo.InvariantCulture, "{0:0} m", preview.MaxBallisticRangeMeters),
                showDelta && Mathf.Abs(preview.MaxBallisticRangeMeters - cur.MaxBallisticRangeMeters) > 0.25f,
                preview.MaxBallisticRangeMeters > cur.MaxBallisticRangeMeters);

            ApplyStatLabel(
                _moddingStatVelocity,
                string.Format(CultureInfo.InvariantCulture, "{0:0} m/s", cur.MuzzleVelocityMps),
                string.Format(CultureInfo.InvariantCulture, "{0:0} m/s", preview.MuzzleVelocityMps),
                showDelta && Mathf.Abs(preview.MuzzleVelocityMps - cur.MuzzleVelocityMps) > 0.5f,
                preview.MuzzleVelocityMps > cur.MuzzleVelocityMps);

            string curZoom = string.Format(
                CultureInfo.InvariantCulture,
                "{0} · {1:0} m",
                WeaponUiFormatter.GetZoomLabelDe(cur),
                cur.ZeroingRangeMeters);
            string prevZoom = string.Format(
                CultureInfo.InvariantCulture,
                "{0} · {1:0} m",
                WeaponUiFormatter.GetZoomLabelDe(preview),
                preview.ZeroingRangeMeters);
            bool zoomChanged = showDelta &&
                               (Mathf.Abs(preview.AdsZoomFovDropDegrees - cur.AdsZoomFovDropDegrees) > 0.25f ||
                                cur.ActiveOpticFlag != preview.ActiveOpticFlag ||
                                Mathf.Abs(preview.ZeroingRangeMeters - cur.ZeroingRangeMeters) > 0.5f);
            ApplyStatLabel(
                _moddingStatZoom,
                curZoom,
                prevZoom,
                zoomChanged,
                preview.AdsZoomFovDropDegrees >= cur.AdsZoomFovDropDegrees);
            if (_moddingStatZoom != null)
            {
                _moddingStatZoom.EnableInClassList("mod-stat-val-optic", !zoomChanged && (cur.HasScope3x || cur.HasScope6x));
            }

            string curHandling = string.Format(CultureInfo.InvariantCulture, "{0:0.0}° / {1:0.00}×", cur.SpreadAdsDegrees, cur.RecoilScale);
            string prevHandling = string.Format(CultureInfo.InvariantCulture, "{0:0.0}° / {1:0.00}×", preview.SpreadAdsDegrees, preview.RecoilScale);
            float spreadDelta = preview.SpreadAdsDegrees - cur.SpreadAdsDegrees;
            float recoilDelta = preview.RecoilScale - cur.RecoilScale;
            bool handlingChanged = showDelta && (Mathf.Abs(spreadDelta) > 0.02f || Mathf.Abs(recoilDelta) > 0.005f);
            bool handlingBetter = (spreadDelta + recoilDelta * 2f) < 0f;
            ApplyStatLabel(_moddingStatHandling, curHandling, prevHandling, handlingChanged, handlingBetter);
        }

        private static void ApplyStatLabel(Label label, string currentText, string previewText, bool hasDelta, bool isBetter)
        {
            if (label == null)
            {
                return;
            }

            label.RemoveFromClassList("mod-stat-delta-better");
            label.RemoveFromClassList("mod-stat-delta-worse");

            if (hasDelta)
            {
                label.text = string.Format(CultureInfo.InvariantCulture, "{0} → {1}", currentText, previewText);
                label.AddToClassList(isBetter ? "mod-stat-delta-better" : "mod-stat-delta-worse");
            }
            else
            {
                label.text = currentText;
            }
        }

        private static string FormatModdingLocationBadge(ModdingWeaponEntry entry)
        {
            if (entry.Target.Kind == HubWeaponTargetKind.LoadoutBackpack) return "RUCKSACK";
            if (entry.Target.Kind == HubWeaponTargetKind.LoadoutSecure) return "SECURE";
            if (entry.EquippedSlotIndex == 0) return "SLOT 1";
            if (entry.EquippedSlotIndex == 1) return "SLOT 2";
            return "LAGER";
        }

        private static string GetModdingLocationBadgeClass(ModdingWeaponEntry entry)
        {
            if (entry.Target.Kind == HubWeaponTargetKind.LoadoutBackpack) return "modding-loc-badge-pack";
            if (entry.Target.Kind == HubWeaponTargetKind.LoadoutSecure) return "modding-loc-badge-secure";
            if (entry.EquippedSlotIndex == 0) return "modding-loc-badge-slot1";
            if (entry.EquippedSlotIndex == 1) return "modding-loc-badge-slot2";
            return "modding-loc-badge-stash";
        }

        private static string FormatCompactModEffectTag(WeaponAttachmentDefinition att)
        {
            if (att == null)
            {
                return string.Empty;
            }

            var parts = new List<string>(3);
            if (Mathf.Abs(att.NoiseRadiusMultiplier - 1f) >= 0.01f)
            {
                parts.Add(string.Format(CultureInfo.InvariantCulture, "{0:+0;-0}% Lärm", Mathf.RoundToInt((att.NoiseRadiusMultiplier - 1f) * 100f)));
            }
            if (Mathf.Abs(att.RecoilMultiplier - 1f) >= 0.01f)
            {
                parts.Add(string.Format(CultureInfo.InvariantCulture, "{0:+0;-0}% Rückst.", Mathf.RoundToInt((att.RecoilMultiplier - 1f) * 100f)));
            }
            if (Mathf.Abs(att.SpreadAdsMultiplier - 1f) >= 0.01f)
            {
                parts.Add(string.Format(CultureInfo.InvariantCulture, "{0:+0;-0}% Streuung", Mathf.RoundToInt((att.SpreadAdsMultiplier - 1f) * 100f)));
            }
            if (Mathf.Abs(att.ReloadSecondsMultiplier - 1f) >= 0.01f)
            {
                parts.Add(string.Format(CultureInfo.InvariantCulture, "{0:+0;-0}% Reload", Mathf.RoundToInt((att.ReloadSecondsMultiplier - 1f) * 100f)));
            }
            if (att.ExtraMagazineRatio > 0.001f || att.ExtraMagazineMinBonus > 0)
            {
                parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0}% Mag.", Mathf.RoundToInt(att.ExtraMagazineRatio * 100f)));
            }
            if (att.AdsZoomFovDropDegrees > 0.5f)
            {
                parts.Add(string.Format(CultureInfo.InvariantCulture, "-{0:0}° FOV", att.AdsZoomFovDropDegrees));
            }
            if (Mathf.Abs(att.MuzzleVelocityMultiplier - 1f) >= 0.01f)
            {
                parts.Add(string.Format(CultureInfo.InvariantCulture, "{0:+0;-0}% v0", Mathf.RoundToInt((att.MuzzleVelocityMultiplier - 1f) * 100f)));
            }

            if (parts.Count == 0)
            {
                return WeaponUiFormatter.GetAttachmentBadgeTag(att.Flag);
            }

            return string.Join(" · ", parts.GetRange(0, Math.Min(3, parts.Count)));
        }
    }
}
