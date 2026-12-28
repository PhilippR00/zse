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
    private const string PropsTexRoot = "Assets/_Project/Art/Textures/Props";
    private const string RaiderLootBagMatName = "Mat_Prop_Raider_LootBag";
    private const string RaiderLootBagMatPath = MatRoot + "/" + RaiderLootBagMatName + ".mat";
    private const string RaiderLootBagTexPrefix = PropsTexRoot + "/T_Prop_Raider_LootBag";
    private const string InteractablesRoot = "Assets/_Project/Prefabs/Interactables";
    private const string ResourcesPropsRoot = "Assets/_Project/Resources/Props";
    private const string SourceEnemiesRoot = "Assets/_Project/Prefabs/Enemies";
    private const string ResourcesEnemiesRoot = "Assets/_Project/Resources/Enemies";
    private const string TargetRaiderResourcesPrefabPath = ResourcesEnemiesRoot + "/Raider_Hostile.prefab";
    private const string ShowcaseOutputDir = "Temp/PaketAShowcase";
    private const string LookDevOutputDir = "Temp/RaiderV2LookDev";
    private static readonly string[] RaiderPrefabNames =
    {
        "Raider_Hostile",
        "Raider_Scout",
        "Raider_Breacher",
        "Raider_Marksman",
        "Raider_Leader"
    };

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

        EnsureRaiderLootBagMaterial();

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

        SyncAndVerifyAllRaiderPrefabsToResources();
        EnsureFlashlightConeMaterial();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        if (missingMats.Count > 0)
        {
            throw new Exception(
                $"RaiderOutpostPrefabBuilder: Missing material assets in {MatRoot}: {string.Join(", ", missingMats)}");
        }

        return $"RaiderOutpostPrefabBuilder OK: built {builtProps} prop prefabs (5 Raider interactables + SandbagCluster + JerseyBarrier) and synced all {RaiderPrefabNames.Length} Raider prefabs to {ResourcesEnemiesRoot}.";
    }

    public static string CaptureRaiderV2LookDevScreenshots()
    {
        Directory.CreateDirectory(LookDevOutputDir);

        Scene previewScene = EditorSceneManager.NewPreviewScene();
        RenderTexture prevRt = RenderTexture.active;
        var tempObjects = new List<UnityEngine.Object>();
        try
        {
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "LookDevGround";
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

            GameObject sunGo = new GameObject("LookDevSun");
            SceneManager.MoveGameObjectToScene(sunGo, previewScene);
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(38f, -34f, 0f);

            GameObject fillGo = new GameObject("LookDevFill");
            SceneManager.MoveGameObjectToScene(fillGo, previewScene);
            Light fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.shadows = LightShadows.None;
            fill.color = new Color(0.76f, 0.84f, 0.96f, 1f);
            fill.intensity = 0.65f;
            fillGo.transform.rotation = Quaternion.Euler(22f, 148f, 0f);

            GameObject camGo = new GameObject("LookDevCamera");
            SceneManager.MoveGameObjectToScene(camGo, previewScene);
            Camera cam = camGo.AddComponent<Camera>();
            cam.scene = previewScene;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 120f;
            cam.fieldOfView = 38f;
            cam.clearFlags = CameraClearFlags.SolidColor;

            // --- Group A: 4 V2 Raider Role Prefabs ---
            GameObject raidersRoot = new GameObject("RaiderV2Lineup");
            SceneManager.MoveGameObjectToScene(raidersRoot, previewScene);

            RaiderRole[] roles = { RaiderRole.Scout, RaiderRole.Breacher, RaiderRole.Marksman, RaiderRole.Leader };
            var spawnedRaiders = new GameObject[roles.Length];
            var flashlightObjs = new List<GameObject>(roles.Length);
            for (int i = 0; i < roles.Length; i++)
            {
                string prefabPath = $"{ResourcesEnemiesRoot}/Raider_{roles[i]}.prefab";
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath)
                    ?? AssetDatabase.LoadAssetAtPath<GameObject>($"{SourceEnemiesRoot}/Raider_{roles[i]}.prefab")
                    ?? AssetDatabase.LoadAssetAtPath<GameObject>(TargetRaiderResourcesPrefabPath);
                if (prefab == null) continue;

                float x = (i - 1.5f) * 1.30f;
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, raidersRoot.transform);
                inst.name = $"Preview_Raider_{roles[i]}";
                inst.transform.localPosition = new Vector3(x, 0f, 0f);
                inst.transform.localRotation = Quaternion.identity;
                UnityEngine.AI.NavMeshAgent ag = inst.GetComponent<UnityEngine.AI.NavMeshAgent>();
                if (ag != null) ag.enabled = false;
                AttachPreviewWeapon(inst, roles[i]);
                spawnedRaiders[i] = inst;
            }

            // 01: Day lineup
            SetDayLighting(sun, fill, cam);
            cam.transform.position = new Vector3(0.0f, 1.45f, 6.2f);
            cam.transform.LookAt(new Vector3(0.0f, 0.96f, 0.0f));
            RenderToPng(cam, 1280, 720, Path.Combine(LookDevOutputDir, "01_raiders_day_lineup.png"));

            // 02: Night flashlights anchored directly at Anchor_Flashlight
            SetNightLighting(sun, fill, cam);
            for (int i = 0; i < spawnedRaiders.Length; i++)
            {
                if (spawnedRaiders[i] != null)
                {
                    GameObject fl = AttachPreviewFlashlight(spawnedRaiders[i], tempObjects);
                    if (fl != null) flashlightObjs.Add(fl);
                }
            }

            cam.transform.position = new Vector3(-5.2f, 2.35f, 5.4f);
            cam.transform.LookAt(new Vector3(0.0f, 1.0f, 1.85f));
            RenderToPng(cam, 1280, 720, Path.Combine(LookDevOutputDir, "02_raiders_night_flashlights.png"));

            // 02b: Night near-front check proving zero black aperture ring even head-on down Leader's beam
            cam.transform.position = new Vector3(2.15f, 1.80f, 4.4f);
            cam.transform.LookAt(new Vector3(0.6f, 1.25f, 0.0f));
            RenderToPng(cam, 1280, 720, Path.Combine(LookDevOutputDir, "02b_raiders_night_front.png"));

            for (int i = 0; i < flashlightObjs.Count; i++)
            {
                if (flashlightObjs[i] != null) flashlightObjs[i].SetActive(false);
            }

            // 03: Leader close-up (Day)
            SetDayLighting(sun, fill, cam);
            if (spawnedRaiders[3] != null)
            {
                Vector3 lp = spawnedRaiders[3].transform.position;
                cam.transform.position = lp + new Vector3(0.65f, 1.56f, 2.05f);
                cam.transform.LookAt(lp + new Vector3(0f, 1.38f, 0f));
                RenderToPng(cam, 1280, 720, Path.Combine(LookDevOutputDir, "03_raider_leader_closeup.png"));
            }

            // 04: Breacher + Scout close-up (Day)
            if (spawnedRaiders[0] != null && spawnedRaiders[1] != null)
            {
                Vector3 mid = (spawnedRaiders[0].transform.position + spawnedRaiders[1].transform.position) * 0.5f;
                cam.transform.position = mid + new Vector3(0.20f, 1.48f, 2.65f);
                cam.transform.LookAt(mid + new Vector3(0f, 1.24f, 0f));
                RenderToPng(cam, 1280, 720, Path.Combine(LookDevOutputDir, "04_raider_breacher_scout_closeup.png"));
            }

            // 05: Marksman 3/4 rear close-up (Day)
            if (spawnedRaiders[2] != null)
            {
                Vector3 mp = spawnedRaiders[2].transform.position;
                cam.transform.position = mp + new Vector3(1.55f, 1.50f, -2.05f);
                cam.transform.LookAt(mp + new Vector3(0f, 1.20f, 0f));
                RenderToPng(cam, 1280, 720, Path.Combine(LookDevOutputDir, "05_raider_marksman_back_closeup.png"));
            }

            // --- Group B: Outpost Chest Closed vs Open + Key + LootBag ---
            raidersRoot.SetActive(false);
            GameObject chestGroup = new GameObject("ChestComparisonGroup");
            SceneManager.MoveGameObjectToScene(chestGroup, previewScene);

            GameObject chestClosed = SpawnProp(previewScene, chestGroup.transform, $"{ResourcesPropsRoot}/Prop_Raider_OutpostChest.prefab", new Vector3(-0.95f, 0f, 0f), 14f);
            GameObject chestOpen = SpawnProp(previewScene, chestGroup.transform, $"{ResourcesPropsRoot}/Prop_Raider_OutpostChest.prefab", new Vector3(0.95f, 0f, 0f), -14f);
            if (chestOpen != null)
            {
                Transform lid = FindChildIgnoreCase(chestOpen.transform, "ChestLid");
                if (lid != null) lid.localRotation *= Quaternion.Euler(-58f, 0f, 0f);
                Transform padlock = FindChildIgnoreCase(chestOpen.transform, "ChestPadlock");
                if (padlock != null) padlock.gameObject.SetActive(false);
            }

            if (chestClosed != null)
            {
                Transform padlock = FindChildIgnoreCase(chestClosed.transform, "ChestPadlock");
                if (padlock != null) padlock.gameObject.SetActive(true);
            }

            SpawnProp(previewScene, chestGroup.transform, $"{ResourcesPropsRoot}/Prop_Raider_LootBag.prefab", new Vector3(0.32f, 0f, 0.92f), 28f);
            GameObject keyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Resources/Items/World/Item_Key_RaiderOutpost.prefab")
                ?? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Art/Models/Items/Item_Key_RaiderOutpost.fbx");
            if (keyPrefab != null)
            {
                GameObject keyInst = (GameObject)PrefabUtility.InstantiatePrefab(keyPrefab, chestGroup.transform);
                keyInst.transform.localPosition = new Vector3(-0.32f, 0.005f, 0.88f);
                keyInst.transform.localRotation = Quaternion.Euler(0f, 34f, 0f);
            }

            cam.transform.position = new Vector3(0.0f, 1.48f, 3.35f);
            cam.transform.LookAt(new Vector3(0.0f, 0.34f, 0.15f));
            RenderToPng(cam, 1280, 720, Path.Combine(LookDevOutputDir, "06_outpost_chest_closed_vs_open.png"));

            // --- Group C: All 5 Prop_Raider_* + SandbagCluster + JerseyBarrier (Day) ---
            chestGroup.SetActive(false);
            GameObject propsGroup = new GameObject("OutpostPropsLineup");
            SceneManager.MoveGameObjectToScene(propsGroup, previewScene);

            SpawnProp(previewScene, propsGroup.transform, $"{ResourcesPropsRoot}/Prop_SandbagCluster.prefab", new Vector3(-2.3f, 0f, 1.1f), 14f);
            SpawnProp(previewScene, propsGroup.transform, $"{ResourcesPropsRoot}/Prop_JerseyBarrier.prefab", new Vector3(0.1f, 0f, 2.3f), -4f);
            SpawnProp(previewScene, propsGroup.transform, $"{ResourcesPropsRoot}/Prop_Raider_Banner.prefab", new Vector3(-2.7f, 0f, -0.7f), 18f);
            SpawnProp(previewScene, propsGroup.transform, $"{ResourcesPropsRoot}/Prop_Raider_OutpostChest.prefab", new Vector3(0.0f, 0f, -0.5f), 0f);
            SpawnProp(previewScene, propsGroup.transform, $"{ResourcesPropsRoot}/Prop_Raider_BurnBarrel.prefab", new Vector3(2.2f, 0f, 0.2f), 0f);
            SpawnProp(previewScene, propsGroup.transform, $"{ResourcesPropsRoot}/Prop_Raider_TripwireCan.prefab", new Vector3(1.5f, 0f, 3.0f), -18f);
            SpawnProp(previewScene, propsGroup.transform, $"{ResourcesPropsRoot}/Prop_Raider_LootBag.prefab", new Vector3(-0.9f, 0f, 1.4f), 32f);

            cam.transform.position = new Vector3(0.6f, 2.35f, 6.8f);
            cam.transform.LookAt(new Vector3(0.0f, 0.65f, 0.2f));
            RenderToPng(cam, 1280, 720, Path.Combine(LookDevOutputDir, "07_outpost_props_group.png"));

            return $"RaiderOutpostPrefabBuilder LookDev DONE: 8 PNGs written to {LookDevOutputDir}";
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
            var spawnedRaiders = new List<GameObject>(4);
            var flashlightObjs = new List<GameObject>(4);
            for (int i = 0; i < roles.Length; i++)
            {
                GameObject raiderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ResourcesEnemiesRoot}/Raider_{roles[i]}.prefab")
                    ?? AssetDatabase.LoadAssetAtPath<GameObject>(TargetRaiderResourcesPrefabPath);
                if (raiderPrefab == null) continue;

                float x = (i - 1.5f) * 1.45f;
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(raiderPrefab, raidersRoot.transform);
                inst.transform.localPosition = new Vector3(x, 0f, 0f);
                inst.transform.localRotation = Quaternion.Euler(0f, 0f, 0f);
                UnityEngine.AI.NavMeshAgent ag = inst.GetComponent<UnityEngine.AI.NavMeshAgent>();
                if (ag != null) ag.enabled = false;
                AttachPreviewWeapon(inst, roles[i]);
                spawnedRaiders.Add(inst);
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
                GameObject fl = AttachPreviewFlashlight(spawnedRaiders[i], tempObjects);
                if (fl != null) flashlightObjs.Add(fl);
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
            if (string.Equals(spec.Name, "Prop_Raider_LootBag", StringComparison.Ordinal))
            {
                Material lootBagMat = AssetDatabase.LoadAssetAtPath<Material>(RaiderLootBagMatPath);
                if (lootBagMat != null)
                {
                    Renderer[] bagRenderers = root.GetComponentsInChildren<Renderer>(includeInactive: true);
                    for (int ri = 0; ri < bagRenderers.Length; ri++)
                    {
                        Renderer br = bagRenderers[ri];
                        if (br == null) continue;
                        Material[] slots = br.sharedMaterials;
                        for (int si = 0; si < slots.Length; si++)
                        {
                            slots[si] = lootBagMat;
                        }

                        br.sharedMaterials = slots;
                    }
                }
            }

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

    private static void SyncAndVerifyAllRaiderPrefabsToResources()
    {
        var missing = new List<string>();
        for (int i = 0; i < RaiderPrefabNames.Length; i++)
        {
            string name = RaiderPrefabNames[i];
            string srcPath = $"{SourceEnemiesRoot}/{name}.prefab";
            string dstPath = $"{ResourcesEnemiesRoot}/{name}.prefab";

            if (File.Exists(srcPath))
            {
                if (AssetDatabase.LoadAssetAtPath<GameObject>(dstPath) != null)
                {
                    AssetDatabase.DeleteAsset(dstPath);
                }

                if (!AssetDatabase.CopyAsset(srcPath, dstPath))
                {
                    throw new Exception($"RaiderOutpostPrefabBuilder: Failed to copy {srcPath} -> {dstPath}");
                }
            }
            else if (AssetDatabase.LoadAssetAtPath<GameObject>(dstPath) == null)
            {
                missing.Add(srcPath);
            }
        }

        if (missing.Count > 0)
        {
            throw new Exception($"RaiderOutpostPrefabBuilder: Missing Raider prefabs (run CharacterOverhaulBuilder.BuildRaiderV2RolesAndPrefabs first): {string.Join(", ", missing)}");
        }
    }

    private static void SetDayLighting(Light sun, Light fill, Camera cam)
    {
        sun.color = new Color(1.0f, 0.94f, 0.85f, 1f);
        sun.intensity = 2.0f;
        fill.intensity = 0.65f;
        cam.backgroundColor = new Color(0.56f, 0.62f, 0.68f, 1f);
    }

    private static void SetNightLighting(Light sun, Light fill, Camera cam)
    {
        sun.color = new Color(0.28f, 0.36f, 0.58f, 1f);
        sun.intensity = 0.18f;
        fill.intensity = 0.16f;
        cam.backgroundColor = new Color(0.03f, 0.05f, 0.09f, 1f);
    }

    private static void AttachPreviewWeapon(GameObject raiderGo, RaiderRole role)
    {
        if (raiderGo == null) return;
        string resPath = role switch
        {
            RaiderRole.Breacher => "Weapons/World/WP_Shotgun12g_World",
            RaiderRole.Marksman => "Weapons/World/WP_DmrSks_World",
            RaiderRole.Leader => "Weapons/World/WP_Carbine556_World",
            _ => "Weapons/World/WP_Smg9mm_World"
        };

        GameObject wepPrefab = Resources.Load<GameObject>(resPath);
        if (wepPrefab == null) return;

        Transform handAnchor = FindChildIgnoreCase(raiderGo.transform, "Anchor_Hand_R");
        if (handAnchor == null)
        {
            Animator anim = raiderGo.GetComponentInChildren<Animator>(includeInactive: true);
            if (anim != null && anim.isHuman) handAnchor = anim.GetBoneTransform(HumanBodyBones.RightHand);
        }

        if (handAnchor == null) return;

        GameObject wep = (GameObject)PrefabUtility.InstantiatePrefab(wepPrefab, handAnchor);
        wep.name = $"PreviewWeapon_{role}";
        wep.transform.localPosition = new Vector3(0.02f, 0.02f, 0.08f);
        wep.transform.localRotation = Quaternion.identity;
        wep.transform.localScale = Vector3.one;
        StripCollidersAndLights(wep);
    }

    private static GameObject AttachPreviewFlashlight(GameObject raiderGo, List<UnityEngine.Object> tempObjects)
    {
        if (raiderGo == null) return null;
        Transform anchor = FindChildIgnoreCase(raiderGo.transform, "Anchor_Flashlight");
        var rig = new GameObject("PreviewFlashlightRig");
        if (anchor != null)
        {
            rig.transform.SetParent(anchor, worldPositionStays: false);
            rig.transform.localPosition = Vector3.zero;
        }
        else
        {
            rig.transform.SetParent(raiderGo.transform, worldPositionStays: false);
            rig.transform.localPosition = new Vector3(0.18f, 1.32f, 0.36f);
        }

        rig.transform.localRotation = Quaternion.identity;
        rig.transform.localScale = Vector3.one;

        var spotGo = new GameObject("Spot");
        spotGo.transform.SetParent(rig.transform, false);
        Light spot = spotGo.AddComponent<Light>();
        spot.type = LightType.Spot;
        spot.shadows = LightShadows.None;
        spot.color = new Color(1.0f, 0.902f, 0.722f, 1f);
        spot.range = 20f;
        spot.spotAngle = 42f;
        spot.intensity = 18f;

        Material coneMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Resources/VFX/Mat_Raider_FlashlightCone.mat");
        if (coneMat == null)
        {
            Shader coneShader = Shader.Find("ZSE/FlashlightCone") ?? Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            if (coneShader != null)
            {
                coneMat = new Material(coneShader);
                if (coneShader.name == "Universal Render Pipeline/Particles/Unlit")
                {
                    coneMat.SetColor("_BaseColor", new Color(1.0f, 0.92f, 0.76f, 1.0f));
                    if (coneMat.HasProperty("_Surface")) coneMat.SetFloat("_Surface", 1f);
                    if (coneMat.HasProperty("_Blend")) coneMat.SetFloat("_Blend", 2f);
                    if (coneMat.HasProperty("_SrcBlend")) coneMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    if (coneMat.HasProperty("_DstBlend")) coneMat.SetInt("_DstBlend", (int)BlendMode.One);
                    if (coneMat.HasProperty("_ZWrite")) coneMat.SetInt("_ZWrite", 0);
                    if (coneMat.HasProperty("_Cull")) coneMat.SetInt("_Cull", 0);
                    coneMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    coneMat.renderQueue = 3000;
                }

                tempObjects.Add(coneMat);
            }
        }

        if (coneMat != null)
        {
            Mesh coneMesh = RaiderEnemyController.BuildFlashlightConeMesh(length: 6.2f, startRadius: 0.014f, endRadius: 0.85f, segments: 28, rings: 8);
            tempObjects.Add(coneMesh);

            var coneGo = new GameObject("Cone");
            coneGo.transform.SetParent(rig.transform, false);
            coneGo.AddComponent<MeshFilter>().sharedMesh = coneMesh;
            MeshRenderer mr = coneGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = coneMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        return rig;
    }

    private static void EnsureFlashlightConeMaterial()
    {
        const string folder = "Assets/_Project/Resources/VFX";
        const string matPath = folder + "/Mat_Raider_FlashlightCone.mat";
        EnsureFolder(folder);
        Shader shader = Shader.Find("ZSE/FlashlightCone");
        if (shader == null)
        {
            throw new Exception("RaiderOutpostPrefabBuilder: Shader 'ZSE/FlashlightCone' not found!");
        }

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (mat.shader != shader)
        {
            mat.shader = shader;
        }

        mat.SetColor("_BaseColor", new Color(1.0f, 0.92f, 0.76f, 1.0f));
        mat.SetFloat("_Intensity", 0.14f);
        mat.SetFloat("_EdgeSoftness", 2.0f);
        mat.SetFloat("_FarFalloff", 2.2f);
        mat.SetFloat("_NearFade", 0.045f);
        mat.SetFloat("_CameraFadeNear", 0.35f);
        mat.SetFloat("_CameraFadeFar", 1.6f);
        EditorUtility.SetDirty(mat);
    }

    public static string EnsureRaiderLootBagMaterial()
    {
        EnsureFolder(MatRoot);
        EnsureFolder(PropsTexRoot);

        string albedoPath = RaiderLootBagTexPrefix + "_Albedo.png";
        string normalPath = RaiderLootBagTexPrefix + "_Normal.png";
        string msPath = RaiderLootBagTexPrefix + "_MetallicSmoothness.png";

        ConfigureLootBagTextureImporter(albedoPath, srgb: true, isNormalMap: false);
        ConfigureLootBagTextureImporter(normalPath, srgb: false, isNormalMap: true);
        ConfigureLootBagTextureImporter(msPath, srgb: false, isNormalMap: false);

        Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
        Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
        Texture2D ms = AssetDatabase.LoadAssetAtPath<Texture2D>(msPath);
        if (albedo == null || normal == null || ms == null)
        {
            throw new Exception(
                $"RaiderOutpostPrefabBuilder: Missing Raider LootBag PBR textures under {PropsTexRoot} " +
                "(run Tools/Blender/generate_raider_lootbag_textures.py).");
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            throw new Exception("RaiderOutpostPrefabBuilder: Shader 'Universal Render Pipeline/Lit' not found!");
        }

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(RaiderLootBagMatPath);
        if (mat == null)
        {
            mat = new Material(urpLit);
            AssetDatabase.CreateAsset(mat, RaiderLootBagMatPath);
        }
        else if (mat.shader != urpLit)
        {
            mat.shader = urpLit;
        }

        mat.name = RaiderLootBagMatName;
        mat.SetTexture("_BaseMap", albedo);
        mat.SetTexture("_MainTex", albedo);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetColor("_Color", Color.white);
        mat.SetTexture("_BumpMap", normal);
        mat.SetFloat("_BumpScale", 0.9f);
        mat.SetTexture("_MetallicGlossMap", ms);
        mat.SetFloat("_Metallic", 1.0f);
        mat.SetFloat("_Smoothness", 1.0f);
        mat.SetFloat("_SmoothnessTextureChannel", 0.0f);
        mat.EnableKeyword("_NORMALMAP");
        mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return $"EnsureRaiderLootBagMaterial OK: {RaiderLootBagMatPath}";
    }

    private static void ConfigureLootBagTextureImporter(string assetPath, bool srgb, bool isNormalMap)
    {
        if (!File.Exists(assetPath))
        {
            return;
        }

        var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null)
        {
            return;
        }

        bool dirty = false;
        TextureImporterType desiredType = isNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (importer.textureType != desiredType) { importer.textureType = desiredType; dirty = true; }
        if (importer.sRGBTexture != srgb) { importer.sRGBTexture = srgb; dirty = true; }
        if (importer.alphaIsTransparency) { importer.alphaIsTransparency = false; dirty = true; }
        if (importer.maxTextureSize != 2048) { importer.maxTextureSize = 2048; dirty = true; }
        if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; dirty = true; }
        if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
        if (importer.anisoLevel < 4) { importer.anisoLevel = 4; dirty = true; }
        if (dirty)
        {
            importer.SaveAndReimport();
        }
    }

    private static Transform FindChildIgnoreCase(Transform root, string exactName)
    {
        if (root == null) return null;
        Transform[] all = root.GetComponentsInChildren<Transform>(includeInactive: true);
        for (int i = 0; i < all.Length; i++)
        {
            if (string.Equals(all[i].name, exactName, StringComparison.OrdinalIgnoreCase))
            {
                return all[i];
            }
        }

        return null;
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

        // For Prop_Raider_OutpostChest, fit the solid BoxCollider strictly to ChestBase so opening ChestLid never blocks the player.
        GameObject boundsTarget = root;
        if (string.Equals(spec.Name, "Prop_Raider_OutpostChest", StringComparison.Ordinal))
        {
            Transform chestBase = FindChildIgnoreCase(root.transform, "ChestBase");
            if (chestBase != null)
            {
                boundsTarget = chestBase.gameObject;
            }
        }

        bool hasBounds = TryComputeCombinedBounds(boundsTarget, out Bounds b);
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
