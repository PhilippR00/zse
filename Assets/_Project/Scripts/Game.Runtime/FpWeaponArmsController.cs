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
        private WeaponGripType _activeGripType = WeaponGripType.TwoHandRifle;
        private float _lastAdsBlend01;
        private bool _armsVisible;
        private bool _initialized;

        public bool HasValidRig => _initialized && _armsInstance != null && _rightArm.IsValid && _leftArm.IsValid;
        public bool IsArmsVisible => _armsVisible && _armsInstance != null && _armsInstance.activeInHierarchy;
        public WeaponGripType ActiveGripType => _activeGripType;
        public GameObject ArmsInstance => _armsInstance;
        public Vector3 RightHandWorldPosition => _rightArm.Hand != null ? _rightArm.Hand.position : transform.position;
        public Vector3 LeftHandWorldPosition => _leftArm.Hand != null ? _leftArm.Hand.position : transform.position;
        public Vector3 RightPalmWorldPosition => ComputePalmWorldPosition(_rightArm);
        public Vector3 LeftPalmWorldPosition => ComputePalmWorldPosition(_leftArm);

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
                return;
            }

            EnsureInitialized();
            if (!HasValidRig)
            {
                return;
            }

            _anchorGripR = FindDescendant(activeWeaponGo.transform, "Anchor_Grip_R");
            _anchorGripL = FindDescendant(activeWeaponGo.transform, "Anchor_Grip_L");
            _activeGripType = visualEntry.GripType;

            bool hasPrimaryGrip = _anchorGripR != null;
            SetArmsVisible(hasPrimaryGrip);
            if (hasPrimaryGrip)
            {
                ApplyFingerPoses(_rightArm, _activeGripType, isRight: true);
                ApplyFingerPoses(_leftArm, _activeGripType, isRight: false);
                SolveArmsNow(_lastAdsBlend01);
            }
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

            // 1. Compute exact wrist target positions & anatomical palm orientations from weapon anchors
            ComputeDesiredHandFrame(_anchorGripR, _activeGripType, isRight: true, _rightArm.PalmLength,
                out Vector3 rWristWorld, out Vector3 rFwd, out Vector3 rPalm);

            bool hasLeftGrip = _anchorGripL != null;
            Vector3 lWristWorld;
            Vector3 lFwd;
            Vector3 lPalm;
            if (hasLeftGrip)
            {
                ComputeDesiredHandFrame(_anchorGripL, _activeGripType, isRight: false, _leftArm.PalmLength,
                    out lWristWorld, out lFwd, out lPalm);
            }
            else
            {
                lWristWorld = camSpace.TransformPoint(new Vector3(-0.36f, -0.68f, -0.05f));
                lFwd = camSpace.forward;
                lPalm = camSpace.right;
            }

            // 2. Dynamic shooter-stance torso positioning so BOTH hands stay comfortably within arm reach
            //    in Hip AND ADS on every weapon (from 0.21m Pistol to 0.96m 12G Shotgun).
            Vector3 rCam = camSpace.InverseTransformPoint(rWristWorld);
            Vector3 lCam = camSpace.InverseTransformPoint(lWristWorld);

            float stanceBack = Mathf.Lerp(0.32f, 0.29f, _lastAdsBlend01);
            float stanceDrop = Mathf.Lerp(0.24f, 0.22f, _lastAdsBlend01);

            Vector3 desShoulderR = rCam + new Vector3(0.16f, -stanceDrop, -stanceBack);
            Vector3 desShoulderL = hasLeftGrip
                ? (lCam + new Vector3(-0.24f, -stanceDrop, -stanceBack))
                : (desShoulderR + new Vector3(-0.386f, 0.0f, 0.02f));

            // Keep both shoulder sleeve roots safely below the bottom camera frustum edge so open sleeve cuts NEVER appear on screen
            float avgShoulderY = Mathf.Min(-0.30f, 0.5f * (desShoulderR.y + desShoulderL.y));
            desShoulderR.y = avgShoulderY;
            desShoulderL.y = avgShoulderY;
            desShoulderR.z = Mathf.Min(desShoulderR.z, 0.04f);
            desShoulderL.z = Mathf.Min(desShoulderL.z, 0.06f);

            Vector3 torsoMid = 0.5f * (desShoulderR + desShoulderL);
            float dx = Mathf.Max(0.18f, desShoulderR.x - desShoulderL.x);
            float dz = desShoulderL.z - desShoulderR.z;
            float bladedYawDeg = Mathf.Clamp(Mathf.Atan2(dz, dx) * Mathf.Rad2Deg, -36f, 36f);

            _armsInstance.transform.localPosition = torsoMid;
            _armsInstance.transform.localRotation = Quaternion.Euler(0f, bladedYawDeg, 0f);

            // Safety reach guard: if either shoulder is still near max reach (e.g. long shotgun forend),
            // nudge torso root slightly forward (keeping Y low!) so hands NEVER detach and shoulders stay off-screen.
            EnsureWithinReach(_rightArm, rWristWorld, hasLeftGrip ? _leftArm : default, hasLeftGrip ? lWristWorld : Vector3.zero, hasLeftGrip);

            // 3. Analytical 2-Bone IK for Right & Left arms with natural below-outward elbow poles
            Vector3 rightPoleWorld = camSpace.TransformPoint(rCam + new Vector3(0.28f, -0.36f, -0.18f));
            SolveTwoBoneArm(ref _rightArm, rWristWorld, rFwd, rPalm, rightPoleWorld);

            if (hasLeftGrip)
            {
                Vector3 leftPoleWorld = camSpace.TransformPoint(lCam + new Vector3(-0.36f, -0.34f, -0.16f));
                SolveTwoBoneArm(ref _leftArm, lWristWorld, lFwd, lPalm, leftPoleWorld);
            }
            else
            {
                Vector3 leftPoleWorld = camSpace.TransformPoint(new Vector3(-0.48f, -0.72f, -0.18f));
                SolveTwoBoneArm(ref _leftArm, lWristWorld, lFwd, lPalm, leftPoleWorld);
            }
        }

        private void EnsureWithinReach(
            ArmRigBones rightArm,
            Vector3 rTargetWorld,
            ArmRigBones leftArm,
            Vector3 lTargetWorld,
            bool checkLeft)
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
                _armsInstance.transform.position += nudgeWorld;
            }
        }

        private static void ComputeDesiredHandFrame(
            Transform anchor,
            WeaponGripType gripType,
            bool isRight,
            float palmLength,
            out Vector3 wristWorldPos,
            out Vector3 desiredFingerFwdWorld,
            out Vector3 desiredPalmWorld)
        {
            Vector3 wFwd = anchor.forward;
            Vector3 wRight = anchor.right;
            Vector3 wUp = anchor.up;

            // Exact wrist->palm center distance derived from the real rig's wrist-to-knuckle length
            float palmFwdOffset = Mathf.Clamp(palmLength * 0.62f, 0.052f, 0.078f);
            float palmDepthOffset = 0.002f;

            if (isRight)
            {
                if (gripType == WeaponGripType.TwoHandMelee || gripType == WeaponGripType.OneHandMelee)
                {
                    // Right hand wraps firmly around melee handle: palm flush on -X side, fingers wrap forward
                    desiredFingerFwdWorld = (wFwd * 0.97f - wUp * 0.18f).normalized;
                    desiredPalmWorld = (-wRight).normalized;
                    palmDepthOffset = 0.002f;
                }
                else
                {
                    // Right hand hugs pistol grip / stock wrist flush (zero side air gap!)
                    desiredFingerFwdWorld = (wFwd * 0.94f - wUp * 0.30f).normalized;
                    desiredPalmWorld = (-wRight).normalized;
                    palmDepthOffset = 0.000f;
                }
            }
            else
            {
                if (gripType == WeaponGripType.TwoHandMelee)
                {
                    // Left hand grips upper FireAxe shaft flush from left side: palm faces +X, fingers forward
                    desiredFingerFwdWorld = (wFwd * 0.96f + wUp * 0.22f).normalized;
                    desiredPalmWorld = (wRight).normalized;
                    palmDepthOffset = 0.002f;
                }
                else if (gripType == WeaponGripType.OneHandPistol)
                {
                    // Two-handed modern combat pistol grip: left support hand cups flush around front-left of grip
                    desiredFingerFwdWorld = (wFwd * 0.72f + wRight * 0.66f - wUp * 0.18f).normalized;
                    desiredPalmWorld = (wRight * 0.80f - wFwd * 0.58f + wUp * 0.12f).normalized;
                    palmDepthOffset = 0.006f;
                }
                else
                {
                    // TwoHandRifle / TwoHandShotgun: left hand visibly clamps left-bottom of forend/pump
                    desiredFingerFwdWorld = (wFwd * 0.76f + wRight * 0.58f + wUp * 0.28f).normalized;
                    desiredPalmWorld = (wUp * 0.72f + wRight * 0.69f).normalized;
                    palmDepthOffset = 0.004f;
                }
            }

            // Place wrist so the ACTUAL PALM CENTER seats dead-on anchor.position (zero floating!)
            wristWorldPos = anchor.position
                - (desiredFingerFwdWorld * palmFwdOffset)
                - (desiredPalmWorld * palmDepthOffset);
        }

        private Vector3 ComputePalmWorldPosition(ArmRigBones arm)
        {
            if (!arm.IsValid || arm.Hand == null)
            {
                return transform.position;
            }

            float palmFwdOffset = Mathf.Clamp(arm.PalmLength * 0.62f, 0.052f, 0.078f);
            Vector3 fwd = arm.Hand.TransformDirection(arm.HandForwardLocal).normalized;
            Vector3 palm = arm.Hand.TransformDirection(arm.HandPalmLocal).normalized;
            return arm.Hand.position + (fwd * palmFwdOffset) + (palm * 0.002f);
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

        private static void ApplyFingerPoses(ArmRigBones arm, WeaponGripType grip, bool isRight)
        {
            if (!arm.IsValid) return;

            float indexCurl;
            float middleCurl;
            float thumbCurl;
            switch (grip)
            {
                case WeaponGripType.TwoHandRifle:
                case WeaponGripType.TwoHandShotgun:
                    indexCurl = isRight ? 40f : 62f;   // Trigger finger lightly curved, support hand cradling rail tightly
                    middleCurl = isRight ? 78f : 70f;
                    thumbCurl = isRight ? 36f : 32f;
                    break;
                case WeaponGripType.OneHandPistol:
                    indexCurl = isRight ? 36f : 62f;
                    middleCurl = isRight ? 80f : 72f;
                    thumbCurl = isRight ? 32f : 26f;
                    break;
                case WeaponGripType.TwoHandMelee:
                case WeaponGripType.OneHandMelee:
                default:
                    indexCurl = 82f;
                    middleCurl = 88f;
                    thumbCurl = 52f;
                    break;
            }

            // Keep thumb folded forward/inward along the side of the grip (never flared out horizontally!)
            SetFingerCurl(arm.Thumb, thumbCurl * 1.15f, thumbCurl * 0.95f, thumbCurl * 0.65f);
            SetFingerCurl(arm.Index, indexCurl * 0.82f, indexCurl * 0.90f, indexCurl * 0.62f);
            SetFingerCurl(arm.Middle, middleCurl * 0.88f, middleCurl * 0.95f, middleCurl * 0.72f);
            SetFingerCurl(arm.Ring, middleCurl * 0.90f, middleCurl * 0.96f, middleCurl * 0.74f);
            SetFingerCurl(arm.Pinky, middleCurl * 0.92f, middleCurl * 0.96f, middleCurl * 0.76f);
        }

        private static void SetFingerCurl(FingerChain chain, float deg1, float deg2, float deg3)
        {
            if (chain.Phalanx1 != null)
            {
                chain.Phalanx1.localRotation = chain.Bind1 * Quaternion.AngleAxis(deg1, chain.CurlAxisLocal1);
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
            Transform thumb1 = FindDescendant(root, $"mixamorig:{side}HandThumb1");

            arm.PalmLength = mid1 != null
                ? Mathf.Clamp(Vector3.Distance(arm.Hand.position, mid1.position), 0.06f, 0.13f)
                : 0.095f;

            // Exact anatomical hand basis from bind pose: fingerDir (wrist->middle knuckle) & palmNormal (facing palm inward/down)
            Vector3 fingerDirWorld = mid1 != null
                ? (mid1.position - arm.Hand.position).normalized
                : (arm.Hand.position - arm.ForeArm.position).normalized;
            Vector3 thumbSideWorld = (thumb1 != null && mid1 != null)
                ? (thumb1.position - mid1.position).normalized
                : (isRight ? -Vector3.right : Vector3.right);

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

            arm.Thumb = ResolveThumb(root, side, fingerDirWorld, palmNormalWorld);
            arm.Index = ResolveFinger(root, side, "Index", palmNormalWorld);
            arm.Middle = ResolveFinger(root, side, "Middle", palmNormalWorld);
            arm.Ring = ResolveFinger(root, side, "Ring", palmNormalWorld);
            arm.Pinky = ResolveFinger(root, side, "Pinky", palmNormalWorld);

            arm.IsValid = true;
        }

        private static FingerChain ResolveThumb(Transform root, string side, Vector3 fingerDirWorld, Vector3 palmNormalWorld)
        {
            // Thumb curls toward the index knuckle (fingerDir + palmNormal) rather than purely downward,
            // tucking cleanly forward along the pistol slide, rifle grip, or melee shaft!
            Vector3 inwardTarget = (fingerDirWorld * 0.65f + palmNormalWorld * 0.75f).normalized;
            return ResolveFinger(root, side, "Thumb", inwardTarget);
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
    }
}
