#if UNITY_EDITOR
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
/// Editor asset builder and isolated preview screenshot helper for ZSE Paket A
/// (Raider Outpost props, Resources copies, Raider_Hostile Resources prefab, and showcase PNGs).
/// </summary>
public static class RaiderOutpostPrefabBuilder
{
    private const string EnvModelRoot = "Assets/_Project/Art/Models/Environment";
    private const string MatRoot = "Assets/_Project/Art/Materials";
    private const string InteractablesRoot = "Assets/_Project/Prefabs/Interactables";
    private const string ResourcesPropsRoot = "Assets/_Project/Resources/Props";
    private const string ResourcesEnemiesRoot = "Assets/_Project/Resources/Enemies";
    private const string SourceRaiderPrefabPath = "Assets/_Project/Prefabs/Enemies/Raider_Hostile.prefab";
    private const string TargetRaiderResourcesPrefabPath = ResourcesEnemiesRoot + "/Raider_Hostile.prefab";
    private const string ShowcaseOutputDir = "Temp/PaketAShowcase";

    private enum PropColliderKind
    {
        None = 0,
        SolidBox = 1,
        TriggerBox = 2,
        SolidCapsule = 3
    }

    private readonly struct PropBuildSpec
    {
        public readonly string Name;
        public readonly bool SaveToInteractables;
        public readonly PropColliderKind ColliderKind;
        public readonly Vector3 MinColliderSize;

        public PropBuildSpec(string name, bool saveToInteractables, PropColliderKind colliderKind, Vector3 minColliderSize = default)
        {
            Name = name;
            SaveToInteractables = saveToInteractables;
            ColliderKind = colliderKind;
            MinColliderSize = minColliderSize;
        }
    }

    public static string BuildAllRaiderOutpostPrefabs()
    {
        EnsureFolder("Assets/_Project/Prefabs");
        EnsureFolder(InteractablesRoot);
        EnsureFolder("Assets/_Project/Resources");
        EnsureFolder(ResourcesPropsRoot);
        EnsureFolder(ResourcesEnemiesRoot);

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        PropBuildSpec[] specs =
        {
            new PropBuildSpec("Prop_Raider_LootBag", saveToInteractables: true, PropColliderKind.TriggerBox, new Vector3(0.55f, 0.32f, 0.38f)),
            new PropBuildSpec("Prop_Raider_OutpostChest", saveToInteractables: true, PropColliderKind.SolidBox, new Vector3(1.10f, 0.55f, 0.65f)),
            new PropBuildSpec("Prop_Raider_BurnBarrel", saveToInteractables: true, PropColliderKind.SolidCapsule, new Vector3(0.58f, 0.88f, 0.58f)),
            new PropBuildSpec("Prop_Raider_Banner", saveToInteractables: true, PropColliderKind.None),
            new PropBuildSpec("Prop_Raider_TripwireCan", saveToInteractables: true, PropColliderKind.TriggerBox, new Vector3(1.65f, 0.45f, 0.40f)),
            new PropBuildSpec("Prop_SandbagCluster", saveToInteractables: false, PropColliderKind.SolidBox),
            new PropBuildSpec("Prop_JerseyBarrier", saveToInteractables: false, PropColliderKind.SolidBox)
        };

        int builtProps = 0;
        var missingMats = new List<string>();
        for (int i = 0; i < specs.Length; i++)
        {
            BuildPropPrefab(specs[i], missingMats);
            builtProps++;
        }

        CopyRaiderHostilePrefabToResources();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        if (missingMats.Count > 0)
        {
            throw new Exception(
                $"RaiderOutpostPrefabBuilder: Missing material assets in {MatRoot}: {string.Join(", ", missingMats)}");
        }

        return $"RaiderOutpostPrefabBuilder OK: built {builtProps} prop prefabs (5 Raider interactables + SandbagCluster + JerseyBarrier) and synced {TargetRaiderResourcesPrefabPath}.";
    }

