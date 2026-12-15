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

    public readonly struct LoadoutSelection
    {
        public bool TakeMelee { get; }
        public bool TakeFirearm { get; }
        public int AmmoCount { get; }
        public bool PutAntidoteInSecureContainer { get; }
        public int BandageCount { get; }
        public int MedkitCount { get; }
        public int FoodCount { get; }
        public int WaterCount { get; }
        public bool TakeBow { get; }
        public int ArrowCount { get; }

        public LoadoutSelection(bool takeMelee, bool takeFirearm, int ammoCount, bool putAntidoteInSecureContainer)
            : this(takeMelee, takeFirearm, ammoCount, putAntidoteInSecureContainer, 0, 0, 0, 0, false, 0)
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
            : this(takeMelee, takeFirearm, ammoCount, putAntidoteInSecureContainer, bandageCount, medkitCount, foodCount, waterCount, false, 0)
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
            int waterCount,
            bool takeBow,
            int arrowCount)
        {
            TakeMelee = takeMelee;
            TakeFirearm = takeFirearm;
            AmmoCount = Math.Max(0, ammoCount);
            PutAntidoteInSecureContainer = putAntidoteInSecureContainer;
            BandageCount = Math.Max(0, bandageCount);
            MedkitCount = Math.Max(0, medkitCount);
            FoodCount = Math.Max(0, foodCount);
            WaterCount = Math.Max(0, waterCount);
            TakeBow = takeBow;
            ArrowCount = Math.Max(0, arrowCount);
        }
    }

    public sealed class ActiveRaidLoadout
    {
        private readonly ItemsAndLoadoutsConfig _config;

        public bool HasMeleeWeapon { get; private set; }
        public string MeleeWeaponId { get; private set; }
        public bool HasFirearm { get; private set; }
        public string FirearmWeaponId { get; private set; }
        public bool HasBow { get; private set; }
        public string BowWeaponId { get; private set; }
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
            string bowWeaponId = "")
        {
            _config = config ?? ItemsAndLoadoutsConfig.Default();
            HasMeleeWeapon = !string.IsNullOrWhiteSpace(meleeWeaponId);
            MeleeWeaponId = HasMeleeWeapon ? meleeWeaponId.Trim() : string.Empty;
            HasFirearm = !string.IsNullOrWhiteSpace(firearmWeaponId);
            FirearmWeaponId = HasFirearm ? firearmWeaponId.Trim() : string.Empty;
            HasBow = !string.IsNullOrWhiteSpace(bowWeaponId);
            BowWeaponId = HasBow ? bowWeaponId.Trim() : string.Empty;
            CarriedItems = new InventoryContainer();
            SecureContainer = new InventoryContainer(Math.Max(1, secureContainerCapacity));
            BackpackGrid = new InventoryGrid(Math.Max(2, backpackWidth), Math.Max(2, backpackHeight));
            SecureGrid = new InventoryGrid(Math.Max(1, secureWidth), Math.Max(1, secureHeight));
            FoundLootUnits = 0;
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

        public bool TryAddInitialSecureItem(string itemId, int quantity)
        {
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return false;
            }

            if (!SecureContainer.CanAdd(itemId, quantity) || !SecureGrid.TryAutoAdd(itemId, quantity, _config))
            {
                return false;
            }

            SyncLegacyMirrors();
            return true;
        }

        public bool TryAddFoundLoot(string itemId, int quantity, bool preferSecureContainer)
        {
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return false;
            }

            if (preferSecureContainer &&
                SecureContainer.CanAdd(itemId, quantity) &&
                SecureGrid.TryAutoAdd(itemId, quantity, _config))
            {
                FoundLootUnits += quantity;
                SyncLegacyMirrors();
                return true;
            }

            if (BackpackGrid.TryAutoAdd(itemId, quantity, _config))
            {
                FoundLootUnits += quantity;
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

            if (BackpackGrid.TryRemoveByItemId(itemId, quantity))
            {
                SyncLegacyMirrors();
                return true;
            }

            if (SecureGrid.TryRemoveByItemId(itemId, quantity))
            {
                SyncLegacyMirrors();
                return true;
            }

            return false;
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

        public float ComputeTotalCarriedWeightKg(ItemsAndLoadoutsConfig configOverride = null)
        {
            ItemsAndLoadoutsConfig cfg = configOverride ?? _config;
            float total = cfg.BaseGearWeightKg;
            if (HasMeleeWeapon)
            {
                total += cfg.GetUnitWeightKg(MeleeWeaponId);
            }

            if (HasFirearm)
            {
                total += cfg.GetUnitWeightKg(FirearmWeaponId);
            }

            if (HasBow)
            {
                total += cfg.GetUnitWeightKg(BowWeaponId);
            }

            total += BackpackGrid.ComputeTotalWeightKg(cfg);
            total += SecureGrid.ComputeTotalWeightKg(cfg);
            return Math.Max(0f, total);
        }

        public List<ItemStack> BuildAllCarriedAndEquipmentStacks()
        {
            var merged = new InventoryContainer();
            if (HasMeleeWeapon)
            {
                merged.TryAdd(MeleeWeaponId, 1);
            }

            if (HasFirearm)
            {
                merged.TryAdd(FirearmWeaponId, 1);
            }

            if (HasBow)
            {
                merged.TryAdd(BowWeaponId, 1);
            }

            List<ItemStack> carried = BackpackGrid.ToSortedAggregatedStacks();
            for (int i = 0; i < carried.Count; i++)
            {
                merged.TryAdd(carried[i].ItemId, carried[i].Quantity);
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

    public sealed class PlayerProfileState
    {
        private readonly ItemsAndLoadoutsConfig _config;
        private readonly Dictionary<string, int> _traderVolumes = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> _recruitedCrewRoles = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _skillRanks = new Dictionary<string, int>(StringComparer.Ordinal);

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
        public InventoryContainer Stash { get; }
        public InventoryGrid StashGrid { get; private set; }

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

            for (int i = 0; i < config.StartingStash.Count; i++)
            {
                ItemStack stack = config.StartingStash[i];
                AddToStash(stack.ItemId, stack.Quantity);
            }
        }

        public void AddToStash(string itemId, int quantity)
        {
            if (string.IsNullOrWhiteSpace(itemId) || quantity <= 0)
            {
                return;
            }

            Stash.TryAdd(itemId, quantity);
            StashGrid.TryAutoAdd(itemId, quantity, _config);
        }

        /// <summary>
        /// Atomically verifies 2D StashGrid space before adding to both StashGrid and legacy Stash container.
        /// </summary>
        public bool TryAddToStashAtomic(string itemId, int quantity)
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

            if (!StashGrid.TryAutoAdd(itemId, quantity, _config))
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

        public int GetTraderVolume(string traderId)
        {
            if (string.IsNullOrWhiteSpace(traderId))
            {
                return 0;
            }

            return _traderVolumes.TryGetValue(traderId.Trim(), out int volume) ? Math.Max(0, volume) : 0;
        }

        public void AddTraderVolume(string traderId, int amount)
        {
            if (string.IsNullOrWhiteSpace(traderId) || amount <= 0)
            {
                return;
            }

            string key = traderId.Trim();
            int current = GetTraderVolume(key);
            long sum = (long)current + amount;
            _traderVolumes[key] = sum > int.MaxValue ? int.MaxValue : (int)sum;
        }

        public void SetTraderVolume(string traderId, int amount)
        {
            if (string.IsNullOrWhiteSpace(traderId))
            {
                return;
            }

            _traderVolumes[traderId.Trim()] = Math.Max(0, amount);
        }

        public List<TraderProgressSaveData> ExportTraderProgress()
        {
            var list = new List<TraderProgressSaveData>(_traderVolumes.Count);
            foreach (KeyValuePair<string, int> pair in _traderVolumes)
            {
                if (!string.IsNullOrWhiteSpace(pair.Key) && pair.Value > 0)
                {
                    list.Add(new TraderProgressSaveData(pair.Key, pair.Value));
                }
            }

            list.Sort((a, b) => string.Compare(a.TraderId, b.TraderId, StringComparison.Ordinal));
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
            ReconcileStashGridWithLegacyContainer();
            if (!Stash.TryRemove(itemId, quantity))
            {
                return false;
            }

            StashGrid.RemoveUpToByItemId(itemId, quantity);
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

            if (differs)
            {
                StashGrid.ImportPlacements(null, expected, _config);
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
        }

        public void RestoreFromSave(ProfileSaveRecord record)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            RestoreFromSave(
                record.Credits,
                record.Xp,
                record.RaidsCompleted,
                record.RaidsExtracted,
                record.RaidsDied,
                record.IsInfectedInHub,
                record.SecureContainerCapacity,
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

            _traderVolumes.Clear();
            if (record.TraderReputation != null)
            {
                for (int i = 0; i < record.TraderReputation.Count; i++)
                {
                    TraderProgressSaveData entry = record.TraderReputation[i];
                    if (!string.IsNullOrWhiteSpace(entry.TraderId) && entry.TradeVolumeCredits > 0)
                    {
                        _traderVolumes[entry.TraderId.Trim()] = entry.TradeVolumeCredits;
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
            if (record.SkillRanks != null)
            {
                for (int i = 0; i < record.SkillRanks.Count; i++)
                {
                    SkillRankSaveData sk = record.SkillRanks[i];
                    if (!string.IsNullOrWhiteSpace(sk.SkillId) && sk.Rank > 0)
                    {
                        _skillRanks[sk.SkillId.Trim()] = sk.Rank;
                    }
                }
            }
        }
    }

    public sealed class RaidSummarySnapshot
    {
        public RaidOutcome Outcome { get; }
        public bool Survived { get; }
        public bool ExtractedInfected { get; }
        public int XpGained { get; }
        public int TotalXpAfter { get; }
        public int CreditsGained { get; }
        public int TotalCreditsAfter { get; }
        public double RaidDurationSeconds { get; }
        public int Kills { get; }
        public IReadOnlyList<ItemStack> RetainedToStash { get; }
        public IReadOnlyList<ItemStack> SavedBySecureContainer { get; }
        public IReadOnlyList<ItemStack> LostOnDeath { get; }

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
        {
            Outcome = outcome;
            Survived = survived;
            ExtractedInfected = extractedInfected;
            XpGained = xpGained;
            TotalXpAfter = totalXpAfter;
            CreditsGained = creditsGained;
            TotalCreditsAfter = totalCreditsAfter;
            RaidDurationSeconds = raidDurationSeconds;
            Kills = kills;
            RetainedToStash = retainedToStash ?? Array.Empty<ItemStack>();
            SavedBySecureContainer = savedBySecureContainer ?? Array.Empty<ItemStack>();
            LostOnDeath = lostOnDeath ?? Array.Empty<ItemStack>();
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
        public PlayerProfileState Profile { get; }
        public GameLoopPhase Phase { get; private set; }
        public ActiveRaidLoadout CurrentRaid { get; private set; }
        public RaidSummarySnapshot LastSummary { get; private set; }
        public CrewUpkeepResult LastCrewUpkeep { get; private set; }
        public int RaidCounter { get; private set; }

        public HubRaidSession(ItemsAndLoadoutsConfig config, CrewAndSkillsConfig crewAndSkillsConfig = null)
        {
            Config = config ?? throw new ArgumentNullException(nameof(config));
            CrewAndSkillsConfig = crewAndSkillsConfig ?? CrewAndSkillsConfig.Default();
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

            string meleeId = string.Empty;
            if (selection.TakeMelee && Profile.TryRemoveFromStash(Config.MeleeWeaponId, 1))
            {
                meleeId = Config.MeleeWeaponId;
            }

            string firearmId = string.Empty;
            if (selection.TakeFirearm && Profile.TryRemoveFromStash(Config.FirearmWeaponId, 1))
            {
                firearmId = Config.FirearmWeaponId;
            }

            string bowId = string.Empty;
            if (selection.TakeBow && Profile.TryRemoveFromStash(Config.BowWeaponId, 1))
            {
                bowId = Config.BowWeaponId;
            }

            var raidLoadout = new ActiveRaidLoadout(
                meleeId,
                firearmId,
                Profile.SecureContainerCapacity,
                Config,
                Profile.BackpackGridWidth,
                Profile.BackpackGridHeight,
                Profile.SecureGridWidth,
                Profile.SecureGridHeight,
                bowId);

            if (selection.AmmoCount > 0)
            {
                int clampedAmmo = Math.Min(selection.AmmoCount, Config.MaxAmmoPerRaid);
                int takenAmmo = Profile.RemoveUpToFromStash(Config.AmmoItemId, clampedAmmo);
                if (takenAmmo > 0 && !raidLoadout.TryAddInitialBackpackItem(Config.AmmoItemId, takenAmmo))
                {
                    Profile.AddToStash(Config.AmmoItemId, takenAmmo);
                }
            }

            if (selection.ArrowCount > 0)
            {
                int clampedArrows = Math.Min(selection.ArrowCount, Config.MaxArrowsPerRaid);
                int takenArrows = Profile.RemoveUpToFromStash(Config.ArrowItemId, clampedArrows);
                if (takenArrows > 0 && !raidLoadout.TryAddInitialBackpackItem(Config.ArrowItemId, takenArrows))
                {
                    Profile.AddToStash(Config.ArrowItemId, takenArrows);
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

            CurrentRaid = raidLoadout;
            LastSummary = null;
            Phase = GameLoopPhase.InRaid;
            RaidCounter++;
            return true;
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

        public bool TryAddRaidLoot(string itemId, int quantity, bool preferSecureContainer = false)
        {
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return false;
            }

            if (!Config.TryGetItem(itemId, out _))
            {
                return false;
            }

            return CurrentRaid.TryAddFoundLoot(itemId, quantity, preferSecureContainer);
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

        public bool CompleteExtraction(bool isInfected, double raidDurationSeconds, int kills)
        {
            if (Phase != GameLoopPhase.InRaid || CurrentRaid == null)
            {
                return false;
            }

            int safeKills = Math.Max(0, kills);
            double safeDuration = Math.Max(0.0, raidDurationSeconds);

            List<ItemStack> carriedAndEquip = CurrentRaid.BuildAllCarriedAndEquipmentStacks();
            List<ItemStack> secureItems = CurrentRaid.SecureGrid.ToSortedAggregatedStacks();

            var returnedMerged = new InventoryContainer();
            for (int i = 0; i < carriedAndEquip.Count; i++)
            {
                Profile.AddToStash(carriedAndEquip[i].ItemId, carriedAndEquip[i].Quantity);
                returnedMerged.TryAdd(carriedAndEquip[i].ItemId, carriedAndEquip[i].Quantity);
            }

            for (int i = 0; i < secureItems.Count; i++)
            {
                Profile.AddToStash(secureItems[i].ItemId, secureItems[i].Quantity);
                returnedMerged.TryAdd(secureItems[i].ItemId, secureItems[i].Quantity);
            }

            PlayerProgressionModifiers modifiers = ComputeProgressionModifiers();
            int baseXpGained = Config.ExtractBaseXp +
                               (CurrentRaid.FoundLootUnits * Config.XpPerLootItem) +
                               (safeKills * Config.XpPerKill);
            int xpGained = modifiers.RaidXpRewardMultiplier > 1.001f
                ? (int)Math.Round(baseXpGained * modifiers.RaidXpRewardMultiplier, MidpointRounding.AwayFromZero)
                : baseXpGained;
            int creditsGained = Config.ExtractBaseCredits;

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
                Array.Empty<ItemStack>());

            CurrentRaid = null;
            Phase = GameLoopPhase.RaidSummary;
            return true;
        }

        public bool CompleteDeath(RaidOutcome deathOutcome, double raidDurationSeconds, int kills)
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

            int safeKills = Math.Max(0, kills);
            double safeDuration = Math.Max(0.0, raidDurationSeconds);

            // Hardcore rule: all equipped gear and BackpackGrid contents are permanently lost.
            List<ItemStack> lostItems = CurrentRaid.BuildAllCarriedAndEquipmentStacks();

            // SecureGrid contents always survive and return to StashGrid & Stash.
            List<ItemStack> secureItems = CurrentRaid.SecureGrid.ToSortedAggregatedStacks();
            for (int i = 0; i < secureItems.Count; i++)
            {
                Profile.AddToStash(secureItems[i].ItemId, secureItems[i].Quantity);
            }

            // Existing XP stays and minimal raid XP from survival attempt/kills is still kept.
            PlayerProgressionModifiers modifiers = ComputeProgressionModifiers();
            int baseXpGained = Config.DeathBaseXp + (safeKills * Config.XpPerKill);
            int xpGained = modifiers.RaidXpRewardMultiplier > 1.001f
                ? (int)Math.Round(baseXpGained * modifiers.RaidXpRewardMultiplier, MidpointRounding.AwayFromZero)
                : baseXpGained;
            Profile.AddXp(xpGained);
            Profile.SetInfectedInHub(false);
            Profile.RecordRaidResult(survived: false);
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
                lostItems);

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
            backpackPreview = new InventoryGrid(Profile.BackpackGridWidth, Profile.BackpackGridHeight);
            securePreview = new InventoryGrid(Profile.SecureGridWidth, Profile.SecureGridHeight);

            int ammo = Math.Min(Math.Min(selection.AmmoCount, Config.MaxAmmoPerRaid), Profile.Stash.GetCount(Config.AmmoItemId));
            if (ammo > 0) backpackPreview.TryAutoAdd(Config.AmmoItemId, ammo, Config);

            int arrows = Math.Min(Math.Min(selection.ArrowCount, Config.MaxArrowsPerRaid), Profile.Stash.GetCount(Config.ArrowItemId));
            if (arrows > 0) backpackPreview.TryAutoAdd(Config.ArrowItemId, arrows, Config);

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
    }
}
