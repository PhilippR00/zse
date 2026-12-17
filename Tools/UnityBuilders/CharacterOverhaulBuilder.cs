using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

public static class CharacterOverhaulBuilder
{
    private const string CharTexRoot = "Assets/_Project/Art/Textures/Characters";
    private const string CharMatRoot = "Assets/_Project/Art/Materials/Characters";
    private const string AnimRoot = "Assets/_Project/Art/Animations";
    private const string MixamoAnimRoot = AnimRoot + "/Mixamo";
    private const string CharModelRoot = "Assets/_Project/Art/Models/CharactersAndWeapons";
    private const string PrefabEnemiesRoot = "Assets/_Project/Prefabs/Enemies";
    private const string ResourcesNetworkRoot = "Assets/_Project/Resources/Network";
    private const string CoopLobbyNetworkPrefabPath = ResourcesNetworkRoot + "/CoopLobbyNetworkState.prefab";
    private const string EnemiesJsonPath = "Assets/_Project/Data/enemies.json";

    private const string SurvivorFbxPath = CharModelRoot + "/Char_Survivor_Hub.fbx";
    private const string WalkerFbxPath = CharModelRoot + "/Char_Zombie_Walker.fbx";
    private const string RunnerFbxPath = CharModelRoot + "/Char_Zombie_Runner.fbx";
    private const string RaiderFirearmFbxPath = CharModelRoot + "/Char_Raider_Firearm.fbx";
    private const string RaiderMeleeFbxPath = CharModelRoot + "/Char_Raider_Melee.fbx";

    private const string SurvivorControllerPath = AnimRoot + "/AC_Survivor_Hub.controller";
    private const string SurvivorCoopControllerPath = AnimRoot + "/AC_Survivor_Coop.controller";
    private const string RaidCorePrefabPath = "Assets/_Project/Prefabs/Core/RaidCoreSystems.prefab";
    private const string WalkerControllerPath = AnimRoot + "/AC_Zombie_Walker.controller";
    private const string RunnerControllerPath = AnimRoot + "/AC_Zombie_Runner.controller";
    private const string RaiderFirearmControllerPath = AnimRoot + "/AC_Raider_Firearm.controller";
    private const string RaiderMeleeControllerPath = AnimRoot + "/AC_Raider_Melee.controller";

    private const string WalkerPrefabPath = PrefabEnemiesRoot + "/Zombie_Walker.prefab";
    private const string RunnerPrefabPath = PrefabEnemiesRoot + "/Zombie_Runner.prefab";
    private const string RaiderPrefabPath = PrefabEnemiesRoot + "/Raider_Hostile.prefab";

    private const string HubBunkerScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";
    private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
    private const string Map02ScenePath = "Assets/_Project/Scenes/Map02_Altstadt.unity";

    public static string BuildPhase2A()
    {
        EnsureFolder(CharTexRoot);
        EnsureFolder(CharMatRoot);
        EnsureFolder(AnimRoot);
        EnsureFolder(MixamoAnimRoot + "/Survivor");
        EnsureFolder(MixamoAnimRoot + "/Zombies");
        EnsureFolder(MixamoAnimRoot + "/Raiders");

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        ConfigureCharacterTextureImporters();
        Dictionary<string, Material> charMats = CreateOrUpdateSurvivorMaterials();
        ConfigureSurvivorFbxImport(charMats);
        VerifyZeroPlasterNormalOnAssets(new[] { SurvivorFbxPath });
        AnimatorController survivorController = CreateOrUpdateSurvivorAnimatorController();
        UpdateHubBunkerSceneSurvivor(charMats, survivorController);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        return $"CharacterOverhaulBuilder Phase 2A/V2 OK: {charMats.Count} Mat_Char_* URP PBR materials updated (0x plaster), Char_Survivor_Hub.fbx configured as valid Unity Humanoid Avatar + BlendShapes + Mixamo-ready AC_Survivor_Hub.controller, and Hub_Bunker.unity updated.";
    }

    public static string BuildPhase2B()
    {
        EnsureFolder(CharTexRoot);
        EnsureFolder(CharMatRoot);
        EnsureFolder(AnimRoot);
        EnsureFolder(PrefabEnemiesRoot);

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        ConfigureCharacterTextureImporters();
        Dictionary<string, Material> charMats = CreateOrUpdatePhase2BMaterials();

        ConfigureHumanoidCharacterFbx(
            WalkerFbxPath,
            charMats,
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
            {
                { "Idle", true },
                { "Walk_Shamble", true },
                { "Chase", true },
                { "Attack_Bite", false },
                { "Hit_React", false },
                { "Death", false },
            });

        ConfigureHumanoidCharacterFbx(
            RunnerFbxPath,
            charMats,
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
            {
                { "Idle_Twitch", true },
                { "Walk_Stalk", true },
                { "Sprint_Aggressive", true },
                { "Attack_Slash", false },
                { "Hit_React", false },
                { "Death", false },
            });

        var raiderLoopFlags = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            { "Idle_Combat", true },
            { "Walk_Patrol", true },
            { "Run_Flank", true },
            { "Aim_Fire_Pistol", false },
            { "Attack_Melee", false },
            { "Hit_React", false },
            { "Death", false },
        };

        ConfigureHumanoidCharacterFbx(RaiderFirearmFbxPath, charMats, raiderLoopFlags);
        ConfigureHumanoidCharacterFbx(RaiderMeleeFbxPath, charMats, raiderLoopFlags);

        VerifyZeroPlasterNormalOnAssets(new[] { WalkerFbxPath, RunnerFbxPath, RaiderFirearmFbxPath, RaiderMeleeFbxPath });

        AnimatorController walkerAc = CreateOrUpdateZombieAnimatorController(WalkerFbxPath, WalkerControllerPath, isRunner: false);
        AnimatorController runnerAc = CreateOrUpdateZombieAnimatorController(RunnerFbxPath, RunnerControllerPath, isRunner: true);
        AnimatorController raiderFirearmAc = CreateOrUpdateRaiderAnimatorController(RaiderFirearmFbxPath, RaiderFirearmControllerPath, isFirearm: true);
        AnimatorController raiderMeleeAc = CreateOrUpdateRaiderAnimatorController(RaiderMeleeFbxPath, RaiderMeleeControllerPath, isFirearm: false);

        RebuildZombiePrefab(WalkerPrefabPath, "Zombie_Walker", EnemyArchetype.Walker, WalkerFbxPath, walkerAc, charMats, radius: 0.45f, height: 1.85f, speed: 1.1f, accel: 6f);
        RebuildZombiePrefab(RunnerPrefabPath, "Zombie_Runner", EnemyArchetype.Runner, RunnerFbxPath, runnerAc, charMats, radius: 0.38f, height: 1.68f, speed: 1.9f, accel: 12f);
        RebuildRaiderHostilePrefab(charMats, raiderFirearmAc, raiderMeleeAc);
        EnsureCoopLobbyNetworkPrefab();

