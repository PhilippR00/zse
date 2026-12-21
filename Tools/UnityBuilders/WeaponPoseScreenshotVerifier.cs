using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

/// <summary>
/// Automated Unity Editor CLI screenshot verifier for First-Person, ADS, Mod-Slot, and Third-Person
/// weapon hand poses. Renders deterministically into Temp/WeaponPoseVerify/ inside an isolated
/// preview scene (never dirties open scenes) and outputs Temp/WeaponPoseVerify/report.json with
/// sub-millimeter anchor/palm/sight alignment diagnostics.
/// </summary>
public static class WeaponPoseScreenshotVerifier
{
    private const string OutputDir = "Temp/WeaponPoseVerify";
    private const string ReportPath = OutputDir + "/report.json";
    private const string SurvivorFbxPath = "Assets/_Project/Art/Models/CharactersAndWeapons/Char_Survivor_Hub.fbx";
    private const string SurvivorCoopControllerPath = "Assets/_Project/Art/Animations/AC_Survivor_Coop.controller";
    private const string SurvivorHubControllerPath = "Assets/_Project/Art/Animations/AC_Survivor_Hub.controller";
    private const string CombatConfigAssetPath = "Assets/_Project/Data/combat_noise.json";
    private const string WeaponsConfigAssetPath = "Assets/_Project/Data/weapons.json";

    private const float BaseFov = 68f;
    private const int WideWidth = 1280;
    private const int WideHeight = 720;
    private const int CloseupWidth = 1024;
    private const int CloseupHeight = 768;

    private static Vector3 HipPivotLocalPos => new Vector3(0.32f, -0.28f, 0.44f);

    [Serializable]
    public sealed class ShotRecord
    {
        public string file = string.Empty;
        public string category = string.Empty;
        public string weaponId = string.Empty;
        public string attachments = string.Empty;
        public string status = "ok";
        public float rightPalmErrMm;
        public float leftPalmErrMm;
        public float adsSightErrMm;
        public float tpRightGripErrMm;
        public float tpLeftGripRawErrMm;
        public bool hasLeftGripAnchor;
        public bool isUsingVerticalGrip;
    }

    [Serializable]
    public sealed class VerificationReport
    {
        public string capturedAtUtc = string.Empty;
        public int totalShots;
        public int okCount;
        public int missingCount;
        public float maxRightPalmErrMm;
        public float maxLeftPalmErrMm;
        public float maxAdsSightErrMm;
        public float maxTpRightGripErrMm;
        public List<ShotRecord> shots = new List<ShotRecord>();
    }

    public static string CaptureAll()
    {
        Directory.CreateDirectory(OutputDir);
        WeaponVisualCatalog.ClearCache();
        WeaponVisualCatalog catalog = WeaponVisualCatalog.Shared;

        var report = new VerificationReport
        {
            capturedAtUtc = DateTime.UtcNow.ToString("O")
        };

        Scene previewScene = EditorSceneManager.NewPreviewScene();
        RenderTexture prevActiveRt = RenderTexture.active;
        var tempMaterials = new List<Material>(2);
        try
        {
            SetupStudioEnvironment(previewScene, tempMaterials);
            GameObject camGo = new GameObject("VerifierStudioCamera");
            SceneManager.MoveGameObjectToScene(camGo, previewScene);
            Camera studioCam = camGo.AddComponent<Camera>();
            ConfigureStudioCamera(studioCam, previewScene, BaseFov);

            // 1. First-Person Hip, Closeup, ADS & Mod-FP captures
            CaptureFirstPersonSuite(previewScene, catalog, studioCam, report);

            // 2. Standalone 3/4 exterior Mod-Slot captures (all 6 slots / 4 slots for pistol)
            CaptureExteriorModSuite(previewScene, catalog, studioCam, report);

            // 3. Third-Person Held-Pose captures on Char_Survivor_Hub
            CaptureThirdPersonSuite(previewScene, catalog, studioCam, report);

            // Compute summary aggregates
            report.totalShots = report.shots.Count;
            for (int i = 0; i < report.shots.Count; i++)
            {
                ShotRecord s = report.shots[i];
                if (string.Equals(s.status, "ok", StringComparison.Ordinal))
                {
                    report.okCount++;
                    if (s.rightPalmErrMm > report.maxRightPalmErrMm) report.maxRightPalmErrMm = s.rightPalmErrMm;
                    if (s.leftPalmErrMm > report.maxLeftPalmErrMm) report.maxLeftPalmErrMm = s.leftPalmErrMm;
                    if (s.adsSightErrMm > report.maxAdsSightErrMm) report.maxAdsSightErrMm = s.adsSightErrMm;
                    if (s.tpRightGripErrMm > report.maxTpRightGripErrMm) report.maxTpRightGripErrMm = s.tpRightGripErrMm;
                }
                else
                {
                    report.missingCount++;
                }
            }

            string json = JsonUtility.ToJson(report, prettyPrint: true);
            File.WriteAllText(ReportPath, json);

            string summary =
                $"WeaponPoseScreenshotVerifier DONE: {report.okCount}/{report.totalShots} ok " +
                $"(missing={report.missingCount}) | " +
                $"maxRightPalmErr={report.maxRightPalmErrMm:F2}mm | " +
                $"maxLeftPalmErr={report.maxLeftPalmErrMm:F2}mm | " +
                $"maxAdsSightErr={report.maxAdsSightErrMm:F2}mm | " +
                $"maxTpRightGripErr={report.maxTpRightGripErrMm:F2}mm | " +
                $"report={ReportPath}";
            Debug.Log("[ZSE] " + summary);
            return summary;
        }
        finally
        {
            RenderTexture.active = prevActiveRt;
            if (previewScene.IsValid())
            {
                EditorSceneManager.ClosePreviewScene(previewScene);
            }

            for (int i = 0; i < tempMaterials.Count; i++)
            {
                if (tempMaterials[i] != null) UnityEngine.Object.DestroyImmediate(tempMaterials[i]);
            }
        }
    }

