using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using ZSE.Game.Runtime;

public static class CharacterOverhaulBuilder
{
    private const string CharTexRoot = "Assets/_Project/Art/Textures/Characters";
    private const string CharMatRoot = "Assets/_Project/Art/Materials/Characters";
    private const string AnimRoot = "Assets/_Project/Art/Animations";
    private const string CharModelRoot = "Assets/_Project/Art/Models/CharactersAndWeapons";
    private const string SurvivorFbxPath = CharModelRoot + "/Char_Survivor_Hub.fbx";
    private const string SurvivorControllerPath = AnimRoot + "/AC_Survivor_Hub.controller";
    private const string HubBunkerScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";

    public static string BuildPhase2A()
    {
        EnsureFolder(CharTexRoot);
        EnsureFolder(CharMatRoot);
        EnsureFolder(AnimRoot);

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        ConfigureCharacterTextureImporters();
        Dictionary<string, Material> charMats = CreateOrUpdateSurvivorMaterials();
        ConfigureSurvivorFbxImport(charMats);
        AnimatorController survivorController = CreateOrUpdateSurvivorAnimatorController();
        UpdateHubBunkerSceneSurvivor(charMats, survivorController);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        return $"CharacterOverhaulBuilder Phase 2A OK: {charMats.Count} Mat_Char_* URP PBR materials created, Char_Survivor_Hub.fbx configured as valid Unity Humanoid Avatar + Idle_Alert, AC_Survivor_Hub.controller built, and Hub_Bunker.unity updated.";
    }

