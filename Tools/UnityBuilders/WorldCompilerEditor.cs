using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

/// <summary>
/// ZSE Procedural 600–1000m Sector World & Building Compiler (Phase 4).
/// Reads validated world_master.json + terrain_heightmap.raw + terrain_splatmap.png +
/// all building_*.json floorplans and compiles a complete, playable Unity 6.7 LTS URP Forward+
/// Raid scene with:
///   - 16-bit TerrainData + 4 ZSE 2K PBR TerrainLayers (R=Asphalt, G=Grass, B=Concrete, A=Gravel)
///   - All 10 walkable multi-story modular buildings (+0.04m plinth, light-tight seams, gable/flat roofs)
///   - Sector Hero Landmarks & safe non-clipping interior props
///   - Non-grid street/park/checkpoint set-dressing (cars, trees, lamps, barricades, Marktbrunnen, stalls, town wall)
///   - Native ZSE LootCrate, ExfilZone, Ambient Street Patrol Zombies & LargeMapWorldRuntime (POI streaming + hordes)
///   - NavMeshSurface baked at 0.08m voxel resolution (tileSize 256)
///
/// Run via Unity Pipeline CLI:
///   unity command script run --project-path C:\Atlas\code\zse --file Tools/UnityBuilders/WorldCompilerEditor.cs --entry WorldCompilerEditor.CompileSector01
///   unity command script run --project-path C:\Atlas\code\zse --file Tools/UnityBuilders/WorldCompilerEditor.cs --entry WorldCompilerEditor.CompileSector02
/// </summary>
public static class WorldCompilerEditor
{
    private const string MatRoot = "Assets/_Project/Art/Materials";
    private const string TexRoot = "Assets/_Project/Art/Textures";
    private const string ModRoot = "Assets/_Project/Art/Models/Architecture/Modules";
    private const string LandmarkRoot = "Assets/_Project/Art/Models/Architecture/Landmarks";
    private const string PropRoot = "Assets/_Project/Art/Models/Architecture/InteriorProps";
    private const string EnvModelRoot = "Assets/_Project/Art/Models/Environment";
    private const string V2ModelRoot = "Assets/_Project/Art/Models/Environment/V2";
    private const string PrefabRoot = "Assets/_Project/Prefabs";
    private const string TerrainLayerRoot = "Assets/_Project/Art/Materials/TerrainLayers";

    private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
    private const string Map02ScenePath = "Assets/_Project/Scenes/Map02_Altstadt.unity";
    private const string GreyboxTemplateScenePath = "Assets/_Project/Scenes/Greybox_Bootstrap.unity";

    private static readonly Dictionary<string, (int dx, int dz, float rotY)> DirInfo =
        new Dictionary<string, (int, int, float)>
        {
            { "N", (0, 1, 180f) },
            { "E", (1, 0, 270f) },
            { "S", (0, -1, 0f) },
            { "W", (-1, 0, 90f) },
        };

