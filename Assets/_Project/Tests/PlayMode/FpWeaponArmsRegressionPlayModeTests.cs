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
    /// Regression suite for GitHub Issues #57 &amp; #58:
    ///   - #57: Verifies FP_Viktor_Arms shoulder bones and proximal sleeve vertices NEVER enter the visible
    ///          camera viewport across ALL 14 v2 weapons x {NoVG, VerticalGrip} x {Hip, ADS} x VFOV {68, 90, 110}
    ///          on both 16:9 and 21:9 aspect ratios.
    ///   - #58: Verifies both palms remain locked to Anchor_Grip_R / Anchor_Grip_L (or Mounted_VerticalGrip)
    ///          and that hand bones stay outside the weapon grip centerline (zero sunk-in palm clipping).
    /// Also provides an explicit 1080p visual proof generator outputting Temp/BugTriage/verify/fp_proof_*.png.
    /// </summary>
    [TestFixture]
    public sealed class FpWeaponArmsRegressionPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string Map01SceneName = "Map01_Lindenstrasse";
        private const float MaxPalmErrorMeters = 0.035f;
        private const float MinHandBoneClearanceMeters = 0.022f;
        private const float MaxTorsoLocalZ = 0.035f;
        private const float MaxTorsoLocalY = -0.335f;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator AllV2Weapons_NoShoulderClipAndCleanPalmLock_AcrossVerticalGripAdsAndFov()
        {
            yield return LoadMap01();

            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            Camera mainCam = Camera.main;
            Assert.That(combat, Is.Not.Null, "Missing PlayerCombatBridge in Map01_Lindenstrasse.");
            Assert.That(mainCam, Is.Not.Null, "Missing Main Camera in Map01_Lindenstrasse.");

            WeaponVisualCatalog catalog = WeaponVisualCatalog.Shared;
            Assert.That(catalog.Weapons.Count, Is.GreaterThanOrEqualTo(14),
                "Expected all 14 v2 weapons in WeaponVisualCatalog.");

            float[] testFovs = { 68f, 90f, 110f };
            float[] testAspects = { 16f / 9f, 21f / 9f };
            float originalFov = mainCam.fieldOfView;
            float originalAspect = mainCam.aspect;
            bool wasCoordEnabled = SetRaidCoordinatorEnabled(false);

            try
            {
                for (int wi = 0; wi < catalog.Weapons.Count; wi++)
                {
                    WeaponVisualEntry w = catalog.Weapons[wi];
                    if (w.AssetVersion < 2) continue;

                    bool isFirearm = w.Slot == ActiveWeaponSlot.Firearm;
                    WeaponAttachmentFlags[] modSets = isFirearm && w.WeaponId != "gun_pistol_9mm"
                        ? new[]
                        {
                            WeaponAttachmentFlags.None,
                            WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Scope3x |
                            WeaponAttachmentFlags.VerticalGrip | WeaponAttachmentFlags.TacticalStock |
                            WeaponAttachmentFlags.ExtendedMagazine | WeaponAttachmentFlags.TacticalLight
                        }
                        : new[] { WeaponAttachmentFlags.None };

                    bool[] adsStates = isFirearm ? new[] { false, true } : new[] { false };

                    WeaponCatalogConfig weaponCatalog = WeaponCatalogConfig.Default();
                    bool supportsVerticalGrip = !weaponCatalog.TryGetWeapon(w.WeaponId, out WeaponDefinition weaponDef) ||
                                                weaponDef.SupportsAttachment(WeaponAttachmentFlags.VerticalGrip);

                    for (int mi = 0; mi < modSets.Length; mi++)
                    {
                        WeaponAttachmentFlags flags = modSets[mi];
                        bool expectVg = supportsVerticalGrip && (flags & WeaponAttachmentFlags.VerticalGrip) != 0;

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

                        Transform gripR = FindDescendant(activeGo.transform, "Anchor_Grip_R");
                        Assert.That(gripR, Is.Not.Null, $"{w.WeaponId}: missing Anchor_Grip_R.");

                        for (int ai = 0; ai < adsStates.Length; ai++)
                        {
                            bool ads = adsStates[ai];
                            combat.SetAimDownSightsInput(ads);
                            combat.SyncWeaponVisuals();
                            PositionWeaponPivotForState(combat, w, flags, ads, mainCam);

                            for (int fi = 0; fi < testFovs.Length; fi++)
                            {
                                float fov = testFovs[fi];
                                mainCam.fieldOfView = fov;
                                combat.SetBaseFieldOfView(fov);
                                arms.SolveArmsNow(ads ? 1f : 0f);

                                string ctx = $"{w.WeaponId} [mods={flags}, ads={ads}, fov={fov:F0}]";

                                // #57: Verify torso root and both shoulder bone heads stay strictly outside the frustum!
                                Transform camSpace = arms.ArmsInstance.transform.parent != null
                                    ? arms.ArmsInstance.transform.parent
                                    : mainCam.transform;
                                Vector3 torsoLocal = camSpace.InverseTransformPoint(arms.ArmsInstance.transform.position);
                                Assert.That(torsoLocal.z, Is.LessThanOrEqualTo(MaxTorsoLocalZ),
                                    $"{ctx}: FP torso root z={torsoLocal.z:F3}m drifted forward into camera frustum (Issue #57).");
                                Assert.That(torsoLocal.y, Is.LessThanOrEqualTo(MaxTorsoLocalY),
                                    $"{ctx}: FP torso root y={torsoLocal.y:F3}m rose too close to bottom frustum edge (Issue #57).");

                                for (int asi = 0; asi < testAspects.Length; asi++)
                                {
                                    mainCam.aspect = testAspects[asi];
                                    string vpCtx = $"{ctx} [aspect={testAspects[asi]:F2}]";
                                    AssertPointOutsideViewport($"{vpCtx} LeftArm shoulder", mainCam, arms.LeftShoulderBoneWorldPosition);
                                    AssertPointOutsideViewport($"{vpCtx} RightArm shoulder", mainCam, arms.RightShoulderBoneWorldPosition);
                                    AssertProximalShoulderVertsOutsideViewport(vpCtx, mainCam, arms);
                                }

                                // #58: Verify palm lock & zero sunk-in hand bone penetration on both hands
                                float rErr = Vector3.Distance(arms.RightPalmWorldPosition, gripR.position);
                                Assert.That(rErr, Is.LessThanOrEqualTo(MaxPalmErrorMeters),
                                    $"{ctx}: Right palm drifted {rErr * 1000f:F1}mm from Anchor_Grip_R (Issue #58).");

                                float rBoneDist = Vector3.Distance(arms.RightHandWorldPosition, gripR.position);
                                Assert.That(rBoneDist, Is.GreaterThanOrEqualTo(MinHandBoneClearanceMeters),
                                    $"{ctx}: Right hand bone sunk too deep into grip ({rBoneDist * 1000f:F1}mm) (Issue #58).");

                                if (expectVg)
                                {
                                    Assert.That(arms.IsUsingVerticalGrip, Is.True,
                                        $"{ctx}: expected Left hand bound to Mounted_VerticalGrip/Anchor_Grip_L.");
                                }

                                if (arms.HasLeftGripAnchor)
                                {
                                    float lErr = Vector3.Distance(arms.LeftPalmWorldPosition, arms.LeftAnchorWorldPosition);
                                    Assert.That(lErr, Is.LessThanOrEqualTo(MaxPalmErrorMeters),
                                        $"{ctx}: Left palm drifted {lErr * 1000f:F1}mm from left anchor (Issue #58).");

                                    float lBoneDist = Vector3.Distance(arms.LeftHandWorldPosition, arms.LeftAnchorWorldPosition);
                                    Assert.That(lBoneDist, Is.GreaterThanOrEqualTo(MinHandBoneClearanceMeters),
                                        $"{ctx}: Left hand bone sunk too deep into forend/VerticalGrip ({lBoneDist * 1000f:F1}mm) (Issue #58).");
                                }
                            }
                        }
                    }
                }
            }
            finally
            {
                mainCam.fieldOfView = originalFov;
                mainCam.aspect = originalAspect;
                combat.SetBaseFieldOfView(originalFov);
                combat.SetAimDownSightsInput(false);
                SetRaidCoordinatorEnabled(wasCoordEnabled);
            }
        }

        [UnityTest]
        [Explicit("Renders 1080p visual proof PNGs for Issues #57 & #58 into Temp/BugTriage/verify/fp_proof_*.png.")]
        public IEnumerator Capture_FpArms_Proof_1080p()
        {
#if UNITY_EDITOR
            const string outDir = "Temp/BugTriage/verify";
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

            const WeaponAttachmentFlags sksHeroMods =
                WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Scope3x |
                WeaponAttachmentFlags.VerticalGrip | WeaponAttachmentFlags.TacticalStock;

            var shots = new List<(string file, string weaponId, bool isFirearm, WeaponAttachmentFlags mods, bool ads, float fov, int closeupMode)>
            {
                ("fp_proof_sks_vg_hip_68.png",       "gun_dmr_sks",        true,  sksHeroMods,                        false,  68f, 0),
                ("fp_proof_sks_vg_hip_90.png",       "gun_dmr_sks",        true,  sksHeroMods,                        false,  90f, 0),
                ("fp_proof_sks_vg_hip_110.png",      "gun_dmr_sks",        true,  sksHeroMods,                        false, 110f, 0),
                ("fp_proof_sks_vg_ads_scope3x.png",  "gun_dmr_sks",        true,  sksHeroMods,                        true,   68f, 0),
                ("fp_proof_sks_vg_closeup_r.png",    "gun_dmr_sks",        true,  sksHeroMods,                        false,  68f, 1),
                ("fp_proof_sks_vg_closeup_l.png",    "gun_dmr_sks",        true,  sksHeroMods,                        false,  68f, 2),
                ("fp_proof_sks_novg_hip.png",        "gun_dmr_sks",        true,  WeaponAttachmentFlags.None,         false,  68f, 0),
                ("fp_proof_carbine_vg_hip.png",      "gun_carbine_556",    true,  WeaponAttachmentFlags.VerticalGrip | WeaponAttachmentFlags.Optic, false, 90f, 0),
                ("fp_proof_shotgun_vg_hip.png",      "gun_shotgun_12g",    true,  WeaponAttachmentFlags.VerticalGrip, false,  90f, 0),
                ("fp_proof_smg_vg_hip.png",          "gun_smg_9mm",        true,  WeaponAttachmentFlags.VerticalGrip, false,  90f, 0),
                ("fp_proof_sniper_novg_hip.png",     "gun_sniper_308",     true,  WeaponAttachmentFlags.Scope6x,      false,  90f, 0),
                ("fp_proof_sniper_vg_hip.png",       "gun_sniper_308",     true,  WeaponAttachmentFlags.VerticalGrip | WeaponAttachmentFlags.Scope6x, false, 90f, 0),
                ("fp_proof_pistol_hip.png",          "gun_pistol_9mm",     true,  WeaponAttachmentFlags.None,         false,  68f, 0),
                ("fp_proof_pistol_ads.png",          "gun_pistol_9mm",     true,  WeaponAttachmentFlags.None,         true,   68f, 0),
                ("fp_proof_fire_axe_hip.png",        "melee_fire_axe",     false, WeaponAttachmentFlags.None,         false,  68f, 0),
                ("fp_proof_baseball_bat_hip.png",    "melee_baseball_bat", false, WeaponAttachmentFlags.None,         false,  68f, 0),
                ("fp_proof_sledgehammer_hip.png",    "melee_sledgehammer", false, WeaponAttachmentFlags.None,         false,  68f, 0),
                ("fp_proof_crowbar_hip.png",         "melee_crowbar",      false, WeaponAttachmentFlags.None,         false,  68f, 0),
            };

            GameObject closeCamGo = new GameObject("FpProofCloseupCam");
            Camera closeCam = closeCamGo.AddComponent<Camera>();
            closeCam.CopyFrom(mainCam);
            closeCam.nearClipPlane = 0.02f;
            closeCam.fieldOfView = 36f;
            closeCam.enabled = false;

            float originalFov = mainCam.fieldOfView;
            try
            {
                WeaponVisualCatalog catalog = WeaponVisualCatalog.Shared;
                for (int i = 0; i < shots.Count; i++)
                {
                    var s = shots[i];
                    Assert.That(catalog.TryGetWeapon(s.weaponId, out WeaponVisualEntry w), Is.True, $"Missing {s.weaponId}");
                    if (s.isFirearm)
                    {
                        combat.EquipWeaponsAndAttachments("melee_crowbar", s.weaponId, s.mods, totalAmmo: 30, switchToFirearm: true);
                    }
                    else
                    {
                        combat.EquipWeaponsAndAttachments(s.weaponId, "gun_pistol_9mm", WeaponAttachmentFlags.None, totalAmmo: 0, switchToFirearm: false);
                    }

                    yield return null;
                    combat.SetAimDownSightsInput(s.ads);
                    combat.SyncWeaponVisuals();
                    GameObject activeGo = s.isFirearm ? combat.ActiveFirearmViewModel : combat.ActiveMeleeViewModel;
                    Assert.That(activeGo, Is.Not.Null, $"Missing active viewmodel for {s.weaponId}");
                    PositionWeaponPivotForState(combat, w, s.mods, s.ads, mainCam);
                    mainCam.fieldOfView = s.fov;
                    combat.SetBaseFieldOfView(s.fov);
                    combat.FpArmsController.SolveArmsNow(s.ads ? 1f : 0f);
                    yield return WaitFrames(2);

                    Camera renderCam = mainCam;
                    if (s.closeupMode == 1 || s.closeupMode == 2)
                    {
                        Vector3 target = s.closeupMode == 1
                            ? combat.FpArmsController.RightAnchorWorldPosition
                            : combat.FpArmsController.LeftAnchorWorldPosition;
                        Vector3 sideDir = s.closeupMode == 1 ? mainCam.transform.right : -mainCam.transform.right;
                        closeCam.transform.position = target + sideDir * 0.28f + mainCam.transform.up * 0.07f - mainCam.transform.forward * 0.08f;
                        closeCam.transform.LookAt(target, mainCam.transform.up);
                        renderCam = closeCam;
                    }

                    RenderCameraToPng(renderCam, 1920, 1080, Path.Combine(outDir, s.file));
                }
            }
            finally
            {
                mainCam.fieldOfView = originalFov;
                combat.SetBaseFieldOfView(originalFov);
                combat.SetAimDownSightsInput(false);
                UnityEngine.Object.Destroy(closeCamGo);
                SetRaidCoordinatorEnabled(wasCoordEnabled);
            }
#else
            yield return null;
#endif
        }

        private static void AssertProximalShoulderVertsOutsideViewport(string label, Camera cam, FpWeaponArmsController arms)
        {
            if (arms.ArmsInstance == null) return;
            SkinnedMeshRenderer smr = arms.ArmsInstance.GetComponentInChildren<SkinnedMeshRenderer>(includeInactive: false);
            if (smr == null || smr.sharedMesh == null) return;

            var baked = new Mesh();
            try
            {
                smr.BakeMesh(baked, useScale: true);
                Vector3[] verts = baked.vertices;
                Vector3 shL = arms.LeftShoulderBoneWorldPosition;
                Vector3 shR = arms.RightShoulderBoneWorldPosition;
                Transform smrTr = smr.transform;

                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 wp = smrTr.TransformPoint(verts[i]);
                    // Inspect vertices near/behind either shoulder bone head (proximal sleeve cap & armhole region)
                    Vector3 camLocal = cam.transform.InverseTransformPoint(wp);
                    Vector3 shLLocal = cam.transform.InverseTransformPoint(shL);
                    Vector3 shRLocal = cam.transform.InverseTransformPoint(shR);
                    bool nearLeftShoulder = Vector3.Distance(camLocal, shLLocal) <= 0.14f && camLocal.z <= shLLocal.z + 0.06f;
                    bool nearRightShoulder = Vector3.Distance(camLocal, shRLocal) <= 0.14f && camLocal.z <= shRLocal.z + 0.06f;
                    if (!nearLeftShoulder && !nearRightShoulder) continue;

                    AssertPointOutsideViewport($"{label} shoulderVert[{i}]", cam, wp);
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(baked);
            }
        }

        private static void AssertPointOutsideViewport(string label, Camera cam, Vector3 worldPos)
        {
            Vector3 vp = cam.WorldToViewportPoint(worldPos);
            bool strictlyBehind = vp.z <= cam.nearClipPlane;
            bool insideScreen = !strictlyBehind && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f;
            Assert.That(insideScreen, Is.False,
                $"{label} entered visible camera viewport at vp=({vp.x:F3}, {vp.y:F3}, z={vp.z:F3}m) (Issue #57).");
        }

        private static void PositionWeaponPivotForState(
            PlayerCombatBridge combat,
            WeaponVisualEntry w,
            WeaponAttachmentFlags flags,
            bool ads,
            Camera cam)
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

            if (cam != null && combat.FpArmsController != null)
            {
                combat.FpArmsController.SolveArmsNow(ads ? 1f : 0f);
            }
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
