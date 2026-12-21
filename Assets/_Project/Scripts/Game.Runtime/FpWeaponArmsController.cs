using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Zero-GC analytical 2-Bone Limb IK + anatomical finger-pose controller for the central
    /// Viktor v2 First-Person Arm-Rig (FP_Viktor_Arms.fbx).
    /// Dynamically tracks shooter torso stance in CameraTarget space from live Anchor_Grip_R /
    /// Anchor_Grip_L positions so both gloved palms stay locked onto every weapon's grip & forend
    /// in Hip, ADS, recoil, and melee swing with zero floating and zero 1-frame lag.
    /// Automatically hides when a legacy v1 weapon is active.
    /// </summary>
    public sealed class FpWeaponArmsController : MonoBehaviour
    {
        private struct FingerChain
        {
            public Transform Phalanx1;
            public Transform Phalanx2;
            public Transform Phalanx3;
            public Quaternion Bind1;
            public Quaternion Bind2;
            public Quaternion Bind3;
            public Vector3 CurlAxisLocal1;
            public Vector3 CurlAxisLocal2;
            public Vector3 CurlAxisLocal3;
            public Vector3 AdductAxisLocal1;
            public bool HasAdductAxis;
        }

        private struct ArmRigBones
        {
            public Transform Shoulder;
            public Transform UpperArm;
            public Transform ForeArm;
            public Transform Hand;
            public float UpperLength;
            public float ForeLength;
            public float PalmLength;
            public Vector3 UpperAxisLocal;
            public Vector3 ForeAxisLocal;
            public Vector3 HandForwardLocal;
            public Vector3 HandPalmLocal;
            public FingerChain Thumb;
            public FingerChain Index;
            public FingerChain Middle;
            public FingerChain Ring;
            public FingerChain Pinky;
            public bool IsValid;
        }

        private GameObject _armsInstance;
        private ArmRigBones _rightArm;
        private ArmRigBones _leftArm;
        private Transform _anchorGripR;
        private Transform _anchorGripL;
        private WeaponVisualEntry _activeVisualEntry;
        private WeaponGripType _activeGripType = WeaponGripType.TwoHandRifle;
        private bool _isUsingVerticalGrip;
        private float _lastAdsBlend01;
        private float _lastRightPalmDepthOffset = 0.001f;
        private float _lastLeftPalmDepthOffset = 0.003f;
        private bool _armsVisible;
        private bool _initialized;

        public bool HasValidRig => _initialized && _armsInstance != null && _rightArm.IsValid && _leftArm.IsValid;
        public bool IsArmsVisible => _armsVisible && _armsInstance != null && _armsInstance.activeInHierarchy;
        public WeaponGripType ActiveGripType => _activeGripType;
        public bool IsUsingVerticalGrip => _isUsingVerticalGrip;
        public bool HasLeftGripAnchor => _anchorGripL != null;
        public Vector3 RightAnchorWorldPosition => _anchorGripR != null ? _anchorGripR.position : transform.position;
        public Vector3 LeftAnchorWorldPosition => _anchorGripL != null ? _anchorGripL.position : transform.position;
        public GameObject ArmsInstance => _armsInstance;
        public Vector3 RightHandWorldPosition => _rightArm.Hand != null ? _rightArm.Hand.position : transform.position;
        public Vector3 LeftHandWorldPosition => _leftArm.Hand != null ? _leftArm.Hand.position : transform.position;
        public Vector3 RightPalmWorldPosition => ComputePalmWorldPosition(_rightArm, _lastRightPalmDepthOffset);
        public Vector3 LeftPalmWorldPosition => ComputePalmWorldPosition(_leftArm, _lastLeftPalmDepthOffset);

        public void EnsureInitialized(GameObject armsPrefabOverride = null)
        {
            if (_initialized && _armsInstance != null)
            {
                return;
            }

            GameObject prefab = armsPrefabOverride;
            if (prefab == null)
            {
                string resPath = WeaponVisualCatalog.Shared.FpArmsPrefabResourcePath;
                if (!string.IsNullOrEmpty(resPath))
                {
                    prefab = Resources.Load<GameObject>(resPath);
                }
            }

            if (prefab == null)
            {
                return;
            }

            // Parent to CameraTarget (transform.parent) so torso & shoulders orient cleanly in camera space
            Transform shoulderParent = transform.parent != null ? transform.parent : transform;
            _armsInstance = Instantiate(prefab, shoulderParent, worldPositionStays: false);
            _armsInstance.name = "FP_Viktor_Arms_Instance";
            _armsInstance.transform.localPosition = new Vector3(0.0f, -0.25f, 0.0f);
            _armsInstance.transform.localRotation = Quaternion.identity;
            _armsInstance.transform.localScale = Vector3.one;

            ConfigureRenderers(_armsInstance);
            ResolveArmBones(_armsInstance.transform, isRight: true, out _rightArm);
            ResolveArmBones(_armsInstance.transform, isRight: false, out _leftArm);
            _armsInstance.SetActive(false);
            _armsVisible = false;
            _initialized = true;
        }

        public void BindToWeapon(GameObject activeWeaponGo, WeaponVisualEntry visualEntry)
        {
            if (activeWeaponGo == null || visualEntry == null || visualEntry.AssetVersion < 2)
            {
                SetArmsVisible(false);
                _anchorGripR = null;
                _anchorGripL = null;
                _activeVisualEntry = null;
                _isUsingVerticalGrip = false;
                return;
            }

            EnsureInitialized();
            if (!HasValidRig)
            {
                return;
            }

            _activeVisualEntry = visualEntry;
            _anchorGripR = FindDescendant(activeWeaponGo.transform, "Anchor_Grip_R");
            _anchorGripL = ResolveLeftGripAnchor(activeWeaponGo.transform, out _isUsingVerticalGrip);
            _activeGripType = visualEntry.GripType;

            bool hasPrimaryGrip = _anchorGripR != null;
            SetArmsVisible(hasPrimaryGrip);
            if (hasPrimaryGrip)
            {
                ApplyFingerPoses(_rightArm, _activeGripType, isRight: true, isVerticalGrip: false, _activeVisualEntry);
                ApplyFingerPoses(_leftArm, _activeGripType, isRight: false, _isUsingVerticalGrip, _activeVisualEntry);
                SolveArmsNow(_lastAdsBlend01);
            }
        }

        private static Transform ResolveLeftGripAnchor(Transform weaponRoot, out bool isVerticalGrip)
        {
            isVerticalGrip = false;
            if (weaponRoot == null)
            {
                return null;
            }

            // Prefer an ACTIVE mounted vertical grip under Anchor_Underbarrel (ignore inactive/deferred-destroyed mods!)
            Transform underbarrel = FindDescendant(weaponRoot, "Anchor_Underbarrel");
            if (underbarrel != null)
            {
                for (int i = 0; i < underbarrel.childCount; i++)
                {
                    Transform modChild = underbarrel.GetChild(i);
                    if (modChild == null || !modChild.gameObject.activeSelf)
                    {
                        continue;
                    }

                    bool isNamedVertGrip = string.Equals(modChild.name, "Mounted_VerticalGrip", StringComparison.OrdinalIgnoreCase) ||
                                           modChild.name.IndexOf("VerticalGrip", StringComparison.OrdinalIgnoreCase) >= 0;
                    Transform modGripL = FindDescendant(modChild, "Anchor_Grip_L");
                    if (modGripL != null && (isNamedVertGrip || modGripL.gameObject.activeSelf))
                    {
                        isVerticalGrip = true;
                        return modGripL;
                    }
                }
            }

            // Secondary check: active Mounted_VerticalGrip anywhere under weapon root
            Transform mountedVertGrip = FindActiveDescendant(weaponRoot, "Mounted_VerticalGrip");
            if (mountedVertGrip != null)
            {
                Transform modGripL = FindDescendant(mountedVertGrip, "Anchor_Grip_L");
                if (modGripL != null)
                {
                    isVerticalGrip = true;
                    return modGripL;
                }
            }

            return FindDescendant(weaponRoot, "Anchor_Grip_L");
        }

        public void SetArmsVisible(bool visible)
        {
            _armsVisible = visible;
            if (_armsInstance != null && _armsInstance.activeSelf != visible)
            {
                _armsInstance.SetActive(visible);
            }
        }

        private void LateUpdate()
        {
            if (!_armsVisible || !HasValidRig || _anchorGripR == null)
            {
                return;
            }

            SolveArmsNow(_lastAdsBlend01);
        }

        public void SolveArmsNow(float adsBlend01 = -1f)
        {
            if (adsBlend01 >= 0f)
            {
                _lastAdsBlend01 = Mathf.Clamp01(adsBlend01);
            }

            if (!HasValidRig || _anchorGripR == null)
            {
                return;
            }

            Transform camSpace = _armsInstance.transform.parent != null ? _armsInstance.transform.parent : transform;

            // 1. Compute exact wrist target positions & anatomical palm orientations from weapon anchors + data overrides
            Vector3 rPalmOffset = _activeVisualEntry != null ? _activeVisualEntry.FpRightPalmOffset : Vector3.zero;
            Vector3 rEulerOffset = _activeVisualEntry != null ? _activeVisualEntry.FpRightHandEulerOffset : Vector3.zero;
            ComputeDesiredHandFrame(_anchorGripR, _activeGripType, isRight: true, isVerticalGrip: false, _rightArm.PalmLength,
                rPalmOffset, rEulerOffset, out Vector3 rWristWorld, out Vector3 rFwd, out Vector3 rPalm, out _lastRightPalmDepthOffset);

            bool hasLeftGrip = _anchorGripL != null;
            Vector3 lWristWorld;
            Vector3 lFwd;
            Vector3 lPalm;
            if (hasLeftGrip)
            {
                Vector3 lPalmOffset = _activeVisualEntry != null ? _activeVisualEntry.FpLeftPalmOffset : Vector3.zero;
                Vector3 lEulerOffset = _activeVisualEntry != null ? _activeVisualEntry.FpLeftHandEulerOffset : Vector3.zero;
                ComputeDesiredHandFrame(_anchorGripL, _activeGripType, isRight: false, _isUsingVerticalGrip, _leftArm.PalmLength,
                    lPalmOffset, lEulerOffset, out lWristWorld, out lFwd, out lPalm, out _lastLeftPalmDepthOffset);
            }
            else
            {
                lWristWorld = camSpace.TransformPoint(new Vector3(-0.36f, -0.70f, -0.06f));
                lFwd = camSpace.forward;
                lPalm = camSpace.right;
                _lastLeftPalmDepthOffset = 0.002f;
            }

            // 2. Dynamic shooter-stance torso positioning so BOTH hands stay comfortably within arm reach
            //    in Hip AND ADS on every weapon (from 0.21m Pistol to 1.16m AWP .308 Sniper).
            Vector3 rCam = camSpace.InverseTransformPoint(rWristWorld);
            Vector3 lCam = camSpace.InverseTransformPoint(lWristWorld);

            bool isLongRifle = _activeGripType == WeaponGripType.TwoHandSksWood ||
                               _activeGripType == WeaponGripType.TwoHandSniperThumbhole ||
                               _activeGripType == WeaponGripType.TwoHandShotgun;
            float baseBackHip = isLongRifle ? 0.28f : 0.32f;
            float baseBackAds = isLongRifle ? 0.25f : 0.29f;
            float stanceBack = Mathf.Lerp(baseBackHip, baseBackAds, _lastAdsBlend01);
            float stanceDrop = Mathf.Lerp(0.24f, 0.22f, _lastAdsBlend01);

            Vector3 desShoulderR = rCam + new Vector3(0.16f, -stanceDrop, -stanceBack);
            Vector3 desShoulderL = hasLeftGrip
                ? (lCam + new Vector3(_activeGripType == WeaponGripType.TwoHandMeleePaired ? -0.18f : -0.24f, -stanceDrop, -stanceBack))
                : (desShoulderR + new Vector3(-0.386f, 0.0f, 0.02f));

            // Keep both shoulder sleeve roots safely below the bottom camera frustum edge so open sleeve cuts NEVER appear on screen
            float maxShoulderZ = Mathf.Lerp(0.18f, 0.24f, _lastAdsBlend01);
            float avgShoulderY = Mathf.Min(-0.32f, 0.5f * (desShoulderR.y + desShoulderL.y));
            desShoulderR.y = avgShoulderY;
            desShoulderL.y = avgShoulderY;
            desShoulderR.z = Mathf.Min(desShoulderR.z, maxShoulderZ);
            desShoulderL.z = Mathf.Min(desShoulderL.z, maxShoulderZ + 0.02f);

            Vector3 torsoMid = 0.5f * (desShoulderR + desShoulderL);
            float dx = Mathf.Max(0.18f, desShoulderR.x - desShoulderL.x);
            float dz = desShoulderL.z - desShoulderR.z;
            float bladedYawDeg = Mathf.Clamp(Mathf.Atan2(dz, dx) * Mathf.Rad2Deg, -36f, 36f);

            _armsInstance.transform.localPosition = torsoMid;
            _armsInstance.transform.localRotation = Quaternion.Euler(0f, bladedYawDeg, 0f);

            // Safety reach guard: if either shoulder is still near max reach (e.g. long SKS/AWP/Shotgun forend),
            // nudge torso root forward in camSpace while keeping Y strictly below the camera's bottom frustum plane
            // (at 68 deg VFOV, tan(34)=0.675, so y <= -(z * 0.78 + 0.14) keeps shoulder cuffs 100% off-screen!).
            EnsureWithinReach(camSpace, _rightArm, rWristWorld, hasLeftGrip ? _leftArm : default, hasLeftGrip ? lWristWorld : Vector3.zero, hasLeftGrip, 0.34f);

            // 3. Analytical 2-Bone IK for Right & Left arms with natural below-outward elbow poles + data overrides
            Vector3 rPoleOffset = _activeVisualEntry != null ? _activeVisualEntry.FpRightElbowPoleOffset : Vector3.zero;
            Vector3 lPoleOffset = _activeVisualEntry != null ? _activeVisualEntry.FpLeftElbowPoleOffset : Vector3.zero;
            Vector3 rightPoleWorld = camSpace.TransformPoint(rCam + new Vector3(0.28f, -0.36f, -0.18f) + rPoleOffset);
            SolveTwoBoneArm(ref _rightArm, rWristWorld, rFwd, rPalm, rightPoleWorld);

            if (hasLeftGrip)
            {
                Vector3 leftPoleBase = _isUsingVerticalGrip
                    ? new Vector3(-0.34f, -0.38f, -0.18f)
                    : new Vector3(-0.36f, -0.34f, -0.16f);
                Vector3 leftPoleWorld = camSpace.TransformPoint(lCam + leftPoleBase + lPoleOffset);
                SolveTwoBoneArm(ref _leftArm, lWristWorld, lFwd, lPalm, leftPoleWorld);
            }
            else
            {
                Vector3 leftPoleWorld = camSpace.TransformPoint(new Vector3(-0.48f, -0.72f, -0.18f) + lPoleOffset);
                SolveTwoBoneArm(ref _leftArm, lWristWorld, lFwd, lPalm, leftPoleWorld);
            }
        }

        private void EnsureWithinReach(
            Transform camSpace,
            ArmRigBones rightArm,
            Vector3 rTargetWorld,
            ArmRigBones leftArm,
            Vector3 lTargetWorld,
            bool checkLeft,
            float maxLocalZ)
        {
            float rLimit = (rightArm.UpperLength + rightArm.ForeLength) * 0.92f;
            Vector3 rDelta = rTargetWorld - rightArm.UpperArm.position;
            float rExcess = rDelta.magnitude - rLimit;

            Vector3 nudgeWorld = Vector3.zero;
            if (rExcess > 0f && rDelta.sqrMagnitude > 1e-6f)
            {
                nudgeWorld += rDelta.normalized * (rExcess + 0.015f);
            }

            if (checkLeft && leftArm.IsValid)
            {
                float lLimit = (leftArm.UpperLength + leftArm.ForeLength) * 0.92f;
                Vector3 lDelta = lTargetWorld - (leftArm.UpperArm.position + nudgeWorld);
                float lExcess = lDelta.magnitude - lLimit;
                if (lExcess > 0f && lDelta.sqrMagnitude > 1e-6f)
                {
                    nudgeWorld += lDelta.normalized * (lExcess + 0.015f);
                }
            }

            if (nudgeWorld.sqrMagnitude > 1e-7f)
            {
                Vector3 nudgeLocal = camSpace.InverseTransformVector(nudgeWorld);
                Vector3 localPos = _armsInstance.transform.localPosition + nudgeLocal;
                localPos.z = Mathf.Min(localPos.z, maxLocalZ);
                float maxSafeY = Mathf.Min(-0.32f, -(Mathf.Max(0f, localPos.z) * 0.78f + 0.14f));
                localPos.y = Mathf.Min(localPos.y, maxSafeY);
                _armsInstance.transform.localPosition = localPos;
            }
        }

        private static void ComputeDesiredHandFrame(
            Transform anchor,
            WeaponGripType gripType,
            bool isRight,
            bool isVerticalGrip,
            float palmLength,
            Vector3 palmLocalOffset,
            Vector3 eulerLocalOffset,
            out Vector3 wristWorldPos,
            out Vector3 desiredFingerFwdWorld,
            out Vector3 desiredPalmWorld,
            out float palmDepthOffset)
        {
            Vector3 wFwd = anchor.forward;
            Vector3 wRight = anchor.right;
            Vector3 wUp = anchor.up;

            // Exact wrist->palm center distance derived from the real rig's wrist-to-knuckle length
            float palmFwdOffset = Mathf.Clamp(palmLength * 0.62f, 0.052f, 0.078f);
            palmDepthOffset = 0.002f;

            if (isRight)
            {
                switch (gripType)
                {
                    case WeaponGripType.OneHandMelee:
                        // Straight wrist line, palm flush on right surface (+wRight) of handle, fingers wrap around front
                        desiredFingerFwdWorld = (wFwd * 0.98f - wUp * 0.14f).normalized;
                        desiredPalmWorld = (-wRight).normalized;
                        palmDepthOffset = 0.013f;
                        break;
                    case WeaponGripType.TwoHandMelee:
                        // Heavy axe/sledge upper grip, palm flush on right surface of shaft
                        desiredFingerFwdWorld = (wFwd * 0.96f - wUp * 0.16f).normalized;
                        desiredPalmWorld = (-wRight).normalized;
                        palmDepthOffset = 0.014f;
                        break;
                    case WeaponGripType.TwoHandMeleePaired:
                        // Tight stacked upper bat grip above left hand, palm flush on right side of taped handle
                        desiredFingerFwdWorld = (wFwd * 0.96f - wUp * 0.12f).normalized;
                        desiredPalmWorld = (-wRight * 0.98f + wUp * 0.18f).normalized;
                        palmDepthOffset = 0.014f;
                        break;
                    case WeaponGripType.OneHandPistol:
                        // High in beavertail, palm flush on RIGHT grip panel (+wRight * 0.015) so trigger finger aligns on centerline!
                        desiredFingerFwdWorld = (wFwd * 0.96f - wUp * 0.24f).normalized;
                        desiredPalmWorld = (-wRight).normalized;
                        palmDepthOffset = 0.015f;
                        break;
                    case WeaponGripType.TwoHandShotgun:
                        // Angled semi-pistol stock neck, palm flush on right-upper flank of stock wrist
                        desiredFingerFwdWorld = (wFwd * 0.97f - wUp * 0.18f).normalized;
                        desiredPalmWorld = (-wRight * 0.96f - wUp * 0.22f).normalized;
                        palmDepthOffset = 0.016f;
                        break;
                    case WeaponGripType.TwoHandSksWood:
                        // Flatter classic walnut semi-pistol stock neck, palm flush on right-upper flank
                        desiredFingerFwdWorld = (wFwd * 0.98f - wUp * 0.16f).normalized;
                        desiredPalmWorld = (-wRight * 0.95f - wUp * 0.26f).normalized;
                        palmDepthOffset = 0.016f;
                        break;
                    case WeaponGripType.TwoHandSniperThumbhole:
                        // Seated cleanly against right flank of thumbhole grip pillar (zero bridge clipping)
                        desiredFingerFwdWorld = (wFwd * 0.95f - wUp * 0.28f).normalized;
                        desiredPalmWorld = (-wRight).normalized;
                        palmDepthOffset = 0.017f;
                        break;
                    case WeaponGripType.TwoHandRifle:
                    default:
                        // Right palm flush on RIGHT panel of pistol grip (+wRight * 0.015), fingers wrap cleanly around front
                        desiredFingerFwdWorld = (wFwd * 0.95f - wUp * 0.28f).normalized;
                        desiredPalmWorld = (-wRight).normalized;
                        palmDepthOffset = 0.015f;
                        break;
                }
            }
            else if (isVerticalGrip)
            {
                // Left palm flush against left surface (-wRight) of vertical grip cylinder, fingers wrapped around front
                desiredFingerFwdWorld = (wFwd * 0.94f + wRight * 0.28f - wUp * 0.08f).normalized;
                desiredPalmWorld = (wRight * 0.96f + wUp * 0.18f).normalized;
                palmDepthOffset = 0.014f;
            }
            else
            {
                switch (gripType)
                {
                    case WeaponGripType.TwoHandMelee:
                        // Lower shaft fist on axe/sledgehammer, palm flush on left surface of shaft
                        desiredFingerFwdWorld = (wFwd * 0.96f + wUp * 0.18f).normalized;
                        desiredPalmWorld = wRight.normalized;
                        palmDepthOffset = 0.014f;
                        break;
                    case WeaponGripType.TwoHandMeleePaired:
                        // Paired lower hand directly above bat knob
                        desiredFingerFwdWorld = (wFwd * 0.96f + wUp * 0.14f).normalized;
                        desiredPalmWorld = (wRight * 0.98f - wUp * 0.18f).normalized;
                        palmDepthOffset = 0.014f;
                        break;
                    case WeaponGripType.OneHandPistol:
                        // Modern two-hand thumbs-forward support cup flush on LEFT panel of pistol grip (-wRight)
                        desiredFingerFwdWorld = (wFwd * 0.84f + wRight * 0.44f - wUp * 0.30f).normalized;
                        desiredPalmWorld = (wRight * 0.88f - wFwd * 0.44f + wUp * 0.16f).normalized;
                        palmDepthOffset = 0.017f;
                        break;
                    case WeaponGripType.TwoHandShotgun:
                        // Ribbed pump forend wrapped firmly from bottom-left
                        desiredFingerFwdWorld = (wFwd * 0.74f + wRight * 0.60f + wUp * 0.28f).normalized;
                        desiredPalmWorld = (wUp * 0.78f + wRight * 0.62f).normalized;
                        palmDepthOffset = 0.014f;
                        break;
                    case WeaponGripType.TwoHandSksWood:
                        // Solid cradle beneath smooth walnut forend
                        desiredFingerFwdWorld = (wFwd * 0.72f + wRight * 0.62f + wUp * 0.30f).normalized;
                        desiredPalmWorld = (wUp * 0.82f + wRight * 0.58f).normalized;
                        palmDepthOffset = 0.014f;
                        break;
                    case WeaponGripType.TwoHandSniperThumbhole:
                        // Steady palm support under wide flat polymer chassis forend
                        desiredFingerFwdWorld = (wFwd * 0.70f + wRight * 0.64f + wUp * 0.28f).normalized;
                        desiredPalmWorld = (wUp * 0.85f + wRight * 0.52f).normalized;
                        palmDepthOffset = 0.014f;
                        break;
                    case WeaponGripType.TwoHandRifle:
                    default:
                        // Tactical rifle/SMG rail grip from below-left
                        desiredFingerFwdWorld = (wFwd * 0.76f + wRight * 0.58f + wUp * 0.26f).normalized;
                        desiredPalmWorld = (wUp * 0.74f + wRight * 0.67f).normalized;
                        palmDepthOffset = 0.014f;
                        break;
                }
            }

            if (eulerLocalOffset.sqrMagnitude > 1e-6f)
            {
                Quaternion rotOffset = anchor.rotation * Quaternion.Euler(eulerLocalOffset) * Quaternion.Inverse(anchor.rotation);
                desiredFingerFwdWorld = (rotOffset * desiredFingerFwdWorld).normalized;
                desiredPalmWorld = (rotOffset * desiredPalmWorld).normalized;
            }

            Vector3 targetAnchorWorld = anchor.position;
            if (palmLocalOffset.sqrMagnitude > 1e-8f)
            {
                targetAnchorWorld += (wRight * palmLocalOffset.x) + (wUp * palmLocalOffset.y) + (wFwd * palmLocalOffset.z);
            }

            // Place wrist so the ACTUAL PALM CENTER seats dead-on targetAnchorWorld (zero floating!)
            wristWorldPos = targetAnchorWorld
                - (desiredFingerFwdWorld * palmFwdOffset)
                - (desiredPalmWorld * palmDepthOffset);
        }

        private Vector3 ComputePalmWorldPosition(ArmRigBones arm, float palmDepthOffset)
        {
            if (!arm.IsValid || arm.Hand == null)
            {
                return transform.position;
            }

            float palmFwdOffset = Mathf.Clamp(arm.PalmLength * 0.62f, 0.052f, 0.078f);
            Vector3 fwd = arm.Hand.TransformDirection(arm.HandForwardLocal).normalized;
            Vector3 palm = arm.Hand.TransformDirection(arm.HandPalmLocal).normalized;
            return arm.Hand.position + (fwd * palmFwdOffset) + (palm * palmDepthOffset);
        }

        /// <summary>
        /// Zero-GC analytical law-of-cosines 2-Bone IK solver for UpperArm -> ForeArm -> Hand.
        /// </summary>
        private static void SolveTwoBoneArm(
            ref ArmRigBones arm,
            Vector3 targetPosWorld,
            Vector3 desiredFingerFwdWorld,
            Vector3 desiredPalmWorld,
            Vector3 polePosWorld)
        {
            if (!arm.IsValid) return;

            Vector3 a = arm.UpperArm.position;
            float l1 = Mathf.Max(0.05f, arm.UpperLength);
            float l2 = Mathf.Max(0.05f, arm.ForeLength);

            Vector3 toTarget = targetPosWorld - a;
            float maxReach = (l1 + l2) * 0.992f;
            float minReach = Mathf.Abs(l1 - l2) + 0.015f;
            float dist = Mathf.Clamp(toTarget.magnitude, minReach, maxReach);
            Vector3 targetDir = toTarget.sqrMagnitude > 1e-6f ? (toTarget / toTarget.magnitude) : Vector3.forward;

            // Compute bend plane normal from shoulder->target and shoulder->pole
            Vector3 toPole = polePosWorld - a;
            Vector3 bendDir = toPole - targetDir * Vector3.Dot(toPole, targetDir);
            if (bendDir.sqrMagnitude < 1e-6f)
            {
                bendDir = Vector3.down;
            }
            else
            {
                bendDir.Normalize();
            }

            // Law of cosines for elbow position B
            float cosAngleA = Mathf.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist), -1f, 1f);
            float sinAngleA = Mathf.Sqrt(Mathf.Max(0f, 1f - cosAngleA * cosAngleA));
            Vector3 elbowPos = a + (targetDir * (cosAngleA * l1)) + (bendDir * (sinAngleA * l1));
            Vector3 handPos = a + targetDir * dist;

            // Rotate UpperArm so its bone-along axis points a -> elbowPos
            AimBoneAlong(arm.UpperArm, arm.UpperAxisLocal, (elbowPos - a).normalized, bendDir);

            // Rotate ForeArm so its bone-along axis points elbowPos -> handPos
            AimBoneAlong(arm.ForeArm, arm.ForeAxisLocal, (handPos - elbowPos).normalized, bendDir);

            // Align Hand wrist using exact anatomical (fingerFwd, palmNormal) orthonormal basis
            Vector3 curFwd = arm.Hand.TransformDirection(arm.HandForwardLocal).normalized;
            Vector3 curPalm = arm.Hand.TransformDirection(arm.HandPalmLocal).normalized;
            Vector3 orthoCurPalm = (curPalm - curFwd * Vector3.Dot(curPalm, curFwd)).normalized;
            Vector3 orthoDesPalm = (desiredPalmWorld - desiredFingerFwdWorld * Vector3.Dot(desiredPalmWorld, desiredFingerFwdWorld)).normalized;
            if (curFwd.sqrMagnitude > 1e-5f && orthoCurPalm.sqrMagnitude > 1e-5f &&
                desiredFingerFwdWorld.sqrMagnitude > 1e-5f && orthoDesPalm.sqrMagnitude > 1e-5f)
            {
                Quaternion curBasis = Quaternion.LookRotation(curFwd, orthoCurPalm);
                Quaternion targetBasis = Quaternion.LookRotation(desiredFingerFwdWorld.normalized, orthoDesPalm);
                arm.Hand.rotation = targetBasis * Quaternion.Inverse(curBasis) * arm.Hand.rotation;
            }
        }

        private static void AimBoneAlong(Transform bone, Vector3 localBoneAxis, Vector3 desiredWorldDir, Vector3 hintWorldUp)
        {
            if (desiredWorldDir.sqrMagnitude < 1e-6f) return;
            Vector3 currentWorldDir = bone.TransformDirection(localBoneAxis).normalized;
            Quaternion delta = Quaternion.FromToRotation(currentWorldDir, desiredWorldDir);
            bone.rotation = delta * bone.rotation;

            // Gentle roll stabilization toward bend hint without flipping
            Vector3 sideHint = Vector3.Cross(desiredWorldDir, hintWorldUp);
            if (sideHint.sqrMagnitude > 1e-5f)
            {
                Vector3 curRight = bone.right;
                Vector3 projCur = curRight - desiredWorldDir * Vector3.Dot(curRight, desiredWorldDir);
                if (projCur.sqrMagnitude > 1e-5f)
                {
                    float rollAngle = Vector3.SignedAngle(projCur.normalized, sideHint.normalized, desiredWorldDir);
                    bone.rotation = Quaternion.AngleAxis(rollAngle * 0.30f, desiredWorldDir) * bone.rotation;
                }
            }
        }

        private static void ApplyFingerPoses(
            ArmRigBones arm,
            WeaponGripType grip,
            bool isRight,
            bool isVerticalGrip,
            WeaponVisualEntry visualEntry)
        {
            if (!arm.IsValid) return;

            float thumbCurl;
            float indexCurl;
            float middleCurl;
            float ringCurl;
            float pinkyCurl;
            float thumbAdduct;

            if (!isRight && isVerticalGrip)
            {
                // Left hand wrapped firmly around vertical grip cylinder, thumb braced forward/high (ref_pose_rifle_smg_vertgrip.jpg)
                thumbCurl = 18f;
                indexCurl = 76f;
                middleCurl = 82f;
                ringCurl = 84f;
                pinkyCurl = 86f;
                thumbAdduct = 14f;
            }
            else
            {
                switch (grip)
                {
                    case WeaponGripType.TwoHandRifle:
                        thumbCurl = isRight ? 24f : 18f;
                        indexCurl = isRight ? 58f : 62f;
                        middleCurl = isRight ? 78f : 68f;
                        ringCurl = isRight ? 82f : 70f;
                        pinkyCurl = isRight ? 84f : 72f;
                        thumbAdduct = isRight ? 16f : 12f;
                        break;
                    case WeaponGripType.TwoHandShotgun:
                        // Right thumb curves smoothly over stock wrist comb; left wraps ribbed pump forend (ref_pose_shotgun_pump.jpg)
                        thumbCurl = isRight ? 26f : 18f;
                        indexCurl = isRight ? 58f : 68f;
                        middleCurl = isRight ? 78f : 74f;
                        ringCurl = isRight ? 80f : 76f;
                        pinkyCurl = isRight ? 82f : 78f;
                        thumbAdduct = isRight ? 18f : 12f;
                        break;
                    case WeaponGripType.TwoHandSksWood:
                        // Classic walnut semi-pistol wrist & smooth wooden forend (ref_pose_dmr_sks_sniper_awp.jpg left)
                        thumbCurl = isRight ? 28f : 18f;
                        indexCurl = isRight ? 58f : 64f;
                        middleCurl = isRight ? 78f : 70f;
                        ringCurl = isRight ? 80f : 72f;
                        pinkyCurl = isRight ? 82f : 74f;
                        thumbAdduct = isRight ? 20f : 12f;
                        break;
                    case WeaponGripType.TwoHandSniperThumbhole:
                        // Right thumb tucked cleanly inside thumbhole cutout; left steadies wide chassis forend (ref_pose_dmr_sks_sniper_awp.jpg right)
                        thumbCurl = isRight ? 30f : 16f;
                        indexCurl = isRight ? 56f : 60f;
                        middleCurl = isRight ? 80f : 66f;
                        ringCurl = isRight ? 82f : 68f;
                        pinkyCurl = isRight ? 84f : 70f;
                        thumbAdduct = isRight ? 22f : 12f;
                        break;
                    case WeaponGripType.OneHandPistol:
                        // Modern two-hand thumbs-forward pistol grip (ref_pose_pistol_9mm.jpg)
                        thumbCurl = isRight ? 14f : 12f;
                        indexCurl = isRight ? 54f : 66f;
                        middleCurl = isRight ? 80f : 70f;
                        ringCurl = isRight ? 82f : 72f;
                        pinkyCurl = isRight ? 84f : 74f;
                        thumbAdduct = isRight ? 16f : 18f;
                        break;
                    case WeaponGripType.TwoHandMelee:
                    case WeaponGripType.TwoHandMeleePaired:
                    case WeaponGripType.OneHandMelee:
                    default:
                        // Full tight melee fist, thumb folded firmly OVER index/middle knuckles (never backward spur!)
                        thumbCurl = 32f;
                        indexCurl = 84f;
                        middleCurl = 88f;
                        ringCurl = 90f;
                        pinkyCurl = 90f;
                        thumbAdduct = 22f;
                        break;
                }
            }

            if (visualEntry != null)
            {
                float[] curlOverrides = isRight ? visualEntry.FpRightFingerCurls : visualEntry.FpLeftFingerCurls;
                if (curlOverrides != null && curlOverrides.Length >= 5)
                {
                    thumbCurl = curlOverrides[0];
                    indexCurl = curlOverrides[1];
                    middleCurl = curlOverrides[2];
                    ringCurl = curlOverrides[3];
                    pinkyCurl = curlOverrides[4];
                }

                thumbAdduct += isRight ? visualEntry.FpRightThumbAdduction : visualEntry.FpLeftThumbAdduction;
            }

            // Realistic human finger joint ratios (especially thumb: gentle CMC + curved IP, zero >150 deg fold-back!)
            SetFingerCurl(arm.Thumb, thumbCurl * 0.72f, thumbCurl * 1.15f, thumbCurl * 0.85f, thumbAdduct);
            bool isFirearmTriggerFinger = isRight &&
                (grip == WeaponGripType.TwoHandRifle || grip == WeaponGripType.TwoHandShotgun ||
                 grip == WeaponGripType.TwoHandSksWood || grip == WeaponGripType.TwoHandSniperThumbhole ||
                 grip == WeaponGripType.OneHandPistol);
            if (isFirearmTriggerFinger)
            {
                // Natural trigger-hook bend: MCP moderately flexed so finger clears receiver, PIP/DIP hooked onto trigger!
                SetFingerCurl(arm.Index, indexCurl * 0.56f, indexCurl * 1.12f, indexCurl * 0.78f, 0f);
            }
            else
            {
                SetFingerCurl(arm.Index, indexCurl * 0.82f, indexCurl * 0.90f, indexCurl * 0.62f, 0f);
            }
            SetFingerCurl(arm.Middle, middleCurl * 0.88f, middleCurl * 0.95f, middleCurl * 0.72f, 0f);
            SetFingerCurl(arm.Ring, ringCurl * 0.90f, ringCurl * 0.96f, ringCurl * 0.74f, 0f);
            SetFingerCurl(arm.Pinky, pinkyCurl * 0.92f, pinkyCurl * 0.96f, pinkyCurl * 0.76f, 0f);
        }

        private static void SetFingerCurl(FingerChain chain, float deg1, float deg2, float deg3, float adductionDeg)
        {
            if (chain.Phalanx1 != null)
            {
                Quaternion curl1 = Quaternion.AngleAxis(deg1, chain.CurlAxisLocal1);
                if (chain.HasAdductAxis && Mathf.Abs(adductionDeg) > 0.001f)
                {
                    Quaternion adduct1 = Quaternion.AngleAxis(adductionDeg, chain.AdductAxisLocal1);
                    chain.Phalanx1.localRotation = chain.Bind1 * adduct1 * curl1;
                }
                else
                {
                    chain.Phalanx1.localRotation = chain.Bind1 * curl1;
                }
            }
            if (chain.Phalanx2 != null)
            {
                chain.Phalanx2.localRotation = chain.Bind2 * Quaternion.AngleAxis(deg2, chain.CurlAxisLocal2);
            }
            if (chain.Phalanx3 != null)
            {
                chain.Phalanx3.localRotation = chain.Bind3 * Quaternion.AngleAxis(deg3, chain.CurlAxisLocal3);
            }
        }

        private static void ResolveArmBones(Transform root, bool isRight, out ArmRigBones arm)
        {
            arm = default;
            string side = isRight ? "Right" : "Left";
            arm.Shoulder = FindDescendant(root, $"mixamorig:{side}Shoulder");
            arm.UpperArm = FindDescendant(root, $"mixamorig:{side}Arm");
            arm.ForeArm = FindDescendant(root, $"mixamorig:{side}ForeArm");
            arm.Hand = FindDescendant(root, $"mixamorig:{side}Hand");

            if (arm.UpperArm == null || arm.ForeArm == null || arm.Hand == null)
            {
                arm.IsValid = false;
                return;
            }

            Vector3 upperDelta = arm.ForeArm.position - arm.UpperArm.position;
            arm.UpperLength = Mathf.Max(0.15f, upperDelta.magnitude);
            arm.UpperAxisLocal = arm.UpperArm.InverseTransformDirection(upperDelta.normalized).normalized;

            Vector3 foreDelta = arm.Hand.position - arm.ForeArm.position;
            arm.ForeLength = Mathf.Max(0.15f, foreDelta.magnitude);
            arm.ForeAxisLocal = arm.ForeArm.InverseTransformDirection(foreDelta.normalized).normalized;

            Transform mid1 = FindDescendant(root, $"mixamorig:{side}HandMiddle1");
            Transform index1 = FindDescendant(root, $"mixamorig:{side}HandIndex1");
            Transform pinky1 = FindDescendant(root, $"mixamorig:{side}HandPinky1");
            Transform thumb1 = FindDescendant(root, $"mixamorig:{side}HandThumb1");

            arm.PalmLength = mid1 != null
                ? Mathf.Clamp(Vector3.Distance(arm.Hand.position, mid1.position), 0.06f, 0.13f)
                : 0.095f;

            // Exact anatomical hand basis from bind pose: fingerDir (wrist->middle knuckle) & pure orthogonal radialSide (pinky->index)
            Vector3 fingerDirWorld = mid1 != null
                ? (mid1.position - arm.Hand.position).normalized
                : (arm.Hand.position - arm.ForeArm.position).normalized;
            Vector3 rawRadial = (index1 != null && pinky1 != null)
                ? (index1.position - pinky1.position)
                : ((thumb1 != null && mid1 != null) ? (thumb1.position - arm.Hand.position) : (isRight ? -Vector3.right : Vector3.right));
            Vector3 thumbSideWorld = rawRadial - fingerDirWorld * Vector3.Dot(rawRadial, fingerDirWorld);
            if (thumbSideWorld.sqrMagnitude < 1e-5f)
            {
                thumbSideWorld = isRight ? -Vector3.right : Vector3.right;
            }
            else
            {
                thumbSideWorld.Normalize();
            }

            Vector3 palmNormalWorld = isRight
                ? Vector3.Cross(fingerDirWorld, thumbSideWorld)
                : Vector3.Cross(thumbSideWorld, fingerDirWorld);
            if (palmNormalWorld.sqrMagnitude < 1e-5f)
            {
                palmNormalWorld = Vector3.down;
            }
            else
            {
                palmNormalWorld.Normalize();
            }

            arm.HandForwardLocal = arm.Hand.InverseTransformDirection(fingerDirWorld).normalized;
            arm.HandPalmLocal = arm.Hand.InverseTransformDirection(palmNormalWorld).normalized;

            arm.Thumb = ResolveThumb(root, side, fingerDirWorld, palmNormalWorld, thumbSideWorld);
            arm.Index = ResolveFinger(root, side, "Index", palmNormalWorld);
            arm.Middle = ResolveFinger(root, side, "Middle", palmNormalWorld);
            arm.Ring = ResolveFinger(root, side, "Ring", palmNormalWorld);
            arm.Pinky = ResolveFinger(root, side, "Pinky", palmNormalWorld);

            arm.IsValid = true;
        }

        private static FingerChain ResolveThumb(
            Transform root,
            string side,
            Vector3 fingerDirWorld,
            Vector3 palmNormalWorld,
            Vector3 thumbSideWorld)
        {
            // Pure orthogonal radialSide = thumbSideWorld (points pinky -> index/thumb).
            // Thumb flexes smoothly across the palm/index side (toward -thumbSideWorld + palmNormalWorld + slight fingerDir)
            // and adducts cleanly forward-inward without EVER folding backward toward the wrist!
            Vector3 inwardTarget = (fingerDirWorld * 0.30f + palmNormalWorld * 0.65f - thumbSideWorld * 0.70f).normalized;
            FingerChain chain = ResolveFinger(root, side, "Thumb", inwardTarget);
            if (chain.Phalanx1 != null)
            {
                Vector3 boneDir1 = chain.Phalanx2 != null
                    ? (chain.Phalanx2.position - chain.Phalanx1.position).normalized
                    : chain.Phalanx1.up;
                Vector3 adductTarget = (fingerDirWorld * 0.70f - thumbSideWorld * 0.70f).normalized;
                Vector3 adductWorld = Vector3.Cross(boneDir1, adductTarget);
                if (adductWorld.sqrMagnitude > 1e-5f)
                {
                    chain.AdductAxisLocal1 = chain.Phalanx1.InverseTransformDirection(adductWorld.normalized).normalized;
                    chain.HasAdductAxis = true;
                }
            }

            return chain;
        }

        private static FingerChain ResolveFinger(Transform root, string side, string fingerName, Vector3 palmNormalWorld)
        {
            var chain = new FingerChain
            {
                Phalanx1 = FindDescendant(root, $"mixamorig:{side}Hand{fingerName}1"),
                Phalanx2 = FindDescendant(root, $"mixamorig:{side}Hand{fingerName}2"),
                Phalanx3 = FindDescendant(root, $"mixamorig:{side}Hand{fingerName}3"),
                CurlAxisLocal1 = Vector3.right,
                CurlAxisLocal2 = Vector3.right,
                CurlAxisLocal3 = Vector3.right,
            };

            if (chain.Phalanx1 != null)
            {
                chain.Bind1 = chain.Phalanx1.localRotation;
                Vector3 boneDir1 = chain.Phalanx2 != null
                    ? (chain.Phalanx2.position - chain.Phalanx1.position).normalized
                    : chain.Phalanx1.up;
                Vector3 curlWorld1 = Vector3.Cross(boneDir1, palmNormalWorld);
                if (curlWorld1.sqrMagnitude > 1e-5f)
                {
                    chain.CurlAxisLocal1 = chain.Phalanx1.InverseTransformDirection(curlWorld1.normalized).normalized;
                }
            }

            if (chain.Phalanx2 != null)
            {
                chain.Bind2 = chain.Phalanx2.localRotation;
                Vector3 boneDir2 = chain.Phalanx3 != null
                    ? (chain.Phalanx3.position - chain.Phalanx2.position).normalized
                    : (chain.Phalanx1 != null ? (chain.Phalanx2.position - chain.Phalanx1.position).normalized : chain.Phalanx2.up);
                Vector3 curlWorld2 = Vector3.Cross(boneDir2, palmNormalWorld);
                if (curlWorld2.sqrMagnitude > 1e-5f)
                {
                    chain.CurlAxisLocal2 = chain.Phalanx2.InverseTransformDirection(curlWorld2.normalized).normalized;
                }
            }

            if (chain.Phalanx3 != null)
            {
                chain.Bind3 = chain.Phalanx3.localRotation;
                Vector3 boneDir3 = chain.Phalanx2 != null
                    ? (chain.Phalanx3.position - chain.Phalanx2.position).normalized
                    : chain.Phalanx3.up;
                Vector3 curlWorld3 = Vector3.Cross(boneDir3, palmNormalWorld);
                if (curlWorld3.sqrMagnitude > 1e-5f)
                {
                    chain.CurlAxisLocal3 = chain.Phalanx3.InverseTransformDirection(curlWorld3.normalized).normalized;
                }
            }

            return chain;
        }

        private static void ConfigureRenderers(GameObject root)
        {
            foreach (Collider c in root.GetComponentsInChildren<Collider>(true))
            {
                if (Application.isPlaying) Destroy(c);
                else DestroyImmediate(c);
            }

            foreach (Light l in root.GetComponentsInChildren<Light>(true))
            {
                if (Application.isPlaying) Destroy(l);
                else DestroyImmediate(l);
            }

            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.renderingLayerMask = ZseRenderingLayers.FirstPersonViewmodelMask;
                if (r is SkinnedMeshRenderer smr)
                {
                    smr.updateWhenOffscreen = true;
                    smr.forceMatrixRecalculationPerRender = true;
                }
            }
        }

        private static Transform FindDescendant(Transform root, string targetName)
        {
            if (root == null || string.IsNullOrEmpty(targetName)) return null;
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

        private static Transform FindActiveDescendant(Transform root, string targetName)
        {
            if (root == null || string.IsNullOrEmpty(targetName)) return null;
            Transform[] all = root.GetComponentsInChildren<Transform>(includeInactive: false);
            for (int i = 0; i < all.Length; i++)
            {
                if (string.Equals(all[i].name, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return all[i];
                }
            }
            return null;
        }
    }
}