    private static readonly Dictionary<string, string> HeroLandmarkAssetMap =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "LindenApotheke_FasciaAndRedCross", $"{LandmarkRoot}/Landmark_LindenApotheke_Fascia.fbx" },
            { "Nahkauf_CanopySign", $"{LandmarkRoot}/Landmark_Nahkauf_Canopy.fbx" },
            { "Arztpraxis_EntranceCanopy", $"{LandmarkRoot}/Landmark_Arztpraxis_Canopy.fbx" },
            { "Werkstatt_GantrySign", $"{LandmarkRoot}/Landmark_Werkstatt_Gantry.fbx" },
            { "Checkpoint_QuarantineArch", $"{LandmarkRoot}/Landmark_Checkpoint_Arch.fbx" },
            { "Grundschule_ClockPortal", $"{LandmarkRoot}/Landmark_Grundschule_Portal.fbx" },
            { "Turnhalle_RedCrossBanner", $"{LandmarkRoot}/Landmark_Turnhalle_Banner.fbx" },
            { "Rathaus_GableArch", $"{LandmarkRoot}/Landmark_Rathaus_Gable.fbx" },
            { "MarktApotheke_Sign", $"{LandmarkRoot}/Landmark_Arztpraxis_Canopy.fbx" },
        };

    public static string CompileSector01()
    {
        return CompileFullSector(
            "Assets/_Project/Data/Maps/sector_01_lindenstrasse/world_master.json",
            Map01ScenePath,
            cloneFromTemplateIfMissing: false,
            addToBuildSettings: true);
    }

    public static string CompileSector02()
    {
        return CompileFullSector(
            "Assets/_Project/Data/Maps/sector_02_altstadt/world_master.json",
            Map02ScenePath,
            cloneFromTemplateIfMissing: true,
            addToBuildSettings: true);
    }

    public static string CompileFullSector(
        string worldMasterRelPath,
        string targetScenePath,
        bool cloneFromTemplateIfMissing,
        bool addToBuildSettings)
    {
        AssetDatabase.Refresh();
        Dictionary<string, Material> mats = LoadAndEnsureMaterials();
        TerrainLayer[] terrainLayers = EnsureTerrainLayers();

        if (!File.Exists(worldMasterRelPath))
        {
            throw new FileNotFoundException($"world_master.json not found: {worldMasterRelPath}");
        }

        string sectorDirRel = Path.GetDirectoryName(worldMasterRelPath).Replace('\\', '/');
        var world = (Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(worldMasterRelPath, Encoding.UTF8));
        string sectorId = Str(world["sectorId"]);
        float worldSize = Num(world["worldSizeMeters"]);
        int worldSeed = Int(world["seed"]);

        // Ensure target scene exists (for Map02, copy clean core template from Map01/Greybox)
        if (!File.Exists(targetScenePath))
        {
            if (!cloneFromTemplateIfMissing)
            {
                throw new FileNotFoundException($"Target scene missing: {targetScenePath}");
            }

            string template = File.Exists(Map01ScenePath) ? Map01ScenePath : GreyboxTemplateScenePath;
            AssetDatabase.CopyAsset(template, targetScenePath);
            AssetDatabase.Refresh();
        }

        EditorSceneManager.OpenScene(targetScenePath, OpenSceneMode.Single);

        // 1. Clean legacy small-arena environment / entities while preserving RaidCoreSystems, PlayerRig, SunLight, GlobalVolume
        CleanOldWorldRoots();

        // Ensure Main Camera farClipPlane covers 600m sightlines + perimeter hills cleanly
        foreach (Camera cam in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
        {
            if (cam != null && cam.farClipPlane < 650f)
            {
                cam.farClipPlane = 650f;
            }
        }

        var envRoot = new GameObject("Environment");
        var buildingsRoot = CreateChild(envRoot.transform, "Buildings");
        var dressingRoot = CreateChild(envRoot.transform, "SetDressing");
        var exfilsRoot = new GameObject("ExfilZones");
        var streetPatrolsRoot = new GameObject("StreetPatrolEnemies");
        var raiderPatrolsRoot = new GameObject("RaiderPatrolEnemies");

        // 2. Build 16-bit Unity Terrain from terrain_heightmap.raw + terrain_splatmap.png
        Terrain terrain = BuildSectorTerrain(envRoot.transform, sectorDirRel, sectorId, world, terrainLayers, mats);

        // 3. Collect roads & POIs for collision-free dressing placement
        var roadPolylines = ParseRoadPolylines(world);
        var poiRects = new List<(float cx, float cz, float hw, float hd)>();
        var poisList = (List<object>)world["pois"];
        foreach (object po in poisList)
        {
            var p = (Dictionary<string, object>)po;
            var c = (List<object>)p["center"];
            var fp = (List<object>)p["footprintMeters"];
            poiRects.Add((Num(c[0]), Num(c[1]), Num(fp[0]) * 0.5f + 4.5f, Num(fp[1]) * 0.5f + 4.5f));
        }

        // 4. Compile ALL walkable buildings from building_*.json
        int totalModules = 0;
        int totalLootCrates = 0;
        int totalBuildings = 0;
        int medCrateOrdinal = 0;
        int techCrateOrdinal = 0;
        int supplyCrateOrdinal = 0;
        Light primaryBeaconLight = null;

        for (int i = 0; i < poisList.Count; i++)
        {
            var poi = (Dictionary<string, object>)poisList[i];
            if (!poi.TryGetValue("buildingRef", out object refObj) || refObj == null) continue;
            string bRel = $"{sectorDirRel}/{Str(refObj)}";
            if (!File.Exists(bRel))
            {
                throw new FileNotFoundException($"Missing building floorplan: {bRel}");
            }

            var bData = (Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(bRel, Encoding.UTF8));
            bool isMainPoi = string.Equals(Str(poi["tier"]), "main", StringComparison.OrdinalIgnoreCase);

            // Compile building directly under Environment (keep Compiled_building_linden_apotheke at Environment/Compiled_building_linden_apotheke for PlayMode test compatibility!)
            Transform bParent = string.Equals(Str(bData["buildingId"]), "building_linden_apotheke", StringComparison.Ordinal)
                ? envRoot.transform
                : buildingsRoot.transform;

            (int mods, int crates, Light beacon) = CompileBuilding(
                bParent, bData, mats, enemyIdBase: 500 + i * 25, isMainPoi: isMainPoi, terrain: terrain,
                ref medCrateOrdinal, ref techCrateOrdinal, ref supplyCrateOrdinal);
            totalModules += mods;
            totalLootCrates += crates;
            totalBuildings++;
            if (primaryBeaconLight == null && beacon != null)
            {
                primaryBeaconLight = beacon;
            }
        }

        // 5. Non-grid Set-Dressing v2 (3D curbs, parcels with driveways/fences/hedges/gardens/cars, multi-species trees/bushes, street details, anti-void block infill & Terrain 3D grass details)
        var streetLights = new List<Light>();
        var drivewayPaints = new List<(Vector2 a, Vector2 b, float halfWidth)>();
        int dressingCount = PopulateWorldV2Environment(
            dressingRoot.transform, world, terrain, roadPolylines, poiRects, mats, worldSeed, streetLights, drivewayPaints);

        // 5b. Paint residential driveways onto Terrain alphamap & populate batched 3D Grass/Weed Ground Cover + Terrain Details
        ApplyDrivewaySplatAndTerrainDetails(dressingRoot.transform, terrain, world, poiRects, drivewayPaints, mats);

        // 6. Native ZSE Extraction Zones (Quiet & Loud)
        Light quietExfilLight = null;
        Light loudExfilLight = null;
        int exfilCount = SpawnExtractionZones(exfilsRoot.transform, world, terrain, ref quietExfilLight, ref loudExfilLight);

        // 7. Ambient Street Patrol Zombies (gives streets immediate life while POI interiors stream dynamically!)
        int patrolCount = SpawnAmbientStreetPatrols(streetPatrolsRoot.transform, world, terrain, worldSeed);

        // 7b. Hostile Human Raider Patrols (3-Faction Sandbox: Player <-> Raiders <-> Zombies)
        int raiderCount = SpawnRaiderPatrols(raiderPatrolsRoot.transform, world, terrain, worldSeed);

        // 8. Wire LargeMapWorldRuntime (POI distance streaming + Random Hordes + 4 Sector Player Spawns)
        LargeMapWorldRuntime worldRuntime = ConfigureLargeMapRuntime(world, terrain);

        // 9. Update RaidGameCoordinator default spawn + SuburbAtmosphereController lights
        WireCoordinatorAndAtmosphere(worldRuntime, streetLights, primaryBeaconLight, loudExfilLight, quietExfilLight);

        // 10. Bake NavMeshSurface across entire 600x600m terrain + all 10 walkable multi-story interiors!
        BakeLargeMapNavMesh(envRoot, worldSize);

        // 11. Save scene & ensure it's registered in Build Settings
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();

        if (addToBuildSettings)
        {
            EnsureSceneInBuildSettings(targetScenePath);
        }

        return $"WorldCompilerEditor OK ({sectorId}): {worldSize:0}x{worldSize:0}m Terrain + {totalBuildings} walkable buildings ({totalModules} modules, {totalLootCrates} loot crates) + {dressingCount} set-dressing props + {exfilCount} exfils + {patrolCount} street patrols + {raiderCount} raiders + NavMesh (0.08m) compiled into {targetScenePath}.";
    }

    public static string CaptureSector01Showcase()
    {
        return CaptureSectorShowcase(
            Map01ScenePath,
            "Assets/_Project/Data/Maps/sector_01_lindenstrasse/previews",
            "map01",
            new (string name, Vector2 xz, float heightAboveGround, Vector2 lookXz, float lookHeightAboveGround, bool night)[]
            {
                ("01_overview_day", new Vector2(398f, 412f), 54f, new Vector2(280f, 275f), 4f, false),
                ("02_linden_crossroads_day", new Vector2(308f, 346f), 2.5f, new Vector2(292f, 278f), 2.6f, false),
                ("03_suburb_street_parcels_day", new Vector2(129f, 232f), 2.4f, new Vector2(142f, 316f), 2.4f, false),
                ("04_arztpraxis_and_park_day", new Vector2(298f, 472f), 3.0f, new Vector2(332f, 438f), 3.0f, false),
                ("05_interior_night_flashlight", new Vector2(321.5f, 324.2f), 1.76f, new Vector2(328.5f, 320.2f), 1.38f, true),
            });
    }

    public static string CaptureSector02Showcase()
    {
        return CaptureSectorShowcase(
            Map02ScenePath,
            "Assets/_Project/Data/Maps/sector_02_altstadt/previews",
            "map02",
            new (string name, Vector2 xz, float heightAboveGround, Vector2 lookXz, float lookHeightAboveGround, bool night)[]
            {
                ("01_overview_day", new Vector2(404f, 412f), 56f, new Vector2(286f, 290f), 4f, false),
                ("02_marktplatz_rathaus_day", new Vector2(284f, 284f), 2.6f, new Vector2(346f, 348f), 5.5f, false),
                ("03_schule_turnhalle_day", new Vector2(142f, 392f), 3.2f, new Vector2(182f, 424f), 5.5f, false),
                ("04_kirchhuegel_street_day", new Vector2(465f, 224f), 2.6f, new Vector2(468f, 320f), 3.6f, false),
                ("05_marktplatz_night_flashlight", new Vector2(292f, 294f), 1.75f, new Vector2(314f, 309f), 2.2f, true),
            });
    }

    private static string CaptureSectorShowcase(
        string scenePath,
        string outDirRel,
        string prefix,
        (string name, Vector2 xz, float heightAboveGround, Vector2 lookXz, float lookHeightAboveGround, bool night)[] shots)
    {
        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        string outDir = Path.GetFullPath(outDirRel);
        Directory.CreateDirectory(outDir);
        Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();

        var camGo = new GameObject("__SectorShowcaseCam");
        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 64f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 650f;
            cam.clearFlags = CameraClearFlags.Skybox;
            var urpCam = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            urpCam.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            Light sun = GameObject.Find("SunLight")?.GetComponent<Light>();
            float prevSunInt = sun != null ? sun.intensity : 2.15f;
            Color prevSky = RenderSettings.ambientSkyColor;
            Color prevEq = RenderSettings.ambientEquatorColor;
            Color prevGr = RenderSettings.ambientGroundColor;
            Color prevFog = RenderSettings.fogColor;
            float prevFogDens = RenderSettings.fogDensity;

            Light flash = camGo.AddComponent<Light>();
            flash.type = LightType.Spot;
            flash.color = new Color(1.0f, 0.94f, 0.82f);
            flash.intensity = 90f;
            flash.range = 32f;
            flash.spotAngle = 52f;
            flash.innerSpotAngle = 26f;
            flash.shadows = LightShadows.Soft;
            flash.enabled = false;

            try
            {
                foreach (var shot in shots)
                {
                    if (shot.night)
                    {
                        if (sun != null) sun.intensity = 0.25f;
                        RenderSettings.ambientSkyColor = ZseArtPalette.NightSkyAmbient;
                        RenderSettings.ambientEquatorColor = ZseArtPalette.NightEquatorAmbient;
                        RenderSettings.ambientGroundColor = ZseArtPalette.NightGroundAmbient;
                        RenderSettings.fogColor = ZseArtPalette.NightFogDeep;
                        RenderSettings.fogDensity = 0.016f;
                        flash.enabled = true;
                    }
                    else
                    {
                        if (sun != null) sun.intensity = prevSunInt;
                        RenderSettings.ambientSkyColor = ZseArtPalette.AutumnSkyAmbient;
                        RenderSettings.ambientEquatorColor = ZseArtPalette.AutumnEquatorAmbient;
                        RenderSettings.ambientGroundColor = ZseArtPalette.AutumnGroundAmbient;
                        RenderSettings.fogColor = ZseArtPalette.AutumnFogMist;
                        RenderSettings.fogDensity = 0.0038f; // Crisp overview visibility on 600m hilly showcase shots
                        flash.enabled = false;
                    }

                    float baseY = terrain != null ? terrain.SampleHeight(new Vector3(shot.xz.x, 0f, shot.xz.y)) : 0f;
                    float lookY = terrain != null ? terrain.SampleHeight(new Vector3(shot.lookXz.x, 0f, shot.lookXz.y)) : 0f;
                    Vector3 pos = new Vector3(shot.xz.x, baseY + shot.heightAboveGround, shot.xz.y);
                    Vector3 lookAt = new Vector3(shot.lookXz.x, lookY + shot.lookHeightAboveGround, shot.lookXz.y);
                    RenderShot(cam, pos, lookAt, Path.Combine(outDir, $"{prefix}_showcase_{shot.name}.png"));
                }
            }
            finally
            {
                if (sun != null) sun.intensity = prevSunInt;
                RenderSettings.ambientSkyColor = prevSky;
                RenderSettings.ambientEquatorColor = prevEq;
                RenderSettings.ambientGroundColor = prevGr;
                RenderSettings.fogColor = prevFog;
                RenderSettings.fogDensity = prevFogDens;
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(camGo);
        }

        AssetDatabase.Refresh();
        return $"Showcase screenshots ({shots.Length}) rendered to {outDir}";
    }

    private static void CleanOldWorldRoots()
    {
        string[] toDestroy =
        {
            "Environment", "ExfilZones", "Enemies", "StreetPatrolEnemies", "RaiderPatrolEnemies", "Loot", "LootContainers",
            "LargeMapWorldRuntime", "HubDioramaRoot", "SectorTerrain", "ArenaBounds"
        };
        var scene = EditorSceneManager.GetActiveScene();
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (toDestroy.Contains(root.name))
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        // Remove stray old scene-level LootContainerInteractable / ExtractionZoneBehaviour / ZombieEnemyController outside prefabs
        foreach (var l in UnityEngine.Object.FindObjectsByType<LootContainerInteractable>(FindObjectsInactive.Include))
        {
            if (l != null) UnityEngine.Object.DestroyImmediate(l.gameObject);
        }
        foreach (var e in UnityEngine.Object.FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Include))
        {
            if (e != null) UnityEngine.Object.DestroyImmediate(e.gameObject);
        }
        foreach (var z in UnityEngine.Object.FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Include))
        {
            if (z != null) UnityEngine.Object.DestroyImmediate(z.gameObject);
        }
        foreach (var r in UnityEngine.Object.FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include))
        {
            if (r != null) UnityEngine.Object.DestroyImmediate(r.gameObject);
        }
    }

    private static Terrain BuildSectorTerrain(
        Transform envParent,
        string sectorDirRel,
        string sectorId,
        Dictionary<string, object> world,
        TerrainLayer[] layers,
        Dictionary<string, Material> mats)
    {
        float worldSize = Num(world["worldSizeMeters"]);
        var tcfg = (Dictionary<string, object>)world["terrain"];
        int res = Int(tcfg["heightmapResolution"]);
        float maxElev = Num(tcfg["maxElevationMeters"]);

        string tdAssetPath = $"{sectorDirRel}/TerrainData_{sectorId}.asset";
        TerrainData td = AssetDatabase.LoadAssetAtPath<TerrainData>(tdAssetPath);
        if (td == null)
        {
            td = new TerrainData();
            AssetDatabase.CreateAsset(td, tdAssetPath);
        }

        td.heightmapResolution = res;
        td.size = new Vector3(worldSize, maxElev, worldSize);
        td.terrainLayers = layers;

        // Read 16-bit little-endian raw heightmap (row 0 = South z=0, col 0 = West x=0)
        string rawPath = $"{sectorDirRel}/terrain_heightmap.raw";
        byte[] rawBytes = File.ReadAllBytes(rawPath);
        if (rawBytes.Length != res * res * 2)
        {
            throw new Exception($"Unexpected heightmap byte size {rawBytes.Length} for {res}x{res} in {rawPath}");
        }

        float[,] heights = new float[res, res];
        for (int z = 0; z < res; z++)
        {
            int rowOffset = z * res * 2;
            for (int x = 0; x < res; x++)
            {
                int idx = rowOffset + x * 2;
                ushort v = (ushort)(rawBytes[idx] | (rawBytes[idx + 1] << 8));
                heights[z, x] = v / 65535f;
            }
        }
        td.SetHeights(0, 0, heights);

        // Apply RGBA splatmap (512x512 alphamap for crisp 8-GB-VRAM efficiency!)
        const int alphaRes = 512;
        td.alphamapResolution = alphaRes;
        string splatPath = $"{sectorDirRel}/terrain_splatmap.png";
        var splatTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            splatTex.LoadImage(File.ReadAllBytes(splatPath));
            float[,,] alpha = new float[alphaRes, alphaRes, 4];
            for (int z = 0; z < alphaRes; z++)
            {
                float v = z / (float)(alphaRes - 1);
                for (int x = 0; x < alphaRes; x++)
                {
                    float u = x / (float)(alphaRes - 1);
                    Color c = splatTex.GetPixelBilinear(u, v);
                    float sum = c.r + c.g + c.b + c.a;
                    if (sum < 0.001f) { c = new Color(0f, 1f, 0f, 0f); sum = 1f; }
                    alpha[z, x, 0] = c.r / sum; // Asphalt
                    alpha[z, x, 1] = c.g / sum; // Grass / Moss
                    alpha[z, x, 2] = c.b / sum; // Concrete / Sidewalk / Cobble
                    alpha[z, x, 3] = c.a / sum; // Gravel / Forest Floor
                }
            }
            td.SetAlphamaps(0, 0, alpha);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(splatTex);
        }

        EditorUtility.SetDirty(td);

        GameObject terrainGo = Terrain.CreateTerrainGameObject(td);
        terrainGo.name = $"Terrain_{sectorId}";
        terrainGo.transform.SetParent(envParent, false);
        terrainGo.transform.position = Vector3.zero;

        Terrain terrain = terrainGo.GetComponent<Terrain>();
        terrain.heightmapPixelError = 4f;
        terrain.basemapDistance = 380f;
        terrain.drawInstanced = true;

        // Assign dedicated URP Terrain/Lit material (zero Default-Material!)
        Material terrainMat = EnsureTerrainMaterial();
        terrain.materialTemplate = terrainMat;

        MarkStaticModule(terrainGo);
        return terrain;
    }

    private static (int modules, int lootCrates, Light primaryBeacon) CompileBuilding(
        Transform parent,
        Dictionary<string, object> data,
        Dictionary<string, Material> mats,
        int enemyIdBase,
        bool isMainPoi,
        Terrain terrain,
        ref int medCrateOrdinal,
        ref int techCrateOrdinal,
        ref int supplyCrateOrdinal)
    {
        string buildingId = Str(data["buildingId"]);
        var placement = (Dictionary<string, object>)data["worldPlacement"];
        float centerX = Num(placement["centerX"]);
        float centerZ = Num(placement["centerZ"]);
        float baseY = terrain != null
            ? terrain.SampleHeight(new Vector3(centerX, 0f, centerZ))
            : Num(placement["baseY"]);
        float rotY = placement.TryGetValue("rotationY", out object rObj) ? Num(rObj) : 0f;

        float cs = Num(data["gridCellSizeMeters"]);
        float fh = Num(data["floorHeightMeters"]);
        int gw = Int(data["gridWidth"]);
        int gd = Int(data["gridDepth"]);

        var style = (Dictionary<string, object>)data["style"];
        string groundMatName = Str(style["groundExteriorMaterial"]);
        string upperMatName = Str(style["upperExteriorMaterial"]);
        string roofStyle = Str(style["roofStyle"]);
        string heroLandmark = style.TryGetValue("heroLandmark", out object hlObj) && hlObj != null ? Str(hlObj) : string.Empty;

        var buildingRoot = new GameObject($"Compiled_{buildingId}");
        buildingRoot.transform.SetParent(parent, false);
        // +0.04m curb plinth prevents Z-fighting with terrain flat-pad while seamless for Player & NavMesh
        buildingRoot.transform.position = new Vector3(centerX, baseY + 0.04f, centerZ);
        buildingRoot.transform.rotation = Quaternion.Euler(0f, rotY, 0f);

        float ox = -gw * cs * 0.5f;
        float oz = -gd * cs * 0.5f;

        var structureRoot = CreateChild(buildingRoot.transform, "Structure");
        var propsRoot = CreateChild(buildingRoot.transform, "InteriorProps");
        var lightsRoot = CreateChild(buildingRoot.transform, "InteriorLights");
        var lootRoot = CreateChild(buildingRoot.transform, "InteriorLoot");

        var floors = (List<object>)data["floors"];
        int moduleCount = 0;
        int lootCount = 0;

        var roomWalkableWorld = new Dictionary<(int, string), List<Vector3>>();
        var lootLocalPositionsPerFloor = new Dictionary<int, List<Vector3>>();
        var doorLocalPositionsPerFloor = new Dictionary<int, List<Vector3>>();

        for (int fi = 0; fi < floors.Count; fi++)
        {
            var fl = (Dictionary<string, object>)floors[fi];
            int floorIdx = Int(fl["floorIndex"]);
            float fy = floorIdx * fh;
            string matName = floorIdx == 0 ? groundMatName : upperMatName;
            string extVariant = matName.IndexOf("Clinker", StringComparison.OrdinalIgnoreCase) >= 0 ? "Clinker" : "Plaster";
            Material extOverrideMat = matName.IndexOf("Concrete", StringComparison.OrdinalIgnoreCase) >= 0 && mats.TryGetValue("Mat_Concrete", out Material cm) ? cm : null;

            var floorNode = CreateChild(structureRoot.transform, $"Floor_{floorIdx}_{Str(fl["code"])}");
            var tiles = ReadStringMatrix((List<object>)fl["tiles"]);
            var rgrid = ReadStringMatrix((List<object>)fl["roomGrid"]);

            var openings = new Dictionary<(int, int, string), string>();
            if (fl.TryGetValue("openings", out object opsObj) && opsObj is List<object> opsList)
            {
                foreach (object o in opsList)
                {
                    var op = (Dictionary<string, object>)o;
                    openings[(Int(op["x"]), Int(op["z"]), Str(op["dir"]))] = Str(op["kind"]);
                }
            }

            lootLocalPositionsPerFloor[floorIdx] = new List<Vector3>();
            doorLocalPositionsPerFloor[floorIdx] = new List<Vector3>();

            // A) Floor slabs, Ceiling slabs, Solid stair-under-block
            for (int z = 0; z < gd; z++)
            {
                for (int x = 0; x < gw; x++)
                {
                    string t = tiles[z][x];
                    string rid = rgrid[z][x];
                    Vector3 cellLocal = new Vector3(ox + (x + 0.5f) * cs, fy, oz + (z + 0.5f) * cs);
                    if (t == "0") continue;

                    if (t == "SOLID")
                    {
                        GameObject solidBlock = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        solidBlock.name = $"SolidUnderStair_{x}_{z}";
                        solidBlock.transform.SetParent(floorNode.transform, false);
                        solidBlock.transform.localPosition = cellLocal + new Vector3(0f, fh * 0.5f, 0f);
                        solidBlock.transform.localScale = new Vector3(cs + 0.04f, fh, cs + 0.04f);
                        solidBlock.GetComponent<MeshRenderer>().sharedMaterial = mats["Mat_Plaster"];
                        MarkStaticModule(solidBlock);
                        moduleCount++;
                    }
                    else if (t != "STAIR_VOID")
                    {
                        if (t == "F" || t == "STAIR_TOP" || (floorIdx == 0 && t.StartsWith("STAIR_RUN", StringComparison.Ordinal)))
                        {
                            GameObject floorObj = SpawnModule($"{ModRoot}/Mod_Floor_2x2.fbx", $"Floor_{x}_{z}", floorNode.transform, cellLocal, Quaternion.identity, mats, addCollider: true);
                            MarkStaticModule(floorObj);
                            moduleCount++;
                        }

                        if (t == "F" && !string.IsNullOrEmpty(rid))
                        {
                            Vector3 worldPos = buildingRoot.transform.TransformPoint(cellLocal + new Vector3(0f, 0.05f, 0f));
                            var key = (floorIdx, rid);
                            if (!roomWalkableWorld.TryGetValue(key, out List<Vector3> list))
                            {
                                list = new List<Vector3>();
                                roomWalkableWorld[key] = list;
                            }
                            list.Add(worldPos);
                        }
                    }

                    bool ceilingOpenForStair = false;
                    if (fi + 1 < floors.Count)
                    {
                        var nextTiles = ReadStringMatrix((List<object>)((Dictionary<string, object>)floors[fi + 1])["tiles"]);
                        if (nextTiles[z][x] == "STAIR_VOID") ceilingOpenForStair = true;
                    }

                    if (!ceilingOpenForStair)
                    {
                        GameObject ceilObj = SpawnModule($"{ModRoot}/Mod_Ceiling_2x2.fbx", $"Ceiling_{x}_{z}", floorNode.transform, cellLocal, Quaternion.identity, mats, addCollider: true);
                        MarkStaticModule(ceilObj);
                        moduleCount++;
                    }
                }
            }

            // B) Exterior & Interior Walls
            for (int z = 0; z < gd; z++)
            {
                for (int x = 0; x < gw; x++)
                {
                    string t = tiles[z][x];
                    if (t == "0") continue;
                    string rid = rgrid[z][x];

                    foreach (var kv in DirInfo)
                    {
                        string dr = kv.Key;
                        int nx = x + kv.Value.dx;
                        int nz = z + kv.Value.dz;
                        bool outside = nx < 0 || nx >= gw || nz < 0 || nz >= gd || tiles[nz][nx] == "0";

                        Vector3 edgeLocal = new Vector3(
                            ox + (x + 0.5f + kv.Value.dx * 0.5f) * cs,
                            fy,
                            oz + (z + 0.5f + kv.Value.dz * 0.5f) * cs);
                        Quaternion edgeRot = Quaternion.Euler(0f, kv.Value.rotY, 0f);

                        if (outside)
                        {
                            openings.TryGetValue((x, z, dr), out string opKind);
                            string fbxPath = PickExteriorWallFbx(extVariant, opKind);
                            GameObject wall = SpawnModule(fbxPath, $"ExtWall_{x}_{z}_{dr}", floorNode.transform, edgeLocal, edgeRot, mats, addCollider: true);
                            if (extOverrideMat != null) ReplaceWallOuterMaterial(wall, "Mat_Plaster", extOverrideMat);
                            MarkStaticModule(wall);
                            moduleCount++;

                            if (opKind == "D_EXT")
                            {
                                SpawnAjarDoorLeaf(floorNode.transform, edgeLocal, edgeRot, mats, openAngleDeg: -82f);
                                doorLocalPositionsPerFloor[floorIdx].Add(edgeLocal);
                            }
                        }
                        else if (dr == "E" || dr == "N")
                        {
                            string nt = tiles[nz][nx];
                            string nrid = rgrid[nz][nx];

                            string opKind = null;
                            if (openings.TryGetValue((x, z, dr), out string opA)) opKind = opA;
                            string opp = dr == "E" ? "W" : "S";
                            if (opKind == null && openings.TryGetValue((nx, nz, opp), out string opB)) opKind = opB;

                            if (opKind == "RAILING")
                            {
                                GameObject rail = SpawnModule($"{ModRoot}/Mod_Railing_2m.fbx", $"Railing_{x}_{z}_{dr}", floorNode.transform, edgeLocal, edgeRot, mats, addCollider: true);
                                MarkStaticModule(rail);
                                moduleCount++;
                                continue;
                            }

                            bool stairVoidBoundary = (t == "STAIR_VOID") != (nt == "STAIR_VOID");
                            bool stairArrival = (t == "STAIR_VOID" && nt == "STAIR_TOP") || (t == "STAIR_TOP" && nt == "STAIR_VOID");
                            bool solidBoundary = (t == "SOLID") != (nt == "SOLID");
                            bool diffRoom = !string.IsNullOrEmpty(rid) && !string.IsNullOrEmpty(nrid) && rid != nrid;
                            if (stairArrival) continue;

                            if (diffRoom || stairVoidBoundary || solidBoundary)
                            {
                                if (opKind == "OPEN") continue;
                                bool isDoor = opKind == "D_INT";
                                string fbxPath = isDoor ? $"{ModRoot}/Mod_Wall_Int_Door_2m.fbx" : $"{ModRoot}/Mod_Wall_Int_2m.fbx";
                                GameObject iwall = SpawnModule(fbxPath, $"IntWall_{x}_{z}_{dr}", floorNode.transform, edgeLocal, edgeRot, mats, addCollider: true);
                                MarkStaticModule(iwall);
                                moduleCount++;

                                if (isDoor)
                                {
                                    doorLocalPositionsPerFloor[floorIdx].Add(edgeLocal);
                                    bool isStairDoor = (floorIdx == 0 && z == 0 && dr == "N");
                                    SpawnAjarDoorLeaf(floorNode.transform, edgeLocal, edgeRot, mats,
                                        openAngleDeg: isStairDoor ? -82f : -78f,
                                        hingeOnOppositeJamb: isStairDoor);
                                }
                            }
                        }
                    }
                }
            }

            // C) 4 Outer Corner Pillars
            Vector3[] corners =
            {
                new Vector3(ox, fy, oz),
                new Vector3(ox + gw * cs, fy, oz),
                new Vector3(ox, fy, oz + gd * cs),
                new Vector3(ox + gw * cs, fy, oz + gd * cs),
            };
            for (int c = 0; c < corners.Length; c++)
            {
                GameObject pillar = SpawnModule($"{ModRoot}/Mod_CornerPillar_{extVariant}.fbx", $"Corner_{c}", floorNode.transform, corners[c], Quaternion.identity, mats, addCollider: false);
                if (extOverrideMat != null) ReplaceWallOuterMaterial(pillar, "Mat_Plaster", extOverrideMat);
                MarkStaticModule(pillar);
                moduleCount++;
            }

            // D) Loot Anchors
            if (fl.TryGetValue("anchors", out object ancObj) && ancObj is List<object> ancList)
            {
                foreach (object a in ancList)
                {
                    var anc = (Dictionary<string, object>)a;
                    string kind = Str(anc["kind"]);
                    if (!kind.StartsWith("LOOT_", StringComparison.Ordinal)) continue;
                    int ax = Int(anc["x"]);
                    int az = Int(anc["z"]);
                    string lbl = anc.TryGetValue("label", out object lo) ? Str(lo) : kind;
                    Vector3 localPos = new Vector3(ox + (ax + 0.5f) * cs, fy, oz + (az + 0.5f) * cs);
                    SpawnLootCrateFromAnchor(lootRoot.transform, kind, lbl, localPos, floorIdx, ref medCrateOrdinal, ref techCrateOrdinal, ref supplyCrateOrdinal);
                    lootLocalPositionsPerFloor[floorIdx].Add(localPos);
                    lootCount++;
                }
            }
        }

        // E) Roof: Pitched Slate Gable Roof OR Flat Roof + Parapets
        float roofY = floors.Count * fh;
        var roofNode = CreateChild(structureRoot.transform, "Roof");
        for (int z = 0; z < gd; z++)
        {
            for (int x = 0; x < gw; x++)
            {
                Vector3 pos = new Vector3(ox + (x + 0.5f) * cs, roofY, oz + (z + 0.5f) * cs);
                GameObject rslab = SpawnModule($"{ModRoot}/Mod_RoofSlab_2x2.fbx", $"Roof_{x}_{z}", roofNode.transform, pos, Quaternion.identity, mats, addCollider: true);
                MarkStaticModule(rslab);
                moduleCount++;
            }
        }

        if (string.Equals(roofStyle, "gable_slate", StringComparison.OrdinalIgnoreCase))
        {
            GameObject gable = SpawnModule(
                $"{LandmarkRoot}/Landmark_GableRoof_Unit.fbx",
                "GableRoof_SlateCap",
                roofNode.transform,
                new Vector3(0f, roofY + 0.14f, 0f),
                Quaternion.identity,
                mats,
                addCollider: false);
            gable.transform.localScale = new Vector3(gw * cs + 0.55f, 2.75f, gd * cs + 0.55f);
            MarkStaticModule(gable);
            moduleCount++;
        }
        else
        {
            for (int x = 0; x < gw; x++)
            {
                MarkStaticModule(SpawnModule($"{ModRoot}/Mod_RoofParapet_2m.fbx", $"Parapet_N_{x}", roofNode.transform, new Vector3(ox + (x + 0.5f) * cs, roofY, oz + gd * cs), Quaternion.Euler(0f, 0f, 0f), mats, false));
                MarkStaticModule(SpawnModule($"{ModRoot}/Mod_RoofParapet_2m.fbx", $"Parapet_S_{x}", roofNode.transform, new Vector3(ox + (x + 0.5f) * cs, roofY, oz), Quaternion.Euler(0f, 180f, 0f), mats, false));
            }
            for (int z = 0; z < gd; z++)
            {
                MarkStaticModule(SpawnModule($"{ModRoot}/Mod_RoofParapet_2m.fbx", $"Parapet_E_{z}", roofNode.transform, new Vector3(ox + gw * cs, roofY, oz + (z + 0.5f) * cs), Quaternion.Euler(0f, 90f, 0f), mats, false));
                MarkStaticModule(SpawnModule($"{ModRoot}/Mod_RoofParapet_2m.fbx", $"Parapet_W_{z}", roofNode.transform, new Vector3(ox, roofY, oz + (z + 0.5f) * cs), Quaternion.Euler(0f, 270f, 0f), mats, false));
            }
        }

        // F) Staircases + Smooth 30.3° Ramp Colliders
        if (data.TryGetValue("stairs", out object stairsObj) && stairsObj is List<object> stairsList)
        {
            foreach (object s in stairsList)
            {
                var st = (Dictionary<string, object>)s;
                var runCells = (List<object>)st["runCells"];
                var firstCell = (List<object>)runCells[0];
                int sx = Int(firstCell[0]);
                int sz = Int(firstCell[1]);
                int fromF = Int(st["fromFloor"]);

                Vector3 stairOrigin = new Vector3(ox + sx * cs, fromF * fh, oz + (sz + 0.5f) * cs);
                GameObject stairVis = SpawnModule($"{ModRoot}/Mod_Stair_Flight_6m.fbx", $"Stair_{Str(st["id"])}", structureRoot.transform, stairOrigin, Quaternion.identity, mats, addCollider: false);
                MarkStaticModule(stairVis);

                float runMeters = runCells.Count * cs;
                float slopeLen = Mathf.Sqrt(runMeters * runMeters + fh * fh) + 0.25f;
                float slopeAngleDeg = Mathf.Atan2(fh, runMeters) * Mathf.Rad2Deg;
                var rampGo = new GameObject($"StairRampCollider_{Str(st["id"])}");
                rampGo.transform.SetParent(structureRoot.transform, false);
                rampGo.transform.localPosition = stairOrigin + new Vector3(runMeters * 0.5f, fh * 0.5f - 0.14f, 0f);
                rampGo.transform.localRotation = Quaternion.Euler(0f, 0f, slopeAngleDeg);
                BoxCollider bc = rampGo.AddComponent<BoxCollider>();
                bc.size = new Vector3(slopeLen, 0.26f, cs - 0.12f);
                MarkStaticModule(rampGo);
            }
        }

        // G) Sector Hero Landmark Overlay
        if (!string.IsNullOrEmpty(heroLandmark) && HeroLandmarkAssetMap.TryGetValue(heroLandmark, out string lmPath) && File.Exists(lmPath))
        {
            GameObject lm = SpawnModule(lmPath, $"Landmark_{heroLandmark}", buildingRoot.transform, Vector3.zero, Quaternion.identity, mats, addCollider: false);
            MarkStaticModule(lm);
        }

        // H) Interior Props (hand-tuned for pilot pharmacy, collision-verified auto-placement for all other 19 buildings!)
        if (string.Equals(buildingId, "building_linden_apotheke", StringComparison.Ordinal))
        {
            PopulatePharmacyInteriorProps(propsRoot.transform, ox, oz, cs, fh, mats);
        }
        else
        {
            PopulateSafeGenericInteriorProps(propsRoot.transform, data, ox, oz, cs, fh, mats, lootLocalPositionsPerFloor, doorLocalPositionsPerFloor);
        }

        // I) Interior Emergency Lights (Forward+ friendly: soft shadows on Main POIs, no-shadow fill on secondary POIs)
        Light beacon = CreateInteriorEmergencyLight(
            lightsRoot.transform,
            $"Light_{buildingId}_EG",
            new Vector3(-1.5f, 3.15f, 1.0f),
            isMainPoi ? new Color(1.0f, 0.78f, 0.52f) : new Color(0.95f, 0.80f, 0.58f),
            isMainPoi ? 2.4f : 1.7f,
            9.5f,
            castShadows: isMainPoi);

        if (floors.Count > 1)
        {
            CreateInteriorEmergencyLight(
                lightsRoot.transform,
                $"Light_{buildingId}_OG",
                new Vector3(1.5f, fh + 3.15f, -1.0f),
                new Color(0.76f, 0.88f, 1.0f),
                1.8f,
                9.0f,
                castShadows: false);
        }

        // J) Dynamic Room-Based Enemy Spawn Zone
        ConfigureDynamicEnemySpawnZone(buildingRoot, data, roomWalkableWorld, enemyIdBase);

        return (moduleCount, lootCount, isMainPoi ? beacon : null);
    }

    private static void PopulateSafeGenericInteriorProps(
        Transform propsRoot,
        Dictionary<string, object> data,
        float ox,
        float oz,
        float cs,
        float fh,
        Dictionary<string, Material> mats,
        Dictionary<int, List<Vector3>> lootPositions,
        Dictionary<int, List<Vector3>> doorPositions)
    {
        int gw = Int(data["gridWidth"]);
        int gd = Int(data["gridDepth"]);
        var roomsMeta = (Dictionary<string, object>)data["rooms"];
        var floors = (List<object>)data["floors"];

        int placed = 0;
        for (int fi = 0; fi < floors.Count; fi++)
        {
            var fl = (Dictionary<string, object>)floors[fi];
            int floorIdx = Int(fl["floorIndex"]);
            float fy = floorIdx * fh;
            var tiles = ReadStringMatrix((List<object>)fl["tiles"]);
            var rgrid = ReadStringMatrix((List<object>)fl["roomGrid"]);

            List<Vector3> loots = lootPositions.TryGetValue(floorIdx, out var lp) ? lp : new List<Vector3>();
            List<Vector3> doors = doorPositions.TryGetValue(floorIdx, out var dp) ? dp : new List<Vector3>();

            // Place up to 1 neat prop per room on a safe clear cell away from loot, doors & stairs
            var propPlacedInRoom = new HashSet<string>();
            for (int z = 1; z < gd; z++)
            {
                for (int x = 0; x < gw; x++)
                {
                    if (tiles[z][x] != "F") continue;
                    string rid = rgrid[z][x];
                    if (string.IsNullOrEmpty(rid) || rid == "stairwell" || rid == "corridor" || rid == "school_hall") continue;
                    if (propPlacedInRoom.Contains(rid)) continue;

                    Vector3 cand = new Vector3(ox + (x + 0.5f) * cs, fy, oz + (z + 0.5f) * cs);
                    bool blocked = false;
                    foreach (Vector3 lpPos in loots)
                    {
                        if (Vector3.Distance(cand, lpPos) < 2.2f) { blocked = true; break; }
                    }
                    if (!blocked)
                    {
                        foreach (Vector3 dpPos in doors)
                        {
                            if (Vector3.Distance(cand, dpPos) < 1.95f) { blocked = true; break; }
                        }
                    }
                    if (blocked) continue;

                    string rtype = roomsMeta.TryGetValue(rid, out object rmObj) && rmObj is Dictionary<string, object> rm
                        ? Str(rm["roomType"])
                        : rid;

                    string propFbx = PickPropForRoomType(rtype);
                    float yaw = ((x + z) % 2 == 0) ? 0f : 90f;
                    GameObject prop = SpawnModule(propFbx, $"Prop_{floorIdx}_{rid}_{placed}", propsRoot, cand, Quaternion.Euler(0f, yaw, 0f), mats, addCollider: true);
                    MarkStaticModule(prop);
                    propPlacedInRoom.Add(rid);
                    placed++;
                }
            }
        }
    }

    private static string PickPropForRoomType(string roomType)
    {
        if (roomType.Contains("clinic") || roomType.Contains("triage")) return $"{PropRoot}/Prop_ExamTable.fbx";
        if (roomType.Contains("pharmacy") || roomType.Contains("med")) return $"{PropRoot}/Prop_MedShelf_2m.fbx";
        if (roomType.Contains("market") || roomType.Contains("bakery") || roomType.Contains("shop") || roomType.Contains("counter")) return $"{PropRoot}/Prop_PharmacyCounter_2m.fbx";
        if (roomType.Contains("storage") || roomType.Contains("stock") || roomType.Contains("parts") || roomType.Contains("garage") || roomType.Contains("workshop") || roomType.Contains("armory") || roomType.Contains("electrical"))
            return $"{PropRoot}/Prop_StorageRack.fbx";
        return $"{PropRoot}/Prop_OfficeDesk.fbx";
    }

    private struct PlacedParcel
    {
        public Vector2 HouseCenter;
        public Vector2 RoadEdgePoint;
        public Vector2 RoadDir;
        public Vector2 ToHouse;
        public float RoadYaw;
        public float DriveSide;
        public bool HasDriveway;
    }

    private static int PopulateWorldV2Environment(
        Transform dressingRoot,
        Dictionary<string, object> world,
        Terrain terrain,
        List<(string kind, float width, List<Vector2> pts)> roads,
        List<(float cx, float cz, float hw, float hd)> poiRects,
        Dictionary<string, Material> mats,
        int seed,
        List<Light> outStreetLights,
        List<(Vector2 a, Vector2 b, float halfWidth)> outDrivewayPaints)
    {
        var rng = new System.Random(seed ^ 0x5E7D2E55);
        float worldSize = Num(world["worldSizeMeters"]);
        string sectorId = Str(world["sectorId"]);
        bool isAltstadt = string.Equals(sectorId, "sector_02_altstadt", StringComparison.OrdinalIgnoreCase);
        int count = 0;

        // Read optional v2 worldDetails config (defaults enabled so every map gets Pipeline v2 richness!)
        bool curbsEnabled = true;
        float curbHeight = 0.13f;
        float curbWidth = 0.28f;
        float drivewayChance = isAltstadt ? 0.78f : 0.88f;
        float drivewayCarChance = isAltstadt ? 0.58f : 0.68f;
        float streetCarDensity = isAltstadt ? 0.30f : 0.34f;
        float streetTreeSpacing = isAltstadt ? 28f : 26f;
        int woodlandTreeTarget = isAltstadt ? 480 : 520;
        int bushClusterTarget = isAltstadt ? 260 : 280;

        if (world.TryGetValue("worldDetails", out object wdObj) && wdObj is Dictionary<string, object> wd)
        {
            if (wd.TryGetValue("curbs", out object cObj) && cObj is Dictionary<string, object> cCfg)
            {
                if (cCfg.TryGetValue("enabled", out object e)) curbsEnabled = Convert.ToBoolean(e, CultureInfo.InvariantCulture);
                if (cCfg.TryGetValue("heightMeters", out object h)) curbHeight = Num(h);
                if (cCfg.TryGetValue("widthMeters", out object w)) curbWidth = Num(w);
            }
            if (wd.TryGetValue("parcels", out object pObj) && pObj is Dictionary<string, object> pCfg)
            {
                if (pCfg.TryGetValue("drivewayChance", out object dc)) drivewayChance = Num(dc);
                if (pCfg.TryGetValue("drivewayCarChance", out object dcc)) drivewayCarChance = Num(dcc);
                if (pCfg.TryGetValue("streetParkedCarDensity", out object scd)) streetCarDensity = Num(scd);
            }
            if (wd.TryGetValue("vegetation", out object vObj) && vObj is Dictionary<string, object> vCfg)
            {
                if (vCfg.TryGetValue("streetTreeSpacingMeters", out object sts)) streetTreeSpacing = Num(sts);
                if (vCfg.TryGetValue("woodlandTreeTarget", out object wtt)) woodlandTreeTarget = Int(wtt);
                if (vCfg.TryGetValue("bushClusterTarget", out object bct)) bushClusterTarget = Int(bct);
            }
        }

        // Spatial registries for strict 0-clipping guarantees
        var occupiedStructures = new List<(Vector2 pos, float radius)>();
        var blockedSpecialZones = new List<(Vector2 pos, float radius)>();
        var drivewayCutouts = new List<(Vector2 pos, float radius)>();
        var placedVehicles = new List<Vector2>();
        var placedTrees = new List<Vector2>();
        var placedParcels = new List<PlacedParcel>();

        // Register all POIs as structures (extra safety against tree roof clipping!)
        foreach (var r in poiRects)
        {
            occupiedStructures.Add((new Vector2(r.cx, r.cz), Mathf.Max(r.hw, r.hd) + 1.5f));
        }
        foreach (object o in (List<object>)world["playerSpawns"])
        {
            var p = (List<object>)((Dictionary<string, object>)o)["position"];
            blockedSpecialZones.Add((new Vector2(Num(p[0]), Num(p[1])), 16f));
        }
        foreach (object o in (List<object>)world["exfils"])
        {
            var p = (List<object>)((Dictionary<string, object>)o)["position"];
            blockedSpecialZones.Add((new Vector2(Num(p[0]), Num(p[1])), 16f));
        }

        // Parse districts & dressingZones for theme-aware block infill
        var districts = new List<(string id, string theme, Vector2 center, float radius)>();
        if (world.TryGetValue("districts", out object distObj) && distObj is List<object> distList)
        {
            foreach (object o in distList)
            {
                var d = (Dictionary<string, object>)o;
                var c = (List<object>)d["center"];
                districts.Add((Str(d["id"]), Str(d["theme"]), new Vector2(Num(c[0]), Num(c[1])), Num(d["radiusMeters"])));
            }
        }
        var dressingZones = new List<(string kind, Vector2 center, float radius, float density)>();
        if (world.TryGetValue("dressingZones", out object dzObj) && dzObj is List<object> dzList)
        {
            foreach (object o in dzList)
            {
                var dz = (Dictionary<string, object>)o;
                var c = (List<object>)dz["center"];
                string kind = Str(dz["kind"]);
                Vector2 center = new Vector2(Num(c[0]), Num(c[1]));
                float rad = Num(dz["radiusMeters"]);
                float dens = dz.TryGetValue("density", out object dObj) ? Num(dObj) : 0.75f;
                dressingZones.Add((kind, center, rad, dens));
                if (kind == "market_stalls")
                {
                    blockedSpecialZones.Add((center, rad + 4f));
                }
            }
        }

        // Local spatial helpers
        float MinDistToAnyRoadEdge(float x, float z, out float centerDist)
        {
            float bestEdge = 1e9f;
            centerDist = 1e9f;
            Vector2 pt = new Vector2(x, z);
            foreach (var rd in roads)
            {
                float hw = rd.width * 0.5f;
                for (int i = 0; i < rd.pts.Count - 1; i++)
                {
                    float d = DistToSegment2D(pt, rd.pts[i], rd.pts[i + 1]);
                    if (d < centerDist) centerDist = d;
                    float ed = d - hw;
                    if (ed < bestEdge) bestEdge = ed;
                }
            }
            return bestEdge;
        }

        bool IsClearOfRoadsAndPois(float x, float z, float roadPad, float poiPad)
        {
            if (x < 10f || x > worldSize - 10f || z < 10f || z > worldSize - 10f) return false;
            foreach (var r in poiRects)
            {
                if (Mathf.Abs(x - r.cx) < r.hw + poiPad && Mathf.Abs(z - r.cz) < r.hd + poiPad) return false;
            }
            float edgeDist = MinDistToAnyRoadEdge(x, z, out _);
            return edgeDist >= roadPad;
        }

        bool IsClearOfSpecialZones(float x, float z, float extraPad = 0f)
        {
            Vector2 pt = new Vector2(x, z);
            foreach (var zne in blockedSpecialZones)
            {
                if (Vector2.Distance(pt, zne.pos) < zne.radius + extraPad) return false;
            }
            return true;
        }

        bool IsClearOfAllStructures(float x, float z, float pad)
        {
            Vector2 pt = new Vector2(x, z);
            foreach (var r in poiRects)
            {
                if (Mathf.Abs(x - r.cx) < r.hw + pad && Mathf.Abs(z - r.cz) < r.hd + pad) return false;
            }
            foreach (var s in occupiedStructures)
            {
                if (Vector2.Distance(pt, s.pos) < s.radius + pad) return false;
            }
            return true;
        }

        bool IsNearOtherRoadIntersection(Vector2 pt, int selfRoadIdx, float pad)
        {
            for (int ri = 0; ri < roads.Count; ri++)
            {
                if (ri == selfRoadIdx) continue;
                var other = roads[ri];
                float hw = other.width * 0.5f + pad;
                for (int j = 0; j < other.pts.Count - 1; j++)
                {
                    if (DistToSegment2D(pt, other.pts[j], other.pts[j + 1]) < hw) return true;
                }
            }
            return false;
        }

        Quaternion AlignToTerrainSlope(float x, float z, float yawDeg, float maxTiltDeg = 18f)
        {
            Vector3 n = terrain.terrainData.GetInterpolatedNormal(
                Mathf.Clamp01(x / worldSize),
                Mathf.Clamp01(z / worldSize));
            Quaternion tilt = Quaternion.FromToRotation(Vector3.up, n);
            tilt.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > maxTiltDeg) tilt = Quaternion.AngleAxis(maxTiltDeg, axis);
            return tilt * Quaternion.Euler(0f, yawDeg, 0f);
        }

        string[] vehicleModels =
        {
            $"{V2ModelRoot}/Prop_Car_Sedan_Silver.fbx",
            $"{V2ModelRoot}/Prop_Car_Wagon_Olive.fbx",
            $"{EnvModelRoot}/Prop_AbandonedCar.fbx",
            $"{V2ModelRoot}/Prop_Van_Delivery_White.fbx",
        };

        string[] treeModels =
        {
            $"{V2ModelRoot}/Prop_Tree_AutumnOak_V2.fbx",
            $"{V2ModelRoot}/Prop_Tree_Birch_V2.fbx",
            $"{V2ModelRoot}/Prop_Tree_Spruce_V2.fbx",
            $"{V2ModelRoot}/Prop_Tree_BareAutumn_V2.fbx",
        };

        string PickTreeForTheme(string theme, bool allowBare)
        {
            double r = rng.NextDouble();
            if (theme.Contains("park") || theme.Contains("forest") || theme.Contains("wall"))
            {
                if (r < 0.36) return treeModels[0];
                if (r < 0.62) return treeModels[1];
                if (r < 0.88) return treeModels[2];
                return allowBare ? treeModels[3] : treeModels[0];
            }
            if (r < 0.44) return treeModels[0];
            if (r < 0.74) return treeModels[1];
            if (r < 0.90) return treeModels[2];
            return allowBare ? treeModels[3] : treeModels[1];
        }

        string[] fenceModels =
        {
            $"{V2ModelRoot}/Prop_Fence_WoodPicket_4m.fbx",
            $"{V2ModelRoot}/Prop_Hedge_Trimmed_4m.fbx",
            $"{V2ModelRoot}/Prop_Wall_GardenLow_4m.fbx",
            $"{V2ModelRoot}/Prop_Fence_MetalMesh_4m.fbx",
        };

        // Helper: spawn a slope-safe tree with a slim trunk collider and guaranteed 0 roof clipping
        bool TrySpawnTree(Transform parent, string namePrefix, float tx, float tz, string fbx, float minScale, float maxScale, float minTreeDist)
        {
            if (tx < 8f || tx > worldSize - 8f || tz < 8f || tz > worldSize - 8f) return false;
            if (!IsClearOfAllStructures(tx, tz, 5.2f)) return false;
            if (!IsClearOfSpecialZones(tx, tz, 2.5f)) return false;
            Vector2 pt = new Vector2(tx, tz);
            foreach (Vector2 ot in placedTrees)
            {
                if (Vector2.Distance(pt, ot) < minTreeDist) return false;
            }
            foreach (var dc in drivewayCutouts)
            {
                if (Vector2.Distance(pt, dc.pos) < dc.radius + 2.2f) return false;
            }

            float ty = terrain.SampleHeight(new Vector3(tx, 0f, tz));
            GameObject tree = SpawnModule(fbx, $"{namePrefix}_{count}", parent, new Vector3(tx, ty, tz), Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f), mats, addCollider: false);
            float sc = minScale + (float)(rng.NextDouble() * (maxScale - minScale));
            tree.transform.localScale = Vector3.one * sc;
            // Slim trunk collider only (NavMesh walks smoothly around trunk & under canopy!)
            CapsuleCollider trunkCol = tree.AddComponent<CapsuleCollider>();
            trunkCol.center = new Vector3(0f, 1.5f, 0f);
            trunkCol.radius = 0.30f;
            trunkCol.height = 3.0f;
            MarkStaticModule(tree);
            placedTrees.Add(pt);
            count++;
            return true;
        }

        // Helper: spawn a 4m fence/hedge/wall segment smoothly pitched to follow hill terrain between its endpoints
        bool TrySpawnFenceSegment(Transform parent, string namePrefix, Vector2 mid, Vector2 alongDir, string fbx, bool addCollider = true)
        {
            if (mid.x < 10f || mid.x > worldSize - 10f || mid.y < 10f || mid.y > worldSize - 10f) return false;
            if (!IsClearOfSpecialZones(mid.x, mid.y, 1.0f)) return false;
            if (!IsClearOfPoisOnly(mid.x, mid.y, poiRects, 2.2f)) return false;
            foreach (var dc in drivewayCutouts)
            {
                if (Vector2.Distance(mid, dc.pos) < dc.radius + 1.4f) return false;
            }
            if (MinDistToAnyRoadEdge(mid.x, mid.y, out _) < 1.8f) return false;

            Vector2 pA = mid - alongDir * 1.9f;
            Vector2 pB = mid + alongDir * 1.9f;
            float yA = terrain.SampleHeight(new Vector3(pA.x, 0f, pA.y));
            float yB = terrain.SampleHeight(new Vector3(pB.x, 0f, pB.y));
            float yMid = terrain.SampleHeight(new Vector3(mid.x, 0f, mid.y));
            float yaw = Mathf.Atan2(alongDir.x, alongDir.y) * Mathf.Rad2Deg + 90f;
            float slopePitch = Mathf.Clamp(Mathf.Atan2(yB - yA, 3.8f) * Mathf.Rad2Deg, -18f, 18f);

            GameObject seg = SpawnModule(fbx, $"{namePrefix}_{count}", parent, new Vector3(mid.x, yMid - 0.04f, mid.y), Quaternion.Euler(0f, yaw, slopePitch), mats, addCollider: addCollider);
            MarkStaticModule(seg);
            count++;
            return true;
        }

        // Helper: attach a concrete slope foundation plinth under filler houses so NO corner ever floats on hills
        void AttachSlopeFoundationPlinth(GameObject house, float width, float depth, Material plinthMat)
        {
            GameObject plinth = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plinth.name = "FoundationPlinth_SlopeSkirt";
            plinth.transform.SetParent(house.transform, false);
            plinth.transform.localPosition = new Vector3(0f, -1.25f, 0f);
            plinth.transform.localScale = new Vector3(width, 2.75f, depth);
            plinth.GetComponent<MeshRenderer>().sharedMaterial = plinthMat;
            MarkStaticModule(plinth);
        }

        Transform parcelsNode = CreateChild(dressingRoot, "NeighborhoodParcels").transform;
        Transform streetNode = CreateChild(dressingRoot, "StreetsAndVehicles").transform;
        Transform foliageNode = CreateChild(dressingRoot, "FoliageAndWoodlands").transform;
        Transform barricadeNode = CreateChild(dressingRoot, "BarricadesAndLandmarks").transform;
        Transform infillNode = CreateChild(dressingRoot, "BlockInfill").transform;

        // =========================================================================
        // A) RESIDENTIAL & TOWN PARCELS (Houses + Slope Plinths + Driveways + Logical Cars + Fences/Hedges + Backyards!)
        // =========================================================================
        string[] houseModels = isAltstadt
            ? new[] { $"{EnvModelRoot}/Env_Rowhouse_West.fbx", $"{EnvModelRoot}/Env_BackdropHouse.fbx", $"{EnvModelRoot}/Env_House_SE.fbx" }
            : new[] { $"{EnvModelRoot}/Env_House_SE.fbx", $"{EnvModelRoot}/Env_Rowhouse_West.fbx", $"{EnvModelRoot}/Env_BackdropHouse.fbx", $"{EnvModelRoot}/Env_Garage_NW.fbx" };

        float houseSpacing = isAltstadt ? 22f : 26f;
        float setbackExtra = isAltstadt ? 10.5f : 13.5f;

        for (int ri = 0; ri < roads.Count; ri++)
        {
            var rd = roads[ri];
            if (rd.kind != "main_road" && rd.kind != "side_street") continue;

            for (int i = 0; i < rd.pts.Count - 1; i++)
            {
                Vector2 a = rd.pts[i];
                Vector2 b = rd.pts[i + 1];
                float len = Vector2.Distance(a, b);
                if (len < 24f) continue;
                Vector2 dir = (b - a) / len;
                Vector2 perp = new Vector2(-dir.y, dir.x);
                float roadYaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;

                for (float d = 18f; d < len - 18f; d += houseSpacing)
                {
                    for (int sideSign = -1; sideSign <= 1; sideSign += 2)
                    {
                        Vector2 toHouse = perp * sideSign;
                        Vector2 roadEdgePt = a + dir * d + toHouse * (rd.width * 0.5f);
                        if (IsNearOtherRoadIntersection(roadEdgePt, ri, 9.0f)) continue;

                        Vector2 cand = a + dir * d + toHouse * (rd.width * 0.5f + setbackExtra);
                        if (!IsClearOfRoadsAndPois(cand.x, cand.y, roadPad: 7.5f, poiPad: 11.5f)) continue;
                        if (!IsClearOfSpecialZones(cand.x, cand.y, 4.5f)) continue;
                        if (!IsClearOfAllStructures(cand.x, cand.y, isAltstadt ? 8.2f : 9.8f)) continue;

                        float hy = terrain.SampleHeight(new Vector3(cand.x, 0f, cand.y)) - 0.08f;
                        string modelPath = houseModels[rng.Next(houseModels.Length)];
                        float houseYaw = roadYaw + (sideSign > 0 ? 90f : -90f);

                        GameObject house = SpawnModule(modelPath, $"ParcelHouse_{placedParcels.Count:00}", parcelsNode, new Vector3(cand.x, hy, cand.y), Quaternion.Euler(0f, houseYaw, 0f), mats, addCollider: true);
                        float scaleVar = 0.90f + (float)(rng.NextDouble() * 0.16);
                        house.transform.localScale = new Vector3(scaleVar, 0.95f + (float)(rng.NextDouble() * 0.16), scaleVar);
                        AttachSlopeFoundationPlinth(house, 10.6f, 8.6f, mats["Mat_Concrete"]);
                        MarkStaticModule(house);
                        occupiedStructures.Add((cand, 7.6f));
                        count++;

                        // Choose parcel driveway side (+1 or -1 along street)
                        float driveSide = (rng.NextDouble() < 0.5) ? 1f : -1f;
                        bool hasDriveway = rng.NextDouble() < drivewayChance;
                        Vector2 driveStart = roadEdgePt + dir * (driveSide * 6.2f);
                        Vector2 driveEnd = cand + dir * (driveSide * 6.2f) + toHouse * 2.2f;

                        if (hasDriveway && IsClearOfPoisOnly(driveEnd.x, driveEnd.y, poiRects, 2.5f))
                        {
                            // Record curb cutout + Terrain splatmap driveway paint!
                            drivewayCutouts.Add((driveStart, 2.8f));
                            outDrivewayPaints.Add((driveStart - toHouse * 0.4f, driveEnd, 1.95f));

                            // Optional Carport over rear half of driveway (in suburban Map01)
                            Vector2 carSpot = Vector2.Lerp(driveStart + toHouse * 2.4f, driveEnd, 0.56f);
                            float carYaw = Mathf.Atan2(toHouse.x, toHouse.y) * Mathf.Rad2Deg + (rng.NextDouble() < 0.5 ? 0f : 180f);

                            if (!isAltstadt && rng.NextDouble() < 0.34 && IsClearOfAllStructures(carSpot.x, carSpot.y, 1.5f))
                            {
                                float cpy = terrain.SampleHeight(new Vector3(carSpot.x, 0f, carSpot.y));
                                GameObject cp = SpawnModule($"{V2ModelRoot}/Prop_Carport.fbx", $"Carport_{count}", parcelsNode, new Vector3(carSpot.x, cpy, carSpot.y), Quaternion.Euler(0f, Mathf.Atan2(toHouse.x, toHouse.y) * Mathf.Rad2Deg, 0f), mats, addCollider: false);
                                MarkStaticModule(cp);
                                count++;
                            }

                            // Logically parked car inside the driveway!
                            if (rng.NextDouble() < drivewayCarChance && IsClearOfSpecialZones(carSpot.x, carSpot.y, 2f))
                            {
                                bool carClear = true;
                                foreach (Vector2 ov in placedVehicles)
                                {
                                    if (Vector2.Distance(carSpot, ov) < 5.5f) { carClear = false; break; }
                                }
                                if (carClear)
                                {
                                    float cy = terrain.SampleHeight(new Vector3(carSpot.x, 0f, carSpot.y));
                                    float jitter = (float)(rng.NextDouble() * 8.0 - 4.0);
                                    string carFbx = vehicleModels[rng.Next(vehicleModels.Length)];
                                    GameObject car = SpawnModule(carFbx, $"DrivewayCar_{count}", streetNode, new Vector3(carSpot.x, cy, carSpot.y), AlignToTerrainSlope(carSpot.x, carSpot.y, carYaw + jitter), mats, addCollider: true);
                                    MarkStaticModule(car);
                                    placedVehicles.Add(carSpot);
                                    count++;
                                }
                            }

                            // German Mülltonne (wheelie bin) parked neatly beside driveway entrance!
                            Vector2 binPt = driveStart + toHouse * 3.1f - dir * (driveSide * 2.1f);
                            if (IsClearOfPoisOnly(binPt.x, binPt.y, poiRects, 2f))
                            {
                                float by = terrain.SampleHeight(new Vector3(binPt.x, 0f, binPt.y));
                                GameObject bin = SpawnModule($"{EnvModelRoot}/Prop_GarbageBin_DE.fbx", $"Muelltonne_{count}", parcelsNode, new Vector3(binPt.x, by, binPt.y), Quaternion.Euler(0f, houseYaw, 0f), mats, addCollider: false);
                                MarkStaticModule(bin);
                                count++;
                            }
                        }

                        // Front Yard Fence / Hedge / Low Wall along sidewalk border (with openings at driveway & walkway!)
                        string parcelFence = isAltstadt
                            ? fenceModels[rng.NextDouble() < 0.55 ? 2 : (rng.NextDouble() < 0.5 ? 1 : 0)]
                            : fenceModels[rng.Next(fenceModels.Length)];
                        Vector2 fenceLineCenter = roadEdgePt + toHouse * 2.85f;
                        float[] frontOffsets = { -8.0f, -4.0f, 0.0f, 4.0f, 8.0f };
                        foreach (float off in frontOffsets)
                        {
                            // Keep front walkway (~0m) & driveway (~±6.2m) clearly open!
                            if (Mathf.Abs(off) < 1.8f) continue;
                            if (hasDriveway && Mathf.Abs(off - driveSide * 6.2f) < 2.8f) continue;
                            Vector2 segPos = fenceLineCenter + dir * off;
                            TrySpawnFenceSegment(parcelsNode, "FrontFence", segPos, dir, parcelFence, addCollider: true);
                        }

                        // Side & Rear Garden Fencing + Backyard Props (Shed, Raised Bed, Woodpile, Bushes, Yard Tree)
                        string rearFence = rng.NextDouble() < 0.55 ? $"{V2ModelRoot}/Prop_Hedge_Trimmed_4m.fbx" : $"{V2ModelRoot}/Prop_Fence_WoodPicket_4m.fbx";
                        float sideOff = -driveSide * 8.6f;
                        for (int s = 0; s < 3; s++)
                        {
                            Vector2 sideSeg = fenceLineCenter + dir * sideOff + toHouse * (3.2f + s * 4.2f);
                            TrySpawnFenceSegment(parcelsNode, "SideFence", sideSeg, toHouse, rearFence, addCollider: true);
                        }

                        Vector2 backyardCenter = cand + toHouse * 9.5f;
                        if (IsClearOfRoadsAndPois(backyardCenter.x, backyardCenter.y, 4.5f, 5.0f) && IsClearOfSpecialZones(backyardCenter.x, backyardCenter.y, 2f))
                        {
                            // Rear boundary hedge/fence
                            for (float roff = -4.2f; roff <= 4.3f; roff += 4.2f)
                            {
                                TrySpawnFenceSegment(parcelsNode, "BackFence", backyardCenter + toHouse * 5.2f + dir * roff, dir, rearFence, addCollider: true);
                            }

                            // Garden Shed OR Raised Garden Bed OR Picnic Table / Woodpile
                            double gRoll = rng.NextDouble();
                            if (gRoll < 0.45 && IsClearOfAllStructures(backyardCenter.x, backyardCenter.y, 3.2f))
                            {
                                float sy = terrain.SampleHeight(new Vector3(backyardCenter.x, 0f, backyardCenter.y));
                                GameObject shed = SpawnModule($"{V2ModelRoot}/Prop_GardenShed.fbx", $"GardenShed_{count}", parcelsNode, new Vector3(backyardCenter.x, sy, backyardCenter.y), Quaternion.Euler(0f, houseYaw + 180f, 0f), mats, addCollider: true);
                                MarkStaticModule(shed);
                                occupiedStructures.Add((backyardCenter, 3.2f));
                                count++;
                            }
                            else
                            {
                                float gy = terrain.SampleHeight(new Vector3(backyardCenter.x, 0f, backyardCenter.y));
                                string gProp = gRoll < 0.72 ? $"{V2ModelRoot}/Prop_RaisedGardenBed.fbx" : (gRoll < 0.88 ? $"{V2ModelRoot}/Prop_PicnicTable.fbx" : $"{V2ModelRoot}/Prop_Woodpile.fbx");
                                GameObject gp = SpawnModule(gProp, $"GardenProp_{count}", parcelsNode, new Vector3(backyardCenter.x, gy, backyardCenter.y), AlignToTerrainSlope(backyardCenter.x, backyardCenter.y, houseYaw, 12f), mats, addCollider: true);
                                MarkStaticModule(gp);
                                count++;
                            }

                            // Garden bush cluster + backyard tree (strictly outside house radius!)
                            Vector2 bushPt = backyardCenter + dir * (driveSide * 3.8f) - toHouse * 1.5f;
                            if (IsClearOfRoadsAndPois(bushPt.x, bushPt.y, 3.0f, 3.0f))
                            {
                                float by = terrain.SampleHeight(new Vector3(bushPt.x, 0f, bushPt.y));
                                GameObject bush = SpawnModule($"{V2ModelRoot}/Prop_Bush_AutumnCluster.fbx", $"GardenBush_{count}", foliageNode, new Vector3(bushPt.x, by, bushPt.y), Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f), mats, addCollider: false);
                                bush.transform.localScale = Vector3.one * (0.85f + (float)(rng.NextDouble() * 0.45));
                                MarkStaticModule(bush);
                                count++;
                            }

                            Vector2 treePt = backyardCenter - dir * (driveSide * 4.5f) + toHouse * 2.5f;
                            TrySpawnTree(foliageNode, "GardenTree", treePt.x, treePt.y, PickTreeForTheme("residential", allowBare: false), 0.72f, 1.05f, 6.5f);
                        }

                        placedParcels.Add(new PlacedParcel
                        {
                            HouseCenter = cand,
                            RoadEdgePoint = roadEdgePt,
                            RoadDir = dir,
                            ToHouse = toHouse,
                            RoadYaw = roadYaw,
                            DriveSide = driveSide,
                            HasDriveway = hasDriveway,
                        });
                    }
                }
            }
        }

        // =========================================================================
        // B) 3D TERRAIN-CONFORMING CURBS (BORDSTEINE) WITH INTERSECTION, PLAZA & DRIVEWAY CUTOUTS
        // =========================================================================
        if (curbsEnabled)
        {
            count += BuildCurbsMeshForRoads(streetNode, roads, terrain, poiRects, drivewayCutouts, blockedSpecialZones, curbHeight, curbWidth, mats["Mat_CurbGranite"]);
        }

        // =========================================================================
        // C) STREET LAMPS, ALLEE-BÄUME (STREET TREES), LOGICAL PARALLEL-PARKED CARS & SIDEWALK PROPS
        // =========================================================================
        int lampLightBudget = 16;
        for (int ri = 0; ri < roads.Count; ri++)
        {
            var rd = roads[ri];
            if (rd.kind != "main_road" && rd.kind != "side_street") continue;
            float spacing = rd.kind == "main_road" ? 40f : 56f;
            float lampOffset = rd.width * 0.5f + 1.85f;

            for (int i = 0; i < rd.pts.Count - 1; i++)
            {
                Vector2 a = rd.pts[i];
                Vector2 b = rd.pts[i + 1];
                float len = Vector2.Distance(a, b);
                if (len < 20f) continue;
                Vector2 dir = (b - a) / len;
                Vector2 perp = new Vector2(-dir.y, dir.x);
                float angleDeg = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;

                // Street sign near intersection start/end
                Vector2 signPt = a + dir * 10.5f + perp * (rd.width * 0.5f + 1.15f);
                if (IsClearOfPoisOnly(signPt.x, signPt.y, poiRects, 2.0f) && IsClearOfSpecialZones(signPt.x, signPt.y, 1.5f))
                {
                    float sy = terrain.SampleHeight(new Vector3(signPt.x, 0f, signPt.y));
                    GameObject sign = SpawnModule($"{V2ModelRoot}/Prop_StreetSign_DE.fbx", $"StreetSign_{count}", streetNode, new Vector3(signPt.x, sy, signPt.y), Quaternion.Euler(0f, angleDeg, 0f), mats, addCollider: false);
                    MarkStaticModule(sign);
                    count++;
                }

                // Lamps, sidewalk details & logical parallel-parked cars
                for (float d = 16f; d < len - 14f; d += spacing)
                {
                    float side = (count % 2 == 0) ? 1f : -1f;
                    Vector2 p = a + dir * d + perp * (side * lampOffset);
                    if (!IsNearOtherRoadIntersection(p, ri, 5.0f) && IsClearOfPoisOnly(p.x, p.y, poiRects, 2.2f))
                    {
                        float y = terrain.SampleHeight(new Vector3(p.x, 0f, p.y));
                        GameObject lamp = SpawnModule($"{EnvModelRoot}/Prop_StreetLamp.fbx", $"Lamp_{count}", streetNode, new Vector3(p.x, y, p.y), Quaternion.Euler(0f, angleDeg + (side > 0 ? 90f : -90f), 0f), mats, addCollider: false);
                        MarkStaticModule(lamp);
                        count++;

                        if (rd.kind == "main_road" && outStreetLights.Count < lampLightBudget)
                        {
                            var lgo = new GameObject($"StreetSpot_{outStreetLights.Count}");
                            lgo.transform.SetParent(lamp.transform, false);
                            lgo.transform.localPosition = new Vector3(0f, 5.2f, 0f);
                            lgo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                            Light sl = lgo.AddComponent<Light>();
                            sl.type = LightType.Spot;
                            sl.color = ZseArtPalette.StreetLampWarm;
                            sl.intensity = 14f;
                            sl.range = 16f;
                            sl.spotAngle = 86f;
                            sl.shadows = LightShadows.None;
                            outStreetLights.Add(sl);
                        }
                    }

                    // Sidewalk micro-detail (ParkBench, UtilityBox Stromkasten, PlanterBox, Mülltonne)
                    Vector2 detailPt = a + dir * (d + 11f) - perp * (side * (rd.width * 0.5f + 1.55f));
                    bool clearCutout = true;
                    foreach (var dc in drivewayCutouts)
                    {
                        if (Vector2.Distance(detailPt, dc.pos) < dc.radius + 1.6f) { clearCutout = false; break; }
                    }
                    if (clearCutout && !IsNearOtherRoadIntersection(detailPt, ri, 6.5f) && IsClearOfPoisOnly(detailPt.x, detailPt.y, poiRects, 2.5f) && IsClearOfSpecialZones(detailPt.x, detailPt.y, 2f))
                    {
                        float dy = terrain.SampleHeight(new Vector3(detailPt.x, 0f, detailPt.y));
                        double dRoll = rng.NextDouble();
                        string propPath = dRoll < 0.34 ? $"{V2ModelRoot}/Prop_ParkBench.fbx"
                            : dRoll < 0.60 ? $"{V2ModelRoot}/Prop_UtilityBox_DE.fbx"
                            : dRoll < 0.82 ? $"{V2ModelRoot}/Prop_PlanterBox.fbx"
                            : $"{EnvModelRoot}/Prop_GarbageBin_DE.fbx";
                        GameObject dp = SpawnModule(propPath, $"StreetProp_{count}", streetNode, new Vector3(detailPt.x, dy, detailPt.y), Quaternion.Euler(0f, angleDeg + (side > 0 ? -90f : 90f), 0f), mats, addCollider: false);
                        MarkStaticModule(dp);
                        count++;
                    }

                    // Logical parallel-parked car along curb (never in intersections, driveways, or market stalls!)
                    if (rng.NextDouble() < streetCarDensity)
                    {
                        Vector2 cp = a + dir * (d + 7.5f) - perp * (side * (rd.width * 0.5f - 1.15f));
                        bool carOk = !IsNearOtherRoadIntersection(cp, ri, 9.5f)
                            && IsClearOfPoisOnly(cp.x, cp.y, poiRects, 3.8f)
                            && IsClearOfSpecialZones(cp.x, cp.y, 4.0f);
                        if (carOk)
                        {
                            foreach (var dc in drivewayCutouts)
                            {
                                if (Vector2.Distance(cp, dc.pos) < dc.radius + 3.2f) { carOk = false; break; }
                            }
                            foreach (Vector2 ov in placedVehicles)
                            {
                                if (Vector2.Distance(cp, ov) < 7.5f) { carOk = false; break; }
                            }
                        }
                        if (carOk)
                        {
                            float cy = terrain.SampleHeight(new Vector3(cp.x, 0f, cp.y));
                            float yawJitter = (float)(rng.NextDouble() * 6.0 - 3.0);
                            float facing = angleDeg + (side > 0 ? 0f : 180f) + yawJitter;
                            string carFbx = vehicleModels[rng.Next(vehicleModels.Length)];
                            GameObject car = SpawnModule(carFbx, $"CurbParkedCar_{count}", streetNode, new Vector3(cp.x, cy, cp.y), AlignToTerrainSlope(cp.x, cp.y, facing), mats, addCollider: true);
                            MarkStaticModule(car);
                            placedVehicles.Add(cp);
                            count++;
                        }
                    }
                }

                // Allee-Bäume (Street Trees) along main & side streets where clear of driveways & houses
                if (rd.kind == "main_road" || (!isAltstadt && rd.kind == "side_street"))
                {
                    float treeOffset = rd.width * 0.5f + 3.6f;
                    for (float d = 14f; d < len - 14f; d += streetTreeSpacing)
                    {
                        for (int s = -1; s <= 1; s += 2)
                        {
                            if (rng.NextDouble() > 0.62) continue;
                            Vector2 tp = a + dir * d + perp * (s * treeOffset);
                            if (IsNearOtherRoadIntersection(tp, ri, 8.0f)) continue;
                            string alleeTree = rng.NextDouble() < 0.58 ? treeModels[0] : treeModels[1];
                            TrySpawnTree(foliageNode, "AlleeTree", tp.x, tp.y, alleeTree, 0.78f, 1.08f, 9.0f);
                        }
                    }
                }
            }
        }

        // =========================================================================
        // D) DRESSING ZONES (Parks, Allotments, Hedges, Barricades, Parking Lots, Altstadt Marktplatz)
        // =========================================================================
        foreach (var dz in dressingZones)
        {
            if (dz.kind == "park_trees" || dz.kind == "forest_edge")
            {
                int target = Mathf.Clamp((int)(dz.radius * dz.density * 0.95f), 24, 72);
                for (int k = 0; k < target; k++)
                {
                    float ang = (float)(rng.NextDouble() * Math.PI * 2.0);
                    float r = Mathf.Sqrt((float)rng.NextDouble()) * dz.radius;
                    float tx = dz.center.x + Mathf.Cos(ang) * r;
                    float tz = dz.center.y + Mathf.Sin(ang) * r;
                    if (!IsClearOfRoadsAndPois(tx, tz, 4.0f, 5.0f)) continue;
                    TrySpawnTree(foliageNode, "ParkTree", tx, tz, PickTreeForTheme("park", allowBare: true), 0.85f, 1.38f, 5.6f);
                }

                // Park undergrowth bushes & benches
                int bushCount = Mathf.Clamp((int)(dz.radius * 0.55f), 14, 42);
                for (int k = 0; k < bushCount; k++)
                {
                    float ang = (float)(rng.NextDouble() * Math.PI * 2.0);
                    float r = Mathf.Sqrt((float)rng.NextDouble()) * dz.radius;
                    float bx = dz.center.x + Mathf.Cos(ang) * r;
                    float bz = dz.center.y + Mathf.Sin(ang) * r;
                    if (!IsClearOfRoadsAndPois(bx, bz, 3.2f, 4.0f) || !IsClearOfAllStructures(bx, bz, 3.0f)) continue;
                    float by = terrain.SampleHeight(new Vector3(bx, 0f, bz));
                    GameObject bush = SpawnModule($"{V2ModelRoot}/Prop_Bush_AutumnCluster.fbx", $"ParkBush_{count}", foliageNode, new Vector3(bx, by, bz), Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f), mats, addCollider: false);
                    bush.transform.localScale = Vector3.one * (0.95f + (float)(rng.NextDouble() * 0.65));
                    MarkStaticModule(bush);
                    count++;
                }
            }
            else if (dz.kind == "allotment_gardens")
            {
                // Organic German Schrebergarten plots (varied sheds, trees, hedges, beds & bushes — zero repetitive grid!)
                float step = 17f;
                for (float ox = -dz.radius + 8f; ox <= dz.radius - 8f; ox += step)
                {
                    for (float oz = -dz.radius + 8f; oz <= dz.radius - 8f; oz += step)
                    {
                        if (ox * ox + oz * oz > dz.radius * dz.radius) continue;
                        float jx = (float)(rng.NextDouble() * 6.0 - 3.0);
                        float jz = (float)(rng.NextDouble() * 6.0 - 3.0);
                        Vector2 pc = new Vector2(dz.center.x + ox + jx, dz.center.y + oz + jz);
                        if (!IsClearOfRoadsAndPois(pc.x, pc.y, 5.5f, 6.0f) || !IsClearOfAllStructures(pc.x, pc.y, 4.5f) || !IsClearOfSpecialZones(pc.x, pc.y, 3f)) continue;

                        float py = terrain.SampleHeight(new Vector3(pc.x, 0f, pc.y));
                        double plotRoll = rng.NextDouble();
                        if (plotRoll < 0.42)
                        {
                            // Laube (garden shed) + hedge + tree
                            GameObject shed = SpawnModule($"{V2ModelRoot}/Prop_GardenShed.fbx", $"AllotmentShed_{count}", infillNode, new Vector3(pc.x - 2.2f, py, pc.y + 2.0f), Quaternion.Euler(0f, (rng.Next(4)) * 90f, 0f), mats, addCollider: true);
                            MarkStaticModule(shed);
                            occupiedStructures.Add((new Vector2(pc.x - 2.2f, pc.y + 2.0f), 3.2f));
                            count++;
                        }
                        else if (plotRoll < 0.72)
                        {
                            // Picnic table / woodpile + beds
                            string prop = rng.NextDouble() < 0.5 ? $"{V2ModelRoot}/Prop_PicnicTable.fbx" : $"{V2ModelRoot}/Prop_Woodpile.fbx";
                            GameObject pObj = SpawnModule(prop, $"AllotmentProp_{count}", infillNode, new Vector3(pc.x - 1.5f, py, pc.y + 1.5f), AlignToTerrainSlope(pc.x - 1.5f, pc.y + 1.5f, rng.Next(4) * 90f, 12f), mats, addCollider: true);
                            MarkStaticModule(pObj);
                            count++;
                        }

                        // Raised bed + bush cluster
                        float by = terrain.SampleHeight(new Vector3(pc.x + 2.8f, 0f, pc.y - 1.8f));
                        GameObject bed = SpawnModule($"{V2ModelRoot}/Prop_RaisedGardenBed.fbx", $"AllotmentBed_{count}", infillNode, new Vector3(pc.x + 2.8f, by, pc.y - 1.8f), AlignToTerrainSlope(pc.x + 2.8f, pc.y - 1.8f, 0f, 12f), mats, addCollider: true);
                        MarkStaticModule(bed);
                        count++;

                        float bsy = terrain.SampleHeight(new Vector3(pc.x - 2.4f, 0f, pc.y - 2.5f));
                        GameObject bush = SpawnModule($"{V2ModelRoot}/Prop_Bush_AutumnCluster.fbx", $"AllotmentBush_{count}", foliageNode, new Vector3(pc.x - 2.4f, bsy, pc.y - 2.5f), Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f), mats, addCollider: false);
                        bush.transform.localScale = Vector3.one * (0.95f + (float)(rng.NextDouble() * 0.55));
                        MarkStaticModule(bush);
                        count++;

                        // Plot boundary fence / hedge on two sides (leaves walkways open!)
                        string pf = rng.NextDouble() < 0.55 ? $"{V2ModelRoot}/Prop_Hedge_Trimmed_4m.fbx" : $"{V2ModelRoot}/Prop_Fence_WoodPicket_4m.fbx";
                        TrySpawnFenceSegment(infillNode, "AllotmentFence", pc + new Vector2(0f, -6.2f), Vector2.right, pf, addCollider: true);
                        TrySpawnFenceSegment(infillNode, "AllotmentFence", pc + new Vector2(-6.2f, 0f), Vector2.up, pf, addCollider: true);

                        // 1-2 lush trees per allotment plot
                        TrySpawnTree(foliageNode, "AllotmentTree", pc.x + 3.4f, pc.y + 3.4f, PickTreeForTheme("park", allowBare: false), 0.78f, 1.18f, 5.2f);
                        if (rng.NextDouble() < 0.55)
                        {
                            TrySpawnTree(foliageNode, "AllotmentTreeB", pc.x - 3.6f, pc.y + 3.8f, PickTreeForTheme("residential", allowBare: true), 0.72f, 1.08f, 5.2f);
                        }
                    }
                }
            }
            else if (dz.kind == "hedge_rows")
            {
                for (int k = 0; k < 22; k++)
                {
                    float ang = (float)(rng.NextDouble() * Math.PI * 2.0);
                    float r = 10f + (float)(rng.NextDouble() * (dz.radius - 10f));
                    Vector2 hp = new Vector2(dz.center.x + Mathf.Cos(ang) * r, dz.center.y + Mathf.Sin(ang) * r);
                    if (!IsClearOfRoadsAndPois(hp.x, hp.y, 4.5f, 4.0f) || !IsClearOfAllStructures(hp.x, hp.y, 3.0f)) continue;
                    Vector2 hdir = (k % 2 == 0) ? Vector2.right : Vector2.up;
                    TrySpawnFenceSegment(foliageNode, "HedgeRow", hp, hdir, $"{V2ModelRoot}/Prop_Hedge_Trimmed_4m.fbx", addCollider: true);
                }
            }
            else if (dz.kind == "quarantine_barricade")
            {
                for (int k = 0; k < 10; k++)
                {
                    float ang = (k / 10f) * Mathf.PI * 2f;
                    float r = 10f + (k % 3) * 6f;
                    float bx = dz.center.x + Mathf.Cos(ang) * r;
                    float bz = dz.center.y + Mathf.Sin(ang) * r;
                    if (!IsClearOfPoisOnly(bx, bz, poiRects, 2.8f)) continue;
                    float by = terrain.SampleHeight(new Vector3(bx, 0f, bz));
                    string fbx = (k % 2 == 0) ? $"{EnvModelRoot}/Prop_JerseyBarrier.fbx" : $"{EnvModelRoot}/Prop_SandbagCluster.fbx";
                    GameObject b = SpawnModule(fbx, $"Barricade_{count}", barricadeNode, new Vector3(bx, by, bz), Quaternion.Euler(0f, ang * Mathf.Rad2Deg, 0f), mats, addCollider: true);
                    MarkStaticModule(b);
                    count++;
                }
            }
            else if (dz.kind == "parking_lot")
            {
                // Neat commercial/industrial parking bays + containers!
                for (int row = -1; row <= 1; row++)
                {
                    for (int col = -2; col <= 2; col++)
                    {
                        if (rng.NextDouble() > 0.58) continue;
                        Vector2 cp = dz.center + new Vector2(col * 5.2f, row * 8.5f);
                        if (!IsClearOfRoadsAndPois(cp.x, cp.y, 4.0f, 4.5f) || !IsClearOfAllStructures(cp.x, cp.y, 3.5f)) continue;
                        float cy = terrain.SampleHeight(new Vector3(cp.x, 0f, cp.y));
                        string carFbx = vehicleModels[rng.Next(vehicleModels.Length)];
                        GameObject car = SpawnModule(carFbx, $"LotVehicle_{count}", streetNode, new Vector3(cp.x, cy, cp.y), AlignToTerrainSlope(cp.x, cp.y, (row % 2 == 0 ? 0f : 180f) + (float)(rng.NextDouble() * 8.0 - 4.0)), mats, addCollider: true);
                        MarkStaticModule(car);
                        placedVehicles.Add(cp);
                        count++;
                    }
                }
            }
            else if (dz.kind == "market_stalls")
            {
                // Map02 Iconic Marktplatz Fountain + Ring of Abandoned Market Stalls + Urban Planters, Benches & Bollards!
                float fy = terrain.SampleHeight(new Vector3(dz.center.x, 0f, dz.center.y));
                GameObject fountain = SpawnModule($"{LandmarkRoot}/Landmark_Marktbrunnen.fbx", "Landmark_Marktbrunnen", barricadeNode, new Vector3(dz.center.x, fy, dz.center.y), Quaternion.identity, mats, addCollider: true);
                MarkStaticModule(fountain);
                occupiedStructures.Add((dz.center, 5.5f));
                count++;

                for (int k = 0; k < 8; k++)
                {
                    float ang = (k / 8f) * Mathf.PI * 2f + 0.25f;
                    float sx = dz.center.x + Mathf.Cos(ang) * 14.5f;
                    float sz = dz.center.y + Mathf.Sin(ang) * 12.5f;
                    float sy = terrain.SampleHeight(new Vector3(sx, 0f, sz));
                    GameObject stall = SpawnModule($"{LandmarkRoot}/Landmark_MarketStall.fbx", $"MarketStall_{k}", barricadeNode, new Vector3(sx, sy, sz), Quaternion.Euler(0f, -ang * Mathf.Rad2Deg + 90f, 0f), mats, addCollider: true);
                    MarkStaticModule(stall);
                    occupiedStructures.Add((new Vector2(sx, sz), 3.6f));
                    count++;
                }

                // Plaza planters, benches & bollards framing the Marktplatz
                for (int k = 0; k < 8; k++)
                {
                    float ang = (k / 8f) * Mathf.PI * 2f;
                    float px = dz.center.x + Mathf.Cos(ang) * 21.5f;
                    float pz = dz.center.y + Mathf.Sin(ang) * 18.5f;
                    float py = terrain.SampleHeight(new Vector3(px, 0f, pz));
                    string plazaProp = (k % 2 == 0) ? $"{V2ModelRoot}/Prop_PlanterBox.fbx" : $"{V2ModelRoot}/Prop_ParkBench.fbx";
                    GameObject pp = SpawnModule(plazaProp, $"PlazaDetail_{k}", barricadeNode, new Vector3(px, py, pz), Quaternion.Euler(0f, -ang * Mathf.Rad2Deg + 90f, 0f), mats, addCollider: false);
                    MarkStaticModule(pp);
                    count++;
                }
            }
        }

        // =========================================================================
        // D2) POI YARD & FORECOURT DRESSING (Frames walkable POIs with hedges, planters, benches, bushes & corner trees while keeping ALL entrances 100% clear!)
        // =========================================================================
        foreach (var pr in poiRects)
        {
            // Corner bushes, planters & ornamental trees outside the flat-pad corners (never blocking center door axes!)
            float cornerX = pr.hw + 2.8f;
            float cornerZ = pr.hd + 2.8f;
            Vector2[] corners =
            {
                new Vector2(pr.cx - cornerX, pr.cz - cornerZ),
                new Vector2(pr.cx + cornerX, pr.cz - cornerZ),
                new Vector2(pr.cx - cornerX, pr.cz + cornerZ),
                new Vector2(pr.cx + cornerX, pr.cz + cornerZ),
            };
            for (int ci = 0; ci < corners.Length; ci++)
            {
                Vector2 cp = corners[ci];
                if (MinDistToAnyRoadEdge(cp.x, cp.y, out _) < 2.2f) continue;
                if (!IsClearOfSpecialZones(cp.x, cp.y, 2.0f)) continue;
                float cy = terrain.SampleHeight(new Vector3(cp.x, 0f, cp.y));

                // Corner bush + planter/bench
                GameObject bush = SpawnModule($"{V2ModelRoot}/Prop_Bush_AutumnCluster.fbx", $"PoiYardBush_{count}", foliageNode, new Vector3(cp.x, cy, cp.y), Quaternion.Euler(0f, ci * 85f, 0f), mats, addCollider: false);
                bush.transform.localScale = Vector3.one * (0.95f + (float)(rng.NextDouble() * 0.45));
                MarkStaticModule(bush);
                count++;

                if (ci % 2 == 0)
                {
                    Vector2 treePos = cp + (cp - new Vector2(pr.cx, pr.cz)).normalized * 4.5f;
                    if (MinDistToAnyRoadEdge(treePos.x, treePos.y, out _) >= 2.8f)
                    {
                        TrySpawnTree(foliageNode, "PoiYardTree", treePos.x, treePos.y, PickTreeForTheme("residential", allowBare: false), 0.78f, 1.12f, 5.5f);
                    }
                }
                else
                {
                    Vector2 pPt = cp + (new Vector2(pr.cx, pr.cz) - cp).normalized * 2.2f;
                    float py = terrain.SampleHeight(new Vector3(pPt.x, 0f, pPt.y));
                    string yardProp = rng.NextDouble() < 0.5 ? $"{V2ModelRoot}/Prop_PlanterBox.fbx" : $"{V2ModelRoot}/Prop_ParkBench.fbx";
                    GameObject yp = SpawnModule(yardProp, $"PoiYardProp_{count}", parcelsNode, new Vector3(pPt.x, py, pPt.y), Quaternion.Euler(0f, ci * 90f, 0f), mats, addCollider: false);
                    MarkStaticModule(yp);
                    count++;
                }
            }

            // Corner hedges framing the outer edge of the POI yard (leaving generous 8m+ center gaps on all 4 sides for doors & NavMesh!)
            Vector2[] hedgeAnchors =
            {
                new Vector2(pr.cx - cornerX + 2.2f, pr.cz - cornerZ - 1.2f),
                new Vector2(pr.cx + cornerX - 2.2f, pr.cz - cornerZ - 1.2f),
                new Vector2(pr.cx - cornerX + 2.2f, pr.cz + cornerZ + 1.2f),
                new Vector2(pr.cx + cornerX - 2.2f, pr.cz + cornerZ + 1.2f),
            };
            foreach (Vector2 ha in hedgeAnchors)
            {
                if (MinDistToAnyRoadEdge(ha.x, ha.y, out _) < 2.2f) continue;
                if (!IsClearOfSpecialZones(ha.x, ha.y, 2.0f)) continue;
                float hy = terrain.SampleHeight(new Vector3(ha.x, 0f, ha.y));
                string hFbx = isAltstadt ? $"{V2ModelRoot}/Prop_Wall_GardenLow_4m.fbx" : $"{V2ModelRoot}/Prop_Hedge_Trimmed_4m.fbx";
                GameObject h = SpawnModule(hFbx, $"PoiBorder_{count}", parcelsNode, new Vector3(ha.x, hy - 0.04f, ha.y), Quaternion.identity, mats, addCollider: true);
                MarkStaticModule(h);
                count++;
            }
        }

        // =========================================================================
        // E) ANTI-VOID BLOCK INFILL ENGINE (Fills EVERY remaining open block interior so ZERO empty green squares remain!)
        // =========================================================================
        const float cellStep = 18f;
        for (float gx = 32f; gx <= worldSize - 32f; gx += cellStep)
        {
            for (float gz = 32f; gz <= worldSize - 32f; gz += cellStep)
            {
                float jx = gx + (float)(rng.NextDouble() * 6.0 - 3.0);
                float jz = gz + (float)(rng.NextDouble() * 6.0 - 3.0);
                if (!IsClearOfRoadsAndPois(jx, jz, roadPad: 11.5f, poiPad: 9.0f)) continue;
                if (!IsClearOfSpecialZones(jx, jz, 5.0f)) continue;
                if (!IsClearOfAllStructures(jx, jz, 7.2f)) continue;

                // Find nearest district theme
                string theme = "suburb";
                float bestD = 1e9f;
                Vector2 cellPt = new Vector2(jx, jz);
                foreach (var d in districts)
                {
                    float dd = Vector2.Distance(cellPt, d.center);
                    if (dd < bestD) { bestD = dd; theme = d.theme; }
                }

                float cy = terrain.SampleHeight(new Vector3(jx, 0f, jz));
                float slope = Vector3.Angle(Vector3.up, terrain.terrainData.GetInterpolatedNormal(jx / worldSize, jz / worldSize));
                bool isOuterBand = jx < 85f || jx > worldSize - 85f || jz < 85f || jz > worldSize - 85f;

                if (isOuterBand || slope > 11.5f || theme.Contains("park") || theme.Contains("wall"))
                {
                    // Dense woodland copse (2-3 multi-species trees + 2 bushes)
                    for (int t = 0; t < 3; t++)
                    {
                        float tx = jx + (float)(rng.NextDouble() * 11.0 - 5.5);
                        float tz = jz + (float)(rng.NextDouble() * 11.0 - 5.5);
                        TrySpawnTree(foliageNode, "InfillWoodTree", tx, tz, PickTreeForTheme("forest", allowBare: true), 0.90f, 1.48f, 5.4f);
                    }
                    for (int b = 0; b < 2; b++)
                    {
                        float bx = jx + (float)(rng.NextDouble() * 10.0 - 5.0);
                        float bz = jz + (float)(rng.NextDouble() * 10.0 - 5.0);
                        if (!IsClearOfRoadsAndPois(bx, bz, 3.5f, 4.0f)) continue;
                        float by = terrain.SampleHeight(new Vector3(bx, 0f, bz));
                        GameObject bush = SpawnModule($"{V2ModelRoot}/Prop_Bush_AutumnCluster.fbx", $"InfillBush_{count}", foliageNode, new Vector3(bx, by, bz), Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f), mats, addCollider: false);
                        bush.transform.localScale = Vector3.one * (0.95f + (float)(rng.NextDouble() * 0.70));
                        MarkStaticModule(bush);
                        count++;
                    }
                }
                else if (theme.Contains("industrial") || theme.Contains("military"))
                {
                    // Industrial yard infill: shipping containers, metal fences, utility sheds & parked delivery vans
                    double roll = rng.NextDouble();
                    if (roll < 0.44)
                    {
                        float yaw = (rng.Next(4)) * 90f;
                        GameObject cont = SpawnModule($"{V2ModelRoot}/Prop_ShippingContainer_6m.fbx", $"InfillContainer_{count}", infillNode, new Vector3(jx, cy, jz), Quaternion.Euler(0f, yaw, 0f), mats, addCollider: true);
                        MarkStaticModule(cont);
                        occupiedStructures.Add((cellPt, 4.8f));
                        count++;
                    }
                    else if (roll < 0.72)
                    {
                        TrySpawnFenceSegment(infillNode, "IndFence", cellPt, Vector2.right, $"{V2ModelRoot}/Prop_Fence_MetalMesh_4m.fbx", addCollider: true);
                        TrySpawnFenceSegment(infillNode, "IndFence", cellPt + new Vector2(4.0f, 0f), Vector2.right, $"{V2ModelRoot}/Prop_Fence_MetalMesh_4m.fbx", addCollider: true);
                        GameObject wood = SpawnModule($"{V2ModelRoot}/Prop_Woodpile.fbx", $"IndPallet_{count}", infillNode, new Vector3(jx, cy, jz + 2.5f), Quaternion.Euler(0f, 90f, 0f), mats, addCollider: true);
                        MarkStaticModule(wood);
                        count++;
                    }
                    else
                    {
                        TrySpawnTree(foliageNode, "IndTree", jx, jz, treeModels[3], 0.85f, 1.15f, 6.0f);
                    }
                }
                else
                {
                    // Residential / Altstadt inner block: mix of courtyard infill garages/houses, fenced gardens, sheds & trees!
                    double roll = rng.NextDouble();
                    if (roll < 0.28 && slope < 8.5f && IsClearOfAllStructures(jx, jz, 9.5f))
                    {
                        // Secondary courtyard house / garage with slope foundation plinth
                        string infillBuilding = rng.NextDouble() < 0.55 ? $"{EnvModelRoot}/Env_Garage_NW.fbx" : $"{EnvModelRoot}/Env_House_SE.fbx";
                        float yaw = rng.Next(4) * 90f;
                        GameObject bld = SpawnModule(infillBuilding, $"CourtyardInfill_{count}", infillNode, new Vector3(jx, cy - 0.08f, jz), Quaternion.Euler(0f, yaw, 0f), mats, addCollider: true);
                        bld.transform.localScale = Vector3.one * 0.86f;
                        AttachSlopeFoundationPlinth(bld, 9.5f, 7.8f, mats["Mat_Concrete"]);
                        MarkStaticModule(bld);
                        occupiedStructures.Add((cellPt, 7.2f));
                        count++;
                    }
                    else if (roll < 0.52)
                    {
                        // Enclosed inner-block garden cluster (shed + raised bed + fence/hedge + bushes + 2 trees)
                        GameObject shed = SpawnModule($"{V2ModelRoot}/Prop_GardenShed.fbx", $"BlockShed_{count}", infillNode, new Vector3(jx, cy, jz), Quaternion.Euler(0f, rng.Next(4) * 90f, 0f), mats, addCollider: true);
                        MarkStaticModule(shed);
                        occupiedStructures.Add((cellPt, 3.4f));
                        count++;

                        string fg = rng.NextDouble() < 0.55 ? $"{V2ModelRoot}/Prop_Hedge_Trimmed_4m.fbx" : $"{V2ModelRoot}/Prop_Fence_WoodPicket_4m.fbx";
                        TrySpawnFenceSegment(infillNode, "BlockGardenFence", cellPt + new Vector2(0f, -4.5f), Vector2.right, fg, addCollider: true);
                        TrySpawnFenceSegment(infillNode, "BlockGardenFence", cellPt + new Vector2(4.2f, -4.5f), Vector2.right, fg, addCollider: true);

                        Vector2 bedPt = cellPt + new Vector2(4.5f, 1.8f);
                        float bedY = terrain.SampleHeight(new Vector3(bedPt.x, 0f, bedPt.y));
                        GameObject bed = SpawnModule($"{V2ModelRoot}/Prop_RaisedGardenBed.fbx", $"BlockBed_{count}", infillNode, new Vector3(bedPt.x, bedY, bedPt.y), AlignToTerrainSlope(bedPt.x, bedPt.y, 0f, 12f), mats, addCollider: true);
                        MarkStaticModule(bed);
                        count++;

                        TrySpawnTree(foliageNode, "BlockTreeA", jx - 4.2f, jz + 4.0f, PickTreeForTheme("residential", allowBare: false), 0.82f, 1.24f, 4.8f);
                        TrySpawnTree(foliageNode, "BlockTreeB", jx + 4.6f, jz - 3.6f, PickTreeForTheme("park", allowBare: true), 0.78f, 1.18f, 4.8f);
                    }
                    else
                    {
                        // Inner-block lush grove (3 varied trees + 3 bushes + hedge)
                        TrySpawnTree(foliageNode, "GroveTreeA", jx - 3.8f, jz - 2.8f, PickTreeForTheme("park", allowBare: true), 0.90f, 1.36f, 4.8f);
                        TrySpawnTree(foliageNode, "GroveTreeB", jx + 3.8f, jz + 3.2f, PickTreeForTheme("park", allowBare: false), 0.84f, 1.28f, 4.8f);
                        TrySpawnTree(foliageNode, "GroveTreeC", jx + 0.6f, jz - 4.4f, PickTreeForTheme("residential", allowBare: false), 0.78f, 1.18f, 4.8f);
                        for (int b = 0; b < 3; b++)
                        {
                            float bx = jx + (float)(rng.NextDouble() * 9.0 - 4.5);
                            float bz = jz + (float)(rng.NextDouble() * 9.0 - 4.5);
                            float by = terrain.SampleHeight(new Vector3(bx, 0f, bz));
                            GameObject bush = SpawnModule($"{V2ModelRoot}/Prop_Bush_AutumnCluster.fbx", $"GroveBush_{count}", foliageNode, new Vector3(bx, by, bz), Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f), mats, addCollider: false);
                            bush.transform.localScale = Vector3.one * (0.95f + (float)(rng.NextDouble() * 0.65));
                            MarkStaticModule(bush);
                            count++;
                        }
                    }
                }
            }
        }

        // =========================================================================
        // F) DENSE MULTI-SPECIES PERIMETER FOREST BELT & UNDERGROWTH ON OUTER HILLS
        // =========================================================================
        int outerTrees = Mathf.Clamp(woodlandTreeTarget, 280, 620);
        for (int k = 0; k < outerTrees; k++)
        {
            int side = k % 4;
            float t = (float)rng.NextDouble();
            float band = 6f + (float)(rng.NextDouble() * 56.0);
            float tx = side == 0 ? band : side == 1 ? worldSize - band : 12f + t * (worldSize - 24f);
            float tz = side == 2 ? band : side == 3 ? worldSize - band : 12f + t * (worldSize - 24f);
            if (!IsClearOfRoadsAndPois(tx, tz, 5.5f, 6.0f)) continue;
            TrySpawnTree(foliageNode, "PerimeterForestTree", tx, tz, PickTreeForTheme("forest", allowBare: true), 1.0f, 1.65f, 5.2f);
        }

        for (int k = 0; k < bushClusterTarget; k++)
        {
            float bx = 12f + (float)(rng.NextDouble() * (worldSize - 24f));
            float bz = 12f + (float)(rng.NextDouble() * (worldSize - 24f));
            if (!IsClearOfRoadsAndPois(bx, bz, 3.6f, 4.5f) || !IsClearOfAllStructures(bx, bz, 3.0f) || !IsClearOfSpecialZones(bx, bz, 3.0f)) continue;
            float by = terrain.SampleHeight(new Vector3(bx, 0f, bz));
            GameObject bush = SpawnModule($"{V2ModelRoot}/Prop_Bush_AutumnCluster.fbx", $"ScatterBush_{count}", foliageNode, new Vector3(bx, by, bz), Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f), mats, addCollider: false);
            bush.transform.localScale = Vector3.one * (0.85f + (float)(rng.NextDouble() * 0.70));
            MarkStaticModule(bush);
            count++;
        }

        // Map02 Historic Stone Town Wall segments along Nordwall promenade
        if (isAltstadt)
        {
            Vector2[] wallPts =
            {
                new Vector2(180f, 515f), new Vector2(225f, 536f), new Vector2(275f, 548f),
                new Vector2(345f, 548f), new Vector2(395f, 534f), new Vector2(438f, 505f)
            };
            for (int w = 0; w < wallPts.Length; w++)
            {
                float wx = wallPts[w].x;
                float wz = wallPts[w].y;
                float wy = terrain.SampleHeight(new Vector3(wx, 0f, wz));
                float yaw = w < 2 ? -22f : (w > 3 ? 24f : 0f);
                GameObject seg = SpawnModule($"{LandmarkRoot}/Landmark_TownWall_Segment.fbx", $"Nordwall_StoneWall_{w}", barricadeNode, new Vector3(wx, wy - 0.35f, wz), Quaternion.Euler(0f, yaw, 0f), mats, addCollider: true);
                MarkStaticModule(seg);
                count++;
            }
        }

        return count;
    }

    private static int BuildCurbsMeshForRoads(
        Transform parent,
        List<(string kind, float width, List<Vector2> pts)> roads,
        Terrain terrain,
        List<(float cx, float cz, float hw, float hd)> poiRects,
        List<(Vector2 pos, float radius)> drivewayCutouts,
        List<(Vector2 pos, float radius)> blockedSpecialZones,
        float curbHeight,
        float curbWidth,
        Material curbMat)
    {
        var verts = new List<Vector3>(8192);
        var uvs = new List<Vector2>(8192);
        var tris = new List<int>(24576);

        void EmitRibbon(List<(Vector2 pt, Vector2 rightDir)> run)
        {
            if (run.Count < 2) return;
            float hw = curbWidth * 0.5f;
            float distAccum = 0f;
            int baseStart = verts.Count;

            for (int k = 0; k < run.Count; k++)
            {
                if (k > 0) distAccum += Vector2.Distance(run[k - 1].pt, run[k].pt);
                Vector2 p = run[k].pt;
                // rightDir ALWAYS points to the right of travel (a -> b) so triangle winding has +Y / outward normals on BOTH road sides!
                Vector2 r = run[k].rightDir;
                Vector2 left2 = p - r * hw;
                Vector2 right2 = p + r * hw;
                float yBase = terrain.SampleHeight(new Vector3(p.x, 0f, p.y));
                float yBot = yBase - 0.14f;
                float yTop = yBase + curbHeight;

                // 4 cross-section vertices: 0=leftBot, 1=leftTop, 2=rightTop, 3=rightBot
                verts.Add(new Vector3(left2.x, yBot, left2.y));
                verts.Add(new Vector3(left2.x, yTop, left2.y));
                verts.Add(new Vector3(right2.x, yTop, right2.y));
                verts.Add(new Vector3(right2.x, yBot, right2.y));

                float u = distAccum * 0.45f;
                uvs.Add(new Vector2(u, 0f));
                uvs.Add(new Vector2(u, 0.35f));
                uvs.Add(new Vector2(u, 0.70f));
                uvs.Add(new Vector2(u, 1.0f));
            }

            for (int k = 0; k < run.Count - 1; k++)
            {
                int a = baseStart + k * 4;
                int b = baseStart + (k + 1) * 4;
                // Left side face (normal points -rightDir)
                tris.Add(a + 0); tris.Add(b + 0); tris.Add(b + 1);
                tris.Add(a + 0); tris.Add(b + 1); tris.Add(a + 1);
                // Top face (normal points +Y!)
                tris.Add(a + 1); tris.Add(b + 1); tris.Add(b + 2);
                tris.Add(a + 1); tris.Add(b + 2); tris.Add(a + 2);
                // Right side face (normal points +rightDir)
                tris.Add(a + 2); tris.Add(b + 2); tris.Add(b + 3);
                tris.Add(a + 2); tris.Add(b + 3); tris.Add(a + 3);
            }
        }

        int ribbonCount = 0;
        const float stepLen = 2.0f;
        for (int ri = 0; ri < roads.Count; ri++)
        {
            var rd = roads[ri];
            if (rd.kind != "main_road" && rd.kind != "side_street") continue;
            float offset = rd.width * 0.5f + curbWidth * 0.5f;

            for (int i = 0; i < rd.pts.Count - 1; i++)
            {
                Vector2 a = rd.pts[i];
                Vector2 b = rd.pts[i + 1];
                float segLen = Vector2.Distance(a, b);
                if (segLen < 4f) continue;
                Vector2 dir = (b - a) / segLen;
                // In Unity XZ plane, right of travel (dir.x, dir.y) is (dir.y, -dir.x)
                Vector2 rightDir = new Vector2(dir.y, -dir.x);
                int steps = Mathf.Max(2, Mathf.CeilToInt(segLen / stepLen));

                for (int sideSign = -1; sideSign <= 1; sideSign += 2)
                {
                    Vector2 outNorm = rightDir * sideSign;
                    var currentRun = new List<(Vector2 pt, Vector2 rightDir)>();

                    for (int s = 0; s <= steps; s++)
                    {
                        float t = s / (float)steps;
                        Vector2 p = Vector2.Lerp(a, b, t) + outNorm * offset;
                        bool blocked = false;

                        // Drop curb at intersections with any other road / plaza / alley
                        for (int oi = 0; oi < roads.Count; oi++)
                        {
                            if (oi == ri) continue;
                            var other = roads[oi];
                            float hw = other.width * 0.5f + 1.8f;
                            for (int j = 0; j < other.pts.Count - 1; j++)
                            {
                                if (DistToSegment2D(p, other.pts[j], other.pts[j + 1]) < hw) { blocked = true; break; }
                            }
                            if (blocked) break;
                        }

                        // Drop curb inside Marktplatz / plazas / special zones
                        if (!blocked)
                        {
                            foreach (var bz in blockedSpecialZones)
                            {
                                if (bz.radius > 20f && Vector2.Distance(p, bz.pos) < bz.radius) { blocked = true; break; }
                            }
                        }

                        // Drop curb at residential driveways
                        if (!blocked)
                        {
                            foreach (var dc in drivewayCutouts)
                            {
                                if (Vector2.Distance(p, dc.pos) < dc.radius) { blocked = true; break; }
                            }
                        }

                        // Drop curb if touching a POI pad
                        if (!blocked && !IsClearOfPoisOnly(p.x, p.y, poiRects, -1.5f))
                        {
                            blocked = true;
                        }

                        if (blocked)
                        {
                            if (currentRun.Count >= 2) { EmitRibbon(currentRun); ribbonCount++; }
                            currentRun.Clear();
                        }
                        else
                        {
                            currentRun.Add((p, rightDir));
                        }
                    }

                    if (currentRun.Count >= 2) { EmitRibbon(currentRun); ribbonCount++; }
                }
            }
        }

        if (verts.Count == 0) return 0;

        Mesh mesh = new Mesh { name = "ProceduralCurbs_AllRoads" };
        if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        // Persist mesh asset inside sector directory so scene serialization keeps it cleanly!
        string meshPath = $"{MatRoot}/Mesh_Curbs_{EditorSceneManager.GetActiveScene().name}.asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (existing != null) AssetDatabase.DeleteAsset(meshPath);
        AssetDatabase.CreateAsset(mesh, meshPath);

        var curbGo = new GameObject("Curbs_AllRoads_3D");
        curbGo.transform.SetParent(parent, false);
        curbGo.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer mr = curbGo.AddComponent<MeshRenderer>();
        mr.sharedMaterial = curbMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        mr.receiveShadows = true;
        MarkStaticModule(curbGo);
        return ribbonCount;
    }

    private static void ApplyDrivewaySplatAndTerrainDetails(
        Transform dressingRoot,
        Terrain terrain,
        Dictionary<string, object> world,
        List<(float cx, float cz, float hw, float hd)> poiRects,
        List<(Vector2 a, Vector2 b, float halfWidth)> drivewayPaints,
        Dictionary<string, Material> mats)
    {
        if (terrain == null || terrain.terrainData == null) return;
        TerrainData td = terrain.terrainData;
        float worldSize = td.size.x;
        int alphaRes = td.alphamapResolution;

        // 1. Paint all residential driveways directly onto Concrete/Cobble channel (layer 2) of the Terrain alphamap!
        float[,,] alpha = td.GetAlphamaps(0, 0, alphaRes, alphaRes);
        if (drivewayPaints != null && drivewayPaints.Count > 0)
        {
            foreach (var dw in drivewayPaints)
            {
                float minX = Mathf.Min(dw.a.x, dw.b.x) - dw.halfWidth - 1.5f;
                float maxX = Mathf.Max(dw.a.x, dw.b.x) + dw.halfWidth + 1.5f;
                float minZ = Mathf.Min(dw.a.y, dw.b.y) - dw.halfWidth - 1.5f;
                float maxZ = Mathf.Max(dw.a.y, dw.b.y) + dw.halfWidth + 1.5f;

                int ix0 = Mathf.Clamp(Mathf.FloorToInt((minX / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                int ix1 = Mathf.Clamp(Mathf.CeilToInt((maxX / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                int iz0 = Mathf.Clamp(Mathf.FloorToInt((minZ / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                int iz1 = Mathf.Clamp(Mathf.CeilToInt((maxZ / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);

                for (int iz = iz0; iz <= iz1; iz++)
                {
                    float wz = (iz / (float)(alphaRes - 1)) * worldSize;
                    for (int ix = ix0; ix <= ix1; ix++)
                    {
                        float wx = (ix / (float)(alphaRes - 1)) * worldSize;
                        // Keep road asphalt intact (layer 0)
                        if (alpha[iz, ix, 0] > 0.55f) continue;
                        float d = DistToSegment2D(new Vector2(wx, wz), dw.a, dw.b);
                        if (d > dw.halfWidth + 0.9f) continue;
                        float w = 1f - Mathf.SmoothStep(dw.halfWidth - 0.3f, dw.halfWidth + 0.9f, d);
                        float prevConcrete = alpha[iz, ix, 2];
                        float targetConcrete = Mathf.Max(prevConcrete, w * 0.94f);
                        float rem = 1f - targetConcrete;
                        float otherSum = alpha[iz, ix, 0] + alpha[iz, ix, 1] + alpha[iz, ix, 3];
                        if (otherSum > 0.0001f)
                        {
                            float scale = rem / otherSum;
                            alpha[iz, ix, 0] *= scale;
                            alpha[iz, ix, 1] *= scale;
                            alpha[iz, ix, 3] *= scale;
                        }
                        else
                        {
                            alpha[iz, ix, 0] = 0f;
                            alpha[iz, ix, 1] = rem;
                            alpha[iz, ix, 3] = 0f;
                        }
                        alpha[iz, ix, 2] = targetConcrete;
                    }
                }
            }
            td.SetAlphamaps(0, 0, alpha);
        }

        // 2. Populate GPU-instanced 3D Grass & Autumn Fern Terrain Detail Layers on open green/forest terrain!
        float grassDensity = 0.72f;
        if (world.TryGetValue("worldDetails", out object wdObj) && wdObj is Dictionary<string, object> wd
            && wd.TryGetValue("vegetation", out object vObj) && vObj is Dictionary<string, object> vCfg
            && vCfg.TryGetValue("terrainGrassDensity", out object gdObj))
        {
            grassDensity = Mathf.Clamp01(Num(gdObj));
        }

        GameObject grassPrefab = EnsureTerrainDetailPrefab(
            $"{V2ModelRoot}/Prop_GrassClump_Autumn.fbx",
            $"{PrefabRoot}/Environment/Detail_GrassClump_Autumn.prefab",
            mats["Mat_GrassTuft"]);
        GameObject fernPrefab = EnsureTerrainDetailPrefab(
            $"{V2ModelRoot}/Prop_FernWeed_Clump.fbx",
            $"{PrefabRoot}/Environment/Detail_FernWeed_Clump.prefab",
            mats["Mat_WeedRust"]);

        if (grassPrefab == null || fernPrefab == null) return;

        var dpGrass = new DetailPrototype
        {
            prototype = grassPrefab,
            usePrototypeMesh = true,
            useInstancing = false, // Standard URP/Lit renders natively via Terrain Detail batcher!
            renderMode = DetailRenderMode.VertexLit,
            minWidth = 1.05f,
            maxWidth = 1.75f,
            minHeight = 0.90f,
            maxHeight = 1.65f,
            noiseSpread = 0.25f,
            density = 1.25f,
            healthyColor = new Color(0.76f, 0.82f, 0.58f),
            dryColor = new Color(0.62f, 0.54f, 0.36f),
        };
        var dpFern = new DetailPrototype
        {
            prototype = fernPrefab,
            usePrototypeMesh = true,
            useInstancing = false,
            renderMode = DetailRenderMode.VertexLit,
            minWidth = 1.05f,
            maxWidth = 1.70f,
            minHeight = 0.85f,
            maxHeight = 1.50f,
            noiseSpread = 0.35f,
            density = 1.0f,
            healthyColor = new Color(0.72f, 0.56f, 0.36f),
            dryColor = new Color(0.56f, 0.40f, 0.26f),
        };

        const int detailRes = 256;
        td.SetDetailResolution(detailRes, 16);
        td.detailPrototypes = new[] { dpGrass, dpFern };
        td.RefreshPrototypes();

        int[,] grassMap = new int[detailRes, detailRes];
        int[,] fernMap = new int[detailRes, detailRes];
        var rng = new System.Random(Int(world["seed"]) ^ 0x6AA55);

        for (int dz = 0; dz < detailRes; dz++)
        {
            float v = dz / (float)(detailRes - 1);
            float wz = v * worldSize;
            int az = Mathf.Clamp(Mathf.RoundToInt(v * (alphaRes - 1)), 0, alphaRes - 1);
            for (int dx = 0; dx < detailRes; dx++)
            {
                float u = dx / (float)(detailRes - 1);
                float wx = u * worldSize;
                int ax = Mathf.Clamp(Mathf.RoundToInt(u * (alphaRes - 1)), 0, alphaRes - 1);

                // Never spawn grass on Asphalt, Concrete/Sidewalks/Driveways or inside POI footprints!
                float asphalt = alpha[az, ax, 0];
                float concrete = alpha[az, ax, 2];
                if (asphalt > 0.15f || concrete > 0.22f) continue;

                bool inPoi = false;
                foreach (var r in poiRects)
                {
                    if (Mathf.Abs(wx - r.cx) < r.hw - 1.5f && Mathf.Abs(wz - r.cz) < r.hd - 1.5f) { inPoi = true; break; }
                }
                if (inPoi) continue;

                float grassW = alpha[az, ax, 1];
                float gravelW = alpha[az, ax, 3];
                if (grassW > 0.38f)
                {
                    float n = Mathf.PerlinNoise(wx * 0.045f + 13.7f, wz * 0.045f + 7.1f);
                    int countG = Mathf.RoundToInt(grassW * grassDensity * (2.2f + n * 4.6f));
                    grassMap[dz, dx] = Mathf.Clamp(countG, 0, 7);
                }
                if (gravelW > 0.20f || (grassW > 0.50f && rng.NextDouble() < 0.32))
                {
                    float n2 = Mathf.PerlinNoise(wx * 0.07f + 41.2f, wz * 0.07f + 19.3f);
                    if (n2 > 0.42f)
                    {
                        fernMap[dz, dx] = Mathf.Clamp(Mathf.RoundToInt((n2 - 0.38f) * 6.0f * grassDensity), 0, 4);
                    }
                }
            }
        }

        td.SetDetailLayer(0, 0, 0, grassMap);
        td.SetDetailLayer(0, 0, 1, fernMap);
        terrain.detailObjectDistance = 110f;
        terrain.detailObjectDensity = 1.0f;
        terrain.drawTreesAndFoliage = true;
        EditorUtility.SetDirty(td);

        // 3. Build 2-draw-call batched 3D Grass & Autumn Fern Ground-Cover Meshes (100% URP Forward+ reliable in PlayMode, Editor & Screenshots!)
        BuildBatchedGroundCoverMeshes(dressingRoot, terrain, alpha, alphaRes, worldSize, poiRects, grassDensity, Int(world["seed"]), mats);
    }

    private static void BuildBatchedGroundCoverMeshes(
        Transform dressingRoot,
        Terrain terrain,
        float[,,] alpha,
        int alphaRes,
        float worldSize,
        List<(float cx, float cz, float hw, float hd)> poiRects,
        float grassDensity,
        int seed,
        Dictionary<string, Material> mats)
    {
        Mesh grassSrc = AssetDatabase.LoadAssetAtPath<GameObject>($"{V2ModelRoot}/Prop_GrassClump_Autumn.fbx")?.GetComponentInChildren<MeshFilter>(true)?.sharedMesh;
        Mesh fernSrc = AssetDatabase.LoadAssetAtPath<GameObject>($"{V2ModelRoot}/Prop_FernWeed_Clump.fbx")?.GetComponentInChildren<MeshFilter>(true)?.sharedMesh;
        if (grassSrc == null || fernSrc == null) return;

        Transform gcRoot = CreateChild(dressingRoot, "GroundCover_3D").transform;
        var rng = new System.Random(seed ^ 0x47524153);
        string sceneName = EditorSceneManager.GetActiveScene().name;

        void BakeClusterMesh(string meshName, Mesh src, Material mat, int targetCount, float minScale, float maxScale, float minGrassWeight, bool preferGravel)
        {
            Vector3[] srcVerts = src.vertices;
            Vector3[] srcNorms = src.normals;
            Vector2[] srcUvs = src.uv;
            int[] srcTris = src.triangles;

            // 3x3 spatial chunks (200x200m each) so URP frustum culling drops off-camera grass automatically!
            const int grid = 3;
            var chunkVerts = new List<Vector3>[grid * grid];
            var chunkNorms = new List<Vector3>[grid * grid];
            var chunkUvs = new List<Vector2>[grid * grid];
            var chunkTris = new List<int>[grid * grid];
            for (int c = 0; c < grid * grid; c++)
            {
                chunkVerts[c] = new List<Vector3>(16384);
                chunkNorms[c] = new List<Vector3>(16384);
                chunkUvs[c] = new List<Vector2>(16384);
                chunkTris[c] = new List<int>(32768);
            }

            int placed = 0;
            int attempts = targetCount * 3;
            for (int a = 0; a < attempts && placed < targetCount; a++)
            {
                float wx = 12f + (float)(rng.NextDouble() * (worldSize - 24f));
                float wz = 12f + (float)(rng.NextDouble() * (worldSize - 24f));
                int ax = Mathf.Clamp(Mathf.RoundToInt((wx / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                int az = Mathf.Clamp(Mathf.RoundToInt((wz / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);

                // Strictly keep asphalt, sidewalks, plazas & driveways grass-free!
                if (alpha[az, ax, 0] > 0.10f || alpha[az, ax, 2] > 0.16f) continue;
                float gW = alpha[az, ax, 1];
                float grW = alpha[az, ax, 3];
                if (preferGravel)
                {
                    if (grW < 0.16f && (gW < 0.55f || rng.NextDouble() > 0.35)) continue;
                }
                else
                {
                    if (gW < minGrassWeight) continue;
                }

                // Keep walkable POI building interiors strictly grass-free!
                bool insidePoi = false;
                foreach (var r in poiRects)
                {
                    if (Mathf.Abs(wx - r.cx) < r.hw - 2.0f && Mathf.Abs(wz - r.cz) < r.hd - 2.0f) { insidePoi = true; break; }
                }
                if (insidePoi) continue;

                int cxIdx = Mathf.Clamp((int)((wx / worldSize) * grid), 0, grid - 1);
                int czIdx = Mathf.Clamp((int)((wz / worldSize) * grid), 0, grid - 1);
                int cid = czIdx * grid + cxIdx;

                float wy = terrain.SampleHeight(new Vector3(wx, 0f, wz)) - 0.03f;
                float yaw = (float)(rng.NextDouble() * 360.0);
                float sc = minScale + (float)(rng.NextDouble() * (maxScale - minScale));
                Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
                Vector3 pos = new Vector3(wx, wy, wz);

                var verts = chunkVerts[cid];
                var norms = chunkNorms[cid];
                var uvs = chunkUvs[cid];
                var tris = chunkTris[cid];

                int vBase = verts.Count;
                for (int i = 0; i < srcVerts.Length; i++)
                {
                    verts.Add(pos + rot * (srcVerts[i] * sc));
                    norms.Add(rot * srcNorms[i]);
                    uvs.Add(srcUvs.Length == srcVerts.Length ? srcUvs[i] : Vector2.zero);
                }
                for (int i = 0; i < srcTris.Length; i++)
                {
                    tris.Add(vBase + srcTris[i]);
                }
                placed++;
            }

            for (int c = 0; c < grid * grid; c++)
            {
                if (chunkVerts[c].Count == 0) continue;
                string cName = $"{meshName}_C{c}";
                Mesh combined = new Mesh { name = cName };
                if (chunkVerts[c].Count > 65000) combined.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                combined.SetVertices(chunkVerts[c]);
                combined.SetNormals(chunkNorms[c]);
                combined.SetUVs(0, chunkUvs[c]);
                combined.SetTriangles(chunkTris[c], 0);
                combined.RecalculateBounds();

                string assetPath = $"{MatRoot}/Mesh_{cName}_{sceneName}.asset";
                if (AssetDatabase.LoadAssetAtPath<Mesh>(assetPath) != null) AssetDatabase.DeleteAsset(assetPath);
                AssetDatabase.CreateAsset(combined, assetPath);

                var go = new GameObject(cName);
                go.transform.SetParent(gcRoot, false);
                go.AddComponent<MeshFilter>().sharedMesh = combined;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = true;
                MarkStaticModule(go);
            }
        }

        int grassClumps = Mathf.RoundToInt(22000 * Mathf.Clamp(grassDensity, 0.45f, 1.0f));
        int fernClumps = Mathf.RoundToInt(8000 * Mathf.Clamp(grassDensity, 0.45f, 1.0f));
        BakeClusterMesh("GroundCover_GrassTufts", grassSrc, mats["Mat_GrassTuft"], grassClumps, 1.10f, 1.95f, 0.44f, preferGravel: false);
        BakeClusterMesh("GroundCover_AutumnFerns", fernSrc, mats["Mat_WeedRust"], fernClumps, 1.05f, 1.75f, 0.40f, preferGravel: true);
    }

    private static GameObject EnsureTerrainDetailPrefab(string fbxPath, string prefabPath, Material mat)
    {
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (fbx == null) return null;
        Mesh mesh = fbx.GetComponentInChildren<MeshFilter>(true)?.sharedMesh;
        if (mesh == null) return null;

        Directory.CreateDirectory(Path.GetDirectoryName(prefabPath));
        GameObject temp = new GameObject(Path.GetFileNameWithoutExtension(prefabPath));
        try
        {
            temp.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = temp.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(temp, prefabPath);
            return prefab;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(temp);
        }
    }

    private static int SpawnExtractionZones(
        Transform exfilsRoot,
        Dictionary<string, object> world,
        Terrain terrain,
        ref Light quietLight,
        ref Light loudLight)
    {
        GameObject quietPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Interactables/ExfilZone_Quiet.prefab");
        GameObject loudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Interactables/ExfilZone_Loud.prefab");
        if (quietPrefab == null || loudPrefab == null)
        {
            throw new Exception("Missing ExfilZone prefabs under Assets/_Project/Prefabs/Interactables/");
        }

        var exfils = (List<object>)world["exfils"];
        int count = 0;
        foreach (object o in exfils)
        {
            var ex = (Dictionary<string, object>)o;
            string id = Str(ex["id"]);
            string name = Str(ex["name"]);
            bool isLoud = string.Equals(Str(ex["kind"]), "loud_early", StringComparison.OrdinalIgnoreCase);
            var posArr = (List<object>)ex["position"];
            float x = Num(posArr[0]);
            float z = Num(posArr[1]);
            float y = terrain.SampleHeight(new Vector3(x, 0f, z));
            float radius = Num(ex["radiusMeters"]);

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(isLoud ? loudPrefab : quietPrefab, exfilsRoot);
            inst.name = $"Exfil_{id}";
            inst.transform.position = new Vector3(x, y, z);

            ExtractionZoneBehaviour ezb = inst.GetComponent<ExtractionZoneBehaviour>();
            if (ezb != null)
            {
                var so = new SerializedObject(ezb);
                so.FindProperty("_zoneType").enumValueIndex = isLoud ? (int)ExtractionZoneType.LoudEarly : (int)ExtractionZoneType.QuietEdge;
                so.FindProperty("_zoneRadiusMeters").floatValue = radius;
                so.FindProperty("_label").stringValue = name;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            Light childLight = inst.GetComponentInChildren<Light>(true);
            if (isLoud && loudLight == null) loudLight = childLight;
            if (!isLoud && quietLight == null) quietLight = childLight;
            count++;
        }

        return count;
    }

    private static int SpawnAmbientStreetPatrols(
        Transform patrolsRoot,
        Dictionary<string, object> world,
        Terrain terrain,
        int seed)
    {
        GameObject walkerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Enemies/Zombie_Walker.prefab");
        GameObject runnerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Enemies/Zombie_Runner.prefab");
        if (walkerPrefab == null || runnerPrefab == null)
        {
            throw new Exception("Missing Zombie prefabs under Assets/_Project/Prefabs/Enemies/");
        }

        // Gather spawn positions so street patrols never spawn within 42m of a player spawn
        var playerSpawns = new List<Vector2>();
        foreach (object o in (List<object>)world["playerSpawns"])
        {
            var p = (List<object>)((Dictionary<string, object>)o)["position"];
            playerSpawns.Add(new Vector2(Num(p[0]), Num(p[1])));
        }

        var rng = new System.Random(seed ^ 0x572EE7);
        var roads = (List<object>)world["roads"];
        int count = 0;

        foreach (object ro in roads)
        {
            var rd = (Dictionary<string, object>)ro;
            var pts = (List<object>)rd["points"];
            for (int i = 0; i < pts.Count - 1 && count < 12; i++)
            {
                var a = (List<object>)pts[i];
                var b = (List<object>)pts[i + 1];
                float mx = (Num(a[0]) + Num(b[0])) * 0.5f;
                float mz = (Num(a[1]) + Num(b[1])) * 0.5f;

                bool tooClose = false;
                foreach (Vector2 sp in playerSpawns)
                {
                    if (Vector2.Distance(sp, new Vector2(mx, mz)) < 45f) { tooClose = true; break; }
                }
                if (tooClose) continue;

                float my = terrain.SampleHeight(new Vector3(mx, 0f, mz));
                bool isRunner = (count % 3 == 2);
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(isRunner ? runnerPrefab : walkerPrefab, patrolsRoot);
                inst.name = $"StreetPatrol_{(isRunner ? "Runner" : "Walker")}_{count + 1:00}";
                inst.transform.position = new Vector3(mx, my + 0.05f, mz);
                inst.transform.rotation = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f);

                ZombieEnemyController ctrl = inst.GetComponent<ZombieEnemyController>();
                if (ctrl != null)
                {
                    var so = new SerializedObject(ctrl);
                    so.FindProperty("_enemyId").intValue = 100 + count + 1;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                count++;
            }
        }

        return count;
    }

    private static int SpawnRaiderPatrols(
        Transform raidersRoot,
        Dictionary<string, object> world,
        Terrain terrain,
        int seed)
    {
        GameObject raiderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Enemies/Raider_Hostile.prefab");
        if (raiderPrefab == null)
        {
            return 0;
        }

        // Keep raiders at least 55m away from all player spawns so raids start with fair tactical breathing room
        var playerSpawns = new List<Vector2>();
        foreach (object o in (List<object>)world["playerSpawns"])
        {
            var p = (List<object>)((Dictionary<string, object>)o)["position"];
            playerSpawns.Add(new Vector2(Num(p[0]), Num(p[1])));
        }

        var rng = new System.Random(seed ^ 0x4A1DE2);
        var candidates = new List<Vector2>();

        // Prefer road intersections / midpoints and POI perimeters for authentic hostile scavenging patrols
        var roads = (List<object>)world["roads"];
        foreach (object ro in roads)
        {
            var rd = (Dictionary<string, object>)ro;
            var pts = (List<object>)rd["points"];
            for (int i = 0; i < pts.Count - 1; i++)
            {
                var a = (List<object>)pts[i];
                var b = (List<object>)pts[i + 1];
                float x = Mathf.Lerp(Num(a[0]), Num(b[0]), 0.35f) + 3.2f;
                float z = Mathf.Lerp(Num(a[1]), Num(b[1]), 0.35f) - 2.8f;
                candidates.Add(new Vector2(x, z));
            }
        }

        var placed = new List<Vector2>();
        int count = 0;
        const int targetRaiders = 6;

        for (int i = 0; i < candidates.Count && count < targetRaiders; i++)
        {
            Vector2 c = candidates[i];
            bool tooCloseSpawn = false;
            foreach (Vector2 sp in playerSpawns)
            {
                if (Vector2.Distance(sp, c) < 55f) { tooCloseSpawn = true; break; }
            }
            if (tooCloseSpawn) continue;

            bool tooCloseOther = false;
            foreach (Vector2 other in placed)
            {
                if (Vector2.Distance(other, c) < 62f) { tooCloseOther = true; break; }
            }
            if (tooCloseOther) continue;

            float cy = terrain.SampleHeight(new Vector3(c.x, 0f, c.y));
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(raiderPrefab, raidersRoot);
            inst.name = $"RaiderPatrol_{count + 1:00}";
            inst.transform.position = new Vector3(c.x, cy + 0.05f, c.y);
            inst.transform.rotation = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f);

            RaiderEnemyController ctrl = inst.GetComponent<RaiderEnemyController>();
            if (ctrl != null)
            {
                var so = new SerializedObject(ctrl);
                so.FindProperty("_raiderId").intValue = 2000 + (seed & 0xFF) + count + 1;
                so.FindProperty("_useRandomStyleFromSeed").boolValue = true;
                so.FindProperty("_explicitStyle").enumValueIndex = (count % 2 == 0) ? (int)RaiderCombatStyle.FirearmLoud : (int)RaiderCombatStyle.MeleeStealth;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            placed.Add(c);
            count++;
        }

        return count;
    }

    private static LargeMapWorldRuntime ConfigureLargeMapRuntime(Dictionary<string, object> world, Terrain terrain)
    {
        var go = new GameObject("LargeMapWorldRuntime");
        var rt = go.AddComponent<LargeMapWorldRuntime>();

        var bal = (Dictionary<string, object>)world["balancing"];
        var horde = (Dictionary<string, object>)bal["hordeSpawnConfig"];
        GameObject walkerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Enemies/Zombie_Walker.prefab");
        GameObject runnerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Enemies/Zombie_Runner.prefab");

        var so = new SerializedObject(rt);
        so.FindProperty("_sectorId").stringValue = Str(world["sectorId"]);
        so.FindProperty("_worldSizeMeters").floatValue = Num(world["worldSizeMeters"]);
        so.FindProperty("_sectorRaidDurationSeconds").intValue = Int(bal["raidDurationSeconds"]);
        so.FindProperty("_poiActiveRadiusMeters").floatValue = Num(bal["poiActiveRadiusMeters"]);
        so.FindProperty("_poiHysteresisMeters").floatValue = 25f;
        so.FindProperty("_hordeEnabled").boolValue = Convert.ToBoolean(horde["enabled"], CultureInfo.InvariantCulture);
        so.FindProperty("_hordeMinIntervalSeconds").floatValue = Num(horde["minIntervalSeconds"]);
        so.FindProperty("_hordeMaxIntervalSeconds").floatValue = Num(horde["maxIntervalSeconds"]);
        so.FindProperty("_hordeMinSize").intValue = Int(horde["minSize"]);
        so.FindProperty("_hordeMaxSize").intValue = Int(horde["maxSize"]);
        so.FindProperty("_hordeWalkerRatio").floatValue = Num(horde["walkerRatio"]);
        so.FindProperty("_walkerPrefab").objectReferenceValue = walkerPrefab;
        so.FindProperty("_runnerPrefab").objectReferenceValue = runnerPrefab;

        SerializedProperty spawnsProp = so.FindProperty("_playerSpawns");
        spawnsProp.ClearArray();
        var spawns = (List<object>)world["playerSpawns"];
        for (int i = 0; i < spawns.Count; i++)
        {
            var sp = (Dictionary<string, object>)spawns[i];
            var p = (List<object>)sp["position"];
            float sx = Num(p[0]);
            float sz = Num(p[1]);
            float sy = terrain.SampleHeight(new Vector3(sx, 0f, sz)) + 0.15f;

            spawnsProp.InsertArrayElementAtIndex(i);
            SerializedProperty elem = spawnsProp.GetArrayElementAtIndex(i);
            elem.FindPropertyRelative("SpawnId").stringValue = Str(sp["id"]);
            elem.FindPropertyRelative("DisplayName").stringValue = Str(sp["name"]);
            elem.FindPropertyRelative("Position").vector3Value = new Vector3(sx, sy, sz);
            elem.FindPropertyRelative("FacingDegrees").floatValue = Num(sp["facingDegrees"]);
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        return rt;
    }

    private static void WireCoordinatorAndAtmosphere(
        LargeMapWorldRuntime worldRuntime,
        List<Light> streetLights,
        Light pharmacyBeacon,
        Light loudExfilLight,
        Light quietExfilLight)
    {
        RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
        if (coord != null && worldRuntime.PlayerSpawns.Count > 0)
        {
            var so = new SerializedObject(coord);
            so.FindProperty("_raidSpawnPosition").vector3Value = worldRuntime.PlayerSpawns[0].Position;
            so.FindProperty("_hubDioramaRoot").objectReferenceValue = null;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        SuburbAtmosphereController atmo = UnityEngine.Object.FindAnyObjectByType<SuburbAtmosphereController>();
        if (atmo != null)
        {
            var so = new SerializedObject(atmo);
            SerializedProperty slProp = so.FindProperty("_streetLights");
            slProp.ClearArray();
            for (int i = 0; i < streetLights.Count; i++)
            {
                slProp.InsertArrayElementAtIndex(i);
                slProp.GetArrayElementAtIndex(i).objectReferenceValue = streetLights[i];
            }
            so.FindProperty("_pharmacyBeaconLight").objectReferenceValue = pharmacyBeacon;
            so.FindProperty("_loudExfilAlarmLight").objectReferenceValue = loudExfilLight;
            so.FindProperty("_quietExfilBeaconLight").objectReferenceValue = quietExfilLight;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    private static void BakeLargeMapNavMesh(GameObject envRoot, float worldSize)
    {
        NavMeshSurface surface = UnityEngine.Object.FindAnyObjectByType<NavMeshSurface>();
        if (surface == null)
        {
            var navGo = new GameObject("NavMeshSurface");
            navGo.transform.SetParent(envRoot.transform, false);
            surface = navGo.AddComponent<NavMeshSurface>();
        }

        surface.collectObjects = CollectObjects.All;
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.overrideVoxelSize = true;
        surface.voxelSize = 0.08f; // Mandatory Phase-0 indoor 1.52m doorway clearance!
        surface.overrideTileSize = true;
        surface.tileSize = 256;    // Bounded tile memory on 600x600m terrain
        surface.BuildNavMesh();
    }

    private static void EnsureSceneInBuildSettings(string scenePath)
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        for (int i = 0; i < scenes.Count; i++)
        {
            if (string.Equals(scenes[i].path, scenePath, StringComparison.OrdinalIgnoreCase))
            {
                if (!scenes[i].enabled)
                {
                    scenes[i].enabled = true;
                    EditorBuildSettings.scenes = scenes.ToArray();
                }
                return;
            }
        }

        scenes.Add(new EditorBuildSettingsScene(scenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    private static TerrainLayer[] EnsureTerrainLayers()
    {
        Directory.CreateDirectory(TerrainLayerRoot);
        return new[]
        {
            LoadOrCreateTerrainLayer("TL_Asphalt", $"{TexRoot}/T_Asphalt_Albedo.png", $"{TexRoot}/T_Asphalt_Normal.png", new Vector2(7f, 7f), 0.16f),
            LoadOrCreateTerrainLayer("TL_GrassMoss", $"{TexRoot}/T_Hedge_Albedo.png", $"{TexRoot}/T_Hedge_Normal.png", new Vector2(5.2f, 5.2f), 0.06f),
            LoadOrCreateTerrainLayer("TL_ConcreteCobble", $"{TexRoot}/T_Concrete_Albedo.png", $"{TexRoot}/T_Concrete_Normal.png", new Vector2(5.5f, 5.5f), 0.12f),
            LoadOrCreateTerrainLayer("TL_GravelSoil", $"{TexRoot}/T_Plaster_Albedo.png", $"{TexRoot}/T_Concrete_Normal.png", new Vector2(5f, 5f), 0.08f),
        };
    }

    private static TerrainLayer LoadOrCreateTerrainLayer(string name, string diffusePath, string normalPath, Vector2 tileSize, float smoothness)
    {
        string path = $"{TerrainLayerRoot}/{name}.terrainlayer";
        TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
        if (layer == null)
        {
            layer = new TerrainLayer();
            AssetDatabase.CreateAsset(layer, path);
        }

        layer.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(diffusePath);
        layer.normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
        layer.tileSize = tileSize;
        layer.smoothness = smoothness;
        layer.metallic = 0f;
        EditorUtility.SetDirty(layer);
        return layer;
    }

    private static Material EnsureTerrainMaterial()
    {
        string path = $"{MatRoot}/Mat_ZseTerrain_URP.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            mat = new Material(shader) { name = "Mat_ZseTerrain_URP" };
            AssetDatabase.CreateAsset(mat, path);
        }
        return mat;
    }

    private static List<(string kind, float width, List<Vector2> pts)> ParseRoadPolylines(Dictionary<string, object> world)
    {
        var result = new List<(string, float, List<Vector2>)>();
        foreach (object o in (List<object>)world["roads"])
        {
            var r = (Dictionary<string, object>)o;
            var pts = new List<Vector2>();
            foreach (object po in (List<object>)r["points"])
            {
                var p = (List<object>)po;
                pts.Add(new Vector2(Num(p[0]), Num(p[1])));
            }
            result.Add((Str(r["kind"]), Num(r["widthMeters"]), pts));
        }
        return result;
    }

    private static bool IsClearOfPoisOnly(float x, float z, List<(float cx, float cz, float hw, float hd)> poiRects, float pad)
    {
        foreach (var r in poiRects)
        {
            if (Mathf.Abs(x - r.cx) < r.hw + pad && Mathf.Abs(z - r.cz) < r.hd + pad) return false;
        }
        return true;
    }

    private static float DistToSegment2D(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lenSq = ab.sqrMagnitude;
        if (lenSq < 1e-6f) return Vector2.Distance(p, a);
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
        return Vector2.Distance(p, a + ab * t);
    }

    private static void RenderShot(Camera cam, Vector3 pos, Vector3 lookAt, string filePath)
    {
        cam.transform.position = pos;
        cam.transform.LookAt(lookAt);

        const int width = 1280;
        const int height = 720;
        var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
        try
        {
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(filePath, tex.EncodeToPNG());
        }
        finally
        {
            cam.targetTexture = null;
            RenderTexture.active = null;
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(tex);
        }
    }

    private static string PickExteriorWallFbx(string variant, string openingKind)
    {
        if (openingKind == "D_EXT") return $"{ModRoot}/Mod_Wall_Ext_Door_{variant}_2m.fbx";
        if (openingKind == "WIN_SHOP" && variant == "Clinker") return $"{ModRoot}/Mod_Wall_Ext_ShopWindow_Clinker_2m.fbx";
        if (openingKind == "WIN" || openingKind == "WIN_SHOP") return $"{ModRoot}/Mod_Wall_Ext_Window_{variant}_2m.fbx";
        if (openingKind == "WIN_BOARDED") return $"{ModRoot}/Mod_Wall_Ext_WindowBoarded_{variant}_2m.fbx";
        return $"{ModRoot}/Mod_Wall_Ext_{variant}_2m.fbx";
    }

    private static void ReplaceWallOuterMaterial(GameObject wall, string targetMatName, Material replacement)
    {
        foreach (MeshRenderer mr in wall.GetComponentsInChildren<MeshRenderer>(true))
        {
            Material[] shared = mr.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < shared.Length; i++)
            {
                if (shared[i] != null && string.Equals(shared[i].name, targetMatName, StringComparison.OrdinalIgnoreCase))
                {
                    shared[i] = replacement;
                    changed = true;
                }
            }
            if (changed) mr.sharedMaterials = shared;
        }
    }

    private static void SpawnAjarDoorLeaf(
        Transform parent,
        Vector3 edgeLocal,
        Quaternion edgeRot,
        Dictionary<string, Material> mats,
        float openAngleDeg,
        bool hingeOnOppositeJamb = false)
    {
        float jambX = hingeOnOppositeJamb ? 0.69f : -0.69f;
        Vector3 hingeOffset = edgeRot * new Vector3(jambX, 0f, 0f);
        Quaternion leafRot = edgeRot * Quaternion.Euler(0f, openAngleDeg, 0f);
        GameObject leaf = SpawnModule($"{ModRoot}/Mod_Door_Leaf.fbx", "DoorLeaf_Ajar", parent, edgeLocal + hingeOffset, leafRot, mats, addCollider: false);
        MarkStaticModule(leaf);
    }

    private static void PopulatePharmacyInteriorProps(Transform propsRoot, float ox, float oz, float cs, float fh, Dictionary<string, Material> mats)
    {
        Vector3 At(float gx, float fy, float gz) => new Vector3(ox + gx * cs, fy, oz + gz * cs);

        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_PharmacyCounter_2m.fbx", "Prop_SalesCounter_A", propsRoot, At(1.65f, 0f, 2.35f), Quaternion.Euler(0f, 90f, 0f), mats, true));
        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_MedShelf_2m.fbx", "Prop_SalesShelf_A", propsRoot, At(2.74f, 0f, 1.55f), Quaternion.Euler(0f, 270f, 0f), mats, true));
        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_MedShelf_2m.fbx", "Prop_SalesShelf_B", propsRoot, At(2.74f, 0f, 5.45f), Quaternion.Euler(0f, 270f, 0f), mats, true));

        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_PharmacyCounter_2m.fbx", "Prop_LabBench", propsRoot, At(5.52f, 0f, 1.65f), Quaternion.Euler(0f, 270f, 0f), mats, true));
        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_MedShelf_2m.fbx", "Prop_LabShelf", propsRoot, At(4.25f, 0f, 1.24f), Quaternion.Euler(0f, 0f, 0f), mats, true));

        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_StorageRack.fbx", "Prop_StorageRack_A", propsRoot, At(5.56f, 0f, 4.45f), Quaternion.Euler(0f, 270f, 0f), mats, true));
        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_StorageRack.fbx", "Prop_StorageRack_B", propsRoot, At(3.55f, 0f, 5.62f), Quaternion.Euler(0f, 180f, 0f), mats, true));

        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_ExamTable.fbx", "Prop_ClinicExamTable", propsRoot, At(0.85f, fh, 5.45f), Quaternion.Euler(0f, 0f, 0f), mats, true));
        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_MedShelf_2m.fbx", "Prop_ClinicShelf", propsRoot, At(2.74f, fh, 5.40f), Quaternion.Euler(0f, 270f, 0f), mats, true));

        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_OfficeDesk.fbx", "Prop_ArchiveDesk", propsRoot, At(3.70f, fh, 5.42f), Quaternion.Euler(0f, 180f, 0f), mats, true));
        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_StorageRack.fbx", "Prop_ArchiveRack", propsRoot, At(5.56f, fh, 3.60f), Quaternion.Euler(0f, 270f, 0f), mats, true));

        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_OfficeDesk.fbx", "Prop_BreakTable", propsRoot, At(1.42f, fh, 0.62f), Quaternion.Euler(0f, 0f, 0f), mats, true));
    }

    private static void SpawnLootCrateFromAnchor(
        Transform lootRoot,
        string kind,
        string label,
        Vector3 localPos,
        int floorIdx,
        ref int medCrateOrdinal,
        ref int techCrateOrdinal,
        ref int supplyCrateOrdinal)
    {
        string prefabPath;
        string itemId;
        int qty;
        bool preferSecure = false;

        if (kind == "LOOT_MED")
        {
            prefabPath = $"{PrefabRoot}/Interactables/LootCrate_Med.prefab";
            bool isAntidote = label.IndexOf("Gegenmittel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              label.IndexOf("Antidot", StringComparison.OrdinalIgnoreCase) >= 0;
            if (isAntidote)
            {
                itemId = "med_antidote";
                qty = 1;
                preferSecure = true;
            }
            else
            {
                // Deterministic round-robin (avoids per-process GetHashCode() drift)
                int medBucket = (medCrateOrdinal++) % 3;
                if (medBucket == 0)
                {
                    itemId = "med_bandage";
                    qty = 2;
                }
                else if (medBucket == 1)
                {
                    itemId = "loot_med_kit";
                    qty = 1;
                }
                else
                {
                    itemId = "loot_med_supplies";
                    qty = 2;
                }
            }
        }
        else if (kind == "LOOT_TECH")
        {
            prefabPath = $"{PrefabRoot}/Interactables/LootCrate_Tech.prefab";
            bool isVehicleSpot = label.IndexOf("KFZ", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 label.IndexOf("Garage", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 label.IndexOf("Werkstatt", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 label.IndexOf("Fahrzeug", StringComparison.OrdinalIgnoreCase) >= 0;
            int techBucket = (techCrateOrdinal++) % 3;
            if (isVehicleSpot || techBucket == 0)
            {
                itemId = "loot_vehicle_parts";
                qty = 1;
            }
            else if (techBucket == 1)
            {
                itemId = "loot_electronics";
                qty = 2;
            }
            else
            {
                itemId = "loot_scrap_metal";
                qty = 3;
            }
        }
        else
        {
            prefabPath = $"{PrefabRoot}/Interactables/LootCrate_Supply.prefab";
            // Deterministic round-robin ensures every sector contains the full survival + ammo + bow/arrow loot pool
            int bucket = (supplyCrateOrdinal++) % 7;
            if (bucket == 0)
            {
                itemId = "loot_water_bottle";
                qty = 2;
            }
            else if (bucket == 1)
            {
                itemId = "loot_canned_food";
                qty = 2;
            }
            else if (bucket == 2)
            {
                itemId = "med_bandage";
                qty = 2;
            }
            else if (bucket == 3)
            {
                itemId = "ammo_9mm";
                qty = 12;
            }
            else if (bucket == 4)
            {
                itemId = "ammo_arrows";
                qty = 12;
            }
            else if (bucket == 5)
            {
                itemId = "weapon_bow";
                qty = 1;
            }
            else
            {
                itemId = "loot_scrap_metal";
                qty = 3;
            }
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null) throw new Exception($"Missing ZSE loot prefab: {prefabPath}");

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, lootRoot);
        inst.name = $"Loot_{floorIdx}_{label.Replace(" ", "_")}";
        inst.transform.localPosition = localPos + new Vector3(0f, 0.35f, 0f);

        LootContainerInteractable lci = inst.GetComponent<LootContainerInteractable>();
        if (lci != null)
        {
            var so = new SerializedObject(lci);
            so.FindProperty("_containerLabel").stringValue = label;
            so.FindProperty("_itemId").stringValue = itemId;
            so.FindProperty("_quantity").intValue = qty;
            so.FindProperty("_preferSecureContainer").boolValue = preferSecure;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    private static void ConfigureDynamicEnemySpawnZone(
        GameObject buildingRoot,
        Dictionary<string, object> data,
        Dictionary<(int, string), List<Vector3>> roomWalkableWorld,
        int enemyIdBase)
    {
        if (!data.TryGetValue("enemySpawnZones", out object ezObj) || !(ezObj is Dictionary<string, object> ez))
        {
            return;
        }

        var spawner = buildingRoot.AddComponent<BuildingEnemySpawnZone>();
        GameObject walkerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Enemies/Zombie_Walker.prefab");
        GameObject runnerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Enemies/Zombie_Runner.prefab");

        var so = new SerializedObject(spawner);
        so.FindProperty("_buildingId").stringValue = Str(data["buildingId"]);
        so.FindProperty("_buildingMinEnemies").intValue = Int(ez["buildingMinEnemies"]);
        so.FindProperty("_buildingMaxEnemies").intValue = Int(ez["buildingMaxEnemies"]);
        so.FindProperty("_enemyIdBase").intValue = enemyIdBase;
        so.FindProperty("_walkerPrefab").objectReferenceValue = walkerPrefab;
        so.FindProperty("_runnerPrefab").objectReferenceValue = runnerPrefab;

        SerializedProperty zonesProp = so.FindProperty("_zones");
        zonesProp.ClearArray();

        var zonesList = (List<object>)ez["zones"];
        for (int i = 0; i < zonesList.Count; i++)
        {
            var z = (Dictionary<string, object>)zonesList[i];
            int fIdx = Int(z["floorIndex"]);
            var rooms = (List<object>)z["rooms"];

            zonesProp.InsertArrayElementAtIndex(i);
            SerializedProperty elem = zonesProp.GetArrayElementAtIndex(i);
            elem.FindPropertyRelative("ZoneId").stringValue = Str(z["zoneId"]);
            elem.FindPropertyRelative("MinCount").intValue = Int(z["minCount"]);
            elem.FindPropertyRelative("MaxCount").intValue = Int(z["maxCount"]);
            elem.FindPropertyRelative("WalkerWeight").floatValue = Num(z["walkerWeight"]);
            elem.FindPropertyRelative("RunnerWeight").floatValue = Num(z["runnerWeight"]);

            SerializedProperty ptsProp = elem.FindPropertyRelative("CandidateWorldPositions");
            ptsProp.ClearArray();
            int pIdx = 0;
            foreach (object rObj in rooms)
            {
                string rName = Str(rObj);
                if (roomWalkableWorld.TryGetValue((fIdx, rName), out List<Vector3> pts))
                {
                    foreach (Vector3 pt in pts)
                    {
                        ptsProp.InsertArrayElementAtIndex(pIdx);
                        ptsProp.GetArrayElementAtIndex(pIdx).vector3Value = pt;
                        pIdx++;
                    }
                }
            }
        }

        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Light CreateInteriorEmergencyLight(Transform parent, string name, Vector3 localPos, Color col, float intensity, float range, bool castShadows)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = col;
        l.intensity = intensity;
        l.range = range;
        l.shadows = castShadows ? LightShadows.Soft : LightShadows.None;
        return l;
    }

    private static Dictionary<string, Material> LoadAndEnsureMaterials()
    {
        var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
        string[] guids = AssetDatabase.FindAssets("t:Material", new[] { MatRoot });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.IndexOf("/Characters/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null)
            {
                dict[m.name] = m;
                if (!m.enableInstancing) m.enableInstancing = true;
            }
        }

        if (!dict.ContainsKey("Mat_MedicalRed"))
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            var medMat = new Material(urpLit) { name = "Mat_MedicalRed", enableInstancing = true };
            medMat.SetColor("_BaseColor", ZseArtPalette.MedicalInfectionRed);
            medMat.SetFloat("_Smoothness", 0.35f);
            AssetDatabase.CreateAsset(medMat, $"{MatRoot}/Mat_MedicalRed.mat");
            dict["Mat_MedicalRed"] = medMat;
        }

        // WorldGen Pipeline v2 URP Lit materials (palette-locked, GPU instanced, zero Default-Material!)
        EnsureV2Material(dict, "Mat_AutumnFoliageGold", new Color(0.76f, 0.56f, 0.19f), 0.14f, 0.0f, doubleSided: false, diffuseTexPath: null, normalTexPath: null);
        EnsureV2Material(dict, "Mat_BirchBark", new Color(0.78f, 0.76f, 0.71f), 0.12f, 0.0f, doubleSided: false, diffuseTexPath: $"{TexRoot}/T_Plaster_Albedo.png", normalTexPath: null);
        EnsureV2Material(dict, "Mat_SoilDark", new Color(0.19f, 0.15f, 0.12f), 0.06f, 0.0f, doubleSided: false, diffuseTexPath: null, normalTexPath: $"{TexRoot}/T_Concrete_Normal.png");
        EnsureV2Material(dict, "Mat_GrassTuft", new Color(0.31f, 0.39f, 0.22f), 0.08f, 0.0f, doubleSided: true, diffuseTexPath: null, normalTexPath: null);
        EnsureV2Material(dict, "Mat_WeedRust", new Color(0.49f, 0.33f, 0.19f), 0.08f, 0.0f, doubleSided: true, diffuseTexPath: null, normalTexPath: null);
        EnsureV2Material(dict, "Mat_CurbGranite", new Color(0.76f, 0.77f, 0.74f), 0.18f, 0.0f, doubleSided: false, diffuseTexPath: $"{TexRoot}/T_Concrete_Albedo.png", normalTexPath: $"{TexRoot}/T_Concrete_Normal.png");
        EnsureV2Material(dict, "Mat_ContainerRust", new Color(0.24f, 0.35f, 0.37f), 0.28f, 0.35f, doubleSided: false, diffuseTexPath: $"{TexRoot}/T_Metal_Albedo.png", normalTexPath: $"{TexRoot}/T_Metal_Normal.png");
        EnsureV2Material(dict, "Mat_CarBodySilver", new Color(0.49f, 0.52f, 0.55f), 0.58f, 0.42f, doubleSided: false, diffuseTexPath: null, normalTexPath: null);
        EnsureV2Material(dict, "Mat_CarBodyOlive", new Color(0.27f, 0.33f, 0.25f), 0.50f, 0.30f, doubleSided: false, diffuseTexPath: null, normalTexPath: null);
        EnsureV2Material(dict, "Mat_CarBodyWhite", new Color(0.73f, 0.72f, 0.68f), 0.46f, 0.15f, doubleSided: false, diffuseTexPath: null, normalTexPath: null);

        return dict;
    }

    private static void EnsureV2Material(
        Dictionary<string, Material> dict,
        string matName,
        Color baseColor,
        float smoothness,
        float metallic,
        bool doubleSided,
        string diffuseTexPath,
        string normalTexPath)
    {
        if (dict.TryGetValue(matName, out Material existing) && existing != null)
        {
            existing.SetColor("_BaseColor", baseColor);
            if (doubleSided) existing.SetFloat("_Cull", 0f);
            EditorUtility.SetDirty(existing);
            return;
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        var mat = new Material(urpLit) { name = matName, enableInstancing = true };
        mat.SetColor("_BaseColor", baseColor);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);
        if (doubleSided)
        {
            mat.SetFloat("_Cull", 0f);
        }
        if (!string.IsNullOrEmpty(diffuseTexPath))
        {
            Texture2D diff = AssetDatabase.LoadAssetAtPath<Texture2D>(diffuseTexPath);
            if (diff != null) mat.SetTexture("_BaseMap", diff);
        }
        if (!string.IsNullOrEmpty(normalTexPath))
        {
            Texture2D norm = AssetDatabase.LoadAssetAtPath<Texture2D>(normalTexPath);
            if (norm != null)
            {
                mat.SetTexture("_BumpMap", norm);
                mat.EnableKeyword("_NORMALMAP");
            }
        }
        AssetDatabase.CreateAsset(mat, $"{MatRoot}/{matName}.mat");
        dict[matName] = mat;
    }

    private static GameObject SpawnModule(
        string assetPath,
        string name,
        Transform parent,
        Vector3 localPos,
        Quaternion localRot,
        Dictionary<string, Material> mats,
        bool addCollider)
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (asset == null)
        {
            throw new Exception($"Missing modular FBX asset: {assetPath}");
        }

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        inst.name = name;
        inst.transform.localPosition = localPos;
        inst.transform.localRotation = localRot;
        inst.transform.localScale = Vector3.one;

        foreach (MeshRenderer mr in inst.GetComponentsInChildren<MeshRenderer>(true))
        {
            Material[] shared = mr.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < shared.Length; i++)
            {
                if (shared[i] == null) continue;
                string rawName = shared[i].name;
                int dotIdx = rawName.IndexOf('.');
                string cleanName = dotIdx > 0 ? rawName.Substring(0, dotIdx) : rawName;
                if (mats.TryGetValue(cleanName, out Material replacement))
                {
                    shared[i] = replacement;
                    changed = true;
                }
            }
            if (changed) mr.sharedMaterials = shared;

            if (addCollider && mr.GetComponent<Collider>() == null)
            {
                MeshCollider mc = mr.gameObject.AddComponent<MeshCollider>();
                mc.convex = false;
            }
        }

        return inst;
    }

    private static void MarkStaticModule(GameObject go)
    {
        if (go == null) return;
        const StaticEditorFlags flags =
            StaticEditorFlags.BatchingStatic |
            StaticEditorFlags.ReflectionProbeStatic;

        foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
        {
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, flags);
        }
    }

    private static GameObject CreateChild(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go;
    }

    private static string[][] ReadStringMatrix(List<object> rows)
    {
        var result = new string[rows.Count][];
        for (int r = 0; r < rows.Count; r++)
        {
            var cols = (List<object>)rows[r];
            result[r] = new string[cols.Count];
            for (int c = 0; c < cols.Count; c++)
            {
                result[r][c] = Str(cols[c]);
            }
        }
        return result;
    }

    private static string Str(object o) => o?.ToString() ?? string.Empty;
    private static int Int(object o) => Convert.ToInt32(o, CultureInfo.InvariantCulture);
    private static float Num(object o) => Convert.ToSingle(o, CultureInfo.InvariantCulture);

    // Minimal, zero-dependency RFC-8259 JSON parser for WorldCompilerEditor
    private sealed class MiniJson
    {
        private readonly string _s;
        private int _i;

        private MiniJson(string s) => _s = s;
        public static object Parse(string s) => new MiniJson(s).ParseValue();

        private void SkipWs()
        {
            while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++;
        }

        private object ParseValue()
        {
            SkipWs();
            char c = _s[_i];
            if (c == '{') return ParseObj();
            if (c == '[') return ParseArr();
            if (c == '"') return ParseStr();
            if (c == 't') { _i += 4; return true; }
            if (c == 'f') { _i += 5; return false; }
            if (c == 'n') { _i += 4; return null; }
            return ParseNum();
        }

        private Dictionary<string, object> ParseObj()
        {
            var d = new Dictionary<string, object>();
            _i++;
            SkipWs();
            if (_s[_i] == '}') { _i++; return d; }
            while (true)
            {
                SkipWs();
                string key = ParseStr();
                SkipWs();
                _i++;
                d[key] = ParseValue();
                SkipWs();
                if (_s[_i] == '}') { _i++; break; }
                _i++;
            }
            return d;
        }

        private List<object> ParseArr()
        {
            var l = new List<object>();
            _i++;
            SkipWs();
            if (_s[_i] == ']') { _i++; return l; }
            while (true)
            {
                l.Add(ParseValue());
                SkipWs();
                if (_s[_i] == ']') { _i++; break; }
                _i++;
            }
            return l;
        }

        private string ParseStr()
        {
            _i++;
            var sb = new StringBuilder();
            while (_s[_i] != '"')
            {
                char c = _s[_i++];
                if (c == '\\')
                {
                    char esc = _s[_i++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        default: sb.Append(esc); break;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            _i++;
            return sb.ToString();
        }

        private double ParseNum()
        {
            int start = _i;
            while (_i < _s.Length && ("-0123456789.eE+".IndexOf(_s[_i]) >= 0)) _i++;
            return double.Parse(_s.Substring(start, _i - start), CultureInfo.InvariantCulture);
        }
    }
}
