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
        TwoHandShotgun = 4,
        TwoHandSksWood = 5,
        TwoHandSniperThumbhole = 6,
        TwoHandMeleePaired = 7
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
        public List<float> fpRightPalmOffset = new List<float>();
        public List<float> fpRightHandEulerOffset = new List<float>();
        public float[] fpRightFingerCurls = null;
        public float fpRightThumbAdduction = 0.0f;
        public List<float> fpLeftPalmOffset = new List<float>();
        public List<float> fpLeftHandEulerOffset = new List<float>();
        public float[] fpLeftFingerCurls = null;
        public float fpLeftThumbAdduction = 0.0f;
        public List<float> fpRightElbowPoleOffset = new List<float>();
        public List<float> fpLeftElbowPoleOffset = new List<float>();
    }

    [Serializable]
    public sealed class WeaponSpecificAttachmentOverrideData
    {
        public string weaponId = string.Empty;
        public string sourceFbxName = string.Empty;
        public string prefabName = string.Empty;
        public bool hideStandardMagazine = false;
        public float defaultWearAmount = -1f;
        public float defaultDirtAmount = -1f;
    }

    [Serializable]
    public sealed class AttachmentVisualEntryData
    {
        public string itemId = string.Empty;
        public string flag = "None";
        public int assetVersion = 1;
        public string sourceFbxName = string.Empty;
        public string prefabName = string.Empty;
        public string iconResourcePath = string.Empty;
        public string mountAnchorName = string.Empty;
        public string sightAnchorName = string.Empty;
        public float defaultWearAmount = 0.20f;
        public float defaultDirtAmount = 0.16f;
        public bool hideStandardMagazine = false;
        public List<WeaponSpecificAttachmentOverrideData> weaponOverrides = new List<WeaponSpecificAttachmentOverrideData>();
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
        public Vector3 FpRightPalmOffset { get; }
        public Vector3 FpRightHandEulerOffset { get; }
        public float[] FpRightFingerCurls { get; }
        public float FpRightThumbAdduction { get; }
        public Vector3 FpLeftPalmOffset { get; }
        public Vector3 FpLeftHandEulerOffset { get; }
        public float[] FpLeftFingerCurls { get; }
        public float FpLeftThumbAdduction { get; }
        public Vector3 FpRightElbowPoleOffset { get; }
        public Vector3 FpLeftElbowPoleOffset { get; }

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
            FpRightPalmOffset = ToVec3(data.fpRightPalmOffset, Vector3.zero);
            FpRightHandEulerOffset = ToVec3(data.fpRightHandEulerOffset, Vector3.zero);
            FpRightFingerCurls = CloneFingerCurls(data.fpRightFingerCurls);
            FpRightThumbAdduction = data.fpRightThumbAdduction;
            FpLeftPalmOffset = ToVec3(data.fpLeftPalmOffset, Vector3.zero);
            FpLeftHandEulerOffset = ToVec3(data.fpLeftHandEulerOffset, Vector3.zero);
            FpLeftFingerCurls = CloneFingerCurls(data.fpLeftFingerCurls);
            FpLeftThumbAdduction = data.fpLeftThumbAdduction;
            FpRightElbowPoleOffset = ToVec3(data.fpRightElbowPoleOffset, Vector3.zero);
            FpLeftElbowPoleOffset = ToVec3(data.fpLeftElbowPoleOffset, Vector3.zero);
        }

        private static float[] CloneFingerCurls(float[] values)
        {
            if (values == null || values.Length == 0) return null;
            var copy = new float[values.Length];
            Array.Copy(values, copy, values.Length);
            return copy;
        }

        private static Vector3 ToVec3(List<float> list, Vector3 fallback)
        {
            if (list == null || list.Count < 3) return fallback;
            return new Vector3(list[0], list[1], list[2]);
        }
    }

    public sealed class WeaponSpecificAttachmentOverride
    {
        public string WeaponId { get; }
        public string SourceFbxName { get; }
        public string PrefabName { get; }
        public string ResourcePath { get; }
        public bool HideStandardMagazine { get; }
        public float DefaultWearAmount { get; }
        public float DefaultDirtAmount { get; }

        public WeaponSpecificAttachmentOverride(WeaponSpecificAttachmentOverrideData data, float fallbackWear, float fallbackDirt)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            WeaponId = (data.weaponId ?? string.Empty).Trim();
            SourceFbxName = (data.sourceFbxName ?? string.Empty).Trim();
            PrefabName = (data.prefabName ?? string.Empty).Trim();
            ResourcePath = string.IsNullOrEmpty(PrefabName) ? string.Empty : "Weapons/Mods/" + PrefabName;
            HideStandardMagazine = data.hideStandardMagazine;
            DefaultWearAmount = data.defaultWearAmount >= 0f ? Mathf.Clamp01(data.defaultWearAmount) : fallbackWear;
            DefaultDirtAmount = data.defaultDirtAmount >= 0f ? Mathf.Clamp01(data.defaultDirtAmount) : fallbackDirt;
        }
    }

    public sealed class AttachmentVisualEntry
    {
        private readonly Dictionary<string, WeaponSpecificAttachmentOverride> _overridesByWeaponId =
            new Dictionary<string, WeaponSpecificAttachmentOverride>(StringComparer.Ordinal);
        private readonly List<WeaponSpecificAttachmentOverride> _overrides =
            new List<WeaponSpecificAttachmentOverride>();

        public string ItemId { get; }
        public WeaponAttachmentFlags Flag { get; }
        public int AssetVersion { get; }
        public string SourceFbxName { get; }
        public string PrefabName { get; }
        public string ResourcePath { get; }
        public string IconResourcePath { get; }
        public string MountAnchorName { get; }
        public string SightAnchorName { get; }
        public float DefaultWearAmount { get; }
        public float DefaultDirtAmount { get; }
        public bool HideStandardMagazine { get; }
        public IReadOnlyList<WeaponSpecificAttachmentOverride> WeaponOverrides => _overrides;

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
            IconResourcePath = (data.iconResourcePath ?? string.Empty).Trim();
            MountAnchorName = (data.mountAnchorName ?? string.Empty).Trim();
            SightAnchorName = (data.sightAnchorName ?? string.Empty).Trim();
            DefaultWearAmount = Mathf.Clamp01(data.defaultWearAmount);
            DefaultDirtAmount = Mathf.Clamp01(data.defaultDirtAmount);
            HideStandardMagazine = data.hideStandardMagazine;

            if (data.weaponOverrides != null)
            {
                for (int i = 0; i < data.weaponOverrides.Count; i++)
                {
                    WeaponSpecificAttachmentOverrideData raw = data.weaponOverrides[i];
                    if (raw == null || string.IsNullOrWhiteSpace(raw.weaponId)) continue;
                    var ov = new WeaponSpecificAttachmentOverride(raw, DefaultWearAmount, DefaultDirtAmount);
                    _overridesByWeaponId[ov.WeaponId] = ov;
                    _overrides.Add(ov);
                }
            }
        }

        public bool TryGetWeaponOverride(string weaponId, out WeaponSpecificAttachmentOverride weaponOverride)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                weaponOverride = null;
                return false;
            }

            return _overridesByWeaponId.TryGetValue(weaponId.Trim(), out weaponOverride);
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

        public string GetAttachmentResourcePath(string weaponId, WeaponAttachmentFlags singleFlag)
        {
            if (!TryGetAttachment(singleFlag, out AttachmentVisualEntry a))
            {
                return string.Empty;
            }

            if (a.TryGetWeaponOverride(weaponId, out WeaponSpecificAttachmentOverride ov) &&
                !string.IsNullOrWhiteSpace(ov.ResourcePath))
            {
                return ov.ResourcePath;
            }

            return a.ResourcePath;
        }

        public string GetAttachmentPrefabName(string weaponId, WeaponAttachmentFlags singleFlag)
        {
            if (!TryGetAttachment(singleFlag, out AttachmentVisualEntry a))
            {
                return string.Empty;
            }

            if (a.TryGetWeaponOverride(weaponId, out WeaponSpecificAttachmentOverride ov) &&
                !string.IsNullOrWhiteSpace(ov.PrefabName))
            {
                return ov.PrefabName;
            }

            return a.PrefabName;
        }

        public bool HasWeaponSpecificAttachment(string weaponId, WeaponAttachmentFlags singleFlag)
        {
            return TryGetAttachment(singleFlag, out AttachmentVisualEntry a) &&
                   a.TryGetWeaponOverride(weaponId, out WeaponSpecificAttachmentOverride ov) &&
                   !string.IsNullOrWhiteSpace(ov.PrefabName);
        }

        public bool ShouldHideStandardMagazine(string weaponId, WeaponAttachmentFlags mountedFlags)
        {
            if (mountedFlags == WeaponAttachmentFlags.None)
            {
                return false;
            }

            WeaponAttachmentFlags[] singleFlags = WeaponCatalogConfig.GetSingleFlags();
            for (int i = 0; i < singleFlags.Length; i++)
            {
                WeaponAttachmentFlags flag = singleFlags[i];
                if ((mountedFlags & flag) == 0) continue;
                if (!TryGetAttachment(flag, out AttachmentVisualEntry a)) continue;

                if (a.TryGetWeaponOverride(weaponId, out WeaponSpecificAttachmentOverride ov))
                {
                    if (ov.HideStandardMagazine) return true;
                }
                else if (a.HideStandardMagazine)
                {
                    return true;
                }
            }

            return false;
        }

        public static void SetStandardMagazineVisible(Transform firearmRoot, bool visible)
        {
            if (firearmRoot == null) return;
            Transform[] children = firearmRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                Transform t = children[i];
                if (t != null && string.Equals(t.name, "Mag_Standard", StringComparison.OrdinalIgnoreCase))
                {
                    t.gameObject.SetActive(visible);
                }
            }
        }

        public void SyncStandardMagazineVisibility(Transform firearmRoot, string weaponId, WeaponAttachmentFlags mountedFlags)
        {
            bool hide = ShouldHideStandardMagazine(weaponId, mountedFlags);
            SetStandardMagazineVisible(firearmRoot, !hide);
        }

        public bool TryGetAttachmentForWeapon(
            string weaponId,
            WeaponAttachmentFlags singleFlag,
            out string resourcePath,
            out string mountAnchorName,
            out bool hideStandardMagazine)
        {
            resourcePath = string.Empty;
            mountAnchorName = string.Empty;
            hideStandardMagazine = false;

            if (!TryGetAttachment(singleFlag, out AttachmentVisualEntry a))
            {
                return false;
            }

            mountAnchorName = a.MountAnchorName;
            if (a.TryGetWeaponOverride(weaponId, out WeaponSpecificAttachmentOverride ov) &&
                !string.IsNullOrWhiteSpace(ov.ResourcePath))
            {
                resourcePath = ov.ResourcePath;
                hideStandardMagazine = ov.HideStandardMagazine;
                return !string.IsNullOrWhiteSpace(mountAnchorName);
            }

            resourcePath = a.ResourcePath;
            hideStandardMagazine = a.HideStandardMagazine;
            return !string.IsNullOrWhiteSpace(resourcePath) && !string.IsNullOrWhiteSpace(mountAnchorName);
        }

        public GameObject MountAttachmentOnWeapon(
            Transform firearmRoot,
            string weaponId,
            WeaponAttachmentFlags flag,
            Func<WeaponAttachmentFlags, GameObject> customPrefabResolver = null,
            string namePrefix = "Mounted_")
        {
            if (firearmRoot == null || flag == WeaponAttachmentFlags.None)
            {
                return null;
            }

            GameObject customPrefab = customPrefabResolver != null ? customPrefabResolver(flag) : null;
            string anchorName = GetMountAnchorName(flag);
            string resourcePath = GetAttachmentResourcePath(weaponId, flag);
            if (customPrefab == null && (string.IsNullOrWhiteSpace(resourcePath) || string.IsNullOrWhiteSpace(anchorName)))
            {
                return null;
            }

            Transform anchor = FindDescendantIgnoreCase(firearmRoot, anchorName);
            if (anchor == null)
            {
                return null;
            }

            GameObject prefab = customPrefab != null ? customPrefab : Resources.Load<GameObject>(resourcePath);
            if (prefab == null)
            {
                return null;
            }

            GameObject inst = UnityEngine.Object.Instantiate(prefab, anchor, worldPositionStays: false);
            inst.name = $"{namePrefix}{flag}";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            return inst;
        }

        private static Transform FindDescendantIgnoreCase(Transform root, string targetName)
        {
            if (root == null || string.IsNullOrWhiteSpace(targetName)) return null;
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && string.Equals(all[i].name, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return all[i];
                }
            }

            return null;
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
                    new WeaponVisualEntryData { weaponId = "melee_crowbar", assetVersion = 2, slot = "Melee", sourceFbxName = "WP_Crowbar", fpPrefabName = "WP_Crowbar_Hero", worldPrefabName = "WP_Crowbar_World", iconResourcePath = "Art/UI/T_UI_Icon_Crowbar", gripType = "OneHandMelee", fpChildPos = new List<float> { -0.07f, 0.08f, -0.02f }, fpChildEuler = new List<float> { 18f, -14f, 12f }, fpChildScale = 0.9f, meleeSwingDuration = 0.24f, armoryRackPriority = 6, defaultWearAmount = 0.34f, defaultDirtAmount = 0.26f },
                    new WeaponVisualEntryData { weaponId = "melee_combat_knife", assetVersion = 2, slot = "Melee", sourceFbxName = "WP_CombatKnife", fpPrefabName = "WP_CombatKnife_Hero", worldPrefabName = "WP_CombatKnife_World", iconResourcePath = "Art/UI/T_UI_Icon_CombatKnife", gripType = "OneHandMelee", fpChildPos = new List<float> { -0.09f, 0.11f, -0.04f }, fpChildEuler = new List<float> { 16f, -16f, 14f }, fpChildScale = 1.0f, meleeSwingDuration = 0.16f, meleeSwingEndEuler = new List<float> { 28f, -44f, 30f }, meleeSwingLateralAmp = 0.22f, armoryRackPriority = 0, defaultWearAmount = 0.24f, defaultDirtAmount = 0.18f },
                    new WeaponVisualEntryData { weaponId = "melee_fire_axe", assetVersion = 2, slot = "Melee", sourceFbxName = "WP_FireAxe", fpPrefabName = "WP_FireAxe_Hero", worldPrefabName = "WP_FireAxe_World", iconResourcePath = "Art/UI/T_UI_Icon_FireAxe", gripType = "TwoHandMelee", fpChildPos = new List<float> { -0.15f, 0.05f, 0.22f }, fpChildEuler = new List<float> { 8f, -24f, -36f }, fpChildScale = 0.88f, meleeSwingDuration = 0.34f, meleeSwingEndEuler = new List<float> { 52f, -70f, 48f }, meleeSwingLateralAmp = 0.36f, armoryRackPriority = 5, defaultWearAmount = 0.32f, defaultDirtAmount = 0.24f, fpRightPalmOffset = new List<float> { 0f, 0f, 0f }, fpRightHandEulerOffset = new List<float> { 0f, 0f, 0f }, fpRightFingerCurls = new[] { 32f, 58f, 60f, 62f, 64f }, fpRightThumbAdduction = 0f, fpLeftPalmOffset = new List<float> { 0f, 0f, 0f }, fpLeftHandEulerOffset = new List<float> { 0f, 0f, 0f }, fpLeftFingerCurls = new[] { 32f, 58f, 60f, 62f, 64f }, fpLeftThumbAdduction = 0f, fpRightElbowPoleOffset = new List<float> { 0f, 0f, 0f }, fpLeftElbowPoleOffset = new List<float> { 0f, 0f, 0f } },
                    new WeaponVisualEntryData { weaponId = "melee_police_baton", assetVersion = 2, slot = "Melee", sourceFbxName = "WP_PoliceBaton", fpPrefabName = "WP_PoliceBaton_Hero", worldPrefabName = "WP_PoliceBaton_World", iconResourcePath = "Art/UI/T_UI_Icon_PoliceBaton", gripType = "OneHandMelee", fpChildPos = new List<float> { -0.075f, 0.09f, -0.025f }, fpChildEuler = new List<float> { 17f, -15f, 13f }, fpChildScale = 0.95f, meleeSwingDuration = 0.19f, meleeSwingEndEuler = new List<float> { 36f, -54f, 40f }, meleeSwingLateralAmp = 0.28f, armoryRackPriority = 0, defaultWearAmount = 0.26f, defaultDirtAmount = 0.20f },
                    new WeaponVisualEntryData { weaponId = "melee_machete", assetVersion = 2, slot = "Melee", sourceFbxName = "WP_Machete", fpPrefabName = "WP_Machete_Hero", worldPrefabName = "WP_Machete_World", iconResourcePath = "Art/UI/T_UI_Icon_Machete", gripType = "OneHandMelee", fpChildPos = new List<float> { -0.08f, 0.095f, -0.03f }, fpChildEuler = new List<float> { 17f, -15f, 13f }, fpChildScale = 0.98f, meleeSwingDuration = 0.21f, meleeSwingEndEuler = new List<float> { 42f, -62f, 46f }, meleeSwingLateralAmp = 0.34f, armoryRackPriority = 0, defaultWearAmount = 0.28f, defaultDirtAmount = 0.22f },
                    new WeaponVisualEntryData { weaponId = "melee_pipe_wrench", assetVersion = 2, slot = "Melee", sourceFbxName = "WP_PipeWrench", fpPrefabName = "WP_PipeWrench_Hero", worldPrefabName = "WP_PipeWrench_World", iconResourcePath = "Art/UI/T_UI_Icon_PipeWrench", gripType = "OneHandMelee", fpChildPos = new List<float> { -0.075f, 0.085f, -0.02f }, fpChildEuler = new List<float> { 18f, -14f, 12f }, fpChildScale = 0.96f, meleeSwingDuration = 0.27f, meleeSwingEndEuler = new List<float> { 54f, -70f, 56f }, meleeSwingLateralAmp = 0.32f, armoryRackPriority = 0, defaultWearAmount = 0.36f, defaultDirtAmount = 0.30f },
                    new WeaponVisualEntryData { weaponId = "melee_baseball_bat", assetVersion = 2, slot = "Melee", sourceFbxName = "WP_BaseballBat", fpPrefabName = "WP_BaseballBat_Hero", worldPrefabName = "WP_BaseballBat_World", iconResourcePath = "Art/UI/T_UI_Icon_BaseballBat", gripType = "TwoHandMeleePaired", fpChildPos = new List<float> { -0.08f, 0.08f, 0.14f }, fpChildEuler = new List<float> { 12f, -22f, -26f }, fpChildScale = 0.90f, meleeSwingDuration = 0.26f, meleeSwingEndEuler = new List<float> { 56f, -78f, 60f }, meleeSwingLateralAmp = 0.44f, armoryRackPriority = 0, defaultWearAmount = 0.30f, defaultDirtAmount = 0.22f },
                    new WeaponVisualEntryData { weaponId = "melee_sledgehammer", assetVersion = 2, slot = "Melee", sourceFbxName = "WP_Sledgehammer", fpPrefabName = "WP_Sledgehammer_Hero", worldPrefabName = "WP_Sledgehammer_World", iconResourcePath = "Art/UI/T_UI_Icon_Sledgehammer", gripType = "TwoHandMelee", fpChildPos = new List<float> { -0.10f, 0.22f, 0.24f }, fpChildEuler = new List<float> { 10f, -22f, -30f }, fpChildScale = 0.88f, meleeSwingDuration = 0.42f, meleeSwingEndEuler = new List<float> { 72f, -88f, 74f }, meleeSwingLateralAmp = 0.48f, armoryRackPriority = 0, defaultWearAmount = 0.38f, defaultDirtAmount = 0.32f },
                    new WeaponVisualEntryData { weaponId = "gun_pistol_9mm", assetVersion = 2, slot = "Firearm", sourceFbxName = "WP_Pistol9mm", fpPrefabName = "WP_Pistol9mm_Hero", worldPrefabName = "WP_Pistol9mm_World", iconResourcePath = "Art/UI/T_UI_Icon_Pistol", gripType = "OneHandPistol", fpChildPos = new List<float> { -0.11f, 0.11f, 0.06f }, fpChildScale = 1.05f, adsPivotZ = 0.36f, adsOpticPivotZ = 0.38f, armoryRackPriority = 4, defaultWearAmount = 0.24f, defaultDirtAmount = 0.18f, fpRightPalmOffset = new List<float> { 0f, -0.006f, 0f }, fpLeftPalmOffset = new List<float> { -0.002f, -0.008f, 0.004f } },
                    new WeaponVisualEntryData { weaponId = "gun_smg_9mm", assetVersion = 2, slot = "Firearm", sourceFbxName = "WP_Smg9mm", fpPrefabName = "WP_Smg9mm_Hero", worldPrefabName = "WP_Smg9mm_World", iconResourcePath = "Art/UI/T_UI_Icon_Smg9mm", gripType = "TwoHandRifle", fpChildPos = new List<float> { -0.10f, 0.09f, -0.02f }, fpChildScale = 1.0f, adsPivotZ = 0.36f, adsOpticPivotZ = 0.40f, armoryRackPriority = 3, defaultWearAmount = 0.26f, defaultDirtAmount = 0.20f, fpRightPalmOffset = new List<float> { 0f, 0f, -0.01f } },
                    new WeaponVisualEntryData { weaponId = "gun_shotgun_12g", assetVersion = 2, slot = "Firearm", sourceFbxName = "WP_Shotgun12g", fpPrefabName = "WP_Shotgun12g_Hero", worldPrefabName = "WP_Shotgun12g_World", iconResourcePath = "Art/UI/T_UI_Icon_Shotgun12g", gripType = "TwoHandShotgun", fpChildPos = new List<float> { -0.10f, 0.08f, -0.10f }, fpChildScale = 1.0f, adsFovDropDelta = -4f, adsPivotZ = 0.26f, adsOpticPivotZ = 0.30f, armoryRackPriority = 2, defaultWearAmount = 0.30f, defaultDirtAmount = 0.24f },
                    new WeaponVisualEntryData { weaponId = "gun_carbine_556", assetVersion = 2, slot = "Firearm", sourceFbxName = "WP_Carbine556", fpPrefabName = "WP_Carbine556_Hero", worldPrefabName = "WP_Carbine556_World", iconResourcePath = "Art/UI/T_UI_Icon_Carbine556", gripType = "TwoHandRifle", fpChildPos = new List<float> { -0.10f, 0.10f, -0.02f }, fpChildScale = 1.0f, adsFovDropDelta = 2f, adsPivotZ = 0.30f, adsOpticPivotZ = 0.32f, armoryRackPriority = 1, defaultWearAmount = 0.28f, defaultDirtAmount = 0.22f, fpRightPalmOffset = new List<float> { 0f, 0f, -0.018f } },
                    new WeaponVisualEntryData { weaponId = "gun_dmr_sks", assetVersion = 2, slot = "Firearm", sourceFbxName = "WP_DmrSks", fpPrefabName = "WP_DmrSks_Hero", worldPrefabName = "WP_DmrSks_World", iconResourcePath = "Art/UI/T_UI_Icon_DmrSks", gripType = "TwoHandSksWood", fpChildPos = new List<float> { -0.10f, 0.09f, -0.06f }, fpChildScale = 1.0f, adsFovDropDelta = 3f, adsPivotZ = 0.28f, adsOpticPivotZ = 0.31f, armoryRackPriority = 0, defaultWearAmount = 0.30f, defaultDirtAmount = 0.24f },
                    new WeaponVisualEntryData { weaponId = "gun_sniper_308", assetVersion = 2, slot = "Firearm", sourceFbxName = "WP_Sniper308", fpPrefabName = "WP_Sniper308_Hero", worldPrefabName = "WP_Sniper308_World", iconResourcePath = "Art/UI/T_UI_Icon_Sniper308", gripType = "TwoHandSniperThumbhole", fpChildPos = new List<float> { -0.10f, 0.09f, -0.07f }, fpChildScale = 0.98f, adsFovDropDelta = 4f, adsPivotZ = 0.26f, adsOpticPivotZ = 0.29f, armoryRackPriority = 0, defaultWearAmount = 0.26f, defaultDirtAmount = 0.20f },
                },
                attachments = new List<AttachmentVisualEntryData>
                {
                    new AttachmentVisualEntryData { itemId = "mod_suppressor", flag = "Suppressor", assetVersion = 2, sourceFbxName = "WP_Mod_Suppressor", prefabName = "WP_Mod_Suppressor", iconResourcePath = "Art/UI/T_UI_Icon_ModSuppressor", mountAnchorName = "Anchor_Muzzle", sightAnchorName = "", defaultWearAmount = 0.22f, defaultDirtAmount = 0.25f },
                    new AttachmentVisualEntryData { itemId = "mod_red_dot", flag = "Optic", assetVersion = 2, sourceFbxName = "WP_Mod_RedDot", prefabName = "WP_Mod_RedDot", iconResourcePath = "Art/UI/T_UI_Icon_ModRedDot", mountAnchorName = "Anchor_Optic", sightAnchorName = "Anchor_Reticle", defaultWearAmount = 0.20f, defaultDirtAmount = 0.15f },
                    new AttachmentVisualEntryData
                    {
                        itemId = "mod_extended_mag",
                        flag = "ExtendedMagazine",
                        assetVersion = 2,
                        sourceFbxName = "WP_Mod_ExtMag",
                        prefabName = "WP_Mod_ExtMag",
                        iconResourcePath = "Art/UI/T_UI_Icon_ModExtMag",
                        mountAnchorName = "Anchor_Mag",
                        sightAnchorName = "",
                        defaultWearAmount = 0.26f,
                        defaultDirtAmount = 0.22f,
                        hideStandardMagazine = true,
                        weaponOverrides = new List<WeaponSpecificAttachmentOverrideData>
                        {
                            new WeaponSpecificAttachmentOverrideData { weaponId = "gun_pistol_9mm", sourceFbxName = "WP_Mod_ExtMag_Pistol9mm", prefabName = "WP_Mod_ExtMag_Pistol9mm", hideStandardMagazine = false },
                            new WeaponSpecificAttachmentOverrideData { weaponId = "gun_smg_9mm", sourceFbxName = "WP_Mod_ExtMag_Smg9mm", prefabName = "WP_Mod_ExtMag_Smg9mm", hideStandardMagazine = true },
                            new WeaponSpecificAttachmentOverrideData { weaponId = "gun_shotgun_12g", sourceFbxName = "WP_Mod_ExtMag_Shotgun12g", prefabName = "WP_Mod_ExtMag_Shotgun12g", hideStandardMagazine = true },
                            new WeaponSpecificAttachmentOverrideData { weaponId = "gun_carbine_556", sourceFbxName = "WP_Mod_ExtMag_Carbine556", prefabName = "WP_Mod_ExtMag_Carbine556", hideStandardMagazine = true },
                            new WeaponSpecificAttachmentOverrideData { weaponId = "gun_dmr_sks", sourceFbxName = "WP_Mod_ExtMag_DmrSks", prefabName = "WP_Mod_ExtMag_DmrSks", hideStandardMagazine = true },
                            new WeaponSpecificAttachmentOverrideData { weaponId = "gun_sniper_308", sourceFbxName = "WP_Mod_ExtMag_Sniper308", prefabName = "WP_Mod_ExtMag_Sniper308", hideStandardMagazine = true },
                        }
                    },
                    new AttachmentVisualEntryData { itemId = "mod_tactical_light", flag = "TacticalLight", assetVersion = 2, sourceFbxName = "WP_Mod_TacLight", prefabName = "WP_Mod_TacLight", iconResourcePath = "Art/UI/T_UI_Icon_ModTacLight", mountAnchorName = "Anchor_Rail", sightAnchorName = "", defaultWearAmount = 0.20f, defaultDirtAmount = 0.16f },
                    new AttachmentVisualEntryData { itemId = "mod_muzzle_brake", flag = "MuzzleBrake", assetVersion = 2, sourceFbxName = "WP_Mod_MuzzleBrake", prefabName = "WP_Mod_MuzzleBrake", iconResourcePath = "Art/UI/T_UI_Icon_ModMuzzleBrake", mountAnchorName = "Anchor_Muzzle", sightAnchorName = "", defaultWearAmount = 0.22f, defaultDirtAmount = 0.24f },
                    new AttachmentVisualEntryData { itemId = "mod_scope_3x", flag = "Scope3x", assetVersion = 2, sourceFbxName = "WP_Mod_Scope3x", prefabName = "WP_Mod_Scope3x", iconResourcePath = "Art/UI/T_UI_Icon_ModScope3x", mountAnchorName = "Anchor_Optic", sightAnchorName = "Anchor_Reticle", defaultWearAmount = 0.20f, defaultDirtAmount = 0.15f },
                    new AttachmentVisualEntryData { itemId = "mod_scope_6x", flag = "Scope6x", assetVersion = 2, sourceFbxName = "WP_Mod_Scope6x", prefabName = "WP_Mod_Scope6x", iconResourcePath = "Art/UI/T_UI_Icon_ModScope6x", mountAnchorName = "Anchor_Optic", sightAnchorName = "Anchor_Reticle", defaultWearAmount = 0.20f, defaultDirtAmount = 0.15f },
                    new AttachmentVisualEntryData
                    {
                        itemId = "mod_quick_mag",
                        flag = "QuickMag",
                        assetVersion = 2,
                        sourceFbxName = "WP_Mod_QuickMag",
                        prefabName = "WP_Mod_QuickMag",
                        iconResourcePath = "Art/UI/T_UI_Icon_ModQuickMag",
                        mountAnchorName = "Anchor_Mag",
                        sightAnchorName = "",
                        defaultWearAmount = 0.24f,
                        defaultDirtAmount = 0.20f,
                        hideStandardMagazine = true,
                        weaponOverrides = new List<WeaponSpecificAttachmentOverrideData>
                        {
                            new WeaponSpecificAttachmentOverrideData { weaponId = "gun_pistol_9mm", sourceFbxName = "WP_Mod_QuickMag_Pistol9mm", prefabName = "WP_Mod_QuickMag_Pistol9mm", hideStandardMagazine = false },
                            new WeaponSpecificAttachmentOverrideData { weaponId = "gun_smg_9mm", sourceFbxName = "WP_Mod_QuickMag_Smg9mm", prefabName = "WP_Mod_QuickMag_Smg9mm", hideStandardMagazine = true },
                            new WeaponSpecificAttachmentOverrideData { weaponId = "gun_carbine_556", sourceFbxName = "WP_Mod_QuickMag_Carbine556", prefabName = "WP_Mod_QuickMag_Carbine556", hideStandardMagazine = true },
                            new WeaponSpecificAttachmentOverrideData { weaponId = "gun_dmr_sks", sourceFbxName = "WP_Mod_QuickMag_DmrSks", prefabName = "WP_Mod_QuickMag_DmrSks", hideStandardMagazine = true },
                            new WeaponSpecificAttachmentOverrideData { weaponId = "gun_sniper_308", sourceFbxName = "WP_Mod_QuickMag_Sniper308", prefabName = "WP_Mod_QuickMag_Sniper308", hideStandardMagazine = true },
                        }
                    },
                    new AttachmentVisualEntryData { itemId = "mod_laser_sight", flag = "LaserSight", assetVersion = 2, sourceFbxName = "WP_Mod_LaserSight", prefabName = "WP_Mod_LaserSight", iconResourcePath = "Art/UI/T_UI_Icon_ModLaserSight", mountAnchorName = "Anchor_Rail", sightAnchorName = "", defaultWearAmount = 0.20f, defaultDirtAmount = 0.16f },
                    new AttachmentVisualEntryData { itemId = "mod_vertical_grip", flag = "VerticalGrip", assetVersion = 2, sourceFbxName = "WP_Mod_VerticalGrip", prefabName = "WP_Mod_VerticalGrip", iconResourcePath = "Art/UI/T_UI_Icon_ModVerticalGrip", mountAnchorName = "Anchor_Underbarrel", sightAnchorName = "", defaultWearAmount = 0.22f, defaultDirtAmount = 0.18f },
                    new AttachmentVisualEntryData { itemId = "mod_bipod", flag = "Bipod", assetVersion = 2, sourceFbxName = "WP_Mod_Bipod", prefabName = "WP_Mod_Bipod", iconResourcePath = "Art/UI/T_UI_Icon_ModBipod", mountAnchorName = "Anchor_Underbarrel", sightAnchorName = "", defaultWearAmount = 0.24f, defaultDirtAmount = 0.20f },
                    new AttachmentVisualEntryData { itemId = "mod_tactical_stock", flag = "TacticalStock", assetVersion = 2, sourceFbxName = "WP_Mod_TacticalStock", prefabName = "WP_Mod_TacticalStock", iconResourcePath = "Art/UI/T_UI_Icon_ModTacticalStock", mountAnchorName = "Anchor_Stock", sightAnchorName = "", defaultWearAmount = 0.22f, defaultDirtAmount = 0.18f },
                }
            };
            return new WeaponVisualCatalog(data);
        }
    }
}
