using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using ZSE.Game.Runtime;

public static class ItemVisualAssetBuilder
{
    private const string ModelRoot = "Assets/_Project/Art/Models/Items";
    private const string ItemTexRoot = "Assets/_Project/Art/Textures/Items";
    private const string ItemMatRoot = "Assets/_Project/Art/Materials/Items";
    private const string DataVisualsPath = "Assets/_Project/Data/item_visuals.json";
    private const string ResourcesItemsRoot = "Assets/_Project/Resources/Items";
    private const string ResourcesVisualsPath = ResourcesItemsRoot + "/item_visuals.json";
    private const string ResourcesWorldRoot = ResourcesItemsRoot + "/World";

    public static string BuildAll()
    {
        EnsureFolder("Assets/_Project/Resources");
        EnsureFolder(ResourcesItemsRoot);
        EnsureFolder(ResourcesWorldRoot);
        EnsureFolder("Assets/_Project/Art/Materials");
        EnsureFolder(ItemMatRoot);

        // 1. Mirror Data/item_visuals.json -> Resources/Items/item_visuals.json (byte-identical)
        ItemVisualCatalog catalog = SyncAndLoadVisualCatalog();

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        // 2. Configure 512px item texture importers (BaseMap sRGB/BC7, NormalMap, linear MaskMap)
        ConfigureItemTextureImporters();

        // 3. Create/update URP Lit materials under Art/Materials/Items/
        Dictionary<string, Material> mats = EnsureItemMaterials(catalog, out List<string> missingTextures);

        int builtCount = 0;
        var missingFbxs = new List<string>();
        var builtPrefabPaths = new List<string>();

        // 4. Build all 12 world pickup prefabs data-driven from item_visuals.json
        for (int i = 0; i < catalog.Items.Count; i++)
        {
            ItemVisualEntry entry = catalog.Items[i];
            string fbxPath = $"{ModelRoot}/{entry.FbxName}.fbx";
            if (!File.Exists(fbxPath))
            {
                missingFbxs.Add(entry.FbxName);
                continue;
            }

            ConfigureItemFbxImporter(fbxPath, mats);
            Material primaryMat = mats.TryGetValue(entry.MaterialName, out Material foundMat) ? foundMat : null;
            string prefabPath = $"{ResourcesWorldRoot}/{entry.PrefabName}.prefab";
            BuildItemPrefab(fbxPath, prefabPath, entry.PrefabName, entry.WorldScale, mats, primaryMat);
            builtPrefabPaths.Add(prefabPath);
            builtCount++;
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        ItemVisualCatalog.ClearCache();

        if (missingFbxs.Count > 0 || missingTextures.Count > 0)
        {
            throw new Exception(
                $"ItemVisualAssetBuilder: Missing {missingFbxs.Count} FBX(s) [{string.Join(", ", missingFbxs)}] and {missingTextures.Count} texture(s) [{string.Join(", ", missingTextures)}].");
        }

        VerifyBuiltPrefabs(builtPrefabPaths, catalog.Items.Count);

        return $"ItemVisualAssetBuilder OK: built {builtCount} Resources item world prefabs (data-driven via item_visuals.json), URP Lit PBR bound, ShadowCastingMode.On, 0x colliders, 0x lights.";
    }

    private static ItemVisualCatalog SyncAndLoadVisualCatalog()
    {
        if (!File.Exists(DataVisualsPath))
        {
            throw new Exception($"ItemVisualAssetBuilder: Missing source config {DataVisualsPath}");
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
        ItemVisualCatalog catalog = ItemVisualCatalog.TryFromJson(json);
        if (catalog == null)
        {
            throw new Exception($"ItemVisualAssetBuilder: Failed to parse {DataVisualsPath}");
        }

        return catalog;
    }

    private static void ConfigureItemTextureImporters()
    {
        if (!Directory.Exists(ItemTexRoot))
        {
            return;
        }

        string[] pngs = Directory.GetFiles(ItemTexRoot, "*.png", SearchOption.TopDirectoryOnly);
        for (int i = 0; i < pngs.Length; i++)
        {
            string assetPath = pngs[i].Replace("\\", "/");
            var ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (ti == null) continue;

            string fname = Path.GetFileNameWithoutExtension(assetPath);
            bool isNormal = fname.EndsWith("_Normal", StringComparison.OrdinalIgnoreCase);
            bool isMask = fname.EndsWith("_MaskMap", StringComparison.OrdinalIgnoreCase);
            bool dirty = false;

            if (ti.maxTextureSize != 512)
            {
                ti.maxTextureSize = 512;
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
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ)
                {
                    ti.textureCompression = TextureImporterCompression.CompressedHQ;
                    dirty = true;
                }
            }

            if (dirty)
            {
                ti.SaveAndReimport();
            }
        }
    }

    private static Dictionary<string, Material> EnsureItemMaterials(ItemVisualCatalog catalog, out List<string> missingTextures)
    {
        var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
        missingTextures = new List<string>();

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            throw new Exception("ItemVisualAssetBuilder: Universal Render Pipeline/Lit shader not found.");
        }

        for (int i = 0; i < catalog.Items.Count; i++)
        {
            ItemVisualEntry entry = catalog.Items[i];
            string basePath = $"{ItemTexRoot}/T_{entry.FbxName}_BaseMap.png";
            string nrmPath = $"{ItemTexRoot}/T_{entry.FbxName}_Normal.png";
            string mskPath = $"{ItemTexRoot}/T_{entry.FbxName}_MaskMap.png";

            Texture2D baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>(basePath);
            Texture2D normalMap = AssetDatabase.LoadAssetAtPath<Texture2D>(nrmPath);
            Texture2D maskMap = AssetDatabase.LoadAssetAtPath<Texture2D>(mskPath);

            if (baseMap == null) missingTextures.Add(Path.GetFileName(basePath));
            if (normalMap == null) missingTextures.Add(Path.GetFileName(nrmPath));
            if (maskMap == null) missingTextures.Add(Path.GetFileName(mskPath));

            string matPath = $"{ItemMatRoot}/{entry.MaterialName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(urpLit);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }

            mat.enableInstancing = true;
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BaseMap", baseMap);

            if (normalMap != null)
            {
                mat.SetTexture("_BumpMap", normalMap);
                mat.SetFloat("_BumpScale", 1.0f);
                mat.EnableKeyword("_NORMALMAP");
            }
            else
            {
                mat.SetTexture("_BumpMap", null);
                mat.DisableKeyword("_NORMALMAP");
            }

            // MaskMap channel layout: R=Metallic, G=AO, B=1.0, A=Smoothness (exact URP Lit match).
            if (maskMap != null)
            {
                mat.SetTexture("_MetallicGlossMap", maskMap);
                mat.SetFloat("_Metallic", 1.0f);
                mat.SetFloat("_Smoothness", 1.0f);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");

                mat.SetTexture("_OcclusionMap", maskMap);
                mat.SetFloat("_OcclusionStrength", 0.85f);
                mat.EnableKeyword("_OCCLUSIONMAP");
            }
            else
            {
                mat.SetTexture("_MetallicGlossMap", null);
                mat.SetFloat("_Metallic", 0.0f);
                mat.SetFloat("_Smoothness", 0.35f);
                mat.DisableKeyword("_METALLICSPECGLOSSMAP");

                mat.SetTexture("_OcclusionMap", null);
                mat.DisableKeyword("_OCCLUSIONMAP");
            }

            EditorUtility.SetDirty(mat);
            dict[entry.MaterialName] = mat;
        }

        AssetDatabase.SaveAssets();
        return dict;
    }

