using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSE.Core.Simulation
{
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
        public string SelectedMeleeWeaponId { get; private set; }
        public string SelectedFirearmWeaponId { get; private set; }
        public string SelectedAmmoItemId { get; private set; }
        public WeaponAttachmentFlags EquippedFirearmAttachments { get; private set; }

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

        public void SetSelectedMeleeWeapon(string weaponId)
        {
            SelectedMeleeWeaponId = string.IsNullOrWhiteSpace(weaponId) ? _config.MeleeWeaponId : weaponId.Trim();
        }

        public void SetSelectedFirearmWeapon(string weaponId, string ammoItemId = null)
        {
            SelectedFirearmWeaponId = string.IsNullOrWhiteSpace(weaponId) ? _config.FirearmWeaponId : weaponId.Trim();
            if (!string.IsNullOrWhiteSpace(ammoItemId))
            {
                SelectedAmmoItemId = ammoItemId.Trim();
            }
            else if (WeaponCatalogConfig.Default().TryGetWeapon(SelectedFirearmWeaponId, out WeaponDefinition def) &&
                     !string.IsNullOrWhiteSpace(def.AmmoItemId))
            {
                SelectedAmmoItemId = def.AmmoItemId;
            }
            else
            {
                SelectedAmmoItemId = _config.AmmoItemId;
            }
        }

        public void SetEquippedFirearmAttachments(WeaponAttachmentFlags attachments)
        {
            EquippedFirearmAttachments = attachments;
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

            SetSelectedMeleeWeapon(record.LastLoadout.MeleeWeaponId);
            SetSelectedFirearmWeapon(record.LastLoadout.FirearmWeaponId, record.LastLoadout.AmmoItemId);
            EquippedFirearmAttachments = record.LastLoadout.FirearmAttachments;
        }
    }
}
