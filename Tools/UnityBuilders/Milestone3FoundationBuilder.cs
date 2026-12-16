using System;
using System.Collections.Generic;
using System.IO;
using Unity.AI.Navigation;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

public static class Milestone3FoundationBuilder
{
    private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
    private const string Map02ScenePath = "Assets/_Project/Scenes/Map02_Altstadt.unity";
    private const string HubBunkerScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";
    private const string PrefabRoot = "Assets/_Project/Prefabs";

    private const string PlayerRigPrefabPath = PrefabRoot + "/Player/PlayerRig.prefab";
    private const string ZombieWalkerPrefabPath = PrefabRoot + "/Enemies/Zombie_Walker.prefab";
    private const string ZombieRunnerPrefabPath = PrefabRoot + "/Enemies/Zombie_Runner.prefab";
    private const string LootMedPrefabPath = PrefabRoot + "/Interactables/LootCrate_Med.prefab";
    private const string LootSupplyPrefabPath = PrefabRoot + "/Interactables/LootCrate_Supply.prefab";
    private const string LootTechPrefabPath = PrefabRoot + "/Interactables/LootCrate_Tech.prefab";
    private const string ExfilQuietPrefabPath = PrefabRoot + "/Interactables/ExfilZone_Quiet.prefab";
    private const string ExfilLoudPrefabPath = PrefabRoot + "/Interactables/ExfilZone_Loud.prefab";
    private const string RaidCoreSystemsPrefabPath = PrefabRoot + "/Core/RaidCoreSystems.prefab";
    private const string ZseGameAppPrefabPath = PrefabRoot + "/Core/ZseGameApp.prefab";

    private const string TexRoot = "Assets/_Project/Art/Textures";
    private const string UiTexRoot = "Assets/_Project/Art/UI";
    private const string MatRoot = "Assets/_Project/Art/Materials";
    private const string EnvModelRoot = "Assets/_Project/Art/Models/Environment";
    private const string CharModelRoot = "Assets/_Project/Art/Models/CharactersAndWeapons";
    private const string HubVolumeProfilePath = "Assets/_Project/Settings/HubBunkerVolumeProfile.asset";
    private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
    private const string HubBunkerUxmlPath = "Assets/_Project/UI/Hub/HubBunkerScreen.uxml";

    [System.Obsolete("Superseded by WorldCompilerEditor & CharacterOverhaulBuilder; kept only as historical reference.", error: true)]
    public static string BuildPhase1()
    {
        throw new System.NotSupportedException("Milestone3FoundationBuilder.BuildPhase1() is obsolete (Sprint-2 layout). Use WorldCompilerEditor.CompileAllPlayableSectors() instead.");
    }

    private static string LegacyBuildPhase1Reference()
    {
        EnsureFolder(PrefabRoot);
        EnsureFolder(PrefabRoot + "/Player");
        EnsureFolder(PrefabRoot + "/Enemies");
        EnsureFolder(PrefabRoot + "/Interactables");
        EnsureFolder(PrefabRoot + "/Core");

        EditorSceneManager.OpenScene(Map01ScenePath, OpenSceneMode.Single);
        ExtractPrefabsFromActiveScene();

        AssetDatabase.Refresh();
        EditorSceneManager.OpenScene(Map01ScenePath, OpenSceneMode.Single);
        UpgradeMap01ToPrefabsAndBakeNavMesh();

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        return "Milestone3FoundationBuilder Phase 1 OK: 9 prefabs extracted from Map01_Lindenstrasse.";
    }

    public static string BuildPhase2()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        ConfigureUiTextureImporters();
        ConfigureBunkerPbrTextureImporters();

        Dictionary<string, Material> mats = LoadAndCreateBunkerMaterials();
        VolumeProfile hubProfile = CreateOrUpdateHubVolumeProfile();
        CreateOrUpdateZseGameAppPrefab();

