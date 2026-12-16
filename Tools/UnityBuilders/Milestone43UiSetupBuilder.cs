using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ZSE.Game.Runtime;

public static class Milestone43UiSetupBuilder
{
    private const string ArtUiRoot = "Assets/_Project/Art/UI";
    private const string ResourcesUiIconsRoot = "Assets/_Project/Resources/UI/Icons";
    private const string HubBunkerScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";
    private const string ZseGameAppPrefabPath = "Assets/_Project/Prefabs/Core/ZseGameApp.prefab";

    private static string[] AllIconAssetNames()
    {
        return new[]
        {
            "T_UI_Icon_Ammo",
            "T_UI_Icon_Ammo12g",
            "T_UI_Icon_Ammo556",
            "T_UI_Icon_Antidote",
            "T_UI_Icon_Bandage",
            "T_UI_Icon_Carbine556",
            "T_UI_Icon_CombatKnife",
            "T_UI_Icon_Crowbar",
            "T_UI_Icon_FireAxe",
            "T_UI_Icon_Food",
            "T_UI_Icon_Medkit",
            "T_UI_Icon_MedSupplies",
            "T_UI_Icon_ModExtMag",
            "T_UI_Icon_ModRedDot",
            "T_UI_Icon_ModSuppressor",
            "T_UI_Icon_ModTacLight",
            "T_UI_Icon_Pistol",
            "T_UI_Icon_Scrap",
            "T_UI_Icon_Shotgun12g",
            "T_UI_Icon_Smg9mm",
            "T_UI_Icon_VehicleParts",
            "T_UI_Icon_Water",
        };
    }

    [MenuItem("ZSE/M4.3/Build UI Icons And Setup")]
    public static string BuildIconsAndUiSetup()
    {
        EnsureFolder("Assets/_Project/Resources");
        EnsureFolder("Assets/_Project/Resources/UI");
        EnsureFolder(ResourcesUiIconsRoot);

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        string[] iconNames = AllIconAssetNames();
        int configuredCount = 0;

        for (int i = 0; i < iconNames.Length; i++)
        {
            string iconName = iconNames[i];
            string artPath = $"{ArtUiRoot}/{iconName}.png";
            string resPath = $"{ResourcesUiIconsRoot}/{iconName}.png";

            if (File.Exists(artPath))
            {
                ConfigureIconImporter(artPath);
                configuredCount++;

                if (!File.Exists(resPath) || new FileInfo(artPath).Length != new FileInfo(resPath).Length)
                {
                    File.Copy(artPath, resPath, overwrite: true);
                }
            }

            if (File.Exists(resPath))
            {
                AssetDatabase.ImportAsset(resPath, ImportAssetOptions.ForceSynchronousImport);
                ConfigureIconImporter(resPath);
            }
        }

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        WireZseGameAppPrefab();
        WireHubBunkerScene();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        return $"Milestone43UiSetupBuilder OK: Configured {configuredCount} UI icon importers (512 max, Compressed, sRGB, Clamp, Bilinear, no mipmaps), synced Resources/UI/Icons, and wired Hub_Bunker + ZseGameApp.";
    }

    private static void ConfigureIconImporter(string assetPath)
    {
        var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null)
        {
            return;
        }

        bool dirty = false;

        if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
        if (!importer.sRGBTexture) { importer.sRGBTexture = true; dirty = true; }
        if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
        if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
        if (importer.filterMode != FilterMode.Bilinear) { importer.filterMode = FilterMode.Bilinear; dirty = true; }
        if (importer.npotScale != TextureImporterNPOTScale.None) { importer.npotScale = TextureImporterNPOTScale.None; dirty = true; }
        if (importer.textureCompression != TextureImporterCompression.Compressed) { importer.textureCompression = TextureImporterCompression.Compressed; dirty = true; }
        if (importer.maxTextureSize != 512) { importer.maxTextureSize = 512; dirty = true; }

        TextureImporterPlatformSettings defaultPlatform = importer.GetDefaultPlatformTextureSettings();
        if (defaultPlatform.maxTextureSize != 512 || defaultPlatform.textureCompression != TextureImporterCompression.Compressed)
        {
            defaultPlatform.maxTextureSize = 512;
            defaultPlatform.textureCompression = TextureImporterCompression.Compressed;
            importer.SetPlatformTextureSettings(defaultPlatform);
            dirty = true;
        }

