using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Zero-GC analytical 2-Bone Limb IK + deterministic finger-pose controller for the central
    /// Viktor v2 First-Person Arm-Rig (FP_Viktor_Arms.fbx).
    /// Docks Viktor's gloved hands cleanly onto each v2 weapon's Anchor_Grip_R & optional Anchor_Grip_L
    /// while preserving full mixamo_unity bone hierarchy for future reload/inspect animation clips.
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
            public Vector3 HandUpLocal;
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

            _armsInstance = Instantiate(prefab, transform, worldPositionStays: false);
            _armsInstance.name = "FP_Viktor_Arms_Instance";
            // Position shoulder base cleanly behind and below the weapon pivot (camera-relative shoulder anchor)
            _armsInstance.transform.localPosition = new Vector3(-0.08f, -0.22f, -0.34f);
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

            // Place shoulder root deterministically relative to weapon pivot so elbows fall naturally below view
            Vector3 shoulderOriginLocal = _activeGripType == WeaponGripType.TwoHandMelee
                ? new Vector3(-0.10f, -0.24f, -0.30f)
                : new Vector3(-0.04f, -0.21f, -0.32f);
            _armsInstance.transform.localPosition = shoulderOriginLocal;
            _armsInstance.transform.localRotation = Quaternion.identity;

            // Right arm: always solves to Anchor_Grip_R with natural elbow-down-right pole
            Vector3 rightPoleWorld = transform.TransformPoint(new Vector3(0.32f, -0.46f, -0.08f));
            SolveTwoBoneArm(ref _rightArm, _anchorGripR.position, _anchorGripR.rotation, rightPoleWorld, isRight: true);

            // Left arm: solves to Anchor_Grip_L if present, otherwise tucks cleanly below camera view
            if (_anchorGripL != null)
            {
                Vector3 leftPoleWorld = transform.TransformPoint(new Vector3(-0.34f, -0.48f, -0.02f));
                SolveTwoBoneArm(ref _leftArm, _anchorGripL.position, _anchorGripL.rotation, leftPoleWorld, isRight: false);
            }
            else
            {
                Vector3 tuckedTarget = transform.TransformPoint(new Vector3(-0.36f, -0.58f, -0.18f));
                Vector3 leftPoleWorld = transform.TransformPoint(new Vector3(-0.42f, -0.62f, -0.30f));
                SolveTwoBoneArm(ref _leftArm, tuckedTarget, transform.rotation, leftPoleWorld, isRight: false);
            }
        }

        /// <summary>
        /// Zero-GC analytical law-of-cosines 2-Bone IK solver for UpperArm -> ForeArm -> Hand.
        /// </summary>
        private static void SolveTwoBoneArm(
            ref ArmRigBones arm,
            Vector3 targetPosWorld,
            Quaternion targetRotWorld,
            Vector3 polePosWorld,
            bool isRight)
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

            // Align Hand wrist naturally to the grip anchor while preventing extreme twist
            Vector3 desiredHandFwd = targetRotWorld * Vector3.forward;
            Vector3 desiredHandUp = targetRotWorld * (isRight ? Vector3.up : Vector3.right);
            if (desiredHandFwd.sqrMagnitude > 1e-5f && desiredHandUp.sqrMagnitude > 1e-5f)
            {
                Vector3 curFwd = arm.Hand.TransformDirection(arm.HandForwardLocal).normalized;
                Vector3 curUp = arm.Hand.TransformDirection(arm.HandUpLocal).normalized;
                Quaternion curBasis = Quaternion.LookRotation(curFwd, curUp);
                Quaternion targetBasis = Quaternion.LookRotation(desiredHandFwd.normalized, desiredHandUp.normalized);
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
                    bone.rotation = Quaternion.AngleAxis(rollAngle * 0.35f, desiredWorldDir) * bone.rotation;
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
                    indexCurl = isRight ? 36f : 42f;   // Trigger finger lightly curved, support fingers cradling forend
                    middleCurl = isRight ? 68f : 48f;
                    thumbCurl = isRight ? 30f : 22f;
                    break;
                case WeaponGripType.OneHandPistol:
                    indexCurl = isRight ? 34f : 52f;
                    middleCurl = isRight ? 72f : 56f;
                    thumbCurl = isRight ? 26f : 18f;
                    break;
                case WeaponGripType.TwoHandMelee:
                case WeaponGripType.OneHandMelee:
                default:
                    indexCurl = 72f;
                    middleCurl = 78f;
                    thumbCurl = 42f;
                    break;
            }

            float sgn = isRight ? -1f : 1f;
            SetFingerCurl(arm.Thumb, new Vector3(thumbCurl * 0.6f, sgn * 18f, thumbCurl * 0.4f), thumbCurl * 0.7f, thumbCurl * 0.5f);
            SetFingerCurl(arm.Index, new Vector3(0f, 0f, sgn * indexCurl * 0.75f), sgn * indexCurl * 0.85f, sgn * indexCurl * 0.55f);
            SetFingerCurl(arm.Middle, new Vector3(0f, 0f, sgn * middleCurl * 0.85f), sgn * middleCurl * 0.90f, sgn * middleCurl * 0.65f);
            SetFingerCurl(arm.Ring, new Vector3(0f, 0f, sgn * middleCurl * 0.88f), sgn * middleCurl * 0.92f, sgn * middleCurl * 0.68f);
            SetFingerCurl(arm.Pinky, new Vector3(0f, 0f, sgn * middleCurl * 0.90f), sgn * middleCurl * 0.92f, sgn * middleCurl * 0.70f);
        }

        private static void SetFingerCurl(FingerChain chain, Vector3 euler1, float z2, float z3)
        {
            if (chain.Phalanx1 != null) chain.Phalanx1.localRotation = chain.Bind1 * Quaternion.Euler(euler1);
            if (chain.Phalanx2 != null) chain.Phalanx2.localRotation = chain.Bind2 * Quaternion.Euler(0f, 0f, z2);
            if (chain.Phalanx3 != null) chain.Phalanx3.localRotation = chain.Bind3 * Quaternion.Euler(0f, 0f, z3);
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

            arm.Thumb = ResolveFinger(root, side, "Thumb");
            arm.Index = ResolveFinger(root, side, "Index");
            arm.Middle = ResolveFinger(root, side, "Middle");
            arm.Ring = ResolveFinger(root, side, "Ring");
            arm.Pinky = ResolveFinger(root, side, "Pinky");

            // Compute Hand forward local axis pointing from wrist toward middle knuckle
            if (arm.Middle.Phalanx1 != null)
            {
                Vector3 toKnuckle = (arm.Middle.Phalanx1.position - arm.Hand.position).normalized;
                arm.HandForwardLocal = arm.Hand.InverseTransformDirection(toKnuckle).normalized;
            }
            else
            {
                arm.HandForwardLocal = Vector3.up;
            }

            arm.HandUpLocal = arm.Hand.InverseTransformDirection(Vector3.up).normalized;
            if (Mathf.Abs(Vector3.Dot(arm.HandForwardLocal, arm.HandUpLocal)) > 0.92f)
            {
                arm.HandUpLocal = arm.Hand.InverseTransformDirection(Vector3.forward).normalized;
            }

            arm.IsValid = true;
        }

        private static FingerChain ResolveFinger(Transform root, string side, string fingerName)
        {
            var chain = new FingerChain
            {
                Phalanx1 = FindDescendant(root, $"mixamorig:{side}Hand{fingerName}1"),
                Phalanx2 = FindDescendant(root, $"mixamorig:{side}Hand{fingerName}2"),
                Phalanx3 = FindDescendant(root, $"mixamorig:{side}Hand{fingerName}3")
            };
            if (chain.Phalanx1 != null) chain.Bind1 = chain.Phalanx1.localRotation;
            if (chain.Phalanx2 != null) chain.Bind2 = chain.Phalanx2.localRotation;
            if (chain.Phalanx3 != null) chain.Bind3 = chain.Phalanx3.localRotation;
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
