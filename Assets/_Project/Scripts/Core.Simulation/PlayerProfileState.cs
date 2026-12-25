using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSE.Core.Simulation
{
    public readonly struct WeaponReconcileResult
    {
        public bool MeleeCleared { get; }
        public bool FirearmCleared { get; }
        public int ReturnedModsCount { get; }
        public bool AnyCleared => MeleeCleared || FirearmCleared;

        public WeaponReconcileResult(bool meleeCleared, bool firearmCleared, int returnedModsCount)
        {
            MeleeCleared = meleeCleared;
            FirearmCleared = firearmCleared;
            ReturnedModsCount = Math.Max(0, returnedModsCount);
        }
    }

    public sealed class PlayerProfileState
    {
        private readonly ItemsAndLoadoutsConfig _config;
        private readonly Dictionary<string, TraderProgressSaveData> _traderProgress = new Dictionary<string, TraderProgressSaveData>(StringComparer.Ordinal);
        private readonly HashSet<string> _recruitedCrewRoles = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _skillRanks = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly List<ActiveContractState> _activeContracts = new List<ActiveContractState>();
        private readonly HashSet<string> _completedStoryContractIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _claimedRepeatableContractIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<ContractDefinitionData> _offeredRepeatableContracts = new List<ContractDefinitionData>();

        public int Credits { get; private set; }
        public int Xp { get; private set; }
        public int RaidsCompleted { get; private set; }
        public int RaidsExtracted { get; private set; }
        public int RaidsDied { get; private set; }
        public bool IsInfectedInHub { get; private set; }
        public int SecureContainerCapacity { get; private set; }
        public int BackpackGridWidth { get; private set; }
        public int BackpackGridHeight { get; private set; }
        public int SecureGridWidth { get; private set; }
        public int SecureGridHeight { get; private set; }
        public bool VehicleUnlocked { get; private set; }
        public int BunkerWorkbenchLevel { get; private set; } = 1;
        public int BunkerMedbayLevel { get; private set; } = 1;
        public int BunkerGarageLevel { get; private set; } = 0;
        public int CrewCount { get; private set; } = 1;
        public int RecruitedCrewCount => _recruitedCrewRoles.Count;
        public bool IsCrewUndersupplied { get; private set; }
        public int SkillTreeVersion { get; private set; } = ProfileSaveRecord.CurrentSkillTreeVersion;
        public bool HasPendingSkillTreeMigrationNotice { get; private set; }
        public IReadOnlyList<ActiveContractState> ActiveContracts => _activeContracts;
        public IReadOnlyCollection<string> CompletedStoryContractIds => _completedStoryContractIds;
        public IReadOnlyCollection<string> ClaimedRepeatableContractIds => _claimedRepeatableContractIds;
        public uint ContractRotationSeed { get; private set; }
        public int ContractRotationCounter { get; private set; }
        public IReadOnlyList<ContractDefinitionData> OfferedRepeatableContracts => _offeredRepeatableContracts;
        public InventoryContainer Stash { get; }
        public InventoryGrid StashGrid { get; private set; }
        public InventoryGrid LoadoutBackpackGrid { get; private set; }
        public InventoryGrid LoadoutSecureGrid { get; private set; }
        public bool HasPackedHubLoadoutItems =>
            (LoadoutBackpackGrid != null && !LoadoutBackpackGrid.IsEmpty) ||
            (LoadoutSecureGrid != null && !LoadoutSecureGrid.IsEmpty);
        public string SelectedMeleeWeaponId { get; private set; }
        public string SelectedFirearmWeaponId { get; private set; }
        public string SelectedAmmoItemId { get; private set; }
        public WeaponAttachmentFlags EquippedFirearmAttachments { get; private set; }
        private string _selectedFirearmInstanceId = string.Empty;

        public PlayerProfileState(ItemsAndLoadoutsConfig config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));

            Credits = config.StartingCredits;
            Xp = config.StartingXp;
            SecureContainerCapacity = config.SecureContainerCapacity;
            BackpackGridWidth = config.BackpackGridWidth;
            BackpackGridHeight = config.BackpackGridHeight;
            SecureGridWidth = config.SecureGridWidth;
            SecureGridHeight = config.SecureGridHeight;
            Stash = new InventoryContainer();
            StashGrid = new InventoryGrid(config.StashGridWidth, config.StashGridHeight);
            LoadoutBackpackGrid = InventoryGrid.CreateUnlimitedList();
            LoadoutSecureGrid = InventoryGrid.CreateFixedEntryList(Math.Max(1, SecureContainerCapacity));
            SelectedMeleeWeaponId = config.MeleeWeaponId;
            SelectedFirearmWeaponId = config.FirearmWeaponId;
            SelectedAmmoItemId = config.AmmoItemId;
            EquippedFirearmAttachments = WeaponAttachmentFlags.None;

            for (int i = 0; i < config.StartingStash.Count; i++)
            {
                ItemStack stack = config.StartingStash[i];
                AddToStash(stack.ItemId, stack.Quantity);
            }
        }

        public void AddToStash(string itemId, int quantity, WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return;
            }

            Stash.TryAdd(itemId, quantity);
            StashGrid.TryAutoAdd(itemId, quantity, _config, attachments);
        }

        /// <summary>
        /// Atomically verifies 2D StashGrid space before adding to both StashGrid and legacy Stash container.
        /// </summary>
        public bool TryAddToStashAtomic(string itemId, int quantity, WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return false;
            }

            ReconcileStashGridWithLegacyContainer();
            if (!StashGrid.CanAutoAdd(itemId, quantity, _config))
            {
                return false;
            }

            if (!StashGrid.TryAutoAdd(itemId, quantity, _config, attachments))
            {
                return false;
            }

            Stash.TryAdd(itemId, quantity);
            return true;
        }

        public int GetBunkerStationLevel(BunkerStationType stationType)
        {
            return stationType switch
            {
                BunkerStationType.Workbench => BunkerWorkbenchLevel,
                BunkerStationType.Medbay => BunkerMedbayLevel,
                BunkerStationType.Garage => BunkerGarageLevel,
                _ => 0
            };
        }

        public void SetBunkerStationLevel(BunkerStationType stationType, int level)
        {
            switch (stationType)
            {
                case BunkerStationType.Workbench:
                    BunkerWorkbenchLevel = Math.Clamp(level, 1, 3);
                    break;
                case BunkerStationType.Medbay:
                    BunkerMedbayLevel = Math.Clamp(level, 1, 3);
                    break;
                case BunkerStationType.Garage:
                    BunkerGarageLevel = Math.Clamp(level, 0, 3);
                    break;
            }
        }

        public void SetVehicleUnlocked(bool unlocked)
        {
            VehicleUnlocked = unlocked;
        }

        public void SetSelectedMeleeWeapon(string weaponId)
        {
            SelectedMeleeWeaponId = string.IsNullOrWhiteSpace(weaponId) ? string.Empty : weaponId.Trim();
        }

        public void ClearSelectedMeleeWeapon()
        {
            SelectedMeleeWeaponId = string.Empty;
        }

        public void SetSelectedFirearmWeapon(string weaponId, string ammoItemId = null)
        {
            string prevId = SelectedFirearmWeaponId;
            SelectedFirearmWeaponId = string.IsNullOrWhiteSpace(weaponId) ? string.Empty : weaponId.Trim();
            if (!string.Equals(prevId, SelectedFirearmWeaponId, StringComparison.Ordinal))
            {
                _selectedFirearmInstanceId = string.Empty;
            }

            if (!string.IsNullOrWhiteSpace(ammoItemId))
            {
                SelectedAmmoItemId = ammoItemId.Trim();
            }
            else if (!string.IsNullOrEmpty(SelectedFirearmWeaponId) &&
                     WeaponCatalogConfig.Default().TryGetWeapon(SelectedFirearmWeaponId, out WeaponDefinition def) &&
                     !string.IsNullOrWhiteSpace(def.AmmoItemId))
            {
                SelectedAmmoItemId = def.AmmoItemId;
            }
            else if (string.IsNullOrWhiteSpace(SelectedAmmoItemId))
            {
                SelectedAmmoItemId = _config.AmmoItemId;
            }

            // Issue #18: Synchronize EquippedFirearmAttachments with the newly selected weapon's own bound mods.
            if (string.IsNullOrEmpty(SelectedFirearmWeaponId))
            {
                _selectedFirearmInstanceId = string.Empty;
                EquippedFirearmAttachments = WeaponAttachmentFlags.None;
            }
            else
            {
                GridItemPlacement placement = StashGrid.FindWeaponPlacement(SelectedFirearmWeaponId, _selectedFirearmInstanceId);
                if (placement != null)
                {
                    _selectedFirearmInstanceId = placement.InstanceId;
                    EquippedFirearmAttachments = placement.Attachments;
                }
                else if (!string.Equals(prevId, SelectedFirearmWeaponId, StringComparison.Ordinal))
                {
                    EquippedFirearmAttachments = WeaponAttachmentFlags.None;
                }
            }
        }

        public void ClearSelectedFirearmWeapon()
        {
            SelectedFirearmWeaponId = string.Empty;
            _selectedFirearmInstanceId = string.Empty;
            EquippedFirearmAttachments = WeaponAttachmentFlags.None;
        }

        public void SetEquippedFirearmAttachments(WeaponAttachmentFlags attachments)
        {
            EquippedFirearmAttachments = attachments;
            if (!string.IsNullOrWhiteSpace(SelectedFirearmWeaponId))
            {
                GridItemPlacement placement = StashGrid.FindWeaponPlacement(SelectedFirearmWeaponId, _selectedFirearmInstanceId);
                if (placement != null)
                {
                    _selectedFirearmInstanceId = placement.InstanceId;
                    placement.Attachments = attachments;
                }
            }
        }

        /// <summary>
        /// Issue #18: Takes the selected firearm placement out of Stash into an active raid,
        /// returning the attachments bound to that specific weapon without altering other weapons in Stash.
        /// </summary>
        public bool TryTakeFirearmFromStashForRaid(string firearmWeaponId, out WeaponAttachmentFlags boundAttachments)
        {
            boundAttachments = WeaponAttachmentFlags.None;
            if (string.IsNullOrWhiteSpace(firearmWeaponId))
            {
                return false;
            }

            string normalized = firearmWeaponId.Trim();
            ReconcileStashGridWithLegacyContainer();
            if (Stash.GetCount(normalized) <= 0)
            {
                return false;
            }

            string preferredInst = string.Equals(normalized, SelectedFirearmWeaponId, StringComparison.Ordinal)
                ? _selectedFirearmInstanceId
                : null;

            if (StashGrid.TryRemovePreferredWeaponInstance(normalized, preferredInst, out GridItemPlacement removed))
            {
                Stash.TryRemove(normalized, 1);
                boundAttachments = removed.Attachments;
                if (string.Equals(normalized, SelectedFirearmWeaponId, StringComparison.Ordinal))
                {
                    _selectedFirearmInstanceId = string.Empty;
                    EquippedFirearmAttachments = WeaponAttachmentFlags.None;
                }

                return true;
            }

            if (!TryRemoveFromStash(normalized, 1))
            {
                return false;
            }

            if (string.Equals(normalized, SelectedFirearmWeaponId, StringComparison.Ordinal))
            {
                boundAttachments = EquippedFirearmAttachments;
                _selectedFirearmInstanceId = string.Empty;
                EquippedFirearmAttachments = WeaponAttachmentFlags.None;
            }

            return true;
        }

        public WeaponAttachmentFlags GetBoundAttachmentsForWeapon(string firearmWeaponId)
        {
            if (string.IsNullOrWhiteSpace(firearmWeaponId))
            {
                return WeaponAttachmentFlags.None;
            }

            ReconcileStashGridWithLegacyContainer();
            string preferredInst = string.Equals(firearmWeaponId.Trim(), SelectedFirearmWeaponId, StringComparison.Ordinal)
                ? _selectedFirearmInstanceId
                : null;
            GridItemPlacement p = StashGrid.FindWeaponPlacement(firearmWeaponId, preferredInst);
            return p != null ? p.Attachments : WeaponAttachmentFlags.None;
        }

        /// <summary>
        /// Issue #1: Ensures no sold or lost weapon remains lingering in the Hub Einsatz-Loadout.
        /// If the equipped firearm is no longer present in Stash, any mounted attachments are safely
        /// returned to Stash before clearing the firearm slot so no mods are orphaned or lost.
        /// </summary>
        /// <summary>
        /// Issue #60: Adds a returning firearm instance to Stash and selects that exact placement
        /// without overwriting or duplicating attachments on other copies of the same weapon in Stash.
        /// </summary>
        public string AddWeaponToStashAndSelect(string weaponId, WeaponAttachmentFlags attachments, string ammoItemId = null)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                return string.Empty;
            }

            string normalized = weaponId.Trim();
            var existingIds = new HashSet<string>(StashGrid.Placements.Count, StringComparer.Ordinal);
            for (int i = 0; i < StashGrid.Placements.Count; i++)
            {
                existingIds.Add(StashGrid.Placements[i].InstanceId);
            }

            AddToStash(normalized, 1, attachments);

            GridItemPlacement addedPlacement = null;
            for (int i = StashGrid.Placements.Count - 1; i >= 0; i--)
            {
                GridItemPlacement p = StashGrid.Placements[i];
                if (!existingIds.Contains(p.InstanceId) && string.Equals(p.ItemId, normalized, StringComparison.Ordinal))
                {
                    addedPlacement = p;
                    break;
                }
            }

            SelectedFirearmWeaponId = normalized;
            if (!string.IsNullOrWhiteSpace(ammoItemId))
            {
                SelectedAmmoItemId = ammoItemId.Trim();
            }
            else if (WeaponCatalogConfig.Default().TryGetWeapon(normalized, out WeaponDefinition def) &&
                     !string.IsNullOrWhiteSpace(def.AmmoItemId))
            {
                SelectedAmmoItemId = def.AmmoItemId;
            }
            else if (string.IsNullOrWhiteSpace(SelectedAmmoItemId))
            {
                SelectedAmmoItemId = _config.AmmoItemId;
            }

            if (addedPlacement != null)
            {
                _selectedFirearmInstanceId = addedPlacement.InstanceId;
                EquippedFirearmAttachments = addedPlacement.Attachments;
                return addedPlacement.InstanceId;
            }

            _selectedFirearmInstanceId = string.Empty;
            EquippedFirearmAttachments = WeaponAttachmentFlags.None;
            return string.Empty;
        }

        public WeaponReconcileResult ReconcileEquippedWeaponsWithStash(WeaponCatalogConfig weaponCatalog = null)
        {
            bool meleeCleared = false;
            bool firearmCleared = false;
            int returnedMods = 0;

            if (!string.IsNullOrWhiteSpace(SelectedMeleeWeaponId) &&
                Stash.GetCount(SelectedMeleeWeaponId) <= 0)
            {
                SelectedMeleeWeaponId = string.Empty;
                meleeCleared = true;
            }

            if (!string.IsNullOrWhiteSpace(SelectedFirearmWeaponId) &&
                Stash.GetCount(SelectedFirearmWeaponId) <= 0)
            {
                if (EquippedFirearmAttachments != WeaponAttachmentFlags.None)
                {
                    WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
                    List<string> modIds = catalog.ExpandAttachmentItemIds(EquippedFirearmAttachments);
                    for (int i = 0; i < modIds.Count; i++)
                    {
                        AddToStash(modIds[i], 1);
                        returnedMods++;
                    }

                    EquippedFirearmAttachments = WeaponAttachmentFlags.None;
                }

                SelectedFirearmWeaponId = string.Empty;
                _selectedFirearmInstanceId = string.Empty;
                firearmCleared = true;
            }

            return new WeaponReconcileResult(meleeCleared, firearmCleared, returnedMods);
        }

        /// <summary>
        /// Issue #8: Atomically packs an item quantity from Stash into the Hub Loadout Backpack or Secure grid.
        /// </summary>
        public bool TryPackItemFromStashToLoadout(
            string itemId,
            int quantity,
            bool toSecureContainer,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null)
        {
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0 || !_config.TryGetItem(itemId, out ItemDefinition def))
            {
                return false;
            }

            ReconcileStashGridWithLegacyContainer();
            if (Stash.GetCount(def.Id) < quantity)
            {
                return false;
            }

            InventoryGrid dest = toSecureContainer ? LoadoutSecureGrid : LoadoutBackpackGrid;
            if (toSecureContainer && !CanLoadoutSecureAccept(def.Id, quantity))
            {
                return false;
            }

            if (dest.IsListMode)
            {
                if (!dest.CanAutoAdd(def.Id, quantity, _config))
                {
                    return false;
                }

                if (!TryRemoveFromStash(def.Id, quantity))
                {
                    return false;
                }

                if (!dest.TryAutoAdd(def.Id, quantity, _config))
                {
                    AddToStash(def.Id, quantity);
                    return false;
                }

                return true;
            }

            if (targetX.HasValue && targetY.HasValue)
            {
                // Issue #36: A single target cell can only hold one stack (<= MaxStack). Clamp BEFORE removing from the
                // stash so dragging a big aggregated stash stack onto a cell never silently destroys the overflow.
                quantity = Math.Min(quantity, Math.Max(1, def.MaxStack));
                bool rot = targetRotated ?? false;
                if (!CanPlaceOrMergeInGrid(dest, def.Id, quantity, targetX.Value, targetY.Value, rot))
                {
                    return false;
                }

                if (!TryRemoveFromStash(def.Id, quantity))
                {
                    return false;
                }

                if (!TryPlaceOrMergeIntoGrid(dest, def.Id, quantity, targetX.Value, targetY.Value, rot))
                {
                    AddToStash(def.Id, quantity);
                    return false;
                }

                return true;
            }

            if (!dest.CanAutoAdd(def.Id, quantity, _config))
            {
                return false;
            }

            if (!TryRemoveFromStash(def.Id, quantity))
            {
                return false;
            }

            if (!dest.TryAutoAdd(def.Id, quantity, _config))
            {
                AddToStash(def.Id, quantity);
                return false;
            }

            return true;
        }

        /// <summary>
        /// Issue #8: Atomically packs a specific StashGrid tile (or a split portion of it) into Loadout Backpack/Secure.
        /// </summary>
        public bool TryPackStashInstanceToLoadout(
            string stashInstanceId,
            bool toSecureContainer,
            int? explicitQuantity = null,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null)
        {
            ReconcileStashGridWithLegacyContainer();
            GridItemPlacement src = StashGrid.FindByInstanceId(stashInstanceId);
            if (src == null || src.Quantity <= 0)
            {
                return false;
            }

            int moveQty = explicitQuantity.HasValue
                ? Math.Clamp(explicitQuantity.Value, 1, src.Quantity)
                : src.Quantity;

            InventoryGrid dest = toSecureContainer ? LoadoutSecureGrid : LoadoutBackpackGrid;
            WeaponAttachmentFlags boundAtt = moveQty == src.Quantity ? src.Attachments : WeaponAttachmentFlags.None;
            if (toSecureContainer && !CanLoadoutSecureAccept(src.ItemId, moveQty, boundAtt))
            {
                return false;
            }

            bool rot = targetRotated ?? src.IsRotated;
            if (dest.IsListMode)
            {
                if (!dest.CanAutoAdd(src.ItemId, moveQty, _config, boundAtt))
                {
                    return false;
                }
            }
            else if (targetX.HasValue && targetY.HasValue)
            {
                if (!CanPlaceOrMergeInGrid(dest, src.ItemId, moveQty, targetX.Value, targetY.Value, rot))
                {
                    return false;
                }
            }
            else if (!dest.CanAutoAdd(src.ItemId, moveQty, _config, boundAtt))
            {
                return false;
            }

            string itemId = src.ItemId;
            if (!StashGrid.TryRemoveInstance(stashInstanceId, moveQty, out _))
            {
                return false;
            }

            Stash.TryRemove(itemId, moveQty);

            bool placed = !dest.IsListMode && targetX.HasValue && targetY.HasValue
                ? TryPlaceOrMergeIntoGrid(dest, itemId, moveQty, targetX.Value, targetY.Value, rot, boundAtt)
                : dest.TryAutoAdd(itemId, moveQty, _config, boundAtt);

            if (!placed)
            {
                AddToStash(itemId, moveQty, boundAtt);
                return false;
            }

            return true;
        }

        /// <summary>
        /// Issue #125: Atomically equips a weapon directly from the Hub Loadout Backpack or Secure grid into
        /// the matching weapon slot (Melee or Firearm). Moves the new weapon into Stash (preserving its bound
        /// WeaponAttachmentFlags and selecting that exact placement) and, when <paramref name="swapPreviousEquippedIntoGrid"/>
        /// is true, swaps the previously equipped weapon out of Stash into the freed loadout cells (or keeps it
        /// safely in Stash if the loadout grid has no space for the larger previous weapon).
        /// </summary>
        public bool TryEquipLoadoutGridWeapon(
            ActiveWeaponSlot targetSlot,
            string loadoutInstanceId,
            bool fromSecureContainer,
            bool swapPreviousEquippedIntoGrid,
            WeaponCatalogConfig weaponCatalog,
            out string equippedWeaponId,
            out WeaponAttachmentFlags equippedAttachments,
            out bool previousSwappedIntoGrid,
            out string messageDe)
        {
            equippedWeaponId = string.Empty;
            equippedAttachments = WeaponAttachmentFlags.None;
            previousSwappedIntoGrid = false;

            if (targetSlot != ActiveWeaponSlot.Melee && targetSlot != ActiveWeaponSlot.Firearm)
            {
                messageDe = "Ungültiger Waffenslot.";
                return false;
            }

            InventoryGrid srcGrid = fromSecureContainer ? LoadoutSecureGrid : LoadoutBackpackGrid;
            GridItemPlacement target = srcGrid != null ? srcGrid.FindByInstanceId(loadoutInstanceId) : null;
            if (target == null || target.Quantity <= 0)
            {
                messageDe = "Waffe nicht im Rucksack-Raster gefunden.";
                return false;
            }

            WeaponCatalogConfig wCfg = weaponCatalog ?? WeaponCatalogConfig.Default();
            if (!wCfg.TryGetWeapon(target.ItemId, out WeaponDefinition weaponDef))
            {
                messageDe = targetSlot == ActiveWeaponSlot.Melee
                    ? "Nur Nahkampfwaffen können in den Nahkampf-Slot gezogen werden."
                    : "Nur Schusswaffen können in den Schusswaffen-Slot gezogen werden.";
                return false;
            }

            string newDisplayName = _config.GetDisplayName(weaponDef.WeaponId);
            if (weaponDef.Slot != targetSlot)
            {
                messageDe = targetSlot == ActiveWeaponSlot.Melee
                    ? string.Format(CultureInfo.InvariantCulture, "{0} ist eine Schusswaffe und passt nicht in den Nahkampf-Slot.", newDisplayName)
                    : string.Format(CultureInfo.InvariantCulture, "{0} ist eine Nahkampfwaffe und passt nicht in den Schusswaffen-Slot.", newDisplayName);
                return false;
            }

            ReconcileStashGridWithLegacyContainer();

            string prevWeaponId = targetSlot == ActiveWeaponSlot.Melee ? SelectedMeleeWeaponId : SelectedFirearmWeaponId;
            string prevFirearmInstId = _selectedFirearmInstanceId;
            WeaponAttachmentFlags prevEquippedMods = EquippedFirearmAttachments;
            bool isFirearmSlot = targetSlot == ActiveWeaponSlot.Firearm;

            bool hasPrevToSwap = swapPreviousEquippedIntoGrid &&
                                 !string.IsNullOrWhiteSpace(prevWeaponId) &&
                                 Stash.GetCount(prevWeaponId) > 0;

            GridItemPlacement prevPlacement = hasPrevToSwap
                ? StashGrid.FindWeaponPlacement(prevWeaponId, isFirearmSlot ? prevFirearmInstId : null)
                : null;
            WeaponAttachmentFlags prevBoundMods = isFirearmSlot && prevPlacement != null
                ? prevPlacement.Attachments
                : WeaponAttachmentFlags.None;

            // Snapshots guarantee lossless rollback of all 3 grids + legacy Stash + selection state.
            List<GridPlacementSaveData> stashSnap = StashGrid.ExportPlacements();
            List<GridPlacementSaveData> bpSnap = LoadoutBackpackGrid.ExportPlacements();
            List<GridPlacementSaveData> secSnap = LoadoutSecureGrid.ExportPlacements();
            List<ItemStack> stashLegacySnap = Stash.ToSortedList();

            int freedX = target.X;
            int freedY = target.Y;
            bool freedRot = target.IsRotated;
            WeaponAttachmentFlags newBoundMods = isFirearmSlot ? target.Attachments : WeaponAttachmentFlags.None;

            if (!srcGrid.TryRemoveInstance(loadoutInstanceId, 1, out _))
            {
                messageDe = "Waffe konnte nicht aus dem Rucksack entnommen werden.";
                return false;
            }

            // Try swapping the previously equipped weapon into the freed loadout cells / list (preserving its bound mods).
            if (prevPlacement != null)
            {
                string prevId = prevPlacement.ItemId;
                bool canPutInSource = !fromSecureContainer || CanLoadoutSecureAccept(prevId, 1, prevBoundMods);
                bool placedInSrc = false;
                if (canPutInSource)
                {
                    placedInSrc = srcGrid.IsListMode
                        ? srcGrid.TryAutoAdd(prevId, 1, _config, prevBoundMods)
                        : (srcGrid.TryPlaceNew(prevId, 1, freedX, freedY, freedRot, _config, out _, prevBoundMods) ||
                           srcGrid.TryPlaceNew(prevId, 1, freedX, freedY, !freedRot, _config, out _, prevBoundMods) ||
                           srcGrid.TryAutoAdd(prevId, 1, _config, prevBoundMods));
                }

                bool placedInFallbackBp = false;
                if (!placedInSrc && fromSecureContainer)
                {
                    placedInFallbackBp = LoadoutBackpackGrid.TryAutoAdd(prevId, 1, _config, prevBoundMods);
                }

                if (placedInSrc || placedInFallbackBp)
                {
                    if (StashGrid.TryRemoveInstance(prevPlacement.InstanceId, 1, out _))
                    {
                        Stash.TryRemove(prevId, 1);
                        previousSwappedIntoGrid = true;
                    }
                    else
                    {
                        LoadoutBackpackGrid.ImportPlacements(bpSnap, null, _config);
                        LoadoutSecureGrid.ImportPlacements(secSnap, null, _config);
                        if (!srcGrid.IsListMode)
                        {
                            GridItemPlacement restoredTarget = srcGrid.GetItemAtCell(freedX, freedY);
                            if (restoredTarget != null && string.Equals(restoredTarget.ItemId, weaponDef.WeaponId, StringComparison.Ordinal))
                            {
                                srcGrid.TryRemoveInstance(restoredTarget.InstanceId, 1, out _);
                            }
                        }
                    }
                }
            }

            if (!StashGrid.CanAutoAdd(weaponDef.WeaponId, 1, _config))
            {
                StashGrid.ImportPlacements(stashSnap, null, _config);
                LoadoutBackpackGrid.ImportPlacements(bpSnap, null, _config);
                LoadoutSecureGrid.ImportPlacements(secSnap, null, _config);
                Stash.Clear();
                for (int i = 0; i < stashLegacySnap.Count; i++)
                {
                    Stash.TryAdd(stashLegacySnap[i].ItemId, stashLegacySnap[i].Quantity);
                }

                SelectedMeleeWeaponId = targetSlot == ActiveWeaponSlot.Melee ? prevWeaponId : SelectedMeleeWeaponId;
                SelectedFirearmWeaponId = isFirearmSlot ? prevWeaponId : SelectedFirearmWeaponId;
                _selectedFirearmInstanceId = isFirearmSlot ? prevFirearmInstId : _selectedFirearmInstanceId;
                EquippedFirearmAttachments = isFirearmSlot ? prevEquippedMods : EquippedFirearmAttachments;
                previousSwappedIntoGrid = false;
                messageDe = "Kein Platz im Lager für den Waffenwechsel.";
                return false;
            }

            if (isFirearmSlot)
            {
                AddWeaponToStashAndSelect(weaponDef.WeaponId, newBoundMods, weaponDef.AmmoItemId);
                equippedAttachments = EquippedFirearmAttachments;
            }
            else
            {
                AddToStash(weaponDef.WeaponId, 1);
                SetSelectedMeleeWeapon(weaponDef.WeaponId);
                equippedAttachments = WeaponAttachmentFlags.None;
            }

            equippedWeaponId = weaponDef.WeaponId;

            if (previousSwappedIntoGrid)
            {
                string prevName = _config.GetDisplayName(prevWeaponId);
                messageDe = string.Format(
                    CultureInfo.InvariantCulture,
                    "Ausgerüstet: {0} ({1} in den Rucksack gelegt).",
                    newDisplayName,
                    prevName);
            }
            else if (hasPrevToSwap)
            {
                string prevName = _config.GetDisplayName(prevWeaponId);
                messageDe = string.Format(
                    CultureInfo.InvariantCulture,
                    "Ausgerüstet: {0} ({1} im Lager behalten).",
                    newDisplayName,
                    prevName);
            }
            else
            {
                messageDe = string.Format(CultureInfo.InvariantCulture, "{0} ausgerüstet.", newDisplayName);
            }

            return true;
        }

        /// <summary>
        /// Issue #8: Atomically unpacks an item tile from Loadout Backpack or Secure back into Stash.
        /// </summary>
        public bool TryUnpackLoadoutInstanceToStash(
            string loadoutInstanceId,
            bool fromSecureContainer,
            int? explicitQuantity = null,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null)
        {
            ReconcileStashGridWithLegacyContainer();
            InventoryGrid srcGrid = fromSecureContainer ? LoadoutSecureGrid : LoadoutBackpackGrid;
            GridItemPlacement src = srcGrid.FindByInstanceId(loadoutInstanceId);
            if (src == null || src.Quantity <= 0)
            {
                return false;
            }

            int moveQty = explicitQuantity.HasValue
                ? Math.Clamp(explicitQuantity.Value, 1, src.Quantity)
                : src.Quantity;

            bool rot = targetRotated ?? src.IsRotated;
            if (targetX.HasValue && targetY.HasValue)
            {
                if (!CanPlaceOrMergeInGrid(StashGrid, src.ItemId, moveQty, targetX.Value, targetY.Value, rot))
                {
                    return false;
                }
            }
            else if (!StashGrid.CanAutoAdd(src.ItemId, moveQty, _config))
            {
                return false;
            }

            string itemId = src.ItemId;
            WeaponAttachmentFlags boundAtt = moveQty == src.Quantity ? src.Attachments : WeaponAttachmentFlags.None;
            int oldX = src.X;
            int oldY = src.Y;
            bool oldRot = src.IsRotated;
            if (!srcGrid.TryRemoveInstance(loadoutInstanceId, moveQty, out _))
            {
                return false;
            }

            bool placed = (targetX.HasValue && targetY.HasValue)
                ? TryPlaceOrMergeIntoGrid(StashGrid, itemId, moveQty, targetX.Value, targetY.Value, rot, boundAtt)
                : StashGrid.TryAutoAdd(itemId, moveQty, _config, boundAtt);

            if (!placed)
            {
                if (!srcGrid.TryPlaceNew(itemId, moveQty, oldX, oldY, oldRot, _config, out _, boundAtt))
                {
                    srcGrid.TryAutoAdd(itemId, moveQty, _config, boundAtt);
                }

                return false;
            }

            Stash.TryAdd(itemId, moveQty);
            return true;
        }

        public bool TryMoveInLoadoutGrid(bool inSecureContainer, string instanceId, int targetX, int targetY, bool targetRotated)
        {
            InventoryGrid grid = inSecureContainer ? LoadoutSecureGrid : LoadoutBackpackGrid;
            return grid.TryMove(instanceId, targetX, targetY, targetRotated, _config);
        }

        public bool TryRotateInLoadoutGrid(bool inSecureContainer, string instanceId)
        {
            InventoryGrid grid = inSecureContainer ? LoadoutSecureGrid : LoadoutBackpackGrid;
            return grid.TryRotateInPlace(instanceId, _config);
        }

        public bool TryTransferBetweenLoadoutGrids(
            string instanceId,
            bool fromSecureContainer,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null)
        {
            InventoryGrid src = fromSecureContainer ? LoadoutSecureGrid : LoadoutBackpackGrid;
            InventoryGrid dst = fromSecureContainer ? LoadoutBackpackGrid : LoadoutSecureGrid;
            if (!fromSecureContainer)
            {
                GridItemPlacement cand = src.FindByInstanceId(instanceId);
                if (cand == null || !CanLoadoutSecureAccept(cand.ItemId, cand.Quantity, cand.Attachments))
                {
                    return false;
                }
            }

            return InventoryGrid.TryTransfer(src, instanceId, dst, _config, targetX, targetY, targetRotated);
        }

        public bool TrySplitInLoadoutGrid(
            bool inSecureContainer,
            string instanceId,
            out GridItemPlacement splitStack,
            int? explicitSplitQuantity = null,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null,
            bool? targetInSecureContainer = null)
        {
            splitStack = null;
            bool destSecure = targetInSecureContainer ?? inSecureContainer;
            if (destSecure == inSecureContainer)
            {
                InventoryGrid grid = inSecureContainer ? LoadoutSecureGrid : LoadoutBackpackGrid;
                return grid.TrySplitStack(instanceId, _config, out splitStack, explicitSplitQuantity, targetX, targetY, targetRotated);
            }

            InventoryGrid sourceGrid = inSecureContainer ? LoadoutSecureGrid : LoadoutBackpackGrid;
            InventoryGrid destGrid = destSecure ? LoadoutSecureGrid : LoadoutBackpackGrid;
            GridItemPlacement source = sourceGrid.FindByInstanceId(instanceId);
            if (source == null || source.Quantity < 2)
            {
                return false;
            }

            int moveQty = explicitSplitQuantity.HasValue
                ? Math.Clamp(explicitSplitQuantity.Value, 1, source.Quantity - 1)
                : Math.Max(1, source.Quantity / 2);

            if (destSecure && (!_config.TryGetItem(source.ItemId, out ItemDefinition splitDef) || splitDef.IsRaidOnlyItem))
            {
                return false;
            }

            if (destGrid.IsListMode)
            {
                if (destGrid.StorageMode == InventoryStorageMode.FixedEntryList && destGrid.EntryCount >= destGrid.MaxEntries)
                {
                    return false;
                }

                if (!destGrid.TryPlaceNew(source.ItemId, moveQty, 0, 0, false, _config, out splitStack))
                {
                    return false;
                }

                source.Quantity -= moveQty;
                return true;
            }

            if (destSecure && !CanLoadoutSecureAccept(source.ItemId, moveQty))
            {
                return false;
            }

            int destX;
            int destY;
            bool destRot;
            if (targetX.HasValue && targetY.HasValue)
            {
                destRot = targetRotated ?? source.IsRotated;
                int w = destRot ? source.BaseHeight : source.BaseWidth;
                int h = destRot ? source.BaseWidth : source.BaseHeight;
                if (!destGrid.CanPlaceRect(targetX.Value, targetY.Value, w, h))
                {
                    return false;
                }

                destX = targetX.Value;
                destY = targetY.Value;
            }
            else if (!destGrid.TryFindFreePlacement(source.ItemId, _config, out destX, out destY, out destRot))
            {
                return false;
            }

            if (!destGrid.TryPlaceNew(source.ItemId, moveQty, destX, destY, destRot, _config, out splitStack))
            {
                return false;
            }

            source.Quantity -= moveQty;
            return true;
        }

        public bool TrySplitInStashGrid(
            string instanceId,
            out GridItemPlacement splitStack,
            int? explicitSplitQuantity = null,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null)
        {
            ReconcileStashGridWithLegacyContainer();
            return StashGrid.TrySplitStack(instanceId, _config, out splitStack, explicitSplitQuantity, targetX, targetY, targetRotated);
        }

        public int GetTotalPackedLoadoutCount(string itemId)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                return 0;
            }

            return LoadoutBackpackGrid.GetCount(itemId) + LoadoutSecureGrid.GetCount(itemId);
        }

        public bool CanLoadoutSecureAccept(
            string itemId,
            int quantity = 1,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return false;
            }

            if (!_config.TryGetItem(itemId, out ItemDefinition def) || def.IsRaidOnlyItem)
            {
                return false;
            }

            return LoadoutSecureGrid.CanAutoAdd(def.Id, quantity, _config, attachments);
        }

        private bool CanPlaceOrMergeInGrid(InventoryGrid grid, string itemId, int quantity, int x, int y, bool rotated)
        {
            if (grid == null || string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return false;
            }

            GridItemPlacement occupant = grid.GetItemAtCell(x, y);
            if (occupant != null && string.Equals(occupant.ItemId, itemId, StringComparison.Ordinal))
            {
                int maxStack = _config.TryGetItem(itemId, out ItemDefinition def) ? def.MaxStack : 1;
                if (occupant.Quantity + quantity <= maxStack)
                {
                    return true;
                }
            }

            return grid.CanPlaceAt(itemId, x, y, rotated, _config);
        }

        private bool TryPlaceOrMergeIntoGrid(
            InventoryGrid grid,
            string itemId,
            int quantity,
            int x,
            int y,
            bool rotated,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            if (grid == null || string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return false;
            }

            GridItemPlacement occupant = grid.GetItemAtCell(x, y);
            if (occupant != null && string.Equals(occupant.ItemId, itemId, StringComparison.Ordinal))
            {
                int maxStack = _config.TryGetItem(itemId, out ItemDefinition def) ? def.MaxStack : 1;
                if (occupant.Quantity + quantity <= maxStack)
                {
                    occupant.Quantity += quantity;
                    return true;
                }
            }

            return grid.TryPlaceNew(itemId, quantity, x, y, rotated, _config, out _, attachments);
        }

        public int GetTraderVolume(string traderId)
        {
            return GetTraderProgress(traderId).TradeVolumeCredits;
        }

        public TraderProgressSaveData GetTraderProgress(string traderId)
        {
            if (string.IsNullOrWhiteSpace(traderId))
            {
                return new TraderProgressSaveData(string.Empty, 0);
            }

            string key = traderId.Trim();
            return _traderProgress.TryGetValue(key, out TraderProgressSaveData progress)
                ? progress
                : new TraderProgressSaveData(key, 0);
        }

        public int GetTraderReputationPoints(string traderId)
        {
            return GetTraderProgress(traderId).ReputationPoints;
        }

        public int GetTraderCompletedContractsCount(string traderId)
        {
            return GetTraderProgress(traderId).CompletedContractsCount;
        }

        public void AddTraderVolume(string traderId, int amount)
        {
            if (string.IsNullOrWhiteSpace(traderId) || amount <= 0)
            {
                return;
            }

            string key = traderId.Trim();
            TraderProgressSaveData current = GetTraderProgress(key);
            long sum = (long)current.TradeVolumeCredits + amount;
            int nextVolume = sum > int.MaxValue ? int.MaxValue : (int)sum;
            _traderProgress[key] = new TraderProgressSaveData(
                key,
                nextVolume,
                current.ReputationPoints,
                current.CompletedContractsCount,
                current.LegacyReputationFloor);
        }

        public void SetTraderVolume(string traderId, int amount)
        {
            if (string.IsNullOrWhiteSpace(traderId))
            {
                return;
            }

            string key = traderId.Trim();
            TraderProgressSaveData current = GetTraderProgress(key);
            _traderProgress[key] = new TraderProgressSaveData(
                key,
                Math.Max(0, amount),
                current.ReputationPoints,
                current.CompletedContractsCount,
                current.LegacyReputationFloor);
        }

        public void SetTraderProgress(TraderProgressSaveData progress)
        {
            if (string.IsNullOrWhiteSpace(progress.TraderId))
            {
                return;
            }

            string key = progress.TraderId.Trim();
            _traderProgress[key] = new TraderProgressSaveData(
                key,
                progress.TradeVolumeCredits,
                progress.ReputationPoints,
                progress.CompletedContractsCount,
                progress.LegacyReputationFloor);
        }

        public void AddTraderContractCompletion(string traderId, int reputationPoints)
        {
            if (string.IsNullOrWhiteSpace(traderId))
            {
                return;
            }

            string key = traderId.Trim();
            TraderProgressSaveData current = GetTraderProgress(key);
            long nextRep = (long)current.ReputationPoints + Math.Max(0, reputationPoints);
            int clampedRep = nextRep > int.MaxValue ? int.MaxValue : (int)nextRep;
            int nextContracts = current.CompletedContractsCount < int.MaxValue
                ? current.CompletedContractsCount + 1
                : int.MaxValue;
            _traderProgress[key] = new TraderProgressSaveData(
                key,
                current.TradeVolumeCredits,
                clampedRep,
                nextContracts,
                current.LegacyReputationFloor);
        }

        public void SetTraderLegacyReputationFloor(string traderId, int floor)
        {
            if (string.IsNullOrWhiteSpace(traderId))
            {
                return;
            }

            string key = traderId.Trim();
            TraderProgressSaveData current = GetTraderProgress(key);
            int nextFloor = Math.Clamp(Math.Max(current.LegacyReputationFloor, floor), 0, 3);
            _traderProgress[key] = new TraderProgressSaveData(
                key,
                current.TradeVolumeCredits,
                current.ReputationPoints,
                current.CompletedContractsCount,
                nextFloor);
        }

        public List<TraderProgressSaveData> ExportTraderProgress()
        {
            var list = new List<TraderProgressSaveData>(_traderProgress.Count);
            foreach (KeyValuePair<string, TraderProgressSaveData> pair in _traderProgress)
            {
                TraderProgressSaveData p = pair.Value;
                if (!string.IsNullOrWhiteSpace(pair.Key) &&
                    (p.TradeVolumeCredits > 0 || p.ReputationPoints > 0 || p.CompletedContractsCount > 0 || p.LegacyReputationFloor > 0))
                {
                    list.Add(p);
                }
            }

            list.Sort((a, b) => string.Compare(a.TraderId, b.TraderId, StringComparison.Ordinal));
            return list;
        }

        public ActiveContractState FindActiveContract(string contractId)
        {
            if (string.IsNullOrWhiteSpace(contractId))
            {
                return null;
            }

            string trimmed = contractId.Trim();
            for (int i = 0; i < _activeContracts.Count; i++)
            {
                if (string.Equals(_activeContracts[i].ContractId, trimmed, StringComparison.Ordinal))
                {
                    return _activeContracts[i];
                }
            }

            return null;
        }

        public void AddActiveContract(ActiveContractState state)
        {
            if (state == null || string.IsNullOrWhiteSpace(state.ContractId))
            {
                return;
            }

            string id = state.ContractId.Trim();
            for (int i = 0; i < _activeContracts.Count; i++)
            {
                if (string.Equals(_activeContracts[i].ContractId, id, StringComparison.Ordinal))
                {
                    _activeContracts[i] = state.Clone();
                    return;
                }
            }

            _activeContracts.Add(state.Clone());
        }

        public bool RemoveActiveContract(string contractId)
        {
            if (string.IsNullOrWhiteSpace(contractId))
            {
                return false;
            }

            string trimmed = contractId.Trim();
            for (int i = 0; i < _activeContracts.Count; i++)
            {
                if (string.Equals(_activeContracts[i].ContractId, trimmed, StringComparison.Ordinal))
                {
                    _activeContracts.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        public bool HasCompletedStoryContract(string contractId)
        {
            return !string.IsNullOrWhiteSpace(contractId) && _completedStoryContractIds.Contains(contractId.Trim());
        }

        public void MarkStoryContractCompleted(string contractId)
        {
            if (!string.IsNullOrWhiteSpace(contractId))
            {
                _completedStoryContractIds.Add(contractId.Trim());
            }
        }

        public bool HasClaimedRepeatableContract(string contractId)
        {
            return !string.IsNullOrWhiteSpace(contractId) && _claimedRepeatableContractIds.Contains(contractId.Trim());
        }

        public void MarkRepeatableContractClaimed(string contractId)
        {
            if (!string.IsNullOrWhiteSpace(contractId))
            {
                _claimedRepeatableContractIds.Add(contractId.Trim());
            }
        }

        public void ClearClaimedRepeatableContracts()
        {
            _claimedRepeatableContractIds.Clear();
        }

        public void SetContractRotationState(uint seed, int counter)
        {
            ContractRotationSeed = seed == 0u ? DeterministicRng.DefaultFallbackSeed : seed;
            ContractRotationCounter = Math.Max(0, counter);
        }

        public void SetOfferedRepeatableContracts(IReadOnlyList<ContractDefinitionData> offers)
        {
            _offeredRepeatableContracts.Clear();
            if (offers == null)
            {
                return;
            }

            for (int i = 0; i < offers.Count; i++)
            {
                if (offers[i] != null && !string.IsNullOrWhiteSpace(offers[i].contractId))
                {
                    _offeredRepeatableContracts.Add(ContractDefinition.CloneData(offers[i]));
                }
            }
        }

        public ContractDefinition FindOfferedRepeatableContract(string contractId)
        {
            if (string.IsNullOrWhiteSpace(contractId))
            {
                return null;
            }

            string trimmed = contractId.Trim();
            for (int i = 0; i < _offeredRepeatableContracts.Count; i++)
            {
                ContractDefinitionData raw = _offeredRepeatableContracts[i];
                if (raw != null && string.Equals(raw.contractId, trimmed, StringComparison.Ordinal))
                {
                    return ContractDefinition.FromData(raw);
                }
            }

            return null;
        }

        public List<ActiveContractState> ExportActiveContracts()
        {
            var list = new List<ActiveContractState>(_activeContracts.Count);
            for (int i = 0; i < _activeContracts.Count; i++)
            {
                if (_activeContracts[i] != null && !string.IsNullOrWhiteSpace(_activeContracts[i].ContractId))
                {
                    list.Add(_activeContracts[i].Clone());
                }
            }

            return list;
        }

        public List<string> ExportCompletedStoryContractIds()
        {
            var list = new List<string>(_completedStoryContractIds);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        public List<string> ExportClaimedRepeatableContractIds()
        {
            var list = new List<string>(_claimedRepeatableContractIds);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        public List<ContractDefinitionData> ExportOfferedRepeatableContracts()
        {
            var list = new List<ContractDefinitionData>(_offeredRepeatableContracts.Count);
            for (int i = 0; i < _offeredRepeatableContracts.Count; i++)
            {
                if (_offeredRepeatableContracts[i] != null && !string.IsNullOrWhiteSpace(_offeredRepeatableContracts[i].contractId))
                {
                    list.Add(ContractDefinition.CloneData(_offeredRepeatableContracts[i]));
                }
            }

            return list;
        }

        public bool HasCrewRole(string roleId)
        {
            return !string.IsNullOrWhiteSpace(roleId) && _recruitedCrewRoles.Contains(roleId.Trim());
        }

        public bool AddCrewRole(string roleId)
        {
            if (string.IsNullOrWhiteSpace(roleId))
            {
                return false;
            }

            if (_recruitedCrewRoles.Add(roleId.Trim()))
            {
                CrewCount = 1 + _recruitedCrewRoles.Count;
                return true;
            }

            return false;
        }

        public bool RemoveCrewRole(string roleId)
        {
            if (string.IsNullOrWhiteSpace(roleId))
            {
                return false;
            }

            if (_recruitedCrewRoles.Remove(roleId.Trim()))
            {
                CrewCount = 1 + _recruitedCrewRoles.Count;
                if (_recruitedCrewRoles.Count == 0)
                {
                    IsCrewUndersupplied = false;
                }

                return true;
            }

            return false;
        }

        public void SetCrewUndersupplied(bool undersupplied)
        {
            IsCrewUndersupplied = undersupplied && _recruitedCrewRoles.Count > 0;
        }

        public List<string> ExportRecruitedCrewRoles()
        {
            var list = new List<string>(_recruitedCrewRoles);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        public int GetSkillRank(string skillId)
        {
            if (string.IsNullOrWhiteSpace(skillId))
            {
                return 0;
            }

            return _skillRanks.TryGetValue(skillId.Trim(), out int rank) ? Math.Max(0, rank) : 0;
        }

        public void SetSkillRank(string skillId, int rank)
        {
            if (string.IsNullOrWhiteSpace(skillId))
            {
                return;
            }

            string key = skillId.Trim();
            if (rank <= 0)
            {
                _skillRanks.Remove(key);
            }
            else
            {
                _skillRanks[key] = rank;
            }
        }

        public void ClearAllSkillRanks()
        {
            _skillRanks.Clear();
        }

        public void DismissSkillTreeMigrationNotice()
        {
            HasPendingSkillTreeMigrationNotice = false;
        }

        public int GetTotalSpentSkillPoints(CrewAndSkillsConfig config = null)
        {
            int total = 0;
            if (config != null)
            {
                for (int i = 0; i < config.Skills.Count; i++)
                {
                    SkillDefinition def = config.Skills[i];
                    total += Math.Clamp(GetSkillRank(def.SkillId), 0, def.MaxRank);
                }

                return total;
            }

            foreach (KeyValuePair<string, int> pair in _skillRanks)
            {
                if (pair.Value > 0)
                {
                    total += pair.Value;
                }
            }

            return total;
        }

        public List<SkillRankSaveData> ExportSkillRanks()
        {
            var list = new List<SkillRankSaveData>(_skillRanks.Count);
            foreach (KeyValuePair<string, int> pair in _skillRanks)
            {
                if (!string.IsNullOrWhiteSpace(pair.Key) && pair.Value > 0)
                {
                    list.Add(new SkillRankSaveData(pair.Key, pair.Value));
                }
            }

            list.Sort((a, b) => string.Compare(a.SkillId, b.SkillId, StringComparison.Ordinal));
            return list;
        }

        public bool TryRemoveFromStash(string itemId, int quantity)
        {
            return TryRemoveFromStash(itemId, quantity, out _);
        }

        public bool TryRemoveFromStash(string itemId, int quantity, out WeaponAttachmentFlags removedBoundAttachments)
        {
            removedBoundAttachments = WeaponAttachmentFlags.None;
            ReconcileStashGridWithLegacyContainer();
            if (!Stash.TryRemove(itemId, quantity))
            {
                return false;
            }

            StashGrid.RemoveUpToByItemId(itemId, quantity, out removedBoundAttachments);
            return true;
        }

        public int RemoveUpToFromStash(string itemId, int maxQuantity)
        {
            ReconcileStashGridWithLegacyContainer();
            int removed = Stash.RemoveUpTo(itemId, maxQuantity);
            if (removed > 0)
            {
                StashGrid.RemoveUpToByItemId(itemId, removed);
            }

            return removed;
        }

        public void ReconcileStashGridWithLegacyContainer()
        {
            if (Stash.IsEmpty && !StashGrid.IsEmpty)
            {
                StashGrid.Clear();
                return;
            }

            List<ItemStack> expected = Stash.ToSortedList();
            List<ItemStack> actual = StashGrid.ToSortedAggregatedStacks();
            bool differs = expected.Count != actual.Count;
            if (!differs)
            {
                for (int i = 0; i < expected.Count; i++)
                {
                    if (!expected[i].Equals(actual[i]))
                    {
                        differs = true;
                        break;
                    }
                }
            }

            if (!differs)
            {
                return;
            }

            // Reconcile incrementally first so manual 2D placements survive overflow or minor additions.
            var expectedById = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < expected.Count; i++)
            {
                expectedById[expected[i].ItemId] = expected[i].Quantity;
            }

            // 1) Trim items in StashGrid that exceed or no longer exist in legacy Stash.
            for (int i = 0; i < actual.Count; i++)
            {
                int targetQty = expectedById.TryGetValue(actual[i].ItemId, out int q) ? q : 0;
                if (actual[i].Quantity > targetQty)
                {
                    StashGrid.RemoveUpToByItemId(actual[i].ItemId, actual[i].Quantity - targetQty);
                }
            }

            // 2) Add missing quantities incrementally without wiping existing player placements.
            for (int i = 0; i < expected.Count; i++)
            {
                int currentQty = StashGrid.GetCount(expected[i].ItemId);
                int missing = expected[i].Quantity - currentQty;
                if (missing > 0)
                {
                    StashGrid.TryAutoAdd(expected[i].ItemId, missing, _config);
                }
            }
        }

        public void AddXp(int amount)
        {
            if (amount > 0)
            {
                Xp += amount;
            }
        }

        public void AddCredits(int amount)
        {
            if (amount > 0)
            {
                Credits += amount;
            }
        }

        public bool TrySpendCredits(int amount)
        {
            if (amount < 0)
            {
                return false;
            }

            if (Credits < amount)
            {
                return false;
            }

            Credits -= amount;
            return true;
        }

        public void SetInfectedInHub(bool infected)
        {
            IsInfectedInHub = infected;
        }

        public void RecordRaidResult(bool survived)
        {
            RaidsCompleted++;
            if (survived)
            {
                RaidsExtracted++;
            }
            else
            {
                RaidsDied++;
            }
        }

        public void RestoreFromSave(
            int credits,
            int xp,
            int raidsCompleted,
            int raidsExtracted,
            int raidsDied,
            bool isInfectedInHub,
            int secureContainerCapacity,
            IReadOnlyList<ItemStack> stash,
            IReadOnlyList<GridPlacementSaveData> stashGridPlacements = null,
            int? backpackGridWidth = null,
            int? backpackGridHeight = null,
            int? secureGridWidth = null,
            int? secureGridHeight = null,
            int? stashGridWidth = null,
            int? stashGridHeight = null)
        {
            Credits = Math.Max(0, credits);
            Xp = Math.Max(0, xp);
            RaidsCompleted = Math.Max(0, raidsCompleted);
            RaidsExtracted = Math.Max(0, raidsExtracted);
            RaidsDied = Math.Max(0, raidsDied);
            IsInfectedInHub = isInfectedInHub;
            SecureContainerCapacity = Math.Max(1, secureContainerCapacity);

            BackpackGridWidth = backpackGridWidth.HasValue && backpackGridWidth.Value >= 2
                ? backpackGridWidth.Value
                : _config.BackpackGridWidth;
            BackpackGridHeight = backpackGridHeight.HasValue && backpackGridHeight.Value >= 2
                ? backpackGridHeight.Value
                : _config.BackpackGridHeight;
            SecureGridWidth = secureGridWidth.HasValue && secureGridWidth.Value >= 1
                ? secureGridWidth.Value
                : _config.SecureGridWidth;
            SecureGridHeight = secureGridHeight.HasValue && secureGridHeight.Value >= 1
                ? secureGridHeight.Value
                : _config.SecureGridHeight;

            int targetStashW = stashGridWidth.HasValue && stashGridWidth.Value >= 4
                ? stashGridWidth.Value
                : _config.StashGridWidth;
            int targetStashH = stashGridHeight.HasValue && stashGridHeight.Value >= 4
                ? stashGridHeight.Value
                : _config.StashGridHeight;

            if (StashGrid.Width != targetStashW || StashGrid.Height != targetStashH)
            {
                StashGrid = new InventoryGrid(targetStashW, targetStashH);
            }

            LoadoutBackpackGrid = InventoryGrid.CreateUnlimitedList();
            LoadoutSecureGrid = InventoryGrid.CreateFixedEntryList(Math.Max(1, SecureContainerCapacity));

            Stash.Clear();
            if (stash != null)
            {
                for (int i = 0; i < stash.Count; i++)
                {
                    ItemStack stack = stash[i];
                    if (!string.IsNullOrWhiteSpace(stack.ItemId) && stack.Quantity > 0)
                    {
                        Stash.TryAdd(stack.ItemId, stack.Quantity);
                    }
                }
            }

            StashGrid.ImportPlacements(stashGridPlacements, Stash.ToSortedList(), _config);

            // If saved placements existed and held items, ensure legacy Stash container matches them cleanly
            if (stashGridPlacements != null && stashGridPlacements.Count > 0 && Stash.IsEmpty && !StashGrid.IsEmpty)
            {
                List<ItemStack> fromGrid = StashGrid.ToSortedAggregatedStacks();
                for (int i = 0; i < fromGrid.Count; i++)
                {
                    Stash.TryAdd(fromGrid[i].ItemId, fromGrid[i].Quantity);
                }
            }

            SelectedMeleeWeaponId = _config.MeleeWeaponId;
            SelectedFirearmWeaponId = _config.FirearmWeaponId;
            SelectedAmmoItemId = _config.AmmoItemId;
            EquippedFirearmAttachments = WeaponAttachmentFlags.None;
        }

        public void RestoreFromSave(ProfileSaveRecord record)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            int migratedSecureCapacity = record.SchemaVersion < 8 && record.SecureContainerCapacity < 3
                ? Math.Max(3, _config.SecureContainerCapacity)
                : Math.Max(1, record.SecureContainerCapacity);

            RestoreFromSave(
                record.Credits,
                record.Xp,
                record.RaidsCompleted,
                record.RaidsExtracted,
                record.RaidsDied,
                record.IsInfectedInHub,
                migratedSecureCapacity,
                record.Stash,
                record.StashGridPlacements,
                record.BackpackGridWidth,
                record.BackpackGridHeight,
                record.SecureGridWidth,
                record.SecureGridHeight,
                record.StashGridWidth,
                record.StashGridHeight);

            VehicleUnlocked = record.VehicleUnlocked;
            BunkerWorkbenchLevel = Math.Clamp(record.BunkerWorkbenchLevel, 1, 3);
            BunkerMedbayLevel = Math.Clamp(record.BunkerMedbayLevel, 1, 3);
            BunkerGarageLevel = Math.Clamp(record.BunkerGarageLevel, 0, 3);
            CrewCount = Math.Max(1, record.CrewCount);

            _traderProgress.Clear();
            if (record.TraderReputation != null)
            {
                bool migrateLegacyRep = record.SchemaVersion < 7;
                TraderCatalogConfig traderDefaults = migrateLegacyRep ? TraderCatalogConfig.Default() : null;
                for (int i = 0; i < record.TraderReputation.Count; i++)
                {
                    TraderProgressSaveData entry = record.TraderReputation[i];
                    if (string.IsNullOrWhiteSpace(entry.TraderId))
                    {
                        continue;
                    }

                    string traderId = entry.TraderId.Trim();
                    int floor = Math.Clamp(entry.LegacyReputationFloor, 0, 3);
                    if (migrateLegacyRep && traderDefaults != null)
                    {
                        TraderDefinition def = traderDefaults.FindById(traderId);
                        if (def != null)
                        {
                            if (entry.TradeVolumeCredits >= def.RepLevel3VolumeCredits && floor < 3) floor = 3;
                            else if (entry.TradeVolumeCredits >= def.RepLevel2VolumeCredits && floor < 2) floor = 2;
                        }
                    }

                    if (entry.TradeVolumeCredits > 0 || entry.ReputationPoints > 0 || entry.CompletedContractsCount > 0 || floor > 0)
                    {
                        _traderProgress[traderId] = new TraderProgressSaveData(
                            traderId,
                            entry.TradeVolumeCredits,
                            entry.ReputationPoints,
                            entry.CompletedContractsCount,
                            floor);
                    }
                }
            }

            _activeContracts.Clear();
            if (record.ActiveContracts != null)
            {
                for (int i = 0; i < record.ActiveContracts.Count; i++)
                {
                    ActiveContractState ac = record.ActiveContracts[i];
                    if (ac != null && !string.IsNullOrWhiteSpace(ac.ContractId))
                    {
                        _activeContracts.Add(ac.Clone());
                    }
                }
            }

            _completedStoryContractIds.Clear();
            if (record.CompletedStoryContractIds != null)
            {
                for (int i = 0; i < record.CompletedStoryContractIds.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(record.CompletedStoryContractIds[i]))
                    {
                        _completedStoryContractIds.Add(record.CompletedStoryContractIds[i].Trim());
                    }
                }
            }

            _claimedRepeatableContractIds.Clear();
            if (record.ClaimedRepeatableContractIds != null)
            {
                for (int i = 0; i < record.ClaimedRepeatableContractIds.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(record.ClaimedRepeatableContractIds[i]))
                    {
                        _claimedRepeatableContractIds.Add(record.ClaimedRepeatableContractIds[i].Trim());
                    }
                }
            }

            ContractRotationSeed = record.ContractRotationSeed != 0u
                ? record.ContractRotationSeed
                : ContractService.DeriveRotationSeed(record.ProfileId);
            ContractRotationCounter = Math.Max(0, record.ContractRotationCounter);

            _offeredRepeatableContracts.Clear();
            if (record.OfferedRepeatableContracts != null)
            {
                for (int i = 0; i < record.OfferedRepeatableContracts.Count; i++)
                {
                    ContractDefinitionData raw = record.OfferedRepeatableContracts[i];
                    if (raw != null && !string.IsNullOrWhiteSpace(raw.contractId))
                    {
                        _offeredRepeatableContracts.Add(ContractDefinition.CloneData(raw));
                    }
                }
            }

            _recruitedCrewRoles.Clear();
            if (record.RecruitedCrewRoles != null)
            {
                for (int i = 0; i < record.RecruitedCrewRoles.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(record.RecruitedCrewRoles[i]))
                    {
                        _recruitedCrewRoles.Add(record.RecruitedCrewRoles[i].Trim());
                    }
                }
            }

            if (_recruitedCrewRoles.Count > 0)
            {
                CrewCount = 1 + _recruitedCrewRoles.Count;
            }

            IsCrewUndersupplied = record.IsCrewUndersupplied && _recruitedCrewRoles.Count > 0;

            _skillRanks.Clear();
            bool needsSkillMigration = record.SkillTreeVersion < ProfileSaveRecord.CurrentSkillTreeVersion;
            bool hadLegacySkills = false;
            if (record.SkillRanks != null)
            {
                for (int i = 0; i < record.SkillRanks.Count; i++)
                {
                    SkillRankSaveData sk = record.SkillRanks[i];
                    if (!string.IsNullOrWhiteSpace(sk.SkillId) && sk.Rank > 0)
                    {
                        hadLegacySkills = true;
                        if (!needsSkillMigration)
                        {
                            _skillRanks[sk.SkillId.Trim()] = sk.Rank;
                        }
                    }
                }
            }

            if (needsSkillMigration)
            {
                SkillTreeVersion = ProfileSaveRecord.CurrentSkillTreeVersion;
                HasPendingSkillTreeMigrationNotice = record.PendingSkillTreeMigrationNotice || hadLegacySkills;
            }
            else
            {
                SkillTreeVersion = record.SkillTreeVersion;
                HasPendingSkillTreeMigrationNotice = record.PendingSkillTreeMigrationNotice;
            }

            if (record.LoadoutBackpackPlacements != null && record.LoadoutBackpackPlacements.Count > 0)
            {
                LoadoutBackpackGrid.ImportPlacements(record.LoadoutBackpackPlacements, null, _config);
            }

            if (record.LoadoutSecurePlacements != null && record.LoadoutSecurePlacements.Count > 0)
            {
                LoadoutSecureGrid.Clear();
                for (int i = 0; i < record.LoadoutSecurePlacements.Count; i++)
                {
                    GridPlacementSaveData entry = record.LoadoutSecurePlacements[i];
                    if (string.IsNullOrWhiteSpace(entry.ItemId) || entry.Quantity <= 0)
                    {
                        continue;
                    }

                    string itemId = entry.ItemId.Trim();
                    bool isRaidOnly = _config.TryGetItem(itemId, out ItemDefinition entryDef) && entryDef.IsRaidOnlyItem;
                    int maxStack = entryDef != null ? Math.Max(1, entryDef.MaxStack) : 1;
                    int remaining = entry.Quantity;
                    while (remaining > 0)
                    {
                        int chunk = Math.Min(maxStack, remaining);
                        if (!isRaidOnly &&
                            LoadoutSecureGrid.TryPlaceNew(itemId, chunk, 0, 0, false, _config, out _, entry.Attachments))
                        {
                            remaining -= chunk;
                            continue;
                        }

                        LoadoutBackpackGrid.TryAutoAdd(itemId, chunk, _config, entry.Attachments);
                        remaining -= chunk;
                    }
                }
            }

            SetSelectedMeleeWeapon(record.LastLoadout.MeleeWeaponId);
            SetSelectedFirearmWeapon(record.LastLoadout.FirearmWeaponId, record.LastLoadout.AmmoItemId);
            // Issue #18 / #60: Migrate legacy saves where mods were stored only on LastLoadout.FirearmAttachments
            // ONLY when no placement in StashGridPlacements carries per-weapon attachments and the save is pre-v5
            // or has no StashGridPlacements. Modern v5 saves store mods exclusively on StashGridPlacements,
            // preventing stale LastLoadout.FirearmAttachments from resurrecting lost mods onto backup weapons.
            bool anyStashWeaponHasBoundMods = false;
            if (record.StashGridPlacements != null)
            {
                for (int i = 0; i < record.StashGridPlacements.Count; i++)
                {
                    if (record.StashGridPlacements[i].Attachments != WeaponAttachmentFlags.None)
                    {
                        anyStashWeaponHasBoundMods = true;
                        break;
                    }
                }
            }

            bool allowLegacyLoadoutModMigration =
                !anyStashWeaponHasBoundMods &&
                (record.SchemaVersion < 5 || record.StashGridPlacements == null || record.StashGridPlacements.Count == 0);

            if (allowLegacyLoadoutModMigration &&
                EquippedFirearmAttachments == WeaponAttachmentFlags.None &&
                record.LastLoadout.FirearmAttachments != WeaponAttachmentFlags.None &&
                !string.IsNullOrWhiteSpace(SelectedFirearmWeaponId))
            {
                SetEquippedFirearmAttachments(record.LastLoadout.FirearmAttachments);
            }
            ReconcileEquippedWeaponsWithStash();
        }
    }
}
