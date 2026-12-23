using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Comprehensive Issue #120 first-person grip, wrist, elbow &amp; framing audit across ALL 14 weapons:
    ///   1. Verifies WeaponVisualCatalog.Shared, Default(), and every WP_*_Hero.prefab stay 100% synced.
    ///   2. Verifies anatomical wrist bend angles (R &lt;= 32 deg, L &lt;= 36 deg), forward-flowing forearms
    ///      (zero hairpin backward elbows!), palm lock &amp; hand-bone clearance, non-crossed elbow ordering,
    ///      elbow-below-wrist ordering, Pass12 root Z &amp; Issue #57 shoulder frustum safety across
    ///      ALL 14 weapons x {NoVG, VerticalGrip} x {Hip, ADS} x VFOV {68, 90, 110} x {16:9, 21:9}.
    ///   3. Verifies stateless bind-pose recovery after corrupting shoulder positions &amp; arm rotations.
    ///   4. Provides a 1080p visual proof renderer (gated by ZSE_CAPTURE_WEAPON_SHOTS=1) dumping
    ///      Temp/BugTriage/verify/weapons/*.png for all 14 weapons + key close-ups, ADS &amp; VerticalGrip combinations.
    ///   Note: never accesses sharedMesh.vertices (WP_*.fbx keep isReadable: 0).
    /// </summary>
    [TestFixture]
    public sealed class AllWeaponGripAuditPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string Map01SceneName = "Map01_Lindenstrasse";
        private const float MaxPalmErrorMeters = 0.035f;
        private const float MinHandBoneClearanceMeters = 0.022f;
        private const float MaxRightWristBendDeg = 32f;
        private const float MaxLeftWristBendDeg = 36f;
        private const float MinForearmForwardZ = 0.30f;
        private const float MinTorsoLocalZ = -0.35f;
        private const float MaxTorsoLocalZ = 0.035f;
        private const float MaxTorsoLocalY = -0.335f;
        private const float MinArmsBoundsCenterZ = -0.14f;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [Test]
        public void AllWeapons_CatalogDefaultAndHeroPrefabs_AreSynced()
        {
            WeaponVisualCatalog.ClearCache();
            WeaponVisualCatalog shared = WeaponVisualCatalog.Shared;
            WeaponVisualCatalog defaults = WeaponVisualCatalog.Default();

            Assert.That(shared.Weapons.Count, Is.EqualTo(14), "Expected all 14 weapons in WeaponVisualCatalog.Shared.");
            Assert.That(defaults.Weapons.Count, Is.EqualTo(shared.Weapons.Count),
                "WeaponVisualCatalog.Default() weapon count must match Shared.");

            for (int i = 0; i < shared.Weapons.Count; i++)
            {
                WeaponVisualEntry s = shared.Weapons[i];
                Assert.That(defaults.TryGetWeapon(s.WeaponId, out WeaponVisualEntry d), Is.True,
                    $"WeaponVisualCatalog.Default() missing '{s.WeaponId}'.");

                Assert.That(s.GripType, Is.EqualTo(d.GripType), $"{s.WeaponId}.GripType mismatch.");
                AssertVec3Equal(s.FpChildPos, d.FpChildPos, $"{s.WeaponId}.FpChildPos");
                AssertVec3Equal(s.FpChildEuler, d.FpChildEuler, $"{s.WeaponId}.FpChildEuler");
                Assert.That(s.FpChildScale, Is.EqualTo(d.FpChildScale).Within(0.0001f), $"{s.WeaponId}.FpChildScale mismatch.");
                Assert.That(s.AdsPivotZ, Is.EqualTo(d.AdsPivotZ).Within(0.0001f), $"{s.WeaponId}.AdsPivotZ mismatch.");
                Assert.That(s.AdsOpticPivotZ, Is.EqualTo(d.AdsOpticPivotZ).Within(0.0001f), $"{s.WeaponId}.AdsOpticPivotZ mismatch.");
                AssertVec3Equal(s.FpRightPalmOffset, d.FpRightPalmOffset, $"{s.WeaponId}.FpRightPalmOffset");
                AssertVec3Equal(s.FpLeftPalmOffset, d.FpLeftPalmOffset, $"{s.WeaponId}.FpLeftPalmOffset");
                AssertVec3Equal(s.FpRightHandEulerOffset, d.FpRightHandEulerOffset, $"{s.WeaponId}.FpRightHandEulerOffset");
                AssertVec3Equal(s.FpLeftHandEulerOffset, d.FpLeftHandEulerOffset, $"{s.WeaponId}.FpLeftHandEulerOffset");
                AssertVec3Equal(s.FpRightElbowPoleOffset, d.FpRightElbowPoleOffset, $"{s.WeaponId}.FpRightElbowPoleOffset");
                AssertVec3Equal(s.FpLeftElbowPoleOffset, d.FpLeftElbowPoleOffset, $"{s.WeaponId}.FpLeftElbowPoleOffset");

                GameObject heroPrefab = Resources.Load<GameObject>(s.FirstPersonResourcePath);
                Assert.That(heroPrefab, Is.Not.Null, $"Missing FP prefab at Resources/{s.FirstPersonResourcePath}.");
                Assert.That(heroPrefab.transform.childCount, Is.GreaterThanOrEqualTo(1),
                    $"{s.FpPrefabName} must have a model child.");

                Transform model = heroPrefab.transform.GetChild(0);
                AssertVec3Equal(model.localPosition, s.FpChildPos, $"{s.FpPrefabName}_Model.localPosition", 0.0005f);
                Assert.That(Quaternion.Angle(model.localRotation, Quaternion.Euler(s.FpChildEuler)),
                    Is.LessThanOrEqualTo(0.05f),
                    $"{s.FpPrefabName}_Model.localRotation out of sync with FpChildEuler ({s.FpChildEuler}).");
                AssertVec3Equal(model.localScale, Vector3.one * s.FpChildScale, $"{s.FpPrefabName}_Model.localScale", 0.0005f);
            }
        }

        [UnityTest]
        public IEnumerator AllWeapons_GripsWristsElbowsAndShoulders_AreAnatomicallyValid()
        {
            yield return LoadMap01();

            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            Camera mainCam = Camera.main;
            Assert.That(combat, Is.Not.Null, "Missing PlayerCombatBridge in Map01_Lindenstrasse.");
            Assert.That(mainCam, Is.Not.Null, "Missing Main Camera in Map01_Lindenstrasse.");

            WeaponVisualCatalog catalog = WeaponVisualCatalog.Shared;
            WeaponCatalogConfig weaponCatalog = WeaponCatalogConfig.Default();
            float[] testFovs = { 68f, 90f, 110f };
            float[] testAspects = { 16f / 9f, 21f / 9f };
            float origFov = mainCam.fieldOfView;
            float origAspect = mainCam.aspect;
            bool wasCoordEnabled = SetRaidCoordinatorEnabled(false);

            try
            {
                for (int wi = 0; wi < catalog.Weapons.Count; wi++)
                {
                    WeaponVisualEntry w = catalog.Weapons[wi];
                    if (w.AssetVersion < 2) continue;

                    bool isFirearm = w.Slot == ActiveWeaponSlot.Firearm;
                    bool supportsVg = isFirearm && weaponCatalog.TryGetWeapon(w.WeaponId, out WeaponDefinition wd) &&
                                      wd.SupportsAttachment(WeaponAttachmentFlags.VerticalGrip);
                    WeaponAttachmentFlags[] modSets = supportsVg
                        ? new[] { WeaponAttachmentFlags.None, WeaponAttachmentFlags.VerticalGrip }
                        : new[] { WeaponAttachmentFlags.None };
                    bool[] adsStates = isFirearm ? new[] { false, true } : new[] { false };

                    for (int mi = 0; mi < modSets.Length; mi++)
                    {
                        WeaponAttachmentFlags flags = modSets[mi];
                        if (isFirearm)
                        {
                            combat.EquipWeaponsAndAttachments("melee_crowbar", w.WeaponId, flags, totalAmmo: 30, switchToFirearm: true);
                        }
                        else
                        {
                            combat.EquipWeaponsAndAttachments(w.WeaponId, "gun_pistol_9mm", WeaponAttachmentFlags.None, totalAmmo: 0, switchToFirearm: false);
                        }

                        yield return null;

                        GameObject activeGo = isFirearm ? combat.ActiveFirearmViewModel : combat.ActiveMeleeViewModel;
                        Assert.That(activeGo, Is.Not.Null, $"{w.WeaponId}: active viewmodel is null.");

                        FpWeaponArmsController arms = combat.FpArmsController;
                        Assert.That(arms, Is.Not.Null, $"{w.WeaponId}: FpWeaponArmsController is null.");
                        Assert.That(arms.HasValidRig, Is.True, $"{w.WeaponId}: FP_Viktor_Arms rig invalid.");
                        Assert.That(arms.IsArmsVisible, Is.True, $"{w.WeaponId}: FP_Viktor_Arms must be visible.");

                        Transform rShoulder = FindDescendant(arms.ArmsInstance.transform, "mixamorig:RightShoulder");
                        Transform rArm = FindDescendant(arms.ArmsInstance.transform, "mixamorig:RightArm");
                        Transform rFore = FindDescendant(arms.ArmsInstance.transform, "mixamorig:RightForeArm");
                        Transform rHand = FindDescendant(arms.ArmsInstance.transform, "mixamorig:RightHand");
                        Transform rMid1 = FindDescendant(arms.ArmsInstance.transform, "mixamorig:RightHandMiddle1");
                        Transform lShoulder = FindDescendant(arms.ArmsInstance.transform, "mixamorig:LeftShoulder");
                        Transform lArm = FindDescendant(arms.ArmsInstance.transform, "mixamorig:LeftArm");
                        Transform lFore = FindDescendant(arms.ArmsInstance.transform, "mixamorig:LeftForeArm");
                        Transform lHand = FindDescendant(arms.ArmsInstance.transform, "mixamorig:LeftHand");
                        Transform lMid1 = FindDescendant(arms.ArmsInstance.transform, "mixamorig:LeftHandMiddle1");
                        Assert.That(rArm != null && rFore != null && rHand != null && rMid1 != null &&
                                    lArm != null && lFore != null && lHand != null && lMid1 != null,
                            Is.True, $"{w.WeaponId}: missing Mixamo arm/hand bones.");

                        Transform gripR = FindDescendant(activeGo.transform, "Anchor_Grip_R");
                        Assert.That(gripR, Is.Not.Null, $"{w.WeaponId}: missing Anchor_Grip_R.");

                        for (int ai = 0; ai < adsStates.Length; ai++)
                        {
                            bool ads = adsStates[ai];
                            combat.SetAimDownSightsInput(ads);
                            combat.SyncWeaponVisuals();
                            PositionWeaponPivotForState(combat, w, flags, ads);

                            Transform camSpace = arms.ArmsInstance.transform.parent != null
                                ? arms.ArmsInstance.transform.parent
                                : mainCam.transform;

                            for (int fi = 0; fi < testFovs.Length; fi++)
                            {
                                float fov = testFovs[fi];
                                mainCam.fieldOfView = fov;
                                combat.SetBaseFieldOfView(fov);
                                arms.SolveArmsNow(ads ? 1f : 0f);
                                string ctx = $"{w.WeaponId} [mods={flags}, ads={ads}, fov={fov:F0}]";

                                // 1. Palm lock & bone clearance against grip anchors
                                float rPalmErr = Vector3.Distance(arms.RightPalmWorldPosition, gripR.position);
                                Assert.That(rPalmErr, Is.LessThanOrEqualTo(MaxPalmErrorMeters),
                                    $"{ctx}: Right palm drifted {rPalmErr * 1000f:F1}mm from Anchor_Grip_R.");
                                Assert.That(Vector3.Distance(arms.RightHandWorldPosition, gripR.position),
                                    Is.GreaterThanOrEqualTo(MinHandBoneClearanceMeters),
                                    $"{ctx}: Right hand bone sunk too deep into grip.");

                                // 2. Anatomical right wrist bend & forward-flowing forearm (zero hairpin backward elbow!)
                                Vector3 rForeDir = (rHand.position - rFore.position).normalized;
                                Vector3 rFingerDir = (rMid1.position - rHand.position).normalized;
                                float rWristBend = Vector3.Angle(rForeDir, rFingerDir);
                                Vector3 rForeDirCam = camSpace.InverseTransformDirection(rForeDir);
                                Vector3 rElbCam = camSpace.InverseTransformPoint(rFore.position);
                                Vector3 rHandCam = camSpace.InverseTransformPoint(rHand.position);

                                Assert.That(rWristBend, Is.LessThanOrEqualTo(MaxRightWristBendDeg),
                                    $"{ctx}: Right wrist kink too severe ({rWristBend:F1} deg > {MaxRightWristBendDeg:F0} deg).");
                                Assert.That(rForeDirCam.z, Is.GreaterThanOrEqualTo(MinForearmForwardZ),
                                    $"{ctx}: Right forearm points backward (z={rForeDirCam.z:F2}).");
                                Assert.That(rElbCam.y, Is.LessThan(rHandCam.y),
                                    $"{ctx}: Right elbow must sit below right wrist.");

                                // 3. Left hand checks on two-handed weapons
                                if (arms.HasLeftGripAnchor)
                                {
                                    float lPalmErr = Vector3.Distance(arms.LeftPalmWorldPosition, arms.LeftAnchorWorldPosition);
                                    Assert.That(lPalmErr, Is.LessThanOrEqualTo(MaxPalmErrorMeters),
                                        $"{ctx}: Left palm drifted {lPalmErr * 1000f:F1}mm from left anchor.");
                                    Assert.That(Vector3.Distance(arms.LeftHandWorldPosition, arms.LeftAnchorWorldPosition),
                                        Is.GreaterThanOrEqualTo(MinHandBoneClearanceMeters),
                                        $"{ctx}: Left hand bone sunk too deep into grip/forend.");

                                    Vector3 lForeDir = (lHand.position - lFore.position).normalized;
                                    Vector3 lFingerDir = (lMid1.position - lHand.position).normalized;
                                    float lWristBend = Vector3.Angle(lForeDir, lFingerDir);
                                    Vector3 lForeDirCam = camSpace.InverseTransformDirection(lForeDir);
                                    Vector3 lElbCam = camSpace.InverseTransformPoint(lFore.position);
                                    Vector3 lHandCam = camSpace.InverseTransformPoint(lHand.position);

                                    Assert.That(lWristBend, Is.LessThanOrEqualTo(MaxLeftWristBendDeg),
                                        $"{ctx}: Left wrist kink too severe ({lWristBend:F1} deg > {MaxLeftWristBendDeg:F0} deg).");
                                    Assert.That(lForeDirCam.z, Is.GreaterThanOrEqualTo(MinForearmForwardZ),
                                        $"{ctx}: Left forearm points backward (z={lForeDirCam.z:F2}).");
                                    Assert.That(lElbCam.y, Is.LessThan(lHandCam.y),
                                        $"{ctx}: Left elbow must sit below left wrist.");
                                    Assert.That(rElbCam.x, Is.GreaterThan(lElbCam.x + 0.14f),
                                        $"{ctx}: Forearms crossed or pinched (rElbX={rElbCam.x:F3}, lElbX={lElbCam.x:F3}).");

                                    if (!isFirearm && Mathf.Approximately(fov, 68f))
                                    {
                                        Vector3 vpL = mainCam.WorldToViewportPoint(arms.LeftAnchorWorldPosition);
                                        Assert.That(vpL.z > 0.2f && vpL.x >= 0.35f && vpL.x <= 0.85f && vpL.y >= 0.04f && vpL.y <= 0.55f,
                                            Is.True, $"{ctx}: Two-hand melee left grip framed outside viewport at {vpL}.");
                                    }
                                }

                                // 4. Root Z/Y bounds, Pass12 SkinnedMeshRenderer bounds.center.z & shoulder frustum safety (#57 & Pass12)
                                Vector3 torsoLocal = camSpace.InverseTransformPoint(arms.ArmsInstance.transform.position);
                                Assert.That(torsoLocal.z, Is.InRange(MinTorsoLocalZ, MaxTorsoLocalZ),
                                    $"{ctx}: FP torso root z={torsoLocal.z:F3}m outside Pass12/#57 range.");
                                Assert.That(torsoLocal.y, Is.LessThanOrEqualTo(MaxTorsoLocalY),
                                    $"{ctx}: FP torso root y={torsoLocal.y:F3}m rose too close to bottom frustum edge.");

                                if (!ads)
                                {
                                    SkinnedMeshRenderer[] armSkinned = arms.ArmsInstance.GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: false);
                                    for (int ri = 0; ri < armSkinned.Length; ri++)
                                    {
                                        SkinnedMeshRenderer smr = armSkinned[ri];
                                        if (smr != null && smr.enabled)
                                        {
                                            Vector3 boundsCtrLocal = camSpace.InverseTransformPoint(smr.bounds.center);
                                            Assert.That(boundsCtrLocal.z, Is.GreaterThanOrEqualTo(MinArmsBoundsCenterZ),
                                                $"{ctx}: ArmsRenderer '{smr.name}' bounds.center.z={boundsCtrLocal.z:F3}m must be >= {MinArmsBoundsCenterZ:F2}m (Pass12 buffer; full local={boundsCtrLocal}).");
                                        }
                                    }
                                }

                                for (int asi = 0; asi < testAspects.Length; asi++)
                                {
                                    mainCam.aspect = testAspects[asi];
                                    AssertPointOutsideViewport($"{ctx} [aspect={testAspects[asi]:F2}] RightShoulder", mainCam, arms.RightShoulderBoneWorldPosition);
                                    AssertPointOutsideViewport($"{ctx} [aspect={testAspects[asi]:F2}] LeftShoulder", mainCam, arms.LeftShoulderBoneWorldPosition);
                                }
                            }

                            // 5. Stateless bind-pose recovery check once per Hip/ADS pose
                            mainCam.fieldOfView = 68f;
                            mainCam.aspect = 16f / 9f;
                            combat.SetBaseFieldOfView(68f);
                            arms.SolveArmsNow(ads ? 1f : 0f);

                            Vector3 baseRShPos = rShoulder != null ? rShoulder.localPosition : Vector3.zero;
                            Vector3 baseLShPos = lShoulder != null ? lShoulder.localPosition : Vector3.zero;
                            Quaternion baseRFore = rFore.localRotation;
                            Quaternion baseRHand = rHand.localRotation;
                            Quaternion baseLFore = lFore.localRotation;
                            Quaternion baseLHand = lHand.localRotation;

                            if (rShoulder != null) rShoulder.localPosition += new Vector3(0.35f, 0.25f, 0.40f);
                            if (lShoulder != null) lShoulder.localPosition += new Vector3(-0.35f, 0.25f, 0.40f);
                            rFore.localRotation = Quaternion.Euler(95f, -75f, 120f);
                            rHand.localRotation = Quaternion.Euler(-60f, 110f, -85f);
                            lFore.localRotation = Quaternion.Euler(-95f, 80f, -110f);
                            lHand.localRotation = Quaternion.Euler(55f, -95f, 70f);
                            arms.SolveArmsNow(ads ? 1f : 0f);

                            if (rShoulder != null)
                            {
                                Assert.That(Vector3.Distance(baseRShPos, rShoulder.localPosition), Is.LessThanOrEqualTo(0.005f),
                                    $"{w.WeaponId}: RightShoulder failed stateless position reset.");
                            }
                            if (lShoulder != null)
                            {
                                Assert.That(Vector3.Distance(baseLShPos, lShoulder.localPosition), Is.LessThanOrEqualTo(0.005f),
                                    $"{w.WeaponId}: LeftShoulder failed stateless position reset.");
                            }
                            Assert.That(Quaternion.Angle(baseRFore, rFore.localRotation), Is.LessThanOrEqualTo(0.05f),
                                $"{w.WeaponId}: RightForeArm failed stateless rotation reset.");
                            Assert.That(Quaternion.Angle(baseRHand, rHand.localRotation), Is.LessThanOrEqualTo(0.05f),
                                $"{w.WeaponId}: RightHand failed stateless rotation reset.");
                            Assert.That(Quaternion.Angle(baseLFore, lFore.localRotation), Is.LessThanOrEqualTo(0.05f),
                                $"{w.WeaponId}: LeftForeArm failed stateless rotation reset.");
                            Assert.That(Quaternion.Angle(baseLHand, lHand.localRotation), Is.LessThanOrEqualTo(0.05f),
                                $"{w.WeaponId}: LeftHand failed stateless rotation reset.");

                            // 6. Verify weapon bounds are readable without touching sharedMesh.vertices (isReadable: 0 safe!)
                            MeshFilter mf = activeGo.GetComponentInChildren<MeshFilter>(includeInactive: false);
                            if (mf != null && mf.sharedMesh != null)
                            {
                                Assert.That(mf.sharedMesh.bounds.size.sqrMagnitude, Is.GreaterThan(0.001f),
                                    $"{w.WeaponId}: Weapon mesh bounds unexpectedly degenerate.");
                            }
                        }
                    }
                }
            }
            finally
            {
                mainCam.fieldOfView = origFov;
                mainCam.aspect = origAspect;
                combat.SetBaseFieldOfView(origFov);
                combat.SetAimDownSightsInput(false);
                SetRaidCoordinatorEnabled(wasCoordEnabled);
            }
        }

        [UnityTest]
        public IEnumerator Capture_All14Weapons_GripAudit_1080p()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("ZSE_CAPTURE_WEAPON_SHOTS"), "1", StringComparison.Ordinal))
            {
                yield break;
            }
