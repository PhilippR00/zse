using System;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Controls the rigged Unity-Humanoid Survivor character's L0..L4 modular clothing layers,
    /// loadout-driven weapon attachments (crowbar on backpack, 9mm pistol in hip holster),
    /// and skeletal Animator playback (used in Hub_Bunker and future Co-op avatars).
    /// </summary>
    public sealed class SurvivorAppearanceRig : MonoBehaviour
    {
        public const string Layer0BodyName = "L0_Body_HeadHands";
        public const string Layer1BaseName = "L1_Base_CargoPantsBoots";
        public const string Layer2JacketName = "L2_Outer_FieldJacket";
        public const string Layer3ArmorName = "L3_Armor_PlateCarrierRig";
        public const string Layer4PackName = "L4_Pack_SurvivalBackpack";
        public const string Layer4HeadName = "L4_Head_BeanieGaiter";
        public const string WeaponCrowbarName = "Attach_Weapon_Crowbar";
        public const string WeaponPistolName = "Attach_Weapon_Pistol9mm";

        [Header("Rig & Animator")]
        [SerializeField] private Animator _animator;

        [Header("Modular Gear Layers (L0..L4)")]
        [SerializeField] private GameObject _layer0Body;
        [SerializeField] private GameObject _layer1Base;
        [SerializeField] private GameObject _layer2Jacket;
        [SerializeField] private GameObject _layer3Armor;
        [SerializeField] private GameObject _layer4Pack;
        [SerializeField] private GameObject _layer4Head;

        [Header("Loadout Weapon Attachments")]
        [SerializeField] private GameObject _crowbarAttachment;
        [SerializeField] private GameObject _pistolAttachment;

        public Animator Animator => _animator;
        public bool HasValidHumanoidAvatar => _animator != null && _animator.avatar != null && _animator.avatar.isValid && _animator.avatar.isHuman;
        public bool HasActiveAnimator => _animator != null && _animator.enabled && _animator.runtimeAnimatorController != null;
        public bool IsCrowbarVisible => _crowbarAttachment != null && _crowbarAttachment.activeSelf;
        public bool IsPistolVisible => _pistolAttachment != null && _pistolAttachment.activeSelf;

        public int SkinnedLayerCount
        {
            get
            {
                SkinnedMeshRenderer[] smrs = GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: true);
                return smrs != null ? smrs.Length : 0;
            }
        }

        private void Awake()
        {
            AutoResolveReferencesIfNeeded();
            ConfigureAnimator();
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
            if (_layer4Head == null) _layer4Head = FindChildByName(Layer4HeadName);
            if (_crowbarAttachment == null) _crowbarAttachment = FindChildByName(WeaponCrowbarName);
            if (_pistolAttachment == null) _pistolAttachment = FindChildByName(WeaponPistolName);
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

        /// <summary>
        /// Synchronizes visible modular weapons and gear with the current Hub <see cref="LoadoutSelection"/>.
        /// </summary>
        public void ApplyLoadout(LoadoutSelection loadout)
        {
            AutoResolveReferencesIfNeeded();

            if (_crowbarAttachment != null)
            {
                _crowbarAttachment.SetActive(loadout.TakeMelee);
            }

            if (_pistolAttachment != null)
            {
                _pistolAttachment.SetActive(loadout.TakeFirearm);
            }
        }

        public void SetLayerVisibility(bool showJacket, bool showArmor, bool showPack, bool showHeadgear)
        {
            AutoResolveReferencesIfNeeded();

            if (_layer2Jacket != null) _layer2Jacket.SetActive(showJacket);
            if (_layer3Armor != null) _layer3Armor.SetActive(showArmor);
            if (_layer4Pack != null) _layer4Pack.SetActive(showPack);
            if (_layer4Head != null) _layer4Head.SetActive(showHeadgear);
        }

        private GameObject FindChildByName(string childName)
        {
            Transform[] all = GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < all.Length; i++)
            {
                if (string.Equals(all[i].name, childName, StringComparison.OrdinalIgnoreCase))
                {
                    return all[i].gameObject;
                }
            }

            return null;
        }
    }
}