    private static void CaptureFirstPersonSuite(
        Scene scene,
        WeaponVisualCatalog catalog,
        Camera closeupCam,
        VerificationReport report)
    {
        GameObject playerRoot = new GameObject("VerifierPlayerRoot");
        SceneManager.MoveGameObjectToScene(playerRoot, scene);
        playerRoot.transform.position = Vector3.zero;
        playerRoot.transform.rotation = Quaternion.identity;

        GameObject camTarget = new GameObject("CameraTarget");
        camTarget.transform.SetParent(playerRoot.transform, false);
        camTarget.transform.localPosition = new Vector3(0f, 1.55f, 0f);
        camTarget.transform.localRotation = Quaternion.identity;

        Camera fpCam = camTarget.AddComponent<Camera>();
        ConfigureStudioCamera(fpCam, scene, BaseFov);

        GameObject weaponPivot = new GameObject("WeaponPivot");
        weaponPivot.transform.SetParent(camTarget.transform, false);
        weaponPivot.transform.localPosition = HipPivotLocalPos;
        weaponPivot.transform.localRotation = Quaternion.identity;
        weaponPivot.transform.localScale = Vector3.one;

        PlayerCombatBridge combatBridge = playerRoot.AddComponent<PlayerCombatBridge>();
        ConfigureCombatBridgeSerializedFields(combatBridge, weaponPivot.transform, camTarget.transform);
        combatBridge.ConfigureWeaponCatalog(WeaponCatalogConfig.Default());
        combatBridge.SetBaseFieldOfView(BaseFov);

        closeupCam.enabled = false;
        fpCam.enabled = true;

        try
        {
            // 1A. All 14 weapons: FP Hip + FP Closeup
            for (int i = 0; i < catalog.Weapons.Count; i++)
            {
                WeaponVisualEntry w = catalog.Weapons[i];
                bool isFirearm = w.Slot == ActiveWeaponSlot.Firearm;
                if (!HasResourcePrefab(w.FirstPersonResourcePath))
                {
                    AddMissing(report, $"fp_hip_{w.WeaponId}.png", "fp_hip", w.WeaponId, "None");
                    AddMissing(report, $"fp_closeup_{w.WeaponId}.png", "fp_closeup", w.WeaponId, "None");
                    continue;
                }

                PrepareFpWeapon(combatBridge, w, weaponPivot.transform, fpCam, WeaponAttachmentFlags.None, ads: false, out FpWeaponArmsController arms, out float rightErrMm, out float leftErrMm, out _);

                string hipFile = $"fp_hip_{w.WeaponId}.png";
                RenderCameraToPng(fpCam, WideWidth, WideHeight, Path.Combine(OutputDir, hipFile));
                report.shots.Add(new ShotRecord
                {
                    file = hipFile,
                    category = "fp_hip",
                    weaponId = w.WeaponId,
                    attachments = "None",
                    status = "ok",
                    rightPalmErrMm = rightErrMm,
                    leftPalmErrMm = leftErrMm,
                    hasLeftGripAnchor = arms != null && arms.HasLeftGripAnchor,
                    isUsingVerticalGrip = arms != null && arms.IsUsingVerticalGrip
                });

                // Side-oblique closeup camera focused on gloved hands, fingers, thumbs & grip contact
                string closeFile = $"fp_closeup_{w.WeaponId}.png";
                PositionFpHandCloseupCamera(closeupCam, camTarget.transform, arms, isFirearm);
                RenderCameraToPng(closeupCam, CloseupWidth, CloseupHeight, Path.Combine(OutputDir, closeFile));
                report.shots.Add(new ShotRecord
                {
                    file = closeFile,
                    category = "fp_closeup",
                    weaponId = w.WeaponId,
                    attachments = "None",
                    status = "ok",
                    rightPalmErrMm = rightErrMm,
                    leftPalmErrMm = leftErrMm,
                    hasLeftGripAnchor = arms != null && arms.HasLeftGripAnchor,
                    isUsingVerticalGrip = arms != null && arms.IsUsingVerticalGrip
                });
            }

            // 1B. All 6 firearms in FP ADS (Iron + RedDot + Scopes)
            for (int i = 0; i < catalog.Weapons.Count; i++)
            {
                WeaponVisualEntry w = catalog.Weapons[i];
                if (w.Slot != ActiveWeaponSlot.Firearm) continue;

                CaptureFpAdsShot(combatBridge, w, weaponPivot.transform, fpCam, WeaponAttachmentFlags.None, $"fp_ads_iron_{w.WeaponId}.png", "fp_ads_iron", report);
                CaptureFpAdsShot(combatBridge, w, weaponPivot.transform, fpCam, WeaponAttachmentFlags.Optic, $"fp_ads_reddot_{w.WeaponId}.png", "fp_ads_reddot", report);
            }

            CaptureFpAdsById(catalog, combatBridge, "gun_carbine_556", weaponPivot.transform, fpCam, WeaponAttachmentFlags.Scope3x, "fp_ads_scope3x_gun_carbine_556.png", "fp_ads_scope3x", report);
            CaptureFpAdsById(catalog, combatBridge, "gun_dmr_sks", weaponPivot.transform, fpCam, WeaponAttachmentFlags.Scope3x, "fp_ads_scope3x_gun_dmr_sks.png", "fp_ads_scope3x", report);
            CaptureFpAdsById(catalog, combatBridge, "gun_sniper_308", weaponPivot.transform, fpCam, WeaponAttachmentFlags.Scope6x, "fp_ads_scope6x_gun_sniper_308.png", "fp_ads_scope6x", report);
            CaptureFpAdsById(catalog, combatBridge, "gun_dmr_sks", weaponPivot.transform, fpCam, WeaponAttachmentFlags.Scope6x, "fp_ads_scope6x_gun_dmr_sks.png", "fp_ads_scope6x", report);

            // 1C. FP Mod-Slot hero views (including VerticalGrip hand rebind & 3x/6x scopes)
            const WeaponAttachmentFlags carbineAll6 =
                WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.QuickMag |
                WeaponAttachmentFlags.LaserSight | WeaponAttachmentFlags.VerticalGrip | WeaponAttachmentFlags.TacticalStock;
            const WeaponAttachmentFlags sksAll6 =
                WeaponAttachmentFlags.MuzzleBrake | WeaponAttachmentFlags.Scope3x | WeaponAttachmentFlags.QuickMag |
                WeaponAttachmentFlags.TacticalLight | WeaponAttachmentFlags.VerticalGrip | WeaponAttachmentFlags.TacticalStock;
            const WeaponAttachmentFlags sniperAll6 =
                WeaponAttachmentFlags.MuzzleBrake | WeaponAttachmentFlags.Scope6x | WeaponAttachmentFlags.ExtendedMagazine |
                WeaponAttachmentFlags.TacticalLight | WeaponAttachmentFlags.Bipod | WeaponAttachmentFlags.TacticalStock;

            CaptureFpHipModById(catalog, combatBridge, "gun_carbine_556", weaponPivot.transform, fpCam, carbineAll6, "mod_fp_carbine_vertgrip.png", report);
            CaptureFpHipModById(catalog, combatBridge, "gun_dmr_sks", weaponPivot.transform, fpCam, sksAll6, "mod_fp_sks_vertgrip_3x.png", report);
            CaptureFpHipModById(catalog, combatBridge, "gun_sniper_308", weaponPivot.transform, fpCam, sniperAll6, "mod_fp_sniper_6x_bipod.png", report);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(playerRoot);
        }
    }

