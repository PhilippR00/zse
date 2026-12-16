using System;
using System.Collections.Generic;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Controls the rigged Unity-Humanoid Survivor character's L0..L4 modular clothing layers,
    /// dynamic 3rd-person world weapon mounting (WP_*_World + WP_Mod_* attachments on existing
    /// holster/back/hand anchors without modifying Char_Survivor_Hub.fbx), and skeletal Animator playback.
    /// </summary>
    public sealed class SurvivorAppearanceRig : MonoBehaviour
    {
        public const string Layer0BodyName = "L0_Body_HeadHands";
        public const string Layer1BaseName = "L1_Base_CargoPantsBoots";
        public const string Layer2JacketName = "L2_Outer_FieldJacket";
        public const string Layer3ArmorName = "L3_Armor_PlateCarrierRig";
        public const string Layer4PackName = "L4_Pack_SurvivalBackpack";
        public const string Layer4HeadName = "L4_Head_Beanie";
        public const string LegacyLayer4HeadName = "L4_Head_BeanieGaiter";
        public const string WeaponCrowbarName = "Attach_Weapon_Crowbar";
        public const string WeaponPistolName = "Attach_Weapon_Pistol9mm";
        public const string AnchorBackMeleeName = "Anchor_Back_Crowbar";
        public const string AnchorBackFirearmName = "Anchor_Back_Firearm";
        public const string AnchorHipPistolName = "Anchor_Hip_Pistol";
        public const string AnchorHandRightName = "Anchor_Hand_R";
        public const string AnchorHandLeftName = "Anchor_Hand_L";
        public const string BlendShapeCompressedUnderVest = "Compressed_UnderVest";
        public const string BlendShapeCompressedHair = "Compressed_Hair";

        [Header("Rig & Animator")]
        [SerializeField] private Animator _animator;

        [Header("Modular Gear Layers (L0..L4)")]
        [SerializeField] private GameObject _layer0Body;
        [SerializeField] private GameObject _layer1Base;
        [SerializeField] private GameObject _layer2Jacket;
        [SerializeField] private GameObject _layer3Armor;
        [SerializeField] private GameObject _layer4Pack;
        [SerializeField] private GameObject _layer4Head;

        [Header("Legacy Baked Loadout Weapon Attachments")]
        [SerializeField] private GameObject _crowbarAttachment;
        [SerializeField] private GameObject _pistolAttachment;

        private Transform _anchorBackMelee;
        private Transform _anchorHipPistol;
        private Transform _anchorHandR;
        private Transform _anchorBackFirearm;

        private readonly Dictionary<string, GameObject> _worldWeaponPrefabOverrides =
            new Dictionary<string, GameObject>(StringComparer.Ordinal);
        private readonly Dictionary<WeaponAttachmentFlags, GameObject> _attachmentPrefabOverrides =
            new Dictionary<WeaponAttachmentFlags, GameObject>();
        private readonly Dictionary<WeaponAttachmentFlags, GameObject> _mountedModsByFlag =
            new Dictionary<WeaponAttachmentFlags, GameObject>();

        private GameObject _dynamicMeleeInstance;
        private GameObject _dynamicFirearmInstance;
        private string _activeMeleeWeaponId = string.Empty;
        private string _activeFirearmWeaponId = string.Empty;
        private WeaponAttachmentFlags _activeFirearmAttachments = WeaponAttachmentFlags.None;
        private bool _holdFirearmInHand;

        public Animator Animator => _animator;
        public bool HasValidHumanoidAvatar => _animator != null && _animator.avatar != null && _animator.avatar.isValid && _animator.avatar.isHuman;
        public bool HasActiveAnimator => _animator != null && _animator.enabled && _animator.runtimeAnimatorController != null;
        public bool IsMeleeVisible => (_dynamicMeleeInstance != null && _dynamicMeleeInstance.activeSelf) || (_crowbarAttachment != null && _crowbarAttachment.activeSelf);
        public bool IsFirearmVisible => (_dynamicFirearmInstance != null && _dynamicFirearmInstance.activeSelf) || (_pistolAttachment != null && _pistolAttachment.activeSelf);
        public bool IsCrowbarVisible => IsMeleeVisible;
        public bool IsPistolVisible => IsFirearmVisible;
        public string ActiveMeleeWeaponId => _activeMeleeWeaponId;
        public string ActiveFirearmWeaponId => _activeFirearmWeaponId;
        public WeaponAttachmentFlags ActiveFirearmAttachments => _activeFirearmAttachments;
        public GameObject ActiveMeleeWorldObject => _dynamicMeleeInstance != null ? _dynamicMeleeInstance : _crowbarAttachment;
        public GameObject ActiveFirearmWorldObject => _dynamicFirearmInstance != null ? _dynamicFirearmInstance : _pistolAttachment;
        public bool HasArmorLayer => _layer3Armor != null;
        public Transform AnchorBackMelee => _anchorBackMelee;
        public Transform AnchorBackFirearm => _anchorBackFirearm;
        public Transform AnchorHipPistol => _anchorHipPistol;

        public int SkinnedLayerCount
        {
            get
            {
                SkinnedMeshRenderer[] smrs = GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: true);
                return smrs != null ? smrs.Length : 0;
            }
        }

        public bool HasCompressedUnderVestBlendShape => TryGetBlendShapeIndex(_layer2Jacket, BlendShapeCompressedUnderVest, out _, out _);
        public float JacketUnderVestBlendShapeWeight => TryGetBlendShapeIndex(_layer2Jacket, BlendShapeCompressedUnderVest, out SkinnedMeshRenderer smr, out int idx) ? smr.GetBlendShapeWeight(idx) : 0f;
        public float HairCompressedBlendShapeWeight => TryGetBlendShapeIndex(_layer0Body, BlendShapeCompressedHair, out SkinnedMeshRenderer smr, out int idx) ? smr.GetBlendShapeWeight(idx) : 0f;

        private void Awake()
        {
            AutoResolveReferencesIfNeeded();
            ConfigureAnimator();
            SyncBlendShapesFromCurrentLayerStates();
        }

        public void AutoResolveReferencesIfNeeded()
        {
            if (_animator == null)
            {
                _animator = GetComponentInChildren<Animator>(includeInactive: true);
            }

            if (_layer0Body == null) _layer0Body = FindChildByName(Layer0BodyName);
            if (_layer1Base == null) _layer1Base = FindChildByName(Layer1BaseName);
            if (_layer2Jacket == null) _layer2Jacket = FindChildByName(Layer2JacketName);
            if (_layer3Armor == null) _layer3Armor = FindChildByName(Layer3ArmorName);
            if (_layer4Pack == null) _layer4Pack = FindChildByName(Layer4PackName);
            if (_layer4Head == null) _layer4Head = FindChildByName(Layer4HeadName) ?? FindChildByName(LegacyLayer4HeadName);
            if (_crowbarAttachment == null) _crowbarAttachment = FindChildByName(WeaponCrowbarName);
            if (_pistolAttachment == null) _pistolAttachment = FindChildByName(WeaponPistolName);

            if (_anchorBackMelee == null) _anchorBackMelee = FindChildTransformByName(AnchorBackMeleeName);
            if (_anchorBackFirearm == null) _anchorBackFirearm = FindChildTransformByName(AnchorBackFirearmName);
            if (_anchorHipPistol == null) _anchorHipPistol = FindChildTransformByName(AnchorHipPistolName);
            if (_anchorHandR == null) _anchorHandR = FindChildTransformByName(AnchorHandRightName);
        }

        public void ConfigureAnimator()
        {
            if (_animator == null)
            {
                return;
            }

            _animator.applyRootMotion = false;
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        public void RegisterWorldWeaponPrefabOverride(string weaponId, GameObject prefab)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                return;
            }

            string key = weaponId.Trim();
            if (prefab == null)
            {
                _worldWeaponPrefabOverrides.Remove(key);
            }
            else
            {
                _worldWeaponPrefabOverrides[key] = prefab;
            }
        }

        public void RegisterAttachmentPrefabOverride(WeaponAttachmentFlags flag, GameObject prefab)
        {
            if (flag == WeaponAttachmentFlags.None)
            {
                return;
            }

            if (prefab == null)
            {
                _attachmentPrefabOverrides.Remove(flag);
            }
            else
            {
                _attachmentPrefabOverrides[flag] = prefab;
            }
        }

        public void SetHoldFirearmInHand(bool holdInHand)
        {
            if (_holdFirearmInHand == holdInHand)
            {
                return;
            }

            _holdFirearmInHand = holdInHand;
            if (!string.IsNullOrEmpty(_activeFirearmWeaponId) && _dynamicFirearmInstance != null)
            {
                Transform anchor = ResolveFirearmAnchor(_activeFirearmWeaponId);
                if (anchor != null)
                {
                    _dynamicFirearmInstance.transform.SetParent(anchor, worldPositionStays: false);
                    ApplyFirearmAnchorPose(_activeFirearmWeaponId, _dynamicFirearmInstance.transform, _holdFirearmInHand && anchor == _anchorHandR);
                }
            }
        }

        /// <summary>
        /// Synchronizes visible modular weapons, attachments, and gear with the current Hub <see cref="LoadoutSelection"/>.
        /// </summary>
        public void ApplyLoadout(LoadoutSelection loadout)
        {
            ApplyWeaponLoadout(
                loadout.TakeMelee,
                loadout.MeleeWeaponId,
                loadout.TakeFirearm,
                loadout.FirearmWeaponId,
                loadout.FirearmAttachments);
        }

        public void ApplyWeaponLoadout(
            bool takeMelee,
            string meleeWeaponId,
            bool takeFirearm,
            string firearmWeaponId,
            WeaponAttachmentFlags firearmAttachments)
        {
            AutoResolveReferencesIfNeeded();

            ApplyMeleeWorldWeapon(takeMelee, meleeWeaponId);
            ApplyFirearmWorldWeapon(takeFirearm, firearmWeaponId, firearmAttachments);
        }

        public GameObject GetMountedAttachmentObject(WeaponAttachmentFlags singleFlag)
        {
            return _mountedModsByFlag.TryGetValue(singleFlag, out GameObject go) ? go : null;
        }

        public void SetLayerVisibility(bool showJacket, bool showArmor, bool showPack, bool showHeadgear)
        {
            AutoResolveReferencesIfNeeded();

            if (_layer2Jacket != null) _layer2Jacket.SetActive(showJacket);
            if (_layer3Armor != null) _layer3Armor.SetActive(showArmor);
            if (_layer4Pack != null) _layer4Pack.SetActive(showPack);
            if (_layer4Head != null) _layer4Head.SetActive(showHeadgear);

            bool effectiveArmorVisible = showArmor && _layer3Armor != null;
            SyncBlendShapes(effectiveArmorVisible, showHeadgear);
        }

        public void SyncBlendShapesFromCurrentLayerStates()
        {
            AutoResolveReferencesIfNeeded();
            bool armorVisible = _layer3Armor != null && _layer3Armor.activeSelf;
            bool headgearVisible = _layer4Head != null && _layer4Head.activeSelf;
            SyncBlendShapes(armorVisible, headgearVisible);
        }

        private void SyncBlendShapes(bool armorVisible, bool headgearVisible)
        {
            if (TryGetBlendShapeIndex(_layer2Jacket, BlendShapeCompressedUnderVest, out SkinnedMeshRenderer jacketSmr, out int underVestIdx))
            {
                jacketSmr.SetBlendShapeWeight(underVestIdx, armorVisible ? 100f : 0f);
            }

            if (TryGetBlendShapeIndex(_layer0Body, BlendShapeCompressedHair, out SkinnedMeshRenderer bodySmr, out int hairIdx))
            {
                bodySmr.SetBlendShapeWeight(hairIdx, headgearVisible ? 100f : 0f);
            }
        }

        private static bool TryGetBlendShapeIndex(GameObject layerObj, string shapeName, out SkinnedMeshRenderer smr, out int index)
        {
            smr = null;
            index = -1;
            if (layerObj == null || string.IsNullOrEmpty(shapeName))
            {
                return false;
            }

            smr = layerObj.GetComponent<SkinnedMeshRenderer>();
            if (smr == null || smr.sharedMesh == null)
            {
                return false;
            }

            index = smr.sharedMesh.GetBlendShapeIndex(shapeName);
            return index >= 0;
        }

        private void ApplyMeleeWorldWeapon(bool takeMelee, string meleeWeaponId)
        {
            string resolvedId = string.IsNullOrWhiteSpace(meleeWeaponId) ? "melee_crowbar" : meleeWeaponId.Trim();

            if (!takeMelee)
            {
                _activeMeleeWeaponId = string.Empty;
                if (_dynamicMeleeInstance != null) _dynamicMeleeInstance.SetActive(false);
                if (_crowbarAttachment != null) _crowbarAttachment.SetActive(false);
                return;
            }

            if (_dynamicMeleeInstance != null && string.Equals(_activeMeleeWeaponId, resolvedId, StringComparison.Ordinal))
            {
                _dynamicMeleeInstance.SetActive(true);
                if (_crowbarAttachment != null) _crowbarAttachment.SetActive(false);
                return;
            }

            DestroyDynamicObject(ref _dynamicMeleeInstance);
            GameObject prefab = ResolveWorldWeaponPrefab(resolvedId);
            Transform anchor = _anchorBackMelee != null
                ? _anchorBackMelee
                : (_crowbarAttachment != null ? _crowbarAttachment.transform.parent : transform);

            if (prefab != null && anchor != null)
            {
                _dynamicMeleeInstance = Instantiate(prefab, anchor, worldPositionStays: false);
                _dynamicMeleeInstance.name = $"WorldMelee_{resolvedId}";
                ApplyMeleeAnchorPose(resolvedId, _dynamicMeleeInstance.transform);
                _dynamicMeleeInstance.transform.localScale = Vector3.one;
                StripCollidersAndLights(_dynamicMeleeInstance);
                _activeMeleeWeaponId = resolvedId;

                if (_crowbarAttachment != null)
                {
                    _crowbarAttachment.SetActive(false);
                }
            }
            else
            {
                _activeMeleeWeaponId = resolvedId;
                if (_crowbarAttachment != null)
                {
                    _crowbarAttachment.SetActive(true);
                }
            }
        }

        private void ApplyFirearmWorldWeapon(
            bool takeFirearm,
            string firearmWeaponId,
            WeaponAttachmentFlags requestedAttachments)
        {
            string resolvedId = string.IsNullOrWhiteSpace(firearmWeaponId) ? "gun_pistol_9mm" : firearmWeaponId.Trim();
            WeaponAttachmentFlags supportedMask = WeaponCatalogConfig.Default().TryGetWeapon(resolvedId, out WeaponDefinition def)
                ? def.SupportedAttachments
                : ~WeaponAttachmentFlags.None;
            WeaponAttachmentFlags effectiveAttachments = requestedAttachments & supportedMask;

            if (!takeFirearm)
            {
                _activeFirearmWeaponId = string.Empty;
                _activeFirearmAttachments = WeaponAttachmentFlags.None;
                ClearMountedAttachments();
                if (_dynamicFirearmInstance != null) _dynamicFirearmInstance.SetActive(false);
                if (_pistolAttachment != null) _pistolAttachment.SetActive(false);
                return;
            }

            bool weaponChanged = !string.Equals(_activeFirearmWeaponId, resolvedId, StringComparison.Ordinal);
            if (_dynamicFirearmInstance != null && !weaponChanged)
            {
                _dynamicFirearmInstance.SetActive(true);
                if (_pistolAttachment != null) _pistolAttachment.SetActive(false);
                if (_activeFirearmAttachments != effectiveAttachments)
                {
                    MountAttachments(_dynamicFirearmInstance.transform, effectiveAttachments);
                    _activeFirearmAttachments = effectiveAttachments;
                }
                return;
            }

            ClearMountedAttachments();
            DestroyDynamicObject(ref _dynamicFirearmInstance);

            GameObject prefab = ResolveWorldWeaponPrefab(resolvedId);
            Transform anchor = ResolveFirearmAnchor(resolvedId);

            if (prefab != null && anchor != null)
            {
                _dynamicFirearmInstance = Instantiate(prefab, anchor, worldPositionStays: false);
                _dynamicFirearmInstance.name = $"WorldFirearm_{resolvedId}";
                ApplyFirearmAnchorPose(resolvedId, _dynamicFirearmInstance.transform, _holdFirearmInHand && anchor == _anchorHandR);
                _dynamicFirearmInstance.transform.localScale = Vector3.one;
                StripCollidersAndLights(_dynamicFirearmInstance);

                _activeFirearmWeaponId = resolvedId;
                _activeFirearmAttachments = effectiveAttachments;
                MountAttachments(_dynamicFirearmInstance.transform, effectiveAttachments);

                if (_pistolAttachment != null)
                {
                    _pistolAttachment.SetActive(false);
                }
            }
            else
            {
                _activeFirearmWeaponId = resolvedId;
                _activeFirearmAttachments = WeaponAttachmentFlags.None;
                if (_pistolAttachment != null)
                {
                    _pistolAttachment.SetActive(true);
                }
            }
        }

        private Transform ResolveFirearmAnchor(string firearmWeaponId)
        {
            if (_holdFirearmInHand && _anchorHandR != null)
            {
                return _anchorHandR;
            }

            // ALL firearms (9mm pistol, SMG, shotgun, carbine) mount cleanly on the opposite (left) side
            // of the Survival Backpack under mixamorig:Spine2 (no hip holster).
            if (_anchorBackFirearm == null)
            {
                _anchorBackFirearm = FindChildTransformByName(AnchorBackFirearmName);
            }

            if (_anchorBackFirearm == null)
            {
                Transform spineParent = _anchorBackMelee != null && _anchorBackMelee.parent != null
                    ? _anchorBackMelee.parent
                    : (_anchorBackMelee != null ? _anchorBackMelee : transform);

                var slingGo = new GameObject(AnchorBackFirearmName);
                slingGo.transform.SetParent(spineParent, worldPositionStays: false);
                if (_anchorBackMelee != null)
                {
                    Vector3 refPos = _anchorBackMelee.localPosition;
                    slingGo.transform.localPosition = new Vector3(-refPos.x, refPos.y, refPos.z);
                    slingGo.transform.localRotation = _anchorBackMelee.localRotation * Quaternion.Euler(90f, 0f, 0f);
                }
                else
                {
                    slingGo.transform.localPosition = new Vector3(-0.20f, 0.04f, -0.22f);
                    slingGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                }

                _anchorBackFirearm = slingGo.transform;
            }

            return _anchorBackFirearm;
        }

        private static void ApplyMeleeAnchorPose(string meleeWeaponId, Transform weaponTransform)
        {
            if (weaponTransform == null) return;

            switch (meleeWeaponId)
            {
                case "melee_fire_axe":
                    weaponTransform.localPosition = new Vector3(0.004f, -0.055f, -0.008f);
                    weaponTransform.localRotation = Quaternion.identity;
                    break;
                case "melee_combat_knife":
                    weaponTransform.localPosition = new Vector3(0f, -0.040f, 0f);
                    weaponTransform.localRotation = Quaternion.identity;
                    break;
                default:
                    weaponTransform.localPosition = Vector3.zero;
                    weaponTransform.localRotation = Quaternion.identity;
                    break;
            }
        }

        private static void ApplyFirearmAnchorPose(string firearmWeaponId, Transform weaponTransform, bool heldInHand)
        {
            if (weaponTransform == null) return;

            if (heldInHand)
            {
                weaponTransform.localPosition = Vector3.zero;
                weaponTransform.localRotation = Quaternion.identity;
                return;
            }

            // Anchor_Back_Firearm local space (on left side of backpack):
            //   +X = toward pack center, +Y = forward (top rail/optic), +Z = down (buttstock), -Z = up (muzzle)
            switch (firearmWeaponId)
            {
                case "gun_pistol_9mm":
                    // Compact sidearm mounted barrel-down along left backpack side, grip pointing backward for clean draw
                    weaponTransform.localPosition = new Vector3(0f, 0f, -0.045f);
                    weaponTransform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    break;
                case "gun_smg_9mm":
                    weaponTransform.localPosition = new Vector3(-0.004f, 0f, 0.025f);
                    weaponTransform.localRotation = Quaternion.identity;
                    break;
                case "gun_shotgun_12g":
                case "gun_carbine_556":
                    weaponTransform.localPosition = new Vector3(-0.006f, 0f, 0.045f);
                    weaponTransform.localRotation = Quaternion.identity;
                    break;
                default:
                    weaponTransform.localPosition = Vector3.zero;
                    weaponTransform.localRotation = Quaternion.identity;
                    break;
            }
        }

        private void MountAttachments(Transform firearmRoot, WeaponAttachmentFlags attachments)
        {
            ClearMountedAttachments();
            if (firearmRoot == null || attachments == WeaponAttachmentFlags.None)
            {
                return;
            }

            WeaponAttachmentFlags[] singleFlags = WeaponCatalogConfig.GetSingleFlags();
            for (int i = 0; i < singleFlags.Length; i++)
            {
                WeaponAttachmentFlags flag = singleFlags[i];
                if ((attachments & flag) == 0)
                {
                    continue;
                }

                string anchorName = PlayerCombatBridge.GetAnchorNameForFlag(flag);
                Transform anchor = FindDescendantTransform(firearmRoot, anchorName);
                if (anchor == null)
                {
                    continue;
                }

                GameObject modPrefab = ResolveAttachmentPrefab(flag);
                if (modPrefab == null)
                {
                    continue;
                }

                GameObject modInst = Instantiate(modPrefab, anchor, worldPositionStays: false);
                modInst.name = $"WorldMod_{flag}";
                modInst.transform.localPosition = Vector3.zero;
                modInst.transform.localRotation = Quaternion.identity;
                modInst.transform.localScale = Vector3.one;
                StripCollidersAndLights(modInst);
                _mountedModsByFlag[flag] = modInst;
            }
        }

        private void ClearMountedAttachments()
        {
            foreach (KeyValuePair<WeaponAttachmentFlags, GameObject> kvp in _mountedModsByFlag)
            {
                if (kvp.Value != null)
                {
                    DestroyRuntimeObject(kvp.Value);
                }
            }

            _mountedModsByFlag.Clear();
        }

        private GameObject ResolveWorldWeaponPrefab(string weaponId)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
            {
                return null;
            }

            if (_worldWeaponPrefabOverrides.TryGetValue(weaponId, out GameObject custom))
            {
                return custom;
            }

            string path = GetWorldWeaponResourcePath(weaponId);
            return !string.IsNullOrEmpty(path) ? Resources.Load<GameObject>(path) : null;
        }

        private GameObject ResolveAttachmentPrefab(WeaponAttachmentFlags flag)
        {
            if (_attachmentPrefabOverrides.TryGetValue(flag, out GameObject custom))
            {
                return custom;
            }

            string path = PlayerCombatBridge.GetAttachmentResourcePath(flag);
            return !string.IsNullOrEmpty(path) ? Resources.Load<GameObject>(path) : null;
        }

        public static string GetWorldWeaponResourcePath(string weaponId)
        {
            return weaponId switch
            {
                "melee_crowbar" => "Weapons/World/WP_Crowbar_World",
                "melee_combat_knife" => "Weapons/World/WP_CombatKnife_World",
                "melee_fire_axe" => "Weapons/World/WP_FireAxe_World",
                "gun_pistol_9mm" => "Weapons/World/WP_Pistol9mm_World",
                "gun_smg_9mm" => "Weapons/World/WP_Smg9mm_World",
                "gun_shotgun_12g" => "Weapons/World/WP_Shotgun12g_World",
                "gun_carbine_556" => "Weapons/World/WP_Carbine556_World",
                _ => string.Empty
            };
        }

        private GameObject FindChildByName(string childName)
        {
            Transform found = FindChildTransformByName(childName);
            return found != null ? found.gameObject : null;
        }

        private Transform FindChildTransformByName(string childName)
        {
            return FindDescendantTransform(transform, childName);
        }

        private static Transform FindDescendantTransform(Transform root, string targetName)
        {
            if (root == null || string.IsNullOrEmpty(targetName))
            {
                return null;
            }

            Transform[] all = root.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < all.Length; i++)
            {
                if (string.Equals(all[i].name, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return all[i];
                }
            }

            return null;
        }

        private static void StripCollidersAndLights(GameObject root)
        {
            if (root == null) return;

            Collider[] cols = root.GetComponentsInChildren<Collider>(includeInactive: true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null)
                {
                    cols[i].enabled = false;
                    DestroyRuntimeObject(cols[i]);
                }
            }

            Light[] lights = root.GetComponentsInChildren<Light>(includeInactive: true);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null)
                {
                    lights[i].enabled = false;
                    DestroyRuntimeObject(lights[i]);
                }
            }
        }

        private static void DestroyDynamicObject(ref GameObject instance)
        {
            if (instance != null)
            {
                DestroyRuntimeObject(instance);
                instance = null;
            }
        }

        private static void DestroyRuntimeObject(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying)
            {
                Destroy(obj);
            }
            else
            {
                DestroyImmediate(obj);
            }
        }
    }
}
