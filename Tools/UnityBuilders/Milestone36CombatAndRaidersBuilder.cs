using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

/// <summary>
/// ZSE Milestone 3.6 Builder (Hostile Human Raiders):
///   1. Creates URP Lit materials for Hostile Raiders (0x plaster normal map!)
///   2. Remaps materials on Char_Raider_Firearm.fbx and Char_Raider_Melee.fbx
///   3. Builds Assets/_Project/Prefabs/Enemies/Raider_Hostile.prefab
///
/// Run via Unity Pipeline CLI:
///   unity command script run --project-path C:\Atlas\code\zse --file Tools/UnityBuilders/Milestone36CombatAndRaidersBuilder.cs --entry Milestone36CombatAndRaidersBuilder.BuildAll
/// </summary>
public static class Milestone36CombatAndRaidersBuilder
{
    private const string MatRoot = "Assets/_Project/Art/Materials";
    private const string CharTexRoot = "Assets/_Project/Art/Textures/Characters";
    private const string CharModelRoot = "Assets/_Project/Art/Models/CharactersAndWeapons";
    private const string PrefabRoot = "Assets/_Project/Prefabs";

    private const string RaiderFirearmFbxPath = CharModelRoot + "/Char_Raider_Firearm.fbx";
    private const string RaiderMeleeFbxPath = CharModelRoot + "/Char_Raider_Melee.fbx";

    private const string RaiderPrefabPath = PrefabRoot + "/Enemies/Raider_Hostile.prefab";
    private const string EnemiesJsonPath = "Assets/_Project/Data/enemies.json";

    public static string BuildAll()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        Dictionary<string, Material> mats = EnsureMilestone36Materials();
        ConfigureModelMaterialRemaps(RaiderFirearmFbxPath, mats);
        ConfigureModelMaterialRemaps(RaiderMeleeFbxPath, mats);

        VerifyZeroPlasterNormalOnAssets(new[] { RaiderFirearmFbxPath, RaiderMeleeFbxPath });

