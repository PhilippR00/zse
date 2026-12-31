using System;
using UnityEngine;
using UnityEngine.Rendering;
using ZSE.Core.Simulation;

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
    [DefaultExecutionOrder(50)]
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
            public Vector3 BindLocalShoulderPos;
            public Quaternion BindLocalUpper;
            public Quaternion BindLocalFore;
            public Quaternion BindLocalHand;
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
        private Transform _anchorMag;
        private WeaponVisualEntry _activeVisualEntry;
        private WeaponGripType _activeGripType = WeaponGripType.TwoHandRifle;
        private bool _isUsingVerticalGrip;
        private float _lastAdsBlend01;
        private float _reloadLeftHandBlend01;
        private Vector3 _reloadLeftHandLocalOffset;
        private float _lastRightPalmDepthOffset = 0.041f;
        private float _lastLeftPalmDepthOffset = 0.042f;
        private float _lastRightPalmFwdOffset = 0.086f;
        private float _lastLeftPalmFwdOffset = 0.082f;
        private bool _armsVisible;
        private bool _isUnarmedFistsMode;
        private float _unarmedSwingArc01;
        private float _unarmedWindup01;
        private bool _unarmedPunchLeft;
        private float _unarmedIdlePhase;
        private float _unarmedStridePhase;
        private float _unarmedMoveBlend01;
        private float _unarmedSprintBlend01;
        private float _unarmedCrouchBlend01;
        private float _unarmedBobIntensity = 1f;
        private bool _initialized;

        public bool HasValidRig => _initialized && _armsInstance != null && _rightArm.IsValid && _leftArm.IsValid;
        public bool IsArmsVisible => _armsVisible && _armsInstance != null && _armsInstance.activeInHierarchy;
        public bool IsUnarmedFistsMode => _isUnarmedFistsMode;
        public float UnarmedIdlePhase => _unarmedIdlePhase;
        public float UnarmedStridePhase => _unarmedStridePhase;
        public float UnarmedMoveBlend01 => _unarmedMoveBlend01;
        public float UnarmedSprintBlend01 => _unarmedSprintBlend01;
        public bool HasBoundPose => _isUnarmedFistsMode || _anchorGripR != null;
        public WeaponGripType ActiveGripType => _activeGripType;
        public bool IsUsingVerticalGrip => _isUsingVerticalGrip;
        public bool HasLeftGripAnchor => _anchorGripL != null;
        public float ReloadLeftHandBlend01 => _reloadLeftHandBlend01;
        public int SolveCount { get; private set; }

        /// <summary>
        /// R6-07: Lightweight ADS blend setter used by PlayerCombatBridge so FpWeaponArmsController.LateUpdate
        /// (DefaultExecutionOrder 50, strictly after ThirdPersonCapsuleController &amp; PlayerCombatBridge)
        /// performs exactly one IK solve per frame instead of 2-3x.
        /// </summary>
        public void SetAdsBlend(float adsBlend01)
        {
            if (adsBlend01 >= 0f)
            {
                _lastAdsBlend01 = Mathf.Clamp01(adsBlend01);
            }
        }

        public void SetReloadLeftHandOverride(float blend01, Vector3 weaponPivotLocalOffset)
        {
            _reloadLeftHandBlend01 = float.IsNaN(blend01) || float.IsInfinity(blend01)
                ? 0f
                : Mathf.Clamp01(blend01);
            _reloadLeftHandLocalOffset = _reloadLeftHandBlend01 > 0.0001f
                ? weaponPivotLocalOffset
                : Vector3.zero;
        }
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
            _isUnarmedFistsMode = false;
            _unarmedSwingArc01 = 0f;
            _unarmedWindup01 = 0f;
            _unarmedIdlePhase = 0f;
            _unarmedStridePhase = 0f;
            _unarmedMoveBlend01 = 0f;
            _unarmedSprintBlend01 = 0f;
            _unarmedCrouchBlend01 = 0f;
            _unarmedBobIntensity = 1f;

            if (activeWeaponGo == null || visualEntry == null || visualEntry.AssetVersion < 2)
            {
                SetArmsVisible(false);
                _anchorGripR = null;
                _anchorGripL = null;
                _anchorMag = null;
                _reloadLeftHandBlend01 = 0f;
                _reloadLeftHandLocalOffset = Vector3.zero;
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
            _anchorMag = FindDescendant(activeWeaponGo.transform, "Anchor_Mag");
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

        /// <summary>
        /// Issue #152: Binds FP_Viktor_Arms into a clean, stateless clenched-fist boxing guard pose
        /// when the player is Unarmed ("Fäuste (Not-Nahkampf)").
        /// </summary>
        public void BindToUnarmedFists(GameObject armsPrefabOverride = null)
        {
            _anchorGripR = null;
            _anchorGripL = null;
            _anchorMag = null;
            _reloadLeftHandBlend01 = 0f;
            _reloadLeftHandLocalOffset = Vector3.zero;
            _activeVisualEntry = null;
            _isUsingVerticalGrip = false;
            _unarmedSwingArc01 = 0f;
            _unarmedWindup01 = 0f;
            _unarmedIdlePhase = 0f;
            _unarmedStridePhase = 0f;
            _unarmedMoveBlend01 = 0f;
            _unarmedSprintBlend01 = 0f;
            _unarmedCrouchBlend01 = 0f;
            _unarmedBobIntensity = 1f;

            EnsureInitialized(armsPrefabOverride);
            if (!HasValidRig)
            {
                _isUnarmedFistsMode = false;
                SetArmsVisible(false);
                return;
            }

            _isUnarmedFistsMode = true;
            SetArmsVisible(true);
            ApplyClenchedFistPose(_rightArm);
            ApplyClenchedFistPose(_leftArm);
            SolveArmsNow(0f);
        }

        public void SetUnarmedPunchSwing(float swingArc01, float windup01, bool isLeftPunch = false)
        {
            _unarmedSwingArc01 = float.IsNaN(swingArc01) || float.IsInfinity(swingArc01) ? 0f : Mathf.Clamp01(swingArc01);
            _unarmedWindup01 = float.IsNaN(windup01) || float.IsInfinity(windup01) ? 0f : Mathf.Clamp01(windup01);
            _unarmedPunchLeft = isLeftPunch;
        }

        /// <summary>
        /// Feeds stateless locomotion parameters for the unarmed boxing guard animation (Issue #237).
        /// Does not advance phase inside SolveArmsNow so repeated LateUpdate solves remain strictly drift-free.
        /// </summary>
        public void SetUnarmedLocomotionMotion(
            float idlePhaseRad,
            float stridePhaseRad,
            float moveBlend01,
            float sprintBlend01,
            float crouchBlend01,
            float bobIntensity = 1f)
        {
            _unarmedIdlePhase = float.IsNaN(idlePhaseRad) || float.IsInfinity(idlePhaseRad) ? 0f : idlePhaseRad;
            _unarmedStridePhase = float.IsNaN(stridePhaseRad) || float.IsInfinity(stridePhaseRad) ? 0f : stridePhaseRad;
            _unarmedMoveBlend01 = float.IsNaN(moveBlend01) || float.IsInfinity(moveBlend01) ? 0f : Mathf.Clamp01(moveBlend01);
            _unarmedSprintBlend01 = float.IsNaN(sprintBlend01) || float.IsInfinity(sprintBlend01) ? 0f : Mathf.Clamp01(sprintBlend01);
            _unarmedCrouchBlend01 = float.IsNaN(crouchBlend01) || float.IsInfinity(crouchBlend01) ? 0f : Mathf.Clamp01(crouchBlend01);
            _unarmedBobIntensity = float.IsNaN(bobIntensity) || float.IsInfinity(bobIntensity) ? 1f : Mathf.Clamp(bobIntensity, 0f, 1.5f);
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
            if (!_armsVisible || !HasValidRig || (!_isUnarmedFistsMode && _anchorGripR == null))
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

            if (!HasValidRig)
            {
                return;
            }

            SolveCount++;
            Transform camSpace = _armsInstance.transform.parent != null ? _armsInstance.transform.parent : transform;

            if (_isUnarmedFistsMode)
            {
                SolveUnarmedBoxGuardPose(camSpace);
                return;
            }

            if (_anchorGripR == null)
            {
                return;
            }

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

                if (_reloadLeftHandBlend01 > 0.0001f)
                {
                    Vector3 reloadShiftWorld = transform.TransformVector(_reloadLeftHandLocalOffset);
                    Vector3 reloadTargetWrist = lWristWorld + reloadShiftWorld;
                    if (_anchorMag != null)
                    {
                        Vector3 magBias = (_anchorMag.position - _anchorGripL.position) * (0.35f * _reloadLeftHandBlend01);
                        reloadTargetWrist += magBias;
                    }

                    lWristWorld = Vector3.Lerp(lWristWorld, reloadTargetWrist, _reloadLeftHandBlend01);
                }
            }
            else
            {
                lWristWorld = camSpace.TransformPoint(new Vector3(-0.36f, -0.82f, 0.44f));
                lFwd = camSpace.forward;
                lPalm = camSpace.right;
                _lastLeftPalmFwdOffset = 0.082f;
                _lastLeftPalmDepthOffset = 0.042f;
            }

            // 2. Stateless elbow-first per-shoulder positioning in CameraTarget space (Issues #57, #58, #93, #120):
            //    FP_Viktor_Arms.fbx carries two completely independent sleeved arms (UpperArm 0.580m + ForeArm 0.265m = 0.845m reach)
            //    with watertight rear shoulder caps weighted to *Shoulder.
            //    Keeping the rig root centered behind/below the camera (satisfies Pass12 [-0.35, 0.02] & #57 y <= -0.34)
            //    and shifting each *Shoulder bone statelessly to its elbow-first anatomical socket guarantees:
            //      - EVERY forearm flows FORWARD into the wrist (zero backward hairpin elbows on Hip/ADS/VG firearms!).
            //      - Natural wrist bends (typically 8-26 deg across ALL 14 weapons, zero twisted 95 deg wrist hacks).
            //      - One-handed melee dummy left hand NEVER drags the right shoulder down to knee height.
            //      - BOTH shoulder bones & proximal sleeve vertices stay strictly behind/below the frustum across VFOV 68-110 & 16:9/21:9.
            Vector3 rCam = camSpace.InverseTransformPoint(rWristWorld);
            Vector3 lCam = camSpace.InverseTransformPoint(lWristWorld);
            Vector3 rFwdCam = camSpace.InverseTransformDirection(rFwd).normalized;
            Vector3 lFwdCam = camSpace.InverseTransformDirection(lFwd).normalized;

            float safeFovDeg = ResolveSafeVerticalFov(camSpace);
            float tanHalfV = Mathf.Tan(safeFovDeg * 0.5f * Mathf.Deg2Rad);
            float rootSafeY = Mathf.Min(-0.36f, -(0.10f * tanHalfV + 0.16f));
            _armsInstance.transform.localPosition = new Vector3(0.0f, rootSafeY, -0.20f);
            _armsInstance.transform.localRotation = Quaternion.identity;

            // Stateless reset of both shoulder sockets before applying camera-space placement
            if (_rightArm.Shoulder != null) _rightArm.Shoulder.localPosition = _rightArm.BindLocalShoulderPos;
            if (_leftArm.Shoulder != null) _leftArm.Shoulder.localPosition = _leftArm.BindLocalShoulderPos;

            Vector3 rPoleOffset = _activeVisualEntry != null ? _activeVisualEntry.FpRightElbowPoleOffset : Vector3.zero;
            Vector3 lPoleOffset = _activeVisualEntry != null ? _activeVisualEntry.FpLeftElbowPoleOffset : Vector3.zero;

            SolveShoulderAndPoleForHand(
                rCam, rFwdCam, isRight: true, _rightArm.UpperLength, _rightArm.ForeLength, tanHalfV, rPoleOffset,
                out Vector3 shRCam, out Vector3 rightPoleCam);

            Vector3 shLCam;
            Vector3 leftPoleCam;
            if (hasLeftGrip)
            {
                SolveShoulderAndPoleForHand(
                    lCam, lFwdCam, isRight: false, _leftArm.UpperLength, _leftArm.ForeLength, tanHalfV, lPoleOffset,
                    out shLCam, out leftPoleCam);
            }
            else
            {
                // Keep inactive left arm tucked completely off-screen below/behind the camera (within Pass12 z >= -0.25m & bounds.center.z >= -0.14m).
                shLCam = new Vector3(-0.30f, Mathf.Min(-0.92f, rootSafeY - 0.28f), Mathf.Max(shRCam.z, -0.12f));
                leftPoleCam = new Vector3(-0.48f, -0.98f, 0.08f) + lPoleOffset;
            }

            if (_rightArm.Shoulder != null)
            {
                Vector3 shRWorld = camSpace.TransformPoint(shRCam);
                _rightArm.Shoulder.position += (shRWorld - _rightArm.UpperArm.position);
            }
            if (_leftArm.Shoulder != null)
            {
                Vector3 shLWorld = camSpace.TransformPoint(shLCam);
                _leftArm.Shoulder.position += (shLWorld - _leftArm.UpperArm.position);
            }

            // 3. Analytical 2-Bone IK for Right & Left arms using exact elbow-first bend poles (zero twist, zero elbow pinch)
            Vector3 rightPoleWorld = camSpace.TransformPoint(rightPoleCam);
            Vector3 leftPoleWorld = camSpace.TransformPoint(leftPoleCam);
            SolveTwoBoneArm(ref _rightArm, rWristWorld, rFwd, rPalm, rightPoleWorld);
            SolveTwoBoneArm(ref _leftArm, lWristWorld, lFwd, lPalm, leftPoleWorld);
        }

        /// <summary>
        /// Issue #152: Stateless clenched-fist boxing-guard solver in CameraTarget space.
        /// Resets shoulders, arm bones, and all finger phalanges every call so LateUpdate never
        /// accumulates twist or drift and elbows hinge cleanly without ForeArm candy-wrap.
        /// </summary>
        private void SolveUnarmedBoxGuardPose(Transform camSpace)
        {
            // Keep fingers statelessly curled into clean clenched fists every solve
            ApplyClenchedFistPose(_rightArm);
            ApplyClenchedFistPose(_leftArm);

            float arc = _unarmedSwingArc01;
            float windup = _unarmedWindup01;

            // Natural lower-right dominant guard & slightly lower/forward left lead guard
            Vector3 rWristCam = new Vector3(0.20f, -0.22f, 0.36f);
            Vector3 rFwdCam = new Vector3(-0.30f, 0.62f, 0.72f).normalized;
            Vector3 rPalmCam = new Vector3(-0.88f, -0.22f, -0.42f).normalized;

            Vector3 lWristCam = new Vector3(-0.24f, -0.26f, 0.40f);
            Vector3 lFwdCam = new Vector3(0.28f, 0.64f, 0.71f).normalized;
            Vector3 lPalmCam = new Vector3(0.88f, -0.22f, -0.42f).normalized;

            // Stateless idle breathing, walk bob, counter-phase boxing arm swing & sprint pump (Issue #237)
            float punchSuppress01 = Mathf.Clamp01(Mathf.Max(arc, windup));
            FpUnarmedMotionPose motion = FpUnarmedMotionCurves.Evaluate(
                _unarmedIdlePhase,
                _unarmedStridePhase,
                _unarmedMoveBlend01,
                _unarmedSprintBlend01,
                _unarmedCrouchBlend01,
                _unarmedBobIntensity,
                punchSuppress01);

            rWristCam.x += motion.RightPosX;
            rWristCam.y += motion.RightPosY;
            rWristCam.z = Mathf.Max(FpUnarmedMotionCurves.MinSafeWristZ, rWristCam.z + motion.RightPosZ);
            lWristCam.x += motion.LeftPosX;
            lWristCam.y += motion.LeftPosY;
            lWristCam.z = Mathf.Max(FpUnarmedMotionCurves.MinSafeWristZ, lWristCam.z + motion.LeftPosZ);

            if (Mathf.Abs(motion.RightPitchDeg) > 0.001f || Mathf.Abs(motion.RightYawDeg) > 0.001f)
            {
                Quaternion rMotionRot = Quaternion.Euler(motion.RightPitchDeg, motion.RightYawDeg, 0f);
                rFwdCam = (rMotionRot * rFwdCam).normalized;
                rPalmCam = (rMotionRot * rPalmCam).normalized;
            }

            if (Mathf.Abs(motion.LeftPitchDeg) > 0.001f || Mathf.Abs(motion.LeftYawDeg) > 0.001f)
            {
                Quaternion lMotionRot = Quaternion.Euler(motion.LeftPitchDeg, motion.LeftYawDeg, 0f);
                lFwdCam = (lMotionRot * lFwdCam).normalized;
                lPalmCam = (lMotionRot * lPalmCam).normalized;
            }

            // Animate jab/cross punch cleanly forward along aim axis while keeping off-hand tucked
            if (arc > 0.0001f || windup > 0.0001f)
            {
                if (_unarmedPunchLeft)
                {
                    lWristCam += new Vector3(0.17f * arc - 0.04f * windup, 0.14f * arc - 0.03f * windup, 0.24f * arc - 0.06f * windup);
                    lFwdCam = Vector3.Slerp(lFwdCam, new Vector3(0.10f, 0.22f, 0.97f).normalized, arc).normalized;
                    lPalmCam = Vector3.Slerp(lPalmCam, new Vector3(0.22f, -0.95f, 0.21f).normalized, arc).normalized;
                    rWristCam += new Vector3(0.03f * arc, -0.04f * arc, -0.05f * arc);
                }
                else
                {
                    rWristCam += new Vector3(-0.16f * arc + 0.04f * windup, 0.14f * arc - 0.03f * windup, 0.26f * arc - 0.06f * windup);
                    rFwdCam = Vector3.Slerp(rFwdCam, new Vector3(-0.10f, 0.22f, 0.97f).normalized, arc).normalized;
                    rPalmCam = Vector3.Slerp(rPalmCam, new Vector3(-0.22f, -0.95f, 0.21f).normalized, arc).normalized;
                    lWristCam += new Vector3(-0.03f * arc, -0.04f * arc, -0.05f * arc);
                }
            }

            rPalmCam = (rPalmCam - rFwdCam * Vector3.Dot(rPalmCam, rFwdCam)).normalized;
            lPalmCam = (lPalmCam - lFwdCam * Vector3.Dot(lPalmCam, lFwdCam)).normalized;

            float safeFovDeg = ResolveSafeVerticalFov(camSpace);
            float tanHalfV = Mathf.Tan(safeFovDeg * 0.5f * Mathf.Deg2Rad);
            float rootSafeY = Mathf.Min(-0.36f, -(0.10f * tanHalfV + 0.16f));
            _armsInstance.transform.localPosition = new Vector3(0.0f, rootSafeY, -0.20f);
            _armsInstance.transform.localRotation = Quaternion.identity;

            if (_rightArm.Shoulder != null) _rightArm.Shoulder.localPosition = _rightArm.BindLocalShoulderPos;
            if (_leftArm.Shoulder != null) _leftArm.Shoulder.localPosition = _leftArm.BindLocalShoulderPos;

            SolveShoulderAndPoleForHand(
                rWristCam, rFwdCam, isRight: true, _rightArm.UpperLength, _rightArm.ForeLength, tanHalfV, Vector3.zero,
                out Vector3 shRCam, out Vector3 rightPoleCam);
            SolveShoulderAndPoleForHand(
                lWristCam, lFwdCam, isRight: false, _leftArm.UpperLength, _leftArm.ForeLength, tanHalfV, Vector3.zero,
                out Vector3 shLCam, out Vector3 leftPoleCam);

            if (_rightArm.Shoulder != null)
            {
                Vector3 shRWorld = camSpace.TransformPoint(shRCam);
                _rightArm.Shoulder.position += (shRWorld - _rightArm.UpperArm.position);
            }
            if (_leftArm.Shoulder != null)
            {
                Vector3 shLWorld = camSpace.TransformPoint(shLCam);
                _leftArm.Shoulder.position += (shLWorld - _leftArm.UpperArm.position);
            }

            Vector3 rWristWorld = camSpace.TransformPoint(rWristCam);
            Vector3 lWristWorld = camSpace.TransformPoint(lWristCam);
            Vector3 rFwdWorld = camSpace.TransformDirection(rFwdCam).normalized;
            Vector3 lFwdWorld = camSpace.TransformDirection(lFwdCam).normalized;
            Vector3 rPalmWorld = camSpace.TransformDirection(rPalmCam).normalized;
            Vector3 lPalmWorld = camSpace.TransformDirection(lPalmCam).normalized;

            _lastRightPalmFwdOffset = Mathf.Clamp(_rightArm.PalmLength * 0.74f, 0.082f, 0.088f);
            _lastRightPalmDepthOffset = 0.036f;
            _lastLeftPalmFwdOffset = Mathf.Clamp(_leftArm.PalmLength * 0.74f, 0.082f, 0.088f);
            _lastLeftPalmDepthOffset = 0.036f;

            SolveTwoBoneArm(ref _rightArm, rWristWorld, rFwdWorld, rPalmWorld, camSpace.TransformPoint(rightPoleCam));
            SolveTwoBoneArm(ref _leftArm, lWristWorld, lFwdWorld, lPalmWorld, camSpace.TransformPoint(leftPoleCam));
        }

        private static void ApplyClenchedFistPose(ArmRigBones arm)
        {
            if (!arm.IsValid) return;

            // Tight, anatomically natural boxing fist: fingers rolled smoothly into palm,
            // thumb wrapped cleanly forward across the outside of index/middle middle phalanges.
            SetFingerCurl(arm.Index, 88f, 98f, 76f, 0f);
            SetFingerCurl(arm.Middle, 92f, 102f, 78f, 0f);
            SetFingerCurl(arm.Ring, 95f, 104f, 80f, 0f);
            SetFingerCurl(arm.Pinky, 98f, 106f, 82f, 0f);
            SetFingerCurl(arm.Thumb, 38f, 58f, 44f, 32f);
        }

        private static void SolveShoulderAndPoleForHand(
            Vector3 wristCam,
            Vector3 fingerFwdCam,
            bool isRight,
            float upperLen,
            float foreLen,
            float tanHalfV,
            Vector3 poleOffset,
            out Vector3 shoulderCam,
            out Vector3 poleCam)
        {
            float sx = isRight ? 1.0f : -1.0f;

            // Place elbow strictly behind-and-slightly-outward/below the wrist along -fingerFwdCam so ForeArm
            // aligns naturally with the hand (eliminates broken 80-160 deg wrist kinks across ALL weapons).
            Vector3 idealElbowDir = (-fingerFwdCam + new Vector3(sx * 0.22f, -0.22f, 0.0f)).normalized;
            Vector3 elbowDes = wristCam + (idealElbowDir * foreLen);
            elbowDes.y = Mathf.Min(elbowDes.y, wristCam.y - 0.09f);

            // Place shoulder socket steeply below & behind the ideal elbow along UpperArm length so
            // bounds.center.z stays well forward of Pass12's -0.15m floor while shoulders stay strictly
            // behind the camera lens plane (z <= -0.02m) and below the live VFOV bottom edge.
            Vector3 uaBackDir = new Vector3(sx * 0.14f, -0.78f, -0.61f).normalized;
            Vector3 sh = elbowDes + (uaBackDir * upperLen);
            sh.z = Mathf.Min(sh.z, -0.02f);
            sh.x = isRight ? Mathf.Clamp(sh.x, 0.14f, 0.44f) : Mathf.Clamp(sh.x, -0.44f, -0.14f);
            float maxFront = Mathf.Max(0f, sh.z + 0.12f);
            float maxSafeY = Mathf.Min(-0.34f, -(maxFront * tanHalfV + 0.16f));
            sh.y = Mathf.Min(sh.y, maxSafeY);

            // Ensure wrist remains cleanly inside comfortable 96% arm reach: slide X inward and raise Y
            // (never above maxSafeY) first so steep downward shoulder placement never overreaches on long guns.
            float maxComfortReach = (upperLen + foreLen) * 0.96f;
            float dist = Vector3.Distance(wristCam, sh);
            if (dist > maxComfortReach)
            {
                float targetX = isRight ? Mathf.Clamp(wristCam.x + 0.08f, 0.10f, 0.44f) : Mathf.Clamp(wristCam.x - 0.08f, -0.44f, -0.10f);
                sh.x = Mathf.Lerp(sh.x, targetX, 0.70f);
                float dxR = wristCam.x - sh.x;
                float dzR = wristCam.z - sh.z;
                float rem2 = (maxComfortReach * maxComfortReach) - (dxR * dxR) - (dzR * dzR);
                if (rem2 > 0f)
                {
                    float yLift = wristCam.y - Mathf.Sqrt(rem2);
                    if (yLift > sh.y)
                    {
                        sh.y = Mathf.Min(yLift, maxSafeY);
                    }
                }

                dist = Vector3.Distance(wristCam, sh);
                if (dist > maxComfortReach)
                {
                    sh.x = targetX;
                    dxR = wristCam.x - sh.x;
                    dzR = wristCam.z - sh.z;
                    rem2 = (maxComfortReach * maxComfortReach) - (dxR * dxR) - (dzR * dzR);
                    if (rem2 > 0f)
                    {
                        float yLift2 = wristCam.y - Mathf.Sqrt(rem2);
                        if (yLift2 > sh.y)
                        {
                            sh.y = Mathf.Min(yLift2, maxSafeY);
                        }
                    }

                    dist = Vector3.Distance(wristCam, sh);
                    if (dist > maxComfortReach)
                    {
                        Vector3 toSh = (sh - wristCam) / Mathf.Max(0.0001f, dist);
                        Vector3 pulled = wristCam + (toSh * (maxComfortReach - 0.01f));
                        pulled.z = Mathf.Min(pulled.z, -0.02f);
                        float front2 = Mathf.Max(0f, pulled.z + 0.12f);
                        float safeY2 = Mathf.Min(-0.34f, -(front2 * tanHalfV + 0.16f));
                        pulled.y = Mathf.Min(pulled.y, safeY2);
                        sh = pulled;
                    }
                }
            }

            shoulderCam = sh;
            poleCam = elbowDes + poleOffset;
            poleCam.y = Mathf.Min(poleCam.y, wristCam.y - 0.11f);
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
            // FP_Viktor_Arms.fbx (Hand->Middle1 = 0.114m, distal palm hollow = +0.082..0.086m,
            // inner glove palm skin = +0.026..0.029m along +palmNormal).
            // Seats MCP knuckles right at the front edge of the grip/shaft/forend so fingers wrap tightly
            // around the weapon with ZERO forward floating gap and ZERO wrist clipping!
            palmFwdOffset = Mathf.Clamp(palmLength * 0.74f, 0.082f, 0.088f);
            palmDepthOffset = 0.041f;
            Vector3 baseAnchorOffset = Vector3.zero;

            if (isRight)
            {
                switch (gripType)
                {
                    case WeaponGripType.OneHandMelee:
                        desiredFingerFwdWorld = ((wFwd * 0.88f) + (wUp * 0.42f) - (wRight * 0.22f)).normalized;
                        desiredPalmWorld = ((-wRight * 0.96f) + (wUp * 0.24f)).normalized;
                        palmFwdOffset = 0.084f;
                        palmDepthOffset = 0.039f;
                        baseAnchorOffset = new Vector3(0.002f, 0.000f, -0.002f);
                        break;
                    case WeaponGripType.TwoHandMelee:
                        desiredFingerFwdWorld = ((wFwd * 0.86f) + (wUp * 0.44f) - (wRight * 0.24f)).normalized;
                        desiredPalmWorld = ((-wRight * 0.96f) + (wUp * 0.24f)).normalized;
                        palmFwdOffset = 0.086f;
                        palmDepthOffset = 0.043f;
                        baseAnchorOffset = new Vector3(0.002f, 0.000f, -0.002f);
                        break;
                    case WeaponGripType.TwoHandMeleePaired:
                        desiredFingerFwdWorld = ((wFwd * 0.86f) + (wUp * 0.44f) - (wRight * 0.24f)).normalized;
                        desiredPalmWorld = ((-wRight * 0.96f) + (wUp * 0.24f)).normalized;
                        palmFwdOffset = 0.086f;
                        palmDepthOffset = 0.042f;
                        baseAnchorOffset = new Vector3(0.002f, 0.000f, -0.002f);
                        break;
                    case WeaponGripType.OneHandPistol:
                        // High in beavertail, palm flush on right grip panel, wrist aligned cleanly with shooter forearm
                        desiredFingerFwdWorld = ((wFwd * 0.88f) + (wUp * 0.36f) - (wRight * 0.30f)).normalized;
                        desiredPalmWorld = ((-wRight * 0.97f) + (wUp * 0.14f)).normalized;
                        palmFwdOffset = 0.084f;
                        palmDepthOffset = 0.036f;
                        baseAnchorOffset = new Vector3(0.002f, -0.004f, -0.006f);
                        break;
                    case WeaponGripType.TwoHandShotgun:
                        // Right palm seated flush on right flank of semi-pistol stock neck, wrist/cuff clear below comb
                        desiredFingerFwdWorld = ((wFwd * 0.88f) + (wUp * 0.36f) - (wRight * 0.28f)).normalized;
                        desiredPalmWorld = ((-wRight * 0.95f) + (wUp * 0.28f)).normalized;
                        palmFwdOffset = 0.086f;
                        palmDepthOffset = 0.041f;
                        baseAnchorOffset = new Vector3(0.003f, 0.010f, -0.004f);
                        break;
                    case WeaponGripType.TwoHandSksWood:
                        // Classic walnut semi-pistol stock neck, palm flush outside wood, thumb along upper tang
                        desiredFingerFwdWorld = ((wFwd * 0.88f) + (wUp * 0.36f) - (wRight * 0.28f)).normalized;
                        desiredPalmWorld = ((-wRight * 0.95f) + (wUp * 0.28f)).normalized;
                        palmFwdOffset = 0.086f;
                        palmDepthOffset = 0.041f;
                        baseAnchorOffset = new Vector3(0.003f, 0.000f, -0.004f);
                        break;
                    case WeaponGripType.TwoHandSniperThumbhole:
                        // Seated cleanly on right flank of thumbhole grip pillar, thumb tucked inside cutout
                        desiredFingerFwdWorld = ((wFwd * 0.88f) + (wUp * 0.36f) - (wRight * 0.28f)).normalized;
                        desiredPalmWorld = ((-wRight * 0.97f) + (wUp * 0.16f)).normalized;
                        palmFwdOffset = 0.086f;
                        palmDepthOffset = 0.042f;
                        baseAnchorOffset = new Vector3(0.003f, -0.002f, -0.004f);
                        break;
                    case WeaponGripType.TwoHandRifle:
                    default:
                        // Right palm flush on right panel of pistol grip, fingers wrapped snugly around front
                        desiredFingerFwdWorld = ((wFwd * 0.88f) + (wUp * 0.36f) - (wRight * 0.28f)).normalized;
                        desiredPalmWorld = ((-wRight * 0.97f) + (wUp * 0.16f)).normalized;
                        palmFwdOffset = 0.086f;
                        palmDepthOffset = 0.041f;
                        baseAnchorOffset = new Vector3(0.002f, -0.004f, -0.004f);
                        break;
                }
            }
            else if (isVerticalGrip)
            {
                // Left palm flush against left surface of vertical grip cylinder, forearm arriving cleanly from lower-left
                desiredFingerFwdWorld = ((wFwd * 0.86f) + (wRight * 0.36f) + (wUp * 0.36f)).normalized;
                desiredPalmWorld = ((wRight * 0.94f) + (wUp * 0.22f)).normalized;
                palmFwdOffset = 0.086f;
                palmDepthOffset = 0.043f;
                baseAnchorOffset = new Vector3(-0.004f, -0.008f, -0.002f);
            }
            else
            {
                switch (gripType)
                {
                    case WeaponGripType.TwoHandMelee:
                        desiredFingerFwdWorld = ((wFwd * 0.72f) + (wUp * 0.64f) + (wRight * 0.26f)).normalized;
                        desiredPalmWorld = ((wRight * 0.96f) - (wUp * 0.18f)).normalized;
                        palmFwdOffset = 0.086f;
                        palmDepthOffset = 0.044f;
                        baseAnchorOffset = new Vector3(-0.002f, 0.000f, -0.002f);
                        break;
                    case WeaponGripType.TwoHandMeleePaired:
                        desiredFingerFwdWorld = ((wFwd * 0.76f) + (wUp * 0.60f) + (wRight * 0.24f)).normalized;
                        desiredPalmWorld = ((wRight * 0.96f) - (wUp * 0.18f)).normalized;
                        palmFwdOffset = 0.086f;
                        palmDepthOffset = 0.042f;
                        baseAnchorOffset = new Vector3(-0.002f, 0.000f, -0.002f);
                        break;
                    case WeaponGripType.OneHandPistol:
                        // Modern two-hand thumbs-forward support cup flush on left flank outside right fingers
                        desiredFingerFwdWorld = ((wFwd * 0.86f) + (wRight * 0.38f) + (wUp * 0.34f)).normalized;
                        desiredPalmWorld = ((wRight * 0.94f) - (wFwd * 0.28f) + (wUp * 0.14f)).normalized;
                        palmFwdOffset = 0.084f;
                        palmDepthOffset = 0.040f;
                        baseAnchorOffset = new Vector3(-0.006f, -0.008f, 0.004f);
                        break;
                    case WeaponGripType.TwoHandShotgun:
                        // Ribbed pump forend cradled cleanly from bottom-left
                        desiredFingerFwdWorld = ((wFwd * 0.82f) + (wRight * 0.44f) + (wUp * 0.36f)).normalized;
                        desiredPalmWorld = ((wUp * 0.80f) + (wRight * 0.60f)).normalized;
                        palmFwdOffset = 0.082f;
                        palmDepthOffset = 0.044f;
                        baseAnchorOffset = new Vector3(-0.004f, -0.004f, 0.000f);
                        break;
                    case WeaponGripType.TwoHandSksWood:
                        // Solid cradle beneath smooth walnut forend
                        desiredFingerFwdWorld = ((wFwd * 0.82f) + (wRight * 0.44f) + (wUp * 0.36f)).normalized;
                        desiredPalmWorld = ((wUp * 0.80f) + (wRight * 0.60f)).normalized;
                        palmFwdOffset = 0.082f;
                        palmDepthOffset = 0.044f;
                        baseAnchorOffset = new Vector3(-0.004f, -0.004f, 0.000f);
                        break;
                    case WeaponGripType.TwoHandSniperThumbhole:
                        // Steady palm support under wide flat polymer chassis forend
                        desiredFingerFwdWorld = ((wFwd * 0.82f) + (wRight * 0.44f) + (wUp * 0.36f)).normalized;
                        desiredPalmWorld = ((wUp * 0.82f) + (wRight * 0.57f)).normalized;
                        palmFwdOffset = 0.082f;
                        palmDepthOffset = 0.045f;
                        baseAnchorOffset = new Vector3(-0.004f, -0.004f, 0.000f);
                        break;
                    case WeaponGripType.TwoHandRifle:
                    default:
                        // Tactical rifle/SMG rail grip from below-left
                        desiredFingerFwdWorld = ((wFwd * 0.82f) + (wRight * 0.44f) + (wUp * 0.36f)).normalized;
                        desiredPalmWorld = ((wUp * 0.76f) + (wRight * 0.65f)).normalized;
                        palmFwdOffset = 0.082f;
                        palmDepthOffset = 0.042f;
                        baseAnchorOffset = new Vector3(-0.004f, -0.002f, 0.000f);
                        break;
                }
            }

            if (eulerLocalOffset.sqrMagnitude > 1e-6f)
            {
                Quaternion rotOffset = anchor.rotation * Quaternion.Euler(eulerLocalOffset) * Quaternion.Inverse(anchor.rotation);
                desiredFingerFwdWorld = (rotOffset * desiredFingerFwdWorld).normalized;
                desiredPalmWorld = (rotOffset * desiredPalmWorld).normalized;
            }

            // Orthonormalize palm normal against desired finger forward so palm depth matches Hand basis identically.
            desiredPalmWorld = (desiredPalmWorld - (desiredFingerFwdWorld * Vector3.Dot(desiredPalmWorld, desiredFingerFwdWorld))).normalized;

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
        /// Zero-GC stateless analytical law-of-cosines 2-Bone IK solver for UpperArm -> ForeArm -> Hand.
        /// Resets UpperArm/ForeArm/Hand to cached bind local rotations every solve so LateUpdate never
        /// accumulates axial twist across frames, and swings ForeArm as a pure hinge (0 deg elbow twist)
        /// so the un-split Mixamo elbow seam never candy-wraps.
        /// </summary>
        private static void SolveTwoBoneArm(
            ref ArmRigBones arm,
            Vector3 targetPosWorld,
            Vector3 desiredFingerFwdWorld,
            Vector3 desiredPalmWorld,
            Vector3 polePosWorld)
        {
            if (!arm.IsValid) return;

            // Stateless reset eliminates exponential frame-to-frame twist drift in LateUpdate.
            arm.UpperArm.localRotation = arm.BindLocalUpper;
            arm.ForeArm.localRotation = arm.BindLocalFore;
            arm.Hand.localRotation = arm.BindLocalHand;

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

            // Pure swing alignment (0 deg axial roll between UpperArm and ForeArm -> zero elbow pinch!)
            AimBoneAlong(arm.UpperArm, arm.UpperAxisLocal, (elbowPos - a).normalized);
            AimBoneAlong(arm.ForeArm, arm.ForeAxisLocal, (handPos - elbowPos).normalized);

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

        private static void AimBoneAlong(Transform bone, Vector3 localBoneAxis, Vector3 desiredWorldDir)
        {
            if (desiredWorldDir.sqrMagnitude < 1e-6f) return;
            Vector3 currentWorldDir = bone.TransformDirection(localBoneAxis).normalized;
            Quaternion delta = Quaternion.FromToRotation(currentWorldDir, desiredWorldDir);
            bone.rotation = delta * bone.rotation;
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
                thumbCurl = 26f;
                indexCurl = 58f;
                middleCurl = 60f;
                ringCurl = 62f;
                pinkyCurl = 64f;
                thumbAdduct = 14f;
            }
            else
            {
                switch (grip)
                {
                    case WeaponGripType.TwoHandRifle:
                        thumbCurl = isRight ? 28f : 22f;
                        indexCurl = isRight ? 34f : 50f;
                        middleCurl = isRight ? 58f : 52f;
                        ringCurl = isRight ? 60f : 54f;
                        pinkyCurl = isRight ? 64f : 56f;
                        thumbAdduct = isRight ? 16f : 12f;
                        break;
                    case WeaponGripType.TwoHandShotgun:
                        // Right thumb rests smoothly over stock wrist comb; left cradles ribbed pump forend
                        thumbCurl = isRight ? 26f : 22f;
                        indexCurl = isRight ? 34f : 50f;
                        middleCurl = isRight ? 58f : 52f;
                        ringCurl = isRight ? 60f : 54f;
                        pinkyCurl = isRight ? 64f : 56f;
                        thumbAdduct = isRight ? 14f : 12f;
                        break;
                    case WeaponGripType.TwoHandSksWood:
                        // Classic walnut semi-pistol wrist & smooth wooden forend (zero thumb-tip dip into walnut)
                        thumbCurl = isRight ? 26f : 22f;
                        indexCurl = isRight ? 34f : 50f;
                        middleCurl = isRight ? 58f : 52f;
                        ringCurl = isRight ? 60f : 54f;
                        pinkyCurl = isRight ? 64f : 56f;
                        thumbAdduct = isRight ? 12f : 12f;
                        break;
                    case WeaponGripType.TwoHandSniperThumbhole:
                        // Right thumb tucked smoothly inside thumbhole cutout; left cradles wide chassis forend
                        thumbCurl = isRight ? 32f : 20f;
                        indexCurl = isRight ? 32f : 48f;
                        middleCurl = isRight ? 58f : 50f;
                        ringCurl = isRight ? 60f : 52f;
                        pinkyCurl = isRight ? 64f : 54f;
                        thumbAdduct = isRight ? 18f : 12f;
                        break;
                    case WeaponGripType.OneHandPistol:
                        // Modern two-hand thumbs-forward pistol grip (index finger clear on trigger guard!)
                        thumbCurl = isRight ? 24f : 18f;
                        indexCurl = isRight ? 28f : 52f;
                        middleCurl = isRight ? 58f : 54f;
                        ringCurl = isRight ? 60f : 56f;
                        pinkyCurl = isRight ? 64f : 58f;
                        thumbAdduct = isRight ? 16f : 16f;
                        break;
                    case WeaponGripType.TwoHandMelee:
                    case WeaponGripType.TwoHandMeleePaired:
                        // Snug anatomical two-hand shaft wrap calibrated from FP_Viktor_Arms cylinder-wrap sweep
                        thumbCurl = 32f;
                        indexCurl = 58f;
                        middleCurl = 60f;
                        ringCurl = 62f;
                        pinkyCurl = 64f;
                        thumbAdduct = 18f;
                        break;
                    case WeaponGripType.OneHandMelee:
                    default:
                        // Snug closed wrap around slimmer one-hand melee grips (knife, crowbar, baton, machete, wrench)
                        thumbCurl = 34f;
                        indexCurl = 62f;
                        middleCurl = 64f;
                        ringCurl = 66f;
                        pinkyCurl = 68f;
                        thumbAdduct = 20f;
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

            // Cylinder-wrap joint ratios calibrated from FP_Viktor_Arms.fbx (MCP flexes cleanly over the grip front
            // so proximal phalanges hug the handle immediately instead of jutting straight out past it).
            bool isWideForend = !isRight && !isVerticalGrip &&
                (grip == WeaponGripType.TwoHandRifle || grip == WeaponGripType.TwoHandShotgun ||
                 grip == WeaponGripType.TwoHandSksWood || grip == WeaponGripType.TwoHandSniperThumbhole);
            bool isFirearmTriggerFinger = isRight &&
                (grip == WeaponGripType.TwoHandRifle || grip == WeaponGripType.TwoHandShotgun ||
                 grip == WeaponGripType.TwoHandSksWood || grip == WeaponGripType.TwoHandSniperThumbhole ||
                 grip == WeaponGripType.OneHandPistol);

            SetFingerCurl(arm.Thumb, thumbCurl * 0.72f, thumbCurl * 1.10f, thumbCurl * 0.80f, thumbAdduct);
            if (isFirearmTriggerFinger)
            {
                // Natural trigger-hook bend: MCP moderately flexed to clear receiver, PIP/DIP curled neatly onto trigger.
                SetFingerCurl(arm.Index, indexCurl * 0.72f, indexCurl * 1.08f, indexCurl * 0.74f, 0f);
            }
            else if (isWideForend)
            {
                SetFingerCurl(arm.Index, indexCurl * 0.96f, indexCurl * 0.56f, indexCurl * 0.40f, 0f);
            }
            else
            {
                SetFingerCurl(arm.Index, indexCurl * 0.96f, indexCurl * 0.68f, indexCurl * 0.48f, 0f);
            }

            if (isWideForend)
            {
                SetFingerCurl(arm.Middle, middleCurl * 0.96f, middleCurl * 0.58f, middleCurl * 0.42f, 0f);
                SetFingerCurl(arm.Ring, ringCurl * 0.98f, ringCurl * 0.60f, ringCurl * 0.44f, 0f);
                SetFingerCurl(arm.Pinky, pinkyCurl * 1.00f, pinkyCurl * 0.62f, pinkyCurl * 0.46f, 0f);
            }
            else
            {
                SetFingerCurl(arm.Middle, middleCurl * 0.98f, middleCurl * 0.70f, middleCurl * 0.50f, 0f);
                SetFingerCurl(arm.Ring, ringCurl * 1.00f, ringCurl * 0.72f, ringCurl * 0.52f, 0f);
                SetFingerCurl(arm.Pinky, pinkyCurl * 1.02f, pinkyCurl * 0.74f, pinkyCurl * 0.54f, 0f);
            }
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
            arm.BindLocalShoulderPos = arm.Shoulder != null ? arm.Shoulder.localPosition : Vector3.zero;
            arm.BindLocalUpper = arm.UpperArm.localRotation;
            arm.BindLocalFore = arm.ForeArm.localRotation;
            arm.BindLocalHand = arm.Hand.localRotation;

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