        BuildHubBunkerScene(mats, hubProfile);
        ConfigureBuildSettings();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        return "Milestone3FoundationBuilder Phase 2 OK: UI & Bunker PBR textures imported, 5 bunker materials + ZseGameApp.prefab + Hub_Bunker.unity built, BuildSettings configured (0:Hub_Bunker, 1:Map01_Lindenstrasse, 2:Map02_Altstadt).";
    }

    // =========================================================================
    // PHASE 2: TEXTURE IMPORTS, BUNKER MATERIALS, ZSEGAMEAPP PREFAB & HUB SCENE
    // =========================================================================

    private static void ConfigureUiTextureImporters()
    {
        if (!AssetDatabase.IsValidFolder(UiTexRoot)) return;
        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { UiTexRoot });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) continue;

            string fileName = Path.GetFileNameWithoutExtension(path);
            bool isSectorMap = string.Equals(fileName, "T_SectorMap_Suburb", StringComparison.OrdinalIgnoreCase);
            bool isEmblem = string.Equals(fileName, "T_UI_ZseEmblem", StringComparison.OrdinalIgnoreCase);
            bool dirty = false;

            if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
            if (!importer.sRGBTexture) { importer.sRGBTexture = true; dirty = true; }
            if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
            if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
            if (importer.filterMode != FilterMode.Bilinear) { importer.filterMode = FilterMode.Bilinear; dirty = true; }
            if (importer.npotScale != TextureImporterNPOTScale.None) { importer.npotScale = TextureImporterNPOTScale.None; dirty = true; }
            if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }

            int targetMax = isSectorMap ? 2048 : 1024;
            if (importer.maxTextureSize < targetMax) { importer.maxTextureSize = targetMax; dirty = true; }

            if (isEmblem && !importer.alphaIsTransparency)
            {
                importer.alphaIsTransparency = true;
                dirty = true;
            }

            if (dirty)
            {
                importer.SaveAndReimport();
            }
        }
    }

    private static void ConfigureBunkerPbrTextureImporters()
    {
        if (!AssetDatabase.IsValidFolder(TexRoot)) return;
        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { TexRoot });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string fileName = Path.GetFileNameWithoutExtension(path);
            if (!fileName.StartsWith("T_Bunker", StringComparison.OrdinalIgnoreCase)) continue;

            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) continue;

            bool isSteelDoor = fileName.StartsWith("T_BunkerSteelDoor", StringComparison.OrdinalIgnoreCase);
            TextureWrapMode desiredWrap = isSteelDoor ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            bool dirty = false;

            if (fileName.EndsWith("_Normal", StringComparison.OrdinalIgnoreCase))
            {
                if (importer.textureType != TextureImporterType.NormalMap) { importer.textureType = TextureImporterType.NormalMap; dirty = true; }
                if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
                if (importer.anisoLevel != 8) { importer.anisoLevel = 8; dirty = true; }
                if (importer.wrapMode != desiredWrap) { importer.wrapMode = desiredWrap; dirty = true; }
            }
            else if (fileName.EndsWith("_MetallicSmoothness", StringComparison.OrdinalIgnoreCase) ||
                     fileName.EndsWith("_AO", StringComparison.OrdinalIgnoreCase))
            {
                if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
                if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
                if (importer.wrapMode != desiredWrap) { importer.wrapMode = desiredWrap; dirty = true; }
            }
            else
            {
                if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                if (!importer.sRGBTexture) { importer.sRGBTexture = true; dirty = true; }
                if (importer.anisoLevel != 8) { importer.anisoLevel = 8; dirty = true; }
                if (importer.wrapMode != desiredWrap) { importer.wrapMode = desiredWrap; dirty = true; }
            }

            if (dirty)
            {
                importer.SaveAndReimport();
            }
        }
    }

    private static Dictionary<string, Material> LoadAndCreateBunkerMaterials()
    {
        EnsureFolder(MatRoot);
        var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

        // Load all existing Sprint-2 materials first
        string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { MatRoot });
        foreach (string guid in matGuids)
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m != null)
            {
                dict[Path.GetFileNameWithoutExtension(p)] = m;
            }
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) throw new Exception("URP Lit shader not found.");

        // 5 new Bunker URP Lit materials locked to ZseArtPalette (calibrated for moody underground bunker contrast)
        dict["Mat_BunkerConcrete"] = BuildTexturedLit(
            "Mat_BunkerConcrete", urpLit, "T_BunkerConcrete",
            new Color(0.76f, 0.77f, 0.78f, 1f), metallic: 0.0f, smoothness: 0.24f, bumpScale: 1.15f, Vector2.one);

        dict["Mat_BunkerFloorGrime"] = BuildTexturedLit(
            "Mat_BunkerFloorGrime", urpLit, "T_BunkerFloorGrime",
            new Color(0.84f, 0.85f, 0.86f, 1f), metallic: 0.0f, smoothness: 0.38f, bumpScale: 1.00f, Vector2.one);

        dict["Mat_BunkerSteelDoor"] = BuildTexturedLit(
            "Mat_BunkerSteelDoor", urpLit, "T_BunkerSteelDoor",
            new Color(0.95f, 0.96f, 0.98f, 1f), metallic: 0.72f, smoothness: 0.54f, bumpScale: 1.05f, Vector2.one);

        dict["Mat_BunkerWorkbench"] = BuildTexturedLit(
            "Mat_BunkerWorkbench", urpLit, "T_BunkerWorkbench",
            new Color(0.92f, 0.88f, 0.84f, 1f), metallic: 0.12f, smoothness: 0.36f, bumpScale: 1.00f, Vector2.one);

        dict["Mat_BunkerLampEmissive"] = BuildEmissiveLit(
            "Mat_BunkerLampEmissive", urpLit,
            ZseArtPalette.StreetLampWarm,
            ZseArtPalette.StreetLampWarm * 3.0f,
            metallic: 0.0f,
            smoothness: 0.50f);

        AssetDatabase.SaveAssets();
        return dict;
    }

    private static VolumeProfile CreateOrUpdateHubVolumeProfile()
    {
        EnsureFolder("Assets/_Project/Settings");
        VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(HubVolumeProfilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, HubVolumeProfilePath);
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
        colorAdj.postExposure.value = -0.05f;
        colorAdj.contrast.overrideState = true;
        colorAdj.contrast.value = 14f;
        colorAdj.saturation.overrideState = true;
        colorAdj.saturation.value = 6f;

        Vignette vig = GetOrAddOverride<Vignette>(profile);
        vig.active = true;
        vig.color.overrideState = true;
        vig.color.value = ZseArtPalette.CoolShadowBase;
        vig.intensity.overrideState = true;
        vig.intensity.value = 0.30f;
        vig.smoothness.overrideState = true;
        vig.smoothness.value = 0.48f;

        SplitToning split = GetOrAddOverride<SplitToning>(profile);
        split.active = true;
        split.shadows.overrideState = true;
        split.shadows.value = ZseArtPalette.CoolShadowBase;
        split.highlights.overrideState = true;
        split.highlights.value = ZseArtPalette.AutumnSunWarm;
        split.balance.overrideState = true;
        split.balance.value = -8f;

        FilmGrain grain = GetOrAddOverride<FilmGrain>(profile);
        grain.active = true;
        grain.type.overrideState = true;
        grain.type.value = FilmGrainLookup.Thin1;
        grain.intensity.overrideState = true;
        grain.intensity.value = 0.10f;

        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        return profile;
    }

    private static void CreateOrUpdateZseGameAppPrefab()
    {
        EnsureFolder(PrefabRoot + "/Core");

        var go = new GameObject("ZseGameApp");
        try
        {
            ZseGameApp app = go.AddComponent<ZseGameApp>();
            var so = new SerializedObject(app);
            so.FindProperty("_itemsAndLoadoutsJson").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/items_and_loadouts.json");
            so.FindProperty("_infectionConfigJson").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/infection.json");
            so.FindProperty("_sectorCatalogJson").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/sectors.json");
            so.FindProperty("_hubSceneName").stringValue = ZseGameApp.DefaultHubSceneName;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(go, ZseGameAppPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
        }

        AssetDatabase.SaveAssets();
    }

    private static void BuildHubBunkerScene(Dictionary<string, Material> mats, VolumeProfile hubProfile)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Interior moody atmospheric RenderSettings (deep underground concrete shelter with cool/warm trilight bounce)
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.13f, 0.16f, 0.21f, 1f);
        RenderSettings.ambientEquatorColor = new Color(0.10f, 0.11f, 0.13f, 1f);
        RenderSettings.ambientGroundColor = new Color(0.09f, 0.09f, 0.10f, 1f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = ZseArtPalette.CoolShadowBase;
        RenderSettings.fogDensity = 0.018f;

        // 1. Main Camera with URP Post-Processing + SMAA
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        camGo.transform.position = new Vector3(-0.85f, 1.54f, -4.35f);
        camGo.transform.LookAt(new Vector3(-0.55f, 1.20f, 0.35f));

        Camera hubCam = camGo.AddComponent<Camera>();
        hubCam.clearFlags = CameraClearFlags.SolidColor;
        hubCam.backgroundColor = ZseArtPalette.CoolShadowBase;
        hubCam.fieldOfView = 46f;
        hubCam.nearClipPlane = 0.1f;
        hubCam.farClipPlane = 60f;
        camGo.AddComponent<AudioListener>();

        UniversalAdditionalCameraData camData = camGo.AddComponent<UniversalAdditionalCameraData>();
        camData.renderPostProcessing = true;
        camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        camData.volumeLayerMask = ~0;

        // 2. Global Post-Processing Volume
        var volGo = new GameObject("HubBunkerVolume");
        Volume vol = volGo.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.priority = 1f;
        vol.sharedProfile = hubProfile;

        // 3. 3D Civil Defense Bunker Diorama (ZERO raid map, ZERO zombies, ZERO NavMesh!)
        var envRoot = new GameObject("BunkerDiorama");
        GameObject bunkerFbx = AssetDatabase.LoadAssetAtPath<GameObject>(EnvModelRoot + "/Env_HubBunker.fbx");
        if (bunkerFbx == null) throw new Exception("Missing Env_HubBunker.fbx!");
        GameObject bunkerInst = (GameObject)PrefabUtility.InstantiatePrefab(bunkerFbx, envRoot.transform);
        bunkerInst.name = "Env_HubBunker";
        bunkerInst.transform.position = Vector3.zero;
        bunkerInst.transform.rotation = Quaternion.identity;
        RemapMaterials(bunkerInst, mats);

        // 4. Rigged Unity-Humanoid 5-Layer Survivor Hero (native +Z forward -> Y=166 deg faces -Z camera cleanly!)
        GameObject survivorFbx = AssetDatabase.LoadAssetAtPath<GameObject>(CharModelRoot + "/Char_Survivor_Hub.fbx");
        if (survivorFbx == null) throw new Exception("Missing Char_Survivor_Hub.fbx!");
        GameObject survivorInst = (GameObject)PrefabUtility.InstantiatePrefab(survivorFbx, envRoot.transform);
        survivorInst.name = "HubSurvivorHero";
        survivorInst.transform.position = new Vector3(0.0f, 0.0f, 0.0f);
        survivorInst.transform.rotation = Quaternion.Euler(0f, 158f, 0f);
        RemapMaterials(survivorInst, mats);

        var survivorAppearance = survivorInst.GetComponent<SurvivorAppearanceRig>() ?? survivorInst.AddComponent<SurvivorAppearanceRig>();
        var survivorAnimator = survivorInst.GetComponent<Animator>() ?? survivorInst.GetComponentInChildren<Animator>(true);
        RuntimeAnimatorController hubSurvivorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/_Project/Art/Animations/AC_Survivor_Hub.controller");
        if (survivorAnimator != null && hubSurvivorController != null)
        {
            survivorAnimator.runtimeAnimatorController = hubSurvivorController;
            survivorAnimator.applyRootMotion = false;
            survivorAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }
        survivorAppearance.AutoResolveReferencesIfNeeded();

        // 5. URP Forward+ Multi-Light Rig (cinematic warm/cool Tarkov-bunker separation, zero clipped highlights)
        var lightsRoot = new GameObject("BunkerLighting");

        Light ceilingKey = CreateSpotLight(
            "Light_CeilingKey",
            lightsRoot.transform,
            new Vector3(0.32f, 2.95f, -0.95f),
            Quaternion.LookRotation((new Vector3(0.0f, 0.95f, 0.0f) - new Vector3(0.32f, 2.95f, -0.95f)).normalized, Vector3.up),
            new Color(1.0f, 0.90f, 0.77f, 1f),
            intensity: 13.5f,
            range: 9.0f,
            spotAngle: 64f,
            castShadows: true);
        ceilingKey.innerSpotAngle = 28f;
        ceilingKey.shadowStrength = 0.78f;

        CreatePointLight(
            "Light_SurvivorFillFront",
            lightsRoot.transform,
            new Vector3(0.82f, 1.65f, -1.78f),
            new Color(0.96f, 0.93f, 0.90f, 1f),
            intensity: 2.4f,
            range: 5.8f);

        CreatePointLight(
            "Light_SurvivorLowerFill",
            lightsRoot.transform,
            new Vector3(-0.68f, 0.68f, -1.65f),
            new Color(0.80f, 0.87f, 0.96f, 1f),
            intensity: 4.4f,
            range: 4.5f);

        Light workbenchAmber = CreatePointLight(
            "Light_WorkbenchAmber",
            lightsRoot.transform,
            new Vector3(2.45f, 1.65f, 1.05f),
            ZseArtPalette.StreetLampWarm,
            intensity: 10.5f,
            range: 6.2f);

        Light coolRimBack = CreatePointLight(
            "Light_CoolSlateRim",
            lightsRoot.transform,
            new Vector3(-0.55f, 2.25f, 2.25f),
            ZseArtPalette.NightMoonKey,
            intensity: 6.5f,
            range: 6.5f);

        CreatePointLight(
            "Light_BlastDoorAmber",
            lightsRoot.transform,
            new Vector3(-2.05f, 2.52f, 3.35f),
            ZseArtPalette.QuarantineAmber,
            intensity: 4.5f,
            range: 4.8f);

        Light medbayRed = CreatePointLight(
            "Light_MedbayRedAccent",
            lightsRoot.transform,
            new Vector3(-2.85f, 1.82f, -0.15f),
            ZseArtPalette.MedicalInfectionRed,
            intensity: 4.2f,
            range: 4.4f);

        CreatePointLight(
            "Light_MapTableLamp",
            lightsRoot.transform,
            new Vector3(-2.05f, 1.72f, -1.50f),
            ZseArtPalette.StreetLampWarm,
            intensity: 5.0f,
            range: 4.4f);

        // 6. Persistent ZseGameApp prefab instance
        InstantiatePrefabAt(ZseGameAppPrefabPath, "ZseGameApp", null, Vector3.zero, Quaternion.identity, Vector3.one);

        // 7. HubBunkerUI (PanelRenderer + HubBunkerUiController + all 11 Nano Banana textures wired!)
        var uiGo = new GameObject("HubBunkerUI");
        PanelRenderer panelRenderer = uiGo.AddComponent<PanelRenderer>();
        panelRenderer.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
        panelRenderer.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HubBunkerUxmlPath);
        if (panelRenderer.panelSettings == null) throw new Exception($"Missing PanelSettings at {PanelSettingsPath}");
        if (panelRenderer.visualTreeAsset == null) throw new Exception($"Missing UXML at {HubBunkerUxmlPath}");

        HubBunkerUiController uiController = uiGo.AddComponent<HubBunkerUiController>();
        var uiSo = new SerializedObject(uiController);
        uiSo.FindProperty("sectorMapTexture").objectReferenceValue = LoadUiTex("T_SectorMap_Suburb");
        uiSo.FindProperty("zseEmblemTexture").objectReferenceValue = LoadUiTex("T_UI_ZseEmblem");
        uiSo.FindProperty("traderMedicPortrait").objectReferenceValue = LoadUiTex("T_UI_Trader_Medic");
        uiSo.FindProperty("traderTechPortrait").objectReferenceValue = LoadUiTex("T_UI_Trader_Tech");
        uiSo.FindProperty("traderQuartermasterPortrait").objectReferenceValue = LoadUiTex("T_UI_Trader_Quartermaster");
        uiSo.FindProperty("iconCrowbarTexture").objectReferenceValue = LoadUiTex("T_UI_Icon_Crowbar");
        uiSo.FindProperty("iconPistolTexture").objectReferenceValue = LoadUiTex("T_UI_Icon_Pistol");
        uiSo.FindProperty("iconAmmoTexture").objectReferenceValue = LoadUiTex("T_UI_Icon_Ammo");
        uiSo.FindProperty("iconAntidoteTexture").objectReferenceValue = LoadUiTex("T_UI_Icon_Antidote");
        uiSo.FindProperty("iconMedkitTexture").objectReferenceValue = LoadUiTex("T_UI_Icon_Medkit");
        uiSo.FindProperty("iconScrapTexture").objectReferenceValue = LoadUiTex("T_UI_Icon_Scrap");
        uiSo.ApplyModifiedPropertiesWithoutUndo();

        // 8. HubBunkerSceneController (binds UI <-> ZseGameApp + 3D camera presets + lamp ambience)
        var sceneCtrlGo = new GameObject("HubBunkerSceneController");
        HubBunkerSceneController sceneCtrl = sceneCtrlGo.AddComponent<HubBunkerSceneController>();
        var ctrlSo = new SerializedObject(sceneCtrl);
        ctrlSo.FindProperty("_uiController").objectReferenceValue = uiController;
        ctrlSo.FindProperty("_hubCamera").objectReferenceValue = hubCam;
        ctrlSo.FindProperty("_survivorRoot").objectReferenceValue = survivorInst.transform;
        ctrlSo.FindProperty("_survivorAppearance").objectReferenceValue = survivorAppearance;
        ctrlSo.FindProperty("_workbenchKeyLight").objectReferenceValue = workbenchAmber;
        ctrlSo.FindProperty("_bunkerRimLight").objectReferenceValue = coolRimBack;
        ctrlSo.FindProperty("_medbayRedAccentLight").objectReferenceValue = medbayRed;

        // Tuned camera poses matching Env_HubBunker coordinates & HubBunkerScreen layout
        SetCameraPoseProp(ctrlSo, "_mainMenuPose", new Vector3(-0.82f, 1.50f, -4.45f), new Vector3(-0.48f, 1.15f, 0.35f), 45f);
        SetCameraPoseProp(ctrlSo, "_loadoutSurvivorPose", new Vector3(0.0f, 1.18f, -3.45f), new Vector3(0.0f, 0.95f, 0.0f), 40f);
        SetCameraPoseProp(ctrlSo, "_deployMapTablePose", new Vector3(0.35f, 1.65f, -3.75f), new Vector3(-1.65f, 0.95f, -0.85f), 46f);
        SetCameraPoseProp(ctrlSo, "_bunkerWorkbenchPose", new Vector3(-0.45f, 1.72f, -4.55f), new Vector3(0.65f, 1.25f, 0.85f), 50f);
        ctrlSo.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, HubBunkerScenePath);
    }

    private static void ConfigureBuildSettings()
    {
        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(HubBunkerScenePath, true),
            new EditorBuildSettingsScene(Map01ScenePath, true),
            new EditorBuildSettingsScene(Map02ScenePath, true),
        };
    }

    // =========================================================================
    // PHASE 1: PREFAB EXTRACTION & MAP01_LINDENSTRASSE
    // =========================================================================

    private static void ExtractPrefabsFromActiveScene()
    {
        GameObject playerSrc = GameObject.Find("PlayerCapsule");
        if (playerSrc == null) throw new Exception("PlayerCapsule not found in Greybox_Bootstrap.");
        SaveCleanPrefabClone(playerSrc, "PlayerRig", PlayerRigPrefabPath, clone =>
        {
            clone.transform.position = Vector3.zero;
            clone.transform.rotation = Quaternion.identity;
        });

        ZombieEnemyController[] zombies = UnityEngine.Object.FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Include);
        GameObject walkerSrc = null;
        GameObject runnerSrc = null;
        foreach (ZombieEnemyController z in zombies)
        {
            if (z.Archetype == EnemyArchetype.Walker && walkerSrc == null) walkerSrc = z.gameObject;
            if (z.Archetype == EnemyArchetype.Runner && runnerSrc == null) runnerSrc = z.gameObject;
        }
        if (walkerSrc == null || runnerSrc == null) throw new Exception("Walker or Runner zombie missing in Greybox_Bootstrap.");

        SaveCleanPrefabClone(walkerSrc, "Zombie_Walker", ZombieWalkerPrefabPath, clone =>
        {
            clone.transform.position = Vector3.zero;
            clone.transform.rotation = Quaternion.identity;
        });
        SaveCleanPrefabClone(runnerSrc, "Zombie_Runner", ZombieRunnerPrefabPath, clone =>
        {
            clone.transform.position = Vector3.zero;
            clone.transform.rotation = Quaternion.identity;
        });

        GameObject medSrc = GameObject.Find("Loot_Medkit_Courtyard");
        GameObject supplySrc = GameObject.Find("Loot_Food_South");
        GameObject techSrc = GameObject.Find("Loot_Ammo_Mid");
        if (medSrc == null || supplySrc == null || techSrc == null) throw new Exception("Loot crate sources missing in Greybox_Bootstrap.");

        SaveCleanPrefabClone(medSrc, "LootCrate_Med", LootMedPrefabPath, clone =>
        {
            clone.transform.position = Vector3.zero;
            clone.transform.rotation = Quaternion.identity;
        });
        SaveCleanPrefabClone(supplySrc, "LootCrate_Supply", LootSupplyPrefabPath, clone =>
        {
            clone.transform.position = Vector3.zero;
            clone.transform.rotation = Quaternion.identity;
        });
        SaveCleanPrefabClone(techSrc, "LootCrate_Tech", LootTechPrefabPath, clone =>
        {
            clone.transform.position = Vector3.zero;
            clone.transform.rotation = Quaternion.identity;
        });

        GameObject quietSrc = GameObject.Find("ExfilZone_Quiet_North");
        GameObject loudSrc = GameObject.Find("ExfilZone_Loud_Mid");
        if (quietSrc == null || loudSrc == null) throw new Exception("Extraction zone sources missing in Greybox_Bootstrap.");

        SaveCleanPrefabClone(quietSrc, "ExfilZone_Quiet", ExfilQuietPrefabPath, clone =>
        {
            clone.transform.position = Vector3.zero;
            clone.transform.rotation = Quaternion.identity;
        });
        SaveCleanPrefabClone(loudSrc, "ExfilZone_Loud", ExfilLoudPrefabPath, clone =>
        {
            clone.transform.position = Vector3.zero;
            clone.transform.rotation = Quaternion.identity;
        });

        GameObject coordSrc = GameObject.Find("RaidCoordinator");
        GameObject raidHudSrc = GameObject.Find("RaidHUD");
        GameObject hubOverlaySrc = GameObject.Find("HubOverlay");
        if (coordSrc == null || raidHudSrc == null || hubOverlaySrc == null)
            throw new Exception("RaidCoreSystems sources missing in Greybox_Bootstrap.");

        GameObject coreRoot = UnityEngine.Object.Instantiate(coordSrc);
        coreRoot.name = "RaidCoreSystems";
        coreRoot.transform.position = Vector3.zero;
        coreRoot.transform.rotation = Quaternion.identity;
        try
        {
            GameObject raidHudClone = UnityEngine.Object.Instantiate(raidHudSrc, coreRoot.transform);
            raidHudClone.name = "RaidHUD";
            raidHudClone.transform.localPosition = Vector3.zero;

            GameObject hubOverlayClone = UnityEngine.Object.Instantiate(hubOverlaySrc, coreRoot.transform);
            hubOverlayClone.name = "HubOverlay";
            hubOverlayClone.transform.localPosition = Vector3.zero;

            var coord = coreRoot.GetComponent<RaidGameCoordinator>();
            var coordSo = new SerializedObject(coord);
            coordSo.FindProperty("_hubOverlay").objectReferenceValue = hubOverlayClone.GetComponent<HubOverlayController>();
            coordSo.FindProperty("_raidHud").objectReferenceValue = raidHudClone.GetComponent<RaidHudController>();
            coordSo.FindProperty("_playerController").objectReferenceValue = null;
            coordSo.FindProperty("_combatBridge").objectReferenceValue = null;
            coordSo.FindProperty("_bootstrapHud").objectReferenceValue = null;
            coordSo.FindProperty("_hubDioramaRoot").objectReferenceValue = null;
            coordSo.FindProperty("_raidCameraRig").objectReferenceValue = null;
            coordSo.ApplyModifiedPropertiesWithoutUndo();

            var atmo = coreRoot.GetComponent<SuburbAtmosphereController>();
            if (atmo != null)
            {
                var atmoSo = new SerializedObject(atmo);
                atmoSo.FindProperty("_sunLight").objectReferenceValue = null;
                atmoSo.FindProperty("_globalVolume").objectReferenceValue = null;
                atmoSo.FindProperty("_playerFlashlight").objectReferenceValue = null;
                atmoSo.FindProperty("_pharmacyBeaconLight").objectReferenceValue = null;
                atmoSo.FindProperty("_loudExfilAlarmLight").objectReferenceValue = null;
                atmoSo.FindProperty("_quietExfilBeaconLight").objectReferenceValue = null;
                atmoSo.FindProperty("_hubDioramaCameraAnchor").objectReferenceValue = null;
                SerializedProperty slProp = atmoSo.FindProperty("_streetLights");
                if (slProp != null) slProp.arraySize = 0;
                atmoSo.ApplyModifiedPropertiesWithoutUndo();
            }

            PrefabUtility.SaveAsPrefabAsset(coreRoot, RaidCoreSystemsPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(coreRoot);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    private static void SaveCleanPrefabClone(GameObject source, string cloneName, string prefabPath, Action<GameObject> normalize)
    {
        GameObject clone = UnityEngine.Object.Instantiate(source);
        clone.name = cloneName;
        try
        {
            normalize?.Invoke(clone);
            PrefabUtility.SaveAsPrefabAsset(clone, prefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(clone);
        }
    }

    private static void UpgradeMap01ToPrefabsAndBakeNavMesh()
    {
        DestroyByNameIfExists("BootstrapHUD");
        DestroyByNameIfExists("BootstrapSession");

        GameObject oldPlayer = GameObject.Find("PlayerCapsule");
        Vector3 playerPos = oldPlayer != null ? oldPlayer.transform.position : new Vector3(0f, 1f, -22f);
        Quaternion playerRot = oldPlayer != null ? oldPlayer.transform.rotation : Quaternion.identity;
        if (oldPlayer != null) UnityEngine.Object.DestroyImmediate(oldPlayer);

        GameObject playerInst = InstantiatePrefabAt(PlayerRigPrefabPath, "PlayerRig", null, playerPos, playerRot, Vector3.one);

        GameObject cmGo = GameObject.Find("CM_ThirdPersonCamera");
        if (cmGo != null)
        {
            var cmCam = cmGo.GetComponent<CinemachineCamera>();
            Transform camTarget = playerInst.transform.Find("CameraTarget");
            Transform aimLook = camTarget != null ? camTarget.Find("AimLookTarget") : null;
            if (cmCam != null && camTarget != null)
            {
                cmCam.Target.TrackingTarget = camTarget;
                if (aimLook != null)
                {
                    cmCam.Target.LookAtTarget = aimLook;
                    cmCam.Target.CustomLookAtTarget = true;
                }
                EditorUtility.SetDirty(cmCam);
            }
        }

        GameObject enemiesRoot = GameObject.Find("Enemies");
        if (enemiesRoot != null)
        {
            var specs = new List<(string name, EnemyArchetype arch, int id, Vector3 pos, Quaternion rot)>();
            foreach (Transform child in enemiesRoot.transform)
            {
                var z = child.GetComponent<ZombieEnemyController>();
                if (z != null)
                {
                    specs.Add((child.name, z.Archetype, z.EnemyId, child.position, child.rotation));
                }
            }

            for (int i = enemiesRoot.transform.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.DestroyImmediate(enemiesRoot.transform.GetChild(i).gameObject);
            }

            foreach (var s in specs)
            {
                string path = s.arch == EnemyArchetype.Runner ? ZombieRunnerPrefabPath : ZombieWalkerPrefabPath;
                GameObject inst = InstantiatePrefabAt(path, s.name, enemiesRoot.transform, s.pos, s.rot, Vector3.one);
                var z = inst.GetComponent<ZombieEnemyController>();
                var zSo = new SerializedObject(z);
                zSo.FindProperty("_enemyId").intValue = s.id;
                zSo.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        GameObject lootRoot = GameObject.Find("LootContainers");
        if (lootRoot != null)
        {
            var lootSpecs = new List<(string name, string label, string itemId, int qty, bool secure, float range, Vector3 pos, Quaternion rot, Vector3 scale)>();
            foreach (Transform child in lootRoot.transform)
            {
                var c = child.GetComponent<LootContainerInteractable>();
                if (c != null)
                {
                    lootSpecs.Add((child.name, c.ContainerLabel, c.ItemId, c.Quantity, c.PreferSecureContainer, c.InteractRangeMeters, child.position, child.rotation, child.localScale));
                }
            }

            for (int i = lootRoot.transform.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.DestroyImmediate(lootRoot.transform.GetChild(i).gameObject);
            }

            foreach (var s in lootSpecs)
            {
                string path;
                if (s.name.Contains("Antidote") || s.name.Contains("Medkit"))
                    path = LootMedPrefabPath;
                else if (s.name.Contains("Ammo") || s.name.Contains("Electronics"))
                    path = LootTechPrefabPath;
                else
                    path = LootSupplyPrefabPath;

                GameObject inst = InstantiatePrefabAt(path, s.name, lootRoot.transform, s.pos, s.rot, s.scale);
                var c = inst.GetComponent<LootContainerInteractable>();
                var cSo = new SerializedObject(c);
                cSo.FindProperty("_containerLabel").stringValue = s.label;
                cSo.FindProperty("_itemId").stringValue = s.itemId;
                cSo.FindProperty("_quantity").intValue = s.qty;
                cSo.FindProperty("_preferSecureContainer").boolValue = s.secure;
                cSo.FindProperty("_interactRangeMeters").floatValue = s.range;
                cSo.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        Light quietExfilLight = null;
        Light loudExfilLight = null;
        GameObject exfilRoot = GameObject.Find("ExtractionZones");
        if (exfilRoot != null)
        {
            var exfilSpecs = new List<(string name, ExtractionZoneType type, float radius, string label, Vector3 pos, Quaternion rot)>();
            foreach (Transform child in exfilRoot.transform)
            {
                var ex = child.GetComponent<ExtractionZoneBehaviour>();
                if (ex != null)
                {
                    exfilSpecs.Add((child.name, ex.ZoneType, ex.ZoneRadiusMeters, ex.Label, child.position, child.rotation));
                }
            }

            for (int i = exfilRoot.transform.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.DestroyImmediate(exfilRoot.transform.GetChild(i).gameObject);
            }

            foreach (var s in exfilSpecs)
            {
                string path = s.type == ExtractionZoneType.QuietEdge ? ExfilQuietPrefabPath : ExfilLoudPrefabPath;
                GameObject inst = InstantiatePrefabAt(path, s.name, exfilRoot.transform, s.pos, s.rot, Vector3.one);
                var ex = inst.GetComponent<ExtractionZoneBehaviour>();
                var exSo = new SerializedObject(ex);
                exSo.FindProperty("_zoneType").enumValueIndex = (int)s.type;
                exSo.FindProperty("_zoneRadiusMeters").floatValue = s.radius;
                exSo.FindProperty("_label").stringValue = s.label;
                exSo.ApplyModifiedPropertiesWithoutUndo();

                Light l = inst.GetComponentInChildren<Light>(true);
                if (s.type == ExtractionZoneType.QuietEdge) quietExfilLight = l;
                else loudExfilLight = l;
            }
        }

        DestroyByNameIfExists("RaidCoordinator");
        DestroyByNameIfExists("RaidHUD");
        DestroyByNameIfExists("HubOverlay");

        GameObject coreInst = InstantiatePrefabAt(RaidCoreSystemsPrefabPath, "RaidCoreSystems", null, Vector3.zero, Quaternion.identity, Vector3.one);
        RaidGameCoordinator coord = coreInst.GetComponentInChildren<RaidGameCoordinator>(true);
        SuburbAtmosphereController atmo = coreInst.GetComponentInChildren<SuburbAtmosphereController>(true);

        GameObject hubDiorama = GameObject.Find("HubDioramaRoot");
        var coordSo = new SerializedObject(coord);
        coordSo.FindProperty("_playerController").objectReferenceValue = playerInst.GetComponent<ThirdPersonCapsuleController>();
        coordSo.FindProperty("_combatBridge").objectReferenceValue = playerInst.GetComponent<PlayerCombatBridge>();
        coordSo.FindProperty("_hubDioramaRoot").objectReferenceValue = hubDiorama;
        coordSo.FindProperty("_raidCameraRig").objectReferenceValue = cmGo;
        coordSo.ApplyModifiedPropertiesWithoutUndo();

        GameObject sunGo = GameObject.Find("SunLight");
        Light sunLight = sunGo != null ? sunGo.GetComponent<Light>() : null;
        Volume globalVol = UnityEngine.Object.FindAnyObjectByType<Volume>();
        Transform flashlightTf = playerInst.transform.Find("CameraTarget/PlayerFlashlight");
        Light playerFlashlight = flashlightTf != null ? flashlightTf.GetComponent<Light>() : null;

        GameObject envRoot = GameObject.Find("Environment");
        Light pharmacyLight = null;
        var streetLights = new List<Light>();
        if (envRoot != null)
        {
            foreach (Light l in envRoot.GetComponentsInChildren<Light>(true))
            {
                if (l.name == "Light_PharmacyRedCross") pharmacyLight = l;
                else if (l.name.StartsWith("LampLight_", StringComparison.Ordinal)) streetLights.Add(l);
            }
        }

        if (atmo != null)
        {
            var atmoSo = new SerializedObject(atmo);
            atmoSo.FindProperty("_sunLight").objectReferenceValue = sunLight;
            atmoSo.FindProperty("_globalVolume").objectReferenceValue = globalVol;
            atmoSo.FindProperty("_playerFlashlight").objectReferenceValue = playerFlashlight;
            atmoSo.FindProperty("_pharmacyBeaconLight").objectReferenceValue = pharmacyLight;
            atmoSo.FindProperty("_loudExfilAlarmLight").objectReferenceValue = loudExfilLight;
            atmoSo.FindProperty("_quietExfilBeaconLight").objectReferenceValue = quietExfilLight;
            atmoSo.FindProperty("_hubDioramaCameraAnchor").objectReferenceValue = hubDiorama != null ? hubDiorama.transform.Find("CM_HubDioramaCamera") : null;
            SerializedProperty slProp = atmoSo.FindProperty("_streetLights");
            slProp.arraySize = streetLights.Count;
            for (int i = 0; i < streetLights.Count; i++)
            {
                slProp.GetArrayElementAtIndex(i).objectReferenceValue = streetLights[i];
            }
            atmoSo.ApplyModifiedPropertiesWithoutUndo();
        }

        NavMeshSurface navSurface = UnityEngine.Object.FindAnyObjectByType<NavMeshSurface>();
        if (navSurface != null)
        {
            navSurface.BuildNavMesh();
        }
    }

    // =========================================================================
    // SHARED HELPERS
    // =========================================================================

    private static void SetCameraPoseProp(SerializedObject so, string propName, Vector3 pos, Vector3 lookTarget, float fov)
    {
        SerializedProperty p = so.FindProperty(propName);
        if (p == null) return;
        p.FindPropertyRelative("Position").vector3Value = pos;
        p.FindPropertyRelative("LookTarget").vector3Value = lookTarget;
        p.FindPropertyRelative("FieldOfView").floatValue = fov;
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
                    // Never clobber dedicated character PBR materials with concrete fallbacks!
                    mapped[i] = current[i];
                }
                else if (mats.TryGetValue("Mat_BunkerConcrete", out Material bunkerFallback))
                {
                    mapped[i] = bunkerFallback;
                }
                else
                {
                    mapped[i] = mats["Mat_Concrete"];
                }
            }
            renderer.sharedMaterials = mapped;
        }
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

    private static Texture2D LoadUiTex(string nameNoExt)
    {
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{UiTexRoot}/{nameNoExt}.png");
        if (tex == null) throw new Exception($"Missing UI texture: {UiTexRoot}/{nameNoExt}.png");
        return tex;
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

    private static GameObject InstantiatePrefabAt(string prefabPath, string name, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null) throw new Exception($"Missing prefab at {prefabPath}");
        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        inst.name = name;
        inst.transform.position = pos;
        inst.transform.rotation = rot;
        inst.transform.localScale = scale;
        return inst;
    }

    private static void DestroyByNameIfExists(string name)
    {
        GameObject go = GameObject.Find(name);
        if (go != null) UnityEngine.Object.DestroyImmediate(go);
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
