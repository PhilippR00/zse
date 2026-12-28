using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

public static class WeaponVisualAssetBuilder
{
    private const string ModelRoot = "Assets/_Project/Art/Models/CharactersAndWeapons";
    private const string MatRoot = "Assets/_Project/Art/Materials";
    private const string WeaponMatRoot = "Assets/_Project/Art/Materials/Weapons";
    private const string CharacterMatRoot = "Assets/_Project/Art/Materials/Characters";
    private const string WeaponTexRoot = "Assets/_Project/Art/Textures/Weapons";
    private const string ArtUiRoot = "Assets/_Project/Art/UI";
    private const string ResourcesUiIconsRoot = "Assets/_Project/Resources/UI/Icons";
    private const string DataVisualsPath = "Assets/_Project/Data/weapon_visuals.json";
    private const string ResourcesWeaponsRoot = "Assets/_Project/Resources/Weapons";
    private const string ResourcesVisualsPath = ResourcesWeaponsRoot + "/weapon_visuals.json";
    private const string ResourcesFpRoot = ResourcesWeaponsRoot + "/FP";
    private const string ResourcesWorldRoot = ResourcesWeaponsRoot + "/World";
    private const string ResourcesModsRoot = ResourcesWeaponsRoot + "/Mods";

    // Pure Weapon-Pipeline v2: all 14 weapons, 12 base mods & 11 weapon-specific magazines use native +Z Forward shared FBXs.

