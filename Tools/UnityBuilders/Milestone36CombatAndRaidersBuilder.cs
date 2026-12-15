using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

/// <summary>
/// ZSE Milestone 3.6 Builder:
///   1. Configures UI icon textures (T_UI_Icon_Bow.png, T_UI_Icon_Arrows.png)
///   2. Creates URP Lit materials for First-Person Bow & Hostile Raiders (0x plaster normal map!)
///   3. Remaps materials on Weapon_Bow_FP.fbx, Char_Raider_Firearm.fbx, Char_Raider_Melee.fbx
///   4. Builds Assets/_Project/Prefabs/Enemies/Raider_Hostile.prefab
///   5. Wires Weapon_Bow_FP into PlayerRig.prefab (+ Greybox_Bootstrap if needed)
///   6. Wires Bow & Arrows UI icons into Hub_Bunker.unity, RaidCoreSystems.prefab, and raid scenes
///
/// Run via Unity Pipeline CLI:
///   unity command script run --project-path C:\Atlas\code\zse --file Tools/UnityBuilders/Milestone36CombatAndRaidersBuilder.cs --entry Milestone36CombatAndRaidersBuilder.BuildAll
/// </summary>
public static class Milestone36CombatAndRaidersBuilder
{
    private const string MatRoot = "Assets/_Project/Art/Materials";
    private const string CharTexRoot = "Assets/_Project/Art/Textures/Characters";
    private const string UiTexRoot = "Assets/_Project/Art/UI";
    private const string CharModelRoot = "Assets/_Project/Art/Models/CharactersAndWeapons";
    private const string PrefabRoot = "Assets/_Project/Prefabs";

    private const string BowFbxPath = CharModelRoot + "/Weapon_Bow_FP.fbx";
    private const string RaiderFirearmFbxPath = CharModelRoot + "/Char_Raider_Firearm.fbx";
    private const string RaiderMeleeFbxPath = CharModelRoot + "/Char_Raider_Melee.fbx";

    private const string BowIconPath = UiTexRoot + "/T_UI_Icon_Bow.png";
    private const string ArrowsIconPath = UiTexRoot + "/T_UI_Icon_Arrows.png";

    private const string RaiderPrefabPath = PrefabRoot + "/Enemies/Raider_Hostile.prefab";
    private const string PlayerRigPrefabPath = PrefabRoot + "/Player/PlayerRig.prefab";
    private const string RaidCorePrefabPath = PrefabRoot + "/Core/RaidCoreSystems.prefab";
    private const string EnemiesJsonPath = "Assets/_Project/Data/enemies.json";

    private const string HubScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";
    private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
    private const string Map02ScenePath = "Assets/_Project/Scenes/Map02_Altstadt.unity";
    private const string GreyboxScenePath = "Assets/_Project/Scenes/Greybox_Bootstrap.unity";

    public static string BuildAll()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        ConfigureIconTexture(BowIconPath);
        ConfigureIconTexture(ArrowsIconPath);

        Dictionary<string, Material> mats = EnsureMilestone36Materials();
        ConfigureModelMaterialRemaps(BowFbxPath, mats);
        ConfigureModelMaterialRemaps(RaiderFirearmFbxPath, mats);
        ConfigureModelMaterialRemaps(RaiderMeleeFbxPath, mats);

        VerifyZeroPlasterNormalOnAssets(new[] { BowFbxPath, RaiderFirearmFbxPath, RaiderMeleeFbxPath });