        if (dirty)
        {
            importer.SaveAndReimport();
        }
    }

    private static void WireZseGameAppPrefab()
    {
        if (!File.Exists(ZseGameAppPrefabPath))
        {
            return;
        }

        GameObject root = PrefabUtility.LoadPrefabContents(ZseGameAppPrefabPath);
        try
        {
            ZseGameApp app = root.GetComponent<ZseGameApp>();
            if (app != null)
            {
                WireZseGameAppSerializedFields(app);
            }

            PrefabUtility.SaveAsPrefabAsset(root, ZseGameAppPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void WireHubBunkerScene()
    {
        if (!File.Exists(HubBunkerScenePath))
        {
            return;
        }

        Scene scene = EditorSceneManager.OpenScene(HubBunkerScenePath, OpenSceneMode.Single);
        bool modified = false;

        GameObject[] roots = scene.GetRootGameObjects();
        for (int r = 0; r < roots.Length; r++)
        {
            HubBunkerUiController[] uiCtrls = roots[r].GetComponentsInChildren<HubBunkerUiController>(true);
            for (int i = 0; i < uiCtrls.Length; i++)
            {
                WireHubUiIcons(uiCtrls[i]);
                modified = true;
            }

            ZseGameApp[] apps = roots[r].GetComponentsInChildren<ZseGameApp>(true);
            for (int i = 0; i < apps.Length; i++)
            {
                WireZseGameAppSerializedFields(apps[i]);
                modified = true;
            }
        }

        if (modified)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, HubBunkerScenePath);
        }
    }

    private static void WireZseGameAppSerializedFields(ZseGameApp app)
    {
        var so = new SerializedObject(app);
        SetTextAsset(so, "_itemsAndLoadoutsJson", "Assets/_Project/Data/items_and_loadouts.json");
        SetTextAsset(so, "_infectionConfigJson", "Assets/_Project/Data/infection.json");
        SetTextAsset(so, "_sectorCatalogJson", "Assets/_Project/Data/sectors.json");
        SetTextAsset(so, "_tradersConfigJson", "Assets/_Project/Data/traders.json");
        SetTextAsset(so, "_bunkerAndCraftingConfigJson", "Assets/_Project/Data/bunker_and_crafting.json");
        SetTextAsset(so, "_crewAndSkillsConfigJson", "Assets/_Project/Data/crew_and_skills.json");
        SetTextAsset(so, "_weaponsConfigJson", "Assets/_Project/Data/weapons.json");
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void WireHubUiIcons(HubBunkerUiController uiController)
    {
        var so = new SerializedObject(uiController);
        SetTex(so, "iconCrowbarTexture", "T_UI_Icon_Crowbar");
        SetTex(so, "iconCombatKnifeTexture", "T_UI_Icon_CombatKnife");
        SetTex(so, "iconFireAxeTexture", "T_UI_Icon_FireAxe");
        SetTex(so, "iconPistolTexture", "T_UI_Icon_Pistol");
        SetTex(so, "iconSmg9mmTexture", "T_UI_Icon_Smg9mm");
        SetTex(so, "iconShotgun12gTexture", "T_UI_Icon_Shotgun12g");
        SetTex(so, "iconCarbine556Texture", "T_UI_Icon_Carbine556");
        SetTex(so, "iconAmmoTexture", "T_UI_Icon_Ammo");
        SetTex(so, "iconAmmo12gTexture", "T_UI_Icon_Ammo12g");
        SetTex(so, "iconAmmo556Texture", "T_UI_Icon_Ammo556");
        SetTex(so, "iconModSuppressorTexture", "T_UI_Icon_ModSuppressor");
        SetTex(so, "iconModRedDotTexture", "T_UI_Icon_ModRedDot");
        SetTex(so, "iconModExtMagTexture", "T_UI_Icon_ModExtMag");
        SetTex(so, "iconModTacLightTexture", "T_UI_Icon_ModTacLight");
        SetTex(so, "iconAntidoteTexture", "T_UI_Icon_Antidote");
        SetTex(so, "iconMedkitTexture", "T_UI_Icon_Medkit");
        SetTex(so, "iconBandageTexture", "T_UI_Icon_Bandage");
        SetTex(so, "iconFoodTexture", "T_UI_Icon_Food");
        SetTex(so, "iconWaterTexture", "T_UI_Icon_Water");
        SetTex(so, "iconScrapTexture", "T_UI_Icon_Scrap");
        SetTex(so, "iconVehiclePartsTexture", "T_UI_Icon_VehicleParts");
        SetTex(so, "iconMedSuppliesTexture", "T_UI_Icon_MedSupplies");
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetTextAsset(SerializedObject so, string propName, string path)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop == null || !File.Exists(path))
        {
            return;
        }

        prop.objectReferenceValue = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
    }

    private static void SetTex(SerializedObject so, string propName, string iconName)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop == null)
        {
            return;
        }

        string path = $"{ArtUiRoot}/{iconName}.png";
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (tex != null)
        {
            prop.objectReferenceValue = tex;
        }
    }

    private static void EnsureFolder(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath))
        {
            return;
        }

        string parent = Path.GetDirectoryName(folderPath)?.Replace('\\', '/');
        string name = Path.GetFileName(folderPath);
        if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(name))
        {
            AssetDatabase.CreateFolder(parent, name);
        }
    }
}