    private static void CaptureFpAdsById(
        WeaponVisualCatalog catalog,
        PlayerCombatBridge combatBridge,
        string weaponId,
        Transform weaponPivot,
        Camera fpCam,
        WeaponAttachmentFlags flags,
        string fileName,
        string category,
        VerificationReport report)
    {
        if (!catalog.TryGetWeapon(weaponId, out WeaponVisualEntry w))
        {
            AddMissing(report, fileName, category, weaponId, flags.ToString());
            return;
        }

        CaptureFpAdsShot(combatBridge, w, weaponPivot, fpCam, flags, fileName, category, report);
    }

    private static void CaptureFpAdsShot(
        PlayerCombatBridge combatBridge,
        WeaponVisualEntry w,
        Transform weaponPivot,
        Camera fpCam,
        WeaponAttachmentFlags flags,
        string fileName,
        string category,
        VerificationReport report)
    {
        if (!HasResourcePrefab(w.FirstPersonResourcePath))
        {
            AddMissing(report, fileName, category, w.WeaponId, flags.ToString());
            return;
        }

        PrepareFpWeapon(combatBridge, w, weaponPivot, fpCam, flags, ads: true, out FpWeaponArmsController arms, out float rightErrMm, out float leftErrMm, out float sightErrMm);
        RenderCameraToPng(fpCam, WideWidth, WideHeight, Path.Combine(OutputDir, fileName));
        report.shots.Add(new ShotRecord
        {
            file = fileName,
            category = category,
            weaponId = w.WeaponId,
            attachments = flags.ToString(),
            status = "ok",
            rightPalmErrMm = rightErrMm,
            leftPalmErrMm = leftErrMm,
            adsSightErrMm = sightErrMm,
            hasLeftGripAnchor = arms != null && arms.HasLeftGripAnchor,
            isUsingVerticalGrip = arms != null && arms.IsUsingVerticalGrip
        });
    }

    private static void CaptureFpHipModById(
        WeaponVisualCatalog catalog,
        PlayerCombatBridge combatBridge,
        string weaponId,
        Transform weaponPivot,
        Camera fpCam,
        WeaponAttachmentFlags flags,
        string fileName,
        VerificationReport report)
    {
        if (!catalog.TryGetWeapon(weaponId, out WeaponVisualEntry w) || !HasResourcePrefab(w.FirstPersonResourcePath))
        {
            AddMissing(report, fileName, "mod_fp", weaponId, flags.ToString());
            return;
        }

        PrepareFpWeapon(combatBridge, w, weaponPivot, fpCam, flags, ads: false, out FpWeaponArmsController arms, out float rightErrMm, out float leftErrMm, out _);
        RenderCameraToPng(fpCam, WideWidth, WideHeight, Path.Combine(OutputDir, fileName));
        report.shots.Add(new ShotRecord
        {
            file = fileName,
            category = "mod_fp",
            weaponId = w.WeaponId,
            attachments = flags.ToString(),
            status = "ok",
            rightPalmErrMm = rightErrMm,
            leftPalmErrMm = leftErrMm,
            hasLeftGripAnchor = arms != null && arms.HasLeftGripAnchor,
            isUsingVerticalGrip = arms != null && arms.IsUsingVerticalGrip
        });
    }

