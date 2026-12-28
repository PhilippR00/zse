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
    private const string WalkerMaleAFbxPath = CharModelRoot + "/Char_Zombie_Walker_MaleA.fbx";
    private const string WalkerFemaleAFbxPath = CharModelRoot + "/Char_Zombie_Walker_FemaleA.fbx";
    private const string WalkerMaleBFbxPath = CharModelRoot + "/Char_Zombie_Walker_MaleB.fbx";
    private const string RunnerMaleFbxPath = CharModelRoot + "/Char_Zombie_Runner_Male.fbx";
    private const string RunnerFemaleFbxPath = CharModelRoot + "/Char_Zombie_Runner_Female.fbx";
    private const string HowlerFbxPath = CharModelRoot + "/Char_Zombie_Howler.fbx";
    private const string RiotFbxPath = CharModelRoot + "/Char_Zombie_Riot.fbx";
    private const string CrawlerFbxPath = CharModelRoot + "/Char_Zombie_Crawler.fbx";
    private const string BruiserFbxPath = CharModelRoot + "/Char_Zombie_Bruiser.fbx";
    private const string RaiderScoutFbxPath = CharModelRoot + "/Char_Raider_Scout.fbx";
    private const string RaiderBreacherFbxPath = CharModelRoot + "/Char_Raider_Breacher.fbx";
    private const string RaiderMarksmanFbxPath = CharModelRoot + "/Char_Raider_Marksman.fbx";
    private const string RaiderLeaderFbxPath = CharModelRoot + "/Char_Raider_Leader.fbx";
    private const string CrewMedicFbxPath = CharModelRoot + "/Char_Crew_Medic.fbx";
    private const string CrewWeaponsFbxPath = CharModelRoot + "/Char_Crew_Weapons.fbx";
    private const string CrewArmorFbxPath = CharModelRoot + "/Char_Crew_Armor.fbx";
    private const string CrewCookFbxPath = CharModelRoot + "/Char_Crew_Cook.fbx";
    private const string CrewMechanicFbxPath = CharModelRoot + "/Char_Crew_Mechanic.fbx";

    private const string SurvivorControllerPath = AnimRoot + "/AC_Survivor_Hub.controller";
    private const string SurvivorCoopControllerPath = AnimRoot + "/AC_Survivor_Coop.controller";
    private const string RaidCorePrefabPath = "Assets/_Project/Prefabs/Core/RaidCoreSystems.prefab";
    private const string WalkerControllerPath = AnimRoot + "/AC_Zombie_Walker.controller";
    private const string RunnerControllerPath = AnimRoot + "/AC_Zombie_Runner.controller";
    private const string CrawlerControllerPath = AnimRoot + "/AC_Zombie_Crawler.controller";
    private const string HowlerControllerPath = AnimRoot + "/AC_Zombie_Howler.controller";
    private const string BruiserControllerPath = AnimRoot + "/AC_Zombie_Bruiser.controller";
    private const string RaiderFirearmControllerPath = AnimRoot + "/AC_Raider_Firearm.controller";
    private const string RaiderMeleeControllerPath = AnimRoot + "/AC_Raider_Melee.controller";
    private const string RaiderRifleControllerPath = AnimRoot + "/AC_Raider_Rifle.controller";

    private const string WalkerPrefabPath = PrefabEnemiesRoot + "/Zombie_Walker.prefab";
    private const string WalkerMaleAPrefabPath = PrefabEnemiesRoot + "/Zombie_Walker_MaleA.prefab";
    private const string WalkerFemaleAPrefabPath = PrefabEnemiesRoot + "/Zombie_Walker_FemaleA.prefab";
    private const string WalkerMaleBPrefabPath = PrefabEnemiesRoot + "/Zombie_Walker_MaleB.prefab";
    private const string RunnerPrefabPath = PrefabEnemiesRoot + "/Zombie_Runner.prefab";
    private const string RunnerMalePrefabPath = PrefabEnemiesRoot + "/Zombie_Runner_Male.prefab";
    private const string RunnerFemalePrefabPath = PrefabEnemiesRoot + "/Zombie_Runner_Female.prefab";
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
    private const string Map03ScenePath = "Assets/_Project/Scenes/Map03_Klaerwerk.unity";
    private const string Map04ScenePath = "Assets/_Project/Scenes/Map04_Klinik.unity";
    private const string Map05ScenePath = "Assets/_Project/Scenes/Map05_Bahnhof.unity";
    private const string Map06ScenePath = "Assets/_Project/Scenes/Map06_Chemiepark.unity";

    private enum ZombieAnimatorKind
    {
        Walker,
        Runner,
        Crawler,
        Howler,
        Bruiser
    }

    private struct ZombieV3VariantSpec
    {
        public string ShortName;
        public string PrefabName;
        public string FbxPath;
        public EnemyArchetype Archetype;
        public int VariantIndex;
        public ZombieAnimatorKind AnimatorKind;
        public float NavRadius;
        public float NavHeight;
        public float Speed;
        public float Accel;
        public float EyeHeight;
        public float AngularSpeed;
        public int DefaultEnemyId;
    }

    private static ZombieV3VariantSpec[] GetZombieV3VariantSpecs()
    {
        return new[]
        {
            new ZombieV3VariantSpec { ShortName = "WalkerM_A", PrefabName = "Zombie_Walker_MaleA", FbxPath = WalkerMaleAFbxPath, Archetype = EnemyArchetype.Walker, VariantIndex = 0, AnimatorKind = ZombieAnimatorKind.Walker, NavRadius = 0.45f, NavHeight = 1.80f, Speed = 1.1f, Accel = 6f, EyeHeight = 1.45f, AngularSpeed = 175f, DefaultEnemyId = 2 },
            new ZombieV3VariantSpec { ShortName = "WalkerF_A", PrefabName = "Zombie_Walker_FemaleA", FbxPath = WalkerFemaleAFbxPath, Archetype = EnemyArchetype.Walker, VariantIndex = 1, AnimatorKind = ZombieAnimatorKind.Walker, NavRadius = 0.42f, NavHeight = 1.68f, Speed = 1.1f, Accel = 6f, EyeHeight = 1.38f, AngularSpeed = 175f, DefaultEnemyId = 3 },
            new ZombieV3VariantSpec { ShortName = "WalkerM_B", PrefabName = "Zombie_Walker_MaleB", FbxPath = WalkerMaleBFbxPath, Archetype = EnemyArchetype.Walker, VariantIndex = 2, AnimatorKind = ZombieAnimatorKind.Walker, NavRadius = 0.45f, NavHeight = 1.77f, Speed = 1.1f, Accel = 6f, EyeHeight = 1.43f, AngularSpeed = 175f, DefaultEnemyId = 4 },
            new ZombieV3VariantSpec { ShortName = "RunnerM", PrefabName = "Zombie_Runner_Male", FbxPath = RunnerMaleFbxPath, Archetype = EnemyArchetype.Runner, VariantIndex = 0, AnimatorKind = ZombieAnimatorKind.Runner, NavRadius = 0.38f, NavHeight = 1.75f, Speed = 1.9f, Accel = 12f, EyeHeight = 1.40f, AngularSpeed = 290f, DefaultEnemyId = 6 },
            new ZombieV3VariantSpec { ShortName = "RunnerF", PrefabName = "Zombie_Runner_Female", FbxPath = RunnerFemaleFbxPath, Archetype = EnemyArchetype.Runner, VariantIndex = 1, AnimatorKind = ZombieAnimatorKind.Runner, NavRadius = 0.36f, NavHeight = 1.66f, Speed = 1.9f, Accel = 12f, EyeHeight = 1.35f, AngularSpeed = 290f, DefaultEnemyId = 7 },
            new ZombieV3VariantSpec { ShortName = "Howler", PrefabName = "Zombie_Howler", FbxPath = HowlerFbxPath, Archetype = EnemyArchetype.Howler, VariantIndex = 0, AnimatorKind = ZombieAnimatorKind.Howler, NavRadius = 0.36f, NavHeight = 1.72f, Speed = 1.5f, Accel = 9f, EyeHeight = 1.45f, AngularSpeed = 290f, DefaultEnemyId = 10 },
            new ZombieV3VariantSpec { ShortName = "Riot", PrefabName = "Zombie_Riot", FbxPath = RiotFbxPath, Archetype = EnemyArchetype.Riot, VariantIndex = 0, AnimatorKind = ZombieAnimatorKind.Walker, NavRadius = 0.45f, NavHeight = 1.84f, Speed = 1.0f, Accel = 6f, EyeHeight = 1.45f, AngularSpeed = 175f, DefaultEnemyId = 11 },
            new ZombieV3VariantSpec { ShortName = "Crawler", PrefabName = "Zombie_Crawler", FbxPath = CrawlerFbxPath, Archetype = EnemyArchetype.Crawler, VariantIndex = 0, AnimatorKind = ZombieAnimatorKind.Crawler, NavRadius = 0.38f, NavHeight = 1.08f, Speed = 0.9f, Accel = 10f, EyeHeight = 0.85f, AngularSpeed = 220f, DefaultEnemyId = 12 },
            new ZombieV3VariantSpec { ShortName = "Bruiser", PrefabName = "Zombie_Bruiser", FbxPath = BruiserFbxPath, Archetype = EnemyArchetype.Bruiser, VariantIndex = 0, AnimatorKind = ZombieAnimatorKind.Bruiser, NavRadius = 0.50f, NavHeight = 2.02f, Speed = 1.0f, Accel = 5.5f, EyeHeight = 1.68f, AngularSpeed = 160f, DefaultEnemyId = 13 }
        };
    }

    private struct RaiderV3RoleSpec
    {
        public string ShortName;
        public string PrefabName;
        public string FbxPath;
        public RaiderRole Role;
        public bool HasHair;
        public string WeaponResourcePath;
    }

    private static RaiderV3RoleSpec[] GetRaiderV3RoleSpecs()
    {
        return new[]
        {
            new RaiderV3RoleSpec
            {
                ShortName = "RaiderScout",
                PrefabName = "Raider_Scout",
                FbxPath = RaiderScoutFbxPath,
                Role = RaiderRole.Scout,
                HasHair = true,
                WeaponResourcePath = "Weapons/World/WP_Smg9mm_World"
            },
            new RaiderV3RoleSpec
            {
                ShortName = "RaiderBreacher",
                PrefabName = "Raider_Breacher",
                FbxPath = RaiderBreacherFbxPath,
                Role = RaiderRole.Breacher,
                HasHair = false,
                WeaponResourcePath = "Weapons/World/WP_Shotgun12g_World"
            },
            new RaiderV3RoleSpec
            {
                ShortName = "RaiderMarksman",
                PrefabName = "Raider_Marksman",
                FbxPath = RaiderMarksmanFbxPath,
                Role = RaiderRole.Marksman,
                HasHair = true,
                WeaponResourcePath = "Weapons/World/WP_DmrSks_World"
            },
            new RaiderV3RoleSpec
            {
                ShortName = "RaiderLeader",
                PrefabName = "Raider_Leader",
                FbxPath = RaiderLeaderFbxPath,
                Role = RaiderRole.Leader,
                HasHair = false,
                WeaponResourcePath = "Weapons/World/WP_Carbine556_World"
            }
        };
    }

    private static string[] GetAllSixRaidScenePaths()
    {
        return new[]
        {
            Map01ScenePath,
            Map02ScenePath,
            Map03ScenePath,
            Map04ScenePath,
            Map05ScenePath,
            Map06ScenePath
        };
    }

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

    public static string BuildZombiesV3Roster()
    {
        EnsureFolder(CharTexRoot);
        EnsureFolder(CharMatRoot);
        EnsureFolder(AnimRoot);
        EnsureFolder(PrefabEnemiesRoot);
        EnsureFolder(ResourcesEnemiesRoot);

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        ConfigureCharacterTextureImporters();
        Dictionary<string, Material> zombieMats = CreateOrUpdateZombieV3Materials();
        int legacyDeleted = CleanupLegacyV2ZombieAssets();

        Dictionary<string, bool> walkerLoopFlags = BuildWalkerLoopFlags();
        Dictionary<string, bool> runnerLoopFlags = BuildRunnerLoopFlags();
        ZombieV3VariantSpec[] specs = GetZombieV3VariantSpecs();
        var zombieFbxPaths = new string[specs.Length];

        for (int i = 0; i < specs.Length; i++)
        {
            zombieFbxPaths[i] = specs[i].FbxPath;
            bool useRunnerLoops = specs[i].AnimatorKind == ZombieAnimatorKind.Runner ||
                                  specs[i].AnimatorKind == ZombieAnimatorKind.Howler ||
                                  specs[i].AnimatorKind == ZombieAnimatorKind.Crawler;
            ConfigureHumanoidCharacterFbx(
                specs[i].FbxPath,
                zombieMats,
                useRunnerLoops ? runnerLoopFlags : walkerLoopFlags);
        }

        VerifyZeroPlasterNormalOnAssets(zombieFbxPaths);

        Dictionary<string, AnimationClip> baseClips = ConfigureAndLoadAllMixamoClips();
        Dictionary<string, AnimationClip> v3Clips = ConfigureAndLoadOptionalMixamoV3Clips(baseClips, out HashSet<string> nativeV3Clips, out _);
        bool hasDedicatedCrawl = nativeV3Clips.Contains("Crawler_Crawl");

        AnimatorController walkerAc = CreateOrUpdateZombieAnimatorController(WalkerMaleAFbxPath, WalkerControllerPath, isRunner: false);
        AnimatorController runnerAc = CreateOrUpdateZombieAnimatorController(RunnerMaleFbxPath, RunnerControllerPath, isRunner: true);
        AnimatorController crawlerAc = CreateOrUpdateCrawlerAnimatorController(v3Clips, nativeV3Clips);
        AnimatorController howlerAc = CreateOrUpdateHowlerAnimatorController(v3Clips, nativeV3Clips);
        AnimatorController bruiserAc = CreateOrUpdateBruiserAnimatorController(v3Clips, nativeV3Clips);

        RebuildAllElevenZombiePrefabs(walkerAc, runnerAc, crawlerAc, howlerAc, bruiserAc, zombieMats, hasDedicatedCrawl);

        int scenesSynced = 0;
        int zombiesReplaced = 0;
        string[] raidScenes = GetAllSixRaidScenePaths();
        for (int i = 0; i < raidScenes.Length; i++)
        {
            if (!File.Exists(raidScenes[i])) continue;
            zombiesReplaced += SyncSceneZombiesAndPointers(raidScenes[i]);
            scenesSynced++;
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        return $"BuildZombiesV3Roster OK: {zombieMats.Count} zombie v3 materials (0x plaster), {legacyDeleted} legacy v2 zombie assets deleted, 9 Humanoid FBXs configured, 11 zombie prefabs rebuilt ({PrefabEnemiesRoot} + {ResourcesEnemiesRoot}), {scenesSynced} raid scenes synced ({zombiesReplaced} static zombie instances replaced).";
    }

    public static string BuildRaidersV3Roster()
    {
        EnsureFolder(CharTexRoot);
        EnsureFolder(CharMatRoot);
        EnsureFolder(AnimRoot);
        EnsureFolder(PrefabEnemiesRoot);
        EnsureFolder(ResourcesEnemiesRoot);

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        ConfigureCharacterTextureImporters();
        Dictionary<string, Material> raiderMats = CreateOrUpdateRaiderV3Materials();
        int legacyDeleted = CleanupLegacyV2RaiderAssets();

        Dictionary<string, bool> raiderLoopFlags = BuildRaiderLoopFlags();
        RaiderV3RoleSpec[] specs = GetRaiderV3RoleSpecs();
        var raiderFbxPaths = new string[specs.Length];

        for (int i = 0; i < specs.Length; i++)
        {
            raiderFbxPaths[i] = specs[i].FbxPath;
            ConfigureHumanoidCharacterFbx(specs[i].FbxPath, raiderMats, raiderLoopFlags);
        }

        VerifyZeroPlasterNormalOnAssets(raiderFbxPaths);

        Dictionary<string, AnimationClip> baseClips = ConfigureAndLoadAllMixamoClips();
        Dictionary<string, AnimationClip> v3Clips = ConfigureAndLoadOptionalMixamoV3Clips(baseClips, out HashSet<string> nativeV3Clips, out _);

        AnimatorController raiderFirearmAc = CreateOrUpdateRaiderAnimatorController(RaiderScoutFbxPath, RaiderFirearmControllerPath, isFirearm: true, v3Clips, nativeV3Clips);
        AnimatorController raiderMeleeAc = CreateOrUpdateRaiderAnimatorController(RaiderBreacherFbxPath, RaiderMeleeControllerPath, isFirearm: false, v3Clips, nativeV3Clips);
        AnimatorController raiderRifleAc = CreateOrUpdateRaiderRifleAnimatorController(v3Clips, nativeV3Clips);

        RebuildAllFourRaiderRolePrefabs(raiderMats, raiderFirearmAc, raiderMeleeAc, raiderRifleAc);
        RebuildRaiderHostilePrefab(raiderMats, raiderFirearmAc, raiderMeleeAc);

        int scenesSynced = 0;
        int raidersReplaced = 0;
        string[] raidScenes = GetAllSixRaidScenePaths();
        for (int i = 0; i < raidScenes.Length; i++)
        {
            if (!File.Exists(raidScenes[i])) continue;
            raidersReplaced += SyncSceneRaidersAndSurvivorTemplate(raidScenes[i]);
            scenesSynced++;
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        return $"BuildRaidersV3Roster OK: {raiderMats.Count} raider v3 materials (0x plaster), {legacyDeleted} legacy v2 raider assets deleted, 4 Humanoid Raider FBXs configured, 4 role prefabs (Scout/Breacher/Marksman/Leader) + Raider_Hostile rebuilt in {PrefabEnemiesRoot} & mirrored to {ResourcesEnemiesRoot}, {scenesSynced} raid scenes checked ({raidersReplaced} static raider instances replaced).";
    }

    public static string BuildRaiderV2RolesAndPrefabs()
    {
        return BuildRaidersV3Roster();
    }

    private struct CrewV3RoleSpec
    {
        public string RoleId;
        public string ShortName;
        public string FbxPath;
        public string SeatAnchorName;
        public string ObjectName;
        public float OutfitGain;
        public float SssStrength;
    }

    private static CrewV3RoleSpec[] GetCrewV3RoleSpecs()
    {
        return new[]
        {
            new CrewV3RoleSpec { RoleId = "crew_medic",    ShortName = "CrewMedic",    FbxPath = CrewMedicFbxPath,    SeatAnchorName = "Anchor_CrewSeat_Medic",    ObjectName = "CrewChar_Medic",    OutfitGain = 1.08f, SssStrength = 0.44f },
            new CrewV3RoleSpec { RoleId = "crew_weapons",  ShortName = "CrewWeapons",  FbxPath = CrewWeaponsFbxPath,  SeatAnchorName = "Anchor_CrewSeat_Weapons",  ObjectName = "CrewChar_Weapons",  OutfitGain = 1.06f, SssStrength = 0.42f },
            new CrewV3RoleSpec { RoleId = "crew_armor",    ShortName = "CrewArmor",    FbxPath = CrewArmorFbxPath,    SeatAnchorName = "Anchor_CrewSeat_Armor",    ObjectName = "CrewChar_Armor",    OutfitGain = 1.12f, SssStrength = 0.44f },
            new CrewV3RoleSpec { RoleId = "crew_cook",     ShortName = "CrewCook",     FbxPath = CrewCookFbxPath,     SeatAnchorName = "Anchor_CrewSeat_Cook",     ObjectName = "CrewChar_Cook",     OutfitGain = 1.05f, SssStrength = 0.44f },
            new CrewV3RoleSpec { RoleId = "crew_mechanic", ShortName = "CrewMechanic", FbxPath = CrewMechanicFbxPath, SeatAnchorName = "Anchor_CrewSeat_Mechanic", ObjectName = "CrewChar_Mechanic", OutfitGain = 1.12f, SssStrength = 0.40f },
        };
    }

    /// <summary>
    /// Configures all 5 Hub-Bunker v3 Crew Specialist characters (Issue #176):
    /// textures (compressed RTX-3070 budget), ZSE/CharacterPBR Skin/Cloth/Hair materials,
    /// translucent polycarbonate lens material, and valid Unity Humanoid FBX avatars.
    /// </summary>
    public static string BuildCrewV3Roster()
    {
        EnsureFolder(CharTexRoot);
        EnsureFolder(CharMatRoot);

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        ConfigureCharacterTextureImporters();
        Dictionary<string, Material> crewMats = CreateOrUpdateCrewV3Materials();

        CrewV3RoleSpec[] specs = GetCrewV3RoleSpecs();
        var fbxPaths = new string[specs.Length];
        var emptyClipFlags = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        int configured = 0;
        for (int i = 0; i < specs.Length; i++)
        {
            fbxPaths[i] = specs[i].FbxPath;
            if (!File.Exists(specs[i].FbxPath))
            {
                Debug.LogWarning($"[BuildCrewV3Roster] Missing crew FBX '{specs[i].FbxPath}'. Run Tools/Blender/build_crew_characters.py first.");
                continue;
            }
            ConfigureHumanoidCharacterFbx(specs[i].FbxPath, crewMats, emptyClipFlags);
            configured++;
        }

        if (configured == specs.Length)
        {
            VerifyZeroPlasterNormalOnAssets(fbxPaths);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return $"BuildCrewV3Roster OK: {crewMats.Count} crew materials updated (0x plaster), {configured}/{specs.Length} Humanoid crew FBXs configured.";
    }

    private static Dictionary<string, Material> CreateOrUpdateCrewV3Materials()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) throw new Exception("URP Lit shader not found.");
        Shader charPbr = Shader.Find("ZSE/CharacterPBR");
        if (charPbr == null) throw new Exception("ZSE/CharacterPBR shader not found.");

        var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
        CrewV3RoleSpec[] specs = GetCrewV3RoleSpecs();
        for (int i = 0; i < specs.Length; i++)
        {
            string s = specs[i].ShortName;
            dict[$"Mat_Char_V3_{s}_Head"] = BuildCharV3Skin(
                $"Mat_Char_V3_{s}_Head",
                charPbr,
                albedoTexName: $"T_Char_V3_{s}_Head_Albedo",
                normalTexName: $"T_Char_V3_{s}_Head_Normal",
                maskMapTexName: $"T_Char_V3_{s}_Head_MaskMap",
                detailNormalTexName: "T_Char_Detail_SkinPores_Normal",
                bumpScale: 0.44f,
                occlusionStrength: 0.56f,
                detailTiling: 24.0f,
                detailBumpScale: 0.08f,
                sssStrength: specs[i].SssStrength,
                sssColor: new Color(0.86f, 0.34f, 0.21f, 1f));

            dict[$"Mat_Char_V3_{s}_Outfit"] = BuildCharV3Cloth(
                $"Mat_Char_V3_{s}_Outfit",
                charPbr,
                albedoTexName: $"T_Char_V3_{s}_Outfit_Albedo",
                normalTexName: $"T_Char_V3_{s}_Outfit_Normal",
                maskMapTexName: $"T_Char_V3_{s}_Outfit_MaskMap",
                zoneMaskTexName: $"T_Char_V3_{s}_Outfit_ZoneMask",
                detailNormalTexName: "T_Char_Detail_ClothWeave_Normal",
                bumpScale: 0.88f,
                occlusionStrength: 0.72f,
                detailTiling: 36.0f,
                detailBumpScale: 0.08f,
                sheenStrength: 0.22f,
                sheenColor: new Color(0.72f, 0.70f, 0.66f, 1f),
                patchColor: Color.white,
                albedoGain: specs[i].OutfitGain);

            dict[$"Mat_Char_V3_{s}_Hair"] = BuildCharV3Hair(
                $"Mat_Char_V3_{s}_Hair",
                charPbr,
                albedoTexName: $"T_Char_V3_{s}_Hair_Albedo",
                cutoff: 0.26f,
                hairSpecStrength: 0.16f,
                hairRootShadow: 0.28f);
        }

        dict["Mat_Char_V3_Viktor_Eye"] = BuildCharLit(
            "Mat_Char_V3_Viktor_Eye", urpLit, "T_Char_Eye_Viktor",
            Color.white, metallic: 0.0f, smoothness: 0.92f, bumpScale: 0.0f, Vector2.one, occlusionStrength: 0.0f);

        Material glassMat = LoadOrCreateMaterial("Mat_Char_V3_CrewGlass", urpLit);
        glassMat.SetColor("_BaseColor", new Color(0.78f, 0.86f, 0.90f, 0.36f));
        glassMat.SetFloat("_Surface", 1.0f);
        glassMat.SetFloat("_Blend", 0.0f);
        glassMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        glassMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        glassMat.SetFloat("_ZWrite", 0.0f);
        glassMat.SetFloat("_Metallic", 0.12f);
        glassMat.SetFloat("_Smoothness", 0.92f);
        glassMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        glassMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        EditorUtility.SetDirty(glassMat);
        dict["Mat_Char_V3_CrewGlass"] = glassMat;

        AssetDatabase.SaveAssets();
        return dict;
    }

    public static string BuildPhase2B()
    {
        string zombieResult = BuildZombiesV3Roster();
        string raiderResult = BuildRaidersV3Roster();
        EnsureCoopLobbyNetworkPrefab();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        return $"{zombieResult}\n{raiderResult}\nCo-op prefab ensured.";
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

    public static string BuildMixamoV3AndFacialMimic()
    {
        EnsureFolder(AnimRoot);
        EnsureFolder(MixamoAnimRoot + "/Survivor");
        EnsureFolder(MixamoAnimRoot + "/Zombies");
        EnsureFolder(MixamoAnimRoot + "/Raiders");
        EnsureFolder(PrefabEnemiesRoot);
        EnsureFolder(ResourcesEnemiesRoot);

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        Dictionary<string, AnimationClip> baseClips = ConfigureAndLoadAllMixamoClips();
        Dictionary<string, AnimationClip> v3Clips = ConfigureAndLoadOptionalMixamoV3Clips(
            baseClips,
            out HashSet<string> nativeV3Clips,
            out List<string> missingV3Paths);
        bool hasDedicatedCrawl = nativeV3Clips.Contains("Crawler_Crawl");

        Dictionary<string, Material> charMats = LoadExistingCharacterMaterials();

        AnimatorController walkerAc = AssetDatabase.LoadAssetAtPath<AnimatorController>(WalkerControllerPath)
            ?? CreateOrUpdateZombieAnimatorController(WalkerMaleAFbxPath, WalkerControllerPath, isRunner: false);
        AnimatorController runnerAc = AssetDatabase.LoadAssetAtPath<AnimatorController>(RunnerControllerPath)
            ?? CreateOrUpdateZombieAnimatorController(RunnerMaleFbxPath, RunnerControllerPath, isRunner: true);
        AnimatorController meleeAc = AssetDatabase.LoadAssetAtPath<AnimatorController>(RaiderMeleeControllerPath)
            ?? CreateOrUpdateRaiderAnimatorController(RaiderBreacherFbxPath, RaiderMeleeControllerPath, isFirearm: false, v3Clips, nativeV3Clips);

        AnimatorController crawlerAc = CreateOrUpdateCrawlerAnimatorController(v3Clips, nativeV3Clips);
        AnimatorController howlerAc = CreateOrUpdateHowlerAnimatorController(v3Clips, nativeV3Clips);
        AnimatorController bruiserAc = CreateOrUpdateBruiserAnimatorController(v3Clips, nativeV3Clips);
        AnimatorController raiderFirearmAc = CreateOrUpdateRaiderAnimatorController(RaiderScoutFbxPath, RaiderFirearmControllerPath, isFirearm: true, v3Clips, nativeV3Clips);
        AnimatorController raiderRifleAc = CreateOrUpdateRaiderRifleAnimatorController(v3Clips, nativeV3Clips);

        RebuildAllElevenZombiePrefabs(walkerAc, runnerAc, crawlerAc, howlerAc, bruiserAc, charMats, hasDedicatedCrawl);
        RebuildAllFourRaiderRolePrefabs(charMats, raiderFirearmAc, meleeAc, raiderRifleAc);
        RebuildRaiderHostilePrefab(charMats, raiderFirearmAc, meleeAc);

        bool hubUpdated = EnsureHubSurvivorFacialController();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        return $"BuildMixamoV3AndFacialMimic OK: {nativeV3Clips.Count}/12 Mixamo v3 clips native ({missingV3Paths.Count} fallback, hasDedicatedCrawl={hasDedicatedCrawl}), 5 controllers updated (Crawler/Howler/Bruiser/Raider_Firearm/Raider_Rifle), 11 zombie prefabs + 4 raider role prefabs + Raider_Hostile rebuilt ({PrefabEnemiesRoot} + {ResourcesEnemiesRoot}), HubSurvivorHero facial controller updated={hubUpdated}.";
    }

    private static Dictionary<string, Material> LoadExistingCharacterMaterials()
    {
        var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
        if (!AssetDatabase.IsValidFolder(CharMatRoot))
        {
            return dict;
        }

        string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { CharMatRoot });
        for (int i = 0; i < matGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(matGuids[i]);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null)
            {
                dict[Path.GetFileNameWithoutExtension(path)] = mat;
            }
        }

        return dict;
    }

    private static void RebuildAllElevenZombiePrefabs(
        AnimatorController walkerAc,
        AnimatorController runnerAc,
        AnimatorController crawlerAc,
        AnimatorController howlerAc,
        AnimatorController bruiserAc,
        Dictionary<string, Material> charMats,
        bool hasDedicatedCrawlAnimation)
    {
        ZombieV3VariantSpec[] specs = GetZombieV3VariantSpecs();
        for (int i = 0; i < specs.Length; i++)
        {
            ZombieV3VariantSpec s = specs[i];
            AnimatorController ac = s.AnimatorKind switch
            {
                ZombieAnimatorKind.Runner => runnerAc,
                ZombieAnimatorKind.Crawler => crawlerAc,
                ZombieAnimatorKind.Howler => howlerAc,
                ZombieAnimatorKind.Bruiser => bruiserAc,
                _ => walkerAc
            };
            RebuildZombiePrefab(
                $"{PrefabEnemiesRoot}/{s.PrefabName}.prefab",
                s.PrefabName,
                s.Archetype,
                s.VariantIndex,
                s.FbxPath,
                ac,
                charMats,
                s.NavRadius,
                s.NavHeight,
                s.Speed,
                s.Accel,
                s.EyeHeight,
                s.AngularSpeed,
                s.DefaultEnemyId,
                hasDedicatedCrawlAnimation);
        }

        // Back-compat aliases backed by primary v3 variants (MaleA / Male).
        RebuildZombiePrefab(WalkerPrefabPath, "Zombie_Walker", EnemyArchetype.Walker, 0, WalkerMaleAFbxPath, walkerAc, charMats, 0.45f, 1.80f, 1.1f, 6f, 1.45f, 175f, 2, hasDedicatedCrawlAnimation);
        RebuildZombiePrefab(RunnerPrefabPath, "Zombie_Runner", EnemyArchetype.Runner, 0, RunnerMaleFbxPath, runnerAc, charMats, 0.38f, 1.75f, 1.9f, 12f, 1.40f, 290f, 6, hasDedicatedCrawlAnimation);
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
            bool isV3Crew = fileName.StartsWith("T_Char_V3_Crew", StringComparison.OrdinalIgnoreCase);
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
                int v3MaxSize;
                if (isDetailNormal)
                {
                    v3MaxSize = 256;
                }
                else if (isV3Viktor)
                {
                    // Hero Viktor quality: Head/Outfit Albedo 2048, Normal/MaskMap/Hair 1024, ZoneMask 512 (RGB-only BC1).
                    v3MaxSize = isV3ZoneMask
                        ? 512
                        : ((isV3Albedo && !isV3HairAlbedo) ? 2048 : 1024);
                }
                else if (isV3Crew)
                {
                    // 5 Hub-Bunker Crew v3 budget (non-crew base = 60.83 MB, pool cap < 65.0 MB):
                    // Head/Outfit Albedo 512 (BC1); Head/Outfit Normal, Outfit MaskMap & Hair Albedo 256;
                    // Head MaskMap & ZoneMask 128 -> ~3.49 MB total for 5 crew (~64.32 MB pool).
                    bool isV3HeadMaskMap = isV3MaskMap && fileName.EndsWith("_Head_MaskMap", StringComparison.OrdinalIgnoreCase);
                    if (isV3HeadMaskMap || isV3ZoneMask)
                    {
                        v3MaxSize = 128;
                    }
                    else if (isV3Normal || isV3MaskMap || isV3HairAlbedo)
                    {
                        v3MaxSize = 256;
                    }
                    else
                    {
                        v3MaxSize = 512;
                    }
                }
                else
                {
                    // 13 Enemy v3 budget (< 65 MB total character pool incl. Viktor + shared):
                    // Head/Outfit Albedo & Outfit Normal 1024; Head Normal, Outfit MaskMap & ZoneMask 512;
                    // Head MaskMap & Hair Albedo 256.
                    bool isV3HeadNormal = isV3Normal && fileName.EndsWith("_Head_Normal", StringComparison.OrdinalIgnoreCase);
                    bool isV3HeadMaskMap = isV3MaskMap && fileName.EndsWith("_Head_MaskMap", StringComparison.OrdinalIgnoreCase);
                    if (isV3HairAlbedo || isV3HeadMaskMap)
                    {
                        v3MaxSize = 256;
                    }
                    else if (isV3HeadNormal || isV3MaskMap || isV3ZoneMask)
                    {
                        v3MaxSize = 512;
                    }
                    else
                    {
                        v3MaxSize = 1024;
                    }
                }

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
                else if (isV3ZoneMask || (isV3Albedo && !isV3HairAlbedo))
                {
                    // Guarantee RGB-only BC1 (4 bpp) for linear ZoneMask & opaque Albedo maps.
                    if (importer.alphaSource != TextureImporterAlphaSource.None) { importer.alphaSource = TextureImporterAlphaSource.None; v3Dirty = true; }
                    if (importer.alphaIsTransparency) { importer.alphaIsTransparency = false; v3Dirty = true; }
                    if (isV3Albedo && importer.anisoLevel != 8) { importer.anisoLevel = 8; v3Dirty = true; }
                }
                else if (isV3HairAlbedo)
                {
                    if (importer.alphaSource != TextureImporterAlphaSource.FromInput) { importer.alphaSource = TextureImporterAlphaSource.FromInput; v3Dirty = true; }
                    if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; v3Dirty = true; }
                    if (importer.anisoLevel != 8) { importer.anisoLevel = 8; v3Dirty = true; }
                }
                else if (isDetailNormal || isV3Normal)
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
            bool isNewRaiderV2 =
                fileName.StartsWith("T_Char_Raider_Scout_", StringComparison.OrdinalIgnoreCase) ||
                fileName.StartsWith("T_Char_Raider_Breacher_", StringComparison.OrdinalIgnoreCase) ||
                fileName.StartsWith("T_Char_Raider_Marksman_", StringComparison.OrdinalIgnoreCase) ||
                fileName.StartsWith("T_Char_Raider_Leader_", StringComparison.OrdinalIgnoreCase);
            bool isBakedCharUv = fileName.StartsWith("T_Char_Viktor_", StringComparison.OrdinalIgnoreCase) ||
                                 isNewRaiderV2;
            bool isLinearAoOrMs = fileName.EndsWith("_AO", StringComparison.OrdinalIgnoreCase) ||
                                  fileName.EndsWith("_MetallicSmoothness", StringComparison.OrdinalIgnoreCase);
            TextureWrapMode desiredWrap = (isSkinHero || isEye || isHairCard || isBakedCharUv)
                ? TextureWrapMode.Clamp
                : TextureWrapMode.Repeat;
            int desiredMaxSize;
            if (isEye || isHairCard || string.Equals(fileName, "T_Char_WaxedCanvas_Olive_Normal", StringComparison.OrdinalIgnoreCase))
            {
                desiredMaxSize = 512;
            }
            else if (fileName.StartsWith("T_Char_CorduraNylon_Slate_", StringComparison.OrdinalIgnoreCase))
            {
                desiredMaxSize = 256;
            }
            else if (isNewRaiderV2)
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
            bumpScale: 0.42f,
            occlusionStrength: 0.58f,
            detailTiling: 24.0f,
            detailBumpScale: 0.09f,
            sssStrength: 0.48f,
            sssColor: new Color(0.88f, 0.32f, 0.19f, 1f));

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

        // Shared active legacy materials still embedded in Char_Survivor_Hub.fbx / Char_Raider_*.fbx
        dict["Mat_Char_Survivor_Rubber"] = BuildCharLit(
            "Mat_Char_Survivor_Rubber", urpLit, "T_Char_CorduraNylon_Slate",
            new Color(0.56f, 0.56f, 0.55f, 1f), metallic: 0.02f, smoothness: 0.20f, bumpScale: 0.55f, new Vector2(3.2f, 3.2f), occlusionStrength: 0.60f);

        dict["Mat_Char_Gunmetal"] = BuildCharLit(
            "Mat_Char_Gunmetal", urpLit, "T_Char_CorduraNylon_Slate",
            new Color(0.56f, 0.60f, 0.64f, 1f), metallic: 0.78f, smoothness: 0.58f, bumpScale: 0.28f, new Vector2(3.0f, 3.0f), occlusionStrength: 0.55f);

        dict["Mat_Char_LampEmissive"] = BuildCharEmissive(
            "Mat_Char_LampEmissive", urpLit, ZseArtPalette.StreetLampWarm, ZseArtPalette.StreetLampWarm * 2.6f);

        dict["Mat_Char_CrowbarRed"] = BuildCharSolid(
            "Mat_Char_CrowbarRed", urpLit, new Color(0.50f, 0.14f, 0.12f, 1f), metallic: 0.34f, smoothness: 0.46f);

        AssetDatabase.SaveAssets();
        return dict;
    }

    private static Dictionary<string, Material> CreateOrUpdateZombieV3Materials()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) throw new Exception("URP Lit shader not found.");
        Shader charPbr = Shader.Find("ZSE/CharacterPBR");
        if (charPbr == null) throw new Exception("ZSE/CharacterPBR shader not found.");

        var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
        ZombieV3VariantSpec[] specs = GetZombieV3VariantSpecs();
        for (int i = 0; i < specs.Length; i++)
        {
            string s = specs[i].ShortName;
            string headMat = $"Mat_Char_V3_{s}_Head";
            string outfitMat = $"Mat_Char_V3_{s}_Outfit";
            string hairMat = $"Mat_Char_V3_{s}_Hair";

            bool isRunner = string.Equals(s, "RunnerM", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(s, "RunnerF", StringComparison.OrdinalIgnoreCase);
            float outfitGain = isRunner ? 1.15f
                : (string.Equals(s, "Riot", StringComparison.OrdinalIgnoreCase) ? 1.45f
                    : (string.Equals(s, "Howler", StringComparison.OrdinalIgnoreCase) ? 1.22f : 1.35f));
            Color patchColor = string.Equals(s, "Bruiser", StringComparison.OrdinalIgnoreCase)
                ? new Color(0.76f, 0.56f, 0.18f, 1f)
                : (string.Equals(s, "Riot", StringComparison.OrdinalIgnoreCase)
                    ? new Color(0.46f, 0.49f, 0.52f, 1f)
                    : Color.white);

            dict[headMat] = BuildCharV3Skin(
                headMat,
                charPbr,
                albedoTexName: $"T_Char_V3_{s}_Head_Albedo",
                normalTexName: $"T_Char_V3_{s}_Head_Normal",
                maskMapTexName: $"T_Char_V3_{s}_Head_MaskMap",
                detailNormalTexName: "T_Char_Detail_SkinPores_Normal",
                bumpScale: 0.72f,
                occlusionStrength: 0.44f,
                detailTiling: 24.0f,
                detailBumpScale: 0.10f,
                sssStrength: 0.18f,
                sssColor: new Color(0.54f, 0.26f, 0.22f, 1f),
                albedoGain: 1.48f);

            dict[outfitMat] = BuildCharV3Cloth(
                outfitMat,
                charPbr,
                albedoTexName: $"T_Char_V3_{s}_Outfit_Albedo",
                normalTexName: $"T_Char_V3_{s}_Outfit_Normal",
                maskMapTexName: $"T_Char_V3_{s}_Outfit_MaskMap",
                zoneMaskTexName: $"T_Char_V3_{s}_Outfit_ZoneMask",
                detailNormalTexName: "T_Char_Detail_ClothWeave_Normal",
                bumpScale: 0.90f,
                occlusionStrength: 0.48f,
                detailTiling: 36.0f,
                detailBumpScale: 0.08f,
                sheenStrength: 0.26f,
                sheenColor: new Color(0.72f, 0.70f, 0.66f, 1f),
                patchColor: patchColor,
                albedoGain: outfitGain);

            dict[hairMat] = BuildCharV3Hair(
                hairMat,
                charPbr,
                albedoTexName: $"T_Char_V3_{s}_Hair_Albedo",
                cutoff: 0.20f,
                hairSpecStrength: 0.22f,
                hairRootShadow: 0.24f,
                albedoGain: 1.55f);
        }

        // Shared 0-extra-texture-set zombie materials
        dict["Mat_Char_V3_Zombie_Eye"] = BuildCharLitCustomMaps(
            "Mat_Char_V3_Zombie_Eye",
            urpLit,
            albedoTexName: "T_Char_Eye_Zombie_Albedo",
            normalTexName: null,
            aoTexName: null,
            msTexName: null,
            tint: Color.white,
            metallic: 0.0f,
            smoothness: 0.85f,
            bumpScale: 0.0f,
            tiling: Vector2.one,
            occlusionStrength: 0.0f);

        dict["Mat_Char_V3_Zombie_Teeth"] = BuildCharSolid(
            "Mat_Char_V3_Zombie_Teeth",
            urpLit,
            new Color(0.58f, 0.52f, 0.39f, 1f),
            metallic: 0.0f,
            smoothness: 0.42f);

        dict["Mat_Char_V3_Zombie_Tongue"] = BuildCharSolid(
            "Mat_Char_V3_Zombie_Tongue",
            urpLit,
            new Color(0.26f, 0.08f, 0.08f, 1f),
            metallic: 0.0f,
            smoothness: 0.72f);

        dict["Mat_Char_V3_RiotVisor"] = BuildCharTransparentLit(
            "Mat_Char_V3_RiotVisor",
            urpLit,
            new Color(0.32f, 0.38f, 0.45f, 0.46f),
            metallic: 0.26f,
            smoothness: 0.94f);
        dict["Mat_Char_V3_RiotVisor"].SetFloat("_SpecularHighlights", 1.0f);
        dict["Mat_Char_V3_RiotVisor"].SetFloat("_EnvironmentReflections", 1.0f);
        EditorUtility.SetDirty(dict["Mat_Char_V3_RiotVisor"]);

        AssetDatabase.SaveAssets();
        return dict;
    }

    private static int CleanupLegacyV2ZombieAssets()
    {
        int deleted = 0;

        if (AssetDatabase.IsValidFolder(CharMatRoot))
        {
            string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { CharMatRoot });
            for (int i = 0; i < matGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(matGuids[i]);
                string fileName = Path.GetFileNameWithoutExtension(path);
                if (fileName.StartsWith("Mat_Char_Zombie_", StringComparison.OrdinalIgnoreCase))
                {
                    if (AssetDatabase.DeleteAsset(path))
                    {
                        deleted++;
                    }
                }
            }
        }

        if (AssetDatabase.IsValidFolder(CharTexRoot))
        {
            string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { CharTexRoot });
            for (int i = 0; i < texGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(texGuids[i]);
                string fileName = Path.GetFileName(path);
                if (string.Equals(fileName, "T_Char_Eye_Zombie_Albedo.png", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (fileName.StartsWith("T_Char_Zombie_", StringComparison.OrdinalIgnoreCase) &&
                    fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                {
                    if (AssetDatabase.DeleteAsset(path))
                    {
                        deleted++;
                    }
                }
            }
        }

        return deleted;
    }

    private static Dictionary<string, Material> CreateOrUpdateRaiderV3Materials()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) throw new Exception("URP Lit shader not found.");
        Shader charPbr = Shader.Find("ZSE/CharacterPBR");
        if (charPbr == null) throw new Exception("ZSE/CharacterPBR shader not found.");

        var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
        RaiderV3RoleSpec[] specs = GetRaiderV3RoleSpecs();
        for (int i = 0; i < specs.Length; i++)
        {
            RaiderV3RoleSpec spec = specs[i];
            string s = spec.ShortName;
            string headMat = $"Mat_Char_V3_{s}_Head";
            string outfitMat = $"Mat_Char_V3_{s}_Outfit";

            dict[headMat] = BuildCharV3Skin(
                headMat,
                charPbr,
                albedoTexName: $"T_Char_V3_{s}_Head_Albedo",
                normalTexName: $"T_Char_V3_{s}_Head_Normal",
                maskMapTexName: $"T_Char_V3_{s}_Head_MaskMap",
                detailNormalTexName: "T_Char_Detail_SkinPores_Normal",
                bumpScale: 0.45f,
                occlusionStrength: 0.52f,
                detailTiling: 24.0f,
                detailBumpScale: 0.09f,
                sssStrength: 0.42f,
                sssColor: new Color(0.86f, 0.31f, 0.19f, 1f),
                albedoGain: 1.08f);

            dict[outfitMat] = BuildCharV3Cloth(
                outfitMat,
                charPbr,
                albedoTexName: $"T_Char_V3_{s}_Outfit_Albedo",
                normalTexName: $"T_Char_V3_{s}_Outfit_Normal",
                maskMapTexName: $"T_Char_V3_{s}_Outfit_MaskMap",
                zoneMaskTexName: $"T_Char_V3_{s}_Outfit_ZoneMask",
                detailNormalTexName: "T_Char_Detail_ClothWeave_Normal",
                bumpScale: 0.92f,
                occlusionStrength: 0.68f,
                detailTiling: 36.0f,
                detailBumpScale: 0.08f,
                sheenStrength: 0.22f,
                sheenColor: new Color(0.72f, 0.70f, 0.66f, 1f),
                patchColor: new Color(0.85f, 0.64f, 0.15f, 1f),
                albedoGain: 1.08f);

            string hairTexName = $"T_Char_V3_{s}_Hair_Albedo";
            bool includeHair = spec.HasHair ||
                               (spec.Role == RaiderRole.Leader && LoadCharTex(hairTexName) != null);
            if (includeHair)
            {
                string hairMat = $"Mat_Char_V3_{s}_Hair";
                dict[hairMat] = BuildCharV3Hair(
                    hairMat,
                    charPbr,
                    albedoTexName: hairTexName,
                    cutoff: 0.24f,
                    hairSpecStrength: 0.18f,
                    hairRootShadow: 0.28f);
            }
        }

        // Shared 0-extra-texture-set Raider v3 materials
        dict["Mat_Char_V3_Raider_Eye"] = BuildCharLitCustomMaps(
            "Mat_Char_V3_Raider_Eye",
            urpLit,
            albedoTexName: "T_Char_Eye_Viktor_Albedo",
            normalTexName: null,
            aoTexName: null,
            msTexName: null,
            tint: Color.white,
            metallic: 0.0f,
            smoothness: 0.90f,
            bumpScale: 0.0f,
            tiling: Vector2.one,
            occlusionStrength: 0.0f);

        dict["Mat_Char_V3_RaiderLens"] = BuildCharTransparentLit(
            "Mat_Char_V3_RaiderLens",
            urpLit,
            new Color(0.10f, 0.13f, 0.16f, 0.58f),
            metallic: 0.25f,
            smoothness: 0.92f);

        Material lampEmissive = AssetDatabase.LoadAssetAtPath<Material>($"{CharMatRoot}/Mat_Char_LampEmissive.mat")
            ?? BuildCharEmissive("Mat_Char_LampEmissive", urpLit, ZseArtPalette.StreetLampWarm, ZseArtPalette.StreetLampWarm * 2.6f);
        dict["Mat_Char_LampEmissive"] = lampEmissive;

        AssetDatabase.SaveAssets();
        return dict;
    }

    private static bool IsStaleLegacyMaterialName(string matName)
    {
        if (string.IsNullOrEmpty(matName)) return false;
        if (matName.StartsWith("Mat_Char_Raider_", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(matName, "Mat_Char_BrassAmber", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(matName, "Mat_Char_QuarantineAmber", StringComparison.OrdinalIgnoreCase)) return true;
        if (matName.StartsWith("Mat_Char_Survivor_", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(matName, "Mat_Char_Survivor_Rubber", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return false;
    }

    private static int RemoveStaleLegacyRemapsFromImporter(ModelImporter importer)
    {
        if (importer == null) return 0;
        Dictionary<AssetImporter.SourceAssetIdentifier, UnityEngine.Object> map = importer.GetExternalObjectMap();
        if (map == null || map.Count == 0) return 0;

        int removed = 0;
        foreach (KeyValuePair<AssetImporter.SourceAssetIdentifier, UnityEngine.Object> kvp in map.ToArray())
        {
            bool isLegacyKey = kvp.Key.type == typeof(Material) && IsStaleLegacyMaterialName(kvp.Key.name);
            bool isLegacyVal = kvp.Value is Material mat && mat != null && IsStaleLegacyMaterialName(mat.name);
            if (isLegacyKey || isLegacyVal)
            {
                importer.RemoveRemap(kvp.Key);
                removed++;
            }
        }

        return removed;
    }

    private static int CleanupLegacyV2RaiderAssets()
    {
        // Strip stale Mat_Char_Raider_* / unused Mat_Char_Survivor_* remaps from all Character & FP Arms FBX metas.
        string[] fbxPathsToClean =
        {
            SurvivorFbxPath,
            CharModelRoot + "/FP_Viktor_Arms.fbx",
            WalkerMaleAFbxPath,
            WalkerFemaleAFbxPath,
            WalkerMaleBFbxPath,
            RunnerMaleFbxPath,
            RunnerFemaleFbxPath,
            BruiserFbxPath,
            CrawlerFbxPath,
            HowlerFbxPath,
            RiotFbxPath,
            RaiderScoutFbxPath,
            RaiderBreacherFbxPath,
            RaiderMarksmanFbxPath,
            RaiderLeaderFbxPath
        };
        for (int i = 0; i < fbxPathsToClean.Length; i++)
        {
            var importer = AssetImporter.GetAtPath(fbxPathsToClean[i]) as ModelImporter;
            if (importer != null && RemoveStaleLegacyRemapsFromImporter(importer) > 0)
            {
                importer.SaveAndReimport();
            }
        }

        int deleted = 0;

        if (AssetDatabase.IsValidFolder(CharMatRoot))
        {
            string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { CharMatRoot });
            for (int i = 0; i < matGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(matGuids[i]);
                string fileName = Path.GetFileNameWithoutExtension(path);
                if (fileName.StartsWith("Mat_Char_Raider_", StringComparison.OrdinalIgnoreCase))
                {
                    if (AssetDatabase.DeleteAsset(path))
                    {
                        deleted++;
                    }
                }
            }
        }

        if (AssetDatabase.IsValidFolder(CharTexRoot))
        {
            string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { CharTexRoot });
            for (int i = 0; i < texGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(texGuids[i]);
                string fileName = Path.GetFileName(path);
                if (fileName.StartsWith("T_Char_Raider_", StringComparison.OrdinalIgnoreCase) &&
                    fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                {
                    if (AssetDatabase.DeleteAsset(path))
                    {
                        deleted++;
                    }
                }
            }
        }

        return deleted;
    }

    private static Dictionary<string, Material> CreateOrUpdatePhase2BMaterials()
    {
        Dictionary<string, Material> dict = CreateOrUpdateSurvivorMaterials();

        foreach (KeyValuePair<string, Material> kvp in CreateOrUpdateZombieV3Materials())
        {
            dict[kvp.Key] = kvp.Value;
        }

        foreach (KeyValuePair<string, Material> kvp in CreateOrUpdateRaiderV3Materials())
        {
            dict[kvp.Key] = kvp.Value;
        }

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

        RemoveStaleLegacyRemapsFromImporter(importer);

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

    private static AnimatorController CreateOrUpdateCrawlerAnimatorController(
        Dictionary<string, AnimationClip> v3Clips,
        HashSet<string> nativeV3Clips)
    {
        AvatarMask upperBodyMask = CreateOrUpdateUpperBodyMask("Mask_Zombie_UpperBody.mask");
        AnimatorController controller = LoadOrResetAnimatorController(CrawlerControllerPath);
        AddStandardZombieParameters(controller);

        AnimatorControllerLayer[] baseLayers = controller.layers;
        baseLayers[0].iKPass = true;
        controller.layers = baseLayers;

        AnimatorStateMachine sm = controller.layers[0].stateMachine;
        AnimatorState stLocomotion = controller.CreateBlendTreeInController("Locomotion", out BlendTree locoTree, 0);
        locoTree.blendType = BlendTreeType.Simple1D;
        locoTree.blendParameter = "Speed";
        locoTree.useAutomaticThresholds = false;
        locoTree.AddChild(ResolveMixamoV3Clip(v3Clips, nativeV3Clips, "Crawler_Idle", "Idle_Twitch"), 0.0f);
        locoTree.AddChild(ResolveMixamoV3Clip(v3Clips, nativeV3Clips, "Crawler_Crawl", "Walk_Stalk"), 1.25f);

        ConfigureZombieLocomotionState(stLocomotion);
        sm.defaultState = stLocomotion;

        AnimatorState stAttack = sm.AddState("Crawler_Attack");
        stAttack.motion = ResolveMixamoV3Clip(v3Clips, nativeV3Clips, "Crawler_Attack", "Attack_Bite");
        stAttack.iKOnFeet = true;
        stAttack.mirrorParameterActive = true;
        stAttack.mirrorParameter = "MirrorGait";

        AnimatorState stDeath = sm.AddState("Death");
        stDeath.motion = RequireMixamoClip(v3Clips, "Death");
        stDeath.speed = 1.75f;
        stDeath.mirrorParameterActive = true;
        stDeath.mirrorParameter = "MirrorGait";

        AddAnyTransition(sm, stAttack, 0.12f, ("Attack", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddAnyTransition(sm, stDeath, 0.14f, ("IsDead", AnimatorConditionMode.If, 0f));
        AddExitTransition(stAttack, stLocomotion, 0.16f);
        AddTransition(stDeath, stLocomotion, 0.18f, ("IsDead", AnimatorConditionMode.IfNot, 0f));

        AddZombieUpperBodyHitLayer(controller, upperBodyMask, RequireMixamoClip(v3Clips, "Hit_React"));

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return controller;
    }

    private static AnimatorController CreateOrUpdateHowlerAnimatorController(
        Dictionary<string, AnimationClip> v3Clips,
        HashSet<string> nativeV3Clips)
    {
        AvatarMask upperBodyMask = CreateOrUpdateUpperBodyMask("Mask_Zombie_UpperBody.mask");
        AnimatorController controller = LoadOrResetAnimatorController(HowlerControllerPath);
        AddStandardZombieParameters(controller);
        controller.AddParameter(new AnimatorControllerParameter { name = "IsScreaming", type = AnimatorControllerParameterType.Bool, defaultBool = false });
        controller.AddParameter(new AnimatorControllerParameter { name = "Scream", type = AnimatorControllerParameterType.Trigger });

        AnimatorControllerLayer[] baseLayers = controller.layers;
        baseLayers[0].iKPass = true;
        controller.layers = baseLayers;

        AnimatorStateMachine sm = controller.layers[0].stateMachine;
        AnimatorState stLocomotion = controller.CreateBlendTreeInController("Locomotion", out BlendTree locoTree, 0);
        locoTree.blendType = BlendTreeType.Simple1D;
        locoTree.blendParameter = "Speed";
        locoTree.useAutomaticThresholds = false;
        locoTree.AddChild(RequireMixamoClip(v3Clips, "Idle_Twitch"), 0.0f);
        locoTree.AddChild(RequireMixamoClip(v3Clips, "Walk_Stalk"), 1.90f);
        locoTree.AddChild(RequireMixamoClip(v3Clips, "Sprint_Aggressive"), 5.20f);

        ConfigureZombieLocomotionState(stLocomotion);
        sm.defaultState = stLocomotion;

        AnimatorState stScream = sm.AddState("Scream");
        stScream.motion = ResolveMixamoV3Clip(v3Clips, nativeV3Clips, "Howler_Scream", "Attack_Slash");
        stScream.iKOnFeet = true;
        stScream.mirrorParameterActive = true;
        stScream.mirrorParameter = "MirrorGait";

        AnimatorState stAttack = sm.AddState("Attack_Slash");
        stAttack.motion = RequireMixamoClip(v3Clips, "Attack_Slash");
        stAttack.iKOnFeet = true;
        stAttack.mirrorParameterActive = true;
        stAttack.mirrorParameter = "MirrorGait";

        AnimatorState stDeath = sm.AddState("Death");
        stDeath.motion = RequireMixamoClip(v3Clips, "Death");
        stDeath.speed = 1.75f;
        stDeath.mirrorParameterActive = true;
        stDeath.mirrorParameter = "MirrorGait";

        AddAnyTransitionAllowSelf(sm, stScream, 0.08f, ("Scream", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddTransition(stLocomotion, stScream, 0.10f, ("IsScreaming", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddTransition(stScream, stLocomotion, 0.14f, ("IsScreaming", AnimatorConditionMode.IfNot, 0f));
        AddExitTransitionWithCondition(stScream, stLocomotion, 0.14f, 0.90f, ("IsScreaming", AnimatorConditionMode.IfNot, 0f));

        AddAnyTransition(sm, stAttack, 0.12f, ("Attack", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddAnyTransition(sm, stDeath, 0.14f, ("IsDead", AnimatorConditionMode.If, 0f));
        AddExitTransition(stAttack, stLocomotion, 0.16f);
        AddTransition(stDeath, stLocomotion, 0.18f, ("IsDead", AnimatorConditionMode.IfNot, 0f));

        AddZombieUpperBodyHitLayer(controller, upperBodyMask, RequireMixamoClip(v3Clips, "Hit_React"));

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return controller;
    }

    private static AnimatorController CreateOrUpdateBruiserAnimatorController(
        Dictionary<string, AnimationClip> v3Clips,
        HashSet<string> nativeV3Clips)
    {
        AvatarMask upperBodyMask = CreateOrUpdateUpperBodyMask("Mask_Zombie_UpperBody.mask");
        AnimatorController controller = LoadOrResetAnimatorController(BruiserControllerPath);
        AddStandardZombieParameters(controller);
        controller.AddParameter(new AnimatorControllerParameter { name = "IsCharging", type = AnimatorControllerParameterType.Bool, defaultBool = false });

        AnimatorControllerLayer[] baseLayers = controller.layers;
        baseLayers[0].iKPass = true;
        controller.layers = baseLayers;

        AnimatorStateMachine sm = controller.layers[0].stateMachine;
        AnimatorState stLocomotion = controller.CreateBlendTreeInController("Locomotion", out BlendTree locoTree, 0);
        locoTree.blendType = BlendTreeType.Simple1D;
        locoTree.blendParameter = "Speed";
        locoTree.useAutomaticThresholds = false;
        locoTree.AddChild(RequireMixamoClip(v3Clips, "Idle"), 0.0f);
        locoTree.AddChild(ResolveMixamoV3Clip(v3Clips, nativeV3Clips, "Bruiser_Walk", "Walk_Shamble"), 1.05f);
        locoTree.AddChild(ResolveMixamoV3Clip(v3Clips, nativeV3Clips, "Bruiser_Charge", "Chase"), 3.80f);

        ConfigureZombieLocomotionState(stLocomotion);
        sm.defaultState = stLocomotion;

        AnimatorState stCharge = sm.AddState("Bruiser_Charge");
        stCharge.motion = ResolveMixamoV3Clip(v3Clips, nativeV3Clips, "Bruiser_Charge", "Chase");
        ConfigureZombieLocomotionState(stCharge);

        AnimatorState stSmash = sm.AddState("Bruiser_Smash");
        stSmash.motion = ResolveMixamoV3Clip(v3Clips, nativeV3Clips, "Bruiser_Smash", "Attack_Bite");
        stSmash.iKOnFeet = true;
        stSmash.mirrorParameterActive = true;
        stSmash.mirrorParameter = "MirrorGait";

        AnimatorState stDeath = sm.AddState("Death");
        stDeath.motion = RequireMixamoClip(v3Clips, "Death");
        stDeath.speed = 1.75f;
        stDeath.mirrorParameterActive = true;
        stDeath.mirrorParameter = "MirrorGait";

        AddTransition(stLocomotion, stCharge, 0.12f, ("IsCharging", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddTransition(stCharge, stLocomotion, 0.14f, ("IsCharging", AnimatorConditionMode.IfNot, 0f));

        AddAnyTransition(sm, stSmash, 0.12f, ("Attack", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddAnyTransition(sm, stDeath, 0.14f, ("IsDead", AnimatorConditionMode.If, 0f));
        AddExitTransition(stSmash, stLocomotion, 0.16f);
        AddTransition(stDeath, stLocomotion, 0.18f, ("IsDead", AnimatorConditionMode.IfNot, 0f));

        AddZombieUpperBodyHitLayer(controller, upperBodyMask, RequireMixamoClip(v3Clips, "Hit_React"));

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return controller;
    }

    private static void AddStandardZombieParameters(AnimatorController controller)
    {
        controller.AddParameter(new AnimatorControllerParameter { name = "Speed", type = AnimatorControllerParameterType.Float, defaultFloat = 0f });
        controller.AddParameter(new AnimatorControllerParameter { name = "MoveAnimSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        controller.AddParameter(new AnimatorControllerParameter { name = "CycleOffset", type = AnimatorControllerParameterType.Float, defaultFloat = 0f });
        controller.AddParameter(new AnimatorControllerParameter { name = "MirrorGait", type = AnimatorControllerParameterType.Bool, defaultBool = false });
        controller.AddParameter(new AnimatorControllerParameter { name = "IsChasing", type = AnimatorControllerParameterType.Bool, defaultBool = false });
        controller.AddParameter(new AnimatorControllerParameter { name = "Attack", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "Hit", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "IsDead", type = AnimatorControllerParameterType.Bool, defaultBool = false });
    }

    private static void ConfigureZombieLocomotionState(AnimatorState state)
    {
        state.iKOnFeet = true;
        state.speedParameterActive = true;
        state.speedParameter = "MoveAnimSpeed";
        state.cycleOffsetParameterActive = true;
        state.cycleOffsetParameter = "CycleOffset";
        state.mirrorParameterActive = true;
        state.mirrorParameter = "MirrorGait";
    }

    private static void AddZombieUpperBodyHitLayer(AnimatorController controller, AvatarMask upperBodyMask, AnimationClip hitReactClip)
    {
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
        stUpperHit.motion = hitReactClip;
        stUpperHit.iKOnFeet = true;
        stUpperHit.mirrorParameterActive = true;
        stUpperHit.mirrorParameter = "MirrorGait";

        AddAnyTransitionAllowSelf(upperSm, stUpperHit, 0.06f, ("Hit", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddExitTransition(stUpperHit, stUpperEmpty, 0.14f);
        AddTransition(stUpperHit, stUpperEmpty, 0.05f, ("IsDead", AnimatorConditionMode.If, 0f));
    }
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

    private static AnimatorController CreateOrUpdateRaiderAnimatorController(
        string fbxPath,
        string controllerPath,
        bool isFirearm,
        Dictionary<string, AnimationClip> v3Clips = null,
        HashSet<string> nativeV3Clips = null)
    {
        Dictionary<string, AnimationClip> clips = v3Clips ?? ConfigureAndLoadAllMixamoClips();
        AvatarMask upperBodyMask = CreateOrUpdateUpperBodyMask("Mask_Raider_UpperBody.mask");
        AnimatorController controller = LoadOrResetAnimatorController(controllerPath);
        controller.AddParameter(new AnimatorControllerParameter { name = "Speed", type = AnimatorControllerParameterType.Float, defaultFloat = 0f });
        controller.AddParameter(new AnimatorControllerParameter { name = "MoveAnimSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        controller.AddParameter(new AnimatorControllerParameter { name = "IsAiming", type = AnimatorControllerParameterType.Bool, defaultBool = false });
        controller.AddParameter(new AnimatorControllerParameter { name = "Fire", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "AttackMelee", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "Hit", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "IsDead", type = AnimatorControllerParameterType.Bool, defaultBool = false });
        if (isFirearm)
        {
            controller.AddParameter(new AnimatorControllerParameter { name = "IsReloading", type = AnimatorControllerParameterType.Bool, defaultBool = false });
            controller.AddParameter(new AnimatorControllerParameter { name = "Reload", type = AnimatorControllerParameterType.Trigger });
            controller.AddParameter(new AnimatorControllerParameter { name = "ReloadSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        }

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

            AnimationClip reloadClip = ResolveMixamoV3Clip(clips, nativeV3Clips, "Raider_Reload", "Idle_Combat");
            AddRaiderReloadState(upperSm, stUpperEmpty, stAimFire, reloadClip);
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

    private static AnimatorController CreateOrUpdateRaiderRifleAnimatorController(
        Dictionary<string, AnimationClip> v3Clips,
        HashSet<string> nativeV3Clips)
    {
        AvatarMask upperBodyMask = CreateOrUpdateUpperBodyMask("Mask_Raider_UpperBody.mask");
        AnimatorController controller = LoadOrResetAnimatorController(RaiderRifleControllerPath);
        controller.AddParameter(new AnimatorControllerParameter { name = "Speed", type = AnimatorControllerParameterType.Float, defaultFloat = 0f });
        controller.AddParameter(new AnimatorControllerParameter { name = "MoveAnimSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        controller.AddParameter(new AnimatorControllerParameter { name = "IsAiming", type = AnimatorControllerParameterType.Bool, defaultBool = false });
        controller.AddParameter(new AnimatorControllerParameter { name = "Fire", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "AttackMelee", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "Hit", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "IsDead", type = AnimatorControllerParameterType.Bool, defaultBool = false });
        controller.AddParameter(new AnimatorControllerParameter { name = "IsReloading", type = AnimatorControllerParameterType.Bool, defaultBool = false });
        controller.AddParameter(new AnimatorControllerParameter { name = "Reload", type = AnimatorControllerParameterType.Trigger });
        controller.AddParameter(new AnimatorControllerParameter { name = "ReloadSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });

        AnimatorControllerLayer[] baseLayers = controller.layers;
        baseLayers[0].iKPass = true;
        controller.layers = baseLayers;

        AnimatorStateMachine sm = controller.layers[0].stateMachine;
        AnimatorState stLocomotion = controller.CreateBlendTreeInController("Locomotion", out BlendTree locoTree, 0);
        locoTree.blendType = BlendTreeType.Simple1D;
        locoTree.blendParameter = "Speed";
        locoTree.useAutomaticThresholds = false;
        locoTree.AddChild(ResolveMixamoV3Clip(v3Clips, nativeV3Clips, "Rifle_Idle_Combat", "Rifle_Idle"), 0.0f);
        locoTree.AddChild(ResolveMixamoV3Clip(v3Clips, nativeV3Clips, "Rifle_Walk_Patrol", "Rifle_Walk"), 1.9f);
        locoTree.AddChild(ResolveMixamoV3Clip(v3Clips, nativeV3Clips, "Rifle_Run_Flank", "Rifle_Run"), 4.0f);
        stLocomotion.iKOnFeet = true;
        stLocomotion.speedParameterActive = true;
        stLocomotion.speedParameter = "MoveAnimSpeed";
        sm.defaultState = stLocomotion;

        AnimatorState stDeath = sm.AddState("Death");
        stDeath.motion = RequireMixamoClip(v3Clips, "Death");
        stDeath.speed = 1.75f;

        AddAnyTransition(sm, stDeath, 0.12f, ("IsDead", AnimatorConditionMode.If, 0f));
        AddTransition(stDeath, stLocomotion, 0.15f, ("IsDead", AnimatorConditionMode.IfNot, 0f));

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

        AnimatorState stAimFireRifle = upperSm.AddState("Aim_Fire_Rifle");
        stAimFireRifle.motion = ResolveMixamoV3Clip(v3Clips, nativeV3Clips, "Raider_Rifle_Aim_Fire", "Rifle_Aim_Fire");
        stAimFireRifle.iKOnFeet = true;

        AnimatorState stAttackMelee = upperSm.AddState("Attack_Melee");
        stAttackMelee.motion = RequireMixamoClip(v3Clips, "Attack_Melee");
        stAttackMelee.iKOnFeet = true;

        AnimatorState stHitReact = upperSm.AddState("Hit_React");
        stHitReact.motion = RequireMixamoClip(v3Clips, "Hit_React");
        stHitReact.iKOnFeet = true;

        AddTransition(stUpperEmpty, stAimFireRifle, 0.10f,
            ("IsAiming", AnimatorConditionMode.If, 0f),
            ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddTransition(stAimFireRifle, stUpperEmpty, 0.12f, ("IsAiming", AnimatorConditionMode.IfNot, 0f));

        AnimationClip reloadClip = ResolveMixamoV3Clip(v3Clips, nativeV3Clips, "Raider_Reload", "Rifle_Idle");
        AddRaiderReloadState(upperSm, stUpperEmpty, stAimFireRifle, reloadClip);

        AddAnyTransitionAllowSelf(upperSm, stAimFireRifle, 0.05f, ("Fire", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddAnyTransitionAllowSelf(upperSm, stAttackMelee, 0.05f, ("AttackMelee", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddAnyTransitionAllowSelf(upperSm, stHitReact, 0.04f, ("Hit", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));

        AddExitTransition(stAimFireRifle, stUpperEmpty, 0.10f);
        AddExitTransition(stAttackMelee, stUpperEmpty, 0.12f);
        AddExitTransition(stHitReact, stUpperEmpty, 0.10f);

        AddTransition(stAimFireRifle, stUpperEmpty, 0.05f, ("IsDead", AnimatorConditionMode.If, 0f));
        AddTransition(stAttackMelee, stUpperEmpty, 0.05f, ("IsDead", AnimatorConditionMode.If, 0f));
        AddTransition(stHitReact, stUpperEmpty, 0.05f, ("IsDead", AnimatorConditionMode.If, 0f));

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return controller;
    }

    private static void AddRaiderReloadState(
        AnimatorStateMachine upperSm,
        AnimatorState stUpperEmpty,
        AnimatorState stAimFire,
        AnimationClip reloadClip)
    {
        AnimatorState stReload = upperSm.AddState("Reload");
        stReload.motion = reloadClip;
        stReload.iKOnFeet = true;
        stReload.speedParameterActive = true;
        stReload.speedParameter = "ReloadSpeed";

        AddTransition(stUpperEmpty, stReload, 0.08f, ("IsReloading", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddTransition(stAimFire, stReload, 0.08f, ("IsReloading", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddAnyTransitionAllowSelf(upperSm, stReload, 0.06f, ("Reload", AnimatorConditionMode.If, 0f), ("IsDead", AnimatorConditionMode.IfNot, 0f));

        AddTransition(stReload, stAimFire, 0.10f,
            ("IsReloading", AnimatorConditionMode.IfNot, 0f),
            ("IsAiming", AnimatorConditionMode.If, 0f),
            ("IsDead", AnimatorConditionMode.IfNot, 0f));
        AddTransition(stReload, stUpperEmpty, 0.14f, ("IsReloading", AnimatorConditionMode.IfNot, 0f));
        AddTransition(stReload, stUpperEmpty, 0.05f, ("IsDead", AnimatorConditionMode.If, 0f));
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

    private static void AddExitTransitionWithCondition(
        AnimatorState from,
        AnimatorState to,
        float duration,
        float exitTime,
        params (string param, AnimatorConditionMode mode, float threshold)[] conditions)
    {
        AnimatorStateTransition tr = from.AddTransition(to);
        tr.hasExitTime = true;
        tr.exitTime = exitTime;
        tr.duration = duration;
        for (int i = 0; i < conditions.Length; i++)
        {
            tr.AddCondition(conditions[i].mode, conditions[i].threshold, conditions[i].param);
        }
    }

    private static void RebuildZombiePrefab(
        string prefabPath,
        string rootName,
        EnemyArchetype archetype,
        int variantIndex,
        string fbxPath,
        AnimatorController controller,
        Dictionary<string, Material> charMats,
        float radius,
        float height,
        float speed,
        float accel,
        float eyeHeight,
        float angularSpeed,
        int defaultEnemyId,
        bool hasDedicatedCrawlAnimation = false)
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
            ZombieVisualProfile hitboxProfile = ZombieVisualVariantPlanner.BuildProfile(
                archetype,
                0,
                ZombieSpawnContext.OutdoorStreet,
                overrideVariantIndex: variantIndex);
            float torsoScale = archetype == EnemyArchetype.Runner ? 0.72f : 0.777f;
            bool useCrawlHeightClamp = archetype == EnemyArchetype.Crawler && hasDedicatedCrawlAnimation;
            float torsoHeight = useCrawlHeightClamp
                ? Mathf.Clamp(hitboxProfile.ColliderHeightMeters * torsoScale, 0.35f, 0.85f)
                : Mathf.Clamp(hitboxProfile.ColliderHeightMeters * torsoScale, 0.75f, 1.60f);
            radius = hitboxProfile.ColliderRadiusMeters;
            Transform headBone = anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            if (headBone != null)
            {
                float headAboveFeet = headBone.position.y - root.transform.position.y;
                if (useCrawlHeightClamp && headAboveFeet > 0.35f)
                {
                    torsoHeight = Mathf.Min(torsoHeight, Mathf.Clamp(headAboveFeet - 0.08f, 0.35f, 0.85f));
                }
                else if (headAboveFeet > 0.65f)
                {
                    torsoHeight = Mathf.Min(torsoHeight, Mathf.Max(0.75f, headAboveFeet - 0.10f));
                }
            }
            col.radius = radius;
            col.height = torsoHeight;
            col.center = new Vector3(0f, torsoHeight * 0.5f, 0f);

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

            FacialExpressionRole facialRole = archetype == EnemyArchetype.Howler
                ? FacialExpressionRole.Howler
                : (archetype == EnemyArchetype.Bruiser ? FacialExpressionRole.Bruiser : FacialExpressionRole.Zombie);
            EnsureFacialExpressionController(root, facialRole, visualRoot.transform, anim, defaultEnemyId);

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
        AnimatorController meleeAc,
        AnimatorController raiderRifleAc)
    {
        RebuildRaiderRolePrefab(RaiderScoutPrefabPath, "Raider_Scout", RaiderRole.Scout, RaiderScoutFbxPath, firearmAc, meleeAc: firearmAc, charMats, navRadius: 0.42f, navHeight: 1.84f, eyeHeight: 1.52f, defaultRaiderId: 2101);
        RebuildRaiderRolePrefab(RaiderBreacherPrefabPath, "Raider_Breacher", RaiderRole.Breacher, RaiderBreacherFbxPath, raiderRifleAc, meleeAc: meleeAc, charMats, navRadius: 0.42f, navHeight: 1.84f, eyeHeight: 1.54f, defaultRaiderId: 2102);
        RebuildRaiderRolePrefab(RaiderMarksmanPrefabPath, "Raider_Marksman", RaiderRole.Marksman, RaiderMarksmanFbxPath, raiderRifleAc, meleeAc: raiderRifleAc, charMats, navRadius: 0.42f, navHeight: 1.84f, eyeHeight: 1.56f, defaultRaiderId: 2103);
        RebuildRaiderRolePrefab(RaiderLeaderPrefabPath, "Raider_Leader", RaiderRole.Leader, RaiderLeaderFbxPath, raiderRifleAc, meleeAc: raiderRifleAc, charMats, navRadius: 0.46f, navHeight: 1.92f, eyeHeight: 1.62f, defaultRaiderId: 2104);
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
            var ikRelay = anim.gameObject.GetComponent<RaiderAnimatorIkRelay>() ?? anim.gameObject.AddComponent<RaiderAnimatorIkRelay>();
            ikRelay.Bind(ctrl);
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

            EnsureFacialExpressionController(root, FacialExpressionRole.Raider, visual.transform, anim, defaultRaiderId);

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
            var fIkRelay = firearmAnim.gameObject.GetComponent<RaiderAnimatorIkRelay>() ?? firearmAnim.gameObject.AddComponent<RaiderAnimatorIkRelay>();
            fIkRelay.Bind(ctrl);
            var mIkRelay = meleeAnim.gameObject.GetComponent<RaiderAnimatorIkRelay>() ?? meleeAnim.gameObject.AddComponent<RaiderAnimatorIkRelay>();
            mIkRelay.Bind(ctrl);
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

            EnsureFacialExpressionController(root, FacialExpressionRole.Raider, visual.transform, firearmAnim, 2001);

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

    private static void WireZombieVariantPrefabsOnSerializedObject(
        SerializedObject so,
        GameObject walkerPrefab,
        GameObject walkerMaleAPrefab,
        GameObject walkerFemaleAPrefab,
        GameObject walkerMaleBPrefab,
        GameObject runnerPrefab,
        GameObject runnerMalePrefab,
        GameObject runnerFemalePrefab,
        GameObject howlerPrefab,
        GameObject riotPrefab,
        GameObject crawlerPrefab,
        GameObject bruiserPrefab)
    {
        so.FindProperty("_walkerPrefab").objectReferenceValue = walkerPrefab;
        SetObjectRefIfPresent(so, "_walkerMaleAPrefab", walkerMaleAPrefab);
        SetObjectRefIfPresent(so, "_walkerFemaleAPrefab", walkerFemaleAPrefab);
        SetObjectRefIfPresent(so, "_walkerMaleBPrefab", walkerMaleBPrefab);
        so.FindProperty("_runnerPrefab").objectReferenceValue = runnerPrefab;
        SetObjectRefIfPresent(so, "_runnerMalePrefab", runnerMalePrefab);
        SetObjectRefIfPresent(so, "_runnerFemalePrefab", runnerFemalePrefab);
        so.FindProperty("_howlerPrefab").objectReferenceValue = howlerPrefab;
        so.FindProperty("_riotPrefab").objectReferenceValue = riotPrefab;
        so.FindProperty("_crawlerPrefab").objectReferenceValue = crawlerPrefab;
        so.FindProperty("_bruiserPrefab").objectReferenceValue = bruiserPrefab;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetObjectRefIfPresent(SerializedObject so, string propName, UnityEngine.Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null)
        {
            prop.objectReferenceValue = value;
        }
    }

    private static int SyncSceneZombiesAndPointers(string scenePath)
    {
        if (!File.Exists(scenePath))
        {
            return 0;
        }

        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        GameObject walkerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WalkerPrefabPath);
        GameObject walkerMaleAPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WalkerMaleAPrefabPath);
        GameObject walkerFemaleAPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WalkerFemaleAPrefabPath);
        GameObject walkerMaleBPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WalkerMaleBPrefabPath);
        GameObject runnerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RunnerPrefabPath);
        GameObject runnerMalePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RunnerMalePrefabPath);
        GameObject runnerFemalePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RunnerFemalePrefabPath);
        GameObject howlerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HowlerPrefabPath);
        GameObject riotPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RiotPrefabPath);
        GameObject crawlerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CrawlerPrefabPath);
        GameObject bruiserPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BruiserPrefabPath);

        int updated = 0;

        // 1. Replace static scene ZombieEnemyController instances preserving EnemyId, Archetype, transform, parent, name & active state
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

            int variantIdx = ZombieVisualVariantPlanner.SelectVariantIndex(arch, enemyId);
            GameObject targetPrefab = arch switch
            {
                EnemyArchetype.Runner => variantIdx == 1 ? runnerFemalePrefab : runnerMalePrefab,
                EnemyArchetype.Howler => howlerPrefab,
                EnemyArchetype.Riot => riotPrefab,
                EnemyArchetype.Crawler => crawlerPrefab,
                EnemyArchetype.Bruiser => bruiserPrefab,
                _ => variantIdx switch
                {
                    1 => walkerFemaleAPrefab,
                    2 => walkerMaleBPrefab,
                    _ => walkerMaleAPrefab
                }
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

        // 2. Wire all 11 zombie prefab pointers onto BuildingEnemySpawnZone & LargeMapWorldRuntime
        foreach (BuildingEnemySpawnZone zone in UnityEngine.Object.FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Include))
        {
            var so = new SerializedObject(zone);
            WireZombieVariantPrefabsOnSerializedObject(
                so,
                walkerPrefab,
                walkerMaleAPrefab,
                walkerFemaleAPrefab,
                walkerMaleBPrefab,
                runnerPrefab,
                runnerMalePrefab,
                runnerFemalePrefab,
                howlerPrefab,
                riotPrefab,
                crawlerPrefab,
                bruiserPrefab);
            EditorUtility.SetDirty(zone);
        }

        foreach (LargeMapWorldRuntime rt in UnityEngine.Object.FindObjectsByType<LargeMapWorldRuntime>(FindObjectsInactive.Include))
        {
            var so = new SerializedObject(rt);
            WireZombieVariantPrefabsOnSerializedObject(
                so,
                walkerPrefab,
                walkerMaleAPrefab,
                walkerFemaleAPrefab,
                walkerMaleBPrefab,
                runnerPrefab,
                runnerMalePrefab,
                runnerFemalePrefab,
                howlerPrefab,
                riotPrefab,
                crawlerPrefab,
                bruiserPrefab);
            EditorUtility.SetDirty(rt);
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        return updated;
    }

    private static int SyncSceneRaidersAndSurvivorTemplate(string scenePath)
    {
        if (!File.Exists(scenePath))
        {
            return 0;
        }

        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        GameObject raiderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RaiderPrefabPath);
        int updated = 0;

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

        // Wire Remote Co-op 3D Survivor Avatar template onto RaidAuthorityNetworkState in every Raid scene
        bool netStateModified = false;
        GameObject survivorFbx = AssetDatabase.LoadAssetAtPath<GameObject>(SurvivorFbxPath);
        RuntimeAnimatorController survivorCoopAc = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(SurvivorCoopControllerPath)
            ?? AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(SurvivorControllerPath);
        foreach (RaidAuthorityNetworkState netState in UnityEngine.Object.FindObjectsByType<RaidAuthorityNetworkState>(FindObjectsInactive.Include))
        {
            var so = new SerializedObject(netState);
            SerializedProperty avatarProp = so.FindProperty("_remoteSurvivorAvatarTemplate");
            SerializedProperty acProp = so.FindProperty("_remoteSurvivorAnimatorController");
            bool changed = false;
            if (avatarProp != null && avatarProp.objectReferenceValue != survivorFbx)
            {
                avatarProp.objectReferenceValue = survivorFbx;
                changed = true;
            }
            if (acProp != null && acProp.objectReferenceValue != survivorCoopAc)
            {
                acProp.objectReferenceValue = survivorCoopAc;
                changed = true;
            }
            if (changed)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(netState);
                netStateModified = true;
            }
        }

        if (updated > 0 || netStateModified)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
        }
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

        // Remap every active Mat_Char_* slot directly onto our dedicated URP PBR character materials!
        RemoveStaleLegacyRemapsFromImporter(importer);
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

    private sealed class MixamoV3ClipSpec
    {
        public string RelativeFbxPath;
        public string TargetClipName;
        public bool Loop;
        public string FallbackClipName;
        public float RotationOffsetY = 0f;
    }

    private static MixamoV3ClipSpec[] GetAllMixamoV3ClipSpecs()
    {
        return new[]
        {
            // Zombies v3 (7 clips)
            new MixamoV3ClipSpec { RelativeFbxPath = "Zombies/MX_Zombie_Crawler_Idle.fbx", TargetClipName = "Crawler_Idle", Loop = true, FallbackClipName = "Idle_Twitch" },
            new MixamoV3ClipSpec { RelativeFbxPath = "Zombies/MX_Zombie_Crawler_Crawl.fbx", TargetClipName = "Crawler_Crawl", Loop = true, FallbackClipName = "Walk_Stalk" },
            new MixamoV3ClipSpec { RelativeFbxPath = "Zombies/MX_Zombie_Crawler_Attack.fbx", TargetClipName = "Crawler_Attack", Loop = false, FallbackClipName = "Attack_Bite" },
            new MixamoV3ClipSpec { RelativeFbxPath = "Zombies/MX_Zombie_Howler_Scream.fbx", TargetClipName = "Howler_Scream", Loop = false, FallbackClipName = "Attack_Slash" },
            new MixamoV3ClipSpec { RelativeFbxPath = "Zombies/MX_Zombie_Bruiser_Walk.fbx", TargetClipName = "Bruiser_Walk", Loop = true, FallbackClipName = "Walk_Shamble" },
            new MixamoV3ClipSpec { RelativeFbxPath = "Zombies/MX_Zombie_Bruiser_Charge.fbx", TargetClipName = "Bruiser_Charge", Loop = true, FallbackClipName = "Chase" },
            new MixamoV3ClipSpec { RelativeFbxPath = "Zombies/MX_Zombie_Bruiser_Attack.fbx", TargetClipName = "Bruiser_Smash", Loop = false, FallbackClipName = "Attack_Bite" },

            // Raiders v3 (5 clips — separate Raider_Rifle_Aim_Fire key preserves AC_Survivor_Coop's Rifle_Aim_Fire!)
            new MixamoV3ClipSpec { RelativeFbxPath = "Raiders/MX_Raider_Rifle_Idle.fbx", TargetClipName = "Rifle_Idle_Combat", Loop = true, FallbackClipName = "Rifle_Idle" },
            new MixamoV3ClipSpec { RelativeFbxPath = "Raiders/MX_Raider_Rifle_Walk.fbx", TargetClipName = "Rifle_Walk_Patrol", Loop = true, FallbackClipName = "Rifle_Walk" },
            new MixamoV3ClipSpec { RelativeFbxPath = "Raiders/MX_Raider_Rifle_Run.fbx", TargetClipName = "Rifle_Run_Flank", Loop = true, FallbackClipName = "Rifle_Run" },
            new MixamoV3ClipSpec { RelativeFbxPath = "Raiders/MX_Raider_Rifle_Shoot.fbx", TargetClipName = "Raider_Rifle_Aim_Fire", Loop = false, FallbackClipName = "Rifle_Aim_Fire" },
            new MixamoV3ClipSpec { RelativeFbxPath = "Raiders/MX_Raider_Reload.fbx", TargetClipName = "Raider_Reload", Loop = false, FallbackClipName = "Idle_Combat" },
        };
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
        return ConfigureMixamoImporterAndLoadClip(fullPath, spec.TargetClipName, spec.Loop, spec.RotationOffsetY, mandatory: true);
    }

    private static AnimationClip ConfigureMixamoImporterAndLoadClip(
        string fullPath,
        string targetClipName,
        bool loop,
        float rotationOffsetY,
        bool mandatory)
    {
        var importer = AssetImporter.GetAtPath(fullPath) as ModelImporter;
        if (importer == null && File.Exists(fullPath))
        {
            AssetDatabase.ImportAsset(fullPath, ImportAssetOptions.ForceSynchronousImport);
            importer = AssetImporter.GetAtPath(fullPath) as ModelImporter;
        }

        if (importer == null)
        {
            if (mandatory)
            {
                throw new Exception($"Missing mandatory Mixamo FBX at {fullPath}. Run Mixamo import before building animators.");
            }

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

        bool keepOrigOrient = Mathf.Abs(rotationOffsetY) <= 0.01f;
        float desiredRotOffsetY = keepOrigOrient ? 0f : rotationOffsetY;

        ModelImporterClipAnimation[] defaults = importer.defaultClipAnimations;
        if (defaults == null || defaults.Length == 0)
        {
            throw new Exception($"Mixamo FBX {fullPath} contains no default animation clips.");
        }

        ModelImporterClipAnimation[] existing = importer.clipAnimations;
        bool needsClipReimport = existing == null || existing.Length != defaults.Length
            || !string.Equals(existing[0].name, targetClipName, StringComparison.Ordinal)
            || existing[0].loopTime != loop
            || existing[0].loopPose != loop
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
                if (i == 0) defaults[i].name = targetClipName;
                defaults[i].loopTime = loop;
                defaults[i].loopPose = loop;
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

    private static Dictionary<string, AnimationClip> ConfigureAndLoadOptionalMixamoV3Clips(
        Dictionary<string, AnimationClip> baseClips,
        out HashSet<string> nativeV3ClipNames,
        out List<string> missingRelativePaths)
    {
        MixamoV3ClipSpec[] specs = GetAllMixamoV3ClipSpecs();
        var merged = new Dictionary<string, AnimationClip>(baseClips, StringComparer.OrdinalIgnoreCase);
        nativeV3ClipNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        missingRelativePaths = new List<string>(specs.Length);
        var missingSummary = new List<string>(specs.Length);

        for (int i = 0; i < specs.Length; i++)
        {
            MixamoV3ClipSpec spec = specs[i];
            string fullPath = MixamoAnimRoot + "/" + spec.RelativeFbxPath;
            AnimationClip nativeClip = File.Exists(fullPath)
                ? ConfigureMixamoImporterAndLoadClip(fullPath, spec.TargetClipName, spec.Loop, spec.RotationOffsetY, mandatory: false)
                : null;

            if (nativeClip != null)
            {
                merged[spec.TargetClipName] = nativeClip;
                nativeV3ClipNames.Add(spec.TargetClipName);
            }
            else
            {
                missingRelativePaths.Add(spec.RelativeFbxPath);
                missingSummary.Add($"{spec.TargetClipName}->{spec.FallbackClipName}");
                merged[spec.TargetClipName] = RequireMixamoClip(baseClips, spec.FallbackClipName);
            }
        }

        if (missingRelativePaths.Count > 0)
        {
            Debug.Log($"[ZSE Mixamo v3] Loaded {nativeV3ClipNames.Count}/{specs.Length} native v3 clips; using Mixamo v2 fallbacks for {missingRelativePaths.Count} optional clips: {string.Join(", ", missingSummary)}");
        }
        else
        {
            Debug.Log($"[ZSE Mixamo v3] Loaded {nativeV3ClipNames.Count}/{specs.Length} native v3 clips (0 fallbacks).");
        }

        return merged;
    }

    private static AnimationClip ResolveMixamoV3Clip(
        Dictionary<string, AnimationClip> clips,
        HashSet<string> nativeV3ClipNames,
        string v3ClipName,
        string fallbackClipName)
    {
        if (nativeV3ClipNames != null &&
            nativeV3ClipNames.Contains(v3ClipName) &&
            clips != null &&
            clips.TryGetValue(v3ClipName, out AnimationClip nativeClip) &&
            nativeClip != null)
        {
            return nativeClip;
        }

        return RequireMixamoClip(clips, fallbackClipName);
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
        EnsureFacialExpressionController(survivorInst, FacialExpressionRole.SurvivorViktor, survivorInst.transform, anim, 1);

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

    private static bool EnsureFacialExpressionController(
        GameObject host,
        FacialExpressionRole role,
        Transform visualRoot,
        Animator animator,
        int seed)
    {
        if (host == null) return false;

        CharacterFacialExpressionController facial = host.GetComponent<CharacterFacialExpressionController>();
        bool added = facial == null;
        if (added)
        {
            facial = host.AddComponent<CharacterFacialExpressionController>();
        }

        bool changed = added;
        var so = new SerializedObject(facial);
        SerializedProperty roleProp = so.FindProperty("_role");
        SerializedProperty visualProp = so.FindProperty("_visualRoot");
        SerializedProperty animProp = so.FindProperty("_animator");
        SerializedProperty seedProp = so.FindProperty("_seed");

        if (roleProp != null && roleProp.enumValueIndex != (int)role)
        {
            roleProp.enumValueIndex = (int)role;
            changed = true;
        }
        if (visualProp != null && visualProp.objectReferenceValue != visualRoot)
        {
            visualProp.objectReferenceValue = visualRoot;
            changed = true;
        }
        if (animProp != null && animProp.objectReferenceValue != animator)
        {
            animProp.objectReferenceValue = animator;
            changed = true;
        }
        if (seedProp != null && seedProp.intValue != seed)
        {
            seedProp.intValue = seed;
            changed = true;
        }

        if (changed)
        {
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        facial.Configure(role, visualRoot, animator, seed);
        if (changed)
        {
            EditorUtility.SetDirty(facial);
        }

        return changed;
    }

    private static bool EnsureHubSurvivorFacialController()
    {
        UnityEngine.SceneManagement.Scene active = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        bool alreadyCleanHub = active.IsValid() && active.isLoaded && !active.isDirty &&
                               UnityEngine.SceneManagement.SceneManager.sceneCount == 1 &&
                               string.Equals(active.path, HubBunkerScenePath, StringComparison.OrdinalIgnoreCase);

        UnityEngine.SceneManagement.Scene hubScene = alreadyCleanHub
            ? active
            : EditorSceneManager.OpenScene(HubBunkerScenePath, OpenSceneMode.Single);

        GameObject hero = FindObjectInSceneByName(hubScene, "HubSurvivorHero");
        if (hero == null)
        {
            throw new Exception($"EnsureHubSurvivorFacialController: Missing 'HubSurvivorHero' in {HubBunkerScenePath}.");
        }

        Animator anim = hero.GetComponent<Animator>() ?? hero.GetComponentInChildren<Animator>(true);
        bool changed = EnsureFacialExpressionController(hero, FacialExpressionRole.SurvivorViktor, hero.transform, anim, 1);
        if (changed)
        {
            EditorSceneManager.MarkSceneDirty(hubScene);
            EditorSceneManager.SaveOpenScenes();
        }

        return changed;
    }

    public static string CaptureMixamoV3MotionVerifyShots()
    {
        const string outDir = "Docs/Art/Characters/V3/MotionVerify";
        Directory.CreateDirectory(outDir);

        var writtenFiles = new List<string>(8);
        var tempMaterials = new List<Material>(4);
        var diagnostics = new List<string>(6);
        RenderTexture prevActiveRt = RenderTexture.active;

        UnityEngine.SceneManagement.Scene prevScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        bool prevSceneWasCleanHub = prevScene.IsValid() && prevScene.isLoaded && !prevScene.isDirty &&
                                    UnityEngine.SceneManagement.SceneManager.sceneCount == 1 &&
                                    string.Equals(prevScene.path, HubBunkerScenePath, StringComparison.OrdinalIgnoreCase);

        try
        {
            // Shots 1-6 in isolated studio preview scene (zero scene dirtying!).
            UnityEngine.SceneManagement.Scene studioScene = EditorSceneManager.NewPreviewScene();
            try
            {
                SetupCharVerifyStudio(studioScene, tempMaterials);
                GameObject camGo = new GameObject("MotionVerifyCam");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(camGo, studioScene);
                Camera cam = camGo.AddComponent<Camera>();
                ConfigureCharVerifyCamera(cam, studioScene, fov: 36f);

                // 1. motion_crawler_crawl.png
                GameObject crawler = InstantiateMotionPreviewPrefab(CrawlerPrefabPath, studioScene, "Preview_Crawler");
                ZombieVisualVariationPresenter crawlerPresenter = null;
                try
                {
                    Animator anim = crawler.GetComponentInChildren<Animator>(true);
                    Transform vRoot = crawler.transform.Find("VisualRoot") ?? crawler.transform.Find("Visual") ?? crawler.transform;
                    bool hasDedicatedCrawl = anim != null && anim.runtimeAnimatorController != null &&
                        anim.runtimeAnimatorController.animationClips.Any(c => c != null && string.Equals(c.name, "Crawler_Crawl", StringComparison.OrdinalIgnoreCase));
                    if (anim != null && anim.runtimeAnimatorController != null)
                    {
                        SetAnimatorFloatIfPresent(anim, "Speed", 1.6f);
                        SetAnimatorFloatIfPresent(anim, "MoveAnimSpeed", 1.0f);
                        SetAnimatorBoolIfPresent(anim, "IsChasing", true);
                        SampleAnimatorLayerState(anim, 0, "Locomotion", 0.25f);
                    }

                    ForceRefreshSkinnedMeshes(crawler);
                    if (!hasDedicatedCrawl && vRoot != null)
                    {
                        crawlerPresenter = new ZombieVisualVariationPresenter();
                        ZombieVisualProfile cProfile = ZombieVisualVariantPlanner.BuildProfile(EnemyArchetype.Crawler, 12, ZombieSpawnContext.OutdoorStreet, 0);
                        Vector3 basePos = vRoot.localPosition;
                        crawlerPresenter.ApplyProfile(cProfile, vRoot, vRoot.localScale, basePos, anim, vRoot.GetComponentsInChildren<Renderer>(true));
                        crawlerPresenter.ApplySpecialPostureVisual(EnemySpecialPhase.CrawlerAmbushCrouch, 0f, basePos, vRoot, hasDedicatedCrawlAnimation: false);
                        crawlerPresenter.ApplyPostureBoneOverlay(EnemySpecialPhase.CrawlerAmbushCrouch, 0f, vRoot, hasDedicatedScreamAnimation: false, hasDedicatedCrawlAnimation: false);
                    }

                    CapsuleCollider col = crawler.GetComponent<CapsuleCollider>();
                    Transform headHitboxT = FindDescendantByName(crawler.transform, "HeadHitbox");
                    Collider headCol = headHitboxT != null ? headHitboxT.GetComponent<Collider>() : null;
                    Transform headBone = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
                    string colInfo = col != null
                        ? $"Capsule(r={col.radius:F3}, h={col.height:F3}, centerY={col.center.y:F3}, maxY={col.bounds.max.y:F3})"
                        : "Capsule=null";
                    string headInfo = headCol != null
                        ? $"HeadHitbox(centerY={headCol.bounds.center.y:F3}, minY={headCol.bounds.min.y:F3}, maxY={headCol.bounds.max.y:F3})"
                        : "HeadHitbox=missing";
                    float headBoneY = headBone != null ? headBone.position.y : -1f;
                    diagnostics.Add($"Crawler[{colInfo}, {headInfo}, headBoneY={headBoneY:F3}, fallbackCrouch={!hasDedicatedCrawl}]");

                    Vector3 cFocus = crawler.transform.position + Vector3.up * (hasDedicatedCrawl ? 0.72f : 0.56f);
                    cam.fieldOfView = 38f;
                    cam.transform.position = cFocus + new Vector3(2.35f, 0.52f, 2.25f);
                    cam.transform.LookAt(cFocus, Vector3.up);
                    string shotCrawler = Path.Combine(outDir, "motion_crawler_crawl.png");
                    RenderVerifyCameraToPng(cam, 1280, 960, shotCrawler);
                    writtenFiles.Add(shotCrawler);
                }
                finally
                {
                    crawlerPresenter?.Dispose();
                    UnityEngine.Object.DestroyImmediate(crawler);
                }

                // 2. motion_howler_scream.png (tight face closeup so teeth/tongue are visible)
                GameObject howler = InstantiateMotionPreviewPrefab(HowlerPrefabPath, studioScene, "Preview_Howler");
                try
                {
                    Animator anim = howler.GetComponentInChildren<Animator>(true);
                    if (anim != null && anim.runtimeAnimatorController != null)
                    {
                        SetAnimatorBoolIfPresent(anim, "IsScreaming", true);
                        SampleAnimatorLayerState(anim, 0, "Scream", 0.35f);
                    }

                    ApplyMotionVerifyExpression(howler, FacialExpressionRole.Howler, 0f, 1f, 1f, 10, diagnostics, "Howler");
                    ForceRefreshSkinnedMeshes(howler);

                    Vector3 hHead = GetHeadWorldFocus(howler, 1.50f);
                    Vector3 hFwd = howler.transform.forward;
                    hFwd.y = 0f;
                    hFwd = hFwd.sqrMagnitude > 1e-4f ? hFwd.normalized : Vector3.forward;
                    cam.fieldOfView = 26f;
                    cam.transform.position = hHead + (hFwd * 0.62f) + (howler.transform.right * 0.14f) - (Vector3.up * 0.04f);
                    cam.transform.LookAt(hHead - (Vector3.up * 0.06f), Vector3.up);
                    string shotHowler = Path.Combine(outDir, "motion_howler_scream.png");
                    RenderVerifyCameraToPng(cam, 1280, 960, shotHowler);
                    writtenFiles.Add(shotHowler);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(howler);
                }

                // 3 & 4. motion_bruiser_charge.png + motion_bruiser_smash.png
                GameObject bruiser = InstantiateMotionPreviewPrefab(BruiserPrefabPath, studioScene, "Preview_Bruiser");
                try
                {
                    Animator anim = bruiser.GetComponentInChildren<Animator>(true);
                    if (anim != null && anim.runtimeAnimatorController != null)
                    {
                        SetAnimatorBoolIfPresent(anim, "IsCharging", true);
                        SetAnimatorFloatIfPresent(anim, "Speed", 3.8f);
                        SampleAnimatorLayerState(anim, 0, "Bruiser_Charge", 0.30f);
                    }

                    ApplyMotionVerifyExpression(bruiser, FacialExpressionRole.Bruiser, 0f, 0.75f, 1f, 13, diagnostics, "Bruiser");
                    ForceRefreshSkinnedMeshes(bruiser);

                    Vector3 bFocus = bruiser.transform.position + Vector3.up * 1.10f;
                    cam.fieldOfView = 38f;
                    cam.transform.position = bFocus + new Vector3(1.55f, 0.35f, 3.05f);
                    cam.transform.LookAt(bFocus, Vector3.up);
                    string shotCharge = Path.Combine(outDir, "motion_bruiser_charge.png");
                    RenderVerifyCameraToPng(cam, 1280, 960, shotCharge);
                    writtenFiles.Add(shotCharge);

                    if (anim != null && anim.runtimeAnimatorController != null)
                    {
                        SetAnimatorBoolIfPresent(anim, "IsCharging", false);
                        SampleAnimatorLayerState(anim, 0, "Bruiser_Smash", 0.38f);
                    }

                    ApplyMotionVerifyExpression(bruiser, FacialExpressionRole.Bruiser, 0f, 0.75f, 1f, 13, diagnostics, null);
                    ForceRefreshSkinnedMeshes(bruiser);

                    cam.fieldOfView = 38f;
                    cam.transform.position = bFocus + new Vector3(-1.45f, 0.32f, 3.15f);
                    cam.transform.LookAt(bFocus, Vector3.up);
                    string shotSmash = Path.Combine(outDir, "motion_bruiser_smash.png");
                    RenderVerifyCameraToPng(cam, 1280, 960, shotSmash);
                    writtenFiles.Add(shotSmash);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(bruiser);
                }

                // 5. motion_raider_marksman_rifle.png
                GameObject marksman = InstantiateMotionPreviewPrefab(RaiderMarksmanPrefabPath, studioScene, "Preview_Marksman");
                try
                {
                    AttachPreviewRoleWeapon(marksman, "Weapons/World/WP_DmrSks_World", "Weapons/World/WP_Carbine556_World");
                    Animator anim = marksman.GetComponentInChildren<Animator>(true);
                    if (anim != null && anim.runtimeAnimatorController != null)
                    {
                        SetAnimatorFloatIfPresent(anim, "Speed", 0f);
                        SetAnimatorBoolIfPresent(anim, "IsAiming", true);
                        SampleAnimatorLayerState(anim, 0, "Locomotion", 0.20f);
                        SampleAnimatorLayerState(anim, 1, "Aim_Fire_Rifle", 0.35f);
                    }

                    ApplyMotionVerifyExpression(marksman, FacialExpressionRole.Raider, 0f, 0f, 1f, 2103, diagnostics, "Marksman");
                    ForceRefreshSkinnedMeshes(marksman);

                    Vector3 mFocus = marksman.transform.position + Vector3.up * 1.18f;
                    cam.fieldOfView = 36f;
                    cam.transform.position = mFocus + new Vector3(1.15f, 0.22f, 2.35f);
                    cam.transform.LookAt(mFocus, Vector3.up);
                    string shotMarksman = Path.Combine(outDir, "motion_raider_marksman_rifle.png");
                    RenderVerifyCameraToPng(cam, 1280, 960, shotMarksman);
                    writtenFiles.Add(shotMarksman);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(marksman);
                }

                // 6. motion_raider_leader_reload.png
                GameObject leader = InstantiateMotionPreviewPrefab(RaiderLeaderPrefabPath, studioScene, "Preview_Leader");
                try
                {
                    AttachPreviewRoleWeapon(leader, "Weapons/World/WP_Carbine556_World", null);
                    Animator anim = leader.GetComponentInChildren<Animator>(true);
                    if (anim != null && anim.runtimeAnimatorController != null)
                    {
                        SetAnimatorFloatIfPresent(anim, "Speed", 0f);
                        SetAnimatorFloatIfPresent(anim, "ReloadSpeed", 1.0f);
                        SetAnimatorBoolIfPresent(anim, "IsReloading", true);
                        SampleAnimatorLayerState(anim, 0, "Locomotion", 0.20f);
                        SampleAnimatorLayerState(anim, 1, "Reload", 0.35f);
                    }

                    ApplyMotionVerifyExpression(leader, FacialExpressionRole.Raider, 0f, 0f, 1f, 2104, diagnostics, "Leader");
                    ForceRefreshSkinnedMeshes(leader);

                    Vector3 lFocus = leader.transform.position + Vector3.up * 1.22f;
                    cam.fieldOfView = 36f;
                    cam.transform.position = lFocus + new Vector3(-1.10f, 0.24f, 2.35f);
                    cam.transform.LookAt(lFocus, Vector3.up);
                    string shotLeader = Path.Combine(outDir, "motion_raider_leader_reload.png");
                    RenderVerifyCameraToPng(cam, 1280, 960, shotLeader);
                    writtenFiles.Add(shotLeader);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(leader);
                }
            }
            finally
            {
                if (studioScene.IsValid()) EditorSceneManager.ClosePreviewScene(studioScene);
            }

            // Shots 7 & 8: Viktor Hub neutral & blink in clean Hub_Bunker.unity (zero dirtying/saving!)
            UnityEngine.SceneManagement.Scene hubScene = prevSceneWasCleanHub
                ? prevScene
                : EditorSceneManager.OpenScene(HubBunkerScenePath, OpenSceneMode.Single);

            GameObject hero = FindObjectInSceneByName(hubScene, "HubSurvivorHero");
            if (hero == null)
            {
                throw new Exception($"CaptureMixamoV3MotionVerifyShots: Missing 'HubSurvivorHero' in {HubBunkerScenePath}.");
            }

            LODGroup heroLod = hero.GetComponent<LODGroup>() ?? hero.GetComponentInChildren<LODGroup>(true);
            CharacterFacialExpressionController heroFacial = hero.GetComponent<CharacterFacialExpressionController>();
            Camera mainCam = Camera.main ?? FindFirstCameraInScene(hubScene);
            GameObject hubCamGo = new GameObject("TempMotionVerifyHubCam") { hideFlags = HideFlags.HideAndDontSave };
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
                Vector3 heroFwd = hero.transform.forward;
                heroFwd.y = 0f;
                heroFwd = heroFwd.sqrMagnitude > 1e-4f ? heroFwd.normalized : Vector3.back;
                Vector3 faceFocus = headBone != null
                    ? headBone.position + (Vector3.up * 0.03f)
                    : hero.transform.position + (Vector3.up * 1.62f);

                Vector3 closeDir = Quaternion.AngleAxis(16f, Vector3.up) * heroFwd;
                hubCam.fieldOfView = 30f;
                hubCam.transform.position = faceFocus + (closeDir * 0.72f) + (Vector3.up * 0.01f);
                hubCam.transform.LookAt(faceFocus - (Vector3.up * 0.04f), Vector3.up);

                if (heroFacial != null)
                {
                    heroFacial.SetExpressionImmediate(0f, 0f, 0f);
                    if (heroFacial.TryGetCachedBlendShapeCounts(out int rc, out int bc, out int jc, out int brc))
                    {
                        diagnostics.Add($"ViktorFacial(smr={rc}, blink={bc}, jaw={jc}, brow={brc})");
                    }
                }
                else
                {
                    SetBlendShapeWeightAll(hero, "Blink", 0f);
                    diagnostics.Add("ViktorFacial=missing");
                }
                ForceRefreshSkinnedMeshes(hero);
                string shotNeutral = Path.Combine(outDir, "motion_viktor_hub_neutral.png");
                RenderVerifyCameraToPng(hubCam, 1280, 960, shotNeutral);
                writtenFiles.Add(shotNeutral);

                if (heroFacial != null)
                {
                    heroFacial.SetExpressionImmediate(1f, 0f, 0f);
                }
                else
                {
                    SetBlendShapeWeightAll(hero, "Blink", 100f);
                }
                ForceRefreshSkinnedMeshes(hero);
                string shotBlink = Path.Combine(outDir, "motion_viktor_hub_blink.png");
                RenderVerifyCameraToPng(hubCam, 1280, 960, shotBlink);
                writtenFiles.Add(shotBlink);
            }
            finally
            {
                if (heroFacial != null)
                {
                    heroFacial.ResetExpressions();
                }
                else
                {
                    SetBlendShapeWeightAll(hero, "Blink", 0f);
                }
                if (heroLod != null) heroLod.ForceLOD(-1);
                UnityEngine.Object.DestroyImmediate(hubCamGo);
            }

            var sb = new System.Text.StringBuilder(512);
            sb.Append($"CaptureMixamoV3MotionVerifyShots OK: {writtenFiles.Count} PNGs -> {outDir}/ (Hub isDirty={hubScene.isDirty})");
            for (int i = 0; i < writtenFiles.Count; i++)
            {
                long len = File.Exists(writtenFiles[i]) ? new FileInfo(writtenFiles[i]).Length : 0;
                sb.Append($" | {Path.GetFileName(writtenFiles[i])} ({len / 1024} KB)");
            }
            if (diagnostics.Count > 0)
            {
                sb.Append($" || {string.Join(" ; ", diagnostics)}");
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

    private static GameObject InstantiateMotionPreviewPrefab(string prefabPath, UnityEngine.SceneManagement.Scene targetScene, string name)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null)
        {
            throw new Exception($"CaptureMixamoV3MotionVerifyShots: Missing prefab '{prefabPath}'.");
        }

        GameObject inst = UnityEngine.Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
        inst.name = name;
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(inst, targetScene);
        DisableNavAgentForPreview(inst);
        ForceLodZeroOnHierarchy(inst);
        return inst;
    }

    private static string ResolveWeaponIdFromResourcePath(string resourcePath)
    {
        if (string.IsNullOrEmpty(resourcePath)) return "gun_smg_9mm";
        if (resourcePath.IndexOf("Shotgun12g", StringComparison.OrdinalIgnoreCase) >= 0) return "gun_shotgun_12g";
        if (resourcePath.IndexOf("DmrSks", StringComparison.OrdinalIgnoreCase) >= 0) return "gun_dmr_sks";
        if (resourcePath.IndexOf("Carbine556", StringComparison.OrdinalIgnoreCase) >= 0) return "gun_carbine_556";
        if (resourcePath.IndexOf("Machete", StringComparison.OrdinalIgnoreCase) >= 0) return "melee_machete";
        return "gun_smg_9mm";
    }

    private static void AttachPreviewRoleWeapon(GameObject raiderInst, string primaryResourcePath, string fallbackResourcePath)
    {
        Animator anim = raiderInst.GetComponentInChildren<Animator>(true);
        Transform rightHandBone = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.RightHand) : null;
        Transform handAnchor = FindDescendantByName(raiderInst.transform, "Anchor_Hand_R");
        Transform mountParent = handAnchor != null ? handAnchor : rightHandBone;
        if (mountParent == null) return;

        string chosenPath = primaryResourcePath;
        GameObject weaponPrefab = !string.IsNullOrEmpty(primaryResourcePath) ? Resources.Load<GameObject>(primaryResourcePath) : null;
        if (weaponPrefab == null && !string.IsNullOrEmpty(fallbackResourcePath))
        {
            chosenPath = fallbackResourcePath;
            weaponPrefab = Resources.Load<GameObject>(fallbackResourcePath);
        }
        if (weaponPrefab == null) return;

        GameObject wInst = UnityEngine.Object.Instantiate(weaponPrefab, mountParent, false);
        wInst.name = "MotionVerifyWeapon";
        string weaponId = ResolveWeaponIdFromResourcePath(chosenPath);
        bool usePistolPose = anim != null &&
            anim.runtimeAnimatorController != null &&
            anim.runtimeAnimatorController.name.IndexOf("Firearm", StringComparison.OrdinalIgnoreCase) >= 0;
        RaiderEnemyController.ApplyRoleWeaponHandPose(weaponId, wInst.transform, rightHandBone, handAnchor, isFirearm: true, usePistolHandPose: usePistolPose);
        Collider[] wCols = wInst.GetComponentsInChildren<Collider>(true);
        for (int c = 0; c < wCols.Length; c++)
        {
            if (wCols[c] != null) UnityEngine.Object.DestroyImmediate(wCols[c]);
        }
        ZseRenderingLayers.ApplyRendererLayerMask(wInst.transform, ZseRenderingLayers.CharacterMask);
    }

    private static void ApplyMotionVerifyExpression(
        GameObject inst,
        FacialExpressionRole role,
        float blink01,
        float jawOpen01,
        float browAngry01,
        int seed,
        List<string> diagnostics,
        string label)
    {
        CharacterFacialExpressionController facial = inst.GetComponent<CharacterFacialExpressionController>();
        if (facial == null)
        {
            Transform vRoot = inst.transform.Find("VisualRoot") ?? inst.transform.Find("Visual") ?? inst.transform;
            Animator anim = inst.GetComponentInChildren<Animator>(true);
            facial = inst.AddComponent<CharacterFacialExpressionController>();
            facial.Configure(role, vRoot, anim, seed);
        }

        facial.SetExpressionImmediate(blink01, jawOpen01, browAngry01);
        if (!string.IsNullOrEmpty(label) && diagnostics != null)
        {
            if (facial.TryGetCachedBlendShapeCounts(out int rc, out int bc, out int jc, out int brc))
            {
                diagnostics.Add($"{label}Facial(smr={rc}, blink={bc}, jaw={jc}, brow={brc})");
            }
        }
    }

    private static bool AnimatorHasParameter(Animator anim, string paramName)
    {
        if (anim == null || string.IsNullOrEmpty(paramName)) return false;
        AnimatorControllerParameter[] parameters = anim.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (string.Equals(parameters[i].name, paramName, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static void SetAnimatorFloatIfPresent(Animator anim, string paramName, float value)
    {
        if (AnimatorHasParameter(anim, paramName))
        {
            anim.SetFloat(paramName, value);
        }
    }

    private static void SetAnimatorBoolIfPresent(Animator anim, string paramName, bool value)
    {
        if (AnimatorHasParameter(anim, paramName))
        {
            anim.SetBool(paramName, value);
        }
    }

    private static void SampleAnimatorLayerState(Animator anim, int layerIndex, string stateName, float normalizedTime)
    {
        if (anim == null || layerIndex < 0 || layerIndex >= anim.layerCount) return;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        anim.Update(0f);
        int stateHash = Animator.StringToHash(stateName);
        if (anim.HasState(layerIndex, stateHash))
        {
            anim.Play(stateHash, layerIndex, normalizedTime);
        }

        anim.Update(0.05f);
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
        Color sssColor,
        float albedoGain = 1.0f)
    {
        Material mat = LoadOrCreateMaterial(matName, charPbr);
        SetCharacterModeKeyword(mat, "_CHAR_MODE_SKIN");

        Texture2D albedo = LoadCharTex(albedoTexName);
        Texture2D normal = LoadCharTex(normalTexName);
        Texture2D maskMap = LoadCharTex(maskMapTexName);
        Texture2D detail = LoadCharTex(detailNormalTexName);

        if (albedo != null) mat.SetTexture("_BaseMap", albedo);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_AlbedoGain", albedoGain);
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
        Color patchColor,
        float albedoGain = 1.0f)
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
        mat.SetFloat("_AlbedoGain", albedoGain);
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
        float hairRootShadow,
        float albedoGain = 1.0f)
    {
        Material mat = LoadOrCreateMaterial(matName, charPbr);
        SetCharacterModeKeyword(mat, "_CHAR_MODE_HAIR");

        Texture2D albedo = LoadCharTex(albedoTexName);
        if (albedo != null) mat.SetTexture("_BaseMap", albedo);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_AlbedoGain", albedoGain);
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

    public static string CaptureRaidersV3LookDevShots()
    {
        const string outDir = "Temp/RaidersV3Verify";
        Directory.CreateDirectory(outDir);

        var writtenFiles = new List<string>(7);
        var tempObjects = new List<GameObject>(24);
        var tempMaterials = new List<Material>(4);
        var tempMeshes = new List<Mesh>(4);
        RenderTexture prevActiveRt = RenderTexture.active;

        UnityEngine.SceneManagement.Scene prevScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        bool prevSceneWasCleanMap01 = prevScene.IsValid() && prevScene.isLoaded && !prevScene.isDirty &&
                                      UnityEngine.SceneManagement.SceneManager.sceneCount == 1 &&
                                      string.Equals(prevScene.path, Map01ScenePath, StringComparison.OrdinalIgnoreCase);

        UnityEngine.SceneManagement.Scene map01 = prevSceneWasCleanMap01
            ? prevScene
            : EditorSceneManager.OpenScene(Map01ScenePath, OpenSceneMode.Single);

        // Snapshot scene lighting & RenderSettings so we never dirty or save Map01_Lindenstrasse.unity.
        var savedAmbientMode = RenderSettings.ambientMode;
        Color savedAmbientLight = RenderSettings.ambientLight;
        float savedAmbientIntensity = RenderSettings.ambientIntensity;
        bool savedFog = RenderSettings.fog;
        Material savedSkybox = RenderSettings.skybox;
        Light[] sceneLights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude);
        var savedLightEnabled = new bool[sceneLights.Length];
        var savedLightIntensity = new float[sceneLights.Length];
        for (int i = 0; i < sceneLights.Length; i++)
        {
            if (sceneLights[i] == null) continue;
            savedLightEnabled[i] = sceneLights[i].enabled;
            savedLightIntensity[i] = sceneLights[i].intensity;
        }

        RaiderEnemyController[] sceneRaiders = UnityEngine.Object.FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Exclude);
        var savedRaiderActive = new bool[sceneRaiders.Length];
        for (int i = 0; i < sceneRaiders.Length; i++)
        {
            if (sceneRaiders[i] == null) continue;
            savedRaiderActive[i] = sceneRaiders[i].gameObject.activeSelf;
            sceneRaiders[i].gameObject.SetActive(false);
        }

        GameObject camGo = new GameObject("TempRaidersV3VerifyCam") { hideFlags = HideFlags.HideAndDontSave };
        tempObjects.Add(camGo);
        Camera cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.backgroundColor = new Color(0.24f, 0.28f, 0.32f, 1f);
        cam.allowHDR = true;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 120f;
        cam.cullingMask = ~0;
        var urpCam = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        urpCam.renderPostProcessing = true;

        try
        {
            Vector3 anchor = ResolveLookDevGroundOrigin();
            RaiderOutpostRuntime outpost = UnityEngine.Object.FindAnyObjectByType<RaiderOutpostRuntime>();
            if (outpost != null && outpost.HasActiveOutpost)
            {
                anchor = outpost.ActiveOutpostCenter + new Vector3(0f, 0f, 4f);
            }

            RaiderV3RoleSpec[] specs = GetRaiderV3RoleSpecs();
            var lineupInsts = new GameObject[specs.Length];
            var flashlightRigs = new List<GameObject>(specs.Length);

            const float spacing = 1.25f;
            float startX = -0.5f * spacing * (specs.Length - 1);
            Vector3 lineupForward = Vector3.back; // Facing -Z camera

            Material sharedConeMat = Resources.Load<Material>("VFX/Mat_Raider_FlashlightCone");
            Material coneMat = sharedConeMat;
            if (coneMat == null)
            {
                Shader coneShader = Shader.Find("ZSE/FlashlightCone")
                    ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                    ?? Shader.Find("Sprites/Default");
                if (coneShader != null)
                {
                    coneMat = new Material(coneShader) { hideFlags = HideFlags.HideAndDontSave };
                    tempMaterials.Add(coneMat);
                    if (coneMat.HasProperty("_BaseColor"))
                    {
                        coneMat.SetColor("_BaseColor", new Color(1.0f, 0.92f, 0.76f, 1.0f));
                    }
                    if (coneMat.HasProperty("_Surface")) coneMat.SetFloat("_Surface", 1f);
                    if (coneMat.HasProperty("_Blend")) coneMat.SetFloat("_Blend", 2f);
                    if (coneMat.HasProperty("_SrcBlend")) coneMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    if (coneMat.HasProperty("_DstBlend")) coneMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
                    if (coneMat.HasProperty("_ZWrite")) coneMat.SetInt("_ZWrite", 0);
                    if (coneMat.HasProperty("_Cull")) coneMat.SetInt("_Cull", 0);
                    coneMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    coneMat.renderQueue = 3000;
                }
            }

            Mesh coneMesh = null;
            if (coneMat != null)
            {
                coneMesh = RaiderEnemyController.BuildFlashlightConeMesh(length: 6.2f, startRadius: 0.014f, endRadius: 0.85f, segments: 28, rings: 8);
                coneMesh.hideFlags = HideFlags.HideAndDontSave;
                tempMeshes.Add(coneMesh);
            }

            for (int i = 0; i < specs.Length; i++)
            {
                RaiderV3RoleSpec spec = specs[i];
                string prefabPath = $"{PrefabEnemiesRoot}/{spec.PrefabName}.prefab";
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (prefab == null)
                {
                    throw new Exception($"CaptureRaidersV3LookDevShots: Missing prefab '{prefabPath}'.");
                }

                Vector3 slotPos = new Vector3(anchor.x + startX + (i * spacing), anchor.y, anchor.z);
                if (Physics.Raycast(slotPos + Vector3.up * 6f, Vector3.down, out RaycastHit hit, 14f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    slotPos.y = hit.point.y;
                }

                GameObject inst = UnityEngine.Object.Instantiate(prefab, slotPos, Quaternion.LookRotation(lineupForward, Vector3.up));
                inst.name = $"LookDev_{spec.ShortName}";
                inst.hideFlags = HideFlags.HideAndDontSave;
                tempObjects.Add(inst);
                lineupInsts[i] = inst;

                DisableNavAgentForPreview(inst);
                ForceLodZeroOnHierarchy(inst);
                SampleFirstAnimatorFrame(inst, "Idle_Combat", 0.2f);

                // Equip matching role weapon cleanly via shared RaiderEnemyController.ApplyRoleWeaponHandPose on Anchor_Hand_R.
                Animator lookDevAnim = inst.GetComponentInChildren<Animator>(true);
                Transform rightHandBone = lookDevAnim != null && lookDevAnim.isHuman ? lookDevAnim.GetBoneTransform(HumanBodyBones.RightHand) : null;
                Transform handAnchor = FindDescendantByName(inst.transform, "Anchor_Hand_R");
                Transform mountParent = handAnchor != null ? handAnchor : rightHandBone;
                GameObject weaponPrefab = Resources.Load<GameObject>(spec.WeaponResourcePath);
                if (mountParent != null && weaponPrefab != null)
                {
                    GameObject wInst = UnityEngine.Object.Instantiate(weaponPrefab, mountParent, false);
                    wInst.name = $"LookDevWeapon_{spec.Role}";
                    wInst.hideFlags = HideFlags.HideAndDontSave;
                    string weaponId = ResolveWeaponIdFromResourcePath(spec.WeaponResourcePath);
                    RaiderEnemyController.ApplyRoleWeaponHandPose(
                        weaponId,
                        wInst.transform,
                        rightHandBone,
                        handAnchor,
                        isFirearm: true,
                        usePistolHandPose: spec.Role == RaiderRole.Scout);
                    Collider[] wCols = wInst.GetComponentsInChildren<Collider>(true);
                    for (int c = 0; c < wCols.Length; c++)
                    {
                        if (wCols[c] != null) UnityEngine.Object.DestroyImmediate(wCols[c]);
                    }
                    ZseRenderingLayers.ApplyRendererLayerMask(wInst.transform, ZseRenderingLayers.CharacterMask);
                    tempObjects.Add(wInst);
                }

                // Stage inactive flashlight SpotLight + Fresnel cone on Anchor_Flashlight pointing straight forward (+Z).
                Transform flashAnchor = FindDescendantByName(inst.transform, "Anchor_Flashlight");
                if (flashAnchor != null)
                {
                    var rigGo = new GameObject($"LookDevFlashlight_{spec.Role}") { hideFlags = HideFlags.HideAndDontSave };
                    rigGo.transform.SetParent(flashAnchor, false);
                    rigGo.transform.localPosition = Vector3.zero;
                    rigGo.transform.localRotation = Quaternion.identity;
                    rigGo.transform.localScale = Vector3.one;

                    var spotGo = new GameObject("Spot") { hideFlags = HideFlags.HideAndDontSave };
                    spotGo.transform.SetParent(rigGo.transform, false);
                    Light spot = spotGo.AddComponent<Light>();
                    spot.type = LightType.Spot;
                    spot.shadows = LightShadows.None;
                    spot.color = new Color(1.0f, 0.902f, 0.722f, 1f);
                    spot.range = 22.0f;
                    spot.spotAngle = 42.0f;
                    spot.intensity = 22.0f;
                    ZseRenderingLayers.ConfigureLightRenderingLayers(spot, ZseRenderingLayers.FlashlightLightMask);

                    if (coneMat != null && coneMesh != null)
                    {
                        var coneGo = new GameObject("Cone") { hideFlags = HideFlags.HideAndDontSave };
                        coneGo.transform.SetParent(rigGo.transform, false);
                        MeshFilter mf = coneGo.AddComponent<MeshFilter>();
                        mf.sharedMesh = coneMesh;
                        MeshRenderer mr = coneGo.AddComponent<MeshRenderer>();
                        mr.sharedMaterial = coneMat;
                        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        mr.receiveShadows = false;
                        ZseRenderingLayers.ApplyRendererLayerMask(coneGo.transform, ZseRenderingLayers.CharacterMask);
                    }

                    rigGo.SetActive(false);
                    flashlightRigs.Add(rigGo);
                    tempObjects.Add(rigGo);
                }
            }

            // Disable Map01 directional sun so our controlled key/fill lights render consistent front & back reads.
            for (int i = 0; i < sceneLights.Length; i++)
            {
                if (sceneLights[i] != null && sceneLights[i].type == LightType.Directional)
                {
                    sceneLights[i].enabled = false;
                }
            }
            RenderSettings.fog = false;

            GameObject dayKeyGo = new GameObject("TempRaidersV3DayKey") { hideFlags = HideFlags.HideAndDontSave };
            tempObjects.Add(dayKeyGo);
            Light dayKey = dayKeyGo.AddComponent<Light>();
            dayKey.type = LightType.Directional;
            dayKey.color = new Color(1.0f, 0.96f, 0.90f, 1f);
            dayKey.intensity = 2.0f;
            dayKey.shadows = LightShadows.Soft;
            dayKeyGo.transform.rotation = Quaternion.Euler(28f, 24f, 0f);
            ZseRenderingLayers.ConfigureLightRenderingLayers(dayKey, ZseRenderingLayers.WorldLightMask);

            GameObject fillKeyGo = new GameObject("TempRaidersV3Fill") { hideFlags = HideFlags.HideAndDontSave };
            tempObjects.Add(fillKeyGo);
            Light fillKey = fillKeyGo.AddComponent<Light>();
            fillKey.type = LightType.Directional;
            fillKey.color = new Color(0.84f, 0.90f, 0.98f, 1f);
            fillKey.intensity = 0.65f;
            fillKey.shadows = LightShadows.None;
            fillKeyGo.transform.rotation = Quaternion.Euler(18f, -155f, 0f);
            ZseRenderingLayers.ConfigureLightRenderingLayers(fillKey, ZseRenderingLayers.WorldLightMask);

            Vector3 lineupCenter = new Vector3(anchor.x, anchor.y + 0.98f, anchor.z);

            // Shot 1: raiders_v3_day_lineup.png (1920x1080, Front/3/4)
            cam.fieldOfView = 34f;
            cam.transform.position = lineupCenter + new Vector3(1.10f, 0.34f, -6.95f);
            cam.transform.LookAt(lineupCenter, Vector3.up);
            string shotDay = Path.Combine(outDir, "raiders_v3_day_lineup.png");
            RenderVerifyCameraToPng(cam, 1920, 1080, shotDay);
            writtenFiles.Add(shotDay);

            // Shot 4: raiders_v3_scout_closeup.png (1280x960, cap, half-mask, ponytail, chest rig, armband, shoulder lamp)
            GameObject scoutInst = lineupInsts[0];
            Vector3 scoutFocus = scoutInst.transform.position + Vector3.up * 1.32f;
            cam.fieldOfView = 34f;
            cam.transform.position = scoutFocus + (scoutInst.transform.forward * 1.48f) - (scoutInst.transform.right * 0.62f) + (Vector3.up * 0.08f);
            cam.transform.LookAt(scoutFocus, Vector3.up);
            string shotScout = Path.Combine(outDir, "raiders_v3_scout_closeup.png");
            RenderVerifyCameraToPng(cam, 1280, 960, shotScout);
            writtenFiles.Add(shotScout);

            // Shot 5: raiders_v3_breacher_closeup.png (1280x960, hood, FM12 gasmask smoked lenses, 12G shells, gloves/sleeve seam)
            GameObject breacherInst = lineupInsts[1];
            Vector3 breacherFocus = breacherInst.transform.position + Vector3.up * 1.34f;
            cam.fieldOfView = 35f;
            cam.transform.position = breacherFocus + (breacherInst.transform.forward * 1.60f) + (breacherInst.transform.right * 0.56f) + (Vector3.up * 0.08f);
            cam.transform.LookAt(breacherFocus, Vector3.up);
            string shotBreacher = Path.Combine(outDir, "raiders_v3_breacher_closeup.png");
            RenderVerifyCameraToPng(cam, 1280, 960, shotBreacher);
            writtenFiles.Add(shotBreacher);

            // Shot 6: raiders_v3_marksman_closeup.png (1280x960, cap+goggles, beard, scarf, 7.62 rig, parka)
            GameObject marksmanInst = lineupInsts[2];
            Vector3 marksmanFocus = marksmanInst.transform.position + Vector3.up * 1.36f;
            cam.fieldOfView = 35f;
            cam.transform.position = marksmanFocus + (marksmanInst.transform.forward * 1.62f) - (marksmanInst.transform.right * 0.52f) + (Vector3.up * 0.10f);
            cam.transform.LookAt(marksmanFocus, Vector3.up);
            string shotMarksman = Path.Combine(outDir, "raiders_v3_marksman_closeup.png");
            RenderVerifyCameraToPng(cam, 1280, 960, shotMarksman);
            writtenFiles.Add(shotMarksman);

            // Shot 7: raiders_v3_leader_closeup.png (1280x960, FAST helmet + yellow band + rail lamp, balaclava, radio+whip antenna, deltoid pads, drop-leg holster)
            GameObject leaderInst = lineupInsts[3];
            Vector3 leaderFocus = leaderInst.transform.position + Vector3.up * 1.24f;
            cam.fieldOfView = 38f;
            cam.transform.position = leaderFocus + (leaderInst.transform.forward * 2.40f) + (leaderInst.transform.right * 0.96f) + (Vector3.up * 0.16f);
            cam.transform.LookAt(leaderFocus, Vector3.up);
            string shotLeader = Path.Combine(outDir, "raiders_v3_leader_closeup.png");
            RenderVerifyCameraToPng(cam, 1280, 960, shotLeader);
            writtenFiles.Add(shotLeader);

            // Shot 2: raiders_v3_back_lineup.png (1920x1080, back view showing backpacks, bedrolls, radio antenna, bands)
            dayKeyGo.transform.rotation = Quaternion.Euler(28f, -152f, 0f);
            fillKeyGo.transform.rotation = Quaternion.Euler(18f, 25f, 0f);
            cam.fieldOfView = 34f;
            cam.transform.position = lineupCenter + new Vector3(-1.10f, 0.48f, 6.95f);
            cam.transform.LookAt(lineupCenter, Vector3.up);
            string shotBack = Path.Combine(outDir, "raiders_v3_back_lineup.png");
            RenderVerifyCameraToPng(cam, 1920, 1080, shotBack);
            writtenFiles.Add(shotBack);

            // Shot 3: raiders_v3_night_flashlights.png (1920x1080, dark night ambience + active Raider SpotLights + Fresnel cones pointing forward +Z)
            for (int i = 0; i < sceneLights.Length; i++)
            {
                if (sceneLights[i] != null) sceneLights[i].enabled = false;
            }
            dayKey.enabled = false;
            fillKey.enabled = false;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.030f, 0.042f, 0.068f, 1f);
            RenderSettings.ambientIntensity = 1.0f;
            RenderSettings.skybox = null;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.012f, 0.018f, 0.030f, 1f);

            for (int i = 0; i < flashlightRigs.Count; i++)
            {
                if (flashlightRigs[i] != null) flashlightRigs[i].SetActive(true);
            }

            cam.fieldOfView = 40f;
            cam.transform.position = lineupCenter + new Vector3(4.20f, 1.30f, -5.85f);
            cam.transform.LookAt(lineupCenter + new Vector3(0f, -0.05f, -1.20f), Vector3.up);
            string shotNight = Path.Combine(outDir, "raiders_v3_night_flashlights.png");
            RenderVerifyCameraToPng(cam, 1920, 1080, shotNight);
            writtenFiles.Add(shotNight);

            var sb = new System.Text.StringBuilder(320);
            sb.Append($"CaptureRaidersV3LookDevShots OK: {writtenFiles.Count} PNGs -> {outDir}/ (Map01 isDirty={map01.isDirty})");
            for (int i = 0; i < writtenFiles.Count; i++)
            {
                long len = File.Exists(writtenFiles[i]) ? new FileInfo(writtenFiles[i]).Length : 0;
                sb.Append($" | {Path.GetFileName(writtenFiles[i])} ({len / 1024} KB)");
            }
            string summary = sb.ToString();
            Debug.Log("[ZSE] " + summary);
            return summary;
        }
        finally
        {
            RenderTexture.active = prevActiveRt;
            for (int i = 0; i < tempObjects.Count; i++)
            {
                if (tempObjects[i] != null) UnityEngine.Object.DestroyImmediate(tempObjects[i]);
            }
            for (int i = 0; i < tempMaterials.Count; i++)
            {
                if (tempMaterials[i] != null) UnityEngine.Object.DestroyImmediate(tempMaterials[i]);
            }
            for (int i = 0; i < tempMeshes.Count; i++)
            {
                if (tempMeshes[i] != null) UnityEngine.Object.DestroyImmediate(tempMeshes[i]);
            }
            for (int i = 0; i < sceneRaiders.Length; i++)
            {
                if (sceneRaiders[i] != null) sceneRaiders[i].gameObject.SetActive(savedRaiderActive[i]);
            }
            for (int i = 0; i < sceneLights.Length; i++)
            {
                if (sceneLights[i] == null) continue;
                sceneLights[i].enabled = savedLightEnabled[i];
                sceneLights[i].intensity = savedLightIntensity[i];
            }
            RenderSettings.ambientMode = savedAmbientMode;
            RenderSettings.ambientLight = savedAmbientLight;
            RenderSettings.ambientIntensity = savedAmbientIntensity;
            RenderSettings.fog = savedFog;
            RenderSettings.skybox = savedSkybox;
        }
    }

    public static string CaptureZombiesV3LookDevShots()
    {
        const string outDir = "Temp/ZombiesV3Verify";
        Directory.CreateDirectory(outDir);

        var writtenFiles = new List<string>(7);
        var tempObjects = new List<GameObject>(24);
        var presenters = new List<ZombieVisualVariationPresenter>(8);
        RenderTexture prevActiveRt = RenderTexture.active;

        UnityEngine.SceneManagement.Scene prevScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        bool prevSceneWasCleanMap01 = prevScene.IsValid() && prevScene.isLoaded && !prevScene.isDirty &&
                                      UnityEngine.SceneManagement.SceneManager.sceneCount == 1 &&
                                      string.Equals(prevScene.path, Map01ScenePath, StringComparison.OrdinalIgnoreCase);

        UnityEngine.SceneManagement.Scene map01 = prevSceneWasCleanMap01
            ? prevScene
            : EditorSceneManager.OpenScene(Map01ScenePath, OpenSceneMode.Single);

        // Snapshot scene lighting & RenderSettings so we never dirty or save Map01_Lindenstrasse.unity.
        var savedAmbientMode = RenderSettings.ambientMode;
        Color savedAmbientLight = RenderSettings.ambientLight;
        float savedAmbientIntensity = RenderSettings.ambientIntensity;
        bool savedFog = RenderSettings.fog;
        Material savedSkybox = RenderSettings.skybox;
        Light[] sceneLights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude);
        var savedLightEnabled = new bool[sceneLights.Length];
        var savedLightIntensity = new float[sceneLights.Length];
        for (int i = 0; i < sceneLights.Length; i++)
        {
            if (sceneLights[i] == null) continue;
            savedLightEnabled[i] = sceneLights[i].enabled;
            savedLightIntensity[i] = sceneLights[i].intensity;
        }

        // Disable any pre-existing scene zombies visually in-memory only while staging the lineup.
        ZombieEnemyController[] sceneZombies = UnityEngine.Object.FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Exclude);
        var savedZombieActive = new bool[sceneZombies.Length];
        for (int i = 0; i < sceneZombies.Length; i++)
        {
            if (sceneZombies[i] == null) continue;
            savedZombieActive[i] = sceneZombies[i].gameObject.activeSelf;
            sceneZombies[i].gameObject.SetActive(false);
        }

        GameObject camGo = new GameObject("TempZombiesV3VerifyCam") { hideFlags = HideFlags.HideAndDontSave };
        tempObjects.Add(camGo);
        Camera cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.backgroundColor = new Color(0.24f, 0.28f, 0.32f, 1f);
        cam.allowHDR = true;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 120f;
        cam.cullingMask = ~0;
        var urpCam = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        urpCam.renderPostProcessing = true;

        try
        {
            Vector3 anchor = ResolveLookDevGroundOrigin();
            ZombieV3VariantSpec[] specs = GetZombieV3VariantSpecs();
            var lineupInsts = new GameObject[specs.Length];

            const float spacing = 1.05f;
            float startX = -0.5f * spacing * (specs.Length - 1);
            Vector3 lineupForward = Vector3.back; // Facing -Z camera

            for (int i = 0; i < specs.Length; i++)
            {
                string prefabPath = $"{PrefabEnemiesRoot}/{specs[i].PrefabName}.prefab";
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (prefab == null)
                {
                    throw new Exception($"CaptureZombiesV3LookDevShots: Missing prefab '{prefabPath}'.");
                }

                Vector3 slotPos = new Vector3(anchor.x + startX + (i * spacing), anchor.y, anchor.z);
                if (Physics.Raycast(slotPos + Vector3.up * 6f, Vector3.down, out RaycastHit hit, 14f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    slotPos.y = hit.point.y;
                }

                GameObject inst = UnityEngine.Object.Instantiate(prefab, slotPos, Quaternion.LookRotation(lineupForward, Vector3.up));
                inst.name = $"LookDev_{specs[i].ShortName}";
                inst.hideFlags = HideFlags.HideAndDontSave;
                tempObjects.Add(inst);
                lineupInsts[i] = inst;

                DisableNavAgentForPreview(inst);
                ForceLodZeroOnHierarchy(inst);
                SampleFirstAnimatorFrame(inst);
            }

            // Disable Map01 directional sun during LookDev shots so our front-3/4 key light matches real frontal readability (restored in finally).
            for (int i = 0; i < sceneLights.Length; i++)
            {
                if (sceneLights[i] != null && sceneLights[i].type == LightType.Directional)
                {
                    sceneLights[i].enabled = false;
                }
            }
            RenderSettings.fog = false;
            Vector3 lineupCenter = new Vector3(anchor.x, anchor.y + 0.96f, anchor.z);
            GameObject dayKeyGo = new GameObject("TempZombiesV3DayKey") { hideFlags = HideFlags.HideAndDontSave };
            tempObjects.Add(dayKeyGo);
            Light dayKey = dayKeyGo.AddComponent<Light>();
            dayKey.type = LightType.Directional;
            dayKey.color = new Color(1.0f, 0.96f, 0.90f, 1f);
            dayKey.intensity = 2.05f;
            dayKey.shadows = LightShadows.Soft;
            dayKeyGo.transform.rotation = Quaternion.Euler(28f, 26f, 0f);
            ZseRenderingLayers.ConfigureLightRenderingLayers(dayKey, ZseRenderingLayers.WorldLightMask);

            // Shot 1: zombies_v3_day_lineup.png (1920x1080)
            cam.fieldOfView = 34f;
            cam.transform.position = lineupCenter + new Vector3(0f, 0.42f, -10.8f);
            cam.transform.LookAt(lineupCenter, Vector3.up);
            string shotDay = Path.Combine(outDir, "zombies_v3_day_lineup.png");
            RenderVerifyCameraToPng(cam, 1920, 1080, shotDay);
            writtenFiles.Add(shotDay);

            // Close-up shots (Riot, Howler w/ JawOpen=100, Crawler knees/foot, Bruiser torso/belt) in Map01 daylight
            // Shot 3: zombies_v3_riot_closeup.png (1280x960)
            GameObject riotInst = lineupInsts[6];
            Vector3 riotHead = GetHeadWorldFocus(riotInst, 1.58f);
            cam.fieldOfView = 32f;
            cam.transform.position = riotHead + new Vector3(0.45f, -0.02f, -1.35f);
            cam.transform.LookAt(riotHead - Vector3.up * 0.14f, Vector3.up);
            string shotRiot = Path.Combine(outDir, "zombies_v3_riot_closeup.png");
            RenderVerifyCameraToPng(cam, 1280, 960, shotRiot);
            writtenFiles.Add(shotRiot);

            // Shot 4: zombies_v3_howler_closeup.png (1280x960, JawOpen=100%, BrowAngry=65%)
            GameObject howlerInst = lineupInsts[5];
            SetBlendShapeWeightAll(howlerInst, "JawOpen", 100f);
            SetBlendShapeWeightAll(howlerInst, "BrowAngry", 65f);
            ForceRefreshSkinnedMeshes(howlerInst);
            Vector3 howlerHead = GetHeadWorldFocus(howlerInst, 1.52f);
            cam.fieldOfView = 28f;
            cam.transform.position = howlerHead + new Vector3(0.24f, -0.04f, -0.78f);
            cam.transform.LookAt(howlerHead - Vector3.up * 0.04f, Vector3.up);
            string shotHowler = Path.Combine(outDir, "zombies_v3_howler_closeup.png");
            RenderVerifyCameraToPng(cam, 1280, 960, shotHowler);
            writtenFiles.Add(shotHowler);

            // Shot 5: zombies_v3_crawler_closeup.png (1280x960, torn rolled knees + 1 missing shoe)
            GameObject crawlerInst = lineupInsts[7];
            Vector3 crawlerPos = crawlerInst.transform.position;
            cam.fieldOfView = 36f;
            cam.transform.position = crawlerPos + new Vector3(0.65f, 0.48f, -1.75f);
            cam.transform.LookAt(crawlerPos + Vector3.up * 0.36f, Vector3.up);
            string shotCrawler = Path.Combine(outDir, "zombies_v3_crawler_closeup.png");
            RenderVerifyCameraToPng(cam, 1280, 960, shotCrawler);
            writtenFiles.Add(shotCrawler);

            // Shot 6: zombies_v3_bruiser_closeup.png (1280x960, head, yellow harness, oil coveralls, torn sleeve & tool belt)
            GameObject bruiserInst = lineupInsts[8];
            Vector3 bruiserPos = bruiserInst.transform.position;
            cam.fieldOfView = 38f;
            cam.transform.position = bruiserPos + new Vector3(0.88f, 1.48f, -2.45f);
            cam.transform.LookAt(bruiserPos + Vector3.up * 1.24f, Vector3.up);
            string shotBruiser = Path.Combine(outDir, "zombies_v3_bruiser_closeup.png");
            RenderVerifyCameraToPng(cam, 1280, 960, shotBruiser);
            writtenFiles.Add(shotBruiser);

            // Individual URP closeups for WalkerM_A, WalkerF_A, WalkerM_B, RunnerM, RunnerF so all 15 character assets can be inspected individually.
            var individualIndices = new[] { 0, 1, 2, 3, 4 };
            for (int k = 0; k < individualIndices.Length; k++)
            {
                int idx = individualIndices[k];
                GameObject indInst = lineupInsts[idx];
                if (indInst == null) continue;
                Vector3 headPos = GetHeadWorldFocus(indInst, 1.48f);
                cam.fieldOfView = 34f;
                cam.transform.position = headPos + new Vector3(0.42f, -0.06f, -1.65f);
                cam.transform.LookAt(headPos - Vector3.up * 0.24f, Vector3.up);
                string fileName = $"zombies_v3_{specs[idx].ShortName.ToLowerInvariant()}_closeup.png";
                string shotInd = Path.Combine(outDir, fileName);
                RenderVerifyCameraToPng(cam, 1280, 960, shotInd);
                writtenFiles.Add(shotInd);
            }

            // Shot 2: zombies_v3_night_flashlight.png (1920x1080, dark night lighting + bright SpotLight flashlight)
            for (int i = 0; i < sceneLights.Length; i++)
            {
                if (sceneLights[i] != null) sceneLights[i].enabled = false;
            }
            dayKey.enabled = false;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.032f, 0.045f, 0.072f, 1f);
            RenderSettings.ambientIntensity = 1.0f;
            RenderSettings.skybox = null;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.015f, 0.020f, 0.032f, 1f);

            GameObject flashGo = new GameObject("TempZombiesV3Flashlight") { hideFlags = HideFlags.HideAndDontSave };
            tempObjects.Add(flashGo);
            Light flash = flashGo.AddComponent<Light>();
            flash.type = LightType.Spot;
            flash.color = new Color(1.0f, 0.96f, 0.88f, 1f);
            flash.intensity = 95f;
            flash.range = 32f;
            flash.spotAngle = 66f;
            flash.innerSpotAngle = 38f;
            flash.shadows = LightShadows.Soft;
            ZseRenderingLayers.ConfigureLightRenderingLayers(flash, ZseRenderingLayers.WorldLightMask);

            cam.fieldOfView = 34f;
            cam.transform.position = lineupCenter + new Vector3(0f, 0.42f, -10.8f);
            cam.transform.LookAt(lineupCenter, Vector3.up);
            flashGo.transform.SetPositionAndRotation(cam.transform.position + new Vector3(0.28f, -0.18f, 0f), cam.transform.rotation);
            string shotNight = Path.Combine(outDir, "zombies_v3_night_flashlight.png");
            RenderVerifyCameraToPng(cam, 1920, 1080, shotNight);
            writtenFiles.Add(shotNight);

            // Restore daylight for Shot 7 (keep backlit Map01 directional sun disabled while dayKey provides front-3/4 key)
            flash.enabled = false;
            dayKey.enabled = true;
            for (int i = 0; i < sceneLights.Length; i++)
            {
                if (sceneLights[i] != null && sceneLights[i].type != LightType.Directional)
                {
                    sceneLights[i].enabled = savedLightEnabled[i];
                }
            }
            RenderSettings.ambientMode = savedAmbientMode;
            RenderSettings.ambientLight = savedAmbientLight;
            RenderSettings.ambientIntensity = savedAmbientIntensity;
            RenderSettings.skybox = savedSkybox;
            cam.clearFlags = CameraClearFlags.Skybox;

            for (int i = 0; i < lineupInsts.Length; i++)
            {
                if (lineupInsts[i] != null) lineupInsts[i].SetActive(false);
            }

            // Shot 7: zombies_v3_walkers_group.png (1280x960, 6 Walkers across MaleA/FemaleA/MaleB with distinct MPB)
            string[] walkerPrefabs =
            {
                WalkerMaleAPrefabPath,
                WalkerFemaleAPrefabPath,
                WalkerMaleBPrefabPath,
                WalkerMaleAPrefabPath,
                WalkerFemaleAPrefabPath,
                WalkerMaleBPrefabPath
            };
            int[] walkerVariants = { 0, 1, 2, 0, 1, 2 };
            int[] walkerSeeds = { 101, 202, 303, 404, 505, 606 };
            ZombieSpawnContext[] walkerContexts =
            {
                ZombieSpawnContext.OutdoorStreet,
                ZombieSpawnContext.MainPoiMedical,
                ZombieSpawnContext.MainPoiIndustrial,
                ZombieSpawnContext.ResidentialHouse,
                ZombieSpawnContext.MainPoiCommercial,
                ZombieSpawnContext.CheckpointOrExfil
            };
            float[] xOffsets = { -2.4f, -1.44f, -0.48f, 0.48f, 1.44f, 2.4f };
            float[] zOffsets = { 0.45f, 0.25f, 0.42f, 0.28f, 0.46f, 0.26f };

            for (int w = 0; w < 6; w++)
            {
                GameObject wPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(walkerPrefabs[w]);
                if (wPrefab == null) continue;
                Vector3 wPos = new Vector3(anchor.x + xOffsets[w], anchor.y, anchor.z + zOffsets[w]);
                if (Physics.Raycast(wPos + Vector3.up * 6f, Vector3.down, out RaycastHit hit, 14f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    wPos.y = hit.point.y;
                }

                GameObject wInst = UnityEngine.Object.Instantiate(wPrefab, wPos, Quaternion.LookRotation(Vector3.back, Vector3.up));
                wInst.name = $"LookDev_WalkerGroup_{w}";
                wInst.hideFlags = HideFlags.HideAndDontSave;
                tempObjects.Add(wInst);
                DisableNavAgentForPreview(wInst);
                ForceLodZeroOnHierarchy(wInst);
                SampleFirstAnimatorFrame(wInst);

                Transform vRoot = wInst.transform.Find("VisualRoot") ?? wInst.transform;
                Renderer[] renderers = vRoot.GetComponentsInChildren<Renderer>(true);
                Animator wAnim = vRoot.GetComponentInChildren<Animator>(true);
                ZombieVisualProfile profile = ZombieVisualVariantPlanner.BuildProfile(
                    EnemyArchetype.Walker,
                    walkerSeeds[w],
                    walkerContexts[w],
                    overrideVariantIndex: walkerVariants[w]);
                var presenter = new ZombieVisualVariationPresenter();
                presenters.Add(presenter);
                presenter.ApplyProfile(profile, vRoot, vRoot.localScale, vRoot.localPosition, wAnim, renderers);
            }

            Vector3 groupCenter = new Vector3(anchor.x, anchor.y + 0.96f, anchor.z);
            cam.fieldOfView = 35f;
            cam.transform.position = groupCenter + new Vector3(0f, 0.35f, -6.2f);
            cam.transform.LookAt(groupCenter, Vector3.up);
            string shotGroup = Path.Combine(outDir, "zombies_v3_walkers_group.png");
            RenderVerifyCameraToPng(cam, 1280, 960, shotGroup);
            writtenFiles.Add(shotGroup);

            var sb = new System.Text.StringBuilder(320);
            sb.Append($"CaptureZombiesV3LookDevShots OK: {writtenFiles.Count} PNGs -> {outDir}/ (Map01 isDirty={map01.isDirty})");
            for (int i = 0; i < writtenFiles.Count; i++)
            {
                long len = File.Exists(writtenFiles[i]) ? new FileInfo(writtenFiles[i]).Length : 0;
                sb.Append($" | {Path.GetFileName(writtenFiles[i])} ({len / 1024} KB)");
            }
            string summary = sb.ToString();
            Debug.Log("[ZSE] " + summary);
            return summary;
        }
        finally
        {
            RenderTexture.active = prevActiveRt;
            for (int i = 0; i < presenters.Count; i++)
            {
                presenters[i]?.Dispose();
            }
            for (int i = 0; i < tempObjects.Count; i++)
            {
                if (tempObjects[i] != null) UnityEngine.Object.DestroyImmediate(tempObjects[i]);
            }
            for (int i = 0; i < sceneZombies.Length; i++)
            {
                if (sceneZombies[i] != null) sceneZombies[i].gameObject.SetActive(savedZombieActive[i]);
            }
            for (int i = 0; i < sceneLights.Length; i++)
            {
                if (sceneLights[i] == null) continue;
                sceneLights[i].enabled = savedLightEnabled[i];
                sceneLights[i].intensity = savedLightIntensity[i];
            }
            RenderSettings.ambientMode = savedAmbientMode;
            RenderSettings.ambientLight = savedAmbientLight;
            RenderSettings.ambientIntensity = savedAmbientIntensity;
            RenderSettings.fog = savedFog;
            RenderSettings.skybox = savedSkybox;
        }
    }

    private static Vector3 ResolveLookDevGroundOrigin()
    {
        LargeMapWorldRuntime lm = UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
        if (lm != null && lm.PlayerSpawns != null && lm.PlayerSpawns.Count > 0)
        {
            return lm.PlayerSpawns[0].Position + new Vector3(0f, 0f, 8f);
        }

        return new Vector3(300f, 0f, 300f);
    }

    private static void DisableNavAgentForPreview(GameObject go)
    {
        NavMeshAgent agent = go.GetComponent<NavMeshAgent>();
        if (agent != null) agent.enabled = false;
    }

    private static void ForceLodZeroOnHierarchy(GameObject go)
    {
        LODGroup[] groups = go.GetComponentsInChildren<LODGroup>(true);
        for (int i = 0; i < groups.Length; i++)
        {
            if (groups[i] != null) groups[i].ForceLOD(0);
        }
    }

    private static void SampleFirstAnimatorFrame(GameObject go, string preferredState = null, float normalizedTime = 0.2f)
    {
        Animator anim = go.GetComponentInChildren<Animator>(true);
        if (anim != null && anim.runtimeAnimatorController != null)
        {
            if (!string.IsNullOrEmpty(preferredState))
            {
                int stateHash = Animator.StringToHash(preferredState);
                if (anim.HasState(0, stateHash))
                {
                    anim.Play(stateHash, 0, normalizedTime);
                }
            }

            anim.Update(0.05f);
        }
    }

    private static Vector3 GetHeadWorldFocus(GameObject go, float fallbackHeight)
    {
        Animator anim = go.GetComponentInChildren<Animator>(true);
        Transform head = anim != null && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
        return head != null ? head.position + Vector3.up * 0.04f : go.transform.position + Vector3.up * fallbackHeight;
    }

    private static void SetBlendShapeWeightAll(GameObject go, string shapeName, float weight)
    {
        SkinnedMeshRenderer[] smrs = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < smrs.Length; i++)
        {
            SkinnedMeshRenderer smr = smrs[i];
            if (smr == null || smr.sharedMesh == null) continue;
            int idx = smr.sharedMesh.GetBlendShapeIndex(shapeName);
            if (idx >= 0)
            {
                smr.SetBlendShapeWeight(idx, weight);
            }
        }
    }

    private static void ForceRefreshSkinnedMeshes(GameObject go)
    {
        Animator anim = go.GetComponentInChildren<Animator>(true);
        if (anim != null && anim.runtimeAnimatorController != null)
        {
            anim.Update(0f);
        }

        SkinnedMeshRenderer[] smrs = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < smrs.Length; i++)
        {
            SkinnedMeshRenderer smr = smrs[i];
            if (smr == null) continue;
            smr.forceMatrixRecalculationPerRender = true;
            smr.enabled = false;
            smr.enabled = true;
        }
    }

    private static Material BuildCharTransparentLit(string matName, Shader shader, Color tint, float metallic, float smoothness)
    {
        Material mat = LoadOrCreateMaterial(matName, shader);
        mat.SetColor("_BaseColor", tint);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Surface", 1.0f);
        mat.SetFloat("_Blend", 0.0f);
        mat.SetFloat("_AlphaClip", 0.0f);
        mat.SetFloat("_ZWrite", 0.0f);
        mat.SetFloat("_Cull", 0.0f);
        mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        mat.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetShaderPassEnabled("ShadowCaster", false);
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        mat.SetTexture("_BaseMap", null);
        mat.SetTexture("_BumpMap", null);
        mat.DisableKeyword("_NORMALMAP");
        mat.SetTexture("_MetallicGlossMap", null);
        mat.DisableKeyword("_METALLICSPECGLOSSMAP");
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
