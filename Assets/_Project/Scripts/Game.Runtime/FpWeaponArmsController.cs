using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Zero-GC analytical 2-Bone Limb IK + anatomical finger-pose controller for the central
    /// Viktor v2 First-Person Arm-Rig (FP_Viktor_Arms.fbx).
    /// Anchors Viktor's torso/shoulders cleanly in CameraTarget space so left/right sleeves
    /// enter naturally from the player's actual left and right shoulders while gloved hands
    /// lock onto each v2 weapon's Anchor_Grip_R & optional Anchor_Grip_L.
    /// Automatically hides when a legacy v1 weapon (with baked arms) is active.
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
        private bool _armsVisible;
        private bool _initialized;

        public bool HasValidRig => _initialized && _armsInstance != null && _rightArm.IsValid && _leftArm.IsValid;
        public bool IsArmsVisible => _armsVisible && _armsInstance != null && _armsInstance.activeInHierarchy;
        public WeaponGripType ActiveGripType => _activeGripType;
        public GameObject ArmsInstance => _armsInstance;
        public Vector3 RightHandWorldPosition => _rightArm.Hand != null ? _rightArm.Hand.position : transform.position;
        public Vector3 LeftHandWorldPosition => _leftArm.Hand != null ? _leftArm.Hand.position : transform.position;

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

            // Parent to CameraTarget (transform.parent) when available so shoulders stay anchored to the player's chest
            // instead of sliding sideways with WeaponPivot during hip/ADS transitions.
            Transform shoulderParent = transform.parent != null ? transform.parent : transform;
            _armsInstance = Instantiate(prefab, shoulderParent, worldPositionStays: false);
            _armsInstance.name = "FP_Viktor_Arms_Instance";
            _armsInstance.transform.localPosition = new Vector3(0.0f, -0.25f, -0.10f);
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
                SolveArmsNow();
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

            SolveArmsNow();
        }

        public void SolveArmsNow()
        {
            if (!HasValidRig || _anchorGripR == null)
            {
                return;
            }

            Transform camSpace = _armsInstance.transform.parent != null ? _armsInstance.transform.parent : transform;

            // Keep shoulders naturally anchored to player torso in CameraTarget space
            Vector3 shoulderOriginCamLocal = _activeGripType == WeaponGripType.TwoHandMelee
                ? new Vector3(0.02f, -0.26f, -0.06f)
                : new Vector3(0.00f, -0.25f, -0.10f);
            _armsInstance.transform.localPosition = shoulderOriginCamLocal;
            _armsInstance.transform.localRotation = Quaternion.identity;

            // Compute anatomically natural wrist targets + palm normals from weapon grip anchors
            ComputeDesiredHandFrame(_anchorGripR, _activeGripType, isRight: true, out Vector3 rPos, out Vector3 rFwd, out Vector3 rPalm);
            Vector3 rightPoleWorld = camSpace.TransformPoint(new Vector3(0.46f, -0.52f, 0.04f));
            SolveTwoBoneArm(ref _rightArm, rPos, rFwd, rPalm, rightPoleWorld);

            if (_anchorGripL != null)
            {
                ComputeDesiredHandFrame(_anchorGripL, _activeGripType, isRight: false, out Vector3 lPos, out Vector3 lFwd, out Vector3 lPalm);
                Vector3 leftPoleWorld = camSpace.TransformPoint(new Vector3(-0.46f, -0.54f, 0.14f));
                SolveTwoBoneArm(ref _leftArm, lPos, lFwd, lPalm, leftPoleWorld);
            }
            else
            {
                Vector3 tuckedPos = camSpace.TransformPoint(new Vector3(-0.28f, -0.56f, 0.02f));
                Vector3 leftPoleWorld = camSpace.TransformPoint(new Vector3(-0.48f, -0.58f, -0.12f));
                SolveTwoBoneArm(ref _leftArm, tuckedPos, camSpace.forward, camSpace.right, leftPoleWorld);
            }
        }

        private static void ComputeDesiredHandFrame(
            Transform anchor,
            WeaponGripType gripType,
            bool isRight,
            out Vector3 wristWorldPos,
            out Vector3 desiredFingerFwdWorld,
            out Vector3 desiredPalmWorld)
        {
            Vector3 wFwd = anchor.forward;
            Vector3 wRight = anchor.right;
            Vector3 wUp = anchor.up;

            if (isRight)
            {
                if (gripType == WeaponGripType.TwoHandMelee || gripType == WeaponGripType.OneHandMelee)
                {
                    // Right hand wraps around lower axe haft from the right side: palm faces -X (into haft), fingers forward
                    desiredFingerFwdWorld = (wFwd * 0.96f - wUp * 0.25f).normalized;
                    desiredPalmWorld = (-wRight).normalized;
                    wristWorldPos = anchor.position + wRight * 0.022f - wFwd * 0.045f - wUp * 0.015f;
                }
                else
                {
                    // Right hand on pistol grip: palm faces -X (left into grip), fingers wrap forward-down onto grip/trigger
                    desiredFingerFwdWorld = (wFwd * 0.94f - wUp * 0.32f).normalized;
                    desiredPalmWorld = (-wRight).normalized;
                    wristWorldPos = anchor.position + wRight * 0.020f - wFwd * 0.052f - wUp * 0.008f;
                }
            }
            else
            {
                if (gripType == WeaponGripType.TwoHandMelee)
                {
                    // Left hand grips mid-shaft from the left side: palm faces +X (into haft), fingers wrap forward around wood
                    desiredFingerFwdWorld = (wFwd * 0.95f + wUp * 0.24f).normalized;
                    desiredPalmWorld = (wRight).normalized;
                    wristWorldPos = anchor.position - wRight * 0.024f - wFwd * 0.048f - wUp * 0.012f;
                }
                else
                {
                    // Left hand cradles Carbine/Shotgun forend flush from underneath-left: palm faces UP-RIGHT into handguard
                    desiredFingerFwdWorld = (wRight * 0.55f + wFwd * 0.80f + wUp * 0.22f).normalized;
                    desiredPalmWorld = (wUp * 0.84f + wRight * 0.54f).normalized;
                    wristWorldPos = anchor.position - wRight * 0.012f - wUp * 0.020f - wFwd * 0.024f;
                }
            }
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
                    indexCurl = isRight ? 38f : 56f;   // Trigger finger lightly curved, support hand cradling rail tightly
                    middleCurl = isRight ? 74f : 64f;
                    thumbCurl = isRight ? 34f : 28f;
                    break;
                case WeaponGripType.OneHandPistol:
                    indexCurl = isRight ? 34f : 54f;
                    middleCurl = isRight ? 76f : 60f;
                    thumbCurl = isRight ? 30f : 24f;
                    break;
                case WeaponGripType.TwoHandMelee:
                case WeaponGripType.OneHandMelee:
                default:
                    indexCurl = 78f;
                    middleCurl = 84f;
                    thumbCurl = 48f;
                    break;
            }

            SetFingerCurl(arm.Thumb, thumbCurl * 0.65f, thumbCurl * 0.75f, thumbCurl * 0.55f);
            SetFingerCurl(arm.Index, indexCurl * 0.75f, indexCurl * 0.85f, indexCurl * 0.55f);
            SetFingerCurl(arm.Middle, middleCurl * 0.82f, middleCurl * 0.90f, middleCurl * 0.65f);
            SetFingerCurl(arm.Ring, middleCurl * 0.85f, middleCurl * 0.92f, middleCurl * 0.68f);
            SetFingerCurl(arm.Pinky, middleCurl * 0.88f, middleCurl * 0.92f, middleCurl * 0.70f);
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

            arm.Thumb = ResolveFinger(root, side, "Thumb", palmNormalWorld);
            arm.Index = ResolveFinger(root, side, "Index", palmNormalWorld);
            arm.Middle = ResolveFinger(root, side, "Middle", palmNormalWorld);
            arm.Ring = ResolveFinger(root, side, "Ring", palmNormalWorld);
            arm.Pinky = ResolveFinger(root, side, "Pinky", palmNormalWorld);

            arm.IsValid = true;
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
                if (r is SkinnedMeshRenderer smr)
                {
                    smr.updateWhenOffscreen = true;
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