        int map01Updated = SyncSceneEnemies(Map01ScenePath, charMats, walkerAc, runnerAc, raiderFirearmAc, raiderMeleeAc);
        int map02Updated = SyncSceneEnemies(Map02ScenePath, charMats, walkerAc, runnerAc, raiderFirearmAc, raiderMeleeAc);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        return $"CharacterOverhaulBuilder Phase 2B OK: {charMats.Count} Mat_Char_* materials (0x plaster), 4 Humanoid FBX rigs & 4 AnimatorControllers built, 3 Enemy prefabs updated, scenes synced (Map01={map01Updated}, Map02={map02Updated}).";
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
            bool isSkinHero = fileName.IndexOf("_Skin", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isEye = fileName.StartsWith("T_Char_Eye_", StringComparison.OrdinalIgnoreCase);
            bool isBakedCharUv = fileName.StartsWith("T_Char_Viktor_", StringComparison.OrdinalIgnoreCase);
            bool isHairCard = fileName.IndexOf("_Hair", StringComparison.OrdinalIgnoreCase) >= 0;
            TextureWrapMode desiredWrap = (isSkinHero || isEye || isBakedCharUv) ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            int desiredMaxSize = (isSkinHero && !fileName.EndsWith("_AO", StringComparison.OrdinalIgnoreCase) && !fileName.EndsWith("_MetallicSmoothness", StringComparison.OrdinalIgnoreCase))
                ? 2048
                : ((isEye || isHairCard) ? 512 : 1024);
            bool dirty = false;

            if (isHairCard && !importer.alphaIsTransparency)
            {
                importer.alphaIsTransparency = true;
                dirty = true;
            }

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
                if (importer.textureCompression != TextureImporterCompression.Compressed) { importer.textureCompression = TextureImporterCompression.Compressed; dirty = true; }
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

        dict["Mat_Char_Survivor_Hair"] = BuildCharHairAlphaClip(
            "Mat_Char_Survivor_Hair", urpLit, "T_Char_Viktor_Hair",
            new Color(0.92f, 0.86f, 0.80f, 1f), smoothness: 0.18f, cutoff: 0.06f);

        bool hasBakedViktorJacket = LoadCharTex("T_Char_Viktor_Jacket_Albedo") != null;
        dict["Mat_Char_Survivor_Jacket"] = hasBakedViktorJacket
            ? BuildCharLit(
                "Mat_Char_Survivor_Jacket", urpLit, "T_Char_Viktor_Jacket",
                Color.white, metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.85f, Vector2.one, occlusionStrength: 0.65f)
            : BuildCharLit(
                "Mat_Char_Survivor_Jacket", urpLit, "T_Char_WaxedCanvas_Olive",
                new Color(0.86f, 0.88f, 0.80f, 1f), metallic: 0.0f, smoothness: 0.24f, bumpScale: 0.75f, new Vector2(2.4f, 2.4f), occlusionStrength: 0.65f);

        dict["Mat_Char_Survivor_Collar"] = BuildCharLit(
            "Mat_Char_Survivor_Collar", urpLit, "T_Char_WaxedCanvas_Olive",
            new Color(0.62f, 0.56f, 0.48f, 1f), metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.65f, new Vector2(2.8f, 2.8f), occlusionStrength: 0.65f);

        bool hasBakedViktorPants = LoadCharTex("T_Char_Viktor_Pants_Albedo") != null;
        dict["Mat_Char_Survivor_Pants"] = hasBakedViktorPants
            ? BuildCharLit(
                "Mat_Char_Survivor_Pants", urpLit, "T_Char_Viktor_Pants",
                Color.white, metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.80f, Vector2.one, occlusionStrength: 0.65f)
            : BuildCharLit(
                "Mat_Char_Survivor_Pants", urpLit, "T_Char_RipstopCargo_Slate",
                new Color(0.84f, 0.86f, 0.88f, 1f), metallic: 0.0f, smoothness: 0.20f, bumpScale: 0.70f, new Vector2(2.6f, 2.6f), occlusionStrength: 0.60f);

        dict["Mat_Char_Survivor_Rig"] = BuildCharLit(
            "Mat_Char_Survivor_Rig", urpLit, "T_Char_CorduraNylon_Slate",
            new Color(0.76f, 0.79f, 0.82f, 1f), metallic: 0.04f, smoothness: 0.28f, bumpScale: 0.78f, new Vector2(3.0f, 3.0f), occlusionStrength: 0.64f);

        dict["Mat_Char_Survivor_Pouch"] = BuildCharLit(
            "Mat_Char_Survivor_Pouch", urpLit, "T_Char_WaxedCanvas_Olive",
            new Color(0.94f, 0.92f, 0.82f, 1f), metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.72f, new Vector2(2.8f, 2.8f), occlusionStrength: 0.68f);

        bool hasBakedViktorPack = LoadCharTex("T_Char_Viktor_Pack_Albedo") != null;
        dict["Mat_Char_Survivor_PackLeather"] = hasBakedViktorPack
            ? BuildCharLit(
                "Mat_Char_Survivor_PackLeather", urpLit, "T_Char_Viktor_Pack",
                Color.white, metallic: 0.02f, smoothness: 0.28f, bumpScale: 0.0f, Vector2.one, occlusionStrength: 0.72f)
            : BuildCharLit(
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

    private static Dictionary<string, Material> CreateOrUpdatePhase2BMaterials()
    {
        Dictionary<string, Material> dict = CreateOrUpdateSurvivorMaterials();
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) throw new Exception("URP Lit shader not found.");

        // --- Zombie Walker & Runner Materials (Clean-Gritty Stylized PBR, 0x Plaster Normal!) ---
        dict["Mat_Char_Zombie_Walker_Skin"] = BuildCharLit(
            "Mat_Char_Zombie_Walker_Skin", urpLit, "T_Char_Zombie_Walker_Skin",
            new Color(0.92f, 0.94f, 0.88f, 1f), metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.42f, Vector2.one, occlusionStrength: 0.55f);

        dict["Mat_Char_Zombie_Runner_Skin"] = BuildCharLit(
            "Mat_Char_Zombie_Runner_Skin", urpLit, "T_Char_Zombie_Runner_Skin",
            new Color(0.94f, 0.93f, 0.90f, 1f), metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.45f, Vector2.one, occlusionStrength: 0.55f);

        dict["Mat_Char_Zombie_Eye"] = BuildCharLit(
            "Mat_Char_Zombie_Eye", urpLit, "T_Char_Eye_Zombie",
            Color.white, metallic: 0.0f, smoothness: 0.82f, bumpScale: 0.0f, Vector2.one, occlusionStrength: 0.0f);

        dict["Mat_Char_Zombie_Hair"] = BuildCharLit(
            "Mat_Char_Zombie_Hair", urpLit, "T_Char_KnitWool_Charcoal",
            new Color(0.46f, 0.43f, 0.38f, 1f), metallic: 0.0f, smoothness: 0.12f, bumpScale: 0.55f, new Vector2(4.0f, 4.0f), occlusionStrength: 0.60f);

        dict["Mat_Char_Zombie_Walker_Parka"] = BuildCharLit(
            "Mat_Char_Zombie_Walker_Parka", urpLit, "T_Char_WaxedCanvas_Olive",
            new Color(0.76f, 0.72f, 0.58f, 1f), metallic: 0.0f, smoothness: 0.16f, bumpScale: 0.78f, new Vector2(2.4f, 2.4f), occlusionStrength: 0.68f);

        dict["Mat_Char_Zombie_Walker_Shirt"] = BuildCharLit(
            "Mat_Char_Zombie_Walker_Shirt", urpLit, "T_Char_RipstopCargo_Slate",
            new Color(0.84f, 0.72f, 0.62f, 1f), metallic: 0.0f, smoothness: 0.14f, bumpScale: 0.58f, new Vector2(2.8f, 2.8f), occlusionStrength: 0.62f);

        dict["Mat_Char_Zombie_Walker_Jeans"] = BuildCharLit(
            "Mat_Char_Zombie_Walker_Jeans", urpLit, "T_Char_RipstopCargo_Slate",
            new Color(0.56f, 0.64f, 0.78f, 1f), metallic: 0.0f, smoothness: 0.16f, bumpScale: 0.70f, new Vector2(2.6f, 2.6f), occlusionStrength: 0.62f);

        dict["Mat_Char_Zombie_BootLeather"] = BuildCharLit(
            "Mat_Char_Zombie_BootLeather", urpLit, "T_Char_WornLeather_Rust",
            new Color(0.58f, 0.50f, 0.42f, 1f), metallic: 0.02f, smoothness: 0.26f, bumpScale: 0.68f, new Vector2(2.6f, 2.6f), occlusionStrength: 0.62f);

        dict["Mat_Char_Zombie_Runner_Hoodie"] = BuildCharLit(
            "Mat_Char_Zombie_Runner_Hoodie", urpLit, "T_Char_RipstopCargo_Slate",
            new Color(0.96f, 0.34f, 0.28f, 1f), metallic: 0.0f, smoothness: 0.15f, bumpScale: 0.72f, new Vector2(2.6f, 2.6f), occlusionStrength: 0.65f);

        dict["Mat_Char_Zombie_Runner_Pants"] = BuildCharLit(
            "Mat_Char_Zombie_Runner_Pants", urpLit, "T_Char_KnitWool_Charcoal",
            new Color(0.64f, 0.68f, 0.74f, 1f), metallic: 0.0f, smoothness: 0.14f, bumpScale: 0.64f, new Vector2(2.6f, 2.6f), occlusionStrength: 0.62f);

        dict["Mat_Char_Zombie_Runner_Stripe"] = BuildCharLit(
            "Mat_Char_Zombie_Runner_Stripe", urpLit, "T_Char_RipstopCargo_Slate",
            new Color(0.90f, 0.90f, 0.86f, 1f), metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.35f, new Vector2(3.0f, 3.0f), occlusionStrength: 0.45f);

        dict["Mat_Char_Zombie_Runner_Sneaker"] = BuildCharLit(
            "Mat_Char_Zombie_Runner_Sneaker", urpLit, "T_Char_RipstopCargo_Slate",
            new Color(0.86f, 0.82f, 0.72f, 1f), metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.55f, new Vector2(3.2f, 3.2f), occlusionStrength: 0.55f);

        // --- Hostile Raider Firearm & Melee Materials (0x Plaster Normal!) ---
        dict["Mat_Char_Raider_Skin"] = BuildCharLit(
            "Mat_Char_Raider_Skin", urpLit, "T_Char_Raider_Skin",
            new Color(0.84f, 0.78f, 0.73f, 1f), metallic: 0.0f, smoothness: 0.16f, bumpScale: 0.28f, Vector2.one, occlusionStrength: 0.45f);

        dict["Mat_Char_Raider_Firearm_Parka"] = BuildCharLit(
            "Mat_Char_Raider_Firearm_Parka", urpLit, "T_Char_RipstopCargo_Slate",
            new Color(0.98f, 0.54f, 0.28f, 1f), metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.72f, new Vector2(2.4f, 2.4f), occlusionStrength: 0.65f);

        dict["Mat_Char_Raider_Melee_Hoodie"] = BuildCharLit(
            "Mat_Char_Raider_Melee_Hoodie", urpLit, "T_Char_RipstopCargo_Slate",
            new Color(0.48f, 0.58f, 0.78f, 1f), metallic: 0.0f, smoothness: 0.20f, bumpScale: 0.72f, new Vector2(2.6f, 2.6f), occlusionStrength: 0.65f);

        dict["Mat_Char_Raider_Collar"] = BuildCharLit(
            "Mat_Char_Raider_Collar", urpLit, "T_Char_CorduraNylon_Slate",
            new Color(0.56f, 0.50f, 0.46f, 1f), metallic: 0.0f, smoothness: 0.20f, bumpScale: 0.65f, new Vector2(2.8f, 2.8f), occlusionStrength: 0.60f);

        dict["Mat_Char_Raider_Pants"] = BuildCharLit(
            "Mat_Char_Raider_Pants", urpLit, "T_Char_RipstopCargo_Slate",
            new Color(0.68f, 0.72f, 0.76f, 1f), metallic: 0.0f, smoothness: 0.20f, bumpScale: 0.68f, new Vector2(2.6f, 2.6f), occlusionStrength: 0.60f);

        dict["Mat_Char_Raider_Rig"] = BuildCharLit(
            "Mat_Char_Raider_Rig", urpLit, "T_Char_CorduraNylon_Slate",
            new Color(0.60f, 0.64f, 0.68f, 1f), metallic: 0.04f, smoothness: 0.28f, bumpScale: 0.74f, new Vector2(3.0f, 3.0f), occlusionStrength: 0.64f);

        dict["Mat_Char_Raider_Mask"] = BuildCharLit(
            "Mat_Char_Raider_Mask", urpLit, "T_Char_KnitWool_Charcoal",
            new Color(0.56f, 0.58f, 0.62f, 1f), metallic: 0.0f, smoothness: 0.14f, bumpScale: 0.84f, new Vector2(2.8f, 2.8f), occlusionStrength: 0.65f);

        dict["Mat_Char_Raider_Bandana"] = BuildCharLit(
            "Mat_Char_Raider_Bandana", urpLit, "T_Char_KnitWool_Charcoal",
            new Color(0.84f, 0.28f, 0.24f, 1f), metallic: 0.0f, smoothness: 0.16f, bumpScale: 0.78f, new Vector2(2.8f, 2.8f), occlusionStrength: 0.60f);

        AssetDatabase.SaveAssets();
        return dict;
    }

    private static void ConfigureHumanoidCharacterFbx(
        string fbxPath,
        Dictionary<string, Material> charMats,
        Dictionary<string, bool> clipLoopByName)
    {
        var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer == null)
        {
            throw new Exception($"ModelImporter not found for {fbxPath}");
        }

        importer.animationType = ModelImporterAnimationType.Human;
        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        importer.skinWeights = ModelImporterSkinWeights.Standard;
        importer.importAnimation = true;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        importer.materialLocation = ModelImporterMaterialLocation.InPrefab;

        foreach (KeyValuePair<string, Material> kvp in charMats)
        {
            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kvp.Key);
            importer.AddRemap(id, kvp.Value);
        }