#if UNITY_EDITOR
            const string outDir = "Temp/BugTriage/verify/weapons";
            Directory.CreateDirectory(outDir);

            yield return LoadMap01();
            yield return WaitFrames(4);

            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            Camera mainCam = Camera.main;
            Assert.That(combat, Is.Not.Null);
            Assert.That(mainCam, Is.Not.Null);

            bool wasCoordEnabled = SetRaidCoordinatorEnabled(false);
            SuburbAtmosphereController atmo = UnityEngine.Object.FindAnyObjectByType<SuburbAtmosphereController>();
            if (atmo != null)
            {
                atmo.ApplyPresetImmediate(RaidTimeOfDayPreset.LateAutumnDay);
            }

            float origFov = mainCam.fieldOfView;
            GameObject closeCamGo = new GameObject("AllWeaponGripCloseupCam");
            Camera closeCam = closeCamGo.AddComponent<Camera>();
            closeCam.CopyFrom(mainCam);
            closeCam.nearClipPlane = 0.02f;
            closeCam.fieldOfView = 36f;
            closeCam.enabled = false;

            try
            {
                WeaponVisualCatalog catalog = WeaponVisualCatalog.Shared;
                WeaponCatalogConfig weaponCatalog = WeaponCatalogConfig.Default();

                for (int wi = 0; wi < catalog.Weapons.Count; wi++)
                {
                    WeaponVisualEntry w = catalog.Weapons[wi];
                    if (w.AssetVersion < 2) continue;
                    bool isFirearm = w.Slot == ActiveWeaponSlot.Firearm;

                    // Hip shot for every weapon
                    if (isFirearm)
                    {
                        combat.EquipWeaponsAndAttachments("melee_crowbar", w.WeaponId, WeaponAttachmentFlags.None, totalAmmo: 30, switchToFirearm: true);
                    }
                    else
                    {
                        combat.EquipWeaponsAndAttachments(w.WeaponId, "gun_pistol_9mm", WeaponAttachmentFlags.None, totalAmmo: 0, switchToFirearm: false);
                    }

                    yield return null;
                    combat.SetAimDownSightsInput(false);
                    combat.SyncWeaponVisuals();
                    PositionWeaponPivotForState(combat, w, WeaponAttachmentFlags.None, ads: false);
                    mainCam.fieldOfView = 68f;
                    combat.SetBaseFieldOfView(68f);
                    combat.FpArmsController.SolveArmsNow(0f);
                    yield return WaitFrames(2);
                    RenderCameraToPng(mainCam, 1920, 1080, Path.Combine(outDir, $"{w.WeaponId}_hip.png"));

                    // Close-up of right hand grip on hero problem weapons (fire axe, SMG, pistol, carbine, knife)
                    if (w.WeaponId == "melee_fire_axe" || w.WeaponId == "gun_smg_9mm" ||
                        w.WeaponId == "gun_pistol_9mm" || w.WeaponId == "gun_carbine_556" ||
                        w.WeaponId == "melee_combat_knife")
                    {
                        Vector3 target = combat.FpArmsController.RightAnchorWorldPosition;
                        closeCam.transform.position = target + (mainCam.transform.right * 0.28f) + (mainCam.transform.up * 0.08f) - (mainCam.transform.forward * 0.10f);
                        closeCam.transform.LookAt(target, mainCam.transform.up);
                        RenderCameraToPng(closeCam, 1920, 1080, Path.Combine(outDir, $"{w.WeaponId}_closeup_r.png"));
                    }

                    // ADS & VerticalGrip shots for firearms
                    if (isFirearm)
                    {
                        combat.SetAimDownSightsInput(true);
                        combat.SyncWeaponVisuals();
                        PositionWeaponPivotForState(combat, w, WeaponAttachmentFlags.None, ads: true);
                        combat.FpArmsController.SolveArmsNow(1f);
                        yield return WaitFrames(2);
                        RenderCameraToPng(mainCam, 1920, 1080, Path.Combine(outDir, $"{w.WeaponId}_ads.png"));

                        if (weaponCatalog.TryGetWeapon(w.WeaponId, out WeaponDefinition wd) &&
                            wd.SupportsAttachment(WeaponAttachmentFlags.VerticalGrip))
                        {
                            combat.EquipWeaponsAndAttachments("melee_crowbar", w.WeaponId, WeaponAttachmentFlags.VerticalGrip, totalAmmo: 30, switchToFirearm: true);
                            yield return null;
                            combat.SetAimDownSightsInput(false);
                            combat.SyncWeaponVisuals();
                            PositionWeaponPivotForState(combat, w, WeaponAttachmentFlags.VerticalGrip, ads: false);
                            combat.FpArmsController.SolveArmsNow(0f);
                            yield return WaitFrames(2);
                            RenderCameraToPng(mainCam, 1920, 1080, Path.Combine(outDir, $"{w.WeaponId}_hip_vg.png"));
                        }
                    }
                }
            }
            finally
            {
                mainCam.fieldOfView = origFov;
                combat.SetBaseFieldOfView(origFov);
                combat.SetAimDownSightsInput(false);
                UnityEngine.Object.Destroy(closeCamGo);
                SetRaidCoordinatorEnabled(wasCoordEnabled);
            }