    public static string BuildAll()
    {
        EnsureFolder("Assets/_Project/Resources");
        EnsureFolder(ResourcesWeaponsRoot);
        EnsureFolder(ResourcesFpRoot);
        EnsureFolder(ResourcesWorldRoot);
        EnsureFolder(ResourcesModsRoot);
        EnsureFolder(WeaponMatRoot);

        // 1. Mirror Data/weapon_visuals.json -> Resources/Weapons/weapon_visuals.json (byte-identical)
        WeaponVisualCatalog catalog = SyncAndLoadVisualCatalog();

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        // 2. Configure Weapon v2 baked texture importers (BC7/BC5, Linear MaskMap, 0x plaster)
        ConfigureWeaponTextureImporters();

        // 2b. Mirror weapon & mod UI icons Art/UI/T_UI_Icon_*.png -> Resources/UI/Icons/
        int syncedIcons = SyncWeaponAndModUiIcons();

        // 3. Load shared legacy & v2 weapon materials (NEVER modifies Characters/ materials!)
        Dictionary<string, Material> mats = LoadAndEnsureWeaponMaterials(catalog);
        Dictionary<string, Material> charMats = LoadCharacterMaterialsReadOnly();

        int builtCount = 0;
        var missingFbxs = new List<string>();
        var builtPrefabPaths = new List<string>();

        // 4. Build central Viktor v2 FP Arm-Rig Prefab (Resources/Weapons/FP/FP_Viktor_Arms.prefab)
        string fpArmsFbx = $"{ModelRoot}/FP_Viktor_Arms.fbx";
        if (File.Exists(fpArmsFbx))
        {
            ConfigureFpArmsFbxImporter(fpArmsFbx, charMats);
            string fpArmsPrefab = $"{ResourcesFpRoot}/FP_Viktor_Arms.prefab";
            BuildFpArmsPrefab(fpArmsFbx, fpArmsPrefab, charMats);
            builtPrefabPaths.Add(fpArmsPrefab);
            builtCount++;
        }
        else
        {
            missingFbxs.Add("FP_Viktor_Arms");
        }

        // 5. Build all weapons (FP + World) data-driven from weapon_visuals.json
        for (int i = 0; i < catalog.Weapons.Count; i++)
        {
            WeaponVisualEntry w = catalog.Weapons[i];
            bool isV2 = w.AssetVersion >= 2;

            string fpSourceFbxName = isV2 ? w.SourceFbxName : w.FpPrefabName;
            string worldSourceFbxName = isV2 ? w.SourceFbxName : w.WorldPrefabName;
            string fpFbxPath = $"{ModelRoot}/{fpSourceFbxName}.fbx";
            string worldFbxPath = $"{ModelRoot}/{worldSourceFbxName}.fbx";

            // Configure FBX importer(s)
            if (!File.Exists(fpFbxPath))
            {
                missingFbxs.Add(fpSourceFbxName);
            }
            else
            {
                ConfigureWeaponFbxImporter(fpFbxPath, mats);
                string fpPrefabPath = $"{ResourcesFpRoot}/{w.FpPrefabName}.prefab";
                BuildWeaponOrModPrefab(
                    fpFbxPath,
                    fpPrefabPath,
                    w.FpPrefabName,
                    w.FpChildPos,
                    w.FpChildEuler,
                    w.FpChildScale,
                    forceShadowOff: true,
                    mats: mats);
                builtPrefabPaths.Add(fpPrefabPath);
                builtCount++;
            }

            if (!File.Exists(worldFbxPath))
            {
                if (!string.Equals(worldSourceFbxName, fpSourceFbxName, StringComparison.OrdinalIgnoreCase))
                {
                    missingFbxs.Add(worldSourceFbxName);
                }
            }
            else
            {
                if (!string.Equals(worldFbxPath, fpFbxPath, StringComparison.OrdinalIgnoreCase))
                {
                    ConfigureWeaponFbxImporter(worldFbxPath, mats);
                }

                string worldPrefabPath = $"{ResourcesWorldRoot}/{w.WorldPrefabName}.prefab";
                BuildWeaponOrModPrefab(
                    worldFbxPath,
                    worldPrefabPath,
                    w.WorldPrefabName,
                    Vector3.zero,
                    Vector3.zero,
                    1.0f,
                    forceShadowOff: false,
                    mats: mats);
                builtPrefabPaths.Add(worldPrefabPath);
                builtCount++;
            }
        }

        // 6. Build all modular attachments (+ weapon-specific magazine variants) data-driven from weapon_visuals.json
        for (int i = 0; i < catalog.Attachments.Count; i++)
        {
            AttachmentVisualEntry a = catalog.Attachments[i];
            string fbxName = string.IsNullOrEmpty(a.SourceFbxName) ? a.PrefabName : a.SourceFbxName;
            string fbxPath = $"{ModelRoot}/{fbxName}.fbx";
            if (!File.Exists(fbxPath))
            {
                missingFbxs.Add(fbxName);
            }
            else
            {
                ConfigureWeaponFbxImporter(fbxPath, mats);
                string prefabPath = $"{ResourcesModsRoot}/{a.PrefabName}.prefab";
                BuildWeaponOrModPrefab(
                    fbxPath,
                    prefabPath,
                    a.PrefabName,
                    Vector3.zero,
                    Vector3.zero,
                    1.0f,
                    forceShadowOff: true,
                    mats: mats);
                builtPrefabPaths.Add(prefabPath);
                builtCount++;
            }

            IReadOnlyList<WeaponSpecificAttachmentOverride> overrides = a.WeaponOverrides;
            for (int j = 0; j < overrides.Count; j++)
            {
                WeaponSpecificAttachmentOverride ov = overrides[j];
                string ovFbxName = string.IsNullOrEmpty(ov.SourceFbxName) ? ov.PrefabName : ov.SourceFbxName;
                if (string.IsNullOrEmpty(ovFbxName) || string.IsNullOrEmpty(ov.PrefabName)) continue;

                string ovFbxPath = $"{ModelRoot}/{ovFbxName}.fbx";
                if (!File.Exists(ovFbxPath))
                {
                    missingFbxs.Add(ovFbxName);
                    continue;
                }

                ConfigureWeaponFbxImporter(ovFbxPath, mats);
                string ovPrefabPath = $"{ResourcesModsRoot}/{ov.PrefabName}.prefab";
                BuildWeaponOrModPrefab(
                    ovFbxPath,
                    ovPrefabPath,
                    ov.PrefabName,
                    Vector3.zero,
                    Vector3.zero,
                    1.0f,
                    forceShadowOff: true,
                    mats: mats);
                builtPrefabPaths.Add(ovPrefabPath);
                builtCount++;
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        WeaponVisualCatalog.ClearCache();

        VerifyBuiltPrefabs(builtPrefabPaths);

        if (missingFbxs.Count > 0)
        {
            throw new Exception($"WeaponVisualAssetBuilder: Missing {missingFbxs.Count} FBX asset(s) under {ModelRoot}: {string.Join(", ", missingFbxs)}");
        }

        return $"WeaponVisualAssetBuilder OK: built {builtCount} Resources weapon/mod/arm prefabs, synced {syncedIcons} UI icons (data-driven via weapon_visuals.json), 0x plaster normal, 0x extra lights, ShadowCastingMode.Off on all FP/Mod/Arms renderers.";
    }

    private static WeaponVisualCatalog SyncAndLoadVisualCatalog()
    {
        if (!File.Exists(DataVisualsPath))
        {
            throw new Exception($"WeaponVisualAssetBuilder: Missing source config {DataVisualsPath}");
        }

        byte[] sourceBytes = File.ReadAllBytes(DataVisualsPath);
        bool needsWrite = !File.Exists(ResourcesVisualsPath);
        if (!needsWrite)
        {
            byte[] existingBytes = File.ReadAllBytes(ResourcesVisualsPath);
            if (existingBytes.Length != sourceBytes.Length)
            {
                needsWrite = true;
            }
            else
            {
                for (int i = 0; i < sourceBytes.Length; i++)
                {
                    if (existingBytes[i] != sourceBytes[i])
                    {
                        needsWrite = true;
                        break;
                    }
                }
            }
        }

        if (needsWrite)
        {
            File.WriteAllBytes(ResourcesVisualsPath, sourceBytes);
            AssetDatabase.ImportAsset(ResourcesVisualsPath, ImportAssetOptions.ForceSynchronousImport);
        }

        string json = File.ReadAllText(DataVisualsPath);
        WeaponVisualCatalog catalog = WeaponVisualCatalog.TryFromJson(json);
        if (catalog == null)
        {
            throw new Exception($"WeaponVisualAssetBuilder: Failed to parse {DataVisualsPath}");
        }

        return catalog;
    }

    public static int SyncWeaponAndModUiIcons()
    {
        EnsureFolder("Assets/_Project/Resources");
        EnsureFolder("Assets/_Project/Resources/UI");
        EnsureFolder(ResourcesUiIconsRoot);

        if (!Directory.Exists(ArtUiRoot))
        {
            return 0;
        }

        string[] srcPngs = Directory.GetFiles(ArtUiRoot, "T_UI_Icon_*.png", SearchOption.TopDirectoryOnly);
        int count = 0;
        for (int i = 0; i < srcPngs.Length; i++)
        {
            string srcPath = srcPngs[i].Replace("\\", "/");
            string fileName = Path.GetFileName(srcPath);
            string dstPath = $"{ResourcesUiIconsRoot}/{fileName}";

            byte[] srcBytes = File.ReadAllBytes(srcPath);
            bool needsCopy = !File.Exists(dstPath);
            if (!needsCopy)
            {
                byte[] dstBytes = File.ReadAllBytes(dstPath);
                if (dstBytes.Length != srcBytes.Length)
                {
                    needsCopy = true;
                }
                else
                {
                    for (int b = 0; b < srcBytes.Length; b++)
                    {
                        if (dstBytes[b] != srcBytes[b])
                        {
                            needsCopy = true;
                            break;
                        }
                    }
                }
            }

            if (needsCopy)
            {
                File.WriteAllBytes(dstPath, srcBytes);
                AssetDatabase.ImportAsset(dstPath, ImportAssetOptions.ForceSynchronousImport);
            }

            var ti = AssetImporter.GetAtPath(dstPath) as TextureImporter;
            if (ti != null)
            {
                bool dirty = false;
                if (ti.textureType != TextureImporterType.Default)
                {
                    ti.textureType = TextureImporterType.Default;
                    dirty = true;
                }
                if (!ti.sRGBTexture)
                {
                    ti.sRGBTexture = true;
                    dirty = true;
                }
                if (ti.mipmapEnabled)
                {
                    ti.mipmapEnabled = false;
                    dirty = true;
                }
                if (ti.maxTextureSize != 512)
                {
                    ti.maxTextureSize = 512;
                    dirty = true;
                }
                if (ti.textureCompression != TextureImporterCompression.Compressed)
                {
                    ti.textureCompression = TextureImporterCompression.Compressed;
                    dirty = true;
                }

                if (dirty)
                {
                    ti.SaveAndReimport();
                }
            }

            count++;
        }

        return count;
    }

    private static void ConfigureWeaponTextureImporters()
    {
        if (!Directory.Exists(WeaponTexRoot))
        {
            return;
        }

        string[] pngs = Directory.GetFiles(WeaponTexRoot, "*.png", SearchOption.TopDirectoryOnly);
        for (int i = 0; i < pngs.Length; i++)
        {
            string assetPath = pngs[i].Replace("\\", "/");
            var ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (ti == null) continue;

            string fname = Path.GetFileNameWithoutExtension(assetPath);
            bool isMod = fname.IndexOf("_Mod_", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isDetail = fname.IndexOf("DetailMicroGrain", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isNormal = fname.EndsWith("_Normal", StringComparison.OrdinalIgnoreCase);
            bool isMask = fname.EndsWith("_MaskMap", StringComparison.OrdinalIgnoreCase);

            int targetMaxSize = isDetail ? 256 : (isMod ? 512 : 1024);
            bool dirty = false;

            if (ti.maxTextureSize != targetMaxSize)
            {
                ti.maxTextureSize = targetMaxSize;
                dirty = true;
            }

            if (!ti.mipmapEnabled)
            {
                ti.mipmapEnabled = true;
                dirty = true;
            }

            if (isNormal)
            {
                if (ti.textureType != TextureImporterType.NormalMap)
                {
                    ti.textureType = TextureImporterType.NormalMap;
                    dirty = true;
                }
                if (ti.sRGBTexture)
                {
                    ti.sRGBTexture = false;
                    dirty = true;
                }
                if (ti.textureCompression != TextureImporterCompression.Compressed)
                {
                    ti.textureCompression = TextureImporterCompression.Compressed;
                    dirty = true;
                }
            }
            else if (isMask)
            {
                if (ti.textureType != TextureImporterType.Default)
                {
                    ti.textureType = TextureImporterType.Default;
                    dirty = true;
                }
                if (ti.sRGBTexture)
                {
                    ti.sRGBTexture = false;
                    dirty = true;
                }
                if (ti.alphaSource != TextureImporterAlphaSource.FromInput)
                {
                    ti.alphaSource = TextureImporterAlphaSource.FromInput;
                    dirty = true;
                }
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ)
                {
                    ti.textureCompression = TextureImporterCompression.CompressedHQ;
                    dirty = true;
                }
            }
            else
            {
                if (ti.textureType != TextureImporterType.Default)
                {
                    ti.textureType = TextureImporterType.Default;
                    dirty = true;
                }
                if (!ti.sRGBTexture)
                {
                    ti.sRGBTexture = true;
                    dirty = true;
                }
                if (ti.alphaSource != TextureImporterAlphaSource.None)
                {
                    ti.alphaSource = TextureImporterAlphaSource.None;
                    dirty = true;
                }
                if (ti.textureCompression != TextureImporterCompression.Compressed)
                {
                    ti.textureCompression = TextureImporterCompression.Compressed;
                    dirty = true;
                }
            }

            if (dirty)
            {
                ti.SaveAndReimport();
            }
        }
    }

    private static Dictionary<string, Material> LoadCharacterMaterialsReadOnly()
    {
        var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(CharacterMatRoot)) return dict;

        string[] files = Directory.GetFiles(CharacterMatRoot, "*.mat", SearchOption.TopDirectoryOnly);
        for (int i = 0; i < files.Length; i++)
        {
            string assetPath = files[i].Replace("\\", "/");
            Material m = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (m != null)
            {
                dict[Path.GetFileNameWithoutExtension(assetPath)] = m;
            }
        }

        return dict;
    }

    private static Dictionary<string, Material> LoadAndEnsureWeaponMaterials(WeaponVisualCatalog catalog)
    {
        var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

        // Load top-level legacy materials (NEVER touch Assets/_Project/Art/Materials/Characters!)
        string[] topFiles = Directory.GetFiles(MatRoot, "*.mat", SearchOption.TopDirectoryOnly);
        for (int i = 0; i < topFiles.Length; i++)
        {
            string assetPath = topFiles[i].Replace("\\", "/");
            Material m = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (m != null)
            {
                dict[Path.GetFileNameWithoutExtension(assetPath)] = m;
            }
        }

        // Load existing v2 weapon materials under Materials/Weapons/
        if (Directory.Exists(WeaponMatRoot))
        {
            string[] wpFiles = Directory.GetFiles(WeaponMatRoot, "*.mat", SearchOption.TopDirectoryOnly);
            for (int i = 0; i < wpFiles.Length; i++)
            {
                string assetPath = wpFiles[i].Replace("\\", "/");
                Material m = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
                if (m != null)
                {
                    dict[Path.GetFileNameWithoutExtension(assetPath)] = m;
                }
            }
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            throw new Exception("URP Lit shader not found.");
        }

        Shader weaponPbr = Shader.Find("ZSE/WeaponPBR");
        Shader reflexGlass = Shader.Find("ZSE/ReflexGlass");
        Shader reflexReticle = Shader.Find("ZSE/ReflexReticle");
        if (weaponPbr == null || reflexGlass == null || reflexReticle == null)
        {
            throw new Exception($"WeaponVisualAssetBuilder: Missing v2 shader(s) — WeaponPBR={weaponPbr != null}, ReflexGlass={reflexGlass != null}, ReflexReticle={reflexReticle != null}.");
        }

        // Ensure shared Reflex Optic glass & reticle materials
        EnsureReflexMaterials(dict, reflexGlass, reflexReticle);

        // Ensure baked ZSE/WeaponPBR materials for every v2 weapon & attachment whose textures exist
        Texture2D detailGrain = AssetDatabase.LoadAssetAtPath<Texture2D>($"{WeaponTexRoot}/T_WP_DetailMicroGrain_Normal.png");

        for (int i = 0; i < catalog.Weapons.Count; i++)
        {
            WeaponVisualEntry w = catalog.Weapons[i];
            EnsureBakedWeaponPbrMaterialIfTexturesExist(
                dict, w.SourceFbxName, weaponPbr, detailGrain, w.DefaultWearAmount, w.DefaultDirtAmount);
        }

        for (int i = 0; i < catalog.Attachments.Count; i++)
        {
            AttachmentVisualEntry a = catalog.Attachments[i];
            string fbxName = string.IsNullOrEmpty(a.SourceFbxName) ? a.PrefabName : a.SourceFbxName;
            EnsureBakedWeaponPbrMaterialIfTexturesExist(
                dict, fbxName, weaponPbr, detailGrain, a.DefaultWearAmount, a.DefaultDirtAmount);

            IReadOnlyList<WeaponSpecificAttachmentOverride> overrides = a.WeaponOverrides;
            for (int j = 0; j < overrides.Count; j++)
            {
                WeaponSpecificAttachmentOverride ov = overrides[j];
                string ovFbxName = string.IsNullOrEmpty(ov.SourceFbxName) ? ov.PrefabName : ov.SourceFbxName;
                EnsureBakedWeaponPbrMaterialIfTexturesExist(
                    dict, ovFbxName, weaponPbr, detailGrain, ov.DefaultWearAmount, ov.DefaultDirtAmount);
            }
        }

        // Keep legacy v1 solid materials available for non-migrated v1 weapons during Phase 0/1
        EnsureSolidMatIfMissing(dict, "Mat_WeaponSteel", urpLit, new Color(0.28f, 0.30f, 0.33f, 1f), metallic: 0.85f, smoothness: 0.56f);
        EnsureSolidMatIfMissing(dict, "Mat_WeaponGrip", urpLit, new Color(0.14f, 0.14f, 0.15f, 1f), metallic: 0.05f, smoothness: 0.28f);
        EnsureSolidMatIfMissing(dict, "Mat_WeaponAccentRed", urpLit, new Color(0.56f, 0.14f, 0.12f, 1f), metallic: 0.35f, smoothness: 0.44f);
        EnsureSolidMatIfMissing(dict, "Mat_MetalDark", urpLit, new Color(0.18f, 0.20f, 0.22f, 1f), metallic: 0.78f, smoothness: 0.48f);
        EnsureSolidMatIfMissing(dict, "Mat_RubberDark", urpLit, new Color(0.11f, 0.11f, 0.12f, 1f), metallic: 0.02f, smoothness: 0.22f);
        EnsureSolidMatIfMissing(dict, "Mat_WeaponWood", urpLit, new Color(0.36f, 0.22f, 0.13f, 1f), metallic: 0.02f, smoothness: 0.34f);
        EnsureSolidMatIfMissing(dict, "Mat_WeaponPolymer", urpLit, new Color(0.16f, 0.17f, 0.19f, 1f), metallic: 0.06f, smoothness: 0.36f);
        EnsureSolidMatIfMissing(dict, "Mat_WeaponBlade", urpLit, new Color(0.68f, 0.71f, 0.74f, 1f), metallic: 0.88f, smoothness: 0.68f);
        EnsureSolidMatIfMissing(dict, "Mat_WeaponBrass", urpLit, new Color(0.72f, 0.54f, 0.22f, 1f), metallic: 0.78f, smoothness: 0.58f);
        EnsureSolidMatIfMissing(dict, "Mat_OpticGlass", urpLit, new Color(0.14f, 0.30f, 0.36f, 1f), metallic: 0.25f, smoothness: 0.92f);
        EnsureEmissiveMatIfMissing(dict, "Mat_OpticRedDot", urpLit, ZseArtPalette.MedicalInfectionRed, ZseArtPalette.MedicalInfectionRed * 2.8f);
        EnsureEmissiveMatIfMissing(dict, "Mat_TritiumSight", urpLit, ZseArtPalette.TritiumGreen, ZseArtPalette.TritiumGreen * 2.2f);
        EnsureEmissiveMatIfMissing(dict, "Mat_LampEmissive", urpLit, ZseArtPalette.FlashlightBeamWarm, ZseArtPalette.FlashlightBeamWarm * 2.4f);
        EnsureSolidMatIfMissing(dict, "Mat_Trim_WarmWood", urpLit, new Color(0.44f, 0.27f, 0.14f, 1f), metallic: 0.0f, smoothness: 0.36f);
        EnsureEmissiveMatIfMissing(dict, "Mat_EmissiveRedCross", urpLit, ZseArtPalette.MedicalInfectionRed, ZseArtPalette.MedicalInfectionRed * 3.2f);

        // Strip any legacy T_Plaster_Normal ONLY from weapon/arm/grip materials (NEVER touch building/environment plaster!)
        string[] weaponMatNames =
        {
            "Mat_WeaponSteel", "Mat_MetalDark", "Mat_WeaponGrip", "Mat_WeaponAccentRed",
            "Mat_Trim_WarmWood", "Mat_RubberDark", "Mat_SurvivorJacket", "Mat_WindowDark",
            "Mat_TritiumSight", "Mat_EmissiveRedCross", "Mat_LampEmissive",
            "Mat_WeaponWood", "Mat_WeaponPolymer", "Mat_WeaponBlade", "Mat_WeaponBrass",
            "Mat_OpticGlass", "Mat_OpticRedDot"
        };
        for (int i = 0; i < weaponMatNames.Length; i++)
        {
            if (dict.TryGetValue(weaponMatNames[i], out Material wMat) && wMat != null)
            {
                StripPlasterNormalMap(wMat);
            }
        }
        foreach (KeyValuePair<string, Material> kvp in dict)
        {
            if (kvp.Key.StartsWith("Mat_WP_", StringComparison.OrdinalIgnoreCase))
            {
                StripPlasterNormalMap(kvp.Value);
            }
        }

        AssetDatabase.SaveAssets();
        return dict;
    }

    private static void EnsureReflexMaterials(Dictionary<string, Material> dict, Shader reflexGlass, Shader reflexReticle)
    {
        string glassPath = $"{WeaponMatRoot}/Mat_WP_ReflexGlass.mat";
        Material glassMat = AssetDatabase.LoadAssetAtPath<Material>(glassPath);
        if (glassMat == null)
        {
            glassMat = new Material(reflexGlass);
            AssetDatabase.CreateAsset(glassMat, glassPath);
        }
        else if (glassMat.shader != reflexGlass)
        {
            glassMat.shader = reflexGlass;
        }
        glassMat.SetColor("_TintColor", new Color(0.28f, 0.62f, 0.68f, 0.10f));
        glassMat.SetColor("_FresnelColor", new Color(0.48f, 0.80f, 0.88f, 1.0f));
        glassMat.SetFloat("_FresnelPower", 4.0f);
        glassMat.SetFloat("_FresnelStrength", 0.22f);
        EditorUtility.SetDirty(glassMat);
        dict["Mat_WP_ReflexGlass"] = glassMat;

        string reticlePath = $"{WeaponMatRoot}/Mat_WP_ReflexReticle.mat";
        Material reticleMat = AssetDatabase.LoadAssetAtPath<Material>(reticlePath);
        if (reticleMat == null)
        {
            reticleMat = new Material(reflexReticle);
            AssetDatabase.CreateAsset(reticleMat, reticlePath);
        }
        else if (reticleMat.shader != reflexReticle)
        {
            reticleMat.shader = reflexReticle;
        }
        Color hdrRed = new Color(2.40f, 0.08f, 0.06f, 1.0f);
        reticleMat.SetColor("_ReticleColor", hdrRed);
        reticleMat.SetFloat("_DotRadius", 0.018f);
        reticleMat.SetFloat("_RingRadius", 0.26f);
        reticleMat.SetFloat("_RingThickness", 0.012f);
        reticleMat.SetFloat("_RingIntensity", 0.0f);
        reticleMat.SetFloat("_ParallaxStrength", 0.06f);
        reticleMat.SetFloat("_ReticleStyle", 0.0f);
        EditorUtility.SetDirty(reticleMat);
        dict["Mat_WP_ReflexReticle"] = reticleMat;

        string scope3xPath = $"{WeaponMatRoot}/Mat_WP_Scope3xReticle.mat";
        Material scope3xMat = AssetDatabase.LoadAssetAtPath<Material>(scope3xPath);
        if (scope3xMat == null)
        {
            scope3xMat = new Material(reflexReticle);
            AssetDatabase.CreateAsset(scope3xMat, scope3xPath);
        }
        else if (scope3xMat.shader != reflexReticle)
        {
            scope3xMat.shader = reflexReticle;
        }
        Color hdrScope3xRed = new Color(2.10f, 0.07f, 0.06f, 1.0f);
        scope3xMat.SetColor("_ReticleColor", hdrScope3xRed);
        scope3xMat.SetFloat("_DotRadius", 0.009f);
        scope3xMat.SetFloat("_RingRadius", 0.26f);
        scope3xMat.SetFloat("_RingThickness", 0.012f);
        scope3xMat.SetFloat("_RingIntensity", 0.0f);
        scope3xMat.SetFloat("_ParallaxStrength", 0.02f);
        scope3xMat.SetFloat("_ReticleStyle", 1.0f);
        EditorUtility.SetDirty(scope3xMat);
        dict["Mat_WP_Scope3xReticle"] = scope3xMat;

        string scope6xPath = $"{WeaponMatRoot}/Mat_WP_Scope6xReticle.mat";
        Material scope6xMat = AssetDatabase.LoadAssetAtPath<Material>(scope6xPath);
        if (scope6xMat == null)
        {
            scope6xMat = new Material(reflexReticle);
            AssetDatabase.CreateAsset(scope6xMat, scope6xPath);
        }
        else if (scope6xMat.shader != reflexReticle)
        {
            scope6xMat.shader = reflexReticle;
        }
        Color hdrSniperRed = new Color(2.00f, 0.06f, 0.05f, 1.0f);
        scope6xMat.SetColor("_ReticleColor", hdrSniperRed);
        scope6xMat.SetFloat("_DotRadius", 0.007f);
        scope6xMat.SetFloat("_RingRadius", 0.26f);
        scope6xMat.SetFloat("_RingThickness", 0.012f);
        scope6xMat.SetFloat("_RingIntensity", 0.0f);
        scope6xMat.SetFloat("_ParallaxStrength", 0.015f);
        scope6xMat.SetFloat("_ReticleStyle", 2.0f);
        EditorUtility.SetDirty(scope6xMat);
        dict["Mat_WP_Scope6xReticle"] = scope6xMat;
    }

    private static void EnsureBakedWeaponPbrMaterialIfTexturesExist(
        Dictionary<string, Material> dict,
        string fbxName,
        Shader weaponPbr,
        Texture2D detailGrain,
        float defaultWear,
        float defaultDirt)
    {
        if (string.IsNullOrEmpty(fbxName)) return;

        string albPath = $"{WeaponTexRoot}/T_{fbxName}_Albedo.png";
        string nrmPath = $"{WeaponTexRoot}/T_{fbxName}_Normal.png";
        string mskPath = $"{WeaponTexRoot}/T_{fbxName}_MaskMap.png";
        Texture2D alb = AssetDatabase.LoadAssetAtPath<Texture2D>(albPath);
        if (alb == null) return;

        Texture2D nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(nrmPath);
        Texture2D msk = AssetDatabase.LoadAssetAtPath<Texture2D>(mskPath);

        string matName = $"Mat_{fbxName}";
        string matPath = $"{WeaponMatRoot}/{matName}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(weaponPbr);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (mat.shader != weaponPbr)
        {
            mat.shader = weaponPbr;
        }

        mat.SetTexture("_BaseMap", alb);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetTexture("_BumpMap", nrm);
        mat.SetFloat("_BumpScale", 0.90f);
        mat.SetTexture("_MaskMap", msk);
        mat.SetFloat("_MetallicScale", 1.0f);
        mat.SetFloat("_SmoothnessScale", 1.0f);
        mat.SetFloat("_OcclusionStrength", 0.85f);
        mat.SetFloat("_WearAmount", defaultWear);
        mat.SetFloat("_DirtAmount", defaultDirt);
        mat.SetColor("_WearEdgeColor", new Color(0.62f, 0.64f, 0.67f, 1f));
        mat.SetColor("_DirtColor", new Color(0.24f, 0.21f, 0.17f, 1f));
        if (detailGrain != null)
        {
            mat.SetTexture("_DetailBumpMap", detailGrain);
            mat.SetFloat("_DetailTiling", 12.0f);
            mat.SetFloat("_DetailBumpScale", 0.16f);
        }
        else
        {
            mat.SetFloat("_DetailBumpScale", 0.0f);
        }
        EditorUtility.SetDirty(mat);
        dict[matName] = mat;
    }

    private static void StripPlasterNormalMap(Material mat)
    {
        if (mat == null || !mat.HasProperty("_BumpMap")) return;
        Texture bump = mat.GetTexture("_BumpMap");
        if (bump != null && bump.name.IndexOf("Plaster", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            mat.SetTexture("_BumpMap", null);
            mat.DisableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(mat);
        }
    }

    private static void ConfigureFpArmsFbxImporter(string fbxPath, Dictionary<string, Material> charMats)
    {
        var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer == null) throw new Exception($"ModelImporter not found for {fbxPath}");

        importer.animationType = ModelImporterAnimationType.Generic;
        importer.importAnimation = false;
        importer.addCollider = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        importer.materialLocation = ModelImporterMaterialLocation.InPrefab;

        foreach (string slot in new[] { "Mat_Char_Survivor_Jacket", "Mat_Char_Survivor_Rig", "Mat_Char_V3_Viktor_Outfit" })
        {
            if (charMats.TryGetValue(slot, out Material mat) && mat != null)
            {
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), slot), mat);
            }
        }

