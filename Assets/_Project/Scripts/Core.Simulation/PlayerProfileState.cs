using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSE.Core.Simulation
{
    public readonly struct WeaponReconcileResult
    {
        public bool MeleeCleared { get; }
        public bool FirearmCleared { get; }
        public bool Slot1Cleared { get; }
        public bool Slot2Cleared { get; }
        public int ReturnedModsCount { get; }
        public bool AnyCleared => MeleeCleared || FirearmCleared || Slot1Cleared || Slot2Cleared;

        public WeaponReconcileResult(bool meleeCleared, bool firearmCleared, int returnedModsCount, bool slot1Cleared = false, bool slot2Cleared = false)
        {
            MeleeCleared = meleeCleared;
            FirearmCleared = firearmCleared;
            Slot1Cleared = slot1Cleared;
            Slot2Cleared = slot2Cleared;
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
        // Issue #199: General dual weapon slots (Slot 1 & Slot 2). Legacy Melee/Firearm properties stay synced for compatibility.
        public string SelectedSlot1WeaponId { get; private set; }
        public string SelectedSlot2WeaponId { get; private set; }
        public string SelectedSlot1AmmoItemId { get; private set; }
        public string SelectedSlot2AmmoItemId { get; private set; }
        public WeaponAttachmentFlags EquippedSlot1Attachments { get; private set; }
        public WeaponAttachmentFlags EquippedSlot2Attachments { get; private set; }
        private string _selectedSlot1InstanceId = string.Empty;
        private string _selectedSlot2InstanceId = string.Empty;
        public string SelectedSlot1InstanceId => _selectedSlot1InstanceId;
        public string SelectedSlot2InstanceId => _selectedSlot2InstanceId;

        public string SelectedMeleeWeaponId
        {
            get
            {
                if (IsMeleeWeaponId(SelectedSlot1WeaponId)) return SelectedSlot1WeaponId;
                if (IsMeleeWeaponId(SelectedSlot2WeaponId)) return SelectedSlot2WeaponId;
                return string.Empty;
            }
        }

        public string SelectedFirearmWeaponId
        {
            get
            {
                if (IsFirearmWeaponId(SelectedSlot2WeaponId)) return SelectedSlot2WeaponId;
                if (IsFirearmWeaponId(SelectedSlot1WeaponId)) return SelectedSlot1WeaponId;
                return string.Empty;
            }
        }

        public string SelectedAmmoItemId
        {
            get
            {
                if (IsFirearmWeaponId(SelectedSlot2WeaponId)) return !string.IsNullOrWhiteSpace(SelectedSlot2AmmoItemId) ? SelectedSlot2AmmoItemId : _config.AmmoItemId;
                if (IsFirearmWeaponId(SelectedSlot1WeaponId)) return !string.IsNullOrWhiteSpace(SelectedSlot1AmmoItemId) ? SelectedSlot1AmmoItemId : _config.AmmoItemId;
                return _config.AmmoItemId;
            }
        }

        public WeaponAttachmentFlags EquippedFirearmAttachments
        {
            get
            {
                if (IsFirearmWeaponId(SelectedSlot2WeaponId)) return EquippedSlot2Attachments;
                if (IsFirearmWeaponId(SelectedSlot1WeaponId)) return EquippedSlot1Attachments;
                return WeaponAttachmentFlags.None;
            }
        }

        public bool HasAnyMeleeEquipped => IsMeleeWeaponId(SelectedSlot1WeaponId) || IsMeleeWeaponId(SelectedSlot2WeaponId);
        public bool HasUnarmedFistsFallback => !HasAnyMeleeEquipped;

        private bool IsMeleeWeaponId(string weaponId)
        {
            if (string.IsNullOrWhiteSpace(weaponId)) return false;
            if (_config.TryGetItem(weaponId, out ItemDefinition def)) return def.Category == ItemCategory.MeleeWeapon;
            return WeaponCatalogConfig.Default().TryGetWeapon(weaponId, out WeaponDefinition w) && w.Slot == ActiveWeaponSlot.Melee;
        }

        private bool IsFirearmWeaponId(string weaponId)
        {
            if (string.IsNullOrWhiteSpace(weaponId)) return false;
            if (_config.TryGetItem(weaponId, out ItemDefinition def)) return def.Category == ItemCategory.Firearm;
            return WeaponCatalogConfig.Default().TryGetWeapon(weaponId, out WeaponDefinition w) && w.Slot == ActiveWeaponSlot.Firearm;
        }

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
            StashGrid = InventoryGrid.CreateUnlimitedList();
            LoadoutBackpackGrid = InventoryGrid.CreateUnlimitedList();
            LoadoutSecureGrid = InventoryGrid.CreateFixedEntryList(Math.Max(1, SecureContainerCapacity));
            SelectedSlot1WeaponId = config.MeleeWeaponId ?? string.Empty;
            SelectedSlot2WeaponId = config.FirearmWeaponId ?? string.Empty;
            SelectedSlot1AmmoItemId = string.Empty;
            SelectedSlot2AmmoItemId = config.AmmoItemId ?? "ammo_9mm";
            EquippedSlot1Attachments = WeaponAttachmentFlags.None;
            EquippedSlot2Attachments = WeaponAttachmentFlags.None;

            for (int i = 0; i < config.StartingStash.Count; i++)
            {
                ItemStack stack = config.StartingStash[i];
                AddToStash(stack.ItemId, stack.Quantity);
            }

            SyncWeaponSlotInstanceIds();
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

        public string GetSelectedWeaponIdInSlot(int slotIndex)
        {
            return slotIndex == 0 ? (SelectedSlot1WeaponId ?? string.Empty) : (slotIndex == 1 ? (SelectedSlot2WeaponId ?? string.Empty) : string.Empty);
        }

        public string GetSelectedAmmoItemIdInSlot(int slotIndex)
        {
            return slotIndex == 0 ? (SelectedSlot1AmmoItemId ?? string.Empty) : (slotIndex == 1 ? (SelectedSlot2AmmoItemId ?? string.Empty) : string.Empty);
        }

        public WeaponAttachmentFlags GetEquippedAttachmentsInSlot(int slotIndex)
        {
            return slotIndex == 0 ? EquippedSlot1Attachments : (slotIndex == 1 ? EquippedSlot2Attachments : WeaponAttachmentFlags.None);
        }

        public string GetSelectedInstanceIdInSlot(int slotIndex)
        {
            return slotIndex == 0 ? (_selectedSlot1InstanceId ?? string.Empty) : (slotIndex == 1 ? (_selectedSlot2InstanceId ?? string.Empty) : string.Empty);
        }

        public int GetEquippedSlotIndexForStashInstance(string stashInstanceId)
        {
            if (string.IsNullOrWhiteSpace(stashInstanceId))
            {
                return -1;
            }

            string trimmed = stashInstanceId.Trim();
            if (!string.IsNullOrEmpty(_selectedSlot1InstanceId) &&
                string.Equals(_selectedSlot1InstanceId, trimmed, StringComparison.Ordinal))
            {
                return 0;
            }

            if (!string.IsNullOrEmpty(_selectedSlot2InstanceId) &&
                string.Equals(_selectedSlot2InstanceId, trimmed, StringComparison.Ordinal))
            {
                return 1;
            }

            return -1;
        }

        public void SyncEquippedAttachmentsForStashInstance(string stashInstanceId, WeaponAttachmentFlags attachments)
        {
            if (string.IsNullOrWhiteSpace(stashInstanceId))
            {
                return;
            }

            string trimmed = stashInstanceId.Trim();
            if (!string.IsNullOrEmpty(_selectedSlot1InstanceId) &&
                string.Equals(_selectedSlot1InstanceId, trimmed, StringComparison.Ordinal))
            {
                EquippedSlot1Attachments = IsFirearmWeaponId(SelectedSlot1WeaponId)
                    ? attachments
                    : WeaponAttachmentFlags.None;
            }

            if (!string.IsNullOrEmpty(_selectedSlot2InstanceId) &&
                string.Equals(_selectedSlot2InstanceId, trimmed, StringComparison.Ordinal))
            {
                EquippedSlot2Attachments = IsFirearmWeaponId(SelectedSlot2WeaponId)
                    ? attachments
                    : WeaponAttachmentFlags.None;
            }
        }

        public bool TryRemoveStashInstance(string stashInstanceId, int quantity, out GridItemPlacement removed)
        {
            removed = null;
            if (string.IsNullOrWhiteSpace(stashInstanceId) || quantity <= 0)
            {
                return false;
            }

            ReconcileStashGridWithLegacyContainer();
            GridItemPlacement target = StashGrid.FindByInstanceId(stashInstanceId);
            if (target == null || target.Quantity < quantity || Stash.GetCount(target.ItemId) < quantity)
            {
                return false;
            }

            if (!StashGrid.TryRemoveInstance(target.InstanceId, quantity, out removed))
            {
                return false;
            }

            if (!Stash.TryRemove(removed.ItemId, quantity))
            {
                if (!StashGrid.TryPlaceNew(
                        removed.ItemId,
                        removed.Quantity,
                        removed.X,
                        removed.Y,
                        removed.IsRotated,
                        _config,
                        out _,
                        removed.Attachments))
                {
                    StashGrid.TryAutoAdd(removed.ItemId, removed.Quantity, _config, removed.Attachments);
                }

                removed = null;
                return false;
            }

            return true;
        }

        public bool TrySelectWeaponInstanceInSlot(
            int slotIndex,
            string stashInstanceId,
            out string messageDe)
        {
            return TrySelectWeaponInstanceInSlot(slotIndex, stashInstanceId, null, out messageDe);
        }

        public bool TrySelectWeaponInstanceInSlot(
            int slotIndex,
            string stashInstanceId,
            WeaponCatalogConfig weaponCatalog,
            out string messageDe)
        {
            if (slotIndex != 0 && slotIndex != 1)
            {
                messageDe = "Ungültiger Waffenslot.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(stashInstanceId))
            {
                messageDe = "Ungültige Waffen-Instanz.";
                return false;
            }

            ReconcileStashGridWithLegacyContainer();
            GridItemPlacement placement = StashGrid.FindByInstanceId(stashInstanceId.Trim());
            if (placement == null || placement.Quantity <= 0)
            {
                messageDe = "Waffen-Instanz nicht im Lager gefunden.";
                return false;
            }

            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            if (!catalog.TryGetWeapon(placement.ItemId, out WeaponDefinition weaponDef))
            {
                messageDe = "Ausgewählter Gegenstand ist keine ausrüstbare Waffe.";
                return false;
            }

            bool isFirearm = weaponDef.Slot == ActiveWeaponSlot.Firearm;
            string resolvedAmmo = ResolveAmmoForWeapon(isFirearm, weaponDef);
            WeaponAttachmentFlags sanitizedMods = isFirearm
                ? catalog.SanitizeAttachmentsForWeapon(weaponDef.WeaponId, placement.Attachments)
                : WeaponAttachmentFlags.None;

            string currentSlotInst = GetSelectedInstanceIdInSlot(slotIndex);
            if (!string.IsNullOrEmpty(currentSlotInst) &&
                string.Equals(currentSlotInst, placement.InstanceId, StringComparison.Ordinal))
            {
                AssignWeaponSlotState(slotIndex, weaponDef.WeaponId, resolvedAmmo, placement.InstanceId, sanitizedMods);
                messageDe = string.Format(
                    CultureInfo.InvariantCulture,
                    "Slot {0}: {1} ist bereits ausgerüstet.",
                    slotIndex + 1,
                    weaponDef.DisplayName);
                return true;
            }

            int otherSlot = slotIndex == 0 ? 1 : 0;
            string otherSlotInst = GetSelectedInstanceIdInSlot(otherSlot);
            if (!string.IsNullOrEmpty(otherSlotInst) &&
                string.Equals(otherSlotInst, placement.InstanceId, StringComparison.Ordinal))
            {
                string prevWeaponId = GetSelectedWeaponIdInSlot(slotIndex);
                string prevAmmo = GetSelectedAmmoItemIdInSlot(slotIndex);
                string prevInstId = currentSlotInst;
                WeaponAttachmentFlags prevAtt = GetEquippedAttachmentsInSlot(slotIndex);

                AssignWeaponSlotState(slotIndex, weaponDef.WeaponId, resolvedAmmo, placement.InstanceId, sanitizedMods);
                if (!string.IsNullOrWhiteSpace(prevWeaponId))
                {
                    AssignWeaponSlotState(otherSlot, prevWeaponId, prevAmmo, prevInstId, prevAtt);
                    messageDe = string.Format(
                        CultureInfo.InvariantCulture,
                        "Slot {0} und Slot {1} getauscht: {2}.",
                        otherSlot + 1,
                        slotIndex + 1,
                        weaponDef.DisplayName);
                }
                else
                {
                    ClearSelectedWeaponInSlot(otherSlot);
                    messageDe = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} in Slot {1} verschoben.",
                        weaponDef.DisplayName,
                        slotIndex + 1);
                }

                return true;
            }

            AssignWeaponSlotState(slotIndex, weaponDef.WeaponId, resolvedAmmo, placement.InstanceId, sanitizedMods);
            messageDe = string.Format(
                CultureInfo.InvariantCulture,
                "Slot {0}: {1} ausgerüstet.",
                slotIndex + 1,
                weaponDef.DisplayName);
            return true;
        }

        public bool TryMoveOrSwapWeaponSlots(
            int sourceSlotIndex,
            int targetSlotIndex,
            out string messageDe,
            bool targetSlotActive = true,
            WeaponCatalogConfig weaponCatalog = null)
        {
            if ((sourceSlotIndex != 0 && sourceSlotIndex != 1) || (targetSlotIndex != 0 && targetSlotIndex != 1))
            {
                messageDe = "Ungültiger Waffenslot.";
                return false;
            }

            if (sourceSlotIndex == targetSlotIndex)
            {
                messageDe = string.Empty;
                return true;
            }

            ReconcileStashGridWithLegacyContainer();
            SyncWeaponSlotInstanceIds();

            string srcWeaponId = GetSelectedWeaponIdInSlot(sourceSlotIndex);
            string srcAmmoId = GetSelectedAmmoItemIdInSlot(sourceSlotIndex);
            string srcInstId = GetSelectedInstanceIdInSlot(sourceSlotIndex);
            WeaponAttachmentFlags srcMods = GetEquippedAttachmentsInSlot(sourceSlotIndex);

            if (string.IsNullOrWhiteSpace(srcWeaponId) || Stash.GetCount(srcWeaponId) <= 0)
            {
                messageDe = "Keine ausgerüstete Waffe im Quell-Slot.";
                return false;
            }

            string dstWeaponId = GetSelectedWeaponIdInSlot(targetSlotIndex);
            string dstAmmoId = GetSelectedAmmoItemIdInSlot(targetSlotIndex);
            string dstInstId = GetSelectedInstanceIdInSlot(targetSlotIndex);
            WeaponAttachmentFlags dstMods = GetEquippedAttachmentsInSlot(targetSlotIndex);

            bool sameWeaponInBoth = !string.IsNullOrWhiteSpace(dstWeaponId) &&
                                    string.Equals(srcWeaponId, dstWeaponId, StringComparison.Ordinal);
            if (sameWeaponInBoth && targetSlotActive && sourceSlotIndex == 1 && Stash.GetCount(srcWeaponId) < 2)
            {
                messageDe = "Keine ausgerüstete Waffe im Quell-Slot.";
                return false;
            }

            bool hasDstWeapon = targetSlotActive &&
                                !string.IsNullOrWhiteSpace(dstWeaponId) &&
                                Stash.GetCount(dstWeaponId) >= (sameWeaponInBoth ? 2 : 1);

            WeaponCatalogConfig catalog = weaponCatalog;
            bool srcIsFirearm = IsFirearmWeaponId(srcWeaponId);
            if (srcIsFirearm)
            {
                if (catalog != null)
                {
                    srcMods = catalog.SanitizeAttachmentsForWeapon(srcWeaponId, srcMods);
                    if (string.IsNullOrWhiteSpace(srcAmmoId) && catalog.TryGetWeapon(srcWeaponId, out WeaponDefinition srcDef))
                    {
                        srcAmmoId = ResolveAmmoForWeapon(isFirearm: true, srcDef);
                    }
                }
            }
            else
            {
                srcAmmoId = string.Empty;
                srcMods = WeaponAttachmentFlags.None;
            }

            string srcName = _config.GetDisplayName(srcWeaponId);

            if (!hasDstWeapon)
            {
                AssignWeaponSlotState(targetSlotIndex, srcWeaponId, srcAmmoId, srcInstId, srcMods);
                ClearSelectedWeaponInSlot(sourceSlotIndex);
                messageDe = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} in Slot {1} verschoben.",
                    srcName,
                    targetSlotIndex + 1);
                return true;
            }

            bool dstIsFirearm = IsFirearmWeaponId(dstWeaponId);
            if (dstIsFirearm)
            {
                if (catalog != null)
                {
                    dstMods = catalog.SanitizeAttachmentsForWeapon(dstWeaponId, dstMods);
                    if (string.IsNullOrWhiteSpace(dstAmmoId) && catalog.TryGetWeapon(dstWeaponId, out WeaponDefinition dstDef))
                    {
                        dstAmmoId = ResolveAmmoForWeapon(isFirearm: true, dstDef);
                    }
                }
            }
            else
            {
                dstAmmoId = string.Empty;
                dstMods = WeaponAttachmentFlags.None;
            }

            AssignWeaponSlotState(targetSlotIndex, srcWeaponId, srcAmmoId, srcInstId, srcMods);
            AssignWeaponSlotState(sourceSlotIndex, dstWeaponId, dstAmmoId, dstInstId, dstMods);

            string dstName = _config.GetDisplayName(dstWeaponId);
            messageDe = string.Equals(srcWeaponId, dstWeaponId, StringComparison.Ordinal)
                ? string.Format(CultureInfo.InvariantCulture, "Waffen-Slots getauscht: {0}.", srcName)
                : string.Format(CultureInfo.InvariantCulture, "Waffen-Slots getauscht: {0} ↔ {1}.", srcName, dstName);
            return true;
        }

        private void AssignWeaponSlotState(
            int slotIndex,
            string weaponId,
            string ammoItemId,
            string instanceId,
            WeaponAttachmentFlags attachments)
        {
            if (slotIndex == 0)
            {
                SelectedSlot1WeaponId = weaponId ?? string.Empty;
                SelectedSlot1AmmoItemId = ammoItemId ?? string.Empty;
                _selectedSlot1InstanceId = instanceId ?? string.Empty;
                EquippedSlot1Attachments = attachments;
            }
            else if (slotIndex == 1)
            {
                SelectedSlot2WeaponId = weaponId ?? string.Empty;
                SelectedSlot2AmmoItemId = ammoItemId ?? string.Empty;
                _selectedSlot2InstanceId = instanceId ?? string.Empty;
                EquippedSlot2Attachments = attachments;
            }
        }

        private string ResolveAmmoForWeapon(bool isFirearm, WeaponDefinition weaponDef)
        {
            if (!isFirearm)
            {
                return string.Empty;
            }

            if (weaponDef != null && !string.IsNullOrWhiteSpace(weaponDef.AmmoItemId))
            {
                return weaponDef.AmmoItemId.Trim();
            }

            return _config.AmmoItemId ?? "ammo_9mm";
        }

        public void SetSelectedWeaponInSlot(int slotIndex, string weaponId, string ammoItemId = null)
        {
            if (slotIndex != 0 && slotIndex != 1)
            {
                return;
            }

            string normalized = string.IsNullOrWhiteSpace(weaponId) ? string.Empty : weaponId.Trim();
            string prevId = slotIndex == 0 ? SelectedSlot1WeaponId : SelectedSlot2WeaponId;
            bool changed = !string.Equals(prevId, normalized, StringComparison.Ordinal);

            string resolvedAmmo = string.Empty;
            bool isFirearm = IsFirearmWeaponId(normalized);
            if (isFirearm)
            {
                if (!string.IsNullOrWhiteSpace(ammoItemId))
                {
                    resolvedAmmo = ammoItemId.Trim();
                }
                else if (WeaponCatalogConfig.Default().TryGetWeapon(normalized, out WeaponDefinition def) &&
                         !string.IsNullOrWhiteSpace(def.AmmoItemId))
                {
                    resolvedAmmo = def.AmmoItemId;
                }
                else
                {
                    resolvedAmmo = _config.AmmoItemId;
                }
            }

            string otherInstId = slotIndex == 0 ? _selectedSlot2InstanceId : _selectedSlot1InstanceId;
            string preferredInst = changed ? string.Empty : (slotIndex == 0 ? _selectedSlot1InstanceId : _selectedSlot2InstanceId);
            string resolvedInstId = string.Empty;
            WeaponAttachmentFlags resolvedMods = WeaponAttachmentFlags.None;

            if (!string.IsNullOrEmpty(normalized))
            {
                GridItemPlacement placement = FindDistinctWeaponPlacement(normalized, preferredInst, otherInstId);
                if (placement != null)
                {
                    resolvedInstId = placement.InstanceId;
                    resolvedMods = isFirearm ? placement.Attachments : WeaponAttachmentFlags.None;
                }
                else if (!changed && isFirearm)
                {
                    resolvedMods = slotIndex == 0 ? EquippedSlot1Attachments : EquippedSlot2Attachments;
                }
            }

            if (slotIndex == 0)
            {
                SelectedSlot1WeaponId = normalized;
                SelectedSlot1AmmoItemId = resolvedAmmo;
                _selectedSlot1InstanceId = resolvedInstId;
                EquippedSlot1Attachments = resolvedMods;
            }
            else
            {
                SelectedSlot2WeaponId = normalized;
                SelectedSlot2AmmoItemId = resolvedAmmo;
                _selectedSlot2InstanceId = resolvedInstId;
                EquippedSlot2Attachments = resolvedMods;
            }
        }

        public void ClearSelectedWeaponInSlot(int slotIndex)
        {
            if (slotIndex == 0)
            {
                SelectedSlot1WeaponId = string.Empty;
                SelectedSlot1AmmoItemId = string.Empty;
                _selectedSlot1InstanceId = string.Empty;
                EquippedSlot1Attachments = WeaponAttachmentFlags.None;
            }
            else if (slotIndex == 1)
            {
                SelectedSlot2WeaponId = string.Empty;
                SelectedSlot2AmmoItemId = string.Empty;
                _selectedSlot2InstanceId = string.Empty;
                EquippedSlot2Attachments = WeaponAttachmentFlags.None;
            }
        }

        public void SetEquippedAttachmentsInSlot(int slotIndex, WeaponAttachmentFlags attachments)
        {
            if (slotIndex != 0 && slotIndex != 1)
            {
                return;
            }

            string weaponId = GetSelectedWeaponIdInSlot(slotIndex);
            bool isFirearm = IsFirearmWeaponId(weaponId);
            WeaponAttachmentFlags effective = isFirearm ? attachments : WeaponAttachmentFlags.None;
            string currentInst = slotIndex == 0 ? _selectedSlot1InstanceId : _selectedSlot2InstanceId;
            string otherInst = slotIndex == 0 ? _selectedSlot2InstanceId : _selectedSlot1InstanceId;

            if (slotIndex == 0) EquippedSlot1Attachments = effective;
            else EquippedSlot2Attachments = effective;

            if (isFirearm && !string.IsNullOrWhiteSpace(weaponId))
            {
                GridItemPlacement placement = FindDistinctWeaponPlacement(weaponId, currentInst, otherInst);
                if (placement != null)
                {
                    if (slotIndex == 0) _selectedSlot1InstanceId = placement.InstanceId;
                    else _selectedSlot2InstanceId = placement.InstanceId;
                    placement.Attachments = effective;
                }
            }
        }

        public bool TryTakeWeaponFromStashForRaidSlot(int slotIndex, string weaponId, out WeaponAttachmentFlags boundAttachments)
        {
            boundAttachments = WeaponAttachmentFlags.None;
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                return false;
            }

            string normalized = weaponId.Trim();
            ReconcileStashGridWithLegacyContainer();
            if (Stash.GetCount(normalized) <= 0)
            {
                return false;
            }

            bool isFirearm = IsFirearmWeaponId(normalized);
            string preferredInst = (slotIndex == 0 && string.Equals(normalized, SelectedSlot1WeaponId, StringComparison.Ordinal))
                ? _selectedSlot1InstanceId
                : ((slotIndex == 1 && string.Equals(normalized, SelectedSlot2WeaponId, StringComparison.Ordinal))
                    ? _selectedSlot2InstanceId
                    : null);
            string otherInst = slotIndex == 0 ? _selectedSlot2InstanceId : (slotIndex == 1 ? _selectedSlot1InstanceId : null);

            GridItemPlacement target = FindDistinctWeaponPlacement(normalized, preferredInst, otherInst);
            if (target != null && StashGrid.TryRemoveInstance(target.InstanceId, 1, out GridItemPlacement removed))
            {
                Stash.TryRemove(normalized, 1);
                boundAttachments = isFirearm ? removed.Attachments : WeaponAttachmentFlags.None;
                if (slotIndex == 0 && string.Equals(normalized, SelectedSlot1WeaponId, StringComparison.Ordinal))
                {
                    _selectedSlot1InstanceId = string.Empty;
                    EquippedSlot1Attachments = WeaponAttachmentFlags.None;
                }
                else if (slotIndex == 1 && string.Equals(normalized, SelectedSlot2WeaponId, StringComparison.Ordinal))
                {
                    _selectedSlot2InstanceId = string.Empty;
                    EquippedSlot2Attachments = WeaponAttachmentFlags.None;
                }

                return true;
            }

            if (!TryRemoveFromStash(normalized, 1))
            {
                return false;
            }

            if (isFirearm)
            {
                if (slotIndex == 0 && string.Equals(normalized, SelectedSlot1WeaponId, StringComparison.Ordinal))
                {
                    boundAttachments = EquippedSlot1Attachments;
                    _selectedSlot1InstanceId = string.Empty;
                    EquippedSlot1Attachments = WeaponAttachmentFlags.None;
                }
                else if (slotIndex == 1 && string.Equals(normalized, SelectedSlot2WeaponId, StringComparison.Ordinal))
                {
                    boundAttachments = EquippedSlot2Attachments;
                    _selectedSlot2InstanceId = string.Empty;
                    EquippedSlot2Attachments = WeaponAttachmentFlags.None;
                }
            }

            return true;
        }

        public string AddWeaponToStashAndSelectSlot(int slotIndex, string weaponId, WeaponAttachmentFlags attachments, string ammoItemId = null)
        {
            if ((slotIndex != 0 && slotIndex != 1) || string.IsNullOrWhiteSpace(weaponId))
            {
                return string.Empty;
            }

            string normalized = weaponId.Trim();
            bool isFirearm = IsFirearmWeaponId(normalized);
            WeaponAttachmentFlags storedAtt = isFirearm ? attachments : WeaponAttachmentFlags.None;
            var existingIds = new HashSet<string>(StashGrid.Placements.Count, StringComparer.Ordinal);
            for (int i = 0; i < StashGrid.Placements.Count; i++)
            {
                existingIds.Add(StashGrid.Placements[i].InstanceId);
            }

            AddToStash(normalized, 1, storedAtt);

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

            string resolvedAmmo = string.Empty;
            if (isFirearm)
            {
                if (!string.IsNullOrWhiteSpace(ammoItemId))
                {
                    resolvedAmmo = ammoItemId.Trim();
                }
                else if (WeaponCatalogConfig.Default().TryGetWeapon(normalized, out WeaponDefinition def) &&
                         !string.IsNullOrWhiteSpace(def.AmmoItemId))
                {
                    resolvedAmmo = def.AmmoItemId;
                }
                else
                {
                    resolvedAmmo = _config.AmmoItemId;
                }
            }

            if (slotIndex == 0)
            {
                SelectedSlot1WeaponId = normalized;
                SelectedSlot1AmmoItemId = resolvedAmmo;
                _selectedSlot1InstanceId = addedPlacement != null ? addedPlacement.InstanceId : string.Empty;
                EquippedSlot1Attachments = addedPlacement != null ? addedPlacement.Attachments : storedAtt;
            }
            else
            {
                SelectedSlot2WeaponId = normalized;
                SelectedSlot2AmmoItemId = resolvedAmmo;
                _selectedSlot2InstanceId = addedPlacement != null ? addedPlacement.InstanceId : string.Empty;
                EquippedSlot2Attachments = addedPlacement != null ? addedPlacement.Attachments : storedAtt;
            }

            return addedPlacement != null ? addedPlacement.InstanceId : string.Empty;
        }

        private int ResolveLegacyMeleeSlotIndex()
        {
            if (IsMeleeWeaponId(SelectedSlot1WeaponId)) return 0;
            if (IsMeleeWeaponId(SelectedSlot2WeaponId)) return 1;
            return 0;
        }

        private int ResolveLegacyFirearmSlotIndex()
        {
            if (IsFirearmWeaponId(SelectedSlot2WeaponId)) return 1;
            if (IsFirearmWeaponId(SelectedSlot1WeaponId)) return 0;
            return 1;
        }

        private GridItemPlacement FindDistinctWeaponPlacement(string weaponId, string preferredInstanceId, string excludeInstanceId)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                return null;
            }

            string normalized = weaponId.Trim();
            if (!string.IsNullOrWhiteSpace(preferredInstanceId) &&
                !string.Equals(preferredInstanceId, excludeInstanceId, StringComparison.Ordinal))
            {
                GridItemPlacement exact = StashGrid.FindByInstanceId(preferredInstanceId);
                if (exact != null && string.Equals(exact.ItemId, normalized, StringComparison.Ordinal))
                {
                    return exact;
                }
            }

            GridItemPlacement firstMatch = null;
            for (int i = 0; i < StashGrid.Placements.Count; i++)
            {
                GridItemPlacement p = StashGrid.Placements[i];
                if (!string.Equals(p.ItemId, normalized, StringComparison.Ordinal))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(excludeInstanceId) &&
                    string.Equals(p.InstanceId, excludeInstanceId, StringComparison.Ordinal))
                {
                    continue;
                }

                if (firstMatch == null)
                {
                    firstMatch = p;
                }

                if (p.Attachments != WeaponAttachmentFlags.None)
                {
                    return p;
                }
            }

            return firstMatch;
        }

        private GridItemPlacement FindExactWeaponPlacement(string weaponId, string instanceId)
        {
            if (string.IsNullOrWhiteSpace(weaponId) || string.IsNullOrWhiteSpace(instanceId))
            {
                return null;
            }

            GridItemPlacement exact = StashGrid.FindByInstanceId(instanceId);
            return exact != null && string.Equals(exact.ItemId, weaponId.Trim(), StringComparison.Ordinal)
                ? exact
                : null;
        }

        private GridItemPlacement FindWeaponPlacementMatchingAttachments(
            string weaponId,
            WeaponAttachmentFlags expectedAttachments,
            string excludeInstanceId,
            bool matchNoneLiterally)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                return null;
            }

            string normalized = weaponId.Trim();
            if (expectedAttachments != WeaponAttachmentFlags.None || matchNoneLiterally)
            {
                for (int i = 0; i < StashGrid.Placements.Count; i++)
                {
                    GridItemPlacement p = StashGrid.Placements[i];
                    if (!string.Equals(p.ItemId, normalized, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (!string.IsNullOrEmpty(excludeInstanceId) &&
                        string.Equals(p.InstanceId, excludeInstanceId, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (p.Attachments == expectedAttachments)
                    {
                        return p;
                    }
                }
            }

            return FindDistinctWeaponPlacement(normalized, string.Empty, excludeInstanceId);
        }

        private void SyncWeaponSlotInstanceIds()
        {
            GridItemPlacement p1Exact = FindExactWeaponPlacement(SelectedSlot1WeaponId, _selectedSlot1InstanceId);
            GridItemPlacement p2Exact = FindExactWeaponPlacement(SelectedSlot2WeaponId, _selectedSlot2InstanceId);
            if (p1Exact != null && p2Exact != null &&
                string.Equals(p1Exact.InstanceId, p2Exact.InstanceId, StringComparison.Ordinal))
            {
                p2Exact = null;
            }

            GridItemPlacement p1 = p1Exact;
            if (!string.IsNullOrWhiteSpace(SelectedSlot1WeaponId))
            {
                if (p1 == null)
                {
                    p1 = FindDistinctWeaponPlacement(
                        SelectedSlot1WeaponId,
                        _selectedSlot1InstanceId,
                        p2Exact != null ? p2Exact.InstanceId : null);
                }

                _selectedSlot1InstanceId = p1 != null ? p1.InstanceId : string.Empty;
                EquippedSlot1Attachments = (p1 != null && IsFirearmWeaponId(SelectedSlot1WeaponId)) ? p1.Attachments : WeaponAttachmentFlags.None;
            }
            else
            {
                _selectedSlot1InstanceId = string.Empty;
                EquippedSlot1Attachments = WeaponAttachmentFlags.None;
            }

            GridItemPlacement p2 = p2Exact;
            if (!string.IsNullOrWhiteSpace(SelectedSlot2WeaponId))
            {
                if (p2 == null)
                {
                    p2 = FindDistinctWeaponPlacement(
                        SelectedSlot2WeaponId,
                        _selectedSlot2InstanceId,
                        _selectedSlot1InstanceId);
                }

                _selectedSlot2InstanceId = p2 != null ? p2.InstanceId : string.Empty;
                EquippedSlot2Attachments = (p2 != null && IsFirearmWeaponId(SelectedSlot2WeaponId)) ? p2.Attachments : WeaponAttachmentFlags.None;
            }
            else
            {
                _selectedSlot2InstanceId = string.Empty;
                EquippedSlot2Attachments = WeaponAttachmentFlags.None;
            }
        }

        public void SetSelectedMeleeWeapon(string weaponId)
        {
            int slot = string.IsNullOrWhiteSpace(weaponId) ? ResolveLegacyMeleeSlotIndex() : (IsMeleeWeaponId(SelectedSlot2WeaponId) && !IsMeleeWeaponId(SelectedSlot1WeaponId) ? 1 : 0);
            SetSelectedWeaponInSlot(slot, weaponId);
        }

        public void ClearSelectedMeleeWeapon()
        {
            if (IsMeleeWeaponId(SelectedSlot1WeaponId)) ClearSelectedWeaponInSlot(0);
            else if (IsMeleeWeaponId(SelectedSlot2WeaponId)) ClearSelectedWeaponInSlot(1);
            else if (!IsFirearmWeaponId(SelectedSlot1WeaponId)) ClearSelectedWeaponInSlot(0);
        }

        public void SetSelectedFirearmWeapon(string weaponId, string ammoItemId = null)
        {
            int slot = string.IsNullOrWhiteSpace(weaponId) ? ResolveLegacyFirearmSlotIndex() : (IsFirearmWeaponId(SelectedSlot1WeaponId) && !IsFirearmWeaponId(SelectedSlot2WeaponId) ? 0 : 1);
            SetSelectedWeaponInSlot(slot, weaponId, ammoItemId);
        }

        public void ClearSelectedFirearmWeapon()
        {
            if (IsFirearmWeaponId(SelectedSlot2WeaponId)) ClearSelectedWeaponInSlot(1);
            else if (IsFirearmWeaponId(SelectedSlot1WeaponId)) ClearSelectedWeaponInSlot(0);
            else if (!IsMeleeWeaponId(SelectedSlot2WeaponId)) ClearSelectedWeaponInSlot(1);
        }

        public void SetEquippedFirearmAttachments(WeaponAttachmentFlags attachments)
        {
            int slot = ResolveLegacyFirearmSlotIndex();
            if (!IsFirearmWeaponId(GetSelectedWeaponIdInSlot(slot)))
            {
                return;
            }

            SetEquippedAttachmentsInSlot(slot, attachments);
        }

        /// <summary>
        /// Issue #18: Takes the selected firearm placement out of Stash into an active raid,
        /// returning the attachments bound to that specific weapon without altering other weapons in Stash.
        /// </summary>
        public bool TryTakeFirearmFromStashForRaid(string firearmWeaponId, out WeaponAttachmentFlags boundAttachments)
        {
            int slot = string.Equals(firearmWeaponId?.Trim(), SelectedSlot1WeaponId, StringComparison.Ordinal) && IsFirearmWeaponId(SelectedSlot1WeaponId)
                ? 0
                : 1;
            return TryTakeWeaponFromStashForRaidSlot(slot, firearmWeaponId, out boundAttachments);
        }

        public WeaponAttachmentFlags GetBoundAttachmentsForWeapon(string firearmWeaponId)
        {
            if (string.IsNullOrWhiteSpace(firearmWeaponId))
            {
                return WeaponAttachmentFlags.None;
            }

            ReconcileStashGridWithLegacyContainer();
            string trimmed = firearmWeaponId.Trim();
            string preferredInst = string.Equals(trimmed, SelectedSlot2WeaponId, StringComparison.Ordinal)
                ? _selectedSlot2InstanceId
                : (string.Equals(trimmed, SelectedSlot1WeaponId, StringComparison.Ordinal) ? _selectedSlot1InstanceId : null);
            GridItemPlacement p = StashGrid.FindWeaponPlacement(trimmed, preferredInst);
            return p != null ? p.Attachments : WeaponAttachmentFlags.None;
        }

        /// <summary>
        /// Issue #60: Adds a returning firearm instance to Stash and selects that exact placement
        /// without overwriting or duplicating attachments on other copies of the same weapon in Stash.
        /// </summary>
        public string AddWeaponToStashAndSelect(string weaponId, WeaponAttachmentFlags attachments, string ammoItemId = null)
        {
            int slot = ResolveLegacyFirearmSlotIndex();
            return AddWeaponToStashAndSelectSlot(slot, weaponId, attachments, ammoItemId);
        }

        public WeaponReconcileResult ReconcileEquippedWeaponsWithStash(WeaponCatalogConfig weaponCatalog = null)
        {
            bool slot1Cleared = false;
            bool slot2Cleared = false;
            bool meleeCleared = false;
            bool firearmCleared = false;
            int returnedMods = 0;

            WeaponCatalogConfig catalog = null;
            bool slot1WasMelee = IsMeleeWeaponId(SelectedSlot1WeaponId);
            bool slot1WasFirearm = IsFirearmWeaponId(SelectedSlot1WeaponId);
            bool slot2WasMelee = IsMeleeWeaponId(SelectedSlot2WeaponId);
            bool slot2WasFirearm = IsFirearmWeaponId(SelectedSlot2WeaponId);

            bool sameWeaponInBothSlots = !string.IsNullOrWhiteSpace(SelectedSlot1WeaponId) &&
                                         string.Equals(SelectedSlot1WeaponId, SelectedSlot2WeaponId, StringComparison.Ordinal);
            bool slot1MissingExact = !string.IsNullOrEmpty(_selectedSlot1InstanceId) &&
                                     FindExactWeaponPlacement(SelectedSlot1WeaponId, _selectedSlot1InstanceId) == null;
            bool slot2StillExact = !string.IsNullOrEmpty(_selectedSlot2InstanceId) &&
                                   FindExactWeaponPlacement(SelectedSlot2WeaponId, _selectedSlot2InstanceId) != null;
            bool bothUnmoddedIdentical = sameWeaponInBothSlots &&
                                         EquippedSlot1Attachments == WeaponAttachmentFlags.None &&
                                         EquippedSlot2Attachments == WeaponAttachmentFlags.None;

            int slot1Available = !string.IsNullOrWhiteSpace(SelectedSlot1WeaponId) ? Stash.GetCount(SelectedSlot1WeaponId) : 0;
            bool shouldClearSlot1 = !string.IsNullOrWhiteSpace(SelectedSlot1WeaponId) &&
                                    (slot1Available <= 0 ||
                                     (sameWeaponInBothSlots && slot1Available < 2 && slot1MissingExact && slot2StillExact && !bothUnmoddedIdentical));
            if (shouldClearSlot1)
            {
                if (EquippedSlot1Attachments != WeaponAttachmentFlags.None)
                {
                    catalog ??= weaponCatalog ?? WeaponCatalogConfig.Default();
                    List<string> modIds = catalog.ExpandAttachmentItemIds(EquippedSlot1Attachments);
                    for (int i = 0; i < modIds.Count; i++)
                    {
                        AddToStash(modIds[i], 1);
                        returnedMods++;
                    }
                }

                ClearSelectedWeaponInSlot(0);
                slot1Cleared = true;
                if (slot1WasMelee) meleeCleared = true;
                if (slot1WasFirearm) firearmCleared = true;
            }

            sameWeaponInBothSlots = !string.IsNullOrWhiteSpace(SelectedSlot1WeaponId) &&
                                    string.Equals(SelectedSlot1WeaponId, SelectedSlot2WeaponId, StringComparison.Ordinal);
            int slot2MinRequired = sameWeaponInBothSlots ? 2 : 1;
            if (!string.IsNullOrWhiteSpace(SelectedSlot2WeaponId) && Stash.GetCount(SelectedSlot2WeaponId) < slot2MinRequired)
            {
                if (EquippedSlot2Attachments != WeaponAttachmentFlags.None)
                {
                    catalog ??= weaponCatalog ?? WeaponCatalogConfig.Default();
                    List<string> modIds = catalog.ExpandAttachmentItemIds(EquippedSlot2Attachments);
                    for (int i = 0; i < modIds.Count; i++)
                    {
                        AddToStash(modIds[i], 1);
                        returnedMods++;
                    }
                }

                ClearSelectedWeaponInSlot(1);
                slot2Cleared = true;
                if (slot2WasMelee) meleeCleared = true;
                if (slot2WasFirearm) firearmCleared = true;
            }

            SyncWeaponSlotInstanceIds();
            return new WeaponReconcileResult(meleeCleared, firearmCleared, returnedMods, slot1Cleared, slot2Cleared);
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

                var removedMods = new List<WeaponAttachmentFlags>();
                if (!TryRemoveFromStash(def.Id, quantity, out WeaponAttachmentFlags boundAtt, removedMods))
                {
                    return false;
                }

                bool added;
                HashSet<string> preExistingIds = null;
                if (removedMods.Count > 0)
                {
                    preExistingIds = new HashSet<string>(StringComparer.Ordinal);
                    for (int p = 0; p < dest.Placements.Count; p++)
                    {
                        preExistingIds.Add(dest.Placements[p].InstanceId);
                    }

                    int unmoddedCount = Math.Max(0, quantity - removedMods.Count);
                    added = unmoddedCount <= 0 || dest.TryAutoAdd(def.Id, unmoddedCount, _config);
                    for (int i = 0; added && i < removedMods.Count; i++)
                    {
                        added = dest.TryAutoAdd(def.Id, 1, _config, removedMods[i]);
                    }
                }
                else
                {
                    added = dest.TryAutoAdd(def.Id, quantity, _config, quantity == 1 ? boundAtt : WeaponAttachmentFlags.None);
                }

                if (!added)
                {
                    // Roll back ONLY placements newly added in this call so pre-existing modded items in dest are never touched.
                    if (preExistingIds != null)
                    {
                        for (int p = dest.Placements.Count - 1; p >= 0; p--)
                        {
                            if (!preExistingIds.Contains(dest.Placements[p].InstanceId))
                            {
                                GridItemPlacement addedPl = dest.Placements[p];
                                dest.TryRemoveInstance(addedPl.InstanceId, addedPl.Quantity, out _);
                            }
                        }
                    }

                    if (removedMods.Count > 0)
                    {
                        int unmoddedCount = Math.Max(0, quantity - removedMods.Count);
                        if (unmoddedCount > 0) AddToStash(def.Id, unmoddedCount);
                        for (int i = 0; i < removedMods.Count; i++) AddToStash(def.Id, 1, removedMods[i]);
                    }
                    else
                    {
                        AddToStash(def.Id, quantity, quantity == 1 ? boundAtt : WeaponAttachmentFlags.None);
                    }

                    return false;
                }

                ClearDepletedEquippedSlotsWithoutRefundingMods(def.Id);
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

                if (!TryRemoveFromStash(def.Id, quantity, out WeaponAttachmentFlags boundAtt))
                {
                    return false;
                }

                WeaponAttachmentFlags placedAtt = quantity == 1 ? boundAtt : WeaponAttachmentFlags.None;
                if (!TryPlaceOrMergeIntoGrid(dest, def.Id, quantity, targetX.Value, targetY.Value, rot, placedAtt))
                {
                    AddToStash(def.Id, quantity, placedAtt);
                    return false;
                }

                ClearDepletedEquippedSlotsWithoutRefundingMods(def.Id);
                return true;
            }

            if (!dest.CanAutoAdd(def.Id, quantity, _config))
            {
                return false;
            }

            var autoRemovedMods = new List<WeaponAttachmentFlags>();
            if (!TryRemoveFromStash(def.Id, quantity, out WeaponAttachmentFlags autoBoundAtt, autoRemovedMods))
            {
                return false;
            }

            bool autoAdded;
            HashSet<string> autoPreExistingIds = null;
            if (autoRemovedMods.Count > 0)
            {
                autoPreExistingIds = new HashSet<string>(StringComparer.Ordinal);
                for (int p = 0; p < dest.Placements.Count; p++)
                {
                    autoPreExistingIds.Add(dest.Placements[p].InstanceId);
                }

                int unmoddedCount = Math.Max(0, quantity - autoRemovedMods.Count);
                autoAdded = unmoddedCount <= 0 || dest.TryAutoAdd(def.Id, unmoddedCount, _config);
                for (int i = 0; autoAdded && i < autoRemovedMods.Count; i++)
                {
                    autoAdded = dest.TryAutoAdd(def.Id, 1, _config, autoRemovedMods[i]);
                }
            }
            else
            {
                WeaponAttachmentFlags autoPlacedAtt = quantity == 1 ? autoBoundAtt : WeaponAttachmentFlags.None;
                autoAdded = dest.TryAutoAdd(def.Id, quantity, _config, autoPlacedAtt);
            }

            if (!autoAdded)
            {
                if (autoPreExistingIds != null)
                {
                    for (int p = dest.Placements.Count - 1; p >= 0; p--)
                    {
                        if (!autoPreExistingIds.Contains(dest.Placements[p].InstanceId))
                        {
                            GridItemPlacement addedPl = dest.Placements[p];
                            dest.TryRemoveInstance(addedPl.InstanceId, addedPl.Quantity, out _);
                        }
                    }
                }

                if (autoRemovedMods.Count > 0)
                {
                    int unmoddedCount = Math.Max(0, quantity - autoRemovedMods.Count);
                    if (unmoddedCount > 0) AddToStash(def.Id, unmoddedCount);
                    for (int i = 0; i < autoRemovedMods.Count; i++) AddToStash(def.Id, 1, autoRemovedMods[i]);
                }
                else
                {
                    AddToStash(def.Id, quantity, quantity == 1 ? autoBoundAtt : WeaponAttachmentFlags.None);
                }

                return false;
            }

            ClearDepletedEquippedSlotsWithoutRefundingMods(def.Id);
            return true;
        }

        internal bool ClearDepletedEquippedSlotsWithoutRefundingMods(string itemId)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                return false;
            }

            string normalized = itemId.Trim();
            bool s1Match = string.Equals(SelectedSlot1WeaponId, normalized, StringComparison.Ordinal);
            bool s2Match = string.Equals(SelectedSlot2WeaponId, normalized, StringComparison.Ordinal);
            if (!s1Match && !s2Match)
            {
                return false;
            }

            bool clearedAny = false;
            int remaining = Stash.GetCount(normalized);
            if (s1Match && s2Match)
            {
                if (remaining <= 0)
                {
                    ClearSelectedWeaponInSlot(0);
                    ClearSelectedWeaponInSlot(1);
                    clearedAny = true;
                }
                else if (remaining < 2)
                {
                    bool s1Missing = !string.IsNullOrEmpty(_selectedSlot1InstanceId) &&
                                     FindExactWeaponPlacement(SelectedSlot1WeaponId, _selectedSlot1InstanceId) == null;
                    if (s1Missing)
                    {
                        // Keep primary Slot 1 populated by promoting the surviving identical instance from Slot 2.
                        _selectedSlot1InstanceId = _selectedSlot2InstanceId;
                    }
                    ClearSelectedWeaponInSlot(1);
                    clearedAny = true;
                }
            }
            else if (s1Match && remaining <= 0)
            {
                ClearSelectedWeaponInSlot(0);
                clearedAny = true;
            }
            else if (s2Match && remaining <= 0)
            {
                ClearSelectedWeaponInSlot(1);
                clearedAny = true;
            }

            SyncWeaponSlotInstanceIds();
            return clearedAny;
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
            int equippedSlotBeforePack = GetEquippedSlotIndexForStashInstance(stashInstanceId);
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

            if (equippedSlotBeforePack == 0 || equippedSlotBeforePack == 1)
            {
                // Mods travel with the packed weapon instance into Loadout; clear slot without refunding copies.
                ClearSelectedWeaponInSlot(equippedSlotBeforePack);
            }
            ClearDepletedEquippedSlotsWithoutRefundingMods(itemId);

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
            if (targetSlot != ActiveWeaponSlot.Melee && targetSlot != ActiveWeaponSlot.Firearm)
            {
                equippedWeaponId = string.Empty;
                equippedAttachments = WeaponAttachmentFlags.None;
                previousSwappedIntoGrid = false;
                messageDe = "Ungültiger Waffenslot.";
                return false;
            }

            int slotIndex = targetSlot == ActiveWeaponSlot.Melee ? ResolveLegacyMeleeSlotIndex() : ResolveLegacyFirearmSlotIndex();
            return TryEquipLoadoutGridWeaponToSlot(
                slotIndex,
                loadoutInstanceId,
                fromSecureContainer,
                swapPreviousEquippedIntoGrid,
                weaponCatalog,
                out equippedWeaponId,
                out equippedAttachments,
                out previousSwappedIntoGrid,
                out messageDe);
        }

        /// <summary>
        /// Issue #199: Atomically equips ANY weapon (melee or firearm) from the Hub Loadout Backpack or Secure grid
        /// into general weapon slot 0 (Slot 1) or 1 (Slot 2). Swaps the previous weapon back into the grid if desired.
        /// </summary>
        public bool TryEquipLoadoutGridWeaponToSlot(
            int slotIndex,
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

            if (slotIndex != 0 && slotIndex != 1)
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
                messageDe = "Nur Nahkampf- oder Schusswaffen können in Waffenslot 1 oder 2 gelegt werden.";
                return false;
            }

            string newDisplayName = _config.GetDisplayName(weaponDef.WeaponId);
            bool newIsFirearm = weaponDef.Slot == ActiveWeaponSlot.Firearm;

            ReconcileStashGridWithLegacyContainer();

            string prevWeaponId = GetSelectedWeaponIdInSlot(slotIndex);
            string prevInstId = slotIndex == 0 ? _selectedSlot1InstanceId : _selectedSlot2InstanceId;
            string otherInstId = slotIndex == 0 ? _selectedSlot2InstanceId : _selectedSlot1InstanceId;
            WeaponAttachmentFlags prevEquippedMods = GetEquippedAttachmentsInSlot(slotIndex);
            bool prevIsFirearm = IsFirearmWeaponId(prevWeaponId);

            bool hasPrevToSwap = swapPreviousEquippedIntoGrid &&
                                 !string.IsNullOrWhiteSpace(prevWeaponId) &&
                                 Stash.GetCount(prevWeaponId) > 0;

            GridItemPlacement prevPlacement = hasPrevToSwap
                ? FindDistinctWeaponPlacement(prevWeaponId, prevInstId, otherInstId)
                : null;
            WeaponAttachmentFlags prevBoundMods = prevIsFirearm && prevPlacement != null
                ? prevPlacement.Attachments
                : WeaponAttachmentFlags.None;

            List<GridPlacementSaveData> stashSnap = StashGrid.ExportPlacements();
            List<GridPlacementSaveData> bpSnap = LoadoutBackpackGrid.ExportPlacements();
            List<GridPlacementSaveData> secSnap = LoadoutSecureGrid.ExportPlacements();
            List<ItemStack> stashLegacySnap = Stash.ToSortedList();

            int freedX = target.X;
            int freedY = target.Y;
            bool freedRot = target.IsRotated;
            WeaponAttachmentFlags newBoundMods = newIsFirearm ? target.Attachments : WeaponAttachmentFlags.None;

            if (!srcGrid.TryRemoveInstance(loadoutInstanceId, 1, out _))
            {
                messageDe = "Waffe konnte nicht aus dem Rucksack entnommen werden.";
                return false;
            }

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

                if (slotIndex == 0)
                {
                    SelectedSlot1WeaponId = prevWeaponId;
                    _selectedSlot1InstanceId = prevInstId;
                    EquippedSlot1Attachments = prevEquippedMods;
                }
                else
                {
                    SelectedSlot2WeaponId = prevWeaponId;
                    _selectedSlot2InstanceId = prevInstId;
                    EquippedSlot2Attachments = prevEquippedMods;
                }
                previousSwappedIntoGrid = false;
                messageDe = "Kein Platz im Lager für den Waffenwechsel.";
                return false;
            }

            AddWeaponToStashAndSelectSlot(slotIndex, weaponDef.WeaponId, newBoundMods, newIsFirearm ? weaponDef.AmmoItemId : null);
            equippedAttachments = GetEquippedAttachmentsInSlot(slotIndex);
            equippedWeaponId = weaponDef.WeaponId;

            if (previousSwappedIntoGrid)
            {
                string prevName = _config.GetDisplayName(prevWeaponId);
                messageDe = string.Format(
                    CultureInfo.InvariantCulture,
                    "Slot {0}: {1} ({2} in den Rucksack gelegt).",
                    slotIndex + 1,
                    newDisplayName,
                    prevName);
            }
            else if (hasPrevToSwap)
            {
                string prevName = _config.GetDisplayName(prevWeaponId);
                messageDe = string.Format(
                    CultureInfo.InvariantCulture,
                    "Slot {0}: {1} ({2} im Lager behalten).",
                    slotIndex + 1,
                    newDisplayName,
                    prevName);
            }
            else
            {
                messageDe = string.Format(CultureInfo.InvariantCulture, "Slot {0}: {1} ausgerüstet.", slotIndex + 1, newDisplayName);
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

            if (grid.IsUnlimitedList)
            {
                return true;
            }

            GridItemPlacement occupant = grid.GetItemAtCell(x, y);
            if (occupant != null &&
                string.Equals(occupant.ItemId, itemId, StringComparison.Ordinal) &&
                occupant.Attachments == WeaponAttachmentFlags.None)
            {
                int maxStack = _config.TryGetItem(itemId, out ItemDefinition def) ? def.MaxStack : 1;
                if ((long)occupant.Quantity + quantity <= maxStack)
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

            if (grid.IsUnlimitedList)
            {
                return grid.TryAutoAdd(itemId, quantity, _config, attachments);
            }

            GridItemPlacement occupant = grid.GetItemAtCell(x, y);
            if (occupant != null &&
                string.Equals(occupant.ItemId, itemId, StringComparison.Ordinal) &&
                occupant.Attachments == WeaponAttachmentFlags.None &&
                attachments == WeaponAttachmentFlags.None)
            {
                int maxStack = _config.TryGetItem(itemId, out ItemDefinition def) ? def.MaxStack : 1;
                if ((long)occupant.Quantity + quantity <= maxStack)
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
            return TryRemoveFromStash(itemId, quantity, out removedBoundAttachments, removedPerUnitAttachments: null);
        }

        public bool TryRemoveFromStash(
            string itemId,
            int quantity,
            out WeaponAttachmentFlags removedBoundAttachments,
            List<WeaponAttachmentFlags> removedPerUnitAttachments)
        {
            removedBoundAttachments = WeaponAttachmentFlags.None;
            ReconcileStashGridWithLegacyContainer();
            if (!Stash.TryRemove(itemId, quantity))
            {
                return false;
            }

            StashGrid.RemoveUpToByItemId(itemId, quantity, out removedBoundAttachments, removedPerUnitAttachments);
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
                long sum = (long)Xp + amount;
                Xp = sum > int.MaxValue ? int.MaxValue : (int)sum;
            }
        }

        public void AddCredits(int amount)
        {
            if (amount > 0)
            {
                long sum = (long)Credits + amount;
                Credits = sum > int.MaxValue ? int.MaxValue : (int)sum;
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

            StashGrid = InventoryGrid.CreateUnlimitedList();

            LoadoutBackpackGrid = InventoryGrid.CreateUnlimitedList();
            LoadoutSecureGrid = InventoryGrid.CreateFixedEntryList(Math.Max(1, SecureContainerCapacity));

            Stash.Clear();
            if (stash != null)
            {
                for (int i = 0; i < stash.Count; i++)
                {
                    ItemStack stack = stash[i];
                    if (!string.IsNullOrWhiteSpace(stack.ItemId) &&
                        stack.Quantity > 0 &&
                        _config.TryGetItem(stack.ItemId, out ItemDefinition stashDef))
                    {
                        Stash.TryAdd(stashDef.Id, stack.Quantity);
                    }
                }
            }

            List<GridPlacementSaveData> sanitizedStashPlacements = null;
            if (stashGridPlacements != null && stashGridPlacements.Count > 0)
            {
                sanitizedStashPlacements = new List<GridPlacementSaveData>(stashGridPlacements.Count);
                for (int i = 0; i < stashGridPlacements.Count; i++)
                {
                    GridPlacementSaveData entry = stashGridPlacements[i];
                    if (!string.IsNullOrWhiteSpace(entry.ItemId) &&
                        entry.Quantity > 0 &&
                        _config.TryGetItem(entry.ItemId, out ItemDefinition entryDef))
                    {
                        sanitizedStashPlacements.Add(new GridPlacementSaveData(
                            entryDef.Id,
                            entry.Quantity,
                            entry.X,
                            entry.Y,
                            entry.IsRotated,
                            entry.Attachments & WeaponAttachmentFlags.AllAttachmentsMask));
                    }
                }
            }

            StashGrid.ImportPlacements(sanitizedStashPlacements, Stash.ToSortedList(), _config);

            // If saved placements existed and held items, ensure legacy Stash container matches them cleanly
            if (sanitizedStashPlacements != null && sanitizedStashPlacements.Count > 0 && Stash.IsEmpty && !StashGrid.IsEmpty)
            {
                List<ItemStack> fromGrid = StashGrid.ToSortedAggregatedStacks();
                for (int i = 0; i < fromGrid.Count; i++)
                {
                    Stash.TryAdd(fromGrid[i].ItemId, fromGrid[i].Quantity);
                }
            }

            SelectedSlot1WeaponId = _config.MeleeWeaponId ?? string.Empty;
            SelectedSlot2WeaponId = _config.FirearmWeaponId ?? string.Empty;
            SelectedSlot1AmmoItemId = string.Empty;
            SelectedSlot2AmmoItemId = _config.AmmoItemId ?? "ammo_9mm";
            _selectedSlot1InstanceId = string.Empty;
            _selectedSlot2InstanceId = string.Empty;
            EquippedSlot1Attachments = WeaponAttachmentFlags.None;
            EquippedSlot2Attachments = WeaponAttachmentFlags.None;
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
                var sanitizedBp = new List<GridPlacementSaveData>(record.LoadoutBackpackPlacements.Count);
                for (int i = 0; i < record.LoadoutBackpackPlacements.Count; i++)
                {
                    GridPlacementSaveData entry = record.LoadoutBackpackPlacements[i];
                    if (!string.IsNullOrWhiteSpace(entry.ItemId) &&
                        entry.Quantity > 0 &&
                        _config.TryGetItem(entry.ItemId, out ItemDefinition entryDef))
                    {
                        sanitizedBp.Add(new GridPlacementSaveData(
                            entryDef.Id,
                            entry.Quantity,
                            entry.X,
                            entry.Y,
                            entry.IsRotated,
                            entry.Attachments & WeaponAttachmentFlags.AllAttachmentsMask));
                    }
                }

                if (sanitizedBp.Count > 0)
                {
                    LoadoutBackpackGrid.ImportPlacements(sanitizedBp, null, _config);
                }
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
                    if (!_config.TryGetItem(itemId, out ItemDefinition entryDef))
                    {
                        continue;
                    }

                    WeaponAttachmentFlags safeAtt = entry.Attachments & WeaponAttachmentFlags.AllAttachmentsMask;
                    bool isRaidOnly = entryDef.IsRaidOnlyItem;
                    int maxStack = Math.Max(1, entryDef.MaxStack);
                    int remaining = entry.Quantity;
                    while (remaining > 0)
                    {
                        int chunk = Math.Min(maxStack, remaining);
                        if (!isRaidOnly &&
                            LoadoutSecureGrid.TryPlaceNew(entryDef.Id, chunk, 0, 0, false, _config, out _, safeAtt))
                        {
                            remaining -= chunk;
                            continue;
                        }

                        LoadoutBackpackGrid.TryAutoAdd(entryDef.Id, chunk, _config, safeAtt);
                        remaining -= chunk;
                    }
                }
            }

            // Issue #18 / #60 / #199: Migrate legacy saves where mods were stored only on LastLoadout.FirearmAttachments
            // ONLY when no placement in StashGridPlacements carries per-weapon attachments and the save is pre-v5
            // or has no StashGridPlacements.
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

            if (record.LastLoadout.HasExplicitDualSlots)
            {
                if (!allowLegacyLoadoutModMigration)
                {
                    bool matchNoneLiterally = record.SchemaVersion >= 8 && anyStashWeaponHasBoundMods;
                    WeaponCatalogConfig restoreCatalog = WeaponCatalogConfig.Default();
                    string s1Id = string.IsNullOrWhiteSpace(record.LastLoadout.Slot1WeaponId) ? string.Empty : record.LastLoadout.Slot1WeaponId.Trim();
                    string s2Id = string.IsNullOrWhiteSpace(record.LastLoadout.Slot2WeaponId) ? string.Empty : record.LastLoadout.Slot2WeaponId.Trim();
                    GridItemPlacement p1 = FindWeaponPlacementMatchingAttachments(s1Id, record.LastLoadout.Slot1Attachments, null, matchNoneLiterally);
                    if (p1 != null)
                    {
                        bool s1IsFirearm = IsFirearmWeaponId(s1Id);
                        restoreCatalog.TryGetWeapon(s1Id, out WeaponDefinition d1);
                        string ammo1 = !string.IsNullOrWhiteSpace(record.LastLoadout.Slot1AmmoItemId)
                            ? record.LastLoadout.Slot1AmmoItemId.Trim()
                            : ResolveAmmoForWeapon(s1IsFirearm, d1);
                        AssignWeaponSlotState(0, s1Id, s1IsFirearm ? ammo1 : string.Empty, p1.InstanceId, s1IsFirearm ? p1.Attachments : WeaponAttachmentFlags.None);
                    }
                    else
                    {
                        SetSelectedWeaponInSlot(0, s1Id, record.LastLoadout.Slot1AmmoItemId);
                    }

                    GridItemPlacement p2 = FindWeaponPlacementMatchingAttachments(s2Id, record.LastLoadout.Slot2Attachments, p1 != null ? p1.InstanceId : null, matchNoneLiterally);
                    if (p2 != null)
                    {
                        bool s2IsFirearm = IsFirearmWeaponId(s2Id);
                        restoreCatalog.TryGetWeapon(s2Id, out WeaponDefinition d2);
                        string ammo2 = !string.IsNullOrWhiteSpace(record.LastLoadout.Slot2AmmoItemId)
                            ? record.LastLoadout.Slot2AmmoItemId.Trim()
                            : ResolveAmmoForWeapon(s2IsFirearm, d2);
                        AssignWeaponSlotState(1, s2Id, s2IsFirearm ? ammo2 : string.Empty, p2.InstanceId, s2IsFirearm ? p2.Attachments : WeaponAttachmentFlags.None);
                    }
                    else
                    {
                        SetSelectedWeaponInSlot(1, s2Id, record.LastLoadout.Slot2AmmoItemId);
                    }
                }
                else
                {
                    SetSelectedWeaponInSlot(0, record.LastLoadout.Slot1WeaponId, record.LastLoadout.Slot1AmmoItemId);
                    SetSelectedWeaponInSlot(1, record.LastLoadout.Slot2WeaponId, record.LastLoadout.Slot2AmmoItemId);
                }
            }
            else
            {
                SetSelectedWeaponInSlot(0, record.LastLoadout.MeleeWeaponId);
                SetSelectedWeaponInSlot(1, record.LastLoadout.FirearmWeaponId, record.LastLoadout.AmmoItemId);
            }

            if (allowLegacyLoadoutModMigration)
            {
                if (record.LastLoadout.HasExplicitDualSlots)
                {
                    if (EquippedSlot1Attachments == WeaponAttachmentFlags.None && record.LastLoadout.Slot1Attachments != WeaponAttachmentFlags.None)
                    {
                        SetEquippedAttachmentsInSlot(0, record.LastLoadout.Slot1Attachments);
                    }
                    if (EquippedSlot2Attachments == WeaponAttachmentFlags.None && record.LastLoadout.Slot2Attachments != WeaponAttachmentFlags.None)
                    {
                        SetEquippedAttachmentsInSlot(1, record.LastLoadout.Slot2Attachments);
                    }
                }
                else if (EquippedFirearmAttachments == WeaponAttachmentFlags.None &&
                         record.LastLoadout.FirearmAttachments != WeaponAttachmentFlags.None &&
                         !string.IsNullOrWhiteSpace(SelectedFirearmWeaponId))
                {
                    SetEquippedFirearmAttachments(record.LastLoadout.FirearmAttachments);
                }
            }
            ReconcileEquippedWeaponsWithStash();
        }
    }
}
