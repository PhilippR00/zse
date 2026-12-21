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
            public Vector3 ForePalmLocal;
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
        private float _lastRightPalmDepthOffset = 0.036f;
        private float _lastLeftPalmDepthOffset = 0.037f;
        private float _lastRightPalmFwdOffset = 0.068f;
        private float _lastLeftPalmFwdOffset = 0.066f;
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
        public Vector3 RightShoulderBoneWorldPosition => _rightArm.UpperArm != null ? _rightArm.UpperArm.position : transform.position;
        public Vector3 LeftShoulderBoneWorldPosition => _leftArm.UpperArm != null ? _leftArm.UpperArm.position : transform.position;
        public Vector3 RightPalmWorldPosition => ComputePalmWorldPosition(_rightArm, _lastRightPalmFwdOffset, _lastRightPalmDepthOffset);
        public Vector3 LeftPalmWorldPosition => ComputePalmWorldPosition(_leftArm, _lastLeftPalmFwdOffset, _lastLeftPalmDepthOffset);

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
                rPalmOffset, rEulerOffset, out Vector3 rWristWorld, out Vector3 rFwd, out Vector3 rPalm, out _lastRightPalmFwdOffset, out _lastRightPalmDepthOffset);

            bool hasLeftGrip = _anchorGripL != null;
            Vector3 lWristWorld;
            Vector3 lFwd;
            Vector3 lPalm;
            if (hasLeftGrip)
            {
                Vector3 lPalmOffset = _activeVisualEntry != null ? _activeVisualEntry.FpLeftPalmOffset : Vector3.zero;
                Vector3 lEulerOffset = _activeVisualEntry != null ? _activeVisualEntry.FpLeftHandEulerOffset : Vector3.zero;
                ComputeDesiredHandFrame(_anchorGripL, _activeGripType, isRight: false, _isUsingVerticalGrip, _leftArm.PalmLength,
                    lPalmOffset, lEulerOffset, out lWristWorld, out lFwd, out lPalm, out _lastLeftPalmFwdOffset, out _lastLeftPalmDepthOffset);
            }
            else
            {
                lWristWorld = camSpace.TransformPoint(new Vector3(-0.36f, -0.70f, -0.06f));
                lFwd = camSpace.forward;
                lPalm = camSpace.right;
                _lastLeftPalmFwdOffset = 0.066f;
                _lastLeftPalmDepthOffset = 0.036f;
            }

            // 2. Anatomical off-screen shooter-stance shoulder positioning (Issue #57):
            //    FP_Viktor_Arms.fbx provides 0.580m UpperArm + 0.265m ForeArm (0.845m reach) and
            //    0.280m watertight capped shoulder extensions so BOTH shoulders stay strictly behind
            //    and below the camera frustum across ALL 14 weapons, ALL mods (incl. VerticalGrip),
            //    Hip & ADS, 60-110 deg VFOV, and 16:9 / Ultrawide aspect ratios.
            Vector3 rCam = camSpace.InverseTransformPoint(rWristWorld);
            Vector3 lCam = camSpace.InverseTransformPoint(lWristWorld);

            float safeFovDeg = ResolveSafeVerticalFov(camSpace);
            float tanHalfV = Mathf.Tan(safeFovDeg * 0.5f * Mathf.Deg2Rad);

            bool isLongRifle = _activeGripType == WeaponGripType.TwoHandSksWood ||
                               _activeGripType == WeaponGripType.TwoHandSniperThumbhole ||
                               _activeGripType == WeaponGripType.TwoHandShotgun;
            float stanceBack = Mathf.Lerp(isLongRifle ? 0.42f : 0.44f, 0.46f, _lastAdsBlend01);

            float desShoulderRX = Mathf.Clamp(rCam.x + 0.12f, 0.20f, 0.32f);
            float desShoulderLX = hasLeftGrip
                ? Mathf.Clamp(lCam.x - 0.36f, -0.32f, -0.18f)
                : -0.24f;

            // Keep both shoulders strictly at/behind the camera lens plane (never dragged forward into frustum!).
            // During close ADS, push right shoulder slightly further back so dist >= minReach without elbow snap.
            float minReachBackR = rCam.z - 0.22f;
            float desShoulderRZ = Mathf.Min(Mathf.Min(rCam.z - stanceBack, 0.00f), minReachBackR);
            float desShoulderLZ = hasLeftGrip
                ? Mathf.Min(lCam.z - stanceBack, 0.02f)
                : desShoulderRZ;

            float dx = Mathf.Max(0.28f, desShoulderRX - desShoulderLX);
            float dz = desShoulderLZ - desShoulderRZ;
            float bladedYawDeg = Mathf.Clamp(Mathf.Atan2(dz, dx) * Mathf.Rad2Deg, -12f, 12f);

            // Account for yaw pushing the left shoulder slightly forward in Z, then push Y strictly below bottom frustum plane
            float yawForwardMargin = 0.193f * Mathf.Sin(Mathf.Abs(bladedYawDeg) * Mathf.Deg2Rad);
            float maxFrontShoulderZ = Mathf.Max(0f, Mathf.Max(desShoulderRZ, desShoulderLZ) + yawForwardMargin + 0.10f);
            float maxSafeY = Mathf.Min(-0.34f, -(maxFrontShoulderZ * tanHalfV + 0.16f));
            float avgShoulderY = Mathf.Min(maxSafeY, Mathf.Min(rCam.y, lCam.y) - 0.14f);

            Vector3 desShoulderR = new Vector3(desShoulderRX, avgShoulderY, desShoulderRZ);
            Vector3 desShoulderL = new Vector3(desShoulderLX, avgShoulderY, desShoulderLZ);
            Vector3 torsoMid = 0.5f * (desShoulderR + desShoulderL);

            _armsInstance.transform.localPosition = torsoMid;
            _armsInstance.transform.localRotation = Quaternion.Euler(0f, bladedYawDeg, 0f);

            // Safety reach guard: strictly clamps torso Z <= 0.02f and Y strictly below the live VFOV bottom plane.
            EnsureWithinReach(camSpace, _rightArm, rWristWorld, hasLeftGrip ? _leftArm : default, hasLeftGrip ? lWristWorld : Vector3.zero, hasLeftGrip, 0.02f, tanHalfV, yawForwardMargin);

            // 3. Analytical 2-Bone IK for Right & Left arms with natural below-outward elbow poles + data overrides
            Vector3 rPoleOffset = _activeVisualEntry != null ? _activeVisualEntry.FpRightElbowPoleOffset : Vector3.zero;
            Vector3 lPoleOffset = _activeVisualEntry != null ? _activeVisualEntry.FpLeftElbowPoleOffset : Vector3.zero;
            Vector3 rightPoleWorld = camSpace.TransformPoint(rCam + new Vector3(0.26f, -0.44f, -0.20f) + rPoleOffset);
            SolveTwoBoneArm(ref _rightArm, rWristWorld, rFwd, rPalm, rightPoleWorld);

            if (hasLeftGrip)
            {
                Vector3 leftPoleBase = _isUsingVerticalGrip
                    ? new Vector3(-0.38f, -0.36f, -0.22f)
                    : new Vector3(-0.38f, -0.34f, -0.20f);
                Vector3 leftPoleWorld = camSpace.TransformPoint(lCam + leftPoleBase + lPoleOffset);
                SolveTwoBoneArm(ref _leftArm, lWristWorld, lFwd, lPalm, leftPoleWorld);
            }
            else
            {
                Vector3 leftPoleWorld = camSpace.TransformPoint(new Vector3(-0.48f, -0.72f, -0.18f) + lPoleOffset);
                SolveTwoBoneArm(ref _leftArm, lWristWorld, lFwd, lPalm, leftPoleWorld);
            }
        }

        private static float ResolveSafeVerticalFov(Transform camSpace)
        {
            float fov = 68f;
            if (camSpace != null && camSpace.TryGetComponent(out Camera localCam) && localCam.fieldOfView > 1f)
            {
                fov = localCam.fieldOfView;
            }
            else
            {
                Camera mainCam = Camera.main;
                if (mainCam != null && mainCam.fieldOfView > 1f)
                {
                    fov = mainCam.fieldOfView;
                }
            }

            return Mathf.Clamp(fov, 68f, 110f);
        }

        private void EnsureWithinReach(
            Transform camSpace,
            ArmRigBones rightArm,
            Vector3 rTargetWorld,
            ArmRigBones leftArm,
            Vector3 lTargetWorld,
            bool checkLeft,
            float maxLocalZ,
            float tanHalfV,
            float yawForwardMargin)
        {
            float rLimit = (rightArm.UpperLength + rightArm.ForeLength) * 0.96f;
            Vector3 rDelta = rTargetWorld - rightArm.UpperArm.position;
            float rExcess = rDelta.magnitude - rLimit;

            Vector3 nudgeWorld = Vector3.zero;
            if (rExcess > 0f && rDelta.sqrMagnitude > 1e-6f)
            {
                nudgeWorld += rDelta.normalized * (rExcess + 0.01f);
            }

            if (checkLeft && leftArm.IsValid)
            {
                float lLimit = (leftArm.UpperLength + leftArm.ForeLength) * 0.96f;
                Vector3 lDelta = lTargetWorld - (leftArm.UpperArm.position + nudgeWorld);
                float lExcess = lDelta.magnitude - lLimit;
                if (lExcess > 0f && lDelta.sqrMagnitude > 1e-6f)
                {
                    nudgeWorld += lDelta.normalized * (lExcess + 0.01f);
                }
            }

            if (nudgeWorld.sqrMagnitude > 1e-7f)
            {
                Vector3 nudgeLocal = camSpace.InverseTransformVector(nudgeWorld);
                Vector3 localPos = _armsInstance.transform.localPosition + nudgeLocal;
                localPos.z = Mathf.Min(localPos.z, maxLocalZ);
                float frontZ = Mathf.Max(0f, localPos.z + yawForwardMargin + 0.10f);
                float maxSafeY = Mathf.Min(-0.34f, -(frontZ * tanHalfV + 0.16f));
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
            out float palmFwdOffset,
            out float palmDepthOffset)
        {
            Vector3 wFwd = anchor.forward;
            Vector3 wRight = anchor.right;
            Vector3 wUp = anchor.up;

            // Calibrated wrist->palm center and palm-surface thickness offsets measured directly from
            // FP_Viktor_Arms.fbx (inner palm skin sits +0.020..+0.027m from Hand bone along +palmNormal).
            // Keeps inner gloved palm flush against weapon grip/stock/forend/VerticalGrip surfaces with ZERO clipping!
            palmFwdOffset = Mathf.Clamp(palmLength * 0.595f, 0.064f, 0.072f);
            palmDepthOffset = 0.036f;
            Vector3 baseAnchorOffset = Vector3.zero;

            if (isRight)
            {
                switch (gripType)
                {
                    case WeaponGripType.OneHandMelee:
                        desiredFingerFwdWorld = (wFwd * 0.99f - wUp * 0.10f).normalized;
                        desiredPalmWorld = (-wRight).normalized;
                        palmFwdOffset = 0.066f;
                        palmDepthOffset = 0.036f;
                        baseAnchorOffset = new Vector3(0.002f, 0.000f, -0.006f);
                        break;
                    case WeaponGripType.TwoHandMelee:
                        desiredFingerFwdWorld = (wFwd * 0.99f - wUp * 0.12f).normalized;
                        desiredPalmWorld = (-wRight).normalized;
                        palmFwdOffset = 0.066f;
                        palmDepthOffset = 0.039f;
                        baseAnchorOffset = new Vector3(0.003f, 0.000f, -0.006f);
                        break;
                    case WeaponGripType.TwoHandMeleePaired:
                        desiredFingerFwdWorld = (wFwd * 0.99f - wUp * 0.10f).normalized;
                        desiredPalmWorld = (-wRight * 0.98f + wUp * 0.16f).normalized;
                        palmFwdOffset = 0.066f;
                        palmDepthOffset = 0.039f;
                        baseAnchorOffset = new Vector3(0.003f, 0.000f, -0.006f);
                        break;
                    case WeaponGripType.OneHandPistol:
                        // High in beavertail, palm flush on right grip panel, trigger finger aligned cleanly to trigger guard
                        desiredFingerFwdWorld = (wFwd * 0.98f - wUp * 0.18f).normalized;
                        desiredPalmWorld = (-wRight).normalized;
                        palmFwdOffset = 0.068f;
                        palmDepthOffset = 0.033f;
                        baseAnchorOffset = new Vector3(0.004f, -0.005f, -0.002f);
                        break;
                    case WeaponGripType.TwoHandShotgun:
                        // Right palm seated flush on right flank of semi-pistol stock neck, wrist/cuff clear below comb
                        desiredFingerFwdWorld = (wFwd * 0.99f - wUp * 0.10f).normalized;
                        desiredPalmWorld = (-wRight * 0.98f + wUp * 0.18f).normalized;
                        palmFwdOffset = 0.068f;
                        palmDepthOffset = 0.037f;
                        baseAnchorOffset = new Vector3(0.004f, -0.006f, -0.008f);
                        break;
                    case WeaponGripType.TwoHandSksWood:
                        // Classic walnut semi-pistol stock neck, palm flush outside wood, thumb folded over top tang
                        desiredFingerFwdWorld = (wFwd * 0.99f - wUp * 0.10f).normalized;
                        desiredPalmWorld = (-wRight * 0.98f + wUp * 0.18f).normalized;
                        palmFwdOffset = 0.068f;
                        palmDepthOffset = 0.037f;
                        baseAnchorOffset = new Vector3(0.004f, -0.006f, -0.008f);
                        break;
                    case WeaponGripType.TwoHandSniperThumbhole:
                        // Seated cleanly on right flank of thumbhole grip pillar, thumb tucked inside cutout
                        desiredFingerFwdWorld = (wFwd * 0.98f - wUp * 0.16f).normalized;
                        desiredPalmWorld = (-wRight).normalized;
                        palmFwdOffset = 0.068f;
                        palmDepthOffset = 0.038f;
                        baseAnchorOffset = new Vector3(0.005f, -0.006f, -0.010f);
                        break;
                    case WeaponGripType.TwoHandRifle:
                    default:
                        // Right palm flush on right panel of pistol grip, fingers wrapped cleanly around front
                        desiredFingerFwdWorld = (wFwd * 0.98f - wUp * 0.18f).normalized;
                        desiredPalmWorld = (-wRight).normalized;
                        palmFwdOffset = 0.068f;
                        palmDepthOffset = 0.035f;
                        baseAnchorOffset = new Vector3(0.003f, -0.004f, -0.006f);
                        break;
                }
            }
            else if (isVerticalGrip)
            {
                // Left palm flush against left surface (-wRight) of vertical grip cylinder, lowered cleanly below Picatinny rail
                desiredFingerFwdWorld = (wFwd * 0.99f + wRight * 0.08f - wUp * 0.04f).normalized;
                desiredPalmWorld = wRight.normalized;
                palmFwdOffset = 0.066f;
                palmDepthOffset = 0.037f;
                baseAnchorOffset = new Vector3(-0.004f, -0.014f, -0.006f);
            }
            else
            {
                switch (gripType)
                {
                    case WeaponGripType.TwoHandMelee:
                        desiredFingerFwdWorld = (wFwd * 0.99f + wUp * 0.10f).normalized;
                        desiredPalmWorld = wRight.normalized;
                        palmFwdOffset = 0.066f;
                        palmDepthOffset = 0.039f;
                        baseAnchorOffset = new Vector3(-0.003f, 0.000f, -0.006f);
                        break;
                    case WeaponGripType.TwoHandMeleePaired:
                        desiredFingerFwdWorld = (wFwd * 0.99f + wUp * 0.10f).normalized;
                        desiredPalmWorld = (wRight * 0.98f - wUp * 0.16f).normalized;
                        palmFwdOffset = 0.066f;
                        palmDepthOffset = 0.039f;
                        baseAnchorOffset = new Vector3(-0.003f, 0.000f, -0.006f);
                        break;
                    case WeaponGripType.OneHandPistol:
                        // Modern two-hand thumbs-forward support cup flush on left flank outside right fingers
                        desiredFingerFwdWorld = (wFwd * 0.90f + wRight * 0.36f - wUp * 0.22f).normalized;
                        desiredPalmWorld = (wRight * 0.94f - wFwd * 0.32f + wUp * 0.12f).normalized;
                        palmFwdOffset = 0.066f;
                        palmDepthOffset = 0.035f;
                        baseAnchorOffset = new Vector3(-0.006f, -0.006f, 0.004f);
                        break;
                    case WeaponGripType.TwoHandShotgun:
                        // Ribbed pump forend cradled cleanly from bottom-left
                        desiredFingerFwdWorld = (wFwd * 0.82f + wRight * 0.52f + wUp * 0.24f).normalized;
                        desiredPalmWorld = (wUp * 0.78f + wRight * 0.62f).normalized;
                        palmFwdOffset = 0.064f;
                        palmDepthOffset = 0.040f;
                        baseAnchorOffset = new Vector3(-0.006f, -0.006f, 0.000f);
                        break;
                    case WeaponGripType.TwoHandSksWood:
                        // Solid cradle beneath smooth walnut forend
                        desiredFingerFwdWorld = (wFwd * 0.82f + wRight * 0.52f + wUp * 0.24f).normalized;
                        desiredPalmWorld = (wUp * 0.80f + wRight * 0.60f).normalized;
                        palmFwdOffset = 0.064f;
                        palmDepthOffset = 0.040f;
                        baseAnchorOffset = new Vector3(-0.006f, -0.006f, 0.000f);
                        break;
                    case WeaponGripType.TwoHandSniperThumbhole:
                        // Steady palm support under wide flat polymer chassis forend
                        desiredFingerFwdWorld = (wFwd * 0.82f + wRight * 0.52f + wUp * 0.24f).normalized;
                        desiredPalmWorld = (wUp * 0.83f + wRight * 0.55f).normalized;
                        palmFwdOffset = 0.064f;
                        palmDepthOffset = 0.042f;
                        baseAnchorOffset = new Vector3(-0.006f, -0.006f, 0.000f);
                        break;
                    case WeaponGripType.TwoHandRifle:
                    default:
                        // Tactical rifle/SMG rail grip from below-left
                        desiredFingerFwdWorld = (wFwd * 0.84f + wRight * 0.50f + wUp * 0.22f).normalized;
                        desiredPalmWorld = (wUp * 0.75f + wRight * 0.66f).normalized;
                        palmFwdOffset = 0.064f;
                        palmDepthOffset = 0.038f;
                        baseAnchorOffset = new Vector3(-0.006f, -0.004f, 0.000f);
                        break;
                }
            }

            if (eulerLocalOffset.sqrMagnitude > 1e-6f)
            {
                Quaternion rotOffset = anchor.rotation * Quaternion.Euler(eulerLocalOffset) * Quaternion.Inverse(anchor.rotation);
                desiredFingerFwdWorld = (rotOffset * desiredFingerFwdWorld).normalized;
                desiredPalmWorld = (rotOffset * desiredPalmWorld).normalized;
            }

            Vector3 combinedOffset = baseAnchorOffset + palmLocalOffset;
            Vector3 targetAnchorWorld = anchor.position;
            if (combinedOffset.sqrMagnitude > 1e-8f)
            {
                targetAnchorWorld += (wRight * combinedOffset.x) + (wUp * combinedOffset.y) + (wFwd * combinedOffset.z);
            }

            // Place wrist so the ACTUAL inner palm surface seats flush onto targetAnchorWorld
            wristWorldPos = targetAnchorWorld
                - (desiredFingerFwdWorld * palmFwdOffset)
                - (desiredPalmWorld * palmDepthOffset);
        }

        private Vector3 ComputePalmWorldPosition(ArmRigBones arm, float palmFwdOffset, float palmDepthOffset)
        {
            if (!arm.IsValid || arm.Hand == null)
            {
                return transform.position;
            }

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
                Quaternion targetHandWorldRot = targetBasis * Quaternion.Inverse(curBasis) * arm.Hand.rotation;
                arm.Hand.rotation = targetHandWorldRot;

                // Distribute wrist twist smoothly along ForeArm around elbow->wrist axis so the jacket cuff
                // never candy-wraps or lets the glove wrist poke through on Pistol/Melee/Rifle poses.
                Vector3 foreDir = (handPos - elbowPos).normalized;
                Vector3 forePalmNow = arm.ForeArm.TransformDirection(arm.ForePalmLocal);
                Vector3 projFore = forePalmNow - foreDir * Vector3.Dot(forePalmNow, foreDir);
                Vector3 projHand = orthoDesPalm - foreDir * Vector3.Dot(orthoDesPalm, foreDir);
                if (foreDir.sqrMagnitude > 1e-5f && projFore.sqrMagnitude > 1e-5f && projHand.sqrMagnitude > 1e-5f)
                {
                    float twistDeg = Mathf.Clamp(Vector3.SignedAngle(projFore.normalized, projHand.normalized, foreDir), -110f, 110f);
                    arm.ForeArm.rotation = Quaternion.AngleAxis(twistDeg * 0.55f, foreDir) * arm.ForeArm.rotation;
                    arm.Hand.rotation = targetHandWorldRot;
                }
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
                // Left hand wrapped firmly around vertical grip cylinder, thumb forward along rail flank (zero clipping!)
                thumbCurl = 18f;
                indexCurl = 48f;
                middleCurl = 52f;
                ringCurl = 54f;
                pinkyCurl = 58f;
                thumbAdduct = 12f;
            }
            else
            {
                switch (grip)
                {
                    case WeaponGripType.TwoHandRifle:
                        thumbCurl = isRight ? 24f : 18f;
                        indexCurl = isRight ? 26f : 42f;
                        middleCurl = isRight ? 52f : 46f;
                        ringCurl = isRight ? 56f : 48f;
                        pinkyCurl = isRight ? 60f : 52f;
                        thumbAdduct = isRight ? 14f : 12f;
                        break;
                    case WeaponGripType.TwoHandShotgun:
                        // Right thumb rests smoothly over stock wrist comb; left cradles ribbed pump forend
                        thumbCurl = isRight ? 22f : 18f;
                        indexCurl = isRight ? 26f : 44f;
                        middleCurl = isRight ? 52f : 48f;
                        ringCurl = isRight ? 56f : 50f;
                        pinkyCurl = isRight ? 60f : 54f;
                        thumbAdduct = isRight ? 12f : 12f;
                        break;
                    case WeaponGripType.TwoHandSksWood:
                        // Classic walnut semi-pistol wrist & smooth wooden forend (zero thumb-tip dip into walnut)
                        thumbCurl = isRight ? 20f : 18f;
                        indexCurl = isRight ? 26f : 42f;
                        middleCurl = isRight ? 52f : 46f;
                        ringCurl = isRight ? 56f : 48f;
                        pinkyCurl = isRight ? 60f : 52f;
                        thumbAdduct = isRight ? 10f : 12f;
                        break;
                    case WeaponGripType.TwoHandSniperThumbhole:
                        // Right thumb tucked smoothly inside thumbhole cutout; left cradles wide chassis forend
                        thumbCurl = isRight ? 30f : 18f;
                        indexCurl = isRight ? 24f : 40f;
                        middleCurl = isRight ? 52f : 44f;
                        ringCurl = isRight ? 56f : 46f;
                        pinkyCurl = isRight ? 60f : 50f;
                        thumbAdduct = isRight ? 18f : 12f;
                        break;
                    case WeaponGripType.OneHandPistol:
                        // Modern two-hand thumbs-forward pistol grip (index finger clear on trigger guard!)
                        thumbCurl = isRight ? 20f : 16f;
                        indexCurl = isRight ? 18f : 44f;
                        middleCurl = isRight ? 52f : 48f;
                        ringCurl = isRight ? 56f : 50f;
                        pinkyCurl = isRight ? 60f : 54f;
                        thumbAdduct = isRight ? 14f : 14f;
                        break;
                    case WeaponGripType.TwoHandMelee:
                    case WeaponGripType.TwoHandMeleePaired:
                    case WeaponGripType.OneHandMelee:
                    default:
                        // Snug anatomical melee grip wrapping shaft without punching through opposite side
                        thumbCurl = 28f;
                        indexCurl = 52f;
                        middleCurl = 56f;
                        ringCurl = 58f;
                        pinkyCurl = 60f;
                        thumbAdduct = 18f;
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
            arm.ForePalmLocal = arm.ForeArm.InverseTransformDirection(palmNormalWorld).normalized;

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