        importer.SaveAndReimport();
    }

    private static void BuildFpArmsPrefab(string fbxPath, string prefabPath, Dictionary<string, Material> charMats)
    {
        GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (fbxAsset == null) throw new Exception($"Failed to load FBX at {fbxPath}");

        var root = new GameObject("FP_Viktor_Arms");
        try
        {
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset, root.transform);
            inst.name = "FP_Viktor_Arms_Rig";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;

            StripCollidersAndLights(root);

            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.renderingLayerMask = ZseRenderingLayers.FirstPersonViewmodelMask;
                if (r is SkinnedMeshRenderer smr)
                {
                    smr.updateWhenOffscreen = true;
                }

                Material[] shared = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    Material cur = shared[i];
                    if (cur == null) continue;
                    string key = cur.name.Split('.')[0].Trim();
                    if (charMats.TryGetValue(key, out Material replacement) && cur != replacement)
                    {
                        shared[i] = replacement;
                        changed = true;
                    }
                }

                if (changed)
                {
                    r.sharedMaterials = shared;
                }
            }

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static void ConfigureWeaponFbxImporter(string fbxPath, Dictionary<string, Material> mats)
    {
        var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer == null)
        {
            throw new Exception($"ModelImporter not found for {fbxPath}");
        }

        importer.animationType = ModelImporterAnimationType.None;
        importer.importAnimation = false;
        importer.addCollider = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        importer.materialLocation = ModelImporterMaterialLocation.InPrefab;

        foreach (KeyValuePair<string, Material> kvp in mats)
        {
            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kvp.Key);
            importer.AddRemap(id, kvp.Value);
        }

        importer.SaveAndReimport();
    }

    private static void BuildWeaponOrModPrefab(
        string fbxPath,
        string prefabPath,
        string prefabName,
        Vector3 childLocalPos,
        Vector3 childLocalEuler,
        float childScale,
        bool forceShadowOff,
        Dictionary<string, Material> mats)
    {
        GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (fbxAsset == null)
        {
            throw new Exception($"Failed to load FBX at {fbxPath}");
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        var root = new GameObject(prefabName);
        try
        {
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset, root.transform);
            inst.name = prefabName + "_Model";
            inst.transform.localPosition = childLocalPos;
            inst.transform.localRotation = Quaternion.Euler(childLocalEuler);
            inst.transform.localScale = Vector3.one * childScale;

            StripCollidersAndLights(root);

            // Remap materials cleanly & enforce ShadowCastingMode.Off on FP/Mod renderers
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (forceShadowOff)
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                }

                Material[] shared = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    Material cur = shared[i];
                    if (cur == null) continue;
                    string key = cur.name.Split('.')[0].Trim();
                    if (mats.TryGetValue(key, out Material replacement))
                    {
                        if (cur != replacement)
                        {
                            shared[i] = replacement;
                            changed = true;
                        }
                    }
                    else
                    {
                        Color fallbackColor = cur.HasProperty("_BaseColor")
                            ? cur.GetColor("_BaseColor")
                            : (cur.HasProperty("_Color") ? cur.color : ZseArtPalette.AsphaltSlate);
                        Material created = EnsureSolidMatIfMissing(mats, key, urpLit, fallbackColor, metallic: 0.45f, smoothness: 0.45f);
                        shared[i] = created;
                        changed = true;
                    }
                }

                if (changed)
                {
                    r.sharedMaterials = shared;
                }
            }

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static void StripCollidersAndLights(GameObject root)
    {
        foreach (Collider col in root.GetComponentsInChildren<Collider>(true))
        {
            UnityEngine.Object.DestroyImmediate(col);
        }

        foreach (Light l in root.GetComponentsInChildren<Light>(true))
        {
            UnityEngine.Object.DestroyImmediate(l);
        }
    }

    private static void VerifyBuiltPrefabs(List<string> prefabPaths)
    {
        for (int p = 0; p < prefabPaths.Count; p++)
        {
            string path = prefabPaths[p];
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                throw new Exception($"WeaponVisualAssetBuilder: Missing built prefab {path}");
            }

            if (prefab.GetComponentsInChildren<Light>(true).Length > 0)
            {
                throw new Exception($"WeaponVisualAssetBuilder: Prefab {path} must not contain any Light component.");
            }

            if (prefab.GetComponentsInChildren<Collider>(true).Length > 0)
            {
                throw new Exception($"WeaponVisualAssetBuilder: Prefab {path} must not contain any Collider component.");
            }

            bool mustShadowOff = path.StartsWith(ResourcesFpRoot, StringComparison.OrdinalIgnoreCase) ||
                                 path.StartsWith(ResourcesModsRoot, StringComparison.OrdinalIgnoreCase);

            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                if (mustShadowOff && r.shadowCastingMode != ShadowCastingMode.Off)
                {
                    throw new Exception($"WeaponVisualAssetBuilder: Renderer '{r.name}' in {path} must have ShadowCastingMode.Off.");
                }

                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    if (m.shader == null || m.shader.name.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        throw new Exception($"WeaponVisualAssetBuilder: Invalid shader on {path} material {m.name}");
                    }

                    Texture bump = m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null;
                    if (bump != null && bump.name.IndexOf("Plaster", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        throw new Exception($"WeaponVisualAssetBuilder: Plaster normal '{bump.name}' detected on {path} material '{m.name}'!");
                    }
                }
            }
        }
    }

    private static Material EnsureSolidMatIfMissing(
        Dictionary<string, Material> dict,
        string matName,
        Shader urpLit,
        Color color,
        float metallic,
        float smoothness)
    {
        if (dict.TryGetValue(matName, out Material existing) && existing != null)
        {
            return existing;
        }

        string path = $"{MatRoot}/{matName}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(urpLit);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(mat, path);
        }

        dict[matName] = mat;
        return mat;
    }

    private static Material EnsureEmissiveMatIfMissing(
        Dictionary<string, Material> dict,
        string matName,
        Shader urpLit,
        Color baseColor,
        Color emissionHdr)
    {
        if (dict.TryGetValue(matName, out Material existing) && existing != null)
        {
            return existing;
        }

        string path = $"{MatRoot}/{matName}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(urpLit);
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Metallic", 0.0f);
            mat.SetFloat("_Smoothness", 0.5f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emissionHdr);
            AssetDatabase.CreateAsset(mat, path);
        }

        dict[matName] = mat;
        return mat;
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