    public static string CapturePaketAShowcaseScreenshots()
    {
        Directory.CreateDirectory(ShowcaseOutputDir);

        Scene previewScene = EditorSceneManager.NewPreviewScene();
        RenderTexture prevRt = RenderTexture.active;
        var tempObjects = new List<UnityEngine.Object>();
        try
        {
            // Ground plane
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "ShowcaseGround";
            ground.transform.localScale = new Vector3(4f, 1f, 4f);
            SceneManager.MoveGameObjectToScene(ground, previewScene);
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit != null)
            {
                var groundMat = new Material(urpLit);
                groundMat.SetColor("_BaseColor", new Color(0.24f, 0.25f, 0.24f, 1f));
                groundMat.SetFloat("_Smoothness", 0.14f);
                tempObjects.Add(groundMat);
                ground.GetComponent<Renderer>().sharedMaterial = groundMat;
            }

            // Directional sun/moon key light
            GameObject sunGo = new GameObject("ShowcaseSun");
            SceneManager.MoveGameObjectToScene(sunGo, previewScene);
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(42f, -32f, 0f);

            // Camera
            GameObject camGo = new GameObject("ShowcaseCamera");
            SceneManager.MoveGameObjectToScene(camGo, previewScene);
            Camera cam = camGo.AddComponent<Camera>();
            cam.scene = previewScene;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 120f;
            cam.fieldOfView = 45f;
            cam.clearFlags = CameraClearFlags.SolidColor;

            // --- Shots 1 & 2: Outpost Props (Day & Night) ---
            GameObject propsRoot = new GameObject("OutpostPropsGroup");
            SceneManager.MoveGameObjectToScene(propsRoot, previewScene);

            SpawnProp(previewScene, propsRoot.transform, "Assets/_Project/Resources/Props/Prop_SandbagCluster.prefab", new Vector3(-2.1f, 0f, 1.0f), 14f);
            SpawnProp(previewScene, propsRoot.transform, "Assets/_Project/Resources/Props/Prop_JerseyBarrier.prefab", new Vector3(0.1f, 0f, 2.2f), -4f);
            SpawnProp(previewScene, propsRoot.transform, "Assets/_Project/Resources/Props/Prop_Raider_Banner.prefab", new Vector3(-2.6f, 0f, -0.6f), 18f);
            SpawnProp(previewScene, propsRoot.transform, "Assets/_Project/Resources/Props/Prop_Raider_OutpostChest.prefab", new Vector3(0.0f, 0f, -0.4f), 0f);
            GameObject barrel = SpawnProp(previewScene, propsRoot.transform, "Assets/_Project/Resources/Props/Prop_Raider_BurnBarrel.prefab", new Vector3(2.1f, 0f, 0.2f), 0f);
            SpawnProp(previewScene, propsRoot.transform, "Assets/_Project/Resources/Props/Prop_Raider_TripwireCan.prefab", new Vector3(1.4f, 0f, 3.0f), -18f);
            SpawnProp(previewScene, propsRoot.transform, "Assets/_Project/Resources/Props/Prop_Raider_LootBag.prefab", new Vector3(-0.9f, 0f, 1.4f), 32f);

            GameObject barrelLightGo = null;
            if (barrel != null)
            {
                barrelLightGo = new GameObject("BarrelFireLight");
                barrelLightGo.transform.SetParent(barrel.transform, false);
                barrelLightGo.transform.localPosition = new Vector3(0f, 1.15f, 0f);
                Light fireLight = barrelLightGo.AddComponent<Light>();
                fireLight.type = LightType.Point;
                fireLight.color = new Color(1.0f, 0.48f, 0.15f, 1f);
                fireLight.range = 11f;
                fireLight.intensity = 10f;
                fireLight.shadows = LightShadows.None;
                fireLight.enabled = false;
            }

            cam.transform.position = new Vector3(0.6f, 2.35f, 6.6f);
            cam.transform.LookAt(new Vector3(0.0f, 0.65f, 0.2f));

            // Shot 1: Day
            sun.color = new Color(1.0f, 0.94f, 0.85f, 1f);
            sun.intensity = 2.0f;
            cam.backgroundColor = new Color(0.56f, 0.62f, 0.68f, 1f);
            RenderToPng(cam, 1280, 720, Path.Combine(ShowcaseOutputDir, "01_outpost_day_props.png"));

            // Shot 2: Night
            sun.color = new Color(0.32f, 0.42f, 0.65f, 1f);
            sun.intensity = 0.22f;
            cam.backgroundColor = new Color(0.04f, 0.06f, 0.10f, 1f);
            if (barrelLightGo != null) barrelLightGo.GetComponent<Light>().enabled = true;
            RenderToPng(cam, 1280, 720, Path.Combine(ShowcaseOutputDir, "02_outpost_night_props.png"));

            // --- Shots 3 & 4: 4 Raider Roles + LootBag (Day & Night Flashlights) ---
            propsRoot.SetActive(false);
            GameObject raidersRoot = new GameObject("RaiderRolesGroup");
            SceneManager.MoveGameObjectToScene(raidersRoot, previewScene);

            RaiderRole[] roles = { RaiderRole.Scout, RaiderRole.Breacher, RaiderRole.Marksman, RaiderRole.Leader };
            GameObject raiderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TargetRaiderResourcesPrefabPath);
            var spawnedRaiders = new List<RaiderEnemyController>(4);
            if (raiderPrefab != null)
            {
                for (int i = 0; i < roles.Length; i++)
                {
                    float x = (i - 1.5f) * 1.45f;
                    GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(raiderPrefab, raidersRoot.transform);
                    inst.transform.localPosition = new Vector3(x, 0f, 0f);
                    inst.transform.localRotation = Quaternion.Euler(0f, 0f, 0f);
                    UnityEngine.AI.NavMeshAgent ag = inst.GetComponent<UnityEngine.AI.NavMeshAgent>();
                    if (ag != null) ag.enabled = false;
                    RaiderEnemyController ctrl = inst.GetComponent<RaiderEnemyController>();
                    if (ctrl != null)
                    {
                        ctrl.ConfigureRaiderRole(4000 + i, roles[i], isDynamicRaider: false, isOutpostRaider: true, squadId: 1);
                        spawnedRaiders.Add(ctrl);
                    }
                }
            }

