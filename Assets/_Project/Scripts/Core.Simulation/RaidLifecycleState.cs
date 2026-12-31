using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    public enum GameLoopPhase
    {
        Hub = 0,
        InRaid = 1,
        RaidSummary = 2
    }

    public enum RaidOutcome
    {
        None = 0,
        Extracted = 1,
        ExtractedInfected = 2,
        Died = 3,
        DiedZombified = 4,
        DiedMia = 5
    }

    public enum WeaponLoadoutSlot
    {
        Slot1 = 0,
        Slot2 = 1,
        Fists = 2
    }

    public readonly struct LoadoutSelection
    {
        private readonly string _meleeWeaponId;
        private readonly string _firearmWeaponId;
        private readonly string _ammoItemId;
        private readonly bool _hasExplicitWeaponSelection;
        private readonly bool _hasExplicitDualSlots;
        private readonly bool _takeSlot1;
        private readonly bool _takeSlot2;
        private readonly string _slot1WeaponId;
        private readonly string _slot2WeaponId;
        private readonly string _slot1AmmoItemId;
        private readonly string _slot2AmmoItemId;
        private readonly WeaponAttachmentFlags _slot1Attachments;
        private readonly WeaponAttachmentFlags _slot2Attachments;

        public bool TakeMelee { get; }
        public bool TakeFirearm { get; }
        public int AmmoCount { get; }
        public bool PutAntidoteInSecureContainer { get; }
        public int BandageCount { get; }
        public int MedkitCount { get; }
        public int FoodCount { get; }
        public int WaterCount { get; }
        public string MeleeWeaponId => _hasExplicitWeaponSelection
            ? (_meleeWeaponId ?? string.Empty)
            : (string.IsNullOrWhiteSpace(_meleeWeaponId) ? "melee_crowbar" : _meleeWeaponId);
        public string FirearmWeaponId => _hasExplicitWeaponSelection
            ? (_firearmWeaponId ?? string.Empty)
            : (string.IsNullOrWhiteSpace(_firearmWeaponId) ? "gun_pistol_9mm" : _firearmWeaponId);
        public string AmmoItemId => string.IsNullOrWhiteSpace(_ammoItemId) ? "ammo_9mm" : _ammoItemId;
        public WeaponAttachmentFlags FirearmAttachments { get; }
        internal bool HasExplicitWeaponSelection => _hasExplicitWeaponSelection;
        public bool HasExplicitDualSlots => _hasExplicitDualSlots;
        public bool TakeSlot1 => _hasExplicitDualSlots ? _takeSlot1 : TakeMelee;
        public bool TakeSlot2 => _hasExplicitDualSlots ? _takeSlot2 : TakeFirearm;
        public string Slot1WeaponId => _hasExplicitDualSlots ? (_slot1WeaponId ?? string.Empty) : MeleeWeaponId;
        public string Slot2WeaponId => _hasExplicitDualSlots ? (_slot2WeaponId ?? string.Empty) : FirearmWeaponId;
        public string Slot1AmmoItemId => _hasExplicitDualSlots ? (_slot1AmmoItemId ?? string.Empty) : string.Empty;
        public string Slot2AmmoItemId => _hasExplicitDualSlots ? (_slot2AmmoItemId ?? string.Empty) : AmmoItemId;
        public WeaponAttachmentFlags Slot1Attachments => _hasExplicitDualSlots ? _slot1Attachments : WeaponAttachmentFlags.None;
        public WeaponAttachmentFlags Slot2Attachments => _hasExplicitDualSlots ? _slot2Attachments : FirearmAttachments;

        public LoadoutSelection(bool takeMelee, bool takeFirearm, int ammoCount, bool putAntidoteInSecureContainer)
            : this(takeMelee, takeFirearm, ammoCount, putAntidoteInSecureContainer, 0, 0, 0, 0)
        {
        }

        public LoadoutSelection(
            bool takeMelee,
            bool takeFirearm,
            int ammoCount,
            bool putAntidoteInSecureContainer,
            int bandageCount,
            int medkitCount,
            int foodCount,
            int waterCount)
        {
            TakeMelee = takeMelee;
            TakeFirearm = takeFirearm;
            AmmoCount = Math.Max(0, ammoCount);
            PutAntidoteInSecureContainer = putAntidoteInSecureContainer;
            BandageCount = Math.Max(0, bandageCount);
            MedkitCount = Math.Max(0, medkitCount);
            FoodCount = Math.Max(0, foodCount);
            WaterCount = Math.Max(0, waterCount);
            _meleeWeaponId = null;
            _firearmWeaponId = null;
            _ammoItemId = null;
            FirearmAttachments = WeaponAttachmentFlags.None;
            _hasExplicitWeaponSelection = false;
            _hasExplicitDualSlots = false;
            _takeSlot1 = takeMelee;
            _takeSlot2 = takeFirearm;
            _slot1WeaponId = null;
            _slot2WeaponId = null;
            _slot1AmmoItemId = null;
            _slot2AmmoItemId = null;
            _slot1Attachments = WeaponAttachmentFlags.None;
            _slot2Attachments = WeaponAttachmentFlags.None;
        }

        public LoadoutSelection(
            bool takeMelee,
            bool takeFirearm,
            int ammoCount,
            bool putAntidoteInSecureContainer,
            int bandageCount,
            int medkitCount,
            int foodCount,
            int waterCount,
            string meleeWeaponId,
            string firearmWeaponId,
            string ammoItemId = null,
            WeaponAttachmentFlags firearmAttachments = WeaponAttachmentFlags.None)
        {
            TakeMelee = takeMelee;
            TakeFirearm = takeFirearm;
            AmmoCount = Math.Max(0, ammoCount);
            PutAntidoteInSecureContainer = putAntidoteInSecureContainer;
            BandageCount = Math.Max(0, bandageCount);
            MedkitCount = Math.Max(0, medkitCount);
            FoodCount = Math.Max(0, foodCount);
            WaterCount = Math.Max(0, waterCount);

            _meleeWeaponId = meleeWeaponId == null ? "melee_crowbar" : meleeWeaponId.Trim();
            _firearmWeaponId = firearmWeaponId == null ? "gun_pistol_9mm" : firearmWeaponId.Trim();

            if (!string.IsNullOrWhiteSpace(ammoItemId))
            {
                _ammoItemId = ammoItemId.Trim();
            }
            else if (!string.IsNullOrEmpty(_firearmWeaponId) &&
                     WeaponCatalogConfig.Default().TryGetWeapon(_firearmWeaponId, out WeaponDefinition firearmDef) &&
                     !string.IsNullOrWhiteSpace(firearmDef.AmmoItemId))
            {
                _ammoItemId = firearmDef.AmmoItemId;
            }
            else
            {
                _ammoItemId = "ammo_9mm";
            }

            FirearmAttachments = firearmAttachments;
            _hasExplicitWeaponSelection = true;
            _hasExplicitDualSlots = false;
            _takeSlot1 = takeMelee;
            _takeSlot2 = takeFirearm;
            _slot1WeaponId = _meleeWeaponId;
            _slot2WeaponId = _firearmWeaponId;
            _slot1AmmoItemId = string.Empty;
            _slot2AmmoItemId = _ammoItemId;
            _slot1Attachments = WeaponAttachmentFlags.None;
            _slot2Attachments = firearmAttachments;
        }

        public LoadoutSelection(
            bool takeSlot1,
            string slot1WeaponId,
            WeaponAttachmentFlags slot1Attachments,
            bool takeSlot2,
            string slot2WeaponId,
            WeaponAttachmentFlags slot2Attachments,
            int ammoCount,
            bool putAntidoteInSecureContainer,
            int bandageCount,
            int medkitCount,
            int foodCount,
            int waterCount,
            string slot1AmmoItemId = null,
            string slot2AmmoItemId = null)
        {
            _hasExplicitDualSlots = true;
            _hasExplicitWeaponSelection = true;
            _takeSlot1 = takeSlot1;
            _takeSlot2 = takeSlot2;
            _slot1WeaponId = string.IsNullOrWhiteSpace(slot1WeaponId) ? string.Empty : slot1WeaponId.Trim();
            _slot2WeaponId = string.IsNullOrWhiteSpace(slot2WeaponId) ? string.Empty : slot2WeaponId.Trim();

            WeaponCatalogConfig catalog = WeaponCatalogConfig.Default();
            bool s1IsFirearm = !string.IsNullOrEmpty(_slot1WeaponId) &&
                               catalog.TryGetWeapon(_slot1WeaponId, out WeaponDefinition d1) &&
                               d1.Slot == ActiveWeaponSlot.Firearm;
            bool s2IsFirearm = !string.IsNullOrEmpty(_slot2WeaponId) &&
                               catalog.TryGetWeapon(_slot2WeaponId, out WeaponDefinition d2) &&
                               d2.Slot == ActiveWeaponSlot.Firearm;

            _slot1Attachments = s1IsFirearm ? slot1Attachments : WeaponAttachmentFlags.None;
            _slot2Attachments = s2IsFirearm ? slot2Attachments : WeaponAttachmentFlags.None;

            _slot1AmmoItemId = ResolveAmmo(s1IsFirearm, _slot1WeaponId, slot1AmmoItemId, catalog);
            _slot2AmmoItemId = ResolveAmmo(s2IsFirearm, _slot2WeaponId, slot2AmmoItemId, catalog);

            // Derive legacy Melee/Firearm fields for backward-compatible callers
            if (takeSlot1 && !string.IsNullOrEmpty(_slot1WeaponId) && !s1IsFirearm)
            {
                TakeMelee = true;
                _meleeWeaponId = _slot1WeaponId;
            }
            else if (takeSlot2 && !string.IsNullOrEmpty(_slot2WeaponId) && !s2IsFirearm)
            {
                TakeMelee = true;
                _meleeWeaponId = _slot2WeaponId;
            }
            else
            {
                TakeMelee = false;
                _meleeWeaponId = !s1IsFirearm ? _slot1WeaponId : (!s2IsFirearm ? _slot2WeaponId : string.Empty);
            }

            if (takeSlot2 && !string.IsNullOrEmpty(_slot2WeaponId) && s2IsFirearm)
            {
                TakeFirearm = true;
                _firearmWeaponId = _slot2WeaponId;
                _ammoItemId = _slot2AmmoItemId;
                FirearmAttachments = _slot2Attachments;
            }
            else if (takeSlot1 && !string.IsNullOrEmpty(_slot1WeaponId) && s1IsFirearm)
            {
                TakeFirearm = true;
                _firearmWeaponId = _slot1WeaponId;
                _ammoItemId = _slot1AmmoItemId;
                FirearmAttachments = _slot1Attachments;
            }
            else
            {
                TakeFirearm = false;
                _firearmWeaponId = s2IsFirearm ? _slot2WeaponId : (s1IsFirearm ? _slot1WeaponId : string.Empty);
                _ammoItemId = s2IsFirearm ? _slot2AmmoItemId : (s1IsFirearm ? _slot1AmmoItemId : "ammo_9mm");
                FirearmAttachments = s2IsFirearm ? _slot2Attachments : (s1IsFirearm ? _slot1Attachments : WeaponAttachmentFlags.None);
            }

            AmmoCount = Math.Max(0, ammoCount);
            PutAntidoteInSecureContainer = putAntidoteInSecureContainer;
            BandageCount = Math.Max(0, bandageCount);
            MedkitCount = Math.Max(0, medkitCount);
            FoodCount = Math.Max(0, foodCount);
            WaterCount = Math.Max(0, waterCount);
        }

        private static string ResolveAmmo(bool isFirearm, string weaponId, string explicitAmmo, WeaponCatalogConfig catalog)
        {
            if (!isFirearm) return string.Empty;
            if (!string.IsNullOrWhiteSpace(explicitAmmo)) return explicitAmmo.Trim();
            if (catalog.TryGetWeapon(weaponId, out WeaponDefinition def) && !string.IsNullOrWhiteSpace(def.AmmoItemId)) return def.AmmoItemId;
            return "ammo_9mm";
        }
    }

    public readonly struct WeaponEquipSwapResult
    {
        public bool Succeeded { get; }
        public ActiveWeaponSlot SwappedSlot { get; }
        public int SwappedSlotIndex { get; }
        public string NewWeaponId { get; }
        public string PreviousWeaponId { get; }
        public string NewAmmoItemId { get; }
        public string PreviousAmmoItemId { get; }
        public WeaponAttachmentFlags NewAttachments { get; }
        public WeaponAttachmentFlags DetachedPreviousAttachments { get; }
        public bool PreviousWeaponPlacedInGrid { get; }
        public string FeedbackDe { get; }

        public WeaponEquipSwapResult(
            bool succeeded,
            ActiveWeaponSlot swappedSlot,
            string newWeaponId,
            string previousWeaponId,
            string newAmmoItemId,
            string previousAmmoItemId,
            WeaponAttachmentFlags newAttachments,
            WeaponAttachmentFlags detachedPreviousAttachments,
            bool previousWeaponPlacedInGrid,
            string feedbackDe,
            int swappedSlotIndex = -1)
        {
            Succeeded = succeeded;
            SwappedSlot = swappedSlot;
            SwappedSlotIndex = swappedSlotIndex;
            NewWeaponId = newWeaponId ?? string.Empty;
            PreviousWeaponId = previousWeaponId ?? string.Empty;
            NewAmmoItemId = newAmmoItemId ?? string.Empty;
            PreviousAmmoItemId = previousAmmoItemId ?? string.Empty;
            NewAttachments = newAttachments;
            DetachedPreviousAttachments = detachedPreviousAttachments;
            PreviousWeaponPlacedInGrid = previousWeaponPlacedInGrid;
            FeedbackDe = feedbackDe ?? string.Empty;
        }
    }

    public sealed class ActiveRaidLoadout
    {
        private readonly ItemsAndLoadoutsConfig _config;

        public bool HasMeleeWeapon { get; private set; }
        public string MeleeWeaponId { get; private set; }
        public bool HasFirearm { get; private set; }
        public string FirearmWeaponId { get; private set; }
        public string AmmoItemId { get; private set; }
        public WeaponAttachmentFlags FirearmAttachments { get; private set; }

        // Issue #199: General dual weapon slots (Slot 1 & Slot 2) supporting 2 firearms, 2 melee, or 1+1.
        public string Slot1WeaponId { get; private set; }
        public bool HasSlot1Weapon => !string.IsNullOrEmpty(Slot1WeaponId);
        public bool Slot1IsFirearm { get; private set; }
        public string Slot1AmmoItemId { get; private set; }
        public WeaponAttachmentFlags Slot1Attachments { get; private set; }

        public string Slot2WeaponId { get; private set; }
        public bool HasSlot2Weapon => !string.IsNullOrEmpty(Slot2WeaponId);
        public bool Slot2IsFirearm { get; private set; }
        public string Slot2AmmoItemId { get; private set; }
        public WeaponAttachmentFlags Slot2Attachments { get; private set; }

        public bool HasAnyMeleeWeapon => (HasSlot1Weapon && !Slot1IsFirearm) || (HasSlot2Weapon && !Slot2IsFirearm);
        public bool HasUnarmedFistsFallback => !HasAnyMeleeWeapon;

        public InventoryContainer CarriedItems { get; }
        public InventoryContainer SecureContainer { get; }
        public InventoryGrid BackpackGrid { get; }
        public InventoryGrid SecureGrid { get; }
        public int FoundLootUnits { get; private set; }

        public ActiveRaidLoadout(
            string meleeWeaponId,
            string firearmWeaponId,
            int secureContainerCapacity,
            ItemsAndLoadoutsConfig config = null,
            int backpackWidth = 6,
            int backpackHeight = 5,
            int secureWidth = 2,
            int secureHeight = 2,
            string ammoItemId = null,
            WeaponAttachmentFlags firearmAttachments = WeaponAttachmentFlags.None)
        {
            _config = config ?? ItemsAndLoadoutsConfig.Default();
            CarriedItems = new InventoryContainer();
            SecureContainer = new InventoryContainer(Math.Max(1, secureContainerCapacity));
            BackpackGrid = InventoryGrid.CreateUnlimitedList();
            SecureGrid = InventoryGrid.CreateFixedEntryList(Math.Max(1, secureContainerCapacity));
            FoundLootUnits = 0;

            AssignSlotInternal(0, meleeWeaponId, null, WeaponAttachmentFlags.None);
            AssignSlotInternal(1, firearmWeaponId, ammoItemId, firearmAttachments);
            SyncLegacyWeaponMirrors();
        }

        public static ActiveRaidLoadout CreateWithDualSlots(
            string slot1WeaponId,
            WeaponAttachmentFlags slot1Attachments,
            string slot2WeaponId,
            WeaponAttachmentFlags slot2Attachments,
            int secureContainerCapacity,
            ItemsAndLoadoutsConfig config = null,
            string slot1AmmoItemId = null,
            string slot2AmmoItemId = null)
        {
            var loadout = new ActiveRaidLoadout(string.Empty, string.Empty, secureContainerCapacity, config);
            loadout.AssignSlotInternal(0, slot1WeaponId, slot1AmmoItemId, slot1Attachments);
            loadout.AssignSlotInternal(1, slot2WeaponId, slot2AmmoItemId, slot2Attachments);
            loadout.SyncLegacyWeaponMirrors();
            return loadout;
        }

        public string GetWeaponIdInSlot(int slotIndex) =>
            slotIndex == 0 ? (Slot1WeaponId ?? string.Empty) : (slotIndex == 1 ? (Slot2WeaponId ?? string.Empty) : string.Empty);

        public bool IsSlotFirearm(int slotIndex) => slotIndex == 0 ? Slot1IsFirearm : (slotIndex == 1 && Slot2IsFirearm);

        public string GetAmmoItemIdInSlot(int slotIndex) =>
            slotIndex == 0 ? (Slot1AmmoItemId ?? string.Empty) : (slotIndex == 1 ? (Slot2AmmoItemId ?? string.Empty) : string.Empty);

        public WeaponAttachmentFlags GetAttachmentsInSlot(int slotIndex) =>
            slotIndex == 0 ? Slot1Attachments : (slotIndex == 1 ? Slot2Attachments : WeaponAttachmentFlags.None);

        public void SetAttachmentsInSlot(int slotIndex, WeaponAttachmentFlags attachments)
        {
            if (slotIndex == 0)
            {
                Slot1Attachments = Slot1IsFirearm ? attachments : WeaponAttachmentFlags.None;
            }
            else if (slotIndex == 1)
            {
                Slot2Attachments = Slot2IsFirearm ? attachments : WeaponAttachmentFlags.None;
            }

            SyncLegacyWeaponMirrors();
        }

        public void SetFirearmAttachments(WeaponAttachmentFlags attachments)
        {
            if (Slot2IsFirearm)
            {
                Slot2Attachments = attachments;
            }
            else if (Slot1IsFirearm)
            {
                Slot1Attachments = attachments;
            }

            SyncLegacyWeaponMirrors();
        }

        private void AssignSlotInternal(
            int slotIndex,
            string weaponId,
            string ammoItemId,
            WeaponAttachmentFlags attachments,
            WeaponCatalogConfig catalogOverride = null)
        {
            string normalized = string.IsNullOrWhiteSpace(weaponId) ? string.Empty : weaponId.Trim();
            bool isFirearm = false;
            string resolvedAmmo = string.Empty;
            if (!string.IsNullOrEmpty(normalized))
            {
                WeaponCatalogConfig catalog = catalogOverride ?? WeaponCatalogConfig.Default();
                if (catalog.TryGetWeapon(normalized, out WeaponDefinition def))
                {
                    isFirearm = def.Slot == ActiveWeaponSlot.Firearm;
                    if (isFirearm)
                    {
                        resolvedAmmo = !string.IsNullOrWhiteSpace(ammoItemId)
                            ? ammoItemId.Trim()
                            : (!string.IsNullOrWhiteSpace(def.AmmoItemId) ? def.AmmoItemId : _config.AmmoItemId);
                    }
                }
                else if (_config.TryGetItem(normalized, out ItemDefinition itemDef))
                {
                    isFirearm = itemDef.Category == ItemCategory.Firearm;
                    if (isFirearm)
                    {
                        resolvedAmmo = !string.IsNullOrWhiteSpace(ammoItemId) ? ammoItemId.Trim() : _config.AmmoItemId;
                    }
                }
            }

            WeaponAttachmentFlags effAtt = isFirearm ? attachments : WeaponAttachmentFlags.None;
            if (slotIndex == 0)
            {
                Slot1WeaponId = normalized;
                Slot1IsFirearm = isFirearm;
                Slot1AmmoItemId = resolvedAmmo;
                Slot1Attachments = effAtt;
            }
            else
            {
                Slot2WeaponId = normalized;
                Slot2IsFirearm = isFirearm;
                Slot2AmmoItemId = resolvedAmmo;
                Slot2Attachments = effAtt;
            }
        }

        public void SyncLegacyWeaponMirrors()
        {
            if (HasSlot1Weapon && !Slot1IsFirearm)
            {
                HasMeleeWeapon = true;
                MeleeWeaponId = Slot1WeaponId;
            }
            else if (HasSlot2Weapon && !Slot2IsFirearm)
            {
                HasMeleeWeapon = true;
                MeleeWeaponId = Slot2WeaponId;
            }
            else
            {
                HasMeleeWeapon = false;
                MeleeWeaponId = string.Empty;
            }

            if (HasSlot2Weapon && Slot2IsFirearm)
            {
                HasFirearm = true;
                FirearmWeaponId = Slot2WeaponId;
                AmmoItemId = !string.IsNullOrWhiteSpace(Slot2AmmoItemId) ? Slot2AmmoItemId : _config.AmmoItemId;
                FirearmAttachments = Slot2Attachments;
            }
            else if (HasSlot1Weapon && Slot1IsFirearm)
            {
                HasFirearm = true;
                FirearmWeaponId = Slot1WeaponId;
                AmmoItemId = !string.IsNullOrWhiteSpace(Slot1AmmoItemId) ? Slot1AmmoItemId : _config.AmmoItemId;
                FirearmAttachments = Slot1Attachments;
            }
            else
            {
                HasFirearm = false;
                FirearmWeaponId = string.Empty;
                AmmoItemId = _config.AmmoItemId;
                FirearmAttachments = WeaponAttachmentFlags.None;
            }
        }

        internal void EnsureBackpackAmmoAtLeast(string ammoItemId, int minimumCount)
        {
            if (string.IsNullOrWhiteSpace(ammoItemId) || minimumCount <= 0)
            {
                return;
            }

            int current = BackpackGrid.GetCount(ammoItemId);
            if (current < minimumCount)
            {
                BackpackGrid.TryAutoAdd(ammoItemId, minimumCount - current, _config);
                SyncLegacyMirrors();
            }
        }

        public bool TryAddInitialBackpackItem(string itemId, int quantity)
        {
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return false;
            }

            if (!BackpackGrid.TryAutoAdd(itemId, quantity, _config))
            {
                return false;
            }

            SyncLegacyMirrors();
            return true;
        }

        private bool IsRaidOnlyItem(string itemId)
        {
            return _config.TryGetItem(itemId, out ItemDefinition def) && def.IsRaidOnlyItem;
        }

        public bool TryAddInitialSecureItem(string itemId, int quantity)
        {
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0 || IsRaidOnlyItem(itemId))
            {
                return false;
            }

            if (!SecureGrid.TryAutoAdd(itemId, quantity, _config))
            {
                return false;
            }

            SyncLegacyMirrors();
            return true;
        }

        public bool TryAddFoundLoot(
            string itemId,
            int quantity,
            bool preferSecureContainer,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return false;
            }

            bool allowSecure = preferSecureContainer && !IsRaidOnlyItem(itemId);
            if (allowSecure && SecureGrid.TryAutoAdd(itemId, quantity, _config, attachments))
            {
                FoundLootUnits += quantity;
                SyncLegacyMirrors();
                return true;
            }

            if (BackpackGrid.TryAutoAdd(itemId, quantity, _config, attachments))
            {
                FoundLootUnits += quantity;
                SyncLegacyMirrors();
                return true;
            }

            return false;
        }

        public bool TryDropItemWithAttachments(
            string itemId,
            int quantity,
            WeaponAttachmentFlags preferredAttachments,
            out WeaponAttachmentFlags removedAttachments)
        {
            removedAttachments = WeaponAttachmentFlags.None;
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return false;
            }

            if (BackpackGrid.TryRemoveByItemIdWithAttachments(itemId, quantity, preferredAttachments, out removedAttachments))
            {
                SyncLegacyMirrors();
                return true;
            }

            if (SecureGrid.TryRemoveByItemIdWithAttachments(itemId, quantity, preferredAttachments, out removedAttachments))
            {
                SyncLegacyMirrors();
                return true;
            }

            return false;
        }

        public bool TryConsumeItemFromAnyContainer(string itemId, int quantity)
        {
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return false;
            }

            if (GetTotalCount(itemId) < quantity)
            {
                return false;
            }

            int fromBackpack = BackpackGrid.RemoveUpToByItemId(itemId, quantity);
            int remaining = quantity - fromBackpack;
            if (remaining > 0)
            {
                SecureGrid.RemoveUpToByItemId(itemId, remaining);
            }

            SyncLegacyMirrors();
            return true;
        }

        public bool TryConsumeInstance(string instanceId, bool fromSecureContainer, int quantity = 1)
        {
            InventoryGrid grid = fromSecureContainer ? SecureGrid : BackpackGrid;
            if (!grid.TryRemoveInstance(instanceId, quantity, out _))
            {
                return false;
            }

            SyncLegacyMirrors();
            return true;
        }

        public bool TryDropInstance(string instanceId, bool fromSecureContainer, out GridItemPlacement dropped)
        {
            dropped = null;
            InventoryGrid grid = fromSecureContainer ? SecureGrid : BackpackGrid;
            GridItemPlacement existing = grid.FindByInstanceId(instanceId);
            if (existing == null)
            {
                return false;
            }

            if (!grid.TryRemoveInstance(instanceId, existing.Quantity, out dropped))
            {
                return false;
            }

            SyncLegacyMirrors();
            return true;
        }

        /// <summary>
        /// BUG-065: Atomically splits a stack within Backpack or Secure Container (or across grids via Ctrl+Drag).
        /// </summary>
        public bool TrySplitInGrid(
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
                InventoryGrid grid = inSecureContainer ? SecureGrid : BackpackGrid;
                if (!grid.TrySplitStack(instanceId, _config, out splitStack, explicitSplitQuantity, targetX, targetY, targetRotated))
                {
                    return false;
                }

                SyncLegacyMirrors();
                return true;
            }

            InventoryGrid sourceGrid = inSecureContainer ? SecureGrid : BackpackGrid;
            InventoryGrid destGrid = destSecure ? SecureGrid : BackpackGrid;
            GridItemPlacement source = sourceGrid.FindByInstanceId(instanceId);
            if (source == null || source.Quantity < 2)
            {
                return false;
            }

            int moveQty = explicitSplitQuantity.HasValue
                ? Math.Clamp(explicitSplitQuantity.Value, 1, source.Quantity - 1)
                : Math.Max(1, source.Quantity / 2);

            if (destSecure && (IsRaidOnlyItem(source.ItemId) || destGrid.EntryCount >= destGrid.MaxEntries))
            {
                return false;
            }

            if (destGrid.IsListMode)
            {
                if (!destGrid.TryPlaceNew(source.ItemId, moveQty, 0, 0, false, _config, out splitStack))
                {
                    return false;
                }

                source.Quantity -= moveQty;
                SyncLegacyMirrors();
                return true;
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
            SyncLegacyMirrors();
            return true;
        }

        /// <summary>
        /// Issue #210/#212: Clamps an <see cref="ActiveWeaponSlot"/> network index (0=Melee, 1=Firearm, 2=Unarmed)
        /// against equipped weapon categories (<see cref="HasMeleeWeapon"/> / <see cref="HasFirearm"/>) rather than
        /// physical Slot 1/Slot 2 indices, so a Firearm in Slot 1 with empty Slot 2 keeps slot 1 valid.
        /// </summary>
        public byte ClampActiveWeaponSlotIndex(byte requestedActiveWeaponSlot)
        {
            byte normalized = requestedActiveWeaponSlot <= 2 ? requestedActiveWeaponSlot : (byte)0;
            if (normalized == 1 && !HasFirearm)
            {
                return HasMeleeWeapon ? (byte)0 : (byte)2;
            }

            if (normalized == 0 && !HasMeleeWeapon)
            {
                return HasFirearm ? (byte)1 : (byte)2;
            }

            return normalized;
        }

        /// <summary>
        /// Resolves the target slot and displaced firearm's ammo item id for an auto-equip operation
        /// before mutating slots (prevents dual-firearm caliber cross-contamination).
        /// </summary>
        public string ResolveAutoEquipPreviousAmmoItemId(
            string instanceId,
            bool fromSecureContainer,
            int? preferredActiveSlotIndex,
            out int resolvedSlotIndex)
        {
            resolvedSlotIndex = -1;
            if (string.IsNullOrWhiteSpace(instanceId))
            {
                return string.Empty;
            }

            InventoryGrid sourceGrid = fromSecureContainer ? SecureGrid : BackpackGrid;
            GridItemPlacement target = sourceGrid.FindByInstanceId(instanceId);
            if (target == null || !_config.TryGetItem(target.ItemId, out ItemDefinition targetDef) ||
                (targetDef.Category != ItemCategory.MeleeWeapon && targetDef.Category != ItemCategory.Firearm))
            {
                return string.Empty;
            }

            bool isFirearm = targetDef.Category == ItemCategory.Firearm;
            resolvedSlotIndex = ResolveAutoEquipSlotIndex(isFirearm, preferredActiveSlotIndex);
            return IsSlotFirearm(resolvedSlotIndex) ? GetAmmoItemIdInSlot(resolvedSlotIndex) : string.Empty;
        }

        /// <summary>
        /// Issue #210: Resolves the target weapon slot index for auto-equip ("AUSRÜSTEN").
        /// Always fills an empty slot first (Slot 1, then Slot 2) before replacing an occupied slot.
        /// When both slots are occupied, prefers the active slot if it matches the weapon category,
        /// otherwise the matching-category slot (Firearm: Slot 2 -> Slot 1; Melee: Slot 1 -> Slot 2),
        /// falling back to the active slot (0/1) or Slot 1 (0).
        /// </summary>
        public int ResolveAutoEquipSlotIndex(bool isFirearm, int? preferredActiveSlotIndex = null)
        {
            if (!HasSlot1Weapon)
            {
                return 0;
            }

            if (!HasSlot2Weapon)
            {
                return 1;
            }

            bool hasValidPreferred = preferredActiveSlotIndex == 0 || preferredActiveSlotIndex == 1;
            if (isFirearm)
            {
                if (hasValidPreferred && IsSlotFirearm(preferredActiveSlotIndex.Value))
                {
                    return preferredActiveSlotIndex.Value;
                }

                if (Slot2IsFirearm) return 1;
                if (Slot1IsFirearm) return 0;
                return hasValidPreferred ? preferredActiveSlotIndex.Value : 0;
            }

            if (hasValidPreferred && !IsSlotFirearm(preferredActiveSlotIndex.Value))
            {
                return preferredActiveSlotIndex.Value;
            }

            if (!Slot1IsFirearm) return 0;
            if (!Slot2IsFirearm) return 1;
            return hasValidPreferred ? preferredActiveSlotIndex.Value : 0;
        }

        /// <summary>
        /// Atomically equips a MeleeWeapon or Firearm from the Backpack or Secure grid into the next free
        /// weapon slot (Slot 1, then Slot 2) or replaces an occupied slot losslessly (Issue #210).
        /// Always delegates to <see cref="TryEquipWeaponFromGridToSlot"/> so the displaced weapon and its exact
        /// <see cref="WeaponAttachmentFlags"/> are never dropped/lost.
        /// </summary>
        public WeaponEquipSwapResult TryEquipWeaponFromGrid(
            string instanceId,
            bool fromSecureContainer,
            WeaponCatalogConfig weaponCatalog,
            out GridItemPlacement overflowDroppedPreviousWeapon,
            int? currentTotalAmmoForPreviousFirearm = null,
            bool allowOverflowPreviousWeaponDrop = false,
            int? preferredActiveSlotIndex = null)
        {
            overflowDroppedPreviousWeapon = null;
            InventoryGrid sourceGrid = fromSecureContainer ? SecureGrid : BackpackGrid;
            GridItemPlacement target = sourceGrid.FindByInstanceId(instanceId);
            if (target == null)
            {
                return new WeaponEquipSwapResult(false, ActiveWeaponSlot.Unarmed, string.Empty, string.Empty, AmmoItemId, AmmoItemId, FirearmAttachments, WeaponAttachmentFlags.None, false, "Waffe nicht im Inventar gefunden.");
            }

            if (!_config.TryGetItem(target.ItemId, out ItemDefinition targetDef) ||
                (targetDef.Category != ItemCategory.MeleeWeapon && targetDef.Category != ItemCategory.Firearm))
            {
                return new WeaponEquipSwapResult(false, ActiveWeaponSlot.Unarmed, string.Empty, string.Empty, AmmoItemId, AmmoItemId, FirearmAttachments, WeaponAttachmentFlags.None, false, "Gegenstand ist keine ausrüstbare Waffe.");
            }

            bool isFirearm = targetDef.Category == ItemCategory.Firearm;
            ActiveWeaponSlot targetSlot = isFirearm ? ActiveWeaponSlot.Firearm : ActiveWeaponSlot.Melee;
            int destSlot = ResolveAutoEquipSlotIndex(isFirearm, preferredActiveSlotIndex);

            string existingId = GetWeaponIdInSlot(destSlot);
            WeaponAttachmentFlags existingAtt = GetAttachmentsInSlot(destSlot);
            if (!string.IsNullOrEmpty(existingId) &&
                string.Equals(existingId, target.ItemId, StringComparison.Ordinal) &&
                existingAtt == (isFirearm ? target.Attachments : WeaponAttachmentFlags.None))
            {
                return new WeaponEquipSwapResult(false, targetSlot, target.ItemId, existingId, AmmoItemId, AmmoItemId, existingAtt, WeaponAttachmentFlags.None, false, "Diese Waffe ist bereits ausgerüstet.", destSlot);
            }

            return TryEquipWeaponFromGridToSlot(
                destSlot,
                instanceId,
                fromSecureContainer,
                weaponCatalog,
                out overflowDroppedPreviousWeapon,
                currentTotalAmmoForPreviousFirearm,
                allowOverflowPreviousWeaponDrop);
        }

        /// <summary>
        /// Issue #199 &amp; #210: Atomically equips ANY weapon (melee or firearm) into general Slot 1 (slotIndex=0) or Slot 2 (slotIndex=1).
        /// Preserves the displaced weapon and its exact <see cref="WeaponAttachmentFlags"/> in Backpack (or Secure fallback),
        /// or emits it as an overflow World-Drop when <paramref name="allowOverflowPreviousWeaponDrop"/> is true.
        /// </summary>
        public WeaponEquipSwapResult TryEquipWeaponFromGridToSlot(
            int slotIndex,
            string instanceId,
            bool fromSecureContainer,
            WeaponCatalogConfig weaponCatalog,
            out GridItemPlacement overflowDroppedPreviousWeapon,
            int? currentTotalAmmoForPreviousFirearm = null,
            bool allowOverflowPreviousWeaponDrop = false)
        {
            overflowDroppedPreviousWeapon = null;
            if (slotIndex != 0 && slotIndex != 1)
            {
                return new WeaponEquipSwapResult(false, ActiveWeaponSlot.Unarmed, string.Empty, string.Empty, AmmoItemId, AmmoItemId, WeaponAttachmentFlags.None, WeaponAttachmentFlags.None, false, "Ungültiger Waffenslot.");
            }

            InventoryGrid sourceGrid = fromSecureContainer ? SecureGrid : BackpackGrid;
            GridItemPlacement target = sourceGrid.FindByInstanceId(instanceId);
            if (target == null)
            {
                return new WeaponEquipSwapResult(false, ActiveWeaponSlot.Unarmed, string.Empty, string.Empty, AmmoItemId, AmmoItemId, WeaponAttachmentFlags.None, WeaponAttachmentFlags.None, false, "Waffe nicht im Inventar gefunden.");
            }

            if (!_config.TryGetItem(target.ItemId, out ItemDefinition targetDef) ||
                (targetDef.Category != ItemCategory.MeleeWeapon && targetDef.Category != ItemCategory.Firearm))
            {
                return new WeaponEquipSwapResult(false, ActiveWeaponSlot.Unarmed, string.Empty, string.Empty, AmmoItemId, AmmoItemId, WeaponAttachmentFlags.None, WeaponAttachmentFlags.None, false, "Gegenstand ist keine ausrüstbare Waffe.");
            }

            WeaponCatalogConfig catalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            bool newIsFirearm = targetDef.Category == ItemCategory.Firearm;
            ActiveWeaponSlot newWeaponCatSlot = newIsFirearm ? ActiveWeaponSlot.Firearm : ActiveWeaponSlot.Melee;

            string newWeaponId = target.ItemId;
            string oldWeaponId = GetWeaponIdInSlot(slotIndex);
            bool oldIsFirearm = IsSlotFirearm(slotIndex);
            string oldAmmoId = GetAmmoItemIdInSlot(slotIndex);
            WeaponAttachmentFlags oldAttachments = GetAttachmentsInSlot(slotIndex);

            List<GridPlacementSaveData> bpSnapshot = BackpackGrid.ExportPlacements();
            List<GridPlacementSaveData> secSnapshot = SecureGrid.ExportPlacements();
            int freedX = target.X;
            int freedY = target.Y;
            bool freedRot = target.IsRotated;
            WeaponAttachmentFlags targetBoundAttachments = target.Attachments;

            if (oldIsFirearm && currentTotalAmmoForPreviousFirearm.HasValue && !string.IsNullOrWhiteSpace(oldAmmoId))
            {
                SyncAmmoCount(oldAmmoId, Math.Max(0, currentTotalAmmoForPreviousFirearm.Value));
            }

            if (!sourceGrid.TryRemoveInstance(instanceId, 1, out _))
            {
                RestoreGridsFromSnapshot(bpSnapshot, secSnapshot);
                return new WeaponEquipSwapResult(false, newWeaponCatSlot, string.Empty, oldWeaponId, oldAmmoId, oldAmmoId, oldAttachments, WeaponAttachmentFlags.None, false, "Waffe konnte nicht aus dem Raster entnommen werden.");
            }

            string newAmmoId = string.Empty;
            WeaponAttachmentFlags newAttachments = WeaponAttachmentFlags.None;
            if (newIsFirearm)
            {
                WeaponAttachmentFlags supportedMask = ~WeaponAttachmentFlags.None;
                if (catalog.TryGetWeapon(newWeaponId, out WeaponDefinition newFirearmDef))
                {
                    supportedMask = newFirearmDef.SupportedAttachments;
                    newAmmoId = !string.IsNullOrWhiteSpace(newFirearmDef.AmmoItemId) ? newFirearmDef.AmmoItemId : _config.AmmoItemId;
                }
                else
                {
                    newAmmoId = _config.AmmoItemId;
                }

                newAttachments = targetBoundAttachments & supportedMask;
            }

            WeaponAttachmentFlags prevWeaponBoundAttachments = oldIsFirearm ? oldAttachments : WeaponAttachmentFlags.None;
            bool prevPlacedInGrid = true;
            if (!string.IsNullOrEmpty(oldWeaponId))
            {
                bool placed = !fromSecureContainer
                    ? (BackpackGrid.IsListMode
                        ? BackpackGrid.TryAutoAdd(oldWeaponId, 1, _config, prevWeaponBoundAttachments)
                        : (BackpackGrid.TryPlaceNew(oldWeaponId, 1, freedX, freedY, freedRot, _config, out _, prevWeaponBoundAttachments) ||
                           BackpackGrid.TryPlaceNew(oldWeaponId, 1, freedX, freedY, !freedRot, _config, out _, prevWeaponBoundAttachments) ||
                           BackpackGrid.TryAutoAdd(oldWeaponId, 1, _config, prevWeaponBoundAttachments)))
                    : (BackpackGrid.TryAutoAdd(oldWeaponId, 1, _config, prevWeaponBoundAttachments) ||
                       (SecureGrid.CanAutoAdd(oldWeaponId, 1, _config, prevWeaponBoundAttachments) &&
                        (SecureGrid.IsListMode
                            ? SecureGrid.TryAutoAdd(oldWeaponId, 1, _config, prevWeaponBoundAttachments)
                            : (SecureGrid.TryPlaceNew(oldWeaponId, 1, freedX, freedY, freedRot, _config, out _, prevWeaponBoundAttachments) ||
                               SecureGrid.TryPlaceNew(oldWeaponId, 1, freedX, freedY, !freedRot, _config, out _, prevWeaponBoundAttachments) ||
                               SecureGrid.TryAutoAdd(oldWeaponId, 1, _config, prevWeaponBoundAttachments)))));

                if (!placed)
                {
                    if (!allowOverflowPreviousWeaponDrop)
                    {
                        RestoreGridsFromSnapshot(bpSnapshot, secSnapshot);
                        return new WeaponEquipSwapResult(false, newWeaponCatSlot, string.Empty, oldWeaponId, oldAmmoId, oldAmmoId, oldAttachments, WeaponAttachmentFlags.None, false, "Kein Platz im Rucksack für die bisherige Waffe.");
                    }

                    prevPlacedInGrid = false;
                    int ow = _config.TryGetItem(oldWeaponId, out ItemDefinition oldDef) ? oldDef.GridWidth : 1;
                    int oh = oldDef != null ? oldDef.GridHeight : 1;
                    overflowDroppedPreviousWeapon = new GridItemPlacement("swap_drop_" + oldWeaponId, oldWeaponId, 1, 0, 0, ow, oh, false, prevWeaponBoundAttachments);
                }
            }

            AssignSlotInternal(slotIndex, newWeaponId, newAmmoId, newAttachments, catalog);
            SyncLegacyWeaponMirrors();

            string newName = _config.GetDisplayName(newWeaponId);
            string feedback = string.IsNullOrEmpty(oldWeaponId)
                ? $"Slot {slotIndex + 1}: {newName} ausgerüstet."
                : (prevPlacedInGrid
                    ? $"Slot {slotIndex + 1}: {newName} ({_config.GetDisplayName(oldWeaponId)} im Rucksack)."
                    : $"Slot {slotIndex + 1}: {newName} ({_config.GetDisplayName(oldWeaponId)} vor dir abgelegt).");

            return new WeaponEquipSwapResult(true, newWeaponCatSlot, newWeaponId, oldWeaponId, newAmmoId, oldAmmoId, newAttachments, WeaponAttachmentFlags.None, prevPlacedInGrid, feedback, slotIndex);
        }

        /// <summary>
        /// Issue #212: Atomically unequips Slot 1 (slotIndex=0) or Slot 2 (slotIndex=1) into Backpack or Secure Container,
        /// preserving exact <see cref="WeaponAttachmentFlags"/>. Never destroys a weapon on failure/full Secure Container.
        /// </summary>
        public WeaponEquipSwapResult TryUnequipWeaponSlotToGrid(
            int slotIndex,
            bool toSecureContainer,
            int? currentTotalAmmoForFirearm = null,
            WeaponCatalogConfig weaponCatalog = null)
        {
            if (slotIndex != 0 && slotIndex != 1)
            {
                return new WeaponEquipSwapResult(false, ActiveWeaponSlot.Unarmed, string.Empty, string.Empty, string.Empty, string.Empty, WeaponAttachmentFlags.None, WeaponAttachmentFlags.None, false, "Ungültiger Waffenslot.");
            }

            string oldWeaponId = GetWeaponIdInSlot(slotIndex);
            if (string.IsNullOrEmpty(oldWeaponId))
            {
                return new WeaponEquipSwapResult(false, ActiveWeaponSlot.Unarmed, string.Empty, string.Empty, string.Empty, string.Empty, WeaponAttachmentFlags.None, WeaponAttachmentFlags.None, false, "Waffen-Slot ist leer.");
            }

            bool oldIsFirearm = IsSlotFirearm(slotIndex);
            string oldAmmoId = GetAmmoItemIdInSlot(slotIndex);
            WeaponAttachmentFlags oldAttachments = oldIsFirearm ? GetAttachmentsInSlot(slotIndex) : WeaponAttachmentFlags.None;

            if (toSecureContainer && IsRaidOnlyItem(oldWeaponId))
            {
                return new WeaponEquipSwapResult(false, oldIsFirearm ? ActiveWeaponSlot.Firearm : ActiveWeaponSlot.Melee, string.Empty, oldWeaponId, string.Empty, oldAmmoId, WeaponAttachmentFlags.None, WeaponAttachmentFlags.None, false, "Nur In-Raid — kann nicht im Secure Container verstaut werden!", slotIndex);
            }

            InventoryGrid destGrid = toSecureContainer ? SecureGrid : BackpackGrid;
            if (!destGrid.CanAutoAdd(oldWeaponId, 1, _config, oldAttachments))
            {
                string fullMsg = toSecureContainer
                    ? $"Secure Container voll (max. {SecureGrid.MaxEntries} Items)!"
                    : "Kein Platz im Rucksack für diese Waffe.";
                return new WeaponEquipSwapResult(false, oldIsFirearm ? ActiveWeaponSlot.Firearm : ActiveWeaponSlot.Melee, string.Empty, oldWeaponId, string.Empty, oldAmmoId, WeaponAttachmentFlags.None, WeaponAttachmentFlags.None, false, fullMsg, slotIndex);
            }

            List<GridPlacementSaveData> bpSnapshot = BackpackGrid.ExportPlacements();
            List<GridPlacementSaveData> secSnapshot = SecureGrid.ExportPlacements();

            if (oldIsFirearm && currentTotalAmmoForFirearm.HasValue && !string.IsNullOrWhiteSpace(oldAmmoId))
            {
                SyncAmmoCount(oldAmmoId, Math.Max(0, currentTotalAmmoForFirearm.Value));
            }

            if (!destGrid.TryAutoAdd(oldWeaponId, 1, _config, oldAttachments))
            {
                RestoreGridsFromSnapshot(bpSnapshot, secSnapshot);
                string fullMsg = toSecureContainer
                    ? $"Secure Container voll (max. {SecureGrid.MaxEntries} Items)!"
                    : "Kein Platz im Rucksack für diese Waffe.";
                return new WeaponEquipSwapResult(false, oldIsFirearm ? ActiveWeaponSlot.Firearm : ActiveWeaponSlot.Melee, string.Empty, oldWeaponId, string.Empty, oldAmmoId, WeaponAttachmentFlags.None, WeaponAttachmentFlags.None, false, fullMsg, slotIndex);
            }

            AssignSlotInternal(slotIndex, string.Empty, string.Empty, WeaponAttachmentFlags.None, weaponCatalog);
            SyncLegacyWeaponMirrors();
            SyncLegacyMirrors();

            string oldName = _config.GetDisplayName(oldWeaponId);
            string destLabel = toSecureContainer ? "Secure Container" : "Rucksack";
            return new WeaponEquipSwapResult(
                true,
                ActiveWeaponSlot.Unarmed,
                string.Empty,
                oldWeaponId,
                string.Empty,
                oldAmmoId,
                WeaponAttachmentFlags.None,
                WeaponAttachmentFlags.None,
                true,
                $"Slot {slotIndex + 1}: {oldName} in {destLabel} gelegt.",
                slotIndex);
        }

        /// <summary>
        /// Issue #212: Removes the weapon directly from Slot 1 or Slot 2 for world-dropping, preserving its exact
        /// <see cref="WeaponAttachmentFlags"/>. Reconciles remaining firearm ammo into BackpackGrid first.
        /// </summary>
        public bool TryDropWeaponFromSlot(
            int slotIndex,
            out GridItemPlacement droppedWeapon,
            int? currentTotalAmmoForFirearm = null,
            WeaponCatalogConfig weaponCatalog = null)
        {
            droppedWeapon = null;
            if (slotIndex != 0 && slotIndex != 1)
            {
                return false;
            }

            string oldWeaponId = GetWeaponIdInSlot(slotIndex);
            if (string.IsNullOrEmpty(oldWeaponId))
            {
                return false;
            }

            bool oldIsFirearm = IsSlotFirearm(slotIndex);
            string oldAmmoId = GetAmmoItemIdInSlot(slotIndex);
            WeaponAttachmentFlags oldAttachments = oldIsFirearm ? GetAttachmentsInSlot(slotIndex) : WeaponAttachmentFlags.None;

            if (oldIsFirearm && currentTotalAmmoForFirearm.HasValue && !string.IsNullOrWhiteSpace(oldAmmoId))
            {
                SyncAmmoCount(oldAmmoId, Math.Max(0, currentTotalAmmoForFirearm.Value));
            }

            int ow = _config.TryGetItem(oldWeaponId, out ItemDefinition oldDef) ? oldDef.GridWidth : 1;
            int oh = oldDef != null ? oldDef.GridHeight : 1;
            droppedWeapon = new GridItemPlacement("slot_drop_" + oldWeaponId, oldWeaponId, 1, 0, 0, ow, oh, false, oldAttachments);

            AssignSlotInternal(slotIndex, string.Empty, string.Empty, WeaponAttachmentFlags.None, weaponCatalog);
            SyncLegacyWeaponMirrors();
            SyncLegacyMirrors();
            return true;
        }

        /// <summary>
        /// Issue #212: Swaps or moves weapons between Slot 1 (index 0) and Slot 2 (index 1),
        /// preserving both weapons' exact ammo IDs and <see cref="WeaponAttachmentFlags"/>.
        /// </summary>
        public bool TrySwapWeaponSlots(out string feedbackDe, WeaponCatalogConfig weaponCatalog = null)
        {
            feedbackDe = string.Empty;
            if (!HasSlot1Weapon && !HasSlot2Weapon)
            {
                feedbackDe = "Keine ausgerüsteten Waffen zum Tauschen.";
                return false;
            }

            string id1 = Slot1WeaponId;
            string ammo1 = Slot1AmmoItemId;
            WeaponAttachmentFlags att1 = Slot1IsFirearm ? Slot1Attachments : WeaponAttachmentFlags.None;

            string id2 = Slot2WeaponId;
            string ammo2 = Slot2AmmoItemId;
            WeaponAttachmentFlags att2 = Slot2IsFirearm ? Slot2Attachments : WeaponAttachmentFlags.None;

            AssignSlotInternal(0, id2, ammo2, att2, weaponCatalog);
            AssignSlotInternal(1, id1, ammo1, att1, weaponCatalog);
            SyncLegacyWeaponMirrors();

            if (!string.IsNullOrEmpty(id1) && !string.IsNullOrEmpty(id2))
            {
                feedbackDe = $"Waffen-Slots getauscht: {_config.GetDisplayName(id2)} ↔ {_config.GetDisplayName(id1)}.";
            }
            else if (!string.IsNullOrEmpty(id1))
            {
                feedbackDe = $"{_config.GetDisplayName(id1)} in Slot 2 verschoben.";
            }
            else
            {
                feedbackDe = $"{_config.GetDisplayName(id2)} in Slot 1 verschoben.";
            }

            return true;
        }

        private void RestoreGridsFromSnapshot(
            List<GridPlacementSaveData> backpackSnapshot,
            List<GridPlacementSaveData> secureSnapshot)
        {
            BackpackGrid.ImportPlacements(backpackSnapshot, null, _config);
            SecureGrid.ImportPlacements(secureSnapshot, null, _config);
            SyncLegacyMirrors();
        }

        public bool TryMoveInGrid(bool inSecureContainer, string instanceId, int targetX, int targetY, bool targetRotated)
        {
            InventoryGrid grid = inSecureContainer ? SecureGrid : BackpackGrid;
            if (!grid.TryMove(instanceId, targetX, targetY, targetRotated, _config))
            {
                return false;
            }

            SyncLegacyMirrors();
            return true;
        }

        public bool TryRotateInGrid(bool inSecureContainer, string instanceId)
        {
            InventoryGrid grid = inSecureContainer ? SecureGrid : BackpackGrid;
            if (!grid.TryRotateInPlace(instanceId, _config))
            {
                return false;
            }

            SyncLegacyMirrors();
            return true;
        }

        public bool TryTransferBetweenGrids(
            string instanceId,
            bool fromSecureContainer,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null)
        {
            InventoryGrid source = fromSecureContainer ? SecureGrid : BackpackGrid;
            InventoryGrid dest = fromSecureContainer ? BackpackGrid : SecureGrid;

            if (!fromSecureContainer)
            {
                GridItemPlacement candidate = source.FindByInstanceId(instanceId);
                if (candidate == null ||
                    IsRaidOnlyItem(candidate.ItemId) ||
                    !SecureGrid.CanAutoAdd(candidate.ItemId, candidate.Quantity, _config, candidate.Attachments))
                {
                    return false;
                }
            }

            if (!InventoryGrid.TryTransfer(source, instanceId, dest, _config, targetX, targetY, targetRotated))
            {
                return false;
            }

            SyncLegacyMirrors();
            return true;
        }

        public void SyncAmmoCount(string ammoItemId, int remainingAmmo)
        {
            if (string.IsNullOrWhiteSpace(ammoItemId))
            {
                return;
            }

            int clamped = Math.Max(0, remainingAmmo);
            int currentInBackpack = BackpackGrid.GetCount(ammoItemId);
            int delta = clamped - currentInBackpack;
            if (delta < 0)
            {
                BackpackGrid.RemoveUpToByItemId(ammoItemId, -delta);
            }
            else if (delta > 0)
            {
                BackpackGrid.TryAutoAdd(ammoItemId, delta, _config);
            }

            SyncLegacyMirrors();
        }

        public int GetTotalCount(string itemId)
        {
            return BackpackGrid.GetCount(itemId) + SecureGrid.GetCount(itemId);
        }

        public float ComputeTotalCarriedWeightKg(ItemsAndLoadoutsConfig configOverride = null, WeaponCatalogConfig weaponCatalog = null)
        {
            ItemsAndLoadoutsConfig cfg = configOverride ?? _config;
            float total = cfg.BaseGearWeightKg;
            WeaponCatalogConfig catalog = null;
            AddCarriedSlotWeight(HasSlot1Weapon, Slot1WeaponId, Slot1IsFirearm ? Slot1Attachments : WeaponAttachmentFlags.None, cfg, ref catalog, weaponCatalog, ref total);
            AddCarriedSlotWeight(HasSlot2Weapon, Slot2WeaponId, Slot2IsFirearm ? Slot2Attachments : WeaponAttachmentFlags.None, cfg, ref catalog, weaponCatalog, ref total);

            total += BackpackGrid.ComputeTotalWeightKg(cfg, weaponCatalog);
            total += SecureGrid.ComputeTotalWeightKg(cfg, weaponCatalog);
            return Math.Max(0f, total);
        }

        private static void AddCarriedSlotWeight(
            bool hasWeapon,
            string weaponId,
            WeaponAttachmentFlags attachments,
            ItemsAndLoadoutsConfig cfg,
            ref WeaponCatalogConfig lazyCatalog,
            WeaponCatalogConfig overrideCatalog,
            ref float total)
        {
            if (!hasWeapon) return;
            total += cfg.GetUnitWeightKg(weaponId);
            if (attachments != WeaponAttachmentFlags.None)
            {
                lazyCatalog ??= overrideCatalog ?? WeaponCatalogConfig.Default();
                total += lazyCatalog.GetAttachmentWeightKg(attachments, cfg);
            }
        }

        public List<ItemStack> BuildAllCarriedAndEquipmentStacks(bool includeAttachedMods = true, WeaponCatalogConfig weaponCatalog = null)
        {
            WeaponCatalogConfig catalog = includeAttachedMods ? (weaponCatalog ?? WeaponCatalogConfig.Default()) : null;
            var merged = new InventoryContainer();
            for (int s = 0; s < 2; s++)
            {
                string wid = GetWeaponIdInSlot(s);
                if (string.IsNullOrEmpty(wid)) continue;
                merged.TryAdd(wid, 1);
                WeaponAttachmentFlags att = GetAttachmentsInSlot(s);
                if (includeAttachedMods && att != WeaponAttachmentFlags.None)
                {
                    List<string> modIds = catalog.ExpandAttachmentItemIds(att);
                    for (int i = 0; i < modIds.Count; i++)
                    {
                        merged.TryAdd(modIds[i], 1);
                    }
                }
            }

            for (int i = 0; i < BackpackGrid.Placements.Count; i++)
            {
                GridItemPlacement p = BackpackGrid.Placements[i];
                merged.TryAdd(p.ItemId, p.Quantity);
                if (includeAttachedMods && p.Attachments != WeaponAttachmentFlags.None)
                {
                    List<string> modIds = catalog.ExpandAttachmentItemIds(p.Attachments);
                    for (int j = 0; j < modIds.Count; j++)
                    {
                        merged.TryAdd(modIds[j], 1);
                    }
                }
            }

            return merged.ToSortedList();
        }

        public void SyncLegacyMirrors()
        {
            CarriedItems.Clear();
            List<ItemStack> backpackStacks = BackpackGrid.ToSortedAggregatedStacks();
            for (int i = 0; i < backpackStacks.Count; i++)
            {
                CarriedItems.TryAdd(backpackStacks[i].ItemId, backpackStacks[i].Quantity);
            }

            SecureContainer.Clear();
            List<ItemStack> secureStacks = SecureGrid.ToSortedAggregatedStacks();
            for (int i = 0; i < secureStacks.Count; i++)
            {
                SecureContainer.TryAdd(secureStacks[i].ItemId, secureStacks[i].Quantity);
            }
        }
    }

    public sealed class RaidSummarySnapshot
    {
        public const int DefaultXpPerLevel = 650;

        public RaidOutcome Outcome { get; }
        public bool Survived { get; }
        public bool ExtractedInfected { get; }
        public int XpGained { get; }
        public int EarnedXp => XpGained;
        public int TotalXpAfter { get; }
        public int CreditsGained { get; }
        public int EarnedCredits => CreditsGained;
        public int TotalCreditsAfter { get; }
        public double RaidDurationSeconds { get; }
        public int Kills { get; }
        public int TotalKills => Kills;
        public int ZombieKills { get; }
        public int RaiderKills { get; }
        public int HeadshotKills { get; }
        public float HeadshotRatePercent => Kills > 0 ? Math.Clamp((HeadshotKills * 100f) / Kills, 0f, 100f) : 0f;
        public int LootedItemCount { get; }
        public int PlayerLevelBefore { get; }
        public int PlayerLevelAfter { get; }
        public int XpRequiredForCurrentLevel { get; }
        public int XpPerLevel => XpRequiredForCurrentLevel;
        public int XpInCurrentLevel { get; }
        public int XpToNextLevel { get; }
        public float LevelProgress01 { get; }
        public bool LeveledUp { get; }
        public int SkillPointsGained { get; }
        public bool IsMaxLevel { get; }
        public IReadOnlyList<ItemStack> RetainedToStash { get; }
        public IReadOnlyList<ItemStack> SavedBySecureContainer { get; }
        public IReadOnlyList<ItemStack> LostOnDeath { get; }
        public bool IsNightRaid { get; }
        public float NightXpMultiplier { get; }
        public int NightBonusXp { get; }
        public IReadOnlyList<RaidContractProgressSummaryEntry> ContractProgressSummaries { get; }

        public RaidSummarySnapshot(
            RaidOutcome outcome,
            bool survived,
            bool extractedInfected,
            int xpGained,
            int totalXpAfter,
            int creditsGained,
            int totalCreditsAfter,
            double raidDurationSeconds,
            int kills,
            IReadOnlyList<ItemStack> retainedToStash,
            IReadOnlyList<ItemStack> savedBySecureContainer,
            IReadOnlyList<ItemStack> lostOnDeath)
            : this(
                outcome,
                survived,
                extractedInfected,
                xpGained,
                totalXpAfter,
                creditsGained,
                totalCreditsAfter,
                raidDurationSeconds,
                kills,
                retainedToStash,
                savedBySecureContainer,
                lostOnDeath,
                zombieKills: 0,
                raiderKills: 0,
                headshotKills: 0,
                lootedItemCount: 0,
                xpPerLevel: DefaultXpPerLevel,
                xpBeforeOverride: null,
                levelCurve: null)
        {
        }

        public RaidSummarySnapshot(
            RaidOutcome outcome,
            bool survived,
            bool extractedInfected,
            int xpGained,
            int totalXpAfter,
            int creditsGained,
            int totalCreditsAfter,
            double raidDurationSeconds,
            int kills,
            IReadOnlyList<ItemStack> retainedToStash,
            IReadOnlyList<ItemStack> savedBySecureContainer,
            IReadOnlyList<ItemStack> lostOnDeath,
            int zombieKills,
            int raiderKills,
            int headshotKills,
            int lootedItemCount,
            int xpPerLevel = DefaultXpPerLevel,
            int? xpBeforeOverride = null,
            PlayerLevelCurve levelCurve = null,
            bool isNightRaid = false,
            float nightXpMultiplier = 1.0f,
            int nightBonusXp = 0,
            IReadOnlyList<RaidContractProgressSummaryEntry> contractProgressSummaries = null)
        {
            Outcome = outcome;
            Survived = survived;
            ExtractedInfected = extractedInfected;
            XpGained = Math.Max(0, xpGained);
            TotalXpAfter = Math.Max(0, totalXpAfter);
            CreditsGained = Math.Max(0, creditsGained);
            TotalCreditsAfter = Math.Max(0, totalCreditsAfter);
            RaidDurationSeconds = Math.Max(0.0, raidDurationSeconds);

            int safeZombie = Math.Max(0, zombieKills);
            int safeRaider = Math.Max(0, raiderKills);
            Kills = Math.Max(Math.Max(0, kills), safeZombie + safeRaider);
            ZombieKills = safeZombie;
            RaiderKills = safeRaider;
            HeadshotKills = Math.Clamp(Math.Max(0, headshotKills), 0, Kills);
            LootedItemCount = Math.Max(0, lootedItemCount);

            int xpBefore = xpBeforeOverride.HasValue
                ? Math.Max(0, xpBeforeOverride.Value)
                : Math.Max(0, TotalXpAfter - XpGained);

            PlayerLevelCurve curve = levelCurve ?? PlayerLevelCurve.Default;
            PlayerLevelProgress before = curve.ComputeProgress(xpBefore);
            PlayerLevelProgress after = curve.ComputeProgress(TotalXpAfter);

            PlayerLevelBefore = before.Level;
            PlayerLevelAfter = after.Level;
            XpInCurrentLevel = after.XpInCurrentLevel;
            XpRequiredForCurrentLevel = after.XpRequiredForCurrentLevel;
            XpToNextLevel = after.XpToNextLevel;
            LevelProgress01 = after.Progress01;
            IsMaxLevel = after.IsMaxLevel;
            LeveledUp = PlayerLevelAfter > PlayerLevelBefore;
            SkillPointsGained = Math.Max(
                0,
                curve.ComputeTotalEarnedSkillPointsForLevel(PlayerLevelAfter) -
                curve.ComputeTotalEarnedSkillPointsForLevel(PlayerLevelBefore));

            RetainedToStash = retainedToStash ?? Array.Empty<ItemStack>();
            SavedBySecureContainer = savedBySecureContainer ?? Array.Empty<ItemStack>();
            LostOnDeath = lostOnDeath ?? Array.Empty<ItemStack>();
            IsNightRaid = isNightRaid;
            NightXpMultiplier = SimMath.ClampFinite(nightXpMultiplier, 1.0f, 3.0f, 1.0f);
            NightBonusXp = Math.Max(0, nightBonusXp);
            ContractProgressSummaries = contractProgressSummaries ?? Array.Empty<RaidContractProgressSummaryEntry>();
        }
    }

    /// <summary>
    /// Deterministic Hub <-> Raid lifecycle enforcing ZSE's hardcore death rule:
    /// - Extraction moves carried equipment, BackpackGrid loot, and SecureGrid items into StashGrid/Stash and awards XP/credits.
    /// - Death permanently destroys equipped gear and BackpackGrid loot; only SecureGrid, existing StashGrid, and XP survive.
    /// </summary>
    public sealed class HubRaidSession
    {
        public ItemsAndLoadoutsConfig Config { get; }
        public CrewAndSkillsConfig CrewAndSkillsConfig { get; private set; }
        public WeaponCatalogConfig WeaponCatalog { get; private set; }
        public PlayerProfileState Profile { get; }
        public GameLoopPhase Phase { get; private set; }
        public ActiveRaidLoadout CurrentRaid { get; private set; }
        public RaidSummarySnapshot LastSummary { get; private set; }
        public CrewUpkeepResult LastCrewUpkeep { get; private set; }
        public int RaidCounter { get; private set; }

        public HubRaidSession(
            ItemsAndLoadoutsConfig config,
            CrewAndSkillsConfig crewAndSkillsConfig = null,
            WeaponCatalogConfig weaponCatalog = null)
        {
            Config = config ?? throw new ArgumentNullException(nameof(config));
            CrewAndSkillsConfig = crewAndSkillsConfig ?? CrewAndSkillsConfig.Default();
            WeaponCatalog = weaponCatalog ?? WeaponCatalogConfig.Default();
            Profile = new PlayerProfileState(config);
            Phase = GameLoopPhase.Hub;
            CurrentRaid = null;
            LastSummary = null;
            LastCrewUpkeep = null;
            RaidCounter = 0;
        }

        public void ConfigureCrewAndSkills(CrewAndSkillsConfig crewAndSkillsConfig)
        {
            CrewAndSkillsConfig = crewAndSkillsConfig ?? CrewAndSkillsConfig.Default();
        }

        public void ConfigureWeaponCatalog(WeaponCatalogConfig weaponCatalog)
        {
            WeaponCatalog = weaponCatalog ?? WeaponCatalogConfig.Default();
        }

        public WeaponModdingActionResult TryAttachMod(string modItemId)
        {
            return WeaponModdingService.TryAttachMod(this, modItemId, WeaponCatalog);
        }

        public WeaponModdingActionResult TryDetachMod(WeaponAttachmentFlags flag)
        {
            return WeaponModdingService.TryDetachMod(this, flag, WeaponCatalog);
        }

        public RaidWeaponModdingActionResult TryAttachModInRaid(
            RaidModWeaponTarget target,
            string targetWeaponInstanceId,
            string modItemId,
            PlayerCombatState combatState = null,
            PlayerSurvivalState survivalState = null,
            bool isDownedOrDead = false,
            string preferredModInstanceId = null,
            bool? preferredModFromSecure = null,
            WeaponCatalogConfig weaponCatalogOverride = null)
        {
            return WeaponModdingService.TryAttachModInRaid(
                this,
                target,
                targetWeaponInstanceId,
                modItemId,
                combatState,
                survivalState,
                isDownedOrDead,
                preferredModInstanceId,
                preferredModFromSecure,
                weaponCatalogOverride ?? WeaponCatalog);
        }

        public RaidWeaponModdingActionResult TryDetachModInRaid(
            RaidModWeaponTarget target,
            string targetWeaponInstanceId,
            WeaponAttachmentFlags flag,
            PlayerCombatState combatState = null,
            PlayerSurvivalState survivalState = null,
            bool isDownedOrDead = false,
            WeaponCatalogConfig weaponCatalogOverride = null)
        {
            return WeaponModdingService.TryDetachModInRaid(
                this,
                target,
                targetWeaponInstanceId,
                flag,
                combatState,
                survivalState,
                isDownedOrDead,
                weaponCatalogOverride ?? WeaponCatalog);
        }

        public WeaponModdingActionResult TrySelectWeapon(ActiveWeaponSlot slot, string weaponId)
        {
            return WeaponModdingService.TrySelectWeapon(this, slot, weaponId, WeaponCatalog);
        }

        public WeaponModdingActionResult TrySelectWeaponInSlot(int slotIndex, string weaponId)
        {
            return WeaponModdingService.TrySelectWeaponInSlot(this, slotIndex, weaponId, WeaponCatalog);
        }

        public WeaponModdingActionResult TryAttachModToSlot(int slotIndex, string modItemId)
        {
            return WeaponModdingService.TryAttachModToSlot(this, slotIndex, modItemId, WeaponCatalog);
        }

        public WeaponModdingActionResult TryDetachModFromSlot(int slotIndex, WeaponAttachmentFlags flag)
        {
            return WeaponModdingService.TryDetachModFromSlot(this, slotIndex, flag, WeaponCatalog);
        }

        public WeaponModdingActionResult TryAttachModToInstance(HubWeaponTarget target, string modItemId)
        {
            return WeaponModdingService.TryAttachModToInstance(this, target, modItemId, WeaponCatalog);
        }

        public WeaponModdingActionResult TryDetachModFromInstance(HubWeaponTarget target, WeaponAttachmentFlags flag)
        {
            return WeaponModdingService.TryDetachModFromInstance(this, target, flag, WeaponCatalog);
        }

        public WeaponModdingActionResult TryDetachAllModsFromInstance(HubWeaponTarget target)
        {
            return WeaponModdingService.TryDetachAllModsFromInstance(this, target, WeaponCatalog);
        }

        public WeaponModdingActionResult TrySelectWeaponInstanceInSlot(int slotIndex, string stashInstanceId)
        {
            return WeaponModdingService.TrySelectWeaponInstanceInSlot(this, slotIndex, stashInstanceId, WeaponCatalog);
        }

        public WeaponStatsSnapshot GetSelectedWeaponStatsSnapshot(ActiveWeaponSlot slot)
        {
            PlayerProgressionModifiers mods = ComputeProgressionModifiers();
            if (slot == ActiveWeaponSlot.Melee)
            {
                string meleeId = !string.IsNullOrWhiteSpace(Profile.SelectedMeleeWeaponId)
                    ? Profile.SelectedMeleeWeaponId
                    : Config.MeleeWeaponId;
                return WeaponStatsSnapshot.FromWeaponCatalog(WeaponCatalog, meleeId, WeaponAttachmentFlags.None, mods);
            }

            string firearmId = !string.IsNullOrWhiteSpace(Profile.SelectedFirearmWeaponId)
                ? Profile.SelectedFirearmWeaponId
                : Config.FirearmWeaponId;
            return WeaponStatsSnapshot.FromWeaponCatalog(WeaponCatalog, firearmId, Profile.EquippedFirearmAttachments, mods);
        }

        public WeaponStatsSnapshot GetSelectedWeaponStatsSnapshotForSlot(int slotIndex)
        {
            PlayerProgressionModifiers mods = ComputeProgressionModifiers();
            string wid = Profile.GetSelectedWeaponIdInSlot(slotIndex);
            if (string.IsNullOrWhiteSpace(wid))
            {
                return PlayerCombatState.BuildUnarmedStatsSnapshot(mods);
            }

            return WeaponStatsSnapshot.FromWeaponCatalog(WeaponCatalog, wid, Profile.GetEquippedAttachmentsInSlot(slotIndex), mods);
        }

        public LoadoutSelection CreateCurrentLoadoutSelection(
            bool takeMelee = true,
            bool takeFirearm = true,
            int? ammoCount = null,
            bool putAntidoteInSecureContainer = true,
            int bandageCount = -1,
            int medkitCount = -1,
            int foodCount = -1,
            int waterCount = -1)
        {
            string s1Id = Profile.SelectedSlot1WeaponId ?? string.Empty;
            string s2Id = Profile.SelectedSlot2WeaponId ?? string.Empty;
            bool s1IsFirearm = WeaponCatalog.TryGetWeapon(s1Id, out WeaponDefinition d1) && d1.Slot == ActiveWeaponSlot.Firearm;
            bool s2IsFirearm = WeaponCatalog.TryGetWeapon(s2Id, out WeaponDefinition d2) && d2.Slot == ActiveWeaponSlot.Firearm;

            bool effTake1 = !string.IsNullOrWhiteSpace(s1Id) && (s1IsFirearm ? takeFirearm : takeMelee);
            bool effTake2 = !string.IsNullOrWhiteSpace(s2Id) && (s2IsFirearm ? takeFirearm : takeMelee);

            return new LoadoutSelection(
                effTake1,
                s1Id,
                Profile.EquippedSlot1Attachments,
                effTake2,
                s2Id,
                Profile.EquippedSlot2Attachments,
                ammoCount ?? (Profile.HasPackedHubLoadoutItems ? 0 : Config.DefaultAmmoCount),
                putAntidoteInSecureContainer,
                bandageCount >= 0 ? bandageCount : (Profile.HasPackedHubLoadoutItems ? 0 : Config.DefaultBandageCount),
                medkitCount >= 0 ? medkitCount : (Profile.HasPackedHubLoadoutItems ? 0 : Config.DefaultMedkitCount),
                foodCount >= 0 ? foodCount : (Profile.HasPackedHubLoadoutItems ? 0 : Config.DefaultFoodCount),
                waterCount >= 0 ? waterCount : (Profile.HasPackedHubLoadoutItems ? 0 : Config.DefaultWaterCount),
                Profile.SelectedSlot1AmmoItemId,
                Profile.SelectedSlot2AmmoItemId);
        }

        public PlayerProgressionModifiers ComputeProgressionModifiers()
        {
            return SkillTreeSystem.ComputeModifiers(Profile, CrewAndSkillsConfig);
        }

        public void LoadProfileState(ProfileSaveRecord record)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            Profile.RestoreFromSave(record);
            Phase = GameLoopPhase.Hub;
            CurrentRaid = null;
            LastSummary = null;
            RaidCounter = Math.Max(0, record.RaidsCompleted);
        }

        public bool TryStartRaid(LoadoutSelection selection)
        {
            if (Phase != GameLoopPhase.Hub)
            {
                return false;
            }

            if (Profile.IsInfectedInHub)
            {
                return false;
            }

            Profile.ReconcileStashGridWithLegacyContainer();

            string reqSlot1Id;
            string reqSlot2Id;
            bool takeSlot1;
            bool takeSlot2;
            WeaponAttachmentFlags reqSlot1Mods;
            WeaponAttachmentFlags reqSlot2Mods;
            string reqSlot1Ammo;
            string reqSlot2Ammo;

            if (selection.HasExplicitDualSlots)
            {
                takeSlot1 = selection.TakeSlot1;
                takeSlot2 = selection.TakeSlot2;
                reqSlot1Id = selection.Slot1WeaponId;
                reqSlot2Id = selection.Slot2WeaponId;
                reqSlot1Mods = selection.Slot1Attachments;
                reqSlot2Mods = selection.Slot2Attachments;
                reqSlot1Ammo = ResolveFirearmAmmoItemId(reqSlot1Id, selection.Slot1AmmoItemId);
                reqSlot2Ammo = ResolveFirearmAmmoItemId(reqSlot2Id, selection.Slot2AmmoItemId);
            }
            else if (selection.HasExplicitWeaponSelection)
            {
                takeSlot1 = selection.TakeMelee;
                takeSlot2 = selection.TakeFirearm;
                reqSlot1Id = selection.MeleeWeaponId;
                reqSlot2Id = selection.FirearmWeaponId;
                reqSlot1Mods = WeaponAttachmentFlags.None;
                reqSlot2Mods = selection.FirearmAttachments;
                reqSlot1Ammo = string.Empty;
                reqSlot2Ammo = ResolveFirearmAmmoItemId(reqSlot2Id, selection.AmmoItemId);
            }
            else
            {
                reqSlot1Id = Profile.SelectedSlot1WeaponId ?? string.Empty;
                reqSlot2Id = Profile.SelectedSlot2WeaponId ?? string.Empty;
                bool s1IsFirearm = WeaponCatalog.TryGetWeapon(reqSlot1Id, out WeaponDefinition d1) && d1.Slot == ActiveWeaponSlot.Firearm;
                bool s2IsFirearm = WeaponCatalog.TryGetWeapon(reqSlot2Id, out WeaponDefinition d2) && d2.Slot == ActiveWeaponSlot.Firearm;
                takeSlot1 = !string.IsNullOrWhiteSpace(reqSlot1Id) && (s1IsFirearm ? selection.TakeFirearm : selection.TakeMelee);
                takeSlot2 = !string.IsNullOrWhiteSpace(reqSlot2Id) && (s2IsFirearm ? selection.TakeFirearm : selection.TakeMelee);
                reqSlot1Mods = Profile.EquippedSlot1Attachments;
                reqSlot2Mods = Profile.EquippedSlot2Attachments;
                reqSlot1Ammo = ResolveFirearmAmmoItemId(reqSlot1Id, Profile.SelectedSlot1AmmoItemId);
                reqSlot2Ammo = ResolveFirearmAmmoItemId(reqSlot2Id, Profile.SelectedSlot2AmmoItemId);
            }

            string takenSlot1Id = string.Empty;
            WeaponAttachmentFlags activeSlot1Mods = WeaponAttachmentFlags.None;
            TakeSlotWeaponForRaid(0, takeSlot1, reqSlot1Id, reqSlot1Mods, out takenSlot1Id, out activeSlot1Mods);

            string takenSlot2Id = string.Empty;
            WeaponAttachmentFlags activeSlot2Mods = WeaponAttachmentFlags.None;
            TakeSlotWeaponForRaid(1, takeSlot2, reqSlot2Id, reqSlot2Mods, out takenSlot2Id, out activeSlot2Mods);

            var raidLoadout = ActiveRaidLoadout.CreateWithDualSlots(
                takenSlot1Id,
                activeSlot1Mods,
                takenSlot2Id,
                activeSlot2Mods,
                Profile.SecureContainerCapacity,
                Config,
                reqSlot1Ammo,
                reqSlot2Ammo);

            string selectedAmmoId = raidLoadout.HasFirearm ? raidLoadout.AmmoItemId : Config.AmmoItemId;

            // Issue #8: If the player packed items directly into Hub Loadout grids (Backpack/Secure),
            // transfer those exact placements (preserving X/Y/Rotation and unlimited ammo/supplies) into the raid.
            if (Profile.HasPackedHubLoadoutItems)
            {
                List<GridPlacementSaveData> bpPacked = Profile.LoadoutBackpackGrid.ExportPlacements();
                if (bpPacked.Count > 0)
                {
                    raidLoadout.BackpackGrid.ImportPlacements(bpPacked, null, Config);
                    Profile.LoadoutBackpackGrid.Clear();
                }

                List<GridPlacementSaveData> secPacked = Profile.LoadoutSecureGrid.ExportPlacements();
                if (secPacked.Count > 0)
                {
                    raidLoadout.SecureGrid.ImportPlacements(secPacked, null, Config);
                    Profile.LoadoutSecureGrid.Clear();
                }

                raidLoadout.SyncLegacyMirrors();
            }
            else
            {
                if (selection.AmmoCount > 0)
                {
                    // Issue #8: Remove artificial MaxAmmoPerRaid cap — grid space & carry weight are the natural limits.
                    int takenAmmo = Profile.RemoveUpToFromStash(selectedAmmoId, selection.AmmoCount);
                    if (takenAmmo > 0 && !raidLoadout.TryAddInitialBackpackItem(selectedAmmoId, takenAmmo))
                    {
                        Profile.AddToStash(selectedAmmoId, takenAmmo);
                    }
                }

                if (selection.PutAntidoteInSecureContainer &&
                    Profile.TryRemoveFromStash(Config.AntidoteItemId, 1))
                {
                    if (!raidLoadout.TryAddInitialSecureItem(Config.AntidoteItemId, 1))
                    {
                        Profile.AddToStash(Config.AntidoteItemId, 1);
                    }
                }

                TakeOptionalSupplyIntoBackpack(raidLoadout, Config.BandageItemId, selection.BandageCount);
                TakeOptionalSupplyIntoBackpack(raidLoadout, Config.MedkitItemId, selection.MedkitCount);
                TakeOptionalSupplyIntoBackpack(raidLoadout, Config.FoodItemId, selection.FoodCount);
                TakeOptionalSupplyIntoBackpack(raidLoadout, Config.WaterItemId, selection.WaterCount);
            }

            CurrentRaid = raidLoadout;
            LastSummary = null;
            Phase = GameLoopPhase.InRaid;
            RaidCounter++;
            return true;
        }

        private void TakeSlotWeaponForRaid(
            int slotIndex,
            bool take,
            string requestedWeaponId,
            WeaponAttachmentFlags requestedExtraMods,
            out string takenWeaponId,
            out WeaponAttachmentFlags activeAttachments)
        {
            takenWeaponId = string.Empty;
            activeAttachments = WeaponAttachmentFlags.None;
            if (!take || string.IsNullOrWhiteSpace(requestedWeaponId))
            {
                return;
            }

            if (!Profile.TryTakeWeaponFromStashForRaidSlot(slotIndex, requestedWeaponId, out WeaponAttachmentFlags boundMods))
            {
                return;
            }

            takenWeaponId = requestedWeaponId.Trim();
            if (!WeaponCatalog.TryGetWeapon(takenWeaponId, out WeaponDefinition weaponDef) ||
                weaponDef.Slot != ActiveWeaponSlot.Firearm)
            {
                return;
            }

            WeaponAttachmentFlags supportedMask = weaponDef.SupportedAttachments;
            activeAttachments = boundMods & supportedMask;

            if (requestedExtraMods != WeaponAttachmentFlags.None)
            {
                WeaponAttachmentFlags extraRequested = (requestedExtraMods & supportedMask) & ~activeAttachments;
                WeaponAttachmentFlags[] singleFlags = WeaponCatalogConfig.GetSingleFlags();
                for (int i = 0; i < singleFlags.Length; i++)
                {
                    WeaponAttachmentFlags flag = singleFlags[i];
                    if ((extraRequested & flag) == 0) continue;
                    string modItemId = WeaponCatalog.GetAttachmentItemId(flag);
                    if (!string.IsNullOrEmpty(modItemId) && Profile.TryRemoveFromStash(modItemId, 1))
                    {
                        activeAttachments |= flag;
                    }
                }
            }
        }

        private void TakeOptionalSupplyIntoBackpack(ActiveRaidLoadout raidLoadout, string itemId, int desiredCount)
        {
            if (desiredCount <= 0 || string.IsNullOrWhiteSpace(itemId) || !Config.TryGetItem(itemId, out _))
            {
                return;
            }

            int taken = Profile.RemoveUpToFromStash(itemId, desiredCount);
            if (taken > 0 && !raidLoadout.TryAddInitialBackpackItem(itemId, taken))
            {
                Profile.AddToStash(itemId, taken);
            }
        }

        public bool TryAddRaidLoot(
            string itemId,
            int quantity,
            bool preferSecureContainer = false,
            WeaponAttachmentFlags attachments = WeaponAttachmentFlags.None)
        {
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return false;
            }

            if (!Config.TryGetItem(itemId, out _))
            {
                return false;
            }

            return CurrentRaid.TryAddFoundLoot(itemId, quantity, preferSecureContainer, attachments);
        }

        public bool TryConsumeRaidItem(string itemId, int quantity)
        {
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return false;
            }

            return CurrentRaid.TryConsumeItemFromAnyContainer(itemId, quantity);
        }

        public bool TryConsumeRaidInstance(string instanceId, bool fromSecureContainer, int quantity = 1)
        {
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return false;
            }

            return CurrentRaid.TryConsumeInstance(instanceId, fromSecureContainer, quantity);
        }

        public bool TryMoveRaidItem(bool inSecureContainer, string instanceId, int targetX, int targetY, bool targetRotated)
        {
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return false;
            }

            return CurrentRaid.TryMoveInGrid(inSecureContainer, instanceId, targetX, targetY, targetRotated);
        }

        public bool TryRotateRaidItem(bool inSecureContainer, string instanceId)
        {
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return false;
            }

            return CurrentRaid.TryRotateInGrid(inSecureContainer, instanceId);
        }

        public bool TryTransferRaidItem(
            string instanceId,
            bool fromSecureContainer,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null)
        {
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return false;
            }

            return CurrentRaid.TryTransferBetweenGrids(instanceId, fromSecureContainer, targetX, targetY, targetRotated);
        }

        public bool TryDropRaidItem(string instanceId, bool fromSecureContainer, out GridItemPlacement dropped)
        {
            dropped = null;
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return false;
            }

            return CurrentRaid.TryDropInstance(instanceId, fromSecureContainer, out dropped);
        }

        public bool TrySplitRaidItem(
            bool inSecureContainer,
            string instanceId,
            out GridItemPlacement newStack,
            int? targetX = null,
            int? targetY = null,
            bool? targetRotated = null,
            bool? targetInSecureContainer = null,
            int? explicitSplitQuantity = null)
        {
            newStack = null;
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return false;
            }

            return CurrentRaid.TrySplitInGrid(
                inSecureContainer,
                instanceId,
                out newStack,
                explicitSplitQuantity,
                targetX,
                targetY,
                targetRotated,
                targetInSecureContainer);
        }

        public WeaponEquipSwapResult TryEquipRaidWeapon(
            string instanceId,
            bool fromSecureContainer,
            out GridItemPlacement overflowDroppedPreviousWeapon,
            int? currentTotalAmmoForPreviousFirearm = null,
            bool allowOverflowPreviousWeaponDrop = false,
            int? preferredActiveSlotIndex = null)
        {
            overflowDroppedPreviousWeapon = null;
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return new WeaponEquipSwapResult(false, ActiveWeaponSlot.Unarmed, string.Empty, string.Empty, string.Empty, string.Empty, WeaponAttachmentFlags.None, WeaponAttachmentFlags.None, false, "Nur im laufenden Raid ausrüstbar.");
            }

            return CurrentRaid.TryEquipWeaponFromGrid(
                instanceId,
                fromSecureContainer,
                WeaponCatalog,
                out overflowDroppedPreviousWeapon,
                currentTotalAmmoForPreviousFirearm,
                allowOverflowPreviousWeaponDrop,
                preferredActiveSlotIndex);
        }

        public WeaponEquipSwapResult TryEquipRaidWeaponToSlot(
            int slotIndex,
            string instanceId,
            bool fromSecureContainer,
            out GridItemPlacement overflowDroppedPreviousWeapon,
            int? currentTotalAmmoForPreviousFirearm = null,
            bool allowOverflowPreviousWeaponDrop = false)
        {
            overflowDroppedPreviousWeapon = null;
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return new WeaponEquipSwapResult(false, ActiveWeaponSlot.Unarmed, string.Empty, string.Empty, string.Empty, string.Empty, WeaponAttachmentFlags.None, WeaponAttachmentFlags.None, false, "Nur im laufenden Raid ausrüstbar.");
            }

            return CurrentRaid.TryEquipWeaponFromGridToSlot(
                slotIndex,
                instanceId,
                fromSecureContainer,
                WeaponCatalog,
                out overflowDroppedPreviousWeapon,
                currentTotalAmmoForPreviousFirearm,
                allowOverflowPreviousWeaponDrop);
        }

        public WeaponEquipSwapResult TryUnequipRaidWeaponSlot(
            int slotIndex,
            bool toSecureContainer,
            int? currentTotalAmmoForFirearm = null)
        {
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return new WeaponEquipSwapResult(false, ActiveWeaponSlot.Unarmed, string.Empty, string.Empty, string.Empty, string.Empty, WeaponAttachmentFlags.None, WeaponAttachmentFlags.None, false, "Nur im laufenden Raid verfügbar.");
            }

            return CurrentRaid.TryUnequipWeaponSlotToGrid(
                slotIndex,
                toSecureContainer,
                currentTotalAmmoForFirearm,
                WeaponCatalog);
        }

        public bool TryDropEquippedRaidWeaponSlot(
            int slotIndex,
            out GridItemPlacement droppedWeapon,
            int? currentTotalAmmoForFirearm = null)
        {
            droppedWeapon = null;
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return false;
            }

            return CurrentRaid.TryDropWeaponFromSlot(
                slotIndex,
                out droppedWeapon,
                currentTotalAmmoForFirearm,
                WeaponCatalog);
        }

        public bool TrySwapRaidWeaponSlots(out string feedbackDe)
        {
            feedbackDe = string.Empty;
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                feedbackDe = "Nur im laufenden Raid verfügbar.";
                return false;
            }

            return CurrentRaid.TrySwapWeaponSlots(out feedbackDe, WeaponCatalog);
        }

        private bool IsRaidOnlyItem(string itemId)
        {
            return Config.TryGetItem(itemId, out ItemDefinition def) && def.IsRaidOnlyItem;
        }

        private List<ItemStack> FilterOutRaidOnly(List<ItemStack> stacks)
        {
            if (stacks == null || stacks.Count == 0)
            {
                return stacks ?? new List<ItemStack>();
            }

            var filtered = new List<ItemStack>(stacks.Count);
            for (int i = 0; i < stacks.Count; i++)
            {
                if (!IsRaidOnlyItem(stacks[i].ItemId))
                {
                    filtered.Add(stacks[i]);
                }
            }

            return filtered;
        }

        public bool CompleteExtraction(
            bool isInfected,
            double raidDurationSeconds,
            int kills,
            int zombieKills = 0,
            int raiderKills = 0,
            int headshotKills = 0,
            float sectorXpMultiplier = 1.0f,
            bool isNightRaid = false,
            IReadOnlyList<RaidContractProgressSummaryEntry> contractSummaries = null)
        {
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return false;
            }

            int safeZombieKills = Math.Max(0, zombieKills);
            int safeRaiderKills = Math.Max(0, raiderKills);
            int safeKills = Math.Max(Math.Max(0, kills), safeZombieKills + safeRaiderKills);
            int safeHeadshotKills = Math.Clamp(Math.Max(0, headshotKills), 0, safeKills);
            int lootedItems = CurrentRaid.FoundLootUnits;
            double safeDuration = Math.Max(0.0, raidDurationSeconds);

            var returnedMerged = new InventoryContainer();
            for (int s = 0; s < 2; s++)
            {
                string wid = CurrentRaid.GetWeaponIdInSlot(s);
                if (!string.IsNullOrEmpty(wid))
                {
                    // Issue #60 & #199: Preserve exact returned weapon instance & bound mods for both general slots.
                    Profile.AddWeaponToStashAndSelectSlot(
                        s,
                        wid,
                        CurrentRaid.GetAttachmentsInSlot(s),
                        CurrentRaid.GetAmmoItemIdInSlot(s));
                    returnedMerged.TryAdd(wid, 1);
                }
                else
                {
                    // Issue #126: Empty raid slot stays empty in Hub Einsatz-Loadout.
                    Profile.ClearSelectedWeaponInSlot(s);
                }
            }

            // Issue #18: Return every non-raid-only backpack & secure placement preserving weapon-bound attachments!
            for (int i = 0; i < CurrentRaid.BackpackGrid.Placements.Count; i++)
            {
                GridItemPlacement p = CurrentRaid.BackpackGrid.Placements[i];
                if (IsRaidOnlyItem(p.ItemId))
                {
                    continue;
                }

                Profile.AddToStash(p.ItemId, p.Quantity, p.Attachments);
                returnedMerged.TryAdd(p.ItemId, p.Quantity);
            }

            List<ItemStack> secureItems = FilterOutRaidOnly(CurrentRaid.SecureGrid.ToSortedAggregatedStacks());
            for (int i = 0; i < CurrentRaid.SecureGrid.Placements.Count; i++)
            {
                GridItemPlacement p = CurrentRaid.SecureGrid.Placements[i];
                if (IsRaidOnlyItem(p.ItemId))
                {
                    continue;
                }

                Profile.AddToStash(p.ItemId, p.Quantity, p.Attachments);
                returnedMerged.TryAdd(p.ItemId, p.Quantity);
            }

            PlayerProgressionModifiers modifiers = ComputeProgressionModifiers();
            float safeSectorXpMul = Math.Clamp(SimMath.SanitizeFinite(sectorXpMultiplier, 1.0f), 0.5f, 5.0f);
            int unspecifiedKills = Math.Max(0, safeKills - safeZombieKills - safeRaiderKills);
            int killXp = ((safeZombieKills + unspecifiedKills) * Config.XpPerKill) + (safeRaiderKills * Config.XpPerRaiderKill);
            int headshotBonusXp = safeHeadshotKills * Config.XpPerHeadshotBonus;
            int rawXpGained = Config.ExtractBaseXp +
                              (lootedItems * Config.XpPerLootItem) +
                              killXp +
                              headshotBonusXp;
            int baseExtractionXp = Math.Max(0, (int)Math.Round(rawXpGained * safeSectorXpMul * modifiers.RaidXpRewardMultiplier, MidpointRounding.AwayFromZero));
            float nightXpMul = isNightRaid ? Config.NightExtractionXpMultiplier : 1.0f;
            int xpGained = isNightRaid
                ? Math.Max(0, (int)Math.Round(baseExtractionXp * nightXpMul, MidpointRounding.AwayFromZero))
                : baseExtractionXp;
            int nightBonusXp = Math.Max(0, xpGained - baseExtractionXp);
            int creditsGained = modifiers.ApplyExtractionCreditsBonus(Config.ExtractBaseCredits);

            int xpBefore = Profile.Xp;
            PlayerLevelCurve levelCurve = CrewAndSkillsConfig != null ? CrewAndSkillsConfig.LevelCurve : PlayerLevelCurve.Default;

            Profile.AddXp(xpGained);
            Profile.AddCredits(creditsGained);
            Profile.SetInfectedInHub(isInfected);
            Profile.RecordRaidResult(survived: true);
            LastCrewUpkeep = CrewSystem.ConsumePostRaidUpkeep(Profile, CrewAndSkillsConfig);

            RaidOutcome outcome = isInfected ? RaidOutcome.ExtractedInfected : RaidOutcome.Extracted;
            LastSummary = new RaidSummarySnapshot(
                outcome,
                survived: true,
                extractedInfected: isInfected,
                xpGained,
                Profile.Xp,
                creditsGained,
                Profile.Credits,
                safeDuration,
                safeKills,
                returnedMerged.ToSortedList(),
                secureItems,
                Array.Empty<ItemStack>(),
                safeZombieKills,
                safeRaiderKills,
                safeHeadshotKills,
                lootedItems,
                levelCurve.BaseXp,
                xpBefore,
                levelCurve,
                isNightRaid,
                nightXpMul,
                nightBonusXp,
                contractSummaries);

            CurrentRaid = null;
            Phase = GameLoopPhase.RaidSummary;
            return true;
        }

        public bool CompleteDeath(
            RaidOutcome deathOutcome,
            double raidDurationSeconds,
            int kills,
            int zombieKills = 0,
            int raiderKills = 0,
            int headshotKills = 0,
            float sectorXpMultiplier = 1.0f,
            IReadOnlyList<RaidContractProgressSummaryEntry> contractSummaries = null)
        {
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return false;
            }

            if (deathOutcome != RaidOutcome.Died &&
                deathOutcome != RaidOutcome.DiedZombified &&
                deathOutcome != RaidOutcome.DiedMia)
            {
                deathOutcome = RaidOutcome.Died;
            }

            int safeZombieKills = Math.Max(0, zombieKills);
            int safeRaiderKills = Math.Max(0, raiderKills);
            int safeKills = Math.Max(Math.Max(0, kills), safeZombieKills + safeRaiderKills);
            int safeHeadshotKills = Math.Clamp(Math.Max(0, headshotKills), 0, safeKills);
            int lootedItems = CurrentRaid.FoundLootUnits;
            double safeDuration = Math.Max(0.0, raidDurationSeconds);

            // Hardcore rule: all equipped gear (including attached weapon mods) and BackpackGrid contents are permanently lost.
            List<ItemStack> lostItems = CurrentRaid.BuildAllCarriedAndEquipmentStacks(includeAttachedMods: true, WeaponCatalog);

            // SecureGrid contents (excluding raid-only items) always survive and return to StashGrid & Stash (preserving weapon-bound mods).
            List<ItemStack> secureItems = FilterOutRaidOnly(CurrentRaid.SecureGrid.ToSortedAggregatedStacks());
            for (int i = 0; i < CurrentRaid.SecureGrid.Placements.Count; i++)
            {
                GridItemPlacement p = CurrentRaid.SecureGrid.Placements[i];
                if (IsRaidOnlyItem(p.ItemId))
                {
                    continue;
                }

                Profile.AddToStash(p.ItemId, p.Quantity, p.Attachments);
            }

            // Existing XP stays and minimal raid XP from survival attempt/kills is still kept.
            PlayerProgressionModifiers modifiers = ComputeProgressionModifiers();
            float safeSectorXpMul = Math.Clamp(SimMath.SanitizeFinite(sectorXpMultiplier, 1.0f), 0.5f, 5.0f);
            int unspecifiedKills = Math.Max(0, safeKills - safeZombieKills - safeRaiderKills);
            int killXp = ((safeZombieKills + unspecifiedKills) * Config.XpPerKill) + (safeRaiderKills * Config.XpPerRaiderKill);
            int headshotBonusXp = safeHeadshotKills * Config.XpPerHeadshotBonus;
            int rawXpGained = Config.DeathBaseXp +
                              (int)Math.Round((killXp + headshotBonusXp) * Config.DeathKillXpMultiplier, MidpointRounding.AwayFromZero);
            int xpGained = Math.Max(0, (int)Math.Round(rawXpGained * safeSectorXpMul * modifiers.RaidXpRewardMultiplier, MidpointRounding.AwayFromZero));
            int xpBefore = Profile.Xp;
            PlayerLevelCurve levelCurve = CrewAndSkillsConfig != null ? CrewAndSkillsConfig.LevelCurve : PlayerLevelCurve.Default;

            Profile.AddXp(xpGained);
            Profile.SetInfectedInHub(false);
            Profile.RecordRaidResult(survived: false);
            Profile.ReconcileEquippedWeaponsWithStash(WeaponCatalog);
            if (!string.IsNullOrWhiteSpace(Profile.SelectedSlot1WeaponId))
            {
                Profile.SetSelectedWeaponInSlot(0, Profile.SelectedSlot1WeaponId, Profile.SelectedSlot1AmmoItemId);
            }
            if (!string.IsNullOrWhiteSpace(Profile.SelectedSlot2WeaponId))
            {
                Profile.SetSelectedWeaponInSlot(1, Profile.SelectedSlot2WeaponId, Profile.SelectedSlot2AmmoItemId);
            }
            LastCrewUpkeep = CrewSystem.ConsumePostRaidUpkeep(Profile, CrewAndSkillsConfig);

            LastSummary = new RaidSummarySnapshot(
                deathOutcome,
                survived: false,
                extractedInfected: false,
                xpGained,
                Profile.Xp,
                creditsGained: 0,
                Profile.Credits,
                safeDuration,
                safeKills,
                secureItems,
                secureItems,
                lostItems,
                safeZombieKills,
                safeRaiderKills,
                safeHeadshotKills,
                lootedItems,
                levelCurve.BaseXp,
                xpBefore,
                levelCurve,
                contractProgressSummaries: contractSummaries);

            CurrentRaid = null;
            Phase = GameLoopPhase.RaidSummary;
            return true;
        }

        public bool ReturnToHub()
        {
            if (Phase != GameLoopPhase.RaidSummary)
            {
                return false;
            }

            Phase = GameLoopPhase.Hub;
            return true;
        }

        /// <summary>
        /// Safely aborts an active raid (e.g. unexpected Co-op host disconnect or network crash) back to Hub.
        /// Restores carried weapons, mounted firearm attachments, backpack items, and Secure Container contents
        /// into the Stash without granting exploit XP/credits or incrementing raid counters, preventing soft-locks
        /// and savegame loss.
        /// </summary>
        public bool AbortRaidSafelyToHub()
        {
            if (Phase != GameLoopPhase.InRaid)
            {
                return false;
            }

            if (CurrentRaid != null)
            {
                for (int s = 0; s < 2; s++)
                {
                    string wid = CurrentRaid.GetWeaponIdInSlot(s);
                    if (!string.IsNullOrEmpty(wid))
                    {
                        Profile.AddWeaponToStashAndSelectSlot(
                            s,
                            wid,
                            CurrentRaid.GetAttachmentsInSlot(s),
                            CurrentRaid.GetAmmoItemIdInSlot(s));
                    }
                    else
                    {
                        Profile.ClearSelectedWeaponInSlot(s);
                    }
                }

                for (int i = 0; i < CurrentRaid.BackpackGrid.Placements.Count; i++)
                {
                    GridItemPlacement p = CurrentRaid.BackpackGrid.Placements[i];
                    if (IsRaidOnlyItem(p.ItemId))
                    {
                        continue;
                    }

                    Profile.AddToStash(p.ItemId, p.Quantity, p.Attachments);
                }

                for (int i = 0; i < CurrentRaid.SecureGrid.Placements.Count; i++)
                {
                    GridItemPlacement p = CurrentRaid.SecureGrid.Placements[i];
                    if (IsRaidOnlyItem(p.ItemId))
                    {
                        continue;
                    }

                    Profile.AddToStash(p.ItemId, p.Quantity, p.Attachments);
                }
            }

            CurrentRaid = null;
            LastSummary = null;
            Phase = GameLoopPhase.Hub;
            return true;
        }

        public bool TryPayHubTreatment(int treatmentCostCredits)
        {
            if (Phase != GameLoopPhase.Hub || !Profile.IsInfectedInHub)
            {
                return false;
            }

            if (treatmentCostCredits < 0)
            {
                return false;
            }

            if (!Profile.TrySpendCredits(treatmentCostCredits))
            {
                return false;
            }

            Profile.SetInfectedInHub(false);
            return true;
        }

        /// <summary>
        /// Builds deterministic preview grids for the Hub AUSRÜSTUNG tab without mutating the stash.
        /// </summary>
        public void BuildLoadoutPreviewGrids(LoadoutSelection selection, out InventoryGrid backpackPreview, out InventoryGrid securePreview)
        {
            Profile.ReconcileStashGridWithLegacyContainer();
            backpackPreview = InventoryGrid.CreateUnlimitedList();
            securePreview = InventoryGrid.CreateFixedEntryList(Math.Max(1, Profile.SecureContainerCapacity));

            if (Profile.HasPackedHubLoadoutItems)
            {
                backpackPreview.ImportPlacements(Profile.LoadoutBackpackGrid.ExportPlacements(), null, Config);
                securePreview.ImportPlacements(Profile.LoadoutSecureGrid.ExportPlacements(), null, Config);
                return;
            }

            string selectedFirearmId = selection.HasExplicitWeaponSelection
                ? selection.FirearmWeaponId
                : (Profile.SelectedFirearmWeaponId ?? string.Empty);
            string effectiveAmmoId = ResolveFirearmAmmoItemId(
                selectedFirearmId,
                selection.HasExplicitWeaponSelection ? selection.AmmoItemId : Profile.SelectedAmmoItemId);

            int ammo = Math.Min(selection.AmmoCount, Profile.Stash.GetCount(effectiveAmmoId));
            if (ammo > 0) backpackPreview.TryAutoAdd(effectiveAmmoId, ammo, Config);

            int bandages = Math.Min(selection.BandageCount, Profile.Stash.GetCount(Config.BandageItemId));
            if (bandages > 0) backpackPreview.TryAutoAdd(Config.BandageItemId, bandages, Config);

            int medkits = Math.Min(selection.MedkitCount, Profile.Stash.GetCount(Config.MedkitItemId));
            if (medkits > 0) backpackPreview.TryAutoAdd(Config.MedkitItemId, medkits, Config);

            int food = Math.Min(selection.FoodCount, Profile.Stash.GetCount(Config.FoodItemId));
            if (food > 0) backpackPreview.TryAutoAdd(Config.FoodItemId, food, Config);

            int water = Math.Min(selection.WaterCount, Profile.Stash.GetCount(Config.WaterItemId));
            if (water > 0) backpackPreview.TryAutoAdd(Config.WaterItemId, water, Config);

            if (selection.PutAntidoteInSecureContainer && Profile.Stash.GetCount(Config.AntidoteItemId) > 0)
            {
                securePreview.TryAutoAdd(Config.AntidoteItemId, 1, Config);
            }
        }

        private string ResolveFirearmAmmoItemId(string firearmWeaponId, string fallbackAmmoId)
        {
            if (!string.IsNullOrWhiteSpace(firearmWeaponId) &&
                WeaponCatalog.TryGetWeapon(firearmWeaponId, out WeaponDefinition firearmDef) &&
                !string.IsNullOrWhiteSpace(firearmDef.AmmoItemId))
            {
                return firearmDef.AmmoItemId;
            }

            return !string.IsNullOrWhiteSpace(fallbackAmmoId) ? fallbackAmmoId.Trim() : Config.AmmoItemId;
        }
    }
}
