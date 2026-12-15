using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.AI.Navigation;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

public static class Sprint2VerticalSliceBuilder
{
    private const string TexRoot = "Assets/_Project/Art/Textures";
    private const string MatRoot = "Assets/_Project/Art/Materials";
    private const string EnvModelRoot = "Assets/_Project/Art/Models/Environment";
    private const string CharModelRoot = "Assets/_Project/Art/Models/CharactersAndWeapons";
    private const string ScenePath = "Assets/_Project/Scenes/Greybox_Bootstrap.unity";
    private const string VolumeProfilePath = "Assets/_Project/Settings/BootstrapVolumeProfile.asset";

    public static string BuildAll()
    {
        ConfigureTextureImporters();
        Dictionary<string, Material> mats = CreateOrUpdatePbrMaterials();
        ConfigureUrpAndVolume();

        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        AssembleVerticalSliceScene(mats);

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        return $"Sprint2VerticalSliceBuilder OK: {mats.Count} PBR materials built, Lindenstrasse vertical slice assembled, NavMesh baked & scene saved.";
    }

    // -----------------------------------------------------------------------
    // 1. Texture Import Settings (NormalMap, Linear Mask/AO, Panoramic Skybox)
    // -----------------------------------------------------------------------
    private static void ConfigureTextureImporters()
    {
        if (!AssetDatabase.IsValidFolder(TexRoot)) return;
        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { TexRoot });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) continue;

            string fileName = Path.GetFileNameWithoutExtension(path);
            bool dirty = false;

            if (fileName.EndsWith("_Normal", StringComparison.OrdinalIgnoreCase))
            {
                if (importer.textureType != TextureImporterType.NormalMap) { importer.textureType = TextureImporterType.NormalMap; dirty = true; }
                if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
                if (importer.anisoLevel != 8) { importer.anisoLevel = 8; dirty = true; }
            }
            else if (fileName.EndsWith("_MetallicSmoothness", StringComparison.OrdinalIgnoreCase) ||
                     fileName.EndsWith("_AO", StringComparison.OrdinalIgnoreCase))
            {
                if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
                if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
            }
            else if (fileName.StartsWith("T_Sky_", StringComparison.OrdinalIgnoreCase))
            {
                if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                if (importer.maxTextureSize < 2048) { importer.maxTextureSize = 2048; dirty = true; }
                if (importer.wrapModeU != TextureWrapMode.Repeat) { importer.wrapModeU = TextureWrapMode.Repeat; dirty = true; }
                if (importer.wrapModeV != TextureWrapMode.Clamp) { importer.wrapModeV = TextureWrapMode.Clamp; dirty = true; }
            }
            else
            {
                if (!importer.sRGBTexture) { importer.sRGBTexture = true; dirty = true; }
                if (importer.anisoLevel != 8) { importer.anisoLevel = 8; dirty = true; }
                if (fileName.StartsWith("T_Sign", StringComparison.OrdinalIgnoreCase))
                {
                    if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
                }
                else if (importer.wrapMode != TextureWrapMode.Repeat)
                {
                    importer.wrapMode = TextureWrapMode.Repeat;
                    dirty = true;
                }
            }

            if (dirty)
            {
                importer.SaveAndReimport();
            }
        }
    }

    // -----------------------------------------------------------------------
    // 2. URP Lit PBR Material Library
    // -----------------------------------------------------------------------
    private static Dictionary<string, Material> CreateOrUpdatePbrMaterials()
    {
        EnsureFolder("Assets/_Project/Art");
        EnsureFolder(MatRoot);

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        Shader skyPanoramic = Shader.Find("Skybox/Panoramic");

        var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

        // Textured PBR environment sets (Nano Banana Albedo + Baked Normal + MetallicSmoothness + AO)
        dict["Mat_Asphalt"] = BuildTexturedLit("Mat_Asphalt", urpLit, "T_Asphalt", new Color(1.42f, 1.45f, 1.50f, 1f), 0.0f, 0.70f, 1.15f, new Vector2(12f, 12f));
        dict["Mat_ClinkerBrick"] = BuildTexturedLit("Mat_ClinkerBrick", urpLit, "T_ClinkerBrick", new Color(1.18f, 1.16f, 1.14f, 1f), 0.0f, 0.45f, 1.15f, Vector2.one);
        dict["Mat_Plaster"] = BuildTexturedLit("Mat_Plaster", urpLit, "T_Plaster", new Color(1.12f, 1.12f, 1.10f, 1f), 0.0f, 0.36f, 0.90f, Vector2.one);
        dict["Mat_RoofSlate"] = BuildTexturedLit("Mat_RoofSlate", urpLit, "T_RoofSlate", new Color(1.25f, 1.28f, 1.32f, 1f), 0.06f, 0.52f, 1.15f, Vector2.one);
        dict["Mat_Concrete"] = BuildTexturedLit("Mat_Concrete", urpLit, "T_Concrete", new Color(1.15f, 1.15f, 1.14f, 1f), 0.0f, 0.42f, 0.95f, Vector2.one);
        dict["Mat_Hedge"] = BuildTexturedLit("Mat_Hedge", urpLit, "T_Hedge", new Color(1.30f, 1.35f, 1.28f, 1f), 0.0f, 0.30f, 1.05f, Vector2.one);
        dict["Mat_MetalDark"] = BuildTexturedLit("Mat_MetalDark", urpLit, "T_MetalDark", new Color(1.10f, 1.12f, 1.15f, 1f), 0.62f, 0.62f, 0.95f, Vector2.one);
        dict["Mat_WoodWeathered"] = BuildTexturedLit("Mat_WoodWeathered", urpLit, "T_WoodWeathered", new Color(1.25f, 1.20f, 1.15f, 1f), 0.0f, 0.34f, 1.10f, Vector2.one);

        // Hero Graphic Signs (Linden-Apotheke & Sperrzone Sektor 01)
        Material signApo = BuildTexturedLit("Mat_SignApotheke", urpLit, "T_SignApotheke", Color.white, 0.14f, 0.50f, 0.45f, Vector2.one);
        Texture2D apoTex = LoadTex("T_SignApotheke_Albedo");
        if (apoTex != null)
        {
            signApo.EnableKeyword("_EMISSION");
            signApo.SetTexture("_EmissionMap", apoTex);
            signApo.SetColor("_EmissionColor", new Color(1.65f, 1.60f, 1.54f, 1f));
        }
        dict["Mat_SignApotheke"] = signApo;

        Material signQ = BuildTexturedLit("Mat_SignQuarantine", urpLit, "T_SignQuarantine", Color.white, 0.16f, 0.44f, 0.55f, Vector2.one);
        Texture2D qTex = LoadTex("T_SignQuarantine_Albedo");
        if (qTex != null)
        {
            signQ.EnableKeyword("_EMISSION");
            signQ.SetTexture("_EmissionMap", qTex);
            signQ.SetColor("_EmissionColor", new Color(0.28f, 0.24f, 0.12f, 1f));
        }
        dict["Mat_SignQuarantine"] = signQ;

        // Stylized Clean-Gritty Accent & Character/Prop Materials (all palette-locked!)
        dict["Mat_WindowDark"] = BuildSolidLit("Mat_WindowDark", urpLit, new Color(0.07f, 0.10f, 0.14f, 1f), 0.35f, 0.88f, null, null);
        dict["Mat_WindowWarmDim"] = BuildEmissiveLit("Mat_WindowWarmDim", urpLit, new Color(0.32f, 0.25f, 0.18f, 1f), new Color(1.0f, 0.76f, 0.44f, 1f) * 0.68f, 0.1f, 0.65f);
        dict["Mat_EmissiveRedCross"] = BuildEmissiveLit("Mat_EmissiveRedCross", urpLit, ZseArtPalette.MedicalInfectionRed, ZseArtPalette.MedicalInfectionRed * 2.8f, 0.1f, 0.55f);
        dict["Mat_AmberEmissive"] = BuildEmissiveLit("Mat_AmberEmissive", urpLit, ZseArtPalette.QuarantineAmber, ZseArtPalette.QuarantineAmber * 2.6f, 0.1f, 0.55f);
        dict["Mat_LampEmissive"] = BuildEmissiveLit("Mat_LampEmissive", urpLit, ZseArtPalette.StreetLampWarm, ZseArtPalette.StreetLampWarm * 3.2f, 0.0f, 0.50f);
        dict["Mat_TritiumSight"] = BuildEmissiveLit("Mat_TritiumSight", urpLit, ZseArtPalette.TritiumGreen, ZseArtPalette.TritiumGreen * 3.2f, 0.0f, 0.50f);

        Texture2D metalNorm = LoadTex("T_MetalDark_Normal");
        Texture2D plasterNorm = LoadTex("T_Plaster_Normal");
        Texture2D hedgeNorm = LoadTex("T_Hedge_Normal");

        dict["Mat_CarBody"] = BuildSolidLit("Mat_CarBody", urpLit, new Color(0.24f, 0.29f, 0.34f, 1f), 0.48f, 0.54f, metalNorm, 0.45f);
        dict["Mat_RubberDark"] = BuildSolidLit("Mat_RubberDark", urpLit, new Color(0.11f, 0.12f, 0.14f, 1f), 0.05f, 0.24f, plasterNorm, 0.5f);
        dict["Mat_RoadPaint"] = BuildSolidLit("Mat_RoadPaint", urpLit, ZseArtPalette.OffWhitePaint, 0.0f, 0.22f, LoadTex("T_Asphalt_Normal"), 0.8f);
        dict["Mat_Sandbag"] = BuildSolidLit("Mat_Sandbag", urpLit, new Color(0.46f, 0.43f, 0.35f, 1f), 0.0f, 0.14f, plasterNorm, 0.9f);
        dict["Mat_QuarantineYellow"] = BuildSolidLit("Mat_QuarantineYellow", urpLit, ZseArtPalette.QuarantineAmber, 0.15f, 0.36f, metalNorm, 0.5f);

        // Late-Autumn Foliage Canopies
        dict["Mat_AutumnFoliageOchre"] = BuildSolidLit("Mat_AutumnFoliageOchre", urpLit, ZseArtPalette.AutumnFoliageOchre, 0.0f, 0.18f, hedgeNorm, 0.9f);
        dict["Mat_AutumnFoliageRust"] = BuildSolidLit("Mat_AutumnFoliageRust", urpLit, ZseArtPalette.AutumnFoliageRust, 0.0f, 0.18f, hedgeNorm, 0.9f);

        // Zombies & Survivor (clean-gritty stylized silhouettes)
        dict["Mat_ZombieSkin"] = BuildSolidLit("Mat_ZombieSkin", urpLit, ZseArtPalette.ZombieSkinPale, 0.0f, 0.22f, plasterNorm, 0.45f);
        dict["Mat_ZombieCoatWalker"] = BuildSolidLit("Mat_ZombieCoatWalker", urpLit, new Color(0.27f, 0.31f, 0.26f, 1f), 0.0f, 0.18f, plasterNorm, 0.65f);
        dict["Mat_ZombieCoatRunner"] = BuildSolidLit("Mat_ZombieCoatRunner", urpLit, new Color(0.46f, 0.19f, 0.17f, 1f), 0.0f, 0.22f, plasterNorm, 0.65f);
        dict["Mat_ZombiePants"] = BuildSolidLit("Mat_ZombiePants", urpLit, ZseArtPalette.CoolShadowBase, 0.0f, 0.16f, plasterNorm, 0.55f);
        dict["Mat_BloodStain"] = BuildSolidLit("Mat_BloodStain", urpLit, ZseArtPalette.BloodStainDark, 0.05f, 0.42f, plasterNorm, 0.35f);

        dict["Mat_SurvivorJacket"] = BuildSolidLit("Mat_SurvivorJacket", urpLit, ZseArtPalette.HedgeMoss, 0.0f, 0.22f, plasterNorm, 0.60f);
        dict["Mat_SurvivorPants"] = BuildSolidLit("Mat_SurvivorPants", urpLit, ZseArtPalette.AsphaltSlate, 0.0f, 0.18f, plasterNorm, 0.55f);
        dict["Mat_SurvivorSkin"] = BuildSolidLit("Mat_SurvivorSkin", urpLit, new Color(0.72f, 0.58f, 0.48f, 1f), 0.0f, 0.28f, null, null);
        dict["Mat_BackpackLeather"] = BuildSolidLit("Mat_BackpackLeather", urpLit, ZseArtPalette.ClinkerRust, 0.0f, 0.32f, plasterNorm, 0.70f);

        // First-Person Weapons
        dict["Mat_WeaponSteel"] = BuildTexturedLit("Mat_WeaponSteel", urpLit, "T_MetalDark", new Color(0.78f, 0.82f, 0.86f, 1f), 0.85f, 0.68f, 0.65f, new Vector2(2f, 2f));
        dict["Mat_WeaponGrip"] = BuildSolidLit("Mat_WeaponGrip", urpLit, new Color(0.14f, 0.16f, 0.18f, 1f), 0.12f, 0.28f, plasterNorm, 0.65f);
        dict["Mat_WeaponAccentRed"] = BuildSolidLit("Mat_WeaponAccentRed", urpLit, ZseArtPalette.MedicalInfectionRed, 0.25f, 0.42f, metalNorm, 0.45f);

        // Panoramic Late-Autumn Skybox Material
        Material skyMat = LoadOrCreateMaterial("Mat_Sky_LateAutumnDusk", skyPanoramic);
        Texture2D skyTex = LoadTex("T_Sky_LateAutumnDusk");
        if (skyTex != null)
        {
            skyMat.SetTexture("_MainTex", skyTex);
            skyMat.SetFloat("_Exposure", 1.05f);
            skyMat.SetFloat("_Rotation", 145f);
            skyMat.SetColor("_Tint", new Color(0.56f, 0.56f, 0.55f, 1f));
            EditorUtility.SetDirty(skyMat);
        }
        dict["Mat_Sky_LateAutumnDusk"] = skyMat;

        AssetDatabase.SaveAssets();
        return dict;
    }

    // -----------------------------------------------------------------------
    // 3. URP Forward+ Asset & Global Post-Processing Volume (ACES + Bloom + SplitToning)
    // -----------------------------------------------------------------------
    private static void ConfigureUrpAndVolume()
    {
        var urpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
        if (urpAsset != null)
        {
            urpAsset.supportsHDR = true;
            urpAsset.shadowDistance = 95f;
            urpAsset.shadowCascadeCount = 4;
            EditorUtility.SetDirty(urpAsset);
        }

        VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, VolumeProfilePath);
        }

        Tonemapping tm = GetOrAddOverride<Tonemapping>(profile);
        tm.active = true;
        tm.mode.overrideState = true;
        tm.mode.value = TonemappingMode.ACES;

        Bloom bloom = GetOrAddOverride<Bloom>(profile);
        bloom.active = true;
        bloom.threshold.overrideState = true;
        bloom.threshold.value = 1.05f;
        bloom.intensity.overrideState = true;
        bloom.intensity.value = 0.36f;
        bloom.scatter.overrideState = true;
        bloom.scatter.value = 0.68f;

        ColorAdjustments colorAdj = GetOrAddOverride<ColorAdjustments>(profile);
        colorAdj.active = true;
        colorAdj.postExposure.overrideState = true;
        colorAdj.postExposure.value = 0.28f;
        colorAdj.contrast.overrideState = true;
        colorAdj.contrast.value = 9f;
        colorAdj.saturation.overrideState = true;
        colorAdj.saturation.value = 8f;

        Vignette vig = GetOrAddOverride<Vignette>(profile);
        vig.active = true;
        vig.color.overrideState = true;
        vig.color.value = ZseArtPalette.CoolShadowBase;
        vig.intensity.overrideState = true;
        vig.intensity.value = 0.24f;
        vig.smoothness.overrideState = true;
        vig.smoothness.value = 0.44f;

        SplitToning split = GetOrAddOverride<SplitToning>(profile);
        split.active = true;
        split.shadows.overrideState = true;
        split.shadows.value = ZseArtPalette.CoolShadowBase;
        split.highlights.overrideState = true;
        split.highlights.value = ZseArtPalette.AutumnSunWarm;
        split.balance.overrideState = true;
        split.balance.value = -10f;

        ChromaticAberration chroma = GetOrAddOverride<ChromaticAberration>(profile);
        chroma.active = true;
        chroma.intensity.overrideState = true;
        chroma.intensity.value = 0.03f;

        FilmGrain grain = GetOrAddOverride<FilmGrain>(profile);
        grain.active = true;
        grain.type.overrideState = true;
        grain.type.value = FilmGrainLookup.Thin1;
        grain.intensity.overrideState = true;
        grain.intensity.value = 0.14f;

        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
    }

    // -----------------------------------------------------------------------
    // 4. Scene Assembly: Transform Greybox_Bootstrap into Lindenstraße Vertical Slice
    // -----------------------------------------------------------------------
    private static void AssembleVerticalSliceScene(Dictionary<string, Material> mats)
    {
        // A) Camera Post-Processing & Skybox
        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            var camData = mainCam.GetComponent<UniversalAdditionalCameraData>();
            if (camData != null)
            {
                camData.renderPostProcessing = true;
                camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                camData.volumeLayerMask = ~0;
            }
            mainCam.clearFlags = CameraClearFlags.Skybox;
        }

        RenderSettings.skybox = mats["Mat_Sky_LateAutumnDusk"];
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = ZseArtPalette.AutumnSkyAmbient;
        RenderSettings.ambientEquatorColor = ZseArtPalette.AutumnEquatorAmbient;
        RenderSettings.ambientGroundColor = ZseArtPalette.AutumnGroundAmbient;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = ZseArtPalette.AutumnFogMist;
        RenderSettings.fogDensity = 0.0085f;

        // Sun Light (warm low late-autumn sun raking from SW across BOTH Linden-Apotheke & street!)
        GameObject sunGo = GameObject.Find("SunLight");
        Light sunLight = sunGo != null ? sunGo.GetComponent<Light>() : null;
        if (sunLight != null)
        {
            sunLight.color = ZseArtPalette.AutumnSunWarm;
            sunLight.intensity = 2.15f;
            sunLight.shadows = LightShadows.Soft;
            sunLight.shadowStrength = 0.66f;
            sunGo.transform.rotation = Quaternion.Euler(32f, 224f, 0f);
        }

        // B) Environment Transformation (keep existing collider footprints & NavMeshSurface intact!)
        GameObject envRoot = GameObject.Find("Environment");
        if (envRoot == null) throw new Exception("Environment root missing!");

        // Clean previous Sprint2 visual containers if re-running builder idempotently
        DestroyChildIfExists(envRoot.transform, "Sprint2_ArtDressing");
        var artRoot = new GameObject("Sprint2_ArtDressing");
        artRoot.transform.SetParent(envRoot.transform, false);

        // Ground_Asphalt -> apply seamless Nano Banana PBR Asphalt
        Transform groundTf = envRoot.transform.Find("Ground_Asphalt");
        if (groundTf != null)
        {
            MeshRenderer gr = groundTf.GetComponent<MeshRenderer>();
            if (gr != null) gr.sharedMaterial = mats["Mat_Asphalt"];
        }

        // Street markings, sidewalks, curbs, manholes, storm grates
        GameObject markings = SpawnModel(EnvModelRoot + "/Env_StreetMarkings.fbx", "StreetMarkings_Lindenstrasse", artRoot.transform, Vector3.zero, Quaternion.identity, mats, addCollider: false);
        MarkStaticVisual(markings);

        // Replace 4 Greybox Buildings visually with our detailed Blender 5.0 buildings!
        // Rotate 180 deg on Y so Blender X/Y mirror maps EVERY hero storefront (LINDEN-APOTHEKE, Rowhouse stoop, Garage doors) straight onto Lindenstraße!
        Quaternion faceStreet = Quaternion.Euler(0f, 180f, 0f);
        SwapGreyboxWithModel(envRoot.transform, "Building_Rowhouse_West", EnvModelRoot + "/Env_Rowhouse_West.fbx", new Vector3(-20f, 0f, -6f), faceStreet, mats, artRoot.transform);
        SwapGreyboxWithModel(envRoot.transform, "Building_Pharmacy_East", EnvModelRoot + "/Env_Pharmacy_East.fbx", new Vector3(19f, 0f, 6f), faceStreet, mats, artRoot.transform);
        SwapGreyboxWithModel(envRoot.transform, "Building_Garage_NW", EnvModelRoot + "/Env_Garage_NW.fbx", new Vector3(-16f, 0f, 18f), faceStreet, mats, artRoot.transform);
        SwapGreyboxWithModel(envRoot.transform, "Building_House_SE", EnvModelRoot + "/Env_House_SE.fbx", new Vector3(18f, 0f, -17f), faceStreet, mats, artRoot.transform);

        // Pharmacy Neon Red Cross flickering PointLight centered directly on the projecting red cross box!
        Light pharmacyLight = CreatePointLight("Light_PharmacyRedCross", artRoot.transform, new Vector3(12.0f, 4.2f, 10.4f), ZseArtPalette.MedicalInfectionRed, 12.0f, 14f);

        // Replace 5 Greybox Cover Cubes visually with authentic European suburban quarantine cover!
        HideMeshKeepCollider(envRoot.transform, "Cover_StreetBarrier_Center");
        SpawnModel(EnvModelRoot + "/Prop_JerseyBarrier.fbx", "Barrier_Center_W", artRoot.transform, new Vector3(-1.85f, 0f, -5.0f), Quaternion.Euler(0f, 8f, 0f), mats, false);
        SpawnModel(EnvModelRoot + "/Prop_JerseyBarrier.fbx", "Barrier_Center_E", artRoot.transform, new Vector3(1.45f, 0f, -5.0f), Quaternion.Euler(0f, -6f, 0f), mats, false);
        SpawnModel(EnvModelRoot + "/Prop_SandbagCluster.fbx", "Sandbags_Center", artRoot.transform, new Vector3(0.0f, 0f, -5.65f), Quaternion.identity, mats, false);

        HideMeshKeepCollider(envRoot.transform, "Cover_Hedge_West");
        SpawnModel(EnvModelRoot + "/Prop_HedgeWall.fbx", "Hedge_West_Art", artRoot.transform, new Vector3(-8.0f, 0f, -15.0f), Quaternion.identity, mats, false);

        HideMeshKeepCollider(envRoot.transform, "Cover_Hedge_North");
        SpawnModel(EnvModelRoot + "/Prop_HedgeWall.fbx", "Hedge_North_Art", artRoot.transform, new Vector3(4.0f, 0f, 14.0f), Quaternion.identity, mats, false);

        HideMeshKeepCollider(envRoot.transform, "Cover_CrateCluster_Mid");
        SpawnModel(EnvModelRoot + "/Prop_SandbagCluster.fbx", "Cover_Mid_SandbagsA", artRoot.transform, new Vector3(7.0f, 0f, -3.0f), Quaternion.Euler(0f, 25f, 0f), mats, false);
        SpawnModel(EnvModelRoot + "/Prop_JerseyBarrier.fbx", "Cover_Mid_Barrier", artRoot.transform, new Vector3(7.1f, 0f, -2.1f), Quaternion.Euler(0f, 92f, 0f), mats, false);

        HideMeshKeepCollider(envRoot.transform, "Cover_Wall_Courtyard");
        SpawnModel(EnvModelRoot + "/Prop_PerimeterWall_10m.fbx", "Cover_Courtyard_Wall", artRoot.transform, new Vector3(-6.0f, 0f, 6.0f), Quaternion.Euler(0f, 90f, 0f), mats, false, new Vector3(0.8f, 0.72f, 0.9f));

        // Hero Abandoned European Cars (dramatic street storytelling, carefully off the spawn +Z line & clear of NavMesh bottlenecks!)
        SpawnModel(EnvModelRoot + "/Prop_AbandonedCar.fbx", "Car_Wreck_SouthEast", artRoot.transform, new Vector3(5.6f, 0f, -14.2f), Quaternion.Euler(0f, 118f, 0f), mats, addCollider: true);
        SpawnModel(EnvModelRoot + "/Prop_AbandonedCar.fbx", "Car_Wreck_NorthWest", artRoot.transform, new Vector3(-6.6f, 0f, 19.8f), Quaternion.Euler(0f, -64f, 0f), mats, addCollider: true);

        // German Wheelie Bins along sidewalks
        SpawnModel(EnvModelRoot + "/Prop_GarbageBin_DE.fbx", "Bin_Rowhouse_01", artRoot.transform, new Vector3(-13.2f, 0.08f, -10.5f), Quaternion.Euler(0f, 82f, 0f), mats, false);
        SpawnModel(EnvModelRoot + "/Prop_GarbageBin_DE.fbx", "Bin_Rowhouse_02", artRoot.transform, new Vector3(-13.1f, 0.08f, -9.6f), Quaternion.Euler(0f, 95f, 0f), mats, false);
        SpawnModel(EnvModelRoot + "/Prop_GarbageBin_DE.fbx", "Bin_Pharmacy_01", artRoot.transform, new Vector3(12.6f, 0.08f, 1.5f), Quaternion.Euler(0f, -90f, 0f), mats, false);

        // 6 German Suburban Street Lamps with Forward+ warm SpotLights! (arms reach inward over street!)
        var streetLights = new List<Light>();
        var lampSpecs = new (Vector3 pos, float yaw)[]
        {
            (new Vector3(-6.6f, 0.08f, -20.0f), 180f),
            (new Vector3(6.6f, 0.08f, -10.0f), 0f),
            (new Vector3(-6.6f, 0.08f, 0.0f), 180f),
            (new Vector3(6.6f, 0.08f, 9.5f), 0f),
            (new Vector3(-6.6f, 0.08f, 20.0f), 180f),
            (new Vector3(6.6f, 0.08f, 25.0f), 0f),
        };
        for (int i = 0; i < lampSpecs.Length; i++)
        {
            var spec = lampSpecs[i];
            GameObject lamp = SpawnModel(EnvModelRoot + "/Prop_StreetLamp.fbx", $"StreetLamp_{i + 1:00}", artRoot.transform, spec.pos, Quaternion.Euler(0f, spec.yaw, 0f), mats, false);
            Vector3 bulbOffset = Quaternion.Euler(0f, spec.yaw, 0f) * new Vector3(-1.55f, 5.95f, 0f);
            Light spot = CreateSpotLight($"LampLight_{i + 1:00}", lamp.transform, bulbOffset, Quaternion.Euler(90f, 0f, 0f), ZseArtPalette.StreetLampWarm, 14.0f, 16f, 88f, false);
            streetLights.Add(spot);
        }

        // Stylized Late-Autumn Trees inside yards & lining the quarantine perimeter!
        var treeSpecs = new (string model, Vector3 pos, float yaw, float scale)[]
        {
            ("Prop_AutumnTree_Oak.fbx", new Vector3(-26.5f, 0f, -21.5f), 22f, 1.05f),
            ("Prop_AutumnTree_Pine.fbx", new Vector3(-28.0f, 0f, 8.5f), 110f, 1.12f),
            ("Prop_AutumnTree_Oak.fbx", new Vector3(26.8f, 0f, -5.0f), 48f, 1.15f),
            ("Prop_AutumnTree_Oak.fbx", new Vector3(25.5f, 0f, 21.0f), 160f, 1.08f),
            ("Prop_AutumnTree_Pine.fbx", new Vector3(-26.0f, 0f, 27.5f), 75f, 1.20f),
            ("Prop_AutumnTree_Oak.fbx", new Vector3(-11.5f, 0f, -26.0f), 205f, 0.92f),
            ("Prop_AutumnTree_Pine.fbx", new Vector3(13.5f, 0f, -27.5f), 35f, 1.05f),
            ("Prop_AutumnTree_Oak.fbx", new Vector3(-12.5f, 0f, 28.5f), 140f, 0.96f),
            ("Prop_AutumnTree_Pine.fbx", new Vector3(13.0f, 0f, 28.0f), 310f, 1.02f),
        };
        for (int i = 0; i < treeSpecs.Length; i++)
        {
            var t = treeSpecs[i];
            SpawnModel(EnvModelRoot + "/" + t.model, $"AutumnTree_{i + 1:00}", artRoot.transform, t.pos, Quaternion.Euler(0f, t.yaw, 0f), mats, false, Vector3.one * t.scale);
        }

        // Replace 4 Greybox Perimeter Walls visually with detailed Quarantine Blast-Walls!
        HideMeshKeepCollider(envRoot.transform, "Perimeter_North");
        HideMeshKeepCollider(envRoot.transform, "Perimeter_South");
        HideMeshKeepCollider(envRoot.transform, "Perimeter_East");
        HideMeshKeepCollider(envRoot.transform, "Perimeter_West");
        for (int seg = -3; seg <= 3; seg++)
        {
            float c = seg * 10f;
            SpawnModel(EnvModelRoot + "/Prop_PerimeterWall_10m.fbx", $"Wall_N_{seg + 4}", artRoot.transform, new Vector3(c, 0f, 34.4f), Quaternion.Euler(0f, 180f, 0f), mats, false);
            SpawnModel(EnvModelRoot + "/Prop_PerimeterWall_10m.fbx", $"Wall_S_{seg + 4}", artRoot.transform, new Vector3(c, 0f, -34.4f), Quaternion.identity, mats, false);
            SpawnModel(EnvModelRoot + "/Prop_PerimeterWall_10m.fbx", $"Wall_E_{seg + 4}", artRoot.transform, new Vector3(34.4f, 0f, c), Quaternion.Euler(0f, -90f, 0f), mats, false);
            SpawnModel(EnvModelRoot + "/Prop_PerimeterWall_10m.fbx", $"Wall_W_{seg + 4}", artRoot.transform, new Vector3(-34.4f, 0f, c), Quaternion.Euler(0f, 90f, 0f), mats, false);
        }

        // Distant Suburban Horizon Silhouettes outside the 70x70m quarantine perimeter (kills floating-box feel!)
        var backdropSpecs = new (Vector3 pos, float yaw, float scale)[]
        {
            (new Vector3(-22f, 0f, 46f), 12f, 1.15f),
            (new Vector3(18f, 0f, 48f), -8f, 1.25f),
            (new Vector3(-48f, 0f, 16f), 88f, 1.20f),
            (new Vector3(-47f, 0f, -14f), 94f, 1.15f),
            (new Vector3(48f, 0f, 18f), -85f, 1.22f),
            (new Vector3(47f, 0f, -16f), -92f, 1.18f),
            (new Vector3(-18f, 0f, -48f), 176f, 1.15f),
            (new Vector3(20f, 0f, -47f), 184f, 1.20f),
        };
        for (int i = 0; i < backdropSpecs.Length; i++)
        {
            var b = backdropSpecs[i];
            SpawnModel(EnvModelRoot + "/Env_BackdropHouse.fbx", $"HorizonHouse_{i + 1:00}", artRoot.transform, b.pos, Quaternion.Euler(0f, b.yaw, 0f), mats, false, Vector3.one * b.scale);
            string treeModel = (i % 2 == 0) ? "Prop_AutumnTree_Oak.fbx" : "Prop_AutumnTree_Pine.fbx";
            SpawnModel(EnvModelRoot + "/" + treeModel, $"HorizonTree_{i + 1:00}", artRoot.transform, b.pos + new Vector3(8.5f, 0f, -3.5f), Quaternion.Euler(0f, i * 47f, 0f), mats, false, Vector3.one * 1.45f);
        }

        // Ambient Drifting Late-Autumn Leaves Particle System
        CreateAmbientAutumnLeaves(artRoot.transform);

        // C) Upgrade Loot Containers (keep exact LootContainerInteractable components & world positions!)
        UpgradeLootContainers(mats);

        // D) Upgrade Extraction Landmarks (keep exact ExtractionZoneBehaviour components & world positions!)
        UpgradeExtractionZones(mats, out Light quietExfilLight, out Light loudExfilLight);

        // E) Upgrade Zombies (replace Capsules with articulated Blender Walker & Runner models!)
        UpgradeZombies(mats);

        // F) Upgrade First-Person Weapons + Add Tactical Flashlight on Player CameraTarget!
        Light playerFlashlight = UpgradePlayerFirstPersonRig(mats);

        // G) Build Hub 3D Survivor Diorama (Char_Survivor_Hub standing on Lindenstraße + Hub CinemachineCamera!)
        GameObject hubDiorama = BuildHubSurvivorDiorama(mats);

        // H) Wire SuburbAtmosphereController, ZseProceduralAudio & ZseCombatAndWorldVfx onto RaidCoordinator
        WireCoordinatorSystems(mats, sunLight, playerFlashlight, streetLights.ToArray(), pharmacyLight, loudExfilLight, quietExfilLight, hubDiorama);

        // I) Rebake NavMeshSurface so Walkers & Runners navigate the finished streetscape cleanly!
        NavMeshSurface surface = UnityEngine.Object.FindAnyObjectByType<NavMeshSurface>();
        if (surface != null)
        {
            surface.BuildNavMesh();
        }
    }

    private static void UpgradeLootContainers(Dictionary<string, Material> mats)
    {
        LootContainerInteractable[] containers = UnityEngine.Object.FindObjectsByType<LootContainerInteractable>(FindObjectsInactive.Include);
        foreach (LootContainerInteractable c in containers)
        {
            MeshRenderer rootMr = c.GetComponent<MeshRenderer>();
            if (rootMr != null) rootMr.enabled = false;
            DestroyChildIfExists(c.transform, "HeroLootVisual");

            string fbx;
            if (c.name.Contains("Antidote") || c.name.Contains("Medkit"))
                fbx = EnvModelRoot + "/Prop_LootCrate_Med.fbx";
            else if (c.name.Contains("Ammo") || c.name.Contains("Electronics"))
                fbx = EnvModelRoot + "/Prop_LootCrate_Tech.fbx";
            else
                fbx = EnvModelRoot + "/Prop_LootCrate_Supply.fbx";

            // Place cleanly resting on ground (container root is at y=0.45, scale 0.95x0.90x0.95)
            GameObject vis = SpawnModel(fbx, "HeroLootVisual", c.transform, Vector3.zero, Quaternion.identity, mats, false);
            vis.transform.localPosition = new Vector3(0f, -0.49f, 0f);
            vis.transform.localScale = new Vector3(1.15f, 1.22f, 1.15f);

            MeshRenderer childMr = vis.GetComponentInChildren<MeshRenderer>();
            if (childMr != null)
            {
                var so = new SerializedObject(c);
                SerializedProperty hr = so.FindProperty("_highlightRenderer");
                if (hr != null) hr.objectReferenceValue = childMr;
                SerializedProperty activeCol = so.FindProperty("_activeColor");
                if (activeCol != null) activeCol.colorValue = Color.white;
                SerializedProperty lootedCol = so.FindProperty("_lootedColor");
                if (lootedCol != null) lootedCol.colorValue = new Color(0.35f, 0.37f, 0.39f, 1f);
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }

    private static void UpgradeExtractionZones(Dictionary<string, Material> mats, out Light quietLight, out Light loudLight)
    {
        quietLight = null;
        loudLight = null;
        ExtractionZoneBehaviour[] zones = UnityEngine.Object.FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Include);
        foreach (ExtractionZoneBehaviour zone in zones)
        {
            // Hide legacy greybox primitive children
            foreach (Transform child in zone.transform)
            {
                if (child.name == "HeroExfilVisual") continue;
                foreach (MeshRenderer mr in child.GetComponentsInChildren<MeshRenderer>(true))
                {
                    mr.enabled = false;
                }
            }

            DestroyChildIfExists(zone.transform, "HeroExfilVisual");

            if (zone.ZoneType == ExtractionZoneType.QuietEdge)
            {
                GameObject vis = SpawnModel(EnvModelRoot + "/Prop_Exfil_QuietGate.fbx", "HeroExfilVisual", zone.transform, Vector3.zero, Quaternion.identity, mats, false);
                vis.transform.localPosition = Vector3.zero;
                quietLight = CreatePointLight("Light_QuietExfilAmber", vis.transform, new Vector3(0f, 4.2f, 2.2f), ZseArtPalette.QuarantineAmber, 4.5f, 14f);
                CreateExfilFlareSmoke(vis.transform, new Vector3(-2.3f, 0.2f, 2.2f), ZseArtPalette.QuarantineAmber);
            }
            else
            {
                GameObject vis = SpawnModel(EnvModelRoot + "/Prop_Exfil_LoudSiren.fbx", "HeroExfilVisual", zone.transform, Vector3.zero, Quaternion.identity, mats, false);
                vis.transform.localPosition = Vector3.zero;
                loudLight = CreatePointLight("Light_LoudExfilAlarm", vis.transform, new Vector3(1.75f, 6.6f, 0f), ZseArtPalette.MedicalInfectionRed, 5.0f, 18f);
            }
        }
    }

    private static void UpgradeZombies(Dictionary<string, Material> mats)
    {
        ZombieEnemyController[] zombies = UnityEngine.Object.FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Include);
        foreach (ZombieEnemyController z in zombies)
        {
            Transform visRoot = z.transform.Find("VisualRoot");
            if (visRoot == null) continue;

            // Remove old capsule primitives inside VisualRoot
            for (int i = visRoot.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.DestroyImmediate(visRoot.GetChild(i).gameObject);
            }

            visRoot.localPosition = Vector3.zero;
            visRoot.localRotation = Quaternion.identity;
            visRoot.localScale = Vector3.one;

            string fbx = z.Archetype == EnemyArchetype.Runner
                ? CharModelRoot + "/Char_Zombie_Runner.fbx"
                : CharModelRoot + "/Char_Zombie_Walker.fbx";

            // Note: Blender +Y maps to Unity -Z with axis_forward='-Z', so rotate Y 180 deg to face +Z forward!
            GameObject model = SpawnModel(fbx, "ZombieHeroMesh", visRoot, Vector3.zero, Quaternion.Euler(0f, 180f, 0f), mats, false);
            model.transform.localPosition = Vector3.zero;
        }
    }

    private static Light UpgradePlayerFirstPersonRig(Dictionary<string, Material> mats)
    {
        GameObject player = GameObject.Find("PlayerCapsule");
        if (player == null) return null;

        // Replace PlayerCapsule body mesh visuals with clean survivor material (hidden from FP cam via shadow-only or subtle body)
        Transform capMesh = player.transform.Find("CapsuleMesh");
        if (capMesh != null)
        {
            foreach (MeshRenderer mr in capMesh.GetComponentsInChildren<MeshRenderer>(true))
            {
                mr.sharedMaterial = mats["Mat_SurvivorJacket"];
                mr.shadowCastingMode = ShadowCastingMode.ShadowsOnly; // FP player casts real body shadow without clipping into camera!
            }
        }

        Transform camTarget = player.transform.Find("CameraTarget");
        if (camTarget == null) return null;

        // Ensure PlayerFlashlight SpotLight attached to CameraTarget (aims exactly where player looks!)
        DestroyChildIfExists(camTarget, "PlayerFlashlight");
        Light flashlight = CreateSpotLight(
            "PlayerFlashlight",
            camTarget,
            new Vector3(-0.14f, -0.08f, 0.28f),
            Quaternion.identity,
            ZseArtPalette.FlashlightBeamWarm,
            145.0f,
            48.0f,
            54.0f,
            castShadows: true);
        flashlight.innerSpotAngle = 24f;
        flashlight.enabled = false;

        Transform weaponPivot = camTarget.Find("WeaponPivot");
        if (weaponPivot == null) return flashlight;
        weaponPivot.localPosition = new Vector3(0.32f, -0.28f, 0.44f);
        weaponPivot.localRotation = Quaternion.identity;

        // Upgrade MeleeModel_Crowbar (framed cleanly in lower-right foreground, clear of crosshair!)
        Transform crowbarRoot = weaponPivot.Find("MeleeModel_Crowbar");
        if (crowbarRoot != null)
        {
            for (int i = crowbarRoot.childCount - 1; i >= 0; i--)
                UnityEngine.Object.DestroyImmediate(crowbarRoot.GetChild(i).gameObject);

            GameObject cb = SpawnModel(CharModelRoot + "/WP_Crowbar_Hero.fbx", "CrowbarHeroMesh", crowbarRoot, Vector3.zero, Quaternion.Euler(14f, 162f, 16f), mats, false);
            cb.transform.localPosition = new Vector3(0.08f, -0.18f, 0.04f);
            cb.transform.localScale = Vector3.one * 0.86f;
        }

        // Upgrade FirearmModel_Pistol (crisp sight picture & glowing green tritium dots!)
        Transform pistolRoot = weaponPivot.Find("FirearmModel_Pistol");
        if (pistolRoot != null)
        {
            Transform muzzleTip = pistolRoot.Find("MuzzleTip");
            for (int i = pistolRoot.childCount - 1; i >= 0; i--)
            {
                Transform child = pistolRoot.GetChild(i);
                if (child == muzzleTip) continue;
                UnityEngine.Object.DestroyImmediate(child.gameObject);
            }

            GameObject gun = SpawnModel(CharModelRoot + "/WP_Pistol9mm_Hero.fbx", "PistolHeroMesh", pistolRoot, Vector3.zero, Quaternion.Euler(2f, 180f, 0f), mats, false);
            gun.transform.localPosition = new Vector3(-0.08f, 0.06f, 0.08f);
            gun.transform.localScale = Vector3.one * 1.15f;

            if (muzzleTip != null)
            {
                muzzleTip.localPosition = new Vector3(-0.02f, 0.10f, 0.34f);
                MeshRenderer flashMr = muzzleTip.GetComponentInChildren<MeshRenderer>(true);
                if (flashMr != null)
                {
                    flashMr.sharedMaterial = mats["Mat_LampEmissive"];
                }
            }
        }

        return flashlight;
    }

    private static GameObject BuildHubSurvivorDiorama(Dictionary<string, Material> mats)
    {
        GameObject existing = GameObject.Find("HubDioramaRoot");
        if (existing != null) UnityEngine.Object.DestroyImmediate(existing);

        var root = new GameObject("HubDioramaRoot");

        // Place full 5-layer Survivor hero facing 3/4 toward camera on sidewalk so chest rig, pouches & gear shine!
        Vector3 heroPos = new Vector3(-3.1f, 0.0f, -18.8f);
        GameObject survivor = SpawnModel(CharModelRoot + "/Char_Survivor_Hub.fbx", "HubSurvivorHero", root.transform, heroPos, Quaternion.Euler(0f, 26f, 0f), mats, false);
        // Key/rim lights on the Survivor so all 5 clothing layers read clearly in the Hub diorama!
        CreatePointLight("HubSurvivorKeyLight", survivor.transform, new Vector3(1.0f, 2.2f, 1.8f), ZseArtPalette.AutumnSunWarm, 11.0f, 6.5f);
        CreatePointLight("HubSurvivorRimLight", survivor.transform, new Vector3(-1.3f, 2.1f, -1.4f), ZseArtPalette.QuarantineAmber, 5.5f, 5.5f);

        // Hub CinemachineCamera framing Survivor left-foreground + Lindenstraße roadblock & LINDEN-APOTHEKE right-background!
        var camGo = new GameObject("CM_HubDioramaCamera");
        camGo.transform.SetParent(root.transform, false);
        camGo.transform.position = new Vector3(-1.4f, 1.65f, -22.2f);
        camGo.transform.LookAt(new Vector3(4.5f, 1.95f, 0.0f));

        var cmCam = camGo.AddComponent<CinemachineCamera>();
        cmCam.Lens.FieldOfView = 52f;
        cmCam.Priority.Enabled = true;
        cmCam.Priority.Value = 25; // Higher than Raid FP camera (which is deactivated during Hub anyway)

        return root;
    }

    private static void WireCoordinatorSystems(
        Dictionary<string, Material> mats,
        Light sunLight,
        Light playerFlashlight,
        Light[] streetLights,
        Light pharmacyLight,
        Light loudExfilLight,
        Light quietExfilLight,
        GameObject hubDiorama)
    {
        GameObject coordGo = GameObject.Find("RaidCoordinator");
        if (coordGo == null) return;

        RaidGameCoordinator coord = coordGo.GetComponent<RaidGameCoordinator>();
        SuburbAtmosphereController atmo = coordGo.GetComponent<SuburbAtmosphereController>() ?? coordGo.AddComponent<SuburbAtmosphereController>();
        ZseProceduralAudio audio = coordGo.GetComponent<ZseProceduralAudio>() ?? coordGo.AddComponent<ZseProceduralAudio>();
        if (coordGo.GetComponent<ZseCombatAndWorldVfx>() == null) coordGo.AddComponent<ZseCombatAndWorldVfx>();

        // Ensure AudioListener exists on Main Camera
        if (Camera.main != null && Camera.main.GetComponent<AudioListener>() == null)
        {
            Camera.main.gameObject.AddComponent<AudioListener>();
        }

        // Wire SuburbAtmosphereController serialized fields
        Volume globalVol = UnityEngine.Object.FindAnyObjectByType<Volume>();
        var atmoSo = new SerializedObject(atmo);
        atmoSo.FindProperty("_sunLight").objectReferenceValue = sunLight;
        atmoSo.FindProperty("_globalVolume").objectReferenceValue = globalVol;
        atmoSo.FindProperty("_playerFlashlight").objectReferenceValue = playerFlashlight;
        atmoSo.FindProperty("_pharmacyBeaconLight").objectReferenceValue = pharmacyLight;
        atmoSo.FindProperty("_loudExfilAlarmLight").objectReferenceValue = loudExfilLight;
        atmoSo.FindProperty("_quietExfilBeaconLight").objectReferenceValue = quietExfilLight;
        atmoSo.FindProperty("_skyboxMaterial").objectReferenceValue = mats["Mat_Sky_LateAutumnDusk"];
        atmoSo.FindProperty("_hubDioramaCameraAnchor").objectReferenceValue = hubDiorama.transform.Find("CM_HubDioramaCamera");

        SerializedProperty slProp = atmoSo.FindProperty("_streetLights");
        slProp.arraySize = streetLights.Length;
        for (int i = 0; i < streetLights.Length; i++)
        {
            slProp.GetArrayElementAtIndex(i).objectReferenceValue = streetLights[i];
        }
        atmoSo.ApplyModifiedPropertiesWithoutUndo();

        // Wire RaidGameCoordinator serialized fields
        TextAsset atmoJson = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/atmosphere.json");
        GameObject raidCamRig = GameObject.Find("CM_ThirdPersonCamera");
        var coordSo = new SerializedObject(coord);
        coordSo.FindProperty("_atmosphereConfigJson").objectReferenceValue = atmoJson;
        coordSo.FindProperty("_atmosphereController").objectReferenceValue = atmo;
        coordSo.FindProperty("_proceduralAudio").objectReferenceValue = audio;
        coordSo.FindProperty("_hubDioramaRoot").objectReferenceValue = hubDiorama;
        coordSo.FindProperty("_raidCameraRig").objectReferenceValue = raidCamRig;
        coordSo.ApplyModifiedPropertiesWithoutUndo();
    }

    // -----------------------------------------------------------------------
    // Helpers
    // -----------------------------------------------------------------------
    private static void SwapGreyboxWithModel(Transform envParent, string greyboxName, string fbxPath, Vector3 worldPos, Quaternion rot, Dictionary<string, Material> mats, Transform artParent)
    {
        HideMeshKeepCollider(envParent, greyboxName);
        GameObject obj = SpawnModel(fbxPath, greyboxName + "_Hero", artParent, worldPos, rot, mats, addCollider: false);
        MarkStaticVisual(obj);
    }

    private static void HideMeshKeepCollider(Transform parent, string childName)
    {
        Transform tf = parent.Find(childName);
        if (tf == null) return;
        foreach (MeshRenderer mr in tf.GetComponentsInChildren<MeshRenderer>(true))
        {
            mr.enabled = false;
        }
    }

    private static GameObject SpawnModel(string fbxPath, string instanceName, Transform parent, Vector3 pos, Quaternion rot, Dictionary<string, Material> mats, bool addCollider, Vector3? scale = null)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (prefab == null) throw new Exception($"Missing FBX asset: {fbxPath}");

        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.name = instanceName;
        go.transform.position = pos;
        go.transform.rotation = rot;
        if (scale.HasValue) go.transform.localScale = scale.Value;

        RemapMaterials(go, mats);

        if (addCollider && go.GetComponentInChildren<Collider>() == null)
        {
            Bounds b = ComputeRendererBounds(go);
            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.center = go.transform.InverseTransformPoint(b.center);
            Vector3 localSize = new Vector3(
                b.size.x / Mathf.Max(0.01f, go.transform.lossyScale.x),
                b.size.y / Mathf.Max(0.01f, go.transform.lossyScale.y),
                b.size.z / Mathf.Max(0.01f, go.transform.lossyScale.z));
            bc.size = localSize;
        }

        return go;
    }

    private static void RemapMaterials(GameObject root, Dictionary<string, Material> mats)
    {
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer))
            {
                continue;
            }

            Material[] current = renderer.sharedMaterials;
            Material[] mapped = new Material[current.Length];
            for (int i = 0; i < current.Length; i++)
            {
                string rawName = current[i] != null ? current[i].name : string.Empty;
                string key = rawName.Split('.')[0].Trim();
                if (mats.TryGetValue(key, out Material replacement))
                {
                    mapped[i] = replacement;
                }
                else if (key.StartsWith("Mat_Char_", StringComparison.OrdinalIgnoreCase) && current[i] != null)
                {
                    // Protect dedicated character PBR materials from concrete fallback overwrite
                    mapped[i] = current[i];
                }
                else
                {
                    mapped[i] = mats["Mat_Concrete"];
                }
            }
            renderer.sharedMaterials = mapped;
        }
    }

    private static Bounds ComputeRendererBounds(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }

    private static void MarkStaticVisual(GameObject go)
    {
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
        {
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
        }
    }

    private static void DestroyChildIfExists(Transform parent, string name)
    {
        Transform c = parent.Find(name);
        if (c != null) UnityEngine.Object.DestroyImmediate(c.gameObject);
    }

    private static Light CreatePointLight(string name, Transform parent, Vector3 localPos, Color color, float intensity, float range)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.None;
        return l;
    }

    private static Light CreateSpotLight(string name, Transform parent, Vector3 localPos, Quaternion localRot, Color color, float intensity, float range, float spotAngle, bool castShadows)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Spot;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.spotAngle = spotAngle;
        l.shadows = castShadows ? LightShadows.Soft : LightShadows.None;
        return l;
    }

    private static void CreateAmbientAutumnLeaves(Transform parent)
    {
        var go = new GameObject("VFX_AutumnLeavesDrift");
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(0f, 8.5f, 0f);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.startLifetime = 9.0f;
        main.startSpeed = 0.65f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
        main.startColor = new ParticleSystem.MinMaxGradient(ZseArtPalette.AutumnFoliageOchre, ZseArtPalette.AutumnFoliageRust);
        main.gravityModifier = 0.045f;
        main.maxParticles = 140;

        var emission = ps.emission;
        emission.rateOverTime = 16f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(42f, 2f, 48f);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.x = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
        vel.y = new ParticleSystem.MinMaxCurve(-0.18f, -0.05f);
        vel.z = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);

        var psr = go.GetComponent<ParticleSystemRenderer>();
        Material leafMat = BuildTransparentParticleMat("Mat_ParticleAutumnLeaf", "T_Particle_AutumnLeaf", Color.white);
        psr.sharedMaterial = leafMat;
    }

    private static void CreateExfilFlareSmoke(Transform parent, Vector3 localPos, Color color)
    {
        var go = new GameObject("VFX_QuietExfilFlare");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.startLifetime = 3.2f;
        main.startSpeed = 1.6f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.15f);
        main.startColor = new Color(color.r, color.g, color.b, 0.52f);
        main.maxParticles = 48;

        var emission = ps.emission;
        emission.rateOverTime = 12f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 12f;
        shape.radius = 0.18f;
        go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

        var psr = go.GetComponent<ParticleSystemRenderer>();
        Material flareMat = BuildTransparentParticleMat("Mat_ParticleExfilFlare", "T_Particle_SoftSmoke", color);
        psr.sharedMaterial = flareMat;
    }

    private static Material BuildTransparentParticleMat(string matName, string texName, Color tint)
    {
        Material mat = LoadOrCreateMaterial(matName, Shader.Find("Universal Render Pipeline/Particles/Unlit"));
        mat.SetFloat("_Surface", 1f); // Transparent
        mat.SetFloat("_Blend", 0f);   // Alpha
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)RenderQueue.Transparent;
        mat.SetColor("_BaseColor", tint);
        Texture2D tex = LoadTex(texName);
        if (tex != null)
        {
            mat.SetTexture("_BaseMap", tex);
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material BuildTexturedLit(string matName, Shader shader, string texPrefix, Color tint, float metallic, float smoothness, float bumpScale, Vector2 tiling)
    {
        Material mat = LoadOrCreateMaterial(matName, shader);
        mat.SetColor("_BaseColor", tint);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_BumpScale", bumpScale);
        mat.SetFloat("_OcclusionStrength", 0.85f);

        Texture2D albedo = LoadTex(texPrefix + "_Albedo");
        Texture2D normal = LoadTex(texPrefix + "_Normal");
        Texture2D ms = LoadTex(texPrefix + "_MetallicSmoothness");
        Texture2D ao = LoadTex(texPrefix + "_AO");

        if (albedo != null)
        {
            mat.SetTexture("_BaseMap", albedo);
            mat.SetTextureScale("_BaseMap", tiling);
        }

        if (normal != null)
        {
            mat.SetTexture("_BumpMap", normal);
            mat.SetTextureScale("_BumpMap", tiling);
            mat.EnableKeyword("_NORMALMAP");
        }

        if (ms != null)
        {
            mat.SetTexture("_MetallicGlossMap", ms);
            mat.SetTextureScale("_MetallicGlossMap", tiling);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        }

        if (ao != null)
        {
            mat.SetTexture("_OcclusionMap", ao);
            mat.SetTextureScale("_OcclusionMap", tiling);
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material BuildSolidLit(string matName, Shader shader, Color tint, float metallic, float smoothness, Texture2D normalMap, float? bumpScale)
    {
        Material mat = LoadOrCreateMaterial(matName, shader);
        mat.SetColor("_BaseColor", tint);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        if (normalMap != null)
        {
            mat.SetTexture("_BumpMap", normalMap);
            mat.SetFloat("_BumpScale", bumpScale ?? 0.6f);
            mat.EnableKeyword("_NORMALMAP");
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material BuildEmissiveLit(string matName, Shader shader, Color baseColor, Color emissionHdr, float metallic, float smoothness)
    {
        Material mat = LoadOrCreateMaterial(matName, shader);
        mat.SetColor("_BaseColor", baseColor);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", emissionHdr);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material LoadOrCreateMaterial(string matName, Shader shader)
    {
        string path = $"{MatRoot}/{matName}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else if (shader != null && mat.shader != shader)
        {
            mat.shader = shader;
        }
        return mat;
    }

    private static Texture2D LoadTex(string nameNoExt)
    {
        return AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/{nameNoExt}.png");
    }

    private static T GetOrAddOverride<T>(VolumeProfile profile) where T : VolumeComponent
    {
        if (profile.TryGet<T>(out T existing)) return existing;
        T created = profile.Add<T>(true);
        if (!AssetDatabase.IsSubAsset(created))
        {
            AssetDatabase.AddObjectToAsset(created, profile);
        }
        return created;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace("\\", "/");
        string name = Path.GetFileName(path);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, name);
    }
}