#else
            yield return null;
#endif
        }

        private static void PositionWeaponPivotForState(
            PlayerCombatBridge combat,
            WeaponVisualEntry w,
            WeaponAttachmentFlags flags,
            bool ads)
        {
            Transform pivot = combat.ActiveWeaponPivot;
            if (pivot == null) return;

            pivot.localPosition = new Vector3(0.32f, -0.28f, 0.44f);
            pivot.localRotation = Quaternion.identity;
            pivot.localScale = Vector3.one;

            if (ads && w.Slot == ActiveWeaponSlot.Firearm)
            {
                bool hasOptic = (flags & (WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.Scope3x | WeaponAttachmentFlags.Scope6x)) != 0;
                Vector3 sightWorld = combat.GetActiveAdsSightWorldPosition();
                Vector3 sightInPivot = Vector3.Scale(pivot.InverseTransformPoint(sightWorld), pivot.localScale);
                float targetZ = hasOptic ? w.AdsOpticPivotZ : w.AdsPivotZ;
                pivot.localPosition = new Vector3(-sightInPivot.x, -sightInPivot.y, targetZ);
            }

            if (combat.FpArmsController != null)
            {
                combat.FpArmsController.SolveArmsNow(ads ? 1f : 0f);
            }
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

        private static bool SetRaidCoordinatorEnabled(bool enabled)
        {
            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            if (coord == null) return false;
            bool prev = coord.enabled;
            coord.enabled = enabled;
            return prev;
        }

        private static void RenderCameraToPng(Camera cam, int width, int height, string fullPath)
        {
            RenderTexture prevActive = RenderTexture.active;
            RenderTexture prevTarget = cam.targetTexture;
            RenderTexture rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, mipChain: false);
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.Destroy(tex);
            }
        }

        private static IEnumerator LoadMap01()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null, $"Failed to load {Map01ScenePath}.");
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene(Map01SceneName, LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;
        }

        private static IEnumerator WaitFrames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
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