            SpawnProp(previewScene, raidersRoot.transform, "Assets/_Project/Resources/Props/Prop_Raider_LootBag.prefab", new Vector3(0.0f, 0f, 1.35f), 24f);

            cam.transform.position = new Vector3(0.3f, 1.85f, 5.8f);
            cam.transform.LookAt(new Vector3(0.0f, 1.0f, 0.0f));

            // Shot 3: Day roles
            sun.color = new Color(1.0f, 0.94f, 0.85f, 1f);
            sun.intensity = 2.0f;
            cam.backgroundColor = new Color(0.56f, 0.62f, 0.68f, 1f);
            RenderToPng(cam, 1280, 720, Path.Combine(ShowcaseOutputDir, "03_raider_roles_and_lootbag.png"));

            // Shot 4: Night flashlights
            sun.color = new Color(0.28f, 0.36f, 0.58f, 1f);
            sun.intensity = 0.18f;
            cam.backgroundColor = new Color(0.03f, 0.05f, 0.09f, 1f);
            for (int i = 0; i < spawnedRaiders.Count; i++)
            {
                spawnedRaiders[i].ApplyClientReplicatedState(
                    roles[i],
                    isFlashlightOn: true,
                    spawnedRaiders[i].transform.position,
                    0f,
                    0f,
                    isAiming: i == 3,
                    isDead: false,
                    eventSeq: 0,
                    eventKind: 0);
                spawnedRaiders[i].SetFlashlightSpotLightGranted(true);
            }

            cam.transform.position = new Vector3(2.8f, 2.25f, 5.9f);
            cam.transform.LookAt(new Vector3(0.0f, 0.95f, 0.6f));
            RenderToPng(cam, 1280, 720, Path.Combine(ShowcaseOutputDir, "04_raider_night_flashlights.png"));

