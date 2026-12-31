using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace ZSE.Game.Runtime
{
    [Serializable]
    public sealed class ItemVisualEntryData
    {
        public string itemId = string.Empty;
        public string fbxName = string.Empty;
        public string prefabName = string.Empty;
        public string materialName = string.Empty;
        public float worldScale = 1.0f;
        public List<float> worldDropEuler = new List<float>();
        public float groundLiftMeters = 0.005f;
    }

    [Serializable]
    public sealed class ItemVisualCatalogData
    {
        public string schemaVersion = "1.0";
        public List<ItemVisualEntryData> items = new List<ItemVisualEntryData>();
    }

    public sealed class ItemVisualEntry
    {
        public string ItemId { get; }
        public string FbxName { get; }
        public string PrefabName { get; }
        public string MaterialName { get; }
        public string WorldResourcePath { get; }
        public float WorldScale { get; }
        public Vector3 WorldDropEuler { get; }
        public float GroundLiftMeters { get; }

        public ItemVisualEntry(ItemVisualEntryData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            ItemId = (data.itemId ?? string.Empty).Trim();
            FbxName = (data.fbxName ?? string.Empty).Trim();
            PrefabName = string.IsNullOrWhiteSpace(data.prefabName) ? FbxName : data.prefabName.Trim();
            MaterialName = (data.materialName ?? string.Empty).Trim();
            WorldResourcePath = string.IsNullOrEmpty(PrefabName) ? string.Empty : "Items/World/" + PrefabName;
            WorldScale = data.worldScale > 0.001f ? data.worldScale : 1.0f;
            WorldDropEuler = ToVec3(data.worldDropEuler, Vector3.zero);
            GroundLiftMeters = data.groundLiftMeters >= 0f ? data.groundLiftMeters : 0.005f;
        }

        private static Vector3 ToVec3(List<float> list, Vector3 fallback)
        {
            if (list == null || list.Count < 3) return fallback;
            return new Vector3(list[0], list[1], list[2]);
        }
    }

    /// <summary>
    /// Data-driven Unity runtime & builder catalog loaded from Resources/Items/item_visuals.json
    /// (mirrored 1:1 from Assets/_Project/Data/item_visuals.json by ItemVisualAssetBuilder).
    /// Resolves world pickup prefabs for all 16 non-weapon/non-mod items, delegating weapons & mods
    /// to <see cref="WeaponVisualCatalog"/>.
    /// </summary>
    [AutoStaticsCleanup]
    public sealed partial class ItemVisualCatalog
    {
        public const string ResourcesJsonPath = "Items/item_visuals";

        private static ItemVisualCatalog _shared;

        private readonly Dictionary<string, ItemVisualEntry> _itemsById =
            new Dictionary<string, ItemVisualEntry>(StringComparer.Ordinal);
        private readonly List<ItemVisualEntry> _items = new List<ItemVisualEntry>();

        public string SchemaVersion { get; }
        public IReadOnlyList<ItemVisualEntry> Items => _items;

        public static ItemVisualCatalog Shared
        {
            get
            {
                if (_shared == null)
                {
                    _shared = LoadFromResources();
                }

                return _shared;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ClearCache()
        {
            _shared = null;
        }

        private ItemVisualCatalog(ItemVisualCatalogData data)
        {
            SchemaVersion = string.IsNullOrWhiteSpace(data.schemaVersion) ? "1.0" : data.schemaVersion.Trim();

            if (data.items != null)
            {
                for (int i = 0; i < data.items.Count; i++)
                {
                    ItemVisualEntryData raw = data.items[i];
                    if (raw == null || string.IsNullOrWhiteSpace(raw.itemId)) continue;
                    var entry = new ItemVisualEntry(raw);
                    _itemsById[entry.ItemId] = entry;
                    _items.Add(entry);
                }
            }
        }

        public static ItemVisualCatalog LoadFromResources()
        {
            TextAsset asset = Resources.Load<TextAsset>(ResourcesJsonPath);
            if (asset != null && !string.IsNullOrWhiteSpace(asset.text))
            {
                ItemVisualCatalog parsed = TryFromJson(asset.text);
                if (parsed != null)
                {
                    return parsed;
                }
            }

            return Default();
        }

        public static ItemVisualCatalog TryFromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            try
            {
                ItemVisualCatalogData data = JsonUtility.FromJson<ItemVisualCatalogData>(json);
                if (data == null || data.items == null || data.items.Count == 0)
                {
                    return null;
                }

                return new ItemVisualCatalog(data);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to parse item_visuals.json: {ex.Message}");
                return null;
            }
        }

        public bool TryGetItem(string itemId, out ItemVisualEntry entry)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                entry = null;
                return false;
            }

            return _itemsById.TryGetValue(itemId.Trim(), out entry);
        }

        /// <summary>
        /// Resolves world-drop/seeded-pickup prefab path & placement params for any valid item:
        /// checks item_visuals.json first, then WeaponVisualCatalog weapons, then WeaponVisualCatalog attachments.
        /// </summary>
        public bool TryGetWorldResourcePath(
            string itemId,
            out string resourcePath,
            out Vector3 dropEuler,
            out float worldScale,
            out float groundLift,
            out bool isWeaponMod)
        {
            resourcePath = string.Empty;
            dropEuler = Vector3.zero;
            worldScale = 1.0f;
            groundLift = 0.005f;
            isWeaponMod = false;

            if (string.IsNullOrWhiteSpace(itemId))
            {
                return false;
            }

            if (TryGetItem(itemId, out ItemVisualEntry itemEntry) && !string.IsNullOrEmpty(itemEntry.WorldResourcePath))
            {
                resourcePath = itemEntry.WorldResourcePath;
                dropEuler = itemEntry.WorldDropEuler;
                worldScale = itemEntry.WorldScale;
                groundLift = itemEntry.GroundLiftMeters;
                return true;
            }

            if ((string.Equals(itemId.Trim(), "ammo_762", StringComparison.Ordinal) ||
                 string.Equals(itemId.Trim(), "ammo_308", StringComparison.Ordinal)) &&
                TryGetItem("ammo_556", out ItemVisualEntry ammoFallback) &&
                !string.IsNullOrEmpty(ammoFallback.WorldResourcePath))
            {
                resourcePath = ammoFallback.WorldResourcePath;
                dropEuler = ammoFallback.WorldDropEuler;
                worldScale = ammoFallback.WorldScale;
                groundLift = ammoFallback.GroundLiftMeters;
                return true;
            }

            WeaponVisualCatalog weaponCatalog = WeaponVisualCatalog.Shared;
            if (weaponCatalog.TryGetWeapon(itemId, out WeaponVisualEntry weaponEntry) &&
                !string.IsNullOrEmpty(weaponEntry.WorldResourcePath))
            {
                resourcePath = weaponEntry.WorldResourcePath;
                dropEuler = weaponEntry.WorldDropEuler;
                worldScale = 1.0f;
                groundLift = 0.015f;
                return true;
            }

            if (weaponCatalog.TryGetAttachmentByItemId(itemId, out AttachmentVisualEntry attachmentEntry))
            {
                resourcePath = !string.IsNullOrEmpty(attachmentEntry.ResourcePath)
                    ? attachmentEntry.ResourcePath
                    : "Weapons/Mods/WP_Mod_TacLight";
                dropEuler = Vector3.zero;
                worldScale = 1.0f;
                groundLift = 0.008f;
                isWeaponMod = true;
                return true;
            }

            return false;
        }

        public static ItemVisualCatalog Default()
        {
            var data = new ItemVisualCatalogData
            {
                schemaVersion = "1.0",
                items = new List<ItemVisualEntryData>
                {
                    new ItemVisualEntryData { itemId = "ammo_9mm", fbxName = "Item_Ammo_9mm", prefabName = "Item_Ammo_9mm", materialName = "Mat_Item_Ammo_9mm" },
                    new ItemVisualEntryData { itemId = "ammo_12g", fbxName = "Item_Ammo_12g", prefabName = "Item_Ammo_12g", materialName = "Mat_Item_Ammo_12g" },
                    new ItemVisualEntryData { itemId = "ammo_556", fbxName = "Item_Ammo_556", prefabName = "Item_Ammo_556", materialName = "Mat_Item_Ammo_556" },
                    new ItemVisualEntryData { itemId = "ammo_762", fbxName = "Item_Ammo_556", prefabName = "Item_Ammo_556", materialName = "Mat_Item_Ammo_556" },
                    new ItemVisualEntryData { itemId = "ammo_308", fbxName = "Item_Ammo_556", prefabName = "Item_Ammo_556", materialName = "Mat_Item_Ammo_556" },
                    new ItemVisualEntryData { itemId = "med_antidote", fbxName = "Item_Med_Antidote", prefabName = "Item_Med_Antidote", materialName = "Mat_Item_Med_Antidote" },
                    new ItemVisualEntryData { itemId = "med_bandage", fbxName = "Item_Med_Bandage", prefabName = "Item_Med_Bandage", materialName = "Mat_Item_Med_Bandage" },
                    new ItemVisualEntryData { itemId = "loot_med_kit", fbxName = "Item_MedKit", prefabName = "Item_MedKit", materialName = "Mat_Item_MedKit" },
                    new ItemVisualEntryData { itemId = "loot_electronics", fbxName = "Item_Electronics", prefabName = "Item_Electronics", materialName = "Mat_Item_Electronics" },
                    new ItemVisualEntryData { itemId = "loot_canned_food", fbxName = "Item_CannedFood", prefabName = "Item_CannedFood", materialName = "Mat_Item_CannedFood" },
                    new ItemVisualEntryData { itemId = "loot_water_bottle", fbxName = "Item_WaterBottle", prefabName = "Item_WaterBottle", materialName = "Mat_Item_WaterBottle" },
                    new ItemVisualEntryData { itemId = "loot_scrap_metal", fbxName = "Item_ScrapMetal", prefabName = "Item_ScrapMetal", materialName = "Mat_Item_ScrapMetal" },
                    new ItemVisualEntryData { itemId = "loot_med_supplies", fbxName = "Item_MedSupplies", prefabName = "Item_MedSupplies", materialName = "Mat_Item_MedSupplies" },
                    new ItemVisualEntryData { itemId = "loot_vehicle_parts", fbxName = "Item_VehicleParts", prefabName = "Item_VehicleParts", materialName = "Mat_Item_VehicleParts" },
                    new ItemVisualEntryData { itemId = "loot_fuel_canister", fbxName = "Item_FuelCanister", prefabName = "Item_FuelCanister", materialName = "Mat_Item_FuelCanister" },
                    new ItemVisualEntryData { itemId = "key_raider_outpost", fbxName = "Item_Key_RaiderOutpost", prefabName = "Item_Key_RaiderOutpost", materialName = "Mat_Item_Key_RaiderOutpost" },
                }
            };
            return new ItemVisualCatalog(data);
        }
    }
}