        importer.SaveAndReimport();

        ModelImporterClipAnimation[] defaults = importer.defaultClipAnimations;
        if (defaults != null && defaults.Length > 0)
        {
            for (int i = 0; i < defaults.Length; i++)
            {
                string rawName = defaults[i].name ?? string.Empty;
                string cleanName = rawName;
                int pipeIdx = rawName.LastIndexOf('|');
                if (pipeIdx >= 0 && pipeIdx + 1 < rawName.Length)
                {
                    cleanName = rawName.Substring(pipeIdx + 1);
                }

                defaults[i].name = cleanName;
                bool shouldLoop = false;
                foreach (KeyValuePair<string, bool> kvp in clipLoopByName)
                {
                    if (cleanName.IndexOf(kvp.Key, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        defaults[i].name = kvp.Key;
                        shouldLoop = kvp.Value;
                        break;
                    }
                }

                defaults[i].loopTime = shouldLoop;
                defaults[i].loopPose = shouldLoop;
                defaults[i].lockRootRotation = true;
                defaults[i].lockRootHeightY = true;
                defaults[i].lockRootPositionXZ = true;
                defaults[i].keepOriginalOrientation = true;
                defaults[i].keepOriginalPositionY = true;
                defaults[i].keepOriginalPositionXZ = true;
            }

            importer.clipAnimations = defaults;
            importer.SaveAndReimport();
        }

        Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Avatar>().FirstOrDefault();
        if (avatar == null || !avatar.isValid || !avatar.isHuman)
        {
            throw new Exception($"Invalid Humanoid Avatar on {fbxPath} (avatar={avatar}, isValid={avatar?.isValid}, isHuman={avatar?.isHuman}).");
        }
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
                        throw new Exception($"Plaster normal map '{bump.name}' found on {fbxPath} material '{m.name}'!");
                    }
                }
            }
        }
    }

    private static Dictionary<string, AnimationClip> LoadClipsByName(string fbxPath)
    {
        var clips = new Dictionary<string, AnimationClip>(StringComparer.OrdinalIgnoreCase);
        foreach (AnimationClip clip in AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<AnimationClip>())
        {
            if (clip.name.StartsWith("__preview__", StringComparison.OrdinalIgnoreCase)) continue;
            clips[clip.name] = clip;
        }

        if (clips.Count == 0)
        {
            throw new Exception($"No AnimationClips found in {fbxPath}");
        }

        return clips;
    }

    private static AnimationClip RequireClip(Dictionary<string, AnimationClip> clips, string preferred, string fallback = null)
    {
        if (clips.TryGetValue(preferred, out AnimationClip c)) return c;
        foreach (KeyValuePair<string, AnimationClip> kvp in clips)
        {
            if (kvp.Key.IndexOf(preferred, StringComparison.OrdinalIgnoreCase) >= 0) return kvp.Value;
        }

        if (!string.IsNullOrEmpty(fallback) && clips.TryGetValue(fallback, out AnimationClip fb)) return fb;
        return clips.Values.First();
    }

    private static AvatarMask CreateOrUpdateZombieUpperBodyMask()
    {
        const string maskPath = AnimRoot + "/Mask_Zombie_UpperBody.mask";
        if (AssetDatabase.LoadAssetAtPath<AvatarMask>(maskPath) != null)
        {
            AssetDatabase.DeleteAsset(maskPath);
        }

        var mask = new AvatarMask();
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Root, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFootIK, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFootIK, false);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftHandIK, true);
        mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightHandIK, true);

        AssetDatabase.CreateAsset(mask, maskPath);
        return mask;
    }

    private static AnimatorController CreateOrUpdateZombieAnimatorController(string fbxPath, string controllerPath, bool isRunner)
    {
        Dictionary<string, AnimationClip> clips = LoadClipsByName(fbxPath);
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath) != null)
        {
            AssetDatabase.DeleteAsset(controllerPath);
        }

        AvatarMask upperBodyMask = CreateOrUpdateZombieUpperBodyMask();
        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        controller.AddParameter(new AnimatorControllerParameter { name = "Speed", type = AnimatorControllerParameterType.Float, defaultFloat = 0f });
        controller.AddParameter(new AnimatorControllerParameter { name = "MoveAnimSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        controller.AddParameter(new AnimatorControllerParameter { name = "CycleOffset", type = AnimatorControllerParameterType.Float, defaultFloat = 0f });
        controller.AddParameter(new AnimatorControllerParameter { name = "MirrorGait", type = AnimatorControllerParameterType.Bool, defaultBool = false });
        controller.AddParameter(new AnimatorControllerParameter { name = "IsChasing", type = AnimatorControllerParameterType.Bool, defaultBool = false });
        controller.AddParameter(new AnimatorControllerParameter { name = "Attack", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "Hit", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "IsDead", type = AnimatorControllerParameterType.Bool, defaultBool = false });

        // Enable Base Layer IK pass (for Look-At & Slope Foot-IK)
        AnimatorControllerLayer[] baseLayers = controller.layers;
        baseLayers[0].iKPass = true;
        controller.layers = baseLayers;

        AnimatorStateMachine sm = controller.layers[0].stateMachine;

        // 1D Stride-Matched Locomotion BlendTree with Horde CycleOffset + MirrorGait
        AnimatorState stLocomotion = controller.CreateBlendTreeInController("Locomotion", out BlendTree locoTree, 0);
        locoTree.blendType = BlendTreeType.Simple1D;
        locoTree.blendParameter = "Speed";
        locoTree.useAutomaticThresholds = false;

        if (!isRunner)
        {
            locoTree.AddChild(RequireClip(clips, "Idle"), 0.0f);
            locoTree.AddChild(RequireClip(clips, "Walk_Shamble", "Idle"), 1.10f);
            locoTree.AddChild(RequireClip(clips, "Chase", "Walk_Shamble"), 1.85f);
        }
        else
        {
            locoTree.AddChild(RequireClip(clips, "Idle_Twitch"), 0.0f);
            locoTree.AddChild(RequireClip(clips, "Walk_Stalk", "Idle_Twitch"), 1.90f);
            locoTree.AddChild(RequireClip(clips, "Sprint_Aggressive", "Walk_Stalk"), 5.20f);
        }

        stLocomotion.speedParameterActive = true;
        stLocomotion.speedParameter = "MoveAnimSpeed";
        stLocomotion.cycleOffsetParameterActive = true;
        stLocomotion.cycleOffsetParameter = "CycleOffset";
        stLocomotion.mirrorParameterActive = true;
        stLocomotion.mirrorParameter = "MirrorGait";
        sm.defaultState = stLocomotion;

        string attackClipName = isRunner ? "Attack_Slash" : "Attack_Bite";
        AnimatorState stAttack = sm.AddState(attackClipName);
        stAttack.motion = RequireClip(clips, attackClipName, isRunner ? "Idle_Twitch" : "Idle");
        stAttack.mirrorParameterActive = true;
        stAttack.mirrorParameter = "MirrorGait";

        AnimatorState stDeath = sm.AddState("Death");
        stDeath.motion = RequireClip(clips, "Death", isRunner ? "Idle_Twitch" : "Idle");
        stDeath.mirrorParameterActive = true;
        stDeath.mirrorParameter = "MirrorGait";

        AddAnyTransition(sm, stAttack, isRunner ? 0.06f : 0.08f, ("Attack", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddAnyTransition(sm, stDeath, isRunner ? 0.08f : 0.10f, ("IsDead", AnimatorConditionMode.If, 0f));
        AddExitTransition(stAttack, stLocomotion, isRunner ? 0.10f : 0.12f);

        // Layer 1: UpperBody_Combat (Additive/Override hit-flinch without freezing leg stride)
        controller.AddLayer("UpperBody_Combat");
        AnimatorControllerLayer[] layers = controller.layers;
        layers[1].avatarMask = upperBodyMask;
        layers[1].defaultWeight = 1f;
        layers[1].blendingMode = AnimatorLayerBlendingMode.Override;
        layers[1].iKPass = false;
        controller.layers = layers;

        AnimatorStateMachine upperSm = controller.layers[1].stateMachine;
        AnimatorState stUpperEmpty = upperSm.AddState("UpperBody_Empty");
        stUpperEmpty.motion = null;
        upperSm.defaultState = stUpperEmpty;

        AnimatorState stUpperHit = upperSm.AddState("Hit_React");
        stUpperHit.motion = RequireClip(clips, "Hit_React", isRunner ? "Idle_Twitch" : "Idle");
        stUpperHit.mirrorParameterActive = true;
        stUpperHit.mirrorParameter = "MirrorGait";

        AnimatorStateTransition anyToHit = upperSm.AddAnyStateTransition(stUpperHit);
        anyToHit.hasExitTime = false;
        anyToHit.canTransitionToSelf = true;
        anyToHit.duration = 0.04f;
        anyToHit.AddCondition(AnimatorConditionMode.If, 0f, "Hit");
        anyToHit.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

        AddExitTransition(stUpperHit, stUpperEmpty, 0.12f);
        AddTransition(stUpperHit, stUpperEmpty, 0.05f, ("IsDead", AnimatorConditionMode.If, 0f));

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return controller;
    }

    /// <summary>
    /// BUG-056: Builds dedicated AC_Survivor_Coop.controller using Unity Humanoid Retargeting
    /// (Idle_Alert from Char_Survivor_Hub + Walk_Patrol / Run_Flank / Aim_Fire_Pistol / Melee_Slash / Hit / Death
    /// from existing mixamo_unity Humanoid clips) without modifying AC_Survivor_Hub.controller or Viktor-v2 meshes,
    /// and wires it onto RaidCoreSystems.prefab, Map01_Lindenstrasse.unity, and Map02_Altstadt.unity.
    /// </summary>
    public static string BuildCoopSurvivorAnimatorController()
    {
        AnimatorController coopAc = CreateOrUpdateCoopSurvivorAnimatorController();
        GameObject survivorFbx = AssetDatabase.LoadAssetAtPath<GameObject>(SurvivorFbxPath);
        if (survivorFbx == null)
        {
            throw new Exception($"Survivor FBX not found at {SurvivorFbxPath}");
        }

        // 1. Wire RaidCoreSystems.prefab
        if (File.Exists(RaidCorePrefabPath))
        {
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(RaidCorePrefabPath);
            try
            {
                RaidAuthorityNetworkState netAuth = prefabRoot.GetComponent<RaidAuthorityNetworkState>();
                if (netAuth != null)
                {
                    var so = new SerializedObject(netAuth);
                    so.FindProperty("_remoteSurvivorAvatarTemplate").objectReferenceValue = survivorFbx;
                    so.FindProperty("_remoteSurvivorAnimatorController").objectReferenceValue = coopAc;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(netAuth);
                }

                PrefabUtility.SaveAsPrefabAsset(prefabRoot, RaidCorePrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        // 2. Wire RaidAuthorityNetworkState in Map01_Lindenstrasse & Map02_Altstadt
        int scenesWired = 0;
        string[] raidScenes = { Map01ScenePath, Map02ScenePath };
        foreach (string scenePath in raidScenes)
        {
            if (!File.Exists(scenePath)) continue;
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            bool modified = false;
            foreach (RaidAuthorityNetworkState netState in UnityEngine.Object.FindObjectsByType<RaidAuthorityNetworkState>(FindObjectsInactive.Include))
            {
                var so = new SerializedObject(netState);
                so.FindProperty("_remoteSurvivorAvatarTemplate").objectReferenceValue = survivorFbx;
                so.FindProperty("_remoteSurvivorAnimatorController").objectReferenceValue = coopAc;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(netState);
                modified = true;
            }

            if (modified)
            {
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
                EditorSceneManager.SaveOpenScenes();
                scenesWired++;
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return $"BUG-056 OK: Created {SurvivorCoopControllerPath} ({coopAc.layers[0].stateMachine.states.Length} states) and wired RaidCoreSystems.prefab + {scenesWired} raid scenes.";
    }

    private static AnimatorController CreateOrUpdateCoopSurvivorAnimatorController()
    {
        Dictionary<string, AnimationClip> survivorClips = LoadClipsByName(SurvivorFbxPath);
        Dictionary<string, AnimationClip> firearmClips = LoadClipsByName(RaiderFirearmFbxPath);
        Dictionary<string, AnimationClip> meleeClips = LoadClipsByName(RaiderMeleeFbxPath);

        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(SurvivorCoopControllerPath) != null)
        {
            AssetDatabase.DeleteAsset(SurvivorCoopControllerPath);
        }

        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(SurvivorCoopControllerPath);
        controller.AddParameter(new AnimatorControllerParameter { name = "Speed", type = AnimatorControllerParameterType.Float, defaultFloat = 0f });
        controller.AddParameter(new AnimatorControllerParameter { name = "MoveAnimSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        controller.AddParameter(new AnimatorControllerParameter { name = "IsAiming", type = AnimatorControllerParameterType.Bool, defaultBool = false });
        controller.AddParameter(new AnimatorControllerParameter { name = "Fire", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "AttackMelee", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "Hit", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "IsDead", type = AnimatorControllerParameterType.Bool, defaultBool = false });

        AnimatorStateMachine sm = controller.layers[0].stateMachine;

        AnimatorState stIdle = sm.AddState("Idle_Alert");
        stIdle.motion = RequireClip(survivorClips, "Idle_Alert");

        AnimatorState stWalk = sm.AddState("Walk_Patrol");
        stWalk.motion = RequireClip(firearmClips, "Walk_Patrol", "Idle_Combat");
        stWalk.speedParameterActive = true;
        stWalk.speedParameter = "MoveAnimSpeed";

        AnimatorState stRun = sm.AddState("Run_Flank");
        stRun.motion = RequireClip(firearmClips, "Run_Flank", "Walk_Patrol");
        stRun.speedParameterActive = true;
        stRun.speedParameter = "MoveAnimSpeed";

        AnimatorState stFire = sm.AddState("Aim_Fire_Pistol");
        stFire.motion = RequireClip(firearmClips, "Aim_Fire_Pistol", "Idle_Combat");

        AnimatorState stMelee = sm.AddState("Melee_Slash");
        stMelee.motion = RequireClip(meleeClips, "Attack_Melee", "Idle_Combat");

        AnimatorState stHit = sm.AddState("Hit");
        stHit.motion = RequireClip(firearmClips, "Hit_React", "Idle_Combat");

        AnimatorState stDeath = sm.AddState("Death");
        stDeath.motion = RequireClip(firearmClips, "Death", "Idle_Combat");

        sm.defaultState = stIdle;

        // Locomotion transitions: Idle_Alert <-> Walk_Patrol (Speed > 0.25) <-> Run_Flank (Speed > 4.8)
        AddTransition(stIdle, stWalk, 0.12f, ("Speed", AnimatorConditionMode.Greater, 0.25f), ("Speed", AnimatorConditionMode.Less, 4.8f));
        AddTransition(stIdle, stRun, 0.12f, ("Speed", AnimatorConditionMode.Greater, 4.8f));
        AddTransition(stWalk, stIdle, 0.14f, ("Speed", AnimatorConditionMode.Less, 0.20f));
        AddTransition(stWalk, stRun, 0.12f, ("Speed", AnimatorConditionMode.Greater, 4.8f));
        AddTransition(stRun, stWalk, 0.14f, ("Speed", AnimatorConditionMode.Less, 4.5f), ("Speed", AnimatorConditionMode.Greater, 0.20f));
        AddTransition(stRun, stIdle, 0.14f, ("Speed", AnimatorConditionMode.Less, 0.20f));

        // Aiming stance at rest (with smooth break-out into Walk/Run as soon as player moves!)
        AddTransition(stIdle, stFire, 0.10f, ("IsAiming", AnimatorConditionMode.If, 0f), ("Speed", AnimatorConditionMode.Less, 0.25f));
        AddTransition(stFire, stIdle, 0.12f, ("IsAiming", AnimatorConditionMode.IfNot, 0f));
        AddTransition(stFire, stWalk, 0.10f, ("Speed", AnimatorConditionMode.Greater, 0.25f), ("Speed", AnimatorConditionMode.Less, 4.8f));
        AddTransition(stFire, stRun, 0.10f, ("Speed", AnimatorConditionMode.Greater, 4.8f));

        // Combat triggers & Death/Revive
        AddAnyTransition(sm, stFire, 0.06f, ("Fire", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddAnyTransition(sm, stMelee, 0.06f, ("AttackMelee", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddAnyTransition(sm, stHit, 0.05f, ("Hit", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddAnyTransition(sm, stDeath, 0.08f, ("IsDead", AnimatorConditionMode.If, 0f));
        AddTransition(stDeath, stIdle, 0.15f, ("IsDead", AnimatorConditionMode.IfNot, 0f));

        AddExitTransition(stMelee, stIdle, 0.10f);
        AddExitTransition(stHit, stIdle, 0.08f);

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return controller;
    }

    private static AnimatorController CreateOrUpdateRaiderAnimatorController(string fbxPath, string controllerPath, bool isFirearm)
    {
        Dictionary<string, AnimationClip> clips = LoadClipsByName(fbxPath);
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath) != null)
        {
            AssetDatabase.DeleteAsset(controllerPath);
        }

        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
        controller.AddParameter("IsAiming", AnimatorControllerParameterType.Bool);
        controller.AddParameter("Fire", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("AttackMelee", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("IsDead", AnimatorControllerParameterType.Bool);

        AnimatorStateMachine sm = controller.layers[0].stateMachine;

        AnimatorState stIdle = sm.AddState("Idle_Combat");
        stIdle.motion = RequireClip(clips, "Idle_Combat");
        AnimatorState stWalk = sm.AddState("Walk_Patrol");
        stWalk.motion = RequireClip(clips, "Walk_Patrol", "Idle_Combat");
        AnimatorState stRun = sm.AddState("Run_Flank");
        stRun.motion = RequireClip(clips, "Run_Flank", "Walk_Patrol");
        AnimatorState stFire = sm.AddState("Aim_Fire_Pistol");
        stFire.motion = RequireClip(clips, "Aim_Fire_Pistol", "Idle_Combat");
        AnimatorState stMelee = sm.AddState("Attack_Melee");
        stMelee.motion = RequireClip(clips, "Attack_Melee", "Idle_Combat");
        AnimatorState stHit = sm.AddState("Hit_React");
        stHit.motion = RequireClip(clips, "Hit_React", "Idle_Combat");
        AnimatorState stDeath = sm.AddState("Death");
        stDeath.motion = RequireClip(clips, "Death", "Idle_Combat");

        sm.defaultState = stIdle;

        AddTransition(stIdle, stWalk, 0.12f, ("Speed", AnimatorConditionMode.Greater, 0.15f), ("Speed", AnimatorConditionMode.Less, 2.9f));
        AddTransition(stIdle, stRun, 0.12f, ("Speed", AnimatorConditionMode.Greater, 2.9f));
        AddTransition(stWalk, stIdle, 0.14f, ("Speed", AnimatorConditionMode.Less, 0.12f));
        AddTransition(stWalk, stRun, 0.12f, ("Speed", AnimatorConditionMode.Greater, 2.9f));
        AddTransition(stRun, stWalk, 0.14f, ("Speed", AnimatorConditionMode.Less, 2.6f), ("Speed", AnimatorConditionMode.Greater, 0.12f));
        AddTransition(stRun, stIdle, 0.14f, ("Speed", AnimatorConditionMode.Less, 0.12f));

        if (isFirearm)
        {
            AddTransition(stIdle, stFire, 0.10f, ("IsAiming", AnimatorConditionMode.If, 0f));
            AddTransition(stFire, stIdle, 0.12f, ("IsAiming", AnimatorConditionMode.IfNot, 0f));
        }

        AddAnyTransition(sm, stFire, 0.06f, ("Fire", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddAnyTransition(sm, stMelee, 0.06f, ("AttackMelee", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddAnyTransition(sm, stHit, 0.05f, ("Hit", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddAnyTransition(sm, stDeath, 0.08f, ("IsDead", AnimatorConditionMode.If, 0f));

        AddExitTransition(stFire, stIdle, 0.10f);
        AddExitTransition(stMelee, stIdle, 0.10f);
        AddExitTransition(stHit, stIdle, 0.08f);

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return controller;
    }

    private static void AddTransition(
        AnimatorState from,
        AnimatorState to,
        float duration,
        params (string param, AnimatorConditionMode mode, float threshold)[] conditions)
    {
        AnimatorStateTransition tr = from.AddTransition(to);
        tr.hasExitTime = false;
        tr.duration = duration;
        for (int i = 0; i < conditions.Length; i++)
        {
            tr.AddCondition(conditions[i].mode, conditions[i].threshold, conditions[i].param);
        }
    }

    private static void AddAnyTransition(
        AnimatorStateMachine sm,
        AnimatorState to,
        float duration,
        params (string param, AnimatorConditionMode mode, float threshold)[] conditions)
    {
        AnimatorStateTransition tr = sm.AddAnyStateTransition(to);
        tr.hasExitTime = false;
        tr.canTransitionToSelf = false;
        tr.duration = duration;
        for (int i = 0; i < conditions.Length; i++)
        {
            tr.AddCondition(conditions[i].mode, conditions[i].threshold, conditions[i].param);
        }
    }

    private static void AddExitTransition(AnimatorState from, AnimatorState to, float duration)
    {
        AnimatorStateTransition tr = from.AddTransition(to);
        tr.hasExitTime = true;
        tr.exitTime = 0.88f;
        tr.duration = duration;
    }

    private static void RebuildZombiePrefab(
        string prefabPath,
        string rootName,
        EnemyArchetype archetype,
        string fbxPath,
        AnimatorController controller,
        Dictionary<string, Material> charMats,
        float radius,
        float height,
        float speed,
        float accel)
    {
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Avatar>().FirstOrDefault();
        TextAsset enemiesJson = AssetDatabase.LoadAssetAtPath<TextAsset>(EnemiesJsonPath);
        if (fbx == null || avatar == null)
        {
            throw new Exception($"Missing Zombie FBX or Avatar at {fbxPath}");
        }

        var root = new GameObject(rootName);
        try
        {
            var agent = root.AddComponent<NavMeshAgent>();
            agent.radius = radius;
            agent.height = height;
            agent.speed = speed;
            agent.acceleration = accel;
            agent.angularSpeed = archetype == EnemyArchetype.Runner ? 290f : 175f;
            agent.stoppingDistance = 1.4f;
            agent.baseOffset = 0f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;

            var col = root.AddComponent<CapsuleCollider>();
            col.radius = radius + 0.03f;
            col.height = height;
            col.center = new Vector3(0f, height * 0.5f, 0f);

            var visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(root.transform, false);

            GameObject modelInst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, visualRoot.transform);
            modelInst.name = Path.GetFileNameWithoutExtension(fbxPath);
            // Native +Z forward from MPFB (-Y Blender) -> ZERO 180-degree hack!
            modelInst.transform.localPosition = Vector3.zero;
            modelInst.transform.localRotation = Quaternion.identity;
            modelInst.transform.localScale = Vector3.one;
            ApplyCharMaterials(modelInst, charMats);
            EnableSkinnedMeshOffscreenUpdates(modelInst);

            Animator anim = modelInst.GetComponent<Animator>() ?? modelInst.GetComponentInChildren<Animator>(true);
            if (anim == null) anim = modelInst.AddComponent<Animator>();
            anim.avatar = avatar;
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            var ctrl = root.AddComponent<ZombieEnemyController>();
            var ikRelay = anim.gameObject.GetComponent<ZombieAnimatorIkRelay>() ?? anim.gameObject.AddComponent<ZombieAnimatorIkRelay>();
            ikRelay.Bind(ctrl);
            var so = new SerializedObject(ctrl);
            so.FindProperty("_enemyId").intValue = archetype == EnemyArchetype.Runner ? 6 : 2;
            so.FindProperty("_archetype").enumValueIndex = (int)archetype;
            so.FindProperty("_enemiesConfigJson").objectReferenceValue = enemiesJson;
            so.FindProperty("_visualRoot").objectReferenceValue = visualRoot.transform;
            so.FindProperty("_animator").objectReferenceValue = anim;
            so.FindProperty("_eyeHeight").floatValue = archetype == EnemyArchetype.Runner ? 1.38f : 1.45f;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static void RebuildRaiderHostilePrefab(
        Dictionary<string, Material> charMats,
        AnimatorController firearmAc,
        AnimatorController meleeAc)
    {
        GameObject firearmFbx = AssetDatabase.LoadAssetAtPath<GameObject>(RaiderFirearmFbxPath);
        GameObject meleeFbx = AssetDatabase.LoadAssetAtPath<GameObject>(RaiderMeleeFbxPath);
        Avatar firearmAvatar = AssetDatabase.LoadAllAssetsAtPath(RaiderFirearmFbxPath).OfType<Avatar>().FirstOrDefault();
        Avatar meleeAvatar = AssetDatabase.LoadAllAssetsAtPath(RaiderMeleeFbxPath).OfType<Avatar>().FirstOrDefault();
        TextAsset enemiesJson = AssetDatabase.LoadAssetAtPath<TextAsset>(EnemiesJsonPath);

        if (firearmFbx == null || meleeFbx == null || firearmAvatar == null || meleeAvatar == null)
        {
            throw new Exception("Missing rigged Raider FBX or Humanoid Avatars.");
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
            ApplyCharMaterials(firearmInst, charMats);
            EnableSkinnedMeshOffscreenUpdates(firearmInst);

            Animator firearmAnim = firearmInst.GetComponent<Animator>() ?? firearmInst.GetComponentInChildren<Animator>(true);
            if (firearmAnim == null) firearmAnim = firearmInst.AddComponent<Animator>();
            firearmAnim.avatar = firearmAvatar;
            firearmAnim.runtimeAnimatorController = firearmAc;
            firearmAnim.applyRootMotion = false;
            firearmAnim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            GameObject meleeInst = (GameObject)PrefabUtility.InstantiatePrefab(meleeFbx, visual.transform);
            meleeInst.name = "Char_Raider_Melee";
            meleeInst.transform.localPosition = Vector3.zero;
            meleeInst.transform.localRotation = Quaternion.identity;
            meleeInst.transform.localScale = Vector3.one;
            ApplyCharMaterials(meleeInst, charMats);
            EnableSkinnedMeshOffscreenUpdates(meleeInst);

            Animator meleeAnim = meleeInst.GetComponent<Animator>() ?? meleeInst.GetComponentInChildren<Animator>(true);
            if (meleeAnim == null) meleeAnim = meleeInst.AddComponent<Animator>();
            meleeAnim.avatar = meleeAvatar;
            meleeAnim.runtimeAnimatorController = meleeAc;
            meleeAnim.applyRootMotion = false;
            meleeAnim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            meleeInst.SetActive(false);

            Transform muzzleAnchor = FindDescendantByName(firearmInst.transform, "MuzzleAnchor")
                ?? FindDescendantByName(firearmInst.transform, "Anchor_Hand_R");
            Transform meleeAnchor = FindDescendantByName(meleeInst.transform, "WeaponTipAnchor")
                ?? FindDescendantByName(meleeInst.transform, "Anchor_Hand_R");

            var ctrl = root.AddComponent<RaiderEnemyController>();
            var so = new SerializedObject(ctrl);
            so.FindProperty("_raiderId").intValue = 2001;
            so.FindProperty("_useRandomStyleFromSeed").boolValue = true;
            so.FindProperty("_explicitStyle").enumValueIndex = (int)RaiderCombatStyle.FirearmLoud;
            so.FindProperty("_enemiesConfigJson").objectReferenceValue = enemiesJson;
            so.FindProperty("_visualRoot").objectReferenceValue = visual.transform;
            so.FindProperty("_firearmVisualModel").objectReferenceValue = firearmInst;
            so.FindProperty("_meleeVisualModel").objectReferenceValue = meleeInst;
            so.FindProperty("_firearmAnimator").objectReferenceValue = firearmAnim;
            so.FindProperty("_meleeAnimator").objectReferenceValue = meleeAnim;
            so.FindProperty("_firearmMuzzleAnchor").objectReferenceValue = muzzleAnchor;
            so.FindProperty("_meleeWeaponAnchor").objectReferenceValue = meleeAnchor;
            so.FindProperty("_eyeHeight").floatValue = 1.52f;
            so.FindProperty("_dropLootOnDeath").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, RaiderPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static void EnableSkinnedMeshOffscreenUpdates(GameObject root)
    {
        if (root == null) return;
        SkinnedMeshRenderer[] smrs = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < smrs.Length; i++)
        {
            if (smrs[i] != null)
            {
                // BUG-043: Prevent Frustum-Culling of head/mask/beanie/hood submeshes when corpses lie horizontally!
                smrs[i].updateWhenOffscreen = true;
            }
        }
    }

    private static void EnsureCoopLobbyNetworkPrefab()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(CoopLobbyNetworkPrefabPath) != null)
        {
            return;
        }

        EnsureFolder(ResourcesNetworkRoot);
        var root = new GameObject("CoopLobbyNetworkState");
        try
        {
            root.AddComponent<Unity.Netcode.NetworkObject>();
            root.AddComponent<CoopLobbyNetworkState>();
            PrefabUtility.SaveAsPrefabAsset(root, CoopLobbyNetworkPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static int SyncSceneEnemies(
        string scenePath,
        Dictionary<string, Material> charMats,
        AnimatorController walkerAc,
        AnimatorController runnerAc,
        AnimatorController raiderFirearmAc,
        AnimatorController raiderMeleeAc)
    {
        if (!File.Exists(scenePath))
        {
            return 0;
        }

        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        GameObject walkerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WalkerPrefabPath);
        GameObject runnerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RunnerPrefabPath);
        GameObject raiderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RaiderPrefabPath);

        int updated = 0;

        // 1. Replace / refresh placed ZombieEnemyController instances cleanly preserving transform, parent, name, EnemyId & Archetype
        ZombieEnemyController[] zombies = UnityEngine.Object.FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Include);
        for (int i = 0; i < zombies.Length; i++)
        {
            ZombieEnemyController oldZ = zombies[i];
            if (oldZ == null) continue;

            Transform parent = oldZ.transform.parent;
            Vector3 pos = oldZ.transform.position;
            Quaternion rot = oldZ.transform.rotation;
            string goName = oldZ.gameObject.name;
            bool wasActive = oldZ.gameObject.activeSelf;
            int enemyId = oldZ.EnemyId;
            EnemyArchetype arch = oldZ.Archetype;

            GameObject targetPrefab = arch == EnemyArchetype.Runner ? runnerPrefab : walkerPrefab;
            GameObject fresh = (GameObject)PrefabUtility.InstantiatePrefab(targetPrefab, parent);
            fresh.name = goName;
            fresh.transform.SetPositionAndRotation(pos, rot);
            fresh.SetActive(wasActive);

            ZombieEnemyController newCtrl = fresh.GetComponent<ZombieEnemyController>();
            if (newCtrl != null)
            {
                var so = new SerializedObject(newCtrl);
                so.FindProperty("_enemyId").intValue = enemyId;
                so.FindProperty("_archetype").enumValueIndex = (int)arch;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            UnityEngine.Object.DestroyImmediate(oldZ.gameObject);
            updated++;
        }

        // 2. Replace / refresh placed RaiderEnemyController instances cleanly preserving transform, parent, name, RaiderId & Style
        RaiderEnemyController[] raiders = UnityEngine.Object.FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include);
        for (int i = 0; i < raiders.Length; i++)
        {
            RaiderEnemyController oldR = raiders[i];
            if (oldR == null) continue;

            var oldSo = new SerializedObject(oldR);
            int raiderId = oldSo.FindProperty("_raiderId").intValue;
            bool useRandom = oldSo.FindProperty("_useRandomStyleFromSeed").boolValue;
            int explicitStyle = oldSo.FindProperty("_explicitStyle").enumValueIndex;
            bool dropLoot = oldSo.FindProperty("_dropLootOnDeath").boolValue;

            Transform parent = oldR.transform.parent;
            Vector3 pos = oldR.transform.position;
            Quaternion rot = oldR.transform.rotation;
            string goName = oldR.gameObject.name;
            bool wasActive = oldR.gameObject.activeSelf;

            GameObject fresh = (GameObject)PrefabUtility.InstantiatePrefab(raiderPrefab, parent);
            fresh.name = goName;
            fresh.transform.SetPositionAndRotation(pos, rot);
            fresh.SetActive(wasActive);

            RaiderEnemyController newCtrl = fresh.GetComponent<RaiderEnemyController>();
            if (newCtrl != null)
            {
                var so = new SerializedObject(newCtrl);
                so.FindProperty("_raiderId").intValue = raiderId;
                so.FindProperty("_useRandomStyleFromSeed").boolValue = useRandom;
                so.FindProperty("_explicitStyle").enumValueIndex = explicitStyle;
                so.FindProperty("_dropLootOnDeath").boolValue = dropLoot;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            UnityEngine.Object.DestroyImmediate(oldR.gameObject);
            updated++;
        }

        // 3. Re-ensure BuildingEnemySpawnZone & LargeMapWorldRuntime prefab pointers
        foreach (BuildingEnemySpawnZone zone in UnityEngine.Object.FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Include))
        {
            var so = new SerializedObject(zone);
            so.FindProperty("_walkerPrefab").objectReferenceValue = walkerPrefab;
            so.FindProperty("_runnerPrefab").objectReferenceValue = runnerPrefab;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(zone);
        }

        foreach (LargeMapWorldRuntime rt in UnityEngine.Object.FindObjectsByType<LargeMapWorldRuntime>(FindObjectsInactive.Include))
        {
            var so = new SerializedObject(rt);
            so.FindProperty("_walkerPrefab").objectReferenceValue = walkerPrefab;
            so.FindProperty("_runnerPrefab").objectReferenceValue = runnerPrefab;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(rt);
        }

        // 4. Wire Remote Co-op 3D Survivor Avatar template onto RaidAuthorityNetworkState in every Raid scene
        GameObject survivorFbx = AssetDatabase.LoadAssetAtPath<GameObject>(SurvivorFbxPath);
        RuntimeAnimatorController survivorCoopAc = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(SurvivorCoopControllerPath)
            ?? AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(SurvivorControllerPath);
        foreach (RaidAuthorityNetworkState netState in UnityEngine.Object.FindObjectsByType<RaidAuthorityNetworkState>(FindObjectsInactive.Include))
        {
            var so = new SerializedObject(netState);
            so.FindProperty("_remoteSurvivorAvatarTemplate").objectReferenceValue = survivorFbx;
            so.FindProperty("_remoteSurvivorAnimatorController").objectReferenceValue = survivorCoopAc;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(netState);
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        return updated;
    }

    private static void ApplyCharMaterials(GameObject root, Dictionary<string, Material> charMats)
    {
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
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
    }

    private static Transform FindDescendantByName(Transform root, string targetName)
    {
        if (root == null) return null;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (string.Equals(t.name, targetName, StringComparison.OrdinalIgnoreCase))
            {
                return t;
            }
        }

        return null;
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

    private sealed class MixamoClipSpec
    {
        public string RelativeFbxPath;
        public string TargetClipName;
        public bool Loop;
    }

    private static AnimationClip TryConfigureAndLoadMixamoClip(MixamoClipSpec spec)
    {
        string fullPath = MixamoAnimRoot + "/" + spec.RelativeFbxPath;
        var importer = AssetImporter.GetAtPath(fullPath) as ModelImporter;
        if (importer == null)
        {
            return null;
        }

        bool dirty = false;
        if (importer.animationType != ModelImporterAnimationType.Human)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            dirty = true;
        }
        if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
        {
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            dirty = true;
        }
        if (!importer.importAnimation)
        {
            importer.importAnimation = true;
            dirty = true;
        }
        if (dirty)
        {
            importer.SaveAndReimport();
        }

        ModelImporterClipAnimation[] defaults = importer.defaultClipAnimations;
        if (defaults != null && defaults.Length > 0)
        {
            ModelImporterClipAnimation[] existing = importer.clipAnimations;
            bool needsClipReimport = existing == null || existing.Length != defaults.Length
                || !string.Equals(existing[0].name, spec.TargetClipName, StringComparison.Ordinal)
                || existing[0].loopTime != spec.Loop
                || !existing[0].lockRootPositionXZ;
            if (needsClipReimport)
            {
                for (int i = 0; i < defaults.Length; i++)
                {
                    if (i == 0) defaults[i].name = spec.TargetClipName;
                    defaults[i].loopTime = spec.Loop;
                    defaults[i].loopPose = spec.Loop;
                    defaults[i].lockRootRotation = true;
                    defaults[i].lockRootHeightY = true;
                    defaults[i].lockRootPositionXZ = true;
                    defaults[i].keepOriginalOrientation = true;
                    defaults[i].keepOriginalPositionY = true;
                    defaults[i].keepOriginalPositionXZ = true;
                }
                importer.clipAnimations = defaults;
                importer.SaveAndReimport();
            }
        }

        return AssetDatabase.LoadAllAssetsAtPath(fullPath)
            .OfType<AnimationClip>()
            .FirstOrDefault(c => !c.name.StartsWith("__preview__", StringComparison.OrdinalIgnoreCase));
    }

    private static Dictionary<string, AnimationClip> ResolveCharacterClips(string fallbackFbxPath, MixamoClipSpec[] mixamoSpecs)
    {
        Dictionary<string, AnimationClip> resolved = LoadClipsByName(fallbackFbxPath);
        if (mixamoSpecs == null) return resolved;

        for (int i = 0; i < mixamoSpecs.Length; i++)
        {
            AnimationClip mxClip = TryConfigureAndLoadMixamoClip(mixamoSpecs[i]);
            if (mxClip != null)
            {
                resolved[mixamoSpecs[i].TargetClipName] = mxClip;
            }
        }
        return resolved;
    }

    private static AnimatorController CreateOrUpdateSurvivorAnimatorController()
    {
        var survivorMixamoSpecs = new[]
        {
            new MixamoClipSpec { RelativeFbxPath = "Survivor/MX_Survivor_Idle_Alert.fbx", TargetClipName = "Idle_Alert", Loop = true },
            new MixamoClipSpec { RelativeFbxPath = "Survivor/MX_Survivor_Walk.fbx", TargetClipName = "Walk", Loop = true },
            new MixamoClipSpec { RelativeFbxPath = "Survivor/MX_Survivor_Run.fbx", TargetClipName = "Run", Loop = true },
        };

        Dictionary<string, AnimationClip> clips = ResolveCharacterClips(SurvivorFbxPath, survivorMixamoSpecs);
        AnimationClip idleClip = RequireClip(clips, "Idle_Alert");

        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(SurvivorControllerPath) != null)
        {
            AssetDatabase.DeleteAsset(SurvivorControllerPath);
        }

        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(SurvivorControllerPath);
        controller.AddParameter(new AnimatorControllerParameter { name = "Speed", type = AnimatorControllerParameterType.Float, defaultFloat = 0f });

        AnimatorStateMachine sm = controller.layers[0].stateMachine;
        AnimatorState idleState = sm.AddState("Idle_Alert");
        idleState.motion = idleClip;
        sm.defaultState = idleState;

        if (clips.TryGetValue("Walk", out AnimationClip walkClip))
        {
            AnimatorState walkState = sm.AddState("Walk");
            walkState.motion = walkClip;
            AddTransition(idleState, walkState, 0.14f, ("Speed", AnimatorConditionMode.Greater, 0.15f));
            AddTransition(walkState, idleState, 0.16f, ("Speed", AnimatorConditionMode.Less, 0.12f));

            if (clips.TryGetValue("Run", out AnimationClip runClip))
            {
                AnimatorState runState = sm.AddState("Run");
                runState.motion = runClip;
                AddTransition(walkState, runState, 0.12f, ("Speed", AnimatorConditionMode.Greater, 3.2f));
                AddTransition(runState, walkState, 0.14f, ("Speed", AnimatorConditionMode.Less, 2.8f));
                AddTransition(runState, idleState, 0.16f, ("Speed", AnimatorConditionMode.Less, 0.12f));
            }
        }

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
        // Native +Z forward FBX -> Y=158 deg shows Viktor 3/4 toward the -Z Hub camera (clean survival look + bilateral backpack weapons!)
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
        appearance.SyncBlendShapesFromCurrentLayerStates();
        EditorUtility.SetDirty(appearance);

        // Tune Hub fill lights so Viktor's face, field jacket, cargo pants, laced boots & backpack read crisply without blown-out skin or crushed blacks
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

    private static Material BuildCharHairAlphaClip(string matName, Shader shader, string texPrefix, Color tint, float smoothness, float cutoff)
    {
        Material mat = LoadOrCreateMaterial(matName, shader);
        mat.SetColor("_BaseColor", tint);
        mat.SetFloat("_Metallic", 0.0f);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_AlphaClip", 1.0f);
        mat.SetFloat("_Cutoff", cutoff);
        mat.SetFloat("_Cull", 0.0f); // Double-sided hair cards
        mat.EnableKeyword("_ALPHATEST_ON");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;

        Texture2D albedo = LoadCharTex(texPrefix + "_Albedo");
        if (albedo != null)
        {
            mat.SetTexture("_BaseMap", albedo);
            mat.SetTextureScale("_BaseMap", Vector2.one);
        }

        mat.SetTexture("_BumpMap", null);
        mat.DisableKeyword("_NORMALMAP");
        mat.SetTexture("_MetallicGlossMap", null);
        mat.DisableKeyword("_METALLICSPECGLOSSMAP");
        mat.SetTexture("_OcclusionMap", null);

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
