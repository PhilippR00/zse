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
    private const string ResourcesEnemiesRoot = "Assets/_Project/Resources/Enemies";
    private const string ResourcesNetworkRoot = "Assets/_Project/Resources/Network";
    private const string CoopLobbyNetworkPrefabPath = ResourcesNetworkRoot + "/CoopLobbyNetworkState.prefab";
    private const string EnemiesJsonPath = "Assets/_Project/Data/enemies.json";

    private const string SurvivorFbxPath = CharModelRoot + "/Char_Survivor_Hub.fbx";
    private const string WalkerFbxPath = CharModelRoot + "/Char_Zombie_Walker.fbx";
    private const string RunnerFbxPath = CharModelRoot + "/Char_Zombie_Runner.fbx";
    private const string HowlerFbxPath = CharModelRoot + "/Char_Zombie_Howler.fbx";
    private const string RiotFbxPath = CharModelRoot + "/Char_Zombie_Riot.fbx";
    private const string CrawlerFbxPath = CharModelRoot + "/Char_Zombie_Crawler.fbx";
    private const string BruiserFbxPath = CharModelRoot + "/Char_Zombie_Bruiser.fbx";
    private const string RaiderScoutFbxPath = CharModelRoot + "/Char_Raider_Scout.fbx";
    private const string RaiderBreacherFbxPath = CharModelRoot + "/Char_Raider_Breacher.fbx";
    private const string RaiderMarksmanFbxPath = CharModelRoot + "/Char_Raider_Marksman.fbx";
    private const string RaiderLeaderFbxPath = CharModelRoot + "/Char_Raider_Leader.fbx";

    private const string SurvivorControllerPath = AnimRoot + "/AC_Survivor_Hub.controller";
    private const string SurvivorCoopControllerPath = AnimRoot + "/AC_Survivor_Coop.controller";
    private const string RaidCorePrefabPath = "Assets/_Project/Prefabs/Core/RaidCoreSystems.prefab";
    private const string WalkerControllerPath = AnimRoot + "/AC_Zombie_Walker.controller";
    private const string RunnerControllerPath = AnimRoot + "/AC_Zombie_Runner.controller";
    private const string RaiderFirearmControllerPath = AnimRoot + "/AC_Raider_Firearm.controller";
    private const string RaiderMeleeControllerPath = AnimRoot + "/AC_Raider_Melee.controller";

    private const string WalkerPrefabPath = PrefabEnemiesRoot + "/Zombie_Walker.prefab";
    private const string RunnerPrefabPath = PrefabEnemiesRoot + "/Zombie_Runner.prefab";
    private const string HowlerPrefabPath = PrefabEnemiesRoot + "/Zombie_Howler.prefab";
    private const string RiotPrefabPath = PrefabEnemiesRoot + "/Zombie_Riot.prefab";
    private const string CrawlerPrefabPath = PrefabEnemiesRoot + "/Zombie_Crawler.prefab";
    private const string BruiserPrefabPath = PrefabEnemiesRoot + "/Zombie_Bruiser.prefab";
    private const string RaiderPrefabPath = PrefabEnemiesRoot + "/Raider_Hostile.prefab";
    private const string RaiderScoutPrefabPath = PrefabEnemiesRoot + "/Raider_Scout.prefab";
    private const string RaiderBreacherPrefabPath = PrefabEnemiesRoot + "/Raider_Breacher.prefab";
    private const string RaiderMarksmanPrefabPath = PrefabEnemiesRoot + "/Raider_Marksman.prefab";
    private const string RaiderLeaderPrefabPath = PrefabEnemiesRoot + "/Raider_Leader.prefab";

    private const string HubBunkerScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";
    private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
    private const string Map02ScenePath = "Assets/_Project/Scenes/Map02_Altstadt.unity";

    public static string BuildAllV2CharactersAndMixamoAnimators()
    {
        Dictionary<string, AnimationClip> mixamoClips = ConfigureAndLoadAllMixamoClips();
        string p2a = BuildPhase2A();
        string p2b = BuildPhase2B();
        string coop = BuildCoopSurvivorAnimatorController();
        string report = BuildMixamoClipDiagnosticsReport(mixamoClips);
        Debug.Log(report);
        return $"{p2a}\n{p2b}\n{coop}\n{report}";
    }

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

        return $"CharacterOverhaulBuilder Phase 2A/V2 OK: {charMats.Count} Mat_Char_* URP PBR materials updated (0x plaster), Char_Survivor_Hub.fbx configured as valid Unity Humanoid Avatar + BlendShapes + Mixamo-only AC_Survivor_Hub.controller, and Hub_Bunker.unity updated.";
    }

    public static string BuildPhase2BV2ArchetypesWithoutSceneEdits()
    {
        EnsureFolder(CharTexRoot);
        EnsureFolder(CharMatRoot);
        EnsureFolder(AnimRoot);
        EnsureFolder(PrefabEnemiesRoot);
        EnsureFolder(ResourcesEnemiesRoot);

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        ConfigureCharacterTextureImporters();
        Dictionary<string, Material> charMats = CreateOrUpdatePhase2BMaterials();

        Dictionary<string, bool> walkerLoopFlags = BuildWalkerLoopFlags();
        Dictionary<string, bool> runnerLoopFlags = BuildRunnerLoopFlags();

        ConfigureHumanoidCharacterFbx(HowlerFbxPath, charMats, runnerLoopFlags);
        ConfigureHumanoidCharacterFbx(RiotFbxPath, charMats, walkerLoopFlags);
        ConfigureHumanoidCharacterFbx(CrawlerFbxPath, charMats, runnerLoopFlags);
        ConfigureHumanoidCharacterFbx(BruiserFbxPath, charMats, walkerLoopFlags);

        VerifyZeroPlasterNormalOnAssets(new[]
        {
            WalkerFbxPath,
            RunnerFbxPath,
            HowlerFbxPath,
            RiotFbxPath,
            CrawlerFbxPath,
            BruiserFbxPath
        });

        AnimatorController walkerAc = AssetDatabase.LoadAssetAtPath<AnimatorController>(WalkerControllerPath)
            ?? CreateOrUpdateZombieAnimatorController(WalkerFbxPath, WalkerControllerPath, isRunner: false);
        AnimatorController runnerAc = AssetDatabase.LoadAssetAtPath<AnimatorController>(RunnerControllerPath)
            ?? CreateOrUpdateZombieAnimatorController(RunnerFbxPath, RunnerControllerPath, isRunner: true);

        RebuildAllSixZombiePrefabs(walkerAc, runnerAc, charMats);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        return $"CharacterOverhaulBuilder Phase 2B v2 (no scene edits) OK: {charMats.Count} Mat_Char_* materials (0x plaster), 4 new Humanoid FBX rigs configured, 6 zombie prefabs rebuilt in {PrefabEnemiesRoot} & mirrored to {ResourcesEnemiesRoot}.";
    }

    public static string BuildRaiderV2RolesAndPrefabs()
    {
        EnsureFolder(CharTexRoot);
        EnsureFolder(CharMatRoot);
        EnsureFolder(AnimRoot);
        EnsureFolder(PrefabEnemiesRoot);
        EnsureFolder(ResourcesEnemiesRoot);

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        ConfigureCharacterTextureImporters();
        Dictionary<string, Material> charMats = CreateOrUpdatePhase2BMaterials();

        Dictionary<string, bool> raiderLoopFlags = BuildRaiderLoopFlags();
        string[] raiderFbxPaths =
        {
            RaiderScoutFbxPath,
            RaiderBreacherFbxPath,
            RaiderMarksmanFbxPath,
            RaiderLeaderFbxPath
        };

        for (int i = 0; i < raiderFbxPaths.Length; i++)
        {
            ConfigureHumanoidCharacterFbx(raiderFbxPaths[i], charMats, raiderLoopFlags);
        }

        VerifyZeroPlasterNormalOnAssets(raiderFbxPaths);

        AnimatorController raiderFirearmAc = AssetDatabase.LoadAssetAtPath<AnimatorController>(RaiderFirearmControllerPath)
            ?? CreateOrUpdateRaiderAnimatorController(RaiderScoutFbxPath, RaiderFirearmControllerPath, isFirearm: true);
        AnimatorController raiderMeleeAc = AssetDatabase.LoadAssetAtPath<AnimatorController>(RaiderMeleeControllerPath)
            ?? CreateOrUpdateRaiderAnimatorController(RaiderBreacherFbxPath, RaiderMeleeControllerPath, isFirearm: false);

        RebuildAllFourRaiderRolePrefabs(charMats, raiderFirearmAc, raiderMeleeAc);
        RebuildRaiderHostilePrefab(charMats, raiderFirearmAc, raiderMeleeAc);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        return $"CharacterOverhaulBuilder Raider V2 OK: {charMats.Count} Mat_Char_* materials (0x plaster), 4 Humanoid Raider FBXs configured, 4 role prefabs (Scout/Breacher/Marksman/Leader) + Raider_Hostile rebuilt in {PrefabEnemiesRoot} & mirrored to {ResourcesEnemiesRoot}.";
    }

    public static string BuildPhase2B()
    {
        EnsureFolder(CharTexRoot);
        EnsureFolder(CharMatRoot);
        EnsureFolder(AnimRoot);
        EnsureFolder(PrefabEnemiesRoot);
        EnsureFolder(ResourcesEnemiesRoot);

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        ConfigureCharacterTextureImporters();
        Dictionary<string, Material> charMats = CreateOrUpdatePhase2BMaterials();

        Dictionary<string, bool> walkerLoopFlags = BuildWalkerLoopFlags();
        Dictionary<string, bool> runnerLoopFlags = BuildRunnerLoopFlags();
        Dictionary<string, bool> raiderLoopFlags = BuildRaiderLoopFlags();

        ConfigureHumanoidCharacterFbx(WalkerFbxPath, charMats, walkerLoopFlags);
        ConfigureHumanoidCharacterFbx(RunnerFbxPath, charMats, runnerLoopFlags);
        ConfigureHumanoidCharacterFbx(HowlerFbxPath, charMats, runnerLoopFlags);
        ConfigureHumanoidCharacterFbx(RiotFbxPath, charMats, walkerLoopFlags);
        ConfigureHumanoidCharacterFbx(CrawlerFbxPath, charMats, runnerLoopFlags);
        ConfigureHumanoidCharacterFbx(BruiserFbxPath, charMats, walkerLoopFlags);
        ConfigureHumanoidCharacterFbx(RaiderScoutFbxPath, charMats, raiderLoopFlags);
        ConfigureHumanoidCharacterFbx(RaiderBreacherFbxPath, charMats, raiderLoopFlags);
        ConfigureHumanoidCharacterFbx(RaiderMarksmanFbxPath, charMats, raiderLoopFlags);
        ConfigureHumanoidCharacterFbx(RaiderLeaderFbxPath, charMats, raiderLoopFlags);

        VerifyZeroPlasterNormalOnAssets(new[]
        {
            WalkerFbxPath,
            RunnerFbxPath,
            HowlerFbxPath,
            RiotFbxPath,
            CrawlerFbxPath,
            BruiserFbxPath,
            RaiderScoutFbxPath,
            RaiderBreacherFbxPath,
            RaiderMarksmanFbxPath,
            RaiderLeaderFbxPath
        });

        AnimatorController walkerAc = CreateOrUpdateZombieAnimatorController(WalkerFbxPath, WalkerControllerPath, isRunner: false);
        AnimatorController runnerAc = CreateOrUpdateZombieAnimatorController(RunnerFbxPath, RunnerControllerPath, isRunner: true);
        AnimatorController raiderFirearmAc = CreateOrUpdateRaiderAnimatorController(RaiderScoutFbxPath, RaiderFirearmControllerPath, isFirearm: true);
        AnimatorController raiderMeleeAc = CreateOrUpdateRaiderAnimatorController(RaiderBreacherFbxPath, RaiderMeleeControllerPath, isFirearm: false);

        RebuildAllSixZombiePrefabs(walkerAc, runnerAc, charMats);
        RebuildAllFourRaiderRolePrefabs(charMats, raiderFirearmAc, raiderMeleeAc);
        RebuildRaiderHostilePrefab(charMats, raiderFirearmAc, raiderMeleeAc);
        EnsureCoopLobbyNetworkPrefab();

        int map01Updated = SyncSceneEnemies(Map01ScenePath, charMats, walkerAc, runnerAc, raiderFirearmAc, raiderMeleeAc);
        int map02Updated = SyncSceneEnemies(Map02ScenePath, charMats, walkerAc, runnerAc, raiderFirearmAc, raiderMeleeAc);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        return $"CharacterOverhaulBuilder Phase 2B OK: {charMats.Count} Mat_Char_* materials (0x plaster), 10 Humanoid FBX rigs & 4 AnimatorControllers built, 6 zombie prefabs + 4 Raider role prefabs + Raider_Hostile (all mirrored to Resources/Enemies) updated, scenes synced (Map01={map01Updated}, Map02={map02Updated}).";
    }

    private static Dictionary<string, bool> BuildRaiderLoopFlags()
    {
        return new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            { "Idle_Combat", true },
            { "Walk_Patrol", true },
            { "Run_Flank", true },
            { "Aim_Fire_Pistol", false },
            { "Attack_Melee", false },
            { "Hit_React", false },
            { "Death", false },
        };
    }

    private static Dictionary<string, bool> BuildWalkerLoopFlags()
    {
        return new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            { "Idle", true },
            { "Walk_Shamble", true },
            { "Chase", true },
            { "Attack_Bite", false },
            { "Hit_React", false },
            { "Death", false },
        };
    }

    private static Dictionary<string, bool> BuildRunnerLoopFlags()
    {
        return new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            { "Idle_Twitch", true },
            { "Walk_Stalk", true },
            { "Sprint_Aggressive", true },
            { "Attack_Slash", false },
            { "Hit_React", false },
            { "Death", false },
        };
    }

    private static void RebuildAllSixZombiePrefabs(
        AnimatorController walkerAc,
        AnimatorController runnerAc,
        Dictionary<string, Material> charMats)
    {
        RebuildZombiePrefab(WalkerPrefabPath, "Zombie_Walker", EnemyArchetype.Walker, WalkerFbxPath, walkerAc, charMats, radius: 0.45f, height: 1.85f, speed: 1.1f, accel: 6f, eyeHeight: 1.45f, angularSpeed: 175f);
        RebuildZombiePrefab(RunnerPrefabPath, "Zombie_Runner", EnemyArchetype.Runner, RunnerFbxPath, runnerAc, charMats, radius: 0.38f, height: 1.68f, speed: 1.9f, accel: 12f, eyeHeight: 1.38f, angularSpeed: 290f);
        RebuildZombiePrefab(HowlerPrefabPath, "Zombie_Howler", EnemyArchetype.Howler, HowlerFbxPath, runnerAc, charMats, radius: 0.36f, height: 1.84f, speed: 1.5f, accel: 9f, eyeHeight: 1.45f, angularSpeed: 290f);
        RebuildZombiePrefab(RiotPrefabPath, "Zombie_Riot", EnemyArchetype.Riot, RiotFbxPath, walkerAc, charMats, radius: 0.45f, height: 1.85f, speed: 1.0f, accel: 6f, eyeHeight: 1.45f, angularSpeed: 175f);
        RebuildZombiePrefab(CrawlerPrefabPath, "Zombie_Crawler", EnemyArchetype.Crawler, CrawlerFbxPath, runnerAc, charMats, radius: 0.38f, height: 1.08f, speed: 0.9f, accel: 10f, eyeHeight: 0.85f, angularSpeed: 220f);
        RebuildZombiePrefab(BruiserPrefabPath, "Zombie_Bruiser", EnemyArchetype.Bruiser, BruiserFbxPath, walkerAc, charMats, radius: 0.50f, height: 2.02f, speed: 1.0f, accel: 5.5f, eyeHeight: 1.68f, angularSpeed: 160f);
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
            bool isDetailNormal =
                fileName.StartsWith("T_Char_Detail_", StringComparison.OrdinalIgnoreCase) &&
                fileName.EndsWith("_Normal", StringComparison.OrdinalIgnoreCase);
            bool isV3 = fileName.StartsWith("T_Char_V3_", StringComparison.OrdinalIgnoreCase);
            bool isV3Viktor = fileName.StartsWith("T_Char_V3_Viktor_", StringComparison.OrdinalIgnoreCase);
            bool isV3HairAlbedo = isV3 && fileName.EndsWith("_Hair_Albedo", StringComparison.OrdinalIgnoreCase);
            bool isV3MaskMap = isV3 && fileName.EndsWith("_MaskMap", StringComparison.OrdinalIgnoreCase);
            bool isV3ZoneMask = isV3 && fileName.EndsWith("_ZoneMask", StringComparison.OrdinalIgnoreCase);
            bool isV3Normal = isV3 && fileName.EndsWith("_Normal", StringComparison.OrdinalIgnoreCase);
            bool isV3Albedo = isV3 && fileName.EndsWith("_Albedo", StringComparison.OrdinalIgnoreCase);

            if (isDetailNormal || isV3HairAlbedo || isV3MaskMap || isV3ZoneMask || isV3Normal || isV3Albedo)
            {
                bool v3Dirty = false;
                TextureImporterType desiredType = (isDetailNormal || isV3Normal)
                    ? TextureImporterType.NormalMap
                    : TextureImporterType.Default;
                bool desiredSrgb = isV3Albedo || isV3HairAlbedo;
                TextureWrapMode v3Wrap = isDetailNormal ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                TextureImporterCompression desiredCompression = isV3MaskMap
                    ? TextureImporterCompression.CompressedHQ
                    : TextureImporterCompression.Compressed;
                int v3MaxSize = isDetailNormal
                    ? 256
                    : (isV3ZoneMask
                        ? 512
                        : ((isV3Albedo && isV3Viktor && !isV3HairAlbedo) ? 2048 : 1024));

                if (importer.textureType != desiredType) { importer.textureType = desiredType; v3Dirty = true; }
                if (importer.sRGBTexture != desiredSrgb) { importer.sRGBTexture = desiredSrgb; v3Dirty = true; }
                if (importer.wrapMode != v3Wrap) { importer.wrapMode = v3Wrap; v3Dirty = true; }
                if (importer.textureCompression != desiredCompression) { importer.textureCompression = desiredCompression; v3Dirty = true; }
                if (importer.maxTextureSize != v3MaxSize) { importer.maxTextureSize = v3MaxSize; v3Dirty = true; }

                if (isV3MaskMap)
                {
                    if (importer.alphaSource != TextureImporterAlphaSource.FromInput) { importer.alphaSource = TextureImporterAlphaSource.FromInput; v3Dirty = true; }
                    if (importer.alphaIsTransparency) { importer.alphaIsTransparency = false; v3Dirty = true; }
                }
                else if (isV3HairAlbedo)
                {
                    if (importer.alphaSource != TextureImporterAlphaSource.FromInput) { importer.alphaSource = TextureImporterAlphaSource.FromInput; v3Dirty = true; }
                    if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; v3Dirty = true; }
                    if (importer.anisoLevel != 8) { importer.anisoLevel = 8; v3Dirty = true; }
                }
                else if (isDetailNormal || isV3Normal || isV3Albedo)
                {
                    if (importer.anisoLevel != 8) { importer.anisoLevel = 8; v3Dirty = true; }
                }

                if (v3Dirty)
                {
                    importer.SaveAndReimport();
                }

                continue;
            }

            bool isSkinHero = fileName.IndexOf("_Skin", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isEye = fileName.StartsWith("T_Char_Eye_", StringComparison.OrdinalIgnoreCase);
            bool isHairCard = fileName.IndexOf("_Hair", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              fileName.IndexOf("_Eyebrow", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isNewZombieArchetypeV2 =
                fileName.StartsWith("T_Char_Zombie_Howler_", StringComparison.OrdinalIgnoreCase) ||
                fileName.StartsWith("T_Char_Zombie_Riot_", StringComparison.OrdinalIgnoreCase) ||
                fileName.StartsWith("T_Char_Zombie_Crawler_", StringComparison.OrdinalIgnoreCase) ||
                fileName.StartsWith("T_Char_Zombie_Bruiser_", StringComparison.OrdinalIgnoreCase);
            bool isNewRaiderV2 =
                fileName.StartsWith("T_Char_Raider_Scout_", StringComparison.OrdinalIgnoreCase) ||
                fileName.StartsWith("T_Char_Raider_Breacher_", StringComparison.OrdinalIgnoreCase) ||
                fileName.StartsWith("T_Char_Raider_Marksman_", StringComparison.OrdinalIgnoreCase) ||
                fileName.StartsWith("T_Char_Raider_Leader_", StringComparison.OrdinalIgnoreCase);
            bool isBakedCharUv = fileName.StartsWith("T_Char_Viktor_", StringComparison.OrdinalIgnoreCase) ||
                                 fileName.StartsWith("T_Char_Zombie_Walker_", StringComparison.OrdinalIgnoreCase) ||
                                 fileName.StartsWith("T_Char_Zombie_Runner_", StringComparison.OrdinalIgnoreCase) ||
                                 isNewZombieArchetypeV2 ||
                                 isNewRaiderV2 ||
                                 fileName.StartsWith("T_Char_Zombie_Eyebrow", StringComparison.OrdinalIgnoreCase);
            bool isLinearAoOrMs = fileName.EndsWith("_AO", StringComparison.OrdinalIgnoreCase) ||
                                  fileName.EndsWith("_MetallicSmoothness", StringComparison.OrdinalIgnoreCase);
            TextureWrapMode desiredWrap = (isSkinHero || isEye || isHairCard || isBakedCharUv)
                ? TextureWrapMode.Clamp
                : TextureWrapMode.Repeat;
            int desiredMaxSize;
            if (isEye || isHairCard)
            {
                desiredMaxSize = 512;
            }
            else if (isNewZombieArchetypeV2 || isNewRaiderV2)
            {
                desiredMaxSize = isLinearAoOrMs ? 512 : 1024;
            }
            else
            {
                desiredMaxSize = (isSkinHero && !isLinearAoOrMs) ? 2048 : 1024;
            }
            bool dirty = false;

            if (isHairCard && !importer.alphaIsTransparency)
            {
                importer.alphaIsTransparency = true;
                dirty = true;
            }

            if (importer.textureCompression != TextureImporterCompression.Compressed)
            {
                importer.textureCompression = TextureImporterCompression.Compressed;
                dirty = true;
            }

            if (fileName.EndsWith("_Normal", StringComparison.OrdinalIgnoreCase))
            {
                if (importer.textureType != TextureImporterType.NormalMap) { importer.textureType = TextureImporterType.NormalMap; dirty = true; }
                if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
                if (importer.anisoLevel != 8) { importer.anisoLevel = 8; dirty = true; }
            }
            else if (isLinearAoOrMs)
            {
                if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
                if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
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
        Shader charPbr = Shader.Find("ZSE/CharacterPBR");
        if (charPbr == null) throw new Exception("ZSE/CharacterPBR shader not found.");

        var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

        // Character Pipeline v3 (Viktor Pilot): ZSE/CharacterPBR Skin / Cloth / Hair + glossy Eye
        dict["Mat_Char_V3_Viktor_Head"] = BuildCharV3Skin(
            "Mat_Char_V3_Viktor_Head",
            charPbr,
            albedoTexName: "T_Char_V3_Viktor_Head_Albedo",
            normalTexName: "T_Char_V3_Viktor_Head_Normal",
            maskMapTexName: "T_Char_V3_Viktor_Head_MaskMap",
            detailNormalTexName: "T_Char_Detail_SkinPores_Normal",
            bumpScale: 0.85f,
            occlusionStrength: 0.65f,
            detailTiling: 18.0f,
            detailBumpScale: 0.22f,
            sssStrength: 0.44f,
            sssColor: new Color(0.86f, 0.30f, 0.18f, 1f));

        dict["Mat_Char_V3_Viktor_Outfit"] = BuildCharV3Cloth(
            "Mat_Char_V3_Viktor_Outfit",
            charPbr,
            albedoTexName: "T_Char_V3_Viktor_Outfit_Albedo",
            normalTexName: "T_Char_V3_Viktor_Outfit_Normal",
            maskMapTexName: "T_Char_V3_Viktor_Outfit_MaskMap",
            zoneMaskTexName: "T_Char_V3_Viktor_Outfit_ZoneMask",
            detailNormalTexName: "T_Char_Detail_ClothWeave_Normal",
            bumpScale: 0.92f,
            occlusionStrength: 0.78f,
            detailTiling: 38.0f,
            detailBumpScale: 0.08f,
            sheenStrength: 0.24f,
            sheenColor: new Color(0.74f, 0.72f, 0.68f, 1f),
            patchColor: new Color(0.90f, 0.66f, 0.24f, 1f));

        dict["Mat_Char_V3_Viktor_Hair"] = BuildCharV3Hair(
            "Mat_Char_V3_Viktor_Hair",
            charPbr,
            albedoTexName: "T_Char_V3_Viktor_Hair_Albedo",
            cutoff: 0.26f,
            hairSpecStrength: 0.16f,
            hairRootShadow: 0.30f);

        dict["Mat_Char_V3_Viktor_Eye"] = BuildCharLit(
            "Mat_Char_V3_Viktor_Eye", urpLit, "T_Char_Eye_Viktor",
            Color.white, metallic: 0.0f, smoothness: 0.92f, bumpScale: 0.0f, Vector2.one, occlusionStrength: 0.0f);

        // Calibrated legacy Survivor materials retained for fallback weapons & backwards compatibility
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

        // --- Zombie Walker & Runner v2 Materials (Cycles-baked UV-PBR + Alpha-Clip Hair/Eyebrows, 0x Plaster Normal!) ---
        dict["Mat_Char_Zombie_Walker_Skin"] = BuildCharLit(
            "Mat_Char_Zombie_Walker_Skin", urpLit, "T_Char_Zombie_Walker_Skin",
            new Color(0.94f, 0.95f, 0.90f, 1f), metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.45f, Vector2.one, occlusionStrength: 0.58f);

        dict["Mat_Char_Zombie_Runner_Skin"] = BuildCharLit(
            "Mat_Char_Zombie_Runner_Skin", urpLit, "T_Char_Zombie_Runner_Skin",
            new Color(0.95f, 0.94f, 0.91f, 1f), metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.48f, Vector2.one, occlusionStrength: 0.58f);

        dict["Mat_Char_Zombie_Eye"] = BuildCharLit(
            "Mat_Char_Zombie_Eye", urpLit, "T_Char_Eye_Zombie",
            Color.white, metallic: 0.0f, smoothness: 0.82f, bumpScale: 0.0f, Vector2.one, occlusionStrength: 0.0f);

        dict["Mat_Char_Zombie_Hair"] = BuildCharHairAlphaClip(
            "Mat_Char_Zombie_Hair", urpLit, "T_Char_Zombie_Walker_Hair",
            new Color(0.94f, 0.90f, 0.86f, 1f), smoothness: 0.14f, cutoff: 0.12f);

        dict["Mat_Char_Zombie_Runner_Hair"] = BuildCharHairAlphaClip(
            "Mat_Char_Zombie_Runner_Hair", urpLit, "T_Char_Zombie_Runner_Hair",
            new Color(0.94f, 0.90f, 0.86f, 1f), smoothness: 0.14f, cutoff: 0.12f);

        dict["Mat_Char_Zombie_Eyebrow"] = BuildCharHairAlphaClip(
            "Mat_Char_Zombie_Eyebrow", urpLit, "T_Char_Zombie_Eyebrow",
            Color.white, smoothness: 0.14f, cutoff: 0.12f);

        dict["Mat_Char_Zombie_Walker_Parka"] = BuildCharLit(
            "Mat_Char_Zombie_Walker_Parka", urpLit, "T_Char_Zombie_Walker_Parka",
            Color.white, metallic: 0.0f, smoothness: 0.16f, bumpScale: 0.78f, Vector2.one, occlusionStrength: 0.68f);

        dict["Mat_Char_Zombie_Walker_Shirt"] = BuildCharLit(
            "Mat_Char_Zombie_Walker_Shirt", urpLit, "T_Char_Zombie_Walker_Shirt",
            Color.white, metallic: 0.0f, smoothness: 0.14f, bumpScale: 0.65f, Vector2.one, occlusionStrength: 0.65f);

        dict["Mat_Char_Zombie_Walker_Jeans"] = BuildCharLit(
            "Mat_Char_Zombie_Walker_Jeans", urpLit, "T_Char_Zombie_Walker_Jeans",
            Color.white, metallic: 0.0f, smoothness: 0.16f, bumpScale: 0.72f, Vector2.one, occlusionStrength: 0.65f);

        dict["Mat_Char_Zombie_BootLeather"] = BuildCharLit(
            "Mat_Char_Zombie_BootLeather", urpLit, "T_Char_Zombie_Walker_Boots",
            Color.white, metallic: 0.02f, smoothness: 0.26f, bumpScale: 0.70f, Vector2.one, occlusionStrength: 0.65f);

        dict["Mat_Char_Zombie_Runner_Hoodie"] = BuildCharLit(
            "Mat_Char_Zombie_Runner_Hoodie", urpLit, "T_Char_Zombie_Runner_Hoodie",
            Color.white, metallic: 0.0f, smoothness: 0.15f, bumpScale: 0.72f, Vector2.one, occlusionStrength: 0.68f);

        dict["Mat_Char_Zombie_Runner_Pants"] = BuildCharLit(
            "Mat_Char_Zombie_Runner_Pants", urpLit, "T_Char_Zombie_Runner_Pants",
            Color.white, metallic: 0.0f, smoothness: 0.14f, bumpScale: 0.58f, Vector2.one, occlusionStrength: 0.65f);

        dict["Mat_Char_Zombie_Runner_Stripe"] = BuildCharLit(
            "Mat_Char_Zombie_Runner_Stripe", urpLit, "T_Char_RipstopCargo_Slate",
            new Color(0.90f, 0.90f, 0.86f, 1f), metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.35f, new Vector2(3.0f, 3.0f), occlusionStrength: 0.45f);

        dict["Mat_Char_Zombie_Runner_Sneaker"] = BuildCharLit(
            "Mat_Char_Zombie_Runner_Sneaker", urpLit, "T_Char_Zombie_Runner_Sneaker",
            Color.white, metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.42f, Vector2.one, occlusionStrength: 0.65f);

        // --- Zombie Howler, Riot, Crawler & Bruiser v2 Materials (Cycles-baked UV-PBR, shared normals/MS, 0x Plaster Normal!) ---
        dict["Mat_Char_Zombie_Howler_Skin"] = BuildCharLitCustomMaps(
            "Mat_Char_Zombie_Howler_Skin", urpLit,
            "T_Char_Zombie_Howler_Skin_Albedo",
            "T_Char_Zombie_Runner_Skin_Normal",
            "T_Char_Zombie_Howler_Skin_AO",
            "T_Char_Zombie_Runner_Skin_MetallicSmoothness",
            Color.white, metallic: 0.0f, smoothness: 0.20f, bumpScale: 0.48f, Vector2.one, occlusionStrength: 0.58f);

        dict["Mat_Char_Zombie_Howler_Hair"] = BuildCharHairAlphaClip(
            "Mat_Char_Zombie_Howler_Hair", urpLit, "T_Char_Zombie_Howler_Hair",
            new Color(0.94f, 0.90f, 0.86f, 1f), smoothness: 0.14f, cutoff: 0.12f);

        dict["Mat_Char_Zombie_Howler_Shirt"] = BuildCharLit(
            "Mat_Char_Zombie_Howler_Shirt", urpLit, "T_Char_Zombie_Howler_Shirt",
            Color.white, metallic: 0.0f, smoothness: 0.15f, bumpScale: 0.72f, Vector2.one, occlusionStrength: 0.68f);

        dict["Mat_Char_Zombie_Howler_Jeans"] = BuildCharLitCustomMaps(
            "Mat_Char_Zombie_Howler_Jeans", urpLit,
            "T_Char_Zombie_Howler_Jeans_Albedo",
            "T_Char_Zombie_Walker_Jeans_Normal",
            "T_Char_Zombie_Howler_Jeans_AO",
            null,
            Color.white, metallic: 0.0f, smoothness: 0.16f, bumpScale: 0.72f, Vector2.one, occlusionStrength: 0.65f);

        dict["Mat_Char_Zombie_Riot_Skin"] = BuildCharLitCustomMaps(
            "Mat_Char_Zombie_Riot_Skin", urpLit,
            "T_Char_Zombie_Riot_Skin_Albedo",
            "T_Char_Zombie_Walker_Skin_Normal",
            "T_Char_Zombie_Riot_Skin_AO",
            "T_Char_Zombie_Walker_Skin_MetallicSmoothness",
            Color.white, metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.45f, Vector2.one, occlusionStrength: 0.58f);

        dict["Mat_Char_Zombie_Riot_Helmet"] = BuildCharLit(
            "Mat_Char_Zombie_Riot_Helmet", urpLit, "T_Char_Zombie_Riot_Helmet",
            Color.white, metallic: 0.14f, smoothness: 0.38f, bumpScale: 0.55f, Vector2.one, occlusionStrength: 0.70f);

        dict["Mat_Char_Zombie_Riot_Visor"] = BuildCharSolid(
            "Mat_Char_Zombie_Riot_Visor", urpLit, new Color(0.05f, 0.065f, 0.09f, 1f), metallic: 0.22f, smoothness: 0.78f);

        dict["Mat_Char_Zombie_Riot_Vest"] = BuildCharLit(
            "Mat_Char_Zombie_Riot_Vest", urpLit, "T_Char_Zombie_Riot_Vest",
            Color.white, metallic: 0.06f, smoothness: 0.28f, bumpScale: 0.75f, Vector2.one, occlusionStrength: 0.72f);

        dict["Mat_Char_Zombie_Riot_Uniform"] = BuildCharLitCustomMaps(
            "Mat_Char_Zombie_Riot_Uniform", urpLit,
            "T_Char_Zombie_Riot_Uniform_Albedo",
            "T_Char_Zombie_Walker_Jeans_Normal",
            "T_Char_Zombie_Riot_Uniform_AO",
            null,
            Color.white, metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.68f, Vector2.one, occlusionStrength: 0.65f);

        dict["Mat_Char_Zombie_Crawler_Skin"] = BuildCharLitCustomMaps(
            "Mat_Char_Zombie_Crawler_Skin", urpLit,
            "T_Char_Zombie_Crawler_Skin_Albedo",
            "T_Char_Zombie_Runner_Skin_Normal",
            "T_Char_Zombie_Crawler_Skin_AO",
            "T_Char_Zombie_Runner_Skin_MetallicSmoothness",
            Color.white, metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.48f, Vector2.one, occlusionStrength: 0.60f);

        dict["Mat_Char_Zombie_Crawler_Hair"] = BuildCharHairAlphaClip(
            "Mat_Char_Zombie_Crawler_Hair", urpLit, "T_Char_Zombie_Crawler_Hair",
            new Color(0.94f, 0.90f, 0.86f, 1f), smoothness: 0.14f, cutoff: 0.12f);

        dict["Mat_Char_Zombie_Crawler_Hoodie"] = BuildCharLitCustomMaps(
            "Mat_Char_Zombie_Crawler_Hoodie", urpLit,
            "T_Char_Zombie_Crawler_Hoodie_Albedo",
            "T_Char_Zombie_Runner_Hoodie_Normal",
            "T_Char_Zombie_Crawler_Hoodie_AO",
            null,
            Color.white, metallic: 0.0f, smoothness: 0.15f, bumpScale: 0.72f, Vector2.one, occlusionStrength: 0.68f);

        dict["Mat_Char_Zombie_Crawler_Jeans"] = BuildCharLitCustomMaps(
            "Mat_Char_Zombie_Crawler_Jeans", urpLit,
            "T_Char_Zombie_Crawler_Jeans_Albedo",
            "T_Char_Zombie_Walker_Jeans_Normal",
            "T_Char_Zombie_Crawler_Jeans_AO",
            null,
            Color.white, metallic: 0.0f, smoothness: 0.16f, bumpScale: 0.72f, Vector2.one, occlusionStrength: 0.66f);

        dict["Mat_Char_Zombie_Bruiser_Skin"] = BuildCharLitCustomMaps(
            "Mat_Char_Zombie_Bruiser_Skin", urpLit,
            "T_Char_Zombie_Bruiser_Skin_Albedo",
            "T_Char_Zombie_Walker_Skin_Normal",
            "T_Char_Zombie_Bruiser_Skin_AO",
            "T_Char_Zombie_Walker_Skin_MetallicSmoothness",
            Color.white, metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.48f, Vector2.one, occlusionStrength: 0.58f);

        dict["Mat_Char_Zombie_Bruiser_Hair"] = BuildCharHairAlphaClip(
            "Mat_Char_Zombie_Bruiser_Hair", urpLit, "T_Char_Zombie_Bruiser_Hair",
            new Color(0.94f, 0.90f, 0.86f, 1f), smoothness: 0.14f, cutoff: 0.12f);

        dict["Mat_Char_Zombie_Bruiser_Coveralls"] = BuildCharLit(
            "Mat_Char_Zombie_Bruiser_Coveralls", urpLit, "T_Char_Zombie_Bruiser_Coveralls",
            Color.white, metallic: 0.0f, smoothness: 0.20f, bumpScale: 0.75f, Vector2.one, occlusionStrength: 0.68f);

        dict["Mat_Char_Zombie_Bruiser_ToolBelt"] = BuildCharLitCustomMaps(
            "Mat_Char_Zombie_Bruiser_ToolBelt", urpLit,
            "T_Char_Zombie_Bruiser_ToolBelt_Albedo",
            "T_Char_WornLeather_Rust_Normal",
            "T_Char_Zombie_Bruiser_ToolBelt_AO",
            null,
            Color.white, metallic: 0.06f, smoothness: 0.32f, bumpScale: 0.70f, Vector2.one, occlusionStrength: 0.68f);

        dict["Mat_Char_Zombie_Bruiser_Harness"] = BuildCharLitCustomMaps(
            "Mat_Char_Zombie_Bruiser_Harness", urpLit,
            "T_Char_Zombie_Bruiser_Harness_Albedo",
            "T_Char_CorduraNylon_Slate_Normal",
            "T_Char_Zombie_Bruiser_Harness_AO",
            null,
            Color.white, metallic: 0.02f, smoothness: 0.22f, bumpScale: 0.65f, Vector2.one, occlusionStrength: 0.65f);

        // --- Hostile Raider V2 Role Materials (Scout, Breacher, Marksman, Leader — Cycles-baked UV-PBR, shared normals, 0x Plaster!) ---
        dict["Mat_Char_Raider_Skin"] = BuildCharLit(
            "Mat_Char_Raider_Skin", urpLit, "T_Char_Raider_Skin",
            Color.white, metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.45f, Vector2.one, occlusionStrength: 0.55f);

        // Scout
        dict["Mat_Char_Raider_Scout_Jacket"] = BuildCharLitCustomMaps(
            "Mat_Char_Raider_Scout_Jacket", urpLit,
            "T_Char_Raider_Scout_Jacket_Albedo",
            "T_Char_WaxedCanvas_Olive_Normal",
            "T_Char_Raider_Scout_Jacket_AO",
            null,
            Color.white, metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.80f, Vector2.one, occlusionStrength: 0.68f);

        dict["Mat_Char_Raider_Scout_Pants"] = BuildCharLitCustomMaps(
            "Mat_Char_Raider_Scout_Pants", urpLit,
            "T_Char_Raider_Scout_Pants_Albedo",
            "T_Char_RipstopCargo_Slate_Normal",
            "T_Char_Raider_Scout_Pants_AO",
            null,
            Color.white, metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.75f, Vector2.one, occlusionStrength: 0.65f);

        dict["Mat_Char_Raider_Scout_Rig"] = BuildCharLitCustomMaps(
            "Mat_Char_Raider_Scout_Rig", urpLit,
            "T_Char_Raider_Scout_Rig_Albedo",
            "T_Char_CorduraNylon_Slate_Normal",
            "T_Char_Raider_Scout_Rig_AO",
            null,
            Color.white, metallic: 0.04f, smoothness: 0.28f, bumpScale: 0.65f, Vector2.one, occlusionStrength: 0.70f);

        dict["Mat_Char_Raider_Scout_Cap"] = BuildCharLitCustomMaps(
            "Mat_Char_Raider_Scout_Cap", urpLit,
            "T_Char_Raider_Scout_Cap_Albedo",
            "T_Char_CorduraNylon_Slate_Normal",
            "T_Char_Raider_Scout_Cap_AO",
            null,
            Color.white, metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.55f, Vector2.one, occlusionStrength: 0.65f);

        // Breacher
        dict["Mat_Char_Raider_Breacher_Hoodie"] = BuildCharLitCustomMaps(
            "Mat_Char_Raider_Breacher_Hoodie", urpLit,
            "T_Char_Raider_Breacher_Hoodie_Albedo",
            "T_Char_RipstopCargo_Slate_Normal",
            "T_Char_Raider_Breacher_Hoodie_AO",
            null,
            Color.white, metallic: 0.0f, smoothness: 0.20f, bumpScale: 0.78f, Vector2.one, occlusionStrength: 0.68f);

        dict["Mat_Char_Raider_Breacher_Pants"] = BuildCharLitCustomMaps(
            "Mat_Char_Raider_Breacher_Pants", urpLit,
            "T_Char_Raider_Breacher_Pants_Albedo",
            "T_Char_RipstopCargo_Slate_Normal",
            "T_Char_Raider_Breacher_Pants_AO",
            null,
            Color.white, metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.75f, Vector2.one, occlusionStrength: 0.65f);

        dict["Mat_Char_Raider_Breacher_Vest"] = BuildCharLitCustomMaps(
            "Mat_Char_Raider_Breacher_Vest", urpLit,
            "T_Char_Raider_Breacher_Vest_Albedo",
            "T_Char_CorduraNylon_Slate_Normal",
            "T_Char_Raider_Breacher_Vest_AO",
            null,
            Color.white, metallic: 0.04f, smoothness: 0.28f, bumpScale: 0.65f, Vector2.one, occlusionStrength: 0.70f);

        // Marksman
        dict["Mat_Char_Raider_Marksman_Parka"] = BuildCharLitCustomMaps(
            "Mat_Char_Raider_Marksman_Parka", urpLit,
            "T_Char_Raider_Marksman_Parka_Albedo",
            "T_Char_WaxedCanvas_Olive_Normal",
            "T_Char_Raider_Marksman_Parka_AO",
            null,
            Color.white, metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.80f, Vector2.one, occlusionStrength: 0.68f);

        dict["Mat_Char_Raider_Marksman_Pants"] = BuildCharLitCustomMaps(
            "Mat_Char_Raider_Marksman_Pants", urpLit,
            "T_Char_Raider_Marksman_Pants_Albedo",
            "T_Char_RipstopCargo_Slate_Normal",
            "T_Char_Raider_Marksman_Pants_AO",
            null,
            Color.white, metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.75f, Vector2.one, occlusionStrength: 0.65f);

        dict["Mat_Char_Raider_Marksman_Rig"] = BuildCharLitCustomMaps(
            "Mat_Char_Raider_Marksman_Rig", urpLit,
            "T_Char_Raider_Marksman_Rig_Albedo",
            "T_Char_CorduraNylon_Slate_Normal",
            "T_Char_Raider_Marksman_Rig_AO",
            null,
            Color.white, metallic: 0.04f, smoothness: 0.28f, bumpScale: 0.65f, Vector2.one, occlusionStrength: 0.70f);

        dict["Mat_Char_Raider_Marksman_Pack"] = BuildCharLitCustomMaps(
            "Mat_Char_Raider_Marksman_Pack", urpLit,
            "T_Char_Raider_Marksman_Pack_Albedo",
            "T_Char_WaxedCanvas_Olive_Normal",
            "T_Char_Raider_Marksman_Pack_AO",
            null,
            Color.white, metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.68f, Vector2.one, occlusionStrength: 0.70f);

        // Leader
        dict["Mat_Char_Raider_Leader_Jacket"] = BuildCharLitCustomMaps(
            "Mat_Char_Raider_Leader_Jacket", urpLit,
            "T_Char_Raider_Leader_Jacket_Albedo",
            "T_Char_WaxedCanvas_Olive_Normal",
            "T_Char_Raider_Leader_Jacket_AO",
            null,
            Color.white, metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.80f, Vector2.one, occlusionStrength: 0.68f);

        dict["Mat_Char_Raider_Leader_Pants"] = BuildCharLitCustomMaps(
            "Mat_Char_Raider_Leader_Pants", urpLit,
            "T_Char_Raider_Leader_Pants_Albedo",
            "T_Char_RipstopCargo_Slate_Normal",
            "T_Char_Raider_Leader_Pants_AO",
            null,
            Color.white, metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.75f, Vector2.one, occlusionStrength: 0.65f);

        dict["Mat_Char_Raider_Leader_Armor"] = BuildCharLitCustomMaps(
            "Mat_Char_Raider_Leader_Armor", urpLit,
            "T_Char_Raider_Leader_Armor_Albedo",
            "T_Char_CorduraNylon_Slate_Normal",
            "T_Char_Raider_Leader_Armor_AO",
            null,
            Color.white, metallic: 0.12f, smoothness: 0.34f, bumpScale: 0.68f, Vector2.one, occlusionStrength: 0.72f);

        dict["Mat_Char_Raider_Leader_Helmet"] = BuildCharLitCustomMaps(
            "Mat_Char_Raider_Leader_Helmet", urpLit,
            "T_Char_Raider_Leader_Helmet_Albedo",
            "T_Char_CorduraNylon_Slate_Normal",
            "T_Char_Raider_Leader_Helmet_AO",
            null,
            Color.white, metallic: 0.20f, smoothness: 0.42f, bumpScale: 0.42f, Vector2.one, occlusionStrength: 0.72f);

        dict["Mat_Char_Raider_Leader_Pack"] = BuildCharLitCustomMaps(
            "Mat_Char_Raider_Leader_Pack", urpLit,
            "T_Char_Raider_Leader_Pack_Albedo",
            "T_Char_CorduraNylon_Slate_Normal",
            "T_Char_Raider_Leader_Pack_AO",
            null,
            Color.white, metallic: 0.0f, smoothness: 0.24f, bumpScale: 0.66f, Vector2.one, occlusionStrength: 0.70f);

        // Shared legacy-named Raider materials mapped directly onto active shared PBR textures
        dict["Mat_Char_Raider_Firearm_Parka"] = BuildCharLit(
            "Mat_Char_Raider_Firearm_Parka", urpLit, "T_Char_WaxedCanvas_Olive",
            Color.white, metallic: 0.0f, smoothness: 0.22f, bumpScale: 0.75f, new Vector2(2.4f, 2.4f), occlusionStrength: 0.65f);

        dict["Mat_Char_Raider_Firearm_Pants"] = BuildCharLit(
            "Mat_Char_Raider_Firearm_Pants", urpLit, "T_Char_RipstopCargo_Slate",
            Color.white, metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.68f, new Vector2(2.6f, 2.6f), occlusionStrength: 0.60f);

        dict["Mat_Char_Raider_Firearm_Rig"] = BuildCharLit(
            "Mat_Char_Raider_Firearm_Rig", urpLit, "T_Char_CorduraNylon_Slate",
            Color.white, metallic: 0.04f, smoothness: 0.28f, bumpScale: 0.65f, new Vector2(3.0f, 3.0f), occlusionStrength: 0.65f);

        dict["Mat_Char_Raider_Melee_Hoodie"] = BuildCharLit(
            "Mat_Char_Raider_Melee_Hoodie", urpLit, "T_Char_RipstopCargo_Slate",
            new Color(0.36f, 0.42f, 0.48f, 1f), metallic: 0.0f, smoothness: 0.20f, bumpScale: 0.72f, new Vector2(2.6f, 2.6f), occlusionStrength: 0.65f);

        dict["Mat_Char_Raider_Melee_Hood"] = BuildCharLit(
            "Mat_Char_Raider_Melee_Hood", urpLit, "T_Char_RipstopCargo_Slate",
            new Color(0.36f, 0.42f, 0.48f, 1f), metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.72f, new Vector2(2.6f, 2.6f), occlusionStrength: 0.65f);

        dict["Mat_Char_Raider_Melee_Pants"] = BuildCharLit(
            "Mat_Char_Raider_Melee_Pants", urpLit, "T_Char_RipstopCargo_Slate",
            Color.white, metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.68f, new Vector2(2.6f, 2.6f), occlusionStrength: 0.60f);

        dict["Mat_Char_Raider_Melee_Rig"] = BuildCharLit(
            "Mat_Char_Raider_Melee_Rig", urpLit, "T_Char_CorduraNylon_Slate",
            Color.white, metallic: 0.04f, smoothness: 0.28f, bumpScale: 0.65f, new Vector2(3.0f, 3.0f), occlusionStrength: 0.65f);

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
            "Mat_Char_Raider_Mask", urpLit, "T_Char_CorduraNylon_Slate",
            new Color(0.18f, 0.19f, 0.21f, 1f), metallic: 0.0f, smoothness: 0.18f, bumpScale: 0.55f, new Vector2(3.0f, 3.0f), occlusionStrength: 0.65f);

        dict["Mat_Char_Raider_Bandana"] = BuildCharLit(
            "Mat_Char_Raider_Bandana", urpLit, "T_Char_RipstopCargo_Slate",
            new Color(0.32f, 0.20f, 0.18f, 1f), metallic: 0.02f, smoothness: 0.22f, bumpScale: 0.55f, new Vector2(2.6f, 2.6f), occlusionStrength: 0.65f);

        dict["Mat_Char_Raider_Visor"] = BuildCharSolid(
            "Mat_Char_Raider_Visor", urpLit, new Color(0.06f, 0.07f, 0.09f, 1f), metallic: 0.18f, smoothness: 0.78f);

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
        importer.importAnimation = false;
        importer.humanDescription = new HumanDescription();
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

    private static AvatarMask CreateOrUpdateUpperBodyMask(string maskFileName)
    {
        string maskPath = AnimRoot + "/" + maskFileName;
        AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(maskPath);
        bool isNew = mask == null;
        if (isNew)
        {
            mask = new AvatarMask();
        }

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

        if (isNew)
        {
            AssetDatabase.CreateAsset(mask, maskPath);
        }
        else
        {
            EditorUtility.SetDirty(mask);
        }

        return mask;
    }

    private static AnimatorController LoadOrResetAnimatorController(string controllerPath)
    {
        AnimatorController existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if (existing == null)
        {
            return AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        }

        UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(controllerPath);
        for (int i = 0; i < subAssets.Length; i++)
        {
            if (subAssets[i] != null && subAssets[i] != existing)
            {
                AssetDatabase.RemoveObjectFromAsset(subAssets[i]);
                UnityEngine.Object.DestroyImmediate(subAssets[i], allowDestroyingAssets: true);
            }
        }

        for (int i = existing.layers.Length - 1; i >= 1; i--)
        {
            existing.RemoveLayer(i);
        }

        for (int i = existing.parameters.Length - 1; i >= 0; i--)
        {
            existing.RemoveParameter(i);
        }

        var freshSm = new AnimatorStateMachine
        {
            name = "Base Layer",
            hideFlags = HideFlags.HideInHierarchy
        };
        AssetDatabase.AddObjectToAsset(freshSm, existing);
        AnimatorControllerLayer[] layers = existing.layers;
        layers[0].stateMachine = freshSm;
        existing.layers = layers;
        EditorUtility.SetDirty(existing);
        return existing;
    }

    private static AnimatorController CreateOrUpdateZombieAnimatorController(string fbxPath, string controllerPath, bool isRunner)
    {
        Dictionary<string, AnimationClip> clips = ConfigureAndLoadAllMixamoClips();
        AvatarMask upperBodyMask = CreateOrUpdateUpperBodyMask("Mask_Zombie_UpperBody.mask");
        AnimatorController controller = LoadOrResetAnimatorController(controllerPath);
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

        // 1D Stride-Matched Locomotion BlendTree with Horde CycleOffset + MirrorGait (100% Mixamo)
        AnimatorState stLocomotion = controller.CreateBlendTreeInController("Locomotion", out BlendTree locoTree, 0);
        locoTree.blendType = BlendTreeType.Simple1D;
        locoTree.blendParameter = "Speed";
        locoTree.useAutomaticThresholds = false;

        if (!isRunner)
        {
            locoTree.AddChild(RequireMixamoClip(clips, "Idle"), 0.0f);
            locoTree.AddChild(RequireMixamoClip(clips, "Walk_Shamble"), 1.10f);
            locoTree.AddChild(RequireMixamoClip(clips, "Chase"), 1.85f);
        }
        else
        {
            locoTree.AddChild(RequireMixamoClip(clips, "Idle_Twitch"), 0.0f);
            locoTree.AddChild(RequireMixamoClip(clips, "Walk_Stalk"), 1.90f);
            locoTree.AddChild(RequireMixamoClip(clips, "Sprint_Aggressive"), 5.20f);
        }

        stLocomotion.iKOnFeet = true;
        stLocomotion.speedParameterActive = true;
        stLocomotion.speedParameter = "MoveAnimSpeed";
        stLocomotion.cycleOffsetParameterActive = true;
        stLocomotion.cycleOffsetParameter = "CycleOffset";
        stLocomotion.mirrorParameterActive = true;
        stLocomotion.mirrorParameter = "MirrorGait";
        sm.defaultState = stLocomotion;

        string attackClipName = isRunner ? "Attack_Slash" : "Attack_Bite";
        AnimatorState stAttack = sm.AddState(attackClipName);
        stAttack.motion = RequireMixamoClip(clips, attackClipName);
        stAttack.iKOnFeet = true;
        stAttack.mirrorParameterActive = true;
        stAttack.mirrorParameter = "MirrorGait";

        AnimatorState stDeath = sm.AddState("Death");
        stDeath.motion = RequireMixamoClip(clips, "Death");
        stDeath.speed = 1.75f;
        stDeath.mirrorParameterActive = true;
        stDeath.mirrorParameter = "MirrorGait";

        AddAnyTransition(sm, stAttack, 0.12f, ("Attack", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddAnyTransition(sm, stDeath, 0.14f, ("IsDead", AnimatorConditionMode.If, 0f));
        AddExitTransition(stAttack, stLocomotion, 0.16f);
        AddTransition(stDeath, stLocomotion, 0.18f, ("IsDead", AnimatorConditionMode.IfNot, 0f));

        // Layer 1: UpperBody_Combat (Override hit-flinch without freezing leg stride)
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
        stUpperHit.motion = RequireMixamoClip(clips, "Hit_React");
        stUpperHit.iKOnFeet = true;
        stUpperHit.mirrorParameterActive = true;
        stUpperHit.mirrorParameter = "MirrorGait";

        AnimatorStateTransition anyToHit = upperSm.AddAnyStateTransition(stUpperHit);
        anyToHit.hasExitTime = false;
        anyToHit.canTransitionToSelf = true;
        anyToHit.duration = 0.06f;
        anyToHit.AddCondition(AnimatorConditionMode.If, 0f, "Hit");
        anyToHit.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

        AddExitTransition(stUpperHit, stUpperEmpty, 0.14f);
        AddTransition(stUpperHit, stUpperEmpty, 0.05f, ("IsDead", AnimatorConditionMode.If, 0f));

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return controller;
    }

    /// <summary>
    /// Builds dedicated AC_Survivor_Coop.controller using 100% Adobe Mixamo Humanoid clips:
    /// Base Layer (iKPass=true): 1D Locomotion BlendTree + 1D Locomotion_Rifle BlendTree + Downed_Idle + Death.
    /// Layer 1 UpperBody_Combat (Mask_Survivor_UpperBody.mask, Override): Aim_Pistol, Aim_Rifle,
    /// Fire_Pistol, Fire_Rifle, Melee_Swing, Hit_React — cleanly cleared on Downed/Dead.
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

            AssetDatabase.ImportAsset(RaidCorePrefabPath, ImportAssetOptions.ForceUpdate);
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
        return $"Mixamo Overhaul OK: Created {SurvivorCoopControllerPath} ({coopAc.layers[0].stateMachine.states.Length} Base states + UpperBody_Combat) and wired RaidCoreSystems.prefab + {scenesWired} raid scenes.";
    }

    private static AnimatorController CreateOrUpdateCoopSurvivorAnimatorController()
    {
        Dictionary<string, AnimationClip> clips = ConfigureAndLoadAllMixamoClips();
        AvatarMask upperBodyMask = CreateOrUpdateUpperBodyMask("Mask_Survivor_UpperBody.mask");
        AnimatorController controller = LoadOrResetAnimatorController(SurvivorCoopControllerPath);
        controller.AddParameter(new AnimatorControllerParameter { name = "Speed", type = AnimatorControllerParameterType.Float, defaultFloat = 0f });
        controller.AddParameter(new AnimatorControllerParameter { name = "MoveAnimSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        controller.AddParameter(new AnimatorControllerParameter { name = "WeaponStance", type = AnimatorControllerParameterType.Int, defaultInt = 0 });
        controller.AddParameter(new AnimatorControllerParameter { name = "IsAiming", type = AnimatorControllerParameterType.Bool, defaultBool = false });
        controller.AddParameter(new AnimatorControllerParameter { name = "Fire", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "AttackMelee", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "Hit", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "IsDowned", type = AnimatorControllerParameterType.Bool, defaultBool = false });
        controller.AddParameter(new AnimatorControllerParameter { name = "IsDead", type = AnimatorControllerParameterType.Bool, defaultBool = false });

        // Base Layer (iKPass = true for LookAt & Slope Foot-IK)
        AnimatorControllerLayer[] baseLayers = controller.layers;
        baseLayers[0].iKPass = true;
        controller.layers = baseLayers;

        AnimatorStateMachine sm = controller.layers[0].stateMachine;

        AnimatorState stLocomotion = controller.CreateBlendTreeInController("Locomotion", out BlendTree locoTree, 0);
        locoTree.blendType = BlendTreeType.Simple1D;
        locoTree.blendParameter = "Speed";
        locoTree.useAutomaticThresholds = false;
        locoTree.AddChild(RequireMixamoClip(clips, "Idle_Alert"), 0.0f);
        locoTree.AddChild(RequireMixamoClip(clips, "Walk"), 1.8f);
        locoTree.AddChild(RequireMixamoClip(clips, "Run"), 5.2f);
        stLocomotion.iKOnFeet = true;
        stLocomotion.speedParameterActive = true;
        stLocomotion.speedParameter = "MoveAnimSpeed";
        sm.defaultState = stLocomotion;

        AnimatorState stLocoRifle = controller.CreateBlendTreeInController("Locomotion_Rifle", out BlendTree rifleTree, 0);
        rifleTree.blendType = BlendTreeType.Simple1D;
        rifleTree.blendParameter = "Speed";
        rifleTree.useAutomaticThresholds = false;
        rifleTree.AddChild(RequireMixamoClip(clips, "Rifle_Idle"), 0.0f);
        rifleTree.AddChild(RequireMixamoClip(clips, "Rifle_Walk"), 1.8f);
        rifleTree.AddChild(RequireMixamoClip(clips, "Rifle_Run"), 5.2f);
        stLocoRifle.iKOnFeet = true;
        stLocoRifle.speedParameterActive = true;
        stLocoRifle.speedParameter = "MoveAnimSpeed";

        AnimatorState stDowned = sm.AddState("Downed_Idle");
        stDowned.motion = RequireMixamoClip(clips, "Downed_Idle");

        AnimatorState stDeath = sm.AddState("Death");
        stDeath.motion = RequireMixamoClip(clips, "Survivor_Death");
        stDeath.speed = 1.65f;

        // Stance transitions (2H Rifle/SMG/Shotgun vs 1H Pistol/Melee)
        AddTransition(stLocomotion, stLocoRifle, 0.14f, ("WeaponStance", AnimatorConditionMode.Equals, 2f));
        AddTransition(stLocoRifle, stLocomotion, 0.14f, ("WeaponStance", AnimatorConditionMode.NotEqual, 2f));

        // Downed & Death transitions
        AddAnyTransition(sm, stDowned, 0.14f, ("IsDowned", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddTransition(stDowned, stLocomotion, 0.16f, ("IsDowned", AnimatorConditionMode.IfNot, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddAnyTransition(sm, stDeath, 0.10f, ("IsDead", AnimatorConditionMode.If, 0f));
        AddTransition(stDeath, stLocomotion, 0.15f, ("IsDead", AnimatorConditionMode.IfNot, 0f));

        // Layer 1: UpperBody_Combat (Override)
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

        AnimatorState stAimPistol = upperSm.AddState("Aim_Pistol");
        stAimPistol.motion = RequireMixamoClip(clips, "Pistol_Aim");
        stAimPistol.iKOnFeet = true;

        AnimatorState stAimRifle = upperSm.AddState("Aim_Rifle");
        stAimRifle.motion = RequireMixamoClip(clips, "Rifle_Idle");
        stAimRifle.iKOnFeet = true;

        AnimatorState stFirePistol = upperSm.AddState("Fire_Pistol");
        stFirePistol.motion = RequireMixamoClip(clips, "Pistol_Shoot");
        stFirePistol.iKOnFeet = true;

        AnimatorState stFireRifle = upperSm.AddState("Fire_Rifle");
        stFireRifle.motion = RequireMixamoClip(clips, "Rifle_Aim_Fire");
        stFireRifle.iKOnFeet = true;

        AnimatorState stMeleeSwing = upperSm.AddState("Melee_Swing");
        stMeleeSwing.motion = RequireMixamoClip(clips, "Melee_Swing");
        stMeleeSwing.iKOnFeet = true;

        AnimatorState stHitReact = upperSm.AddState("Hit_React");
        stHitReact.motion = RequireMixamoClip(clips, "Hit_React");
        stHitReact.iKOnFeet = true;

        // Aiming transitions
        AddTransition(stUpperEmpty, stAimPistol, 0.10f,
            ("WeaponStance", AnimatorConditionMode.Equals, 1f),
            ("IsAiming", AnimatorConditionMode.If, 0f),
            ("IsDowned", AnimatorConditionMode.IfNot, 0f),
            ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddTransition(stAimPistol, stUpperEmpty, 0.12f, ("IsAiming", AnimatorConditionMode.IfNot, 0f));
        AddTransition(stAimPistol, stUpperEmpty, 0.10f, ("WeaponStance", AnimatorConditionMode.NotEqual, 1f));

        AddTransition(stUpperEmpty, stAimRifle, 0.10f,
            ("WeaponStance", AnimatorConditionMode.Equals, 2f),
            ("IsAiming", AnimatorConditionMode.If, 0f),
            ("IsDowned", AnimatorConditionMode.IfNot, 0f),
            ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddTransition(stAimRifle, stUpperEmpty, 0.12f, ("IsAiming", AnimatorConditionMode.IfNot, 0f));
        AddTransition(stAimRifle, stUpperEmpty, 0.10f, ("WeaponStance", AnimatorConditionMode.NotEqual, 2f));

        // One-shot combat triggers (AnyState -> UpperBody action -> UpperBody_Empty)
        AddAnyTransitionAllowSelf(upperSm, stFirePistol, 0.04f,
            ("Fire", AnimatorConditionMode.If, 0f),
            ("WeaponStance", AnimatorConditionMode.Equals, 1f),
            ("IsDowned", AnimatorConditionMode.IfNot, 0f),
            ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddExitTransition(stFirePistol, stUpperEmpty, 0.08f);

        AddAnyTransitionAllowSelf(upperSm, stFireRifle, 0.04f,
            ("Fire", AnimatorConditionMode.If, 0f),
            ("WeaponStance", AnimatorConditionMode.Equals, 2f),
            ("IsDowned", AnimatorConditionMode.IfNot, 0f),
            ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddExitTransition(stFireRifle, stUpperEmpty, 0.08f);

        AddAnyTransitionAllowSelf(upperSm, stMeleeSwing, 0.05f,
            ("AttackMelee", AnimatorConditionMode.If, 0f),
            ("IsDowned", AnimatorConditionMode.IfNot, 0f),
            ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddExitTransition(stMeleeSwing, stUpperEmpty, 0.10f);

        AddAnyTransitionAllowSelf(upperSm, stHitReact, 0.04f,
            ("Hit", AnimatorConditionMode.If, 0f),
            ("IsDowned", AnimatorConditionMode.IfNot, 0f),
            ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddExitTransition(stHitReact, stUpperEmpty, 0.10f);

        // Immediate clear on Downed or Dead from every active upper-body state
        AnimatorState[] upperStates = { stAimPistol, stAimRifle, stFirePistol, stFireRifle, stMeleeSwing, stHitReact };
        for (int i = 0; i < upperStates.Length; i++)
        {
            AddTransition(upperStates[i], stUpperEmpty, 0.05f, ("IsDowned", AnimatorConditionMode.If, 0f));
            AddTransition(upperStates[i], stUpperEmpty, 0.05f, ("IsDead", AnimatorConditionMode.If, 0f));
        }

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return controller;
    }

    private static AnimatorController CreateOrUpdateRaiderAnimatorController(string fbxPath, string controllerPath, bool isFirearm)
    {
        Dictionary<string, AnimationClip> clips = ConfigureAndLoadAllMixamoClips();
        AvatarMask upperBodyMask = CreateOrUpdateUpperBodyMask("Mask_Raider_UpperBody.mask");
        AnimatorController controller = LoadOrResetAnimatorController(controllerPath);
        controller.AddParameter(new AnimatorControllerParameter { name = "Speed", type = AnimatorControllerParameterType.Float, defaultFloat = 0f });
        controller.AddParameter(new AnimatorControllerParameter { name = "MoveAnimSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        controller.AddParameter(new AnimatorControllerParameter { name = "IsAiming", type = AnimatorControllerParameterType.Bool, defaultBool = false });
        controller.AddParameter(new AnimatorControllerParameter { name = "Fire", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "AttackMelee", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "Hit", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "IsDead", type = AnimatorControllerParameterType.Bool, defaultBool = false });

        // Base Layer (iKPass = true) with 1D Stride-Matched Locomotion BlendTree + Death
        AnimatorControllerLayer[] baseLayers = controller.layers;
        baseLayers[0].iKPass = true;
        controller.layers = baseLayers;

        AnimatorStateMachine sm = controller.layers[0].stateMachine;

        AnimatorState stLocomotion = controller.CreateBlendTreeInController("Locomotion", out BlendTree locoTree, 0);
        locoTree.blendType = BlendTreeType.Simple1D;
        locoTree.blendParameter = "Speed";
        locoTree.useAutomaticThresholds = false;
        if (isFirearm)
        {
            locoTree.AddChild(RequireMixamoClip(clips, "Idle_Combat"), 0.0f);
            locoTree.AddChild(RequireMixamoClip(clips, "Walk_Patrol"), 1.9f);
            locoTree.AddChild(RequireMixamoClip(clips, "Run_Flank"), 4.0f);
        }
        else
        {
            locoTree.AddChild(RequireMixamoClip(clips, "Idle_Alert"), 0.0f);
            locoTree.AddChild(RequireMixamoClip(clips, "Walk"), 1.8f);
            locoTree.AddChild(RequireMixamoClip(clips, "Run"), 4.5f);
        }
        stLocomotion.iKOnFeet = true;
        stLocomotion.speedParameterActive = true;
        stLocomotion.speedParameter = "MoveAnimSpeed";
        sm.defaultState = stLocomotion;

        AnimatorState stDeath = sm.AddState("Death");
        stDeath.motion = RequireMixamoClip(clips, "Death");
        stDeath.speed = 1.75f;

        AddAnyTransition(sm, stDeath, 0.12f, ("IsDead", AnimatorConditionMode.If, 0f));
        AddTransition(stDeath, stLocomotion, 0.15f, ("IsDead", AnimatorConditionMode.IfNot, 0f));

        // Layer 1: UpperBody_Combat (Mask_Raider_UpperBody.mask, Override, weight = 1.0)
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

        AnimatorState stAimFire = upperSm.AddState("Aim_Fire_Pistol");
        stAimFire.motion = RequireMixamoClip(clips, "Aim_Fire_Pistol");
        stAimFire.iKOnFeet = true;

        AnimatorState stAttackMelee = upperSm.AddState("Attack_Melee");
        stAttackMelee.motion = RequireMixamoClip(clips, "Attack_Melee");
        stAttackMelee.iKOnFeet = true;

        AnimatorState stHitReact = upperSm.AddState("Hit_React");
        stHitReact.motion = RequireMixamoClip(clips, "Hit_React");
        stHitReact.iKOnFeet = true;

        if (isFirearm)
        {
            AddTransition(stUpperEmpty, stAimFire, 0.10f,
                ("IsAiming", AnimatorConditionMode.If, 0f),
                ("IsDead", AnimatorConditionMode.IfNot, 0f));
            AddTransition(stAimFire, stUpperEmpty, 0.12f, ("IsAiming", AnimatorConditionMode.IfNot, 0f));
        }

        AddAnyTransitionAllowSelf(upperSm, stAimFire, 0.05f, ("Fire", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddAnyTransitionAllowSelf(upperSm, stAttackMelee, 0.05f, ("AttackMelee", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddAnyTransitionAllowSelf(upperSm, stHitReact, 0.04f, ("Hit", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));

        AddExitTransition(stAimFire, stUpperEmpty, 0.10f);
        AddExitTransition(stAttackMelee, stUpperEmpty, 0.12f);
        AddExitTransition(stHitReact, stUpperEmpty, 0.10f);

        AddTransition(stAimFire, stUpperEmpty, 0.05f, ("IsDead", AnimatorConditionMode.If, 0f));
        AddTransition(stAttackMelee, stUpperEmpty, 0.05f, ("IsDead", AnimatorConditionMode.If, 0f));
        AddTransition(stHitReact, stUpperEmpty, 0.05f, ("IsDead", AnimatorConditionMode.If, 0f));

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return controller;
    }

    private static void AddAnyTransitionAllowSelf(
        AnimatorStateMachine sm,
        AnimatorState to,
        float duration,
        params (string param, AnimatorConditionMode mode, float threshold)[] conditions)
    {
        AnimatorStateTransition tr = sm.AddAnyStateTransition(to);
        tr.hasExitTime = false;
        tr.canTransitionToSelf = true;
        tr.duration = duration;
        for (int i = 0; i < conditions.Length; i++)
        {
            tr.AddCondition(conditions[i].mode, conditions[i].threshold, conditions[i].param);
        }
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
        float accel,
        float eyeHeight,
        float angularSpeed)
    {
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Avatar>().FirstOrDefault();
        TextAsset enemiesJson = AssetDatabase.LoadAssetAtPath<TextAsset>(EnemiesJsonPath);
        if (fbx == null || avatar == null || !avatar.isValid || !avatar.isHuman)
        {
            throw new Exception($"Missing or invalid Humanoid Zombie FBX/Avatar at {fbxPath}");
        }

        var root = new GameObject(rootName);
        try
        {
            var agent = root.AddComponent<NavMeshAgent>();
            agent.radius = radius;
            agent.height = height;
            agent.speed = speed;
            agent.acceleration = accel;
            agent.angularSpeed = angularSpeed;
            agent.stoppingDistance = 1.4f;
            agent.baseOffset = 0f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;

            var col = root.AddComponent<CapsuleCollider>();

            var visualRoot = new GameObject("VisualRoot");
            visualRoot.transform.SetParent(root.transform, false);

            GameObject modelInst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, visualRoot.transform);
            modelInst.name = Path.GetFileNameWithoutExtension(fbxPath);
            // Native +Z forward from MPFB (-Y Blender) -> ZERO 180-degree hack!
            modelInst.transform.localPosition = Vector3.zero;
            modelInst.transform.localRotation = Quaternion.identity;
            modelInst.transform.localScale = Vector3.one;
            ApplyCharMaterials(modelInst, charMats);
            if (archetype == EnemyArchetype.Runner && charMats.TryGetValue("Mat_Char_Zombie_Runner_Hair", out Material runnerHairMat))
            {
                foreach (Renderer r in modelInst.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] mats = r.sharedMaterials;
                    bool changed = false;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (mats[m] != null && string.Equals(mats[m].name, "Mat_Char_Zombie_Hair", StringComparison.OrdinalIgnoreCase))
                        {
                            mats[m] = runnerHairMat;
                            changed = true;
                        }
                    }
                    if (changed) r.sharedMaterials = mats;
                }
            }

            if (archetype == EnemyArchetype.Riot || archetype == EnemyArchetype.Bruiser)
            {
                ApplyCompressedUnderVestBlendShape(modelInst);
            }

            EnableSkinnedMeshOffscreenUpdates(modelInst);
            ConfigureCharacterLodGroup(modelInst);
            ZseRenderingLayers.ApplyRendererLayerMask(modelInst.transform, ZseRenderingLayers.CharacterMask);

            Animator anim = modelInst.GetComponent<Animator>() ?? modelInst.GetComponentInChildren<Animator>(true);
            if (anim == null) anim = modelInst.AddComponent<Animator>();
            anim.avatar = avatar;
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            // Torso-only CapsuleCollider strictly below skull center so HeadHitbox receives unobstructed headshots.
            // Issue #92: bake the exact runtime ZombieVisualProfile body dimensions (ZombieEnemyController.ApplyBodyColliderDimensions)
            // instead of the NavMeshAgent radius/height, so prefab and runtime hitboxes never diverge. Upper chest, shoulders,
            // arms and legs are covered at runtime by bone-following CharacterBoneHitboxRig capsules; the head by HeadHitbox.
            ZombieVisualProfile hitboxProfile = ZombieVisualVariantPlanner.BuildProfile(archetype, 0, ZombieSpawnContext.OutdoorStreet);
            float torsoScale = archetype == EnemyArchetype.Runner ? 0.72f : 0.777f;
            float torsoHeight = Mathf.Clamp(hitboxProfile.ColliderHeightMeters * torsoScale, 0.75f, 1.60f);
            radius = hitboxProfile.ColliderRadiusMeters;
            Transform headBone = anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            if (headBone != null)
            {
                float headAboveFeet = headBone.position.y - root.transform.position.y;
                if (headAboveFeet > 0.65f)
                {
                    torsoHeight = Mathf.Min(torsoHeight, Mathf.Max(0.75f, headAboveFeet - 0.10f));
                }
            }
            col.radius = radius;
            col.height = torsoHeight;
            col.center = new Vector3(0f, torsoHeight * 0.5f, 0f);

            int defaultEnemyId = archetype switch
            {
                EnemyArchetype.Runner => 6,
                EnemyArchetype.Howler => 10,
                EnemyArchetype.Riot => 11,
                EnemyArchetype.Crawler => 12,
                EnemyArchetype.Bruiser => 13,
                _ => 2
            };

            var ctrl = root.AddComponent<ZombieEnemyController>();
            var ikRelay = anim.gameObject.GetComponent<ZombieAnimatorIkRelay>() ?? anim.gameObject.AddComponent<ZombieAnimatorIkRelay>();
            ikRelay.Bind(ctrl);
            var so = new SerializedObject(ctrl);
            so.FindProperty("_enemyId").intValue = defaultEnemyId;
            so.FindProperty("_archetype").enumValueIndex = (int)archetype;
            so.FindProperty("_enemiesConfigJson").objectReferenceValue = enemiesJson;
            so.FindProperty("_visualRoot").objectReferenceValue = visualRoot.transform;
            so.FindProperty("_animator").objectReferenceValue = anim;
            so.FindProperty("_eyeHeight").floatValue = eyeHeight;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);

            EnsureFolder(ResourcesEnemiesRoot);
            string resourcesPrefabPath = $"{ResourcesEnemiesRoot}/{rootName}.prefab";
            PrefabUtility.SaveAsPrefabAsset(root, resourcesPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static void RebuildAllFourRaiderRolePrefabs(
        Dictionary<string, Material> charMats,
        AnimatorController firearmAc,
        AnimatorController meleeAc)
    {
        RebuildRaiderRolePrefab(RaiderScoutPrefabPath, "Raider_Scout", RaiderRole.Scout, RaiderScoutFbxPath, firearmAc, meleeAc: firearmAc, charMats, navRadius: 0.42f, navHeight: 1.84f, eyeHeight: 1.52f, defaultRaiderId: 2101);
        RebuildRaiderRolePrefab(RaiderBreacherPrefabPath, "Raider_Breacher", RaiderRole.Breacher, RaiderBreacherFbxPath, firearmAc, meleeAc: meleeAc, charMats, navRadius: 0.42f, navHeight: 1.84f, eyeHeight: 1.54f, defaultRaiderId: 2102);
        RebuildRaiderRolePrefab(RaiderMarksmanPrefabPath, "Raider_Marksman", RaiderRole.Marksman, RaiderMarksmanFbxPath, firearmAc, meleeAc: firearmAc, charMats, navRadius: 0.42f, navHeight: 1.84f, eyeHeight: 1.56f, defaultRaiderId: 2103);
        RebuildRaiderRolePrefab(RaiderLeaderPrefabPath, "Raider_Leader", RaiderRole.Leader, RaiderLeaderFbxPath, firearmAc, meleeAc: firearmAc, charMats, navRadius: 0.46f, navHeight: 1.92f, eyeHeight: 1.62f, defaultRaiderId: 2104);
    }

    private static void RebuildRaiderRolePrefab(
        string prefabPath,
        string rootName,
        RaiderRole role,
        string fbxPath,
        AnimatorController firearmAc,
        AnimatorController meleeAc,
        Dictionary<string, Material> charMats,
        float navRadius,
        float navHeight,
        float eyeHeight,
        int defaultRaiderId)
    {
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Avatar>().FirstOrDefault();
        TextAsset enemiesJson = AssetDatabase.LoadAssetAtPath<TextAsset>(EnemiesJsonPath);

        if (fbx == null || avatar == null || !avatar.isValid || !avatar.isHuman)
        {
            throw new Exception($"Missing or invalid Humanoid Raider FBX/Avatar at {fbxPath}");
        }

        var root = new GameObject(rootName);
        try
        {
            var agent = root.AddComponent<NavMeshAgent>();
            agent.radius = navRadius;
            agent.height = navHeight;
            agent.speed = 3.8f;
            agent.angularSpeed = 420f;
            agent.acceleration = 12f;
            agent.stoppingDistance = 0.8f;
            agent.baseOffset = 0f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;

            var col = root.AddComponent<CapsuleCollider>();

            var visual = new GameObject("Visual");
            visual.transform.SetParent(root.transform, false);

            GameObject modelInst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, visual.transform);
            modelInst.name = Path.GetFileNameWithoutExtension(fbxPath);
            modelInst.transform.localPosition = Vector3.zero;
            modelInst.transform.localRotation = Quaternion.identity;
            modelInst.transform.localScale = Vector3.one;
            ApplyCharMaterials(modelInst, charMats);
            ApplyCompressedUnderVestBlendShape(modelInst);
            EnableSkinnedMeshOffscreenUpdates(modelInst);
            ConfigureCharacterLodGroup(modelInst);
            ZseRenderingLayers.ApplyRendererLayerMask(modelInst.transform, ZseRenderingLayers.CharacterMask);

            Animator anim = modelInst.GetComponent<Animator>() ?? modelInst.GetComponentInChildren<Animator>(true);
            if (anim == null) anim = modelInst.AddComponent<Animator>();
            anim.avatar = avatar;
            anim.runtimeAnimatorController = firearmAc;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            Transform handAnchor = FindDescendantByName(modelInst.transform, "Anchor_Hand_R");
            if (handAnchor == null)
            {
                throw new Exception($"Raider V2 FBX '{fbxPath}' is missing required 'Anchor_Hand_R'.");
            }

            Transform flashlightAnchor = FindDescendantByName(modelInst.transform, "Anchor_Flashlight");
            if (flashlightAnchor == null)
            {
                throw new Exception($"Raider V2 FBX '{fbxPath}' is missing required 'Anchor_Flashlight'.");
            }

            Transform muzzleAnchor = FindDescendantByName(modelInst.transform, "MuzzleAnchor")
                ?? handAnchor;
            Transform meleeAnchor = FindDescendantByName(modelInst.transform, "WeaponTipAnchor")
                ?? handAnchor;

            bool isLeader = role == RaiderRole.Leader;
            float torsoMaxHeight = isLeader ? 1.54f : 1.46f;
            float torsoHeight = torsoMaxHeight;
            Transform headBone = anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            if (headBone != null)
            {
                float headAboveFeet = headBone.position.y - root.transform.position.y;
                if (headAboveFeet > 0.90f)
                {
                    torsoHeight = Mathf.Min(torsoMaxHeight, Mathf.Max(0.85f, headAboveFeet - 0.14f));
                }
            }

            col.radius = isLeader ? 0.32f : 0.30f;
            col.height = Mathf.Clamp(torsoHeight, 0.85f, 1.58f);
            col.center = new Vector3(0f, col.height * 0.5f, 0f);

            var ctrl = root.AddComponent<RaiderEnemyController>();
            var so = new SerializedObject(ctrl);
            so.FindProperty("_raiderId").intValue = defaultRaiderId;
            so.FindProperty("_useRandomStyleFromSeed").boolValue = false;
            so.FindProperty("_explicitStyle").enumValueIndex = (int)RaiderCombatStyle.FirearmLoud;
            so.FindProperty("_explicitRole").enumValueIndex = (int)role;
            so.FindProperty("_hasExplicitRole").boolValue = true;
            so.FindProperty("_enemiesConfigJson").objectReferenceValue = enemiesJson;
            so.FindProperty("_visualRoot").objectReferenceValue = visual.transform;
            so.FindProperty("_firearmVisualModel").objectReferenceValue = modelInst;
            so.FindProperty("_meleeVisualModel").objectReferenceValue = modelInst;
            so.FindProperty("_firearmAnimator").objectReferenceValue = anim;
            so.FindProperty("_meleeAnimator").objectReferenceValue = anim;
            SerializedProperty fcProp = so.FindProperty("_firearmController");
            if (fcProp != null) fcProp.objectReferenceValue = firearmAc;
            SerializedProperty mcProp = so.FindProperty("_meleeController");
            if (mcProp != null) mcProp.objectReferenceValue = meleeAc != null ? meleeAc : firearmAc;
            so.FindProperty("_firearmMuzzleAnchor").objectReferenceValue = muzzleAnchor;
            so.FindProperty("_meleeWeaponAnchor").objectReferenceValue = meleeAnchor;
            so.FindProperty("_eyeHeight").floatValue = eyeHeight;
            so.FindProperty("_dropLootOnDeath").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);

            EnsureFolder(ResourcesEnemiesRoot);
            string resourcesPrefabPath = $"{ResourcesEnemiesRoot}/{rootName}.prefab";
            PrefabUtility.SaveAsPrefabAsset(root, resourcesPrefabPath);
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
        // Backwards-compatible Raider_Hostile prefab for existing static scene raiders (Map01-Map06):
        // Visual/Char_Raider_Scout (Firearm) + Visual/Char_Raider_Breacher (Melee).
        GameObject scoutFbx = AssetDatabase.LoadAssetAtPath<GameObject>(RaiderScoutFbxPath);
        GameObject breacherFbx = AssetDatabase.LoadAssetAtPath<GameObject>(RaiderBreacherFbxPath);
        Avatar scoutAvatar = AssetDatabase.LoadAllAssetsAtPath(RaiderScoutFbxPath).OfType<Avatar>().FirstOrDefault();
        Avatar breacherAvatar = AssetDatabase.LoadAllAssetsAtPath(RaiderBreacherFbxPath).OfType<Avatar>().FirstOrDefault();
        TextAsset enemiesJson = AssetDatabase.LoadAssetAtPath<TextAsset>(EnemiesJsonPath);

        if (scoutFbx == null || breacherFbx == null || scoutAvatar == null || breacherAvatar == null)
        {
            throw new Exception("Missing rigged Raider V2 Scout/Breacher FBX or Humanoid Avatars for Raider_Hostile.");
        }

        var root = new GameObject("Raider_Hostile");
        try
        {
            var agent = root.AddComponent<NavMeshAgent>();
            agent.radius = 0.42f;
            agent.height = 1.84f;
            agent.speed = 3.8f;
            agent.angularSpeed = 420f;
            agent.acceleration = 12f;
            agent.stoppingDistance = 0.8f;
            agent.baseOffset = 0f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;

            var col = root.AddComponent<CapsuleCollider>();

            var visual = new GameObject("Visual");
            visual.transform.SetParent(root.transform, false);

            GameObject firearmInst = (GameObject)PrefabUtility.InstantiatePrefab(scoutFbx, visual.transform);
            firearmInst.name = "Char_Raider_Scout";
            firearmInst.transform.localPosition = Vector3.zero;
            firearmInst.transform.localRotation = Quaternion.identity;
            firearmInst.transform.localScale = Vector3.one;
            ApplyCharMaterials(firearmInst, charMats);
            ApplyCompressedUnderVestBlendShape(firearmInst);
            EnableSkinnedMeshOffscreenUpdates(firearmInst);
            ConfigureCharacterLodGroup(firearmInst);
            ZseRenderingLayers.ApplyRendererLayerMask(firearmInst.transform, ZseRenderingLayers.CharacterMask);

            Animator firearmAnim = firearmInst.GetComponent<Animator>() ?? firearmInst.GetComponentInChildren<Animator>(true);
            if (firearmAnim == null) firearmAnim = firearmInst.AddComponent<Animator>();
            firearmAnim.avatar = scoutAvatar;
            firearmAnim.runtimeAnimatorController = firearmAc;
            firearmAnim.applyRootMotion = false;
            firearmAnim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            GameObject meleeInst = (GameObject)PrefabUtility.InstantiatePrefab(breacherFbx, visual.transform);
            meleeInst.name = "Char_Raider_Breacher";
            meleeInst.transform.localPosition = Vector3.zero;
            meleeInst.transform.localRotation = Quaternion.identity;
            meleeInst.transform.localScale = Vector3.one;
            ApplyCharMaterials(meleeInst, charMats);
            ApplyCompressedUnderVestBlendShape(meleeInst);
            EnableSkinnedMeshOffscreenUpdates(meleeInst);
            ConfigureCharacterLodGroup(meleeInst);
            ZseRenderingLayers.ApplyRendererLayerMask(meleeInst.transform, ZseRenderingLayers.CharacterMask);

            Animator meleeAnim = meleeInst.GetComponent<Animator>() ?? meleeInst.GetComponentInChildren<Animator>(true);
            if (meleeAnim == null) meleeAnim = meleeInst.AddComponent<Animator>();
            meleeAnim.avatar = breacherAvatar;
            meleeAnim.runtimeAnimatorController = meleeAc;
            meleeAnim.applyRootMotion = false;
            meleeAnim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            meleeInst.SetActive(false);

            float torsoHeight = 1.46f;
            Transform headBone = firearmAnim.isHuman ? firearmAnim.GetBoneTransform(HumanBodyBones.Head) : null;
            if (headBone != null)
            {
                float headAboveFeet = headBone.position.y - root.transform.position.y;
                if (headAboveFeet > 0.90f)
                {
                    torsoHeight = Mathf.Min(1.46f, Mathf.Max(0.85f, headAboveFeet - 0.14f));
                }
            }

            col.radius = 0.30f;
            col.height = torsoHeight;
            col.center = new Vector3(0f, torsoHeight * 0.5f, 0f);

            Transform muzzleAnchor = FindDescendantByName(firearmInst.transform, "MuzzleAnchor")
                ?? FindDescendantByName(firearmInst.transform, "Anchor_Hand_R");
            Transform meleeAnchor = FindDescendantByName(meleeInst.transform, "WeaponTipAnchor")
                ?? FindDescendantByName(meleeInst.transform, "Anchor_Hand_R");

            var ctrl = root.AddComponent<RaiderEnemyController>();
            var so = new SerializedObject(ctrl);
            so.FindProperty("_raiderId").intValue = 2001;
            so.FindProperty("_useRandomStyleFromSeed").boolValue = true;
            so.FindProperty("_explicitStyle").enumValueIndex = (int)RaiderCombatStyle.FirearmLoud;
            so.FindProperty("_explicitRole").enumValueIndex = (int)RaiderRole.Scout;
            so.FindProperty("_hasExplicitRole").boolValue = false;
            so.FindProperty("_enemiesConfigJson").objectReferenceValue = enemiesJson;
            so.FindProperty("_visualRoot").objectReferenceValue = visual.transform;
            so.FindProperty("_firearmVisualModel").objectReferenceValue = firearmInst;
            so.FindProperty("_meleeVisualModel").objectReferenceValue = meleeInst;
            so.FindProperty("_firearmAnimator").objectReferenceValue = firearmAnim;
            so.FindProperty("_meleeAnimator").objectReferenceValue = meleeAnim;
            SerializedProperty fcProp = so.FindProperty("_firearmController");
            if (fcProp != null) fcProp.objectReferenceValue = firearmAc;
            SerializedProperty mcProp = so.FindProperty("_meleeController");
            if (mcProp != null) mcProp.objectReferenceValue = meleeAc;
            so.FindProperty("_firearmMuzzleAnchor").objectReferenceValue = muzzleAnchor;
            so.FindProperty("_meleeWeaponAnchor").objectReferenceValue = meleeAnchor;
            so.FindProperty("_eyeHeight").floatValue = 1.52f;
            so.FindProperty("_dropLootOnDeath").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, RaiderPrefabPath);

            EnsureFolder(ResourcesEnemiesRoot);
            PrefabUtility.SaveAsPrefabAsset(root, $"{ResourcesEnemiesRoot}/Raider_Hostile.prefab");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static void ApplyCompressedUnderVestBlendShape(GameObject root)
    {
        if (root == null) return;
        foreach (SkinnedMeshRenderer smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (smr == null || smr.sharedMesh == null) continue;
            int idx = smr.sharedMesh.GetBlendShapeIndex("Compressed_UnderVest");
            if (idx >= 0)
            {
                smr.SetBlendShapeWeight(idx, 100f);
            }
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
        GameObject howlerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HowlerPrefabPath);
        GameObject riotPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RiotPrefabPath);
        GameObject crawlerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CrawlerPrefabPath);
        GameObject bruiserPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BruiserPrefabPath);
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

            GameObject targetPrefab = arch switch
            {
                EnemyArchetype.Runner => runnerPrefab,
                EnemyArchetype.Howler => howlerPrefab,
                EnemyArchetype.Riot => riotPrefab,
                EnemyArchetype.Crawler => crawlerPrefab,
                EnemyArchetype.Bruiser => bruiserPrefab,
                _ => walkerPrefab
            };
            if (targetPrefab == null) targetPrefab = walkerPrefab;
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
            so.FindProperty("_howlerPrefab").objectReferenceValue = howlerPrefab;
            so.FindProperty("_riotPrefab").objectReferenceValue = riotPrefab;
            so.FindProperty("_crawlerPrefab").objectReferenceValue = crawlerPrefab;
            so.FindProperty("_bruiserPrefab").objectReferenceValue = bruiserPrefab;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(zone);
        }

        foreach (LargeMapWorldRuntime rt in UnityEngine.Object.FindObjectsByType<LargeMapWorldRuntime>(FindObjectsInactive.Include))
        {
            var so = new SerializedObject(rt);
            so.FindProperty("_walkerPrefab").objectReferenceValue = walkerPrefab;
            so.FindProperty("_runnerPrefab").objectReferenceValue = runnerPrefab;
            so.FindProperty("_howlerPrefab").objectReferenceValue = howlerPrefab;
            so.FindProperty("_riotPrefab").objectReferenceValue = riotPrefab;
            so.FindProperty("_crawlerPrefab").objectReferenceValue = crawlerPrefab;
            so.FindProperty("_bruiserPrefab").objectReferenceValue = bruiserPrefab;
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
        importer.importAnimation = false;
        importer.humanDescription = new HumanDescription();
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
        public float RotationOffsetY = 0f;
    }

    private static MixamoClipSpec[] GetAllMixamoClipSpecs()
    {
        return new[]
        {
            // Survivor (12 clips)
            new MixamoClipSpec { RelativeFbxPath = "Survivor/MX_Survivor_Idle_Alert.fbx", TargetClipName = "Idle_Alert", Loop = true },
            new MixamoClipSpec { RelativeFbxPath = "Survivor/MX_Survivor_Walk.fbx", TargetClipName = "Walk", Loop = true },
            new MixamoClipSpec { RelativeFbxPath = "Survivor/MX_Survivor_Run.fbx", TargetClipName = "Run", Loop = true },
            new MixamoClipSpec { RelativeFbxPath = "Survivor/MX_Survivor_Rifle_Idle.fbx", TargetClipName = "Rifle_Idle", Loop = true },
            new MixamoClipSpec { RelativeFbxPath = "Survivor/MX_Survivor_Rifle_Walk.fbx", TargetClipName = "Rifle_Walk", Loop = true },
            new MixamoClipSpec { RelativeFbxPath = "Survivor/MX_Survivor_Rifle_Run.fbx", TargetClipName = "Rifle_Run", Loop = true },
            new MixamoClipSpec { RelativeFbxPath = "Survivor/MX_Survivor_Rifle_Aim.fbx", TargetClipName = "Rifle_Aim_Fire", Loop = false },
            new MixamoClipSpec { RelativeFbxPath = "Survivor/MX_Survivor_Pistol_Aim.fbx", TargetClipName = "Pistol_Aim", Loop = true },
            new MixamoClipSpec { RelativeFbxPath = "Survivor/MX_Survivor_Pistol_Shoot.fbx", TargetClipName = "Pistol_Shoot", Loop = false },
            new MixamoClipSpec { RelativeFbxPath = "Survivor/MX_Survivor_Melee_Swing.fbx", TargetClipName = "Melee_Swing", Loop = false },
            new MixamoClipSpec { RelativeFbxPath = "Survivor/MX_Survivor_Downed_Idle.fbx", TargetClipName = "Downed_Idle", Loop = true },
            new MixamoClipSpec { RelativeFbxPath = "Survivor/MX_Survivor_Death.fbx", TargetClipName = "Survivor_Death", Loop = false },

            // Zombies & Shared (10 clips)
            new MixamoClipSpec { RelativeFbxPath = "Zombies/MX_Zombie_Walker_Idle.fbx", TargetClipName = "Idle", Loop = true },
            new MixamoClipSpec { RelativeFbxPath = "Zombies/MX_Zombie_Walker_Walk.fbx", TargetClipName = "Walk_Shamble", Loop = true },
            new MixamoClipSpec { RelativeFbxPath = "Zombies/MX_Zombie_Walker_Chase.fbx", TargetClipName = "Chase", Loop = true },
            new MixamoClipSpec { RelativeFbxPath = "Zombies/MX_Zombie_Walker_Attack.fbx", TargetClipName = "Attack_Bite", Loop = false },
            new MixamoClipSpec { RelativeFbxPath = "Zombies/MX_Zombie_Runner_Idle.fbx", TargetClipName = "Idle_Twitch", Loop = true },
            new MixamoClipSpec { RelativeFbxPath = "Zombies/MX_Zombie_Runner_Stalk.fbx", TargetClipName = "Walk_Stalk", Loop = true },
            new MixamoClipSpec { RelativeFbxPath = "Zombies/MX_Zombie_Runner_Sprint.fbx", TargetClipName = "Sprint_Aggressive", Loop = true },
            new MixamoClipSpec { RelativeFbxPath = "Zombies/MX_Zombie_Runner_Attack.fbx", TargetClipName = "Attack_Slash", Loop = false },
            new MixamoClipSpec { RelativeFbxPath = "Zombies/MX_Shared_Hit_React.fbx", TargetClipName = "Hit_React", Loop = false },
            new MixamoClipSpec { RelativeFbxPath = "Zombies/MX_Shared_Death.fbx", TargetClipName = "Death", Loop = false },

            // Raiders (5 clips)
            new MixamoClipSpec { RelativeFbxPath = "Raiders/MX_Raider_Pistol_Idle.fbx", TargetClipName = "Idle_Combat", Loop = true },
            new MixamoClipSpec { RelativeFbxPath = "Raiders/MX_Raider_Pistol_Walk.fbx", TargetClipName = "Walk_Patrol", Loop = true },
            new MixamoClipSpec { RelativeFbxPath = "Raiders/MX_Raider_Run_Flank.fbx", TargetClipName = "Run_Flank", Loop = true },
            new MixamoClipSpec { RelativeFbxPath = "Raiders/MX_Raider_Pistol_Shoot.fbx", TargetClipName = "Aim_Fire_Pistol", Loop = false },
            new MixamoClipSpec { RelativeFbxPath = "Raiders/MX_Raider_Melee_Slash.fbx", TargetClipName = "Attack_Melee", Loop = false },
        };
    }

    private static AnimationClip ConfigureAndLoadMixamoClip(MixamoClipSpec spec)
    {
        string fullPath = MixamoAnimRoot + "/" + spec.RelativeFbxPath;
        var importer = AssetImporter.GetAtPath(fullPath) as ModelImporter;
        if (importer == null)
        {
            throw new Exception($"Missing mandatory Mixamo FBX at {fullPath}. Run Mixamo import before building animators.");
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

        bool keepOrigOrient = Mathf.Abs(spec.RotationOffsetY) <= 0.01f;
        float desiredRotOffsetY = keepOrigOrient ? 0f : spec.RotationOffsetY;

        ModelImporterClipAnimation[] defaults = importer.defaultClipAnimations;
        if (defaults == null || defaults.Length == 0)
        {
            throw new Exception($"Mixamo FBX {fullPath} contains no default animation clips.");
        }

        ModelImporterClipAnimation[] existing = importer.clipAnimations;
        bool needsClipReimport = existing == null || existing.Length != defaults.Length
            || !string.Equals(existing[0].name, spec.TargetClipName, StringComparison.Ordinal)
            || existing[0].loopTime != spec.Loop
            || existing[0].loopPose != spec.Loop
            || !existing[0].lockRootRotation
            || !existing[0].lockRootHeightY
            || !existing[0].lockRootPositionXZ
            || existing[0].keepOriginalOrientation != keepOrigOrient
            || Mathf.Abs(existing[0].rotationOffset - desiredRotOffsetY) > 0.01f
            || !existing[0].keepOriginalPositionY
            || !existing[0].keepOriginalPositionXZ;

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
                defaults[i].keepOriginalOrientation = keepOrigOrient;
                defaults[i].rotationOffset = desiredRotOffsetY;
                defaults[i].keepOriginalPositionY = true;
                defaults[i].keepOriginalPositionXZ = true;
            }
            importer.clipAnimations = defaults;
            importer.SaveAndReimport();
        }

        Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(fullPath).OfType<Avatar>().FirstOrDefault();
        if (avatar == null || !avatar.isValid || !avatar.isHuman)
        {
            throw new Exception($"Invalid Humanoid Avatar on Mixamo FBX {fullPath} (avatar={avatar}, isValid={avatar?.isValid}, isHuman={avatar?.isHuman}).");
        }

        AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(fullPath)
            .OfType<AnimationClip>()
            .FirstOrDefault(c => !c.name.StartsWith("__preview__", StringComparison.OrdinalIgnoreCase));
        if (clip == null)
        {
            throw new Exception($"No AnimationClip asset found inside Mixamo FBX {fullPath}.");
        }

        return clip;
    }

    private static Dictionary<string, AnimationClip> ConfigureAndLoadAllMixamoClips()
    {
        MixamoClipSpec[] specs = GetAllMixamoClipSpecs();
        var clips = new Dictionary<string, AnimationClip>(specs.Length, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < specs.Length; i++)
        {
            clips[specs[i].TargetClipName] = ConfigureAndLoadMixamoClip(specs[i]);
        }

        return clips;
    }

    private static AnimationClip RequireMixamoClip(Dictionary<string, AnimationClip> clips, string clipName)
    {
        if (clips != null && clips.TryGetValue(clipName, out AnimationClip clip) && clip != null)
        {
            return clip;
        }

        throw new Exception($"Strict Mixamo clip '{clipName}' missing! Fallback to embedded character FBX clips is forbidden.");
    }

    private static string BuildMixamoClipDiagnosticsReport(Dictionary<string, AnimationClip> clips)
    {
        MixamoClipSpec[] specs = GetAllMixamoClipSpecs();
        var sb = new System.Text.StringBuilder(1024);
        sb.AppendLine($"=== [MIXAMO 27-CLIP DIAGNOSTICS ({specs.Length} clips)] ===");
        for (int i = 0; i < specs.Length; i++)
        {
            MixamoClipSpec spec = specs[i];
            AnimationClip c = RequireMixamoClip(clips, spec.TargetClipName);
            float avgSpeed = c.averageSpeed.magnitude;
            sb.AppendLine($"  {spec.TargetClipName,-20} | len={c.length:F3}s | avgSpeed={avgSpeed:F3} m/s ({c.averageSpeed}) | loop={spec.Loop} | rotY={spec.RotationOffsetY:F1}");
        }

        return sb.ToString();
    }

    private static AnimatorController CreateOrUpdateSurvivorAnimatorController()
    {
        Dictionary<string, AnimationClip> clips = ConfigureAndLoadAllMixamoClips();
        AnimationClip idleClip = RequireMixamoClip(clips, "Idle_Alert");

        AnimatorController controller = LoadOrResetAnimatorController(SurvivorControllerPath);
        controller.AddParameter(new AnimatorControllerParameter { name = "Speed", type = AnimatorControllerParameterType.Float, defaultFloat = 0f });

        AnimatorControllerLayer[] baseLayers = controller.layers;
        baseLayers[0].iKPass = true;
        controller.layers = baseLayers;

        AnimatorStateMachine sm = controller.layers[0].stateMachine;
        AnimatorState idleState = sm.AddState("Idle_Alert");
        idleState.motion = idleClip;
        idleState.iKOnFeet = true;
        sm.defaultState = idleState;

        AnimatorState walkState = sm.AddState("Walk");
        walkState.motion = RequireMixamoClip(clips, "Walk");
        walkState.iKOnFeet = true;
        AddTransition(idleState, walkState, 0.14f, ("Speed", AnimatorConditionMode.Greater, 0.15f));
        AddTransition(walkState, idleState, 0.16f, ("Speed", AnimatorConditionMode.Less, 0.12f));

        AnimatorState runState = sm.AddState("Run");
        runState.motion = RequireMixamoClip(clips, "Run");
        runState.iKOnFeet = true;
        AddTransition(walkState, runState, 0.12f, ("Speed", AnimatorConditionMode.Greater, 3.2f));
        AddTransition(runState, walkState, 0.14f, ("Speed", AnimatorConditionMode.Less, 2.8f));
        AddTransition(runState, idleState, 0.16f, ("Speed", AnimatorConditionMode.Less, 0.12f));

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
        ConfigureCharacterLodGroup(survivorInst);
        EditorUtility.SetDirty(appearance);

        // Tune Hub fill lights so Viktor's face, field jacket, cargo pants, laced boots & backpack read crisply without blown-out skin or crushed blacks
        UpdateLight("Light_SurvivorFillFront", new Vector3(0.82f, 1.65f, -1.78f), 2.8f, 6.2f, new Color(0.96f, 0.93f, 0.90f, 1f));
        UpdateLight("Light_SurvivorLowerFill", new Vector3(-0.35f, 0.56f, -1.80f), 5.5f, 5.4f, new Color(0.85f, 0.90f, 0.98f, 1f));

        // Ensure ALL Hub_Bunker lights illuminate CharacterMask (Bit 1) alongside EnvironmentMask (Bit 0)!
        ZseRenderingLayers.ConfigureAllWorldLightsInActiveScene(null);
        foreach (Light hubLight in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
        {
            if (hubLight == null) continue;
            EditorUtility.SetDirty(hubLight);
            var urpLightData = hubLight.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
            if (urpLightData != null) EditorUtility.SetDirty(urpLightData);
        }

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

    public static void ConfigureCharacterLodGroup(GameObject root)
    {
        if (root == null) return;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        var lod0 = new List<Renderer>(renderers.Length);
        var lod1 = new List<Renderer>(renderers.Length);
        var lod2 = new List<Renderer>(renderers.Length);

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null) continue;

            if (r is SkinnedMeshRenderer smr)
            {
                smr.updateWhenOffscreen = true;
            }

            string rName = r.name;
            if (rName.EndsWith("_LOD1", StringComparison.OrdinalIgnoreCase))
            {
                lod1.Add(r);
            }
            else if (rName.EndsWith("_LOD2", StringComparison.OrdinalIgnoreCase))
            {
                lod2.Add(r);
            }
            else if (rName.EndsWith("_LOD0", StringComparison.OrdinalIgnoreCase) ||
                     IsUnderHierarchyPrefix(r.transform, root.transform, "Attach_Weapon_"))
            {
                lod0.Add(r);
            }
        }

        if (lod0.Count > 0 && lod1.Count > 0 && lod2.Count > 0)
        {
            LODGroup lodGroup = root.GetComponent<LODGroup>() ?? root.AddComponent<LODGroup>();
            lodGroup.fadeMode = LODFadeMode.None;
            lodGroup.SetLODs(new[]
            {
                new LOD(0.14f, lod0.ToArray()),
                new LOD(0.055f, lod1.ToArray()),
                new LOD(0.008f, lod2.ToArray())
            });
            lodGroup.RecalculateBounds();
        }

        ZseRenderingLayers.ApplyRendererLayerMask(root.transform, ZseRenderingLayers.CharacterMask);
    }

    private static bool IsUnderHierarchyPrefix(Transform candidate, Transform rootStop, string prefix)
    {
        Transform cur = candidate;
        while (cur != null && cur != rootStop)
        {
            if (cur.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            cur = cur.parent;
        }

        return false;
    }

    public static string CaptureCharacterV3PilotGateShots()
    {
        const string outDir = "Temp/CharV3Verify";
        Directory.CreateDirectory(outDir);

        var writtenFiles = new List<string>(5);
        RenderTexture prevActiveRt = RenderTexture.active;
        var tempMaterials = new List<Material>(4);
        UnityEngine.SceneManagement.Scene prevScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        bool prevSceneWasCleanHub = prevScene.IsValid() && prevScene.isLoaded && !prevScene.isDirty &&
                                    UnityEngine.SceneManagement.SceneManager.sceneCount == 1 &&
                                    string.Equals(prevScene.path, HubBunkerScenePath, StringComparison.OrdinalIgnoreCase);

        try
        {
            // Shots 1-3: Active Hub_Bunker.unity lighting (never marks scene dirty or saves!)
            UnityEngine.SceneManagement.Scene hubScene = prevSceneWasCleanHub
                ? prevScene
                : EditorSceneManager.OpenScene(HubBunkerScenePath, OpenSceneMode.Single);

            GameObject hero = FindObjectInSceneByName(hubScene, "HubSurvivorHero");
            if (hero == null)
            {
                throw new Exception($"CaptureCharacterV3PilotGateShots: Missing 'HubSurvivorHero' in {HubBunkerScenePath}.");
            }

            LODGroup heroLod = hero.GetComponent<LODGroup>() ?? hero.GetComponentInChildren<LODGroup>(true);
            Camera mainCam = Camera.main ?? FindFirstCameraInScene(hubScene);
            GameObject hubCamGo = new GameObject("TempCharV3VerifyCam") { hideFlags = HideFlags.HideAndDontSave };
            Camera hubCam = hubCamGo.AddComponent<Camera>();
            hubCam.clearFlags = mainCam != null ? mainCam.clearFlags : CameraClearFlags.SolidColor;
            hubCam.backgroundColor = mainCam != null ? mainCam.backgroundColor : new Color(0.08f, 0.09f, 0.11f, 1f);
            hubCam.cullingMask = mainCam != null ? mainCam.cullingMask : ~0;
            hubCam.allowHDR = true;
            hubCam.nearClipPlane = 0.05f;
            hubCam.farClipPlane = 80f;

            var hubUrp = hubCamGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            if (mainCam != null)
            {
                var mainUrp = mainCam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                hubUrp.renderPostProcessing = mainUrp != null && mainUrp.renderPostProcessing;
            }

            try
            {
                if (heroLod != null) heroLod.ForceLOD(0);

                Animator heroAnim = hero.GetComponent<Animator>() ?? hero.GetComponentInChildren<Animator>(true);
                Transform headBone = heroAnim != null && heroAnim.isHuman
                    ? heroAnim.GetBoneTransform(HumanBodyBones.Head)
                    : null;
                Vector3 heroPos = hero.transform.position;
                Vector3 heroFwd = hero.transform.forward;
                heroFwd.y = 0f;
                heroFwd = heroFwd.sqrMagnitude > 1e-4f ? heroFwd.normalized : Vector3.back;

                Vector3 faceFocus = headBone != null
                    ? headBone.position + (Vector3.up * 0.04f)
                    : heroPos + (Vector3.up * 1.62f);

                // 1. hub_viktor_closeup.png (1280x960)
                Vector3 closeDir = Quaternion.AngleAxis(18f, Vector3.up) * heroFwd;
                hubCam.fieldOfView = 34f;
                hubCam.transform.position = faceFocus + (closeDir * 0.80f) + (Vector3.up * 0.01f);
                hubCam.transform.LookAt(faceFocus - (Vector3.up * 0.06f), Vector3.up);
                string shotClose = Path.Combine(outDir, "hub_viktor_closeup.png");
                RenderVerifyCameraToPng(hubCam, 1280, 960, shotClose);
                writtenFiles.Add(shotClose);

                // 2. hub_viktor_full.png (1280x960)
                Vector3 fullFocus = heroPos + (Vector3.up * 0.94f);
                Vector3 fullDir = Quaternion.AngleAxis(22f, Vector3.up) * heroFwd;
                hubCam.fieldOfView = 40f;
                hubCam.transform.position = fullFocus + (fullDir * 2.85f) + (Vector3.up * 0.22f);
                hubCam.transform.LookAt(fullFocus, Vector3.up);
                string shotFull = Path.Combine(outDir, "hub_viktor_full.png");
                RenderVerifyCameraToPng(hubCam, 1280, 960, shotFull);
                writtenFiles.Add(shotFull);

                // 3. hub_viktor_back.png (1280x960)
                Vector3 backFocus = heroPos + (Vector3.up * 1.12f);
                Vector3 backDir = Quaternion.AngleAxis(-24f, Vector3.up) * (-heroFwd);
                hubCam.fieldOfView = 42f;
                hubCam.transform.position = backFocus + (backDir * 2.25f) + (Vector3.up * 0.22f);
                hubCam.transform.LookAt(backFocus, Vector3.up);
                string shotBack = Path.Combine(outDir, "hub_viktor_back.png");
                RenderVerifyCameraToPng(hubCam, 1280, 960, shotBack);
                writtenFiles.Add(shotBack);
            }
            finally
            {
                if (heroLod != null) heroLod.ForceLOD(-1);
                UnityEngine.Object.DestroyImmediate(hubCamGo);
            }

            // Shot 4: coop_4player_lineup.png (1920x1080) in isolated daylight preview scene
            UnityEngine.SceneManagement.Scene lineupScene = EditorSceneManager.NewPreviewScene();
            try
            {
                SetupCharVerifyStudio(lineupScene, tempMaterials);
                GameObject lineupCamGo = new GameObject("CharV3LineupCam");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lineupCamGo, lineupScene);
                Camera lineupCam = lineupCamGo.AddComponent<Camera>();
                ConfigureCharVerifyCamera(lineupCam, lineupScene, fov: 38f);
                lineupCam.transform.position = new Vector3(0f, 1.30f, 4.65f);
                lineupCam.transform.LookAt(new Vector3(0f, 0.96f, 0f), Vector3.up);

                GameObject survivorFbx = AssetDatabase.LoadAssetAtPath<GameObject>(SurvivorFbxPath);
                if (survivorFbx == null) throw new Exception($"Missing {SurvivorFbxPath}");
                RuntimeAnimatorController coopAc = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(SurvivorCoopControllerPath)
                    ?? AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(SurvivorControllerPath);

                float[] slotPositionsX = { -2.10f, -0.70f, 0.70f, 2.10f };
                for (int slot = 0; slot < 4; slot++)
                {
                    GameObject holder = new GameObject($"LineupAvatar_Slot{slot}");
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(holder, lineupScene);
                    holder.transform.position = new Vector3(slotPositionsX[slot], 0f, 0f);
                    holder.transform.rotation = Quaternion.Euler(0f, 14f, 0f);

                    var avatar = holder.AddComponent<CoopRemotePlayerAvatar>();
                    avatar.Initialize((ulong)slot, $"Slot {slot}", survivorFbx, coopAc);
                    avatar.AppearanceRig?.SyncBlendShapesFromCurrentLayerStates();
                    avatar.ApplyCallsignSlot(slot);

                    LODGroup lg = holder.GetComponentInChildren<LODGroup>(true);
                    if (lg != null) lg.ForceLOD(0);

                    Animator anim = avatar.CharacterAnimator;
                    if (anim != null && anim.runtimeAnimatorController != null)
                    {
                        anim.Update(0.05f);
                    }
                }

                string shotLineup = Path.Combine(outDir, "coop_4player_lineup.png");
                RenderVerifyCameraToPng(lineupCam, 1920, 1080, shotLineup);
                writtenFiles.Add(shotLineup);
            }
            finally
            {
                if (lineupScene.IsValid()) EditorSceneManager.ClosePreviewScene(lineupScene);
            }

            // Shot 5: fp_viktor_arms_v3.png (1280x720) in isolated daylight preview scene
            UnityEngine.SceneManagement.Scene fpScene = EditorSceneManager.NewPreviewScene();
            try
            {
                SetupCharVerifyStudio(fpScene, tempMaterials);

                GameObject playerRoot = new GameObject("CharV3FpPlayerRoot");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(playerRoot, fpScene);

                GameObject camTarget = new GameObject("CameraTarget");
                camTarget.transform.SetParent(playerRoot.transform, false);
                camTarget.transform.localPosition = new Vector3(0f, 1.55f, 0f);

                Camera fpCam = camTarget.AddComponent<Camera>();
                ConfigureCharVerifyCamera(fpCam, fpScene, fov: 68f);

                GameObject weaponPivot = new GameObject("WeaponPivot");
                weaponPivot.transform.SetParent(camTarget.transform, false);
                weaponPivot.transform.localPosition = new Vector3(0.32f, -0.28f, 0.44f);

                var bridge = playerRoot.AddComponent<PlayerCombatBridge>();
                var so = new SerializedObject(bridge);
                SerializedProperty pivotProp = so.FindProperty("_weaponPivot");
                if (pivotProp != null) pivotProp.objectReferenceValue = weaponPivot.transform;
                SerializedProperty originProp = so.FindProperty("_attackOriginOverride");
                if (originProp != null) originProp.objectReferenceValue = camTarget.transform;
                SerializedProperty fovProp = so.FindProperty("_defaultBaseFov");
                if (fovProp != null) fovProp.floatValue = 68f;
                TextAsset combatJson = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/combat_noise.json");
                if (combatJson != null) so.FindProperty("_combatConfigJson").objectReferenceValue = combatJson;
                TextAsset weaponsJson = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/weapons.json");
                if (weaponsJson != null) so.FindProperty("_weaponsConfigJson").objectReferenceValue = weaponsJson;
                so.ApplyModifiedPropertiesWithoutUndo();

                bridge.ConfigureWeaponCatalog(WeaponCatalogConfig.Default());
                bridge.SetBaseFieldOfView(68f);
                bridge.EquipWeaponsAndAttachments("melee_crowbar", "gun_carbine_556", WeaponAttachmentFlags.None, totalAmmo: 30, switchToFirearm: true);
                bridge.SetAimDownSightsInput(false);
                bridge.SyncWeaponVisuals();

                FpWeaponArmsController arms = bridge.FpArmsController;
                if (arms != null && arms.IsArmsVisible)
                {
                    arms.SolveArmsNow(0f);
                }

                string shotFp = Path.Combine(outDir, "fp_viktor_arms_v3.png");
                RenderVerifyCameraToPng(fpCam, 1280, 720, shotFp);
                writtenFiles.Add(shotFp);
            }
            finally
            {
                if (fpScene.IsValid()) EditorSceneManager.ClosePreviewScene(fpScene);
            }

            var sb = new System.Text.StringBuilder(256);
            sb.Append($"CaptureCharacterV3PilotGateShots OK: {writtenFiles.Count} PNGs -> {outDir}/");
            for (int i = 0; i < writtenFiles.Count; i++)
            {
                long len = File.Exists(writtenFiles[i]) ? new FileInfo(writtenFiles[i]).Length : 0;
                sb.Append($" | {Path.GetFileName(writtenFiles[i])} ({len / 1024} KB)");
            }

            string result = sb.ToString();
            Debug.Log("[ZSE] " + result);
            return result;
        }
        finally
        {
            RenderTexture.active = prevActiveRt;
            for (int i = 0; i < tempMaterials.Count; i++)
            {
                if (tempMaterials[i] != null) UnityEngine.Object.DestroyImmediate(tempMaterials[i]);
            }
        }
    }

    private static void SetupCharVerifyStudio(UnityEngine.SceneManagement.Scene scene, List<Material> tempMaterials)
    {
        Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material floorMat = new Material(litShader) { color = new Color(0.28f, 0.30f, 0.32f, 1f) };
        Material wallMat = new Material(litShader) { color = new Color(0.36f, 0.38f, 0.40f, 1f) };
        tempMaterials.Add(floorMat);
        tempMaterials.Add(wallMat);

        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "CharVerifyFloor";
        floor.transform.position = Vector3.zero;
        floor.transform.localScale = new Vector3(3f, 1f, 3f);
        floor.GetComponent<Renderer>().sharedMaterial = floorMat;
        ZseRenderingLayers.ApplyRendererLayerMask(floor.transform, ZseRenderingLayers.EnvironmentMask);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(floor, scene);

        GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Quad);
        wall.name = "CharVerifyBackdrop";
        wall.transform.position = new Vector3(0f, 2.2f, -4.5f);
        wall.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
        wall.transform.localScale = new Vector3(14f, 6f, 1f);
        wall.GetComponent<Renderer>().sharedMaterial = wallMat;
        ZseRenderingLayers.ApplyRendererLayerMask(wall.transform, ZseRenderingLayers.EnvironmentMask);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(wall, scene);

        Light key = CreateCharVerifyDirectional(scene, "CharVerifyKey", new Vector3(34f, 145f, 0f), new Color(1.0f, 0.96f, 0.90f, 1f), 1.65f, LightShadows.Soft);
        ZseRenderingLayers.ConfigureLightRenderingLayers(key, ZseRenderingLayers.WorldLightMask);

        Light rim = CreateCharVerifyDirectional(scene, "CharVerifyRim", new Vector3(24f, -32f, 0f), new Color(0.76f, 0.86f, 1.0f, 1f), 0.72f, LightShadows.None);
        ZseRenderingLayers.ConfigureLightRenderingLayers(rim, ZseRenderingLayers.WorldLightMask);

        Light fill = CreateCharVerifyDirectional(scene, "CharVerifyFill", new Vector3(12f, -142f, 0f), new Color(0.92f, 0.94f, 0.98f, 1f), 0.58f, LightShadows.None);
        ZseRenderingLayers.ConfigureLightRenderingLayers(fill, ZseRenderingLayers.WorldLightMask);
    }

    private static Light CreateCharVerifyDirectional(UnityEngine.SceneManagement.Scene scene, string name, Vector3 euler, Color color, float intensity, LightShadows shadows)
    {
        var go = new GameObject(name);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
        go.transform.rotation = Quaternion.Euler(euler);
        Light l = go.AddComponent<Light>();
        l.type = LightType.Directional;
        l.color = color;
        l.intensity = intensity;
        l.shadows = shadows;
        return l;
    }

    private static void ConfigureCharVerifyCamera(Camera cam, UnityEngine.SceneManagement.Scene scene, float fov)
    {
        cam.scene = scene;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.24f, 0.26f, 0.28f, 1f);
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.02f;
        cam.farClipPlane = 60f;
        cam.cullingMask = ~0;
        cam.allowHDR = true;
    }

    private static void RenderVerifyCameraToPng(Camera cam, int width, int height, string outputPath)
    {
        RenderTexture rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
        rt.antiAliasing = 1;
        RenderTexture prevActive = RenderTexture.active;
        RenderTexture prevTarget = cam.targetTexture;
        Texture2D tex = null;
        try
        {
            cam.targetTexture = rt;
            RenderTexture.active = rt;
            cam.Render();

            tex = new Texture2D(width, height, TextureFormat.RGB24, mipChain: false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            File.WriteAllBytes(outputPath, tex.EncodeToPNG());
        }
        finally
        {
            cam.targetTexture = prevTarget;
            RenderTexture.active = prevActive;
            RenderTexture.ReleaseTemporary(rt);
            if (tex != null) UnityEngine.Object.DestroyImmediate(tex);
        }
    }

    private static GameObject FindObjectInSceneByName(UnityEngine.SceneManagement.Scene scene, string objectName)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            Transform[] all = roots[i].GetComponentsInChildren<Transform>(includeInactive: true);
            for (int t = 0; t < all.Length; t++)
            {
                if (string.Equals(all[t].name, objectName, StringComparison.Ordinal))
                {
                    return all[t].gameObject;
                }
            }
        }

        return null;
    }

    private static Camera FindFirstCameraInScene(UnityEngine.SceneManagement.Scene scene)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            Camera cam = roots[i].GetComponentInChildren<Camera>(includeInactive: false);
            if (cam != null) return cam;
        }

        return null;
    }

    private static void SetCharacterModeKeyword(Material mat, string activeKeyword)
    {
        mat.DisableKeyword("_CHAR_MODE_SKIN");
        mat.DisableKeyword("_CHAR_MODE_CLOTH");
        mat.DisableKeyword("_CHAR_MODE_HAIR");
        mat.EnableKeyword(activeKeyword);
    }

    private static Material BuildCharV3Skin(
        string matName,
        Shader charPbr,
        string albedoTexName,
        string normalTexName,
        string maskMapTexName,
        string detailNormalTexName,
        float bumpScale,
        float occlusionStrength,
        float detailTiling,
        float detailBumpScale,
        float sssStrength,
        Color sssColor)
    {
        Material mat = LoadOrCreateMaterial(matName, charPbr);
        SetCharacterModeKeyword(mat, "_CHAR_MODE_SKIN");

        Texture2D albedo = LoadCharTex(albedoTexName);
        Texture2D normal = LoadCharTex(normalTexName);
        Texture2D maskMap = LoadCharTex(maskMapTexName);
        Texture2D detail = LoadCharTex(detailNormalTexName);

        if (albedo != null) mat.SetTexture("_BaseMap", albedo);
        mat.SetColor("_BaseColor", Color.white);
        if (normal != null) mat.SetTexture("_BumpMap", normal);
        mat.SetFloat("_BumpScale", bumpScale);
        if (maskMap != null) mat.SetTexture("_MaskMap", maskMap);
        mat.SetFloat("_MetallicScale", 1.0f);
        mat.SetFloat("_SmoothnessScale", 1.0f);
        mat.SetFloat("_OcclusionStrength", occlusionStrength);
        if (detail != null) mat.SetTexture("_DetailBumpMap", detail);
        mat.SetFloat("_DetailTiling", detailTiling);
        mat.SetFloat("_DetailBumpScale", detailBumpScale);
        mat.SetTexture("_ZoneMaskMap", null);
        mat.SetFloat("_UseZoneMask", 0.0f);
        mat.SetFloat("_SssStrength", sssStrength);
        mat.SetColor("_SssColor", sssColor);
        mat.SetFloat("_DirtAmount", 0.0f);
        mat.SetFloat("_BloodAmount", 0.0f);
        mat.SetColor("_EmissionColor", Color.black);
        mat.SetFloat("_Cull", 2.0f);
        mat.renderQueue = -1;

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material BuildCharV3Cloth(
        string matName,
        Shader charPbr,
        string albedoTexName,
        string normalTexName,
        string maskMapTexName,
        string zoneMaskTexName,
        string detailNormalTexName,
        float bumpScale,
        float occlusionStrength,
        float detailTiling,
        float detailBumpScale,
        float sheenStrength,
        Color sheenColor,
        Color patchColor)
    {
        Material mat = LoadOrCreateMaterial(matName, charPbr);
        SetCharacterModeKeyword(mat, "_CHAR_MODE_CLOTH");

        Texture2D albedo = LoadCharTex(albedoTexName);
        Texture2D normal = LoadCharTex(normalTexName);
        Texture2D maskMap = LoadCharTex(maskMapTexName);
        Texture2D zoneMask = LoadCharTex(zoneMaskTexName);
        Texture2D detail = LoadCharTex(detailNormalTexName);

        if (albedo != null) mat.SetTexture("_BaseMap", albedo);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetColor("_SecondaryTint", Color.white);
        mat.SetColor("_PatchColor", patchColor);
        if (normal != null) mat.SetTexture("_BumpMap", normal);
        mat.SetFloat("_BumpScale", bumpScale);
        if (maskMap != null) mat.SetTexture("_MaskMap", maskMap);
        if (zoneMask != null) mat.SetTexture("_ZoneMaskMap", zoneMask);
        mat.SetFloat("_UseZoneMask", 1.0f);
        mat.SetFloat("_MetallicScale", 1.0f);
        mat.SetFloat("_SmoothnessScale", 1.0f);
        mat.SetFloat("_OcclusionStrength", occlusionStrength);
        if (detail != null) mat.SetTexture("_DetailBumpMap", detail);
        mat.SetFloat("_DetailTiling", detailTiling);
        mat.SetFloat("_DetailBumpScale", detailBumpScale);
        mat.SetFloat("_SheenStrength", sheenStrength);
        mat.SetColor("_SheenColor", sheenColor);
        mat.SetFloat("_DirtAmount", 0.0f);
        mat.SetFloat("_BloodAmount", 0.0f);
        mat.SetColor("_EmissionColor", Color.black);
        mat.SetFloat("_Cull", 2.0f);
        mat.renderQueue = -1;

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material BuildCharV3Hair(
        string matName,
        Shader charPbr,
        string albedoTexName,
        float cutoff,
        float hairSpecStrength,
        float hairRootShadow)
    {
        Material mat = LoadOrCreateMaterial(matName, charPbr);
        SetCharacterModeKeyword(mat, "_CHAR_MODE_HAIR");

        Texture2D albedo = LoadCharTex(albedoTexName);
        if (albedo != null) mat.SetTexture("_BaseMap", albedo);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetTexture("_BumpMap", null);
        mat.SetTexture("_MaskMap", null);
        mat.SetTexture("_DetailBumpMap", null);
        mat.SetFloat("_DetailBumpScale", 0.0f);
        mat.SetTexture("_ZoneMaskMap", null);
        mat.SetFloat("_UseZoneMask", 0.0f);
        mat.SetFloat("_MetallicScale", 0.0f);
        mat.SetFloat("_SmoothnessScale", 0.28f);
        mat.SetFloat("_OcclusionStrength", 0.0f);
        mat.SetFloat("_Cutoff", cutoff);
        mat.SetFloat("_HairSpecStrength", hairSpecStrength);
        mat.SetFloat("_HairRootShadow", hairRootShadow);
        mat.SetFloat("_DirtAmount", 0.0f);
        mat.SetFloat("_BloodAmount", 0.0f);
        mat.SetColor("_EmissionColor", Color.black);
        mat.SetFloat("_Cull", 0.0f);
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;

        EditorUtility.SetDirty(mat);
        return mat;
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
        return BuildCharLitCustomMaps(
            matName,
            shader,
            texPrefix + "_Albedo",
            texPrefix + "_Normal",
            texPrefix + "_AO",
            texPrefix + "_MetallicSmoothness",
            tint,
            metallic,
            smoothness,
            bumpScale,
            tiling,
            occlusionStrength);
    }

    private static Material BuildCharLitCustomMaps(
        string matName,
        Shader shader,
        string albedoTexName,
        string normalTexName,
        string aoTexName,
        string msTexName,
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

        Texture2D albedo = string.IsNullOrEmpty(albedoTexName) ? null : LoadCharTex(albedoTexName);
        Texture2D normal = string.IsNullOrEmpty(normalTexName) ? null : LoadCharTex(normalTexName);
        Texture2D ms = string.IsNullOrEmpty(msTexName) ? null : LoadCharTex(msTexName);
        Texture2D ao = string.IsNullOrEmpty(aoTexName) ? null : LoadCharTex(aoTexName);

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
