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
        public const string AnchorBackMeleeLeftName = "Anchor_Back_Melee_Left";
        public const string AnchorBackFirearmName = "Anchor_Back_Firearm";
        public const string AnchorBackFirearmRightName = "Anchor_Back_Firearm_Right";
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
        private Transform _anchorBackMeleeLeft;
        private Transform _anchorHipPistol;
        private Transform _anchorHandR;
        private Transform _anchorBackFirearm;
        private Transform _anchorBackFirearmRight;

        private readonly Dictionary<string, GameObject> _worldWeaponPrefabOverrides =
            new Dictionary<string, GameObject>(StringComparer.Ordinal);
        private readonly Dictionary<WeaponAttachmentFlags, GameObject> _attachmentPrefabOverrides =
            new Dictionary<WeaponAttachmentFlags, GameObject>();
        private readonly Dictionary<WeaponAttachmentFlags, GameObject> _mountedModsByFlag =
            new Dictionary<WeaponAttachmentFlags, GameObject>();
        private readonly Dictionary<WeaponAttachmentFlags, GameObject> _mountedSecondaryModsByFlag =
            new Dictionary<WeaponAttachmentFlags, GameObject>();

        private GameObject _dynamicMeleeInstance;
        private GameObject _dynamicFirearmInstance;
        private GameObject _dynamicSecondaryFirearmInstance;
        private GameObject _dynamicSecondaryMeleeInstance;
        private string _activeMeleeWeaponId = string.Empty;
        private string _activeFirearmWeaponId = string.Empty;
        private string _activeSecondaryFirearmWeaponId = string.Empty;
        private string _activeSecondaryMeleeWeaponId = string.Empty;
        private WeaponAttachmentFlags _activeFirearmAttachments = WeaponAttachmentFlags.None;
        private WeaponAttachmentFlags _activeSecondaryFirearmAttachments = WeaponAttachmentFlags.None;
        private bool _holdMeleeInHand;
        private bool _holdFirearmInHand;
        private bool _usingDualSlotMode;
        private int _dualActiveSlotIndex = 2;
        private int _primaryFirearmSlotIndex = -1;
        private int _secondaryFirearmSlotIndex = -1;
        private int _primaryMeleeSlotIndex = -1;
        private int _secondaryMeleeSlotIndex = -1;
        private Transform _cachedHeldLeftGripAnchor;
        private bool _cachedHeldIsVerticalGrip;
        private Transform _cachedHeldFirearmMuzzleAnchor;
        private bool _muzzleAnchorCacheDirty = true;

        public Animator Animator => _animator;
        public bool HasValidHumanoidAvatar => _animator != null && _animator.avatar != null && _animator.avatar.isValid && _animator.avatar.isHuman;
        public bool HasActiveAnimator => _animator != null && _animator.enabled && _animator.runtimeAnimatorController != null;
        public bool IsMeleeVisible => (_dynamicMeleeInstance != null && _dynamicMeleeInstance.activeSelf) || (_crowbarAttachment != null && _crowbarAttachment.activeSelf);
        public bool IsFirearmVisible => (_dynamicFirearmInstance != null && _dynamicFirearmInstance.activeSelf) || (_pistolAttachment != null && _pistolAttachment.activeSelf);
        public bool IsSecondaryFirearmVisible => _dynamicSecondaryFirearmInstance != null && _dynamicSecondaryFirearmInstance.activeSelf;
        public bool IsSecondaryMeleeVisible => _dynamicSecondaryMeleeInstance != null && _dynamicSecondaryMeleeInstance.activeSelf;
        public bool IsMeleeHeldInHand =>
            _holdMeleeInHand &&
            _anchorHandR != null &&
            ((_dynamicMeleeInstance != null && _dynamicMeleeInstance.transform.parent == _anchorHandR) ||
             (_dynamicSecondaryMeleeInstance != null && _dynamicSecondaryMeleeInstance.transform.parent == _anchorHandR));
        public bool IsFirearmHeldInHand =>
            _holdFirearmInHand &&
            _anchorHandR != null &&
            ((_dynamicFirearmInstance != null && _dynamicFirearmInstance.transform.parent == _anchorHandR) ||
             (_dynamicSecondaryFirearmInstance != null && _dynamicSecondaryFirearmInstance.transform.parent == _anchorHandR));
        public bool IsCrowbarVisible => IsMeleeVisible;
        public bool IsPistolVisible => IsFirearmVisible;
        public string ActiveMeleeWeaponId => _activeMeleeWeaponId;
        public string ActiveFirearmWeaponId => _activeFirearmWeaponId;
        public string ActiveSecondaryFirearmWeaponId => _activeSecondaryFirearmWeaponId;
        public string ActiveSecondaryMeleeWeaponId => _activeSecondaryMeleeWeaponId;
        public WeaponAttachmentFlags ActiveFirearmAttachments => _activeFirearmAttachments;
        public WeaponAttachmentFlags ActiveSecondaryFirearmAttachments => _activeSecondaryFirearmAttachments;
        public GameObject ActiveMeleeWorldObject => _dynamicMeleeInstance != null ? _dynamicMeleeInstance : _crowbarAttachment;
        public GameObject ActiveFirearmWorldObject => _dynamicFirearmInstance != null ? _dynamicFirearmInstance : _pistolAttachment;
        public GameObject ActiveSecondaryFirearmWorldObject => _dynamicSecondaryFirearmInstance;
        public GameObject ActiveSecondaryMeleeWorldObject => _dynamicSecondaryMeleeInstance;
        public bool HasArmorLayer => _layer3Armor != null;
        public Transform AnchorBackMelee => _anchorBackMelee;
        public Transform AnchorBackFirearm => _anchorBackFirearm;
        public Transform AnchorHipPistol => _anchorHipPistol;

        public int SkinnedLayerCount
        {
            get
            {
                SkinnedMeshRenderer[] smrs = GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: true);
                if (smrs == null) return 0;
                int count = 0;
                for (int i = 0; i < smrs.Length; i++)
                {
                    SkinnedMeshRenderer smr = smrs[i];
                    if (smr == null) continue;
                    string n = smr.name;
                    if (n.EndsWith("_LOD1", StringComparison.OrdinalIgnoreCase) ||
                        n.EndsWith("_LOD2", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    count++;
                }
                return count;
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
            // Issue #22: Fallback to Unity Humanoid RightHand bone if Anchor_Hand_R empty is absent on rig.
            if (_anchorHandR == null && _animator != null && _animator.isHuman)
            {
                _anchorHandR = _animator.GetBoneTransform(HumanBodyBones.RightHand);
            }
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
            SetHeldWeaponSlots(holdMeleeInHand: _holdMeleeInHand && !holdInHand, holdFirearmInHand: holdInHand);
        }

        /// <summary>
        /// Issue #22: Mounts either the active Melee weapon OR the active Firearm into Anchor_Hand_R
        /// while stowing the inactive weapon on the backpack anchors.
        /// </summary>
        public void SetHeldWeaponSlots(bool holdMeleeInHand, bool holdFirearmInHand)
        {
            AutoResolveReferencesIfNeeded();
            _holdMeleeInHand = holdMeleeInHand && !holdFirearmInHand;
            _holdFirearmInHand = holdFirearmInHand;

            if (!string.IsNullOrEmpty(_activeMeleeWeaponId) && _dynamicMeleeInstance != null)
            {
                Transform meleeAnchor = ResolveMeleeAnchor();
                if (meleeAnchor != null)
                {
                    if (_dynamicMeleeInstance.transform.parent != meleeAnchor)
                    {
                        _dynamicMeleeInstance.transform.SetParent(meleeAnchor, worldPositionStays: false);
                    }

                    ApplyMeleeAnchorPose(_activeMeleeWeaponId, _dynamicMeleeInstance.transform, _holdMeleeInHand && meleeAnchor == _anchorHandR);
                }
            }

            if (!string.IsNullOrEmpty(_activeFirearmWeaponId) && _dynamicFirearmInstance != null)
            {
                Transform firearmAnchor = ResolveFirearmAnchor(_activeFirearmWeaponId);
                if (firearmAnchor != null)
                {
                    if (_dynamicFirearmInstance.transform.parent != firearmAnchor)
                    {
                        _dynamicFirearmInstance.transform.SetParent(firearmAnchor, worldPositionStays: false);
                    }

                    ApplyFirearmAnchorPose(_activeFirearmWeaponId, _dynamicFirearmInstance.transform, _holdFirearmInHand && firearmAnchor == _anchorHandR);
                }
            }

            RefreshHeldWeaponLeftGripCache();
            RefreshHeldFirearmMuzzleCache();
        }

        /// <summary>
        /// Mounts either Slot 1 (index 0), Slot 2 (index 1), or empty hands (index 2 = Unarmed)
        /// while stowing inactive weapons on the backpack anchors.
        /// </summary>
        public void SetHeldDualWeaponSlot(int activeSlotIndex)
        {
            AutoResolveReferencesIfNeeded();
            int clamped = (activeSlotIndex == 0 || activeSlotIndex == 1) ? activeSlotIndex : 2;
            _dualActiveSlotIndex = clamped;

            bool holdPrimaryFirearm = clamped != 2 && clamped == _primaryFirearmSlotIndex && _dynamicFirearmInstance != null && _dynamicFirearmInstance.activeSelf && _anchorHandR != null;
            bool holdSecondaryFirearm = clamped != 2 && clamped == _secondaryFirearmSlotIndex && _dynamicSecondaryFirearmInstance != null && _dynamicSecondaryFirearmInstance.activeSelf && _anchorHandR != null;
            bool holdPrimaryMelee = clamped != 2 && clamped == _primaryMeleeSlotIndex && _dynamicMeleeInstance != null && _dynamicMeleeInstance.activeSelf && _anchorHandR != null;
            bool holdSecondaryMelee = clamped != 2 && clamped == _secondaryMeleeSlotIndex && _dynamicSecondaryMeleeInstance != null && _dynamicSecondaryMeleeInstance.activeSelf && _anchorHandR != null;

            _holdFirearmInHand = holdPrimaryFirearm || holdSecondaryFirearm;
            _holdMeleeInHand = !_holdFirearmInHand && (holdPrimaryMelee || holdSecondaryMelee);

            if (!string.IsNullOrEmpty(_activeFirearmWeaponId) && _dynamicFirearmInstance != null)
            {
                Transform target = holdPrimaryFirearm ? _anchorHandR : ResolveFirearmAnchorStowed();
                if (target != null)
                {
                    if (_dynamicFirearmInstance.transform.parent != target)
                    {
                        _dynamicFirearmInstance.transform.SetParent(target, worldPositionStays: false);
                    }

                    ApplyFirearmAnchorPose(_activeFirearmWeaponId, _dynamicFirearmInstance.transform, holdPrimaryFirearm);
                }
            }

            if (!string.IsNullOrEmpty(_activeSecondaryFirearmWeaponId) && _dynamicSecondaryFirearmInstance != null)
            {
                Transform target = holdSecondaryFirearm ? _anchorHandR : ResolveFirearmRightBackAnchor();
                if (target != null)
                {
                    if (_dynamicSecondaryFirearmInstance.transform.parent != target)
                    {
                        _dynamicSecondaryFirearmInstance.transform.SetParent(target, worldPositionStays: false);
                    }

                    ApplyFirearmAnchorPose(_activeSecondaryFirearmWeaponId, _dynamicSecondaryFirearmInstance.transform, holdSecondaryFirearm);
                }
            }

            if (!string.IsNullOrEmpty(_activeMeleeWeaponId) && _dynamicMeleeInstance != null)
            {
                Transform target = holdPrimaryMelee ? _anchorHandR : ResolveMeleeAnchorStowed();
                if (target != null)
                {
                    if (_dynamicMeleeInstance.transform.parent != target)
                    {
                        _dynamicMeleeInstance.transform.SetParent(target, worldPositionStays: false);
                    }

                    ApplyMeleeAnchorPose(_activeMeleeWeaponId, _dynamicMeleeInstance.transform, holdPrimaryMelee);
                }
            }

            if (!string.IsNullOrEmpty(_activeSecondaryMeleeWeaponId) && _dynamicSecondaryMeleeInstance != null)
            {
                Transform target = holdSecondaryMelee ? _anchorHandR : ResolveMeleeLeftBackAnchor();
                if (target != null)
                {
                    if (_dynamicSecondaryMeleeInstance.transform.parent != target)
                    {
                        _dynamicSecondaryMeleeInstance.transform.SetParent(target, worldPositionStays: false);
                    }

                    ApplyMeleeAnchorPose(_activeSecondaryMeleeWeaponId, _dynamicSecondaryMeleeInstance.transform, holdSecondaryMelee);
                }
            }

            RefreshHeldWeaponLeftGripCache();
            RefreshHeldFirearmMuzzleCache();
        }

        /// <summary>
        /// Zero-GC lookup for the currently held weapon's left-hand grip anchor.
        /// Prefers a mounted WorldMod_VerticalGrip's Anchor_Grip_L over the weapon's own Anchor_Grip_L.
        /// </summary>
        public bool TryGetHeldWeaponLeftGripAnchor(out Transform leftGripAnchor, out bool isVerticalGrip)
        {
            if (_cachedHeldLeftGripAnchor != null && !_cachedHeldLeftGripAnchor.gameObject.activeInHierarchy)
            {
                RefreshHeldWeaponLeftGripCache();
            }

            leftGripAnchor = _cachedHeldLeftGripAnchor;
            isVerticalGrip = _cachedHeldIsVerticalGrip;
            return leftGripAnchor != null;
        }

        /// <summary>
        /// Zero-GC lookup for the active firearm's muzzle tip anchor (supports dual-firearm rigs).
        /// Prefers a mounted Suppressor or MuzzleBrake anchor over the firearm's own muzzle anchor.
        /// </summary>
        public bool TryGetHeldFirearmMuzzleAnchor(out Transform muzzleAnchor)
        {
            if (_muzzleAnchorCacheDirty ||
                (_cachedHeldFirearmMuzzleAnchor != null && !_cachedHeldFirearmMuzzleAnchor.gameObject.activeInHierarchy))
            {
                RefreshHeldFirearmMuzzleCache();
            }

            muzzleAnchor = _cachedHeldFirearmMuzzleAnchor;
            return muzzleAnchor != null;
        }

        /// <summary>
        /// Resolves the world-space muzzle position and forward direction for whichever firearm is currently held.
        /// </summary>
        public bool TryGetHeldMuzzleWorldPose(out Vector3 pos, out Vector3 fwd)
        {
            if (TryGetHeldFirearmMuzzleAnchor(out Transform anchor) && anchor != null)
            {
                pos = anchor.position;
                Vector3 anchorFwd = anchor.forward;
                fwd = anchorFwd.sqrMagnitude > 0.0001f ? anchorFwd.normalized : transform.forward;
                return true;
            }

            pos = transform.position + (Vector3.up * 1.42f) + (transform.forward * 0.55f);
            fwd = transform.forward;
            return false;
        }

        private void RefreshHeldFirearmMuzzleCache()
        {
            _muzzleAnchorCacheDirty = false;
            _cachedHeldFirearmMuzzleAnchor = null;

            bool secondaryHeld = _dynamicSecondaryFirearmInstance != null &&
                                 _dynamicSecondaryFirearmInstance.activeSelf &&
                                 _anchorHandR != null &&
                                 _dynamicSecondaryFirearmInstance.transform.parent == _anchorHandR;
            bool primaryHeld = _dynamicFirearmInstance != null &&
                               _dynamicFirearmInstance.activeSelf &&
                               _anchorHandR != null &&
                               _dynamicFirearmInstance.transform.parent == _anchorHandR;

            if (secondaryHeld)
            {
                _cachedHeldFirearmMuzzleAnchor = ResolveFirearmInstanceMuzzleAnchor(_dynamicSecondaryFirearmInstance.transform, _mountedSecondaryModsByFlag);
                if (_cachedHeldFirearmMuzzleAnchor != null)
                {
                    return;
                }
            }

            if (primaryHeld)
            {
                _cachedHeldFirearmMuzzleAnchor = ResolveFirearmInstanceMuzzleAnchor(_dynamicFirearmInstance.transform, _mountedModsByFlag);
                if (_cachedHeldFirearmMuzzleAnchor != null)
                {
                    return;
                }
            }

            if (_dynamicFirearmInstance != null && _dynamicFirearmInstance.activeSelf)
            {
                _cachedHeldFirearmMuzzleAnchor = ResolveFirearmInstanceMuzzleAnchor(_dynamicFirearmInstance.transform, _mountedModsByFlag);
                if (_cachedHeldFirearmMuzzleAnchor != null)
                {
                    return;
                }
            }

            if (_dynamicSecondaryFirearmInstance != null && _dynamicSecondaryFirearmInstance.activeSelf)
            {
                _cachedHeldFirearmMuzzleAnchor = ResolveFirearmInstanceMuzzleAnchor(_dynamicSecondaryFirearmInstance.transform, _mountedSecondaryModsByFlag);
                if (_cachedHeldFirearmMuzzleAnchor != null)
                {
                    return;
                }
            }

            if (_pistolAttachment != null && _pistolAttachment.activeSelf)
            {
                Transform legacyMuzzle = FindDescendantTransform(_pistolAttachment.transform, "Anchor_Muzzle")
                    ?? FindDescendantTransform(_pistolAttachment.transform, "MuzzleTip");
                if (legacyMuzzle != null)
                {
                    _cachedHeldFirearmMuzzleAnchor = legacyMuzzle;
                }
            }
        }

        private static Transform ResolveFirearmInstanceMuzzleAnchor(
            Transform firearmRoot,
            Dictionary<WeaponAttachmentFlags, GameObject> mountedMods)
        {
            if (firearmRoot == null)
            {
                return null;
            }

            if (mountedMods != null)
            {
                if (mountedMods.TryGetValue(WeaponAttachmentFlags.Suppressor, out GameObject supGo) &&
                    supGo != null && supGo.activeSelf)
                {
                    Transform supMuzzle = FindDescendantTransform(supGo.transform, "Anchor_Muzzle")
                        ?? FindDescendantTransform(supGo.transform, "MuzzleTip");
                    if (supMuzzle != null)
                    {
                        return supMuzzle;
                    }
                }

                if (mountedMods.TryGetValue(WeaponAttachmentFlags.MuzzleBrake, out GameObject brakeGo) &&
                    brakeGo != null && brakeGo.activeSelf)
                {
                    Transform brakeMuzzle = FindDescendantTransform(brakeGo.transform, "Anchor_Muzzle")
                        ?? FindDescendantTransform(brakeGo.transform, "MuzzleTip");
                    if (brakeMuzzle != null)
                    {
                        return brakeMuzzle;
                    }
                }
            }

            return FindDescendantTransform(firearmRoot, "Anchor_Muzzle")
                ?? FindDescendantTransform(firearmRoot, "MuzzleTip");
        }

        private void RefreshHeldWeaponLeftGripCache()
        {
            _cachedHeldLeftGripAnchor = null;
            _cachedHeldIsVerticalGrip = false;

            if (IsFirearmHeldInHand)
            {
                bool secondaryHeld = _dynamicSecondaryFirearmInstance != null &&
                                     _dynamicSecondaryFirearmInstance.activeSelf &&
                                     _anchorHandR != null &&
                                     _dynamicSecondaryFirearmInstance.transform.parent == _anchorHandR;
                Transform heldRoot = secondaryHeld
                    ? _dynamicSecondaryFirearmInstance.transform
                    : (_dynamicFirearmInstance != null ? _dynamicFirearmInstance.transform : null);
                Dictionary<WeaponAttachmentFlags, GameObject> mods = secondaryHeld
                    ? _mountedSecondaryModsByFlag
                    : _mountedModsByFlag;

                if (heldRoot != null)
                {
                    if (mods.TryGetValue(WeaponAttachmentFlags.VerticalGrip, out GameObject vertGripGo) &&
                        vertGripGo != null && vertGripGo.activeSelf)
                    {
                        Transform vertGripAnchor = FindDescendantTransform(vertGripGo.transform, "Anchor_Grip_L");
                        if (vertGripAnchor != null)
                        {
                            _cachedHeldLeftGripAnchor = vertGripAnchor;
                            _cachedHeldIsVerticalGrip = true;
                            return;
                        }
                    }

                    Transform weaponLeftGrip = FindActiveWeaponLeftGripExcludingInactiveMods(heldRoot, out bool foundVertGrip);
                    if (weaponLeftGrip != null)
                    {
                        _cachedHeldLeftGripAnchor = weaponLeftGrip;
                        _cachedHeldIsVerticalGrip = foundVertGrip;
                        return;
                    }
                }
            }

            if (IsMeleeHeldInHand)
            {
                bool secondaryMeleeHeld = _dynamicSecondaryMeleeInstance != null &&
                                          _dynamicSecondaryMeleeInstance.activeSelf &&
                                          _anchorHandR != null &&
                                          _dynamicSecondaryMeleeInstance.transform.parent == _anchorHandR;
                Transform heldMelee = secondaryMeleeHeld
                    ? _dynamicSecondaryMeleeInstance.transform
                    : (_dynamicMeleeInstance != null ? _dynamicMeleeInstance.transform : null);
                if (heldMelee != null)
                {
                    Transform meleeLeftGrip = FindDescendantTransform(heldMelee, "Anchor_Grip_L");
                    if (meleeLeftGrip != null)
                    {
                        _cachedHeldLeftGripAnchor = meleeLeftGrip;
                        _cachedHeldIsVerticalGrip = false;
                    }
                }
            }
        }

        private static Transform FindActiveWeaponLeftGripExcludingInactiveMods(Transform weaponRoot, out bool isVerticalGrip)
        {
            isVerticalGrip = false;
            if (weaponRoot == null)
            {
                return null;
            }

            Transform underbarrel = FindDescendantTransform(weaponRoot, "Anchor_Underbarrel");
            if (underbarrel != null)
            {
                for (int i = 0; i < underbarrel.childCount; i++)
                {
                    Transform modChild = underbarrel.GetChild(i);
                    if (modChild == null || !modChild.gameObject.activeSelf)
                    {
                        continue;
                    }

                    if (string.Equals(modChild.name, "WorldMod_VerticalGrip", StringComparison.OrdinalIgnoreCase) ||
                        modChild.name.IndexOf("VerticalGrip", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        Transform modGrip = FindDescendantTransform(modChild, "Anchor_Grip_L");
                        if (modGrip != null)
                        {
                            isVerticalGrip = true;
                            return modGrip;
                        }
                    }
                }
            }

            Transform fallback = FindDescendantTransform(weaponRoot, "Anchor_Grip_L");
            if (fallback != null && fallback.gameObject.activeInHierarchy)
            {
                return fallback;
            }

            return null;
        }

        /// <summary>
        /// Synchronizes visible modular weapons, attachments, and gear with the current Hub <see cref="LoadoutSelection"/>.
        /// </summary>
        public void ApplyLoadout(LoadoutSelection loadout)
        {
            if (loadout.HasExplicitDualSlots)
            {
                WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
                string s1Id = loadout.TakeSlot1 ? (loadout.Slot1WeaponId ?? string.Empty).Trim() : string.Empty;
                string s2Id = loadout.TakeSlot2 ? (loadout.Slot2WeaponId ?? string.Empty).Trim() : string.Empty;
                bool s1IsFirearm = !string.IsNullOrEmpty(s1Id) && wCat.TryGetWeapon(s1Id, out WeaponDefinition d1) && d1.Slot == ActiveWeaponSlot.Firearm;
                bool s2IsFirearm = !string.IsNullOrEmpty(s2Id) && wCat.TryGetWeapon(s2Id, out WeaponDefinition d2) && d2.Slot == ActiveWeaponSlot.Firearm;

                if (s1IsFirearm && s2IsFirearm)
                {
                    // Issue #201: Two firearms equipped -> Slot 2 sits on left backpack anchor, Slot 1 sits on right backpack anchor.
                    AutoResolveReferencesIfNeeded();
                    ClearSecondaryMeleeWeapon();
                    ApplyMeleeWorldWeapon(false, string.Empty);
                    ApplyFirearmWorldWeapon(true, s2Id, loadout.Slot2Attachments);
                    ApplySecondaryFirearmWorldWeapon(true, s1Id, loadout.Slot1Attachments);
                    return;
                }

                if (!string.IsNullOrEmpty(s1Id) && !s1IsFirearm && !string.IsNullOrEmpty(s2Id) && !s2IsFirearm)
                {
                    // Issue #201: Two melee weapons equipped -> Slot 1 on right backpack anchor, Slot 2 on left backpack anchor.
                    AutoResolveReferencesIfNeeded();
                    ClearSecondaryFirearmWeapon();
                    ApplyFirearmWorldWeapon(false, string.Empty, WeaponAttachmentFlags.None);
                    ApplyMeleeWorldWeapon(true, s1Id);
                    ApplySecondaryMeleeWorldWeapon(true, s2Id);
                    return;
                }

                string meleeId = (!string.IsNullOrEmpty(s1Id) && !s1IsFirearm) ? s1Id : ((!string.IsNullOrEmpty(s2Id) && !s2IsFirearm) ? s2Id : string.Empty);
                bool takeGun = s1IsFirearm || s2IsFirearm;
                string gunId = s2IsFirearm ? s2Id : (s1IsFirearm ? s1Id : string.Empty);
                WeaponAttachmentFlags gunMods = s2IsFirearm ? loadout.Slot2Attachments : (s1IsFirearm ? loadout.Slot1Attachments : WeaponAttachmentFlags.None);
                ApplyWeaponLoadout(!string.IsNullOrEmpty(meleeId), meleeId, takeGun, gunId, gunMods);
                return;
            }

            ApplyWeaponLoadout(
                loadout.TakeMelee,
                loadout.MeleeWeaponId,
                loadout.TakeFirearm,
                loadout.FirearmWeaponId,
                loadout.FirearmAttachments);
        }

        /// <summary>
        /// Dual-slot world weapon mounting for Co-op avatars and Hub previews.
        /// Supports 2 firearms, 2 melee weapons, mixed 1+1, single weapon, or completely unarmed deployments,
        /// keeping standard magazine visibility synchronized on both firearms and placing inactive weapons on the back.
        /// </summary>
        public void ApplyDualSlotWeaponLoadout(
            string slot1WeaponId,
            WeaponAttachmentFlags slot1Attachments,
            string slot2WeaponId,
            WeaponAttachmentFlags slot2Attachments,
            int activeSlotIndex)
        {
            AutoResolveReferencesIfNeeded();
            _usingDualSlotMode = true;
            _primaryFirearmSlotIndex = -1;
            _secondaryFirearmSlotIndex = -1;
            _primaryMeleeSlotIndex = -1;
            _secondaryMeleeSlotIndex = -1;

            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            string s1Id = string.IsNullOrWhiteSpace(slot1WeaponId) ? string.Empty : slot1WeaponId.Trim();
            string s2Id = string.IsNullOrWhiteSpace(slot2WeaponId) ? string.Empty : slot2WeaponId.Trim();
            bool s1Has = !string.IsNullOrEmpty(s1Id);
            bool s2Has = !string.IsNullOrEmpty(s2Id);
            bool s1IsFirearm = s1Has && wCat.TryGetWeapon(s1Id, out WeaponDefinition d1) && d1.Slot == ActiveWeaponSlot.Firearm;
            bool s2IsFirearm = s2Has && wCat.TryGetWeapon(s2Id, out WeaponDefinition d2) && d2.Slot == ActiveWeaponSlot.Firearm;

            if (s1IsFirearm && s2IsFirearm)
            {
                ClearSecondaryMeleeWeapon();
                ApplyMeleeWorldWeapon(false, string.Empty);
                _primaryFirearmSlotIndex = 1;
                _secondaryFirearmSlotIndex = 0;
                ApplyFirearmWorldWeapon(true, s2Id, slot2Attachments);
                ApplySecondaryFirearmWorldWeapon(true, s1Id, slot1Attachments);
            }
            else if (s1Has && !s1IsFirearm && s2Has && !s2IsFirearm)
            {
                ClearSecondaryFirearmWeapon();
                ApplyFirearmWorldWeapon(false, string.Empty, WeaponAttachmentFlags.None);
                _primaryMeleeSlotIndex = 0;
                _secondaryMeleeSlotIndex = 1;
                ApplyMeleeWorldWeapon(true, s1Id);
                ApplySecondaryMeleeWorldWeapon(true, s2Id);
            }
            else
            {
                ClearSecondaryFirearmWeapon();
                ClearSecondaryMeleeWeapon();

                int meleeSlot = (s1Has && !s1IsFirearm) ? 0 : ((s2Has && !s2IsFirearm) ? 1 : -1);
                int firearmSlot = s1IsFirearm ? 0 : (s2IsFirearm ? 1 : -1);

                _primaryMeleeSlotIndex = meleeSlot;
                _primaryFirearmSlotIndex = firearmSlot;

                ApplyMeleeWorldWeapon(
                    meleeSlot >= 0,
                    meleeSlot == 0 ? s1Id : (meleeSlot == 1 ? s2Id : string.Empty));
                ApplyFirearmWorldWeapon(
                    firearmSlot >= 0,
                    firearmSlot == 0 ? s1Id : (firearmSlot == 1 ? s2Id : string.Empty),
                    firearmSlot == 0 ? slot1Attachments : (firearmSlot == 1 ? slot2Attachments : WeaponAttachmentFlags.None));
            }

            SetHeldDualWeaponSlot(activeSlotIndex);
        }

        public void ApplyWeaponLoadout(
            bool takeMelee,
            string meleeWeaponId,
            bool takeFirearm,
            string firearmWeaponId,
            WeaponAttachmentFlags firearmAttachments)
        {
            AutoResolveReferencesIfNeeded();

            _usingDualSlotMode = false;
            _primaryFirearmSlotIndex = -1;
            _secondaryFirearmSlotIndex = -1;
            _primaryMeleeSlotIndex = -1;
            _secondaryMeleeSlotIndex = -1;
            ClearSecondaryFirearmWeapon();
            ClearSecondaryMeleeWeapon();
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
            bool effectiveHeadgearVisible = showHeadgear && _layer4Head != null;
            SyncBlendShapes(effectiveArmorVisible, effectiveHeadgearVisible);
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
            if (smr == null)
            {
                SkinnedMeshRenderer[] childSmrs = layerObj.GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: true);
                for (int i = 0; i < childSmrs.Length; i++)
                {
                    SkinnedMeshRenderer candidate = childSmrs[i];
                    if (candidate == null || candidate.sharedMesh == null)
                    {
                        continue;
                    }

                    int candidateIdx = candidate.sharedMesh.GetBlendShapeIndex(shapeName);
                    if (candidateIdx >= 0)
                    {
                        smr = candidate;
                        index = candidateIdx;
                        return true;
                    }
                }

                return false;
            }

            if (smr.sharedMesh == null)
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
            Transform anchor = ResolveMeleeAnchor();

            if (prefab != null && anchor != null)
            {
                _dynamicMeleeInstance = Instantiate(prefab, anchor, worldPositionStays: false);
                _dynamicMeleeInstance.name = $"WorldMelee_{resolvedId}";
                _dynamicMeleeInstance.SetActive(true);
                _dynamicMeleeInstance.transform.localScale = Vector3.one;
                ApplyMeleeAnchorPose(resolvedId, _dynamicMeleeInstance.transform, _holdMeleeInHand && anchor == _anchorHandR);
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

            RefreshHeldWeaponLeftGripCache();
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
                RefreshHeldFirearmMuzzleCache();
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
                RefreshHeldFirearmMuzzleCache();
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
                _dynamicFirearmInstance.SetActive(true);
                _dynamicFirearmInstance.transform.localScale = Vector3.one;
                ApplyFirearmAnchorPose(resolvedId, _dynamicFirearmInstance.transform, _holdFirearmInHand && anchor == _anchorHandR);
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

            RefreshHeldWeaponLeftGripCache();
            RefreshHeldFirearmMuzzleCache();
        }

        private void ApplySecondaryFirearmWorldWeapon(
            bool takeFirearm,
            string firearmWeaponId,
            WeaponAttachmentFlags requestedAttachments)
        {
            if (!takeFirearm || string.IsNullOrWhiteSpace(firearmWeaponId))
            {
                ClearSecondaryFirearmWeapon();
                return;
            }

            string resolvedId = firearmWeaponId.Trim();
            WeaponAttachmentFlags supportedMask = WeaponCatalogConfig.Default().TryGetWeapon(resolvedId, out WeaponDefinition def)
                ? def.SupportedAttachments
                : ~WeaponAttachmentFlags.None;
            WeaponAttachmentFlags effectiveAttachments = requestedAttachments & supportedMask;

            bool weaponChanged = !string.Equals(_activeSecondaryFirearmWeaponId, resolvedId, StringComparison.Ordinal);
            if (_dynamicSecondaryFirearmInstance != null && !weaponChanged)
            {
                _dynamicSecondaryFirearmInstance.SetActive(true);
                if (_activeSecondaryFirearmAttachments != effectiveAttachments)
                {
                    MountSecondaryAttachments(_dynamicSecondaryFirearmInstance.transform, resolvedId, effectiveAttachments);
                    _activeSecondaryFirearmAttachments = effectiveAttachments;
                    RefreshHeldWeaponLeftGripCache();
                    RefreshHeldFirearmMuzzleCache();
                }
                return;
            }

            ClearSecondaryFirearmWeapon();
            GameObject prefab = ResolveWorldWeaponPrefab(resolvedId);
            Transform anchor = ResolveFirearmRightBackAnchor();
            if (prefab == null || anchor == null)
            {
                return;
            }

            _dynamicSecondaryFirearmInstance = Instantiate(prefab, anchor, worldPositionStays: false);
            _dynamicSecondaryFirearmInstance.name = $"WorldFirearmRight_{resolvedId}";
            _dynamicSecondaryFirearmInstance.SetActive(true);
            _dynamicSecondaryFirearmInstance.transform.localScale = Vector3.one;
            ApplyFirearmAnchorPose(resolvedId, _dynamicSecondaryFirearmInstance.transform, heldInHand: false);
            StripCollidersAndLights(_dynamicSecondaryFirearmInstance);

            _activeSecondaryFirearmWeaponId = resolvedId;
            _activeSecondaryFirearmAttachments = effectiveAttachments;
            MountSecondaryAttachments(_dynamicSecondaryFirearmInstance.transform, resolvedId, effectiveAttachments);
            RefreshHeldWeaponLeftGripCache();
            RefreshHeldFirearmMuzzleCache();
        }

        private void ApplySecondaryMeleeWorldWeapon(bool takeMelee, string meleeWeaponId)
        {
            if (!takeMelee || string.IsNullOrWhiteSpace(meleeWeaponId))
            {
                ClearSecondaryMeleeWeapon();
                return;
            }

            string resolvedId = meleeWeaponId.Trim();
            if (_dynamicSecondaryMeleeInstance != null && string.Equals(_activeSecondaryMeleeWeaponId, resolvedId, StringComparison.Ordinal))
            {
                _dynamicSecondaryMeleeInstance.SetActive(true);
                return;
            }

            ClearSecondaryMeleeWeapon();
            GameObject prefab = ResolveWorldWeaponPrefab(resolvedId);
            Transform anchor = ResolveMeleeLeftBackAnchor();
            if (prefab == null || anchor == null)
            {
                return;
            }

            _dynamicSecondaryMeleeInstance = Instantiate(prefab, anchor, worldPositionStays: false);
            _dynamicSecondaryMeleeInstance.name = $"WorldMeleeLeft_{resolvedId}";
            _dynamicSecondaryMeleeInstance.SetActive(true);
            _dynamicSecondaryMeleeInstance.transform.localScale = Vector3.one;
            ApplyMeleeAnchorPose(resolvedId, _dynamicSecondaryMeleeInstance.transform, heldInHand: false);
            StripCollidersAndLights(_dynamicSecondaryMeleeInstance);
            _activeSecondaryMeleeWeaponId = resolvedId;
        }

        private void ClearSecondaryFirearmWeapon()
        {
            ClearSecondaryMountedAttachments();
            _activeSecondaryFirearmWeaponId = string.Empty;
            _activeSecondaryFirearmAttachments = WeaponAttachmentFlags.None;
            DestroyDynamicObject(ref _dynamicSecondaryFirearmInstance);
        }

        private void ClearSecondaryMeleeWeapon()
        {
            _activeSecondaryMeleeWeaponId = string.Empty;
            DestroyDynamicObject(ref _dynamicSecondaryMeleeInstance);
        }

        private void MountSecondaryAttachments(Transform firearmRoot, string weaponId, WeaponAttachmentFlags attachments)
        {
            ClearSecondaryMountedAttachments();
            if (firearmRoot == null)
            {
                return;
            }

            WeaponVisualCatalog visualCatalog = WeaponVisualCatalog.Shared;
            visualCatalog.SyncStandardMagazineVisibility(firearmRoot, weaponId, attachments);
            if (attachments == WeaponAttachmentFlags.None)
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

                GameObject modInst = visualCatalog.MountAttachmentOnWeapon(
                    firearmRoot,
                    weaponId,
                    flag,
                    ResolveCustomAttachmentOverride,
                    "WorldModRight_");
                if (modInst == null)
                {
                    continue;
                }

                StripCollidersAndLights(modInst);
                _mountedSecondaryModsByFlag[flag] = modInst;
            }
        }

        private void ClearSecondaryMountedAttachments()
        {
            foreach (KeyValuePair<WeaponAttachmentFlags, GameObject> kvp in _mountedSecondaryModsByFlag)
            {
                if (kvp.Value != null)
                {
                    kvp.Value.SetActive(false);
                    DestroyRuntimeObject(kvp.Value);
                }
            }

            _mountedSecondaryModsByFlag.Clear();
        }

        private Transform ResolveFirearmRightBackAnchor()
        {
            if (_anchorBackFirearmRight == null)
            {
                _anchorBackFirearmRight = FindChildTransformByName(AnchorBackFirearmRightName);
            }

            if (_anchorBackFirearmRight == null)
            {
                Transform spineParent = _anchorBackFirearm != null && _anchorBackFirearm.parent != null
                    ? _anchorBackFirearm.parent
                    : (_anchorBackMelee != null && _anchorBackMelee.parent != null ? _anchorBackMelee.parent : transform);

                var rightSlingGo = new GameObject(AnchorBackFirearmRightName);
                rightSlingGo.transform.SetParent(spineParent, worldPositionStays: false);
                if (_anchorBackFirearm != null)
                {
                    Vector3 refPos = _anchorBackFirearm.localPosition;
                    rightSlingGo.transform.localPosition = new Vector3(-refPos.x, refPos.y, refPos.z);
                    rightSlingGo.transform.localRotation = _anchorBackFirearm.localRotation;
                }
                else if (_anchorBackMelee != null)
                {
                    rightSlingGo.transform.localPosition = _anchorBackMelee.localPosition;
                    rightSlingGo.transform.localRotation = _anchorBackMelee.localRotation * Quaternion.Euler(90f, 0f, 0f);
                }
                else
                {
                    rightSlingGo.transform.localPosition = new Vector3(0.20f, 0.04f, -0.22f);
                    rightSlingGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                }

                _anchorBackFirearmRight = rightSlingGo.transform;
            }

            return _anchorBackFirearmRight;
        }

        private Transform ResolveMeleeLeftBackAnchor()
        {
            if (_anchorBackMeleeLeft == null)
            {
                _anchorBackMeleeLeft = FindChildTransformByName(AnchorBackMeleeLeftName);
            }

            if (_anchorBackMeleeLeft == null)
            {
                Transform spineParent = _anchorBackMelee != null && _anchorBackMelee.parent != null
                    ? _anchorBackMelee.parent
                    : transform;

                var leftMeleeGo = new GameObject(AnchorBackMeleeLeftName);
                leftMeleeGo.transform.SetParent(spineParent, worldPositionStays: false);
                if (_anchorBackMelee != null)
                {
                    Vector3 refPos = _anchorBackMelee.localPosition;
                    leftMeleeGo.transform.localPosition = new Vector3(-refPos.x, refPos.y, refPos.z);
                    leftMeleeGo.transform.localRotation = _anchorBackMelee.localRotation;
                }
                else
                {
                    leftMeleeGo.transform.localPosition = new Vector3(-0.20f, 0.04f, -0.22f);
                    leftMeleeGo.transform.localRotation = Quaternion.identity;
                }

                _anchorBackMeleeLeft = leftMeleeGo.transform;
            }

            return _anchorBackMeleeLeft;
        }

        private Transform ResolveFirearmAnchor(string firearmWeaponId)
        {
            if (_holdFirearmInHand && !_usingDualSlotMode && _anchorHandR != null)
            {
                return _anchorHandR;
            }

            return ResolveFirearmAnchorStowed();
        }

        private Transform ResolveFirearmAnchorStowed()
        {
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

        private Transform ResolveMeleeAnchor()
        {
            if (_holdMeleeInHand && !_usingDualSlotMode && _anchorHandR != null)
            {
                return _anchorHandR;
            }

            return ResolveMeleeAnchorStowed();
        }

        private Transform ResolveMeleeAnchorStowed()
        {
            return _anchorBackMelee != null
                ? _anchorBackMelee
                : (_crowbarAttachment != null ? _crowbarAttachment.transform.parent : transform);
        }

        private static void ApplyMeleeAnchorPose(string meleeWeaponId, Transform weaponTransform, bool heldInHand = false)
        {
            if (weaponTransform == null) return;

            WeaponVisualCatalog.Shared.TryGetWeapon(meleeWeaponId, out WeaponVisualEntry entry);

            if (heldInHand)
            {
                Vector3 handPos = entry != null ? entry.WorldHandPos : Vector3.zero;
                Vector3 handEuler = entry != null && entry.WorldHandEuler.sqrMagnitude > 0.01f
                    ? entry.WorldHandEuler
                    : new Vector3(-75f, 90f, 0f);
                Quaternion targetRot = Quaternion.Euler(handEuler);
                weaponTransform.localRotation = targetRot;
                Transform gripR = FindDescendantTransform(weaponTransform, "Anchor_Grip_R");
                if (gripR != null)
                {
                    Vector3 gripLocal = weaponTransform.InverseTransformPoint(gripR.position);
                    Vector3 scaledGripLocal = Vector3.Scale(gripLocal, weaponTransform.localScale);
                    handPos -= targetRot * scaledGripLocal;
                }

                weaponTransform.localPosition = handPos;
                return;
            }

            if (entry != null)
            {
                weaponTransform.localPosition = entry.WorldBackpackPos;
                weaponTransform.localRotation = Quaternion.Euler(entry.WorldBackpackEuler);
            }
            else
            {
                weaponTransform.localPosition = Vector3.zero;
                weaponTransform.localRotation = Quaternion.identity;
            }
        }

        private static void ApplyFirearmAnchorPose(string firearmWeaponId, Transform weaponTransform, bool heldInHand)
        {
            if (weaponTransform == null) return;

            WeaponVisualCatalog.Shared.TryGetWeapon(firearmWeaponId, out WeaponVisualEntry entry);

            if (heldInHand)
            {
                Vector3 handPos = entry != null ? entry.WorldHandPos : Vector3.zero;
                Vector3 handEuler = entry != null ? entry.WorldHandEuler : Vector3.zero;
                Quaternion targetRot = Quaternion.Euler(handEuler);
                weaponTransform.localRotation = targetRot;
                Transform gripR = FindDescendantTransform(weaponTransform, "Anchor_Grip_R");
                if (gripR != null)
                {
                    Vector3 gripLocal = weaponTransform.InverseTransformPoint(gripR.position);
                    Vector3 scaledGripLocal = Vector3.Scale(gripLocal, weaponTransform.localScale);
                    handPos -= targetRot * scaledGripLocal;
                }

                weaponTransform.localPosition = handPos;
                return;
            }

            // Anchor_Back_Firearm local space (on left side of backpack, Char_Survivor_Hub.fbx untouched):
            if (entry != null)
            {
                weaponTransform.localPosition = entry.WorldBackpackPos;
                weaponTransform.localRotation = Quaternion.Euler(entry.WorldBackpackEuler);
            }
            else
            {
                weaponTransform.localPosition = Vector3.zero;
                weaponTransform.localRotation = Quaternion.identity;
            }
        }

        private void MountAttachments(Transform firearmRoot, WeaponAttachmentFlags attachments)
        {
            ClearMountedAttachments();
            if (firearmRoot == null)
            {
                return;
            }

            WeaponVisualCatalog visualCatalog = WeaponVisualCatalog.Shared;
            visualCatalog.SyncStandardMagazineVisibility(firearmRoot, _activeFirearmWeaponId, attachments);
            if (attachments == WeaponAttachmentFlags.None)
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

                GameObject modInst = visualCatalog.MountAttachmentOnWeapon(
                    firearmRoot,
                    _activeFirearmWeaponId,
                    flag,
                    ResolveCustomAttachmentOverride,
                    "WorldMod_");
                if (modInst == null)
                {
                    continue;
                }

                StripCollidersAndLights(modInst);
                _mountedModsByFlag[flag] = modInst;
            }

            RefreshHeldWeaponLeftGripCache();
            RefreshHeldFirearmMuzzleCache();
        }

        private GameObject ResolveCustomAttachmentOverride(WeaponAttachmentFlags flag)
        {
            return _attachmentPrefabOverrides.TryGetValue(flag, out GameObject custom) ? custom : null;
        }

        private void ClearMountedAttachments()
        {
            foreach (KeyValuePair<WeaponAttachmentFlags, GameObject> kvp in _mountedModsByFlag)
            {
                if (kvp.Value != null)
                {
                    kvp.Value.SetActive(false);
                    DestroyRuntimeObject(kvp.Value);
                }
            }

            _mountedModsByFlag.Clear();
            RefreshHeldWeaponLeftGripCache();
            RefreshHeldFirearmMuzzleCache();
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
            return WeaponVisualCatalog.Shared.GetWorldResourcePath(weaponId);
        }

        private GameObject FindChildByName(string childName)
        {
            Transform found = FindChildTransformByName(childName);
            if (found == null && IsModularLayerName(childName))
            {
                found = FindChildTransformByName(childName + "_LOD0");
            }

            return found != null ? found.gameObject : null;
        }

        private static bool IsModularLayerName(string childName)
        {
            return string.Equals(childName, Layer0BodyName, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(childName, Layer1BaseName, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(childName, Layer2JacketName, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(childName, Layer3ArmorName, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(childName, Layer4PackName, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(childName, Layer4HeadName, StringComparison.OrdinalIgnoreCase);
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