        BuildRaiderHostilePrefab(mats);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        return "Milestone36CombatAndRaidersBuilder OK: Raider materials (0x plaster normal), FBX remaps, and Raider_Hostile.prefab updated.";
    }

    private static Dictionary<string, Material> EnsureMilestone36Materials()
    {
        var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

        string[] guids = AssetDatabase.FindAssets("t:Material", new[] { MatRoot });
        foreach (string guid in guids)
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m != null)
            {
                dict[Path.GetFileNameWithoutExtension(p)] = m;
            }
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            throw new Exception("Universal Render Pipeline/Lit shader not found.");
        }

        // Character fabric/cordura normals (NEVER plaster normal!)
        Texture2D canvasNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{CharTexRoot}/T_Char_WaxedCanvas_Olive_Normal.png");
        Texture2D corduraNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{CharTexRoot}/T_Char_CorduraNylon_Slate_Normal.png");

        // 1. Hostile Firearm Raider Parka — Distinct weathered rust-ochre / crimson-brown coat
        dict["Mat_RaiderCoatFirearm"] = CreateOrUpdateUrpLit(
            "Mat_RaiderCoatFirearm",
            urpLit,
            new Color(0.56f, 0.26f, 0.18f, 1f),
            metallic: 0.0f,
            smoothness: 0.22f,
            normalMap: canvasNormal,
            bumpScale: 0.62f,
            tiling: new Vector2(2.6f, 2.6f));

        // 2. Hostile Stealth Melee Raider Hooded Jacket — Readable steel-slate tactical hoodie
        dict["Mat_RaiderCoatMelee"] = CreateOrUpdateUrpLit(
            "Mat_RaiderCoatMelee",
            urpLit,
            new Color(0.30f, 0.29f, 0.36f, 1f),
            metallic: 0.0f,
            smoothness: 0.22f,
            normalMap: canvasNormal,
            bumpScale: 0.62f,
            tiling: new Vector2(2.8f, 2.8f));

        // 3. Raider Tactical Trousers, Balaclava & Rig — Weathered slate-asphalt cordura
        dict["Mat_RaiderGear"] = CreateOrUpdateUrpLit(
            "Mat_RaiderGear",
            urpLit,
            new Color(0.24f, 0.26f, 0.29f, 1f),
            metallic: 0.04f,
            smoothness: 0.26f,
            normalMap: corduraNormal,
            bumpScale: 0.58f,
            tiling: new Vector2(3.0f, 3.0f));

        // 4. Clean tinted visor material (0x plaster normal)
        dict["Mat_RaiderVisor"] = CreateOrUpdateUrpLit(
            "Mat_RaiderVisor",
            urpLit,
            new Color(0.08f, 0.10f, 0.12f, 1f),
            metallic: 0.18f,
            smoothness: 0.86f,
            normalMap: null,
            bumpScale: 0.0f,
            tiling: Vector2.one);

        // Route legacy Blender slot names onto clean Character PBR materials (0x T_Plaster_Normal!)
        var remapDict = new Dictionary<string, Material>(dict, StringComparer.OrdinalIgnoreCase);
        if (dict.TryGetValue("Mat_Char_Survivor_Rubber", out Material charRubber)) remapDict["Mat_RubberDark"] = charRubber;
        if (dict.TryGetValue("Mat_Char_Survivor_PackLeather", out Material charLeather)) remapDict["Mat_BackpackLeather"] = charLeather;
        if (dict.TryGetValue("Mat_Char_Gunmetal", out Material charGunmetal))
        {
            remapDict["Mat_WeaponSteel"] = charGunmetal;
            remapDict["Mat_MetalDark"] = charGunmetal;
        }
        if (dict.TryGetValue("Mat_Char_Survivor_Rig", out Material charRig)) remapDict["Mat_WeaponGrip"] = charRig;
        if (dict.TryGetValue("Mat_Char_CrowbarRed", out Material charRed)) remapDict["Mat_WeaponAccentRed"] = charRed;
        if (dict.TryGetValue("Mat_Char_QuarantineAmber", out Material charAmber)) remapDict["Mat_QuarantineYellow"] = charAmber;
        remapDict["Mat_WindowDark"] = dict["Mat_RaiderVisor"];

        AssetDatabase.SaveAssets();
        return remapDict;
    }

    private static Material CreateOrUpdateUrpLit(
        string matName,
        Shader urpLit,
        Color baseColor,
        float metallic,
        float smoothness,
        Texture2D normalMap,
        float bumpScale,
        Vector2 tiling)
    {
        string path = $"{MatRoot}/{matName}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(urpLit) { name = matName };
            AssetDatabase.CreateAsset(mat, path);
        }
        else if (mat.shader != urpLit)
        {
            mat.shader = urpLit;
        }

        mat.SetColor("_BaseColor", baseColor);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetTexture("_BaseMap", null);

        if (normalMap != null)
        {
            mat.SetTexture("_BumpMap", normalMap);
            mat.SetFloat("_BumpScale", bumpScale);
            mat.SetTextureScale("_BumpMap", tiling);
            mat.EnableKeyword("_NORMALMAP");
        }
        else
        {
            mat.SetTexture("_BumpMap", null);
            mat.DisableKeyword("_NORMALMAP");
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void ConfigureModelMaterialRemaps(string fbxPath, Dictionary<string, Material> mats)
    {
        var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer == null)
        {
            throw new FileNotFoundException($"ModelImporter not found for {fbxPath}");
        }

        importer.animationType = ModelImporterAnimationType.None;
        importer.importAnimation = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        importer.materialLocation = ModelImporterMaterialLocation.InPrefab;

        string[] slotNames =
        {
            "Mat_BackpackLeather",
            "Mat_WeaponSteel",
            "Mat_MetalDark",
            "Mat_WeaponGrip",
            "Mat_RubberDark",
            "Mat_WeaponAccentRed",
            "Mat_QuarantineYellow",
            "Mat_RaiderCoatFirearm",
            "Mat_RaiderCoatMelee",
            "Mat_RaiderGear",
            "Mat_WindowDark",
        };

        foreach (string slot in slotNames)
        {
            if (mats.TryGetValue(slot, out Material mat) && mat != null)
            {
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), slot);
                importer.AddRemap(id, mat);
            }
        }

        importer.SaveAndReimport();
    }

    private static void VerifyZeroPlasterNormalOnAssets(string[] fbxPaths)
    {
        foreach (string fbxPath in fbxPaths)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (prefab == null) throw new Exception($"Failed to load {fbxPath}");

            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    Texture bump = m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null;
                    if (bump != null && bump.name.IndexOf("Plaster", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        throw new Exception($"Plaster normal map '{bump.name}' found on {fbxPath} material '{m.name}'! Violates ZSE art guardrail.");
                    }
                }
            }
        }
    }

    private static void BuildRaiderHostilePrefab(Dictionary<string, Material> mats)
    {
        GameObject firearmFbx = AssetDatabase.LoadAssetAtPath<GameObject>(RaiderFirearmFbxPath);
        GameObject meleeFbx = AssetDatabase.LoadAssetAtPath<GameObject>(RaiderMeleeFbxPath);
        TextAsset enemiesJson = AssetDatabase.LoadAssetAtPath<TextAsset>(EnemiesJsonPath);

        if (firearmFbx == null || meleeFbx == null)
        {
            throw new Exception("Missing Raider FBX assets.");
        }

        var root = new GameObject("Raider_Hostile");
        try
        {
            var agent = root.AddComponent<NavMeshAgent>();
            agent.radius = 0.42f;
            agent.height = 1.85f;
            agent.speed = 3.8f;
            agent.angularSpeed = 420f;
            agent.acceleration = 12f;
            agent.stoppingDistance = 0.8f;
            agent.baseOffset = 0f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;

            var col = root.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.92f, 0f);
            col.radius = 0.40f;
            col.height = 1.84f;

            var visual = new GameObject("Visual");
            visual.transform.SetParent(root.transform, false);

            GameObject firearmInst = (GameObject)PrefabUtility.InstantiatePrefab(firearmFbx, visual.transform);
            firearmInst.name = "Char_Raider_Firearm";
            firearmInst.transform.localPosition = Vector3.zero;
            firearmInst.transform.localRotation = Quaternion.identity;
            firearmInst.transform.localScale = Vector3.one;
            ApplyMaterialOverridesIfNeeded(firearmInst, mats);

            GameObject meleeInst = (GameObject)PrefabUtility.InstantiatePrefab(meleeFbx, visual.transform);
            meleeInst.name = "Char_Raider_Melee";
            meleeInst.transform.localPosition = Vector3.zero;
            meleeInst.transform.localRotation = Quaternion.identity;
            meleeInst.transform.localScale = Vector3.one;
            ApplyMaterialOverridesIfNeeded(meleeInst, mats);
            meleeInst.SetActive(false);

            var ctrl = root.AddComponent<RaiderEnemyController>();
            var so = new SerializedObject(ctrl);
            so.FindProperty("_raiderId").intValue = 2001;
            so.FindProperty("_useRandomStyleFromSeed").boolValue = true;
            so.FindProperty("_explicitStyle").enumValueIndex = (int)RaiderCombatStyle.FirearmLoud;
            so.FindProperty("_enemiesConfigJson").objectReferenceValue = enemiesJson;
            so.FindProperty("_visualRoot").objectReferenceValue = visual.transform;
            so.FindProperty("_firearmVisualModel").objectReferenceValue = firearmInst;
            so.FindProperty("_meleeVisualModel").objectReferenceValue = meleeInst;
            so.FindProperty("_eyeHeight").floatValue = 1.52f;
            so.FindProperty("_dropLootOnDeath").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();

            Directory.CreateDirectory(Path.GetDirectoryName(RaiderPrefabPath));
            PrefabUtility.SaveAsPrefabAsset(root, RaiderPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static void ApplyMaterialOverridesIfNeeded(GameObject go, Dictionary<string, Material> mats)
    {
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
        {
            Material[] shared = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < shared.Length; i++)
            {
                if (shared[i] == null) continue;
                string key = shared[i].name.Split('.')[0].Trim();
                if (mats.TryGetValue(key, out Material replacement) && replacement != null && shared[i] != replacement)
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
    }
}