        BuildRaiderHostilePrefab(mats);
        WireBowIntoPlayerRigPrefab();
        WireIconsIntoRaidCorePrefab();
        WireIconsIntoHubScene();
        WireExistingSceneReferences(GreyboxScenePath, ensureBowOnPlayer: true);
        WireExistingSceneReferences(Map01ScenePath, ensureBowOnPlayer: false);
        WireExistingSceneReferences(Map02ScenePath, ensureBowOnPlayer: false);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        return "Milestone36CombatAndRaidersBuilder OK: Bow & Raider materials (0x plaster normal), FBX remaps, Raider_Hostile.prefab, PlayerRig bow wiring, and Hub/Raid UI icons updated.";
    }

    private static void ConfigureIconTexture(string assetPath)
    {
        var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null)
        {
            throw new FileNotFoundException($"Missing UI icon texture at {assetPath}");
        }

        bool dirty = false;
        if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
        if (!importer.sRGBTexture) { importer.sRGBTexture = true; dirty = true; }
        if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
        if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
        if (importer.filterMode != FilterMode.Bilinear) { importer.filterMode = FilterMode.Bilinear; dirty = true; }
        if (importer.npotScale != TextureImporterNPOTScale.None) { importer.npotScale = TextureImporterNPOTScale.None; dirty = true; }
        if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
        if (importer.maxTextureSize < 512) { importer.maxTextureSize = 512; dirty = true; }

        if (dirty)
        {
            importer.SaveAndReimport();
        }
    }

    private static Dictionary<string, Material> EnsureMilestone36Materials()
    {
        var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

        // Load all existing URP materials in Art/Materials (including Art/Materials/Characters)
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

        // Character fabric/leather/cordura normals (NEVER plaster normal!)
        Texture2D canvasNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{CharTexRoot}/T_Char_WaxedCanvas_Olive_Normal.png");
        Texture2D corduraNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{CharTexRoot}/T_Char_CorduraNylon_Slate_Normal.png");
        Texture2D leatherNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{CharTexRoot}/T_Char_WornLeather_Rust_Normal.png");

        // 1. Oiled Walnut / Laminated Hunting Bow Riser Wood
        dict["Mat_WeaponWood"] = CreateOrUpdateUrpLit(
            "Mat_WeaponWood",
            urpLit,
            new Color(0.35f, 0.22f, 0.13f, 1f),
            metallic: 0.02f,
            smoothness: 0.38f,
            normalMap: leatherNormal,
            bumpScale: 0.25f,
            tiling: new Vector2(2.0f, 2.0f));

        // 2. Hostile Firearm Raider Parka — Distinct weathered rust-ochre / crimson-brown coat
        dict["Mat_RaiderCoatFirearm"] = CreateOrUpdateUrpLit(
            "Mat_RaiderCoatFirearm",
            urpLit,
            new Color(0.56f, 0.26f, 0.18f, 1f),
            metallic: 0.0f,
            smoothness: 0.22f,
            normalMap: canvasNormal,
            bumpScale: 0.62f,
            tiling: new Vector2(2.6f, 2.6f));

        // 3. Hostile Stealth Melee Raider Hooded Jacket — Readable steel-slate tactical hoodie
        dict["Mat_RaiderCoatMelee"] = CreateOrUpdateUrpLit(
            "Mat_RaiderCoatMelee",
            urpLit,
            new Color(0.30f, 0.29f, 0.36f, 1f),
            metallic: 0.0f,
            smoothness: 0.22f,
            normalMap: canvasNormal,
            bumpScale: 0.62f,
            tiling: new Vector2(2.8f, 2.8f));

        // 4. Raider Tactical Trousers, Balaclava & Rig — Weathered slate-asphalt cordura
        dict["Mat_RaiderGear"] = CreateOrUpdateUrpLit(
            "Mat_RaiderGear",
            urpLit,
            new Color(0.24f, 0.26f, 0.29f, 1f),
            metallic: 0.04f,
            smoothness: 0.26f,
            normalMap: corduraNormal,
            bumpScale: 0.58f,
            tiling: new Vector2(3.0f, 3.0f));

        // 5. Clean taut bowstring & visor materials (0x plaster normal)
        dict["Mat_BowString"] = CreateOrUpdateUrpLit(
            "Mat_BowString",
            urpLit,
            new Color(0.84f, 0.82f, 0.76f, 1f),
            metallic: 0.0f,
            smoothness: 0.28f,
            normalMap: null,
            bumpScale: 0.0f,
            tiling: Vector2.one);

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
        if (dict.TryGetValue("Mat_Char_Survivor_Jacket", out Material charJacket)) remapDict["Mat_SurvivorJacket"] = charJacket;
        if (dict.TryGetValue("Mat_Char_Gunmetal", out Material charGunmetal))
        {
            remapDict["Mat_WeaponSteel"] = charGunmetal;
            remapDict["Mat_MetalDark"] = charGunmetal;
        }
        if (dict.TryGetValue("Mat_Char_Survivor_Rig", out Material charRig)) remapDict["Mat_WeaponGrip"] = charRig;
        if (dict.TryGetValue("Mat_Char_CrowbarRed", out Material charRed)) remapDict["Mat_WeaponAccentRed"] = charRed;
        if (dict.TryGetValue("Mat_Char_QuarantineAmber", out Material charAmber)) remapDict["Mat_QuarantineYellow"] = charAmber;
        remapDict["Mat_RoadPaint"] = dict["Mat_BowString"];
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
            "Mat_WeaponWood",
            "Mat_BackpackLeather",
            "Mat_WeaponSteel",
            "Mat_MetalDark",
            "Mat_TritiumSight",
            "Mat_WeaponGrip",
            "Mat_RubberDark",
            "Mat_SurvivorJacket",
            "Mat_RoadPaint",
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

    private static void WireBowIntoPlayerRigPrefab()
    {
        GameObject bowFbx = AssetDatabase.LoadAssetAtPath<GameObject>(BowFbxPath);
        if (bowFbx == null) throw new FileNotFoundException($"Missing {BowFbxPath}");

        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(PlayerRigPrefabPath);
        try
        {
            WireBowOnPlayerObject(prefabRoot, bowFbx);
            PrefabUtility.SaveAsPrefabAsset(prefabRoot, PlayerRigPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }
    }

    private static void WireBowOnPlayerObject(GameObject playerRoot, GameObject bowFbx)
    {
        PlayerCombatBridge combat = playerRoot.GetComponentInChildren<PlayerCombatBridge>(true);
        if (combat == null)
        {
            throw new Exception($"PlayerCombatBridge not found under {playerRoot.name}");
        }

        var so = new SerializedObject(combat);
        Transform pivot = so.FindProperty("_weaponPivot").objectReferenceValue as Transform;
        if (pivot == null)
        {
            // Fallback search by name
            foreach (Transform t in playerRoot.GetComponentsInChildren<Transform>(true))
            {
                if (string.Equals(t.name, "WeaponPivot", StringComparison.OrdinalIgnoreCase))
                {
                    pivot = t;
                    break;
                }
            }
        }

        if (pivot == null)
        {
            throw new Exception($"WeaponPivot not found under {playerRoot.name}");
        }

        Transform existing = pivot.Find("Weapon_Bow_FP");
        if (existing != null)
        {
            UnityEngine.Object.DestroyImmediate(existing.gameObject);
        }

        GameObject bowInst = (GameObject)PrefabUtility.InstantiatePrefab(bowFbx, pivot);
        bowInst.name = "Weapon_Bow_FP";
        // Frame the recurve hunting bow cleanly in the left-center FP view with arrow, limbs & tritium sight visible
        bowInst.transform.localPosition = new Vector3(-0.26f, 0.14f, 0.08f);
        bowInst.transform.localRotation = Quaternion.identity;
        bowInst.transform.localScale = Vector3.one;
        bowInst.SetActive(false);

        // Strip any colliders from FP viewmodel so raycasts never hit our own bow
        foreach (Collider c in bowInst.GetComponentsInChildren<Collider>(true))
        {
            UnityEngine.Object.DestroyImmediate(c);
        }

        Transform arrowVis = FindDeepChild(bowInst.transform, "Bow_Arrow");
        Transform handVis = FindDeepChild(bowInst.transform, "Bow_DrawHand");
        Transform stringVis = FindDeepChild(bowInst.transform, "Bow_String");

        so.FindProperty("_bowWeaponModel").objectReferenceValue = bowInst;
        so.FindProperty("_bowArrowVisual").objectReferenceValue = arrowVis;
        so.FindProperty("_bowDrawHandVisual").objectReferenceValue = handVis;
        so.FindProperty("_bowStringVisual").objectReferenceValue = stringVis;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(combat);
    }

    private static void WireIconsIntoRaidCorePrefab()
    {
        Texture2D bowIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(BowIconPath);
        Texture2D arrowsIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(ArrowsIconPath);
        if (bowIcon == null || arrowsIcon == null)
        {
            throw new Exception("Missing bow/arrow UI icon textures.");
        }

        GameObject prefabRoot = PrefabUtility.LoadPrefabContents(RaidCorePrefabPath);
        try
        {
            RaidInventoryOverlayController inv = prefabRoot.GetComponentInChildren<RaidInventoryOverlayController>(true);
            if (inv != null)
            {
                var so = new SerializedObject(inv);
                so.FindProperty("_iconBow").objectReferenceValue = bowIcon;
                so.FindProperty("_iconArrows").objectReferenceValue = arrowsIcon;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(inv);
            }

            PrefabUtility.SaveAsPrefabAsset(prefabRoot, RaidCorePrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefabRoot);
        }
    }

    private static void WireIconsIntoHubScene()
    {
        if (!File.Exists(HubScenePath)) return;

        Texture2D bowIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(BowIconPath);
        Texture2D arrowsIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(ArrowsIconPath);

        EditorSceneManager.OpenScene(HubScenePath, OpenSceneMode.Single);
        HubBunkerUiController hubUi = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>(FindObjectsInactive.Include);
        if (hubUi != null)
        {
            var so = new SerializedObject(hubUi);
            so.FindProperty("iconBowTexture").objectReferenceValue = bowIcon;
            so.FindProperty("iconArrowsTexture").objectReferenceValue = arrowsIcon;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(hubUi);
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
    }

    private static void WireExistingSceneReferences(string scenePath, bool ensureBowOnPlayer)
    {
        if (!File.Exists(scenePath)) return;

        Texture2D bowIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(BowIconPath);
        Texture2D arrowsIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(ArrowsIconPath);
        GameObject bowFbx = AssetDatabase.LoadAssetAtPath<GameObject>(BowFbxPath);

        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        bool dirty = false;

        foreach (RaidInventoryOverlayController inv in UnityEngine.Object.FindObjectsByType<RaidInventoryOverlayController>(FindObjectsInactive.Include))
        {
            if (inv == null) continue;
            var so = new SerializedObject(inv);
            so.FindProperty("_iconBow").objectReferenceValue = bowIcon;
            so.FindProperty("_iconArrows").objectReferenceValue = arrowsIcon;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(inv);
            dirty = true;
        }

        if (ensureBowOnPlayer)
        {
            foreach (PlayerCombatBridge combat in UnityEngine.Object.FindObjectsByType<PlayerCombatBridge>(FindObjectsInactive.Include))
            {
                if (combat == null) continue;
                var so = new SerializedObject(combat);
                if (so.FindProperty("_bowWeaponModel").objectReferenceValue == null)
                {
                    // Only directly instantiate if NOT a prefab instance (prefab instances inherit from PlayerRig.prefab)
                    if (!PrefabUtility.IsPartOfPrefabInstance(combat.gameObject))
                    {
                        WireBowOnPlayerObject(combat.gameObject, bowFbx);
                        dirty = true;
                    }
                }
            }
        }

        if (dirty)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
        }
    }

    private static Transform FindDeepChild(Transform parent, string name)
    {
        if (parent == null) return null;
        foreach (Transform t in parent.GetComponentsInChildren<Transform>(true))
        {
            if (string.Equals(t.name, name, StringComparison.OrdinalIgnoreCase))
            {
                return t;
            }
        }
        return null;
    }
}
