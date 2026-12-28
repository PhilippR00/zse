using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;
using ZSE.Game.Runtime;

public static class Milestone3FoundationBuilder
{
    private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
    private const string Map02ScenePath = "Assets/_Project/Scenes/Map02_Altstadt.unity";
    private const string HubBunkerScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";
    private const string PrefabRoot = "Assets/_Project/Prefabs";
    private const string ZseGameAppPrefabPath = PrefabRoot + "/Core/ZseGameApp.prefab";

    private const string TexRoot = "Assets/_Project/Art/Textures";
    private const string Hub20TexRoot = "Assets/_Project/Art/Textures/Hub20";
    private const string UiTexRoot = "Assets/_Project/Art/UI";
    private const string MatRoot = "Assets/_Project/Art/Materials";
    private const string EnvModelRoot = "Assets/_Project/Art/Models/Environment";
    private const string CharModelRoot = "Assets/_Project/Art/Models/CharactersAndWeapons";
    private const string V3VehicleModelRoot = "Assets/_Project/Art/Models/Environment/V3/Vehicles";
    private const string V3InteriorPropRoot = "Assets/_Project/Art/Models/Architecture/InteriorProps";
    private const string HubVolumeProfilePath = "Assets/_Project/Settings/HubBunkerVolumeProfile.asset";
    private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
    private const string HubBunkerUxmlPath = "Assets/_Project/UI/Hub/HubBunkerScreen.uxml";

