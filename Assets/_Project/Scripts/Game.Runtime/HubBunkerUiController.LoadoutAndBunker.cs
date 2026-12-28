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

            string slot1Id = profile != null ? (profile.SelectedSlot1WeaponId ?? string.Empty) : cfg.MeleeWeaponId;
            string slot2Id = profile != null ? (profile.SelectedSlot2WeaponId ?? string.Empty) : cfg.FirearmWeaponId;
            WeaponAttachmentFlags slot1Mods = profile != null ? profile.EquippedSlot1Attachments : WeaponAttachmentFlags.None;
            WeaponAttachmentFlags slot2Mods = profile != null ? profile.EquippedSlot2Attachments : WeaponAttachmentFlags.None;
            string slot1AmmoId = profile != null ? (profile.SelectedSlot1AmmoItemId ?? string.Empty) : string.Empty;
            string slot2AmmoId = profile != null ? (profile.SelectedSlot2AmmoItemId ?? string.Empty) : cfg.AmmoItemId;

            bool hasSlot1 = !string.IsNullOrWhiteSpace(slot1Id) && profile != null && profile.Stash.GetCount(slot1Id) > 0;
            bool sameWeaponInBoth = _takeMelee && hasSlot1 && !string.IsNullOrWhiteSpace(slot1Id) && string.Equals(slot1Id, slot2Id, StringComparison.Ordinal);
            bool hasSlot2 = !string.IsNullOrWhiteSpace(slot2Id) && profile != null && profile.Stash.GetCount(slot2Id) >= (sameWeaponInBoth ? 2 : 1);
            bool slot1Equipped = _takeMelee && hasSlot1;
            bool slot2Equipped = _takeFirearm && hasSlot2;
            bool slot1IsFirearm = slot1Equipped && wCfg.TryGetWeapon(slot1Id, out WeaponDefinition d1) && d1.Slot == ActiveWeaponSlot.Firearm;
            bool slot2IsFirearm = slot2Equipped && wCfg.TryGetWeapon(slot2Id, out WeaponDefinition d2) && d2.Slot == ActiveWeaponSlot.Firearm;
            bool bothFirearms = slot1IsFirearm && slot2IsFirearm;

            string selectedAmmoId = slot2IsFirearm && !string.IsNullOrWhiteSpace(slot2AmmoId)
                ? slot2AmmoId
                : (slot1IsFirearm && !string.IsNullOrWhiteSpace(slot1AmmoId) ? slot1AmmoId : (profile != null ? profile.SelectedAmmoItemId : cfg.AmmoItemId));
            int availAmmo = profile != null ? profile.Stash.GetCount(selectedAmmoId) : 0;
            int packedAmmo = profile != null ? profile.GetTotalPackedLoadoutCount(selectedAmmoId) : 0;
            bool infected = IsCurrentlyInfected();
            int credits = profile != null ? profile.Credits : 0;

            WeaponStatsSnapshot slot1Stats = slot1Equipped
                ? (_session != null
                    ? _session.GetSelectedWeaponStatsSnapshotForSlot(0)
                    : wCfg.BuildWeaponStatsSnapshot(slot1Id, slot1IsFirearm ? slot1Mods : WeaponAttachmentFlags.None))
                : default;
            WeaponStatsSnapshot slot2Stats = slot2Equipped
                ? (_session != null
                    ? _session.GetSelectedWeaponStatsSnapshotForSlot(1)
                    : wCfg.BuildWeaponStatsSnapshot(slot2Id, slot2IsFirearm ? slot2Mods : WeaponAttachmentFlags.None))
                : default;

            // Choose which firearm slot is active in the modding panel
            if (slot1IsFirearm && !slot2IsFirearm)
            {
                _activeModdingWeaponSlot = 0;
            }
            else if (slot2IsFirearm && !slot1IsFirearm)
            {
                _activeModdingWeaponSlot = 1;
            }
            else if (bothFirearms)
            {
                _activeModdingWeaponSlot = (_activeModdingWeaponSlot == 0 || _activeModdingWeaponSlot == 1) ? _activeModdingWeaponSlot : 1;
            }

            bool anyFirearmEquipped = slot1IsFirearm || slot2IsFirearm;
            string modFirearmId = _activeModdingWeaponSlot == 0 ? slot1Id : slot2Id;
            WeaponAttachmentFlags modFirearmAtt = _activeModdingWeaponSlot == 0 ? slot1Mods : slot2Mods;
            WeaponStatsSnapshot modFirearmStats = _activeModdingWeaponSlot == 0 ? slot1Stats : slot2Stats;
            bool hasModFirearm = _activeModdingWeaponSlot == 0 ? slot1IsFirearm : slot2IsFirearm;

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

            // Dual general weapon drop-slots (#199: Slot 1 & Slot 2 accept melee OR firearm; compact #173: no inline stats line)
            string slot1Name = slot1Equipped ? WeaponUiFormatter.GetWeaponDisplayName(slot1Id, cfg) : "Leer";
            string slot2Name = slot2Equipped ? WeaponUiFormatter.GetWeaponDisplayName(slot2Id, cfg) : "Leer";
            ApplyTexture(_loadoutIconMelee, slot1Equipped ? ResolveItemIcon(slot1Id, slot1IsFirearm ? ItemCategory.Firearm : ItemCategory.MeleeWeapon) : null);
            ApplyTexture(_loadoutIconFirearm, slot2Equipped ? ResolveItemIcon(slot2Id, slot2IsFirearm ? ItemCategory.Firearm : ItemCategory.MeleeWeapon) : null);
            ApplyTexture(_loadoutIconAmmo, ResolveItemIcon(selectedAmmoId, ItemCategory.Ammo));
            ApplyTexture(_slotMeleeIcon, slot1Equipped ? ResolveItemIcon(slot1Id, slot1IsFirearm ? ItemCategory.Firearm : ItemCategory.MeleeWeapon) : null);
            ApplyTexture(_slotFirearmIcon, slot2Equipped ? ResolveItemIcon(slot2Id, slot2IsFirearm ? ItemCategory.Firearm : ItemCategory.MeleeWeapon) : null);

            RenderWeaponDropSlot(
                _loadoutMeleeDropSlot,
                _loadoutMeleeEmptyGlyph,
                _loadoutMeleeTitle,
                _loadoutMeleeSub,
                _loadoutMeleeStatusPill,
                _loadoutMeleeUnequipButton,
                slot1Equipped,
                slot1Name,
                "WAFFEN-SLOT 1 LEER",
                string.Empty);

            RenderWeaponDropSlot(
                _loadoutFirearmDropSlot,
                _loadoutFirearmEmptyGlyph,
                _loadoutFirearmTitle,
                _loadoutFirearmSub,
                _loadoutFirearmStatusPill,
                _loadoutFirearmUnequipButton,
                slot2Equipped,
                slot2Name,
                "WAFFEN-SLOT 2 LEER",
                string.Empty);

            if (slot1Equipped)
            {
                RegisterItemTooltip(_loadoutMeleeDropSlot, slot1Id, 1, slot1IsFirearm ? slot1Mods : WeaponAttachmentFlags.None);
            }
            else
            {
                ClearItemTooltip(_loadoutMeleeDropSlot);
            }
            if (slot2Equipped)
            {
                RegisterItemTooltip(_loadoutFirearmDropSlot, slot2Id, 1, slot2IsFirearm ? slot2Mods : WeaponAttachmentFlags.None);
            }
            else
            {
                ClearItemTooltip(_loadoutFirearmDropSlot);
            }

            SetVisible(_loadoutFistsAutoBadge, bothFirearms);

            if (_loadoutAmmoTitle != null)
            {
                _loadoutAmmoTitle.text = cfg.GetDisplayName(selectedAmmoId);
            }

            if (_ammoAvailSub != null)
            {
                _ammoAvailSub.text = string.Format(CultureInfo.InvariantCulture, "Verfügbar im Lager ({0}): {1}", WeaponUiFormatter.GetCaliberLabel(selectedAmmoId), availAmmo);
            }

            if (_ammoCountValue != null)
            {
                _ammoCountValue.text = _ammoCount.ToString(CultureInfo.InvariantCulture);
            }

            // Interactive 6-Slot Firearm Modding Panel & Live Stats (switchable between Slot 1 & Slot 2 when 2 firearms equipped!)
            SetVisible(_loadoutModdingPanel, anyFirearmEquipped);
            SetVisible(_loadoutModSlotSelector, bothFirearms);
            if (bothFirearms)
            {
                if (_loadoutModSelectSlot1Btn != null)
                {
                    _loadoutModSelectSlot1Btn.text = string.Format(CultureInfo.InvariantCulture, "SLOT 1 · {0}", slot1Name);
                    _loadoutModSelectSlot1Btn.EnableInClassList("filter-pill-active", _activeModdingWeaponSlot == 0);
                }
                if (_loadoutModSelectSlot2Btn != null)
                {
                    _loadoutModSelectSlot2Btn.text = string.Format(CultureInfo.InvariantCulture, "SLOT 2 · {0}", slot2Name);
                    _loadoutModSelectSlot2Btn.EnableInClassList("filter-pill-active", _activeModdingWeaponSlot == 1);
                }
            }

            if (anyFirearmEquipped && hasModFirearm)
            {
                RenderFirearmModdingPanel(modFirearmId, modFirearmAtt, modFirearmStats, true, wCfg, cfg, profile);
            }

            string selectedMeleeId = slot1Equipped && !slot1IsFirearm ? slot1Id : (slot2Equipped && !slot2IsFirearm ? slot2Id : string.Empty);
            string selectedFirearmId = slot2IsFirearm ? slot2Id : (slot1IsFirearm ? slot1Id : string.Empty);
            WeaponAttachmentFlags equippedMods = slot2IsFirearm ? slot2Mods : (slot1IsFirearm ? slot1Mods : WeaponAttachmentFlags.None);
            bool meleeEquipped = !string.IsNullOrEmpty(selectedMeleeId);
            bool firearmEquipped = !string.IsNullOrEmpty(selectedFirearmId);
            WeaponStatsSnapshot meleeStats = meleeEquipped
                ? wCfg.BuildWeaponStatsSnapshot(selectedMeleeId, WeaponAttachmentFlags.None)
                : wCfg.BuildWeaponStatsSnapshot(cfg.MeleeWeaponId, WeaponAttachmentFlags.None);
            WeaponStatsSnapshot firearmStats = firearmEquipped
                ? wCfg.BuildWeaponStatsSnapshot(selectedFirearmId, equippedMods)
                : wCfg.BuildWeaponStatsSnapshot(cfg.FirearmWeaponId, WeaponAttachmentFlags.None);

            // Honest Armor / Damage Mitigation status (Core has NO armor/vest items — only crew_armor & skill_field_repair!)
            CrewAndSkillsConfig csCfg = _crewAndSkillsConfig ?? CrewAndSkillsConfig.Default();
            PlayerProgressionModifiers progMods = SkillTreeSystem.ComputeModifiers(profile, csCfg);
            bool armorHired = profile != null && profile.HasCrewRole("crew_armor");
            bool crewSupplied = CrewSystem.GetSupplyStatus(profile) == CrewSupplyStatus.Supplied;
            bool armorActive = armorHired && crewSupplied;
            int dmgMitPct = progMods.IncomingDamageMultiplier < 0.999f
                ? (int)Math.Round((1f - progMods.IncomingDamageMultiplier) * 100f)
                : 0;
            int bleedMitPct = progMods.BiteBleedChanceReduction > 0.001f
                ? (int)Math.Round(progMods.BiteBleedChanceReduction * 100f)
                : 0;

            if (_slotArmorSpecialist != null)
            {
                _slotArmorSpecialist.EnableInClassList("paperdoll-slot-active", armorActive);
                _slotArmorSpecialist.EnableInClassList("paperdoll-slot-inactive", !armorActive);
            }
            if (_slotArmorSpecialistValue != null)
            {
                if (armorActive)
                {
                    _slotArmorSpecialistValue.text = string.Format(CultureInfo.InvariantCulture, "Aktiv · -{0} % Schaden / -15 % Blutung", dmgMitPct);
                }
                else if (armorHired)
                {
                    _slotArmorSpecialistValue.text = "Pausiert · Crew unterversorgt";
                }
                else
                {
                    _slotArmorSpecialistValue.text = "Nicht rekrutiert · Crew: -12 % Schaden";
                }
            }

            if (_statDamageMitigationValue != null)
            {
                _statDamageMitigationValue.text = dmgMitPct > 0
                    ? string.Format(CultureInfo.InvariantCulture, "-{0} %", dmgMitPct)
                    : "—";
                _statDamageMitigationValue.EnableInClassList("stat-moss", dmgMitPct > 0);
            }

            if (_statBleedMitigationValue != null)
            {
                _statBleedMitigationValue.text = bleedMitPct > 0
                    ? string.Format(CultureInfo.InvariantCulture, "-{0} %", bleedMitPct)
                    : "—";
                _statBleedMitigationValue.EnableInClassList("stat-moss", bleedMitPct > 0);
            }

            // Show cross-link to Crafting when ammo is low or any compatible mod slot is missing
            if (_loadoutToCraftingButton != null)
            {
                bool needsCraft = firearmEquipped && (packedAmmo + availAmmo < 24);
                if (!needsCraft && firearmEquipped && wCfg.TryGetWeapon(selectedFirearmId, out WeaponDefinition eqWepDef))
                {
                    for (int s = (int)WeaponModSlot.Muzzle; s <= (int)WeaponModSlot.Stock; s++)
                    {
                        WeaponModSlot slot = (WeaponModSlot)s;
                        if (wCfg.GetMountedFlagInSlot(equippedMods, slot) != WeaponAttachmentFlags.None) continue;

                        List<WeaponAttachmentDefinition> slotDefs = wCfg.GetAttachmentsForSlot(slot);
                        bool hasCompatibleDef = false;
                        bool ownsAnyCompatible = false;
                        for (int d = 0; d < slotDefs.Count; d++)
                        {
                            WeaponAttachmentDefinition attDef = slotDefs[d];
                            if (!eqWepDef.SupportsAttachment(attDef.Flag)) continue;
                            hasCompatibleDef = true;
                            if (profile != null && profile.Stash.GetCount(attDef.ItemId) > 0)
                            {
                                ownsAnyCompatible = true;
                                break;
                            }
                        }

                        if (hasCompatibleDef && !ownsAnyCompatible)
                        {
                            needsCraft = true;
                            break;
                        }
                    }
                }
                SetVisible(_loadoutToCraftingButton, needsCraft);
                _loadoutToCraftingButton.text = (firearmEquipped && packedAmmo + availAmmo < 24)
                    ? "Munition craften →"
                    : "Mods craften →";
            }

            // Paper-Doll live slots & Gear Stats (#199: Slot 1 & Slot 2)
            string slot1Tag = slot1IsFirearm && slot1Mods != WeaponAttachmentFlags.None
                ? string.Format(CultureInfo.InvariantCulture, "{0} ({1})", slot1Name, WeaponUiFormatter.FormatAttachmentBadgesSummary(slot1Mods))
                : slot1Name;
            string slot2Tag = slot2IsFirearm && slot2Mods != WeaponAttachmentFlags.None
                ? string.Format(CultureInfo.InvariantCulture, "{0} ({1})", slot2Name, WeaponUiFormatter.FormatAttachmentBadgesSummary(slot2Mods))
                : slot2Name;
            UpdatePaperDollSlot(_slotMelee, _slotMeleeValue, slot1Equipped, slot1Tag, "Leer");
            UpdatePaperDollSlot(_slotFirearm, _slotFirearmValue, slot2Equipped, slot2Tag, "Leer");

            float totalWeightKg = cfg.ComputeLoadoutPreviewWeightKg(GetSelectedLoadout(), profile, wCfg);

            if (_statWeightValue != null)
            {
                _statWeightValue.text = string.Format(CultureInfo.InvariantCulture, "{0:0.0} kg", totalWeightKg);
            }

            RenderLoadoutWeightSummary(totalWeightKg, progMods);
            RenderLoadoutPreviewLists(cfg, wCfg);

            if (_statNoiseValue != null)
            {
                _statNoiseValue.RemoveFromClassList("stat-amber");
                _statNoiseValue.RemoveFromClassList("stat-moss");
                int effectiveAmmo = (profile != null && profile.HasPackedHubLoadoutItems) ? packedAmmo : _ammoCount;
                if (firearmEquipped && effectiveAmmo > 0)
                {
                    _statNoiseValue.text = WeaponUiFormatter.FormatNoiseProfileDe(firearmStats, out bool isStealth);
                    _statNoiseValue.AddToClassList(isStealth ? "stat-moss" : "stat-amber");
                }
                else if (meleeEquipped)
                {
                    _statNoiseValue.text = WeaponUiFormatter.FormatNoiseProfileDe(meleeStats, out _);
                    _statNoiseValue.AddToClassList("stat-moss");
                }
                else
                {
                    _statNoiseValue.text = "LEISE · 0 m";
                    _statNoiseValue.AddToClassList("stat-moss");
                }
            }
        }

        private static void RenderWeaponDropSlot(
            VisualElement slotElement,
            Label emptyGlyph,
            Label titleLabel,
            Label subLabel,
            Label statusPill,
            Button unequipButton,
            bool equipped,
            string equippedTitle,
            string emptyTitle,
            string subText)
        {
            if (slotElement != null)
            {
                slotElement.EnableInClassList("loadout-weapon-drop-slot-equipped", equipped);
                slotElement.EnableInClassList("loadout-weapon-drop-slot-empty", !equipped);
            }

            SetVisible(emptyGlyph, !equipped);

            if (titleLabel != null)
            {
                titleLabel.text = equipped ? equippedTitle : emptyTitle;
                titleLabel.EnableInClassList("loadout-slot-title-empty", !equipped);
            }

            if (subLabel != null)
            {
                subLabel.text = subText;
            }

            if (statusPill != null)
            {
                statusPill.text = equipped ? "AUSGERÜSTET" : "LEER";
                statusPill.EnableInClassList("micro-pill-moss", equipped);
            }

            SetVisible(unequipButton, equipped);
        }

        private void OnMeleeDropSlotPointerDown(PointerDownEvent evt)
        {
            HandleWeaponDropSlotPointerDown(evt, ActiveWeaponSlot.Melee);
        }

        private void OnFirearmDropSlotPointerDown(PointerDownEvent evt)
        {
            HandleWeaponDropSlotPointerDown(evt, ActiveWeaponSlot.Firearm);
        }

        private void HandleWeaponDropSlotPointerDown(PointerDownEvent evt, ActiveWeaponSlot slot)
        {
            if (evt == null || _session == null || _session.Profile == null)
            {
                return;
            }

            int slotIndex = slot == ActiveWeaponSlot.Melee ? 0 : 1;
            string weaponId = _session.Profile.GetSelectedWeaponIdInSlot(slotIndex);
            bool isEquipped = (slotIndex == 0 ? _takeMelee : _takeFirearm) &&
                              !string.IsNullOrWhiteSpace(weaponId) &&
                              _session.Profile.Stash.GetCount(weaponId) > 0;
            if (!isEquipped)
            {
                return;
            }

            if (evt.button == 1)
            {
                UnequipWeaponSlot(slot);
                evt.StopPropagation();
                return;
            }

            if (evt.button != 0 || evt.target is Button)
            {
                return;
            }

            int srcKind = slotIndex == 0 ? 4 : 5;
            BeginHubItemDrag(evt, srcKind, weaponId, string.Empty, quantity: 1, splitMode: false);
            evt.StopPropagation();
        }

        private bool TryEvaluateWeaponDrop(
            ActiveWeaponSlot targetSlot,
            string itemId,
            int srcKind,
            out WeaponDefinition weaponDef,
            out string errorMessageDe,
            string instanceId = null)
        {
            weaponDef = null;
            errorMessageDe = string.Empty;

            if (string.IsNullOrWhiteSpace(itemId))
            {
                errorMessageDe = "Ungültiger Gegenstand.";
                return false;
            }

            WeaponCatalogConfig wCfg = _session != null ? _session.WeaponCatalog : WeaponCatalogConfig.Default();
            ItemsAndLoadoutsConfig iCfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            // #199: Both Slot 1 and Slot 2 accept ANY weapon (melee or firearm)!
            if (!wCfg.TryGetWeapon(itemId, out weaponDef))
            {
                errorMessageDe = "Nur Waffen können in Waffenslots gezogen werden.";
                return false;
            }

            string displayName = WeaponUiFormatter.GetWeaponDisplayName(weaponDef.WeaponId, iCfg);

            if (srcKind == 2 || srcKind == 3)
            {
                InventoryGrid srcGrid = _session != null && _session.Profile != null
                    ? (srcKind == 3 ? _session.Profile.LoadoutSecureGrid : _session.Profile.LoadoutBackpackGrid)
                    : null;
                GridItemPlacement placement = null;
                if (srcGrid != null)
                {
                    placement = !string.IsNullOrWhiteSpace(instanceId)
                        ? srcGrid.FindByInstanceId(instanceId)
                        : srcGrid.FindWeaponPlacement(weaponDef.WeaponId);
                }

                if (placement == null || !string.Equals(placement.ItemId, weaponDef.WeaponId, StringComparison.Ordinal))
                {
                    errorMessageDe = string.Format(CultureInfo.InvariantCulture, "{0} ist nicht im Rucksack vorhanden.", displayName);
                    return false;
                }

                return true;
            }

            if (_session == null || _session.Profile == null || _session.Profile.Stash.GetCount(weaponDef.WeaponId) <= 0)
            {
                errorMessageDe = string.Format(CultureInfo.InvariantCulture, "{0} ist nicht im Lager vorhanden.", displayName);
                return false;
            }

            return true;
        }

        private void EquipWeaponFromLoadoutGrid(
            ActiveWeaponSlot slot,
            string instanceId,
            bool fromSecureContainer,
            WeaponDefinition weaponDef)
        {
            if (weaponDef == null || _session == null || _session.Profile == null)
            {
                return;
            }

            int slotIndex = slot == ActiveWeaponSlot.Melee ? 0 : 1;
            bool slotWasEquipped = slotIndex == 0 ? _takeMelee : _takeFirearm;
            EmitClickFeedback();

            WeaponCatalogConfig wCfg = _session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            bool succeeded = _session.Profile.TryEquipLoadoutGridWeaponToSlot(
                slotIndex,
                instanceId,
                fromSecureContainer,
                slotWasEquipped,
                wCfg,
                out _,
                out _,
                out _,
                out string localMsg);
            if (succeeded)
            {
                _selectedLoadoutTileId = string.Empty;
                if (slotIndex == 0) _takeMelee = true;
                else _takeFirearm = true;
                if (weaponDef.Slot == ActiveWeaponSlot.Firearm)
                {
                    _activeModdingWeaponSlot = slotIndex;
                }
                SetLoadoutModFeedback(localMsg, isWarning: false);
                PersistDualSlotLoadoutChange();
                Render();
            }
            else
            {
                SetLoadoutModFeedback(localMsg, isWarning: true);
            }
        }

        private void EquipWeaponInSlot(ActiveWeaponSlot slot, WeaponDefinition weaponDef)
        {
            if (weaponDef == null || _session == null || _session.Profile == null)
            {
                return;
            }

            int slotIndex = slot == ActiveWeaponSlot.Melee ? 0 : 1;
            bool wasSameWeapon = string.Equals(
                _session.Profile.GetSelectedWeaponIdInSlot(slotIndex),
                weaponDef.WeaponId,
                StringComparison.Ordinal);
            bool wasEquipped = slotIndex == 0 ? _takeMelee : _takeFirearm;

            EmitClickFeedback();
            if (wasSameWeapon && wasEquipped)
            {
                return;
            }

            WeaponModdingActionResult res = _session.TrySelectWeaponInSlot(slotIndex, weaponDef.WeaponId);
            if (res.Succeeded)
            {
                if (slotIndex == 0) _takeMelee = true;
                else _takeFirearm = true;
                if (weaponDef.Slot == ActiveWeaponSlot.Firearm)
                {
                    _activeModdingWeaponSlot = slotIndex;
                }
                SetLoadoutModFeedback(res.MessageDe, isWarning: false);
                PersistDualSlotLoadoutChange();
                Render();
            }
            else
            {
                SetLoadoutModFeedback(res.MessageDe, isWarning: true);
            }
        }

        private void UnequipWeaponSlot(ActiveWeaponSlot slot)
        {
            ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            int slotIndex = slot == ActiveWeaponSlot.Melee ? 0 : 1;
            if (slotIndex == 0)
            {
                if (!_takeMelee) return;
                string prevId = _session != null && _session.Profile != null ? _session.Profile.SelectedSlot1WeaponId : string.Empty;
                _takeMelee = false;
                if (_session != null && _session.Profile != null)
                {
                    _session.Profile.ClearSelectedWeaponInSlot(0);
                }
                string label = !string.IsNullOrWhiteSpace(prevId) ? WeaponUiFormatter.GetWeaponDisplayName(prevId, cfg) : "Waffe";
                SetLoadoutModFeedback(string.Format(CultureInfo.InvariantCulture, "{0} aus Slot 1 abgelegt (verbleibt im Lager).", label), isWarning: false);
            }
            else
            {
                if (!_takeFirearm) return;
                string prevId = _session != null && _session.Profile != null ? _session.Profile.SelectedSlot2WeaponId : string.Empty;
                _takeFirearm = false;
                if (_session != null && _session.Profile != null)
                {
                    _session.Profile.ClearSelectedWeaponInSlot(1);
                }
                string label = !string.IsNullOrWhiteSpace(prevId) ? WeaponUiFormatter.GetWeaponDisplayName(prevId, cfg) : "Waffe";
                SetLoadoutModFeedback(string.Format(CultureInfo.InvariantCulture, "{0} aus Slot 2 abgelegt (verbleibt im Lager).", label), isWarning: false);
            }

            EmitClickFeedback();
            ClampLoadoutToStash();
            PersistDualSlotLoadoutChange();
            Render();
        }

        private void PersistDualSlotLoadoutChange()
        {
            LoadoutSelection sel = GetSelectedLoadout();
            if (ZseGameApp.Instance != null && ZseGameApp.Instance.Session == _session)
            {
                ZseGameApp.Instance.UpdateSelectedLoadout(sel);
            }
            else
            {
                LoadoutChanged?.Invoke(sel);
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
                string modesText = WeaponUiFormatter.FormatSupportedFireModesDe(stats.SupportedFireModes);
                _loadoutModHeaderTitle.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "WAFFEN-MODS · {0} · {1}",
                    firearmName.ToUpperInvariant(),
                    modesText);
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

            if (_loadoutStatEffRange != null)
            {
                _loadoutStatEffRange.text = string.Format(CultureInfo.InvariantCulture, "{0:0} m", stats.EffectiveRangeMeters);
            }

            if (_loadoutStatMaxRange != null)
            {
                _loadoutStatMaxRange.text = string.Format(CultureInfo.InvariantCulture, "{0:0} m", stats.MaxBallisticRangeMeters);
            }

            if (_loadoutStatVelocity != null)
            {
                _loadoutStatVelocity.text = string.Format(CultureInfo.InvariantCulture, "{0:0} m/s", stats.MuzzleVelocityMps);
            }

            if (_loadoutStatZoom != null)
            {
                _loadoutStatZoom.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} · {1:0} m",
                    WeaponUiFormatter.GetZoomLabelDe(stats),
                    stats.ZeroingRangeMeters);
                _loadoutStatZoom.EnableInClassList("mod-stat-val-optic", stats.HasScope3x || stats.HasScope6x);
            }

            if (_loadoutModSlotsGrid == null)
            {
                return;
            }

            _loadoutModSlotsGrid.Clear();
            weaponCatalog.TryGetWeapon(selectedFirearmId, out WeaponDefinition weaponDef);

            for (int s = (int)WeaponModSlot.Muzzle; s <= (int)WeaponModSlot.Stock; s++)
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
            WeaponAttachmentFlags mountedFlag = weaponCatalog.GetMountedFlagInSlot(equippedMods, modSlot);
            bool isMounted = mountedFlag != WeaponAttachmentFlags.None;
            List<WeaponAttachmentDefinition> slotDefs = weaponCatalog.GetAttachmentsForSlot(modSlot);
            WeaponAttachmentFlags preferredSlotFlag = WeaponUiFormatter.GetFlagForSlot(modSlot);

            WeaponAttachmentDefinition mountedDef = null;
            if (isMounted)
            {
                weaponCatalog.TryGetAttachmentByFlag(mountedFlag, out mountedDef);
            }

            var ownedCompatible = new List<WeaponAttachmentDefinition>(slotDefs.Count);
            WeaponAttachmentDefinition anyCompatibleDef = null;
            WeaponAttachmentDefinition ownedIncompatibleDef = null;

            for (int i = 0; i < slotDefs.Count; i++)
            {
                WeaponAttachmentDefinition candidate = slotDefs[i];
                bool supported = weaponDef != null && weaponDef.SupportsAttachment(candidate.Flag);
                int count = profile != null ? profile.Stash.GetCount(candidate.ItemId) : 0;

                if (supported)
                {
                    if (anyCompatibleDef == null || candidate.Flag == preferredSlotFlag)
                    {
                        anyCompatibleDef = candidate;
                    }

                    if (candidate.Flag != mountedFlag && count > 0)
                    {
                        ownedCompatible.Add(candidate);
                    }
                }
                else if (count > 0)
                {
                    bool isPreferredMuzzle = modSlot == WeaponModSlot.Muzzle &&
                                             string.Equals(candidate.ItemId, "mod_suppressor", StringComparison.Ordinal);
                    if (ownedIncompatibleDef == null || isPreferredMuzzle || candidate.Flag == preferredSlotFlag)
                    {
                        if (ownedIncompatibleDef == null ||
                            isPreferredMuzzle ||
                            (modSlot != WeaponModSlot.Muzzle && candidate.Flag == preferredSlotFlag) ||
                            !string.Equals(ownedIncompatibleDef.ItemId, "mod_suppressor", StringComparison.Ordinal))
                        {
                            ownedIncompatibleDef = candidate;
                        }
                    }
                }
            }

            WeaponAttachmentDefinition primaryTargetDef = null;
            if (!isMounted && ownedCompatible.Count > 0)
            {
                if (modSlot == WeaponModSlot.Muzzle)
                {
                    for (int i = 0; i < ownedCompatible.Count; i++)
                    {
                        if (string.Equals(ownedCompatible[i].ItemId, "mod_suppressor", StringComparison.Ordinal))
                        {
                            primaryTargetDef = ownedCompatible[i];
                            break;
                        }
                    }
                }

                if (primaryTargetDef == null)
                {
                    for (int i = 0; i < ownedCompatible.Count; i++)
                    {
                        if (ownedCompatible[i].Flag == preferredSlotFlag)
                        {
                            primaryTargetDef = ownedCompatible[i];
                            break;
                        }
                    }
                }

                if (primaryTargetDef == null)
                {
                    primaryTargetDef = ownedCompatible[0];
                }
            }

            WeaponAttachmentDefinition displayDef = mountedDef ?? primaryTargetDef ?? ownedIncompatibleDef ?? anyCompatibleDef;
            WeaponAttachmentFlags displayFlag = isMounted
                ? mountedFlag
                : (displayDef != null ? displayDef.Flag : preferredSlotFlag);
            string displayModItemId = displayDef != null ? displayDef.ItemId : weaponCatalog.GetAttachmentItemId(displayFlag);
            string displayModName = displayDef != null ? displayDef.DisplayName : itemsConfig.GetDisplayName(displayModItemId);
            int displayStashCount = profile != null ? profile.Stash.GetCount(displayModItemId) : 0;
            bool slotHasCompatible = anyCompatibleDef != null;

            var card = new VisualElement();
            card.name = "mod-slot-card-" + modSlot;
            card.AddToClassList("mod-slot-card");
            if (isMounted)
            {
                card.AddToClassList("mod-slot-card-mounted");
            }
            else if (primaryTargetDef == null && ownedIncompatibleDef != null)
            {
                card.AddToClassList("mod-slot-card-incompat");
            }

            var top = new VisualElement();
            top.AddToClassList("mod-slot-card-top");

            var icon = new VisualElement();
            icon.AddToClassList("mod-slot-icon");
            Texture2D iconTex = ResolveItemIcon(displayModItemId, ItemCategory.WeaponAttachment);
            if (iconTex != null)
            {
                icon.style.backgroundImage = new StyleBackground(iconTex);
            }
            else
            {
                string shortTag = WeaponUiFormatter.GetAttachmentBadgeTag(displayFlag).Trim('[', ']');
                var fallback = new Label(string.IsNullOrEmpty(shortTag) ? "MOD" : shortTag);
                fallback.AddToClassList("mod-slot-icon-fallback");
                fallback.pickingMode = PickingMode.Ignore;
                icon.Add(fallback);
            }

            var textCol = new VisualElement();
            textCol.AddToClassList("mod-slot-text-col");

            var slotLbl = new Label(string.Format(
                CultureInfo.InvariantCulture,
                "{0} {1}",
                WeaponUiFormatter.GetSlotLabelDe(modSlot),
                WeaponUiFormatter.GetAttachmentBadgeTag(displayFlag)));
            slotLbl.AddToClassList("mod-slot-title");

            string stateText;
            if (isMounted)
            {
                stateText = string.Format(CultureInfo.InvariantCulture, "AKTIV · {0}", displayModName);
            }
            else if (primaryTargetDef != null)
            {
                stateText = string.Format(CultureInfo.InvariantCulture, "{0} (×{1})", displayModName, displayStashCount);
            }
            else if (ownedIncompatibleDef != null || !slotHasCompatible)
            {
                stateText = "NICHT KOMPATIBEL";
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
                WeaponAttachmentFlags capturedFlag = mountedFlag;
                actionBtn = new Button(() =>
                {
                    EmitClickFeedback();
                    if (_session != null)
                    {
                        WeaponModdingActionResult res = _session.TryDetachModFromSlot(_activeModdingWeaponSlot, capturedFlag);
                        SetLoadoutModFeedback(res.MessageDe, isWarning: !res.Succeeded);
                        if (res.Succeeded) PersistDualSlotLoadoutChange();
                        Render();
                    }
                    else
                    {
                        ModDetachRequested?.Invoke(capturedFlag);
                    }
                });
                actionBtn.text = "ENTFERNEN";
                actionBtn.AddToClassList("ghost-button");
                actionBtn.SetEnabled(true);
            }
            else if (primaryTargetDef != null)
            {
                string capturedModId = primaryTargetDef.ItemId;
                actionBtn = new Button(() =>
                {
                    EmitClickFeedback();
                    if (_session != null)
                    {
                        WeaponModdingActionResult res = _session.TryAttachModToSlot(_activeModdingWeaponSlot, capturedModId);
                        SetLoadoutModFeedback(res.MessageDe, isWarning: !res.Succeeded);
                        if (res.Succeeded) PersistDualSlotLoadoutChange();
                        Render();
                    }
                    else
                    {
                        ModAttachRequested?.Invoke(capturedModId);
                    }
                });
                actionBtn.text = "MONTIEREN";
                actionBtn.AddToClassList("secondary-button");
                actionBtn.AddToClassList("station-upgrade-btn-ready");
                actionBtn.SetEnabled(hasFirearmInStash);
            }
            else if (ownedIncompatibleDef != null)
            {
                string capturedModId = ownedIncompatibleDef.ItemId;
                actionBtn = new Button(() =>
                {
                    EmitClickFeedback();
                    if (_session != null)
                    {
                        WeaponModdingActionResult res = _session.TryAttachModToSlot(_activeModdingWeaponSlot, capturedModId);
                        SetLoadoutModFeedback(res.MessageDe, isWarning: !res.Succeeded);
                        if (res.Succeeded) PersistDualSlotLoadoutChange();
                        Render();
                    }
                    else
                    {
                        ModAttachRequested?.Invoke(capturedModId);
                    }
                });
                actionBtn.text = "INKOMPATIBEL";
                actionBtn.AddToClassList("secondary-button");
                actionBtn.AddToClassList("mod-slot-btn-incompat");
                actionBtn.SetEnabled(hasFirearmInStash);
            }
            else if (!slotHasCompatible)
            {
                actionBtn = new Button();
                actionBtn.text = "INKOMPATIBEL";
                actionBtn.AddToClassList("ghost-button");
                actionBtn.SetEnabled(false);
            }
            else
            {
                actionBtn = new Button();
                actionBtn.text = "NICHT IM STASH";
                actionBtn.AddToClassList("ghost-button");
                actionBtn.SetEnabled(false);
            }

            actionBtn.name = "mod-slot-btn-" + modSlot;
            actionBtn.AddToClassList("mod-slot-action-btn");
            card.Add(actionBtn);

            bool showOptionsRow = ownedCompatible.Count > (isMounted ? 0 : 1);
            if (showOptionsRow)
            {
                var optionsRow = new VisualElement();
                optionsRow.AddToClassList("mod-slot-options-row");
                for (int i = 0; i < ownedCompatible.Count; i++)
                {
                    WeaponAttachmentDefinition altDef = ownedCompatible[i];
                    string capturedAltId = altDef.ItemId;
                    int altCount = profile != null ? profile.Stash.GetCount(altDef.ItemId) : 0;
                    var altBtn = new Button(() =>
                    {
                        EmitClickFeedback();
                        if (_session != null)
                        {
                            WeaponModdingActionResult res = _session.TryAttachModToSlot(_activeModdingWeaponSlot, capturedAltId);
                            SetLoadoutModFeedback(res.MessageDe, isWarning: !res.Succeeded);
                            if (res.Succeeded) PersistDualSlotLoadoutChange();
                            Render();
                        }
                        else
                        {
                            ModAttachRequested?.Invoke(capturedAltId);
                        }
                    });
                    altBtn.name = "mod-slot-opt-" + altDef.ItemId;
                    altBtn.text = WeaponUiFormatter.GetAttachmentBadgeTag(altDef.Flag);
                    altBtn.tooltip = string.Format(CultureInfo.InvariantCulture, "{0} (×{1})", altDef.DisplayName, altCount);
                    altBtn.AddToClassList("mod-slot-option-btn");
                    if (altDef.Flag == WeaponAttachmentFlags.Suppressor)
                    {
                        altBtn.AddToClassList("mod-slot-option-btn-stealth");
                    }
                    else if (altDef.Flag == WeaponAttachmentFlags.Scope3x || altDef.Flag == WeaponAttachmentFlags.Scope6x)
                    {
                        altBtn.AddToClassList("mod-slot-option-btn-optic");
                    }
                    altBtn.SetEnabled(hasFirearmInStash);
                    optionsRow.Add(altBtn);
                }

                card.Add(optionsRow);
            }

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
            WeaponCatalogConfig wCfg = _session != null ? _session.WeaponCatalog : WeaponCatalogConfig.Default();
            PlayerProfileState profile = _session != null ? _session.Profile : null;
            List<ItemStack> allItems = profile != null ? profile.Stash.ToSortedList() : new List<ItemStack>();
            string equippedSlot1Id = _takeMelee && profile != null ? (profile.SelectedSlot1WeaponId ?? string.Empty) : string.Empty;
            string equippedSlot2Id = _takeFirearm && profile != null ? (profile.SelectedSlot2WeaponId ?? string.Empty) : string.Empty;

            int visibleCount = 0;

            for (int i = 0; i < allItems.Count; i++)
            {
                ItemStack stack = allItems[i];
                bool hasDef = cfg.TryGetItem(stack.ItemId, out ItemDefinition def);
                ItemCategory cat = hasDef ? def.Category : ItemCategory.Loot;

                if (!MatchesStashFilter(stack.ItemId, cat, _stashFilter))
                {
                    continue;
                }

                visibleCount++;
                bool isEquippedWeapon =
                    (cat == ItemCategory.MeleeWeapon || cat == ItemCategory.Firearm) &&
                    ((!string.IsNullOrEmpty(equippedSlot1Id) && string.Equals(stack.ItemId, equippedSlot1Id, StringComparison.Ordinal)) ||
                     (!string.IsNullOrEmpty(equippedSlot2Id) && string.Equals(stack.ItemId, equippedSlot2Id, StringComparison.Ordinal)));

                var card = new VisualElement();
                card.name = "stash-item-" + stack.ItemId;
                card.AddToClassList("stash-item-card");
                card.AddToClassList(GetStashCategoryClass(stack.ItemId, cat));
                if (isEquippedWeapon)
                {
                    card.AddToClassList("stash-item-card-equipped");
                }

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

                var nameRow = new VisualElement();
                nameRow.AddToClassList("stash-item-name-row");
                var nameLabel = new Label(hasDef ? def.DisplayName : stack.ItemId);
                nameLabel.AddToClassList("stash-item-name");
                nameRow.Add(nameLabel);
                if (isEquippedWeapon)
                {
                    var equippedBadge = new Label("AUSGERÜSTET");
                    equippedBadge.name = "stash-equipped-badge-" + stack.ItemId;
                    equippedBadge.AddToClassList("stash-equipped-badge");
                    nameRow.Add(equippedBadge);
                }

                copy.Add(nameRow);
                // #173: Inline meta text removed from Stash rows; full details appear in floating hover tooltip.
                RegisterItemTooltip(card, stack.ItemId, stack.Quantity);

                var qtyBadge = new Label(string.Format(CultureInfo.InvariantCulture, "x{0}", stack.Quantity));
                qtyBadge.AddToClassList("stash-qty-badge");


                // Issue #8 / #36: Quick-Pack buttons (+1 / half / ALL) for EVERY non-weapon stack (ammo, medical, consumables, loot, ...),
                // routed to the Backpack AND (if it physically fits) the Secure container. Weapons keep single-item pack buttons.
                string capturedItemId = stack.ItemId;
                bool fitsSecure = StackTransferRules.FitsSecureContainer(hasDef ? def : null);
                int[] quickAmounts = StackTransferRules.GetQuickTransferAmounts(hasDef ? def : null, stack.Quantity);

                var packActions = new VisualElement();
                packActions.AddToClassList("stash-pack-actions");

                if (quickAmounts.Length > 1)
                {
                    packActions.AddToClassList("stash-pack-actions-stacked");
                    AddStashPackRow(packActions, capturedItemId, stack.Quantity, quickAmounts, toSecure: false);
                    if (fitsSecure)
                    {
                        AddStashPackRow(packActions, capturedItemId, stack.Quantity, quickAmounts, toSecure: true);
                    }
                }
                else
                {
                    var btnBp = new Button(() =>
                    {
                        EmitClickFeedback();
                        PackItemToLoadoutRequested?.Invoke(capturedItemId, 1, false, null, null, null);
                    });
                    btnBp.name = "stash-pack-bp-" + stack.ItemId;
                    btnBp.text = "→ BP";
                    btnBp.AddToClassList("stash-pack-btn");
                    packActions.Add(btnBp);

                    if (fitsSecure)
                    {
                        var btnSec = new Button(() =>
                        {
                            EmitClickFeedback();
                            PackItemToLoadoutRequested?.Invoke(capturedItemId, 1, true, null, null, null);
                        });
                        btnSec.name = "stash-pack-sec-" + stack.ItemId;
                        btnSec.text = "→ SEC";
                        btnSec.AddToClassList("stash-pack-btn");
                        btnSec.AddToClassList("stash-pack-btn-sec");
                        packActions.Add(btnSec);
                    }
                }

                card.Add(iconBox);
                card.Add(copy);
                card.Add(qtyBadge);
                card.Add(packActions);

                // Drag directly from Stash list card into Loadout Backpack / Secure grids
                int capturedQty = stack.Quantity;
                int maxPerCell = hasDef ? Math.Max(1, def.MaxStack) : 1;
                bool partialCapable = StackTransferRules.SupportsPartialTransfer(hasDef ? def : null, capturedQty);
                card.RegisterCallback<PointerDownEvent>(evt =>
                {
                    if (evt.button != 0) return;
                    if (evt.target is Button) return;
                    bool split = (evt.ctrlKey || evt.commandKey) && partialCapable;
                    int dragQty = split
                        ? StackTransferRules.HalfQuantity(capturedQty)
                        : (partialCapable ? capturedQty : 1);
                    dragQty = Math.Min(dragQty, maxPerCell);
                    BeginHubItemDrag(evt, sourceKind: 0, itemId: capturedItemId, instanceId: string.Empty, quantity: dragQty, splitMode: split);
                });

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
        }

        /// <summary>
        /// Issue #36: One row of quick-pack buttons (+1 / +half / ALLE) for a stash stack, targeting the Backpack (BP) or Secure (SEC).
        /// Button names: "stash-pack-{one|half|all}-{itemId}" (BP) and "stash-pack-sec-{one|half|all}-{itemId}" (SEC).
        /// </summary>
        private void AddStashPackRow(VisualElement parent, string itemId, int totalQuantity, int[] amounts, bool toSecure)
        {
            var row = new VisualElement();
            row.name = (toSecure ? "stash-pack-row-sec-" : "stash-pack-row-bp-") + itemId;
            row.AddToClassList("stash-pack-row");

            var tag = new Label(toSecure ? "SEC" : "BP");
            tag.AddToClassList("stash-pack-row-tag");
            if (toSecure)
            {
                tag.AddToClassList("stash-pack-row-tag-sec");
            }
            tag.pickingMode = PickingMode.Ignore;
            row.Add(tag);

            for (int a = 0; a < amounts.Length; a++)
            {
                int amount = amounts[a];
                string kind = amount >= totalQuantity ? "all" : (amount == 1 ? "one" : "half");
                var btn = new Button(() =>
                {
                    EmitClickFeedback();
                    PackItemToLoadoutRequested?.Invoke(itemId, amount, toSecure, null, null, null);
                });
                btn.name = (toSecure ? "stash-pack-sec-" : "stash-pack-") + kind + "-" + itemId;
                btn.text = kind == "all" ? "ALLE" : string.Format(CultureInfo.InvariantCulture, "+{0}", amount);
                btn.AddToClassList("stash-pack-btn");
                if (toSecure)
                {
                    btn.AddToClassList("stash-pack-btn-sec");
                }

                row.Add(btn);
            }

            parent.Add(row);
        }

        private void RenderLoadoutWeightSummary(float totalWeightKg, PlayerProgressionModifiers progMods)
        {
            SurvivalConfig survCfg = SurvivalConfig.Default();
            var weightPreview = new PlayerSurvivalState(survCfg);
            weightPreview.ApplyProgressionModifiers(progMods ?? PlayerProgressionModifiers.Identity);
            weightPreview.UpdateCarryWeight(totalWeightKg);

            float comfortKg = weightPreview.EffectiveComfortableWeightKg;
            float heavyKg = weightPreview.EffectiveHeavyWeightKg;
            float overweightKg = weightPreview.EffectiveOverweightMaxKg;
            float bonusKg = weightPreview.ProgressionModifiers.CarryWeightBonusKg;
            EncumbranceLevel level = weightPreview.WeightLevel;
            float speedPct = weightPreview.CurrentMoveSpeedMultiplier * 100f;
            float sprintMul = weightPreview.CurrentSprintStaminaMultiplier;

            string tierDe = level switch
            {
                EncumbranceLevel.Overweight => "ÜBERLADEN",
                EncumbranceLevel.Heavy => "SCHWER",
                _ => "LEICHT"
            };

            if (_hubLoadoutWeightPill != null)
            {
                _hubLoadoutWeightPill.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:0.0} / {1:0.0} kg · {2}",
                    totalWeightKg,
                    overweightKg,
                    tierDe);
                _hubLoadoutWeightPill.RemoveFromClassList("micro-pill-amber");
                _hubLoadoutWeightPill.RemoveFromClassList("micro-pill-danger");
                _hubLoadoutWeightPill.RemoveFromClassList("micro-pill-moss");
                _hubLoadoutWeightPill.AddToClassList(
                    level == EncumbranceLevel.Overweight ? "micro-pill-danger"
                    : (level == EncumbranceLevel.Heavy ? "micro-pill-amber" : "micro-pill-moss"));
            }

            if (_hubWeightSummaryValue != null)
            {
                _hubWeightSummaryValue.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:0.0} kg · {1}",
                    totalWeightKg,
                    tierDe);
                _hubWeightSummaryValue.RemoveFromClassList("stat-moss");
                _hubWeightSummaryValue.RemoveFromClassList("stat-amber");
                _hubWeightSummaryValue.RemoveFromClassList("stat-red");
                _hubWeightSummaryValue.AddToClassList(
                    level == EncumbranceLevel.Overweight ? "stat-red"
                    : (level == EncumbranceLevel.Heavy ? "stat-amber" : "stat-moss"));
            }

            if (_hubWeightBonusPill != null)
            {
                bool hasBonus = bonusKg > 0.01f;
                SetVisible(_hubWeightBonusPill, hasBonus);
                if (hasBonus && _hubWeightBonusPill is Label bonusLabel)
                {
                    bonusLabel.text = string.Format(CultureInfo.InvariantCulture, "+{0:0.0} kg SKILL", bonusKg);
                }
            }

            float scaleMaxKg = Mathf.Max(0.1f, overweightKg);
            if (_hubWeightBarFill != null)
            {
                float fillPct = Mathf.Clamp01(totalWeightKg / scaleMaxKg) * 100f;
                _hubWeightBarFill.style.width = Length.Percent(fillPct);
                _hubWeightBarFill.RemoveFromClassList("hub-weight-fill-light");
                _hubWeightBarFill.RemoveFromClassList("hub-weight-fill-heavy");
                _hubWeightBarFill.RemoveFromClassList("hub-weight-fill-overweight");
                _hubWeightBarFill.AddToClassList(
                    level == EncumbranceLevel.Overweight ? "hub-weight-fill-overweight"
                    : (level == EncumbranceLevel.Heavy ? "hub-weight-fill-heavy" : "hub-weight-fill-light"));
            }

            if (_hubWeightMarkerComfort != null)
            {
                float comfortPct = Mathf.Clamp((comfortKg / scaleMaxKg) * 100f, 4f, 92f);
                _hubWeightMarkerComfort.style.left = Length.Percent(comfortPct);
            }

            if (_hubWeightMarkerHeavy != null)
            {
                float heavyPct = Mathf.Clamp((heavyKg / scaleMaxKg) * 100f, 8f, 96f);
                _hubWeightMarkerHeavy.style.left = Length.Percent(heavyPct);
            }

            if (_hubWeightThresholdComfort != null)
            {
                _hubWeightThresholdComfort.text = string.Format(CultureInfo.InvariantCulture, "Leicht ≤ {0:0.0} kg", comfortKg);
            }

            if (_hubWeightThresholdHeavy != null)
            {
                _hubWeightThresholdHeavy.text = string.Format(CultureInfo.InvariantCulture, "Schwer {0:0.0} kg", heavyKg);
            }

            if (_hubWeightThresholdOverweight != null)
            {
                _hubWeightThresholdOverweight.text = string.Format(CultureInfo.InvariantCulture, "Überladen {0:0.0} kg", overweightKg);
            }

            if (_hubWeightImpactLabel != null)
            {
                _hubWeightImpactLabel.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Lauftempo: {0:0} % · Sprint-Beinausdauer: {1:0.00}× · Arm-Ausdauer unberührt",
                    speedPct,
                    sprintMul);
            }
        }

        private void RenderLoadoutPreviewLists(ItemsAndLoadoutsConfig cfg, WeaponCatalogConfig wCfg)
        {
            if (_session == null)
            {
                return;
            }

            InventoryGrid bpGrid = _session.Profile.LoadoutBackpackGrid;
            InventoryGrid secGrid = _session.Profile.LoadoutSecureGrid;
            float bpWeightKg = bpGrid.ComputeTotalWeightKg(cfg, wCfg);

            if (_hubBackpackCellsValue != null)
            {
                _hubBackpackCellsValue.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} POSTEN · {1:0.0} kg",
                    bpGrid.EntryCount,
                    bpWeightKg);
            }

            if (_hubSecureCellsValue != null)
            {
                int secMax = secGrid.MaxEntries > 0 ? secGrid.MaxEntries : Math.Max(1, _session.Profile.SecureContainerCapacity);
                _hubSecureCellsValue.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} / {1} ITEMS",
                    secGrid.EntryCount,
                    secMax);
            }

            RenderLoadoutList(_hubBackpackList, bpGrid, cfg, wCfg, listKind: 2);
            RenderLoadoutList(_hubSecureList, secGrid, cfg, wCfg, listKind: 3);
            RenderSelectedLoadoutTileBar(cfg);
        }

        /// <summary>
        /// Renders the vertical weight-based Backpack list (listKind=2) or the 3-entry Secure Container list (listKind=3)
        /// with Nano-Banana icons, mod badges, drag-and-drop, right-click quick unpack, and inline selection.
        /// </summary>
        private void RenderLoadoutList(
            VisualElement listContainer,
            InventoryGrid grid,
            ItemsAndLoadoutsConfig cfg,
            WeaponCatalogConfig wCfg,
            int listKind)
        {
            if (listContainer == null || grid == null)
            {
                return;
            }

            listContainer.Clear();
            IReadOnlyList<GridItemPlacement> placements = grid.Placements;
            bool isSecure = listKind == 3;
            int maxEntries = isSecure
                ? (grid.MaxEntries > 0 ? grid.MaxEntries : Math.Max(1, _session.Profile.SecureContainerCapacity))
                : 0;

            if (!isSecure && placements.Count == 0)
            {
                var emptyLbl = new Label("Rucksack ist leer · Items aus dem Lager hinzufügen oder hierhin ziehen.");
                emptyLbl.name = "hub-backpack-empty-hint";
                emptyLbl.AddToClassList("hub-loadout-empty-row");
                listContainer.Add(emptyLbl);
                return;
            }

            for (int i = 0; i < placements.Count; i++)
            {
                GridItemPlacement p = placements[i];
                bool hasDef = cfg.TryGetItem(p.ItemId, out ItemDefinition def);
                ItemCategory cat = hasDef ? def.Category : ItemCategory.Loot;
                bool isLastItem = i == placements.Count - 1 && (!isSecure || placements.Count >= maxEntries);

                var row = new VisualElement();
                row.name = $"hub-loadout-row-{listKind}-{p.InstanceId}";
                row.AddToClassList("hub-loadout-row");
                if (cat == ItemCategory.Medical) row.AddToClassList("hub-loadout-row-med");
                else if (cat == ItemCategory.Antidote) row.AddToClassList("hub-loadout-row-antidote");
                else if (cat == ItemCategory.Consumable) row.AddToClassList("hub-loadout-row-consumable");
                else if (cat == ItemCategory.Ammo) row.AddToClassList("hub-loadout-row-ammo");
                else if (cat == ItemCategory.Firearm || cat == ItemCategory.MeleeWeapon) row.AddToClassList("hub-loadout-row-weapon");

                if (isLastItem)
                {
                    row.AddToClassList("hub-loadout-row-last");
                }

                bool isSelected = !string.IsNullOrEmpty(_selectedLoadoutTileId) &&
                                  string.Equals(_selectedLoadoutTileId, p.InstanceId, StringComparison.Ordinal) &&
                                  _selectedLoadoutTileInSecure == isSecure;
                if (isSelected)
                {
                    row.AddToClassList("hub-loadout-row-selected");
                }

                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("hub-loadout-row-icon");
                Texture2D tex = ResolveItemIcon(p.ItemId, cat);
                if (tex != null)
                {
                    icon.style.backgroundImage = new StyleBackground(tex);
                }
                else
                {
                    var fallback = new Label(GetCategoryShortTag(cat)) { pickingMode = PickingMode.Ignore };
                    fallback.AddToClassList("stash-item-icon-fallback");
                    icon.Add(fallback);
                }

                var copy = new VisualElement { pickingMode = PickingMode.Ignore };
                copy.AddToClassList("hub-loadout-row-copy");

                var nameRow = new VisualElement { pickingMode = PickingMode.Ignore };
                nameRow.AddToClassList("hub-loadout-row-name-row");

                string displayName = hasDef ? def.DisplayName : p.ItemId;
                var nameLabel = new Label(displayName) { pickingMode = PickingMode.Ignore };
                nameLabel.AddToClassList("hub-loadout-row-name");
                nameRow.Add(nameLabel);

                if (p.Attachments != WeaponAttachmentFlags.None && (cat == ItemCategory.Firearm || wCfg.TryGetWeapon(p.ItemId, out _)))
                {
                    string modSummary = WeaponUiFormatter.FormatAttachmentBadgesSummary(p.Attachments);
                    if (!string.IsNullOrWhiteSpace(modSummary) && !string.Equals(modSummary, "SERIE", StringComparison.Ordinal))
                    {
                        var modRow = new VisualElement { pickingMode = PickingMode.Ignore };
                        modRow.AddToClassList("hub-row-mod-badges");
                        string[] tags = modSummary.Split(' ');
                        for (int t = 0; t < tags.Length; t++)
                        {
                            if (string.IsNullOrWhiteSpace(tags[t])) continue;
                            var badge = new Label(tags[t]) { pickingMode = PickingMode.Ignore };
                            badge.AddToClassList("hub-row-mod-tag");
                            modRow.Add(badge);
                        }
                        nameRow.Add(modRow);
                    }
                }

                copy.Add(nameRow);
                // #173: Inline meta text removed from Backpack/Secure rows; full details appear in floating hover tooltip.
                RegisterItemTooltip(row, p.ItemId, p.Quantity, p.Attachments);

                var metrics = new VisualElement { pickingMode = PickingMode.Ignore };
                metrics.AddToClassList("hub-loadout-row-metrics");

                var qtyLbl = new Label(string.Format(CultureInfo.InvariantCulture, "x{0}", p.Quantity))
                {
                    pickingMode = PickingMode.Ignore
                };
                qtyLbl.AddToClassList("hub-loadout-row-qty");

                metrics.Add(qtyLbl);

                row.Add(icon);
                row.Add(copy);
                row.Add(metrics);

                string capturedInstanceId = p.InstanceId;
                string capturedItemId = p.ItemId;
                int capturedQty = p.Quantity;
                int capturedKind = listKind;

                row.RegisterCallback<PointerDownEvent>(evt =>
                {
                    if (evt.button == 1)
                    {
                        EmitClickFeedback();
                        _selectedLoadoutTileId = string.Empty;
                        UnpackLoadoutInstanceRequested?.Invoke(capturedInstanceId, capturedKind == 3, null, null, null, null);
                        evt.StopPropagation();
                        return;
                    }

                    if (evt.button != 0) return;

                    _selectedLoadoutTileId = capturedInstanceId;
                    _selectedLoadoutTileInSecure = (capturedKind == 3);
                    UpdateLoadoutRowSelectionClasses();
                    RenderSelectedLoadoutTileBar(cfg);

                    bool split = (evt.ctrlKey || evt.commandKey) && capturedQty >= 2;
                    int dragQty = split ? Math.Max(1, capturedQty / 2) : capturedQty;
                    BeginHubItemDrag(evt, capturedKind, capturedItemId, capturedInstanceId, dragQty, split);
                    evt.StopPropagation();
                });

                listContainer.Add(row);
            }

            if (isSecure)
            {
                for (int slotIdx = placements.Count; slotIdx < maxEntries; slotIdx++)
                {
                    var emptySlot = new VisualElement { pickingMode = PickingMode.Ignore };
                    emptySlot.name = $"hub-secure-empty-slot-{slotIdx}";
                    emptySlot.AddToClassList("hub-secure-empty-slot");
                    if (slotIdx == maxEntries - 1)
                    {
                        emptySlot.AddToClassList("hub-secure-empty-slot-last");
                    }

                    var slotLbl = new Label(string.Format(
                        CultureInfo.InvariantCulture,
                        "FREIER SLOT {0} / {1} · Item hierhin ziehen",
                        slotIdx + 1,
                        maxEntries))
                    {
                        pickingMode = PickingMode.Ignore
                    };
                    slotLbl.AddToClassList("hub-secure-empty-slot-label");
                    emptySlot.Add(slotLbl);
                    listContainer.Add(emptySlot);
                }
            }
        }

        private void UpdateLoadoutRowSelectionClasses()
        {
            UpdateListSelectionClasses(_hubBackpackList, isSecureList: false);
            UpdateListSelectionClasses(_hubSecureList, isSecureList: true);
        }

        private void UpdateListSelectionClasses(VisualElement listContainer, bool isSecureList)
        {
            if (listContainer == null) return;
            string prefix = isSecureList ? "hub-loadout-row-3-" : "hub-loadout-row-2-";
            string targetName = !string.IsNullOrEmpty(_selectedLoadoutTileId) && _selectedLoadoutTileInSecure == isSecureList
                ? prefix + _selectedLoadoutTileId
                : string.Empty;

            for (int i = 0; i < listContainer.childCount; i++)
            {
                VisualElement child = listContainer[i];
                if (child == null || !child.ClassListContains("hub-loadout-row")) continue;
                child.EnableInClassList("hub-loadout-row-selected", !string.IsNullOrEmpty(targetName) && string.Equals(child.name, targetName, StringComparison.Ordinal));
            }
        }

        private void RenderSelectedLoadoutTileBar(ItemsAndLoadoutsConfig cfg)
        {
            if (_hubLoadoutTileBar == null || _session == null)
            {
                return;
            }

            InventoryGrid grid = _selectedLoadoutTileInSecure
                ? _session.Profile.LoadoutSecureGrid
                : _session.Profile.LoadoutBackpackGrid;
            GridItemPlacement sel = !string.IsNullOrEmpty(_selectedLoadoutTileId)
                ? grid.FindByInstanceId(_selectedLoadoutTileId)
                : null;

            if (sel == null)
            {
                _selectedLoadoutTileId = string.Empty;
                SetVisible(_hubLoadoutTileBar, false);
                return;
            }

            SetVisible(_hubLoadoutTileBar, true);
            string itemName = cfg.GetDisplayName(sel.ItemId);
            float w = cfg.GetUnitWeightKg(sel.ItemId) * sel.Quantity;
            if (_hubLoadoutTileLabel != null)
            {
                _hubLoadoutTileLabel.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} ×{1} ({2:0.00} kg) · {3}",
                    itemName,
                    sel.Quantity,
                    w,
                    _selectedLoadoutTileInSecure ? "SECURE" : "RUCKSACK");
            }

            bool selPartial = cfg.TryGetItem(sel.ItemId, out ItemDefinition selDef) &&
                              StackTransferRules.SupportsPartialTransfer(selDef, sel.Quantity);
            if (_hubTileSplitBtn != null)
            {
                _hubTileSplitBtn.SetEnabled(sel.Quantity >= 2);
            }

            // Issue #36: partial return (1 / half) from Rucksack/Secure back into the stash for every non-weapon stack.
            if (_hubTileUnpackOneBtn != null)
            {
                _hubTileUnpackOneBtn.SetEnabled(selPartial);
            }

            if (_hubTileUnpackHalfBtn != null)
            {
                _hubTileUnpackHalfBtn.text = selPartial
                    ? string.Format(CultureInfo.InvariantCulture, "← {0}", StackTransferRules.HalfQuantity(sel.Quantity))
                    : "← ½";
                _hubTileUnpackHalfBtn.SetEnabled(selPartial && StackTransferRules.HalfQuantity(sel.Quantity) > 1);
            }

            if (_hubTileTransferBtn != null)
            {
                _hubTileTransferBtn.text = _selectedLoadoutTileInSecure ? "↔ RUCKSACK" : "↔ SECURE";
            }
        }

        private void HandleSelectedLoadoutTileUnpack()
        {
            if (string.IsNullOrEmpty(_selectedLoadoutTileId)) return;
            EmitClickFeedback();
            string id = _selectedLoadoutTileId;
            bool sec = _selectedLoadoutTileInSecure;
            _selectedLoadoutTileId = string.Empty;
            UnpackLoadoutInstanceRequested?.Invoke(id, sec, null, null, null, null);
        }

        private void HandleSelectedLoadoutTileUnpackOne()
        {
            UnpackSelectedLoadoutTilePartial(half: false);
        }

        private void HandleSelectedLoadoutTileUnpackHalf()
        {
            UnpackSelectedLoadoutTilePartial(half: true);
        }

        private void UnpackSelectedLoadoutTilePartial(bool half)
        {
            if (string.IsNullOrEmpty(_selectedLoadoutTileId) || _session == null) return;
            InventoryGrid grid = _selectedLoadoutTileInSecure
                ? _session.Profile.LoadoutSecureGrid
                : _session.Profile.LoadoutBackpackGrid;
            GridItemPlacement sel = grid.FindByInstanceId(_selectedLoadoutTileId);
            if (sel == null || !_session.Config.TryGetItem(sel.ItemId, out ItemDefinition def) ||
                !StackTransferRules.SupportsPartialTransfer(def, sel.Quantity))
            {
                return;
            }

            EmitClickFeedback();
            int qty = half ? StackTransferRules.HalfQuantity(sel.Quantity) : 1;
            UnpackLoadoutInstanceRequested?.Invoke(_selectedLoadoutTileId, _selectedLoadoutTileInSecure, qty, null, null, null);
        }

        private void HandleSelectedLoadoutTileSplit()
        {
            if (string.IsNullOrEmpty(_selectedLoadoutTileId)) return;
            EmitClickFeedback();
            SplitLoadoutItemRequested?.Invoke(_selectedLoadoutTileInSecure, _selectedLoadoutTileId, null, null, null, null, null);
        }

        private void HandleSelectedLoadoutTileTransfer()
        {
            if (string.IsNullOrEmpty(_selectedLoadoutTileId)) return;
            EmitClickFeedback();
            string id = _selectedLoadoutTileId;
            bool sec = _selectedLoadoutTileInSecure;
            _selectedLoadoutTileId = string.Empty;
            TransferLoadoutItemRequested?.Invoke(id, sec, null, null, null);
        }

        private void BeginHubItemDrag(
            PointerDownEvent evt,
            int sourceKind,
            string itemId,
            string instanceId,
            int quantity,
            bool splitMode)
        {
            if (Root == null || string.IsNullOrWhiteSpace(itemId)) return;
            CancelHubItemDrag();

            _isDraggingHubItem = true;
            _hubDragPointerId = evt.pointerId;
            _hubDragSourceKind = sourceKind;
            _hubDragItemId = itemId;
            _hubDragInstanceId = instanceId ?? string.Empty;
            _hubDragQuantity = Math.Max(1, quantity);
            _hubDragSplitMode = splitMode;

            ItemsAndLoadoutsConfig cfg = _session != null ? _session.Config : ItemsAndLoadoutsConfig.Default();
            bool hasDef = cfg.TryGetItem(itemId, out ItemDefinition def);

            _hubDragGhost = new VisualElement { name = "hub-drag-ghost", pickingMode = PickingMode.Ignore };
            _hubDragGhost.AddToClassList("hub-drag-ghost");

            var gIcon = new VisualElement { pickingMode = PickingMode.Ignore };
            gIcon.AddToClassList("hub-drag-ghost-icon");
            Texture2D tex = ResolveItemIcon(itemId, hasDef ? def.Category : ItemCategory.Loot);
            if (tex != null) gIcon.style.backgroundImage = new StyleBackground(tex);
            _hubDragGhost.Add(gIcon);

            var nameLbl = new Label(hasDef ? def.DisplayName : itemId) { pickingMode = PickingMode.Ignore };
            nameLbl.AddToClassList("hub-drag-ghost-label");
            _hubDragGhost.Add(nameLbl);

            if (_hubDragQuantity > 1)
            {
                var qLbl = new Label(string.Format(CultureInfo.InvariantCulture, "x{0}", _hubDragQuantity)) { pickingMode = PickingMode.Ignore };
                qLbl.AddToClassList("hub-drag-ghost-qty");
                _hubDragGhost.Add(qLbl);
            }

            Root.Add(_hubDragGhost);
            UpdateHubDragGhostPosition(evt.position);
            UpdateHubDropHoverVisual(evt.position);
            Root.CapturePointer(evt.pointerId);
        }

        private void OnHubDragPointerMove(PointerMoveEvent evt)
        {
            if (!_isDraggingHubItem || evt == null || evt.pointerId != _hubDragPointerId) return;
            UpdateHubDragGhostPosition(evt.position);
            UpdateHubDropHoverVisual(evt.position);
        }

        private void OnHubDragKeyDown(KeyDownEvent evt)
        {
            if (!_isDraggingHubItem || evt == null) return;
            if (evt.keyCode == KeyCode.Escape)
            {
                CancelHubItemDrag();
                evt.StopPropagation();
            }
        }

        private void OnHubDragPointerUp(PointerUpEvent evt)
        {
            if (!_isDraggingHubItem || evt == null || evt.pointerId != _hubDragPointerId) return;

            Vector2 pointerPos = evt.position;
            int srcKind = _hubDragSourceKind;
            string itemId = _hubDragItemId;
            string instId = _hubDragInstanceId;
            int qty = _hubDragQuantity;
            bool split = _hubDragSplitMode;

            CancelHubItemDrag();

            if (_session == null) return;

            // Check drop on Melee weapon slot (Issue #42 / #125)
            if (_loadoutMeleeDropSlot != null && _loadoutMeleeDropSlot.worldBound.Contains(pointerPos))
            {
                if (srcKind == 4)
                {
                    return;
                }

                if (TryEvaluateWeaponDrop(ActiveWeaponSlot.Melee, itemId, srcKind, out WeaponDefinition meleeDef, out string meleeErr, instId))
                {
                    if (srcKind == 2 || srcKind == 3)
                    {
                        EquipWeaponFromLoadoutGrid(ActiveWeaponSlot.Melee, instId, srcKind == 3, meleeDef);
                    }
                    else
                    {
                        EquipWeaponInSlot(ActiveWeaponSlot.Melee, meleeDef);
                    }
                }
                else
                {
                    SetLoadoutModFeedback(meleeErr, isWarning: true);
                }
                return;
            }

            // Check drop on Firearm weapon slot (Issue #42 / #125)
            if (_loadoutFirearmDropSlot != null && _loadoutFirearmDropSlot.worldBound.Contains(pointerPos))
            {
                if (srcKind == 5)
                {
                    return;
                }

                if (TryEvaluateWeaponDrop(ActiveWeaponSlot.Firearm, itemId, srcKind, out WeaponDefinition firearmDef, out string firearmErr, instId))
                {
                    if (srcKind == 2 || srcKind == 3)
                    {
                        EquipWeaponFromLoadoutGrid(ActiveWeaponSlot.Firearm, instId, srcKind == 3, firearmDef);
                    }
                    else
                    {
                        EquipWeaponInSlot(ActiveWeaponSlot.Firearm, firearmDef);
                    }
                }
                else
                {
                    SetLoadoutModFeedback(firearmErr, isWarning: true);
                }
                return;
            }

            // Dragging an equipped weapon out of its slot (onto stash panel or anywhere outside weapon slots) unequips it
            if (srcKind == 4)
            {
                UnequipWeaponSlot(ActiveWeaponSlot.Melee);
                return;
            }

            if (srcKind == 5)
            {
                UnequipWeaponSlot(ActiveWeaponSlot.Firearm);
                return;
            }

            // Check drop on Backpack list
            if (IsPointerInsideElement(_hubBackpackListScroll, pointerPos) || IsPointerInsideElement(_hubBackpackList, pointerPos))
            {
                if (srcKind == 0)
                {
                    PackItemToLoadoutRequested?.Invoke(itemId, qty, false, null, null, null);
                }
                else if (srcKind == 1)
                {
                    PackStashInstanceToLoadoutRequested?.Invoke(instId, false, split ? qty : (int?)null, null, null, null);
                }
                else if (srcKind == 2 && split)
                {
                    SplitLoadoutItemRequested?.Invoke(false, instId, qty, null, null, null, false);
                }
                else if (srcKind == 3)
                {
                    if (split)
                    {
                        SplitLoadoutItemRequested?.Invoke(true, instId, qty, null, null, null, false);
                    }
                    else
                    {
                        TransferLoadoutItemRequested?.Invoke(instId, true, null, null, null);
                    }
                }
                return;
            }

            // Check drop on Secure list
            if (IsPointerInsideElement(_hubSecureList, pointerPos))
            {
                if (srcKind == 0)
                {
                    PackItemToLoadoutRequested?.Invoke(itemId, qty, true, null, null, null);
                }
                else if (srcKind == 1)
                {
                    PackStashInstanceToLoadoutRequested?.Invoke(instId, true, split ? qty : (int?)null, null, null, null);
                }
                else if (srcKind == 2)
                {
                    if (split)
                    {
                        SplitLoadoutItemRequested?.Invoke(false, instId, qty, null, null, null, true);
                    }
                    else
                    {
                        TransferLoadoutItemRequested?.Invoke(instId, false, null, null, null);
                    }
                }
                else if (srcKind == 3 && split)
                {
                    SplitLoadoutItemRequested?.Invoke(true, instId, qty, null, null, null, true);
                }
                return;
            }

            // Check drop back onto Stash panel (unpack from Loadout Backpack or Secure!)
            if (srcKind >= 2 && _hubStashPanel != null && _hubStashPanel.worldBound.Contains(pointerPos))
            {
                UnpackLoadoutInstanceRequested?.Invoke(instId, srcKind == 3, split ? qty : (int?)null, null, null, null);
            }
        }

        private void UpdateHubDragGhostPosition(Vector2 pointerPos)
        {
            if (_hubDragGhost == null || Root == null) return;
            Rect rootRect = Root.worldBound;
            float gw = _hubDragGhost.resolvedStyle.width > 4f ? _hubDragGhost.resolvedStyle.width : 120f;
            float gh = _hubDragGhost.resolvedStyle.height > 4f ? _hubDragGhost.resolvedStyle.height : 32f;
            _hubDragGhost.style.left = (pointerPos.x - rootRect.xMin) - gw * 0.5f;
            _hubDragGhost.style.top = (pointerPos.y - rootRect.yMin) - gh * 0.5f;
        }

        private void UpdateHubDropHoverVisual(Vector2 pointerPos)
        {
            bool draggingFromWeaponSlot = _hubDragSourceKind == 4 || _hubDragSourceKind == 5;
            bool overBp = !draggingFromWeaponSlot &&
                          (IsPointerInsideElement(_hubBackpackListScroll, pointerPos) || IsPointerInsideElement(_hubBackpackList, pointerPos));
            if (_hubBackpackList != null)
            {
                _hubBackpackList.EnableInClassList("hub-drop-list-hover", overBp);
            }

            bool overSec = !draggingFromWeaponSlot && IsPointerInsideElement(_hubSecureList, pointerPos);
            if (_hubSecureList != null)
            {
                bool secCanAccept = false;
                if (overSec && _session != null && _session.Profile != null)
                {
                    if (_hubDragSourceKind == 3)
                    {
                        secCanAccept = _hubDragSplitMode && _session.Profile.LoadoutSecureGrid.FreeEntries > 0;
                    }
                    else
                    {
                        WeaponAttachmentFlags dragAtt = WeaponAttachmentFlags.None;
                        if (_hubDragSourceKind == 2 && !string.IsNullOrWhiteSpace(_hubDragInstanceId))
                        {
                            GridItemPlacement srcP = _session.Profile.LoadoutBackpackGrid.FindByInstanceId(_hubDragInstanceId);
                            if (srcP != null) dragAtt = srcP.Attachments;
                        }
                        secCanAccept = _session.Profile.CanLoadoutSecureAccept(_hubDragItemId, _hubDragQuantity, dragAtt);
                    }
                }

                _hubSecureList.EnableInClassList("hub-drop-list-hover", overSec && secCanAccept);
                _hubSecureList.EnableInClassList("hub-drop-list-invalid", overSec && !secCanAccept);
            }

            if (_hubStashPanel != null)
            {
                _hubStashPanel.EnableInClassList("stash-panel-drop-hover", _hubDragSourceKind >= 2 && _hubStashPanel.worldBound.Contains(pointerPos));
            }

            UpdateWeaponSlotHoverVisual(_loadoutMeleeDropSlot, ActiveWeaponSlot.Melee, sourceKindForSlot: 4, pointerPos);
            UpdateWeaponSlotHoverVisual(_loadoutFirearmDropSlot, ActiveWeaponSlot.Firearm, sourceKindForSlot: 5, pointerPos);
        }

        private void UpdateWeaponSlotHoverVisual(VisualElement slotElement, ActiveWeaponSlot targetSlot, int sourceKindForSlot, Vector2 pointerPos)
        {
            if (slotElement == null)
            {
                return;
            }

            bool isSourceSlot = _hubDragSourceKind == sourceKindForSlot;
            bool isOver = slotElement.worldBound.Contains(pointerPos);
            bool compatible = !isSourceSlot && TryEvaluateWeaponDrop(targetSlot, _hubDragItemId, _hubDragSourceKind, out _, out _, _hubDragInstanceId);

            slotElement.EnableInClassList("loadout-drop-slot-valid", compatible && !isOver);
            slotElement.EnableInClassList("loadout-drop-slot-hover", compatible && isOver);
            slotElement.EnableInClassList("loadout-drop-slot-invalid", !isSourceSlot && !compatible && isOver);
            slotElement.EnableInClassList("loadout-drop-slot-dim", !isSourceSlot && !compatible && !isOver);
        }

        private static bool IsPointerInsideElement(VisualElement element, Vector2 pointerPos)
        {
            return element != null && element.worldBound.Contains(pointerPos);
        }

        private void CancelHubItemDrag()
        {
            if (_isDraggingHubItem && Root != null && _hubDragPointerId >= 0 && Root.HasPointerCapture(_hubDragPointerId))
            {
                Root.ReleasePointer(_hubDragPointerId);
            }

            _isDraggingHubItem = false;
            _hubDragPointerId = -1;
            _hubDragItemId = string.Empty;
            _hubDragInstanceId = string.Empty;

            if (_hubDragGhost != null)
            {
                _hubDragGhost.RemoveFromHierarchy();
                _hubDragGhost = null;
            }
            if (_hubBackpackList != null) _hubBackpackList.RemoveFromClassList("hub-drop-list-hover");
            if (_hubSecureList != null)
            {
                _hubSecureList.RemoveFromClassList("hub-drop-list-hover");
                _hubSecureList.RemoveFromClassList("hub-drop-list-invalid");
            }
            if (_hubStashPanel != null) _hubStashPanel.RemoveFromClassList("stash-panel-drop-hover");
            ClearWeaponSlotHoverVisual(_loadoutMeleeDropSlot);
            ClearWeaponSlotHoverVisual(_loadoutFirearmDropSlot);
        }

        private static void ClearWeaponSlotHoverVisual(VisualElement slotElement)
        {
            if (slotElement == null)
            {
                return;
            }

            slotElement.RemoveFromClassList("loadout-drop-slot-valid");
            slotElement.RemoveFromClassList("loadout-drop-slot-hover");
            slotElement.RemoveFromClassList("loadout-drop-slot-invalid");
            slotElement.RemoveFromClassList("loadout-drop-slot-dim");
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
            CrewAndSkillsConfig csCfg = _crewAndSkillsConfig ?? CrewAndSkillsConfig.Default();
            int playerLevel = bCfg.ComputePlayerLevel(xp, csCfg.LevelCurve);
            PlayerProgressionModifiers mods = SkillTreeSystem.ComputeModifiers(profile, csCfg);
            int treatmentCost = bCfg.GetHubTreatmentCostCredits(medbayLevel, _hubTreatmentCostCredits, mods);

            if (_bunkerPlayerLevelPill != null)
            {
                _bunkerPlayerLevelPill.text = string.Format(CultureInfo.InvariantCulture, "SPIELER ST. {0} ({1} XP)", playerLevel, xp);
            }

            int activeStations = (workbenchLevel > 0 ? 1 : 0) + (medbayLevel > 0 ? 1 : 0) + (garageLevel > 0 ? 1 : 0);
            if (_bunkerActiveCount != null)
            {
                _bunkerActiveCount.text = string.Format(CultureInfo.InvariantCulture, "{0} / 3 STATIONEN AKTIV", activeStations);
            }

            if (_bunkerVehiclePill != null)
            {
                _bunkerVehiclePill.text = vehicleUnlocked ? "FUHRPARK: FAHRZEUG BEREIT" : "FUHRPARK: KEIN FAHRZEUG";
                _bunkerVehiclePill.RemoveFromClassList("micro-pill-danger");
                _bunkerVehiclePill.RemoveFromClassList("micro-pill-moss");
                _bunkerVehiclePill.AddToClassList(vehicleUnlocked ? "micro-pill-moss" : "micro-pill-danger");
            }

            bool showBunkerFeedback = !string.IsNullOrWhiteSpace(_bunkerFeedbackMessage);
            SetVisible(_bunkerFeedbackBanner, showBunkerFeedback);
            if (showBunkerFeedback)
            {
                RenderFeedbackBanner(_bunkerFeedbackBanner, _bunkerFeedbackText, _bunkerFeedbackMessage, _bunkerFeedbackIsWarning);
            }

            // #175: Minimalist overview strip vs. focused station detail view
            bool isOverview = !_activeBunkerFocus.HasValue;
            if (_bunkerBottomDock != null)
            {
                _bunkerBottomDock.EnableInClassList("bunker-bottom-dock-minimal", isOverview);
            }

            SetVisible(_bunkerOverviewStrip, isOverview);
            SetVisible(_bunkerCoreRow, !isOverview);
            if (_bunkerCoreRow != null)
            {
                _bunkerCoreRow.EnableInClassList("bunker-core-row-single", !isOverview);
            }

            SetVisible(_bunkerCardWorkbench, _activeBunkerFocus == BunkerStationType.Workbench);
            SetVisible(_bunkerCardMedbay, _activeBunkerFocus == BunkerStationType.Medbay);
            SetVisible(_bunkerCardGarage, _activeBunkerFocus == BunkerStationType.Garage);

            SetVisible(_bunkerBottomSplit, _activeBunkerFocus == BunkerStationType.Garage);
            if (_bunkerBottomSplit != null)
            {
                _bunkerBottomSplit.EnableInClassList("bunker-bottom-split-garage", _activeBunkerFocus == BunkerStationType.Garage);
            }

            if (_bunkerOvWorkbenchVal != null)
            {
                _bunkerOvWorkbenchVal.text = string.Format(CultureInfo.InvariantCulture, "ST. {0} / 3", workbenchLevel);
            }
            if (_bunkerOvMedbayVal != null)
            {
                _bunkerOvMedbayVal.text = string.Format(CultureInfo.InvariantCulture, "ST. {0} / 3", medbayLevel);
            }
            if (_bunkerOvGarageVal != null)
            {
                _bunkerOvGarageVal.text = string.Format(CultureInfo.InvariantCulture, "ST. {0} / 3", garageLevel);
            }
            if (_bunkerOvVehicleVal != null)
            {
                _bunkerOvVehicleVal.text = vehicleUnlocked ? "JA" : "NEIN";
                _bunkerOvVehicleVal.EnableInClassList("bunker-ov-val-ok", vehicleUnlocked);
                _bunkerOvVehicleVal.EnableInClassList("bunker-ov-val-locked", !vehicleUnlocked);
            }
            if (_bunkerOvVehicleBtn != null)
            {
                _bunkerOvVehicleBtn.EnableInClassList("bunker-ov-chip-ok", vehicleUnlocked);
                _bunkerOvVehicleBtn.EnableInClassList("bunker-ov-chip-locked", !vehicleUnlocked);
            }

            SetVisible(_bunkerStationTiersDetail, !isOverview);
            if (!isOverview && _bunkerStationTiersDetail != null)
            {
                RenderBunkerStationTiersDetail(_bunkerStationTiersDetail, _activeBunkerFocus.Value, profile, bCfg);
            }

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
                    2 => "Aktiv: 9mm-Handladung ×12/×24, 5.56/7.62 & Mods. Stufe 3 schaltet KFZ-Teile & 9mm-Pistolen-Bau frei.",
                    _ => "Aktiv: 9mm-Handladung (×12). Stufe 2 schaltet Großmunition (×24) & Mods, Stufe 3 KFZ-Teile frei."
                };
            }
            RenderBunkerUpgradeControls(
                BunkerProgressionService.EvaluateStationUpgrade(profile, BunkerStationType.Workbench, bCfg, mods, csCfg.LevelCurve),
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
                BunkerProgressionService.EvaluateStationUpgrade(profile, BunkerStationType.Medbay, bCfg, mods, csCfg.LevelCurve),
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
                int requiredGarageLevel = bCfg.VehicleUnlock != null ? bCfg.VehicleUnlock.RequiredGarageLevel : 2;
                _bunkerGarageBonus.text = garageLevel switch
                {
                    >= 3 => "Voll ausgerüsteter Fuhrpark für tiefe Sperrzonen-Expeditionen.",
                    2 => garageLevel >= requiredGarageLevel
                        ? "Verstärkte Hebebühne aktiv: Einsatzfahrzeug-Montage freigeschaltet!"
                        : "Verstärkte Hebebühne aktiv. Einsatzfahrzeug-Wartung bereit.",
                    1 => garageLevel >= requiredGarageLevel
                        ? "Werkstatt-Bucht offen: Einsatzfahrzeug-Montage freigeschaltet!"
                        : string.Format(CultureInfo.InvariantCulture, "Werkstatt-Bucht offen · Basis für den Ausbau auf Stufe {0} (Fahrzeug-Montage).", requiredGarageLevel),
                    _ => string.Format(CultureInfo.InvariantCulture, "Schaltet ab Stufe {0} die Fahrzeug-Montage frei, um äußere Sektoren (04–06) zu erreichen.", requiredGarageLevel)
                };
            }
            RenderBunkerUpgradeControls(
                BunkerProgressionService.EvaluateStationUpgrade(profile, BunkerStationType.Garage, bCfg, mods, csCfg.LevelCurve),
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
                    "ST. {0}: {1} + {2} CR",
                    tier.TargetLevel,
                    string.Join(" + ", matParts),
                    eval.EffectiveCreditsCost);
            }

            if (upgradeButton != null)
            {
                upgradeButton.RemoveFromClassList("station-upgrade-btn-ready");
                upgradeButton.SetEnabled(eval.CanUpgrade);
                if (eval.MeetsMaterialAndCreditsRequirement)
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

        private void RenderBunkerStationTiersDetail(
            VisualElement container,
            BunkerStationType stationType,
            PlayerProfileState profile,
            BunkerAndCraftingConfig bCfg)
        {
            container.Clear();
            int currentLevel = profile != null ? profile.GetBunkerStationLevel(stationType) : (stationType == BunkerStationType.Garage ? 0 : 1);
            BunkerStationDefinition def = bCfg.GetStation(stationType);
            string[] descriptions = new string[3];

            if (stationType == BunkerStationType.Workbench)
            {
                descriptions[0] = "9mm-Handladung (×12), 12G-Schrotpatronen & Basis-Nahkampfwaffen.";
                descriptions[1] = def?.GetTierForTargetLevel(2)?.EffectSummaryDe ?? "9mm-Großpackung (×24), 5.56/7.62-Munition & Waffen-Mods.";
                descriptions[2] = def?.GetTierForTargetLevel(3)?.EffectSummaryDe ?? "9mm-Dienstpistole, KFZ-Teile, Profi-Munition & Zielfernrohr.";
            }
            else if (stationType == BunkerStationType.Medbay)
            {
                descriptions[0] = string.Format(CultureInfo.InvariantCulture, "Behandlung: {0} CR · Verband-Herstellung.", bCfg.MedbayLevel1TreatmentCostCredits);
                descriptions[1] = def?.GetTierForTargetLevel(2)?.EffectSummaryDe ?? string.Format(CultureInfo.InvariantCulture, "Behandlung: {0} CR · Medkit-Crafting.", bCfg.MedbayLevel2TreatmentCostCredits);
                descriptions[2] = def?.GetTierForTargetLevel(3)?.EffectSummaryDe ?? string.Format(CultureInfo.InvariantCulture, "Behandlung: {0} CR · Gegenmittel-Synthese.", bCfg.MedbayLevel3TreatmentCostCredits);
            }
            else
            {
                descriptions[0] = def?.GetTierForTargetLevel(1)?.EffectSummaryDe ?? "Öffnet die Werkstatt-Bucht · Basis für den Garagen-Ausbau.";
                descriptions[1] = def?.GetTierForTargetLevel(2)?.EffectSummaryDe ?? "Hebebühne · Schaltet die Einsatzfahrzeug-Montage frei.";
                descriptions[2] = def?.GetTierForTargetLevel(3)?.EffectSummaryDe ?? "Voll ausgerüsteter Fuhrpark für tiefe Sperrzonen.";
            }

            for (int lvl = 1; lvl <= 3; lvl++)
            {
                bool unlocked = currentLevel >= lvl;
                var card = new VisualElement();
                card.AddToClassList("bunker-tier-card");
                if (lvl == 3) card.AddToClassList("bunker-tier-card-last");
                if (unlocked) card.AddToClassList("bunker-tier-card-unlocked");

                var title = new Label(string.Format(
                    CultureInfo.InvariantCulture,
                    "STUFE {0} · {1}",
                    lvl,
                    unlocked ? "FREIGESCHALTET" : "GESPERRT"));
                title.AddToClassList("bunker-tier-title");

                var desc = new Label(descriptions[lvl - 1]);
                desc.AddToClassList("bunker-tier-desc");

                card.Add(title);
                card.Add(desc);
                container.Add(card);
            }
        }
    }
}
