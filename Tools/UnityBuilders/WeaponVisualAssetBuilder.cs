using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using ZSE.Game.Runtime;

public static class WeaponVisualAssetBuilder
{
    private const string ModelRoot = "Assets/_Project/Art/Models/CharactersAndWeapons";
    private const string MatRoot = "Assets/_Project/Art/Materials";
    private const string ResourcesWeaponsRoot = "Assets/_Project/Resources/Weapons";
    private const string ResourcesFpRoot = ResourcesWeaponsRoot + "/FP";
    private const string ResourcesWorldRoot = ResourcesWeaponsRoot + "/World";
    private const string ResourcesModsRoot = ResourcesWeaponsRoot + "/Mods";

    private sealed class WeaponPrefabSpec
    {
        public string FbxName;
        public string OutputFolder;
        public Vector3 ChildLocalPos;
        public Vector3 ChildLocalEuler;
        public float ChildScale;
        public bool ForceShadowOff;
    }

    private static WeaponPrefabSpec[] BuildSpecs()
    {
        return new[]
        {
            // First-Person Hero Viewmodels (BUG-012: ShadowCastingMode.Off on all renderers)
            new WeaponPrefabSpec { FbxName = "WP_Crowbar_Hero",     OutputFolder = ResourcesFpRoot,    ChildLocalPos = new Vector3(0.08f, -0.18f, 0.04f),  ChildLocalEuler = new Vector3(14.5f, 161.5f, 15.6f), ChildScale = 0.86f, ForceShadowOff = true },
            new WeaponPrefabSpec { FbxName = "WP_CombatKnife_Hero", OutputFolder = ResourcesFpRoot,    ChildLocalPos = new Vector3(0.04f, -0.10f, 0.12f),  ChildLocalEuler = new Vector3(8f, 172f, 10f),      ChildScale = 1.00f, ForceShadowOff = true },
            new WeaponPrefabSpec { FbxName = "WP_FireAxe_Hero",     OutputFolder = ResourcesFpRoot,    ChildLocalPos = new Vector3(0.08f, -0.18f, 0.04f),  ChildLocalEuler = new Vector3(12f, 165f, 14f),     ChildScale = 0.90f, ForceShadowOff = true },
            new WeaponPrefabSpec { FbxName = "WP_Pistol9mm_Hero",   OutputFolder = ResourcesFpRoot,    ChildLocalPos = new Vector3(-0.08f, 0.06f, 0.08f),  ChildLocalEuler = new Vector3(0f, 180f, 0f),       ChildScale = 1.15f, ForceShadowOff = true },
            new WeaponPrefabSpec { FbxName = "WP_Smg9mm_Hero",      OutputFolder = ResourcesFpRoot,    ChildLocalPos = new Vector3(-0.06f, 0.04f, 0.08f),  ChildLocalEuler = new Vector3(0f, 180f, 0f),       ChildScale = 1.05f, ForceShadowOff = true },
            new WeaponPrefabSpec { FbxName = "WP_Shotgun12g_Hero",  OutputFolder = ResourcesFpRoot,    ChildLocalPos = new Vector3(-0.06f, 0.03f, 0.06f),  ChildLocalEuler = new Vector3(0f, 180f, 0f),       ChildScale = 1.00f, ForceShadowOff = true },
            new WeaponPrefabSpec { FbxName = "WP_Carbine556_Hero",  OutputFolder = ResourcesFpRoot,    ChildLocalPos = new Vector3(-0.06f, 0.03f, 0.06f),  ChildLocalEuler = new Vector3(0f, 180f, 0f),       ChildScale = 1.00f, ForceShadowOff = true },

            // 3rd-Person World Weapons (mounted onto SurvivorAppearanceRig anchors)
            new WeaponPrefabSpec { FbxName = "WP_Crowbar_World",     OutputFolder = ResourcesWorldRoot, ChildLocalPos = Vector3.zero, ChildLocalEuler = Vector3.zero, ChildScale = 1.0f, ForceShadowOff = false },
            new WeaponPrefabSpec { FbxName = "WP_CombatKnife_World", OutputFolder = ResourcesWorldRoot, ChildLocalPos = Vector3.zero, ChildLocalEuler = Vector3.zero, ChildScale = 1.0f, ForceShadowOff = false },
            new WeaponPrefabSpec { FbxName = "WP_FireAxe_World",     OutputFolder = ResourcesWorldRoot, ChildLocalPos = Vector3.zero, ChildLocalEuler = Vector3.zero, ChildScale = 1.0f, ForceShadowOff = false },
            new WeaponPrefabSpec { FbxName = "WP_Pistol9mm_World",   OutputFolder = ResourcesWorldRoot, ChildLocalPos = Vector3.zero, ChildLocalEuler = Vector3.zero, ChildScale = 1.0f, ForceShadowOff = false },
            new WeaponPrefabSpec { FbxName = "WP_Smg9mm_World",      OutputFolder = ResourcesWorldRoot, ChildLocalPos = Vector3.zero, ChildLocalEuler = Vector3.zero, ChildScale = 1.0f, ForceShadowOff = false },
            new WeaponPrefabSpec { FbxName = "WP_Shotgun12g_World",  OutputFolder = ResourcesWorldRoot, ChildLocalPos = Vector3.zero, ChildLocalEuler = Vector3.zero, ChildScale = 1.0f, ForceShadowOff = false },
            new WeaponPrefabSpec { FbxName = "WP_Carbine556_World",  OutputFolder = ResourcesWorldRoot, ChildLocalPos = Vector3.zero, ChildLocalEuler = Vector3.zero, ChildScale = 1.0f, ForceShadowOff = false },

            // Modular Attachments (mounted onto Anchor_Muzzle / Anchor_Optic / Anchor_Mag / Anchor_Rail)
            new WeaponPrefabSpec { FbxName = "WP_Mod_Suppressor", OutputFolder = ResourcesModsRoot, ChildLocalPos = Vector3.zero, ChildLocalEuler = Vector3.zero, ChildScale = 1.0f, ForceShadowOff = true },
            new WeaponPrefabSpec { FbxName = "WP_Mod_RedDot",     OutputFolder = ResourcesModsRoot, ChildLocalPos = Vector3.zero, ChildLocalEuler = Vector3.zero, ChildScale = 1.0f, ForceShadowOff = true },
            new WeaponPrefabSpec { FbxName = "WP_Mod_ExtMag",     OutputFolder = ResourcesModsRoot, ChildLocalPos = Vector3.zero, ChildLocalEuler = Vector3.zero, ChildScale = 1.0f, ForceShadowOff = true },
            new WeaponPrefabSpec { FbxName = "WP_Mod_TacLight",   OutputFolder = ResourcesModsRoot, ChildLocalPos = Vector3.zero, ChildLocalEuler = Vector3.zero, ChildScale = 1.0f, ForceShadowOff = true },
        };
    }

