using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    public enum ItemCategory
    {
        MeleeWeapon = 0,
        Firearm = 1,
        Ammo = 2,
        Antidote = 3,
        Loot = 4,
        Medical = 5,
        Consumable = 6,
        WeaponAttachment = 7
    }

    [Serializable]
    public sealed class ItemDefinitionData
    {
        public string id = "";
        public string displayName = "";
        public string category = "Loot";
        public int valueCredits = 10;
        public int maxStack = 1;
        public int gridWidth = 1;
        public int gridHeight = 1;
        public float weightKg = 0.25f;
        public string description = "";
        public bool isUsableInRaid = false;
        public float useDurationSeconds = 0f;
        public int healHp = 0;
        public bool stopsBleeding = false;
        public float restoreHunger = 0f;
        public float restoreThirst = 0f;
        public bool curesInfection = false;
        public bool isRaidOnly = false;
        public bool discardOnRaidEnd = false;
    }

    [Serializable]
    public sealed class ItemStackData
    {
        public string itemId = "";
        public int quantity = 1;
    }

    [Serializable]
    public sealed class StartingProfileData
    {
        public int credits = 450;
        public int xp = 0;
        public int secureContainerCapacity = 3;
        public int backpackGridWidth = 6;
        public int backpackGridHeight = 5;
        public int secureGridWidth = 2;
        public int secureGridHeight = 2;
        public int stashGridWidth = 10;
        public int stashGridHeight = 12;
        public float baseGearWeightKg = 4.2f;
        public List<ItemStackData> startingStash = new List<ItemStackData>();
    }

    [Serializable]
    public sealed class DefaultLoadoutData
    {
        public string meleeWeaponId = "melee_crowbar";
        public string firearmWeaponId = "gun_pistol_9mm";
        public string ammoItemId = "ammo_9mm";
        public string antidoteItemId = "med_antidote";
        public string bandageItemId = "med_bandage";
        public string medkitItemId = "loot_med_kit";
        public string foodItemId = "loot_canned_food";
        public string waterItemId = "loot_water_bottle";
        public int defaultAmmoCount = 24;
        public int maxAmmoPerRaid = 48;
        public bool takeMelee = true;
        public bool takeFirearm = true;
        public bool secureAntidote = true;
        public int defaultBandageCount = 1;
        public int defaultMedkitCount = 0;
        public int defaultFoodCount = 1;
        public int defaultWaterCount = 1;
    }

    [Serializable]
    public sealed class RaidRewardsData
    {
        public int extractBaseXp = 100;
        public int deathBaseXp = 25;
        public int xpPerLootItem = 14;
        public int xpPerKill = 18;
        public int xpPerRaiderKill = 35;
        public int xpPerHeadshotBonus = 6;
        public float deathKillXpMultiplier = 0.50f;
        public int extractBaseCredits = 100;
        public float nightExtractionXpMultiplier = 1.25f;
    }

    [Serializable]
    public sealed class ItemsAndLoadoutsConfigData
    {
        public List<ItemDefinitionData> items = new List<ItemDefinitionData>();
        public StartingProfileData startingProfile = new StartingProfileData();
        public DefaultLoadoutData defaultLoadout = new DefaultLoadoutData();
        public RaidRewardsData raidRewards = new RaidRewardsData();
    }

    public sealed class ItemDefinition
    {
        public const int UnlimitedMaxStack = 999999;

        public string Id { get; }
        public string DisplayName { get; }
        public ItemCategory Category { get; }
        public int ValueCredits { get; }
        public int MaxStack { get; }
        public bool IsUnlimitedStack => MaxStack >= UnlimitedMaxStack;
        public int GridWidth { get; }
        public int GridHeight { get; }
        public float WeightKg { get; }
        public string Description { get; }
        public bool IsUsableInRaid { get; }
        public float UseDurationSeconds { get; }
        public int HealHp { get; }
        public bool StopsBleeding { get; }
        public float RestoreHunger { get; }
        public float RestoreThirst { get; }
        public bool CuresInfection { get; }
        public bool IsRaidOnly { get; }
        public bool DiscardOnRaidEnd { get; }
        public bool IsRaidOnlyItem => IsRaidOnly || DiscardOnRaidEnd;

        public ItemDefinition(
            string id,
            string displayName,
            ItemCategory category,
            int valueCredits,
            int maxStack,
            int gridWidth = 1,
            int gridHeight = 1,
            float weightKg = 0.25f,
            string description = "",
            bool isUsableInRaid = false,
            float useDurationSeconds = 0f,
            int healHp = 0,
            bool stopsBleeding = false,
            float restoreHunger = 0f,
            float restoreThirst = 0f,
            bool curesInfection = false,
            bool isRaidOnly = false,
            bool discardOnRaidEnd = false)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("Item id must not be null or whitespace.", nameof(id));
            }

            if (string.IsNullOrWhiteSpace(displayName))
            {
                throw new ArgumentException("Item displayName must not be null or whitespace.", nameof(displayName));
            }

            if (valueCredits < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(valueCredits), "Item valueCredits must be >= 0.");
            }

            if (maxStack < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxStack), "Item maxStack must be >= 1.");
            }

            if (gridWidth < 1 || gridHeight < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(gridWidth), "Item grid dimensions must be >= 1.");
            }

            if (weightKg < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(weightKg), "Item weightKg must be >= 0.");
            }

            Id = id.Trim();
            DisplayName = displayName.Trim();
            Category = category;
            ValueCredits = valueCredits;
            MaxStack = maxStack;
            GridWidth = gridWidth;
            GridHeight = gridHeight;
            WeightKg = weightKg;
            Description = description ?? string.Empty;
            IsUsableInRaid = isUsableInRaid;
            UseDurationSeconds = Math.Max(0f, useDurationSeconds);
            HealHp = Math.Max(0, healHp);
            StopsBleeding = stopsBleeding;
            RestoreHunger = Math.Max(0f, restoreHunger);
            RestoreThirst = Math.Max(0f, restoreThirst);
            CuresInfection = curesInfection;
            IsRaidOnly = isRaidOnly;
            DiscardOnRaidEnd = discardOnRaidEnd;
        }
    }

    /// <summary>
    /// Issue #36: Deterministic rules for partial (1 / half / all) stash &lt;-&gt; loadout transfers.
    /// Every non-weapon stack with Quantity &gt; 1 (ammo, medical, consumables, loot, antidotes, attachments)
    /// supports partial transfers; weapons always move as single, whole items.
    /// </summary>
    public static class StackTransferRules
    {
        public static bool IsWeaponCategory(ItemCategory category)
        {
            return category == ItemCategory.MeleeWeapon || category == ItemCategory.Firearm;
        }

        public static bool SupportsPartialTransfer(ItemDefinition definition, int quantity)
        {
            return definition != null && quantity >= 2 && !IsWeaponCategory(definition.Category);
        }

        /// <summary>Secure container accepts all non-raid-only items up to the configured entry limit (no 2D size cap).</summary>
        public static bool FitsSecureContainer(ItemDefinition definition)
        {
            return definition != null && !definition.IsRaidOnlyItem;
        }

        public static int HalfQuantity(int quantity)
        {
            return Math.Max(1, quantity / 2);
        }

        /// <summary>
        /// Returns the distinct, ascending quick-transfer amounts for a stack: {1, half, all}.
        /// Weapons and single items only offer a single whole-item amount.
        /// </summary>
        public static int[] GetQuickTransferAmounts(ItemDefinition definition, int quantity)
        {
            if (quantity <= 0)
            {
                return Array.Empty<int>();
            }

            if (!SupportsPartialTransfer(definition, quantity))
            {
                return new[] { 1 };
            }

            int half = HalfQuantity(quantity);
            if (half <= 1)
            {
                return new[] { 1, quantity };
            }

            return half >= quantity ? new[] { 1, quantity } : new[] { 1, half, quantity };
        }
    }

    public readonly struct ItemStack : IEquatable<ItemStack>
    {
        public string ItemId { get; }
        public int Quantity { get; }

        public ItemStack(string itemId, int quantity)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                throw new ArgumentException("ItemId must not be null or whitespace.", nameof(itemId));
            }

            if (quantity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be > 0.");
            }

            ItemId = itemId.Trim();
            Quantity = quantity;
        }

        public bool Equals(ItemStack other) =>
            string.Equals(ItemId, other.ItemId, StringComparison.Ordinal) && Quantity == other.Quantity;

        public override bool Equals(object obj) => obj is ItemStack other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(ItemId, Quantity);
    }

    public sealed class ItemsAndLoadoutsConfig
    {
        private readonly Dictionary<string, ItemDefinition> _itemsById;

        public IReadOnlyDictionary<string, ItemDefinition> ItemsById => _itemsById;
        public int StartingCredits { get; }
        public int StartingXp { get; }
        public int SecureContainerCapacity { get; }
        public int BackpackGridWidth { get; }
        public int BackpackGridHeight { get; }
        public int SecureGridWidth { get; }
        public int SecureGridHeight { get; }
        public int StashGridWidth { get; }
        public int StashGridHeight { get; }
        public float BaseGearWeightKg { get; }
        public IReadOnlyList<ItemStack> StartingStash { get; }

        public string MeleeWeaponId { get; }
        public string FirearmWeaponId { get; }
        public string AmmoItemId { get; }
        public string AntidoteItemId { get; }
        public string BandageItemId { get; }
        public string MedkitItemId { get; }
        public string FoodItemId { get; }
        public string WaterItemId { get; }
        public int DefaultAmmoCount { get; }
        public int MaxAmmoPerRaid { get; }
        public bool DefaultTakeMelee { get; }
        public bool DefaultTakeFirearm { get; }
        public bool DefaultSecureAntidote { get; }
        public int DefaultBandageCount { get; }
        public int DefaultMedkitCount { get; }
        public int DefaultFoodCount { get; }
        public int DefaultWaterCount { get; }

        public int ExtractBaseXp { get; }
        public int DeathBaseXp { get; }
        public int XpPerLootItem { get; }
        public int XpPerKill { get; }
        public int XpPerRaiderKill { get; }
        public int XpPerHeadshotBonus { get; }
        public float DeathKillXpMultiplier { get; }
        public int ExtractBaseCredits { get; }
        public float NightExtractionXpMultiplier { get; }

        public ItemsAndLoadoutsConfig(
            IReadOnlyList<ItemDefinition> items,
            int startingCredits,
            int startingXp,
            int secureContainerCapacity,
            IReadOnlyList<ItemStack> startingStash,
            DefaultLoadoutData defaultLoadout,
            RaidRewardsData raidRewards,
            int backpackGridWidth = 6,
            int backpackGridHeight = 5,
            int secureGridWidth = 2,
            int secureGridHeight = 2,
            int stashGridWidth = 10,
            int stashGridHeight = 12,
            float baseGearWeightKg = 4.2f)
        {
            if (items == null || items.Count == 0)
            {
                throw new ArgumentException("Items list must not be empty.", nameof(items));
            }

            if (startingCredits < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(startingCredits));
            }

            if (startingXp < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(startingXp));
            }

            if (secureContainerCapacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(secureContainerCapacity));
            }

            if (defaultLoadout == null)
            {
                throw new ArgumentNullException(nameof(defaultLoadout));
            }

            if (raidRewards == null)
            {
                throw new ArgumentNullException(nameof(raidRewards));
            }

            _itemsById = new Dictionary<string, ItemDefinition>(StringComparer.Ordinal);
            for (int i = 0; i < items.Count; i++)
            {
                ItemDefinition def = items[i];
                if (_itemsById.ContainsKey(def.Id))
                {
                    throw new ArgumentException($"Duplicate item id '{def.Id}'.", nameof(items));
                }

                _itemsById.Add(def.Id, def);
            }

            StartingCredits = startingCredits;
            StartingXp = startingXp;
            SecureContainerCapacity = secureContainerCapacity;
            BackpackGridWidth = Math.Max(2, backpackGridWidth);
            BackpackGridHeight = Math.Max(2, backpackGridHeight);
            SecureGridWidth = Math.Max(1, secureGridWidth);
            SecureGridHeight = Math.Max(1, secureGridHeight);
            StashGridWidth = Math.Max(4, stashGridWidth);
            StashGridHeight = Math.Max(4, stashGridHeight);
            BaseGearWeightKg = Math.Max(0f, baseGearWeightKg);

            var validatedStash = new List<ItemStack>();
            if (startingStash != null)
            {
                for (int i = 0; i < startingStash.Count; i++)
                {
                    ItemStack stack = startingStash[i];
                    if (!_itemsById.ContainsKey(stack.ItemId))
                    {
                        throw new ArgumentException($"Starting stash references unknown item '{stack.ItemId}'.");
                    }

                    validatedStash.Add(stack);
                }
            }

            StartingStash = validatedStash;

            ValidateRequiredItem(defaultLoadout.meleeWeaponId, nameof(defaultLoadout.meleeWeaponId));
            ValidateRequiredItem(defaultLoadout.firearmWeaponId, nameof(defaultLoadout.firearmWeaponId));
            ValidateRequiredItem(defaultLoadout.ammoItemId, nameof(defaultLoadout.ammoItemId));
            ValidateRequiredItem(defaultLoadout.antidoteItemId, nameof(defaultLoadout.antidoteItemId));

            if (defaultLoadout.defaultAmmoCount < 0 || defaultLoadout.maxAmmoPerRaid < defaultLoadout.defaultAmmoCount)
            {
                throw new ArgumentOutOfRangeException(nameof(defaultLoadout.defaultAmmoCount), "Invalid ammo range in defaultLoadout.");
            }

            if (raidRewards.extractBaseXp < 0 || raidRewards.deathBaseXp < 0 || raidRewards.xpPerLootItem < 0 ||
                raidRewards.xpPerKill < 0 || raidRewards.xpPerRaiderKill < 0 || raidRewards.xpPerHeadshotBonus < 0 ||
                raidRewards.deathKillXpMultiplier < 0f || raidRewards.extractBaseCredits < 0 ||
                raidRewards.nightExtractionXpMultiplier < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(raidRewards), "Raid reward values must be >= 0.");
            }

            MeleeWeaponId = defaultLoadout.meleeWeaponId.Trim();
            FirearmWeaponId = defaultLoadout.firearmWeaponId.Trim();
            AmmoItemId = defaultLoadout.ammoItemId.Trim();
            AntidoteItemId = defaultLoadout.antidoteItemId.Trim();
            BandageItemId = string.IsNullOrWhiteSpace(defaultLoadout.bandageItemId) ? "med_bandage" : defaultLoadout.bandageItemId.Trim();
            MedkitItemId = string.IsNullOrWhiteSpace(defaultLoadout.medkitItemId) ? "loot_med_kit" : defaultLoadout.medkitItemId.Trim();
            FoodItemId = string.IsNullOrWhiteSpace(defaultLoadout.foodItemId) ? "loot_canned_food" : defaultLoadout.foodItemId.Trim();
            WaterItemId = string.IsNullOrWhiteSpace(defaultLoadout.waterItemId) ? "loot_water_bottle" : defaultLoadout.waterItemId.Trim();
            DefaultAmmoCount = defaultLoadout.defaultAmmoCount;
            MaxAmmoPerRaid = defaultLoadout.maxAmmoPerRaid;
            DefaultTakeMelee = defaultLoadout.takeMelee;
            DefaultTakeFirearm = defaultLoadout.takeFirearm;
            DefaultSecureAntidote = defaultLoadout.secureAntidote;
            DefaultBandageCount = Math.Max(0, defaultLoadout.defaultBandageCount);
            DefaultMedkitCount = Math.Max(0, defaultLoadout.defaultMedkitCount);
            DefaultFoodCount = Math.Max(0, defaultLoadout.defaultFoodCount);
            DefaultWaterCount = Math.Max(0, defaultLoadout.defaultWaterCount);

            ExtractBaseXp = raidRewards.extractBaseXp;
            DeathBaseXp = raidRewards.deathBaseXp;
            XpPerLootItem = raidRewards.xpPerLootItem;
            XpPerKill = raidRewards.xpPerKill;
            XpPerRaiderKill = raidRewards.xpPerRaiderKill;
            XpPerHeadshotBonus = raidRewards.xpPerHeadshotBonus;
            DeathKillXpMultiplier = SimMath.ClampFinite(raidRewards.deathKillXpMultiplier, 0f, 1.0f, 0.50f);
            ExtractBaseCredits = raidRewards.extractBaseCredits;
            NightExtractionXpMultiplier = raidRewards.nightExtractionXpMultiplier > 0f
                ? SimMath.ClampFinite(raidRewards.nightExtractionXpMultiplier, 1.0f, 3.0f, 1.25f)
                : 1.25f;
        }

        private void ValidateRequiredItem(string itemId, string fieldName)
        {
            if (string.IsNullOrWhiteSpace(itemId) || !_itemsById.ContainsKey(itemId.Trim()))
            {
                throw new ArgumentException($"Default loadout field '{fieldName}' references unknown item '{itemId}'.");
            }
        }

        public bool TryGetItem(string itemId, out ItemDefinition definition)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                definition = null;
                return false;
            }

            return _itemsById.TryGetValue(itemId.Trim(), out definition);
        }

        public string GetDisplayName(string itemId)
        {
            return TryGetItem(itemId, out ItemDefinition def) ? def.DisplayName : itemId;
        }

        public float GetUnitWeightKg(string itemId)
        {
            return TryGetItem(itemId, out ItemDefinition def) ? def.WeightKg : 0.25f;
        }

        public float ComputeLoadoutPreviewWeightKg(
            LoadoutSelection selection,
            PlayerProfileState profile = null,
            WeaponCatalogConfig weaponCatalog = null)
        {
            float weight = BaseGearWeightKg;
            WeaponCatalogConfig catalog = weaponCatalog;

            if (selection.HasExplicitDualSlots)
            {
                AddPreviewWeaponWeight(selection.TakeSlot1, selection.Slot1WeaponId, selection.Slot1Attachments, profile, ref catalog, ref weight);
                AddPreviewWeaponWeight(selection.TakeSlot2, selection.Slot2WeaponId, selection.Slot2Attachments, profile, ref catalog, ref weight);
            }
            else if (profile != null && !selection.HasExplicitWeaponSelection)
            {
                AddPreviewWeaponWeight(selection.TakeMelee, profile.SelectedSlot1WeaponId, profile.EquippedSlot1Attachments, profile, ref catalog, ref weight);
                AddPreviewWeaponWeight(selection.TakeFirearm, profile.SelectedSlot2WeaponId, profile.EquippedSlot2Attachments, profile, ref catalog, ref weight);
            }
            else
            {
                string meleeId = selection.HasExplicitWeaponSelection
                    ? selection.MeleeWeaponId
                    : (profile != null && !string.IsNullOrWhiteSpace(profile.SelectedMeleeWeaponId) ? profile.SelectedMeleeWeaponId : MeleeWeaponId);
                string firearmId = selection.HasExplicitWeaponSelection
                    ? selection.FirearmWeaponId
                    : (profile != null && !string.IsNullOrWhiteSpace(profile.SelectedFirearmWeaponId) ? profile.SelectedFirearmWeaponId : FirearmWeaponId);
                WeaponAttachmentFlags attachments = selection.HasExplicitWeaponSelection
                    ? (selection.FirearmAttachments | (profile != null ? profile.EquippedFirearmAttachments : WeaponAttachmentFlags.None))
                    : (profile != null ? profile.EquippedFirearmAttachments : WeaponAttachmentFlags.None);
                AddPreviewWeaponWeight(selection.TakeMelee, meleeId, WeaponAttachmentFlags.None, profile, ref catalog, ref weight);
                AddPreviewWeaponWeight(selection.TakeFirearm, firearmId, attachments, profile, ref catalog, ref weight);
            }

            string ammoId = selection.HasExplicitWeaponSelection
                ? selection.AmmoItemId
                : (profile != null && !string.IsNullOrWhiteSpace(profile.SelectedAmmoItemId) ? profile.SelectedAmmoItemId : AmmoItemId);
            bool hasAntidote = selection.PutAntidoteInSecureContainer && (profile == null || profile.Stash.GetCount(AntidoteItemId) > 0);

            // Issue #8: When the player has packed items directly into Hub Loadout grids, weigh those exact grids.
            if (profile != null && profile.HasPackedHubLoadoutItems)
            {
                weight += profile.LoadoutBackpackGrid.ComputeTotalWeightKg(this);
                weight += profile.LoadoutSecureGrid.ComputeTotalWeightKg(this);
                return Math.Max(0f, weight);
            }

            if (hasAntidote) weight += GetUnitWeightKg(AntidoteItemId);

            int ammo = profile != null ? Math.Min(selection.AmmoCount, profile.Stash.GetCount(ammoId)) : selection.AmmoCount;
            if (ammo > 0) weight += ammo * GetUnitWeightKg(ammoId);

            int bandages = profile != null ? Math.Min(selection.BandageCount, profile.Stash.GetCount(BandageItemId)) : selection.BandageCount;
            if (bandages > 0) weight += bandages * GetUnitWeightKg(BandageItemId);

            int medkits = profile != null ? Math.Min(selection.MedkitCount, profile.Stash.GetCount(MedkitItemId)) : selection.MedkitCount;
            if (medkits > 0) weight += medkits * GetUnitWeightKg(MedkitItemId);

            int food = profile != null ? Math.Min(selection.FoodCount, profile.Stash.GetCount(FoodItemId)) : selection.FoodCount;
            if (food > 0) weight += food * GetUnitWeightKg(FoodItemId);

            int water = profile != null ? Math.Min(selection.WaterCount, profile.Stash.GetCount(WaterItemId)) : selection.WaterCount;
            if (water > 0) weight += water * GetUnitWeightKg(WaterItemId);

            return Math.Max(0f, weight);
        }

        private void AddPreviewWeaponWeight(
            bool take,
            string weaponId,
            WeaponAttachmentFlags attachments,
            PlayerProfileState profile,
            ref WeaponCatalogConfig catalog,
            ref float weight)
        {
            if (!take || string.IsNullOrWhiteSpace(weaponId) || (profile != null && profile.Stash.GetCount(weaponId) <= 0))
            {
                return;
            }

            weight += GetUnitWeightKg(weaponId);
            if (attachments != WeaponAttachmentFlags.None)
            {
                catalog ??= WeaponCatalogConfig.Default();
                if (catalog.TryGetWeapon(weaponId, out WeaponDefinition def))
                {
                    if (def.Slot == ActiveWeaponSlot.Firearm)
                    {
                        weight += catalog.GetAttachmentWeightKg(attachments & def.SupportedAttachments, this);
                    }
                }
                else
                {
                    weight += catalog.GetAttachmentWeightKg(attachments, this);
                }
            }
        }

        public LoadoutSelection CreateDefaultLoadoutSelection()
        {
            return new LoadoutSelection(
                DefaultTakeMelee,
                DefaultTakeFirearm,
                DefaultAmmoCount,
                DefaultSecureAntidote,
                DefaultBandageCount,
                DefaultMedkitCount,
                DefaultFoodCount,
                DefaultWaterCount,
                MeleeWeaponId,
                FirearmWeaponId,
                AmmoItemId,
                WeaponAttachmentFlags.None);
        }

        public static ItemsAndLoadoutsConfig FromData(ItemsAndLoadoutsConfigData data)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            var defs = new List<ItemDefinition>();
            if (data.items != null)
            {
                for (int i = 0; i < data.items.Count; i++)
                {
                    ItemDefinitionData raw = data.items[i];
                    if (raw == null)
                    {
                        continue;
                    }

                    if (!Enum.TryParse(raw.category, ignoreCase: true, out ItemCategory category))
                    {
                        throw new ArgumentException($"Unknown item category '{raw.category}' for item '{raw.id}'.");
                    }

                    defs.Add(new ItemDefinition(
                        raw.id,
                        raw.displayName,
                        category,
                        raw.valueCredits,
                        raw.maxStack,
                        raw.gridWidth > 0 ? raw.gridWidth : 1,
                        raw.gridHeight > 0 ? raw.gridHeight : 1,
                        raw.weightKg >= 0f ? raw.weightKg : 0.25f,
                        raw.description,
                        raw.isUsableInRaid,
                        raw.useDurationSeconds,
                        raw.healHp,
                        raw.stopsBleeding,
                        raw.restoreHunger,
                        raw.restoreThirst,
                        raw.curesInfection,
                        raw.isRaidOnly,
                        raw.discardOnRaidEnd));
                }
            }

            StartingProfileData profile = data.startingProfile ?? new StartingProfileData();
            var stash = new List<ItemStack>();
            if (profile.startingStash != null)
            {
                for (int i = 0; i < profile.startingStash.Count; i++)
                {
                    ItemStackData s = profile.startingStash[i];
                    if (s != null && s.quantity > 0)
                    {
                        stash.Add(new ItemStack(s.itemId, s.quantity));
                    }
                }
            }

            return new ItemsAndLoadoutsConfig(
                defs,
                profile.credits,
                profile.xp,
                profile.secureContainerCapacity,
                stash,
                data.defaultLoadout ?? new DefaultLoadoutData(),
                data.raidRewards ?? new RaidRewardsData(),
                profile.backpackGridWidth > 0 ? profile.backpackGridWidth : 6,
                profile.backpackGridHeight > 0 ? profile.backpackGridHeight : 5,
                profile.secureGridWidth > 0 ? profile.secureGridWidth : 2,
                profile.secureGridHeight > 0 ? profile.secureGridHeight : 2,
                profile.stashGridWidth > 0 ? profile.stashGridWidth : 10,
                profile.stashGridHeight > 0 ? profile.stashGridHeight : 12,
                profile.baseGearWeightKg >= 0f ? profile.baseGearWeightKg : 4.2f);
        }

        public static ItemsAndLoadoutsConfig Default()
        {
            var data = new ItemsAndLoadoutsConfigData
            {
                items = new List<ItemDefinitionData>
                {
                    new ItemDefinitionData { id = "melee_combat_knife", displayName = "Kampfmesser", category = "MeleeWeapon", valueCredits = 95, maxStack = 1, gridWidth = 1, gridHeight = 1, weightKg = 0.45f, description = "Leichtes taktisches Kampfmesser. Sehr schnelle Schlagfolge bei minimalem Ausdauerverbrauch." },
                    new ItemDefinitionData { id = "melee_police_baton", displayName = "Taktischer Schlagstock", category = "MeleeWeapon", valueCredits = 110, maxStack = 1, gridWidth = 1, gridHeight = 2, weightKg = 0.75f, description = "Robuster Einsatz-Schlagstock mit hoher Schwungfrequenz und präzisem Trefferbogen." },
                    new ItemDefinitionData { id = "melee_machete", displayName = "Machete", category = "MeleeWeapon", valueCredits = 145, maxStack = 1, gridWidth = 1, gridHeight = 2, weightKg = 1.10f, description = "Ausbalancierte Buschmesser-Klinge mit solidem Schaden und guter Reichweite im Nahkampf." },
                    new ItemDefinitionData { id = "melee_crowbar", displayName = "Brechstange", category = "MeleeWeapon", valueCredits = 60, maxStack = 1, gridWidth = 1, gridHeight = 2, weightKg = 1.80f, description = "Robuste Stahl-Brechstange für leisen Nahkampf." },
                    new ItemDefinitionData { id = "melee_pipe_wrench", displayName = "Schwere Rohrzange", category = "MeleeWeapon", valueCredits = 135, maxStack = 1, gridWidth = 1, gridHeight = 2, weightKg = 2.15f, description = "Massive Stahl-Rohrzange mit wuchtiger Durchschlagskraft auf kurze Distanz." },
                    new ItemDefinitionData { id = "melee_baseball_bat", displayName = "Baseballschläger", category = "MeleeWeapon", valueCredits = 125, maxStack = 1, gridWidth = 1, gridHeight = 3, weightKg = 1.55f, description = "Klassischer Holzschläger mit breitem Schwungbogen — kann bis zu zwei Gegner gleichzeitig treffen." },
                    new ItemDefinitionData { id = "melee_fire_axe", displayName = "Feuerwehraxt", category = "MeleeWeapon", valueCredits = 165, maxStack = 1, gridWidth = 1, gridHeight = 3, weightKg = 2.65f, description = "Schwere Rettungsaxt mit hoher Reichweite und Durchschlagskraft, aber hohem Arm-Stamina-Verbrauch." },
                    new ItemDefinitionData { id = "melee_sledgehammer", displayName = "Vorschlaghammer", category = "MeleeWeapon", valueCredits = 290, maxStack = 1, gridWidth = 1, gridHeight = 3, weightKg = 4.20f, description = "Schwerer Zweihand-Vorschlaghammer mit verheerender Wucht gegen bis zu zwei Ziele, aber sehr hohem Kraftaufwand." },
                    new ItemDefinitionData { id = "gun_pistol_9mm", displayName = "9mm Pistole", category = "Firearm", valueCredits = 220, maxStack = 1, gridWidth = 2, gridHeight = 1, weightKg = 1.15f, description = "Kompakte 9mm-Dienstpistole (Einzelschuss). Laut, aber präzise und zuverlässig auf Distanz." },
                    new ItemDefinitionData { id = "gun_smg_9mm", displayName = "9mm Maschinenpistole", category = "Firearm", valueCredits = 480, maxStack = 1, gridWidth = 2, gridHeight = 2, weightKg = 2.35f, description = "Kompakte 9mm-MP (Einzel / 3er-Salve / Vollauto) mit hoher Kadenz für Nah- und Mitteldistanz. Ideal mit Schalldämpfer." },
                    new ItemDefinitionData { id = "gun_shotgun_12g", displayName = "12G Pump-Action Schrotflinte", category = "Firearm", valueCredits = 560, maxStack = 1, gridWidth = 3, gridHeight = 1, weightKg = 3.20f, description = "Robuste 12-Gauge-Pumpgun (Einzelschuss) mit verheerender Multi-Pellet-Stoppwirkung im Häuserkampf." },
                    new ItemDefinitionData { id = "gun_carbine_556", displayName = "5.56 Karabiner", category = "Firearm", valueCredits = 780, maxStack = 1, gridWidth = 3, gridHeight = 2, weightKg = 3.05f, description = "Umschaltbarer 5.56×45mm-Einsatzkarabiner (Einzelschuss / Dauerfeuer) mit hoher Präzision und Reichweite." },
                    new ItemDefinitionData { id = "gun_dmr_sks", displayName = "7.62 SKS", category = "Firearm", valueCredits = 860, maxStack = 1, gridWidth = 4, gridHeight = 1, weightKg = 3.75f, description = "Halbautomatisches 7.62×39mm-Präzisionsgewehr (DMR) mit hoher Reichweite und 10-Schuss-Magazin." },
                    new ItemDefinitionData { id = "gun_sniper_308", displayName = ".308 AWP", category = "Firearm", valueCredits = 1350, maxStack = 1, gridWidth = 4, gridHeight = 2, weightKg = 4.45f, description = "Repetier-Scharfschützengewehr im Kaliber .308 Win mit extremer Durchschlagskraft und maximaler Präzision." },
                    new ItemDefinitionData { id = "ammo_9mm", displayName = "9mm Munition", category = "Ammo", valueCredits = 6, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.015f, description = "Standard-9x19mm-Patronen im kompakten Päckchen." },
                    new ItemDefinitionData { id = "ammo_12g", displayName = "12G Schrotpatronen", category = "Ammo", valueCredits = 14, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.045f, description = "Schwere 12-Gauge-Schrotpatronen (Buckshot) für Pump-Action-Schrotflinten." },
                    new ItemDefinitionData { id = "ammo_556", displayName = "5.56×45mm Munition", category = "Ammo", valueCredits = 12, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.013f, description = "Präzisionsgefertigte 5.56×45mm-Gewehrpatronen für Karabiner." },
                    new ItemDefinitionData { id = "ammo_762", displayName = "7.62×39mm Munition", category = "Ammo", valueCredits = 15, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.017f, description = "Schwere 7.62×39mm-Gewehrpatronen für DMR-Systeme." },
                    new ItemDefinitionData { id = "ammo_308", displayName = ".308 Win Match-Munition", category = "Ammo", valueCredits = 28, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.026f, description = "Hochpräzise .308-Winchester-Matchpatronen für Scharfschützengewehre." },
                    new ItemDefinitionData { id = "mod_suppressor", displayName = "Schalldämpfer", category = "WeaponAttachment", valueCredits = 290, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.32f, description = "Modularer Mündungsdämpfer. Senkt Schusslärm auf ~35 % und reduziert Mündungsfeuer." },
                    new ItemDefinitionData { id = "mod_red_dot", displayName = "Rotpunktvisier", category = "WeaponAttachment", valueCredits = 240, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.22f, description = "Kompaktes Reflexvisier. Verbessert die ADS-Zielgenauigkeit und reduziert Streuung." },
                    new ItemDefinitionData { id = "mod_extended_mag", displayName = "Erweitertes Magazin", category = "WeaponAttachment", valueCredits = 210, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.28f, description = "Vergrößertes Magazin für erhöhte Schusskapazität bei leicht höherem Gewicht." },
                    new ItemDefinitionData { id = "mod_tactical_light", displayName = "Taktische Waffenlampe", category = "WeaponAttachment", valueCredits = 185, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.18f, description = "Schienenmontierte LED-Lampe. Wertet das bestehende [F]-Licht im Raid mit höherer Reichweite und geringerem Akkuverbrauch auf." },
                    new ItemDefinitionData { id = "mod_muzzle_brake", displayName = "Kompensator", category = "WeaponAttachment", valueCredits = 240, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.24f, description = "Mündungsbremse gegen Rückstoß und Dauerfeuer-Streuung — erhöht jedoch den Schusslärm." },
                    new ItemDefinitionData { id = "mod_scope_3x", displayName = "3× Taktik-Zielfernrohr", category = "WeaponAttachment", valueCredits = 380, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.42f, description = "Kompaktes 3×-Zielfernrohr für mittlere bis weite Distanzen mit starker ADS-Präzision." },
                    new ItemDefinitionData { id = "mod_scope_6x", displayName = "6× Scharfschützen-Optik", category = "WeaponAttachment", valueCredits = 540, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.62f, description = "Hochvergrößernde 6×-Optik für Langstreckenschüsse bei langsamerem Anlegen." },
                    new ItemDefinitionData { id = "mod_quick_mag", displayName = "Schnellwechsel-Magazin", category = "WeaponAttachment", valueCredits = 210, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.20f, description = "Griffiges Wechselmagazin. Verkürzt die Nachladezeit spürbar." },
                    new ItemDefinitionData { id = "mod_laser_sight", displayName = "Taktischer Ziel-Laser", category = "WeaponAttachment", valueCredits = 260, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.16f, description = "Schienenmontierter Ziel-Laser. Reduziert Hüftfeuer-Streuung und Bloom deutlich." },
                    new ItemDefinitionData { id = "mod_vertical_grip", displayName = "Vertikaler Frontgriff", category = "WeaponAttachment", valueCredits = 230, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.24f, description = "Ergonomischer Unterlaufgriff. Senkt Rückstoß, Hüftstreuung und Bloom." },
                    new ItemDefinitionData { id = "mod_bipod", displayName = "Klapp-Zweibein", category = "WeaponAttachment", valueCredits = 310, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.55f, description = "Stabiles Zweibein. Halbiert Rückstoß, Streuung und Bloom im Hocken nahezu." },
                    new ItemDefinitionData { id = "mod_tactical_stock", displayName = "Taktischer Schaft", category = "WeaponAttachment", valueCredits = 290, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.38f, description = "Verstellbarer Schulterschaft. Verbessert ADS-Tempo, Rückstoß und Arm-Ausdauer." },
                    new ItemDefinitionData { id = "med_antidote", displayName = "Gegenmittel", category = "Antidote", valueCredits = 250, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.25f, description = "Versiegelte Antivirus-Ampulle. Stoppt laufende Zombie-Infektion sofort.", isUsableInRaid = true, useDurationSeconds = 1.2f, curesInfection = true },
                    new ItemDefinitionData { id = "med_bandage", displayName = "Verband", category = "Medical", valueCredits = 35, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.15f, description = "Sterile Mullbinde. Stoppt aktive Blutungen und stabilisiert leichte Wunden.", isUsableInRaid = true, useDurationSeconds = 1.8f, healHp = 5, stopsBleeding = true },
                    new ItemDefinitionData { id = "loot_med_kit", displayName = "Erste-Hilfe-Medkit", category = "Medical", valueCredits = 90, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 2, gridHeight = 1, weightKg = 0.75f, description = "Kompaktes Feld-Medkit. Stellt +45 HP über kurze Anwendungszeit wieder her.", isUsableInRaid = true, useDurationSeconds = 3.0f, healHp = 45, stopsBleeding = false },
                    new ItemDefinitionData { id = "loot_electronics", displayName = "Elektronik-Teile", category = "Loot", valueCredits = 110, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 2, gridHeight = 2, weightKg = 1.40f, description = "Wertvolle Platinen und Relais für Bunker-Ausbau und Handel." },
                    new ItemDefinitionData { id = "loot_canned_food", displayName = "Konserven", category = "Consumable", valueCredits = 55, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.45f, description = "Haltbare Eintopf-Konserve. Stillt Hunger (+42) und hebt HP-Deckelung auf.", isUsableInRaid = true, useDurationSeconds = 2.2f, restoreHunger = 42.0f, restoreThirst = 4.0f },
                    new ItemDefinitionData { id = "loot_water_bottle", displayName = "Wasserflasche", category = "Consumable", valueCredits = 45, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 2, weightKg = 0.65f, description = "Sauberes Trinkwasser. Stillt Durst (+50) und hebt Stamina-Deckelung auf.", isUsableInRaid = true, useDurationSeconds = 1.8f, restoreThirst = 50.0f },
                    new ItemDefinitionData { id = "loot_scrap_metal", displayName = "Metallschrott", category = "Loot", valueCredits = 40, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.65f, description = "Verwertbarer Stahl- und Blechschrott für Werkbank, Munitions-Handladung und Bunker-Ausbau." },
                    new ItemDefinitionData { id = "loot_med_supplies", displayName = "Medizin-Chemikalien", category = "Loot", valueCredits = 75, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 1, gridHeight = 1, weightKg = 0.35f, description = "Sterile Reagenzien und Wirkstoffe für Sanitätsstation-Ausbau und Gegenmittel-Synthese." },
                    new ItemDefinitionData { id = "loot_vehicle_parts", displayName = "Fahrzeugteile", category = "Loot", valueCredits = 190, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 2, gridHeight = 2, weightKg = 2.80f, description = "Robuste KFZ-Baugruppen (Anlasser, Batterie, Keilriemen) für Garage und Einsatzfahrzeug-Freischaltung." },
                    new ItemDefinitionData { id = "loot_fuel_canister", displayName = "Benzinkanister", category = "Loot", valueCredits = 180, maxStack = ItemDefinition.UnlimitedMaxStack, gridWidth = 2, gridHeight = 2, weightKg = 3.20f, description = "Gefüllter 20-Liter-Kraftstoffkanister für die Erstbetankung des Einsatzfahrzeugs und Fahrten in die äußeren Sperrzonen (Sektoren 04–06)." },
                    new ItemDefinitionData { id = "key_raider_outpost", displayName = "Raider-Außenposten-Schlüssel", category = "Loot", valueCredits = 0, maxStack = 1, gridWidth = 1, gridHeight = 1, weightKg = 0.15f, isRaidOnly = true, discardOnRaidEnd = true, description = "Schwerer Vorhängeschloss-Schlüssel des Außenposten-Anführers. Öffnet die verschlossene Raider-Beutetruhe. NUR IN-RAID — verfällt bei Raid-Ende." }
                },
                startingProfile = new StartingProfileData
                {
                    credits = 450,
                    xp = 0,
                    secureContainerCapacity = 3,
                    backpackGridWidth = 6,
                    backpackGridHeight = 5,
                    secureGridWidth = 2,
                    secureGridHeight = 2,
                    stashGridWidth = 10,
                    stashGridHeight = 12,
                    baseGearWeightKg = 4.2f,
                    startingStash = new List<ItemStackData>
                    {
                        new ItemStackData { itemId = "melee_crowbar", quantity = 2 },
                        new ItemStackData { itemId = "gun_pistol_9mm", quantity = 2 },
                        new ItemStackData { itemId = "ammo_9mm", quantity = 48 },
                        new ItemStackData { itemId = "med_antidote", quantity = 1 },
                        new ItemStackData { itemId = "med_bandage", quantity = 2 },
                        new ItemStackData { itemId = "loot_med_kit", quantity = 1 },
                        new ItemStackData { itemId = "loot_canned_food", quantity = 2 },
                        new ItemStackData { itemId = "loot_water_bottle", quantity = 2 }
                    }
                },
                defaultLoadout = new DefaultLoadoutData(),
                raidRewards = new RaidRewardsData()
            };

            return FromData(data);
        }
    }
}
