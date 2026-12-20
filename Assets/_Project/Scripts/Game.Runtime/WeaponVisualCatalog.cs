using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    public enum WeaponGripType
    {
        OneHandMelee = 0,
        TwoHandMelee = 1,
        OneHandPistol = 2,
        TwoHandRifle = 3,
        TwoHandShotgun = 4
    }

    [Serializable]
    public sealed class WeaponVisualEntryData
    {
        public string weaponId = string.Empty;
        public int assetVersion = 1;
        public string slot = "Firearm";
        public string sourceFbxName = string.Empty;
        public string fpPrefabName = string.Empty;
        public string worldPrefabName = string.Empty;
        public string iconResourcePath = string.Empty;
        public string gripType = "OneHandPistol";
        public List<float> fpChildPos = new List<float>();
        public List<float> fpChildEuler = new List<float>();
        public float fpChildScale = 1.0f;
        public float adsFovDropDelta = 0.0f;
        public float adsPivotZ = 0.36f;
        public float adsOpticPivotZ = 0.38f;
        public float meleeSwingDuration = 0.24f;
        public List<float> meleeSwingEndEuler = new List<float>();
        public float meleeSwingLateralAmp = 0.34f;
        public List<float> worldBackpackPos = new List<float>();
        public List<float> worldBackpackEuler = new List<float>();
        public List<float> worldHandPos = new List<float>();
        public List<float> worldHandEuler = new List<float>();
        public float workbenchScale = 1.0f;
        public List<float> workbenchEuler = new List<float>();
        public List<float> worldDropEuler = new List<float>();
        public List<float> armoryRackEuler = new List<float>();
        public int armoryRackPriority = 0;
        public float defaultWearAmount = 0.25f;
        public float defaultDirtAmount = 0.20f;
    }

    [Serializable]
    public sealed class AttachmentVisualEntryData
    {
        public string itemId = string.Empty;
        public string flag = "None";
        public int assetVersion = 1;
        public string sourceFbxName = string.Empty;
        public string prefabName = string.Empty;
        public string mountAnchorName = string.Empty;
        public string sightAnchorName = string.Empty;
        public float defaultWearAmount = 0.20f;
        public float defaultDirtAmount = 0.16f;
    }

    [Serializable]
    public sealed class WeaponVisualCatalogData
    {
        public string schemaVersion = "2.0";
        public string fpArmsPrefabResourcePath = "Weapons/FP/FP_Viktor_Arms";
        public List<WeaponVisualEntryData> weapons = new List<WeaponVisualEntryData>();
        public List<AttachmentVisualEntryData> attachments = new List<AttachmentVisualEntryData>();
    }

    public sealed class WeaponVisualEntry
    {
        public string WeaponId { get; }
        public int AssetVersion { get; }
        public ActiveWeaponSlot Slot { get; }
        public string SourceFbxName { get; }
        public string FpPrefabName { get; }
        public string WorldPrefabName { get; }
        public string FirstPersonResourcePath { get; }
        public string WorldResourcePath { get; }
        public string IconResourcePath { get; }
        public WeaponGripType GripType { get; }
        public Vector3 FpChildPos { get; }
        public Vector3 FpChildEuler { get; }
        public float FpChildScale { get; }
        public float AdsFovDropDelta { get; }
        public float AdsPivotZ { get; }
        public float AdsOpticPivotZ { get; }
        public float MeleeSwingDuration { get; }
        public Vector3 MeleeSwingEndEuler { get; }
        public float MeleeSwingLateralAmp { get; }
        public Vector3 WorldBackpackPos { get; }
        public Vector3 WorldBackpackEuler { get; }
        public Vector3 WorldHandPos { get; }
        public Vector3 WorldHandEuler { get; }
        public float WorkbenchScale { get; }
        public Vector3 WorkbenchEuler { get; }
        public Vector3 WorldDropEuler { get; }
        public Vector3 ArmoryRackEuler { get; }
        public int ArmoryRackPriority { get; }
        public float DefaultWearAmount { get; }
        public float DefaultDirtAmount { get; }

        public WeaponVisualEntry(WeaponVisualEntryData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            WeaponId = (data.weaponId ?? string.Empty).Trim();
            AssetVersion = Math.Max(1, data.assetVersion);
            Slot = string.Equals(data.slot?.Trim(), "Melee", StringComparison.OrdinalIgnoreCase)
                ? ActiveWeaponSlot.Melee
                : ActiveWeaponSlot.Firearm;
            SourceFbxName = (data.sourceFbxName ?? string.Empty).Trim();
            FpPrefabName = (data.fpPrefabName ?? string.Empty).Trim();
            WorldPrefabName = (data.worldPrefabName ?? string.Empty).Trim();
            FirstPersonResourcePath = string.IsNullOrEmpty(FpPrefabName) ? string.Empty : "Weapons/FP/" + FpPrefabName;
            WorldResourcePath = string.IsNullOrEmpty(WorldPrefabName) ? string.Empty : "Weapons/World/" + WorldPrefabName;
            IconResourcePath = (data.iconResourcePath ?? string.Empty).Trim();
            GripType = Enum.TryParse(data.gripType?.Trim(), ignoreCase: true, out WeaponGripType parsedGrip)
                ? parsedGrip
                : (Slot == ActiveWeaponSlot.Melee ? WeaponGripType.OneHandMelee : WeaponGripType.OneHandPistol);
            FpChildPos = ToVec3(data.fpChildPos, Vector3.zero);
            FpChildEuler = ToVec3(data.fpChildEuler, Vector3.zero);
            FpChildScale = data.fpChildScale > 0.001f ? data.fpChildScale : 1.0f;
            AdsFovDropDelta = data.adsFovDropDelta;
            AdsPivotZ = data.adsPivotZ > 0.05f ? data.adsPivotZ : 0.36f;
            AdsOpticPivotZ = data.adsOpticPivotZ > 0.05f ? data.adsOpticPivotZ : 0.38f;
            MeleeSwingDuration = data.meleeSwingDuration > 0.05f ? data.meleeSwingDuration : 0.24f;
            MeleeSwingEndEuler = ToVec3(data.meleeSwingEndEuler, new Vector3(48f, -68f, 52f));
            MeleeSwingLateralAmp = data.meleeSwingLateralAmp > 0.01f ? data.meleeSwingLateralAmp : 0.34f;
            WorldBackpackPos = ToVec3(data.worldBackpackPos, Vector3.zero);
            WorldBackpackEuler = ToVec3(data.worldBackpackEuler, Vector3.zero);
            WorldHandPos = ToVec3(data.worldHandPos, Vector3.zero);
            WorldHandEuler = ToVec3(data.worldHandEuler, Vector3.zero);
            WorkbenchScale = data.workbenchScale > 0.01f ? data.workbenchScale : 1.0f;
            WorkbenchEuler = ToVec3(data.workbenchEuler, new Vector3(0f, 8f, 90f));
            WorldDropEuler = ToVec3(data.worldDropEuler, new Vector3(0f, 0f, 90f));
            ArmoryRackEuler = ToVec3(
                data.armoryRackEuler,
                Slot == ActiveWeaponSlot.Melee ? new Vector3(0f, 90f, 0f) : new Vector3(-90f, 90f, 0f));
            ArmoryRackPriority = Math.Max(0, data.armoryRackPriority);
            DefaultWearAmount = Mathf.Clamp01(data.defaultWearAmount);
            DefaultDirtAmount = Mathf.Clamp01(data.defaultDirtAmount);
        }

        private static Vector3 ToVec3(List<float> list, Vector3 fallback)
        {
            if (list == null || list.Count < 3) return fallback;
            return new Vector3(list[0], list[1], list[2]);
        }
    }

    public sealed class AttachmentVisualEntry
    {
        public string ItemId { get; }
        public WeaponAttachmentFlags Flag { get; }
        public int AssetVersion { get; }
        public string SourceFbxName { get; }
        public string PrefabName { get; }
        public string ResourcePath { get; }
        public string MountAnchorName { get; }
        public string SightAnchorName { get; }
        public float DefaultWearAmount { get; }
        public float DefaultDirtAmount { get; }

        public AttachmentVisualEntry(AttachmentVisualEntryData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            ItemId = (data.itemId ?? string.Empty).Trim();
            Flag = Enum.TryParse(data.flag?.Trim(), ignoreCase: true, out WeaponAttachmentFlags parsedFlag)
                ? parsedFlag
                : WeaponAttachmentFlags.None;
            AssetVersion = Math.Max(1, data.assetVersion);
            SourceFbxName = (data.sourceFbxName ?? string.Empty).Trim();
            PrefabName = (data.prefabName ?? string.Empty).Trim();
            ResourcePath = string.IsNullOrEmpty(PrefabName) ? string.Empty : "Weapons/Mods/" + PrefabName;
            MountAnchorName = (data.mountAnchorName ?? string.Empty).Trim();
            SightAnchorName = (data.sightAnchorName ?? string.Empty).Trim();
            DefaultWearAmount = Mathf.Clamp01(data.defaultWearAmount);
            DefaultDirtAmount = Mathf.Clamp01(data.defaultDirtAmount);
        }
    }

    /// <summary>
    /// Data-driven Unity runtime & builder catalog loaded from Resources/Weapons/weapon_visuals.json
    /// (mirrored 1:1 from Assets/_Project/Data/weapon_visuals.json by WeaponVisualAssetBuilder).
    /// Eliminates all hardcoded weapon/attachment switch tables across Runtime and Editor scripts.
    /// </summary>
    [AutoStaticsCleanup]
    public sealed partial class WeaponVisualCatalog
    {
        public const string ResourcesJsonPath = "Weapons/weapon_visuals";

        private static WeaponVisualCatalog _shared;

        private readonly Dictionary<string, WeaponVisualEntry> _weaponsById =
            new Dictionary<string, WeaponVisualEntry>(StringComparer.Ordinal);
        private readonly List<WeaponVisualEntry> _weapons = new List<WeaponVisualEntry>();
        private readonly Dictionary<WeaponAttachmentFlags, AttachmentVisualEntry> _attachmentsByFlag =
            new Dictionary<WeaponAttachmentFlags, AttachmentVisualEntry>();
        private readonly Dictionary<string, AttachmentVisualEntry> _attachmentsByItemId =
            new Dictionary<string, AttachmentVisualEntry>(StringComparer.Ordinal);
        private readonly List<AttachmentVisualEntry> _attachments = new List<AttachmentVisualEntry>();
        private readonly List<string> _armoryRackOrderedIds = new List<string>();

        public string SchemaVersion { get; }
        public string FpArmsPrefabResourcePath { get; }
        public IReadOnlyList<WeaponVisualEntry> Weapons => _weapons;
        public IReadOnlyList<AttachmentVisualEntry> Attachments => _attachments;
        public IReadOnlyList<string> ArmoryRackOrderedWeaponIds => _armoryRackOrderedIds;

        public static WeaponVisualCatalog Shared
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

        private WeaponVisualCatalog(WeaponVisualCatalogData data)
        {
            SchemaVersion = string.IsNullOrWhiteSpace(data.schemaVersion) ? "2.0" : data.schemaVersion.Trim();
            FpArmsPrefabResourcePath = string.IsNullOrWhiteSpace(data.fpArmsPrefabResourcePath)
                ? "Weapons/FP/FP_Viktor_Arms"
                : data.fpArmsPrefabResourcePath.Trim();

            if (data.weapons != null)
            {
                for (int i = 0; i < data.weapons.Count; i++)
                {
                    WeaponVisualEntryData raw = data.weapons[i];
                    if (raw == null || string.IsNullOrWhiteSpace(raw.weaponId)) continue;
                    var entry = new WeaponVisualEntry(raw);
                    _weaponsById[entry.WeaponId] = entry;
                    _weapons.Add(entry);
                }
            }

            if (data.attachments != null)
            {
                for (int i = 0; i < data.attachments.Count; i++)
                {
                    AttachmentVisualEntryData raw = data.attachments[i];
                    if (raw == null || string.IsNullOrWhiteSpace(raw.itemId)) continue;
                    var entry = new AttachmentVisualEntry(raw);
                    _attachmentsByItemId[entry.ItemId] = entry;
                    if (entry.Flag != WeaponAttachmentFlags.None)
                    {
                        _attachmentsByFlag[entry.Flag] = entry;
                    }
                    _attachments.Add(entry);
                }
            }

            // Pre-sort armory rack priority list once (0 allocations at runtime)
            var rackEntries = new List<WeaponVisualEntry>(_weapons.Count);
            for (int i = 0; i < _weapons.Count; i++)
            {
                if (_weapons[i].ArmoryRackPriority > 0)
                {
                    rackEntries.Add(_weapons[i]);
                }
            }

            rackEntries.Sort((a, b) => a.ArmoryRackPriority.CompareTo(b.ArmoryRackPriority));
            for (int i = 0; i < rackEntries.Count; i++)
            {
                _armoryRackOrderedIds.Add(rackEntries[i].WeaponId);
            }
        }

        public static WeaponVisualCatalog LoadFromResources()
        {
            TextAsset asset = Resources.Load<TextAsset>(ResourcesJsonPath);
            if (asset != null && !string.IsNullOrWhiteSpace(asset.text))
            {
                WeaponVisualCatalog parsed = TryFromJson(asset.text);
                if (parsed != null)
                {
                    return parsed;
                }
            }

            return Default();
        }

        public static WeaponVisualCatalog TryFromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            try
            {
                WeaponVisualCatalogData data = JsonUtility.FromJson<WeaponVisualCatalogData>(json);
                if (data == null || data.weapons == null || data.weapons.Count == 0)
                {
                    return null;
                }

                return new WeaponVisualCatalog(data);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to parse weapon_visuals.json: {ex.Message}");
                return null;
            }
        }

        public bool TryGetWeapon(string weaponId, out WeaponVisualEntry entry)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                entry = null;
                return false;
            }

            return _weaponsById.TryGetValue(weaponId.Trim(), out entry);
        }

        public bool TryGetWeaponOrFallback(string weaponId, out WeaponVisualEntry entry)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                entry = null;
                return false;
            }

            if (TryGetWeapon(weaponId, out entry))
            {
                return true;
            }

            string trimmed = weaponId.Trim();
            bool isMelee = trimmed.StartsWith("melee_", StringComparison.OrdinalIgnoreCase);
            string fallbackId = isMelee ? "melee_crowbar" : "gun_pistol_9mm";
            if (_weaponsById.TryGetValue(fallbackId, out entry))
            {
                return true;
            }

            ActiveWeaponSlot targetSlot = isMelee ? ActiveWeaponSlot.Melee : ActiveWeaponSlot.Firearm;
            for (int i = 0; i < _weapons.Count; i++)
            {
                if (_weapons[i].Slot == targetSlot)
                {
                    entry = _weapons[i];
                    return true;
                }
            }

            if (_weapons.Count > 0)
            {
                entry = _weapons[0];
                return true;
            }

            entry = null;
            return false;
        }

        public bool TryGetAttachment(WeaponAttachmentFlags singleFlag, out AttachmentVisualEntry entry)
        {
            return _attachmentsByFlag.TryGetValue(singleFlag, out entry);
        }

        public bool TryGetAttachmentByItemId(string itemId, out AttachmentVisualEntry entry)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                entry = null;
                return false;
            }

            return _attachmentsByItemId.TryGetValue(itemId.Trim(), out entry);
        }

        public string GetFirstPersonResourcePath(string weaponId)
        {
            return TryGetWeaponOrFallback(weaponId, out WeaponVisualEntry e) ? e.FirstPersonResourcePath : string.Empty;
        }

        public string GetWorldResourcePath(string weaponId)
        {
            return TryGetWeaponOrFallback(weaponId, out WeaponVisualEntry e) ? e.WorldResourcePath : string.Empty;
        }

        public string GetAttachmentResourcePath(WeaponAttachmentFlags singleFlag)
        {
            return TryGetAttachment(singleFlag, out AttachmentVisualEntry a) ? a.ResourcePath : string.Empty;
        }

        public string GetMountAnchorName(WeaponAttachmentFlags singleFlag)
        {
            return TryGetAttachment(singleFlag, out AttachmentVisualEntry a) ? a.MountAnchorName : string.Empty;
        }

        public string GetSightAnchorName(WeaponAttachmentFlags singleFlag)
        {
            return TryGetAttachment(singleFlag, out AttachmentVisualEntry a) ? a.SightAnchorName : string.Empty;
        }

        public static WeaponVisualCatalog Default()
        {
            var data = new WeaponVisualCatalogData
            {
                schemaVersion = "2.0",
                fpArmsPrefabResourcePath = "Weapons/FP/FP_Viktor_Arms",
                weapons = new List<WeaponVisualEntryData>
                {
                    new WeaponVisualEntryData { weaponId = "melee_crowbar", assetVersion = 2, slot = "Melee", sourceFbxName = "WP_Crowbar", fpPrefabName = "WP_Crowbar_Hero", worldPrefabName = "WP_Crowbar_World", iconResourcePath = "Art/UI/T_UI_Icon_Crowbar", gripType = "OneHandMelee", meleeSwingDuration = 0.24f, armoryRackPriority = 6 },
                    new WeaponVisualEntryData { weaponId = "melee_combat_knife", assetVersion = 2, slot = "Melee", sourceFbxName = "WP_CombatKnife", fpPrefabName = "WP_CombatKnife_Hero", worldPrefabName = "WP_CombatKnife_World", iconResourcePath = "Art/UI/T_UI_Icon_CombatKnife", gripType = "OneHandMelee", meleeSwingDuration = 0.16f, armoryRackPriority = 0 },
                    new WeaponVisualEntryData { weaponId = "melee_fire_axe", assetVersion = 2, slot = "Melee", sourceFbxName = "WP_FireAxe", fpPrefabName = "WP_FireAxe_Hero", worldPrefabName = "WP_FireAxe_World", iconResourcePath = "Art/UI/T_UI_Icon_FireAxe", gripType = "TwoHandMelee", meleeSwingDuration = 0.34f, armoryRackPriority = 5 },
                    new WeaponVisualEntryData { weaponId = "melee_police_baton", assetVersion = 2, slot = "Melee", sourceFbxName = "WP_Crowbar", fpPrefabName = "WP_Crowbar_Hero", worldPrefabName = "WP_Crowbar_World", iconResourcePath = "Art/UI/T_UI_Icon_Crowbar", gripType = "OneHandMelee", meleeSwingDuration = 0.19f, meleeSwingEndEuler = new List<float> { 36f, -54f, 40f }, meleeSwingLateralAmp = 0.28f, armoryRackPriority = 0 },
                    new WeaponVisualEntryData { weaponId = "melee_machete", assetVersion = 2, slot = "Melee", sourceFbxName = "WP_CombatKnife", fpPrefabName = "WP_CombatKnife_Hero", worldPrefabName = "WP_CombatKnife_World", iconResourcePath = "Art/UI/T_UI_Icon_CombatKnife", gripType = "OneHandMelee", meleeSwingDuration = 0.21f, meleeSwingEndEuler = new List<float> { 42f, -62f, 46f }, meleeSwingLateralAmp = 0.34f, armoryRackPriority = 0 },
                    new WeaponVisualEntryData { weaponId = "melee_pipe_wrench", assetVersion = 2, slot = "Melee", sourceFbxName = "WP_Crowbar", fpPrefabName = "WP_Crowbar_Hero", worldPrefabName = "WP_Crowbar_World", iconResourcePath = "Art/UI/T_UI_Icon_Crowbar", gripType = "OneHandMelee", meleeSwingDuration = 0.27f, meleeSwingEndEuler = new List<float> { 54f, -70f, 56f }, meleeSwingLateralAmp = 0.32f, armoryRackPriority = 0 },
                    new WeaponVisualEntryData { weaponId = "melee_baseball_bat", assetVersion = 2, slot = "Melee", sourceFbxName = "WP_FireAxe", fpPrefabName = "WP_FireAxe_Hero", worldPrefabName = "WP_FireAxe_World", iconResourcePath = "Art/UI/T_UI_Icon_FireAxe", gripType = "TwoHandMelee", meleeSwingDuration = 0.26f, meleeSwingEndEuler = new List<float> { 56f, -78f, 60f }, meleeSwingLateralAmp = 0.44f, armoryRackPriority = 0 },
                    new WeaponVisualEntryData { weaponId = "melee_sledgehammer", assetVersion = 2, slot = "Melee", sourceFbxName = "WP_FireAxe", fpPrefabName = "WP_FireAxe_Hero", worldPrefabName = "WP_FireAxe_World", iconResourcePath = "Art/UI/T_UI_Icon_FireAxe", gripType = "TwoHandMelee", meleeSwingDuration = 0.42f, meleeSwingEndEuler = new List<float> { 72f, -88f, 74f }, meleeSwingLateralAmp = 0.48f, armoryRackPriority = 0 },
                    new WeaponVisualEntryData { weaponId = "gun_pistol_9mm", assetVersion = 2, slot = "Firearm", sourceFbxName = "WP_Pistol9mm", fpPrefabName = "WP_Pistol9mm_Hero", worldPrefabName = "WP_Pistol9mm_World", iconResourcePath = "Art/UI/T_UI_Icon_Pistol", gripType = "OneHandPistol", armoryRackPriority = 4 },
                    new WeaponVisualEntryData { weaponId = "gun_smg_9mm", assetVersion = 2, slot = "Firearm", sourceFbxName = "WP_Smg9mm", fpPrefabName = "WP_Smg9mm_Hero", worldPrefabName = "WP_Smg9mm_World", iconResourcePath = "Art/UI/T_UI_Icon_Smg9mm", gripType = "TwoHandRifle", armoryRackPriority = 3 },
                    new WeaponVisualEntryData { weaponId = "gun_shotgun_12g", assetVersion = 2, slot = "Firearm", sourceFbxName = "WP_Shotgun12g", fpPrefabName = "WP_Shotgun12g_Hero", worldPrefabName = "WP_Shotgun12g_World", iconResourcePath = "Art/UI/T_UI_Icon_Shotgun12g", gripType = "TwoHandShotgun", adsFovDropDelta = -4f, armoryRackPriority = 2 },
                    new WeaponVisualEntryData { weaponId = "gun_carbine_556", assetVersion = 2, slot = "Firearm", sourceFbxName = "WP_Carbine556", fpPrefabName = "WP_Carbine556_Hero", worldPrefabName = "WP_Carbine556_World", iconResourcePath = "Art/UI/T_UI_Icon_Carbine556", gripType = "TwoHandRifle", adsFovDropDelta = 2f, armoryRackPriority = 1 },
                    new WeaponVisualEntryData { weaponId = "gun_dmr_sks", assetVersion = 2, slot = "Firearm", sourceFbxName = "WP_Carbine556", fpPrefabName = "WP_Carbine556_Hero", worldPrefabName = "WP_Carbine556_World", iconResourcePath = "Art/UI/T_UI_Icon_Carbine556", gripType = "TwoHandRifle", adsFovDropDelta = 3f, armoryRackPriority = 0, defaultWearAmount = 0.30f, defaultDirtAmount = 0.24f },
                    new WeaponVisualEntryData { weaponId = "gun_sniper_308", assetVersion = 2, slot = "Firearm", sourceFbxName = "WP_Carbine556", fpPrefabName = "WP_Carbine556_Hero", worldPrefabName = "WP_Carbine556_World", iconResourcePath = "Art/UI/T_UI_Icon_Carbine556", gripType = "TwoHandRifle", adsFovDropDelta = 4f, armoryRackPriority = 0, defaultWearAmount = 0.26f, defaultDirtAmount = 0.20f },
                },
                attachments = new List<AttachmentVisualEntryData>
                {
                    new AttachmentVisualEntryData { itemId = "mod_suppressor", flag = "Suppressor", assetVersion = 2, sourceFbxName = "WP_Mod_Suppressor", prefabName = "WP_Mod_Suppressor", mountAnchorName = "Anchor_Muzzle" },
                    new AttachmentVisualEntryData { itemId = "mod_red_dot", flag = "Optic", assetVersion = 2, sourceFbxName = "WP_Mod_RedDot", prefabName = "WP_Mod_RedDot", mountAnchorName = "Anchor_Optic", sightAnchorName = "Anchor_Reticle" },
                    new AttachmentVisualEntryData { itemId = "mod_extended_mag", flag = "ExtendedMagazine", assetVersion = 2, sourceFbxName = "WP_Mod_ExtMag", prefabName = "WP_Mod_ExtMag", mountAnchorName = "Anchor_Mag" },
                    new AttachmentVisualEntryData { itemId = "mod_tactical_light", flag = "TacticalLight", assetVersion = 2, sourceFbxName = "WP_Mod_TacLight", prefabName = "WP_Mod_TacLight", mountAnchorName = "Anchor_Rail" },
                    new AttachmentVisualEntryData { itemId = "mod_muzzle_brake", flag = "MuzzleBrake", assetVersion = 2, sourceFbxName = "WP_Mod_Suppressor", prefabName = "WP_Mod_Suppressor", mountAnchorName = "Anchor_Muzzle", defaultWearAmount = 0.22f, defaultDirtAmount = 0.24f },
                    new AttachmentVisualEntryData { itemId = "mod_scope_3x", flag = "Scope3x", assetVersion = 2, sourceFbxName = "WP_Mod_RedDot", prefabName = "WP_Mod_RedDot", mountAnchorName = "Anchor_Optic", sightAnchorName = "Anchor_Reticle", defaultWearAmount = 0.20f, defaultDirtAmount = 0.15f },
                    new AttachmentVisualEntryData { itemId = "mod_scope_6x", flag = "Scope6x", assetVersion = 2, sourceFbxName = "WP_Mod_RedDot", prefabName = "WP_Mod_RedDot", mountAnchorName = "Anchor_Optic", sightAnchorName = "Anchor_Reticle", defaultWearAmount = 0.20f, defaultDirtAmount = 0.15f },
                    new AttachmentVisualEntryData { itemId = "mod_quick_mag", flag = "QuickMag", assetVersion = 2, sourceFbxName = "WP_Mod_ExtMag", prefabName = "WP_Mod_ExtMag", mountAnchorName = "Anchor_Mag", defaultWearAmount = 0.24f, defaultDirtAmount = 0.20f },
                    new AttachmentVisualEntryData { itemId = "mod_laser_sight", flag = "LaserSight", assetVersion = 2, sourceFbxName = "WP_Mod_TacLight", prefabName = "WP_Mod_TacLight", mountAnchorName = "Anchor_Rail", defaultWearAmount = 0.20f, defaultDirtAmount = 0.16f },
                    new AttachmentVisualEntryData { itemId = "mod_vertical_grip", flag = "VerticalGrip", assetVersion = 2, sourceFbxName = "", prefabName = "", mountAnchorName = "", defaultWearAmount = 0.22f, defaultDirtAmount = 0.18f },
                    new AttachmentVisualEntryData { itemId = "mod_bipod", flag = "Bipod", assetVersion = 2, sourceFbxName = "", prefabName = "", mountAnchorName = "", defaultWearAmount = 0.24f, defaultDirtAmount = 0.20f },
                    new AttachmentVisualEntryData { itemId = "mod_tactical_stock", flag = "TacticalStock", assetVersion = 2, sourceFbxName = "", prefabName = "", mountAnchorName = "", defaultWearAmount = 0.22f, defaultDirtAmount = 0.18f },
                }
            };
            return new WeaponVisualCatalog(data);
        }
    }
}
