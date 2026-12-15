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

        // Ensure Main Camera farClipPlane covers 600m sightlines cleanly
        foreach (Camera cam in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
        {
            if (cam != null && cam.farClipPlane < 480f)
            {
                cam.farClipPlane = 500f;
            }
        }

        var envRoot = new GameObject("Environment");
        var buildingsRoot = CreateChild(envRoot.transform, "Buildings");
        var dressingRoot = CreateChild(envRoot.transform, "SetDressing");
        var exfilsRoot = new GameObject("ExfilZones");
        var streetPatrolsRoot = new GameObject("StreetPatrolEnemies");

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
                bParent, bData, mats, enemyIdBase: 500 + i * 25, isMainPoi: isMainPoi, terrain: terrain);
            totalModules += mods;
            totalLootCrates += crates;
            totalBuildings++;
            if (primaryBeaconLight == null && beacon != null)
            {
                primaryBeaconLight = beacon;
            }
        }

        // 5. Non-grid Set-Dressing (trees, hedges, street lamps, abandoned cars, barricades, perimeter walls, Altstadt fountain/stalls/town wall)
        var streetLights = new List<Light>();
        int dressingCount = PopulateNonGridSetDressing(
            dressingRoot.transform, world, terrain, roadPolylines, poiRects, mats, worldSeed, streetLights);

        // 6. Native ZSE Extraction Zones (Quiet & Loud)
        Light quietExfilLight = null;
        Light loudExfilLight = null;
        int exfilCount = SpawnExtractionZones(exfilsRoot.transform, world, terrain, ref quietExfilLight, ref loudExfilLight);

        // 7. Ambient Street Patrol Zombies (gives streets immediate life while POI interiors stream dynamically!)
        int patrolCount = SpawnAmbientStreetPatrols(streetPatrolsRoot.transform, world, terrain, worldSeed);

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

        return $"WorldCompilerEditor OK ({sectorId}): {worldSize:0}x{worldSize:0}m Terrain + {totalBuildings} walkable buildings ({totalModules} modules, {totalLootCrates} loot crates) + {dressingCount} set-dressing props + {exfilCount} exfils + {patrolCount} street patrols + NavMesh (0.08m) compiled into {targetScenePath}.";
    }

    public static string CaptureSector01Showcase()
    {
        return CaptureSectorShowcase(
            Map01ScenePath,
            "Assets/_Project/Data/Maps/sector_01_lindenstrasse/previews",
            "map01",
            new (string name, Vector3 pos, Vector3 lookAt, bool night)[]
            {
                ("01_overview_day", new Vector3(368f, 44f, 388f), new Vector3(286f, 6f, 286f), false),
                ("02_linden_crossroads_day", new Vector3(308f, 4.6f + 2.4f, 344f), new Vector3(294f, 6.2f, 286f), false),
                ("03_arztpraxis_and_park_day", new Vector3(304f, 5.2f + 2.6f, 466f), new Vector3(332f, 7.2f, 440f), false),
                ("04_interior_night_flashlight", new Vector3(321.5f, 4.84f + 1.72f, 324.2f), new Vector3(328.5f, 4.84f + 1.35f, 320.2f), true),
            });
    }

    public static string CaptureSector02Showcase()
    {
        return CaptureSectorShowcase(
            Map02ScenePath,
            "Assets/_Project/Data/Maps/sector_02_altstadt/previews",
            "map02",
            new (string name, Vector3 pos, Vector3 lookAt, bool night)[]
            {
                ("01_overview_day", new Vector3(388f, 48f, 392f), new Vector3(290f, 8f, 295f), false),
                ("02_marktplatz_rathaus_day", new Vector3(284f, 5.4f + 2.6f, 284f), new Vector3(346f, 11.2f, 348f), false),
                ("03_schule_turnhalle_day", new Vector3(142f, 4.1f + 3.2f, 392f), new Vector3(182f, 10.5f, 424f), false),
                ("04_marktplatz_night_flashlight", new Vector3(292f, 5.4f + 1.75f, 294f), new Vector3(314f, 5.4f + 2.2f, 309f), true),
            });
    }

    private static string CaptureSectorShowcase(
        string scenePath,
        string outDirRel,
        string prefix,
        (string name, Vector3 pos, Vector3 lookAt, bool night)[] shots)
    {
        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        string outDir = Path.GetFullPath(outDirRel);
        Directory.CreateDirectory(outDir);

        var camGo = new GameObject("__SectorShowcaseCam");
        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 64f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 550f;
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
                        RenderSettings.fogDensity = 0.0045f; // Crisp overview visibility on 600m showcase shots
                        flash.enabled = false;
                    }

                    RenderShot(cam, shot.pos, shot.lookAt, Path.Combine(outDir, $"{prefix}_showcase_{shot.name}.png"));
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
            "Environment", "ExfilZones", "Enemies", "StreetPatrolEnemies", "Loot", "LootContainers",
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
        terrain.heightmapPixelError = 5f;
        terrain.basemapDistance = 260f;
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
        Terrain terrain)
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
                    SpawnLootCrateFromAnchor(lootRoot.transform, kind, lbl, localPos, floorIdx);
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

    private static int PopulateNonGridSetDressing(
        Transform dressingRoot,
        Dictionary<string, object> world,
        Terrain terrain,
        List<(string kind, float width, List<Vector2> pts)> roads,
        List<(float cx, float cz, float hw, float hd)> poiRects,
        Dictionary<string, Material> mats,
        int seed,
        List<Light> outStreetLights)
    {
        var rng = new System.Random(seed ^ 0x5E7D2E55);
        float worldSize = Num(world["worldSizeMeters"]);
        string sectorId = Str(world["sectorId"]);
        int count = 0;

        bool IsClearOfRoadsAndPois(float x, float z, float roadPad, float poiPad)
        {
            if (x < 10f || x > worldSize - 10f || z < 10f || z > worldSize - 10f) return false;
            foreach (var r in poiRects)
            {
                if (Mathf.Abs(x - r.cx) < r.hw + poiPad && Mathf.Abs(z - r.cz) < r.hd + poiPad) return false;
            }
            foreach (var rd in roads)
            {
                float hw = rd.width * 0.5f + roadPad;
                for (int i = 0; i < rd.pts.Count - 1; i++)
                {
                    if (DistToSegment2D(new Vector2(x, z), rd.pts[i], rd.pts[i + 1]) < hw) return false;
                }
            }
            return true;
        }

        // A) Street Lamps & Abandoned Cars along Main & Side Roads
        Transform streetNode = CreateChild(dressingRoot, "StreetsAndVehicles").transform;
        int lampLightBudget = 16;
        foreach (var rd in roads)
        {
            if (rd.kind != "main_road" && rd.kind != "side_street") continue;
            float spacing = rd.kind == "main_road" ? 44f : 64f;
            float lampOffset = rd.width * 0.5f + 2.1f;

            for (int i = 0; i < rd.pts.Count - 1; i++)
            {
                Vector2 a = rd.pts[i];
                Vector2 b = rd.pts[i + 1];
                float len = Vector2.Distance(a, b);
                if (len < 22f) continue;
                Vector2 dir = (b - a) / len;
                Vector2 perp = new Vector2(-dir.y, dir.x);
                float angleDeg = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;

                for (float d = 18f; d < len - 14f; d += spacing)
                {
                    Vector2 p = a + dir * d + perp * ((count % 2 == 0) ? lampOffset : -lampOffset);
                    if (!IsClearOfPoisOnly(p.x, p.y, poiRects, 2.0f)) continue;
                    float y = terrain.SampleHeight(new Vector3(p.x, 0f, p.y));
                    GameObject lamp = SpawnModule($"{EnvModelRoot}/Prop_StreetLamp.fbx", $"Lamp_{count}", streetNode, new Vector3(p.x, y, p.y), Quaternion.Euler(0f, angleDeg + 90f, 0f), mats, addCollider: false);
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

                    // Occasional abandoned car parked cleanly on shoulder
                    if (rng.NextDouble() < 0.28)
                    {
                        Vector2 cp = a + dir * (d + 8f) - perp * (rd.width * 0.5f - 1.2f);
                        if (IsClearOfPoisOnly(cp.x, cp.y, poiRects, 3.0f))
                        {
                            float cy = terrain.SampleHeight(new Vector3(cp.x, 0f, cp.y));
                            float yawJitter = (float)(rng.NextDouble() * 28.0 - 14.0);
                            GameObject car = SpawnModule($"{EnvModelRoot}/Prop_AbandonedCar.fbx", $"AbandonedCar_{count}", streetNode, new Vector3(cp.x, cy, cp.y), Quaternion.Euler(0f, angleDeg + yawJitter, 0f), mats, addCollider: true);
                            MarkStaticModule(car);
                            count++;
                        }
                    }
                }
            }
        }

        // B) Dressing Zones (Parks, Hedges, Barricades, Market Stalls)
        Transform foliageNode = CreateChild(dressingRoot, "FoliageAndParks").transform;
        Transform barricadeNode = CreateChild(dressingRoot, "BarricadesAndLandmarks").transform;

        if (world.TryGetValue("dressingZones", out object dzObj) && dzObj is List<object> dzList)
        {
            foreach (object o in dzList)
            {
                var dz = (Dictionary<string, object>)o;
                string kind = Str(dz["kind"]);
                var c = (List<object>)dz["center"];
                float dcx = Num(c[0]);
                float dcz = Num(c[1]);
                float drad = Num(dz["radiusMeters"]);

                if (kind == "park_trees")
                {
                    int target = Mathf.Clamp((int)(drad * 0.55f), 14, 42);
                    for (int k = 0; k < target; k++)
                    {
                        float ang = (float)(rng.NextDouble() * Math.PI * 2.0);
                        float r = Mathf.Sqrt((float)rng.NextDouble()) * drad;
                        float tx = dcx + Mathf.Cos(ang) * r;
                        float tz = dcz + Mathf.Sin(ang) * r;
                        if (!IsClearOfRoadsAndPois(tx, tz, 4.5f, 4.0f)) continue;
                        float ty = terrain.SampleHeight(new Vector3(tx, 0f, tz));
                        string treeFbx = (k % 3 == 0) ? $"{EnvModelRoot}/Prop_AutumnTree_Pine.fbx" : $"{EnvModelRoot}/Prop_AutumnTree_Oak.fbx";
                        GameObject tree = SpawnModule(treeFbx, $"ParkTree_{count}", foliageNode, new Vector3(tx, ty, tz), Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f), mats, addCollider: false);
                        float sc = 0.85f + (float)(rng.NextDouble() * 0.40);
                        tree.transform.localScale = Vector3.one * sc;
                        MarkStaticModule(tree);
                        count++;
                    }
                }
                else if (kind == "hedge_rows")
                {
                    for (int k = 0; k < 16; k++)
                    {
                        float ang = (float)(rng.NextDouble() * Math.PI * 2.0);
                        float r = 12f + (float)(rng.NextDouble() * (drad - 12f));
                        float hx = dcx + Mathf.Cos(ang) * r;
                        float hz = dcz + Mathf.Sin(ang) * r;
                        if (!IsClearOfRoadsAndPois(hx, hz, 4.5f, 3.5f)) continue;
                        float hy = terrain.SampleHeight(new Vector3(hx, 0f, hz));
                        GameObject h = SpawnModule($"{EnvModelRoot}/Prop_HedgeWall.fbx", $"Hedge_{count}", foliageNode, new Vector3(hx, hy, hz), Quaternion.Euler(0f, (k % 2) * 90f, 0f), mats, addCollider: true);
                        MarkStaticModule(h);
                        count++;
                    }
                }
                else if (kind == "quarantine_barricade")
                {
                    for (int k = 0; k < 8; k++)
                    {
                        float ang = (k / 8f) * Mathf.PI * 2f;
                        float r = 10f + (k % 3) * 6f;
                        float bx = dcx + Mathf.Cos(ang) * r;
                        float bz = dcz + Mathf.Sin(ang) * r;
                        if (!IsClearOfPoisOnly(bx, bz, poiRects, 2.5f)) continue;
                        float by = terrain.SampleHeight(new Vector3(bx, 0f, bz));
                        string fbx = (k % 2 == 0) ? $"{EnvModelRoot}/Prop_JerseyBarrier.fbx" : $"{EnvModelRoot}/Prop_SandbagCluster.fbx";
                        GameObject b = SpawnModule(fbx, $"Barricade_{count}", barricadeNode, new Vector3(bx, by, bz), Quaternion.Euler(0f, ang * Mathf.Rad2Deg, 0f), mats, addCollider: true);
                        MarkStaticModule(b);
                        count++;
                    }
                }
                else if (kind == "market_stalls")
                {
                    // Map02 Iconic Marktplatz Fountain + Ring of Abandoned Market Stalls!
                    float fy = terrain.SampleHeight(new Vector3(dcx, 0f, dcz));
                    GameObject fountain = SpawnModule($"{LandmarkRoot}/Landmark_Marktbrunnen.fbx", "Landmark_Marktbrunnen", barricadeNode, new Vector3(dcx, fy, dcz), Quaternion.identity, mats, addCollider: true);
                    MarkStaticModule(fountain);
                    count++;

                    for (int k = 0; k < 8; k++)
                    {
                        float ang = (k / 8f) * Mathf.PI * 2f + 0.25f;
                        float sx = dcx + Mathf.Cos(ang) * 14.5f;
                        float sz = dcz + Mathf.Sin(ang) * 12.5f;
                        float sy = terrain.SampleHeight(new Vector3(sx, 0f, sz));
                        GameObject stall = SpawnModule($"{LandmarkRoot}/Landmark_MarketStall.fbx", $"MarketStall_{k}", barricadeNode, new Vector3(sx, sy, sz), Quaternion.Euler(0f, -ang * Mathf.Rad2Deg + 90f, 0f), mats, addCollider: true);
                        MarkStaticModule(stall);
                        count++;
                    }
                }
            }
        }

        // C) Suburban / Historic Street-Front Neighborhood Filler Blocks (transforms 600m streets into a real Central European town!)
        Transform fillerNode = CreateChild(dressingRoot, "NeighborhoodBlocks").transform;
        var exclusionPts = new List<Vector2>();
        foreach (object o in (List<object>)world["playerSpawns"])
        {
            var p = (List<object>)((Dictionary<string, object>)o)["position"];
            exclusionPts.Add(new Vector2(Num(p[0]), Num(p[1])));
        }
        foreach (object o in (List<object>)world["exfils"])
        {
            var p = (List<object>)((Dictionary<string, object>)o)["position"];
            exclusionPts.Add(new Vector2(Num(p[0]), Num(p[1])));
        }
        bool isAltstadt = string.Equals(sectorId, "sector_02_altstadt", StringComparison.OrdinalIgnoreCase);
        string[] houseModels = isAltstadt
            ? new[] { $"{EnvModelRoot}/Env_Rowhouse_West.fbx", $"{EnvModelRoot}/Env_BackdropHouse.fbx", $"{EnvModelRoot}/Env_House_SE.fbx" }
            : new[] { $"{EnvModelRoot}/Env_House_SE.fbx", $"{EnvModelRoot}/Env_Rowhouse_West.fbx", $"{EnvModelRoot}/Env_Garage_NW.fbx", $"{EnvModelRoot}/Env_BackdropHouse.fbx" };

        var placedHouses = new List<Vector2>();
        float houseSpacing = isAltstadt ? 22f : 28f;
        float setbackExtra = isAltstadt ? 9.5f : 12.5f;
        foreach (var rd in roads)
        {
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

                for (float d = 14f; d < len - 14f; d += houseSpacing)
                {
                    for (int sideSign = -1; sideSign <= 1; sideSign += 2)
                    {
                        Vector2 cand = a + dir * d + perp * (sideSign * (rd.width * 0.5f + setbackExtra));
                        if (!IsClearOfRoadsAndPois(cand.x, cand.y, roadPad: 7.5f, poiPad: 11.0f)) continue;

                        bool tooClose = false;
                        foreach (Vector2 ex in exclusionPts)
                        {
                            if (Vector2.Distance(cand, ex) < 18f) { tooClose = true; break; }
                        }
                        if (!tooClose)
                        {
                            float minHouseDist = isAltstadt ? 14.5f : 17.5f;
                            foreach (Vector2 ph in placedHouses)
                            {
                                if (Vector2.Distance(cand, ph) < minHouseDist) { tooClose = true; break; }
                            }
                        }
                        if (tooClose) continue;

                        float hy = terrain.SampleHeight(new Vector3(cand.x, 0f, cand.y)) - 0.15f;
                        string modelPath = houseModels[rng.Next(houseModels.Length)];
                        float yaw = roadYaw + (sideSign > 0 ? 90f : -90f);
                        GameObject house = SpawnModule(modelPath, $"BlockHouse_{placedHouses.Count:00}", fillerNode, new Vector3(cand.x, hy, cand.y), Quaternion.Euler(0f, yaw, 0f), mats, addCollider: true);
                        float scaleVar = 0.92f + (float)(rng.NextDouble() * 0.18);
                        house.transform.localScale = new Vector3(scaleVar, 0.95f + (float)(rng.NextDouble() * 0.20), scaleVar);
                        MarkStaticModule(house);
                        placedHouses.Add(cand);
                        count++;

                        // Yard tree or hedge beside residential filler houses
                        Vector2 yardPt = cand + perp * (sideSign * 7.5f) + dir * ((float)(rng.NextDouble() * 6.0 - 3.0));
                        if (IsClearOfRoadsAndPois(yardPt.x, yardPt.y, 4.5f, 5.0f))
                        {
                            float yy = terrain.SampleHeight(new Vector3(yardPt.x, 0f, yardPt.y));
                            string yardProp = rng.NextDouble() < 0.65
                                ? (rng.NextDouble() < 0.65 ? $"{EnvModelRoot}/Prop_AutumnTree_Oak.fbx" : $"{EnvModelRoot}/Prop_AutumnTree_Pine.fbx")
                                : $"{EnvModelRoot}/Prop_HedgeWall.fbx";
                            GameObject yp = SpawnModule(yardProp, $"YardProp_{count}", foliageNode, new Vector3(yardPt.x, yy, yardPt.y), Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f), mats, addCollider: false);
                            if (yardProp.Contains("Tree")) yp.transform.localScale = Vector3.one * (0.80f + (float)(rng.NextDouble() * 0.45));
                            MarkStaticModule(yp);
                            count++;
                        }
                    }
                }
            }
        }

        // D) Dense Perimeter Autumn Forest Belt (2 staggered rings around 600m border so map edge reads naturally!)
        int outerTrees = 280;
        for (int k = 0; k < outerTrees; k++)
        {
            int side = k % 4;
            float t = (float)rng.NextDouble();
            float band = 8f + (float)(rng.NextDouble() * 48.0);
            float tx = side == 0 ? band : side == 1 ? worldSize - band : 14f + t * (worldSize - 28f);
            float tz = side == 2 ? band : side == 3 ? worldSize - band : 14f + t * (worldSize - 28f);
            if (!IsClearOfRoadsAndPois(tx, tz, 6.0f, 6.0f)) continue;
            float ty = terrain.SampleHeight(new Vector3(tx, 0f, tz));
            string treeFbx = (k % 2 == 0) ? $"{EnvModelRoot}/Prop_AutumnTree_Oak.fbx" : $"{EnvModelRoot}/Prop_AutumnTree_Pine.fbx";
            GameObject tree = SpawnModule(treeFbx, $"PerimeterTree_{count}", foliageNode, new Vector3(tx, ty, tz), Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f), mats, addCollider: false);
            tree.transform.localScale = Vector3.one * (1.05f + (float)(rng.NextDouble() * 0.65));
            MarkStaticModule(tree);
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
                GameObject seg = SpawnModule($"{LandmarkRoot}/Landmark_TownWall_Segment.fbx", $"Nordwall_StoneWall_{w}", barricadeNode, new Vector3(wx, wy, wz), Quaternion.Euler(0f, yaw, 0f), mats, addCollider: true);
                MarkStaticModule(seg);
                count++;
            }
        }

        return count;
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
            LoadOrCreateTerrainLayer("TL_GrassMoss", $"{TexRoot}/T_Hedge_Albedo.png", $"{TexRoot}/T_Hedge_Normal.png", new Vector2(2.6f, 2.6f), 0.06f),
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

    private static void SpawnLootCrateFromAnchor(Transform lootRoot, string kind, string label, Vector3 localPos, int floorIdx)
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
            itemId = isAntidote ? "med_antidote" : "loot_med_kit";
            qty = 1;
            preferSecure = isAntidote;
        }
        else if (kind == "LOOT_TECH")
        {
            prefabPath = $"{PrefabRoot}/Interactables/LootCrate_Tech.prefab";
            itemId = "loot_electronics";
            qty = 2;
        }
        else
        {
            prefabPath = $"{PrefabRoot}/Interactables/LootCrate_Supply.prefab";
            itemId = "loot_canned_food";
            qty = 2;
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

        return dict;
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