    private static void PrepareFpWeapon(
        PlayerCombatBridge combatBridge,
        WeaponVisualEntry w,
        Transform weaponPivot,
        Camera fpCam,
        WeaponAttachmentFlags flags,
        bool ads,
        out FpWeaponArmsController arms,
        out float rightErrMm,
        out float leftErrMm,
        out float sightErrMm)
    {
        rightErrMm = 0f;
        leftErrMm = 0f;
        sightErrMm = 0f;

        weaponPivot.localPosition = HipPivotLocalPos;
        weaponPivot.localRotation = Quaternion.identity;
        weaponPivot.localScale = Vector3.one;

        bool isFirearm = w.Slot == ActiveWeaponSlot.Firearm;
        if (isFirearm)
        {
            combatBridge.EquipWeaponsAndAttachments("melee_crowbar", w.WeaponId, flags, totalAmmo: 30, switchToFirearm: true);
        }
        else
        {
            combatBridge.EquipWeaponsAndAttachments(w.WeaponId, "gun_pistol_9mm", WeaponAttachmentFlags.None, totalAmmo: 0, switchToFirearm: false);
        }

        combatBridge.SetAimDownSightsInput(ads);
        combatBridge.SyncWeaponVisuals();

        bool hasOptic = (flags & (WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.Scope3x | WeaponAttachmentFlags.Scope6x)) != 0;
        if (ads && isFirearm)
        {
            Vector3 sightWorld = combatBridge.GetActiveAdsSightWorldPosition();
            Vector3 sightInPivot = Vector3.Scale(weaponPivot.InverseTransformPoint(sightWorld), weaponPivot.localScale);
            float targetZ = hasOptic ? w.AdsOpticPivotZ : w.AdsPivotZ;
            weaponPivot.localPosition = new Vector3(-sightInPivot.x, -sightInPivot.y, targetZ);
            weaponPivot.localRotation = Quaternion.identity;
            fpCam.fieldOfView = combatBridge.TargetAdsFov;

            Vector3 sightInCam = fpCam.transform.InverseTransformPoint(combatBridge.GetActiveAdsSightWorldPosition());
            sightErrMm = new Vector2(sightInCam.x, sightInCam.y).magnitude * 1000f;
        }
        else
        {
            weaponPivot.localPosition = HipPivotLocalPos;
            weaponPivot.localRotation = Quaternion.identity;
            fpCam.fieldOfView = BaseFov;
        }

        arms = combatBridge.FpArmsController;
        if (arms != null && arms.IsArmsVisible)
        {
            arms.SolveArmsNow(ads ? 1f : 0f);
            rightErrMm = Vector3.Distance(arms.RightPalmWorldPosition, arms.RightAnchorWorldPosition) * 1000f;
            if (arms.HasLeftGripAnchor)
            {
                leftErrMm = Vector3.Distance(arms.LeftPalmWorldPosition, arms.LeftAnchorWorldPosition) * 1000f;
            }
        }
    }

    private static void PositionFpHandCloseupCamera(Camera cam, Transform camTarget, FpWeaponArmsController arms, bool isFirearm)
    {
        cam.fieldOfView = 42f;
        if (arms == null || !arms.IsArmsVisible)
        {
            cam.transform.position = camTarget.TransformPoint(new Vector3(-0.35f, -0.05f, 0.25f));
            cam.transform.LookAt(camTarget.TransformPoint(new Vector3(0.22f, -0.18f, 0.45f)), Vector3.up);
            return;
        }

        Vector3 rAnchor = arms.RightAnchorWorldPosition;
        Vector3 lAnchor = arms.HasLeftGripAnchor ? arms.LeftAnchorWorldPosition : rAnchor;
        Vector3 focus = arms.HasLeftGripAnchor ? Vector3.Lerp(rAnchor, lAnchor, 0.50f) : rAnchor;
        float span = arms.HasLeftGripAnchor ? Vector3.Distance(rAnchor, lAnchor) : 0.14f;
        float dist = Mathf.Clamp(0.36f + (span * 0.85f), 0.38f, 0.72f);

        Vector3 offsetDir = isFirearm
            ? new Vector3(-0.82f, 0.34f, -0.46f).normalized
            : new Vector3(-0.76f, 0.36f, -0.54f).normalized;
        cam.transform.position = focus + (camTarget.TransformDirection(offsetDir) * dist);
        cam.transform.LookAt(focus, Vector3.up);
    }

