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
        private void RenderLoadoutView()
        {
            RenderStashFilterPills();
            RenderStashList();

            ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCfg = _session != null ? _session.WeaponCatalog : WeaponCatalogConfig.Default();
            PlayerProfileState profile = _session != null ? _session.Profile : null;

            string selectedMeleeId = profile != null ? profile.SelectedMeleeWeaponId : cfg.MeleeWeaponId;
            string selectedFirearmId = profile != null ? profile.SelectedFirearmWeaponId : cfg.FirearmWeaponId;
            string selectedAmmoId = profile != null ? profile.SelectedAmmoItemId : cfg.AmmoItemId;
            WeaponAttachmentFlags equippedMods = profile != null ? profile.EquippedFirearmAttachments : WeaponAttachmentFlags.None;

            bool hasMelee = profile != null && profile.Stash.GetCount(selectedMeleeId) > 0;
            bool hasFirearm = profile != null && profile.Stash.GetCount(selectedFirearmId) > 0;
            bool hasAntidote = profile != null && profile.Stash.GetCount(cfg.AntidoteItemId) > 0;
            int availAmmo = profile != null ? profile.Stash.GetCount(selectedAmmoId) : 0;
            bool infected = IsCurrentlyInfected();
            int credits = profile != null ? profile.Credits : 0;

            WeaponStatsSnapshot meleeStats = _session != null
                ? _session.GetSelectedWeaponStatsSnapshot(ActiveWeaponSlot.Melee)
                : wCfg.BuildWeaponStatsSnapshot(selectedMeleeId, WeaponAttachmentFlags.None);
            WeaponStatsSnapshot firearmStats = _session != null
                ? _session.GetSelectedWeaponStatsSnapshot(ActiveWeaponSlot.Firearm)
                : wCfg.BuildWeaponStatsSnapshot(selectedFirearmId, equippedMods);

            if (_loadoutSectorPill != null)
            {
                SectorDefinition sec = (_sectorCatalog ?? SectorCatalogConfig.Default()).FindById(_selectedSectorId);
                _loadoutSectorPill.text = sec != null ? sec.Code : "SEKTOR 01";
            }

            bool showModFeedback = !string.IsNullOrWhiteSpace(_loadoutModFeedbackMessage);
            SetVisible(_loadoutModFeedbackBanner, showModFeedback);
            if (showModFeedback)
            {
                RenderFeedbackBanner(_loadoutModFeedbackBanner, _loadoutModFeedbackText, _loadoutModFeedbackMessage, _loadoutModFeedbackIsWarning);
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

            // Dynamic weapon & ammo rows
            string meleeName = WeaponUiFormatter.GetWeaponDisplayName(selectedMeleeId, cfg);
            string firearmName = WeaponUiFormatter.GetWeaponDisplayName(selectedFirearmId, cfg);
            ApplyTexture(_loadoutIconMelee, ResolveItemIcon(selectedMeleeId, ItemCategory.MeleeWeapon));
            ApplyTexture(_loadoutIconFirearm, ResolveItemIcon(selectedFirearmId, ItemCategory.Firearm));
            ApplyTexture(_loadoutIconAmmo, ResolveItemIcon(selectedAmmoId, ItemCategory.Ammo));
            ApplyTexture(_slotMeleeIcon, ResolveItemIcon(selectedMeleeId, ItemCategory.MeleeWeapon));
            ApplyTexture(_slotFirearmIcon, ResolveItemIcon(selectedFirearmId, ItemCategory.Firearm));

            if (_loadoutMeleeTitle != null) _loadoutMeleeTitle.text = meleeName;
            if (_loadoutMeleeSub != null)
            {
                _loadoutMeleeSub.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Nahkampf · {0} DMG · {1:0} m Lärm",
                    meleeStats.Damage,
                    meleeStats.EffectiveNoiseRadius);
            }

            if (_loadoutFirearmTitle != null) _loadoutFirearmTitle.text = firearmName;
            if (_loadoutFirearmSub != null)
            {
                string dmgText = firearmStats.PelletCount > 1
                    ? string.Format(CultureInfo.InvariantCulture, "{0}×{1} DMG", firearmStats.Damage, firearmStats.PelletCount)
                    : string.Format(CultureInfo.InvariantCulture, "{0} DMG", firearmStats.Damage);
                _loadoutFirearmSub.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Kaliber {0} · {1} · {2} Schuss",
                    WeaponUiFormatter.GetCaliberLabel(selectedAmmoId),
                    dmgText,
                    firearmStats.MagazineCapacity);
            }

            RenderWeaponChoiceStrip(_loadoutMeleeChoices, ActiveWeaponSlot.Melee, selectedMeleeId, wCfg, cfg, profile);
            RenderWeaponChoiceStrip(_loadoutFirearmChoices, ActiveWeaponSlot.Firearm, selectedFirearmId, wCfg, cfg, profile);

            if (_loadoutAmmoTitle != null)
            {
                _loadoutAmmoTitle.text = cfg.GetDisplayName(selectedAmmoId);
            }

            // Loadout toggles & stepper
            UpdateToggle(_toggleMeleeButton, _takeMelee && hasMelee, hasMelee, "AKTIV", "OHNE", "toggle-on");
            UpdateToggle(_toggleFirearmButton, _takeFirearm && hasFirearm, hasFirearm, "AKTIV", "OHNE", "toggle-on");
            UpdateToggle(_toggleSecureAntidoteButton, _secureAntidote && hasAntidote, hasAntidote, "GESCHÜTZT", "NICHT DABEI", "toggle-secure");

            if (_ammoAvailSub != null)
            {
                _ammoAvailSub.text = string.Format(CultureInfo.InvariantCulture, "Verfügbar im Lager ({0}): {1}", WeaponUiFormatter.GetCaliberLabel(selectedAmmoId), availAmmo);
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

            // Interactive 4-Slot Firearm Modding Panel & Live Stats
            RenderFirearmModdingPanel(selectedFirearmId, equippedMods, firearmStats, hasFirearm, wCfg, cfg, profile);

            // Paper-Doll live slots & Gear Stats
            bool meleeEquipped = _takeMelee && hasMelee;
            bool firearmEquipped = _takeFirearm && hasFirearm;

            UpdatePaperDollSlot(_slotMelee, _slotMeleeValue, meleeEquipped, meleeName, "Leer");
            string modTagSummary = WeaponUiFormatter.FormatAttachmentBadgesSummary(equippedMods);
            string firearmSlotText = equippedMods != WeaponAttachmentFlags.None
                ? string.Format(CultureInfo.InvariantCulture, "{0} ({1})", firearmName, modTagSummary)
                : firearmName;
            UpdatePaperDollSlot(_slotFirearm, _slotFirearmValue, firearmEquipped, firearmSlotText, "Leer");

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
                    _statNoiseValue.text = WeaponUiFormatter.FormatNoiseProfileDe(firearmStats, out bool isStealth);
                    _statNoiseValue.AddToClassList(isStealth ? "stat-moss" : "stat-amber");
                }
                else
                {
                    _statNoiseValue.text = WeaponUiFormatter.FormatNoiseProfileDe(meleeStats, out _);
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

        private void RenderWeaponChoiceStrip(
            VisualElement container,
            ActiveWeaponSlot slot,
            string selectedWeaponId,
            WeaponCatalogConfig weaponCatalog,
            ItemsAndLoadoutsConfig itemsConfig,
            PlayerProfileState profile)
        {
            if (container == null)
            {
                return;
            }

            container.Clear();
            List<WeaponDefinition> weapons = weaponCatalog.GetWeaponsBySlot(slot);
            int ownedCount = 0;

            for (int i = 0; i < weapons.Count; i++)
            {
                WeaponDefinition def = weapons[i];
                bool isOwned = profile != null && profile.Stash.GetCount(def.WeaponId) > 0;
                if (!isOwned)
                {
                    continue;
                }

                ownedCount++;
                bool isSelected = string.Equals(def.WeaponId, selectedWeaponId, StringComparison.Ordinal);
                string capturedWeaponId = def.WeaponId;
                var btn = new Button(() =>
                {
                    EmitClickFeedback();
                    WeaponSelectRequested?.Invoke(slot, capturedWeaponId);
                });
                btn.name = "select-weapon-" + def.WeaponId;
                btn.text = WeaponUiFormatter.GetWeaponDisplayName(def.WeaponId, itemsConfig);
                btn.AddToClassList("weapon-choice-btn");
                if (isSelected)
                {
                    btn.AddToClassList("weapon-choice-btn-active");
                }

                container.Add(btn);
            }

            if (ownedCount == 0)
            {
                var empty = new Label("Keine Waffe im Stash");
                empty.AddToClassList("control-sub");
                container.Add(empty);
            }
        }

        private void RenderFirearmModdingPanel(
            string selectedFirearmId,
            WeaponAttachmentFlags equippedMods,
            WeaponStatsSnapshot stats,
            bool hasFirearmInStash,
            WeaponCatalogConfig weaponCatalog,
            ItemsAndLoadoutsConfig itemsConfig,
            PlayerProfileState profile)
        {
            if (_loadoutModdingPanel == null)
            {
                return;
            }

            string firearmName = WeaponUiFormatter.GetWeaponDisplayName(selectedFirearmId, itemsConfig);
            if (_loadoutModHeaderTitle != null)
            {
                _loadoutModHeaderTitle.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "WAFFEN-MODS · {0}",
                    firearmName.ToUpperInvariant());
            }

            if (_loadoutModBadgesPill != null)
            {
                _loadoutModBadgesPill.text = WeaponUiFormatter.FormatAttachmentBadgesSummary(equippedMods);
                _loadoutModBadgesPill.RemoveFromClassList("micro-pill-moss");
                if ((equippedMods & WeaponAttachmentFlags.Suppressor) != 0)
                {
                    _loadoutModBadgesPill.AddToClassList("micro-pill-moss");
                }
            }

            if (_loadoutStatDamage != null)
            {
                _loadoutStatDamage.text = stats.PelletCount > 1
                    ? string.Format(CultureInfo.InvariantCulture, "{0}×{1}", stats.Damage, stats.PelletCount)
                    : stats.Damage.ToString(CultureInfo.InvariantCulture);
            }

            if (_loadoutStatMagazine != null)
            {
                _loadoutStatMagazine.text = stats.MagazineCapacity.ToString(CultureInfo.InvariantCulture);
            }

            if (_loadoutStatReload != null)
            {
                _loadoutStatReload.text = string.Format(CultureInfo.InvariantCulture, "{0:0.0} s", stats.ReloadSeconds);
            }

            if (_loadoutStatNoise != null)
            {
                _loadoutStatNoise.text = stats.IsSuppressed
                    ? string.Format(CultureInfo.InvariantCulture, "{0:0} m [SD]", stats.EffectiveNoiseRadius)
                    : string.Format(CultureInfo.InvariantCulture, "{0:0} m", stats.EffectiveNoiseRadius);
                _loadoutStatNoise.RemoveFromClassList("stat-moss");
                _loadoutStatNoise.RemoveFromClassList("stat-amber");
                _loadoutStatNoise.AddToClassList(stats.IsSuppressed ? "stat-moss" : "stat-amber");
            }

            if (_loadoutStatWeight != null)
            {
                _loadoutStatWeight.text = string.Format(CultureInfo.InvariantCulture, "{0:0.0} kg", stats.WeightKg);
            }

            if (_loadoutModSlotsGrid == null)
            {
                return;
            }

            _loadoutModSlotsGrid.Clear();
            weaponCatalog.TryGetWeapon(selectedFirearmId, out WeaponDefinition weaponDef);

            for (int s = (int)WeaponModSlot.Muzzle; s <= (int)WeaponModSlot.Rail; s++)
            {
                WeaponModSlot modSlot = (WeaponModSlot)s;
                AddModSlotCard(_loadoutModSlotsGrid, modSlot, weaponDef, equippedMods, hasFirearmInStash, weaponCatalog, itemsConfig, profile);
            }
        }

        private void AddModSlotCard(
            VisualElement grid,
            WeaponModSlot modSlot,
            WeaponDefinition weaponDef,
            WeaponAttachmentFlags equippedMods,
            bool hasFirearmInStash,
            WeaponCatalogConfig weaponCatalog,
            ItemsAndLoadoutsConfig itemsConfig,
            PlayerProfileState profile)
        {
            WeaponAttachmentFlags flag = WeaponUiFormatter.GetFlagForSlot(modSlot);
            string modItemId = weaponCatalog.GetAttachmentItemId(flag);
            string modName = weaponCatalog.TryGetAttachmentByFlag(flag, out WeaponAttachmentDefinition attDef)
                ? attDef.DisplayName
                : itemsConfig.GetDisplayName(modItemId);

            bool isMounted = (equippedMods & flag) != 0;
            bool isSupported = weaponDef != null && weaponDef.SupportsAttachment(flag);
            int stashCount = profile != null ? profile.Stash.GetCount(modItemId) : 0;

            var card = new VisualElement();
            card.name = "mod-slot-card-" + modSlot;
            card.AddToClassList("mod-slot-card");
            if (isMounted)
            {
                card.AddToClassList("mod-slot-card-mounted");
            }
            else if (!isSupported && stashCount > 0)
            {
                card.AddToClassList("mod-slot-card-incompat");
            }

            var top = new VisualElement();
            top.AddToClassList("mod-slot-card-top");

            var icon = new VisualElement();
            icon.AddToClassList("mod-slot-icon");
            Texture2D iconTex = ResolveItemIcon(modItemId, ItemCategory.WeaponAttachment);
            if (iconTex != null)
            {
                icon.style.backgroundImage = new StyleBackground(iconTex);
            }

            var textCol = new VisualElement();
            textCol.AddToClassList("mod-slot-text-col");

            var slotLbl = new Label(string.Format(
                CultureInfo.InvariantCulture,
                "{0} {1}",
                WeaponUiFormatter.GetSlotLabelDe(modSlot),
                WeaponUiFormatter.GetAttachmentBadgeTag(flag)));
            slotLbl.AddToClassList("mod-slot-title");

            string stateText;
            if (isMounted)
            {
                stateText = string.Format(CultureInfo.InvariantCulture, "AKTIV · {0}", modName);
            }
            else if (!isSupported)
            {
                stateText = "NICHT KOMPATIBEL";
            }
            else if (stashCount > 0)
            {
                stateText = string.Format(CultureInfo.InvariantCulture, "{0} (×{1})", modName, stashCount);
            }
            else
            {
                stateText = "LEER (0 im Stash)";
            }

            var stateLbl = new Label(stateText);
            stateLbl.AddToClassList("mod-slot-state");

            textCol.Add(slotLbl);
            textCol.Add(stateLbl);
            top.Add(icon);
            top.Add(textCol);
            card.Add(top);

            Button actionBtn;
            if (isMounted)
            {
                WeaponAttachmentFlags capturedFlag = flag;
                actionBtn = new Button(() =>
                {
                    EmitClickFeedback();
                    ModDetachRequested?.Invoke(capturedFlag);
                });
                actionBtn.text = "ENTFERNEN";
                actionBtn.AddToClassList("ghost-button");
                actionBtn.SetEnabled(true);
            }
            else
            {
                string capturedModId = modItemId;
                actionBtn = new Button(() =>
                {
                    EmitClickFeedback();
                    ModAttachRequested?.Invoke(capturedModId);
                });

                if (!isSupported && stashCount > 0)
                {
                    actionBtn.text = "INKOMPATIBEL";
                    actionBtn.AddToClassList("secondary-button");
                    actionBtn.AddToClassList("mod-slot-btn-incompat");
                    actionBtn.SetEnabled(hasFirearmInStash);
                }
                else if (!isSupported)
                {
                    actionBtn.text = "INKOMPATIBEL";
                    actionBtn.AddToClassList("ghost-button");
                    actionBtn.SetEnabled(false);
                }
                else if (stashCount > 0)
                {
                    actionBtn.text = "MONTIEREN";
                    actionBtn.AddToClassList("secondary-button");
                    actionBtn.AddToClassList("station-upgrade-btn-ready");
                    actionBtn.SetEnabled(hasFirearmInStash);
                }
                else
                {
                    actionBtn.text = "NICHT IM STASH";
                    actionBtn.AddToClassList("ghost-button");
                    actionBtn.SetEnabled(false);
                }
            }

            actionBtn.name = "mod-slot-btn-" + modSlot;
            actionBtn.AddToClassList("mod-slot-action-btn");
            card.Add(actionBtn);
            grid.Add(card);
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

    }
}