    public static string BuildAll()
    {
        EnsureFolder("Assets/_Project/Resources");
        EnsureFolder(ResourcesWeaponsRoot);
        EnsureFolder(ResourcesFpRoot);
        EnsureFolder(ResourcesWorldRoot);
        EnsureFolder(ResourcesModsRoot);

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        Dictionary<string, Material> mats = LoadAndEnsureWeaponMaterials();
        WeaponPrefabSpec[] specs = BuildSpecs();

        int builtCount = 0;
        var missingFbxs = new List<string>();
        var builtPrefabPaths = new List<string>();

        for (int i = 0; i < specs.Length; i++)
        {
            WeaponPrefabSpec spec = specs[i];
            string fbxPath = $"{ModelRoot}/{spec.FbxName}.fbx";
            if (!File.Exists(fbxPath))
            {
                missingFbxs.Add(spec.FbxName);
                continue;
            }

            ConfigureWeaponFbxImporter(fbxPath, mats);
            string prefabPath = $"{spec.OutputFolder}/{spec.FbxName}.prefab";
            BuildWeaponOrModPrefab(fbxPath, prefabPath, spec, mats);
            builtPrefabPaths.Add(prefabPath);
            builtCount++;
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        VerifyZeroPlasterNormalAndZeroLights(builtPrefabPaths);

        if (missingFbxs.Count > 0)
        {
            throw new Exception($"WeaponVisualAssetBuilder: Missing {missingFbxs.Count} FBX asset(s) under {ModelRoot}: {string.Join(", ", missingFbxs)}");
        }

        return $"WeaponVisualAssetBuilder OK: built {builtCount} Resources weapon/mod prefabs (FP=7, World=7, Mods=4), 0x plaster normal, 0x extra lights, ShadowCastingMode.Off on all FP/Mod renderers.";
    }

    private static Dictionary<string, Material> LoadAndEnsureWeaponMaterials()
    {
        var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

        // Load top-level materials only — NEVER touch Assets/_Project/Art/Materials/Characters!
        string[] files = Directory.GetFiles(MatRoot, "*.mat", SearchOption.TopDirectoryOnly);
        for (int i = 0; i < files.Length; i++)
        {
            string assetPath = files[i].Replace("\\", "/");
            Material m = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (m != null)
            {
                dict[Path.GetFileNameWithoutExtension(assetPath)] = m;
            }
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            throw new Exception("URP Lit shader not found.");
        }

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

        // Strip any legacy T_Plaster_Normal from weapon/arm/grip materials (0x plaster normal guardrail)
        string[] weaponMatNames =
        {
            "Mat_WeaponSteel", "Mat_MetalDark", "Mat_WeaponGrip", "Mat_WeaponAccentRed",
            "Mat_Trim_WarmWood", "Mat_RubberDark", "Mat_SurvivorJacket", "Mat_WindowDark",
            "Mat_TritiumSight", "Mat_EmissiveRedCross", "Mat_LampEmissive"
        };
        for (int i = 0; i < weaponMatNames.Length; i++)
        {
            if (dict.TryGetValue(weaponMatNames[i], out Material wMat) && wMat != null)
            {
                StripPlasterNormalMap(wMat);
            }
        }

        AssetDatabase.SaveAssets();
        return dict;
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
        WeaponPrefabSpec spec,
        Dictionary<string, Material> mats)
    {
        GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (fbxAsset == null)
        {
            throw new Exception($"Failed to load FBX at {fbxPath}");
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        var root = new GameObject(spec.FbxName);
        try
        {
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset, root.transform);
            inst.name = spec.FbxName + "_Model";
            inst.transform.localPosition = spec.ChildLocalPos;
            inst.transform.localRotation = Quaternion.Euler(spec.ChildLocalEuler);
            inst.transform.localScale = Vector3.one * spec.ChildScale;

            // Strip any accidental colliders or lights from weapon/mod FBXs
            foreach (Collider col in root.GetComponentsInChildren<Collider>(true))
            {
                UnityEngine.Object.DestroyImmediate(col);
            }

            foreach (Light l in root.GetComponentsInChildren<Light>(true))
            {
                UnityEngine.Object.DestroyImmediate(l);
            }

            // Remap materials cleanly & enforce ShadowCastingMode.Off on FP/Mod renderers
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (spec.ForceShadowOff)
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

    private static void VerifyZeroPlasterNormalAndZeroLights(List<string> prefabPaths)
    {
        for (int p = 0; p < prefabPaths.Count; p++)
        {
            string path = prefabPaths[p];
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                throw new Exception($"WeaponVisualAssetBuilder: Missing built prefab {path}");
            }

            Light[] lights = prefab.GetComponentsInChildren<Light>(true);
            if (lights.Length > 0)
            {
                throw new Exception($"WeaponVisualAssetBuilder: Prefab {path} must not contain any Light component (strictly 1 PlayerFlashlight SpotLight).");
            }

            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
            {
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