    private static void CaptureExteriorModSuite(
        Scene scene,
        WeaponVisualCatalog catalog,
        Camera cam,
        VerificationReport report)
    {
        const WeaponAttachmentFlags carbineAll6 =
            WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.QuickMag |
            WeaponAttachmentFlags.LaserSight | WeaponAttachmentFlags.VerticalGrip | WeaponAttachmentFlags.TacticalStock;
        const WeaponAttachmentFlags sksAll6 =
            WeaponAttachmentFlags.MuzzleBrake | WeaponAttachmentFlags.Scope3x | WeaponAttachmentFlags.QuickMag |
            WeaponAttachmentFlags.TacticalLight | WeaponAttachmentFlags.VerticalGrip | WeaponAttachmentFlags.TacticalStock;
        const WeaponAttachmentFlags sniperAll6 =
            WeaponAttachmentFlags.MuzzleBrake | WeaponAttachmentFlags.Scope6x | WeaponAttachmentFlags.ExtendedMagazine |
            WeaponAttachmentFlags.TacticalLight | WeaponAttachmentFlags.Bipod | WeaponAttachmentFlags.TacticalStock;
        const WeaponAttachmentFlags smgAll6 =
            WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.QuickMag |
            WeaponAttachmentFlags.LaserSight | WeaponAttachmentFlags.VerticalGrip | WeaponAttachmentFlags.TacticalStock;
        const WeaponAttachmentFlags shotgunAll6 =
            WeaponAttachmentFlags.MuzzleBrake | WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.ExtendedMagazine |
            WeaponAttachmentFlags.TacticalLight | WeaponAttachmentFlags.VerticalGrip | WeaponAttachmentFlags.TacticalStock;
        const WeaponAttachmentFlags pistolAll4 =
            WeaponAttachmentFlags.MuzzleBrake | WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.QuickMag |
            WeaponAttachmentFlags.LaserSight;

        CaptureExteriorModWeapon(scene, catalog, cam, "gun_carbine_556", carbineAll6, "mod_ext_carbine_all6.png", report);
        CaptureExteriorModWeapon(scene, catalog, cam, "gun_dmr_sks", sksAll6, "mod_ext_sks_all6.png", report);
        CaptureExteriorModWeapon(scene, catalog, cam, "gun_sniper_308", sniperAll6, "mod_ext_sniper_all6.png", report);
        CaptureExteriorModWeapon(scene, catalog, cam, "gun_smg_9mm", smgAll6, "mod_ext_smg_all6.png", report);
        CaptureExteriorModWeapon(scene, catalog, cam, "gun_shotgun_12g", shotgunAll6, "mod_ext_shotgun_all6.png", report);
        CaptureExteriorModWeapon(scene, catalog, cam, "gun_pistol_9mm", pistolAll4, "mod_ext_pistol_all4.png", report);
    }