            return $"RaiderOutpostPrefabBuilder showcase DONE: 4 PNGs written to {ShowcaseOutputDir}";
        }
        finally
        {
            RenderTexture.active = prevRt;
            if (previewScene.IsValid())
            {
                EditorSceneManager.ClosePreviewScene(previewScene);
            }

            for (int i = 0; i < tempObjects.Count; i++)
            {
                if (tempObjects[i] != null) UnityEngine.Object.DestroyImmediate(tempObjects[i]);
            }
        }
    }

    private static void BuildPropPrefab(PropBuildSpec spec, List<string> missingMats)
    {
        string fbxPath = $"{EnvModelRoot}/{spec.Name}.fbx";
        if (!File.Exists(fbxPath))
        {
            throw new Exception($"RaiderOutpostPrefabBuilder: Missing FBX at {fbxPath}");
        }

        ConfigureFbxImporter(fbxPath, missingMats);

        GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (fbxAsset == null)
        {
            throw new Exception($"RaiderOutpostPrefabBuilder: Failed to load FBX asset at {fbxPath}");
        }

        var root = new GameObject(spec.Name);
        try
        {
            GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset, root.transform);
            visual.name = spec.Name + "_Model";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;

            StripCollidersAndLights(root);
            ApplyMaterialAssets(root, missingMats);
            AttachConfiguredCollider(root, spec);

            if (spec.SaveToInteractables)
            {
                string interactablePath = $"{InteractablesRoot}/{spec.Name}.prefab";
                PrefabUtility.SaveAsPrefabAsset(root, interactablePath);
            }

            string resPath = $"{ResourcesPropsRoot}/{spec.Name}.prefab";
            PrefabUtility.SaveAsPrefabAsset(root, resPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static void CopyRaiderHostilePrefabToResources()
    {
        if (!File.Exists(SourceRaiderPrefabPath))
        {
            throw new Exception($"RaiderOutpostPrefabBuilder: Missing source enemy prefab at {SourceRaiderPrefabPath}");
        }

        if (AssetDatabase.LoadAssetAtPath<GameObject>(TargetRaiderResourcesPrefabPath) != null)
        {
            AssetDatabase.DeleteAsset(TargetRaiderResourcesPrefabPath);
        }

        if (!AssetDatabase.CopyAsset(SourceRaiderPrefabPath, TargetRaiderResourcesPrefabPath))
        {
            throw new Exception($"RaiderOutpostPrefabBuilder: Failed to copy {SourceRaiderPrefabPath} -> {TargetRaiderResourcesPrefabPath}");
        }
    }

    private static void ConfigureFbxImporter(string fbxPath, List<string> missingMats)
    {
        var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer == null)
        {
            throw new Exception($"RaiderOutpostPrefabBuilder: ModelImporter missing for {fbxPath}");
        }

        importer.animationType = ModelImporterAnimationType.None;
        importer.importAnimation = false;
        importer.addCollider = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        importer.materialLocation = ModelImporterMaterialLocation.InPrefab;

        // Pre-bind any matching Art/Materials/*.mat via AssetImporter source remap table.
        UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
        for (int i = 0; i < subAssets.Length; i++)
        {
            if (subAssets[i] is Material subMat)
            {
                string cleanName = CleanMaterialName(subMat.name);
                Material resolved = LoadMaterialAsset(cleanName);
                if (resolved != null)
                {
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), subMat.name);
                    importer.AddRemap(id, resolved);
                }
                else if (!missingMats.Contains(cleanName))
                {
                    missingMats.Add(cleanName);
                }
            }
        }

        importer.SaveAndReimport();
    }

    private static void ApplyMaterialAssets(GameObject root, List<string> missingMats)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(includeInactive: true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null) continue;
            r.shadowCastingMode = ShadowCastingMode.On;
            r.receiveShadows = true;

            Material[] mats = r.sharedMaterials;
            bool changed = false;
            for (int m = 0; m < mats.Length; m++)
            {
                Material cur = mats[m];
                if (cur == null) continue;
                string cleanName = CleanMaterialName(cur.name);
                Material replacement = LoadMaterialAsset(cleanName);
                if (replacement != null)
                {
                    if (cur != replacement)
                    {
                        mats[m] = replacement;
                        changed = true;
                    }
                }
                else if (!missingMats.Contains(cleanName))
                {
                    missingMats.Add(cleanName);
                }
            }

            if (changed)
            {
                r.sharedMaterials = mats;
            }
        }
    }

    private static void AttachConfiguredCollider(GameObject root, PropBuildSpec spec)
    {
        if (spec.ColliderKind == PropColliderKind.None)
        {
            return;
        }

        bool hasBounds = TryComputeCombinedBounds(root, out Bounds b);
        Vector3 size = hasBounds ? b.size : Vector3.one * 0.5f;
        Vector3 center = hasBounds ? b.center : Vector3.up * 0.25f;

        if (spec.MinColliderSize.x > 0f) size.x = Mathf.Max(size.x, spec.MinColliderSize.x);
        if (spec.MinColliderSize.y > 0f) size.y = Mathf.Max(size.y, spec.MinColliderSize.y);
        if (spec.MinColliderSize.z > 0f) size.z = Mathf.Max(size.z, spec.MinColliderSize.z);

        if (hasBounds && center.y - (size.y * 0.5f) < 0f)
        {
            center.y = size.y * 0.5f;
        }

        if (spec.ColliderKind == PropColliderKind.SolidCapsule)
        {
            CapsuleCollider cap = root.AddComponent<CapsuleCollider>();
            cap.isTrigger = false;
            cap.direction = 1;
            cap.radius = Mathf.Max(size.x, size.z) * 0.5f;
            cap.height = Mathf.Max(size.y, cap.radius * 2f);
            cap.center = new Vector3(center.x, cap.height * 0.5f, center.z);
        }
        else
        {
            BoxCollider box = root.AddComponent<BoxCollider>();
            box.isTrigger = spec.ColliderKind == PropColliderKind.TriggerBox;
            box.size = size;
            box.center = center;
        }
    }

    private static bool TryComputeCombinedBounds(GameObject root, out Bounds combined)
    {
        combined = default;
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(includeInactive: true);
        bool any = false;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null) continue;
            if (!any)
            {
                combined = renderers[i].bounds;
                any = true;
            }
            else
            {
                combined.Encapsulate(renderers[i].bounds);
            }
        }

        return any;
    }

    private static void StripCollidersAndLights(GameObject root)
    {
        Collider[] cols = root.GetComponentsInChildren<Collider>(includeInactive: true);
        for (int i = 0; i < cols.Length; i++)
        {
            if (cols[i] != null) UnityEngine.Object.DestroyImmediate(cols[i]);
        }

        Light[] lights = root.GetComponentsInChildren<Light>(includeInactive: true);
        for (int i = 0; i < lights.Length; i++)
        {
            if (lights[i] != null) UnityEngine.Object.DestroyImmediate(lights[i]);
        }
    }

    private static Material LoadMaterialAsset(string cleanName)
    {
        if (string.IsNullOrWhiteSpace(cleanName))
        {
            return null;
        }

        return AssetDatabase.LoadAssetAtPath<Material>($"{MatRoot}/{cleanName}.mat");
    }

    private static string CleanMaterialName(string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
        {
            return string.Empty;
        }

        string name = rawName.Replace(" (Instance)", string.Empty).Trim();
        int dotIdx = name.IndexOf('.');
        if (dotIdx > 0)
        {
            name = name.Substring(0, dotIdx).Trim();
        }

        return name;
    }

    private static GameObject SpawnProp(Scene scene, Transform parent, string prefabPath, Vector3 pos, float yaw)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null)
        {
            return null;
        }

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        if (inst.scene != scene)
        {
            SceneManager.MoveGameObjectToScene(inst, scene);
        }

        inst.transform.localPosition = pos;
        inst.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        return inst;
    }

    private static void RenderToPng(Camera cam, int width, int height, string outputPath)
    {
        var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
        try
        {
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(outputPath, tex.EncodeToPNG());
        }
        finally
        {
            cam.targetTexture = null;
            RenderTexture.active = null;
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(tex);
        }
    }

    private static void EnsureFolder(string assetPath)
    {
        if (AssetDatabase.IsValidFolder(assetPath))
        {
            return;
        }

        string parent = Path.GetDirectoryName(assetPath)?.Replace("\\", "/");
        string leaf = Path.GetFileName(assetPath);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
        {
            EnsureFolder(parent);
        }

        if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(leaf))
        {
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
#endif