    private static void ConfigureCharacterTextureImporters()
    {
        if (!AssetDatabase.IsValidFolder(CharTexRoot))
        {
            return;
        }

        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { CharTexRoot });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) continue;

            string fileName = Path.GetFileNameWithoutExtension(path);
            bool isSkinHero = fileName.StartsWith("T_Char_Survivor_Skin", StringComparison.OrdinalIgnoreCase);
            bool isEye = fileName.StartsWith("T_Char_Eye_", StringComparison.OrdinalIgnoreCase);
            TextureWrapMode desiredWrap = (isSkinHero || isEye) ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            int desiredMaxSize = isSkinHero ? 2048 : (isEye ? 512 : 1024);
            bool dirty = false;

            if (fileName.EndsWith("_Normal", StringComparison.OrdinalIgnoreCase))
            {
                if (importer.textureType != TextureImporterType.NormalMap) { importer.textureType = TextureImporterType.NormalMap; dirty = true; }
                if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
                if (importer.anisoLevel != 8) { importer.anisoLevel = 8; dirty = true; }
            }
            else if (fileName.EndsWith("_MetallicSmoothness", StringComparison.OrdinalIgnoreCase) ||
                     fileName.EndsWith("_AO", StringComparison.OrdinalIgnoreCase))
            {
                if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
                if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
            }
            else
            {
                if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                if (!importer.sRGBTexture) { importer.sRGBTexture = true; dirty = true; }
                if (importer.anisoLevel != 8) { importer.anisoLevel = 8; dirty = true; }
            }

            if (importer.wrapMode != desiredWrap) { importer.wrapMode = desiredWrap; dirty = true; }
            if (importer.maxTextureSize != desiredMaxSize) { importer.maxTextureSize = desiredMaxSize; dirty = true; }

            if (dirty)
            {
                importer.SaveAndReimport();
            }
        }
    }

    private static Dictionary<string, Material> CreateOrUpdateSurvivorMaterials()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) throw new Exception("URP Lit shader not found.");

        var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

        // Calibrated for URP Linear HDR + ACES Tonemapping in moody Bunker lighting (natural weathered skin, no pale blow-out)
        dict["Mat_Char_Survivor_Skin"] = BuildCharLit(
            "Mat_Char_Survivor_Skin", urpLit, "T_Char_Survivor_Skin",
            new Color(0.82f, 0.75f, 0.70f, 1f), metallic: 0.0f, smoothness: 0.16f, bumpScale: 0.28f, Vector2.one, occlusionStrength: 0.45f);

        dict["Mat_Char_Survivor_Eye"] = BuildCharLit(
            "Mat_Char_Survivor_Eye", urpLit, "T_Char_Eye_Viktor",
            Color.white, metallic: 0.0f, smoothness: 0.90f, bumpScale: 0.0f, Vector2.one, occlusionStrength: 0.0f);

        dict["Mat_Char_Survivor_Jacket"] = BuildCharLit(
            "Mat_Char_Survivor_Jacket", urpLit, "T_Char_WaxedCanvas_Olive",
            new Color(0.86f, 0.88f, 0.80f, 1f), metallic: 0.0f, smoothness: 0.24f, bumpScale: 0.75f, new Vector2(2.4f, 2.4f), occlusionStrength: 0.65f);

        dict["Mat_Char_Survivor_Collar"] = BuildCharLit(
            "Mat_Char_Survivor_Collar", urpLit, "T_Char_WaxedCanvas_Olive",
            new Color(0.66f, 0.60f, 0.50f, 1f), metallic: 0.0f, smoothness: 0.20f, bumpScale: 0.70f, new Vector2(2.8f, 2.8f), occlusionStrength: 0.65f);

        dict["Mat_Char_Survivor_Pants"] = BuildCharLit(
            "Mat_Char_Survivor_Pants", urpLit, "T_Char_RipstopCargo_Slate",
            new Color(0.84f, 0.86f, 0.88f, 1f), metallic: 0.0f, smoothness: 0.20f, bumpScale: 0.70f, new Vector2(2.6f, 2.6f), occlusionStrength: 0.60f);

        dict["Mat_Char_Survivor_Rig"] = BuildCharLit(
            "Mat_Char_Survivor_Rig", urpLit, "T_Char_CorduraNylon_Slate",
            new Color(0.76f, 0.79f, 0.82f, 1f), metallic: 0.04f, smoothness: 0.28f, bumpScale: 0.78f, new Vector2(3.0f, 3.0f), occlusionStrength: 0.64f);

        dict["Mat_Char_Survivor_Pouch"] = BuildCharLit(
            "Mat_Char_Survivor_Pouch", urpLit, "T_Char_WaxedCanvas_Olive",
            new Color(0.94f, 0.92f, 0.82f, 1f), metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.72f, new Vector2(2.8f, 2.8f), occlusionStrength: 0.68f);

        dict["Mat_Char_Survivor_PackLeather"] = BuildCharLit(
            "Mat_Char_Survivor_PackLeather", urpLit, "T_Char_WornLeather_Rust",
            new Color(0.84f, 0.76f, 0.70f, 1f), metallic: 0.02f, smoothness: 0.34f, bumpScale: 0.72f, new Vector2(2.2f, 2.2f), occlusionStrength: 0.68f);

        dict["Mat_Char_Survivor_BootLeather"] = BuildCharLit(
            "Mat_Char_Survivor_BootLeather", urpLit, "T_Char_WornLeather_Rust",
            new Color(0.56f, 0.51f, 0.47f, 1f), metallic: 0.02f, smoothness: 0.36f, bumpScale: 0.68f, new Vector2(2.6f, 2.6f), occlusionStrength: 0.60f);

        dict["Mat_Char_Survivor_Rubber"] = BuildCharLit(
            "Mat_Char_Survivor_Rubber", urpLit, "T_Char_CorduraNylon_Slate",
            new Color(0.56f, 0.56f, 0.55f, 1f), metallic: 0.02f, smoothness: 0.20f, bumpScale: 0.55f, new Vector2(3.2f, 3.2f), occlusionStrength: 0.60f);

        dict["Mat_Char_Survivor_KnitWool"] = BuildCharLit(
            "Mat_Char_Survivor_KnitWool", urpLit, "T_Char_KnitWool_Charcoal",
            new Color(0.74f, 0.76f, 0.79f, 1f), metallic: 0.0f, smoothness: 0.14f, bumpScale: 0.88f, new Vector2(2.8f, 2.8f), occlusionStrength: 0.65f);

        dict["Mat_Char_Gunmetal"] = BuildCharLit(
            "Mat_Char_Gunmetal", urpLit, "T_Char_CorduraNylon_Slate",
            new Color(0.56f, 0.60f, 0.64f, 1f), metallic: 0.78f, smoothness: 0.58f, bumpScale: 0.28f, new Vector2(3.0f, 3.0f), occlusionStrength: 0.55f);

        dict["Mat_Char_BrassAmber"] = BuildCharSolid(
            "Mat_Char_BrassAmber", urpLit, new Color(0.72f, 0.54f, 0.22f, 1f), metallic: 0.72f, smoothness: 0.56f);

        dict["Mat_Char_QuarantineAmber"] = BuildCharLit(
            "Mat_Char_QuarantineAmber", urpLit, "T_Char_WaxedCanvas_Olive",
            ZseArtPalette.QuarantineAmber, metallic: 0.0f, smoothness: 0.32f, bumpScale: 0.40f, new Vector2(2.0f, 2.0f), occlusionStrength: 0.50f);

        dict["Mat_Char_LampEmissive"] = BuildCharEmissive(
            "Mat_Char_LampEmissive", urpLit, ZseArtPalette.StreetLampWarm, ZseArtPalette.StreetLampWarm * 2.6f);

        dict["Mat_Char_CrowbarRed"] = BuildCharSolid(
            "Mat_Char_CrowbarRed", urpLit, new Color(0.50f, 0.14f, 0.12f, 1f), metallic: 0.34f, smoothness: 0.46f);

        AssetDatabase.SaveAssets();
        return dict;
    }

    private static void ConfigureSurvivorFbxImport(Dictionary<string, Material> charMats)
    {
        var importer = AssetImporter.GetAtPath(SurvivorFbxPath) as ModelImporter;
        if (importer == null)
        {
            throw new Exception($"ModelImporter not found for {SurvivorFbxPath}");
        }

        importer.animationType = ModelImporterAnimationType.Human;
        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        importer.skinWeights = ModelImporterSkinWeights.Standard;
        importer.importAnimation = true;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        importer.materialLocation = ModelImporterMaterialLocation.InPrefab;

        // Remap every Mat_Char_* slot directly onto our dedicated URP PBR character materials!
        foreach (KeyValuePair<string, Material> kvp in charMats)
        {
            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kvp.Key);
            importer.AddRemap(id, kvp.Value);
        }

        importer.SaveAndReimport();

        // Configure Idle_Alert animation clip loop settings
        ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
        if (clips != null && clips.Length > 0)
        {
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i].name.IndexOf("Idle_Alert", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    clips[i].name = "Idle_Alert";
                    clips[i].loopTime = true;
                    clips[i].loopPose = true;
                    clips[i].lockRootRotation = true;
                    clips[i].lockRootHeightY = true;
                    clips[i].lockRootPositionXZ = true;
                    clips[i].keepOriginalOrientation = true;
                    clips[i].keepOriginalPositionY = true;
                    clips[i].keepOriginalPositionXZ = true;
                }
            }

            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }

        // Verify Unity generated a 100% valid Humanoid Avatar!
        Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(SurvivorFbxPath).OfType<Avatar>().FirstOrDefault();
        if (avatar == null || !avatar.isValid || !avatar.isHuman)
        {
            throw new Exception($"Invalid Humanoid Avatar on {SurvivorFbxPath} (avatar={avatar}, isValid={avatar?.isValid}, isHuman={avatar?.isHuman}).");
        }
    }

    private static AnimatorController CreateOrUpdateSurvivorAnimatorController()
    {
        AnimationClip idleClip = AssetDatabase.LoadAllAssetsAtPath(SurvivorFbxPath)
            .OfType<AnimationClip>()
            .FirstOrDefault(c => !c.name.StartsWith("__preview__", StringComparison.OrdinalIgnoreCase));

        if (idleClip == null)
        {
            throw new Exception($"No AnimationClip found inside {SurvivorFbxPath}.");
        }

        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(SurvivorControllerPath) != null)
        {
            AssetDatabase.DeleteAsset(SurvivorControllerPath);
        }

        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(SurvivorControllerPath);
        AnimatorStateMachine sm = controller.layers[0].stateMachine;
        AnimatorState idleState = sm.AddState("Idle_Alert");
        idleState.motion = idleClip;
        sm.defaultState = idleState;

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return controller;
    }

    private static void UpdateHubBunkerSceneSurvivor(Dictionary<string, Material> charMats, AnimatorController survivorController)
    {
        EditorSceneManager.OpenScene(HubBunkerScenePath, OpenSceneMode.Single);

        GameObject envRoot = GameObject.Find("BunkerDiorama");
        if (envRoot == null) throw new Exception("BunkerDiorama not found in Hub_Bunker.unity");

        Transform oldSurvivor = envRoot.transform.Find("HubSurvivorHero");
        if (oldSurvivor != null)
        {
            UnityEngine.Object.DestroyImmediate(oldSurvivor.gameObject);
        }

        GameObject survivorFbx = AssetDatabase.LoadAssetAtPath<GameObject>(SurvivorFbxPath);
        if (survivorFbx == null) throw new Exception($"Missing {SurvivorFbxPath}");

        GameObject survivorInst = (GameObject)PrefabUtility.InstantiatePrefab(survivorFbx, envRoot.transform);
        survivorInst.name = "HubSurvivorHero";
        survivorInst.transform.position = new Vector3(0.0f, 0.0f, 0.0f);
        // Native +Z forward FBX -> Y=158 deg shows Viktor 3/4 toward the -Z Hub camera (highlighting holster, rig & pack!)
        survivorInst.transform.rotation = Quaternion.Euler(0f, 158f, 0f);
        survivorInst.transform.localScale = Vector3.one;

        // Guarantee every SkinnedMeshRenderer & MeshRenderer carries our calibrated Mat_Char_* URP Lit materials
        foreach (Renderer r in survivorInst.GetComponentsInChildren<Renderer>(true))
        {
            Material[] mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                string key = mats[i] != null ? mats[i].name.Split('.')[0].Trim() : string.Empty;
                if (charMats.TryGetValue(key, out Material replacement) && mats[i] != replacement)
                {
                    mats[i] = replacement;
                    changed = true;
                }
            }
            if (changed) r.sharedMaterials = mats;
        }

        Animator anim = survivorInst.GetComponent<Animator>() ?? survivorInst.GetComponentInChildren<Animator>(true);
        if (anim == null) anim = survivorInst.AddComponent<Animator>();
        Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(SurvivorFbxPath).OfType<Avatar>().FirstOrDefault();
        anim.avatar = avatar;
        anim.runtimeAnimatorController = survivorController;
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        SurvivorAppearanceRig appearance = survivorInst.GetComponent<SurvivorAppearanceRig>() ?? survivorInst.AddComponent<SurvivorAppearanceRig>();
        appearance.AutoResolveReferencesIfNeeded();
        EditorUtility.SetDirty(appearance);

        // Tune Hub fill lights so Viktor's face, dark cargo pants, knee pads & laced boots read crisply without blown-out skin or crushed blacks
        UpdateLight("Light_SurvivorFillFront", new Vector3(0.82f, 1.65f, -1.78f), 2.4f, 5.8f, new Color(0.96f, 0.93f, 0.90f, 1f));
        UpdateLight("Light_SurvivorLowerFill", new Vector3(-0.35f, 0.56f, -1.80f), 6.0f, 5.2f, new Color(0.85f, 0.90f, 0.98f, 1f));

        // Wire HubBunkerSceneController references & clean full-body framing for AUSRÜSTUNG / CHARAKTER tabs
        HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
        if (sceneCtrl != null)
        {
            var ctrlSo = new SerializedObject(sceneCtrl);
            ctrlSo.FindProperty("_survivorRoot").objectReferenceValue = survivorInst.transform;
            ctrlSo.FindProperty("_survivorAppearance").objectReferenceValue = appearance;

            SerializedProperty loadoutPose = ctrlSo.FindProperty("_loadoutSurvivorPose");
            if (loadoutPose != null)
            {
                loadoutPose.FindPropertyRelative("Position").vector3Value = new Vector3(0.0f, 1.18f, -3.45f);
                loadoutPose.FindPropertyRelative("LookTarget").vector3Value = new Vector3(0.0f, 0.95f, 0.0f);
                loadoutPose.FindPropertyRelative("FieldOfView").floatValue = 40f;
            }
            ctrlSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(sceneCtrl);
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
    }

    private static void UpdateLight(string lightName, Vector3 localPos, float intensity, float range, Color? color = null)
    {
        GameObject go = GameObject.Find(lightName);
        if (go == null) return;
        go.transform.localPosition = localPos;
        Light l = go.GetComponent<Light>();
        if (l != null)
        {
            l.intensity = intensity;
            l.range = range;
            if (color.HasValue) l.color = color.Value;
            EditorUtility.SetDirty(l);
        }
    }

    private static Material BuildCharLit(
        string matName,
        Shader shader,
        string texPrefix,
        Color tint,
        float metallic,
        float smoothness,
        float bumpScale,
        Vector2 tiling,
        float occlusionStrength)
    {
        Material mat = LoadOrCreateMaterial(matName, shader);
        mat.SetColor("_BaseColor", tint);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_BumpScale", bumpScale);
        mat.SetFloat("_OcclusionStrength", occlusionStrength);

        Texture2D albedo = LoadCharTex(texPrefix + "_Albedo");
        Texture2D normal = LoadCharTex(texPrefix + "_Normal");
        Texture2D ms = LoadCharTex(texPrefix + "_MetallicSmoothness");
        Texture2D ao = LoadCharTex(texPrefix + "_AO");

        if (albedo != null)
        {
            mat.SetTexture("_BaseMap", albedo);
            mat.SetTextureScale("_BaseMap", tiling);
        }

        if (normal != null && bumpScale > 0.001f)
        {
            mat.SetTexture("_BumpMap", normal);
            mat.SetTextureScale("_BumpMap", tiling);
            mat.EnableKeyword("_NORMALMAP");
        }
        else
        {
            mat.SetTexture("_BumpMap", null);
            mat.DisableKeyword("_NORMALMAP");
        }

        if (ms != null)
        {
            mat.SetTexture("_MetallicGlossMap", ms);
            mat.SetTextureScale("_MetallicGlossMap", tiling);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        }
        else
        {
            mat.SetTexture("_MetallicGlossMap", null);
            mat.DisableKeyword("_METALLICSPECGLOSSMAP");
        }

        if (ao != null && occlusionStrength > 0.001f)
        {
            mat.SetTexture("_OcclusionMap", ao);
            mat.SetTextureScale("_OcclusionMap", tiling);
        }
        else
        {
            mat.SetTexture("_OcclusionMap", null);
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material BuildCharSolid(string matName, Shader shader, Color tint, float metallic, float smoothness)
    {
        Material mat = LoadOrCreateMaterial(matName, shader);
        mat.SetColor("_BaseColor", tint);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetTexture("_BaseMap", null);
        mat.SetTexture("_BumpMap", null);
        mat.DisableKeyword("_NORMALMAP");
        mat.SetTexture("_MetallicGlossMap", null);
        mat.DisableKeyword("_METALLICSPECGLOSSMAP");
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material BuildCharEmissive(string matName, Shader shader, Color baseColor, Color emissionHdr)
    {
        Material mat = LoadOrCreateMaterial(matName, shader);
        mat.SetColor("_BaseColor", baseColor);
        mat.SetFloat("_Metallic", 0.0f);
        mat.SetFloat("_Smoothness", 0.50f);
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", emissionHdr);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material LoadOrCreateMaterial(string matName, Shader shader)
    {
        string path = $"{CharMatRoot}/{matName}.mat";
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

    private static Texture2D LoadCharTex(string nameNoExt)
    {
        return AssetDatabase.LoadAssetAtPath<Texture2D>($"{CharTexRoot}/{nameNoExt}.png");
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
