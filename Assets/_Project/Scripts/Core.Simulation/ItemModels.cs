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
        Loot = 4
    }

    [Serializable]
    public sealed class ItemDefinitionData
    {
        public string id = "";
        public string displayName = "";
        public string category = "Loot";
        public int valueCredits = 10;
        public int maxStack = 1;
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
        public int secureContainerCapacity = 2;
        public List<ItemStackData> startingStash = new List<ItemStackData>();
    }

    [Serializable]
    public sealed class DefaultLoadoutData
    {
        public string meleeWeaponId = "melee_crowbar";
        public string firearmWeaponId = "gun_pistol_9mm";
        public string ammoItemId = "ammo_9mm";
        public string antidoteItemId = "med_antidote";
        public int defaultAmmoCount = 24;
        public int maxAmmoPerRaid = 48;
        public bool takeMelee = true;
        public bool takeFirearm = true;
        public bool secureAntidote = true;
    }

    [Serializable]
    public sealed class RaidRewardsData
    {
        public int extractBaseXp = 120;
        public int deathBaseXp = 35;
        public int xpPerLootItem = 20;
        public int xpPerKill = 25;
        public int extractBaseCredits = 100;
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
        public string Id { get; }
        public string DisplayName { get; }
        public ItemCategory Category { get; }
        public int ValueCredits { get; }
        public int MaxStack { get; }

        public ItemDefinition(string id, string displayName, ItemCategory category, int valueCredits, int maxStack)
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

            Id = id.Trim();
            DisplayName = displayName.Trim();
            Category = category;
            ValueCredits = valueCredits;
            MaxStack = maxStack;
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
        public IReadOnlyList<ItemStack> StartingStash { get; }

        public string MeleeWeaponId { get; }
        public string FirearmWeaponId { get; }
        public string AmmoItemId { get; }
        public string AntidoteItemId { get; }
        public int DefaultAmmoCount { get; }
        public int MaxAmmoPerRaid { get; }
        public bool DefaultTakeMelee { get; }
        public bool DefaultTakeFirearm { get; }
        public bool DefaultSecureAntidote { get; }

        public int ExtractBaseXp { get; }
        public int DeathBaseXp { get; }
        public int XpPerLootItem { get; }
        public int XpPerKill { get; }
        public int ExtractBaseCredits { get; }

        public ItemsAndLoadoutsConfig(
            IReadOnlyList<ItemDefinition> items,
            int startingCredits,
            int startingXp,
            int secureContainerCapacity,
            IReadOnlyList<ItemStack> startingStash,
            DefaultLoadoutData defaultLoadout,
            RaidRewardsData raidRewards)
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
                raidRewards.xpPerKill < 0 || raidRewards.extractBaseCredits < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(raidRewards), "Raid reward values must be >= 0.");
            }

            MeleeWeaponId = defaultLoadout.meleeWeaponId.Trim();
            FirearmWeaponId = defaultLoadout.firearmWeaponId.Trim();
            AmmoItemId = defaultLoadout.ammoItemId.Trim();
            AntidoteItemId = defaultLoadout.antidoteItemId.Trim();
            DefaultAmmoCount = defaultLoadout.defaultAmmoCount;
            MaxAmmoPerRaid = defaultLoadout.maxAmmoPerRaid;
            DefaultTakeMelee = defaultLoadout.takeMelee;
            DefaultTakeFirearm = defaultLoadout.takeFirearm;
            DefaultSecureAntidote = defaultLoadout.secureAntidote;

            ExtractBaseXp = raidRewards.extractBaseXp;
            DeathBaseXp = raidRewards.deathBaseXp;
            XpPerLootItem = raidRewards.xpPerLootItem;
            XpPerKill = raidRewards.xpPerKill;
            ExtractBaseCredits = raidRewards.extractBaseCredits;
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

        public LoadoutSelection CreateDefaultLoadoutSelection()
        {
            return new LoadoutSelection(
                DefaultTakeMelee,
                DefaultTakeFirearm,
                DefaultAmmoCount,
                DefaultSecureAntidote);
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

                    defs.Add(new ItemDefinition(raw.id, raw.displayName, category, raw.valueCredits, raw.maxStack));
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
                data.raidRewards ?? new RaidRewardsData());
        }

        public static ItemsAndLoadoutsConfig Default()
        {
            var data = new ItemsAndLoadoutsConfigData
            {
                items = new List<ItemDefinitionData>
                {
                    new ItemDefinitionData { id = "melee_crowbar", displayName = "Brechstange", category = "MeleeWeapon", valueCredits = 60, maxStack = 1 },
                    new ItemDefinitionData { id = "gun_pistol_9mm", displayName = "9mm Pistole", category = "Firearm", valueCredits = 220, maxStack = 1 },
                    new ItemDefinitionData { id = "ammo_9mm", displayName = "9mm Munition", category = "Ammo", valueCredits = 6, maxStack = 60 },
                    new ItemDefinitionData { id = "med_antidote", displayName = "Gegenmittel", category = "Antidote", valueCredits = 250, maxStack = 2 },
                    new ItemDefinitionData { id = "loot_med_kit", displayName = "Feldverband", category = "Loot", valueCredits = 90, maxStack = 3 },
                    new ItemDefinitionData { id = "loot_electronics", displayName = "Elektronik-Teile", category = "Loot", valueCredits = 110, maxStack = 5 },
                    new ItemDefinitionData { id = "loot_canned_food", displayName = "Konserven", category = "Loot", valueCredits = 55, maxStack = 5 }
                },
                startingProfile = new StartingProfileData
                {
                    credits = 450,
                    xp = 0,
                    secureContainerCapacity = 2,
                    startingStash = new List<ItemStackData>
                    {
                        new ItemStackData { itemId = "melee_crowbar", quantity = 2 },
                        new ItemStackData { itemId = "gun_pistol_9mm", quantity = 2 },
                        new ItemStackData { itemId = "ammo_9mm", quantity = 48 },
                        new ItemStackData { itemId = "med_antidote", quantity = 1 },
                        new ItemStackData { itemId = "loot_canned_food", quantity = 2 }
                    }
                },
                defaultLoadout = new DefaultLoadoutData(),
                raidRewards = new RaidRewardsData()
            };

            return FromData(data);
        }
    }
}