    private static void CaptureExteriorModWeapon(
        Scene scene,
        WeaponVisualCatalog catalog,
        Camera cam,
        string weaponId,
        WeaponAttachmentFlags flags,
        string fileName,
        VerificationReport report)
    {
        if (!catalog.TryGetWeapon(weaponId, out WeaponVisualEntry w))
        {
            AddMissing(report, fileName, "mod_ext", weaponId, flags.ToString());
            return;
        }

        GameObject prefab = Resources.Load<GameObject>(w.WorldResourcePath);
        if (prefab == null) prefab = Resources.Load<GameObject>(w.FirstPersonResourcePath);
        if (prefab == null)
        {
            AddMissing(report, fileName, "mod_ext", weaponId, flags.ToString());
            return;
        }

        GameObject stageRoot = new GameObject($"ExteriorModStage_{weaponId}");
        SceneManager.MoveGameObjectToScene(stageRoot, scene);
        stageRoot.transform.position = new Vector3(0f, 1.25f, 0f);
        try
        {
            GameObject weaponGo = UnityEngine.Object.Instantiate(prefab, stageRoot.transform, false);
            weaponGo.transform.localPosition = Vector3.zero;
            weaponGo.transform.localRotation = Quaternion.identity;
            weaponGo.transform.localScale = Vector3.one;
            ZseRenderingLayers.ApplyRendererLayerMask(weaponGo.transform, ZseRenderingLayers.WorldLightMask);

            WeaponAttachmentFlags[] singleFlags = WeaponCatalogConfig.GetSingleFlags();
            for (int i = 0; i < singleFlags.Length; i++)
            {
                WeaponAttachmentFlags sf = singleFlags[i];
                if ((flags & sf) == 0) continue;
                if (!catalog.TryGetAttachment(sf, out AttachmentVisualEntry att)) continue;
                if (string.IsNullOrWhiteSpace(att.MountAnchorName) || string.IsNullOrWhiteSpace(att.ResourcePath)) continue;

                Transform anchor = FindDescendant(weaponGo.transform, att.MountAnchorName);
                GameObject modPrefab = Resources.Load<GameObject>(att.ResourcePath);
                if (anchor == null || modPrefab == null) continue;

                GameObject modGo = UnityEngine.Object.Instantiate(modPrefab, anchor, false);
                modGo.name = $"Mounted_{sf}";
                modGo.transform.localPosition = Vector3.zero;
                modGo.transform.localRotation = Quaternion.identity;
                modGo.transform.localScale = Vector3.one;
                ZseRenderingLayers.ApplyRendererLayerMask(modGo.transform, ZseRenderingLayers.WorldLightMask);
            }

            Bounds b = ComputeCombinedBounds(weaponGo);
            cam.fieldOfView = 38f;
            float maxExtent = Mathf.Max(b.extents.x, b.extents.y, b.extents.z, 0.12f);
            float dist = (maxExtent / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad)) * 1.42f;
            Vector3 viewDir = new Vector3(0.76f, 0.32f, 0.56f).normalized;
            cam.transform.position = b.center + (viewDir * dist);
            cam.transform.LookAt(b.center, Vector3.up);

            RenderCameraToPng(cam, WideWidth, WideHeight, Path.Combine(OutputDir, fileName));
            report.shots.Add(new ShotRecord
            {
                file = fileName,
                category = "mod_ext",
                weaponId = weaponId,
                attachments = flags.ToString(),
                status = "ok"
            });
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(stageRoot);
        }
    }

    private static void CaptureThirdPersonSuite(
        Scene scene,
        WeaponVisualCatalog catalog,
        Camera cam,
        VerificationReport report)
    {
        GameObject survivorAsset = AssetDatabase.LoadAssetAtPath<GameObject>(SurvivorFbxPath);
        if (survivorAsset == null)
        {
            Debug.LogWarning("[ZSE] WeaponPoseScreenshotVerifier: Missing Char_Survivor_Hub.fbx for 3P captures.");
            return;
        }

        RuntimeAnimatorController controller =
            AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(SurvivorCoopControllerPath) ??
            AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(SurvivorHubControllerPath);

        CaptureThirdPersonHeld(scene, catalog, cam, survivorAsset, controller, "gun_pistol_9mm", WeaponAttachmentFlags.None, "tp_held_gun_pistol_9mm.png", report);
        CaptureThirdPersonHeld(scene, catalog, cam, survivorAsset, controller, "gun_carbine_556", WeaponAttachmentFlags.VerticalGrip, "tp_held_gun_carbine_556_vertgrip.png", report);
        CaptureThirdPersonHeld(scene, catalog, cam, survivorAsset, controller, "gun_dmr_sks", WeaponAttachmentFlags.None, "tp_held_gun_dmr_sks.png", report);
        CaptureThirdPersonHeld(scene, catalog, cam, survivorAsset, controller, "gun_sniper_308", WeaponAttachmentFlags.Scope6x, "tp_held_gun_sniper_308.png", report);
        CaptureThirdPersonHeld(scene, catalog, cam, survivorAsset, controller, "gun_shotgun_12g", WeaponAttachmentFlags.None, "tp_held_gun_shotgun_12g.png", report);
        CaptureThirdPersonHeld(scene, catalog, cam, survivorAsset, controller, "melee_baseball_bat", WeaponAttachmentFlags.None, "tp_held_melee_baseball_bat.png", report);
        CaptureThirdPersonHeld(scene, catalog, cam, survivorAsset, controller, "melee_sledgehammer", WeaponAttachmentFlags.None, "tp_held_melee_sledgehammer.png", report);
        CaptureThirdPersonHeld(scene, catalog, cam, survivorAsset, controller, "melee_machete", WeaponAttachmentFlags.None, "tp_held_melee_machete.png", report);
    }

    private static void CaptureThirdPersonHeld(
        Scene scene,
        WeaponVisualCatalog catalog,
        Camera cam,
        GameObject survivorAsset,
        RuntimeAnimatorController controller,
        string weaponId,
        WeaponAttachmentFlags flags,
        string fileName,
        VerificationReport report)
    {
        if (!catalog.TryGetWeapon(weaponId, out WeaponVisualEntry w) || !HasResourcePrefab(w.WorldResourcePath))
        {
            AddMissing(report, fileName, "tp_held", weaponId, flags.ToString());
            return;
        }

        GameObject survivorGo = (GameObject)PrefabUtility.InstantiatePrefab(survivorAsset, scene);
        survivorGo.name = $"VerifierSurvivor_{weaponId}";
        survivorGo.transform.position = Vector3.zero;
        survivorGo.transform.rotation = Quaternion.identity;
        try
        {
            Animator animator = survivorGo.GetComponent<Animator>() ?? survivorGo.GetComponentInChildren<Animator>(true);
            if (animator != null && controller != null)
            {
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }

            SurvivorAppearanceRig rig = survivorGo.GetComponent<SurvivorAppearanceRig>() ?? survivorGo.AddComponent<SurvivorAppearanceRig>();
            rig.AutoResolveReferencesIfNeeded();
            rig.ConfigureAnimator();

            bool isFirearm = w.Slot == ActiveWeaponSlot.Firearm;
            rig.ApplyWeaponLoadout(!isFirearm, isFirearm ? "melee_crowbar" : weaponId, isFirearm, isFirearm ? weaponId : "gun_pistol_9mm", flags);
            rig.SetHeldWeaponSlots(holdMeleeInHand: !isFirearm, holdFirearmInHand: isFirearm);

            int stance = !isFirearm ? 0 : (w.GripType == WeaponGripType.OneHandPistol ? 1 : 2);
            bool aimInPreview = isFirearm && w.GripType == WeaponGripType.OneHandPistol;
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                SetAnimatorIntIfPresent(animator, "WeaponStance", stance);
                SetAnimatorFloatIfPresent(animator, "Speed", 0f);
                SetAnimatorBoolIfPresent(animator, "IsAiming", aimInPreview);
                SetAnimatorBoolIfPresent(animator, "IsDowned", false);
                SetAnimatorBoolIfPresent(animator, "IsDead", false);
                for (int step = 0; step < 6; step++)
                {
                    animator.Update(0.05f);
                }
            }

            // Apply analytical 2-bone left-arm IK in Editor preview matching CoopRemotePlayerAvatar.HandleAnimatorIK
            bool hasLeftGrip = rig.TryGetHeldWeaponLeftGripAnchor(out Transform leftGrip, out bool isVertGrip);
            if (hasLeftGrip && animator != null && animator.isHuman && (stance == 2 || aimInPreview))
            {
                ApplyPreviewLeftArmIk(animator, leftGrip.position, survivorGo.transform);
            }

            ZseRenderingLayers.ApplyRendererLayerMask(survivorGo.transform, ZseRenderingLayers.CharacterMask);

            // Measure exact right-hand Anchor_Grip_R math error & left-hand distance after IK
            float tpRightErrMm = 0f;
            float tpLeftRawErrMm = 0f;
            GameObject activeHeldGo = isFirearm ? rig.ActiveFirearmWorldObject : rig.ActiveMeleeWorldObject;
            Transform anchorHandR = FindDescendant(survivorGo.transform, SurvivorAppearanceRig.AnchorHandRightName);
            if (anchorHandR == null && animator != null && animator.isHuman)
            {
                anchorHandR = animator.GetBoneTransform(HumanBodyBones.RightHand);
            }

            if (activeHeldGo != null && anchorHandR != null)
            {
                Transform gripR = FindDescendant(activeHeldGo.transform, "Anchor_Grip_R");
                if (gripR != null)
                {
                    Vector3 expectedGripWorld = anchorHandR.TransformPoint(w.WorldHandPos);
                    tpRightErrMm = Vector3.Distance(gripR.position, expectedGripWorld) * 1000f;
                }
            }

            if (hasLeftGrip && animator != null && animator.isHuman)
            {
                Transform leftHandBone = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                if (leftHandBone != null)
                {
                    tpLeftRawErrMm = Vector3.Distance(leftHandBone.position, leftGrip.position) * 1000f;
                }
            }

            cam.fieldOfView = 36f;
            Vector3 chestFocus = new Vector3(0.06f, 1.24f, 0.20f);
            cam.transform.position = chestFocus + new Vector3(1.18f, 0.30f, 1.38f);
            cam.transform.LookAt(chestFocus, Vector3.up);

            RenderCameraToPng(cam, CloseupWidth, CloseupHeight, Path.Combine(OutputDir, fileName));
            report.shots.Add(new ShotRecord
            {
                file = fileName,
                category = "tp_held",
                weaponId = weaponId,
                attachments = flags.ToString(),
                status = "ok",
                tpRightGripErrMm = tpRightErrMm,
                tpLeftGripRawErrMm = tpLeftRawErrMm,
                hasLeftGripAnchor = hasLeftGrip,
                isUsingVerticalGrip = isVertGrip
            });
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(survivorGo);
        }
    }

    private static void SetupStudioEnvironment(Scene scene, List<Material> tempMaterials)
    {
        // Neutral mid-grey floor & backdrop for high contrast on dark steel, walnut, olive polymer, gloves, and reticles
        Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material floorMat = new Material(litShader) { color = new Color(0.28f, 0.30f, 0.32f, 1f) };
        Material wallMat = new Material(litShader) { color = new Color(0.36f, 0.38f, 0.40f, 1f) };
        tempMaterials.Add(floorMat);
        tempMaterials.Add(wallMat);

        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "StudioFloor";
        floor.transform.position = Vector3.zero;
        floor.transform.localScale = new Vector3(3f, 1f, 3f);
        floor.GetComponent<Renderer>().sharedMaterial = floorMat;
        ZseRenderingLayers.ApplyRendererLayerMask(floor.transform, ZseRenderingLayers.EnvironmentMask);
        SceneManager.MoveGameObjectToScene(floor, scene);

        GameObject backWall = GameObject.CreatePrimitive(PrimitiveType.Quad);
        backWall.name = "StudioBackdrop";
        backWall.transform.position = new Vector3(0f, 2.2f, 6.0f);
        backWall.transform.localScale = new Vector3(14f, 6f, 1f);
        backWall.GetComponent<Renderer>().sharedMaterial = wallMat;
        ZseRenderingLayers.ApplyRendererLayerMask(backWall.transform, ZseRenderingLayers.EnvironmentMask);
        SceneManager.MoveGameObjectToScene(backWall, scene);

        // Daylight Key Light (affecting Environment + Characters + FP Viewmodels!)
        Light keyLight = CreateStudioDirectional(scene, "StudioKeyLight", new Vector3(36f, -38f, 0f), new Color(1.0f, 0.96f, 0.90f, 1f), 1.65f, LightShadows.Soft);
        ZseRenderingLayers.ConfigureLightRenderingLayers(keyLight, ZseRenderingLayers.WorldLightMask);

        // Cool Rim Light to trace edges of dark steel guns & black gloves cleanly
        Light rimLight = CreateStudioDirectional(scene, "StudioRimLight", new Vector3(22f, 148f, 0f), new Color(0.76f, 0.86f, 1.0f, 1f), 0.72f, LightShadows.None);
        ZseRenderingLayers.ConfigureLightRenderingLayers(rimLight, ZseRenderingLayers.WorldLightMask);

        // Soft Front-Left Fill Light so underside of pumps/vertgrips/finger curls are clearly readable
        Light fillLight = CreateStudioDirectional(scene, "StudioFillLight", new Vector3(10f, 38f, 0f), new Color(0.92f, 0.94f, 0.98f, 1f), 0.55f, LightShadows.None);
        ZseRenderingLayers.ConfigureLightRenderingLayers(fillLight, ZseRenderingLayers.WorldLightMask);
    }

    private static Light CreateStudioDirectional(Scene scene, string name, Vector3 euler, Color color, float intensity, LightShadows shadows)
    {
        GameObject go = new GameObject(name);
        SceneManager.MoveGameObjectToScene(go, scene);
        go.transform.rotation = Quaternion.Euler(euler);
        Light l = go.AddComponent<Light>();
        l.type = LightType.Directional;
        l.color = color;
        l.intensity = intensity;
        l.shadows = shadows;
        return l;
    }

    private static void ConfigureStudioCamera(Camera cam, Scene scene, float fov)
    {
        cam.scene = scene;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.24f, 0.26f, 0.28f, 1f);
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.02f;
        cam.farClipPlane = 60f;
        cam.cullingMask = ~0;
        cam.allowHDR = true;
    }

    private static void ConfigureCombatBridgeSerializedFields(PlayerCombatBridge bridge, Transform weaponPivot, Transform camTarget)
    {
        var so = new SerializedObject(bridge);
        SerializedProperty pivotProp = so.FindProperty("_weaponPivot");
        if (pivotProp != null) pivotProp.objectReferenceValue = weaponPivot;
        SerializedProperty originProp = so.FindProperty("_attackOriginOverride");
        if (originProp != null) originProp.objectReferenceValue = camTarget;
        SerializedProperty fovProp = so.FindProperty("_defaultBaseFov");
        if (fovProp != null) fovProp.floatValue = BaseFov;

        TextAsset combatJson = AssetDatabase.LoadAssetAtPath<TextAsset>(CombatConfigAssetPath);
        SerializedProperty combatProp = so.FindProperty("_combatConfigJson");
        if (combatProp != null && combatJson != null) combatProp.objectReferenceValue = combatJson;

        TextAsset weaponsJson = AssetDatabase.LoadAssetAtPath<TextAsset>(WeaponsConfigAssetPath);
        SerializedProperty weaponsProp = so.FindProperty("_weaponsConfigJson");
        if (weaponsProp != null && weaponsJson != null) weaponsProp.objectReferenceValue = weaponsJson;

        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void RenderCameraToPng(Camera cam, int width, int height, string outputPath)
    {
        RenderTexture rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
        rt.antiAliasing = 1;
        RenderTexture prevActive = RenderTexture.active;
        RenderTexture prevTarget = cam.targetTexture;
        Texture2D tex = null;
        try
        {
            cam.targetTexture = rt;
            RenderTexture.active = rt;
            cam.Render();

            tex = new Texture2D(width, height, TextureFormat.RGB24, mipChain: false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            byte[] png = tex.EncodeToPNG();
            File.WriteAllBytes(outputPath, png);
        }
        finally
        {
            cam.targetTexture = prevTarget;
            RenderTexture.active = prevActive;
            RenderTexture.ReleaseTemporary(rt);
            if (tex != null) UnityEngine.Object.DestroyImmediate(tex);
        }
    }

    private static Bounds ComputeCombinedBounds(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(includeInactive: false);
        bool any = false;
        Bounds combined = default;
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null || !r.enabled) continue;
            if (!any)
            {
                combined = r.bounds;
                any = true;
            }
            else
            {
                combined.Encapsulate(r.bounds);
            }
        }

        return any ? combined : new Bounds(root.transform.position, Vector3.one * 0.4f);
    }

    private static bool HasResourcePrefab(string resourcePath)
    {
        return !string.IsNullOrWhiteSpace(resourcePath) && Resources.Load<GameObject>(resourcePath) != null;
    }

    private static void AddMissing(VerificationReport report, string fileName, string category, string weaponId, string attachments)
    {
        report.shots.Add(new ShotRecord
        {
            file = fileName,
            category = category,
            weaponId = weaponId,
            attachments = attachments,
            status = "missing_prefab"
        });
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

    private static void ApplyPreviewLeftArmIk(Animator animator, Vector3 targetWorldPos, Transform characterRoot)
    {
        if (animator == null || !animator.isHuman) return;
        Transform upper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform lower = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform hand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        if (upper == null || lower == null || hand == null) return;

        Vector3 a = upper.position;
        float l1 = Vector3.Distance(upper.position, lower.position);
        float l2 = Vector3.Distance(lower.position, hand.position);
        if (l1 < 0.05f || l2 < 0.05f) return;

        // Place wrist slightly back toward shoulder so palm/fingers wrap target cleanly
        Vector3 toTarget = targetWorldPos - a;
        float maxReach = (l1 + l2) * 0.992f;
        float minReach = Mathf.Abs(l1 - l2) + 0.02f;
        float dist = Mathf.Clamp(toTarget.magnitude, minReach, maxReach);
        Vector3 dir = toTarget.sqrMagnitude > 1e-6f ? toTarget.normalized : characterRoot.forward;

        Vector3 poleWorld = a + (-characterRoot.right * 0.35f) + (Vector3.down * 0.45f) + (-characterRoot.forward * 0.20f);
        Vector3 toPole = poleWorld - a;
        Vector3 bendDir = toPole - dir * Vector3.Dot(toPole, dir);
        bendDir = bendDir.sqrMagnitude > 1e-6f ? bendDir.normalized : Vector3.down;

        float cosA = Mathf.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist), -1f, 1f);
        float sinA = Mathf.Sqrt(Mathf.Max(0f, 1f - cosA * cosA));
        Vector3 elbowPos = a + (dir * (cosA * l1)) + (bendDir * (sinA * l1));
        Vector3 handPos = a + (dir * dist);

        Vector3 curUpperDir = (lower.position - upper.position).normalized;
        Vector3 desUpperDir = (elbowPos - a).normalized;
        if (curUpperDir.sqrMagnitude > 1e-5f && desUpperDir.sqrMagnitude > 1e-5f)
        {
            upper.rotation = Quaternion.FromToRotation(curUpperDir, desUpperDir) * upper.rotation;
        }

        Vector3 curLowerDir = (hand.position - lower.position).normalized;
        Vector3 desLowerDir = (handPos - lower.position).normalized;
        if (curLowerDir.sqrMagnitude > 1e-5f && desLowerDir.sqrMagnitude > 1e-5f)
        {
            lower.rotation = Quaternion.FromToRotation(curLowerDir, desLowerDir) * lower.rotation;
        }
    }

    private static void SetAnimatorIntIfPresent(Animator anim, string paramName, int value)
    {
        if (HasAnimatorParam(anim, paramName, AnimatorControllerParameterType.Int))
        {
            anim.SetInteger(paramName, value);
        }
    }

    private static void SetAnimatorFloatIfPresent(Animator anim, string paramName, float value)
    {
        if (HasAnimatorParam(anim, paramName, AnimatorControllerParameterType.Float))
        {
            anim.SetFloat(paramName, value);
        }
    }

    private static void SetAnimatorBoolIfPresent(Animator anim, string paramName, bool value)
    {
        if (HasAnimatorParam(anim, paramName, AnimatorControllerParameterType.Bool))
        {
            anim.SetBool(paramName, value);
        }
    }

    private static bool HasAnimatorParam(Animator anim, string name, AnimatorControllerParameterType type)
    {
        AnimatorControllerParameter[] parameters = anim.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].type == type && string.Equals(parameters[i].name, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