    public static string BuildHub20MaterialsOnly()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        ConfigureBunkerPbrTextureImporters();
        ConfigureHub20DiegeticTextureImporters();
        ConfigureHub20HeroPbrTextureImporters();
        LoadAndCreateBunkerMaterials();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return "Hub20 Pass 3 PBR materials configured & saved cleanly.";
    }

    /// <summary>
    /// Isolated Hub-Bunker rebuild entry point (no cross-file CharacterOverhaulBuilder call so
    /// single-file script execution works cleanly). Run CharacterOverhaulBuilder.BuildCrewV3Roster()
    /// first when crew assets changed, then BuildPhase2()/RebuildHubAndCrew().
    /// </summary>
    public static string RebuildHubAndCrew()
    {
        return BuildPhase2();
    }

    public static string BuildPhase2()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        ConfigureUiTextureImporters();
        ConfigureBunkerPbrTextureImporters();
        ConfigureHub20DiegeticTextureImporters();
        ConfigureHub20HeroPbrTextureImporters();

        Dictionary<string, Material> mats = LoadAndCreateBunkerMaterials();
        VolumeProfile hubProfile = CreateOrUpdateHubVolumeProfile();
        CreateOrUpdateZseGameAppPrefab();

        BuildHubBunkerScene(mats, hubProfile);
        ConfigureBuildSettings();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        return "Milestone3FoundationBuilder Hub-Bunker 2.0 OK: Diegetic textures + 13 Hub 2.0 materials + modular Bunker 04 + v3 props + SUV Garage + URP Forward+ lighting + 9+4 camera poses built.";
    }

    // =========================================================================
    // TEXTURE IMPORTERS & MATERIALS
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
            bool isTitleLogo = string.Equals(fileName, "T_UI_ZseTitleLogo", StringComparison.OrdinalIgnoreCase);
            bool isEmblem = string.Equals(fileName, "T_UI_ZseEmblem", StringComparison.OrdinalIgnoreCase) || isTitleLogo;
            bool dirty = false;

            if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
            if (!importer.sRGBTexture) { importer.sRGBTexture = true; dirty = true; }
            // Enable mipmaps on T_SectorMap_Suburb & Trader portraits so 3D diorama surfaces render crisp without aliasing!
            bool wantMipmaps = isSectorMap || fileName.StartsWith("T_UI_Trader_", StringComparison.OrdinalIgnoreCase);
            if (importer.mipmapEnabled != wantMipmaps) { importer.mipmapEnabled = wantMipmaps; dirty = true; }
            if (wantMipmaps && importer.anisoLevel != 8) { importer.anisoLevel = 8; dirty = true; }
            if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
            if (importer.filterMode != FilterMode.Bilinear) { importer.filterMode = FilterMode.Bilinear; dirty = true; }
            if (importer.npotScale != TextureImporterNPOTScale.None) { importer.npotScale = TextureImporterNPOTScale.None; dirty = true; }

            bool isIcon = fileName.StartsWith("T_UI_Icon_", StringComparison.OrdinalIgnoreCase);
            int targetMax = (isSectorMap || isTitleLogo) ? 2048 : (isIcon ? 512 : 1024);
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
            if (fileName.StartsWith("T_Bunker_", StringComparison.OrdinalIgnoreCase)) continue; // handled by diegetic configurator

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
                if (importer.textureCompression != TextureImporterCompression.Compressed) { importer.textureCompression = TextureImporterCompression.Compressed; dirty = true; }
                if (importer.maxTextureSize > 1024) { importer.maxTextureSize = 1024; dirty = true; }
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

    private static void ConfigureHub20DiegeticTextureImporters()
    {
        string[] diegetic =
        {
            "T_Bunker_RadioDial",
            "T_Bunker_WorkbenchBlueprint",
            "T_Bunker_DossierBoard",
            "T_Bunker_MedMonitor",
        };

        for (int i = 0; i < diegetic.Length; i++)
        {
            string path = $"{TexRoot}/{diegetic[i]}.png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) continue;

            int maxRes = string.Equals(diegetic[i], "T_Bunker_MedMonitor", StringComparison.OrdinalIgnoreCase) ? 512 : 1024;
            bool dirty = false;
            if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
            if (!importer.sRGBTexture) { importer.sRGBTexture = true; dirty = true; }
            if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; dirty = true; }
            if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
            if (importer.anisoLevel != 8) { importer.anisoLevel = 8; dirty = true; }
            if (importer.textureCompression != TextureImporterCompression.Compressed) { importer.textureCompression = TextureImporterCompression.Compressed; dirty = true; }
            if (importer.maxTextureSize != maxRes) { importer.maxTextureSize = maxRes; dirty = true; }
            if (dirty)
            {
                importer.SaveAndReimport();
            }
        }
    }

    private static void ConfigureHub20HeroPbrTextureImporters()
    {
        if (!AssetDatabase.IsValidFolder(Hub20TexRoot)) return;
        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { Hub20TexRoot });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string fileName = Path.GetFileNameWithoutExtension(path);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) continue;

            bool isHero1K = fileName.StartsWith("T_Hub20_WorkbenchBeech", StringComparison.OrdinalIgnoreCase)
                         || fileName.StartsWith("T_Hub20_BlastArmorSteel", StringComparison.OrdinalIgnoreCase)
                         || fileName.StartsWith("T_Hub20_MonolithConcrete", StringComparison.OrdinalIgnoreCase)
                         || fileName.StartsWith("T_Hub20_EpoxyFloor", StringComparison.OrdinalIgnoreCase)
                         || fileName.StartsWith("T_Hub20_DadoWall", StringComparison.OrdinalIgnoreCase);

            bool isDiegeticClamp = string.Equals(fileName, "T_Hub20_CrewBoard", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(fileName, "T_Hub20_WovenRug_Albedo", StringComparison.OrdinalIgnoreCase);

            bool isNormal = fileName.EndsWith("_Normal", StringComparison.OrdinalIgnoreCase);
            bool isAux = fileName.EndsWith("_AO", StringComparison.OrdinalIgnoreCase)
                      || fileName.EndsWith("_MetallicSmoothness", StringComparison.OrdinalIgnoreCase);

            int targetMax = isDiegeticClamp && fileName.StartsWith("T_Hub20_CrewBoard", StringComparison.OrdinalIgnoreCase)
                ? 1024
                : (isAux ? (isHero1K ? 512 : 256) : (isHero1K ? 1024 : 512));
            bool dirty = false;

            if (isNormal)
            {
                if (importer.textureType != TextureImporterType.NormalMap) { importer.textureType = TextureImporterType.NormalMap; dirty = true; }
                if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
            }
            else if (isAux)
            {
                if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
            }
            else
            {
                if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                if (!importer.sRGBTexture) { importer.sRGBTexture = true; dirty = true; }
            }

            if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; dirty = true; }
            TextureWrapMode hubWrap = isDiegeticClamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            if (importer.wrapMode != hubWrap) { importer.wrapMode = hubWrap; dirty = true; }
            if (importer.anisoLevel != (isAux ? 2 : 8)) { importer.anisoLevel = isAux ? 2 : 8; dirty = true; }
            if (importer.textureCompression != TextureImporterCompression.Compressed) { importer.textureCompression = TextureImporterCompression.Compressed; dirty = true; }
            if (importer.maxTextureSize != targetMax) { importer.maxTextureSize = targetMax; dirty = true; }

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

        // Core Bunker PBR Materials
        dict["Mat_BunkerConcrete"] = BuildTexturedLit(
            "Mat_BunkerConcrete", urpLit, "T_BunkerConcrete",
            new Color(0.82f, 0.83f, 0.84f, 1f), metallic: 0.0f, smoothness: 0.24f, bumpScale: 1.05f, Vector2.one);

        dict["Mat_BunkerFloorGrime"] = BuildTexturedLit(
            "Mat_BunkerFloorGrime", urpLit, "T_BunkerFloorGrime",
            new Color(0.86f, 0.87f, 0.88f, 1f), metallic: 0.0f, smoothness: 0.42f, bumpScale: 0.95f, Vector2.one);

        dict["Mat_BunkerSteelDoor"] = BuildTexturedLit(
            "Mat_BunkerSteelDoor", urpLit, "T_BunkerSteelDoor",
            new Color(0.95f, 0.96f, 0.98f, 1f), metallic: 0.70f, smoothness: 0.52f, bumpScale: 1.05f, Vector2.one);

        dict["Mat_BunkerWorkbench"] = BuildTexturedLit(
            "Mat_BunkerWorkbench", urpLit, "T_BunkerWorkbench",
            new Color(0.94f, 0.90f, 0.86f, 1f), metallic: 0.10f, smoothness: 0.36f, bumpScale: 0.95f, Vector2.one);

        dict["Mat_BunkerLampEmissive"] = BuildEmissiveLit(
            "Mat_BunkerLampEmissive", urpLit,
            ZseArtPalette.StreetLampWarm,
            ZseArtPalette.StreetLampWarm * 2.8f,
            metallic: 0.0f,
            smoothness: 0.50f);

        // Hub-Bunker 2.0 Diegetic Surface Materials
        dict["Mat_Hub_TacticalMapTable"] = BuildDiegeticTextureMat(
            "Mat_Hub_TacticalMapTable", urpLit, LoadUiTex("T_SectorMap_Suburb"),
            Color.white, smoothness: 0.44f, emissionMultiplier: 0.24f);

        dict["Mat_Hub_RadioDial"] = BuildDiegeticTextureMat(
            "Mat_Hub_RadioDial", urpLit, LoadTex("T_Bunker_RadioDial"),
            Color.white, smoothness: 0.52f, emissionMultiplier: 0.95f);

        dict["Mat_Hub_WorkbenchBlueprint"] = BuildDiegeticTextureMat(
            "Mat_Hub_WorkbenchBlueprint", urpLit, LoadTex("T_Bunker_WorkbenchBlueprint"),
            new Color(0.96f, 0.96f, 0.96f, 1f), smoothness: 0.16f, emissionMultiplier: 0.04f);

        dict["Mat_Hub_DossierBoard"] = BuildDiegeticTextureMat(
            "Mat_Hub_DossierBoard", urpLit, LoadTex("T_Bunker_DossierBoard"),
            new Color(0.95f, 0.94f, 0.92f, 1f), smoothness: 0.15f, emissionMultiplier: 0.03f);

        dict["Mat_Hub_MedMonitor"] = BuildDiegeticTextureMat(
            "Mat_Hub_MedMonitor", urpLit, LoadTex("T_Bunker_MedMonitor"),
            Color.white, smoothness: 0.60f, emissionMultiplier: 1.05f);

        dict["Mat_Hub_TraderMedic"] = BuildDiegeticTextureMat(
            "Mat_Hub_TraderMedic", urpLit, LoadUiTex("T_UI_Trader_Medic"),
            Color.white, smoothness: 0.26f, emissionMultiplier: 0.10f);

        dict["Mat_Hub_TraderTech"] = BuildDiegeticTextureMat(
            "Mat_Hub_TraderTech", urpLit, LoadUiTex("T_UI_Trader_Tech"),
            Color.white, smoothness: 0.26f, emissionMultiplier: 0.10f);

        dict["Mat_Hub_TraderQuartermaster"] = BuildDiegeticTextureMat(
            "Mat_Hub_TraderQuartermaster", urpLit, LoadUiTex("T_UI_Trader_Quartermaster"),
            Color.white, smoothness: 0.26f, emissionMultiplier: 0.10f);

        // Hub 2.0 Dynamic Status Lamp & Vehicle Headlight Materials
        dict["Mat_Hub_StatusLampIdle"] = BuildEmissiveLit(
            "Mat_Hub_StatusLampIdle", urpLit,
            new Color(0.18f, 0.21f, 0.24f, 1f),
            new Color(0.05f, 0.07f, 0.09f, 1f),
            metallic: 0.25f, smoothness: 0.55f);

        dict["Mat_Hub_StatusLampAmber"] = BuildEmissiveLit(
            "Mat_Hub_StatusLampAmber", urpLit,
            ZseArtPalette.QuarantineAmber,
            ZseArtPalette.QuarantineAmber * 3.2f,
            metallic: 0.0f, smoothness: 0.65f);

        dict["Mat_Hub_StatusLampGreen"] = BuildEmissiveLit(
            "Mat_Hub_StatusLampGreen", urpLit,
            new Color(0.32f, 0.82f, 0.44f, 1f),
            new Color(0.32f, 0.88f, 0.46f, 1f) * 3.0f,
            metallic: 0.0f, smoothness: 0.65f);

        dict["Mat_Hub_StatusLampRed"] = BuildEmissiveLit(
            "Mat_Hub_StatusLampRed", urpLit,
            ZseArtPalette.MedicalInfectionRed,
            ZseArtPalette.MedicalInfectionRed * 3.4f,
            metallic: 0.0f, smoothness: 0.65f);

        dict["Mat_Hub_HeadlightWarm"] = BuildEmissiveLit(
            "Mat_Hub_HeadlightWarm", urpLit,
            new Color(1.0f, 0.94f, 0.82f, 1f),
            new Color(1.0f, 0.90f, 0.72f, 1f) * 3.6f,
            metallic: 0.0f, smoothness: 0.80f);

        // Hub 2.0 Pass 3 — Dedicated Nano Banana Hero PBR Material Palette (ZERO recycled plaster/tile-concrete/tile-steel!)
        dict["Mat_Hub20_RadioHammertone"] = BuildTexturedLitAt(
            "Mat_Hub20_RadioHammertone", urpLit, Hub20TexRoot, "T_Hub20_RadioHammertone",
            new Color(0.96f, 0.98f, 0.95f, 1f), metallic: 0.48f, smoothness: 0.50f, bumpScale: 0.75f, new Vector2(1.4f, 1.4f));

        dict["Mat_Hub20_DeviceAnthracite"] = BuildTexturedLitAt(
            "Mat_Hub20_DeviceAnthracite", urpLit, Hub20TexRoot, "T_Hub20_DeviceAnthracite",
            new Color(0.95f, 0.96f, 0.98f, 1f), metallic: 0.52f, smoothness: 0.44f, bumpScale: 0.60f, new Vector2(1.5f, 1.5f));

        dict["Mat_Hub20_WorkbenchBeech"] = BuildTexturedLitAt(
            "Mat_Hub20_WorkbenchBeech", urpLit, Hub20TexRoot, "T_Hub20_WorkbenchBeech",
            new Color(0.96f, 0.93f, 0.89f, 1f), metallic: 0.0f, smoothness: 0.36f, bumpScale: 0.75f, new Vector2(1.0f, 1.0f));

        dict["Mat_Hub20_WorkshopSteel"] = BuildTexturedLitAt(
            "Mat_Hub20_WorkshopSteel", urpLit, Hub20TexRoot, "T_Hub20_WorkshopSteel",
            new Color(0.94f, 0.96f, 0.99f, 1f), metallic: 0.62f, smoothness: 0.46f, bumpScale: 0.60f, new Vector2(1.4f, 1.4f));

        dict["Mat_Hub20_GunsmithMat"] = BuildTexturedLitAt(
            "Mat_Hub20_GunsmithMat", urpLit, Hub20TexRoot, "T_Hub20_GunsmithMat",
            new Color(0.92f, 0.93f, 0.95f, 1f), metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.75f, new Vector2(2.2f, 2.2f));

        dict["Mat_Hub20_LampEnamel"] = BuildTexturedLitAt(
            "Mat_Hub20_LampEnamel", urpLit, Hub20TexRoot, "T_Hub20_LampEnamel",
            new Color(0.95f, 0.98f, 0.97f, 1f), metallic: 0.35f, smoothness: 0.68f, bumpScale: 0.45f, new Vector2(1.2f, 1.2f));

        dict["Mat_Hub20_MedEnamelWhite"] = BuildTexturedLitAt(
            "Mat_Hub20_MedEnamelWhite", urpLit, Hub20TexRoot, "T_Hub20_MedEnamelWhite",
            new Color(0.97f, 0.98f, 0.97f, 1f), metallic: 0.14f, smoothness: 0.68f, bumpScale: 0.25f, new Vector2(1.2f, 1.2f));

        dict["Mat_Hub20_BrushedStainless"] = BuildTexturedLitAt(
            "Mat_Hub20_BrushedStainless", urpLit, Hub20TexRoot, "T_Hub20_BrushedStainless",
            new Color(0.95f, 0.97f, 0.99f, 1f), metallic: 0.88f, smoothness: 0.66f, bumpScale: 0.50f, new Vector2(1.4f, 1.4f));

        dict["Mat_Hub20_MedLeather"] = BuildTexturedLitAt(
            "Mat_Hub20_MedLeather", urpLit, Hub20TexRoot, "T_Hub20_MedLeather",
            new Color(0.96f, 0.98f, 0.98f, 1f), metallic: 0.0f, smoothness: 0.38f, bumpScale: 0.70f, new Vector2(2.0f, 2.0f));

        dict["Mat_Hub20_BlastArmorSteel"] = BuildTexturedLitAt(
            "Mat_Hub20_BlastArmorSteel", urpLit, Hub20TexRoot, "T_Hub20_BlastArmorSteel",
            new Color(0.96f, 0.97f, 0.98f, 1f), metallic: 0.76f, smoothness: 0.48f, bumpScale: 0.90f, new Vector2(1.0f, 1.0f));

        dict["Mat_Hub20_MonolithConcrete"] = BuildTexturedLitAt(
            "Mat_Hub20_MonolithConcrete", urpLit, Hub20TexRoot, "T_Hub20_MonolithConcrete",
            new Color(0.88f, 0.89f, 0.87f, 1f), metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.85f, new Vector2(1.0f, 1.0f));

        dict["Mat_Hub20_CrewWood"] = BuildTexturedLitAt(
            "Mat_Hub20_CrewWood", urpLit, Hub20TexRoot, "T_Hub20_CrewWood",
            new Color(0.95f, 0.92f, 0.88f, 1f), metallic: 0.0f, smoothness: 0.34f, bumpScale: 0.70f, new Vector2(1.0f, 1.0f));

        // Clean Smooth Accent / Furniture Paint Variants (reusing Hub20 non-plaster micro-grain normals)
        dict["Mat_Hub20_LockerBlue"] = BuildTexturedLitAt(
            "Mat_Hub20_LockerBlue", urpLit, Hub20TexRoot, "T_Hub20_WorkshopSteel",
            new Color(0.58f, 0.74f, 0.86f, 1f), metallic: 0.45f, smoothness: 0.50f, bumpScale: 0.45f, new Vector2(1.4f, 1.4f));

        dict["Mat_Hub20_CabinetGrey"] = BuildTexturedLitAt(
            "Mat_Hub20_CabinetGrey", urpLit, Hub20TexRoot, "T_Hub20_MedEnamelWhite",
            new Color(0.46f, 0.50f, 0.52f, 1f), metallic: 0.32f, smoothness: 0.48f, bumpScale: 0.25f, new Vector2(1.2f, 1.2f));

        dict["Mat_Hub20_LampReflector"] = BuildEmissiveLit(
            "Mat_Hub20_LampReflector", urpLit,
            new Color(0.94f, 0.92f, 0.86f, 1f),
            new Color(0.95f, 0.86f, 0.68f, 1f) * 0.22f,
            metallic: 0.05f, smoothness: 0.78f);

        dict["Mat_Hub20_RedCrossEnamel"] = BuildSmoothSolidLit(
            "Mat_Hub20_RedCrossEnamel", urpLit,
            new Color(0.72f, 0.14f, 0.11f, 1f), metallic: 0.08f, smoothness: 0.62f);

        dict["Mat_Hub20_BrassAccent"] = BuildSmoothSolidLit(
            "Mat_Hub20_BrassAccent", urpLit,
            new Color(0.74f, 0.60f, 0.32f, 1f), metallic: 0.86f, smoothness: 0.62f);

        // Hub 2.0 Pass 4 — Expanded Lounge, Kitchenette & Bunker Architectural Realism Materials
        dict["Mat_Hub20_EpoxyFloor"] = BuildTexturedLitAt(
            "Mat_Hub20_EpoxyFloor", urpLit, Hub20TexRoot, "T_Hub20_EpoxyFloor",
            new Color(0.92f, 0.94f, 0.96f, 1f), metallic: 0.04f, smoothness: 0.40f, bumpScale: 0.85f, new Vector2(1.0f, 1.0f));

        dict["Mat_Hub20_DadoWall"] = BuildTexturedLitAt(
            "Mat_Hub20_DadoWall", urpLit, Hub20TexRoot, "T_Hub20_DadoWall",
            new Color(0.92f, 0.95f, 0.94f, 1f), metallic: 0.05f, smoothness: 0.36f, bumpScale: 0.80f, new Vector2(1.0f, 1.0f));

        dict["Mat_Hub20_KitchenTile"] = BuildTexturedLitAt(
            "Mat_Hub20_KitchenTile", urpLit, Hub20TexRoot, "T_Hub20_KitchenTile",
            new Color(0.96f, 0.96f, 0.94f, 1f), metallic: 0.0f, smoothness: 0.66f, bumpScale: 0.90f, new Vector2(1.0f, 1.0f));

        dict["Mat_Hub20_SpiralDuct"] = BuildTexturedLitAt(
            "Mat_Hub20_SpiralDuct", urpLit, Hub20TexRoot, "T_Hub20_SpiralDuct",
            new Color(0.94f, 0.96f, 0.98f, 1f), metallic: 0.78f, smoothness: 0.50f, bumpScale: 0.95f, new Vector2(1.0f, 1.0f));

        dict["Mat_Hub20_CorrugatedShutter"] = BuildTexturedLitAt(
            "Mat_Hub20_CorrugatedShutter", urpLit, Hub20TexRoot, "T_Hub20_CorrugatedShutter",
            new Color(0.94f, 0.95f, 0.96f, 1f), metallic: 0.62f, smoothness: 0.44f, bumpScale: 1.0f, new Vector2(1.0f, 1.0f));

        dict["Mat_Hub20_WovenRug"] = BuildTexturedLitAt(
            "Mat_Hub20_WovenRug", urpLit, Hub20TexRoot, "T_Hub20_WovenRug",
            new Color(0.95f, 0.94f, 0.92f, 1f), metallic: 0.0f, smoothness: 0.12f, bumpScale: 0.85f, new Vector2(1.0f, 1.0f));

        dict["Mat_Hub20_HazardChevron"] = BuildTexturedLitAt(
            "Mat_Hub20_HazardChevron", urpLit, Hub20TexRoot, "T_Hub20_HazardChevron",
            new Color(0.95f, 0.94f, 0.90f, 1f), metallic: 0.18f, smoothness: 0.34f, bumpScale: 0.55f, new Vector2(1.0f, 1.0f));

        dict["Mat_Hub20_CrewBoard"] = BuildDiegeticTextureMat(
            "Mat_Hub20_CrewBoard", urpLit, AssetDatabase.LoadAssetAtPath<Texture2D>($"{Hub20TexRoot}/T_Hub20_CrewBoard.png"),
            new Color(0.96f, 0.95f, 0.92f, 1f), smoothness: 0.14f, emissionMultiplier: 0.04f);

        dict["Mat_Hub20_RationLabel"] = BuildDiegeticTextureMat(
            "Mat_Hub20_RationLabel", urpLit, AssetDatabase.LoadAssetAtPath<Texture2D>($"{Hub20TexRoot}/T_Hub20_RationLabel.png"),
            new Color(0.94f, 0.92f, 0.88f, 1f), smoothness: 0.24f, emissionMultiplier: 0.0f);

        dict["Mat_Hub20_WaterPlastic"] = BuildSmoothSolidLit(
            "Mat_Hub20_WaterPlastic", urpLit,
            new Color(0.20f, 0.30f, 0.40f, 1f), metallic: 0.02f, smoothness: 0.42f);

        dict["Mat_Hub20_CeramicCream"] = BuildSmoothSolidLit(
            "Mat_Hub20_CeramicCream", urpLit,
            new Color(0.82f, 0.79f, 0.72f, 1f), metallic: 0.0f, smoothness: 0.68f);

        dict["Mat_Hub20_CastIron"] = BuildSmoothSolidLit(
            "Mat_Hub20_CastIron", urpLit,
            new Color(0.11f, 0.115f, 0.12f, 1f), metallic: 0.45f, smoothness: 0.28f);

        dict["Mat_Hub20_ApplianceOlive"] = BuildTexturedLitAt(
            "Mat_Hub20_ApplianceOlive", urpLit, Hub20TexRoot, "T_Hub20_LampEnamel",
            new Color(0.76f, 0.82f, 0.74f, 1f), metallic: 0.26f, smoothness: 0.62f, bumpScale: 0.30f, new Vector2(1.2f, 1.2f));

        // Merge Characters subfolder materials so RemapMaterials resolves Viktor + all 5 Crew Characters!
        if (AssetDatabase.IsValidFolder(MatRoot + "/Characters"))
        {
            string[] charMatGuids = AssetDatabase.FindAssets("t:Material", new[] { MatRoot + "/Characters" });
            foreach (string guid in charMatGuids)
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                Material cm = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (cm != null) dict[Path.GetFileNameWithoutExtension(p)] = cm;
            }
        }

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
        bloom.intensity.value = 0.34f;
        bloom.scatter.overrideState = true;
        bloom.scatter.value = 0.66f;

        ColorAdjustments colorAdj = GetOrAddOverride<ColorAdjustments>(profile);
        colorAdj.active = true;
        colorAdj.postExposure.overrideState = true;
        colorAdj.postExposure.value = 0.14f;
        colorAdj.contrast.overrideState = true;
        colorAdj.contrast.value = 10f;
        colorAdj.saturation.overrideState = true;
        colorAdj.saturation.value = 6f;

        Vignette vig = GetOrAddOverride<Vignette>(profile);
        vig.active = true;
        vig.color.overrideState = true;
        vig.color.value = ZseArtPalette.CoolShadowBase;
        vig.intensity.overrideState = true;
        vig.intensity.value = 0.24f;
        vig.smoothness.overrideState = true;
        vig.smoothness.value = 0.50f;

        // Soft-Light balanced cool shadows (never dark RGB like 0.09 which crushes concrete interiors to black!)
        SplitToning split = GetOrAddOverride<SplitToning>(profile);
        split.active = true;
        split.shadows.overrideState = true;
        split.shadows.value = new Color(0.45f, 0.49f, 0.55f, 1f);
        split.highlights.overrideState = true;
        split.highlights.value = new Color(0.62f, 0.57f, 0.50f, 1f);
        split.balance.overrideState = true;
        split.balance.value = -4f;

        FilmGrain grain = GetOrAddOverride<FilmGrain>(profile);
        grain.active = true;
        grain.type.overrideState = true;
        grain.type.value = FilmGrainLookup.Thin1;
        grain.intensity.overrideState = true;
        grain.intensity.value = 0.08f;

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
            SetObjProp(so, "_itemsAndLoadoutsJson", AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/items_and_loadouts.json"));
            SetObjProp(so, "_infectionConfigJson", AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/infection.json"));
            SetObjProp(so, "_sectorCatalogJson", AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/sectors.json"));
            SetObjProp(so, "_tradersConfigJson", AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/traders.json"));
            SetObjProp(so, "_bunkerAndCraftingConfigJson", AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/bunker_and_crafting.json"));
            SetObjProp(so, "_crewAndSkillsConfigJson", AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/crew_and_skills.json"));
            SetObjProp(so, "_weaponsConfigJson", AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/weapons.json"));
            SetObjProp(so, "_coopRaidConfigJson", AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/coop_raid.json"));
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

    // =========================================================================
    // HUB_BUNKER 2.0 SCENE CONSTRUCTION
    // =========================================================================

    private static void BuildHubBunkerScene(Dictionary<string, Material> mats, VolumeProfile hubProfile)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Balanced cool-slate underground trilight bounce so concrete details stay richly legible in every alcove
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.18f, 0.22f, 0.28f, 1f);
        RenderSettings.ambientEquatorColor = new Color(0.14f, 0.15f, 0.18f, 1f);
        RenderSettings.ambientGroundColor = new Color(0.11f, 0.12f, 0.14f, 1f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.08f, 0.11f, 0.14f, 1f);
        RenderSettings.fogDensity = 0.012f;

        // 1. Main Camera with URP Post-Processing + SMAA
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        camGo.transform.position = new Vector3(-1.85f, 1.66f, -4.55f);
        camGo.transform.LookAt(new Vector3(0.45f, 1.24f, 0.95f));

        Camera hubCam = camGo.AddComponent<Camera>();
        hubCam.clearFlags = CameraClearFlags.SolidColor;
        hubCam.backgroundColor = ZseArtPalette.CoolShadowBase;
        hubCam.fieldOfView = 46f;
        hubCam.nearClipPlane = 0.08f;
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

        // 3. Modular 3D Civil-Defense Bunker 04 (ZERO raid entities, ZERO zombies, ZERO NavMesh!)
        var envRoot = new GameObject("BunkerDiorama");
        GameObject bunkerFbx = AssetDatabase.LoadAssetAtPath<GameObject>(EnvModelRoot + "/Env_HubBunker.fbx");
        if (bunkerFbx == null) throw new Exception("Missing Env_HubBunker.fbx!");
        GameObject bunkerInst = (GameObject)PrefabUtility.InstantiatePrefab(bunkerFbx, envRoot.transform);
        bunkerInst.name = "Env_HubBunker";
        bunkerInst.transform.position = Vector3.zero;
        bunkerInst.transform.rotation = Quaternion.identity;
        RemapMaterials(bunkerInst, mats);

        // 3b. High-Quality v3 Props & Zivilschutz Garage SUV!
        var propsRoot = new GameObject("BunkerV3Props");
        propsRoot.transform.SetParent(envRoot.transform, false);

        // Zivilschutz Expedition SUV inside North-East Garage Bay (matches Anchor_Garage_Vehicle + Mod_Garage_VehicleKit!)
        GameObject garageSuv = InstantiateModelProp(
            V3VehicleModelRoot + "/Prop_Veh_SUV_V3.fbx",
            "GarageVehicle_SUV_V3",
            propsRoot.transform,
            new Vector3(2.95f, 0.0f, 7.28f),
            Quaternion.Euler(0f, 192f, 0f),
            mats,
            carPaintOverride: mats.TryGetValue("Mat_CarBodyOlive", out Material olivePaint) ? olivePaint : null);

        // Crew Quarters v3 Furnishings (Expanded South-West Lounge & Kitchen Wing — Issues #176 & #181!)
        InstantiateModelProp(V3InteriorPropRoot + "/Prop_KitchenCounter_V3.fbx", "CrewProp_KitchenCounter", propsRoot.transform,
            new Vector3(-2.18f, 0.0f, -8.14f), Quaternion.Euler(0f, 0f, 0f), mats,
            isHubV3Prop: true, steelOverride: mats["Mat_Hub20_BrushedStainless"]);
        InstantiateModelProp(V3InteriorPropRoot + "/Prop_SofaTable_V3.fbx", "CrewProp_Sofa", propsRoot.transform,
            new Vector3(-6.98f, 0.0f, -4.55f), Quaternion.Euler(0f, 90f, 0f), mats, isHubV3Prop: true);

        // Armory & Personal Dossier v3 Props (BUG-037: zero overlap with DossierFrame or East Pilasters!)
        InstantiateModelProp(V3InteriorPropRoot + "/Prop_LockerUnit_V3.fbx", "ArmoryProp_Lockers", propsRoot.transform,
            new Vector3(4.96f, 0.0f, 3.35f), Quaternion.Euler(0f, -90f, 0f), mats,
            isHubV3Prop: true, steelOverride: mats["Mat_Hub20_LockerBlue"]);
        InstantiateModelProp(V3InteriorPropRoot + "/Prop_FilingCabinet_V3.fbx", "DossierProp_FilingCabinet", propsRoot.transform,
            new Vector3(-0.55f, 0.0f, 4.08f), Quaternion.Euler(0f, 180f, 0f), mats,
            isHubV3Prop: true, steelOverride: mats["Mat_Hub20_CabinetGrey"]);

        // Atmospheric Supply Crates & Pallets (South-East Comms Office & Garage Bay!)
        InstantiateModelProp(V3InteriorPropRoot + "/Prop_PalletStack_V3.fbx", "BunkerProp_PalletSouth", propsRoot.transform,
            new Vector3(2.05f, 0.0f, -7.82f), Quaternion.Euler(0f, 4f, 0f), mats, isHubV3Prop: true);
        InstantiateModelProp(V3InteriorPropRoot + "/Prop_CardboardBoxes_V3.fbx", "BunkerProp_BoxesSouth", propsRoot.transform,
            new Vector3(3.38f, 0.0f, -7.84f), Quaternion.Euler(0f, -12f, 0f), mats, isHubV3Prop: true);
        InstantiateModelProp(V3InteriorPropRoot + "/Prop_PalletStack_V3.fbx", "GarageProp_PalletBack", propsRoot.transform,
            new Vector3(5.00f, 0.0f, 9.52f), Quaternion.Euler(0f, 90f, 0f), mats, isHubV3Prop: true);

        // 4b. 5 Rigged v3 Crew Specialist Characters seated at Anchor_CrewSeat_* (Issue #176!)
        var crewRootGo = new GameObject("CrewCharacters");
        crewRootGo.transform.SetParent(envRoot.transform, false);
        (string roleId, string objName, string fbxName, string seatAnchor, string legacySpecBay)[] crewSpecs =
        {
            ("crew_medic",    "CrewChar_Medic",    "Char_Crew_Medic.fbx",    "Anchor_CrewSeat_Medic",    "Mod_Crew_Spec_Medic"),
            ("crew_weapons",  "CrewChar_Weapons",  "Char_Crew_Weapons.fbx",  "Anchor_CrewSeat_Weapons",  "Mod_Crew_Spec_Weapons"),
            ("crew_armor",    "CrewChar_Armor",    "Char_Crew_Armor.fbx",    "Anchor_CrewSeat_Armor",    "Mod_Crew_Spec_Armor"),
            ("crew_cook",     "CrewChar_Cook",     "Char_Crew_Cook.fbx",     "Anchor_CrewSeat_Cook",     "Mod_Crew_Spec_Cook"),
            ("crew_mechanic", "CrewChar_Mechanic", "Char_Crew_Mechanic.fbx", "Anchor_CrewSeat_Mechanic", "Mod_Crew_Spec_Mechanic"),
        };
        foreach (var (roleId, objName, fbxName, seatAnchorName, legacySpecBayName) in crewSpecs)
        {
            GameObject cFbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{CharModelRoot}/{fbxName}");
            Transform seatAnchor = FindDescendantTransform(bunkerInst.transform, seatAnchorName);
            if (cFbx == null || seatAnchor == null)
            {
                Debug.LogWarning($"[HubBunker20] Skipping crew character '{objName}' (fbx={cFbx != null}, anchor={seatAnchor != null}).");
                continue;
            }
            GameObject cInst = (GameObject)PrefabUtility.InstantiatePrefab(cFbx, crewRootGo.transform);
            cInst.name = objName;
            cInst.transform.SetPositionAndRotation(seatAnchor.position, seatAnchor.rotation);
            RemapMaterials(cInst, mats);
            foreach (SkinnedMeshRenderer smr in cInst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.updateWhenOffscreen = true;
            }
            AttachCharacterLodGroupIfPresent(cInst);
            ZseRenderingLayers.ApplyRendererLayerMask(cInst.transform, ZseRenderingLayers.CharacterMask);
            HubBunkerLiveStageController.ApplySeatedPoseNow(cInst, roleId);
            cInst.SetActive(false); // Runtime HubBunkerLiveStageController activates when recruited!

            // Hide legacy crew placeholder prop whenever the seated V3 character is placed (Issue #202).
            Transform legacyBay = FindDescendantTransform(bunkerInst.transform, legacySpecBayName);
            if (legacyBay != null)
            {
                legacyBay.gameObject.SetActive(false);
            }
        }

        // 4. Rigged Unity-Humanoid 5-Layer Survivor Hero ("Viktor")
        GameObject survivorFbx = AssetDatabase.LoadAssetAtPath<GameObject>(CharModelRoot + "/Char_Survivor_Hub.fbx");
        if (survivorFbx == null) throw new Exception("Missing Char_Survivor_Hub.fbx!");
        GameObject survivorInst = (GameObject)PrefabUtility.InstantiatePrefab(survivorFbx, envRoot.transform);
        survivorInst.name = "HubSurvivorHero";
        survivorInst.transform.position = new Vector3(0.0f, 0.0f, 0.25f);
        survivorInst.transform.rotation = Quaternion.Euler(0f, 162f, 0f);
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

        // 5. Local Reflection Probe + Subtle Atmospheric Dust Motes
        var probeGo = new GameObject("BunkerReflectionProbe");
        probeGo.transform.SetParent(envRoot.transform, false);
        probeGo.transform.position = new Vector3(0.0f, 1.95f, 0.65f);
        ReflectionProbe probe = probeGo.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Realtime;
        probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
        probe.resolution = 256;
        probe.size = new Vector3(13.5f, 4.8f, 17.5f);
        probe.boxProjection = true;
        probe.intensity = 0.85f;

        CreateBunkerDustMotes(envRoot.transform, mats["Mat_BunkerLampEmissive"]);

        // 6. URP Forward+ Multi-Station Lighting Rig (3 Shadow-Casting Key Spots + Localized Station Practicals)
        var lightsRoot = new GameObject("BunkerLighting");

        // 6a. Central Hero Key Spot + Front Fill + Dramatic Cool Rim (Viktor Loadout, Character Portrait & MainMenu)
        Light ceilingKey = CreateSpotLight(
            "Light_CeilingKey",
            lightsRoot.transform,
            new Vector3(0.45f, 3.22f, -0.78f),
            Quaternion.LookRotation((new Vector3(0.0f, 1.05f, 0.25f) - new Vector3(0.45f, 3.22f, -0.78f)).normalized, Vector3.up),
            new Color(1.0f, 0.91f, 0.78f, 1f),
            intensity: 15.5f,
            range: 9.5f,
            spotAngle: 64f,
            castShadows: true);
        ceilingKey.innerSpotAngle = 28f;
        ceilingKey.shadowStrength = 0.72f;

        CreatePointLight(
            "Light_SurvivorFillFront",
            lightsRoot.transform,
            new Vector3(0.95f, 1.68f, -1.55f),
            new Color(0.97f, 0.93f, 0.88f, 1f),
            intensity: 3.4f,
            range: 6.2f);

        Light coolRimBack = CreatePointLight(
            "Light_CoolSlateRim",
            lightsRoot.transform,
            new Vector3(-0.95f, 2.15f, 1.85f),
            new Color(0.68f, 0.78f, 0.92f, 1f),
            intensity: 4.2f,
            range: 6.4f);

        // 6b. Tactical Map Table Drafting Spot (casts crisp shadows from 3D pins onto T_SectorMap_Suburb!)
        Light mapTableSpot = CreateSpotLight(
            "Light_MapTableDraftingSpot",
            lightsRoot.transform,
            new Vector3(-3.45f, 2.02f, -0.82f),
            Quaternion.LookRotation((new Vector3(-3.68f, 0.90f, -0.80f) - new Vector3(-3.45f, 2.02f, -0.82f)).normalized, Vector3.up),
            new Color(1.0f, 0.90f, 0.74f, 1f),
            intensity: 12.5f,
            range: 5.2f,
            spotAngle: 78f,
            castShadows: true);
        mapTableSpot.innerSpotAngle = 42f;
        mapTableSpot.shadowStrength = 0.65f;

        // 6c. Gunsmith Workbench Gooseneck Spot (warm studio spotlight over flat weapon on rubber mat!)
        Light workbenchSpot = CreateSpotLight(
            "Light_WorkbenchAmber",
            lightsRoot.transform,
            new Vector3(3.98f, 2.02f, -0.08f),
            Quaternion.LookRotation((new Vector3(4.68f, 0.98f, -0.20f) - new Vector3(3.98f, 2.02f, -0.08f)).normalized, Vector3.up),
            ZseArtPalette.StreetLampWarm,
            intensity: 15.5f,
            range: 6.0f,
            spotAngle: 68f,
            castShadows: true);
        workbenchSpot.innerSpotAngle = 32f;
        workbenchSpot.shadowStrength = 0.68f;

        // 6d. Medbay Clinical & Quarantine Infection Light (centered over pilaster-clear Medbay at Z=+1.25!)
        Light medbayRed = CreatePointLight(
            "Light_MedbayRedAccent",
            lightsRoot.transform,
            new Vector3(-3.95f, 2.05f, 1.25f),
            ZseArtPalette.MedicalInfectionRed,
            intensity: 3.6f,
            range: 5.2f);

        CreatePointLight(
            "Light_MedbayClinicalFill",
            lightsRoot.transform,
            new Vector3(-3.75f, 2.65f, 1.35f),
            new Color(0.88f, 0.94f, 0.99f, 1f),
            intensity: 5.0f,
            range: 5.2f);

        // 6e. North-East Garage Bay Industrial Flood + Zivilschutz SUV Warm Headlights
        Light garageBayLight = CreatePointLight(
            "Light_GarageBayFlood",
            lightsRoot.transform,
            new Vector3(2.95f, 2.95f, 6.45f),
            new Color(1.0f, 0.92f, 0.78f, 1f),
            intensity: 14.0f,
            range: 8.5f);

        Light garageVehHeadlight = CreateSpotLight(
            "Light_GarageVehicleHeadlight",
            lightsRoot.transform,
            new Vector3(2.50f, 0.92f, 5.10f),
            Quaternion.Euler(8f, 192f, 0f),
            new Color(1.0f, 0.90f, 0.68f, 1f),
            intensity: 11.0f,
            range: 7.5f,
            spotAngle: 58f,
            castShadows: false);

        // 6f. South-East Shortwave Radio & Trader Station (Subtle Trader Mood Accent + Warm Board Lamp so olive hammertone vs anthracite stay crisp!)
        Light radioAccent = CreatePointLight(
            "Light_RadioTraderAccent",
            lightsRoot.transform,
            new Vector3(3.68f, 1.48f, -3.52f),
            new Color(0.38f, 0.80f, 0.54f, 1f),
            intensity: 1.6f,
            range: 2.5f);

        CreatePointLight(
            "Light_RadioBoardWarm",
            lightsRoot.transform,
            new Vector3(3.85f, 2.15f, -3.72f),
            ZseArtPalette.StreetLampWarm,
            intensity: 6.4f,
            range: 4.8f);

        // 6g. Expanded South-West Crew Lounge & Kitchen Warm Practicals + Undersupply Warning Light
        Light crewWarm = CreatePointLight(
            "Light_CrewQuartersWarm",
            lightsRoot.transform,
            new Vector3(-3.25f, 2.48f, -5.55f),
            new Color(1.0f, 0.87f, 0.68f, 1f),
            intensity: 10.5f,
            range: 8.8f);

        CreatePointLight(
            "Light_KitchenUnderGlow",
            lightsRoot.transform,
            new Vector3(-2.35f, 2.38f, -7.12f),
            new Color(1.0f, 0.88f, 0.70f, 1f),
            intensity: 8.0f,
            range: 6.4f);

        CreatePointLight(
            "Light_LoungePantryFill",
            lightsRoot.transform,
            new Vector3(-5.85f, 2.25f, -6.95f),
            new Color(0.98f, 0.88f, 0.74f, 1f),
            intensity: 6.2f,
            range: 6.0f);

        CreatePointLight(
            "Light_RadioOfficeFill",
            lightsRoot.transform,
            new Vector3(3.45f, 2.35f, -6.65f),
            new Color(0.94f, 0.88f, 0.78f, 1f),
            intensity: 5.5f,
            range: 6.2f);

        Light crewWarn = CreatePointLight(
            "Light_CrewUndersupplyWarn",
            lightsRoot.transform,
            new Vector3(-6.10f, 2.35f, -7.80f),
            ZseArtPalette.MedicalInfectionRed,
            intensity: 5.5f,
            range: 4.8f);
        crewWarn.enabled = false;

        // 6h. North-West Co-op Blast Door & 4 Readiness Lamps Light
        Light airlockAccent = CreatePointLight(
            "Light_BlastDoorAmber",
            lightsRoot.transform,
            new Vector3(-3.35f, 2.55f, 3.65f),
            ZseArtPalette.QuarantineAmber,
            intensity: 5.5f,
            range: 5.6f);

        CreatePointLight(
            "Light_ArmoryAndDossierFill",
            lightsRoot.transform,
            new Vector3(0.05f, 2.12f, 2.35f),
            new Color(0.98f, 0.90f, 0.76f, 1f),
            intensity: 5.2f,
            range: 5.4f);

        // Apply Environment + Character + FP + Vehicle rendering layer mask across all Bunker lights!
        ZseRenderingLayers.ConfigureAllWorldLightsInActiveScene(excludedFlashlight: null);

        // 7. Persistent ZseGameApp prefab instance
        InstantiatePrefabAt(ZseGameAppPrefabPath, "ZseGameApp", null, Vector3.zero, Quaternion.identity, Vector3.one);

        // 8. HubBunkerUI (PanelRenderer + HubBunkerUiController + ALL 28 UI textures wired!)
        var uiGo = new GameObject("HubBunkerUI");
        PanelRenderer panelRenderer = uiGo.AddComponent<PanelRenderer>();
        panelRenderer.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
        panelRenderer.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HubBunkerUxmlPath);
        if (panelRenderer.panelSettings == null) throw new Exception($"Missing PanelSettings at {PanelSettingsPath}");
        if (panelRenderer.visualTreeAsset == null) throw new Exception($"Missing UXML at {HubBunkerUxmlPath}");

        HubBunkerUiController uiController = uiGo.AddComponent<HubBunkerUiController>();
        var uiSo = new SerializedObject(uiController);
        SetObjProp(uiSo, "sectorMapTexture", LoadUiTex("T_SectorMap_Suburb"));
        SetObjProp(uiSo, "zseEmblemTexture", LoadUiTex("T_UI_ZseEmblem"));
        SetObjProp(uiSo, "zseTitleLogoTexture", TryLoadUiTex("T_UI_ZseTitleLogo"));
        SetObjProp(uiSo, "traderMedicPortrait", LoadUiTex("T_UI_Trader_Medic"));
        SetObjProp(uiSo, "traderTechPortrait", LoadUiTex("T_UI_Trader_Tech"));
        SetObjProp(uiSo, "traderQuartermasterPortrait", LoadUiTex("T_UI_Trader_Quartermaster"));
        SetObjProp(uiSo, "iconCrowbarTexture", LoadUiTex("T_UI_Icon_Crowbar"));
        SetObjProp(uiSo, "iconCombatKnifeTexture", TryLoadUiTex("T_UI_Icon_CombatKnife"));
        SetObjProp(uiSo, "iconFireAxeTexture", TryLoadUiTex("T_UI_Icon_FireAxe"));
        SetObjProp(uiSo, "iconPistolTexture", LoadUiTex("T_UI_Icon_Pistol"));
        SetObjProp(uiSo, "iconSmg9mmTexture", TryLoadUiTex("T_UI_Icon_Smg9mm"));
        SetObjProp(uiSo, "iconShotgun12gTexture", TryLoadUiTex("T_UI_Icon_Shotgun12g"));
        SetObjProp(uiSo, "iconCarbine556Texture", TryLoadUiTex("T_UI_Icon_Carbine556"));
        SetObjProp(uiSo, "iconAmmoTexture", LoadUiTex("T_UI_Icon_Ammo"));
        SetObjProp(uiSo, "iconAmmo12gTexture", TryLoadUiTex("T_UI_Icon_Ammo12g"));
        SetObjProp(uiSo, "iconAmmo556Texture", TryLoadUiTex("T_UI_Icon_Ammo556"));
        SetObjProp(uiSo, "iconModSuppressorTexture", TryLoadUiTex("T_UI_Icon_ModSuppressor"));
        SetObjProp(uiSo, "iconModRedDotTexture", TryLoadUiTex("T_UI_Icon_ModRedDot"));
        SetObjProp(uiSo, "iconModExtMagTexture", TryLoadUiTex("T_UI_Icon_ModExtMag"));
        SetObjProp(uiSo, "iconModTacLightTexture", TryLoadUiTex("T_UI_Icon_ModTacLight"));
        SetObjProp(uiSo, "iconAntidoteTexture", LoadUiTex("T_UI_Icon_Antidote"));
        SetObjProp(uiSo, "iconMedkitTexture", LoadUiTex("T_UI_Icon_Medkit"));
        SetObjProp(uiSo, "iconBandageTexture", TryLoadUiTex("T_UI_Icon_Bandage"));
        SetObjProp(uiSo, "iconFoodTexture", TryLoadUiTex("T_UI_Icon_Food"));
        SetObjProp(uiSo, "iconWaterTexture", TryLoadUiTex("T_UI_Icon_Water"));
        SetObjProp(uiSo, "iconScrapTexture", LoadUiTex("T_UI_Icon_Scrap"));
        SetObjProp(uiSo, "iconVehiclePartsTexture", TryLoadUiTex("T_UI_Icon_VehicleParts"));
        SetObjProp(uiSo, "iconMedSuppliesTexture", TryLoadUiTex("T_UI_Icon_MedSupplies"));
        uiSo.ApplyModifiedPropertiesWithoutUndo();

        // 8b. OptionsModalUI (Shared Graphics/Audio options modal on top of Hub UI)
        var optionsGo = new GameObject("OptionsModalUI");
        PanelRenderer optionsPr = optionsGo.AddComponent<PanelRenderer>();
        var optionsPrSo = new SerializedObject(optionsPr);
        optionsPrSo.FindProperty("m_PanelSettings").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
        optionsPrSo.FindProperty("sourceAsset").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Shared/OptionsModal.uxml");
        optionsPrSo.FindProperty("m_SortingOrder").intValue = 40;
        optionsPrSo.ApplyModifiedPropertiesWithoutUndo();
        OptionsModalController optionsModal = optionsGo.AddComponent<OptionsModalController>();

        // 9. HubBunkerLiveStageController (drives all live 3D progression & reactive hardware!)
        var liveStageGo = new GameObject("HubBunkerLiveStageController");
        HubBunkerLiveStageController liveStage = liveStageGo.AddComponent<HubBunkerLiveStageController>();
        var stageSo = new SerializedObject(liveStage);
        SetObjProp(stageSo, "_bunkerRoot", bunkerInst.transform);
        SetObjProp(stageSo, "_crewCharactersRoot", crewRootGo.transform);
        SetObjProp(stageSo, "_garageVehicleInstance", garageSuv);
        SetObjProp(stageSo, "_workbenchSpotLight", workbenchSpot);
        SetObjProp(stageSo, "_medbayAccentLight", medbayRed);
        SetObjProp(stageSo, "_garageBayLight", garageBayLight);
        SetObjProp(stageSo, "_garageVehicleHeadlight", garageVehHeadlight);
        SetObjProp(stageSo, "_mapTableLampLight", mapTableSpot);
        SetObjProp(stageSo, "_radioAccentLight", radioAccent);
        SetObjProp(stageSo, "_crewWarmLight", crewWarm);
        SetObjProp(stageSo, "_crewWarnLight", crewWarn);
        SetObjProp(stageSo, "_airlockAccentLight", airlockAccent);
        SetObjProp(stageSo, "_matLampIdle", mats["Mat_Hub_StatusLampIdle"]);
        SetObjProp(stageSo, "_matLampAmber", mats["Mat_Hub_StatusLampAmber"]);
        SetObjProp(stageSo, "_matLampGreen", mats["Mat_Hub_StatusLampGreen"]);
        SetObjProp(stageSo, "_matLampRed", mats["Mat_Hub_StatusLampRed"]);
        stageSo.ApplyModifiedPropertiesWithoutUndo();

        // 10. HubBunkerSceneController (binds UI <-> ZseGameApp <-> LiveStage + 9+4 serene camera poses!)
        var sceneCtrlGo = new GameObject("HubBunkerSceneController");
        HubBunkerSceneController sceneCtrl = sceneCtrlGo.AddComponent<HubBunkerSceneController>();
        var ctrlSo = new SerializedObject(sceneCtrl);
        SetObjProp(ctrlSo, "_uiController", uiController);
        SetObjProp(ctrlSo, "_optionsModal", optionsModal);
        SetObjProp(ctrlSo, "_liveStage", liveStage);
        SetObjProp(ctrlSo, "_hubCamera", hubCam);
        SetObjProp(ctrlSo, "_survivorRoot", survivorInst.transform);
        SetObjProp(ctrlSo, "_survivorAppearance", survivorAppearance);
        SetObjProp(ctrlSo, "_workbenchKeyLight", workbenchSpot);
        SetObjProp(ctrlSo, "_bunkerRimLight", coolRimBack);
        SetObjProp(ctrlSo, "_medbayRedAccentLight", medbayRed);

        // Calibrated 9 Primary + 4 Sub-Focus Camera Poses for Bunker 04 (11.2m x 10.2m + Garage Bay)
        // 1. MainMenu: Wide cinematic diagonal establishing shot (Menu left 30%, Viktor & Bunker right 70%)
        SetCameraPoseProp(ctrlSo, "_mainMenuPose",         new Vector3(-1.85f, 1.66f, -4.55f), new Vector3(0.45f, 1.24f, 0.95f), 46f);
        // 2. Deploy: Elevated angled framing of the 14° 3D Tactical Map Table squarely in LEFT 64% (right 32% = Dossier!)
        SetCameraPoseProp(ctrlSo, "_deployMapTablePose",   new Vector3(-1.62f, 2.28f, -0.78f), new Vector3(-3.65f, 0.88f, -0.26f), 44f);
        // 3. Loadout: Centered Hero stage on Viktor + Armory Rack behind him
        SetCameraPoseProp(ctrlSo, "_loadoutSurvivorPose",  new Vector3(0.00f, 1.24f, -3.15f), new Vector3(0.00f, 1.04f, 0.25f), 40f);
        // 4. Bunker Overview (Issue #10): Frames Viktor in the center of the main bunker hall instead of empty Garage shutter!
        SetCameraPoseProp(ctrlSo, "_bunkerOverviewPose",   new Vector3(-0.22f, 1.54f, -3.55f), new Vector3(0.00f, 1.12f, 0.25f), 42f);
        // 5. Crew Quarters (Issue #176): Frames all 5 seated crew chairs at the 3.44m oak mess table + Kitchenette (left) & Pantry/Corkboard (right)!
        SetCameraPoseProp(ctrlSo, "_crewQuartersPose",     new Vector3(-2.05f, 1.82f, -1.45f), new Vector3(-3.25f, 0.68f, -5.65f), 46f);
        // 6. Traders Radio Desk: Shortwave Radio & 3 Pinned Portraits framed cleanly in OPEN LEFT 40% (UI on right 58%!)
        SetCameraPoseProp(ctrlSo, "_tradersRadioPose",     new Vector3(2.55f, 1.48f, -2.12f), new Vector3(3.38f, 1.24f, -4.55f), 42f);
        // 7. Crafting Workbench: Over-the-shoulder close-up of lit Gunsmith Mat, live Weapon & Gooseneck Lamp in OPEN RIGHT 55%!
        SetCameraPoseProp(ctrlSo, "_craftingWorkbenchPose",new Vector3(2.55f, 1.50f, 0.35f), new Vector3(4.68f, 1.08f, 0.25f), 40f);
        // 8. Character Portrait (Issue #12): Centers Viktor squarely in the open middle gap between Dossier (left) & Fähigkeiten (right)!
        SetCameraPoseProp(ctrlSo, "_characterPortraitPose",new Vector3(0.00f, 1.34f, -2.62f), new Vector3(0.00f, 1.16f, 0.25f), 36f);
        // 9. Co-op Airlock (BUG-036): Closer hero framing placing Blast Door Portal + ALL 4 Glowing Readiness Lamps cleanly between top & bottom docks with generous clearance for name chips!
        SetCameraPoseProp(ctrlSo, "_coopAirlockPose",      new Vector3(-3.14f, 2.46f, 1.28f), new Vector3(-3.35f, 2.88f, 4.35f), 44f);

        // 4 Dynamic Sub-Focus Poses
        SetCameraPoseProp(ctrlSo, "_loadoutModFocusPose",      new Vector3(0.32f, 1.26f, -1.72f), new Vector3(0.05f, 1.12f, 0.25f), 30f);
        SetCameraPoseProp(ctrlSo, "_bunkerWorkbenchFocusPose", new Vector3(1.98f, 1.66f, -1.30f), new Vector3(4.68f, 1.14f, -0.25f), 42f);
        SetCameraPoseProp(ctrlSo, "_bunkerMedbayFocusPose",    new Vector3(-1.85f, 1.66f, -0.15f), new Vector3(-4.68f, 1.24f, 1.25f), 44f);
        SetCameraPoseProp(ctrlSo, "_bunkerGarageFocusPose",    new Vector3(2.15f, 2.04f, 1.45f), new Vector3(2.95f, 0.38f, 7.05f), 48f);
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
    // SHARED HELPERS
    // =========================================================================

    private static GameObject InstantiateModelProp(
        string assetPath,
        string instanceName,
        Transform parent,
        Vector3 position,
        Quaternion rotation,
        Dictionary<string, Material> mats,
        Material carPaintOverride = null,
        bool isHubV3Prop = false,
        Material steelOverride = null)
    {
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (fbx == null)
        {
            Debug.LogWarning($"[HubBunker20] Optional v3 prop not found at '{assetPath}', skipping.");
            return null;
        }

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, parent);
        inst.name = instanceName;
        inst.transform.position = position;
        inst.transform.rotation = rotation;
        RemapMaterials(inst, mats, carPaintOverride, isHubV3Prop, steelOverride);
        return inst;
    }

    private static void CreateBunkerDustMotes(Transform parent, Material glowMat)
    {
        var go = new GameObject("BunkerAmbientDustMotes");
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(0.0f, 1.85f, 0.15f);

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.prewarm = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(6.0f, 11.0f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.010f, 0.024f);
        main.startColor = new Color(1.0f, 0.90f, 0.72f, 0.24f);
        main.maxParticles = 90;

        var emission = ps.emission;
        emission.rateOverTime = 10f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(8.5f, 2.8f, 8.0f);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.x = new ParticleSystem.MinMaxCurve(-0.025f, 0.025f);
        vel.y = new ParticleSystem.MinMaxCurve(-0.015f, 0.020f);
        vel.z = new ParticleSystem.MinMaxCurve(-0.025f, 0.025f);

        ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
        if (psr != null)
        {
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            Material dustMat = AssetDatabase.LoadAssetAtPath<Material>(MatRoot + "/Mat_ParticleExfilFlare.mat");
            psr.sharedMaterial = dustMat != null ? dustMat : glowMat;
        }
    }

    private static void SetObjProp(SerializedObject so, string propName, UnityEngine.Object value)
    {
        SerializedProperty p = so.FindProperty(propName);
        if (p != null)
        {
            p.objectReferenceValue = value;
        }
    }

    private static void SetCameraPoseProp(SerializedObject so, string propName, Vector3 pos, Vector3 lookTarget, float fov)
    {
        SerializedProperty p = so.FindProperty(propName);
        if (p == null) return;
        p.FindPropertyRelative("Position").vector3Value = pos;
        p.FindPropertyRelative("LookTarget").vector3Value = lookTarget;
        p.FindPropertyRelative("FieldOfView").floatValue = fov;
    }

    private static void RemapMaterials(
        GameObject root,
        Dictionary<string, Material> mats,
        Material carPaintOverride = null,
        bool isHubV3Prop = false,
        Material steelOverride = null)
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
                if (carPaintOverride != null && string.Equals(key, "Slot_CarPaint", StringComparison.OrdinalIgnoreCase))
                {
                    mapped[i] = carPaintOverride;
                }
                else if (isHubV3Prop && TryRemapHubV3PropSlot(key, mats, steelOverride, out Material hubPropMat))
                {
                    mapped[i] = hubPropMat;
                }
                else if (mats.TryGetValue(key, out Material replacement))
                {
                    mapped[i] = replacement;
                }
                else if (key.StartsWith("Mat_Char_", StringComparison.OrdinalIgnoreCase) && current[i] != null)
                {
                    mapped[i] = current[i];
                }
                else if (mats.TryGetValue("Mat_BunkerConcrete", out Material bunkerFallback))
                {
                    mapped[i] = bunkerFallback;
                }
                else
                {
                    mapped[i] = mats["Mat_Hub20_MonolithConcrete"];
                }
            }
            renderer.sharedMaterials = mapped;
        }
    }

    private static bool TryRemapHubV3PropSlot(
        string key,
        Dictionary<string, Material> mats,
        Material steelOverride,
        out Material resolved)
    {
        resolved = null;
        if (string.IsNullOrEmpty(key)) return false;

        // Upgrade recycled exterior plaster/concrete/tiled-steel slots on Hub v3 props to dedicated Pass 3 Hub20 PBR materials
        if (string.Equals(key, "Mat_Furn_SteelGrey", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(key, "Slot_Metal", StringComparison.OrdinalIgnoreCase))
        {
            resolved = steelOverride ?? mats["Mat_Hub20_CabinetGrey"];
            return resolved != null;
        }
        if (string.Equals(key, "Mat_MetalDark", StringComparison.OrdinalIgnoreCase))
        {
            resolved = mats["Mat_Hub20_WorkshopSteel"];
            return resolved != null;
        }
        if (string.Equals(key, "Mat_Plaster", StringComparison.OrdinalIgnoreCase))
        {
            resolved = mats["Mat_Hub20_MedEnamelWhite"];
            return resolved != null;
        }
        if (string.Equals(key, "Mat_Interior_FloorConcrete", StringComparison.OrdinalIgnoreCase))
        {
            resolved = steelOverride ?? mats["Mat_Hub20_BrushedStainless"];
            return resolved != null;
        }
        if (string.Equals(key, "Mat_Concrete", StringComparison.OrdinalIgnoreCase))
        {
            resolved = mats["Mat_Hub20_MonolithConcrete"];
            return resolved != null;
        }
        if (string.Equals(key, "Mat_WoodWeathered", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(key, "Mat_BunkerWorkbench", StringComparison.OrdinalIgnoreCase))
        {
            resolved = mats["Mat_Hub20_CrewWood"];
            return resolved != null;
        }
        return false;
    }

    private static Material BuildDiegeticTextureMat(string matName, Shader shader, Texture2D tex, Color tint, float smoothness, float emissionMultiplier)
    {
        Material mat = LoadOrCreateMaterial(matName, shader);
        mat.SetColor("_BaseColor", tint);
        mat.SetFloat("_Metallic", 0.0f);
        mat.SetFloat("_Smoothness", smoothness);
        if (tex != null)
        {
            mat.SetTexture("_BaseMap", tex);
            mat.SetTextureScale("_BaseMap", Vector2.one);
        }

        if (emissionMultiplier > 0.001f && tex != null)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetTexture("_EmissionMap", tex);
            mat.SetColor("_EmissionColor", Color.white * emissionMultiplier);
        }
        else
        {
            mat.DisableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", Color.black);
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material BuildTexturedLit(string matName, Shader shader, string texPrefix, Color tint, float metallic, float smoothness, float bumpScale, Vector2 tiling)
    {
        return BuildTexturedLitAt(matName, shader, TexRoot, texPrefix, tint, metallic, smoothness, bumpScale, tiling);
    }

    private static Material BuildTexturedLitAt(string matName, Shader shader, string folder, string texPrefix, Color tint, float metallic, float smoothness, float bumpScale, Vector2 tiling)
    {
        Material mat = LoadOrCreateMaterial(matName, shader);
        mat.SetColor("_BaseColor", tint);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_BumpScale", bumpScale);
        mat.SetFloat("_OcclusionStrength", 0.85f);

        Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/{texPrefix}_Albedo.png");
        Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/{texPrefix}_Normal.png");
        Texture2D ms = AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/{texPrefix}_MetallicSmoothness.png");
        Texture2D ao = AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/{texPrefix}_AO.png");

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

    private static Material BuildSmoothSolidLit(string matName, Shader shader, Color baseColor, float metallic, float smoothness)
    {
        Material mat = LoadOrCreateMaterial(matName, shader);
        mat.SetColor("_BaseColor", baseColor);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetTexture("_BaseMap", null);
        mat.SetTexture("_BumpMap", null);
        mat.SetTexture("_MetallicGlossMap", null);
        mat.SetTexture("_OcclusionMap", null);
        mat.DisableKeyword("_NORMALMAP");
        mat.DisableKeyword("_METALLICSPECGLOSSMAP");
        mat.DisableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", Color.black);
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

    private static Texture2D TryLoadUiTex(string nameNoExt)
    {
        return AssetDatabase.LoadAssetAtPath<Texture2D>($"{UiTexRoot}/{nameNoExt}.png");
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

    private static void AttachCharacterLodGroupIfPresent(GameObject charRoot)
    {
        if (charRoot == null) return;
        Renderer[] allRends = charRoot.GetComponentsInChildren<Renderer>(includeInactive: true);
        var lod0 = new List<Renderer>();
        var lod1 = new List<Renderer>();
        var lod2 = new List<Renderer>();
        for (int i = 0; i < allRends.Length; i++)
        {
            Renderer r = allRends[i];
            if (r == null) continue;
            string n = r.gameObject.name;
            if (n.IndexOf("_LOD2", StringComparison.OrdinalIgnoreCase) >= 0) lod2.Add(r);
            else if (n.IndexOf("_LOD1", StringComparison.OrdinalIgnoreCase) >= 0) lod1.Add(r);
            else lod0.Add(r);
        }

        if (lod0.Count > 0 && lod1.Count > 0 && lod2.Count > 0)
        {
            LODGroup group = charRoot.GetComponent<LODGroup>() ?? charRoot.AddComponent<LODGroup>();
            group.SetLODs(new[]
            {
                new LOD(0.32f, lod0.ToArray()),
                new LOD(0.14f, lod1.ToArray()),
                new LOD(0.03f, lod2.ToArray())
            });
            group.RecalculateBounds();
        }
    }

    private static Transform FindDescendantTransform(Transform root, string targetName)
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

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace("\\", "/");
        string name = Path.GetFileName(path);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, name);
    }
}