    private static void ConfigureItemFbxImporter(string fbxPath, Dictionary<string, Material> mats)
    {
        var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer == null)
        {
            throw new Exception($"ItemVisualAssetBuilder: ModelImporter not found for {fbxPath}");
        }

        importer.animationType = ModelImporterAnimationType.None;
        importer.importAnimation = false;
        importer.addCollider = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        importer.materialLocation = ModelImporterMaterialLocation.InPrefab;

        foreach (KeyValuePair<string, Material> kvp in mats)
        {
            if (kvp.Value != null)
            {
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kvp.Key);
                importer.AddRemap(id, kvp.Value);
            }
        }

        importer.SaveAndReimport();
    }

    private static void BuildItemPrefab(
        string fbxPath,
        string prefabPath,
        string prefabName,
        float worldScale,
        Dictionary<string, Material> mats,
        Material primaryMat)
    {
        GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (fbxAsset == null)
        {
            throw new Exception($"ItemVisualAssetBuilder: Failed to load FBX at {fbxPath}");
        }

        var root = new GameObject(prefabName);
        try
        {
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset, root.transform);
            inst.name = prefabName + "_Model";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one * worldScale;

            StripCollidersAndLights(root);

            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;

                Material[] shared = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    Material cur = shared[i];
                    if (cur != null)
                    {
                        string key = cur.name.Split('.')[0].Trim();
                        if (mats.TryGetValue(key, out Material replacement) && replacement != null)
                        {
                            if (cur != replacement)
                            {
                                shared[i] = replacement;
                                changed = true;
                            }
                            continue;
                        }
                    }

                    if (primaryMat != null && cur != primaryMat)
                    {
                        shared[i] = primaryMat;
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

    private static void VerifyBuiltPrefabs(List<string> prefabPaths, int expectedCount)
    {
        if (prefabPaths.Count != expectedCount)
        {
            throw new Exception($"ItemVisualAssetBuilder: Expected {expectedCount} prefabs, built {prefabPaths.Count}.");
        }

        for (int p = 0; p < prefabPaths.Count; p++)
        {
            string path = prefabPaths[p];
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                throw new Exception($"ItemVisualAssetBuilder: Missing built prefab {path}");
            }

            if (prefab.GetComponentsInChildren<Light>(true).Length > 0)
            {
                throw new Exception($"ItemVisualAssetBuilder: Prefab {path} must not contain any Light component.");
            }

            if (prefab.GetComponentsInChildren<Collider>(true).Length > 0)
            {
                throw new Exception($"ItemVisualAssetBuilder: Prefab {path} must not contain any Collider component.");
            }

            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                throw new Exception($"ItemVisualAssetBuilder: Prefab {path} contains no Renderer.");
            }

            for (int ri = 0; ri < renderers.Length; ri++)
            {
                Renderer r = renderers[ri];
                if (r.shadowCastingMode != ShadowCastingMode.On)
                {
                    throw new Exception($"ItemVisualAssetBuilder: Renderer '{r.name}' in {path} must have ShadowCastingMode.On.");
                }

                Material[] shared = r.sharedMaterials;
                if (shared == null || shared.Length == 0)
                {
                    throw new Exception($"ItemVisualAssetBuilder: Renderer '{r.name}' in {path} has no materials.");
                }

                for (int mi = 0; mi < shared.Length; mi++)
                {
                    Material m = shared[mi];
                    if (m == null)
                    {
                        throw new Exception($"ItemVisualAssetBuilder: Null material slot {mi} on {path} renderer '{r.name}'.");
                    }

                    if (m.shader == null || m.shader.name.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        throw new Exception($"ItemVisualAssetBuilder: Invalid shader on {path} material {m.name}.");
                    }
                }
            }
        }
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
