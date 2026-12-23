using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Regression tests for GitHub Issue #93 (melee_fire_axe / WP_FireAxe_Hero first-person pose):
    /// 1. WeaponVisualCatalog.Shared, WeaponVisualCatalog.Default(), and WP_FireAxe_Hero.prefab
    ///    stay strictly synchronized on the natural right-side ready stance &amp; hand IK offsets.
    /// 2. Right-side framing keeps the crosshair (0.5, 0.5) unobstructed with cutting edge forward-left.
    /// 3. Realistic two-hand grip spacing along the shaft with zero arm crossing (R right/above L).
    /// 4. Anatomical wrist-bend angles (R &lt;= 35 deg, L &lt;= 50 deg), elbow ordering, and palm lock.
    /// 5. Stateless bind-pose stability across repeated solves / frames (no incremental twist drift).
    /// 6. Shoulder bones stay outside camera viewport across VFOV 68/90/110 and 16:9 / 21:9.
    /// </summary>
    [TestFixture]
    public sealed class FireAxePosePlayModeTests
    {
        private const string FireAxeId = "melee_fire_axe";
        private const float MaxPalmErrorMeters = 0.035f;
        private const float MinHandBoneClearanceMeters = 0.022f;
        private const float MaxRightWristBendDeg = 35f;
        private const float MaxLeftWristBendDeg = 50f;
        private const float MaxTorsoLocalZ = 0.035f;
        private const float MaxTorsoLocalY = -0.335f;

        [Test]
        public void FireAxe_CatalogDefaultAndHeroPrefab_AreSynced()
        {
            WeaponVisualCatalog.ClearCache();
            WeaponVisualCatalog shared = WeaponVisualCatalog.Shared;
            WeaponVisualCatalog defaults = WeaponVisualCatalog.Default();

            Assert.That(shared.TryGetWeapon(FireAxeId, out WeaponVisualEntry sharedAxe), Is.True,
                "WeaponVisualCatalog.Shared must contain melee_fire_axe.");
            Assert.That(defaults.TryGetWeapon(FireAxeId, out WeaponVisualEntry defaultAxe), Is.True,
                "WeaponVisualCatalog.Default() must contain melee_fire_axe.");

            Assert.That(sharedAxe.GripType, Is.EqualTo(WeaponGripType.TwoHandMelee));
            AssertVec3Equal(sharedAxe.FpChildPos, defaultAxe.FpChildPos, "FpChildPos");
            AssertVec3Equal(sharedAxe.FpChildEuler, defaultAxe.FpChildEuler, "FpChildEuler");
            Assert.That(sharedAxe.FpChildScale, Is.EqualTo(defaultAxe.FpChildScale).Within(0.0001f));
            AssertVec3Equal(sharedAxe.MeleeSwingEndEuler, defaultAxe.MeleeSwingEndEuler, "MeleeSwingEndEuler");
            Assert.That(sharedAxe.MeleeSwingLateralAmp, Is.EqualTo(defaultAxe.MeleeSwingLateralAmp).Within(0.0001f));
            AssertVec3Equal(sharedAxe.FpRightPalmOffset, defaultAxe.FpRightPalmOffset, "FpRightPalmOffset");
            AssertVec3Equal(sharedAxe.FpRightHandEulerOffset, defaultAxe.FpRightHandEulerOffset, "FpRightHandEulerOffset");
            AssertVec3Equal(sharedAxe.FpLeftPalmOffset, defaultAxe.FpLeftPalmOffset, "FpLeftPalmOffset");
            AssertVec3Equal(sharedAxe.FpLeftHandEulerOffset, defaultAxe.FpLeftHandEulerOffset, "FpLeftHandEulerOffset");
            AssertVec3Equal(sharedAxe.FpRightElbowPoleOffset, defaultAxe.FpRightElbowPoleOffset, "FpRightElbowPoleOffset");
            AssertVec3Equal(sharedAxe.FpLeftElbowPoleOffset, defaultAxe.FpLeftElbowPoleOffset, "FpLeftElbowPoleOffset");
            AssertFloatArrayEqual(sharedAxe.FpRightFingerCurls, defaultAxe.FpRightFingerCurls, "FpRightFingerCurls");
            AssertFloatArrayEqual(sharedAxe.FpLeftFingerCurls, defaultAxe.FpLeftFingerCurls, "FpLeftFingerCurls");
            Assert.That(sharedAxe.FpRightThumbAdduction, Is.EqualTo(defaultAxe.FpRightThumbAdduction).Within(0.001f));
            Assert.That(sharedAxe.FpLeftThumbAdduction, Is.EqualTo(defaultAxe.FpLeftThumbAdduction).Within(0.001f));

            GameObject heroPrefab = Resources.Load<GameObject>(sharedAxe.FirstPersonResourcePath);
            Assert.That(heroPrefab, Is.Not.Null,
                $"Could not load prefab at Resources/{sharedAxe.FirstPersonResourcePath}.");
            Assert.That(heroPrefab.transform.childCount, Is.GreaterThanOrEqualTo(1),
                "WP_FireAxe_Hero must have a weapon model child.");

            Transform model = heroPrefab.transform.GetChild(0);
            AssertVec3Equal(model.localPosition, sharedAxe.FpChildPos, "WP_FireAxe_Hero_Model.localPosition", 0.0005f);
            Assert.That(Quaternion.Angle(model.localRotation, Quaternion.Euler(sharedAxe.FpChildEuler)),
                Is.LessThanOrEqualTo(0.05f),
                $"WP_FireAxe_Hero_Model.localRotation ({model.localRotation.eulerAngles}) out of sync with FpChildEuler ({sharedAxe.FpChildEuler}).");
            AssertVec3Equal(model.localScale, Vector3.one * sharedAxe.FpChildScale, "WP_FireAxe_Hero_Model.localScale", 0.0005f);
        }

        [UnityTest]
        public IEnumerator FireAxe_FirstPersonPose_HasNaturalStanceErgonomicGripsAndBindPoseStability()
        {
            WeaponVisualCatalog.ClearCache();
            Assert.That(WeaponVisualCatalog.Shared.TryGetWeapon(FireAxeId, out WeaponVisualEntry axeEntry), Is.True);

            GameObject heroPrefab = Resources.Load<GameObject>(axeEntry.FirstPersonResourcePath);
            Assert.That(heroPrefab, Is.Not.Null,
                $"Could not load prefab at Resources/{axeEntry.FirstPersonResourcePath}.");

            GameObject camTargetGo = new GameObject("FireAxePoseTest_CameraTarget");
            GameObject axeGo = null;
            try
            {
                camTargetGo.transform.position = Vector3.zero;
                camTargetGo.transform.rotation = Quaternion.identity;

                Camera cam = camTargetGo.AddComponent<Camera>();
                cam.nearClipPlane = 0.02f;
                cam.farClipPlane = 60f;
                cam.fieldOfView = 68f;
                cam.aspect = 16f / 9f;

                GameObject pivotGo = new GameObject("WeaponPivot");
                pivotGo.transform.SetParent(camTargetGo.transform, worldPositionStays: false);
                pivotGo.transform.localPosition = new Vector3(0.32f, -0.28f, 0.44f);
                pivotGo.transform.localRotation = Quaternion.identity;
                pivotGo.transform.localScale = Vector3.one;

                axeGo = UnityEngine.Object.Instantiate(heroPrefab, pivotGo.transform, worldPositionStays: false);
                axeGo.name = "DynamicMelee_melee_fire_axe";

                FpWeaponArmsController arms = pivotGo.AddComponent<FpWeaponArmsController>();
                arms.BindToWeapon(axeGo, axeEntry);
                yield return null;

                Assert.That(arms.HasValidRig, Is.True, "FP_Viktor_Arms rig must initialize cleanly.");
                Assert.That(arms.IsArmsVisible, Is.True, "FP_Viktor_Arms must be visible for melee_fire_axe.");
                Assert.That(arms.HasLeftGripAnchor, Is.True, "WP_FireAxe_Hero must expose Anchor_Grip_L.");

                Transform model = axeGo.transform.GetChild(0);
                Transform gripR = FindDescendant(axeGo.transform, "Anchor_Grip_R");
                Transform gripL = FindDescendant(axeGo.transform, "Anchor_Grip_L");
                Assert.That(gripR, Is.Not.Null, "WP_FireAxe_Hero must expose Anchor_Grip_R.");
                Assert.That(gripL, Is.Not.Null, "WP_FireAxe_Hero must expose Anchor_Grip_L.");

                Transform rArm = FindDescendant(arms.ArmsInstance.transform, "mixamorig:RightArm");
                Transform rFore = FindDescendant(arms.ArmsInstance.transform, "mixamorig:RightForeArm");
                Transform rHand = FindDescendant(arms.ArmsInstance.transform, "mixamorig:RightHand");
                Transform rMid1 = FindDescendant(arms.ArmsInstance.transform, "mixamorig:RightHandMiddle1");
                Transform lArm = FindDescendant(arms.ArmsInstance.transform, "mixamorig:LeftArm");
                Transform lFore = FindDescendant(arms.ArmsInstance.transform, "mixamorig:LeftForeArm");
                Transform lHand = FindDescendant(arms.ArmsInstance.transform, "mixamorig:LeftHand");
                Transform lMid1 = FindDescendant(arms.ArmsInstance.transform, "mixamorig:LeftHandMiddle1");
                Assert.That(rArm != null && rFore != null && rHand != null && rMid1 != null, Is.True,
                    "Missing required right-arm Mixamo bones.");
                Assert.That(lArm != null && lFore != null && lHand != null && lMid1 != null, Is.True,
                    "Missing required left-arm Mixamo bones.");

                arms.SolveArmsNow(0f);

                // 1. Realistic hand span along the shaft
                float gripSpacing = Vector3.Distance(gripR.position, gripL.position);
                Assert.That(gripSpacing, Is.InRange(0.22f, 0.30f),
                    $"Expected ergonomic 2H fire-axe grip spacing (0.22-0.30m), got {gripSpacing:F3}m.");

                // 2. Non-crossed "/" ready stance on right side of screen, cutting edge forward-left
                Vector3 rGripCam = camTargetGo.transform.InverseTransformPoint(gripR.position);
                Vector3 lGripCam = camTargetGo.transform.InverseTransformPoint(gripL.position);
                Assert.That(rGripCam.x, Is.GreaterThan(lGripCam.x + 0.05f),
                    $"Issue #93: right hand must sit right of left hand to avoid arm crossing (rX={rGripCam.x:F3}, lX={lGripCam.x:F3}).");
                Assert.That(rGripCam.y, Is.GreaterThan(lGripCam.y + 0.14f),
                    $"Right lead hand must sit higher along the shaft than left support hand (rY={rGripCam.y:F3}, lY={lGripCam.y:F3}).");

                Vector3 shaftDirCam = camTargetGo.transform.InverseTransformDirection(model.up).normalized;
                Vector3 edgeDirCam = camTargetGo.transform.InverseTransformDirection(model.forward).normalized;
                Assert.That(shaftDirCam.x, Is.GreaterThan(0.25f),
                    $"Shaft must lean naturally right ('/'), got shaftDirCam={shaftDirCam}.");
                Assert.That(shaftDirCam.y, Is.GreaterThan(0.65f),
                    $"Shaft must remain predominantly upright, got shaftDirCam={shaftDirCam}.");
                Assert.That(edgeDirCam.z, Is.GreaterThan(0.70f),
                    $"Axe cutting edge must face forward, got edgeDirCam={edgeDirCam}.");
                Assert.That(edgeDirCam.x, Is.LessThan(-0.15f),
                    $"Axe cutting edge should face slightly left toward target, got edgeDirCam={edgeDirCam}.");

                // 3. Crosshair clearance & both hands visible inside 16:9 68 deg VFOV
                Vector3 vpGripL = cam.WorldToViewportPoint(gripL.position);
                Vector3 vpGripR = cam.WorldToViewportPoint(gripR.position);
                Vector3 headWorld = gripR.position + (model.up * (0.40f * axeEntry.FpChildScale));
                Vector3 vpHead = cam.WorldToViewportPoint(headWorld);
                Vector3 buttWorld = gripL.position - (model.up * (0.09f * axeEntry.FpChildScale));
                Vector3 vpButt = cam.WorldToViewportPoint(buttWorld);

                Assert.That(vpGripL.z > 0.25f && vpGripL.x >= 0.45f && vpGripL.x <= 0.72f && vpGripL.y >= 0.10f && vpGripL.y <= 0.35f, Is.True,
                    $"Left support hand must be clearly framed inside lower-right viewport, got vp={vpGripL}.");
                Assert.That(vpGripR.z > 0.25f && vpGripR.x >= 0.56f && vpGripR.x <= 0.80f && vpGripR.y >= 0.30f && vpGripR.y <= 0.55f, Is.True,
                    $"Right lead hand must sit cleanly in mid-right viewport, got vp={vpGripR}.");
                Assert.That(vpHead.z > 0.25f && vpHead.x >= 0.60f && vpHead.x <= 0.88f && vpHead.y >= 0.52f && vpHead.y <= 0.88f, Is.True,
                    $"Axe head must sit cleanly in upper-right viewport clear of crosshair, got vp={vpHead}.");

                float crosshairClearance = DistancePointToSegment2D(
                    new Vector2(0.5f, 0.5f),
                    new Vector2(vpButt.x, vpButt.y),
                    new Vector2(vpHead.x, vpHead.y));
                Assert.That(crosshairClearance, Is.GreaterThanOrEqualTo(0.08f),
                    $"Axe shaft encroached on crosshair (0.5, 0.5); clearance={crosshairClearance:F3}.");

                // 4. Palm lock & hand-bone clearance (#58 parity)
                float rPalmErr = Vector3.Distance(arms.RightPalmWorldPosition, gripR.position);
                float lPalmErr = Vector3.Distance(arms.LeftPalmWorldPosition, gripL.position);
                Assert.That(rPalmErr, Is.LessThanOrEqualTo(MaxPalmErrorMeters),
                    $"Right palm drifted {rPalmErr * 1000f:F1}mm from Anchor_Grip_R.");
                Assert.That(lPalmErr, Is.LessThanOrEqualTo(MaxPalmErrorMeters),
                    $"Left palm drifted {lPalmErr * 1000f:F1}mm from Anchor_Grip_L.");

                Assert.That(Vector3.Distance(arms.RightHandWorldPosition, gripR.position), Is.GreaterThanOrEqualTo(MinHandBoneClearanceMeters));
                Assert.That(Vector3.Distance(arms.LeftHandWorldPosition, gripL.position), Is.GreaterThanOrEqualTo(MinHandBoneClearanceMeters));

                // 5. Anatomical wrist bend & non-crossed elbow geometry (Issue #93 core guard)
                Vector3 rForeDir = (rHand.position - rFore.position).normalized;
                Vector3 rFingerDir = (rMid1.position - rHand.position).normalized;
                float rWristBend = Vector3.Angle(rForeDir, rFingerDir);

                Vector3 lForeDir = (lHand.position - lFore.position).normalized;
                Vector3 lFingerDir = (lMid1.position - lHand.position).normalized;
                float lWristBend = Vector3.Angle(lForeDir, lFingerDir);

                Assert.That(rWristBend, Is.LessThanOrEqualTo(MaxRightWristBendDeg),
                    $"Issue #93: right wrist kink too severe ({rWristBend:F1} deg > {MaxRightWristBendDeg:F0} deg).");
                Assert.That(lWristBend, Is.LessThanOrEqualTo(MaxLeftWristBendDeg),
                    $"Issue #93: left wrist kink too severe ({lWristBend:F1} deg > {MaxLeftWristBendDeg:F0} deg).");

                Vector3 rElbCam = camTargetGo.transform.InverseTransformPoint(rFore.position);
                Vector3 lElbCam = camTargetGo.transform.InverseTransformPoint(lFore.position);
                Vector3 rHandCam = camTargetGo.transform.InverseTransformPoint(rHand.position);
                Vector3 lHandCam = camTargetGo.transform.InverseTransformPoint(lHand.position);
                Assert.That(rElbCam.x, Is.GreaterThan(lElbCam.x + 0.15f),
                    $"Forearms must remain cleanly separated (rElbX={rElbCam.x:F3}, lElbX={lElbCam.x:F3}).");
                Assert.That(rElbCam.y, Is.LessThan(rHandCam.y),
                    $"Right elbow must sit below right wrist (rElbY={rElbCam.y:F3}, rHandY={rHandCam.y:F3}).");
                Assert.That(lElbCam.y, Is.LessThan(lHandCam.y),
                    $"Left elbow must sit below left wrist (lElbY={lElbCam.y:F3}, lHandY={lHandCam.y:F3}).");

                // 6. Shoulder frustum safety across VFOV 68/90/110 & 16:9 / 21:9 (#57 parity)
                float[] fovs = { 68f, 90f, 110f };
                float[] aspects = { 16f / 9f, 21f / 9f };
                for (int fi = 0; fi < fovs.Length; fi++)
                {
                    cam.fieldOfView = fovs[fi];
                    arms.SolveArmsNow(0f);
                    Vector3 torsoLocal = camTargetGo.transform.InverseTransformPoint(arms.ArmsInstance.transform.position);
                    Assert.That(torsoLocal.z, Is.LessThanOrEqualTo(MaxTorsoLocalZ),
                        $"FOV {fovs[fi]:F0}: torso root drifted forward (z={torsoLocal.z:F3}m).");
                    Assert.That(torsoLocal.y, Is.LessThanOrEqualTo(MaxTorsoLocalY),
                        $"FOV {fovs[fi]:F0}: torso root rose too high (y={torsoLocal.y:F3}m).");

                    for (int ai = 0; ai < aspects.Length; ai++)
                    {
                        cam.aspect = aspects[ai];
                        AssertPointOutsideViewport($"FOV {fovs[fi]:F0} aspect {aspects[ai]:F2} RightShoulder", cam, arms.RightShoulderBoneWorldPosition);
                        AssertPointOutsideViewport($"FOV {fovs[fi]:F0} aspect {aspects[ai]:F2} LeftShoulder", cam, arms.LeftShoulderBoneWorldPosition);
                    }
                }

                // 7. Stateless bind-pose constancy over 20 frames (zero incremental twist/roll drift)
                cam.fieldOfView = 68f;
                cam.aspect = 16f / 9f;
                arms.SolveArmsNow(0f);

                Quaternion baseRArm = rArm.localRotation;
                Quaternion baseRFore = rFore.localRotation;
                Quaternion baseRHand = rHand.localRotation;
                Quaternion baseLArm = lArm.localRotation;
                Quaternion baseLFore = lFore.localRotation;
                Quaternion baseLHand = lHand.localRotation;

                for (int frame = 0; frame < 20; frame++)
                {
                    arms.SolveArmsNow(0f);
                    yield return null;
                }

                Assert.That(Quaternion.Angle(baseRArm, rArm.localRotation), Is.LessThanOrEqualTo(0.01f), "RightArm drifted across frames.");
                Assert.That(Quaternion.Angle(baseRFore, rFore.localRotation), Is.LessThanOrEqualTo(0.01f), "RightForeArm drifted across frames.");
                Assert.That(Quaternion.Angle(baseRHand, rHand.localRotation), Is.LessThanOrEqualTo(0.01f), "RightHand drifted across frames.");
                Assert.That(Quaternion.Angle(baseLArm, lArm.localRotation), Is.LessThanOrEqualTo(0.01f), "LeftArm drifted across frames.");
                Assert.That(Quaternion.Angle(baseLFore, lFore.localRotation), Is.LessThanOrEqualTo(0.01f), "LeftForeArm drifted across frames.");
                Assert.That(Quaternion.Angle(baseLHand, lHand.localRotation), Is.LessThanOrEqualTo(0.01f), "LeftHand drifted across frames.");

                // Corrupt bone rotations intentionally to prove stateless bind-pose reset snaps straight back
                rFore.localRotation = Quaternion.Euler(110f, -85f, 140f);
                rHand.localRotation = Quaternion.Euler(-70f, 120f, -95f);
                lFore.localRotation = Quaternion.Euler(-105f, 95f, -135f);
                lHand.localRotation = Quaternion.Euler(65f, -110f, 80f);
                arms.SolveArmsNow(0f);

                Assert.That(Quaternion.Angle(baseRFore, rFore.localRotation), Is.LessThanOrEqualTo(0.05f), "RightForeArm failed stateless bind-pose reset.");
                Assert.That(Quaternion.Angle(baseRHand, rHand.localRotation), Is.LessThanOrEqualTo(0.05f), "RightHand failed stateless bind-pose reset.");
                Assert.That(Quaternion.Angle(baseLFore, lFore.localRotation), Is.LessThanOrEqualTo(0.05f), "LeftForeArm failed stateless bind-pose reset.");
                Assert.That(Quaternion.Angle(baseLHand, lHand.localRotation), Is.LessThanOrEqualTo(0.05f), "LeftHand failed stateless bind-pose reset.");
            }
            finally
            {
                if (axeGo != null) UnityEngine.Object.DestroyImmediate(axeGo);
                UnityEngine.Object.DestroyImmediate(camTargetGo);
            }
        }

        private static float DistancePointToSegment2D(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-6f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
            return Vector2.Distance(p, a + (ab * t));
        }

        private static void AssertPointOutsideViewport(string label, Camera cam, Vector3 worldPos)
        {
            Vector3 vp = cam.WorldToViewportPoint(worldPos);
            bool strictlyBehind = vp.z <= cam.nearClipPlane;
            bool insideScreen = !strictlyBehind && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f;
            Assert.That(insideScreen, Is.False,
                $"{label} entered camera viewport at vp=({vp.x:F3}, {vp.y:F3}, z={vp.z:F3}m).");
        }

        private static void AssertVec3Equal(Vector3 actual, Vector3 expected, string label, float tol = 0.0001f)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(tol), $"{label}.x mismatch.");
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(tol), $"{label}.y mismatch.");
            Assert.That(actual.z, Is.EqualTo(expected.z).Within(tol), $"{label}.z mismatch.");
        }

        private static void AssertFloatArrayEqual(float[] actual, float[] expected, string label)
        {
            Assert.That(actual, Is.Not.Null, $"{label} must not be null.");
            Assert.That(expected, Is.Not.Null, $"{label} default must not be null.");
            Assert.That(actual.Length, Is.EqualTo(expected.Length), $"{label}.Length mismatch.");
            for (int i = 0; i < actual.Length; i++)
            {
                Assert.That(actual[i], Is.EqualTo(expected[i]).Within(0.001f), $"{label}[{i}] mismatch.");
            }
        }

        private static Transform FindDescendant(Transform root, string targetName)
        {
            if (root == null) return null;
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
